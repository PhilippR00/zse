using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class AlphaIssues177To199Tests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8; i++)
            {
                string candidate = Path.Combine(dir, "Assets", "_Project", "Data", fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }

            throw new FileNotFoundException($"Could not locate data file '{fileName}'.");
        }

        private static ItemsAndLoadoutsConfig LoadItems() =>
            ItemsAndLoadoutsConfig.FromData(JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(
                File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));

        private static WeaponCatalogConfig LoadWeapons() =>
            WeaponCatalogConfig.FromData(JsonSerializer.Deserialize<WeaponCatalogConfigData>(
                File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));

        private static TraderCatalogConfig LoadTraders() =>
            TraderCatalogConfig.FromData(JsonSerializer.Deserialize<TraderCatalogConfigData>(
                File.ReadAllText(GetDataPath("traders.json")), JsonOptions));

        private static ContractCatalogConfig LoadContracts() =>
            ContractCatalogConfig.FromData(JsonSerializer.Deserialize<ContractCatalogConfigData>(
                File.ReadAllText(GetDataPath("contracts.json")), JsonOptions));

        // ------------------------------------------------------------------
        // Issue #198: Stash darf kein Limit haben
        // ------------------------------------------------------------------

        [Test]
        public void Issue198_StashIsUnlimited_ForBuyingCraftingExtractingUnpackingAndLegacySaves()
        {
            ItemsAndLoadoutsConfig items = LoadItems();
            TraderCatalogConfig traders = LoadTraders();
            BunkerAndCraftingConfig bunker = BunkerAndCraftingConfig.Default();
            var session = new HubRaidSession(items, CrewAndSkillsConfig.Default(), LoadWeapons());
            PlayerProfileState profile = session.Profile;

            Assert.That(profile.StashGrid.IsUnlimitedList, Is.True);
            Assert.That(profile.StashGrid.FreeCells, Is.EqualTo(int.MaxValue));
            Assert.That(profile.StashGrid.TotalCells, Is.EqualTo(int.MaxValue));

            // Add 500 weapons + 100k ammo + bulky fuel canisters
            for (int i = 0; i < 500; i++)
            {
                Assert.That(profile.TryAddToStashAtomic("melee_combat_knife", 1), Is.True);
            }
            Assert.That(profile.TryAddToStashAtomic("ammo_9mm", 100000), Is.True);
            Assert.That(profile.TryAddToStashAtomic("loot_fuel_canister", 250), Is.True);
            Assert.That(profile.Stash.GetCount("melee_combat_knife"), Is.EqualTo(500));
            Assert.That(profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(100048));
            Assert.That(profile.StashGrid.GetCount("loot_fuel_canister"), Is.EqualTo(250));

            // Buying still succeeds
            profile.AddCredits(5000);
            TradeTransactionResult buy = TraderService.TryBuyOffer(profile, "trader_quartermaster", "qm_crowbar", traders, items);
            Assert.That(buy.Succeeded, Is.True);

            // Crafting still succeeds
            profile.AddToStash("loot_scrap_metal", 10);
            CraftExecutionResult craft = CraftingSystem.TryCraft(profile, "craft_ammo_9mm_small", bunker, items);
            Assert.That(craft.Succeeded, Is.True);

            // Pack -> unpack back to stash (even with legacy targetX/targetY coords) succeeds & merges
            Assert.That(profile.TryPackItemFromStashToLoadout("loot_scrap_metal", 4, false), Is.True);
            GridItemPlacement packedScrap = profile.LoadoutBackpackGrid.Placements[0];
            Assert.That(profile.TryUnpackLoadoutInstanceToStash(packedScrap.InstanceId, false, 4, targetX: 99, targetY: 99), Is.True);
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(8));
            Assert.That(profile.StashGrid.GetCount("loot_scrap_metal"), Is.EqualTo(8));

            // Legacy tiny 4x4 save migrates cleanly to unlimited Stash
            var legacy4x4 = new ProfileSaveRecord
            {
                ProfileId = "legacy_4x4",
                DisplayName = "Legacy4x4",
                StashGridWidth = 4,
                StashGridHeight = 4,
                Stash = new List<ItemStack> { new ItemStack("loot_electronics", 20) }
            };
            session.LoadProfileState(legacy4x4);
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(20));
            Assert.That(session.Profile.TryAddToStashAtomic("gun_sniper_308", 10), Is.True);
        }

        // ------------------------------------------------------------------
        // Issue #182: Stackgrößen der Items nicht limitieren
        // ------------------------------------------------------------------

        [Test]
        public void Issue182_StackableItemsHaveUnlimitedStack_OverflowSafe_CarryWeightIntact()
        {
            ItemsAndLoadoutsConfig jsonItems = LoadItems();
            ItemsAndLoadoutsConfig defaultItems = ItemsAndLoadoutsConfig.Default();

            foreach (KeyValuePair<string, ItemDefinition> kv in jsonItems.ItemsById)
            {
                ItemDefinition def = kv.Value;
                Assert.That(defaultItems.TryGetItem(def.Id, out ItemDefinition dDef), Is.True, def.Id);
                Assert.That(def.MaxStack, Is.EqualTo(dDef.MaxStack), $"JSON/Default MaxStack mismatch for '{def.Id}'");

                if (StackTransferRules.IsWeaponCategory(def.Category) || def.IsRaidOnlyItem)
                {
                    Assert.That(def.MaxStack, Is.EqualTo(1), $"Weapon or raid-only item '{def.Id}' must stay maxStack=1.");
                }
                else
                {
                    Assert.That(def.IsUnlimitedStack, Is.True, $"Stackable item '{def.Id}' should be unlimited stack.");
                    Assert.That(def.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
                }
            }

            // All 50000 9mm rounds sit on a single stack entry; carry weight still scales strictly with quantity.
            var bag = InventoryGrid.CreateUnlimitedList();
            Assert.That(bag.TryAutoAdd("ammo_9mm", 50000, jsonItems), Is.True);
            Assert.That(bag.EntryCount, Is.EqualTo(1));
            Assert.That(bag.GetCount("ammo_9mm"), Is.EqualTo(50000));
            Assert.That(bag.ComputeTotalWeightKg(jsonItems), Is.EqualTo(50000 * 0.015f).Within(0.5f));

            // Overflow safety check inside InventoryContainer & InventoryGrid
            var container = new InventoryContainer();
            Assert.That(container.TryAdd("ammo_9mm", int.MaxValue - 10), Is.True);
            Assert.That(container.TryAdd("ammo_9mm", 100), Is.True);
            Assert.That(container.GetCount("ammo_9mm"), Is.EqualTo(int.MaxValue));
            Assert.That(container.GetTotalUnits(), Is.EqualTo(int.MaxValue));
        }

        // ------------------------------------------------------------------
        // Issue #199: Allgemeine Waffenslots (Slot 1 & Slot 2) + automatische Fäuste
        // ------------------------------------------------------------------

        [Test]
        public void Issue199_DualFirearms_AutomaticFistsFallback_SharedCaliberNoDup_AndRoundTrip()
        {
            ItemsAndLoadoutsConfig items = LoadItems();
            WeaponCatalogConfig weapons = LoadWeapons();
            var session = new HubRaidSession(items, CrewAndSkillsConfig.Default(), weapons);
            PlayerProfileState profile = session.Profile;

            // Equip 2 firearms of SAME caliber (9mm Pistol + 9mm SMG) in Slot 1 & Slot 2
            profile.AddToStash("gun_smg_9mm", 1, WeaponAttachmentFlags.Suppressor);
            Assert.That(session.TrySelectWeaponInSlot(0, "gun_pistol_9mm").Succeeded, Is.True);
            Assert.That(session.TryAttachModToSlot(0, "mod_red_dot").Succeeded, Is.False); // mod not owned yet
            profile.AddToStash("mod_red_dot", 1);
            Assert.That(session.TryAttachModToSlot(0, "mod_red_dot").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_smg_9mm").Succeeded, Is.True);

            Assert.That(profile.HasAnyMeleeEquipped, Is.False);
            Assert.That(profile.HasUnarmedFistsFallback, Is.True);
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // Save & reload preserves BOTH general weapon slots and distinct bound mods!
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("DualGuns", items, new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc));
            LoadoutSelection dualSel = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 48);
            Assert.That(dualSel.HasExplicitDualSlots, Is.True);
            Assert.That(dualSel.TakeSlot1, Is.True);
            Assert.That(dualSel.TakeSlot2, Is.True);
            Assert.That(catalog.UpdateProfileFromSession(rec.ProfileId, session, dualSel, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 28, 12, 1, 0, DateTimeKind.Utc)), Is.True);
            string json = ProfileSaveSerializer.SerializeProfile(catalog.FindById(rec.ProfileId));
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord reloaded, out string err), Is.True, err);
            Assert.That(reloaded.LastLoadout.HasExplicitDualSlots, Is.True);
            Assert.That(reloaded.LastLoadout.Slot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(reloaded.LastLoadout.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));

            // Start raid with both 9mm firearms + 48 total 9mm rounds
            Assert.That(session.TryStartRaid(dualSel), Is.True);
            ActiveRaidLoadout raid = session.CurrentRaid;
            Assert.That(raid.Slot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(raid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(raid.HasUnarmedFistsFallback, Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(raid, null, weapons);

            // Pistol mag = 12, SMG mag = 28, shared reserve = 48 - 12 - 28 = 8!
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Firearm));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(12));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(8));
            Assert.That(combat.GetTotalAmmoForCaliber("ammo_9mm"), Is.EqualTo(48));

            // Fire 2 shots with Slot 1 Pistol -> total 9mm drops from 48 to 46
            var noise = new NoiseEventBus();
            Assert.That(combat.TryAttack(SimVector3.Zero, noise).Succeeded, Is.True);
            combat.Tick(0.4, false, false, SimVector3.Zero, noise);
            Assert.That(combat.TryAttack(SimVector3.Zero, noise).Succeeded, Is.True);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(10));
            Assert.That(combat.GetTotalAmmoForCaliber("ammo_9mm"), Is.EqualTo(46));

            // Switch to Slot 2 SMG -> keeps 28 in mag and 8 shared reserve (total 46!)
            Assert.That(combat.SwitchToLoadoutSlot(1), Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(28));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(8));
            Assert.That(combat.GetTotalAmmoForCaliber("ammo_9mm"), Is.EqualTo(46));

            // CycleWeaponSlot automatically includes Fists (index 2) when 2 firearms equipped!
            Assert.That(combat.CycleWeaponSlot(+1), Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(2));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(combat.GetActiveWeaponDisplayName(), Does.Contain("Fäuste"));

            // Unarmed/Fists melee attack works with deterministic stats & stamina cost
            combat.Tick(1.0, false, false, SimVector3.Zero, noise);
            float armBefore = combat.CurrentCombatStamina;
            AttackAttemptResult fistHit = combat.TryAttack(SimVector3.Zero, noise);
            Assert.That(fistHit.Succeeded, Is.True);
            Assert.That(fistHit.WeaponSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(fistHit.Damage, Is.EqualTo(PlayerCombatState.UnarmedFallbackDamage));
            Assert.That(fistHit.RangeMeters, Is.EqualTo(PlayerCombatState.UnarmedFallbackRangeMeters));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(armBefore - PlayerCombatState.UnarmedFallbackStaminaCost).Within(0.01f));

            // Legacy SwitchWeapon(Melee) falls back to Fists when no melee weapon equipped!
            Assert.That(combat.SwitchToLoadoutSlot(0), Is.True);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Melee), Is.True);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));

            // Extraction preserves BOTH firearms and their respective bound attachments!
            Assert.That(session.CompleteExtraction(false, 60.0, 2), Is.True);
            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
        }

        [Test]
        public void Issue199_DualMelee_AndLegacySaveMigration_WorkLosslessly()
        {
            ItemsAndLoadoutsConfig items = LoadItems();
            WeaponCatalogConfig weapons = LoadWeapons();

            // 1) Legacy JSON without slot1WeaponId / slot2WeaponId migrates melee->Slot1, firearm->Slot2
            const string legacyJson = @"{
  ""schemaVersion"": 8,
  ""profileId"": ""legacy_slots"",
  ""displayName"": ""LegacySlots"",
  ""credits"": 500,
  ""stash"": [
    {""itemId"": ""melee_crowbar"", ""quantity"": 1},
    {""itemId"": ""gun_pistol_9mm"", ""quantity"": 1}
  ],
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""meleeWeaponId"": ""melee_crowbar"",
    ""firearmWeaponId"": ""gun_pistol_9mm""
  }
}";
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyJson, out ProfileSaveRecord migrated, out string err), Is.True, err);
            var profile = new PlayerProfileState(items);
            profile.RestoreFromSave(migrated);
            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(profile.HasUnarmedFistsFallback, Is.False);

            // 2) Dual Melee (crowbar + machete) in Slot 1 & Slot 2
            var session = new HubRaidSession(items, CrewAndSkillsConfig.Default(), weapons);
            session.Profile.AddToStash("melee_machete", 1);
            Assert.That(session.TrySelectWeaponInSlot(0, "melee_crowbar").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "melee_machete").Succeeded, Is.True);
            Assert.That(session.Profile.HasAnyMeleeEquipped, Is.True);
            Assert.That(session.Profile.HasUnarmedFistsFallback, Is.False);

            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(true, true, 0)), Is.True);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, null, weapons);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(combat.CycleWeaponSlot(+1), Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo("melee_machete"));
            Assert.That(combat.CycleWeaponSlot(+1), Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0), "Cycle with 2 melee weapons toggles between Slot 1 & Slot 2.");

            // 3) Selling 1 of 2 identical pistols clears only Slot 2 (never leaves both slots pointing at 1 gun!)
            var dupSession = new HubRaidSession(items, CrewAndSkillsConfig.Default(), weapons);
            Assert.That(dupSession.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(dupSession.TrySelectWeaponInSlot(0, "gun_pistol_9mm").Succeeded, Is.True);
            Assert.That(dupSession.TrySelectWeaponInSlot(1, "gun_pistol_9mm").Succeeded, Is.True);
            TradeTransactionResult sellOne = TraderService.TrySellFromStash(dupSession.Profile, "trader_quartermaster", "gun_pistol_9mm", 1, LoadTraders(), items, weaponCatalog: weapons);
            Assert.That(sellOne.Succeeded, Is.True);
            Assert.That(dupSession.Profile.SelectedSlot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(dupSession.Profile.SelectedSlot2WeaponId, Is.Empty);
        }

        // ------------------------------------------------------------------
        // Issue #177: Händler-Reputation 1..5 + Repeatables ausgeschlossen
        // ------------------------------------------------------------------

        [Test]
        public void Issue177_TradersSupportFiveTiers_StoryContractsReachLevel5_AndOffersSpanAllFiveTiers()
        {
            TraderCatalogConfig traders = LoadTraders();
            TraderCatalogConfig defaults = TraderCatalogConfig.Default();
            ContractCatalogConfig contracts = LoadContracts();

            Assert.That(TraderDefinition.MaxReputationLevel, Is.EqualTo(5));

            foreach (TraderDefinition trader in traders.Traders)
            {
                TraderDefinition defTrader = defaults.FindById(trader.TraderId);
                Assert.That(defTrader, Is.Not.Null);

                // Strictly monotonic credits & contract thresholds matching 6 story contracts per trader
                Assert.That(trader.RepLevel2VolumeCredits, Is.LessThan(trader.RepLevel3VolumeCredits));
                Assert.That(trader.RepLevel3VolumeCredits, Is.LessThan(trader.RepLevel4VolumeCredits));
                Assert.That(trader.RepLevel4VolumeCredits, Is.LessThan(trader.RepLevel5VolumeCredits));
                Assert.That(trader.RepLevel2RequiredContracts, Is.EqualTo(1));
                Assert.That(trader.RepLevel3RequiredContracts, Is.EqualTo(2));
                Assert.That(trader.RepLevel4RequiredContracts, Is.EqualTo(4));
                Assert.That(trader.RepLevel5RequiredContracts, Is.EqualTo(6));
                Assert.That(trader.RepLevel4RequiredContracts, Is.EqualTo(defTrader.RepLevel4RequiredContracts));
                Assert.That(trader.RepLevel5RequiredContracts, Is.EqualTo(defTrader.RepLevel5RequiredContracts));

                int storyCount = contracts.GetStoryContractsForTrader(trader.TraderId).Count;
                Assert.That(storyCount, Is.EqualTo(trader.RepLevel5RequiredContracts),
                    $"Trader '{trader.TraderId}' story contract count must match Rep Level 5 requirement exactly.");

                // Offers span all 5 levels
                var levelsSeen = new HashSet<int>();
                foreach (TraderOfferDefinition offer in trader.Offers)
                {
                    Assert.That(offer.RequiredRepLevel, Is.InRange(1, 5));
                    levelsSeen.Add(offer.RequiredRepLevel);
                }
                Assert.That(levelsSeen, Is.SupersetOf(new[] { 1, 2, 3, 4, 5 }),
                    $"Trader '{trader.TraderId}' must distribute offers across all 5 reputation tiers.");

                // Tier labels distinct and present for 1..5
                Assert.That(trader.GetReputationTierLabelDe(1), Is.EqualTo("NEUTRAL"));
                Assert.That(trader.GetReputationTierLabelDe(2), Is.EqualTo("BEKANNT"));
                Assert.That(trader.GetReputationTierLabelDe(3), Is.EqualTo("VERTRAUT"));
                Assert.That(trader.GetReputationTierLabelDe(4), Is.EqualTo("LOYAL"));
                Assert.That(trader.GetReputationTierLabelDe(5), Is.EqualTo("VERBÜNDET"));
            }
        }

        [Test]
        public void Issue177_TwentyRepeatables_NeverAdvanceContractCountOrReputationLevel_WhileSixStoryContractsReachLevel5()
        {
            ItemsAndLoadoutsConfig items = LoadItems();
            TraderCatalogConfig traders = LoadTraders();
            ContractCatalogConfig contracts = LoadContracts();
            TraderDefinition qm = traders.FindById("trader_quartermaster");
            var profile = new PlayerProfileState(items);

            // Give plenty of trade volume so ONLY CompletedContractsCount gates all 5 reputation tiers
            profile.SetTraderVolume(qm.TraderId, qm.RepLevel5VolumeCredits + 10000);
            Assert.That(qm.GetReputationLevel(profile), Is.EqualTo(1));

            // Turn in 20 repeatable contracts with spoofed non-zero rewardReputationPoints -> count MUST remain 0 and level MUST remain 1!
            for (int i = 0; i < 20; i++)
            {
                string repId = $"rep_test_{i}";
                var offer = new ContractDefinitionData
                {
                    contractId = repId,
                    traderId = qm.TraderId,
                    titleDe = $"Wiederholbar {i}",
                    isRepeatable = true,
                    rewardCredits = 100,
                    rewardXp = 50,
                    rewardReputationPoints = 999,
                    objectives = new List<ContractObjectiveData>
                    {
                        new ContractObjectiveData { objectiveId = "o1", type = "DeliverItems", targetId = "med_bandage", requiredCount = 1 }
                    }
                };
                profile.AddToStash("med_bandage", 1);
                profile.SetOfferedRepeatableContracts(new List<ContractDefinitionData> { offer });
                Assert.That(ContractService.TryAcceptContract(profile, repId, contracts).Succeeded, Is.True);
                ContractActionResult claim = ContractService.TryClaimContract(profile, repId, contracts, traders, items);
                Assert.That(claim.Succeeded, Is.True);
                Assert.That(claim.ReputationPointsAwarded, Is.EqualTo(0));
                Assert.That(profile.GetTraderCompletedContractsCount(qm.TraderId), Is.EqualTo(0));
                Assert.That(profile.GetTraderReputationPoints(qm.TraderId), Is.EqualTo(0));
                Assert.That(qm.GetReputationLevel(profile), Is.EqualTo(1));
                Assert.That(qm.GetNextThresholdContracts(profile.GetTraderProgress(qm.TraderId)), Is.EqualTo(1));
            }

            // Now complete exactly 6 story contracts (1..6) -> advances 1 -> 2 -> 3 -> 4 -> 5!
            int[] expectedLevelAfterStory = { 2, 3, 3, 4, 4, 5 };
            List<ContractDefinition> stories = contracts.GetStoryContractsForTrader(qm.TraderId);
            Assert.That(stories.Count, Is.EqualTo(6));
            for (int i = 0; i < stories.Count; i++)
            {
                profile.AddTraderContractCompletion(qm.TraderId, stories[i].RewardReputationPoints);
                Assert.That(profile.GetTraderCompletedContractsCount(qm.TraderId), Is.EqualTo(i + 1));
                Assert.That(qm.GetReputationLevel(profile), Is.EqualTo(expectedLevelAfterStory[i]));
            }
        }

        [Test]
        public void Issue201_LoadoutSelectionTakeSlotFlagsStayIndependentFromLegacyCategoryFlags()
        {
            ItemsAndLoadoutsConfig items = LoadItems();
            WeaponCatalogConfig weapons = LoadWeapons();
            var session = new HubRaidSession(items, CrewAndSkillsConfig.Default(), weapons);
            PlayerProfileState profile = session.Profile;

            // 1) Dual firearms: legacy TakeMelee is false, yet TakeSlot1 and TakeSlot2 MUST both be true.
            profile.AddToStash("gun_shotgun_12g", 1);
            profile.AddToStash("gun_smg_9mm", 1);
            Assert.That(session.TrySelectWeaponInSlot(0, "gun_shotgun_12g").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_smg_9mm").Succeeded, Is.True);

            var dualFirearms = new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: profile.SelectedSlot1WeaponId,
                slot1Attachments: profile.EquippedSlot1Attachments,
                takeSlot2: true,
                slot2WeaponId: profile.SelectedSlot2WeaponId,
                slot2Attachments: profile.EquippedSlot2Attachments,
                ammoCount: 24,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                slot1AmmoItemId: profile.SelectedSlot1AmmoItemId,
                slot2AmmoItemId: profile.SelectedSlot2AmmoItemId);
            Assert.That(dualFirearms.HasExplicitDualSlots, Is.True);
            Assert.That(dualFirearms.TakeMelee, Is.False);
            Assert.That(dualFirearms.TakeFirearm, Is.True);
            Assert.That(dualFirearms.TakeSlot1, Is.True);
            Assert.That(dualFirearms.TakeSlot2, Is.True);

            // Round-trip through ProfileCatalogState + JSON serializer preserves TakeSlot1=true and TakeSlot2=true.
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("DualGuns201", items, new DateTime(2026, 12, 28, 19, 0, 0, DateTimeKind.Utc));
            Assert.That(catalog.UpdateProfileFromSession(rec.ProfileId, session, dualFirearms, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 28, 19, 1, 0, DateTimeKind.Utc)), Is.True);
            string json = ProfileSaveSerializer.SerializeProfile(catalog.FindById(rec.ProfileId));
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord reloaded, out string err), Is.True, err);
            Assert.That(reloaded.LastLoadout.TakeSlot1, Is.True);
            Assert.That(reloaded.LastLoadout.TakeSlot2, Is.True);
            Assert.That(reloaded.LastLoadout.Slot1WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(reloaded.LastLoadout.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));

            // 2) Dual melee: legacy TakeFirearm is false, yet TakeSlot1 and TakeSlot2 MUST both be true.
            var dualMelee = new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: "melee_crowbar",
                slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true,
                slot2WeaponId: "melee_fire_axe",
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);
            Assert.That(dualMelee.TakeMelee, Is.True);
            Assert.That(dualMelee.TakeFirearm, Is.False);
            Assert.That(dualMelee.TakeSlot1, Is.True);
            Assert.That(dualMelee.TakeSlot2, Is.True);

            // 3) Swapped 1+1 with Slot 1 (firearm) cleared: TakeSlot1=false, TakeSlot2=true (melee) stays exact.
            var slot2MeleeOnly = new LoadoutSelection(
                takeSlot1: false,
                slot1WeaponId: string.Empty,
                slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: true,
                slot2WeaponId: "melee_fire_axe",
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);
            Assert.That(slot2MeleeOnly.TakeMelee, Is.True);
            Assert.That(slot2MeleeOnly.TakeFirearm, Is.False);
            Assert.That(slot2MeleeOnly.TakeSlot1, Is.False);
            Assert.That(slot2MeleeOnly.TakeSlot2, Is.True);
        }
    }
}
