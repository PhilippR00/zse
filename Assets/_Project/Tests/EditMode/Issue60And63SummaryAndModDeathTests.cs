using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Regression tests for Issue #60 (weapon mods strictly lost on death, never resurrected onto backup weapons
    /// or duplicated on extraction/abort) and Issue #63 (run-only summary statistics and XP/level progress math).
    /// Compiled in both Unity EditMode and Tests.Headless (dotnet test).
    /// </summary>
    [TestFixture]
    public sealed class Issue60And63SummaryAndModDeathTests
    {
        [TestCase(RaidOutcome.Died)]
        [TestCase(RaidOutcome.DiedZombified)]
        [TestCase(RaidOutcome.DiedMia)]
        public void Issue60_DeathOutcomes_LoseMountedModsAndBackpackMods_KeepSecureAndUnusedStashMods(RaidOutcome outcome)
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            // Give player 1 extra unused suppressor + 1 spare optic in stash, plus mods to mount/carry
            profile.AddToStash("gun_smg_9mm", 1);
            profile.AddToStash("mod_suppressor", 2);      // 1 mounted on SMG, 1 unused in stash
            profile.AddToStash("mod_extended_mag", 1);    // mounted on SMG -> lost
            profile.AddToStash("mod_red_dot", 1);         // loose in BackpackGrid -> lost
            profile.AddToStash("mod_tactical_light", 1);  // loose in SecureGrid -> saved
            profile.AddToStash("mod_vertical_grip", 1);   // unused in Stash -> untouched

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_smg_9mm").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1)); // 1 spare left in stash

            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 30,
                putAntidoteInSecureContainer: false);

            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.CurrentRaid.FirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine));

            // Pack loose mod_red_dot into BackpackGrid (must be lost) and mod_tactical_light into SecureGrid (must survive)
            Assert.That(profile.TryRemoveFromStash("mod_red_dot", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialBackpackItem("mod_red_dot", 1), Is.True);
            Assert.That(profile.TryRemoveFromStash("mod_tactical_light", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_tactical_light", 1), Is.True);

            Assert.That(session.CompleteDeath(outcome, raidDurationSeconds: 75.0, kills: 3), Is.True);

            // Mounted mods + weapon + loose backpack mod are permanently lost
            Assert.That(profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(0));
            Assert.That(profile.SelectedFirearmWeaponId, Is.EqualTo(string.Empty));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));

            // Spare unused suppressor and vertical grip remain untouched; secure tactical light returns to stash
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_vertical_grip"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_tactical_light"), Is.EqualTo(1));

            // Summary LostOnDeath explicitly lists weapon, mounted mods, and loose backpack mod
            var lostIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < session.LastSummary.LostOnDeath.Count; i++)
            {
                lostIds.Add(session.LastSummary.LostOnDeath[i].ItemId);
            }

            Assert.That(lostIds.Contains("gun_smg_9mm"), Is.True);
            Assert.That(lostIds.Contains("mod_suppressor"), Is.True);
            Assert.That(lostIds.Contains("mod_extended_mag"), Is.True);
            Assert.That(lostIds.Contains("mod_red_dot"), Is.True);
            Assert.That(lostIds.Contains("mod_tactical_light"), Is.False);
            Assert.That(lostIds.Contains("mod_vertical_grip"), Is.False);
        }

        [Test]
        public void Issue60_DeathWithBackupCopyInStash_NeverResurrectsLostModsOnSaveReloadOrNextDeploy()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("ModDeathBackup", itemsCfg, new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCatalog);

            // Default starting stash has 2x gun_pistol_9mm (Pistol #1 modded, Pistol #2 unmodded) + 1 spare suppressor left in stash
            session.Profile.AddToStash("mod_suppressor", 2);
            session.Profile.AddToStash("mod_red_dot", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);

            LoadoutSelection stalePreDeployLoadout = session.CreateCurrentLoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 12,
                putAntidoteInSecureContainer: false);

            Assert.That(session.TryStartRaid(stalePreDeployLoadout), Is.True);

            // Even if caller passes stalePreDeployLoadout during InRaid save, disk must NEVER keep deployed mods on LastLoadout
            Assert.That(catalog.UpdateProfileFromSession(
                rec.ProfileId,
                session,
                stalePreDeployLoadout,
                rec.SelectedSectorId,
                rec.PreferredTimeOfDay,
                DateTime.UtcNow), Is.True);
            Assert.That(rec.LastLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Player dies with modded Pistol #1 while unmodded Pistol #2 and 1 spare mod_suppressor sit in stash
            Assert.That(session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 50.0, kills: 1), Is.True);
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.None));

            // Even if caller passes stalePreDeployLoadout on RaidSummary save, LastLoadout.FirearmAttachments is cleared
            Assert.That(catalog.UpdateProfileFromSession(
                rec.ProfileId,
                session,
                stalePreDeployLoadout,
                rec.SelectedSectorId,
                rec.PreferredTimeOfDay,
                DateTime.UtcNow), Is.True);
            Assert.That(rec.LastLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Serialize & reload from JSON -> backup Pistol #2 must remain completely UNMODDED
            string json = ProfileSaveSerializer.SerializeProfile(rec);
            ProfileSaveRecord reloadedRec = ProfileSaveSerializer.DeserializeProfile(json);
            HubRaidSession reloadedSession = catalog.ApplyProfileToSession(reloadedRec, itemsCfg);
            Assert.That(reloadedSession.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(reloadedSession.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(reloadedSession.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(reloadedSession.Profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.None));

            // Starting next raid with current selection must NOT consume the spare suppressor in stash
            LoadoutSelection nextLoadout = reloadedSession.CreateCurrentLoadoutSelection(true, true, 12, false);
            Assert.That(nextLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(reloadedSession.TryStartRaid(nextLoadout), Is.True);
            Assert.That(reloadedSession.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(reloadedSession.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
        }

        [Test]
        public void Issue60_LegacyCorruptedV5SaveWithStashPlacements_DoesNotResurrectLostModsOntoUnmoddedBackup()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var corruptedV5 = new ProfileSaveRecord
            {
                ProfileId = "corrupt_v5",
                DisplayName = "CorruptV5",
                SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion,
                CreatedUtc = "2026-12-20T12:00:00Z",
                LastPlayedUtc = "2026-12-21T12:00:00Z",
                Credits = 450,
                Stash = new List<ItemStack> { new ItemStack("gun_pistol_9mm", 1) },
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData("gun_pistol_9mm", 1, 0, 0, false, WeaponAttachmentFlags.None)
                },
                LastLoadout = new LoadoutSelection(
                    true, true, 12, false, 0, 0, 0, 0,
                    "melee_crowbar", "gun_pistol_9mm", "ammo_9mm",
                    WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic)
            };

            var session = new HubRaidSession(itemsCfg);
            session.LoadProfileState(corruptedV5);
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.None));
        }

        [Test]
        public void Issue60_ExtractionAndAbortWithTwoDifferentlyModdedCopies_PreserveEachWeaponsOwnModsWithoutDuplication()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            // Default stash has 2x gun_pistol_9mm. Mod Pistol #1 with Suppressor, leave Pistol #2 unmodded first.
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_red_dot", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);

            // Manually mount Optic onto the SECOND pistol copy in StashGrid
            GridItemPlacement secondPistol = null;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p.ItemId == "gun_pistol_9mm" && p.Attachments == WeaponAttachmentFlags.None)
                {
                    secondPistol = p;
                    break;
                }
            }

            Assert.That(secondPistol, Is.Not.Null);
            Assert.That(profile.TryRemoveFromStash("mod_red_dot", 1), Is.True);
            secondPistol.Attachments = WeaponAttachmentFlags.Optic;

            // 1) Deploy Pistol #1 (Suppressor) and EXTRACT -> Pistol #1 keeps Suppressor, Pistol #2 keeps Optic!
            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(true, true, 12, false);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(session.CompleteExtraction(false, 60.0, 2), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            int supCount = 0;
            int opticCount = 0;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p.ItemId != "gun_pistol_9mm") continue;
                if (p.Attachments == WeaponAttachmentFlags.Suppressor) supCount++;
                if (p.Attachments == WeaponAttachmentFlags.Optic) opticCount++;
            }

            Assert.That(supCount, Is.EqualTo(1), "Suppressor copy count must stay strictly 1 after extraction.");
            Assert.That(opticCount, Is.EqualTo(1), "Backup pistol's Optic must never be overwritten on extraction.");
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // 2) Deploy Pistol #1 (Suppressor) again and ABORT safely -> still exactly 1 Suppressor and 1 Optic!
            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(true, true, 12, false)), Is.True);
            Assert.That(session.AbortRaidSafelyToHub(), Is.True);

            supCount = 0;
            opticCount = 0;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p.ItemId != "gun_pistol_9mm") continue;
                if (p.Attachments == WeaponAttachmentFlags.Suppressor) supCount++;
                if (p.Attachments == WeaponAttachmentFlags.Optic) opticCount++;
            }

            Assert.That(supCount, Is.EqualTo(1));
            Assert.That(opticCount, Is.EqualTo(1));
        }

        [Test]
        public void Issue60_DeathWithBackupModdedCopyInStash_LosesActiveWeaponModsAndSyncsToBackupOwnMods()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            // Give Pistol #1 Suppressor (deployed & lost) and Pistol #2 Optic (stays in Stash)
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_red_dot", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);

            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p.ItemId == "gun_pistol_9mm" && p.Attachments == WeaponAttachmentFlags.None)
                {
                    Assert.That(profile.TryRemoveFromStash("mod_red_dot", 1), Is.True);
                    p.Attachments = WeaponAttachmentFlags.Optic;
                    break;
                }
            }

            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(true, true, 12, false)), Is.True);
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 42.0, 0), Is.True);

            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.Optic));
        }

        [Test]
        public void Issue60_ModdedWeaponCarriedInBackpackLostOnDeath_WhileModdedWeaponInSecureSurvives()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, false)), Is.True);

            // Put a modded carbine into BackpackGrid (lost) and a modded pistol into SecureGrid (saved)
            Assert.That(session.CurrentRaid.BackpackGrid.TryAutoAdd(
                "gun_carbine_556", 1, itemsCfg, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.TryAutoAdd(
                "gun_pistol_9mm", 1, itemsCfg, WeaponAttachmentFlags.Optic), Is.True);

            Assert.That(session.CompleteDeath(RaidOutcome.Died, 33.0, 0), Is.True);

            // Carbine + its mods lost; Secure pistol survived with Optic intact (default stash had 2 pistols + 1 secure = 3)
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_scope_3x"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(3));

            bool foundSecureOpticPistol = false;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p.ItemId == "gun_pistol_9mm" && p.Attachments == WeaponAttachmentFlags.Optic)
                {
                    foundSecureOpticPistol = true;
                    break;
                }
            }

            Assert.That(foundSecureOpticPistol, Is.True);
        }

        [Test]
        public void Issue60_PackAndUnpackModdedWeapon_BetweenStashAndLoadoutGrid_PreservesBoundAttachments()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            PlayerProfileState profile = session.Profile;

            profile.AddToStash("gun_carbine_556", 1, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic);
            GridItemPlacement stashCarbine = null;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                if (profile.StashGrid.Placements[i].ItemId == "gun_carbine_556")
                {
                    stashCarbine = profile.StashGrid.Placements[i];
                    break;
                }
            }

            Assert.That(stashCarbine, Is.Not.Null);
            Assert.That(profile.TryPackStashInstanceToLoadout(stashCarbine.InstanceId, toSecureContainer: false), Is.True);
            Assert.That(profile.LoadoutBackpackGrid.Placements.Count, Is.EqualTo(1));
            GridItemPlacement packedCarbine = profile.LoadoutBackpackGrid.Placements[0];
            Assert.That(packedCarbine.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            Assert.That(profile.TryUnpackLoadoutInstanceToStash(packedCarbine.InstanceId, fromSecureContainer: false), Is.True);
            GridItemPlacement unpackedCarbine = null;
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                if (profile.StashGrid.Placements[i].ItemId == "gun_carbine_556")
                {
                    unpackedCarbine = profile.StashGrid.Placements[i];
                    break;
                }
            }

            Assert.That(unpackedCarbine, Is.Not.Null);
            Assert.That(unpackedCarbine.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
        }

        [Test]
        public void Issue63_RaidSummary_CapturesRunOnlyMetricsAndExactLevelProgressionBoundaries()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            session.Profile.AddXp(400); // Start at Level 1 (400 / 500)

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_water_bottle", 3, preferSecureContainer: false), Is.True);

            // 5 looted units (excludes initial loadout items!) + 120 base + 5*20 + 6*25 = 370 XP -> total 770 XP (Level 2: 270/500)
            Assert.That(session.CompleteExtraction(
                isInfected: false,
                raidDurationSeconds: 457.0,
                kills: 6,
                zombieKills: 4,
                raiderKills: 2,
                headshotKills: 3), Is.True);

            RaidSummarySnapshot s = session.LastSummary;
            Assert.That(s.RaidDurationSeconds, Is.EqualTo(457.0).Within(0.001));
            Assert.That(s.Kills, Is.EqualTo(6));
            Assert.That(s.TotalKills, Is.EqualTo(6));
            Assert.That(s.ZombieKills, Is.EqualTo(4));
            Assert.That(s.RaiderKills, Is.EqualTo(2));
            Assert.That(s.HeadshotKills, Is.EqualTo(3));
            Assert.That(s.HeadshotRatePercent, Is.EqualTo(50f).Within(0.01f));
            Assert.That(s.LootedItemCount, Is.EqualTo(5));
            Assert.That(s.EarnedCredits, Is.EqualTo(100));
            Assert.That(s.EarnedXp, Is.EqualTo(370));
            Assert.That(s.PlayerLevelBefore, Is.EqualTo(1));
            Assert.That(s.PlayerLevelAfter, Is.EqualTo(2));
            Assert.That(s.LeveledUp, Is.True);
            Assert.That(s.XpPerLevel, Is.EqualTo(500));
            Assert.That(s.XpInCurrentLevel, Is.EqualTo(270));
            Assert.That(s.XpToNextLevel, Is.EqualTo(230));
            Assert.That(s.LevelProgress01, Is.EqualTo(270f / 500f).Within(0.0001f));

            // Multi-level jump check via constructor (200 -> 1300 XP = Level 1 -> Level 3, 300/500)
            var multi = new RaidSummarySnapshot(
                RaidOutcome.Extracted,
                survived: true,
                extractedInfected: false,
                xpGained: 1100,
                totalXpAfter: 1300,
                creditsGained: 100,
                totalCreditsAfter: 900,
                raidDurationSeconds: 180.0,
                kills: 10,
                retainedToStash: Array.Empty<ItemStack>(),
                savedBySecureContainer: Array.Empty<ItemStack>(),
                lostOnDeath: Array.Empty<ItemStack>(),
                zombieKills: 7,
                raiderKills: 3,
                headshotKills: 4,
                lootedItemCount: 12,
                xpPerLevel: 500,
                xpBeforeOverride: 200);

            Assert.That(multi.PlayerLevelBefore, Is.EqualTo(1));
            Assert.That(multi.PlayerLevelAfter, Is.EqualTo(3));
            Assert.That(multi.LeveledUp, Is.True);
            Assert.That(multi.XpInCurrentLevel, Is.EqualTo(300));
            Assert.That(multi.XpToNextLevel, Is.EqualTo(200));
            Assert.That(multi.LevelProgress01, Is.EqualTo(0.6f).Within(0.0001f));

            // Death keeps looted count from run and 0 earned credits
            Assert.That(session.ReturnToHub(), Is.True);
            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_canned_food", 4, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 88.0, 2, zombieKills: 1, raiderKills: 1, headshotKills: 1), Is.True);
            Assert.That(session.LastSummary.LootedItemCount, Is.EqualTo(4));
            Assert.That(session.LastSummary.EarnedCredits, Is.EqualTo(0));
            Assert.That(session.LastSummary.ZombieKills, Is.EqualTo(1));
            Assert.That(session.LastSummary.RaiderKills, Is.EqualTo(1));
            Assert.That(session.LastSummary.HeadshotKills, Is.EqualTo(1));
        }

        [Test]
        public void Issue63_LegacySummaryConstructor_RemainsBackwardCompatible()
        {
            var legacy = new RaidSummarySnapshot(
                RaidOutcome.Extracted,
                survived: true,
                extractedInfected: false,
                xpGained: 500,
                totalXpAfter: 500,
                creditsGained: 100,
                totalCreditsAfter: 550,
                raidDurationSeconds: 60.0,
                kills: 2,
                retainedToStash: Array.Empty<ItemStack>(),
                savedBySecureContainer: Array.Empty<ItemStack>(),
                lostOnDeath: Array.Empty<ItemStack>());

            Assert.That(legacy.PlayerLevelBefore, Is.EqualTo(1));
            Assert.That(legacy.PlayerLevelAfter, Is.EqualTo(2));
            Assert.That(legacy.LeveledUp, Is.True);
            Assert.That(legacy.XpInCurrentLevel, Is.EqualTo(0));
            Assert.That(legacy.XpToNextLevel, Is.EqualTo(500));
            Assert.That(legacy.LevelProgress01, Is.EqualTo(0f));
            Assert.That(legacy.ZombieKills, Is.EqualTo(0));
            Assert.That(legacy.RaiderKills, Is.EqualTo(0));
            Assert.That(legacy.HeadshotKills, Is.EqualTo(0));
            Assert.That(legacy.LootedItemCount, Is.EqualTo(0));
        }
    }
}
