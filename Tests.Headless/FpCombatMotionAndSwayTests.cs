using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class FpCombatMotionAndSwayTests
    {
        private static PlayerCombatState CreateCatalogCombat(string firearmId, int totalAmmo, PlayerProgressionModifiers mods = null)
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var loadout = new ActiveRaidLoadout("melee_crowbar", firearmId, 2, itemsCfg);
            if (weaponCatalog.TryGetWeapon(firearmId, out WeaponDefinition def) && !string.IsNullOrWhiteSpace(def.AmmoItemId))
            {
                loadout.TryAddInitialBackpackItem(def.AmmoItemId, totalAmmo);
            }

            combat.ResetFromRaidLoadout(loadout, weaponCatalog: weaponCatalog, progressionModifiers: mods);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            return combat;
        }

        private static void FireRounds(PlayerCombatState combat, int count, NoiseEventBus bus)
        {
            for (int i = 0; i < count; i++)
            {
                AttackAttemptResult res = combat.TryAttack(SimVector3.Zero, bus);
                Assert.IsTrue(res.Succeeded, "Expected shot " + i + " to succeed.");
                combat.Tick(1.0, false, false, SimVector3.Zero, bus);
            }
        }

        [Test]
        public void ShotgunShellReload_PhasesIncrementAmmoImmediatelyAndEmitCues()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_shotgun_12g", 12);
            var stages = new List<WeaponReloadFoleyStage>();
            var variants = new List<int>();
            combat.ReloadStageTriggered += (s, v) =>
            {
                stages.Add(s);
                variants.Add(v);
            };

            FireRounds(combat, 3, bus);
            Assert.AreEqual(3, combat.AmmoInMagazine);
            Assert.AreEqual(6, combat.AmmoInReserve);

            Assert.IsTrue(combat.TryStartReload());
            Assert.IsTrue(combat.IsReloading);
            Assert.IsTrue(combat.IsShotgunShellReload);
            Assert.AreEqual(ShotgunReloadPhase.Start, combat.ActiveShotgunReloadPhase);

            float expectedTotal = 0.28f + (3f * 0.42f) + 0.34f;
            Assert.That(combat.ReloadTotalDurationSeconds, Is.EqualTo(expectedTotal).Within(0.001f));
            Assert.That(combat.ReloadRemainingSeconds, Is.EqualTo(expectedTotal).Within(0.001f));

            // Advance into Start phase mid-point
            combat.Tick(0.14, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(ShotgunReloadPhase.Start, combat.ActiveShotgunReloadPhase);
            Assert.That(combat.ShotgunShellStageProgress01, Is.EqualTo(0.5f).Within(0.02f));
            Assert.AreEqual(3, combat.AmmoInMagazine);

            // Finish Start -> enter InsertShell #1
            combat.Tick(0.14, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(ShotgunReloadPhase.InsertShell, combat.ActiveShotgunReloadPhase);
            Assert.AreEqual(0, stages.Count);

            // Complete shell #1
            combat.Tick(0.42, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(4, combat.AmmoInMagazine);
            Assert.AreEqual(5, combat.AmmoInReserve);
            Assert.AreEqual(1, combat.ShotgunShellsInsertedThisReload);
            Assert.AreEqual(ShotgunReloadPhase.InsertShell, combat.ActiveShotgunReloadPhase);
            Assert.AreEqual(1, stages.Count);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunShell, stages[0]);

            // Complete shell #2
            combat.Tick(0.42, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(5, combat.AmmoInMagazine);
            Assert.AreEqual(4, combat.AmmoInReserve);
            Assert.AreEqual(2, combat.ShotgunShellsInsertedThisReload);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunShell, stages[1]);

            // Complete shell #3 -> transitions to EndPump
            combat.Tick(0.42, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(6, combat.AmmoInMagazine);
            Assert.AreEqual(3, combat.AmmoInReserve);
            Assert.AreEqual(3, combat.ShotgunShellsInsertedThisReload);
            Assert.AreEqual(ShotgunReloadPhase.EndPump, combat.ActiveShotgunReloadPhase);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunShell, stages[2]);

            // Finish EndPump -> fires ShotgunPump and clears reload state
            combat.Tick(0.34, false, false, SimVector3.Zero, bus);
            Assert.IsFalse(combat.IsReloading);
            Assert.IsFalse(combat.IsShotgunShellReload);
            Assert.AreEqual(ShotgunReloadPhase.None, combat.ActiveShotgunReloadPhase);
            Assert.AreEqual(4, stages.Count);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunPump, stages[3]);
            Assert.AreEqual(0, variants[0]);
            Assert.AreEqual(1, variants[1]);
            Assert.AreEqual(2, variants[2]);
            Assert.AreEqual(3, variants[3]);
        }

        [Test]
        public void ShotgunShellReload_StopsEarlyWhenReserveRunsOutAndLargeTickFiresAll()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_shotgun_12g", 8);
            var stages = new List<WeaponReloadFoleyStage>();
            combat.ReloadStageTriggered += (s, _) => stages.Add(s);

            FireRounds(combat, 4, bus);
            Assert.AreEqual(2, combat.AmmoInMagazine);
            Assert.AreEqual(2, combat.AmmoInReserve);

            Assert.IsTrue(combat.TryStartReload());
            float expectedTotal = 0.28f + (2f * 0.42f) + 0.34f;
            Assert.That(combat.ReloadTotalDurationSeconds, Is.EqualTo(expectedTotal).Within(0.001f));

            // Large single dt jumps cleanly through Start, 2x InsertShell, and EndPump
            combat.Tick(5.0, false, false, SimVector3.Zero, bus);
            Assert.IsFalse(combat.IsReloading);
            Assert.AreEqual(4, combat.AmmoInMagazine);
            Assert.AreEqual(0, combat.AmmoInReserve);
            CollectionAssert.AreEqual(
                new[]
                {
                    WeaponReloadFoleyStage.ShotgunShell,
                    WeaponReloadFoleyStage.ShotgunShell,
                    WeaponReloadFoleyStage.ShotgunPump
                },
                stages);
        }

        [Test]
        public void ShotgunShellReload_ScalesWithProgressionModifiers()
        {
            var bus = new NoiseEventBus();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(50));
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(SkillTreeSystem.TryAllocateSkill(profile, "skill_firearms_handling", csCfg).Succeeded);
            }
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_basics", csCfg).Succeeded);
            }
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            PlayerCombatState baseCombat = CreateCatalogCombat("gun_shotgun_12g", 12);
            PlayerCombatState fastCombat = CreateCatalogCombat("gun_shotgun_12g", 12, mods);

            FireRounds(baseCombat, 2, bus);
            FireRounds(fastCombat, 2, bus);

            Assert.IsTrue(baseCombat.TryStartReload());
            Assert.IsTrue(fastCombat.TryStartReload());

            float baseReload = weaponCatalog.BuildWeaponStatsSnapshot("gun_shotgun_12g").ReloadSeconds;
            float fastReload = weaponCatalog.BuildWeaponStatsSnapshot("gun_shotgun_12g", WeaponAttachmentFlags.None, mods).ReloadSeconds;
            float expectedScale = fastReload / baseReload;
            Assert.That(fastCombat.ReloadTotalDurationSeconds, Is.LessThan(baseCombat.ReloadTotalDurationSeconds));
            Assert.That(fastCombat.ReloadTotalDurationSeconds, Is.EqualTo(baseCombat.ReloadTotalDurationSeconds * expectedScale).Within(0.002f));
        }

        [Test]
        public void ShotgunShellReload_PanicInterruptFiresImmediatelyWithoutEndPump()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_shotgun_12g", 12);
            var stages = new List<WeaponReloadFoleyStage>();
            combat.ReloadStageTriggered += (s, _) => stages.Add(s);

            FireRounds(combat, 3, bus);
            Assert.AreEqual(3, combat.AmmoInMagazine);

            Assert.IsTrue(combat.TryStartReload());
            // Advance through Start + 1 shell insert (3 -> 4)
            combat.Tick(0.28 + 0.42, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(4, combat.AmmoInMagazine);
            Assert.IsTrue(combat.IsReloading);
            Assert.IsTrue(combat.ShouldAttemptFire(triggerPressedThisFrame: true, triggerHeld: false));

            AttackAttemptResult panicShot = combat.TryAttack(SimVector3.Zero, bus);
            Assert.IsTrue(panicShot.Succeeded);
            Assert.AreEqual(AttackFailureReason.None, panicShot.FailureReason);
            Assert.IsFalse(combat.IsReloading);
            Assert.AreEqual(3, combat.AmmoInMagazine);
            CollectionAssert.AreEqual(new[] { WeaponReloadFoleyStage.ShotgunShell }, stages);
        }

        [Test]
        public void ShotgunShellReload_NoInterruptWhenMagazineEmpty()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_shotgun_12g", 12);
            FireRounds(combat, 6, bus);
            Assert.AreEqual(0, combat.AmmoInMagazine);

            Assert.IsTrue(combat.TryStartReload());
            Assert.IsFalse(combat.ShouldAttemptFire(triggerPressedThisFrame: true, triggerHeld: false));
            AttackAttemptResult failed = combat.TryAttack(SimVector3.Zero, bus);
            Assert.IsFalse(failed.Succeeded);
            Assert.AreEqual(AttackFailureReason.Reloading, failed.FailureReason);
            Assert.IsTrue(combat.IsReloading);
        }

        [Test]
        public void ShotgunShellReload_WeaponSwitchCancelsAndPreservesInsertedShells()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_shotgun_12g", 12);
            var stages = new List<WeaponReloadFoleyStage>();
            combat.ReloadStageTriggered += (s, _) => stages.Add(s);

            FireRounds(combat, 3, bus);
            Assert.IsTrue(combat.TryStartReload());
            combat.Tick(0.28 + 0.42, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(4, combat.AmmoInMagazine);
            Assert.IsTrue(combat.IsReloading);

            Assert.IsTrue(combat.SwitchWeapon(ActiveWeaponSlot.Melee));
            Assert.IsFalse(combat.IsReloading);
            Assert.AreEqual(ShotgunReloadPhase.None, combat.ActiveShotgunReloadPhase);
            Assert.AreEqual(4, combat.AmmoInMagazine);
            CollectionAssert.AreEqual(new[] { WeaponReloadFoleyStage.ShotgunShell }, stages);

            // Switching back to Firearm keeps inserted shell count and does not auto-resume reload
            Assert.IsTrue(combat.SwitchWeapon(ActiveWeaponSlot.Firearm));
            Assert.IsFalse(combat.IsReloading);
            Assert.AreEqual(4, combat.AmmoInMagazine);
        }

        [Test]
        public void MagazineReload_EmitsDeterministicStagesOncePerThresholdAndBlocksInterrupt()
        {
            var bus = new NoiseEventBus();
            PlayerCombatState combat = CreateCatalogCombat("gun_pistol_9mm", 24);
            var stages = new List<WeaponReloadFoleyStage>();
            combat.ReloadStageTriggered += (s, _) => stages.Add(s);

            FireRounds(combat, 2, bus);
            Assert.IsTrue(combat.TryStartReload());
            float total = combat.ReloadTotalDurationSeconds;
            Assert.IsFalse(combat.IsShotgunShellReload);

            Assert.IsFalse(combat.ShouldAttemptFire(true, false));
            AttackAttemptResult blocked = combat.TryAttack(SimVector3.Zero, bus);
            Assert.IsFalse(blocked.Succeeded);
            Assert.AreEqual(AttackFailureReason.Reloading, blocked.FailureReason);

            combat.Tick(total * 0.17, false, false, SimVector3.Zero, bus);
            Assert.AreEqual(0, stages.Count);

            combat.Tick(total * 0.05, false, false, SimVector3.Zero, bus);
            CollectionAssert.AreEqual(new[] { WeaponReloadFoleyStage.MagOut }, stages);

            combat.Tick(total * 0.42, false, false, SimVector3.Zero, bus);
            CollectionAssert.AreEqual(new[] { WeaponReloadFoleyStage.MagOut, WeaponReloadFoleyStage.MagIn }, stages);

            combat.Tick(total * 0.26, false, false, SimVector3.Zero, bus);
            CollectionAssert.AreEqual(
                new[] { WeaponReloadFoleyStage.MagOut, WeaponReloadFoleyStage.MagIn, WeaponReloadFoleyStage.BoltRack },
                stages);

            combat.Tick(total * 0.20, false, false, SimVector3.Zero, bus);
            Assert.IsFalse(combat.IsReloading);
            Assert.AreEqual(12, combat.AmmoInMagazine);
            Assert.AreEqual(3, stages.Count);

            // Large single tick fires all 3 stages in order once each
            stages.Clear();
            FireRounds(combat, 1, bus);
            Assert.IsTrue(combat.TryStartReload());
            combat.Tick(5.0, false, false, SimVector3.Zero, bus);
            Assert.IsFalse(combat.IsReloading);
            CollectionAssert.AreEqual(
                new[] { WeaponReloadFoleyStage.MagOut, WeaponReloadFoleyStage.MagIn, WeaponReloadFoleyStage.BoltRack },
                stages);
        }

        [Test]
        public void CoopHostAuthority_ShotgunReloadInterruptAndMagStages()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var system = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), itemsCfg);
            var events = new List<CoopParticipantReloadStageEvent>();

            var sgLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_shotgun_12g", 0, itemsCfg);
            CoopRaidParticipantState p1 = system.RegisterParticipant(1UL, "Alpha", sgLoadout, ammoInMag: 2, ammoReserve: 4, weaponCatalog: catalog);
            system.UpdateWeaponState(1UL, 1, "melee_crowbar", "gun_shotgun_12g", WeaponAttachmentFlags.None, catalog);

            // Empty mag cannot panic-interrupt
            p1.AmmoInMag = 0;
            Assert.IsTrue(system.TryStartParticipantReload(1UL, catalog));
            Assert.IsFalse(system.TryInterruptParticipantShotgunReloadForFire(1UL));
            Assert.IsTrue(system.CancelParticipantReload(1UL));

            // Loaded shotgun: insert 1 shell then panic-interrupt without EndPump
            p1.AmmoInMag = 2;
            p1.AmmoReserve = 4;
            Assert.IsTrue(system.TryStartParticipantReload(1UL, catalog));
            Assert.AreEqual(0, system.TickParticipantReloads(0.28 + 0.42, catalog, events));
            Assert.AreEqual(3, p1.AmmoInMag);
            Assert.AreEqual(3, p1.AmmoReserve);
            Assert.AreEqual(1, events.Count);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunShell, events[0].Stage);

            Assert.IsTrue(system.TryInterruptParticipantShotgunReloadForFire(1UL));
            Assert.IsFalse(p1.IsReloading);
            Assert.AreEqual(3, p1.AmmoInMag);

            // Complete full reload to 6 shells -> emits ShotgunPump
            Assert.IsTrue(system.TryStartParticipantReload(1UL, catalog));
            Assert.AreEqual(1, system.TickParticipantReloads(5.0, catalog, events));
            Assert.AreEqual(6, p1.AmmoInMag);
            Assert.AreEqual(0, p1.AmmoReserve);
            Assert.AreEqual(WeaponReloadFoleyStage.ShotgunPump, events[events.Count - 1].Stage);

            // Magazine participant stages + weapon switch cancels reload
            var pistolLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 0, itemsCfg);
            CoopRaidParticipantState p2 = system.RegisterParticipant(2UL, "Bravo", pistolLoadout, ammoInMag: 6, ammoReserve: 12, weaponCatalog: catalog);
            system.UpdateWeaponState(2UL, 1, "melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, catalog);
            Assert.IsTrue(system.TryStartParticipantReload(2UL, catalog));
            Assert.AreEqual(1, system.TickParticipantReloads(5.0, catalog, events));
            Assert.AreEqual(12, p2.AmmoInMag);
            Assert.AreEqual(3, events.Count);
            Assert.AreEqual(WeaponReloadFoleyStage.MagOut, events[0].Stage);
            Assert.AreEqual(WeaponReloadFoleyStage.MagIn, events[1].Stage);
            Assert.AreEqual(WeaponReloadFoleyStage.BoltRack, events[2].Stage);

            p2.AmmoInMag = 6;
            Assert.IsTrue(system.TryStartParticipantReload(2UL, catalog));
            Assert.IsTrue(system.UpdateWeaponState(2UL, 0, "melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, catalog));
            Assert.IsFalse(p2.IsReloading);
        }

        [Test]
        public void CoopHostAuthority_TimedItemUseCancelAndCompletion()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var system = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), itemsCfg);
            var loadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 0, itemsCfg);
            loadout.TryAddInitialBackpackItem("med_bandage", 2);

            CoopRaidParticipantState p1 = system.RegisterParticipant(1UL, "Alpha", loadout, maxHealth: 100f, ammoInMag: 12, ammoReserve: 12);
            system.ApplyDamage(1UL, 50f, causesBleed: true, bleedRoll01: 0.0);

            Assert.IsTrue(system.TryStartTimedConsumableItem(1UL, "med_bandage", out _));
            Assert.IsTrue(p1.IsUsingItem);

            // Non-fatal hit must not cancel item use
            system.ApplyDamage(1UL, 5f);
            Assert.IsTrue(p1.IsUsingItem);

            // Cancel preserves item count
            Assert.IsTrue(system.CancelActiveItemUse(1UL));
            Assert.IsFalse(p1.IsUsingItem);
            Assert.AreEqual(2, loadout.GetTotalCount("med_bandage"));

            // Re-start and finish cleanly
            var feedback = new List<string>();
            Assert.IsTrue(system.TryStartTimedConsumableItem(1UL, "med_bandage", out _));
            Assert.AreEqual(1, system.TickParticipantItemUses(10.0, feedback));
            Assert.IsFalse(p1.IsUsingItem);
            Assert.AreEqual(1, loadout.GetTotalCount("med_bandage"));
            Assert.IsFalse(p1.Survival.IsBleeding);
            Assert.AreEqual(1, feedback.Count);
        }

        [Test]
        public void FpWeaponMotionState_DrawDurationsSwapPointAndGuard()
        {
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("gun_pistol_9mm", WeaponClass.Pistol, 1.15f), Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("melee_combat_knife", WeaponClass.MeleeLight, 0.45f), Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("melee_police_baton", WeaponClass.MeleeLight, 0.75f), Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("gun_sniper_308", WeaponClass.Sniper, 4.45f), Is.EqualTo(0.48f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("gun_dmr_sks", WeaponClass.Dmr, 3.75f), Is.EqualTo(0.48f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("melee_sledgehammer", WeaponClass.MeleeHeavy, 4.20f), Is.EqualTo(0.48f).Within(0.001f));
            Assert.That(FpWeaponMotionState.ComputeDrawDurationSeconds("melee_fire_axe", WeaponClass.MeleeHeavy, 2.65f), Is.EqualTo(0.48f).Within(0.001f));

            Assert.IsFalse(FpWeaponMotionState.IsHeavyWeapon("gun_pistol_9mm", WeaponClass.Pistol, 1.15f));
            Assert.IsTrue(FpWeaponMotionState.IsHeavyWeapon("gun_sniper_308", WeaponClass.Sniper, 4.45f));
            Assert.IsTrue(FpWeaponMotionState.IsHeavyWeapon("melee_fire_axe", WeaponClass.MeleeHeavy, 2.65f));

            var motion = new FpWeaponMotionState();
            Assert.IsTrue(motion.CanFireOrAds);

            motion.BeginWeaponSwitch(ActiveWeaponSlot.Melee, ActiveWeaponSlot.Firearm, "gun_sniper_308", WeaponClass.Sniper, 4.45f);
            Assert.IsTrue(motion.IsDrawing);
            Assert.IsTrue(motion.IsCurrentSwitchHeavy);
            Assert.IsFalse(motion.CanFireOrAds);

            motion.EnforceDrawFireGuard = false;
            Assert.IsTrue(motion.CanFireOrAds);
            motion.EnforceDrawFireGuard = true;
            Assert.IsFalse(motion.CanFireOrAds);

            // Just before 0.45 -> no swap yet
            Assert.IsFalse(motion.Tick(0.48f * 0.40f));
            Assert.IsFalse(motion.ShouldSwapVisualModel);

            // Crossing 0.45 -> swap fires strictly once
            Assert.IsTrue(motion.Tick(0.48f * 0.10f));
            Assert.IsTrue(motion.ShouldSwapVisualModel);
            Assert.IsTrue(motion.ConsumeSwapSignal());
            Assert.IsFalse(motion.ShouldSwapVisualModel);

            // Rest of draw does not emit swap again
            Assert.IsFalse(motion.Tick(0.48f * 0.60f));
            Assert.IsFalse(motion.IsDrawing);
            Assert.IsTrue(motion.CanFireOrAds);
        }

        [Test]
        public void FpWeaponMotionCurves_BoundariesAreExactZeroAndNoClipping()
        {
            AssertPoseZero(FpWeaponMotionCurves.EvaluateSwitchPose(0f, false));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateSwitchPose(1f, false));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateSwitchPose(0f, true));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateSwitchPose(1f, true));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateReloadPose(false, ShotgunReloadPhase.None, 0f, 0f));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateReloadPose(false, ShotgunReloadPhase.None, 1f, 0f));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.None, 0.5f, 0.5f));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.Start, 0f, 0f));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.EndPump, 1f, 1f));
            AssertPoseZero(FpWeaponMotionCurves.EvaluateItemUseLowerPose(0f));

            bool sawMagIk = false;
            bool sawShotgunIk = false;
            for (int i = 0; i <= 40; i++)
            {
                float t = i / 40f;
                FpWeaponPoseOffset swL = FpWeaponMotionCurves.EvaluateSwitchPose(t, false);
                FpWeaponPoseOffset swH = FpWeaponMotionCurves.EvaluateSwitchPose(t, true);
                FpWeaponPoseOffset mag = FpWeaponMotionCurves.EvaluateReloadPose(false, ShotgunReloadPhase.None, t, 0f);
                FpWeaponPoseOffset sgStart = FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.Start, t, t);
                FpWeaponPoseOffset sgShell = FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.InsertShell, t, t);
                FpWeaponPoseOffset sgPump = FpWeaponMotionCurves.EvaluateReloadPose(true, ShotgunReloadPhase.EndPump, t, t);
                FpWeaponPoseOffset item = FpWeaponMotionCurves.EvaluateItemUseLowerPose(t);

                Assert.GreaterOrEqual(swL.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(swH.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(mag.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(sgStart.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(sgShell.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(sgPump.PosZ, FpWeaponMotionCurves.MinSafePosZ);
                Assert.GreaterOrEqual(item.PosZ, FpWeaponMotionCurves.MinSafePosZ);

                if (mag.LeftHandIkBlend01 > 0.9f) sawMagIk = true;
                if (sgShell.LeftHandIkBlend01 > 0.9f) sawShotgunIk = true;
            }

            Assert.IsTrue(sawMagIk);
            Assert.IsTrue(sawShotgunIk);
        }

        [Test]
        public void WeaponSwayAndBreathState_AmplitudesModifiersAndBreathLifecycle()
        {
            Assert.That(WeaponSwayAndBreathState.GetBaseAmplitudeDegrees(WeaponAttachmentFlags.None), Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(WeaponSwayAndBreathState.GetBaseAmplitudeDegrees(WeaponAttachmentFlags.Optic), Is.EqualTo(0.12f).Within(0.001f));
            Assert.That(WeaponSwayAndBreathState.GetBaseAmplitudeDegrees(WeaponAttachmentFlags.Scope3x), Is.EqualTo(0.42f).Within(0.001f));
            Assert.That(WeaponSwayAndBreathState.GetBaseAmplitudeDegrees(WeaponAttachmentFlags.Scope6x), Is.EqualTo(0.68f).Within(0.001f));

            float ironStanding = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.None, false, 1f, false, false, false);
            float ironCrouching = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.None, true, 1f, false, false, false);
            float bipodCrouching = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.Bipod, true, 1f, false, false, false);
            float stock = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.TacticalStock, false, 1f, false, false, false);
            float zeroStam = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.None, false, 0f, false, false, false);
            float bleed = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.None, false, 1f, true, false, false);
            float held = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.Scope6x, false, 1f, false, true, false);
            float exhausted = WeaponSwayAndBreathState.ComputeAmplitudeDegrees(WeaponAttachmentFlags.Scope6x, false, 1f, false, false, true);

            Assert.That(ironCrouching, Is.EqualTo(ironStanding * 0.65f).Within(0.0005f));
            Assert.That(bipodCrouching, Is.EqualTo(ironStanding * 0.30f).Within(0.0005f));
            Assert.That(stock, Is.EqualTo(ironStanding * 0.82f).Within(0.0005f));
            Assert.That(zeroStam, Is.EqualTo(ironStanding * 1.55f).Within(0.0005f));
            Assert.That(bleed, Is.EqualTo(ironStanding * 1.25f).Within(0.0005f));
            Assert.That(held, Is.EqualTo(0.68f * 0.20f).Within(0.0005f));
            Assert.That(exhausted, Is.EqualTo(0.68f * 1.35f).Within(0.0005f));

            var sway = new WeaponSwayAndBreathState();

            // Outside ADS -> zero sway & no HUD
            WeaponSwayStepResult hip = sway.Step(0.1f, 0f, WeaponAttachmentFlags.Scope6x, true, false, true, 1f, false, 1f);
            Assert.AreEqual(0f, hip.EffectiveAmplitudeDegrees);
            Assert.AreEqual(0f, hip.YawOffsetDegrees);
            Assert.AreEqual(0f, hip.PitchOffsetDegrees);
            Assert.IsFalse(hip.IsHoldingBreath);
            Assert.IsFalse(hip.ShouldShowBreathHud);

            // Iron sight full breath, not holding -> HUD hidden
            WeaponSwayStepResult ironIdle = sway.Step(0.1f, 1f, WeaponAttachmentFlags.None, true, false, false, 1f, false, 1f);
            Assert.IsFalse(ironIdle.ShouldShowBreathHud);

            // Scope6x in ADS -> HUD shown
            WeaponSwayStepResult scopeIdle = sway.Step(0.1f, 1f, WeaponAttachmentFlags.Scope6x, true, false, false, 1f, false, 1f);
            Assert.IsTrue(scopeIdle.ShouldShowBreathHud);

            // Start holding breath -> event fires and sway drops 80%
            WeaponSwayStepResult startHold = sway.Step(0.5f, 1f, WeaponAttachmentFlags.Scope6x, true, false, true, 1f, false, 1f);
            Assert.IsTrue(startHold.IsHoldingBreath);
            Assert.IsTrue(startHold.BreathHoldStartedThisStep);
            Assert.IsFalse(startHold.BreathHoldEndedThisStep);
            Assert.That(startHold.EffectiveAmplitudeDegrees, Is.EqualTo(0.68f * 0.20f).Within(0.001f));
            Assert.That(sway.BreathRemainingSeconds, Is.EqualTo(5.0f).Within(0.001f));

            // Exhaust breath (remaining 5.0s) -> enters 2.2s exhaustion recovery with 1.35x wobble
            WeaponSwayStepResult depleted = sway.Step(5.0f, 1f, WeaponAttachmentFlags.Scope6x, true, false, true, 1f, false, 1f);
            Assert.IsFalse(depleted.IsHoldingBreath);
            Assert.IsTrue(depleted.BreathHoldEndedThisStep);
            Assert.IsTrue(depleted.IsExhaustedRecovering);
            Assert.IsTrue(depleted.ShouldShowBreathHud);
            Assert.That(depleted.EffectiveAmplitudeDegrees, Is.EqualTo(0.68f * 1.35f).Within(0.001f));

            // Cannot re-hold during exhaustion recovery
            WeaponSwayStepResult duringRecovery = sway.Step(1.0f, 1f, WeaponAttachmentFlags.Scope6x, true, false, true, 1f, false, 1f);
            Assert.IsTrue(duringRecovery.IsExhaustedRecovering);
            Assert.IsFalse(duringRecovery.IsHoldingBreath);
            Assert.That(sway.BreathRemainingSeconds, Is.EqualTo(2.2f).Within(0.001f));

            // After full 2.5s regen, recovery ended and lungs are full
            WeaponSwayStepResult recovered = sway.Step(1.5f, 1f, WeaponAttachmentFlags.Scope6x, true, false, false, 1f, false, 1f);
            Assert.IsFalse(recovered.IsExhaustedRecovering);
            Assert.That(sway.BreathRatio01, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void Issue237_FpUnarmedMotionCurves_IdleWalkSprintCrouchPunchAndSafetyBounds()
        {
            // Exact zero at default bind state, bobIntensity=0, and full punch override
            AssertUnarmedPoseZero(FpUnarmedMotionCurves.Evaluate(0f, 0f, 0f, 0f, 0f, 1f, 0f));
            AssertUnarmedPoseZero(FpUnarmedMotionCurves.Evaluate(1.5f, 1.5f, 1f, 1f, 0f, 0f, 0f));
            AssertUnarmedPoseZero(FpUnarmedMotionCurves.Evaluate(1.5f, 1.5f, 1f, 1f, 0f, 1f, 1f));

            // NaN / Infinity inputs are sanitized cleanly
            FpUnarmedMotionPose sanitized = FpUnarmedMotionCurves.Evaluate(float.NaN, float.PositiveInfinity, float.NaN, float.NegativeInfinity, float.NaN, float.NaN, float.NaN);
            AssertUnarmedPoseZero(sanitized);

            // Idle breathing produces gentle live motion at rest
            FpUnarmedMotionPose idlePeak = FpUnarmedMotionCurves.Evaluate((float)(System.Math.PI * 0.5), 0f, 0f, 0f, 0f, 1f, 0f);
            Assert.That(idlePeak.RightPosY, Is.InRange(0.005f, 0.015f));
            Assert.That(idlePeak.LeftPosY, Is.InRange(0.004f, 0.015f));

            // Walk bob: clear footstep dip + counter-phase L/R pump in Z and Y
            FpUnarmedMotionPose walkA = FpUnarmedMotionCurves.Evaluate(0f, (float)(System.Math.PI * 0.5), 1f, 0f, 0f, 1f, 0f);
            FpUnarmedMotionPose walkB = FpUnarmedMotionCurves.Evaluate(0f, (float)(System.Math.PI * 1.5), 1f, 0f, 0f, 1f, 0f);
            Assert.That(walkA.RightPosZ, Is.GreaterThan(0.020f));
            Assert.That(walkA.LeftPosZ, Is.EqualTo(-walkA.RightPosZ).Within(0.0001f));
            Assert.That(walkA.RightPosZ - walkB.RightPosZ, Is.GreaterThanOrEqualTo(0.050f));
            Assert.That(walkA.RightPosY, Is.GreaterThan(walkA.LeftPosY));

            // Sprint cadence & amplitude exceed walk clearly
            float walkSpeed = FpUnarmedMotionCurves.ComputeStrideSpeedRadPerSec(0f, 0f);
            float sprintSpeed = FpUnarmedMotionCurves.ComputeStrideSpeedRadPerSec(1f, 0f);
            float crouchSpeed = FpUnarmedMotionCurves.ComputeStrideSpeedRadPerSec(0f, 1f);
            Assert.That(sprintSpeed, Is.GreaterThan(walkSpeed * 1.4f));
            Assert.That(crouchSpeed, Is.LessThan(walkSpeed));

            FpUnarmedMotionPose sprintA = FpUnarmedMotionCurves.Evaluate(0f, (float)(System.Math.PI * 0.5), 1f, 1f, 0f, 1f, 0f);
            Assert.That(sprintA.RightPosZ, Is.GreaterThan(walkA.RightPosZ * 1.8f));
            Assert.That(System.Math.Abs(sprintA.RightPitchDeg), Is.GreaterThan(System.Math.Abs(walkA.RightPitchDeg)));

            // Crouch dampens walk amplitude
            FpUnarmedMotionPose crouchWalk = FpUnarmedMotionCurves.Evaluate(0f, (float)(System.Math.PI * 0.5), 1f, 0f, 1f, 1f, 0f);
            Assert.That(crouchWalk.RightPosZ, Is.EqualTo(walkA.RightPosZ * FpUnarmedMotionCurves.CrouchAmplitudeMultiplier).Within(0.0005f));

            // Punch suppression smoothly releases back into locomotion
            FpUnarmedMotionPose halfSuppressed = FpUnarmedMotionCurves.Evaluate(0f, (float)(System.Math.PI * 0.5), 1f, 1f, 0f, 1f, 0.5f);
            Assert.That(halfSuppressed.RightPosZ, Is.EqualTo(sprintA.RightPosZ * 0.5f).Within(0.0005f));

            // Full 2pi sweep keeps both wrists safely in front of MinSafeWristZ
            for (int i = 0; i <= 64; i++)
            {
                float phase = (float)(i * System.Math.PI * 2.0 / 64.0);
                FpUnarmedMotionPose p = FpUnarmedMotionCurves.Evaluate(phase, phase, 1f, 1f, 0f, 1.5f, 0f);
                Assert.That(0.36f + p.RightPosZ, Is.GreaterThanOrEqualTo(FpUnarmedMotionCurves.MinSafeWristZ));
                Assert.That(0.40f + p.LeftPosZ, Is.GreaterThanOrEqualTo(FpUnarmedMotionCurves.MinSafeWristZ));
            }
        }

        private static void AssertUnarmedPoseZero(FpUnarmedMotionPose pose)
        {
            Assert.AreEqual(0f, pose.RightPosX);
            Assert.AreEqual(0f, pose.RightPosY);
            Assert.AreEqual(0f, pose.RightPosZ);
            Assert.AreEqual(0f, pose.LeftPosX);
            Assert.AreEqual(0f, pose.LeftPosY);
            Assert.AreEqual(0f, pose.LeftPosZ);
            Assert.AreEqual(0f, pose.RightPitchDeg);
            Assert.AreEqual(0f, pose.RightYawDeg);
            Assert.AreEqual(0f, pose.LeftPitchDeg);
            Assert.AreEqual(0f, pose.LeftYawDeg);
        }

        private static void AssertPoseZero(FpWeaponPoseOffset pose)
        {
            Assert.AreEqual(0f, pose.PosX);
            Assert.AreEqual(0f, pose.PosY);
            Assert.AreEqual(0f, pose.PosZ);
            Assert.AreEqual(0f, pose.PitchDeg);
            Assert.AreEqual(0f, pose.YawDeg);
            Assert.AreEqual(0f, pose.RollDeg);
            Assert.AreEqual(0f, pose.LeftHandIkBlend01);
            Assert.AreEqual(0f, pose.LeftHandLocalOffsetX);
            Assert.AreEqual(0f, pose.LeftHandLocalOffsetY);
            Assert.AreEqual(0f, pose.LeftHandLocalOffsetZ);
        }
    }
}
