# ZSE — Pipeline v4 · 2D-Kartografie & Grundstruktur-Plan (Sektoren 02–06)

Stand: 2026-12-22 · **Gate-1-Vorlage (2D-Kartografien & Bauplan)** · Alle 5 Sektoren auf **600×600 m**, eng orientiert an `Assets/_Project/Art/UI/T_SectorMap_Suburb.png` & `Assets/_Project/Data/sectors.json`, nach dem Pipeline-v4-Prinzip **„Code is Truth, Image is Preview“** (0 Fake-Füllhäuser, 100 % begehbare Gebäude, 0 Validation-Errors / 0 Warnings).

> **Schutz des Live-Bestands (`Map02_Altstadt` v3):** Damit `Map02_Altstadt.unity` und alle `19/19` bestehenden WorldGen-Tests während der 2D-Abstimmung 100 % grün bleiben, liegt der v4-Entwurf für Sektor 02 unter `Assets/_Project/Data/Maps/sector_02_altstadt/v4_draft/`. Sektoren `03–06` liegen bereits in ihren finalen Zielordnern unter `Assets/_Project/Data/Maps/`.

---

## 1. Übersicht der 5 neuen 600×600 m Sektoren (Gate-1-Validierung)

| Sektor | Datei-Pfad | POIs (H/N) | Begehbare Archetypen | Gesamt begehbar | `pavedZones` | Vignetten | Relief / Max-Steigung | Besondere Sektor-Strukturen (`sectorFeatures`) | `validate_world.py` |
|---|---|---:|---:|---:|---:|---:|---|---|---|
| **Sektor 02: Altstadt-Markt & Schule (v4)** | `sector_02_altstadt/v4_draft/` | 4 / 6 (10) | 70 (0 Fake) | **80** | 5 | 12 | `26,47 m` / `27,1°` | Neuer Marktplatz-Kopfstein-Komplex (Stände/Brunnen), Schulcampus, Kirchhügel, Stadtmauer | **PASS (0 / 0)** |
| **Sektor 03: Klärwerk & Kleingärten** | `sector_03_klaerwerk/` | 4 / 6 (10) | 51 (0 Fake) | **61** | 3 | 10 | `24,64 m` / `14,3°` | Quarantäne-Fluss + 2 Brücken (Schleusenbrücke & Nordsteg), 4 runde Klärbecken + 2 Rechteck-Becken | **PASS (0 / 0)** |
| **Sektor 04: St. Elisabeth Klinik & Gewerbe** | `sector_04_klinik/` | 4 / 6 (10) | 43 (0 Fake) | **53** | 6 | 11 | `22,54 m` / `15,5°` | 4-Flügel-Klinik-Komplex mit Verbindern, Triage-Vorplatz, **Helipad**, Gewerbepark & Laderampe Nord | **PASS (0 / 0)** |
| **Sektor 05: Güterbahnhof & Sperr-Checkpoint** | `sector_05_bahnhof/` | 4 / 6 (10) | 41 (0 Fake) | **51** | 7 | 12 | `21,74 m` / `22,3°` | 6 parallele Gleise, 22 Güter-/Kessel-/Flachwaggons, B54-Überführung & Militär-Sperr-Checkpoint | **PASS (0 / 0)** |
| **Sektor 06: Chemiepark & B54** | `sector_06_chemiepark/` | 4 / 6 (10) | 35 (0 Fake) | **45** | 7 | 11 | `22,68 m` / `5,0°` | 14 Industrie-Silos (2×4 Großtanks + 2×3 Drucksilos), 3 erhöhte Rohrbrücken, 4-spurige Fernstraße B54 | **PASS (0 / 0)** |
| **Gesamt (Sektoren 02–06)** | | **50 POIs** | **240 Instanzen** *(82 Reuse + 158 Neu)* | **290 Gebäude** | **28** | **56** | | | **5/5 PASS (0 / 0)** |

