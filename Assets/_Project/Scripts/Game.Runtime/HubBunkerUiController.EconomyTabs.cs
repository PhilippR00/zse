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
            ContractCatalogConfig cCfg = _contractCatalog ?? ContractCatalogConfig.Default();
            SectorCatalogConfig sCfg = _sectorCatalog ?? SectorCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            bool isUnlimitedStash = profile == null || profile.StashGrid == null || profile.StashGrid.IsUnlimitedList;
            int freeCells = profile != null ? profile.StashGrid.FreeCells : StashGridTotalCells;
            int totalCells = profile != null ? profile.StashGrid.TotalCells : StashGridTotalCells;

            if (_traderStashCellsPill != null)
            {
                _traderStashCellsPill.text = isUnlimitedStash
                    ? "STASH FREI: UNBEGRENZT"
                    : string.Format(CultureInfo.InvariantCulture, "STASH FREI: {0} / {1}", freeCells, totalCells);
            }

            bool showTraderFeedback = !string.IsNullOrWhiteSpace(_traderFeedbackMessage);
            SetVisible(_traderFeedbackBanner, showTraderFeedback);
            if (showTraderFeedback)
            {
                RenderFeedbackBanner(_traderFeedbackBanner, _traderFeedbackText, _traderFeedbackMessage, _traderFeedbackIsWarning);
            }

            TraderDefinition activeTrader = tCfg.FindById(_selectedTraderId) ?? tCfg.Traders[0];
            _selectedTraderId = activeTrader.TraderId;

            int activeContractsTotal = profile != null ? profile.ActiveContracts.Count : 0;
            int readyContractsTotal = profile != null ? ContractService.CountReadyToClaimContracts(profile, null, cCfg, iCfg) : 0;

            if (_tabAlertTraders != null)
            {
                SetVisible(_tabAlertTraders, readyContractsTotal > 0);
            }

            // Update all 3 Trader Selector Cards (Dual-Gate Light: Volume + Contracts + RP + Ready badge)
            for (int i = 0; i < tCfg.Traders.Count; i++)
            {
                TraderDefinition trader = tCfg.Traders[i];
                TraderProgressSaveData progress = profile != null
                    ? profile.GetTraderProgress(trader.TraderId)
                    : new TraderProgressSaveData(trader.TraderId, 0);
                int volume = progress.TradeVolumeCredits;
                int repPoints = progress.ReputationPoints;
                int completedContracts = progress.CompletedContractsCount;
                int repLevel = trader.GetReputationLevel(progress);
                int nextThresholdVol = trader.GetNextThresholdCredits(progress);
                int nextThresholdCon = trader.GetNextThresholdContracts(progress);
                float progress01 = trader.GetProgressToNextLevel01(progress);
                int readyForTrader = profile != null
                    ? ContractService.CountReadyToClaimContracts(profile, trader.TraderId, cCfg, iCfg)
                    : 0;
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

                Label readyBadge = Root.Q<Label>("trader-contract-ready-" + trader.TraderId);
                if (readyBadge != null)
                {
                    SetVisible(readyBadge, readyForTrader > 0);
                    readyBadge.text = readyForTrader > 1
                        ? string.Format(CultureInfo.InvariantCulture, "BEREIT ({0})", readyForTrader)
                        : "BEREIT";
                }

                Label repLbl = Root.Q<Label>("trader-rep-label-" + trader.TraderId);
                if (repLbl != null)
                {
                    repLbl.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "RUF ST. {0} ({1})",
                        repLevel,
                        trader.GetReputationTierLabelDe(repLevel));
                }

                Label repVal = Root.Q<Label>("trader-rep-value-" + trader.TraderId);
                if (repVal != null)
                {
                    int remaining = Math.Max(0, nextThresholdVol - volume);
                    repVal.text = repLevel >= TraderDefinition.MaxReputationLevel
                        ? string.Format(CultureInfo.InvariantCulture, "MAX ({0} CR · {1} Auftr.)", volume, completedContracts)
                        : string.Format(CultureInfo.InvariantCulture, "Noch {0} CR · {1}/{2} Auftr. → St. {3}", remaining, completedContracts, nextThresholdCon, repLevel + 1);
                }

                Label repMeta = Root.Q<Label>("trader-rep-meta-" + trader.TraderId);
                if (repMeta != null)
                {
                    repMeta.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} RP · {1} Auftr. erledigt",
                        repPoints,
                        completedContracts);
                }

                VisualElement repFill = Root.Q("trader-rep-fill-" + trader.TraderId);
                if (repFill != null)
                {
                    repFill.style.width = Length.Percent(Math.Clamp(progress01 * 100f, 3f, 100f));
                }
            }

            // Update Mode Switcher & toggle workspace visibility
            if (_traderModeTradeBtn != null)
            {
                _traderModeTradeBtn.EnableInClassList("trader-mode-btn-active", !_traderContractsMode);
            }

            if (_traderModeContractsBtn != null)
            {
                _traderModeContractsBtn.EnableInClassList("trader-mode-btn-active", _traderContractsMode);
                _traderModeContractsBtn.text = readyContractsTotal > 0
                    ? string.Format(CultureInfo.InvariantCulture, "AUFTRÄGE ({0} aktiv / {1} bereit)", activeContractsTotal, readyContractsTotal)
                    : string.Format(CultureInfo.InvariantCulture, "AUFTRÄGE ({0} aktiv)", activeContractsTotal);
            }

            SetVisible(_traderTradeWorkspace, !_traderContractsMode);
            SetVisible(_traderContractsWorkspace, _traderContractsMode);

            if (_traderContractsMode)
            {
                RenderTraderContractsWorkspace(profile, activeTrader, tCfg, cCfg, sCfg, iCfg);
                return;
            }

            TraderProgressSaveData activeProg = profile != null
                ? profile.GetTraderProgress(activeTrader.TraderId)
                : new TraderProgressSaveData(activeTrader.TraderId, 0);
            int activeVol = activeProg.TradeVolumeCredits;
            int activeCon = activeProg.CompletedContractsCount;
            int activeRep = activeTrader.GetReputationLevel(activeProg);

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
                int nextVol = activeTrader.GetNextThresholdCredits(activeProg);
                int nextCon = activeTrader.GetNextThresholdContracts(activeProg);
                int remainingActive = Math.Max(0, nextVol - activeVol);
                int missingCon = Math.Max(0, nextCon - activeCon);
                if (activeRep >= TraderDefinition.MaxReputationLevel)
                {
                    _traderOffersRepHint.text = "ALLE STUFEN FREIGESCHALTET";
                }
                else if (remainingActive == 0 && missingCon > 0)
                {
                    _traderOffersRepHint.text = string.Format(CultureInfo.InvariantCulture, "NOCH {0} AUFTR. BIS RUF ST. {1}", missingCon, activeRep + 1);
                }
                else if (remainingActive > 0 && missingCon == 0)
                {
                    _traderOffersRepHint.text = string.Format(CultureInfo.InvariantCulture, "NOCH {0} CR BIS RUF ST. {1}", remainingActive, activeRep + 1);
                }
                else
                {
                    _traderOffersRepHint.text = string.Format(CultureInfo.InvariantCulture, "NOCH {0} CR · {1}/{2} AUFTR. → ST. {3}", remainingActive, activeCon, nextCon, activeRep + 1);
                }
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
                    bool hasContractReq = !string.IsNullOrWhiteSpace(offer.RequiredCompletedContractId);
                    bool contractMet = !hasContractReq || (profile != null && profile.HasCompletedStoryContract(offer.RequiredCompletedContractId));
                    ContractDefinition reqContractDef = hasContractReq ? cCfg.FindStoryById(offer.RequiredCompletedContractId) : null;
                    int effectiveBuyPrice = TraderService.ComputeBuyOfferPriceCredits(offer, tradeMods);
                    bool canBuy = TraderService.CanBuyOffer(profile, activeTrader.TraderId, offer.OfferId, tCfg, iCfg, out TradeFailureReason failReason, out _, tradeMods);

                    var row = new VisualElement();
                    row.AddToClassList("trade-item-row");
                    if (!repMet || !contractMet)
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

                    if (hasContractReq && !contractMet)
                    {
                        string reqOrderText = reqContractDef != null && reqContractDef.ChainOrder > 0
                            ? string.Format(CultureInfo.InvariantCulture, "AUFTRAG #{0} NÖTIG", reqContractDef.ChainOrder)
                            : "AUFTRAG NÖTIG";
                        var contractPill = new Label(reqOrderText);
                        contractPill.AddToClassList("status-pill");
                        contractPill.AddToClassList("pill-vehicle");
                        titleRow.Add(contractPill);
                    }
                    else
                    {
                        var repPill = new Label(string.Format(CultureInfo.InvariantCulture, "RUF ST. {0}", offer.RequiredRepLevel));
                        repPill.AddToClassList("status-pill");
                        repPill.AddToClassList(repMet ? "pill-ready" : "pill-vehicle");
                        titleRow.Add(repPill);
                    }

                    if (hasContractReq && contractMet)
                    {
                        var exclPill = new Label("EXKLUSIV");
                        exclPill.AddToClassList("status-pill");
                        exclPill.AddToClassList("pill-foot");
                        titleRow.Add(exclPill);
                    }

                    if (upgradeNeededIds.Contains(offer.ItemId))
                    {
                        AddItemStatusTag(titleRow, vehicleNeededIds.Contains(offer.ItemId) ? "KFZ-UPGRADE" : "BUNKER-UPGRADE", isEquipped: false);
                    }

                    copy.Add(titleRow);
                    // #173: Inline meta text removed from trader offers; details appear in hover tooltip.
                    RegisterItemTooltip(row, offer.ItemId, offer.BundleQuantity, WeaponAttachmentFlags.None, overrideSellPriceTotal: null, overrideBuyPrice: effectiveBuyPrice);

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
                    if (!contractMet || failReason == TradeFailureReason.ContractPrerequisiteNotMet)
                    {
                        buyBtn.text = "AUFTRAG GESPERRT";
                        if (reqContractDef != null)
                        {
                            buyBtn.tooltip = string.Format(CultureInfo.InvariantCulture, "Schließe zuerst Auftrag #{0} '{1}' ab.", reqContractDef.ChainOrder, reqContractDef.TitleDe);
                        }
                    }
                    else if (!repMet)
                    {
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "GESPERRT ST.{0}", offer.RequiredRepLevel);
                    }
                    else if (!isUnlimitedStash && failReason == TradeFailureReason.InsufficientStashSpace)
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
                profile?.ReconcileStashGridWithLegacyContainer();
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

                        if (cat == ItemCategory.Firearm && profile != null && profile.StashGrid != null)
                        {
                            List<GridItemPlacement> firearmInstances = CollectSortedStashPlacementsForItem(profile, stack.ItemId);
                            if (firearmInstances.Count > 0)
                            {
                                int unitFirearmSell = TraderService.ComputeSellTotalCredits(profile, activeTrader.TraderId, stack.ItemId, 1, tCfg, iCfg, tradeMods);
                                bool prefFirearm = hasDef && activeTrader.PrefersItem(def);
                                for (int f = 0; f < firearmInstances.Count; f++)
                                {
                                    GridItemPlacement fp = firearmInstances[f];
                                    visibleSell++;
                                    int equippedSlot = profile.GetEquippedSlotIndexForStashInstance(fp.InstanceId);

                                    var fRow = new VisualElement();
                                    fRow.name = "trader-sell-row-" + fp.InstanceId;
                                    fRow.AddToClassList("trade-item-row");
                                    fRow.AddToClassList("trader-sell-firearm-instance");
                                    if (prefFirearm)
                                    {
                                        fRow.AddToClassList("trade-item-row-preferred");
                                    }

                                    var fIconBox = new VisualElement();
                                    fIconBox.AddToClassList("trade-item-icon");
                                    Texture2D fTex = ResolveItemIcon(fp.ItemId, ItemCategory.Firearm);
                                    if (fTex != null) fIconBox.style.backgroundImage = new StyleBackground(fTex);

                                    var fCopy = new VisualElement();
                                    fCopy.AddToClassList("trade-item-copy");

                                    var fTitleRow = new VisualElement();
                                    fTitleRow.AddToClassList("trade-item-title-row");
                                    var fNameLabel = new Label(hasDef ? def.DisplayName : fp.ItemId);
                                    fNameLabel.AddToClassList("trade-item-name");
                                    fTitleRow.Add(fNameLabel);

                                    if (prefFirearm)
                                    {
                                        var bonusPill = new Label("TOP-PREIS");
                                        bonusPill.AddToClassList("status-pill");
                                        bonusPill.AddToClassList("pill-ready");
                                        fTitleRow.Add(bonusPill);
                                    }

                                    if (equippedSlot == 0 || equippedSlot == 1)
                                    {
                                        AddItemStatusTag(fTitleRow, equippedSlot == 0 ? "SLOT 1" : "SLOT 2", isEquipped: true);
                                    }

                                    fCopy.Add(fTitleRow);

                                    var fModBadges = new Label(WeaponUiFormatter.FormatAttachmentBadgesSummary(fp.Attachments));
                                    fModBadges.name = "trader-sell-mod-badges-" + fp.InstanceId;
                                    fModBadges.AddToClassList("stash-mod-badges");
                                    if (fp.Attachments != WeaponAttachmentFlags.None)
                                    {
                                        fModBadges.AddToClassList("stash-mod-badges-modded");
                                    }
                                    fCopy.Add(fModBadges);

                                    RegisterItemTooltip(fRow, fp.ItemId, 1, fp.Attachments, overrideSellPriceTotal: unitFirearmSell);

                                    var fActions = new VisualElement();
                                    fActions.AddToClassList("trade-item-actions");

                                    string capTraderId = activeTrader.TraderId;
                                    string capInstId = fp.InstanceId;
                                    var sellInstBtn = new Button(() =>
                                    {
                                        EmitClickFeedback();
                                        if (TraderSellInstanceRequested != null)
                                        {
                                            TraderSellInstanceRequested.Invoke(capTraderId, capInstId);
                                        }
                                        else if (_session != null)
                                        {
                                            WeaponCatalogConfig wCat = _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
                                            TradeTransactionResult tx = TraderService.TrySellStashInstance(
                                                _session.Profile,
                                                capTraderId,
                                                capInstId,
                                                tCfg,
                                                iCfg,
                                                tradeMods,
                                                wCat);
                                            SetTraderFeedback(tx.MessageDe, isWarning: !tx.Succeeded);
                                            Render();
                                        }
                                    });
                                    sellInstBtn.name = "trader-sell-inst-" + fp.InstanceId;
                                    sellInstBtn.text = string.Format(CultureInfo.InvariantCulture, "VERKAUFEN (+{0} CR)", unitFirearmSell);
                                    sellInstBtn.AddToClassList("secondary-button");
                                    sellInstBtn.AddToClassList("trade-sell-btn");
                                    sellInstBtn.AddToClassList("trade-sell-inst-btn");
                                    fActions.Add(sellInstBtn);

                                    fRow.Add(fIconBox);
                                    fRow.Add(fCopy);
                                    fRow.Add(fActions);
                                    _traderSellList.Add(fRow);
                                }

                                continue;
                            }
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

                        copy.Add(titleRow);
                        // #173: Inline meta text removed from trader sell rows; details & total sell price appear in hover tooltip.
                        RegisterItemTooltip(row, stack.ItemId, stack.Quantity, WeaponAttachmentFlags.None, overrideSellPriceTotal: allSellPrice);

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

        private void RenderTraderContractsWorkspace(
            PlayerProfileState profile,
            TraderDefinition activeTrader,
            TraderCatalogConfig tCfg,
            ContractCatalogConfig cCfg,
            SectorCatalogConfig sCfg,
            ItemsAndLoadoutsConfig iCfg)
        {
            // 1) Active Contracts Quick-Jump Strip (up to 3 slots across all traders)
            int activeCount = profile != null ? profile.ActiveContracts.Count : 0;
            if (_traderActiveContractsLabel != null)
            {
                _traderActiveContractsLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "AKTIVE AUFTRÄGE ({0} / {1})",
                    activeCount,
                    ContractService.MaxActiveContracts);
            }

            if (_traderActiveContractsChips != null)
            {
                _traderActiveContractsChips.Clear();
                if (activeCount == 0)
                {
                    var noneLbl = new Label("Keine aktiven Aufträge — wähle links einen Vertrag.");
                    noneLbl.AddToClassList("empty-hint");
                    noneLbl.style.paddingTop = 0;
                    _traderActiveContractsChips.Add(noneLbl);
                }
                else
                {
                    for (int i = 0; i < profile.ActiveContracts.Count; i++)
                    {
                        ActiveContractState active = profile.ActiveContracts[i];
                        ContractDefinition def = ContractService.ResolveContract(profile, active.ContractId, cCfg);
                        bool ready = ContractService.CanClaimContract(profile, active.ContractId, cCfg, iCfg, out _, out _);
                        string capturedTraderId = active.TraderId;
                        string capturedContractId = active.ContractId;

                        var chip = new Button(() =>
                        {
                            EmitClickFeedback();
                            bool traderChanged = !string.Equals(_selectedTraderId, capturedTraderId, StringComparison.Ordinal);
                            _selectedTraderId = capturedTraderId;
                            _selectedContractId = capturedContractId;
                            _traderContractsMode = true;
                            RenderTradersView();
                            if (traderChanged)
                            {
                                TraderSelected?.Invoke(_selectedTraderId);
                            }
                        });
                        chip.name = "active-contract-chip-" + active.ContractId;
                        chip.AddToClassList("active-contract-chip");
                        if (ready) chip.AddToClassList("active-contract-chip-ready");
                        if (string.Equals(_selectedContractId, active.ContractId, StringComparison.Ordinal))
                        {
                            chip.AddToClassList("active-contract-chip-selected");
                        }

                        var titleLbl = new Label(def != null ? def.TitleDe : active.ContractId);
                        titleLbl.AddToClassList("active-contract-chip-title");
                        titleLbl.pickingMode = PickingMode.Ignore;

                        var pillLbl = new Label(ready ? "BEREIT" : "AKTIV");
                        pillLbl.AddToClassList("active-contract-chip-pill");
                        if (ready) pillLbl.AddToClassList("active-contract-chip-pill-ready");
                        pillLbl.pickingMode = PickingMode.Ignore;

                        chip.Add(titleLbl);
                        chip.Add(pillLbl);
                        _traderActiveContractsChips.Add(chip);
                    }
                }
            }

            // 2) Gather story + repeatable contracts for selected trader (plus rotated-out active repeatables!)
            List<ContractDefinition> storyList = ContractService.GetStoryContractsForTrader(profile, activeTrader.TraderId, cCfg);
            List<ContractDefinition> repeatableList = ContractService.GetOfferedRepeatablesForTrader(profile, activeTrader.TraderId, cCfg, sCfg);

            var includedRepeatableIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < repeatableList.Count; i++)
            {
                includedRepeatableIds.Add(repeatableList[i].ContractId);
            }

            if (profile != null)
            {
                for (int i = 0; i < profile.ActiveContracts.Count; i++)
                {
                    ActiveContractState ac = profile.ActiveContracts[i];
                    if (ac.IsRepeatable &&
                        string.Equals(ac.TraderId, activeTrader.TraderId, StringComparison.Ordinal) &&
                        !includedRepeatableIds.Contains(ac.ContractId))
                    {
                        ContractDefinition resolved = ContractService.ResolveContract(profile, ac.ContractId, cCfg);
                        if (resolved != null)
                        {
                            repeatableList.Insert(0, resolved);
                            includedRepeatableIds.Add(resolved.ContractId);
                        }
                    }
                }
            }

            // Ensure _selectedContractId points to a contract belonging to this trader
            ContractDefinition selectedContract = FindContractInLists(_selectedContractId, storyList, repeatableList);
            if (selectedContract == null)
            {
                selectedContract = PickDefaultContract(profile, storyList, repeatableList, cCfg, tCfg, iCfg);
                _selectedContractId = selectedContract != null ? selectedContract.ContractId : string.Empty;
            }

            // Count completed story contracts for this trader
            int storyCompletedCount = 0;
            if (profile != null)
            {
                for (int i = 0; i < storyList.Count; i++)
                {
                    if (profile.HasCompletedStoryContract(storyList[i].ContractId))
                    {
                        storyCompletedCount++;
                    }
                }
            }

            // 3) Render left scrollable contracts list
            if (_traderContractsList != null)
            {
                _traderContractsList.Clear();

                var storyHeader = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "STORY-KETTE ({0} / {1})",
                    storyCompletedCount,
                    storyList.Count));
                storyHeader.AddToClassList("contracts-section-heading");
                _traderContractsList.Add(storyHeader);

                for (int i = 0; i < storyList.Count; i++)
                {
                    AddContractListRow(_traderContractsList, storyList[i], profile, cCfg, tCfg, sCfg, iCfg);
                }

                var repHeader = new Label("WIEDERHOLBARE AUFTRÄGE");
                repHeader.AddToClassList("contracts-section-heading");
                repHeader.AddToClassList("contracts-section-heading-spacer");
                _traderContractsList.Add(repHeader);

                if (repeatableList.Count == 0)
                {
                    var emptyRep = new Label("Aktuell keine wiederholbaren Aufträge verfügbar.");
                    emptyRep.AddToClassList("empty-hint");
                    _traderContractsList.Add(emptyRep);
                }
                else
                {
                    for (int i = 0; i < repeatableList.Count; i++)
                    {
                        AddContractListRow(_traderContractsList, repeatableList[i], profile, cCfg, tCfg, sCfg, iCfg);
                    }
                }
            }

            // 4) Render right detail dossier & action buttons
            RenderContractDossier(selectedContract, profile, activeTrader, tCfg, cCfg, sCfg, iCfg);
        }

        private void AddContractListRow(
            VisualElement parent,
            ContractDefinition def,
            PlayerProfileState profile,
            ContractCatalogConfig cCfg,
            TraderCatalogConfig tCfg,
            SectorCatalogConfig sCfg,
            ItemsAndLoadoutsConfig iCfg)
        {
            ContractEvaluation eval = ContractService.EvaluateContract(profile, def.ContractId, cCfg, tCfg, iCfg);
            bool isSelected = string.Equals(_selectedContractId, def.ContractId, StringComparison.Ordinal);

            string capturedId = def.ContractId;
            var btn = new Button(() =>
            {
                EmitClickFeedback();
                _selectedContractId = capturedId;
                RenderTradersView();
            });
            btn.name = "contract-select-" + def.ContractId;
            btn.AddToClassList("contract-list-row");
            btn.AddToClassList(GetContractRowStatusClass(eval.Status));
            if (isSelected)
            {
                btn.AddToClassList("contract-list-row-selected");
            }

            var topRow = new VisualElement();
            topRow.AddToClassList("contract-row-top");
            topRow.pickingMode = PickingMode.Ignore;

            string titleText = !def.IsRepeatable && def.ChainOrder > 0
                ? string.Format(CultureInfo.InvariantCulture, "#{0} {1}", def.ChainOrder, def.TitleDe)
                : def.TitleDe;
            var titleLbl = new Label(titleText);
            titleLbl.AddToClassList("contract-row-title");
            titleLbl.pickingMode = PickingMode.Ignore;

            var statusPill = new Label(GetContractStatusLabelDe(eval.Status));
            statusPill.AddToClassList("contract-status-pill");
            statusPill.AddToClassList(GetContractPillClass(eval.Status));
            statusPill.pickingMode = PickingMode.Ignore;

            topRow.Add(titleLbl);
            topRow.Add(statusPill);

            var badgesRow = new VisualElement();
            badgesRow.AddToClassList("contract-row-badges");
            badgesRow.pickingMode = PickingMode.Ignore;

            var sectorBadge = new Label(FormatContractSectorBadge(def.PrimarySectorId, sCfg));
            sectorBadge.AddToClassList("contract-micro-badge");
            sectorBadge.AddToClassList("contract-micro-badge-sector");
            sectorBadge.pickingMode = PickingMode.Ignore;
            badgesRow.Add(sectorBadge);

            if (def.IsNightContract)
            {
                var nightBadge = new Label("NACHT +35%");
                nightBadge.AddToClassList("contract-micro-badge");
                nightBadge.AddToClassList("contract-micro-badge-night");
                nightBadge.pickingMode = PickingMode.Ignore;
                badgesRow.Add(nightBadge);
            }

            if (def.RequiresVehicle)
            {
                var vehBadge = new Label("KFZ");
                vehBadge.AddToClassList("contract-micro-badge");
                vehBadge.AddToClassList("contract-micro-badge-vehicle");
                vehBadge.pickingMode = PickingMode.Ignore;
                badgesRow.Add(vehBadge);
            }

            btn.Add(topRow);
            btn.Add(badgesRow);
            parent.Add(btn);
        }

        private void RenderContractDossier(
            ContractDefinition def,
            PlayerProfileState profile,
            TraderDefinition activeTrader,
            TraderCatalogConfig tCfg,
            ContractCatalogConfig cCfg,
            SectorCatalogConfig sCfg,
            ItemsAndLoadoutsConfig iCfg)
        {
            if (_traderContractDossierContent == null)
            {
                return;
            }

            _traderContractDossierContent.Clear();
            if (def == null)
            {
                var empty = new Label("Wähle links einen Auftrag aus.");
                empty.AddToClassList("empty-hint");
                _traderContractDossierContent.Add(empty);
                SetVisible(_contractAcceptBtn, false);
                SetVisible(_contractClaimBtn, false);
                SetVisible(_contractAbandonBtn, false);
                SetVisible(_traderContractActionHint, false);
                return;
            }

            ContractEvaluation eval = ContractService.EvaluateContract(profile, def.ContractId, cCfg, tCfg, iCfg);
            ActiveContractState active = profile != null ? profile.FindActiveContract(def.ContractId) : null;

            // Header badges
            var badgesRow = new VisualElement();
            badgesRow.AddToClassList("contract-dossier-badges");

            string typeText = def.IsRepeatable
                ? "WIEDERHOLBAR"
                : string.Format(CultureInfo.InvariantCulture, "STORY #{0}", def.ChainOrder);
            var typeBadge = new Label(typeText);
            typeBadge.AddToClassList("contract-micro-badge");
            typeBadge.AddToClassList("contract-micro-badge-sector");
            badgesRow.Add(typeBadge);

            var sectorBadge = new Label(FormatContractSectorBadge(def.PrimarySectorId, sCfg));
            sectorBadge.AddToClassList("contract-micro-badge");
            sectorBadge.AddToClassList("contract-micro-badge-sector");
            badgesRow.Add(sectorBadge);

            if (def.IsNightContract)
            {
                var nightBadge = new Label("NACHT-EINSATZ (+35 %)");
                nightBadge.AddToClassList("contract-micro-badge");
                nightBadge.AddToClassList("contract-micro-badge-night");
                badgesRow.Add(nightBadge);
            }

            if (def.RequiresVehicle)
            {
                var vehBadge = new Label("FAHRZEUG NÖTIG");
                vehBadge.AddToClassList("contract-micro-badge");
                vehBadge.AddToClassList("contract-micro-badge-vehicle");
                badgesRow.Add(vehBadge);
            }

            var statusPill = new Label(GetContractStatusLabelDe(eval.Status));
            statusPill.AddToClassList("contract-status-pill");
            statusPill.AddToClassList(GetContractPillClass(eval.Status));
            badgesRow.Add(statusPill);
            _traderContractDossierContent.Add(badgesRow);

            // Title & briefing
            var titleLbl = new Label(def.TitleDe);
            titleLbl.AddToClassList("contract-dossier-title");
            _traderContractDossierContent.Add(titleLbl);

            var briefingLbl = new Label(def.DescriptionDe);
            briefingLbl.AddToClassList("contract-dossier-briefing");
            _traderContractDossierContent.Add(briefingLbl);

            // Objective checklist
            var objHeading = new Label("AUFTRAGSZIELE");
            objHeading.AddToClassList("contracts-section-heading");
            _traderContractDossierContent.Add(objHeading);

            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                int current;
                int pending = 0;
                string progressText;
                if (obj.IsDeliverObjective)
                {
                    current = profile != null ? profile.Stash.GetCount(obj.TargetId) : 0;
                    progressText = current >= obj.RequiredCount
                        ? string.Format(CultureInfo.InvariantCulture, "✓ {0} / {1} im Lager", Math.Min(current, obj.RequiredCount), obj.RequiredCount)
                        : string.Format(CultureInfo.InvariantCulture, "{0} / {1} im Lager", current, obj.RequiredCount);
                }
                else
                {
                    ActiveContractObjectiveState objState = active != null ? active.FindObjective(obj.ObjectiveId) : null;
                    current = objState != null ? objState.CurrentCount : 0;
                    pending = objState != null ? objState.PendingExtractCount : 0;
                    if (eval.Status == ContractAvailabilityStatus.Completed)
                    {
                        current = obj.RequiredCount;
                    }

                    if (current >= obj.RequiredCount)
                    {
                        progressText = string.Format(CultureInfo.InvariantCulture, "✓ {0} / {1}", obj.RequiredCount, obj.RequiredCount);
                    }
                    else if (pending > 0)
                    {
                        progressText = "EXTRAKTION NÖTIG";
                    }
                    else
                    {
                        progressText = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", current, obj.RequiredCount);
                    }
                }

                bool isDone = current >= obj.RequiredCount;
                bool isPendingExfil = !isDone && pending > 0;
                float pct = Math.Clamp((current / (float)Math.Max(1, obj.RequiredCount)) * 100f, 0f, 100f);

                var objCard = new VisualElement();
                objCard.AddToClassList("contract-objective-card");
                if (isDone) objCard.AddToClassList("contract-objective-card-done");
                else if (isPendingExfil) objCard.AddToClassList("contract-objective-card-exfil");

                var objTop = new VisualElement();
                objTop.AddToClassList("contract-objective-top");

                var descLbl = new Label(obj.DescriptionDe);
                descLbl.AddToClassList("contract-objective-desc");

                var progLbl = new Label(progressText);
                progLbl.AddToClassList("contract-objective-progress-label");
                if (isDone) progLbl.AddToClassList("contract-objective-done-label");
                else if (isPendingExfil) progLbl.AddToClassList("contract-objective-exfil-label");

                objTop.Add(descLbl);
                objTop.Add(progLbl);

                var track = new VisualElement();
                track.AddToClassList("progress-track");
                var fill = new VisualElement();
                fill.AddToClassList("progress-fill");
                fill.AddToClassList(isDone ? "progress-fill-moss" : "progress-fill-amber");
                fill.style.width = Length.Percent(pct);
                track.Add(fill);

                objCard.Add(objTop);
                objCard.Add(track);
                _traderContractDossierContent.Add(objCard);
            }

            // Rewards
            var rewardHeading = new Label("BELOHNUNGEN");
            rewardHeading.AddToClassList("contracts-section-heading");
            rewardHeading.AddToClassList("contracts-section-heading-spacer");
            _traderContractDossierContent.Add(rewardHeading);

            var rewardChips = new VisualElement();
            rewardChips.AddToClassList("contract-rewards-summary");

            var crChip = new Label(string.Format(CultureInfo.InvariantCulture, "+{0} CR", def.RewardCredits));
            crChip.AddToClassList("contract-reward-chip");
            crChip.AddToClassList("contract-reward-chip-amber");
            rewardChips.Add(crChip);

            var xpChip = new Label(string.Format(CultureInfo.InvariantCulture, "+{0} XP", def.RewardXp));
            xpChip.AddToClassList("contract-reward-chip");
            xpChip.AddToClassList("contract-reward-chip-moss");
            rewardChips.Add(xpChip);

            if (def.IsRepeatable)
            {
                var noRepChip = new Label("Kein Händler-Ruf (wiederholbar)");
                noRepChip.AddToClassList("contract-reward-chip");
                noRepChip.tooltip = "Wiederholbare Aufträge gewähren Credits, XP und Gegenstände — Händler-Ruf steigt nur über Story-Aufträge.";
                rewardChips.Add(noRepChip);
            }
            else
            {
                var repChip = new Label(string.Format(CultureInfo.InvariantCulture, "+{0} RP · +1 Auftrag", def.RewardReputationPoints));
                repChip.AddToClassList("contract-reward-chip");
                rewardChips.Add(repChip);
            }
            _traderContractDossierContent.Add(rewardChips);

            if (!string.IsNullOrWhiteSpace(def.UnlocksTraderOfferId))
            {
                string unlockedLabel = def.UnlocksTraderOfferId;
                TraderOfferDefinition offer = activeTrader != null ? activeTrader.FindOffer(def.UnlocksTraderOfferId) : null;
                if (offer != null)
                {
                    unlockedLabel = offer.BundleQuantity > 1
                        ? string.Format(CultureInfo.InvariantCulture, "{0}× {1}", offer.BundleQuantity, iCfg.GetDisplayName(offer.ItemId))
                        : iCfg.GetDisplayName(offer.ItemId);
                }

                var callout = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "SCHALTET EXKLUSIV-ANGEBOT FREI: {0}",
                    unlockedLabel));
                callout.AddToClassList("contract-milestone-callout");
                _traderContractDossierContent.Add(callout);
            }

            if (def.RewardItems.Count > 0)
            {
                var itemsRow = new VisualElement();
                itemsRow.AddToClassList("contract-reward-items-row");
                for (int i = 0; i < def.RewardItems.Count; i++)
                {
                    ItemStack reward = def.RewardItems[i];
                    bool hasDef = iCfg.TryGetItem(reward.ItemId, out ItemDefinition itemDef);
                    ItemCategory cat = hasDef ? itemDef.Category : ItemCategory.Loot;

                    var itemChip = new VisualElement();
                    itemChip.AddToClassList("contract-reward-item-chip");

                    var icon = new VisualElement();
                    icon.AddToClassList("contract-reward-item-icon");
                    Texture2D tex = ResolveItemIcon(reward.ItemId, cat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var itemName = new Label(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}× {1}",
                        reward.Quantity,
                        hasDef ? itemDef.DisplayName : reward.ItemId));
                    itemName.AddToClassList("contract-reward-item-name");

                    itemChip.Add(icon);
                    itemChip.Add(itemName);
                    itemsRow.Add(itemChip);
                }

                _traderContractDossierContent.Add(itemsRow);
            }

            // Action buttons state
            bool showAccept = eval.Status == ContractAvailabilityStatus.Available;
            bool showActiveActions = eval.Status == ContractAvailabilityStatus.Active || eval.Status == ContractAvailabilityStatus.ReadyToClaim;

            SetVisible(_contractAcceptBtn, showAccept);
            SetVisible(_contractClaimBtn, showActiveActions);
            SetVisible(_contractAbandonBtn, showActiveActions);

            if (_contractAcceptBtn != null && showAccept)
            {
                _contractAcceptBtn.text = "ANNEHMEN";
                _contractAcceptBtn.SetEnabled(eval.CanAccept);
                _contractAcceptBtn.tooltip = eval.CanAccept ? string.Empty : eval.ReasonMessageDe;
            }

            if (_contractClaimBtn != null && showActiveActions)
            {
                _contractClaimBtn.text = "ABSCHLIESSEN";
                _contractClaimBtn.SetEnabled(eval.CanClaim);
                _contractClaimBtn.tooltip = eval.CanClaim ? string.Empty : eval.ReasonMessageDe;
            }

            if (_contractAbandonBtn != null && showActiveActions)
            {
                _contractAbandonBtn.text = "ABBRECHEN";
                _contractAbandonBtn.SetEnabled(true);
            }

            if (_traderContractActionHint != null)
            {
                _traderContractActionHint.RemoveFromClassList("contract-action-hint-done");
                string hint = string.Empty;
                if (eval.Status == ContractAvailabilityStatus.Completed)
                {
                    hint = def.IsRepeatable
                        ? "✓ In dieser Rotation abgeschlossen (neue Angebote nach dem nächsten Raid)."
                        : "✓ Dieser Story-Auftrag ist abgeschlossen.";
                    _traderContractActionHint.AddToClassList("contract-action-hint-done");
                }
                else if (eval.Status == ContractAvailabilityStatus.Locked)
                {
                    hint = eval.ReasonMessageDe;
                }
                else if (showAccept && !eval.CanAccept)
                {
                    hint = eval.ReasonMessageDe;
                }
                else if (showActiveActions && !eval.CanClaim)
                {
                    hint = eval.ReasonMessageDe;
                }

                SetVisible(_traderContractActionHint, !string.IsNullOrWhiteSpace(hint));
                _traderContractActionHint.text = hint;
            }
        }

        private static ContractDefinition FindContractInLists(
            string contractId,
            List<ContractDefinition> storyList,
            List<ContractDefinition> repeatableList)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return null;
            }

            for (int i = 0; i < storyList.Count; i++)
            {
                if (string.Equals(storyList[i].ContractId, contractId, StringComparison.Ordinal))
                {
                    return storyList[i];
                }
            }

            for (int i = 0; i < repeatableList.Count; i++)
            {
                if (string.Equals(repeatableList[i].ContractId, contractId, StringComparison.Ordinal))
                {
                    return repeatableList[i];
                }
            }

            return null;
        }

        private static ContractDefinition PickDefaultContract(
            PlayerProfileState profile,
            List<ContractDefinition> storyList,
            List<ContractDefinition> repeatableList,
            ContractCatalogConfig cCfg,
            TraderCatalogConfig tCfg,
            ItemsAndLoadoutsConfig iCfg)
        {
            ContractDefinition firstActive = null;
            ContractDefinition firstAvailableStory = null;

            for (int i = 0; i < storyList.Count; i++)
            {
                ContractEvaluation eval = ContractService.EvaluateContract(profile, storyList[i].ContractId, cCfg, tCfg, iCfg);
                if (eval.Status == ContractAvailabilityStatus.ReadyToClaim) return storyList[i];
                if (eval.Status == ContractAvailabilityStatus.Active && firstActive == null) firstActive = storyList[i];
                if (eval.Status == ContractAvailabilityStatus.Available && firstAvailableStory == null) firstAvailableStory = storyList[i];
            }

            for (int i = 0; i < repeatableList.Count; i++)
            {
                ContractEvaluation eval = ContractService.EvaluateContract(profile, repeatableList[i].ContractId, cCfg, tCfg, iCfg);
                if (eval.Status == ContractAvailabilityStatus.ReadyToClaim) return repeatableList[i];
                if (eval.Status == ContractAvailabilityStatus.Active && firstActive == null) firstActive = repeatableList[i];
            }

            if (firstActive != null) return firstActive;
            if (firstAvailableStory != null) return firstAvailableStory;
            if (repeatableList.Count > 0) return repeatableList[0];
            return storyList.Count > 0 ? storyList[0] : null;
        }

        private static string FormatContractSectorBadge(string primarySectorId, SectorCatalogConfig sCfg)
        {
            if (string.IsNullOrWhiteSpace(primarySectorId))
            {
                return "BELIEBIG";
            }

            SectorDefinition sec = sCfg != null ? sCfg.FindById(primarySectorId) : null;
            return sec != null && !string.IsNullOrWhiteSpace(sec.Code)
                ? sec.Code
                : primarySectorId.ToUpperInvariant();
        }

        private static string GetContractStatusLabelDe(ContractAvailabilityStatus status)
        {
            return status switch
            {
                ContractAvailabilityStatus.ReadyToClaim => "ABGABEREIT",
                ContractAvailabilityStatus.Active => "AKTIV",
                ContractAvailabilityStatus.Available => "VERFÜGBAR",
                ContractAvailabilityStatus.Completed => "ERLEDIGT",
                _ => "GESPERRT"
            };
        }

        private static string GetContractPillClass(ContractAvailabilityStatus status)
        {
            return status switch
            {
                ContractAvailabilityStatus.ReadyToClaim => "contract-pill-ready",
                ContractAvailabilityStatus.Active => "contract-pill-active",
                ContractAvailabilityStatus.Available => "contract-pill-available",
                ContractAvailabilityStatus.Completed => "contract-pill-completed",
                _ => "contract-pill-locked"
            };
        }

        private static string GetContractRowStatusClass(ContractAvailabilityStatus status)
        {
            return status switch
            {
                ContractAvailabilityStatus.ReadyToClaim => "contract-list-row-ready",
                ContractAvailabilityStatus.Active => "contract-list-row-active",
                ContractAvailabilityStatus.Available => "contract-list-row-available",
                ContractAvailabilityStatus.Completed => "contract-list-row-completed",
                _ => "contract-list-row-locked"
            };
        }

        private void RenderCraftingView()
        {
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;

            if (_craftingStationFilter == CraftingStationFilter.All)
            {
                _craftingStationFilter = CraftingStationFilter.Workbench;
            }

            int wbLevel = profile != null ? profile.BunkerWorkbenchLevel : 1;
            int medLevel = profile != null ? profile.BunkerMedbayLevel : 1;
            bool isUnlimitedStash = profile == null || profile.StashGrid == null || profile.StashGrid.IsUnlimitedList;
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
                _craftingStashCellsPill.text = isUnlimitedStash
                    ? "FREI: UNBEGRENZT"
                    : string.Format(CultureInfo.InvariantCulture, "FREI: {0}/{1}", freeCells, totalCells);
            }

            bool showCraftingFeedback = !string.IsNullOrWhiteSpace(_craftingFeedbackMessage);
            SetVisible(_craftingFeedbackBanner, showCraftingFeedback);
            if (showCraftingFeedback)
            {
                RenderFeedbackBanner(_craftingFeedbackBanner, _craftingFeedbackText, _craftingFeedbackMessage, _craftingFeedbackIsWarning);
            }

            if (_craftingFilterWorkbenchBtn != null) _craftingFilterWorkbenchBtn.EnableInClassList("filter-pill-active", _craftingStationFilter == CraftingStationFilter.Workbench);
            if (_craftingFilterMedbayBtn != null) _craftingFilterMedbayBtn.EnableInClassList("filter-pill-active", _craftingStationFilter == CraftingStationFilter.Medbay);

            RenderCraftingSubFilters();

            string query = string.IsNullOrWhiteSpace(_craftingSearchText) ? string.Empty : _craftingSearchText.Trim();

            var missingMaterialIds = new HashSet<string>(StringComparer.Ordinal);
            if (_craftingRecipeList != null)
            {
                _craftingRecipeList.Clear();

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
                    if (_craftingTierFilter > 0 && r.RequiredStationLevel != _craftingTierFilter)
                    {
                        continue;
                    }

                    bool hasOutItem = iCfg.TryGetItem(r.OutputItemId, out ItemDefinition outItemDef);
                    ItemCategory outItemCat = hasOutItem ? outItemDef.Category : ItemCategory.Loot;
                    if (!MatchesCraftingGroupFilter(r.OutputItemId, outItemCat, _craftingGroupFilter))
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(query))
                    {
                        string outName = hasOutItem ? outItemDef.DisplayName : r.OutputItemId;
                        bool hitName = r.DisplayName != null && r.DisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                        bool hitOut = outName != null && outName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!hitName && !hitOut)
                        {
                            continue;
                        }
                    }

                    orderedRecipes.Add(r);
                }

                orderedRecipes.Sort((a, b) =>
                {
                    int lvl = a.RequiredStationLevel.CompareTo(b.RequiredStationLevel);
                    if (lvl != 0) return lvl;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });

                if (orderedRecipes.Count == 0)
                {
                    var emptyLbl = new Label("Keine Rezepte für diesen Filter / Suchbegriff gefunden.");
                    emptyLbl.AddToClassList("empty-hint");
                    _craftingRecipeList.Add(emptyLbl);
                }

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
                    else if (!isUnlimitedStash && check.FailureReason == CraftFailureReason.InsufficientStashSpace)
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

        private void RenderCraftingSubFilters()
        {
            if (_craftingGroupFilterBar != null)
            {
                _craftingGroupFilterBar.Clear();
                if (_craftingStationFilter == CraftingStationFilter.Medbay)
                {
                    AddCraftingGroupChip(_craftingGroupFilterBar, "ALLE", CraftingGroupFilter.All);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "MEDIZIN", CraftingGroupFilter.Medicine);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "GEGENMITTEL", CraftingGroupFilter.Antidote);
                    BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
                    ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                    bool hasProvisions = false;
                    for (int i = 0; i < bCfg.Recipes.Count; i++)
                    {
                        CraftingRecipeDefinition r = bCfg.Recipes[i];
                        if (r.RequiredStation == BunkerStationType.Medbay &&
                            iCfg.TryGetItem(r.OutputItemId, out ItemDefinition d) &&
                            d.Category == ItemCategory.Consumable)
                        {
                            hasProvisions = true;
                            break;
                        }
                    }
                    if (hasProvisions)
                    {
                        AddCraftingGroupChip(_craftingGroupFilterBar, "PROVIANT", CraftingGroupFilter.Provisions);
                    }
                }
                else
                {
                    AddCraftingGroupChip(_craftingGroupFilterBar, "ALLE", CraftingGroupFilter.All);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "WAFFEN", CraftingGroupFilter.Weapons);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "MUNITION", CraftingGroupFilter.Ammo);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "MODS", CraftingGroupFilter.Mods);
                    AddCraftingGroupChip(_craftingGroupFilterBar, "TEILE", CraftingGroupFilter.Parts);
                }
            }

            if (_craftingTierFilterBar != null)
            {
                _craftingTierFilterBar.Clear();
                AddCraftingTierChip(_craftingTierFilterBar, "ALLE STUFEN", 0);
                AddCraftingTierChip(_craftingTierFilterBar, "ST. 1", 1);
                AddCraftingTierChip(_craftingTierFilterBar, "ST. 2", 2);
                AddCraftingTierChip(_craftingTierFilterBar, "ST. 3", 3);
            }
        }

        private void AddCraftingGroupChip(VisualElement bar, string label, CraftingGroupFilter group)
        {
            var btn = new Button(() =>
            {
                EmitClickFeedback();
                _craftingGroupFilter = group;
                RenderCraftingView();
            })
            {
                name = "crafting-group-" + group.ToString().ToLowerInvariant(),
                text = label
            };
            btn.AddToClassList("filter-chip");
            if (_craftingGroupFilter == group)
            {
                btn.AddToClassList("filter-chip-active");
            }
            bar.Add(btn);
        }

        private void AddCraftingTierChip(VisualElement bar, string label, int tier)
        {
            var btn = new Button(() =>
            {
                EmitClickFeedback();
                _craftingTierFilter = tier;
                RenderCraftingView();
            })
            {
                name = tier == 0 ? "crafting-tier-all" : string.Format(CultureInfo.InvariantCulture, "crafting-tier-{0}", tier),
                text = label
            };
            btn.AddToClassList("filter-chip");
            if (_craftingTierFilter == tier)
            {
                btn.AddToClassList("filter-chip-active");
            }
            bar.Add(btn);
        }

        private static bool MatchesCraftingGroupFilter(string itemId, ItemCategory cat, CraftingGroupFilter filter)
        {
            return filter switch
            {
                CraftingGroupFilter.All => true,
                CraftingGroupFilter.Weapons => cat == ItemCategory.Firearm || cat == ItemCategory.MeleeWeapon,
                CraftingGroupFilter.Ammo => cat == ItemCategory.Ammo,
                CraftingGroupFilter.Mods => cat == ItemCategory.WeaponAttachment,
                CraftingGroupFilter.Parts => cat == ItemCategory.Loot,
                CraftingGroupFilter.Medicine => cat == ItemCategory.Medical,
                CraftingGroupFilter.Antidote => cat == ItemCategory.Antidote,
                CraftingGroupFilter.Provisions => cat == ItemCategory.Consumable,
                _ => true
            };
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
