# ZSE Pipeline V6 — Architectural Design Briefs (All 60 POIs · Map01–Map06)

Stand: 2026-12-30  
Basis: Web-Recherche realer deutscher/NRW-/Sauerland-Referenzgebäude + 1:1-Abgleich mit allen 6 Nano-Banana-2D-Taktikkarten (`Docs/Art/WorldGenPreviews/sector_01..06/*_tactical_map_v4.png`) und Koordinatenkarten.

---

## Globale Pipeline-V6-Architektur- & Material-Regeln

1. **100 % eigenständige Blender-5.0-Meshes (`POI_V6_S0X_<poiId>.fbx`):** Kein POI nutzt das 2m-Wohnhaus-Modul-Kit (`build_modular_kit_suburb.py`). Jeder POI hat seine eigene Silhouette, Wandtiefe (`0,28–0,40 m` Laibungen), Fensterarchitektur, Dachlandschaft, Hang-Fundamentsockel und Innen-Tragwerk.
2. **100 % einzigartige Sektor-Materialfamilien (`Mat_POI_S01_*` .. `Mat_POI_S06_*`):**
   - **Hartes Verbot** für alle POI-Architektur-Renderer (`Structure/`): keine Standard-/Wohnhaus-Materialien (`Mat_Plaster*`, `Mat_Clinker*`, `Mat_Concrete`, `Mat_CorrugatedMetal`, `Mat_HalfTimber_Altstadt`, `Mat_RoofSlate`, `Mat_RoofTiles_*`, `Mat_Roof_BitumenFlat`, `Mat_Interior_*`, `Mat_V4_Plaster_*`, `Mat_V4_Clinker_*`, `Mat_V4_RoofTiles_*`, `Mat_V4_RoofSlate_*`, `Mat_V4_Interior_*`).
   - Jede Sektor-Familie besitzt **10–12 neu gebackene Cycles-PBR-Textursets** (`Assets/_Project/Art/Textures/POI_V6/S0X/T_POI_S0X_*_{Albedo,Normal,MaskMap}.png`, 2–3 Hero-Sets in `2048×2048`, 8–9 Sets in `1024×1024`, BC7/DXT5) + Zero-VRAM-Materialvarianten + eigene Glas-/Emissive-/Metall-/Schilder-Materialien.
   - **VRAM-Budget (RTX 3070 · 8 GB):** ~80–90 MB GPU-VRAM-Delta pro Sektor → Gesamt pro Map `~420–490 MB` est. GPU VRAM (`≤ 650 MB` Ziel, `≤ 750 MB` Hard-Guardrail).
3. **Realistische Raum- & Geschosshöhen:**
   - Einzeltage-Hallen (Supermarkt, Turnhalle, Lokschuppen, Schlammhalle, Spedition, Rettungswache, Gefahrstofflager, Energiezentrale): `4,6 m – 6,8 m` lichte Höhe mit sichtbaren Stahlbindern, Leimholzträgern, Oberlichtbändern oder Lüftungskanälen.
   - 2G-/3G-Repräsentations- & Industriebauten (Rathaus, Grundschule, Kirche, Klinik, Stellwerk, Leitstand, Reaktorhalle, Rangierhalle, Werksfeuerwehr): `3,8 m – 4,6 m` Geschosshöhe (Treppensteigung strikt `≤ 37°` NavMesh-konform), doppelgeschossige Hallen-Lufträume/Galerien wo architektonisch typisch.
4. **Gameplay- & NavMesh-Vertrag:** Exakte 1:1-Synchronisation mit `building_*.json` (Türausschnitte `1,48 m × 2,36 m` frei für `DoorLeaf_*`, Treppen-Ausschnitte `STAIR_VOID` für `StairRampCollider_*`, `>= 0,95 m` Durchgangsbreite, `0` Road-Intrusions, `0` Clipping, `0` Licht-Leaks).

---

## Sektor 01 — `Map01_Lindenstrasse` (10 POIs · `POI_V6/S01/`)

### Web- & 2D-Karten-Referenz
- **Nahkauf/REWE NRW:** Eingeschossiger, präsenter Supermarkt-Kubus mit `4,8 m` Raumhöhe, weit auskragendem Eingangs-Vordach zum großen West-/Ost-Parkplatz, raumhoher Glas-Schaufensterfront, Anthrazit-Sandwichpaneel-Attika, Dach-HVAC/Oberlichtern, innen Terrazzo-Fliesen, weiße Akustik-Rasterdecke, Kassenzeile, Backshop & Kühlregal-Inseln.
- **KFZ-Werkstatt DE:** Stahlhalle mit `4,5–6,0 m` lichter Höhe unter Stahlfachwerkbindern, breite verglaste Sektionaltore, ölbeständiger Epoxidboden, halbhoher weiß-grauer Spritzschutz-Fliesensockel, 2-Säulen-Hebebühnen, Wartungsgrube & Meister-Empore.
- **DRK/THW Katastrophenschutz-Zelt (SG 50 / SG 30):** Gekoppelter Aluminium-Stangengerüst-Großzelt-Komplex (`10×5,6m` + `6×5,6m` gekoppelt, weiß-olives schweres Zeltgewebe, Firsthöhe `3,8–4,0 m`, Schleusen-Übergänge, Abspannseile, rote Kreuze, mobile Bodenplatten) — **kein** Steinhaus!
- **Stadtwerke Umspann-/Trafohaus NRW:** Markanter hoher Klinker-Funktionsbau (`5,2 m`) im Industriebau-Stil mit Stahl-Lüftungsjalousien, Porzellan-Isolatoren, Trafotoren & Hochspannungs-Warnbändern.