---

## 2. Wiederverwendung aus `Map01` vs. Neue Grundstrukturen pro Sektor

Wie abgestimmt werden alle bereits fertigen v4-Haus-Archetypen aus `Map01_Lindenstrasse` (`arch_efh_satteldach_a`, `arch_efh_bungalow`, `arch_reihenhaus_2g`, `arch_doppelhaus`, `arch_mfh_eckhaus_2g`, `arch_garage_doppel`, `arch_gartenhaus_schuppen`) überall dort weiterverwendet, wo Vorstadt-, Rand- oder Gartenbebauung vorkommt — **alle sektor-typischen Spezialgebäude, Wahrzeichen und neuen Archetypen erhalten jedoch eigene, dedizierte Grundstrukturen** (eigene CAD-Floorplans, neue 2m-Kit-Erweiterungen bzw. Sektor-Hero-Assets in Phase 2/3):

### Sektor 02 — Altstadt-Markt & Schule (v4)
- **Wiederverwendet aus `Map01`:** `arch_reihenhaus_2g`, `arch_mfh_eckhaus_2g`, `arch_efh_satteldach_a`, `arch_efh_bungalow`, `arch_garage_doppel`, `arch_gartenhaus_schuppen` (11 Instanzen am Altstadtring/Nordwall/Schulhof).
- **Neue Grundstrukturen & Spezial-Kits (Phase 2/3):**
  1. **Altstadt-Marktplatz-Kit (komplett neu):** Modular begehbare Marktstände mit Verkaufstresen & logischen Loot-Flächen (Konserven, Haushaltswaren, verlassene Auslagen), zentraler Marktbrunnen als Deckung & Laut-Exfil-Anker, Kopfsteinpflaster-Platzflächen.
  2. **3 neue Altstadt-Wohn-/Laden-Archetypen:** `arch_altstadt_buergerhaus` (schmales 2–3G Fachwerk-/Giebelhaus mit EG-Laden), `arch_altstadt_eckhaus` (Eck-Bürgerhaus mit Schaufenster), `arch_altstadt_handwerker` (Werkstatt-EG + Wohnung-OG), plus `arch_markt_pavillon` (begehbarer Kiosk/Markthäuschen).
  3. **Neue individuelle POI-Grundstrukturen:** `Grundschule Am Wall` (breiter Mittelflur, Klassenzimmer, Lehrerzimmer, Schulhof-Tore), `Turnhalle (Not-Lazarett)` (große stützenfreie Halle mit Feldbetten-Parzellen, Sichtschutz & Not-OP-Zone), `Altes Rathaus` (Arkadengang, Ratssaal, Funk-Dachboden), `St.-Jakobus-Kirche & Pfarrheim` (Kirchenschiff, Schutzraum, Glockenturm-Landmark), `Nordtor-Stadtmauer-Bogen`.

### Sektor 03 — Klärwerk & Kleingärten
- **Wiederverwendet aus `Map01`:** `arch_gartenhaus_schuppen` (~16 Kleingarten-Lauben!), `arch_efh_satteldach_a`, `arch_efh_bungalow`, `arch_doppelhaus`, `arch_garage_doppel` (Vorstadtrand NW & Werkhof).
- **Neue Grundstrukturen & Spezial-Kits (Phase 2/3):**
  1. **Klärwerk-Becken- & Fluss-Kit:** 4 runde Beton-Klärbecken (`Ø 29 m`) mit begehbaren Umlaufstegen & Räumerbrücken, 2 rechteckige Belebungsbecken, Quarantäne-Fluss (nicht-schwimmbares Wasser-Plane + Uferböschung), `Schleusenbrücke` (Straßenbrücke + Schleusentor) & `Nord-Rohrsteg` (begehbare Fußgänger-/Rohrbrücke).
  2. **2 neue Sektor-Archetypen:** `arch_pump_kiosk` (begehbares Becken-Technikhäuschen), `arch_gewaechshaus_schuppen` (begehbares Glas-Gewächshaus für Kleingärten/Gärtnerei).
  3. **Neue individuelle POI-Grundstrukturen:** `Klärwerk Betriebsgebäude & Labor` (Wasser-Labor, Leitwarte, Chemikalienlager), `Pumpwerk & Rechenhalle` (Maschinenhalle mit Großpumpen & Rohrkeller), `Schleusen-Kontrollhaus`, `Kleingarten-Vereinsheim`, `Anglerheim & Bootshaus Süd`, `Ostufer-Wachbunker`.

