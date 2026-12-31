using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class OvernightQaCoreRegressionTests
    {
        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId, WeaponAttachmentFlags? exactMods = null)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null &&
                    string.Equals(p.ItemId, itemId, StringComparison.Ordinal) &&
                    (!exactMods.HasValue || p.Attachments == exactMods.Value))
                {
                    return p;
                }
            }

            return null;
        }

        [Test]
        public void R3_01_R4_01_DualFirearm_MovingInactiveCaliberAmmoToSecure_DoesNotDuplicateAmmo()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);

            session.Profile.AddToStash("gun_sniper_308", 1);
            session.Profile.AddToStash("gun_pistol_9mm", 1);
            session.Profile.AddToStash("ammo_308", 5);
            session.Profile.AddToStash("ammo_9mm", 12);

            Assert.That(session.TrySelectWeaponInSlot(0, "gun_sniper_308").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_pistol_9mm").Succeeded, Is.True);

            var selection = new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: "gun_sniper_308",
                slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true,
                slot2WeaponId: "gun_pistol_9mm",
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);

            Assert.That(session.TryStartRaid(selection), Is.True);
            Assert.That(session.TryAddRaidLoot("ammo_308", 5), Is.True);
            Assert.That(session.TryAddRaidLoot("ammo_9mm", 12), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: wCat);

            // Switch to slot 1 (pistol 9mm) so sniper .308 is inactive
            Assert.That(combat.SwitchToLoadoutSlot(1), Is.True);
            Assert.That(combat.ActiveAmmoItemId, Is.EqualTo("ammo_9mm"));

            // Move all .308 ammo from backpack to secure container
            GridItemPlacement ammo308 = FindPlacement(session.CurrentRaid.BackpackGrid, "ammo_308");
            Assert.That(ammo308, Is.Not.Null);
            Assert.That(session.CurrentRaid.TryTransferBetweenGrids(ammo308.InstanceId, fromSecureContainer: false, targetX: null, targetY: null), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_308"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("ammo_308"), Is.EqualTo(5));

            // Switch back to slot 0 (.308 sniper) — must NOT still have 5 phantom rounds in magazine!
            Assert.That(combat.SwitchToLoadoutSlot(0), Is.True);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0), "Inactive firearm magazine must be clamped to backpack count when switching back.");
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));

            // Syncing remaining ammo back to loadout must NOT spawn phantom .308 rounds in backpack
            int total308 = combat.GetTotalAmmoForCaliber("ammo_308");
            session.CurrentRaid.SyncAmmoCount("ammo_308", total308);
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_308"), Is.EqualTo(0), "Phantom ammo must not be duplicated into backpack.");
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("ammo_308"), Is.EqualTo(5));
        }

        [Test]
        public void R3_02_R4_02_PackEquippedModdedWeaponToLoadout_DoesNotDuplicateAttachmentsOnReconcile()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var profile = new PlayerProfileState(iCfg);
            profile.ClearSelectedWeaponInSlot(0);
            profile.ClearSelectedWeaponInSlot(1);
            profile.Stash.Clear();
            profile.StashGrid.Clear();

            const WeaponAttachmentFlags mods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic;
            string instId = profile.AddWeaponToStashAndSelectSlot(1, "gun_pistol_9mm", mods, "ammo_9mm");
            Assert.That(instId, Is.Not.Empty);
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(mods));

            // Pack that exact equipped weapon instance into Hub Loadout Backpack
            Assert.That(profile.TryPackStashInstanceToLoadout(instId, toSecureContainer: false), Is.True);
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty, "Packing the equipped stash instance must clear the equipped slot.");
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Subsequent reconcile (e.g. from trader sale or save reload) must NOT duplicate mods into stash
            WeaponReconcileResult rec = profile.ReconcileEquippedWeaponsWithStash(wCat);
            Assert.That(rec.ReturnedModsCount, Is.EqualTo(0), "Mods stay on the packed weapon and must not be duplicated into stash.");
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));

            GridItemPlacement packed = FindPlacement(profile.LoadoutBackpackGrid, "gun_pistol_9mm", mods);
            Assert.That(packed, Is.Not.Null, "Packed weapon in loadout backpack must retain its attachments.");
        }

        [Test]
        public void R3_02_R4_02_PackItemFromStashToLoadout_PreservesAttachmentsAndClearsEquippedSlot()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var profile = new PlayerProfileState(iCfg);
            profile.ClearSelectedWeaponInSlot(0);
            profile.ClearSelectedWeaponInSlot(1);
            profile.Stash.Clear();
            profile.StashGrid.Clear();

            const WeaponAttachmentFlags mods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine;
            profile.AddWeaponToStashAndSelectSlot(1, "gun_pistol_9mm", mods, "ammo_9mm");

            Assert.That(profile.TryPackItemFromStashToLoadout("gun_pistol_9mm", 1, toSecureContainer: false), Is.True);
            GridItemPlacement packed = FindPlacement(profile.LoadoutBackpackGrid, "gun_pistol_9mm", mods);
            Assert.That(packed, Is.Not.Null, "TryPackItemFromStashToLoadout must preserve bound attachments.");

            WeaponReconcileResult rec = profile.ReconcileEquippedWeaponsWithStash(wCat);
            Assert.That(rec.ReturnedModsCount, Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));
        }

        [Test]
        public void R3_04_R4_06_BulkSellModdedWeapons_ReturnsAllAttachmentsWithoutLoss()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            TraderCatalogConfig tCfg = TraderCatalogConfig.Default();

            var profile = new PlayerProfileState(iCfg);
            profile.ClearSelectedWeaponInSlot(0);
            profile.ClearSelectedWeaponInSlot(1);
            profile.Stash.Clear();
            profile.StashGrid.Clear();

            // Weapon A (equipped in slot 2): Suppressor
            profile.AddWeaponToStashAndSelectSlot(1, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor, "ammo_9mm");
            // Weapon B (unequipped in stash): Suppressor + Optic
            profile.AddToStash("gun_pistol_9mm", 1, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic);

            TradeTransactionResult res = TraderService.TrySellFromStash(
                profile,
                "trader_quartermaster",
                "gun_pistol_9mm",
                2,
                tCfg,
                iCfg,
                progressionModifiers: null,
                weaponCatalog: wCat);

            Assert.That(res.Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(2), "Both suppressors from both sold pistols must return to stash.");
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1), "Optic from the second sold pistol must not be lost.");
        }

        [Test]
        public void R1_06_CoopParticipant_GoingDowned_CancelsActiveExtraction()
        {
            var cfg = CoopRaidConfig.Default();
            var sys = new CoopRaidParticipantSystem(cfg);
            sys.RegisterOrUpdateParticipant(0, "Host");
            sys.RegisterOrUpdateParticipant(2, "ClientA");

            Assert.That(sys.TryGetParticipant(2, out CoopRaidParticipantState client), Is.True);
            client.ConfigureExtraction(ExtractionConfig.Default());
            var noise = new NoiseEventBus();
            client.ExtractionState.Tick(0.5, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 0.5);
            client.ExtractionState.Tick(2.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 2.5);
            Assert.That(client.IsExtracting, Is.True);
            Assert.That(client.ExtractionProgress01, Is.GreaterThan(0f));

            CoopDamageResult dmg = sys.ApplyDamage(2, 999f);
            Assert.That(dmg.LifeStateAfter, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(client.IsExtracting, Is.False, "Going Downed must cancel active extraction.");
            Assert.That(client.ExtractionProgress01, Is.EqualTo(0f));
        }

        [Test]
        public void R4_07_TraderAndProfile_PreventIntOverflowAndZeroCreditInflation()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            TraderCatalogConfig tCfg = TraderCatalogConfig.Default();
            var profile = new PlayerProfileState(iCfg);
            profile.AddCredits(int.MaxValue - 100);
            profile.AddCredits(500);
            Assert.That(profile.Credits, Is.EqualTo(int.MaxValue), "Credits must saturate at int.MaxValue instead of overflowing negative.");

            profile.AddXp(int.MaxValue - 50);
            profile.AddXp(500);
            Assert.That(profile.Xp, Is.EqualTo(int.MaxValue), "XP must saturate at int.MaxValue instead of overflowing negative.");

            var skillCfg = CrewAndSkillsConfig.Default();
            profile.SetSkillRank("skill_barter_mastery", 4);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, skillCfg);
            int zeroItemPayout = TraderService.ComputeSellTotalCredits(profile, "trader_quartermaster", "key_raider_outpost", 1, tCfg, iCfg, mods);
            Assert.That(zeroItemPayout, Is.EqualTo(0), "0-CR item must remain 0 CR even with sell bonuses.");

            int hugePayout = TraderService.ComputeSellTotalCredits(profile, "trader_quartermaster", "mod_scope_6x", 20_000_000, tCfg, iCfg, mods);
            Assert.That(hugePayout, Is.EqualTo(int.MaxValue), "Large sell payout must saturate at int.MaxValue instead of overflowing.");
        }

        [Test]
        public void R4_08_RestoreFromSave_DiscardsRaidOnlyAndUnknownItemsAndMasksAttachments()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(iCfg);

            string corruptJson = @"{
                ""profileId"": ""prof_corrupt_test"",
                ""displayName"": ""CorruptTest"",
                ""credits"": 500,
                ""stash"": [
                    { ""itemId"": ""med_bandage"", ""quantity"": 2 },
                    { ""itemId"": ""key_raider_outpost"", ""quantity"": 1 },
                    { ""itemId"": ""nonexistent_ghost_item"", ""quantity"": 5 }
                ],
                ""stashGridPlacements"": [
                    { ""itemId"": ""gun_pistol_9mm"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false, ""attachments"": 2147483647 },
                    { ""itemId"": ""key_raider_outpost"", ""quantity"": 1, ""x"": 0, ""y"": 1, ""rotated"": false, ""attachments"": 0 },
                    { ""itemId"": ""nonexistent_ghost_item"", ""quantity"": 5, ""x"": 0, ""y"": 2, ""rotated"": false, ""attachments"": 0 }
                ],
                ""loadoutSecurePlacements"": [
                    { ""itemId"": ""key_raider_outpost"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false, ""attachments"": 0 },
                    { ""itemId"": ""med_antidote"", ""quantity"": 1, ""x"": 0, ""y"": 1, ""rotated"": false, ""attachments"": 0 },
                    { ""itemId"": ""nonexistent_ghost_item"", ""quantity"": 1, ""x"": 0, ""y"": 2, ""rotated"": false, ""attachments"": 0 }
                ],
                ""loadoutBackpackPlacements"": [
                    { ""itemId"": ""key_raider_outpost"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false, ""attachments"": 0 },
                    { ""itemId"": ""nonexistent_ghost_item"", ""quantity"": 2, ""x"": 0, ""y"": 1, ""rotated"": false, ""attachments"": 0 }
                ]
            }";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(corruptJson, out ProfileSaveRecord record, out string err), Is.True, err);
            Assert.That(record.SchemaVersion, Is.EqualTo(1), "Missing schemaVersion must default conservatively to 1 so migrations run.");

            profile.RestoreFromSave(record);

            Assert.That(profile.Stash.GetCount("nonexistent_ghost_item"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("nonexistent_ghost_item"), Is.EqualTo(0));
            Assert.That(profile.LoadoutSecureGrid.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(profile.LoadoutSecureGrid.GetCount("nonexistent_ghost_item"), Is.EqualTo(0));
            Assert.That(profile.LoadoutBackpackGrid.GetCount("nonexistent_ghost_item"), Is.EqualTo(0));
            Assert.That(profile.LoadoutSecureGrid.GetCount("med_antidote"), Is.EqualTo(1));

            GridItemPlacement pistol = FindPlacement(profile.StashGrid, "gun_pistol_9mm");
            Assert.That(pistol, Is.Not.Null);
            Assert.That((pistol.Attachments & ~WeaponAttachmentFlags.AllAttachmentsMask), Is.EqualTo(WeaponAttachmentFlags.None), "Attachment bits must be masked.");
        }

        [Test]
        public void R4_10_Grid2D_TryTransferAndImportPlacements_DoNotSilentlyTruncateOverMaxStack()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var src = new InventoryGrid(6, 5);
            var dst = new InventoryGrid(6, 5);

            Assert.That(src.TryPlaceNew("ammo_9mm", 24, 0, 0, false, iCfg, out GridItemPlacement placed), Is.True);
            Assert.That(placed.Quantity, Is.EqualTo(24));

            // Transfer with config: null (where maxStack falls back to 1) must NOT destroy 23 rounds!
            bool transferred = InventoryGrid.TryTransfer(src, placed.InstanceId, dst, config: null, targetX: 0, targetY: 0);
            Assert.That(src.GetCount("ammo_9mm") + dst.GetCount("ammo_9mm"), Is.EqualTo(24), "TryTransfer must conserve total quantity even when target cell clamps maxStack.");
            if (transferred)
            {
                Assert.That(dst.GetCount("ammo_9mm"), Is.EqualTo(1));
                Assert.That(src.GetCount("ammo_9mm"), Is.EqualTo(23));
            }

            // Grid2D ImportPlacements with entry.Quantity > maxStack must split overflow instead of dropping it
            var imported = new InventoryGrid(6, 5);
            var saved = new List<GridPlacementSaveData>
            {
                new GridPlacementSaveData("med_bandage", 10, 0, 0, false, WeaponAttachmentFlags.None)
            };
            imported.ImportPlacements(saved, null, iCfg);
            Assert.That(imported.GetCount("med_bandage"), Is.EqualTo(10), "Grid2D ImportPlacements must preserve full quantity across multiple stacks.");
        }

        [Test]
        public void R3_09_ShotgunEndPump_IsNotCancelledBySetReserveAmmoZero()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);
            session.Profile.AddToStash("gun_shotgun_12g", 1);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_shotgun_12g").Succeeded, Is.True);

            var sel = new LoadoutSelection(
                takeSlot1: false, slot1WeaponId: "", slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true, slot2WeaponId: "gun_shotgun_12g", slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0, putAntidoteInSecureContainer: false, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: wCat);
            Assert.That(combat.SwitchToLoadoutSlot(1), Is.True);
            combat.SetReserveAmmo(1);
            Assert.That(combat.TryStartReload(), Is.True);

            var noise = new NoiseEventBus();
            bool reachedEndPump = false;
            for (int i = 0; i < 80; i++)
            {
                combat.Tick(0.1, isMoving: false, wantsSprint: false, SimVector3.Zero, noise);
                if (combat.IsReloading && combat.ActiveShotgunReloadPhase == ShotgunReloadPhase.EndPump)
                {
                    reachedEndPump = true;
                    break;
                }
            }

            Assert.That(reachedEndPump, Is.True, "Shotgun should enter EndPump after loading last reserve shell.");
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));

            combat.SetReserveAmmo(0);
            Assert.That(combat.IsReloading, Is.True, "SetReserveAmmo(0) must not cancel shotgun EndPump phase.");
            Assert.That(combat.ActiveShotgunReloadPhase, Is.EqualTo(ShotgunReloadPhase.EndPump));
        }

        [Test]
        public void R3_10_SwapWeaponSlots_FollowActiveFalse_RecomputesReserveAmmoForNewCaliber()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);
            session.Profile.AddToStash("gun_pistol_9mm", 1);
            session.Profile.AddToStash("gun_carbine_556", 1);
            Assert.That(session.TrySelectWeaponInSlot(0, "gun_pistol_9mm").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_carbine_556").Succeeded, Is.True);

            var sel = new LoadoutSelection(
                takeSlot1: true, slot1WeaponId: "gun_pistol_9mm", slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true, slot2WeaponId: "gun_carbine_556", slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0, putAntidoteInSecureContainer: false, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.TryAddRaidLoot("ammo_9mm", 24), Is.True);
            // 0 ammo_556 in backpack!

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: wCat);
            Assert.That(combat.SwitchToLoadoutSlot(0), Is.True);
            Assert.That(combat.ActiveAmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(combat.AmmoInReserve, Is.GreaterThan(0));

            // Swap slots without following active weapon -> active slot 0 now holds carbine 5.56 (0 reserve!)
            Assert.That(session.CurrentRaid.TrySwapWeaponSlots(out _, wCat), Is.True);
            combat.SwapWeaponSlots(session.CurrentRaid, wCat, followActiveWeapon: false);
            Assert.That(combat.ActiveAmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0), "AmmoInReserve must immediately match the new active weapon's caliber.");
        }

        [Test]
        public void R3_12_RandomHordeSpawner_InMapCorner_RespectsMinDistanceFromPlayer()
        {
            var cfg = new RandomHordeConfig(
                enabled: true,
                minIntervalSeconds: 15.0,
                maxIntervalSeconds: 15.0,
                minHordeSize: 3,
                maxHordeSize: 5,
                walkerRatio: 0.7f,
                spawnMinDistanceMeters: 45f,
                spawnMaxDistanceMeters: 75f,
                maxWavesPerRaid: 100);

            const float worldSize = 600f;
            float maxBound = worldSize - Math.Min(24f, worldSize * 0.1f);
            var cornerPlayer = new SimVector3(maxBound, 10f, maxBound);

            for (int seed = 1; seed <= 50; seed++)
            {
                var spawner = new RandomHordeSpawnerState(cfg, seed);
                if (spawner.Tick(20.0, cornerPlayer, worldSize, out PlannedHordeWave wave))
                {
                    float dx = wave.RallyPoint.X - cornerPlayer.X;
                    float dz = wave.RallyPoint.Z - cornerPlayer.Z;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    Assert.That(dist, Is.GreaterThanOrEqualTo(cfg.SpawnMinDistanceMeters - 0.5f),
                        $"Seed {seed} spawned horde too close to corner player ({dist:F1}m < {cfg.SpawnMinDistanceMeters}m).");
                }
            }
        }

        [Test]
        public void R4_11_TryConsumeItemFromAnyContainer_ConsumesAcrossBackpackAndSecure()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(iCfg);
            var sel = new LoadoutSelection(
                takeSlot1: false, slot1WeaponId: "", slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: false, slot2WeaponId: "", slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0, putAntidoteInSecureContainer: false, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);

            Assert.That(session.CurrentRaid.BackpackGrid.TryAutoAdd("med_bandage", 2, iCfg), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.TryAutoAdd("med_bandage", 2, iCfg), Is.True);
            Assert.That(session.CurrentRaid.GetTotalCount("med_bandage"), Is.EqualTo(4));

            Assert.That(session.CurrentRaid.TryConsumeItemFromAnyContainer("med_bandage", 3), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("med_bandage"), Is.EqualTo(1));
        }

        [Test]
        public void R4_12_ComputeLoadoutPreviewWeightKg_UsesProvidedWeaponCatalog()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig defaultCat = WeaponCatalogConfig.Default();

            var customData = new WeaponCatalogConfigData
            {
                weapons = new List<WeaponDefinitionData>
                {
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_pistol_9mm",
                        displayName = "No-Mod Pistol",
                        slot = "Firearm",
                        weightKg = 1.15f,
                        ammoItemId = "ammo_9mm",
                        magazineCapacity = 12,
                        supportedAttachments = new List<string>()
                    }
                },
                attachments = new List<WeaponAttachmentDefinitionData>
                {
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_suppressor",
                        flag = "Suppressor",
                        weightKg = 0.35f
                    }
                }
            };
            WeaponCatalogConfig noModCat = WeaponCatalogConfig.FromData(customData);

            var sel = new LoadoutSelection(
                takeSlot1: false, slot1WeaponId: "", slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true, slot2WeaponId: "gun_pistol_9mm", slot2Attachments: WeaponAttachmentFlags.Suppressor,
                ammoCount: 0, putAntidoteInSecureContainer: false, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);

            float defaultWeight = iCfg.ComputeLoadoutPreviewWeightKg(sel, profile: null, weaponCatalog: defaultCat);
            float noModWeight = iCfg.ComputeLoadoutPreviewWeightKg(sel, profile: null, weaponCatalog: noModCat);
            Assert.That(noModWeight, Is.LessThan(defaultWeight - 0.1f), "Custom weaponCatalog supportedAttachments must be respected.");
        }

        [Test]
        public void R1_02b_ApplyReplicatedLifeState_AllowsMirroringRevivedTeammateWithoutRescuer()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterOrUpdateParticipant(0, "Host");
            sys.RegisterOrUpdateParticipant(2, "ClientA");
            sys.ApplyReplicatedLifeState(0, PlayerLifeState.Dead);
            sys.ApplyReplicatedLifeState(2, PlayerLifeState.Downed);
            Assert.That(sys.TryGetParticipant(2, out CoopRaidParticipantState client), Is.True);
            Assert.That(client.LifeState, Is.EqualTo(PlayerLifeState.Downed));

            Assert.That(sys.ApplyReplicatedLifeState(2, PlayerLifeState.Alive), Is.True);
            Assert.That(client.LifeState, Is.EqualTo(PlayerLifeState.Alive));
            Assert.That(client.Health, Is.GreaterThan(0f));
        }

        [Test]
        public void R3_08_CancelActiveReload_StopsReloadWithoutLosingAmmo()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 24);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            var noise = new NoiseEventBus();
            combat.TryAttack(SimVector3.Zero, noise);
            int magBefore = combat.AmmoInMagazine;
            int resBefore = combat.AmmoInReserve;
            Assert.That(combat.TryStartReload(), Is.True);
            Assert.That(combat.IsReloading, Is.True);

            combat.CancelActiveReload();
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(magBefore));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(resBefore));
        }

        [Test]
        public void R3_03_SyncElapsedClock_PreventsNegativeAgeNoiseBusRejection()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 12);
            var noiseBus = new NoiseEventBus();

            // Simulate 3s elapsed in coordinator while PlayerController was disabled (e.g. inventory open)
            combat.SyncElapsedClock(3.0);
            noiseBus.Emit(new SimVector3(5f, 0f, 5f), 40f, 1.0f, NoiseSourceType.Gunshot, 3.0, 1);

            bool heard = noiseBus.TryFindStrongestAudibleEvent(
                new SimVector3(0f, 0f, 0f),
                combat.ElapsedTimeSeconds,
                maxAgeSeconds: 2.5,
                listenerHearingMultiplier: 1.0f,
                out NoiseEvent evt);
            Assert.That(heard, Is.True, "Synced clock must allow NoiseBus to hear tripwire/client events emitted on raid clock.");
            Assert.That(evt.TimestampSeconds, Is.EqualTo(3.0).Within(1e-6));
        }

        [Test]
        public void MS1_10_InfectedCoopHost_HealedAtMedbay_AutoRestoresHostReadyFlag()
        {
            var lobby = new CoopLobbyState();
            var hostClean = new CoopJoinRequest("Host", 2, 700, 1, "Loadout", isInfectedInHub: false, hasVehicleUnlocked: false);
            var clientClean = new CoopJoinRequest("Client", 2, 700, 1, "Loadout", isInfectedInHub: false, hasVehicleUnlocked: false);
            var okDeploy = new SectorDeployCheck(true, string.Empty, string.Empty);

            Assert.That(lobby.StartHosting(0UL, hostClean, "sector_01", RaidTimeOfDayPreset.LateAutumnDay).Succeeded, Is.True);
            Assert.That(lobby.TryAddClient(2UL, clientClean).Succeeded, Is.True);
            Assert.That(lobby.TrySetReady(2UL, true).Succeeded, Is.True);
            Assert.That(lobby.BeginCoopRaid(0UL, okDeploy).Succeeded, Is.True);

            lobby.EvaluateMemberRaidOutcome(0UL, RaidOutcome.ExtractedInfected, extractedInfected: true);
            lobby.EvaluateMemberRaidOutcome(2UL, RaidOutcome.Extracted, extractedInfected: false);
            lobby.ReturnLobbyFromRaid();

            Assert.That(lobby.FindMemberByClientId(0UL).IsInfectedInHub, Is.True);
            Assert.That(lobby.FindMemberByClientId(0UL).IsReady, Is.False);

            // Host pays for Medbay treatment in Hub and syncs clean profile -> IsReady must auto-restore!
            Assert.That(lobby.TryUpdateMemberProfile(0UL, hostClean).Succeeded, Is.True);
            Assert.That(lobby.FindMemberByClientId(0UL).IsInfectedInHub, Is.False);
            Assert.That(lobby.FindMemberByClientId(0UL).IsReady, Is.True);

            Assert.That(lobby.TrySetReady(2UL, true).Succeeded, Is.True);
            CoopStartCheck raid2Check = lobby.EvaluateStartCoopRaid(0UL, okDeploy);
            Assert.That(raid2Check.CanStart, Is.True, raid2Check.ReasonCode);
        }

        [Test]
        public void MS2_07_ZombieAudioDirector_BruiserLowPitchVocal_ExtendsSlotExpiryByInversePitch()
        {
            var director = new ZombieAudioDirector(ZombieAudioConfig.Default());
            VocalPlayDecision d = director.TryAcquireVocal(
                entityId: 101,
                archetype: EnemyArchetype.Bruiser,
                kind: ZombieVocalKind.BruiserRoar,
                distanceMeters: 6f,
                isNight: false,
                nowSec: 10.0,
                variantCount: 2,
                estimatedDurationSec: 1.0f);

            Assert.That(d.Allowed, Is.True);
            Assert.That(d.Pitch, Is.LessThan(0.9f), "Bruiser pitch should be < 1.0.");
            Assert.That(d.EstimatedDurationSec, Is.GreaterThan(1.1f), "Effective duration must scale by 1/pitch.");

            // At 10.0 + 1.05s (past unpitched 1.0s, but before 1.0 / pitch), slot must STILL be active!
            director.Tick(11.05);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(1), "Bruiser vocal slot must not expire before pitch-stretched clip ends.");

            // After 10.0 + effectiveDuration + margin, slot expires cleanly.
            director.Tick(10.0 + d.EstimatedDurationSec + 0.05);
            Assert.That(director.ActiveVocalCount, Is.EqualTo(0));
        }

        [Test]
        public void MS3_02_CoopParticipantSystem_StampReviveHeartbeat_EnablesStaleHostReviveRecovery()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterOrUpdateParticipant(0UL, "Host");
            sys.RegisterOrUpdateParticipant(2UL, "Client");
            sys.UpdateValidatedPosition(0UL, 0f, 0f, 0f);
            sys.UpdateValidatedPosition(2UL, 0.5f, 0f, 0f);

            sys.ApplyDamage(2UL, 999f);
            Assert.That(sys.GetParticipant(2UL).LifeState, Is.EqualTo(PlayerLifeState.Downed));

            CoopReviveStepResult step = sys.TryStartOrHoldRevive(0UL, 2UL, 0.5);
            Assert.That(step.Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            sys.StampReviveHeartbeat(0UL, 2UL, serverNowSeconds: 10.0f);

            int cancelled = sys.CancelStaleRevives(serverNowSeconds: 15.0f, timeoutSeconds: 0.75f);
            Assert.That(cancelled, Is.EqualTo(1));
            Assert.That(sys.GetParticipant(2UL).HasActiveReviver, Is.False);
        }

        [Test]
        public void MS3_07_EmptyBunkerAndCrewConfigData_ThrowsSoLoaderFallsBackToDefaults()
        {
            Assert.Throws<ArgumentException>(() => BunkerAndCraftingConfig.FromData(new BunkerAndCraftingConfigData()));
            Assert.Throws<ArgumentException>(() => CrewAndSkillsConfig.FromData(new CrewAndSkillsConfigData()));
        }

        [Test]
        public void CR_02_And_CR_03_SellOneOfTwoIdenticalWeapons_EmitsLoadoutRemovedAndKeepsSlot1Populated()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            TraderCatalogConfig tCat = TraderCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, CrewAndSkillsConfig.Default(), wCat);
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(session.TrySelectWeaponInSlot(0, "gun_pistol_9mm").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_pistol_9mm").Succeeded, Is.True);

            TradeTransactionResult res = TraderService.TrySellFromStash(
                session.Profile, "trader_quartermaster", "gun_pistol_9mm", 1, tCat, iCfg, weaponCatalog: wCat);
            Assert.That(res.Succeeded, Is.True);
            Assert.That(session.Profile.SelectedSlot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(session.Profile.SelectedSlot2WeaponId, Is.Empty);
            Assert.That(res.MessageDe, Does.Contain("Aus Einsatz-Loadout entfernt"),
                "Selling an equipped weapon must still notify the player that it was removed from the loadout.");
        }

        [Test]
        public void R4_04_AllTraderOffers_AcrossAllRepLevelsAndMaxEconomySkills_NeverAllowArbitrage()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig crewSkillsCfg = CrewAndSkillsConfig.Default();

            // Check both compiled Default() catalog and live Data/traders.json if accessible from test runner CWD.
            var catalogs = new List<(string Label, TraderCatalogConfig Config)>
            {
                ("Default", TraderCatalogConfig.Default())
            };

            string repoRoot = TestContext.CurrentContext.TestDirectory;
            for (int up = 0; up < 6 && !string.IsNullOrEmpty(repoRoot); up++)
            {
                string tradersJsonPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "traders.json");
                if (File.Exists(tradersJsonPath))
                {
                    var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
                    TraderCatalogConfigData raw = System.Text.Json.JsonSerializer.Deserialize<TraderCatalogConfigData>(
                        File.ReadAllText(tradersJsonPath), options);
                    Assert.That(raw, Is.Not.Null, "Failed to parse Assets/_Project/Data/traders.json.");
                    catalogs.Add(("traders.json", TraderCatalogConfig.FromData(raw)));
                    break;
                }
                repoRoot = Path.GetDirectoryName(repoRoot);
            }

            // Build max-economy modifiers (every economy/trade skill at MaxRank + Mechanic crew hired).
            var maxEcoProfile = new PlayerProfileState(iCfg);
            maxEcoProfile.AddCredits(100000);
            for (int i = 0; i < crewSkillsCfg.Skills.Count; i++)
            {
                SkillDefinition sk = crewSkillsCfg.Skills[i];
                if (sk.TraderBuyDiscountPerRank > 0f || sk.TraderSellPriceBonusPerRank > 0f || sk.TraderLootSellPriceBonusPerRank > 0f)
                {
                    maxEcoProfile.SetSkillRank(sk.SkillId, sk.MaxRank);
                }
            }
            CrewSystem.TryHireRole(maxEcoProfile, "crew_mechanic", crewSkillsCfg);
            PlayerProgressionModifiers maxEcoMods = SkillTreeSystem.ComputeModifiers(maxEcoProfile, crewSkillsCfg);
            Assert.That(maxEcoMods.TraderBuyPriceMultiplier, Is.LessThan(0.85f), "Expected active buy discount in max-economy profile.");
            Assert.That(maxEcoMods.TraderSellPriceGeneralMultiplier, Is.GreaterThan(1.15f), "Expected active sell bonus in max-economy profile.");

            PlayerProgressionModifiers[] modProfiles = { null, maxEcoMods };

            foreach ((string label, TraderCatalogConfig tCfg) in catalogs)
            {
                for (int mi = 0; mi < modProfiles.Length; mi++)
                {
                    PlayerProgressionModifiers mods = modProfiles[mi];
                    string modTag = mods == null ? "0-Skills" : "MaxEcoSkills+Mechanic";

                    for (int rep = 1; rep <= TraderDefinition.MaxReputationLevel; rep++)
                    {
                        var profile = new PlayerProfileState(iCfg);
                        for (int ti = 0; ti < tCfg.Traders.Count; ti++)
                        {
                            TraderDefinition td = tCfg.Traders[ti];
                            profile.SetTraderVolume(td.TraderId, td.GetRequiredVolumeCreditsForLevel(rep));
                            int reqContracts = td.GetRequiredContractsForLevel(rep);
                            for (int c = 0; c < reqContracts; c++)
                            {
                                profile.AddTraderContractCompletion(td.TraderId, 25);
                            }
                            Assert.That(td.GetReputationLevel(profile), Is.EqualTo(rep));
                        }

                        for (int bi = 0; bi < tCfg.Traders.Count; bi++)
                        {
                            TraderDefinition buyTrader = tCfg.Traders[bi];
                            for (int oi = 0; oi < buyTrader.Offers.Count; oi++)
                            {
                                TraderOfferDefinition offer = buyTrader.Offers[oi];
                                int effectiveBuy = TraderService.ComputeBuyOfferPriceCredits(offer, mods);
                                int maxAllowedSell = (int)Math.Floor(effectiveBuy * TraderService.AntiArbitrageMaxSellToBuyRatio);

                                for (int si = 0; si < tCfg.Traders.Count; si++)
                                {
                                    TraderDefinition sellTrader = tCfg.Traders[si];
                                    int effectiveSell = TraderService.ComputeSellTotalCredits(
                                        profile, sellTrader.TraderId, offer.ItemId, offer.BundleQuantity, tCfg, iCfg, mods);

                                    Assert.That(effectiveSell, Is.LessThanOrEqualTo(maxAllowedSell),
                                        $"[{label} | {modTag} | Rep {rep}] Arbitrage violation: buy '{offer.OfferId}' ({offer.BundleQuantity}x {offer.ItemId}) from '{buyTrader.TraderId}' for {effectiveBuy} CR, sell to '{sellTrader.TraderId}' for {effectiveSell} CR > floor({effectiveBuy}*0.90)={maxAllowedSell} CR.");
                                }
                            }
                        }
                    }
                }
            }

            // End-to-end transaction verification for medic_serum_bundle at Rep 5 + Max Economy skills
            TraderCatalogConfig liveCfg = catalogs[catalogs.Count - 1].Config;
            TraderDefinition medic = liveCfg.FindById("trader_medic");
            maxEcoProfile.SetTraderVolume("trader_medic", medic.RepLevel5VolumeCredits);
            for (int c = 0; c < medic.RepLevel5RequiredContracts; c++)
            {
                maxEcoProfile.AddTraderContractCompletion("trader_medic", 25);
            }
            maxEcoProfile.MarkStoryContractCompleted("contract_medic_06");
            int creditsBefore = maxEcoProfile.Credits;
            TradeTransactionResult buyRes = TraderService.TryBuyOffer(maxEcoProfile, "trader_medic", "medic_serum_bundle", liveCfg, iCfg, maxEcoMods);
            Assert.That(buyRes.Succeeded, Is.True, buyRes.MessageDe);
            TradeTransactionResult sellRes = TraderService.TrySellFromStash(maxEcoProfile, "trader_medic", "med_antidote", 2, liveCfg, iCfg, maxEcoMods);
            Assert.That(sellRes.Succeeded, Is.True, sellRes.MessageDe);
            Assert.That(maxEcoProfile.Credits, Is.LessThan(creditsBefore),
                "Buying medic_serum_bundle at Rep 5 + Max Economy skills and immediately reselling must strictly lose credits.");
        }
    }
}
