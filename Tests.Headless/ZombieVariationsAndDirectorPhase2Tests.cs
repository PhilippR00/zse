using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class ZombieVariationsAndDirectorPhase2Tests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static BuildingSpawnSpec BuildSampleBuildingSpec(int minCount, int maxCount)
        {
            var candidates = new List<SimVector3>();
            for (int x = 0; x < 6; x++)
            {
                for (int z = 0; z < 4; z++)
                {
                    candidates.Add(new SimVector3(10f + x * 2f, 0f, 10f + z * 2f));
                }
            }

            return new BuildingSpawnSpec(
                buildingMinEnemies: minCount,
                buildingMaxEnemies: maxCount,
                zones: new[]
                {
                    new RoomSpawnZoneSpec("zone_a", minCount / 2, maxCount, 0.72f, 0.28f, candidates),
                    new RoomSpawnZoneSpec("zone_b", minCount / 2, maxCount, 0.68f, 0.32f, candidates)
                },
                cellJitterRadiusMeters: 0.35f);
        }

        [Test]
        public void LivingWorldJson_DeserializesCaseSensitivelyWithAllPhase2Fields()
        {
            string path = GetDataPath("living_world.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            LivingWorldConfigData data = JsonSerializer.Deserialize<LivingWorldConfigData>(json, JsonOptions);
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
        public void LivingWorldConfig_SanitizesPhase2SharesAndPreservesLegacyFallback()
        {
            var raw = new LivingWorldConfigData
            {
                specialArchetypesEnabled = false,
                outdoorSpecialShare = float.NaN,
                wanderingHordeSpecialShare = 5.0f,
                residentialCrawlerShare = -1.0f,
                poiSpecialShare = float.PositiveInfinity,
                exfilGuardRiotShare = 2.0f,
                exfilGuardHowlerShare = -0.5f,
                loudExfilSurgeSpecialShare = 0.99f
            };

            LivingWorldConfig cfg = LivingWorldConfig.FromData(raw);
            Assert.That(cfg.SpecialArchetypesEnabled, Is.False);
            Assert.That(cfg.OutdoorSpecialShare, Is.EqualTo(0.22f).Within(0.001f));
            Assert.That(cfg.WanderingHordeSpecialShare, Is.EqualTo(0.85f).Within(0.001f));
            Assert.That(cfg.ResidentialCrawlerShare, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(cfg.PoiSpecialShare, Is.EqualTo(0.28f).Within(0.001f));
            Assert.That(cfg.ExfilGuardRiotShare, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(cfg.ExfilGuardHowlerShare, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(cfg.LoudExfilSurgeSpecialShare, Is.EqualTo(0.85f).Within(0.001f));

            uint rng = DeterministicRng.MixSeed(42, 0x11223344u);
            var seen = new HashSet<EnemyArchetype>();
            for (int i = 0; i < 400; i++)
            {
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.OutdoorStreet, 0.70f, false, cfg, ref rng));
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.WanderingHorde, 0.70f, false, cfg, ref rng));
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.ResidentialHouse, 0.70f, false, cfg, ref rng));
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.MainPoiIndustrial, 0.70f, false, cfg, ref rng));
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.CheckpointOrExfil, 0.70f, false, cfg, ref rng));
                seen.Add(ZombieArchetypeSelector.SelectArchetype(ZombieSpawnContext.LoudExfilSurge, 0.55f, true, cfg, ref rng));
            }

            Assert.That(seen, Has.Member(EnemyArchetype.Walker));
            Assert.That(seen, Has.Member(EnemyArchetype.Runner));
            Assert.That(seen, Has.No.Member(EnemyArchetype.Howler));
            Assert.That(seen, Has.No.Member(EnemyArchetype.Riot));
            Assert.That(seen, Has.No.Member(EnemyArchetype.Crawler));
            Assert.That(seen, Has.No.Member(EnemyArchetype.Bruiser));
        }

        [Test]
        public void ClassifyBuildingContext_MapsAllLandmarkCategories()
        {
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("POI_KFZ_Werkstatt", false), Is.EqualTo(ZombieSpawnContext.MainPoiIndustrial));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("trafo_station_01", false), Is.EqualTo(ZombieSpawnContext.MainPoiIndustrial));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("garagen_hof", false), Is.EqualTo(ZombieSpawnContext.MainPoiIndustrial));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("Apotheke_Sued", false), Is.EqualTo(ZombieSpawnContext.MainPoiMedical));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("arztpraxis_nord", false), Is.EqualTo(ZombieSpawnContext.MainPoiMedical));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("Sanitaetszelt", false), Is.EqualTo(ZombieSpawnContext.MainPoiMedical));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("klinik_alt", false), Is.EqualTo(ZombieSpawnContext.MainPoiMedical));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("Wachposten_Ost", false), Is.EqualTo(ZombieSpawnContext.CheckpointOrExfil));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("checkpoint_alpha", false), Is.EqualTo(ZombieSpawnContext.CheckpointOrExfil));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("Nordtor_Exfil", false), Is.EqualTo(ZombieSpawnContext.CheckpointOrExfil));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("res_house_14", true), Is.EqualTo(ZombieSpawnContext.ResidentialHouse));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext("Nahkauf_Zentrum", false), Is.EqualTo(ZombieSpawnContext.MainPoiCommercial));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext(null, true), Is.EqualTo(ZombieSpawnContext.ResidentialHouse));
            Assert.That(ZombieVisualVariantPlanner.ClassifyBuildingContext(string.Empty, false), Is.EqualTo(ZombieSpawnContext.MainPoiCommercial));
        }

        [Test]
        public void BuildProfile_IsDeterministicAndEnforcesSilhouetteGearColorsAndTraits()
        {
            ZombieVisualProfile riotA = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Riot, 9001, ZombieSpawnContext.CheckpointOrExfil);
            ZombieVisualProfile riotB = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Riot, 9001, ZombieSpawnContext.CheckpointOrExfil);
            Assert.That(riotA.OutfitTheme, Is.EqualTo(riotB.OutfitTheme));
            Assert.That(riotA.ClothingTint, Is.EqualTo(riotB.ClothingTint));
            Assert.That(riotA.SkinTint, Is.EqualTo(riotB.SkinTint));
            Assert.That(riotA.OutfitTheme, Is.EqualTo(ZombieOutfitTheme.RiotTactical));
            Assert.That(riotA.HasRiotHelmet, Is.True);
            Assert.That(riotA.HasRiotVest, Is.True);
            Assert.That(riotA.ScaleX, Is.EqualTo(1.06f).Within(0.001f));
            Assert.That(riotA.ScaleY, Is.EqualTo(1.04f).Within(0.001f));
            Assert.That(riotA.ScaleZ, Is.EqualTo(1.08f).Within(0.001f));
            Assert.That(riotA.ColliderHeightMeters, Is.EqualTo(1.75f).Within(0.001f));
            Assert.That(riotA.EyeHeightMeters, Is.EqualTo(1.45f).Within(0.001f));

            ZombieVisualProfile bruiser = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Bruiser, 9002, ZombieSpawnContext.MainPoiIndustrial);
            Assert.That(bruiser.HasBruiserHarness, Is.True);
            Assert.That(bruiser.ScaleX, Is.EqualTo(1.26f).Within(0.001f));
            Assert.That(bruiser.ScaleY, Is.EqualTo(1.15f).Within(0.001f));
            Assert.That(bruiser.ScaleZ, Is.EqualTo(1.24f).Within(0.001f));
            Assert.That(bruiser.ColliderHeightMeters, Is.EqualTo(2.02f).Within(0.001f));
            Assert.That(bruiser.EyeHeightMeters, Is.EqualTo(1.68f).Within(0.001f));
            Assert.That(bruiser.OutfitTheme == ZombieOutfitTheme.MechanicBlue || bruiser.OutfitTheme == ZombieOutfitTheme.QuarantineHiVis, Is.True);

            ZombieVisualProfile crawler = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Crawler, 9003, ZombieSpawnContext.ResidentialHouse);
            Assert.That(crawler.UseCrouchedAmbushPosture, Is.True);
            Assert.That(crawler.ScaleX, Is.EqualTo(0.98f).Within(0.001f));
            Assert.That(crawler.ScaleY, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(crawler.ScaleZ, Is.EqualTo(1.02f).Within(0.001f));
            Assert.That(crawler.ColliderHeightMeters, Is.EqualTo(1.05f).Within(0.001f));
            Assert.That(crawler.EyeHeightMeters, Is.EqualTo(0.85f).Within(0.001f));

            ZombieVisualProfile howler = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Howler, 9004, ZombieSpawnContext.MainPoiCommercial);
            Assert.That(howler.HasHowlerThroatStain, Is.True);
            Assert.That(howler.ScaleX, Is.EqualTo(0.88f).Within(0.001f));
            Assert.That(howler.ScaleY, Is.EqualTo(1.07f).Within(0.001f));
            Assert.That(howler.ScaleZ, Is.EqualTo(0.86f).Within(0.001f));

            var seenNonRiotOutfits = new HashSet<ZombieOutfitTheme>();
            int residentialSleepers = 0;
            int residentialKnockers = 0;
            int residentialFeeders = 0;
            int outdoorFeeders = 0;
            int outdoorKnockers = 0;
            const int sampleCount = 600;

            for (int i = 0; i < sampleCount; i++)
            {
                ZombieVisualProfile walker = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, i * 17 + 3, ZombieSpawnContext.OutdoorStreet);
                Assert.That(walker.ScaleX, Is.InRange(0.94f, 1.08f));
                Assert.That(walker.ScaleY, Is.EqualTo(walker.ScaleX).Within(0.0001f));
                Assert.That(walker.ScaleZ, Is.EqualTo(walker.ScaleX).Within(0.0001f));
                Assert.That(walker.ClothingTint.IsFiniteAndUnitRange, Is.True);
                Assert.That(walker.SkinTint.IsFiniteAndUnitRange, Is.True);
                Assert.That(walker.ClothingTint.Saturation, Is.LessThanOrEqualTo(0.60f), "Outfit colors must stay muted clean-gritty PBR (no neon).");
                Assert.That(walker.SkinTint.Saturation, Is.LessThanOrEqualTo(0.45f));
                Assert.That(walker.GrimeAmount01, Is.InRange(0f, 1f));
                Assert.That(walker.BloodAmount01, Is.InRange(0f, 1f));
                seenNonRiotOutfits.Add(walker.OutfitTheme);
                if (walker.AmbientTrait == ZombieAmbientTrait.Feeder) outdoorFeeders++;
                if (walker.AmbientTrait == ZombieAmbientTrait.DoorKnocker) outdoorKnockers++;

                ZombieVisualProfile house = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, i * 29 + 7, ZombieSpawnContext.ResidentialHouse);
                if (house.AmbientTrait == ZombieAmbientTrait.DormantSleeper) residentialSleepers++;
                if (house.AmbientTrait == ZombieAmbientTrait.DoorKnocker) residentialKnockers++;
                if (house.AmbientTrait == ZombieAmbientTrait.Feeder) residentialFeeders++;

                ZombieVisualProfile horde = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Runner, i * 13 + 5, ZombieSpawnContext.WanderingHorde);
                Assert.That(horde.AmbientTrait, Is.EqualTo(ZombieAmbientTrait.Standard));
                ZombieVisualProfile surge = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Howler, i * 11 + 2, ZombieSpawnContext.LoudExfilSurge);
                Assert.That(surge.AmbientTrait, Is.EqualTo(ZombieAmbientTrait.Standard));
            }

            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.CivilianParka));
            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.MechanicBlue));
            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.ParcelService));
            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.SupermarketApron));
            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.MedicalCoat));
            Assert.That(seenNonRiotOutfits, Has.Member(ZombieOutfitTheme.QuarantineHiVis));
            Assert.That(residentialSleepers, Is.InRange(200, 340));
            Assert.That(residentialKnockers, Is.InRange(50, 140));
            Assert.That(residentialFeeders, Is.InRange(50, 140));
            Assert.That(outdoorFeeders, Is.InRange(35, 115));
            Assert.That(outdoorKnockers, Is.InRange(25, 100));
        }

        [Test]
        public void DirectorsAndPlanners_SpawnAllSixArchetypesContextAppropriately()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            // Outdoor roamer ring across seeds hits all 6 archetypes.
            var outdoorSeen = new HashSet<EnemyArchetype>();
            var squad = new[] { new SimVector3(300f, 0f, 300f) };
            for (int seed = 1; seed <= 120; seed++)
            {
                OutdoorRoamerRingUpdate update = OutdoorRoamerRingPlanner.PlanRingUpdate(
                    squad, new OutdoorRoamerSnapshot[0], 10, 600f, isNight: seed % 2 == 0, seed: seed * 31, config: cfg);
                for (int i = 0; i < update.NewSpawns.Count; i++)
                {
                    outdoorSeen.Add(update.NewSpawns[i].Archetype);
                }
            }

            AssertAllSixArchetypesPresent(outdoorSeen, "OutdoorRoamerRingPlanner");

            // Wandering hordes across seeds include Walker, Runner, Howler, Bruiser, Riot.
            var hordeCounts = new Dictionary<EnemyArchetype, int>();
            for (int seed = 1; seed <= 30; seed++)
            {
                var director = new WanderingHordeDirector(cfg, worldSizeMeters: 600f, seed: seed * 97);
                for (int p = 0; p < director.PackCount; p++)
                {
                    IReadOnlyList<EnemyArchetype> members = director.GetPack(p).MemberArchetypes;
                    for (int m = 0; m < members.Count; m++)
                    {
                        Increment(hordeCounts, members[m]);
                    }
                }
            }

            Assert.That(GetCount(hordeCounts, EnemyArchetype.Walker), Is.GreaterThan(0));
            Assert.That(GetCount(hordeCounts, EnemyArchetype.Runner), Is.GreaterThan(0));
            Assert.That(GetCount(hordeCounts, EnemyArchetype.Howler), Is.GreaterThan(0));
            Assert.That(GetCount(hordeCounts, EnemyArchetype.Bruiser), Is.GreaterThan(0));
            Assert.That(GetCount(hordeCounts, EnemyArchetype.Riot), Is.GreaterThan(0));

            // Exfil guards prioritize Riot + Howler; Loud exfil surge mixes Howler + Riot + Bruiser.
            var guardCounts = new Dictionary<EnemyArchetype, int>();
            var surgeCounts = new Dictionary<EnemyArchetype, int>();
            var center = new SimVector3(300f, 0f, 300f);
            for (int seed = 1; seed <= 50; seed++)
            {
                List<LivingWorldSpawnSpec> guards = ExfilPopulationPlanner.PlanExfilGuards("cp_01", center, true, 600f, seed * 19, cfg);
                for (int i = 0; i < guards.Count; i++) Increment(guardCounts, guards[i].Archetype);

                List<LivingWorldSpawnSpec> wave = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(center, seed % 3, 600f, seed * 23, cfg);
                for (int i = 0; i < wave.Count; i++) Increment(surgeCounts, wave[i].Archetype);
            }

            Assert.That(GetCount(guardCounts, EnemyArchetype.Riot), Is.GreaterThan(GetCount(guardCounts, EnemyArchetype.Howler)));
            Assert.That(GetCount(guardCounts, EnemyArchetype.Howler), Is.GreaterThan(0));
            Assert.That(GetCount(surgeCounts, EnemyArchetype.Howler), Is.GreaterThan(0));
            Assert.That(GetCount(surgeCounts, EnemyArchetype.Riot), Is.GreaterThan(0));
            Assert.That(GetCount(surgeCounts, EnemyArchetype.Bruiser), Is.GreaterThan(0));
        }

        [Test]
        public void DynamicSpawnZonePlanner_PlanSpawnsWithContext_MatchesBuildingRoles()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            BuildingSpawnSpec spec = BuildSampleBuildingSpec(minCount: 6, maxCount: 10);

            List<PlannedEnemySpawn> a = DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, 555, ZombieSpawnContext.MainPoiIndustrial, cfg);
            List<PlannedEnemySpawn> b = DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, 555, ZombieSpawnContext.MainPoiIndustrial, cfg);
            Assert.That(a.Count, Is.EqualTo(b.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(a[i].Archetype, Is.EqualTo(b[i].Archetype));
                Assert.That(a[i].Position, Is.EqualTo(b[i].Position));
            }

            var resCounts = new Dictionary<EnemyArchetype, int>();
            var indCounts = new Dictionary<EnemyArchetype, int>();
            var comCounts = new Dictionary<EnemyArchetype, int>();
            var cpCounts = new Dictionary<EnemyArchetype, int>();

            for (int seed = 1; seed <= 80; seed++)
            {
                Accumulate(resCounts, DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, ZombieSpawnContext.ResidentialHouse, cfg));
                Accumulate(indCounts, DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, ZombieSpawnContext.MainPoiIndustrial, cfg));
                Accumulate(comCounts, DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, ZombieSpawnContext.MainPoiCommercial, cfg));
                Accumulate(cpCounts, DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, ZombieSpawnContext.CheckpointOrExfil, cfg));
            }

            Assert.That(GetCount(resCounts, EnemyArchetype.Crawler), Is.GreaterThan(GetCount(resCounts, EnemyArchetype.Bruiser) * 3));
            Assert.That(GetCount(indCounts, EnemyArchetype.Bruiser), Is.GreaterThan(GetCount(indCounts, EnemyArchetype.Howler)));
            Assert.That(GetCount(comCounts, EnemyArchetype.Howler), Is.GreaterThan(0));
            Assert.That(GetCount(comCounts, EnemyArchetype.Crawler), Is.GreaterThan(0));
            Assert.That(GetCount(cpCounts, EnemyArchetype.Riot), Is.GreaterThan(GetCount(cpCounts, EnemyArchetype.Howler)));
        }

        private static void AssertAllSixArchetypesPresent(HashSet<EnemyArchetype> seen, string label)
        {
            Assert.That(seen, Has.Member(EnemyArchetype.Walker), label);
            Assert.That(seen, Has.Member(EnemyArchetype.Runner), label);
            Assert.That(seen, Has.Member(EnemyArchetype.Howler), label);
            Assert.That(seen, Has.Member(EnemyArchetype.Riot), label);
            Assert.That(seen, Has.Member(EnemyArchetype.Crawler), label);
            Assert.That(seen, Has.Member(EnemyArchetype.Bruiser), label);
        }

        private static void Accumulate(Dictionary<EnemyArchetype, int> counts, List<PlannedEnemySpawn> spawns)
        {
            for (int i = 0; i < spawns.Count; i++)
            {
                Increment(counts, spawns[i].Archetype);
            }
        }

        private static void Increment(Dictionary<EnemyArchetype, int> counts, EnemyArchetype archetype)
        {
            counts.TryGetValue(archetype, out int current);
            counts[archetype] = current + 1;
        }

        private static int GetCount(Dictionary<EnemyArchetype, int> counts, EnemyArchetype archetype)
        {
            return counts.TryGetValue(archetype, out int value) ? value : 0;
        }
    }
}
