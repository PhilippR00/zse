using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public enum OptionsCategory
    {
        Display = 0,
        Graphics = 1,
        Audio = 2,
        Controls = 3,
        Gameplay = 4
    }

    /// <summary>
    /// Reusable UI Toolkit presentation controller for the ZSE Options Modal (Main Menu, Hub &amp; Raid [Esc]).
    /// Five top tabs: ANZEIGE (resolutions up to 4K+/native, display mode, VSync, FPS limit, FOV),
    /// GRAFIK (URP Forward+ preset, render scale, shadows, MSAA, textures, anisotropic, LOD),
    /// AUDIO (Master, SFX, Music, Ambience, UI, Mute in Background),
    /// STEUERUNG (Mouse/ADS sensitivity, Invert Y, Hold/Toggle Sprint/Crouch/ADS/Lean + keybind reference),
    /// GAMEPLAY (FPS counter, Crosshair, Headbob, HUD scale), plus Defaults reset &amp; Raid Pause view.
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
        private Button _raidPauseBugReportBtn;
        private Button _raidPauseQuitBtn;

        private VisualElement _optionsCard;
        private Button _btnClose;
        private ScrollView _contentScroll;

        private Button _tabDisplayBtn;
        private Button _tabGraphicsBtn;
        private Button _tabAudioBtn;
        private Button _tabControlsBtn;
        private Button _tabGameplayBtn;

        private VisualElement _panelDisplay;
        private VisualElement _panelGraphics;
        private VisualElement _panelAudio;
        private VisualElement _panelControls;
        private VisualElement _panelGameplay;

        // Display panel
        private Label _displayActivePill;
        private DropdownField _resolutionDropdown;
        private Button _btnDisplayFullscreen;
        private Button _btnDisplayExclusive;
        private Button _btnDisplayWindowed;
        private Toggle _vsyncToggle;
        private Button _btnFps60;
        private Button _btnFps120;
        private Button _btnFps144;
        private Button _btnFpsUnlimited;
        private Slider _fovSlider;
        private Label _fovValueLabel;
        private Label _displayStatusLabel;
        private readonly List<DisplayResolutionOption> _resolutionOptions = new List<DisplayResolutionOption>(16);
        private readonly List<string> _resolutionChoices = new List<string>(16);

        // Graphics panel
        private Label _graphicsPresetPill;
        private DropdownField _graphicsPresetDropdown;
        private Slider _renderScaleSlider;
        private Label _renderScaleValueLabel;
        private DropdownField _shadowDropdown;
        private DropdownField _aaDropdown;
        private DropdownField _textureDropdown;
        private DropdownField _anisoDropdown;
        private DropdownField _lodDropdown;

        // Audio panel
        private Slider _audioMasterSlider;
        private Slider _audioEffectsSlider;
        private Slider _audioMusicSlider;
        private Slider _audioAmbientSlider;
        private Slider _audioUiSlider;
        private Label _audioMasterValueLabel;
        private Label _audioEffectsValueLabel;
        private Label _audioMusicValueLabel;
        private Label _audioAmbientValueLabel;
        private Label _audioUiValueLabel;
        private Toggle _audioMuteBgToggle;

        // Controls panel
        private Label _controlsStatusPill;
        private TextField _mouseSensitivityField;
        private Button _mouseSensitivityResetBtn;
        private Slider _adsSensitivitySlider;
        private Label _adsSensitivityValueLabel;
        private Toggle _invertYToggle;
        private Button _sprintHoldBtn;
        private Button _sprintToggleBtn;
        private Button _crouchHoldBtn;
        private Button _crouchToggleBtn;
        private Button _adsHoldBtn;
        private Button _adsToggleBtn;
        private Button _leanHoldBtn;
        private Button _leanToggleBtn;
        private Label _controlsStatusLabel;

        // Gameplay panel
        private Label _gameplayStatusPill;
        private Toggle _showFpsToggle;
        private Toggle _showCrosshairToggle;
        private Toggle _showControlsHintToggle;
        private Toggle _showCompassStripToggle;
        private Toggle _showContractTrackerToggle;
        private Slider _headbobSlider;
        private Label _headbobValueLabel;
        private Button _hudScaleCompactBtn;
        private Button _hudScaleStandardBtn;
        private Button _hudScaleLargeBtn;

        // Footer
        private Label _saveStatusLabel;
        private Button _btnDefaults;
        private Button _btnQuit;
        private Button _btnBackPause;
        private Button _btnDone;

        private bool _isOpen;
        private bool _showRaidPauseCard;
        private bool _openedFromRaid;
        private bool _raidQuitArmed;
        private float _lastUiVolumePreviewTime = -10f;
        private OptionsCategory _activeCategory = OptionsCategory.Display;
        private GameSettingsState _currentSettings = GameSettingsState.CreateDefault();
        private string _statusMessage = "Einstellungen werden sofort übernommen und lokal gespeichert.";

        public VisualElement Root { get; private set; }
        public bool IsOpen => _isOpen;
        public bool IsShowingRaidPauseMenu => _isOpen && _showRaidPauseCard;
        public bool IsShowingOptionsCard => _isOpen && !_showRaidPauseCard;
        public OptionsCategory ActiveCategory => _activeCategory;
        public GameSettingsState CurrentSettings => _currentSettings;
        public IReadOnlyList<DisplayResolutionOption> AvailableResolutions => _resolutionOptions;

        public event Action<GameDisplayMode> DisplayModeSelected;
        public event Action<GameSettingsState, string> SettingsChanged;
        public event Action Closed;
        public event Action ResumeRaidRequested;
        public event Action QuitGameRequested;
        public event Action UiClickFeedbackRequested;
        public event Action UiConfirmFeedbackRequested;
        public event Action UiErrorFeedbackRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null) _panelRenderer.sortingOrder = 80;
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null) _panelRenderer.sortingOrder = 80;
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
            _activeCategory = OptionsCategory.Display;
            _statusMessage = "Einstellungen werden sofort übernommen und lokal gespeichert.";
            RebuildResolutionChoices();
            Render();
            _contentScroll?.ScrollTo(_panelDisplay);
        }

        public void OpenRaidPauseMenu(GameSettingsState settings)
        {
            _currentSettings = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            _openedFromRaid = true;
            _showRaidPauseCard = true;
            _raidQuitArmed = false;
            _isOpen = true;
            _activeCategory = OptionsCategory.Display;
            RebuildResolutionChoices();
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
            if (_contentScroll != null)
            {
                _contentScroll.scrollOffset = Vector2.zero;
            }
        }

        public void ApplySettingsState(GameSettingsState settings, string statusMessage = null)
        {
            _currentSettings = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            if (!string.IsNullOrWhiteSpace(statusMessage))
            {
                _statusMessage = statusMessage.Trim();
            }

            RebuildResolutionChoices();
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
                UiErrorFeedbackRequested?.Invoke();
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
            PopulateStaticDropdownChoices();
            RebuildResolutionChoices();
            BindControls();
            Render();
        }

        private void QueryElements()
        {
            _backdrop = Root.Q("options-modal-backdrop");
            _raidPauseCard = Root.Q("options-raid-pause-card");
            _raidPauseResumeBtn = Root.Q<Button>("raid-pause-resume-button");
            _raidPauseOptionsBtn = Root.Q<Button>("raid-pause-options-button");
            _raidPauseBugReportBtn = Root.Q<Button>("raid-pause-bug-report-button");
            _raidPauseQuitBtn = Root.Q<Button>("raid-pause-quit-button");

            _optionsCard = Root.Q("options-modal-card");
            _btnClose = Root.Q<Button>("options-btn-close");
            _contentScroll = Root.Q<ScrollView>("options-content-scroll");

            _tabDisplayBtn = Root.Q<Button>("options-tab-display");
            _tabGraphicsBtn = Root.Q<Button>("options-tab-graphics");
            _tabAudioBtn = Root.Q<Button>("options-tab-audio");
            _tabControlsBtn = Root.Q<Button>("options-tab-controls");
            _tabGameplayBtn = Root.Q<Button>("options-tab-gameplay");

            _panelDisplay = Root.Q("options-panel-display");
            _panelGraphics = Root.Q("options-panel-graphics");
            _panelAudio = Root.Q("options-panel-audio");
            _panelControls = Root.Q("options-panel-controls");
            _panelGameplay = Root.Q("options-panel-gameplay");

            _displayActivePill = Root.Q<Label>("options-display-active-pill");
            _resolutionDropdown = Root.Q<DropdownField>("options-display-resolution-dropdown");
            _btnDisplayFullscreen = Root.Q<Button>("options-display-fullscreen-btn");
            _btnDisplayExclusive = Root.Q<Button>("options-display-exclusive-btn");
            _btnDisplayWindowed = Root.Q<Button>("options-display-windowed-btn");
            _vsyncToggle = Root.Q<Toggle>("options-display-vsync-toggle");
            _btnFps60 = Root.Q<Button>("options-display-fps-60-btn");
            _btnFps120 = Root.Q<Button>("options-display-fps-120-btn");
            _btnFps144 = Root.Q<Button>("options-display-fps-144-btn");
            _btnFpsUnlimited = Root.Q<Button>("options-display-fps-unlimited-btn");
            _fovSlider = Root.Q<Slider>("options-display-fov-slider");
            _fovValueLabel = Root.Q<Label>("options-display-fov-value");
            _displayStatusLabel = Root.Q<Label>("options-display-status-label");

            _graphicsPresetPill = Root.Q<Label>("options-graphics-preset-pill");
            _graphicsPresetDropdown = Root.Q<DropdownField>("options-graphics-preset-dropdown");
            _renderScaleSlider = Root.Q<Slider>("options-graphics-renderscale-slider");
            _renderScaleValueLabel = Root.Q<Label>("options-graphics-renderscale-value");
            _shadowDropdown = Root.Q<DropdownField>("options-graphics-shadow-dropdown");
            _aaDropdown = Root.Q<DropdownField>("options-graphics-aa-dropdown");
            _textureDropdown = Root.Q<DropdownField>("options-graphics-texture-dropdown");
            _anisoDropdown = Root.Q<DropdownField>("options-graphics-aniso-dropdown");
            _lodDropdown = Root.Q<DropdownField>("options-graphics-lod-dropdown");

            _audioMasterSlider = Root.Q<Slider>("options-audio-master-slider");
            _audioEffectsSlider = Root.Q<Slider>("options-audio-effects-slider");
            _audioMusicSlider = Root.Q<Slider>("options-audio-music-slider");
            _audioAmbientSlider = Root.Q<Slider>("options-audio-ambient-slider");
            _audioUiSlider = Root.Q<Slider>("options-audio-ui-slider");
            _audioMasterValueLabel = Root.Q<Label>("options-audio-master-value");
            _audioEffectsValueLabel = Root.Q<Label>("options-audio-effects-value");
            _audioMusicValueLabel = Root.Q<Label>("options-audio-music-value");
            _audioAmbientValueLabel = Root.Q<Label>("options-audio-ambient-value");
            _audioUiValueLabel = Root.Q<Label>("options-audio-ui-value");
            _audioMuteBgToggle = Root.Q<Toggle>("options-audio-mute-bg-toggle");

            _controlsStatusPill = Root.Q<Label>("options-controls-status-pill");
            _mouseSensitivityField = Root.Q<TextField>("options-controls-mouse-sens-field");
            _mouseSensitivityResetBtn = Root.Q<Button>("options-controls-mouse-sens-reset-btn");
            _adsSensitivitySlider = Root.Q<Slider>("options-controls-ads-sens-slider");
            _adsSensitivityValueLabel = Root.Q<Label>("options-controls-ads-sens-value");
            _invertYToggle = Root.Q<Toggle>("options-controls-invert-y-toggle");
            _sprintHoldBtn = Root.Q<Button>("options-controls-sprint-hold-btn");
            _sprintToggleBtn = Root.Q<Button>("options-controls-sprint-toggle-btn");
            _crouchHoldBtn = Root.Q<Button>("options-controls-crouch-hold-btn");
            _crouchToggleBtn = Root.Q<Button>("options-controls-crouch-toggle-btn");
            _adsHoldBtn = Root.Q<Button>("options-controls-ads-hold-btn");
            _adsToggleBtn = Root.Q<Button>("options-controls-ads-toggle-btn");
            _leanHoldBtn = Root.Q<Button>("options-controls-lean-hold-btn");
            _leanToggleBtn = Root.Q<Button>("options-controls-lean-toggle-btn");
            _controlsStatusLabel = Root.Q<Label>("options-controls-status-label");

            _gameplayStatusPill = Root.Q<Label>("options-gameplay-status-pill");
            _showFpsToggle = Root.Q<Toggle>("options-gameplay-fps-toggle");
            _showCrosshairToggle = Root.Q<Toggle>("options-gameplay-crosshair-toggle");
            _showControlsHintToggle = Root.Q<Toggle>("options-gameplay-controls-hint-toggle");
            _showCompassStripToggle = Root.Q<Toggle>("options-gameplay-compass-toggle");
            _showContractTrackerToggle = Root.Q<Toggle>("options-gameplay-show-contracts-toggle");
            _headbobSlider = Root.Q<Slider>("options-gameplay-headbob-slider");
            _headbobValueLabel = Root.Q<Label>("options-gameplay-headbob-value");
            _hudScaleCompactBtn = Root.Q<Button>("options-gameplay-hudscale-compact-btn");
            _hudScaleStandardBtn = Root.Q<Button>("options-gameplay-hudscale-standard-btn");
            _hudScaleLargeBtn = Root.Q<Button>("options-gameplay-hudscale-large-btn");

            _saveStatusLabel = Root.Q<Label>("options-save-status-label");
            _btnDefaults = Root.Q<Button>("options-btn-defaults");
            _btnQuit = Root.Q<Button>("options-btn-quit");
            _btnBackPause = Root.Q<Button>("options-btn-back-pause");
            _btnDone = Root.Q<Button>("options-btn-done");
        }

        private void PopulateStaticDropdownChoices()
        {
            if (_graphicsPresetDropdown != null) _graphicsPresetDropdown.choices = new List<string> { "Niedrig", "Mittel", "Hoch", "Ultra", "Benutzerdefiniert" };
            if (_shadowDropdown != null) _shadowDropdown.choices = new List<string> { "Niedrig (40 m)", "Mittel (70 m)", "Hoch (110 m)", "Ultra (150 m)" };
            if (_aaDropdown != null) _aaDropdown.choices = new List<string> { "Aus", "2x MSAA", "4x MSAA" };
            if (_textureDropdown != null) _textureDropdown.choices = new List<string> { "Voll", "Halb", "Viertel" };
            if (_anisoDropdown != null) _anisoDropdown.choices = new List<string> { "Aus", "Pro Textur", "Erzwungen" };
            if (_lodDropdown != null) _lodDropdown.choices = new List<string> { "Niedrig", "Mittel", "Hoch" };
        }

        private void RebuildResolutionChoices()
        {
            EnsureSettingsNormalized();
            List<DisplayResolutionOption> available = DisplaySettingsApplier.GetAvailableResolutions(
                _currentSettings.WindowWidth,
                _currentSettings.WindowHeight);
            _resolutionOptions.Clear();
            _resolutionChoices.Clear();
            for (int i = 0; i < available.Count; i++)
            {
                _resolutionOptions.Add(available[i]);
                _resolutionChoices.Add(available[i].Label);
            }

            if (_resolutionDropdown != null)
            {
                _resolutionDropdown.choices = new List<string>(_resolutionChoices);
            }
        }

        private void BindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked += HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked += HandleOpenOptionsFromPause;
            if (_raidPauseBugReportBtn != null) _raidPauseBugReportBtn.clicked += HandleOpenBugReportFromPause;
            if (_raidPauseQuitBtn != null) _raidPauseQuitBtn.clicked += HandleQuitGameClicked;
            if (_btnClose != null) _btnClose.clicked += HandleClose;
            if (_btnDefaults != null) _btnDefaults.clicked += HandleResetDefaultsClicked;
            if (_btnQuit != null) _btnQuit.clicked += HandleQuitGameClicked;
            if (_btnDone != null) _btnDone.clicked += HandleDoneClicked;
            if (_btnBackPause != null) _btnBackPause.clicked += HandleBackToPauseMenu;

            if (_tabDisplayBtn != null) _tabDisplayBtn.clicked += HandleSelectDisplayTab;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked += HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked += HandleSelectAudioTab;
            if (_tabControlsBtn != null) _tabControlsBtn.clicked += HandleSelectControlsTab;
            if (_tabGameplayBtn != null) _tabGameplayBtn.clicked += HandleSelectGameplayTab;

            // Display
            if (_resolutionDropdown != null) _resolutionDropdown.RegisterValueChangedCallback(HandleResolutionChanged);
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked += HandleSelectFullscreen;
            if (_btnDisplayExclusive != null) _btnDisplayExclusive.clicked += HandleSelectExclusiveFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked += HandleSelectWindowed;
            if (_vsyncToggle != null) _vsyncToggle.RegisterValueChangedCallback(HandleVSyncChanged);
            if (_btnFps60 != null) _btnFps60.clicked += HandleSelectFps60;
            if (_btnFps120 != null) _btnFps120.clicked += HandleSelectFps120;
            if (_btnFps144 != null) _btnFps144.clicked += HandleSelectFps144;
            if (_btnFpsUnlimited != null) _btnFpsUnlimited.clicked += HandleSelectFpsUnlimited;
            if (_fovSlider != null) _fovSlider.RegisterValueChangedCallback(HandleFovChanged);

            // Graphics
            if (_graphicsPresetDropdown != null) _graphicsPresetDropdown.RegisterValueChangedCallback(HandleGraphicsPresetChanged);
            if (_renderScaleSlider != null) _renderScaleSlider.RegisterValueChangedCallback(HandleRenderScaleChanged);
            if (_shadowDropdown != null) _shadowDropdown.RegisterValueChangedCallback(HandleShadowQualityChanged);
            if (_aaDropdown != null) _aaDropdown.RegisterValueChangedCallback(HandleAntiAliasingChanged);
            if (_textureDropdown != null) _textureDropdown.RegisterValueChangedCallback(HandleTextureQualityChanged);
            if (_anisoDropdown != null) _anisoDropdown.RegisterValueChangedCallback(HandleAnisotropicChanged);
            if (_lodDropdown != null) _lodDropdown.RegisterValueChangedCallback(HandleLodQualityChanged);

            // Audio
            if (_audioMasterSlider != null) _audioMasterSlider.RegisterValueChangedCallback(HandleMasterVolumeChanged);
            if (_audioEffectsSlider != null) _audioEffectsSlider.RegisterValueChangedCallback(HandleEffectsVolumeChanged);
            if (_audioMusicSlider != null) _audioMusicSlider.RegisterValueChangedCallback(HandleMusicVolumeChanged);
            if (_audioAmbientSlider != null) _audioAmbientSlider.RegisterValueChangedCallback(HandleAmbientVolumeChanged);
            if (_audioUiSlider != null) _audioUiSlider.RegisterValueChangedCallback(HandleUiVolumeChanged);
            if (_audioMuteBgToggle != null) _audioMuteBgToggle.RegisterValueChangedCallback(HandleMuteInBackgroundChanged);

            // Controls
            if (_mouseSensitivityField != null)
            {
                _mouseSensitivityField.RegisterCallback<FocusOutEvent>(HandleMouseSensitivityFocusOut);
                _mouseSensitivityField.RegisterCallback<KeyDownEvent>(HandleMouseSensitivityKeyDown);
            }
            if (_mouseSensitivityResetBtn != null) _mouseSensitivityResetBtn.clicked += HandleResetMouseSensitivity;
            if (_adsSensitivitySlider != null) _adsSensitivitySlider.RegisterValueChangedCallback(HandleAdsSensitivityChanged);
            if (_invertYToggle != null) _invertYToggle.RegisterValueChangedCallback(HandleInvertYChanged);
            if (_sprintHoldBtn != null) _sprintHoldBtn.clicked += HandleSprintHold;
            if (_sprintToggleBtn != null) _sprintToggleBtn.clicked += HandleSprintToggle;
            if (_crouchHoldBtn != null) _crouchHoldBtn.clicked += HandleCrouchHold;
            if (_crouchToggleBtn != null) _crouchToggleBtn.clicked += HandleCrouchToggle;
            if (_adsHoldBtn != null) _adsHoldBtn.clicked += HandleAdsHold;
            if (_adsToggleBtn != null) _adsToggleBtn.clicked += HandleAdsToggle;
            if (_leanHoldBtn != null) _leanHoldBtn.clicked += HandleLeanHold;
            if (_leanToggleBtn != null) _leanToggleBtn.clicked += HandleLeanToggle;

            // Gameplay
            if (_showFpsToggle != null) _showFpsToggle.RegisterValueChangedCallback(HandleShowFpsChanged);
            if (_showCrosshairToggle != null) _showCrosshairToggle.RegisterValueChangedCallback(HandleShowCrosshairChanged);
            if (_showControlsHintToggle != null) _showControlsHintToggle.RegisterValueChangedCallback(HandleShowControlsHintChanged);
            if (_showCompassStripToggle != null) _showCompassStripToggle.RegisterValueChangedCallback(HandleShowCompassStripChanged);
            if (_showContractTrackerToggle != null) _showContractTrackerToggle.RegisterValueChangedCallback(HandleShowContractTrackerChanged);
            if (_headbobSlider != null) _headbobSlider.RegisterValueChangedCallback(HandleHeadbobChanged);
            if (_hudScaleCompactBtn != null) _hudScaleCompactBtn.clicked += HandleHudScaleCompact;
            if (_hudScaleStandardBtn != null) _hudScaleStandardBtn.clicked += HandleHudScaleStandard;
            if (_hudScaleLargeBtn != null) _hudScaleLargeBtn.clicked += HandleHudScaleLarge;
        }

        private void UnbindControls()
        {
            if (_raidPauseResumeBtn != null) _raidPauseResumeBtn.clicked -= HandleResumeRaid;
            if (_raidPauseOptionsBtn != null) _raidPauseOptionsBtn.clicked -= HandleOpenOptionsFromPause;
            if (_raidPauseBugReportBtn != null) _raidPauseBugReportBtn.clicked -= HandleOpenBugReportFromPause;
            if (_raidPauseQuitBtn != null) _raidPauseQuitBtn.clicked -= HandleQuitGameClicked;
            if (_btnClose != null) _btnClose.clicked -= HandleClose;
            if (_btnDefaults != null) _btnDefaults.clicked -= HandleResetDefaultsClicked;
            if (_btnQuit != null) _btnQuit.clicked -= HandleQuitGameClicked;
            if (_btnDone != null) _btnDone.clicked -= HandleDoneClicked;
            if (_btnBackPause != null) _btnBackPause.clicked -= HandleBackToPauseMenu;

            if (_tabDisplayBtn != null) _tabDisplayBtn.clicked -= HandleSelectDisplayTab;
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.clicked -= HandleSelectGraphicsTab;
            if (_tabAudioBtn != null) _tabAudioBtn.clicked -= HandleSelectAudioTab;
            if (_tabControlsBtn != null) _tabControlsBtn.clicked -= HandleSelectControlsTab;
            if (_tabGameplayBtn != null) _tabGameplayBtn.clicked -= HandleSelectGameplayTab;

            if (_resolutionDropdown != null) _resolutionDropdown.UnregisterValueChangedCallback(HandleResolutionChanged);
            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.clicked -= HandleSelectFullscreen;
            if (_btnDisplayExclusive != null) _btnDisplayExclusive.clicked -= HandleSelectExclusiveFullscreen;
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.clicked -= HandleSelectWindowed;
            if (_vsyncToggle != null) _vsyncToggle.UnregisterValueChangedCallback(HandleVSyncChanged);
            if (_btnFps60 != null) _btnFps60.clicked -= HandleSelectFps60;
            if (_btnFps120 != null) _btnFps120.clicked -= HandleSelectFps120;
            if (_btnFps144 != null) _btnFps144.clicked -= HandleSelectFps144;
            if (_btnFpsUnlimited != null) _btnFpsUnlimited.clicked -= HandleSelectFpsUnlimited;
            if (_fovSlider != null) _fovSlider.UnregisterValueChangedCallback(HandleFovChanged);

            if (_graphicsPresetDropdown != null) _graphicsPresetDropdown.UnregisterValueChangedCallback(HandleGraphicsPresetChanged);
            if (_renderScaleSlider != null) _renderScaleSlider.UnregisterValueChangedCallback(HandleRenderScaleChanged);
            if (_shadowDropdown != null) _shadowDropdown.UnregisterValueChangedCallback(HandleShadowQualityChanged);
            if (_aaDropdown != null) _aaDropdown.UnregisterValueChangedCallback(HandleAntiAliasingChanged);
            if (_textureDropdown != null) _textureDropdown.UnregisterValueChangedCallback(HandleTextureQualityChanged);
            if (_anisoDropdown != null) _anisoDropdown.UnregisterValueChangedCallback(HandleAnisotropicChanged);
            if (_lodDropdown != null) _lodDropdown.UnregisterValueChangedCallback(HandleLodQualityChanged);

            if (_audioMasterSlider != null) _audioMasterSlider.UnregisterValueChangedCallback(HandleMasterVolumeChanged);
            if (_audioEffectsSlider != null) _audioEffectsSlider.UnregisterValueChangedCallback(HandleEffectsVolumeChanged);
            if (_audioMusicSlider != null) _audioMusicSlider.UnregisterValueChangedCallback(HandleMusicVolumeChanged);
            if (_audioAmbientSlider != null) _audioAmbientSlider.UnregisterValueChangedCallback(HandleAmbientVolumeChanged);
            if (_audioUiSlider != null) _audioUiSlider.UnregisterValueChangedCallback(HandleUiVolumeChanged);
            if (_audioMuteBgToggle != null) _audioMuteBgToggle.UnregisterValueChangedCallback(HandleMuteInBackgroundChanged);

            if (_mouseSensitivityField != null)
            {
                _mouseSensitivityField.UnregisterCallback<FocusOutEvent>(HandleMouseSensitivityFocusOut);
                _mouseSensitivityField.UnregisterCallback<KeyDownEvent>(HandleMouseSensitivityKeyDown);
            }
            if (_mouseSensitivityResetBtn != null) _mouseSensitivityResetBtn.clicked -= HandleResetMouseSensitivity;
            if (_adsSensitivitySlider != null) _adsSensitivitySlider.UnregisterValueChangedCallback(HandleAdsSensitivityChanged);
            if (_invertYToggle != null) _invertYToggle.UnregisterValueChangedCallback(HandleInvertYChanged);
            if (_sprintHoldBtn != null) _sprintHoldBtn.clicked -= HandleSprintHold;
            if (_sprintToggleBtn != null) _sprintToggleBtn.clicked -= HandleSprintToggle;
            if (_crouchHoldBtn != null) _crouchHoldBtn.clicked -= HandleCrouchHold;
            if (_crouchToggleBtn != null) _crouchToggleBtn.clicked -= HandleCrouchToggle;
            if (_adsHoldBtn != null) _adsHoldBtn.clicked -= HandleAdsHold;
            if (_adsToggleBtn != null) _adsToggleBtn.clicked -= HandleAdsToggle;
            if (_leanHoldBtn != null) _leanHoldBtn.clicked -= HandleLeanHold;
            if (_leanToggleBtn != null) _leanToggleBtn.clicked -= HandleLeanToggle;

            if (_showFpsToggle != null) _showFpsToggle.UnregisterValueChangedCallback(HandleShowFpsChanged);
            if (_showCrosshairToggle != null) _showCrosshairToggle.UnregisterValueChangedCallback(HandleShowCrosshairChanged);
            if (_showControlsHintToggle != null) _showControlsHintToggle.UnregisterValueChangedCallback(HandleShowControlsHintChanged);
            if (_showCompassStripToggle != null) _showCompassStripToggle.UnregisterValueChangedCallback(HandleShowCompassStripChanged);
            if (_showContractTrackerToggle != null) _showContractTrackerToggle.UnregisterValueChangedCallback(HandleShowContractTrackerChanged);
            if (_headbobSlider != null) _headbobSlider.UnregisterValueChangedCallback(HandleHeadbobChanged);
            if (_hudScaleCompactBtn != null) _hudScaleCompactBtn.clicked -= HandleHudScaleCompact;
            if (_hudScaleStandardBtn != null) _hudScaleStandardBtn.clicked -= HandleHudScaleStandard;
            if (_hudScaleLargeBtn != null) _hudScaleLargeBtn.clicked -= HandleHudScaleLarge;
        }

        // ---- Navigation & Modal Handlers ----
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

        private void HandleOpenBugReportFromPause()
        {
            UiClickFeedbackRequested?.Invoke();
            AlphaBugReportController bugReporter = AlphaBugReportController.Instance ?? FindAnyObjectByType<AlphaBugReportController>();
            Close(notify: true);
            if (bugReporter != null)
            {
                bugReporter.TriggerCaptureAndOpen();
            }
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

        private void HandleDoneClicked()
        {
            UiConfirmFeedbackRequested?.Invoke();
            Close(notify: true);
        }

        private void HandleResetDefaultsClicked()
        {
            UiConfirmFeedbackRequested?.Invoke();
            _currentSettings = GameSettingsState.CreateDefault();
            _statusMessage = "Alle Einstellungen auf Standardwerte zurückgesetzt und gespeichert.";
            RebuildResolutionChoices();
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleQuitGameClicked()
        {
            UiClickFeedbackRequested?.Invoke();
            if (_openedFromRaid && !_raidQuitArmed)
            {
                _raidQuitArmed = true;
                Render();
                return;
            }

            _raidQuitArmed = false;
            QuitGameRequested?.Invoke();
        }

        private void HandleSelectDisplayTab() { UiClickFeedbackRequested?.Invoke(); SelectCategory(OptionsCategory.Display); }
        private void HandleSelectGraphicsTab() { UiClickFeedbackRequested?.Invoke(); SelectCategory(OptionsCategory.Graphics); }
        private void HandleSelectAudioTab() { UiClickFeedbackRequested?.Invoke(); SelectCategory(OptionsCategory.Audio); }
        private void HandleSelectControlsTab() { UiClickFeedbackRequested?.Invoke(); SelectCategory(OptionsCategory.Controls); }
        private void HandleSelectGameplayTab() { UiClickFeedbackRequested?.Invoke(); SelectCategory(OptionsCategory.Gameplay); }

        // ---- Display Handlers ----
        private void HandleResolutionChanged(ChangeEvent<string> evt)
        {
            if (_resolutionDropdown == null || string.IsNullOrEmpty(evt.newValue))
            {
                return;
            }

            int idx = _resolutionChoices.IndexOf(evt.newValue);
            if (idx < 0 || idx >= _resolutionOptions.Count)
            {
                return;
            }

            EnsureSettingsNormalized();
            DisplayResolutionOption opt = _resolutionOptions[idx];
            _currentSettings.SetExplicitResolution(opt.Width, opt.Height);
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Auflösung auf {0} übernommen und gespeichert.", opt.Label);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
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

        private void HandleSelectExclusiveFullscreen()
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.DisplayMode = GameDisplayMode.ExclusiveFullscreen;
            _statusMessage = "Exklusives Vollbild übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.ExclusiveFullscreen);
        }

        private void HandleSelectWindowed()
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.DisplayMode = GameDisplayMode.Windowed;
            _statusMessage = "Fenstermodus übernommen und gespeichert.";
            Render();
            DisplayModeSelected?.Invoke(GameDisplayMode.Windowed);
        }

        private void HandleVSyncChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.VSyncEnabled = evt.newValue;
            _statusMessage = evt.newValue ? "VSync aktiviert." : "VSync deaktiviert.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleSelectFps60() => ApplyFpsLimitSelection(60);
        private void HandleSelectFps120() => ApplyFpsLimitSelection(120);
        private void HandleSelectFps144() => ApplyFpsLimitSelection(144);
        private void HandleSelectFpsUnlimited() => ApplyFpsLimitSelection(0);

        private void ApplyFpsLimitSelection(int fpsLimit)
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            int normalized = GameSettingsState.NormalizeFpsLimit(fpsLimit);
            _currentSettings.FpsLimit = normalized;

            if (normalized > 0)
            {
                bool disabledVSync = _currentSettings.VSyncEnabled;
                _currentSettings.VSyncEnabled = false;
                _statusMessage = disabledVSync
                    ? string.Format(CultureInfo.InvariantCulture, "FPS-Limit auf {0} FPS gesetzt (VSync deaktiviert).", normalized)
                    : string.Format(CultureInfo.InvariantCulture, "FPS-Limit auf {0} FPS gesetzt.", normalized);
            }
            else
            {
                _statusMessage = _currentSettings.VSyncEnabled
                    ? "FPS-Limit entfernt (Unbegrenzt · VSync aktiv)."
                    : "FPS-Limit entfernt (Unbegrenzt).";
            }

            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleFovChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            float fov = GameSettingsState.ClampFieldOfView(evt.newValue);
            _currentSettings.FieldOfView = fov;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Sichtfeld (FOV) auf {0:0}° übernommen.", fov);
            if (_fovValueLabel != null) _fovValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0:0}°", fov);
            if (_saveStatusLabel != null) _saveStatusLabel.text = _statusMessage;
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        // ---- Graphics Handlers ----
        private void HandleGraphicsPresetChanged(ChangeEvent<string> evt)
        {
            if (_graphicsPresetDropdown == null) return;
            int idx = _graphicsPresetDropdown.index;
            if (idx < 0 || idx > (int)GraphicsQualityPreset.Custom) return;

            EnsureSettingsNormalized();
            var preset = (GraphicsQualityPreset)idx;
            _currentSettings.Graphics.ApplyPreset(preset);
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Grafik-Vorlage: {0} übernommen.", FormatPresetLabel(preset));
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleRenderScaleChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 50, 100);
            _currentSettings.Graphics.RenderScale = pct / 100f;
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Render-Skalierung: {0} % übernommen.", pct);
            if (_renderScaleValueLabel != null) _renderScaleValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} %", pct);
            UpdateGraphicsPresetIndicator();
            if (_saveStatusLabel != null) _saveStatusLabel.text = _statusMessage;
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleShadowQualityChanged(ChangeEvent<string> evt)
        {
            if (_shadowDropdown == null) return;
            int idx = _shadowDropdown.index;
            if (idx < 0 || idx > (int)ShadowQualityLevel.Ultra) return;

            EnsureSettingsNormalized();
            _currentSettings.Graphics.ShadowQuality = (ShadowQualityLevel)idx;
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Schattenqualität: {0} übernommen.", evt.newValue);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleAntiAliasingChanged(ChangeEvent<string> evt)
        {
            if (_aaDropdown == null) return;
            EnsureSettingsNormalized();
            _currentSettings.Graphics.AntiAliasing = _aaDropdown.index switch
            {
                1 => AntiAliasingLevel.Msaa2x,
                2 => AntiAliasingLevel.Msaa4x,
                _ => AntiAliasingLevel.Off
            };
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Anti-Aliasing: {0} übernommen.", evt.newValue);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleTextureQualityChanged(ChangeEvent<string> evt)
        {
            if (_textureDropdown == null) return;
            int idx = _textureDropdown.index;
            if (idx < 0 || idx > (int)TextureQualityLevel.Quarter) return;

            EnsureSettingsNormalized();
            _currentSettings.Graphics.TextureQuality = (TextureQualityLevel)idx;
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Texturqualität: {0} übernommen.", evt.newValue);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleAnisotropicChanged(ChangeEvent<string> evt)
        {
            if (_anisoDropdown == null) return;
            int idx = _anisoDropdown.index;
            if (idx < 0 || idx > (int)AnisotropicFilteringMode.ForceEnable) return;

            EnsureSettingsNormalized();
            _currentSettings.Graphics.AnisotropicFiltering = (AnisotropicFilteringMode)idx;
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Anisotrope Filterung: {0} übernommen.", evt.newValue);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleLodQualityChanged(ChangeEvent<string> evt)
        {
            if (_lodDropdown == null) return;
            int idx = _lodDropdown.index;
            if (idx < 0 || idx > (int)LodQualityLevel.High) return;

            EnsureSettingsNormalized();
            _currentSettings.Graphics.LodQuality = (LodQualityLevel)idx;
            _currentSettings.Graphics.RefreshPresetFromFields();
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Detaildistanz / LOD: {0} übernommen.", evt.newValue);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        // ---- Audio Handlers ----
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
            _currentSettings.Audio.EffectsVolume = pct / 100f;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Effekte-Lautstärke: {0} % übernommen.", pct);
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

        private void HandleAmbientVolumeChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            _currentSettings.Audio.AmbientVolume = pct / 100f;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Umgebungs-Lautstärke: {0} % übernommen.", pct);
            RenderAudioLabelsOnly();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleUiVolumeChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            _currentSettings.Audio.UiVolume = pct / 100f;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "UI-Lautstärke: {0} % übernommen.", pct);
            RenderAudioLabelsOnly();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);

            float now = Time.unscaledTime;
            if (now - _lastUiVolumePreviewTime >= 0.12f)
            {
                _lastUiVolumePreviewTime = now;
                UiClickFeedbackRequested?.Invoke();
            }
        }

        private void HandleMuteInBackgroundChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Audio.MuteInBackground = evt.newValue;
            _statusMessage = evt.newValue ? "Stumm im Hintergrund aktiviert." : "Audio läuft auch im Hintergrund weiter.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        // ---- Controls Handlers ----
        private void HandleMouseSensitivityFocusOut(FocusOutEvent evt) => CommitMouseSensitivityInput();

        private void HandleMouseSensitivityKeyDown(KeyDownEvent evt)
        {
            if (evt == null) return;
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

        private void HandleAdsSensitivityChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            float value = ControlsSettingsState.ClampAdsSensitivity(evt.newValue);
            _currentSettings.Controls.AdsSensitivityMultiplier = value;
            string formatted = ControlsSettingsState.FormatAdsSensitivity(value);
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "ADS-Empfindlichkeit: {0}× übernommen.", formatted);
            if (_adsSensitivityValueLabel != null) _adsSensitivityValueLabel.text = formatted + "×";
            if (_saveStatusLabel != null) _saveStatusLabel.text = _statusMessage;
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleInvertYChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Controls.InvertYAxis = evt.newValue;
            _statusMessage = evt.newValue ? "Y-Achse invertiert." : "Y-Achse normal.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleSprintHold() => SetInputMode("Sprint", InputHoldToggleMode.Hold, (c, m) => c.SprintMode = m);
        private void HandleSprintToggle() => SetInputMode("Sprint", InputHoldToggleMode.Toggle, (c, m) => c.SprintMode = m);
        private void HandleCrouchHold() => SetInputMode("Ducken", InputHoldToggleMode.Hold, (c, m) => c.CrouchMode = m);
        private void HandleCrouchToggle() => SetInputMode("Ducken", InputHoldToggleMode.Toggle, (c, m) => c.CrouchMode = m);
        private void HandleAdsHold() => SetInputMode("Zielen / ADS", InputHoldToggleMode.Hold, (c, m) => c.AdsMode = m);
        private void HandleAdsToggle() => SetInputMode("Zielen / ADS", InputHoldToggleMode.Toggle, (c, m) => c.AdsMode = m);
        private void HandleLeanHold() => SetInputMode("Lehnen", InputHoldToggleMode.Hold, (c, m) => c.LeanMode = m);
        private void HandleLeanToggle() => SetInputMode("Lehnen", InputHoldToggleMode.Toggle, (c, m) => c.LeanMode = m);

        private void SetInputMode(string label, InputHoldToggleMode mode, Action<ControlsSettingsState, InputHoldToggleMode> apply)
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            apply(_currentSettings.Controls, mode);
            _statusMessage = string.Format(
                CultureInfo.InvariantCulture,
                "{0}-Modus: {1} übernommen.",
                label,
                mode == InputHoldToggleMode.Toggle ? "Umschalten" : "Halten");
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        // ---- Gameplay Handlers ----
        private void HandleShowFpsChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.ShowFpsCounter = evt.newValue;
            _statusMessage = evt.newValue ? "FPS-Zähler eingeblendet." : "FPS-Zähler ausgeblendet.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleShowCrosshairChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.ShowCrosshair = evt.newValue;
            _statusMessage = evt.newValue ? "Fadenkreuz eingeblendet." : "Fadenkreuz ausgeblendet.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleShowControlsHintChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.ShowControlsHint = evt.newValue;
            _statusMessage = evt.newValue ? "Steuerungshinweise [F1] eingeblendet." : "Steuerungshinweise [F1] ausgeblendet.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleShowCompassStripChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.ShowCompassStrip = evt.newValue;
            _statusMessage = evt.newValue ? "Kompass-Streifen eingeblendet." : "Kompass-Streifen ausgeblendet.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleShowContractTrackerChanged(ChangeEvent<bool> evt)
        {
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.ShowContractTracker = evt.newValue;
            _statusMessage = evt.newValue ? "Auftrags-Tracker im Raid [J] eingeblendet." : "Auftrags-Tracker im Raid [J] ausgeblendet.";
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleHeadbobChanged(ChangeEvent<float> evt)
        {
            EnsureSettingsNormalized();
            int pct = Mathf.Clamp(Mathf.RoundToInt(evt.newValue), 0, 100);
            _currentSettings.Gameplay.CameraBobIntensity = pct / 100f;
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "Kamerawackeln / Headbob: {0} % übernommen.", pct);
            if (_headbobValueLabel != null) _headbobValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} %", pct);
            if (_saveStatusLabel != null) _saveStatusLabel.text = _statusMessage;
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        private void HandleHudScaleCompact() => SetHudScale(GameplaySettingsState.HudScaleCompact);
        private void HandleHudScaleStandard() => SetHudScale(GameplaySettingsState.HudScaleStandard);
        private void HandleHudScaleLarge() => SetHudScale(GameplaySettingsState.HudScaleLarge);

        private void SetHudScale(float scale)
        {
            UiClickFeedbackRequested?.Invoke();
            EnsureSettingsNormalized();
            _currentSettings.Gameplay.HudScale = GameplaySettingsState.SnapHudScale(scale);
            int pct = Mathf.RoundToInt(_currentSettings.Gameplay.HudScale * 100f);
            _statusMessage = string.Format(CultureInfo.InvariantCulture, "HUD-Skalierung: {0} % übernommen.", pct);
            Render();
            SettingsChanged?.Invoke(_currentSettings.Clone(), _statusMessage);
        }

        // ---- Rendering Helpers ----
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

        private void UpdateGraphicsPresetIndicator()
        {
            GraphicsQualityPreset preset = _currentSettings.Graphics.QualityPreset;
            if (_graphicsPresetPill != null)
            {
                _graphicsPresetPill.text = preset == GraphicsQualityPreset.Custom
                    ? "BENUTZERDEF."
                    : FormatPresetLabel(preset).ToUpperInvariant();
            }

            if (_graphicsPresetDropdown != null)
            {
                _graphicsPresetDropdown.SetValueWithoutNotify(FormatPresetLabel(preset));
            }
        }

        private void RenderAudioLabelsOnly()
        {
            if (_audioMasterValueLabel != null) _audioMasterValueLabel.text = FormatPercent(_currentSettings.Audio.MasterVolume);
            if (_audioEffectsValueLabel != null) _audioEffectsValueLabel.text = FormatPercent(_currentSettings.Audio.EffectsVolume);
            if (_audioMusicValueLabel != null) _audioMusicValueLabel.text = FormatPercent(_currentSettings.Audio.MusicVolume);
            if (_audioAmbientValueLabel != null) _audioAmbientValueLabel.text = FormatPercent(_currentSettings.Audio.AmbientVolume);
            if (_audioUiValueLabel != null) _audioUiValueLabel.text = FormatPercent(_currentSettings.Audio.UiVolume);
            if (_saveStatusLabel != null) _saveStatusLabel.text = _statusMessage;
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

            bool isDisplay = _activeCategory == OptionsCategory.Display;
            bool isGraphics = _activeCategory == OptionsCategory.Graphics;
            bool isAudio = _activeCategory == OptionsCategory.Audio;
            bool isControls = _activeCategory == OptionsCategory.Controls;
            bool isGameplay = _activeCategory == OptionsCategory.Gameplay;

            SetVisible(_panelDisplay, isDisplay);
            SetVisible(_panelGraphics, isGraphics);
            SetVisible(_panelAudio, isAudio);
            SetVisible(_panelControls, isControls);
            SetVisible(_panelGameplay, isGameplay);

            if (_tabDisplayBtn != null) _tabDisplayBtn.EnableInClassList("options-cat-btn-active", isDisplay);
            if (_tabGraphicsBtn != null) _tabGraphicsBtn.EnableInClassList("options-cat-btn-active", isGraphics);
            if (_tabAudioBtn != null) _tabAudioBtn.EnableInClassList("options-cat-btn-active", isAudio);
            if (_tabControlsBtn != null) _tabControlsBtn.EnableInClassList("options-cat-btn-active", isControls);
            if (_tabGameplayBtn != null) _tabGameplayBtn.EnableInClassList("options-cat-btn-active", isGameplay);

            RenderDisplayPanel();
            RenderGraphicsPanel();
            RenderAudioPanel();
            RenderControlsPanel();
            RenderGameplayPanel();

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

        private void RenderDisplayPanel()
        {
            GameDisplayMode mode = _currentSettings.DisplayMode;
            bool isFullscreen = mode == GameDisplayMode.Fullscreen;
            bool isExclusive = mode == GameDisplayMode.ExclusiveFullscreen;
            bool isWindowed = mode == GameDisplayMode.Windowed;

            if (_btnDisplayFullscreen != null) _btnDisplayFullscreen.EnableInClassList("options-segment-btn-active", isFullscreen);
            if (_btnDisplayExclusive != null) _btnDisplayExclusive.EnableInClassList("options-segment-btn-active", isExclusive);
            if (_btnDisplayWindowed != null) _btnDisplayWindowed.EnableInClassList("options-segment-btn-active", isWindowed);

            if (_displayActivePill != null)
            {
                _displayActivePill.text = isWindowed ? "FENSTERMODUS" : (isExclusive ? "EXKLUSIV" : "VOLLBILD");
            }

            if (_resolutionDropdown != null && _resolutionOptions.Count > 0)
            {
                int activeW = _currentSettings.WindowWidth;
                int activeH = _currentSettings.WindowHeight;
                if (_currentSettings.UseNativeResolutionInFullscreen && !isWindowed)
                {
                    DisplaySettingsApplier.GetDesktopDimensions(out activeW, out activeH);
                }

                int matchIdx = FindBestResolutionIndex(activeW, activeH);
                if (matchIdx >= 0)
                {
                    _resolutionDropdown.SetValueWithoutNotify(_resolutionChoices[matchIdx]);
                }
            }

            if (_vsyncToggle != null)
            {
                _vsyncToggle.SetValueWithoutNotify(_currentSettings.VSyncEnabled);
                _vsyncToggle.text = _currentSettings.VSyncEnabled ? "AN" : "AUS";
            }

            int activeFps = _currentSettings.FpsLimit;
            if (_btnFps60 != null)
            {
                _btnFps60.SetEnabled(true);
                _btnFps60.EnableInClassList("options-segment-btn-active", activeFps == 60);
            }

            if (_btnFps120 != null)
            {
                _btnFps120.SetEnabled(true);
                _btnFps120.EnableInClassList("options-segment-btn-active", activeFps == 120);
            }

            if (_btnFps144 != null)
            {
                _btnFps144.SetEnabled(true);
                _btnFps144.EnableInClassList("options-segment-btn-active", activeFps == 144);
            }

            if (_btnFpsUnlimited != null)
            {
                _btnFpsUnlimited.SetEnabled(true);
                _btnFpsUnlimited.EnableInClassList("options-segment-btn-active", activeFps <= 0);
            }

            if (_fovSlider != null)
            {
                _fovSlider.SetValueWithoutNotify(_currentSettings.FieldOfView);
            }

            if (_fovValueLabel != null)
            {
                _fovValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0:0}°", _currentSettings.FieldOfView);
            }

            if (_displayStatusLabel != null)
            {
                DisplaySettingsApplier.GetDesktopDimensions(out int dw, out int dh);
                GameSettingsState.ResolveTargetResolution(_currentSettings, dw, dh, out int rw, out int rh);
                string modeLabel = isWindowed ? "Fenstermodus" : (isExclusive ? "Exklusives Vollbild" : "Vollbild (Randlos)");
                string syncLabel = _currentSettings.VSyncEnabled
                    ? (_currentSettings.FpsLimit > 0
                        ? string.Format(CultureInfo.InvariantCulture, "VSync AN ({0} FPS inaktiv)", _currentSettings.FpsLimit)
                        : "VSync AN")
                    : (_currentSettings.FpsLimit > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} FPS", _currentSettings.FpsLimit)
                        : "FPS Unbegrenzt");
                _displayStatusLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1}×{2} · {3} · FOV {4:0}° — profilübergreifend gespeichert.",
                    modeLabel,
                    rw,
                    rh,
                    syncLabel,
                    _currentSettings.FieldOfView);
            }
        }

        private void RenderGraphicsPanel()
        {
            GraphicsSettingsState gfx = _currentSettings.Graphics;
            UpdateGraphicsPresetIndicator();

            int renderPct = Mathf.Clamp(Mathf.RoundToInt(gfx.RenderScale * 100f), 50, 100);
            if (_renderScaleSlider != null) _renderScaleSlider.SetValueWithoutNotify(renderPct);
            if (_renderScaleValueLabel != null) _renderScaleValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} %", renderPct);

            SetDropdownIndexSafe(_shadowDropdown, (int)gfx.ShadowQuality);
            int aaIdx = gfx.AntiAliasing == AntiAliasingLevel.Msaa4x ? 2 : (gfx.AntiAliasing == AntiAliasingLevel.Msaa2x ? 1 : 0);
            SetDropdownIndexSafe(_aaDropdown, aaIdx);
            SetDropdownIndexSafe(_textureDropdown, (int)gfx.TextureQuality);
            SetDropdownIndexSafe(_anisoDropdown, (int)gfx.AnisotropicFiltering);
            SetDropdownIndexSafe(_lodDropdown, (int)gfx.LodQuality);
        }

        private void RenderAudioPanel()
        {
            AudioSettingsState audio = _currentSettings.Audio;
            if (_audioMasterSlider != null) _audioMasterSlider.SetValueWithoutNotify(Mathf.Round(audio.MasterVolume * 100f));
            if (_audioEffectsSlider != null) _audioEffectsSlider.SetValueWithoutNotify(Mathf.Round(audio.EffectsVolume * 100f));
            if (_audioMusicSlider != null) _audioMusicSlider.SetValueWithoutNotify(Mathf.Round(audio.MusicVolume * 100f));
            if (_audioAmbientSlider != null) _audioAmbientSlider.SetValueWithoutNotify(Mathf.Round(audio.AmbientVolume * 100f));
            if (_audioUiSlider != null) _audioUiSlider.SetValueWithoutNotify(Mathf.Round(audio.UiVolume * 100f));
            if (_audioMuteBgToggle != null)
            {
                _audioMuteBgToggle.SetValueWithoutNotify(audio.MuteInBackground);
                _audioMuteBgToggle.text = audio.MuteInBackground ? "AN" : "AUS";
            }

            RenderAudioLabelsOnly();
        }

        private void RenderControlsPanel()
        {
            ControlsSettingsState controls = _currentSettings.Controls;
            string sensFormatted = ControlsSettingsState.FormatMouseSensitivity(controls.MouseSensitivity);
            if (_controlsStatusPill != null) _controlsStatusPill.text = sensFormatted + "×";
            if (_mouseSensitivityField != null) _mouseSensitivityField.SetValueWithoutNotify(sensFormatted);

            if (_adsSensitivitySlider != null) _adsSensitivitySlider.SetValueWithoutNotify(controls.AdsSensitivityMultiplier);
            if (_adsSensitivityValueLabel != null)
            {
                _adsSensitivityValueLabel.text = ControlsSettingsState.FormatAdsSensitivity(controls.AdsSensitivityMultiplier) + "×";
            }

            if (_invertYToggle != null)
            {
                _invertYToggle.SetValueWithoutNotify(controls.InvertYAxis);
                _invertYToggle.text = controls.InvertYAxis ? "AN" : "AUS";
            }

            if (_sprintHoldBtn != null) _sprintHoldBtn.EnableInClassList("options-segment-btn-active", controls.SprintMode == InputHoldToggleMode.Hold);
            if (_sprintToggleBtn != null) _sprintToggleBtn.EnableInClassList("options-segment-btn-active", controls.SprintMode == InputHoldToggleMode.Toggle);
            if (_crouchHoldBtn != null) _crouchHoldBtn.EnableInClassList("options-segment-btn-active", controls.CrouchMode == InputHoldToggleMode.Hold);
            if (_crouchToggleBtn != null) _crouchToggleBtn.EnableInClassList("options-segment-btn-active", controls.CrouchMode == InputHoldToggleMode.Toggle);
            if (_adsHoldBtn != null) _adsHoldBtn.EnableInClassList("options-segment-btn-active", controls.AdsMode == InputHoldToggleMode.Hold);
            if (_adsToggleBtn != null) _adsToggleBtn.EnableInClassList("options-segment-btn-active", controls.AdsMode == InputHoldToggleMode.Toggle);
            if (_leanHoldBtn != null) _leanHoldBtn.EnableInClassList("options-segment-btn-active", controls.LeanMode == InputHoldToggleMode.Hold);
            if (_leanToggleBtn != null) _leanToggleBtn.EnableInClassList("options-segment-btn-active", controls.LeanMode == InputHoldToggleMode.Toggle);

            if (_controlsStatusLabel != null)
            {
                _controlsStatusLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Aktive Mausempfindlichkeit: {0}× (Standard: 1.00). Eingabe mit Punkt oder Komma; Enter oder Fokuswechsel übernimmt sofort.",
                    sensFormatted);
            }
        }

        private void RenderGameplayPanel()
        {
            GameplaySettingsState gameplay = _currentSettings.Gameplay;
            int hudPct = Mathf.RoundToInt(gameplay.HudScale * 100f);
            if (_gameplayStatusPill != null) _gameplayStatusPill.text = string.Format(CultureInfo.InvariantCulture, "{0} %", hudPct);

            if (_showFpsToggle != null)
            {
                _showFpsToggle.SetValueWithoutNotify(gameplay.ShowFpsCounter);
                _showFpsToggle.text = gameplay.ShowFpsCounter ? "AN" : "AUS";
            }

            if (_showCrosshairToggle != null)
            {
                _showCrosshairToggle.SetValueWithoutNotify(gameplay.ShowCrosshair);
                _showCrosshairToggle.text = gameplay.ShowCrosshair ? "AN" : "AUS";
            }

            if (_showControlsHintToggle != null)
            {
                _showControlsHintToggle.SetValueWithoutNotify(gameplay.ShowControlsHint);
                _showControlsHintToggle.text = gameplay.ShowControlsHint ? "AN" : "AUS";
            }

            if (_showCompassStripToggle != null)
            {
                _showCompassStripToggle.SetValueWithoutNotify(gameplay.ShowCompassStrip);
                _showCompassStripToggle.text = gameplay.ShowCompassStrip ? "AN" : "AUS";
            }

            if (_showContractTrackerToggle != null)
            {
                _showContractTrackerToggle.SetValueWithoutNotify(gameplay.ShowContractTracker);
                _showContractTrackerToggle.text = gameplay.ShowContractTracker ? "AN" : "AUS";
            }

            int bobPct = Mathf.Clamp(Mathf.RoundToInt(gameplay.CameraBobIntensity * 100f), 0, 100);
            if (_headbobSlider != null) _headbobSlider.SetValueWithoutNotify(bobPct);
            if (_headbobValueLabel != null) _headbobValueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} %", bobPct);

            if (_hudScaleCompactBtn != null) _hudScaleCompactBtn.EnableInClassList("options-segment-btn-active", hudPct <= 95);
            if (_hudScaleStandardBtn != null) _hudScaleStandardBtn.EnableInClassList("options-segment-btn-active", hudPct > 95 && hudPct < 108);
            if (_hudScaleLargeBtn != null) _hudScaleLargeBtn.EnableInClassList("options-segment-btn-active", hudPct >= 108);
        }

        private int FindBestResolutionIndex(int width, int height)
        {
            for (int i = 0; i < _resolutionOptions.Count; i++)
            {
                if (_resolutionOptions[i].Width == width && _resolutionOptions[i].Height == height)
                {
                    return i;
                }
            }

            return _resolutionOptions.Count > 0 ? 0 : -1;
        }

        private static string FormatPresetLabel(GraphicsQualityPreset preset)
        {
            switch (preset)
            {
                case GraphicsQualityPreset.Low: return "Niedrig";
                case GraphicsQualityPreset.Medium: return "Mittel";
                case GraphicsQualityPreset.High: return "Hoch";
                case GraphicsQualityPreset.Ultra: return "Ultra";
                default: return "Benutzerdefiniert";
            }
        }

        private static string FormatPercent(float unitVolume)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(unitVolume * 100f), 0, 100);
            return string.Format(CultureInfo.InvariantCulture, "{0} %", pct);
        }

        private static void SetDropdownIndexSafe(DropdownField dropdown, int index)
        {
            if (dropdown == null || dropdown.choices == null || dropdown.choices.Count == 0)
            {
                return;
            }

            int clamped = Mathf.Clamp(index, 0, dropdown.choices.Count - 1);
            dropdown.SetValueWithoutNotify(dropdown.choices[clamped]);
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
