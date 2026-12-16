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
| **BUG-014** | P2 | Map-Realismus / Parzellen | Gepflasterter Zugangsweg vom Gehweg/Mauer-Durchgang zur Haustür fehlt (und integrierte Bungalow-Garage mündet auf Wiese) | `behoben` | `6ffb0ed` | `2026-12-16_01` → `Pass2_Verify/01` |
| **BUG-015** | P2 | Material / Props | Mülltonnen-Garagen nutzen gefugte Gehwegplatten-Textur am Korpus und komplett flache, einfarbig braune Türen | `behoben` | `Pass-2 (#4)` | `2026-12-16_02` → `Pass2_Verify/05` |
| **BUG-016** | P1 | Straßenbau / Gehwege | 3D-Bürgersteig endet zu früh mit großen Lücken zu Einfahrten & Straßenkante; Terrain-Splat-Gehweg & Rasen blitzen unsauber hervor | `behoben` | `6ffb0ed` | `2026-12-16_03` → `Pass2_Verify/02` |
| **BUG-017** | P1 | Gegner / Animation | Getöteter Zombie schwebt nach dem Tod waagerecht ca. 0,8–1,0 m über dem Boden statt auf dem Boden zu liegen | `behoben` | `b00dacf` | `2026-12-16_04` → `Pass2_Verify/12` |
| **BUG-018** | P1 | Hang / Gebäude | Eingangstreppen und Geländerpfosten an Parzellen-/Reihenhäusern schweben am Hang frei über dem Rasen | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_05` → `Pass2_Verify/03` |
| **BUG-019** | P2 | Map-Realismus / Gärten | Zäune stehen als isolierte Einzelstreifen auf offener Wiese statt Gärten geschlossen einzugrenzen (mit offenem Gartentor) | `behoben` | `6ffb0ed` | `2026-12-16_06` → `Pass2_Verify/04` |
| **BUG-020** | P1 | Hang / Gebäude | Parzellenhaus sitzt am Hang zu tief: Terrain schneidet quer durch Eingangspodest, Haustür, Geländer & Erdgeschoss-Wand | `behoben` | `6ffb0ed` | `2026-12-16_07` → `Pass2_Verify/03` |
| **BUG-021** | P2 | Material / Props | Tür der kleinen Holz-Gartenhütten wirkt wie eine tiefschwarze, gekachelte Platte ohne Holztür-Struktur/Beschläge | `behoben` | `Pass-2 (#4)` | `2026-12-16_08` → `Pass2_Verify/06` |
| **BUG-022** | P1 | Gebäude / Innenräume | Innentür öffnet unlogisch in den engen Treppenflur und versperrt den Weg (systematischer Tür-Öffnungs- & Durchgangs-Check nötig) | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_09` → `Pass2_Verify/09` |
| **BUG-023** | P1 | Gebäude / Einrichtung | Betten im Schlafzimmer stehen unnatürlich hintereinander und clippen tief in die Seitenwand (Kopfteil an Wand / Doppelbetten + Möbel-Audit) | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_10` → `Pass2_Verify/10` |
| **BUG-024** | P1 | Gebäude / Modulbau | Weißer Balken/Strich ragt quer aus dem Holzboden im Obergeschoss (vermutlich EG-Wand-Oberkante/Decken-Überstand) + Klinker-Eckspalt | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_10` → `Pass2_Verify/10` |
| **BUG-025** | P1 | Gebäude / Dach-Mesh | Dachflächen/-überstände sind einseitig/invertiert (Backface-Culling): von unten schaut man durchs Dach in den Himmel, Dachspitze schwebt scheinbar frei | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_11` → `Pass2_Verify/08` |
| **BUG-026** | P2 | Props / Fahrzeuge | Abgestelltes Auto (`Prop_AbandonedCar`) hat eine abstehende „offene“ Tür vor massiver Karosserie (+ Haus-Rolladen-Textur auf Autoscheiben) | `behoben` | `Pass-2 (#4)` | `2026-12-16_12` → `Pass2_Verify/07` |
| **BUG-027** | P1 | Map-Realismus / Parzellen | Vorgartenmauer/-zaun verläuft durchgehend direkt vor integriertem Garagentor; keine gepflasterte Garageneinfahrt zur Straße | `behoben` | `6ffb0ed` | `2026-12-16_13` → `Pass2_Verify/01` |
| **BUG-028** | P0 | Gebäude / Gameplay-Blocker | Loot-Kiste spawnt mitten vor Innentür und blockiert den Durchgang komplett (harte Doorway-Clearance-Sperrzone nötig) | `behoben` | `b2db7d4` + `6ffb0ed` | `2026-12-16_14` → `Pass2_Verify/11` |
| **BUG-029** | P1 | Gegner / NavMesh / Innenräume | Zombie spawnt/steht oben auf einem Bett (`Prop_DoubleBed_V3`) und sitzt dort ohne Weg zum Boden fest | `fix implementiert (M4.3-Verifikation ausstehend)` | — | `2026-12-16_15` |
| **BUG-030** | P1 | Hub-UI / Layout (UITK) | Header im `CRAFTING`-Tab wird vertikal gequetscht (`CRAFTING-REZEPTE` schneidet Trennlinie, Status-Pills unten abgeschnitten) | `offen` | — | `2026-12-16_16` |
| **BUG-031** | P1 | Gebäude / Architektur | Balkone am 3-stöckigen Mehrfamilienhaus (`Env_Suburb_MultiFamily_3F`) haben keine Balkontüren; Seitengeländer schneiden mitten in die Fenster | `offen` | — | `2026-12-16_17` |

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
- **Status:** `behoben` (Commit `6ffb0ed`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check K + `Pass2_Verify/01`)
- **Umgesetzter Fix (`6ffb0ed`):** `GetBuildingAccessMetadata` hinterlegt exakte lokale Haustür-Positionen für alle 12 v3-Gebäude; `BuildSharpSurfaceMeshes` generiert `Walkways_Pavers_3D` + `Walkways_Edging_3D` (`1,44 m` breit, `MeshCollider`) bündig vom Gehweg durch die Zaunöffnung bis zu den Haustürstufen (inkl. Gras-/Prop-Ausschluss).

---

### BUG-015 · Mülltonnen-Garagen: unpassende Gehwegplatten-Textur & flache braune Türen
- **Status:** `behoben` (Pass 2, Commit 4) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check L + `Pass2_Verify/05`)
- **Umgesetzter Fix:** `Prop_TrashBinEnclosure_V3.fbx` in Blender neu aufgebaut mit fugenlosem Wasch-/Fertigbeton (`Mat_PrecastConcrete_Box`), Zink-Tropfkante und zwei 3D-Lattenholztüren (`Mat_TrashBox_DoorWood`) inkl. Stahlrahmen, Bändern und Griffen (0 neue VRAM-Texturen).

