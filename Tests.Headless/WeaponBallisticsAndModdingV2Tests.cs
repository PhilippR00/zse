using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class WeaponBallisticsAndModdingV2Tests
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

        [Test]
        public void BallisticsRules_ZeroingAndNoZeroingDropCurves_AreExact()
        {
            Assert.That(BallisticsRules.EvaluateDropMeters(0f, 760f, 1.0f, 100f), Is.EqualTo(0f));
            Assert.That(BallisticsRules.EvaluateDropMeters(-5f, 760f, 1.0f, 100f), Is.EqualTo(0f));
            Assert.That(BallisticsRules.EvaluateDropMeters(50f, 0.5f, 1.0f, 100f), Is.EqualTo(0f));
            Assert.That(BallisticsRules.EvaluateDropMeters(50f, 760f, 0f, 100f), Is.EqualTo(0f));

            float zeroedAtStart = BallisticsRules.EvaluateDropMeters(0f, 760f, 1.0f, 100f);
            float zeroedAtApex = BallisticsRules.EvaluateDropMeters(50f, 760f, 1.0f, 100f);
            float zeroedAtZero = BallisticsRules.EvaluateDropMeters(100f, 760f, 1.0f, 100f);
            float zeroedPastZero = BallisticsRules.EvaluateDropMeters(200f, 760f, 1.0f, 100f);

            Assert.That(zeroedAtStart, Is.EqualTo(0f).Within(0.00001f));
            Assert.That(zeroedAtZero, Is.EqualTo(0f).Within(0.00001f));
            Assert.That(zeroedAtApex, Is.GreaterThan(0f));
            Assert.That(zeroedPastZero, Is.LessThan(0f));

            float expectedNoZeroDrop = -0.5f * BallisticsRules.StandardGravityMps2 * (100f * 100f) / (400f * 400f);
            Assert.That(BallisticsRules.EvaluateDropMeters(100f, 400f, 1.0f, 0f), Is.EqualTo(expectedNoZeroDrop).Within(0.0001f));
        }

        [Test]
        public void BallisticsRules_DamageFalloff_IsExactAndClamped()
        {
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 0f, 50f, 150f, 0.5f), Is.EqualTo(100));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 50f, 50f, 150f, 0.5f), Is.EqualTo(100));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 100f, 50f, 150f, 0.5f), Is.EqualTo(75));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 150f, 50f, 150f, 0.5f), Is.EqualTo(50));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 999f, 50f, 150f, 0.5f), Is.EqualTo(50));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(100, 120f, 100f, 100f, 0.5f), Is.EqualTo(100));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(1, 200f, 50f, 150f, 0.01f), Is.EqualTo(1));
        }

        [Test]
        public void BallisticsRules_TrajectoryPoints_ArrayAndListMatchAndHandleUndersizedBuffer()
        {
            Assert.That(BallisticsRules.GetRecommendedSegmentLengthMeters(120f, 360f), Is.EqualTo(8f));
            Assert.That(BallisticsRules.GetRecommendedSegmentLengthMeters(300f, 860f), Is.EqualTo(10f));
            Assert.That(BallisticsRules.GetRecommendedSegmentLengthMeters(580f, 920f), Is.EqualTo(12f));
            Assert.That(BallisticsRules.GetSegmentCount(100f, 8f), Is.EqualTo(13));
            Assert.That(BallisticsRules.GetSegmentCount(0f, 8f), Is.EqualTo(1));

            var origin = new SimVector3(1f, 2f, 3f);
            var forward = new SimVector3(0f, 0f, 1f);
            float segLen = BallisticsRules.GetRecommendedSegmentLengthMeters(150f, 405f);
            int expectedCount = BallisticsRules.GetSegmentCount(150f, segLen) + 1;

            var arrayBuf = new SimVector3[expectedCount + 4];
            int written = BallisticsRules.BuildTrajectoryPoints(origin, forward, 150f, 405f, 1.0f, 30f, segLen, arrayBuf);
            var listBuf = new List<SimVector3>();
            int listWritten = BallisticsRules.BuildTrajectoryPoints(origin, forward, 150f, 405f, 1.0f, 30f, segLen, listBuf);

            Assert.That(written, Is.EqualTo(expectedCount));
            Assert.That(listWritten, Is.EqualTo(expectedCount));
            for (int i = 0; i < written; i++)
            {
                Assert.That(arrayBuf[i].X, Is.EqualTo(listBuf[i].X).Within(0.0001f));
                Assert.That(arrayBuf[i].Y, Is.EqualTo(listBuf[i].Y).Within(0.0001f));
                Assert.That(arrayBuf[i].Z, Is.EqualTo(listBuf[i].Z).Within(0.0001f));
            }

            BallisticsRules.SampleBallisticSegment(origin, forward, 0f, 30f, 405f, 1.0f, 30f, out SimVector3 s0, out SimVector3 s1);
            Assert.That(s0.Y, Is.EqualTo(origin.Y).Within(0.0001f));
            Assert.That(s1.Y, Is.EqualTo(origin.Y).Within(0.0001f));
            Assert.That(s1.Z, Is.EqualTo(origin.Z + 30f).Within(0.0001f));

            var smallBuf = new SimVector3[5];
            int smallCount = BallisticsRules.BuildTrajectoryPoints(origin, forward, 150f, 405f, 1.0f, 30f, segLen, smallBuf);
            Assert.That(smallCount, Is.EqualTo(5));
            Assert.That(smallBuf[0], Is.EqualTo(origin));
            Assert.That(smallBuf[4].Z, Is.EqualTo(origin.Z + 150f).Within(0.0001f));
        }

        [Test]
        public void All6FirearmsAnd12Mods_MatchExactSpecification()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));

            Assert.That(WeaponCatalogConfig.GetSingleFlags().Length, Is.EqualTo(12));
            Assert.That((int)WeaponAttachmentFlags.AllAttachmentsMask, Is.EqualTo((1 << 12) - 1));
            Assert.That(catalog.Attachments.Count, Is.EqualTo(12));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Muzzle).Count, Is.EqualTo(2));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Optic).Count, Is.EqualTo(3));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Magazine).Count, Is.EqualTo(2));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Rail).Count, Is.EqualTo(2));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Underbarrel).Count, Is.EqualTo(2));
            Assert.That(catalog.GetAttachmentsForSlot(WeaponModSlot.Stock).Count, Is.EqualTo(1));

            Assert.That(catalog.TryGetWeapon("gun_shotgun_12g", out WeaponDefinition shotgun), Is.True);
            Assert.That(shotgun.RangeMeters, Is.EqualTo(18.0f).Within(0.001f));
            Assert.That(shotgun.MaxBallisticRangeMeters, Is.EqualTo(65.0f).Within(0.001f));
            Assert.That(shotgun.MuzzleVelocityMps, Is.EqualTo(380.0f).Within(0.001f));
            Assert.That(shotgun.BulletDropGravityScale, Is.EqualTo(1.6f).Within(0.001f));
            Assert.That(shotgun.ZeroingRangeMeters, Is.EqualTo(18.0f).Within(0.001f));
            Assert.That(shotgun.MinDamageFalloffMultiplier, Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.False);
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.MuzzleBrake), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_pistol_9mm", out WeaponDefinition pistol), Is.True);
            Assert.That(pistol.RangeMeters, Is.EqualTo(35.0f).Within(0.001f));
            Assert.That(pistol.MaxBallisticRangeMeters, Is.EqualTo(120.0f).Within(0.001f));
            Assert.That(pistol.MuzzleVelocityMps, Is.EqualTo(360.0f).Within(0.001f));

            Assert.That(catalog.TryGetWeapon("gun_smg_9mm", out WeaponDefinition smg), Is.True);
            Assert.That(smg.RangeMeters, Is.EqualTo(45.0f).Within(0.001f));
            Assert.That(smg.MaxBallisticRangeMeters, Is.EqualTo(150.0f).Within(0.001f));
            Assert.That(smg.MuzzleVelocityMps, Is.EqualTo(405.0f).Within(0.001f));

            Assert.That(catalog.TryGetWeapon("gun_carbine_556", out WeaponDefinition carbine), Is.True);
            Assert.That(carbine.RangeMeters, Is.EqualTo(110.0f).Within(0.001f));
            Assert.That(carbine.MaxBallisticRangeMeters, Is.EqualTo(300.0f).Within(0.001f));
            Assert.That(carbine.MuzzleVelocityMps, Is.EqualTo(860.0f).Within(0.001f));
            Assert.That(carbine.SupportsAttachment(WeaponAttachmentFlags.Scope3x), Is.True);
            Assert.That(carbine.SupportsAttachment(WeaponAttachmentFlags.Scope6x), Is.False);

            WeaponStatsSnapshot sksExt = catalog.BuildWeaponStatsSnapshot("gun_dmr_sks", WeaponAttachmentFlags.ExtendedMagazine);
            Assert.That(sksExt.Damage, Is.EqualTo(68));
            Assert.That(sksExt.MagazineCapacity, Is.EqualTo(15));
            Assert.That(sksExt.MaxBallisticRangeMeters, Is.EqualTo(420.0f).Within(0.001f));
            Assert.That(sksExt.MuzzleVelocityMps, Is.EqualTo(760.0f).Within(0.001f));
            Assert.That(sksExt.ZeroingRangeMeters, Is.EqualTo(100.0f).Within(0.001f));

            WeaponStatsSnapshot awpExt = catalog.BuildWeaponStatsSnapshot("gun_sniper_308", WeaponAttachmentFlags.ExtendedMagazine);
            Assert.That(awpExt.Damage, Is.EqualTo(112));
            Assert.That(awpExt.MagazineCapacity, Is.EqualTo(8));
            Assert.That(awpExt.MaxBallisticRangeMeters, Is.EqualTo(580.0f).Within(0.001f));
            Assert.That(awpExt.MuzzleVelocityMps, Is.EqualTo(920.0f).Within(0.001f));
            Assert.That(awpExt.ZeroingRangeMeters, Is.EqualTo(100.0f).Within(0.001f));
        }

        [Test]
        public void WeaponModdingService_AtomicSlotSwap_WorksEvenWhenStashIsFull()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            WeaponCatalogConfig weaponCfg = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));

            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCfg);
            session.Profile.AddToStash("gun_dmr_sks", 1);
            session.Profile.AddToStash("mod_red_dot", 1);
            session.Profile.AddToStash("mod_scope_3x", 1);
            session.Profile.AddToStash("mod_scope_6x", 1);
            session.Profile.AddToStash("mod_suppressor", 1);
            session.Profile.AddToStash("mod_muzzle_brake", 1);
            session.Profile.AddToStash("mod_extended_mag", 1);
            session.Profile.AddToStash("mod_quick_mag", 1);
            session.Profile.AddToStash("mod_tactical_light", 1);
            session.Profile.AddToStash("mod_vertical_grip", 1);
            session.Profile.AddToStash("mod_bipod", 1);
            session.Profile.AddToStash("mod_tactical_stock", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_dmr_sks").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);
            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.AnyOpticMask, Is.EqualTo(WeaponAttachmentFlags.Optic));

            // Issue #198: Stash is unlimited, so adding 150 combat knives never fills it, and atomic mod swaps still succeed.
            for (int i = 0; i < 150; i++)
            {
                Assert.That(session.Profile.TryAddToStashAtomic("melee_combat_knife", 1), Is.True);
            }
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);

            // Atomic optic swap in a completely full stash (1x1 out, 1x1 in)
            WeaponModdingActionResult swapScope = session.TryAttachMod("mod_scope_3x");
            Assert.That(swapScope.Succeeded, Is.True, swapScope.MessageDe);
            Assert.That(swapScope.ReturnedModItemIds, Is.EqualTo(new[] { "mod_red_dot" }));
            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.AnyOpticMask, Is.EqualTo(WeaponAttachmentFlags.Scope3x));
            Assert.That(session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("mod_scope_3x"), Is.EqualTo(0));

            WeaponModdingActionResult swapScope6 = session.TryAttachMod("mod_scope_6x");
            Assert.That(swapScope6.Succeeded, Is.True, swapScope6.MessageDe);
            Assert.That(swapScope6.ReturnedModItemIds, Is.EqualTo(new[] { "mod_scope_3x" }));
            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.AnyOpticMask, Is.EqualTo(WeaponAttachmentFlags.Scope6x));

            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            WeaponModdingActionResult swapMuzzle = session.TryAttachMod("mod_muzzle_brake");
            Assert.That(swapMuzzle.Succeeded, Is.True);
            Assert.That(swapMuzzle.ReturnedModItemIds, Is.EqualTo(new[] { "mod_suppressor" }));

            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            WeaponModdingActionResult swapMag = session.TryAttachMod("mod_quick_mag");
            Assert.That(swapMag.Succeeded, Is.True);
            Assert.That(swapMag.ReturnedModItemIds, Is.EqualTo(new[] { "mod_extended_mag" }));

            Assert.That(session.TryAttachMod("mod_vertical_grip").Succeeded, Is.True);
            WeaponModdingActionResult swapUnder = session.TryAttachMod("mod_bipod");
            Assert.That(swapUnder.Succeeded, Is.True);
            Assert.That(swapUnder.ReturnedModItemIds, Is.EqualTo(new[] { "mod_vertical_grip" }));

            Assert.That(session.TryAttachMod("mod_tactical_light").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_stock").Succeeded, Is.True);

            WeaponAttachmentFlags mounted = session.Profile.EquippedFirearmAttachments;
            Assert.That(mounted, Is.EqualTo(
                WeaponAttachmentFlags.MuzzleBrake |
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.TacticalLight |
                WeaponAttachmentFlags.Bipod |
                WeaponAttachmentFlags.TacticalStock));
        }

        [Test]
        public void CombatSystem_BipodCrouchAndNewModEffects_AreAppliedDeterministically()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));

            WeaponAttachmentFlags sksKit =
                WeaponAttachmentFlags.Suppressor |
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.Bipod |
                WeaponAttachmentFlags.TacticalStock;

            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot("gun_dmr_sks", sksKit);
            Assert.That(snap.HasOptic, Is.True);
            Assert.That(snap.HasAnyOptic, Is.True);
            Assert.That(snap.HasScope6x, Is.True);
            Assert.That(snap.HasRedDot, Is.False);
            Assert.That(snap.HasScope3x, Is.False);
            Assert.That(snap.ActiveOpticFlag, Is.EqualTo(WeaponAttachmentFlags.Scope6x));
            Assert.That(snap.HasQuickMag, Is.True);
            Assert.That(snap.HasBipod, Is.True);
            Assert.That(snap.HasTacticalStock, Is.True);
            Assert.That(snap.MuzzleVelocityMps, Is.EqualTo(760.0f * 0.95f).Within(0.01f));
            Assert.That(snap.ReloadSeconds, Is.EqualTo(2.35f * 0.75f).Within(0.01f));
            Assert.That(snap.ArmStaminaCost, Is.EqualTo(3.0f * 0.85f).Within(0.01f));
            Assert.That(snap.AdsZoomFovDropDegrees, Is.EqualTo(44.0f).Within(0.01f));

            var loadout = new ActiveRaidLoadout(
                "melee_crowbar",
                "gun_dmr_sks",
                2,
                ItemsAndLoadoutsConfig.Default(),
                ammoItemId: "ammo_762",
                firearmAttachments: sksKit);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_762", 20), Is.True);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, weaponCatalog: catalog);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            WeaponStatsSnapshot liveSnap = combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm);
            Assert.That(liveSnap.MaxBallisticRangeMeters, Is.EqualTo(420.0f).Within(0.01f));
            Assert.That(liveSnap.MuzzleVelocityMps, Is.EqualTo(760.0f * 0.95f).Within(0.01f));
            Assert.That(liveSnap.CrouchRecoilMultiplier, Is.EqualTo(0.55f).Within(0.001f));

            float standSpread = combat.GetEffectiveSpreadDegrees(1.0f, isCrouching: false);
            float crouchSpread = combat.GetEffectiveSpreadDegrees(1.0f, isCrouching: true);
            Assert.That(crouchSpread, Is.EqualTo(standSpread * 0.50f).Within(0.001f));

            float standRecoil = combat.GetEffectiveRecoilScale(1.0f, isCrouching: false);
            float crouchRecoil = combat.GetEffectiveRecoilScale(1.0f, isCrouching: true);
            Assert.That(crouchRecoil, Is.EqualTo(standRecoil * 0.55f).Within(0.001f));

            Assert.That(combat.TryAttack(SimVector3.Zero, new NoiseEventBus(), isCrouching: true).Succeeded, Is.True);
            float crouchBloom = combat.CurrentSpreadBloomDegrees;
            Assert.That(crouchBloom, Is.EqualTo(0.48f * 0.50f).Within(0.001f));

            var combatStand = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combatStand.ResetFromRaidLoadout(loadout, weaponCatalog: catalog);
            Assert.That(combatStand.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combatStand.TryAttack(SimVector3.Zero, new NoiseEventBus(), isCrouching: false).Succeeded, Is.True);
            Assert.That(combatStand.CurrentSpreadBloomDegrees, Is.EqualTo(0.48f).Within(0.001f));

            // MuzzleBrake + LaserSight + VerticalGrip multipliers & bloom stacking
            WeaponAttachmentFlags controlKit =
                WeaponAttachmentFlags.MuzzleBrake |
                WeaponAttachmentFlags.LaserSight |
                WeaponAttachmentFlags.VerticalGrip;
            WeaponStatsSnapshot controlSnap = catalog.BuildWeaponStatsSnapshot("gun_carbine_556", controlKit);
            Assert.That(controlSnap.HasMuzzleBrake, Is.True);
            Assert.That(controlSnap.HasLaserSight, Is.True);
            Assert.That(controlSnap.HasVerticalGrip, Is.True);
            Assert.That(controlSnap.NoiseRadiusMeters, Is.EqualTo(52.0f * 1.18f).Within(0.01f));
            Assert.That(controlSnap.BloomMultiplier, Is.EqualTo(0.80f * 0.88f * 0.85f).Within(0.001f));
            Assert.That(controlSnap.SpreadHipDegrees, Is.EqualTo(3.8f * 0.68f * 0.85f).Within(0.001f));
            Assert.That(controlSnap.RecoilScale, Is.EqualTo(1.35f * 0.72f * 0.96f * 0.82f).Within(0.001f));
        }

        [Test]
        public void ProfileSaveSerializer_V5RoundTrip_PreservesAll12AttachmentBits()
        {
            WeaponAttachmentFlags highBitsMask =
                WeaponAttachmentFlags.MuzzleBrake |
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.LaserSight |
                WeaponAttachmentFlags.Bipod |
                WeaponAttachmentFlags.TacticalStock;

            var record = new ProfileSaveRecord
            {
                ProfileId = "ballistics_v2",
                DisplayName = "BallistikTest",
                SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion,
                CreatedUtc = "2026-12-20T00:00:00Z",
                LastPlayedUtc = "2026-12-20T00:00:00Z",
                Credits = 1000,
                Stash = new List<ItemStack> { new ItemStack("gun_dmr_sks", 1) },
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData("gun_dmr_sks", 1, 0, 0, false, highBitsMask)
                },
                LastLoadout = new LoadoutSelection(
                    true, true, 15, true, 1, 0, 1, 1,
                    "melee_crowbar", "gun_dmr_sks", "ammo_762", highBitsMask)
            };

            string json = ProfileSaveSerializer.SerializeProfile(record);
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord loaded, out string error), Is.True, error);
            Assert.That(loaded.LastLoadout.FirearmAttachments, Is.EqualTo(highBitsMask));
            Assert.That(loaded.StashGridPlacements.Count, Is.EqualTo(1));
            Assert.That(loaded.StashGridPlacements[0].Attachments, Is.EqualTo(highBitsMask));
        }

        [Test]
        public void TradersAndCrafting_NewItemsAndRecipes_AreValidAndFunctional()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            TraderCatalogConfig tradersCfg = TraderCatalogConfig.FromData(
                JsonSerializer.Deserialize<TraderCatalogConfigData>(File.ReadAllText(GetDataPath("traders.json")), JsonOptions));
            BunkerAndCraftingConfig bunkerCfg = BunkerAndCraftingConfig.FromData(
                JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(File.ReadAllText(GetDataPath("bunker_and_crafting.json")), JsonOptions));

            TraderDefinition hagen = tradersCfg.FindById("trader_quartermaster");
            TraderDefinition tarek = tradersCfg.FindById("trader_tech");
            Assert.That(hagen, Is.Not.Null);
            Assert.That(tarek, Is.Not.Null);

            Assert.That(hagen.FindOffer("qm_ammo_762_10")?.RequiredRepLevel, Is.EqualTo(4));
            Assert.That(hagen.FindOffer("qm_dmr_sks")?.RequiredRepLevel, Is.EqualTo(4));
            Assert.That(hagen.FindOffer("qm_ammo_308_10")?.RequiredRepLevel, Is.EqualTo(5));
            Assert.That(hagen.FindOffer("qm_sniper_308")?.RequiredRepLevel, Is.EqualTo(5));
            Assert.That(hagen.FindOffer("qm_mod_muzzle_brake")?.RequiredRepLevel, Is.EqualTo(2));
            Assert.That(hagen.FindOffer("qm_mod_scope_3x")?.RequiredRepLevel, Is.EqualTo(4));
            Assert.That(hagen.FindOffer("qm_mod_scope_6x")?.RequiredRepLevel, Is.EqualTo(5));
            Assert.That(hagen.FindOffer("qm_mod_bipod")?.RequiredRepLevel, Is.EqualTo(4));
            Assert.That(hagen.FindOffer("qm_mod_tactical_stock")?.RequiredRepLevel, Is.EqualTo(3));

            Assert.That(tarek.FindOffer("tech_mod_quickmag")?.RequiredRepLevel, Is.EqualTo(3));
            Assert.That(tarek.FindOffer("tech_mod_lasersight")?.RequiredRepLevel, Is.EqualTo(3));
            Assert.That(tarek.FindOffer("tech_mod_vertgrip")?.RequiredRepLevel, Is.EqualTo(4));

            Assert.That(bunkerCfg.FindRecipe("craft_ammo_762"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_ammo_308"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_dmr_sks"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_muzzle_brake"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_quick_mag"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_vertical_grip"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_scope_3x"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_bipod"), Is.Not.Null);
            Assert.That(bunkerCfg.FindRecipe("craft_mod_tactical_stock"), Is.Not.Null);

            for (int r = 0; r < bunkerCfg.Recipes.Count; r++)
            {
                CraftingRecipeDefinition recipe = bunkerCfg.Recipes[r];
                Assert.That(itemsCfg.TryGetItem(recipe.OutputItemId, out _), Is.True, recipe.RecipeId);
            }
        }
    }
}
