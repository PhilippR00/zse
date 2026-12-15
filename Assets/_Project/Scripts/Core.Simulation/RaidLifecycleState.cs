using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum GameLoopPhase
    {
        Hub = 0,
        InRaid = 1,
        RaidSummary = 2
    }

    public enum RaidOutcome
    {
        None = 0,
        Extracted = 1,
        ExtractedInfected = 2,
        Died = 3,
        DiedZombified = 4,
        DiedMia = 5
    }

    public readonly struct LoadoutSelection
    {
        public bool TakeMelee { get; }
        public bool TakeFirearm { get; }
        public int AmmoCount { get; }
        public bool PutAntidoteInSecureContainer { get; }

        public LoadoutSelection(bool takeMelee, bool takeFirearm, int ammoCount, bool putAntidoteInSecureContainer)
        {
            TakeMelee = takeMelee;
            TakeFirearm = takeFirearm;
            AmmoCount = Math.Max(0, ammoCount);
            PutAntidoteInSecureContainer = putAntidoteInSecureContainer;
        }
    }

    public sealed class ActiveRaidLoadout
    {
        public bool HasMeleeWeapon { get; private set; }
        public string MeleeWeaponId { get; private set; }
        public bool HasFirearm { get; private set; }
        public string FirearmWeaponId { get; private set; }
        public InventoryContainer CarriedItems { get; }
        public InventoryContainer SecureContainer { get; }
        public int FoundLootUnits { get; private set; }

        public ActiveRaidLoadout(
            string meleeWeaponId,
            string firearmWeaponId,
            int secureContainerCapacity)
        {
            HasMeleeWeapon = !string.IsNullOrWhiteSpace(meleeWeaponId);
            MeleeWeaponId = HasMeleeWeapon ? meleeWeaponId.Trim() : string.Empty;
            HasFirearm = !string.IsNullOrWhiteSpace(firearmWeaponId);
            FirearmWeaponId = HasFirearm ? firearmWeaponId.Trim() : string.Empty;
            CarriedItems = new InventoryContainer();
            SecureContainer = new InventoryContainer(secureContainerCapacity);
            FoundLootUnits = 0;
        }

        public bool TryAddFoundLoot(string itemId, int quantity, bool preferSecureContainer)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (preferSecureContainer && SecureContainer.TryAdd(itemId, quantity))
            {
                FoundLootUnits += quantity;
                return true;
            }

            if (CarriedItems.TryAdd(itemId, quantity))
            {
                FoundLootUnits += quantity;
                return true;
            }

            return false;
        }

        public bool TryConsumeItemFromAnyContainer(string itemId, int quantity)
        {
            if (CarriedItems.TryRemove(itemId, quantity))
            {
                return true;
            }

            return SecureContainer.TryRemove(itemId, quantity);
        }

        public int GetTotalCount(string itemId)
        {
            return CarriedItems.GetCount(itemId) + SecureContainer.GetCount(itemId);
        }

        public List<ItemStack> BuildAllCarriedAndEquipmentStacks()
        {
            var merged = new InventoryContainer();
            if (HasMeleeWeapon)
            {
                merged.TryAdd(MeleeWeaponId, 1);
            }

            if (HasFirearm)
            {
                merged.TryAdd(FirearmWeaponId, 1);
            }

            List<ItemStack> carried = CarriedItems.ToSortedList();
            for (int i = 0; i < carried.Count; i++)
            {
                merged.TryAdd(carried[i].ItemId, carried[i].Quantity);
            }

            return merged.ToSortedList();
        }
    }

    public sealed class PlayerProfileState
    {
        public int Credits { get; private set; }
        public int Xp { get; private set; }
        public int RaidsCompleted { get; private set; }
        public int RaidsExtracted { get; private set; }
        public int RaidsDied { get; private set; }
        public bool IsInfectedInHub { get; private set; }
        public int SecureContainerCapacity { get; private set; }
        public InventoryContainer Stash { get; }

        public PlayerProfileState(ItemsAndLoadoutsConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            Credits = config.StartingCredits;
            Xp = config.StartingXp;
            SecureContainerCapacity = config.SecureContainerCapacity;
            Stash = new InventoryContainer();

            for (int i = 0; i < config.StartingStash.Count; i++)
            {
                ItemStack stack = config.StartingStash[i];
                Stash.TryAdd(stack.ItemId, stack.Quantity);
            }
        }

        public void AddXp(int amount)
        {
            if (amount > 0)
            {
                Xp += amount;
            }
        }

        public void AddCredits(int amount)
        {
            if (amount > 0)
            {
                Credits += amount;
            }
        }

        public bool TrySpendCredits(int amount)
        {
            if (amount < 0)
            {
                return false;
            }

            if (Credits < amount)
            {
                return false;
            }

            Credits -= amount;
            return true;
        }

        public void SetInfectedInHub(bool infected)
        {
            IsInfectedInHub = infected;
        }

        public void RecordRaidResult(bool survived)
        {
            RaidsCompleted++;
            if (survived)
            {
                RaidsExtracted++;
            }
            else
            {
                RaidsDied++;
            }
        }

        public void RestoreFromSave(
            int credits,
            int xp,
            int raidsCompleted,
            int raidsExtracted,
            int raidsDied,
            bool isInfectedInHub,
            int secureContainerCapacity,
            IReadOnlyList<ItemStack> stash)
        {
            Credits = Math.Max(0, credits);
            Xp = Math.Max(0, xp);
            RaidsCompleted = Math.Max(0, raidsCompleted);
            RaidsExtracted = Math.Max(0, raidsExtracted);
            RaidsDied = Math.Max(0, raidsDied);
            IsInfectedInHub = isInfectedInHub;
            SecureContainerCapacity = Math.Max(1, secureContainerCapacity);

            Stash.Clear();
            if (stash != null)
            {
                for (int i = 0; i < stash.Count; i++)
                {
                    ItemStack stack = stash[i];
                    if (!string.IsNullOrWhiteSpace(stack.ItemId) && stack.Quantity > 0)
                    {
                        Stash.TryAdd(stack.ItemId, stack.Quantity);
                    }
                }
            }
        }

        public void RestoreFromSave(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            RestoreFromSave(
                record.Credits,
                record.Xp,
                record.RaidsCompleted,
                record.RaidsExtracted,
                record.RaidsDied,
                record.IsInfectedInHub,
                record.SecureContainerCapacity,
                record.Stash);
        }
    }

    public sealed class RaidSummarySnapshot
    {
        public RaidOutcome Outcome { get; }
        public bool Survived { get; }
        public bool ExtractedInfected { get; }
        public int XpGained { get; }
        public int TotalXpAfter { get; }
        public int CreditsGained { get; }
        public int TotalCreditsAfter { get; }
        public double RaidDurationSeconds { get; }
        public int Kills { get; }
        public IReadOnlyList<ItemStack> RetainedToStash { get; }
        public IReadOnlyList<ItemStack> SavedBySecureContainer { get; }
        public IReadOnlyList<ItemStack> LostOnDeath { get; }

        public RaidSummarySnapshot(
            RaidOutcome outcome,
            bool survived,
            bool extractedInfected,
            int xpGained,
            int totalXpAfter,
            int creditsGained,
            int totalCreditsAfter,
            double raidDurationSeconds,
            int kills,
            IReadOnlyList<ItemStack> retainedToStash,
            IReadOnlyList<ItemStack> savedBySecureContainer,
            IReadOnlyList<ItemStack> lostOnDeath)
        {
            Outcome = outcome;
            Survived = survived;
            ExtractedInfected = extractedInfected;
            XpGained = xpGained;
            TotalXpAfter = totalXpAfter;
            CreditsGained = creditsGained;
            TotalCreditsAfter = totalCreditsAfter;
            RaidDurationSeconds = raidDurationSeconds;
            Kills = kills;
            RetainedToStash = retainedToStash ?? Array.Empty<ItemStack>();
            SavedBySecureContainer = savedBySecureContainer ?? Array.Empty<ItemStack>();
            LostOnDeath = lostOnDeath ?? Array.Empty<ItemStack>();
        }
    }

    /// <summary>
    /// Deterministic Hub <-> Raid lifecycle enforcing ZSE's hardcore death rule:
    /// - Extraction moves carried equipment, raid loot, and secure container items into the stash and awards XP/credits.
    /// - Death permanently destroys equipped gear and carried raid loot; only secure container, existing stash, and XP survive.
    /// </summary>
    public sealed class HubRaidSession
    {
        public ItemsAndLoadoutsConfig Config { get; }
        public PlayerProfileState Profile { get; }
        public GameLoopPhase Phase { get; private set; }
        public ActiveRaidLoadout CurrentRaid { get; private set; }
        public RaidSummarySnapshot LastSummary { get; private set; }
        public int RaidCounter { get; private set; }

        public HubRaidSession(ItemsAndLoadoutsConfig config)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Profile = new PlayerProfileState(config);
            Phase = GameLoopPhase.Hub;
            CurrentRaid = null;
            LastSummary = null;
            RaidCounter = 0;
        }

        public void LoadProfileState(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            Profile.RestoreFromSave(record);
            Phase = GameLoopPhase.Hub;
            CurrentRaid = null;
            LastSummary = null;
            RaidCounter = Math.Max(0, record.RaidsCompleted);
        }

        public bool TryStartRaid(LoadoutSelection selection)
        {
            if (Phase != GameLoopPhase.Hub)
            {
                return false;
            }

            if (Profile.IsInfectedInHub)
            {
                return false;
            }

            string meleeId = string.Empty;
            if (selection.TakeMelee && Profile.Stash.TryRemove(Config.MeleeWeaponId, 1))
            {
                meleeId = Config.MeleeWeaponId;
            }

            string firearmId = string.Empty;
            if (selection.TakeFirearm && Profile.Stash.TryRemove(Config.FirearmWeaponId, 1))
            {
                firearmId = Config.FirearmWeaponId;
            }

            var raidLoadout = new ActiveRaidLoadout(meleeId, firearmId, Profile.SecureContainerCapacity);

            if (selection.AmmoCount > 0)
            {
                int clampedAmmo = Math.Min(selection.AmmoCount, Config.MaxAmmoPerRaid);
                int takenAmmo = Profile.Stash.RemoveUpTo(Config.AmmoItemId, clampedAmmo);
                if (takenAmmo > 0)
                {
                    raidLoadout.CarriedItems.TryAdd(Config.AmmoItemId, takenAmmo);
                }
            }

            if (selection.PutAntidoteInSecureContainer &&
                Profile.Stash.TryRemove(Config.AntidoteItemId, 1))
            {
                if (!raidLoadout.SecureContainer.TryAdd(Config.AntidoteItemId, 1))
                {
                    // Refund if secure container somehow had no room.
                    Profile.Stash.TryAdd(Config.AntidoteItemId, 1);
                }
            }

            CurrentRaid = raidLoadout;
            LastSummary = null;
            Phase = GameLoopPhase.InRaid;
            RaidCounter++;
            return true;
        }

        public bool TryAddRaidLoot(string itemId, int quantity, bool preferSecureContainer = false)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            if (!Config.TryGetItem(itemId, out _))
            {
                return false;
            }

            return CurrentRaid.TryAddFoundLoot(itemId, quantity, preferSecureContainer);
        }

        public bool TryConsumeRaidItem(string itemId, int quantity)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryConsumeItemFromAnyContainer(itemId, quantity);
        }

        public bool CompleteExtraction(bool isInfected, double raidDurationSeconds, int kills)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            int safeKills = Math.Max(0, kills);
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            List<ItemStack> carriedAndEquip = CurrentRaid.BuildAllCarriedAndEquipmentStacks();
            List<ItemStack> secureItems = CurrentRaid.SecureContainer.ToSortedList();

            var returnedMerged = new InventoryContainer();
            for (int i = 0; i < carriedAndEquip.Count; i++)
            {
                Profile.Stash.TryAdd(carriedAndEquip[i].ItemId, carriedAndEquip[i].Quantity);
                returnedMerged.TryAdd(carriedAndEquip[i].ItemId, carriedAndEquip[i].Quantity);
            }

            for (int i = 0; i < secureItems.Count; i++)
            {
                Profile.Stash.TryAdd(secureItems[i].ItemId, secureItems[i].Quantity);
                returnedMerged.TryAdd(secureItems[i].ItemId, secureItems[i].Quantity);
            }

            int xpGained = Config.ExtractBaseXp +
                           (CurrentRaid.FoundLootUnits * Config.XpPerLootItem) +
                           (safeKills * Config.XpPerKill);
            int creditsGained = Config.ExtractBaseCredits;

            Profile.AddXp(xpGained);
            Profile.AddCredits(creditsGained);
            Profile.SetInfectedInHub(isInfected);
            Profile.RecordRaidResult(survived: true);

            RaidOutcome outcome = isInfected ? RaidOutcome.ExtractedInfected : RaidOutcome.Extracted;
            LastSummary = new RaidSummarySnapshot(
                outcome,
                survived: true,
                extractedInfected: isInfected,
                xpGained,
                Profile.Xp,
                creditsGained,
                Profile.Credits,
                safeDuration,
                safeKills,
                returnedMerged.ToSortedList(),
                secureItems,
                Array.Empty<ItemStack>());

            CurrentRaid = null;
            Phase = GameLoopPhase.RaidSummary;
            return true;
        }

        public bool CompleteDeath(RaidOutcome deathOutcome, double raidDurationSeconds, int kills)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            if (deathOutcome != RaidOutcome.Died &&
                deathOutcome != RaidOutcome.DiedZombified &&
                deathOutcome != RaidOutcome.DiedMia)
            {
                deathOutcome = RaidOutcome.Died;
            }

            int safeKills = Math.Max(0, kills);
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            // Hardcore rule: all equipped gear and carried raid loot are permanently lost.
            List<ItemStack> lostItems = CurrentRaid.BuildAllCarriedAndEquipmentStacks();

            // Secure container contents always survive and return to stash.
            List<ItemStack> secureItems = CurrentRaid.SecureContainer.ToSortedList();
            for (int i = 0; i < secureItems.Count; i++)
            {
                Profile.Stash.TryAdd(secureItems[i].ItemId, secureItems[i].Quantity);
            }

            // Existing XP stays and minimal raid XP from survival attempt/kills is still kept.
            int xpGained = Config.DeathBaseXp + (safeKills * Config.XpPerKill);
            Profile.AddXp(xpGained);
            Profile.SetInfectedInHub(false);
            Profile.RecordRaidResult(survived: false);

            LastSummary = new RaidSummarySnapshot(
                deathOutcome,
                survived: false,
                extractedInfected: false,
                xpGained,
                Profile.Xp,
                creditsGained: 0,
                Profile.Credits,
                safeDuration,
                safeKills,
                secureItems,
                secureItems,
                lostItems);

            CurrentRaid = null;
            Phase = GameLoopPhase.RaidSummary;
            return true;
        }

        public bool ReturnToHub()
        {
            if (Phase != GameLoopPhase.RaidSummary)
            {
                return false;
            }

            Phase = GameLoopPhase.Hub;
            return true;
        }

        public bool TryPayHubTreatment(int treatmentCostCredits)
        {
            if (Phase != GameLoopPhase.Hub || !Profile.IsInfectedInHub)
            {
                return false;
            }

            if (treatmentCostCredits < 0)
            {
                return false;
            }

            if (!Profile.TrySpendCredits(treatmentCostCredits))
            {
                return false;
            }

            Profile.SetInfectedInHub(false);
            return true;
        }
    }
}
