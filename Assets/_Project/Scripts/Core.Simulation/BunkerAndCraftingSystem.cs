using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum BunkerStationType
    {
        Workbench = 0,
        Medbay = 1,
        Garage = 2
    }

    public enum BunkerUpgradePath
    {
        Auto = 0,
        ByPlayerLevel = 1,
        ByMaterialsAndCredits = 2
    }

    [Serializable]
    public sealed class BunkerStationTierData
    {
        public int targetLevel = 1;
        public int requiredPlayerLevel = 2;
        public int creditsCost = 250;
        public List<ItemStackData> requiredMaterials = new List<ItemStackData>();
        public string effectSummaryDe = "";
    }

    [Serializable]
    public sealed class BunkerStationDefinitionData
    {
        public string stationType = "Workbench";
        public string displayName = "";
        public int minLevel = 1;
        public int maxLevel = 3;
        public List<BunkerStationTierData> tiers = new List<BunkerStationTierData>();
    }

    [Serializable]
    public sealed class VehicleUnlockConfigData
    {
        public int requiredGarageLevel = 2;
        public int creditsCost = 1200;
        public List<ItemStackData> requiredMaterials = new List<ItemStackData>();
        public string displayName = "Zivilschutz-Geländewagen (SUV)";
        public string effectSummaryDe = "Hebt die Fahrzeug-Sperre für die äußeren Sektoren 04–06 dauerhaft auf (Fahrten benötigen je 1× Benzinkanister).";
    }

    [Serializable]
    public sealed class CraftingRecipeData
    {
        public string recipeId = "";
        public string displayName = "";
        public string description = "";
        public string requiredStation = "Workbench";
        public int requiredStationLevel = 1;
        public string outputItemId = "";
        public int outputQuantity = 1;
        public List<ItemStackData> ingredients = new List<ItemStackData>();
    }

    [Serializable]
    public sealed class BunkerAndCraftingConfigData
    {
        public int xpPerPlayerLevel = 650;
        public int medbayLevel1TreatmentCostCredits = 200;
        public int medbayLevel2TreatmentCostCredits = 140;
        public int medbayLevel3TreatmentCostCredits = 90;
        public List<BunkerStationDefinitionData> stations = new List<BunkerStationDefinitionData>();
        public VehicleUnlockConfigData vehicleUnlock = new VehicleUnlockConfigData();
        public List<CraftingRecipeData> recipes = new List<CraftingRecipeData>();
    }

    public sealed class BunkerStationTier
    {
        public int TargetLevel { get; }
        public int RequiredPlayerLevel { get; }
        public int CreditsCost { get; }
        public IReadOnlyList<ItemStack> RequiredMaterials { get; }
        public string EffectSummaryDe { get; }

        public BunkerStationTier(
            int targetLevel,
            int requiredPlayerLevel,
            int creditsCost,
            IReadOnlyList<ItemStack> requiredMaterials,
            string effectSummaryDe)
        {
            TargetLevel = Math.Clamp(targetLevel, 1, 3);
            RequiredPlayerLevel = Math.Max(1, requiredPlayerLevel);
            CreditsCost = Math.Max(0, creditsCost);
            RequiredMaterials = requiredMaterials ?? Array.Empty<ItemStack>();
            EffectSummaryDe = effectSummaryDe ?? string.Empty;
        }
    }

    public sealed class BunkerStationDefinition
    {
        public BunkerStationType StationType { get; }
        public string DisplayName { get; }
        public int MinLevel { get; }
        public int MaxLevel { get; }
        public IReadOnlyList<BunkerStationTier> Tiers { get; }

        public BunkerStationDefinition(
            BunkerStationType stationType,
            string displayName,
            int minLevel,
            int maxLevel,
            IReadOnlyList<BunkerStationTier> tiers)
        {
            StationType = stationType;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? stationType.ToString() : displayName.Trim();
            MinLevel = Math.Clamp(minLevel, 0, 3);
            MaxLevel = Math.Clamp(maxLevel, MinLevel, 3);
            Tiers = tiers ?? Array.Empty<BunkerStationTier>();
        }

        public BunkerStationTier GetTierForTargetLevel(int targetLevel)
        {
            for (int i = 0; i < Tiers.Count; i++)
            {
                if (Tiers[i].TargetLevel == targetLevel)
                {
                    return Tiers[i];
                }
            }

            return null;
        }
    }

    public sealed class VehicleUnlockConfig
    {
        public int RequiredGarageLevel { get; }
        public int CreditsCost { get; }
        public IReadOnlyList<ItemStack> RequiredMaterials { get; }
        public string DisplayName { get; }
        public string EffectSummaryDe { get; }

        public VehicleUnlockConfig(
            int requiredGarageLevel,
            int creditsCost,
            IReadOnlyList<ItemStack> requiredMaterials,
            string displayName,
            string effectSummaryDe)
        {
            RequiredGarageLevel = Math.Clamp(requiredGarageLevel, 1, 3);
            CreditsCost = Math.Max(0, creditsCost);
            RequiredMaterials = requiredMaterials ?? Array.Empty<ItemStack>();
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Einsatzfahrzeug" : displayName.Trim();
            EffectSummaryDe = effectSummaryDe ?? string.Empty;
        }
    }

    public sealed class BunkerAndCraftingConfig
    {
        private readonly Dictionary<BunkerStationType, BunkerStationDefinition> _stationsByType;

        public int XpPerPlayerLevel { get; }
        public int MedbayLevel1TreatmentCostCredits { get; }
        public int MedbayLevel2TreatmentCostCredits { get; }
        public int MedbayLevel3TreatmentCostCredits { get; }
        public IReadOnlyList<BunkerStationDefinition> Stations { get; }
        public VehicleUnlockConfig VehicleUnlock { get; }
        public IReadOnlyList<CraftingRecipeDefinition> Recipes { get; }

        public BunkerAndCraftingConfig(
            int xpPerPlayerLevel,
            int medbayLevel1TreatmentCostCredits,
            int medbayLevel2TreatmentCostCredits,
            int medbayLevel3TreatmentCostCredits,
            IReadOnlyList<BunkerStationDefinition> stations,
            VehicleUnlockConfig vehicleUnlock,
            IReadOnlyList<CraftingRecipeDefinition> recipes)
        {
            XpPerPlayerLevel = Math.Max(100, xpPerPlayerLevel);
            MedbayLevel1TreatmentCostCredits = Math.Max(0, medbayLevel1TreatmentCostCredits);
            MedbayLevel2TreatmentCostCredits = Math.Max(0, medbayLevel2TreatmentCostCredits);
            MedbayLevel3TreatmentCostCredits = Math.Max(0, medbayLevel3TreatmentCostCredits);

            _stationsByType = new Dictionary<BunkerStationType, BunkerStationDefinition>();
            var stList = new List<BunkerStationDefinition>();
            if (stations != null)
            {
                for (int i = 0; i < stations.Count; i++)
                {
                    if (stations[i] == null) continue;
                    _stationsByType[stations[i].StationType] = stations[i];
                    stList.Add(stations[i]);
                }
            }

            Stations = stList;
            VehicleUnlock = vehicleUnlock ?? throw new ArgumentNullException(nameof(vehicleUnlock));
            Recipes = recipes ?? Array.Empty<CraftingRecipeDefinition>();
        }

        public int ComputePlayerLevel(int xp, PlayerLevelCurve levelCurve = null)
        {
            return (levelCurve ?? PlayerLevelCurve.Default).ComputeLevel(xp);
        }

        public int GetHubTreatmentCostCredits(int medbayLevel, int fallbackBaseCost = 200, PlayerProgressionModifiers progressionModifiers = null)
        {
            int baseCost;
            if (medbayLevel >= 3) baseCost = MedbayLevel3TreatmentCostCredits;
            else if (medbayLevel == 2) baseCost = MedbayLevel2TreatmentCostCredits;
            else baseCost = MedbayLevel1TreatmentCostCredits > 0 ? MedbayLevel1TreatmentCostCredits : Math.Max(0, fallbackBaseCost);

            return progressionModifiers != null
                ? progressionModifiers.ApplyHubTreatmentDiscount(baseCost)
                : baseCost;
        }

        public BunkerStationDefinition GetStation(BunkerStationType stationType)
        {
            return _stationsByType.TryGetValue(stationType, out BunkerStationDefinition def) ? def : null;
        }

        public CraftingRecipeDefinition FindRecipe(string recipeId)
        {
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                return null;
            }

            string trimmed = recipeId.Trim();
            for (int i = 0; i < Recipes.Count; i++)
            {
                if (string.Equals(Recipes[i].RecipeId, trimmed, StringComparison.Ordinal))
                {
                    return Recipes[i];
                }
            }

            return null;
        }

        public static BunkerAndCraftingConfig FromData(BunkerAndCraftingConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var stations = new List<BunkerStationDefinition>();
            if (data.stations != null)
            {
                for (int i = 0; i < data.stations.Count; i++)
                {
                    BunkerStationDefinitionData raw = data.stations[i];
                    if (raw == null) continue;
                    if (!Enum.TryParse(raw.stationType, ignoreCase: true, out BunkerStationType stationType))
                    {
                        throw new ArgumentException($"Unknown BunkerStationType '{raw.stationType}'.");
                    }

                    var tiers = new List<BunkerStationTier>();
                    if (raw.tiers != null)
                    {
                        for (int t = 0; t < raw.tiers.Count; t++)
                        {
                            BunkerStationTierData rawTier = raw.tiers[t];
                            if (rawTier == null) continue;
                            tiers.Add(new BunkerStationTier(
                                rawTier.targetLevel,
                                rawTier.requiredPlayerLevel,
                                rawTier.creditsCost,
                                ConvertStacks(rawTier.requiredMaterials),
                                rawTier.effectSummaryDe));
                        }
                    }

                    stations.Add(new BunkerStationDefinition(
                        stationType,
                        raw.displayName,
                        raw.minLevel,
                        raw.maxLevel,
                        tiers));
                }
            }

            VehicleUnlockConfigData rawVeh = data.vehicleUnlock ?? new VehicleUnlockConfigData();
            var vehicleCfg = new VehicleUnlockConfig(
                rawVeh.requiredGarageLevel,
                rawVeh.creditsCost,
                ConvertStacks(rawVeh.requiredMaterials),
                rawVeh.displayName,
                rawVeh.effectSummaryDe);

            var recipes = new List<CraftingRecipeDefinition>();
            if (data.recipes != null)
            {
                var seenIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < data.recipes.Count; i++)
                {
                    CraftingRecipeData rawR = data.recipes[i];
                    if (rawR == null) continue;
                    if (!Enum.TryParse(rawR.requiredStation, ignoreCase: true, out BunkerStationType reqStation))
                    {
                        throw new ArgumentException($"Unknown crafting station '{rawR.requiredStation}' on recipe '{rawR.recipeId}'.");
                    }

                    var recipe = new CraftingRecipeDefinition(
                        rawR.recipeId,
                        rawR.displayName,
                        rawR.description,
                        reqStation,
                        rawR.requiredStationLevel,
                        ConvertStacks(rawR.ingredients),
                        rawR.outputItemId,
                        rawR.outputQuantity);

                    if (!seenIds.Add(recipe.RecipeId))
                    {
                        throw new ArgumentException($"Duplicate crafting recipeId '{recipe.RecipeId}'.");
                    }

                    recipes.Add(recipe);
                }
            }

            return new BunkerAndCraftingConfig(
                data.xpPerPlayerLevel > 0 ? data.xpPerPlayerLevel : 650,
                data.medbayLevel1TreatmentCostCredits,
                data.medbayLevel2TreatmentCostCredits,
                data.medbayLevel3TreatmentCostCredits,
                stations,
                vehicleCfg,
                recipes);
        }

        private static List<ItemStack> ConvertStacks(List<ItemStackData> rawList)
        {
            var result = new List<ItemStack>();
            if (rawList != null)
            {
                for (int i = 0; i < rawList.Count; i++)
                {
                    ItemStackData s = rawList[i];
                    if (s != null && !string.IsNullOrWhiteSpace(s.itemId) && s.quantity > 0)
                    {
                        result.Add(new ItemStack(s.itemId, s.quantity));
                    }
                }
            }

            return result;
        }

        public static BunkerAndCraftingConfig Default()
        {
            var data = new BunkerAndCraftingConfigData
            {
                xpPerPlayerLevel = 650,
                medbayLevel1TreatmentCostCredits = 200,
                medbayLevel2TreatmentCostCredits = 140,
                medbayLevel3TreatmentCostCredits = 90,
                stations = new List<BunkerStationDefinitionData>
                {
                    new BunkerStationDefinitionData
                    {
                        stationType = "Workbench",
                        displayName = "Werkbank",
                        minLevel = 1,
                        maxLevel = 3,
                        tiers = new List<BunkerStationTierData>
                        {
                            new BunkerStationTierData
                            {
                                targetLevel = 2,
                                requiredPlayerLevel = 2,
                                creditsCost = 250,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                                },
                                effectSummaryDe = "Schaltet 9mm-Großpackung (×24), 5.56-/7.62-Munition & Waffen-Mods frei."
                            },
                            new BunkerStationTierData
                            {
                                targetLevel = 3,
                                requiredPlayerLevel = 3,
                                creditsCost = 480,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                                },
                                effectSummaryDe = "Schaltet 9mm-Dienstpistole, KFZ-Reparatursatz, Profi-Munition & Zielfernrohr frei."
                            }
                        }
                    },
                    new BunkerStationDefinitionData
                    {
                        stationType = "Medbay",
                        displayName = "Sanitätsstation & Schleuse",
                        minLevel = 1,
                        maxLevel = 3,
                        tiers = new List<BunkerStationTierData>
                        {
                            new BunkerStationTierData
                            {
                                targetLevel = 2,
                                requiredPlayerLevel = 2,
                                creditsCost = 260,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_med_supplies", quantity = 2 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                                },
                                effectSummaryDe = "Behandlungskosten sinken auf 140 CR · schaltet Medkit-Crafting frei."
                            },
                            new BunkerStationTierData
                            {
                                targetLevel = 3,
                                requiredPlayerLevel = 3,
                                creditsCost = 450,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_med_supplies", quantity = 3 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                                },
                                effectSummaryDe = "Behandlungskosten sinken auf 90 CR · schaltet Gegenmittel-Synthese frei."
                            }
                        }
                    },
                    new BunkerStationDefinitionData
                    {
                        stationType = "Garage",
                        displayName = "Garage & Fuhrpark",
                        minLevel = 0,
                        maxLevel = 3,
                        tiers = new List<BunkerStationTierData>
                        {
                            new BunkerStationTierData
                            {
                                targetLevel = 1,
                                requiredPlayerLevel = 2,
                                creditsCost = 220,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                                },
                                effectSummaryDe = "Öffnet die Werkstatt-Bucht · Basis für den weiteren Garagen-Ausbau."
                            },
                            new BunkerStationTierData
                            {
                                targetLevel = 2,
                                requiredPlayerLevel = 3,
                                creditsCost = 420,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                                    new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                                },
                                effectSummaryDe = "Verstärkte Hebebühne · Schaltet die Einsatzfahrzeug-Montage frei."
                            },
                            new BunkerStationTierData
                            {
                                targetLevel = 3,
                                requiredPlayerLevel = 4,
                                creditsCost = 700,
                                requiredMaterials = new List<ItemStackData>
                                {
                                    new ItemStackData { itemId = "loot_scrap_metal", quantity = 4 },
                                    new ItemStackData { itemId = "loot_electronics", quantity = 2 },
                                    new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                                },
                                effectSummaryDe = "Voll ausgerüsteter Fuhrpark für tiefe Sperrzonen-Expeditionen."
                            }
                        }
                    }
                },
                vehicleUnlock = new VehicleUnlockConfigData
                {
                    requiredGarageLevel = 2,
                    creditsCost = 1200,
                    requiredMaterials = new List<ItemStackData>
                    {
                        new ItemStackData { itemId = "loot_vehicle_parts", quantity = 6 },
                        new ItemStackData { itemId = "loot_scrap_metal", quantity = 8 },
                        new ItemStackData { itemId = "loot_electronics", quantity = 4 },
                        new ItemStackData { itemId = "loot_fuel_canister", quantity = 1 }
                    },
                    displayName = "Zivilschutz-Geländewagen (SUV)",
                    effectSummaryDe = "Hebt die Fahrzeug-Sperre für die äußeren Sektoren 04–06 dauerhaft auf (Fahrten benötigen je 1× Benzinkanister)."
                },
                recipes = new List<CraftingRecipeData>
                {
                    new CraftingRecipeData
                    {
                        recipeId = "craft_bandage",
                        displayName = "Sterile Feldverbände (×2)",
                        description = "Verarbeitet Medizin-Chemikalien zu zwei sterilen Mullbinden gegen Blutungen.",
                        requiredStation = "Medbay",
                        requiredStationLevel = 1,
                        outputItemId = "med_bandage",
                        outputQuantity = 2,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_med_supplies", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_9mm_small",
                        displayName = "9mm Handladung (×12)",
                        description = "Presst aus Metallschrott zwölf frische 9×19mm-Patronen an der Werkbank.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 1,
                        outputItemId = "ammo_9mm",
                        outputQuantity = 12,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_medkit",
                        displayName = "Erste-Hilfe-Medkit (×1)",
                        description = "Kompaktes Feld-Medkit (+45 HP im Raid) aus Verbänden und Wirkstoffen.",
                        requiredStation = "Medbay",
                        requiredStationLevel = 2,
                        outputItemId = "loot_med_kit",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "med_bandage", quantity = 2 },
                            new ItemStackData { itemId = "loot_med_supplies", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_9mm_bulk",
                        displayName = "9mm Munitionspaket (×24)",
                        description = "Effiziente Großladung für längere Einsätze in der Altstadt und tieferen Sektoren.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "ammo_9mm",
                        outputQuantity = 24,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_vehicle_parts",
                        displayName = "KFZ-Reparatursatz / Fahrzeugteile (×1)",
                        description = "Montiert aus Schrott und Elektronik eine vollwertige Fahrzeug-Baugruppe für die Garage.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "loot_vehicle_parts",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 5 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_antidote",
                        displayName = "Gegenmittel-Synthese (×1)",
                        description = "Stellt in der ausgebauten Sanitätsstation eine versiegelte Antivirus-Ampulle her.",
                        requiredStation = "Medbay",
                        requiredStationLevel = 3,
                        outputItemId = "med_antidote",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_med_supplies", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 },
                            new ItemStackData { itemId = "loot_water_bottle", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_pistol_9mm",
                        displayName = "9mm Dienstpistole (×1)",
                        description = "Instandgesetzte 9mm-Seitenwaffe aus Präzisionsschrott und Ersatzteilen.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "gun_pistol_9mm",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_combat_knife",
                        displayName = "Kampfmesser (×1)",
                        description = "Geschliffene Zivilschutz-Klinge für schnelle, extrem leise Nahkampfangriffe.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 1,
                        outputItemId = "melee_combat_knife",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_machete",
                        displayName = "Machete (×1)",
                        description = "Geschliffene Stahlklinge für verlässliche Nahkampf-Treffer.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 1,
                        outputItemId = "melee_machete",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_pipe_wrench",
                        displayName = "Schwere Rohrzange (×1)",
                        description = "Instandgesetztes Schwerwerkzeug mit hoher Schlagwucht auf kurze Distanz.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 1,
                        outputItemId = "melee_pipe_wrench",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_12g",
                        displayName = "12G Schrotpatronen (×8)",
                        description = "Acht handgeladene Kaliber-12-Schrotpatronen für die Vorderschaft-Schrotflinte.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 1,
                        outputItemId = "ammo_12g",
                        outputQuantity = 8,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_556",
                        displayName = "5.56mm NATO-Munition (×12)",
                        description = "Zwölf präzisionsgeladene 5.56×45mm-Patronen für den Einsatzkarabiner.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "ammo_556",
                        outputQuantity = 12,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_tactical_light",
                        displayName = "Taktisches Waffenlicht [LGT] (×1)",
                        description = "Rüstet den [F]-Scheinwerfer auf fokussierte Langstrecken-Optik mit halbiertem Akkuverbrauch.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_tactical_light",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 1 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_extended_mag",
                        displayName = "Erweitertes Magazin [MAG] (×1)",
                        description = "Vergrößert die Magazinkapazität unterstützter Schusswaffen deutlich.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_extended_mag",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_sledgehammer",
                        displayName = "Vorschlaghammer (×1)",
                        description = "Schwerer Zweihand-Hammer für verheerende Doppeltreffer.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "melee_sledgehammer",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 4 },
                            new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_suppressor",
                        displayName = "Schalldämpfer [SD] (×1)",
                        description = "Reduziert Schusslärm um über 60% sowie Mündungsfeuer (nicht für 12G Schrotflinte).",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "mod_suppressor",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_smg_9mm",
                        displayName = "9mm Maschinenpistole (×1)",
                        description = "Fertigt eine umschaltbare 9mm-MP (Einzel / 3er-Salve / Vollauto) für schnellen Häuserkampf.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "gun_smg_9mm",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 4 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 },
                            new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_762",
                        displayName = "7.62×39mm Munition (×10)",
                        description = "Zehn präzisionsgeladene 7.62×39mm-Patronen für das SKS-DMR.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "ammo_762",
                        outputQuantity = 10,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_muzzle_brake",
                        displayName = "Kompensator [MB] (×1)",
                        description = "Reduziert Rückstoß und Dauerfeuer-Streuung deutlich, macht den Schuss aber hörbar lauter.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_muzzle_brake",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_quick_mag",
                        displayName = "Schnellwechsel-Magazin [QM] (×1)",
                        description = "Griffiges Wechselmagazin für merklich kürzere Nachladezeiten.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_quick_mag",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_vertical_grip",
                        displayName = "Vertikaler Frontgriff [VG] (×1)",
                        description = "Ergonomischer Unterlaufgriff gegen Rückstoß, Hüftstreuung und Bloom.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_vertical_grip",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_bipod",
                        displayName = "Klapp-Zweibein [BP] (×1)",
                        description = "Stabiles Zweibein — reduziert Rückstoß, Streuung und Bloom im Hocken stark.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_bipod",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                            new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_tactical_stock",
                        displayName = "Taktischer Schaft [STK] (×1)",
                        description = "Verbessert ADS-Tempo, Rückstoß und reduziert Arm-Ausdauerverbrauch beim Feuern.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 2,
                        outputItemId = "mod_tactical_stock",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_ammo_308",
                        displayName = ".308 Win Match-Munition (×10)",
                        description = "Zehn hochpräzise .308-Matchpatronen für das AWP-Scharfschützengewehr.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "ammo_308",
                        outputQuantity = 10,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 3 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 1 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_mod_scope_3x",
                        displayName = "3× Taktik-Zielfernrohr [3×] (×1)",
                        description = "Präzisionsoptik für mittlere bis weite Distanzen mit starker ADS-Streuungsreduktion.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "mod_scope_3x",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 2 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 3 }
                        }
                    },
                    new CraftingRecipeData
                    {
                        recipeId = "craft_dmr_sks",
                        displayName = "7.62 SKS (×1)",
                        description = "Fertigt ein halbautomatisches 7.62×39mm-Präzisionsgewehr (DMR) für weite Feuergefechte.",
                        requiredStation = "Workbench",
                        requiredStationLevel = 3,
                        outputItemId = "gun_dmr_sks",
                        outputQuantity = 1,
                        ingredients = new List<ItemStackData>
                        {
                            new ItemStackData { itemId = "loot_scrap_metal", quantity = 5 },
                            new ItemStackData { itemId = "loot_electronics", quantity = 2 },
                            new ItemStackData { itemId = "loot_vehicle_parts", quantity = 1 }
                        }
                    }
                }
            };

            return FromData(data);
        }
    }

    public sealed class BunkerUpgradeEvaluation
    {
        public BunkerStationType StationType { get; }
        public int CurrentLevel { get; }
        public int MaxLevel { get; }
        public bool IsMaxLevel => CurrentLevel >= MaxLevel;
        public BunkerStationTier NextTier { get; }
        public int PlayerLevel { get; }
        public int EffectiveCreditsCost { get; }
        public bool MeetsLevelRequirement { get; }
        public bool MeetsMaterialAndCreditsRequirement { get; }
        public bool CanUpgrade => !IsMaxLevel && NextTier != null && (MeetsLevelRequirement || MeetsMaterialAndCreditsRequirement);
        public string StatusMessageDe { get; }

        public BunkerUpgradeEvaluation(
            BunkerStationType stationType,
            int currentLevel,
            int maxLevel,
            BunkerStationTier nextTier,
            int playerLevel,
            bool meetsLevelRequirement,
            bool meetsMaterialAndCreditsRequirement,
            string statusMessageDe,
            int effectiveCreditsCost = -1)
        {
            StationType = stationType;
            CurrentLevel = currentLevel;
            MaxLevel = maxLevel;
            NextTier = nextTier;
            PlayerLevel = playerLevel;
            EffectiveCreditsCost = effectiveCreditsCost >= 0
                ? effectiveCreditsCost
                : (nextTier != null ? nextTier.CreditsCost : 0);
            MeetsLevelRequirement = meetsLevelRequirement;
            MeetsMaterialAndCreditsRequirement = meetsMaterialAndCreditsRequirement;
            StatusMessageDe = statusMessageDe ?? string.Empty;
        }
    }

    public sealed class BunkerActionResult
    {
        public bool Succeeded { get; }
        public string MessageDe { get; }
        public bool UsedLevelPath { get; }
        public int NewStationLevel { get; }

        public BunkerActionResult(bool succeeded, string messageDe, bool usedLevelPath = false, int newStationLevel = 0)
        {
            Succeeded = succeeded;
            MessageDe = messageDe ?? string.Empty;
            UsedLevelPath = usedLevelPath;
            NewStationLevel = newStationLevel;
        }
    }

    public sealed class VehicleUnlockEvaluation
    {
        public bool AlreadyUnlocked { get; }
        public bool MeetsGarageLevel { get; }
        public bool MeetsCredits { get; }
        public bool MeetsMaterials { get; }
        public int EffectiveCreditsCost { get; }
        public bool CanUnlock => !AlreadyUnlocked && MeetsGarageLevel && MeetsCredits && MeetsMaterials;
        public string StatusMessageDe { get; }

        public VehicleUnlockEvaluation(
            bool alreadyUnlocked,
            bool meetsGarageLevel,
            bool meetsCredits,
            bool meetsMaterials,
            string statusMessageDe,
            int effectiveCreditsCost = 0)
        {
            AlreadyUnlocked = alreadyUnlocked;
            MeetsGarageLevel = meetsGarageLevel;
            MeetsCredits = meetsCredits;
            MeetsMaterials = meetsMaterials;
            EffectiveCreditsCost = Math.Max(0, effectiveCreditsCost);
            StatusMessageDe = statusMessageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure deterministic Bunker station upgrade (Workbench, Medbay, Garage 0/1..3)
    /// and Vehicle unlock service. Zero UnityEngine dependencies.
    /// </summary>
    public static class BunkerProgressionService
    {
        public static BunkerUpgradeEvaluation EvaluateStationUpgrade(
            PlayerProfileState profile,
            BunkerStationType stationType,
            BunkerAndCraftingConfig config,
            PlayerProgressionModifiers progressionModifiers = null,
            PlayerLevelCurve levelCurve = null)
        {
            BunkerAndCraftingConfig cfg = config ?? BunkerAndCraftingConfig.Default();
            BunkerStationDefinition def = cfg.GetStation(stationType);
            int currentLevel = profile != null ? profile.GetBunkerStationLevel(stationType) : 0;
            int maxLevel = def != null ? def.MaxLevel : 3;
            int playerLevel = profile != null ? (levelCurve ?? PlayerLevelCurve.Default).ComputeLevel(profile.Xp) : 1;

            if (def == null || currentLevel >= maxLevel)
            {
                return new BunkerUpgradeEvaluation(
                    stationType, currentLevel, maxLevel, null, playerLevel, false, false,
                    "Maximale Ausbaustufe (Stufe 3) erreicht.", 0);
            }

            BunkerStationTier nextTier = def.GetTierForTargetLevel(currentLevel + 1);
            if (nextTier == null)
            {
                return new BunkerUpgradeEvaluation(
                    stationType, currentLevel, maxLevel, null, playerLevel, false, false,
                    "Keine weitere Ausbaustufe definiert.", 0);
            }

            int effectiveCost = progressionModifiers != null
                ? progressionModifiers.ApplyBunkerAndVehicleCostDiscount(nextTier.CreditsCost)
                : nextTier.CreditsCost;

            bool meetsLevel = playerLevel >= nextTier.RequiredPlayerLevel;
            bool meetsCredits = profile != null && profile.Credits >= effectiveCost;
            bool meetsMats = profile != null && HasAllMaterials(profile, nextTier.RequiredMaterials);
            bool meetsMatAndCredits = meetsCredits && meetsMats;

            string status;
            if (meetsLevel)
            {
                status = string.Format(
                    CultureInfo.InvariantCulture,
                    "Freischaltbar über Spieler-Stufe {0} (kostenfrei)!",
                    nextTier.RequiredPlayerLevel);
            }
            else if (meetsMatAndCredits)
            {
                status = string.Format(
                    CultureInfo.InvariantCulture,
                    "Freischaltbar über Material + {0} CR!",
                    effectiveCost);
            }
            else
            {
                status = string.Format(
                    CultureInfo.InvariantCulture,
                    "Benötigt Stufe {0} ODER Material + {1} CR.",
                    nextTier.RequiredPlayerLevel,
                    effectiveCost);
            }

            return new BunkerUpgradeEvaluation(
                stationType,
                currentLevel,
                maxLevel,
                nextTier,
                playerLevel,
                meetsLevel,
                meetsMatAndCredits,
                status,
                effectiveCost);
        }

        public static BunkerActionResult TryUpgradeStation(
            PlayerProfileState profile,
            BunkerStationType stationType,
            BunkerAndCraftingConfig config,
            BunkerUpgradePath preferredPath = BunkerUpgradePath.Auto,
            PlayerProgressionModifiers progressionModifiers = null,
            PlayerLevelCurve levelCurve = null)
        {
            if (profile == null)
            {
                return new BunkerActionResult(false, "Kein aktives Profil geladen.");
            }

            BunkerAndCraftingConfig cfg = config ?? BunkerAndCraftingConfig.Default();
            BunkerStationDefinition def = cfg.GetStation(stationType);
            BunkerUpgradeEvaluation eval = EvaluateStationUpgrade(profile, stationType, cfg, progressionModifiers, levelCurve);

            if (eval.IsMaxLevel || eval.NextTier == null)
            {
                return new BunkerActionResult(false, "Station ist bereits auf maximaler Stufe.", false, eval.CurrentLevel);
            }

            bool useLevelPath;
            if (preferredPath == BunkerUpgradePath.ByPlayerLevel)
            {
                if (!eval.MeetsLevelRequirement)
                {
                    return new BunkerActionResult(
                        false,
                        string.Format(CultureInfo.InvariantCulture, "Spieler-Stufe {0} noch nicht erreicht (aktuell St. {1}).",
                            eval.NextTier.RequiredPlayerLevel, eval.PlayerLevel),
                        false,
                        eval.CurrentLevel);
                }

                useLevelPath = true;
            }
            else if (preferredPath == BunkerUpgradePath.ByMaterialsAndCredits)
            {
                if (!eval.MeetsMaterialAndCreditsRequirement)
                {
                    return new BunkerActionResult(false, "Material oder Credits für den Ausbau fehlen.", false, eval.CurrentLevel);
                }

                useLevelPath = false;
            }
            else
            {
                if (eval.MeetsLevelRequirement)
                {
                    useLevelPath = true;
                }
                else if (eval.MeetsMaterialAndCreditsRequirement)
                {
                    useLevelPath = false;
                }
                else
                {
                    return new BunkerActionResult(false, eval.StatusMessageDe, false, eval.CurrentLevel);
                }
            }

            if (!useLevelPath)
            {
                profile.ReconcileStashGridWithLegacyContainer();
                if (!HasAllMaterials(profile, eval.NextTier.RequiredMaterials) || profile.Credits < eval.EffectiveCreditsCost)
                {
                    return new BunkerActionResult(false, "Material oder Credits fehlen.", false, eval.CurrentLevel);
                }

                // Atomic commit of materials + credits
                if (!profile.TrySpendCredits(eval.EffectiveCreditsCost))
                {
                    return new BunkerActionResult(false, "Nicht genug Credits.", false, eval.CurrentLevel);
                }

                for (int i = 0; i < eval.NextTier.RequiredMaterials.Count; i++)
                {
                    ItemStack req = eval.NextTier.RequiredMaterials[i];
                    profile.TryRemoveFromStash(req.ItemId, req.Quantity);
                }
            }

            int newLevel = eval.NextTier.TargetLevel;
            profile.SetBunkerStationLevel(stationType, newLevel);

            string stationName = def != null ? def.DisplayName : stationType.ToString();
            string msg = useLevelPath
                ? string.Format(CultureInfo.InvariantCulture, "{0} auf Stufe {1} ausgebaut (Stufen-Freischaltung).", stationName, newLevel)
                : string.Format(CultureInfo.InvariantCulture, "{0} auf Stufe {1} ausgebaut (-{2} CR & Material).", stationName, newLevel, eval.EffectiveCreditsCost);

            return new BunkerActionResult(true, msg, useLevelPath, newLevel);
        }

        public static VehicleUnlockEvaluation EvaluateVehicleUnlock(
            PlayerProfileState profile,
            BunkerAndCraftingConfig config,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            BunkerAndCraftingConfig cfg = config ?? BunkerAndCraftingConfig.Default();
            VehicleUnlockConfig veh = cfg.VehicleUnlock;
            int effectiveCost = progressionModifiers != null
                ? progressionModifiers.ApplyBunkerAndVehicleCostDiscount(veh.CreditsCost)
                : veh.CreditsCost;

            if (profile == null)
            {
                return new VehicleUnlockEvaluation(false, false, false, false, "Kein aktives Profil geladen.", effectiveCost);
            }

            if (profile.VehicleUnlocked)
            {
                return new VehicleUnlockEvaluation(true, true, true, true, "Einsatzfahrzeug aktiv · Sektoren 04–06 freigeschaltet.", effectiveCost);
            }

            bool meetsGarage = profile.BunkerGarageLevel >= veh.RequiredGarageLevel;
            bool meetsCredits = profile.Credits >= effectiveCost;
            bool meetsMats = HasAllMaterials(profile, veh.RequiredMaterials);

            if (!meetsGarage)
            {
                return new VehicleUnlockEvaluation(
                    false, false, meetsCredits, meetsMats,
                    string.Format(CultureInfo.InvariantCulture, "Zuerst Garage auf Stufe {0} ausbauen.", veh.RequiredGarageLevel),
                    effectiveCost);
            }

            if (!meetsMats || !meetsCredits)
            {
                return new VehicleUnlockEvaluation(
                    false, true, meetsCredits, meetsMats,
                    BuildMissingVehicleRequirementsMessage(profile, veh, effectiveCost),
                    effectiveCost);
            }

            return new VehicleUnlockEvaluation(
                false, true, true, true,
                "Alle Teile vorhanden · Einsatzfahrzeug bereit zur Freischaltung!",
                effectiveCost);
        }

        public static BunkerActionResult TryUnlockVehicle(
            PlayerProfileState profile,
            BunkerAndCraftingConfig config,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            if (profile == null)
            {
                return new BunkerActionResult(false, "Kein aktives Profil geladen.");
            }

            BunkerAndCraftingConfig cfg = config ?? BunkerAndCraftingConfig.Default();
            VehicleUnlockEvaluation eval = EvaluateVehicleUnlock(profile, cfg, progressionModifiers);
            if (eval.AlreadyUnlocked)
            {
                return new BunkerActionResult(false, "Einsatzfahrzeug ist bereits freigeschaltet.");
            }

            if (!eval.CanUnlock)
            {
                return new BunkerActionResult(false, eval.StatusMessageDe);
            }

            VehicleUnlockConfig veh = cfg.VehicleUnlock;
            profile.ReconcileStashGridWithLegacyContainer();
            if (!HasAllMaterials(profile, veh.RequiredMaterials) || !profile.TrySpendCredits(eval.EffectiveCreditsCost))
            {
                return new BunkerActionResult(false, "Voraussetzungen für Fahrzeug-Freischaltung nicht erfüllt.");
            }

            for (int i = 0; i < veh.RequiredMaterials.Count; i++)
            {
                ItemStack req = veh.RequiredMaterials[i];
                profile.TryRemoveFromStash(req.ItemId, req.Quantity);
            }

            profile.SetVehicleUnlocked(true);
            return new BunkerActionResult(
                true,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} freigeschaltet! Äußere Sperrzonen (Sektoren 04–06) jetzt zugänglich.",
                    veh.DisplayName));
        }

        private static string BuildMissingVehicleRequirementsMessage(
            PlayerProfileState profile,
            VehicleUnlockConfig veh,
            int effectiveCost)
        {
            var missing = new List<string>();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            if (veh.RequiredMaterials != null)
            {
                for (int i = 0; i < veh.RequiredMaterials.Count; i++)
                {
                    ItemStack req = veh.RequiredMaterials[i];
                    int have = profile != null ? profile.Stash.GetCount(req.ItemId) : 0;
                    if (have < req.Quantity)
                    {
                        string displayName = itemsCfg.GetDisplayName(req.ItemId);
                        missing.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}× {1} ({2}/{0})",
                            req.Quantity,
                            displayName,
                            have));
                    }
                }
            }

            int haveCredits = profile != null ? profile.Credits : 0;
            if (haveCredits < effectiveCost)
            {
                missing.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} CR ({1}/{0})",
                    effectiveCost,
                    haveCredits));
            }

            if (missing.Count == 0)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Erforderliche Materialien und {0} CR prüfen.",
                    effectiveCost);
            }

            return "Fehlt: " + string.Join(", ", missing) + ".";
        }

        internal static bool HasAllMaterials(PlayerProfileState profile, IReadOnlyList<ItemStack> required)
        {
            if (profile == null) return false;
            if (required == null || required.Count == 0) return true;

            for (int i = 0; i < required.Count; i++)
            {
                ItemStack stack = required[i];
                if (profile.Stash.GetCount(stack.ItemId) < stack.Quantity)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
