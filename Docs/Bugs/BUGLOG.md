# ZSE — Live-Gameplay Buglog & Map-Realismus-Backlog

Stand: 2026-12-16 · Projekt: **ZSE (Zombie Survival Extraction)** (`C:\Atlas\code\zse`)
Zweck: Zentrale, laufend gepflegte Sammlung aller Bugs aus Live-Gameplay-Playtests (inkl. Screenshot-Beweisen unter `Docs/Bugs/Screenshots/`), damit wir **parallel zum laufenden Milestone-Bau** passiv Fehler sammeln und sie anschließend in einem sauberen Fix-Pass systematisch beheben und per automatisierten Pipeline-Regeln dauerhaft verhindern können.

---

## 1. Verbindliche Pipeline-Regeln (Map-Realismus, Placement & Kollisionen)

Diese Regeln sind nach Abschluss des laufenden Milestones **verbindlich** in `Docs/map-generation-pipeline.md`, `Tools/UnityBuilders/WorldCompilerEditor.cs` und in einem automatisierten Map-Audit-Test für **alle bestehenden (`Map01_Lindenstrasse`, `Map02_Altstadt`) und alle künftigen Maps** zu verankern:

1. **Zero-Interpenetration (Keine Objekt-Kollisionen):**
   - Eine zentrale **2D-OBB-Belegungs-Registry** (`WorldPlacementRegistry`) erfasst **jedes** solide Welt-Objekt mit seiner realen, rotierten Bounding Box (inkl. Vordächer, Stufen, Dachüberstände):
     - Begehbare POIs & Hero-Landmarks
     - Füll-/Parzellenhäuser (`ParcelHouse_*`, `CourtyardInfill_*`)
     - Fahrzeuge (`DrivewayCar_*`, `StreetCar_*`, `LotVehicle_*`)
     - Schiffscontainer, Carports, Schuppen, Barrikaden, Marktstände
     - Zäune, Hecken, Mauern, Straßenlaternen, Schilder, Bänke, Stromkästen, Mülltonnen, Bäume
   - **Harte Ausschlussregeln:**
     - Kein Auto/Lieferwagen darf ein Haus, Vordach, einen Pfosten, Zaun, Baum oder Container berühren oder durchdringen (**Mindestabstand Gebäude ↔ Fahrzeug ≥ 1,2 m**, **Fahrzeug ↔ Container/Fahrzeug ≥ 1,0 m**).
     - Autos stehen realistisch **auf Straßen, Parkplätzen oder gepflasterten Einfahrten** — niemals mitten in Vorgärten/Wiesen direkt an Hauswänden.
     - Container, Barrikaden, Schuppen & Zäune prüfen immer gegen **alle** bereits gesetzten Strukturen **inkl. aller Fahrzeuge**.
2. **Ground-Contact-Garantie (Keine schwebenden Objekte):**
   - **Häuser:** Fundament-Sockel (`FoundationPlinth`) müssen exakt an die realen lokalen Mesh-Bounds des jeweiligen Haus-Modells (inkl. Veranda/Vordach-Pfosten) angepasst und tief genug in den Hang gezogen werden — **0 schwebende Hausecken**.
   - **Büsche & Vegetation:** Büsche (`Prop_Bush_AutumnCluster`) und Bäume werden am Hang leicht ins Terrain versenkt (`-0,10 m` bis `-0,25 m` je nach Hangneigung) und auf steilen Kanten geklammert — **0 schwebende Büsche**.
   - **Zäune, Hecken & Mauern:** Exakte Hang-Neigung entlang der tatsächlichen FBX-Längsachse (korrekte Rotationsachse & Vorzeichen) + tiefere Pfosten/Sockel am Hang — **keine abrupten Schwebestufen**.
   - **Fahrzeuge & Props:** Vier-Rad-/Vier-Ecken-Terrain-Sampling statt reinem Mittelpunkt-Check; zu steile Stellen ablehnen.
3. **Wiese-Only-Regel für Bodenbewuchs (Gräser, Unkraut, Farne):**
   - `GroundCover_3D` (und etwaige Terrain Details) dürfen **ausschließlich auf Wiesen-/Erdflächen** spawnen.
   - **Strikt verboten** (inkl. Sicherheitsrand ≥ `0,6–1,0 m`):
     - Straßen (Asphalt), Bordsteine, Gehwege, Einfahrten, Marktplätze, Parkplätze & gepflasterte Höfe (auch `GroundCover_AutumnFerns` darf **nicht** über `preferGravel` auf Pflaster/Hofplatten spawnen!).
     - Gebäude-Footprints (POIs **und** Füllhäuser inkl. Vordächer — niemals `hw - 2.0f` schrumpfen, sondern `+ 0,8 m` Puffer!).
     - Unter/in Fahrzeugen, Containern, Schuppen, Barrikaden und Zaunpfosten.
4. **Automatisierter Map-Realismus-Audit (CI-/Test-Gate für alle Maps):**
   - Neuer EditMode- / Compiler-Audit-Test prüft nach jedem Map-Build automatisch auf allen Maps (`Map01_Lindenstrasse`, `Map02_Altstadt`, …):
     - **0 solide OBB/Bounds-Überschneidungen** zwischen verbotenen Objektpaaren (Gebäude↔Fahrzeug, Fahrzeug↔Container, Fahrzeug↔Zaun, Gebäude↔Container, …).
     - **0 schwebende Häuser/Büsche/Zäune/Fahrzeuge** (Corner-Höhencheck gegen `Terrain.SampleHeight`).
     - **0 Gras-/Farn-Vertices auf Straßen/Gehwegen/Pflaster oder innerhalb von Gebäuden/Fahrzeugen/Containern**.

---

## 2. Übersicht aller Bugs (Status)

