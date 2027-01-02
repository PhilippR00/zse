using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode / UITK / URP regression suite for GitHub Issues #15..#34 (Pass 9).
    /// Covers Hub Co-op loadout formatting (#20), Loadout grid cell sizing (#21),
    /// Remote Co-op weapon-in-hand mounting (#22), Flashlight close-range dampening (#30),
    /// Low-HP Nano-Banana blood overlay (#32), and Downed/Dead ground camera pose (#34).
    /// </summary>
    [TestFixture]
    public sealed class Pass9IssuesRegressionPlayModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_pass9_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            ZseGameApp.DestroySingletonForTests();
            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch { }
            }
        }

        [UnityTest]
        public IEnumerator HubBunker_Issues20_21_CoopLoadoutTwoLineWeaponsAndReadableGridCells()
        {
            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null, "Missing ZseGameApp in Hub_Bunker.");
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Pass9Tester");
            app.Session.Profile.TryAddToStashAtomic("ammo_9mm", 60);
            app.Session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            Assert.That(app.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(app.TryPackItemToHubLoadout("ammo_9mm", 35, toSecureContainer: false), Is.True);
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(hubUi.Root.Q<Button>("enter-hub-button"));
            yield return null;

            // Issue #20: Co-op loadout summary shows ONLY stacked 2-line weapons (Melee + Firearm with mods, NO ammo/extras)
            ClickButton(hubUi.Root.Q<Button>("tab-coop"));
            yield return null;
            Label summary = hubUi.Root.Q<Label>("coop-host-loadout");
            Assert.That(summary, Is.Not.Null, "Missing #coop-host-loadout (Issue #20).");
            string[] lines = (summary.text ?? string.Empty).Split('\n');
            Assert.That(lines.Length, Is.EqualTo(2), $"Expected 2 stacked lines in Co-op loadout summary, got:\n{summary.text}");
            Assert.That(lines[0], Does.Contain("Brechstange"));
            Assert.That(lines[1], Does.Contain("Pistole"));
            Assert.That(summary.text, Does.Not.Contain("Schuss"));
            Assert.That(summary.text, Does.Not.Contain("Gegenmittel"));

            // Issue #21 / #112: Hub Loadout uses vertical weight-based Backpack list & 3-entry Secure Container (no legacy 2D grid/rotate UI)
            ClickButton(hubUi.Root.Q<Button>("tab-loadout"));
            sceneCtrl.PushStateToUi();
            yield return null;
            Assert.That(hubUi.Root.Q("hub-backpack-grid-frame"), Is.Null, "Legacy #hub-backpack-grid-frame must be removed.");
            Assert.That(hubUi.Root.Q("hub-secure-grid-frame"), Is.Null, "Legacy #hub-secure-grid-frame must be removed.");
            Assert.That(hubUi.Root.Q("hub-tile-rotate-btn"), Is.Null, "Legacy #hub-tile-rotate-btn must be removed.");
            Assert.That(hubUi.Root.Q("hub-loadout-weight-card"), Is.Not.Null, "Missing #hub-loadout-weight-card.");

            VisualElement bpList = hubUi.Root.Q("hub-backpack-list");
            Assert.That(bpList, Is.Not.Null, "Missing #hub-backpack-list.");
            Assert.That(hubUi.Root.Q("hub-secure-list"), Is.Not.Null, "Missing #hub-secure-list.");
            VisualElement row = bpList.Q(className: "hub-loadout-row");
            Assert.That(row, Is.Not.Null, "Expected packed 9mm ammo row in #hub-backpack-list.");
            Assert.That(row.resolvedStyle.height, Is.GreaterThanOrEqualTo(32f),
                $"Loadout list row too cramped ({row.resolvedStyle.height:F1}px < 32px).");
            Label qtyLbl = row.Q<Label>(className: "hub-loadout-row-qty");
            Assert.That(qtyLbl, Is.Not.Null, "Missing qty badge on packed ammo row.");
            Assert.That(qtyLbl.text, Is.EqualTo("x35"));

            Label bpBadge = hubUi.Root.Q<Label>("hub-backpack-cells-value");
            Label secBadge = hubUi.Root.Q<Label>("hub-secure-cells-value");
            Assert.That(bpBadge != null && bpBadge.text.Contains("POSTEN") && !bpBadge.text.Contains("/ 30"), Is.True,
                $"Expected weight-list backpack badge, got '{bpBadge?.text}'.");
            Assert.That(secBadge != null && secBadge.text.Contains("0 / 3 PLÄTZE") && !secBadge.text.Contains("/ 4"), Is.True,
                $"Expected 3-entry secure badge, got '{secBadge?.text}'.");
        }

        [UnityTest]
        public IEnumerator RaidMap01_Issues22_30_32_34_BloodOverlayFlashlightDampeningDownedCameraAndRemoteHandMount()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return null;
            yield return null;

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            ThirdPersonCapsuleController capsule = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(atmo, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(capsule, Is.Not.Null);

            // Issue #32: Nano-Banana Low-HP Blood Overlay resource loads cleanly & ramps visibly at 10/100 HP
            Texture2D bloodTex = Resources.Load<Texture2D>("Art/UI/T_UI_LowHpBloodOverlay");
            Assert.That(bloodTex, Is.Not.Null, "Missing Resources/Art/UI/T_UI_LowHpBloodOverlay.png (Issue #32).");
            Assert.That(hud.CurrentLowHpBloodOpacity, Is.LessThan(0.05f), "At full 100/100 HP blood overlay must be invisible.");

            coordinator.CombatBridge.CombatState.ApplyDamage(90); // drop to 10/100 HP
            yield return null;
            yield return null;
            Assert.That(hud.IsLowHpBloodOverlayVisible, Is.True, "At 10/100 HP blood overlay must be clearly visible (Issue #32).");
            Assert.That(hud.CurrentLowHpBloodOpacity, Is.GreaterThan(0.65f),
                $"At 10/100 HP blood overlay opacity must be strongly visible (>0.65), got {hud.CurrentLowHpBloodOpacity:F2} (Issue #32).");

            // Issue #30: Flashlight close-range dampening prevents white blowout when shining on a nearby surface at 1.6m
            if (!coordinator.Atmosphere.IsFlashlightOn)
            {
                Assert.That(coordinator.RequestToggleFlashlight(), Is.True);
            }
            yield return null;
            float openSpaceIntensity = atmo.PlayerFlashlight.intensity;
            Assert.That(openSpaceIntensity, Is.LessThanOrEqualTo(28.0f),
                $"Daytime flashlight base intensity must be calibrated <= 28 (got {openSpaceIntensity:F1} — Issue #30).");

            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.name = "Pass9FlashlightProximityBlocker";
            try
            {
                Transform flashTf = atmo.PlayerFlashlight.transform;
                blocker.transform.position = flashTf.position + flashTf.forward * 1.6f;
                blocker.transform.localScale = new Vector3(2.2f, 2.2f, 0.3f);
                Physics.SyncTransforms();

                for (int f = 0; f < 30; f++)
                {
                    yield return null;
                }

                Assert.That(atmo.CurrentFlashlightProximityScale, Is.LessThan(0.65f),
                    $"Close-range proximity dampening must attenuate flashlight at 1.6m (scale={atmo.CurrentFlashlightProximityScale:F2} — Issue #30).");
                Assert.That(atmo.PlayerFlashlight.intensity, Is.LessThan(openSpaceIntensity * 0.70f),
                    "Flashlight intensity must visibly soften at close range to prevent blown-out white characters (Issue #30).");
            }
            finally
            {
                UnityEngine.Object.Destroy(blocker);
            }

            // Issue #34: Downed & Dead camera lowers to ground height with dramatic Dutch roll (no longer standing upright!)
            Transform camTarget = capsule.transform.Find("CameraTarget");
            Assert.That(camTarget, Is.Not.Null, "Missing CameraTarget under PlayerRig.");
            float standingY = camTarget.localPosition.y;
            capsule.ApplyLifeStateCameraPose(PlayerLifeState.Downed, 0.5f, immediate: true);
            float downedY = camTarget.localPosition.y;
            Assert.That(downedY, Is.LessThan(standingY - 0.85f),
                $"Downed camera must lower close to ground (standing={standingY:F2}, downed={downedY:F2} — Issue #34).");

            capsule.ApplyLifeStateCameraPose(PlayerLifeState.Dead, 0.5f, immediate: true);
            float deadY = camTarget.localPosition.y;
            Assert.That(deadY, Is.LessThan(downedY - 0.14f),
                $"Dead camera must drop all the way to ground level (downed={downedY:F2}, dead={deadY:F2} — Issue #34).");
            capsule.ApplyLifeStateCameraPose(PlayerLifeState.Alive, 0.5f, immediate: true);

            // Issue #22: Remote Co-op SurvivorAppearanceRig mounts active melee OR firearm in hand (never both stowed on back)
            GameObject survPrefab = Resources.Load<GameObject>("Characters/Char_Survivor_Hub");
            if (survPrefab == null)
            {
                RaidAuthorityNetworkState netAuth = coordinator.GetComponent<RaidAuthorityNetworkState>();
                Assert.That(netAuth, Is.Not.Null);
            }
            if (survPrefab != null)
            {
                GameObject testAvatar = UnityEngine.Object.Instantiate(survPrefab, Vector3.zero, Quaternion.identity);
                try
                {
                    SurvivorAppearanceRig rig = testAvatar.GetComponent<SurvivorAppearanceRig>() ?? testAvatar.AddComponent<SurvivorAppearanceRig>();
                    rig.ApplyWeaponLoadout(true, "melee_crowbar", true, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor);
                    rig.SetHeldWeaponSlots(holdMeleeInHand: true, holdFirearmInHand: false);
                    yield return null;
                    Assert.That(rig.IsMeleeHeldInHand, Is.True, "Active melee weapon must mount in right hand on remote Co-op avatar (Issue #22).");
                    Assert.That(rig.IsFirearmHeldInHand, Is.False);

                    rig.SetHeldWeaponSlots(holdMeleeInHand: false, holdFirearmInHand: true);
                    yield return null;
                    Assert.That(rig.IsMeleeHeldInHand, Is.False);
                    Assert.That(rig.IsFirearmHeldInHand, Is.True, "Active firearm must mount in right hand on remote Co-op avatar (Issue #22).");
                }
                finally
                {
                    UnityEngine.Object.Destroy(testAvatar);
                }
            }
        }

        [UnityTest]
        public IEnumerator RaidMap01_Issue38_SprintDrainsLegStamina_StopsWhenEmpty_AndCoopHostDrainsRemoteClient()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return null;
            yield return null;

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController capsule = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = coordinator != null ? coordinator.CombatBridge : null;
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(capsule, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            float startStamina = combat.CombatState.CurrentMoveStamina;
            Assert.That(startStamina, Is.GreaterThan(50f));

            // 1. Solo / Host: simulated forward sprint must drain leg stamina and flip IsSprinting true.
            capsule.SetSimulatedInput(Vector2.up, sprint: true);
            for (int i = 0; i < 15; i++)
            {
                yield return null;
            }
            Assert.That(combat.CombatState.CurrentMoveStamina, Is.LessThan(startStamina - 0.5f),
                "Issue #38: Sprinting must drain MoveStamina (leg stamina) in Raid.");

            // 2. Drive leg stamina down via TickLocomotionAndTimers until empty -> sprint must stop and stay locked.
            int guard = 0;
            while (combat.TickLocomotionAndTimers(0.1, isMoving: true, wantsSprint: true) && guard++ < 120)
            {
            }
            Assert.That(guard, Is.LessThan(120), "Issue #38: Sprint must end once MoveStamina runs out.");
            Assert.That(combat.CombatState.IsSprinting, Is.False);
            Assert.That(combat.CombatState.CurrentMoveStamina, Is.LessThan(combat.Config.SprintMinStaminaToStart));
            capsule.ClearSimulatedInput();

            // 3. Co-op Client prediction (isolated PlayerCombatState): must also drain and stop, never infinite sprint.
            var clientPredicted = new PlayerCombatState(combat.Config);
            int clientTicks = 0;
            while (clientPredicted.TickLocomotionPrediction(0.1, isMoving: true, wantsSprint: true) && clientTicks++ < 120)
            {
            }
            Assert.That(clientTicks, Is.LessThan(120), "Issue #38: Co-op client prediction must stop sprinting when empty.");
            Assert.That(clientPredicted.IsSprinting, Is.False);

            // 4. Co-op Host-authoritative remote leg stamina drains when sprint intent is reported.
            const ulong remoteClientId = 77UL;
            Vector3 pos = capsule.FootWorldPosition + new Vector3(2f, 0f, 0f);
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteClientId, "John", "melee_crowbar", "gun_pistol_9mm", "ammo_9mm",
                WeaponAttachmentFlags.None, 24, true, true, pos);
            CoopRaidParticipantState remote = coordinator.ParticipantSystem.GetParticipant(remoteClientId);
            Assert.That(remote, Is.Not.Null);
            float remoteStart = remote.LegStamina;
            for (int i = 0; i < 20; i++)
            {
                coordinator.ParticipantSystem.ReportLocomotionIntent(remoteClientId, sprintRequested: true);
                coordinator.ParticipantSystem.TickRemoteLegStamina(coordinator.LocalClientId, 0.05, combat.Config);
            }
            Assert.That(remote.LegStamina, Is.LessThan(remoteStart - 10f),
                "Issue #38: Host must authoritatively drain remote Co-op client LegStamina from reported sprint intent.");
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null, "Expected UI Toolkit Button was null.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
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
}
