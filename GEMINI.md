# ZSE — Zombie Survival Extraction (Agent Rules)

Verbindliche Arbeitsregeln für alle künftigen Sessions im Repository `C:\Atlas\code\zse`.
Spielkonzept & Art-Bible: `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md`.

## 1. AI-First & Harte Test-Pflicht
- **100 % AI-geführte Entwicklung:** Philipp prüft Code nicht manuell. Verlässlichkeit entsteht ausschließlich durch automatisierte Tests, klare Architektur und saubere Verifikation.
- **Keine neue Spiellogik ohne grüne Tests:**
  - Reine Simulations- und Regellogik (`ZSE.Core.Simulation`) wird immer über `dotnet test Tests.Headless/ZSE.Core.Simulation.Tests.csproj` **und** Unity-EditMode-Tests abgesichert.
  - Laufzeit-, Szenen-, Netcode- und UI-Toolkit-Integrationen werden über Unity-PlayMode-Tests (inkl. `com.unity.ui.test-framework` für UI) verifiziert.
- **0 Errors / 0 Warnings:** Eigener Code muss komplett fehler- und warnungsfrei kompilieren (`unity command console status` → `consoleErrors == 0`, `compilationFailed == false`).

## 2. Text-First- & Schichten-Architektur
- **`Assets/_Project/Scripts/Core.Simulation/` (`ZSE.Core.Simulation.asmdef`, `noEngineReferences: true`):**
  - Reines, deterministisches C# ohne `UnityEngine`-/`MonoBehaviour`-Abhängigkeiten.
  - Enthält Spielregeln, Zustandsmaschinen, Infektion, Schaden, Lärm, Inventar-Grid, Raid-/Exfil-Logik.
  - Muss jederzeit headless in Millisekunden über `dotnet test` laufen.
- **`Assets/_Project/Scripts/Game.Runtime/` (`ZSE.Game.Runtime.asmdef`):**
  - Dünne Unity-/Input-System-/Cinemachine-/NGO-/UI-Toolkit-Schicht. Keine doppelte Spiellogik!
- **`Assets/_Project/UI/`:** UI ausschließlich in **UI Toolkit** (`UXML` + `USS` + `PanelRenderer`, niemals `OnGUI`). Farben/Abstände als USS Custom Properties.
- **`Assets/_Project/Data/`:** Konfigurations- und Balancing-Daten textbasiert als **JSON** (minimale versteckte Inspector-Magie).
- **`Assets/_Project/Tests/EditMode/` & `Assets/_Project/Tests/PlayMode/`:** Getrennte Test-Assemblies (`UNITY_INCLUDE_TESTS`).