| ID | Prio | Kategorie | Kurzbeschreibung | Status | Commit | Screenshots |
|---|---|---|---|---|---|---|
| **BUG-001** | P0 | Placement / Kollision | Autos & Lieferwagen stecken mitten in Hauswänden, Hausecken, Sockeln & Vordach-Pfosten | `behoben` | `758948e` | `01`, `02`, `04`, `06`, `07`, `08` |
| **BUG-002** | P0 | Placement / Kollision | Schiffscontainer schneidet mitten in weißen Lieferwagen (Park-/Gewerbefläche) | `behoben` | `758948e` | `09` |
| **BUG-003** | P1 | Bodenbewuchs / Realismus | Gras- & Farnbüschel spawnen auf Pflasterflächen sowie mitten in Autos, Containern & Zaunpfosten | `behoben` | `758948e` | `01`, `05`, `07`, `09` |
| **BUG-004** | P1 | Hang / Schweben | Holzlattenzäune & Zaunsegmente bilden schwebende Stufen am Hang | `behoben` | `758948e` | `05`, `06` |
| **BUG-005** | P1 | Straßenbau / Hang | Bordstein bricht abrupt vor Gehweg/Haus ab; Haus-Sockel-/Eingangs-Übergänge am Hang unsauber | `behoben` | `758948e` | `01`, `03`, `04` |
| **BUG-006** | P1 | Hang / Prophylaxe | Büsche & Block-Props ohne Hang-Absenkung und ohne einheitlichen OBB-Kollisionscheck | `behoben` | `758948e` | `01`, `05`, `06`, `07`, `09` |
| **BUG-007** | P2 | Material / Vegetation | Einzelnes auffällig weißes/untexturiertes Grasbüschel neben Haus | `behoben` | `758948e` | `01` |
| **BUG-008** | P2 | First-Person Viewmodel | Losgelöstes, schwebendes schwarzes Teil links neben dem Kopf der First-Person-Brechstange | `behoben` | `08693e7` | `03`, `04`, `05`, `07`, `08`, `09` |
| **BUG-009** | P2 | Legacy-UI / Cleanup | Veraltetes Sprint-1/2-Startfenster (`ZSE // BUNKER-HUB` Overlay) taucht in Tests & bei direktem Map-Start noch auf statt neuem `Hub_Bunker` | `behoben` | `08693e7` | `10` |
| **BUG-010** | P2 | Legacy-Szene / Cleanup | Alte 70×70 m Prototyp-Map (`Greybox_Bootstrap.unity`) komplett aus Projekt, Build Settings, Builder-Template & PlayMode-Tests entfernen | `behoben` | `08693e7` | — |
| **BUG-011** | P1 | Straßenbau / Bordsteine | Bordsteine kreuzen sich an 90°-Polyline-Kurven mitten auf dem Asphalt (~3,9 m Überstand) | `behoben` | `c3c5723` | Live-Playtest (2026-12-16) |
| **BUG-012** | P1 | Beleuchtung / First-Person | Breiter horizontaler Balkenschatten & Waffen-Self-Shadowing im Taschenlampenkegel beim Nach-unten-Blicken mit 9mm-Pistole | `behoben` | `4c8d166` | Live-Playtest (2026-12-16) |
| **BUG-013** | P2 | Straßenbau / Beleuchtung | Straßenlaternen (`Prop_StreetLamp.fbx`) stehen 90° verdreht (parallel zum Gehweg); `StreetSpot_*` sitzt am Mast statt unter Lampenkopf | `behoben` | `c3c5723` | Live-Playtest (2026-12-16) |
| **BUG-014** | P2 | Map-Realismus / Parzellen | Gepflasterter Zugangsweg vom Gehweg/Mauer-Durchgang zur Haustür fehlt (und integrierte Bungalow-Garage mündet auf Wiese) | `offen` | — | `2026-12-16_01` |
| **BUG-015** | P2 | Material / Props | Mülltonnen-Garagen nutzen gefugte Gehwegplatten-Textur am Korpus und komplett flache, einfarbig braune Türen | `offen` | — | `2026-12-16_02` |
| **BUG-016** | P1 | Straßenbau / Gehwege | 3D-Bürgersteig endet zu früh mit großen Lücken zu Einfahrten & Straßenkante; Terrain-Splat-Gehweg & Rasen blitzen unsauber hervor | `offen` | — | `2026-12-16_03` |
| **BUG-017** | P1 | Gegner / Animation | Getöteter Zombie schwebt nach dem Tod waagerecht ca. 0,8–1,0 m über dem Boden statt auf dem Boden zu liegen | `offen` | — | `2026-12-16_04` |
| **BUG-018** | P1 | Hang / Gebäude | Eingangstreppen und Geländerpfosten an Parzellen-/Reihenhäusern schweben am Hang frei über dem Rasen | `offen` | — | `2026-12-16_05` |
| **BUG-019** | P2 | Map-Realismus / Gärten | Zäune stehen als isolierte Einzelstreifen auf offener Wiese statt Gärten geschlossen einzugrenzen (mit offenem Gartentor) | `offen` | — | `2026-12-16_06` |
| **BUG-020** | P1 | Hang / Gebäude | Parzellenhaus sitzt am Hang zu tief: Terrain schneidet quer durch Eingangspodest, Haustür, Geländer & Erdgeschoss-Wand | `offen` | — | `2026-12-16_07` |
| **BUG-021** | P2 | Material / Props | Tür der kleinen Holz-Gartenhütten wirkt wie eine tiefschwarze, gekachelte Platte ohne Holztür-Struktur/Beschläge | `offen` | — | `2026-12-16_08` |
| **BUG-022** | P1 | Gebäude / Innenräume | Innentür öffnet unlogisch in den engen Treppenflur und versperrt den Weg (systematischer Tür-Öffnungs- & Durchgangs-Check nötig) | `offen` | — | `2026-12-16_09` |
| **BUG-023** | P1 | Gebäude / Einrichtung | Betten im Schlafzimmer stehen unnatürlich hintereinander und clippen tief in die Seitenwand (Kopfteil an Wand / Doppelbetten + Möbel-Audit) | `offen` | — | `2026-12-16_10` |
| **BUG-024** | P1 | Gebäude / Modulbau | Weißer Balken/Strich ragt quer aus dem Holzboden im Obergeschoss (vermutlich EG-Wand-Oberkante/Decken-Überstand) + Klinker-Eckspalt | `offen` | — | `2026-12-16_10` |
| **BUG-025** | P1 | Gebäude / Dach-Mesh | Dachflächen/-überstände sind einseitig/invertiert (Backface-Culling): von unten schaut man durchs Dach in den Himmel, Dachspitze schwebt scheinbar frei | `offen` | — | `2026-12-16_11` |
| **BUG-026** | P2 | Props / Fahrzeuge | Abgestelltes Auto (`Prop_AbandonedCar`) hat eine abstehende „offene“ Tür vor massiver Karosserie (+ Haus-Rolladen-Textur auf Autoscheiben) | `offen` | — | `2026-12-16_12` |
| **BUG-027** | P1 | Map-Realismus / Parzellen | Vorgartenmauer/-zaun verläuft durchgehend direkt vor integriertem Garagentor; keine gepflasterte Garageneinfahrt zur Straße | `offen` | — | `2026-12-16_13` |
| **BUG-028** | P0 | Gebäude / Gameplay-Blocker | Loot-Kiste spawnt mitten vor Innentür und blockiert den Durchgang komplett (harte Doorway-Clearance-Sperrzone nötig) | `offen` | — | `2026-12-16_14` |

---

## 3. Detail-Einträge

### BUG-001 · Autos & Lieferwagen stecken in Hauswänden, Sockeln & Vordach-Pfosten
- **Status:** `behoben` (Commit `758948e`, optimiert in `785885b`) · **Priorität:** `P0 (Kritisch)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Screenshots)
- **Screenshots:**
  - `Screenshots/2026-12-15_01_auto-in-hauswand-und-weisses-gras.jpg` (dunkler PKW steckt mit kompletter Front/Vorderrad in Klinker-Hauswand)
  - `Screenshots/2026-12-15_02_auto-klemmt-an-haussockel.jpg` (grauer PKW klemmt/schneidet direkt in Beton-Sockelplattform eines Putzhauses)
  - `Screenshots/2026-12-15_04_van-in-hauswand-und-vordachpfosten.jpg` (weißer Van steckt schräg in Klinker-Wand; Holz-Vordachpfosten geht mitten durch Motorhaube)
  - `Screenshots/2026-12-15_06_auto-in-hausecke-und-zaun-hang.jpg` (grauer PKW steckt seitlich in Klinker-Hausecke)
  - `Screenshots/2026-12-15_07_van-rueckwaerts-in-haus-und-gras-in-reifen.jpg` (weißer Van rückwärts in Hauswand; Vordachpfosten bohrt sich mitten durchs Heck)
  - `Screenshots/2026-12-15_08_auto-tief-in-klinker-hauswand.jpg` (grauer PKW steckt tief in Klinker-Außenwand)
- **Beobachtung:** Fahrzeuge spawnen regelmäßig mitten in Wohn-/Füllhäusern, schneiden durch Sockel, Außenwände und Haustür-Vordachpfosten und stehen teils mitten auf Laub/Wiese statt auf einer Einfahrt.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/UnityBuilders/WorldCompilerEditor.cs` (ca. Z. 1311–1350, `DrivewayCar_*`): `driveStart`/`driveEnd` nutzen einen festen seitlichen Versatz von `6,2 m` vom Hauszentrum (`cand`), obwohl die Hausmodelle (`Env_Rowhouse_West`, `Env_House_SE`, `Env_BackdropHouse`) inkl. Skalierung (`bis 1,06×`) und Vordach breiter sind.
  - Entscheidend: `DrivewayCar` prüft **weder** `IsClearOfAllStructures` **noch** echte Haus-OBB-Bounds (nur `placedVehicles` und `IsClearOfSpecialZones`).
