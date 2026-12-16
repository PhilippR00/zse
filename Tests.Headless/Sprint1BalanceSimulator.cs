using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;

namespace ZSE.Core.Simulation
{
    public enum RaidSimulationStrategy
    {
        StealthMeleeQuietExfil = 0,
        FirearmQuietExfil = 1,
        FirearmLoudExfil = 2,
        InfectedNoAntidoteEmergency = 3
    }

    public sealed class SingleRaidSimResult
    {
        public RaidSimulationStrategy Strategy { get; set; }
        public RaidOutcome Outcome { get; set; }
        public bool Survived { get; set; }
        public bool BecameInfected { get; set; }
        public bool CuredInRaid { get; set; }
        public bool ExtractedInfected { get; set; }
        public bool DiedZombified { get; set; }
        public double DurationSeconds { get; set; }
        public int AmmoSpent { get; set; }
        public int Kills { get; set; }
        public int BitesTaken { get; set; }
        public int AlarmPulses { get; set; }
        public int RemainingHp { get; set; }
    }

    public sealed class StrategySimulationSummary
    {
        public RaidSimulationStrategy Strategy { get; }
        public string StrategyLabel { get; }
        public int TotalRuns { get; }
        public int SurvivedCount { get; }
        public int ExtractedCleanCount { get; }
        public int ExtractedInfectedCount { get; }
        public int DiedCombatCount { get; }
        public int DiedZombifiedCount { get; }
        public int DiedMiaCount { get; }
        public int InfectedRunsCount { get; }
        public int CuredInRaidCount { get; }
        public double SurvivalRatePercent => TotalRuns > 0 ? (100.0 * SurvivedCount / TotalRuns) : 0.0;
        public double InfectionRatePercent => TotalRuns > 0 ? (100.0 * InfectedRunsCount / TotalRuns) : 0.0;
        public double ZombificationRatePercent => TotalRuns > 0 ? (100.0 * DiedZombifiedCount / TotalRuns) : 0.0;
        public double AverageDurationSeconds { get; }
        public double AverageAmmoSpent { get; }
        public double AverageKills { get; }
        public double AverageBitesTaken { get; }

        public StrategySimulationSummary(
            RaidSimulationStrategy strategy,
            string strategyLabel,
            int totalRuns,
            int survivedCount,
            int extractedCleanCount,
            int extractedInfectedCount,
            int diedCombatCount,
            int diedZombifiedCount,
            int diedMiaCount,
            int infectedRunsCount,
            int curedInRaidCount,
            double averageDurationSeconds,
            double averageAmmoSpent,
            double averageKills,
            double averageBitesTaken)
        {
            Strategy = strategy;
            StrategyLabel = strategyLabel;
            TotalRuns = totalRuns;
            SurvivedCount = survivedCount;
            ExtractedCleanCount = extractedCleanCount;
            ExtractedInfectedCount = extractedInfectedCount;
            DiedCombatCount = diedCombatCount;
            DiedZombifiedCount = diedZombifiedCount;
            DiedMiaCount = diedMiaCount;
            InfectedRunsCount = infectedRunsCount;
            CuredInRaidCount = curedInRaidCount;
            AverageDurationSeconds = averageDurationSeconds;
            AverageAmmoSpent = averageAmmoSpent;
            AverageKills = averageKills;
            AverageBitesTaken = averageBitesTaken;
        }
    }

    /// <summary>
    /// Fast, deterministic parallel headless raid simulator exercising the real Core.Simulation rules
    /// (HubRaidSession, PlayerCombatState, NoiseEventBus, EnemyAgentState, InfectionState, RaidExtractionState)
    /// across the 70x70 greybox arena layout.
    /// </summary>
    public sealed class Sprint1BalanceSimulator
    {
        private sealed class SimZombie
        {
            public EnemyAgentState Agent;
            public SimVector3 Position;
            public SimVector3 Forward;
        }

        private readonly ItemsAndLoadoutsConfig _itemsCfg;
        private readonly CombatAndNoiseConfig _combatCfg;
        private readonly EnemiesConfig _enemiesCfg;
        private readonly InfectionConfig _infectionCfg;
        private readonly ExtractionConfig _extractionCfg;

