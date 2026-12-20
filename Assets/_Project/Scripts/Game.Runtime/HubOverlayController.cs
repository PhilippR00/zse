using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit controller for the post-raid Summary / Debrief overlay.
    /// Thin presentation layer: reads <see cref="HubRaidSession"/> and emits user intent events.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class HubOverlayController : MonoBehaviour
    {
        private readonly ItemIconLookup _iconLookup = new ItemIconLookup();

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
        private Label _summaryKillsValue;
        private Label _summaryLootValue;
        private Label _summaryTotalXpValue;
        private Label _summaryTotalCreditsValue;
        private VisualElement _summaryRetainedList;
        private VisualElement _summarySecureList;
        private VisualElement _summaryLostList;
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
            _summaryKillsValue = Root.Q<Label>("summary-kills-value");
            _summaryLootValue = Root.Q<Label>("summary-loot-value");
            _summaryTotalXpValue = Root.Q<Label>("summary-total-xp-value");
            _summaryTotalCreditsValue = Root.Q<Label>("summary-total-credits-value");
            _summaryRetainedList = Root.Q("summary-retained-list");
            _summarySecureList = Root.Q("summary-secure-list");
            _summaryLostList = Root.Q("summary-lost-list");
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
        }

        private void RenderSummary()
        {
            RaidSummarySnapshot summary = _lastSession.LastSummary;
            if (summary == null)
            {
                return;
            }

            ItemsAndLoadoutsConfig cfg = _lastSession.Config;

            if (_summaryContextLabel != null)
            {
                SetVisible(_summaryContextLabel, _hasRaidContext);
                if (_hasRaidContext)
                {
                    string tod = _isNightRaid ? "NACHT" : "TAG";
                    string sectorPart = !string.IsNullOrEmpty(_sectorCode) && !string.IsNullOrEmpty(_sectorName)
                        ? $"{_sectorCode} · {_sectorName}"
                        : (!string.IsNullOrEmpty(_sectorCode) ? _sectorCode : _sectorName);
                    _summaryContextLabel.text = $"{sectorPart} · {tod}";
                    _summaryContextLabel.style.marginBottom = 2f;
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
                _summaryXpGained.text = string.Format(CultureInfo.InvariantCulture, "+{0} XP", summary.XpGained);
            }

            if (_summaryCreditsGained != null)
            {
                _summaryCreditsGained.text = string.Format(CultureInfo.InvariantCulture, "+{0} CR", summary.CreditsGained);
            }

            if (_summaryDurationValue != null)
            {
                _summaryDurationValue.text = FormatDurationMmSs(summary.RaidDurationSeconds);
            }

            if (_summaryKillsValue != null)
            {
                _summaryKillsValue.text = summary.Kills.ToString(CultureInfo.InvariantCulture);
            }

            if (_summaryLootValue != null)
            {
                int securedValueCredits = ComputeStackListValueCredits(summary.RetainedToStash, cfg);
                _summaryLootValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", securedValueCredits);
            }

            if (_summaryTotalXpValue != null)
            {
                _summaryTotalXpValue.text = string.Format(CultureInfo.InvariantCulture, "{0} XP", summary.TotalXpAfter);
            }

            if (_summaryTotalCreditsValue != null)
            {
                _summaryTotalCreditsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", summary.TotalCreditsAfter);
            }

            PopulateItemList(_summaryRetainedList, summary.RetainedToStash, cfg, "Keine Gegenstände in den Stash überführt.", "item-qty");
            PopulateItemList(_summarySecureList, summary.SavedBySecureContainer, cfg, "Secure Container leer.", "item-qty-secure");
            PopulateItemList(_summaryLostList, summary.LostOnDeath, cfg, "Kein Verlust.", "item-qty-lost");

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

            _summaryCrewUpkeepLabel.style.marginBottom = 8f;
            _summaryCrewUpkeepLabel.style.flexShrink = 0f;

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

        private void PopulateItemList(
            VisualElement container,
            IReadOnlyList<ItemStack> items,
            ItemsAndLoadoutsConfig config,
            string emptyMessage,
            string qtyClass)
        {
            if (container == null)
            {
                return;
            }

            container.Clear();
            if (items == null || items.Count == 0)
            {
                var empty = new Label(emptyMessage);
                empty.AddToClassList("empty-hint");
                container.Add(empty);
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                ItemStack stack = items[i];
                ItemDefinition def = null;
                bool hasDef = config != null && config.TryGetItem(stack.ItemId, out def) && def != null;
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                string displayName = hasDef ? def.DisplayName : (config != null ? config.GetDisplayName(stack.ItemId) : stack.ItemId);

                var row = new VisualElement();
                row.AddToClassList("item-row");

                var icon = new VisualElement();
                icon.pickingMode = PickingMode.Ignore;
                icon.style.width = 24f;
                icon.style.height = 24f;
                icon.style.marginRight = 8f;
                icon.style.flexShrink = 0f;
                icon.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
                icon.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
                icon.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
                icon.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
                Texture2D tex = _iconLookup.Resolve(stack.ItemId, cat);
                if (tex != null)
                {
                    icon.style.backgroundImage = new StyleBackground(tex);
                }

                var nameLabel = new Label(displayName);
                nameLabel.AddToClassList("item-name");
                nameLabel.style.flexGrow = 1f;

                var qtyLabel = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", stack.Quantity));
                qtyLabel.AddToClassList("item-qty");
                if (!string.Equals(qtyClass, "item-qty", StringComparison.Ordinal))
                {
                    qtyLabel.AddToClassList(qtyClass);
                }

                row.Add(icon);
                row.Add(nameLabel);

                if (hasDef && def.ValueCredits > 0)
                {
                    var valLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} CR", def.ValueCredits * stack.Quantity));
                    valLabel.AddToClassList("empty-hint");
                    valLabel.style.paddingTop = 0f;
                    valLabel.style.marginLeft = 8f;
                    valLabel.style.flexShrink = 0f;
                    row.Add(valLabel);
                }

                row.Add(qtyLabel);
                container.Add(row);
            }
        }

        private static int ComputeStackListValueCredits(IReadOnlyList<ItemStack> items, ItemsAndLoadoutsConfig config)
        {
            if (items == null || config == null)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (config.TryGetItem(items[i].ItemId, out ItemDefinition def) && def.ValueCredits > 0 && items[i].Quantity > 0)
                {
                    total += def.ValueCredits * items[i].Quantity;
                }
            }

            return total;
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
