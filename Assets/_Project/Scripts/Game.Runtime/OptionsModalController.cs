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
        Audio = 1,
        Controls = 2
    }

    /// <summary>
    /// Reusable UI Toolkit presentation controller for the ZSE Options Modal (Main Menu, Hub &amp; Raid [Esc]).
    /// Provides Graphics (Fullscreen &lt;-&gt; Windowed), Audio (Master / Sounds / Music live sliders),
    /// Controls (Mouse sensitivity with default 1.00 + reset), and the compact In-Raid Pause view
    /// (Resume / Options, never touching Time.timeScale).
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
        private Button _raidPauseQuitBtn;

        private VisualElement _optionsCard;
        private Button _btnClose;
        private Button _tabGraphicsBtn;
        private Button _tabAudioBtn;
        private Button _tabControlsBtn;
        private VisualElement _panelGraphics;
        private VisualElement _panelAudio;
        private VisualElement _panelControls;

        private Label _displayActivePill;
        private Button _btnDisplayFullscreen;
        private Button _btnDisplayWindowed;
        private Label _displayStatusLabel;

        private Slider _audioMasterSlider;
        private Slider _audioEffectsSlider;
        private Slider _audioMusicSlider;
        private Label _audioMasterValueLabel;
        private Label _audioEffectsValueLabel;
        private Label _audioMusicValueLabel;

        private Label _controlsStatusPill;
        private TextField _mouseSensitivityField;
        private Button _mouseSensitivityResetBtn;
        private Label _controlsStatusLabel;

        private Label _saveStatusLabel;
        private Button _btnQuit;
        private Button _btnBackPause;
        private Button _btnDone;

        private bool _isOpen;
        private bool _showRaidPauseCard;
        private bool _openedFromRaid;
        private bool _raidQuitArmed;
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
        public event Action<GameSettingsState, string> SettingsChanged;
        public event Action Closed;
        public event Action ResumeRaidRequested;
        public event Action QuitGameRequested;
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
            _raidQuitArmed = false;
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
            _raidQuitArmed = false;
            _isOpen = true;
            _activeCategory = OptionsCategory.Graphics;
            Render();
        }

        public void Close(bool notify = true)
        {
            CommitPendingMouseSensitivityInputIfDirty();
            bool wasOpen = _isOpen;
            _isOpen = false;
            _showRaidPauseCard = false;
            _raidQuitArmed = false;
            _openedFromRaid = false;
            Render();

            if (wasOpen && notify)
            {
                Closed?.Invoke();
            }
        }

        public void SelectCategory(OptionsCategory category)
        {
            if (_activeCategory == OptionsCategory.Controls && category != OptionsCategory.Controls)
            {
                CommitPendingMouseSensitivityInputIfDirty();
            }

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

        /// <summary>
        /// Parses and commits the current mouse sensitivity TextField input (clamped to 0.10..5.00),
        /// supporting both '.' and ',' decimal separators. Reverts invalid text cleanly to the active value.
        /// </summary>
        public bool CommitMouseSensitivityInput()
        {
            if (_mouseSensitivityField == null)
            {
                return false;
            }

            EnsureSettingsNormalized();
            string raw = _mouseSensitivityField.value;
            if (!ControlsSettingsState.TryParseMouseSensitivity(raw, out float parsed))
            {
                _mouseSensitivityField.SetValueWithoutNotify(
                    ControlsSettingsState.FormatMouseSensitivity(_currentSettings.Controls.MouseSensitivity));
                _statusMessage = "Ungültiger Wert — Mausempfindlichkeit bleibt bei "
                    + ControlsSettingsState.FormatMouseSensitivity(_currentSettings.Controls.MouseSensitivity) + "×.";
                Render();
                return false;
            }

            bool changed = Mathf.Abs(_currentSettings.Controls.MouseSensitivity - parsed) >= 0.0005f;
            _currentSettings.Controls.MouseSensitivity = parsed;
            string formatted = ControlsSettingsState.FormatMouseSensitivity(parsed);
            _mouseSensitivityField.SetValueWithoutNotify(formatted);
            _statusMessage = string.Format(
                CultureInfo.InvariantCulture,
                "Mausempfindlichkeit auf {0}× übernommen und gespeichert.",
                formatted);
            Render();

            if (changed)
            {
                SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
            }

            return true;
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
            _raidPauseQuitBtn = Root.Q<Button>("raid-pause-quit-button");

            _optionsCard = Root.Q("options-modal-card");
            _btnClose = Root.Q<Button>("options-btn-close");
            _tabGraphicsBtn = Root.Q<Button>("options-tab-graphics");
            _tabAudioBtn = Root.Q<Button>("options-tab-audio");
            _tabControlsBtn = Root.Q<Button>("options-tab-controls");
            _panelGraphics = Root.Q("options-panel-graphics");
            _panelAudio = Root.Q("options-panel-audio");
            _panelControls = Root.Q("options-panel-controls");

            _displayActivePill = Root.Q<Label>("options-display-active-pill");
            _btnDisplayFullscreen = Root.Q<Button>("options-display-fullscreen-btn");
            _btnDisplayWindowed = Root.Q<Button>("options-display-windowed-btn");
            _displayStatusLabel = Root.Q<Label>("options-display-status-label");

            _audioMasterSlider = Root.Q<Slider>("options-audio-master-slider");
            _audioEffectsSlider = Root.Q<Slider>("options-audio-effects-slider");
            _audioMusicSlider = Root.Q<Slider>("options-audio-music-slider");
            _audioMasterValueLabel = Root.Q<Label>("options-audio-master-value");
            _audioEffectsValueLabel = Root.Q<Label>("options-audio-effects-value");
            _audioMusicValueLabel = Root.Q<Label>("options-audio-music-value");

            _controlsStatusPill = Root.Q<Label>("options-controls-status-pill");
            _mouseSensitivityField = Root.Q<TextField>("options-controls-mouse-sens-field");
            _mouseSensitivityResetBtn = Root.Q<Button>("options-controls-mouse-sens-reset-btn");
            _controlsStatusLabel = Root.Q<Label>("options-controls-status-label");

            _saveStatusLabel = Root.Q<Label>("options-save-status-label");
            _btnQuit = Root.Q<Button>("options-btn-quit");
            _btnBackPause = Root.Q<Button>("options-btn-back-pause");
            _btnDone = Root.Q<Button>("options-btn-done");
        }

        private void BindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked += HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked += HandleOpenOptionsFromPause;
            if (_raidPauseQuitBtn != null) _raidPauseQuitBtn.clicked += HandleQuitGameClicked;
            if (_btnClose != null) _btnClose.clicked += HandleClose;
            if (_btnQuit != null) _btnQuit.clicked += HandleQuitGameClicked;
            if (_btnDone != null) _btnDone.clicked += HandleClose;
            if (_btnBackPause != null) _btnBackPause.clicked += HandleBackToPauseMenu;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked += HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked += HandleSelectAudioTab;
            if (_tabControlsBtn != null) _tabControlsBtn.clicked += HandleSelectControlsTab;
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked += HandleSelectFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked += HandleSelectWindowed;

            if (_audioMasterSlider != null) _audioMasterSlider.RegisterValueChangedCallback(HandleMasterVolumeChanged);
            if (_audioEffectsSlider != null) _audioEffectsSlider.RegisterValueChangedCallback(HandleEffectsVolumeChanged);
            if (_audioMusicSlider != null) _audioMusicSlider.RegisterValueChangedCallback(HandleMusicVolumeChanged);

            if (_mouseSensitivityField != null)
            {
                _mouseSensitivityField.RegisterCallback<FocusOutEvent>(HandleMouseSensitivityFocusOut);
                _mouseSensitivityField.RegisterCallback<KeyDownEvent>(HandleMouseSensitivityKeyDown);
            }

            if (_mouseSensitivityResetBtn != null) _mouseSensitivityResetBtn.clicked += HandleResetMouseSensitivity;
        }

        private void UnbindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked -= HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked -= HandleOpenOptionsFromPause;
            if (_raidPauseQuitBtn != null) _raidPauseQuitBtn.clicked -= HandleQuitGameClicked;
            if (_btnClose != null) _btnClose.clicked -= HandleClose;
            if (_btnQuit != null) _btnQuit.clicked -= HandleQuitGameClicked;
            if (_btnDone != null) _btnDone.clicked -= HandleClose;
            if (_btnBackPause != null) _btnBackPause.clicked -= HandleBackToPauseMenu;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked -= HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked -= HandleSelectAudioTab;
            if (_tabControlsBtn != null) _tabControlsBtn.clicked -= HandleSelectControlsTab;
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked -= HandleSelectFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked -= HandleSelectWindowed;

            if (_audioMasterSlider != null) _audioMasterSlider.UnregisterValueChangedCallback(HandleMasterVolumeChanged);
            if (_audioEffectsSlider != null) _audioEffectsSlider.UnregisterValueChangedCallback(HandleEffectsVolumeChanged);
            if (_audioMusicSlider != null) _audioMusicSlider.UnregisterValueChangedCallback(HandleMusicVolumeChanged);

            if (_mouseSensitivityField != null)
            {
                _mouseSensitivityField.UnregisterCallback<FocusOutEvent>(HandleMouseSensitivityFocusOut);
                _mouseSensitivityField.UnregisterCallback<KeyDownEvent>(HandleMouseSensitivityKeyDown);
            }

            if (_mouseSensitivityResetBtn != null) _mouseSensitivityResetBtn.clicked -= HandleResetMouseSensitivity;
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
            CommitPendingMouseSensitivityInputIfDirty();
            UiClickFeedbackRequested?.Invoke();
            _showRaidPauseCard = true;
            Render();
        }

        private void HandleClose()
        {
            UiClickFeedbackRequested?.Invoke();
            Close(notify: true);
        }

        private void HandleQuitGameClicked()
        {
            UiClickFeedbackRequested?.Invoke();
            if (_openedFromRaid && !_raidQuitArmed)
            {
                // BUG-067: 2-click safety guard inside active raids so players don't lose loot by misclick
                _raidQuitArmed = true;
                Render();
                return;
            }

            _raidQuitArmed = false;
            QuitGameRequested?.Invoke();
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

        private void HandleSelectControlsTab()
        {
            UiClickFeedbackRequested?.Invoke();
            SelectCategory(OptionsCategory.Controls);
        }

        private void HandleSelectFullscreen()
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.DisplayMode = GameDisplayMode.Fullscreen;
            _statusMessage = "Vollbild (Randlos) übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.Fullscreen);
        }

        private void HandleSelectWindowed()
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.DisplayMode = GameDisplayMode.Windowed;
            _statusMessage = "Fenstermodus (16:9) übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.Windowed);
        }

        private void HandleMasterVolumeChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            _currentSettings.Audio.MasterVolume = pct / 100f;
            _currentSettings.Audio.Muted = false;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Gesamtlautstärke: {0} % übernommen.", pct);
            RenderAudioLabelsOnly();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleEffectsVolumeChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            float gain = pct / 100f;
            _currentSettings.Audio.EffectsVolume = gain;
            _currentSettings.Audio.AmbientVolume = gain;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Sounds-Lautstärke: {0} % übernommen.", pct);
            RenderAudioLabelsOnly();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleMusicVolumeChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            _currentSettings.Audio.MusicVolume = pct / 100f;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Musik-Lautstärke: {0} % übernommen.", pct);
            RenderAudioLabelsOnly();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleMouseSensitivityFocusOut(FocusOutEvent evt)
        {
            CommitMouseSensitivityInput();
        }

        private void HandleMouseSensitivityKeyDown(KeyDownEvent evt)
        {
            if (evt == null)
            {
                return;
            }

            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                CommitMouseSensitivityInput();
                evt.StopPropagation();
            }
        }

        private void HandleResetMouseSensitivity()
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.Controls.MouseSensitivity = ControlsSettingsState.DefaultMouseSensitivity;
            _statusMessage = "Mausempfindlichkeit auf Standard (1.00×) zurückgesetzt.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void CommitPendingMouseSensitivityInputIfDirty()
        {
            if (!_isOpen || _showRaidPauseCard || _mouseSensitivityField == null)
            {
                return;
            }

            EnsureSettingsNormalized();
            string expected = ControlsSettingsState.FormatMouseSensitivity(_currentSettings.Controls.MouseSensitivity);
            if (!string.Equals(_mouseSensitivityField.value, expected, StringComparison.Ordinal))
            {
                CommitMouseSensitivityInput();
            }
        }

        private void EnsureSettingsNormalized()
        {
            if (_currentSettings == null)
            {
                _currentSettings = GameSettingsState.CreateDefault();
            }

            _currentSettings.Normalize();
        }

        private void RenderAudioLabelsOnly()
        {
            if (_audioMasterValueLabel != null)
            {
                _audioMasterValueLabel.text = FormatPercent(_currentSettings.Audio.MasterVolume);
            }

            if (_audioEffectsValueLabel != null)
            {
                _audioEffectsValueLabel.text = FormatPercent(_currentSettings.Audio.EffectsVolume);
            }

            if (_audioMusicValueLabel != null)
            {
                _audioMusicValueLabel.text = FormatPercent(_currentSettings.Audio.MusicVolume);
            }

            if (_saveStatusLabel != null)
            {
                _saveStatusLabel.text = _statusMessage;
            }
        }

        private void Render()
        {
            if (Root == null)
            {
                return;
            }

            EnsureSettingsNormalized();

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

            if (_raidPauseQuitBtn != null)
            {
                _raidPauseQuitBtn.text = _raidQuitArmed ? "WIRKLICH BEENDEN?" : "SPIEL BEENDEN";
                _raidPauseQuitBtn.EnableInClassList("opt-danger-btn-armed", _raidQuitArmed);
            }

            if (_btnQuit != null)
            {
                _btnQuit.text = (_openedFromRaid && _raidQuitArmed) ? "WIRKLICH BEENDEN?" : "SPIEL BEENDEN";
                _btnQuit.EnableInClassList("opt-danger-btn-armed", _openedFromRaid && _raidQuitArmed);
            }

            if (_showRaidPauseCard)
            {
                return;
            }

            bool isGraphics = _activeCategory == OptionsCategory.Graphics;
            bool isAudio = _activeCategory == OptionsCategory.Audio;
            bool isControls = _activeCategory == OptionsCategory.Controls;

            SetVisible(_panelGraphics, isGraphics);
            SetVisible(_panelAudio, isAudio);
            SetVisible(_panelControls, isControls);

            if (_tabGraphicsBtn != null) _tabGraphicsBtn.EnableInClassList("options-cat-btn-active", isGraphics);
            if (_tabAudioBtn != null) _tabAudioBtn.EnableInClassList("options-cat-btn-active", isAudio);
            if (_tabControlsBtn != null) _tabControlsBtn.EnableInClassList("options-cat-btn-active", isControls);

            // Graphics panel
            bool isFullscreen = _currentSettings.DisplayMode == GameDisplayMode.Fullscreen;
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
                int w = _currentSettings.WindowWidth;
                int h = _currentSettings.WindowHeight;
                _displayStatusLabel.text = isFullscreen
                    ? "Vollbild (Randlos · native Monitorauflösung) — profilübergreifend gespeichert."
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Fenstermodus ({0}×{1} · 16:9, skalierbar) — profilübergreifend gespeichert.",
                        w,
                        h);
            }

            // Audio panel
            if (_audioMasterSlider != null)
            {
                _audioMasterSlider.SetValueWithoutNotify(Mathf.Round(_currentSettings.Audio.MasterVolume * 100f));
            }

            if (_audioEffectsSlider != null)
            {
                _audioEffectsSlider.SetValueWithoutNotify(Mathf.Round(_currentSettings.Audio.EffectsVolume * 100f));
            }

            if (_audioMusicSlider != null)
            {
                _audioMusicSlider.SetValueWithoutNotify(Mathf.Round(_currentSettings.Audio.MusicVolume * 100f));
            }

            RenderAudioLabelsOnly();

            // Controls panel
            string sensFormatted = ControlsSettingsState.FormatMouseSensitivity(_currentSettings.Controls.MouseSensitivity);
            if (_controlsStatusPill != null)
            {
                _controlsStatusPill.text = sensFormatted + "×";
            }

            if (_mouseSensitivityField != null)
            {
                _mouseSensitivityField.SetValueWithoutNotify(sensFormatted);
            }

            if (_controlsStatusLabel != null)
            {
                _controlsStatusLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Aktive Mausempfindlichkeit: {0}× (Standard: 1.00). Eingabe mit Punkt oder Komma; Enter oder Fokuswechsel übernimmt sofort.",
                    sensFormatted);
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

        private static string FormatPercent(float unitVolume)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(unitVolume * 100f), 0, 100);
            return string.Format(CultureInfo.InvariantCulture, "{0} %", pct);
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
