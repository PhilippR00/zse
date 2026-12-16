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
| **BUG-032** | P1 | In-Raid UI / Inventar (UITK) | Rucksack-Grid (6×5) bricht links/rechts aus dem Panel aus und überlappt Secure Container; Header-Text & `TRAGEGEWICHT`-Wert kollidieren/überlaufen | `offen` | — | `2026-12-16_18` |
| **BUG-033** | P1 | Hub 2.0 / 3D-Kartentisch | 3D-Taktik-Kartentisch in die falsche Richtung gekippt (Beine stechen durch Platte, Frontleiste schwebt lose), Karte & Pins verdreht/gespiegelt und versetzt | `offen` | — | `2026-12-16_19` |
| **BUG-034** | P2 | Hub 2.0 / Materialien & Props | Radio & weitere Hub-Hero-Objekte mischen generierte Frontplatten mit fremden/unpassenden Korpus-Materialien (Putz/Stahltür); zudem Radio-Knopf schwebend & Nadel übergroß — eigene Nano-Banana-Materialien je Objektfamilie nötig | `offen` | — | `2026-12-16_20` |
| **BUG-035** | P1 | Hub 2.0 / Werkbank, Lampe & Tische | Waffe balanciert/steckt unnatürlich hochkant auf der Werkbank-Matte; Werkbank-Lampe am Gelenk auseinandergebrochen & massiver Kegel mit Kachel-Stahltextur; Werkbank & alle Hub-Tische brauchen neues Bau- & Nano-Banana-Materialkonzept | `offen` | — | `2026-12-16_21`, `2026-12-16_22` |
| **BUG-036** | P2 | Hub 2.0 / CO-OP-Kamera & UI | CO-OP-Kamera näher & sauberer auf die 4 Luftschleusen-Lampen über der Bunkertür zoomen (ohne dass UI-Banner die Lampen anschneidet) + für jeden gejointen Spieler transparentes Namensfeld direkt über seiner Lampe einblenden | `offen` | — | `2026-12-16_23` |
| **BUG-037** | P1 | Hub 2.0 / Raum-Kollision & Materialien | Aktenschrank (`DossierProp_FilingCabinet`) und stehende Dossier-Pinnwand (`DossierFrame`) stecken tief ineinander; gesamter Bunker-Raum braucht Zero-Interpenetration-Audit + eigene Nano-Banana-Oberflächenmaterialien | `offen` | — | `2026-12-16_24` |
| **BUG-038** | P1 | Hub 2.0 / Deckenlampen & Realismus | Decken-Hängelampen stecken mitten im Lüftungsrohr (`VentDuct_West`) bzw. Deckenbalken (`CrossBeam`), schweben 22 cm unter der Decke ohne Aufhängung & wirken unrealistisch (flacher Kegel + schwebender Ring + Kachel-Stahl) | `offen` | — | `2026-12-16_25` |
| **BUG-039** | P1 | Hub 2.0 / Crew-Ecke & Raum-Layout | Bett (`CrewProp_CotWest`) steht mitten in der engen Küchen-/Esstisch-Ecke und schneidet tief in den Esstisch (`Mod_Crew_MessTable`); Bett woanders/sauber getrennt platzieren (0 Überlappungen im Raum) | `offen` | — | `2026-12-16_26` |
| **BUG-040** | P2 | Hub 2.0 / Sanitätsstation & Materialien | Medbay-Koffer, Wandschrank, Haube & Laborgeräte beibehalten, aber komplett überarbeiten: statt rauer Hauswand-Putztextur (`Mat_Plaster`) & klobiger 3D-Kreuzblöcke eigene klinische Nano-Banana-Materialien & saubere Prop-Details | `offen` | — | `2026-12-16_27`, `2026-12-16_28` |
| **BUG-041** | P2 | Hub 2.0 / Bunkertür-Zarge & Säulen | Rahmen/Säulen der Bunkertür (`BlastFrame_L/R/T`) nutzen helle Gehwegplatten-/Fliesen-Textur (`Mat_Concrete`) mit Spalt zum Türblatt — als hochwertiges Zivilschutz-Drucktür-Hero-Portal mit eigenem Material neu gestalten | `offen` | — | `2026-12-16_29` |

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

