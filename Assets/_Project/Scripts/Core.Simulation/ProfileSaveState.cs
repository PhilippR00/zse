using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Persistent player profile snapshot stored per named profile.
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class ProfileSaveRecord
    {
        public const int CurrentSchemaVersion = 8;
        public const int CurrentSkillTreeVersion = 2;
        public const string DefaultSectorId = "sector_01_lindenstrasse";

        public string ProfileId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string CreatedUtc { get; set; } = string.Empty;
        public string LastPlayedUtc { get; set; } = string.Empty;
        public int Credits { get; set; }
        public int Xp { get; set; }
        public int RaidsCompleted { get; set; }
        public int RaidsExtracted { get; set; }
        public int RaidsDied { get; set; }
        public bool IsInfectedInHub { get; set; }
        public int SecureContainerCapacity { get; set; } = 3;
        public int BackpackGridWidth { get; set; } = 6;
        public int BackpackGridHeight { get; set; } = 5;
        public int SecureGridWidth { get; set; } = 2;
        public int SecureGridHeight { get; set; } = 2;
        public int StashGridWidth { get; set; } = 10;
        public int StashGridHeight { get; set; } = 12;
        public List<ItemStack> Stash { get; set; } = new List<ItemStack>();
        public List<GridPlacementSaveData> StashGridPlacements { get; set; } = new List<GridPlacementSaveData>();
        public List<GridPlacementSaveData> LoadoutBackpackPlacements { get; set; } = new List<GridPlacementSaveData>();
        public List<GridPlacementSaveData> LoadoutSecurePlacements { get; set; } = new List<GridPlacementSaveData>();
        public LoadoutSelection LastLoadout { get; set; } = new LoadoutSelection(
            true,
            true,
            24,
            true,
            1,
            0,
            1,
            1,
            "melee_crowbar",
            "gun_pistol_9mm",
            "ammo_9mm",
            WeaponAttachmentFlags.None);
        public string SelectedSectorId { get; set; } = DefaultSectorId;
        public RaidTimeOfDayPreset PreferredTimeOfDay { get; set; } = RaidTimeOfDayPreset.LateAutumnDay;
        public bool VehicleUnlocked { get; set; }
        public int BunkerWorkbenchLevel { get; set; } = 1;
        public int BunkerMedbayLevel { get; set; } = 1;
        public int BunkerGarageLevel { get; set; } = 0;
        public int CrewCount { get; set; } = 1;
        public List<TraderProgressSaveData> TraderReputation { get; set; } = new List<TraderProgressSaveData>();
        public List<string> RecruitedCrewRoles { get; set; } = new List<string>();
        public bool IsCrewUndersupplied { get; set; }
        public int SkillTreeVersion { get; set; } = CurrentSkillTreeVersion;
        public bool PendingSkillTreeMigrationNotice { get; set; }
        public List<SkillRankSaveData> SkillRanks { get; set; } = new List<SkillRankSaveData>();
        public List<ActiveContractState> ActiveContracts { get; set; } = new List<ActiveContractState>();
        public List<string> CompletedStoryContractIds { get; set; } = new List<string>();
        public List<string> ClaimedRepeatableContractIds { get; set; } = new List<string>();
        public uint ContractRotationSeed { get; set; }
        public int ContractRotationCounter { get; set; }
        public List<ContractDefinitionData> OfferedRepeatableContracts { get; set; } = new List<ContractDefinitionData>();

        public int GetStashItemCount(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return 0;
            }

            string target = itemId.Trim();
            int total = 0;
            if (Stash != null)
            {
                for (int i = 0; i < Stash.Count; i++)
                {
                    if (string.Equals(Stash[i].ItemId, target, StringComparison.Ordinal) && Stash[i].Quantity > 0)
                    {
                        total += Stash[i].Quantity;
                    }
                }
            }

            if (total == 0 && (Stash == null || Stash.Count == 0) && StashGridPlacements != null)
            {
                for (int i = 0; i < StashGridPlacements.Count; i++)
                {
                    if (string.Equals(StashGridPlacements[i].ItemId, target, StringComparison.Ordinal) && StashGridPlacements[i].Quantity > 0)
                    {
                        total += StashGridPlacements[i].Quantity;
                    }
                }
            }

            return total;
        }

        public float GetSurvivalRatePercent()
        {
            if (RaidsCompleted <= 0)
            {
                return 0f;
            }

            float ratio = (float)RaidsExtracted / RaidsCompleted;
            return Math.Clamp(ratio * 100f, 0f, 100f);
        }

        public ProfileSaveRecord Clone()
        {
            var stashCopy = new List<ItemStack>(Stash != null ? Stash.Count : 0);
            if (Stash != null)
            {
                for (int i = 0; i < Stash.Count; i++)
                {
                    stashCopy.Add(Stash[i]);
                }
            }

            var gridCopy = new List<GridPlacementSaveData>(StashGridPlacements != null ? StashGridPlacements.Count : 0);
            if (StashGridPlacements != null)
            {
                for (int i = 0; i < StashGridPlacements.Count; i++)
                {
                    gridCopy.Add(StashGridPlacements[i]);
                }
            }

            var bpCopy = new List<GridPlacementSaveData>(LoadoutBackpackPlacements != null ? LoadoutBackpackPlacements.Count : 0);
            if (LoadoutBackpackPlacements != null)
            {
                for (int i = 0; i < LoadoutBackpackPlacements.Count; i++)
                {
                    bpCopy.Add(LoadoutBackpackPlacements[i]);
                }
            }

            var secCopy = new List<GridPlacementSaveData>(LoadoutSecurePlacements != null ? LoadoutSecurePlacements.Count : 0);
            if (LoadoutSecurePlacements != null)
            {
                for (int i = 0; i < LoadoutSecurePlacements.Count; i++)
                {
                    secCopy.Add(LoadoutSecurePlacements[i]);
                }
            }

            var traderCopy = new List<TraderProgressSaveData>(TraderReputation != null ? TraderReputation.Count : 0);
            if (TraderReputation != null)
            {
                for (int i = 0; i < TraderReputation.Count; i++)
                {
                    traderCopy.Add(TraderReputation[i]);
                }
            }

            var crewCopy = new List<string>(RecruitedCrewRoles != null ? RecruitedCrewRoles.Count : 0);
            if (RecruitedCrewRoles != null)
            {
                for (int i = 0; i < RecruitedCrewRoles.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(RecruitedCrewRoles[i]))
                    {
                        crewCopy.Add(RecruitedCrewRoles[i].Trim());
                    }
                }
            }

            var skillsCopy = new List<SkillRankSaveData>(SkillRanks != null ? SkillRanks.Count : 0);
            if (SkillRanks != null)
            {
                for (int i = 0; i < SkillRanks.Count; i++)
                {
                    skillsCopy.Add(SkillRanks[i]);
                }
            }

            var activeContractsCopy = new List<ActiveContractState>(ActiveContracts != null ? ActiveContracts.Count : 0);
            if (ActiveContracts != null)
            {
                for (int i = 0; i < ActiveContracts.Count; i++)
                {
                    if (ActiveContracts[i] != null && !string.IsNullOrWhiteSpace(ActiveContracts[i].ContractId))
                    {
                        activeContractsCopy.Add(ActiveContracts[i].Clone());
                    }
                }
            }

            var completedContractsCopy = new List<string>(CompletedStoryContractIds != null ? CompletedStoryContractIds.Count : 0);
            if (CompletedStoryContractIds != null)
            {
                for (int i = 0; i < CompletedStoryContractIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(CompletedStoryContractIds[i]))
                    {
                        completedContractsCopy.Add(CompletedStoryContractIds[i].Trim());
                    }
                }
            }

            var claimedRepeatablesCopy = new List<string>(ClaimedRepeatableContractIds != null ? ClaimedRepeatableContractIds.Count : 0);
            if (ClaimedRepeatableContractIds != null)
            {
                for (int i = 0; i < ClaimedRepeatableContractIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(ClaimedRepeatableContractIds[i]))
                    {
                        claimedRepeatablesCopy.Add(ClaimedRepeatableContractIds[i].Trim());
                    }
                }
            }

            var offeredRepeatablesCopy = new List<ContractDefinitionData>(OfferedRepeatableContracts != null ? OfferedRepeatableContracts.Count : 0);
            if (OfferedRepeatableContracts != null)
            {
                for (int i = 0; i < OfferedRepeatableContracts.Count; i++)
                {
                    if (OfferedRepeatableContracts[i] != null && !string.IsNullOrWhiteSpace(OfferedRepeatableContracts[i].contractId))
                    {
                        offeredRepeatablesCopy.Add(ContractDefinition.CloneData(OfferedRepeatableContracts[i]));
                    }
                }
            }

            return new ProfileSaveRecord
            {
                ProfileId = ProfileId ?? string.Empty,
                DisplayName = DisplayName ?? string.Empty,
                SchemaVersion = SchemaVersion > 0 ? SchemaVersion : CurrentSchemaVersion,
                CreatedUtc = CreatedUtc ?? string.Empty,
                LastPlayedUtc = LastPlayedUtc ?? string.Empty,
                Credits = Math.Max(0, Credits),
                Xp = Math.Max(0, Xp),
                RaidsCompleted = Math.Max(0, RaidsCompleted),
                RaidsExtracted = Math.Max(0, RaidsExtracted),
                RaidsDied = Math.Max(0, RaidsDied),
                IsInfectedInHub = IsInfectedInHub,
                SecureContainerCapacity = Math.Max(1, SecureContainerCapacity),
                BackpackGridWidth = Math.Max(2, BackpackGridWidth),
                BackpackGridHeight = Math.Max(2, BackpackGridHeight),
                SecureGridWidth = Math.Max(1, SecureGridWidth),
                SecureGridHeight = Math.Max(1, SecureGridHeight),
                StashGridWidth = Math.Max(4, StashGridWidth),
                StashGridHeight = Math.Max(4, StashGridHeight),
                Stash = stashCopy,
                StashGridPlacements = gridCopy,
                LoadoutBackpackPlacements = bpCopy,
                LoadoutSecurePlacements = secCopy,
                LastLoadout = LastLoadout,
                SelectedSectorId = string.IsNullOrWhiteSpace(SelectedSectorId) ? DefaultSectorId : SelectedSectorId.Trim(),
                PreferredTimeOfDay = PreferredTimeOfDay,
                VehicleUnlocked = VehicleUnlocked,
                BunkerWorkbenchLevel = Math.Max(0, BunkerWorkbenchLevel),
                BunkerMedbayLevel = Math.Max(0, BunkerMedbayLevel),
                BunkerGarageLevel = Math.Max(0, BunkerGarageLevel),
                CrewCount = Math.Max(1, CrewCount),
                TraderReputation = traderCopy,
                RecruitedCrewRoles = crewCopy,
                IsCrewUndersupplied = IsCrewUndersupplied,
                SkillTreeVersion = SkillTreeVersion > 0 ? SkillTreeVersion : CurrentSkillTreeVersion,
                PendingSkillTreeMigrationNotice = PendingSkillTreeMigrationNotice,
                SkillRanks = skillsCopy,
                ActiveContracts = activeContractsCopy,
                CompletedStoryContractIds = completedContractsCopy,
                ClaimedRepeatableContractIds = claimedRepeatablesCopy,
                ContractRotationSeed = ContractRotationSeed,
                ContractRotationCounter = Math.Max(0, ContractRotationCounter),
                OfferedRepeatableContracts = offeredRepeatablesCopy
            };
        }
    }

    /// <summary>
    /// Deterministic multi-profile catalog managing creation, selection, deletion, and session sync.
    /// </summary>
    public sealed class ProfileCatalogState
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultDisplayName = "Überlebender";

        private readonly List<ProfileSaveRecord> _profiles = new List<ProfileSaveRecord>();

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string ActiveProfileId { get; private set; } = string.Empty;
        public IReadOnlyList<ProfileSaveRecord> Profiles => _profiles;

        public ProfileSaveRecord ActiveProfile => FindById(ActiveProfileId);

        public ProfileSaveRecord FindById(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return null;
            }

            string trimmed = profileId.Trim();
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].ProfileId, trimmed, StringComparison.Ordinal))
                {
                    return _profiles[i];
                }
            }

            return null;
        }

        public bool TryGetProfile(string profileId, out ProfileSaveRecord record)
        {
            record = FindById(profileId);
            return record != null;
        }

        public ProfileSaveRecord CreateProfile(string displayName, ItemsAndLoadoutsConfig config, DateTime utcNow)
        {
            ItemsAndLoadoutsConfig effectiveConfig = config ?? ItemsAndLoadoutsConfig.Default();
            string baseName = SanitizeDisplayName(displayName);
            string uniqueName = MakeUniqueDisplayName(baseName);
            string uniqueId = MakeUniqueProfileId(uniqueName);
            string isoNow = FormatUtcTimestamp(utcNow);

            var stashContainer = new InventoryContainer();
            var stashGrid = InventoryGrid.CreateUnlimitedList();
            for (int i = 0; i < effectiveConfig.StartingStash.Count; i++)
            {
                ItemStack stack = effectiveConfig.StartingStash[i];
                stashContainer.TryAdd(stack.ItemId, stack.Quantity);
                stashGrid.TryAutoAdd(stack.ItemId, stack.Quantity, effectiveConfig);
            }

            var record = new ProfileSaveRecord
            {
                ProfileId = uniqueId,
                DisplayName = uniqueName,
                SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion,
                CreatedUtc = isoNow,
                LastPlayedUtc = isoNow,
                Credits = effectiveConfig.StartingCredits,
                Xp = effectiveConfig.StartingXp,
                RaidsCompleted = 0,
                RaidsExtracted = 0,
                RaidsDied = 0,
                IsInfectedInHub = false,
                SecureContainerCapacity = effectiveConfig.SecureContainerCapacity,
                BackpackGridWidth = effectiveConfig.BackpackGridWidth,
                BackpackGridHeight = effectiveConfig.BackpackGridHeight,
                SecureGridWidth = effectiveConfig.SecureGridWidth,
                SecureGridHeight = effectiveConfig.SecureGridHeight,
                StashGridWidth = effectiveConfig.StashGridWidth,
                StashGridHeight = effectiveConfig.StashGridHeight,
                Stash = stashContainer.ToSortedList(),
                StashGridPlacements = stashGrid.ExportPlacements(),
                LastLoadout = effectiveConfig.CreateDefaultLoadoutSelection(),
                SelectedSectorId = ProfileSaveRecord.DefaultSectorId,
                PreferredTimeOfDay = RaidTimeOfDayPreset.LateAutumnDay,
                VehicleUnlocked = false,
                BunkerWorkbenchLevel = 1,
                BunkerMedbayLevel = 1,
                BunkerGarageLevel = 0,
                CrewCount = 1,
                SkillTreeVersion = ProfileSaveRecord.CurrentSkillTreeVersion,
                PendingSkillTreeMigrationNotice = false,
                ContractRotationSeed = ContractService.DeriveRotationSeed(uniqueId),
                ContractRotationCounter = 0
            };

            _profiles.Add(record);
            ActiveProfileId = record.ProfileId;
            return record;
        }

        public bool TrySelectProfile(string profileId)
        {
            ProfileSaveRecord found = FindById(profileId);
            if (found == null)
            {
                return false;
            }

            ActiveProfileId = found.ProfileId;
            return true;
        }

        /// <summary>
        /// Issue #40: Writes the live hub session back into the CURRENTLY active profile record.
        /// Must run BEFORE <see cref="CreateProfile"/> / <see cref="TrySelectProfile"/> swap the active profile,
        /// otherwise any unsaved session state of the previous profile is lost once the session is re-hydrated.
        /// </summary>
        public bool CaptureActiveProfileFromSession(
            HubRaidSession session,
            LoadoutSelection loadout,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            DateTime utcNow)
        {
            if (session == null || string.IsNullOrEmpty(ActiveProfileId))
            {
                return false;
            }

            return UpdateProfileFromSession(ActiveProfileId, session, loadout, sectorId, timeOfDay, utcNow);
        }

        public bool TryDeleteProfile(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return false;
            }

            string trimmed = profileId.Trim();
            int removeIndex = -1;
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].ProfileId, trimmed, StringComparison.Ordinal))
                {
                    removeIndex = i;
                    break;
                }
            }

            if (removeIndex < 0)
            {
                return false;
            }

            bool wasActive = string.Equals(ActiveProfileId, trimmed, StringComparison.Ordinal);
            _profiles.RemoveAt(removeIndex);

            if (wasActive)
            {
                ActiveProfileId = _profiles.Count > 0 ? _profiles[0].ProfileId : string.Empty;
            }

            return true;
        }

        public bool UpdateProfileFromSession(
            string profileId,
            HubRaidSession session,
            LoadoutSelection loadout,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            DateTime utcNow)
        {
            if (session == null)
            {
                return false;
            }

            ProfileSaveRecord target = FindById(profileId);
            if (target == null)
            {
                return false;
            }

            session.Profile.ReconcileStashGridWithLegacyContainer();
            target.SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion;
            target.Credits = Math.Max(0, session.Profile.Credits);
            target.Xp = Math.Max(0, session.Profile.Xp);
            target.RaidsCompleted = Math.Max(0, session.Profile.RaidsCompleted);
            target.RaidsExtracted = Math.Max(0, session.Profile.RaidsExtracted);
            target.RaidsDied = Math.Max(0, session.Profile.RaidsDied);
            target.IsInfectedInHub = session.Profile.IsInfectedInHub;
            target.SecureContainerCapacity = Math.Max(1, session.Profile.SecureContainerCapacity);
            target.BackpackGridWidth = Math.Max(2, session.Profile.BackpackGridWidth);
            target.BackpackGridHeight = Math.Max(2, session.Profile.BackpackGridHeight);
            target.SecureGridWidth = Math.Max(1, session.Profile.SecureGridWidth);
            target.SecureGridHeight = Math.Max(1, session.Profile.SecureGridHeight);
            target.StashGridWidth = Math.Max(4, target.StashGridWidth > 0 ? target.StashGridWidth : 10);
            target.StashGridHeight = Math.Max(4, target.StashGridHeight > 0 ? target.StashGridHeight : 12);
            target.Stash = session.Profile.Stash.ToSortedList();
            target.StashGridPlacements = session.Profile.StashGrid.ExportPlacements();
            target.LoadoutBackpackPlacements = session.Profile.LoadoutBackpackGrid.ExportPlacements();
            target.LoadoutSecurePlacements = session.Profile.LoadoutSecureGrid.ExportPlacements();
            if (loadout.HasExplicitDualSlots && session.Phase == GameLoopPhase.Hub)
            {
                target.LastLoadout = loadout;
            }
            else if (session.Phase == GameLoopPhase.RaidSummary)
            {
                // Issue #60 & #199: After extraction/death, sync both general weapon slots & bound mods strictly from Stash.
                string s1Id = session.Profile.SelectedSlot1WeaponId;
                string s2Id = session.Profile.SelectedSlot2WeaponId;
                bool sameId = !string.IsNullOrWhiteSpace(s1Id) && string.Equals(s1Id, s2Id, StringComparison.Ordinal);
                bool hasSlot1InStash = !string.IsNullOrWhiteSpace(s1Id) && session.Profile.Stash.GetCount(s1Id) > 0;
                bool hasSlot2InStash = !string.IsNullOrWhiteSpace(s2Id) && session.Profile.Stash.GetCount(s2Id) >= (sameId ? 2 : 1);
                bool reqTake1 = loadout.HasExplicitDualSlots ? loadout.TakeSlot1 : loadout.TakeMelee;
                bool reqTake2 = loadout.HasExplicitDualSlots ? loadout.TakeSlot2 : loadout.TakeFirearm;
                target.LastLoadout = new LoadoutSelection(
                    reqTake1 && hasSlot1InStash,
                    s1Id,
                    hasSlot1InStash ? session.Profile.EquippedSlot1Attachments : WeaponAttachmentFlags.None,
                    reqTake2 && hasSlot2InStash,
                    s2Id,
                    hasSlot2InStash ? session.Profile.EquippedSlot2Attachments : WeaponAttachmentFlags.None,
                    loadout.AmmoCount,
                    loadout.PutAntidoteInSecureContainer,
                    loadout.BandageCount,
                    loadout.MedkitCount,
                    loadout.FoodCount,
                    loadout.WaterCount,
                    session.Profile.SelectedSlot1AmmoItemId,
                    session.Profile.SelectedSlot2AmmoItemId);
            }
            else if (loadout.HasExplicitWeaponSelection && session.Phase == GameLoopPhase.Hub)
            {
                target.LastLoadout = new LoadoutSelection(
                    loadout.TakeSlot1,
                    session.Profile.SelectedSlot1WeaponId,
                    session.Profile.EquippedSlot1Attachments,
                    loadout.TakeSlot2,
                    session.Profile.SelectedSlot2WeaponId,
                    session.Profile.EquippedSlot2Attachments,
                    loadout.AmmoCount,
                    loadout.PutAntidoteInSecureContainer,
                    loadout.BandageCount,
                    loadout.MedkitCount,
                    loadout.FoodCount,
                    loadout.WaterCount,
                    session.Profile.SelectedSlot1AmmoItemId,
                    session.Profile.SelectedSlot2AmmoItemId);
            }
            else
            {
                // Issue #60 & #199: While InRaid (or without explicit selection), persist only Stash-backed weapon slots & mods.
                bool reqTake1 = loadout.HasExplicitDualSlots ? loadout.TakeSlot1 : loadout.TakeMelee;
                bool reqTake2 = loadout.HasExplicitDualSlots ? loadout.TakeSlot2 : loadout.TakeFirearm;
                target.LastLoadout = new LoadoutSelection(
                    reqTake1,
                    session.Profile.SelectedSlot1WeaponId,
                    session.Profile.EquippedSlot1Attachments,
                    reqTake2,
                    session.Profile.SelectedSlot2WeaponId,
                    session.Profile.EquippedSlot2Attachments,
                    loadout.AmmoCount,
                    loadout.PutAntidoteInSecureContainer,
                    loadout.BandageCount,
                    loadout.MedkitCount,
                    loadout.FoodCount,
                    loadout.WaterCount,
                    session.Profile.SelectedSlot1AmmoItemId,
                    session.Profile.SelectedSlot2AmmoItemId);
            }
            if (!string.IsNullOrWhiteSpace(sectorId))
            {
                target.SelectedSectorId = sectorId.Trim();
            }
            else if (string.IsNullOrWhiteSpace(target.SelectedSectorId))
            {
                target.SelectedSectorId = ProfileSaveRecord.DefaultSectorId;
            }

            target.PreferredTimeOfDay = timeOfDay;
            target.VehicleUnlocked = session.Profile.VehicleUnlocked;
            target.BunkerWorkbenchLevel = Math.Clamp(session.Profile.BunkerWorkbenchLevel, 1, 3);
            target.BunkerMedbayLevel = Math.Clamp(session.Profile.BunkerMedbayLevel, 1, 3);
            target.BunkerGarageLevel = Math.Clamp(session.Profile.BunkerGarageLevel, 0, 3);
            target.RecruitedCrewRoles = session.Profile.ExportRecruitedCrewRoles();
            target.IsCrewUndersupplied = session.Profile.IsCrewUndersupplied;
            target.CrewCount = target.RecruitedCrewRoles.Count > 0
                ? 1 + target.RecruitedCrewRoles.Count
                : Math.Max(1, session.Profile.CrewCount);
            target.TraderReputation = session.Profile.ExportTraderProgress();
            target.SkillTreeVersion = session.Profile.SkillTreeVersion > 0
                ? session.Profile.SkillTreeVersion
                : ProfileSaveRecord.CurrentSkillTreeVersion;
            target.PendingSkillTreeMigrationNotice = session.Profile.HasPendingSkillTreeMigrationNotice;
            target.SkillRanks = session.Profile.ExportSkillRanks();
            target.ActiveContracts = session.Profile.ExportActiveContracts();
            target.CompletedStoryContractIds = session.Profile.ExportCompletedStoryContractIds();
            target.ClaimedRepeatableContractIds = session.Profile.ExportClaimedRepeatableContractIds();
            target.ContractRotationSeed = session.Profile.ContractRotationSeed != 0u
                ? session.Profile.ContractRotationSeed
                : ContractService.DeriveRotationSeed(target.ProfileId);
            target.ContractRotationCounter = Math.Max(0, session.Profile.ContractRotationCounter);
            target.OfferedRepeatableContracts = session.Profile.ExportOfferedRepeatableContracts();
            target.LastPlayedUtc = FormatUtcTimestamp(utcNow);
            return true;
        }

        public HubRaidSession ApplyProfileToSession(ProfileSaveRecord record, ItemsAndLoadoutsConfig config)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            ItemsAndLoadoutsConfig effectiveConfig = config ?? ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(effectiveConfig);
            session.LoadProfileState(record);
            return session;
        }

        public void UpsertProfile(ProfileSaveRecord record, bool selectIfNoneActive = true)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (string.IsNullOrWhiteSpace(record.ProfileId))
            {
                throw new ArgumentException("ProfileId must not be empty.", nameof(record));
            }

            ProfileSaveRecord normalized = record.Clone();
            normalized.ProfileId = normalized.ProfileId.Trim();
            normalized.DisplayName = SanitizeDisplayName(normalized.DisplayName);

            for (int i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].ProfileId, normalized.ProfileId, StringComparison.Ordinal))
                {
                    _profiles[i] = normalized;
                    if (selectIfNoneActive && string.IsNullOrEmpty(ActiveProfileId))
                    {
                        ActiveProfileId = normalized.ProfileId;
                    }

                    return;
                }
            }

            _profiles.Add(normalized);
            if (selectIfNoneActive && string.IsNullOrEmpty(ActiveProfileId))
            {
                ActiveProfileId = normalized.ProfileId;
            }
        }

        public static string FormatUtcTimestamp(DateTime utcNow)
        {
            DateTime normalized = utcNow.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)
                : utcNow.ToUniversalTime();
            return normalized.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        private static string SanitizeDisplayName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return DefaultDisplayName;
            }

            string trimmed = rawName.Trim();
            if (trimmed.Length > 32)
            {
                trimmed = trimmed.Substring(0, 32).Trim();
            }

            return string.IsNullOrWhiteSpace(trimmed) ? DefaultDisplayName : trimmed;
        }

        private string MakeUniqueDisplayName(string baseName)
        {
            if (!HasDisplayName(baseName))
            {
                return baseName;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate = string.Format(CultureInfo.InvariantCulture, "{0} {1}", baseName, suffix);
                if (!HasDisplayName(candidate))
                {
                    return candidate;
                }
            }

            return string.Format(CultureInfo.InvariantCulture, "{0} {1}", baseName, _profiles.Count + 1);
        }

        private bool HasDisplayName(string candidate)
        {
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (string.Equals(_profiles[i].DisplayName, candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private string MakeUniqueProfileId(string displayName)
        {
            string slug = BuildSlug(displayName);
            if (FindById(slug) == null)
            {
                return slug;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate = string.Format(CultureInfo.InvariantCulture, "{0}_{1}", slug, suffix);
                if (FindById(candidate) == null)
                {
                    return candidate;
                }
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}_{1}", slug, _profiles.Count + 1);
        }

        public static string BuildSlug(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "profile";
            }

            var sb = new StringBuilder(raw.Length);
            bool lastWasUnderscore = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = char.ToLowerInvariant(raw[i]);
                if (ch == 'ä')
                {
                    sb.Append("ae");
                    lastWasUnderscore = false;
                }
                else if (ch == 'ö')
                {
                    sb.Append("oe");
                    lastWasUnderscore = false;
                }
                else if (ch == 'ü')
                {
                    sb.Append("ue");
                    lastWasUnderscore = false;
                }
                else if (ch == 'ß')
                {
                    sb.Append("ss");
                    lastWasUnderscore = false;
                }
                else if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
                {
                    sb.Append(ch);
                    lastWasUnderscore = false;
                }
                else if (!lastWasUnderscore && sb.Length > 0)
                {
                    sb.Append('_');
                    lastWasUnderscore = true;
                }

                if (sb.Length >= 32)
                {
                    break;
                }
            }

            string slug = sb.ToString().Trim('_');
            return string.IsNullOrEmpty(slug) ? "profile" : slug;
        }
    }
}
