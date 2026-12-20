# ZSE — Live-Gameplay Buglog & Map-Realismus-Backlog

Stand: 2026-12-20 · Projekt: **ZSE (Zombie Survival Extraction)** (`C:\Atlas\code\zse`)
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
| **BUG-049** | P1 | Feature / UI-Optionsfenster | Neues Optionsfenster (Hauptmenü, Hub & Raid-`[Esc]`): Kategorie **Grafik** (Vollbild ↔ Fenstermodus, persistent gespeichert) + Kategorie **Audio** (Tab/Button angelegt, Platzhalter-Hinweis) | `behoben` | `0f59ce8` | `Pass5_Verify/01`–`04` |
| **BUG-050** | P1 | Feature / Build, Installer & Updater | Windows-Installer & GitHub-Releases Auto-Updater (`Tools/Launcher/`) + 1-Klick-Release-Skript (`Tools/Release/publish_release.ps1`) ohne Admin-Rechte & mit Savegame-Schutz | `behoben` | `55242bf` | `ZSE.Launcher.Tests` 8/8 + Dry-Run |
| **BUG-051** | P1 | Co-op / Avatar-Grounding | Im Co-op-Modus schweben Remote-Mitspieler für den jeweils anderen Spieler ~1,08 m über dem Boden (Kapsel-Zentrum statt Fußsohlen-Pivot repliziert) | `behoben` | `41d4e16` | `2026-12-17_01` → `Pass6_Verify/01` |
| **BUG-052** | P0 | Co-op / Kampf & Munitions-Sync | Co-op-Client kann Pistole nicht nutzen / nicht nachladen (`RegisterParticipant` verwirft Client-Loadout & -Munition durch Lobby-Vorregistrierung → `0/0` Ammo; gelootete Munition nicht als Reserve verbucht) | `behoben` | `a9e9205` | `Pass6CoopCombatAndItemsPlayModeTests` + `CoopDownedAndParticipantTests` |
| **BUG-053** | P0 | Co-op / Items & Client-Input | Co-op-Client kann aufgehobenen Verband & Verbrauchsgüter nicht nutzen (`[B]`/`[V]`/`[H]`/`[F]` fehlen in `HandleClientInteractionInput`; `RequestUseAntidote` blockt Clients; Host-Item-Sync ohne Start-Consumables, Food/Water & Result-RPC) | `behoben` | `a9e9205` | `Pass6CoopCombatAndItemsPlayModeTests` + `CoopDownedAndParticipantTests` |
| **BUG-054** | P0 | Co-op / Gegner-Replikation | Co-op-Client sieht keine dynamischen Zombies (POI-Gebäude & Horden spawnen nur am Host; `ApplyClientVisualReplicas` spawnt keine Client-Replicas für unbekannte `EntityId`s; `MaxReplicatedEnemies = 36` ohne Distanz-Prio) | `behoben` | `004cc87` | `Pass6DynamicEnemyReplicationPlayModeTests` |
| **BUG-055** | P2 | Feature / UI-Optionsfenster | Optionsfenster erweitern: **Audio**-Regler (**Gesamtlautstärke**, **Sounds** [Schritte/Schüsse/Schläge/Treffer], **Musik**) + neuer Reiter **Steuerung** mit **Mausempfindlichkeit** als vorausgefülltes Zahlen-Textfeld (inkl. Standardwert) | `behoben` | `210a77e` | `Pass6_Verify/02`, `03` |
| **BUG-056** | P1 | Co-op / Player-Animationen | Remote-Co-op-Spieler gleitet ohne Lauf-/Sprint-/Kampf-Animationen durch die Welt (`AC_Survivor_Hub.controller` hat nur `Idle_Alert`; `CoopRemotePlayerAvatar.cs` treibt keine Animator-Parameter) | `behoben` | `41d4e16` | `2026-12-17_01` → `Pass6_Verify/01` + `Pass6AvatarGroundingAndAnimPlayModeTests` |
| **BUG-057** | P0 | Co-op / Loot-, Kisten- & Drop-Sync | Komplett-Audit Kisten/Drops: unsortierte `FindObjectsByType`-Container-Indizes (Desync zwischen PCs), Item-Verlust bei vollem Client-Rucksack, Raider-Drops nie an Clients repliziert, Client-Drops nicht aus Host-`p.Loadout` entfernt | `behoben` | `ebae501` | `Pass6LootExfilAndPersistencePlayModeTests` |
| **BUG-058** | P0 | Co-op / Extraktion, Save & Revive-Audit | Komplett-Audit Raid-Loop: Clients können nie extrahieren (`RequestClientExtractServerRpc` unbenutzt → Host-Spectator-Softlock), Client-Loot/XP/Credits gehen im Hub verloren (Wegwerf-Session statt `ZseGameApp`-Save), Taschenlampe auf Client gesperrt & `StopLocalReviveHold`-Flag-Reset | `behoben` | `ebae501` | `Pass6LootExfilAndPersistencePlayModeTests` |
| **BUG-059** | P2 | Hub 2.0 / Waffenschrank & Placement | Waffen im Hintergrund-Waffenschrank überlappen (Schusswaffe quer, Brechstange senkrecht direkt in deren Griff) — alle Schrankwaffen einheitlich vertikal & sauber nebeneinander aufhängen | `behoben` | `df8640c` | `2026-12-17_02` → `Pass7_Verify/01` + `Pass7AdsCrosshairAndArmoryRackPlayModeTests` |
| **BUG-060** | P1 | In-Raid HUD / ADS-Fadenkreuz | Beim Reinvisieren (ADS) bleibt das weiße Hüftfeuer-Fadenkreuz über dem Visier sichtbar statt auszublenden *(Visier-Geometrie selbst erst nach laufender Pipeline bewerten)* | `behoben` | `df8640c` | `2026-12-17_03` → `Pass7_Verify/02` + `Pass7AdsCrosshairAndArmoryRackPlayModeTests` |
| **BUG-061** | P0 | Co-op / Gegner-Replikation (Ghost-Duplikat) | Am Spawn-Punkt von Straßen-Zombies bleibt ein stehendes „Leermodell“ zurück — unabhängig davon, wohin der echte Zombie läuft oder wo er getötet wird (`OnNetworkSpawn` baut `_sceneZombiesById`/`_sceneRaidersById` vor `RefreshSceneCaches()` leer → statisches Original friert am Spawn ein, `else`-Zweig spawnt Duplikat!) | `behoben` | `c159fde` | `2026-12-17_04` + `Pass7CoopStaticZombieAndRaiderReplicationPlayModeTests` |
| **BUG-062** | P1 | Co-op / Client-Waffenwechsel | Waffenwechsel beim gejointen Co-op-Client unsauber/klemmt: optimistischer `[1]`/`[2]`-Wechsel wird 1 Frame später vom alten `ParticipantSnapshot` zurückgeschnappt, Host pusht nach Switch nicht sofort & `Unreliable`-Pose-RPC überschreibt den Wechsel zurück | `behoben` | `8a4e2a2` | `Pass7CoopWeaponSwitchAndAudioPlayModeTests` |
| **BUG-063** | P0 | Co-op / Raider-Replikation (Unsichtbar) | Co-op-Client sieht Raider nicht an ihrer echten Position (`EnsureSceneEnemyLookups` friert `_sceneRaidersById` mit 0 Einträgen vor `RefreshSceneCaches()` ein → 100 % der Raider-Host-Updates werden verworfen; zudem kein Client-Tracer/Audio bei Raider-Schüssen) | `behoben` | `c159fde` | `Pass7CoopStaticZombieAndRaiderReplicationPlayModeTests` |
| **BUG-064** | P1 | Co-op / Audio (Client stumm) | Co-op-Mitspieler hört keine Sounds (Remote-Mitspieler, Raider, Zombie-Bisse & Exfil-Alarm haben 0 Client-Audio; eigene Client-Schüsse hängen rein am Host-RPC + `AudioListener`/`ZseProceduralAudio`-Client-Audit nötig) | `behoben` | `8a4e2a2` | `Pass7CoopWeaponSwitchAndAudioPlayModeTests` |
| **BUG-065** | P2 | Feature / Inventar (Stapel teilen) | Stapel im In-Raid Tetris-Inventar lassen sich nicht teilen/halbieren (`InventoryGrid` & `RaidInventoryOverlay` fehlt `TrySplitStack` + `HALBIEREN`-Button / `Strg+Drag`-Shortcut) | `behoben` | `61bce7f` | `Pass7_Verify/03` + `InventoryStackSplitTests` & `Pass7StackSplitAndQuitButtonPlayModeTests` |
| **BUG-066** | P0 | Co-op / Post-Exfil Summary & Spectator | Co-op-Client bleibt nach Extraktion ohne Raid-Übersicht (Loot/XP/Kills/Dauer), ohne HUD und ohne Zuschauer-Modus mit eingefrorener FP-Pistole am Exfil-Tor hängen (`ApplyAuthoritativeClientRaidOutcome` zeigt `_hubOverlay` nie an; umschaltbarer Summary ↔ Spectator-Flow fehlt) | `behoben` | `987684b` | `2026-12-17_05` → `Pass7_Verify/04` + `Pass7CoopClientPostExfilSummaryAndSpectatorPlayModeTests` |
| **BUG-067** | P2 | Feature / UI (Spiel beenden) | Es fehlt im gesamten Spiel ein „Spiel beenden“-Button (`Application.Quit()` existiert nirgends) — in Profilauswahl unter `OPTIONEN` sowie im Optionsfenster (& In-Raid-`[Esc]`-Menü) mit sauberem Save-/Co-op-Shutdown nachrüsten | `behoben` | `61bce7f` | `Pass7_Verify/05` + `Pass7StackSplitAndQuitButtonPlayModeTests` |
| **BUG-068** | P1 | Gameplay / UI (`#1`) | Verkaufte ausgerüstete Waffe bleibt weiter in Ausrüstung/Modding sichtbar; montierte Mods verwaist statt ins Lager zurückgelegt | `behoben` | `6f39610`, `47538a3` | `Pass8LoadoutAndSoldWeaponTests` + `Pass8IssuesRegressionPlayModeTests` |
| **BUG-069** | P1 | Grafik / URP (`#2`) | Schalldämpfer leuchtet nachts bei aktiver Taschenlampe grellweiß durch Nahbereichs-Spotlight-Bloom (`ZSE_WeaponPBR` ignorierte `_LIGHT_LAYERS`) | `behoben` | `5d6b096` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#2` |
| **BUG-070** | P1 | Grafik / URP (`#3`) | Extrem grelle weiße Blendung auf Waffe & Visier beim ADS mit aktiver Taschenlampe (FP-Viewmodel direkt im SpotLight-Kegel) | `behoben` | `5d6b096` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#3` |
| **BUG-071** | P1 | Grafik / Schatten (`#4`) | Verpixelte, grobe Schatten bei Charakteren/Zombies (4 Innen-Point-Lights fraßen 24 von 25 Shadow-Atlas-Maps → 4× Auflösungs-Downgrade + grobe Shadow-Bias) | `behoben` | `5d6b096`, `af8387b` | `MapRealismAuditTests` + `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#4/#5` |
| **BUG-072** | P1 | Grafik / Decals (`#5`) | Boden-Decals projizieren auf liegende tote Zombies (`PC_Renderer.asset` `decalLayers: 0`, fehlendes `_WRITE_RENDERING_LAYERS` in Custom-Shadern) | `behoben` | `5d6b096`, `af8387b` | `MapRealismAuditTests` + `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#4/#5` |
| **BUG-073** | P2 | Waffen / FP-IK (`#6`) | Linke Hand greift bei Feuerwehraxt unnatürlich weit oben über den Schaft (`Anchor_Grip_R`/`Anchor_Grip_L` vertauscht → linker Arm kreuzt rechts) | `behoben` | `5d6b096` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#6` |
| **BUG-074** | P2 | Map / Architektur (`#7`) | Treppengeländer (`HandrailN` + `Post_0..4` in `Mod_Stair_Flight_6m.fbx`) clippt in die Außenwand (`Map01` & `Map02` neu kompiliert) | `behoben` | `af8387b` | `MapRealismAuditTests` + Verifikations-Shot `#7` (Arztpraxis) |
| **BUG-075** | P1 | Feature / Hub-Loadout (`#8`) | Interaktives Tetris-Packen im Hub-Loadout (Drag & Drop, Quick-Pack `+1`/`+½`/`ALLE`/`→ BP`/`→ SEC`, unbegrenzte Munition > 48, Medkits/Proviant/Secure-Container, Gewichtsanzeige) | `behoben` | `6f39610`, `47538a3` | `Pass8LoadoutAndSoldWeaponTests` + `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#8` |
| **BUG-076** | P3 | Hub-UI (`#9`) | Überflüssiges Label `PROTAGONIST · 5-LAYER-AUSRÜSTUNG` über Charakter-Vorschau im Ausrüstung-Tab entfernen | `behoben` | `47538a3` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#8` |
| **BUG-077** | P2 | Hub-Kamera (`#10`) | Bunker-Übersicht-Kamera schaut auf leere Garage statt auf Viktor in der Bunkerhalle | `behoben` | `47538a3` | `HubBunkerRealismAuditTests` + Verifikations-Shot `#10` |
| **BUG-078** | P2 | Hub-UI (`#11`) | Crafting-Rezepte nach Station farblich absetzen (Medbay grün, Werkbank gelb/amber) & Stations-Filterleiste (`ALLE`/`WERKBANK`/`MEDBAY`) ergänzen | `behoben` | `47538a3` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#11` |
| **BUG-079** | P2 | Hub-UI & Kamera (`#12`) | Charakter-Tab 3-spaltig umbauen (volle Akte links, zentrierter Viktor mittig, schmaleres `FÄHIGKEITEN`-Panel rechts mit Einzel-Disziplin-Tabs) | `behoben` | `47538a3` | `HubBunkerRealismAuditTests` + `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#12` |
| **BUG-080** | P2 | Hub-UI (`#13`) | Redundante Einsatz-Start-Buttons aus Footer & Ausrüstung entfernen; Co-op-Startbutton im Solo-Modus klar deaktivieren (`TRUPP-EINSATZ (LOBBY NÖTIG)`) | `behoben` | `47538a3` | `Pass8IssuesRegressionPlayModeTests` + Verifikations-Shot `#13` |
| **BUG-081** | P3 | Hub 3D / Crew-Ecke (`#14`) | Crew-Wohn-/Küchen-Ecke in `Env_HubBunker.fbx` wohnlich aufwerten (4 Esstisch-Stühle, Teppich, Tisch-Details/Laterne, Küchen-Oberschrank + Pfannen/Becher, gefülltes Vorratsregal, Westwand-Pinnwand/Wandleuchte) | `behoben` | `47538a3` | `HubBunkerRealismAuditTests` (6/6) + Verifikations-Shot `#14` |
| **Pass-10 (`GH-#35`)** | P2 | Einstellungen / UI & Grafik (`#35`) | Einstellungsmenü auf PC-Spiel-Niveau mit 5 Tabs (`ANZEIGE` bis 4K+/`3840×2160` + native Monitorauflösungen, Fenstermodus, VSync, FPS-Limit, FOV; `GRAFIK` URP-Presets/RenderScale/Schatten/MSAA/Texturen/Anisotrop/LOD; `AUDIO` 5 Kanäle + Hintergrund-Mute; `STEUERUNG` Maus/ADS/Invert-Y/Hold-Toggle + Keybinds; `GAMEPLAY` FPS/Crosshair/Headbob/HUD-Scale; Reset & Schema-v2-Migration) | `behoben` | `9d00ed8`, `e60a6a3` | `GameSettingsStateTests` + `Bug049OptionsModalPlayModeTests` (5/5 + Screenshot-Verify) |
| **Pass-10 (`GH-#36`)** | P2 | Hub-Loadout / Inventar (`#36`) | Teilmengen-Transfer (`+1`/`+½`/`ALLE` Richtung Rucksack & Secure + Rücktransfer `← 1`/`← ½`) über `StackTransferRules` für alle Nicht-Waffen (`Qty >= 2`); Waffen ausgeschlossen; `MaxStack`-Clamp gegen stillen Item-Verlust bei Cell-Drop; Backpack-Zelle `27px` | `behoben` | `1f521f5`, `4c6c42f` | `InventoryStackSplitTests` + `Pass7StackSplitAndQuitButtonPlayModeTests` + `Pass9IssuesRegressionPlayModeTests` |
| **Pass-10 (`GH-#37`)** | P2 | Co-op / Gameplay (`#37`) | Friendly Fire im Co-op standardmäßig in `coop_raid.json` aktiviert; Host-Authority für Schusswaffen (inkl. World-Occlusion & Blutung) und Nahkampf-Arc, kein Selbstschaden, regulärer Downed/Squad-Wipe-Pfad | `behoben` | `587f579` | `CoopDownedAndParticipantTests` + `CoopAuthorityPlayModeTests` |
| **Pass-10 (`GH-#38`)** | P2 | Gameplay / Co-op Stamina (`#38`) | Sprint-Stamina-Verbrauch im Co-op repariert: geteilte `LegStaminaRules.Step`, Client-Vorhersage + Host-authoritativer Remote-Drain über replizierten `sprintRequested`-Intent (Keep-Alive & 0.35s-Timeout) + Stop/Sperre bei 0 | `behoben` | `587f579` | `SurvivalSystemTests` + `Pass9IssuesRegressionPlayModeTests` |
| **Pass-10 (`GH-#39`)** | P2 | Co-op / Spectator-HUD (`#39`) | Spectator-Zielwechsel repariert: UI-Hit-Test verhindert Doppel-Switch bei freiem Cursor; klickbare Buttons (`< VORHERIGER` / `NÄCHSTER >`) & Zielzähler (`1 / 2`) in `RaidHud` + `Q`/`E` | `behoben` | `587f579` | `CoopSpectatorStateTests` + `Milestone45SpectatorAndSprint4GatePlayModeTests` |
| **Pass-10 (`GH-#40`)** | P1 | Hub / Profilverwaltung (`#40`) | Profilwechsel nach Erstellung im Hauptmenü abgesichert: Session-Flush vor `CreateProfile`/`SelectProfile` (`CaptureActiveProfileFromSession`), gesamte inaktive Profilkarte + `LADEN`-Button klickbar, Fehlerfeedback & `min-height: 112px` | `behoben` | `1f521f5` | `ProfileSaveAndSectorTests` + `ProfileSaveStoreTests` |
| **Pass-11 (`GH-#41`)** | P2 | Hub-UI / Stash (`#41`) | Unteres linkes Stash-Raster-Vorschaufenster (`stash-grid-preview-box`, `hub-stash-grid-frame`, `stash-capacity-*`) inkl. totem Code/USS (`EstimateGridCells`, `.hub-grid-preview-box`) entfernt; `stash-scroll` nutzt volle Panel-Höhe | `behoben` | `cd57c7e` | `Milestone33InventoryAndSurvivalPlayModeTests` + `Milestone43ModdingUiAndHudTests` (5/5) + 1080p-Screenshot |
| **Pass-11 (`GH-#42`)** | P2 | Hub-UI / Loadout (`#42`) | `AKTIV`/`OHNE`-Toggles und redundante Pill-Strips entfernt; Waffen-Slots als Drag-&-Drop-Platzhalter (`loadout-melee-drop-slot` / `loadout-firearm-drop-slot`) mit Ablegen (`×`/Rechtsklick/Rausziehen), Hover-Feedback, Stash-`AUSGERÜSTET`-Badge & gekoppelter `WAFFEN-MODS`-Sichtbarkeit; fehlendes `--zse-text-dim` korrigiert & Slots verdichtet (alle 4 Mod-Karten im 1080p-Viewport) | `behoben` | `cd57c7e` | `Milestone43ModdingUiAndHudTests` (`HubLoadout_Issues41And42` + 4 weitere, 5/5) + 1080p-Screenshots (equipped/empty) |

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
- **Status:** `behoben` (Commit `0f59ce8`, 2026-12-16) · **Priorität:** `P1 (Hoch · Feature / UX)` · **Gemeldet:** 2026-12-16 (Playtest-Feedback Philipp) · **Verifiziert:** 2026-12-16 (`GameSettingsStateTests` 6/6 Headless+EditMode, `Bug049OptionsModalUiTests` + `Bug049OptionsIntegrationPlayModeTests` 3/3 PlayMode, `Pass5_Verify/01`–`04`)
- **Screenshots:** `Docs/Bugs/Screenshots/Pass5_Verify/01_bug049_main_menu_options_btn.png`, `02_bug049_options_modal_graphics.png`, `03_bug049_options_modal_audio.png`, `04_bug049_hub_topbar_and_loadout.png`
- **Umgesetzter Fix:**
  - **`Core.Simulation` (`GameSettingsState.cs`, `GameSettingsSerializer.cs`):** Reines, serialisierbares C#-Datenmodell (`GameDisplayMode`: `Fullscreen` [Standard `FullScreenWindow`] vs. `Windowed`, 16:9-Default `1280×720` mit Desktop-Clamping, vorbereitete `AudioSettingsState`-Sektion) + deterministischer `SimpleJsonCodec`-Serializer & 6 Headless-/EditMode-Unit-Tests (`GameSettingsStateTests.cs`).
  - **`Game.Runtime` (`GameSettingsStore.cs`, `DisplaySettingsApplier.cs`, `ZseGameApp.cs`):** Profilübergreifender, atomarer JSON-Store unter `Application.persistentDataPath/ZSE_Settings/settings.json` (inkl. `.bak`-Recovery, zero static mutable state) + `DisplaySettingsApplier`, der beim Start (`ZseGameApp.InitializeIfNeeded`) und beim Umschalten live greift. In `ProjectSettings/ProjectSettings.asset` zusätzlich `resizableWindow: 1` und 16:9-Default `1280×720` aktiviert.
  - **UI Toolkit (`Assets/_Project/UI/Shared/OptionsModal.uxml/.uss` + `OptionsModalController.cs`):** Wiederverwendbares Bunker-Modal (`OptionsModalUI`, `sortingOrder = 40` in `Hub_Bunker.unity`, `Map01_Lindenstrasse.unity`, `Map02_Altstadt.unity`, `Milestone3FoundationBuilder.cs` & `WorldCompilerEditor.cs`) mit Kategorie-Leiste **`GRAFIK`** (Umschalter `VOLLBILD` ↔ `FENSTERMODUS` + Live-Status) und **`AUDIO`** (klickbarer Tab mit Platzhalter *„Audio-Einstellungen folgen in einem kommenden Update.“*).
  - **Zugangspunkte:** `OPTIONEN`-Button im Hauptmenü (`menu-options-button`), in der Hub-Topbar (`hub-options-button`, `flex-shrink: 0`, per `worldBound`-Layout-Test abgesichert) und im Raid per `[Esc]` bei geschlossenem Inventar (`EINSATZ-MENÜ` mit `WEITERSPIELEN`/`OPTIONEN`, entsperrt Cursor & sperrt Look/Bewegung/Kampf, setzt aber **niemals** `Time.timeScale = 0`).

