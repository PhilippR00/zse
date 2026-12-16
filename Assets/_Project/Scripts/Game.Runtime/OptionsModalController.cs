using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public enum OptionsCategory
    {
        Graphics = 0,
        Audio = 1
    }

    /// <summary>
    /// Reusable UI Toolkit presentation controller for the ZSE Options Modal (Main Menu, Hub &amp; Raid [Esc]).
    /// Provides the Graphics category (Fullscreen &lt;-&gt; Windowed) and the prepared Audio placeholder tab,
    /// plus an optional compact In-Raid Pause view (Resume / Options, never touching Time.timeScale).
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class OptionsModalController : MonoBehaviour
    {
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _backdrop;
        private VisualElement _raidPauseCard;
        private Button _raidPauseResumeBtn;
        private Button _raidPauseOptionsBtn;

        private VisualElement _optionsCard;
        private Button _btnClose;
        private Button _tabGraphicsBtn;
        private Button _tabAudioBtn;
        private VisualElement _panelGraphics;
        private VisualElement _panelAudio;
        private Label _displayActivePill;
        private Button _btnDisplayFullscreen;
        private Button _btnDisplayWindowed;
        private Label _displayStatusLabel;
        private Label _audioPlaceholderText;
        private Label _saveStatusLabel;
        private Button _btnBackPause;
        private Button _btnDone;

        private bool _isOpen;
        private bool _showRaidPauseCard;
        private bool _openedFromRaid;
        private OptionsCategory _activeCategory = OptionsCategory.Graphics;
        private GameSettingsState _currentSettings = GameSettingsState.CreateDefault();
        private string _statusMessage = "Einstellungen werden sofort übernommen und lokal gespeichert.";

        public VisualElement Root { get; private set; }
        public bool IsOpen => _isOpen;
        public bool IsShowingRaidPauseMenu => _isOpen && _showRaidPauseCard;
        public bool IsShowingOptionsCard => _isOpen && !_showRaidPauseCard;
        public OptionsCategory ActiveCategory => _activeCategory;
        public GameSettingsState CurrentSettings => _currentSettings;

        public event Action<GameDisplayMode> DisplayModeSelected;
        public event Action Closed;
        public event Action ResumeRaidRequested;
        public event Action UiClickFeedbackRequested;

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

            UnbindControls();
            Root = null;
            _lastReloadVersion = -1;
        }

        public void OpenOptions(GameSettingsState settings, bool openedFromRaid = false)
        {
            _currentSettings = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            _openedFromRaid = openedFromRaid;
            _showRaidPauseCard = false;
            _isOpen = true;
            _activeCategory = OptionsCategory.Graphics;
            _statusMessage = "Einstellungen werden sofort übernommen und lokal gespeichert.";
            Render();
        }

        public void OpenRaidPauseMenu(GameSettingsState settings)
        {
            _currentSettings = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            _openedFromRaid = true;
            _showRaidPauseCard = true;
            _isOpen = true;
            _activeCategory = OptionsCategory.Graphics;
            Render();
        }

        public void Close(bool notify = true)
        {
            bool wasOpen = _isOpen;
            _isOpen = false;
            _showRaidPauseCard = false;
            _openedFromRaid = false;
            Render();

            if (wasOpen && notify)
            {
                Closed?.Invoke();
            }
        }

        public void SelectCategory(OptionsCategory category)
        {
            _activeCategory = category;
            Render();
        }

        public void ApplySettingsState(GameSettingsState settings, string statusMessage = null)
        {
            _currentSettings = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            if (!string.IsNullOrWhiteSpace(statusMessage))
            {
                _statusMessage = statusMessage.Trim();
            }

            Render();
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            UnbindControls();
            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            QueryElements();
            BindControls();
            Render();
        }

        private void QueryElements()
        {
            _backdrop = Root.Q("options-modal-backdrop");
            _raidPauseCard = Root.Q("options-raid-pause-card");
            _raidPauseResumeBtn = Root.Q<Button>("raid-pause-resume-button");
            _raidPauseOptionsBtn = Root.Q<Button>("raid-pause-options-button");

            _optionsCard = Root.Q("options-modal-card");
            _btnClose = Root.Q<Button>("options-btn-close");
            _tabGraphicsBtn = Root.Q<Button>("options-tab-graphics");
            _tabAudioBtn = Root.Q<Button>("options-tab-audio");
            _panelGraphics = Root.Q("options-panel-graphics");
            _panelAudio = Root.Q("options-panel-audio");
            _displayActivePill = Root.Q<Label>("options-display-active-pill");
            _btnDisplayFullscreen = Root.Q<Button>("options-display-fullscreen-btn");
            _btnDisplayWindowed = Root.Q<Button>("options-display-windowed-btn");
            _displayStatusLabel = Root.Q<Label>("options-display-status-label");
            _audioPlaceholderText = Root.Q<Label>("options-audio-placeholder-text");
            _saveStatusLabel = Root.Q<Label>("options-save-status-label");
            _btnBackPause = Root.Q<Button>("options-btn-back-pause");
            _btnDone = Root.Q<Button>("options-btn-done");
        }

        private void BindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked += HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked += HandleOpenOptionsFromPause;
            if (_btnClose != null) _btnClose.clicked += HandleClose;
            if (_btnDone != null) _btnDone.clicked += HandleClose;
            if (_btnBackPause != null) _btnBackPause.clicked += HandleBackToPauseMenu;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked += HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked += HandleSelectAudioTab;
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked += HandleSelectFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked += HandleSelectWindowed;
        }

        private void UnbindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked -= HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked -= HandleOpenOptionsFromPause;
            if (_btnClose != null) _btnClose.clicked -= HandleClose;
            if (_btnDone != null) _btnDone.clicked -= HandleClose;
            if (_btnBackPause != null) _btnBackPause.clicked -= HandleBackToPauseMenu;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked -= HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked -= HandleSelectAudioTab;
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked -= HandleSelectFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked -= HandleSelectWindowed;
        }

        private void HandleResumeRaid()
        {
            UiClickFeedbackRequested?.Invoke();
            Close(notify: false);
            ResumeRaidRequested?.Invoke();
            Closed?.Invoke();
        }

        private void HandleOpenOptionsFromPause()
        {
            UiClickFeedbackRequested?.Invoke();
            _showRaidPauseCard = false;
            Render();
        }

        private void HandleBackToPauseMenu()
        {
            UiClickFeedbackRequested?.Invoke();
            _showRaidPauseCard = true;
            Render();
        }

        private void HandleClose()
        {
            UiClickFeedbackRequested?.Invoke();
            Close(notify: true);
        }

        private void HandleSelectGraphicsTab()
        {
            UiClickFeedbackRequested?.Invoke();
            SelectCategory(OptionsCategory.Graphics);
        }

        private void HandleSelectAudioTab()
        {
            UiClickFeedbackRequested?.Invoke();
            SelectCategory(OptionsCategory.Audio);
        }

        private void HandleSelectFullscreen()
        {
            UiClickFeedbackRequested?.Invoke();
            _currentSettings.DisplayMode = GameDisplayMode.Fullscreen;
            _statusMessage = "Vollbild (Randlos) übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.Fullscreen);
        }

        private void HandleSelectWindowed()
        {
            UiClickFeedbackRequested?.Invoke();
            _currentSettings.DisplayMode = GameDisplayMode.Windowed;
            _statusMessage = "Fenstermodus (16:9) übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.Windowed);
        }

        private void Render()
        {
            if (Root == null)
            {
                return;
            }

            SetVisible(_backdrop, _isOpen);
            if (_backdrop != null)
            {
                _backdrop.pickingMode = _isOpen ? PickingMode.Position : PickingMode.Ignore;
            }

            if (!_isOpen)
            {
                SetVisible(_raidPauseCard, false);
                SetVisible(_optionsCard, false);
                return;
            }

            SetVisible(_raidPauseCard, _showRaidPauseCard);
            SetVisible(_optionsCard, !_showRaidPauseCard);

            if (_showRaidPauseCard)
            {
                return;
            }

            bool isGraphics = _activeCategory == OptionsCategory.Graphics;
            SetVisible(_panelGraphics, isGraphics);
            SetVisible(_panelAudio, !isGraphics);

            if (_tabGraphicsBtn != null)
            {
                _tabGraphicsBtn.EnableInClassList("options-cat-btn-active", isGraphics);
            }

            if (_tabAudioBtn != null)
            {
                _tabAudioBtn.EnableInClassList("options-cat-btn-active", !isGraphics);
            }

            bool isFullscreen = _currentSettings == null || _currentSettings.DisplayMode == GameDisplayMode.Fullscreen;
            if (_btnDisplayFullscreen != null)
            {
                _btnDisplayFullscreen.EnableInClassList("options-segment-btn-active", isFullscreen);
            }

            if (_btnDisplayWindowed != null)
            {
                _btnDisplayWindowed.EnableInClassList("options-segment-btn-active", !isFullscreen);
            }

            if (_displayActivePill != null)
            {
                _displayActivePill.text = isFullscreen ? "VOLLBILD" : "FENSTERMODUS";
            }

            if (_displayStatusLabel != null)
            {
                int w = _currentSettings != null ? _currentSettings.WindowWidth : GameSettingsState.DefaultWindowWidth;
                int h = _currentSettings != null ? _currentSettings.WindowHeight : GameSettingsState.DefaultWindowHeight;
                _displayStatusLabel.text = isFullscreen
                    ? "Vollbild (Randlos · native Monitorauflösung) — profilübergreifend gespeichert."
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Fenstermodus ({0}×{1} · 16:9, skalierbar) — profilübergreifend gespeichert.",
                        w,
                        h);
            }

            if (_audioPlaceholderText != null)
            {
                _audioPlaceholderText.text = "Audio-Einstellungen folgen in einem kommenden Update.";
            }

            if (_saveStatusLabel != null)
            {
                _saveStatusLabel.text = _statusMessage;
            }

            SetVisible(_btnBackPause, _openedFromRaid);
            if (_btnDone != null)
            {
                _btnDone.text = _openedFromRaid ? "WEITERSPIELEN" : "SCHLIESSEN";
            }
        }

        private static void SetVisible(VisualElement el, bool visible)
        {
            if (el == null)
            {
                return;
            }

            el.EnableInClassList("hidden", !visible);
        }
    }
}
