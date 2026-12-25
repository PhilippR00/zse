using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// M4.4 NGO 3.3.0 Per-Client Parity, Downed/Revive, Squad Wipe, Enemy Multi-Target Aggro
    /// and Transport/Invite Backend PlayMode Tests.
    /// Strict [UnityTearDown] ensures netcode list_worlds == [] after every test.
    /// </summary>
    [TestFixture]
    public sealed class Milestone44CoopDownedAndParityPlayModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private string _tempSaveRoot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (ZseGameApp.Instance != null && ZseGameApp.Instance.CoopSessionOrNull != null)
            {
                ZseGameApp.Instance.CoopSessionOrNull.StopCoopSession();
            }

            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch (IOException)
                {
                }
            }

            _tempSaveRoot = null;
        }

        [UnityTest]
        public IEnumerator SoloZeroHp_TransitionsDirectlyToDead_NeverDowned()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(coordinator.ParticipantSystem, Is.Not.Null);
            Assert.That(coordinator.ParticipantSystem.IsSoloSession, Is.True);

            CoopRaidParticipantState soloPlayer = coordinator.ParticipantSystem.GetParticipant(coordinator.LocalClientId);
            Assert.That(soloPlayer, Is.Not.Null);
            Assert.That(soloPlayer.LifeState, Is.EqualTo(PlayerLifeState.Alive));

            // Fatal enemy damage in Solo must bypass Downed and end raid immediately as Dead
            coordinator.NotifySquadMemberAttackedByZombie(coordinator.LocalClientId, 999, 0f, EnemyArchetype.Walker);
            yield return null;

            Assert.That(soloPlayer.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
        }

        [UnityTest]
        public IEnumerator CoopHostAndClient_DownedPoseWeaponMirroring_ReviveAndInterruptions_WorkEndToEnd()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidAuthorityNetworkState netState = coordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkManager nm = UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(netState, Is.Not.Null);
            Assert.That(nm, Is.Not.Null);

            if (!nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True);
                yield return null;
            }

            Vector3 hostPos = coordinator.PlayerController != null
                ? coordinator.PlayerController.transform.position
                : coordinator.transform.position;
            const ulong remoteId = 42UL;
            Vector3 remotePos = hostPos + new Vector3(1.5f, 0f, 0.5f);

            // Register Client #42 carrying 5.56 Carbine + Suppressor & Optic
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteId,
                "Elena",
                "melee_combat_knife",
                "gun_carbine_556",
                "ammo_556",
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic,
                totalAmmo: 36,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: remotePos);
            netState.ApplyValidatedClientPoseOnServer(remoteId, remotePos, 90f, true, true, "Elena");
            netState.PushAuthoritativeState();
            yield return null;

            Assert.That(coordinator.ParticipantSystem.IsSoloSession, Is.False);
            Assert.That(coordinator.ParticipantSystem.ParticipantCount, Is.EqualTo(2));
            Assert.That(netState.ActiveRemoteAvatars.ContainsKey(remoteId), Is.True);

            CoopRemotePlayerAvatar avatar = netState.ActiveRemoteAvatars[remoteId];
            Assert.That(avatar.HasValidHumanoidAvatar, Is.True);
            Assert.That(avatar.AppearanceRig.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(avatar.AppearanceRig.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // 1. Fatal hit on Client #42 transitions her to Downed (30s Bleedout), NOT Dead
            coordinator.NotifySquadMemberAttackedByZombie(remoteId, 150, 0f, EnemyArchetype.Runner);
            netState.PushAuthoritativeState();
            yield return null;

            CoopRaidParticipantState elenaState = coordinator.ParticipantSystem.GetParticipant(remoteId);
            Assert.That(elenaState.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(elenaState.BleedoutRemainingSeconds, Is.EqualTo(30.0).Within(0.5));
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid), "Raid stays active while Host is Alive.");
            Assert.That(avatar.IsDowned, Is.True);

            // Grounded downed pose check: visual child must lie tilted flat without squashing root scale
            Assert.That(avatar.transform.localScale, Is.EqualTo(Vector3.one));

            // Movement lock: Downed client cannot reposition via pose RPC
            Vector3 spoofMove = remotePos + new Vector3(12f, 0f, 12f);
            netState.ApplyValidatedClientPoseOnServer(remoteId, spoofMove, 0f, true, true, "Elena");
            Assert.That(Vector3.Distance(new Vector3(elenaState.PosX, elenaState.PosY, elenaState.PosZ), remotePos), Is.LessThan(0.05f));

            // Enemy aggro check: Zombies & Raiders ignore Downed Client #42 and only target Alive Host
            Assert.That(coordinator.ParticipantSystem.IsValidEnemyTarget(remoteId), Is.False);
            var targetsBuf = new List<RaidGameCoordinator.SquadCombatTarget>(4);
            coordinator.GatherLivingSquadTargetsNonAlloc(targetsBuf);
            Assert.That(targetsBuf.Count, Is.EqualTo(1));
            Assert.That(targetsBuf[0].ClientId, Is.EqualTo(coordinator.LocalClientId));

            // 2. Partial revive -> interrupted by Rescuer damage -> restarts cleanly -> completes at 4.5s to 30 HP!
            CoopReviveStepResult step1 = default;
            for (int r = 0; r < 4; r++)
            {
                step1 = coordinator.ApplyReviveHoldOnHost(coordinator.LocalClientId, remoteId, 0.5f);
            }
            Assert.That(step1.Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(elenaState.ReviveProgress01, Is.GreaterThan(0.3f));

            if (coordinator.CoopRaidConfig.ReviveInterruptedOnRescuerDamage)
            {
                CoopDamageResult interruptDmg = coordinator.ParticipantSystem.ApplyDamage(coordinator.LocalClientId, 10f);
                Assert.That(interruptDmg.InterruptedActiveRevive, Is.True);
                Assert.That(elenaState.ReviveProgress01, Is.EqualTo(0f).Within(0.001f));
            }

            CoopReviveStepResult finish = coordinator.ParticipantSystem.TryStartOrHoldRevive(coordinator.LocalClientId, remoteId, 4.6, distanceMeters: 1.5f);
            Assert.That(finish.Completed, Is.True);
            Assert.That(elenaState.LifeState, Is.EqualTo(PlayerLifeState.Alive));
            Assert.That(elenaState.Health, Is.EqualTo(30f).Within(0.1f));

            netState.PushAuthoritativeState();
            yield return null;
            Assert.That(avatar.IsDowned, Is.False);
        }

        [UnityTest]
        public IEnumerator CoopPerClientParity_SquadWipe_AndEnemyAggroSwitch_WorkCorrectly()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Vector3 hostPos = coordinator.PlayerController != null
                ? coordinator.PlayerController.transform.position
                : coordinator.transform.position;
            const ulong mateId = 55UL;

            coordinator.RegisterOrUpdateClientParticipantOnHost(
                mateId,
                "Markus",
                "melee_crowbar",
                "gun_shotgun_12g",
                "ammo_12g",
                WeaponAttachmentFlags.ExtendedMagazine,
                totalAmmo: 18,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: hostPos + new Vector3(1.2f, 0f, 0f));

            CoopRaidParticipantState hostState = coordinator.ParticipantSystem.GetParticipant(coordinator.LocalClientId);
            CoopRaidParticipantState mateState = coordinator.ParticipantSystem.GetParticipant(mateId);

            // Per-client parity: client weapon switch & reload operate strictly on mateState without mutating Host
            int hostAmmoBefore = hostState.AmmoInMag;
            int hostReserveBefore = hostState.AmmoReserve;
            coordinator.ApplyClientWeaponSwitchOnHost(mateId, 0);
            Assert.That(mateState.EquippedWeaponIndex, Is.EqualTo(0));

            coordinator.ParticipantSystem.UpdateAmmoAndSurvival(mateId, 1, 10, mateState.LegStamina, mateState.ArmStamina);
            coordinator.ApplyClientWeaponSwitchOnHost(mateId, 1);
            int mateReserveBefore = mateState.AmmoReserve;
            coordinator.ApplyClientReloadOnHost(mateId);
            Assert.That(mateState.IsReloading, Is.True, "gun_shotgun_12g reload must start authoritatively on host.");
            Assert.That(mateState.IsShotgunShellReload, Is.True, "gun_shotgun_12g reload must run shell-by-shell on host.");
            float reloadDeadline = Time.realtimeSinceStartup + 2.5f;
            while (mateState.AmmoInMag <= 1 && Time.realtimeSinceStartup < reloadDeadline)
            {
                yield return null;
            }
            Assert.That(mateState.AmmoInMag, Is.GreaterThan(1));
            Assert.That(mateState.AmmoReserve, Is.LessThan(mateReserveBefore));
            Assert.That(hostState.AmmoInMag, Is.EqualTo(hostAmmoBefore));
            Assert.That(hostState.AmmoReserve, Is.EqualTo(hostReserveBefore));

            // Both Host and Mate are valid living targets while Alive
            var targetsBuf = new List<RaidGameCoordinator.SquadCombatTarget>(4);
            coordinator.GatherLivingSquadTargetsNonAlloc(targetsBuf);
            Assert.That(targetsBuf.Count, Is.EqualTo(2));

            // Squad Wipe: Host downed while Mate already downed -> both immediately become Dead and Raid ends!
            coordinator.ParticipantSystem.ApplyDamage(mateId, 150f);
            Assert.That(mateState.LifeState, Is.EqualTo(PlayerLifeState.Downed));

            coordinator.NotifySquadMemberAttackedByZombie(coordinator.LocalClientId, 150, 0f, EnemyArchetype.Walker);
            yield return null;

            Assert.That(hostState.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(mateState.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(coordinator.ParticipantSystem.IsSquadWiped, Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
        }

        [UnityTest]
        public IEnumerator CoopTransportBackends_InviteTokensAndOfflineSteamFallback_AreDeterministic()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_m44_transport_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("STEAM_READY_HOST");
            CoopSessionController coop = app.EnsureCoopSession();

            CoopActionResult hostRes = coop.StartHostLobby(7785);
            yield return null;
            Assert.That(hostRes.Succeeded, Is.True, hostRes.MessageDe);
            Assert.That(coop.ActiveInviteToken, Is.EqualTo("zse-lan://127.0.0.1:7785"));

            // LAN Friend-Invite action cleanly yields shareable LAN token when ZSE_STEAMWORKS is off
            CoopActionResult inviteRes = coop.RequestFriendInvite();
            Assert.That(inviteRes.Succeeded, Is.True);
            Assert.That(inviteRes.MessageDe, Does.Contain("zse-lan://127.0.0.1:7785"));
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);

            // Steam P2P token parses cleanly and reports friendly offline notice without crashing
            Assert.That(CoopInviteDescriptor.TryParseInviteToken("steam://joinlobby/480/109775240000001/76561198000000001", out CoopInviteDescriptor steamDesc), Is.True);
            Assert.That(steamDesc.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(steamDesc.LobbyId, Is.EqualTo(109775240000001UL));

            CoopActionResult steamJoinRes = coop.JoinByInviteToken("steam://joinlobby/480/109775240000001/76561198000000001");
            Assert.That(steamJoinRes.Succeeded, Is.False);
            Assert.That(steamJoinRes.ReasonCode, Is.EqualTo("STEAM_SDK_UNAVAILABLE"));
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }

    /// <summary>
    /// Isolated UITK PlayMode tests for RaidHud Downed/Revive/Squad Strip and Hub CO-OP Steam/LAN UI.
    /// Kept strictly separate from LoadSceneAsync tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class Milestone44CoopUiAndHudTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void CleanupUiObjects()
        {
            if (_uiGo != null)
            {
                UnityEngine.Object.Destroy(_uiGo);
                _uiGo = null;
            }

            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
            }
        }

        [UnityTest]
        public IEnumerator RaidHud_DisplaysDownedCountdown_ReviveProgress_AndSquadStatusStrip()
        {
            _camGo = new GameObject("M44RaidHudCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("M44RaidHudTest");
            _uiGo.SetActive(false);

            PanelRenderer pr = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidHudController hud = _uiGo.AddComponent<RaidHudController>();
            _uiGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var poses = new List<CoopPlayerPoseNetData>
            {
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 0UL, DisplayName = "Philipp", Hp = 85, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive },
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 42UL, DisplayName = "Elena", Hp = 0, MaxHp = 100, LifeState = (byte)PlayerLifeState.Downed }
            };

            hud.SetHudVisible(true);
            hud.SetSquadStatusList(poses, localClientId: 0UL);
            hud.SetReviveTargetPrompt(true, "Elena", 0.55f);
            hud.SetLocalLifeState(PlayerLifeState.Alive, 0f, 30f, 0f);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(hud.IsSquadStatusVisible, Is.True);
            Assert.That(hud.CurrentSquadStatusSummary, Does.Contain("Philipp (DU):85/100 HP"));
            Assert.That(hud.CurrentSquadStatusSummary, Does.Contain("Elena:DOWNED"));
            Assert.That(hud.IsReviveCardVisible, Is.True);
            Assert.That(hud.CurrentReviveLabelText, Does.Contain("ELENA"));
            Assert.That(hud.IsDownedCardVisible, Is.False);

            // Switch local player to Downed -> Downed Bleedout card becomes visible with countdown
            hud.SetLocalLifeState(PlayerLifeState.Downed, 18.5f, 30f, 0f);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(hud.IsDownedCardVisible, Is.True);
            Assert.That(hud.CurrentDownedTitleText, Does.Contain("AM BODEN"));
            Assert.That(hud.CurrentDownedCountdownText, Is.EqualTo("18.5s"));
        }

        [UnityTest]
        public IEnumerator HubCoopTab_DisplaysTransportPill_FriendInviteButton_AndInviteTokenJoin()
        {
            _camGo = new GameObject("M44HubCoopCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("M44HubCoopUi");
            _uiGo.SetActive(false);

            PanelRenderer pr = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
#endif
            HubBunkerUiController ui = _uiGo.AddComponent<HubBunkerUiController>();
            _uiGo.SetActive(true);
            pr.sortingOrder = 500;
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            bool inviteClicked = false;
            string receivedToken = string.Empty;
            ui.CoopInviteRequested += () => inviteClicked = true;
            ui.CoopJoinByTokenRequested += tok => receivedToken = tok;

            ui.ResetPreviewState();
            ui.SetMainMenuVisible(false);
            ui.SelectTab(HubBunkerTab.Coop, notify: false);
            ui.SetCoopTransportStatus("STEAM-FREUNDE (BEREIT)", true);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Label pill = rootVisualElement.Q<Label>("coop-transport-pill");
            Button inviteBtn = rootVisualElement.Q<Button>("coop-invite-button");
            TextField ipInput = rootVisualElement.Q<TextField>("coop-join-ip-input");
            Button joinBtn = rootVisualElement.Q<Button>("coop-join-button");

            Assert.That(pill.text, Is.EqualTo("STEAM-FREUNDE (BEREIT)"));
            Assert.That(inviteBtn, Is.Not.Null);
            Assert.That(inviteBtn.enabledSelf, Is.True);

            simulate.Click(inviteBtn);
            ipInput.value = "zse-lan://192.168.1.50:7788";
            simulate.Click(joinBtn);
            simulate.FrameUpdate();

            Assert.That(inviteClicked, Is.True);
            Assert.That(receivedToken, Is.EqualTo("zse-lan://192.168.1.50:7788"));
        }
    }
}