### BUG-032 · In-Raid Inventar-Overlay (`[Tab]`/`[I]`): Rucksack-Grid & Texte überlappen Spaltenränder
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_18_inventar-overlay-ueberlappung.jpg`
- **Beobachtung:** Im In-Raid-Inventar (`RaidInventoryOverlay`) gerät das 3-Spalten-Layout massiv aus den Fugen:
  1. Das `6×5`-Rucksack-Raster ragt links über den gesamten Dialogrand ins 3D-Spiel hinaus und rechts über seine Panel-Kante hinweg hinter/in die mittlere Spalte (`SECURE CONTAINER (2×2)` & `KÖRPERSTATUS & BELASTUNG`).
  2. Im Kopf von `SECURE CONTAINER (2×2)` überlappt der Subtext `GESCHÜTZT · BLEIBT BEI TOD` direkt mit der Badge `1 / 4 ZELLEN`.
  3. In `KÖRPERSTATUS & BELASTUNG` läuft der Wert von `TRAGEGEWICHT` (`Sprint ×1.35 · Tempo 100%`) rechts über den Kartenrand in die Spalte `GEGENSTAND-DETAILS` hinaus.
- **Bereits identifizierte Ursache im Code:**
  - `Assets/_Project/UI/HUD/RaidInventoryOverlay.uss` (Z. 36–38, Z. 199–212, Z. 269, Z. 470–494) & `Assets/_Project/Scripts/Game.Runtime/RaidInventoryOverlayController.cs` (Z. 18, Z. 429–430):
    1. `.inv-modal` hat `width: 1080px` (Innenbreite `1040px`). In `.inv-body` haben `.inv-col-backpack` (`width: 396px`) und `.inv-col-middle` (`width: 288px`) **kein `flex-shrink: 0;`**, während `.inv-col-inspector` nur `flex-grow: 1;` **ohne `flex-basis: 0;` und ohne `min-width: 0;`** nutzt.
    2. Durch `flex-basis: auto` (Yoga-Default) beansprucht `.inv-col-inspector` die einzeilige intrinsische Textbreite seiner langen Beschreibungen (`.inv-inspect-description`, ~`700+ px`). Damit übersteigt die Gesamtbreite die `1040px` des Modals → Yoga staucht `.inv-col-backpack` (~`396px → ~280px`) und `.inv-col-middle` (~`288px → ~210px`) massiv zusammen!
    3. Das Rucksack-Grid `_backpackGridFrame` ist in `RaidInventoryOverlayController.cs` fest auf `6 × 58px = 348px` gesetzt und per `align-self: center;` zentriert → in der auf ~`280px` gestauchten Spalte bricht es symmetrisch links und rechts aus dem Panel aus.
    4. Durch die gestauchte Mittelspalte (`~210px`) passen weder `GESCHÜTZT · BLEIBT BEI TOD` + `1 / 4 ZELLEN` noch `TRAGEGEWICHT` + `Sprint ×1.35 · Tempo 100%` nebeneinander (beide ohne `flex-shrink: 1; min-width: 0;` / Umbruch-Guard).
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - `.inv-col-backpack` (`flex-shrink: 0;`) und `.inv-col-middle` (`width: 308px`–`320px`, `flex-shrink: 0;`) gegen Yoga-Stauchung sperren; `.inv-col-inspector` sauber mit `flex-grow: 1; flex-basis: 0; min-width: 280px;` (ggf. `.inv-modal` auf `1120px` erweitern) ausstatten.
  - In `.inv-panel-header` dem linken Titel-Stack `flex-shrink: 1; min-width: 0;` und `.inv-meta-badge` `flex-shrink: 0;` geben; in `.inv-stat-row` `.inv-stat-value` gegen Overflow schützen (`flex-shrink: 1; -unity-text-align: middle-right; white-space: normal;` oder kompaktere `TRAGEGEWICHT`-Zeile).
  - Automatisierter UITK-PlayMode-Layout-Test (`worldBound`-Containment- & Zero-Overlap-Prüfung für Grid-Frame, Panel-Header, Badges und Stat-Rows im `RaidInventoryOverlay`, auch bei mehreren Seitenverhältnissen/Auflösungen).

---

### BUG-033 · Hub 2.0 3D-Kartentisch falsch gekippt, Bauteile lose/durchdringend & Karte/Pins verdreht
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_19_hub-kartentisch-verdreht-falsch-gekippt.jpg`
- **Beobachtung:** Am neuen 3D-Taktik-Kartentisch (`Env_HubBunker.fbx` / `EINSATZ`-Ansicht) stimmen Geometrie, Ausrichtung und Pin-Positionen nicht zusammen:
  1. **Tisch in falsche Richtung gekippt & Bauteile stecken nicht aneinander:** Die Tischplatte kippt vom Betrachter weg statt ihm entgegen; die beiden hinteren Tischbeine stechen oben durch die beiden hinteren Ecken der Holzplatte, während die vordere gelbe Abschlussleiste und die Querstrebe/Vorderbeine abgelöst vor/unter dem Tisch schweben.
  2. **Karte & Pins verdreht/spiegelverkehrt:** `BUNKER 04` und die West-/Fuß-Sektoren (`01`–`03`) stehen **rechts**, die Ost-/KFZ-Sektoren (`04`–`06`) stehen **links** — zusätzlich passt die Nord-/Süd-Lage der Pins nicht zur gedruckten Kartentextur (`03 Klärwerk` liegt unten, obwohl die Klärbecken auf der Karte oben hinter `02` sind; `06 Chemiepark` liegt unten links, die Tanks oben links).
  3. **3D-Pins vs. Tischfläche & UI-Labels:** Durch die gegenläufige Neigung passen 3D-Stecknadeln und Routenbogen in der Höhe nicht sauber auf die Platte; UI-Sektorkarten verdecken zudem die 3D-Pins bzw. zeigen einen doppelten Marker-Punkt.