### Dedizierte S01-PBR-Materialfamilie (`Mat_POI_S01_*`)
1. `T_POI_S01_RetailSandwich` (2K): Anthrazit-Mikrolinierte Sandwichfassade + silberne Fugen (Nahkauf, KFZ, Arztpraxis-Akzent)
2. `T_POI_S01_MineralPutzFine` (2K): Feiner gewerblicher Kratzputz in Warm-Weiß/Sand/Apotheken-Creme (Apotheke, Arztpraxis, Parkvilla)
3. `T_POI_S01_TownClinker` (2K): Hochgebrannter dunkelroter Stadtwerke-/Geschäftshaus-Klinker (Reihenhaus West, Trafohaus, Sockel)
4. `T_POI_S01_TerrazzoFloor` (1K): Heller gewerblicher Terrazzo-Sprenkelboden (Nahkauf, Apotheke, Arztpraxis)
5. `T_POI_S01_WorkshopEpoxy` (1K): Ölgezeichneter Industrieboden-Epoxid mit gelben Arbeitszonen-Markierungen (KFZ, Garage, Trafo)
6. `T_POI_S01_AcousticCeiling` (1K): Weiße 60×60 Odenwald-Akustik-Rasterdecke mit Fugen (Supermarkt, Praxis, Apotheke)
7. `T_POI_S01_HygieneTileWall` (1K): Weiße/hellgraue Gewerbe- & Werkstatt-Wandfliesen (KFZ-Spritzschutz, Praxis, Kühlbereich)
8. `T_POI_S01_StandingSeamRoof` (1K): Stehfalz-Zink-/Anthrazit-Metalldach + Bitumen-Dachbahn (Nahkauf, KFZ, Praxis, Parkvilla)
9. `T_POI_S01_TentCanvas` (1K): Schweres PVC-/Baumwoll-Zeltgewebe mit Nähten & Falten (Sanitätszelt Süd)
10. `T_POI_S01_OakParquetVilla` (1K): Fischgrät-Eichenparkett & Naturstein-Sockel (Parkvilla, Reihenhaus OG)
11. `T_POI_S01_ConcreteFortified` (1K): Schalungsrauer Kontrollposten-/Bunkerbeton + Stahlblech (Wachposten SO, Garagenhof)
12. Plus Zero-VRAM-Materialvarianten (`Mat_POI_S01_RoofClay_Villa`, `Mat_POI_S01_WallMedical`, `Mat_POI_S01_SteelTruss`, `Mat_POI_S01_Glass_Storefront`, `Mat_POI_S01_Emissive_RedCross`, `Mat_POI_S01_Emissive_Retail`, `Mat_POI_S01_SignAtlas`).

