using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public readonly struct HudCompassPoiMarker
    {
        public string PoiId { get; }
        public string ShortLabel { get; }
        public float BearingDegrees { get; }
        public float DistanceMeters { get; }

        public HudCompassPoiMarker(string poiId, string shortLabel, float bearingDegrees, float distanceMeters)
        {
            PoiId = poiId ?? string.Empty;
            ShortLabel = shortLabel ?? string.Empty;
            BearingDegrees = bearingDegrees;
            DistanceMeters = distanceMeters;
        }
    }

    /// <summary>
    /// UI Toolkit controller for the in-raid HUD (Sector, Timer, Compass, Status Cluster, Quickslots,
    /// Vitals, Weapon, Noise, Infection, Extraction, Squad, Spectator).
    /// Pure presentation layer reading deterministic Core.Simulation states.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RaidHudController : MonoBehaviour
    {
        private const float CompassViewportWidthPx = 340f;
        private const float CompassHalfViewportPx = CompassViewportWidthPx * 0.5f;
        private const float CompassPxPerDegree = 2.0f;
        private const float CompassTapeMinDegree = -180f;
        private const float CompassTapeMaxDegree = 540f;
        private const float CompassMarkerEdgeMarginPx = 24f;
        private const float CompassMarkerHalfWidthPx = 20f;
        private const double TimerWarningThresholdSeconds = 300.0;
        private const double TimerCriticalThresholdSeconds = 60.0;
        private const string BreathLabelHint = "[SHIFT] ATEM";
        private const string BreathLabelHolding = "ATEM HALTEN";
        private const string BreathLabelExhausted = "ERSCHÖPFT";

        private readonly ItemIconLookup _iconLookup = new ItemIconLookup();
        private string[] _degreeLabels;

        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _rootContainer;
        private VisualElement _topLeftCol;
        private Label _fpsCounterLabel;
        private VisualElement _raidTimerCard;
        private Label _raidSectorLabel;
        private VisualElement _contractTrackerCard;
        private VisualElement _contractTrackerList;
        private VisualElement _compassStripCard;
        private VisualElement _compassViewport;
        private VisualElement _compassTape;
        private Label _compassHeadingValue;
        private Label _compassExfilQuiet;
        private Label _compassExfilLoud;
        private readonly Label[] _compassPoiMarkers = new Label[3];
        private readonly Label[] _compassTeammateMarkers = new Label[3];
        private readonly bool[] _lastCompassTeammateVisible = new bool[3];
        private readonly string[] _lastCompassTeammateText = new string[3];
        private readonly int[] _lastCompassTeammateSlotIdx = new int[3] { -1, -1, -1 };
        private readonly List<CompassTeammateEntry> _compassTeammateData = new List<CompassTeammateEntry>(3);
        private Vector3 _compassLocalPlayerPos;
        private float _compassTeammateYawDeg;
        private bool _compassTeammatesDirty = true;
        private int _renderedCompassTeammateMarkerCount;

        private struct CompassTeammateEntry
        {
            public int SlotIndex;
            public string DisplayName;
            public Vector3 Position;
            public bool IsDowned;
        }

        private sealed class SquadRowWidgets
        {
            public VisualElement Row;
            public VisualElement Swatch;
            public Label NameLabel;
            public Label DistanceLabel;
            public Label InfectedBadge;
            public Label StateBadge;
            public string LastNameText = string.Empty;
            public int LastDistanceMeters = int.MinValue;
            public string LastStateText = string.Empty;
            public string LastStateClass = string.Empty;
            public int LastCallsignSlot = -1;
            public bool LastInfectedVisible;
            public bool LastDistanceVisible;
            public bool LastRowVisible;
        }
        private VisualElement _statusClusterCard;
        private VisualElement _controlsHelpPanel;
        private Label _timeOfDayPill;
        private VisualElement _flashlightDot;
        private Label _flashlightStatusValue;
        private VisualElement _flashlightBatteryBarFill;
        private Label _flashlightBatteryValue;
        private Button _controlsHelpChip;
        private VisualElement _quickslotBandageCard;
        private VisualElement _quickslotBandageIcon;
        private Label _quickslotBandageCountLabel;
        private VisualElement _quickslotMedkitCard;
        private VisualElement _quickslotMedkitIcon;
        private Label _quickslotMedkitCountLabel;
        private VisualElement _quickslotAntidoteCard;
        private VisualElement _quickslotAntidoteIcon;
        private Label _quickslotAntidoteCountLabel;

        private VisualElement _topCenterStack;
        private VisualElement _vitalsCard;
        private VisualElement _weaponCard;
        private VisualElement _lowHpBloodOverlay;
        private Texture2D _lowHpBloodTexture;
        private int _lastObservedHp = -1;
        private float _damageFlashAlpha;
        private float _lowHpPulsePhase;
        private float _currentLowHpBloodOpacity;
        private Label _raidTimerValue;
        private VisualElement _infectionAlertCard;
        private Label _infectionAlertTitle;
        private Label _infectionCountdownValue;
        private Label _infectionHintValue;
        private Button _useAntidoteButton;
        private VisualElement _extractionCard;
        private Label _extractionTitleValue;
        private VisualElement _extractionBarFill;
        private Label _extractionCountdownValue;
        private VisualElement _itemUseCard;
        private Label _itemUseTitle;
        private VisualElement _itemUseBarFill;
        private Label _itemUseCountdown;
        private Label _interactionPromptValue;

        private VisualElement _vitalsAlertsRow;
        private VisualElement _bleedingAlertBadge;
        private Label _bleedingAlertText;
        private VisualElement _infectionVitalBadge;
        private VisualElement _overweightAlertBadge;
        private Label _overweightAlertText;
        private Label _hpValue;
        private VisualElement _hpBarFill;
        private VisualElement _hpBarCapLock;
        private Label _moveStaminaValue;
        private VisualElement _moveStaminaBarFill;
        private VisualElement _moveStaminaBarCapLock;
        private Label _combatStaminaValue;
        private VisualElement _combatStaminaBarFill;
        private VisualElement _combatStaminaBarCapLock;
        private Label _hungerValue;
        private VisualElement _hungerBarFill;
        private Label _thirstValue;
        private VisualElement _thirstBarFill;
        private Label _noiseValue;
        private VisualElement _noiseBarFill;
        private Label _weightStatusValue;

        private VisualElement _weaponIcon;
        private string _lastWeaponIconId = string.Empty;
        private ItemCategory _lastWeaponIconCategory = ItemCategory.Loot;
        private Label _weaponNameValue;
        private Label _weaponCaliberPill;
        private Label _weaponFireModeBadge;
        private VisualElement _weaponModBadgesRow;
        private WeaponAttachmentFlags _lastRenderedWeaponModFlags;
        private bool _hasRenderedWeaponModBadges;
        private Label _ammoValue;
        private Label _weaponNoiseProfileValue;
        private Label _weaponSlotHint;

        private VisualElement _crosshairReticle;
        private VisualElement _hitmarkerRing;
        private Label _meleeRangeBadge;
        private Label _scopeZoomIndicator;
        private bool _scopeZoomActive;
        private string _scopeZoomText = string.Empty;
        private bool _hasExplicitScopeZoom;
        private readonly VisualElement[] _damageIndicatorSlots = new VisualElement[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorAngles = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorAlphas = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorSeverities = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly bool[] _damageIndicatorActive = new bool[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly bool[] _damageIndicatorHeavy = new bool[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorRenderedAngles = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorRenderedAlphas = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly float[] _damageIndicatorRenderedSeverities = new float[DirectionalDamageIndicatorTracker.MaxIndicators];
        private readonly DirectionalDamageIndicatorTracker _fallbackDamageTracker = new DirectionalDamageIndicatorTracker();
        private Vector3 _lastFallbackPlayerPos;
        private float _lastFallbackPlayerYaw;
        private VisualElement _breathHoldContainer;
        private Label _breathHoldLabel;
        private VisualElement _breathHoldBarFill;
        private bool _breathHoldVisible;
        private float _breathHoldRatio01 = 1f;
        private bool _breathHoldActive;
        private bool _breathHoldExhausted;
        private int _breathHoldLabelState = -1;
        private float _lastRenderedBreathRatio01 = -1f;
        private VisualElement _downedAlertCard;
        private Label _downedAlertTitle;
        private Label _downedCountdownValue;
        private VisualElement _downedBleedoutBarFill;
        private Label _downedHintValue;
        private VisualElement _reviveProgressCard;
        private Label _reviveTargetLabel;
        private VisualElement _reviveBarFill;
        private Label _revivePctValue;
        private VisualElement _squadStatusCard;
        private VisualElement _squadStatusList;
        private VisualElement _spectatorCard;
        private Label _spectatorLifeStatePill;
        private Label _spectatorTargetName;
        private Label _spectatorHpValue;
        private VisualElement _spectatorHpBarFill;
        private Label _spectatorWeaponValue;
        private VisualElement _spectatorModsRow;
        private WeaponAttachmentFlags _lastRenderedSpectatorModFlags;
        private bool _hasRenderedSpectatorModBadges;
        private Button _spectatorShowSummaryButton;
        private Button _spectatorClientLeaveButton;
        private VisualElement _spectatorHostPanel;
        private Label _spectatorHostWaitNote;
        private Label _spectatorHostAbortWarning;
        private Button _spectatorHostAbortButton;
        private VisualElement _spectatorCycleRow;
        private Button _spectatorPrevButton;
        private Button _spectatorNextButton;
        private Label _spectatorTargetIndexLabel;

        private bool _visible;
        private bool _crosshairSuppressed;
        private bool _showCrosshairSetting = true;
        private bool _showFpsCounter;
        private bool _showControlsHintSetting;
        private bool _controlsHelpVisible;
        private bool _showCompassStrip = true;
        private bool _showContractTracker = true;
        private readonly List<RaidContractTrackerEntry> _contractTrackerEntries = new List<RaidContractTrackerEntry>(3);
        private readonly List<HudCompassPoiMarker> _compassPoiMarkerData = new List<HudCompassPoiMarker>(3);
        private readonly List<string> _visibleCompassPoiLabels = new List<string>(3);
        private readonly bool[] _lastCompassPoiVisible = new bool[3];
        private bool _compassPoiMarkersDirty = true;
        private int _renderedContractTrackerRowCount;
        private int _renderedCompassPoiMarkerCount;
        private float _hudScale = GameplaySettingsState.HudScaleStandard;
        private float _fpsSampleAccum;
        private int _fpsSampleFrames;
        private float _fpsDisplayValue;
        private float _adsCrosshairBlend01;
        private bool _meleeTargetInRange;
        private float _hitmarkerRemainingSeconds;
        private bool _hitmarkerIsKill;

        private string _sectorCode = string.Empty;
        private string _sectorName = string.Empty;
        private bool _hasSectorContext;

        private float _compassYawDeg;
        private float _quietExfilAngleDeg = float.NaN;
        private float _loudExfilAngleDeg = float.NaN;
        private bool _compassVisualsDirty = true;
        private float _lastRenderedYaw = -999f;
        private float _lastRenderedQuietAngle = float.NaN;
        private float _lastRenderedLoudAngle = float.NaN;
        private int _lastRenderedHeadingDegInt = -1;
        private bool _lastQuietExfilVisible;
        private bool _lastLoudExfilVisible;

        private double _timerDisplaySeconds;
        private bool _timerIsCritical;
        private int _antidoteCount;
        private int _bandageCount;
        private int _medkitCount;
        private bool _hasExplicitQuickslotCounts;
        private int _lastRenderedBandageCount = -1;
        private int _lastRenderedMedkitCount = -1;
        private int _lastRenderedAntidoteCount = -1;
        private int _lastRenderedBatteryPctInt = -1;
        private bool _isInfected;
        private bool _isInfectionCritical;
        private double _infectionRemainingSeconds;
        private bool _isExtracting;
        private string _extractionTitle = string.Empty;
        private bool _extractionIsLoud;
        private float _extractionProgress01;
        private double _extractionRemainingSeconds;
        private string _interactionPrompt = string.Empty;
        private bool _isNightMode;
        private bool _isFlashlightOn;
        private float _flashlightBatteryPct = 100f;
        private float _hungerPercent = 100f;
        private SurvivalNeedLevel _hungerLevel = SurvivalNeedLevel.Normal;
        private float _thirstPercent = 100f;
        private SurvivalNeedLevel _thirstLevel = SurvivalNeedLevel.Normal;
        private int _bleedStacks;
        private float _carryWeightKg = 8.4f;
        private EncumbranceLevel _weightLevel = EncumbranceLevel.Light;
        private bool _isUsingItem;
        private string _usingItemTitle = string.Empty;
        private float _useProgress01;
        private float _useRemainingSeconds;
        private PlayerCombatState _combatState;
        private PlayerLifeState _localLifeState = PlayerLifeState.Alive;
        private float _localBleedoutSeconds;
        private float _localBleedoutMaxSeconds = 30f;
        private float _localReviveProgress01;
        private bool _revivePromptVisible;
        private string _reviveTargetName = string.Empty;
        private float _reviveTargetProgress01;
        private readonly List<CoopPlayerPoseNetData> _squadStatuses = new List<CoopPlayerPoseNetData>(4);
        private readonly SquadRowWidgets[] _squadRowPool = new SquadRowWidgets[4];
        private bool _squadRowPoolInitialized;
        private bool _hasSquadLocalPlayerPos;
        private Vector3 _squadLocalPlayerPos;
        private ulong _squadLocalClientId;
        private string _lastSquadSummary = string.Empty;
        private readonly List<string> _squadSummaryPartsScratch = new List<string>(4);
        private bool _isSpectating;
        private bool _spectatorIsHost;
        private bool _spectatorHostAbortArmed;
        private bool _spectatorShowSummaryButtonVisible;
        private string _spectatorTargetNameText = string.Empty;
        private int _spectatorTargetHp = 100;
        private int _spectatorTargetMaxHp = 100;
        private PlayerLifeState _spectatorTargetLifeState = PlayerLifeState.Alive;
        private string _spectatorTargetWeaponName = string.Empty;
        private WeaponAttachmentFlags _spectatorTargetAttachments;
        private int _spectatorTargetIndex1Based;
        private int _spectatorTargetCount;

        public VisualElement Root { get; private set; }
        public bool IsHudVisible => _rootContainer != null && !_rootContainer.ClassListContains("hidden");
        public bool IsFpsCounterVisible => _fpsCounterLabel != null && !_fpsCounterLabel.ClassListContains("hidden");
        public string CurrentFpsText => _fpsCounterLabel != null ? _fpsCounterLabel.text : string.Empty;
        public bool IsCrosshairSettingEnabled => _showCrosshairSetting;
        public bool IsCrosshairReticleVisible => _crosshairReticle != null && !_crosshairReticle.ClassListContains("hidden");
        public bool IsCompassVisible => _compassStripCard != null && !_compassStripCard.ClassListContains("hidden");
        public bool IsContractTrackerVisible => _contractTrackerCard != null && !_contractTrackerCard.ClassListContains("hidden");
        public bool IsContractTrackerCollapsed => !_showContractTracker;
        public int RenderedContractTrackerRowCount => _renderedContractTrackerRowCount;
        public int RenderedCompassPoiMarkerCount => _renderedCompassPoiMarkerCount;
        public int RenderedCompassTeammateMarkerCount => _renderedCompassTeammateMarkerCount;
        public IReadOnlyList<string> GetVisibleCompassPoiLabels() => _visibleCompassPoiLabels;
        public bool IsControlsHelpVisible => _controlsHelpPanel != null && !_controlsHelpPanel.ClassListContains("hidden");
        public string CurrentSectorLabelText => _raidSectorLabel != null ? _raidSectorLabel.text : string.Empty;
        public float CurrentHudScale => _hudScale;
        public float CurrentLowHpBloodOpacity => _currentLowHpBloodOpacity;
        public bool IsLowHpBloodOverlayVisible => _lowHpBloodOverlay != null && !_lowHpBloodOverlay.ClassListContains("hidden") && _currentLowHpBloodOpacity > 0.01f;
        public string CurrentRaidTimerText => _raidTimerValue != null ? _raidTimerValue.text : string.Empty;
        public string CurrentWeaponText => _weaponNameValue != null ? _weaponNameValue.text : string.Empty;
        public string CurrentCaliberText => _weaponCaliberPill != null ? _weaponCaliberPill.text : string.Empty;
        public bool IsFireModeBadgeVisible => _weaponFireModeBadge != null && !_weaponFireModeBadge.ClassListContains("hidden");
        public string CurrentFireModeBadgeText => _weaponFireModeBadge != null ? _weaponFireModeBadge.text : string.Empty;
        public string CurrentAmmoText => _ammoValue != null ? _ammoValue.text : string.Empty;
        public string CurrentNoiseText => _noiseValue != null ? _noiseValue.text : string.Empty;
        public string CurrentNoiseProfileText => _weaponNoiseProfileValue != null ? _weaponNoiseProfileValue.text : string.Empty;
        public string CurrentWeaponSlotHintText => _weaponSlotHint != null ? _weaponSlotHint.text : string.Empty;

        public bool IsModBadgeVisible(WeaponAttachmentFlags flag)
        {
            if (_weaponModBadgesRow == null || flag == WeaponAttachmentFlags.None)
            {
                return false;
            }

            Label badge = _weaponModBadgesRow.Q<Label>("weapon-mod-badge-" + flag);
            return badge != null && !badge.ClassListContains("hidden");
        }

        public bool IsScopeZoomIndicatorVisible => _scopeZoomIndicator != null && !_scopeZoomIndicator.ClassListContains("hidden");
        public string CurrentScopeZoomIndicatorText => _scopeZoomIndicator != null ? _scopeZoomIndicator.text : string.Empty;
        public bool IsBreathHoldIndicatorVisible => _breathHoldContainer != null && !_breathHoldContainer.ClassListContains("hidden");
        public float DisplayedBreathRatio01 => _breathHoldRatio01;

        public int ActiveDirectionalDamageIndicatorCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _damageIndicatorActive.Length; i++)
                {
                    if (_damageIndicatorActive[i] && _damageIndicatorAlphas[i] > 0.001f)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public float GetDirectionalDamageIndicatorAngle(int index)
        {
            if (index < 0 || index >= _damageIndicatorAngles.Length)
            {
                return 0f;
            }

            return _damageIndicatorAngles[index];
        }

        public float GetDirectionalDamageIndicatorOpacity(int index)
        {
            if (index < 0 || index >= _damageIndicatorAlphas.Length || !_damageIndicatorActive[index])
            {
                return 0f;
            }

            return _damageIndicatorAlphas[index];
        }

        public bool IsInfectionAlertVisible => _infectionAlertCard != null && !_infectionAlertCard.ClassListContains("hidden");
        public string CurrentInfectionCountdownText => _infectionCountdownValue != null ? _infectionCountdownValue.text : string.Empty;
        public bool IsExtractionVisible => _extractionCard != null && !_extractionCard.ClassListContains("hidden");
        public string CurrentExtractionTitleText => _extractionTitleValue != null ? _extractionTitleValue.text : string.Empty;
        public string CurrentExtractionCountdownText => _extractionCountdownValue != null ? _extractionCountdownValue.text : string.Empty;
        public bool IsMeleeRangeBadgeVisible => false;
        public bool IsHitmarkerVisible => _hitmarkerRing != null && !_hitmarkerRing.ClassListContains("hidden");
        public bool IsHeadshotHitmarkerActive => false;
        public bool IsKillHitmarkerActive => IsHitmarkerVisible && _hitmarkerIsKill;
        public bool IsBleedingBadgeVisible => _bleedingAlertBadge != null && !_bleedingAlertBadge.ClassListContains("hidden");
        public bool IsItemUseCardVisible => _itemUseCard != null && !_itemUseCard.ClassListContains("hidden");
        public string CurrentHungerText => _hungerValue != null ? _hungerValue.text : string.Empty;
        public string CurrentThirstText => _thirstValue != null ? _thirstValue.text : string.Empty;
        public string CurrentWeightText => _weightStatusValue != null ? _weightStatusValue.text : string.Empty;
        public bool IsDownedCardVisible => _downedAlertCard != null && !_downedAlertCard.ClassListContains("hidden");
        public string CurrentDownedTitleText => _downedAlertTitle != null ? _downedAlertTitle.text : string.Empty;
        public string CurrentDownedCountdownText => _downedCountdownValue != null ? _downedCountdownValue.text : string.Empty;
        public bool IsReviveCardVisible => _reviveProgressCard != null && !_reviveProgressCard.ClassListContains("hidden");
        public string CurrentReviveLabelText => _reviveTargetLabel != null ? _reviveTargetLabel.text : string.Empty;
        public bool IsSquadStatusVisible => _squadStatusCard != null && !_squadStatusCard.ClassListContains("hidden");
        public string CurrentSquadStatusSummary => _lastSquadSummary;
        public bool IsSpectatorCardVisible => _spectatorCard != null && !_spectatorCard.ClassListContains("hidden");
        public string CurrentSpectatorTargetName => _spectatorTargetName != null ? _spectatorTargetName.text : string.Empty;
        public string CurrentSpectatorLifeStateText => _spectatorLifeStatePill != null ? _spectatorLifeStatePill.text : string.Empty;
        public string CurrentSpectatorWeaponText => _spectatorWeaponValue != null ? _spectatorWeaponValue.text : string.Empty;
        public bool IsSpectatorShowSummaryButtonVisible => _spectatorShowSummaryButton != null && !_spectatorShowSummaryButton.ClassListContains("hidden");
        public bool IsSpectatorClientLeaveButtonVisible => _spectatorClientLeaveButton != null && !_spectatorClientLeaveButton.ClassListContains("hidden");
        public bool IsSpectatorHostPanelVisible => _spectatorHostPanel != null && !_spectatorHostPanel.ClassListContains("hidden");
        public bool IsSpectatorHostAbortWarningVisible => _spectatorHostAbortWarning != null && !_spectatorHostAbortWarning.ClassListContains("hidden");
        public bool IsSpectatorCycleButtonsVisible => _spectatorCycleRow != null && !_spectatorCycleRow.ClassListContains("hidden");
        public string CurrentSpectatorTargetIndexText => _spectatorTargetIndexLabel != null ? _spectatorTargetIndexLabel.text : string.Empty;

        public bool IsSpectatorModBadgeVisible(WeaponAttachmentFlags flag)
        {
            if (_spectatorModsRow == null || flag == WeaponAttachmentFlags.None)
            {
                return false;
            }

            Label badge = _spectatorModsRow.Q<Label>("spectator-mod-badge-" + flag);
            return badge != null && !badge.ClassListContains("hidden");
        }

        public event Action UseAntidoteRequested;
        public event Action SpectatorShowSummaryRequested;
        public event Action SpectatorLeaveRequested;
        public event Action SpectatorHostEmergencyAbortRequested;
        public event Action<int> SpectatorCycleTargetRequested;
        public event Action<bool> ContractTrackerToggled;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null) _panelRenderer.sortingOrder = 10;
            EnsureDegreeLabels();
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

            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
                app.SettingsChanged += HandleGameSettingsChanged;
                ApplySettings(app.GameSettings);
            }
        }

        private void OnDisable()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            UnbindButtons();
            Root = null;
            _rootContainer = null;
            _lastReloadVersion = -1;
        }

        private void Update()
        {
            if (_visible)
            {
                Keyboard kb = Keyboard.current;
                bool hotkeysAllowed = kb != null &&
                                      !_crosshairSuppressed &&
                                      !AlphaBugReportController.IsAnyModalOpenOrCapturing &&
                                      !IsTextInputFocused();
                if (hotkeysAllowed && kb.f1Key != null && kb.f1Key.wasPressedThisFrame)
                {
                    ToggleControlsHelp();
                }

                if (hotkeysAllowed && kb.jKey != null && kb.jKey.wasPressedThisFrame)
                {
                    ToggleContractTracker();
                }
            }

            if (_showFpsCounter && _fpsCounterLabel != null)
            {
                float dt = Time.unscaledDeltaTime;
                if (dt > 0.0001f)
                {
                    _fpsSampleAccum += dt;
                    _fpsSampleFrames++;
                    if (_fpsSampleAccum >= 0.25f)
                    {
                        _fpsDisplayValue = _fpsSampleFrames / _fpsSampleAccum;
                        _fpsSampleAccum = 0f;
                        _fpsSampleFrames = 0;
                        _fpsCounterLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} FPS", Mathf.Max(0, Mathf.RoundToInt(_fpsDisplayValue)));
                    }
                }
            }

            if (_hitmarkerRemainingSeconds > 0f)
            {
                _hitmarkerRemainingSeconds = Mathf.Max(0f, _hitmarkerRemainingSeconds - Time.deltaTime);
                if (_hitmarkerRemainingSeconds <= 0f)
                {
                    _hitmarkerIsKill = false;
                    RenderCrosshairFeedback();
                }
            }

            if (_fallbackDamageTracker.ActiveCount > 0)
            {
                _fallbackDamageTracker.Tick(Time.deltaTime);
                ApplyTrackerToSlots(_fallbackDamageTracker, _lastFallbackPlayerPos, _lastFallbackPlayerYaw);
            }

            bool bloodNeedsTick = _damageFlashAlpha > 0.001f ||
                                  (_visible && !_isSpectating &&
                                   ((_combatState != null && _combatState.MaxHp > 0 && ((float)_combatState.CurrentHp / _combatState.MaxHp) <= 0.50f) ||
                                    _bleedStacks > 0 ||
                                    _localLifeState != PlayerLifeState.Alive));
            if (bloodNeedsTick)
            {
                if (_damageFlashAlpha > 0f)
                {
                    _damageFlashAlpha = Mathf.Max(0f, _damageFlashAlpha - (Time.deltaTime * 2.4f));
                }

                _lowHpPulsePhase += Time.deltaTime * 5.2f;
                UpdateLowHpBloodOverlayVisual();
            }
        }

        public void SetSectorContext(string sectorCode, string sectorName, bool isNight)
        {
            string newCode = sectorCode != null ? sectorCode.Trim() : string.Empty;
            string newName = sectorName != null ? sectorName.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(newCode) || !string.IsNullOrEmpty(newName))
            {
                _sectorCode = newCode;
                _sectorName = newName;
                _hasSectorContext = true;
            }
            _isNightMode = isNight;
            RequestRender();
        }

        public void SetHudPreferences(bool showControlsHint, bool showCompassStrip)
        {
            bool controlsChanged = _showControlsHintSetting != showControlsHint;
            _showControlsHintSetting = showControlsHint;
            if (controlsChanged)
            {
                _controlsHelpVisible = showControlsHint;
            }

            _showCompassStrip = showCompassStrip;
            _compassVisualsDirty = true;
            RequestRender();
        }

        public void SetCompassHeading(float playerYawDegrees, float quietExfilAngleDeg = float.NaN, float loudExfilAngleDeg = float.NaN)
        {
            _compassYawDeg = NormalizeAngle360(playerYawDegrees);
            _quietExfilAngleDeg = quietExfilAngleDeg;
            _loudExfilAngleDeg = loudExfilAngleDeg;

            if (_compassStripCard != null && _showCompassStrip && _visible)
            {
                ApplyCompassVisuals();
            }
            else
            {
                _compassVisualsDirty = true;
            }
        }

        public void SetMedicalQuickslotCounts(int bandages, int medkits, int antidotes)
        {
            _hasExplicitQuickslotCounts = true;
            _bandageCount = Math.Max(0, bandages);
            _medkitCount = Math.Max(0, medkits);
            _antidoteCount = Math.Max(0, antidotes);
            RequestRender();
        }

        public void SetCompassPoiMarkers(IReadOnlyList<HudCompassPoiMarker> markers)
        {
            int newCount = markers != null ? Math.Min(3, markers.Count) : 0;
            bool changed = newCount != _compassPoiMarkerData.Count;
            if (!changed)
            {
                for (int i = 0; i < newCount; i++)
                {
                    HudCompassPoiMarker a = _compassPoiMarkerData[i];
                    HudCompassPoiMarker b = markers[i];
                    if (!string.Equals(a.PoiId, b.PoiId, StringComparison.Ordinal) ||
                        !string.Equals(a.ShortLabel, b.ShortLabel, StringComparison.Ordinal) ||
                        Mathf.Abs(Mathf.DeltaAngle(a.BearingDegrees, b.BearingDegrees)) >= 0.25f ||
                        Mathf.Abs(a.DistanceMeters - b.DistanceMeters) >= 0.5f)
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed)
            {
                return;
            }

            _compassPoiMarkerData.Clear();
            for (int i = 0; i < newCount; i++)
            {
                _compassPoiMarkerData.Add(markers[i]);
            }

            _compassPoiMarkersDirty = true;
            _compassVisualsDirty = true;
            if (_compassStripCard != null && _showCompassStrip && _visible)
            {
                ApplyCompassVisuals();
            }
            else if (!_showCompassStrip)
            {
                HideAllCompassPoiMarkers();
            }
        }

        public void SetContractTrackerEntries(IReadOnlyList<RaidContractTrackerEntry> entries)
        {
            _contractTrackerEntries.Clear();
            if (entries != null)
            {
                int count = Math.Min(3, entries.Count);
                for (int i = 0; i < count; i++)
                {
                    if (entries[i] != null)
                    {
                        _contractTrackerEntries.Add(entries[i]);
                    }
                }
            }

            RenderContractTracker();
        }

        public void SetContractTrackerVisible(bool visible)
        {
            _showContractTracker = visible;
            RenderContractTracker();
        }

        public void ToggleContractTracker()
        {
            _showContractTracker = !_showContractTracker;
            RenderContractTracker();
            ContractTrackerToggled?.Invoke(_showContractTracker);
        }

        public void ToggleControlsHelp()
        {
            _controlsHelpVisible = !_controlsHelpVisible;
            RenderControlsHelpVisibility();
        }

        public void SetMeleeTargetInRange(bool inRange)
        {
            if (_meleeTargetInRange == inRange)
            {
                return;
            }

            _meleeTargetInRange = inRange;
            RenderCrosshairFeedback();
        }

        public void TriggerHitmarker(bool isKill, float durationSeconds = 0.22f)
        {
            TriggerHitmarker(isKill, isHeadshot: false, durationSeconds);
        }

        public void TriggerHitmarker(bool isKill, bool isHeadshot, float durationSeconds = 0.22f)
        {
            _hitmarkerIsKill = isKill;
            // #186: No separate headshot visual effect — normal headshot shows white X, kill headshot shows red cross.
            _hitmarkerRemainingSeconds = Mathf.Max(0.05f, durationSeconds);
            RenderCrosshairFeedback();
        }

        public void UpdateDirectionalDamageIndicators(
            DirectionalDamageIndicatorTracker tracker,
            Vector3 playerWorldPos,
            float playerYawDegrees)
        {
            if (_fallbackDamageTracker.ActiveCount > 0)
            {
                _fallbackDamageTracker.Clear();
            }

            if (tracker == null)
            {
                ClearDirectionalDamageIndicators();
                return;
            }

            ApplyTrackerToSlots(tracker, playerWorldPos, playerYawDegrees);
        }

        public void SetDirectionalDamageSlot(
            int index,
            bool visible,
            float relativeAngleDegrees,
            float alpha01,
            float severity01)
        {
            if (index < 0 || index >= DirectionalDamageIndicatorTracker.MaxIndicators)
            {
                return;
            }

            float clampedAlpha = visible ? Mathf.Clamp01(alpha01) : 0f;
            bool active = visible && clampedAlpha > 0.001f;
            float safeAngle = float.IsNaN(relativeAngleDegrees) || float.IsInfinity(relativeAngleDegrees)
                ? 0f
                : relativeAngleDegrees;
            float safeSeverity = float.IsNaN(severity01) || float.IsInfinity(severity01)
                ? 0f
                : Mathf.Clamp01(severity01);

            _damageIndicatorActive[index] = active;
            _damageIndicatorAngles[index] = safeAngle;
            _damageIndicatorAlphas[index] = clampedAlpha;
            _damageIndicatorSeverities[index] = safeSeverity;

            ApplyDamageIndicatorVisual(index, force: false);
        }

        public void TriggerDirectionalDamage(
            Vector3 attackerWorldPos,
            int damage,
            int maxHp,
            DirectionalDamageSourceKind sourceKind,
            bool isAimingDownSights,
            float cameraBobIntensity,
            Vector3 playerWorldPos,
            float playerYawDegrees)
        {
            _lastFallbackPlayerPos = playerWorldPos;
            _lastFallbackPlayerYaw = playerYawDegrees;
            var simAttackerPos = new SimVector3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z);
            var simPlayerPos = new SimVector3(playerWorldPos.x, playerWorldPos.y, playerWorldPos.z);
            _fallbackDamageTracker.RecordDirectionalHit(
                simAttackerPos,
                simPlayerPos,
                playerYawDegrees,
                damage,
                maxHp,
                sourceKind,
                isAimingDownSights,
                cameraBobIntensity);
            ApplyTrackerToSlots(_fallbackDamageTracker, playerWorldPos, playerYawDegrees);
        }

        public void ClearDirectionalDamageIndicators()
        {
            _fallbackDamageTracker.Clear();
            for (int i = 0; i < DirectionalDamageIndicatorTracker.MaxIndicators; i++)
            {
                SetDirectionalDamageSlot(i, false, 0f, 0f, 0f);
            }
        }

        public void SetBreathHoldState(
            bool visible,
            float breathRatio01,
            bool isHoldingBreath,
            bool isExhaustedRecovering)
        {
            float clampedRatio = float.IsNaN(breathRatio01) || float.IsInfinity(breathRatio01)
                ? 0f
                : Mathf.Clamp01(breathRatio01);

            _breathHoldVisible = visible;
            _breathHoldRatio01 = clampedRatio;
            _breathHoldActive = isHoldingBreath;
            _breathHoldExhausted = isExhaustedRecovering;
            RenderBreathHoldVisual(force: false);
        }

        public void SetHudVisible(bool visible)
        {
            _visible = visible;
            Render();
        }

        private void HandleGameSettingsChanged(GameSettingsState settings)
        {
            ApplySettings(settings);
        }

        public void ApplySettings(GameSettingsState settings)
        {
            GameplaySettingsState gameplay = settings?.Gameplay;
            if (gameplay == null)
            {
                return;
            }

            _showFpsCounter = gameplay.ShowFpsCounter;
            _showCrosshairSetting = gameplay.ShowCrosshair;
            bool controlsChanged = _showControlsHintSetting != gameplay.ShowControlsHint;
            _showControlsHintSetting = gameplay.ShowControlsHint;
            if (controlsChanged)
            {
                _controlsHelpVisible = gameplay.ShowControlsHint;
            }

            _showCompassStrip = gameplay.ShowCompassStrip;
            _showContractTracker = gameplay.ShowContractTracker;
            _compassVisualsDirty = true;
            _compassPoiMarkersDirty = true;
            _hudScale = GameplaySettingsState.SnapHudScale(gameplay.HudScale);

            SetVisible(_fpsCounterLabel, _showFpsCounter);
            if (_showFpsCounter && _fpsCounterLabel != null && string.IsNullOrWhiteSpace(_fpsCounterLabel.text))
            {
                _fpsCounterLabel.text = "0 FPS";
            }

            SetVisible(_compassStripCard, _showCompassStrip);
            if (_showCompassStrip && _visible)
            {
                ApplyCompassVisuals();
            }
            else if (!_showCompassStrip)
            {
                HideAllCompassPoiMarkers();
            }

            RenderContractTracker();
            RenderControlsHelpVisibility();
            ApplyHudScale();
            RenderCrosshairFeedback();
        }

        private void ApplyHudScale()
        {
            var scale = new StyleScale(new Scale(new Vector3(_hudScale, _hudScale, 1f)));
            // CR-07: Scale the top-left flex column as one unit so raid-timer, squad-status,
            // and contract-tracker never overlap at 115% HUD scale with 3-4 squad members.
            if (_topLeftCol != null)
            {
                ApplyCornerScale(_topLeftCol, scale, 0f, 0f);
            }
            else
            {
                ApplyCornerScale(_raidTimerCard, scale, 0f, 0f);
                ApplyCornerScale(_contractTrackerCard, scale, 0f, 0f);
                ApplyCornerScale(_squadStatusCard, scale, 0f, 0f);
            }
            ApplyCornerScale(_fpsCounterLabel, scale, 0f, 0f);
            ApplyCornerScale(_statusClusterCard, scale, 100f, 0f);
            ApplyCornerScale(_controlsHelpPanel, scale, 100f, 0f);
            ApplyCornerScale(_topCenterStack, scale, 50f, 0f);
            ApplyCornerScale(_vitalsCard, scale, 0f, 100f);
            ApplyCornerScale(_weaponCard, scale, 100f, 100f);
        }

        private static void ApplyCornerScale(VisualElement element, StyleScale scale, float originXPercent, float originYPercent)
        {
            if (element == null)
            {
                return;
            }

            element.style.transformOrigin = new StyleTransformOrigin(new TransformOrigin(
                new Length(originXPercent, LengthUnit.Percent),
                new Length(originYPercent, LengthUnit.Percent)));
            element.style.scale = scale;
        }

        public void SetCrosshairSuppressed(bool suppressed)
        {
            if (_crosshairSuppressed == suppressed)
            {
                return;
            }

            _crosshairSuppressed = suppressed;
            RenderCrosshairFeedback();
        }

        /// <summary>
        /// Smoothly fades and hides the hipfire crosshair reticle during ADS while keeping hitmarkers active.
        /// </summary>
        public void SetAdsCrosshairBlend(float adsBlend01)
        {
            float clamped = Mathf.Clamp01(adsBlend01);
            if (Mathf.Abs(clamped - _adsCrosshairBlend01) < 0.005f)
            {
                return;
            }

            _adsCrosshairBlend01 = clamped;
            if (!_hasExplicitScopeZoom && _combatState != null)
            {
                ApplyDerivedScopeZoomState(_adsCrosshairBlend01);
            }
            else if (clamped < 0.45f)
            {
                _scopeZoomActive = false;
                _scopeZoomText = string.Empty;
            }

            if (Root != null && Root.panel != null)
            {
                RenderCrosshairFeedback();
            }
        }

        public void SetScopeZoomState(WeaponStatsSnapshot firearmStats, float adsBlend01)
        {
            _hasExplicitScopeZoom = true;
            EvaluateScopeZoomState(firearmStats, adsBlend01, out bool shouldShow, out string nextText);

            if (_scopeZoomActive == shouldShow && string.Equals(_scopeZoomText, nextText, StringComparison.Ordinal))
            {
                return;
            }

            _scopeZoomActive = shouldShow;
            _scopeZoomText = nextText;
            if (Root != null && Root.panel != null)
            {
                RenderCrosshairFeedback();
            }
        }

        public void SetLocalLifeState(
            PlayerLifeState lifeState,
            float bleedoutRemainingSeconds,
            float bleedoutMaxSeconds,
            float reviveProgress01)
        {
            _localLifeState = lifeState;
            _localBleedoutSeconds = Math.Max(0f, bleedoutRemainingSeconds);
            _localBleedoutMaxSeconds = Math.Max(1f, bleedoutMaxSeconds);
            _localReviveProgress01 = Mathf.Clamp01(reviveProgress01);
            RequestRender();
        }

        public void SetReviveTargetPrompt(bool visible, string teammateName, float reviveProgress01)
        {
            _revivePromptVisible = visible;
            _reviveTargetName = teammateName ?? string.Empty;
            _reviveTargetProgress01 = Mathf.Clamp01(reviveProgress01);
            RequestRender();
        }

        public void SetSquadStatusList(IReadOnlyList<CoopPlayerPoseNetData> squadPoses, ulong localClientId)
        {
            SetSquadStatusListInternal(squadPoses, localClientId, hasLocalPos: false, localPlayerPos: Vector3.zero);
        }

        public void SetSquadStatusList(IReadOnlyList<CoopPlayerPoseNetData> squadPoses, ulong localClientId, Vector3 localPlayerPos)
        {
            SetSquadStatusListInternal(squadPoses, localClientId, hasLocalPos: true, localPlayerPos: localPlayerPos);
        }

        private void SetSquadStatusListInternal(
            IReadOnlyList<CoopPlayerPoseNetData> squadPoses,
            ulong localClientId,
            bool hasLocalPos,
            Vector3 localPlayerPos)
        {
            bool changed = _squadLocalClientId != localClientId ||
                           _hasSquadLocalPlayerPos != hasLocalPos ||
                           (hasLocalPos && (_squadLocalPlayerPos - localPlayerPos).sqrMagnitude >= 0.25f);

            int incomingCount = 0;
            if (squadPoses != null)
            {
                for (int i = 0; i < squadPoses.Count && incomingCount < 4; i++)
                {
                    if (!squadPoses[i].Occupied)
                    {
                        continue;
                    }

                    if (!changed && incomingCount < _squadStatuses.Count)
                    {
                        CoopPlayerPoseNetData prev = _squadStatuses[incomingCount];
                        CoopPlayerPoseNetData next = squadPoses[i];
                        if (!prev.Equals(next))
                        {
                            changed = true;
                        }
                    }

                    incomingCount++;
                }
            }

            if (incomingCount != _squadStatuses.Count)
            {
                changed = true;
            }

            if (!changed)
            {
                return;
            }

            _squadStatuses.Clear();
            _squadLocalClientId = localClientId;
            _hasSquadLocalPlayerPos = hasLocalPos;
            _squadLocalPlayerPos = localPlayerPos;
            if (squadPoses != null)
            {
                for (int i = 0; i < squadPoses.Count && _squadStatuses.Count < 4; i++)
                {
                    if (squadPoses[i].Occupied)
                    {
                        _squadStatuses.Add(squadPoses[i]);
                    }
                }
            }

            if (Root != null && Root.panel != null && _visible)
            {
                RenderSquadStatusPooled();
            }
            else
            {
                RequestRender();
            }
        }

        public void SetCompassTeammateMarkers(
            IReadOnlyList<CoopPlayerPoseNetData> poses,
            ulong localClientId,
            Vector3 localPlayerPos,
            float cameraYawDegrees)
        {
            float wrappedYaw = NormalizeAngle360(cameraYawDegrees);
            bool changed = Mathf.Abs(Mathf.DeltaAngle(_compassTeammateYawDeg, wrappedYaw)) >= 0.2f ||
                           (_compassLocalPlayerPos - localPlayerPos).sqrMagnitude >= 0.25f;

            _compassTeammateData.Clear();
            if (poses != null)
            {
                int slotIdx = 0;
                for (int i = 0; i < poses.Count && _compassTeammateData.Count < 3; i++)
                {
                    CoopPlayerPoseNetData member = poses[i];
                    if (!member.Occupied)
                    {
                        slotIdx++;
                        continue;
                    }

                    var life = (PlayerLifeState)member.LifeState;
                    if (member.IsDead && life == PlayerLifeState.Alive)
                    {
                        life = PlayerLifeState.Dead;
                    }

                    if (member.ClientId != localClientId &&
                        life != PlayerLifeState.Dead &&
                        life != PlayerLifeState.Extracted)
                    {
                        _compassTeammateData.Add(new CompassTeammateEntry
                        {
                            SlotIndex = slotIdx,
                            DisplayName = member.DisplayName ?? string.Empty,
                            Position = member.Position,
                            IsDowned = life == PlayerLifeState.Downed
                        });
                    }

                    slotIdx++;
                }
            }

            _compassLocalPlayerPos = localPlayerPos;
            _compassTeammateYawDeg = wrappedYaw;
            _compassTeammatesDirty = true;

            if (_compassStripCard != null && _showCompassStrip && _visible)
            {
                if (changed || _compassTeammateData.Count > 0 || _renderedCompassTeammateMarkerCount > 0)
                {
                    UpdateCompassTeammateMarkers();
                }
            }
            else if (!_showCompassStrip)
            {
                HideAllCompassTeammateMarkers();
            }
        }

        public void SetSpectatorStatus(
            bool isSpectating,
            bool isHost,
            bool hostAbortArmed,
            string observedDisplayName,
            int observedHp,
            int observedMaxHp,
            PlayerLifeState observedLifeState,
            string observedWeaponDisplayName,
            WeaponAttachmentFlags observedAttachments,
            bool showSummaryButton = false)
        {
            _isSpectating = isSpectating;
            _spectatorIsHost = isHost;
            _spectatorHostAbortArmed = hostAbortArmed;
            _spectatorShowSummaryButtonVisible = showSummaryButton;
            _spectatorTargetNameText = observedDisplayName ?? string.Empty;
            _spectatorTargetHp = Math.Max(0, observedHp);
            _spectatorTargetMaxHp = Math.Max(1, observedMaxHp);
            _spectatorTargetLifeState = observedLifeState;
            _spectatorTargetWeaponName = observedWeaponDisplayName ?? string.Empty;
            _spectatorTargetAttachments = observedAttachments;
            RequestRender();
        }

        private int _batchDepth;
        private bool _batchDirty;

        public void BeginBatchUpdate()
        {
            _batchDepth++;
        }

        public void EndBatchUpdate()
        {
            if (_batchDepth > 0)
            {
                _batchDepth--;
            }

            if (_batchDepth == 0 && _batchDirty)
            {
                _batchDirty = false;
                Render();
            }
        }

        private void RequestRender()
        {
            if (_batchDepth > 0)
            {
                _batchDirty = true;
                return;
            }

            Render();
        }

        public void ApplyCombatState(PlayerCombatState combatState, int antidoteCount, double raidTimeSeconds, bool timerCritical = false)
        {
            _combatState = combatState;
            _antidoteCount = Math.Max(0, antidoteCount);
            _timerDisplaySeconds = Math.Max(0.0, raidTimeSeconds);
            _timerIsCritical = timerCritical;
            RequestRender();
        }

        public void SetInfectionBanner(bool isInfected, double remainingSeconds, int availableAntidotes, bool isCritical = false)
        {
            _isInfected = isInfected;
            _isInfectionCritical = isCritical;
            _infectionRemainingSeconds = Math.Max(0.0, remainingSeconds);
            _antidoteCount = Math.Max(0, availableAntidotes);
            RequestRender();
        }

        public void SetExtractionBanner(bool isExtracting, string title, bool isLoud, float progress01, double remainingSeconds)
        {
            _isExtracting = isExtracting;
            _extractionTitle = title ?? string.Empty;
            _extractionIsLoud = isLoud;
            _extractionProgress01 = Mathf.Clamp01(progress01);
            _extractionRemainingSeconds = Math.Max(0.0, remainingSeconds);
            RequestRender();
        }

        public void SetInteractionPrompt(string promptText)
        {
            _interactionPrompt = promptText ?? string.Empty;
            RequestRender();
        }

        public void SetAtmosphereStatus(bool isNight, bool flashlightOn, float batteryPercent)
        {
            _isNightMode = isNight;
            _isFlashlightOn = flashlightOn;
            _flashlightBatteryPct = Mathf.Clamp(batteryPercent, 0f, 100f);
            RequestRender();
        }

        public void SetSurvivalStatus(
            float hungerPercent,
            SurvivalNeedLevel hungerLevel,
            float thirstPercent,
            SurvivalNeedLevel thirstLevel,
            int bleedStacks,
            float carryWeightKg,
            EncumbranceLevel weightLevel,
            bool isUsingItem = false,
            string usingItemTitle = "",
            float useProgress01 = 0f,
            float useRemainingSeconds = 0f)
        {
            _hungerPercent = Mathf.Clamp(hungerPercent, 0f, 100f);
            _hungerLevel = hungerLevel;
            _thirstPercent = Mathf.Clamp(thirstPercent, 0f, 100f);
            _thirstLevel = thirstLevel;
            _bleedStacks = Math.Max(0, bleedStacks);
            _carryWeightKg = Math.Max(0f, carryWeightKg);
            _weightLevel = weightLevel;
            _isUsingItem = isUsingItem;
            _usingItemTitle = usingItemTitle ?? string.Empty;
            _useProgress01 = Mathf.Clamp01(useProgress01);
            _useRemainingSeconds = Math.Max(0f, useRemainingSeconds);
            RequestRender();
        }

        public void ResetState()
        {
            _visible = true;
            _adsCrosshairBlend01 = 0f;
            _scopeZoomActive = false;
            _scopeZoomText = string.Empty;
            _hasExplicitScopeZoom = false;
            _hasRenderedWeaponModBadges = false;
            _hasRenderedSpectatorModBadges = false;
            _combatState = new PlayerCombatState(CombatAndNoiseConfig.Default());
            _antidoteCount = 1;
            _bandageCount = 0;
            _medkitCount = 0;
            _hasExplicitQuickslotCounts = false;
            _lastRenderedBandageCount = -1;
            _lastRenderedMedkitCount = -1;
            _lastRenderedAntidoteCount = -1;
            _lastRenderedBatteryPctInt = -1;
            _lastWeaponIconId = string.Empty;
            _timerDisplaySeconds = 0.0;
            _timerIsCritical = false;
            _isInfected = false;
            _isInfectionCritical = false;
            _infectionRemainingSeconds = 0.0;
            _isExtracting = false;
            _extractionTitle = string.Empty;
            _extractionIsLoud = false;
            _extractionProgress01 = 0f;
            _extractionRemainingSeconds = 0.0;
            _interactionPrompt = string.Empty;
            _meleeTargetInRange = false;
            _hitmarkerRemainingSeconds = 0f;
            _hitmarkerIsKill = false;
            ClearDirectionalDamageIndicators();
            SetBreathHoldState(false, 1f, false, false);
            _hungerPercent = 100f;
            _hungerLevel = SurvivalNeedLevel.Normal;
            _thirstPercent = 100f;
            _thirstLevel = SurvivalNeedLevel.Normal;
            _bleedStacks = 0;
            _carryWeightKg = 8.4f;
            _weightLevel = EncumbranceLevel.Light;
            _isUsingItem = false;
            _usingItemTitle = string.Empty;
            _useProgress01 = 0f;
            _useRemainingSeconds = 0f;
            _compassVisualsDirty = true;
            _compassPoiMarkersDirty = true;
            _lastRenderedHeadingDegInt = -1;
            _contractTrackerEntries.Clear();
            _compassPoiMarkerData.Clear();
            _visibleCompassPoiLabels.Clear();
            _renderedContractTrackerRowCount = 0;
            _renderedCompassPoiMarkerCount = 0;
            RenderContractTracker();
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

            _rootContainer = Root.Q("raid-hud-root");
            _topLeftCol = Root.Q("top-left-col");
            _fpsCounterLabel = Root.Q<Label>("hud-fps-counter");
            _raidTimerCard = Root.Q("raid-timer-card");
            _raidSectorLabel = Root.Q<Label>("raid-sector-label");
            _contractTrackerCard = Root.Q("contract-tracker-card");
            _contractTrackerList = Root.Q("contract-tracker-list");

            _compassStripCard = Root.Q("compass-strip-card");
            _compassViewport = Root.Q("compass-viewport");
            _compassTape = Root.Q("compass-tape");
            _compassHeadingValue = Root.Q<Label>("compass-heading-value");
            _compassExfilQuiet = Root.Q<Label>("compass-exfil-quiet");
            _compassExfilLoud = Root.Q<Label>("compass-exfil-loud");
            for (int i = 0; i < _compassPoiMarkers.Length; i++)
            {
                _compassPoiMarkers[i] = Root.Q<Label>(string.Format(CultureInfo.InvariantCulture, "compass-poi-marker-{0}", i));
                _lastCompassPoiVisible[i] = false;
            }
            BuildCompassTeammateMarkerPool();
            BuildCompassTape();

            _statusClusterCard = Root.Q("status-cluster-card");
            _controlsHelpPanel = Root.Q("controls-help-panel");
            _timeOfDayPill = Root.Q<Label>("time-of-day-pill");
            _flashlightDot = Root.Q("flashlight-dot");
            _flashlightStatusValue = Root.Q<Label>("flashlight-status-value");
            _flashlightBatteryBarFill = Root.Q("flashlight-battery-bar-fill");
            _flashlightBatteryValue = Root.Q<Label>("flashlight-battery-value");
            _controlsHelpChip = Root.Q<Button>("controls-help-chip");
            if (_controlsHelpChip != null)
            {
                _controlsHelpChip.clicked += HandleControlsHelpChipClicked;
            }

            _quickslotBandageCard = Root.Q("quickslot-bandage-card");
            _quickslotBandageIcon = Root.Q("quickslot-bandage-icon");
            _quickslotBandageCountLabel = Root.Q<Label>("quickslot-bandage-count");
            _quickslotMedkitCard = Root.Q("quickslot-medkit-card");
            _quickslotMedkitIcon = Root.Q("quickslot-medkit-icon");
            _quickslotMedkitCountLabel = Root.Q<Label>("quickslot-medkit-count");
            _quickslotAntidoteCard = Root.Q("quickslot-antidote-card");
            _quickslotAntidoteIcon = Root.Q("quickslot-antidote-icon");
            _quickslotAntidoteCountLabel = Root.Q<Label>("quickslot-antidote-count");
            AssignQuickslotIcon(_quickslotBandageIcon, "med_bandage", ItemCategory.Medical);
            AssignQuickslotIcon(_quickslotMedkitIcon, "loot_med_kit", ItemCategory.Medical);
            AssignQuickslotIcon(_quickslotAntidoteIcon, "med_antidote", ItemCategory.Antidote);

            _topCenterStack = Root.Q("top-center-stack");
            _vitalsCard = Root.Q("vitals-card");
            _weaponCard = Root.Q("weapon-card");
            _lowHpBloodOverlay = Root.Q("low-hp-blood-overlay");
            if (_lowHpBloodOverlay != null)
            {
                if (_lowHpBloodTexture == null)
                {
                    _lowHpBloodTexture = Resources.Load<Texture2D>("Art/UI/T_UI_LowHpBloodOverlay");
                }

                if (_lowHpBloodTexture != null)
                {
                    _lowHpBloodOverlay.style.backgroundImage = new StyleBackground(_lowHpBloodTexture);
                }
            }

            _raidTimerValue = Root.Q<Label>("raid-timer-value");
            _infectionAlertCard = Root.Q("infection-alert-card");
            _infectionAlertTitle = Root.Q<Label>("infection-alert-title");
            _infectionCountdownValue = Root.Q<Label>("infection-countdown-value");
            _infectionHintValue = Root.Q<Label>("infection-hint-value");
            _useAntidoteButton = Root.Q<Button>("use-antidote-button");
            if (_useAntidoteButton != null)
            {
                _useAntidoteButton.clicked += HandleUseAntidoteClicked;
            }

            _extractionCard = Root.Q("extraction-card");
            _extractionTitleValue = Root.Q<Label>("extraction-title-value");
            _extractionBarFill = Root.Q("extraction-bar-fill");
            _extractionCountdownValue = Root.Q<Label>("extraction-countdown-value");
            _itemUseCard = Root.Q("item-use-card");
            _itemUseTitle = Root.Q<Label>("item-use-title");
            _itemUseBarFill = Root.Q("item-use-bar-fill");
            _itemUseCountdown = Root.Q<Label>("item-use-countdown");
            _interactionPromptValue = Root.Q<Label>("interaction-prompt-value");

            _vitalsAlertsRow = Root.Q("vitals-alerts-row");
            _bleedingAlertBadge = Root.Q("bleeding-alert-badge");
            _bleedingAlertText = Root.Q<Label>("bleeding-alert-text");
            _infectionVitalBadge = Root.Q("infection-vital-badge");
            _overweightAlertBadge = Root.Q("overweight-alert-badge");
            _overweightAlertText = Root.Q<Label>("overweight-alert-text");
            _hpValue = Root.Q<Label>("hp-value");
            _hpBarFill = Root.Q("hp-bar-fill");
            _hpBarCapLock = Root.Q("hp-bar-cap-lock");
            _moveStaminaValue = Root.Q<Label>("move-stamina-value");
            _moveStaminaBarFill = Root.Q("move-stamina-bar-fill");
            _moveStaminaBarCapLock = Root.Q("move-stamina-bar-cap-lock");
            _combatStaminaValue = Root.Q<Label>("combat-stamina-value");
            _combatStaminaBarFill = Root.Q("combat-stamina-bar-fill");
            _combatStaminaBarCapLock = Root.Q("combat-stamina-bar-cap-lock");
            _hungerValue = Root.Q<Label>("hunger-value");
            _hungerBarFill = Root.Q("hunger-bar-fill");
            _thirstValue = Root.Q<Label>("thirst-value");
            _thirstBarFill = Root.Q("thirst-bar-fill");
            _noiseValue = Root.Q<Label>("noise-value");
            _noiseBarFill = Root.Q("noise-bar-fill");
            _weightStatusValue = Root.Q<Label>("weight-status-value");

            _weaponIcon = Root.Q("weapon-icon");
            _weaponNameValue = Root.Q<Label>("weapon-name-value");
            _weaponCaliberPill = Root.Q<Label>("weapon-caliber-pill");
            _weaponFireModeBadge = Root.Q<Label>("weapon-firemode-badge");
            _weaponModBadgesRow = Root.Q("weapon-mod-badges-row");
            _hasRenderedWeaponModBadges = false;
            _ammoValue = Root.Q<Label>("ammo-value");
            _weaponNoiseProfileValue = Root.Q<Label>("weapon-noise-profile-value");
            _weaponSlotHint = Root.Q<Label>("weapon-slot-hint");
            _lastWeaponIconId = string.Empty;

            _crosshairReticle = Root.Q("crosshair-reticle");
            _hitmarkerRing = Root.Q("hitmarker-ring");
            _meleeRangeBadge = Root.Q<Label>("melee-range-badge");
            _scopeZoomIndicator = Root.Q<Label>("scope-zoom-indicator");
            for (int i = 0; i < _damageIndicatorSlots.Length; i++)
            {
                _damageIndicatorSlots[i] = Root.Q(string.Format(CultureInfo.InvariantCulture, "damage-indicator-{0}", i));
                ApplyDamageIndicatorVisual(i, force: true);
            }
            _breathHoldContainer = Root.Q("breath-hold-container");
            _breathHoldLabel = Root.Q<Label>("breath-hold-label");
            _breathHoldBarFill = Root.Q("breath-hold-bar-fill");
            _breathHoldLabelState = -1;
            _lastRenderedBreathRatio01 = -1f;
            RenderBreathHoldVisual(force: true);
            _downedAlertCard = Root.Q("downed-alert-card");
            _downedAlertTitle = Root.Q<Label>("downed-alert-title");
            _downedCountdownValue = Root.Q<Label>("downed-countdown-value");
            _downedBleedoutBarFill = Root.Q("downed-bleedout-bar-fill");
            _downedHintValue = Root.Q<Label>("downed-hint-value");
            _reviveProgressCard = Root.Q("revive-progress-card");
            _reviveTargetLabel = Root.Q<Label>("revive-target-label");
            _reviveBarFill = Root.Q("revive-bar-fill");
            _revivePctValue = Root.Q<Label>("revive-pct-value");
            _squadStatusCard = Root.Q("squad-status-card");
            _squadStatusList = Root.Q("squad-status-list");
            _squadRowPoolInitialized = false;
            for (int i = 0; i < _squadRowPool.Length; i++)
            {
                _squadRowPool[i] = null;
            }
            EnsureSquadRowPool();
            _spectatorCard = Root.Q("spectator-card");
            _spectatorLifeStatePill = Root.Q<Label>("spectator-lifestate-pill");
            _spectatorTargetName = Root.Q<Label>("spectator-target-name");
            _spectatorHpValue = Root.Q<Label>("spectator-hp-value");
            _spectatorHpBarFill = Root.Q("spectator-hp-bar-fill");
            _spectatorWeaponValue = Root.Q<Label>("spectator-weapon-value");
            _spectatorModsRow = Root.Q("spectator-mods-row");
            _hasRenderedSpectatorModBadges = false;
            _spectatorShowSummaryButton = Root.Q<Button>("spectator-show-summary-button");
            if (_spectatorShowSummaryButton != null)
            {
                _spectatorShowSummaryButton.clicked += HandleSpectatorShowSummaryClicked;
            }

            _spectatorClientLeaveButton = Root.Q<Button>("spectator-client-leave-button");
            if (_spectatorClientLeaveButton != null)
            {
                _spectatorClientLeaveButton.clicked += HandleSpectatorClientLeaveClicked;
            }

            _spectatorHostPanel = Root.Q("spectator-host-panel");
            _spectatorHostWaitNote = Root.Q<Label>("spectator-host-wait-note");
            _spectatorHostAbortWarning = Root.Q<Label>("spectator-host-abort-warning");
            _spectatorHostAbortButton = Root.Q<Button>("spectator-host-abort-button");
            if (_spectatorHostAbortButton != null)
            {
                _spectatorHostAbortButton.clicked += HandleSpectatorHostAbortClicked;
            }

            _spectatorCycleRow = Root.Q("spectator-cycle-row");
            _spectatorTargetIndexLabel = Root.Q<Label>("spectator-target-index");
            _spectatorPrevButton = Root.Q<Button>("spectator-prev-button");
            if (_spectatorPrevButton != null)
            {
                _spectatorPrevButton.clicked += HandleSpectatorPrevClicked;
            }

            _spectatorNextButton = Root.Q<Button>("spectator-next-button");
            if (_spectatorNextButton != null)
            {
                _spectatorNextButton.clicked += HandleSpectatorNextClicked;
            }

            _lastRenderedBandageCount = -1;
            _lastRenderedMedkitCount = -1;
            _lastRenderedAntidoteCount = -1;
            _lastRenderedBatteryPctInt = -1;
            _lastRenderedHeadingDegInt = -1;
            _lastRenderedYaw = -999f;
            _compassVisualsDirty = true;
            _compassPoiMarkersDirty = true;

            RenderContractTracker();
            Render();
        }

        private void UnbindButtons()
        {
            if (_controlsHelpChip != null)
            {
                _controlsHelpChip.clicked -= HandleControlsHelpChipClicked;
            }
            if (_useAntidoteButton != null)
            {
                _useAntidoteButton.clicked -= HandleUseAntidoteClicked;
            }
            if (_spectatorShowSummaryButton != null)
            {
                _spectatorShowSummaryButton.clicked -= HandleSpectatorShowSummaryClicked;
            }
            if (_spectatorClientLeaveButton != null)
            {
                _spectatorClientLeaveButton.clicked -= HandleSpectatorClientLeaveClicked;
            }
            if (_spectatorHostAbortButton != null)
            {
                _spectatorHostAbortButton.clicked -= HandleSpectatorHostAbortClicked;
            }
            if (_spectatorPrevButton != null)
            {
                _spectatorPrevButton.clicked -= HandleSpectatorPrevClicked;
            }
            if (_spectatorNextButton != null)
            {
                _spectatorNextButton.clicked -= HandleSpectatorNextClicked;
            }
        }

        private void BuildCompassTape()
        {
            if (_compassTape == null)
            {
                return;
            }

            _compassTape.Clear();
            EnsureDegreeLabels();

            for (int deg = (int)CompassTapeMinDegree; deg <= (int)CompassTapeMaxDegree; deg += 15)
            {
                float xPx = (deg - CompassTapeMinDegree) * CompassPxPerDegree;
                int norm = ((deg % 360) + 360) % 360;
                bool isMajor = (norm % 45) == 0;

                var tick = new VisualElement();
                tick.AddToClassList("compass-tick");
                if (isMajor)
                {
                    tick.AddToClassList("compass-tick-major");
                }
                tick.pickingMode = PickingMode.Ignore;
                tick.style.left = xPx;
                _compassTape.Add(tick);

                if (isMajor)
                {
                    string cardinal = norm switch
                    {
                        0 => "N",
                        45 => "NO",
                        90 => "O",
                        135 => "SO",
                        180 => "S",
                        225 => "SW",
                        270 => "W",
                        315 => "NW",
                        _ => string.Empty
                    };

                    var label = new Label(cardinal);
                    label.AddToClassList("compass-cardinal");
                    if (norm == 0)
                    {
                        label.AddToClassList("compass-cardinal-north");
                    }
                    else if ((norm % 90) == 0)
                    {
                        label.AddToClassList("compass-cardinal-main");
                    }

                    label.pickingMode = PickingMode.Ignore;
                    label.style.left = xPx;
                    _compassTape.Add(label);
                }
            }
        }

        private void EnsureDegreeLabels()
        {
            if (_degreeLabels != null)
            {
                return;
            }

            var labels = new string[360];
            for (int i = 0; i < 360; i++)
            {
                labels[i] = string.Format(CultureInfo.InvariantCulture, "{0:000}°", i);
            }

            _degreeLabels = labels;
        }

        private void ApplyCompassVisuals()
        {
            if (_compassTape == null)
            {
                return;
            }

            bool yawUnchanged = !_compassVisualsDirty && !_compassPoiMarkersDirty && Mathf.Abs(Mathf.DeltaAngle(_lastRenderedYaw, _compassYawDeg)) < 0.15f;
            bool quietUnchanged = SameOptionalAngle(_lastRenderedQuietAngle, _quietExfilAngleDeg);
            bool loudUnchanged = SameOptionalAngle(_lastRenderedLoudAngle, _loudExfilAngleDeg);
            if (yawUnchanged && quietUnchanged && loudUnchanged)
            {
                return;
            }

            _compassVisualsDirty = false;
            _compassPoiMarkersDirty = false;
            _lastRenderedYaw = _compassYawDeg;
            _lastRenderedQuietAngle = _quietExfilAngleDeg;
            _lastRenderedLoudAngle = _loudExfilAngleDeg;

            float tapeLeft = CompassHalfViewportPx - ((_compassYawDeg - CompassTapeMinDegree) * CompassPxPerDegree);
            _compassTape.style.left = tapeLeft;

            int degInt = Mathf.RoundToInt(_compassYawDeg) % 360;
            if (degInt < 0) degInt += 360;
            if (degInt != _lastRenderedHeadingDegInt && _compassHeadingValue != null)
            {
                _lastRenderedHeadingDegInt = degInt;
                EnsureDegreeLabels();
                _compassHeadingValue.text = _degreeLabels[degInt];
            }

            UpdateCompassExfilMarker(_compassExfilQuiet, _quietExfilAngleDeg, ref _lastQuietExfilVisible);
            UpdateCompassExfilMarker(_compassExfilLoud, _loudExfilAngleDeg, ref _lastLoudExfilVisible);
            UpdateCompassPoiMarkers();
            if (_compassTeammatesDirty || _compassTeammateData.Count > 0)
            {
                _compassTeammateYawDeg = _compassYawDeg;
                UpdateCompassTeammateMarkers();
            }
        }

        private void UpdateCompassPoiMarkers()
        {
            _visibleCompassPoiLabels.Clear();
            int visibleCount = 0;

            for (int i = 0; i < _compassPoiMarkers.Length; i++)
            {
                Label marker = _compassPoiMarkers[i];
                if (marker == null)
                {
                    continue;
                }

                if (i >= _compassPoiMarkerData.Count)
                {
                    if (_lastCompassPoiVisible[i])
                    {
                        _lastCompassPoiVisible[i] = false;
                        SetVisible(marker, false);
                    }
                    continue;
                }

                HudCompassPoiMarker data = _compassPoiMarkerData[i];
                string shortLabel = string.IsNullOrWhiteSpace(data.ShortLabel)
                    ? string.Empty
                    : data.ShortLabel.Trim().ToUpperInvariant();
                if (shortLabel.Length > 16)
                {
                    shortLabel = shortLabel.Substring(0, 15) + "…";
                }

                string text;
                if (string.IsNullOrEmpty(shortLabel))
                {
                    text = "◆";
                }
                else if (data.DistanceMeters <= 160f)
                {
                    text = string.Format(
                        CultureInfo.InvariantCulture,
                        "◆ {0} {1}m",
                        shortLabel,
                        Mathf.RoundToInt(Mathf.Max(0f, data.DistanceMeters)));
                }
                else
                {
                    text = "◆ " + shortLabel;
                }

                if (!string.Equals(marker.text, text, StringComparison.Ordinal))
                {
                    marker.text = text;
                }

                if (!_lastCompassPoiVisible[i])
                {
                    _lastCompassPoiVisible[i] = true;
                    SetVisible(marker, true);
                }

                float delta = Mathf.DeltaAngle(_compassYawDeg, data.BearingDegrees);
                float estWidth = Mathf.Clamp((text.Length * 5.6f) + 10f, 24f, 128f);
                float rawCenter = CompassHalfViewportPx + (delta * CompassPxPerDegree);
                float left = Mathf.Clamp(rawCenter - (estWidth * 0.5f), 2f, CompassViewportWidthPx - estWidth - 2f);
                marker.style.left = left;

                _visibleCompassPoiLabels.Add(text);
                visibleCount++;
            }

            _renderedCompassPoiMarkerCount = visibleCount;
        }

        private void BuildCompassTeammateMarkerPool()
        {
            for (int i = 0; i < _compassTeammateMarkers.Length; i++)
            {
                _compassTeammateMarkers[i] = null;
                _lastCompassTeammateVisible[i] = false;
                _lastCompassTeammateText[i] = string.Empty;
                _lastCompassTeammateSlotIdx[i] = -1;
            }

            if (_compassViewport == null)
            {
                return;
            }

            for (int i = 0; i < _compassTeammateMarkers.Length; i++)
            {
                var marker = new Label(string.Empty);
                marker.name = string.Format(CultureInfo.InvariantCulture, "compass-teammate-marker-{0}", i);
                marker.AddToClassList("compass-poi-marker");
                marker.AddToClassList("hidden");
                marker.pickingMode = PickingMode.Ignore;
                marker.style.top = 1;
                marker.style.fontSize = 9;
                marker.style.borderTopWidth = 1;
                marker.style.borderBottomWidth = 1;
                marker.style.borderLeftWidth = 1;
                marker.style.borderRightWidth = 1;
                _compassViewport.Add(marker);
                _compassTeammateMarkers[i] = marker;
            }

            _compassTeammatesDirty = true;
        }

        private void UpdateCompassTeammateMarkers()
        {
            int visibleCount = 0;
            for (int i = 0; i < _compassTeammateMarkers.Length; i++)
            {
                Label marker = _compassTeammateMarkers[i];
                if (marker == null)
                {
                    continue;
                }

                if (i >= _compassTeammateData.Count)
                {
                    if (_lastCompassTeammateVisible[i])
                    {
                        _lastCompassTeammateVisible[i] = false;
                        SetVisible(marker, false);
                    }
                    continue;
                }

                CompassTeammateEntry data = _compassTeammateData[i];
                if (_lastCompassTeammateSlotIdx[i] != data.SlotIndex)
                {
                    _lastCompassTeammateSlotIdx[i] = data.SlotIndex;
                    Color accent = CoopPlayerCallsignPalette.GetPresetForSlot(data.SlotIndex).PatchAccentColor;
                    marker.style.color = accent;
                    marker.style.borderTopColor = accent;
                    marker.style.borderBottomColor = accent;
                    marker.style.borderLeftColor = accent;
                    marker.style.borderRightColor = accent;
                }

                float dx = data.Position.x - _compassLocalPlayerPos.x;
                float dz = data.Position.z - _compassLocalPlayerPos.z;
                float distMeters = Mathf.Sqrt((dx * dx) + (dz * dz));
                float bearingDeg = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;

                string shortName = string.IsNullOrWhiteSpace(data.DisplayName) ? "TRUPP" : data.DisplayName.Trim();
                if (shortName.Length > 8)
                {
                    shortName = shortName.Substring(0, 7) + "…";
                }

                string prefix = data.IsDowned ? "✚" : "●";
                string text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1} {2}m",
                    prefix,
                    shortName.ToUpperInvariant(),
                    Mathf.RoundToInt(distMeters));
                if (!string.Equals(_lastCompassTeammateText[i], text, StringComparison.Ordinal))
                {
                    _lastCompassTeammateText[i] = text;
                    marker.text = text;
                }

                if (!_lastCompassTeammateVisible[i])
                {
                    _lastCompassTeammateVisible[i] = true;
                    SetVisible(marker, true);
                }

                float delta = Mathf.DeltaAngle(_compassTeammateYawDeg, bearingDeg);
                float estWidth = Mathf.Clamp((text.Length * 5.6f) + 10f, 34f, 118f);
                float rawCenter = CompassHalfViewportPx + (delta * CompassPxPerDegree);
                float left = Mathf.Clamp(rawCenter - (estWidth * 0.5f), 2f, CompassViewportWidthPx - estWidth - 2f);
                marker.style.left = left;
                visibleCount++;
            }

            _renderedCompassTeammateMarkerCount = visibleCount;
            _compassTeammatesDirty = false;
        }

        private void HideAllCompassTeammateMarkers()
        {
            _renderedCompassTeammateMarkerCount = 0;
            for (int i = 0; i < _compassTeammateMarkers.Length; i++)
            {
                if (_compassTeammateMarkers[i] != null && _lastCompassTeammateVisible[i])
                {
                    _lastCompassTeammateVisible[i] = false;
                    SetVisible(_compassTeammateMarkers[i], false);
                }
            }
        }

        private void HideAllCompassPoiMarkers()
        {
            _visibleCompassPoiLabels.Clear();
            _renderedCompassPoiMarkerCount = 0;
            for (int i = 0; i < _compassPoiMarkers.Length; i++)
            {
                if (_compassPoiMarkers[i] != null && _lastCompassPoiVisible[i])
                {
                    _lastCompassPoiVisible[i] = false;
                    SetVisible(_compassPoiMarkers[i], false);
                }
            }

            HideAllCompassTeammateMarkers();
        }

        private void RenderContractTracker()
        {
            if (_contractTrackerCard == null || _contractTrackerList == null)
            {
                _renderedContractTrackerRowCount = 0;
                return;
            }

            _contractTrackerList.Clear();
            if (!_showContractTracker || _contractTrackerEntries.Count == 0)
            {
                _renderedContractTrackerRowCount = 0;
                SetVisible(_contractTrackerCard, false);
                return;
            }

            int count = Math.Min(3, _contractTrackerEntries.Count);
            _renderedContractTrackerRowCount = count;
            SetVisible(_contractTrackerCard, true);

            for (int i = 0; i < count; i++)
            {
                RaidContractTrackerEntry entry = _contractTrackerEntries[i];
                var row = new VisualElement();
                row.AddToClassList("contract-tracker-row");
                if (i == count - 1) row.AddToClassList("contract-tracker-row-last");
                if (entry.IsCompleted) row.AddToClassList("contract-tracker-row-done");
                else if (entry.IsPendingExtract) row.AddToClassList("contract-tracker-row-exfil");
                row.pickingMode = PickingMode.Ignore;

                var copy = new VisualElement();
                copy.AddToClassList("contract-tracker-copy");
                copy.pickingMode = PickingMode.Ignore;

                var titleLbl = new Label(entry.TitleDe);
                titleLbl.AddToClassList("contract-tracker-title");
                titleLbl.pickingMode = PickingMode.Ignore;
                copy.Add(titleLbl);

                var objLbl = new Label(entry.ObjectiveTextDe);
                objLbl.AddToClassList("contract-tracker-obj");
                objLbl.pickingMode = PickingMode.Ignore;
                copy.Add(objLbl);

                string badgeText;
                string badgeClass = string.Empty;
                if (entry.IsCompleted)
                {
                    badgeText = "✓";
                    badgeClass = "contract-tracker-status-done";
                }
                else if (entry.IsPendingExtract)
                {
                    badgeText = "EXFIL!";
                    badgeClass = "contract-tracker-status-exfil";
                }
                else
                {
                    badgeText = string.Format(CultureInfo.InvariantCulture, "{0}/{1}", entry.CurrentCount, entry.RequiredCount);
                }

                var badgeLbl = new Label(badgeText);
                badgeLbl.AddToClassList("contract-tracker-status");
                if (!string.IsNullOrEmpty(badgeClass))
                {
                    badgeLbl.AddToClassList(badgeClass);
                }
                badgeLbl.pickingMode = PickingMode.Ignore;

                row.Add(copy);
                row.Add(badgeLbl);
                _contractTrackerList.Add(row);
            }
        }

        private bool IsTextInputFocused()
        {
            Focusable focused = Root != null && Root.focusController != null ? Root.focusController.focusedElement : null;
            if (focused is TextField || focused is TextInputBaseField<string>)
            {
                return true;
            }

            VisualElement ve = focused as VisualElement;
            while (ve != null)
            {
                if (ve is TextField || ve is TextInputBaseField<string>)
                {
                    return true;
                }

                ve = ve.parent;
            }

            return false;
        }

        private void UpdateCompassExfilMarker(Label marker, float angleDeg, ref bool lastVisible)
        {
            if (marker == null)
            {
                return;
            }

            bool shouldShow = !float.IsNaN(angleDeg);
            if (shouldShow != lastVisible)
            {
                lastVisible = shouldShow;
                SetVisible(marker, shouldShow);
            }

            if (!shouldShow)
            {
                return;
            }

            float delta = Mathf.DeltaAngle(_compassYawDeg, angleDeg);
            float markerCenter = Mathf.Clamp(
                CompassHalfViewportPx + (delta * CompassPxPerDegree),
                CompassMarkerEdgeMarginPx,
                CompassViewportWidthPx - CompassMarkerEdgeMarginPx);
            marker.style.left = markerCenter - CompassMarkerHalfWidthPx;
        }

        private static bool SameOptionalAngle(float a, float b)
        {
            bool aNan = float.IsNaN(a);
            bool bNan = float.IsNaN(b);
            if (aNan && bNan) return true;
            if (aNan != bNan) return false;
            return Mathf.Abs(Mathf.DeltaAngle(a, b)) < 0.2f;
        }

        private static float NormalizeAngle360(float deg)
        {
            float wrapped = deg % 360f;
            if (wrapped < 0f) wrapped += 360f;
            return wrapped;
        }

        private void AssignQuickslotIcon(VisualElement element, string itemId, ItemCategory category)
        {
            if (element == null)
            {
                return;
            }

            Texture2D tex = _iconLookup.Resolve(itemId, category);
            element.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
        }

        private void Render()
        {
            if (Root == null || Root.panel == null)
            {
                return;
            }

            SetVisible(_rootContainer, _visible);
            if (!_visible)
            {
                return;
            }

            if (_raidSectorLabel != null)
            {
                SetVisible(_raidSectorLabel, _hasSectorContext);
                if (_hasSectorContext)
                {
                    if (!string.IsNullOrEmpty(_sectorCode) && !string.IsNullOrEmpty(_sectorName))
                    {
                        _raidSectorLabel.text = $"{_sectorCode} · {_sectorName}";
                    }
                    else
                    {
                        _raidSectorLabel.text = !string.IsNullOrEmpty(_sectorCode) ? _sectorCode : _sectorName;
                    }
                }
            }

            bool isCriticalTimer = _timerIsCritical || (_timerDisplaySeconds > 0.0 && _timerDisplaySeconds < TimerCriticalThresholdSeconds);
            bool isWarningTimer = !isCriticalTimer && _timerDisplaySeconds > 0.0 && _timerDisplaySeconds < TimerWarningThresholdSeconds;

            if (_raidTimerValue != null)
            {
                _raidTimerValue.text = FormatClock(_timerDisplaySeconds);
                _raidTimerValue.RemoveFromClassList("hud-timer-warning");
                _raidTimerValue.RemoveFromClassList("hud-timer-critical");
                if (isCriticalTimer)
                {
                    _raidTimerValue.AddToClassList("hud-timer-critical");
                }
                else if (isWarningTimer)
                {
                    _raidTimerValue.AddToClassList("hud-timer-warning");
                }
            }

            if (_raidTimerCard != null)
            {
                _raidTimerCard.RemoveFromClassList("raid-timer-warning");
                _raidTimerCard.RemoveFromClassList("raid-timer-critical");
                if (isCriticalTimer)
                {
                    _raidTimerCard.AddToClassList("raid-timer-critical");
                }
                else if (isWarningTimer)
                {
                    _raidTimerCard.AddToClassList("raid-timer-warning");
                }
            }

            SetVisible(_compassStripCard, _showCompassStrip);
            if (_showCompassStrip)
            {
                ApplyCompassVisuals();
            }
            else
            {
                HideAllCompassPoiMarkers();
            }

            // R6-01: RenderContractTracker() is called on dirty changes (SetContractTrackerEntries/Visible/Toggle/OnUIReloaded),
            // never every frame inside Render(), preventing per-frame VisualElement churn.
            RenderStatusCluster();
            RenderControlsHelpVisibility();

            SetVisible(_infectionAlertCard, _isInfected);
            if (_isInfected)
            {
                if (_infectionAlertTitle != null)
                {
                    _infectionAlertTitle.text = _isInfectionCritical
                        ? "KRITISCH · ZOMBIFIZIERUNG STEHT BEVOR"
                        : "INFIZIERT · ZOMBIFIZIERUNG IN";
                }

                if (_infectionCountdownValue != null)
                {
                    _infectionCountdownValue.text = FormatClock(_infectionRemainingSeconds);
                }

                if (_infectionHintValue != null)
                {
                    _infectionHintValue.text = _antidoteCount > 0
                        ? string.Format(CultureInfo.InvariantCulture, "[H] Gegenmittel injizieren ({0} bereit)", _antidoteCount)
                        : "Kein Gegenmittel! Finde eines oder extrahiere sofort!";
                }

                if (_useAntidoteButton != null)
                {
                    _useAntidoteButton.SetEnabled(_antidoteCount > 0);
                    _useAntidoteButton.text = _antidoteCount > 0
                        ? "[H] GEGENMITTEL NUTZEN"
                        : "KEIN GEGENMITTEL";
                }
            }

            SetVisible(_extractionCard, _isExtracting);
            if (_isExtracting)
            {
                if (_extractionCard != null)
                {
                    _extractionCard.RemoveFromClassList("extraction-card-loud");
                    if (_extractionIsLoud)
                    {
                        _extractionCard.AddToClassList("extraction-card-loud");
                    }
                }

                if (_extractionTitleValue != null)
                {
                    _extractionTitleValue.text = _extractionTitle;
                }

                if (_extractionBarFill != null)
                {
                    _extractionBarFill.style.width = new Length(_extractionProgress01 * 100f, LengthUnit.Percent);
                }

                if (_extractionCountdownValue != null)
                {
                    _extractionCountdownValue.text = FormatExtractionCountdown(_extractionRemainingSeconds);
                }
            }

            SetVisible(_itemUseCard, _isUsingItem);
            if (_isUsingItem)
            {
                if (_itemUseTitle != null)
                {
                    _itemUseTitle.text = string.IsNullOrWhiteSpace(_usingItemTitle)
                        ? "ANWENDUNG LÄUFT"
                        : _usingItemTitle.ToUpperInvariant();
                }

                if (_itemUseBarFill != null)
                {
                    _itemUseBarFill.style.width = new Length(_useProgress01 * 100f, LengthUnit.Percent);
                }

                if (_itemUseCountdown != null)
                {
                    _itemUseCountdown.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", _useRemainingSeconds);
                }
            }

            bool showBleed = _bleedStacks > 0;
            bool showWeight = _weightLevel == EncumbranceLevel.Heavy || _weightLevel == EncumbranceLevel.Overweight;
            SetVisible(_vitalsAlertsRow, showBleed || _isInfected || showWeight);

            SetVisible(_bleedingAlertBadge, showBleed);
            if (showBleed && _bleedingAlertText != null)
            {
                _bleedingAlertText.text = _bleedStacks >= 2
                    ? "SCHWERE BLUTUNG · [B] VERBAND"
                    : "BLUTUNG · [B] VERBAND";
            }

            SetVisible(_infectionVitalBadge, _isInfected);

            SetVisible(_overweightAlertBadge, showWeight);
            if (_overweightAlertBadge != null && showWeight)
            {
                _overweightAlertBadge.RemoveFromClassList("alert-badge-weight-crit");
                if (_weightLevel == EncumbranceLevel.Overweight)
                {
                    _overweightAlertBadge.AddToClassList("alert-badge-weight-crit");
                }
                if (_overweightAlertText != null)
                {
                    _overweightAlertText.text = _weightLevel == EncumbranceLevel.Overweight ? "ÜBERLADEN" : "SCHWER";
                }
            }

            RenderNeedBar(_hungerValue, _hungerBarFill, _hungerPercent, _hungerLevel);
            RenderNeedBar(_thirstValue, _thirstBarFill, _thirstPercent, _thirstLevel);

            if (_weightStatusValue != null)
            {
                string tier = _weightLevel switch
                {
                    EncumbranceLevel.Overweight => "ÜBERLADEN",
                    EncumbranceLevel.Heavy => "SCHWER",
                    _ => "NORMAL"
                };
                _weightStatusValue.text = string.Format(CultureInfo.InvariantCulture, "GEWICHT: {0:0.0} kg · {1}", _carryWeightKg, tier);
                _weightStatusValue.RemoveFromClassList("weight-strip-heavy");
                _weightStatusValue.RemoveFromClassList("weight-strip-overweight");
                if (_weightLevel == EncumbranceLevel.Overweight)
                {
                    _weightStatusValue.AddToClassList("weight-strip-overweight");
                }
                else if (_weightLevel == EncumbranceLevel.Heavy)
                {
                    _weightStatusValue.AddToClassList("weight-strip-heavy");
                }
            }

            bool hasPrompt = !string.IsNullOrWhiteSpace(_interactionPrompt);
            SetVisible(_interactionPromptValue, hasPrompt);
            if (_interactionPromptValue != null && hasPrompt)
            {
                _interactionPromptValue.text = _interactionPrompt;
            }

            if (_combatState != null)
            {
                if (_lastObservedHp > 0 && _combatState.CurrentHp < _lastObservedHp)
                {
                    int lostHp = _lastObservedHp - _combatState.CurrentHp;
                    _damageFlashAlpha = Mathf.Clamp01(Mathf.Max(_damageFlashAlpha, 0.35f + (lostHp / 60f)));
                }
                _lastObservedHp = _combatState.CurrentHp;

                float hpPct = _combatState.MaxHp > 0 ? (float)_combatState.CurrentHp / _combatState.MaxHp : 0f;
                int hpCapLoss = Math.Max(0, _combatState.MaxHp - _combatState.EffectiveMaxHp);
                if (_hpValue != null)
                {
                    _hpValue.text = hpCapLoss > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} / {1} (-{2})", _combatState.CurrentHp, _combatState.EffectiveMaxHp, hpCapLoss)
                        : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", _combatState.CurrentHp, _combatState.MaxHp);
                }

                if (_hpBarFill != null)
                {
                    _hpBarFill.style.width = new Length(Mathf.Clamp01(hpPct) * 100f, LengthUnit.Percent);
                    _hpBarFill.RemoveFromClassList("bar-fill-hp-low");
                    if (hpPct <= 0.35f)
                    {
                        _hpBarFill.AddToClassList("bar-fill-hp-low");
                    }
                }

                ApplyCapLockOverlay(_hpBarCapLock, _combatState.MaxHp > 0 ? (float)hpCapLoss / _combatState.MaxHp : 0f);

                float moveStamPct = _combatState.MaxMoveStamina > 0f ? _combatState.CurrentMoveStamina / _combatState.MaxMoveStamina : 0f;
                float moveCapLossPct = _combatState.MaxMoveStamina > 0f
                    ? Mathf.Clamp01((_combatState.MaxMoveStamina - _combatState.EffectiveMaxMoveStamina) / _combatState.MaxMoveStamina)
                    : 0f;
                if (_moveStaminaValue != null)
                {
                    _moveStaminaValue.text = moveCapLossPct > 0.01f
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0}% (Max {1:0}%)", moveStamPct * 100f, (1f - moveCapLossPct) * 100f)
                        : string.Format(CultureInfo.InvariantCulture, "{0:0}%", moveStamPct * 100f);
                }

                if (_moveStaminaBarFill != null)
                {
                    _moveStaminaBarFill.style.width = new Length(Mathf.Clamp01(moveStamPct) * 100f, LengthUnit.Percent);
                }

                ApplyCapLockOverlay(_moveStaminaBarCapLock, moveCapLossPct);

                float combatStamPct = _combatState.MaxCombatStamina > 0f ? _combatState.CurrentCombatStamina / _combatState.MaxCombatStamina : 0f;
                float combatCapLossPct = _combatState.MaxCombatStamina > 0f
                    ? Mathf.Clamp01((_combatState.MaxCombatStamina - _combatState.EffectiveMaxCombatStamina) / _combatState.MaxCombatStamina)
                    : 0f;
                if (_combatStaminaValue != null)
                {
                    _combatStaminaValue.text = combatCapLossPct > 0.01f
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0}% (Max {1:0}%)", combatStamPct * 100f, (1f - combatCapLossPct) * 100f)
                        : string.Format(CultureInfo.InvariantCulture, "{0:0}%", combatStamPct * 100f);
                }

                if (_combatStaminaBarFill != null)
                {
                    _combatStaminaBarFill.style.width = new Length(Mathf.Clamp01(combatStamPct) * 100f, LengthUnit.Percent);
                }

                ApplyCapLockOverlay(_combatStaminaBarCapLock, combatCapLossPct);

                float noiseIntensity = Mathf.Clamp01(_combatState.LastNoiseIntensity);
                string noiseTier = noiseIntensity >= 0.75f ? "LAUT" : (noiseIntensity >= 0.30f ? "MITTEL" : "LEISE");
                if (_noiseValue != null)
                {
                    _noiseValue.text = string.Format(CultureInfo.InvariantCulture, "{0} ({1:0}m)", noiseTier, _combatState.LastNoiseRadiusMeters);
                }

                if (_noiseBarFill != null)
                {
                    _noiseBarFill.style.width = new Length(noiseIntensity * 100f, LengthUnit.Percent);
                    _noiseBarFill.RemoveFromClassList("bar-fill-noise-loud");
                    if (noiseIntensity >= 0.75f)
                    {
                        _noiseBarFill.AddToClassList("bar-fill-noise-loud");
                    }
                }

                int activeSlotIdx = Mathf.Clamp(_combatState.ActiveSlotIndex, 0, 2);
                bool isFistsActive = activeSlotIdx == (int)WeaponLoadoutSlot.Fists;
                bool activeSlotHasWeapon = !isFistsActive && !string.IsNullOrWhiteSpace(_combatState.GetWeaponIdInSlot(activeSlotIdx));
                bool showFirearmDetails = !isFistsActive && activeSlotHasWeapon && _combatState.IsSlotFirearm(activeSlotIdx);
                string activeWeaponId = isFistsActive
                    ? "unarmed"
                    : (activeSlotHasWeapon ? _combatState.GetWeaponIdInSlot(activeSlotIdx) : string.Empty);
                ItemCategory activeWeaponCategory = showFirearmDetails ? ItemCategory.Firearm : ItemCategory.MeleeWeapon;
                UpdateWeaponIcon(isFistsActive ? string.Empty : activeWeaponId, activeWeaponCategory);

                if (_weaponNameValue != null)
                {
                    _weaponNameValue.text = isFistsActive
                        ? "Fäuste"
                        : (activeSlotHasWeapon ? WeaponUiFormatter.GetWeaponDisplayName(activeWeaponId) : "Leer");
                }

                WeaponStatsSnapshot activeWeaponStats = isFistsActive
                    ? PlayerCombatState.BuildUnarmedStatsSnapshot()
                    : _combatState.GetWeaponStatsForSlot(activeSlotIdx);
                WeaponAttachmentFlags equippedMods = showFirearmDetails
                    ? _combatState.GetAttachmentsForSlot(activeSlotIdx)
                    : WeaponAttachmentFlags.None;
                string activeSlotAmmoId = showFirearmDetails
                    ? _combatState.GetAmmoItemIdForSlot(activeSlotIdx)
                    : _combatState.ActiveAmmoItemId;

                if (_weaponCaliberPill != null)
                {
                    _weaponCaliberPill.text = showFirearmDetails
                        ? WeaponUiFormatter.GetCaliberLabel(activeSlotAmmoId)
                        : (isFistsActive ? "FÄUSTE" : "NAHKAMPF");
                }

                if (_weaponFireModeBadge != null)
                {
                    SetVisible(_weaponFireModeBadge, showFirearmDetails);
                    _weaponFireModeBadge.RemoveFromClassList("firemode-semi");
                    _weaponFireModeBadge.RemoveFromClassList("firemode-burst");
                    _weaponFireModeBadge.RemoveFromClassList("firemode-auto");

                    if (showFirearmDetails)
                    {
                        WeaponFireMode activeMode = activeWeaponStats.NormalizeFireMode(_combatState.ActiveFireMode);
                        string badge = WeaponUiFormatter.GetFireModeShortBadgeDe(activeMode);
                        _weaponFireModeBadge.text = activeWeaponStats.CanToggleFireMode ? $"{badge} [X]" : badge;
                        string modeClass = activeMode switch
                        {
                            WeaponFireMode.Burst => "firemode-burst",
                            WeaponFireMode.FullAuto => "firemode-auto",
                            _ => "firemode-semi"
                        };
                        _weaponFireModeBadge.AddToClassList(modeClass);
                    }
                    else
                    {
                        _weaponFireModeBadge.text = string.Empty;
                    }
                }

                RebuildModBadgesRow(
                    _weaponModBadgesRow,
                    equippedMods,
                    "weapon-mod-badge-",
                    ref _lastRenderedWeaponModFlags,
                    ref _hasRenderedWeaponModBadges);

                if (!_hasExplicitScopeZoom)
                {
                    ApplyDerivedScopeZoomState(_adsCrosshairBlend01);
                }

                if (_ammoValue != null)
                {
                    if (showFirearmDetails)
                    {
                        int slotMag = _combatState.GetAmmoInMagazineForSlot(activeSlotIdx);
                        int totalForCal = _combatState.GetTotalAmmoForCaliber(activeSlotAmmoId);
                        int slotReserve = Math.Max(0, totalForCal - slotMag);
                        if (_combatState.ActiveSlotIndex == activeSlotIdx)
                        {
                            slotMag = _combatState.AmmoInMagazine;
                            slotReserve = _combatState.AmmoInReserve;
                        }
                        _ammoValue.text = _combatState.IsReloading
                            ? string.Format(CultureInfo.InvariantCulture, "NACHLADEN... {0:0.0}s", _combatState.ReloadRemainingSeconds)
                            : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", slotMag, slotReserve);
                    }
                    else
                    {
                        _ammoValue.text = "NAHKAMPF · LEISE";
                    }
                }

                if (_weaponNoiseProfileValue != null)
                {
                    string baseNoise = WeaponUiFormatter.FormatNoiseProfileDe(activeWeaponStats, out bool isStealthNoise);
                    if (!showFirearmDetails)
                    {
                        string meleeReach = activeWeaponStats.MeleeMaxTargets > 1
                            ? string.Format(CultureInfo.InvariantCulture, " · {0:0.0} m · {1}×", activeWeaponStats.RangeMeters, activeWeaponStats.MeleeMaxTargets)
                            : string.Format(CultureInfo.InvariantCulture, " · {0:0.0} m", activeWeaponStats.RangeMeters);
                        _weaponNoiseProfileValue.text = baseNoise + meleeReach;
                    }
                    else
                    {
                        _weaponNoiseProfileValue.text = baseNoise;
                    }

                    _weaponNoiseProfileValue.RemoveFromClassList("weapon-noise-stealth");
                    _weaponNoiseProfileValue.RemoveFromClassList("weapon-noise-loud");
                    _weaponNoiseProfileValue.AddToClassList(isStealthNoise ? "weapon-noise-stealth" : "weapon-noise-loud");
                }

                if (_weaponSlotHint != null)
                {
                    string slot1Id = _combatState.GetWeaponIdInSlot(0);
                    string slot2Id = _combatState.GetWeaponIdInSlot(1);
                    string slot1State = !string.IsNullOrWhiteSpace(slot1Id)
                        ? $"[1] {WeaponUiFormatter.GetWeaponDisplayName(slot1Id)}"
                        : "[1] Leer";
                    string slot2State = !string.IsNullOrWhiteSpace(slot2Id)
                        ? $"[2] {WeaponUiFormatter.GetWeaponDisplayName(slot2Id)}"
                        : "[2] Leer";
                    if (activeSlotIdx == 0) slot1State = $"▸ {slot1State}";
                    else if (activeSlotIdx == 1) slot2State = $"▸ {slot2State}";

                    if (_combatState.HasUnarmedFistsFallback)
                    {
                        string fistsState = activeSlotIdx == 2 ? "▸ [3] Fäuste" : "[3] Fäuste";
                        _weaponSlotHint.text = $"{slot1State}  |  {slot2State}  |  {fistsState}";
                    }
                    else
                    {
                        _weaponSlotHint.text = $"{slot1State}  |  {slot2State}";
                    }
                }
            }

            RenderCrosshairFeedback();
            RenderCoopDownedReviveAndSquad();
            UpdateLowHpBloodOverlayVisual();
            SetVisible(_fpsCounterLabel, _showFpsCounter);
            ApplyHudScale();
        }

        private void RenderStatusCluster()
        {
            if (_timeOfDayPill != null)
            {
                _timeOfDayPill.text = _isNightMode ? "NACHT" : "TAG";
                _timeOfDayPill.RemoveFromClassList("status-tod-day");
                _timeOfDayPill.RemoveFromClassList("status-tod-night");
                _timeOfDayPill.AddToClassList(_isNightMode ? "status-tod-night" : "status-tod-day");
            }

            if (_flashlightDot != null)
            {
                if (_isFlashlightOn) _flashlightDot.AddToClassList("flashlight-dot-on");
                else _flashlightDot.RemoveFromClassList("flashlight-dot-on");
            }

            if (_flashlightStatusValue != null)
            {
                _flashlightStatusValue.text = _isFlashlightOn ? "[F] EIN" : "[F] AUS";
                if (_isFlashlightOn) _flashlightStatusValue.AddToClassList("flashlight-pill-text-on");
                else _flashlightStatusValue.RemoveFromClassList("flashlight-pill-text-on");
            }

            int batPctInt = Mathf.RoundToInt(_flashlightBatteryPct);
            if (_flashlightBatteryBarFill != null)
            {
                _flashlightBatteryBarFill.style.width = new Length(_flashlightBatteryPct, LengthUnit.Percent);
                if (batPctInt <= 25) _flashlightBatteryBarFill.AddToClassList("battery-fill-low");
                else _flashlightBatteryBarFill.RemoveFromClassList("battery-fill-low");
            }

            if (_flashlightBatteryValue != null && batPctInt != _lastRenderedBatteryPctInt)
            {
                _lastRenderedBatteryPctInt = batPctInt;
                _flashlightBatteryValue.text = string.Format(CultureInfo.InvariantCulture, "{0}%", batPctInt);
            }

            int bandages = _bandageCount;
            int medkits = _medkitCount;
            if (!_hasExplicitQuickslotCounts)
            {
                ZseGameApp app = ZseGameApp.Instance;
                HubRaidSession session = app != null ? app.Session : null;
                if (session != null && session.Phase == GameLoopPhase.InRaid && session.CurrentRaid != null && session.Config != null)
                {
                    bandages = session.CurrentRaid.GetTotalCount(session.Config.BandageItemId);
                    medkits = session.CurrentRaid.GetTotalCount(session.Config.MedkitItemId);
                }
            }

            UpdateQuickslotChip(_quickslotBandageCard, _quickslotBandageCountLabel, bandages, ref _lastRenderedBandageCount, _bleedStacks > 0);
            UpdateQuickslotChip(_quickslotMedkitCard, _quickslotMedkitCountLabel, medkits, ref _lastRenderedMedkitCount, false);
            UpdateQuickslotChip(_quickslotAntidoteCard, _quickslotAntidoteCountLabel, _antidoteCount, ref _lastRenderedAntidoteCount, _isInfected);
        }

        private static void UpdateQuickslotChip(
            VisualElement card,
            Label countLabel,
            int count,
            ref int lastRenderedCount,
            bool urgent)
        {
            if (countLabel != null && count != lastRenderedCount)
            {
                lastRenderedCount = count;
                countLabel.text = count.ToString(CultureInfo.InvariantCulture);
            }

            if (card != null)
            {
                if (count <= 0) card.AddToClassList("quickslot-empty");
                else card.RemoveFromClassList("quickslot-empty");

                if (urgent) card.AddToClassList("quickslot-urgent");
                else card.RemoveFromClassList("quickslot-urgent");
            }
        }

        private void RenderControlsHelpVisibility()
        {
            SetVisible(_controlsHelpPanel, _controlsHelpVisible);
            if (_controlsHelpChip != null)
            {
                if (_controlsHelpVisible) _controlsHelpChip.AddToClassList("help-toggle-chip-active");
                else _controlsHelpChip.RemoveFromClassList("help-toggle-chip-active");
            }
        }

        private void UpdateWeaponIcon(string weaponId, ItemCategory category)
        {
            if (_weaponIcon == null)
            {
                return;
            }

            if (string.Equals(_lastWeaponIconId, weaponId, StringComparison.Ordinal) && _lastWeaponIconCategory == category)
            {
                return;
            }

            _lastWeaponIconId = weaponId ?? string.Empty;
            _lastWeaponIconCategory = category;
            if (string.IsNullOrEmpty(_lastWeaponIconId))
            {
                _weaponIcon.style.backgroundImage = StyleKeyword.None;
                return;
            }

            Texture2D tex = _iconLookup.Resolve(_lastWeaponIconId, category);
            _weaponIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
        }

        /// <summary>
        /// Drives the fullscreen low-HP blood splatter &amp; vein screen-edge vignette.
        /// Keeps central sightline unobstructed while making low HP unmistakably visceral.
        /// </summary>
        private void UpdateLowHpBloodOverlayVisual()
        {
            if (_lowHpBloodOverlay == null)
            {
                _currentLowHpBloodOpacity = 0f;
                return;
            }

            if (!_visible || _isSpectating || _combatState == null || _combatState.MaxHp <= 0)
            {
                _currentLowHpBloodOpacity = 0f;
                SetVisible(_lowHpBloodOverlay, false);
                return;
            }

            float hpPct = Mathf.Clamp01((float)_combatState.CurrentHp / _combatState.MaxHp);
            float baseOpacity = 0f;

            if (_localLifeState == PlayerLifeState.Downed || _localLifeState == PlayerLifeState.Dead || _combatState.CurrentHp <= 0)
            {
                baseOpacity = 0.94f;
            }
            else if (hpPct <= 0.50f)
            {
                float severity = Mathf.Clamp01((0.50f - hpPct) / 0.50f);
                baseOpacity = Mathf.Lerp(0.16f, 0.96f, Mathf.Pow(severity, 0.82f));
            }

            if (_bleedStacks > 0)
            {
                baseOpacity = Mathf.Max(baseOpacity, _bleedStacks >= 2 ? 0.42f : 0.26f);
            }

            float pulse = 0f;
            if (hpPct <= 0.35f || _bleedStacks > 0 || _localLifeState == PlayerLifeState.Downed)
            {
                float s = Mathf.Sin(_lowHpPulsePhase);
                float amp = hpPct <= 0.20f ? 0.10f : 0.06f;
                pulse = s * amp;
            }

            float finalOpacity = Mathf.Clamp01(Mathf.Max(baseOpacity + pulse, _damageFlashAlpha));
            _currentLowHpBloodOpacity = finalOpacity;

            if (finalOpacity <= 0.01f)
            {
                SetVisible(_lowHpBloodOverlay, false);
            }
            else
            {
                SetVisible(_lowHpBloodOverlay, true);
                _lowHpBloodOverlay.style.opacity = finalOpacity;
            }
        }

        private void RenderCoopDownedReviveAndSquad()
        {
            SetVisible(_spectatorCard, _isSpectating);
            if (_isSpectating)
            {
                if (_spectatorTargetName != null)
                {
                    _spectatorTargetName.text = string.IsNullOrWhiteSpace(_spectatorTargetNameText)
                        ? "Warte auf Trupp..."
                        : _spectatorTargetNameText;
                }

                if (_spectatorLifeStatePill != null)
                {
                    bool targetDowned = _spectatorTargetLifeState == PlayerLifeState.Downed;
                    _spectatorLifeStatePill.text = targetDowned ? "AM BODEN" : "AKTIV";
                    _spectatorLifeStatePill.RemoveFromClassList("spectator-life-alive");
                    _spectatorLifeStatePill.RemoveFromClassList("spectator-life-downed");
                    _spectatorLifeStatePill.AddToClassList(targetDowned ? "spectator-life-downed" : "spectator-life-alive");
                }

                if (_spectatorHpValue != null)
                {
                    _spectatorHpValue.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1} HP",
                        _spectatorTargetHp,
                        _spectatorTargetMaxHp);
                }

                if (_spectatorHpBarFill != null)
                {
                    float pct = _spectatorTargetMaxHp > 0 ? Mathf.Clamp01((float)_spectatorTargetHp / _spectatorTargetMaxHp) : 0f;
                    _spectatorHpBarFill.style.width = new Length(pct * 100f, LengthUnit.Percent);
                }

                if (_spectatorWeaponValue != null)
                {
                    _spectatorWeaponValue.text = string.IsNullOrWhiteSpace(_spectatorTargetWeaponName)
                        ? "—"
                        : _spectatorTargetWeaponName;
                }

                RebuildModBadgesRow(
                    _spectatorModsRow,
                    _spectatorTargetAttachments,
                    "spectator-mod-badge-",
                    ref _lastRenderedSpectatorModFlags,
                    ref _hasRenderedSpectatorModBadges);

                SetVisible(_spectatorShowSummaryButton, !_spectatorIsHost && _spectatorShowSummaryButtonVisible);
                SetVisible(_spectatorCycleRow, _spectatorTargetCount > 1);
                if (_spectatorTargetIndexLabel != null)
                {
                    _spectatorTargetIndexLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1}",
                        Math.Max(0, _spectatorTargetIndex1Based),
                        Math.Max(0, _spectatorTargetCount));
                }
                SetVisible(_spectatorClientLeaveButton, !_spectatorIsHost);
                SetVisible(_spectatorHostPanel, _spectatorIsHost);
                if (_spectatorIsHost)
                {
                    SetVisible(_spectatorHostAbortWarning, _spectatorHostAbortArmed);
                    if (_spectatorHostAbortButton != null)
                    {
                        _spectatorHostAbortButton.text = _spectatorHostAbortArmed
                            ? "JETZT ENDGÜLTIG ABBRECHEN"
                            : "NOT-ABBRUCH (BEENDET CO-OP)";
                    }
                }
            }

            bool isDowned = !_isSpectating && _localLifeState == PlayerLifeState.Downed;
            SetVisible(_downedAlertCard, isDowned);
            if (isDowned)
            {
                if (_downedAlertTitle != null)
                {
                    _downedAlertTitle.text = _localReviveProgress01 > 0.01f
                        ? "WIRD WIEDERBELEBT..."
                        : "AM BODEN · VERBLUTET IN";
                }

                if (_downedCountdownValue != null)
                {
                    _downedCountdownValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", _localBleedoutSeconds);
                }

                if (_downedBleedoutBarFill != null)
                {
                    float pct = _localBleedoutMaxSeconds > 0f ? Mathf.Clamp01(_localBleedoutSeconds / _localBleedoutMaxSeconds) : 0f;
                    _downedBleedoutBarFill.style.width = new Length(pct * 100f, LengthUnit.Percent);
                }

                if (_downedHintValue != null)
                {
                    _downedHintValue.text = _localReviveProgress01 > 0.01f
                        ? string.Format(CultureInfo.InvariantCulture, "Wiederbelebung läuft: {0:0}%", _localReviveProgress01 * 100f)
                        : "Bewegung gesperrt · Teammate kann dich mit [E] retten";
                }
            }

            SetVisible(_reviveProgressCard, _revivePromptVisible && !isDowned);
            if (_revivePromptVisible && !isDowned)
            {
                if (_reviveTargetLabel != null)
                {
                    _reviveTargetLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "[E] WIEDERBELEBEN · {0}",
                        string.IsNullOrWhiteSpace(_reviveTargetName) ? "TEAMMATE" : _reviveTargetName.ToUpperInvariant());
                }

                if (_reviveBarFill != null)
                {
                    _reviveBarFill.style.width = new Length(_reviveTargetProgress01 * 100f, LengthUnit.Percent);
                }

                if (_revivePctValue != null)
                {
                    _revivePctValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", _reviveTargetProgress01 * 100f);
                }
            }

            RenderSquadStatusPooled();
        }

        private void EnsureSquadRowPool()
        {
            if (_squadRowPoolInitialized || _squadStatusList == null)
            {
                return;
            }

            _squadRowPoolInitialized = true;
            _squadStatusList.Clear();

            for (int i = 0; i < _squadRowPool.Length; i++)
            {
                var row = new VisualElement();
                row.AddToClassList("squad-member-row");
                row.AddToClassList("hidden");
                row.pickingMode = PickingMode.Ignore;

                var leftGroup = new VisualElement();
                leftGroup.style.flexDirection = FlexDirection.Row;
                leftGroup.style.alignItems = Align.Center;
                leftGroup.style.marginRight = 8;
                leftGroup.pickingMode = PickingMode.Ignore;

                var swatch = new VisualElement();
                swatch.name = "squad-callsign-swatch-" + i.ToString(CultureInfo.InvariantCulture);
                swatch.style.width = 7;
                swatch.style.height = 7;
                swatch.style.borderTopLeftRadius = 2;
                swatch.style.borderTopRightRadius = 2;
                swatch.style.borderBottomLeftRadius = 2;
                swatch.style.borderBottomRightRadius = 2;
                swatch.style.marginRight = 6;
                swatch.pickingMode = PickingMode.Ignore;

                var nameLbl = new Label(string.Empty);
                nameLbl.AddToClassList("squad-member-name");
                nameLbl.style.marginRight = 6;
                nameLbl.pickingMode = PickingMode.Ignore;

                var distLbl = new Label(string.Empty);
                distLbl.AddToClassList("hidden");
                distLbl.style.fontSize = 9;
                distLbl.style.color = new Color(0.68f, 0.74f, 0.80f, 1.0f);
                distLbl.pickingMode = PickingMode.Ignore;

                leftGroup.Add(swatch);
                leftGroup.Add(nameLbl);
                leftGroup.Add(distLbl);

                var rightGroup = new VisualElement();
                rightGroup.style.flexDirection = FlexDirection.Row;
                rightGroup.style.alignItems = Align.Center;
                rightGroup.pickingMode = PickingMode.Ignore;

                var infectedLbl = new Label("INFIZIERT");
                infectedLbl.AddToClassList("squad-member-state");
                infectedLbl.AddToClassList("squad-state-downed");
                infectedLbl.AddToClassList("hidden");
                infectedLbl.style.marginRight = 4;
                infectedLbl.pickingMode = PickingMode.Ignore;

                var stateLbl = new Label(string.Empty);
                stateLbl.AddToClassList("squad-member-state");
                stateLbl.pickingMode = PickingMode.Ignore;

                rightGroup.Add(infectedLbl);
                rightGroup.Add(stateLbl);

                row.Add(leftGroup);
                row.Add(rightGroup);
                _squadStatusList.Add(row);

                _squadRowPool[i] = new SquadRowWidgets
                {
                    Row = row,
                    Swatch = swatch,
                    NameLabel = nameLbl,
                    DistanceLabel = distLbl,
                    InfectedBadge = infectedLbl,
                    StateBadge = stateLbl
                };
            }
        }

        private void RenderSquadStatusPooled()
        {
            bool showSquad = _squadStatuses.Count > 1;
            SetVisible(_squadStatusCard, showSquad);
            if (!showSquad || _squadStatusList == null)
            {
                _lastSquadSummary = string.Empty;
                if (_squadRowPoolInitialized)
                {
                    for (int i = 0; i < _squadRowPool.Length; i++)
                    {
                        SquadRowWidgets w = _squadRowPool[i];
                        if (w != null && w.LastRowVisible)
                        {
                            w.LastRowVisible = false;
                            SetVisible(w.Row, false);
                        }
                    }
                }
                return;
            }

            EnsureSquadRowPool();
            _squadSummaryPartsScratch.Clear();

            for (int i = 0; i < _squadRowPool.Length; i++)
            {
                SquadRowWidgets w = _squadRowPool[i];
                if (w == null)
                {
                    continue;
                }

                if (i >= _squadStatuses.Count)
                {
                    if (w.LastRowVisible)
                    {
                        w.LastRowVisible = false;
                        SetVisible(w.Row, false);
                    }
                    continue;
                }

                if (!w.LastRowVisible)
                {
                    w.LastRowVisible = true;
                    SetVisible(w.Row, true);
                }

                CoopPlayerPoseNetData member = _squadStatuses[i];
                if (w.LastCallsignSlot != i)
                {
                    w.LastCallsignSlot = i;
                    w.Swatch.style.backgroundColor = CoopPlayerCallsignPalette.GetPresetForSlot(i).PatchAccentColor;
                }

                bool isLocal = member.ClientId == _squadLocalClientId;
                string labelName = isLocal
                    ? $"{member.DisplayName} (DU)"
                    : member.DisplayName;
                if (!string.Equals(w.LastNameText, labelName, StringComparison.Ordinal))
                {
                    w.LastNameText = labelName;
                    w.NameLabel.text = labelName;
                }

                var state = (PlayerLifeState)member.LifeState;
                if (member.IsDead && state == PlayerLifeState.Alive)
                {
                    state = PlayerLifeState.Dead;
                }

                bool showDist = _hasSquadLocalPlayerPos && !isLocal && state != PlayerLifeState.Extracted;
                if (showDist != w.LastDistanceVisible)
                {
                    w.LastDistanceVisible = showDist;
                    SetVisible(w.DistanceLabel, showDist);
                }

                if (showDist)
                {
                    float dx = member.Position.x - _squadLocalPlayerPos.x;
                    float dz = member.Position.z - _squadLocalPlayerPos.z;
                    int distMeters = Mathf.RoundToInt(Mathf.Sqrt((dx * dx) + (dz * dz)));
                    if (distMeters != w.LastDistanceMeters)
                    {
                        w.LastDistanceMeters = distMeters;
                        w.DistanceLabel.text = string.Format(CultureInfo.InvariantCulture, "{0} m", distMeters);
                    }
                }

                bool showInfected = member.IsInfected && state != PlayerLifeState.Dead && state != PlayerLifeState.Extracted;
                if (showInfected != w.LastInfectedVisible)
                {
                    w.LastInfectedVisible = showInfected;
                    SetVisible(w.InfectedBadge, showInfected);
                }

                string badgeText;
                string badgeClass;
                switch (state)
                {
                    case PlayerLifeState.Downed:
                        badgeText = "DOWNED";
                        badgeClass = "squad-state-downed";
                        break;
                    case PlayerLifeState.Dead:
                        badgeText = "TOT";
                        badgeClass = "squad-state-dead";
                        break;
                    case PlayerLifeState.Extracted:
                        badgeText = "EXFIL";
                        badgeClass = "squad-state-exfil";
                        break;
                    default:
                        if (member.IsExtracting)
                        {
                            badgeText = "EXTRAHIERT...";
                            badgeClass = "squad-state-exfil";
                        }
                        else
                        {
                            int maxHp = member.MaxHp > 0 ? member.MaxHp : 100;
                            badgeText = string.Format(CultureInfo.InvariantCulture, "{0}/{1} HP", Math.Max(0, member.Hp), maxHp);
                            badgeClass = "squad-state-alive";
                        }
                        break;
                }

                if (!string.Equals(w.LastStateText, badgeText, StringComparison.Ordinal))
                {
                    w.LastStateText = badgeText;
                    w.StateBadge.text = badgeText;
                }

                if (!string.Equals(w.LastStateClass, badgeClass, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(w.LastStateClass))
                    {
                        w.StateBadge.RemoveFromClassList(w.LastStateClass);
                    }
                    w.LastStateClass = badgeClass;
                    w.StateBadge.AddToClassList(badgeClass);
                }

                if (showInfected)
                {
                    _squadSummaryPartsScratch.Add($"{labelName}:{badgeText} [INFIZIERT]");
                }
                else
                {
                    _squadSummaryPartsScratch.Add($"{labelName}:{badgeText}");
                }
            }

            _lastSquadSummary = string.Join(" | ", _squadSummaryPartsScratch);
        }

        private void RenderCrosshairFeedback()
        {
            bool showReticle = _showCrosshairSetting && !_crosshairSuppressed && _adsCrosshairBlend01 < 0.40f;
            SetVisible(_crosshairReticle, showReticle);
            if (_crosshairReticle != null)
            {
                float reticleOpacity = showReticle ? Mathf.Clamp01(1f - (_adsCrosshairBlend01 * 2.5f)) : 0f;
                _crosshairReticle.style.opacity = reticleOpacity;
                _crosshairReticle.RemoveFromClassList("crosshair-melee-ready");
                if (_meleeTargetInRange)
                {
                    _crosshairReticle.AddToClassList("crosshair-melee-ready");
                }
            }

            // #191: Melee range popup badge removed.
            SetVisible(_meleeRangeBadge, false);

            bool showScopeZoom = _scopeZoomActive && !_crosshairSuppressed;
            SetVisible(_scopeZoomIndicator, showScopeZoom);
            if (_scopeZoomIndicator != null && showScopeZoom && !string.Equals(_scopeZoomIndicator.text, _scopeZoomText, StringComparison.Ordinal))
            {
                _scopeZoomIndicator.text = _scopeZoomText;
            }

            // #186: Minimalist hitmarker — white diagonal X on normal hit (incl. headshot), red orthogonal cross on kill.
            bool showHit = !_crosshairSuppressed && _hitmarkerRemainingSeconds > 0f;
            SetVisible(_hitmarkerRing, showHit);
            if (_hitmarkerRing != null)
            {
                _hitmarkerRing.RemoveFromClassList("hitmarker-kill");
                if (showHit && _hitmarkerIsKill)
                {
                    _hitmarkerRing.AddToClassList("hitmarker-kill");
                }
            }

            RenderBreathHoldVisual(force: false);
            for (int i = 0; i < _damageIndicatorSlots.Length; i++)
            {
                ApplyDamageIndicatorVisual(i, force: false);
            }
        }

        private void ApplyTrackerToSlots(
            DirectionalDamageIndicatorTracker tracker,
            Vector3 playerWorldPos,
            float playerYawDegrees)
        {
            var simPlayerPos = new SimVector3(playerWorldPos.x, playerWorldPos.y, playerWorldPos.z);
            for (int i = 0; i < DirectionalDamageIndicatorTracker.MaxIndicators; i++)
            {
                DirectionalDamageIndicatorSlot slot = tracker.GetSlotView(i, simPlayerPos, playerYawDegrees);
                SetDirectionalDamageSlot(i, slot.IsActive, slot.RelativeAngleDegrees, slot.Alpha01, slot.Severity01);
            }
        }

        private void ApplyDamageIndicatorVisual(int index, bool force)
        {
            VisualElement slot = _damageIndicatorSlots[index];
            if (slot == null)
            {
                return;
            }

            bool shouldShow = !_crosshairSuppressed && _damageIndicatorActive[index] && _damageIndicatorAlphas[index] > 0.001f;
            bool currentlyHidden = slot.ClassListContains("hidden");
            if (force || currentlyHidden == shouldShow)
            {
                SetVisible(slot, shouldShow);
            }

            if (!shouldShow)
            {
                if (force || _damageIndicatorRenderedAlphas[index] != 0f)
                {
                    _damageIndicatorRenderedAlphas[index] = 0f;
                    slot.style.opacity = 0f;
                }
                return;
            }

            float alpha = Mathf.Clamp01(_damageIndicatorAlphas[index]);
            if (force || Mathf.Abs(alpha - _damageIndicatorRenderedAlphas[index]) >= 0.005f)
            {
                _damageIndicatorRenderedAlphas[index] = alpha;
                slot.style.opacity = alpha;
            }

            float angle = _damageIndicatorAngles[index];
            if (force || Mathf.Abs(angle - _damageIndicatorRenderedAngles[index]) >= 0.05f)
            {
                _damageIndicatorRenderedAngles[index] = angle;
                slot.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(angle)));
            }

            float severity = Mathf.Clamp01(_damageIndicatorSeverities[index]);
            if (force || Mathf.Abs(severity - _damageIndicatorRenderedSeverities[index]) >= 0.01f)
            {
                _damageIndicatorRenderedSeverities[index] = severity;
                float scale = Mathf.Lerp(0.95f, 1.08f, severity);
                slot.style.scale = new StyleScale(new Scale(new Vector3(scale, scale, 1f)));

                bool isHeavy = severity >= 0.65f;
                if (force || isHeavy != _damageIndicatorHeavy[index])
                {
                    _damageIndicatorHeavy[index] = isHeavy;
                    slot.EnableInClassList("damage-indicator-heavy", isHeavy);
                }
            }
        }

        private void RenderBreathHoldVisual(bool force)
        {
            if (_breathHoldContainer == null)
            {
                return;
            }

            bool shouldShow = _breathHoldVisible && !_crosshairSuppressed;
            bool currentlyHidden = _breathHoldContainer.ClassListContains("hidden");
            if (force || currentlyHidden == shouldShow)
            {
                SetVisible(_breathHoldContainer, shouldShow);
            }

            if (!shouldShow)
            {
                return;
            }

            int nextLabelState = _breathHoldExhausted ? 2 : (_breathHoldActive ? 1 : 0);
            if (force || nextLabelState != _breathHoldLabelState)
            {
                _breathHoldLabelState = nextLabelState;
                _breathHoldContainer.EnableInClassList("breath-hold-active", nextLabelState == 1);
                _breathHoldContainer.EnableInClassList("breath-hold-exhausted", nextLabelState == 2);
                if (_breathHoldLabel != null)
                {
                    _breathHoldLabel.text = nextLabelState switch
                    {
                        2 => BreathLabelExhausted,
                        1 => BreathLabelHolding,
                        _ => BreathLabelHint
                    };
                }
            }

            if (_breathHoldBarFill != null && (force || Mathf.Abs(_breathHoldRatio01 - _lastRenderedBreathRatio01) >= 0.002f))
            {
                _lastRenderedBreathRatio01 = _breathHoldRatio01;
                _breathHoldBarFill.style.width = new Length(_breathHoldRatio01 * 100f, LengthUnit.Percent);
            }
        }

        private void ApplyDerivedScopeZoomState(float adsBlend01)
        {
            int activeSlot = _combatState != null ? _combatState.ActiveSlotIndex : -1;
            if (_combatState != null && activeSlot >= 0 && activeSlot <= 1 && _combatState.IsSlotFirearm(activeSlot))
            {
                WeaponStatsSnapshot stats = _combatState.GetWeaponStatsForSlot(activeSlot);
                EvaluateScopeZoomState(stats, adsBlend01, out _scopeZoomActive, out _scopeZoomText);
            }
            else
            {
                _scopeZoomActive = false;
                _scopeZoomText = string.Empty;
            }
        }

        private static void EvaluateScopeZoomState(
            WeaponStatsSnapshot firearmStats,
            float adsBlend01,
            out bool shouldShow,
            out string labelText)
        {
            bool hasMagnifiedOptic = firearmStats.Slot == ActiveWeaponSlot.Firearm &&
                                     (firearmStats.HasScope3x || firearmStats.HasScope6x);
            shouldShow = hasMagnifiedOptic && adsBlend01 >= 0.45f;
            labelText = shouldShow
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} OPTIK · ZERO {1:0} m",
                    WeaponUiFormatter.GetZoomLabelDe(firearmStats),
                    firearmStats.ZeroingRangeMeters)
                : string.Empty;
        }

        private static void RebuildModBadgesRow(
            VisualElement container,
            WeaponAttachmentFlags flags,
            string namePrefix,
            ref WeaponAttachmentFlags lastFlags,
            ref bool hasRendered)
        {
            if (container == null)
            {
                return;
            }

            if (hasRendered && lastFlags == flags)
            {
                return;
            }

            hasRendered = true;
            lastFlags = flags;
            container.Clear();

            if (flags == WeaponAttachmentFlags.None)
            {
                return;
            }

            WeaponAttachmentFlags[] orderedFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < orderedFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = orderedFlags[i];
                if ((flags & flag) == 0)
                {
                    continue;
                }

                string tag = WeaponUiFormatter.GetAttachmentBadgeTag(flag);
                if (string.IsNullOrEmpty(tag))
                {
                    continue;
                }

                var badge = new Label(tag);
                badge.name = namePrefix + flag;
                badge.AddToClassList("weapon-mod-badge");
                if (flag == WeaponAttachmentFlags.Suppressor)
                {
                    badge.AddToClassList("weapon-mod-badge-stealth");
                }
                else if (flag == WeaponAttachmentFlags.Scope3x || flag == WeaponAttachmentFlags.Scope6x)
                {
                    badge.AddToClassList("weapon-mod-badge-optic");
                }

                badge.pickingMode = PickingMode.Ignore;
                container.Add(badge);
            }
        }

        private void HandleControlsHelpChipClicked()
        {
            ToggleControlsHelp();
        }

        private void HandleUseAntidoteClicked()
        {
            UseAntidoteRequested?.Invoke();
        }

        public static string FormatExtractionCountdown(double remainingSeconds)
        {
            double safeSeconds = double.IsNaN(remainingSeconds) || double.IsInfinity(remainingSeconds)
                ? 0.0
                : Math.Max(0.0, remainingSeconds);
            return string.Format(CultureInfo.InvariantCulture, "Extraktion in {0:0.0}s", safeSeconds);
        }

        private static string FormatClock(double seconds)
        {
            int total = Math.Max(0, (int)Math.Ceiling(seconds));
            int mins = total / 60;
            int secs = total % 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", mins, secs);
        }

        private static void RenderNeedBar(Label valueLabel, VisualElement fillElement, float percent, SurvivalNeedLevel level)
        {
            if (valueLabel != null)
            {
                valueLabel.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", percent);
                valueLabel.RemoveFromClassList("hud-mini-warn");
                valueLabel.RemoveFromClassList("hud-mini-crit");
                if (level == SurvivalNeedLevel.Critical) valueLabel.AddToClassList("hud-mini-crit");
                else if (level == SurvivalNeedLevel.Warning) valueLabel.AddToClassList("hud-mini-warn");
            }

            if (fillElement != null)
            {
                fillElement.style.width = new Length(Mathf.Clamp(percent, 0f, 100f), LengthUnit.Percent);
                fillElement.RemoveFromClassList("bar-fill-need-warn");
                fillElement.RemoveFromClassList("bar-fill-need-crit");
                if (level == SurvivalNeedLevel.Critical) fillElement.AddToClassList("bar-fill-need-crit");
                else if (level == SurvivalNeedLevel.Warning) fillElement.AddToClassList("bar-fill-need-warn");
            }
        }

        private static void ApplyCapLockOverlay(VisualElement capOverlay, float lockedFraction01)
        {
            if (capOverlay == null)
            {
                return;
            }

            float clamped = Mathf.Clamp01(lockedFraction01);
            bool visible = clamped > 0.005f;
            SetVisible(capOverlay, visible);
            if (visible)
            {
                capOverlay.style.width = new Length(clamped * 100f, LengthUnit.Percent);
            }
        }

        private void HandleSpectatorShowSummaryClicked() => SpectatorShowSummaryRequested?.Invoke();
        private void HandleSpectatorClientLeaveClicked() => SpectatorLeaveRequested?.Invoke();
        private void HandleSpectatorHostAbortClicked() => SpectatorHostEmergencyAbortRequested?.Invoke();
        private void HandleSpectatorPrevClicked() => SpectatorCycleTargetRequested?.Invoke(-1);
        private void HandleSpectatorNextClicked() => SpectatorCycleTargetRequested?.Invoke(1);

        public void SetSpectatorTargetCycleInfo(int observedIndex1Based, int observableCount)
        {
            int count = Math.Max(0, observableCount);
            int index = Math.Clamp(observedIndex1Based, 0, count);
            if (index == _spectatorTargetIndex1Based && count == _spectatorTargetCount)
            {
                return;
            }

            _spectatorTargetIndex1Based = index;
            _spectatorTargetCount = count;
            RequestRender();
        }

        public bool IsScreenPointOverInteractiveSpectatorUi(Vector2 screenPosition)
        {
            if (Root == null || Root.panel == null || !_isSpectating || !IsSpectatorCardVisible || !IsHudVisible)
            {
                return false;
            }

            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(
                Root.panel,
                new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            for (VisualElement e = Root.panel.Pick(panelPos); e != null; e = e.parent)
            {
                if (e == _spectatorCard || e is Button)
                {
                    return true;
                }
            }

            return false;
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
