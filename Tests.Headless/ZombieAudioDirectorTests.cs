using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class ZombieAudioDirectorTests
    {
        private static readonly JsonSerializerOptions UnityJsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetZombieAudioConfigPath()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "Assets", "_Project", "Data", "zombie_audio.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = Path.GetDirectoryName(dir);
            }

            Assert.Fail("Could not locate Assets/_Project/Data/zombie_audio.json above " + TestContext.CurrentContext.TestDirectory);
            return string.Empty;
        }

        [Test]
        public void ZombieAudioJson_LoadsViaParseConfigJsonAndMatchesTargetDefaultsAndJsonUtilityDto()
        {
            string path = GetZombieAudioConfigPath();
            string json = File.ReadAllText(path);

            ZombieAudioConfig parsed = ZombieAudioDirector.ParseConfigJson(json);
            ZombieAudioConfig defaults = ZombieAudioConfig.Default();
            ZombieAudioConfigData dto = JsonSerializer.Deserialize<ZombieAudioConfigData>(json, UnityJsonOptions);
            Assert.That(dto, Is.Not.Null);
            ZombieAudioConfig fromDto = ZombieAudioConfig.FromData(dto);

            Assert.That(parsed.MaxConcurrentVocals, Is.EqualTo(4));
            Assert.That(parsed.MaxConcurrentFootsteps, Is.EqualTo(8));
            Assert.That(parsed.GlobalIdleStaggerSec, Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(parsed.GlobalChaseStaggerSec, Is.EqualTo(0.55f).Within(0.0001f));
            Assert.That(parsed.NightCooldownMultiplier, Is.EqualTo(0.85f).Within(0.0001f));

            Assert.That(parsed.IdleCooldownMinSec, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(parsed.IdleCooldownMaxSec, Is.EqualTo(16.0f).Within(0.0001f));
            Assert.That(parsed.ChaseCooldownMinSec, Is.EqualTo(3.5f).Within(0.0001f));
            Assert.That(parsed.ChaseCooldownMaxSec, Is.EqualTo(6.5f).Within(0.0001f));
            Assert.That(parsed.FeederCooldownMinSec, Is.EqualTo(3.0f).Within(0.0001f));
            Assert.That(parsed.FeederCooldownMaxSec, Is.EqualTo(5.5f).Within(0.0001f));
            Assert.That(parsed.AggroCooldownSec, Is.EqualTo(6.0f).Within(0.0001f));
            Assert.That(parsed.InvestigateCooldownSec, Is.EqualTo(5.0f).Within(0.0001f));
            Assert.That(parsed.PainCooldownSec, Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(parsed.DoorKnockCooldownSec, Is.EqualTo(3.8f).Within(0.0001f));

            Assert.That(parsed.LrLeftGain, Is.EqualTo(0.96f).Within(0.0001f));
            Assert.That(parsed.LrRightGain, Is.EqualTo(1.04f).Within(0.0001f));
            Assert.That(parsed.LrLeftPitch, Is.EqualTo(0.97f).Within(0.0001f));
            Assert.That(parsed.LrRightPitch, Is.EqualTo(1.02f).Within(0.0001f));

            // Cross-check ParseConfigJson == Default == FromData(strict case-sensitive DTO)
            Assert.That(parsed.MaxConcurrentVocals, Is.EqualTo(defaults.MaxConcurrentVocals));
            Assert.That(parsed.HowlerScreamVocalMaxDistance, Is.EqualTo(fromDto.HowlerScreamVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserRoarVocalMaxDistance, Is.EqualTo(fromDto.BruiserRoarVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserStompMaxDistance, Is.EqualTo(fromDto.BruiserStompMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserChargeRangeBonusMeters, Is.EqualTo(fromDto.BruiserChargeRangeBonusMeters).Within(0.0001f));
            Assert.That(parsed.OcclusionSingleWallCutoffHz, Is.EqualTo(1650f).Within(0.0001f));
            Assert.That(parsed.OcclusionSingleWallVolumeFactor, Is.EqualTo(0.58f).Within(0.0001f));
            Assert.That(parsed.OcclusionMultiWallCutoffHz, Is.EqualTo(950f).Within(0.0001f));
            Assert.That(parsed.OcclusionMultiWallVolumeFactor, Is.EqualTo(0.38f).Within(0.0001f));

            // Invalid JSON fails loudly
            Assert.Throws<FormatException>(() => ZombieAudioDirector.ParseConfigJson("{not-json"));
            Assert.Throws<FormatException>(() => ZombieAudioDirector.ParseConfigJson(""));

            // Null DTO falls back cleanly to defaults
            ZombieAudioConfig nullFallback = ZombieAudioConfig.FromData(null);
            Assert.That(nullFallback.MaxConcurrentVocals, Is.EqualTo(4));
            Assert.That(nullFallback.MaxConcurrentFootsteps, Is.EqualTo(8));
        }

        [Test]
        public void PriorityMapping_MatchesContractForEveryVocalKind()
        {
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.HowlerScream), Is.EqualTo(ZombieVocalPriority.Signature));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.BruiserRoar), Is.EqualTo(ZombieVocalPriority.Signature));

            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Aggro), Is.EqualTo(ZombieVocalPriority.Combat));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Attack), Is.EqualTo(ZombieVocalPriority.Combat));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Death), Is.EqualTo(ZombieVocalPriority.Combat));

            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Pain), Is.EqualTo(ZombieVocalPriority.Reaction));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.SleeperWake), Is.EqualTo(ZombieVocalPriority.Reaction));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.HowlerWindup), Is.EqualTo(ZombieVocalPriority.Reaction));

            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Chase), Is.EqualTo(ZombieVocalPriority.Chase));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Investigate), Is.EqualTo(ZombieVocalPriority.Chase));

            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Idle), Is.EqualTo(ZombieVocalPriority.Ambient));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.Feeder), Is.EqualTo(ZombieVocalPriority.Ambient));
            Assert.That(ZombieAudioDirector.GetVocalPriority(ZombieVocalKind.DoorKnock), Is.EqualTo(ZombieVocalPriority.Ambient));
        }

        [Test]
        public void VoiceAndFootstepCaps_NeverExceed4And8_Under18ZombieHorde()
        {
            var director = new ZombieAudioDirector();
            int allowedVocals = 0;
            int allowedSteps = 0;

            for (int i = 0; i < 18; i++)
            {
                VocalPlayDecision vocal = director.TryAcquireVocal(
                    entityId: 100 + i,
                    archetype: (EnemyArchetype)(i % 6),
                    kind: ZombieVocalKind.Aggro,
                    distanceMeters: 12.0f,
                    isNight: false,
                    nowSec: 1.0,
                    variantCount: 3,
                    estimatedDurationSec: 2.0f);

                if (vocal.Allowed)
                {
                    allowedVocals++;
                }

                Assert.That(director.ActiveVocalCount, Is.LessThanOrEqualTo(4));

                FootstepPlayDecision step = director.TryAcquireFootstep(
                    entityId: 100 + i,
                    profile: FootstepGaitProfile.WalkerShuffle,
                    distanceMeters: 10.0f,
                    isCharging: false,
                    isLeftFoot: (i % 2) == 0,
                    nowSec: 1.0,
                    variantCount: 4,
                    estimatedDurationSec: 0.5f);

                if (step.Allowed)
                {
                    allowedSteps++;
                }

                Assert.That(director.ActiveFootstepCount, Is.LessThanOrEqualTo(8));
            }

            Assert.That(allowedVocals, Is.EqualTo(4));
            Assert.That(director.ActiveVocalCount, Is.EqualTo(4));
            Assert.That(allowedSteps, Is.EqualTo(8));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(8));
        }

        [Test]
        public void VocalPriorityDisplacement_FollowsHierarchyAndCombatDistanceMargin()
        {
            var director = new ZombieAudioDirector();

            // Fill 4 slots with increasing priority tiers: Ambient, Chase, Reaction, Combat (at 20m)
            Assert.That(director.TryAcquireVocal(1, EnemyArchetype.Walker, ZombieVocalKind.Idle, 8f, false, 0.0, 4, 5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Walker, ZombieVocalKind.Chase, 9f, false, 0.0, 3, 5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(3, EnemyArchetype.Walker, ZombieVocalKind.Pain, 10f, false, 0.0, 3, 5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(4, EnemyArchetype.Walker, ZombieVocalKind.Attack, 20f, false, 0.0, 3, 5f).Allowed, Is.True);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(4));

            // Another Chase cannot displace Idle? Wait — Chase > Idle, so Chase displaces Idle (entity 1)!
            VocalPlayDecision chaseDisplace = director.TryAcquireVocal(5, EnemyArchetype.Runner, ZombieVocalKind.Investigate, 15f, false, 0.1, 2, 5f);
            Assert.That(chaseDisplace.Allowed, Is.True);
            Assert.That(chaseDisplace.DisplacedPrevious, Is.True);
            Assert.That(chaseDisplace.DisplacedEntityId, Is.EqualTo(1));
            Assert.That(director.ActiveVocalCount, Is.EqualTo(4));

            // Slots now hold: #2 Chase(9m), #5 Chase(15m), #3 Pain(10m), #4 Attack(20m)
            // Reaction (SleeperWake) displaces farthest Chase (#5 at 15m)
            VocalPlayDecision reactionDisplace = director.TryAcquireVocal(6, EnemyArchetype.Walker, ZombieVocalKind.SleeperWake, 12f, false, 0.2, 2, 5f);
            Assert.That(reactionDisplace.Allowed, Is.True);
            Assert.That(reactionDisplace.DisplacedPrevious, Is.True);
            Assert.That(reactionDisplace.DisplacedEntityId, Is.EqualTo(5));

            // Slots now hold: #2 Chase(9m), #6 SleeperWake(12m), #3 Pain(10m), #4 Attack(20m)
            // Same-priority Reaction must NOT displace Reaction even if much closer
            // (and cannot beat #2 Chase? Wait: Reaction > Chase so let's displace #2 Chase with Aggro first, then fill with 4 Combat)
            VocalPlayDecision deathDisplace = director.TryAcquireVocal(7, EnemyArchetype.Walker, ZombieVocalKind.Death, 18f, false, 0.3, 3, 5f);
            Assert.That(deathDisplace.Allowed, Is.True);
            Assert.That(deathDisplace.DisplacedEntityId, Is.EqualTo(2));

            // Displace Reaction #6 (12m) with Aggro #8 (16m)
            VocalPlayDecision aggroDisplace1 = director.TryAcquireVocal(8, EnemyArchetype.Riot, ZombieVocalKind.Aggro, 16f, false, 0.4, 2, 5f);
            Assert.That(aggroDisplace1.Allowed, Is.True);
            Assert.That(aggroDisplace1.DisplacedEntityId, Is.EqualTo(6));

            // Displace Reaction #3 (10m) with Attack #9 (14m)
            VocalPlayDecision aggroDisplace2 = director.TryAcquireVocal(9, EnemyArchetype.Walker, ZombieVocalKind.Attack, 14f, false, 0.5, 3, 5f);
            Assert.That(aggroDisplace2.Allowed, Is.True);
            Assert.That(aggroDisplace2.DisplacedEntityId, Is.EqualTo(3));

            // All 4 slots are now Combat: #4(20m), #7(18m), #8(16m), #9(14m)
            // Same-priority Combat at 18.5m (not strictly +2.0m closer than 20m) must be REJECTED
            VocalPlayDecision tooCloseMargin = director.TryAcquireVocal(10, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 18.5f, false, 0.6, 3, 5f);
            Assert.That(tooCloseMargin.Allowed, Is.False);
            Assert.That(tooCloseMargin.RejectReason, Is.EqualTo("voice_pool_full"));

            // Same-priority Combat at 17.5m (17.5 + 2.0 < 20.0) MUST displace #4 (farthest Combat)
            VocalPlayDecision closerCombat = director.TryAcquireVocal(11, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 17.5f, false, 0.6, 3, 5f);
            Assert.That(closerCombat.Allowed, Is.True);
            Assert.That(closerCombat.DisplacedPrevious, Is.True);
            Assert.That(closerCombat.DisplacedEntityId, Is.EqualTo(4));

            // Signature (HowlerScream) displaces farthest Combat (#7 at 18m) even from 80m away
            VocalPlayDecision scream = director.TryAcquireVocal(12, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, 80f, false, 0.7, 2, 5f);
            Assert.That(scream.Allowed, Is.True);
            Assert.That(scream.DisplacedPrevious, Is.True);
            Assert.That(scream.DisplacedEntityId, Is.EqualTo(7));

            // Signature (BruiserRoar) also displaces Combat (#11 at 17.5m)
            VocalPlayDecision roar = director.TryAcquireVocal(13, EnemyArchetype.Bruiser, ZombieVocalKind.BruiserRoar, 50f, false, 0.8, 2, 5f);
            Assert.That(roar.Allowed, Is.True);
            Assert.That(roar.DisplacedPrevious, Is.True);
            Assert.That(roar.DisplacedEntityId, Is.EqualTo(11));

            // Lower-priority Idle cannot displace Combat/Signature (at t=2.0s global idle stagger 1.8s elapsed, 5s slots still active)
            VocalPlayDecision idleBlocked = director.TryAcquireVocal(14, EnemyArchetype.Walker, ZombieVocalKind.Idle, 2f, false, 2.0, 4, 2f);
            Assert.That(idleBlocked.Allowed, Is.False);
            Assert.That(idleBlocked.RejectReason, Is.EqualTo("voice_pool_full"));

            // Same-priority Ambient cannot displace Ambient even if closer
            director.Reset();
            Assert.That(director.TryAcquireVocal(21, EnemyArchetype.Walker, ZombieVocalKind.Idle, 18f, false, 0.0, 4, 10f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(22, EnemyArchetype.Walker, ZombieVocalKind.Feeder, 18f, false, 2.0, 3, 10f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(23, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, 18f, false, 4.0, 3, 10f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(24, EnemyArchetype.Walker, ZombieVocalKind.Idle, 18f, false, 6.0, 4, 10f).Allowed, Is.True);
            VocalPlayDecision ambientSame = director.TryAcquireVocal(25, EnemyArchetype.Walker, ZombieVocalKind.Idle, 2f, false, 8.0, 4, 2f);
            Assert.That(ambientSame.Allowed, Is.False);
            Assert.That(ambientSame.RejectReason, Is.EqualTo("voice_pool_full"));
            Assert.That(director.ActiveVocalCount, Is.EqualTo(4));
        }

        [Test]
        public void Footsteps_DisplaceFarthestWhenFull_AndRejectFartherOrEqualSteps()
        {
            var director = new ZombieAudioDirector();

            // Fill 8 slots at distances 10..17m (entities 1..8)
            for (int i = 0; i < 8; i++)
            {
                FootstepPlayDecision d = director.TryAcquireFootstep(
                    entityId: 1 + i,
                    profile: FootstepGaitProfile.WalkerShuffle,
                    distanceMeters: 10f + i,
                    isCharging: false,
                    isLeftFoot: (i % 2) == 0,
                    nowSec: 1.0,
                    variantCount: 4,
                    estimatedDurationSec: 0.5f);
                Assert.That(d.Allowed, Is.True);
                Assert.That(d.DisplacedPrevious, Is.False);
            }

            // Equal distance (17m) is rejected
            FootstepPlayDecision equalDist = director.TryAcquireFootstep(99, FootstepGaitProfile.WalkerShuffle, 17f, false, true, 1.0, 4, 0.5f);
            Assert.That(equalDist.Allowed, Is.False);
            Assert.That(equalDist.RejectReason, Is.EqualTo("footstep_pool_full"));

            // Strictly closer step (3m) displaces farthest (entity 8 at 17m)
            FootstepPlayDecision closer = director.TryAcquireFootstep(100, FootstepGaitProfile.RunnerSprint, 3f, false, false, 1.0, 4, 0.5f);
            Assert.That(closer.Allowed, Is.True);
            Assert.That(closer.DisplacedPrevious, Is.True);
            Assert.That(closer.DisplacedEntityId, Is.EqualTo(8));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(8));

            // Next strictly closer step (2m) displaces entity 7 (at 16m)
            FootstepPlayDecision closer2 = director.TryAcquireFootstep(101, FootstepGaitProfile.PlayerWalk, 2f, false, true, 1.0, 4, 0.5f);
            Assert.That(closer2.Allowed, Is.True);
            Assert.That(closer2.DisplacedPrevious, Is.True);
            Assert.That(closer2.DisplacedEntityId, Is.EqualTo(7));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(8));
        }

        [Test]
        public void GlobalStagger_IdleAndChaseEnforced_AndNotBlockedByHighPriorityVocals()
        {
            var director = new ZombieAudioDirector();

            // Signature and Combat vocals must NOT block Idle or Chase stagger
            Assert.That(director.TryAcquireVocal(1, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, 20f, false, 10.0, 2, 0.5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Bruiser, ZombieVocalKind.BruiserRoar, 20f, false, 10.0, 2, 0.5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(3, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 10f, false, 10.0, 3, 0.5f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(4, EnemyArchetype.Walker, ZombieVocalKind.Attack, 10f, false, 10.0, 3, 0.5f).Allowed, Is.True);
            // Advance past durations so slots free up immediately
            Assert.That(director.TryAcquireVocal(5, EnemyArchetype.Walker, ZombieVocalKind.Death, 10f, false, 10.6, 3, 0.2f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(6, EnemyArchetype.Walker, ZombieVocalKind.Idle, 10f, false, 10.6, 4, 0.2f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(7, EnemyArchetype.Walker, ZombieVocalKind.Chase, 10f, false, 10.6, 3, 0.2f).Allowed, Is.True);

            // Global Chase stagger (0.55s) - check monotonically before advancing past 12s
            Assert.That(director.TryAcquireVocal(9, EnemyArchetype.Runner, ZombieVocalKind.Chase, 10f, false, 11.10, 3, 0.2f).RejectReason, Is.EqualTo("global_chase_stagger"));
            Assert.That(director.TryAcquireVocal(9, EnemyArchetype.Runner, ZombieVocalKind.Chase, 10f, false, 11.15, 3, 0.2f).Allowed, Is.True);

            // Global Idle stagger (1.8s) blocks Idle, Feeder, DoorKnock
            Assert.That(director.TryAcquireVocal(8, EnemyArchetype.Walker, ZombieVocalKind.Idle, 10f, false, 12.3, 4, 0.2f).RejectReason, Is.EqualTo("global_idle_stagger"));
            Assert.That(director.TryAcquireVocal(8, EnemyArchetype.Walker, ZombieVocalKind.Feeder, 10f, false, 12.3, 3, 0.2f).RejectReason, Is.EqualTo("global_idle_stagger"));
            Assert.That(director.TryAcquireVocal(8, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, 10f, false, 12.3, 3, 0.2f).RejectReason, Is.EqualTo("global_idle_stagger"));
            Assert.That(director.TryAcquireVocal(8, EnemyArchetype.Walker, ZombieVocalKind.Idle, 10f, false, 12.4, 4, 0.2f).Allowed, Is.True);
        }

        [Test]
        public void EntityCooldowns_AreDeterministicJitteredAndRespectConfiguredRanges()
        {
            // Verify Idle (8..16), Chase (3.5..6.5), Feeder (3..5.5), Aggro (6.0), Investigate (5.0), Pain (0.65), DoorKnock (3.8)
            var d1 = new ZombieAudioDirector();
            var d2 = new ZombieAudioDirector();

            // Check determinism and bounds across 12 distinct entities for Idle
            bool sawSpread = false;
            double firstBoundary = -1.0;
            for (int e = 1; e <= 12; e++)
            {
                double t0 = e * 100.0;
                Assert.That(d1.TryAcquireVocal(e, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, t0, 4, 0.2f).Allowed, Is.True);
                Assert.That(d2.TryAcquireVocal(e, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, t0, 4, 0.2f).Allowed, Is.True);

                // Must reject at < 8.0s and allow at >= 16.0s
                Assert.That(d1.TryAcquireVocal(e, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, t0 + 7.99, 4, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
                double boundary = FindCooldownBoundary(e, ZombieVocalKind.Idle, false, t0, 7.99, 16.01);
                double boundary2 = FindCooldownBoundary(e, ZombieVocalKind.Idle, false, t0, 7.99, 16.01);
                Assert.That(boundary, Is.InRange(8.0, 16.0));
                Assert.That(boundary, Is.EqualTo(boundary2).Within(0.001));

                if (firstBoundary < 0.0) firstBoundary = boundary;
                else if (Math.Abs(boundary - firstBoundary) > 0.25) sawSpread = true;
            }
            Assert.That(sawSpread, Is.True, "Expected deterministic jitter across entities for Idle cooldown.");

            // Chase (3.5..6.5) & Feeder (3.0..5.5)
            d1.Reset();
            Assert.That(d1.TryAcquireVocal(50, EnemyArchetype.Walker, ZombieVocalKind.Chase, 5f, false, 0.0, 3, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(50, EnemyArchetype.Walker, ZombieVocalKind.Chase, 5f, false, 3.49, 3, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(50, EnemyArchetype.Walker, ZombieVocalKind.Chase, 5f, false, 6.50, 3, 0.2f).Allowed, Is.True);

            d1.Reset();
            Assert.That(d1.TryAcquireVocal(51, EnemyArchetype.Walker, ZombieVocalKind.Feeder, 5f, false, 0.0, 3, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(51, EnemyArchetype.Walker, ZombieVocalKind.Feeder, 5f, false, 2.99, 3, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(51, EnemyArchetype.Walker, ZombieVocalKind.Feeder, 5f, false, 5.50, 3, 0.2f).Allowed, Is.True);

            // Fixed cooldowns: Aggro 6.0, Investigate 5.0, Pain 0.65, DoorKnock 3.8
            d1.Reset();
            Assert.That(d1.TryAcquireVocal(60, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 0.0, 3, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(60, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 5.99, 3, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(60, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 6.00, 3, 0.2f).Allowed, Is.True);

            Assert.That(d1.TryAcquireVocal(61, EnemyArchetype.Walker, ZombieVocalKind.Investigate, 5f, false, 0.0, 2, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(61, EnemyArchetype.Walker, ZombieVocalKind.Investigate, 5f, false, 4.99, 2, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(61, EnemyArchetype.Walker, ZombieVocalKind.Investigate, 5f, false, 5.00, 2, 0.2f).Allowed, Is.True);

            Assert.That(d1.TryAcquireVocal(62, EnemyArchetype.Walker, ZombieVocalKind.Pain, 5f, false, 0.0, 3, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(62, EnemyArchetype.Walker, ZombieVocalKind.Pain, 5f, false, 0.64, 3, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(62, EnemyArchetype.Walker, ZombieVocalKind.Pain, 5f, false, 0.65, 3, 0.2f).Allowed, Is.True);

            Assert.That(d1.TryAcquireVocal(63, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, 5f, false, 0.0, 3, 0.2f).Allowed, Is.True);
            Assert.That(d1.TryAcquireVocal(63, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, 5f, false, 3.79, 3, 0.2f).RejectReason, Is.EqualTo("entity_cooldown"));
            Assert.That(d1.TryAcquireVocal(63, EnemyArchetype.Walker, ZombieVocalKind.DoorKnock, 5f, false, 3.80, 3, 0.2f).Allowed, Is.True);
        }

        [Test]
        public void NightScaling_ReducesIdleStaggerAndIdleCooldownBy15Percent()
        {
            // Global stagger: day 1.8s, night 1.53s
            var director = new ZombieAudioDirector();
            Assert.That(director.TryAcquireVocal(1, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, true, 0.0, 4, 0.2f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, true, 1.52, 4, 0.2f).RejectReason, Is.EqualTo("global_idle_stagger"));
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, true, 1.53, 4, 0.2f).Allowed, Is.True);

            // Day rejects at 1.79s
            director.Reset();
            Assert.That(director.TryAcquireVocal(1, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, 0.0, 4, 0.2f).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, 1.79, 4, 0.2f).RejectReason, Is.EqualTo("global_idle_stagger"));
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, 1.80, 4, 0.2f).Allowed, Is.True);

            // Per-entity Idle cooldown: night boundary == 0.85 * day boundary
            double dayCd = FindCooldownBoundary(77, ZombieVocalKind.Idle, false, 0.0, 7.9, 16.1);
            double nightCd = FindCooldownBoundary(77, ZombieVocalKind.Idle, true, 0.0, 6.7, 13.7);
            Assert.That(nightCd, Is.EqualTo(dayCd * 0.85).Within(0.01));
        }

        [Test]
        public void MaxDistancesAndInvalidDistances_MatchSpecAcrossAllArchetypesAndCharge()
        {
            var director = new ZombieAudioDirector();

            // Footsteps
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.PlayerWalk), Is.EqualTo(14f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.PlayerSprint), Is.EqualTo(22f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.PlayerCrouch), Is.EqualTo(7f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.WalkerShuffle), Is.EqualTo(17f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.CrawlerScrape), Is.EqualTo(16f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.HowlerLight), Is.EqualTo(18f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.RunnerSprint), Is.EqualTo(24f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.RiotBoot), Is.EqualTo(24f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.RaiderBoot), Is.EqualTo(24f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.BruiserStomp, isCharging: false), Is.EqualTo(32f).Within(0.001f));
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.BruiserStomp, isCharging: true), Is.EqualTo(38f).Within(0.001f));
            // Charge bonus applies only to BruiserStomp
            Assert.That(director.GetFootstepMaxDistance(FootstepGaitProfile.RunnerSprint, isCharging: true), Is.EqualTo(24f).Within(0.001f));

            // Vocals
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Idle), Is.EqualTo(20f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Feeder), Is.EqualTo(20f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.DoorKnock), Is.EqualTo(26f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Investigate), Is.EqualTo(26f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Pain), Is.EqualTo(26f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Death), Is.EqualTo(26f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.SleeperWake), Is.EqualTo(30f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.HowlerWindup), Is.EqualTo(32f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Aggro), Is.EqualTo(35f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Chase), Is.EqualTo(35f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.Attack), Is.EqualTo(35f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.BruiserRoar), Is.EqualTo(52f).Within(0.001f));
            Assert.That(director.GetVocalMaxDistance(ZombieVocalKind.HowlerScream), Is.EqualTo(85f).Within(0.001f));

            // Distance & NaN/Inf enforcement
            Assert.That(director.TryAcquireVocal(1, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, 85.0f, false, 0.0, 2).Allowed, Is.True);
            Assert.That(director.TryAcquireVocal(2, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, 85.1f, false, 0.0, 2).Allowed, Is.False);
            Assert.That(director.TryAcquireVocal(3, EnemyArchetype.Walker, ZombieVocalKind.Aggro, float.NaN, false, 0.0, 3).Allowed, Is.False);
            Assert.That(director.TryAcquireVocal(4, EnemyArchetype.Walker, ZombieVocalKind.Aggro, float.PositiveInfinity, false, 0.0, 3).Allowed, Is.False);
            Assert.That(director.TryAcquireVocal(5, EnemyArchetype.Walker, ZombieVocalKind.Aggro, -1.0f, false, 0.0, 3).Allowed, Is.False);

            Assert.That(director.TryAcquireFootstep(10, FootstepGaitProfile.BruiserStomp, 37.9f, true, true, 0.0, 4).Allowed, Is.True);
            Assert.That(director.TryAcquireFootstep(11, FootstepGaitProfile.BruiserStomp, 33.0f, false, true, 0.0, 4).Allowed, Is.False);
            Assert.That(director.TryAcquireFootstep(12, FootstepGaitProfile.PlayerWalk, float.NaN, false, true, 0.0, 4).Allowed, Is.False);
            Assert.That(director.TryAcquireFootstep(13, FootstepGaitProfile.PlayerWalk, float.NegativeInfinity, false, false, 0.0, 4).Allowed, Is.False);
        }

        [Test]
        public void OcclusionAttenuation_ClampsNegativeAndMatchesWallCurve()
        {
            var director = new ZombieAudioDirector();

            AssertAttenuation(director.ComputeOcclusionAttenuation(-1), 22000f, 1.0f);
            AssertAttenuation(director.ComputeOcclusionAttenuation(0), 22000f, 1.0f);
            AssertAttenuation(director.ComputeOcclusionAttenuation(1), 1650f, 0.58f);
            AssertAttenuation(director.ComputeOcclusionAttenuation(2), 950f, 0.38f);
            AssertAttenuation(director.ComputeOcclusionAttenuation(5), 950f, 0.38f);
        }

        [Test]
        public void AntiRepeatVariants_LrMicroVariation_AndArchetypeBasePitchRanges()
        {
            var director = new ZombieAudioDirector();

            // 50 draws across variant counts 2, 3, 4 -> zero back-to-back repeats
            foreach (int count in new[] { 2, 3, 4 })
            {
                int prev = -1;
                int streamKey = 900 + count;
                for (int i = 0; i < 50; i++)
                {
                    int next = director.PickNextVariant(streamKey, count);
                    Assert.That(next, Is.InRange(0, count - 1));
                    if (prev >= 0)
                    {
                        Assert.That(next, Is.Not.EqualTo(prev), $"Back-to-back repeat at draw {i} for count {count}");
                    }

                    prev = next;
                }
            }

            Assert.That(director.PickNextVariant(123, 1), Is.EqualTo(0));
            Assert.That(director.PickNextVariant(123, 0), Is.EqualTo(-1));

            // L/R footstep micro-variation
            FootstepPlayDecision left = director.TryAcquireFootstep(1, FootstepGaitProfile.PlayerWalk, 2f, false, true, 0.0, 4);
            FootstepPlayDecision right = director.TryAcquireFootstep(1, FootstepGaitProfile.PlayerWalk, 2f, false, false, 0.4, 4);
            Assert.That(left.Allowed, Is.True);
            Assert.That(left.IsLeftFoot, Is.True);
            Assert.That(left.Gain, Is.EqualTo(0.96f).Within(0.0001f));
            Assert.That(left.Pitch, Is.EqualTo(0.97f).Within(0.0001f));
            Assert.That(right.Allowed, Is.True);
            Assert.That(right.IsLeftFoot, Is.False);
            Assert.That(right.Gain, Is.EqualTo(1.04f).Within(0.0001f));
            Assert.That(right.Pitch, Is.EqualTo(1.02f).Within(0.0001f));

            // Deterministic per-entity archetype pitch ranges
            for (int e = 1; e <= 30; e++)
            {
                float walker = director.GetArchetypeBasePitch(e, EnemyArchetype.Walker);
                float runner = director.GetArchetypeBasePitch(e, EnemyArchetype.Runner);
                float howler = director.GetArchetypeBasePitch(e, EnemyArchetype.Howler);
                float riot = director.GetArchetypeBasePitch(e, EnemyArchetype.Riot);
                float crawler = director.GetArchetypeBasePitch(e, EnemyArchetype.Crawler);
                float bruiser = director.GetArchetypeBasePitch(e, EnemyArchetype.Bruiser);

                Assert.That(walker, Is.InRange(0.90f, 1.10f));
                Assert.That(runner, Is.InRange(1.04f, 1.14f));
                Assert.That(howler, Is.InRange(1.02f, 1.12f));
                Assert.That(riot, Is.InRange(0.94f, 1.02f));
                Assert.That(crawler, Is.InRange(0.86f, 0.96f));
                Assert.That(bruiser, Is.InRange(0.72f, 0.82f));

                Assert.That(bruiser, Is.LessThan(runner));
                Assert.That(bruiser, Is.LessThan(howler));
                Assert.That(walker, Is.EqualTo(director.GetArchetypeBasePitch(e, EnemyArchetype.Walker)));
            }
        }

        [Test]
        public void ReleaseSlots_NotifyEntityRemoved_AndReset_KeepCountsAndCooldownsClean()
        {
            var director = new ZombieAudioDirector();

            VocalPlayDecision v1 = director.TryAcquireVocal(10, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 0.0, 3, 5f);
            VocalPlayDecision v2 = director.TryAcquireVocal(11, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 0.0, 3, 5f);
            FootstepPlayDecision f1 = director.TryAcquireFootstep(10, FootstepGaitProfile.WalkerShuffle, 5f, false, true, 0.0, 4, 5f);
            FootstepPlayDecision f2 = director.TryAcquireFootstep(11, FootstepGaitProfile.WalkerShuffle, 5f, false, false, 0.0, 4, 5f);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(2));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(2));

            // Out-of-bounds release is a safe no-op
            director.ReleaseVocalSlot(-1);
            director.ReleaseVocalSlot(99);
            director.ReleaseFootstepSlot(-1);
            director.ReleaseFootstepSlot(99);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(2));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(2));

            // Double release decrements only once
            director.ReleaseVocalSlot(v2.VoiceSlot);
            director.ReleaseVocalSlot(v2.VoiceSlot);
            director.ReleaseFootstepSlot(f2.VoiceSlot);
            director.ReleaseFootstepSlot(f2.VoiceSlot);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(1));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(1));

            // NotifyEntityRemoved frees entity 10's slots AND clears its Aggro cooldown
            director.NotifyEntityRemoved(10);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(0));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(0));
            Assert.That(director.TryAcquireVocal(10, EnemyArchetype.Walker, ZombieVocalKind.Aggro, 5f, false, 0.5, 3, 5f).Allowed, Is.True);

            // Reset clears active slots, global stagger, and entity cooldowns
            Assert.That(director.TryAcquireVocal(20, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, 1.0, 4, 5f).Allowed, Is.True);
            Assert.That(director.TryAcquireFootstep(20, FootstepGaitProfile.PlayerWalk, 2f, false, true, 1.0, 4, 5f).Allowed, Is.True);
            Assert.That(director.ActiveVocalCount, Is.GreaterThan(0));
            Assert.That(director.ActiveFootstepCount, Is.GreaterThan(0));

            director.Reset();
            Assert.That(director.ActiveVocalCount, Is.EqualTo(0));
            Assert.That(director.ActiveFootstepCount, Is.EqualTo(0));
            Assert.That(director.TryAcquireVocal(20, EnemyArchetype.Walker, ZombieVocalKind.Idle, 5f, false, 1.0, 4, 5f).Allowed, Is.True);
        }

        private static void AssertAttenuation(OcclusionAttenuation att, float expectedCutoffHz, float expectedVolume)
        {
            Assert.That(att.CutoffHz, Is.EqualTo(expectedCutoffHz).Within(0.01f));
            Assert.That(att.VolumeFactor, Is.EqualTo(expectedVolume).Within(0.0001f));
        }

        private static double FindCooldownBoundary(
            int entityId,
            ZombieVocalKind kind,
            bool isNight,
            double t0,
            double lo,
            double hi)
        {
            double left = lo;
            double right = hi;
            for (int iter = 0; iter < 20; iter++)
            {
                double mid = (left + right) * 0.5;
                var probeDirector = new ZombieAudioDirector();
                Assert.That(probeDirector.TryAcquireVocal(entityId, EnemyArchetype.Walker, kind, 5f, isNight, t0, 4, 0.01f).Allowed, Is.True);
                VocalPlayDecision probe = probeDirector.TryAcquireVocal(entityId, EnemyArchetype.Walker, kind, 5f, isNight, t0 + mid, 4, 0.01f);
                if (probe.Allowed)
                {
                    right = mid;
                }
                else
                {
                    Assert.That(probe.RejectReason, Is.EqualTo("entity_cooldown"));
                    left = mid;
                }
            }

            return (left + right) * 0.5;
        }
    }
}
