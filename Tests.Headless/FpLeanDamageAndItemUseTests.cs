using System;
using NUnit.Framework;

namespace ZSE.Core.Simulation.Tests
{
    public sealed class FpLeanDamageAndItemUseTests
    {
        // ============================================================
        // DirectionalDamageIndicatorTracker Tests
        // ============================================================

        [Test]
        public void DirectionalDamage_RelativeScreenAngle_MatchesUnityYawAndRotatesLive()
        {
            SimVector3 origin = SimVector3.Zero;

            // Player yaw 0 (+Z forward, +X right)
            Assert.That(DirectionalDamageIndicatorTracker.ComputeRelativeScreenAngleDegrees(origin, 0f, new SimVector3(0f, 0f, 10f)), Is.EqualTo(0f).Within(0.01f));
            Assert.That(DirectionalDamageIndicatorTracker.ComputeRelativeScreenAngleDegrees(origin, 0f, new SimVector3(10f, 0f, 0f)), Is.EqualTo(90f).Within(0.01f));
            Assert.That(DirectionalDamageIndicatorTracker.ComputeRelativeScreenAngleDegrees(origin, 0f, new SimVector3(-10f, 0f, 0f)), Is.EqualTo(-90f).Within(0.01f));
            float behind = DirectionalDamageIndicatorTracker.ComputeRelativeScreenAngleDegrees(origin, 0f, new SimVector3(0f, 0f, -10f));
            Assert.That(Math.Abs(behind), Is.EqualTo(180f).Within(0.01f));

            // Live rotation of an active slot as player turns right/left
            var tracker = new DirectionalDamageIndicatorTracker();
            tracker.RecordDirectionalHit(
                attackerWorldPos: new SimVector3(0f, 0f, 10f),
                playerWorldPos: origin,
                playerYawDegrees: 0f,
                damage: 20,
                maxHp: 100,
                sourceKind: DirectionalDamageSourceKind.ZombieMelee,
                isAimingDownSights: false,
                cameraBobIntensity: 1f);

            DirectionalDamageIndicatorSlot frontView = tracker.GetSlotView(0, origin, 0f);
            Assert.That(frontView.IsActive, Is.True);
            Assert.That(frontView.RelativeAngleDegrees, Is.EqualTo(0f).Within(0.01f));

            // Turning right to yaw +90 puts attacker (+Z) to the player's LEFT (-90)
            DirectionalDamageIndicatorSlot turnedRightView = tracker.GetSlotView(0, origin, 90f);
            Assert.That(turnedRightView.RelativeAngleDegrees, Is.EqualTo(-90f).Within(0.01f));

            // Turning left to yaw -90 puts attacker (+Z) to the player's RIGHT (+90)
            DirectionalDamageIndicatorSlot turnedLeftView = tracker.GetSlotView(0, origin, -90f);
            Assert.That(turnedLeftView.RelativeAngleDegrees, Is.EqualTo(90f).Within(0.01f));

            // Turning around to yaw 180 puts attacker (+Z) BEHIND (+-180)
            DirectionalDamageIndicatorSlot turnedBackView = tracker.GetSlotView(0, origin, 180f);
            Assert.That(Math.Abs(turnedBackView.RelativeAngleDegrees), Is.EqualTo(180f).Within(0.01f));
        }