- **Bereits identifizierte Ursache im Code (`Tools/Blender/build_hub_bunker.py` & `HubBunkerSceneController.cs`):**
  1. **Invertiertes Pitch-Vorzeichen in `make_box_u` / `make_cyl_u` / `make_torus_u` / `make_empty_u` (`build_hub_bunker.py` Z. 214, 237, 272, 336):**
     - `obj.rotation_euler = Euler((-math.radians(rx), math.radians(rz), urot_z(ry)), 'ZYX')` nutzt **`-rx`** statt **`+rx`**. Bei `u2b(x,y,z) = (-x,-z,y)` kippt aber erst **`+rx`** in Blender lokales Unity-`+Z` nach unten (`-Y`), wie es `MapLeg` (Z. 595) und `map_surface_point` (Z. 637) annehmen!
     - Dadurch kippen `MapTable_Slab` (Z. 601), `Mod_MapTable_Surface` (Z. 625) und `MapTable_LipFront` (Z. 602) um **`14°` in die Gegenrichtung** → hintere Beine (`leg_h = 0,975 m`) stoßen durch die Tischplatte, `MapTable_LipFront` (`table_h - 0,155`) und vordere Streben hängen losgelöst davor/darunter, und die `Anchor_Map_*`-Ebene kreuzt die Tischplatte schief!
     - *(Hinweis: Beim Fix-Pass auch alle weiteren `rot_deg_u` mit `rx != 0` in `build_hub_bunker.py` prüfen, damit kein anderes gekipptes Prop ungewollt mitkippt.)*
  2. **Spiegelverkehrte Links/Rechts-Achse (`tyaw = 96°` in Z. 585 vs. Kamera im Osten in `HubBunkerSceneController.cs` Z. 46–48):**
     - Die Kamera steht im Osten (`x = -1.55`) und blickt nach Westen (`x = -3.65`) → aus Betrachtersicht ist **Links = Süd (`-Z`)**, **Rechts = Nord (`+Z`)**.
     - Bei `tyaw = 96°` zeigt lokales `+Z` zwar zum Betrachter (`+X`), aber lokales **`+X` (`mapX = 1`, Ost/KFZ)** zeigt nach **Süd (= Bildschirm-LINKS)** und lokales **`-X` (`mapX = 0`, West/Bunker 04)** nach **Nord (= Bildschirm-RECHTS)**! Dadurch sind alle West-/Ost-Positionen links↔rechts vertauscht.
  3. **180°-verdrehte Karten-UVs in `apply_planar_uv_face_fit` (Z. 182–185):**
     - `v = 1.0 - ((co.y - min_y) / span_y)` legt Textur-Nord (`v = 1`) auf Blender `-Y` (= Unity `+Z` = vordere/untere Tischkante!), während `Anchor_Map_TL/TR` (`v_topdown = 0`) auf lokales `-Z` (hintere/obere Tischkante!) gelegt sind → Kartentextur steht **auf dem Kopf (180°)**, während die Pins nur horizontal gespiegelt sind (deshalb stimmen Klärwerk/Chemiepark-Landmarks und Pins in Nord↔Süd überhaupt nicht überein).
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - Kipp-Vorzeichen (`rx`) in `build_hub_bunker.py` sauber korrigieren (oder direkt konsistent für `MapTable_Slab`, `Mod_MapTable_Surface`, `MapTable_LipFront`, Beine, Querstrebe, Seiten-Props und `Anchor_Map_*` aus einer gemeinsamen Transformationsfunktion ableiten, sodass alle Bauteile bündig aneinander stecken — 0 durchstoßende Beine, 0 schwebende Leisten).
  - Lokale Karten-Achsen für Betrachter aus Ost so ausrichten, dass **Bildschirm-Links = West (`mapX = 0`, `BUNKER 04` & `01`–`03` FUSS)**, **Bildschirm-Rechts = Ost (`mapX = 1`, `04`–`06` KFZ)**, **Bildschirm-Oben = Nord (`mapY = 0`, Textur `v = 1`)** und **Bildschirm-Unten = Süd (`mapY = 1`, Textur `v = 0`)** ist — und zwar **identisch** für `Mod_MapTable_Surface`-UVs **und** `Anchor_Map_TL/TR/BL/BR`!
  - `HubBunkerLiveStageController` + `HubBunkerUiController` (`ApplyProjectedMapMarkers`): UI-Labels sauber mit Versatz neben/über den 3D-Pins positionieren (keine doppelten Marker / keine Verdeckung der 3D-Stecknadeln) und per Unit-/PlayMode-Test absichern, dass `Anchor_Map_TL` im Kamera-Viewport links-oben, `Anchor_Map_TR` rechts-oben, `Anchor_Map_BL` links-unten, `Anchor_Map_BR` rechts-unten liegt und die Tisch-Normale Richtung Kamera zeigt.

---

### BUG-034 · Hub 2.0 Hero-Objekte (Radio u. a.): Material-Bruch zwischen Frontplatte & Korpus — eigene Nano-Banana-Materialien pro Objekt
- **Status:** `offen` · **Priorität:** `P2 (Mittel / Visuelle Einheitlichkeit)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_20_hub-radio-materialbruch-und-hero-materialien.jpg`
- **Beobachtung (Philipp-Feedback):**
  1. **Material-Bruch am Funkgerät & anderen Hub-Objekten:** Die generierte Radio-Frontplatte (`T_Bunker_RadioDial.png`) sieht stimmig aus, aber der Rest des Objekts nutzt völlig unpassende Standard-Materialien — das untere Gehäuse wirkt wie fremdes Türmetall mit mittiger Fuge, der obere Verstärker-Kasten (`Radio_TopAmp`) sieht wie ein rauer heller Putz-/Betonklotz mit überstrahltem weißem Balken aus.
  2. **Grundsatz-Wunsch für alle Hub-Hero-Objekte:** Nicht nur die Frontfläche per Nano Banana generieren und den Korpus auf generische Wand-/Putz-/Stahl-Materialien legen — sondern **für das Radio und alle weiteren Hero-Objekte im Hub eigene, optisch stimmige PBR-Materialien mit Nano Banana generieren**, damit Korpus, Front, Bedienelemente und Gehäuse einheitlich wie aus einem Guss wirken.
  3. **Zusätzliche Geometrie-Fehler direkt am Radio (im Screenshot sichtbar):**
     - Der linke Drehknopf hängt außerhalb des Funkgeräte-Gehäuses frei in der Luft.
     - Die orange Frequenznadel (`RadioNeedleBar`) ist ein klobiger Balken, der über fast die gesamte Frontplatte ragt statt fein im Skalenfenster zu laufen.
