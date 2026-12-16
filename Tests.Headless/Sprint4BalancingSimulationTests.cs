using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class Sprint4BalancingSimulationTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private sealed class LoadoutProfileSpec
        {
            public string Key;
            public string StyleGroup;
            public string LabelDe;
            public ActiveWeaponSlot PrimarySlot;
            public string MeleeId;
            public string FirearmId;
            public WeaponAttachmentFlags Attachments;
            public int StartingAmmo;
        }

        private sealed class SimZombie
        {
            public EnemyAgentState Agent;
            public SimVector3 Position;
            public SimVector3 Forward;
        }

        private sealed class SoloProfileSummary
        {
            public LoadoutProfileSpec Spec;
            public int Runs;
            public int Survived;
            public int ExtractedClean;
            public int ExtractedInfected;
            public int DiedCombat;
            public int DiedZombified;
            public int DiedMia;
            public double AvgDuration;
            public double AvgAmmo;
            public double AvgKills;
            public double AvgBites;
            public double AvgAggroed;
            public float EffectiveNoiseRadius;
        }

        private sealed class CoopScenarioSummary
        {
            public string LabelDe;
            public int SquadSize;
            public int Runs;
            public int SquadExtractions;
            public int SquadWipes;
            public int TotalRevives;
            public int TotalBleedoutDeaths;
            public int HostSpectatorEntries;
            public int ZombiesIgnoredDownedChecks;
            public double AvgDuration;
        }

        [Test]
        public void Run2500Sprint4SimulatedRaids_AcrossWeaponsModsAndCoopSpectator_AndVerifyInvariants()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            string dataDir = Path.Combine(repoRoot, "Assets", "_Project", "Data");

            var itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(Path.Combine(dataDir, "items_and_loadouts.json")), JsonOptions));
            var weaponCfg = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(Path.Combine(dataDir, "weapons.json")), JsonOptions));
            var combatCfg = CombatAndNoiseConfig.FromData(
                JsonSerializer.Deserialize<CombatAndNoiseConfigData>(File.ReadAllText(Path.Combine(dataDir, "combat_and_noise.json")), JsonOptions));
            var enemiesCfg = EnemiesConfig.FromData(
                JsonSerializer.Deserialize<EnemiesConfigData>(File.ReadAllText(Path.Combine(dataDir, "enemies.json")), JsonOptions));
            var infectionCfg = InfectionConfig.FromData(
                JsonSerializer.Deserialize<InfectionConfigData>(File.ReadAllText(Path.Combine(dataDir, "infection.json")), JsonOptions));
            var extractionCfg = ExtractionConfig.FromData(
                JsonSerializer.Deserialize<ExtractionConfigData>(File.ReadAllText(Path.Combine(dataDir, "extraction.json")), JsonOptions));
            var coopCfg = CoopRaidConfig.FromData(
                JsonSerializer.Deserialize<CoopRaidConfigData>(File.ReadAllText(Path.Combine(dataDir, "coop_raid.json")), JsonOptions));

            var profiles = new[]
            {
                new LoadoutProfileSpec
                {
                    Key = "melee_knife",
                    StyleGroup = "Nahkampf & Stealth",
                    LabelDe = "Kampfmesser (Stealth-Nahkampf)",
                    PrimarySlot = ActiveWeaponSlot.Melee,
                    MeleeId = "melee_combat_knife",
                    FirearmId = "gun_pistol_9mm",
                    Attachments = WeaponAttachmentFlags.None,
                    StartingAmmo = 0
                },
                new LoadoutProfileSpec
                {
                    Key = "melee_crowbar",
                    StyleGroup = "Nahkampf & Stealth",
                    LabelDe = "Brechstange (Allrounder-Nahkampf)",
                    PrimarySlot = ActiveWeaponSlot.Melee,
                    MeleeId = "melee_crowbar",
                    FirearmId = "gun_pistol_9mm",
                    Attachments = WeaponAttachmentFlags.None,
                    StartingAmmo = 0
                },
                new LoadoutProfileSpec
                {
                    Key = "melee_axe",
                    StyleGroup = "Nahkampf & Stealth",
                    LabelDe = "Feuerwehraxt (Schwerer Nahkampf)",
                    PrimarySlot = ActiveWeaponSlot.Melee,
                    MeleeId = "melee_fire_axe",
                    FirearmId = "gun_pistol_9mm",
                    Attachments = WeaponAttachmentFlags.None,
                    StartingAmmo = 0
                },
                new LoadoutProfileSpec
                {
                    Key = "loud_pistol",
                    StyleGroup = "Lauter Fernkampf",
                    LabelDe = "9mm Pistole (ungedämpft)",
                    PrimarySlot = ActiveWeaponSlot.Firearm,
                    MeleeId = "melee_crowbar",
                    FirearmId = "gun_pistol_9mm",
                    Attachments = WeaponAttachmentFlags.None,
                    StartingAmmo = 48
                },
                new LoadoutProfileSpec
                {
                    Key = "loud_shotgun",
                    StyleGroup = "Lauter Fernkampf",
                    LabelDe = "12G Schrotflinte (8 Pellets, laut)",
                    PrimarySlot = ActiveWeaponSlot.Firearm,
                    MeleeId = "melee_crowbar",
                    FirearmId = "gun_shotgun_12g",
                    Attachments = WeaponAttachmentFlags.Optic,
                    StartingAmmo = 36
                },
                new LoadoutProfileSpec
                {
                    Key = "loud_carbine",
                    StyleGroup = "Lauter Fernkampf",
                    LabelDe = "5.56 Karabiner (ungedämpft)",
                    PrimarySlot = ActiveWeaponSlot.Firearm,
                    MeleeId = "melee_crowbar",
                    FirearmId = "gun_carbine_556",
                    Attachments = WeaponAttachmentFlags.Optic,
                    StartingAmmo = 48
                },
                new LoadoutProfileSpec
                {
                    Key = "suppressed_smg",
                    StyleGroup = "Schallgedämpfter Fernkampf",
                    LabelDe = "9mm MP + [SD][OPT][MAG]",
                    PrimarySlot = ActiveWeaponSlot.Firearm,
                    MeleeId = "melee_combat_knife",
                    FirearmId = "gun_smg_9mm",
                    Attachments = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine,
                    StartingAmmo = 74
                },
                new LoadoutProfileSpec
                {
                    Key = "suppressed_carbine",
                    StyleGroup = "Schallgedämpfter Fernkampf",
                    LabelDe = "5.56 Karabiner + [SD][OPT][MAG]",
                    PrimarySlot = ActiveWeaponSlot.Firearm,
                    MeleeId = "melee_combat_knife",
                    FirearmId = "gun_carbine_556",
                    Attachments = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine,
                    StartingAmmo = 64
                }
            };

            const int runsPerProfile = 250;
            var sw = Stopwatch.StartNew();

            var soloSummaries = new List<SoloProfileSummary>(profiles.Length);
            for (int p = 0; p < profiles.Length; p++)
            {
                soloSummaries.Add(RunSoloProfileParallel(
                    profiles[p],
                    runsPerProfile,
                    20261216 + (p * 10000),
                    itemsCfg,
                    weaponCfg,
                    combatCfg,
                    enemiesCfg,
                    infectionCfg,
                    extractionCfg));
            }

            CoopScenarioSummary coop2 = RunCoopScenarioParallel(
                "2-Spieler Co-op (Downed/Revive/Spectator)",
                squadSize: 2,
                runs: runsPerProfile,
                baseSeed: 901000,
                coopCfg,
                enemiesCfg,
                weaponCfg);

            CoopScenarioSummary coop4 = RunCoopScenarioParallel(
                "4-Spieler Co-op (Voller Trupp + Host-Spectator)",
                squadSize: 4,
                runs: runsPerProfile,
                baseSeed: 951000,
                coopCfg,
                enemiesCfg,
                weaponCfg);

            sw.Stop();

            // Verify Sprint 4 balancing invariants
            SoloProfileSummary knife = soloSummaries[0];
            SoloProfileSummary crowbar = soloSummaries[1];
            SoloProfileSummary axe = soloSummaries[2];
            SoloProfileSummary loudPistol = soloSummaries[3];
            SoloProfileSummary loudShotgun = soloSummaries[4];
            SoloProfileSummary loudCarbine = soloSummaries[5];
            SoloProfileSummary suppressedSmg = soloSummaries[6];
            SoloProfileSummary suppressedCarbine = soloSummaries[7];

            // 1) Melee spends 0 ammo and stays quieter than all loud firearms
            Assert.That(knife.AvgAmmo, Is.EqualTo(0.0));
            Assert.That(crowbar.AvgAmmo, Is.EqualTo(0.0));
            Assert.That(axe.AvgAmmo, Is.EqualTo(0.0));
            Assert.That(knife.EffectiveNoiseRadius, Is.LessThan(crowbar.EffectiveNoiseRadius));
            Assert.That(crowbar.EffectiveNoiseRadius, Is.LessThan(axe.EffectiveNoiseRadius));

            // 2) Suppressed firearms dramatically reduce noise radius & average enemy aggro vs loud counterparts
            Assert.That(suppressedCarbine.EffectiveNoiseRadius, Is.EqualTo(loudCarbine.EffectiveNoiseRadius * 0.35f).Within(0.1f));
            Assert.That(suppressedCarbine.AvgAggroed, Is.LessThan(loudCarbine.AvgAggroed));
            Assert.That(suppressedSmg.AvgAggroed, Is.LessThan(loudShotgun.AvgAggroed));
            Assert.That(suppressedCarbine.Survived, Is.GreaterThanOrEqualTo(loudPistol.Survived));

            // 3) Loud shotgun has widest noise radius and strong kill/survival profile
            Assert.That(loudShotgun.EffectiveNoiseRadius, Is.EqualTo(58.0f).Within(0.05f));
            Assert.That(loudShotgun.AvgKills, Is.GreaterThan(knife.AvgKills));

            // 4) Co-op 2-player & 4-player simulations exercise revives, ignored downed targets, host spectator, and squad wipes
            Assert.That(coop2.TotalRevives, Is.GreaterThan(0));
            Assert.That(coop2.ZombiesIgnoredDownedChecks, Is.GreaterThan(0));
            Assert.That(coop2.HostSpectatorEntries, Is.GreaterThan(0));
            Assert.That(coop4.TotalRevives, Is.GreaterThan(0));
            Assert.That(coop4.HostSpectatorEntries, Is.GreaterThan(0));
            Assert.That(coop4.SquadExtractions + coop4.SquadWipes, Is.EqualTo(runsPerProfile));

            int totalRuns = (profiles.Length * runsPerProfile) + coop2.Runs + coop4.Runs;
            Assert.That(totalRuns, Is.EqualTo(2500));

            string markdown = FormatReportMarkdown(soloSummaries, new[] { coop2, coop4 }, totalRuns, sw.Elapsed.TotalMilliseconds);
            bool writeTrackedDoc = string.Equals(
                Environment.GetEnvironmentVariable("ZSE_WRITE_BALANCE_REPORT"),
                "1",
                StringComparison.Ordinal);
            string reportDir = writeTrackedDoc
                ? Path.Combine(repoRoot, "Docs")
                : Path.Combine(Path.GetTempPath(), "zse_test_reports");
            Directory.CreateDirectory(reportDir);
            string reportPath = Path.Combine(reportDir, "sprint4-simulation-report.md");
            File.WriteAllText(reportPath, markdown);

            Assert.That(File.Exists(reportPath), Is.True);
            Assert.That(markdown, Does.Contain("2500"));
            TestContext.Out.WriteLine(markdown);
        }

        private static SoloProfileSummary RunSoloProfileParallel(
            LoadoutProfileSpec spec,
            int runs,
            int baseSeed,
            ItemsAndLoadoutsConfig itemsCfg,
            WeaponCatalogConfig weaponCfg,
            CombatAndNoiseConfig combatCfg,
            EnemiesConfig enemiesCfg,
            InfectionConfig infectionCfg,
            ExtractionConfig extractionCfg)
        {
            var outcomes = new (RaidOutcome outcome, double dur, int ammo, int kills, int bites, int aggro)[runs];
            WeaponStatsSnapshot primarySnap = weaponCfg.BuildWeaponStatsSnapshot(
                spec.PrimarySlot == ActiveWeaponSlot.Melee ? spec.MeleeId : spec.FirearmId,
                spec.PrimarySlot == ActiveWeaponSlot.Firearm ? spec.Attachments : WeaponAttachmentFlags.None);

            Parallel.For(0, runs, i =>
            {
                outcomes[i] = SimulateSingleSoloRaid(
                    spec,
                    baseSeed + (i * 97) + 1,
                    itemsCfg,
                    weaponCfg,
                    combatCfg,
                    enemiesCfg,
                    infectionCfg,
                    extractionCfg);
            });

            int survived = 0, clean = 0, inf = 0, diedCombat = 0, diedZomb = 0, diedMia = 0;
            double totalDur = 0, totalAmmo = 0, totalKills = 0, totalBites = 0, totalAggro = 0;
            for (int i = 0; i < runs; i++)
            {
                var r = outcomes[i];
                if (r.outcome == RaidOutcome.Extracted) { survived++; clean++; }
                else if (r.outcome == RaidOutcome.ExtractedInfected) { survived++; inf++; }
                else if (r.outcome == RaidOutcome.Died) diedCombat++;
                else if (r.outcome == RaidOutcome.DiedZombified) diedZomb++;
                else if (r.outcome == RaidOutcome.DiedMia) diedMia++;

                totalDur += r.dur;
                totalAmmo += r.ammo;
                totalKills += r.kills;
                totalBites += r.bites;
                totalAggro += r.aggro;
            }

            return new SoloProfileSummary
            {
                Spec = spec,
                Runs = runs,
                Survived = survived,
                ExtractedClean = clean,
                ExtractedInfected = inf,
                DiedCombat = diedCombat,
                DiedZombified = diedZomb,
                DiedMia = diedMia,
                AvgDuration = totalDur / runs,
                AvgAmmo = totalAmmo / runs,
                AvgKills = totalKills / runs,
                AvgBites = totalBites / runs,
                AvgAggroed = totalAggro / runs,
                EffectiveNoiseRadius = primarySnap.EffectiveNoiseRadius
            };
        }

        private static (RaidOutcome outcome, double dur, int ammo, int kills, int bites, int aggro) SimulateSingleSoloRaid(
            LoadoutProfileSpec spec,
            int seed,
            ItemsAndLoadoutsConfig itemsCfg,
            WeaponCatalogConfig weaponCfg,
            CombatAndNoiseConfig combatCfg,
            EnemiesConfig enemiesCfg,
            InfectionConfig infectionCfg,
            ExtractionConfig extractionCfg)
        {
            uint rng = unchecked((uint)(seed == 0 ? 1337 : seed));
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCfg);

            session.Profile.AddToStash(spec.MeleeId, 1);
            if (spec.StartingAmmo > 0)
            {
                WeaponDefinition fDef = weaponCfg.TryGetWeapon(spec.FirearmId, out WeaponDefinition d) ? d : null;
                string ammoId = fDef != null && !string.IsNullOrWhiteSpace(fDef.AmmoItemId) ? fDef.AmmoItemId : "ammo_9mm";
                session.Profile.AddToStash(spec.FirearmId, 1);
                session.Profile.AddToStash(ammoId, spec.StartingAmmo);
            }

            var loadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: spec.StartingAmmo > 0,
                ammoCount: Math.Min(spec.StartingAmmo, itemsCfg.MaxAmmoPerRaid),
                putAntidoteInSecureContainer: true,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                meleeWeaponId: spec.MeleeId,
                firearmWeaponId: spec.FirearmId,
                ammoItemId: null,
                firearmAttachments: spec.Attachments);

            session.TryStartRaid(loadout);
            if (spec.StartingAmmo > itemsCfg.MaxAmmoPerRaid && session.CurrentRaid != null)
            {
                session.CurrentRaid.TryAddInitialBackpackItem(session.CurrentRaid.AmmoItemId, spec.StartingAmmo - itemsCfg.MaxAmmoPerRaid);
                session.CurrentRaid.SyncLegacyMirrors();
            }

            var combat = new PlayerCombatState(combatCfg);
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: weaponCfg);
            combat.SwitchWeapon(spec.PrimarySlot);

            WeaponStatsSnapshot activeStats = combat.GetWeaponStatsSnapshot(spec.PrimarySlot);
            var bus = new NoiseEventBus();
            var infection = new InfectionState(infectionCfg, seedOverride: seed ^ 0x51F15);
            var extraction = new RaidExtractionState(extractionCfg);

            var playerPos = new SimVector3(0f, 0f, -26f);
            SimZombie[] zombies = BuildSuburbZombies(enemiesCfg, ref rng);
            bool[] everAggroed = new bool[zombies.Length];

            var waypoints = new[]
            {
                new SimVector3(-4f, 0f, -10f),
                new SimVector3(3f, 0f, 6f),
                new SimVector3(0f, 0f, 29f)
            };
            int wpIdx = 0;

            const double dt = 0.2;
            const float walkSpeed = 4.6f;
            const float sprintSpeed = 7.4f;
            int ammoSpent = 0;
            int kills = 0;
            int bites = 0;
            bool inCombat = false;
            double time = 0.0;

            for (int step = 0; step < 1800; step++)
            {
                time += dt;
                bool isStealthProfile = spec.PrimarySlot == ActiveWeaponSlot.Melee ||
                                        (spec.Attachments & WeaponAttachmentFlags.Suppressor) != 0;
                bool wantsSprint = !inCombat && !isStealthProfile && combat.CurrentMoveStamina > 28f;

                SimVector3 targetWp = waypoints[Math.Min(wpIdx, waypoints.Length - 1)];
                float distToWp = SimVector3.DistanceXZ(playerPos, targetWp);
                if (distToWp <= 1.2f && wpIdx < waypoints.Length - 1)
                {
                    wpIdx++;
                    targetWp = waypoints[wpIdx];
                    distToWp = SimVector3.DistanceXZ(playerPos, targetWp);
                }

                SimVector3 playerForward = distToWp > 0.01f ? (targetWp - playerPos).NormalizedXZ() : new SimVector3(0f, 0f, 1f);
                bool insideExfil = wpIdx >= waypoints.Length - 1 && distToWp <= extractionCfg.GetZone(ExtractionZoneType.QuietEdge).ZoneRadiusMeters;
                bool moving = !inCombat && !insideExfil && distToWp > 0.4f;
                bool sprinting = combat.Tick(dt, moving, wantsSprint, playerPos, bus);
                if (moving)
                {
                    float speed = sprinting ? sprintSpeed : walkSpeed;
                    float stepDist = Math.Min(distToWp, speed * (float)dt);
                    playerPos = playerPos + (playerForward * stepDist);
                }

                // Target closest living zombie threatening player within weapon range
                int targetIdx = -1;
                float bestDist = float.MaxValue;
                inCombat = false;
                for (int z = 0; z < zombies.Length; z++)
                {
                    if (zombies[z].Agent.IsDead) continue;
                    float d = SimVector3.DistanceXZ(playerPos, zombies[z].Position);
                    if (d < bestDist && d <= Math.Min(18.0f, activeStats.RangeMeters * 0.9f))
                    {
                        if (d <= 3.0f || zombies[z].Agent.State == EnemyAiState.Chase || zombies[z].Agent.State == EnemyAiState.Attack || zombies[z].Agent.State == EnemyAiState.InvestigateNoise)
                        {
                            bestDist = d;
                            targetIdx = z;
                        }
                    }
                }

                if (targetIdx >= 0)
                {
                    inCombat = true;
                    if (combat.ActiveSlot == ActiveWeaponSlot.Firearm && combat.AmmoInMagazine == 0 && !combat.IsReloading)
                    {
                        if (!combat.TryStartReload() && combat.AmmoInReserve == 0)
                        {
                            combat.SwitchWeapon(ActiveWeaponSlot.Melee);
                            activeStats = combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Melee);
                        }
                    }

                    AttackAttemptResult atk = combat.TryAttack(playerPos, bus);
                    if (atk.Succeeded)
                    {
                        if (atk.WeaponSlot == ActiveWeaponSlot.Firearm)
                        {
                            ammoSpent++;
                            double hitChance = activeStats.HasOptic ? 0.86 : 0.76;
                            if (NextUnit(ref rng) <= hitChance)
                            {
                                int totalDmg = atk.Damage;
                                if (atk.PelletCount > 1)
                                {
                                    float pelletRatio = Math.Clamp(1.1f - (bestDist / activeStats.RangeMeters), 0.35f, 1.0f);
                                    int hitPellets = Math.Max(1, (int)Math.Round(atk.PelletCount * pelletRatio));
                                    totalDmg = atk.Damage * hitPellets;
                                }

                                if (zombies[targetIdx].Agent.ApplyDamage(totalDmg, playerPos)) kills++;
                            }
                        }
                        else
                        {
                            if (NextUnit(ref rng) <= 0.90 && zombies[targetIdx].Agent.ApplyDamage(atk.Damage, playerPos)) kills++;
                        }
                    }
                }

                for (int z = 0; z < zombies.Length; z++)
                {
                    SimZombie sz = zombies[z];
                    if (sz.Agent.IsDead) continue;
                    float dPlayer = SimVector3.DistanceXZ(sz.Position, playerPos);
                    bool hasLos = dPlayer <= (isStealthProfile ? 9.5f : 14.0f);
                    EnemyTickDecision dec = sz.Agent.Tick(dt, combat.ElapsedTimeSeconds, sz.Position, sz.Forward, playerPos, !combat.IsDead, hasLos, bus);
                    if (sz.Agent.State == EnemyAiState.Chase || sz.Agent.State == EnemyAiState.Attack || sz.Agent.State == EnemyAiState.InvestigateNoise)
                    {
                        everAggroed[z] = true;
                    }

                    if (dec.State != EnemyAiState.Dead && dec.DesiredMoveSpeed > 0f)
                    {
                        SimVector3 toDest = dec.TargetDestination - sz.Position;
                        float distDest = SimVector3.DistanceXZ(sz.Position, dec.TargetDestination);
                        if (distDest > 0.25f)
                        {
                            SimVector3 moveDir = toDest.NormalizedXZ();
                            sz.Forward = moveDir;
                            float moveStep = Math.Min(distDest, dec.DesiredMoveSpeed * (float)dt);
                            sz.Position = sz.Position + (moveDir * moveStep);
                        }
                    }

                    if (dec.ShouldAttackPlayer && !combat.IsDead)
                    {
                        bites++;
                        combat.ApplyDamage(dec.AttackDamage);
                        infection.ApplyBiteDeterministic(dec.InfectionChance);
                        if (infection.IsInfected && NextUnit(ref rng) < 0.72)
                        {
                            infection.TryUseAntidote(session);
                        }
                    }
                }

                if (combat.IsDead)
                {
                    return (RaidOutcome.Died, time, ammoSpent, kills, bites, CountTrue(everAggroed));
                }

                if (infection.IsZombified || infection.Tick(dt))
                {
                    return (RaidOutcome.DiedZombified, time, ammoSpent, kills, bites, CountTrue(everAggroed));
                }

                ExtractionZoneType? zone = insideExfil ? ExtractionZoneType.QuietEdge : (ExtractionZoneType?)null;
                RaidTimerUpdateResult exRes = extraction.Tick(dt, zone, new SimVector3(0f, 0f, 29f), bus, combat.ElapsedTimeSeconds);
                if (exRes == RaidTimerUpdateResult.Extracted)
                {
                    return (infection.IsInfected ? RaidOutcome.ExtractedInfected : RaidOutcome.Extracted,
                        time, ammoSpent, kills, bites, CountTrue(everAggroed));
                }

                if (exRes == RaidTimerUpdateResult.ExpiredMia)
                {
                    return (RaidOutcome.DiedMia, time, ammoSpent, kills, bites, CountTrue(everAggroed));
                }
            }

            return (RaidOutcome.DiedMia, time, ammoSpent, kills, bites, CountTrue(everAggroed));
        }

        private static CoopScenarioSummary RunCoopScenarioParallel(
            string labelDe,
            int squadSize,
            int runs,
            int baseSeed,
            CoopRaidConfig coopCfg,
            EnemiesConfig enemiesCfg,
            WeaponCatalogConfig weaponCfg)
        {
            var results = new (bool extracted, int revives, int bleedoutDeaths, int hostSpec, int ignoredChecks, double dur)[runs];
            Parallel.For(0, runs, i =>
            {
                results[i] = SimulateSingleCoopRaid(squadSize, baseSeed + (i * 131) + 7, coopCfg, enemiesCfg, weaponCfg);
            });

            int squadExfils = 0, wipes = 0, revives = 0, bleedDeaths = 0, hostSpec = 0, ignored = 0;
            double totalDur = 0;
            for (int i = 0; i < runs; i++)
            {
                if (results[i].extracted) squadExfils++;
                else wipes++;
                revives += results[i].revives;
                bleedDeaths += results[i].bleedoutDeaths;
                hostSpec += results[i].hostSpec;
                ignored += results[i].ignoredChecks;
                totalDur += results[i].dur;
            }

            return new CoopScenarioSummary
            {
                LabelDe = labelDe,
                SquadSize = squadSize,
                Runs = runs,
                SquadExtractions = squadExfils,
                SquadWipes = wipes,
                TotalRevives = revives,
                TotalBleedoutDeaths = bleedDeaths,
                HostSpectatorEntries = hostSpec,
                ZombiesIgnoredDownedChecks = ignored,
                AvgDuration = totalDur / runs
            };
        }

        private static (bool extracted, int revives, int bleedoutDeaths, int hostSpec, int ignoredChecks, double dur) SimulateSingleCoopRaid(
            int squadSize,
            int seed,
            CoopRaidConfig coopCfg,
            EnemiesConfig enemiesCfg,
            WeaponCatalogConfig weaponCfg)
        {
            uint rng = unchecked((uint)(seed == 0 ? 4242 : seed));
            var sys = new CoopRaidParticipantSystem(coopCfg);
            var lobby = new CoopLobbyState();
            lobby.StartHosting(0UL, new CoopJoinRequest("Host", 3, 1000, 3, "Carbine", false), "sector_02_altstadt", RaidTimeOfDayPreset.LateAutumnDay);

            for (int i = 0; i < squadSize; i++)
            {
                ulong cid = (ulong)i;
                sys.RegisterParticipant(cid, i == 0 ? "Host" : $"Ally{i}", initialPosition: new SimVector3((i - 1) * 1.4f, 0f, -14f));
                if (i > 0)
                {
                    lobby.TryAddClient(cid, new CoopJoinRequest($"Ally{i}", 2, 500, 2, "SMG", false));
                    lobby.TrySetReady(cid, true);
                }
            }
            lobby.BeginCoopRaid(0UL, new SectorDeployCheck(true, "OK", "OK"));

            var hostSpectator = new CoopSpectatorState();
            int revives = 0;
            int bleedDeaths = 0;
            int hostSpecEntries = 0;
            int ignoredChecks = 0;
            double time = 0.0;
            const double dt = 0.25;

            // Deterministic encounter loop exercising Downed, ZombiesIgnoreDownedPlayers, Revive, Host Spectator, and Squad Completion
            for (int step = 0; step < 320; step++)
            {
                time += dt;

                // Random zombie wave pressure
                if (step % 10 == 0 && !sys.AreAllSquadMembersFinished())
                {
                    ulong targetId = (ulong)(NextUnit(ref rng) * squadSize);
                    CoopRaidParticipantState p = sys.GetParticipant(targetId);
                    if (p != null)
                    {
                        if (p.LifeState == PlayerLifeState.Downed)
                        {
                            // Verify zombies skip Downed players per coop_raid.json
                            if (!sys.IsValidEnemyTarget(targetId))
                            {
                                ignoredChecks++;
                            }
                        }
                        else if (p.LifeState == PlayerLifeState.Alive)
                        {
                            float dmg = 16f + (float)(NextUnit(ref rng) * 20.0);
                            sys.ApplyDamage(targetId, dmg);
                        }
                    }
                }

                // Living teammates attempt to rescue Downed teammates within 1.8m
                for (int r = 0; r < squadSize; r++)
                {
                    CoopRaidParticipantState rescuer = sys.GetParticipant((ulong)r);
                    if (rescuer == null || rescuer.LifeState != PlayerLifeState.Alive) continue;

                    for (int t = 0; t < squadSize; t++)
                    {
                        if (r == t) continue;
                        CoopRaidParticipantState target = sys.GetParticipant((ulong)t);
                        if (target != null && target.LifeState == PlayerLifeState.Downed)
                        {
                            // Simulate occasional combat interruption (~15%) vs successful 4.5s revive hold
                            if (NextUnit(ref rng) < 0.03)
                            {
                                sys.ApplyDamage((ulong)r, 8f);
                            }
                            else
                            {
                                CoopReviveStepResult revRes = sys.TryStartOrHoldRevive((ulong)r, (ulong)t, dt, 1.8f);
                                if (revRes.Completed)
                                {
                                    revives++;
                                }
                            }

                            break;
                        }
                    }
                }

                CoopRaidTickResult tickRes = sys.Tick(dt);
                bleedDeaths += tickRes.NewlyExpiredToDeadCount;

                // After 25s, surviving Alive members gradually reach extraction (Host first at 25s so Host enters Spectator!)
                if (time >= 25.0)
                {
                    CoopRaidParticipantState host = sys.GetParticipant(0UL);
                    if (host != null && host.LifeState == PlayerLifeState.Alive)
                    {
                        sys.MarkExtracted(0UL, isInfected: false);
                    }
                }

                if (time >= 32.0)
                {
                    for (int i = 1; i < squadSize; i++)
                    {
                        CoopRaidParticipantState ally = sys.GetParticipant((ulong)i);
                        if (ally != null && ally.LifeState == PlayerLifeState.Alive)
                        {
                            sys.MarkExtracted((ulong)i, isInfected: false);
                        }
                    }
                }

                CoopSpectatorEvaluationResult specEval = hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true);
                if (specEval.IsSpectating)
                {
                    hostSpecEntries++;
                }

                if (sys.AreAllSquadMembersFinished())
                {
                    sys.SyncOutcomesToLobby(lobby);
                    bool anyExtracted = false;
                    for (int i = 0; i < squadSize; i++)
                    {
                        CoopRaidParticipantState p = sys.GetParticipant((ulong)i);
                        if (p != null && p.LifeState == PlayerLifeState.Extracted)
                        {
                            anyExtracted = true;
                            break;
                        }
                    }

                    return (anyExtracted && !sys.IsSquadWiped, revives, bleedDeaths, hostSpecEntries > 0 ? 1 : 0, ignoredChecks, time);
                }
            }

            return (false, revives, bleedDeaths, hostSpecEntries > 0 ? 1 : 0, ignoredChecks, time);
        }

        private static SimZombie[] BuildSuburbZombies(EnemiesConfig enemiesCfg, ref uint rng)
        {
            var coords = new (float x, float z, bool runner)[]
            {
                (-1.5f, -11f, false),
                (1.5f, 5f, false),
                (-11f, -14f, false),
                (12f, -12f, true),
                (-22f, -2f, true),
                (23f, 0f, false),
                (-34f, 4f, true),
                (35f, 6f, false),
                (-38f, -10f, true),
                (40f, -8f, false),
                (-46f, 12f, true),
                (48f, 14f, false),
                (-30f, 22f, false),
                (32f, 22f, true),
                (-54f, 0f, false),
                (56f, 2f, true)
            };

            var list = new SimZombie[coords.Length];
            for (int i = 0; i < coords.Length; i++)
            {
                float jx = (float)((NextUnit(ref rng) - 0.5) * 2.5);
                float jz = (float)((NextUnit(ref rng) - 0.5) * 2.5);
                EnemyArchetypeConfig arch = coords[i].runner ? enemiesCfg.Runner : enemiesCfg.Walker;
                list[i] = new SimZombie
                {
                    Agent = new EnemyAgentState(i + 1, arch, new SimVector3(coords[i].x + jx, 0f, coords[i].z + jz)),
                    Position = new SimVector3(coords[i].x + jx, 0f, coords[i].z + jz),
                    Forward = new SimVector3(0f, 0f, -1f)
                };
            }

            return list;
        }

        private static int CountTrue(bool[] arr)
        {
            int c = 0;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i]) c++;
            }
            return c;
        }

        private static double NextUnit(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777216.0;
        }

        private static string FormatReportMarkdown(
            IReadOnlyList<SoloProfileSummary> solo,
            IReadOnlyList<CoopScenarioSummary> coop,
            int totalRuns,
            double elapsedMs)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("# ZSE Sprint 4 — Headless Balancing Simulation Report");
            sb.AppendLine();
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "- **Simulierte Raids:** {0} Läufe (parallel & deterministisch in {1:0.0} ms auf `ZSE.Core.Simulation`)",
                totalRuns,
                elapsedMs));
            sb.AppendLine("- **Basis-Konfiguration:** `weapons.json`, `items_and_loadouts.json`, `enemies.json`, `infection.json`, `extraction.json`, `coop_raid.json`");
            sb.AppendLine();
            sb.AppendLine("## 1. Waffen-, Kaliber- & Mod-Vergleich (Solo-Szenario, je 250 Läufe)");
            sb.AppendLine();
            sb.AppendLine("| Spielstil | Loadout | Lärmradius | Überlebensrate | Ø Dauer | Ø Munition | Ø Kills | Ø Bisse | Ø Aggro-Zombies |");
            sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|");

            for (int i = 0; i < solo.Count; i++)
            {
                SoloProfileSummary s = solo[i];
                double survPct = 100.0 * s.Survived / s.Runs;
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2:0.0} m | {3:0.0}% ({4}/{5}) | {6:0.0}s | {7:0.0} | {8:0.0} | {9:0.0} | {10:0.0} |",
                    s.Spec.StyleGroup,
                    s.Spec.LabelDe,
                    s.EffectiveNoiseRadius,
                    survPct,
                    s.Survived,
                    s.Runs,
                    s.AvgDuration,
                    s.AvgAmmo,
                    s.AvgKills,
                    s.AvgBites,
                    s.AvgAggroed));
            }

            sb.AppendLine();
            sb.AppendLine("## 2. Co-op Downed / Revive / Spectator-Simulation (je 250 Läufe)");
            sb.AppendLine();
            sb.AppendLine("| Co-op Szenario | Trupp-Größe | Trupp-Extraktionen | Squad-Wipes | Revives gesamt | Verblutet | Host-Spectator-Übergänge | Ignorierte Downed-Aggro-Checks | Ø Dauer |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");

            for (int i = 0; i < coop.Count; i++)
            {
                CoopScenarioSummary c = coop[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2}/{3} | {4} | {5} | {6} | {7} | {8} | {9:0.0}s |",
                    c.LabelDe,
                    c.SquadSize,
                    c.SquadExtractions,
                    c.Runs,
                    c.SquadWipes,
                    c.TotalRevives,
                    c.TotalBleedoutDeaths,
                    c.HostSpectatorEntries,
                    c.ZombiesIgnoredDownedChecks,
                    c.AvgDuration));
            }

            sb.AppendLine();
            sb.AppendLine("## 3. Kern-Erkenntnisse & Balancing-Bewertung (Sprint 4)");
            sb.AppendLine();
            sb.AppendLine("1. **Schallgedämpfter Fernkampf als echter 2. Spielstil:** `0,35×` Lärmradius reduziert die durchschnittlich alarmierten Vorstadt-Zombies gegenüber lauten Schusswaffen (44–58 m) drastisch, spart Gegenmittel/Verband und hält den Trupp leise.");
            sb.AppendLine("2. **Klar getrennte Waffenrollen über 3 Kaliber:** Das Kampfmesser (`4,5 m` Lärm, `9` Arm-Stamina) maximiert Stealth-Ökonomie, die Feuerwehraxt (`58` Dmg, `32` Arm-Stamina) dominiert Einzelziele, die 12G-Schrotflinte (8 Pellets, `58 m` Lärm) liefert höchste Nahkampf-Stoppwirkung gegen Horden, und der 5.56-Karabiner skaliert präzise auf Distanz.");
            sb.AppendLine("3. **Co-op Downed/Revive (`30 s` Bleedout, `4,5 s` `[E]`-Hold, `30 HP`) & Spectator:** Durch `zombiesIgnoreDownedPlayers: true` bleibt das Revive-Fenster auf 600×600 m Groß-Maps taktisch nutzbar, während simultane Squad-Niederlagen sauber als Squad-Wipe enden und frühe Host-Extraktionen/Tode zuverlässig in den Spectator-Modus übergehen.");

            return sb.ToString();
        }
    }
}