## 3. Mini-Feature-Zyklus (Verbindlicher Ablauf pro Feature)
1. **Bauen:** Erst `Core.Simulation` + Unit-Tests, dann dünne `Game.Runtime`-Anbindung + Szene/UI/Netcode.
2. **Automatisch prüfen:** `dotnet test`, Unity-EditMode/PlayMode-Tests, `unity command console status` und bei sichtbaren Änderungen Game-View-Screenshot über die Unity-CLI/Pipeline (`com.unity.pipeline`).
3. **Qualitäts- & Architektur-Gegencheck:** Eigenen Diff/Code auf 0 Errors, 0 Warnings, keine doppelte Logik, saubere `.meta`-Dateien und keine temporären Debug-Reste prüfen.
4. **Sauberer Git-Commit:** Jedes abgeschlossene, grüne Mini-Feature mit klarer Commit-Nachricht sichern (`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `obj/`, `bin/` niemals committen).

## 4. Technik-Guardrails (Unity 6.7 LTS & Hardware)
- **Engine-Pin:** Stabil auf **Unity 6.7 LTS (`6000.7.0f1`)** mit URP 3D bleiben — kein verfrühter Wechsel auf Unity 7.
- **Hardware-Guardrail (RTX 3070 · 8 GB VRAM):** URP **Forward+** + **Adaptive Probe Volumes (APV)** als Standard; kein blindes SCGI aktivieren (erst nach VRAM-Benchmark in Stufe 2).
- **Multiplayer (NGO Listen-Server / P2P-Host, 2–4 Freunde):** Host ist einzige Authority (*One writer per value*); Clients senden Inputs/Requests. Bei NGO 3.x bleibt `com.unity.netcode` Auto-Bootstrap dauerhaft **deaktiviert**, um Port-7979-Konflikte mit Multiplayer Play Mode (MPPM) auszuschließen.
- **Unity-Skills & CLI:** Vor Unity-Schritten die installierten Skills (`using-unity`, `unity-cli`, `unity-pipeline`, `create-ui`, `build-multiplayer-game`, `unity-package-management`) nutzen; `Packages/manifest.json` nie blind von Hand editieren; immer `--project-path C:\Atlas\code\zse` übergeben.

## 5. Single-Owner-Regel für Blender- & Unity-Builder (Anti-Regressions-Schutz)
- **Strikte 1:1-Eigentümerschaft:** Jede aktive `.fbx`-Datei unter `Assets/_Project/Art/Models/` darf von **genau einem** aktiven Blender-Skript unter `Tools/Blender/` erzeugt werden.
- **Pflicht zur sofortigen Entfernung abgelöster Generatoren:** Sobald ein neuer Builder (z. B. v3-Vegetation, v3-Gebäude, v3-Fahrzeuge, v3-Streetscape) ein bestehendes Asset ablöst, müssen der alte Builder bzw. die abgelösten Generator-Funktionen **im selben Commit** aus `Tools/Blender/` und `Tools/UnityBuilders/` entfernt werden (Git-History bewahrt den Altstand — niemals tote, auskommentierte oder per CLI-Flag „geschützte“ Legacy-Generatoren im Hauptordner belassen).
- **Saubere Trennung von Helpern & Buildern:** Gemeinsame Blender-Hilfsfunktionen liegen ausschließlich im exportfreien Modul `Tools/Blender/blender_common.py`; kein FBX-Builder importiert einen anderen FBX-Builder.
- **Automatisierte Erzwingung:** `python Tools/WorldGen/tests/test_worldgen.py -v` (`test_blender_builders_have_single_fbx_owner`) und `MapRealismAuditTests` schlagen sofort fehl, sobald zwei aktive Builder denselben FBX-Dateinamen ausgeben oder ein abgelöster Legacy-Builder/-Export wieder auftaucht.

## 6. GitHub Alpha-Bug-Queue & Paralleler Worktree-Workflow
- **Wiederverwendbarer Master-Prompt:** Sobald Philipp auf offene GitHub-Issues / den Bugfix-Prompt verweist, strikt nach `Docs/Bugs/GITHUB_BUGFIX_PROMPT.md` arbeiten.
- **Token-effiziente CLI:** Ausschließlich `python Tools/Bugs/github_bug_queue.py` (`triage`, `show`, `close`, `purge-artifacts`, `status --clean-temp`) nutzen — am Ende müssen alle behobenen Issues geschlossen **und** ihre Artefakte auf dem Branch `alpha-bug-reports` bereinigt sein.
- **Parallele Chats (`/zse-bugs` + `/zse-feature`):** Pro Chat eigener Git-Worktree unter `M:\ZSE-Worktrees\` (`fix/*` bzw. `feat/*`) via `python Tools/Workflow/zse_sync.py` (`start`, `status`, `overlap`, `lock`, `gate`, `gate-abort`, `land`, `cleanup`). **Niemals zwei Unity-Editoren gleichzeitig starten** — `C:\Atlas\code\zse` bleibt der einzige Unity-/Release-Checkout unter dem geteilten Mutex `.git/zse-unity.lock` (nicht in `Temp/`). Landen erfolgt über GitHub-PR (`land --mode pr`) nach Zero-Drift-Prüfung; Bugfix-Pässe schreiben konfliktfrei nach `Docs/Bugs/passes/YYYY-MM-DD-<slug>.md` statt parallel in `Docs/Bugs/BUGLOG.md`.

## 7. Einheitlicher Nano-Banana-UI-Icon-Standard (Verbindlich für alle Items, Waffen, Mods & Munition)
- **Kein Stil-Mix, keine Platzhalter, keine schlichten 3D-Renders:** Jedes neue Item im Spiel — egal ob **Waffe (Nahkampf/Schusswaffe), Waffen-Mod, Munition, Medizin, Proviant oder Loot** — erhält **im selben Feature-Commit** ein eigenes **fotorealistisches 512×512 Nano-Banana-Studio-Icon** (`image-generator`), das exakt zum bestehenden dunklen ZSE-Slate-Studio-Stil passt (`#141b22`–`#1f2a35` Radial-Vignette, neutrales Softbox-Licht, diagonale/3/4-bildfüllende Perspektive, 0 Text/Rahmen/Wasserzeichen).
- **Ablage & Parität:** Jedes Icon (`T_UI_Icon_<Name>.png`) wird byte-identisch in `Assets/_Project/Art/UI/` **und** `Assets/_Project/Resources/UI/Icons/` abgelegt, eindeutig in `ItemIconLookup.GetIconResourceName()` gemappt (niemals als Cross-Item-Fallback in Hub-/Raid-Controllern) und automatisch durch `ItemIconCoverageAuditTests` (EditMode) auf 1:1-Eindeutigkeit geprüft.
- **Überschreibschutz:** `Tools/Blender/weapon_v2_preview.py --mode icons` darf bestehende Nano-Banana-Icons niemals ohne explizites `--force-overwrite` ersetzen.