---

### BUG-050 · Feature: Windows-Installer & Git-basierter Auto-Updater für ZSE
- **Status:** `behoben` (Commit `55242bf`, 2026-12-16) · **Priorität:** `P1 (Hoch · Build & Distribution)` · **Gemeldet:** 2026-12-16 (Playtest-Feedback Philipp) · **Verifiziert:** 2026-12-16 (`Tools/Launcher.Tests` 8/8 grün, realer `ZSE_Launcher.exe` E2E Dry-Run `0.1.0 → 0.1.1 → Offline-Fallback` + `publish_release.ps1 -DryRun` gegen `Builds/zse.exe`)
- **Architektur-Entscheidung (Philipp, 2026-12-16):** Option A — **GitHub Releases (`PhilippR00/zse`) + schlanker .NET-8-Installer/Launcher** (kein Git-Client bei Co-op-Freunden erforderlich).
- **Umgesetzter Fix:**
  - **`Tools/Launcher/ZSE.Launcher.Core/`:** Deterministische SemVer-Prüfung (`SemanticVersion`), `LauncherConfig` (`launcher_config.json`, optionales `authToken` / `ZSE_GITHUB_TOKEN` für private Repos), `ReleaseManifest` + SHA-256-Prüfung, `GitHubReleaseClient`, `AtomicGameUpdater` (Zip-Slip-Schutz, atomarer `Game` ↔ `Game.bak`-Swap mit automatischem Rollback bei Fehlern, Offline-Start-Fallback) und `WindowsInstallerService` (Installation ohne Admin-Rechte nach `%LOCALAPPDATA%\ZSE\`, Desktop-/Startmenü-Verknüpfungen, `HKCU`-Uninstall-Eintrag — **Savegames `ZSE_Profiles` & `ZSE_Settings` bleiben unangetastet!**).
  - **`Tools/Launcher/ZSE.Launcher/` (`ZSE_Launcher.exe` / `ZSE_Setup.exe`):** Dunkle Windows-GUI im ZSE-Bunker-Stil mit eingebettetem `Docs/Art/Logo/ZSE_DesktopIcon.ico`, Fortschrittsbalken, automatischer Setup-/Launcher-Erkennung sowie Headless-CLI-Flags (`--install`, `--uninstall`, `--update-only`, `--install-dir`, `--api-url`).
  - **`Tools/Release/publish_release.ps1`:** 1-Klick-Release-Skript für Unity-Windows-x64-Build, harte `SteamBuildPostProcessor`-Verifikation (`zse.exe`, `steam_appid.txt`, `steam_api64.dll`), sauberes ZIP-Packaging (ohne `BackUpThisFolder`), `release_manifest.json` + SHA-256, Single-File-`ZSE_Setup.exe`-Publish sowie Git-Tag-Push & GitHub-Releases-REST-API-Upload.
  - **`Tools/Launcher.Tests/` (`ZSE.Launcher.Tests.csproj`):** 8/8 NUnit-Tests grün (SemVer, Manifest/SHA-256, E2E `0.1.0 → 0.1.1` mit Savegame-Schutz, korrupte SHA-256-Ablehnung, Swap-Rollback, Zip-Slip-Schutz, Offline-Fallback, Installer/Uninstaller).

---

### BUG-051 · Co-op: Remote-Mitspieler schweben jeweils ~1,08 m über dem Boden
- **Status:** `behoben` (Commit `41d4e16`) · **Priorität:** `P1 (Hoch · Co-op-Realismus & Trefferbild)` · **Gemeldet:** 2026-12-17 (Live-Co-op-Playtest) · **Verifiziert:** 2026-12-17 (`Pass6AvatarGroundingAndAnimPlayModeTests` 2/2 + `Pass4Bug048CoopSpawnPlayModeTests` 2/2 + `Docs/Bugs/Screenshots/Pass6_Verify/01_bug051_bug056_coop_avatar_grounded.png`)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-17_01_coop-charaktere-schweben-ueber-boden.jpg` (Mitspieler schwebt aufrecht ca. 1 m über dem Waldboden, Schatten liegt deutlich darunter/versetzt)
- **Beobachtung:** Im Co-op-Modus schwebt jeder Spieler aus Sicht des anderen permanent ca. 1 Meter über dem Terrain (gilt symmetrisch für Host aus Client-Sicht und Client aus Host-Sicht).
- **Bereits geprüfte Code-/Asset-Ursache (read-only):**
  1. **Kapsel-Pivot vs. Fuß-Pivot (`Assets/_Project/Prefabs/Player/PlayerRig.prefab`, Z. 603–626):** Der `CharacterController` auf `PlayerRig` ist mit `m_Height: 2`, `m_Center: {x: 0, y: 0, z: 0}` und `m_SkinWidth: 0.08` konfiguriert. Dadurch liegt `PlayerRig.transform.position.y` im stehenden Zustand **mittig in der Kapsel — exakt `1,08 m` (`height * 0.5 + skinWidth`) über dem Boden** (während `CameraTarget` bei lokal `y = +0.65` die Augenhöhe `1,73 m` bildet).
  2. **Unkorrigierte Positions-Replikation (`Assets/_Project/Scripts/Game.Runtime/RaidAuthorityNetworkState.cs`, Z. 1619 & Z. 1822):**
     - Host (`PushSquadPosesAsHost`, Z. 1619): `hostPos = _cachedLocalController.transform.position;` → repliziert das Kapsel-Zentrum (`groundY + 1,08 m`).
     - Client (`SubmitLocalClientPoseIfNeeded`, Z. 1822): `Vector3 pos = _cachedLocalController.transform.position;` → sendet ebenfalls das Kapsel-Zentrum (`groundY + 1,08 m`).
  3. **Fuß-Pivot-Modell ohne Grounding im `Alive`-Zustand (`Assets/_Project/Scripts/Game.Runtime/CoopRemotePlayerAvatar.cs`, Z. 65–70, 152, 226–234, 269):**
     - Das instanziierte 3D-Modell `Char_Survivor_Hub` (MPFB2) hat seinen Pivot auf **Fußsohlenhöhe (`y = 0`)**.
     - Alle Konsumenten (`CoopRemotePlayerAvatar` inkl. Fallback-Kapsel `localPosition.y = 0.9f` in Z. 101 und `CoopSpectatorCameraController._heightOffset = 1.65f` in Z. 17) erwarten `worldPosition` auf **Fußhöhe (`groundY`)**.
     - Im Gegensatz zu `Downed`/`Dead` (Z. 214–225, dort wird `ResolveGroundOffsetY` angewendet) setzt `UpdateLifeStatePose()` für `Alive` lediglich `_visualModelTransform.localPosition = Vector3.zero` (Z. 228) und platziert den gesamten Avatar unverändert auf `groundY + 1,08 m`.
  - *(Nebenfund in `RaidAuthorityNetworkState.cs`, Z. 597: `ResolveGroundedSquadSpawnPosition` liefert `groundY + 0.08f` für `TeleportTo` — dadurch drückt Unitys `CharacterController` den Spieler im ersten Physics-Tick um ~1 m aus dem Terrain nach oben; sollte ebenfalls konsistent über die Kapsel-Fußhöhe gelöst werden.)*
- **Sauberer Fix-Ansatz:**
  1. **`ThirdPersonCapsuleController.cs`:** Zentrale Read-Only-Property `FootWorldPosition` (sowie `CapsuleCenterHeightAboveFeet`: `(_characterController.height * 0.5f) + _characterController.skinWidth - _characterController.center.y`, Fallback `1.08f`) einführen.
  2. **`RaidAuthorityNetworkState.cs`:** Sowohl `PushSquadPosesAsHost()` (Z. 1619) als auch `SubmitLocalClientPoseIfNeeded()` (Z. 1822) auf `_cachedLocalController.FootWorldPosition` umstellen — damit stimmt `SquadPose.Position` für **Remote-Avatare, Spectator-Kamera (`+1.65 m`), Fallback-Kapsel (`+0.9 m`) und `Downed`/`Dead`-Grounding** durchgängig überein. *(Gleichzeitig `ResolveGroundedSquadSpawnPosition` Z. 597 + `ParticipantSystem`-Positionsabgleich auf konsistente Fuß- vs. Kapselhöhe prüfen, damit der Spawn ohne 1-Frame-Depenetration-Pop sitzt.)*
  3. **`CoopRemotePlayerAvatar.cs` (defensiver Hang-/Interpolations-Guard):** Im `Alive`-Zustand optional sanftes Boden-Clamping über `ResolveGroundOffsetY(transform.position)` innerhalb kleiner Toleranz (z. B. `|delta| <= 0,35 m`) anwenden, damit Remote-Charaktere auch an Hängen, Treppen und während der `Lerp`-Interpolation nie wenige Zentimeter schweben oder einsinken.
  4. **Test-/Audit-Idee:** PlayMode-Regressions-Test (in `Milestone37CoopHardeningPlayModeTests` / `Pass4Bug048CoopSpawnPlayModeTests` erweitern): 2-Peer-NGO-Host+Client auf `Map01_Lindenstrasse`, nach Spawn & Bewegung prüfen, dass die untere Renderer-Bounds-Kante (`min.y`) von `CoopRemotePlayerAvatar` sowohl auf Host- als auch auf Client-Seite innerhalb `[-0.08 m, +0.12 m]` über der realen Boden-/Terrain-Höhe liegt (und `CoopSpectatorCameraController` auf Augenhöhe bleibt).

---

### BUG-052 · Co-op-Client: Pistole unbenutzbar / Munition nicht nachladbar (Host überschreibt Client-Ammo mit `0/0`)
- **Status:** `behoben` (Commit `a9e9205`) · **Priorität:** `P0 (Kritisch · Co-op Blocker)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest) · **Verifiziert:** 2026-12-17 (`CoopDownedAndParticipantTests` 8/8 + `Pass6CoopCombatAndItemsPlayModeTests` 2/2)
- **Screenshots:** — *(Live-Co-op-Beobachtung)*
- **Beobachtung:** Der gejointe Co-op-Spieler hat im Loadout eine Pistole samt Ausrüstung dabei, kann die Pistole aber nicht abfeuern und die Munition nicht nachladen.
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Kritischer Early-Return-Bug in `Assets/_Project/Scripts/Core.Simulation/CoopRaidParticipantSystem.cs` (Z. 295–311, `RegisterParticipant`):**
     - Beim Raid-Start registriert der Host in `RaidGameCoordinator.ActionsAndLoot.cs` (Z. 1230–1248, `InitializeCoopParticipantSystemForRaid`) alle Lobby-Mitglieder **vorab** mit `_participantSystem.RegisterParticipant(member.ClientId, member.DisplayName, initialPosition: ...)` — dabei bleiben **`loadout = null`, `ammoInMag = 0` und `ammoReserve = 0`**!
     - Kurz danach meldet der Client per `RequestClientJoinRaidParticipantServerRpc` (`RaidAuthorityNetworkState.cs`, Z. 1147–1199 & Z. 1771–1791) sein echtes Loadout inkl. `totalAmmo`. Der Host berechnet in `RegisterOrUpdateClientParticipantOnHost` (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1251–1303) korrekt `inMag` & `reserve` und ruft `_participantSystem.RegisterParticipant(...)` (Z. 1287) auf.
     - Dort trifft der Aufruf jedoch auf `if (existing != null) { existing.DisplayName = ...; return existing; }` (Z. 307–311) und **verwirft komplett `clientLoadout`, `inMag`, `reserve` und `maxHealth`**!
     - Der Host repliziert daraufhin über `ParticipantSnapshot1` sofort **`AmmoInMag = 0, AmmoReserve = 0`**, was in `RefreshClientRaidHudFromNetwork` (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 623–630) die lokale Client-`CombatState` auf `0/0` überschreibt.
     - Konsequenz: `ApplyClientReloadOnHost` (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1582: `if (!p.CanMoveAndAct || p.AmmoReserve <= 0) return;`) und `ApplyClientAttackOnHost` (Z. 1623: `if (p.AmmoInMag <= 0) return;`) blockieren **jeden Nachlade- und Schussversuch lautlos**!
  2. **Im Raid gelootete Munition erhöht Client-Reserve auf dem Host nicht (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 89–92, `TryLootNearestContainerForClientOnHost`):**
     - `p.Loadout.TryAddFoundLoot(itemId, quantity, preferSecure)` legt gelootete Munition zwar ins `p.Loadout`, synchronisiert aber **niemals** `p.AmmoReserve` via `_participantSystem.UpdateAmmoAndSurvival(...)` (anders als beim Host in `RaidGameCoordinator.cs`, Z. 551–554).
  3. **Fehlendes lokales Kampf-Feedback auf dem Client (`PlayerCombatBridge.cs`, Z. 599–620 & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1597–1670):**
     - `RequestAttack` gibt auf Clients stets `AttackFailureReason.Dead` zurück und spielt weder MuzzleFlash, Tracer, Schuss-/Nachlade-Audio noch Hitmarker ab; `ApplyClientAttackOnHost` sendet keinen `ClientRpc` für Schuss-/Treffer-/Kill-Bestätigung (inkl. Multi-Pellet-Spread für Schrotflinten und Nahkampf-Overlap statt bloßem Einzel-Raycast).
- **Sauberer Fix-Ansatz:**
  1. **`Core.Simulation` (`CoopRaidParticipantSystem.cs`):** Neue explizite Methode `ApplyParticipantLoadoutAndAmmo(ulong clientId, string displayName, ActiveRaidLoadout loadout, int ammoInMag, int ammoReserve, ...)` (oder Update-Pfad in `RegisterOrUpdateParticipant`), die eine Lobby-Vorregistrierung sauber mit dem echten Client-Loadout, `AmmoInMag` & `AmmoReserve` überschreibt — niemals still verwerfen.
  2. **`RaidGameCoordinator.ActionsAndLoot.cs`:**
     - `RegisterOrUpdateClientParticipantOnHost` nutzt die neue Update-Methode und pusht sofort `PushAuthoritativeState()` / `ParticipantSnapshot`.
     - `TryLootNearestContainerForClientOnHost` prüft analog zum Host (`string.Equals(itemId, p.Loadout.AmmoItemId, ...)`), addiert aufgehobene Munition direkt auf `p.AmmoReserve` und synchronisiert die Reserve auch beim Munitions-Drop/Waffenwechsel.
     - `ApplyClientReloadOnHost` + `ApplyClientAttackOnHost` senden ein kompaktes `NotifyClientCombatFeedbackClientRpc(...)` (MuzzleFlash/Audio/Tracer/Hitmarker/Reload-Sound/Grund bei Fehlschlag wie *„Keine Munition“*), und `ApplyClientAttackOnHost` unterstützt neben Raycast-Schusswaffen auch Pellets (Schrotflinte) & Nahkampf-Reichweite sauber.
  3. **Test-/Audit-Idee:** Headless-Unit-Test (`CoopRaidParticipantSystemTests`: Vorregistrierung mit `0/0` + anschließendes `RegisterOrUpdate` mit Loadout `30` Schuss → `inMag == 12`, `reserve == 18`, Reload + Schuss konsistent) + 2-Peer-NGO-PlayMode-Test (`CoopClientCombatAndReloadPlayModeTests`: Client spawnt nach Lobby-Vorregistrierung, feuert Pistole, lädt mit `[R]` nach, hebt Munition auf und lädt erneut nach — `AmmoInMag`/`AmmoReserve` auf Host & Client-HUD stimmen überein).

---

### BUG-053 · Co-op-Client: Aufgehobene Verbände & Verbrauchsgüter nicht benutzbar (fehlende Hotkeys & lückenhafte Host-Item-Sync)
- **Status:** `behoben` (Commit `a9e9205`) · **Priorität:** `P0 (Kritisch · Co-op Blocker)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest) · **Verifiziert:** 2026-12-17 (`CoopDownedAndParticipantTests` 8/8 + `Pass6CoopCombatAndItemsPlayModeTests` 2/2)
- **Screenshots:** — *(Live-Co-op-Beobachtung)*
- **Beobachtung:** Der gejointe Co-op-Spieler hebt im Raid einen Verband auf, kann ihn anschließend aber nicht benutzen.
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Quick-Use-Hotkeys fehlen auf Clients komplett (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1883–1959 `HandleClientInteractionInput` vs. Host Z. 1029–1052 `HandleInteractionInput`):**
     - Im Client-Input-Handler sind nur `[Tab]`/`[I]`, `[Esc]`, `[R]` (im Inventar) und `[E]` (Revive/Loot) verdrahtet. **`[B]` (Verband), `[V]` (Medkit), `[H]` (Gegenmittel) und `[F]` (Taschenlampe) existieren auf Clients überhaupt nicht!**
     - Zusätzlich blockiert `RequestUseAntidote()` (`Z. 243`: `if (!IsAuthority || ...) return false;`) sogar den HUD-Gegenmittel-Klick auf Clients komplett.
  2. **Host-seitiger Item-Sync & Start-Verbrauchsgüter kaputt/unvollständig:**
     - `RequestClientJoinRaidParticipantServerRpc` (`RaidAuthorityNetworkState.cs`, Z. 1147–1156 & Z. 1782–1790) überträgt **keine Start-Verbrauchsgüter** (`BandageCount`, `MedkitCount`, `FoodCount`, `WaterCount`, `PutAntidoteInSecureContainer`) aus `ZseGameApp.SelectedLoadout` an den Host — und durch **BUG-052** (`RegisterParticipant` Early-Return) bekommt der Client auf dem Host ohnehin nur ein leeres Default-`ActiveRaidLoadout`.
     - `ApplyClientUseItemOnHost` (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1672–1702):
       - Konsumiert gegen Host-`p.Loadout.TryConsumeItemFromAnyContainer(itemId, 1)` (Z. 1684) und kehrt bei Misserfolg **stumm ohne Rückmeldung** zurück — während der Client in `RequestUseRaidItem` (Z. 446) das Item bereits **blind optimistisch lokal gelöscht** hat!
       - Unterstützt ausschließlich `Medkit`, `Bandage` und `Antidote` — **Essen & Wasser (`Food`/`Water`) fehlen komplett** und bleiben wirkungslos.
       - Meldet weder Erfolg noch Ablehnungsgrund (z. B. *„Keine Blutung / HP voll“* vs. *„Verband angewendet“*) per `ClientRpc` zurück, und bei vollen HP ohne Blutung scheint der Klick/Einsatz komplett ohne Effekt.
  3. **Client-Inventory-Session-Sync-Risiko (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 294–306 & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 435):**
     - `RequestUseRaidItem` (Z. 435) und `ToggleInventoryOverlay` (Z. 306) verlangen `_session.Phase == GameLoopPhase.InRaid`. Wenn der Client aus dem persistenten `Hub_Bunker` joint, muss garantiert sein, dass die lokale Client-Raid-Session (`_session.CurrentRaid`) mit dem echten `SelectedLoadout` (inkl. Verbrauchsgütern) exakt synchron zum Host-`p.Loadout` in `GameLoopPhase.InRaid` startet.