        public Sprint1BalanceSimulator(
            ItemsAndLoadoutsConfig itemsCfg,
            CombatAndNoiseConfig combatCfg,
            EnemiesConfig enemiesCfg,
            InfectionConfig infectionCfg,
            ExtractionConfig extractionCfg)
        {
            _itemsCfg = itemsCfg ?? ItemsAndLoadoutsConfig.Default();
            _combatCfg = combatCfg ?? CombatAndNoiseConfig.Default();
            _enemiesCfg = enemiesCfg ?? EnemiesConfig.Default();
            _infectionCfg = infectionCfg ?? InfectionConfig.Default();
            _extractionCfg = extractionCfg ?? ExtractionConfig.Default();
        }

        public List<StrategySimulationSummary> RunFullMatrixParallel(int runsPerStrategy = 250, int baseSeed = 20261215)
        {
            var strategies = new[]
            {
                RaidSimulationStrategy.StealthMeleeQuietExfil,
                RaidSimulationStrategy.FirearmQuietExfil,
                RaidSimulationStrategy.FirearmLoudExfil,
                RaidSimulationStrategy.InfectedNoAntidoteEmergency
            };

            var summaries = new List<StrategySimulationSummary>(strategies.Length);
            for (int s = 0; s < strategies.Length; s++)
            {
                summaries.Add(RunStrategyParallel(strategies[s], runsPerStrategy, baseSeed + (s * 10000)));
            }

            return summaries;
        }

        public StrategySimulationSummary RunStrategyParallel(RaidSimulationStrategy strategy, int runCount, int baseSeed)
        {
            var results = new SingleRaidSimResult[runCount];
            Parallel.For(0, runCount, i =>
            {
                results[i] = SimulateSingleRaid(strategy, baseSeed + (i * 97) + 1);
            });

            int survived = 0, cleanExfil = 0, infExfil = 0, diedCombat = 0, diedZomb = 0, diedMia = 0;
            int infectedRuns = 0, curedRuns = 0;
            double totalDur = 0.0, totalAmmo = 0.0, totalKills = 0.0, totalBites = 0.0;

            for (int i = 0; i < runCount; i++)
            {
                SingleRaidSimResult r = results[i];
                if (r.Survived) survived++;
                if (r.Outcome == RaidOutcome.Extracted) cleanExfil++;
                else if (r.Outcome == RaidOutcome.ExtractedInfected) infExfil++;
                else if (r.Outcome == RaidOutcome.Died) diedCombat++;
                else if (r.Outcome == RaidOutcome.DiedZombified) diedZomb++;
                else if (r.Outcome == RaidOutcome.DiedMia) diedMia++;

                if (r.BecameInfected) infectedRuns++;
                if (r.CuredInRaid) curedRuns++;
                totalDur += r.DurationSeconds;
                totalAmmo += r.AmmoSpent;
                totalKills += r.Kills;
                totalBites += r.BitesTaken;
            }

            return new StrategySimulationSummary(
                strategy,
                GetStrategyLabel(strategy),
                runCount,
                survived,
                cleanExfil,
                infExfil,
                diedCombat,
                diedZomb,
                diedMia,
                infectedRuns,
                curedRuns,
                runCount > 0 ? totalDur / runCount : 0.0,
                runCount > 0 ? totalAmmo / runCount : 0.0,
                runCount > 0 ? totalKills / runCount : 0.0,
                runCount > 0 ? totalBites / runCount : 0.0);
        }