### Alle 10 POIs Sektor 01
| POI ID | Alt (m) | Neu V6 (m) | Geschosse & Höhe | Grundriss / Dach / Außen-Unikat | Innen-Architektur & V6-Hero-Einbauten |
|---|---|---|---|---|---|
| `poi_nahkauf_markt` | 18×14 | **24×18** | 1G · **4,8 m** | Großer L-Ausschnitt-Supermarkt, weit auskragendes Stahl-Vordach + gelb-rotes Leuchtband, raumhohe Glasfront, Dach-HVAC & Lichtkuppeln | Terrazzo, Akustik-Rasterdecke, Sicht-Stahlträger, Kasseninseln, gekühlte Warenwand, Backshop-Tresen |
| `poi_linden_apotheke` | 12×12 | **16×14** | 2G · **3,8 m** | L-förmige Eck-Apotheke mit Walmdach (2D-Karte!), Naturstein-Sockel, breiten Schaufenstern, 3D-Leuchtkreuz & Vordach | Helle Offizin mit Holz-Apothekenschubladenwand, gläserne Beratungstheke, Labor-Fliesenzone |
| `poi_arztpraxis_nord` | 14×12 | **18×14** | 2G · **3,8 m** | Moderner Staffelbau mit Flachdach-Attika, vertikalen Alu-Sonnenschutzlamellen, Fensterbändern & Glas-Eingangsvordach | Medizin-Terrazzo, Akustikdecke, Empfangstresen, gläserne Behandlungsräume, Röntgen-Warnbereich |
| `poi_kfz_werkstatt` | 18×14 | **22×16** | 2G · **3,8 m** (Halle offen bis **7,4 m**) | Große Industriehalle mit 3 verglasten Sektionaltoren, Sandwich-Fassade, Dach-Oberlichtband, Kompressor-Anbau & Werkstatt-Gantry | Sichtbare Stahlfachwerkbinder, 2-Säulen-Hebebühnen, Wartungsgruben-Rahmen, Meister-Empore |
| `poi_reihenhaus_west` | 12×10 | **14×12** | 2G · **3,6 m** | Markantes Klinker-Eckhaus mit Treppengiebel, Laden-Schaufensterfront im EG & tiefen Sprossenfenstern | Laden-Fliesenboden im EG, Eichenparkett im OG, Klinker-Nische & Tresen |
| `poi_efh_park` | 12×10 | **16×12** | 2G · **3,7 m** | Repräsentative Architekten-Parkvilla mit Naturstein-Sockel, dunklem Schiefer-Walmdach, Panoramafenstern & gläsernem Wintergarten | Eichenparkett, offene Galerie-Brüstung, Kaminwand, Wintergarten-Verglasung |
| `poi_garagenhof_sw` | 12×8 | **16×10** | 1G · **3,8 m** | 5-teilige Gewerbe-Garagenzeile mit offenen/halbgeöffneten gerippten Metall-Kipptoren, Betonsturz & Dachattika | Öl-Epoxidboden, Beton-Trennpfeiler, Werkbank- & Reifenregal-Nischen |
| `poi_sanitaetszelt_sued` | 12×10 | **16×12** | 1G · **4,0 m** | Gekoppelter DRK/THW-SG50-Großzelt-Komplex: weiß-olives Zeltgewebe, Satteldach-First, sichtbares Alu-Rohrgerüst, Abspannseile & Schleuse | Alu-Bogenbinder innen, Zelt-Trennvorhänge, mobile Kunststoff-Bodenplatten, Triage-Infusionsständer |
| `poi_wachposten_so` | 10×8 | **14×10** | 1G · **3,8 m** | Fortifizierter Polizei-/Militär-Kontrollbau: Sichtbeton, Panzerglas-Beobachtungskanzel, weit auskragendes Kontroll-Vordach & Warnstreifen | Kontrollpult-Tresen, Sichtschlitze, Waffen-/Funkspinde, Stahl-Sicherheitstür |
| `poi_trafo_nordost` | 10×8 | **12×10** | 1G · **5,2 m** | Hohes Stadtwerke-Klinker-Umspannwerk mit Stahl-Lüftungslamellen, Dach-Porzellanisolatoren, Hochspannungsschild & Doppelflügel-Stahltor | Hochspannungs-Trafozellen, Kabeltrassen-Decke, Schutzgitter & Schaltanlage |

---

## Sektor 02 — `Map02_Altstadt` (10 POIs · `POI_V6/S02/`)

### Web- & 2D-Karten-Referenz
- **Westfälisches Altes Rathaus (Attendorn/Sauerland-Typ):** Monumentaler symmetrischer Barock-/Sandsteinbau am runden Marktplatz, hohes gebrochenes Schiefer-Mansarddach, zentraler Uhrturm-Dachreiter mit Kupferhaube, Erdgeschoss-Arkaden, prächtiger Ratssaal im OG (`4,2 m`).
- **Sauerland-Hallenkirche St. Jakobus:** Grauwacke-/Bruchstein-Mauerwerk, hoher Schiefer-Westturm (`22 m`) mit spitzem Helm & Schallluken, gotische Spitzbogen-Maßwerkfenster mit Buntglas, eingezogener Chor mit Altar, Kirchenpfeiler, Bänke & Holz-Orgelempore.
- **Wilhelminische Grundschule:** Langgestreckter roter Klinker-Prachtbau mit Sandstein-Gesimsen, hohen Rund-/Segmentbogen-Sprossenfenstern, Uhrgiebel-Mittelrisalit, Terrazzo-Fluren & `4,2 m` hohen Klassenräumen.
- **DIN-18032 Dreifeld-Turnhalle (`24×36 m`):** `6,8 m` Hallenhöhe, durchgehendes blendfreies Oberlichtband, hölzerne Prallwand bis `2,4 m`, flächenelastisches Sportparkett mit Feldlinien, Leimholz-/Stahlbinder, Basketballkörbe & Sprossenwände.

