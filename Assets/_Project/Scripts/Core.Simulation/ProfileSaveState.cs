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
        public const int CurrentSchemaVersion = 4;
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
        public int SecureContainerCapacity { get; set; } = 2;
        public int BackpackGridWidth { get; set; } = 6;
        public int BackpackGridHeight { get; set; } = 5;
        public int SecureGridWidth { get; set; } = 2;
        public int SecureGridHeight { get; set; } = 2;
        public int StashGridWidth { get; set; } = 10;
        public int StashGridHeight { get; set; } = 12;
        public List<ItemStack> Stash { get; set; } = new List<ItemStack>();
        public List<GridPlacementSaveData> StashGridPlacements { get; set; } = new List<GridPlacementSaveData>();
        public LoadoutSelection LastLoadout { get; set; } = new LoadoutSelection(true, true, 24, true, 1, 0, 1, 1);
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
        public List<SkillRankSaveData> SkillRanks { get; set; } = new List<SkillRankSaveData>();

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
                SkillRanks = skillsCopy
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
            var stashGrid = new InventoryGrid(effectiveConfig.StashGridWidth, effectiveConfig.StashGridHeight);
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
                CrewCount = 1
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
            target.StashGridWidth = Math.Max(4, session.Profile.StashGrid.Width);
            target.StashGridHeight = Math.Max(4, session.Profile.StashGrid.Height);
            target.Stash = session.Profile.Stash.ToSortedList();
            target.StashGridPlacements = session.Profile.StashGrid.ExportPlacements();
            target.LastLoadout = loadout;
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
            target.SkillRanks = session.Profile.ExportSkillRanks();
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

    /// <summary>
    /// Deterministic, zero-dependency JSON serializer for profiles and profile catalogs.
    /// Compatible with .NET Standard 2.1 (Unity 6.7 LTS) and .NET 10 (Tests.Headless).
    /// </summary>
    public static class ProfileSaveSerializer
    {
        public static string SerializeProfile(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            var sb = new StringBuilder(512);
            WriteProfileObject(sb, record, indentLevel: 0);
            sb.Append('\n');
            return sb.ToString();
        }

        public static ProfileSaveRecord DeserializeProfile(string json)
        {
            if (!TryDeserializeProfile(json, out ProfileSaveRecord record, out string error))
            {
                throw new FormatException(error);
            }

            return record;
        }

        public static bool TryDeserializeProfile(string json, out ProfileSaveRecord record, out string error)
        {
            record = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Profile JSON is null or empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid profile JSON: " + parseError;
                return false;
            }

            if (!TryParseProfileObject(root, out record, out string modelError))
            {
                error = "Invalid profile data: " + modelError;
                return false;
            }

            return true;
        }

        public static string SerializeCatalog(ProfileCatalogState catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var sb = new StringBuilder(1024);
            sb.Append("{\n");
            SimpleJsonCodec.WriteIntProperty(sb, "schemaVersion", catalog.SchemaVersion > 0 ? catalog.SchemaVersion : ProfileCatalogState.CurrentSchemaVersion, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeProfileId", catalog.ActiveProfileId ?? string.Empty, 1, trailingComma: true);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"profiles\": [");

            if (catalog.Profiles.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < catalog.Profiles.Count; i++)
                {
                    SimpleJsonCodec.WriteIndent(sb, 2);
                    WriteProfileObject(sb, catalog.Profiles[i], indentLevel: 2);
                    if (i < catalog.Profiles.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, 1);
            }

            sb.Append("]\n}\n");
            return sb.ToString();
        }

        public static ProfileCatalogState DeserializeCatalog(string json)
        {
            if (!TryDeserializeCatalog(json, out ProfileCatalogState catalog, out string error))
            {
                throw new FormatException(error);
            }

            return catalog;
        }

        public static bool TryDeserializeCatalog(string json, out ProfileCatalogState catalog, out string error)
        {
            catalog = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Profile catalog JSON is null or empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid profile catalog JSON: " + parseError;
                return false;
            }

            var result = new ProfileCatalogState();
            if (SimpleJsonCodec.TryGetInt(root, "schemaVersion", out int schemaVersion) && schemaVersion > 0)
            {
                result.SchemaVersion = schemaVersion;
            }

            if (!SimpleJsonCodec.TryGetArray(root, "profiles", out List<object> profilesArray))
            {
                error = "Profile catalog JSON is missing a valid 'profiles' array.";
                return false;
            }

            for (int i = 0; i < profilesArray.Count; i++)
            {
                if (!(profilesArray[i] is Dictionary<string, object> profileObj))
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Profile entry at index {0} is not a JSON object.", i);
                    return false;
                }

                if (!TryParseProfileObject(profileObj, out ProfileSaveRecord parsedProfile, out string itemError))
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Invalid profile at index {0}: {1}", i, itemError);
                    return false;
                }

                result.UpsertProfile(parsedProfile, selectIfNoneActive: false);
            }

            if (SimpleJsonCodec.TryGetString(root, "activeProfileId", out string activeId) &&
                !string.IsNullOrWhiteSpace(activeId))
            {
                if (!result.TrySelectProfile(activeId) && result.Profiles.Count > 0)
                {
                    result.TrySelectProfile(result.Profiles[0].ProfileId);
                }
            }
            else if (result.Profiles.Count > 0)
            {
                result.TrySelectProfile(result.Profiles[0].ProfileId);
            }

            catalog = result;
            return true;
        }

        private static void WriteProfileObject(StringBuilder sb, ProfileSaveRecord record, int indentLevel)
        {
            int childIndent = indentLevel + 1;
            sb.Append("{\n");
            SimpleJsonCodec.WriteIntProperty(sb, "schemaVersion", record.SchemaVersion > 0 ? record.SchemaVersion : ProfileSaveRecord.CurrentSchemaVersion, childIndent, true);
            SimpleJsonCodec.WriteStringProperty(sb, "profileId", record.ProfileId ?? string.Empty, childIndent, true);
            SimpleJsonCodec.WriteStringProperty(sb, "displayName", record.DisplayName ?? string.Empty, childIndent, true);
            SimpleJsonCodec.WriteStringProperty(sb, "createdUtc", record.CreatedUtc ?? string.Empty, childIndent, true);
            SimpleJsonCodec.WriteStringProperty(sb, "lastPlayedUtc", record.LastPlayedUtc ?? string.Empty, childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "credits", Math.Max(0, record.Credits), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "xp", Math.Max(0, record.Xp), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidsCompleted", Math.Max(0, record.RaidsCompleted), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidsExtracted", Math.Max(0, record.RaidsExtracted), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidsDied", Math.Max(0, record.RaidsDied), childIndent, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isInfectedInHub", record.IsInfectedInHub, childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "secureContainerCapacity", Math.Max(1, record.SecureContainerCapacity), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "backpackGridWidth", Math.Max(2, record.BackpackGridWidth), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "backpackGridHeight", Math.Max(2, record.BackpackGridHeight), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "secureGridWidth", Math.Max(1, record.SecureGridWidth), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "secureGridHeight", Math.Max(1, record.SecureGridHeight), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "stashGridWidth", Math.Max(4, record.StashGridWidth), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "stashGridHeight", Math.Max(4, record.StashGridHeight), childIndent, true);

            // Deterministic sorted stash (v1 compatible aggregate)
            var sortedStash = BuildSortedStash(record.Stash);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"stash\": [");
            if (sortedStash.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedStash.Count; i++)
                {
                    SimpleJsonCodec.WriteIndent(sb, childIndent + 1);
                    sb.Append("{\"itemId\": \"");
                    SimpleJsonCodec.AppendEscaped(sb, sortedStash[i].ItemId);
                    sb.Append("\", \"quantity\": ");
                    sb.Append(sortedStash[i].Quantity.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                    if (i < sortedStash.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, childIndent);
            }

            sb.Append("],\n");

            // Deterministic 2D stash grid placements (v2)
            var sortedPlacements = BuildSortedPlacements(record.StashGridPlacements);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"stashGridPlacements\": [");
            if (sortedPlacements.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedPlacements.Count; i++)
                {
                    GridPlacementSaveData p = sortedPlacements[i];
                    SimpleJsonCodec.WriteIndent(sb, childIndent + 1);
                    sb.Append("{\"itemId\": \"");
                    SimpleJsonCodec.AppendEscaped(sb, p.ItemId);
                    sb.Append("\", \"quantity\": ");
                    sb.Append(p.Quantity.ToString(CultureInfo.InvariantCulture));
                    sb.Append(", \"x\": ");
                    sb.Append(p.X.ToString(CultureInfo.InvariantCulture));
                    sb.Append(", \"y\": ");
                    sb.Append(p.Y.ToString(CultureInfo.InvariantCulture));
                    sb.Append(", \"rotated\": ");
                    sb.Append(p.IsRotated ? "true" : "false");
                    sb.Append('}');
                    if (i < sortedPlacements.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, childIndent);
            }

            sb.Append("],\n");

            // Loadout
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"lastLoadout\": {\n");
            SimpleJsonCodec.WriteBoolProperty(sb, "takeMelee", record.LastLoadout.TakeMelee, childIndent + 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "takeFirearm", record.LastLoadout.TakeFirearm, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "ammoCount", Math.Max(0, record.LastLoadout.AmmoCount), childIndent + 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "putAntidoteInSecureContainer", record.LastLoadout.PutAntidoteInSecureContainer, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "bandageCount", Math.Max(0, record.LastLoadout.BandageCount), childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "medkitCount", Math.Max(0, record.LastLoadout.MedkitCount), childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "foodCount", Math.Max(0, record.LastLoadout.FoodCount), childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "waterCount", Math.Max(0, record.LastLoadout.WaterCount), childIndent + 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "takeBow", record.LastLoadout.TakeBow, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "arrowCount", Math.Max(0, record.LastLoadout.ArrowCount), childIndent + 1, false);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("},\n");

            string sectorId = string.IsNullOrWhiteSpace(record.SelectedSectorId)
                ? ProfileSaveRecord.DefaultSectorId
                : record.SelectedSectorId.Trim();
            SimpleJsonCodec.WriteStringProperty(sb, "selectedSectorId", sectorId, childIndent, true);
            SimpleJsonCodec.WriteStringProperty(sb, "preferredTimeOfDay", record.PreferredTimeOfDay.ToString(), childIndent, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "vehicleUnlocked", record.VehicleUnlocked, childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "bunkerWorkbenchLevel", Math.Max(0, record.BunkerWorkbenchLevel), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "bunkerMedbayLevel", Math.Max(0, record.BunkerMedbayLevel), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "bunkerGarageLevel", Math.Max(0, record.BunkerGarageLevel), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "crewCount", Math.Max(1, record.CrewCount), childIndent, true);

            // Deterministic trader reputation volumes (v3)
            var sortedTraders = BuildSortedTraderReputation(record.TraderReputation);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"traderReputation\": [");
            if (sortedTraders.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedTraders.Count; i++)
                {
                    TraderProgressSaveData tr = sortedTraders[i];
                    SimpleJsonCodec.WriteIndent(sb, childIndent + 1);
                    sb.Append("{\"traderId\": \"");
                    SimpleJsonCodec.AppendEscaped(sb, tr.TraderId);
                    sb.Append("\", \"tradeVolumeCredits\": ");
                    sb.Append(tr.TradeVolumeCredits.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                    if (i < sortedTraders.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, childIndent);
            }

            sb.Append("],\n");

            // Deterministic recruited NPC crew roles & supply status (v4)
            var sortedCrew = BuildSortedCrewRoles(record.RecruitedCrewRoles);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"recruitedCrewRoles\": [");
            if (sortedCrew.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedCrew.Count; i++)
                {
                    SimpleJsonCodec.WriteIndent(sb, childIndent + 1);
                    sb.Append('"');
                    SimpleJsonCodec.AppendEscaped(sb, sortedCrew[i]);
                    sb.Append('"');
                    if (i < sortedCrew.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, childIndent);
            }

            sb.Append("],\n");
            SimpleJsonCodec.WriteBoolProperty(sb, "isCrewUndersupplied", record.IsCrewUndersupplied && sortedCrew.Count > 0, childIndent, true);

            // Deterministic invested character skill ranks (v4)
            var sortedSkills = BuildSortedSkillRanks(record.SkillRanks);
            SimpleJsonCodec.WriteIndent(sb, childIndent);
            sb.Append("\"skillRanks\": [");
            if (sortedSkills.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedSkills.Count; i++)
                {
                    SkillRankSaveData sk = sortedSkills[i];
                    SimpleJsonCodec.WriteIndent(sb, childIndent + 1);
                    sb.Append("{\"skillId\": \"");
                    SimpleJsonCodec.AppendEscaped(sb, sk.SkillId);
                    sb.Append("\", \"rank\": ");
                    sb.Append(sk.Rank.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                    if (i < sortedSkills.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, childIndent);
            }

            sb.Append("]\n");

            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('}');
        }

        private static List<ItemStack> BuildSortedStash(List<ItemStack> stash)
        {
            var container = new InventoryContainer();
            if (stash != null)
            {
                for (int i = 0; i < stash.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(stash[i].ItemId) && stash[i].Quantity > 0)
                    {
                        container.TryAdd(stash[i].ItemId, stash[i].Quantity);
                    }
                }
            }

            return container.ToSortedList();
        }

        private static List<GridPlacementSaveData> BuildSortedPlacements(List<GridPlacementSaveData> placements)
        {
            var list = new List<GridPlacementSaveData>();
            if (placements != null)
            {
                for (int i = 0; i < placements.Count; i++)
                {
                    GridPlacementSaveData p = placements[i];
                    if (!string.IsNullOrWhiteSpace(p.ItemId) && p.Quantity > 0)
                    {
                        list.Add(p);
                    }
                }
            }

            list.Sort((a, b) =>
            {
                int cy = a.Y.CompareTo(b.Y);
                if (cy != 0) return cy;
                int cx = a.X.CompareTo(b.X);
                if (cx != 0) return cx;
                return string.Compare(a.ItemId, b.ItemId, StringComparison.Ordinal);
            });

            return list;
        }

        private static List<TraderProgressSaveData> BuildSortedTraderReputation(List<TraderProgressSaveData> entries)
        {
            var merged = new Dictionary<string, int>(StringComparer.Ordinal);
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    TraderProgressSaveData e = entries[i];
                    if (!string.IsNullOrWhiteSpace(e.TraderId) && e.TradeVolumeCredits > 0)
                    {
                        merged[e.TraderId.Trim()] = e.TradeVolumeCredits;
                    }
                }
            }

            var list = new List<TraderProgressSaveData>(merged.Count);
            foreach (KeyValuePair<string, int> pair in merged)
            {
                list.Add(new TraderProgressSaveData(pair.Key, pair.Value));
            }

            list.Sort((a, b) => string.Compare(a.TraderId, b.TraderId, StringComparison.Ordinal));
            return list;
        }

        private static List<string> BuildSortedCrewRoles(List<string> roles)
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            if (roles != null)
            {
                for (int i = 0; i < roles.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(roles[i]))
                    {
                        unique.Add(roles[i].Trim());
                    }
                }
            }

            var list = new List<string>(unique);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static List<SkillRankSaveData> BuildSortedSkillRanks(List<SkillRankSaveData> entries)
        {
            var merged = new Dictionary<string, int>(StringComparer.Ordinal);
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    SkillRankSaveData e = entries[i];
                    if (!string.IsNullOrWhiteSpace(e.SkillId) && e.Rank > 0)
                    {
                        merged[e.SkillId.Trim()] = e.Rank;
                    }
                }
            }

            var list = new List<SkillRankSaveData>(merged.Count);
            foreach (KeyValuePair<string, int> pair in merged)
            {
                list.Add(new SkillRankSaveData(pair.Key, pair.Value));
            }

            list.Sort((a, b) => string.Compare(a.SkillId, b.SkillId, StringComparison.Ordinal));
            return list;
        }

        private static bool TryParseProfileObject(Dictionary<string, object> obj, out ProfileSaveRecord record, out string error)
        {
            record = null;
            error = string.Empty;

            if (!SimpleJsonCodec.TryGetString(obj, "profileId", out string profileId) || string.IsNullOrWhiteSpace(profileId))
            {
                error = "Missing required non-empty 'profileId'.";
                return false;
            }

            string displayName = SimpleJsonCodec.TryGetString(obj, "displayName", out string parsedName) && !string.IsNullOrWhiteSpace(parsedName)
                ? parsedName.Trim()
                : ProfileCatalogState.DefaultDisplayName;

            int schemaVersion = SimpleJsonCodec.TryGetInt(obj, "schemaVersion", out int parsedVersion) && parsedVersion > 0
                ? parsedVersion
                : ProfileSaveRecord.CurrentSchemaVersion;

            SimpleJsonCodec.TryGetString(obj, "createdUtc", out string createdUtc);
            SimpleJsonCodec.TryGetString(obj, "lastPlayedUtc", out string lastPlayedUtc);

            int credits = SimpleJsonCodec.TryGetInt(obj, "credits", out int parsedCredits) ? Math.Max(0, parsedCredits) : 0;
            int xp = SimpleJsonCodec.TryGetInt(obj, "xp", out int parsedXp) ? Math.Max(0, parsedXp) : 0;
            int raidsCompleted = SimpleJsonCodec.TryGetInt(obj, "raidsCompleted", out int parsedCompleted) ? Math.Max(0, parsedCompleted) : 0;
            int raidsExtracted = SimpleJsonCodec.TryGetInt(obj, "raidsExtracted", out int parsedExtracted) ? Math.Max(0, parsedExtracted) : 0;
            int raidsDied = SimpleJsonCodec.TryGetInt(obj, "raidsDied", out int parsedDied) ? Math.Max(0, parsedDied) : 0;
            bool isInfected = SimpleJsonCodec.TryGetBool(obj, "isInfectedInHub", out bool parsedInfected) && parsedInfected;
            int secureCap = SimpleJsonCodec.TryGetInt(obj, "secureContainerCapacity", out int parsedSecureCap) ? Math.Max(1, parsedSecureCap) : 2;
            int backpackW = SimpleJsonCodec.TryGetInt(obj, "backpackGridWidth", out int parsedBpW) ? Math.Max(2, parsedBpW) : 6;
            int backpackH = SimpleJsonCodec.TryGetInt(obj, "backpackGridHeight", out int parsedBpH) ? Math.Max(2, parsedBpH) : 5;
            int secureW = SimpleJsonCodec.TryGetInt(obj, "secureGridWidth", out int parsedSecW) ? Math.Max(1, parsedSecW) : 2;
            int secureH = SimpleJsonCodec.TryGetInt(obj, "secureGridHeight", out int parsedSecH) ? Math.Max(1, parsedSecH) : 2;
            int stashW = SimpleJsonCodec.TryGetInt(obj, "stashGridWidth", out int parsedStW) ? Math.Max(4, parsedStW) : 10;
            int stashH = SimpleJsonCodec.TryGetInt(obj, "stashGridHeight", out int parsedStH) ? Math.Max(4, parsedStH) : 12;

            var stashContainer = new InventoryContainer();
            if (SimpleJsonCodec.TryGetArray(obj, "stash", out List<object> stashArray))
            {
                for (int i = 0; i < stashArray.Count; i++)
                {
                    if (!(stashArray[i] is Dictionary<string, object> stackObj))
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Stash entry at index {0} is not a JSON object.", i);
                        return false;
                    }

                    if (SimpleJsonCodec.TryGetString(stackObj, "itemId", out string itemId) &&
                        !string.IsNullOrWhiteSpace(itemId) &&
                        SimpleJsonCodec.TryGetInt(stackObj, "quantity", out int qty) &&
                        qty > 0)
                    {
                        stashContainer.TryAdd(itemId.Trim(), qty);
                    }
                }
            }

            var gridPlacements = new List<GridPlacementSaveData>();
            if (SimpleJsonCodec.TryGetArray(obj, "stashGridPlacements", out List<object> placementsArray))
            {
                for (int i = 0; i < placementsArray.Count; i++)
                {
                    if (placementsArray[i] is Dictionary<string, object> pObj &&
                        SimpleJsonCodec.TryGetString(pObj, "itemId", out string pItemId) &&
                        !string.IsNullOrWhiteSpace(pItemId) &&
                        SimpleJsonCodec.TryGetInt(pObj, "quantity", out int pQty) &&
                        pQty > 0)
                    {
                        int px = SimpleJsonCodec.TryGetInt(pObj, "x", out int parsedX) ? Math.Max(0, parsedX) : 0;
                        int py = SimpleJsonCodec.TryGetInt(pObj, "y", out int parsedY) ? Math.Max(0, parsedY) : 0;
                        bool pRot = SimpleJsonCodec.TryGetBool(pObj, "rotated", out bool parsedRot) && parsedRot;
                        gridPlacements.Add(new GridPlacementSaveData(pItemId.Trim(), pQty, px, py, pRot));
                    }
                }
            }

            bool takeMelee = true;
            bool takeFirearm = true;
            int ammoCount = 24;
            bool secureAntidote = true;
            int bandageCount = 0;
            int medkitCount = 0;
            int foodCount = 0;
            int waterCount = 0;
            bool takeBow = false;
            int arrowCount = 0;
            if (SimpleJsonCodec.TryGetObject(obj, "lastLoadout", out Dictionary<string, object> loadoutObj))
            {
                if (SimpleJsonCodec.TryGetBool(loadoutObj, "takeMelee", out bool parsedMelee))
                {
                    takeMelee = parsedMelee;
                }

                if (SimpleJsonCodec.TryGetBool(loadoutObj, "takeFirearm", out bool parsedFirearm))
                {
                    takeFirearm = parsedFirearm;
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "ammoCount", out int parsedAmmo))
                {
                    ammoCount = Math.Max(0, parsedAmmo);
                }

                if (SimpleJsonCodec.TryGetBool(loadoutObj, "putAntidoteInSecureContainer", out bool parsedAntidote))
                {
                    secureAntidote = parsedAntidote;
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "bandageCount", out int parsedBandage))
                {
                    bandageCount = Math.Max(0, parsedBandage);
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "medkitCount", out int parsedMedkit))
                {
                    medkitCount = Math.Max(0, parsedMedkit);
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "foodCount", out int parsedFood))
                {
                    foodCount = Math.Max(0, parsedFood);
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "waterCount", out int parsedWater))
                {
                    waterCount = Math.Max(0, parsedWater);
                }

                if (SimpleJsonCodec.TryGetBool(loadoutObj, "takeBow", out bool parsedBow))
                {
                    takeBow = parsedBow;
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "arrowCount", out int parsedArrows))
                {
                    arrowCount = Math.Max(0, parsedArrows);
                }
            }

            string selectedSectorId = SimpleJsonCodec.TryGetString(obj, "selectedSectorId", out string parsedSector) && !string.IsNullOrWhiteSpace(parsedSector)
                ? parsedSector.Trim()
                : ProfileSaveRecord.DefaultSectorId;

            RaidTimeOfDayPreset timeOfDay = RaidTimeOfDayPreset.LateAutumnDay;
            if (SimpleJsonCodec.TryGetString(obj, "preferredTimeOfDay", out string todStr))
            {
                if (string.Equals(todStr, "QuarantineNight", StringComparison.OrdinalIgnoreCase))
                {
                    timeOfDay = RaidTimeOfDayPreset.QuarantineNight;
                }
                else
                {
                    timeOfDay = RaidTimeOfDayPreset.LateAutumnDay;
                }
            }
            else if (SimpleJsonCodec.TryGetInt(obj, "preferredTimeOfDay", out int todInt))
            {
                timeOfDay = todInt == (int)RaidTimeOfDayPreset.QuarantineNight
                    ? RaidTimeOfDayPreset.QuarantineNight
                    : RaidTimeOfDayPreset.LateAutumnDay;
            }

            bool vehicleUnlocked = SimpleJsonCodec.TryGetBool(obj, "vehicleUnlocked", out bool parsedVehicle) && parsedVehicle;
            int workbenchLevel = SimpleJsonCodec.TryGetInt(obj, "bunkerWorkbenchLevel", out int parsedWb) ? Math.Max(0, parsedWb) : 1;
            int medbayLevel = SimpleJsonCodec.TryGetInt(obj, "bunkerMedbayLevel", out int parsedMed) ? Math.Max(0, parsedMed) : 1;
            int garageLevel = SimpleJsonCodec.TryGetInt(obj, "bunkerGarageLevel", out int parsedGar) ? Math.Max(0, parsedGar) : 0;
            int crewCount = SimpleJsonCodec.TryGetInt(obj, "crewCount", out int parsedCrew) ? Math.Max(1, parsedCrew) : 1;

            var traderRepList = new List<TraderProgressSaveData>();
            if (SimpleJsonCodec.TryGetArray(obj, "traderReputation", out List<object> traderRepArray))
            {
                for (int i = 0; i < traderRepArray.Count; i++)
                {
                    if (traderRepArray[i] is Dictionary<string, object> tObj &&
                        SimpleJsonCodec.TryGetString(tObj, "traderId", out string tId) &&
                        !string.IsNullOrWhiteSpace(tId) &&
                        SimpleJsonCodec.TryGetInt(tObj, "tradeVolumeCredits", out int tVol) &&
                        tVol > 0)
                    {
                        traderRepList.Add(new TraderProgressSaveData(tId.Trim(), tVol));
                    }
                }
            }

            var crewRolesList = new List<string>();
            if (SimpleJsonCodec.TryGetArray(obj, "recruitedCrewRoles", out List<object> crewArray))
            {
                var seenCrew = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < crewArray.Count; i++)
                {
                    if (crewArray[i] is string roleStr && !string.IsNullOrWhiteSpace(roleStr))
                    {
                        string trimmedRole = roleStr.Trim();
                        if (seenCrew.Add(trimmedRole))
                        {
                            crewRolesList.Add(trimmedRole);
                        }
                    }
                }
            }

            bool isCrewUndersupplied = crewRolesList.Count > 0 &&
                                       SimpleJsonCodec.TryGetBool(obj, "isCrewUndersupplied", out bool parsedUndersupplied) &&
                                       parsedUndersupplied;

            var skillRanksList = new List<SkillRankSaveData>();
            if (SimpleJsonCodec.TryGetArray(obj, "skillRanks", out List<object> skillsArray))
            {
                for (int i = 0; i < skillsArray.Count; i++)
                {
                    if (skillsArray[i] is Dictionary<string, object> sObj &&
                        SimpleJsonCodec.TryGetString(sObj, "skillId", out string sId) &&
                        !string.IsNullOrWhiteSpace(sId) &&
                        SimpleJsonCodec.TryGetInt(sObj, "rank", out int sRank) &&
                        sRank > 0)
                    {
                        skillRanksList.Add(new SkillRankSaveData(sId.Trim(), sRank));
                    }
                }
            }

            record = new ProfileSaveRecord
            {
                ProfileId = profileId.Trim(),
                DisplayName = displayName,
                SchemaVersion = schemaVersion,
                CreatedUtc = createdUtc ?? string.Empty,
                LastPlayedUtc = lastPlayedUtc ?? string.Empty,
                Credits = credits,
                Xp = xp,
                RaidsCompleted = raidsCompleted,
                RaidsExtracted = raidsExtracted,
                RaidsDied = raidsDied,
                IsInfectedInHub = isInfected,
                SecureContainerCapacity = secureCap,
                BackpackGridWidth = backpackW,
                BackpackGridHeight = backpackH,
                SecureGridWidth = secureW,
                SecureGridHeight = secureH,
                StashGridWidth = stashW,
                StashGridHeight = stashH,
                Stash = stashContainer.ToSortedList(),
                StashGridPlacements = gridPlacements,
                LastLoadout = new LoadoutSelection(takeMelee, takeFirearm, ammoCount, secureAntidote, bandageCount, medkitCount, foodCount, waterCount, takeBow, arrowCount),
                SelectedSectorId = selectedSectorId,
                PreferredTimeOfDay = timeOfDay,
                VehicleUnlocked = vehicleUnlocked,
                BunkerWorkbenchLevel = workbenchLevel,
                BunkerMedbayLevel = medbayLevel,
                BunkerGarageLevel = garageLevel,
                CrewCount = crewCount,
                TraderReputation = traderRepList,
                RecruitedCrewRoles = crewRolesList,
                IsCrewUndersupplied = isCrewUndersupplied,
                SkillRanks = skillRanksList
            };

            return true;
        }
    }

    /// <summary>
    /// Minimal RFC 8259 JSON parser and deterministic writer for zero-dependency Core.Simulation serialization.
    /// </summary>
    internal static class SimpleJsonCodec
    {
        private const int MaxNestingDepth = 64;

        public static bool TryParseObject(string json, out Dictionary<string, object> result, out string error)
        {
            result = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Input is empty.";
                return false;
            }

            var parser = new Parser(json);
            if (!parser.TryParseRoot(out object root, out error))
            {
                return false;
            }

            if (!(root is Dictionary<string, object> obj))
            {
                error = "Expected JSON object at root.";
                return false;
            }

            result = obj;
            return true;
        }

        public static bool TryGetString(Dictionary<string, object> obj, string key, out string value)
        {
            value = string.Empty;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is string s)
            {
                value = s;
                return true;
            }

            return false;
        }

        public static bool TryGetBool(Dictionary<string, object> obj, string key, out bool value)
        {
            value = false;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is bool b)
            {
                value = b;
                return true;
            }

            return false;
        }

        public static bool TryGetInt(Dictionary<string, object> obj, string key, out int value)
        {
            value = 0;
            if (obj == null || !obj.TryGetValue(key, out object raw) || raw == null)
            {
                return false;
            }

            if (raw is long l)
            {
                if (l < int.MinValue || l > int.MaxValue)
                {
                    return false;
                }

                value = (int)l;
                return true;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d) && d >= int.MinValue && d <= int.MaxValue)
            {
                value = (int)Math.Round(d, MidpointRounding.AwayFromZero);
                return true;
            }

            return false;
        }

        public static bool TryGetFloat(Dictionary<string, object> obj, string key, out float value)
        {
            value = 0f;
            if (obj == null || !obj.TryGetValue(key, out object raw) || raw == null)
            {
                return false;
            }

            if (raw is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                value = (float)d;
                return true;
            }

            if (raw is long l)
            {
                value = l;
                return true;
            }

            return false;
        }

        public static bool TryGetObject(Dictionary<string, object> obj, string key, out Dictionary<string, object> value)
        {
            value = null;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is Dictionary<string, object> nested)
            {
                value = nested;
                return true;
            }

            return false;
        }

        public static bool TryGetArray(Dictionary<string, object> obj, string key, out List<object> value)
        {
            value = null;
            if (obj != null && obj.TryGetValue(key, out object raw) && raw is List<object> arr)
            {
                value = arr;
                return true;
            }

            return false;
        }

        public static void WriteIndent(StringBuilder sb, int indentLevel)
        {
            for (int i = 0; i < indentLevel; i++)
            {
                sb.Append("  ");
            }
        }

        public static void WriteStringProperty(StringBuilder sb, string key, string value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": \"");
            AppendEscaped(sb, value ?? string.Empty);
            sb.Append('"');
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void WriteIntProperty(StringBuilder sb, string key, int value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void WriteBoolProperty(StringBuilder sb, string key, bool value, int indentLevel, bool trailingComma)
        {
            WriteIndent(sb, indentLevel);
            sb.Append('"');
            AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(value ? "true" : "false");
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }

        public static void AppendEscaped(StringBuilder sb, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
                _pos = 0;
            }

            public bool TryParseRoot(out object value, out string error)
            {
                value = null;
                error = string.Empty;

                // Strip UTF-8 BOM if present
                if (_text.Length > 0 && _text[0] == '\uFEFF')
                {
                    _pos = 1;
                }

                SkipWhitespace();
                if (!TryParseValue(0, out value, out error))
                {
                    return false;
                }

                SkipWhitespace();
                if (_pos < _text.Length)
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Unexpected trailing character '{0}' at position {1}.", _text[_pos], _pos);
                    return false;
                }

                return true;
            }

            private bool TryParseValue(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                if (depth > MaxNestingDepth)
                {
                    error = "JSON nesting depth exceeded.";
                    return false;
                }

                SkipWhitespace();
                if (_pos >= _text.Length)
                {
                    error = "Unexpected end of JSON input.";
                    return false;
                }

                char c = _text[_pos];
                switch (c)
                {
                    case '{':
                        return TryParseObject(depth + 1, out value, out error);
                    case '[':
                        return TryParseArray(depth + 1, out value, out error);
                    case '"':
                        if (TryParseString(out string str, out error))
                        {
                            value = str;
                            return true;
                        }

                        return false;
                    case 't':
                        return TryParseLiteral("true", true, out value, out error);
                    case 'f':
                        return TryParseLiteral("false", false, out value, out error);
                    case 'n':
                        return TryParseLiteral("null", null, out value, out error);
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return TryParseNumber(out value, out error);
                        }

                        error = string.Format(CultureInfo.InvariantCulture, "Unexpected character '{0}' at position {1}.", c, _pos);
                        return false;
                }
            }

            private bool TryParseObject(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                _pos++; // '{'
                SkipWhitespace();

                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                if (_pos < _text.Length && _text[_pos] == '}')
                {
                    _pos++;
                    value = dict;
                    return true;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != '"')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected object property key at position {0}.", _pos);
                        return false;
                    }

                    if (!TryParseString(out string key, out error))
                    {
                        return false;
                    }

                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != ':')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ':' after property key '{0}' at position {1}.", key, _pos);
                        return false;
                    }

                    _pos++; // ':'
                    if (!TryParseValue(depth, out object propValue, out error))
                    {
                        return false;
                    }

                    dict[key] = propValue;

                    SkipWhitespace();
                    if (_pos >= _text.Length)
                    {
                        error = "Unterminated JSON object.";
                        return false;
                    }

                    if (_text[_pos] == '}')
                    {
                        _pos++;
                        value = dict;
                        return true;
                    }

                    if (_text[_pos] != ',')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ',' or '}}' at position {0}.", _pos);
                        return false;
                    }

                    _pos++; // ','
                }
            }

            private bool TryParseArray(int depth, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                _pos++; // '['
                SkipWhitespace();

                var list = new List<object>();
                if (_pos < _text.Length && _text[_pos] == ']')
                {
                    _pos++;
                    value = list;
                    return true;
                }

                while (true)
                {
                    if (!TryParseValue(depth, out object elem, out error))
                    {
                        return false;
                    }

                    list.Add(elem);

                    SkipWhitespace();
                    if (_pos >= _text.Length)
                    {
                        error = "Unterminated JSON array.";
                        return false;
                    }

                    if (_text[_pos] == ']')
                    {
                        _pos++;
                        value = list;
                        return true;
                    }

                    if (_text[_pos] != ',')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Expected ',' or ']' at position {0}.", _pos);
                        return false;
                    }

                    _pos++; // ','
                }
            }

            private bool TryParseString(out string value, out string error)
            {
                value = string.Empty;
                error = string.Empty;

                _pos++; // opening '"'
                var sb = new StringBuilder();

                while (_pos < _text.Length)
                {
                    char c = _text[_pos++];
                    if (c == '"')
                    {
                        value = sb.ToString();
                        return true;
                    }

                    if (c < 0x20)
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Unescaped control character in string at position {0}.", _pos - 1);
                        return false;
                    }

                    if (c == '\\')
                    {
                        if (_pos >= _text.Length)
                        {
                            error = "Unterminated escape sequence in string.";
                            return false;
                        }

                        char esc = _text[_pos++];
                        switch (esc)
                        {
                            case '"':
                                sb.Append('"');
                                break;
                            case '\\':
                                sb.Append('\\');
                                break;
                            case '/':
                                sb.Append('/');
                                break;
                            case 'b':
                                sb.Append('\b');
                                break;
                            case 'f':
                                sb.Append('\f');
                                break;
                            case 'n':
                                sb.Append('\n');
                                break;
                            case 'r':
                                sb.Append('\r');
                                break;
                            case 't':
                                sb.Append('\t');
                                break;
                            case 'u':
                                if (_pos + 4 > _text.Length)
                                {
                                    error = "Incomplete unicode escape sequence in string.";
                                    return false;
                                }

                                string hex = _text.Substring(_pos, 4);
                                if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codeUnit))
                                {
                                    error = string.Format(CultureInfo.InvariantCulture, "Invalid unicode escape '\\u{0}'.", hex);
                                    return false;
                                }

                                sb.Append((char)codeUnit);
                                _pos += 4;
                                break;
                            default:
                                error = string.Format(CultureInfo.InvariantCulture, "Invalid escape character '\\{0}' at position {1}.", esc, _pos - 1);
                                return false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                error = "Unterminated JSON string.";
                return false;
            }

            private bool TryParseLiteral(string literal, object literalValue, out object value, out string error)
            {
                value = null;
                error = string.Empty;

                if (_pos + literal.Length > _text.Length ||
                    string.Compare(_text, _pos, literal, 0, literal.Length, StringComparison.Ordinal) != 0)
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Invalid token at position {0}.", _pos);
                    return false;
                }

                _pos += literal.Length;
                value = literalValue;
                return true;
            }

            private bool TryParseNumber(out object value, out string error)
            {
                value = null;
                error = string.Empty;

                int start = _pos;
                bool isFloat = false;

                if (_text[_pos] == '-')
                {
                    _pos++;
                }

                if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Invalid number at position {0}.", start);
                    return false;
                }

                if (_text[_pos] == '0')
                {
                    _pos++;
                }
                else
                {
                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _text.Length && _text[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Invalid fractional number at position {0}.", start);
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _text.Length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _text.Length && (_text[_pos] == '+' || _text[_pos] == '-'))
                    {
                        _pos++;
                    }

                    if (_pos >= _text.Length || _text[_pos] < '0' || _text[_pos] > '9')
                    {
                        error = string.Format(CultureInfo.InvariantCulture, "Invalid exponent in number at position {0}.", start);
                        return false;
                    }

                    while (_pos < _text.Length && _text[_pos] >= '0' && _text[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                string raw = _text.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
                {
                    value = longVal;
                    return true;
                }

                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal) &&
                    !double.IsNaN(doubleVal) && !double.IsInfinity(doubleVal))
                {
                    value = doubleVal;
                    return true;
                }

                error = string.Format(CultureInfo.InvariantCulture, "Failed to parse number '{0}' at position {1}.", raw, start);
                return false;
            }

            private void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
