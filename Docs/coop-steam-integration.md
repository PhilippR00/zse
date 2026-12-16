# ZSE Co-op über Steam-Server (Valve SDR) & Freunde-Einladungen

Stand: 2026-12-16 · **Fertiggestellt (Ende-zu-Ende)**  
Architektur: **2–4 Spieler PvE Listen-Server (Host-Authority) · NGO 3.3.0 · Steamworks.NET 2025.165.0 · Valve Steam Datagram Relay (SDR)**

---

## 1. Architektur-Überblick

ZSE nutzt **100 % dieselbe Spiel-, Lobby-, Loadout-, Downed/Revive- und Raid-Logik** (`ZSE.Core.Simulation` + `CoopLobbyNetworkState` + `RaidAuthorityNetworkState`) für beide Transport-Modi:

```text
Hub CO-OP Tab (UI Toolkit) / Steam Overlay / Cold-Launch (+connect_lobby)
        │
        ▼
ZseGameApp ──▶ SteamRuntimeManager (SteamAPI.Init · RunCallbacks · SDR Relay · +connect_lobby)
        │
        ▼
CoopSessionController  ──▶  ICoopInviteAndTransportBackend
                              ├── SteamP2pCoopTransportBackend (Standard wenn Steam läuft)
                              │     ├── SteamMatchmaking (CreateLobby · JoinLobby · Metadata · SetLobbyJoinable)
                              │     ├── SteamFriends (Overlay Invite · Rich Presence · GetFriendGamePlayed)
                              │     └── SteamNetworkingSocketsTransport : NetworkTransport (Valve SDR · 0 Ports)
                              └── DirectIpCoopTransportBackend (Automatischer Offline-/LAN-/CI-Fallback)
                                    └── UnityTransport (UDP Port 7777 · zse-lan://ip:port)
```

### Wichtige Dateien & Zuständigkeiten
- **Pure C# (`ZSE.Core.Simulation`, `noEngineReferences: true`):**
  - `CoopTransportContracts.cs`: `CoopInviteDescriptor` (inkl. `AppId`, `steam://joinlobby/<appId>/<lobbyId>/<hostSteamId>`, `+connect_lobby` CLI-Parser), `CoopFriendLobbyInfo`, `CoopSteamLobbyValidator`, `CoopTransportSelectionPolicy`, `CoopJoinTimeoutTracker`, `ICoopInviteAndTransportBackend`.
  - `CoopRaidParticipantSystem.cs`: `CoopRaidConfig` (`steamAppId`, `steamJoinTimeoutSeconds`, `preferSteamWhenAvailable`).
  - `CoopLobbyState.cs`: 4-Slot-Lobby-State-Machine, Transport-/Invite-Snapshot, Hardcore-Raid-Evaluation.
- **Unity Runtime (`ZSE.Game.Runtime`):**
  - `SteamRuntimeManager.cs`: Einmalige Steam-Initialisierung (`SteamAPI.Init()` + `SteamNetworkingUtils.InitRelayNetworkAccess()`), sicheres `RunCallbacks()` in `Update()`, Cold-Launch `+connect_lobby`-Auswertung, automatische Isolation in `BatchMode`, bei `--no-cloud`/`-nosteam` und im Unity Test Runner.
  - `SteamNetworkingSocketsTransport.cs`: NGO-3.3.0-kompatibler `NetworkTransport` direkt über Valve SDR (`CreateListenSocketP2P` / `ConnectP2P`, 0-GC-Polling in `OnEarlyUpdate()`, MTU-Schutz für Unreliable > 1200 B, sauberes `Shutdown()`).
  - `CoopTransportBackends.cs`: `SteamP2pCoopTransportBackend` (asynchrone `CallResult<LobbyCreated_t>` / `CallResult<LobbyEnter_t>`, Freunde-Lobby-Erkennung, Rich Presence) & `DirectIpCoopTransportBackend`.
  - `CoopSessionController.cs`: Dynamische NGO-Transport-Umschaltung (`SteamNetworkingSocketsTransport` ↔ `UnityTransport`), Join-Timeout-Überwachung, Abbruch, Disconnect-/Raid-Cleanup.