- **Bereits identifizierte Ursache im Code (`Tools/Blender/build_hub_bunker.py` Z. 955–996):**
  1. `Radio_Chassis` (Z. 956) nutzt generisches `Mat_MetalDark` (in Unity auf grob gemusterte Stahl-Textur gemappt), `Radio_TopAmp` (Z. 957) nutzt `Mat_Furn_SteelGrey` (erbt raue Putz-/Stuck-Normalmap statt glattem/hammerschlaglackiertem Geräteblech).
  2. **Schwebender Knopf (Z. 963):** `Radio_Chassis` liegt bei lokal `lx = -0.10` (`[-0.48 .. +0.28]`), die 4 Knöpfe in Z. 963 nutzen aber `kx in (-0.36, -0.22, 0.14, 0.28)` **ohne `-0.10`-Zentrumsoffset** → `kx = +0.28` sitzt genau an der linken Außenkante und ragt seitlich über das Gehäuse hinaus.
  3. **Übergroße Nadel & LED-Balken (Z. 990 & Z. 995):** `RadioNeedleBar` ist `0.016 × 0.21 m` hoch (gegenüber `0.24 m` Frontplatten-Höhe) statt fein auf das Skalenfenster (`~0.004 × 0.048 m`) begrenzt; `RadioStatusLedMesh` (`0.46 × 0.045 m`) strahlt als weißer Riesenbalken auf dem hellen `Radio_TopAmp`.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Eigene Nano-Banana-PBR-Materialien für Hub-Hero-Objekte** generieren und über die PBR-Bake-Pipeline (512/1024px komprimiert, RTX-3070-VRAM-Budget im Blick) einbinden — u. a.:
    - Funkgeräte-/Elektronik-Gehäuse (olivgrüner Hammerschlag-Stahl passend zu `T_Bunker_RadioDial.png` + dunkles Geräte-Anthrazit/Lüftungsgitter für `Radio_TopAmp` + gerändelte Drehknöpfe).
    - Konsistente eigene Gehäuse-/Oberflächen-Materialien für die weiteren Hub-Hero-Objekte (Sanitäts-Monitor/Med-Geräte, Werkbank-Geräte/Schraubstock/Bohrmaschine, Werkzeug-/Spind-Lackmetall, Pinwand-Kork, Funk-Mikrofon/Kopfhörer, Garage/Werkstatt-Komponenten) — **0× Putz-Normalmap auf Metall-/Geräte-Props**.
  - Am Radio in `build_hub_bunker.py`: Drehknöpfe symmetrisch um `lx = -0.10` setzen (mit gerändelter Zylinder-Silhouette statt Kugel), Frequenznadel fein ins Skalenfenster einpassen und Status-LED als dezenten eingefassten Indikator bauen.

---

### BUG-035 · Hub 2.0 Werkbank-Waffe, gebrochene Gelenklampe & Material-/Bau-Konzept für alle Hub-Tische
- **Status:** `offen` · **Priorität:** `P1 (Hoch / Visuelle Qualität & Realismus)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_21_hub-werkbank-waffe-schwebt-auf-matte.jpg` (9mm-Pistole steht/steckt hochkant im 22°-Winkel auf der Griff-Unterkante mitten auf der flachen schwarzen Matte)
  - `Docs/Bugs/Screenshots/2026-12-16_22_hub-werkbank-lampe-gebrochen-und-tischmaterial.jpg` (Gelenklampe am Knick komplett auseinandergebrochen, unterer Arm lose, Lampenschirm massiver geschlossener Kegel mit Kachel-Kreuzmuster; Werkbank-Tischplatte mit stark gekachelter Holzkisten-Textur)
- **Beobachtung (Philipp-Feedback):**
  1. **Waffe auf Werkbank unrealistisch platziert:** Die Pistole steht/balanciert aufrecht auf ihrem Griff mitten auf der Werkbank-Matte (und steckt unten leicht drin) statt realistisch flach zu liegen oder sauber in einem sichtbaren Waffenhalter/Schraubstock zu sitzen.
  2. **Werkbank-Lampe komplett kaputt & unrealistisch:** Die beiden Arme der Schreibtischlampe treffen sich nicht (sichtbarer Luftspalt am Gelenk und unten am Fuß); der Lampenschirm ist ein massiver geschlossener Kegel mit sichtbarer gekachelter Stahl-/Kreuz-Textur statt einer hohlen Emaille-/Metall-Lampenschale mit Glühbirne.
  3. **Tisch-Konstruktion & Materialien im gesamten Hub überarbeiten:** Die Werkbank-Platte (und die anderen Hub-Tische: Kartentisch, Funk-Konsole, Sanitätstisch, Crew-Tisch) recyceln unpassende Bestands-Materialien (`Mat_BunkerWorkbench` wirkt wie grob gekachelte Kistenbretter mit abgeschnittenen Metallbeschlägen, `Mat_MetalDark` als Kachel-Stahl) auf simplen Boxen. Philipp wünscht sich ein **sauberes neues Bau- und Material-Konzept mit eigenen Nano-Banana-PBR-Materialien** für Tische, Lampe und Werkbank-Props statt Material-Recycling.