        public SingleRaidSimResult SimulateSingleRaid(RaidSimulationStrategy strategy, int seed)
        {
            uint rng = unchecked((uint)(seed == 0 ? 1337 : seed));
            var session = new HubRaidSession(_itemsCfg);
            bool bringAntidote = strategy != RaidSimulationStrategy.InfectedNoAntidoteEmergency;
            bool bringFirearm = strategy != RaidSimulationStrategy.StealthMeleeQuietExfil;

            session.TryStartRaid(new LoadoutSelection(
                takeMelee: true,
                takeFirearm: bringFirearm,
                ammoCount: bringFirearm ? 24 : 0,
                putAntidoteInSecureContainer: bringAntidote));

            var combat = new PlayerCombatState(_combatCfg);
            combat.ResetFromRaidLoadout(session.CurrentRaid, _itemsCfg.AmmoItemId);
            combat.SwitchWeapon(bringFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee);

            var bus = new NoiseEventBus();
            var infection = new InfectionState(_infectionCfg, seedOverride: seed ^ 0x51F15);
            var extraction = new RaidExtractionState(_extractionCfg);

            // Spawn positions matching Greybox_Bootstrap.unity (with slight per-run jitter +/- 1.5m)
            var playerPos = new SimVector3(0f, 0f, -22f);
            SimZombie[] zombies = BuildArenaZombies(ref rng);

            // Waypoints per strategy: loot detour then target extraction zone
            bool useLoudExfil = strategy == RaidSimulationStrategy.FirearmLoudExfil ||
                                (strategy == RaidSimulationStrategy.InfectedNoAntidoteEmergency && (NextUnit(ref rng) < 0.55));
            SimVector3 exfilPos = useLoudExfil ? new SimVector3(10.5f, 0f, -2.5f) : new SimVector3(0f, 0f, 29f);
            ExtractionZoneType exfilType = useLoudExfil ? ExtractionZoneType.LoudEarly : ExtractionZoneType.QuietEdge;

            SimVector3[] waypoints = strategy switch
            {
                RaidSimulationStrategy.StealthMeleeQuietExfil => new[]
                {
                    new SimVector3(-8.5f, 0f, -15f),
                    new SimVector3(-11f, 0f, 1f),
                    new SimVector3(-8f, 0f, 13f),
                    exfilPos
                },
                RaidSimulationStrategy.FirearmQuietExfil => new[]
                {
                    new SimVector3(4f, 0f, -6f),
                    new SimVector3(-7f, 0f, 11f),
                    exfilPos
                },
                RaidSimulationStrategy.FirearmLoudExfil => new[]
                {
                    new SimVector3(4.5f, 0f, -8f),
                    exfilPos
                },
                _ => new[]
                {
                    new SimVector3(3f, 0f, -10f),
                    exfilPos
                }
            };

            if (strategy == RaidSimulationStrategy.InfectedNoAntidoteEmergency)
            {
                // Player starts already infected halfway through the infection timer (pressure test!)
                infection.ForceInfect();
                infection.Tick(_infectionCfg.InfectionTimerSeconds * (0.25 + (0.35 * NextUnit(ref rng))));
            }

            const double dt = 0.2;
            const float walkSpeed = 4.6f;
            const float sprintSpeed = 7.4f;
            int wpIndex = 0;
            int ammoStart = combat.TotalAmmo;
            int kills = 0;
            int bites = 0;
            bool becameInfected = infection.IsInfected;
            bool curedInRaid = false;

            while (session.Phase == GameLoopPhase.InRaid)
            {
                SimVector3 goal = waypoints[Math.Min(wpIndex, waypoints.Length - 1)];
                float distToGoal = SimVector3.DistanceXZ(playerPos, goal);
                bool insideExfil = wpIndex >= waypoints.Length - 1 && distToGoal <= _extractionCfg.GetZone(exfilType).ZoneRadiusMeters;

                // Find closest living zombie threatening player
                SimZombie threat = FindClosestAliveZombie(zombies, playerPos, out float threatDist);

                bool engaging = false;
                if (threat != null)
                {
                    float engageDist = combat.ActiveSlot == ActiveWeaponSlot.Firearm ? 14.5f : 2.35f;
                    if (strategy == RaidSimulationStrategy.StealthMeleeQuietExfil)
                    {
                        // Stealth player only engages if zombie is actively chasing or right in path
                        engaging = (threat.Agent.State == EnemyAiState.Chase || threat.Agent.State == EnemyAiState.Attack || threatDist <= 3.0f) &&
                                   threatDist <= 2.35f;
                    }
                    else
                    {
                        engaging = threatDist <= engageDist &&
                                   (threat.Agent.State == EnemyAiState.Chase || threat.Agent.State == EnemyAiState.Attack ||
                                    threat.Agent.State == EnemyAiState.InvestigateNoise || threatDist <= 10.5f);
                    }
                }

                // Move if not holding extraction zone and not locked in melee swing
                bool wantsMove = !insideExfil && !(engaging && combat.ActiveSlot == ActiveWeaponSlot.Melee);
                bool wantsSprint = wantsMove &&
                                   (strategy == RaidSimulationStrategy.InfectedNoAntidoteEmergency ||
                                    (threat != null && threatDist < 7.0f && strategy != RaidSimulationStrategy.StealthMeleeQuietExfil));

                bool sprinting = combat.Tick(dt, wantsMove, wantsSprint, playerPos, bus);

                if (wantsMove)
                {
                    SimVector3 dir = (goal - playerPos).NormalizedXZ();
                    float stepSpeed = sprinting ? sprintSpeed : walkSpeed;
                    float stepDist = Math.Min(distToGoal, stepSpeed * (float)dt);
                    playerPos = playerPos + (dir * stepDist);

                    if (SimVector3.DistanceXZ(playerPos, goal) <= 1.2f && wpIndex < waypoints.Length - 1)
                    {
                        wpIndex++;
                        session.TryAddRaidLoot("loot_canned_food", 1, preferSecureContainer: false);
                    }
                }

                // Combat action
                if (engaging && threat != null)
                {
                    if (combat.ActiveSlot == ActiveWeaponSlot.Firearm && combat.AmmoInMagazine == 0)
                    {
                        if (!combat.TryStartReload() && combat.AmmoInReserve == 0)
                        {
                            combat.SwitchWeapon(ActiveWeaponSlot.Melee);
                        }
                    }

                    AttackAttemptResult atk = combat.TryAttack(playerPos, bus);
                    if (atk.Succeeded)
                    {
                        // Accuracy model: firearm ~76% hit rate under movement pressure, melee ~90%
                        double hitChance = atk.WeaponSlot == ActiveWeaponSlot.Firearm ? 0.76 : 0.90;
                        if (NextUnit(ref rng) <= hitChance)
                        {
                            bool killed = threat.Agent.ApplyDamage(atk.Damage, playerPos);
                            if (killed)
                            {
                                kills++;
                            }
                        }
                    }
                }

                // Tick all zombies
                for (int i = 0; i < zombies.Length; i++)
                {
                    SimZombie z = zombies[i];
                    if (z.Agent.IsDead) continue;

                    float dPlayer = SimVector3.DistanceXZ(z.Position, playerPos);
                    // Simplified suburban sightline occlusion: stealth corridor has buildings/hedges reducing long-range sight
                    float maxLosDist = strategy == RaidSimulationStrategy.StealthMeleeQuietExfil ? 9.5f : 16.0f;
                    bool hasLos = dPlayer <= maxLosDist;

                    EnemyTickDecision dec = z.Agent.Tick(
                        dt,
                        combat.ElapsedTimeSeconds,
                        z.Position,
                        z.Forward,
                        playerPos,
                        !combat.IsDead,
                        hasLos,
                        bus);

                    if (dec.State != EnemyAiState.Dead && dec.DesiredMoveSpeed > 0f)
                    {
                        SimVector3 toDest = dec.TargetDestination - z.Position;
                        float distDest = SimVector3.DistanceXZ(z.Position, dec.TargetDestination);
                        if (distDest > 0.25f)
                        {
                            SimVector3 moveDir = toDest.NormalizedXZ();
                            z.Forward = moveDir;
                            float moveStep = Math.Min(distDest, dec.DesiredMoveSpeed * (float)dt);
                            z.Position = z.Position + (moveDir * moveStep);
                        }
                    }

                    if (dec.ShouldAttackPlayer && !combat.IsDead)
                    {
                        bites++;
                        combat.ApplyDamage(dec.AttackDamage);
                        if (infection.ApplyBiteDeterministic(dec.InfectionChance))
                        {
                            becameInfected = true;
                        }
                    }
                }

                if (combat.IsDead)
                {
                    session.CompleteDeath(RaidOutcome.Died, extraction.RaidElapsedSeconds, kills);
                    break;
                }

                if (infection.IsZombified)
                {
                    session.CompleteDeath(RaidOutcome.DiedZombified, extraction.RaidElapsedSeconds, kills);
                    break;
                }

                // Use antidote immediately if infected and carrying one
                if (infection.IsInfected && bringAntidote && infection.TryUseAntidote(session))
                {
                    curedInRaid = true;
                }

                if (infection.Tick(dt))
                {
                    session.CompleteDeath(RaidOutcome.DiedZombified, extraction.RaidElapsedSeconds, kills);
                    break;
                }

                RaidTimerUpdateResult exRes = extraction.Tick(
                    dt,
                    insideExfil ? exfilType : (ExtractionZoneType?)null,
                    exfilPos,
                    bus,
                    combat.ElapsedTimeSeconds);

                if (exRes == RaidTimerUpdateResult.ExpiredMia)
                {
                    session.CompleteDeath(RaidOutcome.DiedMia, extraction.RaidElapsedSeconds, kills);
                    break;
                }

                if (exRes == RaidTimerUpdateResult.Extracted)
                {
                    session.CompleteExtraction(infection.IsInfected, extraction.RaidElapsedSeconds, kills);
                    break;
                }
            }

            RaidSummarySnapshot summary = session.LastSummary;
            return new SingleRaidSimResult
            {
                Strategy = strategy,
                Outcome = summary != null ? summary.Outcome : RaidOutcome.Died,
                Survived = summary != null && summary.Survived,
                BecameInfected = becameInfected,
                CuredInRaid = curedInRaid,
                ExtractedInfected = summary != null && summary.ExtractedInfected,
                DiedZombified = summary != null && summary.Outcome == RaidOutcome.DiedZombified,
                DurationSeconds = summary != null ? summary.RaidDurationSeconds : extraction.RaidElapsedSeconds,
                AmmoSpent = Math.Max(0, ammoStart - combat.TotalAmmo),
                Kills = kills,
                BitesTaken = bites,
                AlarmPulses = extraction.AlarmPulsesEmitted,
                RemainingHp = combat.CurrentHp
            };
        }