### Sektor 04 — St. Elisabeth Klinik & Gewerbe
- **Wiederverwendet aus `Map01`:** `arch_mfh_eckhaus_2g` (Personalwohnheime), `arch_efh_satteldach_a`, `arch_efh_bungalow`, `arch_garage_doppel`.
- **Neue Grundstrukturen & Spezial-Kits (Phase 2/3):**
  1. **Krankenhaus-2m-Architektur-Kit (3G-tauglich):** Helle Klinik-Fassadenmodule, breite Klinik-Flure, Aufzugsschacht-/Treppenhaus-Kerne, gläserne **Verbindungsbrücke (Skybridge)** zwischen Hauptbau (`M1`) & Nordflügel (`M2`), Liegendanfahrt-Vordach, OP-/Intensiv-/Labor-Innenmöbel (Krankenhausbetten, OP-Tisch, Labortische, Isolations-Schleusen).
  2. **Klinik-Helipad-Kit:** Beton-Plattform mit `H`-Markierung, Landebefeuerung, Zaun-Absperrung & Laut-Exfil-Terminal.
  3. **3 neue Sektor-Archetypen:** `arch_klinik_nebenbau` (Praxis-/Personal-Modulbau), `arch_gewerbe_halle_klein` (Kleingewerbe-/Lagerbox mit Rolltor), `arch_pfoertner_kiosk` (Wach-/Pförtnerhaus).
  4. **Neue individuelle POI-Grundstrukturen:** 4 verbundene Klinik-POIs (`Hauptbau & Notaufnahme`, `Nordflügel Bettenhaus & OP`, `Pathologie & Isolations-Labor`, `Klinik-Apotheke`) + `Medizintechnik- & Logistik-Halle Ost`, `Rettungswache & RTW-Depot`, `Spedition & Laderampe Nord`, `Technikzentrale`.

### Sektor 05 — Güterbahnhof & Sperr-Checkpoint
- **Wiederverwendet aus `Map01`:** `arch_garage_doppel`, `arch_gartenhaus_schuppen`.
- **Neue Grundstrukturen & Spezial-Kits (Phase 2/3):**
  1. **Gleisfeld- & Güterwaggon-Kit:** Schotterbett-3D-Streifen, Schienen/Schwellen-Modular-Kit, **3 Waggon-Typen** (begehbare offene Schiebetür-Boxcars mit Loot-Spawns, Kesselwagen als Sichtschutz, Flachwagen mit Militär-Kisten), **B54-Straßenüberführung** über die 6 Gleise, Portalkran & Seecontainer-Stapel.
  2. **Militär-Checkpoint-Kit:** Hesco-/Beton-Blastwände, Wach-/Aussichtstürme, Sandsack-Stellungen, Flutlicht-Masten, Militär-Zelte & Fahrzeug-Schleusentor.
  3. **3 neue Sektor-Archetypen:** `arch_militaer_baracke` (begehbare Militär-Baracke), `arch_bahn_schuppen` (Weichenwärter-/Gleis-Schuppen), `arch_container_bunker` (begehbarer umgebauter Seecontainer-Unterstand — auch in Sektor 06 wiederverwendbar!).
  4. **Neue individuelle POI-Grundstrukturen:** `Militär-Checkpoint Kommando & Waffenlager`, `Große Rangier- & Verladehalle` (mit Gleisrampe & Kran-Galerie), `Stellwerk-Turm` (3G mit Rundumblick übers Gleisfeld!), `Feld-Lazarett`, `Lokschuppen Süd`, `Güterabfertigung & Zoll-Büro`, `Militär-Munitionsdepot`.

