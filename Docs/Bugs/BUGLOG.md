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
| **BUG-029** | P1 | Gegner / NavMesh / Innenräume | Zombie spawnt/steht oben auf einem Bett (`Prop_DoubleBed_V3`) und sitzt dort ohne Weg zum Boden fest | `behoben` | M4.3 + `be9837b` | `2026-12-16_15` (`Check M` + PlayMode grün) |
| **BUG-030** | P1 | Hub-UI / Layout (UITK) | Header im `CRAFTING`-Tab wird vertikal gequetscht (`CRAFTING-REZEPTE` schneidet Trennlinie, Status-Pills unten abgeschnitten) | `behoben` | `5154b6c` + `be9837b` | `2026-12-16_16` → `Pass3_Verify/01` |
| **BUG-031** | P1 | Gebäude / Architektur | Balkone am 3-stöckigen Mehrfamilienhaus (`Env_Suburb_MultiFamily_3F`) haben keine Balkontüren; Seitengeländer schneiden mitten in die Fenster | `behoben` | `c36933f` | `2026-12-16_17` → `Pass3_Verify/02` |
| **BUG-032** | P1 | In-Raid UI / Inventar (UITK) | Rucksack-Grid (6×5) bricht links/rechts aus dem Panel aus und überlappt Secure Container; Header-Text & `TRAGEGEWICHT`-Wert kollidieren/überlaufen | `behoben` | `5154b6c` | `2026-12-16_18` → `Pass3_Verify/03` |
| **BUG-033** | P1 | Hub 2.0 / 3D-Kartentisch | 3D-Taktik-Kartentisch in die falsche Richtung gekippt (Beine stechen durch Platte, Frontleiste schwebt lose), Karte & Pins verdreht/gespiegelt und versetzt | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_19` → `Pass3_Verify/04`, `04b` |
| **BUG-034** | P2 | Hub 2.0 / Materialien & Props | Radio & weitere Hub-Hero-Objekte mischen generierte Frontplatten mit fremden/unpassenden Korpus-Materialien (Putz/Stahltür); zudem Radio-Knopf schwebend & Nadel übergroß — eigene Nano-Banana-Materialien je Objektfamilie nötig | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_20` → `Pass3_Verify/05` |
| **BUG-035** | P1 | Hub 2.0 / Werkbank, Lampe & Tische | Waffe balanciert/steckt unnatürlich hochkant auf der Werkbank-Matte; Werkbank-Lampe am Gelenk auseinandergebrochen & massiver Kegel mit Kachel-Stahltextur; Werkbank & alle Hub-Tische brauchen neues Bau- & Nano-Banana-Materialkonzept | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_21`, `22` → `Pass3_Verify/06`, `06b` |
| **BUG-036** | P2 | Hub 2.0 / CO-OP-Kamera & UI | CO-OP-Kamera näher & sauberer auf die 4 Luftschleusen-Lampen über der Bunkertür zoomen (ohne dass UI-Banner die Lampen anschneidet) + für jeden gejointen Spieler transparentes Namensfeld direkt über seiner Lampe einblenden | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` + `6adff95` + `b903481` | `2026-12-16_23` → `Pass3_Verify/07`, `07b` |
| **BUG-037** | P1 | Hub 2.0 / Raum-Kollision & Materialien | Aktenschrank (`DossierProp_FilingCabinet`) und stehende Dossier-Pinnwand (`DossierFrame`) stecken tief ineinander; gesamter Bunker-Raum braucht Zero-Interpenetration-Audit + eigene Nano-Banana-Oberflächenmaterialien | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_24` → `Pass3_Verify/08` |
| **BUG-038** | P1 | Hub 2.0 / Deckenlampen & Realismus | Decken-Hängelampen stecken mitten im Lüftungsrohr (`VentDuct_West`) bzw. Deckenbalken (`CrossBeam`), schweben 22 cm unter der Decke ohne Aufhängung & wirken unrealistisch (flacher Kegel + schwebender Ring + Kachel-Stahl) | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_25` → `Pass3_Verify/09` |
| **BUG-039** | P1 | Hub 2.0 / Crew-Ecke & Raum-Layout | Bett (`CrewProp_CotWest`) steht mitten in der engen Küchen-/Esstisch-Ecke und schneidet tief in den Esstisch (`Mod_Crew_MessTable`); Bett woanders/sauber getrennt platzieren (0 Überlappungen im Raum) | `behoben` | `be9837b` + `ed594cd` | `2026-12-16_26` → `Pass3_Verify/10` |
| **BUG-040** | P2 | Hub 2.0 / Sanitätsstation & Materialien | Medbay-Koffer, Wandschrank, Haube & Laborgeräte beibehalten, aber komplett überarbeiten: statt rauer Hauswand-Putztextur (`Mat_Plaster`) & klobiger 3D-Kreuzblöcke eigene klinische Nano-Banana-Materialien & saubere Prop-Details | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_27`, `28` → `Pass3_Verify/11` |
| **BUG-041** | P2 | Hub 2.0 / Bunkertür-Zarge & Säulen | Rahmen/Säulen der Bunkertür (`BlastFrame_L/R/T`) nutzen helle Gehwegplatten-/Fliesen-Textur (`Mat_Concrete`) mit Spalt zum Türblatt — als hochwertiges Zivilschutz-Drucktür-Hero-Portal mit eigenem Material neu gestalten | `behoben` | `a51e9a1` + `be9837b` + `ed594cd` | `2026-12-16_29` → `Pass3_Verify/12` |
| **BUG-042** | P1 | Gegner / Character-Rig & Waffe | Raider (`Char_Raider_Firearm`) hält 9mm-Pistole verdreht/rückwärts in der Hand — Lauf zeigt entlang des Unterarms Richtung Ellbogen/Achsel statt nach vorn | `offen` | — | `2026-12-16_30`, `2026-12-16_31` |
| **BUG-043** | P1 | Gegner / Rendering & Culling | Kopf eines getöteten Raiders verschwindet vollständig, sobald man über der Leiche steht und hinabblickt (Frustum-Culling durch statische A-Pose-`SkinnedMeshRenderer`-Bounds) | `offen` | — | `2026-12-16_30`, `2026-12-16_31` |
| **BUG-044** | P1 | In-Raid UI / Inventar-Interaktion | Items im In-Raid Tetris-Raster lassen sich nicht per Drag & Drop verschieben (kein Drag-System; 2-Klick-Move blockiert zudem bei eigenem Footprint-Overlap & Co-op-Clients) | `offen` | — | `2026-12-16_32`, `2026-12-16_33` |
| **BUG-045** | P1 | Gameplay / In-Raid Waffenwechsel | Im Raid gefundene Nahkampf- & Schusswaffen (z. B. Feuerwehraxt, 12G Schrotflinte) zeigen `NICHT BENUTZBAR` und lassen sich nicht anlegen oder mit ausgerüsteten Waffen tauschen | `offen` | — | `2026-12-16_32`, `2026-12-16_33` |
| **BUG-046** | P1 | Gameplay / World-Loot & Drop | Aus dem Inventar gedroppte Gegenstände (`ABLEGEN / DROPPEN`) werden spurlos gelöscht statt als wieder aufhebbares Welt-Objekt / Loot-Behältnis im Raid zu spawnen | `offen` | — | `2026-12-16_32` |
| **BUG-047** | P2 | Build / App-Icon (Windows `.exe`) | Desktop-Verknüpfung / Windows-`.exe`-Icon (`zse.exe`) wirkt bei 48×48 / 32×32 px extrem unscharf und verwaschen | `offen` | — | `2026-12-16_34` |
| **BUG-048** | P0 | Co-op / Spawn & Client-Start | Co-op-Client spawnt beim Raid-Start außerhalb/unterhalb der Map bei `(0,0,0)` im Nichts statt gemeinsam neben dem Host (+ `RAID-ZEIT: 00:00` & fehlende Client-Loadout-/Kamera-Init) | `offen` | — | `2026-12-16_35` |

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
- **Status:** `behoben` (M4.3 + Voll-Suite-Verifikation in Pass 3 `be9837b`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`MapRealismAuditTests` Check M 30/30 + `Milestone43Bug029SpawnNavMeshPlayModeTests` grün)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_15_zombie-steckt-auf-bett-fest.jpg`
- **Beobachtung:** Ein Walker-Zombie steht in einem Schlafzimmer direkt oben auf dem Doppelbett (`Prop_DoubleBed_V3`, am Kopfende/Kissen) und ist dort gefangen — er kann sich vom Bett nicht mehr auf den Zimmerboden herunterbewegen.
- **Identifizierte Ursache:**
  1. Flache Innenraum-Möbel (`Prop_DoubleBed_V3`, `Prop_Bed_V3`, Tische, Schreibtische, Theken, Sofas, Kisten) hatten begehbare horizontale Collider-Oberflächen ohne `NavMeshModifier` (`Not Walkable`), sodass beim `NavMeshSurface`-Bake isolierte NavMesh-Inseln oben auf dem Möbelstück entstanden.
  2. Beim dynamischen Gegner-Spawn in Räumen (`BuildingEnemySpawnZone`) fehlten Bodenhöhen-Validierung (`|hit.y - roomFloorY| <= 0,25 m`), Möbel-Collider-Ausschluss und Pfadprüfung (`NavMeshPathStatus.PathComplete`).
