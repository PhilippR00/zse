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
            RenderFeedbackBanner(_crewFeedbackBanner, _crewFeedbackText, feedbackMsg, feedbackWarn);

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

                var titleStack = new VisualElement();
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

            // 6th Slot in 3x2 grid: Active Crew Bonuses & Supply Protocol Summary
            var summaryCard = new VisualElement();
            summaryCard.name = "crew-summary-card";
            summaryCard.AddToClassList("crew-card-live");
            summaryCard.AddToClassList("crew-card-summary");
            summaryCard.AddToClassList("crew-card-last");

            var sumHeader = new VisualElement();
            sumHeader.AddToClassList("module-card-top");
            var sumTitleStack = new VisualElement();
            var sumEye = new Label("BUNKER-PROTOKOLL // LIVE");
            sumEye.AddToClassList("crew-role-eyebrow");
            var sumTitle = new Label("AKTIVE CREW-BONI");
            sumTitle.AddToClassList("crew-role-name");
            sumTitleStack.Add(sumEye);
            sumTitleStack.Add(sumTitle);

            var sumPill = new Label();
            sumPill.AddToClassList("status-pill");
            sumPill.AddToClassList("status-pill-last");
            if (supplyStatus == CrewSupplyStatus.Supplied)
            {
                sumPill.text = "BONI AKTIV";
                sumPill.AddToClassList("pill-ready");
            }
            else if (supplyStatus == CrewSupplyStatus.Undersupplied)
            {
                sumPill.text = "PAUSIERT";
                sumPill.AddToClassList("pill-vehicle");
            }
            else
            {
                sumPill.text = "INAKTIV";
                sumPill.AddToClassList("pill-upcoming");
            }

            sumHeader.Add(sumTitleStack);
            sumHeader.Add(sumPill);
            summaryCard.Add(sumHeader);

            var sumList = new VisualElement();
            sumList.AddToClassList("crew-summary-list");
            if (activeCount == 0)
            {
                var emptyLine = new Label("Noch keine Spezialisten rekrutiert. Rekrutierte NPCs bleiben dauerhaft im Bunker (kein Permadeath) und unterstützen dich im Hub & Raid.");
                emptyLine.AddToClassList("crew-role-desc");
                sumList.Add(emptyLine);
            }
            else if (isUndersupplied)
            {
                var warnLine = new Label("Alle Crew-Boni pausiert! Deine Spezialisten bleiben im Bunker — klicke oben auf NACHVERSORGEN, sobald genug Konserven & Wasser im Stash sind.");
                warnLine.AddToClassList("crew-summary-line");
                warnLine.AddToClassList("crew-summary-line-warn");
                sumList.Add(warnLine);
            }
            else
            {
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
            var sumFoot = new Label("MAX. 4 PLÄTZE · VERBRAUCH NACH JEDEM RAID");
            sumFoot.AddToClassList("crew-cost");
            summaryCard.Add(sumFoot);
            _crewRolesRowBottom.Add(summaryCard);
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

            int xpStep = csCfg.XpPerPlayerLevel > 0 ? csCfg.XpPerPlayerLevel : 500;
            int level = csCfg.ComputePlayerLevel(xp);
            int xpIntoLevel = xp % xpStep;
            float xpPercent = (xpIntoLevel / (float)xpStep) * 100f;

            if (_charProfileName != null) _charProfileName.text = displayName.ToUpperInvariant();
            if (_charLevelLabel != null)
            {
                _charLevelLabel.text = string.Format(CultureInfo.InvariantCulture, "STUFE {0} · VORSTADT-ÜBERLEBENDER", level);
            }

            if (_charXpDetail != null)
            {
                _charXpDetail.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1} XP", xpIntoLevel, xpStep);
            }

            if (_charXpBarFill != null)
            {
                _charXpBarFill.style.width = Length.Percent(Math.Clamp(xpPercent, 2f, 100f));
            }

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

            if (_charSkillPointsPill != null)
            {
                _charSkillPointsPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "FREIE PUNKTE: {0} ({1} VERTEILT)",
                    sp.AvailablePoints,
                    sp.SpentPoints);
            }

            if (_charRespecButton != null)
            {
                bool canRespec = SkillTreeSystem.CanRespecSkills(profile, csCfg, out _, out _);
                _charRespecButton.text = string.Format(CultureInfo.InvariantCulture, "ZURÜCKSETZEN ({0} CR)", csCfg.RespecCostCredits);
                _charRespecButton.SetEnabled(canRespec);
            }

            RenderFeedbackBanner(_charFeedbackBanner, _charFeedbackText, _characterFeedbackMessage, _characterFeedbackIsWarning);

            // Live Combined Active Bonuses (Crew + Skills) on Left Dossier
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

            if (_charActiveBonusesList != null)
            {
                _charActiveBonusesList.Clear();
                List<string> bonusLines = mods.BuildActiveBonusSummaryLinesDe();
                if (bonusLines.Count == 0)
                {
                    var noneLbl = new Label("Noch keine aktiven Boni. Verteile Skillpunkte rechts oder rekrutiere Crew-Spezialisten im Tab CREW.");
                    noneLbl.AddToClassList("empty-hint");
                    _charActiveBonusesList.Add(noneLbl);
                }
                else
                {
                    for (int i = 0; i < bonusLines.Count; i++)
                    {
                        var row = new VisualElement();
                        row.AddToClassList("char-bonus-row");
                        var lbl = new Label(bonusLines[i]);
                        lbl.AddToClassList("char-bonus-text");
                        row.Add(lbl);
                        _charActiveBonusesList.Add(row);
                    }
                }
            }

            // Populate all 3 Skilltree Disciplines dynamically and show only the selected single-column tab (Issue #12)
            RenderSkillBranch(_skillBranchStealth, SkillDiscipline.StealthAndSurvival, profile, csCfg);
            RenderSkillBranch(_skillBranchCombat, SkillDiscipline.CombatAndWeapons, profile, csCfg);
            RenderSkillBranch(_skillBranchTech, SkillDiscipline.ScavengingAndTech, profile, csCfg);

            if (_skillTabStealthBtn != null) _skillTabStealthBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.StealthAndSurvival);
            if (_skillTabCombatBtn != null) _skillTabCombatBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.CombatAndWeapons);
            if (_skillTabTechBtn != null) _skillTabTechBtn.EnableInClassList("filter-pill-active", _activeSkillDiscipline == SkillDiscipline.ScavengingAndTech);
            SetVisible(_skillBranchPanelStealth, _activeSkillDiscipline == SkillDiscipline.StealthAndSurvival);
            SetVisible(_skillBranchPanelCombat, _activeSkillDiscipline == SkillDiscipline.CombatAndWeapons);
            SetVisible(_skillBranchPanelTech, _activeSkillDiscipline == SkillDiscipline.ScavengingAndTech);
        }

        private void RenderSkillBranch(
            VisualElement container,
            SkillDiscipline discipline,
            PlayerProfileState profile,
            CrewAndSkillsConfig csCfg)
        {
            if (container == null)
            {
                return;
            }

            container.Clear();
            List<SkillDefinition> skills = csCfg.GetSkillsByDiscipline(discipline);
            for (int i = 0; i < skills.Count; i++)
            {
                SkillDefinition skill = skills[i];
                int rank = profile != null ? Math.Clamp(profile.GetSkillRank(skill.SkillId), 0, skill.MaxRank) : 0;
                bool isMax = rank >= skill.MaxRank;
                bool canLearn = SkillTreeSystem.CanAllocateSkill(profile, skill.SkillId, csCfg, out _, out _);

                var node = new VisualElement();
                node.name = "skill-node-" + skill.SkillId;
                node.AddToClassList("skill-node-live");
                if (i == skills.Count - 1) node.AddToClassList("skill-node-last");
                if (isMax) node.AddToClassList("skill-node-maxed");
                else if (rank > 0) node.AddToClassList("skill-node-invested");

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

                // Visual rank progress bars
                var bars = new VisualElement();
                bars.AddToClassList("skill-rank-bars");
                for (int r = 0; r < skill.MaxRank; r++)
                {
                    var seg = new VisualElement();
                    seg.AddToClassList("skill-rank-seg");
                    if (r == skill.MaxRank - 1) seg.AddToClassList("skill-rank-seg-last");
                    if (r < rank)
                    {
                        seg.AddToClassList(isMax ? "skill-rank-seg-max" : "skill-rank-seg-on");
                    }
                    bars.Add(seg);
                }
                topBlock.Add(bars);

                var descLbl = new Label(skill.Description);
                descLbl.AddToClassList("skill-desc");
                topBlock.Add(descLbl);

                var effectLbl = new Label(skill.EffectPerRankDe);
                effectLbl.AddToClassList("skill-effect-meta");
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
                    learnBtn.AddToClassList("station-upgrade-btn-ready");
                }
                else
                {
                    learnBtn.text = "KEINE SKILLPUNKTE";
                }
                learnBtn.SetEnabled(canLearn);

                node.Add(topBlock);
                node.Add(learnBtn);
                container.Add(node);
            }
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
            // Issue #20: Co-op Active Loadout displays strictly Melee (line 1) + Firearm with mods (line 2).
            ItemsAndLoadoutsConfig coopItemsCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState coopProfile = _session != null ? _session.Profile : null;
            string coopMeleeId = coopProfile != null ? coopProfile.SelectedMeleeWeaponId : coopItemsCfg.MeleeWeaponId;
            string coopFirearmId = coopProfile != null ? coopProfile.SelectedFirearmWeaponId : coopItemsCfg.FirearmWeaponId;
            WeaponAttachmentFlags coopMods = coopProfile != null ? coopProfile.EquippedFirearmAttachments : WeaponAttachmentFlags.None;
            bool hasMeleeOwned = _takeMelee && !string.IsNullOrWhiteSpace(coopMeleeId) && (coopProfile == null || coopProfile.Stash.GetCount(coopMeleeId) > 0);
            bool hasFirearmOwned = _takeFirearm && !string.IsNullOrWhiteSpace(coopFirearmId) && (coopProfile == null || coopProfile.Stash.GetCount(coopFirearmId) > 0);
            string localLoadout = WeaponUiFormatter.FormatCoopWeaponsLoadoutSummary(
                hasMeleeOwned,
                coopMeleeId,
                hasFirearmOwned,
                coopFirearmId,
                coopMods,
                coopItemsCfg);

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
                        ? "HOST AKTIV · STEAM SDR"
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
                        ? "CLIENT · STEAM SDR"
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
                    _coopRelayPill.text = "LAN-FALLBACK";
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

            RenderFeedbackBanner(_coopFeedbackBanner, _coopFeedbackText, _coopFeedbackMessage, _coopFeedbackIsWarning);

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

            // Render active Steam Friends Lobbies strip
            RenderCoopFriendLobbiesList(isActive || isConnecting);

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
                        if (member.IsInfectedInHub)
                        {
                            card.AddToClassList("coop-slot-infected");
                        }
                        else if (member.IsHost)
                        {
                            card.AddToClassList("coop-slot-host");
                        }
                        else if (member.IsReady)
                        {
                            card.AddToClassList("coop-slot-client-ready");
                        }
                        else
                        {
                            card.AddToClassList("coop-slot-client-waiting");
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
                                ? "Host ist einzige Simulation-Authority (NGO)."
                                : "Eigener Protagonist, Stash & Secure Container.");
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
                            descText = "Klicke oben auf STEAM-FREUNDE EINLADEN oder kopiere den Einladungs-Link (kein Port-Forwarding).";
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
                    ? "BEREIT (LOBBY NÖTIG)"
                    : (localReady ? "STATUS: BEREIT ✓" : "ALS BEREIT MELDEN");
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

        private void RenderCoopFriendLobbiesList(bool isBusy)
        {
            bool hostingSteamLobby = _coopLobbyState != null &&
                                     _coopLobbyState.IsLobbyActive &&
                                     _coopLobbyState.IsLocalHost &&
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
                _coopFriendsRefreshButton.SetEnabled(_coopSteamAvailable && !isBusy);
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

            // Issue #19: While hosting a Steam Lobby, surface online Steam friends directly for 1-click
            // SteamMatchmaking.InviteUserToLobby invitations (works cleanly even when Shift+Tab Overlay isn't injected!).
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

                    CoopSteamFriendInfo capturedFriend = friend;
                    var inviteBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CoopInviteSteamFriendRequested?.Invoke(capturedFriend);
                    })
                    {
                        name = string.Format(CultureInfo.InvariantCulture, "coop-steam-friend-invite-{0}", friend.SteamId),
                        text = "EINLADEN"
                    };
                    inviteBtn.AddToClassList("secondary-button");
                    inviteBtn.AddToClassList("coop-friend-join-btn");
                    inviteBtn.SetEnabled(!isBusy);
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
                joinBtn.SetEnabled(info.CanJoin && !isBusy);
                card.Add(joinBtn);

                _coopFriendsList.Add(card);
            }
        }

    }
}