### Sektor 06 — Chemiepark & B54
- **Wiederverwendet aus `Map01` & `Map05`:** `arch_garage_doppel`, `arch_container_bunker`.
- **Neue Grundstrukturen & Spezial-Kits (Phase 2/3):**
  1. **Chemiepark-Industrie-Kit:** 2 Größen runder **Industrie-Silos / Lagertanks** (`r = 9,5 m` Großtank + `r = 7,0 m` Drucksilo mit Auffangwanne & Außentreppen), modulare **erhöhte Stahl-Rohrbrücken** über Werkstraßen, IBC-Palettentanks, Gefahrgut-Fässer, Kühlturm-Lüfter, Dekontaminations-Schleusen.
  2. **Fernstraße-B54-Kit:** 4-spurige getrennte Asphalt-Fahrbahn mit Mittelleitplanke, blauen/gelben Bundesstraßen-Schilderbrücken, Ausfahrt-Rampe & Tanklaster-Unfall-Wrack.
  3. **3 neue Sektor-Archetypen:** `arch_chemie_modul` (begehbares Labor-/Technik-Modul), `arch_trafo_bunker` (Schalt-/Trafohaus), `arch_werks_halle_klein` (kleine Industriewartungshalle).
  4. **Neue individuelle POI-Grundstrukturen:** `Synthese- & Serum-Labor` (Reinraum-Schleusen, Labortische, Serum-Tresor), `Reaktorhalle & Prozess-Anlage` (2G mit Stahl-Laufstegen & Kesseln), `Werks-Leitstand` (3G Kontrollwarte), `Werksfeuerwehr & Dekon-Station` (3 Feuerwehr-Tore + Dekon-Schleuse), `Gefahrstoff-Lager`, `Pumpstation Tanklager`, `Werkstor Süd`, `Kühlwerk NO`.

---

## 3. Empfohlene Umsetzungs-Reihenfolge nach 2D-Feinschliff

Nach deiner Abnahme / deinen Änderungswünschen an den 5 2D-Kartografien bauen wir die Sektoren sauber **einzeln oder als 2er-Wellen** (jeweils im eigenen Worktree via `/zse-feature` mit CAD-Grundriss-Gate + Unity-Verification-Gate):
1. **Welle 1 — Sektor 02 (`Map02_Altstadt` v4 Overhaul):** Direktester Sprung auf v4-Niveau, bringt das Altstadt- & Marktplatz-Kit rein und macht beide Einstiegs-Maps (`Map01` + `Map02`) komplett 100 % begehbar (danach kann `build_suburb_buildings_v3.py` endgültig entfernt werden!).
2. **Welle 2 — Sektor 03 (`Map03_Klaerwerk`):** Führt Wasser/Fluss, Brücken & Klärbecken-Kit ein und komplettiert alle **3 Fuß-Sektoren**.
3. **Welle 3 — Sektor 04 (`Map04_Klinik`):** Erster **Fahrzeug-Sektor** — führt 3G-Klinik-Architektur, Skybridge & Helipad ein.
4. **Welle 4 — Sektor 05 (`Map05_Bahnhof`):** Führt Gleisfeld, begehbare Güterwaggons, Überführung & Militär-Checkpoint-Kit ein (wiederverwendbare `arch_container_bunker` & Militär-Props für Sektor 06!).
5. **Welle 5 — Sektor 06 (`Map06_Chemiepark`):** Endgame-Krönung mit Silos, Rohrbrücken, Serum-Labor, Werksfeuerwehr & Fernstraße B54.
