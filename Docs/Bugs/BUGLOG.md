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
| **BUG-042** | P1 | Gegner / Character-Rig & Waffe | Raider (`Char_Raider_Firearm` & `Char_Raider_Melee`) hält Waffe verdreht/rückwärts in der Hand — Lauf/Klinge zeigt Richtung Unterarm statt nach vorn | `behoben` | `e69e254` | `2026-12-16_30`, `31` → `Pass4_Verify/01`, `01b` |
| **BUG-043** | P1 | Gegner / Rendering & Culling | Kopf eines getöteten Raiders verschwindet vollständig beim Drüberstehen (Frustum-Culling durch statische A-Pose-`SkinnedMeshRenderer`-Bounds) | `behoben` | `e69e254` | `2026-12-16_30`, `31` → `Pass4_Verify/01` |
| **BUG-044** | P1 | In-Raid UI / Inventar-Interaktion | Items im In-Raid Tetris-Raster lassen sich nicht per Drag & Drop verschieben (kein Drag-System; 2-Klick-Move blockiert bei eigenem Footprint-Overlap & Co-op-Clients) | `behoben` | `1d09290` | `2026-12-16_32`, `33` → `Pass4_Verify/02` |
| **BUG-045** | P1 | Gameplay / In-Raid Waffenwechsel | Im Raid gefundene Nahkampf- & Schusswaffen (z. B. Feuerwehraxt, 12G Schrotflinte) zeigen `NICHT BENUTZBAR` und lassen sich nicht anlegen oder tauschen | `behoben` | `1d09290` | `2026-12-16_32`, `33` → `Pass4_Verify/02` |
| **BUG-046** | P1 | Gameplay / World-Loot & Drop | Aus dem Inventar gedroppte Gegenstände (`ABLEGEN / DROPPEN`) werden spurlos gelöscht statt als wieder aufhebbares Welt-Objekt / Loot-Behältnis im Raid zu spawnen | `behoben` | `1d09290` | `2026-12-16_32` → `Pass4_Verify/03` |
| **BUG-047** | P2 | Build / App-Icon (Windows `.exe`) | Desktop-Verknüpfung / Windows-`.exe`-Icon (`zse.exe`) wirkt bei 48×48 / 32×32 px extrem unscharf und verwaschen | `behoben` | `d0327d7` | `2026-12-16_34` → `Pass4_Verify/04`, `04b` |
| **BUG-048** | P0 | Co-op / Spawn & Client-Start | Co-op-Client spawnt beim Raid-Start außerhalb/unterhalb der Map bei `(0,0,0)` im Nichts statt gemeinsam neben dem Host (+ `RAID-ZEIT: 00:00` & fehlende Client-Loadout-/Kamera-Init) | `behoben` | `3f52c96` | `2026-12-16_35` + NGO-2-Peer-PlayMode |
| **BUG-049** | P1 | Feature / UI-Optionsfenster | Neues Optionsfenster (Hauptmenü, Hub & optional Raid-`[Esc]`): Kategorie **Grafik** (Vollbild ↔ Fenstermodus, persistent gespeichert) + Kategorie **Audio** (Tab/Button bereits angelegt, vorerst unbelegt) | `offen` | — | — |
| **BUG-050** | P1 | Feature / Build, Installer & Updater | Windows-Installer & Auto-Updater für ZSE, um das Spiel einfach zu installieren und direkt aus Git (GitHub Releases / Git-Distributions-Repo) aktuell zu halten | `offen` | — | — |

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
- **Status:** `behoben` (Commit `e69e254`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass4Bug042And043RaiderAndCullingPlayModeTests` + `Pass4_Verify/01` & `01b`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_30` & `31` → `Docs/Bugs/Screenshots/Pass4_Verify/01b_bug042_raider_aim_pistol.png` & `01_bug042_043_dead_raider_grip_and_head.png`
- **Umgesetzter Fix (`e69e254`):**
  - `Tools/Blender/char_phase2b_builders.py`: Neue exakte Hand-Bone-Basis-Funktion `_make_bone_anchor_matrix(...)` auf `mixamorig:RightHand` für **sowohl `_build_raider_hand_pistol` als auch `_build_raider_hand_machete`** (beide hatten invertierte Achsen mit `dot(wep, forearm) = -0.49` / `-0.59`). Jetzt zeigt der Lauf (`MuzzleAnchor`) bzw. die Machetenklinge in allen Posen (`Idle_Combat`, `Walk_Patrol`, `Run_Flank`, `Aim_Fire_Pistol`, `Death`) sauber nach vorn aus der geschlossenen Faust (`dot = +0.85..+1.00`, 0 Unterarm-Clipping).
  - Phase-2B-Gear-Helfer lokal in `char_phase2b_builders.py` gekapselt (Character-Pipeline v2 `f54b148` / `Char_Survivor_Hub` komplett unberührt), `Char_Raider_Firearm.fbx` & `Char_Raider_Melee.fbx` über Blender 5.0.1 neu exportiert und `Raider_Hostile.prefab` inkl. Map01/Map02 via `CharacterOverhaulBuilder.BuildPhase2B` aktualisiert.

---

### BUG-043 · Kopf des getöteten Raiders verschwindet beim Drüberstehen (SkinnedMesh-Frustum-Culling)
- **Status:** `behoben` (Commit `e69e254`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass4Bug042And043RaiderAndCullingPlayModeTests` 2/2 + `Pass4_Verify/01`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_30` & `31` → `Docs/Bugs/Screenshots/Pass4_Verify/01_bug042_043_dead_raider_grip_and_head.png`
- **Umgesetzter Fix (`e69e254`):**
  - `Tools/UnityBuilders/CharacterOverhaulBuilder.cs` (`EnableSkinnedMeshOffscreenUpdates`): Aktiviert `SkinnedMeshRenderer.updateWhenOffscreen = true` für alle `SkinnedMeshRenderer` auf `Raider_Hostile.prefab`, `Zombie_Walker.prefab` und `Zombie_Runner.prefab`.
  - Defensiv zusätzlich in `RaiderEnemyController.cs` und `ZombieEnemyController.cs` (`EnableSkinnedMeshOffscreenBounds()` beim Start und beim Tod), damit Kopf/Beanie/Maske/Kapuze bei liegenden Leichen aus keinem Draufsicht-Winkel weggecullt werden.
  - Abgesichert per PlayMode-Regressions-Test (`Pass4Bug042And043RaiderAndCullingPlayModeTests`: Top-Down-Kamera direkt über totem Raider & totem Zombie prüft `updateWhenOffscreen`, World-Bounds am `Head`-Bone und Frustum-Sichtbarkeit).

---

### BUG-044 · In-Raid Inventar (`[Tab]`/`[I]`): Items lassen sich nicht per Drag & Drop verschieben (Tetris-Raster)
- **Status:** `behoben` (Commit `1d09290`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass4InventoryDragAndEquipUiTests` + `Pass3RaidInventoryLayoutPlayModeTests` + `Pass4_Verify/02`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_32` & `33` → `Docs/Bugs/Screenshots/Pass4_Verify/02_bug044_045_raid_inventory_equip_slots.png`
- **Umgesetzter Fix (`1d09290`):**
  - `RaidInventoryOverlayController.cs` + `RaidInventoryOverlay.uxml/.uss`: Vollwertiges Tarkov-Drag & Drop über `PointerDown`/`PointerMove`/`PointerUp` mit `TrickleDown`-Capture, 5-px-Drag-Threshold (normale Klicks selektieren weiter sauber im Inspector), halbtransparentem Drag-Ghost inkl. geklicktem Zell-Offset, grüner/roter Zielzellen-Vorschau über Rucksack & Secure Container sowie **`[R]`-Live-Rotation während des Ziehens**.
  - Unterstützt Verschieben im selben Grid **inkl. Überlappung mit dem eigenen alten Footprint**, Transfer Rucksack ↔ Secure Container, Stack-Merge, direktes Ziehen von Waffen auf die Equipment-Slots sowie Co-op-Client-Inventaraktionen (`RaidGameCoordinator.ActionsAndLoot.cs`).

---

### BUG-045 · Im Raid gefundene Nahkampf- & Schusswaffen lassen sich nicht anlegen / tauschen
- **Status:** `behoben` (Commit `1d09290`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass4BugfixSimulationTests` 4/4 + `Pass4InRaidWeaponSwapAndWorldDropPlayModeTests` 2/2 + `Pass4_Verify/02`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_32` & `33` → `Docs/Bugs/Screenshots/Pass4_Verify/02_bug044_045_raid_inventory_equip_slots.png`
- **Umgesetzter Fix (`1d09290`):**
  - `Core.Simulation` (`RaidLifecycleState.cs`, `CombatSystem.cs`): Deterministische atomare Methoden `ActiveRaidLoadout.TryEquipWeaponFromGrid(...)`, `HubRaidSession.TryEquipRaidWeapon(...)` und `PlayerCombatState.SwapActiveWeaponInRaid(...)` für `MeleeWeapon` und `Firearm` inkl. Nutzung des frei werdenden Grid-Platzes, Rückbuchung der Magazin-Munition, Kaliber-/Ammo-ID-Wechsel und Mod-Schutz.
  - `Game.Runtime` (`PlayerCombatBridge.cs`, `RaidGameCoordinator.ActionsAndLoot.cs`, `RaidAuthorityNetworkState.cs`): Live-Waffenwechsel schaltet `PlayerCombatState`, Magazin/Reserve, First-Person-Viewmodel (`SyncWeaponVisuals()`), HUD und Co-op-Avatar-Replication (`RequestClientSwapWeaponServerRpc`) um, ohne HP/Stamina/Infektion zurückzusetzen.
  - `RaidInventoryOverlay.uxml/.uss/.cs`: Neue kompakte Equipment-Zeile (`[1] NAHKAMPF` & `[2] SCHUSSWAFFE`, auch direkt als Drag-&-Drop-Ziel) und aktiver amberfarbener Button **`AUSRÜSTEN / TAUSCHEN`** statt `NICHT BENUTZBAR`.

---

### BUG-046 · Gedroppte Inventar-Items verschwinden spurlos statt wieder aufhebbar in der Welt zu liegen
- **Status:** `behoben` (Commit `1d09290`) · **Priorität:** `P1 (Hoch)` · **Gemeldet:** 2026-12-16 (Live-Gameplay) · **Verifiziert:** 2026-12-16 (`Pass4InRaidWeaponSwapAndWorldDropPlayModeTests` 2/2 + `Pass4_Verify/03`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_32` → `Docs/Bugs/Screenshots/Pass4_Verify/03_bug046_world_drops_weapon_and_pouch.png`
- **Umgesetzter Fix (`1d09290`):**
  - `RaidGameCoordinator.ActionsAndLoot.cs` + `LootContainerInteractable.cs` + `RaidAuthorityNetworkState.cs`: `RequestDropRaidItem` spawnt abgelegte Gegenstände Host-authoritativ geerdet per Boden-Raycast + Terrain-Fallback `~0,85 m` vor dem Spieler (mit leichtem radialem Versatz bei Mehrfach-Drops).
  - **Hybrid-Visuals:** Waffen nutzen direkt ihre fertigen armlosen 3D-Welt-Prefabs (`Resources/Weapons/World/WP_*_World.prefab`, flach auf dem Boden liegend); alle übrigen Items spawnen als kompakte gelbe taktische Drop-Box/Tasche analog zum Raider-Drop.
  - Beim Wiederaufheben per `[E]` wird der Drop sauber entfernt (`DestroyOnLoot = true` → `Destroy` + Unregister) und im Co-op über `CoopWorldDropNetEntry` / `RequestClientDropWorldItemServerRpc` / `GrantClientLootPickupClientRpc` für alle Spieler synchronisiert.

---

### BUG-047 · Windows-`.exe`- / Desktop-Verknüpfungs-Icon stark unscharf & verwaschen
- **Status:** `behoben` (Commit `d0327d7`) · **Priorität:** `P2 (Mittel / Polish & Branding)` · **Gemeldet:** 2026-12-16 (Live-Build) · **Verifiziert:** 2026-12-16 (`Pass4_Verify/04` + PE-`RT_GROUP_ICON`-Extraktion aus neuem `Builds/zse.exe` in `Pass4_Verify/04b`)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_34` → `Docs/Bugs/Screenshots/Pass4_Verify/04_bug047_app_icons_sharpness_sheet.png` & `04b_bug047_exe_pe_extracted_icons.png`
- **Umgesetzter Fix (`d0327d7`):**
  - Neues Pipeline-Skript `Tools/ArtPipeline/build_app_icons.py`: Erzeugt aus dem 1024×1024-Master (`T_UI_ZseEmblem.png`) eng gecroppte (~95 % Füllung), über premultiplied-Alpha-Lanczos + größenspezifische Unsharp-Maske geschärfte App-Icon-PNGs (`16`, `32`, `48`, `64`, `128`, `256`, `512`, `1024`) unter `Assets/_Project/Art/UI/AppIcons/` sowie ein synchrones `Docs/Art/Logo/ZSE_DesktopIcon.ico` (7 PNG-Layer `16..256`).
  - Alle 8 `T_AppIcon_*.png` als **unkomprimiertes `RGBA32`** (`mipmapEnabled = false`, `alphaIsTransparency = true`) importiert und in `ProjectSettings/ProjectSettings.asset` 1:1 den Standalone-Icon-Slots zugewiesen.
  - Frischer Windows-x64-Build (`Builds/zse.exe`, `steam_appid.txt = 480`, `steam_api64.dll` verifiziert) erstellt; direkte PE-Extraktion (`RT_GROUP_ICON 103`, 9 Größen `16..256`) bestätigt gestochen scharfe Icons auf hellem Desktop und dunkler Taskleiste. *(Hinweis: Windows-Explorer-Icon-Cache nach Build-Update ggf. aktualisieren.)*

---

### BUG-048 · Co-op-Client spawnt beim Raid-Start außerhalb/unterhalb der Map statt beim Host
- **Status:** `behoben` (Commit `3f52c96`) · **Priorität:** `P0 (Kritisch · Co-op Blocker)` · **Gemeldet:** 2026-12-16 (Erster 2-PC-Steam-Live-Co-op-Playtest) · **Verifiziert:** 2026-12-16 (`Pass4Bug048CoopSpawnPlayModeTests` 2/2 [echter 2-Peer-NGO-Host+Client-Test] + `CoopAuthorityPlayModeTests` 1/1)
- **Screenshots:** `Docs/Bugs/Screenshots/2026-12-16_35_coop-client-spawnt-ausserhalb-map.jpg` (behoben & per NGO-2-Peer-PlayMode-Test auf `Map01_Lindenstrasse` abgesichert)
- **Umgesetzter Fix (`3f52c96`):**
  - `RaidAuthorityNetworkState.cs`: Neue Server-Write-`NetworkVariable`s `SquadSpawnPosition`, `SquadSpawnYawDegrees` und `HasValidSquadSpawn` (vom Host direkt nach `ResetPlayerToSpawn()` via `SetSquadSpawnAsHost(...)` gesetzt + `TeleportClientToSquadSpawnClientRpc` für Join-Sync).
  - Auf Clients bleiben `ThirdPersonCapsuleController` (inkl. Gravity) und Pose-Senden (`SubmitLocalClientPoseIfNeeded`) gesperrt, bis `HasValidSquadSpawn == true`. Danach deterministischer Formations-Versatz neben dem Host (`~1,8–2,2 m` je Squad-Slot `1..3`), Boden-Raycast + Terrain-Height-Fallback, Teleport mit deaktiviertem `CharacterController` (`TeleportTo` inkl. `_verticalVelocity = 0`), `SyncLookFromTransform()`, `_raidCameraRig.SetActive(true)` und Client-Loadout-Init auf `_combatBridge` (`ZseGameApp.SelectedLoadout`).
  - `WorldCompilerEditor.cs` + Szenen-Sicherheitsnetz: `PlayerRig` steht in `Map01_Lindenstrasse.unity` `(54, 9.3, 296)` und `Map02_Altstadt.unity` `(310, 8.1, 62)` jetzt direkt am Sektor-Spawnpunkt statt bei `(0,0,0)`.
  - `RaidGameCoordinator.HudAndLifecycle.cs` (`RefreshClientRaidHudFromNetwork`): Übergibt jetzt `netAuth.RaidRemainingSeconds.Value` + Client-`snap` (HP, Bein-/Arm-Stamina, Magazin/Reserve, aktive Waffe) per `ApplyCombatState` ans Client-HUD (`RAID-ZEIT: 00:00` behoben).
  - Abgesichert durch `Pass4Bug048CoopSpawnPlayModeTests` (2-Peer NGO Host+Client: Client spawnt ≤ `3,5 m` neben Host über Terrain, nicht bei `(0,0,0)`, und `RaidHud.CurrentRaidTimerText != "00:00"`).

---

### BUG-049 · Feature: Optionsfenster mit Grafik (Vollbild / Fenstermodus) & Audio-Platzhalter
- **Status:** `offen` · **Priorität:** `P1 (Hoch · Feature / UX)` · **Gemeldet:** 2026-12-16 (Playtest-Feedback Philipp)
- **Screenshots:** — *(Feature-Wunsch)*
- **Beobachtung / Anforderung (Philipp):** Es fehlt bislang ein Optionsfenster für Grundeinstellungen. Vorerst sollen zwei Kategorien angelegt werden:
  1. **Grafik:** Umschaltung zwischen **Vollbild** und **Fenstermodus** (persistent gespeichert und beim Spielstart automatisch wiederhergestellt).
  2. **Audio:** Eigenen Tab-/Navigations-Button bereits mit anlegen, aber vorerst noch unbelegt lassen (sauberer Platzhalter-Hinweis).
- **Bereits geprüfter Code-Bestand (read-only):**
  1. **Kein Options-Button & kein Modal in der Hub-UI (`Assets/_Project/UI/Hub/HubBunkerScreen.uxml`, Z. 43–50 & Z. 68–100; `HubBunkerUiController.cs`):** Weder im Hauptmenü (`menu-footer`) noch in der persistenten Hub-Topbar (`hub-top-bar`) existiert ein Einstiegspunkt für Einstellungen.
  2. **Kein In-Raid-Pause-/Options-Aufruf (`Assets/_Project/Scripts/Game.Runtime/RaidGameCoordinator.ActionsAndLoot.cs`, Z. 878–897 Host & Z. 1793–1812 Client):** `[Esc]` schließt aktuell ausschließlich das geöffnete In-Raid-Inventar (`_inventoryOverlay.IsOpen`); bei geschlossenem Inventar passiert bei `[Esc]` nichts.
  3. **Kein profilübergreifender Settings-Store (`Assets/_Project/Scripts/Game.Runtime/ZseGameApp.cs`, Z. 132–155; `ProfileSaveStore.cs`, Z. 16–40):** Es werden nur Überlebenden-Profile (`ZSE_Profiles/catalog.json`) gespeichert — es gibt noch keinen zentralen `GameSettingsStore` (z. B. `ZSE_Settings/settings.json`), sodass Anzeige-Einstellungen beim Neustart verloren gehen würden.
  4. **Fenstermodus in PlayerSettings eingeschränkt (`ProjectSettings/ProjectSettings.asset`, Z. 45–46, 114, 125–126):** Steht derzeit auf `fullscreenMode: 1` (`FullScreenWindow`), `defaultScreenWidth: 1024`, `defaultScreenHeight: 768` und **`resizableWindow: 0`** — im Fenstermodus lässt sich das Fenster so nicht skalieren und startet im 4:3-Format.
- **Geplanter Umsetzungs-Ansatz (noch nicht umgesetzt):**
  - **`Core.Simulation` (`GameSettingsState`):** Reines, serialisierbares C#-Datenmodell (z. B. `DisplayMode`: `Fullscreen` [Standard `FullScreenWindow`] vs. `Windowed`, `WindowWidth`/`WindowHeight` mit 16:9-Default `1280×720`, vorbereitete `Audio`-Sektion für spätere Lautstärke-Regler) inkl. JSON-Serializer & defensivem Fallback.
  - **`Game.Runtime` (`GameSettingsStore` & `DisplaySettingsApplier`):** Atomares Laden/Speichern unter `Application.persistentDataPath/ZSE_Settings/settings.json` (analog `ProfileSaveStore`, profilübergreifend). Beim App-Start (`ZseGameApp.InitializeIfNeeded()`) automatisch anwenden; beim Wechsel auf `Fullscreen` native Monitorauflösung (`Display.main.systemWidth × systemHeight`, `FullScreenMode.FullScreenWindow`), bei `Windowed` saubere 16:9-Fensterauflösung (geclamped an die Desktop-Größe) setzen. In `ProjectSettings/ProjectSettings.asset` zusätzlich `resizableWindow: 1` und 16:9-Default (`1280×720`) setzen.
  - **UI Toolkit (`Assets/_Project/UI/Shared/OptionsModal.uxml/.uss` + `OptionsModalController.cs`):** Wiederverwendbares Modal im Bunker-Stil (dunkles Glaspanel, Amber-Akzente) mit linker Kategorie-Leiste:
    - **`GRAFIK` (aktiv):** Umschalter `VOLLBILD` / `FENSTERMODUS` mit direkter Vorschau/Anwendung + Übernehmen/Schließen (`[Esc]`).
    - **`AUDIO` (angelegt, noch unbelegt):** Klickbarer Kategorie-Button, zeigt sauberen Hinweis (*„Audio-Einstellungen (Master, Effekte, Umgebung) folgen in einem kommenden Update.“*) ohne tote/fehlerhafte Controls.
  - **Zugangspunkte:** `OPTIONEN`-Button im Hauptmenü (`main-menu-panel`) und in der Hub-Topbar (`flex-shrink: 0`, Layout-sicher bei 16:9 & Ultrawide); zusätzlich im Raid bei `[Esc]` (wenn Inventar zu) kleines Overlay mit `WEITERSPIELEN` / `OPTIONEN` (gibt Cursor frei & blockiert Kamera-Input, setzt aber im Co-op niemals `Time.timeScale = 0`).
  - **Test-/Audit-Idee:** Headless-Unit-Tests (`dotnet test`) für `GameSettingsState`-Serialisierung & Clamp-Regeln + UITK-PlayMode-Test (`OptionsModalUiTests`: Öffnen aus Hauptmenü & Hub, Vollbild ↔ Fenstermodus inkl. JSON-Persistenz-Roundtrip, Klick auf `AUDIO`-Tab ohne Errors/Warnings, Hub-Header-Overlap-Check).

---

### BUG-050 · Feature: Windows-Installer & Git-basierter Auto-Updater für ZSE
- **Status:** `offen` · **Priorität:** `P1 (Hoch · Build & Distribution)` · **Gemeldet:** 2026-12-16 (Playtest-Feedback Philipp)
- **Screenshots:** — *(Feature-Wunsch)*
- **Beobachtung / Anforderung (Philipp):** ZSE soll nicht mehr manuell als ~250-MB-ZIP verteilt werden (`Builds/ZSE_CoopTest_2026-12-16.zip`), sondern über einen eigenen **Installer** installiert und direkt **aus Git geupdatet** (aktuell gehalten) werden können — ideal für schnelles Ausrollen auf Philipps PC und bei Co-op-Freunden.
- **Bereits geprüfter Repo- & Build-Bestand (read-only):**
  1. **Kein Git-Remote konfiguriert:** `git -C C:\Atlas\code\zse remote -v` ist aktuell **leer** (nur lokaler Branch `main`). Für Online-Updates über Git/GitHub muss ein Ziel-Remote (GitHub-Repo für Releases oder separates schlankes Binary-Distributions-Repo) fest verdrahtet/konfigurierbar sein.
  2. **Aktuelle Build-Struktur (`C:\Atlas\code\zse\Builds\`):** Standalone-Windows-x64-Output (`zse.exe`, `zse_Data/`, `MonoBleedingEdge/`, `D3D12/`, `UnityPlayer.dll`, `steam_appid.txt`; Gesamt-ZIP `~248 MB`). `Builds/` ist im Source-Repo über `.gitignore` ausgeschlossen (Quell-Repo enthält Roh-Assets/Unity-Projekt, nicht die kompilierten Binaries).
  3. **Bestehende Build-Bausteine:** `Assets/_Project/Scripts/Editor/SteamBuildPostProcessor.cs` synchronisiert nach jedem Build automatisch `steam_appid.txt` aus `Assets/_Project/Data/coop_raid.json` und prüft `steam_api64.dll`; `ProjectSettings/ProjectSettings.asset` (Z. 162) führt `bundleVersion: 0.1.0`; `Docs/Art/Logo/ZSE_DesktopIcon.ico` liegt seit `BUG-047` scharf (7 Größen `16..256`) bereit. Auf dem Entwickler-PC sind `dotnet`, `git` und `python` installiert (`gh`, `iscc`/Inno Setup und `makensis`/NSIS derzeit nicht installiert).
- **Geplanter Umsetzungs-Ansatz (noch nicht umgesetzt):**
  - **Architektur-Vorabklärung mit Philipp vor Implementierung (1 Frage):** Ziel-Git-URL (GitHub-Repo privat oder öffentlich?) und bevorzugter Sync-Kanal:
    - **Option A (Empfohlen · GitHub Releases + schlanker C#/.NET-Launcher & Installer):**
      - Kleines .NET-8-Projekt unter `Tools/Launcher/` (`ZSE_Setup.exe` / `ZSE_Launcher.exe`, mit `ZSE_DesktopIcon.ico`):
        1. **Installer-Modus:** Installiert nach `%LOCALAPPDATA%\ZSE\` (keine Admin-Rechte nötig), legt Desktop- & Startmenü-Verknüpfung (auf den Launcher) sowie Windows-Uninstall-Eintrag an und lädt das neueste Release.
        2. **Updater-/Launcher-Modus:** Prüft beim Start die Remote-Version (GitHub Releases API `latest` + `release_manifest.json` mit Version & SHA-256-Hashes; optional Token-Support für private Repos), zeigt Fortschrittsbalken, lädt nur bei neuerer Version herunter, verifiziert SHA-256, tauscht das `Game/`-Verzeichnis atomar aus (**Savegames in `%USERPROFILE%\AppData\LocalLow\...\ZSE_Profiles` & `ZSE_Settings` bleiben unangetastet!**) und startet anschließend `zse.exe` (mit Offline-Start-Fallback).
      - **1-Klick-Release-Skript (`Tools/Release/publish_release.ps1`):** Erhöht optional `bundleVersion`, baut Windows x64 über Unity CLI, prüft `steam_appid.txt`/`steam_api64.dll`, erstellt `release_manifest.json` + ZIP/Chunk-Paket und pusht den Git-Tag / das GitHub-Release.
    - **Option B (Direktes Git-Binary-Repo via `git fetch --depth 1`):** Separates schlankes Build-Repo (nur fertiger `Builds/`-Stand), aus dem der Launcher/Installer per Git-Sync (`git clone --depth 1` / `git fetch --depth 1` + `git reset --hard`) aktualisiert — sinnvoll falls ohne GitHub-Releases direkt per Git-SSH/HTTPS gepullt werden soll (setzt allerdings Git-Client oder PortableGit auf Ziel-PCs voraus).
  - **Test-/Audit-Idee:** Automatisierte .NET-Tests (`Tools/Launcher.Tests`) für Versionsvergleich (SemVer), `release_manifest.json`-Parsing, SHA-256-Integritätsprüfung, atomaren Update-Swap mit Rollback bei korruptem Download sowie Offline-Fallback gegen einen lokalen Mock-HTTP-/Bare-Git-Endpunkt; anschließender Dry-Run einer kompletten Neuinstallation + Update `0.1.0 → 0.1.1` in einem Temp-Ordner.

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