- **Bereits identifizierte Ursache im Code:**
  1. **Werkbank-Waffe (`Assets/_Project/Scripts/Game.Runtime/HubBunkerLiveStageController.cs` Z. 690–697):**
     - Hartkodierte `localScale = 1.55f` (Pistole), `localPosition = (0, 0.06f, 0.02f)` (ohne reale Renderer-Bounds!) und `localRotation = Quaternion.Euler(0f, 0f, 22f)` (kippt die Waffe nur 22° statt sie flach auf die Matte zu legen oder auf einem physischen Waffenständer abzulegen).
  2. **Gebrochene Gelenklampe (`Tools/Blender/build_hub_bunker.py` Z. 698–704):**
     - `WorkLampBase`, `WorkLampArm1`, `WorkLampArm2`, `WorkLampShade` und `WorkLampBulb` sind als voneinander unabhängige Einzel-Zylinder mit geschätzten Positionen & Winkeln (`(-20, 0, -22)`, `(48, 0, -42)`, `(24, 0, -26)`) gebaut — verschärft durch den **`-rx`-Vorzeichenbug in `make_cyl_u` (Z. 237)**, wodurch `Arm1` und `Arm2` auseinanderkippen.
     - `WorkLampShade` ist ein geschlossener `make_cyl_u`-Kegelstumpf mit `Mat_MetalDark` (Kachel-Stahl) statt einer hohlen Schirm-Geometrie mit reflektierender Innenseite, Fassung und sichtbarer Glühbirne.
  3. **Recycelte Tisch-Materialien (`Tools/Blender/build_hub_bunker.py` Z. 601, 663, 760, 949, 1105):**
     - Alle Hub-Tische nutzen dieselbe stark gekachelte `Mat_BunkerWorkbench`-/Box-UV-Platte bzw. `Mat_MetalDark` ohne objektspezifische Texturen, Zargen, Kantenprofile oder realistische Werkbank-/Büro-/Werkstatt-Materialien.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Waffen-Präsentation auf Werkbank:** Entweder **sauberer physischer Büchsenmacher-Waffenständer / gepolsterter Werkbank-Bock** (mit zwei sichtbaren Auflagen, auf denen Lauf/Griff über reale Mesh-Bounds exakt aufliegen — für Pistole, SMG, Schrotflinte, Karabiner & Nahkampf) **oder** exakt per Renderer-Bounds flach/seitlich (`90°`) auf einer hochwertigen, strukturierten Gunsmith-Gummimatte abgelegt (realistische 1,0×–1,15× Skalierung, 0 Clipping, 0 Schweben).
  - **Gelenklampe komplett neu konstruieren (`build_hub_bunker.py`):** Exakte kinematische Punkt-zu-Punkt-Geometrie (`Base -> Joint1 -> Arm1 -> ElbowJoint -> Arm2 -> SwivelJoint -> HollowShade -> Socket -> Bulb`) mit echtem hohlem Reflektor-Schirm (Innen weiß/warm, außen eigenes Nano-Banana-Emaille-Metallmaterial) + Federn/Schrauben — 0 Luftspalte.
  - **Neues Tisch- & Hub-Material-Konzept (zusammen mit `BUG-033` & `BUG-034`):** Dedizierte, per Nano Banana generierte & PBR-gebackene Materialien (512/1024px komprimiert, VRAM-konform) + sauber konstruierte Tisch-Baugruppen (Zarge, Gestell, Eckwinkel, Kanten-UVs statt verzerrter Box-UVs) für:
    - **Werkbank:** Geölte/gebrauchte Massivholz-Multiplex-/Buchen-Arbeitsplatte (eigene Textur ohne Kisten-Beschläge), pulverbeschichteter Werkstatt-Stahl, strukturierte Gunsmith-Matte, eigener Werkzeugschrank-/Schraubstock-/Lampen-Lack.
    - **Kartentisch / Funk-Tisch / Sanitätstisch / Crew-Tisch:** Jeweils eigenständige, zur Station passende Tisch-Materialien (z. B. Kartentisch-Eiche/Stahlrahmen, Funk-Konsole Lackblech/Linoleum, Sanitätstisch gebürsteter Edelstahl, Crew-Tisch verwittertes Holz).

---

### BUG-036 · Hub 2.0 CO-OP-Luftschleuse: Näherer Zoom auf die 4 Status-Lampen + transparente Spieler-Namensfelder darüber
- **Status:** `offen` · **Priorität:** `P2 (UX / Polish & Feature-Wunsch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_23_hub-coop-lampen-zoom-und-spieler-namen.jpg`
- **Beobachtung & Wunsch (Philipp):**
  1. Die 4 runden Status-Lampen (`Mod_Coop_Lamp_0`–`3`) über der Bunkertür als Anzeige für die Lobby-Spielerzahl kommen sehr gut an — aktuell schneidet jedoch das obere halbtransparente UI-Banner den oberen Rand der Lampen an, und die Kamera (`_coopAirlockPose`) steht noch zu weit weg.
  2. **Gewünschtes Verhalten im `CO-OP`-Tab:**
     - Die Kamera zoomt **näher und sauber gerahmt** auf die 4 Lampen über der Bunkertür (mit freiem Platz über den Lampen, ohne dass UI-Leisten die Lampen überdecken).
     - Über jeder Lampe, die einem **gejointen Spieler** entspricht, ploppt ein **halbtransparentes Namensfeld** direkt über dem jeweiligen grünen/aktiven Punkt auf, das den **Spielernamen** (optional inkl. Host-/Bereit-Indikator) anzeigt; freie Slots bleiben ohne Namensfeld.
  3. **Material-Mitnahme (`BUG-034`/`BUG-035`):** Der Lampenträger-Balken (`AirlockLampBar`) nutzt aktuell noch das gekachelte `Mat_MetalDark` mit mittiger Kreuzfuge → im Material-Pass ebenfalls auf ein sauberes eigenes Geräte-/Stahl-Material umstellen.