- **Editor Build Hook (`ZSE.Game.Editor`):**
  - `SteamBuildPostProcessor.cs`: Schreibt `steam_appid.txt` aus `Assets/_Project/Data/coop_raid.json` automatisch neben die gebaute Windows-`.exe` und prüft, dass `steam_api64.dll` im Build-Output liegt.

---

## 2. Sofortiger 2-PC-Live-Playtest über Steam-Server (Test-AppID `480` · Spacewar)

Standardmäßig ist in `Assets/_Project/Data/coop_raid.json` die offizielle Valve-Entwickler-Test-AppID **`480` (Spacewar)** vorkonfiguriert. Damit können **2–4 Steam-Freunde sofort weltweit über die Valve-Server spielen — ohne Port-Forwarding und ohne eigene Steamworks-AppID!**

### Voraussetzungen auf beiden PCs
1. **Steam-Desktop-Client** ist gestartet und mit einem regulären Steam-Account eingeloggt (beide Spieler sind in Steam befreundet).
2. Beide Spieler nutzen denselben Windows-x64-Build von ZSE (oder Host im Unity Editor + Client als Windows-Build — beide müssen dieselbe `steam_appid.txt` mit `480` haben).

### Schritt-für-Schritt: Windows-Build erstellen
1. In Unity: **File → Build Profiles → Windows (x86_64) → Build** (z. B. nach `Builds/ZSE_Win64/ZSE.exe`).
2. `SteamBuildPostProcessor` schreibt automatisch `Builds/ZSE_Win64/steam_appid.txt` (`480`) neben `ZSE.exe` und prüft `ZSE_Data/Plugins/x86_64/steam_api64.dll`.
3. Den Ordner `Builds/ZSE_Win64/` als ZIP an deinen Freund senden und dort entpacken.

### Schritt-für-Schritt: Gemeinsam über Steam-Server spielen
1. **Host (PC 1):**
   - ZSE starten → Profil wählen → Hub betreten → Tab **`CO-OP`** öffnen.
   - Oben rechts prüfen: **`STEAM-SERVER BEREIT · <DeinName>`** (grün) und **`VALVE SDR VERBUNDEN`** (grün).
   - Sicherstellen, dass der Transport-Schalter auf **`STEAM-SERVER (SDR)`** steht (Standard).
   - Auf **`STEAM-LOBBY HOSTEN`** klicken (kein Port nötig!).
   - Status springt auf **`HOST AKTIV · STEAM SDR`**.
2. **Freund einladen (3 Wege funktionieren alle parallel):**
   - **Weg A (Komfortabelster Weg — Steam Overlay):** Host klickt **`STEAM-FREUNDE EINLADEN`** → im Steam-Overlay Freund anklicken → Freund akzeptiert die Steam-Einladung (funktioniert sowohl im laufenden Spiel via `GameLobbyJoinRequested_t` **als auch bei geschlossenem ZSE per Cold-Launch `+connect_lobby`**!).
   - **Weg B (1-Klick Freunde-Liste in ZSE):** Freund öffnet in ZSE den Tab **`CO-OP`** → klickt bei **`AKTIVE FREUNDE-LOBBIES (STEAM)`** auf **`AKTUALISIEREN`** → klickt neben dem Namen des Hosts auf **`BEITRETEN`**.
   - **Weg C (Invite-Link teilen):** Host klickt **`EINLADUNGS-LINK KOPIEREN`** (`steam://joinlobby/480/<lobbyId>/<hostSteamId>`) → Freund fügt den Link rechts bei **`INVITE-LINK`** ein und klickt **`BEITRETEN`**.
3. **Gemeinsamer Raid:**
   - Alle Mitspieler klicken unten rechts auf **`ALS BEREIT MELDEN`**.
   - Host wählt Sektor & Tageszeit und klickt **`TRUPP-EINSATZ STARTEN`**.
   - Während des Raids wird die Steam-Lobby automatisch auf *nicht beitretbar* (`zse_in_raid = 1`) gestellt. Nach Rückkehr in den Bunker wird sie automatisch wieder geöffnet.

---

## 3. Wechsel auf Philipps eigene Steamworks-AppID (1-Zeilen-Umstellung)

