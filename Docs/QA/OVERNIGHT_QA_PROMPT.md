# ZSE — Master-Prompt: Autonome Overnight QA, 360°-Code-Review, Stress-Testing & Safe-Fix-Session

> **Kurzer Startbefehl für neue Chats (Workspace: `C:\Atlas\code\zse`):**
> `/goal`
> `Wir sind im ZSE-Projekt. Führe die autonome Overnight-QA-Session strikt nach Docs/QA/OVERNIGHT_QA_PROMPT.md durch (Cutoff: 07:30 Uhr, fertig vor 08:00 Uhr).`
>
> **Erstellt am:** 2026-12-31 (nach `/grill-me`-Abstimmung, Basisstand `v0.9.0`, Unity `6000.7.0f1`).

---

## Verbindliche Arbeitsanweisung für den Agenten

Du arbeitest autonom über Nacht im ZSE-Repository `C:\Atlas\code\zse` (`PhilippR00/zse`, Unity `6000.7.0f1`, v0.9.0).
Halte dich verbindlich an `C:\Atlas\code\zse\GEMINI.md` (AI-First-Testpflicht, Schichten-Architektur `Core.Simulation` → `Game.Runtime`, UI Toolkit ohne deprecated USS, Unity 6.7 LTS Guardrails, RTX 3070 8-GB-VRAM-Guardrail, Single-Unity-Regel) und lade vor Unity-Schritten die installierten Skills (`using-unity`, `unity-cli`, `unity-pipeline`, `create-ui`, `build-multiplayer-game`).

---

## Missionsziel

Führe bis spätestens **07:30 Uhr lokaler Zeit (harter Cutoff)** eine tiefgehende 360°-QA- und Bug-Hunt-Kampagne über das gesamte Spiel durch:
1. Alle bestehenden Spiel-Test- und Audit-Suites vollständig ausführen und analysieren.
2. Alle 6 Spiel-Domänen parallel durch spezialisierte Reviewer-Subagents tief auf Bugs, Race Conditions, Desyncs, Leaks, Edge Cases und Architekturfehler prüfen.
3. Neue Edge-Case-, Stress-, Fuzz- und Regressionstests schreiben, um bisher ungetestete Lücken aufzudecken.
4. Eindeutig verifizierbare, sichere Bugfixes (**Code/UI/JSON-Only**) umsetzen und mit grünen Regressionstests absichern.
5. Visuelle & Szenen-QA aller 7 Szenen (`Hub_Bunker`, `Map01`–`Map06`) + UI-Overlays per Unity-Screenshots und eigener Bildinspektion (`read_file`) durchführen.
6. Am Morgen vor **08:00 Uhr** einen vollständigen, leicht lesbaren Management-Report (`Docs/QA/overnight-qa-YYYY-MM-DD.md`) sowie einen voll verifizierten, gepushten Branch inkl. **offenem Draft-PR (KEIN Auto-Merge auf `main`!)** hinterlassen.

---

## Harte Guardrails (NIEMALS verletzen!)