---

### BUG-016 · 3D-Bürgersteig schließt nicht bündig an Straße & Einfahrten an (Lücken + Terrain-Splat-Mix)
- **Status:** `behoben` (Commit `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check C + `Pass2_Verify/02`)
- **Umgesetzter Fix (`6ffb0ed`):** `Sidewalks_AllRoads_3D` auf `innerOff = halfW + 0.02f` bündig bis zur Fahrbahnkante gezogen (unter `Curbs_AllRoads_3D`), `0,45 m`-Sampling + 6-stufige Binärsuche für `0,00 m`-Lücke an jeder Einfahrtskante, engere Bordstein-Absenkung (`0,55 m` Rampe) und sauberes Entfernen überstehender Beton-Splats jenseits von `LawnEdging_AllRoads_3D`.

---

### BUG-017 · Getöteter Zombie schwebt nach dem Tod in der Luft
- **Status:** `behoben` (Commit `b00dacf`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`ZombieDeathGroundContactPlayModeTests` 42/42 + `Pass2_Verify/12`)
- **Umgesetzter Fix (`b00dacf`):** `EnemyCorpseGroundingHelper` in `ZombieEnemyController.LateUpdate()` und `RaiderEnemyController.LateUpdate()` integriert (2-Punkt-`RaycastNonAlloc` + Terrain-Fallback, Hang-Neigung ±28°, Nivellierung der Körperachse + präzises Absenken von Hüfte/Torso auf `groundY + 0,095 m`). Abgesichert durch den neuen PlayMode-Test `ZombieDeathGroundContactPlayModeTests`.

---

### BUG-018 · Eingangstreppen & Geländer an Häusern schweben am Hang
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check J + `Pass2_Verify/03`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** `SKIRT_DEPTH` in `build_suburb_buildings_v3.py` auf `2,80 m` erhöht; `add_entrance` zieht jede Eingangsstufe massiv bis `-2,80 m` in den Hang und verankert Geländerpfosten im Treppensockel.

---

### BUG-019 · Gartenoptimierung: Geschlossene Grundstücks-/Garteneingrenzung mit offenem Gartentor
- **Status:** `behoben` (Commit `6ffb0ed`) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check L + `Pass2_Verify/04`)
- **Umgesetzter Fix (`6ffb0ed`):** Neues begehbares Modul `Prop_GardenGate_Open_4m.fbx` (Pfosten + 108° aufgeschwungener Torflügel, `1,56 m` Durchgang mit exaktem `MeshCollider`); Parzellen-Hinterhöfe, Schrebergärten und Blockgärten erhalten geschlossene 4-seitige Einfriedungen mit je 1 offenem Gartentor; lose `HedgeRow_*`-Sticks auf offener Wiese durch organische Buschgruppen ersetzt.

---

### BUG-020 · Parzellenhaus am Hang zu tief gesetzt (Terrain begräbt Eingang & Erdgeschoss)
- **Status:** `behoben` (Commit `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check J + `Pass2_Verify/03`)
- **Umgesetzter Fix (`6ffb0ed`):** 9-Punkt-Footprint-Sampling (`SampleObbFootprintMinMaxHeights`) für alle `ParcelHouse_*` und `CourtyardInfill_*`, Ablehnung von Steilhängen `> 1,95 m` und Basis-Höhe `hy = maxH + 0.12f` (abgesichert durch No-Buried-House-Gate Check J).

