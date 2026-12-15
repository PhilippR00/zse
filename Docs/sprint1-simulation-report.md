# ZSE Sprint 1 — Headless Balancing Simulation Report

- **Simulierte Raids:** 1000 Läufe (parallel & deterministisch in 40.2 ms auf `ZSE.Core.Simulation`)
- **Basis-Konfiguration:** `items_and_loadouts.json`, `combat_and_noise.json`, `enemies.json`, `infection.json`, `extraction.json`

## Ergebnisse nach Strategie

| Strategie | Überlebensrate | Ø Raid-Dauer | Infektionsrate | Zombifizierungen | Ø Munition | Ø Kills | Ø Bisse |
|---|---:|---:|---:|---:|---:|---:|---:|
| Stealth / Nahkampf + ruhiger Exfil | 94.8% (237/250) | 22.5s | 68.4% | 0.0% | 0.0 | 2.3 | 3.5 |
| Schusswaffe + ruhiger Exfil | 100.0% (250/250) | 15.9s | 27.6% | 0.0% | 17.8 | 5.0 | 0.9 |
| Schusswaffe + lauter Kurz-Exfil | 87.6% (219/250) | 12.2s | 72.0% | 0.0% | 18.9 | 5.6 | 3.5 |
| Infiziert ohne Gegenmittel (Notfall-Exfil) | 92.4% (231/250) | 12.9s | 100.0% | 0.8% | 18.8 | 5.5 | 2.1 |

## Ausgangsverteilung im Detail

| Strategie | Extrahiert (gesund) | Extrahiert (infiziert) | Geheilt im Raid | Tod (Kampf) | Tod (Zombifiziert) | Tod (MIA) |
|---|---:|---:|---:|---:|---:|---:|
| Stealth / Nahkampf + ruhiger Exfil | 166 | 71 | 171 | 13 | 0 | 0 |
| Schusswaffe + ruhiger Exfil | 240 | 10 | 69 | 0 | 0 | 0 |
| Schusswaffe + lauter Kurz-Exfil | 152 | 67 | 180 | 31 | 0 | 0 |
| Infiziert ohne Gegenmittel (Notfall-Exfil) | 0 | 231 | 0 | 17 | 2 | 0 |

## Kern-Erkenntnisse & empfohlene Balancing-Schrauben nach erstem Playtest

1. **Stealth vs. Schusswaffe (Lärm-Risiko-Trade-off):** Leiser Nahkampf spart Munition und zieht deutlich weniger Runner an, dauert aber auf dem Weg zum fernen Rand-Exfil spürbar länger.
2. **Lauter Kurz-Exfil als echte Risiko-Entscheidung:** Der zentrale Alarm-Exfil spart Laufzeit, lockt durch 42m-Alarm-Pulse jedoch zuverlässig mehrere Runner & Walker an — hoher Munitions- und HP-Druck während des 9s-Countdowns.
3. **Infektions-USP ohne Gegenmittel:** Bei knappem Infektions-Timer entscheidet die Wahl zwischen schnellem Alarm-Exfil (hohes Kampf-Risiko, aber rechtzeitig raus + 200 CR Hub-Behandlung) vs. sicherem Rand-Exfil (Gefahr der Zombifizierung unterwegs).
4. **Konkrete Stellschrauben in JSON (`Assets/_Project/Data/`):**
   - `enemies.json` → `runner.chaseSpeed` (`5.2`) & `runner.hearingMultiplier` (`1.35`): falls Runner im ersten eigenen Playtest zu gnadenlos aufschließen, leicht Richtung `4.6` / `1.2` senken.
   - `extraction.json` → `loudExtraction.countdownSeconds` (`9.0`) & `alarmNoiseRadiusMeters` (`42.0`): steuert exakt, wie heiß der Alarm-Exfil wird.
   - `infection.json` → `infectionTimerSeconds` (`120.0`) & `hubTreatmentCostCredits` (`200`): bestimmt den Druck zwischen Gegenmittel-Suche und sofortigem Abbruch.
