using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class PlayerJumpAndStaminaPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const float PlatformTopY = 120.0f;
        private const float PlatformCenterX = 260.0f;
        private const float PlatformCenterZ = 260.0f;
        private const float ExpectedJumpHeight = 1.15f;
        private const float LowCeilingClearanceAboveCrouchedSkin = 0.12f;
        private const float HeadBumpCeilingOffsetAboveStandingHeight = 0.45f;

        private readonly List<GameObject> _tempObjects = new List<GameObject>();
        private PlayerCombatBridge _combatWithSwappedBus;
        private NoiseEventBus _originalNoiseBus;
        private PlayerCombatBridge _combatWithSwappedMods;
        private PlayerProgressionModifiers _originalProgressionModifiers;
        private Keyboard _testKeyboard;
        private Keyboard _previousKeyboard;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            RestoreCombatOverrides();
            RemoveTestKeyboard();
            DestroyTrackedTempObjects();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator BaseJump_ApexLandingStaminaNoiseAudio_ExhaustionBlock_AndSkillTreeReduction()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            ZseProceduralAudio audio = coordinator.ProceduralAudio != null
                ? coordinator.ProceduralAudio
                : UnityEngine.Object.FindAnyObjectByType<ZseProceduralAudio>();

            Assert.That(combat.NoiseBus, Is.SameAs(coordinator.NoiseBus), "PlayerCombatBridge must share the coordinator NoiseEventBus.");

            GameObject platform = null;
            try
            {
                // Isolate combat noise events so ambient AI gunfire/footsteps elsewhere in Map01 cannot overwrite latest events.
                var testBus = new NoiseEventBus();
                SwapNoiseBus(combat, testBus);
                SwapProgressionModifiers(combat, PlayerProgressionModifiers.Identity);

                platform = CreateTestBox(
                    "Test_JumpSkyPlatform",
                    new Vector3(PlatformCenterX, PlatformTopY - 0.5f, PlatformCenterZ),
                    new Vector3(30f, 1.0f, 30f));

                player.enabled = true;
                yield return SettlePlayerOnPlatform(player, new Vector3(PlatformCenterX, PlatformTopY, PlatformCenterZ));

                Assert.That(player.IsGrounded, Is.True, "Player must be grounded on the sky platform before jumping.");
                Assert.That(player.JumpHeight, Is.EqualTo(ExpectedJumpHeight).Within(0.01f));

                // Ensure full leg & combat stamina and zero jump cooldown.
                combat.TickLocomotionAndTimers(6.0, isMoving: false, wantsSprint: false, isGrounded: true);
                yield return null;

                float startY = player.transform.position.y;
                float staminaBefore = combat.CombatState.CurrentMoveStamina;
                float combatStaminaBefore = combat.CombatState.CurrentCombatStamina;
                float carryWeightMul = combat.CombatState.SprintStaminaCostMultiplier;
                float expectedBaselineCost = combat.Config.JumpStaminaCost * carryWeightMul;
                Assert.That(combat.CombatState.ProgressionModifiers.JumpStaminaCostMultiplier, Is.EqualTo(1.0f).Within(0.001f));

                // 1) Base jump: takeoff, stamina deduction (leg only), noise, apex height, landing, audio.
                testBus.Clear();
                long lastSeenNoiseId = testBus.LatestEventId;
                bool sawTakeoff = false;
                bool sawLanded = false;
                bool sawTakeoffNoise = false;
                bool sawLandNoise = false;
                bool sawTakeoffAudioClip = false;
                bool sawLandAudioClip = false;
                float takeoffVerticalVelocity = 0f;
                float staminaAfterTakeoff = staminaBefore;
                float maxY = startY;
                float simElapsed = 0f;
                int simFrames = 0;

                player.RequestSimulatedJump();
                while (simElapsed < 2.5f && simFrames < 600)
                {
                    yield return null;
                    simElapsed += Time.deltaTime;
                    simFrames++;

                    RecordNoiseEvents(testBus, ref lastSeenNoiseId, ref sawTakeoffNoise, ref sawLandNoise);

                    if (!sawTakeoff && player.IsAirborne)
                    {
                        sawTakeoff = true;
                        takeoffVerticalVelocity = player.VerticalVelocity;
                        staminaAfterTakeoff = combat.CombatState.CurrentMoveStamina;
                        if (audio != null && string.Equals(audio.LastPlayedClipName, "ZSE_JumpTakeoff", StringComparison.Ordinal))
                        {
                            sawTakeoffAudioClip = true;
                        }
                    }

                    if (sawTakeoff)
                    {
                        maxY = Mathf.Max(maxY, player.transform.position.y);
                        if (player.IsGrounded && player.VerticalVelocity <= 0.01f)
                        {
                            sawLanded = true;
                            if (audio != null &&
                                !string.IsNullOrEmpty(audio.LastPlayedClipName) &&
                                audio.LastPlayedClipName.StartsWith("ZSE_Land_", StringComparison.Ordinal))
                            {
                                sawLandAudioClip = true;
                            }

                            break;
                        }
                    }
                }

                float costBaseline = staminaBefore - staminaAfterTakeoff;
                float maxYDelta = maxY - startY;

                Assert.That(sawTakeoff, Is.True, "Player must leave the ground after RequestSimulatedJump().");
                Assert.That(takeoffVerticalVelocity, Is.GreaterThan(0f), "Takeoff must impart positive vertical velocity.");
                Assert.That(
                    costBaseline,
                    Is.EqualTo(expectedBaselineCost).Within(0.05f),
                    $"Baseline jump should deduct ~{expectedBaselineCost:F2} leg stamina (got {costBaseline:F2}).");
                Assert.That(
                    combat.CombatState.CurrentCombatStamina,
                    Is.EqualTo(combatStaminaBefore).Within(0.01f),
                    "Jumping must leave combat/arm stamina untouched.");
                Assert.That(sawTakeoffNoise, Is.True, "NoiseBus must emit NoiseSourceType.FootstepJump on takeoff.");
                Assert.That(
                    maxYDelta,
                    Is.InRange(0.90f, 1.40f),
                    $"Jump apex delta {maxYDelta:F3}m outside expected range [0.90, 1.40] (elapsed={simElapsed:F3}s, frames={simFrames}).");
                Assert.That(sawLanded, Is.True, "Player must land back on the platform after the jump.");
                Assert.That(
                    Mathf.Abs(player.transform.position.y - startY),
                    Is.LessThan(0.08f),
                    "Player Y position after landing must match starting platform height.");
                Assert.That(sawLandNoise, Is.True, "NoiseBus must emit NoiseSourceType.FootstepLand on landing.");

                if (audio != null)
                {
                    Assert.That(audio.JumpTakeoffClip, Is.Not.Null, "ZseProceduralAudio.JumpTakeoffClip must be synthesized.");
                    Assert.That(audio.LandClipCount, Is.EqualTo(3), "ZseProceduralAudio must provide 3 landing clip variations.");
                    Assert.That(sawTakeoffAudioClip, Is.True, "ZseProceduralAudio should play ZSE_JumpTakeoff on takeoff.");
                    Assert.That(sawLandAudioClip, Is.True, "ZseProceduralAudio should play a ZSE_Land_* clip on landing.");
                }

                // 2) Exhaustion block: drain leg stamina to 0 via public locomotion tick API and verify jump is rejected.
                for (int i = 0; i < 120 && combat.CombatState.CurrentMoveStamina > 0.01f; i++)
                {
                    combat.TickLocomotionAndTimers(0.1, isMoving: true, wantsSprint: true, isGrounded: true);
                }

                Assert.That(
                    combat.CombatState.CurrentMoveStamina,
                    Is.LessThan(combat.CombatState.ComputeEffectiveJumpStaminaCost()),
                    "Leg stamina must be below jump cost before exhaustion jump check.");

                float exhaustStartY = player.transform.position.y;
                float maxExhaustY = exhaustStartY;
                testBus.Clear();
                player.RequestSimulatedJump();

                float exhaustElapsed = 0f;
                int exhaustFrames = 0;
                while (exhaustFrames < 10 && exhaustElapsed < 0.30f)
                {
                    yield return null;
                    exhaustElapsed += Time.deltaTime;
                    exhaustFrames++;
                    maxExhaustY = Mathf.Max(maxExhaustY, player.transform.position.y);
                    Assert.That(player.IsGrounded, Is.True, "Exhausted player must remain grounded.");
                    Assert.That(player.IsAirborne, Is.False, "Exhausted player must not enter airborne state.");
                }

                Assert.That(maxExhaustY - exhaustStartY, Is.LessThan(0.05f), "Exhausted player must not lift off the ground.");
                Assert.That(testBus.EventCount, Is.EqualTo(0), "Blocked jump must not emit jump noise.");

                // 3) Skilltree reduction: Ausdauer-Oekonomie (rank 4) + Zweite Luft (rank 4) -> 0.48x jump stamina cost.
                PlayerProgressionModifiers skillMods = BuildJumpStaminaReductionModifiers();
                Assert.That(skillMods.JumpStaminaCostMultiplier, Is.EqualTo(0.48f).Within(0.001f));
                combat.ApplyProgressionModifiers(skillMods);

                combat.TickLocomotionAndTimers(6.0, isMoving: false, wantsSprint: false, isGrounded: true);
                yield return null;

                Assert.That(player.IsGrounded, Is.True);
                float staminaBeforeSkills = combat.CombatState.CurrentMoveStamina;
                float combatStaminaBeforeSkills = combat.CombatState.CurrentCombatStamina;
                bool sawSkillTakeoff = false;
                float staminaAfterSkillTakeoff = staminaBeforeSkills;
                float skillElapsed = 0f;
                int skillFrames = 0;

                player.RequestSimulatedJump();
                while (!sawSkillTakeoff && skillElapsed < 1.0f && skillFrames < 120)
                {
                    yield return null;
                    skillElapsed += Time.deltaTime;
                    skillFrames++;
                    if (player.IsAirborne)
                    {
                        sawSkillTakeoff = true;
                        staminaAfterSkillTakeoff = combat.CombatState.CurrentMoveStamina;
                    }
                }

                Assert.That(sawSkillTakeoff, Is.True, "Player with jump stamina skills must still jump cleanly.");
                float costWithSkills = staminaBeforeSkills - staminaAfterSkillTakeoff;
                Assert.That(
                    costWithSkills,
                    Is.LessThan(costBaseline * 0.55f),
                    $"Expected skilled jump cost ({costWithSkills:F2}) < 55% of baseline ({costBaseline:F2}).");
                Assert.That(
                    costWithSkills,
                    Is.EqualTo(costBaseline * 0.48f).Within(0.08f),
                    $"Expected skilled jump cost ({costWithSkills:F2}) ~ 0.48x baseline ({costBaseline:F2}).");
                Assert.That(
                    combat.CombatState.CurrentCombatStamina,
                    Is.EqualTo(combatStaminaBeforeSkills).Within(0.01f),
                    "Skilled jump must leave combat/arm stamina untouched.");
            }
            finally
            {
                if (platform != null)
                {
                    DestroyAndUntrack(platform);
                }

                RestoreCombatOverrides();
            }
        }

        [UnityTest]
        public IEnumerator CrouchJump_OpenAirVsLowCeiling_AndMidAirHeadBump()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            CharacterController cc = player.GetComponent<CharacterController>();
            Assert.That(cc, Is.Not.Null);

            GameObject platform = null;
            GameObject lowCeiling = null;
            GameObject headBumpCeiling = null;
            try
            {
                var testBus = new NoiseEventBus();
                SwapNoiseBus(combat, testBus);
                SwapProgressionModifiers(combat, PlayerProgressionModifiers.Identity);

                platform = CreateTestBox(
                    "Test_CrouchCeilingPlatform",
                    new Vector3(PlatformCenterX, PlatformTopY - 0.5f, PlatformCenterZ),
                    new Vector3(30f, 1.0f, 30f));

                player.enabled = true;
                yield return SettlePlayerOnPlatform(player, new Vector3(PlatformCenterX, PlatformTopY, PlatformCenterZ));

                float standingHeight = cc.height;
                Assert.That(player.IsCrouching, Is.False);
                Assert.That(player.IsGrounded, Is.True);

                AttachTestKeyboard();

                // Test A: Crouching in open air -> RequestSimulatedJump() stands up and jumps cleanly.
                combat.TickLocomotionAndTimers(6.0, isMoving: false, wantsSprint: false, isGrounded: true);
                yield return EnterCrouchAndWait(player, cc, standingHeight);

                float openCrouchStartY = player.transform.position.y;
                bool sawOpenCrouchTakeoff = false;
                float openCrouchMaxY = openCrouchStartY;
                bool openCrouchLanded = false;
                float openElapsed = 0f;
                int openFrames = 0;

                // Keep C held on the takeoff frame so Hold-mode still enters Update() crouched before jumping stands up.
                player.RequestSimulatedJump();
                while (openElapsed < 2.5f && openFrames < 600)
                {
                    yield return null;
                    openElapsed += Time.deltaTime;
                    openFrames++;

                    if (!sawOpenCrouchTakeoff && player.IsAirborne)
                    {
                        sawOpenCrouchTakeoff = true;
                        Assert.That(player.VerticalVelocity, Is.GreaterThan(0f));
                        Assert.That(player.IsCrouching, Is.False, "Jumping from crouch in open air must stand the player up.");
                        Assert.That(
                            cc.height,
                            Is.EqualTo(standingHeight).Within(0.02f),
                            "Capsule height must restore to full standing height when jumping from crouch.");
                        QueueCrouchKey(pressed: false);
                    }

                    if (sawOpenCrouchTakeoff)
                    {
                        openCrouchMaxY = Mathf.Max(openCrouchMaxY, player.transform.position.y);
                        if (player.IsGrounded && player.VerticalVelocity <= 0.01f)
                        {
                            openCrouchLanded = true;
                            break;
                        }
                    }
                }

                QueueCrouchKey(pressed: false);
                Assert.That(sawOpenCrouchTakeoff, Is.True, "Open-air crouch jump must leave the ground.");
                Assert.That(openCrouchMaxY - openCrouchStartY, Is.GreaterThan(0.75f), "Open-air crouch jump must reach meaningful height.");
                Assert.That(openCrouchLanded, Is.True, "Player must land back on the platform after open-air crouch jump.");
                Assert.That(player.IsCrouching, Is.False);

                // Ensure standing cleanly before Test B.
                yield return EnsureStandingAndWait(player, cc, standingHeight);

                // Test B: Crouching under a low ceiling -> jump blocked, remains crouched grounded, 0 leg stamina deducted.
                combat.TickLocomotionAndTimers(6.0, isMoving: false, wantsSprint: false, isGrounded: true);
                yield return EnterCrouchAndWait(player, cc, standingHeight);

                float crouchedHeight = cc.height;
                float crouchedBottomWorldY = player.transform.position.y + cc.center.y - (cc.height * 0.5f);
                float crouchedGeometricTopY = crouchedBottomWorldY + crouchedHeight;
                float standingGeometricTopY = crouchedBottomWorldY + standingHeight;
                float lowCeilingBottomY = crouchedGeometricTopY + cc.skinWidth + LowCeilingClearanceAboveCrouchedSkin;
                Assert.That(
                    lowCeilingBottomY,
                    Is.LessThan(standingGeometricTopY - 0.15f),
                    "Low test ceiling must sit strictly below standing head height.");

                lowCeiling = CreateTestBox(
                    "Test_LowCeiling",
                    new Vector3(PlatformCenterX, lowCeilingBottomY + 0.20f, PlatformCenterZ),
                    new Vector3(6.0f, 0.40f, 6.0f));
                Physics.SyncTransforms();
                yield return null;

                float lowStartY = player.transform.position.y;
                float maxLowY = lowStartY;
                float staminaBeforeLow = combat.CombatState.CurrentMoveStamina;
                testBus.Clear();

                player.RequestSimulatedJump();
                for (int i = 0; i < 6; i++)
                {
                    yield return null;
                    maxLowY = Mathf.Max(maxLowY, player.transform.position.y);
                    Assert.That(player.IsCrouching, Is.True, "Player must stay crouched under low ceiling.");
                    Assert.That(cc.height, Is.EqualTo(crouchedHeight).Within(0.02f), "Capsule must remain crouched under low ceiling.");
                    Assert.That(player.IsGrounded, Is.True, "Player must remain grounded when jump is blocked by low ceiling.");
                    Assert.That(player.IsAirborne, Is.False, "Player must not go airborne under low ceiling.");
                    Assert.That(player.VerticalVelocity, Is.LessThanOrEqualTo(0.01f), "Blocked crouch jump must not impart upward velocity.");
                }

                Assert.That(maxLowY - lowStartY, Is.LessThan(0.05f), "Player must not clip upward into low ceiling.");
                Assert.That(
                    combat.CombatState.CurrentMoveStamina,
                    Is.EqualTo(staminaBeforeLow).Within(0.001f),
                    "Blocked jump under low ceiling must deduct zero leg stamina.");
                Assert.That(testBus.EventCount, Is.EqualTo(0), "Blocked jump under low ceiling must emit no jump noise.");

                // Remove low ceiling and let physics unregister it before standing up for Test C.
                QueueCrouchKey(pressed: false);
                DestroyAndUntrack(lowCeiling);
                lowCeiling = null;
                yield return null;
                Physics.SyncTransforms();

                yield return EnsureStandingAndWait(player, cc, standingHeight);
                yield return SettlePlayerOnPlatform(player, new Vector3(PlatformCenterX, PlatformTopY, PlatformCenterZ));

                // Test C: Head-bump mid-air -> VerticalVelocity clamped <= 0 and apex capped at ceiling height.
                combat.TickLocomotionAndTimers(6.0, isMoving: false, wantsSprint: false, isGrounded: true);
                yield return null;

                float standFootY = player.FootWorldPosition.y;
                float standStartY = player.transform.position.y;
                float headBumpBottomY = standFootY + standingHeight + HeadBumpCeilingOffsetAboveStandingHeight;
                headBumpCeiling = CreateTestBox(
                    "Test_HeadBumpCeiling",
                    new Vector3(PlatformCenterX, headBumpBottomY + 0.25f, PlatformCenterZ),
                    new Vector3(6.0f, 0.50f, 6.0f));
                Physics.SyncTransforms();
                yield return null;

                float maxBumpY = standStartY;
                float prevY = standStartY;
                bool sawBumpAirborne = false;
                bool sawVelocityClampOnBump = false;
                bool sawBumpLanded = false;
                float bumpElapsed = 0f;
                int bumpFrames = 0;

                player.RequestSimulatedJump();
                while (bumpElapsed < 2.0f && bumpFrames < 300)
                {
                    yield return null;
                    bumpElapsed += Time.deltaTime;
                    bumpFrames++;

                    float curY = player.transform.position.y;
                    if (curY > maxBumpY)
                    {
                        maxBumpY = curY;
                    }

                    if (player.IsAirborne)
                    {
                        sawBumpAirborne = true;
                        if (!sawVelocityClampOnBump && curY <= prevY + 0.0005f && player.VerticalVelocity <= 0f)
                        {
                            sawVelocityClampOnBump = true;
                        }
                    }

                    prevY = curY;
                    if (sawBumpAirborne && player.IsGrounded && player.VerticalVelocity <= 0.01f)
                    {
                        sawBumpLanded = true;
                        break;
                    }
                }

                float maxBumpDelta = maxBumpY - standStartY;
                Assert.That(sawBumpAirborne, Is.True, "Standing player must leave ground before hitting overhead ceiling.");
                Assert.That(
                    maxBumpDelta,
                    Is.GreaterThan(0.10f),
                    $"Player should rise into the overhead gap before colliding (delta={maxBumpDelta:F3}m).");
                Assert.That(
                    maxBumpDelta,
                    Is.LessThanOrEqualTo(HeadBumpCeilingOffsetAboveStandingHeight + 0.05f),
                    $"Head-bump ceiling must cap apex height (delta={maxBumpDelta:F3}m).");
                Assert.That(sawVelocityClampOnBump, Is.True, "Head bump must clamp VerticalVelocity to <= 0.");
                Assert.That(sawBumpLanded, Is.True, "Player must return to platform after head bump.");
            }
            finally
            {
                QueueCrouchKey(pressed: false);
                if (headBumpCeiling != null) DestroyAndUntrack(headBumpCeiling);
                if (lowCeiling != null) DestroyAndUntrack(lowCeiling);
                if (platform != null) DestroyAndUntrack(platform);
                RemoveTestKeyboard();
                RestoreCombatOverrides();
            }
        }

        private IEnumerator LoadMap01()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private IEnumerator SettlePlayerOnPlatform(ThirdPersonCapsuleController player, Vector3 platformFootCenter)
        {
            player.ClearSimulatedInput();
            player.TeleportTo(platformFootCenter + (Vector3.up * (player.CapsuleCenterHeightAboveFeet + 0.02f)), Quaternion.identity);
            Physics.SyncTransforms();

            // Wait at least 3 frames so CharacterController settles onto the platform and _suppressNextLandingEvent clears.
            for (int frame = 0; frame < 30; frame++)
            {
                yield return null;
                if (frame >= 2 && player.IsGrounded && player.VerticalVelocity <= 0.01f)
                {
                    break;
                }
            }
        }

        private void AttachTestKeyboard()
        {
            if (_testKeyboard != null && _testKeyboard.added)
            {
                _testKeyboard.MakeCurrent();
                return;
            }

            _previousKeyboard = Keyboard.current;
            _testKeyboard = InputSystem.AddDevice<Keyboard>("TestJumpAndCrouchKeyboard");
            _testKeyboard.MakeCurrent();
        }

        private void RemoveTestKeyboard()
        {
            if (_testKeyboard != null)
            {
                if (_testKeyboard.added)
                {
                    InputSystem.RemoveDevice(_testKeyboard);
                }

                _testKeyboard = null;
            }

            if (_previousKeyboard != null && _previousKeyboard.added)
            {
                _previousKeyboard.MakeCurrent();
            }

            _previousKeyboard = null;
        }

        private void QueueCrouchKey(bool pressed)
        {
            if (_testKeyboard == null || !_testKeyboard.added)
            {
                return;
            }

            KeyboardState state = pressed ? new KeyboardState(Key.C) : new KeyboardState();
            InputSystem.QueueStateEvent(_testKeyboard, state);
        }

        private IEnumerator EnterCrouchAndWait(
            ThirdPersonCapsuleController player,
            CharacterController cc,
            float standingHeight)
        {
            QueueCrouchKey(pressed: true);
            for (int frame = 0; frame < 12; frame++)
            {
                yield return null;
                if (player.IsCrouching && cc.height < standingHeight - 0.30f)
                {
                    break;
                }
            }

            Assert.That(player.IsCrouching, Is.True, "Player did not enter crouch state when C was held.");
            Assert.That(cc.height, Is.LessThan(standingHeight - 0.30f), "CharacterController capsule height must shrink when crouching.");
        }

        private IEnumerator EnsureStandingAndWait(
            ThirdPersonCapsuleController player,
            CharacterController cc,
            float standingHeight)
        {
            QueueCrouchKey(pressed: false);
            for (int frame = 0; frame < 6; frame++)
            {
                yield return null;
                if (!player.IsCrouching && Mathf.Abs(cc.height - standingHeight) <= 0.02f)
                {
                    break;
                }
            }

            // Support Toggle crouch mode cleanly if C must be tapped again to exit crouch.
            if (player.IsCrouching)
            {
                QueueCrouchKey(pressed: true);
                yield return null;
                QueueCrouchKey(pressed: false);
                for (int frame = 0; frame < 6; frame++)
                {
                    yield return null;
                    if (!player.IsCrouching && Mathf.Abs(cc.height - standingHeight) <= 0.02f)
                    {
                        break;
                    }
                }
            }

            Assert.That(player.IsCrouching, Is.False, "Player should be standing upright.");
            Assert.That(cc.height, Is.EqualTo(standingHeight).Within(0.02f), "Capsule height should return to standing height.");
        }

        private GameObject CreateTestBox(string name, Vector3 centerWorldPos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.position = centerWorldPos;
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.center = Vector3.zero;
            col.size = size;
            _tempObjects.Add(go);
            return go;
        }

        private void DestroyAndUntrack(GameObject go)
        {
            if (go != null)
            {
                _tempObjects.Remove(go);
                UnityEngine.Object.Destroy(go);
            }
        }

        private void DestroyTrackedTempObjects()
        {
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
        }

        private void SwapNoiseBus(PlayerCombatBridge combat, NoiseEventBus replacement)
        {
            if (_combatWithSwappedBus == null)
            {
                _combatWithSwappedBus = combat;
                _originalNoiseBus = combat.NoiseBus;
            }

            combat.BindSharedNoiseBus(replacement);
        }

        private void SwapProgressionModifiers(PlayerCombatBridge combat, PlayerProgressionModifiers replacement)
        {
            if (_combatWithSwappedMods == null)
            {
                _combatWithSwappedMods = combat;
                _originalProgressionModifiers = combat.CombatState.ProgressionModifiers;
            }

            combat.ApplyProgressionModifiers(replacement);
        }

        private void RestoreCombatOverrides()
        {
            if (_combatWithSwappedBus != null)
            {
                _combatWithSwappedBus.BindSharedNoiseBus(_originalNoiseBus);
                _combatWithSwappedBus = null;
                _originalNoiseBus = null;
            }

            if (_combatWithSwappedMods != null)
            {
                _combatWithSwappedMods.ApplyProgressionModifiers(_originalProgressionModifiers ?? PlayerProgressionModifiers.Identity);
                _combatWithSwappedMods = null;
                _originalProgressionModifiers = null;
            }
        }

        private static void RecordNoiseEvents(
            NoiseEventBus bus,
            ref long lastSeenId,
            ref bool sawTakeoffNoise,
            ref bool sawLandNoise)
        {
            if (bus == null || bus.LatestEventId == lastSeenId)
            {
                return;
            }

            if (bus.TryGetLatest(out NoiseEvent latest))
            {
                lastSeenId = latest.Id;
                if (latest.SourceType == NoiseSourceType.FootstepJump)
                {
                    sawTakeoffNoise = true;
                }
                else if (latest.SourceType == NoiseSourceType.FootstepLand)
                {
                    sawLandNoise = true;
                }
            }
        }

        private static PlayerProgressionModifiers BuildJumpStaminaReductionModifiers()
        {
            CrewAndSkillsConfig crewCfg = CrewAndSkillsConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddXp(crewCfg.LevelCurve.GetTotalXpForLevel(40));

            for (int i = 0; i < 4; i++)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, "skill_stamina_economy", crewCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate skill_stamina_economy rank {i + 1}: {res.MessageDe}");
            }

            for (int i = 0; i < 3; i++)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, "skill_metabolism", crewCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate skill_metabolism rank {i + 1}: {res.MessageDe}");
            }

            for (int i = 0; i < 4; i++)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, "skill_second_wind", crewCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate skill_second_wind rank {i + 1}: {res.MessageDe}");
            }

            return SkillTreeSystem.ComputeModifiers(profile, crewCfg);
        }
    }

    [TestFixture]
    [Explicit]
    public sealed class JumpUiVerificationCaptureTests
    {
        private const string OutDir = "Temp/JumpVerification";
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_JumpUiCap_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            Directory.CreateDirectory(OutDir);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator Capture_JumpUi_CharacterOptionsAndRaidHud()
        {
#if UNITY_EDITOR
            // 1) Hub_Bunker: Character tab (STEALTH & ÜBERLEBEN) + OptionsModal (STEUERUNG)
            AsyncOperation hubLoad = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Hub_Bunker.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!hubLoad.isDone) yield return null;
            yield return WaitFrames(4);

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Viktor");
            PlayerProfileState profile = app.Session.Profile;
            CrewAndSkillsConfig crewCfg = CrewAndSkillsConfig.Default();
            profile.AddXp(crewCfg.LevelCurve.GetTotalXpForLevel(30));

            for (int i = 0; i < 4; i++) app.TryAllocateSkill("skill_stamina_economy");
            for (int i = 0; i < 3; i++) app.TryAllocateSkill("skill_metabolism");
            for (int i = 0; i < 4; i++) app.TryAllocateSkill("skill_second_wind");

            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return WaitFrames(3);

            Click(ui.Root.Q<Button>("enter-hub-button"));
            yield return WaitFrames(4);
            Click(ui.Root.Q<Button>("tab-character"));
            yield return WaitFrames(3);
            Click(ui.Root.Q<Button>("skill-tab-stealth"));
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(5);
            yield return Capture("01_character_tab_stealth_survival.png");

            // Scroll skill tree down so Tier III ("Zweite Luft") is clearly visible
            ScrollView skillScroll = ui.Root.Q<ScrollView>("char-skills-scroll");
            if (skillScroll == null)
            {
                VisualElement rightPanel = ui.Root.Q("char-right-skills") ?? ui.Root;
                skillScroll = rightPanel.Q<ScrollView>();
            }
            if (skillScroll != null)
            {
                skillScroll.scrollOffset = new Vector2(0f, 520f);
                yield return WaitFrames(3);
                yield return Capture("01b_character_tab_tier3_zweite_luft.png");
            }

            OptionsModalController optCtrl = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(optCtrl, Is.Not.Null);
            optCtrl.OpenOptions(app.GameSettings, openedFromRaid: false);
            yield return WaitFrames(2);
            Click(optCtrl.Root.Q<Button>("options-tab-controls"));
            yield return WaitFrames(4);
            ScrollView optScroll = optCtrl.Root.Q<ScrollView>();
            VisualElement keybinds = optCtrl.Root.Q("options-keybinds-table");
            if (optScroll != null && keybinds != null)
            {
                optScroll.ScrollTo(keybinds);
                yield return WaitFrames(3);
            }
            yield return Capture("02_options_modal_controls.png");
            optCtrl.Close(notify: false);
            yield return WaitFrames(2);

            // 2) Map01_Lindenstrasse: RaidHud with [F1] controls hint visible
            AsyncOperation raidLoad = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!raidLoad.isDone) yield return null;
            yield return WaitFrames(5);

            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(hud, Is.Not.Null);
            hud.SetHudVisible(true);
            hud.SetHudPreferences(showControlsHint: true, showCompassStrip: true);
            yield return WaitFrames(4);
            yield return Capture("03_raid_hud_f1_controls.png");
            hud.SetHudPreferences(showControlsHint: false, showCompassStrip: true);
#else
            yield return null;
#endif
        }

        private static void Click(Button btn)
        {
            if (btn == null) return;
            using var ev = NavigationSubmitEvent.GetPooled();
            ev.target = btn;
            btn.SendEvent(ev);
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            try
            {
                File.WriteAllBytes(Path.Combine(OutDir, fileName), tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }
    }
}
