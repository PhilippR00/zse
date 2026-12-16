# ZSE Windows Installer & GitHub Releases Auto-Updater (BUG-050)

Schlanker .NET-8-Installer und Auto-Updater für **ZSE — Zombie Survival Extraction** (`Tools/Launcher/`).

## Features
- **Installation ohne Admin-Rechte** nach `%LOCALAPPDATA%\ZSE\`
- Legt Desktop-Verknüpfung, Startmenü-Einträge (`ZSE` + `ZSE Deinstallieren`) und einen `HKCU`-Windows-Uninstall-Eintrag an
- **Automatischer Versionscheck** gegen GitHub Releases (`release_manifest.json` + SHA-256-Prüfsumme)
- **Atomarer Update-Swap mit Rollback:** Tauscht ausschließlich `%LOCALAPPDATA%\ZSE\Game\` aus; bei fehlerhaftem Download oder fehlgeschlagener SHA-256-Prüfung bleibt die bisherige Version aktiv
- **Savegame-Schutz:** Spielstände (`ZSE_Profiles`) und Optionen (`ZSE_Settings`) unter `%USERPROFILE%\AppData\LocalLow\DefaultCompany\zse\` werden weder bei Updates noch bei Deinstallation angefasst
- **Offline-Fallback:** Ist GitHub nicht erreichbar, startet eine lokal installierte Version weiterhin problemlos

## Konfiguration (`launcher_config.json`)
Standardmäßig auf `PhilippR00/zse` vorkonfiguriert. Für private Repositories kann optional ein Read-Only GitHub Token (`contents:read`) in `authToken` oder über die Umgebungsvariable `ZSE_GITHUB_TOKEN` hinterlegt werden.

## 1-Klick-Release (`Tools/Release/publish_release.ps1`)
```powershell
# Lokaler Dry-Run (baut Windows x64 + ZIP + release_manifest.json + ZSE_Setup.exe, ohne Upload)
.\Tools\Release\publish_release.ps1 -Version 0.1.0 -DryRun

# Vollständiges Release inkl. Git-Tag & GitHub-Release-Upload
$env:ZSE_GITHUB_TOKEN = "<dein-github-pat>"
.\Tools\Release\publish_release.ps1 -Version 0.1.1
```

## Tests ausführen
```powershell
dotnet test Tools\Launcher.Tests\ZSE.Launcher.Tests.csproj
```