- **Bereits identifizierte Code-Stellen:**
  - `Assets/_Project/Scripts/Game.Runtime/HubBunkerSceneController.cs` (`_coopAirlockPose` Z. 80 + neue 3D→2D-Projektion analog zu `UpdateProjectedMapPins` Z. 1127).
  - `Tools/Blender/build_hub_bunker.py` (`AirlockLampBar` Z. 545 & `Mod_Coop_Lamp_0..3` Z. 1117–1125 — die 4 Lampen-Transforms existieren bereits exakt bei `(lx, 2.78, dz - 0.26)` und können direkt projiziert werden).
  - `Assets/_Project/Scripts/Game.Runtime/HubBunkerLiveStageController.cs` + `HubBunkerUiController` + `HubBunkerScreen.uxml/.uss`: 4 projizierte, halbtransparente Namens-Chips über `Mod_Coop_Lamp_0..3`, live an `CoopLobbyState.Members` gekoppelt.

---

### BUG-037 · Hub 2.0 Raum-Kollisionen (Aktenschrank steckt in Dossier-Tafel) + Voll-Raum-Audit & Oberflächen-Materialien
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_24_hub-aktenschrank-in-pinnwand-und-raum-kollision.jpg`
- **Beobachtung (Philipp):**
  1. Der 4-Schubladen-Aktenschrank (`DossierProp_FilingCabinet`) und die freistehende Dossier-Pinnwand (`DossierFrame` inkl. linkem Standfuß) stehen tief ineinander — die untere linke Ecke der Tafel und ihr Fuß schneiden quer durch die rechte obere Ecke des Schranks.
  2. **Gesamtraum-Prüfung gefordert:** Den **kompletten Bunker-Raum** systematisch prüfen, sodass **nirgends** im Hub zwei Objekte oder Möbel/Wände/Deckenbauteile ineinander stehen.
  3. **Eigene Oberflächen-Materialien:** Neue, klar voneinander abgesetzte Nano-Banana-PBR-Materialien für die Oberflächen der Raum-Objekte (Aktenschrank, Spinde, Pinnwand-Rahmen, ABC-Filter/Rohre, Kisten, Tische, Geräte), damit sich alles sauber vom Beton abhebt und nicht in einem Einheitsgrau verschwimmt.
- **Bereits identifizierte Ursache im Code:**
  - `Tools/Blender/build_hub_bunker.py` (Z. 558–566): `DossierFrame` sitzt bei `(-1.25, 0, +2.38)` mit `w = 1.28 m` (reicht bis `x ≈ -1.86`).
  - `Tools/UnityBuilders/Milestone3FoundationBuilder.cs` (Z. 465–466): `DossierProp_FilingCabinet` (`Prop_FilingCabinet_V3.fbx`) wird blind bei `(-2.12, 0.0, +2.28)` platziert (`0,87 m` Mittenabstand bei `~1,14 m` kombinierter Halbbreite → `~27 cm` direkte Durchdringung!), weil `Milestone3FoundationBuilder` alle v3-Props (`CrewProp_*`, `ArmoryProp_*`, `DossierProp_*`, `BunkerProp_*`, `GarageProp_*`) ohne gemeinsamen OBB-Kollisionscheck gegen die `Env_HubBunker`-Module setzt.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - `DossierProp_FilingCabinet` und `DossierFrame` sauber mit freiem Abstand platzieren **und** alle weiteren Möbel/Props/Module in `Hub_Bunker.unity` (`build_hub_bunker.py` + `Milestone3FoundationBuilder.cs`) auf 0 Überschneidungen prüfen (inkl. Crew-Ecke, Medbay, Werkbank, Radio-Ecke, Garage, Waffenregal, Rohre/Leitungen).
  - Neuen automatisierten EditMode-Audit-Test **`HubBunkerRealismAuditTests`** anlegen, der in `Hub_Bunker.unity` prüft: **0 unerlaubte OBB-Überschneidungen** zwischen allen Raum-Props/Stationen, **0 Decken-/Rohr-Kollisionen**, **0 schwebende Möbel/Lampen**.
  - Dedizierte Nano-Banana-PBR-Materialien für Raum-Möbel & Oberflächen (pulverbeschichtetes Büro-/Aktenschrank-Blech, Spind-Lack, Holz-Pinnwandrahmen, lackierte Industrie-Rohre/ABC-Filter etc.) ergänzen.

---

### BUG-038 · Hub 2.0 Decken-Hängelampen stecken in Lüftungsrohren/Deckenbalken & schweben ohne Aufhängung
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_25_hub-deckenlampe-steckt-in-decke-kanal.png`
- **Beobachtung (Philipp):**
  1. Deckenlampen stecken halb im Decken-Lüftungskanal bzw. in der Deckenkonstruktion drin statt frei und sauber an der Decke zu hängen.
  2. Die Lampen selbst wirken unrealistisch: flacher geschlossener Kegel mit Kachel-Stahltextur, gelber flacher Zylinder darunter und ein dünner, frei schwebender Ring ohne Verbindung zum Schirm.
  3. Auch die Deckenlampen brauchen eine realistische Hängekonstruktion (Deckenrosette → Pendelrohr/Kabel → hohler Industrie-Reflektorschirm → Glasglocke + echter Schutzkorb) und ein eigenes Nano-Banana-Material.
