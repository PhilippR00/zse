using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression PlayMode tests for:
    ///   - Issue #228: Firearms sub-tabs count only Grundlagen + their own weapon specialization track.
    ///   - Issue #237: First-person Unarmed fists ([3] Fäuste) animate smoothly across idle, walk, sprint, crouch, and punch recovery.
    /// </summary>
    public sealed class SkillTrackUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        [UnityTest]
        public IEnumerator Issue228_FirearmsSubTabs_ShowTrackSpecificPoints_WhileMainTabKeepsTotal()
        {
            var (camGo, hubGo, ui, pr) = CreateHubUi();
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("TrackTester", itemsCfg, new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);
            session.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(20));

            // Reproduce exact #228 setup: 5 Grundlagen + 8 9mm = 13 total Firearms
            for (int i = 0; i < 4; i++) Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_firearms_sightline", csCfg).Succeeded, Is.True);
            for (int i = 0; i < 4; i++) Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_cqb_9mm_basics", csCfg).Succeeded, Is.True);
            for (int i = 0; i < 3; i++) Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_cqb_9mm_rapid", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_capstone_9mm_operator", csCfg).Succeeded, Is.True);

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();

            // Overall Firearms tab & branch summary pill keep total 13
            Assert.That(rootVisualElement.Q<Button>("skill-tab-firearms").text, Is.EqualTo("FEUERWAFFEN (13)"));
            Assert.That(rootVisualElement.Q<Label>("char-branch-summary-pill").text, Is.EqualTo("FEUERWAFFEN: 13 PKT"));

            // 9mm sub-tab sees 13 (5 Grundlagen + 8 9mm)
            ClickButton(rootVisualElement.Q<Button>("skill-filter-9mm"));
            simulate.FrameUpdate();
            AssertTierHeader("skill-tier-header-2", "(13/3 · OFFEN)", "OFFEN");
            AssertTierHeader("skill-tier-header-3", "(13/7 · OFFEN)", "OFFEN");
            AssertTierHeader("skill-tier-header-4", "(13/12 · OFFEN)", "OFFEN");

            // 12G sub-tab MUST see only 5 (5 Grundlagen + 0 12G): Tier II open, Tier III & IV locked
            ClickButton(rootVisualElement.Q<Button>("skill-filter-12g"));
            simulate.FrameUpdate();
            AssertTierHeader("skill-tier-header-2", "(5/3 · OFFEN)", "OFFEN");
            AssertTierHeader("skill-tier-header-3", "(5/7)", "GESPERRT");
            AssertTierHeader("skill-tier-header-4", "(5/12)", "GESPERRT");

            Button shotgunTier2 = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics");
            Button shotgunTier3 = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_choke");
            Button shotgunTier4 = rootVisualElement.Q<Button>("skill-learn-skill_capstone_12g_breacher");
            Assert.That(shotgunTier2.enabledSelf, Is.True);
            Assert.That(shotgunTier3.enabledSelf, Is.False);
            Assert.That(shotgunTier3.text, Is.EqualTo("AB 7 PKT IM BAUM (5/7)"));
            Assert.That(shotgunTier4.enabledSelf, Is.False);
            Assert.That(shotgunTier4.text, Is.EqualTo("AB 12 PKT IM BAUM (5/12)"));

            // 5.56 and DMR/SNIPER also see only 5
            ClickButton(rootVisualElement.Q<Button>("skill-filter-556"));
            simulate.FrameUpdate();
            AssertTierHeader("skill-tier-header-3", "(5/7)", "GESPERRT");
            AssertTierHeader("skill-tier-header-4", "(5/12)", "GESPERRT");

            ClickButton(rootVisualElement.Q<Button>("skill-filter-precision"));
            simulate.FrameUpdate();
            AssertTierHeader("skill-tier-header-3", "(5/7)", "GESPERRT");
            AssertTierHeader("skill-tier-header-4", "(5/12)", "GESPERRT");

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private void AssertTierHeader(string headerName, string expectedCounterFragment, string expectedBadge)
        {
            VisualElement header = rootVisualElement.Q(headerName);
            Assert.That(header, Is.Not.Null, $"Missing tier header '{headerName}'.");
            Label title = header.Q<Label>(className: "skill-tier-header-title");
            Label badge = header.Q<Label>(className: "skill-tier-header-badge");
            Assert.That(title, Is.Not.Null);
            Assert.That(badge, Is.Not.Null);
            Assert.That(title.text, Does.Contain(expectedCounterFragment));
            Assert.That(badge.text, Is.EqualTo(expectedBadge));
        }

        private static (GameObject camGo, GameObject hubGo, HubBunkerUiController ui, PanelRenderer pr) CreateHubUi()
        {
            var camGo = new GameObject("Issue228UiTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;

            var hubGo = new GameObject("Issue228HubUiTest");
            hubGo.SetActive(false);
            PanelRenderer pr = hubGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = hubGo.AddComponent<HubBunkerUiController>();
            hubGo.SetActive(true);
            return (camGo, hubGo, ui, pr);
        }

        private void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Expected UI Toolkit button was null.");
            Assert.That(button.enabledSelf, Is.True, $"Button '{button.name}' is disabled.");
            ScrollView scrollView = button.GetFirstAncestorOfType<ScrollView>();
            if (scrollView != null)
            {
                scrollView.ScrollTo(button);
                simulate.FrameUpdate();
            }
            simulate.Click(button);
        }
    }

    [TestFixture]
    public sealed class FpUnarmedBobPlayModeTests
    {
        [UnityTest]
        public IEnumerator Issue237_UnarmedFists_AnimateIdleWalkSprintCrouchAndRecoverAfterPunch()
        {
            var camTarget = new GameObject("Issue237CamTarget");
            var cam = camTarget.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            var pivot = new GameObject("Issue237WeaponPivot");
            pivot.transform.SetParent(camTarget.transform, false);
            var arms = pivot.AddComponent<FpWeaponArmsController>();

            try
            {
                arms.BindToUnarmedFists();
                yield return null;

                Assert.That(arms.HasValidRig, Is.True);
                Assert.That(arms.IsUnarmedFistsMode, Is.True);

                Vector3 rBase = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Vector3 lBase = camTarget.transform.InverseTransformPoint(arms.LeftHandWorldPosition);

                // 1. Subtle idle breathing moves hands gently without drifting across repeated solves
                arms.SetUnarmedLocomotionMotion(Mathf.PI * 0.5f, 0f, 0f, 0f, 0f, 1f);
                arms.SolveArmsNow(0f);
                Vector3 rIdle = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Assert.That(Vector3.Distance(rIdle, rBase), Is.GreaterThan(0.004f));
                Assert.That(Vector3.Distance(rIdle, rBase), Is.LessThan(0.03f));

                Vector3 rIdleWorld = arms.RightHandWorldPosition;
                for (int i = 0; i < 6; i++) arms.SolveArmsNow(0f);
                Assert.That(Vector3.Distance(arms.RightHandWorldPosition, rIdleWorld), Is.LessThan(0.001f));

                // 2. Walking produces clearly visible counter-phase L/R swing in camera Z
                arms.SetUnarmedLocomotionMotion(0f, Mathf.PI * 0.5f, 1f, 0f, 0f, 1f);
                arms.SolveArmsNow(0f);
                Vector3 rWalk = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Vector3 lWalk = camTarget.transform.InverseTransformPoint(arms.LeftHandWorldPosition);
                Assert.That(rWalk.z - rBase.z, Is.GreaterThan(0.015f), "Right fist must pump forward on walk peak.");
                Assert.That(lWalk.z - lBase.z, Is.LessThan(-0.015f), "Left fist must swing opposite in Z on walk peak.");
                Assert.That(arms.RightShoulderBoneWorldPosition.z - camTarget.transform.position.z, Is.LessThan(0.04f));
                Assert.That(arms.LeftShoulderBoneWorldPosition.z - camTarget.transform.position.z, Is.LessThan(0.04f));

                // 3. Sprinting pumps significantly further than walking
                arms.SetUnarmedLocomotionMotion(0f, Mathf.PI * 0.5f, 1f, 1f, 0f, 1f);
                arms.SolveArmsNow(0f);
                Vector3 rSprint = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Vector3 lSprint = camTarget.transform.InverseTransformPoint(arms.LeftHandWorldPosition);
                Assert.That(rSprint.z - rBase.z, Is.GreaterThan((rWalk.z - rBase.z) * 1.5f));
                Assert.That(lSprint.z - lBase.z, Is.LessThan((lWalk.z - lBase.z) * 1.5f));

                // 4. Crouching dampens walking bob
                arms.SetUnarmedLocomotionMotion(0f, Mathf.PI * 0.5f, 1f, 0f, 1f, 1f);
                arms.SolveArmsNow(0f);
                Vector3 rCrouch = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Assert.That(Mathf.Abs(rCrouch.z - rBase.z), Is.LessThan(Mathf.Abs(rWalk.z - rBase.z)));

                // 5. Punch overrides cleanly, and releasing punch immediately resumes sprint motion (no freeze)
                arms.SetUnarmedLocomotionMotion(0f, Mathf.PI * 0.5f, 1f, 1f, 0f, 1f);
                arms.SetUnarmedPunchSwing(1f, 0f, isLeftPunch: false);
                arms.SolveArmsNow(0f);
                Vector3 rPunch = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Assert.That(rPunch.z, Is.GreaterThan(rSprint.z + 0.10f));

                arms.SetUnarmedPunchSwing(0f, 0f, isLeftPunch: false);
                arms.SolveArmsNow(0f);
                Vector3 rAfterPunch = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Assert.That(Vector3.Distance(rAfterPunch, rSprint), Is.LessThan(0.002f));
            }
            finally
            {
                UnityEngine.Object.Destroy(camTarget);
            }
        }

        [UnityTest]
        public IEnumerator Issue237_PlayerCombatBridge_FeedsUnarmedMotionDuringLocomotionAndAfterPunch()
        {
            var playerGo = new GameObject("Issue237Player");
            var camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(playerGo.transform, false);
            var cam = camTarget.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            var pivot = new GameObject("WeaponPivot");
            pivot.transform.SetParent(camTarget.transform, false);
            var bridge = playerGo.AddComponent<PlayerCombatBridge>();

            try
            {
                // Assign private serialized _weaponPivot cleanly via reflection
                typeof(PlayerCombatBridge)
                    .GetField("_weaponPivot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(bridge, pivot.transform);

                bridge.EquipWeaponsAndAttachments(string.Empty, string.Empty, WeaponAttachmentFlags.None, totalAmmo: 0, switchToFirearm: false);
                bridge.SyncWeaponVisuals();
                yield return null;

                FpWeaponArmsController arms = bridge.FpArmsController;
                Assert.That(arms, Is.Not.Null);
                Assert.That(arms.IsUnarmedFistsMode, Is.True);

                Vector3 startR = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                float maxDeltaWalk = 0f;
                float walkEndTime = Time.time + 0.45f;
                while (Time.time < walkEndTime)
                {
                    bridge.TickLocomotionAndTimers(Time.deltaTime, isMoving: true, wantsSprint: false, isGrounded: true);
                    yield return null;
                    Vector3 curR = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                    maxDeltaWalk = Mathf.Max(maxDeltaWalk, Vector3.Distance(curR, startR));
                }

                Assert.That(arms.UnarmedMoveBlend01, Is.GreaterThan(0.5f));
                Assert.That(arms.UnarmedStridePhase, Is.GreaterThan(0f));
                Assert.That(maxDeltaWalk, Is.GreaterThan(0.015f), "Walking with [3] Fäuste must visibly animate hands.");

                // Trigger punch, wait for punch completion (0.28s) + sprint ramp, verify motion resumes smoothly (no freeze)
                bridge.RequestAttack(Vector3.forward);
                float punchWaitEnd = Time.time + 0.36f;
                while (Time.time < punchWaitEnd)
                {
                    bridge.TickLocomotionAndTimers(Time.deltaTime, isMoving: true, wantsSprint: true, isGrounded: true);
                    yield return null;
                }

                Vector3 postPunchR = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                float maxDeltaSprintAfterPunch = 0f;
                float sprintEndTime = Time.time + 0.32f;
                while (Time.time < sprintEndTime)
                {
                    bridge.TickLocomotionAndTimers(Time.deltaTime, isMoving: true, wantsSprint: true, isGrounded: true);
                    yield return null;
                    Vector3 curR = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                    maxDeltaSprintAfterPunch = Mathf.Max(maxDeltaSprintAfterPunch, Vector3.Distance(curR, postPunchR));
                }

                Assert.That(arms.UnarmedSprintBlend01, Is.GreaterThan(0.5f));
                Assert.That(maxDeltaSprintAfterPunch, Is.GreaterThan(0.025f), "Sprint fist swing must resume smoothly after punch.");
            }
            finally
            {
                UnityEngine.Object.Destroy(playerGo);
            }
        }
    }
}