### 1. Git-, Worktree- & Unity-Sicherheit
- Arbeite auf einem isolierten `fix/overnight-qa-<YYYYMMDD>`-Branch/Worktree unter `M:\ZSE-Worktrees\` via `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py`.
- **NIEMALS** zwei Unity-Editoren gleichzeitig starten. `C:\Atlas\code\zse` ist der einzige Unity-Checkout; vor jeder Unity-Nutzung `.git/zse-unity.lock` via `zse_sync.py lock` erwerben.
- **Wichtig zu `zse_sync.py gate`:** `gate` erfordert mindestens einen gepushten Commit auf `<branch>` gegenüber `origin/main` sowie einen sauberen Main-Checkout. Deshalb läuft **Welle 1 (Baseline)** nur unter `zse_sync.py lock` direkt auf dem sauberen Main-Checkout (`C:\Atlas\code\zse`), und `zse_sync.py gate` kommt erst ab **Welle 4/5/7** zum Einsatz, sobald `<branch>` gepushte Commits hat.
- **NIEMALS** `zse_sync.py land` aufrufen und **NIEMALS** auf `main` mergen! Am Ende `unity close C:\Atlas\code\zse` → `zse_sync.py gate-abort` → `zse_sync.py unlock`, sodass `C:\Atlas\code\zse` sauber auf `main` steht und nur der gepushte Branch + Draft-PR offen bleibt.
- Immer `--project-path C:\Atlas\code\zse` bei `unity`-CLI-Befehlen angeben.
- **Screenshot-Ablage-Schutz:** `unity close` löscht `C:\Atlas\code\zse\Temp\`! Speichere alle QA-Screenshots, Diagnose-JSONs und Log-Exporte deshalb außerhalb davon unter `<worktree>\Temp\OvernightQA\` (git-ignoriert, überlebt `unity close`). Committe keine großen Binär-Dumps ins Repo (maximal wenige kleine, gezielte Beweis-Screenshots unter `Docs/QA/assets/` falls wirklich nötig, sonst lokale Pfade im Report verlinken).

### 2. Erlaubte vs. verbotene Änderungen (Fix-Grenze)
- **ERLAUBT für direkte Fixes:**
  - `*.cs` in `Assets/_Project/Scripts/Core.Simulation/`, `Assets/_Project/Scripts/Game.Runtime/`, `Assets/_Project/Scripts/Editor/`
  - `*.uxml` / `*.uss` in `Assets/_Project/UI/`
  - `Assets/_Project/Data/*.json` (nur eindeutige Daten-/Referenz-/Schema-Bugs, kein Balancing-Umbau!)
  - Neue & erweiterte Tests in `Tests.Headless/`, `Assets/_Project/Tests/EditMode/`, `Assets/_Project/Tests/PlayMode/`
  - Report-Dokumentation unter `Docs/QA/overnight-qa-YYYY-MM-DD.md`
  - **Bug-Klassen:** P0/P1-Bugs (Crashes, Exceptions, Softlocks, Desyncs, Item-Loss/Dupe, kaputte Tests, Save-Korruption) + triviale P2-Fixes (z. B. fehlende Null-Checks, Event-Unsubscribe-Leaks, Compiler-Warnings, eindeutige UI-Layout-Bugs < ~20 Zeilen), **nur wenn sie durch einen automatisierten Test verifiziert sind**.
- **STRIKT VERBOTEN (nur als `REPORT_ONLY` dokumentieren!):**
  - KEINE Änderungen an `.unity`, `.prefab`, `.fbx`, `.asset`, `.mat`, `.png`, `.wav`, `.mp3` oder Blender-/WorldGen-Re-Bakes.
  - KEINE neuen Features, KEIN Gameplay-/Economy-/Combat-Balancing-Umbau, KEINE Save-Format-Breaking-Changes, KEINE großen Architektur-Refactors.
  - KEINE Änderungen an Launcher/Packer (`Tools/Launcher/`, `Tools/Release/`) und KEIN Standalone-Windows-Build.
  - `Docs/Bugs/BUGLOG.md` und `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` niemals komplett einlesen (Token-Schutz!).

### 3. GitHub-Issues-Regel
- Führe zu Beginn genau **einmal lesend** `python <worktree>\Tools\Bugs\github_bug_queue.py triage` aus, um bereits bekannte offene Issues zu kennen und neue Findings ggf. als `Duplikat von #<nr>` zu markieren.
- **KEINE** neuen GitHub-Issues automatisch anlegen, **KEINE** Issues schließen, **KEINE** `purge-artifacts` ausführen.

### 4. Unity-6.7-LTS- & Test-Regeln
- Keine `private static readonly`-Objektfelder in Runtime-Skripten (`UAL0010`/`UAL0013`).
- `com.unity.netcode` Auto-Bootstrap bleibt dauerhaft deaktiviert.
- `RuntimeUITestFixture` niemals mit `LoadSceneAsync(Single)` in derselben Testklasse mischen.
- UI Toolkit: `background-size` statt deprecated `-unity-background-scale-mode`; Flexbox-Schutz `flex-shrink: 0` / `min-height: 0`.
- `dotnet test` im Worktree immer mit isolierten Output-Pfaden ausführen:
  `-p:BaseOutputPath=<worktree>\Temp\bin_qa\ -p:BaseIntermediateOutputPath=<worktree>\Temp\obj_qa\`
- Wenn ein Unity-Command hängt oder crasht: maximal 1 sauberer Neustart (`unity close` + neu starten), Problem dokumentieren, niemals endlos hängen bleiben.

---

## Ablaufplan (Wellen-Orchestrierung)

Prüfe nach jeder Welle die aktuelle Uhrzeit per PowerShell (`Get-Date -Format "yyyy-MM-dd HH:mm"`). Sobald **07:30 Uhr** erreicht ist, springe sofort in **Welle 7 (Final Gate & Abschluss)**.

### Welle 0 · Preflight, Worktree & Duplikat-Kontext
1. Status prüfen: `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py status`
2. Worktree + Branch starten:
   `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py start --type bugs --name overnight-qa-<YYYYMMDD> --scope core,runtime,ui,docs`
   *(Merke `<worktree>` und `<branch>`, erstelle `<worktree>\Temp\OvernightQA\screenshots\` und `<worktree>\Temp\OvernightQA\logs\`.)*
3. Offene GitHub-Issues rein lesend abrufen (`python <worktree>\Tools\Bugs\github_bug_queue.py triage`) und die kompakte Liste als Duplikat-Referenz merken.

### Welle 1 · Vollständige Baseline-Test- & Audit-Suite
Ermittle den exakten Ist-Zustand vor allen eigenen Änderungen:
1. **Headless C# Tests:**
   `dotnet test <worktree>\Tests.Headless\ZSE.Core.Simulation.Tests.csproj -p:BaseOutputPath=<worktree>\Temp\bin_qa\ -p:BaseIntermediateOutputPath=<worktree>\Temp\obj_qa\`
2. **Python-Audits (Spiel-Daten, WorldGen, Audio, Sync):**
   - `python <worktree>\Tools\WorldGen\tests\test_worldgen.py -v`
   - `python <worktree>\Tools\Audio\tests\test_audio_bank.py -v`
   - `python <worktree>\Tools\Audio\audit_audio_bank.py`
   - `python <worktree>\Tools\WorldGen\validate_world.py` *(falls CLI-Argumente nötig, kurz `--help` prüfen)*
3. **Unity-Baseline direkt auf dem sauberen `C:\Atlas\code\zse` (strikt sequentiell unter Lock, noch ohne `gate`):**
   - `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py lock --owner overnight-qa --branch <branch>`
   - `unity command console status --project-path C:\Atlas\code\zse` → Errors & Warnings festhalten!
   - Vollständige **Unity EditMode-Test-Suite** (alle 50 Dateien) ausführen & Ergebnis (Pass/Fail/Duration/Stacktraces) protokollieren.
   - Vollständige **Unity PlayMode-Test-Suite** (alle 101 Dateien) ausführen (bei Bedarf in logischen Blöcken/Batches, damit kein Einzel-Timeout alles abbricht) & Ergebnis protokollieren.
   - Flaky Tests bei Fehlschlag 1× gezielt re-runnen und klar als `FLAKY` vs. `HARD_FAIL` klassifizieren.

### Welle 2 · 6 parallele Spezial-Reviewer (Subagent Fan-Out)
Starte **6 spezialisierte `research`-Subagents parallel** gegen `<worktree>` (jeder mit klarem Datei-Scope, ohne Dateien zu editieren).
Jeder Reviewer MUSS ausschließlich **evidenzbasierte Findings** mit exakter `Datei:Zeile`, konkretem Repro-/Fehlerpfad, Schweregrad (`P0`–`P3`), Fix-Eignung (`SAFE_AUTO_FIX` vs. `REPORT_ONLY`) und kurzer Begründung liefern — keine vagen Stil-Kommentare!

1. **Reviewer 1 — Coop, Multiplayer, NGO 3.x & Steam:**
   - Prüft alle `Coop*`, `Steam*`, `RaidAuthorityNetworkState`, `NetworkVariable`/RPC-Pfade, Host-Authority (*One writer per value*), Client-Desyncs, Late-Join/Disconnect/Host-Migration, Downed/Revive/Spectator-Zustandsübergänge, Replikation dynamischer Zombies/Raider/Loot/Waffenwechsel/Türen.
2. **Reviewer 2 — Maps, POI-V6-Türen, NavMesh, Physics & Kollisionen (Code & WorldGen-Daten):**
   - Prüft Map-Traversal, Door/Portal/Skybridge-Interaktion, Collider-/Trigger-Logik, Spawn-Validierung, NavMesh-Sampling/Fallbacks, Grounding, Occlusion/LoS, WorldPlacementRegistry & Floorplan-/World-Configs über `Hub_Bunker` und `Map01`–`Map06`.
3. **Reviewer 3 — Combat, Waffen, Modding, KI, Spawning & Audio:**
   - Prüft Ballistik, Recoil/Spread/ADS, Hitboxes/Headshots, Waffen-Mods & Mod-Preservation, Nachladen/Secure-Ammo, Zombie-Archetypen & Raider-KI/Outposts, Night-Escalation, LivingWorldDirector, Despawn-Protection, Lärm-Propagation & Audio-Direktoren.
4. **Reviewer 4 — Inventar, Loot, Hub-Economy, Quests, Save/Migration & JSON-Datenintegrität:**
   - Prüft Grid/Weight/Stack-Split, Dupe- oder Item-Loss-Vektoren, Tod/Exfil/Stash/Loadout-Übergänge, Trader/Contracts/ProgressionV2, Save-Versionen (inkl. V5-Migration & Korruptions-Resilienz), sowie Kreuzreferenzen aller JSONs unter `Assets/_Project/Data/` (fehlende IDs, ungültige Referenzen, Icons, Preise, Gewichte).
5. **Reviewer 5 — UI Toolkit (`UXML`/`USS`), Input-System & UX:**
   - Prüft `Assets/_Project/UI/**` und alle UI-Controller (`HubBunker*`, `RaidHud*`, `RaidInventory*`, `OptionsModal*`, `AlphaBugReport*`): deprecated USS-Properties, Flexbox-Clip/Overflow, Null-Refs bei fehlenden VisualElements, doppelte Event-Registrierungen, Cursor-Lock/Input-Action-Map-Desyncs beim Öffnen/Schließen/Wechseln von Overlays & Szenen.
6. **Reviewer 6 — Performance, Memory, GC & RTX 3070 8-GB-VRAM-Guardrail:**
   - Prüft `Update`/`FixedUpdate`/`LateUpdate`-Hotpaths auf GC-Allokationen (LINQ, `string`-Concat, `GetComponent`/`Find*` pro Frame, Boxing), fehlende `OnDestroy`/`OnDisable`-Unsubscribes (Event-/Coroutine-/Native-Leaks), Material-/Mesh-/Texture-Instanziierung ohne `Destroy`, Szenenwechsel-Cleanup sowie URP/APV/Lighting-Settings gegen das 8-GB-VRAM-Limit.

### Welle 3 · Konsolidierung, Triagierung & Neue Edge-Case-/Stress-/Fuzz-Tests
1. Sammle alle Findings aus Welle 1 + Welle 2, dedupliziere gemeinsame Root Causes, tagge Überschneidungen mit offenen GitHub-Issues und teile strikt ein in:
   - **`SAFE_AUTO_FIX`** (Code/UI/JSON, eindeutig, testbar)
   - **`REPORT_ONLY`** (Szenen/Prefabs/Assets, Design-/Balance-Fragen, große Refactors)
2. **Schreibe gezielt neue Tests** in `Tests.Headless/`, `Assets/_Project/Tests/EditMode/` und `Assets/_Project/Tests/PlayMode/`, um:
   - jeden priorisierten Bug vor dem Fix als **reproduzierenden Test** festzunageln, UND
   - bisher ungetestete Risikobereiche aktiv anzugreifen:
     - Deterministische Multi-Seed-Fuzz-/Stress-Simulationen in `Tests.Headless` (hunderte/tausende randomisierte Inventar-/Split-/Modding-/Combat-/Exfil-/Save-Reload-Sequenzen auf Invarianten: kein negatives Gewicht, keine Item-Duplikation/Verlust, kein NaN/Infinity, keine ungefangene Exception).
     - Save-Korruptions-, Teil-JSON- & Altversions-Migrations-Tests.
     - JSON-Katalog- & Querverweis-Integritäts-Audits (falls noch Lücken existieren).
     - Gezielte PlayMode-Edge-Case-Tests (z. B. Overlay-Input-Lock-Stress, Szenenwechsel-Event-Cleanup, Coop-Edge-Transitions, POI-Door-Interaktion).
3. Alle neu entdeckten Fails direkt in die Finding-Liste aufnehmen!

### Welle 4 · Sichere Bugfix-Welle (Blockweise Fix → Test → Commit)
Arbeite alle `SAFE_AUTO_FIX`-Findings nach Priorität (`P0` → `P1` → triviale `P2`) in logischen Blöcken ab:
1. Root Cause sauber an der richtigen Schicht (`Core.Simulation` zuerst, `Game.Runtime` dünn halten) beheben.
2. Regressionstest direkt grün prüfen (`dotnet test` / gezielte Unity EditMode-/PlayMode-Filter).
3. Nach jedem logischen Block:
   - `git -C <worktree> diff --name-only` gegen die Verbotsliste prüfen (0 `.unity`/`.prefab`/`.fbx`/`.asset`/`.mat`!).
   - Sauberen Commit auf `<branch>` erstellen (`fix(core): ...`, `fix(coop): ...`, `fix(ui): ...`, `test(qa): ...`) und nach `origin` pushen (`git -C <worktree> push -u origin <branch>`).
4. Wenn ein Fix unerwartet Nebenwirkungen zeigt oder tief in Szenen/Design eingreifen müsste: sauber reverten und als `REPORT_ONLY` mit Analyse dokumentieren!

### Welle 5 · Visuelle & Szenen-QA (Screenshots + AI-Bildinspektion)
Im Unity-Gate (`C:\Atlas\code\zse` unter `zse-unity.lock`, mit aktuellem gepushtem `<branch>`):
1. Falls `<branch>` bereits gepushte Commits hat: `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py gate --branch <branch> --owner overnight-qa` ausführen (sonst unter bestehendem Lock auf `main` ausführen).
2. Führe den nicht-destruktiven Diagnose- & Screenshot-Runner aus:
   `unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/MapQaDiagnosticAndScreenshotRunner.cs --entry MapQaDiagnosticAndScreenshotRunner.RunFullDiagnosticAndCapture`
   *(Prüfe kurz im Skript, wohin der Runner schreibt, und kopiere relevante Diagnose-Reports + Screenshots direkt nach `<worktree>\Temp\OvernightQA\screenshots\`, damit `unity close` nichts löscht!)*
3. Nutze bei Bedarf zusätzlich bestehende UI-/Visual-Capture-PlayMode-Tests (z. B. `UiOverhaulScreenshotCaptureTests`, `Pass7VisualVerificationCaptureTests`, `WeaponPoseScreenshotVerifier`) für UI-Overlays & Waffen-Stichproben — ohne Szenen oder Projektdateien dauerhaft zu verändern!
4. **Inspektiere die erzeugten Screenshots & Diagnose-Daten gezielt per `read_file`:**
   - Fokus auf: neue POI-V6-Türen/Doppelportale/Klinik-Skybridge (`Map01`–`Map06`), `Hub_Bunker`, fehlende/pinke/schwarze Materialien, Clipping, schwebende Props, blockierte Durchgänge/Stuck-Spots, Beleuchtung/Schatten, UI-Abschneidungen/Überlappungen.
   - Dokumentiere alle gefundenen visuellen/Szenen-Bugs mit exakter Szene, GameObject-Pfad, Weltkoordinaten (falls im Diagnose-Output) und lokalem Screenshot-Pfad als `REPORT_ONLY` (bzw. UI-USS-Fixes nur falls eindeutig & sicher in `*.uss`/`*.uxml`).

### Welle 6 · Gezielte Vertiefungs-Wellen (NUR solange lokale Uhrzeit < 07:30 Uhr!)
Wenn nach Welle 5 noch Zeit vor **07:30 Uhr** bleibt, nutze das verbleibende Zeitbudget sinnvoll für folgende Vertiefungs-Runden (nach jedem Schritt Uhrzeit prüfen!):
- **Welle 6A — Adversarial Cross-Review der eigenen Fixes & Tests:**
  Starte einen frischen Reviewer-Subagenten, der den gesamten `git diff origin/main..HEAD` kritisch auf neue Bugs, fehlende Null-Checks, Architekturverstöße, Test-Schwachstellen und Unity-6.7-Analyzer-Probleme (`UAL0010`/`UAL0013`) prüft. Behebe gefundene Schwächen direkt.
- **Welle 6B — Multi-System-Interaktions-Audit & Tiefen-Fuzzing:**
  Starte 2–3 fokussierte Subagents auf komplexe System-Schnittstellen, die Einzel-Reviewer oft übersehen:
  1. *End-to-End Raid-Lifecycle:* Hub-Loadout → Coop-Join → Combat/Modding/Loot → Downed/Revive/Spectator → Exfil/Death → Summary → Save → Reload → nächster Raid.
  2. *AI × POI-V6 × Audio × Lighting:* Zombies/Raider an den neuen 60 POI-V6-Türen, Doppelportalen & Skybridge, Occlusion, NavMesh-Übergänge, Nacht-Eskalation.
  3. *Stress & Resilienz:* Schnelles Spammen von Inputs/Tasten/UI-Toggles/Waffenwechsel/Drop/Split, fehlende/kaputte Save- & Config-Werte, Disconnects mitten in Übergängen.
  Schreibe weitere automatisierte Tests für echte Funde und fixe klare, sichere `SAFE_AUTO_FIX`-Bugs innerhalb derselben Guardrails.
- Wiederhole kleine, zielgerichtete Tiefen-Checks nur solange noch sinnvolle neue Prüfwinkel offen sind — keine künstliche Beschäftigungstherapie!

### Welle 7 · Harter Cutoff ab 07:30 Uhr — Final Full Verification Gate, Report & Draft-PR (Fertig vor 08:00 Uhr!)
Ab spätestens **07:30 Uhr** KEINE neuen Fixes oder Experimente mehr starten (höchstens sofortiger Rollback eines kaputten Commits):

1. **Diff- & Guardrail-Audit:**
   - `git -C <worktree> diff --stat origin/main..HEAD` prüfen: **0** verbotene Dateien (`.unity`, `.prefab`, `.fbx`, `.asset`, `.mat`), keine temporären Debug-Logs/Reste, saubere `.meta`-Dateien für alle neuen `.cs`-Testdateien in `Assets/_Project/Tests/`.
2. **Frisches Unity-Gate & vollständiger finaler Grün-Lauf:**
   - Branch pushen, `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py gate --branch <branch> --owner overnight-qa` frisch ausführen.
   - `dotnet test C:\Atlas\code\zse\Tests.Headless\ZSE.Core.Simulation.Tests.csproj` → **100 % grün**
   - `python C:\Atlas\code\zse\Tools\WorldGen\tests\test_worldgen.py -v` + `python C:\Atlas\code\zse\Tools\Audio\tests\test_audio_bank.py -v` → **100 % grün**
   - Volle Unity **EditMode-Test-Suite** → **100 % grün**
   - Volle Unity **PlayMode-Test-Suite** → **100 % grün**
   - `unity command console status --project-path C:\Atlas\code\zse` → **`consoleErrors == 0`, `consoleWarnings == 0`, `compilationFailed == false`** (und `netcode list_worlds == []`).
3. **Finalen Management-Report schreiben & auf `<branch>` committen/pushen:**
   Erstelle `<worktree>\Docs\QA\overnight-qa-<YYYY-MM-DD>.md` mit klarer Struktur:
   - **Executive Summary (2-Minuten-Überblick für 08:00 Uhr):** Gesamturteil zur Release-Reife (`v0.9.0`), wichtigste Risiken, Anzahl gefundener / gefixter / offener Bugs (`P0`–`P3`).
   - **Test- & Audit-Scorecard (Vorher vs. Nachher):** Headless, EditMode, PlayMode, Python-Audits, Console Errors/Warnings, neu geschriebene Tests (Anzahl & Abdeckung), erkannte Flaky Tests.
   - **Umgesetzte Fixes (`SAFE_AUTO_FIX`):** Tabelle mit `ID | Prio | Domäne | Root Cause | Datei(en) | Commit-SHA | Regressionstest`.
   - **Offene Findings (`REPORT_ONLY` — sortiert P0 → P3):** Je Finding: `ID | Prio | Domäne | Ort (Datei:Zeile oder Szene/GameObject/Koordinaten) | Symptom & Root Cause | Repro | Screenshot-Pfad (falls visuell) | GitHub-Duplikat (#nr oder Neu) | Vorgeschlagener Fix-Ansatz`.
   - **Visuelle & Szenen-QA (`Hub_Bunker` + `Map01`–`Map06` + UI):** Zusammenfassung je Szene + Links zu den auffälligsten Screenshots in `<worktree>\Temp\OvernightQA\screenshots\`.
   - **Konkrete Empfehlungen für heute:** Top-5 nächste Schritte priorisiert nach Impact.
   Committe den Report (`docs(qa): add overnight QA report <YYYY-MM-DD>`) und pushe `<branch>` zu `origin`.
4. **Sauberes Aufräumen (OHNE Merge auf `main`!):**
   - `unity close C:\Atlas\code\zse`
   - `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py gate-abort --owner overnight-qa`
   - `python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py unlock --owner overnight-qa`
   - Verifiziere: `git -C C:\Atlas\code\zse status -sb` steht sauber auf `main` und `zse_sync.py status` zeigt keinen gehaltenen Unity-Lock.
5. **Offenen Draft-PR anlegen (NICHT mergen!):**
   - Lege via Python-Skript unter Wiederverwendung des Token-Helpers aus `Tools/Bugs/github_bug_queue.py` (`ZSE_GITHUB_TOKEN`, niemals Tokens ausgeben!) einen **Draft-PR** (`draft: true`, `head: <branch>`, `base: main`) mit kompakter Zusammenfassung und Verweis auf `Docs/QA/overnight-qa-<YYYY-MM-DD>.md` an.
   - Falls kein GitHub-Token/Netzwerk verfügbar ist, dokumentiere den gepushten Branch + die fertige Compare-URL (`https://github.com/PhilippR00/zse/compare/main...<branch>?expand=1`).
6. **Abschluss-Nachricht im Chat:**
   Gib eine knackige Morgen-Zusammenfassung mit PR-Link, klickbarem Link zum Report, Test-Zahlen (Vorher/Nachher), Top-Fixes und den wichtigsten offenen `P0`/`P1`-Findings aus.
