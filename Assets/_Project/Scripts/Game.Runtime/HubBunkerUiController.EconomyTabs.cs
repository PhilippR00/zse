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
                    int remaining = Math.Max(0, nextThreshold - volume);
                    repVal.text = repLevel >= 3
                        ? string.Format(CultureInfo.InvariantCulture, "MAX ({0} CR)", volume)
                        : string.Format(CultureInfo.InvariantCulture, "Noch {0} CR → St. {1}", remaining, repLevel + 1);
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
                int remainingActive = Math.Max(0, activeTrader.GetNextThresholdCredits(activeVol) - activeVol);
                _traderOffersRepHint.text = activeRep >= 3
                    ? "ALLE STUFEN FREIGESCHALTET"
                    : string.Format(CultureInfo.InvariantCulture, "NOCH {0} CR BIS RUF ST. {1}", remainingActive, activeRep + 1);
            }

            if (_traderSellBonusHint != null)
            {
                _traderSellBonusHint.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BONUS-ANKAUF: {0}",
                    activeTrader.Specialty.ToUpperInvariant());
            }

            // Build filter chip bars for Offers & Sell lists
            RenderTraderFilterBar(_traderOffersFilterBar, _traderOffersFilter, isOffers: true);
            RenderTraderFilterBar(_traderSellFilterBar, _traderSellFilter, isOffers: false);

            // Compute itemIds currently equipped or required for next Bunker/Vehicle upgrades
            BunkerAndCraftingConfig bCfgForTags = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            var upgradeNeededIds = BuildUpgradeNeededItemSet(profile, bCfgForTags, out var vehicleNeededIds);

            PlayerProgressionModifiers tradeMods = SkillTreeSystem.ComputeModifiers(profile, _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default());

            // Populate Buy Offers
            if (_traderOffersList != null)
            {
                _traderOffersList.Clear();
                int visibleOffers = 0;
                for (int i = 0; i < activeTrader.Offers.Count; i++)
                {
                    TraderOfferDefinition offer = activeTrader.Offers[i];
                    bool hasDef = iCfg.TryGetItem(offer.ItemId, out ItemDefinition def);
                    ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                    if (!MatchesTraderFilter(offer.ItemId, cat, _traderOffersFilter))
                    {
                        continue;
                    }
                    visibleOffers++;
                    bool repMet = activeRep >= offer.RequiredRepLevel;
                    int effectiveBuyPrice = TraderService.ComputeBuyOfferPriceCredits(offer, tradeMods);
                    bool canBuy = TraderService.CanBuyOffer(profile, activeTrader.TraderId, offer.OfferId, tCfg, iCfg, out TradeFailureReason failReason, out _, tradeMods);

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

                    if (upgradeNeededIds.Contains(offer.ItemId))
                    {
                        AddItemStatusTag(titleRow, vehicleNeededIds.Contains(offer.ItemId) ? "KFZ-UPGRADE" : "BUNKER-UPGRADE", isEquipped: false);
                    }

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
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "KAUFEN ({0} CR)", effectiveBuyPrice);
                        if (effectiveBuyPrice < offer.PriceCredits)
                        {
                            buyBtn.tooltip = string.Format(CultureInfo.InvariantCulture, "Basispreis: {0} CR · Rabatt: -{1} CR", offer.PriceCredits, offer.PriceCredits - effectiveBuyPrice);
                        }
                        if (canBuy) buyBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    buyBtn.SetEnabled(canBuy);

                    row.Add(iconBox);
                    row.Add(copy);
                    row.Add(buyBtn);
                    _traderOffersList.Add(row);
                }

                if (visibleOffers == 0)
                {
                    var emptyFilter = new Label("Keine Angebote in dieser Kategorie.");
                    emptyFilter.AddToClassList("empty-hint");
                    _traderOffersList.Add(emptyFilter);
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
                    int visibleSell = 0;
                    for (int i = 0; i < stashStacks.Count; i++)
                    {
                        ItemStack stack = stashStacks[i];
                        bool hasDef = iCfg.TryGetItem(stack.ItemId, out ItemDefinition def);
                        ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                        if (!MatchesTraderFilter(stack.ItemId, cat, _traderSellFilter))
                        {
                            continue;
                        }
                        visibleSell++;
                        int unitSellPrice = TraderService.ComputeSellTotalCredits(profile, activeTrader.TraderId, stack.ItemId, 1, tCfg, iCfg, tradeMods);
                        int allSellPrice = unitSellPrice * stack.Quantity;
                        bool preferred = hasDef && activeTrader.PrefersItem(def);
                        bool isEquipped = IsItemCurrentlyEquippedOrPacked(profile, stack.ItemId);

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

                        if (isEquipped)
                        {
                            AddItemStatusTag(titleRow, "AUSGERÜSTET", isEquipped: true);
                        }
                        else if (upgradeNeededIds.Contains(stack.ItemId))
                        {
                            AddItemStatusTag(titleRow, vehicleNeededIds.Contains(stack.ItemId) ? "KFZ-UPGRADE" : "BUNKER-UPGRADE", isEquipped: false);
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

                    if (visibleSell == 0)
                    {
                        var emptySellFilter = new Label("Keine Gegenstände dieser Kategorie im Stash.");
                        emptySellFilter.AddToClassList("empty-hint");
                        _traderSellList.Add(emptySellFilter);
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

            var missingMaterialIds = new HashSet<string>(StringComparer.Ordinal);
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
                        if (!check.CanCraft && owned < ing.Quantity)
                        {
                            missingMaterialIds.Add(ing.ItemId);
                        }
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

                    if (!stationMet)
                    {
                        BunkerStationType targetStation = recipe.RequiredStation;
                        var upgradeLink = new Button(() =>
                        {
                            EmitClickFeedback();
                            JumpToBunkerStation(targetStation);
                        })
                        {
                            name = "craft-upgrade-station-" + recipe.RecipeId,
                            text = "Station ausbauen →"
                        };
                        upgradeLink.AddToClassList("ghost-button");
                        upgradeLink.AddToClassList("cross-link-btn");
                        actionCol.Add(upgradeLink);
                    }
                    else if (outCat == ItemCategory.MeleeWeapon || outCat == ItemCategory.Firearm || outCat == ItemCategory.WeaponAttachment)
                    {
                        var loadoutLink = new Button(() =>
                        {
                            EmitClickFeedback();
                            HandleJumpToLoadout();
                        })
                        {
                            name = "craft-open-loadout-" + recipe.RecipeId,
                            text = "In Ausrüstung öffnen →"
                        };
                        loadoutLink.AddToClassList("ghost-button");
                        loadoutLink.AddToClassList("cross-link-btn");
                        actionCol.Add(loadoutLink);
                    }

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
                    bool isMissing = missingMaterialIds.Contains(itemId);

                    var tile = new VisualElement();
                    tile.AddToClassList("craft-mat-tile");
                    if (isMissing)
                    {
                        tile.AddToClassList("craft-mat-tile-missing");
                        tile.AddToClassList("req-chip-miss");
                    }

                    var icon = new VisualElement();
                    icon.AddToClassList("craft-mat-icon");
                    Texture2D tex = ResolveItemIcon(itemId, cat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var nameLbl = new Label(hasDef ? def.DisplayName : itemId);
                    nameLbl.AddToClassList("craft-mat-name");

                    var qtyLbl = new Label(isMissing
                        ? string.Format(CultureInfo.InvariantCulture, "×{0} · FEHLT", count)
                        : string.Format(CultureInfo.InvariantCulture, "×{0}", count));
                    qtyLbl.AddToClassList("craft-mat-qty");

                    tile.Add(icon);
                    tile.Add(nameLbl);
                    tile.Add(qtyLbl);
                    _craftingMaterialsSummary.Add(tile);
                }
            }
        }

        private void RenderTraderFilterBar(VisualElement bar, TraderItemFilter activeFilter, bool isOffers)
        {
            if (bar == null)
            {
                return;
            }

            bar.Clear();
            AddTraderFilterChip(bar, "ALLE", TraderItemFilter.All, activeFilter, isOffers);
            AddTraderFilterChip(bar, "WAFFEN", TraderItemFilter.Weapons, activeFilter, isOffers);
            AddTraderFilterChip(bar, "MUNITION", TraderItemFilter.Ammo, activeFilter, isOffers);
            AddTraderFilterChip(bar, "MEDIZIN", TraderItemFilter.Meds, activeFilter, isOffers);
            AddTraderFilterChip(bar, "MATERIAL", TraderItemFilter.Materials, activeFilter, isOffers);
            AddTraderFilterChip(bar, "MODS", TraderItemFilter.Mods, activeFilter, isOffers);
        }

        private void AddTraderFilterChip(VisualElement bar, string label, TraderItemFilter filter, TraderItemFilter activeFilter, bool isOffers)
        {
            var btn = new Button(() =>
            {
                EmitClickFeedback();
                if (isOffers)
                {
                    _traderOffersFilter = filter;
                }
                else
                {
                    _traderSellFilter = filter;
                }
                RenderTradersView();
            })
            {
                name = (isOffers ? "trader-offer-filter-" : "trader-sell-filter-") + filter.ToString().ToLowerInvariant(),
                text = label
            };
            btn.AddToClassList("filter-chip");
            if (filter == activeFilter)
            {
                btn.AddToClassList("filter-chip-active");
            }
            bar.Add(btn);
        }

        private static bool MatchesTraderFilter(string itemId, ItemCategory cat, TraderItemFilter filter)
        {
            bool isMed = IsMedicalItem(itemId, cat) || string.Equals(itemId, "loot_med_supplies", StringComparison.Ordinal);
            return filter switch
            {
                TraderItemFilter.All => true,
                TraderItemFilter.Weapons => cat == ItemCategory.MeleeWeapon || cat == ItemCategory.Firearm,
                TraderItemFilter.Ammo => cat == ItemCategory.Ammo,
                TraderItemFilter.Meds => isMed,
                TraderItemFilter.Mods => cat == ItemCategory.WeaponAttachment,
                TraderItemFilter.Materials => (cat == ItemCategory.Loot || cat == ItemCategory.Consumable) && !isMed,
                _ => true
            };
        }

        private static bool IsItemCurrentlyEquippedOrPacked(PlayerProfileState profile, string itemId)
        {
            if (profile == null || string.IsNullOrEmpty(itemId))
            {
                return false;
            }

            if (string.Equals(profile.SelectedMeleeWeaponId, itemId, StringComparison.Ordinal) ||
                string.Equals(profile.SelectedFirearmWeaponId, itemId, StringComparison.Ordinal))
            {
                return true;
            }

            if (profile.GetTotalPackedLoadoutCount(itemId) > 0)
            {
                return true;
            }

            return false;
        }

        private static HashSet<string> BuildUpgradeNeededItemSet(
            PlayerProfileState profile,
            BunkerAndCraftingConfig bCfg,
            out HashSet<string> vehicleNeededIds)
        {
            var needed = new HashSet<string>(StringComparer.Ordinal);
            vehicleNeededIds = new HashSet<string>(StringComparer.Ordinal);
            if (profile == null || bCfg == null)
            {
                return needed;
            }

            BunkerStationType[] stations = { BunkerStationType.Workbench, BunkerStationType.Medbay, BunkerStationType.Garage };
            for (int s = 0; s < stations.Length; s++)
            {
                int currentLevel = profile.GetBunkerStationLevel(stations[s]);
                BunkerStationDefinition def = bCfg.GetStation(stations[s]);
                if (def == null) continue;
                BunkerStationTier nextTier = def.GetTierForTargetLevel(currentLevel + 1);
                if (nextTier == null) continue;
                for (int m = 0; m < nextTier.RequiredMaterials.Count; m++)
                {
                    needed.Add(nextTier.RequiredMaterials[m].ItemId);
                }
            }

            if (!profile.VehicleUnlocked && bCfg.VehicleUnlock != null)
            {
                for (int m = 0; m < bCfg.VehicleUnlock.RequiredMaterials.Count; m++)
                {
                    string id = bCfg.VehicleUnlock.RequiredMaterials[m].ItemId;
                    needed.Add(id);
                    vehicleNeededIds.Add(id);
                }
            }

            return needed;
        }

        private static void AddItemStatusTag(VisualElement parent, string text, bool isEquipped)
        {
            var tag = new Label(text);
            tag.AddToClassList("item-status-tag");
            tag.AddToClassList(isEquipped ? "item-status-equipped" : "item-status-needed");
            parent.Add(tag);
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
