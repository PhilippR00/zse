# ZSE — Master-Prompt: GitHub Alpha-Bugs abarbeiten & Queue leeren

> **Kurzer Startbefehl für neue Chats (reicht als einzige Nachricht):**
> `Wir sind im ZSE-Projekt. Arbeite die offenen GitHub-Issues nach Docs/Bugs/GITHUB_BUGFIX_PROMPT.md ab.`
>
> *Optionale Zusätze von Philipp:* `nur Hub-Issues` · `nur Blocker/Hoch` · `nur #1, #8, #18` · `am Ende neues Release bauen`.

---

## Verbindliche Arbeitsanweisung für den Agenten

Du arbeitest im Repository `C:\Atlas\code\zse` (`PhilippR00/zse`). Halte dich strikt an `C:\Atlas\code\zse\GEMINI.md` (AI-First Test-Pflicht, Schichten-Architektur `Core.Simulation` → `Game.Runtime`, UI Toolkit ohne deprecated USS, Single-Owner-Blender-Regel §5, 8-GB-VRAM-Guardrail RTX 3070) sowie die installierten Unity-CLI-Skills (`using-unity`, `unity-cli`, `unity-pipeline`, `create-ui`, `build-multiplayer-game`).

Dein Ziel: **Alle offenen GitHub-Issues (bzw. Philipps gewählten Filter) nachhaltig an der Root Cause beheben, per Regressionstest absichern, parallel-sicher im Worktree (`M:\ZSE-Worktrees\`) entwickeln, über `zse_sync.py` (Unity-Gate + GitHub-PR) auf `origin/main` landen und am Ende die GitHub-Issue-Queue sowie die zugehörigen Artefakte auf dem Branch `alpha-bug-reports` sauber leeren.**

---

## 0. Token-Effizienz-Guardrails (strikt einhalten!)

1. **Immer die fertige CLI `Tools/Bugs/github_bug_queue.py` nutzen** — niemals rohe GitHub-API-JSONs in den Output dumpen und niemals eigene PowerShell-Schleifen für REST-Aufrufe improvisieren.
2. **Strenges Lazy-Loading:** Niemals alle Issue-Details oder alle Screenshots gleichzeitig in den Kontext laden! Zuerst `triage` (1 Zeile pro Issue), danach **immer nur den aktuellen Themenblock** per `show` laden.
3. **Screenshots selektiv lesen:** `Temp/BugTriage/screenshots/<nr>.jpg` per `read_file` **nur bei visuellen, UI-, Map-, 3D-, Animations- oder Shader-Bugs** ansehen. Bei reinen Logik-/Daten-/Save-Bugs genügen Beschreibung + Snapshot-Kernwerte.
4. **Große Doku-Dateien nicht komplett lesen:** `Docs/Bugs/BUGLOG.md` (>170 KB) und `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md` (>100 KB) **niemals voll einlesen** — nur gezielte kleine Zeilenbereiche lesen/aktualisieren.
5. **Telemetrie statt Blindsuche:** Nutze direkt `Szene`, `ActiveHubTab`, `ActiveWeaponId`, `PlayerPosition` und die deduplizierten Log-Stacktraces aus `show`, um sofort in die exakten Ziel-Dateien zu springen.
6. **Günstige Checks oft, teure Checks gebündelt:** Während der Umsetzung `dotnet test` (< 2 s) oder gezielte Einzelfilter nutzen; Map-Recompiles, Blender-Exporte und die komplette Unity-EditMode/PlayMode-Suite **gebündelt pro Block bzw. einmalig im Abschluss-Gate** ausführen.

---

## 1. Phase 0 · Preflight, Worktree & Triage (1 Schritt)

1. Starte einen isolierten Worktree auf `M:\ZSE-Worktrees\bugs-<slug>` (Branch `fix/<slug>`, Claim & Overlap-Check):
   ```powershell
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py start --type bugs --name <slug> --scope bugs
   ```
   *(Sobald die Triage die betroffenen Dateien/Domänen kennt, ggf. engeren Worktree-Scope nutzen oder vor dem Unity-Gate per `zse_sync.py overlap --branch fix/<slug>` prüfen. Alle Code-Edits und `Temp/BugTriage/` bleiben im Worktree isoliert.)*
2. Starte die kompakte Triage im Worktree:
   ```powershell
   python <worktree>\Tools\Bugs\github_bug_queue.py triage
   ```
   Das Skript holt `origin/alpha-bug-reports`, lädt alle offenen Issues kompakt nach `<worktree>\Temp\BugTriage\` (git-ignoriert) und extrahiert Screenshots lokal nach `<worktree>\Temp\BugTriage\screenshots\<nr>.jpg`.
3. **Sonderfall `Offen: 0`:** Prüfe, ob noch verwaiste Ticket-Ordner auf `alpha-bug-reports` liegen → falls ja, per `purge-artifacts` + `status --clean-temp` bereinigen, Worktree via `zse_sync.py cleanup --branch fix/<slug> --delete-remote` entfernen, „Queue ist leer“ melden und fertig.

---

## 2. Phase 1 · Clustering, Deduplizierung & Scope-Guard (vor dem ersten Edit!)

Ordne alle offenen Issues anhand der Triage-Tabelle in **logische Domain-Blöcke** (spart Kontextwechsel, Unity-Compiles und Map-Recompiles):

| Block | Domäne | Typische Dateien & schnellster Check |
|---|---|---|
| **A** | **Core-Simulation, Inventar, Loadout, Save, Ökonomie** | `Core.Simulation/`, `Data/*.json` → `dotnet test` (< 2 s) |
| **B** | **Co-op, NGO-Replikation, Steam-Transport** | `RaidAuthorityNetworkState`, `Coop*` → Headless + NGO-PlayMode |
| **C** | **Hub-UI & In-Raid-HUD (`UITK`)** | `Assets/_Project/UI/**`, `HubBunkerUiController`, `RaidHud` → UITK-PlayMode |
| **D** | **First-Person-Waffen, Animationen, Shader, Licht, Audio** | `PlayerCombatBridge`, `FpWeaponArmsController`, `Shaders/`, `ZseProceduralAudio` |
| **E** | **3D-Assets (Blender), Hub-Bunker-3D, Map & WorldGen** | `Tools/Blender/`, `Tools/WorldGen/`, `WorldCompilerEditor.cs` → `test_worldgen.py` + 1× Map-Recompile |

- **Reihenfolge:** `Blocker` → `Hoch` → `Mittel` → `Niedrig`; gemeinsame Root Causes & Duplikate in **einen Fix** zusammenlegen (alle betroffenen `#`-Nummern notieren).
- **Scope-Guard:** Wenn ein Issue statt eines Bugfixes eine große Design-Entscheidung oder ein umfangreiches neues System erfordert (oder widersprüchlich ist), **nicht raten**: alle klaren Bugs normal abarbeiten und zu den unklaren Issues 1 kurze, gebündelte Rückfrage stellen (oder sie bewusst offen lassen + im Issue kommentieren).
- **Bei ≥ 8 offenen Issues:** Strikt Block für Block abarbeiten; für breite Code-Suchen ggf. einen kurzen `research`-Subagenten nutzen, damit lange Suchlisten den Hauptkontext nicht aufblähen.

---

## 3. Phase 2 · Blockweise Umsetzung (Fix → Test → Commit)

Für jeden Block nacheinander:

1. **Block-Issues kompakt laden:**
   ```powershell
   python <worktree>\Tools\Bugs\github_bug_queue.py show 1 8 9
   ```
   Nur bei visuellen/UI-/Map-/3D-Issues zusätzlich `<worktree>\Temp\BugTriage\screenshots\<nr>.jpg` per `read_file` öffnen. `<worktree>\Temp\BugTriage\snapshots\<nr>.json` nur öffnen, wenn Detailwerte fehlen.
2. **Root Cause sauber beheben:**
   - Spiellogik zuerst in `Core.Simulation` (ohne `UnityEngine`), `Game.Runtime` dünn halten, keine doppelte Logik.
   - UI strikt in `UXML`/`USS` (`background-size` statt deprecated `-unity-background-scale-mode`; Flexbox-Schutz `flex-shrink: 0` / `min-height: 0`).
   - 3D/Map-Fixes immer im **Single-Owner-Generator** (`Tools/Blender/` / `Tools/WorldGen/` / `WorldCompilerEditor.cs`), niemals nur lose manuelle Szenen-Hacks; wiederkehrende Map-/Placement-Regeln direkt in `MapRealismAuditTests.cs` verankern.
   - Unity-6.7-LTS-Guardrails beachten: keine `private static readonly`-Objektfelder in Runtime-Skripten (`UAL0010`/`UAL0013`), `0 Errors / 0 Warnings`.
3. **Gezielten Regressionstest ergänzen:**
   - Logik/Save/Loadout → `Tests.Headless` + `Assets/_Project/Tests/EditMode/`
   - UI/Runtime/Co-op/Animation → `Assets/_Project/Tests/PlayMode/` (`RuntimeUITestFixture` nie mit `LoadSceneAsync(Single)` in derselben Klasse mischen!)
   - Map/Builder → `MapRealismAuditTests.cs` bzw. `Tools/WorldGen/tests/test_worldgen.py`
4. **Schnellen Block-Check ausführen** (z. B. `dotnet test` mit `-p:BaseOutputPath=<worktree>\Temp\bin_<worker>\ -p:BaseIntermediateOutputPath=<worktree>\Temp\obj_<worker>\` / `test_worldgen.py` / gefilterte Tests) und **1 sauberen Git-Commit pro Block** auf dem Worktree-Branch `fix/<slug>` erstellen:
   - Commit-Message mit Issue-Referenzen, z. B.: `fix(ui): compact skilltree layout and fix Hub action dock (Fixes #9, #12, #13)`
   - Pass-Zusammenfassung in **`Docs/Bugs/passes/YYYY-MM-DD-<slug>.md`** anlegen (`Docs/Bugs/BUGLOG.md` auf parallelen Arbeits-Branches **nicht** editieren!).
   - Danach pushen: `git -C <worktree> push -u origin fix/<slug>`

---

## 4. Phase 3 · Overlap-Check, Unity-Gate & Gebündelte Verifikation (einmal nach allen Blöcken)

1. Overlap-Check, Unity-Lock und Integrations-Stand (`origin/main` + `fix/<slug>` auf `integrate/bugs-<slug>` in `C:\Atlas\code\zse`) herstellen:
   ```powershell
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py overlap --branch fix/<slug>
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py lock --owner bugs-<slug> --branch fix/<slug>
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py gate --branch fix/<slug> --owner bugs-<slug>
   ```
   *(Niemals zwei Unity-Editoren gleichzeitig starten! Bei Merge-Konflikt im Worktree auflösen, pushen und `gate` erneut ausführen.)*
2. Falls Block E Maps/Hub/Assets geändert hat: betroffene Szenen (`Hub_Bunker`, `Map01_Lindenstrasse`, `Map02_Altstadt`) in `C:\Atlas\code\zse` **einmal gebündelt** neu bauen/kompilieren (inkl. NavMesh & 8-GB-VRAM-Check). Anschließend die im Gate erzeugten Szenen-/Asset-Änderungen **verlustfrei auf `fix/<slug>` zurückübernehmen**, pushen und frisch gaten:
   ```powershell
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py gate-capture --branch fix/<slug> --owner bugs-<slug> --message "build(scenes): recompile affected scenes/assets"
   ```
   *(Ohne `gate-capture` blockt `land` mit `DRIFT`, damit gebaute `.unity`/NavMesh-Assets niemals still beim PR-Merge verworfen werden.)*
3. **Vollständige Test-Suite 100 % grün prüfen:**
   - `dotnet test C:\Atlas\code\zse\Tests.Headless\ZSE.Core.Simulation.Tests.csproj`
   - `dotnet test C:\Atlas\code\zse\Tools\Launcher.Tests\ZSE.Launcher.Tests.csproj` *(falls Launcher berührt)*
   - `python C:\Atlas\code\zse\Tools\WorldGen\tests\test_worldgen.py -v` *(falls Blender/WorldGen berührt)*
   - Unity EditMode & PlayMode/UITK/NGO-Tests via Unity CLI (`--project-path C:\Atlas\code\zse`; Editor unter Windows ggf. über Daemon-Task + `Wait-Process` offen halten)
   - `unity command console status` → **`0 Errors / 0 Warnings`**, `netcode list_worlds == []`
4. **Visuelle Stichprobe (nur bei visuellen/UI-/3D-Fixes):** Gezielte Unity-CLI-Screenshots der gefixten Stellen erstellen (bevorzugt in `Temp/BugTriage/verify/`, damit `main` binärschlank bleibt, oder nach `Docs/Bugs/Screenshots/` nur wenn dauerhafte Beweisbilder gewünscht sind) und per `read_file` prüfen.

---

## 5. Phase 4 · PR-Landung, GitHub-Queue & `alpha-bug-reports` komplett leeren (Pflicht-Gate!)

> **Wichtig:** Erst schließen & bereinigen, wenn alle Fixes per PR auf `origin/main` gelandet sind (`LANDED_ON_ORIGIN_MAIN=true`)!

1. **Unity-Editor sauber schließen** (verhindert Datei-Locks beim Branch-Wechsel auf `main`; löscht `Temp/`):
   ```powershell
   unity close C:\Atlas\code\zse
   ```
2. **Über `zse_sync.py` als GitHub-PR auf `origin/main` landen** (prüft Zero-Drift, synchronisiert `main`, entfernt Worktree/Branch/Claim und gibt `.git/zse-unity.lock` frei):
   ```powershell
   python C:\Atlas\code\zse\Tools\Workflow\zse_sync.py land --branch fix/<slug> --owner bugs-<slug> --mode pr --title "fix(bugs): <kurztitel>"
   ```
   *(Bei `DRIFT` zuerst erneut `gate` bzw. `gate-capture` + Verifikation!)*
3. **Alle behobenen Issues (und Duplikate) in einem Batch schließen:**
   Lege `C:\Atlas\code\zse\Temp\BugTriage\` nach `unity close` ggf. neu an (`New-Item -ItemType Directory -Force C:\Atlas\code\zse\Temp\BugTriage`), schreibe `C:\Atlas\code\zse\Temp\BugTriage\close_batch.json` im Format:
   ```json
   [
     {
       "issue": 1,
       "commit": "<short-sha>",
       "note": "Kurze Root-Cause & Fix-Beschreibung",
       "tests": "dotnet + EditMode + PlayMode gruen",
       "reason": "completed"
     },
     {
       "issue": 2,
       "note": "Duplikat von #1",
       "reason": "not_planned"
     }
   ]
   ```
   und führe aus:
   ```powershell
   python C:\Atlas\code\zse\Tools\Bugs\github_bug_queue.py close --batch C:\Atlas\code\zse\Temp\BugTriage\close_batch.json
   ```
   *(Das Skript löst `ZSE_GITHUB_TOKEN` automatisch aus Prozess- oder Windows-User-Umgebungsvariablen auf und gibt niemals Tokens aus.)*
4. **Aufgelöste Screenshot-/Snapshot-Artefakte auf `alpha-bug-reports` in 1 Commit löschen:**
   ```powershell
   python C:\Atlas\code\zse\Tools\Bugs\github_bug_queue.py purge-artifacts
   ```
   *(Prüft live gegen offene Issues — Artefakte bewusst noch offener Issues bleiben geschützt; alle geschlossenen/verwaisten `tickets/<ticketId>/`-Ordner werden atomar per GitHub Git Data API entfernt, ohne `main` anzufassen.)*
5. **Endkontrolle & Temp-Cleanup:**
   ```powershell
   python C:\Atlas\code\zse\Tools\Bugs\github_bug_queue.py status --clean-temp
   ```
   **Soll-Ergebnis:** `Open Issues = 0 | Tickets auf 'alpha-bug-reports' = 0 | Temp/BugTriage vorhanden = False` (oder explizite Liste bewusst zurückgestellter Issues) und `git status` auf `main` sauber.

---

## 6. Phase 5 · Minimale Doku-Aktualisierung & Abschlussbericht

1. **Kompakter Nachtrag (ohne Voll-Read!):**
   - Pass-Details liegen konfliktfrei in `Docs/Bugs/passes/YYYY-MM-DD-<slug>.md` (wurde im PR bereits mitgemergt; `Docs/Bugs/BUGLOG.md` dient als historisches Archiv).
   - `C:\Atlas\brain\projects\zombie-extraction-rpg\README.md`: nur Kopfleiste (`Stand`, `HEAD`, Testanzahl, `0 offene GitHub-Issues`) aktualisieren, falls sich relevante Meilenstein-/Gotcha-Fakten geändert haben.
2. **Kein automatisches Release:** `Tools/Release/publish_release.ps1` **nur** auf dem sauberen `main`-Checkout `C:\Atlas\code\zse` ausführen, wenn Philipp ausdrücklich ein neues Release angefordert hat.
3. **Kompakter Abschlussbericht an Philipp:**
   - Kurze Markdown-Tabelle: `Issue | Bereich | Ursache & Fix | Commit | Verifikation`
   - PR-Nummer / URL & finaler `main`-SHA
   - Test- & Console-Status (`X/X grün · 0 Errors / 0 Warnings`)
   - Queue-Status (`GitHub Open Issues: 0 · alpha-bug-reports Tickets: 0`)
   - Eventuelle bewusst offengelassene Rückfragen (falls vorhanden).

---

## Kurzreferenz `Tools/Bugs/github_bug_queue.py`

```powershell
# 1. Kompakte Übersicht aller offenen Issues + lokale Screenshots extrahieren
python Tools/Bugs/github_bug_queue.py triage

# 2. Deduplizierte Details nur für den aktuellen Block anzeigen
python Tools/Bugs/github_bug_queue.py show 1 8 9

# 3a. Einzelne/mehrere Issues mit gleichem Commit schließen
python Tools/Bugs/github_bug_queue.py close --issues 1,8 --commit <sha> --note "Fix-Kurzbeschreibung" --tests "440/440 gruen"

# 3b. Gesamten Pass per Batch-JSON schließen (--dry-run zum Testen)
python Tools/Bugs/github_bug_queue.py close --batch Temp/BugTriage/close_batch.json

# 4. Artefakte aller geschlossenen/verwaisten Tickets auf alpha-bug-reports in 1 Commit löschen
python Tools/Bugs/github_bug_queue.py purge-artifacts

# 5. Endstatus prüfen & Temp/BugTriage entfernen
python Tools/Bugs/github_bug_queue.py status --clean-temp
```