---

### BUG-021 · Gartenhütten-Tür: tiefschwarze, unpassende Textur überarbeiten
- **Status:** `behoben` (Pass 2, Commit 4) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check L + `Pass2_Verify/06`)
- **Umgesetzter Fix:** `Prop_GardenShed.fbx` mit 5 gefasten verwitterten Holzbrettern (`Mat_ShedDoorWood`), Querriegeln, Z-Strebe, Eisen-Langbändern, Türklinke und aufgehelltem Holz-Fensterladen neu modelliert.

---

### BUG-022 · Innentüren öffnen in enge Flure/Treppenhäuser statt logisch in den Raum (Tür-Audit)
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check H + `Pass2_Verify/09`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** Systematischer Tür-Schwenk-Solver (`ShouldInteriorDoorSwingIntoCellA` + `ChooseOptimalDoorJamb`) in `WorldCompilerEditor.cs`: Innentüren schwingen niemals in Flure/Treppenhäuser, sondern ~86° in den Zielraum gegen eine freie Seitenwand (0 Kollisionen mit Treppen/Geländern in Check H).

---

### BUG-023 · Betten unlogisch hintereinander platziert & clippen in Zimmerwand (Möbel-Layout-Audit)
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check I + `Pass2_Verify/10`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** `Prop_Bed_V3.fbx` mit Kopfteil an Blender `+Y` (wandseitig) korrigiert und neues Doppelbett `Prop_DoubleBed_V3.fbx` ergänzt; `PopulateSafeGenericInteriorProps` erzwingt max. 1 Bett pro Schlafzimmer, reale Modelltiefen-Offsets, `>= 0,45 m` Fußraum und `IsLocalFootprintInsideRoom` (0 Wand-Clipping in Check I).

---

