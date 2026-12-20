# ZSE Windows Installer & Delta Auto-Updater

Schlanker .NET-8-Installer, Delta-Auto-Updater (`Tools/Launcher/`) und 64-KB-Chunk-Packer (`Tools/Release/ZSE.Packer/`) für **ZSE — Zombie Survival Extraction**.

## Features
- **Installation ohne Admin-Rechte** nach `%LOCALAPPDATA%\ZSE\` (Desktop-/Startmenü-Verknüpfungen + `HKCU`-Uninstall-Eintrag)
- **64-KB-Chunk-Delta-Updates (Schema v2):**
  - `ZSE.Packer` zerlegt Builds deterministisch in 64-KB-Chunks (SHA-256 content-addressed, Deflate-komprimiert in `ZSE_Delta_<ver>.pack` + `ZSE_Chunks_<ver>.json.gz`) und dedupliziert über Dateien und Releases hinweg (inkl. Umbenennungen/Verschiebungen)
  - Der Launcher lädt ausschließlich fehlende Chunks per **HTTP `206 Partial Content` Range Requests** (zusammengefasste Ranges, parallele Downloads, `200 OK`-Fallback, Private-Repo-Redirect-Support) und verifiziert jeden Chunk sowie jede Datei per **SHA-256**
  - Nahtlose Unterstützung für **Versionssprünge**, **Frischinstallationen**, automatische **Reparatur** defekter/fehlender Dateien sowie Legacy-**v1-Voll-ZIP-Releases**
- **Schneller atomarer Swap mit Rollback:** Baut nur geänderte/neue Dateien in `Staging/` auf, sichert ersetzte und gelöschte Dateien in `Game.bak/` und rollt bei jedem Fehler vollständig zurück
- **Launcher-Self-Update & bedingter Setup-Build:** `ZSE_Setup.exe` wird nur neu gebaut/hochgeladen, wenn sich der deterministische `launcherInputHash` (`Tools/Launcher/` + `ZSE_DesktopIcon.ico`) ändert; laufende Launcher aktualisieren sich sicher über `.new` → `.old`-Tausch + `--skip-self-update`-Guard
- **Savegame-Schutz:** Spielstände (`ZSE_Profiles`) und Optionen (`ZSE_Settings`) unter `%USERPROFILE%\AppData\LocalLow\DefaultCompany\zse\` werden weder bei Updates noch bei Deinstallation angefasst
- **Offline-Fallback:** Ist GitHub nicht erreichbar, startet eine lokal installierte Version weiterhin problemlos

## Übergangs-Hinweis von `v0.5.3` (Schema v1 → Schema v2)
Bestehende Installationen mit dem `v0.5.3`-Launcher verstehen nur `schemaVersion: 1` (Voll-ZIP). Für den einmaligen Übergang stehen zwei Wege bereit:
1. **Ein Übergangs-Release mit `-UploadFullZip`:** Lädt neben `ZSE_Delta_<ver>.pack` + `ZSE_Chunks_<ver>.json.gz` + neuer `ZSE_Setup.exe` einmalig auch das Voll-ZIP + die v1-Manifest-Felder hoch, damit alte `v0.5.3`-Launcher weiterhin updaten können.
2. **Oder einmalig neue `ZSE_Setup.exe` verteilen:** Danach aktualisiert sich sowohl das Spiel (per 64-KB-Delta) als auch der Launcher (per Self-Update) vollautomatisch — alle Folge-Releases laufen ohne `-UploadFullZip`.

## 1-Klick-Release (`Tools/Release/publish_release.ps1`)
```powershell
# Lokaler Dry-Run (Delta-Pack + Manifest v2, ohne Tag/Upload)
.\Tools\Release\publish_release.ps1 -Version 0.5.4 -SkipUnityBuild -DryRun

# Einmaliges Übergangs-Release (Delta + Voll-ZIP + neue ZSE_Setup.exe)
$env:ZSE_GITHUB_TOKEN = "<dein-github-pat>"
.\Tools\Release\publish_release.ps1 -Version 0.5.4 -SelfContainedLauncher -UploadFullZip -ForceLauncherBuild

# Reguläres Folge-Release (nur Delta-Pack + Index; ZSE_Setup.exe nur bei Launcher-Änderung)
.\Tools\Release\publish_release.ps1 -Version 0.5.5 -SelfContainedLauncher

# Manuelle Voll-Baseline erzwingen (z. B. nach großem Asset-Umbau)
.\Tools\Release\publish_release.ps1 -Version 0.6.0 -FullBaseline -SelfContainedLauncher
```

Wichtige Switches: `-Version`, `-SkipUnityBuild`, `-SkipLauncherBuild`, `-ForceLauncherBuild`, `-SelfContainedLauncher`, `-UploadFullZip`, `-FullBaseline`, `-PreviousIndexPath`, `-SkipUpload`, `-DryRun`.

## Tests ausführen
```powershell
dotnet test Tools\Launcher.Tests\ZSE.Launcher.Tests.csproj
```
