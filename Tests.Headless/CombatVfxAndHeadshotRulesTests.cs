using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class CombatVfxAndHeadshotRulesTests
    {
        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        [Test]
        public void CombatAndNoiseJson_LoadsAndValidatesHeadshotMultiplier()
        {
            string path = GetDataPath("combat_and_noise.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            var options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = false
            };

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<CombatAndNoiseConfigData>(json, options);
            Assert.That(data, Is.Not.Null);
            Assert.That(data.headshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));

            var config = CombatAndNoiseConfig.FromData(data);
            Assert.That(config.HeadshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));
            Assert.That(CombatAndNoiseConfig.Default().HeadshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));

            var clampedLow = new CombatAndNoiseConfigData { headshotDamageMultiplier = 0.4f };
            Assert.That(CombatAndNoiseConfig.FromData(clampedLow).HeadshotDamageMultiplier, Is.EqualTo(1.0f).Within(0.0001f));

            var invalidNaN = new CombatAndNoiseConfigData { headshotDamageMultiplier = float.NaN };
            Assert.That(CombatAndNoiseConfig.FromData(invalidNaN).HeadshotDamageMultiplier, Is.EqualTo(1.75f).Within(0.0001f));
        }

        [Test]
        public void ApplyHitZoneDamage_RoundsAwayFromZeroAndClampsSafely()
        {
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(0, CombatHitZone.Head), Is.EqualTo(0));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(-10, CombatHitZone.Head), Is.EqualTo(0));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(34, CombatHitZone.Body), Is.EqualTo(34));

            // 34 * 1.75 = 59.5 -> 60 (AwayFromZero)
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(34, CombatHitZone.Head, 1.75f), Is.EqualTo(60));
            // 45 * 1.75 = 78.75 -> 79
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(45, CombatHitZone.Head, 1.75f), Is.EqualTo(79));
            // 1 * 1.75 = 1.75 -> 2; 1 * 0.5 clamped to 1.0 -> 1
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(1, CombatHitZone.Head, 1.75f), Is.EqualTo(2));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(20, CombatHitZone.Head, 0.5f), Is.EqualTo(20));
            Assert.That(CombatImpactRules.ApplyHitZoneDamage(20, CombatHitZone.Head, float.NaN), Is.EqualTo(35));
        }

        [Test]
        public void MeleeCategoriesAndProfiles_CoverAllEightWeaponsAndRespectHitStopBounds()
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

            foreach (string id in blades)
            {
                Assert.That(CombatImpactRules.ClassifyMeleeCategory(id), Is.EqualTo(MeleeWeaponCategory.Blade), id);
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(profile.MeleeCategory, Is.EqualTo(MeleeWeaponCategory.Blade), id);
                Assert.That(profile.MeleeHitStopSeconds, Is.EqualTo(0f), id);
                Assert.That(profile.MuzzleFlashScale, Is.EqualTo(0f), id);
                Assert.That(profile.TracerSpeedMps, Is.EqualTo(0f), id);
                Assert.That(profile.BloodScale, Is.GreaterThan(0.5f), id);
            }

            float prevHitStop = 0f;
            float prevKick = 0f;
            foreach (string id in blunts)
            {
                Assert.That(CombatImpactRules.ClassifyMeleeCategory(id), Is.EqualTo(MeleeWeaponCategory.Blunt), id);
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(profile.MeleeCategory, Is.EqualTo(MeleeWeaponCategory.Blunt), id);
                Assert.That(profile.MeleeHitStopSeconds, Is.InRange(0.030f, 0.065f), id);
                Assert.That(profile.MeleeHitStopSeconds, Is.GreaterThanOrEqualTo(prevHitStop), id);
                Assert.That(profile.CameraKickPitchDegrees, Is.GreaterThanOrEqualTo(prevKick), id);
                prevHitStop = profile.MeleeHitStopSeconds;
                prevKick = profile.CameraKickPitchDegrees;
            }

            Assert.That(CombatImpactRules.ClassifyMeleeCategory(null), Is.EqualTo(MeleeWeaponCategory.Blunt));
            Assert.That(CombatImpactRules.ClassifyMeleeCategory(string.Empty), Is.EqualTo(MeleeWeaponCategory.Blunt));

            CombatWeaponFeelProfile crowbar = CombatImpactRules.GetWeaponFeelProfile("melee_crowbar");
            CombatWeaponFeelProfile axe = CombatImpactRules.GetWeaponFeelProfile("melee_fire_axe");
            CombatWeaponFeelProfile sledge = CombatImpactRules.GetWeaponFeelProfile("melee_sledgehammer");
            Assert.That(axe.KnockbackImpulseMeters, Is.GreaterThan(crowbar.KnockbackImpulseMeters));
            Assert.That(sledge.KnockbackImpulseMeters, Is.GreaterThan(axe.KnockbackImpulseMeters));
        }

        [Test]
        public void FirearmProfiles_CoverAllSixWeaponsAndAttachmentModifiers()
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

            foreach (string id in firearms)
            {
                CombatWeaponFeelProfile baseProfile = CombatImpactRules.GetWeaponFeelProfile(id);
                Assert.That(baseProfile.WeaponId, Is.EqualTo(id));
                Assert.That(baseProfile.MuzzleFlashScale, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.MuzzleLightIntensity, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.MuzzleLightRange, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.MuzzleLightDurationSeconds, Is.InRange(0.035f, 0.060f), id);
                Assert.That(baseProfile.HeatPerShot, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.TracerSpeedMps, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.TracerLengthMeters, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.TracerWidthMeters, Is.GreaterThan(0f), id);
                Assert.That(baseProfile.IsSuppressed, Is.False, id);
                Assert.That(baseProfile.HasMuzzleBrakeJets, Is.False, id);

                CombatWeaponFeelProfile suppressed = CombatImpactRules.GetWeaponFeelProfile(id, WeaponAttachmentFlags.Suppressor);
                Assert.That(suppressed.IsSuppressed, Is.True, id);
                Assert.That(suppressed.HasMuzzleBrakeJets, Is.False, id);
                Assert.That(suppressed.MuzzleFlashScale, Is.EqualTo(baseProfile.MuzzleFlashScale * 0.25f).Within(0.001f), id);
                Assert.That(suppressed.MuzzleLightIntensity, Is.EqualTo(0f), id);
                Assert.That(suppressed.TracerLengthMeters, Is.LessThan(baseProfile.TracerLengthMeters * 0.6f), id);
                Assert.That(suppressed.TracerWidthMeters, Is.LessThan(baseProfile.TracerWidthMeters * 0.7f), id);
                Assert.That(suppressed.CameraKickPitchDegrees, Is.LessThan(baseProfile.CameraKickPitchDegrees), id);

                CombatWeaponFeelProfile brake = CombatImpactRules.GetWeaponFeelProfile(id, WeaponAttachmentFlags.MuzzleBrake);
                Assert.That(brake.IsSuppressed, Is.False, id);
                Assert.That(brake.HasMuzzleBrakeJets, Is.True, id);
                Assert.That(brake.MuzzleFlashScale, Is.EqualTo(baseProfile.MuzzleFlashScale * 1.20f).Within(0.001f), id);
                Assert.That(brake.CameraKickPitchDegrees, Is.LessThan(baseProfile.CameraKickPitchDegrees), id);
            }
        }

        [Test]
        public void ClassifySurfaceFromNames_MapsMaterialsObjectsTagsAndTerrainDeterministically()
        {
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Concrete", "Wall", "Untagged", true), Is.EqualTo(CombatSurfaceType.DirtFoliage));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Steel_Plate", "Prop_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Gunmetal", "Barrel_02", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "PoliceCar_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Fence_Chainlink", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "StreetSign_03", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));

            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Wood_Oak", "Prop", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Fence_Wood_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Oak_Tree_Trunk", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "WoodenDoor", "Untagged", false), Is.EqualTo(CombatSurfaceType.Wood));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "SteelDoor_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.Metal));

            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Bush_Hedge_02", "Untagged", false), Is.EqualTo(CombatSurfaceType.DirtFoliage));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Mud_Ground", "Patch", "Untagged", false), Is.EqualTo(CombatSurfaceType.DirtFoliage));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "LawnGarden", "Untagged", false), Is.EqualTo(CombatSurfaceType.DirtFoliage));

            // Boundary checks: avoid false Metal matches inside Environment / Painting / Cardboard
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "Environment_Wall", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames(string.Empty, "CardboardBox_01", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Asphalt_Road", "Street", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("M_Clinker_Rust", "Facade", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(CombatImpactRules.ClassifySurfaceFromNames("UnknownMat", "UnknownObj", "Untagged", false), Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
        }

        [Test]
        public void StepBarrelHeat_AccumulatesClampsEmitsAfterSmokeAndCoolsDown()
        {
            float heat = CombatImpactRules.StepBarrelHeat(0f, 0.016f, 1, 0.16f, out bool emit1);
            Assert.That(heat, Is.EqualTo(0.16f).Within(0.001f));
            Assert.That(emit1, Is.False);

            heat = CombatImpactRules.StepBarrelHeat(heat, 0f, 1, 0.16f, out bool emit2);
            Assert.That(heat, Is.EqualTo(0.32f).Within(0.001f));
            Assert.That(emit2, Is.True);

            heat = CombatImpactRules.StepBarrelHeat(heat, 0f, 10, 0.25f, out bool emitCap);
            Assert.That(heat, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(emitCap, Is.True);

            float cooled = CombatImpactRules.StepBarrelHeat(heat, 1.0f, 0, 0.16f, out bool stillHot);
            Assert.That(cooled, Is.LessThan(1.0f));
            Assert.That(stillHot, Is.True);

            float cold = CombatImpactRules.StepBarrelHeat(cooled, 10.0f, 0, 0.16f, out bool emitCold);
            Assert.That(cold, Is.EqualTo(0f));
            Assert.That(emitCold, Is.False);
        }

        [Test]
        public void EvaluateMeleeSwingPhase_FollowsTwoPhaseWindupSnapAndRecovery()
        {
            CombatImpactRules.EvaluateMeleeSwingPhase(0f, out float arc0, out float wind0, out bool snap0);
            Assert.That(arc0, Is.EqualTo(0f));
            Assert.That(wind0, Is.EqualTo(0f));
            Assert.That(snap0, Is.False);

            CombatImpactRules.EvaluateMeleeSwingPhase(0.12f, out float arcWind, out float windMid, out bool snapWind);
            Assert.That(arcWind, Is.EqualTo(0f));
            Assert.That(windMid, Is.GreaterThan(0.5f));
            Assert.That(snapWind, Is.False);

            CombatImpactRules.EvaluateMeleeSwingPhase(0.38f, out float arcSnap, out float windSnap, out bool inSnap);
            Assert.That(inSnap, Is.True);
            Assert.That(arcSnap, Is.GreaterThan(0.8f));
            Assert.That(windSnap, Is.InRange(0f, 1f));

            CombatImpactRules.EvaluateMeleeSwingPhase(0.52f, out float arcPeak, out _, out bool snapPeak);
            Assert.That(snapPeak, Is.True);
            Assert.That(arcPeak, Is.EqualTo(1f).Within(0.0001f));

            CombatImpactRules.EvaluateMeleeSwingPhase(0.76f, out float arcRec, out float windRec, out bool snapRec);
            Assert.That(snapRec, Is.False);
            Assert.That(windRec, Is.EqualTo(0f));
            Assert.That(arcRec, Is.InRange(0.01f, 0.99f));

            CombatImpactRules.EvaluateMeleeSwingPhase(1.0f, out float arcEnd, out float windEnd, out bool snapEnd);
            Assert.That(arcEnd, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(windEnd, Is.EqualTo(0f));
            Assert.That(snapEnd, Is.False);
        }

        [Test]
        public void ClassifyHitZoneByHeight_DetectsTightHeadAndRejectsShouldersChestOrAbove()
        {
            Assert.That(CombatImpactRules.DefaultHeadRadiusMeters, Is.InRange(0.11f, 0.13f));

            // Center and tight anatomical bounds (~[1.458, 1.698] for headY=1.56, radius=0.12)
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.56f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.47f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.68f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Head));

            // Collarbone / upper chest / shoulders / far above skull MUST be Body
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.44f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.38f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.32f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(0.95f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.72f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.85f, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(float.NaN, 0f, 1.56f), Is.EqualTo(CombatHitZone.Body));

            // Fallback when invalid headCenterY is passed
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.56f, 0f, 0f), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZoneByHeight(1.38f, 0f, 0f), Is.EqualTo(CombatHitZone.Body));
        }

        [Test]
        public void ClassifyHitZone3D_AndRayFallback_RejectWideShoulderShots()
        {
            var head = new SimVector3(0f, 1.56f, 5.0f);

            Assert.That(CombatImpactRules.ClassifyHitZone3D(new SimVector3(0f, 1.56f, 4.90f), head), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatImpactRules.ClassifyHitZone3D(new SimVector3(0.08f, 1.60f, 4.96f), head), Is.EqualTo(CombatHitZone.Head));
            // Lateral shoulder / ear miss
            Assert.That(CombatImpactRules.ClassifyHitZone3D(new SimVector3(0.16f, 1.56f, 5.0f), head), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatImpactRules.ClassifyHitZone3D(new SimVector3(0f, 1.40f, 5.0f), head), Is.EqualTo(CombatHitZone.Body));

            // Legacy capsule ray fallback: centered shot hitting front capsule surface (z=4.69) still registers Head
            var origin = new SimVector3(0f, 1.56f, 0f);
            Assert.That(
                CombatImpactRules.ClassifyHitZoneWithRayFallback(
                    new SimVector3(0f, 1.56f, 4.69f), 0f, head, CombatImpactRules.DefaultHeadRadiusMeters, origin, new SimVector3(0f, 0f, 1f)),
                Is.EqualTo(CombatHitZone.Head));

            // Shoulder shot at same height (x=0.22) MUST register Body
            Assert.That(
                CombatImpactRules.ClassifyHitZoneWithRayFallback(
                    new SimVector3(0.22f, 1.56f, 4.78f), 0f, head, CombatImpactRules.DefaultHeadRadiusMeters, new SimVector3(0.22f, 1.56f, 0f), new SimVector3(0f, 0f, 1f)),
                Is.EqualTo(CombatHitZone.Body));

            // Upper chest shot (y=1.38) MUST register Body
            Assert.That(
                CombatImpactRules.ClassifyHitZoneWithRayFallback(
                    new SimVector3(0f, 1.38f, 4.69f), 0f, head, CombatImpactRules.DefaultHeadRadiusMeters, new SimVector3(0f, 1.38f, 0f), new SimVector3(0f, 0f, 1f)),
                Is.EqualTo(CombatHitZone.Body));
        }

        [Test]
        public void IsWithinMeleeSurfaceRange_HandlesPointBlankSurfaceReachSlopesAndBackArc()
        {
            var foot = new SimVector3(0f, 0f, 0f);
            var fwd = new SimVector3(0f, 0f, 1f);

            // Edge of knife reach (1.85m): center at 2.05m is outside pivot check, but collider surface at 1.75m IS in range
            Assert.That(
                CombatImpactRules.IsWithinMeleeSurfaceRange(
                    foot, fwd, 1.85f, new SimVector3(0f, 1.0f, 1.75f), new SimVector3(0f, 0f, 2.05f), 0f, 0.25f, out float surfDist),
                Is.True);
            Assert.That(surfDist, Is.EqualTo(1.75f).Within(0.001f));

            // Point-blank overlapping enemy even slightly off-axis
            Assert.That(
                CombatImpactRules.IsWithinMeleeSurfaceRange(
                    foot, fwd, 1.85f, new SimVector3(0.1f, 1.0f, 0.05f), new SimVector3(0.35f, 0f, -0.1f), 0f, 0.25f, out _),
                Is.True);

            // Enemy behind player's back (center distance 1.0m >= closeRangeMeters 0.70m, surface 0.65m) MUST be rejected
            Assert.That(
                CombatImpactRules.IsWithinMeleeSurfaceRange(
                    foot, fwd, 2.4f, new SimVector3(0f, 1.0f, -0.65f), new SimVector3(0f, 0f, -1.0f), 0f, 0.25f, out _),
                Is.False);

            // Enemy on another floor (deltaY = 3.2m) MUST be rejected
            Assert.That(
                CombatImpactRules.IsWithinMeleeSurfaceRange(
                    foot, fwd, 2.4f, new SimVector3(0f, 3.2f, 1.2f), new SimVector3(0f, 3.2f, 1.5f), 3.2f, 0.25f, out _),
                Is.False);

            // Enemy on moderate stairs / slope (deltaY = 1.1m) MUST be hit
            Assert.That(
                CombatImpactRules.IsWithinMeleeSurfaceRange(
                    foot, fwd, 2.4f, new SimVector3(0f, 1.1f, 1.4f), new SimVector3(0f, 1.1f, 1.7f), 1.1f, 0.25f, out _),
                Is.True);
        }
    }
}