- **Bereits identifizierte Ursache im Code (`Tools/Blender/build_hub_bunker.py` Z. 459, 439 & 499–512):**
  1. **Kollision mit Lüftungsrohr `VentDuct_West` (Z. 459):** `VentDuct_West` verläuft entlang `X = -3.65, Y = 3.22` (`R = 0.20 m`, belegt `X ∈ [-3.85 .. -3.45]`, `Y ∈ [3.02 .. 3.42]`). Gleich drei Deckenlampen (`MapTable` bei `X = -3.45`, `Airlock` bei `X = -3.25`, `Crew` bei `X = -3.20`, alle `Y = 3.32` mit Schirmradius `0.30 m`) **schneiden direkt ins Lüftungsrohr**!
  2. **Kollision mit Deckenbalken `CrossBeam_2` (Z. 439 & Z. 506):** `LampMount_Workbench` (`Z = -0.25`) schneidet in `CrossBeam_2` (`Z ∈ [-0.30 .. +0.10]`, `Y ∈ [3.47 .. 3.85]`).
  3. **22 cm Luftspalt zur Decke (`Z. 500`):** `HALL_H = 3.85 m`, aber `LampMount` endet bei `uy + 0.22 + 0.09 = 3.63 m` — alle 6 Haupthallen-Lampen erreichen die Decke überhaupt nicht (kein Pendelrohr/Kabel bis `Y = 3.85 m`)!
  4. **Primitive Geometrie & Material (`Z. 500–503`):** Massiver Kegel (`make_cyl_u` mit `Mat_MetalDark`), flache Käse-Glühbirne und einzeln schwebender Torus-Ring ohne Haltestreben.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - Alle 8 Hängelampen-Positionen (`Center`, `Workbench`, `MapTable`, `Airlock`, `Crew`, `Radio`, `GarageF`, `GarageB`) sauber in freie Deckenfelder zwischen `CrossBeam_*`, `CeilingStringer_*` und `VentDuct_*` legen (Mindestabstand ≥ `0,25 m` zu allen Rohren/Balken, abgesichert durch `HubBunkerRealismAuditTests`).
  - `add_ceiling_cage_lamp` als realistische Industrie-Pendelleuchte neu konstruieren: Deckenrosette bündig an exakter Decken-Unterkante (`HALL_H = 3.85 m` bzw. `GAR_BAY_H = 3.65 m`), Pendelstange/Kabel, Fassung, **hohler** Industrie-Emaille-Reflektorschirm (eigenes Nano-Banana-Material, außen dunkelgrau/grün emailliert, innen weiß reflektierend), echte gerundete Glühbirne/Glasglocke und verbundener Draht-Schutzkorb (vertikale Bügel + Ringe).

---

