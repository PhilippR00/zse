# ZSE Bugfix Pass · Vorschlaghammer-Rucksackposition (#263)

- **Datum:** 2027-01-01
- **Branch:** `fix/sledgehammer-263`
- **Issue:** `#263` (`Hub_Bunker` · `HubBunker/Loadout`)

## Ursache

`WP_Sledgehammer.fbx` besitzt seinen Pivot (`Anchor_Grip_R` = `(0,0,0)`) **mittig** im `0.920 m`-Schaft (`z = -0.440..+0.480 m`, Hammerkopf `z = +0.380..+0.480 m`). Die anderen langen Zweihand-Nahkampfwaffen haben ihren Pivot dagegen deutlich **tiefer** nahe dem unteren Griffende (`WP_FireAxe`: `-0.164..+0.696 m`, `WP_BaseballBat`: `-0.175..+0.665 m`).

Mit dem alten `worldBackpackPos: [0.006, -0.2, -0.01]` (`worldBackpackEuler: [0, 180, 0]`) hing der Vorschlaghammer an `Anchor_Back_Crowbar` (`world Y = 1.235 m`, `5°` Rake, `cos(5°) = 0.9962`) rund `0.26 m` zu tief:
- **Vorher:** `world Y = 0.596..1.517 m` (`midY = 1.056 m`) — Griffende fast am Knie (`0.523 m`), Hammerkopf `1.410..1.517 m` auf Höhe von Schulter/Rucksack-Oberkante (`PackSide = 1.527 m`, `PackTop = 1.573 m`) mit seitlicher Überlappung in die Rolle (`head X = -0.238..-0.153` vs. `pack X = -0.173`).

## Lösung

- `Assets/_Project/Data/weapon_visuals.json` & `Assets/_Project/Resources/Weapons/weapon_visuals.json` (byte-identischer Mirror):
  - `melee_sledgehammer.worldBackpackPos`: `[0.006, -0.2, -0.01]` → **`[0.006, 0.06, -0.01]`** (`+0.26 m` in lokalem `Y`).
  - `worldBackpackEuler` bleibt `[0.0, 180.0, 0.0]`; `WeaponVisualCatalog.Default()` enthält keine eigenen `worldBackpackPos`-Defaults (JSON ist Single Source of Truth).
- **Nachher (geometrisch geprüft via Blender-FBX-Bounds & Render-Check auf `Char_Survivor_Hub.fbx`):**
  - `world Y = 0.855..1.776 m` (`midY = 1.315 m`, im Gleichgewicht mit `melee_fire_axe` `1.326 m` / `melee_baseball_bat` `1.320 m`).
  - Hammerkopf: `1.669..1.776 m` (`+9.6 cm` über Rucksack-Spitze `1.573 m`, `+14.2 cm` über seitlicher Rucksackkante `1.527 m`, `+9.0 cm` über Jacken-Schulteroberkante `1.579 m`, `-4.1 cm` unter Mützenoberkante `1.817 m`, `Y_back = +0.171..+0.373` klar hinter Schulter `+0.108` & Kopf `+0.055`).
  - Griffende: `0.855 m` (`+33.2 cm` über Knie `0.523 m`, ausgewogen nahe Jackensaum `0.917 m` / Feuerwehraxt `0.888 m`).
  - X/Z (`0.006`, `-0.01`): Schaftinnenkante (`~-0.175`) liegt sauber an der rechten Rucksackkante (`-0.173`) an, kein Clipping und kein Schweben.

## Tests & Verifikation

- `Tests.Headless/SledgehammerBackpackMountTests.cs` (in `Tests.Headless/ZSE.Core.Simulation.Tests.csproj` registriert): prüft byte-identische JSON-Parität (`Data` ↔ `Resources/Weapons`), die neuen `worldBackpackPos`/`worldBackpackEuler`-Werte sowie die geometrischen Zielbereiche gegenüber `melee_fire_axe`, `melee_baseball_bat`, Rucksack-Oberkante, Mütze und Hüfte/Knie.
- `Assets/_Project/Tests/EditMode/WeaponPipelineAuditTests.cs`: EditMode-Test `A2_SledgehammerBackpackMount_ClearsPackTopAndMatchesLongMeleeBalance_Issue263` (`#if UNITY_EDITOR`) ergänzt.
- Headless: `dotnet test Tests.Headless\ZSE.Core.Simulation.Tests.csproj` → **524/524 bestanden (0 Fehler, 0 Warnungen)**.
- Byte-Parität: `Data/weapon_visuals.json` == `Resources/Weapons/weapon_visuals.json` (`27593` Bytes, LF).
- Visuelle Prüfung im Unity-Gate (`Hub_Bunker` · `Loadout`) steht über den Coordinator aus.
