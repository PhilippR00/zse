using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class WeaponBallisticsAndModdingEditModeTests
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
        public void BallisticsRules_ZeroingDropFalloffAndSegmentContinuity_Hold()
        {
            // Zeroing: drop == 0 at d == 0 and d == zeroingRange, positive arc in between, negative quadratic drop beyond
            Assert.That(BallisticsRules.EvaluateDropMeters(0f, 920f, 1.0f, 100f), Is.EqualTo(0f).Within(0.00001f));
            Assert.That(BallisticsRules.EvaluateDropMeters(100f, 920f, 1.0f, 100f), Is.EqualTo(0f).Within(0.00001f));
            Assert.That(BallisticsRules.EvaluateDropMeters(50f, 920f, 1.0f, 100f), Is.GreaterThan(0f));
            Assert.That(BallisticsRules.EvaluateDropMeters(200f, 920f, 1.0f, 100f), Is.LessThan(0f));

            // Quadratic drop growth without zeroing
            float drop50 = BallisticsRules.EvaluateDropMeters(50f, 360f, 1.0f, 0f);
            float drop100 = BallisticsRules.EvaluateDropMeters(100f, 360f, 1.0f, 0f);
            Assert.That(drop50, Is.LessThan(0f));
            Assert.That(drop100, Is.EqualTo(drop50 * 4.0f).Within(0.0001f));

            // Steeper curvature for slower v0 (9mm 360 m/s vs .308 AWP 920 m/s)
            float drop9mmAt120 = BallisticsRules.EvaluateDropMeters(120f, 360f, 1.0f, 0f);
            float drop308At120 = BallisticsRules.EvaluateDropMeters(120f, 920f, 1.0f, 0f);
            Assert.That(Math.Abs(drop9mmAt120), Is.GreaterThan(Math.Abs(drop308At120) * 5.0f));

            // Damage falloff: 100% up to effectiveRange, monotonic drop to minFalloff at maxBallisticRange, always >= 1
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(112, 0f, 260f, 580f, 0.55f), Is.EqualTo(112));
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(112, 260f, 260f, 580f, 0.55f), Is.EqualTo(112));

            int prevDmg = 112;
            for (float d = 260f; d <= 580f; d += 20f)
            {
                int dmg = BallisticsRules.EvaluateDamageAtDistance(112, d, 260f, 580f, 0.55f);
                Assert.That(dmg, Is.LessThanOrEqualTo(prevDmg));
                Assert.That(dmg, Is.GreaterThanOrEqualTo(1));
                prevDmg = dmg;
            }
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(112, 580f, 260f, 580f, 0.55f), Is.EqualTo(62)); // Round(112 * 0.55) = 61.6 -> 62
            Assert.That(BallisticsRules.EvaluateDamageAtDistance(1, 900f, 10f, 50f, 0.05f), Is.EqualTo(1));

            // Parabola segment continuity: seg[i].end == seg[i + 1].start
            var origin = new SimVector3(2f, 1.6f, -3f);
            var forward = new SimVector3(0f, 0f, 1f);
            float maxRange = 420f;
            float segLen = BallisticsRules.GetRecommendedSegmentLengthMeters(maxRange, 760f);
            int segCount = BallisticsRules.GetSegmentCount(maxRange, segLen);
            Assert.That(segCount, Is.GreaterThan(1));

            SimVector3 prevEnd = origin;
            for (int s = 0; s < segCount; s++)
            {
                float d0 = s * segLen;
                float d1 = Math.Min(maxRange, (s + 1) * segLen);
                BallisticsRules.SampleBallisticSegment(origin, forward, d0, d1, 760f, 1.0f, 100f, out SimVector3 p0, out SimVector3 p1);
                Assert.That(p0.X, Is.EqualTo(prevEnd.X).Within(0.0001f));
                Assert.That(p0.Y, Is.EqualTo(prevEnd.Y).Within(0.0001f));
                Assert.That(p0.Z, Is.EqualTo(prevEnd.Z).Within(0.0001f));
                prevEnd = p1;
            }
            Assert.That(prevEnd.Z, Is.EqualTo(origin.Z + maxRange).Within(0.0001f));
        }

        [Test]
        public void WeaponsJsonAndDefaults_HaveFullParityFor14Weapons5CalibersAnd12Mods()
        {
            string weaponsJsonPath = FindDataFilePath("weapons.json");
            Assert.That(File.Exists(weaponsJsonPath), Is.True, $"Missing {weaponsJsonPath}");
            Assert.That(WeaponCatalogConfig.TryFromJson(File.ReadAllText(weaponsJsonPath), out WeaponCatalogConfig jsonCatalog, out string err),
                Is.True, err);

            WeaponCatalogConfig defCatalog = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            Assert.That(jsonCatalog.Weapons.Count, Is.EqualTo(14));
            Assert.That(defCatalog.Weapons.Count, Is.EqualTo(14));
            Assert.That(jsonCatalog.GetWeaponsBySlot(ActiveWeaponSlot.Melee).Count, Is.EqualTo(8));
            Assert.That(jsonCatalog.GetWeaponsBySlot(ActiveWeaponSlot.Firearm).Count, Is.EqualTo(6));
            Assert.That(jsonCatalog.Attachments.Count, Is.EqualTo(12));
            Assert.That(defCatalog.Attachments.Count, Is.EqualTo(12));

            string[] calibers = { "ammo_9mm", "ammo_12g", "ammo_556", "ammo_762", "ammo_308" };
            for (int c = 0; c < calibers.Length; c++)
            {
                Assert.That(itemsCfg.TryGetItem(calibers[c], out ItemDefinition ammoDef), Is.True, $"Missing caliber '{calibers[c]}'.");
                Assert.That(ammoDef.Category, Is.EqualTo(ItemCategory.Ammo));
            }

            for (int i = 0; i < defCatalog.Weapons.Count; i++)
            {
                WeaponDefinition dw = defCatalog.Weapons[i];
                Assert.That(jsonCatalog.TryGetWeapon(dw.WeaponId, out WeaponDefinition jw), Is.True, $"Missing JSON weapon '{dw.WeaponId}'.");
                Assert.That(itemsCfg.TryGetItem(dw.WeaponId, out _), Is.True, $"Missing item def for '{dw.WeaponId}'.");
                Assert.That(jw.Damage, Is.EqualTo(dw.Damage), dw.WeaponId);
                Assert.That(jw.MagazineCapacity, Is.EqualTo(dw.MagazineCapacity), dw.WeaponId);
                Assert.That(jw.RangeMeters, Is.EqualTo(dw.RangeMeters).Within(0.001f), dw.WeaponId);
                Assert.That(jw.EffectiveRangeMeters, Is.EqualTo(dw.EffectiveRangeMeters).Within(0.001f), dw.WeaponId);
                Assert.That(jw.MaxBallisticRangeMeters, Is.EqualTo(dw.MaxBallisticRangeMeters).Within(0.001f), dw.WeaponId);
                Assert.That(jw.MuzzleVelocityMps, Is.EqualTo(dw.MuzzleVelocityMps).Within(0.001f), dw.WeaponId);
                Assert.That(jw.ZeroingRangeMeters, Is.EqualTo(dw.ZeroingRangeMeters).Within(0.001f), dw.WeaponId);
                Assert.That(jw.MinDamageFalloffMultiplier, Is.EqualTo(dw.MinDamageFalloffMultiplier).Within(0.001f), dw.WeaponId);
                Assert.That(jw.SupportedAttachments, Is.EqualTo(dw.SupportedAttachments), dw.WeaponId);
            }

            for (int i = 0; i < defCatalog.Attachments.Count; i++)
            {
                WeaponAttachmentDefinition da = defCatalog.Attachments[i];
                Assert.That(jsonCatalog.TryGetAttachmentByItemId(da.ItemId, out WeaponAttachmentDefinition ja), Is.True, $"Missing JSON mod '{da.ItemId}'.");
                Assert.That(itemsCfg.TryGetItem(da.ItemId, out ItemDefinition itemDef), Is.True, $"Missing item def for mod '{da.ItemId}'.");
                Assert.That(itemDef.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
                Assert.That(ja.Flag, Is.EqualTo(da.Flag), da.ItemId);
                Assert.That(ja.ModSlot, Is.EqualTo(da.ModSlot), da.ItemId);
                Assert.That(ja.WeightKg, Is.EqualTo(da.WeightKg).Within(0.001f), da.ItemId);
                Assert.That(ja.AdsZoomFovDropDegrees, Is.EqualTo(da.AdsZoomFovDropDegrees).Within(0.001f), da.ItemId);
                Assert.That(ja.CrouchRecoilMultiplier, Is.EqualTo(da.CrouchRecoilMultiplier).Within(0.001f), da.ItemId);
                Assert.That(ja.CrouchSpreadMultiplier, Is.EqualTo(da.CrouchSpreadMultiplier).Within(0.001f), da.ItemId);
                Assert.That(ja.ArmStaminaCostMultiplier, Is.EqualTo(da.ArmStaminaCostMultiplier).Within(0.001f), da.ItemId);
            }

            // Explicit spec check for 7.62 SKS and .308 AWP
            WeaponStatsSnapshot sksBase = jsonCatalog.BuildWeaponStatsSnapshot("gun_dmr_sks");
            WeaponStatsSnapshot sksExt = jsonCatalog.BuildWeaponStatsSnapshot("gun_dmr_sks", WeaponAttachmentFlags.ExtendedMagazine);
            Assert.That(sksBase.Damage, Is.EqualTo(68));
            Assert.That(sksBase.MagazineCapacity, Is.EqualTo(10));
            Assert.That(sksExt.MagazineCapacity, Is.EqualTo(15));
            Assert.That(sksBase.EffectiveRangeMeters, Is.EqualTo(165.0f).Within(0.001f));
            Assert.That(sksBase.MaxBallisticRangeMeters, Is.EqualTo(420.0f).Within(0.001f));
            Assert.That(sksBase.MuzzleVelocityMps, Is.EqualTo(760.0f).Within(0.001f));

            WeaponStatsSnapshot awpBase = jsonCatalog.BuildWeaponStatsSnapshot("gun_sniper_308");
            WeaponStatsSnapshot awpExt = jsonCatalog.BuildWeaponStatsSnapshot("gun_sniper_308", WeaponAttachmentFlags.ExtendedMagazine);
            Assert.That(awpBase.Damage, Is.EqualTo(112));
            Assert.That(awpBase.MagazineCapacity, Is.EqualTo(5));
            Assert.That(awpExt.MagazineCapacity, Is.EqualTo(8));
            Assert.That(awpBase.EffectiveRangeMeters, Is.EqualTo(260.0f).Within(0.001f));
            Assert.That(awpBase.MaxBallisticRangeMeters, Is.EqualTo(580.0f).Within(0.001f));
            Assert.That(awpBase.MuzzleVelocityMps, Is.EqualTo(920.0f).Within(0.001f));
        }

        [Test]
        public void AtomicModSlotExclusivity_SwapsAllSlotsEvenWhenStashIsFull()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), catalog);
            PlayerProfileState profile = session.Profile;

            profile.AddToStash("gun_sniper_308", 1);
            profile.AddToStash("gun_carbine_556", 1);
            profile.AddToStash("gun_dmr_sks", 1);
            profile.AddToStash("mod_red_dot", 1);
            profile.AddToStash("mod_scope_6x", 1);
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_muzzle_brake", 1);
            profile.AddToStash("mod_extended_mag", 1);
            profile.AddToStash("mod_quick_mag", 1);
            profile.AddToStash("mod_tactical_light", 1);
            profile.AddToStash("mod_laser_sight", 1);
            profile.AddToStash("mod_vertical_grip", 1);
            profile.AddToStash("mod_bipod", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_sniper_308").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_carbine_556").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_light").Succeeded, Is.True);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_dmr_sks").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_vertical_grip").Succeeded, Is.True);

            // Issue #198: Stash is unlimited; verify atomic mod swaps remain clean even with 150+ items in Stash.
            for (int i = 0; i < 150; i++)
            {
                Assert.That(profile.TryAddToStashAtomic("melee_combat_knife", 1), Is.True);
            }
            Assert.That(profile.StashGrid.IsUnlimitedList, Is.True);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_sniper_308").Succeeded, Is.True);
            AssertSwap(session, "mod_scope_6x", "mod_red_dot", WeaponAttachmentFlags.OpticSlotMask, WeaponAttachmentFlags.Scope6x);
            AssertSwap(session, "mod_muzzle_brake", "mod_suppressor", WeaponAttachmentFlags.MuzzleSlotMask, WeaponAttachmentFlags.MuzzleBrake);
            AssertSwap(session, "mod_suppressor", "mod_muzzle_brake", WeaponAttachmentFlags.MuzzleSlotMask, WeaponAttachmentFlags.Suppressor);
            AssertSwap(session, "mod_quick_mag", "mod_extended_mag", WeaponAttachmentFlags.MagazineSlotMask, WeaponAttachmentFlags.QuickMag);
            AssertSwap(session, "mod_extended_mag", "mod_quick_mag", WeaponAttachmentFlags.MagazineSlotMask, WeaponAttachmentFlags.ExtendedMagazine);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_carbine_556").Succeeded, Is.True);
            AssertSwap(session, "mod_laser_sight", "mod_tactical_light", WeaponAttachmentFlags.RailSlotMask, WeaponAttachmentFlags.LaserSight);
            AssertSwap(session, "mod_tactical_light", "mod_laser_sight", WeaponAttachmentFlags.RailSlotMask, WeaponAttachmentFlags.TacticalLight);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_dmr_sks").Succeeded, Is.True);
            AssertSwap(session, "mod_bipod", "mod_vertical_grip", WeaponAttachmentFlags.UnderbarrelSlotMask, WeaponAttachmentFlags.Bipod);
            AssertSwap(session, "mod_vertical_grip", "mod_bipod", WeaponAttachmentFlags.UnderbarrelSlotMask, WeaponAttachmentFlags.VerticalGrip);
        }

        [Test]
        public void IncompatibleMods_AreRejectedWithoutConsumingItem()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), catalog);
            PlayerProfileState profile = session.Profile;

            profile.AddToStash("gun_shotgun_12g", 1);
            profile.AddToStash("gun_smg_9mm", 1);
            profile.AddToStash("mod_scope_6x", 1);
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_bipod", 1);

            // Pistol (default): no Scope6x
            WeaponModdingActionResult pistolScope = session.TryAttachMod("mod_scope_6x");
            Assert.That(pistolScope.Succeeded, Is.False);
            Assert.That(pistolScope.FailureReason, Is.EqualTo(WeaponModFailureReason.ModIncompatibleWithWeapon));
            Assert.That(profile.Stash.GetCount("mod_scope_6x"), Is.EqualTo(1));

            // Shotgun: no Suppressor
            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_shotgun_12g").Succeeded, Is.True);
            WeaponModdingActionResult shotgunSup = session.TryAttachMod("mod_suppressor");
            Assert.That(shotgunSup.Succeeded, Is.False);
            Assert.That(shotgunSup.FailureReason, Is.EqualTo(WeaponModFailureReason.ModIncompatibleWithWeapon));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));

            // SMG: no Bipod
            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_smg_9mm").Succeeded, Is.True);
            WeaponModdingActionResult smgBipod = session.TryAttachMod("mod_bipod");
            Assert.That(smgBipod.Succeeded, Is.False);
            Assert.That(smgBipod.FailureReason, Is.EqualTo(WeaponModFailureReason.ModIncompatibleWithWeapon));
            Assert.That(profile.Stash.GetCount("mod_bipod"), Is.EqualTo(1));
        }

        [Test]
        public void PlayerCombatState_BipodCrouchBonusAndTacticalStockArmStamina_ApplyCleanly()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            WeaponStatsSnapshot baseAwp = catalog.BuildWeaponStatsSnapshot("gun_sniper_308", WeaponAttachmentFlags.None);
            WeaponStatsSnapshot stockBipodAwp = catalog.BuildWeaponStatsSnapshot("gun_sniper_308", WeaponAttachmentFlags.Bipod | WeaponAttachmentFlags.TacticalStock);

            Assert.That(stockBipodAwp.ArmStaminaCost, Is.EqualTo(baseAwp.ArmStaminaCost * 0.85f).Within(0.01f));
            Assert.That(stockBipodAwp.CrouchSpreadMultiplier, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(stockBipodAwp.CrouchRecoilMultiplier, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(stockBipodAwp.CrouchBloomMultiplier, Is.EqualTo(0.50f).Within(0.001f));

            var loadout = new ActiveRaidLoadout(
                "melee_crowbar",
                "gun_sniper_308",
                2,
                itemsCfg,
                ammoItemId: "ammo_308",
                firearmAttachments: WeaponAttachmentFlags.Bipod | WeaponAttachmentFlags.TacticalStock);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_308", 10), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, weaponCatalog: catalog);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            float standSpread = combat.GetEffectiveSpreadDegrees(1.0f, isCrouching: false);
            float crouchSpread = combat.GetEffectiveSpreadDegrees(1.0f, isCrouching: true);
            Assert.That(crouchSpread, Is.EqualTo(standSpread * 0.50f).Within(0.001f));

            float standRecoil = combat.GetEffectiveRecoilScale(1.0f, isCrouching: false);
            float crouchRecoil = combat.GetEffectiveRecoilScale(1.0f, isCrouching: true);
            Assert.That(crouchRecoil, Is.EqualTo(standRecoil * 0.55f).Within(0.001f));

            var combatBase = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var baseLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_sniper_308", 2, itemsCfg, ammoItemId: "ammo_308");
            Assert.That(baseLoadout.TryAddInitialBackpackItem("ammo_308", 10), Is.True);
            combatBase.ResetFromRaidLoadout(baseLoadout, weaponCatalog: catalog);
            Assert.That(combatBase.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            float staminaBeforeStock = combat.CurrentCombatStamina;
            float staminaBeforeBase = combatBase.CurrentCombatStamina;
            Assert.That(combat.TryAttack(SimVector3.Zero, new NoiseEventBus(), isCrouching: true).Succeeded, Is.True);
            Assert.That(combatBase.TryAttack(SimVector3.Zero, new NoiseEventBus(), isCrouching: false).Succeeded, Is.True);
            float spentStock = staminaBeforeStock - combat.CurrentCombatStamina;
            float spentBase = staminaBeforeBase - combatBase.CurrentCombatStamina;
            Assert.That(spentStock, Is.LessThan(spentBase));
            Assert.That(spentStock, Is.EqualTo(spentBase * 0.85f).Within(0.05f));
        }

        [Test]
        public void SaveV5_HighBitAttachmentFlags_RoundTripLosslessly()
        {
            WeaponAttachmentFlags highMask =
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.Bipod |
                WeaponAttachmentFlags.TacticalStock |
                WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.MuzzleBrake;

            var record = new ProfileSaveRecord
            {
                ProfileId = "highbits_awp",
                DisplayName = "SniperV5",
                SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion,
                CreatedUtc = "2026-12-20T12:00:00Z",
                LastPlayedUtc = "2026-12-20T12:00:00Z",
                Credits = 2500,
                Stash = new List<ItemStack> { new ItemStack("gun_sniper_308", 1) },
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData("gun_sniper_308", 1, 0, 0, false, highMask)
                },
                LastLoadout = new LoadoutSelection(
                    takeMelee: true,
                    takeFirearm: true,
                    ammoCount: 10,
                    putAntidoteInSecureContainer: false,
                    bandageCount: 1,
                    medkitCount: 0,
                    foodCount: 1,
                    waterCount: 1,
                    meleeWeaponId: "melee_crowbar",
                    firearmWeaponId: "gun_sniper_308",
                    ammoItemId: "ammo_308",
                    firearmAttachments: highMask)
            };

            string json = ProfileSaveSerializer.SerializeProfile(record);
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord loaded, out string err), Is.True, err);
            Assert.That(loaded.LastLoadout.FirearmAttachments, Is.EqualTo(highMask));
            Assert.That(loaded.StashGridPlacements[0].Attachments, Is.EqualTo(highMask));
        }

        private static void AssertSwap(
            HubRaidSession session,
            string attachItemId,
            string expectedReturnedItemId,
            WeaponAttachmentFlags slotMask,
            WeaponAttachmentFlags expectedFlag)
        {
            WeaponModdingActionResult res = session.TryAttachMod(attachItemId);
            Assert.That(res.Succeeded, Is.True, $"Failed swapping '{attachItemId}': {res.MessageDe}");
            Assert.That(res.ReturnedModItemIds, Is.EqualTo(new[] { expectedReturnedItemId }));
            Assert.That(session.Profile.EquippedFirearmAttachments & slotMask, Is.EqualTo(expectedFlag));
            Assert.That(session.Profile.Stash.GetCount(expectedReturnedItemId), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount(attachItemId), Is.EqualTo(0));
        }
    }
}
