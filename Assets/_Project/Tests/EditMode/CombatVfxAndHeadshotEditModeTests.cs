using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CombatVfxAndHeadshotEditModeTests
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

        [Test]
        public void CombatAndNoiseJson_ContainsExpectedHeadshotDamageMultiplier_AndConfigClamps()
        {
            string path = FindDataFilePath("combat_and_noise.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            Match match = Regex.Match(json, "\"headshotDamageMultiplier\"\\s*:\\s*([0-9]+(?:\\.[0-9]+)?)");
            Assert.That(match.Success, Is.True, "combat_and_noise.json must define headshotDamageMultiplier.");
            Assert.That(match.Groups[1].Value, Is.EqualTo("1.75"));

            Assert.That(CombatAndNoiseConfig.Default().HeadshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));

            var dataLow = new CombatAndNoiseConfigData { headshotDamageMultiplier = 0.2f };
            Assert.That(CombatAndNoiseConfig.FromData(dataLow).HeadshotDamageMultiplier, Is.EqualTo(1.0f).Within(0.0001f));

            var dataHigh = new CombatAndNoiseConfigData { headshotDamageMultiplier = 2.25f };
            Assert.That(CombatAndNoiseConfig.FromData(dataHigh).HeadshotDamageMultiplier, Is.EqualTo(2.25f).Within(0.0001f));

            var dataNaN = new CombatAndNoiseConfigData { headshotDamageMultiplier = float.NaN };
            Assert.That(CombatAndNoiseConfig.FromData(dataNaN).HeadshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));
        }

        [Test]
        public void ApplyHitZoneDamage_ScalesHeadshotsAndRoundsAwayFromZero()
        {
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(0, CombatHitZone.Head), Is.EqualTo(0));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(-5, CombatHitZone.Body), Is.EqualTo(0));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(45, CombatHitZone.Body, 1.75f), Is.EqualTo(45));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(34, CombatHitZone.Head, 1.75f), Is.EqualTo(60));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(45, CombatHitZone.Head, 1.75f), Is.EqualTo(79));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(1, CombatHitZone.Head, 1.75f), Is.EqualTo(2));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(10, CombatHitZone.Head, 0.5f), Is.EqualTo(10));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(10, CombatHitZone.Head, float.PositiveInfinity), Is.EqualTo(18));
        }

        [Test]
        public void MeleeProfiles_AllEightWeapons_ClassifyCategoryHitStopAndWeightScaling()
        {
            string[] blades = { "melee_combat_knife", "melee_machete", "melee_fire_axe" };
            string[] blunts =
            {
                "melee_police_baton",
                "melee_baseball_bat",
                "melee_crowbar",
                "melee_pipe_wrench",
                "melee_sledgehammer"
            };

            for (int i = 0; i < blades.Length; i++)
            {
                string id = blades[i];
                Assert.That(CombatImpactRules.ClassifyMeleeCategory(id), Is.EqualTo(MeleeWeaponCategory.Blade), id);
                CombatWeaponFeelProfile p = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(p.MeleeCategory, Is.EqualTo(MeleeWeaponCategory.Blade), id);
                Assert.That(p.MeleeHitStopSeconds, Is.EqualTo(0f), id);
                Assert.That(p.MuzzleFlashScale, Is.EqualTo(0f), id);
                Assert.That(p.TracerLengthMeters, Is.EqualTo(0f), id);
            }

            float lastHitStop = 0f;
            float lastKick = 0f;
            for (int i = 0; i < blunts.Length; i++)
            {
                string id = blunts[i];
                Assert.That(CombatImpactRules.ClassifyMeleeCategory(id), Is.EqualTo(MeleeWeaponCategory.Blunt), id);
                CombatWeaponFeelProfile p = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(p.MeleeCategory, Is.EqualTo(MeleeWeaponCategory.Blunt), id);
                Assert.That(p.MeleeHitStopSeconds, Is.InRange(0.030f, 0.065f), id);
                Assert.That(p.MeleeHitStopSeconds, Is.GreaterThanOrEqualTo(lastHitStop), id);
                Assert.That(p.CameraKickPitchDegrees, Is.GreaterThanOrEqualTo(lastKick), id);
                lastHitStop = p.MeleeHitStopSeconds;
                lastKick = p.CameraKickPitchDegrees;
            }

            Assert.That(CombatImpactRules.GetWeaponFeelProfile("melee_fire_axe").KnockbackImpulseMeters,
                Is.GreaterThan(CombatImpactRules.GetWeaponFeelProfile("melee_pipe_wrench").KnockbackImpulseMeters));
            Assert.That(CombatImpactRules.GetWeaponFeelProfile("melee_sledgehammer").KnockbackImpulseMeters,
                Is.GreaterThan(CombatImpactRules.GetWeaponFeelProfile("melee_fire_axe").KnockbackImpulseMeters));
            Assert.That(CombatImpactRules.ClassifyMeleeCategory("unarmed"), Is.EqualTo(MeleeWeaponCategory.Blunt));
        }

        [Test]
        public void FirearmProfiles_AllSixWeapons_ApplySuppressorAndMuzzleBrakeModifiers()
        {
            string[] firearms =
            {
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_shotgun_12g",
                "gun_sniper_308"
            };

            for (int i = 0; i < firearms.Length; i++)
            {
                string id = firearms[i];
                CombatWeaponFeelProfile baseProfile = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(baseProfile.MuzzleFlashScale, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.MuzzleLightIntensity, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.MuzzleLightDurationSeconds, Is.InRange(0.035f, 0.060f), id);
                Assert.That(baseProfile.HeatPerShot, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.TracerSpeedMps, Is.GreaterThan(0f), id);

                CombatWeaponFeelProfile sup = CombatImpactRules.GetWeaponFeelProfile(id, WeaponAttachmentFlags.Suppressor);
                Assert.That(sup.IsSuppressed, Is.True, id);
                Assert.That(sup.HasMuzzleBrakeJets, Is.False, id);
                Assert.That(sup.MuzzleFlashScale, Is.EqualTo(baseProfile.MuzzleFlashScale * 0.25f).Within(0.001f), id);
                Assert.That(sup.MuzzleLightIntensity, Is.EqualTo(0f), id);
                Assert.That(sup.TracerWidthMeters, Is.LessThan(baseProfile.TracerWidthMeters), id);
                Assert.That(sup.TracerLengthMeters, Is.LessThan(baseProfile.TracerLengthMeters), id);
                Assert.That(sup.CameraKickPitchDegrees, Is.LessThan(baseProfile.CameraKickPitchDegrees), id);

                CombatWeaponFeelProfile brake = CombatImpactRules.GetWeaponFeelProfile(id, WeaponAttachmentFlags.MuzzleBrake);
                Assert.That(brake.HasMuzzleBrakeJets, Is.True, id);
                Assert.That(brake.IsSuppressed, Is.False, id);
                Assert.That(brake.MuzzleFlashScale, Is.EqualTo(baseProfile.MuzzleFlashScale * 1.20f).Within(0.001f), id);
                Assert.That(brake.CameraKickPitchDegrees, Is.LessThan(baseProfile.CameraKickPitchDegrees), id);
            }
        }

        [Test]
        public void ClassifySurfaceFromNames_HandlesKeywordsCompoundsAndDefaultConcrete()
        {
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Concrete", "Wall", "Untagged", true), Is.EqualTo(CombatSurfaceType.DirtFoliage));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Steel", "Door", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Fence_Wood", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "MetalCrate_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Tree_Bark", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Car_Door", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Grass_Garden", "Untagged", false), Is.EqualTo(CombatSurfaceType.DirtFoliage));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Environment_Concrete", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "JerseyBarrier", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("Default-Material", "UnknownProp", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
        }

        [Test]
        public void StepBarrelHeat_AndMeleeSwingPhase_AndHeightHitZone_WorkDeterministically()
        {
            float heat = CombatImpactRules.StepBarrelHeat(0.20f, 0f, 1, 0.12f, out bool emitSmoke);
            Assert.That(heat, Is.EqualTo(0.32f).Within(0.001f));
            Assert.That(emitSmoke, Is.True);

            float cooled = CombatImpactRules.StepBarrelHeat(heat, 5.0f, 0, 0.12f, out bool emitCooled);
            Assert.That(cooled, Is.EqualTo(0f));
            Assert.That(emitCooled, Is.False);

            CombatImpactRules.EvaluateMeleeSwingPhase(0.10f, out float arcW, out float windW, out bool snapW);
            Assert.That(arcW, Is.EqualTo(0f));
            Assert.That(windW, Is.GreaterThan(0f));
            Assert.That(snapW, Is.False);

            CombatImpactRules.EvaluateMeleeSwingPhase(0.38f, out float arcS, out _, out bool snapS);
            Assert.That(snapS, Is.True);
            Assert.That(arcS, Is.GreaterThan(0.8f));

            CombatImpactRules.EvaluateMeleeSwingPhase(0.80f, out float arcR, out float windR, out bool snapR);
            Assert.That(snapR, Is.False);
            Assert.That(windR, Is.EqualTo(0f));
            Assert.That(arcR, Is.InRange(0f, 1f));

            Assert.That(CombatImpactRules.DefaultHeadRadiusMeters, Is.InRange(0.11f, 0.13f));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.56f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.48f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.38f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.00f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.85f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(2.80f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
        }
    }
}