### BUG-024 · Weißer Strich/Balken auf Holzboden im Obergeschoss (+ Klinker-Naht in Wandecke)
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass2_Verify/10`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** Innenwände (`Mod_Wall_Int_*`) und Innenputz-Lagen der Außenwände auf `FH - 0,08 m` (`3,42 m`, bündig in der Deckenplatte) gekürzt; äußere Eckpfeiler (`Mod_CornerPillar_*`) auf `WT_EXT` (`0,28 m`) verschlankt und `±0,03 m` nach außen versetzt (0 Boden-Striche, 0 Klinker-Eckspalte).

---

### BUG-025 · Offene/einseitige Dach-Geometrie (Backface-Culling & fehlender Dachabschluss)
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check L + `Pass2_Verify/08`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** `HalfHipRoof` in `build_suburb_buildings_v3.py` als 100 % wasserdichtes Manifold-Solid mit Ortgang-Kappen, Traufkasten (`HalfHipFascia`) und strengem Signed-Volume-Assert neu gebaut; prozedurale POI-Dächer (`BuildProceduralPoiRoof`) für beide First-Ausrichtungen (`ridgeAlongX`/`!ridgeAlongX`) inkl. geschlossener Untersichten und Pultdach-Dicke korrigiert.

---

### BUG-026 · Abgestellte Autos: keine abstehenden „offenen“ Türen (vorerst alle Türen sauber geschlossen)
- **Status:** `behoben` (Pass 2, Commit 4) · **Priorität:** `P2 (Mittel)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check L + `Pass2_Verify/07`)
- **Umgesetzter Fix:** Offene Fahrertür auf `Prop_Veh_Hatchback_V3_Ajar.fbx` entfernt und aus dem Spawn-Pool gestrichen; alle Fahrzeuge (`V3/Vehicles/*`, `V2`, `Prop_AbandonedCar.fbx`) auf sauberes dunkles Autoglas (`Mat_VehicleGlass_Dark`, 0 Haus-Rolladen-Streifen) umgestellt.

---

### BUG-027 · Vorgartenmauer blockiert Garagentor (keine zufahrbare Einfahrt vor Garagen)
- **Status:** `behoben` (Commit `6ffb0ed`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check K + `Pass2_Verify/01`)
- **Umgesetzter Fix (`6ffb0ed`):** `GetBuildingAccessMetadata` hinterlegt lokale Garagentor-Positionen aller Garagen-Archetypen (`Bungalow_70s`, `GarageRow`, `WorkshopHall`, `BarnOrUtility`); `WorldCompilerEditor` baut zwingend eine durchgehende gepflasterte Einfahrt vom Tor bis zur Straße und spart Mauern, Zäune, Hecken, Laternen, Bäume und Mülltonnenboxen im gesamten Zufahrtskorridor aus (0 blockierte Garagen in Check K).

---

### BUG-028 · Loot-Kiste / Innenraum-Prop blockiert Türdurchgang (Gameplay-Blocker)
- **Status:** `behoben` (Commits `b2db7d4`, `6ffb0ed`) · **Priorität:** `P0 (Kritisch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`test_worldgen.py` 10/10 + `MapRealismAuditTests` Check E & G + `Pass2_Verify/11`)
- **Umgesetzter Fix (`b2db7d4`, `6ffb0ed`):** Beidseitige `DoorClearanceZone` & Treppen-Freihaltung in `validate_floorplan.py`, `build_sector_floorplans.py` (Anker in `arztpraxis_nord` & `pfarrheim_ost` an freie Raumecken verlegt) und `WorldCompilerEditor.cs` (`ResolveSafeLootAnchorLocalPos` + `IsLocalBoxBlockedByDoorsOrStairs` + radiale `>= 1,18 m`-Türscharnier-Sperrzone). Abgesichert durch `MapRealismAuditTests` Check E & G (0 blockierte Durchgänge auf allen 20 POIs).

---

### BUG-029 · Zombie spawnt/steht auf Bett und kann sich nicht herunterbewegen
- **Status:** `fix implementiert (M4.3-Verifikation nach Map-Rebuild ausstehend)` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_15_zombie-steckt-auf-bett-fest.jpg`
- **Beobachtung:** Ein Walker-Zombie steht in einem Schlafzimmer direkt oben auf dem Doppelbett (`Prop_DoubleBed_V3`, am Kopfende/Kissen) und ist dort gefangen — er kann sich vom Bett nicht mehr auf den Zimmerboden herunterbewegen.
- **Identifizierte Ursache:**
  1. Flache Innenraum-Möbel (`Prop_DoubleBed_V3`, `Prop_Bed_V3`, Tische, Schreibtische, Theken, Sofas, Kisten) hatten begehbare horizontale Collider-Oberflächen ohne `NavMeshModifier` (`Not Walkable`), sodass beim `NavMeshSurface`-Bake isolierte NavMesh-Inseln oben auf dem Möbelstück entstanden.
  2. Beim dynamischen Gegner-Spawn in Räumen (`BuildingEnemySpawnZone`) fehlten Bodenhöhen-Validierung (`|hit.y - roomFloorY| <= 0,25 m`), Möbel-Collider-Ausschluss und Pfadprüfung (`NavMeshPathStatus.PathComplete`).