- **Umgesetzter Fix (`758948e`):**
  - Zentrale 2D-SAT-OBB-Registry (`WorldPlacementRegistry`) mit realen lokalen FBX-Bounds pro Haus-/Fahrzeugmodell eingeführt; `Prop_AbandonedCar.fbx`-90°-Achsenkorrektur (`GetVehicleYawCorrection`), dynamischer Einfahrt-Versatz (`houseExtent + 1.55f + 1.65f` inkl. Gegenseiten-Fallback), Carport-`groupId`-Kopplung (nur Kompaktwagen, keine Vans) und harte Abstandsregeln (Gebäude↔Fahrzeug ≥ 1,2 m, Fahrzeug↔Container/Fahrzeug ≥ 1,0 m). Zusätzlich den bestehenden `Mathf.SmoothStep`-Bug in `ApplyDrivewaySplatAndTerrainDetails` behoben, sodass Einfahrten wieder sauber betoniert werden.

---

### BUG-002 · Schiffscontainer kollidiert mit weißem Lieferwagen
- **Status:** `behoben` (Commit `758948e`) · **Priorität:** `P0 (Kritisch)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2)
- **Screenshots:**
  - `Screenshots/2026-12-15_09_container-in-van-und-gras-auf-pflaster.jpg` (dunkelgrüner Schiffscontainer schneidet massiv in die Front eines weißen Lieferwagens auf gepflastertem Hof)
- **Beobachtung:** Auf Park-/Gewerbeflächen überlappen große Schiffscontainer direkt mit abgestellten Fahrzeugen.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/UnityBuilders/WorldCompilerEditor.cs` (Z. 1705–1722 vs. Z. 1880–1887): `parking_lot` trägt `LotVehicle_*` nur in `placedVehicles` ein, **nicht** in `occupiedStructures`. Der spätere `BlockInfill`-Pass spawnt `InfillContainer_*` (`Prop_ShippingContainer_6m.fbx`) und prüft dabei nur `IsClearOfAllStructures`, aber **nicht** `placedVehicles`.
- **Umgesetzter Fix (`758948e`):**
  - Alle Strukturen, Fahrzeuge, Container, Schuppen, Barrikaden, Marktstände und Zäune schreiben in dieselbe `WorldPlacementRegistry` und prüfen hart gegen sie; `parking_lot`-Zonen wurden zusätzlich in `blockedInfillZones` gesperrt.

---

### BUG-003 · Gräser & Farne auf Pflasterflächen sowie mitten in Autos, Containern & Zäunen
- **Status:** `behoben` (Commit `758948e`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Screenshots)
- **Screenshots:**
  - `Screenshots/2026-12-15_09_container-in-van-und-gras-auf-pflaster.jpg` (braune Farn-/Grasbüschel spawnen direkt auf grauen Pflaster-/Hofplatten und ragen aus den Wänden des grünen Containers)
  - `Screenshots/2026-12-15_07_van-rueckwaerts-in-haus-und-gras-in-reifen.jpg` (Gras-/Farnbüschel direkt in den Van-Reifen und im Holz-Vordachpfosten)
  - `Screenshots/2026-12-15_05_zaun-stufen-schwebt-am-hang.jpg` (Farnbüschel steckt direkt im weißen Zaunpfosten)
- **Beobachtung:** Bodenbewuchs taucht auf befestigten Flächen (Pflaster/Hof/Gehweg-Rand) sowie mitten in Fahrzeugen, Containern, Hauswänden und Zäunen auf.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/UnityBuilders/WorldCompilerEditor.cs` (`BuildBatchedGroundCoverMeshes`, Z. 2359–2489):
    1. `GroundCover_AutumnFerns` nutzt `preferGravel: true` und akzeptiert damit `alpha[3]` (Schotter/Pflaster/Hof) statt strikt nur reine Wiese (`alpha[1]`).
    2. Straßen-/Gehweg-Check (`alpha[0] > 0.10f || alpha[2] > 0.16f`) prüft nur einen Einzelpunkt ohne Sicherheitsrand-Sampling (z. B. 4 Nachbarpunkte im Radius `0,8 m`).
    3. Gebäude-Check schrumpft `poiRects` sogar um `2,0 m` (`r.hw - 2.0f`) statt sie zu erweitern, und ignoriert `occupiedStructures` (Füllhäuser, Container, Schuppen), `placedVehicles`, `drivewayPaints` und Zäune komplett.
- **Umgesetzter Fix (`758948e`):**
  - `BuildBatchedGroundCoverMeshes` auf strikte **Wiese-Only-Regel** gehärtet (`preferGravel` entfernt, 5-Punkt-Splat-Sampling im Radius `1,0 m`, harte Ausschlüsse für Straßen, Gehwege, Einfahrten, Pflasterzonen, POIs `+0,8 m` und alle `WorldPlacementRegistry`-OBBs inkl. Füllhäuser, Fahrzeuge, Container, Schuppen & Zaunpfosten).

---

### BUG-004 · Holzlattenzäune & Zaunsegmente stufen/schweben am Hang
- **Status:** `behoben` (Commit `758948e`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Hang-Nahaufnahme)
- **Screenshots:**
  - `Screenshots/2026-12-15_05_zaun-stufen-schwebt-am-hang.jpg` (Holzlattenzaun am Hang zeigt abrupte Höhenstufen; unter den Latten entsteht ein sichtbarer Schwebespalt)
  - `Screenshots/2026-12-15_06_auto-in-hausecke-und-zaun-hang.jpg` (dunkles Zaun-/Wandsegment im Hintergrund rechts zeigt Spalt unten am Hang)
- **Beobachtung:** Zaun- und Heckensegmente folgen dem abfallenden Gelände nicht sauber, sondern bilden versetzte Treppenstufen mit Luft unter den Brettern/Füßen.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/UnityBuilders/WorldCompilerEditor.cs` (`TrySpawnFenceSegment`, Z. 1215–1238): Nutzt `Quaternion.Euler(0f, yaw, slopePitch)` mit `yaw = Atan2(...) + 90f` und einem festen Offset `-0.04f`. Je nach FBX-Längsachse/Richtung kippt oder invertiert `slopePitch` das Segment statt es sauber entlang `pA → pB` anzuschmiegen; außerdem endet die Zaun-Geometrie exakt auf `y=0`, sodass Hangkrümmungen sofort Spalte erzeugen.
- **Umgesetzter Fix (`758948e`):**
  - `TrySpawnFenceSegment` auf exakte Welt-Orthonormalbasis umgestellt (`tangent = (worldB - worldA).normalized`, `fwd = Cross(tangent, up)`, `orthoUp = Cross(fwd, tangent)`, `Quaternion.LookRotation(fwd, orthoUp)`) + tiefe Bodenverankerung `y = Min(yMid, (yA+yB)/2) - 0.12f` und Registry-Check.

