using System;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Regression tests for Pass 9 Block A:
    /// - Issue #18: Weapon modifications strictly bound to each weapon instance (In-Raid swap, Extraction, Hub swap, Save/Reload).
    /// - Issue #23: Co-op participant Arm/Combat Stamina consumption, regen delay, and full recovery.
    /// </summary>
    [TestFixture]
    public sealed class Pass9GameplayAndCoopSimulationTests
    {
        [Test]
        public void Issue18_InRaidShotgunToLootedMp9Swap_DoesNotTransferMods_AndExtractionPreservesShotgunModsInStash()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, weaponCatalog: wCfg);

            // Mount Optic + ExtendedMagazine onto Shotgun in Hub
            session.Profile.AddToStash("gun_shotgun_12g", 1);
            session.Profile.AddToStash("mod_red_dot", 1);
            session.Profile.AddToStash("mod_extended_mag", 1);
            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_shotgun_12g").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            Assert.That(session.Profile.EquippedFirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));

            // Deploy into raid with modded Shotgun
            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 12, putAntidoteInSecureContainer: false);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.CurrentRaid.FirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));

            // Loot a fresh stock MP9 (gun_smg_9mm) in raid and equip it
            Assert.That(session.TryAddRaidLoot("gun_smg_9mm", 1), Is.True);
            GridItemPlacement mp9Tile = session.CurrentRaid.BackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(mp9Tile, Is.Not.Null);
            Assert.That(mp9Tile.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            WeaponEquipSwapResult swapToMp9 = session.TryEquipRaidWeapon(mp9Tile.InstanceId, false, out _);
            Assert.That(swapToMp9.Succeeded, Is.True, swapToMp9.FeedbackDe);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None),
                "Freshly picked-up MP9 must NEVER inherit Optic/ExtendedMagazine from the Shotgun.");

            // Shotgun in backpack MUST retain its bound Optic + ExtendedMagazine
            GridItemPlacement shotgunInBag = session.CurrentRaid.BackpackGrid.FindWeaponPlacement("gun_shotgun_12g");
            Assert.That(shotgunInBag, Is.Not.Null);
            Assert.That(shotgunInBag.Attachments,
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));

            // Re-equipping Shotgun restores its bound mods, while MP9 sits in backpack with None
            WeaponEquipSwapResult swapBackSg = session.TryEquipRaidWeapon(shotgunInBag.InstanceId, false, out _);
            Assert.That(swapBackSg.Succeeded, Is.True);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.CurrentRaid.FirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));
            GridItemPlacement mp9InBag = session.CurrentRaid.BackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(mp9InBag, Is.Not.Null);
            Assert.That(mp9InBag.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Swap back to MP9 and EXTRACT -> MP9 is active unmodded, Shotgun in Stash STILL has Optic + ExtendedMagazine!
            Assert.That(session.TryEquipRaidWeapon(mp9InBag.InstanceId, false, out _).Succeeded, Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 120.0, kills: 3), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.GetBoundAttachmentsForWeapon("gun_shotgun_12g"),
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));

            // Save & Reload round-trip preserves per-weapon bound attachments in StashGrid!
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("ModBoundTest", itemsCfg, DateTime.UtcNow);
            catalog.UpdateProfileFromSession(rec.ProfileId, session, session.CreateCurrentLoadoutSelection(), rec.SelectedSectorId, rec.PreferredTimeOfDay, DateTime.UtcNow);
            string json = ProfileSaveSerializer.SerializeProfile(rec);
            ProfileSaveRecord reloaded = ProfileSaveSerializer.DeserializeProfile(json);
            HubRaidSession session2 = catalog.ApplyProfileToSession(reloaded, itemsCfg);
            session2.ConfigureWeaponCatalog(wCfg);

            Assert.That(session2.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session2.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session2.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_shotgun_12g").Succeeded, Is.True);
            Assert.That(session2.Profile.EquippedFirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine),
                "Shotgun bound attachments must survive extraction and JSON save/reload independently of MP9.");
        }

        [Test]
        public void Issue23_CoopParticipantArmStamina_DrainsOnMeleeSwings_AndRecoversAfterDelay()
        {
            var sys = new CoopRaidParticipantSystem();
            sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState client = sys.RegisterParticipant(1UL, "John");

            // 5 Crowbar swings (20 arm stamina each) drain 100 -> 0
            for (int i = 0; i < 5; i++)
            {
                Assert.That(sys.ConsumeArmStamina(1UL, 20f, regenDelaySeconds: 0.65f), Is.True);
            }
            Assert.That(client.ArmStamina, Is.EqualTo(0f).Within(0.01f));
            Assert.That(sys.ConsumeArmStamina(1UL, 20f, regenDelaySeconds: 0.65f), Is.False,
                "6th swing must be rejected while ArmStamina is 0.");

            // During the 0.65s regen delay, stamina stays at 0
            sys.Tick(0.50, armStaminaRegenPerSecond: 20f);
            Assert.That(client.ArmStamina, Is.EqualTo(0f).Within(0.01f));

            // After delay expires + 1.0s of recovery -> ~17 stamina recovered; after 5s total -> back to 100
            sys.Tick(1.15, armStaminaRegenPerSecond: 20f);
            Assert.That(client.ArmStamina, Is.EqualTo(20f).Within(0.5f),
                "Co-op client arm stamina must recover smoothly after regen delay.");

            sys.Tick(4.5, armStaminaRegenPerSecond: 20f);
            Assert.That(client.ArmStamina, Is.EqualTo(100f).Within(0.01f),
                "Co-op client arm stamina must recover fully to 100%.");
            Assert.That(sys.ConsumeArmStamina(1UL, 20f, regenDelaySeconds: 0.65f), Is.True);
        }

        [Test]
        public void Issue27_And_Issue28_RemoteCoopParticipant_DrainsHungerThirst_AndTicksInfectionToZombification()
        {
            var survivalCfg = SurvivalConfig.Default();
            var infectionCfg = InfectionConfig.Default();
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), survivalCfg, infectionCfg, ItemsAndLoadoutsConfig.Default());
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState client = sys.RegisterParticipant(1UL, "John");

            Assert.That(client.Survival.Hunger, Is.EqualTo(100f).Within(0.01f));
            Assert.That(client.Survival.Thirst, Is.EqualTo(100f).Within(0.01f));

            // Bite client with guaranteed infection (roll 0.0 < chance)
            CoopDamageResult bite = sys.ApplyDamage(1UL, 12f, causesBleed: false, causesInfection: true, infectionRoll01: 0.0);
            Assert.That(bite.Applied, Is.True);
            Assert.That(client.Infection.IsInfected, Is.True);
            double initialInfRemaining = client.Infection.RemainingSeconds;
            Assert.That(initialInfRemaining, Is.GreaterThan(60.0));

            // Tick 120 seconds on Host -> Host skipped (ticked separately), Client Hunger/Thirst AND Infection MUST decrease!
            var zombifiedIds = new System.Collections.Generic.List<ulong>();
            CoopRemoteSurvivalTickResult res1 = sys.TickRemoteSurvivalAndInfection(0UL, 120.0, zombifiedIds);
            Assert.That(res1.NewlyZombifiedCount, Is.EqualTo(0));
            Assert.That(host.Survival.Hunger, Is.EqualTo(100f).Within(0.01f), "Host survival is ticked by RaidGameCoordinator, not remote loop.");
            Assert.That(client.Survival.Hunger, Is.LessThan(95f), "Issue #27: Remote co-op client Hunger must decay over time.");
            Assert.That(client.Survival.Thirst, Is.LessThan(92f), "Issue #27: Remote co-op client Thirst must decay over time.");
            Assert.That(client.Infection.RemainingSeconds, Is.EqualTo(initialInfRemaining - 120.0).Within(0.1),
                "Issue #28: Remote co-op client Zombification timer must count down cleanly instead of freezing.");

            // Tick remaining infection time -> client dies zombified
            CoopRemoteSurvivalTickResult res2 = sys.TickRemoteSurvivalAndInfection(0UL, initialInfRemaining, zombifiedIds);
            Assert.That(res2.NewlyZombifiedCount, Is.EqualTo(1));
            Assert.That(zombifiedIds, Contains.Item(1UL));
            Assert.That(client.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(client.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.DiedZombified));
        }

        [Test]
        public void Issue31_PackedHubLoadoutAmmo_TotalPackedCountMatchesRealGridNotZeroLegacyField()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("ammo_9mm", 36, toSecureContainer: false), Is.True);

            // When packed in Hub Loadout Grid, legacy LoadoutSelection.AmmoCount is 0,
            // while Profile.GetTotalPackedLoadoutCount & ActiveRaidLoadout.GetTotalCount report the true 36 rounds!
            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true);
            Assert.That(sel.AmmoCount, Is.EqualTo(0));
            Assert.That(session.Profile.GetTotalPackedLoadoutCount("ammo_9mm"), Is.EqualTo(36));

            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.CurrentRaid.GetTotalCount("ammo_9mm"), Is.EqualTo(36));
        }
    }
}