- **Umgesetzter Fix (M4.3 Part B — vor Map-Rebuild & Verifikation):**
  1. **`Tools/UnityBuilders/WorldCompilerEditor.cs`:** `MarkNotWalkableNavMeshModifier` setzt systematisch `NavMeshModifier` (`overrideArea = true`, `area = Not Walkable [1]`, `applyToChildren = true`) auf **alle** soliden Innenraum-Möbel (`PopulateSafeGenericInteriorProps` + `PopulatePharmacyInteriorProps`) sowie alle `Loot_*`-Kisten (`SpawnLootCrateFromAnchor`); `BakeLargeMapNavMesh` ruft vor `BuildNavMesh()` `Physics.SyncTransforms()` auf. Türen, Treppen und Bodenplatten bleiben unangetastet.
  2. **`Assets/_Project/Scripts/Game.Runtime/BuildingEnemySpawnZone.cs`:** `TryValidateSpawnCandidate` + `RespawnForNewRaid` härten das dynamische Raum-Sampling (0-GC): Prüfung auf `|navHit.position.y - roomFloorY| <= 0,25 m`, horizontaler Möbel-Ausschluss via `Physics.OverlapCapsuleNonAlloc` + gecachten `InteriorProps`/`InteriorLoot`-Bounds und Pfadprüfung (`NavMesh.CalculatePath == PathComplete`) zum Raum-Anker (inkl. deterministischem Floor-Fallback nach Jitter).
  3. **Automatisierte Absicherung:** Neuer EditMode-Audit **Check M** in `MapRealismAuditTests.cs` (prüft `NavMeshModifier: Not Walkable` auf allen Möbeln/Kisten sowie **0** begehbare NavMesh-Inseln auf Möbel-Oberflächen auf `Map01` & `Map02`) + neuer PlayMode-Test `Milestone43Bug029SpawnNavMeshPlayModeTests.cs` (synthetische erhöhte Bett-Insel-Ablehnung + 10/10 Gebäude auf `Map01` & `Map02`).

---

### BUG-030 · Hub-UI Header wird vertikal zusammengedrückt (`CRAFTING`-Tab & ScrollView-Geschwister)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_16_hub-crafting-header-ui-wegdruecken.png`
- **Beobachtung:** Im Hub-Tab `CRAFTING` (linke Spalte `BUNKER-WERKSTATT // HERSTELLUNG`) drückt sich die Kopfzeile vertikal zusammen:
  - Die Überschrift `CRAFTING-REZEPTE` rutscht direkt auf/über die untere Trennlinie.
  - Die drei rechten Status-Pills (`WERKBANK ST. 1`, `MEDBAY ST. 1`, `FREI: 104/120`) sind vertikal gestaucht, sodass ihr Text gegen den unteren Rand gedrückt und abgeschnitten wird.
- **Bereits identifizierte Ursache im Code:**
  - `Assets/_Project/UI/Hub/HubBunkerScreen.uxml` (Z. 813–833) & `Assets/_Project/UI/Hub/HubBunkerScreen.uss`:
    1. In `.split-col-60` (Spalte mit fester Höhe aus `.split-two-col { height: 100%; }`) stehen drei Flex-Kinder untereinander: `.panel-header-row`, `.econ-feedback-banner` (`flex-shrink: 0;` in Z. 2805) und `.trade-scroll` (`ScrollView`).
    2. **`.panel-header-row`** (Z. 68–76) setzt **kein `flex-shrink: 0;`** (Yoga-Standard ist `flex-shrink: 1`).
    3. **`.trade-scroll`** (Z. 3096–3098) hat nur `flex-grow: 1;` **ohne `min-height: 0;` und ohne `flex-basis: 0;`**. Da die Rezeptliste (`Assets/_Project/Data/bunker_and_crafting.json`) in Sprint 4 auf **14 Rezepte** gewachsen ist, meldet der `ScrollView` seine volle Inhaltshöhe als Basisgröße → Yoga staucht alle Geschwister mit `flex-shrink: 1`, also `.panel-header-row` (und damit Überschrift + `.micro-pill`-Badges).
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - `.panel-header-row` (und `.micro-pill` / `.header-pill-group`) fest mit `flex-shrink: 0;` schützen (`-unity-text-align: middle-center;` auf `.micro-pill` prüfen).
  - Alle vertikalen `ScrollView`-Klassen in `HubBunkerScreen.uss` (`.trade-scroll`, `.stash-scroll`, `.loadout-right-scroll`, `.profile-list-scroll`, `.char-bonuses-scroll`) auf `flex-grow: 1; flex-basis: 0; min-height: 0;` härten und alle 8 Hub-Tabs auf ähnliche Flex-Stauchungen prüfen.
  - Automatisierter UITK-PlayMode-Regressions-Test (`worldBound`-Overlap-/Clipping-Prüfung für Header, Pills & Banner über alle 8 Hub-Tabs).

