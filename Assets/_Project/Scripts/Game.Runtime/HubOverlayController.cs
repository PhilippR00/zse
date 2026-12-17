using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit controller for the post-raid Summary / Debrief overlay (BUG-009: legacy Sprint-1/2 Hub popup removed;
    /// the full 8-tab 3D Hub lives exclusively in <c>Hub_Bunker.unity</c> via <see cref="HubBunkerUiController"/>).
    /// Thin presentation layer: reads <see cref="HubRaidSession"/> and emits user intent events.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class HubOverlayController : MonoBehaviour
    {
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _summaryScreen;
        private Label _summaryOutcomeTitle;
        private Label _summaryOutcomeSubtitle;
        private Label _summaryXpGained;
        private Label _summaryCreditsGained;
        private Label _summaryDurationValue;
        private Label _summaryKillsValue;
        private Label _summaryTotalXpValue;
        private Label _summaryTotalCreditsValue;
        private VisualElement _summaryRetainedList;
        private VisualElement _summarySecureList;
        private VisualElement _summaryLostList;
        private Label _summaryFooterHint;
        private Button _spectateSquadButton;
        private Button _returnHubButton;

        private HubRaidSession _lastSession;
        private bool _canSpectateTeammates;
        private string _coopWaitStatusHint;
        private bool _hiddenForSpectator;

        public VisualElement Root { get; private set; }
        public bool IsSummaryVisible => _summaryScreen != null && !_summaryScreen.ClassListContains("hidden");
        public bool IsSpectateButtonVisible => _spectateSquadButton != null && !_spectateSquadButton.ClassListContains("hidden");
        public string CurrentOutcomeTitle => _summaryOutcomeTitle != null ? _summaryOutcomeTitle.text : string.Empty;

        public event Action ReturnToHubRequested;
        public event Action SpectateSquadRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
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
            _summaryOutcomeTitle = Root.Q<Label>("summary-outcome-title");
            _summaryOutcomeSubtitle = Root.Q<Label>("summary-outcome-subtitle");
            _summaryXpGained = Root.Q<Label>("summary-xp-gained");
            _summaryCreditsGained = Root.Q<Label>("summary-credits-gained");
            _summaryDurationValue = Root.Q<Label>("summary-duration-value");
            _summaryKillsValue = Root.Q<Label>("summary-kills-value");
            _summaryTotalXpValue = Root.Q<Label>("summary-total-xp-value");
            _summaryTotalCreditsValue = Root.Q<Label>("summary-total-credits-value");
            _summaryRetainedList = Root.Q("summary-retained-list");
            _summarySecureList = Root.Q("summary-secure-list");
            _summaryLostList = Root.Q("summary-lost-list");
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

        private void HandleReturnHub()
        {
            ReturnToHubRequested?.Invoke();
        }

        private void HandleSpectateSquad()
        {
            SpectateSquadRequested?.Invoke();
        }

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

            if (_summaryOutcomeTitle != null)
            {
                _summaryOutcomeTitle.RemoveFromClassList("outcome-extracted");
                _summaryOutcomeTitle.RemoveFromClassList("outcome-died");
                _summaryOutcomeTitle.AddToClassList(summary.Survived ? "outcome-extracted" : "outcome-died");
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
                _summaryDurationValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", summary.RaidDurationSeconds);
            }

            if (_summaryKillsValue != null)
            {
                _summaryKillsValue.text = summary.Kills.ToString(CultureInfo.InvariantCulture);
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

        private static void PopulateItemList(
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
                var row = new VisualElement();
                row.AddToClassList("item-row");

                var nameLabel = new Label(config.GetDisplayName(stack.ItemId));
                nameLabel.AddToClassList("item-name");

                var qtyLabel = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", stack.Quantity));
                qtyLabel.AddToClassList("item-qty");
                if (!string.Equals(qtyClass, "item-qty", StringComparison.Ordinal))
                {
                    qtyLabel.AddToClassList(qtyClass);
                }

                row.Add(nameLabel);
                row.Add(qtyLabel);
                container.Add(row);
            }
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
