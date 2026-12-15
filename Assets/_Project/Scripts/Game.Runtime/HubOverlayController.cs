using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit controller for the Hub Loadout/Stash overlay and the Raid Summary screen.
    /// Thin presentation layer: reads <see cref="HubRaidSession"/> and emits user intent events.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class HubOverlayController : MonoBehaviour
    {
        private const int AmmoStep = 12;

        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _hubScreen;
        private VisualElement _summaryScreen;
        private Label _hubCreditsValue;
        private Label _hubXpValue;
        private Label _hubRaidsValue;
        private VisualElement _hubInfectionBanner;
        private Label _hubInfectionDetail;
        private Button _hubTreatButton;
        private VisualElement _stashList;
        private Button _toggleMeleeButton;
        private Button _toggleFirearmButton;
        private Button _ammoMinusButton;
        private Label _ammoCountValue;
        private Button _ammoPlusButton;
        private Button _toggleSecureAntidoteButton;
        private Button _toggleTimeOfDayButton;
        private Label _hubStatusHint;
        private Button _startRaidButton;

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
        private Button _returnHubButton;

        private HubRaidSession _lastSession;
        private int _hubTreatmentCostCredits = 200;
        private bool _takeMelee = true;
        private bool _takeFirearm = true;
        private int _ammoCount = 24;
        private bool _secureAntidote = true;
        private RaidTimeOfDayPreset _timeOfDayPreset = RaidTimeOfDayPreset.LateAutumnDay;

        public VisualElement Root { get; private set; }
        public bool IsHubVisible => _hubScreen != null && !_hubScreen.ClassListContains("hidden");
        public bool IsSummaryVisible => _summaryScreen != null && !_summaryScreen.ClassListContains("hidden");
        public string CurrentOutcomeTitle => _summaryOutcomeTitle != null ? _summaryOutcomeTitle.text : string.Empty;

        public event Action<LoadoutSelection> StartRaidRequested;
        public event Action ReturnToHubRequested;
        public event Action HubTreatmentRequested;
        public event Action ToggleTimeOfDayRequested;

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
            _hubScreen = null;
            _summaryScreen = null;
            _lastReloadVersion = -1;
        }

        public LoadoutSelection GetSelectedLoadout()
        {
            return new LoadoutSelection(_takeMelee, _takeFirearm, _ammoCount, _secureAntidote);
        }

        public void SetSelectedLoadout(LoadoutSelection selection)
        {
            _takeMelee = selection.TakeMelee;
            _takeFirearm = selection.TakeFirearm;
            _ammoCount = selection.AmmoCount;
            _secureAntidote = selection.PutAntidoteInSecureContainer;
            Render();
        }

        public void SetTimeOfDayPreset(RaidTimeOfDayPreset preset)
        {
            _timeOfDayPreset = preset;
            Render();
        }

        public void ApplySessionState(HubRaidSession session, int hubTreatmentCostCredits = 200)
        {
            _lastSession = session;
            _hubTreatmentCostCredits = Math.Max(0, hubTreatmentCostCredits);
            ClampLoadoutToStash();
            Render();
        }

        public void ResetState()
        {
            var defaultSession = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            LoadoutSelection def = defaultSession.Config.CreateDefaultLoadoutSelection();
            _takeMelee = def.TakeMelee;
            _takeFirearm = def.TakeFirearm;
            _ammoCount = def.AmmoCount;
            _secureAntidote = def.PutAntidoteInSecureContainer;
            ApplySessionState(defaultSession, hubTreatmentCostCredits: 200);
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

            _hubScreen = Root.Q("hub-screen");
            _summaryScreen = Root.Q("summary-screen");
            _hubCreditsValue = Root.Q<Label>("hub-credits-value");
            _hubXpValue = Root.Q<Label>("hub-xp-value");
            _hubRaidsValue = Root.Q<Label>("hub-raids-value");
            _hubInfectionBanner = Root.Q("hub-infection-banner");
            _hubInfectionDetail = Root.Q<Label>("hub-infection-detail");
            _hubTreatButton = Root.Q<Button>("hub-treat-button");
            _stashList = Root.Q("stash-list");
            _toggleMeleeButton = Root.Q<Button>("toggle-melee-button");
            _toggleFirearmButton = Root.Q<Button>("toggle-firearm-button");
            _ammoMinusButton = Root.Q<Button>("ammo-minus-button");
            _ammoCountValue = Root.Q<Label>("ammo-count-value");
            _ammoPlusButton = Root.Q<Button>("ammo-plus-button");
            _toggleSecureAntidoteButton = Root.Q<Button>("toggle-secure-antidote-button");
            _toggleTimeOfDayButton = Root.Q<Button>("toggle-timeofday-button");
            _hubStatusHint = Root.Q<Label>("hub-status-hint");
            _startRaidButton = Root.Q<Button>("start-raid-button");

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
            _returnHubButton = Root.Q<Button>("return-hub-button");

            BindButtons();
            Render();
        }

        private void BindButtons()
        {
            if (_toggleMeleeButton != null) _toggleMeleeButton.clicked += HandleToggleMelee;
            if (_toggleFirearmButton != null) _toggleFirearmButton.clicked += HandleToggleFirearm;
            if (_ammoMinusButton != null) _ammoMinusButton.clicked += HandleAmmoMinus;
            if (_ammoPlusButton != null) _ammoPlusButton.clicked += HandleAmmoPlus;
            if (_toggleSecureAntidoteButton != null) _toggleSecureAntidoteButton.clicked += HandleToggleSecureAntidote;
            if (_toggleTimeOfDayButton != null) _toggleTimeOfDayButton.clicked += HandleToggleTimeOfDay;
            if (_startRaidButton != null) _startRaidButton.clicked += HandleStartRaid;
            if (_returnHubButton != null) _returnHubButton.clicked += HandleReturnHub;
            if (_hubTreatButton != null) _hubTreatButton.clicked += HandleHubTreat;
        }

        private void UnbindButtons()
        {
            if (_toggleMeleeButton != null) _toggleMeleeButton.clicked -= HandleToggleMelee;
            if (_toggleFirearmButton != null) _toggleFirearmButton.clicked -= HandleToggleFirearm;
            if (_ammoMinusButton != null) _ammoMinusButton.clicked -= HandleAmmoMinus;
            if (_ammoPlusButton != null) _ammoPlusButton.clicked -= HandleAmmoPlus;
            if (_toggleSecureAntidoteButton != null) _toggleSecureAntidoteButton.clicked -= HandleToggleSecureAntidote;
            if (_toggleTimeOfDayButton != null) _toggleTimeOfDayButton.clicked -= HandleToggleTimeOfDay;
            if (_startRaidButton != null) _startRaidButton.clicked -= HandleStartRaid;
            if (_returnHubButton != null) _returnHubButton.clicked -= HandleReturnHub;
            if (_hubTreatButton != null) _hubTreatButton.clicked -= HandleHubTreat;
        }

        private void HandleToggleMelee()
        {
            _takeMelee = !_takeMelee;
            ClampLoadoutToStash();
            Render();
        }

        private void HandleToggleFirearm()
        {
            _takeFirearm = !_takeFirearm;
            ClampLoadoutToStash();
            Render();
        }

        private void HandleAmmoMinus()
        {
            _ammoCount = Math.Max(0, _ammoCount - AmmoStep);
            Render();
        }

        private void HandleAmmoPlus()
        {
            int maxAmmo = _lastSession != null
                ? Math.Min(_lastSession.Config.MaxAmmoPerRaid, _lastSession.Profile.Stash.GetCount(_lastSession.Config.AmmoItemId))
                : 48;
            _ammoCount = Math.Min(maxAmmo, _ammoCount + AmmoStep);
            Render();
        }

        private void HandleToggleSecureAntidote()
        {
            _secureAntidote = !_secureAntidote;
            ClampLoadoutToStash();
            Render();
        }

        private void HandleStartRaid()
        {
            StartRaidRequested?.Invoke(GetSelectedLoadout());
        }

        private void HandleReturnHub()
        {
            ReturnToHubRequested?.Invoke();
        }

        private void HandleHubTreat()
        {
            HubTreatmentRequested?.Invoke();
        }

        private void HandleToggleTimeOfDay()
        {
            ToggleTimeOfDayRequested?.Invoke();
        }

        private void ClampLoadoutToStash()
        {
            if (_lastSession == null)
            {
                return;
            }

            InventoryContainer stash = _lastSession.Profile.Stash;
            ItemsAndLoadoutsConfig cfg = _lastSession.Config;

            if (stash.GetCount(cfg.MeleeWeaponId) <= 0) _takeMelee = false;
            if (stash.GetCount(cfg.FirearmWeaponId) <= 0) _takeFirearm = false;
            if (stash.GetCount(cfg.AntidoteItemId) <= 0) _secureAntidote = false;

            int maxAmmo = Math.Min(cfg.MaxAmmoPerRaid, stash.GetCount(cfg.AmmoItemId));
            _ammoCount = Math.Clamp(_ammoCount, 0, maxAmmo);
        }

        private void Render()
        {
            if (Root == null || Root.panel == null || _lastSession == null)
            {
                return;
            }

            SetVisible(_hubScreen, _lastSession.Phase == GameLoopPhase.Hub);
            SetVisible(_summaryScreen, _lastSession.Phase == GameLoopPhase.RaidSummary);

            if (_lastSession.Phase == GameLoopPhase.Hub)
            {
                RenderHub();
            }
            else if (_lastSession.Phase == GameLoopPhase.RaidSummary)
            {
                RenderSummary();
            }
        }

        private void RenderHub()
        {
            PlayerProfileState profile = _lastSession.Profile;
            ItemsAndLoadoutsConfig cfg = _lastSession.Config;

            if (_hubCreditsValue != null)
            {
                _hubCreditsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", profile.Credits);
            }

            if (_hubXpValue != null)
            {
                _hubXpValue.text = string.Format(CultureInfo.InvariantCulture, "{0} XP", profile.Xp);
            }

            if (_hubRaidsValue != null)
            {
                _hubRaidsValue.text = string.Format(CultureInfo.InvariantCulture, "RAIDS: {0}", profile.RaidsCompleted);
            }

            bool infected = profile.IsInfectedInHub;
            SetVisible(_hubInfectionBanner, infected);
            if (_hubTreatButton != null)
            {
                bool canAfford = profile.Credits >= _hubTreatmentCostCredits;
                _hubTreatButton.text = string.Format(CultureInfo.InvariantCulture, "BEHANDELN ({0} CR)", _hubTreatmentCostCredits);
                _hubTreatButton.SetEnabled(infected && canAfford);
            }

            if (_hubInfectionDetail != null && infected)
            {
                bool canAfford = profile.Credits >= _hubTreatmentCostCredits;
                _hubInfectionDetail.text = canAfford
                    ? "Infiziert extrahiert. Dekontamination im Hub vor dem nächsten Raid erforderlich."
                    : string.Format(CultureInfo.InvariantCulture, "Nicht genug Credits ({0} CR benötigt).", _hubTreatmentCostCredits);
            }

            PopulateItemList(_stashList, profile.Stash.ToSortedList(), cfg, "Stash ist leer (unbewaffneter Einsatz möglich).", "item-qty");

            bool hasMeleeInStash = profile.Stash.GetCount(cfg.MeleeWeaponId) > 0;
            bool hasFirearmInStash = profile.Stash.GetCount(cfg.FirearmWeaponId) > 0;
            bool hasAntidoteInStash = profile.Stash.GetCount(cfg.AntidoteItemId) > 0;
            int availAmmo = profile.Stash.GetCount(cfg.AmmoItemId);

            UpdateToggle(_toggleMeleeButton, _takeMelee && hasMeleeInStash, hasMeleeInStash, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleFirearmButton, _takeFirearm && hasFirearmInStash, hasFirearmInStash, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleSecureAntidoteButton, _secureAntidote && hasAntidoteInStash, hasAntidoteInStash, "GESCHÜTZT", "NICHT DABEI", "toggle-secure");

            if (_toggleTimeOfDayButton != null)
            {
                bool isNight = _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight;
                _toggleTimeOfDayButton.RemoveFromClassList("toggle-on");
                _toggleTimeOfDayButton.RemoveFromClassList("toggle-night");
                _toggleTimeOfDayButton.AddToClassList(isNight ? "toggle-night" : "toggle-on");
                _toggleTimeOfDayButton.text = isNight ? "NACHT · LAMPE" : "SPÄTHERBST-TAG";
            }

            if (_ammoCountValue != null)
            {
                _ammoCountValue.text = _ammoCount.ToString(CultureInfo.InvariantCulture);
            }

            if (_ammoMinusButton != null)
            {
                _ammoMinusButton.SetEnabled(_ammoCount > 0);
            }

            if (_ammoPlusButton != null)
            {
                _ammoPlusButton.SetEnabled(_ammoCount < Math.Min(cfg.MaxAmmoPerRaid, availAmmo));
            }

            if (_startRaidButton != null)
            {
                _startRaidButton.SetEnabled(!infected);
            }

            if (_hubStatusHint != null)
            {
                _hubStatusHint.text = infected
                    ? "Einsatz gesperrt · Infektion muss im Hub behandelt werden"
                    : "Bereit für Einsatz · NGO Host-Authority aktiv";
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

        private static void UpdateToggle(Button button, bool isOn, bool available, string onText, string offText, string activeClass)
        {
            if (button == null)
            {
                return;
            }

            button.RemoveFromClassList(activeClass);
            if (!available)
            {
                button.text = "LEER";
                button.SetEnabled(false);
                return;
            }

            button.SetEnabled(true);
            if (isOn)
            {
                button.AddToClassList(activeClass);
                button.text = onText;
            }
            else
            {
                button.text = offText;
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