### Dedizierte S02-PBR-Materialfamilie (`Mat_POI_S02_*`)
1. `T_POI_S02_BaroqueSandstone` (2K): Behauener westfälischer Sandstein mit Quaderfugen (Rathaus, Postamt, Nordtor-Akzent)
2. `T_POI_S02_ChurchQuarryStone` (2K): Sauerländer Grauwacke-Bruchstein (St. Jakobus-Kirche, Nordtor-Wache)
3. `T_POI_S02_AltstadtSlateHang` (2K): Traditioneller Sauerländer Schieferbehang + Mansard-Schieferdeckung (Kirchturm, Rathaus-Dach, Bürgerhaus, Patrizier-Giebel)
4. `T_POI_S02_WilhelminianClinker` (1K): Wilhelminischer Schul-/Post-Klinker mit Zierfugen (Grundschule, Postamt, Eisenwaren)
5. `T_POI_S02_PatricianHalfTimber` (1K): Reiches dunkles Eichen-Fachwerk mit weißem Kalkputz (Markt-Apotheke, Bäckerei, Bürgerhaus)
6. `T_POI_S02_GymSportsParquet` (1K): Helles Ahorn-Sportparkett mit farbigen Spielfeld-Linien (Turnhalle)
7. `T_POI_S02_GymAcousticWood` (1K): Geschlitzte Holz-Prallwand / Akustik-Lamellen (Turnhalle, Ratssaal-Täfelung)
8. `T_POI_S02_ChurchFlagstone` (1K): Dunkle abgelaufene Kirchen-Natursteinplatten (Kirche, Rathaus-Arkade, Nordtor)
9. `T_POI_S02_HistoricTerrazzo` (1K): Klassischer Schul-/Post-Terrazzo & Schachbrett-Fliesen (Grundschule, Postamt, Bäckerei)
10. `T_POI_S02_HistoricPlasterVault` (1K): Warmer Kalkputz & Gewölbe-Innenputz mit Holz-Täfelung (Rathaus, Kirche, Schule, Bürgerhaus)
11. `T_POI_S02_CopperPatina` (1K): Grünspan-Kupferblech für Dachreiter-Haube, Gesimse & Orgelpfeifen + Buntglas-Textur `T_POI_S02_StainedGlass`.

### Alle 10 POIs Sektor 02
- `poi_altstadt_rathaus` (`24×16 m`, 2G · `4,2 m`): Barock-Sandstein, Arkaden-EG, Schiefer-Mansarddach, zentraler Uhrturm-Dachreiter mit Kupferhaube, Ratssaal-Tafel & Empore.
- `poi_grundschule` (`28×16 m`, 2G · `4,2 m`): Wilhelminischer Klinker, Sandstein-Lisenen, Mittelrisalit-Uhrgiebel, Schiefer-Walmdach, Terrazzo-Flur, Tafelwände & Spinde.
- `poi_turnhalle_lazarett` (`24×36 m`, 1G · `6,8 m`): Monumentale Sporthalle, Oberlichtband, Prallwand, Sportparkett, sichtbare Leimholzbinder, Basketballkörbe, Sprossenwände & Lazarett-Zonen.
- `poi_markt_apotheke` (`16×14 m`, 2G · `3,8 m`): Sauerländer Fachwerk-Patrizierhaus, vorkragendes OG, Schiefergiebel, Holz-Offizin & historische Apothekenschränke.
- `poi_kirche_pfarrheim` (`24×16 m`, 2G · `4,4 m`, Turm `22 m`): Bruchstein-Hallenkirche, Spitzbogen-Maßwerk + Buntglas, Schiefer-Spitzturm, Pfeiler, Chor-Altar, Bänke & Orgelempore.
- `poi_postamt_ost` (`18×14 m`, 2G · `4,0 m`): Gründerzeit-Postamt, Rundbogen-Schalterhalle, Schiefer-Walmdach, Paketrampe & Holztresen.
- `poi_eisenwaren_sued` (`16×12 m`, 1G · `4,4 m`): Handwerks-Schlosserhof mit korbbogigem Werkstatttor, Klinker-Fachwerk & Schwerlastregalen.
- `poi_baeckerei_sw` (`16×12 m`, 2G · `3,7 m`): Eck-Bäckerei & Café, gestreifte Markise, breites Schaufenster, Schachbrettfliesen & Steinofen-Backstube.
- `poi_nordtor_wache` (`14×10 m`, 1G · `4,4 m`, Turm `11 m`): Mittelalterlicher Bruchstein-Torturm mit Wehrgang, Schießscharten & steilem Schieferdach.
- `poi_buergerhaus_no` (`14×12 m`, 2G · `3,8 m`): Schmales hohes Schiefer-Giebel-Bürgerhaus mit 2G-Buchhandlung & Holzbalkendecke.

---

## Sektor 03 — `Map03_Klaerwerk` (10 POIs · `POI_V6/S03/`)

### Web- & 2D-Karten-Referenz
- **Kommunales Klärwerk NRW (Emscher-/Ruhrverband-Vorbild):** Skulpturaler schalungsrauer Sichtbeton kombiniert mit petrol-blaugrauer Stahlblech-Verkleidung, Gitterrost-Laufstegen, Hallenkranbalken, Flanschrohr-Batterien & blau-weiß gekacheltem Wasserlabor.
- **Schleusenhaus:** Massiver Ufer-Betonbau mit weit auskragender verglaster Steuerkanzel über der Schleuse.
- **Gärtnerei:** Hölzerner Verkaufsbau + echtes vollverglastes Stahl-Gewächshaus mit Satteldach!
- **Anglerheim & Vereinsheim:** Geteertes dunkles Flussufer-Bootshaus mit Steg/Slipway; gemütliches Kleingarten-Vereinsheim mit Holzveranda.