---

### BUG-031 · Mehrfamilienhaus-Balkone ohne Balkontür & Geländer clippen in Fenster (`Env_Suburb_MultiFamily_3F`)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_17_balkone-keine-balkontuer-gelaender-in-fenster.jpg`
- **Beobachtung:** Am 3-stöckigen Mehrfamilienhaus (`Env_Suburb_MultiFamily_3F`) fehlen an allen 4 Balkonen im 1. und 2. OG die Balkontüren — hinter jedem Balkon befinden sich lediglich zwei normale Brüstungsfenster. Zusätzlich stimmen Breite und Proportionen nicht: die seitlichen Balkongeländer enden mitten in den Fensterscheiben statt an der Hauswand.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/Blender/build_suburb_buildings_v3.py` (`build_05_suburb_multifamily_3f`, Z. 748–792 & `add_balcony`, Z. 487–505):
    1. **Keine Balkontür (Z. 776–783):** Alle 3 Stockwerke (`fi in range(3)`) setzen identische Standard-Fenster (`add_window(..., fz + 1.42, w=1.42, h=1.38)` bei `sx = -4.6, -2.5, 2.5, 4.6`), ohne auf `fi >= 1` eine bodentiefe Balkontür zu verbauen.
    2. **Mathematischer Breiten-/Positions-Fehler:** Die beiden Fenster pro Flügel spannen auf X von `[-5.31, -1.79]` bzw. `[+1.79, +5.31]` (Gesamtbreite **`3,52 m`**, Mitte `±3,55 m`), der Balkon sitzt aber bei `±3,60 m` mit nur **`w = 3,20 m`** (`[-5.20, -2.00]` / `[+2.00, +5.20]`). Dadurch laufen `BalcSideL` (`-5.16`) und `BalcSideR` (`-2.04`) **15–25 cm mitten in beide Fensterscheiben**.
    3. **Proportion & Konstruktion:** Die normale Fenster-Brüstung (`fz + 0.73 m`) liegt unterhalb des Geländer-Handlaufs (`fz + 1.08 m`), wodurch das Geländer quer über die Scheiben schneidet; zudem fehlen an `add_balcony` seitliche Mittelstreben/Wandpfosten.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - Echten `add_balcony_door(...)`-Helper in `Tools/Blender/build_suburb_buildings_v3.py` ergänzen (bodentief bis Balkon-Oberkante, Türrahmen + Griff/Klinke, ohne Fensterbrett).
  - In `build_05_suburb_multifamily_3f` im 1. & 2. OG pro Flügel eine saubere **Balkontür + ggf. Seitenfenster** mit realistischer Balkonbreite (`w` breiter als die Öffnung(en), ≥ `0,25 m` seitlicher Wandüberstand links/rechts, sodass alle Geländer-Anschlüsse sauber in der massiven Putzwand enden).
  - Im selben Zug auch den zweiten Balkon im Set (`build_04_suburb_efh_halfhip_bay`, Z. 718–720, `Env_Suburb_EFH_HalfHip_Bay`) auf bodenbündige Balkontür, saubere Brüstungshöhe und Wand-Anschluss der Geländer mitprüfen; danach betroffene FBXs in Blender 5.0 neu exportieren und visuell verifizieren.

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
