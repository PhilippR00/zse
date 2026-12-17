using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Collects a rich, agent-readable GameSnapshotModel from live ZSE runtime controllers
    /// (Main Menu, Bunker Hub, Solo Raid, Co-op Host/Client) at the exact frame a bug report is triggered.
    /// </summary>
    public static class GameSnapshotCollector
    {
        public static GameSnapshotModel CaptureLiveSnapshot(
            string ticketId,
            BugReportLogCollector logCollector,
            float smoothedFps)
        {
            DateTime utcNow = DateTime.UtcNow;
            var snap = new GameSnapshotModel
            {
                TicketId = string.IsNullOrWhiteSpace(ticketId)
                    ? BugReportPayloadBuilder.GenerateTicketId(utcNow, Guid.NewGuid().ToString("N").Substring(0, 6))
                    : ticketId.Trim(),
                CapturedAtUtc = utcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                AppVersion = Application.version,
                UnityVersion = Application.unityVersion,
                Platform = Application.platform.ToString(),
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                DisplayMode = Screen.fullScreenMode.ToString(),
                CurrentFps = smoothedFps > 0.1f ? smoothedFps : (Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 0f),
                TimeScale = Time.timeScale,
                UptimeSeconds = Time.realtimeSinceStartup,
                SceneName = SceneManager.GetActiveScene().name,
                CursorLockState = Cursor.lockState.ToString(),
                CursorVisible = Cursor.visible
            };

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerSceneController hubScene = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            RaidGameCoordinator raid = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();

            PopulateActiveModals(snap, raid, optionsModal);
            PopulateMetaAndProfile(snap, app, hubScene, raid);
            PopulateRaidTelemetry(snap, raid);
            PopulateCoopAndNetwork(snap, app, raid);
            PopulateLogs(snap, logCollector);

            return snap;
        }

        private static void PopulateActiveModals(
            GameSnapshotModel snap,
            RaidGameCoordinator raid,
            OptionsModalController optionsModal)
        {
            var open = new List<string>(4);
            if (optionsModal != null && optionsModal.IsOpen)
            {
                open.Add(optionsModal.IsShowingRaidPauseMenu ? "RaidPauseMenu" : "Options(" + optionsModal.ActiveCategory + ")");
            }

            if (raid != null && raid.InventoryOverlay != null && raid.InventoryOverlay.IsOpen)
            {
                open.Add("RaidInventory");
            }

            snap.ActiveModals = open.Count > 0 ? string.Join(", ", open) : "None";
        }

        private static void PopulateMetaAndProfile(
            GameSnapshotModel snap,
            ZseGameApp app,
            HubBunkerSceneController hubScene,
            RaidGameCoordinator raid)
        {
            if (app != null)
            {
                if (app.Session != null)
                {
                    snap.GameLoopPhase = app.Session.Phase.ToString();
                }

                ProfileSaveRecord activeProfile = app.ActiveProfile;
                PlayerProfileState simProfile = app.Session != null ? app.Session.Profile : null;
                if (activeProfile != null)
                {
                    snap.ProfileName = activeProfile.DisplayName;
                }

                if (simProfile != null)
                {
                    snap.Credits = simProfile.Credits;
                    snap.Xp = simProfile.Xp;
                    snap.RaidsPlayed = simProfile.RaidsCompleted;
                    snap.Extractions = simProfile.RaidsExtracted;
                    snap.Deaths = simProfile.RaidsDied;
                    snap.IsInfectedInHub = simProfile.IsInfectedInHub;
                    snap.StashItemCount = simProfile.Stash != null ? simProfile.Stash.DistinctItemCount : 0;
                    snap.BunkerSummary = string.Format(
                        CultureInfo.InvariantCulture,
                        "WB L{0} · Med L{1} · Garage L{2} · Vehicle:{3} · Crew:{4}",
                        simProfile.BunkerWorkbenchLevel,
                        simProfile.BunkerMedbayLevel,
                        simProfile.BunkerGarageLevel,
                        simProfile.VehicleUnlocked ? "Ja" : "Nein",
                        simProfile.RecruitedCrewCount);
                }

                snap.SelectedSectorId = app.SelectedSectorId ?? string.Empty;
                SectorDefinition sector = app.GetSelectedSector();
                if (sector != null)
                {
                    snap.SelectedSectorName = sector.DisplayName;
                }
                snap.SelectedTimeOfDay = app.SelectedTimeOfDay.ToString();
            }

            if (hubScene != null && hubScene.UiController != null)
            {
                bool mainMenu = hubScene.UiController.IsMainMenuVisible;
                snap.ActiveScreen = mainMenu ? "MainMenu" : "HubBunker";
                snap.ActiveHubTab = mainMenu ? string.Empty : hubScene.UiController.ActiveTab.ToString();
                if (string.IsNullOrWhiteSpace(snap.GameLoopPhase))
                {
                    snap.GameLoopPhase = mainMenu ? "MainMenu" : "Hub";
                }
            }
            else if (raid != null)
            {
                snap.GameLoopPhase = raid.CurrentPhase.ToString();
                snap.ActiveScreen = raid.CurrentPhase == GameLoopPhase.InRaid ? "Raid" : raid.CurrentPhase.ToString();
                if (raid.ActiveSector != null)
                {
                    snap.SelectedSectorId = raid.ActiveSector.SectorId;
                    snap.SelectedSectorName = raid.ActiveSector.DisplayName;
                }
            }
            else if (string.IsNullOrWhiteSpace(snap.ActiveScreen))
            {
                snap.ActiveScreen = "Scene";
                if (string.IsNullOrWhiteSpace(snap.GameLoopPhase))
                {
                    snap.GameLoopPhase = "Unknown";
                }
            }
        }

        private static void PopulateRaidTelemetry(GameSnapshotModel snap, RaidGameCoordinator raid)
        {
            if (raid == null)
            {
                return;
            }

            snap.IsInRaid = raid.CurrentPhase == GameLoopPhase.InRaid;
            snap.RaidElapsedSeconds = raid.CurrentRaidElapsedSeconds;
            snap.RaidKills = raid.CurrentRaidKills;
            snap.BitesReceived = raid.BiteEventsReceived;
            snap.RaiderHitsReceived = raid.RaiderHitEventsReceived;
            snap.IsSpectating = raid.IsSpectating;

            if (raid.Extraction != null)
            {
                snap.RaidRemainingSeconds = raid.Extraction.RaidRemainingSeconds;
            }

            if (raid.Atmosphere != null)
            {
                snap.IsNight = raid.Atmosphere.IsNight;
                snap.FlashlightOn = raid.Atmosphere.IsFlashlightOn;
                snap.FlashlightBatteryPct = raid.Atmosphere.BatteryPercent;
                snap.SelectedTimeOfDay = raid.Atmosphere.TimeOfDay.ToString();
            }

            if (raid.Infection != null)
            {
                snap.IsInfected = raid.Infection.IsInfected;
                snap.InfectionRemainingSeconds = (float)raid.Infection.RemainingSeconds;
            }

            if (raid.Survival != null)
            {
                snap.HungerPct = raid.Survival.HungerPercent;
                snap.ThirstPct = raid.Survival.ThirstPercent;
                snap.IsBleeding = raid.Survival.IsBleeding;
                snap.CarryWeightKg = raid.Survival.CurrentCarryWeightKg;
                snap.MaxWeightKg = raid.Survival.Config != null ? raid.Survival.Config.OverweightMaxKg : 0f;
                snap.EncumbranceTier = raid.Survival.WeightLevel.ToString();
            }

            if (raid.Session != null && raid.Session.CurrentRaid != null)
            {
                snap.BackpackItemCount = raid.Session.CurrentRaid.BackpackGrid != null
                    ? raid.Session.CurrentRaid.BackpackGrid.Placements.Count
                    : 0;
                snap.SecureItemCount = raid.Session.CurrentRaid.SecureGrid != null
                    ? raid.Session.CurrentRaid.SecureGrid.Placements.Count
                    : 0;
            }

            ThirdPersonCapsuleController player = raid.PlayerController;
            Vector3 playerPos = Vector3.zero;
            if (player != null)
            {
                snap.HasPlayerTransform = true;
                playerPos = player.transform.position;
                snap.PlayerPosition = new SimVector3(playerPos.x, playerPos.y, playerPos.z);
                snap.PlayerYawDegrees = player.CurrentYawDegrees;
                snap.PlayerPitchDegrees = player.CurrentPitchDegrees;
                CharacterController cc = player.GetComponent<CharacterController>();
                snap.PlayerGrounded = cc != null && cc.isGrounded;
                snap.PlayerSprinting = player.IsSprinting;
                snap.PlayerMoveSpeedMultiplier = player.MoveSpeedMultiplier;
            }

            PlayerCombatBridge combat = raid.CombatBridge;
            if (combat != null && combat.CombatState != null)
            {
                PlayerCombatState cs = combat.CombatState;
                snap.Hp = cs.CurrentHp;
                snap.MaxHp = cs.EffectiveMaxHp > 0 ? cs.EffectiveMaxHp : cs.MaxHp;
                snap.MoveStamina = cs.CurrentMoveStamina;
                snap.MaxMoveStamina = cs.EffectiveMaxMoveStamina > 0f ? cs.EffectiveMaxMoveStamina : cs.MaxMoveStamina;
                snap.CombatStamina = cs.CurrentCombatStamina;
                snap.MaxCombatStamina = cs.EffectiveMaxCombatStamina > 0f ? cs.EffectiveMaxCombatStamina : cs.MaxCombatStamina;

                snap.ActiveWeaponSlot = cs.ActiveSlot.ToString();
                WeaponStatsSnapshot wStats = combat.ActiveWeaponStats;
                snap.ActiveWeaponId = wStats.WeaponId ?? string.Empty;
                snap.ActiveWeaponName = cs.GetActiveWeaponDisplayName();
                snap.AmmoInMag = cs.AmmoInMagazine;
                snap.AmmoReserve = cs.AmmoInReserve;
                snap.ActiveWeaponMods = combat.ActiveFirearmAttachments.ToString();
                snap.CurrentNoiseMeters = cs.LastNoiseRadiusMeters;
                snap.IsReloading = cs.IsReloading;
                snap.IsAiming = combat.IsAimingDownSights;
            }

            // World Entities: Zombies, Raiders, Loot, Extractions
            var enemyCandidates = new List<SnapshotEntitySummary>(32);

            IReadOnlyList<ZombieEnemyController> zombies = raid.ActiveZombies;
            if (zombies != null)
            {
                snap.ZombiesTotal = zombies.Count;
                for (int i = 0; i < zombies.Count; i++)
                {
                    ZombieEnemyController z = zombies[i];
                    if (z == null) continue;
                    bool alive = z.IsAlive;
                    bool active = z.gameObject.activeInHierarchy;
                    if (alive) snap.ZombiesAlive++;
                    if (alive && active) snap.ZombiesActive++;

                    if (alive && snap.HasPlayerTransform)
                    {
                        Vector3 zp = z.WorldPosition;
                        float dist = Vector3.Distance(playerPos, zp);
                        enemyCandidates.Add(new SnapshotEntitySummary
                        {
                            Name = z.gameObject.name,
                            Kind = "Zombie:" + z.Archetype,
                            State = z.State != null ? z.State.State.ToString() : "Replica",
                            DistanceMeters = dist,
                            Hp = z.State != null ? z.State.CurrentHp : 0f,
                            MaxHp = z.State != null && z.State.Config != null ? z.State.Config.MaxHp : 0f,
                            Position = new SimVector3(zp.x, zp.y, zp.z),
                            IsActive = active
                        });
                    }
                }
            }

            IReadOnlyList<RaiderEnemyController> raiders = raid.ActiveRaiders;
            if (raiders != null)
            {
                snap.RaidersTotal = raiders.Count;
                for (int i = 0; i < raiders.Count; i++)
                {
                    RaiderEnemyController r = raiders[i];
                    if (r == null) continue;
                    if (r.IsAlive) snap.RaidersAlive++;
                    if (r.IsAlive && snap.HasPlayerTransform)
                    {
                        Vector3 rp = r.WorldPosition;
                        float dist = Vector3.Distance(playerPos, rp);
                        enemyCandidates.Add(new SnapshotEntitySummary
                        {
                            Name = r.gameObject.name,
                            Kind = "Raider:" + r.ActiveStyle,
                            State = r.State != null ? r.State.State.ToString() : "Replica",
                            DistanceMeters = dist,
                            Hp = r.State != null ? r.State.CurrentHp : 0f,
                            MaxHp = r.State != null && r.State.Config != null ? r.State.Config.MaxHp : 0f,
                            Position = new SimVector3(rp.x, rp.y, rp.z),
                            IsActive = r.gameObject.activeInHierarchy
                        });
                    }
                }
            }

            enemyCandidates.Sort((a, b) => a.DistanceMeters.CompareTo(b.DistanceMeters));
            int maxEnemies = Math.Min(8, enemyCandidates.Count);
            for (int i = 0; i < maxEnemies; i++)
            {
                snap.NearestEnemies.Add(enemyCandidates[i]);
            }

            IReadOnlyList<LootContainerInteractable> loot = raid.LootContainers;
            if (loot != null)
            {
                snap.LootContainersTotal = loot.Count;
                for (int i = 0; i < loot.Count; i++)
                {
                    if (loot[i] != null && loot[i].IsLooted)
                    {
                        snap.LootContainersOpened++;
                    }
                }
            }

            snap.DynamicDropsCount = raid.DynamicLootContainers != null ? raid.DynamicLootContainers.Count : 0;

            ExtractionZoneBehaviour[] exfils = UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            for (int i = 0; i < exfils.Length; i++)
            {
                ExtractionZoneBehaviour ez = exfils[i];
                if (ez == null) continue;
                Vector3 ep = ez.transform.position;
                float dist = snap.HasPlayerTransform ? Vector3.Distance(playerPos, ep) : 0f;
                snap.ExtractionZones.Add(new SnapshotEntitySummary
                {
                    Name = !string.IsNullOrWhiteSpace(ez.Label) ? ez.Label : ez.gameObject.name,
                    Kind = ez.ZoneType.ToString(),
                    State = raid.Extraction != null && raid.Extraction.IsExtracting ? "Extracting" : "Idle",
                    DistanceMeters = dist,
                    Position = new SimVector3(ep.x, ep.y, ep.z),
                    IsActive = ez.gameObject.activeInHierarchy
                });
            }
            snap.ExtractionZones.Sort((a, b) => a.DistanceMeters.CompareTo(b.DistanceMeters));
        }

        private static void PopulateCoopAndNetwork(GameSnapshotModel snap, ZseGameApp app, RaidGameCoordinator raid)
        {
            NetworkManager nm = NetworkManager.Singleton;
            snap.IsNetworkListening = nm != null && nm.IsListening;
            snap.IsAuthorityHost = nm == null || !nm.IsListening || nm.IsServer;

            if (app != null)
            {
                SteamRuntimeManager steam = app.SteamRuntimeOrNull;
                snap.SteamInitialized = steam != null && steam.IsSteamInitialized;

                CoopSessionController coop = app.CoopSessionOrNull;
                if (coop != null)
                {
                    snap.IsCoopSession = coop.LobbyState.IsLobbyActive || coop.IsNgoListening;
                    snap.CoopTransportMode = coop.PreferredTransportMode.ToString();
                    snap.CoopLobbyStatus = coop.LastFeedbackMessage ?? string.Empty;
                }
            }

            if (raid != null && raid.ParticipantSystem != null && raid.ParticipantSystem.ParticipantCount > 0)
            {
                if (!raid.ParticipantSystem.IsSoloSession)
                {
                    snap.IsCoopSession = true;
                }

                ulong localId = raid.LocalClientId;
                foreach (CoopRaidParticipantState p in raid.ParticipantSystem.Participants)
                {
                    if (p == null) continue;
                    snap.SquadMembers.Add(new SnapshotSquadMemberSummary
                    {
                        ClientId = p.ClientId,
                        Name = p.DisplayName ?? ("Client-" + p.ClientId),
                        LifeState = p.LifeState.ToString(),
                        Hp = p.Health,
                        Position = new SimVector3(p.PosX, p.PosY, p.PosZ),
                        IsHost = p.ClientId == NetworkManager.ServerClientId,
                        IsLocal = p.ClientId == localId
                    });
                }
            }
        }

        private static void PopulateLogs(GameSnapshotModel snap, BugReportLogCollector logCollector)
        {
            if (logCollector == null)
            {
                return;
            }

            logCollector.GetCounts(out _, out int totalLogs, out int totalWarnings, out int totalErrors);
            snap.TotalLogCount = totalLogs;
            snap.TotalWarningCount = totalWarnings;
            snap.TotalErrorCount = totalErrors;
            snap.RecentLogs = logCollector.SnapshotEntries(120);
        }
    }
}