### Dedizierte S03-PBR-Materialfamilie (`Mat_POI_S03_*`)
1. `T_POI_S03_BoardFormConcrete` (2K): Schalungsrauer Wasserbau-Sichtbeton mit Ankerlöchern & Feuchtepatina
2. `T_POI_S03_PetrolSteelCladding` (2K): Petrol-blaugraue Profilstahl-Industriefassade (Klärwerk, Pumpwerk, Schlammhalle)
3. `T_POI_S03_TarredTimber` (2K): Dunkel geteerte Holzschalung & Vereinsheim-Holzfassade (Anglerheim, Vereinsheim, Gärtnerei)
4. `T_POI_S03_SteelGratingFloor` (1K): Feuerverzinkter Gitterrost- & Riffelblechboden (Pumpwerk, Schlammhalle, Trafo)
5. `T_POI_S03_WaterLabTiles` (1K): Hygienische hellblaue/weiße Labor-Wand- & Bodenfliesen (Klärwerk-Labor)
6. `T_POI_S03_GalvanizedBarn` (1K): Verwittertes verzinktes Wellblech & Holzbohlen (Düngerlager, Schlammhalle-Dach)
7. `T_POI_S03_BunkerConcrete` (1K): Schwerer monolithischer Sperrlinien-Stahlbeton (Ostufer-Bunker, Schleuse-Sockel)
8. `T_POI_S03_BitumenRoofMembrane` (1K): Flachdach-Bitumenbahn mit Kies-Rand & Lichtkuppeln
9. `T_POI_S03_ClubhousePlankFloor` (1K): Geölte Holzdielen & warme Innenvertäfelung (Vereinsheim, Anglerheim)
10. `T_POI_S03_RustPipeMetal` (1K): Industrielle Rohr-/Flansch- & Kranbahn-Stahloberfläche + Gewächshaus-Glas (`Mat_POI_S03_Glass_Greenhouse`).

### Alle 10 POIs Sektor 03
- `poi_klaerwerk_labor` (`24×18 m`, 2G · `4,0 m`): Großer C-/U-förmiger Betriebskomplex (exakt 2D-Karte!), Sichtbeton + Petrol-Metall, Leitwarte, gefliestes Wasserlabor & Proben-Kühlregale.
- `poi_pumpwerk_rechen` (`20×14 m`, 2G · `4,2 m`): Hohe Pumpen- & Rechenhalle, gelber Hallenkranbalken, Pumpengruben-Gitterrost, Flanschrohr-Sammler & Sichtbeton.
- `poi_schleusenhaus` (`16×12 m`, 2G · `3,8 m`): Fluss-Betonbau mit auskragender verglaster Schleusen-Steuerkanzel & Schaltpult.
- `poi_vereinsheim_triage` (`18×14 m`, 1G · `4,2 m`): Holz-/Klinker-Vereinsheim mit überdachter Veranda, Satteldach, Holztheke & Triage-Anbau.
- `poi_schlammhalle` (`22×12 m`, 1G · `5,6 m`): Lange Stahlbinder-Trockenhalle mit großen Schiebetoren, Lichtbändern & Entwässerungspressen.
- `poi_trafo_nord` (`14×12 m`, 1G · `4,8 m`): Notstrom-/BHKW-Gebäude mit Abgas-Schalldämpfern, Luftlamellen & Diesel-Aggregaten.
- `poi_gaertnerei` (`18×12 m`, 1G · `4,2 m`): Holz-Verkaufsbau + lichtdurchflutetes Stahl-Glas-Gewächshaus mit Pflanztischen.
- `poi_anglerheim` (`14×10 m`, 1G · `4,0 m`): Dunkles geteertes Holz-Bootshaus am Flussufer mit Slipway-Tor & Bootsstegen.
- `poi_duengerlager` (`12×8 m`, 1G · `5,0 m`): Verzinkte Wellblech-/Holz-Scheunenhalle mit hohem Pultdach & Hochregalen.
- `poi_ostufer_bunker` (`14×12 m`, 1G · `4,0 m`): Monolithischer Stahlbeton-Sperrlinien-Bunker mit Schießscharten, Beobachtungsturm & Stahlschott.

---

## Sektor 04 — `Map04_Klinik` (10 POIs · `POI_V6/S04/`)

### Web- & 2D-Karten-Referenz
- **Deutsches Akutkrankenhaus St. Elisabeth:** Vorgehängte helle Alucobond-Fassadenplatten, durchgehende horizontale Bandfenster, `4,0 m` Geschosshöhe für Medizintechnik/Unterdecken, großes auskragendes RTW-Notaufnahme-Vordach, 2G-Empfangshalle, Glas-Skybridge zum Nordflügel, hygienischer Klinik-Linoleum-/Epoxidboden, weiße Rasterdecke & Wandschutz-Handläufe.
- **Pathologie:** Brutalistischer dunkler Waschbeton-/Klinkerbau mit Dekon-Schleuse, Sektionssaal & Edelstahl-Kühlzellwand.
- **Rettungswache & Logistik:** Rot-weiße moderne RTW-Halle (`5,2 m`) mit 3 verglasten Sektionaltoren; Anthrazit-Trapezblech-Logistikhallen (`5,6 m`) mit LKW-Dock-Toren.