- **Sauberer Fix-Ansatz:**
  1. **`RaidGameCoordinator.ActionsAndLoot.cs`:**
     - In `HandleClientInteractionInput()` (Z. 1883–1959) die fehlenden Hotkeys **`[B]` (Verband), `[V]` (Medkit), `[H]` (Gegenmittel) und `[F]` (lokale Taschenlampe)** sauber nachziehen; `RequestUseAntidote()` für Clients an `RequestUseRaidItem(_session.Config.AntidoteItemId)` delegieren statt mit `!IsAuthority` zu blockieren.
     - `RequestClientJoinRaidParticipantServerRpc` um Start-Verbrauchsgüter (`BandageCount`, `MedkitCount`, `FoodCount`, `WaterCount`, `HasAntidoteInSecure`) erweitern, damit Host-`p.Loadout` und Client-Inventar ab Frame 1 identisch sind.
     - `ApplyClientUseItemOnHost` über `PlayerSurvivalState.TryUseItem(...)` (oder vollständige Abdeckung inkl. **Bandage, Medkit, Antidote, Food, Water** + sinnvolle Nutzungsprüfung) abwickeln und per **`NotifyClientItemUseResultClientRpc(bool succeeded, string itemId, string instanceId, bool fromSecure, string feedbackDe)`** bestätigen — Client konsumiert die Inventar-Instanz erst bei Host-Bestätigung (kein stilles Verschwinden / kein Desync!), zeigt Toast & Sound.
  2. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`CoopClientItemUsePlayModeTests`): Client wird vom Zombie verletzt/blutend geschlagen, hebt per `[E]` einen Verband auf, wendet ihn per `[B]` sowie per Inventar-Button an → Blutung gestoppt, HP geheilt, Item exakt 1× auf Host & Client verbraucht, Toast sichtbar; zusätzlich Food/Water/Antidote-Check.

---