### BUG-039 · Hub 2.0 Crew-Ecke: Bett schneidet in Esstisch & passt nicht in die Küchen-/Ess-Zone
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_26_hub-crew-ecke-bett-in-esstisch.jpg`
- **Beobachtung (Philipp):**
  1. In der südwestlichen Crew-Ecke stehen Esstisch (`Mod_Crew_MessTable`), Vorratsregal, Küche, Sofa und ein Bett (`CrewProp_CotWest`) völlig gedrängt aufeinander — die Tischplatte schneidet direkt quer in die Matratze neben dem Kissen.
  2. **Räumliche Entscheidung:** Das Bett gehört nicht mitten in die Küchen-/Ess-Ecke („entweder Küche/Essbereich oder Schlafplatz — bei den übrigen Möbeln muss das Bett woanders hin, das stört da nur“).
  3. **Harte Regel (gemeinsam mit `BUG-037`):** Im gesamten Hub-Bunker dürfen sich keinerlei Möbel oder Props überlappen; zudem profitieren Vorratsregal & Crew-Möbel ebenfalls vom neuen Hub-Material-Pass (`BUG-034`/`BUG-035`, weg von der stark gekachelten `Mat_BunkerWorkbench`-Holzkisten-Textur).
- **Bereits identifizierte Ursache im Code:**
  - `Tools/Blender/build_hub_bunker.py` (Z. 1105): `Mod_Crew_MessTable` (`1.28 × 0.78 m`) liegt bei `(-3.45, 0.0, -3.65)` → belegt `X ∈ [-4.09 .. -2.81]`, `Z ∈ [-4.04 .. -3.26]`.
  - `Tools/UnityBuilders/Milestone3FoundationBuilder.cs` (Z. 455–460): `CrewProp_CotWest` (`Prop_Bed_V3.fbx`, `~2.0 m` lang mit `rotY = 90°`) wird direkt daneben bei `(-4.58, 0.0, -3.70)` platziert → ragt bis `X ≈ -3.58` und schneidet **`~50 cm` tief in den Esstisch**!
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - `CrewProp_CotWest` aus der Küchen-/Esstisch-Ecke entfernen (bzw. nur dann behalten, wenn eine räumlich klar getrennte, kollisionsfreie Nische mit ≥ `0,60 m` Durchgangs-/Abstand vorhanden ist; sonst die Crew-Ecke sauber als großzügige **Bunker-Küche & Aufenthalts-/Vorrats-Ecke** mit Esstisch, Küchenzeile, Vorratsregal & Sitzecke gestalten).
  - Durch das neue EditMode-Gate `HubBunkerRealismAuditTests` (`BUG-037`) dauerhaft 0 Möbel-/Prop-Überschneidungen in der gesamten Crew-Ecke und im gesamten Bunker erzwingen.

---

### BUG-040 · Hub 2.0 Sanitätsstation (Medbay): Objekte beibehalten, aber Geometrie & Materialien komplett überarbeiten
- **Status:** `offen` · **Priorität:** `P2 (Mittel / Visuelle Qualität)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_27_hub-medbay-koffer-putztextur.jpg` (Erste-Hilfe-Koffer bestehen aus rauer Hauswand-Putztextur mit einfachem rotem Kreuz-Klotz)
  - `Docs/Bugs/Screenshots/2026-12-16_28_hub-medbay-schrank-putztextur-und-klotzkreuz.jpg` (Medizin-Wandschrank mit grober Putz-Textur und 4 cm vorstehendem, neon-orangem 3D-Kreuzblock)
- **Beobachtung (Philipp):**
  - Aufbau und Objekte der Arzt-/Medizinstation sollen **beibehalten** werden, aber sämtliche Props und Oberflächen müssen sauber überarbeitet und mit **eigenen, neu erstellten Nano-Banana-Materialien** versehen werden (kein Recycling von rauer Wandputz- oder Kachel-Stahltextur).
- **Bereits identifizierte Ursache im Code (`Tools/Blender/build_hub_bunker.py` Z. 755–820):**
  - `MedBox_0/1` (Z. 766), `MedCabBody` (Z. 770), `ExamCot_Pillow` (Z. 784), `MedHood` (Z. 795) und `LabCentrifuge` (Z. 801) nutzen alle **`Mat_Plaster`** (raue Außenputz-Normalmap!), `MedTableTop` nutzt grob gekacheltes `Mat_MetalDark`, und `MedCabCrossV/H` (Z. 772–773) stehen als klobige 4 cm tiefe `Mat_EmissiveRedCross`-Quader vor dem Schrank.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Eigene klinische Nano-Banana-PBR-Materialien:** Glattes weißes/hellgraues klinisches Emaille-Lackmetall (für Schrank, Koffer, Zentrifuge, Lichthaube — 0× Putz-Normalmap), gebürsteter steriler Edelstahl (für `MedTableTop` & Instrumentenablage), medizinisches Kunstleder (für Untersuchungsliege) und saubere bedruckte/geprägte Erste-Hilfe-Frontgrafiken.
  - **Geometrie-Polish:** Med-Koffer mit Griff, Deckelnaht & Schnappverschlüssen; Med-Wandschrank mit sauberer Türfuge, Griff, Schloss & bündigem, dezentem Rotkreuz-Emblem statt klobigem Leuchtblock.

---

### BUG-041 · Hub 2.0 Bunkertür-Säulen & Drucktür-Zarge (`BlastFrame_L/R/T`) als hochwertiges Hero-Portal neu gestalten
- **Status:** `offen` · **Priorität:** `P2 (Mittel / Visuelles Hero-Highlight)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_29_hub-bunkertuer-rahmen-und-saeulen.jpg`
- **Beobachtung (Philipp):**
  - Die Säulen und der Sturz rund um die Bunkertür (`BlastFrame_L/R/T`) wirken wie helle, billige Gehwegplatten/Betonfliesen und fallen stark gegen die eigentliche Stahldrucktür (`BlastDoorLeaf`) ab; zudem klafft oben am Sturz ein sichtbarer Versatz/Spalt.
  - Philipp wünscht sich hier eine **richtig starke, eigenständige Neugestaltung** der Bunkertür-Säulen & Druckzarge mit eigenem Nano-Banana-Material (Zivilschutz-Bunker-Look mit Charakter!).
- **Bereits identifizierte Ursache im Code (`Tools/Blender/build_hub_bunker.py` Z. 518–546):**
  - `BlastFrame_L`, `BlastFrame_R`, `BlastFrame_T` und `BlastSill` (Z. 522–525) nutzen schlichtes `make_box_u` mit **`Mat_Concrete`** (gefliestes Beton-/Gehwegmuster) ohne Stahl-Einfassung, Dichtungsprofil oder bündigen Türanschlag (`door_h - 0.10` hinterlässt einen unsauberen Spalt am Sturz).
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Hero-Redesign der Luftschleusen-Druckzarge (`build_hub_bunker.py`):** Gestufte, schwere Zivilschutz-Schutzrahmung aus eigenem **Nano-Banana-PBR-Material** (schwerer verschraubter Anthrazit-/Panzerstahl-Zargenrahmen + gegossener monolithischer Bunker-Betonpfeiler ohne Fliesenfugen), echte Stahl-Kopfplatten/Ankerbolzen, umlaufende schwarze Gummi-Druckdichtung (bündig ums Türblatt, 0 Spalt), massive Scharnier-Konsolen, Warnstreifen-Sockel und aufgewertetes Handrad mit Verriegelungs-Gestänge.
  - Direkt gekoppelt mit `BUG-036` (die 4 CO-OP-Statuslampen sitzen nahtlos auf dem neuen, hochwertigen Druckzargen-Sturz!).

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