---

### BUG-005 · Bordstein-Abbruch & Haus-Sockel-/Gehweg-Übergänge am Hang
- **Status:** `behoben` (Commit `758948e`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Screenshots)
- **Screenshots:**
  - `Screenshots/2026-12-15_03_bordstein-abbruch-haus-gehweg-brechstange.jpg` (Bordstein endet abrupt mitten vor Gehwegplatten; Klinker-Haus schließt links am Hang schräg/unsauber an Gehweg an)
  - `Screenshots/2026-12-15_01_auto-in-hauswand-und-weisses-gras.jpg` (Hausecke/Sockel-Übergang am abfallenden Hang mit Auto darunter)
  - `Screenshots/2026-12-15_04_van-in-hauswand-und-vordachpfosten.jpg` (Haustür sitzt auf hohem Sockel ohne saubere Zugangsstufe/Gelände-Anpassung)
- **Beobachtung:** Bordsteine enden teils unvermittelt, Füllhäuser stehen stellenweise zu nah am Gehweg oder haben Sockel, die nicht exakt zur Haus-Geometrie und zum Hang passen.
- **Bereits identifizierte Ursache im Code:**
  - `WorldCompilerEditor.cs` Z. 1241–1250: `AttachSlopeFoundationPlinth` verwendet hartkodierte Werte (`10.6f, 8.6f`) statt der tatsächlichen Renderer-Bounds des jeweiligen Hausmodells.
  - `BuildCurbsMeshForRoads` (Z. 2009): Aussparungen/Enden schließen ohne saubere Absenkungs-Rampe ab; zudem können Häuser bei starker Straßen-/Hang-Geometrie zu nah an Gehweg-Kanten liegen.
- **Umgesetzter Fix (`758948e`):**
  - `AttachSlopeFoundationPlinth` berechnet Sockel dynamisch aus realen lokalen Erdgeschoss-Mesh-Bounds (`localY <= 1.6f`, Inset `-0,28 m`, bis `minCornerTerrainY - 0,90 m`). `BuildCurbsMeshForRoads` schließt jedes Bordstein-Segment mit sanften `0,85 m`-Absenkungsrampen und geschlossenen Endkappen ab.

---

### BUG-006 · Büsche & Block-Props ohne Hang-Absenkung & Voll-Kollisionsprüfung (Pipeline-Prophylaxe)
- **Status:** `behoben` (Commit `758948e`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-15 (Philipp-Vorgabe + Code-Review) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2)
- **Screenshots / Bezug:** Generelle Realismus-Anforderung (*„ein Busch darf nicht schweben, keine Objekte ineinander“*) + Code-Stellen in `WorldCompilerEditor.cs`.
- **Bereits identifizierte Ursache im Code:**
  - `GardenBush` (Z. 1420), `AllotmentBush` (Z. 1658), `PoiYardBush` (Z. 1783), `InfillBush` (Z. 1870), `GroveBush` (Z. 1949) und `ScatterBush` (Z. 1980) spawnen alle exakt auf `terrain.SampleHeight(...)` ohne Hang-Absenkung (`y - slopeSink`). Zudem prüfen `GroveBush`, `AllotmentBush`, `InfillBush` und `PoiYardBush` nicht einheitlich gegen alle Strukturen/Fahrzeuge.
- **Umgesetzter Fix (`758948e`):**
  - Alle 7 Busch-Spawn-Stellen über den zentralen Helper `TrySpawnBush(...)` vereinheitlicht: exaktes 4-Ecken-OBB-Terrain-Sampling (`minY - 0,14 m`), Wiese-Only-Splat-Prüfung sowie harte OBB-Kollisionsprüfung in `WorldPlacementRegistry`.

---