### BUG-054 · Co-op-Client: Zombies auf dem Client unsichtbar (dynamische POI- & Horden-Spawns nicht repliziert)
- **Status:** `behoben` (Commit `004cc87`) · **Priorität:** `P0 (Kritisch · Co-op Blocker)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest) · **Verifiziert:** 2026-12-17 (`Pass6DynamicEnemyReplicationPlayModeTests` 1/1 auf `Map01_Lindenstrasse`)
- **Screenshots:** — *(Live-Co-op-Beobachtung)*
- **Beobachtung:** Im Co-op-Modus sieht der gejointe Client die Zombies nicht — Gegner sind für den Client nicht synchronisiert/sichtbar (während sie auf dem Host existieren und kämpfen).
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Alle dynamischen POI-Gebäude- & Horden-Zombies existieren nur auf dem Host:**
     - `LargeMapWorldRuntime.InitializeForNewRaid()` (`LargeMapWorldRuntime.cs`, Z. 92: `if (!IsAuthority) return;`) und `TickHost()` (Z. 127: `if (!IsAuthority) return;`) sowie `BuildingEnemySpawnZone.RespawnForNewRaid()` / `SetStreamingActive()` (`BuildingEnemySpawnZone.cs`, Z. 83 & Z. 517: `if (!IsAuthority) return;`) instanziieren alle Gebäude-Zombies (`EnemyId = _enemyIdBase + i + 1`, z. B. `501+`) und Horden-Zombies (`EnemyId = 9000+`) ausschließlich auf dem Host.
  2. **`ApplyClientVisualReplicas()` spawnt keine Client-Replicas für unbekannte `EntityId`s (`RaidAuthorityNetworkState.cs`, Z. 1880–1911):**
     - Der Client durchsucht beim Empfang von `WorldEntitiesSnapshot` ausschließlich seine statisch vorab gefundenen `_coordinator.ActiveZombies` (`if (zombies[z].EnemyId == e.EntityId)`).
     - Da dynamische Gebäude- und Horden-Zombies auf dem Client nie instanziiert wurden, läuft die Suche für **100 % aller POI- und Horden-Zombies ins Leere** und der Eintrag wird stillschweigend ignoriert!
  3. **Hartes Limit `MaxReplicatedEnemies = 36` ohne Distanz-Priorisierung (`RaidAuthorityNetworkState.cs`, Z. 299 & Z. 1002–1039):**
     - `PushEnemyAndLootSnapshot()` bricht strikt nach 36 Einträgen in Listenreihenfolge ab — auf einer 600×600 m Groß-Map mit gestreamten POI-Zombies, Straßen-Patrouillen, Horden und Raidern werden nahe Gegner um den Client dadurch abgeschnitten (und ggf. ganze Raider-Gruppen komplett ausgelassen), während weit entfernte Zombies Slots blockieren.
     - Zudem werden Client-seitig gespawnte/statische Gegner, die aus dem aktiven Streaming-Fenster herausfallen, auf dem Client nicht sauber ein-/ausgeblendet.
- **Sauberer Fix-Ansatz:**
  1. **Dynamisches Client-Replica-Pool-/Spawn-System in `RaidAuthorityNetworkState.cs` (analog `SyncClientReplicatedWorldDrops`, Z. 1929–1982):**
     - `LargeMapWorldRuntime` exponiert seine bereits serialisierten `_walkerPrefab` und `_runnerPrefab` (`LargeMapWorldRuntime.cs`, Z. 40–41) als Read-Only-Properties (Fallback über `BuildingEnemySpawnZone` / `Resources`).
     - Auf dem Client pflegt `RaidAuthorityNetworkState` ein Dictionary `_clientDynamicZombiesById` (`Dictionary<int, ZombieEnemyController>`) sowie ein schnelles Lookup `_sceneZombiesById` / `_sceneRaidersById` (0-GC statt `O(N*M)`-Loop):
       - Taucht im `WorldEntitiesSnapshot` eine `EntityId` mit `Kind == 0` auf, die weder in den statischen Szenen-Zombies noch im Dynamic-Dictionary liegt, instanziiert der Client sofort das passende Prefab (`Walker` vs. `Runner` anhand `e.StyleOrArchetype`), ruft `ConfigureDynamicEnemyId(e.EntityId)` auf, deaktiviert dessen `NavMeshAgent` (`!IsAuthority` steuert rein visuell) und registriert es.
       - Fällt eine dynamische `EntityId` aus dem Snapshot (POI-Deaktivierung/Cleanup), deaktiviert bzw. zerstört der Client die Replica sauber (tote Leichen bleiben sichtbar, solange der Host sie im Snapshot hält).
  2. **Distanz-priorisierte & skalierbare Enemy-Replikation am Host (`PushEnemyAndLootSnapshot`, Z. 993–1040):**
     - `MaxReplicatedEnemies` erhöhen (z. B. `64`, oder kompakte Quantisierung für niedrige Bandbreite) **und** Gegner vor dem Füllen nach minimaler Distanz zu **allen aktiven Squad-Mitgliedern** (`Host` + alle verbundenen Clients) priorisieren, sodass Gegner in Sicht-/Kampfreichweite jedes Spielers garantiert im Snapshot landen (inkl. garantierter Quote für nahe Raider).
     - Gleichzeitig `WorldEntitiesSnapshot` auf `NetworkVariable` Paketgröße / Steam-SDR-MTU prüfen (oder nur bei Delta/Positionsänderung pushen + bei großen Listen sauber aufteilen), damit kein NGO-Snapshot wegen Größe gedroppt wird.
  3. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`CoopDynamicEnemyReplicationPlayModeTests` auf `Map01_Lindenstrasse`): Host aktiviert eine `BuildingEnemySpawnZone` + spawnt eine Horden-Welle (`LargeMapWorldRuntime`), pusht `WorldEntitiesSnapshot` → Client-Test prüft, dass **alle** nahen dynamischen Walker/Runner (inkl. `EnemyId >= 500` & `>= 9000`) als aktive, sichtbare `ZombieEnemyController`-Replicas mit korrekter Position, Archetyp, Lauf-Animation und Tod-Zustand auf dem Client erscheinen und bei Despawn wieder sauber aufgeräumt werden.

---

### BUG-055 · Feature: Optionsfenster um Audio-Regler (Gesamt/Sounds/Musik) & Reiter „Steuerung“ (Mausempfindlichkeit) erweitern
- **Status:** `behoben` (Commit `210a77e`) · **Priorität:** `P2 (Mittel · Feature / UX)` · **Gemeldet:** 2026-12-17 (Playtest-Feedback Philipp) · **Verifiziert:** 2026-12-17 (`GameSettingsStateTests` 8/8 + `Bug049OptionsModalUiTests` 1/1 + `Bug049OptionsIntegrationPlayModeTests` 3/3 + `Docs/Bugs/Screenshots/Pass6_Verify/02_bug055_options_audio_sliders.png` & `03_bug055_options_controls_mouse_sens.png`)
- **Screenshots:** — *(Feature-Wunsch auf Basis von `BUG-049`)*
- **Beobachtung / Anforderung (Philipp):**
  1. **Reiter `AUDIO` (bisher Platzhalter aus `BUG-049`):** Funktionale Lautstärke-Regler einbauen für:
     - **Gesamtlautstärke** (Master)
     - **Sounds** (alle Spielgeräusche: Schritte, Schüsse, Nahkampf-Schläge/Treffer, Loot, Alarm usw.)
     - **Musik** (persistenter Kanal für künftige/aktive Musik-Wiedergabe)
  2. **Neuer dritter Reiter `STEUERUNG` (neben `GRAFIK` und `AUDIO`):**
     - Erste Einstellung: **Mausempfindlichkeit** als **Zahlen-Textfeld**, in dem der aktuelle bzw. Standardwert bereits vorausgefüllt steht und per Zahleneingabe angepasst werden kann (persistent gespeichert & live wirksam im Raid).
- **Bereits geprüfter Code-Bestand (read-only):**
  1. **Datenmodell & Serializer (`Assets/_Project/Scripts/Core.Simulation/GameSettingsState.cs`, Z. 19–100 & `GameSettingsSerializer.cs`, Z. 29–125):**
     - `AudioSettingsState` existiert bereits mit `MasterVolume`, `EffectsVolume`, `AmbientVolume`, `Muted` — es fehlen lediglich `MusicVolume` (`0..1`, Default `1.0f`) sowie eine neue `ControlsSettingsState`-Sektion (z. B. `MouseSensitivity`, Default `1.0f`, sicher geclamped z. B. `0.10f..5.00f`).
  2. **UI-Modal (`Assets/_Project/UI/Shared/OptionsModal.uxml`, Z. 41–89 & `OptionsModalController.cs`):**
     - Linke Kategorie-Leiste (`options-nav-rail`, Z. 41–45) enthält aktuell nur `GRAFIK` und `AUDIO`; `options-panel-audio` (Z. 76–87) zeigt noch die Platzhalter-Karte (`options-audio-placeholder`).
  3. **Audio-Ausgabe (`Assets/_Project/Scripts/Game.Runtime/ZseProceduralAudio.cs`, Z. 51–70 & `PlayOneShotSafe`):**
     - Alle SFX-`AudioSource`s (`_sfxPool`, feste `volume = 0.72f`, Z. 59) und `_ambienceSource` (`volume = 0.14f`, Z. 67) sind bisher **nicht** an `GameSettings.Audio` gekoppelt; es gibt noch keinen zentralen `AudioSettingsApplier` (`AudioListener.volume` / Kanal-Skalierung).
  4. **Mausempfindlichkeit (`Assets/_Project/Scripts/Game.Runtime/ThirdPersonCapsuleController.cs`, Z. 21–22 & Z. 143–148; `PlayerRig.prefab`, Z. 645–646):**
     - `ApplyLookDelta(Vector2 deltaPixels)` multipliziert hart mit den serialisierten Feldern `_mouseSensitivityX` (`0.16` im Prefab) und `_mouseSensitivityY` (`0.12` im Prefab) — ohne Runtime-Multiplikator aus `GameSettings`.
- **Sauberer Fix-Ansatz:**
  1. **`Core.Simulation` (`GameSettingsState.cs`, `GameSettingsSerializer.cs`):**
     - `AudioSettingsState` um `MusicVolume` (Default `1.0f`, `0..1`) ergänzen (abwärtskompatibel zu bestehenden `settings.json`).
     - Neue `ControlsSettingsState` mit `MouseSensitivity` (Default `1.0f`, Clamp `0.10f..5.00f`, Rundung auf 2 Nachkommastellen) ergänzen und in `GameSettingsSerializer` lesen/schreiben.
  2. **`Game.Runtime` (`AudioSettingsApplier`, `ZseProceduralAudio.cs`, `ThirdPersonCapsuleController.cs`, `ZseGameApp.cs`, `RaidGameCoordinator.ActionsAndLoot.cs`):**
     - `AudioSettingsApplier` setzt `AudioListener.volume = masterVolume` (0 bei Mute) und stellt effektive Kanal-Multiplikatoren (`EffectsGain`, `MusicGain`) bereit; `ZseProceduralAudio` skaliert `_sfxPool` & `_ambienceSource` live über `EffectsGain` (reagiert auf `ZseGameApp.SettingsChanged` + liest Startstand in `OnEnable`).
     - `ThirdPersonCapsuleController` erhält `SetMouseSensitivityMultiplier(float)` (applied in `ApplyLookDelta` auf `_mouseSensitivityX` & `_mouseSensitivityY`), wird beim Raid-Start und bei Live-Änderungen aus `ZseGameApp.GameSettings.Controls.MouseSensitivity` synchronisiert.
  3. **UI Toolkit (`OptionsModal.uxml/.uss` + `OptionsModalController.cs`):**
     - **`AUDIO`-Panel:** 3 saubere Slider (`0–100 %` + Live-Prozentwert-Label) für **GESAMTLAUTSTÄRKE**, **SOUNDS (Schritte, Schüsse, Schläge)** und **MUSIK** — sofortige Übernahme & JSON-Speicherung.
     - **Neuer Tab `STEUERUNG` (`options-tab-controls` / `options-panel-controls`):** Einstellung **MAUSEMPFINDLICHKEIT** mit vorausgefülltem Zahlen-`TextField` (Standardwert `1.00`, akzeptiert sowohl `.` als auch `,`, validiert & clampet auf `0.10–5.00` bei Eingabe/Blur/Enter) + klarer Standardwert-Anzeige (`Standard: 1.00`) und optionalem `STANDARD`-Reset-Button.
  4. **Test-/Audit-Idee:** Headless-Unit-Tests (`GameSettingsStateTests`: Roundtrip + Clamping für `MusicVolume` & `MouseSensitivity`, Abwärtskompatibilität alter JSONs) + UITK-PlayMode-Tests (`Bug049OptionsModalUiTests` erweitern: alle 3 Tabs `GRAFIK`/`AUDIO`/`STEUERUNG` ohne Overlap, Slider-Änderungen wirken auf `AudioListener.volume` & `ZseProceduralAudio`, Textfeld-Eingabe `1.75` / `0,5` ändert `ThirdPersonCapsuleController`-Look-Delta und persistiert in `settings.json`).

---

### BUG-056 · Co-op: Keine Player-Animationen (Mitspieler gleitet steif ohne Lauf-/Sprint-/Kampf-Animation durch die Welt)
- **Status:** `behoben` (Commit `41d4e16`) · **Priorität:** `P1 (Hoch · Co-op-Immersion & Lesbarkeit)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest) · **Verifiziert:** 2026-12-17 (`Pass6AvatarGroundingAndAnimPlayModeTests` 2/2 + `AC_Survivor_Coop.controller` in `RaidCoreSystems.prefab`, `Map01_Lindenstrasse`, `Map02_Altstadt` + `Docs/Bugs/Screenshots/Pass6_Verify/01_bug051_bug056_coop_avatar_grounded.png`)
- **Screenshot / Bezug:** `Docs/Bugs/Screenshots/2026-12-17_01_coop-charaktere-schweben-ueber-boden.jpg` + Live-Beobachtung beim Laufen im Co-op
- **Beobachtung:** Remote-Co-op-Charaktere laufen ohne jegliche Lauf-, Sprint- oder Kampf-Animation durch die Welt — das 3D-Modell gleitet starr in der aufrechten Stand-Pose über das Terrain.
- **Bereits geprüfte Code-/Asset-Ursache (read-only):**
  1. **`Assets/_Project/Art/Animations/AC_Survivor_Hub.controller` (Z. 11–79):** Der für Remote-Co-op-Spieler verwendete AnimatorController (`_remoteSurvivorAnimatorController` in `RaidAuthorityNetworkState.cs`, Z. 304 & Z. 2078) besitzt ausschließlich **einen einzigen State (`Idle_Alert`)** mit **0 Transitions**. Der Float-Parameter `Speed` ist zwar angelegt (Z. 34), aber an keinerlei Blend-Tree oder State-Übergänge angeschlossen.
  2. **`Tools/Blender/build_characters_rigged.py` (Z. 968 & Z. 1179):** `Char_Survivor_Hub.fbx` enthält bisher nur den Hub-Idle-Clip `Idle_Alert`. **Wichtiger Architektur-Vorteil:** `Char_Survivor_Hub` teilt sich mit `Char_Raider_Firearm` / `Char_Raider_Melee` dasselbe **Unity-Humanoid-Skelett (`mixamo_unity`, 64 Bones)** — kompatible Humanoid-Clips (`Walk_Patrol`, `Run_Flank`, `Aim_Fire_Pistol`, `Melee_Slash`, `Hit`, `Death`) existieren bereits im Projekt (`AC_Raider_Firearm.controller`, Z. 28–130) und können per Unity Humanoid Retargeting direkt genutzt werden, ohne Viktor-v2-Meshes anzufassen!
  3. **`Assets/_Project/Scripts/Game.Runtime/CoopRemotePlayerAvatar.cs` (Z. 131–277):** `CoopRemotePlayerAvatar` ermittelt weder eine geglättete horizontale Bewegungsgeschwindigkeit noch setzt es jemals Animator-Parameter (`Speed`, `IsSprinting`, `IsAiming`, `Attack`, `IsDead`) — `Update()` (Z. 261–276) führt ausschließlich `Vector3.Lerp` & `Quaternion.Slerp` aus und kippt bei `Downed`/`Dead` das statische Mesh um 82°/90° (`_animator.enabled = false`).
- **Sauberer Fix-Ansatz:**
  1. **Dedizierter Co-op-AnimatorController (`Assets/_Project/Art/Animations/AC_Survivor_Coop.controller`, erzeugt über `CharacterOverhaulBuilder`):**
     - `AC_Survivor_Hub.controller` bleibt sauber für das Hub-Diorama.
     - `AC_Survivor_Coop.controller` nutzt Humanoid-Retargeting mit den vorhandenen Clips: `Idle_Alert` (`Char_Survivor_Hub`) ↔ `Walk_Patrol` (`Speed > 0.25`) ↔ `Run_Flank` (`Speed > 4.8`) sowie Upper-Body-/Combat-States (`Aim_Fire_Pistol`, `Melee_Slash`, `Hit`, `Death`) analog zu `AC_Raider_Firearm.controller`, und wird als `_remoteSurvivorAnimatorController` in `Map01_Lindenstrasse` & `Map02_Altstadt` (`WorldCompilerEditor.cs` / `RaidAuthorityNetworkState`) verdrahtet.
  2. **`CoopRemotePlayerAvatar.cs` & `RaidAuthorityNetworkState.cs`:**
     - Horizontale Geschwindigkeit (`Speed`) direkt aus geglätteter Frame-zu-Frame-Bewegung (`horizontalDelta / dt`, 0-GC, optional ergänzt um `MoveSpeed`/`AnimEventSeq` in `CoopPlayerPoseNetData` für Schuss-/Nahkampf-Trigger) an `_animator.SetFloat(HashSpeed, smoothedSpeed)` übergeben (`MoveAnimSpeed` proportional zur Geh-/Sprintgeschwindigkeit).
     - `IsAiming` / `Attack` / `IsDead`-Parameter entsprechend Waffen-Slot (`_weaponIndex == 1`) und `PlayerLifeState` setzen (und auf allen `SkinnedMeshRenderer`s analog `BUG-043` `updateWhenOffscreen = true` sicherstellen).
  3. **Test-/Audit-Idee:** PlayMode-Regressions-Test (`CoopRemoteAvatarAnimationPlayModeTests`): `CoopRemotePlayerAvatar` erhält `AC_Survivor_Coop.controller`, wird über simulierte `ApplyReplicatedState`-Updates mit ~4,5 m/s (Walk) und ~7,2 m/s (Sprint) bewegt → prüfen, dass `HasValidHumanoidAvatar == true`, `Animator.GetFloat("Speed") > 3.0f` und der aktive Animator-State von `Idle_Alert` in `Walk_Patrol` / `Run_Flank` wechselt (sowie im Stand sauber zurück in `Idle_Alert`).

---

### BUG-057 · Co-op-Audit: Kisten-Loot, Raider-Drops & Inventar-Drops nicht vollständig synchronisiert
- **Status:** `behoben` (Commit `ebae501`) · **Priorität:** `P0 (Kritisch · Co-op Loot-Integrität)` · **Gemeldet:** 2026-12-17 (Systematisches Co-op-Sync-Audit auf Philipps Wunsch) · **Verifiziert:** 2026-12-17 (`Pass6LootExfilAndPersistencePlayModeTests` 2/2 + `Milestone36RaidersPlayModeTests` 3/3)
- **Screenshots:** — *(Read-Only-Code-Audit)*
- **Beobachtung / Audit-Befund:** Beim Durchprüfen aller Loot- und Drop-Pfade im Co-op zeigen sich **5 konkrete Synchronisations-Lücken**:
  1. **Nicht-deterministische Kisten-Indizes zwischen 2 PCs (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 155 & `RaidAuthorityNetworkState.cs`, Z. 1042–1049, Z. 1913–1924):**
     - `RefreshSceneCaches()` füllt `_lootContainers = FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include)` **ohne Sortierung**. `WorldEntitiesSnapshot.LootedContainerIndices` überträgt aber reine Array-Indizes — weicht die `FindObjectsByType`-Reihenfolge auf Host vs. Client ab, wird auf dem Client eine falsche Kiste als gelootet markiert!
  2. **Loot-Vernichtung bei vollem Client-Rucksack (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 60–95, `TryLootNearestContainerForClientOnHost`):**
     - `nearest.TryConsumeForRemoteClient(this)` (Z. 84) markiert die Kiste als leer / zerstört den Drop **bevor** `p.Loadout.TryAddFoundLoot(...)` (Z. 91) überhaupt auf freien Grid-Platz geprüft wird! Bei vollem Client-Rucksack verschwindet das Item spurlos ohne Feedback.
  3. **Raider-Loot-Beutel für Clients unsichtbar (`RaiderEnemyController.cs`, Z. 568 vs. `RaidAuthorityNetworkState.cs`, Z. 1061):**
     - `RaiderEnemyController` ruft `ConfigureRuntimeDrop(...)` ohne `destroyOnLoot: true` und ohne `dynamicDropId` (`0`) auf; `PushEnemyAndLootSnapshot()` (Z. 1061) ignoriert jedoch alle Drops mit `!d.DestroyOnLoot || d.DynamicDropId <= 0` → **Client sieht getötete Raider-Loot-Taschen nie!**
  4. **Client-Inventory-Drop entfernt Item nicht aus Host-`p.Loadout` (`RaidAuthorityNetworkState.cs`, Z. 1521–1550, `RequestClientDropWorldItemServerRpc`):**
     - Host spawnt zwar den World-Drop, zieht das Item aber **nie** aus `p.Loadout` (und bei gedroppter Munition nie aus `p.AmmoReserve`) ab → Host-Inventar & Client-Inventar laufen auseinander (Dupe-/Phantom-Item-Risiko).
  5. **Positions-Konsistenz nach `BUG-051` (`RaidAuthorityNetworkState.cs`, Z. 1598 & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 21, 659):**
     - `TryLootNearestContainer()` und `DispatchWorldDropForPlayer()` senden `_playerController.transform.position` (Kapsel-Mitte), was nach der `BUG-051`-Umstellung von `SquadPose.Position` auf `FootWorldPosition` `1,08 m` Höhenversatz in `ValidateClientLootRequestOnServer` erzeugt → alle Client-Positions-RPCs einheitlich auf `FootWorldPosition` umstellen!
- **Sauberer Fix-Ansatz:**
  1. `_lootContainers` (und `_extractionZones`) in `RefreshSceneCaches()` deterministisch nach stabiler Weltkoordinate `(round(x*10), round(y*10), round(z*10), name)` sortieren.
  2. In `TryLootNearestContainerForClientOnHost` **zuerst** `p.Loadout.TryAddFoundLoot(...)` prüfen/ausführen, erst bei Erfolg `nearest.TryConsumeForRemoteClient(this)` + `GrantClientLootPickupClientRpc` feuern; bei Misserfolg Toast-RPC (*„Rucksack voll!“*) an Client senden, Kiste bleibt unangetastet.
  3. `RaiderEnemyController` über `RaidGameCoordinator.SpawnWorldDropItemOnHost(...)` (oder zentrale ID-Vergabe mit `destroyOnLoot: true`, `dynamicDropId > 0`) spawnen lassen + sofort `PushEnemyAndLootSnapshot()` triggern.
  4. `RequestClientDropWorldItemServerRpc` verifiziert & entfernt das gedroppte Item (inkl. Munitions-Reserve-Sync) aus Host-`p.Loadout`, bevor der World-Drop entsteht; alle Client-Positions-RPCs (`Loot`, `Drop`, `Extract`, `Pose`) einheitlich auf `FootWorldPosition`.
  5. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`CoopLootAndDropSyncPlayModeTests`): Host & Client looten verschiedene Kisten (deterministischer Index-Check auf beiden Peers), Client-Loot bei vollem Rucksack lässt Kiste unversehrt, Raider-Drop erscheint auf Client & verschwindet beim Aufheben auf beiden Peers, Client-Drop aktualisiert Host-`p.Loadout` + `AmmoReserve`.

