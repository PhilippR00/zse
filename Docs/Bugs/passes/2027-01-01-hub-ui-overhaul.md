# ZSE Bugfix & UI-Overhaul Pass · Hub-Bunker UI (#251–#261)

- **Datum:** 2027-01-01
- **Branch:** `fix/hub-ui-overhaul`
- **Issues:** `#251`, `#252`, `#253`, `#254`, `#255`, `#256`, `#257`, `#258`, `#259`, `#260`, `#261`

## Zusammenfassung der Änderungen

| Issue | Bereich | Ursache & Lösung |
|---|---|---|
| `#251` | Ausrüstung | 4 redundante Paperdoll-Fenster neben Viktor (`slot-clothing-status`, `slot-melee`, `slot-armor-specialist`, `slot-firearm`) samt CSS & Controller-Updates entfernt; Mittelbühne frei für 3D-Viktor + Rechtsklick-Orbit. |
| `#252` | Ausrüstung | `loadout-stash-summary` (`28 POSTEN`) neben `LAGER / STASH` entfernt. |
| `#253` | Ausrüstung | `↺ DREHEN`, `WAFFEN-FOKUS`, `DREHEN ↻` inkl. Script-Funktionen (`HandleRotateSurvivorLeft/Right`, `HandleToggleLoadoutZoom`, `LoadoutModFocusToggled`, `_loadoutModFocusPose`) entfernt; Rechtsklick-Drag zum Drehen erhalten. |
| `#254` | Händler | Eyebrow entfernt, Titel auf `HANDEL & AUFTRÄGE` geändert, `trader-spec-*`-Kurzbeschreibungen unter den Händlern und `STASH FREI: UNBEGRENZT` entfernt. |
| `#255` | Crafting (Blocker) | Eyebrows, `FREI: UNBEGRENZT` & `LIVE STASH` entfernt, Titel auf `CRAFTING` geändert; `crafting-search-input` Layout/Padding/Focus/PointerDown & Subfilter-Skip beim Tippen repariert + `crafting-search-clear-btn` (`×`) ergänzt. |
| `#256` | Charakter | Unten links `Dienstakte` + `Zu Crew & Versorgung →` entfernt; `AKTIVE GESAMT-BONI` füllt den freien Raum als strukturierte `.bonus-entry-card`-Karten mit `.bonus-stat-chip`s. |
| `#257` | Charakter | Gelbes Eyebrow `SPEZIALISIERUNG // PROGRESSION v2` entfernt. |
| `#258` | Charakter / Skillbaum (Blocker) | Dynamische Waffen-Zuordnung aus `WeaponCatalogConfig` (`GetWeaponDisplayNamesForClass`, `FormatWeaponNamesForClass/es`, `SkillTreeSystem.FormatSkillTargetWeaponsDe`) als `.skill-path-weapons` auf Skill-Karten sowie kompakte `skill-weapon-legend-bar` für Nahkampf (*Leichte Klingen* vs. *Schwere Wucht*) und alle Feuerwaffen-Filter. |
| `#259` | Bunker (Hoch) | Breite Top-/Bottom-Docks durch durchgängige, kompakte linke Seitenleiste (`bunker-left-sidebar`, ~34 % Breite) mit 4 Tabs (`ÜBERSICHT`, `WERKBANK`, `MEDBAY`, `GARAGE`), vertikaler Übersicht/Detailkarte/Stufenliste & SUV-Karte ersetzt; `Sanität`/`Sanitätsstation` konsistent (UI, Core, JSON) auf `Medbay` umbenannt; 3D-Bunker-Kameras per `ApplyLeftSidebarFramingOffset` für das offene rechte 66 %-Blickfeld justiert. |
| `#260` | Einsatz / Sektorkarte | Map-Pinpoints auf `SEKTOR 01`–`SEKTOR 06` erweitert, gelbe Eyebrows entfernt, Sektor-Dossier-Titel direkt als `SEKTOR 01 · Lindenstraße`. |
| `#261` | Global Hub-Bunker | Alle 15 gelben `panel-eyebrow` + `menu-eyebrow` über weißen Hauptüberschriften entfernt; innere `section-eyebrow`s in ruhigem Hellgrau/Weiß statt Amber; Top-Bar (`hub-raids-value` raus, luftigere 9 Tabs), Bottom-Bar (`34 px`), Modding (`ZOOM` + `RESET` ohne Drehen-Buttons, `modding-detail-firemodes` als Untertitel), Crew/Co-op kompakter & Theme-Tokens verfeinert. |