        public static string FormatMarkdownReport(IReadOnlyList<StrategySimulationSummary> summaries, int totalRuns, double elapsedMs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# ZSE Sprint 1 — Headless Balancing Simulation Report");
            sb.AppendLine();
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "- **Simulierte Raids:** {0} Läufe (parallel & deterministisch in {1:F1} ms auf `ZSE.Core.Simulation`)",
                totalRuns,
                elapsedMs));
            sb.AppendLine("- **Basis-Konfiguration:** `items_and_loadouts.json`, `combat_and_noise.json`, `enemies.json`, `infection.json`, `extraction.json`");
            sb.AppendLine();
            sb.AppendLine("## Ergebnisse nach Strategie");
            sb.AppendLine();
            sb.AppendLine("| Strategie | Überlebensrate | Ø Raid-Dauer | Infektionsrate | Zombifizierungen | Ø Munition | Ø Kills | Ø Bisse |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");

            for (int i = 0; i < summaries.Count; i++)
            {
                StrategySimulationSummary s = summaries[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1:F1}% ({2}/{3}) | {4:F1}s | {5:F1}% | {6:F1}% | {7:F1} | {8:F1} | {9:F1} |",
                    s.StrategyLabel,
                    s.SurvivalRatePercent,
                    s.SurvivedCount,
                    s.TotalRuns,
                    s.AverageDurationSeconds,
                    s.InfectionRatePercent,
                    s.ZombificationRatePercent,
                    s.AverageAmmoSpent,
                    s.AverageKills,
                    s.AverageBitesTaken));
            }

            sb.AppendLine();
            sb.AppendLine("## Ausgangsverteilung im Detail");
            sb.AppendLine();
            sb.AppendLine("| Strategie | Extrahiert (gesund) | Extrahiert (infiziert) | Geheilt im Raid | Tod (Kampf) | Tod (Zombifiziert) | Tod (MIA) |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|");

            for (int i = 0; i < summaries.Count; i++)
            {
                StrategySimulationSummary s = summaries[i];
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2} | {3} | {4} | {5} | {6} |",
                    s.StrategyLabel,
                    s.ExtractedCleanCount,
                    s.ExtractedInfectedCount,
                    s.CuredInRaidCount,
                    s.DiedCombatCount,
                    s.DiedZombifiedCount,
                    s.DiedMiaCount));
            }

            sb.AppendLine();
            sb.AppendLine("## Kern-Erkenntnisse & empfohlene Balancing-Schrauben nach erstem Playtest");
            sb.AppendLine();
            sb.AppendLine("1. **Stealth vs. Schusswaffe (Lärm-Risiko-Trade-off):** Leiser Nahkampf spart Munition und zieht deutlich weniger Runner an, dauert aber auf dem Weg zum fernen Rand-Exfil spürbar länger.");
            sb.AppendLine("2. **Lauter Kurz-Exfil als echte Risiko-Entscheidung:** Der zentrale Alarm-Exfil spart Laufzeit, lockt durch 42m-Alarm-Pulse jedoch zuverlässig mehrere Runner & Walker an — hoher Munitions- und HP-Druck während des 9s-Countdowns.");
            sb.AppendLine("3. **Infektions-USP ohne Gegenmittel:** Bei knappem Infektions-Timer entscheidet die Wahl zwischen schnellem Alarm-Exfil (hohes Kampf-Risiko, aber rechtzeitig raus + 200 CR Hub-Behandlung) vs. sicherem Rand-Exfil (Gefahr der Zombifizierung unterwegs).");
            sb.AppendLine("4. **Konkrete Stellschrauben in JSON (`Assets/_Project/Data/`):**");
            sb.AppendLine("   - `enemies.json` → `runner.chaseSpeed` (`5.2`) & `runner.hearingMultiplier` (`1.35`): falls Runner im ersten eigenen Playtest zu gnadenlos aufschließen, leicht Richtung `4.6` / `1.2` senken.");
            sb.AppendLine("   - `extraction.json` → `loudExtraction.countdownSeconds` (`9.0`) & `alarmNoiseRadiusMeters` (`42.0`): steuert exakt, wie heiß der Alarm-Exfil wird.");
            sb.AppendLine("   - `infection.json` → `infectionTimerSeconds` (`120.0`) & `hubTreatmentCostCredits` (`200`): bestimmt den Druck zwischen Gegenmittel-Suche und sofortigem Abbruch.");

            return sb.ToString();
        }

        private SimZombie[] BuildArenaZombies(ref uint rng)
        {
            var specs = new (int id, EnemyArchetype type, SimVector3 pos)[]
            {
                (1, EnemyArchetype.Walker, new SimVector3(-5f, 0f, -9f)),
                (2, EnemyArchetype.Walker, new SimVector3(9f, 0f, 3f)),
                (3, EnemyArchetype.Walker, new SimVector3(-4f, 0f, 18f)),
                (4, EnemyArchetype.Runner, new SimVector3(10f, 0f, -10f)),
                (5, EnemyArchetype.Runner, new SimVector3(-12f, 0f, 9f)),
                (6, EnemyArchetype.Runner, new SimVector3(9f, 0f, 22f))
            };

            var list = new SimZombie[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                float jx = (float)((NextUnit(ref rng) - 0.5) * 3.0);
                float jz = (float)((NextUnit(ref rng) - 0.5) * 3.0);
                var spawn = new SimVector3(specs[i].pos.X + jx, 0f, specs[i].pos.Z + jz);
                float angle = (float)(NextUnit(ref rng) * Math.PI * 2.0);
                list[i] = new SimZombie
                {
                    Agent = new EnemyAgentState(specs[i].id, _enemiesCfg.Get(specs[i].type), spawn),
                    Position = spawn,
                    Forward = new SimVector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle))
                };
            }

            return list;
        }

        private static SimZombie FindClosestAliveZombie(SimZombie[] zombies, SimVector3 pos, out float bestDist)
        {
            SimZombie best = null;
            bestDist = float.MaxValue;
            for (int i = 0; i < zombies.Length; i++)
            {
                if (zombies[i].Agent.IsDead) continue;
                float d = SimVector3.DistanceXZ(zombies[i].Position, pos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = zombies[i];
                }
            }

            return best;
        }

        private static string GetStrategyLabel(RaidSimulationStrategy strategy)
        {
            return strategy switch
            {
                RaidSimulationStrategy.StealthMeleeQuietExfil => "Stealth / Nahkampf + ruhiger Exfil",
                RaidSimulationStrategy.FirearmQuietExfil => "Schusswaffe + ruhiger Exfil",
                RaidSimulationStrategy.FirearmLoudExfil => "Schusswaffe + lauter Kurz-Exfil",
                RaidSimulationStrategy.InfectedNoAntidoteEmergency => "Infiziert ohne Gegenmittel (Notfall-Exfil)",
                _ => strategy.ToString()
            };
        }

        private static double NextUnit(ref uint state)
        {
            uint x = state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x == 0 ? 0x5A5E1337u : x;
            return (state & 0x00FFFFFFu) / (double)0x01000000u;
        }
    }
}
