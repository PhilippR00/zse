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
        private void RenderMainMenu()
        {
            IReadOnlyList<ProfileSaveRecord> profiles = _catalog != null ? _catalog.Profiles : Array.Empty<ProfileSaveRecord>();
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;

            if (_menuProfileCount != null)
            {
                string label = profiles.Count == 1 ? "1 PROFIL" : string.Format(CultureInfo.InvariantCulture, "{0} PROFILE", profiles.Count);
                _menuProfileCount.text = label;
            }

            if (_menuActiveProfileHint != null)
            {
                _menuActiveProfileHint.text = active != null
                    ? string.Format(CultureInfo.InvariantCulture, "AKTIV: {0}", active.DisplayName.ToUpperInvariant())
                    : "KEIN PROFIL AUSGEWÄHLT";
            }

            if (_enterHubButton != null)
            {
                _enterHubButton.SetEnabled(active != null);
            }

            if (_menuVersionBadge != null)
            {
                string ver = string.IsNullOrWhiteSpace(Application.version) ? "DEV" : Application.version.Trim();
                _menuVersionBadge.text = string.Format(CultureInfo.InvariantCulture, "VERSION {0}", ver);
            }

            RenderProfileFeedback();

            if (_profileList == null)
            {
                return;
            }

            _profileList.Clear();
            if (profiles.Count == 0)
            {
                var empty = new Label("Noch kein Profil vorhanden. Lege unten dein erstes Überlebenden-Profil an.");
                empty.AddToClassList("empty-hint");
                _profileList.Add(empty);
                return;
            }

            for (int i = 0; i < profiles.Count; i++)
            {
                ProfileSaveRecord record = profiles[i];
                bool isSelected = active != null && string.Equals(active.ProfileId, record.ProfileId, StringComparison.Ordinal);
                bool isPendingDelete = string.Equals(_pendingDeleteProfileId, record.ProfileId, StringComparison.Ordinal);

                var card = new VisualElement();
                card.name = "profile-card-" + record.ProfileId;
                card.AddToClassList("profile-card");
                if (isSelected)
                {
                    card.AddToClassList("profile-card-selected");
                }

                var topRow = new VisualElement();
                topRow.AddToClassList("profile-card-top");

                var nameGroup = new VisualElement();
                nameGroup.AddToClassList("profile-card-name-group");

                var nameLabel = new Label(record.DisplayName);
                nameLabel.AddToClassList("profile-card-name");
                nameGroup.Add(nameLabel);

                if (record.IsInfectedInHub)
                {
                    var infBadge = new Label("INFIZIERT");
                    infBadge.AddToClassList("status-pill");
                    infBadge.AddToClassList("pill-vehicle");
                    nameGroup.Add(infBadge);
                }
                else if (isSelected)
                {
                    var activeBadge = new Label("AKTIV");
                    activeBadge.AddToClassList("status-pill");
                    activeBadge.AddToClassList("pill-ready");
                    nameGroup.Add(activeBadge);
                }

                var actions = new VisualElement();
                actions.AddToClassList("profile-card-actions");

                string capturedId = record.ProfileId;
                string capturedName = record.DisplayName;

                var selectBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    _pendingDeleteProfileId = string.Empty;
                    ProfileSelectRequested?.Invoke(capturedId);
                });
                selectBtn.name = "profile-select-" + record.ProfileId;
                selectBtn.text = isSelected ? "GELADEN" : "LADEN";
                selectBtn.AddToClassList("ghost-button");
                selectBtn.AddToClassList("profile-select-btn");
                selectBtn.SetEnabled(!isSelected);
                actions.Add(selectBtn);

                var deleteBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    if (string.Equals(_pendingDeleteProfileId, capturedId, StringComparison.Ordinal))
                    {
                        _pendingDeleteProfileId = string.Empty;
                        SetProfileFeedback(string.Format(CultureInfo.InvariantCulture, "Profil '{0}' gelöscht.", capturedName), isWarning: false);
                        ProfileDeleteRequested?.Invoke(capturedId);
                    }
                    else
                    {
                        _pendingDeleteProfileId = capturedId;
                        SetProfileFeedback(string.Format(CultureInfo.InvariantCulture, "Erneut klicken zum Löschen von '{0}'.", capturedName), isWarning: true);
                        RenderMainMenu();
                    }
                });
                deleteBtn.name = "profile-delete-" + record.ProfileId;
                deleteBtn.text = isPendingDelete ? "BESTÄTIGEN?" : "LÖSCHEN";
                deleteBtn.AddToClassList("profile-delete-btn");
                if (isPendingDelete)
                {
                    deleteBtn.AddToClassList("profile-delete-confirm");
                }
                actions.Add(deleteBtn);

                topRow.Add(nameGroup);
                topRow.Add(actions);

                var statsRow = new VisualElement();
                statsRow.AddToClassList("profile-card-stats");

                var crLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} CR", record.Credits));
                crLabel.AddToClassList("profile-stat-text");
                crLabel.AddToClassList("profile-stat-amber");

                var xpLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} XP", record.Xp));
                xpLabel.AddToClassList("profile-stat-text");

                var raidsLabel = new Label(string.Format(CultureInfo.InvariantCulture, "RAIDS: {0} ({1} EXFIL)", record.RaidsCompleted, record.RaidsExtracted));
                raidsLabel.AddToClassList("profile-stat-text");

                statsRow.Add(crLabel);
                statsRow.Add(xpLabel);
                statsRow.Add(raidsLabel);

                card.Add(topRow);
                card.Add(statsRow);

                // Issue #40: the WHOLE profile card is a selection target (not only the small LADEN button), so a click
                // anywhere on an inactive card activates that profile. Inner buttons (LADEN / LÖSCHEN) keep their own handlers.
                if (!isSelected)
                {
                    card.AddToClassList("profile-card-selectable");
                    card.RegisterCallback<ClickEvent>(evt =>
                    {
                        if (evt.target is Button || (evt.target is VisualElement hit && hit.GetFirstAncestorOfType<Button>() != null))
                        {
                            return;
                        }

                        EmitClickFeedback();
                        _pendingDeleteProfileId = string.Empty;
                        ProfileSelectRequested?.Invoke(capturedId);
                    });
                }

                _profileList.Add(card);
            }
        }

        private void RenderProfileFeedback()
        {
            if (_profileFeedbackLabel == null)
            {
                return;
            }

            _profileFeedbackLabel.text = _profileFeedbackMessage;
            _profileFeedbackLabel.RemoveFromClassList("profile-feedback-warn");
            if (_profileFeedbackIsWarning)
            {
                _profileFeedbackLabel.AddToClassList("profile-feedback-warn");
            }
        }

        private void RenderTopBar()
        {
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            int credits = _session != null ? _session.Profile.Credits : (active != null ? active.Credits : 0);
            int xp = _session != null ? _session.Profile.Xp : (active != null ? active.Xp : 0);
            bool infected = IsCurrentlyInfected();

            if (_hubProfileName != null)
            {
                _hubProfileName.text = active != null ? active.DisplayName.ToUpperInvariant() : "ÜBERLEBENDER";
            }

            if (_hubCreditsValue != null)
            {
                _hubCreditsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", credits);
            }

            if (_hubXpValue != null)
            {
                _hubXpValue.text = string.Format(CultureInfo.InvariantCulture, "{0} XP", xp);
            }

            SetVisible(_hubInfectionPill, infected);

            // Subtle context badges on topbar tabs
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            bool anyBunkerUpgradeAffordable = profile != null && (
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Workbench, bCfg, mods, csCfg.LevelCurve).CanUpgrade ||
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Medbay, bCfg, mods, csCfg.LevelCurve).CanUpgrade ||
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Garage, bCfg, mods, csCfg.LevelCurve).CanUpgrade ||
                BunkerProgressionService.EvaluateVehicleUnlock(profile, bCfg, mods).CanUnlock);
            if (_tabAlertBunker != null)
            {
                bool showBunkerAlert = infected || anyBunkerUpgradeAffordable;
                SetVisible(_tabAlertBunker, showBunkerAlert);
                _tabAlertBunker.EnableInClassList("tab-alert-dot-red", infected);
            }

            if (_tabAlertCrew != null)
            {
                bool undersupplied = CrewSystem.GetSupplyStatus(profile) == CrewSupplyStatus.Undersupplied;
                SetVisible(_tabAlertCrew, undersupplied);
            }

            if (_tabAlertTraders != null)
            {
                ContractCatalogConfig cCfg = _contractCatalog ?? ContractCatalogConfig.Default();
                ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                int readyContracts = profile != null ? ContractService.CountReadyToClaimContracts(profile, null, cCfg, iCfg) : 0;
                SetVisible(_tabAlertTraders, readyContracts > 0);
            }

            if (_tabAlertCharacter != null)
            {
                int availSp = profile != null ? SkillTreeSystem.ComputeSkillPoints(profile, csCfg).AvailablePoints : 0;
                SetVisible(_tabAlertCharacter, availSp > 0);
            }

            if (_tabAlertCoop != null)
            {
                bool coopActive = _coopLobbyState != null && _coopLobbyState.IsLobbyActive;
                SetVisible(_tabAlertCoop, coopActive);
            }
        }

        private void RenderTabsVisibility()
        {
            foreach (KeyValuePair<HubBunkerTab, Button> pair in _tabButtons)
            {
                if (pair.Value == null) continue;
                pair.Value.RemoveFromClassList("nav-tab-active");
                if (pair.Key == _activeTab)
                {
                    pair.Value.AddToClassList("nav-tab-active");
                }
            }

            foreach (KeyValuePair<HubBunkerTab, VisualElement> pair in _tabViews)
            {
                SetVisible(pair.Value, pair.Key == _activeTab);
            }
        }

        private void RenderDeployView()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            if (_mapHomebaseMarker != null)
            {
                _mapHomebaseMarker.style.left = Length.Percent(catalog.HomeBaseMapX * 100f);
                _mapHomebaseMarker.style.top = Length.Percent(catalog.HomeBaseMapY * 100f);
            }

            if (_mapHomebaseLabel != null)
            {
                _mapHomebaseLabel.text = "BUNKER 04";
            }

            RebuildSectorPins(catalog);

            SectorDefinition selected = catalog.FindById(_selectedSectorId) ?? catalog.Sectors[0];
            _selectedSectorId = selected.SectorId;
            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();

            int sectorNumber = 1;
            for (int s = 0; s < catalog.Sectors.Count; s++)
            {
                if (ReferenceEquals(catalog.Sectors[s], selected))
                {
                    sectorNumber = s + 1;
                    break;
                }
            }

            if (_deploySectorName != null)
            {
                _deploySectorName.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "SEKTOR {0:00} · {1}",
                    sectorNumber,
                    selected.DisplayName);
            }

            if (_deploySectorSubtitle != null)
            {
                _deploySectorSubtitle.text = selected.Subtitle;
            }

            if (_deploySectorDescription != null)
            {
                _deploySectorDescription.text = selected.Description;
            }

            bool vehicleUnlocked = IsVehicleCurrentlyUnlocked();
            int requiredFuel = selected.RequiredFuelCanisters;
            int fuelCount = _session != null && _session.Profile != null
                ? SectorCatalogConfig.GetFuelCanisterCount(_session.Profile)
                : SectorCatalogConfig.GetFuelCanisterCount(_catalog != null ? _catalog.ActiveProfile : null);
            bool fuelOk = requiredFuel <= 0 || fuelCount >= requiredFuel;
            BunkerAndCraftingConfig bCfgForDeploy = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            int requiredGarageLevel = bCfgForDeploy.VehicleUnlock != null ? bCfgForDeploy.VehicleUnlock.RequiredGarageLevel : 2;
            if (_mapEastStrip != null)
            {
                _mapEastStrip.RemoveFromClassList("map-strip-warn");
                _mapEastStrip.RemoveFromClassList("map-strip-ready");
                if (vehicleUnlocked)
                {
                    _mapEastStrip.text = "OST-SPERRZONE: EINSATZFAHRZEUG BEREIT · SEKTOREN 04–06 FREIGESCHALTET";
                    _mapEastStrip.AddToClassList("map-strip-ready");
                }
                else
                {
                    _mapEastStrip.text = "OST-SPERRZONE: EINSATZFAHRZEUG AUS GARAGE ERFORDERLICH (SEKTOR 04–06)";
                    _mapEastStrip.AddToClassList("map-strip-warn");
                }
            }

            if (_deployTransportBadge != null)
            {
                bool isVehicle = selected.TravelMode == SectorTravelMode.Vehicle;
                _deployTransportBadge.RemoveFromClassList("pill-foot");
                _deployTransportBadge.RemoveFromClassList("pill-vehicle");
                _deployTransportBadge.RemoveFromClassList("pill-ready");
                if (isVehicle)
                {
                    _deployTransportBadge.text = vehicleUnlocked ? "FAHRZEUG BEREIT" : "FAHRZEUG NÖTIG";
                    _deployTransportBadge.AddToClassList(vehicleUnlocked ? "pill-ready" : "pill-vehicle");
                }
                else
                {
                    _deployTransportBadge.text = "ZU FUSS";
                    _deployTransportBadge.AddToClassList("pill-foot");
                }
            }

            if (_deployStatusBadge != null)
            {
                _deployStatusBadge.RemoveFromClassList("pill-ready");
                _deployStatusBadge.RemoveFromClassList("pill-upcoming");
                _deployStatusBadge.RemoveFromClassList("pill-vehicle");

                if (selected.IsPlayableInBuild && deployCheck.CanDeploy)
                {
                    _deployStatusBadge.text = "EINSATZBEREIT";
                    _deployStatusBadge.AddToClassList("pill-ready");
                }
                else if (string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeInfectedInHub, StringComparison.Ordinal))
                {
                    _deployStatusBadge.text = "QUARANTÄNE";
                    _deployStatusBadge.AddToClassList("pill-vehicle");
                }
                else if (string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeVehicleRequired, StringComparison.Ordinal))
                {
                    _deployStatusBadge.text = "GESPERRT · KFZ";
                    _deployStatusBadge.AddToClassList("pill-vehicle");
                }
                else if (string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeFuelRequired, StringComparison.Ordinal))
                {
                    _deployStatusBadge.text = "GESPERRT · SPRIT";
                    _deployStatusBadge.AddToClassList("pill-vehicle");
                }
                else if (selected.TravelMode == SectorTravelMode.Vehicle && vehicleUnlocked)
                {
                    _deployStatusBadge.text = "KFZ FREI · ABGERIEGELT";
                    _deployStatusBadge.AddToClassList("pill-ready");
                }
                else
                {
                    _deployStatusBadge.text = "ABGERIEGELT";
                    _deployStatusBadge.AddToClassList("pill-upcoming");
                }
            }

            if (_deployRiskLabel != null)
            {
                _deployRiskLabel.text = selected.RiskLabel;
                _deployRiskLabel.RemoveFromClassList("risk-text-high");
                if (selected.RiskLevel >= 4)
                {
                    _deployRiskLabel.AddToClassList("risk-text-high");
                }
            }

            for (int i = 0; i < _riskBars.Length; i++)
            {
                VisualElement bar = _riskBars[i];
                if (bar == null) continue;
                bar.RemoveFromClassList("risk-bar-low");
                bar.RemoveFromClassList("risk-bar-mid");
                bar.RemoveFromClassList("risk-bar-high");
                if (i < selected.RiskLevel)
                {
                    string levelClass = selected.RiskLevel <= 2
                        ? "risk-bar-low"
                        : (selected.RiskLevel == 3 ? "risk-bar-mid" : "risk-bar-high");
                    bar.AddToClassList(levelClass);
                }
            }

            if (_deployTempoValue != null)
            {
                string xpTag = "XP ×" + selected.XpMultiplier.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
                _deployTempoValue.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1}", selected.RaidTempoLabel, xpTag);
            }

            if (_deployAccessValue != null)
            {
                if (selected.TravelMode == SectorTravelMode.Vehicle)
                {
                    if (!vehicleUnlocked)
                    {
                        _deployAccessValue.text = requiredFuel > 0
                            ? string.Format(CultureInfo.InvariantCulture, "Fahrzeug (Garage Lv. {0}) & {1}× Benzinkanister nötig", requiredGarageLevel, requiredFuel)
                            : string.Format(CultureInfo.InvariantCulture, "Fahrzeug erforderlich (Garage Lv. {0})", requiredGarageLevel);
                    }
                    else if (fuelOk)
                    {
                        _deployAccessValue.text = requiredFuel > 0
                            ? string.Format(CultureInfo.InvariantCulture, "Einsatzfahrzeug bereit · {0}× Benzinkanister vorhanden", requiredFuel)
                            : "Einsatzfahrzeug bereit · Zugang frei";
                    }
                    else
                    {
                        _deployAccessValue.text = "Fahrzeug bereit · Benzinkanister fehlt";
                    }
                }
                else
                {
                    _deployAccessValue.text = selected.IsPlayableInBuild
                        ? "Zu Fuß · Direkt erreichbar"
                        : "Zu Fuß · Aufklärung ausstehend";
                }
            }

            if (_deployLootValue != null)
            {
                _deployLootValue.text = selected.LootFocus;
            }

            if (_deployThreatsValue != null)
            {
                _deployThreatsValue.text = selected.FormatAllowedArchetypesSummaryDe();
                _deployThreatsValue.EnableInClassList("intel-value-escalated", selected.HasFullArchetypeEscalation);
            }

            if (_deployThreatsCell != null)
            {
                _deployThreatsCell.EnableInClassList("intel-wide-cell-escalated", selected.HasFullArchetypeEscalation);
            }

            if (_deployExfilValue != null)
            {
                _deployExfilValue.text = selected.ExfilSummary;
            }

            bool showFuelCell = selected.TravelMode == SectorTravelMode.Vehicle || requiredFuel > 0;
            SetVisible(_deployFuelCell, showFuelCell);
            if (showFuelCell && _deployFuelCell != null)
            {
                _deployFuelCell.EnableInClassList("fuel-ready", fuelOk);
                _deployFuelCell.EnableInClassList("fuel-missing", !fuelOk);
                if (_deployFuelValue != null)
                {
                    _deployFuelValue.text = fuelOk
                        ? string.Format(CultureInfo.InvariantCulture, "{0}× Benzinkanister benötigt · Bestand: {1} (Bereit)", requiredFuel, fuelCount)
                        : string.Format(CultureInfo.InvariantCulture, "{0}× Benzinkanister benötigt · Bestand: {1} (Fehlt)", requiredFuel, fuelCount);
                }
            }

            RenderDeployContractsBox(selected);

            bool isNight = _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight;
            if (_deployTimeOfDayButton != null)
            {
                ApplyTimeOfDayButtonStyle(_deployTimeOfDayButton, isNight);
            }

            if (_deployTodHint != null)
            {
                _deployTodHint.text = isNight
                    ? "Tiefes Blau-Schwarz · Taschenlampe [F] zieht Aufmerksamkeit an"
                    : "Kühles Spätherbst-Licht · klare Sichtlinien in der Vorstadt";
            }

            if (_deployLoadoutSummary != null)
            {
                _deployLoadoutSummary.text = BuildLoadoutSummaryText();
            }

            if (_deployLoadoutBadges != null)
            {
                _deployLoadoutBadges.Clear();
                PlayerProfileState loadProfile = _session != null ? _session.Profile : null;
                WeaponAttachmentFlags eqMods = WeaponAttachmentFlags.None;
                bool hasAnyEquippedGun = false;
                if (loadProfile != null)
                {
                    WeaponCatalogConfig dWCat = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
                    string s1 = loadProfile.SelectedSlot1WeaponId;
                    string s2 = loadProfile.SelectedSlot2WeaponId;
                    bool s1Gun = _takeMelee && !string.IsNullOrWhiteSpace(s1) && loadProfile.Stash.GetCount(s1) > 0 && dWCat.TryGetWeapon(s1, out WeaponDefinition wd1) && wd1.Slot == ActiveWeaponSlot.Firearm;
                    bool sameGun = s1Gun && string.Equals(s1, s2, StringComparison.Ordinal);
                    bool s2Gun = _takeFirearm && !string.IsNullOrWhiteSpace(s2) && loadProfile.Stash.GetCount(s2) >= (sameGun ? 2 : 1) && dWCat.TryGetWeapon(s2, out WeaponDefinition wd2) && wd2.Slot == ActiveWeaponSlot.Firearm;
                    hasAnyEquippedGun = s1Gun || s2Gun;
                    if (s1Gun) eqMods |= loadProfile.EquippedSlot1Attachments;
                    if (s2Gun) eqMods |= loadProfile.EquippedSlot2Attachments;
                }

                if (eqMods != WeaponAttachmentFlags.None)
                {
                    AddDeployModBadge(_deployLoadoutBadges, WeaponAttachmentFlags.Suppressor, eqMods, "SD");
                    AddDeployModBadge(_deployLoadoutBadges, WeaponAttachmentFlags.Optic, eqMods, "OPT");
                    AddDeployModBadge(_deployLoadoutBadges, WeaponAttachmentFlags.ExtendedMagazine, eqMods, "MAG");
                    AddDeployModBadge(_deployLoadoutBadges, WeaponAttachmentFlags.TacticalLight, eqMods, "LGT");
                }
                else if (hasAnyEquippedGun)
                {
                    var stdChip = new Label("SERIE");
                    stdChip.AddToClassList("item-status-tag");
                    _deployLoadoutBadges.Add(stdChip);
                }
                SetVisible(_deployLoadoutBadges, _deployLoadoutBadges.childCount > 0);
            }

            bool isCoopClient = _coopLobbyState != null && _coopLobbyState.IsClient;
            bool isCoopHost = _coopLobbyState != null && _coopLobbyState.IsHost;
            CoopStartCheck coopCheck = isCoopHost
                ? _coopLobbyState.EvaluateStartCoopRaid(_coopLobbyState.HostClientId, deployCheck)
                : default;
            bool showSoloBlocker = !deployCheck.CanDeploy;
            bool showCoopClientInfo = !showSoloBlocker && isCoopClient;
            bool showCoopHostBlocker = !showSoloBlocker && isCoopHost && !coopCheck.CanStart;
            bool showBlocker = showSoloBlocker || showCoopClientInfo || showCoopHostBlocker;
            SetVisible(_deployBlockerBanner, showBlocker);
            if (showBlocker && _deployBlockerBanner != null)
            {
                if (showSoloBlocker)
                {
                    bool isInfectedBlock = string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeInfectedInHub, StringComparison.Ordinal);
                    bool isVehicleBlock = string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeVehicleRequired, StringComparison.Ordinal);
                    bool isFuelBlock = string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeFuelRequired, StringComparison.Ordinal);
                    bool isDanger = isInfectedBlock || isVehicleBlock || isFuelBlock;
                    _deployBlockerBanner.RemoveFromClassList("blocker-banner-info");
                    if (!isDanger)
                    {
                        _deployBlockerBanner.AddToClassList("blocker-banner-info");
                    }

                    if (_deployBlockerTitle != null)
                    {
                        _deployBlockerTitle.text = deployCheck.ReasonCode switch
                        {
                            SectorDeployCheck.CodeInfectedInHub => "QUARANTÄNE-SPERRE AKTIV",
                            SectorDeployCheck.CodeVehicleRequired => "EINSATZFAHRZEUG BENÖTIGT",
                            SectorDeployCheck.CodeFuelRequired => "BENZINKANISTER BENÖTIGT",
                            _ => "ABGERIEGELT · AUFKLÄRUNG AUSSTEHEND"
                        };
                    }

                    if (_deployBlockerText != null)
                    {
                        _deployBlockerText.text = deployCheck.ReasonMessageDe;
                    }

                    if (_deployBlockerActionBtn != null)
                    {
                        SetVisible(_deployBlockerActionBtn, isDanger);
                        if (isInfectedBlock)
                        {
                            _deployBlockerActionBtn.text = "Medbay öffnen →";
                        }
                        else if (isVehicleBlock)
                        {
                            _deployBlockerActionBtn.text = "Garage öffnen →";
                        }
                        else if (isFuelBlock)
                        {
                            _deployBlockerActionBtn.text = "Händler öffnen →";
                        }
                    }
                }
                else if (showCoopClientInfo)
                {
                    _deployBlockerBanner.AddToClassList("blocker-banner-info");
                    if (_deployBlockerTitle != null)
                    {
                        _deployBlockerTitle.text = "CO-OP-CLIENT · WARTEN AUF HOST";
                    }

                    if (_deployBlockerText != null)
                    {
                        _deployBlockerText.text = "Du bist als Client in einer aktiven Co-op-Lobby. Nur der Host kann Sektor, Einsatzzeit und den gemeinsamen Start festlegen.";
                    }

                    if (_deployBlockerActionBtn != null)
                    {
                        SetVisible(_deployBlockerActionBtn, false);
                    }
                }
                else
                {
                    _deployBlockerBanner.AddToClassList("blocker-banner-info");
                    if (_deployBlockerTitle != null)
                    {
                        _deployBlockerTitle.text = "TRUPP NOCH NICHT BEREIT";
                    }

                    if (_deployBlockerText != null)
                    {
                        _deployBlockerText.text = coopCheck.ReasonMessageDe;
                    }

                    if (_deployBlockerActionBtn != null)
                    {
                        SetVisible(_deployBlockerActionBtn, false);
                    }
                }
            }

            if (_deployStartRaidButton != null)
            {
                if (isCoopClient)
                {
                    _deployStartRaidButton.SetEnabled(false);
                    _deployStartRaidButton.text = "WARTEN AUF HOST";
                }
                else if (!deployCheck.CanDeploy)
                {
                    _deployStartRaidButton.SetEnabled(false);
                    _deployStartRaidButton.text = "EINSATZ GESPERRT";
                }
                else if (isCoopHost && !coopCheck.CanStart)
                {
                    _deployStartRaidButton.SetEnabled(false);
                    _deployStartRaidButton.text = "TRUPP NICHT BEREIT";
                }
                else
                {
                    _deployStartRaidButton.SetEnabled(true);
                    _deployStartRaidButton.text = "EINSATZ STARTEN";
                }
            }
        }

        private void RebuildSectorPins(SectorCatalogConfig catalog)
        {
            if (_sectorPinsLayer == null)
            {
                return;
            }

            _sectorPinsLayer.Clear();
            _sectorPinButtonsById.Clear();
            bool vehicleUnlocked = IsVehicleCurrentlyUnlocked();
            PlayerProfileState pinProfile = _session != null ? _session.Profile : null;
            ContractCatalogConfig cCfg = _contractCatalog ?? ContractCatalogConfig.Default();
            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sector = catalog.Sectors[i];
                bool isSelected = string.Equals(sector.SectorId, _selectedSectorId, StringComparison.Ordinal);
                bool isVehicle = sector.TravelMode == SectorTravelMode.Vehicle;
                string capturedId = sector.SectorId;

                var pinButton = new Button(() =>
                {
                    EmitClickFeedback();
                    SelectSector(capturedId, notify: true);
                });
                pinButton.name = "sector-pin-" + sector.SectorId;
                pinButton.AddToClassList("sector-pin");
                if (sector.IsPlayableInBuild)
                {
                    pinButton.AddToClassList("sector-pin-playable");
                }
                else if (isVehicle)
                {
                    pinButton.AddToClassList(vehicleUnlocked ? "sector-pin-vehicle-unlocked" : "sector-pin-vehicle");
                }
                else
                {
                    pinButton.AddToClassList("sector-pin-upcoming");
                }

                if (isSelected)
                {
                    pinButton.AddToClassList("sector-pin-selected");
                }

                pinButton.style.left = Length.Percent(sector.MapX * 100f);
                pinButton.style.top = Length.Percent(sector.MapY * 100f);

                var nodeDot = new VisualElement();
                nodeDot.AddToClassList("sector-pin-node");
                nodeDot.pickingMode = PickingMode.Ignore;

                var card = new VisualElement();
                card.AddToClassList("sector-pin-card");
                card.pickingMode = PickingMode.Ignore;

                var topRow = new VisualElement();
                topRow.AddToClassList("sector-pin-top-row");
                topRow.pickingMode = PickingMode.Ignore;

                string shortNum = string.Format(CultureInfo.InvariantCulture, "SEKTOR {0:00}", i + 1);
                var numLabel = new Label(shortNum);
                numLabel.AddToClassList("sector-pin-num");
                numLabel.pickingMode = PickingMode.Ignore;

                var transportBadge = new Label(isVehicle ? (vehicleUnlocked ? "KFZ OK" : "KFZ") : "FUSS");
                transportBadge.AddToClassList("sector-pin-badge");
                transportBadge.AddToClassList(isVehicle ? (vehicleUnlocked ? "pin-badge-kfz-ready" : "pin-badge-kfz") : "pin-badge-foot");
                transportBadge.pickingMode = PickingMode.Ignore;

                topRow.Add(numLabel);
                topRow.Add(transportBadge);

                int matchingContractCount = CountActiveContractsForSector(pinProfile, cCfg, sector.SectorId, sector.RiskLevel);
                if (matchingContractCount > 0)
                {
                    var contractBadge = new Label(string.Format(CultureInfo.InvariantCulture, "◆ {0}", matchingContractCount));
                    contractBadge.name = "sector-pin-contract-dot-" + sector.SectorId;
                    contractBadge.AddToClassList("sector-pin-contract-dot");
                    contractBadge.pickingMode = PickingMode.Ignore;
                    topRow.Add(contractBadge);
                }

                var nameLabel = new Label(GetShortSectorLabel(sector.DisplayName));
                nameLabel.AddToClassList("sector-pin-name");
                nameLabel.pickingMode = PickingMode.Ignore;

                card.Add(topRow);
                card.Add(nameLabel);

                pinButton.Add(nodeDot);
                pinButton.Add(card);
                _sectorPinsLayer.Add(pinButton);
                _sectorPinButtonsById[sector.SectorId] = pinButton;
            }
        }


        private void RenderFooter()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            SectorDefinition sec = catalog.FindById(_selectedSectorId) ?? catalog.Sectors[0];
            string todText = _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight ? "QUARANTÄNE-NACHT" : "SPÄTHERBST-TAG";

            if (_footerDeploymentSummary != null)
            {
                _footerDeploymentSummary.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1} · {2}",
                    sec.Code,
                    sec.DisplayName.ToUpperInvariant(),
                    todText);
            }

            bool infected = IsCurrentlyInfected();
            if (_footerSaveStatus != null)
            {
                _footerSaveStatus.RemoveFromClassList("footer-save-warn");
                if (infected)
                {
                    _footerSaveStatus.text = "QUARANTÄNE AKTIV · BEHANDLUNG IM BUNKER NÖTIG";
                    _footerSaveStatus.AddToClassList("footer-save-warn");
                }
                else
                {
                    _footerSaveStatus.text = _saveStatusMessage;
                    if (_saveStatusIsWarning)
                    {
                        _footerSaveStatus.AddToClassList("footer-save-warn");
                    }
                }
            }
        }

        private void RenderDeployContractsBox(SectorDefinition sector)
        {
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            ContractCatalogConfig cCfg = _contractCatalog ?? ContractCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();

            if (_deployContractsList != null)
            {
                _deployContractsList.Clear();
            }

            if (profile == null || sector == null || profile.ActiveContracts.Count == 0)
            {
                _currentDeploySectorContractsSummary = string.Empty;
                SetVisible(_deployContractsBox, false);
                return;
            }

            var matching = new List<ContractDefinition>(3);
            for (int i = 0; i < profile.ActiveContracts.Count; i++)
            {
                ActiveContractState active = profile.ActiveContracts[i];
                ContractDefinition def = ContractService.ResolveContract(profile, active.ContractId, cCfg);
                if (def != null && DoesContractMatchSector(def, sector.SectorId, sector.RiskLevel))
                {
                    matching.Add(def);
                }
            }

            if (matching.Count == 0)
            {
                _currentDeploySectorContractsSummary = string.Empty;
                SetVisible(_deployContractsBox, false);
                return;
            }

            int showCount = Math.Min(3, matching.Count);
            var summaryParts = new List<string>(showCount);
            SetVisible(_deployContractsBox, true);

            for (int i = 0; i < showCount; i++)
            {
                ContractDefinition def = matching[i];
                ActiveContractState active = profile.FindActiveContract(def.ContractId);
                bool ready = ContractService.CanClaimContract(profile, def.ContractId, cCfg, iCfg, out _, out _);
                string statusText = FormatContractShortProgress(profile, def, active, ready);
                summaryParts.Add(string.Format(CultureInfo.InvariantCulture, "{0} ({1})", def.TitleDe, statusText));

                if (_deployContractsList != null)
                {
                    var row = new VisualElement();
                    row.AddToClassList("deploy-contract-row");
                    if (i == showCount - 1) row.AddToClassList("deploy-contract-row-last");

                    var titleLbl = new Label(def.TitleDe);
                    titleLbl.AddToClassList("deploy-contract-title");

                    var statusLbl = new Label(statusText);
                    statusLbl.AddToClassList("deploy-contract-status");
                    if (ready) statusLbl.AddToClassList("deploy-contract-status-ready");

                    row.Add(titleLbl);
                    row.Add(statusLbl);
                    _deployContractsList.Add(row);
                }
            }

            _currentDeploySectorContractsSummary = string.Join(" | ", summaryParts);
        }

        private static int CountActiveContractsForSector(
            PlayerProfileState profile,
            ContractCatalogConfig catalog,
            string sectorId,
            int sectorRiskLevel)
        {
            if (profile == null || profile.ActiveContracts.Count == 0)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < profile.ActiveContracts.Count; i++)
            {
                ContractDefinition def = ContractService.ResolveContract(profile, profile.ActiveContracts[i].ContractId, catalog);
                if (def != null && DoesContractMatchSector(def, sectorId, sectorRiskLevel))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool DoesContractMatchSector(ContractDefinition def, string sectorId, int sectorRiskLevel)
        {
            return ContractService.DoesContractMatchSector(def, sectorId, sectorRiskLevel);
        }

        private static string FormatContractShortProgress(
            PlayerProfileState profile,
            ContractDefinition def,
            ActiveContractState active,
            bool readyToClaim)
        {
            if (readyToClaim)
            {
                return "BEREIT";
            }

            if (def == null || def.Objectives.Count == 0)
            {
                return "AKTIV";
            }

            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ContractObjectiveDefinition obj = def.Objectives[i];
                int cur;
                if (obj.IsDeliverObjective)
                {
                    cur = profile != null ? Math.Min(obj.RequiredCount, profile.Stash.GetCount(obj.TargetId)) : 0;
                    if (cur < obj.RequiredCount)
                    {
                        return string.Format(CultureInfo.InvariantCulture, "Lager {0}/{1}", cur, obj.RequiredCount);
                    }
                }
                else
                {
                    ActiveContractObjectiveState st = active != null ? active.FindObjective(obj.ObjectiveId) : null;
                    cur = st != null ? st.CurrentCount : 0;
                    if (cur < obj.RequiredCount)
                    {
                        return string.Format(CultureInfo.InvariantCulture, "{0}/{1}", cur, obj.RequiredCount);
                    }
                }
            }

            return "AKTIV";
        }

        private static void AddDeployModBadge(VisualElement parent, WeaponAttachmentFlags flag, WeaponAttachmentFlags activeFlags, string label)
        {
            if ((activeFlags & flag) == 0)
            {
                return;
            }

            var tag = new Label("[" + label + "]");
            tag.AddToClassList("item-status-tag");
            tag.AddToClassList("item-status-equipped");
            parent.Add(tag);
        }

        private string BuildLoadoutSummaryText()
        {
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            var parts = new List<string>(5);

            string slot1Id = profile != null ? profile.SelectedSlot1WeaponId : cfg.MeleeWeaponId;
            string slot2Id = profile != null ? profile.SelectedSlot2WeaponId : cfg.FirearmWeaponId;
            string ammoId = profile != null ? profile.SelectedAmmoItemId : cfg.AmmoItemId;

            bool hasSlot1 = _takeMelee && !string.IsNullOrWhiteSpace(slot1Id) && (profile == null || profile.Stash.GetCount(slot1Id) > 0);
            bool sameWeapon = hasSlot1 && string.Equals(slot1Id, slot2Id, StringComparison.Ordinal);
            bool hasSlot2 = _takeFirearm && !string.IsNullOrWhiteSpace(slot2Id) && (profile == null || profile.Stash.GetCount(slot2Id) >= (sameWeapon ? 2 : 1));

            if (hasSlot1)
            {
                parts.Add(WeaponUiFormatter.GetWeaponDisplayName(slot1Id, cfg));
            }

            if (hasSlot2)
            {
                parts.Add(WeaponUiFormatter.GetWeaponDisplayName(slot2Id, cfg));
            }

            if (profile != null && profile.HasPackedHubLoadoutItems)
            {
                int packedAmmo = profile.GetTotalPackedLoadoutCount(ammoId);
                if (packedAmmo > 0)
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} Schuss", packedAmmo));
                }

                int bpItems = profile.LoadoutBackpackGrid.EntryCount;
                float bpWeightKg = profile.LoadoutBackpackGrid.ComputeTotalWeightKg(cfg, _session != null ? _session.WeaponCatalog : null);
                int secItems = profile.LoadoutSecureGrid.EntryCount;
                int secMax = profile.LoadoutSecureGrid.MaxEntries > 0
                    ? profile.LoadoutSecureGrid.MaxEntries
                    : Math.Max(1, profile.SecureContainerCapacity);
                if (bpItems > 0)
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "Rucksack: {0} Posten ({1:0.0} kg)", bpItems, bpWeightKg));
                }
                if (secItems > 0)
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "Secure: {0}/{1}", secItems, secMax));
                }
            }
            else
            {
                if (_ammoCount > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} Schuss", _ammoCount));
                if (_secureAntidote) parts.Add("Secure: Gegenmittel");
            }

            return parts.Count > 0 ? string.Join(" · ", parts) : "Unbewaffnet (Nur Basis-Ausrüstung)";
        }

    }
}