---

### BUG-058 · Co-op-Audit: Client-Extraktion fehlt komplett (Softlock), Client-Raid-Fortschritt wird nicht gespeichert & Taschenlampe/Revive-Bugs
- **Status:** `behoben` (Commit `ebae501`) · **Priorität:** `P0 (Kritisch · Co-op Raid-Loop & Progression)` · **Gemeldet:** 2026-12-17 (Systematisches Co-op-Sync-Audit auf Philipps Wunsch) · **Verifiziert:** 2026-12-17 (`Pass6LootExfilAndPersistencePlayModeTests` 2/2 + `Milestone45SpectatorAndSprint4GatePlayModeTests` 2/2)
- **Screenshots:** — *(Read-Only-Code-Audit)*
- **Beobachtung / Audit-Befund:** Über Kampf, Items & Loot hinaus zeigen sich im Co-op-Raid-Lebenszyklus **4 weitere zentrale Sync-Lücken**:
  1. **Co-op-Clients können nicht extrahieren → Host-Spectator-Softlock (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 925–956 & `RaidAuthorityNetworkState.cs`, Z. 1361):**
     - `TickExtractionAndRaidTimer` (Z. 925–956) prüft **ausschließlich den Host** (`_playerController.transform.position`) gegen `_extractionZones`.
     - `RequestClientExtractServerRpc` (`RaidAuthorityNetworkState.cs`, Z. 1361) wird **nirgends im gesamten Projekt aufgerufen**! Ein Client in einer Exfil-Zone löst weder einen Extraktions-Countdown (inkl. Loud-Alarm) noch eine Extraktion aus. Extrahiert der Host zuerst, landet er im Spectator-Modus (`AreAllSquadMembersFinished() == false`) und der Trupp hängt im Softlock!
  2. **Client verliert nach dem Raid sämtlichen Loot, XP, Credits & Infektionsstatus (`RaidGameCoordinator.cs`, Z. 174, 285–312 & `RaidGameCoordinator.HudAndLifecycle.cs`, Z. 51–54, 294–306):**
     - Da der Client per NGO-`SceneManager.LoadScene` in die Map geladen wird (`HasPendingSceneRaid == false`), nutzt er eine lokale Wegwerf-`HubRaidSession` (`_usingPersistentGameApp == false`).
     - Beim Extrahieren, Sterben oder Zurückkehren in `Hub_Bunker.unity` wird `ZseGameApp.Instance.Session` / `RecordRaidCompletedAndSave()` auf dem Client **nie** aktualisiert — der Client behält weder gelootete Items noch XP/Credits (und verliert bei Tod auch kein Gear aus seinem echten Profil).
  3. **Client-Taschenlampe bei Nacht-Raids gesperrt (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1055–1058):**
     - `RequestToggleFlashlight()` bricht mit `if (!IsAuthority || _atmosphere == null) return false;` ab — in `QuarantineNight`-Raids steht der Client im Dunkeln ohne `[F]`-Taschenlampe.
  4. **Revive-Abbruch-Seiteneffekt & Höhenversatz (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1784, 1808 & Z. 1863–1871):**
     - `StopLocalReviveHold()` (Z. 1863–1871) ruft versehentlich `_spectatorState.Reset()`, `_spectatorCamera?.ExitSpectatorMode()` und `_hostPendingFinishRecorded = false` auf (Copy-Paste-Fehler!). Zudem nutzt `FindNearestDownedTeammateInRange` (Z. 1784/1808) `selfPos` statt `FootWorldPosition` gegen Remote-Avatare.
- **Sauberer Fix-Ansatz:**
  1. **Host-authoritative Per-Participant-Extraktion (`CoopRaidParticipantSystem` / `RaidGameCoordinator.ActionsAndLoot.cs`):**
     - Host prüft in `TickExtractionAndRaidTimer` für **jeden lebenden Teilnehmer** (Host + alle Clients anhand deren autoritativer Position `p.Position`), ob er in einer `_extractionZones` steht, führt pro Teilnehmer einen eigenen `RaidExtractionState`-Countdown (inkl. Loud-Exfil-Alarm auf `_noiseBus`!) und repliziert den persönlichen Exfil-Status (`IsExtracting`, `ZoneLabel`, `IsLoud`, `RemainingSeconds`, `Progress01`) im `CoopParticipantSnapshotNetData` ans Client-HUD.
     - Bei Ablauf markiert der Host den Client via `ApplyClientExtractOnHost(clientId)` als `Extracted` (Client wechselt in Spectator-Modus bis Squad fertig ist, oder löst bei letztem Spieler den gemeinsamen Squad-Abschluss aus).
  2. **Persistente Client-Raid-Session & Outcome-Save (`ZseGameApp` + `RaidGameCoordinator` + `NotifyClientRaidOutcomeClientRpc`):**
     - Wenn der Client über eine aktive Co-op-Lobby in eine Raid-Map eintritt (`ZseGameApp.Instance != null`), bindet `RaidGameCoordinator` direkt die persistente `ZseGameApp.Instance.Session` (`_usingPersistentGameApp = true`, startet den Raid lokal auf dem echten Profil-Loadout) und schließt den Raid bei autoritativem Host-Outcome (`Extracted` / `Died` / `DiedMia` / `DiedZombified` via `ClientRpc` + Rückfallschutz) sauber über `CompleteExtraction`/`CompleteDeath` + `ZseGameApp.Instance.RecordRaidCompletedAndSave()` ab!
  3. **Client-Taschenlampe `[F]` freigeben:** Lokale Taschenlampe (`_atmosphere.ToggleFlashlight()` + `SuburbAtmosphereController` + Audio) für Clients zulassen (ohne Host-Simulation zu mutieren; Tag/Nacht-Preset bleibt Host-authoritativ).
  4. **`StopLocalReviveHold()` bereinigen:** Nur `_isHoldingRevive = false`, `_reviveTargetClientId = NoReviverClientId` und `ApplyReviveCancelOnHost` / `RequestClientReviveCancelServerRpc` ausführen (keine Spectator-/Finish-Flags anfassen!); Distanzcheck in `FindNearestDownedTeammateInRange` einheitlich auf `FootWorldPosition`.
  5. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`CoopClientExtractionAndPersistencePlayModeTests`): Client läuft in Quiet-Edge-Exfil-Zone → Client-HUD zeigt Exfil-Banner & Countdown → Client extrahiert erfolgreich → Host extrahiert ebenfalls → beide Profile speichern Loot & XP persistent in `ZseGameApp` ohne Softlock; zusätzlich Test für Client-`[F]`-Taschenlampe & Revive-Cancel ohne Spectator-Reset.

---

