# ZSE Audio-Pipeline v2

Einheitliche, kostenlose (0 €) & strikt kommerziell nutzbare Audio-Pipeline für ZSE (`284` gemasterte `44,1 kHz / 16-bit PCM` WAVs unter `Assets/_Project/Resources/Audio/{Zombies,Footsteps,Ambience,Foley,UI,Combat}/`; `ZSE_Hub_Soundtrack.wav` bleibt separat).

## Bestandteile (Single Owner · `GEMINI.md §5`)
- **`audio_catalog.json`** — Deklarativer Gesamtkatalog aller 284 ZSE-Clips (Quelle `cc0` / `cc0_layer` / `ezaudio`, Prompt/Pfad, `ZSE Soft-Warm`-Mastering-Profil, CLAP-Query, Dauer-Grenzen).
- **`build_audio_v2.py`** — Einheitlicher Pipeline-Runner: lädt fehlende `CC0`-Aufnahmen (`Robj1925/free-sfx-library`), generiert fehlende `EzAudio-L` (`MIT`, ungated) Takes lokal auf der RTX 3070 (`fp32`, `10 s`, VRAM-Guard), schneidet Einzel-Events aus, rankt per `laion/clap-htsat-unfused` (`Apache-2.0`), mastert im **ZSE Soft-Warm**-Standard, schreibt `audio_manifest.json` und prüft mit `audit_audio_bank.py`.
- **`audio_mastering.py`** — Reines `numpy`/`scipy`-Soft-Warm-Mastering (funktioniert ohne PyTorch).
- **`audit_audio_bank.py`** — Strenger Qualitäts-, Lizenz-, Spektral-, Duplikat- & Vorbis-Budget-Auditor.
- **Großer Cache außerhalb von Git:** `M:\ZSE-Audio-Cache\` (`.venv`, HF-Gewichte, Roh-Samples, Best-of-N-Takes).

## 1-Befehl-Workflow für neue Sounds (neue Waffe, neuer Gegner, neue Map, neues Item)
1. Neuen Eintrag in `Tools/Audio/audio_catalog.json` ergänzen (`id`, `relativePath`, `category`, `sourceMode`, `prompt`/`cc0Path`, `masteringProfile`, `minDurationSec`/`maxDurationSec`).
2. Einzelnen Sound bauen, per CLAP filtern, Soft-Warm mastern, Manifest updaten & Hör-Reel ausgeben:
   ```powershell
   python Tools/Audio/build_audio_v2.py --only <id_oder_prefix> --review-reel
   ```
3. In Unity die Importer-Settings angleichen (`ZSE/Audio/Configure Audio Bank v2 Importers` bzw. `AudioMixerAssetBuilder.ConfigureAudioBankV2ImportersCli`).
4. Prüfen:
   ```powershell
   python Tools/Audio/audit_audio_bank.py --verbose
   python -m unittest discover -s Tools/Audio/tests -v
   ```
