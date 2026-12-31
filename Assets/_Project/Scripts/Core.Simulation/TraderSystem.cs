using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public readonly struct TraderProgressSaveData : IEquatable<TraderProgressSaveData>
    {
        public string TraderId { get; }
        public int TradeVolumeCredits { get; }
        public int ReputationPoints { get; }
        public int CompletedContractsCount { get; }
        public int LegacyReputationFloor { get; }

        public TraderProgressSaveData(string traderId, int tradeVolumeCredits)
            : this(traderId, tradeVolumeCredits, 0, 0, 0)
        {
        }

        public TraderProgressSaveData(
            string traderId,
            int tradeVolumeCredits,
            int reputationPoints,
            int completedContractsCount,
            int legacyReputationFloor = 0)
        {
            TraderId = string.IsNullOrWhiteSpace(traderId) ? string.Empty : traderId.Trim();
            TradeVolumeCredits = Math.Max(0, tradeVolumeCredits);
            ReputationPoints = Math.Max(0, reputationPoints);
            CompletedContractsCount = Math.Max(0, completedContractsCount);
            LegacyReputationFloor = Math.Clamp(legacyReputationFloor, 0, 3);
        }

        public bool Equals(TraderProgressSaveData other) =>
            string.Equals(TraderId, other.TraderId, StringComparison.Ordinal) &&
            TradeVolumeCredits == other.TradeVolumeCredits &&
            ReputationPoints == other.ReputationPoints &&
            CompletedContractsCount == other.CompletedContractsCount &&
            LegacyReputationFloor == other.LegacyReputationFloor;

        public override bool Equals(object obj) => obj is TraderProgressSaveData other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(TraderId, TradeVolumeCredits, ReputationPoints, CompletedContractsCount, LegacyReputationFloor);
    }

    [Serializable]
    public sealed class TraderOfferData
    {
        public string offerId = "";
        public string itemId = "";
        public int bundleQuantity = 1;
        public int priceCredits = 50;
        public int requiredRepLevel = 1;
        public string requiredCompletedContractId = "";
    }

    [Serializable]
    public sealed class TraderDefinitionData
    {
        public string traderId = "";
        public string displayName = "";
        public string factionName = "";
        public string specialty = "";
        public string portraitKey = "";
        public int repLevel2VolumeCredits = 350;
        public int repLevel3VolumeCredits = 850;
        public int repLevel4VolumeCredits = 1600;
        public int repLevel5VolumeCredits = 2500;
        public int repLevel2RequiredContracts = 1;
        public int repLevel3RequiredContracts = 2;
        public int repLevel4RequiredContracts = 4;
        public int repLevel5RequiredContracts = 6;
        public float baseSellMultiplier = 0.55f;
        public float preferredSellMultiplier = 0.72f;
        public float repLevelSellBonus = 0.05f;
        public List<string> preferredCategories = new List<string>();
        public List<string> preferredItemIds = new List<string>();
        public List<TraderOfferData> offers = new List<TraderOfferData>();
    }

    [Serializable]
    public sealed class TraderCatalogConfigData
    {
        public List<TraderDefinitionData> traders = new List<TraderDefinitionData>();
    }

    public sealed class TraderOfferDefinition
    {
        public string OfferId { get; }
        public string ItemId { get; }
        public int BundleQuantity { get; }
        public int PriceCredits { get; }
        public int RequiredRepLevel { get; }
        public string RequiredCompletedContractId { get; }

        public TraderOfferDefinition(
            string offerId,
            string itemId,
            int bundleQuantity,
            int priceCredits,
            int requiredRepLevel,
            string requiredCompletedContractId = null)
        {
            if (string.IsNullOrWhiteSpace(offerId))
            {
                throw new ArgumentException("OfferId must not be empty.", nameof(offerId));
            }

            if (string.IsNullOrWhiteSpace(itemId))
            {
                throw new ArgumentException("ItemId must not be empty.", nameof(itemId));
            }

            if (bundleQuantity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(bundleQuantity), "BundleQuantity must be >= 1.");
            }

            if (priceCredits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(priceCredits), "PriceCredits must be >= 0.");
            }

            OfferId = offerId.Trim();
            ItemId = itemId.Trim();
            BundleQuantity = bundleQuantity;
            PriceCredits = priceCredits;
            RequiredRepLevel = Math.Clamp(requiredRepLevel, 1, TraderDefinition.MaxReputationLevel);
            RequiredCompletedContractId = string.IsNullOrWhiteSpace(requiredCompletedContractId)
                ? string.Empty
                : requiredCompletedContractId.Trim();
        }
    }

    public sealed class TraderDefinition
    {
        public const int MaxReputationLevel = 5;

        private readonly HashSet<ItemCategory> _preferredCategories;
        private readonly HashSet<string> _preferredItemIds;

        public string TraderId { get; }
        public string DisplayName { get; }
        public string FactionName { get; }
        public string Specialty { get; }
        public string PortraitKey { get; }
        public int RepLevel2VolumeCredits { get; }
        public int RepLevel3VolumeCredits { get; }
        public int RepLevel4VolumeCredits { get; }
        public int RepLevel5VolumeCredits { get; }
        public int RepLevel2RequiredContracts { get; }
        public int RepLevel3RequiredContracts { get; }
        public int RepLevel4RequiredContracts { get; }
        public int RepLevel5RequiredContracts { get; }
        public float BaseSellMultiplier { get; }
        public float PreferredSellMultiplier { get; }
        public float RepLevelSellBonus { get; }
        public IReadOnlyList<TraderOfferDefinition> Offers { get; }

        public TraderDefinition(
            string traderId,
            string displayName,
            string factionName,
            string specialty,
            string portraitKey,
            int repLevel2VolumeCredits,
            int repLevel3VolumeCredits,
            float baseSellMultiplier,
            float preferredSellMultiplier,
            float repLevelSellBonus,
            IReadOnlyList<ItemCategory> preferredCategories,
            IReadOnlyList<string> preferredItemIds,
            IReadOnlyList<TraderOfferDefinition> offers,
            int repLevel2RequiredContracts = 1,
            int repLevel3RequiredContracts = 2,
            int repLevel4VolumeCredits = 0,
            int repLevel5VolumeCredits = 0,
            int repLevel4RequiredContracts = 0,
            int repLevel5RequiredContracts = 0)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                throw new ArgumentException("TraderId must not be empty.", nameof(traderId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("DisplayName must not be empty.", nameof(displayName));
            }

            if (offers == null || offers.Count == 0)
            {
                throw new ArgumentException("Trader must define at least one offer.", nameof(offers));
            }

            TraderId = traderId.Trim();
            DisplayName = displayName.Trim();
            FactionName = string.IsNullOrWhiteSpace(factionName) ? "UNABHÄNGIG" : factionName.Trim();
            Specialty = specialty != null ? specialty.Trim() : string.Empty;
            PortraitKey = string.IsNullOrWhiteSpace(portraitKey) ? TraderId : portraitKey.Trim();
            RepLevel2VolumeCredits = Math.Max(50, repLevel2VolumeCredits);
            RepLevel3VolumeCredits = Math.Max(RepLevel2VolumeCredits + 100, repLevel3VolumeCredits);
            int derivedLv4Vol = Math.Max(RepLevel3VolumeCredits + 250, (int)Math.Round(RepLevel3VolumeCredits * 1.8, MidpointRounding.AwayFromZero));
            RepLevel4VolumeCredits = repLevel4VolumeCredits > 0
                ? Math.Max(RepLevel3VolumeCredits + 100, repLevel4VolumeCredits)
                : derivedLv4Vol;
            int derivedLv5Vol = Math.Max(RepLevel4VolumeCredits + 350, (int)Math.Round(RepLevel4VolumeCredits * 1.55, MidpointRounding.AwayFromZero));
            RepLevel5VolumeCredits = repLevel5VolumeCredits > 0
                ? Math.Max(RepLevel4VolumeCredits + 100, repLevel5VolumeCredits)
                : derivedLv5Vol;

            RepLevel2RequiredContracts = Math.Max(0, repLevel2RequiredContracts);
            RepLevel3RequiredContracts = Math.Max(RepLevel2RequiredContracts, repLevel3RequiredContracts);
            int derivedLv4Con = Math.Max(RepLevel3RequiredContracts, 4);
            RepLevel4RequiredContracts = repLevel4RequiredContracts > 0
                ? Math.Max(RepLevel3RequiredContracts, repLevel4RequiredContracts)
                : derivedLv4Con;
            int derivedLv5Con = Math.Max(RepLevel4RequiredContracts, 6);
            RepLevel5RequiredContracts = repLevel5RequiredContracts > 0
                ? Math.Max(RepLevel4RequiredContracts, repLevel5RequiredContracts)
                : derivedLv5Con;
            BaseSellMultiplier = Math.Clamp(baseSellMultiplier, 0.10f, 1.0f);
            PreferredSellMultiplier = Math.Clamp(preferredSellMultiplier, BaseSellMultiplier, 1.25f);
            RepLevelSellBonus = Math.Clamp(repLevelSellBonus, 0f, 0.25f);

            _preferredCategories = new HashSet<ItemCategory>();
            if (preferredCategories != null)
            {
                for (int i = 0; i < preferredCategories.Count; i++)
                {
                    _preferredCategories.Add(preferredCategories[i]);
                }
            }

            _preferredItemIds = new HashSet<string>(StringComparer.Ordinal);
            if (preferredItemIds != null)
            {
                for (int i = 0; i < preferredItemIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(preferredItemIds[i]))
                    {
                        _preferredItemIds.Add(preferredItemIds[i].Trim());
                    }
                }
            }

            var seenOfferIds = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<TraderOfferDefinition>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                TraderOfferDefinition offer = offers[i];
                if (offer == null) continue;
                if (!seenOfferIds.Add(offer.OfferId))
                {
                    throw new ArgumentException($"Duplicate offerId '{offer.OfferId}' on trader '{TraderId}'.");
                }

                list.Add(offer);
            }

            Offers = list;
        }

        public int GetRequiredVolumeCreditsForLevel(int level)
        {
            return level switch
            {
                <= 1 => 0,
                2 => RepLevel2VolumeCredits,
                3 => RepLevel3VolumeCredits,
                4 => RepLevel4VolumeCredits,
                _ => RepLevel5VolumeCredits
            };
        }

        public int GetRequiredContractsForLevel(int level)
        {
            return level switch
            {
                <= 1 => 0,
                2 => RepLevel2RequiredContracts,
                3 => RepLevel3RequiredContracts,
                4 => RepLevel4RequiredContracts,
                _ => RepLevel5RequiredContracts
            };
        }

        public int GetReputationLevel(int tradeVolumeCredits)
        {
            int vol = Math.Max(0, tradeVolumeCredits);
            if (vol >= RepLevel5VolumeCredits) return 5;
            if (vol >= RepLevel4VolumeCredits) return 4;
            if (vol >= RepLevel3VolumeCredits) return 3;
            if (vol >= RepLevel2VolumeCredits) return 2;
            return 1;
        }

        public int GetReputationLevel(TraderProgressSaveData progress)
        {
            int vol = Math.Max(0, progress.TradeVolumeCredits);
            int contracts = Math.Max(0, progress.CompletedContractsCount);
            int legacyFloor = Math.Clamp(progress.LegacyReputationFloor, 0, 3);
            if (vol >= RepLevel5VolumeCredits && contracts >= RepLevel5RequiredContracts) return 5;
            if (vol >= RepLevel4VolumeCredits && contracts >= RepLevel4RequiredContracts) return 4;
            if ((vol >= RepLevel3VolumeCredits && contracts >= RepLevel3RequiredContracts) || legacyFloor >= 3) return 3;
            if ((vol >= RepLevel2VolumeCredits && contracts >= RepLevel2RequiredContracts) || legacyFloor >= 2) return 2;
            return 1;
        }

        public int GetReputationLevel(PlayerProfileState profile)
        {
            if (profile == null)
            {
                return 1;
            }

            return GetReputationLevel(profile.GetTraderProgress(TraderId));
        }

        public int GetNextThresholdContracts(TraderProgressSaveData progress)
        {
            int level = GetReputationLevel(progress);
            if (level >= MaxReputationLevel)
            {
                return RepLevel5RequiredContracts;
            }

            return GetRequiredContractsForLevel(level + 1);
        }

        public int GetNextThresholdCredits(TraderProgressSaveData progress)
        {
            int level = GetReputationLevel(progress);
            if (level >= MaxReputationLevel)
            {
                return RepLevel5VolumeCredits;
            }

            return GetRequiredVolumeCreditsForLevel(level + 1);
        }

        public float GetProgressToNextLevel01(TraderProgressSaveData progress)
        {
            int vol = Math.Max(0, progress.TradeVolumeCredits);
            int contracts = Math.Max(0, progress.CompletedContractsCount);
            int level = GetReputationLevel(progress);
            if (level >= MaxReputationLevel)
            {
                return 1f;
            }

            int prevVol = GetRequiredVolumeCreditsForLevel(level);
            int nextVol = GetRequiredVolumeCreditsForLevel(level + 1);
            int prevCon = GetRequiredContractsForLevel(level);
            int nextCon = GetRequiredContractsForLevel(level + 1);

            int volSpan = Math.Max(1, nextVol - prevVol);
            float vP = Math.Clamp((vol - prevVol) / (float)volSpan, 0f, 1f);
            float cP = nextCon <= prevCon
                ? 1f
                : Math.Clamp((contracts - prevCon) / (float)Math.Max(1, nextCon - prevCon), 0f, 1f);
            return Math.Clamp((vP + cP) * 0.5f, 0f, 1f);
        }

        public string GetReputationTierLabelDe(int repLevel)
        {
            return repLevel switch
            {
                >= 5 => "VERBÜNDET",
                4 => "LOYAL",
                3 => "VERTRAUT",
                2 => "BEKANNT",
                _ => "NEUTRAL"
            };
        }

        public int GetNextThresholdCredits(int tradeVolumeCredits)
        {
            int level = GetReputationLevel(tradeVolumeCredits);
            if (level >= MaxReputationLevel) return RepLevel5VolumeCredits;
            return GetRequiredVolumeCreditsForLevel(level + 1);
        }

        public float GetProgressToNextLevel01(int tradeVolumeCredits)
        {
            int vol = Math.Max(0, tradeVolumeCredits);
            int level = GetReputationLevel(vol);
            if (level >= MaxReputationLevel)
            {
                return 1f;
            }

            int prevVol = GetRequiredVolumeCreditsForLevel(level);
            int nextVol = GetRequiredVolumeCreditsForLevel(level + 1);
            int span = Math.Max(1, nextVol - prevVol);
            return Math.Clamp((vol - prevVol) / (float)span, 0f, 1f);
        }

        public bool PrefersItem(ItemDefinition item)
        {
            if (item == null) return false;
            return _preferredItemIds.Contains(item.Id) || _preferredCategories.Contains(item.Category);
        }

        public int ComputeUnitSellPriceCredits(ItemDefinition item, int repLevel)
        {
            if (item == null || item.ValueCredits <= 0)
            {
                return 0;
            }

            float baseMult = PrefersItem(item) ? PreferredSellMultiplier : BaseSellMultiplier;
            int clampedRep = Math.Clamp(repLevel, 1, MaxReputationLevel);
            float effectiveMult = baseMult + ((clampedRep - 1) * RepLevelSellBonus);
            int price = (int)Math.Round(item.ValueCredits * effectiveMult, MidpointRounding.AwayFromZero);
            return Math.Max(1, price);
        }

        public TraderOfferDefinition FindOffer(string offerId)
        {
            if (string.IsNullOrWhiteSpace(offerId))
            {
                return null;
            }

            string trimmed = offerId.Trim();
            for (int i = 0; i < Offers.Count; i++)
            {
                if (string.Equals(Offers[i].OfferId, trimmed, StringComparison.Ordinal))
                {
                    return Offers[i];
                }
            }

            return null;
        }
    }

    public sealed class TraderCatalogConfig
    {
        private readonly Dictionary<string, TraderDefinition> _byId;

        public IReadOnlyList<TraderDefinition> Traders { get; }

        public TraderCatalogConfig(IReadOnlyList<TraderDefinition> traders)
        {
            if (traders == null || traders.Count == 0)
            {
                throw new ArgumentException("Trader catalog must contain at least one trader.", nameof(traders));
            }

            _byId = new Dictionary<string, TraderDefinition>(StringComparer.Ordinal);
            var list = new List<TraderDefinition>(traders.Count);
            for (int i = 0; i < traders.Count; i++)
            {
                TraderDefinition t = traders[i];
                if (t == null) continue;
                if (_byId.ContainsKey(t.TraderId))
                {
                    throw new ArgumentException($"Duplicate traderId '{t.TraderId}'.", nameof(traders));
                }

                _byId.Add(t.TraderId, t);
                list.Add(t);
            }

            if (list.Count == 0)
            {
                throw new ArgumentException("Trader catalog must contain at least one valid trader.", nameof(traders));
            }

            Traders = list;
        }

        public TraderDefinition FindById(string traderId)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return null;
            }

            return _byId.TryGetValue(traderId.Trim(), out TraderDefinition trader) ? trader : null;
        }

        public static TraderCatalogConfig FromData(TraderCatalogConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var list = new List<TraderDefinition>();
            if (data.traders != null)
            {
                for (int i = 0; i < data.traders.Count; i++)
                {
                    TraderDefinitionData raw = data.traders[i];
                    if (raw == null) continue;

                    var prefCats = new List<ItemCategory>();
                    if (raw.preferredCategories != null)
                    {
                        for (int c = 0; c < raw.preferredCategories.Count; c++)
                        {
                            if (Enum.TryParse(raw.preferredCategories[c], ignoreCase: true, out ItemCategory cat))
                            {
                                prefCats.Add(cat);
                            }
                        }
                    }

                    var offers = new List<TraderOfferDefinition>();
                    if (raw.offers != null)
                    {
                        for (int o = 0; o < raw.offers.Count; o++)
                        {
                            TraderOfferData rawOffer = raw.offers[o];
                            if (rawOffer == null) continue;
                            offers.Add(new TraderOfferDefinition(
                                rawOffer.offerId,
                                rawOffer.itemId,
                                rawOffer.bundleQuantity,
                                rawOffer.priceCredits,
                                rawOffer.requiredRepLevel,
                                rawOffer.requiredCompletedContractId));
                        }
                    }

                    list.Add(new TraderDefinition(
                        raw.traderId,
                        raw.displayName,
                        raw.factionName,
                        raw.specialty,
                        raw.portraitKey,
                        raw.repLevel2VolumeCredits,
                        raw.repLevel3VolumeCredits,
                        raw.baseSellMultiplier,
                        raw.preferredSellMultiplier,
                        raw.repLevelSellBonus,
                        prefCats,
                        raw.preferredItemIds,
                        offers,
                        raw.repLevel2RequiredContracts,
                        raw.repLevel3RequiredContracts,
                        raw.repLevel4VolumeCredits,
                        raw.repLevel5VolumeCredits,
                        raw.repLevel4RequiredContracts,
                        raw.repLevel5RequiredContracts));
                }
            }

            return new TraderCatalogConfig(list);
        }

        public static TraderCatalogConfig Default()
        {
            var data = new TraderCatalogConfigData
            {
                traders = new List<TraderDefinitionData>
                {
                    new TraderDefinitionData
                    {
                        traderId = "trader_medic",
                        displayName = "Dr. Mara Lindner",
                        factionName = "ZIVIL-SANITÄTSDIENST",
                        specialty = "Gegenmittel · Feldmedizin · Proviant",
                        portraitKey = "medic",
                        repLevel2VolumeCredits = 300,
                        repLevel3VolumeCredits = 750,
                        repLevel4VolumeCredits = 1400,
                        repLevel5VolumeCredits = 2200,
                        repLevel2RequiredContracts = 1,
                        repLevel3RequiredContracts = 2,
                        repLevel4RequiredContracts = 4,
                        repLevel5RequiredContracts = 6,
                        baseSellMultiplier = 0.55f,
                        preferredSellMultiplier = 0.72f,
                        repLevelSellBonus = 0.05f,
                        preferredCategories = new List<string> { "Medical", "Antidote", "Consumable" },
                        preferredItemIds = new List<string> { "loot_med_supplies" },
                        offers = new List<TraderOfferData>
                        {
                            new TraderOfferData { offerId = "medic_bandage", itemId = "med_bandage", bundleQuantity = 1, priceCredits = 45, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "medic_water", itemId = "loot_water_bottle", bundleQuantity = 1, priceCredits = 55, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "medic_food", itemId = "loot_canned_food", bundleQuantity = 1, priceCredits = 65, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "medic_supplies", itemId = "loot_med_supplies", bundleQuantity = 1, priceCredits = 95, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "medic_medkit", itemId = "loot_med_kit", bundleQuantity = 1, priceCredits = 115, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "medic_antidote", itemId = "med_antidote", bundleQuantity = 1, priceCredits = 290, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "medic_serum_bundle", itemId = "med_antidote", bundleQuantity = 2, priceCredits = 520, requiredRepLevel = 5, requiredCompletedContractId = "contract_medic_06" }
                        }
                    },
                    new TraderDefinitionData
                    {
                        traderId = "trader_tech",
                        displayName = "Tarek Novak",
                        factionName = "FREIE WERKSTÄTTEN",
                        specialty = "Technik · Ersatzteile · Fahrzeug-Komponenten",
                        portraitKey = "tech",
                        repLevel2VolumeCredits = 350,
                        repLevel3VolumeCredits = 850,
                        repLevel4VolumeCredits = 1600,
                        repLevel5VolumeCredits = 2500,
                        repLevel2RequiredContracts = 1,
                        repLevel3RequiredContracts = 2,
                        repLevel4RequiredContracts = 4,
                        repLevel5RequiredContracts = 6,
                        baseSellMultiplier = 0.55f,
                        preferredSellMultiplier = 0.74f,
                        repLevelSellBonus = 0.05f,
                        preferredCategories = new List<string> { "Loot", "WeaponAttachment" },
                        preferredItemIds = new List<string>
                        {
                            "loot_electronics",
                            "loot_scrap_metal",
                            "loot_vehicle_parts",
                            "loot_fuel_canister",
                            "mod_red_dot",
                            "mod_tactical_light",
                            "mod_suppressor",
                            "mod_extended_mag"
                        },
                        offers = new List<TraderOfferData>
                        {
                            new TraderOfferData { offerId = "tech_scrap_bundle", itemId = "loot_scrap_metal", bundleQuantity = 2, priceCredits = 95, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "tech_crowbar", itemId = "melee_crowbar", bundleQuantity = 1, priceCredits = 80, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "tech_mod_taclight", itemId = "mod_tactical_light", bundleQuantity = 1, priceCredits = 175, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "tech_pipe_wrench", itemId = "melee_pipe_wrench", bundleQuantity = 1, priceCredits = 175, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "tech_baseball_bat", itemId = "melee_baseball_bat", bundleQuantity = 1, priceCredits = 165, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "tech_electronics", itemId = "loot_electronics", bundleQuantity = 1, priceCredits = 145, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "tech_ammo_12", itemId = "ammo_9mm", bundleQuantity = 12, priceCredits = 85, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "tech_fuel_canister", itemId = "loot_fuel_canister", bundleQuantity = 1, priceCredits = 320, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "tech_mod_quickmag", itemId = "mod_quick_mag", bundleQuantity = 1, priceCredits = 260, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "tech_mod_lasersight", itemId = "mod_laser_sight", bundleQuantity = 1, priceCredits = 320, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "tech_ammo_762_10", itemId = "ammo_762", bundleQuantity = 10, priceCredits = 195, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "tech_mod_reddot", itemId = "mod_red_dot", bundleQuantity = 1, priceCredits = 290, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "tech_mod_vertgrip", itemId = "mod_vertical_grip", bundleQuantity = 1, priceCredits = 290, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "tech_vehicle_parts", itemId = "loot_vehicle_parts", bundleQuantity = 1, priceCredits = 420, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "tech_mod_suppressor", itemId = "mod_suppressor", bundleQuantity = 1, priceCredits = 360, requiredRepLevel = 5 },
                            new TraderOfferData { offerId = "tech_sledgehammer", itemId = "melee_sledgehammer", bundleQuantity = 1, priceCredits = 390, requiredRepLevel = 5 },
                            new TraderOfferData { offerId = "tech_fuel_bundle", itemId = "loot_fuel_canister", bundleQuantity = 2, priceCredits = 480, requiredRepLevel = 5, requiredCompletedContractId = "contract_tech_06" }
                        }
                    },
                    new TraderDefinitionData
                    {
                        traderId = "trader_quartermaster",
                        displayName = "Hagen Brandt",
                        factionName = "ZIVILSCHUTZ-KOMMANDO",
                        specialty = "Waffen · Kaliber 9mm/12G/5.56/7.62/.308 · Mods",
                        portraitKey = "quartermaster",
                        repLevel2VolumeCredits = 350,
                        repLevel3VolumeCredits = 850,
                        repLevel4VolumeCredits = 1600,
                        repLevel5VolumeCredits = 2600,
                        repLevel2RequiredContracts = 1,
                        repLevel3RequiredContracts = 2,
                        repLevel4RequiredContracts = 4,
                        repLevel5RequiredContracts = 6,
                        baseSellMultiplier = 0.55f,
                        preferredSellMultiplier = 0.70f,
                        repLevelSellBonus = 0.05f,
                        preferredCategories = new List<string> { "MeleeWeapon", "Firearm", "Ammo", "WeaponAttachment" },
                        preferredItemIds = new List<string>(),
                        offers = new List<TraderOfferData>
                        {
                            new TraderOfferData { offerId = "qm_ammo_12", itemId = "ammo_9mm", bundleQuantity = 12, priceCredits = 80, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "qm_crowbar", itemId = "melee_crowbar", bundleQuantity = 1, priceCredits = 75, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "qm_combat_knife", itemId = "melee_combat_knife", bundleQuantity = 1, priceCredits = 135, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "qm_police_baton", itemId = "melee_police_baton", bundleQuantity = 1, priceCredits = 145, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "qm_food", itemId = "loot_canned_food", bundleQuantity = 1, priceCredits = 65, requiredRepLevel = 1 },
                            new TraderOfferData { offerId = "qm_pistol", itemId = "gun_pistol_9mm", bundleQuantity = 1, priceCredits = 265, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "qm_baseball_bat", itemId = "melee_baseball_bat", bundleQuantity = 1, priceCredits = 160, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "qm_ammo_12g_8", itemId = "ammo_12g", bundleQuantity = 8, priceCredits = 115, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "qm_ammo_24", itemId = "ammo_9mm", bundleQuantity = 24, priceCredits = 150, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "qm_mod_muzzle_brake", itemId = "mod_muzzle_brake", bundleQuantity = 1, priceCredits = 295, requiredRepLevel = 2 },
                            new TraderOfferData { offerId = "qm_machete", itemId = "melee_machete", bundleQuantity = 1, priceCredits = 195, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_fire_axe", itemId = "melee_fire_axe", bundleQuantity = 1, priceCredits = 240, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_smg_9mm", itemId = "gun_smg_9mm", bundleQuantity = 1, priceCredits = 460, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_shotgun_12g", itemId = "gun_shotgun_12g", bundleQuantity = 1, priceCredits = 520, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_mod_extmag", itemId = "mod_extended_mag", bundleQuantity = 1, priceCredits = 260, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_mod_tactical_stock", itemId = "mod_tactical_stock", bundleQuantity = 1, priceCredits = 355, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_medkit", itemId = "loot_med_kit", bundleQuantity = 1, priceCredits = 110, requiredRepLevel = 3 },
                            new TraderOfferData { offerId = "qm_carbine_556", itemId = "gun_carbine_556", bundleQuantity = 1, priceCredits = 780, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_dmr_sks", itemId = "gun_dmr_sks", bundleQuantity = 1, priceCredits = 890, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_ammo_556_12", itemId = "ammo_556", bundleQuantity = 12, priceCredits = 165, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_ammo_762_10", itemId = "ammo_762", bundleQuantity = 10, priceCredits = 190, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_mod_suppressor", itemId = "mod_suppressor", bundleQuantity = 1, priceCredits = 350, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_mod_scope_3x", itemId = "mod_scope_3x", bundleQuantity = 1, priceCredits = 460, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_mod_bipod", itemId = "mod_bipod", bundleQuantity = 1, priceCredits = 380, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_antidote", itemId = "med_antidote", bundleQuantity = 1, priceCredits = 300, requiredRepLevel = 4 },
                            new TraderOfferData { offerId = "qm_sniper_308", itemId = "gun_sniper_308", bundleQuantity = 1, priceCredits = 1420, requiredRepLevel = 5 },
                            new TraderOfferData { offerId = "qm_ammo_308_10", itemId = "ammo_308", bundleQuantity = 10, priceCredits = 340, requiredRepLevel = 5 },
                            new TraderOfferData { offerId = "qm_mod_scope_6x", itemId = "mod_scope_6x", bundleQuantity = 1, priceCredits = 660, requiredRepLevel = 5 },
                            new TraderOfferData { offerId = "qm_sniper_ammo_pack", itemId = "ammo_308", bundleQuantity = 20, priceCredits = 520, requiredRepLevel = 5, requiredCompletedContractId = "contract_qm_06" }
                        }
                    }
                }
            };

            return FromData(data);
        }
    }

    public enum TradeFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        TraderNotFound = 2,
        OfferNotFound = 3,
        ItemNotFound = 4,
        ReputationTooLow = 5,
        InsufficientCredits = 6,
        InsufficientStashSpace = 7,
        InsufficientItemQuantity = 8,
        InvalidQuantity = 9,
        ContractPrerequisiteNotMet = 10
    }

    public sealed class TradeTransactionResult
    {
        public bool Succeeded { get; }
        public bool IsBuy { get; }
        public TradeFailureReason FailureReason { get; }
        public string TraderId { get; }
        public string ItemId { get; }
        public int Quantity { get; }
        public int CreditsDelta { get; }
        public int RepLevelBefore { get; }
        public int RepLevelAfter { get; }
        public bool RepLeveledUp => RepLevelAfter > RepLevelBefore;
        public string MessageDe { get; }

        public TradeTransactionResult(
            bool succeeded,
            bool isBuy,
            TradeFailureReason failureReason,
            string traderId,
            string itemId,
            int quantity,
            int creditsDelta,
            int repLevelBefore,
            int repLevelAfter,
            string messageDe)
        {
            Succeeded = succeeded;
            IsBuy = isBuy;
            FailureReason = failureReason;
            TraderId = traderId ?? string.Empty;
            ItemId = itemId ?? string.Empty;
            Quantity = Math.Max(0, quantity);
            CreditsDelta = creditsDelta;
            RepLevelBefore = repLevelBefore;
            RepLevelAfter = repLevelAfter;
            MessageDe = messageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure deterministic trading service with reputation level progression (1-5)
    /// and atomic StashGrid / Credits verification. Zero UnityEngine dependencies.
    /// </summary>
    public static class TraderService
    {
        /// <summary>
        /// R4-04 Anti-Arbitrage Invariant: selling a bought bundle back to ANY trader (Rep 1-5, 0..Max Economy skills)
        /// must never exceed floor(effectiveBuyPrice * 0.90).
        /// </summary>
        public const double AntiArbitrageMaxSellToBuyRatio = 0.90;

        public static int ComputeBuyOfferPriceCredits(TraderOfferDefinition offer, PlayerProgressionModifiers progressionModifiers = null)
        {
            if (offer == null || offer.PriceCredits <= 0)
            {
                return 0;
            }

            return progressionModifiers != null
                ? progressionModifiers.ApplyTraderBuyDiscount(offer.PriceCredits)
                : offer.PriceCredits;
        }

        /// <summary>
        /// Returns the maximum unit sell price allowed for <paramref name="itemId"/> across all trader offers
        /// so that buying any offer bundle and selling it back (even at Rep 5 + Max Economy skills) never
        /// exceeds <c>floor(effectiveBuyPrice * 0.90)</c>. Returns -1 when no trader sells the item.
        /// </summary>
        public static int ComputeAntiArbitrageMaxUnitSellCredits(
            string itemId,
            TraderCatalogConfig tradersConfig,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return -1;
            }

            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            string trimmed = itemId.Trim();
            int minCap = int.MaxValue;

            for (int t = 0; t < tCfg.Traders.Count; t++)
            {
                IReadOnlyList<TraderOfferDefinition> offers = tCfg.Traders[t].Offers;
                for (int o = 0; o < offers.Count; o++)
                {
                    TraderOfferDefinition offer = offers[o];
                    if (offer == null || offer.PriceCredits <= 0 || offer.BundleQuantity < 1)
                    {
                        continue;
                    }

                    if (!string.Equals(offer.ItemId, trimmed, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int effectiveBuy = ComputeBuyOfferPriceCredits(offer, progressionModifiers);
                    int maxBundleSell = (int)Math.Floor(effectiveBuy * AntiArbitrageMaxSellToBuyRatio);
                    int maxUnitSell = Math.Max(0, maxBundleSell / offer.BundleQuantity);
                    if (maxUnitSell < minCap)
                    {
                        minCap = maxUnitSell;
                    }
                }
            }

            return minCap == int.MaxValue ? -1 : minCap;
        }

        public static bool CanBuyOffer(
            PlayerProfileState profile,
            string traderId,
            string offerId,
            TraderCatalogConfig tradersConfig,
            ItemsAndLoadoutsConfig itemsConfig,
            out TradeFailureReason failureReason,
            out string reasonDe,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            failureReason = TradeFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                failureReason = TradeFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();

            TraderDefinition trader = tCfg.FindById(traderId);
            if (trader == null)
            {
                failureReason = TradeFailureReason.TraderNotFound;
                reasonDe = "Unbekannter Händler.";
                return false;
            }

            TraderOfferDefinition offer = trader.FindOffer(offerId);
            if (offer == null)
            {
                failureReason = TradeFailureReason.OfferNotFound;
                reasonDe = "Angebot nicht verfügbar.";
                return false;
            }

            if (!iCfg.TryGetItem(offer.ItemId, out ItemDefinition itemDef))
            {
                failureReason = TradeFailureReason.ItemNotFound;
                reasonDe = "Unbekannter Gegenstand im Händler-Sortiment.";
                return false;
            }

            TraderProgressSaveData progress = profile.GetTraderProgress(trader.TraderId);
            int repLevel = trader.GetReputationLevel(progress);
            if (repLevel < offer.RequiredRepLevel)
            {
                int reqVol = trader.GetRequiredVolumeCreditsForLevel(offer.RequiredRepLevel);
                int reqCon = trader.GetRequiredContractsForLevel(offer.RequiredRepLevel);
                int missingCon = Math.Max(0, reqCon - progress.CompletedContractsCount);
                bool hasVol = progress.TradeVolumeCredits >= reqVol;
                bool hasCon = progress.CompletedContractsCount >= reqCon;

                failureReason = TradeFailureReason.ReputationTooLow;
                if (hasVol && !hasCon)
                {
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Gesperrt: Benötigt Ruf-Stufe {0} bei {1} (noch {2} Kontrakt(e) abschließen).",
                        offer.RequiredRepLevel,
                        trader.DisplayName,
                        missingCon);
                }
                else if (!hasVol && hasCon)
                {
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Gesperrt: Benötigt Ruf-Stufe {0} bei {1} ({2}/{3} CR Handelsvolumen).",
                        offer.RequiredRepLevel,
                        trader.DisplayName,
                        progress.TradeVolumeCredits,
                        reqVol);
                }
                else
                {
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Gesperrt: Benötigt Ruf-Stufe {0} bei {1} ({2}/{3} CR · {4}/{5} Kontrakte).",
                        offer.RequiredRepLevel,
                        trader.DisplayName,
                        progress.TradeVolumeCredits,
                        reqVol,
                        progress.CompletedContractsCount,
                        reqCon);
                }

                return false;
            }

            if (!string.IsNullOrWhiteSpace(offer.RequiredCompletedContractId) &&
                !profile.HasCompletedStoryContract(offer.RequiredCompletedContractId))
            {
                failureReason = TradeFailureReason.ContractPrerequisiteNotMet;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Gesperrt: Benötigt Abschluss von Kontrakt '{0}' bei {1}.",
                    offer.RequiredCompletedContractId,
                    trader.DisplayName);
                return false;
            }

            int effectivePrice = ComputeBuyOfferPriceCredits(offer, progressionModifiers);
            if (profile.Credits < effectivePrice)
            {
                failureReason = TradeFailureReason.InsufficientCredits;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Nicht genug Credits ({0} CR benötigt, {1} CR vorhanden).",
                    effectivePrice,
                    profile.Credits);
                return false;
            }

            profile.ReconcileStashGridWithLegacyContainer();
            if (!profile.StashGrid.CanAutoAdd(itemDef.Id, offer.BundleQuantity, iCfg))
            {
                failureReason = TradeFailureReason.InsufficientStashSpace;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Kein Platz im Stash-Raster ({0}×{1}) für {2}.",
                    itemDef.GridWidth,
                    itemDef.GridHeight,
                    itemDef.DisplayName);
                return false;
            }

            return true;
        }

        public static TradeTransactionResult TryBuyOffer(
            PlayerProfileState profile,
            string traderId,
            string offerId,
            TraderCatalogConfig tradersConfig,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            TraderDefinition trader = tCfg.FindById(traderId);
            TraderOfferDefinition offer = trader != null ? trader.FindOffer(offerId) : null;
            int repBefore = (profile != null && trader != null)
                ? trader.GetReputationLevel(profile)
                : 1;

            if (!CanBuyOffer(profile, traderId, offerId, tCfg, iCfg, out TradeFailureReason fail, out string reasonDe, progressionModifiers))
            {
                return new TradeTransactionResult(
                    succeeded: false,
                    isBuy: true,
                    failureReason: fail,
                    traderId: traderId,
                    itemId: offer != null ? offer.ItemId : string.Empty,
                    quantity: 0,
                    creditsDelta: 0,
                    repLevelBefore: repBefore,
                    repLevelAfter: repBefore,
                    messageDe: reasonDe);
            }

            int effectivePrice = ComputeBuyOfferPriceCredits(offer, progressionModifiers);

            // Atomic commit: grid space and credits were verified above
            if (!profile.TrySpendCredits(effectivePrice))
            {
                return new TradeTransactionResult(false, true, TradeFailureReason.InsufficientCredits,
                    trader.TraderId, offer.ItemId, 0, 0, repBefore, repBefore, "Nicht genug Credits.");
            }

            if (!profile.TryAddToStashAtomic(offer.ItemId, offer.BundleQuantity))
            {
                // Roll back credits if anything unexpected blocked grid placement
                profile.AddCredits(effectivePrice);
                return new TradeTransactionResult(false, true, TradeFailureReason.InsufficientStashSpace,
                    trader.TraderId, offer.ItemId, 0, 0, repBefore, repBefore, "Kein freier Rasterplatz im Stash.");
            }

            profile.AddTraderVolume(trader.TraderId, effectivePrice);
            int repAfter = trader.GetReputationLevel(profile);
            string itemName = iCfg.GetDisplayName(offer.ItemId);

            string msg = repAfter > repBefore
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "Gekauft: {0}× {1} (-{2} CR) · RUF-AUFSTIEG STUFE {3} bei {4}!",
                    offer.BundleQuantity,
                    itemName,
                    effectivePrice,
                    repAfter,
                    trader.DisplayName)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "Gekauft: {0}× {1} für {2} CR.",
                    offer.BundleQuantity,
                    itemName,
                    effectivePrice);

            return new TradeTransactionResult(
                succeeded: true,
                isBuy: true,
                failureReason: TradeFailureReason.None,
                traderId: trader.TraderId,
                itemId: offer.ItemId,
                quantity: offer.BundleQuantity,
                creditsDelta: -effectivePrice,
                repLevelBefore: repBefore,
                repLevelAfter: repAfter,
                messageDe: msg);
        }

        public static int ComputeSellTotalCredits(
            PlayerProfileState profile,
            string traderId,
            string itemId,
            int quantity,
            TraderCatalogConfig tradersConfig,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            if (quantity <= 0 || string.IsNullOrWhiteSpace(itemId))
            {
                return 0;
            }

            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            TraderDefinition trader = tCfg.FindById(traderId);
            if (trader == null || !iCfg.TryGetItem(itemId, out ItemDefinition itemDef))
            {
                return 0;
            }

            int repLevel = profile != null ? trader.GetReputationLevel(profile) : 1;
            int unitPrice = trader.ComputeUnitSellPriceCredits(itemDef, repLevel);
            if (unitPrice <= 0)
            {
                return 0;
            }

            if (progressionModifiers != null)
            {
                float mul = progressionModifiers.GetTraderSellPriceMultiplier(itemDef.Category);
                if (mul > 1.001f)
                {
                    unitPrice = Math.Max(1, (int)Math.Round(unitPrice * mul, MidpointRounding.AwayFromZero));
                }
            }

            int maxAllowedUnitSell = ComputeAntiArbitrageMaxUnitSellCredits(itemDef.Id, tCfg, progressionModifiers);
            if (maxAllowedUnitSell >= 0 && unitPrice > maxAllowedUnitSell)
            {
                unitPrice = maxAllowedUnitSell;
            }

            long total = (long)unitPrice * quantity;
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public static TradeTransactionResult TrySellFromStash(
            PlayerProfileState profile,
            string traderId,
            string itemId,
            int quantity,
            TraderCatalogConfig tradersConfig,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProgressionModifiers progressionModifiers = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            if (profile == null)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InvalidProfile,
                    traderId, itemId, 0, 0, 1, 1, "Kein aktives Profil geladen.");
            }

            if (quantity <= 0)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InvalidQuantity,
                    traderId, itemId, 0, 0, 1, 1, "Ungültige Verkaufsmenge.");
            }

            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            TraderDefinition trader = tCfg.FindById(traderId);
            if (trader == null)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.TraderNotFound,
                    traderId, itemId, 0, 0, 1, 1, "Unbekannter Händler.");
            }

            int repBefore = trader.GetReputationLevel(profile);
            if (!iCfg.TryGetItem(itemId, out ItemDefinition itemDef))
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.ItemNotFound,
                    trader.TraderId, itemId, 0, 0, repBefore, repBefore, "Unbekannter Gegenstand.");
            }

            profile.ReconcileStashGridWithLegacyContainer();
            int owned = profile.Stash.GetCount(itemDef.Id);
            if (owned < quantity)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientItemQuantity,
                    trader.TraderId, itemDef.Id, 0, 0, repBefore, repBefore,
                    string.Format(CultureInfo.InvariantCulture, "Nur {0}× {1} im Stash vorhanden.", owned, itemDef.DisplayName));
            }

            int totalPayout = ComputeSellTotalCredits(profile, trader.TraderId, itemDef.Id, quantity, tCfg, iCfg, progressionModifiers);

            var soldPerUnitMods = new List<WeaponAttachmentFlags>();
            if (!profile.TryRemoveFromStash(itemDef.Id, quantity, out _, soldPerUnitMods))
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientItemQuantity,
                    trader.TraderId, itemDef.Id, 0, 0, repBefore, repBefore, "Konnte Gegenstand nicht aus Stash entfernen.");
            }

            // Issue #1 & #18 & R3-04/R4-06 & CR-03: Clear any equipped slot whose sold weapon instance left stash
            // WITHOUT double-refunding, then deterministically return every mounted attachment from every sold weapon instance to Stash.
            bool anySoldSlotCleared = profile.ClearDepletedEquippedSlotsWithoutRefundingMods(itemDef.Id);
            WeaponReconcileResult weaponReconcile = profile.ReconcileEquippedWeaponsWithStash(weaponCatalog);
            int extraReturnedMods = 0;
            if (soldPerUnitMods.Count > 0)
            {
                WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
                for (int u = 0; u < soldPerUnitMods.Count; u++)
                {
                    List<string> modIds = catalog.ExpandAttachmentItemIds(soldPerUnitMods[u]);
                    for (int i = 0; i < modIds.Count; i++)
                    {
                        profile.AddToStash(modIds[i], 1);
                        extraReturnedMods++;
                    }
                }
            }
            int totalReturnedMods = weaponReconcile.ReturnedModsCount + extraReturnedMods;

            profile.AddCredits(totalPayout);
            profile.AddTraderVolume(trader.TraderId, totalPayout);
            int repAfter = trader.GetReputationLevel(profile);

            string msg = repAfter > repBefore
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "Verkauft: {0}× {1} (+{2} CR) · RUF-AUFSTIEG STUFE {3} bei {4}!",
                    quantity,
                    itemDef.DisplayName,
                    totalPayout,
                    repAfter,
                    trader.DisplayName)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "Verkauft: {0}× {1} für +{2} CR.",
                    quantity,
                    itemDef.DisplayName,
                    totalPayout);

            if (anySoldSlotCleared || weaponReconcile.AnyCleared)
            {
                msg += totalReturnedMods > 0
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        " Aus Einsatz-Loadout entfernt ({0} Mod(s) im Stash gesichert).",
                        totalReturnedMods)
                    : " Aus Einsatz-Loadout entfernt.";
            }
            else if (extraReturnedMods > 0)
            {
                msg += string.Format(
                    CultureInfo.InvariantCulture,
                    " ({0} montierte Mod(s) im Stash gesichert).",
                    extraReturnedMods);
            }

            return new TradeTransactionResult(
                succeeded: true,
                isBuy: false,
                failureReason: TradeFailureReason.None,
                traderId: trader.TraderId,
                itemId: itemDef.Id,
                quantity: quantity,
                creditsDelta: totalPayout,
                repLevelBefore: repBefore,
                repLevelAfter: repAfter,
                messageDe: msg);
        }

        public static TradeTransactionResult TrySellStashInstance(
            PlayerProfileState profile,
            string traderId,
            string stashInstanceId,
            TraderCatalogConfig tradersConfig,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProgressionModifiers progressionModifiers = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            if (profile == null)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InvalidProfile,
                    traderId, string.Empty, 0, 0, 1, 1, "Kein aktives Profil geladen.");
            }

            TraderCatalogConfig tCfg = tradersConfig ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            TraderDefinition trader = tCfg.FindById(traderId);
            if (trader == null)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.TraderNotFound,
                    traderId, string.Empty, 0, 0, 1, 1, "Unbekannter Händler.");
            }

            int repBefore = trader.GetReputationLevel(profile);
            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientItemQuantity,
                    trader.TraderId, string.Empty, 0, 0, repBefore, repBefore, "Ungültiger Lager-Eintrag.");
            }

            profile.ReconcileStashGridWithLegacyContainer();
            GridItemPlacement placement = profile.StashGrid.FindByInstanceId(stashInstanceId.Trim());
            if (placement == null || placement.Quantity <= 0)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientItemQuantity,
                    trader.TraderId, string.Empty, 0, 0, repBefore, repBefore, "Gegenstand nicht im Lager gefunden.");
            }

            if (!iCfg.TryGetItem(placement.ItemId, out ItemDefinition itemDef))
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.ItemNotFound,
                    trader.TraderId, placement.ItemId, 0, 0, repBefore, repBefore, "Unbekannter Gegenstand.");
            }

            string targetInstanceId = placement.InstanceId;
            int quantity = placement.Quantity;
            int equippedSlot = profile.GetEquippedSlotIndexForStashInstance(targetInstanceId);
            int totalPayout = ComputeSellTotalCredits(profile, trader.TraderId, itemDef.Id, quantity, tCfg, iCfg, progressionModifiers);

            if (!profile.TryRemoveStashInstance(targetInstanceId, quantity, out GridItemPlacement removed))
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientItemQuantity,
                    trader.TraderId, itemDef.Id, 0, 0, repBefore, repBefore, "Konnte Gegenstand nicht aus Stash entfernen.");
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            List<string> modIds = removed.Attachments != WeaponAttachmentFlags.None
                ? catalog.ExpandAttachmentItemIds(removed.Attachments)
                : new List<string>();

            if (modIds.Count > 0)
            {
                var modStacks = new List<ItemStack>(modIds.Count);
                for (int i = 0; i < modIds.Count; i++)
                {
                    modStacks.Add(new ItemStack(modIds[i], 1));
                }

                if (!profile.StashGrid.CanAutoAddBatch(modStacks, iCfg))
                {
                    GridItemPlacement restored = null;
                    if (!profile.StashGrid.TryPlaceNew(
                            removed.ItemId,
                            removed.Quantity,
                            removed.X,
                            removed.Y,
                            removed.IsRotated,
                            iCfg,
                            out restored,
                            removed.Attachments))
                    {
                        profile.StashGrid.TryAutoAdd(removed.ItemId, removed.Quantity, iCfg, removed.Attachments);
                    }

                    profile.Stash.TryAdd(removed.ItemId, removed.Quantity);
                    if (restored != null && (equippedSlot == 0 || equippedSlot == 1))
                    {
                        profile.TrySelectWeaponInstanceInSlot(equippedSlot, restored.InstanceId, catalog, out _);
                    }

                    return new TradeTransactionResult(false, false, TradeFailureReason.InsufficientStashSpace,
                        trader.TraderId, itemDef.Id, 0, 0, repBefore, repBefore,
                        string.Format(CultureInfo.InvariantCulture, "Kein Platz im Stash-Raster für die {0} montierten Mods.", modIds.Count));
                }
            }

            if (equippedSlot == 0 || equippedSlot == 1)
            {
                profile.ClearSelectedWeaponInSlot(equippedSlot);
            }

            for (int i = 0; i < modIds.Count; i++)
            {
                profile.AddToStash(modIds[i], 1);
            }

            profile.AddCredits(totalPayout);
            profile.AddTraderVolume(trader.TraderId, totalPayout);
            int repAfter = trader.GetReputationLevel(profile);

            string msg = repAfter > repBefore
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "Verkauft: {0}× {1} (+{2} CR) · RUF-AUFSTIEG STUFE {3} bei {4}!",
                    quantity,
                    itemDef.DisplayName,
                    totalPayout,
                    repAfter,
                    trader.DisplayName)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "Verkauft: {0}× {1} für +{2} CR.",
                    quantity,
                    itemDef.DisplayName,
                    totalPayout);

            if (equippedSlot == 0 || equippedSlot == 1)
            {
                msg += modIds.Count > 0
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        " Aus Slot {0} entfernt ({1} Mod(s) im Stash gesichert).",
                        equippedSlot + 1,
                        modIds.Count)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        " Aus Slot {0} entfernt.",
                        equippedSlot + 1);
            }
            else if (modIds.Count > 0)
            {
                msg += string.Format(
                    CultureInfo.InvariantCulture,
                    " ({0} montierte Mod(s) im Stash gesichert).",
                    modIds.Count);
            }

            return new TradeTransactionResult(
                succeeded: true,
                isBuy: false,
                failureReason: TradeFailureReason.None,
                traderId: trader.TraderId,
                itemId: itemDef.Id,
                quantity: quantity,
                creditsDelta: totalPayout,
                repLevelBefore: repBefore,
                repLevelAfter: repAfter,
                messageDe: msg);
        }
    }
}