### BUG-059 · Hub 2.0: Waffen im Hintergrund-Waffenschrank überlappen (vertikal nebeneinander statt gekreuzt übereinander)
- **Status:** `behoben` (Commit `df8640c`) · **Priorität:** `P2 (Mittel · Hub-Optik & Zero-Interpenetration)` · **Gemeldet:** 2026-12-17 (Live-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7AdsCrosshairAndArmoryRackPlayModeTests` + `Pass7_Verify/01`)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-17_02_hub-waffenschrank-waffen-ueberlappen.jpg` (im Reiter `AUSRÜSTUNG` hängen im offenen Waffenschrank hinter Viktor die MP5 waagerecht und die Brechstange senkrecht direkt darunter, sodass der Brechstangen-Schaft direkt in den Pistolengriff der MP5 schneidet)
- **Beobachtung / Wunsch (Philipp):** Die Waffen im Hintergrund-Waffenschrank überlappen sich. Wenn sie dort aufgehängt werden, sollen alle Waffen **einheitlich vertikal und sauber nebeneinander** hängen (mit klarer Trennung statt Überschneidung).
- **Bereits geprüfte Code-/Asset-Ursache (read-only):**
  1. **4 übereinander gestapelte Horizontal-Anker bei nur `0,28 m` Zeilenabstand (`Tools/Blender/build_hub_bunker.py`, Z. 732–742 & Z. 815–818):**
     - Alle 4 Anker `Anchor_ArmoryWeapon_0..3` liegen an derselben horizontalen Mitte (`lx = 0.0`) eng übereinander (`ly = 1.64, 1.36, 1.08, 0.82`, `lz_off = -0.06`, Rotation `(0, ayaw + 90°, 0)`), obwohl die Lochwand `ArmoryRack_Peg` (`Z. 738`) **`1,30 m` breit** und über dem unteren Holzregal + Deko (`ArmoryRack_BaseShelf` bei `y = 0,44 m`, Munitionskisten/Helm bis `y ≈ 0,69 m`) ca. **`1,25 m` frei hoch** (`y ≈ 0,72..1,97 m`) ist.
  2. **Unterschiedliche lokale Längsachsen der `WP_*_World`-Prefabs + blinde `Quaternion.identity`-Montage (`Assets/_Project/Scripts/Game.Runtime/HubBunkerLiveStageController.cs`, Z. 917–964, `UpdateArmoryWeaponRack` & `Assets/_Project/Data/weapon_visuals.json`, Z. 6–207):**
     - `UpdateArmoryWeaponRack` lädt bis zu 4 Stash-Waffen in Prioritätsreihenfolge (`ArmoryRackOrderedWeaponIds`) und setzt sie pauschal mit `localPosition = Vector3.zero` und `localRotation = Quaternion.identity` auf `Anchor_ArmoryWeapon_0..3` (Z. 958–960) — ganz ohne `armoryRackEuler` oder Bounds-Prüfung (anders als `SeatInstanceFlushOnWorkbenchMat` auf der Werkbank in Z. 833–893).
     - Da alle Schusswaffen (`gun_pistol_9mm`, `gun_smg_9mm`, `gun_shotgun_12g`, `gun_carbine_556`) ihre Lauf-Längsachse entlang lokal **`+Z`** haben, hängen sie auf dem Anker **waagerecht**; alle Nahkampfwaffen (`melee_crowbar`, `melee_fire_axe`, `melee_combat_knife`) haben ihre Stiel-Längsachse hingegen entlang lokal **`+Y`** und stehen daher **senkrecht** direkt in den darüberliegenden Slot hinein.
- **Sauberer Fix-Ansatz:**
  1. **Anker im Waffenschrank auf 4 vertikale Spalten nebeneinander umbauen (`Tools/Blender/build_hub_bunker.py`, Z. 815–818 → `Env_HubBunker.fbx` neu exportieren):**
     - `Anchor_ArmoryWeapon_0..3` nebeneinander über die `1,30 m` breite Lochwand verteilen (z. B. `lx = -0.45, -0.15, +0.15, +0.45`, gemeinsame Mitte `ly = 1.34`, `lz_off = -0.06`, `rot_deg_u = (0.0, ayaw, 0.0)` mit Front Richtung Schranköffnung) — ergibt `0,30 m` Spaltenbreite pro Waffe und `0,20 m` Randabstand zu `ArmoryRack_SideL/R`.
  2. **Datengetriebene Vertikal-Ausrichtung + Bounds-Zentrierung (`Assets/_Project/Data/weapon_visuals.json`, `WeaponVisualCatalog.cs`, `HubBunkerLiveStageController.cs`):**
     - `WeaponVisualEntry` um `armoryRackEuler` erweitern, sodass **sowohl Schusswaffen (`+Z` → vertikal, z. B. Lauf nach oben & Profil flach parallel zur Lochwand) als auch Nahkampfwaffen (`+Y` → vertikal & Profil flach parallel zur Lochwand)** einheitlich senkrecht hängen.
     - In `UpdateArmoryWeaponRack` analog zu `SeatInstanceFlushOnWorkbenchMat` eine kurze Helper-Methode `SeatArmoryWeaponInVerticalSlot(...)` ergänzen, die jede Instanz anhand realer Renderer-Bounds exakt mittig in ihrer Spalte zentriert, bündig vor der Lochwand (`ArmoryRack_Peg`) ausrichtet und innerhalb der freien Innenhöhe (`y ∈ [0.74, 1.94]`) hält.
  3. **Test-/Audit-Idee:** In `HubBunker20OverhaulPlayModeTests.cs` (oder `HubBunkerRealismAuditTests.cs`) einen Test mit gemischter 4-Waffen-Bestückung (z. B. `gun_carbine_556`, `gun_shotgun_12g`, `gun_smg_9mm`, `melee_crowbar`) ergänzen, der verifiziert: (a) alle aktiven `ArmoryRack_*`-Instanzen hängen vertikal (`bounds.size.y > bounds.size.x` & `> bounds.size.z`), (b) paarweise **0 Bounds-Überschneidungen** mit Mindestabstand `≥ 0,03 m`, (c) alle Bounds liegen komplett im offenen Schrank-Innenraum oberhalb von Regal/Deko (`min.y > 0,70 m`, `max.y < 1,99 m`).

---

### BUG-060 · In-Raid HUD: Hüftfeuer-Fadenkreuz verschwindet beim Reinvisieren (ADS) nicht
- **Status:** `behoben` (Commit `df8640c`) · **Priorität:** `P1 (Hoch · Gunplay-Immersion & Sichtbarkeit)` · **Gemeldet:** 2026-12-17 (Live-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7AdsCrosshairAndArmoryRackPlayModeTests` + `Pass7_Verify/02`)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-17_03_ads-fadenkreuz-bleibt-sichtbar.jpg` (im ADS mit der 9mm-MP liegt das weiße 4-Strich-Hüftfeuer-Fadenkreuz inklusive Mittelpunkt dauerhaft genau über dem Visier/Korn)
- **Beobachtung / Hinweis (Philipp):**
  - Beim Reinvisieren (ADS) mit Schusswaffen muss das HUD-Fadenkreuz verschwinden.
  - *Bewusst zurückgestellte Randnotiz:* Das noch nicht ganz saubere Visierbild/Sight-Alignment der Waffe selbst wird **vorerst nicht separat angefasst** — hier erst die Ergebnisse der parallelen Waffen-/Asset-Pipeline abwarten.
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Keine Verdrahtung von `PlayerCombatBridge.AdsBlend01` / `IsAimingDownSights` zum `RaidHudController`:**
     - `Assets/_Project/Scripts/Game.Runtime/PlayerCombatBridge.cs` (Z. 121–122 & Z. 1604–1606) berechnet zwar jeden Frame exakt `_adsBlend01` (`0..1`) und `IsAimingDownSights` (`_adsBlend01 > 0.5f`), reicht diesen Zustand aber an keiner Stelle an das HUD weiter.
  2. **`RaidHudController` unterdrückt das Fadenkreuz nur bei Spectator/Modals — und koppelt den Hitmarker daran (`Assets/_Project/Scripts/Game.Runtime/RaidHudController.cs`, Z. 292–301 & Z. 1094–1118):**
     - `SetCrosshairSuppressed(bool)` wird ausschließlich von `RaidGameCoordinator` für Spectator-Modus und offene Modals (`Inventar` / `Optionen`) aufgerufen (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 465, 699, 944, 976, 1048 sowie `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 374, 420, 499).
     - Zudem blendet `RenderCrosshairFeedback()` (Z. 1096–1109) über dasselbe Flag `_crosshairSuppressed` auch den **Hitmarker (`_hitmarkerRing`, Z. 1108)** aus — bloßes Wiederverwenden von `SetCrosshairSuppressed(true)` im ADS würde also Treffer-Feedback beim Zielen abschalten!
- **Sauberer Fix-Ansatz:**
  1. **`RaidHudController.cs` (Z. 98, 292–301 & 1094–1118):**
     - Eigenes Feld `_adsCrosshairBlend01` + Methode `SetAdsCrosshairBlend(float adsBlend01)` (geclamped `0..1`, mit Schwellwert-/Änderungsschutz gegen unnötige UI-Updates) ergänzen.
     - In `RenderCrosshairFeedback()`:
       - `_crosshairReticle` nur anzeigen, wenn `!_crosshairSuppressed && _adsCrosshairBlend01 < 0.85f` (oder noch sauberer: bei `_adsCrosshairBlend01 > 0.05f` per `style.opacity = Mathf.Clamp01(1f - _adsCrosshairBlend01 * 2.5f)` zügig ausblenden und ab `>= 0.40f` hart auf `DisplayStyle.None` setzen, sodass das Fadenkreuz bereits während des Anlegens spürbar verschwindet).
       - `_meleeRangeBadge` im ADS ebenfalls ausblenden (`!_crosshairSuppressed && _meleeTargetInRange && _adsCrosshairBlend01 < 0.25f`).
       - **`_hitmarkerRing` unabhängig von ADS sichtbar lassen** (`bool showHit = !_crosshairSuppressed && _hitmarkerRemainingSeconds > 0f;`), damit Treffer/Kills über Kimme/Korn & Red-Dot weiterhin klares Feedback geben.
  2. **`RaidGameCoordinator.cs` / `RaidGameCoordinator.HudAndLifecycle.cs`:**
     - Jeden Frame in **sowohl Solo-/Host-Update als auch Co-op-Client-Update** `_raidHud?.SetAdsCrosshairBlend(_combatBridge != null ? _combatBridge.AdsBlend01 : 0f);` pushen (und bei Tod/Phase-Wechsel/Reset auf `0f` zurücksetzen).
  3. **Test-/Audit-Idee:** In `Milestone42WeaponsAndModdingPlayModeTests.cs` (oder einem eigenen `RaidHudAdsCrosshairPlayModeTests`) per `_combatBridge.SetAdsInputOverride(true)` ins ADS wechseln → nach Blend-Frames prüfen, dass `_crosshairReticle.resolvedStyle.display == DisplayStyle.None` (bzw. `opacity == 0`), ein ausgelöster `TriggerHitmarker(isKill: false)` aber im ADS weiterhin sichtbar bleibt, und nach `SetAdsInputOverride(false)` das Hüftfeuer-Fadenkreuz wieder sauber erscheint.

---

### BUG-061 · Co-op: Nach Zombie-Kill durch Mitspieler bleibt ein stehendes „Leermodell“ (Ghost-Duplikat) auf der Map zurück
- **Status:** `behoben` (Commit `c159fde`) · **Priorität:** `P0 (Kritisch · Co-op Gegner-Sync & Ghost-Duplikate)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7CoopStaticZombieAndRaiderReplicationPlayModeTests` 2/2)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-17_04_coop-zombie-duplikat-leermodell.jpg` *(eindeutiger Bildbeweis: links auf dem Asphalt liegt der getötete `ClientReplica`-Zombie, direkt daneben steht das identische statische `StreetPatrol`-Duplikat in steifer Pose als „Leermodell“)*
- **Beobachtung:** Auf dem Co-op-Client bleibt direkt am **Spawn-Punkt** des Zombies dauerhaft ein stehendes, unbewegliches „Leermodell“ zurück — **unabhängig davon**, wohin der echte Zombie läuft oder wo er vom Mitspieler getötet wird.
- **Bereits geprüfte Code-Ursache (read-only — 100 % reproduzierbare Initialisierungs-Race + Duplikat-Fallback):**
  1. **Kritische Startup-Reihenfolge (`RaidAuthorityNetworkState.OnNetworkSpawn` läuft vor `RaidGameCoordinator.Start`):**
     - `Assets/_Project/Scripts/Game.Runtime/RaidGameCoordinator.cs` ruft `RefreshSceneCaches()` erst in **`Start()` (Z. 305)** auf — in `Awake()` (Z. 191–212) bleibt `_zombies` (`ActiveZombies`) komplett **leer (`Count == 0`)** und `_raiders` (`ActiveRaiders`) ebenfalls leer.
     - Lädt ein Co-op-Client die Raid-Map per NGO `SceneManager.LoadScene`, feuert NGO **`RaidAuthorityNetworkState.OnNetworkSpawn()` (Z. 754–799)** jedoch **vor** `RaidGameCoordinator.Start()`.
     - Dort ruft Z. 797 sofort `ApplyClientVisualReplicas()` → **`EnsureSceneEnemyLookups()` (`RaidAuthorityNetworkState.cs`, Z. 2260 & Z. 2427–2456)** auf.
     - `EnsureSceneEnemyLookups()` setzt sofort **`_sceneEnemyLookupBuilt = true;` (Z. 2434)**, obwohl `_coordinator.ActiveZombies.Count == 0` ist — damit bleiben **`_sceneZombiesById` und `_sceneRaidersById` für den gesamten Raid permanent leer (0 Einträge)!**
  2. **Duplikat-Spawn statt Matching für alle statischen Straßen-Zombies (`RaidAuthorityNetworkState.cs`, Z. 2269–2296):**
     - Alle `StreetPatrol_Walker_*` / `StreetPatrol_Runner_*` der Szene (`WorldCompilerEditor.cs`, Z. 5864: `_enemyId = 101..1XX`, also `< DynamicEnemyIdThreshold [500]`) scheitern in `ApplyClientVisualReplicas()` an `_sceneZombiesById.TryGetValue(e.EntityId, ...)` (Z. 2270) und rutschen in den **`else`-Zweig (Z. 2275–2296)**!
     - Der `else`-Zweig instanziiert für jeden statischen Straßen-Zombie ein **zweites Duplikat (`ClientReplica_Walker_10X`)**, das sich bewegt und beim Kill durch den Mitspieler stirbt/umfällt — während der **ursprüngliche statische Szenen-Zombie (`StreetPatrol_*`) komplett ungesteuert, aufrecht stehend und mit aktivem Collider als totes „Leermodell“ an seinem Spawn-Punkt verbleibt!**
     - **Nebeneffekt auf Raider:** Weil `_sceneRaidersById` in derselben leeren `EnsureSceneEnemyLookups()`-Runde mit 0 Einträgen eingefroren wird (Z. 2446–2455), bleiben auch alle **Raider auf Co-op-Clients** an ihren Spawnpunkten eingefroren statt `ApplyClientReplicatedState` zu erhalten.
  3. **Zusätzliche Absicherung gegen Distanz-Drop bei Kills > 35 m (`PushEnemyAndLootSnapshot`, Z. 1097):**
     - `score = (!z.IsAlive && minSq > 1225f) ? minSq + 25000f : minSq` stuft tote Gegner > 35 m sofort ans Listenende ab — fällt ein statischer Zombie dadurch in dichten Zonen aus den Top 64, bevor der Client einmal `IsDead == true` empfangen hat, bliebe sein statisches Modell ebenfalls lebendig stehen.
- **Sauberer Fix-Ansatz:**
  1. **Startup-Reihenfolge & Cache-Invalidierung (`RaidGameCoordinator.cs` + `RaidAuthorityNetworkState.cs`):**
     - `EnsureSceneEnemyLookups()` (Z. 2427–2456) darf `_sceneEnemyLookupBuilt = true` **niemals** bei leeren Caches dauerhaft einfrieren: wenn `_coordinator.ActiveZombies.Count == 0 && _coordinator.ActiveRaiders.Count == 0`, direkt `_coordinator.RefreshSceneCaches()` anstoßen (und zusätzlich `RefreshSceneCaches()` in `RaidGameCoordinator.Awake()` ausführen bzw. `InvalidateSceneEnemyLookups()` auf `RaidAuthorityNetworkState` melden).
  2. **Kein Duplikat-Spawn für statische Szenen-IDs (`ApplyClientVisualReplicas`, Z. 2269–2296):**
     - Den `if`/`else`-Zweig sauber nach `if (e.EntityId < DynamicEnemyIdThreshold)` vs. `else` (`>= DynamicEnemyIdThreshold`) trennen: für statische IDs (`< 500`) bei einem Lookup-Miss einmalig `RebuildSceneEnemyLookups()` versuchen und **niemals** eine zweite `ClientReplica_*` über einen vorhandenen Szenen-Zombie instanziieren!
  3. **Garantierte Todes-Zustellung für Kills außerhalb 35 m (`PushEnemyAndLootSnapshot`, Z. 1097):**
     - Frisch getötete Gegner (`DeadCorpseElapsed < 3.0f` o. Ä.) mindestens einige Sekunden ohne `+25000f`-Strafscore priorisieren (oder tote statische IDs kompakt als `DeadStaticEnemyIds` mitführen), damit kein Client eine `IsDead = true`-Transition verpasst.
  4. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`Pass7CoopStaticZombieNoGhostDuplicatePlayModeTests`): Simuliert explizit die echte NGO-Startup-Reihenfolge (`OnNetworkSpawn()` + erster `WorldEntitiesSnapshot` **vor** `RaidGameCoordinator.Start()` / `RefreshSceneCaches()`), tötet einen statischen `StreetPatrol`-Zombie (`EnemyId = 101`) sowie einen Raider auf dem Host → prüfen, dass auf dem Client (a) **0** `ClientReplica_*` für `EntityId < 500` gespawnt wurden, (b) `StreetPatrol_101` exakt `IsAlive == false` + `Collider.enabled == false` ist und (c) keine doppelten oder stehenden Ghost-Zombie-Instanzen mit gleicher `EnemyId` existieren.

---

### BUG-062 · Co-op-Client: Waffenwechsel (`[1]`/`[2]` & Inventar-Swap) springt zurück / klemmt (Ping-Pong-Desync)
- **Status:** `behoben` (Commit `8a4e2a2`) · **Priorität:** `P1 (Hoch · Co-op-Kampfgefühl & Zuverlässigkeit)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7CoopWeaponSwitchAndAudioPlayModeTests`)
- **Screenshots:** — *(Live-Co-op-Beobachtung am Client)*
- **Beobachtung:** Beim gejointen Co-op-Mitspieler funktioniert das Wechseln der Waffen nicht sauber (springt zurück, hakt oder reagiert erst nach mehrfachem Drücken).
- **Bereits geprüfte Code-Ursache (read-only — 3 ineinandergreifende Ping-Pong-Ursachen):**
  1. **Sofortiges 1-Frame-Snap-Back auf dem Client (`PlayerCombatBridge.cs`, Z. 538–560 vs. `RaidGameCoordinator.HudAndLifecycle.cs`, Z. 710–727):**
     - Bei `[1]`/`[2]` sendet `PlayerCombatBridge.RequestSwitchWeapon()` (`Z. 547`) `RequestClientWeaponSwitchServerRpc(slotIdx)` und wechselt lokal optimistisch sofort `_combatState.SwitchWeapon(slot)` + `SyncWeaponVisuals()` (`Z. 548–556`).
     - Bereits im **nächsten Frame (16 ms später — noch bevor die Server-Antwort zurück sein kann)** ruft `RefreshClientHudFromNetworkState()` (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 710–727) blind `ApplyReplicatedParticipantSnapshot(..., replicatedSlot)` mit dem noch **alten** `snap.WeaponIndex` auf → **der Client schnappt sofort wieder auf die alte Waffe zurück!**
  2. **Fehlender Sofort-Push am Host nach Waffenwechsel (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1840–1854):**
     - `ApplyClientWeaponSwitchOnHost()` aktualisiert `_participantSystem.UpdateWeaponState(...)` (Z. 1853), ruft danach aber — anders als `ApplyClientReloadOnHost` (Z. 1900) — **kein** `_cachedNetAuth.PushAuthoritativeState()` auf. Dadurch bleibt der alte `WeaponIndex` bis zum nächsten periodischen Tick im Snapshot stehen.
  3. **Unreliable-Pose-RPC macht den gewollten Wechsel auf dem Host rückgängig (`RaidAuthorityNetworkState.cs`, Z. 1262–1307 & Z. 2199–2242):**
     - `SubmitClientCombatPoseServerRpc` (`Delivery = RpcDelivery.Unreliable`, Z. 1262) schreibt in **Z. 1300** ebenfalls direkt `_coordinator.ParticipantSystem.UpdateWeaponState(senderId, weaponIndex, ...)`.
     - Sobald Ursache #1 den lokalen Client-Slot nach 16 ms zurückgeschnappt hat, schickt der nächste Pose-Tick (`Z. 2199`) wieder den **alten** `weaponIdx` an den Host und **überschreibt damit auf dem Host den per Reliable-RPC angeforderten Waffenwechsel zurück auf die alte Waffe!** Ergebnis: echtes Ping-Pong / Klemmverhalten.
- **Sauberer Fix-Ansatz:**
  1. **Single Writer für Waffen-Slots am Host (`RaidAuthorityNetworkState.cs`, Z. 1296–1306 & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1840–1854):**
     - In `SubmitClientCombatPoseServerRpc` **niemals** `_coordinator.ParticipantSystem.UpdateWeaponState(...)` mit einem `Unreliable`-Pose-Paket überschreiben (Waffenwechsel laufen ausschließlich autoritativ über `RequestClientWeaponSwitchServerRpc` und `RequestClientSwapWeaponServerRpc` — der Host spiegelt den autoritativen `p.EquippedWeaponIndex` einfach in `SquadPose`).
     - In `ApplyClientWeaponSwitchOnHost` validieren (`HasMelee`/`HasFirearm` prüfen) und sofort `_cachedNetAuth.PushAuthoritativeState()` aufrufen (gleiches sicherstellen bei `ApplyClientWeaponLoadoutSwapOnHost`).
  2. **Client-seitiges Pending-Switch-Fenster / Sequence-Schutz (`PlayerCombatBridge.cs` + `RaidGameCoordinator.HudAndLifecycle.cs`, Z. 710–727):**
     - Beim lokalen `RequestSwitchWeapon(slot)` (und `RequestEquipRaidWeapon`) ein kurzes Pending-Fenster (z. B. `_pendingWeaponSlot` + Timeout `0,40 s` oder explizite `WeaponSwitchSeq`-Bestätigung im `ParticipantSnapshot`) merken: solange der Host den neuen Slot noch nicht bestätigt hat (und der Timeout nicht abgelaufen ist), darf `RefreshClientHudFromNetworkState()` den lokalen `ActiveSlot` nicht mit dem veralteten Snapshot-Wert überschreiben; bei Bestätigung (oder Timeout) wird das Pending-Flag sauber geräumt.
  3. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`Pass7CoopClientWeaponSwitchPlayModeTests`): Client drückt wiederholt `[1]` ↔ `[2]` (auch unmittelbar gefolgt von `ForceClientHudSyncTick()` + `SubmitClientCombatPoseServerRpc` mit altem Pose-Paket vor Host-Roundtrip) → prüfen, dass (a) das lokale Viewmodel & `ActiveSlot` zu **0 Frames** zurückschnappen, (b) Host & Client innerhalb eines Ticks auf demselben `WeaponIndex` konvergieren und (c) ein direkter Angriff/Schuss im neuen Slot sofort mit der richtigen Waffe auf dem Host ausgeführt wird.

---

### BUG-063 · Co-op-Client: Raider für den Mitspieler komplett unsichtbar (an Spawnpunkt eingefroren)
- **Status:** `behoben` (Commit `c159fde`) · **Priorität:** `P0 (Kritisch · Co-op Gegner-Sichtbarkeit)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7CoopStaticZombieAndRaiderReplicationPlayModeTests` 2/2)
- **Screenshots:** — *(Live-Co-op-Beobachtung: Host kämpft gegen Raider, Mitspieler sieht keinen Raider)*
- **Beobachtung:** Im Co-op-Modus konnte der gejointe Mitspieler die Raider nicht sehen, während sie auf dem Host aktiv waren und kämpften.
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Gleiche Startup-Race wie `BUG-061` lässt `_sceneRaidersById` permanent leer (`RaidAuthorityNetworkState.cs`, Z. 797, 2260, 2298–2304 & Z. 2427–2456; `RaidGameCoordinator.cs`, Z. 305):**
     - Alle 6 Raider (`RaiderPatrol_01..06`, `_raiderId = 2000 + (seed & 0xFF) + 1..6` aus `WorldCompilerEditor.cs`, Z. 5875–5945) sind statische Szenen-Objekte.
     - Weil `RaidAuthorityNetworkState.OnNetworkSpawn()` (Z. 797) auf dem Client **vor** `RaidGameCoordinator.Start()` → `RefreshSceneCaches()` (Z. 305) läuft, sieht `EnsureSceneEnemyLookups()` (Z. 2446–2455) ein leeres `_coordinator.ActiveRaiders` (`Length == 0`) und sperrt künftige Aufrufe permanent über `_sceneEnemyLookupBuilt = true` (Z. 2434).
     - In `ApplyClientVisualReplicas()` (Z. 2298–2304) läuft `_sceneRaidersById.TryGetValue(e.EntityId, out RaiderEnemyController raider)` daher für **100 % aller Raider-Updates ins Leere**!
     - Anders als bei Zombies hat `e.Kind == 1` keinen Dynamic-Replica-Fallback — die 6 Raider-Modelle bleiben auf dem Client völlig starr an ihren weit entfernten Spawnpunkten kleben, während die echten Host-Raider längst patrouillieren und die Spieler angreifen (für den Client unsichtbare Gegner!).
  2. **Fehlende Client-Kampf-VFX/-Audio für Raider (`RaiderEnemyController.cs`, Z. 867–883 vs. Z. 444–455):**
     - Selbst nach Reparatur des Lookups triggert `ApplyClientReplicatedState()` bei `eventKind == 1` (Schuss) / `4` (Nahkampf) nur die Animator-Trigger `_hashFire`/`_hashAttackMelee`, aber weder Muzzle-Flash/Tracer (`ShowTracer`) noch Schuss-/Nahkampf-Audio (`_proceduralAudio`).
