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
            SimpleJsonCodec.WriteIntProperty(sb, "firearmAttachments", (int)record.LastLoadout.FirearmAttachments, childIndent + 1, false);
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
                            ? (WeaponAttachmentFlags)parsedAtt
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
                LastLoadout = new LoadoutSelection(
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
                SkillRanks = skillRanksList
            };

            return true;
        }
    }
}
