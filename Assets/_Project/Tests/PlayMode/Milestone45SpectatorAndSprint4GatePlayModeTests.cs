using System;
using System.Collections;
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
    /// M4.5 Host/Client Spectator Mode, Target Cycling, Two-Step Host Abort, and Squad Completion PlayMode Tests.
    /// Strict [UnityTearDown] ensures netcode list_worlds == [] after every test.
    /// </summary>
    [TestFixture]
    public sealed class Milestone45SpectatorAndSprint4GatePlayModeTests
    {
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
        public IEnumerator HostFinishesWhileClientsAlive_EntersSpectator_CyclesAndAutoSwitches_UntilSquadDone()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidAuthorityNetworkState netState = coordinator.GetComponent<RaidAuthorityNetworkState>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            NetworkManager nm = UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(netState, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(nm, Is.Not.Null);

            if (!nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True);
                yield return null;
            }

            Vector3 basePos = coordinator.PlayerController != null
                ? coordinator.PlayerController.transform.position
                : coordinator.transform.position;

            const ulong clientElena = 42UL;
            const ulong clientMarkus = 55UL;
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                clientElena,
                "Elena",
                "melee_combat_knife",
                "gun_carbine_556",
                "ammo_556",
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic,
                36,
                true,
                true,
                basePos + new Vector3(4f, 0f, 2f));
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                clientMarkus,
                "Markus",
                "melee_fire_axe",
                "gun_shotgun_12g",
                "ammo_12g",
                WeaponAttachmentFlags.ExtendedMagazine,
                16,
                true,
                true,
                basePos + new Vector3(-4f, 0f, 3f));

            netState.ApplyValidatedClientPoseOnServer(clientElena, basePos + new Vector3(4f, 0f, 2f), 90f, true, true, "Elena");
            netState.ApplyValidatedClientPoseOnServer(clientMarkus, basePos + new Vector3(-4f, 0f, 3f), 180f, true, true, "Markus");
            netState.PushAuthoritativeState();
            yield return null;

            // Host dies -> must enter Spectator Mode WITHOUT aborting raid for Elena & Markus!
            Assert.That(coordinator.RequestCompleteDeath(RaidOutcome.Died), Is.True);
            yield return null;
            yield return null;

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid), "Host must stay in raid scene while teammates remain Alive.");
            Assert.That(coordinator.IsSpectating, Is.True);
            Assert.That(coordinator.SpectatorCamera, Is.Not.Null);
            Assert.That(coordinator.SpectatorCamera.IsSpectating, Is.True);
            Assert.That(coordinator.SpectatorState.ObservedClientId, Is.EqualTo(clientElena));
            Assert.That(coordinator.PlayerController.enabled, Is.False);
            Assert.That(coordinator.CombatBridge.enabled, Is.False);
            if (coordinator.CombatBridge.ActiveWeaponPivot != null)
            {
                Assert.That(coordinator.CombatBridge.ActiveWeaponPivot.gameObject.activeSelf, Is.False, "FP weapon pivot must be hidden while spectating.");
            }

            Assert.That(hud.IsSpectatorCardVisible, Is.True);
            Assert.That(hud.CurrentSpectatorTargetName, Is.EqualTo("Elena"));
            Assert.That(hud.CurrentSpectatorLifeStateText, Is.EqualTo("AKTIV"));
            Assert.That(hud.CurrentSpectatorWeaponText, Does.Contain("Karabiner").IgnoreCase);
            Assert.That(hud.IsSpectatorModBadgeVisible(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(hud.IsSpectatorModBadgeVisible(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(hud.IsSpectatorHostPanelVisible, Is.True);
            Assert.That(hud.IsSpectatorClientLeaveButtonVisible, Is.False);

            // Issue #39: Prev/Next cycle buttons & target index are visible with 2 active teammates
            Assert.That(hud.IsSpectatorCycleButtonsVisible, Is.True);
            Assert.That(hud.CurrentSpectatorTargetIndexText, Is.EqualTo("1 / 2"));

            // Cycle target (+1) -> switches smoothly to Markus
            coordinator.CycleSpectatorTarget(1);
            yield return null;
            Assert.That(coordinator.SpectatorState.ObservedClientId, Is.EqualTo(clientMarkus));
            Assert.That(hud.CurrentSpectatorTargetName, Is.EqualTo("Markus"));
            Assert.That(hud.CurrentSpectatorTargetIndexText, Is.EqualTo("2 / 2"));

            // Cycle target (-1) -> back to Elena (and stays on Elena across lifecycle tick)
            coordinator.CycleSpectatorTarget(-1);
            coordinator.EvaluateSpectatorLifecycleHost();
            yield return null;
            Assert.That(coordinator.SpectatorState.ObservedClientId, Is.EqualTo(clientElena));
            Assert.That(hud.CurrentSpectatorTargetIndexText, Is.EqualTo("1 / 2"));

            // Cycle target (+1) -> back to Markus before Markus dies
            coordinator.CycleSpectatorTarget(1);
            yield return null;
            Assert.That(coordinator.SpectatorState.ObservedClientId, Is.EqualTo(clientMarkus));

            // Markus dies -> auto-switch immediately back to Elena & hide cycle buttons for single remaining target
            coordinator.ParticipantSystem.MarkDead(clientMarkus, RaidOutcome.Died);
            coordinator.EvaluateSpectatorLifecycleHost();
            yield return null;
            Assert.That(coordinator.IsSpectating, Is.True);
            Assert.That(coordinator.SpectatorState.ObservedClientId, Is.EqualTo(clientElena));
            Assert.That(hud.IsSpectatorCycleButtonsVisible, Is.False);

            // Elena extracts -> ALL squad members finished -> smoothly transitions into Squad Completion Summary!
            coordinator.ApplyClientExtractOnHost(clientElena);
            coordinator.EvaluateSpectatorLifecycleHost();
            yield return null;

            Assert.That(coordinator.IsSpectating, Is.False);
            Assert.That(coordinator.SpectatorCamera.IsSpectating, Is.False);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(hud.IsSpectatorCardVisible, Is.False);
        }

        [UnityTest]
        public IEnumerator HostEmergencyAbort_RequiresExplicitTwoStepConfirmation()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            NetworkManager nm = UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            if (!nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True);
                yield return null;
            }

            Vector3 basePos = coordinator.PlayerController != null
                ? coordinator.PlayerController.transform.position
                : coordinator.transform.position;
            const ulong clientElena = 42UL;
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                clientElena,
                "Elena",
                "melee_crowbar",
                "gun_pistol_9mm",
                "ammo_9mm",
                WeaponAttachmentFlags.None,
                24,
                true,
                true,
                basePos + new Vector3(3f, 0f, 0f));

            Assert.That(coordinator.RequestCompleteExtraction(false), Is.True);
            yield return null;

            Assert.That(coordinator.IsSpectating, Is.True);
            Assert.That(coordinator.SpectatorState.HostEmergencyAbortArmed, Is.False);

            // Step 1: Arm emergency abort with warning -> stays in raid
            HostEmergencyAbortStepResult step1 = coordinator.HandleSpectatorHostEmergencyAbortRequested();
            yield return null;
            Assert.That(step1, Is.EqualTo(HostEmergencyAbortStepResult.Armed));
            Assert.That(coordinator.SpectatorState.HostEmergencyAbortArmed, Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(hud.IsSpectatorHostAbortWarningVisible, Is.True);

            // Step 2: Confirm abort -> transitions cleanly to RaidSummary
            HostEmergencyAbortStepResult step2 = coordinator.HandleSpectatorHostEmergencyAbortRequested();
            yield return null;
            Assert.That(step2, Is.EqualTo(HostEmergencyAbortStepResult.Confirmed));
            Assert.That(coordinator.IsSpectating, Is.False);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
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
    /// Isolated UITK PlayMode tests for Spectator HUD (Client early-leave button, Host 2-step abort UI,
    /// Name/HP/LifeState/Weapon+Mod badges). Kept strictly separate from LoadSceneAsync tests.
    /// </summary>
    [TestFixture]
    public sealed class Milestone45SpectatorHudUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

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
        public IEnumerator SpectatorHud_DisplaysObservedPlayerAndRoleControls_ForClientAndHost()
        {
            _camGo = new GameObject("M45SpectatorHudCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("M45SpectatorHudTest");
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
            pr.sortingOrder = 500;
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            bool clientLeaveClicked = false;
            bool hostAbortClicked = false;
            hud.SpectatorLeaveRequested += () => clientLeaveClicked = true;
            hud.SpectatorHostEmergencyAbortRequested += () => hostAbortClicked = true;

            // 1. Client Spectator HUD -> shows ZURÜCK ZUM BUNKER button & Downed/Weapon+Mod badges
            hud.SetHudVisible(true);
            hud.SetSpectatorStatus(
                isSpectating: true,
                isHost: false,
                hostAbortArmed: false,
                observedDisplayName: "Elena",
                observedHp: 45,
                observedMaxHp: 100,
                observedLifeState: PlayerLifeState.Downed,
                observedWeaponDisplayName: "5.56 Karabiner",
                observedAttachments: WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.TacticalLight);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(hud.IsSpectatorCardVisible, Is.True);
            Assert.That(hud.CurrentSpectatorTargetName, Is.EqualTo("Elena"));
            Assert.That(hud.CurrentSpectatorLifeStateText, Is.EqualTo("AM BODEN"));
            Assert.That(hud.CurrentSpectatorWeaponText, Is.EqualTo("5.56 Karabiner"));
            Assert.That(hud.IsSpectatorModBadgeVisible(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(hud.IsSpectatorModBadgeVisible(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(hud.IsSpectatorModBadgeVisible(WeaponAttachmentFlags.TacticalLight), Is.True);
            Assert.That(hud.IsSpectatorClientLeaveButtonVisible, Is.True);
            Assert.That(hud.IsSpectatorHostPanelVisible, Is.False);

            Button leaveBtn = rootVisualElement.Q<Button>("spectator-client-leave-button");
            Assert.That(leaveBtn, Is.Not.Null);
            simulate.Click(leaveBtn);
            simulate.FrameUpdate();
            Assert.That(clientLeaveClicked, Is.True);

            // 2. Host Spectator HUD -> shows Host waiting panel + 2-step emergency abort button
            hud.SetSpectatorStatus(
                isSpectating: true,
                isHost: true,
                hostAbortArmed: true,
                observedDisplayName: "Markus",
                observedHp: 80,
                observedMaxHp: 100,
                observedLifeState: PlayerLifeState.Alive,
                observedWeaponDisplayName: "9mm Maschinenpistole",
                observedAttachments: WeaponAttachmentFlags.ExtendedMagazine);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(hud.CurrentSpectatorLifeStateText, Is.EqualTo("AKTIV"));
            Assert.That(hud.IsSpectatorClientLeaveButtonVisible, Is.False);
            Assert.That(hud.IsSpectatorHostPanelVisible, Is.True);
            Assert.That(hud.IsSpectatorHostAbortWarningVisible, Is.True);

            Button abortBtn = rootVisualElement.Q<Button>("spectator-host-abort-button");
            Assert.That(abortBtn, Is.Not.Null);
            Assert.That(abortBtn.text, Is.EqualTo("JETZT ENDGÜLTIG ABBRECHEN"));
            simulate.Click(abortBtn);
            simulate.FrameUpdate();
            Assert.That(hostAbortClicked, Is.True);

            // 3. Issue #39: Prev/Next spectator target buttons appear for >= 2 targets and fire -1 / +1
            int lastCycleDir = 0;
            hud.SpectatorCycleTargetRequested += dir => lastCycleDir = dir;
            hud.SetSpectatorTargetCycleInfo(1, 2);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(hud.IsSpectatorCycleButtonsVisible, Is.True);
            Assert.That(hud.CurrentSpectatorTargetIndexText, Is.EqualTo("1 / 2"));

            Button nextBtn = rootVisualElement.Q<Button>("spectator-next-button");
            Button prevBtn = rootVisualElement.Q<Button>("spectator-prev-button");
            Assert.That(nextBtn, Is.Not.Null);
            Assert.That(prevBtn, Is.Not.Null);
            simulate.Click(nextBtn);
            simulate.FrameUpdate();
            Assert.That(lastCycleDir, Is.EqualTo(1));
            simulate.Click(prevBtn);
            simulate.FrameUpdate();
            Assert.That(lastCycleDir, Is.EqualTo(-1));

            hud.SetSpectatorTargetCycleInfo(1, 1);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(hud.IsSpectatorCycleButtonsVisible, Is.False);
        }
    }
}