- **Umgesetzter & verifizierter Fix:**
  1. **`Tools/UnityBuilders/WorldCompilerEditor.cs`:** `MarkNotWalkableNavMeshModifier` setzt systematisch `NavMeshModifier` (`overrideArea = true`, `area = Not Walkable [1]`, `applyToChildren = true`) auf **alle** soliden Innenraum-Möbel (`PopulateSafeGenericInteriorProps` + `PopulatePharmacyInteriorProps`) sowie alle `Loot_*`-Kisten (`SpawnLootCrateFromAnchor`); `BakeLargeMapNavMesh` ruft vor `BuildNavMesh()` `Physics.SyncTransforms()` auf. Türen, Treppen und Bodenplatten bleiben unangetastet.
  2. **`Assets/_Project/Scripts/Game.Runtime/BuildingEnemySpawnZone.cs`:** `TryValidateSpawnCandidate` + `RespawnForNewRaid` härten das dynamische Raum-Sampling (0-GC): Prüfung auf `|navHit.position.y - roomFloorY| <= 0,25 m`, horizontaler Möbel-Ausschluss via `Physics.OverlapCapsuleNonAlloc` + gecachten `InteriorProps`/`InteriorLoot`-Bounds und Pfadprüfung (`NavMesh.CalculatePath == PathComplete`) zum Raum-Anker (inkl. deterministischem Floor-Fallback nach Jitter).
  3. **Automatisierte Absicherung:** EditMode-Audit **Check M** in `MapRealismAuditTests.cs` (30/30 grün) + PlayMode-Test `Milestone43Bug029SpawnNavMeshPlayModeTests.cs` (beide grün in Pass 3 Voll-Suite).

---

