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
    }
}
