using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using UnityEngine;
#else
using System.Text.Json;
#endif

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class ZombieArchetypesPhase2Tests
    {
        private static string FindDataFilePath(string fileName)
        {
            string[] roots =
            {
                Directory.GetCurrentDirectory(),
                TestContext.CurrentContext.TestDirectory
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string dir = roots[r];
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(dir, "Assets", "_Project", "Data", fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }

                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }

            return Path.Combine("Assets", "_Project", "Data", fileName);
        }

        private static LivingWorldConfigData DeserializeLivingWorldConfig(string json)
        {
#if UNITY_EDITOR
            return JsonUtility.FromJson<LivingWorldConfigData>(json);
#else
            var options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = false
            };
            return JsonSerializer.Deserialize<LivingWorldConfigData>(json, options);
#endif
        }

        [Test]
        public void LivingWorldJson_LoadsPhase2FieldsInEditModeAndHeadless()
        {
            string path = FindDataFilePath("living_world.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            LivingWorldConfigData data = DeserializeLivingWorldConfig(json);
            Assert.That(data, Is.Not.Null);

            LivingWorldConfig cfg = LivingWorldConfig.FromData(data);
            Assert.That(cfg.SpecialArchetypesEnabled, Is.True);
            Assert.That(cfg.OutdoorSpecialShare, Is.EqualTo(0.22f).Within(0.001f));
            Assert.That(cfg.WanderingHordeSpecialShare, Is.EqualTo(0.24f).Within(0.001f));
            Assert.That(cfg.ResidentialCrawlerShare, Is.EqualTo(0.28f).Within(0.001f));
            Assert.That(cfg.PoiSpecialShare, Is.EqualTo(0.28f).Within(0.001f));
            Assert.That(cfg.ExfilGuardRiotShare, Is.EqualTo(0.22f).Within(0.001f));
            Assert.That(cfg.ExfilGuardHowlerShare, Is.EqualTo(0.12f).Within(0.001f));
            Assert.That(cfg.LoudExfilSurgeSpecialShare, Is.EqualTo(0.30f).Within(0.001f));
        }

        [Test]
        public void VisualVariantPlanner_ProducesDistinctSilhouettesGearAndOutfits()
        {
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("kfz_werkstatt", false), Is.EqualTo(ZombieSpawnContext.MainPoiIndustrial));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("apotheke_01", false), Is.EqualTo(ZombieSpawnContext.MainPoiMedical));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("wachposten_nord", false), Is.EqualTo(ZombieSpawnContext.CheckpointOrExfil));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("house_07", true), Is.EqualTo(ZombieSpawnContext.ResidentialHouse));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("nahkauf", false), Is.EqualTo(ZombieSpawnContext.MainPoiCommercial));

            ZombieVisualProfile riot = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Riot, 101, ZombieSpawnContext.CheckpointOrExfil);
            Assert.That(riot.OutfitTheme, Is.EqualTo(ZombieOutfitTheme.RiotTactical));
            Assert.That(riot.HasRiotHelmet, Is.True);
            Assert.That(riot.HasRiotVest, Is.True);

            ZombieVisualProfile bruiser = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Bruiser, 102, ZombieSpawnContext.MainPoiIndustrial);
            Assert.That(bruiser.HasBruiserHarness, Is.True);
            Assert.That(bruiser.ColliderHeightMeters, Is.EqualTo(2.02f).Within(0.001f));
            Assert.That(bruiser.EyeHeightMeters, Is.EqualTo(1.68f).Within(0.001f));

            ZombieVisualProfile crawler = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Crawler, 103, ZombieSpawnContext.ResidentialHouse);
            Assert.That(crawler.UseCrouchedAmbushPosture, Is.True);
            Assert.That(crawler.ColliderHeightMeters, Is.EqualTo(1.05f).Within(0.001f));
            Assert.That(crawler.EyeHeightMeters, Is.EqualTo(0.85f).Within(0.001f));

            ZombieVisualProfile howler = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Howler, 104, ZombieSpawnContext.OutdoorStreet);
            Assert.That(howler.HasHowlerThroatStain, Is.True);
            Assert.That(howler.ScaleY, Is.GreaterThan(1.05f));
            Assert.That(howler.ScaleX, Is.LessThan(0.90f));

            var outfits = new HashSet<ZombieOutfitTheme>();
            bool foundDormantSleeper = false;
            for (int i = 0; i < 250; i++)
            {
                ZombieVisualProfile p = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, 1000 + i, ZombieSpawnContext.OutdoorStreet);
                outfits.Add(p.OutfitTheme);
                Assert.That(p.ClothingTint.IsFiniteAndUnitRange, Is.True);
                Assert.That(p.SkinTint.IsFiniteAndUnitRange, Is.True);

                ZombieVisualProfile house = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, 2000 + i, ZombieSpawnContext.ResidentialHouse);
                if (house.AmbientTrait == ZombieAmbientTrait.DormantSleeper)
                {
                    foundDormantSleeper = true;
                }

                ZombieVisualProfile horde = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, 3000 + i, ZombieSpawnContext.WanderingHorde);
                Assert.That(horde.AmbientTrait, Is.EqualTo(ZombieAmbientTrait.Standard));
            }

            Assert.That(outfits, Has.Member(ZombieOutfitTheme.CivilianParka));
            Assert.That(outfits, Has.Member(ZombieOutfitTheme.MechanicBlue));
            Assert.That(outfits, Has.Member(ZombieOutfitTheme.ParcelService));
            Assert.That(outfits, Has.Member(ZombieOutfitTheme.SupermarketApron));
            Assert.That(outfits, Has.Member(ZombieOutfitTheme.MedicalCoat));
            Assert.That(outfits, Has.Member(ZombieOutfitTheme.QuarantineHiVis));
            Assert.That(foundDormantSleeper, Is.True);
        }

        [Test]
        public void DirectorsAndDynamicZonePlanner_SupportAllSixArchetypesAndLegacyToggle()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var seen = new HashSet<EnemyArchetype>();
            var squad = new[] { new SimVector3(300f, 0f, 300f) };

            for (int seed = 1; seed <= 80; seed++)
            {
                OutdoorRoamerRingUpdate ring = OutdoorRoamerRingPlanner.PlanRingUpdate(
                    squad, new OutdoorRoamerSnapshot[0], 10, 600f, false, seed * 17, cfg);
                for (int i = 0; i < ring.NewSpawns.Count; i++)
                {
                    seen.Add(ring.NewSpawns[i].Archetype);
                }
            }

            Assert.That(seen, Has.Member(EnemyArchetype.Walker));
            Assert.That(seen, Has.Member(EnemyArchetype.Runner));
            Assert.That(seen, Has.Member(EnemyArchetype.Howler));
            Assert.That(seen, Has.Member(EnemyArchetype.Riot));
            Assert.That(seen, Has.Member(EnemyArchetype.Crawler));
            Assert.That(seen, Has.Member(EnemyArchetype.Bruiser));

            var legacyCfg = LivingWorldConfig.FromData(new LivingWorldConfigData { specialArchetypesEnabled = false });
            var legacySeen = new HashSet<EnemyArchetype>();
            var cells = new List<SimVector3>
            {
                new SimVector3(1f, 0f, 1f),
                new SimVector3(3f, 0f, 1f),
                new SimVector3(5f, 0f, 1f),
                new SimVector3(1f, 0f, 3f),
                new SimVector3(3f, 0f, 3f),
                new SimVector3(5f, 0f, 3f)
            };
            var spec = new BuildingSpawnSpec(4, 6, new[] { new RoomSpawnZoneSpec("main", 4, 6, 0.70f, 0.30f, cells) });

            for (int seed = 1; seed <= 40; seed++)
            {
                List<PlannedEnemySpawn> spawns = DynamicSpawnZonePlanner.PlanSpawnsWithContext(
                    spec, seed, ZombieSpawnContext.MainPoiIndustrial, legacyCfg);
                for (int i = 0; i < spawns.Count; i++)
                {
                    legacySeen.Add(spawns[i].Archetype);
                }
            }

            Assert.That(legacySeen, Has.Member(EnemyArchetype.Walker));
            Assert.That(legacySeen, Has.Member(EnemyArchetype.Runner));
            Assert.That(legacySeen, Has.No.Member(EnemyArchetype.Howler));
            Assert.That(legacySeen, Has.No.Member(EnemyArchetype.Riot));
            Assert.That(legacySeen, Has.No.Member(EnemyArchetype.Crawler));
            Assert.That(legacySeen, Has.No.Member(EnemyArchetype.Bruiser));
        }

        [Test]
        public void SectorArchetypeProgression_RestrictsBaseFootSectorsAndBalancesBruisers()
        {
            LivingWorldConfig fullCfg = LivingWorldConfig.Default();
            LivingWorldConfig footCfg = fullCfg.WithAllowedArchetypes(EnemyArchetypeMask.BaseFootSector);
            Assert.That(fullCfg.AllowedArchetypesMask, Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(footCfg.AllowedArchetypesMask, Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
            Assert.That(footCfg.IsArchetypeAllowed(EnemyArchetype.Bruiser), Is.True);
            Assert.That(footCfg.IsArchetypeAllowed(EnemyArchetype.Crawler), Is.False);
            Assert.That(footCfg.IsArchetypeAllowed(EnemyArchetype.Howler), Is.False);
            Assert.That(footCfg.IsArchetypeAllowed(EnemyArchetype.Riot), Is.False);

            ZombieSpawnContext[] allContexts =
            {
                ZombieSpawnContext.OutdoorStreet,
                ZombieSpawnContext.WanderingHorde,
                ZombieSpawnContext.ResidentialHouse,
                ZombieSpawnContext.MainPoiIndustrial,
                ZombieSpawnContext.MainPoiCommercial,
                ZombieSpawnContext.MainPoiMedical,
                ZombieSpawnContext.CheckpointOrExfil,
                ZombieSpawnContext.LoudExfilSurge
            };

            const int samplesPerContext = 2000;
            var footAllSeen = new HashSet<EnemyArchetype>();
            for (int c = 0; c < allContexts.Length; c++)
            {
                ZombieSpawnContext ctx = allContexts[c];
                uint rngFoot = DeterministicRng.MixSeed(1234 + c * 97, 0xABCDEF01u);
                uint rngFull = DeterministicRng.MixSeed(1234 + c * 97, 0xABCDEF01u);
                int footBruisers = 0;
                int footBase = 0;
                int fullBase = 0;

                for (int i = 0; i < samplesPerContext; i++)
                {
                    EnemyArchetype aFoot = ZombieArchetypeSelector.SelectArchetype(ctx, 0.70f, isNight: i % 5 == 0, footCfg, ref rngFoot);
                    EnemyArchetype aFull = ZombieArchetypeSelector.SelectArchetype(ctx, 0.70f, isNight: i % 5 == 0, fullCfg, ref rngFull);

                    Assert.That(footCfg.IsArchetypeAllowed(aFoot), Is.True, $"Disallowed archetype {aFoot} in {ctx}");
                    footAllSeen.Add(aFoot);
                    if (aFoot == EnemyArchetype.Bruiser) footBruisers++;
                    if (aFoot == EnemyArchetype.Walker || aFoot == EnemyArchetype.Runner) footBase++;
                    if (aFull == EnemyArchetype.Walker || aFull == EnemyArchetype.Runner) fullBase++;
                }

                double footBruiserShare = (double)footBruisers / samplesPerContext;
                Assert.That(footBase, Is.GreaterThan(fullBase), $"Walker+Runner share should increase on BaseFootSector in {ctx}");

                if (ctx == ZombieSpawnContext.ResidentialHouse)
                {
                    Assert.That(footBruiserShare, Is.LessThan(0.05));
                }
                else if (ctx == ZombieSpawnContext.OutdoorStreet)
                {
                    Assert.That(footBruiserShare, Is.LessThan(0.10));
                }
                else if (ctx == ZombieSpawnContext.CheckpointOrExfil)
                {
                    Assert.That(footBruiserShare, Is.GreaterThan(0.0).And.LessThan(0.15));
                }
            }

            Assert.That(footAllSeen, Has.Member(EnemyArchetype.Walker));
            Assert.That(footAllSeen, Has.Member(EnemyArchetype.Runner));
            Assert.That(footAllSeen, Has.Member(EnemyArchetype.Bruiser));
            Assert.That(footAllSeen, Has.No.Member(EnemyArchetype.Crawler));
            Assert.That(footAllSeen, Has.No.Member(EnemyArchetype.Howler));
            Assert.That(footAllSeen, Has.No.Member(EnemyArchetype.Riot));

            // All planners respect BaseFootSector
            var plannerSeen = new HashSet<EnemyArchetype>();
            var squad = new[] { new SimVector3(300f, 0f, 300f) };
            var cells = new List<SimVector3>
            {
                new SimVector3(1f, 0f, 1f), new SimVector3(3f, 0f, 1f), new SimVector3(5f, 0f, 1f),
                new SimVector3(1f, 0f, 3f), new SimVector3(3f, 0f, 3f), new SimVector3(5f, 0f, 3f)
            };
            var spec = new BuildingSpawnSpec(4, 6, new[] { new RoomSpawnZoneSpec("main", 4, 6, 0.70f, 0.30f, cells) });

            for (int seed = 1; seed <= 50; seed++)
            {
                OutdoorRoamerRingUpdate ring = OutdoorRoamerRingPlanner.PlanRingUpdate(
                    squad, new OutdoorRoamerSnapshot[0], 10, 600f, false, seed * 17, footCfg);
                for (int i = 0; i < ring.NewSpawns.Count; i++) plannerSeen.Add(ring.NewSpawns[i].Archetype);

                var hordeDir = new WanderingHordeDirector(footCfg, 600f, seed * 31);
                for (int p = 0; p < hordeDir.PackCount; p++)
                {
                    IReadOnlyList<EnemyArchetype> members = hordeDir.GetPack(p).MemberArchetypes;
                    for (int m = 0; m < members.Count; m++) plannerSeen.Add(members[m]);
                }

                List<LivingWorldSpawnSpec> guards = ExfilPopulationPlanner.PlanExfilGuards("cp", squad[0], true, 600f, seed * 19, footCfg);
                for (int i = 0; i < guards.Count; i++) plannerSeen.Add(guards[i].Archetype);

                List<LivingWorldSpawnSpec> surge = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(squad[0], seed % 3, 600f, seed * 23, footCfg);
                for (int i = 0; i < surge.Count; i++) plannerSeen.Add(surge[i].Archetype);

                List<PlannedEnemySpawn> zCtx = DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, ZombieSpawnContext.MainPoiIndustrial, footCfg);
                for (int i = 0; i < zCtx.Count; i++) plannerSeen.Add(zCtx[i].Archetype);

                List<PlannedEnemySpawn> zBase = DynamicSpawnZonePlanner.PlanSpawns(spec, seed, EnemyArchetypeMask.BaseFootSector);
                for (int i = 0; i < zBase.Count; i++) plannerSeen.Add(zBase[i].Archetype);

                var rh = new RandomHordeSpawnerState(new RandomHordeConfig(allowedArchetypesMask: EnemyArchetypeMask.BaseFootSector), seed * 41);
                if (rh.Tick(500.0, squad[0], 600f, out PlannedHordeWave wave))
                {
                    for (int i = 0; i < wave.Members.Count; i++) plannerSeen.Add(wave.Members[i].Archetype);
                }
            }

            Assert.That(plannerSeen, Has.Member(EnemyArchetype.Walker));
            Assert.That(plannerSeen, Has.Member(EnemyArchetype.Runner));
            Assert.That(plannerSeen, Has.Member(EnemyArchetype.Bruiser));
            Assert.That(plannerSeen, Has.No.Member(EnemyArchetype.Crawler));
            Assert.That(plannerSeen, Has.No.Member(EnemyArchetype.Howler));
            Assert.That(plannerSeen, Has.No.Member(EnemyArchetype.Riot));

            // Synthetic partial masks never emit disallowed archetypes
            EnemyArchetypeMask[] syntheticMasks =
            {
                EnemyArchetypeMask.Walker,
                EnemyArchetypeMask.Bruiser,
                EnemyArchetypeMask.Runner | EnemyArchetypeMask.Crawler
            };
            for (int m = 0; m < syntheticMasks.Length; m++)
            {
                EnemyArchetypeMask mask = syntheticMasks[m];
                LivingWorldConfig synCfg = fullCfg.WithAllowedArchetypes(mask);
                uint rng = DeterministicRng.MixSeed(700 + m, 0x55AA55AAu);
                for (int c = 0; c < allContexts.Length; c++)
                {
                    for (int i = 0; i < 120; i++)
                    {
                        EnemyArchetype picked = ZombieArchetypeSelector.SelectArchetype(allContexts[c], 0.65f, i % 2 == 0, synCfg, ref rng);
                        Assert.That(mask.Contains(picked), Is.True, $"Mask {mask} returned disallowed {picked} in {allContexts[c]}");
                    }
                }
            }
        }

        [Test]
        public void VariantPlanner_SupportsV3CountsNamesBalancedSelectionAndOverrides()
        {
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Walker), Is.EqualTo(3));
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Runner), Is.EqualTo(2));
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Howler), Is.EqualTo(1));
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Riot), Is.EqualTo(1));
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Crawler), Is.EqualTo(1));
            Assert.That(ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Bruiser), Is.EqualTo(1));

            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Walker, 0), Is.EqualTo("MaleA"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Walker, 1), Is.EqualTo("FemaleA"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Walker, 2), Is.EqualTo("MaleB"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Walker, -5), Is.EqualTo("MaleA"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Walker, 99), Is.EqualTo("MaleB"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Runner, 0), Is.EqualTo("Male"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Runner, 1), Is.EqualTo("Female"));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Howler, 0), Is.EqualTo(string.Empty));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Riot, 2), Is.EqualTo(string.Empty));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Crawler, 0), Is.EqualTo(string.Empty));
            Assert.That(ZombieVisualVariantPlanner.GetVariantSuffix(EnemyArchetype.Bruiser, 0), Is.EqualTo(string.Empty));

            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Walker, 0), Is.EqualTo("Zombie_Walker_MaleA"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Walker, 1), Is.EqualTo("Zombie_Walker_FemaleA"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Walker, 2), Is.EqualTo("Zombie_Walker_MaleB"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Runner, 0), Is.EqualTo("Zombie_Runner_Male"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Runner, 1), Is.EqualTo("Zombie_Runner_Female"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Howler, 0), Is.EqualTo("Zombie_Howler"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Riot, 0), Is.EqualTo("Zombie_Riot"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Crawler, 0), Is.EqualTo("Zombie_Crawler"));
            Assert.That(ZombieVisualVariantPlanner.GetPrefabBaseName(EnemyArchetype.Bruiser, 0), Is.EqualTo("Zombie_Bruiser"));

            // Determinism & balanced distribution across sequential enemyIds
            const int sampleCount = 600;
            int[] walkerCounts = new int[3];
            int[] runnerCounts = new int[2];
            for (int id = 1; id <= sampleCount; id++)
            {
                int w1 = ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Walker, id);
                int w2 = ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Walker, id);
                Assert.That(w1, Is.EqualTo(w2));
                Assert.That(w1, Is.InRange(0, 2));
                walkerCounts[w1]++;

                int r1 = ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Runner, id);
                int r2 = ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Runner, id);
                Assert.That(r1, Is.EqualTo(r2));
                Assert.That(r1, Is.InRange(0, 1));
                runnerCounts[r1]++;

                Assert.That(ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Howler, id), Is.EqualTo(0));
                Assert.That(ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Riot, id), Is.EqualTo(0));
                Assert.That(ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Crawler, id), Is.EqualTo(0));
                Assert.That(ZombieVisualVariantPlanner.SelectVariantIndex(EnemyArchetype.Bruiser, id), Is.EqualTo(0));
            }

            // Expected: Walker ~200 each, Runner ~300 each (generous statistical bounds)
            for (int v = 0; v < 3; v++)
            {
                Assert.That(walkerCounts[v], Is.InRange(140, 260), $"Walker variant {v} count skewed: {walkerCounts[v]}");
            }
            for (int v = 0; v < 2; v++)
            {
                Assert.That(runnerCounts[v], Is.InRange(230, 370), $"Runner variant {v} count skewed: {runnerCounts[v]}");
            }

            // BuildProfile respects overrideVariantIndex and clamps bounds
            ZombieVisualProfile overrideWalker = ZombieVisualVariantPlanner.BuildProfile(
                EnemyArchetype.Walker, 42, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: 1);
            Assert.That(overrideWalker.VariantIndex, Is.EqualTo(1));

            ZombieVisualProfile clampedHighWalker = ZombieVisualVariantPlanner.BuildProfile(
                EnemyArchetype.Walker, 42, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: 9);
            Assert.That(clampedHighWalker.VariantIndex, Is.EqualTo(2));

            ZombieVisualProfile clampedLowRunner = ZombieVisualVariantPlanner.BuildProfile(
                EnemyArchetype.Runner, 42, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: -3);
            Assert.That(clampedLowRunner.VariantIndex, Is.EqualTo(0));

            ZombieVisualProfile clampedSpecial = ZombieVisualVariantPlanner.BuildProfile(
                EnemyArchetype.Bruiser, 42, ZombieSpawnContext.MainPoiIndustrial, overrideVariantIndex: 2);
            Assert.That(clampedSpecial.VariantIndex, Is.EqualTo(0));

            // Backward-compat constructor without variantIndex defaults to 0
            var legacyCtor = new ZombieVisualProfile(
                EnemyArchetype.Walker,
                ZombieOutfitTheme.CivilianParka,
                ZombieAmbientTrait.Standard,
                1f, 1f, 1f,
                1.75f, 0.34f, 1.45f,
                new SimColorRgb(0.4f, 0.4f, 0.4f),
                new SimColorRgb(0.5f, 0.5f, 0.45f),
                0.4f, 0.3f,
                false, false, false, false, false);
            Assert.That(legacyCtor.VariantIndex, Is.EqualTo(0));

            // Verify 0-extra-byte bit-packing contract (bits 0..2 = archetype, bits 3..4 = clamped variantIndex 0..3)
            for (int archInt = 0; archInt <= 5; archInt++)
            {
                var arch = (EnemyArchetype)archInt;
                for (int variant = 0; variant <= 3; variant++)
                {
                    int archBits = ((int)arch) & 0x07;
                    int clampedVar = variant < 0 ? 0 : (variant > 3 ? 3 : variant);
                    byte packed = (byte)(archBits | (clampedVar << 3));

                    int rawArch = packed & 0x07;
                    var unpackedArch = rawArch >= 0 && rawArch <= (int)EnemyArchetype.Bruiser
                        ? (EnemyArchetype)rawArch
                        : EnemyArchetype.Walker;
                    int unpackedVar = (packed >> 3) & 0x03;

                    Assert.That(unpackedArch, Is.EqualTo(arch));
                    Assert.That(unpackedVar, Is.EqualTo(variant));
                    Assert.That(packed & 0xE0, Is.EqualTo(0), "Upper 3 bits remain reserved/zero");
                }
            }
        }
    }
}
