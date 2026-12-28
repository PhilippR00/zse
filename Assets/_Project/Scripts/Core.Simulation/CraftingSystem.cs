using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public sealed class CraftingRecipeDefinition
    {
        public string RecipeId { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public BunkerStationType RequiredStation { get; }
        public int RequiredStationLevel { get; }
        public IReadOnlyList<ItemStack> Ingredients { get; }
        public string OutputItemId { get; }
        public int OutputQuantity { get; }

        public CraftingRecipeDefinition(
            string recipeId,
            string displayName,
            string description,
            BunkerStationType requiredStation,
            int requiredStationLevel,
            IReadOnlyList<ItemStack> ingredients,
            string outputItemId,
            int outputQuantity)
        {
            if (string.IsNullOrWhiteSpace(recipeId))
            {
                throw new ArgumentException("RecipeId must not be empty.", nameof(recipeId));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("DisplayName must not be empty.", nameof(displayName));
            }

            if (string.IsNullOrWhiteSpace(outputItemId))
            {
                throw new ArgumentException("OutputItemId must not be empty.", nameof(outputItemId));
            }

            if (outputQuantity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(outputQuantity), "OutputQuantity must be >= 1.");
            }

            RecipeId = recipeId.Trim();
            DisplayName = displayName.Trim();
            Description = description ?? string.Empty;
            RequiredStation = requiredStation;
            RequiredStationLevel = Math.Clamp(requiredStationLevel, 1, 3);
            Ingredients = ingredients ?? Array.Empty<ItemStack>();
            OutputItemId = outputItemId.Trim();
            OutputQuantity = outputQuantity;
        }
    }

    public enum CraftFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        RecipeNotFound = 2,
        StationLevelTooLow = 3,
        MissingIngredients = 4,
        InsufficientStashSpace = 5,
        UnknownOutputItem = 6
    }

    public sealed class CraftCheckResult
    {
        public bool CanCraft { get; }
        public CraftFailureReason FailureReason { get; }
        public string ReasonMessageDe { get; }

        public CraftCheckResult(bool canCraft, CraftFailureReason failureReason, string reasonMessageDe)
        {
            CanCraft = canCraft;
            FailureReason = failureReason;
            ReasonMessageDe = reasonMessageDe ?? string.Empty;
        }
    }

    public sealed class CraftExecutionResult
    {
        public bool Succeeded { get; }
        public CraftFailureReason FailureReason { get; }
        public string RecipeId { get; }
        public string OutputItemId { get; }
        public int OutputQuantity { get; }
        public string MessageDe { get; }

        public CraftExecutionResult(
            bool succeeded,
            CraftFailureReason failureReason,
            string recipeId,
            string outputItemId,
            int outputQuantity,
            string messageDe)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            RecipeId = recipeId ?? string.Empty;
            OutputItemId = outputItemId ?? string.Empty;
            OutputQuantity = Math.Max(0, outputQuantity);
            MessageDe = messageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Deterministic Crafting System coupled to Bunker stations (Workbench / Medbay)
    /// and the 2D Tetris StashGrid. Guarantees atomic ingredient consumption & grid space validation.
    /// Pure C#, zero UnityEngine dependencies.
    /// </summary>
    public static class CraftingSystem
    {
        public static CraftCheckResult EvaluateRecipe(
            PlayerProfileState profile,
            string recipeId,
            BunkerAndCraftingConfig bunkerConfig,
            ItemsAndLoadoutsConfig itemsConfig)
        {
            if (profile == null)
            {
                return new CraftCheckResult(false, CraftFailureReason.InvalidProfile, "Kein aktives Profil geladen.");
            }

            BunkerAndCraftingConfig bCfg = bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();

            CraftingRecipeDefinition recipe = bCfg.FindRecipe(recipeId);
            if (recipe == null)
            {
                return new CraftCheckResult(false, CraftFailureReason.RecipeNotFound, "Unbekanntes Crafting-Rezept.");
            }

            if (!iCfg.TryGetItem(recipe.OutputItemId, out ItemDefinition outputDef))
            {
                return new CraftCheckResult(false, CraftFailureReason.UnknownOutputItem, "Unbekannter Ziel-Gegenstand.");
            }

            int stationLevel = profile.GetBunkerStationLevel(recipe.RequiredStation);
            if (stationLevel < recipe.RequiredStationLevel)
            {
                string stationLabel = GetStationShortGermanName(recipe.RequiredStation);
                return new CraftCheckResult(
                    false,
                    CraftFailureReason.StationLevelTooLow,
                    string.Format(CultureInfo.InvariantCulture, "Benötigt {0} Stufe {1}.", stationLabel, recipe.RequiredStationLevel));
            }

            profile.ReconcileStashGridWithLegacyContainer();
            if (!BunkerProgressionService.HasAllMaterials(profile, recipe.Ingredients))
            {
                return new CraftCheckResult(false, CraftFailureReason.MissingIngredients, "Zutaten im Stash unvollständig.");
            }

            if (!CanFitOutputAfterRemovingIngredients(profile.StashGrid, recipe, iCfg))
            {
                return new CraftCheckResult(
                    false,
                    CraftFailureReason.InsufficientStashSpace,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Kein Platz im Stash-Raster ({0}×{1}) für {2}.",
                        outputDef.GridWidth,
                        outputDef.GridHeight,
                        outputDef.DisplayName));
            }

            return new CraftCheckResult(true, CraftFailureReason.None, "Herstellbar.");
        }

        public static CraftExecutionResult TryCraft(
            PlayerProfileState profile,
            string recipeId,
            BunkerAndCraftingConfig bunkerConfig,
            ItemsAndLoadoutsConfig itemsConfig)
        {
            BunkerAndCraftingConfig bCfg = bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = itemsConfig ?? ItemsAndLoadoutsConfig.Default();

            CraftingRecipeDefinition recipe = bCfg.FindRecipe(recipeId);
            CraftCheckResult check = EvaluateRecipe(profile, recipeId, bCfg, iCfg);
            if (!check.CanCraft || recipe == null)
            {
                return new CraftExecutionResult(
                    succeeded: false,
                    failureReason: check.FailureReason,
                    recipeId: recipeId,
                    outputItemId: recipe != null ? recipe.OutputItemId : string.Empty,
                    outputQuantity: 0,
                    messageDe: check.ReasonMessageDe);
            }

            // Atomic commit: consume ingredients first, then add output into Stash + StashGrid
            var removedIngredients = new List<ItemStack>(recipe.Ingredients.Count);
            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                ItemStack ing = recipe.Ingredients[i];
                if (!profile.TryRemoveFromStash(ing.ItemId, ing.Quantity))
                {
                    // Rollback any already-removed ingredients
                    for (int r = 0; r < removedIngredients.Count; r++)
                    {
                        profile.AddToStash(removedIngredients[r].ItemId, removedIngredients[r].Quantity);
                    }

                    return new CraftExecutionResult(false, CraftFailureReason.MissingIngredients,
                        recipe.RecipeId, recipe.OutputItemId, 0, "Zutaten konnten nicht verbraucht werden.");
                }

                removedIngredients.Add(ing);
            }

            if (!profile.TryAddToStashAtomic(recipe.OutputItemId, recipe.OutputQuantity))
            {
                // Rollback ingredients if output placement somehow failed
                for (int r = 0; r < removedIngredients.Count; r++)
                {
                    profile.AddToStash(removedIngredients[r].ItemId, removedIngredients[r].Quantity);
                }

                return new CraftExecutionResult(false, CraftFailureReason.InsufficientStashSpace,
                    recipe.RecipeId, recipe.OutputItemId, 0, "Kein Platz im Stash-Raster für das hergestellte Item.");
            }

            string outputName = iCfg.GetDisplayName(recipe.OutputItemId);
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Hergestellt: {0}× {1} (im Stash abgelegt).",
                recipe.OutputQuantity,
                outputName);

            return new CraftExecutionResult(
                succeeded: true,
                failureReason: CraftFailureReason.None,
                recipeId: recipe.RecipeId,
                outputItemId: recipe.OutputItemId,
                outputQuantity: recipe.OutputQuantity,
                messageDe: msg);
        }

        public static string GetStationShortGermanName(BunkerStationType stationType)
        {
            return stationType switch
            {
                BunkerStationType.Medbay => "Sanitätsstation",
                BunkerStationType.Garage => "Garage",
                _ => "Werkbank"
            };
        }

        private static bool CanFitOutputAfterRemovingIngredients(
            InventoryGrid sourceGrid,
            CraftingRecipeDefinition recipe,
            ItemsAndLoadoutsConfig itemsConfig)
        {
            if (sourceGrid == null)
            {
                return false;
            }

            if (sourceGrid.IsUnlimitedList)
            {
                return true;
            }

            var simulatedGrid = new InventoryGrid(sourceGrid.Width, sourceGrid.Height);
            simulatedGrid.ImportPlacements(sourceGrid.ExportPlacements(), null, itemsConfig);

            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                ItemStack ing = recipe.Ingredients[i];
                if (!simulatedGrid.TryRemoveByItemId(ing.ItemId, ing.Quantity))
                {
                    return false;
                }
            }

            return simulatedGrid.CanAutoAdd(recipe.OutputItemId, recipe.OutputQuantity, itemsConfig);
        }
    }
}