- **Sauberer Fix-Ansatz:**
  1. **Gemeinsamer Root-Cause-Fix mit `BUG-061` (`RaidGameCoordinator.cs` + `RaidAuthorityNetworkState.cs`):**
     - `EnsureSceneEnemyLookups()` füllt bei leerem `_coordinator.ActiveZombies` / `_coordinator.ActiveRaiders` automatisch `_coordinator.RefreshSceneCaches()` nach (und `RaidGameCoordinator.Awake()` / `RefreshSceneCaches()` invalidiert `_sceneEnemyLookupBuilt`), sodass alle 6 `RaiderPatrol_01..06` garantiert mit ihren `RaiderId`s in `_sceneRaidersById` registriert sind.
     - Optional zusätzlich ein defensiver Dynamic-Raider-Fallback für unbekannte `e.Kind == 1`-IDs (falls künftig dynamische Raider-Spawns hinzukommen).
  2. **Raider-Kampf-Feedback auf Clients (`RaiderEnemyController.cs`, Z. 867–883):**
     - Bei `eventKind == 1` (Schuss) auf dem Client zusätzlich kurzen Muzzle-Tracer entlang `transform.forward` + Schuss-Audio abspielen, damit Raider-Gefechte für alle Squad-Mitglieder klar sichtbar und hörbar sind.
  3. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`Pass7CoopRaiderReplicationPlayModeTests` auf `Map01_Lindenstrasse`, mit echter `OnNetworkSpawn()`-vor-`Start()`-Reihenfolge): Host bewegt einen `RaiderPatrol_01` um 25 m Richtung Spieler, lässt ihn zielen/feuern und tötet ihn → prüfen, dass derselbe Raider auf dem Client (a) exakt die neue Position + Yaw + Stil (`Firearm`/`Melee`) übernimmt, (b) `IsAiming` / `_hashFire` auslöst und (c) nach Kill `IsAlive == false` + liegend mit deaktiviertem Collider ankommt.

---

### BUG-064 · Co-op-Client: Mitspieler hört keine Sounds (fehlende Remote-/Welt-Audio-Replikation & Client-Audio-Audit)
- **Status:** `behoben` (Commit `8a4e2a2`) · **Priorität:** `P1 (Hoch · Co-op-Atmosphäre & Kampf-Lesbarkeit)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7CoopWeaponSwitchAndAudioPlayModeTests`)
- **Screenshots:** — *(Live-Co-op-Beobachtung am Client)*
- **Beobachtung:** Der gejointe Co-op-Mitspieler hört im Raid keine Sounds.
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **Remote-Mitspieler / Host erzeugen 0 Audio (`CoopRemotePlayerAvatar.cs`, Z. 280–450):**
     - `CoopRemotePlayerAvatar` empfängt zwar `ActionEventSeq`, `ActionEventKind` (`1 = Schuss`, `2 = Nahkampf`), `FirearmWeaponId`, `MeleeWeaponId`, `AttachmentFlags` und Bewegungsgeschwindigkeit — besitzt aber **keine `AudioSource`** und ruft `ZseProceduralAudio` an **keiner einzigen Stelle** auf. Schüsse, Nahkampfschläge und Schritte von Mitspielern/Host sind für den jeweils anderen Spieler komplett stumm!
  2. **Gegner- & Welt-Sounds laufen ausschließlich Host-seitig:**
     - **Raider (`RaiderEnemyController.cs`, Z. 449/454 vs. Z. 867–883):** `PlayRaiderGunshot()` und `PlayRaiderMelee()` laufen nur im Host-Only `ShowAttackVisualAndAudio()` — in `ApplyClientReplicatedState()` fehlt jeglicher Sound-Aufruf.
     - **Zombie-Bisse / Treffer (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1730–1734 & `ZombieEnemyController.cs`, Z. 1033–1044):** `NotifyPlayerBitten()` (`PlayerBitten` → `ZseProceduralAudio.HandlePlayerBitten`) feuert nur bei `targetClientId == LocalClientId` (Host); auf Clients wird kein Biss-/Angriffs-Sound ausgelöst.
     - **Lauter Extraktions-Alarm (`ZseProceduralAudio.cs`, Z. 218–222):** Prüft `_coordinator.Extraction.AlarmPulsesEmitted`, was nur am Host inkrementiert — Clients hören keine Exfil-Sirene.
  3. **Client-Init-, RPC- & `AudioListener`-Risiken für lokale Client-Sounds (`ZseProceduralAudio.cs`, Z. 103–136, 196–223 & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 1928–1932):**
     - `ZseProceduralAudio.Update()` (Z. 198) spielt eigene Schritte nur bei `_coordinator.CurrentPhase == GameLoopPhase.InRaid` (hängt auf Clients am Abschluss von `OnClientSquadSpawnApplied`).
     - Eigene Client-Schuss-/Nahkampf-Sounds hängen 100 % am Host-Rücklauf `NotifyClientCombatFeedbackClientRpc` (`PlayerCombatBridge.cs`, Z. 743–846) — wenn `ApplyClientAttackOnHost` wegen Positionsversatz (`(origin - pPos).sqrMagnitude > 20f`, Z. 1929) oder Waffen-Slot-Desync (`BUG-062`) abbricht, bleibt sogar der eigene Schuss stumm.
     - Zusätzlich beim Fix-Pass auf dem Client verifizieren: genau ein aktiver, unpausierter `AudioListener` (`AudioListener.pause == false`, `AudioListener.volume > 0f`), lazy Re-Bind von `_coordinator`/`_combat`/`_player` in `ZseProceduralAudio` (falls `OnEnable()` vor Partner-Init lief) sowie gültige `settings.json`-Defaults auf Client-PCs.
- **Sauberer Fix-Ansatz:**
  1. **Räumliche/Distanz-gedämpfte Co-op-Welt-Sounds in `ZseProceduralAudio.cs` (z. B. `PlayWorldFirearmShot(weaponId, suppressed, worldPos)`, `PlayWorldMeleeSwing(weaponId, worldPos)`, `PlayWorldBite(worldPos)`, `PlayWorldFootstep(worldPos)`):**
     - Berechnet saubere Distanz-Dämpfung zur `Camera.main` (oder nutzt 3D-`AudioSource`-Pool mit `spatialBlend = 0.85f`, `minDistance = 4f`, `maxDistance = 65f` + `_effectsGain`-Skalierung).
  2. **Verdrahtung aller fehlenden Co-op-Quellen:**
     - `CoopRemotePlayerAvatar`: bei neuem `ActionEventSeq` Schuss-/Nahkampf-Audio (mit Waffe & Schalldämpfer-Status) sowie laufabhängige Schritte abspielen.
     - `RaiderEnemyController.ApplyClientReplicatedState`: bei `eventKind == 1` `PlayRaiderGunshot` (distanzgedämpft), bei `eventKind == 4` `PlayRaiderMelee` abspielen.
     - `ZombieEnemyController.ApplyClientReplicatedState` + Client-Damage-Feedback (`ParticipantSnapshot`-HP-Drop / `NotifyClientBitten`): Biss-/Treffer-Sound auf dem Client abspielen.
     - `ZseProceduralAudio.Update()`: für Clients zusätzlich bei `snap.Extracting == 2` (Loud-Exfil) den periodischen Sirenen-Puls abspielen **und** fehlende `_coordinator`/`_combat`/`_player`-Referenzen + `AudioListener`-Zustand defensiv absichern.
  3. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`Pass7CoopClientAudioPlayModeTests`): Verifiziert auf einem verbundenen Client (a) genau 1 aktiver `AudioListener` mit `volume > 0f`, (b) eigene Schritte & bestätigter Schuss/Nachladen erhöhen `ZseProceduralAudio.LastPlayedClipName` / `LastPlayedVolume > 0f`, (c) Remote-Host-Schuss (`ActionEventSeq++` auf `CoopRemotePlayerAvatar`) und Raider-Schuss (`eventKind == 1`) triggern hörbares Audio am Client.

---

### BUG-065 · Feature / UX: Stapel im Inventar teilen / halbieren (Stack-Splitting)
- **Status:** `behoben` (Commit `61bce7f`) · **Priorität:** `P2 (Mittel · Inventar-Komfort & Survival-UX)` · **Gemeldet:** 2026-12-17 (Live-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`InventoryStackSplitTests` 5/5 + `Pass7StackSplitAndQuitButtonPlayModeTests` + `Pass7_Verify/03`)
- **Screenshots:** — *(Feature-/UX-Wunsch aus Live-Playtest)*
- **Beobachtung / Wunsch (Philipp):** Im Inventar lassen sich gestapelte Items (z. B. Munition, Verbände, Schrott, Konserven) bisher nicht teilen — man sollte Stapel sauber **halbieren** können (z. B. um die Hälfte in den Secure Container zu legen, einem Co-op-Mitspieler abzugeben/zu droppen oder Platz im Tetris-Raster zu schaffen).
- **Bereits geprüfter Code-Bestand (read-only):**
  1. **`Assets/_Project/Scripts/Core.Simulation/InventoryGrid.cs` (Z. 108–620) & `RaidLifecycleState.cs` (Z. 1046–1090):**
     - `InventoryGrid` beherrscht bereits `TryMove`, `TryRotateInPlace`, `TryRemoveInstance`, `TryPlaceNew` und `TryFindFreePlacement`, bietet aber noch **keine `TrySplitStack`-Methode**.
     - `HubRaidSession` (`RaidLifecycleState.cs`, Z. 1046–1090) hat analog noch kein `TrySplitRaidItem(...)`.
  2. **`Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml` (Z. 151–159) & `RaidInventoryOverlayController.cs` (Z. 86–90, 146–153):**
     - Der Aktionsblock im Item-Inspector enthält bislang nur `BENUTZEN`, `DREHEN [R]`, `→ SECURE` und `ABLEGEN / DROPPEN` — kein `HALBIEREN`-Button und kein Split-Shortcut beim Drag & Drop.
- **Sauberer Fix-Ansatz:**
  1. **`Core.Simulation` (`InventoryGrid.cs` + `ActiveRaidLoadout` + `HubRaidSession` in `RaidLifecycleState.cs`):**
     - Neue deterministische Methode `InventoryGrid.TrySplitStack(string instanceId, ItemsAndLoadoutsConfig config, out GridItemPlacement splitStack, int? explicitSplitQuantity = null, int? targetX = null, int? targetY = null, bool? targetRotated = null)`:
       - Verlangt `source != null && source.Quantity >= 2`.
       - Default-Menge beim Halbieren: `int moveQty = explicitSplitQuantity ?? (source.Quantity / 2)` (z. B. `10 → 5 + 5`, `7 → 4 + 3`, `2 → 1 + 1`, sicher geclamped auf `[1, source.Quantity - 1]`).
       - Prüft Zielzelle (falls angegeben) bzw. sucht per `TryFindFreePlacement(...)` einen freien Platz im selben Grid; erst wenn ein freier Slot garantiert ist, wird `source.Quantity -= moveQty` reduziert und `TryPlaceNew(...)` angelegt (**atomar, 0 Item-Verlust bei vollem Grid**).
     - `HubRaidSession.TrySplitRaidItem(bool inSecureContainer, string instanceId, out GridItemPlacement newStack, int? targetX = null, int? targetY = null, bool? targetRotated = null)` delegiert direkt an das gewählte Grid.
  2. **UI Toolkit & Steuerung (`RaidInventoryOverlay.uxml/.uss`, `RaidInventoryOverlayController.cs`, `RaidGameCoordinator.ActionsAndLoot.cs`):**
     - Im Inspector-Aktionsblock Button **`HALBIEREN`** (`inv-btn-split`, z. B. dynamisches Label `HALBIEREN (15 → 8 + 7)`) neben `DREHEN [R]` / `→ SECURE` ergänzen; nur aktiviert bei `selected.Quantity >= 2` (sonst deaktiviert / Hinweis bei vollem Grid: *„Kein freier Platz zum Teilen!“*).
     - Komfort-Shortcut zusätzlich: **`Strg + Drag` (oder `Shift + Drag`)** auf einen Stapel zieht direkt die **halbe Menge** in einen freien Zielslot (innerhalb desselben Grids oder direkt in den Secure Container!).
  3. **Test-/Audit-Idee:** Headless-Unit-Tests (`InventoryGridTests`: gerader Stapel `10 → 5+5`, ungerader Stapel `7 → 4+3`, Einzel-Item `1 → false`, volles Grid → `false` ohne Mengenverlust, Gesamtmenge invariant) + UITK-PlayMode-Test (`RaidInventoryOverlayUiTests`: Stapel auswählen → Klick auf `inv-btn-split` erzeugt zweiten sichtbaren Tile mit halber Menge und Gesamtmenge bleibt exakt gleich).

---

