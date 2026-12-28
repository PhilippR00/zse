using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CoreSimulationAuditRegressionTests
    {
        [Test]
        public void CoopEvaluateMemberRaidOutcome_ExtractedInfected_KeepsGearAndMarksHubInfection()
        {
            var lobby = new CoopLobbyState();
            var hostReq = new CoopJoinRequest("HOST", 3, 1000, 2, "Standard", false);
            var friendReq = new CoopJoinRequest("FRIEND", 2, 500, 1, "Standard", false);
            Assert.That(lobby.StartHosting(1UL, hostReq, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay).Succeeded, Is.True);
            Assert.That(lobby.TryAddClient(2UL, friendReq).Succeeded, Is.True);

            CoopPlayerHardcoreEvaluation eval = lobby.EvaluateMemberRaidOutcome(2UL, RaidOutcome.ExtractedInfected, extractedInfected: true);

            Assert.That(eval.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.ExtractedInfected));
            Assert.That(eval.KeepsCarriedGear, Is.True);
            Assert.That(eval.KeepsSecureContainerAndStash, Is.True);
            Assert.That(eval.KeepsXp, Is.True);
            Assert.That(eval.MarksInfectedInHub, Is.True);

            CoopLobbyMember friend = lobby.FindMemberByClientId(2UL);
            Assert.That(friend, Is.Not.Null);
            Assert.That(friend.IsInfectedInHub, Is.True);
            Assert.That(friend.IsReady, Is.False);
        }

        [Test]
        public void SecureContainerTransfer_RespectsDistinctCapacityAndKeepsMirrorsInSync()
        {
            var cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, true, 1, 0, 0, 0)), Is.True);

            // Fill SecureGrid up to capacity (3 entries: med_antidote + loot_canned_food + loot_water_bottle)
            Assert.That(session.CurrentRaid.TryAddFoundLoot("loot_canned_food", 1, false), Is.True);
            Assert.That(session.CurrentRaid.TryAddFoundLoot("loot_water_bottle", 1, false), Is.True);
            Assert.That(session.CurrentRaid.TryAddFoundLoot("loot_scrap_metal", 1, false), Is.True);

            GridItemPlacement food = FindFirstPlacement(session.CurrentRaid.BackpackGrid, "loot_canned_food");
            Assert.That(food, Is.Not.Null);
            Assert.That(session.CurrentRaid.TryTransferBetweenGrids(food.InstanceId, fromSecureContainer: false), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.EntryCount, Is.EqualTo(2));

            GridItemPlacement water = FindFirstPlacement(session.CurrentRaid.BackpackGrid, "loot_water_bottle");
            Assert.That(water, Is.Not.Null);
            Assert.That(session.CurrentRaid.TryTransferBetweenGrids(water.InstanceId, fromSecureContainer: false), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.EntryCount, Is.EqualTo(3));

            // 4th entry must be rejected at FixedEntryList(3) limit, keeping SecureGrid & SecureContainer mirror in sync
            GridItemPlacement scrap = FindFirstPlacement(session.CurrentRaid.BackpackGrid, "loot_scrap_metal");
            Assert.That(scrap, Is.Not.Null);
            Assert.That(session.CurrentRaid.TryTransferBetweenGrids(scrap.InstanceId, fromSecureContainer: false), Is.False);
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.SecureContainer.GetCount("loot_scrap_metal"), Is.EqualTo(0));
        }

        [Test]
        public void ReconcileStashGrid_PreservesManualPlacementsOnMinorAdditionsAndOverflow()
        {
            var cfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(cfg);
            profile.Stash.Clear();
            profile.StashGrid.Clear();

            Assert.That(profile.Stash.TryAdd("med_bandage", 1), Is.True);
            Assert.That(profile.StashGrid.IsUnlimitedList, Is.True);
            Assert.That(profile.StashGrid.TryPlaceNew("med_bandage", 1, 7, 8, false, cfg, out GridItemPlacement manual), Is.True);

            // Add another item only to legacy Stash, then reconcile -> existing placement survives in unlimited list!
            Assert.That(profile.Stash.TryAdd("loot_scrap_metal", 2), Is.True);
            profile.ReconcileStashGridWithLegacyContainer();

            GridItemPlacement preserved = profile.StashGrid.FindByInstanceId(manual.InstanceId);
            Assert.That(preserved, Is.Not.Null);
            Assert.That(preserved.Quantity, Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount("loot_scrap_metal"), Is.EqualTo(2));
        }

        [Test]
        public void SimulationTicks_IgnoreNaNAndInfinityInputsWithoutStatePoisoning()
        {
            var atmo = new AtmosphereAndFlashlightState(AtmosphereConfig.Default());
            atmo.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
            atmo.Tick(double.NaN);
            atmo.Tick(double.PositiveInfinity);
            Assert.That(double.IsNaN(atmo.BatteryPercent), Is.False);
            Assert.That(atmo.BatteryPercent, Is.EqualTo(100f));

            var enemiesCfg = EnemiesConfig.Default();
            var zombie = new EnemyAgentState(1, enemiesCfg.Walker, SimVector3.Zero);
            EnemyTickDecision zDec = zombie.TickMultiTarget(double.NaN, 1.0, SimVector3.Zero, new SimVector3(0, 0, 1), null, null);
            Assert.That(zDec.State, Is.Not.EqualTo(EnemyAiState.Dead));

            var raider = new RaiderAgentState(2, enemiesCfg.RaiderFirearm, SimVector3.Zero);
            RaiderTickDecision rDec = raider.Tick(double.NaN, 1.0, SimVector3.Zero, new SimVector3(0, 0, 1), null, null);
            Assert.That(rDec.State, Is.Not.EqualTo(RaiderAiState.Dead));

            var infection = new InfectionState(InfectionConfig.Default());
            Assert.That(infection.ApplyBiteWithRoll(0.5f, double.NaN), Is.False);
            Assert.That(infection.IsInfected, Is.False);

            var survival = new PlayerSurvivalState(SurvivalConfig.Default());
            Assert.That(survival.ApplyBiteBleedWithRoll(0.5f, double.NaN), Is.False);
            Assert.That(survival.BleedStacks, Is.EqualTo(0));
            survival.SetVitalsForTesting(float.NaN, float.PositiveInfinity, 0);
            Assert.That(float.IsNaN(survival.Hunger), Is.False);
            Assert.That(float.IsNaN(survival.Thirst), Is.False);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ApplySurvivalModifiers(100, float.NaN, float.NegativeInfinity, float.NaN);
            Assert.That(float.IsNaN(combat.EffectiveMaxMoveStamina), Is.False);
            Assert.That(float.IsNaN(combat.EffectiveMaxCombatStamina), Is.False);
            Assert.That(float.IsNaN(combat.SprintStaminaCostMultiplier), Is.False);
        }

        [Test]
        public void NightFlashlightSightRangeMultiplier_AboveOneExtendsEnemyAndRaiderVision()
        {
            var cfg = EnemiesConfig.Default();
            var zombie = new EnemyAgentState(1, cfg.Walker, SimVector3.Zero);
            var raider = new RaiderAgentState(2, cfg.RaiderFirearm, SimVector3.Zero);

            float beyondBaseZombie = cfg.Walker.SightRangeMeters * 1.10f;
            var zTarget = new SimVector3(0f, 0f, beyondBaseZombie);
            Assert.That(zombie.CanSeePlayer(SimVector3.Zero, new SimVector3(0, 0, 1), zTarget, true, 1.0f), Is.False);
            Assert.That(zombie.CanSeePlayer(SimVector3.Zero, new SimVector3(0, 0, 1), zTarget, true, 1.15f), Is.True);

            float beyondBaseRaider = cfg.RaiderFirearm.SightRangeMeters * 1.10f;
            var rTarget = new SimVector3(0f, 0f, beyondBaseRaider);
            Assert.That(raider.CanSeeTarget(SimVector3.Zero, new SimVector3(0, 0, 1), rTarget, true, 1.0f), Is.False);
            Assert.That(raider.CanSeeTarget(SimVector3.Zero, new SimVector3(0, 0, 1), rTarget, true, 1.15f), Is.True);
        }

        [Test]
        public void SimultaneousExtractionCompletion_BeatsRaidTimerMiaOnSameTick()
        {
            var cfg = ExtractionConfig.Default();
            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();

            // Advance until 8.01s remain on raid timer, enter quiet extraction on a 0.01s tick -> exactly 8.00s remain for both!
            double preElapsed = cfg.RaidDurationSeconds - cfg.QuietExtraction.CountdownSeconds - 0.01;
            Assert.That(exfil.Tick(preElapsed, null, SimVector3.Zero, bus, preElapsed), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exfil.Tick(0.01, ExtractionZoneType.QuietEdge, SimVector3.Zero, bus, preElapsed + 0.01), Is.EqualTo(RaidTimerUpdateResult.Running));

            // Advance until 0.05s before both extraction completion and MIA expiry
            double almost = cfg.QuietExtraction.CountdownSeconds - 0.05;
            Assert.That(exfil.Tick(almost, ExtractionZoneType.QuietEdge, SimVector3.Zero, bus, preElapsed + almost), Is.EqualTo(RaidTimerUpdateResult.Running));

            // Exact simultaneous completion tick: player finishes extraction -> Extracted must win!
            RaidTimerUpdateResult finalRes = exfil.Tick(0.05, ExtractionZoneType.QuietEdge, SimVector3.Zero, bus, cfg.RaidDurationSeconds);
            Assert.That(finalRes, Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exfil.HasCompletedExtraction, Is.True);
            Assert.That(exfil.IsRaidExpiredMia, Is.False);
        }

        [Test]
        public void ForceInfect_DoesNotExtendAlreadyRunningInfectionTimer()
        {
            var inf = new InfectionState(InfectionConfig.Default());
            Assert.That(inf.ForceInfect(), Is.True);
            inf.Tick(60.0);
            double remainingAfterTick = inf.RemainingSeconds;

            Assert.That(inf.ForceInfect(), Is.True);
            Assert.That(inf.RemainingSeconds, Is.EqualTo(remainingAfterTick).Within(0.001));
        }

        [Test]
        public void TimedBandageCompletion_DoesNotConsumeItemIfBleedingAlreadyStopped()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, true, 1, 0, 0, 0)), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            survival.InflictBleeding(1);
            int bandagesBefore = session.CurrentRaid.GetTotalCount("med_bandage");
            ItemUseResult start = survival.TryUseItem(session, combat, infection, "med_bandage", completeImmediately: false);
            Assert.That(start.Succeeded && start.StartedTimedUse, Is.True);

            // Bleeding stops before cast finishes
            survival.StopBleeding();
            SurvivalTickResult tickRes = survival.Tick(5.0, session, combat, infection);
            Assert.That(tickRes.CompletedItemUse, Is.False);
            Assert.That(session.CurrentRaid.GetTotalCount("med_bandage"), Is.EqualTo(bandagesBefore));
        }

        [Test]
        public void Sprint4Readiness_WeaponStatsSnapshotAndSquadCompletionWorkDeterministically()
        {
            var combatCfg = CombatAndNoiseConfig.Default();
            WeaponStatsSnapshot loud = WeaponStatsSnapshot.FromCombatConfig(combatCfg, ActiveWeaponSlot.Firearm, WeaponAttachmentFlags.None);
            WeaponStatsSnapshot suppressed = WeaponStatsSnapshot.FromCombatConfig(
                combatCfg,
                ActiveWeaponSlot.Firearm,
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine);

            Assert.That(loud.IsSuppressed, Is.False);
            Assert.That(suppressed.IsSuppressed, Is.True);
            Assert.That(suppressed.NoiseRadiusMeters, Is.LessThan(loud.NoiseRadiusMeters * 0.5f));
            Assert.That(suppressed.MagazineCapacity, Is.GreaterThan(loud.MagazineCapacity));

            var lobby = new CoopLobbyState();
            lobby.StartHosting(1UL, new CoopJoinRequest("HOST", 1, 0, 0, "Std", false), "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(2UL, new CoopJoinRequest("ALLY", 1, 0, 0, "Std", false));
            Assert.That(lobby.AreAllSquadMembersFinished(), Is.False);

            lobby.EvaluateMemberRaidOutcome(1UL, RaidOutcome.Died, false);
            Assert.That(lobby.AreAllSquadMembersFinished(), Is.False, "Squad must stay active while teammate is still in raid.");

            lobby.EvaluateMemberRaidOutcome(2UL, RaidOutcome.Extracted, false);
            Assert.That(lobby.AreAllSquadMembersFinished(), Is.True);
        }

        private static GridItemPlacement FindFirstPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId)
                {
                    return grid.Placements[i];
                }
            }

            return null;
        }
    }
}