### Dedizierte S04-PBR-Materialfamilie (`Mat_POI_S04_*`)
1. `T_POI_S04_AlucobondFacade` (2K): Helle silberweiße Aluminium-Verbundfassadenplatten mit Schattenfugen (Hauptbau, Nordflügel, Apotheke, Verwaltung)
2. `T_POI_S04_BrutalistWashConcrete` (2K): Dunkler Waschbeton & geriffelter Sichtbeton (Pathologie, Energiezentrale)
3. `T_POI_S04_MedTechTrapezoid` (2K): Anthrazit-Trapezblech-Industriefassade (MedTech, Spedition, Rettungswache-Akzent)
4. `T_POI_S04_ClinicLinoleumFloor` (1K): Fugenloser hygienischer Klinik-Linoleumboden (Blaugrau / Mint / Warmgrau Varianten)
5. `T_POI_S04_SterileWallPanels` (1K): Glatte abwaschbare Klinik-Wandpaneele mit Rammschutzleiste
6. `T_POI_S04_OrStainlessTile` (1K): OP-/Pathologie-Edelstahl- & Großformat-Hygienefliesen
7. `T_POI_S04_EmsRedPanel` (1K): Signalrotes/weißes Rettungswachen-Fassadenpaneel & Warnstreifen
8. `T_POI_S04_HospitalRoofMembrane` (1K): Hellgraue FPO-Klinik-Flachdachbahn mit Technik-Laufwegen
9. `T_POI_S04_WarmWoodPavilion` (1K): Moderne Holzlamellen-Fassade für Sanitätshaus-Pavillon
10. `T_POI_S04_LogisticsConcrete` (1K): Geschliffener Logistikhallen-Industriebetonboden + Klinik-Rasterdecke `T_POI_S04_ClinicCeiling`.

### Alle 10 POIs Sektor 04
- `poi_klinik_hauptbau` (`34×20 m`, 3G · `4,0 m`): Mehrflügeliger T-/H-Klinikkomplex, Alucobond + Bandfenster, großes RTW-Notaufnahme-Vordach, 2G-Empfangshalle, Schockräume, CT-Gantry & Aufzugskern.
- `poi_klinik_nordfluegel` (`30×18 m`, 3G · `4,0 m`): T-/L-OP-&-Bettenhaus-Trakt, Glas-Skybridge-Anbindung, OP-Säle mit OP-Deckenleuchten, Stationstresen & Dach-Technik.
- `poi_pathologie_labor` (`20×16 m`, 2G · `4,0 m`): Düsterer Waschbetonbau, Dekon-Schleuse, Edelstahl-Sektionssaal & Kühlzellwand.
- `poi_gewerbe_medtech` (`26×18 m`, 2G · `4,2 m`): Große Anthrazit-Trapezblech-Logistikhalle mit 4 LKW-Andocktoren, Überladebrücken & Büro-Empore.
- `poi_klinik_apotheke` (`16×12 m`, 2G · `3,8 m`): Moderner Glas-/Metall-Pharmabau mit Pharma-Kühlräumen & Ausgabetresen.
- `poi_rettungswache` (`20×14 m`, 1G · `5,2 m`): Rot-weiße RTW-Fahrzeughalle mit 3 großen verglasten Sektionaltoren, Abgasabsaugung & Einsatzspinden.
- `poi_sanitaetshaus` (`16×12 m`, 2G · `3,8 m`): 2G-Glas-/Holzlamellen-Pavillon mit breiter Schaufensterfront & Beratungsräumen.
- `poi_energiezentrale` (`20×14 m`, 1G · `5,6 m` + `18 m` Doppelschornstein): Kesselhaus mit hohem Doppelschornstein, Turbinen & Rohrsammlern.
- `poi_spedition_nord` (`24×16 m`, 1G · `5,6 m`): L-förmige Speditionshalle mit langer überdachter LKW-Rampe & Rolltoren.
- `poi_verwaltung_ost` (`20×14 m`, 2G · `3,8 m`): Sachlicher 2G-Klinik-Verwaltungsbau aus Klinker/Alu/Glas mit Pförtnerloge & Konferenzraum.

---

## Sektor 05 — `Map05_Bahnhof` (10 POIs · `POI_V6/S05/`)

### Web- & 2D-Karten-Referenz
- **DB Rechteck-Lokschuppen:** Historischer dunkelroter Rußklinker mit Lisenen, 3 parallele Rundbogen-Stahltore direkt auf die Gleise, Shed-/Oberlicht-Sägezahndach, innen Stahlbinder, Rauchabzugshauben & tiefe Wartungsgruben.
- **DB Kanzel-Stellwerk:** Hoher dunkler Bahn-Klinkerschaft + weit auskragende, leicht geneigt verglaste 360°-Panoramakabine im 3. OG (`12 m+`), innen Stelltisch/Spurplan-Gleisbildpult & Funkracks.
- **Große Rangierhalle:** Gewaltige verwitterte Wellblech-Stahlhalle (`8,8 m` First) mit durchlaufendem Dach-Oberlichtband, riesigen Gleis-Schiebetoren & Hallen-Brückenkran.
- **Bundeswehr/NATO-Feldlazarett & Checkpoint:** Gekoppelte olive Militär-Zelte + ISO-Sanitätscontainer; fortifiziertes 2G-Kommandogebäude mit Dach-Wachturm & Sandsack-Brüstung.