### BUG-066 · Co-op-Client: Nach Extraktion am Exfil-Tor ohne Raid-Übersicht, ohne HUD & ohne Zuschauer-Modus eingefroren
- **Status:** `behoben` (Commit `987684b`) · **Priorität:** `P0 (Kritisch · Co-op Exfil-Flow & UX)` · **Gemeldet:** 2026-12-17 (Live-2-PC-Co-op-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7CoopClientPostExfilSummaryAndSpectatorPlayModeTests` + `Pass7_Verify/04`)
- **Screenshot:** `Docs/Bugs/Screenshots/2026-12-17_05_coop-client-nach-exfil-stuck-ohne-summary-und-spectator.jpg` (Client hat am Exfil-Tor `SPERRZONE SEKTOR 01 · EVAKUIERUNG · EXFIL` extrahiert, steht aber bewegungsunfähig ohne jegliches HUD, ohne Raid-Auswertung und mit noch sichtbarer First-Person-Pistole am Tor fest)
- **Beobachtung / Wunsch (Philipp):**
  - Nach der Extraktion sieht der Co-op-Mitspieler **keinerlei Raid-Übersicht** (gelootete Items, gesammelte XP, Eliminierungen, Raid-Dauer usw.) und ist im leeren Exfil-Bildschirm „stuck“, während er auf den noch aktiven Host wartet.
  - Es ist völlig sinnvoll, dass er noch auf den Host wartet — er sollte aber **sofort seine eigene Raid-Übersicht sehen** und zusätzlich einen **Zuschauer-Modus** nutzen können, um dem noch aktiven Mitspieler solange zuzuschauen (und zwischen Übersicht & Zuschauer-Modus wechseln zu können).
- **Bereits geprüfte Code-Ursache (read-only):**
  1. **`ApplyAuthoritativeClientRaidOutcome()` öffnet `_hubOverlay` (Raid-Summary) überhaupt nicht (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 386–425 & `HubOverlayController.cs`, Z. 74–78, 134–148):**
     - Beim Client-Exfil sendet der Host `NotifyClientRaidOutcomeClientRpc` (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 2229–2269).
     - `ApplyAuthoritativeClientRaidOutcome()` ruft zwar `_session.CompleteExtraction(...)` auf (wechselt `_session.Phase` auf `GameLoopPhase.RaidSummary`, füllt `_session.LastSummary` und speichert persistent), ruft danach aber **niemals `_hubOverlay?.ApplySessionState(_session)`** auf und gibt den Mauscursor nicht frei!
     - Dadurch bleibt `HubOverlayController._summaryScreen` dauerhaft `hidden` — der Client bekommt seine Auswertung (Loot, XP, Credits, Kills, Dauer) nie zu Gesicht.
  2. **Client bleibt am Exfil-Tor bewegungsunfähig, ohne HUD und mit sichtbarer FP-Waffe stecken (`RaidGameCoordinator.ActionsAndLoot.cs`, Z. 209–229 & `RaidGameCoordinator.HudAndLifecycle.cs`, Z. 690–699, 867–977 & `CoopSpectatorCameraController.cs`, Z. 237–253):**
     - Sobald `snap.LifeState == Extracted`, sperrt `RaidGameCoordinator.ActionsAndLoot.cs` (Z. 219–227) korrekt `_playerController.enabled = false` und `_combatBridge.enabled = false`.
     - Sobald `netAuth.LoopPhase.Value != InRaid` (oder ein HUD-Ausblendpfad greift), setzt `RefreshClientRaidHudFromNetwork()` (Z. 690–698) `_raidHud.SetHudVisible(false)` → das gesamte HUD inkl. Spectator-Banner verschwindet, während `_hubOverlay` nie eingeblendet wurde!
     - Gleichzeitig schaltet `CoopSpectatorCameraController` die First-Person-Waffe/Arme nur über `_combatBridge.ActiveWeaponPivot` aus (Z. 241–246) — wenn Spectator gar nicht erst aktiv wird (z. B. wegen fehlender/verzögerter `SquadPose`-Synchronisation in `EvaluateSpectatorLifecycleClient`, Z. 874–933) oder wenn das FP-Arm-Rig separat neben `ActiveWeaponPivot` hängt, bleiben Pistole & Arme eingefroren vor dem Exfil-Tor im Bild.
  3. **Kein Umschalten zwischen Raid-Übersicht & Zuschauer-Modus + Kill-Zähler (`HubAndSummaryOverlay.uxml`, `HubOverlayController.cs` & `RaidGameCoordinator.ActionsAndLoot.cs`, Z. 2267):**
     - `HubOverlayController` kennt bisher nur den Button `ZURÜCK ZUM BUNKER` (kein Button `MITSPIELER ZUSCHAUEN`, kein Status-Banner *„Warte auf aktive Mitspieler“*), und das Spectator-HUD kennt keinen Button `RAID-ÜBERSICHT ANZEIGEN`.
     - `SendClientRaidOutcomeNotification()` (Z. 2267) sendet pauschal `_currentRaidKills` (Host-/Gesamt-Kills) statt sauberer per-Participant-Kills (`CoopRaidParticipantState.Kills`).
- **Sauberer Fix-Ansatz:**
  1. **Sofortige Client-Raid-Übersicht nach Extraktion (`RaidGameCoordinator.HudAndLifecycle.cs`, Z. 386–425 & `HubOverlayController.cs`):**
     - In `ApplyAuthoritativeClientRaidOutcome()` unmittelbar `_hubOverlay?.ApplySessionState(_session)` aufrufen, Mauscursor entsperren (`Cursor.lockState = CursorLockMode.None; Cursor.visible = true;`), lokale FP-Arme/Waffe ausblenden und auf `HubOverlayController` einen klaren Wartestatus (*„EXTRAHIERT · Warte auf aktive Mitspieler …“*) anzeigen, solange noch Squad-Mitglieder im Raid sind.
     - Per-Participant-`Kills` in `CoopRaidParticipantState` (bei Client-Kills in `ApplyClientAttackOnHost` hochzählen) tracken und in `SendClientRaidOutcomeNotification()` übergeben, damit jeder Spieler exakt seine eigenen Eliminierungen sieht.
  2. **Nahtloser, umschaltbarer Zuschauer-Modus (`HubOverlayController.cs` + `RaidHudController.cs` + `RaidGameCoordinator.HudAndLifecycle.cs`):**
     - Solange noch mindestens 1 Teammate aktiv im Raid ist (`!AreAllSquadMembersFinished()`):
       - Auf dem Summary-Overlay einen primären Button **`MITSPIELER ZUSCHAUEN`** einblenden → blendet Summary temporär aus, schaltet `CoopSpectatorCameraController` zuverlässig auf den lebenden Host/Teammate (inkl. Ausblenden aller FP-Waffen- & FP-Arm-Renderer!) und zeigt das Spectator-HUD (`[Q]`/`[E]` Ziel wechseln, HP/Waffe des Mitspielers) inkl. Button **`RAID-ÜBERSICHT`** (`[Tab]`/Button) zum jederzeitigen Zurückwechseln.
       - Sicherstellen, dass `EvaluateSpectatorLifecycleClient()` auch über `ParticipantSnapshot` / `SquadPose0` (Host-Pose) robust erkennt, dass der Client `Extracted` und der Host noch `Alive` ist (und `RaidHud` im Spectator-Modus sichtbar bleibt!).
     - Sobald alle Squad-Mitglieder fertig sind (oder Host zurück in den Hub wechselt), wechselt der Zuschauer-Modus automatisch sauber auf die fertige Raid-Übersicht bzw. zurück in `Hub_Bunker`.
  3. **Test-/Audit-Idee:** 2-Peer-NGO-PlayMode-Test (`Pass7CoopClientPostExfilSummaryAndSpectatorPlayModeTests`): Client extrahiert, während Host weiter aktiv auf `Map01_Lindenstrasse` spielt → prüfen: (a) `_hubOverlay.IsSummaryVisible == true` direkt nach Extraktion mit korrektem Loot, XP, Dauer & Client-Kills, (b) Klick auf `MITSPIELER ZUSCHAUEN` aktiviert `_spectatorCamera.IsSpectating == true` auf dem Host-Avatar + versteckt alle FP-Waffen-/Arm-Renderer + zeigt Spectator-HUD, (c) Klick auf `RAID-ÜBERSICHT` zeigt Summary wieder an, (d) sobald Host ebenfalls extrahiert, ist kein Spieler stuck und beide landen sauber mit gespeichertem Fortschritt im Summary/Hub.

---

### BUG-067 · Feature / UX: „Spiel beenden“-Button im Hauptmenü (Profilauswahl) & im Optionsfenster
- **Status:** `behoben` (Commit `61bce7f`) · **Priorität:** `P2 (Mittel · Basis-UX / Vollbild-Bedienbarkeit)` · **Gemeldet:** 2026-12-17 (Live-Playtest Philipp) · **Verifiziert:** 2026-12-17 (`Pass7StackSplitAndQuitButtonPlayModeTests` + `Pass7_Verify/05`)
- **Screenshots:** — *(Feature-/UX-Lücke — aktuell nur per `Alt+F4` oder Fenster-`X` beendbar)*
- **Beobachtung / Wunsch (Philipp):**
  - Dem Spiel fehlt aktuell jeglicher Knopf zum Beenden des Spiels (im Vollbildmodus kommt man gar nicht regulär aus dem Spiel).
  - Gewünschte Stellen:
    1. Im **ersten Fenster (Profilauswahl / Hauptmenü)** direkt **unterhalb des `OPTIONEN`-Buttons**.
    2. Im **Optionsfenster** (sowie sinnvoll auch in der In-Raid-`[Esc]`-Pause-Karte), damit das Spiel sowohl aus dem Hub als auch aus dem laufenden Raid sauber beendet werden kann.
- **Bereits geprüfter Code-Bestand (read-only):**
  1. **Kein `Application.Quit()` im gesamten Projekt:** Suche über `Assets/_Project/Scripts/Game.Runtime/*.cs` liefert **0 Treffer** für `Application.Quit`.
  2. **Profilauswahl / Hauptmenü (`Assets/_Project/UI/Hub/HubBunkerScreen.uxml`, Z. 44–51 & `HubBunkerUiController.cs` / `HubBunkerUiController.MainMenuAndDeploy.cs`):**
     - `.menu-footer` enthält aktuell `enter-hub-button` (`BUNKER BETRETEN`, Z. 45) und darunter `menu-options-button` (`OPTIONEN`, Z. 46) — darunter ist direkt sauber Platz für `menu-quit-button` (`SPIEL BEENDEN`).
  3. **Optionsfenster & In-Raid-`[Esc]`-Menü (`Assets/_Project/UI/Shared/OptionsModal.uxml`, Z. 17–20, 41–46, 140–146 & `OptionsModalController.cs`):**
     - `options-raid-pause-card` hat `raid-pause-resume-button` und `raid-pause-options-button` (Z. 18–19); `options-modal-card` hat die linke Kategorie-Leiste `options-nav-rail` (Z. 41–46) sowie `.options-footer-actions` (Z. 142–145).
- **Sauberer Fix-Ansatz:**
  1. **Zentraler, sauberer Shutdown in `ZseGameApp.cs` (`RequestQuitApplication()`):**
     - Speichert aktives Profil & `GameSettings` atomar auf Disk, verlässt/beendet eine aktive Co-op-Lobby / NGO-Verbindung sauber (ohne hängende Sockets) und ruft `Application.Quit()` auf (im Editor `#if UNITY_EDITOR UnityEditor.EditorApplication.isPlaying = false; #endif`, mit optionalem Test-Override-Delegate für automatisierte Tests!).
  2. **Profilauswahl (`HubBunkerScreen.uxml/.uss` + `HubBunkerUiController`):**
     - Unter `menu-options-button` den Button **`menu-quit-button`** (`SPIEL BEENDEN`, dezenter Danger-/Red-Ghost-Stil) ergänzen und an `ZseGameApp.Instance.RequestQuitApplication()` verdrahten.
  3. **Optionsfenster & In-Raid-`[Esc]`-Menü (`OptionsModal.uxml/.uss` + `OptionsModalController.cs` + `HubBunkerUiController` / `RaidGameCoordinator`):**
     - Event `QuitGameRequested` an `OptionsModalController`.
     - Button **`options-btn-quit`** (`SPIEL BEENDEN`) sauber unten in `options-nav-rail` (oder `.options-footer-actions`) sowie **`raid-pause-quit-button`** unter `OPTIONEN` in `options-raid-pause-card`.
     - Im laufenden Raid optional kurzer **2-Klick-Bestätigungsschutz** (*„WIRKLICH BEENDEN? (RAID-FORTSCHRITT)“*, Reset bei Schließen), damit im Gefecht kein versehentlicher Klick das Spiel schließt.
  4. **Test-/Audit-Idee:** UITK-PlayMode-Tests (`Bug049OptionsModalUiTests` & `HubBunkerUiTests`): Prüfen, dass (a) `menu-quit-button` in der Profilauswahl direkt unter `menu-options-button` sichtbar, ohne Overlap und klickbar ist, (b) `options-btn-quit` im Optionsfenster sowie `raid-pause-quit-button` im Raid-`[Esc]`-Menü sichtbar sind und den injizierten Quit-Callback (inkl. Save-Flush-Check) zuverlässig auslösen, ohne den Unity-Testrunner zu beenden.

---

### Pass 8 (BUG-068 .. BUG-081 · GitHub Alpha-Issues `#1`–`#14` · 2026-12-17)
- **Status:** Alle 14 offenen GitHub-Issues aus `PhilippR00/zse` (`#1`–`#14`, inkl. Bug-Reporter-Artefakten aus `origin/alpha-bug-reports`) vollständig analysiert, behoben, getestet und visuell abgenommen.
- **Commits:**
  - `6f39610` (`#1`, `#8`): `PlayerProfileState.ReconcileEquippedWeaponsWithStash`, `LoadoutBackpackGrid` & `LoadoutSecureGrid` inkl. Save-Persistenz, unbegrenzter Munitionspackung und `Pass8LoadoutAndSoldWeaponTests`.
  - `5d6b096` (`#2`, `#3`, `#4`, `#5`, `#6`): Zentrale `ZseRenderingLayers` (Bit 0 Environment/Decals, Bit 1 Characters, Bit 2 FP Viewmodels), `_LIGHT_LAYERS` + `_WRITE_RENDERING_LAYERS` in `ZSE_WeaponPBR.shader` & `ZSE_EnvironmentPBR.shader`, `PC_Renderer.asset` `decalLayers: 1`, `PC_RPAsset.asset` straffere Shadow-Biases (`0.05`/`0.35`), URP-High-Soft-Shadows auf `PlayerFlashlight` ohne Built-In-Warnung sowie anatomisch korrekte `WP_FireAxe`-Griffanker (`Anchor_Grip_R` oben / `Anchor_Grip_L` unten).
  - `af8387b` (`#4`, `#5`, `#7`): Wand-clippendes Treppengeländer (`HandrailN`, `Post_0..4`) aus `Mod_Stair_Flight_6m.fbx` entfernt, `CreateInteriorEmergencyLight(..., castShadows: false)` (reduziert zusätzliche Shadow-Atlas-Maps von 25 → 1!), explizite `DecalMask` auf allen World-Decals, `Map01_Lindenstrasse.unity` & `Map02_Altstadt.unity` neu kompiliert.
  - `47538a3` (`#1`, `#8`–`#14`): Interaktive Hub-Loadout-Grids (Drag & Drop, Quick-Pack, Split/Rotate/Unpack, Gewicht-Anzeige über dem Fold), Entfernen der `.stage-top-pill` & redundanter Deploy-Buttons, deaktivierter Solo-Co-op-Button, Crafting-Stations-Farbcodierung & Filter, 3-spaltiger Charakter-Tab (`FÄHIGKEITEN`), Viktor-zentrierte Bunker-/Charakter-Kameras sowie überarbeitete 3D-Crew-Ecke (`Env_HubBunker.fbx`).
- **Verifikation:** 145/145 Headless .NET · 168/168 Unity EditMode (inkl. `MapRealismAuditTests` & `HubBunkerRealismAuditTests` 6/6) · 114/114 Unity PlayMode/NGO/UITK · 12/12 Python WorldGen · Console `0 Errors / 0 Warnings` · `netcode list_worlds == []` · alle visuellen Fixes per Screenshot abgenommen.

---

### Pass 9 (BUG-082 .. BUG-101 · GitHub Alpha-Issues `#15`–`#34` · 2026-12-17)
- **Status:** Alle 20 offenen GitHub-Issues aus `PhilippR00/zse` (`#15`–`#34`, inkl. Bug-Reporter-Artefakten auf `origin/alpha-bug-reports`) vollständig analysiert, behoben, getestet, visuell abgenommen, gepusht und Queue geleert (`0` offene Issues, `0` Tickets auf `alpha-bug-reports` via `466efeb`/`f536c19`, kein Release-Build).
- **Commits:**
  - `9e6a2c4` (`#18`, `#23`, `#34`): Waffen-gebundene Mods auf `GridItemPlacement` inkl. JSON-Save-Persistenz, Co-op-Client-Arm-Stamina-Regeneration in `CoopRaidParticipantSystem.Tick()`, Downed/Dead-Bodenhöhen-Kamera mit Dutch-Roll & ausgeblendeten FP-Viewmodels sowie `Pass9GameplayAndCoopSimulationTests`.
  - `76cca44` (`#19`, `#22`, `#27`, `#28`, `#31`): Steam-Overlay-Prüfung, Invite-Link-Fallback & Online-Freundesliste mit `InviteUserToLobby`, Remote-Co-op-Waffenmontage in der Hand (Nahkampf & Schusswaffen), Remote-Client-Hunger/Durst/Blutung & Infektions-Countdown bis `DiedZombified` sowie Pistolen-Reservemunition-Sync aus Hub-Loadout-Grids.
  - `c7277cc` (`#20`, `#21`, `#32`): 2-zeilige Waffen-Übersicht im Co-op-Active-Loadout, kompakte randfreie Bottom-Right-Qty-Pill auf Hub-Loadout-Tiles und Nano-Banana-RGBA-Blut-Vignette (`T_UI_LowHpBloodOverlay.png`) im Raid-HUD.
  - `5aee721` (`#30`): Kalibrierte Taschenlampen-Intensitäten (`18` Tag / `72` Nacht, `PlayerRig.prefab` Default `72` / `innerSpotAngle 20`) + 0-GC-Nahbereichs-Dämpfung (`Physics.SphereCastNonAlloc` + `ActiveRemoteAvatars`).
  - `84492d1` (`#15`, `#16`, `#17`, `#24`, `#25`, `#26`, `#29`, `#33`): Map02-Marktplatz vollflächig eingeebnet + 1,0m-Pflastermesh, Grundschule Am Wall komplett neu gestaltet (Fassade, Portal, Schulschild, Schulhofweg, Klassenzimmer-Props), Zufahrt `r_lazarett_zufahrt`, Querschnitts-Terrain-Subdivision gegen Garageneinfahrt-Buckel, belebte Wiesen (fBm-Laubsplat, Mikro-Relief, 28k Gras/10,5k Farne, ~95 Decals), klinische Map01-Sanitätsstation & bündiges Arztpraxis-Vordach, Straßenende-Exfils mit Evakuierungs-Tunnelportal (`Landmark_ExfilTunnel_Portal.fbx`) ohne Sackgassen-Zebrastreifen + verstärktem Flare-Rauch sowie ausgebauter 32×28m-Gewerbe-Parkplatz inkl. `PlayableMap_PassesPass9WorldGenAndLandmarkAudit`.
  - `63bcc73` (Phase-3-Verifikation & Map-Recompile): Rekompilierte `Map01_Lindenstrasse.unity` & `Map02_Altstadt.unity`, Asphalt-Alley-Curb-Bleed-Fix, Tunnel-Schild-UV-Fix, Hub-Loadout-USS-Feinschliff & `Pass9IssuesRegressionPlayModeTests`.
- **Verifikation:** 149/149 Headless .NET (0 Warnings) · 12/12 Python WorldGen · 174/174 Unity EditMode (inkl. `MapRealismAuditTests` Pass 8+9) · 116/116 Unity PlayMode/UITK/NGO · Console `0 Errors / 0 Warnings` · `netcode list_worlds == []` · alle 7 Map-Fixes per Screenshot visuell abgenommen.

---

## 4. Arbeitsablauf für weitere passive Playtest-Funde

Während ein Milestone gebaut wird, können jederzeit neue Screenshots oder Beobachtungen hier ergänzt werden:
1. Screenshot(s) mit sprechendem Namen `YYYY-MM-DD_NN_<kurzbeschreibung>.jpg/.png` in `Docs/Bugs/Screenshots/` ablegen.
2. Neuen Eintrag mit nächster ID (`BUG-009`, `BUG-010`, …) in Abschnitt 2 (Tabelle) und Abschnitt 3 (Detail) aufnehmen.
3. Sobald der laufende Milestone sauber abgeschlossen und committed ist, starten wir einen dedizierten **Bugfix- & Map-Realismus-Pass**, arbeiten alle `P0`/`P1`/`P2`-Einträge ab, aktualisieren `Docs/map-generation-pipeline.md`, kompilieren alle Maps neu und sichern alles mit dem automatisierten Map-Realismus-Audit-Test ab.
