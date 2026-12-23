using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class RaiderOutpostAndNightEscalationTests
    {
        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static T LoadJson<T>(string fileName)
        {
            string path = GetDataPath(fileName);
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");
            var options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = false
            };
            T parsed = JsonSerializer.Deserialize<T>(File.ReadAllText(path), options);
            Assert.That(parsed, Is.Not.Null, $"Failed to parse {fileName}");
            return parsed;
        }

        private static List<OutpostBuildingCandidate> BuildSectorCandidates()
        {
            return new List<OutpostBuildingCandidate>
            {
                // Main POIs MUST NEVER be selected even when footprint & distances are ideal.
                new OutpostBuildingCandidate("poi_clinic_main", new SimVector3(380f, 0f, 380f), 190f, 0f, isMainPoi: true, groundFloorSpawnPointCount: 8),
                new OutpostBuildingCandidate("POI_Supermarket", new SimVector3(410f, 0f, 360f), 180f, 90f, isMainPoi: false, groundFloorSpawnPointCount: 8),
                new OutpostBuildingCandidate("res_flagged_poi", new SimVector3(430f, 0f, 390f), 185f, 45f, isMainPoi: true, groundFloorSpawnPointCount: 8),

                // Disqualified non-POIs (too close to spawn / exfil / main POI)
                new OutpostBuildingCandidate("res_near_spawn", new SimVector3(105f, 0f, 105f), 140f, 0f, isMainPoi: false, groundFloorSpawnPointCount: 5),
                new OutpostBuildingCandidate("res_near_exfil", new SimVector3(510f, 0f, 510f), 140f, 0f, isMainPoi: false, groundFloorSpawnPointCount: 5),
                new OutpostBuildingCandidate("res_near_poi", new SimVector3(360f, 0f, 370f), 140f, 0f, isMainPoi: false, groundFloorSpawnPointCount: 5),

                // 5 eligible non-POI candidates well outside 90m/75m/35m rules
                new OutpostBuildingCandidate("res_outpost_a", new SimVector3(240f, 0f, 430f), 130f, 15f, isMainPoi: false, groundFloorSpawnPointCount: 4),
                new OutpostBuildingCandidate("res_outpost_b", new SimVector3(280f, 0f, 220f), 150f, 90f, isMainPoi: false, groundFloorSpawnPointCount: 5),
                new OutpostBuildingCandidate("res_outpost_c", new SimVector3(460f, 0f, 200f), 160f, 180f, isMainPoi: false, groundFloorSpawnPointCount: 4),
                new OutpostBuildingCandidate("res_outpost_d", new SimVector3(180f, 0f, 300f), 120f, 270f, isMainPoi: false, groundFloorSpawnPointCount: 4),
                new OutpostBuildingCandidate("res_outpost_e", new SimVector3(330f, 0f, 120f), 145f, 35f, isMainPoi: false, groundFloorSpawnPointCount: 5)
            };
        }

        [Test]
        public void RaiderRoles_DeserializeFromJson_WithDistinctStatsArmorReactionAndWeapons()
        {
            EnemiesConfig cfg = EnemiesConfig.FromData(LoadJson<EnemiesConfigData>("enemies.json"));
            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.FromData(LoadJson<ItemsAndLoadoutsConfigData>("items_and_loadouts.json"));

            RaiderStyleConfig scout = cfg.GetRaiderByRole(RaiderRole.Scout);
            RaiderStyleConfig breacher = cfg.GetRaiderByRole(RaiderRole.Breacher);
            RaiderStyleConfig marksman = cfg.GetRaiderByRole(RaiderRole.Marksman);
            RaiderStyleConfig leader = cfg.GetRaiderByRole(RaiderRole.Leader);

            Assert.That(scout.Role, Is.EqualTo(RaiderRole.Scout));
            Assert.That(breacher.Role, Is.EqualTo(RaiderRole.Breacher));
            Assert.That(marksman.Role, Is.EqualTo(RaiderRole.Marksman));
            Assert.That(leader.Role, Is.EqualTo(RaiderRole.Leader));

            Assert.That(scout.WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(breacher.WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(breacher.SecondaryMeleeWeaponId, Is.EqualTo("melee_machete"));
            Assert.That(marksman.WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(leader.WeaponId, Is.EqualTo("gun_carbine_556"));

            Assert.That(scout.ReactionTimeSeconds, Is.InRange(0.50f, 0.85f));
            Assert.That(breacher.ReactionTimeSeconds, Is.InRange(0.50f, 0.85f));
            Assert.That(marksman.ReactionTimeSeconds, Is.InRange(0.50f, 0.85f));
            Assert.That(leader.ReactionTimeSeconds, Is.InRange(0.55f, 0.85f));
            Assert.That(marksman.ReactionTimeSeconds, Is.GreaterThan(scout.ReactionTimeSeconds));

            Assert.That(marksman.BaseSpreadDegrees, Is.LessThan(leader.BaseSpreadDegrees));
            Assert.That(leader.BaseSpreadDegrees, Is.LessThan(scout.BaseSpreadDegrees));
            Assert.That(scout.BaseSpreadDegrees, Is.LessThan(breacher.BaseSpreadDegrees));

            Assert.That(scout.MagazineSize, Is.EqualTo(18));
            Assert.That(breacher.MagazineSize, Is.EqualTo(6));
            Assert.That(marksman.MagazineSize, Is.EqualTo(10));
            Assert.That(leader.MagazineSize, Is.EqualTo(24));

            Assert.That(scout.ReloadDurationSeconds, Is.InRange(2.2f, 2.8f));
            Assert.That(breacher.ReloadDurationSeconds, Is.InRange(2.2f, 2.8f));
            Assert.That(marksman.ReloadDurationSeconds, Is.InRange(2.2f, 2.8f));
            Assert.That(leader.ReloadDurationSeconds, Is.InRange(2.2f, 2.8f));

            Assert.That(leader.MaxHp, Is.InRange(155, 180));
            Assert.That(leader.BodyArmorDamageReduction, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(leader.IsLeader, Is.True);
            Assert.That(leader.GuaranteedDropItemId, Is.EqualTo("key_raider_outpost"));
            Assert.That(items.TryGetItem(leader.GuaranteedDropItemId, out _), Is.True);

            Assert.That(scout.SquadCalloutRadiusMeters, Is.InRange(25f, 35f));
            Assert.That(breacher.SquadCalloutRadiusMeters, Is.InRange(25f, 35f));
            Assert.That(marksman.SquadCalloutRadiusMeters, Is.InRange(25f, 35f));
            Assert.That(leader.SquadCalloutRadiusMeters, Is.InRange(25f, 35f));
        }

        [Test]
        public void RaiderCombat_ReactionTimer_ReloadCycle_StrafeFlank_BreacherMelee_AndSquadCalloutWork()
        {
            EnemiesConfig cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var scout = new RaiderAgentState(1001, cfg.RaiderScout, SimVector3.Zero);
            var ally = new RaiderAgentState(1002, cfg.RaiderLeader, new SimVector3(10f, 0f, 2f));
            var target = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 14f), true, true)
            };

            // Reaction delay blocks immediate shot on acquisition while still emitting squad callout.
            RaiderTickDecision d0 = scout.Tick(0.1, 0.1, SimVector3.Zero, new SimVector3(0f, 0f, 1f), target, bus);
            Assert.That(d0.ShouldAttackPlayer, Is.False);
            Assert.That(d0.TriggeredSquadCalloutThisTick, Is.True);
            Assert.That(d0.CalloutRadiusMeters, Is.EqualTo(cfg.RaiderScout.SquadCalloutRadiusMeters).Within(0.01f));
            Assert.That(d0.State, Is.EqualTo(RaiderAiState.HoldDistance));
            Assert.That(d0.DesiredMoveSpeed, Is.GreaterThan(0f), "Raider must strafe while holding distance.");

            // Deliver callout to ally -> ally immediately switches to Engage toward player.
            Assert.That(ally.ReceiveSquadCallout(d0.CalloutTargetPosition, CombatFaction.Player, 0, 0.1), Is.True);
            Assert.That(ally.State, Is.EqualTo(RaiderAiState.Engage));

            // Advance past reaction time (0.55s) until scout shoots.
            bool firedFirstShot = false;
            for (int i = 1; i <= 8 && !firedFirstShot; i++)
            {
                RaiderTickDecision d = scout.Tick(0.1, 0.1 + (i * 0.1), SimVector3.Zero, new SimVector3(0f, 0f, 1f), target, bus);
                if (d.ShouldAttackPlayer)
                {
                    firedFirstShot = true;
                }
            }

            Assert.That(firedFirstShot, Is.True);

            // Empty Breacher's 6-round magazine -> triggers audible reload cue and blocks fire until 2.6s completes.
            var breacherBus = new NoiseEventBus();
            var breacher = new RaiderAgentState(1003, cfg.RaiderBreacher, SimVector3.Zero);
            var midRangeTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 8f), true, true)
            };

            int shotsFired = 0;
            bool sawReloadStart = false;
            double simTime = 0.0;
            for (int i = 0; i < 160 && !sawReloadStart; i++)
            {
                simTime += 0.1;
                RaiderTickDecision bd = breacher.Tick(0.1, simTime, SimVector3.Zero, new SimVector3(0f, 0f, 1f), midRangeTarget, breacherBus);
                if (bd.ShouldAttackPlayer) shotsFired++;
                if (bd.StartedReloadThisTick) sawReloadStart = true;
            }

            Assert.That(shotsFired, Is.EqualTo(cfg.RaiderBreacher.MagazineSize));
            Assert.That(sawReloadStart, Is.True);
            Assert.That(breacher.IsReloading, Is.True);

            // During reload no shots may be emitted.
            simTime += 0.5;
            RaiderTickDecision reloadingDec = breacher.Tick(0.5, simTime, SimVector3.Zero, new SimVector3(0f, 0f, 1f), midRangeTarget, breacherBus);
            Assert.That(reloadingDec.ShouldAttackPlayer, Is.False);
            Assert.That(reloadingDec.IsReloading, Is.True);

            // Finish reload -> magazine refilled.
            simTime += 2.2;
            RaiderTickDecision afterReload = breacher.Tick(2.2, simTime, SimVector3.Zero, new SimVector3(0f, 0f, 1f), midRangeTarget, breacherBus);
            Assert.That(afterReload.IsReloading, Is.False);
            Assert.That(breacher.CurrentAmmoInMag, Is.EqualTo(cfg.RaiderBreacher.MagazineSize));

            // Breacher switches to melee_machete when target is < 2.5m.
            var closeTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 1.8f), true, true)
            };
            RaiderTickDecision meleeFallback = breacher.Tick(0.1, simTime + 1.5, SimVector3.Zero, new SimVector3(0f, 0f, 1f), closeTarget, breacherBus);
            Assert.That(meleeFallback.IsMeleeFallbackActive, Is.True);
            Assert.That(meleeFallback.IsRangedShot, Is.False);
            Assert.That(meleeFallback.ActiveWeaponId, Is.EqualTo("melee_machete"));

            // Breacher flanks diagonally when advancing beyond preferredMaxRangeMeters.
            var farTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 20f), true, true)
            };
            RaiderTickDecision flankDec = breacher.Tick(0.1, simTime + 2.0, SimVector3.Zero, new SimVector3(0f, 0f, 1f), farTarget, breacherBus);
            Assert.That(flankDec.State, Is.EqualTo(RaiderAiState.Engage));
            Assert.That(Math.Abs(flankDec.TargetDestination.X), Is.GreaterThan(1.0f), "Breacher must flank laterally while closing distance.");
        }

        [Test]
        public void RaiderBallistics_And_TripwireNoise_WorkDeterministically()
        {
            EnemiesConfig cfg = EnemiesConfig.Default();
            RaiderStyleConfig scout = cfg.RaiderScout;
            var baseDir = new SimVector3(0f, 0f, 1f);

            SimVector3 dirA = RaiderBallisticsRules.ComputeShotSpreadDirection(baseDir, 20f, scout, false, false, 4242, out float baseSpread);
            SimVector3 dirB = RaiderBallisticsRules.ComputeShotSpreadDirection(baseDir, 20f, scout, false, false, 4242, out float baseSpreadB);
            Assert.That(dirA, Is.EqualTo(dirB));
            Assert.That(baseSpread, Is.EqualTo(baseSpreadB));

            RaiderBallisticsRules.ComputeShotSpreadDirection(baseDir, 20f, scout, targetSprinting: true, targetCrouchingOrCovered: false, 4242, out float sprintSpread);
            RaiderBallisticsRules.ComputeShotSpreadDirection(baseDir, 20f, scout, targetSprinting: false, targetCrouchingOrCovered: true, 4242, out float crouchSpread);
            Assert.That(sprintSpread, Is.EqualTo(baseSpread * RaiderBallisticsRules.SprintSpreadBonusMultiplier).Within(0.01f));
            Assert.That(crouchSpread, Is.EqualTo(baseSpread * RaiderBallisticsRules.CrouchOrCoverSpreadBonusMultiplier).Within(0.01f));

            // TripwireAlarm at 45m alerts raiders even without line of sight.
            var bus = new NoiseEventBus();
            var raider = new RaiderAgentState(2001, cfg.RaiderMarksman, new SimVector3(40f, 0f, 0f));
            bus.Emit(SimVector3.Zero, 45f, 1.0f, NoiseSourceType.TripwireAlarm, 5.0, 10, CombatFaction.Player, 0);
            RaiderTickDecision alert = raider.Tick(0.1, 5.1, new SimVector3(40f, 0f, 0f), new SimVector3(1f, 0f, 0f), Array.Empty<AiTargetCandidate>(), bus);
            Assert.That(alert.State, Is.EqualTo(RaiderAiState.Engage));
            Assert.That(alert.TargetDestination, Is.EqualTo(SimVector3.Zero));
        }

        [Test]
        public void RaiderLeaderArmor_MitigatesLight9mmTorso_AndAllowsHeadshotsAndHeavyAp()
        {
            EnemiesConfig cfg = EnemiesConfig.Default();
            RaiderStyleConfig leader = cfg.RaiderLeader;

            ArmorMitigationResult lightTorso = RaiderArmorMitigationRules.EvaluateRaiderHit(
                RaiderRole.Leader, leader, 40, CombatHitZone.Body, "gun_pistol_9mm", isMelee: false);
            Assert.That(lightTorso.WasMitigatedByArmor, Is.True);
            Assert.That(lightTorso.FinalDamage, Is.EqualTo(18)); // 40 * (1 - 0.55) = 18

            ArmorMitigationResult smgTorso = RaiderArmorMitigationRules.EvaluateRaiderHit(
                RaiderRole.Leader, leader, 40, CombatHitZone.Body, "gun_smg_9mm", isMelee: false);
            Assert.That(smgTorso.WasMitigatedByArmor, Is.True);
            Assert.That(smgTorso.FinalDamage, Is.EqualTo(18));

            ArmorMitigationResult headShot = RaiderArmorMitigationRules.EvaluateRaiderHit(
                RaiderRole.Leader, leader, 40, CombatHitZone.Head, "gun_pistol_9mm", isMelee: false);
            Assert.That(headShot.WasMitigatedByArmor, Is.False);
            Assert.That(headShot.FinalDamage, Is.EqualTo(40));

            string[] apWeapons =
            {
                "gun_dmr_sks", "gun_sniper_308", "gun_shotgun_12g",
                "melee_crowbar", "melee_sledgehammer", "melee_fire_axe", "melee_pipe_wrench"
            };
            for (int i = 0; i < apWeapons.Length; i++)
            {
                ArmorMitigationResult res = RaiderArmorMitigationRules.EvaluateRaiderHit(
                    RaiderRole.Leader, leader, 40, CombatHitZone.Body, apWeapons[i], apWeapons[i].StartsWith("melee_", StringComparison.Ordinal));
                Assert.That(res.WasMitigatedByArmor, Is.False, apWeapons[i]);
                Assert.That(res.FinalDamage, Is.EqualTo(34), apWeapons[i]); // 40 * 0.85 = 34
            }
        }

        [Test]
        public void RaiderOutpostPlanner_ForbidsMainPois_EnforcesDistances_RotatesAcrossSeeds_AndScalesAll6Sectors()
        {
            LivingWorldConfig cfg = LivingWorldConfig.FromData(LoadJson<LivingWorldConfigData>("living_world.json"));
            Assert.That(cfg.RaiderOutpostEnabled, Is.True);
            Assert.That(cfg.RaiderOutpostMinPlayerSpawnDistanceMeters, Is.EqualTo(90f).Within(0.001f));
            Assert.That(cfg.RaiderOutpostMinExfilDistanceMeters, Is.EqualTo(75f).Within(0.001f));
            Assert.That(cfg.RaiderOutpostMinMainPoiDistanceMeters, Is.EqualTo(35f).Within(0.001f));
            Assert.That(cfg.RaiderTripwireNoiseRadiusMeters, Is.EqualTo(45f).Within(0.001f));
            Assert.That(cfg.RaiderMaxSpotLights, Is.EqualTo(5));

            // Only POIs supplied -> must strictly return null!
            var onlyPois = new[]
            {
                new OutpostBuildingCandidate("poi_alpha", new SimVector3(250f, 0f, 250f), 150f, 0f, isMainPoi: false),
                new OutpostBuildingCandidate("house_poi_flag", new SimVector3(280f, 0f, 250f), 150f, 0f, isMainPoi: true)
            };
            Assert.That(RaiderOutpostPlanner.SelectOutpost("sector_01_lindenstrasse", 101, onlyPois, Array.Empty<SimVector3>(), Array.Empty<SimVector3>(), Array.Empty<SimVector3>(), cfg), Is.Null);

            List<OutpostBuildingCandidate> candidates = BuildSectorCandidates();
            var playerSpawns = new[] { new SimVector3(80f, 0f, 80f) };
            var exfils = new[] { new SimVector3(520f, 0f, 520f) };
            var mainPois = new[] { new SimVector3(380f, 0f, 380f) };

            string[] allSectors =
            {
                "sector_01_lindenstrasse",
                "sector_02_altstadt",
                "sector_03_klaerwerk",
                "sector_04_klinik",
                "sector_05_bahnhof",
                "sector_06_chemiepark"
            };

            for (int s = 0; s < allSectors.Length; s++)
            {
                string sectorId = allSectors[s];
                bool isHighRisk = s >= 3;
                var pickedIds = new HashSet<string>(StringComparer.Ordinal);

                for (int seed = 100; seed < 140; seed++)
                {
                    RaiderOutpostPlan plan = RaiderOutpostPlanner.PlanOutpost(
                        sectorId, seed, isNight: s % 2 == 1, candidates, playerSpawns, exfils, mainPois, cfg);
                    Assert.That(plan, Is.Not.Null);
                    Assert.That(plan.IsValid, Is.True);
                    Assert.That(RaiderOutpostPlanner.IsMainPoiCandidate(plan.Building), Is.False);
                    Assert.That(plan.Building.BuildingId.StartsWith("poi_", StringComparison.OrdinalIgnoreCase), Is.False);
                    Assert.That(plan.MeetsAllDistanceRules, Is.True);
                    Assert.That(plan.MinPlayerSpawnDistanceMeters, Is.GreaterThanOrEqualTo(90f));
                    Assert.That(plan.MinExfilDistanceMeters, Is.GreaterThanOrEqualTo(75f));
                    Assert.That(plan.MinMainPoiDistanceMeters, Is.GreaterThanOrEqualTo(35f));
                    Assert.That(plan.SpotLightBudgetUsed, Is.LessThanOrEqualTo(cfg.RaiderMaxSpotLights));
                    Assert.That(plan.Tripwires.Count, Is.InRange(2, 3));
                    Assert.That(plan.ChestSpec.IsLootChest, Is.True);
                    Assert.That(plan.ChestLoot.Count, Is.InRange(2, 3));

                    if (!isHighRisk)
                    {
                        Assert.That(plan.Roster.Count, Is.InRange(4, 5));
                    }
                    else
                    {
                        Assert.That(plan.Roster.Count, Is.InRange(5, 7));
                        int breacherCount = 0;
                        for (int r = 0; r < plan.Roster.Count; r++)
                        {
                            if (plan.Roster[r] == RaiderRole.Breacher) breacherCount++;
                        }

                        Assert.That(breacherCount, Is.EqualTo(2));
                    }

                    Assert.That(plan.Roster, Has.Member(RaiderRole.Leader));
                    Assert.That(plan.Roster, Has.Member(RaiderRole.Marksman));
                    Assert.That(plan.Roster, Has.Member(RaiderRole.Scout));
                    Assert.That(plan.Roster, Has.Member(RaiderRole.Breacher));
                    pickedIds.Add(plan.Building.BuildingId);
                }

                Assert.That(pickedIds.Count, Is.GreaterThanOrEqualTo(3), $"Sector {sectorId} must rotate outpost across seeds.");
            }
        }

        [Test]
        public void RaiderRoamingSquads_Generate1To2SquadsWith100mPlusLoopsAwayFromSpawns()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var playerSpawns = new[] { new SimVector3(70f, 0f, 70f) };
            bool sawOne = false;
            bool sawTwo = false;

            for (int seed = 1; seed <= 30; seed++)
            {
                List<RoamingRaiderSquadPlan> squads = RaiderRoamingSquadPlanner.PlanRoamingSquads(
                    "sector_04_klinik", seed, 600f, playerSpawns, cfg);
                Assert.That(squads.Count, Is.InRange(1, 2));
                if (squads.Count == 1) sawOne = true;
                if (squads.Count == 2) sawTwo = true;

                for (int i = 0; i < squads.Count; i++)
                {
                    RoamingRaiderSquadPlan sq = squads[i];
                    Assert.That(sq.Roles.Count, Is.InRange(2, 3));
                    Assert.That(sq.Roles, Has.Member(RaiderRole.Scout));
                    Assert.That(sq.Roles, Has.Member(RaiderRole.Breacher));
                    Assert.That(sq.TotalLoopLengthMeters, Is.GreaterThanOrEqualTo(100f));
                    Assert.That(sq.MinPlayerSpawnDistanceMeters, Is.GreaterThanOrEqualTo(85f));
                }
            }

            Assert.That(sawOne && sawTwo, Is.True, "Expected both 1-squad and 2-squad rolls across seeds.");
        }

        [Test]
        public void OutpostKey_GuaranteedLeaderDrop_BlockedFromSecureAndStash_AndDiscardedOnAllRaidEnds()
        {
            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.FromData(LoadJson<ItemsAndLoadoutsConfigData>("items_and_loadouts.json"));
            Assert.That(items.TryGetItem("key_raider_outpost", out ItemDefinition keyDef), Is.True);
            Assert.That(keyDef.IsRaidOnlyItem, Is.True);
            Assert.That(StackTransferRules.FitsSecureContainer(keyDef), Is.False);

            // Leader always drops key_raider_outpost (qty 1).
            for (int seed = 1; seed <= 25; seed++)
            {
                RaiderLootDropSpec drop = RaiderLootPlanner.RollDropForRole(RaiderRole.Leader, seed);
                Assert.That(drop.ItemId, Is.EqualTo("key_raider_outpost"));
                Assert.That(drop.Quantity, Is.EqualTo(1));
                Assert.That(items.TryGetItem(RaiderLootPlanner.RollDropForRole(RaiderRole.Scout, seed).ItemId, out _), Is.True);
                Assert.That(items.TryGetItem(RaiderLootPlanner.RollDropForRole(RaiderRole.Breacher, seed).ItemId, out _), Is.True);
                Assert.That(items.TryGetItem(RaiderLootPlanner.RollDropForRole(RaiderRole.Marksman, seed).ItemId, out _), Is.True);
            }

            // 1) Extraction discards key and blocks moving it into secure container
            var session = new HubRaidSession(items);
            Assert.That(session.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("key_raider_outpost", 1), Is.False);
            Assert.That(session.TryAddRaidLoot("key_raider_outpost", 1, preferSecureContainer: true), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("key_raider_outpost"), Is.EqualTo(1));

            GridItemPlacement keyPlacement = null;
            for (int i = 0; i < session.CurrentRaid.BackpackGrid.Placements.Count; i++)
            {
                if (session.CurrentRaid.BackpackGrid.Placements[i].ItemId == "key_raider_outpost")
                {
                    keyPlacement = session.CurrentRaid.BackpackGrid.Placements[i];
                    break;
                }
            }

            Assert.That(keyPlacement, Is.Not.Null);
            Assert.That(session.TryTransferRaidItem(keyPlacement.InstanceId, fromSecureContainer: false), Is.False);

            Assert.That(session.CompleteExtraction(false, 90.0, 2, zombieKills: 1, raiderKills: 1), Is.True);
            Assert.That(session.Profile.Stash.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(session.LastSummary.RetainedToStash, Has.None.Matches<ItemStack>(st => st.ItemId == "key_raider_outpost"));
            Assert.That(session.ReturnToHub(), Is.True);

            // 2) Death discards key
            Assert.That(session.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("key_raider_outpost", 1, preferSecureContainer: true), Is.True);
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 50.0, 1), Is.True);
            Assert.That(session.Profile.Stash.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(session.LastSummary.SavedBySecureContainer, Has.None.Matches<ItemStack>(st => st.ItemId == "key_raider_outpost"));
            Assert.That(session.ReturnToHub(), Is.True);

            // 3) Abort safely to Hub discards key
            Assert.That(session.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("key_raider_outpost", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.AbortRaidSafelyToHub(), Is.True);
            Assert.That(session.Profile.Stash.GetCount("key_raider_outpost"), Is.EqualTo(0));
        }

        [Test]
        public void ChestLoot_And_SecretCaches_ScaleWithSectorAndNight_And_NightXpAdds25Percent()
        {
            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.FromData(LoadJson<ItemsAndLoadoutsConfigData>("items_and_loadouts.json"));

            int dayLowAmmo = 0, nightHighAmmo = 0, dayLowAntidote = 0, nightHighAntidote = 0;
            for (int seed = 1; seed <= 120; seed++)
            {
                List<OutpostLootStackSpec> dayLow = RaiderOutpostChestLootPlanner.RollChestLoot(1, isNight: false, seed);
                List<OutpostLootStackSpec> nightHigh = RaiderOutpostChestLootPlanner.RollChestLoot(6, isNight: true, seed);
                Assert.That(dayLow.Count, Is.InRange(2, 3));
                Assert.That(nightHigh.Count, Is.EqualTo(3));

                for (int i = 0; i < dayLow.Count; i++)
                {
                    Assert.That(items.TryGetItem(dayLow[i].ItemId, out _), Is.True);
                    if (dayLow[i].ItemId.StartsWith("ammo_", StringComparison.Ordinal)) dayLowAmmo += dayLow[i].Quantity;
                    if (dayLow[i].ItemId == "med_antidote") dayLowAntidote++;
                }

                for (int i = 0; i < nightHigh.Count; i++)
                {
                    Assert.That(items.TryGetItem(nightHigh[i].ItemId, out _), Is.True);
                    if (nightHigh[i].ItemId.StartsWith("ammo_", StringComparison.Ordinal)) nightHighAmmo += nightHigh[i].Quantity;
                    if (nightHigh[i].ItemId == "med_antidote") nightHighAntidote++;
                }
            }

            Assert.That(nightHighAmmo, Is.GreaterThan(dayLowAmmo));
            Assert.That(nightHighAntidote, Is.GreaterThan(dayLowAntidote));

            // WorldLootSpawnPlanner night bonus on SecretHighTier caches
            var secretAnchors = new List<WorldLootCrateAnchorSpec>
            {
                new WorldLootCrateAnchorSpec(1, "S1", OutdoorCacheArchetype.SecretHighTier, new SimVector3(100f, 0f, 100f), 0f, sectorRiskTier: 2),
                new WorldLootCrateAnchorSpec(2, "S2", OutdoorCacheArchetype.SecretHighTier, new SimVector3(400f, 0f, 400f), 0f, sectorRiskTier: 2)
            };
            var lootCfg = new WorldLootPlanConfig
            {
                MinOutdoorCrates = 2,
                MaxOutdoorCrates = 2,
                MinSecretCaches = 2,
                MaxSecretCaches = 2,
                MinLooseItems = 0,
                MaxLooseItems = 0
            };
            int daySecretQty = 0, nightSecretQty = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                WorldLootPlanResult dayPlan = WorldLootSpawnPlanner.Plan(seed, 600f, secretAnchors, Array.Empty<WorldLooseItemAnchorSpec>(), lootCfg, isNight: false);
                WorldLootPlanResult nightPlan = WorldLootSpawnPlanner.Plan(seed, 600f, secretAnchors, Array.Empty<WorldLooseItemAnchorSpec>(), lootCfg, isNight: true);
                for (int i = 0; i < dayPlan.OutdoorCrates.Count; i++) daySecretQty += dayPlan.OutdoorCrates[i].Quantity;
                for (int i = 0; i < nightPlan.OutdoorCrates.Count; i++) nightSecretQty += nightPlan.OutdoorCrates[i].Quantity;
            }

            Assert.That(nightSecretQty, Is.GreaterThanOrEqualTo(daySecretQty));

            // Extraction +25% night XP multiplier
            var daySession = new HubRaidSession(items);
            var nightSession = new HubRaidSession(items);
            Assert.That(daySession.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(nightSession.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(daySession.CompleteExtraction(false, 120.0, 4, zombieKills: 2, raiderKills: 2, headshotKills: 1, sectorXpMultiplier: 1.0f, isNightRaid: false), Is.True);
            Assert.That(nightSession.CompleteExtraction(false, 120.0, 4, zombieKills: 2, raiderKills: 2, headshotKills: 1, sectorXpMultiplier: 1.0f, isNightRaid: true), Is.True);

            int expectedNightXp = (int)Math.Round(daySession.LastSummary.XpGained * 1.25f, MidpointRounding.AwayFromZero);
            Assert.That(daySession.LastSummary.IsNightRaid, Is.False);
            Assert.That(daySession.LastSummary.NightBonusXp, Is.EqualTo(0));
            Assert.That(nightSession.LastSummary.IsNightRaid, Is.True);
            Assert.That(nightSession.LastSummary.NightXpMultiplier, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(nightSession.LastSummary.XpGained, Is.EqualTo(expectedNightXp));
            Assert.That(nightSession.LastSummary.NightBonusXp, Is.EqualTo(expectedNightXp - daySession.LastSummary.XpGained));
        }

        [Test]
        public void LivingWorld_FullIsNightWiring_ScalesHordesResidentialPoiExfilAndHonorsHardCap()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            // 1) Wandering hordes scale at night and stay under hardActiveZombieCap
            var dayHordes = new WanderingHordeDirector(cfg, 600f, seed: 20260401, isNight: false);
            var nightHordes = new WanderingHordeDirector(cfg, 600f, seed: 20260401, isNight: true);
            int dayTotal = 0, nightTotal = 0;
            for (int i = 0; i < dayHordes.PackCount; i++)
            {
                dayTotal += dayHordes.GetPack(i).TotalMemberCount;
                nightTotal += nightHordes.GetPack(i).TotalMemberCount;
                Assert.That(nightHordes.GetPack(i).TotalMemberCount, Is.LessThanOrEqualTo(cfg.HardActiveZombieCap));
            }

            Assert.That(nightTotal, Is.GreaterThan(dayTotal));
            Assert.That(nightHordes.IsNight, Is.True);

            // 2) Residential occupancy & walker ratio scale at night
            int dayOcc = 0, nightOcc = 0;
            for (int i = 0; i < 62; i++)
            {
                ResidentialOccupancyPlanner.PlanBuildingSpawnCount($"res_{i:D2}", 999, cfg, out int dc, out float dRatio, isNight: false);
                ResidentialOccupancyPlanner.PlanBuildingSpawnCount($"res_{i:D2}", 999, cfg, out int nc, out float nRatio, isNight: true);
                dayOcc += dc;
                nightOcc += nc;
                Assert.That(nRatio, Is.EqualTo(cfg.GetEffectiveWalkerRatio(cfg.ResidentialWalkerRatio, isNight: true)).Within(0.0001f));
                Assert.That(dRatio, Is.EqualTo(cfg.ResidentialWalkerRatio).Within(0.0001f));
            }

            Assert.That(nightOcc, Is.GreaterThan(dayOcc));

            // 3) POI scaling at night capped by PoiMaxCapPerBuilding (14) and HardActiveZombieCap (84)
            ResidentialOccupancyPlanner.ScalePoiBudget(2, 4, cfg, out int dMin, out int dMax, isNight: false);
            ResidentialOccupancyPlanner.ScalePoiBudget(2, 4, cfg, out int nMin, out int nMax, isNight: true);
            Assert.That(nMin, Is.GreaterThan(dMin));
            Assert.That(nMax, Is.InRange(dMax, cfg.PoiMaxCapPerBuilding));

            ResidentialOccupancyPlanner.ScalePoiBudget(8, 12, cfg, out _, out int cappedMax, isNight: true);
            Assert.That(cappedMax, Is.LessThanOrEqualTo(cfg.PoiMaxCapPerBuilding));
            Assert.That(cappedMax, Is.LessThanOrEqualTo(cfg.HardActiveZombieCap));

            // 4) Exfil guards and loud surge waves scale at night
            List<LivingWorldSpawnSpec> dayGuards = ExfilPopulationPlanner.PlanExfilGuards("ex1", new SimVector3(300f, 0f, 300f), true, 600f, 42, cfg, isNight: false);
            List<LivingWorldSpawnSpec> nightGuards = ExfilPopulationPlanner.PlanExfilGuards("ex1", new SimVector3(300f, 0f, 300f), true, 600f, 42, cfg, isNight: true);
            Assert.That(nightGuards.Count, Is.GreaterThan(dayGuards.Count));
            Assert.That(nightGuards.Count, Is.LessThanOrEqualTo(cfg.HardActiveZombieCap));

            List<LivingWorldSpawnSpec> daySurge = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(new SimVector3(300f, 0f, 300f), 0, 600f, 42, cfg, isNight: false);
            List<LivingWorldSpawnSpec> nightSurge = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(new SimVector3(300f, 0f, 300f), 0, 600f, 42, cfg, isNight: true);
            Assert.That(nightSurge.Count, Is.GreaterThan(daySurge.Count));
            Assert.That(nightSurge.Count, Is.LessThanOrEqualTo(cfg.HardActiveZombieCap));
        }
    }
}
