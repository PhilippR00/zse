# ZSE Sprint 4 — Headless Balancing Simulation Report

- **Simulierte Raids:** 2500 Läufe (parallel & deterministisch in 617.8 ms auf `ZSE.Core.Simulation`)
- **Basis-Konfiguration:** `weapons.json`, `items_and_loadouts.json`, `enemies.json`, `infection.json`, `extraction.json`, `coop_raid.json`

## 1. Waffen-, Kaliber- & Mod-Vergleich (Solo-Szenario, je 250 Läufe)

| Spielstil | Loadout | Lärmradius | Überlebensrate | Ø Dauer | Ø Munition | Ø Kills | Ø Bisse | Ø Aggro-Zombies |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Nahkampf & Stealth | Kampfmesser (Stealth-Nahkampf) | 4.5 m | 100.0% (250/250) | 23.6s | 0.0 | 1.9 | 3.9 | 2.0 |
| Nahkampf & Stealth | Brechstange (Allrounder-Nahkampf) | 7.0 m | 95.6% (239/250) | 23.3s | 0.0 | 2.0 | 3.8 | 2.0 |
| Nahkampf & Stealth | Feuerwehraxt (Schwerer Nahkampf) | 9.0 m | 97.2% (243/250) | 22.2s | 0.0 | 2.0 | 2.5 | 2.8 |
| Lauter Fernkampf | 9mm Pistole (ungedämpft) | 44.0 m | 90.8% (227/250) | 30.4s | 32.2 | 10.1 | 2.6 | 10.9 |
| Lauter Fernkampf | 12G Schrotflinte (8 Pellets, laut) | 58.0 m | 21.6% (54/250) | 19.4s | 13.1 | 7.8 | 6.4 | 14.6 |
| Lauter Fernkampf | 5.56 Karabiner (ungedämpft) | 52.0 m | 100.0% (250/250) | 19.7s | 22.3 | 11.9 | 0.0 | 15.7 |
| Schallgedämpfter Fernkampf | 9mm MP + [SD][OPT][MAG] | 14.0 m | 100.0% (250/250) | 27.5s | 31.5 | 10.0 | 0.0 | 10.7 |
| Schallgedämpfter Fernkampf | 5.56 Karabiner + [SD][OPT][MAG] | 18.2 m | 100.0% (250/250) | 24.9s | 23.5 | 12.3 | 0.0 | 15.6 |

## 2. Co-op Downed / Revive / Spectator-Simulation (je 250 Läufe)

| Co-op Szenario | Trupp-Größe | Trupp-Extraktionen | Squad-Wipes | Revives gesamt | Verblutet | Host-Spectator-Übergänge | Ignorierte Downed-Aggro-Checks | Ø Dauer |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 2-Spieler Co-op (Downed/Revive/Spectator) | 2 | 25/250 | 225 | 183 | 0 | 78 | 287 | 24.0s |
| 4-Spieler Co-op (Voller Trupp + Host-Spectator) | 4 | 120/250 | 130 | 203 | 0 | 243 | 150 | 32.0s |

## 3. Kern-Erkenntnisse & Balancing-Bewertung (Sprint 4)

1. **Schallgedämpfter Fernkampf als echter 2. Spielstil:** `0,35×` Lärmradius reduziert die durchschnittlich alarmierten Vorstadt-Zombies gegenüber lauten Schusswaffen (44–58 m) drastisch, spart Gegenmittel/Verband und hält den Trupp leise.
2. **Klar getrennte Waffenrollen über 3 Kaliber:** Das Kampfmesser (`4,5 m` Lärm, `9` Arm-Stamina) maximiert Stealth-Ökonomie, die Feuerwehraxt (`58` Dmg, `32` Arm-Stamina) dominiert Einzelziele, die 12G-Schrotflinte (8 Pellets, `58 m` Lärm) liefert höchste Nahkampf-Stoppwirkung gegen Horden, und der 5.56-Karabiner skaliert präzise auf Distanz.
3. **Co-op Downed/Revive (`30 s` Bleedout, `4,5 s` `[E]`-Hold, `30 HP`) & Spectator:** Durch `zombiesIgnoreDownedPlayers: true` bleibt das Revive-Fenster auf 600×600 m Groß-Maps taktisch nutzbar, während simultane Squad-Niederlagen sauber als Squad-Wipe enden und frühe Host-Extraktionen/Tode zuverlässig in den Spectator-Modus übergehen.