### Dedizierte S05-PBR-Materialfamilie (`Mat_POI_S05_*`)
1. `T_POI_S05_SootRailClinker` (2K): Verrußter historischer Reichsbahn-/DB-Klinker (Lokschuppen, Stellwerk, Güterabfertigung, Bahnübergang)
2. `T_POI_S05_WeatheredRailSteel` (2K): Rostgezeichnetes verzinktes Stahl-Wellblech (Rangierhalle, Kranwache, Sanitätsstation)
3. `T_POI_S05_OliveMilitaryCanvas` (2K): Olives Bundeswehr-/NATO-Zeltgewebe & Tarnnetz-Struktur (Feldlazarett)
4. `T_POI_S05_DepotPitConcrete` (1K): Öl- und rußgezeichneter Lokschuppen-/Laderampen-Betonboden mit gelben Grubenkanten
5. `T_POI_S05_ControlRoomTile` (1K): Technischer Stellwerk-/Funkraum-Doppelboden & Akustikwand
6. `T_POI_S05_MilitaryConcrete` (1K): Schwerer NATO-Schutzbunker- & Checkpoint-Beton (Kommando, Munitionsdepot)
7. `T_POI_S05_FreightWoodDock` (1K): Abgenutzte Güterschuppen-Holzbohlen & schwere Schiebetor-Planken
8. `T_POI_S05_RailRoofSlateMetal` (1K): Dunkles Bahn-Sheddach-/Stehfalz-Metall + Güterschuppen-Ziegeldach
9. `T_POI_S05_IsoContainerRibs` (1K): Gerippte ISO-Container-Seitenwand (Feldlazarett-Container, Kranwache, Sanitätsstation)
10. `T_POI_S05_RustSteelTruss` (1K): Dunkler genieteter Eisenbahn-Brücken-/Hallenstahl + Signal-Glas (`Mat_POI_S05_Glass_Tower`).

### Alle 10 POIs Sektor 05
- `poi_checkpoint_kommando` (`22×16 m`, 2G · `3,8 m`): Befestigtes 2G-Militär-Kommandogebäude mit Dach-Wachturm, Sandsack-Brüstung, Lagezentrum & Waffenkammer.
- `poi_rangierhalle` (`30×18 m`, 2G · `4,4 m` / `8,8 m` Halle): Gewaltige Wellblech-Verladehalle mit Dach-Oberlichtband, riesigen Gleis-Schiebetoren & gelbem Brückenkran.
- `poi_stellwerk` (`14×12 m`, 3G · `4,0 m`): Ikonischer DB-Stellwerk-Turm: Rußklinker-Schaft + auskragende geneigt verglaste 360°-Panoramakabine im 3. OG mit Gleisbild-Stelltisch.
- `poi_feldlazarett` (`22×14 m`, 1G · `4,0 m`): Gekoppelter Bundeswehr-/NATO-Feldlazarett-Zelt- & ISO-Container-Verbund (0 Steinhaus-Look!).
- `poi_lokschuppen` (`24×14 m`, 1G · `6,4 m`): Historischer Rußklinker-Lokschuppen mit Sägezahn-/Monitor-Oberlichtdach, 3 Rundbogen-Stahltoren & Wartungsgruben.
- `poi_gueterabfertigung` (`22×14 m`, 2G · `3,8 m`): Langgestreckter roter Bahn-Klinkerbau mit überdachter Laderampe, Walmdach & Güterschuppen-Schiebetoren.
- `poi_munitionsdepot` (`16×12 m`, 1G · `4,2 m`): Massiv bewehrter Stahlbeton-Munitionsbunker mit Splitterschutzwall & Stahlschotts.
- `poi_sanitaets_station_ost` (`16×12 m`, 1G · `4,6 m`): Überdachte Stahlträger-Bahnsteig-Sanitätshalle mit Behandlungs-Container.
- `poi_container_kranwache` (`14×10 m`, 1G · `4,4 m` + Oberkabine): Erhöhte Stahl-/Glas-Terminal-Leitkabine direkt am Portalkran.
- `poi_bahnuebergang_wache` (`14×10 m`, 1G · `4,0 m`): Klassisches Bahn-Klinker-/Schiefer-Schrankenwärterhaus mit Strecken-Erker.

---

## Sektor 06 — `Map06_Chemiepark` (10 POIs · `POI_V6/S06/`)

### Web- & 2D-Karten-Referenz
- **Chemiepark Deutschland (Höchst/Marl/Leverkusen):** Kompromisslose „Form follows function & safety“-Industriearchitektur:
  - **Reaktorhalle:** Kathedralartige hohe Stahlfachwerkhalle (`9,2 m`), isolierte Alu-Verkleidung, äußere Stahltreppen & Rohrkolonnen, innen 2G-Gitterrost-Galerien rund um riesige Rührkessel/Reaktoren.
  - **BSL-3/4 Serum-Labor:** L-förmige Alu-/Glas-Vorhangfassade, Dach-HEPA-Anlagen, DEKON-Personenschleusen, fugenlose Reinraum-Paneele & Cyan/Weiß-Epoxidböden.
  - **Werksfeuerwehr:** L-förmiger karmesinroter/anthrazitfarbener Klinker-/Metallbau mit 4 hohen verglasten roten Rolltoren, `16 m` Schlauchturm, Spindgasse & DEKON-Duschen.
  - **Leitstand (Messwarte):** Massiver 3G-Schutzbetonbau mit schräger Panoramaverglasung im 3. OG, Doppelboden & bogenförmigen Prozess-Leitpulten.

