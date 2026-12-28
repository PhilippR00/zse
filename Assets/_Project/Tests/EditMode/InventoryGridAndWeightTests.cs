using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class InventoryGridAndWeightTests
    {
        [Test]
        public void InventoryGrid_AutoPlace_Stacking_Dimensions_AndOverflowProtection()
        {
            var cfg = ItemsAndLoadoutsConfig.Default();
            var grid = new InventoryGrid(4, 3); // 12 cells

            // Place 2x2 electronics (4 cells) + 1x2 water (2 cells) + 2x1 medkit (2 cells) + 1x1 ammo x30 (1 cell)
            Assert.That(grid.TryAutoAdd("loot_electronics", 1, cfg), Is.True);
            Assert.That(grid.TryAutoAdd("loot_water_bottle", 1, cfg), Is.True);
            Assert.That(grid.TryAutoAdd("loot_med_kit", 1, cfg), Is.True);
            Assert.That(grid.TryAutoAdd("ammo_9mm", 30, cfg), Is.True);
            Assert.That(grid.UsedCells, Is.EqualTo(9));

            // Issue #182: Stackable ammo & loot stack cleanly on a single cell (UnlimitedMaxStack) without spawning overflow stacks!
            Assert.That(grid.TryAutoAdd("ammo_9mm", 30, cfg), Is.True);
            Assert.That(grid.GetCount("ammo_9mm"), Is.EqualTo(60));
            Assert.That(grid.UsedCells, Is.EqualTo(9));

            Assert.That(grid.TryAutoAdd("ammo_9mm", 10, cfg), Is.True);
            Assert.That(grid.GetCount("ammo_9mm"), Is.EqualTo(70));
            Assert.That(grid.UsedCells, Is.EqualTo(9));

            // Weapons (non-stackable) still reject atomically when no 2D grid cells fit.
            int placementsBefore = grid.Placements.Count;
            Assert.That(grid.TryAutoAdd("gun_sniper_308", 1, cfg), Is.False);
            Assert.That(grid.Placements.Count, Is.EqualTo(placementsBefore));
            Assert.That(grid.GetCount("gun_sniper_308"), Is.EqualTo(0));
        }

        [Test]
        public void InventoryGrid_RotateMoveMergeAndTransfer_EnforceBoundsAndCollisions()
        {
            var cfg = ItemsAndLoadoutsConfig.Default();
            var backpack = new InventoryGrid(6, 5);
            var secure = new InventoryGrid(2, 2);

            // Place 2x1 medkit at (0,0) -> rotate to 1x2 -> stays at (0,0), Width=1, Height=2
            Assert.That(backpack.TryPlaceNew("loot_med_kit", 1, 0, 0, false, cfg, out GridItemPlacement medkit), Is.True);
            Assert.That(medkit.Width, Is.EqualTo(2));
            Assert.That(medkit.Height, Is.EqualTo(1));

            Assert.That(backpack.TryRotateInPlace(medkit.InstanceId, cfg), Is.True);
            Assert.That(medkit.IsRotated, Is.True);
            Assert.That(medkit.Width, Is.EqualTo(1));
            Assert.That(medkit.Height, Is.EqualTo(2));

            // Block right neighbor at (1,0) and (1,1) with 1x2 water bottle -> rotating medkit back to 2x1 is blocked!
            Assert.That(backpack.TryPlaceNew("loot_water_bottle", 1, 1, 0, false, cfg, out _), Is.True);
            Assert.That(backpack.TryRotateInPlace(medkit.InstanceId, cfg), Is.False);

            // Move medkit to bottom-right edge (5,3) rotated (1x2), then rotate -> border nudge shifts X to 4!
            Assert.That(backpack.TryMove(medkit.InstanceId, 5, 3, true, cfg), Is.True);
            Assert.That(backpack.TryRotateInPlace(medkit.InstanceId, cfg), Is.True);
            Assert.That(medkit.IsRotated, Is.False);
            Assert.That(medkit.X, Is.EqualTo(4));
            Assert.That(medkit.Width, Is.EqualTo(2));

            // Stack merge via TryMove
            Assert.That(backpack.TryPlaceNew("med_bandage", 2, 2, 0, false, cfg, out GridItemPlacement b1), Is.True);
            Assert.That(backpack.TryPlaceNew("med_bandage", 1, 3, 0, false, cfg, out GridItemPlacement b2), Is.True);
            Assert.That(backpack.TryMove(b2.InstanceId, 2, 0, false, cfg), Is.True);
            Assert.That(b1.Quantity, Is.EqualTo(3));
            Assert.That(backpack.FindByInstanceId(b2.InstanceId), Is.Null);

            // Transfer medkit (2x1) into 2x2 Secure Container -> succeeds, leaves 2 cells
            Assert.That(InventoryGrid.TryTransfer(backpack, medkit.InstanceId, secure, cfg), Is.True);
            Assert.That(backpack.GetCount("loot_med_kit"), Is.EqualTo(0));
            Assert.That(secure.GetCount("loot_med_kit"), Is.EqualTo(1));
            Assert.That(secure.UsedCells, Is.EqualTo(2));

            // 2x2 electronics cannot fit in remaining 2 cells of Secure Container -> atomic reject
            Assert.That(backpack.TryAutoAdd("loot_electronics", 1, cfg), Is.True);
            GridItemPlacement elec = backpack.FindByInstanceId(backpack.Placements[backpack.Placements.Count - 1].InstanceId);
            Assert.That(InventoryGrid.TryTransfer(backpack, elec.InstanceId, secure, cfg), Is.False);
            Assert.That(backpack.GetCount("loot_electronics"), Is.EqualTo(1));
            Assert.That(secure.GetCount("loot_electronics"), Is.EqualTo(0));
        }

        [Test]
        public void ActiveRaidLoadout_WeightComputation_GridTransfer_Drop_AndHardcoreDeathRule()
        {
            var cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);

            var loadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 24,
                putAntidoteInSecureContainer: true,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 1,
                waterCount: 1);

            Assert.That(session.TryStartRaid(loadout), Is.True);
            ActiveRaidLoadout raid = session.CurrentRaid;
            Assert.That(raid.BackpackGrid.StorageMode, Is.EqualTo(InventoryStorageMode.UnlimitedList));
            Assert.That(raid.SecureGrid.StorageMode, Is.EqualTo(InventoryStorageMode.FixedEntryList));
            Assert.That(raid.SecureGrid.MaxEntries, Is.EqualTo(3));

            float startWeight = raid.ComputeTotalCarriedWeightKg(cfg);
            // 4.2 base + 1.80 crowbar + 1.15 pistol + 24*0.015 (0.36) + 0.25 antidote + 0.15 bandage + 0.45 food + 0.65 water = 9.01 kg
            Assert.That(startWeight, Is.EqualTo(9.01f).Within(0.02f));

            // Loot heavy electronics (2x2, 1.40 kg) into backpack -> weight increases accurately
            Assert.That(session.TryAddRaidLoot("loot_electronics", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.ComputeTotalCarriedWeightKg(cfg), Is.EqualTo(startWeight + 1.40f).Within(0.02f));

            // Transfer water bottle (1x2) from backpack to secure container (2x2 has 1x1 antidote -> 1x2 fits!)
            GridItemPlacement waterPlacement = null;
            for (int i = 0; i < raid.BackpackGrid.Placements.Count; i++)
            {
                if (raid.BackpackGrid.Placements[i].ItemId == "loot_water_bottle")
                {
                    waterPlacement = raid.BackpackGrid.Placements[i];
                    break;
                }
            }
            Assert.That(waterPlacement, Is.Not.Null);
            Assert.That(session.TryTransferRaidItem(waterPlacement.InstanceId, fromSecureContainer: false), Is.True);
            Assert.That(raid.SecureGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));

            // Drop food from backpack -> weight decreases
            GridItemPlacement foodPlacement = null;
            for (int i = 0; i < raid.BackpackGrid.Placements.Count; i++)
            {
                if (raid.BackpackGrid.Placements[i].ItemId == "loot_canned_food")
                {
                    foodPlacement = raid.BackpackGrid.Placements[i];
                    break;
                }
            }
            Assert.That(foodPlacement, Is.Not.Null);
            Assert.That(session.TryDropRaidItem(foodPlacement.InstanceId, fromSecureContainer: false, out GridItemPlacement dropped), Is.True);
            Assert.That(dropped.ItemId, Is.EqualTo("loot_canned_food"));
            Assert.That(raid.BackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(0));

            // Hardcore Death: BackpackGrid (ammo, bandage, electronics) + weapons LOST; SecureGrid (antidote + water) SAVED to StashGrid!
            int waterInStashBeforeDeath = session.Profile.Stash.GetCount("loot_water_bottle");
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 120.0, 1), Is.True);
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("loot_water_bottle"), Is.EqualTo(waterInStashBeforeDeath + 1));
            Assert.That(session.Profile.StashGrid.GetCount("loot_water_bottle"), Is.EqualTo(waterInStashBeforeDeath + 1));
        }

        [Test]
        public void ProfileSaveSerializer_LoadsLegacyV1SaveWithoutGridFields_AndRoundTripsV2GridPlacements()
        {
            const string legacyV1Json = @"{
  ""schemaVersion"": 1,
  ""profileId"": ""legacy_viktor"",
  ""displayName"": ""Legacy Viktor"",
  ""createdUtc"": ""2026-11-15T18:30:00Z"",
  ""lastPlayedUtc"": ""2026-11-15T19:00:00Z"",
  ""credits"": 620,
  ""xp"": 310,
  ""raidsCompleted"": 2,
  ""raidsExtracted"": 2,
  ""raidsDied"": 0,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""stash"": [
    {""itemId"": ""ammo_9mm"", ""quantity"": 36},
    {""itemId"": ""gun_pistol_9mm"", ""quantity"": 1},
    {""itemId"": ""med_antidote"", ""quantity"": 1}
  ],
  ""lastLoadout"": {
    ""takeMelee"": false,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""putAntidoteInSecureContainer"": true
  },
  ""selectedSectorId"": ""sector_01_lindenstrasse"",
  ""preferredTimeOfDay"": ""LateAutumnDay"",
  ""vehicleUnlocked"": false,
  ""bunkerWorkbenchLevel"": 1,
  ""bunkerMedbayLevel"": 1,
  ""bunkerGarageLevel"": 0,
  ""crewCount"": 1
}";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyV1Json, out ProfileSaveRecord legacy, out string err), Is.True, err);
            Assert.That(legacy.ProfileId, Is.EqualTo("legacy_viktor"));
            Assert.That(legacy.BackpackGridWidth, Is.EqualTo(6));
            Assert.That(legacy.BackpackGridHeight, Is.EqualTo(5));
            Assert.That(legacy.SecureGridWidth, Is.EqualTo(2));
            Assert.That(legacy.SecureGridHeight, Is.EqualTo(2));
            Assert.That(legacy.StashGridPlacements.Count, Is.EqualTo(0));

            // Hydrate v1 save -> auto-packs legacy stash into 10x12 StashGrid cleanly!
            var cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            session.LoadProfileState(legacy);
            Assert.That(session.Profile.StashGrid.GetCount("ammo_9mm"), Is.EqualTo(36));
            Assert.That(session.Profile.StashGrid.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.StashGrid.GetCount("med_antidote"), Is.EqualTo(1));

            // Issue #198: StashGrid is now an unlimited list, so 2D move/rotate returns false while contents persist lossless across roundtrip!
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);
            GridItemPlacement pistol = null;
            for (int i = 0; i < session.Profile.StashGrid.Placements.Count; i++)
            {
                if (session.Profile.StashGrid.Placements[i].ItemId == "gun_pistol_9mm")
                {
                    pistol = session.Profile.StashGrid.Placements[i];
                    break;
                }
            }
            Assert.That(pistol, Is.Not.Null);
            Assert.That(session.Profile.StashGrid.TryMove(pistol.InstanceId, 5, 4, targetRotated: true, cfg), Is.False);

            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(legacy);
            Assert.That(catalog.UpdateProfileFromSession(
                legacy.ProfileId,
                session,
                new LoadoutSelection(false, true, 24, true, 1, 0, 1, 1),
                "sector_02_altstadt",
                RaidTimeOfDayPreset.QuarantineNight,
                new DateTime(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc)), Is.True);

            string v2Json = ProfileSaveSerializer.SerializeCatalog(catalog);
            ProfileCatalogState restored = ProfileSaveSerializer.DeserializeCatalog(v2Json);
            ProfileSaveRecord restoredProfile = restored.FindById("legacy_viktor");
            Assert.That(restoredProfile, Is.Not.Null);
            Assert.That(restoredProfile.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(restoredProfile.LastLoadout.BandageCount, Is.EqualTo(1));
            Assert.That(restoredProfile.LastLoadout.WaterCount, Is.EqualTo(1));

            HubRaidSession restoredSession = restored.ApplyProfileToSession(restoredProfile, cfg);
            Assert.That(restoredSession.Profile.StashGrid.IsUnlimitedList, Is.True);
            Assert.That(restoredSession.Profile.StashGrid.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(restoredSession.Profile.StashGrid.GetCount("ammo_9mm"), Is.EqualTo(36));
            Assert.That(restoredSession.Profile.StashGrid.GetCount("med_antidote"), Is.EqualTo(1));
        }
    }
}
