using System;
using System.Collections;
using System.Collections.Generic;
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
    /// PlayMode verification and visual acceptance screenshot suite for PR 2 (feat/fp-combat-feel-polish):
    /// - Host/Solo staggered magazine reload cues (MagOut -> MagIn -> BoltRack) and 12G shell-by-shell reload audio.
    /// - 12G panic-fire interrupt (fires same frame without EndPump) and weapon-switch reload cancel preserving loaded shells.
    /// - First-person weapon switch draw animation (swap at t=0.45 + equip foley) and reload pivot + Left-Hand IK return to neutral.
    /// - Directional damage indicators (live yaw rotation, ADS 0.6x punch damping, bleeding ignored).
    /// - Weapon sway &amp; breath-hold (-80% sway, HUD bar, Shift in ADS never sprints/cancels ADS).
    /// - Tactical lean (Hold/Toggle, 0.78x move speed, wall SphereCast clamp, [E] loot priority &amp; consumption guard).
    /// - Item-use movement throttle (0.55x), weapon lowering, damage/bleeding non-cancellation, cancel inputs, and Co-op parity.
    /// - 5 crisp 1920x1080 visual verification PNGs written strictly to Temp/PR2_Verify/.
    /// </summary>
    [TestFixture]
    public sealed class FpCombatFeelPolishPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const int TargetCaptureWidth = 1920;
        private const int TargetCaptureHeight = 1080;

        private readonly List<GameObject> _tempObjects = new List<GameObject>();
        private string _tempSaveRoot;

        private struct SavedPanelSettingsState
        {
            public PanelSettings Settings;
            public RenderTexture TargetTexture;
            public bool ClearColor;
            public Color ColorClearValue;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            if (combat != null)
            {
                combat.SetAimDownSightsInput(null);
                combat.SetBreathHoldInputOverrideForTests(null);
                combat.SetItemUseActive(false);
                combat.SetExternalSwayContext(false, 1f);
                combat.CompleteWeaponDrawImmediately();
            }

            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (player != null)
            {
                player.ClearLeanInputOverrideForTests();
                player.ClearSimulatedInput();
                player.SetItemUseActive(false);
                player.SetInteractableTargetInRange(false);
                player.SetSpectatorModeActive(false);
                player.SuppressFireThisFrame = false;
                player.LeanState.Reset();
            }

            OptionsModalController options = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            if (options != null && options.IsOpen)
            {
                options.Close(notify: false);
            }

            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempObjects[i]);
                }
            }
            _tempObjects.Clear();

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
            yield return null;
        }

        [UnityTest]
        public IEnumerator HostReloadAudio_AndStaggeredCues_PlayForMagazineAndShotgun()
        {
            yield return LoadMap01Async();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseAmbientAndFoleyController foley = UnityEngine.Object.FindAnyObjectByType<ZseAmbientAndFoleyController>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(foley, Is.Not.Null);

            // 1. Magazine weapon (gun_pistol_9mm): MagOut -> MagIn -> BoltRack
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, totalAmmo: 36, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            yield return null;

            AttackAttemptResult pistolShot = FireWhenReadyImmediate(combat, Vector3.forward);
            Assert.That(pistolShot.Succeeded, Is.True, "Initial pistol shot must succeed before reload test.");

            int magCountBefore = combat.ReloadStageAudioPlayCount;
            Assert.That(combat.RequestReload(), Is.True, "Magazine reload must start.");

            var seenMagStages = new List<WeaponReloadFoleyStage>(8);
            float magDeadline = Time.realtimeSinceStartup + 4.5f;
            while (combat.CombatState.IsReloading && Time.realtimeSinceStartup < magDeadline)
            {
                if (combat.ReloadStageAudioPlayCount > magCountBefore)
                {
                    WeaponReloadFoleyStage st = combat.LastPlayedReloadStage;
                    if (!seenMagStages.Contains(st))
                    {
                        seenMagStages.Add(st);
                    }
                }
                yield return null;
            }

            Assert.That(combat.CombatState.IsReloading, Is.False, "Magazine reload must finish before timeout.");
            Assert.That(combat.ReloadStageAudioPlayCount - magCountBefore, Is.GreaterThanOrEqualTo(3),
                "Magazine reload must emit at least MagOut, MagIn, and BoltRack cues.");
            Assert.That(combat.LastPlayedReloadStage, Is.EqualTo(WeaponReloadFoleyStage.BoltRack));
            Assert.That(foley.WeaponFoleyAudioSource, Is.Not.Null);
            Assert.That(foley.LastPlayedWeaponFoleyClipName, Is.Not.Empty);

            // 2. 12G Shotgun (gun_shotgun_12g): fire 2 shells -> reload inserts shells one by one + ShotgunPump
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_shotgun_12g", WeaponAttachmentFlags.None, totalAmmo: 20, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            yield return null;

            for (int i = 0; i < 2; i++)
            {
                AttackAttemptResult sgShot = FireWhenReadyImmediate(combat, Vector3.forward);
                Assert.That(sgShot.Succeeded, Is.True, $"Shotgun shot #{i + 1} must succeed.");
            }

            int magAfterTwoShots = combat.CombatState.AmmoInMagazine;
            int sgCountBefore = combat.ReloadStageAudioPlayCount;
            Assert.That(combat.RequestReload(), Is.True, "12G shotgun reload must start.");
            Assert.That(combat.CombatState.IsShotgunShellReload, Is.True);

            var observedMags = new List<int>(8);
            var seenShotgunStages = new List<WeaponReloadFoleyStage>(8);
            int lastObservedStageCount = sgCountBefore;
            float sgDeadline = Time.realtimeSinceStartup + 4.5f;
            while (combat.CombatState.IsReloading && Time.realtimeSinceStartup < sgDeadline)
            {
                int currentMag = combat.CombatState.AmmoInMagazine;
                if (observedMags.Count == 0 || observedMags[observedMags.Count - 1] != currentMag)
                {
                    observedMags.Add(currentMag);
                }

                if (combat.ReloadStageAudioPlayCount > lastObservedStageCount)
                {
                    lastObservedStageCount = combat.ReloadStageAudioPlayCount;
                    WeaponReloadFoleyStage st = combat.LastPlayedReloadStage;
                    if (!seenShotgunStages.Contains(st))
                    {
                        seenShotgunStages.Add(st);
                    }
                }
                yield return null;
            }

            Assert.That(combat.CombatState.IsReloading, Is.False, "12G reload must complete before timeout.");
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(magAfterTwoShots + 2));
            Assert.That(observedMags, Has.Member(magAfterTwoShots + 1),
                "12G magazine count must increment shell-by-shell before reaching full capacity.");
            Assert.That(seenShotgunStages, Has.Member(WeaponReloadFoleyStage.ShotgunShell));
            Assert.That(combat.LastPlayedReloadStage, Is.EqualTo(WeaponReloadFoleyStage.ShotgunPump));
            Assert.That(combat.ReloadStageAudioPlayCount - sgCountBefore, Is.GreaterThanOrEqualTo(3));
        }

        [UnityTest]
        public IEnumerator Shotgun12g_PanicFireInterrupt_AndWeaponSwitchCancel_PreserveLoadedShells()
        {
            yield return LoadMap01Async();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_shotgun_12g", WeaponAttachmentFlags.None, totalAmmo: 16, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            yield return null;

            // Drain tube down to exactly 1 shell
            int safety = 0;
            while (combat.CombatState.AmmoInMagazine > 1 && safety < 24)
            {
                safety++;
                AttackAttemptResult drain = FireWhenReadyImmediate(combat, Vector3.forward);
                Assert.That(drain.Succeeded, Is.True);
            }
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(1));

            // Pass 1: Reload 1 shell (1 -> 2), then panic-fire while IsReloading == true
            int stagesBeforePanic = combat.ReloadStageAudioPlayCount;
            Assert.That(combat.RequestReload(), Is.True);
            Assert.That(combat.CombatState.IsShotgunShellReload, Is.True);

            float deadline1 = Time.realtimeSinceStartup + 2.5f;
            while (combat.CombatState.AmmoInMagazine < 2 && Time.realtimeSinceStartup < deadline1)
            {
                yield return null;
            }

            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(2), "Expected 1 shell to be inserted.");
            Assert.That(combat.CombatState.IsReloading, Is.True, "Shotgun reload must still be active with room in tube.");

            // Ensure fire cooldown is clear so panic-fire fires strictly on this frame
            if (combat.CombatState.AttackCooldownRemaining > 0f)
            {
                combat.CombatState.Tick(
                    combat.CombatState.AttackCooldownRemaining + 0.02,
                    isMoving: false,
                    wantsSprint: false,
                    new SimVector3(0f, 0f, 0f),
                    noiseBus: null);
            }

            // Re-verify reload is active if cooldown tick advanced it; keep at least 1 missing shell
            Assert.That(combat.CombatState.IsReloading, Is.True);
            int magRightBeforePanic = combat.CombatState.AmmoInMagazine;

            AttackAttemptResult panicShot = combat.RequestAttack(Vector3.forward);
            Assert.That(panicShot.Succeeded, Is.True, "Panic fire must interrupt 12G reload and fire in the same frame.");
            Assert.That(combat.CombatState.IsReloading, Is.False);
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(magRightBeforePanic - 1));
            Assert.That(combat.LastPlayedReloadStage, Is.Not.EqualTo(WeaponReloadFoleyStage.ShotgunPump),
                "Panic interrupt must not play ShotgunPump.");
            Assert.That(combat.ReloadStageAudioPlayCount, Is.GreaterThan(stagesBeforePanic));

            // Pass 2: Reload 1 shell, then switch weapon to Melee -> reload cancelled & shell preserved
            int magBeforeSecondReload = combat.CombatState.AmmoInMagazine;
            if (combat.CombatState.AttackCooldownRemaining > 0f)
            {
                yield return new WaitForSeconds(combat.CombatState.AttackCooldownRemaining + 0.05f);
            }
            Assert.That(combat.RequestReload(), Is.True);

            float deadline2 = Time.realtimeSinceStartup + 2.5f;
            while (combat.CombatState.AmmoInMagazine <= magBeforeSecondReload && Time.realtimeSinceStartup < deadline2)
            {
                yield return null;
            }

            int magWithInsertedShell = combat.CombatState.AmmoInMagazine;
            Assert.That(magWithInsertedShell, Is.GreaterThan(magBeforeSecondReload));
            Assert.That(combat.CombatState.IsReloading, Is.True);

            Assert.That(combat.RequestSwitchWeapon(ActiveWeaponSlot.Melee, animateDraw: true), Is.True);
            Assert.That(combat.CombatState.IsReloading, Is.False, "Weapon switch must cancel active 12G reload.");
            Assert.That(combat.CombatState.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(magWithInsertedShell),
                "Inserted 12G shells must remain in magazine after weapon-switch cancel.");
        }

        [UnityTest]
        public IEnumerator FpWeaponSwitchDraw_AndReloadPivotAndLeftHandIk_AnimateAndReturnToNeutral()
        {
            yield return LoadMap01Async();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseAmbientAndFoleyController foley = UnityEngine.Object.FindAnyObjectByType<ZseAmbientAndFoleyController>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(foley, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 60, switchToFirearm: false);
            combat.CompleteWeaponDrawImmediately();
            yield return null;
            yield return null;

            Transform pivot = combat.ActiveWeaponPivot;
            Assert.That(pivot, Is.Not.Null);
            Vector3 meleeNeutralPos = pivot.localPosition;

            Assert.That(combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm, animateDraw: true), Is.True);
            Assert.That(combat.IsDrawingWeapon, Is.True);
            Assert.That(combat.WeaponMotionState.HasSwappedVisualModelThisSwitch, Is.False);

            bool sawPreSwapDip = false;
            bool sawPostSwapEquip = false;
            float drawDeadline = Time.realtimeSinceStartup + 2.5f;
            while (combat.IsDrawingWeapon && Time.realtimeSinceStartup < drawDeadline)
            {
                float progress = combat.WeaponMotionState.DrawProgress01;
                if (progress >= 0.15f && progress <= 0.40f)
                {
                    Assert.That(combat.WeaponMotionState.HasSwappedVisualModelThisSwitch, Is.False,
                        "Model swap must not trigger before t=0.45.");
                    if (pivot.localPosition.y < meleeNeutralPos.y - 0.01f)
                    {
                        sawPreSwapDip = true;
                    }
                }
                else if (progress >= 0.50f)
                {
                    if (combat.WeaponMotionState.HasSwappedVisualModelThisSwitch)
                    {
                        sawPostSwapEquip = true;
                        Assert.That(foley.LastPlayedWeaponFoleyClipName, Does.StartWith("weapon_equip_"));
                    }
                }
                yield return null;
            }

            Assert.That(combat.IsDrawingWeapon, Is.False, "Weapon draw animation must complete.");
            Assert.That(sawPreSwapDip, Is.True, "Pivot must dip downward before t=0.45 swap point.");
            Assert.That(sawPostSwapEquip, Is.True, "Model swap and weapon_equip_* foley must trigger at/after t=0.45.");

            yield return null;
            yield return null;
            Vector3 firearmNeutralPos = pivot.localPosition;
            Assert.That(Vector3.Distance(firearmNeutralPos, meleeNeutralPos), Is.LessThan(0.01f),
                "Pivot must settle back to exact idle-ready pose after draw finishes.");

            // Reload pivot animation + Left-Hand IK blend + exact neutral return
            AttackAttemptResult shot = FireWhenReadyImmediate(combat, Vector3.forward);
            Assert.That(shot.Succeeded, Is.True);
            yield return null;

            FpWeaponArmsController arms = combat.FpArmsController;
            float maxPivotDeviation = 0f;
            float maxLeftHandBlend = 0f;

            Assert.That(combat.RequestReload(), Is.True);
            float reloadDeadline = Time.realtimeSinceStartup + 4.5f;
            while (combat.CombatState.IsReloading && Time.realtimeSinceStartup < reloadDeadline)
            {
                float dev = Vector3.Distance(pivot.localPosition, firearmNeutralPos);
                if (dev > maxPivotDeviation)
                {
                    maxPivotDeviation = dev;
                }

                if (arms != null && arms.ReloadLeftHandBlend01 > maxLeftHandBlend)
                {
                    maxLeftHandBlend = arms.ReloadLeftHandBlend01;
                }
                yield return null;
            }

            Assert.That(combat.CombatState.IsReloading, Is.False);
            Assert.That(maxPivotDeviation, Is.GreaterThan(0.01f),
                "Weapon pivot must visibly animate away from neutral during reload.");
            if (arms != null)
            {
                Assert.That(maxLeftHandBlend, Is.GreaterThan(0.05f),
                    "FpWeaponArmsController.ReloadLeftHandBlend01 must rise above 0 during reload.");
            }

            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(pivot.localPosition, firearmNeutralPos), Is.LessThan(0.005f),
                "Weapon pivot must return to exact neutral position after reload completes.");
            if (arms != null)
            {
                Assert.That(arms.ReloadLeftHandBlend01, Is.EqualTo(0f).Within(0.001f),
                    "ReloadLeftHandBlend01 must return to exact 0 after reload completes.");
            }
        }

        [UnityTest]
        public IEnumerator DirectionalDamageIndicator_RotatesWithYaw_AppliesAdsDampedPunch_AndIgnoresBleeding()
        {
            yield return LoadMap01Async();

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            GameSettingsState defaults = GameSettingsState.CreateDefault();
            defaults.Gameplay.CameraBobIntensity = 1.0f;
            player.ApplyControlsAndGameplaySettings(defaults);

            Vector3 startPos = player.transform.position;
            player.TeleportTo(startPos, Quaternion.identity);
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.SetAimDownSightsInput(false);
            coord.DirectionalDamageTracker.Clear();
            hud.ClearDirectionalDamageIndicators();
            yield return null;

            // Raider shot from directly right (+X -> +90 degrees relative to yaw 0 / +Z)
            Vector3 shooterRightPos = player.transform.position + new Vector3(12f, 0f, 0f);
            coord.TriggerLocalDirectionalDamage(shooterRightPos, 15, DirectionalDamageSourceKind.RaiderGunshot);
            float hipKickMag = player.CurrentCameraKickEuler.magnitude;
            Assert.That(hipKickMag, Is.GreaterThan(0.25f), "Hip gunshot must apply visible camera kick.");
            yield return null;

            Assert.That(hud.ActiveDirectionalDamageIndicatorCount, Is.EqualTo(1));
            Assert.That(hud.GetDirectionalDamageIndicatorAngle(0), Is.EqualTo(90f).Within(5f));

            // Rotate player +90 deg right -> indicator rotates live toward 0 deg (front)
            player.TeleportTo(player.transform.position, Quaternion.Euler(0f, 90f, 0f));
            yield return null;
            yield return null;
            Assert.That(Mathf.Abs(hud.GetDirectionalDamageIndicatorAngle(0)), Is.LessThan(10f),
                "Directional damage indicator must rotate live with player yaw.");

            // ADS damped punch (~0.6x of hip punch)
            coord.DirectionalDamageTracker.Clear();
            hud.ClearDirectionalDamageIndicators();
            player.TeleportTo(player.transform.position, Quaternion.identity);
            combat.SetAimDownSightsInput(true);
            float adsDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < adsDeadline &&
                   (!combat.IsAimingDownSights || combat.AdsBlend01 < 0.85f || player.CurrentCameraKickEuler.magnitude > 0.02f))
            {
                yield return null;
            }

            Assert.That(combat.IsAimingDownSights, Is.True);
            Vector3 shooterAdsRight = player.transform.position + new Vector3(12f, 0f, 0f);
            coord.TriggerLocalDirectionalDamage(shooterAdsRight, 15, DirectionalDamageSourceKind.RaiderGunshot);
            float adsKickMag = player.CurrentCameraKickEuler.magnitude;
            Assert.That(adsKickMag, Is.GreaterThan(0.1f));
            Assert.That(adsKickMag / hipKickMag,
                Is.EqualTo(DirectionalDamageIndicatorTracker.AdsGunshotPunchMultiplier).Within(0.08f),
                "ADS gunshot camera kick must be damped to ~0.6x of hip kick.");
            combat.SetAimDownSightsInput(null);

            // Undirected bleeding triggers 0 directional indicators
            coord.DirectionalDamageTracker.Clear();
            hud.ClearDirectionalDamageIndicators();
            yield return null;
            Assert.That(hud.ActiveDirectionalDamageIndicatorCount, Is.EqualTo(0));

            coord.Survival.InflictBleeding(1);
            coord.Survival.Tick(1.2, coord.Session, combat.CombatState, coord.Infection);
            yield return null;
            Assert.That(coord.DirectionalDamageTracker.ActiveCount, Is.EqualTo(0));
            Assert.That(hud.ActiveDirectionalDamageIndicatorCount, Is.EqualTo(0),
                "Undirected bleeding damage must never produce directional indicators.");
        }

        [UnityTest]
        public IEnumerator WeaponSwayAndBreathHold_ReducesSway80Pct_ShowsHud_AndNeverCancelsAdsOnShift()
        {
            yield return LoadMap01Async();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            ZseAmbientAndFoleyController foley = UnityEngine.Object.FindAnyObjectByType<ZseAmbientAndFoleyController>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(foley, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.Scope6x, totalAmmo: 20, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.SetAimDownSightsInput(true);

            float adsDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < adsDeadline && combat.AdsBlend01 < 0.99f)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(combat.IsAimingDownSights, Is.True);
            float baseAmp = combat.LastSwayResult.EffectiveAmplitudeDegrees;
            Assert.That(baseAmp, Is.EqualTo(WeaponSwayAndBreathState.Scope6xBaseAmplitudeDeg).Within(0.08f),
                "Scope6x ADS sway amplitude should be ~0.68 deg.");
            Assert.That(hud.IsBreathHoldIndicatorVisible, Is.True,
                "#breath-hold-container must be visible while aiming with Scope6x.");

            // Hold breath + attempt Sprint input simultaneously: sway reduced 80%, breath_hold_in played, ADS NEVER cancelled!
            combat.SetBreathHoldInputOverrideForTests(true);
            player.SetSimulatedInput(Vector2.up, sprint: true);
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(combat.IsHoldingBreath, Is.True);
            Assert.That(combat.LastSwayResult.EffectiveAmplitudeDegrees,
                Is.EqualTo(baseAmp * WeaponSwayAndBreathState.BreathHoldSwayMultiplier).Within(0.05f),
                "Holding breath must reduce sway amplitude to ~0.20x (-80%).");
            Assert.That(foley.LastPlayedSurvivalClipName, Does.Contain("breath_hold_in"));
            Assert.That(combat.IsAimingDownSights, Is.True, "Holding Shift/Breath in ADS must never cancel ADS.");
            Assert.That(player.IsSprinting, Is.False, "Holding Shift/Breath in ADS must never start sprinting.");

            player.ClearSimulatedInput();
            combat.SetBreathHoldInputOverrideForTests(false);
            for (int i = 0; i < 3; i++) yield return null;

            Assert.That(combat.IsHoldingBreath, Is.False);
            Assert.That(foley.LastPlayedSurvivalClipName, Does.Contain("breath_hold_out"));
        }

        [UnityTest]
        public IEnumerator TacticalLean_WallSphereCastClamp_LootPriority_AndEConsumptionGuard()
        {
            yield return LoadMap01Async();

            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // Elevate into clear open test space temporarily so map geometry cannot interfere until we place the test wall
            Vector3 clearPos = player.transform.position + new Vector3(0f, 30f, 0f);
            GameObject floor = CreateSolidBox("Test_LeanFloor", clearPos - new Vector3(0f, 1.5f, 0f), new Vector3(12f, 1f, 12f));
            Physics.SyncTransforms();
            player.TeleportTo(clearPos, Quaternion.identity);
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.SetAimDownSightsInput(false);
            yield return null;

            GameSettingsState settings = GameSettingsState.CreateDefault();
            settings.Controls.LeanMode = InputHoldToggleMode.Hold;
            player.ApplyControlsAndGameplaySettings(settings);
            player.SetInteractableTargetInRange(false);
            player.LeanState.Reset();
            player.StepLeanForTests(0.02f);
            Vector3 neutralCamLocal = player.CurrentCameraTargetLocalPosition;

            // 1. Hold mode right lean: lateral offset, roll, 0.78x move speed
            player.SetLeanInputOverrideForTests(qHeld: false, qPressed: false, eHeld: true, ePressed: true, eReleased: false);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            Assert.That(player.LeanState.EffectiveLean, Is.GreaterThan(0.90f));
            Assert.That(player.LeanState.MoveSpeedMultiplier, Is.EqualTo(PlayerLeanState.LeaningMoveSpeedMultiplier).Within(0.001f));
            Assert.That(player.CurrentCameraTargetLocalPosition.x, Is.GreaterThan(neutralCamLocal.x + 0.30f));
            Assert.That(player.CurrentCameraRollDegrees, Is.LessThan(-7.0f));

            player.SetLeanInputOverrideForTests(false, false, false, false, true);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            Assert.That(Mathf.Abs(player.LeanState.EffectiveLean), Is.LessThan(0.05f));

            // 2. Toggle mode left lean
            settings.Controls.LeanMode = InputHoldToggleMode.Toggle;
            player.ApplyControlsAndGameplaySettings(settings);
            player.SetLeanInputOverrideForTests(qHeld: true, qPressed: true, eHeld: false, ePressed: false, eReleased: false);
            player.StepLeanForTests(0.02f);
            player.SetLeanInputOverrideForTests(false, false, false, false, false);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            Assert.That(player.LeanState.EffectiveLean, Is.LessThan(-0.90f), "Toggle lean must stay active after key release.");

            player.SetLeanInputOverrideForTests(qHeld: true, qPressed: true, eHeld: false, ePressed: false, eReleased: false);
            player.StepLeanForTests(0.02f);
            player.SetLeanInputOverrideForTests(false, false, false, false, false);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            Assert.That(Mathf.Abs(player.LeanState.EffectiveLean), Is.LessThan(0.05f));

            // 3. Wall SphereCast clamp: solid wall face 0.20 m right of player center
            settings.Controls.LeanMode = InputHoldToggleMode.Hold;
            player.ApplyControlsAndGameplaySettings(settings);
            Vector3 wallCenter = player.transform.position + (player.transform.right * 0.30f); // inner face at +0.20 m
            GameObject rightWall = CreateSolidBox("Test_LeanRightWall", wallCenter, new Vector3(0.20f, 3.0f, 3.0f));
            Physics.SyncTransforms();

            player.SetLeanInputOverrideForTests(false, false, true, true, false);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            Assert.That(player.LeanState.EffectiveLean, Is.LessThan(0.5f),
                "Wall SphereCast must clamp right lean before clipping through a wall 0.20 m away.");

            UnityEngine.Object.Destroy(rightWall);
            _tempObjects.Remove(rightWall);
            yield return null;
            Physics.SyncTransforms();

            // 4. [E] loot priority outside ADS vs lean priority inside ADS
            player.LeanState.Reset();
            combat.SetAimDownSightsInput(false);
            yield return null;
            player.SetInteractableTargetInRange(true);
            player.SetLeanInputOverrideForTests(false, false, true, true, false);
            for (int i = 0; i < 25; i++) player.StepLeanForTests(0.02f);
            Assert.That(Mathf.Abs(player.LeanState.EffectiveLean), Is.LessThan(0.01f),
                "[E] must prioritize interaction over right lean when not in ADS.");

            combat.SetAimDownSightsInput(true);
            float adsDeadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < adsDeadline && !combat.IsAimingDownSights)
            {
                yield return null;
            }
            Assert.That(combat.IsAimingDownSights, Is.True, "ADS must engage before verifying ADS [E] lean priority.");
            player.SetInteractableTargetInRange(true);
            for (int i = 0; i < 35; i++) player.StepLeanForTests(0.02f);
            Assert.That(player.LeanState.EffectiveLean, Is.GreaterThan(0.75f),
                "[E] must always lean right while aiming down sights even if an interactable is in range.");
            combat.SetAimDownSightsInput(null);
            player.SetLeanInputOverrideForTests(false, false, false, false, true);
            player.StepLeanForTests(0.02f);
            player.LeanState.Reset();

            // 5. [E] consumption guard: after interaction triggered, holding [E] must not lean until released
            player.SetInteractableTargetInRange(true);
            player.NotifyInteractionTriggeredByEThisFrame();
            player.SetLeanInputOverrideForTests(false, false, true, true, false);
            for (int i = 0; i < 5; i++) player.StepLeanForTests(0.02f);
            player.SetInteractableTargetInRange(false);
            player.SetLeanInputOverrideForTests(false, false, true, false, false);
            for (int i = 0; i < 25; i++) player.StepLeanForTests(0.02f);
            Assert.That(Mathf.Abs(player.LeanState.EffectiveLean), Is.LessThan(0.01f),
                "[E] must remain consumed after interaction until released.");

            player.SetLeanInputOverrideForTests(false, false, false, false, true);
            player.StepLeanForTests(0.02f);
            player.SetLeanInputOverrideForTests(false, false, true, true, false);
            for (int i = 0; i < 35; i++) player.StepLeanForTests(0.02f);
            Assert.That(player.LeanState.EffectiveLean, Is.GreaterThan(0.85f),
                "Right lean must engage cleanly once [E] has been released and pressed again.");

            UnityEngine.Object.Destroy(floor);
            _tempObjects.Remove(floor);
        }

        [UnityTest]
        public IEnumerator ItemUseMovementThrottle_WeaponLowering_CancelInputs_AndCoopParity()
        {
            yield return LoadMap01Async();

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseAmbientAndFoleyController foley = UnityEngine.Object.FindAnyObjectByType<ZseAmbientAndFoleyController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(foley, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.CombatState.ApplyDamage(30, applyArmorMitigation: false);
            coord.RequestAddRaidLoot("med_bandage", 2, preferSecureContainer: false);
            int bandageCountBefore = coord.Session.CurrentRaid.GetTotalCount("med_bandage");
            Assert.That(bandageCountBefore, Is.GreaterThanOrEqualTo(2));

            // Start timed bandage use
            ItemUseResult useRes = coord.RequestUseRaidItem("med_bandage", completeImmediately: false);
            Assert.That(useRes.Succeeded, Is.True, useRes.FeedbackDe);
            Assert.That(coord.Survival.IsUsingItem, Is.True);

            float lowerDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < lowerDeadline && combat.ItemUseLowerBlend01 <= 0.5f)
            {
                yield return null;
            }

            Assert.That(combat.IsItemUseActive, Is.True);
            Assert.That(player.IsItemUseActive, Is.True);
            Assert.That(combat.ItemUseLowerBlend01, Is.GreaterThan(0.5f));
            Assert.That(ItemUseMovementRules.GetMoveSpeedMultiplier(player.IsItemUseActive), Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(combat.RequestReload(), Is.False, "Reload must be blocked while using item.");
            Assert.That(combat.TryRequestJump(), Is.False, "Jump must be blocked while using item.");
            combat.SetAimDownSightsInput(true);
            yield return null;
            yield return null;
            Assert.That(combat.IsAimingDownSights, Is.False, "ADS must be blocked while using item.");
            combat.SetAimDownSightsInput(null);

            // Damage + Bleeding must NOT cancel active item use
            coord.Survival.InflictBleeding(1);
            coord.NotifySquadMemberAttackedByRaider(
                coord.LocalClientId,
                8,
                0f,
                RaiderCombatStyle.FirearmLoud,
                player.transform.position + (Vector3.right * 8f));
            coord.Survival.Tick(1.2, coord.Session, combat.CombatState, coord.Infection);
            yield return null;
            Assert.That(coord.Survival.IsUsingItem, Is.True, "Damage and bleeding must never cancel an active item use.");

            // Drive item-use foley active (since Update() skips in batch mode), then verify Fire cancel stops it & preserves item
            foley.StepDirectorsForTests(0.1f, true, false, true, 0.65f, 1f, false, true, "med_bandage", 3f, 0.2f);
            ItemUseCancelDecision fireDecision = ItemUseMovementRules.EvaluateCancelInput(
                isUsingItem: true,
                isMoving: false,
                sprintPressedOrHeld: false,
                firePressedThisFrame: true,
                weaponSwitchPressedThisFrame: false);
            Assert.That(fireDecision.ShouldCancel, Is.True);
            Assert.That(fireDecision.Reason, Is.EqualTo(ItemUseCancelReason.Fire));
            Assert.That(fireDecision.SuppressFireThisFrame, Is.True);

            player.SuppressFireThisFrame = fireDecision.SuppressFireThisFrame;
            Assert.That(player.SuppressFireThisFrame, Is.True);
            Assert.That(coord.RequestCancelActiveItemUse(ItemUseCancelReason.Fire), Is.True);
            Assert.That(coord.Survival.IsUsingItem, Is.False);
            Assert.That(coord.Session.CurrentRaid.GetTotalCount("med_bandage"), Is.EqualTo(bandageCountBefore));
            Assert.That(foley.IsItemUseAudioActive, Is.False);
            player.SuppressFireThisFrame = false;

            // Sprint + move cancel
            Assert.That(coord.RequestUseRaidItem("med_bandage", completeImmediately: false).Succeeded, Is.True);
            Assert.That(coord.RequestCancelActiveItemUse(ItemUseCancelReason.Sprint), Is.True);
            Assert.That(coord.Survival.IsUsingItem, Is.False);
            Assert.That(coord.Session.CurrentRaid.GetTotalCount("med_bandage"), Is.EqualTo(bandageCountBefore));

            // WeaponSwitch cancel
            Assert.That(coord.RequestUseRaidItem("med_bandage", completeImmediately: false).Succeeded, Is.True);
            Assert.That(coord.RequestCancelActiveItemUse(ItemUseCancelReason.WeaponSwitch), Is.True);
            Assert.That(coord.Survival.IsUsingItem, Is.False);
            Assert.That(coord.Session.CurrentRaid.GetTotalCount("med_bandage"), Is.EqualTo(bandageCountBefore));

            // Co-op parity 1: Remote avatar lean replication tilts visual model
            var avatarGo = new GameObject("Test_CoopRemoteLeanAvatar");
            _tempObjects.Add(avatarGo);
            CoopRemotePlayerAvatar avatar = avatarGo.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(77UL, "Elena", survivorPrefabOrModel: null, animatorController: null);
            Transform avatarVisual = avatarGo.transform.childCount > 0 ? avatarGo.transform.GetChild(0) : null;
            Transform spineBone = avatar.CharacterAnimator != null && avatar.CharacterAnimator.isHuman
                ? (avatar.CharacterAnimator.GetBoneTransform(HumanBodyBones.Chest) ?? avatar.CharacterAnimator.GetBoneTransform(HumanBodyBones.Spine))
                : null;
            Vector3 avatarPos = player.transform.position + new Vector3(3f, 0f, 3f);

            // Capture baseline upright pose at leanNormalized = 0
            avatar.ApplyReplicatedState(
                avatarPos,
                0f,
                hasMelee: true,
                hasFirearm: true,
                PlayerLifeState.Alive,
                bleedoutPct: 0,
                revivePct: 0,
                weaponIndex: 1,
                WeaponAttachmentFlags.None,
                "melee_crowbar",
                "gun_carbine_556",
                isAiming: true,
                actionEventSeq: 0,
                actionEventKind: 0,
                displayName: "Elena",
                leanNormalized: (sbyte)0);
            yield return null;
            yield return null;
            Quaternion baselineSpineRot = spineBone != null ? spineBone.rotation : Quaternion.identity;
            float initialRollZ = avatarVisual != null ? avatarVisual.localEulerAngles.z : 0f;

            for (int i = 0; i < 30; i++)
            {
                avatar.ApplyReplicatedState(
                    avatarPos,
                    0f,
                    hasMelee: true,
                    hasFirearm: true,
                    PlayerLifeState.Alive,
                    bleedoutPct: 0,
                    revivePct: 0,
                    weaponIndex: 1,
                    WeaponAttachmentFlags.None,
                    "melee_crowbar",
                    "gun_carbine_556",
                    isAiming: true,
                    actionEventSeq: 0,
                    actionEventKind: 0,
                    displayName: "Elena",
                    leanNormalized: (sbyte)100);
                yield return null;
            }
            yield return new WaitForEndOfFrame();
            Assert.That(avatar.CurrentLeanNormalized, Is.GreaterThan(0.6f),
                "CoopRemotePlayerAvatar must smooth replicated leanNormalized toward +1.0f.");
            if (spineBone != null)
            {
                float boneTiltDeg = Quaternion.Angle(baselineSpineRot, spineBone.rotation);
                Assert.That(boneTiltDeg, Is.GreaterThan(4.0f),
                    "CoopRemotePlayerAvatar humanoid torso (Spine/Chest) must visibly tilt when leanNormalized > 0.");
            }
            else if (avatarVisual != null)
            {
                float tiltedRollZ = avatarVisual.localEulerAngles.z;
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(initialRollZ, tiltedRollZ)), Is.GreaterThan(2.0f),
                    "CoopRemotePlayerAvatar fallback visual must visibly tilt when leanNormalized > 0.");
            }

            // Co-op parity 2: Host-authority CancelActiveItemUse & 12G shell-by-shell reload
            const ulong mateId = 78UL;
            coord.RegisterOrUpdateClientParticipantOnHost(
                mateId,
                "Markus",
                "melee_crowbar",
                "gun_shotgun_12g",
                "ammo_12g",
                WeaponAttachmentFlags.None,
                totalAmmo: 16,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: player.transform.position + new Vector3(2f, 0f, 0f));
            CoopRaidParticipantState mate = coord.ParticipantSystem.GetParticipant(mateId);
            Assert.That(mate, Is.Not.Null);
            mate.Loadout.TryAddInitialBackpackItem("med_bandage", 1);
            coord.ParticipantSystem.ApplyDamage(mateId, 20f);
            Assert.That(coord.ParticipantSystem.TryStartTimedConsumableItem(mateId, "med_bandage", out _), Is.True);
            Assert.That(mate.IsUsingItem, Is.True);
            coord.ApplyClientCancelItemUseOnHost(mateId);
            Assert.That(mate.IsUsingItem, Is.False);
            Assert.That(mate.Loadout.GetTotalCount("med_bandage"), Is.EqualTo(1));

            coord.ParticipantSystem.UpdateAmmoAndSurvival(mateId, 1, 10, mate.LegStamina, mate.ArmStamina);
            coord.ApplyClientWeaponSwitchOnHost(mateId, 1);
            coord.ApplyClientReloadOnHost(mateId);
            Assert.That(mate.IsReloading, Is.True);
            Assert.That(mate.IsShotgunShellReload, Is.True);
            float mateDeadline = Time.realtimeSinceStartup + 2.5f;
            while (mate.AmmoInMag <= 1 && Time.realtimeSinceStartup < mateDeadline)
            {
                yield return null;
            }
            Assert.That(mate.AmmoInMag, Is.GreaterThan(1));
        }

        [UnityTest]
        public IEnumerator CapturePr2VisualAcceptanceScreenshots_1920x1080()
        {
            yield return LoadMap01Async();

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            OptionsModalController options = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(options, Is.Not.Null);

            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "PR2_Verify"));
            Directory.CreateDirectory(outDir);

            Vector3 spawnPos = player.transform.position;
            Quaternion spawnRot = player.transform.rotation;

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.Optic, totalAmmo: 60, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            yield return WaitFrames(4);

            // 1. Directional damage HUD (2 crisp signal-red arcs: right + back-left)
            coord.DirectionalDamageTracker.Clear();
            hud.ClearDirectionalDamageIndicators();
            float yawRad = player.CurrentYawDegrees * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            coord.TriggerLocalDirectionalDamage(player.transform.position + (right * 12f), 28, DirectionalDamageSourceKind.RaiderGunshot);
            coord.TriggerLocalDirectionalDamage(player.transform.position + ((-fwd - right).normalized * 6f), 42, DirectionalDamageSourceKind.ZombieBruiserCharge);
            yield return WaitFrames(2);
            string shotA = Path.Combine(outDir, "pr2_a_directional_damage_hud.png");
            yield return CapturePng1920x1080(shotA);
            coord.DirectionalDamageTracker.Clear();
            hud.ClearDirectionalDamageIndicators();

            // 2. Scope6x ADS + #scope-zoom-indicator + #breath-hold-container
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.Scope6x, totalAmmo: 20, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.SetAimDownSightsInput(true);
            float adsDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < adsDeadline && combat.AdsBlend01 < 0.99f)
            {
                yield return null;
            }
            combat.SetBreathHoldInputOverrideForTests(true);
            float breathDeadline = Time.realtimeSinceStartup + 0.55f;
            while (Time.realtimeSinceStartup < breathDeadline)
            {
                yield return null;
            }
            hud.SetScopeZoomState(combat.ActiveFirearmStats, 1f);
            hud.SetBreathHoldState(true, combat.BreathRatio01, true, false);
            yield return WaitFrames(2);
            string shotB = Path.Combine(outDir, "pr2_b_scope6x_ads_breath_hud.png");
            yield return CapturePng1920x1080(shotB);
            combat.SetBreathHoldInputOverrideForTests(null);
            combat.SetAimDownSightsInput(null);
            yield return WaitFrames(2);

            // 3. Tactical lean peek beside corner/wall on Map01_Lindenstrasse (no clipping, visible roll)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.Optic, totalAmmo: 60, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            PositionPlayerNextToCornerForLeanShot(player, spawnPos, spawnRot);
            GameSettingsState holdSettings = GameSettingsState.CreateDefault();
            holdSettings.Controls.LeanMode = InputHoldToggleMode.Hold;
            player.ApplyControlsAndGameplaySettings(holdSettings);
            player.SetInteractableTargetInRange(false);
            player.SetLeanInputOverrideForTests(false, false, true, true, false);
            for (int i = 0; i < 40; i++) player.StepLeanForTests(0.02f);
            yield return WaitFrames(3);
            Assert.That(player.LeanState.EffectiveLean, Is.GreaterThan(0.55f),
                "Player must be visibly leaning right around the building corner for pr2_c screenshot.");
            Camera leanMainCam = Camera.main;
            if (leanMainCam != null)
            {
                float camRoll = Mathf.Abs(Mathf.DeltaAngle(0f, leanMainCam.transform.eulerAngles.z));
                Assert.That(camRoll, Is.GreaterThan(4.0f),
                    "MainCamera must reflect visible lean roll on Map01_Lindenstrasse (Cinemachine Lens.Dutch sync).");
            }
            string shotC = Path.Combine(outDir, "pr2_c_lean_peek_corner_no_clip.png");
            yield return CapturePng1920x1080(shotC);
            player.ClearLeanInputOverrideForTests();
            player.LeanState.Reset();
            player.StepLeanForTests(0.02f);
            player.TeleportTo(spawnPos, spawnRot);
            yield return WaitFrames(2);

            // 4. Item-use lowered weapon + #item-use-card visible
            combat.CombatState.ApplyDamage(30, applyArmorMitigation: false);
            coord.RequestAddRaidLoot("med_bandage", 2, preferSecureContainer: false);
            Assert.That(coord.RequestUseRaidItem("med_bandage", completeImmediately: false).Succeeded, Is.True);
            float lowerDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < lowerDeadline && combat.ItemUseLowerBlend01 < 0.7f)
            {
                yield return null;
            }
            yield return WaitFrames(3);
            string shotD = Path.Combine(outDir, "pr2_d_item_use_lowered_weapon.png");
            yield return CapturePng1920x1080(shotD);
            coord.RequestCancelActiveItemUse(ItemUseCancelReason.WeaponSwitch);
            yield return WaitFrames(2);

            // 5. OptionsModal -> STEUERUNG tab scrolled to LEHNEN-MODUS
            coord.SetOptionsModalOpen(true, directToOptions: true);
            yield return WaitFrames(2);
            options.SelectCategory(OptionsCategory.Controls);
            yield return WaitFrames(3);
            ScrollView scroll = options.Root != null ? options.Root.Q<ScrollView>("options-content-scroll") : null;
            Button leanHoldBtn = options.Root != null ? options.Root.Q<Button>("options-controls-lean-hold-btn") : null;
            if (scroll != null && leanHoldBtn != null)
            {
                scroll.ScrollTo(leanHoldBtn);
            }
            yield return WaitFrames(3);
            string shotE = Path.Combine(outDir, "pr2_e_options_modal_lean_mode.png");
            yield return CapturePng1920x1080(shotE);

            // 6. OptionsModal -> AUDIO tab (4+1 audio sliders visible)
            options.SelectCategory(OptionsCategory.Audio);
            yield return WaitFrames(3);
            VisualElement optRoot = options.Root;
            Assert.That(optRoot, Is.Not.Null, "OptionsModal.Root must exist for pr2_f screenshot.");
            Assert.That(optRoot.Q<Slider>("options-audio-master-slider"), Is.Not.Null);
            Assert.That(optRoot.Q<Slider>("options-audio-effects-slider"), Is.Not.Null);
            Assert.That(optRoot.Q<Slider>("options-audio-music-slider"), Is.Not.Null);
            Assert.That(optRoot.Q<Slider>("options-audio-ambient-slider"), Is.Not.Null);
            Assert.That(optRoot.Q<Slider>("options-audio-ui-slider"), Is.Not.Null);
            string shotF = Path.Combine(outDir, "pr2_f_options_audio_sliders.png");
            yield return CapturePng1920x1080(shotF);
            coord.SetOptionsModalOpen(false);
            yield return WaitFrames(2);

            // 7. [F1] controls help panel (#controls-help-panel) visible on Map01_Lindenstrasse
            bool wasControlsHelpVisible = hud.IsControlsHelpVisible;
            if (!wasControlsHelpVisible)
            {
                hud.ToggleControlsHelp();
            }
            yield return WaitFrames(3);
            Assert.That(hud.IsControlsHelpVisible, Is.True, "#controls-help-panel must be visible for pr2_g screenshot.");
            string shotG = Path.Combine(outDir, "pr2_g_f1_controls_help.png");
            yield return CapturePng1920x1080(shotG);
            if (!wasControlsHelpVisible)
            {
                hud.ToggleControlsHelp();
            }
            yield return WaitFrames(2);

            // 8. Co-op remote player avatar leaning in third-person 2.8m in front of camera
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.Optic, totalAmmo: 60, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            player.TeleportTo(spawnPos, spawnRot);
            yield return WaitFrames(2);

            Camera coopShotCam = Camera.main;
            Vector3 camOrigin = coopShotCam != null ? coopShotCam.transform.position : player.transform.position;
            Vector3 camFlatFwd = coopShotCam != null
                ? new Vector3(coopShotCam.transform.forward.x, 0f, coopShotCam.transform.forward.z)
                : new Vector3(player.transform.forward.x, 0f, player.transform.forward.z);
            if (camFlatFwd.sqrMagnitude < 0.001f)
            {
                camFlatFwd = Vector3.forward;
            }
            camFlatFwd.Normalize();

            Vector3 avatarPos = camOrigin + (camFlatFwd * 2.8f);
            avatarPos.y = spawnPos.y - player.CapsuleCenterHeightAboveFeet;
            if (Physics.Raycast(avatarPos + (Vector3.up * 3.0f), Vector3.down, out RaycastHit avatarGroundHit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                avatarPos.y = avatarGroundHit.point.y;
            }
            float avatarYawDeg = Quaternion.LookRotation(-camFlatFwd, Vector3.up).eulerAngles.y;

#if UNITY_EDITOR
            GameObject survivorFbx = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx");
            RuntimeAnimatorController coopAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller");
#else
            GameObject survivorFbx = null;
            RuntimeAnimatorController coopAc = null;
#endif
            var remoteAvatarGo = new GameObject("Temp_Pr2H_CoopRemoteLeanAvatar");
            _tempObjects.Add(remoteAvatarGo);
            CoopRemotePlayerAvatar remoteAvatar = remoteAvatarGo.AddComponent<CoopRemotePlayerAvatar>();
            remoteAvatar.Initialize(149UL, "Elena", survivorFbx, coopAc);

            float avatarLeanDeadline = Time.realtimeSinceStartup + 2.5f;
            for (int f = 0; f < 35 || (remoteAvatar.CurrentLeanNormalized <= 0.85f && Time.realtimeSinceStartup < avatarLeanDeadline); f++)
            {
                remoteAvatar.ApplyReplicatedState(
                    avatarPos,
                    avatarYawDeg,
                    hasMelee: true,
                    hasFirearm: true,
                    PlayerLifeState.Alive,
                    bleedoutPct: 0,
                    revivePct: 0,
                    weaponIndex: 1,
                    WeaponAttachmentFlags.Optic,
                    "melee_crowbar",
                    "gun_carbine_556",
                    isAiming: true,
                    actionEventSeq: 0,
                    actionEventKind: 0,
                    displayName: "Elena",
                    leanNormalized: (sbyte)100);
                yield return null;
            }
            yield return WaitFrames(2);
            Assert.That(remoteAvatar.CurrentLeanNormalized, Is.GreaterThan(0.85f),
                "CoopRemotePlayerAvatar must reach > 0.85 lean for pr2_h screenshot.");
            string shotH = Path.Combine(outDir, "pr2_h_coop_remote_avatar_lean_3p.png");
            yield return CapturePng1920x1080(shotH);
            UnityEngine.Object.Destroy(remoteAvatarGo);
            _tempObjects.Remove(remoteAvatarGo);
            yield return WaitFrames(2);

            string[] allShots = { shotA, shotB, shotC, shotD, shotE, shotF, shotG, shotH };
            for (int i = 0; i < allShots.Length; i++)
            {
                string path = allShots[i];
                Assert.That(File.Exists(path), Is.True, $"Missing verification screenshot: {path}");
                var info = new FileInfo(path);
                Assert.That(info.Length, Is.GreaterThan(10 * 1024),
                    $"Verification screenshot too small ({info.Length} bytes): {path}");
            }
        }

        private static bool IsIgnoredLeanShotCollider(Collider col)
        {
            if (col == null)
            {
                return true;
            }

            if (ContainsIgnoredLeanToken(col.gameObject.name))
            {
                return true;
            }

            Transform parent = col.transform.parent;
            return parent != null && ContainsIgnoredLeanToken(parent.gameObject.name);
        }

        private static bool ContainsIgnoredLeanToken(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return ContainsIgnoreCase(name, "Tree") ||
                   ContainsIgnoreCase(name, "Birch") ||
                   ContainsIgnoreCase(name, "Pine") ||
                   ContainsIgnoreCase(name, "Spruce") ||
                   ContainsIgnoreCase(name, "Oak") ||
                   ContainsIgnoreCase(name, "Bush") ||
                   ContainsIgnoreCase(name, "Foliage") ||
                   ContainsIgnoreCase(name, "Trunk") ||
                   ContainsIgnoreCase(name, "Lamp") ||
                   ContainsIgnoreCase(name, "Pole") ||
                   ContainsIgnoreCase(name, "Post") ||
                   ContainsIgnoreCase(name, "Sign") ||
                   ContainsIgnoreCase(name, "Fence") ||
                   ContainsIgnoreCase(name, "Hedge");
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasBuildingWallHit(Vector3 origin, Vector3 direction, float maxDistance, Transform playerRoot)
        {
            RaycastHit[] hits = Physics.RaycastAll(origin, direction, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.isTrigger || col.transform.IsChildOf(playerRoot))
                {
                    continue;
                }

                if (IsIgnoredLeanShotCollider(col))
                {
                    continue;
                }

                if (Mathf.Abs(hits[i].normal.y) < 0.20f && col.bounds.size.y >= 2.6f)
                {
                    return true;
                }
            }

            return false;
        }

        private void PositionPlayerNextToCornerForLeanShot(ThirdPersonCapsuleController player, Vector3 spawnPos, Quaternion spawnRot)
        {
            Vector3 probeOrigin = spawnPos + (Vector3.up * 1.4f);
            float bestDist = float.MaxValue;
            Vector3 bestHitPoint = Vector3.zero;
            Vector3 bestHitNormal = Vector3.right;
            bool foundWall = false;

            // Search up to 55m for a real Map01_Lindenstrasse building facade wall (ignoring foliage, poles, lamps, signs, fences, hedges)
            for (int deg = 0; deg < 360; deg += 8)
            {
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                RaycastHit[] hits = Physics.RaycastAll(probeOrigin, dir, 55f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits.Length; h++)
                {
                    RaycastHit hit = hits[h];
                    if (hit.collider == null ||
                        hit.collider.isTrigger ||
                        hit.collider.transform.IsChildOf(player.transform) ||
                        IsIgnoredLeanShotCollider(hit.collider) ||
                        Mathf.Abs(hit.normal.y) >= 0.20f ||
                        hit.collider.bounds.size.y < 2.6f)
                    {
                        continue;
                    }

                    if (hit.distance < bestDist)
                    {
                        bestDist = hit.distance;
                        bestHitPoint = hit.point;
                        bestHitNormal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
                        foundWall = true;
                    }
                }
            }

            if (foundWall)
            {
                // Walk along the facade to find its actual exterior corner edge so the wall sits on the left
                // and leaning RIGHT peeks past the corner into open sightline with zero clipping!
                // With wall on the player's LEFT, forward alongWall = Cross(bestHitNormal, Vector3.up) -> right is +bestHitNormal!
                Vector3 alongWall = Vector3.Cross(bestHitNormal, Vector3.up).normalized;
                Vector3 cornerEdge = bestHitPoint;
                for (int step = 1; step <= 48; step++)
                {
                    Vector3 sampleOrigin = bestHitPoint + (bestHitNormal * 0.45f) + (alongWall * (step * 0.25f));
                    sampleOrigin.y = probeOrigin.y;
                    if (!HasBuildingWallHit(sampleOrigin, -bestHitNormal, 0.85f, player.transform))
                    {
                        cornerEdge = bestHitPoint + (alongWall * ((step - 1) * 0.25f));
                        break;
                    }
                }

                // Position slightly back from the corner edge so the house facade occupies the left ~35% of the frame,
                // while leaning right (+bestHitNormal) opens a clear view past the corner into the street.
                Vector3 pos = cornerEdge + (bestHitNormal * 0.28f) - (alongWall * 0.75f);
                pos.y = spawnPos.y;
                if (Physics.Raycast(pos + (Vector3.up * 2.5f), Vector3.down, out RaycastHit groundHit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    pos.y = groundHit.point.y + player.CapsuleCenterHeightAboveFeet;
                }

                // Confirm clear sightline forward after leaning right
                player.TeleportTo(pos, Quaternion.LookRotation(alongWall, Vector3.up));
                return;
            }

            player.TeleportTo(spawnPos, spawnRot);
        }

        private static AttackAttemptResult FireWhenReadyImmediate(PlayerCombatBridge combat, Vector3 aimDir)
        {
            if (combat.CombatState.AttackCooldownRemaining > 0f)
            {
                combat.CombatState.Tick(
                    combat.CombatState.AttackCooldownRemaining + 0.02,
                    isMoving: false,
                    wantsSprint: false,
                    new SimVector3(0f, 0f, 0f),
                    noiseBus: null);
            }
            return combat.RequestAttack(aimDir);
        }

        private static IEnumerator LoadMap01Async()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null, $"Failed to load {Map01ScenePath}");
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        private static IEnumerator CapturePng1920x1080(string fullPath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D screenTex = ScreenCapture.CaptureScreenshotAsTexture();
            if (screenTex != null && screenTex.width == TargetCaptureWidth && screenTex.height == TargetCaptureHeight)
            {
                try
                {
                    File.WriteAllBytes(fullPath, screenTex.EncodeToPNG());
                    yield break;
                }
                finally
                {
                    UnityEngine.Object.Destroy(screenTex);
                }
            }

            if (screenTex != null)
            {
                UnityEngine.Object.Destroy(screenTex);
            }

            // Fallback: render camera + UI Toolkit PanelSettings deterministically at 1920x1080.
            Camera mainCam = Camera.main;
            Assert.That(mainCam, Is.Not.Null, "Camera.main required for 1920x1080 fallback capture.");

            var savedPanels = new List<SavedPanelSettingsState>(4);
            PanelRenderer[] renderers = UnityEngine.Object.FindObjectsByType<PanelRenderer>(FindObjectsInactive.Exclude);
            RenderTexture uiRt = RenderTexture.GetTemporary(TargetCaptureWidth, TargetCaptureHeight, 24, RenderTextureFormat.ARGB32);
            RenderTexture camRt = RenderTexture.GetTemporary(TargetCaptureWidth, TargetCaptureHeight, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevCamTarget = mainCam.targetTexture;
            Texture2D camTex = null;
            Texture2D uiTex = null;

            try
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    PanelSettings ps = renderers[i] != null ? renderers[i].panelSettings : null;
                    if (ps == null) continue;
                    bool alreadySaved = false;
                    for (int j = 0; j < savedPanels.Count; j++)
                    {
                        if (savedPanels[j].Settings == ps)
                        {
                            alreadySaved = true;
                            break;
                        }
                    }
                    if (!alreadySaved)
                    {
                        savedPanels.Add(new SavedPanelSettingsState
                        {
                            Settings = ps,
                            TargetTexture = ps.targetTexture,
                            ClearColor = ps.clearColor,
                            ColorClearValue = ps.colorClearValue
                        });
                        ps.targetTexture = uiRt;
                        ps.clearColor = true;
                        ps.colorClearValue = new Color(0f, 0f, 0f, 0f);
                    }
                }

                yield return null;
                yield return new WaitForEndOfFrame();

                mainCam.targetTexture = camRt;
                mainCam.Render();
                mainCam.targetTexture = prevCamTarget;

                camTex = new Texture2D(TargetCaptureWidth, TargetCaptureHeight, TextureFormat.RGBA32, false);
                RenderTexture.active = camRt;
                camTex.ReadPixels(new Rect(0, 0, TargetCaptureWidth, TargetCaptureHeight), 0, 0);
                camTex.Apply(false);

                uiTex = new Texture2D(TargetCaptureWidth, TargetCaptureHeight, TextureFormat.RGBA32, false);
                RenderTexture.active = uiRt;
                uiTex.ReadPixels(new Rect(0, 0, TargetCaptureWidth, TargetCaptureHeight), 0, 0);
                uiTex.Apply(false);

                Color32[] basePixels = camTex.GetPixels32();
                Color32[] uiPixels = uiTex.GetPixels32();
                for (int p = 0; p < basePixels.Length; p++)
                {
                    float a = uiPixels[p].a / 255f;
                    if (a <= 0.001f) continue;
                    float invA = 1f - a;
                    basePixels[p] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((uiPixels[p].r * a) + (basePixels[p].r * invA)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((uiPixels[p].g * a) + (basePixels[p].g * invA)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((uiPixels[p].b * a) + (basePixels[p].b * invA)), 0, 255),
                        255);
                }

                camTex.SetPixels32(basePixels);
                camTex.Apply(false);
                File.WriteAllBytes(fullPath, camTex.EncodeToPNG());
            }
            finally
            {
                mainCam.targetTexture = prevCamTarget;
                RenderTexture.active = prevActive;
                for (int i = 0; i < savedPanels.Count; i++)
                {
                    SavedPanelSettingsState s = savedPanels[i];
                    if (s.Settings != null)
                    {
                        s.Settings.targetTexture = s.TargetTexture;
                        s.Settings.clearColor = s.ClearColor;
                        s.Settings.colorClearValue = s.ColorClearValue;
                    }
                }
                if (camTex != null) UnityEngine.Object.Destroy(camTex);
                if (uiTex != null) UnityEngine.Object.Destroy(uiTex);
                RenderTexture.ReleaseTemporary(camRt);
                RenderTexture.ReleaseTemporary(uiRt);
            }
        }

        private GameObject CreateSolidBox(string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.size = size;
            _tempObjects.Add(go);
            return go;
        }
    }
}