### BUG-007 · Einzelnes weißes/untexturiertes Grasbüschel neben Haus
- **Status:** `behoben` (Commit `758948e`, Detail-Prefabs entfernt in `08693e7`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-15 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` prüft `detailPrototypes.Length == 0`)
- **Screenshots:**
  - `Screenshots/2026-12-15_01_auto-in-hauswand-und-weisses-gras.jpg` (links neben dem dunklen PKW steht ein knallweißes Grasbüschel direkt neben normal grünem Gras)
- **Beobachtung:** Zwischen normalem dunkelgrünem Gras taucht ein völlig weißes Grasbüschel auf.
- **Identifizierte Ursache & Fix (`758948e`, `08693e7`):** Legacy-`TerrainData.detailPrototypes` (`DetailRenderMode.VertexLit`) spawnten untexturierte weiße Grasbüschel parallel zu `GroundCover_3D`. `td.detailPrototypes` wird jetzt im Compiler geleert, `MapRealismAuditTests` sichert `detailPrototypes.Length == 0` hart ab, und die obsoleten Prefabs `Detail_GrassClump_Autumn.prefab` & `Detail_FernWeed_Clump.prefab` wurden entfernt.

---

### BUG-008 · Schwebendes, losgelöstes schwarzes Teil an der First-Person-Brechstange
- **Status:** `behoben` (Commit `08693e7`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-15 (Bonus-Fund aus Live-Gameplay-Screenshots) · **Verifiziert:** 2026-12-16 (PlayMode Game-View-Screenshot)
- **Screenshots:**
  - `Screenshots/2026-12-15_04_van-in-hauswand-und-vordachpfosten.jpg` (sehr deutlich gegen den hellen Himmel über/links neben dem Brechstangen-Kopf sichtbar)
  - Ebenfalls sichtbar in `03`, `05`, `07`, `08`, `09`
- **Beobachtung:** An der gehaltenen roten First-Person-Brechstange schwebt dauerhaft ein kleiner, geriffelter schwarzer Balken frei in der Luft links neben dem oberen Haken des Werkzeugs.
- **Identifizierte Ursache & Fix (`08693e7`):** In `Tools/Blender/build_characters_and_weapons.py` (`build_fp_crowbar`) hatten die `ClawProng`-Zinken ein falsches Vorzeichen (`rot_x = +0.45` statt `-0.58`) und lagen losgelöst von `ClawNeck2`. Mit verschweißter `ClawBridge` und nach unten verankerten Zinken korrigiert, `WP_Crowbar_Hero.fbx` via `--only-crowbar` neu in Blender 5.0 exportiert und im PlayMode-Game-View verifiziert.

---

### BUG-009 · Veraltetes Sprint-1/2-Startfenster (`ZSE // BUNKER-HUB` Popup) entfernen
- **Status:** `behoben` (Commit `08693e7`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-15 (Philipp) · **Verifiziert:** 2026-12-16 (34/34 PlayMode-/UITK-Tests + Live-Map01-Start)
- **Screenshots:**
  - `Screenshots/2026-12-15_10_veraltetes-legacy-hub-popup.jpg` (altes schwebendes `ZSE // BUNKER-HUB`-Startfenster über der Raid-Szene)
- **Beobachtung:** Das alte Sprint-1/2-Hub-Overlay (`HubAndSummaryOverlay.uxml`) ist seit dem neuen 8-Tab-3D-Bunker (`Hub_Bunker.unity`) komplett überholt, ploppt aber immer noch auf, sobald eine Raid-Map direkt gestartet wird oder ältere Agenten-/PlayMode-Tests laufen.
- **Bereits identifizierte Ursache im Code:**
  - `Assets/_Project/Scripts/Game.Runtime/HubOverlayController.cs` + `Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml` bündeln das veraltete `_hubScreen`-Popup **und** den noch benötigten `_summaryScreen` (Raid-Auswertung nach Exfil/Tod) in einem Controller.
  - Wenn `RaidGameCoordinator` ohne aktiven `ZseGameApp`-Transfer aus `Hub_Bunker` startet (z. B. direkter Map-Start im Editor oder in Tests), öffnet er den Legacy-Hub-Modus.
  - Noch referenziert in: `HubRaidUiTests.cs`, `InfectionUiTests.cs`, `HubRaidSceneTests.cs`, `Milestone3HubAndTransitionPlayModeTests.cs`, `Milestone37ShowcaseDriver.cs`, `Milestone3FoundationBuilder.cs`.
- **Umgesetzter Fix (`08693e7`):**
  - Veraltetes `hub-screen`-Element aus `HubAndSummaryOverlay.uxml` und `HubOverlayController.cs` entfernt (jetzt reines Raid-Summary-Overlay).
  - `RaidGameCoordinator.Start()` startet bei direktem Map-Start sauber direkt in `InRaid` (kein totes Legacy-Popup mehr); regulärer Einstieg erfolgt über `Hub_Bunker.unity`.
  - `HubRaidUiTests.cs`, `InfectionUiTests.cs` (auf echten `HubBunkerUiController`) und `Milestone3HubAndTransitionPlayModeTests.cs` vollständig migriert.

---

### BUG-010 · Alte 70×70 m Prototyp-Map (`Greybox_Bootstrap.unity`) komplett entfernen
- **Status:** `behoben` (Commit `758948e` + `08693e7`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-15 (Philipp) · **Verifiziert:** 2026-12-16 (34/34 PlayMode-Tests + 80/80 EditMode-Tests)
- **Beobachtung:** Die alte Sprint-1/2-Prototyp-Map von Sektor 01 (`Assets/_Project/Scenes/Greybox_Bootstrap.unity`) liegt noch im Projekt und in den Build Settings und wird von Agenten/PlayMode-Tests immer noch geladen, statt die echten 600×600 m Raid-Maps (`Map01_Lindenstrasse.unity` / `Map02_Altstadt.unity`) zu verwenden.
- **Vollständige Fundstellen im Code (vorab gescannt):**
  - **Szene & Build Settings:** `Assets/_Project/Scenes/Greybox_Bootstrap.unity` (+ `.meta`) sowie Eintrag in `ProjectSettings/EditorBuildSettings.asset` (Z. 15).
  - **9 PlayMode-Testdateien:** `BootstrapRuntimeSmokeTests.cs`, `CombatAndNoisePlayModeTests.cs`, `CoopAuthorityPlayModeTests.cs`, `EnemyAiAndNavMeshPlayModeTests.cs`, `ExtractionAndRaidTimerPlayModeTests.cs`, `HubRaidSceneTests.cs`, `InfectionPlayModeTests.cs`, `Milestone36RaidersPlayModeTests.cs`, `Sprint2VisualAndAtmospherePlayModeTests.cs`.
  - **Builder-/Template-Abhängigkeiten:** `Tools/UnityBuilders/WorldCompilerEditor.cs` (Z. 45, nutzt `GreyboxTemplateScenePath` noch als Vorlage für Prefab-/Szene-Basis!), `CharacterOverhaulBuilder.cs` (Z. 43), `Milestone3FoundationBuilder.cs` (Z. 17), `Sprint2VerticalSliceBuilder.cs` (Z. 22).
  - **Config/Tests:** `Assets/_Project/Data/bootstrap_config.json` (`"zoneName": "Greybox_Bootstrap"`), `BootstrapSessionConfig.cs`, `BootstrapSessionStateTests.cs`.
- **Umgesetzter Fix (`758948e`, `08693e7`):**
  - `WorldCompilerEditor.cs` per `CreateCleanRaidSceneFromPrefabs()` komplett von `GreyboxTemplateScenePath` entkoppelt.
  - Alle 9 PlayMode-Tests, `bootstrap_config.json`, `BootstrapSessionConfig.cs`, `BootstrapHud.uxml` und aktive Builder auf `Map01_Lindenstrasse.unity` umgestellt.
  - `Assets/_Project/Scenes/Greybox_Bootstrap.unity` (+ `.meta`) sowie den Build-Settings-Eintrag entfernt und veraltete Sprint-1/2-Builder/Assets im selben Cleanup-Pass sauber bereinigt.

---

### BUG-011 · Bordsteine kreuzen sich an 90°-Kurven mitten auf der Fahrbahn
- **Status:** `behoben` (Commit `c3c5723`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Kurven-Screenshots `[125, 462]` & `[465, 468]`)
- **Identifizierte Ursache:** In `Tools/UnityBuilders/WorldCompilerEditor.cs` (`BuildCurbsMeshForRoads`) übersprang `if (oi == ri) continue;` die Prüfung gegen andere Segmente derselben Straße. An 90°-Polyline-Knicken (`r_siedlungsring_w`, `r_ost_umgehung`, Altstadt-Ringstraßen) liefen beide Bordstein-Segmente ~3,9 m in den Asphalt des Nachbarsegments hinein.
- **Umgesetzter Fix (`c3c5723`):**
  - `BuildCurbsMeshForRoads` auf `stepLen = 1.0f`, durchgehende Offset-Polylines mit abgerundeten Eckbögen (Innenwinkel-Fillet `R = 1,2 m` & Außenwinkel-Kurvenbogen exakt am Fahrbahnrand), Self-Road-Prüfung gegen alle eigenen und fremden Segmente sowie Bogenlängen-genaue `0,85 m`-Absenkungsrampen umgestellt.
  - Neues automatisiertes Audit-Gate in `MapRealismAuditTests.cs`: prüft alle Vertices von `Curbs_AllRoads_3D` gegen `world_master.json` (**0 Vertices** im Fahrbahn-Asphalt). `Map01_Lindenstrasse` & `Map02_Altstadt` neu kompiliert.

---

### BUG-012 · Horizontaler Balkenschatten & Viewmodel-Self-Shadowing im Taschenlampenkegel
- **Status:** `behoben` (Commit `4c8d166`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`PlayerFlashlightSelfShadowPlayModeTests` + Nacht-PlayMode-Screenshot mit 9mm-Pistole)
- **Identifizierte Ursache:** In `Assets/_Project/Prefabs/Player/PlayerRig.prefab` nutzten die Legacy-Greybox-Körper `ForwardVisor` & `CapsuleMesh` `ShadowCastingMode.ShadowsOnly` (`3`), während `PistolHeroMesh` & `CrowbarHeroMesh` `ShadowCastingMode.On` (`1`) aktiv hatten. Beim Nach-unten-Blicken geriet `PlayerFlashlight` hinter `ForwardVisor` (`NearPlane 0,20 m`) und projizierte einen breiten Rechteck-Balken mitten in den Lichtkegel.
- **Umgesetzter Fix (`4c8d166`):**
  - Alle lokalen Renderer auf `PlayerRig.prefab` auf `ShadowCastingMode.Off` gestellt; Legacy-`CapsuleMesh` & `ForwardVisor` zusätzlich per `MeshRenderer.enabled = false` unsichtbar geschaltet (Co-op-Mitspieler behalten ihren regulären 3D-Avatar mit Welt-Schatten).
  - `PlayerFlashlight` sauber vor `CameraTarget` positioniert (`(0.0, -0.05, 0.36)`, `NearPlane = 0.15`, `Bias = 0.04`, `NormalBias = 0.35`, `LightShadows.Soft`), defensiver Runtime-Guard in `PlayerCombatBridge.Awake()` ergänzt und durch den neuen Regressions-Test `PlayerFlashlightSelfShadowPlayModeTests` auf Prefab + beiden Raid-Maps abgesichert.

---

### BUG-013 · Straßenlaternen stehen 90° verdreht und `StreetSpot_*` sitzt am Mast
- **Status:** `behoben` (Commit `c3c5723`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` 2/2 + Tag-/Nacht-Screenshots Lindenstraße)
- **Identifizierte Ursache:** Der Schwanenhals-Ausleger von `Prop_StreetLamp.fbx` liegt in Unity auf der lokalen X-Achse (`-X`), `WorldCompilerEditor.cs` richtete aber lokal `+Z` zur Fahrbahn aus (90° parallel zum Gehweg); zudem saß `StreetSpot_*` bei `(0, 5.2, 0)` direkt am Mastfuß statt unter `LampBulb` (`±1,58 m`).
- **Umgesetzter Fix (`c3c5723`):**
  - `GetStreetLampLocalArmDirection` ermittelt die reale Ausleger-Richtung automatisch aus den oberen Mesh-Vertices (`localY > 5,0 m`), richtet jede Laterne per reinem Y-Yaw exakt zur Straßenmitte aus (`Dot == 1.0f`) und platziert `StreetSpot_*` direkt unter `LampBulb` (`localLampArmDir * 1.58f + Vector3.up * 6.00f`).
  - Neues automatisiertes Audit-Gate in `MapRealismAuditTests.cs`: prüft für **100 %** aller `Lamp_*` & `StreetSpot_*` auf `Map01` & `Map02`, dass der Ausleger mit `Dot > 0.85f` Richtung Straßenmitte zeigt.

---

### BUG-014 · Fehlender Zugangsweg von der Straße/Gehweg zur Haustür (Parzellen-Bungalow)
- **Status:** `offen` · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_01_bungalow-kein-weg-zur-haustuer.jpg` (Flachdach-Bungalow mit Klinker-Vorgartenmauer und breiter Toröffnung: hinter dem Gehweg liegt bis zu den Eingangsstufen der Haustür ausschließlich Wiese)
- **Beobachtung:**
  - Vom Gehweg durch den Vorgartenmauer-Durchgang zur Haustür fehlt ein gepflasterter Zugangsweg (Platten-/Pflasterweg).
  - *Zusatzbeobachtung am selben Hausmodell:* Auch das rechts integrierte Garagentor endet direkt auf Rasen, während die gepflasterte Einfahrt rechts außen am Gebäude vorbeiläuft.
- **Erwartung / Fix-Richtung:** Parzellenhäuser im `WorldCompilerEditor` (Splat-/Pflaster-Pass & ggf. 3D-Wegplatten) mit einem sauberen gepflasterten Zugangsweg vom Gehweg durch die Zaun-/Maueröffnung direkt bis zur Haustür-Position (und bei Häusern mit integrierter Front-Garage einer passend ausgerichteten Garagenzufahrt) ausstatten.

---

### BUG-015 · Mülltonnen-Garagen: unpassende Gehwegplatten-Textur & flache braune Türen
- **Status:** `offen` · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_02_muelltonnen-garage-textur.jpg` (Doppel-Mülltonnenbox im Vorgarten: Korpus zeigt quadratische Gehwegplatten-Fugen, Türen sind flach einfarbig braun)
- **Beobachtung:**
  - Der Betonkörper der Mülltonnen-Garage verwendet dieselbe gefugte Gehwegplatten-Textur wie der Gehweg, wodurch das Prop aussieht wie aus Bodenfliesen zusammengeklebt.
  - Die beiden braunen Türen wirken komplett glatt/untexturiert ohne Holzmaserung, Lamellen/Latten, Lüftungsschlitze oder Abnutzung.
- **Erwartung / Fix-Richtung:** Eigenständiges, stimmiges Material-Set für deutsche Mülltonnenboxen (z. B. **Waschbeton / rauer Fertigbeton** ohne Plattenfugen für den Korpus + **verwitterte Holzlatten oder anthrazit/verzinktes Profilblech mit Griff-/Kantenabnutzung** für die Türen).

---

### BUG-016 · 3D-Bürgersteig schließt nicht bündig an Straße & Einfahrten an (Lücken + Terrain-Splat-Mix)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_03_buergersteig-luecke-zu-strasse-und-einfahrt.jpg` (3D-Gehweg-Stück schwebt als isolierte Platte zwischen zwei gepflasterten Einfahrten; davor/dahinter liegen breite Lücken mit verwaschenem Terrain-Gehweg-Splat und Grasstreifen zwischen Asphalt und Gehweg)
- **Beobachtung:**
  - Zwischen zwei Einfahrten bricht das 3D-Bürgersteig-Segment (`Sidewalks_AllRoads_3D`) deutlich zu früh ab, sodass auf beiden Seiten breite Lücken zur Einfahrtskante entstehen.
  - Gleichzeitig schimmert darunter der gemalte Terrain-Splat-Gehweg durch und entlang der Straßenkante blitzt ein schmaler Grasstreifen zwischen Asphalt und Gehweg/Einfahrt hervor.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - **Beste Lösung (bevorzugt):** Den 3D-Bürgersteig (`Sidewalks_AllRoads_3D` inkl. Bordstein) **lückenlos und bündig bis direkt an die Straßenkante und bis direkt an jede Einfahrtskante** ziehen (sauberer Übergang ohne Lücken, ohne Grasstreifen zwischen Fahrbahn und Gehweg und ohne überstehenden Terrain-Splat).
  - *Alternative nur falls nötig:* Wenn 3D-Bürgersteig-Inseln genutzt werden, darf der Terrain-Untergrund nicht als halb sichtbarer Beton-Splat gemalt werden.

---

### BUG-017 · Getöteter Zombie schwebt nach dem Tod in der Luft
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_04_toter-zombie-schwebt-in-der-luft.jpg` (toter Zombie liegt starr waagerecht ca. 0,8–1,0 m über der Fahrbahn; Schatten liegt deutlich darunter auf dem Asphalt)
- **Beobachtung:**
  - Nachdem ein Zombie getötet wurde, kippt er zwar in die Horizontale, bleibt aber knapp einen Meter über dem Boden in der Luft schweben statt auf dem Asphalt/Terrain aufzuliegen.
- **Vermutete Ursache / Fix-Richtung:** Todes-Fall/Rotation in `ZombieEnemyController` (bzw. `Death`-Animationsclip / Pivot-Offset) kippt den Körper um einen erhöhten Mittelpunkt/Hüft-Offset ohne das Modell/Root sauber auf Bodenhöhe (per Ground-Raycast / Terrain-Höhe + leichter Körper-Halbthickness) abzusenken (und ggf. auch bei Plünderern/`RaiderNpcController` mitprüfen).

---

### BUG-018 · Eingangstreppen & Geländer an Häusern schweben am Hang
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_05_haustuer-treppen-schweben-am-hang.jpg` (beide Haustür-Eingangstreppen inkl. schwarzer Geländerpfosten hängen am abfallenden Gelände frei in der Luft über dem Rasen)
- **Beobachtung:**
  - Während der Haupt-Fundamentsockel (`FoundationPlinth`) des Hauses bis in den Hang hinunterreicht, enden die vorgelagerten Eingangstreppen (und deren Geländerpfosten) exakt auf `localY = 0` und schweben am Hang gut 20–50 cm über dem Boden.
- **Vermutete Ursache / Fix-Richtung:**
  - `AttachSlopeFoundationPlinth` im `WorldCompilerEditor` schrumpft den Sockel per Inset auf den Hauptkörper (ohne die vorgelagerten Treppenstufen), und die FBX-Treppenstufen besitzen keinen tiefen Treppensockel bzw. keine dynamischen Zusatzstufen bis auf Terrain-Höhe.
  - Lösung: Treppen-Unterbau/Treppensockel (oder automatisch generierte Zusatzstufen / tiefere Treppen-Geometrie unter `y = 0`) + Verankerung der Geländerpfosten bis in den Boden sowie Einbezug aller vorspringenden Treppen-Bounds in den Ground-Contact-Audit (`MapRealismAuditTests`).

---

### BUG-019 · Gartenoptimierung: Geschlossene Grundstücks-/Garteneingrenzung mit offenem Gartentor
- **Status:** `offen` · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_06_garten-zaeune-unvollstaendig-ohne-eingrenzung.jpg` (mehrere isolierte Holzlattenzaun-Streifen stehen lose mitten auf einer großen offenen Wiesenfläche ohne geschlossene Parzellengrenzen)
- **Beobachtung:**
  - Hinterhof-/Gartenzäune bilden aktuell nur einzelne, unverbundene Linien auf einer offenen Fläche statt realitätsnah abgeschlossene Grundstücke/Gärten zu formen. Dadurch wirken Picknicktische, Schuppen und Zäune zusammenhanglos in der Landschaft verteilt.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Grundstücks-/Gartenzäune (Holzzaun, Metallzaun oder Hecke) im `WorldCompilerEditor` als **vollständig geschlossene Parzellen-Eingrenzung** rund um den jeweiligen Garten ziehen (sauber an die Hauskanten bzw. Nachbargrundstücke anschließend).
  - Für Durchgang & Gameplay-Fluss statt willkürlicher Lücken ein **erkennbares offenes Gartentor** (Torpfosten + aufgeschwungener Torflügel) pro Garten einbauen.

---

### BUG-020 · Parzellenhaus am Hang zu tief gesetzt (Terrain begräbt Eingang & Erdgeschoss)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_07_haus-im-hang-versunken-eingang-verschuetttet.jpg` (ansteigendes Gras-Terrain schneidet diagonal durch das Eingangspodest, den unteren Bereich der Haustür, das Geländer und die rechte Außenwand)
- **Beobachtung:**
  - Bei Parzellenhäusern am Hang wird die Haus-Höhe nicht hoch genug über dem höchsten Terrain-Punkt des Footprints gesetzt (oder kein passendes Flat-Pad im Terrain geglättet). Dadurch ragt das Gelände auf der bergseitigen Hälfte quer in Haustür, Podest und Erdgeschoss hinein.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Haus-`Y` immer mindestens auf **`maxTerrainHeight` über alle 4 Ecken + Eingangsbereich** (plus Puffer `>= +0,10 m`) setzen **oder** für Parzellenhäuser ein sauberes Terrain-Flat-Pad in die Heightmap brennen — und den Fundamentsockel (`FoundationPlinth`) inkl. Eingangstreppen (`BUG-018`) talseitig tief genug nach unten ziehen.
  - Zusätzlich im `MapRealismAuditTests` ein **No-Buried-House-Gate** ergänzen (`houseBaseY >= maxFootprintTerrainY`), damit kein Haus mehr im Hang versinkt.

---

### BUG-021 · Gartenhütten-Tür: tiefschwarze, unpassende Textur überarbeiten
- **Status:** `offen` · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_08_gartenhuette-tuer-textur-schwarz.jpg` (Holz-Gartenhütte/Schuppen mit fast komplett schwarzer, 4-geteilter Türfläche ohne erkennbare Holzmaserung, Griff oder Scharniere)
- **Beobachtung:**
  - Die Tür der kleinen Gartenhütten/Schuppen wirkt durch ein viel zu dunkles Material mit Kreuzfuge wie eine schwarze Metall-/Kühlhausplatte statt wie eine echte Holztür.
- **Erwartung / Fix-Richtung:** Eigenständige, klar lesbare **Schuppen-Holztür-Textur** (verwitterte Holzbretter in leicht abgesetztem Holz- oder ausgeblichenem Farbton mit sichtbarer Maserung, Z-Strebe/Rahmen, Metall-Scharnieren & Klinke/Riegel; optional auch den dunklen Fensterladen leicht aufhellen).

---

### BUG-022 · Innentüren öffnen in enge Flure/Treppenhäuser statt logisch in den Raum (Tür-Audit)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_09_innentuer-oeffnet-in-treppenflur-und-blockiert.jpg` (Innentür am oberen Treppenabsatz schwingt nach außen mitten in den gefliesten Treppenflur bis kurz vor das Treppengeländer und versperrt den Weg nach oben)
- **Beobachtung:**
  - Die geöffnete Innentür am oberen Treppenpodest schwingt in den schmalen Flur/Treppenbereich statt nach innen in das Zimmer (wo ausreichend Platz hinter der Wand ist) und blockiert dadurch den Durchgang beim Hochkommen.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Konkrete Tür auf die andere Rahmenseite umhängen bzw. **in den Raum hinein** öffnen lassen, wo Platz ist und sie den Treppenflur nicht blockiert.
  - **Systematischer Tür-Audit über alle begehbaren Gebäude (`Map01`, `Map02` & Grundriss-Generator `build_sector_floorplans.py` / `WorldCompilerEditor.cs`):**
    1. Prüfen, dass **alle Innentüren** logisch in den jeweiligen Raum (weg von Fluren, Treppenhäusern & Laufwegen) und möglichst an eine freie Innenwand aufschwingen.
    2. Sicherstellen, dass kein geöffnetes Türblatt einen Durchgang, Treppenabgang, Möbelstück oder die Navigation/Begehbarkeit (Spieler & NavMesh-KI) blockiert — idealerweise als automatisiertes Audit-Gate.

---

### BUG-023 · Betten unlogisch hintereinander platziert & clippen in Zimmerwand (Möbel-Layout-Audit)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_10_betten-in-wand-und-weisser-strich-boden.jpg` (zwei Einzelbetten stehen Kopf-an-Fuß hintereinander an der Rückwand; das rechte Bett schneidet mit dem Fußende tief in die rechte Innenwand)
- **Beobachtung:**
  - Zwei Einzelbetten wurden längs hintereinander aufgereiht, sodass das Kopfteil des zweiten Betts direkt gegen das Fußende des ersten stößt und das Fußende rechts komplett in der Wand verschwindet.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Schlafzimmer-Möblierung realistisch ausrichten: **Kopfteil immer sauber an der Wand** (Einzel- oder **Doppelbett** quer in den Raum hinein stehend, mit begehbarem Seitenabstand) — niemals längs hintereinander in die Wand hinein.
  - Alle Innenraum-Möbel (`WorldCompilerEditor` / `build_sector_floorplans.py`) über alle begehbaren Gebäude gegen reale Raum-/Wand-Bounds prüfen und per Interior-Wall-Clipping-Audit (`0 Möbel-in-Wand-Überschneidungen`) absichern.

---

### BUG-024 · Weißer Strich/Balken auf Holzboden im Obergeschoss (+ Klinker-Naht in Wandecke)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_10_betten-in-wand-und-weisser-strich-boden.jpg` (hellgrauer/weißer Streifen verläuft quer über das Holzparkett im unteren Bildbereich; zudem blitzt oben rechts in der Putz-Wandecke ein schmaler Streifen roter Außenklinker durch)
- **Beobachtung:**
  - Mitten durch den Holzfußboden eines Obergeschoss-Zimmers zieht sich ein auffälliger weißer/hellgrauer Balken/Strich.
  - *Zusatzbeobachtung im selben Raum:* In der inneren Raumecke (rechts hinter dem Bett) schimmert senkrecht die rote Außen-Klinkertextur durch die Fuge zwischen den Putzwänden.
- **Vermutete Ursache / Fix-Richtung:**
  - Alle begehbaren Mehrstock-Gebäude im `WorldCompilerEditor` / Modulkit prüfen: vermutlich ragt die Oberkante einer darunterliegenden **EG-Innenwand** (oder ein falsch platziertes Fußleisten-/Deckenmodul) leicht über die OG-Bodenfläche (`y + epsilon`) hinaus. EG-Wandhöhe bzw. OG-Bodenhöhe sauber aufeinander abstimmen und Wand-Ecküberlappungen gegen durchblitzenden Außenklinker schließen.

---

### BUG-025 · Offene/einseitige Dach-Geometrie (Backface-Culling & fehlender Dachabschluss)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_11_dach-backface-culling-und-offene-flaeche.jpg` (Haus mit grauem Putz-Giebel: vordere/seitliche Dachfläche ist von unten durch Backface-Culling unsichtbar; die braune Dachspitze oben wirkt dadurch frei schwebend mit freiem Blick in den Himmel zwischen Giebel und First)
- **Beobachtung:**
  - Bei der Dachkonstruktion (hier am Krüppelwalm-/Satteldach) kann man von unten durch einseitige oder falsch orientierte Dachflächen bzw. fehlende Dachuntersichten hindurchschauen. Es entstehen unsichtbare Löcher, sodass Dachüberstand und Firstbalken scheinbar in der Luft schweben.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Alle Gebäude- & prozeduralen Dach-Builder (Blender-Haus-FBXs **und** prozedurale POI-Dächer im `WorldCompilerEditor`) auf **vollständig geschlossene, wasserdichte Dach-Solids** mit korrekter Winding-Order/Außen-Normalen, geschlossener **Dachuntersicht (Soffit/Traufkasten)**, Ortgang und bündigem Giebel-Anschluss prüfen und korrigieren.
  - Optional im Audit-Test auf invertierte Normalen / offene Dachkanten (bzw. ungeschlossene Dach-Meshes) prüfen.

---

### BUG-026 · Abgestellte Autos: keine abstehenden „offenen“ Türen (vorerst alle Türen sauber geschlossen)
- **Status:** `offen` · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_12_auto-offene-tuer-auf-massiver-karosserie.jpg` (grauer PKW `OE · ZS 412`: links steht eine Türklappe weit ab, dahinter ist die Karosserie aber massiv geschlossen; zudem zeigen Heck- und Seitenscheiben eine gestreifte Haus-Jalousien-/Rolladen-Textur)
- **Beobachtung:**
  - Beim verlassenen Fahrzeugmodell steht eine „geöffnete“ Fahrertür seitlich ab, obwohl das Auto gar keine echte Türöffnung bzw. keinen modellierten Innenraum dahinter hat — das wirkt wie ein abgebrochenes/fehlerhaft schwebendes Bauteil.
  - *Zusatzbeobachtung:* Die Scheiben dieses Fahrzeugmodells nutzen eine gestreifte Fenster-/Rolladen-Textur statt sauberem dunklem Autoglas.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - Alle abgestellten Fahrzeuge vorerst mit **sauber geschlossenen Türen** bauen (geöffnete/interaktive Autotüren ggf. erst später als eigenes sauberes Feature mit echtem Innenraum) und das Scheibenmaterial bei diesem Modell auf einheitliches dunkles Autoglas korrigieren.

---

### BUG-027 · Vorgartenmauer blockiert Garagentor (keine zufahrbare Einfahrt vor Garagen)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_13_mauer-blockiert-garagentor-ohne-einfahrt.jpg` (Flachdach-Bungalow mit braunem Garagentor rechts: direkt davor läuft eine geschlossene Klinker-Vorgartenmauer am Gehweg entlang, dazwischen nur Wiese — kein Auto kann die Garage anfahren)
  - Siehe auch `Screenshots/2026-12-16_01_bungalow-kein-weg-zur-haustuer.jpg` (`BUG-014`)
- **Beobachtung:**
  - Bei Häusern mit integrierter Garage (und ggf. freistehenden Garagen/Carports) werden Vorgartenmauer/-zaun und seitliche Einfahrt ohne Bezug zur tatsächlichen Garagentor-Position generiert. Dadurch steht eine Mauer quer vor der Garage und vor dem Tor liegt Rasen statt Pflaster.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - **Verbindliche Garagen-Zufahrts-Regel:** Für jedes Gebäude mit Garage (integriert oder freistehend) die reale Garagentor-Position/-Richtung als Metadatum hinterlegen und im `WorldCompilerEditor` zwingend:
    1. eine **durchgehende gepflasterte Einfahrt** vom Garagentor bis zur Straße erzeugen (inkl. abgesenktem Bordstein / bündigem Gehweg-Anschluss aus `BUG-016`),
    2. **Zaun, Mauer, Hecke, Laternen, Bäume & Mülltonnenboxen** im kompletten Zufahrtskorridor aussparen (0 blockierte Garagen),
    3. kombiniert mit `BUG-014` zusätzlich den schmalen Fußweg zur Haustür sauber anschließen.

---

### BUG-028 · Loot-Kiste / Innenraum-Prop blockiert Türdurchgang (Gameplay-Blocker)
- **Status:** `offen` · **Priorität:** `P0 (Kritisch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Screenshots/2026-12-16_14_lootkiste-blockiert-tuerdurchgang.jpg` (dunkle Loot-Kiste steht direkt zentral vor einer geöffneten Innentür und versperrt den kompletten Durchgang ins Nebenzimmer)
- **Beobachtung:**
  - Eine solide Loot-Kiste wurde unmittelbar vor dem Türrahmen gespawnt, sodass der Spieler nicht durch die Tür laufen kann.
- **Erwartung / Fix-Richtung (Philipp-Vorgabe):**
  - **Harte Doorway-Clearance-Regel in `build_sector_floorplans.py` & `WorldCompilerEditor.cs`:** Rund um **jede** Außen- und Innentür (beidseitig vor/hinter der Türöffnung, mind. `1,6 m × 1,8 m` Freiraum inkl. Tür-Schwenkbereich aus `BUG-022` sowie Treppen-An-/Austritte) eine verbindliche **No-Spawn-Sperrzone** definieren — dort dürfen weder Loot-Kisten noch Möbel oder Deko-Props platziert werden (stattdessen gezielt an freien Wänden/Raumecken).
  - **Automatisierter Audit-Test (`MapRealismAuditTests`):** Prüft über alle begehbaren Gebäude, dass **0** Props/Loot-Kisten in einer Tür-/Treppen-Freihaltezone liegen.

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