### BUG-030 · Hub-UI Header wird vertikal zusammengedrückt (`CRAFTING`-Tab & ScrollView-Geschwister)
- **Status:** `behoben` (Commits `5154b6c`, `be9837b`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest) · **Verifiziert:** 2026-12-16 (`Pass3HubLayoutPlayModeTests` + `Milestone43ModdingUiAndHudTests` + `Pass3_Verify/01_bug030_hub_crafting_header_and_workbench.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_16_hub-crafting-header-ui-wegdruecken.png` → `Docs/Bugs/Screenshots/Pass3_Verify/01_bug030_hub_crafting_header_and_workbench.png`
- **Umgesetzter Fix (`5154b6c`, `be9837b`):**
  - `Assets/_Project/UI/Hub/HubBunkerScreen.uss`: `.panel-header-row`, `.header-pill-group`, `.micro-pill` und `.status-pill` hart mit `flex-shrink: 0;` (`-unity-text-align: middle-center;` auf Pills) gesichert; alle vertikalen `ScrollView`-Container (`.trade-scroll`, `.stash-scroll`, `.loadout-right-scroll`, `.profile-list-scroll`, `.char-bonuses-scroll`) auf `flex-grow: 1; flex-basis: 0; min-height: 0;` gehärtet und vertikale Abstände in `.loadout-col-right` kompakt abgestimmt (alle 4 Mod-Slots über dem Fold erreichbar).
  - Neuer UITK-PlayMode-Test `Pass3HubLayoutPlayModeTests` (`Assets/_Project/Tests/PlayMode/Pass3UiLayoutPlayModeTests.cs`) prüft `worldBound`-Containment & Zero-Overlap für Header, Pills und ScrollViews über alle 8 Hub-Tabs.

---

### BUG-031 · Mehrfamilienhaus-Balkone ohne Balkontür & Geländer clippen in Fenster (`Env_Suburb_MultiFamily_3F`)
- **Status:** `behoben` (Commit `c36933f`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest) · **Verifiziert:** 2026-12-16 (`test_worldgen.py` 11/11 + `MapRealismAuditTests` 30/30 + `Pass3_Verify/02_bug031_multifamily_balconies_doors.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_17_balkone-keine-balkontuer-gelaender-in-fenster.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/02_bug031_multifamily_balconies_doors.png`
- **Umgesetzter Fix (`c36933f`):**
  - `Tools/Blender/build_suburb_buildings_v3.py`: Neuer `add_balcony_door(...)`-Helper (bodentief bis Balkonplatte mit Trittblech, Kämpfer, Türklinke, ohne Fensterbrett), aufgewertetes `add_balcony(...)` mit seitlichen Mittel-/Untergurten & Wand-Ankerpfosten; `build_05_suburb_multifamily_3f` verbaut im 1. & 2. OG `4,20 m` breite Balkone (`±3,75 m`) mit bodentiefer Balkontür (`±2,55 m`) + abgestimmtem Seitenfenster (`±4,55 m`, ≥ `0,29 m` Putzüberstand bis Geländer, 0 Fenster-Clipping); `build_04_suburb_efh_halfhip_bay` auf Doppelflügel-Balkontür umgestellt. Beide FBXs in Blender 5.0 neu exportiert.

---

### BUG-032 · In-Raid Inventar-Overlay (`[Tab]`/`[I]`): Rucksack-Grid & Texte überlappen Spaltenränder
- **Status:** `behoben` (Commit `5154b6c`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Sprint-4-Playtest) · **Verifiziert:** 2026-12-16 (`Pass3RaidInventoryLayoutPlayModeTests` + `Pass3_Verify/03_bug032_raid_inventory_overlay.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_18_inventar-overlay-ueberlappung.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/03_bug032_raid_inventory_overlay.png`
- **Umgesetzter Fix (`5154b6c`):**
  - `Assets/_Project/UI/HUD/RaidInventoryOverlay.uss` & `.uxml`: `.inv-modal` auf `1120px` verbreitert, `.inv-col-backpack` (`396px`) und `.inv-col-middle` (`320px`) mit `flex-shrink: 0;` gegen Yoga-Stauchung gesperrt, `.inv-col-inspector` auf `flex-grow: 1; flex-basis: 0; min-width: 0;` gestellt, `.inv-panel-header-left` (`flex-shrink: 1; min-width: 0;`), `.inv-meta-badge` (`flex-shrink: 0; white-space: nowrap;`) und Umbruch-/Rechtsbündig-Guards auf `.inv-stat-row`/`.inv-stat-value` ergänzt.
  - Abgesichert durch `Pass3RaidInventoryLayoutPlayModeTests` (`worldBound`-Containment des `6×5`-Grids & Zero-Overlap für `SECURE CONTAINER`-Header und `TRAGEGEWICHT`).

---

### BUG-033 · Hub 2.0 3D-Kartentisch falsch gekippt, Bauteile lose/durchdringend & Karte/Pins verdreht
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 5 + `Pass3Hub3DVerificationPlayModeTests` + `Pass3_Verify/04_bug033_hub_map_table_deploy.png` & `04b_bug033_hub_map_table_3d_closeup.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_19_hub-kartentisch-verdreht-falsch-gekippt.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/04_bug033_hub_map_table_deploy.png` & `04b_bug033_hub_map_table_3d_closeup.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - `Tools/Blender/build_hub_bunker.py`: Pitch-Vorzeichenfehler in `urot_euler()` auf `+math.radians(rx)` korrigiert (alle `rot_deg_u` mit `rx != 0` geprüft, inkl. Review-Härtung konvexer Fasen in `ed594cd`); Kartentisch-Baugruppe aus einheitlicher `table_plane_world(...)`-Transformation gebaut (+14° zur Ost-Kamera geneigt, Beine exakt bis Plattenunterkante, bündige gelbe Abschlussleiste, Buchenholz-Platte + Werkstatt-Stahlgestell).
  - `apply_planar_uv_face_fit` & `Anchor_Map_TL/TR/BL/BR` konsistent für Ost-Kamerasicht ausgerichtet (**Links = West / Bunker 04 / 01–03 FUSS, Rechts = Ost / 04–06 KFZ, Oben = Nord, Unten = Süd**).
  - `HubBunkerLiveStageController.cs`, `HubBunkerUiController.cs` & `HubBunkerScreen.uss`: 2D-Doppelmarker auf der 3D-Stage ausgeblendet (`.sector-map-canvas-3d-stage`), UI-Labels sauber oberhalb der 3D-Pin-Köpfe projiziert; durch EditMode- & PlayMode-Viewport-Tests abgesichert.

---

### BUG-034 · Hub 2.0 Hero-Objekte (Radio u. a.): Material-Bruch zwischen Frontplatte & Korpus — eigene Nano-Banana-Materialien pro Objekt
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P2 (Mittel / Visuelle Einheitlichkeit)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 4 + `Pass3_Verify/05_bug034_hub_radio_closeup.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_20_hub-radio-materialbruch-und-hero-materialien.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/05_bug034_hub_radio_closeup.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - **12 dedizierte Nano-Banana-Hub-2.0-PBR-Textursets** (`Tools/ArtPipeline/pbr_manifest_hub20_pass3.json` → 48 komprimierte Maps unter `Assets/_Project/Art/Textures/Hub20/`, RTX-3070-VRAM-Guardrail ≤ 420 MB eingehalten) und **17 neue URP-Lit-Materialien (`Mat_Hub20_*`)** in `Milestone3FoundationBuilder.cs` eingerichtet (**0×** `Mat_Plaster`, `Mat_Concrete`, `Mat_MetalDark`, `Mat_BunkerWorkbench`, `Mat_Furn_SteelGrey` oder `T_Plaster_Normal` auf Hub-Hero-Objekten — hart abgesichert durch `HubBunkerRealismAuditTests` Check 4).
  - Am Funkgerät (`build_hub_bunker.py`, `HubBunkerLiveStageController.cs` & `Milestone3FoundationBuilder.cs`): Olivgrüner Hammerschlag-Stahl (`Mat_Hub20_RadioHammertone`) + Anthrazit-Endstufe mit Lüftungsschlitzen (`Mat_Hub20_DeviceAnthracite`), 4 gerändelte Drehknöpfe mit Messingkappe symmetrisch um `lx = -0.10` (0 schwebende Knöpfe), feine Frequenznadel (`4,5 mm × 4,4 cm`) exakt im MHz-Skalenfenster, dezente eingefasste Status-LED; in `ed594cd` zusätzlich Teleskopantenne kollisionsfrei zwischen die Händler-Porträts gerückt, Kopfhörer flach auf dem Tisch abgelegt, `RadioBoardLamp` korrekt um `+20°` nach unten geneigt und `Light_RadioTraderAccent` (Intensität `1,6`) für klare Oliv-vs.-Anthrazit-Farbtrennung gedrosselt.

---

### BUG-035 · Hub 2.0 Werkbank-Waffe, gebrochene Gelenklampe & Material-/Bau-Konzept für alle Hub-Tische
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P1 (Hoch / Visuelle Qualität & Realismus)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`Pass3Hub3DVerificationPlayModeTests` alle 7 Waffen + alle 4 Mods + `Pass3_Verify/06_bug035_hub_workbench_weapon_lamp_closeup.png` & `06b_bug035_hub_workbench_shotgun_allmods.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_21_hub-werkbank-waffe-schwebt-auf-matte.jpg`, `2026-12-16_22_hub-werkbank-lampe-gebrochen-und-tischmaterial.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/06_bug035_hub_workbench_weapon_lamp_closeup.png` & `06b_bug035_hub_workbench_shotgun_allmods.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - **Werkbank-Waffe (`HubBunkerLiveStageController.cs`):** `SeatInstanceFlushOnWorkbenchMat` legt **alle 7 Waffen** (Pistole, SMG, Schrotflinte, Karabiner & alle 3 Nahkampfwaffen inkl. aller 4 montierten Mods) per realen kombinierten `Renderer.bounds` flach (`size.y <= 0,14 m`), automatisch innerhalb des `0,58 × 1,16 m`-Matten-Innenrahmens skaliert und bündig (+2 mm) auf die Gunsmith-Gummimatte (0 Hochkant-Balancieren, 0 Überhang, 0 Schweben/Clipping — in `ed594cd` per PlayMode-Matrix über alle 11 Waffen-/Mod-Kombinationen + `06b`-Schrotflinten-All-Mods-Screenshot abgesichert).
  - **Gelenklampe (`build_hub_bunker.py`):** Exakt kinematisch Punkt-zu-Punkt (`make_cyl_between_u`) konstruierte Doppelarm-Federgelenklampe mit Messinggelenken, hohlem Emaille-Reflektorschirm (`make_hollow_lamp_shade_u`, außen `Mat_Hub20_LampEnamel`, innen weiß reflektierend `Mat_Hub20_LampReflector`) und sichtbarer Glühbirne; Pegboard-Werkzeuge & Lv3-Blueprint kollisionsfrei getrennt (`HubBunkerRealismAuditTests`).
  - **Alle Hub-Tische:** Dedizierte Materialien & Konstruktionsdetails für Werkbank (Buche-Massivplatte `Mat_Hub20_WorkbenchBeech`, Werkstatt-Stahl `Mat_Hub20_WorkshopSteel`, strukturierte Gunsmith-Gummimatte `Mat_Hub20_GunsmithMat`), Kartentisch, Funk-Konsole, Sanitätstisch (`Mat_Hub20_BrushedStainless`) und Crew-Tisch (`Mat_Hub20_CrewWood`).

---

### BUG-036 · Hub 2.0 CO-OP-Luftschleuse: Näherer Zoom auf die 4 Status-Lampen + transparente Spieler-Namensfelder darüber
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`, `6adff95`, `b903481`) · **Priorität:** `P2 (UX / Polish & Feature-Wunsch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`Pass3Hub3DVerificationPlayModeTests` inkl. 3D-Ober-/Unterkanten-, 8-Freunde-Lobby-, Bottom-Bar-Overflow- & 4-Spieler-Langnamen-Stresstest + `Pass3_Verify/07_bug036_hub_coop_lamps_and_namechips.png` & `07b_bug036_hub_coop_4player_namechips.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_23_hub-coop-lampen-zoom-und-spieler-namen.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/07_bug036_hub_coop_lamps_and_namechips.png` (Solo) & `07b_bug036_hub_coop_4player_namechips.png` (4 Spieler + 8 aktive Steam-Freunde-Lobbies)
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`, `6adff95`, `b903481`):**
  - `HubBunkerSceneController.cs`, `Milestone3FoundationBuilder.cs` & `Hub_Bunker.unity`: `_coopAirlockPose` exakt mittig zwischen `.coop-top-dock` und `.coop-bottom-dock` gerahmt (`(-3.14, 2.46, 1.28)` → `(-3.35, 2.88, 4.35)`, `FOV 44°`), sodass alle 4 Lampen `Mod_Coop_Lamp_0..3` samt `AirlockLampBar`-Unterkante (+`40–43 px` Puffer selbst bei ~2:1 / 8 Freunde-Lobbies) **und** alle 4 Namensfelder (+`20–27 px` Puffer unter dem Top-Dock) komplett unbeschnitten liegen.
  - `HubBunkerLiveStageController.cs`, `HubBunkerUiController.cs`, `HubBunkerScreen.uxml`/`.uss`: 3D→2D-Projektion (`TryProjectCoopLampsToViewport`) blendet für jeden gejointen Spieler ein halbtransparentes, farbcodiertes Namensfeld (`coop-lamp-chip-0..3`, Grün/Gelb/Rot, Host-/Platz-/Status-Badge) mit dynamischer Breitenbegrenzung (`88–152 px` + Ellipsis) und striktem Dock-Clamping (inkl. `margin-top: -6px`-Ausgleich in `b903481`) exakt über seiner aktiven Lampe ein (`AirlockLampBar` in `Mat_Hub20_DeviceAnthracite`). Zudem wurde `.coop-friends-list` in `b903481` als einzeiliger horizontaler `ScrollView` (`.coop-friends-scroll`, `max-height: 50px` + 8-px-Scrollbar) gekapselt sowie `.stage-open-spacer-coop` (`min-height: 96px`) und `.coop-bottom-dock` vertikal gestrafft, sodass selbst bei 8+ aktiven Steam-Freunde-Lobbies und breiten ~2:1-Viewports weder `.coop-top-dock` auf die 4 Lampen wächst noch `.coop-bottom-dock` hinter `#hub-bottom-bar` überläuft. Abgesichert durch `Pass3Hub3DVerificationPlayModeTests` (Solo, 4× 28-Zeichen-Langnamen + 8 aktive Steam-Freunde-Lobbies, 0 Bottom-Bar-Overflow, 0 Chip-über-Lampe-Überlappung & 3D-Ober-/Unterkanten-Check aller 4 Lampen).

---

### BUG-037 · Hub 2.0 Raum-Kollisionen (Aktenschrank steckt in Dossier-Tafel) + Voll-Raum-Audit & Oberflächen-Materialien
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` 5/5 + `Pass3_Verify/08_bug037_hub_dossier_and_filing_cabinet.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_24_hub-aktenschrank-in-pinnwand-und-raum-kollision.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/08_bug037_hub_dossier_and_filing_cabinet.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - `Milestone3FoundationBuilder.cs`: `DossierProp_FilingCabinet` kollisionsfrei an die Nordwand (`(-0.55, 0, 4.08)`, `rotY=180°`) neben `DossierFrame` gesetzt; zudem alle übrigen im Gesamtraum-Audit entdeckten Kollisionen (`ArmoryProp_Lockers`, `CrewProp_KitchenCounter`, `CrewProp_Sofa`, `GarageProp_PalletBack`, `PegWallBracket`, `BioBarrel`, Medbay-Monitor/Haube & Armory-Spinde in `ed594cd`) bereinigt und v3-Raum-Props per Hub-Material-Remapper auf eigene `Mat_Hub20_*`-Oberflächen (`CabinetGrey`, `LockerBlue`, `WorkshopSteel`, `CrewWood`, `BrushedStainless` für Küchenzeile) umgestellt.
  - Neuer automatisierter EditMode-Test **`Assets/_Project/Tests/EditMode/HubBunkerRealismAuditTests.cs`** (5/5 grün, in `ed594cd` um explizite Vertex-/Bounds-Checks für Medbay↔`VentDuct_West`, Medbay-Monitor↔`Pilaster_3`/Wandschrank, Pegboard↔Blueprint und Armory-Spinde erweitert) prüft dauerhaft den gesamten `Hub_Bunker.unity` auf 0 OBB-Überlappungen, 0 Decken-/Rohr-Kollisionen, 0 schwebende Möbel/Lampen, Material-Hygiene & VRAM ≤ 420 MB.

---

### BUG-038 · Hub 2.0 Decken-Hängelampen stecken in Lüftungsrohren/Deckenbalken & schweben ohne Aufhängung
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 1 & 2 + `Pass3_Verify/09_bug038_hub_ceiling_pendant_lamps.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_25_hub-deckenlampe-steckt-in-decke-kanal.png` → `Docs/Bugs/Screenshots/Pass3_Verify/09_bug038_hub_ceiling_pendant_lamps.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - `Tools/Blender/build_hub_bunker.py`: `VentDuct_West` sauber an die Westwand (`X=-4.12, Y=3.16`) versetzt und alle 8 `CeilingLamp_*`-Pendelleuchten in freie Deckenfelder mit ≥ `0,25 m` Abstand zu `CrossBeam_*`, `CeilingStringer_*` und `VentDuct_*` gesetzt; in `ed594cd` zudem Medbay-OP-Haube & Aufhängestangen (`Mod_Medbay_Lv2`) ≥ `35 cm` ostwärts von `VentDuct_West` frei gehalten (per Vertex-Check in `HubBunkerRealismAuditTests` abgesichert).
  - `add_ceiling_cage_lamp` vollständig als echte Industrie-Pendelleuchte neu konstruiert: Deckenrosette bündig an exakter Decken-Unterkante (`3,85 m` / `3,65 m`), Pendelrohr, Fassung, **hohler** Industrie-Emaille-Schirm (`Mat_Hub20_LampEnamel` außen / `Mat_Hub20_LampReflector` innen), gerundete Glasglocke und physisch verbundener 4-Bügel-Schutzkorb.

---

### BUG-039 · Hub 2.0 Crew-Ecke: Bett schneidet in Esstisch & passt nicht in die Küchen-/Ess-Zone
- **Status:** `behoben` (Commits `be9837b`, `ed594cd`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 1 & 4 + `Pass3_Verify/10_bug039_hub_crew_quarters_clean.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_26_hub-crew-ecke-bett-in-esstisch.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/10_bug039_hub_crew_quarters_clean.png`
- **Umgesetzter Fix (`be9837b`, `ed594cd`):**
  - `CrewProp_CotWest` aus der engen Küchen-/Esstisch-Ecke entfernt (`Milestone3FoundationBuilder.cs`); Küche (`CrewProp_KitchenCounter`, in `ed594cd` zusätzlich auf `Mat_Hub20_BrushedStainless` umgestellt), Sitzecke (`CrewProp_Sofa`), Vorratsregal (`Mod_Crew_SupplyRack`) und Esstisch (`Mod_Crew_MessTable` in `Mat_Hub20_CrewWood` + `Mat_Hub20_WorkshopSteel`) mit freiem Durchgang & **0 Überlappungen** arrangiert (abgesichert durch `HubBunkerRealismAuditTests`).

---

### BUG-040 · Hub 2.0 Sanitätsstation (Medbay): Objekte beibehalten, aber Geometrie & Materialien komplett überarbeiten
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P2 (Mittel / Visuelle Qualität)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 1 & 4 + `Pass3_Verify/11_bug040_hub_medbay_clinical_closeup.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_27_hub-medbay-koffer-putztextur.jpg`, `2026-12-16_28_hub-medbay-schrank-putztextur-und-klotzkreuz.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/11_bug040_hub_medbay_clinical_closeup.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - `Tools/Blender/build_hub_bunker.py`: Alle Medbay-Objekte erhalten und zwischen `Pilaster_2_W` & `Pilaster_3_W` bündig an der Westwand positioniert (in `ed594cd` zusätzlich OP-Haube/Stangen kollisionsfrei von `VentDuct_West` getrennt sowie EKG-Monitor `Mod_Medbay_Lv3` mit ≥ `10 cm` Abstand zu `Pilaster_3` und Wandschrank `Mod_Medbay_Lv1` ausgerichtet); sämtliche `Mat_Plaster`/`Mat_MetalDark`-Zuweisungen durch eigene klinische Nano-Banana-PBR-Materialien ersetzt (`Mat_Hub20_MedEnamelWhite`, `Mat_Hub20_BrushedStainless`, `Mat_Hub20_MedLeather`, `Mat_Hub20_RedCrossEnamel`).
  - Med-Koffer mit Deckelnaht, Edelstahl-Griff, Schnappverschlüssen & bündigem 4-mm-Satin-Rotkreuz; Med-Wandschrank mit Glasfront (`Mat_VehicleGlass_Dark`), Türfuge, Chromgriffen, Schloss & flachem 5-mm-Emblem statt 4-cm-Leuchtblock; Instrumententisch in gebürstetem Edelstahl, Untersuchungsliege in medizinischem Kunstleder, OP-Haube & Zentrifuge überarbeitet.

---

### BUG-041 · Hub 2.0 Bunkertür-Säulen & Drucktür-Zarge (`BlastFrame_L/R/T`) als hochwertiges Hero-Portal neu gestalten
- **Status:** `behoben` (Commits `a51e9a1`, `be9837b`, `ed594cd`) · **Priorität:** `P2 (Mittel / Visuelles Hero-Highlight)` · **Gemeldet:** 2026-12-16 (Live-Gameplay / Hub-2.0-Playtest) · **Verifiziert:** 2026-12-16 (`HubBunkerRealismAuditTests` Check 4 + `Pass3_Verify/12_bug041_hub_blast_door_hero_portal.png`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_29_hub-bunkertuer-rahmen-und-saeulen.jpg` → `Docs/Bugs/Screenshots/Pass3_Verify/12_bug041_hub_blast_door_hero_portal.png`
- **Umgesetzter Fix (`a51e9a1`, `be9837b`, `ed594cd`):**
  - `Tools/Blender/build_hub_bunker.py`: Komplettes Hero-Redesign des Luftschleusen-Portals mit gestuften monolithischen Bunker-Betonpfeilern & Sturz (`Mat_Hub20_MonolithConcrete`, 0 Gehwegplatten-Fliesen, in `ed594cd` mit sauberen konvexen Fasen gehärtet), verschraubter Panzerstahl-Druckzarge (`Mat_Hub20_BlastArmorSteel`) mit 14 Sechskant-Ankerbolzen, umlaufender schwarzer Gummi-Druckdichtung (0 Spalt zum Türblatt), verstärkten Scharnier-Konsolen, Handrad mit horizontalem & vertikalem Verriegelungsgestänge, Anthrazit-`AirlockLampBar` + Blende sowie sauber vor den Leitungen montiertem `SPERRZONE SEKTOR 01`-Schild.

---

### BUG-042 · Raider hält 9mm-Pistole verdreht/rückwärts in der Hand
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_30_raider-waffe-falsch-gehalten-und-kopf-sichtbar.jpg` (Pistole in der rechten Hand liegt verdreht am Unterarm an; Lauf zeigt Richtung Ellbogen/Achsel statt nach vorn aus der Hand)
  - `Docs/Bugs/Screenshots/2026-12-16_31_raider-kopf-verschwindet-und-waffengriff.jpg` (aus Draufsicht deutlich sichtbar: Griff steckt schräg aus der Faust, Schlitten/Lauf zeigt zurück entlang des rechten Unterarms)
- **Beobachtung (Philipp):** Die Waffe des Raiders sitzt unnatürlich und verdreht in der Hand — statt sauber am Griff gehalten mit Lauf nach vorn, klebt/clippt sie verkehrt herum am Unterarm.
- **Bereits identifizierte Ursache im Code (`Tools/Blender/char_phase2b_builders.py` & `Raider_Hostile.prefab`):**
  1. **`_build_raider_hand_pistol` (`Tools/Blender/char_phase2b_builders.py`, Z. 1515–1538):**
     - Die Pistolen-Geometrie hat ihren Lauf lokal entlang **`-Y`** (`RP9_BarrelTip` bei `(0, -0.184, 0.044)`) und den Griff entlang **`-Z`** (`RP9_Grip` bei `(0, 0.012, -0.042)`).
     - `_make_bone_anchor` (Z. 1519) setzt als Welt-Euler-Rotation in der A-Pose `(rx = -86°, ry = -12°, rz = -16°)`. Nach Rechte-Hand-Regel um `+X` bildet `R_x(-86°)` den lokalen Laufvektor `(0, -1, 0)` auf **`(0, -0.07, +0.998)` (+Z = nach oben/hinten am rechten Unterarm entlang Richtung Ellbogen/Schulter!)** ab statt nach unten/vorn aus der Hand heraus!
     - Beim Zielen (`Aim_Fire_Pistol`, Z. 1392) kippt der Arm nach vorn, sodass die verdrehte Achse den Lauf nicht sauber in Zielrichtung bringt und in Idle/Death rückwärts am Unterarm anliegt.
  2. **Zusätzlicher Check nötig:** In `Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab` (Z. 189–196) existiert zudem ein lokaler Rotation-Override auf einem Child von `Char_Raider_Firearm`; außerdem sollte `_build_raider_hand_machete` (`char_phase2b_builders.py`, Z. 1541–1564) im selben Pass auf korrekten Griff- & Klingen-Sitz geprüft werden.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - `Anchor_Hand_R` in `_build_raider_hand_pistol` (und ggf. `_build_raider_hand_machete`) sauber in der rechten Handfläche positionieren und über exakte Hand-Bone-Achsen so ausrichten, dass der **Pistolengriff exakt in der geschlossenen Faust** liegt (`RP9_Grip` umschlossen von den gecurlten Fingern) und der **Lauf (`MuzzleAnchor`) in allen Posen (`Idle_Combat`, `Walk_Patrol`, `Run_Flank`, `Aim_Fire_Pistol`, `Death`) sauber nach vorn/außen** zeigt (0 Clipping im Unterarm).
  - `Char_Raider_Firearm.fbx` (und ggf. `Char_Raider_Melee.fbx`) in Blender 5.0 neu exportieren, `Raider_Hostile.prefab` über `CharacterOverhaulBuilder` neu bauen und per Blender-/Unity-Preview-Screenshot in Aim- & Death-Pose visuell verifizieren.

---

### BUG-043 · Kopf des getöteten Raiders verschwindet beim Drüberstehen (SkinnedMesh-Frustum-Culling)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_30_raider-waffe-falsch-gehalten-und-kopf-sichtbar.jpg` (aus leicht schräger Distanz ist der Kopf mit Sturmhaube/Beanie noch sichtbar)
  - `Docs/Bugs/Screenshots/2026-12-16_31_raider-kopf-verschwindet-und-waffengriff.jpg` (sobald man direkt über dem Raider steht und hinunterschaut, ist der gesamte Kopf inkl. Maske & Mütze komplett verschwunden — nur der leere Jackenkragen ist sichtbar)
- **Beobachtung (Philipp):** Je nachdem, in welchem Winkel man über einem toten Raider steht, verschwindet sein kompletter Kopf plötzlich vollständig.
- **Bereits identifizierte Ursache im Code (`Tools/Blender/char_phase2b_builders.py`, `CharacterOverhaulBuilder.cs`, `RaiderEnemyController.cs`):**
  1. **Ausgelagerte Kopf-Submeshes mit kleiner stehender A-Pose-AABB:** In `char_phase2b_builders.py` (`build_raider_firearm_rigged` Z. 1787–1833, `build_raider_melee_rigged` Z. 1875–1955) liegen Kopf, Augen, Beanie und Maske/Kapuze in **eigenen `SkinnedMeshRenderer`-Objekten** (`L0_Body_RaiderFirearm`, `L4_Head_RaiderBeanie`, `L4_Mask_RaiderFirearm` bzw. `L0_Body_RaiderMelee`, `L2_Hood_RaiderMelee`, `L4_Bandana_RaiderMelee`), deren statische Rest-Pose-`localBounds` eng um die aufrechte Kopfhöhe (`y ≈ 1,50..1,80 m` über `root.position`) liegen.
  2. **`updateWhenOffscreen` nirgends aktiviert:** Weder `Tools/UnityBuilders/CharacterOverhaulBuilder.cs` (`RebuildRaiderHostilePrefab`, Z. 784–878; sowie Zombie-Prefabs) noch `RaiderEnemyController.cs` oder `ZombieEnemyController.cs` setzen `SkinnedMeshRenderer.updateWhenOffscreen = true` (0 Treffer im gesamten Codebase!).
  3. **Folge beim Tod:** Die `Death`-Animation (`mixamorig:Hips` `-88°` Pitch + `hips_loc = (0.08, 0.30, -0.86)`) + `EnemyCorpseGroundingHelper` verlagern den Kopf ~`1,5–1,7 m` aus der stehenden A-Pose-AABB heraus. Steht der Spieler direkt über der Leiche und blickt nach unten, liegt die veraltete stehende Kopf-AABB **über/hinter dem Kamera-Frustum** → Unity frustum-cullt **alle Kopf-`SkinnedMeshRenderer`**, während Torso & Beine weiter gerendert werden. *(Dasselbe Risiko besteht bauartbedingt auch bei toten Zombies!)*
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - In `Tools/UnityBuilders/CharacterOverhaulBuilder.cs` für alle Character-Prefabs (`Raider_Hostile.prefab`, `Zombie_Walker.prefab`, `Zombie_Runner.prefab`) sowie defensiv zur Laufzeit in `RaiderEnemyController.Awake()` / `ZombieEnemyController.Awake()` (spätestens beim Übergang in `EnterDeadPresentation()`) auf allen `SkinnedMeshRenderer` **`updateWhenOffscreen = true`** setzen (oder großzügige, alle Death-/Anim-Posen umschließende `localBounds` + `updateWhenOffscreen = true` für aktive/tote Gegner innerhalb Sichtweite).
  - Neuer PlayMode-Regressions-Test: Kamera direkt über totem Raider & totem Zombie platzieren und nach unten richten → verifizieren, dass die World-Bounds aller Kopf-`SkinnedMeshRenderer` (`L0_*`, `L4_Head_*`, `L4_Mask_*`, `L2_Hood_*`) exakt am animierten `Head`-Bone liegen und im Kamera-Frustum sichtbar bleiben.

---

### BUG-044 · In-Raid Inventar (`[Tab]`/`[I]`): Items lassen sich nicht per Drag & Drop verschieben (Tetris-Raster)
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_32_inventar-schrotflinte-nicht-ausruestbar-kein-drag-drop.jpg` (volles 6×5-Tetris-Raster mit `25/30 ZELLEN`, unten nur Hinweis auf 2-Klick-Flow ohne Drag & Drop)
  - `Docs/Bugs/Screenshots/2026-12-16_33_inventar-feuerwehraxt-nicht-ausruestbar.jpg`
- **Beobachtung (Philipp):** Im In-Raid Tetris-Inventar lassen sich Gegenstände im Kästchen-Raster nicht verschieben/umsortieren, um den begrenzten Platz sinnvoll zu nutzen — das freie Verschieben (Drag & Drop im Raster sowie zwischen Rucksack & Secure Container) ist für das Tetris-Inventar essenziell und muss zuverlässig funktionieren.
- **Bereits identifizierte Ursache im Code (`RaidInventoryOverlayController.cs` & `RaidGameCoordinator.ActionsAndLoot.cs`):**
  1. **Kein Drag & Drop implementiert (`RaidInventoryOverlayController.cs`, Z. 340–361, 441–554):** Es gibt keinerlei `PointerDownEvent`/`PointerMoveEvent`/`PointerUpEvent`-Handling, keinen Drag-Ghost und keine Zielzellen-Vorschau. Es existiert ausschließlich ein versteckter 2-Klick-Workaround („Item anklicken → leere Zelle anklicken“).
  2. **Selbst 2-Klick-Verschieben scheitert in typischen Fällen:**
     - **Eigener Footprint blockiert:** Klickt man zum Verschieben eines Mehr-Zellen-Items (z. B. `3×1`-Schrotflinte 1 Feld nach rechts oder `1×3`-Axt 1 Feld nach unten) auf eine Zelle, die noch vom eigenen Tile überdeckt ist, fängt der `tile`-Button (`RenderGridItems`, Z. 488–505) den Klick ab und wählt nur das Item erneut aus statt `MoveItemRequested` auszulösen.
     - **Strikte Top-Left-Zielzelle ohne Preview:** `HandleCellClicked` übergibt die geklickte Zelle hart als linke obere Ecke `(targetX, targetY)` ohne Hover-Feedback oder sinnvolle Footprint-Zentrierung; klickt man z. B. bei einem `1×2`-Item auf die untere freie Zelle, schlägt `CanPlaceRect` still/mit Fehlermeldung fehl.
  3. **Co-op-Client-Blocker (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 244, 257, 283, 300):** `if (!IsAuthority) return false;` blockiert Move/Rotate/Transfer/Drop auf verbundenen Co-op-Clients komplett.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Vollwertiges Tarkov-Drag & Drop in `RaidInventoryOverlayController`:**
    - `PointerDown` auf beliebigem Item-Tile startet nach kurzem Drag-Threshold (z. B. `5 px`, damit normaler Klick weiter das Item im Inspector auswählt) einen flüssigen Drag mit halbtransparentem **Drag-Ghost** (korrekte Größe & Rotation, merkt sich angeklickten Zell-Offset im Item).
    - **Live-Zielzellen-Vorschau** während des Ziehens über Rucksack **und** Secure Container (grünes Highlight = passt / Stack-Merge möglich; rotes Highlight = blockiert); **`[R]` während des Drags dreht den Ghost live um 90°**!
    - `PointerUp` ruft sauber `MoveItemRequested` (innerhalb desselben Grids — inkl. Überlappung mit der eigenen alten Position!) bzw. `TransferItemRequested` (zwischen Rucksack ↔ Secure Container) oder Stack-Merge auf; Fallback-2-Klick-Bedienung bleibt optional erhalten.
  - Co-op-Client-Unterstützung (Client-Inventory-Mutationen sauber lokal + ServerRpc-Sync an Host-Participant) prüfen und absichern.
  - Automatisierte UITK-PlayMode-Tests für Drag & Drop (innerhalb Rucksack inkl. eigenem Footprint-Overlap, Drehen mit `[R]` während Drag, Drag in Secure Container & zurück, Stack-Merge).

---

### BUG-045 · Im Raid gefundene Nahkampf- & Schusswaffen lassen sich nicht anlegen / tauschen
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_32_inventar-schrotflinte-nicht-ausruestbar-kein-drag-drop.jpg` (gefundene `12G Pump-Action Schrotflinte` im Rucksack → Action-Button ausgegraut als `NICHT BENUTZBAR`)
  - `Docs/Bugs/Screenshots/2026-12-16_33_inventar-feuerwehraxt-nicht-ausruestbar.jpg` (gefundene `Feuerwehraxt` im Rucksack → Action-Button ausgegraut als `NICHT BENUTZBAR`)
- **Beobachtung (Philipp):** Waffen, die man im laufenden Raid findet — sowohl Nahkampfwaffen (z. B. `Feuerwehraxt`, `Kampfmesser`) als auch Schusswaffen (z. B. `12G Pump-Action Schrotflinte`, MP, Karabiner) — landen zwar im Rucksack, lassen sich aber im Raid überhaupt nicht anlegen oder gegen die aktuell ausgerüstete Brechstange bzw. Schusswaffe tauschen.
- **Bereits identifizierte Ursache im Code (`RaidInventoryOverlayController.cs`, `RaidLifecycleState.cs`, `PlayerCombatBridge.cs`):**
  1. **UI blockiert Waffen (`RaidInventoryOverlayController.cs`, Z. 734–741):** Der primäre Action-Button `_btnUse` prüft nur `selectedDef.IsUsableInRaid` (gilt ausschließlich für Verbrauchs-/Medizin-Items). Für `ItemCategory.MeleeWeapon` und `ItemCategory.Firearm` bleibt er deaktiviert (`"NICHT BENUTZBAR"`); außerdem fehlen im In-Raid-Inventar sichtbare Equipment-Slots für die aktuell getragene Nahkampf- & Schusswaffe.
  2. **Fehlende Simulations-Operation (`Core.Simulation/RaidLifecycleState.cs`, Z. 123–128):** `ActiveRaidLoadout` hat `MeleeWeaponId`, `FirearmWeaponId` und `AmmoItemId` als rein interne Start-Werte (`private set;`) — es gibt **keine `TryEquipWeaponFromGrid(...)`-Logik** zum Tauschen einer Rucksack-Waffe in den aktiven Waffen-Slot (inkl. Rücklage der alten Waffe ins Grid, Kaliber-/Munitionswechsel und sauberer Behandlung von Waffen-Mods).
  3. **Kein Live-Waffenwechsel in `PlayerCombatBridge` (`PlayerCombatBridge.cs`, Z. 385–431):** `EquipWeaponsAndAttachments(...)` baut aktuell nur ein neues `ActiveRaidLoadout` von Null auf (für Hub/Tests), statt im laufenden Raid live `PlayerCombatState` (Waffenstats, Magazinkapazität, aktive Munitionssorte `ammo_9mm`/`ammo_12g`/`ammo_556`, Reserve-Abgleich), das First-Person-Viewmodel (`SyncWeaponVisuals()`) und den Co-op-Status (`CoopRaidParticipantSystem.UpdateWeaponState`) umzuschalten.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **`Core.Simulation` (`ActiveRaidLoadout` & `HubRaidSession`):** Deterministische Methode `TryEquipWeaponFromGrid(string instanceId, bool fromSecure, WeaponCatalogConfig catalog, ...)` für `ItemCategory.MeleeWeapon` und `ItemCategory.Firearm`:
    - Entfernt die ausgewählte Waffe aus dem Grid, setzt sie als aktive `MeleeWeaponId` bzw. `FirearmWeaponId` (inkl. passender `AmmoItemId` aus `WeaponCatalogConfig`) und platziert die zuvor ausgerüstete Waffe **atomar** zurück ins Grid (nutzt den frei gewordenen Platz der neuen Waffe direkt mit — wenn die alte Waffe trotzdem nicht passt, z. B. `1×2` → `3×1`, sauberer Rollback oder optional direktes Ablegen als World-Drop nach `BUG-046`).
    - Magazin-Munition der alten Schusswaffe wird beim Tausch sauber zurück ins Rucksack-Munitionskonto gebucht (kein Munitionsverlust!), und ggf. montierte Mods der alten Schusswaffe werden nicht stillschweigend vernichtet (bleiben geschützt bzw. werden sauber in den Rucksack/Slot überführt).
  - **`Game.Runtime` (`PlayerCombatBridge` + `RaidGameCoordinator`):** Neue Methode `SwapActiveWeaponInRaid(...)`, die `PlayerCombatState`-Weapon-Stats, Magazin/Reserve-Munition für das neue Kaliber, First-Person-Viewmodel (`SyncWeaponVisuals()`), HUD (`RefreshRaidHud()`) und Co-op-Avatar-Replication live umschaltet (ohne HP/Stamina/Infektion zurückzusetzen!).
  - **UI (`RaidInventoryOverlay.uxml` + `RaidInventoryOverlayController`):**
    - Kompakte **Ausrüstungs-Zeile / aktive Waffen-Slots (`[1] NAHKAMPF` & `[2] SCHUSSWAFFE`)** im Overlay sichtbar machen (auch als Drop-Ziel für Drag & Drop aus `BUG-044`!).
    - Für ausgewählte Nahkampf-/Schusswaffen im Grid wird `_btnUse` aktiv mit Beschriftung **`AUSRÜSTEN / TAUSCHEN`** (statt `"NICHT BENUTZBAR"`).
  - Absicherung via Headless-Tests (`dotnet test`) & PlayMode-Tests (Feuerwehraxt ↔ Brechstange, 12G Schrotflinte ↔ 9mm Pistole inkl. Kaliber-Wechsel & Viewmodel-Swap).

---

### BUG-046 · Gedroppte Inventar-Items verschwinden spurlos statt wieder aufhebbar in der Welt zu liegen
- **Status:** `offen` · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay)
- **Screenshots:**
  - `Docs/Bugs/Screenshots/2026-12-16_32_inventar-schrotflinte-nicht-ausruestbar-kein-drag-drop.jpg` (Button `ABLEGEN / DROPPEN` im In-Raid-Inventar)
- **Beobachtung (Philipp):** Wenn man Gegenstände im Raid über `ABLEGEN / DROPPEN` aus dem Inventar ablegt (z. B. um Platz zu schaffen oder mit Co-op-Freunden zu teilen), landen sie nicht in der Spielwelt, sondern verschwinden endgültig. Abgelegte Gegenstände müssen wieder in der Welt liegen und erneut aufgehoben werden können — entweder als kleines Item-/Waffen-3D-Modell oder in einer kompakten gelben Loot-Tasche/Box analog zum Raider-Drop.
- **Bereits identifizierte Ursache im Code (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 298–330):**
  - `RequestDropRaidItem(string instanceId, bool fromSecureContainer)` entfernt das Item lediglich über `_session.TryDropRaidItem(...)` aus dem `InventoryGrid`, aktualisiert Gewicht/Munition und zeigt den Toast `"Abgelegt: <Name> x<Menge>"` — **spawnt aber keinerlei Welt-Objekt und keinen `LootContainerInteractable` in der Szene!**
  - Dabei ist die benötigte Basis bereits vorhanden: `RaiderEnemyController.SpawnLootPouch()` (Z. 526–569) nutzt bereits dynamische `LootContainerInteractable`-Drops (`ConfigureRuntimeDrop` + `_coordinator.RegisterDynamicLootContainer`), und unter `Assets/_Project/Resources/Weapons/World/` liegen bereits alle **7 armlosen 3D-Welt-Waffen-Prefabs** (`WP_Crowbar_World`, `WP_CombatKnife_World`, `WP_FireAxe_World`, `WP_Pistol9mm_World`, `WP_Smg9mm_World`, `WP_Shotgun12g_World`, `WP_Carbine556_World`) vor!
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Neuer Welt-Drop-Spawner in `RaidGameCoordinator` (Host-authoritative):**
    - Beim `RequestDropRaidItem` spawnt der Host das abgelegte Item per Boden-Raycast (`Physics.Raycast` + Terrain-Fallback, sauber geerdet, leichter radialer Versatz bei Mehrfach-Drops, 0 Boden-Clipping) direkt vor dem Spieler (`~0,85 m` vor Blickrichtung).
    - **Hybrid-Visuals (sofort hochwertig & erweiterbar):**
      - **Waffen (`MeleeWeapon` / `Firearm`):** Instanziieren direkt ihr passendes armloses 3D-Weltmodell aus `Resources/Weapons/World/WP_*_World.prefab` (flach/realistisch auf dem Boden liegend + dezenter Interaktions-Highlight).
      - **Übrige Items (Medizin, Munition, Proviant, Loot, Mods):** Spawnen eine kompakte, klar erkennbare **taktische gelbe Drop-Tasche/Box** (sauberes kleines Prop/Mesh im ZSE-Quarantäne-Gelb analog zum Raider-Loot-Pouch; später optional pro Item-Familie um dedizierte Kleinteil-Modelle erweiterbar).
    - **Wiederaufheben & Clean-Despawn:** Jedes abgelegte Objekt trägt einen `LootContainerInteractable` (`ConfigureRuntimeDrop`), wird über `RegisterDynamicLootContainer(...)` registriert, zeigt im HUD die `[E]`-Aufhebe-Anzeige mit Item-Name & Menge und **wird beim erfolgreichen Aufheben sauber aus der Welt entfernt** (`Destroy` + Unregister statt grauer Klotz-Überreste).
    - **Co-op-Fähigkeit:** Dynamische Spieler-Drops über `RaidAuthorityNetworkState` an Clients replizieren (Item-Sharing unter Freunden im Co-op!).
  - Absicherung per PlayMode-Test: Item droppen → World-Drop existiert geerdet vor Spieler → `[E]` aufheben → Item ist exakt mit Menge zurück im Rucksack und World-Drop-GameObject ist sauber entfernt.

---

### BUG-047 · Windows-`.exe`- / Desktop-Verknüpfungs-Icon stark unscharf & verwaschen
- **Status:** `offen` · **Priorität:** `P2 (Mittel / Polish & Branding)` · **Gemeldet:** 2026-12-16 (Live-Build / Desktop-Verknüpfung)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_34_windows-exe-verknuepfung-logo-unscharf.png` (Windows-Desktop-Verknüpfung zu `zse.exe` bei 48×48 px — `ZSE`-Schriftzug, Schildkanten und gelbe Akzente komplett matschig/unscharf)
- **Beobachtung (Philipp):** Erstellt man eine Windows-Verknüpfung von `zse.exe`, ist das angezeigte Desktop-Logo stark unscharf und verwaschen.
- **Bereits identifizierte Ursache im Code & Build (`ProjectSettings.asset`, `T_UI_ZseEmblem.png.meta`, `Builds/zse.exe`):**
  1. **Nur eine einzige 1024×1024-Textur für alle 8 Icon-Größen (`ProjectSettings/ProjectSettings.asset`, Z. 322–371):** Alle Standalone-Icon-Slots (`1024`, `512`, `256`, `128`, `64`, `48`, `32`, `16`) verweisen auf dieselbe `Assets/_Project/Art/UI/T_UI_ZseEmblem.png` (`guid: bc13cd6592914fc49912c536e62f5e04`).
  2. **Weiches Unity-Downsampling + Standalone-Kompression (`T_UI_ZseEmblem.png.meta`, Z. 10 & Z. 91):** `T_UI_ZseEmblem.png` hat `enableMipMap: 0` und für `Standalone` `textureCompression: 1` (verlustbehaftete GPU-Kompression). Beim Build skaliert Unity diese eine 1024×1024-Textur weich (ohne Lanczos / ohne Kanten-Nachschärfung) herunter und bettet die kleinen Stufen (`16/24/32/48/64 px`) verwaschen als `BMP/DIB` in `zse.exe` (`RT_GROUP_ICON 103`) ein — per PE-Extraktion aus `Builds/zse.exe` direkt verifiziert: `256×256` ist scharf (allerdings unkomprimiertes `270 KB`-DIB statt PNG), aber `48×48` und `32×32` sind bereits in der `.exe` sichtbar verwaschen!
  3. **Unused `.ico` & Rand-/Kontrast-Verlust bei kleinen Größen:** `Docs/Art/Logo/ZSE_DesktopIcon.ico` ist nicht an den Build angebunden. Zudem verschenkt `T_UI_ZseEmblem.png` ~16 % Höhe an transparentem Rand (`BBOX: 46,79..978,944`), und feine Kratzer/dünne Warnstreifen/weiche Schatten verwaschen bei 48×48 / 32×32 px gegen helle Desktop-Hintergründe.
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Eigene, größenoptimierte & unkomprimierte App-Icon-Serie (`Assets/_Project/Art/UI/AppIcons/T_AppIcon_<size>.png`):** Aus dem scharfen 1024×1024-Master per Python/Pillow (`Lanczos` + kontrollierte Unsharp-Maske je Zielgröße, enger Crop auf ~94–96 % Canvas-Füllung, klarer dunkler Außenkontrast am Schildrand für helle & dunkle Desktops) dedizierte PNGs für **`1024`, `512`, `256`, `128`, `64`, `48`, `32`, `16`** erzeugen.
  - Alle `T_AppIcon_*.png` in Unity mit **`textureCompression = Uncompressed (RGBA32)`**, `mipmapEnabled = false`, `alphaIsTransparency = true` und exakter `maxTextureSize` importieren und in `ProjectSettings.asset` (`PlayerSettings.SetIcons` für `NamedBuildTarget.Standalone`) 1:1 dem jeweiligen Größen-Slot zuweisen (zusätzlich `Docs/Art/Logo/ZSE_DesktopIcon.ico` synchron neu bauen inkl. PNG-komprimiertem `256×256`-Layer und optional im `SteamBuildPostProcessor` gegen `zse.exe` verifizieren).
  - Nach Rebuild per PE-`RT_GROUP_ICON`-Extraktion visuell prüfen, dass `16×16`, `32×32`, `48×48`, `64×64` und `256×256` gestochen scharf sind (Hinweis für den Test auf Windows: Icon-Cache/Verknüpfung nach Rebuild neu laden).

---

### BUG-048 · Co-op-Client spawnt beim Raid-Start außerhalb/unterhalb der Map statt beim Host
- **Status:** `offen` · **Priorität:** `P0 (Kritisch · Co-op Blocker)` · **Gemeldet:** 2026-12-16 (Erster 2-PC-Steam-Live-Co-op-Playtest!)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-16_35_coop-client-spawnt-ausserhalb-map.jpg` (Steam-Lobby & Verbindung aktiv — `TRUPP-STATUS` zeigt `Tester 100/100 HP` & `Kikkinikki (DU) 100/100 HP` — aber der Client befindet sich unterhalb/außerhalb der schwebenden Map-Ecke im grauen Nichts und `RAID-ZEIT` steht fest auf `00:00`)
- **Beobachtung (Philipp):** Im ersten 2-PC-Live-Co-op-Test funktionierten Steam-Lobby, Join und Verbindung sauber, aber beim Übergang in die Raid-Map spawnte der Mitspieler (Client) außerhalb/unterhalb der Map statt gemeinsam mit dem Host am selben Sektor-Spawnpunkt. Zusätzlich zeigt das Client-HUD im Screenshot `RAID-ZEIT: 00:00`.
- **Bereits identifizierte Ursache im Code (`RaidGameCoordinator.cs`, `RaidAuthorityNetworkState.cs`, `RaidGameCoordinator.ActionsAndLoot.cs` & `HudAndLifecycle.cs`):**
  1. **Client überspringt `InitializeSceneForActiveRaid()` und `ResetPlayerToSpawn()` komplett (`RaidGameCoordinator.cs`, Z. 221–254):**
     - Beim Co-op-Start lädt der Host die Raid-Szene über NGO `NetworkSceneManager.LoadScene(...)`. Auf dem Client ist `ZseGameApp.HasPendingSceneRaid == false` **und** `IsAuthority == false`.
     - Dadurch springt `RaidGameCoordinator.Start()` auf dem Client direkt in `else { SyncSceneState(); }` — `ResetPlayerToSpawn()` wird auf dem Client **nie aufgerufen**!
     - `PlayerRig` steht in `Map01_Lindenstrasse.unity` / `Map02_Altstadt.unity` standardmäßig an der Prefab-Origin **`(0, 0, 0)`** (`PlayerRig.prefab`, Z. 594; `WorldCompilerEditor.cs`, Z. 618–625) — exakt an der äußersten Kartenecke **unterhalb** des Randhügel-Terrains (`y ≈ 15–20 m`)!
  2. **Kein Host→Client-Spawn-Sync in `RaidAuthorityNetworkState.cs`:**
     - Der Host wählt seinen Spawnpunkt zufällig über `_largeMapRuntime.TryPickSpawnPoint(Environment.TickCount, ...)` (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 263–268), repliziert diesen Spawnpunkt aber **nirgends** als `NetworkVariable<Vector3>` / `SpawnYaw` oder per `ClientRpc` an die Clients!
     - Sobald der Client über `RefreshClientHudFromNetworkState()` (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 80–86) wieder Bewegungsfreiheit erhält (`_playerController.enabled = true`), fällt er sofort von `(0, 0, 0)` unter der Map ins Leere und meldet diese ungültige Position per `SubmitLocalClientPoseIfNeeded()` (Z. 1287–1327) zurück an den Host!
  3. **Folgefehler beim Client-Raid-Start (ebenfalls im Screenshot sichtbar):**
     - `SyncSceneState()` (Z. 288–297) schaltet auf dem Client initial `_raidCameraRig.SetActive(false)` (weil das lokale `_session.Phase` noch `Hub` ist) und `RefreshClientHudFromNetworkState()` aktiviert `_raidCameraRig` nicht wieder zuverlässig und initialisiert `_combatBridge` nicht mit dem gewählten Client-Loadout (`ZseGameApp.SelectedLoadout`).
     - `RefreshClientRaidHudFromNetwork` (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 522–571) ruft **nie** `_raidHud.ApplyCombatState(...)` mit `netAuth.RaidRemainingSeconds.Value` + Client-`snap` (`Health`, `LegStamina`, `ArmStamina`, `AmmoInMag`, `AmmoReserve`) auf → `RAID-ZEIT` bleibt dauerhaft auf **`00:00`**!
- **Geplanter Fix-Ansatz (noch nicht umgesetzt):**
  - **Host-authoritative Squad-Spawn-Replikation (`RaidAuthorityNetworkState.cs`):**
    - Neue Server-Write-`NetworkVariable<Vector3> SquadSpawnPosition`, `NetworkVariable<float> SquadSpawnYawDegrees` und `NetworkVariable<bool> HasValidSquadSpawn` (vom Host direkt nach `ResetPlayerToSpawn()` gesetzt).
    - Auf dem Client bleibt `_playerController` (`CharacterController` + Gravity) **gesperrt** und es wird **keine** Client-Pose gesendet, bis `HasValidSquadSpawn.Value == true` ist!
    - Sobald `HasValidSquadSpawn.Value == true` (oder per `TeleportClientToSquadSpawnClientRpc` beim Join), berechnet der Client deterministisch nach seinem Squad-Slot-Index (`1..3`) einen sauberen Formations-Versatz neben dem Host (`~1,8–2,2 m` seitlich/versetzt), führt ein **Boden-Raycast + Terrain-Height-Fallback** durch (`groundY + 0,08 m`), teleportiert `PlayerRig` mit temporär deaktiviertem `CharacterController` exakt neben den Host, ruft `SyncLookFromTransform()` auf, aktiviert `_raidCameraRig.SetActive(true)` und initialisiert `_combatBridge` sauber mit `ZseGameApp.SelectedLoadout`!
    - **Sicherheitsnetz (`WorldCompilerEditor.cs`):** Zusätzlich den Default-Transform von `PlayerRig` in kompilierten Szenen direkt auf `_raidSpawnPosition` (`PlayerSpawns[0]`) statt `(0, 0, 0)` setzen, sodass `PlayerRig` niemals unterhalb der Karte startet.
  - **Client-HUD-Parität (`RefreshClientRaidHudFromNetwork`):** `netAuth.RaidRemainingSeconds.Value`, Lebenspunkte, Bein-/Arm-Stamina, Magazin/Reserve & ausgerüstete Waffe aus `snap` + lokalem `CombatState` vollständig ans Client-HUD übergeben (`RAID-ZEIT` zählt live synchron zum Host!).
  - **Automatisierter NGO-PlayMode-Test:** 2-Peer Host+Client-Test auf `Map01_Lindenstrasse` — verifizieren, dass der Client innerhalb von ≤ `3,5 m` Abstand neben dem Host **über dem Terrain** (nicht bei `(0,0,0)`) spawnt, beide Spieler einander per 3D-Avatar sehen und `RaidRemainingSeconds > 0` im Client-HUD ankommt.

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