### Dedizierte S06-PBR-Materialfamilie (`Mat_POI_S06_*`)
1. `T_POI_S06_ChemAluCladding` (2K): Isolierte gerippte Aluminium-Industrieverkleidung + Rohr-Isolierblech (Reaktorhalle, Pumpstation, Kühlwerk)
2. `T_POI_S06_CleanroomCurtain` (2K): Hochglanz-Silber/Weiß High-Tech-Vorhangfassade & Reinraum-Modulpaneele (Serum-Labor, Werkstor)
3. `T_POI_S06_FireStationClinker` (2K): Karmesinrot-Anthrazit-Industrieklinker & rotes Feuerwehr-Metallpaneel (Werksfeuerwehr)
4. `T_POI_S06_AcidEpoxyFloor` (1K): Fugenloser Säureschutz-/Reinraum-Epoxidboden (Cyan-Weiß Labor / Grau-Gelb Warnstreifen Industrie)
5. `T_POI_S06_CatwalkGrating` (1K): Schwerlast-Gitterrost & Stahlträger-Struktur (Reaktorhalle-Galerien, Kühlwerk)
6. `T_POI_S06_BlastConcrete` (1K): Explosionsgeschützter Schwerbeton (Leitstand, Gefahrstofflager, B54-Rastposten)
7. `T_POI_S06_HazardStripeTrim` (1K): Schwarz-gelbe Ex-Schutz-/DEKON-Warnmarkierung & Stahlblech
8. `T_POI_S06_ChemRoofTech` (1K): Chemie-Industrie-Flachdach mit Alu-Wartungsstegen & Lüftungslamellen
9. `T_POI_S06_ControlRoomFloor` (1K): Antistatischer Leitstand-Doppelboden & Schallschutz-Wandpaneele
10. `T_POI_S06_DepotFloorNonSlip` (1K): Rutschfester roter/grauer Feuerwehr-Depotboden + Reinraum-/Leitstand-Glas (`Mat_POI_S06_Glass_BSL`, `Mat_POI_S06_Emissive_Cyan`, `Mat_POI_S06_Emissive_RedAlert`).

### Alle 10 POIs Sektor 06
- `poi_serum_labor` (`28×20 m`, 2G · `4,2 m`): L-förmiger High-Tech-Forschungskomplex (2D-Karte!), Alu-/Glas-Vorhangfassade, Dach-HEPA-Cluster, DEKON-Schleusen & BSL-3/4-Reinräume.
- `poi_reaktorhalle` (`30×20 m`, 2G · `4,6 m` / `9,2 m` Kathedrale): Zentrale Stahlfachwerk-Reaktorhalle, Alu-Rohrkolonnen, äußere Treppentürme, innen 2G-Gitterrost-Galerien & Glas-/Stahl-Reaktorkessel.
- `poi_leitstand` (`20×16 m`, 3G · `4,0 m`): Massiver 3G-Schutzbetonbau mit geneigter 360°-Panoramaverglasung im 3. OG, Doppelboden & bogenförmigen Prozess-Leitpulten.
- `poi_werksfeuerwehr` (`26×18 m`, 2G · `4,2 m` + `16 m` Schlauchturm): L-förmiger Klinker-/Metallbau, 4 hohe rote verglaste Rolltore, Schlauchturm, Spindgasse & DEKON-Duschen.
- `poi_gefahrstoff_lager` (`24×14 m`, 1G · `5,8 m`): Abgedichtete Chemie-Lagerhalle mit Auffangwannen-Boden, Warnstreifen & Ex-Schutz-Toren.
- `poi_tank_pumpstation` (`18×12 m`, 1G · `5,2 m`): Massives Pumpenhaus am Tankfeld mit dicken wanddurchdringenden Flanschrohr-Batterien.
- `poi_werkstor_sued` (`18×12 m`, 1G · `4,4 m`): Repräsentatives Industrie-Torhaus mit weit auskragendem Stahldach über der Zufahrt & Drehkreuzen.
- `poi_kuehlwerk_no` (`18×12 m`, 1G · `6,0 m`): Industrie-Kühlbauwerk mit großen Dach-Ventilator-Schloten & seitlichen Lamellen-Lufteinlässen.
- `poi_b54_rastposten` (`16×12 m`, 1G · `4,2 m`): Fortifiziertes Autobahn-Kontrollgebäude mit Überdachung & Panzerglas-Kanzel.
- `poi_lkw_waage` (`16×12 m`, 1G · `4,2 m`): Abfertigungsbau mit erhöhtem Waage-Erkerfenster & überdachter Brückenwaage.
