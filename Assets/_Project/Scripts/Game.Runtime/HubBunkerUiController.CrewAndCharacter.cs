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
        private void RenderCrewView()
        {
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            int activeCount = profile != null ? profile.RecruitedCrewCount : 0;
            int maxSlots = csCfg.Crew.MaxActiveSlots;
            CrewSupplyStatus supplyStatus = CrewSystem.GetSupplyStatus(profile);
            CrewUpkeepRequirement upkeep = CrewSystem.ComputeUpkeepRequirement(profile, csCfg);
            int foodStock = profile != null ? profile.Stash.GetCount(csCfg.Crew.FoodItemId) : 0;
            int waterStock = profile != null ? profile.Stash.GetCount(csCfg.Crew.WaterItemId) : 0;

            if (_crewCountPill != null)
            {
                _crewCountPill.text = string.Format(CultureInfo.InvariantCulture, "AKTIVE CREW: {0} / {1}", activeCount, maxSlots);
            }

            if (_crewSupplyStatusPill != null)
            {
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-moss");
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-danger");
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-amber");
                if (supplyStatus == CrewSupplyStatus.Supplied)
                {
                    _crewSupplyStatusPill.text = "STATUS: VERSORGT";
                    _crewSupplyStatusPill.AddToClassList("micro-pill-moss");
                }
                else if (supplyStatus == CrewSupplyStatus.Undersupplied)
                {
                    _crewSupplyStatusPill.text = "STATUS: UNTERVERSORGT";
                    _crewSupplyStatusPill.AddToClassList("micro-pill-danger");
                }
                else
                {
                    _crewSupplyStatusPill.text = "KEINE CREW AKTIV";
                }
            }

            if (_crewUpkeepPill != null)
            {
                _crewUpkeepPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BEDARF: {0} KONS. · {1} WASSER / RAID",
                    upkeep.FoodCount,
                    upkeep.WaterCount);
            }

            if (_crewSupplyStrip != null)
            {
                _crewSupplyStrip.RemoveFromClassList("crew-supply-strip-warn");
                if (supplyStatus == CrewSupplyStatus.Undersupplied)
                {
                    _crewSupplyStrip.AddToClassList("crew-supply-strip-warn");
                }
            }

            if (_crewStockFoodValue != null)
            {
                _crewStockFoodValue.text = string.Format(CultureInfo.InvariantCulture, "Konserven: {0} (Bedarf: {1})", foodStock, upkeep.FoodCount);
            }

            if (_crewStockWaterValue != null)
            {
                _crewStockWaterValue.text = string.Format(CultureInfo.InvariantCulture, "Wasser: {0} (Bedarf: {1})", waterStock, upkeep.WaterCount);
            }

            SetVisible(_crewCookSavingsPill, upkeep.CookFoodSavings > 0);
            if (_crewCookSavingsPill != null && upkeep.CookFoodSavings > 0)
            {
                _crewCookSavingsPill.text = string.Format(CultureInfo.InvariantCulture, "KOCH-EFFIZIENZ: -{0} KONSERVE / RAID", upkeep.CookFoodSavings);
            }

            bool isUndersupplied = supplyStatus == CrewSupplyStatus.Undersupplied;
            SetVisible(_crewResupplyButton, isUndersupplied);
            if (_crewResupplyButton != null && isUndersupplied)
            {
                bool canResupply = CrewSystem.CanResupplyCrew(profile, csCfg, out _, out _);
                _crewResupplyButton.SetEnabled(canResupply);
                _crewResupplyButton.text = canResupply
                    ? string.Format(CultureInfo.InvariantCulture, "NACHVERSORGEN ({0}K/{1}W)", upkeep.FoodCount, upkeep.WaterCount)
                    : "VORRÄTE FEHLEN";
            }

            string feedbackMsg = isUndersupplied && !_crewFeedbackIsWarning
                ? "WARNUNG: CREW UNTERVERSORGT! Alle Crew-Boni sind pausiert. Nachversorgen aus dem Stash reaktiviert alle Boni sofort."
                : _crewFeedbackMessage;
            bool feedbackWarn = _crewFeedbackIsWarning || isUndersupplied;
            bool showCrewFeedback = !string.IsNullOrWhiteSpace(feedbackMsg);
            SetVisible(_crewFeedbackBanner, showCrewFeedback);
            if (showCrewFeedback)
            {
                RenderFeedbackBanner(_crewFeedbackBanner, _crewFeedbackText, feedbackMsg, feedbackWarn);
            }

            if (_crewRolesRowTop == null || _crewRolesRowBottom == null)
            {
                return;
            }

            _crewRolesRowTop.Clear();
            _crewRolesRowBottom.Clear();

            IReadOnlyList<CrewRoleDefinition> roles = csCfg.Crew.Roles;
            for (int i = 0; i < roles.Count; i++)
            {
                CrewRoleDefinition role = roles[i];
                bool hired = profile != null && profile.HasCrewRole(role.RoleId);
                CrewFailureReason hireFail = CrewFailureReason.None;
                bool canHire = !hired && CrewSystem.CanHireRole(profile, role.RoleId, csCfg, out hireFail, out _);
                bool isTopRow = i < 3;
                bool isLastInRow = (i == 2);

                var card = new VisualElement();
                card.name = "crew-card-" + role.RoleId;
                card.AddToClassList("crew-card-live");
                if (isLastInRow) card.AddToClassList("crew-card-last");

                if (hired)
                {
                    card.AddToClassList(isUndersupplied ? "crew-card-undersupplied" : "crew-card-supplied");
                }

                var topBlock = new VisualElement();
                var headerRow = new VisualElement();
                headerRow.AddToClassList("module-card-top");

                var portraitFrame = new VisualElement();
                portraitFrame.AddToClassList("crew-portrait-frame");
                var portraitImg = new VisualElement();
                portraitImg.AddToClassList("crew-portrait-img");
                Texture2D crewTex = LoadCrewPortrait(role.RoleId);
                if (crewTex != null)
                {
                    portraitImg.style.backgroundImage = new StyleBackground(crewTex);
                }
                portraitFrame.Add(portraitImg);

                var titleStack = new VisualElement();
                titleStack.style.flexGrow = 1;
                var roleEyebrow = new Label(role.RoleTitle.ToUpperInvariant());
                roleEyebrow.AddToClassList("crew-role-eyebrow");
                var nameLabel = new Label(role.DisplayName);
                nameLabel.AddToClassList("crew-role-name");
                titleStack.Add(roleEyebrow);
                titleStack.Add(nameLabel);

                var statusPill = new Label();
                statusPill.name = "crew-status-" + role.RoleId;
                statusPill.AddToClassList("status-pill");
                statusPill.AddToClassList("status-pill-last");
                if (hired && !isUndersupplied)
                {
                    statusPill.text = "AKTIV · VERSORGT";
                    statusPill.AddToClassList("pill-ready");
                }
                else if (hired)
                {
                    statusPill.text = "UNTERVERSORGT";
                    statusPill.AddToClassList("pill-vehicle");
                }
                else
                {
                    statusPill.text = "VERFÜGBAR";
                    statusPill.AddToClassList("pill-upcoming");
                }

                headerRow.Add(portraitFrame);
                headerRow.Add(titleStack);
                headerRow.Add(statusPill);
                topBlock.Add(headerRow);

                var descLabel = new Label(role.Description);
                descLabel.AddToClassList("crew-role-desc");
                topBlock.Add(descLabel);

                var bonusLabel = new Label(
                    hired && isUndersupplied
                        ? "PAUSIERT: " + role.BonusSummaryDe
                        : "BONUS: " + role.BonusSummaryDe);
                bonusLabel.AddToClassList("crew-role-bonus");
                if (hired && isUndersupplied)
                {
                    bonusLabel.AddToClassList("crew-role-bonus-paused");
                }
                topBlock.Add(bonusLabel);

                var footerRow = new VisualElement();
                footerRow.AddToClassList("crew-card-actions");

                var costLabel = new Label(role.GetUpkeepLabelDe().ToUpperInvariant());
                costLabel.AddToClassList("crew-cost");
                footerRow.Add(costLabel);

                string capturedRoleId = role.RoleId;
                if (hired)
                {
                    var dismissBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CrewDismissRequested?.Invoke(capturedRoleId);
                    });
                    dismissBtn.name = "crew-dismiss-" + role.RoleId;
                    dismissBtn.text = "ENTLASSEN";
                    dismissBtn.AddToClassList("ghost-button");
                    dismissBtn.AddToClassList("crew-action-btn");
                    footerRow.Add(dismissBtn);
                }
                else
                {
                    var hireBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CrewHireRequested?.Invoke(capturedRoleId);
                    });
                    hireBtn.name = "crew-hire-" + role.RoleId;
                    hireBtn.AddToClassList("secondary-button");
                    hireBtn.AddToClassList("crew-action-btn");
                    if (canHire)
                    {
                        hireBtn.text = string.Format(CultureInfo.InvariantCulture, "REKRUTIEREN ({0} CR)", role.HireCostCredits);
                        hireBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    else if (hireFail == CrewFailureReason.CrewFull)
                    {
                        hireBtn.text = "PLÄTZE VOLL (4/4)";
                    }
                    else
                    {
                        hireBtn.text = string.Format(CultureInfo.InvariantCulture, "BENÖTIGT {0} CR", role.HireCostCredits);
                    }
                    hireBtn.SetEnabled(canHire);
                    footerRow.Add(hireBtn);
                }

                card.Add(topBlock);
                card.Add(footerRow);

                if (isTopRow)
                {
                    _crewRolesRowTop.Add(card);
                }
                else
                {
                    _crewRolesRowBottom.Add(card);
                }
            }

            // 6th Slot in 3x2 grid: Live Supply Runway & Active Crew Bonus Balance Card
            int foodRaids = upkeep.FoodCount > 0 ? foodStock / upkeep.FoodCount : int.MaxValue;
            int waterRaids = upkeep.WaterCount > 0 ? waterStock / upkeep.WaterCount : int.MaxValue;
            int raidsLeft = activeCount > 0 ? Math.Min(foodRaids, waterRaids) : 0;

            var summaryCard = new VisualElement();
            summaryCard.name = "crew-summary-card";
            summaryCard.AddToClassList("crew-card-live");
            summaryCard.AddToClassList("crew-card-summary");
            summaryCard.AddToClassList("crew-balance-card");
            summaryCard.AddToClassList("crew-card-last");

            var sumHeader = new VisualElement();
            sumHeader.AddToClassList("module-card-top");
            var sumTitleStack = new VisualElement();
            var sumEye = new Label("VERSORGUNG & BILANZ");
            sumEye.AddToClassList("crew-role-eyebrow");
            var sumTitle = new Label("GESAMT-BILANZ");
            sumTitle.AddToClassList("crew-role-name");
            sumTitleStack.Add(sumEye);
            sumTitleStack.Add(sumTitle);

            var sumPill = new Label();
            sumPill.AddToClassList("status-pill");
            sumPill.AddToClassList("status-pill-last");
            if (supplyStatus == CrewSupplyStatus.Supplied)
            {
                sumPill.text = raidsLeft == int.MaxValue
                    ? "UNBEGRENZT"
                    : string.Format(CultureInfo.InvariantCulture, "REICHT: {0} RAIDS", raidsLeft);
                sumPill.AddToClassList(raidsLeft >= 2 ? "pill-ready" : "pill-vehicle");
            }
            else if (supplyStatus == CrewSupplyStatus.Undersupplied)
            {
                sumPill.text = "PAUSIERT";
                sumPill.AddToClassList("pill-vehicle");
            }
            else
            {
                sumPill.text = "KEINE CREW";
                sumPill.AddToClassList("pill-upcoming");
            }

            sumHeader.Add(sumTitleStack);
            sumHeader.Add(sumPill);
            summaryCard.Add(sumHeader);

            var sumList = new ScrollView(ScrollViewMode.Vertical)
            {
                verticalScrollerVisibility = ScrollerVisibility.Auto,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            sumList.AddToClassList("crew-summary-list");
            if (activeCount == 0)
            {
                var emptyLine = new Label("Rekrutiere bis zu 4 Spezialisten für dauerhafte Hub- & Raid-Boni. Boni gelten, solange Konserven & Wasser reichen.");
                emptyLine.AddToClassList("crew-role-desc");
                sumList.Add(emptyLine);
            }
            else if (isUndersupplied)
            {
                var warnLine = new Label("Alle Boni pausiert! Sobald Konserven & Wasser im Stash liegen, oben nachversorgen.");
                warnLine.AddToClassList("crew-summary-line");
                warnLine.AddToClassList("crew-summary-line-warn");
                sumList.Add(warnLine);
            }
            else
            {
                var runwayLine = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "Verbrauch/Raid: {0} K · {1} W  |  Reichweite: {2} Raids",
                    upkeep.FoodCount,
                    upkeep.WaterCount,
                    raidsLeft == int.MaxValue ? "∞" : raidsLeft.ToString(CultureInfo.InvariantCulture)));
                runwayLine.AddToClassList("crew-summary-line");
                sumList.Add(runwayLine);

                for (int i = 0; i < roles.Count; i++)
                {
                    if (profile != null && profile.HasCrewRole(roles[i].RoleId))
                    {
                        var line = new Label(string.Format(CultureInfo.InvariantCulture, "• {0}: {1}", roles[i].RoleTitle, roles[i].BonusSummaryDe));
                        line.AddToClassList("crew-summary-line");
                        sumList.Add(line);
                    }
                }
            }

            summaryCard.Add(sumList);
            var sumFootRow = new VisualElement();
            sumFootRow.AddToClassList("crew-card-actions");
            var sumFoot = new Label(string.Format(CultureInfo.InvariantCulture, "PLÄTZE: {0} / {1}", activeCount, maxSlots));
            sumFoot.AddToClassList("crew-cost");
            var buyProvBtn = new Button(HandleJumpToTraderProvisions)
            {
                name = "crew-buy-provisions-btn",
                text = "Proviant kaufen →"
            };
            buyProvBtn.AddToClassList("ghost-button");
            buyProvBtn.AddToClassList("cross-link-btn");
            sumFootRow.Add(sumFoot);
            sumFootRow.Add(buyProvBtn);
            summaryCard.Add(sumFootRow);
            _crewRolesRowBottom.Add(summaryCard);
        }

        private Texture2D LoadCrewPortrait(string roleId)
        {
            if (string.IsNullOrWhiteSpace(roleId))
            {
                return null;
            }

            if (_crewPortraitCache.TryGetValue(roleId, out Texture2D cached))
            {
                return cached;
            }

            string assetName = roleId switch
            {
                "crew_medic" => "T_UI_Crew_Medic",
                "crew_weapons" => "T_UI_Crew_Weapons",
                "crew_armor" => "T_UI_Crew_Armor",
                "crew_cook" => "T_UI_Crew_Cook",
                "crew_mechanic" => "T_UI_Crew_Mechanic",
                _ => string.Empty
            };

            Texture2D tex = string.IsNullOrEmpty(assetName)
                ? null
                : Resources.Load<Texture2D>("UI/Crew/" + assetName);
            _crewPortraitCache[roleId] = tex;
            return tex;
        }

        private void RenderCharacterView()
        {
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            string displayName = active != null ? active.DisplayName : "Überlebender";
            int xp = profile != null ? profile.Xp : (active != null ? active.Xp : 0);
            int raids = profile != null ? profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            int extracted = profile != null ? profile.RaidsExtracted : (active != null ? active.RaidsExtracted : 0);
            int died = profile != null ? profile.RaidsDied : (active != null ? active.RaidsDied : 0);
            bool infected = IsCurrentlyInfected();

            PlayerLevelProgress progress = csCfg.LevelCurve.ComputeProgress(xp);
            string rankTitle = PlayerLevelCurve.GetRankTitleDe(progress.Level).ToUpperInvariant();

            if (_charProfileName != null) _charProfileName.text = displayName.ToUpperInvariant();

            if (_charLevelBox != null)
            {
                _charLevelBox.EnableInClassList("char-level-box-max", progress.IsMaxLevel);
            }

            if (_charLevelLabel != null)
            {
                _charLevelLabel.text = progress.IsMaxLevel
                    ? string.Format(CultureInfo.InvariantCulture, "STUFE {0} · {1} (MAX)", progress.Level, rankTitle)
                    : string.Format(CultureInfo.InvariantCulture, "STUFE {0} · {1}", progress.Level, rankTitle);
            }

            if (_charXpDetail != null)
            {
                _charXpDetail.text = progress.IsMaxLevel
                    ? string.Format(CultureInfo.InvariantCulture, "MAX-STUFE · {0} XP", progress.TotalXp)
                    : string.Format(CultureInfo.InvariantCulture, "{0} / {1} XP", progress.XpInCurrentLevel, progress.XpRequiredForCurrentLevel);
            }

            if (_charXpBarFill != null)
            {
                float xpPercent = progress.IsMaxLevel
                    ? 100f
                    : (progress.Progress01 > 0f ? Math.Clamp(progress.Progress01 * 100f, 2f, 100f) : 0f);
                _charXpBarFill.style.width = Length.Percent(xpPercent);
                _charXpBarFill.EnableInClassList("progress-fill-amber", progress.IsMaxLevel);
                _charXpBarFill.EnableInClassList("progress-fill-moss", !progress.IsMaxLevel);
            }

            if (_charXpMetaLine != null)
            {
                _charXpMetaLine.text = progress.NextMilestoneLevel > 0 && !progress.IsMaxLevel
                    ? string.Format(CultureInfo.InvariantCulture, "Gesamt: {0} XP · Nächster Bonus-SP: Stufe {1}", progress.TotalXp, progress.NextMilestoneLevel)
                    : string.Format(CultureInfo.InvariantCulture, "Gesamt: {0} XP · Alle Meilenstein-SP erreicht", progress.TotalXp);
            }

            bool showMigrationNotice = (profile != null && profile.HasPendingSkillTreeMigrationNotice)
                || (profile == null && active != null && active.PendingSkillTreeMigrationNotice);
            SetVisible(_charMigrationBanner, showMigrationNotice);

            if (_charStatusPill != null)
            {
                _charStatusPill.RemoveFromClassList("pill-ready");
                _charStatusPill.RemoveFromClassList("pill-vehicle");
                _charStatusPill.text = infected ? "QUARANTÄNE" : "EINSATZBEREIT";
                _charStatusPill.AddToClassList(infected ? "pill-vehicle" : "pill-ready");
            }

            if (_charRaidsValue != null) _charRaidsValue.text = raids.ToString(CultureInfo.InvariantCulture);
            if (_charExtractedValue != null) _charExtractedValue.text = extracted.ToString(CultureInfo.InvariantCulture);
            if (_charDiedValue != null) _charDiedValue.text = died.ToString(CultureInfo.InvariantCulture);
            if (_charSurvivalRateValue != null)
            {
                _charSurvivalRateValue.text = raids > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", ((float)extracted / raids) * 100f)
                    : "—";
            }

            SkillPointSummary sp = SkillTreeSystem.ComputeSkillPoints(profile, csCfg);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            int respecCost = csCfg.ComputeRespecCostCredits(sp.SpentPoints);

            if (_charSkillPointsPill != null)
            {
                _charSkillPointsPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "FREIE PUNKTE: {0} ({1} VERTEILT)",
                    sp.AvailablePoints,
                    sp.SpentPoints);
            }

            int firearmsSpent = SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.Firearms, csCfg);
            int meleeSpent = SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.MeleeAndStrength, csCfg);
            int stealthSpent = SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.StealthAndSurvival, csCfg);
            int logisticsSpent = SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.ScavengingAndLogistics, csCfg);
            int activeBranchSpent = SkillTreeSystem.GetSpentPointsInDiscipline(profile, _activeSkillDiscipline, csCfg);

            if (_charBranchSummaryPill != null)
            {
                _charBranchSummaryPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}: {1} PKT",
                    SkillTreeSystem.GetDisciplineLabelDe(_activeSkillDiscipline).ToUpperInvariant(),
                    activeBranchSpent);
            }

            if (_charRespecButton != null)
            {
                bool canRespec = SkillTreeSystem.CanRespecSkills(profile, csCfg, out _, out _);
                _charRespecButton.text = string.Format(CultureInfo.InvariantCulture, "ZURÜCKSETZEN ({0} CR)", respecCost);
                _charRespecButton.SetEnabled(canRespec);
            }

            bool showCharFeedback = !string.IsNullOrWhiteSpace(_characterFeedbackMessage);
            SetVisible(_charFeedbackBanner, showCharFeedback);
            if (showCharFeedback)
            {
                RenderFeedbackBanner(_charFeedbackBanner, _charFeedbackText, _characterFeedbackMessage, _characterFeedbackIsWarning);
            }

            // Live Grouped Active Bonuses (Crew + Skills + Weapon Class Specializations)
            if (_charCrewBonusBadge != null)
            {
                CrewSupplyStatus crewStatus = CrewSystem.GetSupplyStatus(profile);
                _charCrewBonusBadge.RemoveFromClassList("pill-ready");
                _charCrewBonusBadge.RemoveFromClassList("pill-vehicle");
                _charCrewBonusBadge.RemoveFromClassList("pill-upcoming");
                if (crewStatus == CrewSupplyStatus.Supplied)
                {
                    _charCrewBonusBadge.text = string.Format(CultureInfo.InvariantCulture, "CREW: {0} VERSORGT", mods.ActiveSuppliedCrewCount);
                    _charCrewBonusBadge.AddToClassList("pill-ready");
                }
                else if (crewStatus == CrewSupplyStatus.Undersupplied)
                {
                    _charCrewBonusBadge.text = "CREW: PAUSIERT";
                    _charCrewBonusBadge.AddToClassList("pill-vehicle");
                }
                else
                {
                    _charCrewBonusBadge.text = "CREW: 0 AKTIV";
                    _charCrewBonusBadge.AddToClassList("pill-upcoming");
                }
            }

            RenderGroupedActiveBonuses(mods);

            // 4 Discipline Tabs with live spent counters
            if (_skillTabFirearmsBtn != null)
            {
                _skillTabFirearmsBtn.text = string.Format(CultureInfo.InvariantCulture, "FEUERWAFFEN ({0})", firearmsSpent);
                _skillTabFirearmsBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.Firearms);
            }

            if (_skillTabMeleeBtn != null)
            {
                _skillTabMeleeBtn.text = string.Format(CultureInfo.InvariantCulture, "NAHKAMPF ({0})", meleeSpent);
                _skillTabMeleeBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.MeleeAndStrength);
            }

            if (_skillTabStealthBtn != null)
            {
                _skillTabStealthBtn.text = string.Format(CultureInfo.InvariantCulture, "STEALTH ({0})", stealthSpent);
                _skillTabStealthBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.StealthAndSurvival);
            }

            if (_skillTabLogisticsBtn != null)
            {
                _skillTabLogisticsBtn.text = string.Format(CultureInfo.InvariantCulture, "LOGISTIK ({0})", logisticsSpent);
                _skillTabLogisticsBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.ScavengingAndLogistics);
            }

            bool isFirearmsTab = _activeSkillDiscipline == SkillDiscipline.Firearms;
            SetVisible(_skillFirearmsFilterBar, isFirearmsTab);
            if (_activeFirearmsFilter == FirearmsSkillFilter.All)
            {
                _activeFirearmsFilter = FirearmsSkillFilter.Cqb9mm;
            }
            if (_skillFilter9mmBtn != null) _skillFilter9mmBtn.EnableInClassList("filter-pill-active", _activeFirearmsFilter == FirearmsSkillFilter.Cqb9mm);
            if (_skillFilter12gBtn != null) _skillFilter12gBtn.EnableInClassList("filter-pill-active", _activeFirearmsFilter == FirearmsSkillFilter.Shotgun12g);
            if (_skillFilter556Btn != null) _skillFilter556Btn.EnableInClassList("filter-pill-active", _activeFirearmsFilter == FirearmsSkillFilter.Carbine556);
            if (_skillFilterPrecisionBtn != null) _skillFilterPrecisionBtn.EnableInClassList("filter-pill-active", _activeFirearmsFilter == FirearmsSkillFilter.Precision);

            WeaponCatalogConfig weaponCatalog = _session != null && _session.WeaponCatalog != null
                ? _session.WeaponCatalog
                : WeaponCatalogConfig.Default();
            RenderSkillWeaponLegendBar(weaponCatalog);
            RenderSkillTree(_skillTreeContent, _activeSkillDiscipline, activeBranchSpent, profile, csCfg, weaponCatalog);
        }

        private sealed class BonusCardGroup
        {
            public readonly string Title;
            public readonly bool IsWeaponClass;
            public readonly List<BonusChipEntry> Chips = new List<BonusChipEntry>(4);
            public bool HasSkill;
            public bool HasCrew;

            public BonusCardGroup(string title, bool isWeaponClass = false)
            {
                Title = title;
                IsWeaponClass = isWeaponClass;
            }
        }

        private readonly struct BonusChipEntry
        {
            public readonly string Text;
            public readonly bool IsCrew;

            public BonusChipEntry(string text, bool isCrew)
            {
                Text = text;
                IsCrew = isCrew;
            }
        }

        private void RenderGroupedActiveBonuses(PlayerProgressionModifiers mods)
        {
            if (_charActiveBonusesList == null)
            {
                return;
            }

            _charActiveBonusesList.Clear();
            List<ActiveBonusEntry> entries = mods != null
                ? mods.BuildActiveBonusEntriesDe()
                : new List<ActiveBonusEntry>(0);
            if (entries.Count == 0)
            {
                var noneLbl = new Label("Noch keine aktiven Boni. Verteile Skillpunkte rechts oder rekrutiere Crew-Spezialisten im Tab CREW.");
                noneLbl.AddToClassList("empty-hint");
                _charActiveBonusesList.Add(noneLbl);
                return;
            }

            var groups = new List<BonusCardGroup>(entries.Count);
            var groupIndexByCategory = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < entries.Count; i++)
            {
                ActiveBonusEntry entry = entries[i];
                string normalizedSource = NormalizeBonusSourceTag(entry.SourceTag);
                bool hasSkill = normalizedSource.IndexOf("SKILL", StringComparison.Ordinal) >= 0;
                bool hasCrew = normalizedSource.IndexOf("CREW", StringComparison.Ordinal) >= 0;

                if (string.Equals(entry.CategoryDe, "Waffenklasse", StringComparison.Ordinal))
                {
                    int colonIdx = entry.TextDe != null ? entry.TextDe.IndexOf(':') : -1;
                    string title = colonIdx > 0 ? entry.TextDe.Substring(0, colonIdx).Trim() : "Waffenklasse";
                    string chipsRaw = colonIdx > 0 ? entry.TextDe.Substring(colonIdx + 1).Trim() : (entry.TextDe ?? string.Empty);

                    var weaponGroup = new BonusCardGroup(title, isWeaponClass: true)
                    {
                        HasSkill = hasSkill,
                        HasCrew = hasCrew
                    };
                    string[] parts = chipsRaw.Split(new[] { " · " }, StringSplitOptions.RemoveEmptyEntries);
                    for (int p = 0; p < parts.Length; p++)
                    {
                        string chipText = parts[p].Trim();
                        if (!string.IsNullOrEmpty(chipText))
                        {
                            weaponGroup.Chips.Add(new BonusChipEntry(chipText, hasCrew));
                        }
                    }

                    if (weaponGroup.Chips.Count > 0)
                    {
                        groups.Add(weaponGroup);
                    }
                    continue;
                }

                string categoryKey = string.IsNullOrWhiteSpace(entry.CategoryDe) ? "Allgemein" : entry.CategoryDe.Trim();
                if (!groupIndexByCategory.TryGetValue(categoryKey, out int groupIdx))
                {
                    groupIdx = groups.Count;
                    groupIndexByCategory[categoryKey] = groupIdx;
                    groups.Add(new BonusCardGroup(categoryKey));
                }

                BonusCardGroup group = groups[groupIdx];
                group.HasSkill |= hasSkill;
                group.HasCrew |= hasCrew;
                if (!string.IsNullOrWhiteSpace(entry.TextDe))
                {
                    group.Chips.Add(new BonusChipEntry(entry.TextDe.Trim(), hasCrew));
                }
            }

            bool weaponGroupHeaderAdded = false;
            for (int g = 0; g < groups.Count; g++)
            {
                BonusCardGroup group = groups[g];
                if (group.IsWeaponClass && !weaponGroupHeaderAdded)
                {
                    var groupHdr = new Label("WAFFENKLASSE");
                    groupHdr.AddToClassList("char-bonus-group-header");
                    if (g == 0)
                    {
                        groupHdr.AddToClassList("char-bonus-group-header-first");
                    }
                    _charActiveBonusesList.Add(groupHdr);
                    weaponGroupHeaderAdded = true;
                }

                var card = new VisualElement();
                card.AddToClassList("bonus-entry-card");

                var header = new VisualElement();
                header.AddToClassList("bonus-entry-header");

                var titleLbl = new Label(group.Title);
                titleLbl.AddToClassList("bonus-entry-title");
                header.Add(titleLbl);

                string badgeSource = (group.HasSkill && group.HasCrew)
                    ? "SKILL+CREW"
                    : (group.HasCrew ? "CREW" : "SKILL");
                var tagLbl = new Label(badgeSource);
                tagLbl.AddToClassList("item-status-tag");
                tagLbl.AddToClassList("char-bonus-row-tag");
                if (badgeSource == "SKILL+CREW")
                {
                    tagLbl.AddToClassList("char-bonus-tag-both");
                }
                else if (badgeSource == "CREW")
                {
                    tagLbl.AddToClassList("item-status-equipped");
                }
                header.Add(tagLbl);

                var chipsWrap = new VisualElement();
                chipsWrap.AddToClassList("bonus-chips-wrap");
                for (int c = 0; c < group.Chips.Count; c++)
                {
                    BonusChipEntry chipEntry = group.Chips[c];
                    var chipLbl = new Label(chipEntry.Text);
                    chipLbl.AddToClassList("bonus-stat-chip");
                    chipLbl.AddToClassList(chipEntry.IsCrew ? "bonus-stat-chip-crew" : "bonus-stat-chip-positive");
                    chipsWrap.Add(chipLbl);
                }

                card.Add(header);
                card.Add(chipsWrap);
                _charActiveBonusesList.Add(card);
            }
        }

        private void RenderSkillWeaponLegendBar(WeaponCatalogConfig weaponCatalog)
        {
            if (_skillWeaponLegendBar == null)
            {
                return;
            }

            _skillWeaponLegendBar.Clear();
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();

            if (_activeSkillDiscipline == SkillDiscipline.MeleeAndStrength)
            {
                AddSkillWeaponLegendRow(
                    "LEICHTE KLINGEN",
                    catalog.FormatWeaponNamesForClass(WeaponClass.MeleeLight));
                AddSkillWeaponLegendRow(
                    "SCHWERE WUCHT",
                    catalog.FormatWeaponNamesForClass(WeaponClass.MeleeHeavy));
                SetVisible(_skillWeaponLegendBar, true);
                return;
            }

            if (_activeSkillDiscipline == SkillDiscipline.Firearms)
            {
                string key;
                string weapons;
                switch (_activeFirearmsFilter)
                {
                    case FirearmsSkillFilter.Shotgun12g:
                        key = "12G SCHROT";
                        weapons = catalog.FormatWeaponNamesForClass(WeaponClass.Shotgun);
                        break;
                    case FirearmsSkillFilter.Carbine556:
                        key = "5.56 KARABINER";
                        weapons = catalog.FormatWeaponNamesForClass(WeaponClass.Carbine);
                        break;
                    case FirearmsSkillFilter.Precision:
                        key = "DMR / SNIPER";
                        weapons = catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Dmr, WeaponClass.Sniper });
                        break;
                    default:
                        key = "9MM CQB";
                        weapons = catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Pistol, WeaponClass.Smg });
                        break;
                }

                AddSkillWeaponLegendRow(key, weapons);
                SetVisible(_skillWeaponLegendBar, true);
                return;
            }

            SetVisible(_skillWeaponLegendBar, false);
        }

        private void AddSkillWeaponLegendRow(string keyLabel, string weaponNames)
        {
            if (_skillWeaponLegendBar == null || string.IsNullOrEmpty(weaponNames))
            {
                return;
            }

            var row = new VisualElement();
            row.AddToClassList("skill-weapon-legend-row");

            var keyLbl = new Label(keyLabel);
            keyLbl.AddToClassList("skill-weapon-legend-key");

            var valLbl = new Label(weaponNames);
            valLbl.AddToClassList("skill-weapon-legend-val");

            row.Add(keyLbl);
            row.Add(valLbl);
            _skillWeaponLegendBar.Add(row);
        }

        private static string NormalizeBonusSourceTag(string rawSource)
        {
            if (string.IsNullOrWhiteSpace(rawSource))
            {
                return "SKILL";
            }

            string trimmed = rawSource.Trim().ToUpperInvariant();
            if (trimmed.IndexOf("CREW", StringComparison.Ordinal) >= 0 &&
                trimmed.IndexOf("SKILL", StringComparison.Ordinal) >= 0)
            {
                return "SKILL+CREW";
            }

            if (trimmed.IndexOf("CREW", StringComparison.Ordinal) >= 0)
            {
                return "CREW";
            }

            return "SKILL";
        }

        private void RenderSkillTree(
            VisualElement container,
            SkillDiscipline discipline,
            int spentInTree,
            PlayerProfileState profile,
            CrewAndSkillsConfig csCfg,
            WeaponCatalogConfig weaponCatalog)
        {
            if (container == null)
            {
                return;
            }

            container.Clear();
            List<SkillDefinition> allSkills = csCfg.GetSkillsByDiscipline(discipline);
            var filteredSkills = new List<SkillDefinition>(allSkills.Count);
            for (int i = 0; i < allSkills.Count; i++)
            {
                SkillDefinition skill = allSkills[i];
                if (MatchesFirearmsFilter(discipline, _activeFirearmsFilter, skill))
                {
                    filteredSkills.Add(skill);
                }
            }

            if (filteredSkills.Count == 0)
            {
                var emptyLbl = new Label("Keine Fähigkeiten in diesem Filter gefunden.");
                emptyLbl.AddToClassList("empty-hint");
                container.Add(emptyLbl);
                return;
            }

            int lastNonEmptyTier = 0;
            for (int i = 0; i < filteredSkills.Count; i++)
            {
                if (filteredSkills[i].Tier > lastNonEmptyTier)
                {
                    lastNonEmptyTier = filteredSkills[i].Tier;
                }
            }

            int tierGateSpent = discipline == SkillDiscipline.Firearms && _activeFirearmsFilter != FirearmsSkillFilter.All
                ? SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, GetFirearmsFilterPathId(_activeFirearmsFilter), csCfg)
                : spentInTree;

            for (int tier = 1; tier <= 4; tier++)
            {
                var tierSkills = new List<SkillDefinition>(4);
                int minRequiredBranchPoints = int.MaxValue;
                for (int i = 0; i < filteredSkills.Count; i++)
                {
                    SkillDefinition s = filteredSkills[i];
                    if (s.Tier == tier)
                    {
                        tierSkills.Add(s);
                        if (s.RequiredBranchPoints < minRequiredBranchPoints)
                        {
                            minRequiredBranchPoints = s.RequiredBranchPoints;
                        }
                    }
                }

                if (tierSkills.Count == 0)
                {
                    continue;
                }

                if (minRequiredBranchPoints == int.MaxValue)
                {
                    minRequiredBranchPoints = 0;
                }

                bool tierUnlocked = tierGateSpent >= minRequiredBranchPoints;
                bool isCapstoneTier = tier == 4;

                var section = new VisualElement();
                section.name = string.Format(CultureInfo.InvariantCulture, "skill-tier-section-{0}", tier);
                section.AddToClassList("skill-tier-section");
                if (tier == lastNonEmptyTier)
                {
                    section.AddToClassList("skill-tier-section-last");
                }

                // Tier Header
                var header = new VisualElement();
                header.name = string.Format(CultureInfo.InvariantCulture, "skill-tier-header-{0}", tier);
                header.AddToClassList("skill-tier-header");
                if (isCapstoneTier) header.AddToClassList("skill-tier-header-capstone");
                if (!tierUnlocked) header.AddToClassList("skill-tier-header-locked");

                var headerTitle = new Label(FormatTierHeaderDe(tier, minRequiredBranchPoints, tierGateSpent, tierUnlocked));
                headerTitle.AddToClassList("skill-tier-header-title");

                var headerBadge = new Label(tierUnlocked ? "OFFEN" : "GESPERRT");
                headerBadge.AddToClassList("skill-tier-header-badge");
                if (isCapstoneTier && tierUnlocked) headerBadge.AddToClassList("skill-tier-header-badge-capstone");
                else if (!tierUnlocked) headerBadge.AddToClassList("skill-tier-header-badge-locked");

                header.Add(headerTitle);
                header.Add(headerBadge);
                section.Add(header);

                // Clean 2-column rows for guaranteed zero-overlap at 1920x1080 and 4K
                for (int i = 0; i < tierSkills.Count; i += 2)
                {
                    var row = new VisualElement();
                    row.AddToClassList("skill-tier-row");
                    if (i + 2 >= tierSkills.Count)
                    {
                        row.AddToClassList("skill-tier-row-last");
                    }

                    bool hasSecond = (i + 1) < tierSkills.Count;
                    row.Add(BuildSkillCard(tierSkills[i], profile, csCfg, weaponCatalog, tierGateSpent, isLastInRow: !hasSecond));
                    if (hasSecond)
                    {
                        row.Add(BuildSkillCard(tierSkills[i + 1], profile, csCfg, weaponCatalog, tierGateSpent, isLastInRow: true));
                    }

                    section.Add(row);
                }

                container.Add(section);
            }
        }

        private VisualElement BuildSkillCard(
            SkillDefinition skill,
            PlayerProfileState profile,
            CrewAndSkillsConfig csCfg,
            WeaponCatalogConfig weaponCatalog,
            int spentInTree,
            bool isLastInRow)
        {
            int rank = profile != null ? Math.Clamp(profile.GetSkillRank(skill.SkillId), 0, skill.MaxRank) : 0;
            int cardBranchSpent = profile != null
                ? SkillTreeSystem.GetSpentPointsForSkillBranch(profile, skill, csCfg)
                : spentInTree;
            bool isMax = rank >= skill.MaxRank;
            bool canLearn = SkillTreeSystem.CanAllocateSkill(profile, skill.SkillId, csCfg, out SkillActionFailureReason failReason, out _);
            bool isGatedLocked = !isMax && !canLearn &&
                                 (failReason == SkillActionFailureReason.InsufficientBranchPoints ||
                                  failReason == SkillActionFailureReason.PrerequisiteNotMet);

            var node = new VisualElement();
            node.name = "skill-node-" + skill.SkillId;
            node.AddToClassList("skill-node-live");
            if (isLastInRow) node.AddToClassList("skill-node-row-last");
            if (skill.IsCapstone) node.AddToClassList("skill-node-capstone");

            if (isMax) node.AddToClassList("skill-node-maxed");
            else if (rank > 0) node.AddToClassList("skill-node-invested");
            else if (canLearn) node.AddToClassList("skill-node-available");
            else if (isGatedLocked) node.AddToClassList("skill-node-locked");

            var topBlock = new VisualElement();
            var topRow = new VisualElement();
            topRow.AddToClassList("skill-node-top");

            var titleLbl = new Label(skill.DisplayName);
            titleLbl.AddToClassList("skill-title");

            var rankLbl = new Label(string.Format(CultureInfo.InvariantCulture, "{0}/{1}", rank, skill.MaxRank));
            rankLbl.name = "skill-rank-" + skill.SkillId;
            rankLbl.AddToClassList("skill-rank");

            topRow.Add(titleLbl);
            topRow.Add(rankLbl);
            topBlock.Add(topRow);

            // Path / Weapon-Class & Capstone Badges
            var badgeRow = new VisualElement();
            badgeRow.AddToClassList("skill-badge-row");
            string pathText = !string.IsNullOrWhiteSpace(skill.PathLabelDe)
                ? skill.PathLabelDe.ToUpperInvariant()
                : "GRUNDLAGEN";
            var pathBadge = new Label(pathText);
            pathBadge.AddToClassList("skill-path-badge");
            badgeRow.Add(pathBadge);

            string targetWeaponsText = SkillTreeSystem.FormatSkillTargetWeaponsDe(skill, weaponCatalog);
            if (!string.IsNullOrEmpty(targetWeaponsText))
            {
                var pathWeaponsLbl = new Label(targetWeaponsText);
                pathWeaponsLbl.AddToClassList("skill-path-weapons");
                badgeRow.Add(pathWeaponsLbl);
            }

            if (skill.IsCapstone)
            {
                var capstoneBadge = new Label("MEISTERSCHAFT");
                capstoneBadge.AddToClassList("skill-capstone-badge");
                badgeRow.Add(capstoneBadge);
            }
            topBlock.Add(badgeRow);

            // Visual rank segment bars
            var bars = new VisualElement();
            bars.AddToClassList("skill-rank-bars");
            for (int r = 0; r < skill.MaxRank; r++)
            {
                var seg = new VisualElement();
                seg.AddToClassList("skill-rank-seg");
                if (r == skill.MaxRank - 1) seg.AddToClassList("skill-rank-seg-last");
                if (r < rank)
                {
                    if (skill.IsCapstone) seg.AddToClassList("skill-rank-seg-capstone");
                    else seg.AddToClassList(isMax ? "skill-rank-seg-max" : "skill-rank-seg-on");
                }
                bars.Add(seg);
            }
            topBlock.Add(bars);

            // #179: Gray prose descriptions removed — show only title, rank, bars, and green value preview.
            string previewText;
            if (isMax)
            {
                previewText = string.Format(CultureInfo.InvariantCulture, "MAX: {0}", skill.FormatRankEffectDe(skill.MaxRank));
            }
            else if (rank > 0)
            {
                previewText = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} → {1}",
                    skill.FormatRankEffectDe(rank),
                    skill.FormatRankEffectDe(rank + 1));
            }
            else
            {
                previewText = skill.FormatRankEffectDe(1);
            }

            var effectLbl = new Label(previewText);
            effectLbl.name = "skill-preview-" + skill.SkillId;
            effectLbl.AddToClassList("skill-effect-meta");
            if (skill.IsCapstone) effectLbl.AddToClassList("skill-effect-meta-capstone");
            topBlock.Add(effectLbl);

            string capturedSkillId = skill.SkillId;
            var learnBtn = new Button(() =>
            {
                EmitClickFeedback();
                SkillAllocateRequested?.Invoke(capturedSkillId);
            });
            learnBtn.name = "skill-learn-" + skill.SkillId;
            learnBtn.AddToClassList("secondary-button");
            learnBtn.AddToClassList("skill-learn-btn");
            if (isMax)
            {
                learnBtn.text = string.Format(CultureInfo.InvariantCulture, "MAX ({0}/{0})", skill.MaxRank);
            }
            else if (canLearn)
            {
                learnBtn.text = string.Format(CultureInfo.InvariantCulture, "+ LERNEN (RANG {0})", rank + 1);
                learnBtn.AddToClassList(skill.IsCapstone ? "skill-learn-btn-capstone" : "station-upgrade-btn-ready");
            }
            else if (failReason == SkillActionFailureReason.InsufficientBranchPoints)
            {
                learnBtn.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "AB {0} PKT IM BAUM ({1}/{0})",
                    skill.RequiredBranchPoints,
                    cardBranchSpent);
            }
            else if (failReason == SkillActionFailureReason.PrerequisiteNotMet)
            {
                SkillDefinition prereq = csCfg.FindSkillById(skill.PrerequisiteSkillId);
                string prereqName = prereq != null ? prereq.DisplayName : skill.PrerequisiteSkillId;
                int prereqRank = profile != null ? profile.GetSkillRank(skill.PrerequisiteSkillId) : 0;
                learnBtn.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BENÖTIGT: {0} ({1}/{2})",
                    prereqName,
                    prereqRank,
                    skill.PrerequisiteMinRank);
            }
            else
            {
                learnBtn.text = "KEINE SKILLPUNKTE";
            }
            learnBtn.SetEnabled(canLearn);

            node.Add(topBlock);
            node.Add(learnBtn);
            return node;
        }

        private static string GetFirearmsFilterPathId(FirearmsSkillFilter filter)
        {
            return filter switch
            {
                FirearmsSkillFilter.Cqb9mm => "cqb_9mm",
                FirearmsSkillFilter.Shotgun12g => "shotgun_12g",
                FirearmsSkillFilter.Carbine556 => "carbine_556",
                FirearmsSkillFilter.Precision => "precision_762_308",
                _ => SkillTreeSystem.FirearmsBasePathId
            };
        }

        private static bool MatchesFirearmsFilter(SkillDiscipline discipline, FirearmsSkillFilter filter, SkillDefinition skill)
        {
            if (discipline != SkillDiscipline.Firearms || filter == FirearmsSkillFilter.All)
            {
                return true;
            }

            if (string.Equals(skill.PathId, "base", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return filter switch
            {
                FirearmsSkillFilter.Cqb9mm => string.Equals(skill.PathId, "cqb_9mm", StringComparison.OrdinalIgnoreCase),
                FirearmsSkillFilter.Shotgun12g => string.Equals(skill.PathId, "shotgun_12g", StringComparison.OrdinalIgnoreCase),
                FirearmsSkillFilter.Carbine556 => string.Equals(skill.PathId, "carbine_556", StringComparison.OrdinalIgnoreCase),
                FirearmsSkillFilter.Precision => string.Equals(skill.PathId, "precision_762_308", StringComparison.OrdinalIgnoreCase),
                _ => true
            };
        }

        private static string FormatTierHeaderDe(int tier, int requiredPoints, int spentInTree, bool unlocked)
        {
            string tierName = tier switch
            {
                1 => "TIER I · GRUNDLAGEN",
                2 => "TIER II · SPEZIALISIERUNG",
                3 => "TIER III · VERTIEFUNG",
                4 => "TIER IV · MEISTERSCHAFT",
                _ => string.Format(CultureInfo.InvariantCulture, "TIER {0}", tier)
            };

            if (requiredPoints <= 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} (FREIGESCHALTET)", tierName);
            }

            return unlocked
                ? string.Format(CultureInfo.InvariantCulture, "{0} · AB {1} PKT ({2}/{1} · OFFEN)", tierName, requiredPoints, spentInTree)
                : string.Format(CultureInfo.InvariantCulture, "{0} · AB {1} PKT ({2}/{1})", tierName, requiredPoints, spentInTree);
        }

        private void RenderCoopView()
        {
            if (Root == null)
            {
                return;
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            string localName = active != null ? active.DisplayName : "Überlebender";
            int localXp = _session != null ? _session.Profile.Xp : (active != null ? active.Xp : 0);
            CrewAndSkillsConfig coopSkillsCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            int localLevel = coopSkillsCfg.ComputePlayerLevel(localXp);
            int localRaids = _session != null ? _session.Profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            bool localInfected = IsCurrentlyInfected();
            // #199: Co-op Active Loadout displays Slot 1 & Slot 2 weapons (plus Fäuste fallback note if 2 firearms).
            ItemsAndLoadoutsConfig coopItemsCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState coopProfile = _session != null ? _session.Profile : null;
            WeaponCatalogConfig coopWCat = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
            string coopSlot1Id = coopProfile != null ? coopProfile.SelectedSlot1WeaponId : coopItemsCfg.MeleeWeaponId;
            string coopSlot2Id = coopProfile != null ? coopProfile.SelectedSlot2WeaponId : coopItemsCfg.FirearmWeaponId;
            bool hasSlot1Owned = _takeMelee && !string.IsNullOrWhiteSpace(coopSlot1Id) && (coopProfile == null || coopProfile.Stash.GetCount(coopSlot1Id) > 0);
            bool hasSlot2Owned = _takeFirearm && !string.IsNullOrWhiteSpace(coopSlot2Id) && (coopProfile == null || coopProfile.Stash.GetCount(coopSlot2Id) > 0);
            bool s1Gun = hasSlot1Owned && coopWCat.TryGetWeapon(coopSlot1Id, out WeaponDefinition cd1) && cd1.Slot == ActiveWeaponSlot.Firearm;
            bool s2Gun = hasSlot2Owned && coopWCat.TryGetWeapon(coopSlot2Id, out WeaponDefinition cd2) && cd2.Slot == ActiveWeaponSlot.Firearm;
            string s1Line = hasSlot1Owned
                ? (s1Gun && coopProfile != null && coopProfile.EquippedSlot1Attachments != WeaponAttachmentFlags.None
                    ? $"{WeaponUiFormatter.GetWeaponDisplayName(coopSlot1Id, coopItemsCfg)} {WeaponUiFormatter.FormatAttachmentBadgesSummary(coopProfile.EquippedSlot1Attachments)}"
                    : WeaponUiFormatter.GetWeaponDisplayName(coopSlot1Id, coopItemsCfg))
                : "Leer";
            string s2Line = hasSlot2Owned
                ? (s2Gun && coopProfile != null && coopProfile.EquippedSlot2Attachments != WeaponAttachmentFlags.None
                    ? $"{WeaponUiFormatter.GetWeaponDisplayName(coopSlot2Id, coopItemsCfg)} {WeaponUiFormatter.FormatAttachmentBadgesSummary(coopProfile.EquippedSlot2Attachments)}"
                    : WeaponUiFormatter.GetWeaponDisplayName(coopSlot2Id, coopItemsCfg))
                : "Leer";
            string localLoadout = (s1Gun && s2Gun)
                ? $"{s1Line}\n{s2Line}\nFäuste [3]"
                : $"{s1Line}\n{s2Line}";

            CoopLobbyState lobby = _coopLobbyState;
            bool isHost = lobby != null && lobby.IsHost;
            bool isClient = lobby != null && lobby.IsClient;
            bool isActive = isHost || isClient;
            bool isConnecting = _coopIsConnectingOrPending || (lobby != null && lobby.ConnectionPhase == CoopConnectionPhase.Connecting);
            bool isSteamSession = isActive && lobby.TransportMode == CoopTransportMode.SteamP2pLobby;
            bool isSteamModeSelected = _coopPreferredTransportMode == CoopTransportMode.SteamP2pLobby && _coopSteamAvailable;
            int memberCount = isActive ? lobby.MemberCount : 1;

            if (_coopModePill != null)
            {
                _coopModePill.RemoveFromClassList("micro-pill-moss");
                _coopModePill.RemoveFromClassList("micro-pill-amber");
                if (isHost)
                {
                    _coopModePill.text = isSteamSession
                        ? "HOST AKTIV · STEAM"
                        : string.Format(CultureInfo.InvariantCulture, "HOST AKTIV · PORT {0}", lobby.EndpointPort);
                    _coopModePill.AddToClassList("micro-pill-moss");
                }
                else if (isConnecting)
                {
                    _coopModePill.text = isSteamModeSelected || isSteamSession
                        ? "VERBINDE · STEAM-SERVER"
                        : string.Format(CultureInfo.InvariantCulture, "VERBINDE · {0}:{1}", lobby != null ? lobby.EndpointAddress : "127.0.0.1", lobby != null ? lobby.EndpointPort : CoopLobbyState.DefaultPort);
                    _coopModePill.AddToClassList("micro-pill-amber");
                }
                else if (isClient)
                {
                    _coopModePill.text = isSteamSession
                        ? "CLIENT · STEAM"
                        : string.Format(CultureInfo.InvariantCulture, "CLIENT · {0}:{1}", lobby.EndpointAddress, lobby.EndpointPort);
                    _coopModePill.AddToClassList("micro-pill-amber");
                }
                else
                {
                    _coopModePill.text = "MODUS: SOLO";
                }
            }

            if (_coopPlayerCountPill != null)
            {
                _coopPlayerCountPill.text = string.Format(CultureInfo.InvariantCulture, "{0} / 4 SPIELER", memberCount);
            }

            if (_coopTransportPill != null)
            {
                _coopTransportPill.text = _coopTransportStatusText.ToUpperInvariant();
                _coopTransportPill.RemoveFromClassList("micro-pill-moss");
                _coopTransportPill.RemoveFromClassList("micro-pill-amber");
                _coopTransportPill.AddToClassList(_coopSteamAvailable ? "micro-pill-moss" : "micro-pill-amber");
            }

            if (_coopRelayPill != null)
            {
                _coopRelayPill.RemoveFromClassList("micro-pill-moss");
                _coopRelayPill.RemoveFromClassList("micro-pill-amber");
                if (_coopSteamAvailable && _coopSteamRelayReady)
                {
                    _coopRelayPill.text = "VALVE SDR VERBUNDEN";
                    _coopRelayPill.AddToClassList("micro-pill-moss");
                }
                else if (_coopSteamAvailable)
                {
                    _coopRelayPill.text = "VALVE SDR VERBINDET...";
                    _coopRelayPill.AddToClassList("micro-pill-amber");
                }
                else
                {
                    _coopRelayPill.text = "DIREKTVERBINDUNG";
                }
            }

            if (_coopTransportSteamBtn != null)
            {
                _coopTransportSteamBtn.RemoveFromClassList("coop-mode-switch-active");
                if (isSteamModeSelected)
                {
                    _coopTransportSteamBtn.AddToClassList("coop-mode-switch-active");
                }

                _coopTransportSteamBtn.SetEnabled(!isActive && !isConnecting);
            }

            if (_coopTransportLanBtn != null)
            {
                _coopTransportLanBtn.RemoveFromClassList("coop-mode-switch-active");
                _coopTransportLanBtn.RemoveFromClassList("coop-mode-switch-active-lan");
                if (!isSteamModeSelected)
                {
                    _coopTransportLanBtn.AddToClassList("coop-mode-switch-active-lan");
                }

                _coopTransportLanBtn.SetEnabled(!isActive && !isConnecting);
            }

            if (_coopSteamDetailLabel != null)
            {
                _coopSteamDetailLabel.text = _coopSteamDetailText;
            }

            SetVisible(_coopConnectingStrip, isConnecting);
            if (_coopConnectingLabel != null && isConnecting)
            {
                _coopConnectingLabel.text = isSteamModeSelected || isSteamSession
                    ? "VERBINDE ÜBER STEAM-SERVER..."
                    : "VERBINDE MIT HOST...";
            }

            bool showCoopFeedback = !string.IsNullOrWhiteSpace(_coopFeedbackMessage);
            SetVisible(_coopFeedbackBanner, showCoopFeedback);
            if (showCoopFeedback)
            {
                RenderFeedbackBanner(_coopFeedbackBanner, _coopFeedbackText, _coopFeedbackMessage, _coopFeedbackIsWarning);
            }

            SetVisible(_coopHostPortGroup, !isSteamModeSelected);
            SetVisible(_coopJoinPortGroup, !isSteamModeSelected);
            SetVisible(_coopHostStartButton, !isActive && !isConnecting);
            SetVisible(_coopSessionStopButton, isActive && !isConnecting);

            if (_coopHostStartButton != null)
            {
                _coopHostStartButton.text = isSteamModeSelected ? "STEAM-LOBBY HOSTEN" : "LOBBY HOSTEN";
            }

            if (_coopJoinInputCaption != null)
            {
                _coopJoinInputCaption.text = isSteamModeSelected ? "INVITE-LINK" : "IP / CODE";
            }

            if (_coopJoinIpInput != null && (!_coopJoinInputSyncedForSteam.HasValue || _coopJoinInputSyncedForSteam.Value != isSteamModeSelected))
            {
                string currentVal = _coopJoinIpInput.value != null ? _coopJoinIpInput.value.Trim() : string.Empty;
                if (isSteamModeSelected && string.Equals(currentVal, CoopLobbyState.DefaultAddress, StringComparison.Ordinal))
                {
                    _coopJoinIpInput.SetValueWithoutNotify(string.Empty);
                }
                else if (!isSteamModeSelected && string.IsNullOrEmpty(currentVal))
                {
                    _coopJoinIpInput.SetValueWithoutNotify(CoopLobbyState.DefaultAddress);
                }

                _coopJoinInputSyncedForSteam = isSteamModeSelected;
            }

            if (_coopInviteButton != null)
            {
                _coopInviteButton.text = _coopSteamAvailable ? "STEAM-FREUNDE EINLADEN" : "FREUNDE EINLADEN";
                _coopInviteButton.SetEnabled(isHost || _coopSteamAvailable);
            }

            if (_coopCopyTokenButton != null)
            {
                bool hasToken = isActive && (!string.IsNullOrWhiteSpace(_coopActiveInviteToken) || lobby.ActiveInvite.IsValid);
                _coopCopyTokenButton.SetEnabled(hasToken);
            }

            if (_coopSessionStopButton != null)
            {
                _coopSessionStopButton.text = isHost ? "LOBBY BEENDEN" : "TRENNEN";
            }

            if (_coopJoinButton != null)
            {
                _coopJoinButton.SetEnabled(!isActive && !isConnecting);
            }
            if (_coopHostPortInput != null)
            {
                _coopHostPortInput.SetEnabled(!isActive && !isConnecting);
            }
            if (_coopJoinIpInput != null)
            {
                _coopJoinIpInput.SetEnabled(!isActive && !isConnecting);
            }
            if (_coopJoinPortInput != null)
            {
                _coopJoinPortInput.SetEnabled(!isActive && !isConnecting);
            }

            // Render active Steam Friends Lobbies / Online Friends strip
            RenderCoopFriendLobbiesList(isActive, isConnecting);

            // Build dynamic 4-player squad cards
            if (_coopSlotsRow != null)
            {
                _coopSlotsRow.Clear();
                for (int slot = 0; slot < CoopLobbyState.MaxPlayers; slot++)
                {
                    CoopLobbyMember member = isActive ? lobby.GetSlot(slot) : null;
                    if (!isActive && slot == 0)
                    {
                        member = new CoopLobbyMember(
                            0,
                            0UL,
                            isHost: true,
                            new CoopJoinRequest(localName, localLevel, localXp, localRaids, localLoadout, localInfected),
                            isReady: !localInfected);
                    }

                    var card = new VisualElement { name = string.Format(CultureInfo.InvariantCulture, "coop-slot-{0}", slot) };
                    card.AddToClassList("coop-slot");
                    if (slot == CoopLobbyState.MaxPlayers - 1)
                    {
                        card.AddToClassList("coop-slot-last");
                    }

                    var header = new VisualElement();
                    header.AddToClassList("coop-slot-header");
                    var slotNum = new Label(string.Format(CultureInfo.InvariantCulture, "PLATZ 0{0}", slot + 1));
                    slotNum.AddToClassList("micro-label");
                    header.Add(slotNum);

                    if (member != null)
                    {
                        // #180: Host ready state turns green just like ready teammates (and amber when waiting).
                        if (member.IsInfectedInHub)
                        {
                            card.AddToClassList("coop-slot-infected");
                        }
                        else if (member.IsReady)
                        {
                            card.AddToClassList(member.IsHost ? "coop-slot-host-ready" : "coop-slot-client-ready");
                        }
                        else
                        {
                            card.AddToClassList(member.IsHost ? "coop-slot-host" : "coop-slot-client-waiting");
                        }

                        string pillText;
                        string pillClass;
                        if (member.IsInfectedInHub)
                        {
                            pillText = member.IsHost ? "HOST · INFIZIERT" : "INFIZIERT";
                            pillClass = "pill-vehicle";
                        }
                        else if (member.IsHost)
                        {
                            pillText = member.IsReady ? "HOST · BEREIT" : "HOST · WARTET";
                            pillClass = member.IsReady ? "pill-ready" : "pill-upcoming";
                        }
                        else
                        {
                            pillText = member.IsReady ? "MITSPIELER · BEREIT" : "WARTET";
                            pillClass = member.IsReady ? "pill-ready" : "pill-upcoming";
                        }

                        var statusPill = new Label(pillText) { name = string.Format(CultureInfo.InvariantCulture, "coop-slot-status-{0}", slot) };
                        statusPill.AddToClassList("status-pill");
                        statusPill.AddToClassList(pillClass);
                        header.Add(statusPill);
                        card.Add(header);

                        var nameLbl = new Label(member.DisplayName.ToUpperInvariant())
                        {
                            name = slot == 0 ? "coop-host-name" : string.Format(CultureInfo.InvariantCulture, "coop-member-name-{0}", slot)
                        };
                        nameLbl.AddToClassList("coop-player-name");
                        card.Add(nameLbl);

                        var statsLbl = new Label(string.Format(
                            CultureInfo.InvariantCulture,
                            "Stufe {0} · {1} XP · {2} Raids",
                            member.PlayerLevel,
                            member.Xp,
                            member.RaidsCompleted))
                        {
                            name = slot == 0 ? "coop-host-stats" : string.Format(CultureInfo.InvariantCulture, "coop-member-stats-{0}", slot)
                        };
                        statsLbl.AddToClassList("coop-player-meta");
                        card.Add(statsLbl);

                        var loadoutBox = new VisualElement();
                        loadoutBox.AddToClassList("coop-loadout-box");
                        var loadoutEyebrow = new Label("AKTIVES LOADOUT");
                        loadoutEyebrow.AddToClassList("micro-label");
                        var loadoutTxt = new Label(member.LoadoutSummary)
                        {
                            name = slot == 0 ? "coop-host-loadout" : string.Format(CultureInfo.InvariantCulture, "coop-member-loadout-{0}", slot)
                        };
                        loadoutTxt.AddToClassList("coop-loadout-text");
                        loadoutBox.Add(loadoutEyebrow);
                        loadoutBox.Add(loadoutTxt);
                        card.Add(loadoutBox);

                        if (isHost && !member.IsHost)
                        {
                            ulong targetId = member.ClientId;
                            var kickBtn = new Button(() =>
                            {
                                EmitClickFeedback();
                                CoopKickRequested?.Invoke(targetId);
                            })
                            {
                                name = string.Format(CultureInfo.InvariantCulture, "coop-kick-btn-{0}", slot),
                                text = "ENTFERNEN"
                            };
                            kickBtn.AddToClassList("danger-button");
                            kickBtn.AddToClassList("coop-kick-btn");
                            card.Add(kickBtn);
                        }
                        else
                        {
                            var foot = new Label(member.IsHost
                                ? "Gruppenleiter (synchronisiert Sitzung & Gegner)."
                                : "Eigener Überlebender, Stash & Secure Container.");
                            foot.AddToClassList("coop-footnote");
                            card.Add(foot);
                        }
                    }
                    else
                    {
                        card.AddToClassList("coop-slot-empty");
                        var openPill = new Label("OFFEN");
                        openPill.AddToClassList("status-pill");
                        openPill.AddToClassList("pill-upcoming");
                        header.Add(openPill);
                        card.Add(header);

                        var title = new Label("FREUND EINLADEN");
                        title.AddToClassList("coop-empty-title");
                        card.Add(title);

                        string descText;
                        if (isHost && isSteamSession)
                        {
                            descText = "Wähle oben einen Online-Freund (EINLADEN) oder kopiere den Einladungs-Link (kein Port-Forwarding).";
                        }
                        else if (isHost)
                        {
                            descText = string.Format(CultureInfo.InvariantCulture, "Beitritt über Host-IP & Port {0}. Sichtbarer 3D-Survivor im Raid.", lobby.EndpointPort);
                        }
                        else if (isSteamModeSelected)
                        {
                            descText = "Starte oben eine Steam-Lobby, damit bis zu 3 Steam-Freunde ohne Port-Forwarding beitreten können.";
                        }
                        else
                        {
                            descText = "Starte oben eine Lobby, damit bis zu 3 Freunde per Steam-Einladung oder IP & Port beitreten können.";
                        }

                        var desc = new Label(descText);
                        desc.AddToClassList("coop-empty-desc");
                        card.Add(desc);
                    }

                    _coopSlotsRow.Add(card);
                }
            }

            // Synchronized Host Mission Footer
            SectorCatalogConfig secCatalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            string effectiveSectorId = isActive && !string.IsNullOrWhiteSpace(lobby.SelectedSectorId)
                ? lobby.SelectedSectorId
                : _selectedSectorId;
            SectorDefinition sec = secCatalog.FindById(effectiveSectorId) ?? secCatalog.Sectors[0];
            RaidTimeOfDayPreset effectiveTod = isActive ? lobby.SelectedTimeOfDay : _timeOfDayPreset;

            if (_coopMissionSectorValue != null)
            {
                _coopMissionSectorValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1}",
                    sec.Code,
                    sec.DisplayName.ToUpperInvariant());
            }

            if (_coopMissionTodValue != null)
            {
                _coopMissionTodValue.text = effectiveTod == RaidTimeOfDayPreset.QuarantineNight
                    ? "QUARANTÄNE-NACHT"
                    : "SPÄTHERBST-TAG";
            }

            if (_coopReadyToggleButton != null)
            {
                CoopLobbyMember localMember = isActive ? lobby.FindMemberByClientId(lobby.LocalClientId) : null;
                bool localReady = localMember != null && localMember.IsReady;
                _coopReadyToggleButton.SetEnabled(isActive && !localInfected);
                _coopReadyToggleButton.text = !isActive
                    ? "BEREIT"
                    : (localReady ? "BEREIT ✓" : "NICHT BEREIT");
            }

            if (_coopDeployButton != null)
            {
                SectorDeployCheck secCheck = EvaluateCurrentSectorDeployment();
                if (isHost)
                {
                    CoopStartCheck startCheck = lobby.EvaluateStartCoopRaid(lobby.HostClientId, secCheck);
                    _coopDeployButton.SetEnabled(startCheck.CanStart);
                    _coopDeployButton.text = startCheck.CanStart ? "TRUPP-EINSATZ STARTEN" : "TRUPP NOCH NICHT BEREIT";
                }
                else if (isClient)
                {
                    _coopDeployButton.SetEnabled(false);
                    _coopDeployButton.text = "WARTE AUF HOST-START";
                }
                else
                {
                    // Issue #13: Solo deploys exclusively via the EINSATZ tab — never start solo from CO-OP tab!
                    _coopDeployButton.SetEnabled(false);
                    _coopDeployButton.text = "TRUPP-EINSATZ (LOBBY NÖTIG)";
                }
            }
        }

        public static bool CanRefreshSteamFriendsStrip(
            bool steamAvailable,
            bool isSessionActive,
            bool isHostingSteamLobby,
            bool isConnecting)
        {
            return steamAvailable && !isConnecting && (!isSessionActive || isHostingSteamLobby);
        }

        public static bool EvaluateSteamFriendInviteState(
            bool steamAvailable,
            bool isHostingSteamLobby,
            bool isConnecting,
            bool isRaidInProgress,
            int currentMemberCount,
            int maxPlayers,
            ulong friendSteamId,
            out string buttonLabel)
        {
            if (!steamAvailable || !isHostingSteamLobby || isConnecting || friendSteamId == 0UL)
            {
                buttonLabel = "EINLADEN";
                return false;
            }

            if (isRaidInProgress)
            {
                buttonLabel = "IM RAID";
                return false;
            }

            if (currentMemberCount >= Math.Max(1, maxPlayers))
            {
                buttonLabel = "VOLL";
                return false;
            }

            buttonLabel = "EINLADEN";
            return true;
        }

        private void RenderCoopFriendLobbiesList(bool isSessionActive, bool isConnecting)
        {
            bool isBusyForLobbyJoin = isSessionActive || isConnecting;
            bool hostingSteamLobby = _coopLobbyState != null &&
                                     _coopLobbyState.IsLobbyActive &&
                                     _coopLobbyState.IsHost &&
                                     _coopLobbyState.TransportMode == CoopTransportMode.SteamP2pLobby;

            if (_coopFriendsCountPill != null)
            {
                if (hostingSteamLobby && _coopSteamAvailable)
                {
                    _coopFriendsCountPill.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} FREUNDE ONLINE",
                        _coopOnlineSteamFriends.Count);
                }
                else
                {
                    int openCount = 0;
                    for (int i = 0; i < _coopFriendLobbies.Count; i++)
                    {
                        if (_coopFriendLobbies[i].CanJoin)
                        {
                            openCount++;
                        }
                    }

                    _coopFriendsCountPill.text = openCount == _coopFriendLobbies.Count
                        ? string.Format(CultureInfo.InvariantCulture, "{0} OFFEN", openCount)
                        : string.Format(CultureInfo.InvariantCulture, "{0} OFFEN · {1} AKTIV", openCount, _coopFriendLobbies.Count);
                }
            }

            if (_coopFriendsRefreshButton != null)
            {
                _coopFriendsRefreshButton.SetEnabled(
                    CanRefreshSteamFriendsStrip(_coopSteamAvailable, isSessionActive, hostingSteamLobby, isConnecting));
            }

            if (_coopFriendsList == null)
            {
                return;
            }

            _coopFriendsList.Clear();

            if (!_coopSteamAvailable)
            {
                var offlineHint = new Label("Steam-Client nicht aktiv — starte Steam für die automatische Freunde-Lobby-Liste oder nutze rechts DIREKT-IP / LAN.");
                offlineHint.name = "coop-friends-empty-label";
                offlineHint.AddToClassList("coop-friends-empty");
                _coopFriendsList.Add(offlineHint);
                return;
            }

            // Issue #19 / #136: While hosting a Steam Lobby, surface online Steam friends directly for 1-click
            // SteamMatchmaking.InviteUserToLobby / InviteUserToGame invitations (works cleanly even when Shift+Tab
            // Overlay isn't injected!). Never disable invites just because the host lobby itself is active.
            if (hostingSteamLobby)
            {
                if (_coopOnlineSteamFriends.Count == 0)
                {
                    var noFriendsHint = new Label("Keine Steam-Freunde online gefunden — klicke AKTUALISIEREN oder kopiere oben den Einladungs-Link.");
                    noFriendsHint.name = "coop-friends-empty-label";
                    noFriendsHint.AddToClassList("coop-friends-empty");
                    _coopFriendsList.Add(noFriendsHint);
                    return;
                }

                for (int i = 0; i < _coopOnlineSteamFriends.Count; i++)
                {
                    CoopSteamFriendInfo friend = _coopOnlineSteamFriends[i];
                    var card = new VisualElement
                    {
                        name = string.Format(CultureInfo.InvariantCulture, "coop-steam-friend-card-{0}", friend.SteamId)
                    };
                    card.AddToClassList("coop-friend-card");

                    var meta = new VisualElement();
                    meta.AddToClassList("coop-friend-meta");
                    var friendNameLbl = new Label(friend.PersonaName.ToUpperInvariant());
                    friendNameLbl.AddToClassList("coop-friend-name");

                    string statusText = friend.IsPlayingSameGame
                        ? "IM SPIEL (ZSE)"
                        : (friend.IsInGame ? "IM SPIEL" : "ONLINE");
                    var subLbl = new Label(statusText);
                    subLbl.AddToClassList("coop-friend-sub");

                    meta.Add(friendNameLbl);
                    meta.Add(subLbl);
                    card.Add(meta);

                    bool canInvite = EvaluateSteamFriendInviteState(
                        _coopSteamAvailable,
                        hostingSteamLobby,
                        isConnecting,
                        _coopLobbyState.IsRaidInProgress,
                        _coopLobbyState.MemberCount,
                        CoopLobbyState.MaxPlayers,
                        friend.SteamId,
                        out string inviteLabel);

                    CoopSteamFriendInfo capturedFriend = friend;
                    var inviteBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CoopInviteSteamFriendRequested?.Invoke(capturedFriend);
                    })
                    {
                        name = string.Format(CultureInfo.InvariantCulture, "coop-steam-friend-invite-{0}", friend.SteamId),
                        text = inviteLabel
                    };
                    inviteBtn.AddToClassList("secondary-button");
                    inviteBtn.AddToClassList("coop-friend-join-btn");
                    inviteBtn.SetEnabled(canInvite);
                    card.Add(inviteBtn);

                    _coopFriendsList.Add(card);
                }

                return;
            }

            if (_coopFriendLobbies.Count == 0)
            {
                var emptyHint = new Label("Keine offenen Steam-Freunde-Lobbies gefunden — klicke AKTUALISIEREN oder gib oben einen Steam-Einladungs-Link ein.");
                emptyHint.name = "coop-friends-empty-label";
                emptyHint.AddToClassList("coop-friends-empty");
                _coopFriendsList.Add(emptyHint);
                return;
            }

            SectorCatalogConfig secCatalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            for (int i = 0; i < _coopFriendLobbies.Count; i++)
            {
                CoopFriendLobbyInfo info = _coopFriendLobbies[i];
                SectorDefinition sec = secCatalog.FindById(info.SectorId);
                string secLabel = sec != null ? sec.DisplayName : info.SectorId;

                var card = new VisualElement
                {
                    name = string.Format(CultureInfo.InvariantCulture, "coop-friend-card-{0}", info.LobbyId)
                };
                card.AddToClassList("coop-friend-card");
                if (!info.CanJoin)
                {
                    card.AddToClassList("coop-friend-card-busy");
                }

                var meta = new VisualElement();
                meta.AddToClassList("coop-friend-meta");
                var hostNameLbl = new Label(info.HostPersonaName.ToUpperInvariant());
                hostNameLbl.AddToClassList("coop-friend-name");

                string stateSuffix = info.InRaid
                    ? "IM RAID"
                    : (info.CurrentPlayers >= info.MaxPlayers ? "VOLL" : "OFFEN");
                var subLbl = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1}/{2} · {3}",
                    secLabel,
                    info.CurrentPlayers,
                    info.MaxPlayers,
                    stateSuffix));
                subLbl.AddToClassList("coop-friend-sub");

                meta.Add(hostNameLbl);
                meta.Add(subLbl);
                card.Add(meta);

                CoopFriendLobbyInfo capturedInfo = info;
                var joinBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    CoopJoinFriendLobbyRequested?.Invoke(capturedInfo);
                })
                {
                    name = string.Format(CultureInfo.InvariantCulture, "coop-friend-join-{0}", info.LobbyId),
                    text = info.CanJoin ? "BEITRETEN" : stateSuffix
                };
                joinBtn.AddToClassList("secondary-button");
                joinBtn.AddToClassList("coop-friend-join-btn");
                joinBtn.SetEnabled(info.CanJoin && !isBusyForLobbyJoin);
                card.Add(joinBtn);

                _coopFriendsList.Add(card);
            }
        }

    }
}
