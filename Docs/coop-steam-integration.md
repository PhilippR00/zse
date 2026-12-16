# ZSE Co-op Transport & Steam Friend Invite Integration Guide

Stand: Sprint 4 (M4.4)  
Architecture: **2–4 Player PvE Listen-Server (Host-Authority) · NGO 3.3.0**

---

## 1. Architecture Overview

ZSE separates Co-op session orchestration (`CoopSessionController`) from the active networking & invite backend (`ICoopInviteAndTransportBackend` in `Core.Simulation/CoopTransportContracts.cs` and concrete adapters in `Game.Runtime/CoopTransportBackends.cs`).

Because all Raid rules, Downed/Revive state, Squad Wipe checks, and Enemy Aggro live inside pure-C# simulation (`CoopRaidParticipantSystem` & `CoopLobbyState`) and NGO 3.3.0 RPCs/NetworkVariables (`RaidAuthorityNetworkState`), **Direct-IP / LAN (`UnityTransport`)** and **Steam P2P Lobbies (`Steamworks.NET` + `SteamNetworkingSockets`)** share 100% of gameplay code without rewriting lobby, loadout, or raid logic.

```
Hub CO-OP UI / CLI Invite
        │
        ▼
CoopSessionController  ──▶  ICoopInviteAndTransportBackend
                               ├── DirectIpCoopTransportBackend (Default / --no-cloud / LAN)
                               │     └── UnityTransport (UDP Port 7777, zse-lan://ip:port)
                               └── SteamP2pCoopTransportBackend (#if ZSE_STEAMWORKS)
                                     ├── SteamMatchmaking.CreateLobby / JoinLobby
                                     ├── SteamFriends.ActivateGameOverlayInviteDialog
                                     ├── GameLobbyJoinRequested_t callback (steam://joinlobby/...)
                                     └── SteamNetworkingSockets / NGO Transport
```

---

## 2. Included Backends & Token Formats

`CoopInviteDescriptor` (`Core.Simulation/CoopTransportContracts.cs`) supports deterministic serialization and parsing across both transports:

| Transport Mode | Token Formats Accepted by `TryParseInviteToken` | Backend Class |
| --- | --- | --- |
| `DirectIp` | `127.0.0.1:7777`, `192.168.1.40`, `zse-lan://192.168.1.40:7777` | `DirectIpCoopTransportBackend` |
| `SteamP2pLobby` | `steam://joinlobby/<appId>/<lobbyId>/<hostSteamId>`, `zse-steam://<lobbyId>` | `SteamP2pCoopTransportBackend` |

### Local / Direct-IP Mode (Zero Steam Required)
1. **Host:** Opens `CO-OP` tab in `Hub_Bunker`, chooses Port (default `7777`), clicks **LOBBY HOSTEN**. `CoopSessionController` generates an active `CoopInviteDescriptor` (`zse-lan://...`) and binds `UnityTransport`.
2. **Client:** Enters `IP:Port` or pastes the invite token into the join field, clicks **BEITRETEN**.

---

## 3. Drop-In Setup for Steamworks P2P & Friend Invites

Follow these steps once you have a Steamworks AppID and want zero-port-forwarding Friend Invites in Steam:

1. **Install Steamworks.NET** (`com.rlabrecque.steamworks.net`) and a **SteamNetworkingSockets Transport for Netcode for GameObjects** (e.g. `Netcode.Transports.Facepunch` or `SteamNetworkingSocketsTransport`).
2. **Add Steam AppID:** Place `steam_appid.txt` with your AppID next to the project root (for Editor testing) and build output, and ensure `SteamAPI.Init()` runs on boot (or in a persistent bootstrap component).
3. **Enable Scripting Define:** Add `ZSE_STEAMWORKS` to **Project Settings → Player → Scripting Define Symbols** for Windows/Standalone builds.
4. **Implement the `#if ZSE_STEAMWORKS` body in `CoopTransportBackends.cs`:**
   - `CreateLobbyAsync / StartHostTransport`: call `SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxPlayers)` and store `HostSteamId` in lobby metadata (`SteamMatchmaking.SetLobbyData`). Configure `NetworkManager.NetworkConfig.NetworkTransport` to the Steam P2P transport targeting Host SteamID.
   - `RequestFriendInvite`: call `SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(activeLobbyId))` so Steam's Shift+Tab friend list opens immediately.
   - `GameLobbyJoinRequested_t`: subscribe to the Steamworks callback and forward `steam://joinlobby/<appId>/<lobbyId>/<friendSteamId>` directly into `CoopSessionController.JoinByInviteToken(token)`.
   - `LeaveLobby`: call `SteamMatchmaking.LeaveLobby(...)` alongside NGO `NetworkManager.Shutdown()`.
5. **Cloud / Offline Guard (`--no-cloud`):** `coop_raid.json` keeps `"steamTransportEnabledByDefault": false` unless a live Steam backend is initialized (`SteamTransportBackends.IsSteamRuntimeReady()`), so local Editor/headless tests and offline LAN sessions continue to boot with zero Steam dependencies.

---

## 4. Netcode & Scene Safety Guardrails

- **Never enable NGO Auto-Bootstrap:** `Assets/NetcodeConfig.asset` (`DisableAutomaticBootstrap: 1`) must remain untouched.
- **No dynamic un-prefabbed NetworkObjects:** Only registered network prefabs (`CoopLobbyNetworkState.prefab`, scene `RaidAuthorityNetworkState`) are spawned.
- **Downed / Revive Authority:** Host owns `CoopRaidParticipantSystem` (1–4 slots) and validates `[E]` revive distance, bleedout countdowns, squad wipes, and per-client damage/ammo/loot RPCs.
