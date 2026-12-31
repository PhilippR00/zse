using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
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
            WritePlacementsArrayProperty(sb, "stashGridPlacements", record.StashGridPlacements, childIndent, trailingComma: true);
            // Deterministic 2D Hub-packed loadout placements (Issue #8, backward-compatible optional fields)
            WritePlacementsArrayProperty(sb, "loadoutBackpackPlacements", record.LoadoutBackpackPlacements, childIndent, trailingComma: true);
            WritePlacementsArrayProperty(sb, "loadoutSecurePlacements", record.LoadoutSecurePlacements, childIndent, trailingComma: true);

            // Loadout (v1-v4 fields + v5 weapon IDs & attachments)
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
            SimpleJsonCodec.WriteStringProperty(sb, "meleeWeaponId", record.LastLoadout.MeleeWeaponId, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "firearmWeaponId", record.LastLoadout.FirearmWeaponId, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "ammoItemId", record.LastLoadout.AmmoItemId, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "firearmAttachments", (int)record.LastLoadout.FirearmAttachments, childIndent + 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "takeSlot1", record.LastLoadout.TakeSlot1, childIndent + 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "takeSlot2", record.LastLoadout.TakeSlot2, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "slot1WeaponId", record.LastLoadout.Slot1WeaponId, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "slot2WeaponId", record.LastLoadout.Slot2WeaponId, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "slot1AmmoItemId", record.LastLoadout.Slot1AmmoItemId, childIndent + 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "slot2AmmoItemId", record.LastLoadout.Slot2AmmoItemId, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "slot1Attachments", (int)record.LastLoadout.Slot1Attachments, childIndent + 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "slot2Attachments", (int)record.LastLoadout.Slot2Attachments, childIndent + 1, false);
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
                    sb.Append(", \"reputationPoints\": ");
                    sb.Append(tr.ReputationPoints.ToString(CultureInfo.InvariantCulture));
                    sb.Append(", \"completedContractsCount\": ");
                    sb.Append(tr.CompletedContractsCount.ToString(CultureInfo.InvariantCulture));
                    sb.Append(", \"legacyReputationFloor\": ");
                    sb.Append(tr.LegacyReputationFloor.ToString(CultureInfo.InvariantCulture));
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
            SimpleJsonCodec.WriteIntProperty(sb, "skillTreeVersion", record.SkillTreeVersion > 0 ? record.SkillTreeVersion : ProfileSaveRecord.CurrentSkillTreeVersion, childIndent, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "pendingSkillTreeMigrationNotice", record.PendingSkillTreeMigrationNotice, childIndent, true);

            // Deterministic invested character skill ranks (v4 / v6 skillTreeVersion 2)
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

            sb.Append("],\n");

            // Deterministic contract system state (v7)
            WriteActiveContractsArray(sb, record.ActiveContracts, childIndent, trailingComma: true);
            WriteStringArrayProperty(sb, "completedStoryContractIds", BuildSortedUniqueStrings(record.CompletedStoryContractIds), childIndent, trailingComma: true);
            WriteStringArrayProperty(sb, "claimedRepeatableContractIds", BuildSortedUniqueStrings(record.ClaimedRepeatableContractIds), childIndent, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "contractRotationSeed", unchecked((int)record.ContractRotationSeed), childIndent, true);
            SimpleJsonCodec.WriteIntProperty(sb, "contractRotationCounter", Math.Max(0, record.ContractRotationCounter), childIndent, true);
            WriteContractDefinitionsArray(sb, "offeredRepeatableContracts", record.OfferedRepeatableContracts, childIndent, trailingComma: false);

            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('}');
        }

        private static List<string> BuildSortedUniqueStrings(List<string> source)
        {
            var unique = new HashSet<string>(StringComparer.Ordinal);
            if (source != null)
            {
                for (int i = 0; i < source.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(source[i]))
                    {
                        unique.Add(source[i].Trim());
                    }
                }
            }

            var list = new List<string>(unique);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static void WriteStringArrayProperty(StringBuilder sb, string key, List<string> items, int indentLevel, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": [");
            if (items != null && items.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < items.Count; i++)
                {
                    SimpleJsonCodec.WriteIndent(sb, indentLevel + 1);
                    sb.Append('"');
                    SimpleJsonCodec.AppendEscaped(sb, items[i]);
                    sb.Append('"');
                    if (i < items.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, indentLevel);
            }

            sb.Append(trailingComma ? "],\n" : "]\n");
        }

        private static void WriteActiveContractsArray(StringBuilder sb, List<ActiveContractState> activeContracts, int indentLevel, bool trailingComma)
        {
            var valid = new List<ActiveContractState>();
            if (activeContracts != null)
            {
                for (int i = 0; i < activeContracts.Count; i++)
                {
                    if (activeContracts[i] != null && !string.IsNullOrWhiteSpace(activeContracts[i].ContractId))
                    {
                        valid.Add(activeContracts[i]);
                    }
                }
            }

            valid.Sort((a, b) => string.Compare(a.ContractId, b.ContractId, StringComparison.Ordinal));
            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append("\"activeContracts\": [");
            if (valid.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < valid.Count; i++)
                {
                    ActiveContractState ac = valid[i];
                    int itemIndent = indentLevel + 1;
                    SimpleJsonCodec.WriteIndent(sb, itemIndent);
                    sb.Append("{\n");
                    SimpleJsonCodec.WriteStringProperty(sb, "contractId", ac.ContractId ?? string.Empty, itemIndent + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "traderId", ac.TraderId ?? string.Empty, itemIndent + 1, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "isRepeatable", ac.IsRepeatable, itemIndent + 1, true);

                    SimpleJsonCodec.WriteIndent(sb, itemIndent + 1);
                    sb.Append("\"objectives\": [");
                    if (ac.Objectives != null && ac.Objectives.Count > 0)
                    {
                        sb.Append('\n');
                        for (int o = 0; o < ac.Objectives.Count; o++)
                        {
                            ActiveContractObjectiveState os = ac.Objectives[o];
                            SimpleJsonCodec.WriteIndent(sb, itemIndent + 2);
                            sb.Append("{\"objectiveId\": \"");
                            SimpleJsonCodec.AppendEscaped(sb, os.ObjectiveId ?? string.Empty);
                            sb.Append("\", \"currentCount\": ");
                            sb.Append(Math.Max(0, os.CurrentCount).ToString(CultureInfo.InvariantCulture));
                            sb.Append(", \"pendingExtractCount\": ");
                            sb.Append(Math.Max(0, os.PendingExtractCount).ToString(CultureInfo.InvariantCulture));
                            sb.Append('}');
                            if (o < ac.Objectives.Count - 1)
                            {
                                sb.Append(',');
                            }

                            sb.Append('\n');
                        }

                        SimpleJsonCodec.WriteIndent(sb, itemIndent + 1);
                    }

                    bool hasSnapshot = ac.SnapshotDefinitionData != null && !string.IsNullOrWhiteSpace(ac.SnapshotDefinitionData.contractId);
                    sb.Append(hasSnapshot ? "],\n" : "]\n");
                    if (hasSnapshot)
                    {
                        SimpleJsonCodec.WriteIndent(sb, itemIndent + 1);
                        sb.Append("\"snapshotDefinition\": ");
                        WriteContractDefinitionObject(sb, ac.SnapshotDefinitionData, itemIndent + 1);
                        sb.Append('\n');
                    }

                    SimpleJsonCodec.WriteIndent(sb, itemIndent);
                    sb.Append('}');
                    if (i < valid.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, indentLevel);
            }

            sb.Append(trailingComma ? "],\n" : "]\n");
        }

        private static void WriteContractDefinitionsArray(StringBuilder sb, string key, List<ContractDefinitionData> defs, int indentLevel, bool trailingComma)
        {
            var valid = new List<ContractDefinitionData>();
            if (defs != null)
            {
                for (int i = 0; i < defs.Count; i++)
                {
                    if (defs[i] != null && !string.IsNullOrWhiteSpace(defs[i].contractId))
                    {
                        valid.Add(defs[i]);
                    }
                }
            }

            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": [");
            if (valid.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < valid.Count; i++)
                {
                    SimpleJsonCodec.WriteIndent(sb, indentLevel + 1);
                    WriteContractDefinitionObject(sb, valid[i], indentLevel + 1);
                    if (i < valid.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, indentLevel);
            }

            sb.Append(trailingComma ? "],\n" : "]\n");
        }

        private static void WriteContractDefinitionObject(StringBuilder sb, ContractDefinitionData def, int indentLevel)
        {
            int ci = indentLevel + 1;
            sb.Append("{\n");
            SimpleJsonCodec.WriteStringProperty(sb, "contractId", def.contractId ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "traderId", def.traderId ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "titleDe", def.titleDe ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "descriptionDe", def.descriptionDe ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isRepeatable", def.isRepeatable, ci, true);
            SimpleJsonCodec.WriteIntProperty(sb, "chainOrder", Math.Max(0, def.chainOrder), ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "prerequisiteContractId", def.prerequisiteContractId ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "primarySectorId", def.primarySectorId ?? string.Empty, ci, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "requiresVehicle", def.requiresVehicle, ci, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isNightContract", def.isNightContract, ci, true);
            SimpleJsonCodec.WriteIntProperty(sb, "rewardCredits", Math.Max(0, def.rewardCredits), ci, true);
            SimpleJsonCodec.WriteIntProperty(sb, "rewardXp", Math.Max(0, def.rewardXp), ci, true);
            SimpleJsonCodec.WriteIntProperty(sb, "rewardReputationPoints", Math.Max(0, def.rewardReputationPoints), ci, true);
            SimpleJsonCodec.WriteStringProperty(sb, "unlocksTraderOfferId", def.unlocksTraderOfferId ?? string.Empty, ci, true);

            SimpleJsonCodec.WriteIndent(sb, ci);
            sb.Append("\"rewardItems\": [");
            if (def.rewardItems != null && def.rewardItems.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < def.rewardItems.Count; i++)
                {
                    ContractRewardItemData r = def.rewardItems[i];
                    SimpleJsonCodec.WriteIndent(sb, ci + 1);
                    sb.Append("{\"itemId\": \"");
                    SimpleJsonCodec.AppendEscaped(sb, r.itemId ?? string.Empty);
                    sb.Append("\", \"quantity\": ");
                    sb.Append(Math.Max(1, r.quantity).ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                    if (i < def.rewardItems.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                SimpleJsonCodec.WriteIndent(sb, ci);
            }
            sb.Append("],\n");

            SimpleJsonCodec.WriteIndent(sb, ci);
            sb.Append("\"objectives\": [");
            if (def.objectives != null && def.objectives.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < def.objectives.Count; i++)
                {
                    ContractObjectiveData o = def.objectives[i];
                    int oi = ci + 1;
                    SimpleJsonCodec.WriteIndent(sb, oi);
                    sb.Append("{\n");
                    SimpleJsonCodec.WriteStringProperty(sb, "objectiveId", o.objectiveId ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "type", o.type ?? "VisitPoi", oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "descriptionDe", o.descriptionDe ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "targetId", o.targetId ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "targetDisplayName", o.targetDisplayName ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "sectorId", o.sectorId ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteIntProperty(sb, "minSectorRiskLevel", Math.Max(0, o.minSectorRiskLevel), oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "enemyArchetype", o.enemyArchetype ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "raiderRole", o.raiderRole ?? string.Empty, oi + 1, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "requireExtract", o.requireExtract, oi + 1, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "requireNight", o.requireNight, oi + 1, true);
                    SimpleJsonCodec.WriteIntProperty(sb, "requiredCount", Math.Max(1, o.requiredCount), oi + 1, false);
                    SimpleJsonCodec.WriteIndent(sb, oi);
                    sb.Append('}');
                    if (i < def.objectives.Count - 1) sb.Append(',');
                    sb.Append('\n');
                }
                SimpleJsonCodec.WriteIndent(sb, ci);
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

        private static void WritePlacementsArrayProperty(
            StringBuilder sb,
            string propertyName,
            List<GridPlacementSaveData> placements,
            int indentLevel,
            bool trailingComma)
        {
            var sortedPlacements = BuildSortedPlacements(placements);
            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('"');
            sb.Append(propertyName);
            sb.Append("\": [");
            if (sortedPlacements.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < sortedPlacements.Count; i++)
                {
                    GridPlacementSaveData p = sortedPlacements[i];
                    SimpleJsonCodec.WriteIndent(sb, indentLevel + 1);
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
                    if (p.Attachments != WeaponAttachmentFlags.None)
                    {
                        sb.Append(", \"attachments\": ");
                        sb.Append(((int)p.Attachments).ToString(CultureInfo.InvariantCulture));
                    }
                    sb.Append('}');
                    if (i < sortedPlacements.Count - 1)
                    {
                        sb.Append(',');
                    }

                    sb.Append('\n');
                }

                SimpleJsonCodec.WriteIndent(sb, indentLevel);
            }

            sb.Append(trailingComma ? "],\n" : "]\n");
        }

        private static List<GridPlacementSaveData> ParsePlacementsArray(Dictionary<string, object> obj, string propertyName)
        {
            var list = new List<GridPlacementSaveData>();
            if (SimpleJsonCodec.TryGetArray(obj, propertyName, out List<object> placementsArray))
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
                        WeaponAttachmentFlags pAtt = SimpleJsonCodec.TryGetInt(pObj, "attachments", out int parsedAtt) && parsedAtt > 0
                            ? ((WeaponAttachmentFlags)parsedAtt & WeaponAttachmentFlags.AllAttachmentsMask)
                            : WeaponAttachmentFlags.None;
                        list.Add(new GridPlacementSaveData(pItemId.Trim(), pQty, px, py, pRot, pAtt));
                    }
                }
            }

            return list;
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
            var merged = new Dictionary<string, TraderProgressSaveData>(StringComparer.Ordinal);
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    TraderProgressSaveData e = entries[i];
                    if (!string.IsNullOrWhiteSpace(e.TraderId) &&
                        (e.TradeVolumeCredits > 0 || e.ReputationPoints > 0 || e.CompletedContractsCount > 0 || e.LegacyReputationFloor > 0))
                    {
                        string id = e.TraderId.Trim();
                        merged[id] = new TraderProgressSaveData(
                            id,
                            e.TradeVolumeCredits,
                            e.ReputationPoints,
                            e.CompletedContractsCount,
                            e.LegacyReputationFloor);
                    }
                }
            }

            var list = new List<TraderProgressSaveData>(merged.Values);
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
                : 1;

            SimpleJsonCodec.TryGetString(obj, "createdUtc", out string createdUtc);
            SimpleJsonCodec.TryGetString(obj, "lastPlayedUtc", out string lastPlayedUtc);

            int credits = SimpleJsonCodec.TryGetInt(obj, "credits", out int parsedCredits) ? Math.Max(0, parsedCredits) : 0;
            int xp = SimpleJsonCodec.TryGetInt(obj, "xp", out int parsedXp) ? Math.Max(0, parsedXp) : 0;
            int raidsCompleted = SimpleJsonCodec.TryGetInt(obj, "raidsCompleted", out int parsedCompleted) ? Math.Max(0, parsedCompleted) : 0;
            int raidsExtracted = SimpleJsonCodec.TryGetInt(obj, "raidsExtracted", out int parsedExtracted) ? Math.Max(0, parsedExtracted) : 0;
            int raidsDied = SimpleJsonCodec.TryGetInt(obj, "raidsDied", out int parsedDied) ? Math.Max(0, parsedDied) : 0;
            bool isInfected = SimpleJsonCodec.TryGetBool(obj, "isInfectedInHub", out bool parsedInfected) && parsedInfected;
            int parsedOrDefaultSecureCap = SimpleJsonCodec.TryGetInt(obj, "secureContainerCapacity", out int parsedSecureCap)
                ? Math.Max(1, parsedSecureCap)
                : 3;
            int secureCap = schemaVersion < 8 && parsedOrDefaultSecureCap < 3
                ? 3
                : parsedOrDefaultSecureCap;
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

            List<GridPlacementSaveData> gridPlacements = ParsePlacementsArray(obj, "stashGridPlacements");
            List<GridPlacementSaveData> loadoutBpPlacements = ParsePlacementsArray(obj, "loadoutBackpackPlacements");
            List<GridPlacementSaveData> loadoutSecPlacements = ParsePlacementsArray(obj, "loadoutSecurePlacements");

            bool takeMelee = true;
            bool takeFirearm = true;
            int ammoCount = 24;
            bool secureAntidote = true;
            int bandageCount = 0;
            int medkitCount = 0;
            int foodCount = 0;
            int waterCount = 0;
            string meleeWeaponId = "melee_crowbar";
            string firearmWeaponId = "gun_pistol_9mm";
            string ammoItemId = null;
            WeaponAttachmentFlags firearmAttachments = WeaponAttachmentFlags.None;
            bool hasDualSlotFields = false;
            bool takeSlot1 = true;
            bool takeSlot2 = true;
            string slot1WeaponId = string.Empty;
            string slot2WeaponId = string.Empty;
            string slot1AmmoItemId = null;
            string slot2AmmoItemId = null;
            WeaponAttachmentFlags slot1Attachments = WeaponAttachmentFlags.None;
            WeaponAttachmentFlags slot2Attachments = WeaponAttachmentFlags.None;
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

                if (SimpleJsonCodec.TryGetString(loadoutObj, "meleeWeaponId", out string parsedMeleeId))
                {
                    meleeWeaponId = parsedMeleeId != null ? parsedMeleeId.Trim() : string.Empty;
                }

                if (SimpleJsonCodec.TryGetString(loadoutObj, "firearmWeaponId", out string parsedFirearmId))
                {
                    firearmWeaponId = parsedFirearmId != null ? parsedFirearmId.Trim() : string.Empty;
                }

                if (SimpleJsonCodec.TryGetString(loadoutObj, "ammoItemId", out string parsedAmmoId) &&
                    !string.IsNullOrWhiteSpace(parsedAmmoId))
                {
                    ammoItemId = parsedAmmoId.Trim();
                }

                if (SimpleJsonCodec.TryGetInt(loadoutObj, "firearmAttachments", out int parsedAttachmentsMask))
                {
                    firearmAttachments = (WeaponAttachmentFlags)parsedAttachmentsMask & WeaponAttachmentFlags.AllAttachmentsMask;
                }
                else if (SimpleJsonCodec.TryGetArray(loadoutObj, "firearmAttachments", out List<object> attachmentNames))
                {
                    for (int i = 0; i < attachmentNames.Count; i++)
                    {
                        if (attachmentNames[i] is string attStr &&
                            Enum.TryParse(attStr.Trim(), ignoreCase: true, out WeaponAttachmentFlags parsedFlag))
                        {
                            firearmAttachments |= parsedFlag;
                        }
                    }
                }

                // Issue #199: Dual general weapon slots (Slot 1 & Slot 2), backward-compatible migration from legacy Melee/Firearm fields.
                bool hasS1 = SimpleJsonCodec.TryGetString(loadoutObj, "slot1WeaponId", out string parsedS1);
                bool hasS2 = SimpleJsonCodec.TryGetString(loadoutObj, "slot2WeaponId", out string parsedS2);
                if (hasS1 || hasS2)
                {
                    hasDualSlotFields = true;
                    slot1WeaponId = hasS1 && parsedS1 != null ? parsedS1.Trim() : string.Empty;
                    slot2WeaponId = hasS2 && parsedS2 != null ? parsedS2.Trim() : string.Empty;
                    takeSlot1 = SimpleJsonCodec.TryGetBool(loadoutObj, "takeSlot1", out bool ts1) ? ts1 : !string.IsNullOrEmpty(slot1WeaponId);
                    takeSlot2 = SimpleJsonCodec.TryGetBool(loadoutObj, "takeSlot2", out bool ts2) ? ts2 : !string.IsNullOrEmpty(slot2WeaponId);
                    if (SimpleJsonCodec.TryGetString(loadoutObj, "slot1AmmoItemId", out string s1Ammo) && !string.IsNullOrWhiteSpace(s1Ammo))
                    {
                        slot1AmmoItemId = s1Ammo.Trim();
                    }
                    if (SimpleJsonCodec.TryGetString(loadoutObj, "slot2AmmoItemId", out string s2Ammo) && !string.IsNullOrWhiteSpace(s2Ammo))
                    {
                        slot2AmmoItemId = s2Ammo.Trim();
                    }
                    if (SimpleJsonCodec.TryGetInt(loadoutObj, "slot1Attachments", out int s1Att))
                    {
                        slot1Attachments = (WeaponAttachmentFlags)s1Att & WeaponAttachmentFlags.AllAttachmentsMask;
                    }
                    if (SimpleJsonCodec.TryGetInt(loadoutObj, "slot2Attachments", out int s2Att))
                    {
                        slot2Attachments = (WeaponAttachmentFlags)s2Att & WeaponAttachmentFlags.AllAttachmentsMask;
                    }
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
                bool migrateLegacyRep = schemaVersion < 7;
                TraderCatalogConfig traderDefaults = migrateLegacyRep ? TraderCatalogConfig.Default() : null;
                for (int i = 0; i < traderRepArray.Count; i++)
                {
                    if (traderRepArray[i] is Dictionary<string, object> tObj &&
                        SimpleJsonCodec.TryGetString(tObj, "traderId", out string tId) &&
                        !string.IsNullOrWhiteSpace(tId))
                    {
                        string trimmedId = tId.Trim();
                        int tVol = SimpleJsonCodec.TryGetInt(tObj, "tradeVolumeCredits", out int parsedVol) ? Math.Max(0, parsedVol) : 0;
                        int tRepPts = SimpleJsonCodec.TryGetInt(tObj, "reputationPoints", out int parsedRepPts) ? Math.Max(0, parsedRepPts) : 0;
                        int tContracts = SimpleJsonCodec.TryGetInt(tObj, "completedContractsCount", out int parsedCon) ? Math.Max(0, parsedCon) : 0;
                        int tFloor = SimpleJsonCodec.TryGetInt(tObj, "legacyReputationFloor", out int parsedFloor) ? Math.Clamp(parsedFloor, 0, 3) : 0;

                        if (migrateLegacyRep && traderDefaults != null)
                        {
                            TraderDefinition def = traderDefaults.FindById(trimmedId);
                            if (def != null)
                            {
                                if (tVol >= def.RepLevel3VolumeCredits && tFloor < 3) tFloor = 3;
                                else if (tVol >= def.RepLevel2VolumeCredits && tFloor < 2) tFloor = 2;
                            }
                        }

                        if (tVol > 0 || tRepPts > 0 || tContracts > 0 || tFloor > 0)
                        {
                            traderRepList.Add(new TraderProgressSaveData(trimmedId, tVol, tRepPts, tContracts, tFloor));
                        }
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

            int skillTreeVersion = SimpleJsonCodec.TryGetInt(obj, "skillTreeVersion", out int parsedSkillTreeVersion) && parsedSkillTreeVersion > 0
                ? parsedSkillTreeVersion
                : 1;
            bool pendingSkillTreeMigrationNotice = SimpleJsonCodec.TryGetBool(obj, "pendingSkillTreeMigrationNotice", out bool parsedNotice) && parsedNotice;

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

            if (skillTreeVersion < ProfileSaveRecord.CurrentSkillTreeVersion)
            {
                bool hadLegacySkills = skillRanksList.Count > 0;
                skillRanksList.Clear();
                skillTreeVersion = ProfileSaveRecord.CurrentSkillTreeVersion;
                pendingSkillTreeMigrationNotice = hadLegacySkills;
            }

            var activeContractsList = new List<ActiveContractState>();
            if (SimpleJsonCodec.TryGetArray(obj, "activeContracts", out List<object> activeArray))
            {
                for (int i = 0; i < activeArray.Count; i++)
                {
                    if (activeArray[i] is Dictionary<string, object> acObj &&
                        SimpleJsonCodec.TryGetString(acObj, "contractId", out string cId) &&
                        !string.IsNullOrWhiteSpace(cId))
                    {
                        var acState = new ActiveContractState
                        {
                            ContractId = cId.Trim(),
                            TraderId = SimpleJsonCodec.TryGetString(acObj, "traderId", out string ctId) ? ctId.Trim() : string.Empty,
                            IsRepeatable = SimpleJsonCodec.TryGetBool(acObj, "isRepeatable", out bool cRep) && cRep
                        };

                        if (SimpleJsonCodec.TryGetArray(acObj, "objectives", out List<object> objArray))
                        {
                            for (int o = 0; o < objArray.Count; o++)
                            {
                                if (objArray[o] is Dictionary<string, object> oObj &&
                                    SimpleJsonCodec.TryGetString(oObj, "objectiveId", out string oid) &&
                                    !string.IsNullOrWhiteSpace(oid))
                                {
                                    int cur = SimpleJsonCodec.TryGetInt(oObj, "currentCount", out int parsedCur) ? Math.Max(0, parsedCur) : 0;
                                    int pend = SimpleJsonCodec.TryGetInt(oObj, "pendingExtractCount", out int parsedPend) ? Math.Max(0, parsedPend) : 0;
                                    acState.Objectives.Add(new ActiveContractObjectiveState(oid.Trim(), cur, pend));
                                }
                            }
                        }

                        if (SimpleJsonCodec.TryGetObject(acObj, "snapshotDefinition", out Dictionary<string, object> snapObj) && snapObj != null)
                        {
                            acState.SnapshotDefinitionData = ContractCatalogConfig.ParseContractDataObject(snapObj);
                        }

                        activeContractsList.Add(acState);
                    }
                }
            }

            var completedStoryList = new List<string>();
            if (SimpleJsonCodec.TryGetArray(obj, "completedStoryContractIds", out List<object> completedArray))
            {
                var seenCompleted = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < completedArray.Count; i++)
                {
                    if (completedArray[i] is string cid && !string.IsNullOrWhiteSpace(cid))
                    {
                        string trimmedCid = cid.Trim();
                        if (seenCompleted.Add(trimmedCid))
                        {
                            completedStoryList.Add(trimmedCid);
                        }
                    }
                }
            }

            var claimedRepeatablesList = new List<string>();
            if (SimpleJsonCodec.TryGetArray(obj, "claimedRepeatableContractIds", out List<object> claimedArray))
            {
                var seenClaimed = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < claimedArray.Count; i++)
                {
                    if (claimedArray[i] is string rcid && !string.IsNullOrWhiteSpace(rcid))
                    {
                        string trimmedRcid = rcid.Trim();
                        if (seenClaimed.Add(trimmedRcid))
                        {
                            claimedRepeatablesList.Add(trimmedRcid);
                        }
                    }
                }
            }

            uint contractRotationSeed = SimpleJsonCodec.TryGetInt(obj, "contractRotationSeed", out int parsedRotSeed) && parsedRotSeed != 0
                ? unchecked((uint)parsedRotSeed)
                : ContractService.DeriveRotationSeed(profileId.Trim());
            int contractRotationCounter = SimpleJsonCodec.TryGetInt(obj, "contractRotationCounter", out int parsedRotCounter)
                ? Math.Max(0, parsedRotCounter)
                : 0;

            var offeredRepeatablesList = new List<ContractDefinitionData>();
            if (SimpleJsonCodec.TryGetArray(obj, "offeredRepeatableContracts", out List<object> offeredArray))
            {
                for (int i = 0; i < offeredArray.Count; i++)
                {
                    if (offeredArray[i] is Dictionary<string, object> defObj)
                    {
                        ContractDefinitionData parsedDef = ContractCatalogConfig.ParseContractDataObject(defObj);
                        if (!string.IsNullOrWhiteSpace(parsedDef.contractId))
                        {
                            offeredRepeatablesList.Add(parsedDef);
                        }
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
                LoadoutBackpackPlacements = loadoutBpPlacements,
                LoadoutSecurePlacements = loadoutSecPlacements,
                LastLoadout = hasDualSlotFields
                    ? new LoadoutSelection(
                        takeSlot1,
                        slot1WeaponId,
                        slot1Attachments,
                        takeSlot2,
                        slot2WeaponId,
                        slot2Attachments,
                        ammoCount,
                        secureAntidote,
                        bandageCount,
                        medkitCount,
                        foodCount,
                        waterCount,
                        slot1AmmoItemId,
                        slot2AmmoItemId)
                    : new LoadoutSelection(
                        takeMelee,
                        takeFirearm,
                        ammoCount,
                        secureAntidote,
                        bandageCount,
                        medkitCount,
                        foodCount,
                        waterCount,
                        meleeWeaponId,
                        firearmWeaponId,
                        ammoItemId,
                        firearmAttachments),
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
                SkillTreeVersion = skillTreeVersion,
                PendingSkillTreeMigrationNotice = pendingSkillTreeMigrationNotice,
                SkillRanks = skillRanksList,
                ActiveContracts = activeContractsList,
                CompletedStoryContractIds = completedStoryList,
                ClaimedRepeatableContractIds = claimedRepeatablesList,
                ContractRotationSeed = contractRotationSeed,
                ContractRotationCounter = contractRotationCounter,
                OfferedRepeatableContracts = offeredRepeatablesList
            };

            return true;
        }
    }
}