        [Test]
        public void DirectionalDamage_MaxThreeSlots_ReplacesOldestOrWeakestAndFadesIn115Seconds()
        {
            var tracker = new DirectionalDamageIndicatorTracker();
            SimVector3 player = SimVector3.Zero;

            // Hit 1 (front), aged so it has lowest remaining time
            tracker.RecordDirectionalHit(new SimVector3(0f, 0f, 5f), player, 0f, 50, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            tracker.Tick(0.40f);
            // Hit 2 (right)
            tracker.RecordDirectionalHit(new SimVector3(5f, 0f, 0f), player, 0f, 50, 100, DirectionalDamageSourceKind.RaiderGunshot, false, 1f);
            tracker.Tick(0.20f);
            // Hit 3 (left)
            tracker.RecordDirectionalHit(new SimVector3(-5f, 0f, 0f), player, 0f, 50, 100, DirectionalDamageSourceKind.RaiderMelee, false, 1f);

            Assert.That(tracker.ActiveCount, Is.EqualTo(DirectionalDamageIndicatorTracker.MaxIndicators));

            // Hit 4 (behind) must evict the oldest hit (front, 0.55s left)
            tracker.RecordDirectionalHit(new SimVector3(0f, 0f, -5f), player, 0f, 50, 100, DirectionalDamageSourceKind.Tripwire, false, 1f);
            Assert.That(tracker.ActiveCount, Is.EqualTo(DirectionalDamageIndicatorTracker.MaxIndicators));

            bool foundFront = false;
            bool foundBehind = false;
            for (int i = 0; i < DirectionalDamageIndicatorTracker.MaxIndicators; i++)
            {
                DirectionalDamageIndicatorSlot slot = tracker.GetSlotView(i, player, 0f);
                if (Math.Abs(slot.RelativeAngleDegrees) < 1f) foundFront = true;
                if (Math.Abs(Math.Abs(slot.RelativeAngleDegrees) - 180f) < 1f) foundBehind = true;
            }
            Assert.That(foundFront, Is.False);
            Assert.That(foundBehind, Is.True);

            // Fade check: after half duration alpha ~ 0.5, after full FadeDurationSeconds all cleared
            tracker.Clear();
            tracker.RecordDirectionalHit(new SimVector3(5f, 0f, 0f), player, 0f, 20, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            tracker.Tick(DirectionalDamageIndicatorTracker.FadeDurationSeconds * 0.5f);
            DirectionalDamageIndicatorSlot midFade = tracker.GetSlotView(0, player, 0f);
            Assert.That(midFade.IsActive, Is.True);
            Assert.That(midFade.Alpha01, Is.EqualTo(0.5f).Within(0.01f));

            tracker.Tick(DirectionalDamageIndicatorTracker.FadeDurationSeconds * 0.5f + 0.01f);
            Assert.That(tracker.ActiveCount, Is.EqualTo(0));
            Assert.That(tracker.GetSlotView(0, player, 0f).IsActive, Is.False);
        }

        [Test]
        public void DirectionalDamage_SameAgeSaturation_ReplacesWeakestSeveritySlot()
        {
            var tracker = new DirectionalDamageIndicatorTracker();
            SimVector3 player = SimVector3.Zero;

            tracker.RecordDirectionalHit(new SimVector3(0f, 0f, 5f), player, 0f, 80, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            tracker.RecordDirectionalHit(new SimVector3(5f, 0f, 0f), player, 0f, 10, 100, DirectionalDamageSourceKind.RaiderGunshot, false, 1f); // weakest (0.2 clamped)
            tracker.RecordDirectionalHit(new SimVector3(-5f, 0f, 0f), player, 0f, 60, 100, DirectionalDamageSourceKind.RaiderMelee, false, 1f);

            tracker.RecordDirectionalHit(new SimVector3(0f, 0f, -5f), player, 0f, 90, 100, DirectionalDamageSourceKind.ZombieBruiserCharge, false, 1f);

            bool foundWeakRight = false;
            bool foundBehind = false;
            for (int i = 0; i < DirectionalDamageIndicatorTracker.MaxIndicators; i++)
            {
                DirectionalDamageIndicatorSlot slot = tracker.GetSlotView(i, player, 0f);
                if (Math.Abs(slot.RelativeAngleDegrees - 90f) < 1f) foundWeakRight = true;
                if (Math.Abs(Math.Abs(slot.RelativeAngleDegrees) - 180f) < 1f) foundBehind = true;
            }
            Assert.That(foundWeakRight, Is.False);
            Assert.That(foundBehind, Is.True);
        }

        [Test]
        public void DirectionalDamage_PunchCalibration_MeleeVsBruiserVsGunshotAdsAndBobScaling()
        {
            var tracker = new DirectionalDamageIndicatorTracker();
            SimVector3 player = SimVector3.Zero;
            SimVector3 rightAttacker = new SimVector3(6f, 0f, 0f);
            SimVector3 leftAttacker = new SimVector3(-6f, 0f, 0f);

            // Light zombie melee from right rolls head LEFT (positive Z roll in Unity left-handed coords)
            DirectionalDamageCameraPunch zombieLight = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 10, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            Assert.That(zombieLight.RollDegrees, Is.InRange(2.5f, 3.4f));

            // Light zombie melee from left rolls head RIGHT (negative Z roll)
            DirectionalDamageCameraPunch zombieLeft = tracker.RecordDirectionalHit(
                leftAttacker, player, 0f, 10, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            Assert.That(zombieLeft.RollDegrees, Is.LessThan(0f));
            Assert.That(Math.Abs(zombieLeft.RollDegrees), Is.EqualTo(zombieLight.RollDegrees).Within(0.01f));

            // Bruiser charge is strictly heaviest (up to 4.0 deg)
            DirectionalDamageCameraPunch bruiserHeavy = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.ZombieBruiserCharge, false, 1f);
            DirectionalDamageCameraPunch zombieHeavy = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.ZombieMelee, false, 1f);
            Assert.That(bruiserHeavy.RollDegrees, Is.GreaterThan(zombieHeavy.RollDegrees));
            Assert.That(bruiserHeavy.RollDegrees, Is.EqualTo(4.0f).Within(0.01f));

            // Raider gunshot: 1.0..1.8 deg, damped by 0.6x in ADS
            DirectionalDamageCameraPunch gunLight = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 10, 100, DirectionalDamageSourceKind.RaiderGunshot, false, 1f);
            DirectionalDamageCameraPunch gunHeavy = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.RaiderGunshot, false, 1f);
            DirectionalDamageCameraPunch gunHeavyAds = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.RaiderGunshot, true, 1f);

