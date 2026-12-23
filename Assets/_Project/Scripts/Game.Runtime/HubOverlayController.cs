using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit controller for the post-raid Summary / Debrief overlay.
    /// Thin presentation layer: reads current-run statistics and XP/level progression from
    /// <see cref="HubRaidSession.LastSummary"/> and emits user intent events.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class HubOverlayController : MonoBehaviour
    {
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _summaryScreen;
        private VisualElement _summaryCard;
        private Label _summaryContextLabel;
        private Label _summaryOutcomeTitle;
        private Label _summaryOutcomeSubtitle;
        private Label _summaryXpGained;
        private Label _summaryCreditsGained;
        private Label _summaryDurationValue;
        private Label _summaryDurationSub;
        private Label _summaryLootedItemsValue;
        private Label _summaryLootedItemsSub;
        private Label _summaryEarnedCreditsValue;
        private Label _summaryEarnedCreditsSub;
        private Label _summaryKillsValue;
        private Label _summaryKillsSub;
        private Label _summaryZombiesValue;
        private Label _summaryZombiesSub;
        private Label _summaryRaiderValue;
        private Label _summaryRaiderSub;
        private Label _summaryHeadshotsValue;
        private Label _summaryHeadshotsSub;
        private VisualElement _summaryXpPanel;
        private Label _summaryLevelLabel;
        private Label _summaryLevelUpBadge;
        private Label _summaryRunXpLabel;
        private VisualElement _xpBarFill;
        private Label _summaryXpProgressText;
        private Label _summaryXpRemainingText;
        private VisualElement _summaryContractsPanel;
        private VisualElement _summaryContractsList;
        private int _renderedContractSummaryCount;
        private Label _summaryCrewUpkeepLabel;
        private Label _summaryFooterHint;
        private Button _spectateSquadButton;
        private Button _returnHubButton;

        private HubRaidSession _lastSession;
        private bool _canSpectateTeammates;
        private string _coopWaitStatusHint;
        private bool _hiddenForSpectator;
        private string _sectorCode = string.Empty;
        private string _sectorName = string.Empty;
        private bool _isNightRaid;
        private bool _hasRaidContext;

        public VisualElement Root { get; private set; }
        public bool IsSummaryVisible => _summaryScreen != null && !_summaryScreen.ClassListContains("hidden");
        public bool IsSpectateButtonVisible => _spectateSquadButton != null && !_spectateSquadButton.ClassListContains("hidden");
        public string CurrentOutcomeTitle => _summaryOutcomeTitle != null ? _summaryOutcomeTitle.text : string.Empty;
        public string CurrentDurationText => _summaryDurationValue != null ? _summaryDurationValue.text : string.Empty;
        public string CurrentRaidContextText => _summaryContextLabel != null ? _summaryContextLabel.text : string.Empty;
        public bool IsContractSummaryVisible => _summaryContractsPanel != null && !_summaryContractsPanel.ClassListContains("hidden");
        public int RenderedContractSummaryCount => _renderedContractSummaryCount;

        public event Action ReturnToHubRequested;
        public event Action SpectateSquadRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null) _panelRenderer.sortingOrder = 50;
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
                if (_panelRenderer != null) _panelRenderer.sortingOrder = 50;
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
            }
        }

        private void OnDisable()
        {
            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            UnbindButtons();
            Root = null;
            _summaryScreen = null;
            _renderedContractSummaryCount = 0;
            _lastReloadVersion = -1;
        }

        public void SetRaidContext(string sectorCode, string sectorName, bool isNight)
        {
            _sectorCode = sectorCode != null ? sectorCode.Trim() : string.Empty;
            _sectorName = sectorName != null ? sectorName.Trim() : string.Empty;
            _isNightRaid = isNight;
            _hasRaidContext = !string.IsNullOrEmpty(_sectorCode) || !string.IsNullOrEmpty(_sectorName);
            Render();
        }

        public void ApplySessionState(HubRaidSession session)
        {
            _lastSession = session;
            Render();
        }

        public void SetCoopSpectateAvailability(bool canSpectateTeammates, string waitStatusHint = null)
        {
            if (_canSpectateTeammates == canSpectateTeammates &&
                string.Equals(_coopWaitStatusHint, waitStatusHint, StringComparison.Ordinal))
            {
                return;
            }

            _canSpectateTeammates = canSpectateTeammates;
            _coopWaitStatusHint = waitStatusHint;
            Render();
        }

        public void SetSummaryTemporarilyHiddenForSpectator(bool hiddenForSpectator)
        {
            if (_hiddenForSpectator == hiddenForSpectator)
            {
                return;
            }

            _hiddenForSpectator = hiddenForSpectator;
            Render();
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            UnbindButtons();
            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            _summaryScreen = Root.Q("summary-screen");
            _summaryCard = Root.Q("summary-card");
            _summaryContextLabel = Root.Q<Label>("summary-context-label");
            _summaryOutcomeTitle = Root.Q<Label>("summary-outcome-title");
            _summaryOutcomeSubtitle = Root.Q<Label>("summary-outcome-subtitle");
            _summaryXpGained = Root.Q<Label>("summary-xp-gained");
            _summaryCreditsGained = Root.Q<Label>("summary-credits-gained");
            _summaryDurationValue = Root.Q<Label>("summary-duration-value");
            _summaryDurationSub = Root.Q<Label>("summary-duration-sub");
            _summaryLootedItemsValue = Root.Q<Label>("summary-looted-items-value");
            _summaryLootedItemsSub = Root.Q<Label>("summary-looted-items-sub");
            _summaryEarnedCreditsValue = Root.Q<Label>("summary-earned-credits-value");
            _summaryEarnedCreditsSub = Root.Q<Label>("summary-earned-credits-sub");
            _summaryKillsValue = Root.Q<Label>("summary-kills-value");
            _summaryKillsSub = Root.Q<Label>("summary-kills-sub");
            _summaryZombiesValue = Root.Q<Label>("summary-zombies-value");
            _summaryZombiesSub = Root.Q<Label>("summary-zombies-sub");
            _summaryRaiderValue = Root.Q<Label>("summary-raider-value");
            _summaryRaiderSub = Root.Q<Label>("summary-raider-sub");
            _summaryHeadshotsValue = Root.Q<Label>("summary-headshots-value");
            _summaryHeadshotsSub = Root.Q<Label>("summary-headshots-sub");
            _summaryXpPanel = Root.Q("summary-xp-panel");
            _summaryLevelLabel = Root.Q<Label>("summary-level-label");
            _summaryLevelUpBadge = Root.Q<Label>("summary-level-up-badge");
            _summaryRunXpLabel = Root.Q<Label>("summary-run-xp-label");
            _xpBarFill = Root.Q("xp-bar-fill");
            _summaryXpProgressText = Root.Q<Label>("summary-xp-progress-text");
            _summaryXpRemainingText = Root.Q<Label>("summary-xp-remaining-text");
            _summaryContractsPanel = Root.Q("summary-contracts-panel");
            _summaryContractsList = Root.Q("summary-contracts-list");
            _summaryCrewUpkeepLabel = Root.Q<Label>("summary-crew-upkeep-label");
            _summaryFooterHint = Root.Q<Label>("summary-footer-hint");
            _spectateSquadButton = Root.Q<Button>("spectate-squad-button");
            _returnHubButton = Root.Q<Button>("return-hub-button");

            BindButtons();
            Render();
        }

        private void BindButtons()
        {
            if (_returnHubButton != null)
            {
                _returnHubButton.clicked += HandleReturnHub;
            }

            if (_spectateSquadButton != null)
            {
                _spectateSquadButton.clicked += HandleSpectateSquad;
            }
        }

        private void UnbindButtons()
        {
            if (_returnHubButton != null)
            {
                _returnHubButton.clicked -= HandleReturnHub;
            }

            if (_spectateSquadButton != null)
            {
                _spectateSquadButton.clicked -= HandleSpectateSquad;
            }
        }

        private void HandleReturnHub() => ReturnToHubRequested?.Invoke();
        private void HandleSpectateSquad() => SpectateSquadRequested?.Invoke();

        private void Render()
        {
            if (Root == null || Root.panel == null)
            {
                return;
            }

            bool showSummary = !_hiddenForSpectator && _lastSession != null && _lastSession.Phase == GameLoopPhase.RaidSummary;
            SetVisible(_summaryScreen, showSummary);
            if (showSummary)
            {
                RenderSummary();
            }
            else
            {
                _renderedContractSummaryCount = 0;
            }
        }

        private void RenderSummary()
        {
            RaidSummarySnapshot summary = _lastSession.LastSummary;
            if (summary == null)
            {
                return;
            }

            bool showNightXpBonus = summary.IsNightRaid && summary.Survived &&
                                    (summary.NightBonusXp > 0 || summary.NightXpMultiplier > 1.01f);
            int nightBonusPct = showNightXpBonus
                ? (int)Math.Round((summary.NightXpMultiplier - 1.0f) * 100f, MidpointRounding.AwayFromZero)
                : 0;
            if (showNightXpBonus && nightBonusPct <= 0)
            {
                nightBonusPct = 25;
            }

            if (_summaryContextLabel != null)
            {
                SetVisible(_summaryContextLabel, _hasRaidContext || showNightXpBonus);
                bool effectiveNight = _isNightRaid || summary.IsNightRaid;
                string tod = showNightXpBonus
                    ? string.Format(CultureInfo.InvariantCulture, "NACHT (+{0}% XP)", nightBonusPct)
                    : (effectiveNight ? "NACHT" : "TAG");
                if (_hasRaidContext)
                {
                    string sectorPart = !string.IsNullOrEmpty(_sectorCode) && !string.IsNullOrEmpty(_sectorName)
                        ? $"{_sectorCode} · {_sectorName}"
                        : (!string.IsNullOrEmpty(_sectorCode) ? _sectorCode : _sectorName);
                    _summaryContextLabel.text = $"{sectorPart} · {tod}";
                }
                else if (showNightXpBonus)
                {
                    _summaryContextLabel.text = tod;
                }
            }

            string cardOutcomeClass = summary.Outcome switch
            {
                RaidOutcome.Extracted => "summary-extracted",
                RaidOutcome.ExtractedInfected => "summary-mia",
                RaidOutcome.DiedZombified => "summary-zombified",
                RaidOutcome.DiedMia => "summary-mia",
                _ => "summary-died"
            };

            string titleOutcomeClass = summary.Outcome switch
            {
                RaidOutcome.Extracted => "outcome-extracted",
                RaidOutcome.ExtractedInfected => "outcome-mia",
                RaidOutcome.DiedZombified => "outcome-zombified",
                RaidOutcome.DiedMia => "outcome-mia",
                _ => "outcome-died"
            };

            if (_summaryCard != null)
            {
                _summaryCard.RemoveFromClassList("summary-extracted");
                _summaryCard.RemoveFromClassList("summary-died");
                _summaryCard.RemoveFromClassList("summary-zombified");
                _summaryCard.RemoveFromClassList("summary-mia");
                _summaryCard.AddToClassList(cardOutcomeClass);
            }

            if (_summaryOutcomeTitle != null)
            {
                _summaryOutcomeTitle.RemoveFromClassList("outcome-extracted");
                _summaryOutcomeTitle.RemoveFromClassList("outcome-died");
                _summaryOutcomeTitle.RemoveFromClassList("outcome-zombified");
                _summaryOutcomeTitle.RemoveFromClassList("outcome-mia");
                _summaryOutcomeTitle.AddToClassList(titleOutcomeClass);
                _summaryOutcomeTitle.text = summary.Outcome switch
                {
                    RaidOutcome.Extracted => "EXTRAHIERT",
                    RaidOutcome.ExtractedInfected => "INFIZIERT EXTRAHIERT",
                    RaidOutcome.DiedZombified => "ZOMBIFIZIERT",
                    RaidOutcome.DiedMia => "ZEIT ABGELAUFEN (MIA)",
                    _ => "GESTORBEN"
                };
            }

            if (_summaryOutcomeSubtitle != null)
            {
                _summaryOutcomeSubtitle.text = summary.Outcome switch
                {
                    RaidOutcome.Extracted => "Loadout und Loot erfolgreich in den Stash gebracht.",
                    RaidOutcome.ExtractedInfected => "Loot gesichert — aber du bist infiziert! Behandlung im Hub nötig.",
                    RaidOutcome.DiedZombified => "Infektions-Timer abgelaufen. Ausrüstung verloren, Secure Container & XP gerettet.",
                    RaidOutcome.DiedMia => "Raid-Timer abgelaufen. Ausrüstung verloren, Secure Container & XP gerettet.",
                    _ => "Mitgeführte Ausrüstung & Loot verloren. Stash, Secure Container & XP bleiben erhalten."
                };
            }

            if (_summaryXpGained != null)
            {
                _summaryXpGained.text = showNightXpBonus
                    ? string.Format(CultureInfo.InvariantCulture, "+{0} XP (inkl. +{1}% Nacht-Bonus)", summary.EarnedXp, nightBonusPct)
                    : string.Format(CultureInfo.InvariantCulture, "+{0} XP", summary.EarnedXp);
            }

            if (_summaryCreditsGained != null)
            {
                _summaryCreditsGained.text = string.Format(CultureInfo.InvariantCulture, "+{0} CR", summary.EarnedCredits);
            }

            if (_summaryDurationValue != null)
            {
                _summaryDurationValue.text = FormatDurationMmSs(summary.RaidDurationSeconds);
            }

            if (_summaryDurationSub != null)
            {
                _summaryDurationSub.text = summary.Survived ? "Erfolgreiche Einsatzzeit" : "Überlebenszeit im Run";
            }

            if (_summaryLootedItemsValue != null)
            {
                _summaryLootedItemsValue.text = summary.LootedItemCount == 1
                    ? "1 Item"
                    : string.Format(CultureInfo.InvariantCulture, "{0} Items", summary.LootedItemCount);
            }

            if (_summaryLootedItemsSub != null)
            {
                _summaryLootedItemsSub.text = summary.Survived
                    ? "Im Run gesichert"
                    : "Im Run eingesammelt";
            }

            if (_summaryEarnedCreditsValue != null)
            {
                _summaryEarnedCreditsValue.text = string.Format(CultureInfo.InvariantCulture, "+{0} CR", summary.EarnedCredits);
            }

            if (_summaryEarnedCreditsSub != null)
            {
                _summaryEarnedCreditsSub.text = summary.Survived
                    ? "Einsatz-Prämie"
                    : "Kein Einsatz-Bonus";
            }

            bool hasSplitBreakdown = summary.TotalKills == 0 || (summary.ZombieKills + summary.RaiderKills) > 0;

            if (_summaryKillsValue != null)
            {
                _summaryKillsValue.text = summary.TotalKills.ToString(CultureInfo.InvariantCulture);
            }

            if (_summaryKillsSub != null)
            {
                _summaryKillsSub.text = summary.TotalKills == 1 ? "Gegner eliminiert" : "Alle Gegner";
            }

            if (_summaryZombiesValue != null)
            {
                _summaryZombiesValue.text = hasSplitBreakdown
                    ? summary.ZombieKills.ToString(CultureInfo.InvariantCulture)
                    : "—";
            }

            if (_summaryZombiesSub != null)
            {
                _summaryZombiesSub.text = hasSplitBreakdown
                    ? "Infizierte eliminiert"
                    : "Nicht aufgeschlüsselt";
            }

            if (_summaryRaiderValue != null)
            {
                _summaryRaiderValue.text = hasSplitBreakdown
                    ? summary.RaiderKills.ToString(CultureInfo.InvariantCulture)
                    : "—";
            }

            if (_summaryRaiderSub != null)
            {
                _summaryRaiderSub.text = hasSplitBreakdown
                    ? "Plünderer eliminiert"
                    : "Nicht aufgeschlüsselt";
            }

            if (_summaryHeadshotsValue != null)
            {
                _summaryHeadshotsValue.text = hasSplitBreakdown
                    ? summary.HeadshotKills.ToString(CultureInfo.InvariantCulture)
                    : "—";
            }

            if (_summaryHeadshotsSub != null)
            {
                if (!hasSplitBreakdown)
                {
                    _summaryHeadshotsSub.text = "Nicht aufgeschlüsselt";
                }
                else if (summary.TotalKills > 0)
                {
                    int pct = (int)Math.Round(summary.HeadshotRatePercent, MidpointRounding.AwayFromZero);
                    _summaryHeadshotsSub.text = string.Format(CultureInfo.InvariantCulture, "{0} % Quote", pct);
                }
                else
                {
                    _summaryHeadshotsSub.text = "Keine Kills";
                }
            }

            RenderXpProgress(summary);
            RenderContractProgress(summary);
            RenderCrewUpkeep(_lastSession.LastCrewUpkeep);

            SetVisible(_spectateSquadButton, _canSpectateTeammates);
            if (_summaryFooterHint != null)
            {
                _summaryFooterHint.text = !string.IsNullOrWhiteSpace(_coopWaitStatusHint)
                    ? _coopWaitStatusHint
                    : (_canSpectateTeammates
                        ? "EXTRAHIERT · Warte auf aktive Mitspieler … (Fortschritt gespeichert)"
                        : "Stash & Profil aktualisiert");
            }
        }

        private void RenderXpProgress(RaidSummarySnapshot summary)
        {
            if (_summaryXpPanel != null)
            {
                _summaryXpPanel.EnableInClassList("xp-panel-levelup", summary.LeveledUp);
                _summaryXpPanel.EnableInClassList("xp-panel-max", summary.IsMaxLevel);
            }

            if (_summaryLevelLabel != null)
            {
                if (summary.IsMaxLevel)
                {
                    _summaryLevelLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "LEVEL {0} · MAX",
                        summary.PlayerLevelAfter);
                }
                else
                {
                    string rankTitle = PlayerLevelCurve.GetRankTitleDe(summary.PlayerLevelAfter).ToUpperInvariant();
                    _summaryLevelLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "LEVEL {0} · {1}",
                        summary.PlayerLevelAfter,
                        rankTitle);
                }
            }

            if (_summaryLevelUpBadge != null)
            {
                SetVisible(_summaryLevelUpBadge, summary.LeveledUp);
                if (summary.LeveledUp)
                {
                    _summaryLevelUpBadge.text = summary.SkillPointsGained > 0
                        ? string.Format(
                            CultureInfo.InvariantCulture,
                            "LEVEL UP! · {0} → {1} (+{2} SP)",
                            summary.PlayerLevelBefore,
                            summary.PlayerLevelAfter,
                            summary.SkillPointsGained)
                        : string.Format(
                            CultureInfo.InvariantCulture,
                            "LEVEL UP! · {0} → {1}",
                            summary.PlayerLevelBefore,
                            summary.PlayerLevelAfter);
                }
            }

            if (_summaryRunXpLabel != null)
            {
                bool showNightXp = summary.IsNightRaid && summary.Survived &&
                                   (summary.NightBonusXp > 0 || summary.NightXpMultiplier > 1.01f);
                _summaryRunXpLabel.text = showNightXp
                    ? string.Format(CultureInfo.InvariantCulture, "+{0} XP in diesem Run (inkl. +{1} Nacht-Bonus)", summary.EarnedXp, summary.NightBonusXp)
                    : string.Format(CultureInfo.InvariantCulture, "+{0} XP in diesem Run", summary.EarnedXp);
            }

            if (_xpBarFill != null)
            {
                float fillPercent = summary.IsMaxLevel
                    ? 100f
                    : Mathf.Clamp(summary.LevelProgress01 * 100f, 0f, 100f);
                _xpBarFill.style.width = new Length(fillPercent, LengthUnit.Percent);
                _xpBarFill.EnableInClassList("xp-bar-fill-levelup", summary.LeveledUp);
                _xpBarFill.EnableInClassList("xp-bar-fill-max", summary.IsMaxLevel);
            }

            if (_summaryXpProgressText != null)
            {
                _summaryXpProgressText.text = summary.IsMaxLevel
                    ? string.Format(CultureInfo.InvariantCulture, "MAX-STUFE · {0} XP", summary.TotalXpAfter)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1} XP",
                        summary.XpInCurrentLevel,
                        summary.XpRequiredForCurrentLevel);
            }

            if (_summaryXpRemainingText != null)
            {
                _summaryXpRemainingText.text = summary.IsMaxLevel
                    ? "Maximale Stufe erreicht"
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Noch {0} XP bis Level {1}",
                        summary.XpToNextLevel,
                        summary.PlayerLevelAfter + 1);
            }
        }

        private void RenderContractProgress(RaidSummarySnapshot summary)
        {
            if (_summaryContractsPanel == null || _summaryContractsList == null)
            {
                _renderedContractSummaryCount = 0;
                return;
            }

            _summaryContractsList.Clear();
            var entries = summary != null ? summary.ContractProgressSummaries : null;
            if (entries == null || entries.Count == 0)
            {
                _renderedContractSummaryCount = 0;
                SetVisible(_summaryContractsPanel, false);
                return;
            }

            int count = Math.Min(4, entries.Count);
            _renderedContractSummaryCount = count;
            SetVisible(_summaryContractsPanel, true);

            for (int i = 0; i < count; i++)
            {
                RaidContractProgressSummaryEntry entry = entries[i];
                var row = new VisualElement();
                row.AddToClassList("summary-contract-row");
                if (i == count - 1)
                {
                    row.AddToClassList("summary-contract-row-last");
                }

                string pillText;
                string pillClass;
                if (entry.LostOnDeath)
                {
                    row.AddToClassList("summary-contract-row-lost");
                    pillText = "BEI TOD VERFALLEN";
                    pillClass = "summary-contract-pill-lost";
                }
                else if (entry.CompletedNow)
                {
                    row.AddToClassList("summary-contract-row-ready");
                    pillText = "ABGABEREIT IM BUNKER";
                    pillClass = "summary-contract-pill-ready";
                }
                else
                {
                    pillText = string.Format(
                        CultureInfo.InvariantCulture,
                        "+{0} ({1}/{2})",
                        entry.DeltaCommitted,
                        entry.NewCount,
                        entry.RequiredCount);
                    pillClass = "summary-contract-pill-progress";
                }

                var copy = new VisualElement();
                copy.AddToClassList("summary-contract-copy");

                var titleLbl = new Label(entry.TitleDe);
                titleLbl.AddToClassList("summary-contract-title");
                copy.Add(titleLbl);

                var objLbl = new Label(entry.ObjectiveTextDe);
                objLbl.AddToClassList("summary-contract-obj");
                copy.Add(objLbl);

                var pill = new Label(pillText);
                pill.AddToClassList("summary-contract-pill");
                pill.AddToClassList(pillClass);

                row.Add(copy);
                row.Add(pill);
                _summaryContractsList.Add(row);
            }
        }

        private void RenderCrewUpkeep(CrewUpkeepResult upkeep)
        {
            if (_summaryCrewUpkeepLabel == null)
            {
                return;
            }

            bool hasRelevantUpkeep = upkeep != null &&
                                     (upkeep.Consumed ||
                                      upkeep.FoodRequired > 0 ||
                                      upkeep.WaterRequired > 0 ||
                                      upkeep.StatusAfter == CrewSupplyStatus.Undersupplied);
            SetVisible(_summaryCrewUpkeepLabel, hasRelevantUpkeep);
            if (!hasRelevantUpkeep)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(upkeep.MessageDe))
            {
                _summaryCrewUpkeepLabel.text = string.Format(CultureInfo.InvariantCulture, "CREW-RATIONEN: {0}", upkeep.MessageDe);
                return;
            }

            string statusText = upkeep.StatusAfter == CrewSupplyStatus.Undersupplied ? "Unterversorgt" : "Versorgt";
            _summaryCrewUpkeepLabel.text = string.Format(
                CultureInfo.InvariantCulture,
                "CREW-RATIONEN: -{0} Konserve(n), -{1} Wasser · {2}",
                upkeep.FoodConsumed,
                upkeep.WaterConsumed,
                statusText);
        }

        private static string FormatDurationMmSs(double seconds)
        {
            int totalSeconds = Math.Max(0, (int)Math.Round(seconds));
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", mins, secs);
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null)
            {
                return;
            }

            if (visible)
            {
                element.RemoveFromClassList("hidden");
            }
            else
            {
                element.AddToClassList("hidden");
            }
        }
    }
}
