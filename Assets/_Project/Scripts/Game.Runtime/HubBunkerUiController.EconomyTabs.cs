using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed partial class HubBunkerUiController
    {
        private void RenderTradersView()
        {
            TraderCatalogConfig tCfg = _traderCatalog ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            int credits = profile != null ? profile.Credits : 0;
            int freeCells = profile != null ? profile.StashGrid.FreeCells : StashGridTotalCells;
            int totalCells = profile != null ? profile.StashGrid.TotalCells : StashGridTotalCells;

            if (_traderCreditsPill != null)
            {
                _traderCreditsPill.text = string.Format(CultureInfo.InvariantCulture, "GUTHABEN: {0} CR", credits);
            }

            if (_traderStashCellsPill != null)
            {
                _traderStashCellsPill.text = string.Format(CultureInfo.InvariantCulture, "STASH FREI: {0} / {1}", freeCells, totalCells);
            }

            RenderFeedbackBanner(_traderFeedbackBanner, _traderFeedbackText, _traderFeedbackMessage, _traderFeedbackIsWarning);

            TraderDefinition activeTrader = tCfg.FindById(_selectedTraderId) ?? tCfg.Traders[0];
            _selectedTraderId = activeTrader.TraderId;

            // Update all 3 Trader Selector Cards (live reputation & selection border)
            for (int i = 0; i < tCfg.Traders.Count; i++)
            {
                TraderDefinition trader = tCfg.Traders[i];
                int volume = profile != null ? profile.GetTraderVolume(trader.TraderId) : 0;
                int repLevel = trader.GetReputationLevel(volume);
                int nextThreshold = trader.GetNextThresholdCredits(volume);
                float progress01 = trader.GetProgressToNextLevel01(volume);
                bool isSelected = string.Equals(trader.TraderId, activeTrader.TraderId, StringComparison.Ordinal);

                if (_traderSelectButtons.TryGetValue(trader.TraderId, out Button selBtn) && selBtn != null)
                {
                    selBtn.RemoveFromClassList("trader-card-selected");
                    if (isSelected)
                    {
                        selBtn.AddToClassList("trader-card-selected");
                    }
                }

                Label nameLbl = Root.Q<Label>("trader-name-" + trader.TraderId);
                if (nameLbl != null) nameLbl.text = trader.DisplayName;
                Label facLbl = Root.Q<Label>("trader-faction-" + trader.TraderId);
                if (facLbl != null) facLbl.text = trader.FactionName;
                Label specLbl = Root.Q<Label>("trader-spec-" + trader.TraderId);
                if (specLbl != null) specLbl.text = trader.Specialty;

                Label repLbl = Root.Q<Label>("trader-rep-label-" + trader.TraderId);
                if (repLbl != null)
                {
                    repLbl.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "RUF STUFE {0} ({1})",
                        repLevel,
                        trader.GetReputationTierLabelDe(repLevel));
                }

                Label repVal = Root.Q<Label>("trader-rep-value-" + trader.TraderId);
                if (repVal != null)
                {
                    repVal.text = repLevel >= 3
                        ? string.Format(CultureInfo.InvariantCulture, "MAX ({0} CR)", volume)
                        : string.Format(CultureInfo.InvariantCulture, "{0} / {1} CR", volume, nextThreshold);
                }

                VisualElement repFill = Root.Q("trader-rep-fill-" + trader.TraderId);
                if (repFill != null)
                {
                    repFill.style.width = Length.Percent(Math.Clamp(progress01 * 100f, 3f, 100f));
                }
            }

            int activeVol = profile != null ? profile.GetTraderVolume(activeTrader.TraderId) : 0;
            int activeRep = activeTrader.GetReputationLevel(activeVol);

            if (_traderOffersHeading != null)
            {
                _traderOffersHeading.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "SORTIMENT · {0} (RUF ST. {1})",
                    activeTrader.DisplayName.ToUpperInvariant(),
                    activeRep);
            }

            if (_traderOffersRepHint != null)
            {
                _traderOffersRepHint.text = activeRep >= 3
                    ? "ALLE STUFEN FREIGESCHALTET"
                    : string.Format(CultureInfo.InvariantCulture, "NÄCHSTE STUFE BEI {0} CR UMSATZ", activeTrader.GetNextThresholdCredits(activeVol));
            }

            if (_traderSellBonusHint != null)
            {
                _traderSellBonusHint.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BONUS-ANKAUF: {0}",
                    activeTrader.Specialty.ToUpperInvariant());
            }

            // Populate Buy Offers
            if (_traderOffersList != null)
            {
                _traderOffersList.Clear();
                for (int i = 0; i < activeTrader.Offers.Count; i++)
                {
                    TraderOfferDefinition offer = activeTrader.Offers[i];
                    bool hasDef = iCfg.TryGetItem(offer.ItemId, out ItemDefinition def);
                    ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                    bool repMet = activeRep >= offer.RequiredRepLevel;
                    bool canBuy = TraderService.CanBuyOffer(profile, activeTrader.TraderId, offer.OfferId, tCfg, iCfg, out TradeFailureReason failReason, out _);

                    var row = new VisualElement();
                    row.AddToClassList("trade-item-row");
                    if (!repMet)
                    {
                        row.AddToClassList("trade-item-row-locked");
                    }

                    var iconBox = new VisualElement();
                    iconBox.AddToClassList("trade-item-icon");
                    Texture2D tex = ResolveItemIcon(offer.ItemId, cat);
                    if (tex != null) iconBox.style.backgroundImage = new StyleBackground(tex);

                    var copy = new VisualElement();
                    copy.AddToClassList("trade-item-copy");

                    var titleRow = new VisualElement();
                    titleRow.AddToClassList("trade-item-title-row");

                    string titleText = offer.BundleQuantity > 1
                        ? string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", hasDef ? def.DisplayName : offer.ItemId, offer.BundleQuantity)
                        : (hasDef ? def.DisplayName : offer.ItemId);
                    var nameLabel = new Label(titleText);
                    nameLabel.AddToClassList("trade-item-name");
                    titleRow.Add(nameLabel);

                    var repPill = new Label(string.Format(CultureInfo.InvariantCulture, "RUF ST. {0}", offer.RequiredRepLevel));
                    repPill.AddToClassList("status-pill");
                    repPill.AddToClassList(repMet ? "pill-ready" : "pill-vehicle");
                    titleRow.Add(repPill);

                    string dimStr = hasDef ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", def.GridWidth, def.GridHeight) : "1×1";
                    float weightVal = hasDef ? def.WeightKg * offer.BundleQuantity : 0.25f;
                    var metaLabel = new Label(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} · Raster {1} · {2:0.0} kg",
                        GetCategoryGermanLabel(offer.ItemId, cat),
                        dimStr,
                        weightVal));
                    metaLabel.AddToClassList("trade-item-meta");

                    copy.Add(titleRow);
                    copy.Add(metaLabel);

                    string capturedTraderId = activeTrader.TraderId;
                    string capturedOfferId = offer.OfferId;
                    var buyBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        TraderBuyRequested?.Invoke(capturedTraderId, capturedOfferId);
                    });
                    buyBtn.name = "trader-buy-" + offer.OfferId;
                    buyBtn.AddToClassList("secondary-button");
                    buyBtn.AddToClassList("trade-buy-btn");
                    if (!repMet)
                    {
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "GESPERRT ST.{0}", offer.RequiredRepLevel);
                    }
                    else if (failReason == TradeFailureReason.InsufficientStashSpace)
                    {
                        buyBtn.text = "STASH VOLL";
                    }
                    else
                    {
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "KAUFEN ({0} CR)", offer.PriceCredits);
                        if (canBuy) buyBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    buyBtn.SetEnabled(canBuy);

                    row.Add(iconBox);
                    row.Add(copy);
                    row.Add(buyBtn);
                    _traderOffersList.Add(row);
                }
            }

            // Populate Player Stash Sell List
            if (_traderSellList != null)
            {
                _traderSellList.Clear();
                List<ItemStack> stashStacks = profile != null ? profile.Stash.ToSortedList() : new List<ItemStack>();
                if (stashStacks.Count == 0)
                {
                    var empty = new Label("Stash ist leer. Finde Bergungsgut im Einsatz, um es hier zu verkaufen.");
                    empty.AddToClassList("empty-hint");
                    _traderSellList.Add(empty);
                }
                else
                {
                    PlayerProgressionModifiers tradeMods = SkillTreeSystem.ComputeModifiers(profile, _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default());
                    for (int i = 0; i < stashStacks.Count; i++)
                    {
                        ItemStack stack = stashStacks[i];
                        bool hasDef = iCfg.TryGetItem(stack.ItemId, out ItemDefinition def);
                        ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                        int unitSellPrice = TraderService.ComputeSellTotalCredits(profile, activeTrader.TraderId, stack.ItemId, 1, tCfg, iCfg, tradeMods);
                        int allSellPrice = unitSellPrice * stack.Quantity;
                        bool preferred = hasDef && activeTrader.PrefersItem(def);

                        var row = new VisualElement();
                        row.AddToClassList("trade-item-row");
                        if (preferred)
                        {
                            row.AddToClassList("trade-item-row-preferred");
                        }

                        var iconBox = new VisualElement();
                        iconBox.AddToClassList("trade-item-icon");
                        Texture2D tex = ResolveItemIcon(stack.ItemId, cat);
                        if (tex != null) iconBox.style.backgroundImage = new StyleBackground(tex);

                        var copy = new VisualElement();
                        copy.AddToClassList("trade-item-copy");

                        var titleRow = new VisualElement();
                        titleRow.AddToClassList("trade-item-title-row");
                        var nameLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} ×{1}", hasDef ? def.DisplayName : stack.ItemId, stack.Quantity));
                        nameLabel.AddToClassList("trade-item-name");
                        titleRow.Add(nameLabel);

                        if (preferred)
                        {
                            var bonusPill = new Label("TOP-PREIS");
                            bonusPill.AddToClassList("status-pill");
                            bonusPill.AddToClassList("pill-ready");
                            titleRow.Add(bonusPill);
                        }

                        var metaLabel = new Label(string.Format(
                            CultureInfo.InvariantCulture,
                            "Ankauf: +{0} CR / Stk. · Gesamt: +{1} CR",
                            unitSellPrice,
                            allSellPrice));
                        metaLabel.AddToClassList("trade-item-meta");

                        copy.Add(titleRow);
                        copy.Add(metaLabel);

                        var actions = new VisualElement();
                        actions.AddToClassList("trade-item-actions");

                        string capturedTraderId = activeTrader.TraderId;
                        string capturedItemId = stack.ItemId;
                        int capturedQty = stack.Quantity;

                        var sellOneBtn = new Button(() =>
                        {
                            EmitClickFeedback();
                            TraderSellRequested?.Invoke(capturedTraderId, capturedItemId, 1);
                        });
                        sellOneBtn.name = "trader-sell-one-" + stack.ItemId;
                        sellOneBtn.text = string.Format(CultureInfo.InvariantCulture, "×1 (+{0})", unitSellPrice);
                        sellOneBtn.AddToClassList("secondary-button");
                        sellOneBtn.AddToClassList("trade-sell-btn");
                        actions.Add(sellOneBtn);

                        if (stack.Quantity > 1)
                        {
                            var sellAllBtn = new Button(() =>
                            {
                                EmitClickFeedback();
                                TraderSellRequested?.Invoke(capturedTraderId, capturedItemId, capturedQty);
                            });
                            sellAllBtn.name = "trader-sell-all-" + stack.ItemId;
                            sellAllBtn.text = "ALLE";
                            sellAllBtn.AddToClassList("ghost-button");
                            sellAllBtn.AddToClassList("trade-sell-all-btn");
                            actions.Add(sellAllBtn);
                        }

                        row.Add(iconBox);
                        row.Add(copy);
                        row.Add(actions);
                        _traderSellList.Add(row);
                    }
                }
            }
        }

        private void RenderCraftingView()
        {
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;

            int wbLevel = profile != null ? profile.BunkerWorkbenchLevel : 1;
            int medLevel = profile != null ? profile.BunkerMedbayLevel : 1;
            int freeCells = profile != null ? profile.StashGrid.FreeCells : StashGridTotalCells;
            int totalCells = profile != null ? profile.StashGrid.TotalCells : StashGridTotalCells;

            if (_craftingWorkbenchPill != null)
            {
                _craftingWorkbenchPill.text = string.Format(CultureInfo.InvariantCulture, "WERKBANK ST. {0}", wbLevel);
            }

            if (_craftingMedbayPill != null)
            {
                _craftingMedbayPill.text = string.Format(CultureInfo.InvariantCulture, "MEDBAY ST. {0}", medLevel);
            }

            if (_craftingStashCellsPill != null)
            {
                _craftingStashCellsPill.text = string.Format(CultureInfo.InvariantCulture, "FREI: {0}/{1}", freeCells, totalCells);
            }

            RenderFeedbackBanner(_craftingFeedbackBanner, _craftingFeedbackText, _craftingFeedbackMessage, _craftingFeedbackIsWarning);

            if (_craftingFilterAllBtn != null) _craftingFilterAllBtn.EnableInClassList("filter-pill-active", _craftingStationFilter == CraftingStationFilter.All);
            if (_craftingFilterWorkbenchBtn != null) _craftingFilterWorkbenchBtn.EnableInClassList("filter-pill-active", _craftingStationFilter == CraftingStationFilter.Workbench);
            if (_craftingFilterMedbayBtn != null) _craftingFilterMedbayBtn.EnableInClassList("filter-pill-active", _craftingStationFilter == CraftingStationFilter.Medbay);

            if (_craftingRecipeList != null)
            {
                _craftingRecipeList.Clear();

                // Issue #11: Filter & sort recipes cleanly by workstation (Werkbank vs Medbay)
                var orderedRecipes = new List<CraftingRecipeDefinition>(bCfg.Recipes.Count);
                for (int i = 0; i < bCfg.Recipes.Count; i++)
                {
                    CraftingRecipeDefinition r = bCfg.Recipes[i];
                    if (_craftingStationFilter == CraftingStationFilter.Workbench && r.RequiredStation != BunkerStationType.Workbench)
                    {
                        continue;
                    }
                    if (_craftingStationFilter == CraftingStationFilter.Medbay && r.RequiredStation != BunkerStationType.Medbay)
                    {
                        continue;
                    }
                    orderedRecipes.Add(r);
                }

                orderedRecipes.Sort((a, b) =>
                {
                    int sA = a.RequiredStation == BunkerStationType.Workbench ? 0 : 1;
                    int sB = b.RequiredStation == BunkerStationType.Workbench ? 0 : 1;
                    int cmp = sA.CompareTo(sB);
                    if (cmp != 0) return cmp;
                    int lvl = a.RequiredStationLevel.CompareTo(b.RequiredStationLevel);
                    if (lvl != 0) return lvl;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });

                for (int i = 0; i < orderedRecipes.Count; i++)
                {
                    CraftingRecipeDefinition recipe = orderedRecipes[i];
                    CraftCheckResult check = CraftingSystem.EvaluateRecipe(profile, recipe.RecipeId, bCfg, iCfg);
                    bool stationMet = profile != null && profile.GetBunkerStationLevel(recipe.RequiredStation) >= recipe.RequiredStationLevel;
                    bool isMedbay = recipe.RequiredStation == BunkerStationType.Medbay;
                    bool hasOut = iCfg.TryGetItem(recipe.OutputItemId, out ItemDefinition outDef);
                    ItemCategory outCat = hasOut ? outDef.Category : ItemCategory.Loot;

                    var card = new VisualElement();
                    card.name = "craft-card-" + recipe.RecipeId;
                    card.AddToClassList("craft-card-live");
                    card.AddToClassList(isMedbay ? "craft-card-medbay" : "craft-card-workbench");
                    if (!stationMet)
                    {
                        card.AddToClassList("craft-card-locked");
                    }

                    var icon = new VisualElement();
                    icon.AddToClassList("recipe-icon");
                    Texture2D tex = ResolveItemIcon(recipe.OutputItemId, outCat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var copy = new VisualElement();
                    copy.AddToClassList("recipe-copy");

                    var titleLbl = new Label(recipe.DisplayName);
                    titleLbl.AddToClassList("recipe-title");
                    copy.Add(titleLbl);

                    string outMeta = hasOut
                        ? string.Format(CultureInfo.InvariantCulture, "{0} · Ergebnis: {1}×{2} ({3:0.0} kg)", recipe.Description, outDef.GridWidth, outDef.GridHeight, outDef.WeightKg * recipe.OutputQuantity)
                        : recipe.Description;
                    var descLbl = new Label(outMeta);
                    descLbl.AddToClassList("recipe-sub");
                    copy.Add(descLbl);

                    var ingRow = new VisualElement();
                    ingRow.AddToClassList("craft-ingredients-row");
                    for (int k = 0; k < recipe.Ingredients.Count; k++)
                    {
                        ItemStack ing = recipe.Ingredients[k];
                        int owned = profile != null ? profile.Stash.GetCount(ing.ItemId) : 0;
                        AddRequirementChip(
                            ingRow,
                            string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2}", iCfg.GetDisplayName(ing.ItemId), owned, ing.Quantity),
                            owned >= ing.Quantity);
                    }
                    copy.Add(ingRow);

                    var actionCol = new VisualElement();
                    actionCol.AddToClassList("craft-action-col");

                    string stationTag = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} ST. {1}",
                        isMedbay ? "MEDBAY" : "WERKBANK",
                        recipe.RequiredStationLevel);
                    var stationPill = new Label(stationTag);
                    stationPill.AddToClassList("status-pill");
                    stationPill.AddToClassList("status-pill-last");
                    stationPill.AddToClassList(!stationMet ? "pill-vehicle" : (isMedbay ? "pill-ready" : "pill-workbench"));
                    actionCol.Add(stationPill);

                    string capturedRecipeId = recipe.RecipeId;
                    var craftBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CraftRecipeRequested?.Invoke(capturedRecipeId);
                    });
                    craftBtn.name = "craft-btn-" + recipe.RecipeId;
                    craftBtn.AddToClassList("secondary-button");
                    craftBtn.AddToClassList("craft-execute-btn");
                    if (check.CanCraft)
                    {
                        craftBtn.text = "HERSTELLEN";
                        craftBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    else if (check.FailureReason == CraftFailureReason.StationLevelTooLow)
                    {
                        craftBtn.text = "STATION GESPERRT";
                    }
                    else if (check.FailureReason == CraftFailureReason.InsufficientStashSpace)
                    {
                        craftBtn.text = "STASH VOLL";
                    }
                    else
                    {
                        craftBtn.text = "MATERIAL FEHLT";
                    }
                    craftBtn.SetEnabled(check.CanCraft);
                    actionCol.Add(craftBtn);

                    card.Add(icon);
                    card.Add(copy);
                    card.Add(actionCol);
                    _craftingRecipeList.Add(card);
                }
            }

            if (_craftingMaterialsSummary != null)
            {
                _craftingMaterialsSummary.Clear();
                string[] trackedMaterials =
                {
                    "loot_scrap_metal",
                    "loot_electronics",
                    "loot_med_supplies",
                    "loot_vehicle_parts",
                    "med_bandage",
                    "loot_water_bottle"
                };

                for (int i = 0; i < trackedMaterials.Length; i++)
                {
                    string itemId = trackedMaterials[i];
                    int count = profile != null ? profile.Stash.GetCount(itemId) : 0;
                    bool hasDef = iCfg.TryGetItem(itemId, out ItemDefinition def);
                    ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;

                    var tile = new VisualElement();
                    tile.AddToClassList("craft-mat-tile");

                    var icon = new VisualElement();
                    icon.AddToClassList("craft-mat-icon");
                    Texture2D tex = ResolveItemIcon(itemId, cat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var nameLbl = new Label(hasDef ? def.DisplayName : itemId);
                    nameLbl.AddToClassList("craft-mat-name");

                    var qtyLbl = new Label(string.Format(CultureInfo.InvariantCulture, "×{0}", count));
                    qtyLbl.AddToClassList("craft-mat-qty");

                    tile.Add(icon);
                    tile.Add(nameLbl);
                    tile.Add(qtyLbl);
                    _craftingMaterialsSummary.Add(tile);
                }
            }

            if (_moddingWeaponPreview != null)
            {
                string firearmId = profile != null ? profile.SelectedFirearmWeaponId : iCfg.FirearmWeaponId;
                ApplyTexture(_moddingWeaponPreview, ResolveItemIcon(firearmId, ItemCategory.Firearm));
            }
        }

        private static void AddRequirementChip(VisualElement parent, string text, bool isMet)
        {
            if (parent == null) return;
            var chip = new Label(text);
            chip.AddToClassList("req-chip");
            chip.AddToClassList(isMet ? "req-chip-ok" : "req-chip-miss");
            parent.Add(chip);
        }

        private static void RenderFeedbackBanner(VisualElement banner, Label textLabel, string message, bool isWarning)
        {
            if (textLabel != null)
            {
                textLabel.text = message ?? string.Empty;
            }

            if (banner != null)
            {
                banner.RemoveFromClassList("econ-feedback-warn");
                if (isWarning)
                {
                    banner.AddToClassList("econ-feedback-warn");
                }
            }
        }

    }
}
