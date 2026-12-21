using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class ZombieArchetypesAiTests
    {
        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static EnemiesConfig LoadEnemiesConfigFromJson()
        {
            string path = GetDataPath("enemies.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");
            var options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = false
            };
            var data = JsonSerializer.Deserialize<EnemiesConfigData>(File.ReadAllText(path), options);
            Assert.That(data, Is.Not.Null);
            return EnemiesConfig.FromData(data);
        }

        [Test]
        public void EnemiesJson_LoadsAllSixArchetypes_PreservesWalkerAndRunner_AndSupportsLegacyDefaults()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();

            // Existing Walker & Runner values stay untouched
            Assert.That(cfg.Walker.MaxHp, Is.EqualTo(95));
            Assert.That(cfg.Walker.ChaseSpeed, Is.EqualTo(1.85f).Within(0.001f));
            Assert.That(cfg.Walker.InfectionChanceOnHit, Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(cfg.Runner.MaxHp, Is.EqualTo(55));
            Assert.That(cfg.Runner.ChaseSpeed, Is.EqualTo(5.2f).Within(0.001f));
            Assert.That(cfg.Runner.InfectionChanceOnHit, Is.EqualTo(0.42f).Within(0.001f));

            // Howler
            Assert.That(cfg.Get(EnemyArchetype.Howler), Is.SameAs(cfg.Howler));
            Assert.That(cfg.Howler.Archetype, Is.EqualTo(EnemyArchetype.Howler));
            Assert.That(cfg.Howler.MaxHp, Is.EqualTo(45));
            Assert.That(cfg.Howler.PatrolSpeed, Is.EqualTo(1.5f).Within(0.001f));
            Assert.That(cfg.Howler.ChaseSpeed, Is.EqualTo(3.4f).Within(0.001f));
            Assert.That(cfg.Howler.SightRangeMeters, Is.EqualTo(20.0f).Within(0.001f));
            Assert.That(cfg.Howler.SightHalfAngleDegrees, Is.EqualTo(72.0f).Within(0.001f));
            Assert.That(cfg.Howler.HearingMultiplier, Is.EqualTo(1.45f).Within(0.001f));
            Assert.That(cfg.Howler.AttackRangeMeters, Is.EqualTo(1.65f).Within(0.001f));
            Assert.That(cfg.Howler.AttackDamage, Is.EqualTo(12));
            Assert.That(cfg.Howler.AttackCooldownSeconds, Is.EqualTo(1.3f).Within(0.001f));
            Assert.That(cfg.Howler.LoseSightGraceSeconds, Is.EqualTo(5.0f).Within(0.001f));
            Assert.That(cfg.Howler.InvestigateTimeoutSeconds, Is.EqualTo(9.0f).Within(0.001f));
            Assert.That(cfg.Howler.InfectionChanceOnHit, Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(cfg.Howler.ScreamWindupSeconds, Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(cfg.Howler.ScreamNoiseRadiusMeters, Is.EqualTo(85.0f).Within(0.001f));
            Assert.That(cfg.Howler.ScreamCooldownSeconds, Is.EqualTo(14.0f).Within(0.001f));
            Assert.That(cfg.Howler.ScreamFrenzyDurationSeconds, Is.EqualTo(6.0f).Within(0.001f));

            // Riot
            Assert.That(cfg.Get(EnemyArchetype.Riot), Is.SameAs(cfg.Riot));
            Assert.That(cfg.Riot.MaxHp, Is.EqualTo(170));
            Assert.That(cfg.Riot.ChaseSpeed, Is.EqualTo(1.7f).Within(0.001f));
            Assert.That(cfg.Riot.AttackDamage, Is.EqualTo(22));
            Assert.That(cfg.Riot.BodyArmorDamageReduction, Is.EqualTo(0.70f).Within(0.001f));

            // Crawler
            Assert.That(cfg.Get(EnemyArchetype.Crawler), Is.SameAs(cfg.Crawler));
            Assert.That(cfg.Crawler.MaxHp, Is.EqualTo(65));
            Assert.That(cfg.Crawler.SightRangeMeters, Is.EqualTo(7.5f).Within(0.001f));
            Assert.That(cfg.Crawler.InfectionChanceOnHit, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(cfg.Crawler.AmbushRangeMeters, Is.EqualTo(5.5f).Within(0.001f));
            Assert.That(cfg.Crawler.AttackMoveSlowSeconds, Is.EqualTo(1.8f).Within(0.001f));
            Assert.That(cfg.Crawler.AttackMoveSlowMultiplier, Is.EqualTo(0.58f).Within(0.001f));

            // Bruiser
            Assert.That(cfg.Get(EnemyArchetype.Bruiser), Is.SameAs(cfg.Bruiser));
            Assert.That(cfg.Bruiser.MaxHp, Is.EqualTo(240));
            Assert.That(cfg.Bruiser.AttackDamage, Is.EqualTo(30));
            Assert.That(cfg.Bruiser.AttackCombatStaminaDrain, Is.EqualTo(32.0f).Within(0.001f));
            Assert.That(cfg.Bruiser.AttackPlayerKnockbackMeters, Is.EqualTo(2.4f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeMinRangeMeters, Is.EqualTo(5.5f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeMaxRangeMeters, Is.EqualTo(16.0f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeWindupSeconds, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeSpeed, Is.EqualTo(4.8f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeDurationSeconds, Is.EqualTo(2.0f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeRecoverySeconds, Is.EqualTo(1.5f).Within(0.001f));
            Assert.That(cfg.Bruiser.ChargeCooldownSeconds, Is.EqualTo(8.0f).Within(0.001f));

            // Legacy 5-arg constructor and missing optional JSON blocks still populate defaults
            var legacy = new EnemiesConfig(cfg.Walker, cfg.Runner, cfg.RaiderFirearm, cfg.RaiderMelee, 0.55f);
            Assert.That(legacy.Howler.MaxHp, Is.EqualTo(45));
            Assert.That(legacy.Riot.BodyArmorDamageReduction, Is.EqualTo(0.70f).Within(0.001f));
            Assert.That(legacy.Crawler.InfectionChanceOnHit, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(legacy.Bruiser.MaxHp, Is.EqualTo(240));

            var partialData = new EnemiesConfigData
            {
                howler = null,
                riot = null,
                crawler = null,
                bruiser = null
            };
            var fromPartial = EnemiesConfig.FromData(partialData);
            Assert.That(fromPartial.Howler.ScreamNoiseRadiusMeters, Is.EqualTo(85.0f).Within(0.001f));
            Assert.That(fromPartial.Bruiser.ChargeSpeed, Is.EqualTo(4.8f).Within(0.001f));
        }

        [Test]
        public void Howler_WindupEmits85mScream_RespectsCooldown_AndDeathAbortsWindup()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();
            var bus = new NoiseEventBus();
            var howlerPos = SimVector3.Zero;
            var playerPos = new SimVector3(0f, 0f, 10f);
            var howler = new EnemyAgentState(101, cfg.Howler, howlerPos);

            // Trigger windup on sighting player beyond 2.5m
            EnemyTickDecision start = howler.Tick(0.1, 0.1, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(start.SpecialPhase, Is.EqualTo(EnemySpecialPhase.HowlerWindup));
            Assert.That(start.DesiredMoveSpeed, Is.EqualTo(0f));
            Assert.That(start.EmittedHowlerScreamThisTick, Is.False);
            Assert.That(start.EnteredChaseThisTick, Is.True);
            Assert.That(bus.EventCount, Is.EqualTo(0));

            // Advance 1.1s: still winding up
            double time = 0.1;
            for (int i = 0; i < 11; i++)
            {
                time += 0.1;
                EnemyTickDecision mid = howler.Tick(0.1, time, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
                Assert.That(mid.SpecialPhase, Is.EqualTo(EnemySpecialPhase.HowlerWindup));
                Assert.That(mid.DesiredMoveSpeed, Is.EqualTo(0f));
                Assert.That(mid.EmittedHowlerScreamThisTick, Is.False);
            }

            // Completion at 1.2s emits 85m HowlerScream owned by Zombie / EnemyId
            time += 0.1;
            EnemyTickDecision emit = howler.Tick(0.1, time, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(emit.SpecialPhase, Is.EqualTo(EnemySpecialPhase.HowlerScreamEmit));
            Assert.That(emit.EmittedHowlerScreamThisTick, Is.True);
            Assert.That(emit.HowlerScreamRadiusMeters, Is.EqualTo(85.0f).Within(0.001f));
            Assert.That(bus.TryGetLatest(out NoiseEvent screamEvt), Is.True);
            Assert.That(screamEvt.SourceType, Is.EqualTo(NoiseSourceType.HowlerScream));
            Assert.That(screamEvt.RadiusMeters, Is.EqualTo(85.0f).Within(0.001f));
            Assert.That(screamEvt.Intensity, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(screamEvt.SourceFaction, Is.EqualTo(CombatFaction.Zombie));
            Assert.That(screamEvt.SourceEntityId, Is.EqualTo(101));

            // Next tick returns to normal chase; cooldown prevents immediate re-scream
            time += 0.1;
            EnemyTickDecision chase = howler.Tick(0.1, time, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(chase.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(chase.SpecialPhase, Is.EqualTo(EnemySpecialPhase.None));
            Assert.That(chase.DesiredMoveSpeed, Is.EqualTo(cfg.Howler.ChaseSpeed).Within(0.001f));

            // Advance 14.0s and verify it can scream again
            for (int i = 0; i < 140; i++)
            {
                time += 0.1;
                howler.Tick(0.1, time, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            }

            Assert.That(howler.ActiveSpecialPhase, Is.EqualTo(EnemySpecialPhase.HowlerWindup));

            // Aborting windup via death never emits a scream
            var abortBus = new NoiseEventBus();
            var doomed = new EnemyAgentState(102, cfg.Howler, howlerPos);
            EnemyTickDecision dStart = doomed.Tick(0.1, 0.1, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, abortBus);
            Assert.That(dStart.SpecialPhase, Is.EqualTo(EnemySpecialPhase.HowlerWindup));
            Assert.That(doomed.ApplyDamage(999, playerPos), Is.True);
            EnemyTickDecision dead = doomed.Tick(2.0, 2.1, howlerPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, abortBus);
            Assert.That(dead.State, Is.EqualTo(EnemyAiState.Dead));
            Assert.That(dead.EmittedHowlerScreamThisTick, Is.False);
            Assert.That(abortBus.EventCount, Is.EqualTo(0));

            // Close proximity (<= 2.5m) skips windup and fights directly
            var meleeBus = new NoiseEventBus();
            var closeHowler = new EnemyAgentState(103, cfg.Howler, howlerPos);
            EnemyTickDecision closeDec = closeHowler.Tick(0.1, 0.1, howlerPos, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 1.5f), true, true, meleeBus);
            Assert.That(closeDec.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(closeDec.ShouldAttackPlayer, Is.True);
            Assert.That(closeDec.SpecialPhase, Is.EqualTo(EnemySpecialPhase.None));
        }

        [Test]
        public void HowlerScream_SendsOtherZombiesToChaseWithFrenzy_AndSelfIgnoresOwnScream()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();
            var bus = new NoiseEventBus();
            var screamPos = new SimVector3(50f, 0f, 50f);

            var selfHowler = new EnemyAgentState(201, cfg.Howler, screamPos);
            var listener = new EnemyAgentState(202, cfg.Walker, new SimVector3(10f, 0f, 50f));
            var farPlayer = new SimVector3(900f, 0f, 900f);

            bus.Emit(screamPos, 85.0f, 1.0f, NoiseSourceType.HowlerScream, timestampSeconds: 1.0, tick: 1, CombatFaction.Zombie, sourceEntityId: 201);

            // Listener 40m away enters Chase + Frenzy (1.18x ChaseSpeed)
            EnemyTickDecision heardDec = listener.Tick(0.1, 1.1, new SimVector3(10f, 0f, 50f), new SimVector3(-1f, 0f, 0f), farPlayer, true, false, bus);
            Assert.That(heardDec.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(heardDec.TargetDestination, Is.EqualTo(screamPos));
            Assert.That(heardDec.IsFrenzied, Is.True);
            Assert.That(listener.IsFrenzied, Is.True);
            Assert.That(heardDec.DesiredMoveSpeed, Is.EqualTo(cfg.Walker.ChaseSpeed * 1.18f).Within(0.001f));

            // Self ignores its own scream
            EnemyTickDecision selfDec = selfHowler.Tick(0.1, 1.1, screamPos, new SimVector3(1f, 0f, 0f), farPlayer, true, false, bus);
            Assert.That(selfDec.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(selfDec.IsFrenzied, Is.False);
            Assert.That(selfHowler.IsFrenzied, Is.False);

            // Frenzy expires after 6.0s
            EnemyTickDecision expired = listener.Tick(6.1, 7.2, new SimVector3(10f, 0f, 50f), new SimVector3(1f, 0f, 0f), farPlayer, true, false, bus);
            Assert.That(listener.IsFrenzied, Is.False);
            Assert.That(expired.IsFrenzied, Is.False);
        }

        [Test]
        public void RiotArmorMitigation_EvaluatesHeadshots_ArmorPiercing_AndNonPiercingWeapons()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();

            // Zero / negative damage
            ArmorMitigationResult zero = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Riot, cfg.Riot, 0, CombatHitZone.Body, "gun_pistol_9mm", false);
            Assert.That(zero.FinalDamage, Is.EqualTo(0));
            Assert.That(zero.WasMitigatedByArmor, Is.False);

            // Headshot bypasses armor completely
            ArmorMitigationResult head = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Riot, cfg.Riot, 100, CombatHitZone.Head, "gun_pistol_9mm", false);
            Assert.That(head.FinalDamage, Is.EqualTo(100));
            Assert.That(head.WasMitigatedByArmor, Is.False);

            // Unarmored zombie bypasses armor
            ArmorMitigationResult walkerBody = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Walker, cfg.Walker, 100, CombatHitZone.Body, "gun_pistol_9mm", false);
            Assert.That(walkerBody.FinalDamage, Is.EqualTo(100));
            Assert.That(walkerBody.WasMitigatedByArmor, Is.False);

            // Standard weapons hit Riot vest -> 70% reduction, WasMitigatedByArmor = true
            string[] standardWeapons = { "gun_pistol_9mm", "gun_smg_9mm", "gun_carbine_556", "melee_combat_knife", "melee_machete", "melee_police_baton", "melee_baseball_bat" };
            foreach (string weaponId in standardWeapons)
            {
                bool isMelee = weaponId.StartsWith("melee_", StringComparison.Ordinal);
                ArmorMitigationResult res = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Riot, cfg.Riot, 100, CombatHitZone.Body, weaponId, isMelee);
                Assert.That(res.FinalDamage, Is.EqualTo(30), $"Expected 70% mitigation for {weaponId}");
                Assert.That(res.WasMitigatedByArmor, Is.True, $"Expected WasMitigatedByArmor=true for {weaponId}");
            }

            // Armor-piercing weapons -> only 15% reduction, WasMitigatedByArmor = false
            string[] apWeapons = { "gun_dmr_sks", "gun_sniper_308", "gun_shotgun_12g", "melee_crowbar", "melee_sledgehammer", "melee_fire_axe", "melee_pipe_wrench" };
            foreach (string weaponId in apWeapons)
            {
                bool isMelee = weaponId.StartsWith("melee_", StringComparison.Ordinal);
                ArmorMitigationResult res = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Riot, cfg.Riot, 100, CombatHitZone.Body, weaponId, isMelee);
                Assert.That(res.FinalDamage, Is.EqualTo(85), $"Expected 15% mitigation for AP weapon {weaponId}");
                Assert.That(res.WasMitigatedByArmor, Is.False, $"Expected WasMitigatedByArmor=false for AP weapon {weaponId}");
            }

            // Very small raw damage clamps to minimum 1
            ArmorMitigationResult minOne = ZombieArmorMitigationRules.EvaluateZombieHit(EnemyArchetype.Riot, cfg.Riot, 1, CombatHitZone.Body, "gun_pistol_9mm", false);
            Assert.That(minOne.FinalDamage, Is.EqualTo(1));
            Assert.That(minOne.WasMitigatedByArmor, Is.True);
        }

        [Test]
        public void Crawler_CrouchesDuringRoamPause_AndAppliesSlowAnd50PercentInfectionOnHit()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();
            var bus = new NoiseEventBus();
            var home = new SimVector3(10f, 0f, 10f);
            var crawler = new EnemyAgentState(301, cfg.Crawler, home);
            crawler.ConfigureRoaming(new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: 0f,
                minStepMeters: 1f,
                maxStepMeters: 1f,
                minPauseSeconds: 5f,
                maxPauseSeconds: 5f));

            // First tick at home enters pause immediately -> CrawlerAmbushCrouch
            EnemyTickDecision pauseDec = crawler.Tick(0.1, 0.1, home, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(pauseDec.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(pauseDec.IsRoamingPaused, Is.True);
            Assert.That(pauseDec.SpecialPhase, Is.EqualTo(EnemySpecialPhase.CrawlerAmbushCrouch));

            // Attack hit delivers slow + 50% infection chance
            var playerPos = new SimVector3(10f, 0f, 11.2f);
            EnemyTickDecision hitDec = crawler.Tick(0.1, 0.2, home, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(hitDec.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(hitDec.ShouldAttackPlayer, Is.True);
            Assert.That(hitDec.AttackMoveSlowSeconds, Is.EqualTo(1.8f).Within(0.001f));
            Assert.That(hitDec.AttackMoveSlowMultiplier, Is.EqualTo(0.58f).Within(0.001f));
            Assert.That(hitDec.InfectionChance, Is.EqualTo(0.50f).Within(0.001f));
        }

        [Test]
        public void Bruiser_ChargeCyclesWindupChargeImpactRecovery_AndAppliesStaminaDrainAndKnockback()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();
            var bus = new NoiseEventBus();
            var bruiserPos = SimVector3.Zero;
            var playerPos = new SimVector3(0f, 0f, 10f);
            var bruiser = new EnemyAgentState(401, cfg.Bruiser, bruiserPos);

            // Start charge windup when target is inside [5.5, 16.0]
            EnemyTickDecision windupStart = bruiser.Tick(0.1, 0.1, bruiserPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(windupStart.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserChargeWindup));
            Assert.That(windupStart.DesiredMoveSpeed, Is.EqualTo(0f));

            // Advance 0.75s -> transitions into BruiserCharging (4.8 m/s)
            double time = 0.1;
            EnemyTickDecision charging = default;
            for (int i = 0; i < 3; i++)
            {
                time += 0.25;
                charging = bruiser.Tick(0.25, time, bruiserPos, new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            }

            Assert.That(charging.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserCharging));
            Assert.That(charging.DesiredMoveSpeed, Is.EqualTo(4.8f).Within(0.001f));

            // Impact within 2.25m deals damage + arm stamina drain + knockback and queues Recovery
            time += 0.1;
            EnemyTickDecision impact = bruiser.Tick(0.1, time, new SimVector3(0f, 0f, 8.2f), new SimVector3(0f, 0f, 1f), playerPos, true, true, bus);
            Assert.That(impact.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(impact.ShouldAttackPlayer, Is.True);
            Assert.That(impact.AttackDamage, Is.EqualTo(30));
            Assert.That(impact.AttackCombatStaminaDrain, Is.EqualTo(32.0f).Within(0.001f));
            Assert.That(impact.AttackPlayerKnockbackMeters, Is.EqualTo(2.4f).Within(0.001f));
            Assert.That(impact.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserCharging));

            // Recovery holds Bruiser still for 1.5s
            time += 0.5;
            EnemyTickDecision recMid = bruiser.Tick(0.5, time, new SimVector3(0f, 0f, 8.2f), new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 18f), true, true, bus);
            Assert.That(recMid.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserChargeRecovery));
            Assert.That(recMid.DesiredMoveSpeed, Is.EqualTo(0f));

            time += 1.1;
            EnemyTickDecision afterRec = bruiser.Tick(1.1, time, new SimVector3(0f, 0f, 8.2f), new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 18f), true, true, bus);
            Assert.That(afterRec.SpecialPhase, Is.EqualTo(EnemySpecialPhase.None));
            Assert.That(afterRec.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(afterRec.DesiredMoveSpeed, Is.EqualTo(cfg.Bruiser.ChaseSpeed).Within(0.001f));

            // Charge miss timeout (2.0s) also transitions to Recovery
            var missBruiser = new EnemyAgentState(402, cfg.Bruiser, SimVector3.Zero);
            missBruiser.Tick(0.1, 0.1, SimVector3.Zero, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 12f), true, true, bus);
            missBruiser.Tick(0.8, 0.9, SimVector3.Zero, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 12f), true, false, bus);
            Assert.That(missBruiser.ActiveSpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserCharging));
            EnemyTickDecision missRec = missBruiser.Tick(2.1, 3.0, new SimVector3(0f, 0f, 5f), new SimVector3(0f, 0f, 1f), new SimVector3(10f, 0f, 12f), true, false, bus);
            Assert.That(missRec.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserChargeRecovery));
            Assert.That(missRec.DesiredMoveSpeed, Is.EqualTo(0f));
        }

        [Test]
        public void AmbientTraits_DormantSleeper_Feeder_AndDoorKnocker_BehaveDeterministically()
        {
            EnemiesConfig cfg = LoadEnemiesConfigFromJson();
            var bus = new NoiseEventBus();
            var pos = SimVector3.Zero;

            // DormantSleeper: 0.55x sight range (14 * 0.55 = 7.7m), stays resting at 10m
            var sleeper = new EnemyAgentState(501, cfg.Walker, pos);
            sleeper.ConfigureAmbientTrait(ZombieAmbientTrait.DormantSleeper);
            Assert.That(sleeper.IsAwakened, Is.False);
            EnemyTickDecision resting = sleeper.Tick(0.1, 0.1, pos, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 10f), true, true, bus);
            Assert.That(resting.SpecialPhase, Is.EqualTo(EnemySpecialPhase.DormantResting));
            Assert.That(resting.DesiredMoveSpeed, Is.EqualTo(0f));
            Assert.That(sleeper.IsAwakened, Is.False);

            // Proximity < 6.0m wakes sleeper permanently (even without LOS)
            sleeper.Tick(0.1, 0.2, pos, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 5.5f), true, false, bus);
            Assert.That(sleeper.IsAwakened, Is.True);
            Assert.That(sleeper.ActiveSpecialPhase, Is.Not.EqualTo(EnemySpecialPhase.DormantResting));

            // Herding pull also wakes a sleeper permanently
            var herdedSleeper = new EnemyAgentState(502, cfg.Walker, pos);
            herdedSleeper.ConfigureAmbientTrait(ZombieAmbientTrait.DormantSleeper);
            Assert.That(herdedSleeper.ReceiveHerdingPull(new SimVector3(0f, 0f, 12f)), Is.True);
            Assert.That(herdedSleeper.IsAwakened, Is.True);

            // Damage wakes a sleeper permanently
            var damagedSleeper = new EnemyAgentState(503, cfg.Walker, pos);
            damagedSleeper.ConfigureAmbientTrait(ZombieAmbientTrait.DormantSleeper);
            damagedSleeper.ApplyDamage(10, new SimVector3(0f, 0f, 15f));
            Assert.That(damagedSleeper.IsAwakened, Is.True);

            // Feeder: 0.60x sight range in IdlePatrol (14 * 0.60 = 8.4m)
            var feeder = new EnemyAgentState(504, cfg.Walker, pos);
            feeder.ConfigureAmbientTrait(ZombieAmbientTrait.Feeder);
            EnemyTickDecision feederBlind = feeder.Tick(0.1, 0.1, pos, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 10f), true, true, bus);
            Assert.That(feederBlind.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            EnemyTickDecision feederSees = feeder.Tick(0.1, 0.2, pos, new SimVector3(0f, 0f, 1f), new SimVector3(0f, 0f, 8.0f), true, true, bus);
            Assert.That(feederSees.State, Is.EqualTo(EnemyAiState.Chase));

            // DoorKnocker emits deterministic knocks ~every 8s during pauses
            var knocker = new EnemyAgentState(505, cfg.Walker, pos);
            knocker.ConfigureAmbientTrait(ZombieAmbientTrait.DoorKnocker);
            knocker.ConfigureRoaming(new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: 0f,
                minStepMeters: 1f,
                maxStepMeters: 1f,
                minPauseSeconds: 30f,
                maxPauseSeconds: 30f));

            int knockCount = 0;
            double time = 0.0;
            for (int i = 0; i < 40; i++)
            {
                time += 0.5;
                EnemyTickDecision kDec = knocker.Tick(0.5, time, pos, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
                Assert.That(kDec.IsRoamingPaused, Is.True);
                if (kDec.EmittedDoorKnockThisTick)
                {
                    knockCount++;
                }
            }

            Assert.That(knockCount, Is.EqualTo(2), "20s paused should trigger 2 deterministic DoorKnocker events (~8s cadence).");
        }

        [Test]
        public void PlayerCombatState_MoveSlowAndDrainCombatStamina_WorkAndResetCleanly()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var bus = new NoiseEventBus();

            // Clamp slow multiplier to [0.45, 1.0]
            combat.ApplyMoveSlow(1.8f, 0.2f);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.EqualTo(1.8f).Within(0.001f));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.EqualTo(0.45f).Within(0.001f));

            // Stronger slow & longer duration merge cleanly
            combat.ApplyMoveSlow(0.5f, 0.70f);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.EqualTo(1.8f).Within(0.001f));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.EqualTo(0.45f).Within(0.001f));

            combat.Tick(1.0, false, false, SimVector3.Zero, bus);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.EqualTo(0.45f).Within(0.001f));

            combat.Tick(0.9, false, false, SimVector3.Zero, bus);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.EqualTo(0f).Within(0.001f));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.EqualTo(1.0f).Within(0.001f));

            // Reset clears active slow
            combat.ApplyMoveSlow(2.0f, 0.58f);
            combat.ResetForRaid(true, true, 12);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.EqualTo(0f));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.EqualTo(1.0f));

            // DrainCombatStamina reduces arm stamina and enforces regen delay
            combat.DrainCombatStamina(32.0f);
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(68.0f).Within(0.001f));
            combat.Tick(0.4, false, false, SimVector3.Zero, bus);
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(68.0f).Within(0.001f), "Regen must wait for delay.");
            combat.Tick(0.5, false, false, SimVector3.Zero, bus);
            Assert.That(combat.CurrentCombatStamina, Is.GreaterThan(68.0f));

            // Over-drain clamps to 0
            combat.DrainCombatStamina(500.0f);
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(0f));

            // Legacy EnemyTickDecision constructors keep expected defaults
            var d6 = new EnemyTickDecision(EnemyAiState.Chase, SimVector3.Zero, 2.0f, false, 10, 0.2f);
            Assert.That(d6.SpecialPhase, Is.EqualTo(EnemySpecialPhase.None));
            Assert.That(d6.AttackMoveSlowMultiplier, Is.EqualTo(1.0f));
            Assert.That(d6.EmittedHowlerScreamThisTick, Is.False);
            Assert.That(d6.EmittedDoorKnockThisTick, Is.False);
        }
    }
}
