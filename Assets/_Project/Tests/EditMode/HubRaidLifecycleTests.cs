using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class HubRaidLifecycleTests
    {
        [Test]
        public void DefaultConfig_InitializesProfileStashCreditsXpAndHubPhase()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(session.Profile.Credits, Is.EqualTo(450));
            Assert.That(session.Profile.Xp, Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(48));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
        }

        [Test]
        public void StartRaid_MovesSelectedEquipmentAmmoAndSecureAntidoteOutOfStash()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            bool started = session.TryStartRaid(new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 24,
                putAntidoteInSecureContainer: true));

            Assert.That(started, Is.True);
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(session.RaidCounter, Is.EqualTo(1));
            Assert.That(session.CurrentRaid, Is.Not.Null);
            Assert.That(session.CurrentRaid.HasMeleeWeapon, Is.True);
            Assert.That(session.CurrentRaid.HasFirearm, Is.True);
            Assert.That(session.CurrentRaid.CarriedItems.GetCount("ammo_9mm"), Is.EqualTo(24));
            Assert.That(session.CurrentRaid.SecureContainer.GetCount("med_antidote"), Is.EqualTo(1));

            // Remaining stash
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(24));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(0));
        }

        [Test]
        public void Extraction_ReturnsEquipmentFoundLootAndSecureContainerToStashAndGrantsXp()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true), Is.True);
            Assert.That(session.TryConsumeRaidItem("ammo_9mm", 6), Is.True);

            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 95.5, kills: 3), Is.True);

            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(session.LastSummary, Is.Not.Null);
            Assert.That(session.LastSummary.Survived, Is.True);
            Assert.That(session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Extracted));
            Assert.That(session.LastSummary.LostOnDeath.Count, Is.EqualTo(0));

            // Base 100 + 3 loot units * 14 + 3 kills * 18 = 196 XP
            Assert.That(session.LastSummary.XpGained, Is.EqualTo(196));
            Assert.That(session.Profile.Xp, Is.EqualTo(196));
            Assert.That(session.Profile.Credits, Is.EqualTo(550));

            // Stash contains returned weapons, remaining ammo (24 untouched + 18 returned = 42), antidote, and new loot
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(42));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(2));

            Assert.That(session.ReturnToHub(), Is.True);
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
        }

        [Test]
        public void Death_DestroysEquippedGearAndNormalLoot_PreservesSecureContainerStashAndXp()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);
            session.Profile.AddXp(500);

            Assert.That(session.TryStartRaid(new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 24,
                putAntidoteInSecureContainer: true)), Is.True);

            // Found loot: normal loot lost on death, secure loot saved!
            Assert.That(session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true), Is.True);

            Assert.That(session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 61.0, kills: 2), Is.True);

            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(session.LastSummary.Survived, Is.False);
            Assert.That(session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Died));

            // Existing stash items untouched (1 crowbar, 1 pistol, 24 ammo, 2 canned food)
            // Lost: 1 crowbar, 1 pistol, 24 ammo, 2 electronics
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(24));
            Assert.That(session.Profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));

            // Secure container items returned safely to stash!
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(2));
            Assert.That(session.LastSummary.SavedBySecureContainer.Count, Is.EqualTo(2));
            Assert.That(session.LastSummary.LostOnDeath.Count, Is.EqualTo(4));

            // XP preserved and increased by death base (25) + Round(2 kills * 18 * 0.50) (18) = 43
            Assert.That(session.LastSummary.XpGained, Is.EqualTo(43));
            Assert.That(session.Profile.Xp, Is.EqualTo(543));
            Assert.That(session.Profile.Credits, Is.EqualTo(450));
        }

        [Test]
        public void EmptyStash_AllowsUnarmedRaidStartWithoutSoftLock()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);
            session.Profile.Stash.Clear();

            bool started = session.TryStartRaid(new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 24,
                putAntidoteInSecureContainer: true));

            Assert.That(started, Is.True);
            Assert.That(session.CurrentRaid.HasMeleeWeapon, Is.False);
            Assert.That(session.CurrentRaid.HasFirearm, Is.False);
            Assert.That(session.CurrentRaid.CarriedItems.IsEmpty, Is.True);
            Assert.That(session.CurrentRaid.SecureContainer.IsEmpty, Is.True);

            Assert.That(session.TryAddRaidLoot("loot_canned_food", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 40.0, kills: 0), Is.True);
            Assert.That(session.Profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(1));
        }

        [Test]
        public void SecureContainer_RespectsMaxDistinctCapacityAndFallsBackToBackpack()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, putAntidoteInSecureContainer: true)), Is.True);
            // Entry 1: med_antidote. Entry 2: loot_med_kit. Entry 3: loot_electronics. Entry 4 overflows into CarriedItems.
            Assert.That(session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_electronics", 1, preferSecureContainer: true), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_vehicle_parts", 1, preferSecureContainer: true), Is.True);

            Assert.That(session.CurrentRaid.SecureGrid.EntryCount, Is.EqualTo(3));
            Assert.That(session.CurrentRaid.SecureContainer.GetCount("loot_electronics"), Is.EqualTo(1));
            Assert.That(session.CurrentRaid.SecureContainer.GetCount("loot_vehicle_parts"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.CarriedItems.GetCount("loot_vehicle_parts"), Is.EqualTo(1));
        }

        [Test]
        public void InfectedInHub_BlocksNextRaidUntilTreatmentIsPaid()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: true, raidDurationSeconds: 70.0, kills: 1), Is.True);
            Assert.That(session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.ExtractedInfected));
            Assert.That(session.Profile.IsInfectedInHub, Is.True);

            Assert.That(session.ReturnToHub(), Is.True);
            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.False);

            // Cannot afford overly expensive treatment
            Assert.That(session.TryPayHubTreatment(9999), Is.False);
            Assert.That(session.Profile.IsInfectedInHub, Is.True);

            // Paying valid cost clears infection and unlocks raid start
            Assert.That(session.TryPayHubTreatment(200), Is.True);
            Assert.That(session.Profile.IsInfectedInHub, Is.False);
            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.True);
        }

        [Test]
        public void PhaseGuards_RejectInvalidStateTransitions()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(config);

            Assert.That(session.ReturnToHub(), Is.False);
            Assert.That(session.CompleteExtraction(false, 10, 0), Is.False);
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 10, 0), Is.False);
            Assert.That(session.TryAddRaidLoot("loot_canned_food", 1), Is.False);

            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryStartRaid(config.CreateDefaultLoadoutSelection()), Is.False);
            Assert.That(session.ReturnToHub(), Is.False);
            Assert.That(session.TryAddRaidLoot("unknown_item_id", 1), Is.False);
        }

        [Test]
        public void ItemsAndLoadoutsConfig_RejectsInvalidData()
        {
            Assert.Throws<ArgumentNullException>(() => ItemsAndLoadoutsConfig.FromData(null));

            var invalidCategory = new ItemsAndLoadoutsConfigData
            {
                items = new List<ItemDefinitionData>
                {
                    new ItemDefinitionData { id = "bad", displayName = "Bad", category = "NotARealCategory", valueCredits = 10, maxStack = 1 }
                }
            };
            Assert.Throws<ArgumentException>(() => ItemsAndLoadoutsConfig.FromData(invalidCategory));
        }
    }
}