            Assert.That(gunLight.RollDegrees, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(gunHeavy.RollDegrees, Is.EqualTo(1.8f).Within(0.01f));
            Assert.That(gunHeavyAds.RollDegrees, Is.EqualTo(1.8f * 0.6f).Within(0.01f));

            // Half camera bob halves punch; zero camera bob yields exact zero punch
            DirectionalDamageCameraPunch halfBob = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.Tripwire, false, 0.5f);
            DirectionalDamageCameraPunch fullBob = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.Tripwire, false, 1f);
            Assert.That(halfBob.RollDegrees, Is.EqualTo(fullBob.RollDegrees * 0.5f).Within(0.01f));

            DirectionalDamageCameraPunch zeroBob = tracker.RecordDirectionalHit(
                rightAttacker, player, 0f, 100, 100, DirectionalDamageSourceKind.ZombieBruiserCharge, false, 0f);
            Assert.That(zeroBob.PitchDegrees, Is.EqualTo(0f));
            Assert.That(zeroBob.YawDegrees, Is.EqualTo(0f));
            Assert.That(zeroBob.RollDegrees, Is.EqualTo(0f));

            // Clamps hold across all axes
            Assert.That(Math.Abs(bruiserHeavy.PitchDegrees), Is.LessThanOrEqualTo(4.5f));
            Assert.That(Math.Abs(bruiserHeavy.YawDegrees), Is.LessThanOrEqualTo(3.5f));
            Assert.That(Math.Abs(bruiserHeavy.RollDegrees), Is.LessThanOrEqualTo(4.5f));
        }

        [Test]
        public void DirectionalDamage_UndirectedBleedOrEnvironment_CreatesNoArcAndZeroPunch()
        {
            var tracker = new DirectionalDamageIndicatorTracker();
            DirectionalDamageCameraPunch punch = tracker.RecordDirectionalHit(
                attackerWorldPos: new SimVector3(3f, 0f, 0f),
                playerWorldPos: SimVector3.Zero,
                playerYawDegrees: 0f,
                damage: 25,
                maxHp: 100,
                sourceKind: DirectionalDamageSourceKind.Undirected,
                isAimingDownSights: false,
                cameraBobIntensity: 1f);

            Assert.That(tracker.ActiveCount, Is.EqualTo(0));
            Assert.That(punch.PitchDegrees, Is.EqualTo(0f));
            Assert.That(punch.YawDegrees, Is.EqualTo(0f));
            Assert.That(punch.RollDegrees, Is.EqualTo(0f));
        }

        // ============================================================
        // PlayerLeanState Tests
        // ============================================================

        [Test]
        public void PlayerLean_HoldAndToggleModes_NeutralOnBothAndExpectedRollOffset()
        {
            var lean = new PlayerLeanState();

            // Hold left
            for (int i = 0; i < 30; i++)
            {
                lean.Step(0.05f, InputHoldToggleMode.Hold, true, i == 0, false, false, false, false, false, false, false);
            }
            Assert.That(lean.LeanTarget, Is.EqualTo(-1));
            Assert.That(lean.EffectiveLean, Is.EqualTo(-1f).Within(0.01f));
            Assert.That(lean.LateralOffsetMeters, Is.EqualTo(-PlayerLeanState.MaxLateralOffsetMeters).Within(0.005f));
            Assert.That(lean.RollDegrees, Is.EqualTo(PlayerLeanState.MaxRollDegrees).Within(0.05f));
            Assert.That(lean.MoveSpeedMultiplier, Is.EqualTo(PlayerLeanState.LeaningMoveSpeedMultiplier).Within(0.001f));
            Assert.That(lean.QuantizedNetworkValue, Is.EqualTo((sbyte)-100));
            Assert.That(PlayerLeanState.DequantizeNetworkValue(-100), Is.EqualTo(-1f).Within(0.001f));

            // Both Q+E held -> neutral 0
            lean.Step(0.05f, InputHoldToggleMode.Hold, true, false, true, true, false, false, false, false, false);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // Toggle mode right lean: press once -> +1, release -> stays +1, press again -> 0
            lean.Reset();
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, true, true, false, false, false, false, false);
            Assert.That(lean.LeanTarget, Is.EqualTo(1));
            for (int i = 0; i < 25; i++)
            {
                lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, false, false, i == 0, false, false, false, false);
            }
            Assert.That(lean.EffectiveLean, Is.EqualTo(1f).Within(0.01f));
            Assert.That(lean.RollDegrees, Is.EqualTo(-PlayerLeanState.MaxRollDegrees).Within(0.05f));
            Assert.That(lean.QuantizedNetworkValue, Is.EqualTo((sbyte)100));

            // Toggle off with second [E] press
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, true, true, false, false, false, false, false);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));
        }

        [Test]
        public void PlayerLean_ContextSmartE_InteractPriorityWithoutAds_LeanPriorityInAds()
        {
            var lean = new PlayerLeanState();

            // Without ADS + interactable in range -> [E] must NOT lean right
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, true, true, false,
                isAimingDownSights: false, hasInteractableTargetInRange: true, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));
            Assert.That(lean.IsLeaning, Is.False);

            // Same in Toggle mode
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, true, true, false,
                isAimingDownSights: false, hasInteractableTargetInRange: true, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // With ADS + interactable in range -> [E] ALWAYS leans right (when not consumed)
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, true, true, false,
                isAimingDownSights: true, hasInteractableTargetInRange: true, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.LeanTarget, Is.EqualTo(1));
        }

        [Test]
        public void PlayerLean_InteractKeyConsumptionGuard_BlocksHoldAndToggleUntilReleased()
        {
            var lean = new PlayerLeanState();

            // Frame 1: Interaction triggered by [E] press
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, true, true, false,
                isAimingDownSights: false, hasInteractableTargetInRange: true, interactionTriggeredByEThisFrame: true, forceReset: false);
            Assert.That(lean.IsInteractKeyConsumed, Is.True);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // Frame 2: Player keeps holding [E] after walking away from interactable and even entering ADS -> STILL blocked!
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, true, false, false,
                isAimingDownSights: true, hasInteractableTargetInRange: false, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.IsInteractKeyConsumed, Is.True);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // Toggle mode also stays blocked while consumed
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, true, true, false,
                isAimingDownSights: true, hasInteractableTargetInRange: false, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.IsInteractKeyConsumed, Is.True);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // Frame 3: Player releases [E] -> lock clears
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, false, false, true,
                isAimingDownSights: false, hasInteractableTargetInRange: false, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.IsInteractKeyConsumed, Is.False);

            // Frame 4: Fresh [E] press now leans right cleanly
            lean.Step(0.05f, InputHoldToggleMode.Hold, false, false, true, true, false,
                isAimingDownSights: false, hasInteractableTargetInRange: false, interactionTriggeredByEThisFrame: false, forceReset: false);
            Assert.That(lean.LeanTarget, Is.EqualTo(1));
        }

        [Test]
        public void PlayerLean_ForceResetAndWallClamp_ResetToggleAndClampOffsetRollNetworkValue()
        {
            var lean = new PlayerLeanState();

            // Toggle right lean and let it settle
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, true, true, false, false, false, false, false);
            for (int i = 0; i < 20; i++)
            {
                lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, false, false, false, false, false, false, false);
            }
            Assert.That(lean.EffectiveLean, Is.EqualTo(1f).Within(0.01f));

            // Wall clamp restricts right lean to 40%
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, false, false, false, false, false, false, false,
                maxAllowedLeft01: 1f, maxAllowedRight01: 0.4f);
            Assert.That(lean.EffectiveLean, Is.EqualTo(0.4f).Within(0.001f));
            Assert.That(lean.LateralOffsetMeters, Is.EqualTo(0.4f * PlayerLeanState.MaxLateralOffsetMeters).Within(0.001f));
            Assert.That(lean.RollDegrees, Is.EqualTo(-0.4f * PlayerLeanState.MaxRollDegrees).Within(0.01f));
            Assert.That(lean.QuantizedNetworkValue, Is.EqualTo((sbyte)40));

            // Force reset (e.g. sprint/jump/downed/UI/IsUsingItem) clears LeanTarget and Toggle state
            lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, false, false, false, false, false, false, forceReset: true);
            Assert.That(lean.LeanTarget, Is.EqualTo(0));

            // After forceReset ends with no input, lean returns smoothly to 0 and stays 0
            for (int i = 0; i < 30; i++)
            {
                lean.Step(0.05f, InputHoldToggleMode.Toggle, false, false, false, false, false, false, false, false, forceReset: false);
            }
            Assert.That(lean.EffectiveLean, Is.EqualTo(0f).Within(0.001f));
            Assert.That(lean.IsLeaning, Is.False);
            Assert.That(lean.MoveSpeedMultiplier, Is.EqualTo(1.0f));
        }

        // ============================================================
        // ItemUseMovementRules Tests
        // ============================================================

        [Test]
        public void ItemUseMovementRules_SpeedBlockCancelAndWeaponLowerBlend()
        {
            Assert.That(ItemUseMovementRules.GetMoveSpeedMultiplier(false), Is.EqualTo(1.0f));
            Assert.That(ItemUseMovementRules.GetMoveSpeedMultiplier(true), Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(ItemUseMovementRules.AreCombatActionsBlocked(false), Is.False);
            Assert.That(ItemUseMovementRules.AreCombatActionsBlocked(true), Is.True);

            // Not using item -> never cancels
            ItemUseCancelDecision idle = ItemUseMovementRules.EvaluateCancelInput(false, true, true, true, true);
            Assert.That(idle.ShouldCancel, Is.False);
            Assert.That(idle.SuppressFireThisFrame, Is.False);

            // Walking / crouching / standing still with sprint held -> does NOT cancel
            Assert.That(ItemUseMovementRules.EvaluateCancelInput(true, isMoving: true, sprintPressedOrHeld: false, false, false).ShouldCancel, Is.False);
            Assert.That(ItemUseMovementRules.EvaluateCancelInput(true, isMoving: false, sprintPressedOrHeld: true, false, false).ShouldCancel, Is.False);

            // Sprint while moving -> cancels without suppressing fire
            ItemUseCancelDecision sprintCancel = ItemUseMovementRules.EvaluateCancelInput(true, isMoving: true, sprintPressedOrHeld: true, false, false);
            Assert.That(sprintCancel.ShouldCancel, Is.True);
            Assert.That(sprintCancel.Reason, Is.EqualTo(ItemUseCancelReason.Sprint));
            Assert.That(sprintCancel.SuppressFireThisFrame, Is.False);
            Assert.That(sprintCancel.CancelToastDe, Is.EqualTo("Anwendung abgebrochen"));

            // Left-click fire -> cancels AND suppresses shot this frame
            ItemUseCancelDecision fireCancel = ItemUseMovementRules.EvaluateCancelInput(true, false, false, firePressedThisFrame: true, false);
            Assert.That(fireCancel.ShouldCancel, Is.True);
            Assert.That(fireCancel.Reason, Is.EqualTo(ItemUseCancelReason.Fire));
            Assert.That(fireCancel.SuppressFireThisFrame, Is.True);
            Assert.That(fireCancel.CancelToastDe, Is.EqualTo("Anwendung abgebrochen"));

            // Weapon switch -> cancels with WeaponSwitch priority
            ItemUseCancelDecision switchCancel = ItemUseMovementRules.EvaluateCancelInput(true, true, true, false, weaponSwitchPressedThisFrame: true);
            Assert.That(switchCancel.ShouldCancel, Is.True);
            Assert.That(switchCancel.Reason, Is.EqualTo(ItemUseCancelReason.WeaponSwitch));
            Assert.That(switchCancel.SuppressFireThisFrame, Is.False);

            // Weapon lower/raise blend
            float blend = ItemUseMovementRules.StepWeaponLowerBlend(0f, isUsingItem: true, dt: 0.05f);
            Assert.That(blend, Is.EqualTo(0.45f).Within(0.001f));
            blend = ItemUseMovementRules.StepWeaponLowerBlend(blend, isUsingItem: true, dt: 0.20f);
            Assert.That(blend, Is.EqualTo(1.0f));
            blend = ItemUseMovementRules.StepWeaponLowerBlend(blend, isUsingItem: false, dt: 0.05f);
            Assert.That(blend, Is.EqualTo(1.0f - (7.5f * 0.05f)).Within(0.001f));
            blend = ItemUseMovementRules.StepWeaponLowerBlend(blend, isUsingItem: false, dt: 0.50f);
            Assert.That(blend, Is.EqualTo(0.0f));
        }

        [Test]
        public void ItemUse_BleedDamageTick_DoesNotCancelActiveBandage()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 30, false, 1, 0, 0, 0)), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, session.CurrentRaid.AmmoItemId, wCat);
            combat.ApplyDamage(20);
            survival.InflictBleeding(2);

            ItemUseResult started = survival.TryUseItem(session, combat, infection, "med_bandage");
            Assert.That(started.StartedTimedUse, Is.True);
            Assert.That(survival.IsUsingItem, Is.True);

            // Tick long enough for bleeding DoT to apply damage, while bandage is still running
            SurvivalTickResult tick = survival.Tick(0.6, session, combat, infection);
            Assert.That(tick.BleedDamageApplied, Is.GreaterThan(0));
            Assert.That(combat.IsDead, Is.False);
            Assert.That(survival.IsUsingItem, Is.True);
        }

        // ============================================================
        // ControlsSettingsState.LeanMode Serialization Tests
        // ============================================================

        [Test]
        public void ControlsSettingsState_LeanMode_RoundTripNormalizeAndLegacyDefault()
        {
            GameSettingsState defaults = GameSettingsState.CreateDefault();
            Assert.That(defaults.Controls.LeanMode, Is.EqualTo(InputHoldToggleMode.Hold));

            // Roundtrip Toggle mode
            GameSettingsState custom = GameSettingsState.CreateDefault();
            custom.Controls.LeanMode = InputHoldToggleMode.Toggle;
            Assert.That(custom.SettingsEqual(defaults), Is.False);

            string json = GameSettingsSerializer.Serialize(custom);
            Assert.That(json, Does.Contain("\"leanMode\": \"Toggle\""));

            Assert.That(GameSettingsSerializer.TryDeserialize(json, out GameSettingsState roundTripped, out string error), Is.True, error);
            Assert.That(roundTripped.Controls.LeanMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(roundTripped.SettingsEqual(custom), Is.True);

            // Invalid enum normalizes to Hold
            GameSettingsState invalid = custom.Clone();
            invalid.Controls.LeanMode = (InputHoldToggleMode)99;
            invalid.Normalize();
            Assert.That(invalid.Controls.LeanMode, Is.EqualTo(InputHoldToggleMode.Hold));

            // Legacy JSON without leanMode defaults to Hold
            const string legacyJson = "{\"schemaVersion\":2,\"displayMode\":\"Fullscreen\",\"controls\":{\"mouseSensitivity\":1.2,\"adsMode\":\"Toggle\"}}";
            Assert.That(GameSettingsSerializer.TryDeserialize(legacyJson, out GameSettingsState legacy, out string legacyError), Is.True, legacyError);
            Assert.That(legacy.Controls.AdsMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(legacy.Controls.LeanMode, Is.EqualTo(InputHoldToggleMode.Hold));
        }
    }
}