Sobald ZSE eine eigene AppID im Steamworks-Partnerportal besitzt:

1. In `Assets/_Project/Data/coop_raid.json` genau **eine Zeile** ändern:
   ```json
   "steamAppId": 1234560,
   ```
2. Im Unity Editor Menü ausführen: **`ZSE → Co-op → Sync Editor steam_appid.txt from coop_raid.json`** (aktualisiert die Projekt-Root-`steam_appid.txt` für Editor-Tests).
3. Neuen Windows-Standalone-Build erstellen — `SteamBuildPostProcessor` schreibt die neue AppID automatisch in die Build-`steam_appid.txt` (für den finalen Steam-Store-Upload via SteamPipe `steam_appid.txt` aus dem Depot ausschließen, da der Steam-Client die AppID dort selbst injiziert).

---

## 4. Offline- & LAN-Fallback (Direkt-IP)

- Wenn Steam nicht läuft, `--no-cloud` / `-nosteam` gesetzt ist oder Tests (`BatchMode` / Unity Test Runner) laufen, fällt ZSE **ohne Fehlermeldung** auf **`DIREKT-IP / LAN (UnityTransport)`** zurück.
- Spieler können jederzeit über den Umschalter **`DIREKT-IP / LAN`** lokal hosten (Standard-Port `7777`, niemals `7979`) und über `IP:Port` oder `zse-lan://ip:port` beitreten.

---

## 5. Troubleshooting

| Symptom | Ursache & Lösung |
| --- | --- |
| Status zeigt **`STEAM OFFLINE · LAN-MODUS`** | Steam-Client läuft nicht oder `steam_appid.txt` fehlt neben `ZSE.exe` (bzw. im Projekt-Root für Editor). Steam starten, `steam_appid.txt` prüfen (`480`), ZSE neu starten. |
| **`STEAM-FREUNDE EINLADEN`** öffnet kein Overlay | Im Steam-Client unter *Einstellungen → Im Spiel → „Steam Overlay im Spiel aktivieren“* einschalten. Alternativ **`EINLADUNGS-LINK KOPIEREN`** oder **`AKTIVE FREUNDE-LOBBIES → AKTUALISIEREN`** nutzen. |
| Status bleibt bei **`VALVE SDR VERBINDET...`** | Valve SDR braucht nach Spielstart 2–5 Sekunden zum Messen der nächsten Steam-Relays. Falls dauerhaft blockiert: Windows-Firewall-Freigabe für `ZSE.exe` prüfen (ausgehend UDP zu Valve SDR). |
| Beitritt bricht nach 20s mit **Timeout** ab | Ziel-Host ist hinter strikter Firewall oder hat die Lobby geschlossen. In `coop_raid.json` kann `steamJoinTimeoutSeconds` bei Bedarf angepasst werden; alternativ auf `DIREKT-IP / LAN` umschalten. |
| Fehler **Versionskonflikt** | Host und Client nutzen unterschiedliche ZSE-Builds (`zse_protocol_version` in `CoopSteamLobbyMetadataKeys`). Beide PCs auf denselben Build aktualisieren. |
| **Log-Pfade für Diagnose** | Standalone-Build: `%USERPROFILE%\AppData\LocalLow\<CompanyName>\ZSE\Player.log` · Unity Editor: `C:\Atlas\code\zse\Logs\Editor.log` (nach `[ZSE SteamRuntime]`, `[ZSE SteamBackend]` oder `[ZSE SteamTransport]` suchen). |

---

## 6. Netcode- & Projekt-Guardrails

- **`Assets/NetcodeConfig.asset` bleibt unverändert** (`EnableClientServerBootstrap: 0`, im Ruhezustand `netcode list_worlds == []`, kein Port-7979-Konflikt mit MPPM).
- **Keine dynamischen un-prefabbed `NetworkObject`s:** Weiterhin ausschließlich `CoopLobbyNetworkState.prefab` & Szene `RaidAuthorityNetworkState`.
- **Host-Authority:** Host verwaltet alle 4 Slots, Zombies, Raider, Loot, Downed/Revive (`CoopRaidParticipantSystem`) und Exfil.
