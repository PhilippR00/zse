using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit controller for the in-raid HUD (HP, Stamina, Weapon, Ammo, Noise, Infection, Extraction, Raid Timer).
    /// Pure presentation layer reading deterministic Core.Simulation states.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RaidHudController : MonoBehaviour
    {
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _rootContainer;
        private Label _fpsCounterLabel;
        private VisualElement _raidTimerCard;
        private VisualElement _controlsCard;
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
        private Label _antidoteStatusValue;
        private Label _flashlightStatusValue;

        private VisualElement _bleedingAlertBadge;
        private Label _bleedingAlertText;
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

        private Label _weaponNameValue;
        private Label _weaponCaliberPill;
        private Label _weaponFireModeBadge;
        private Label _weaponModSdBadge;
        private Label _weaponModOptBadge;
        private Label _weaponModMagBadge;
        private Label _weaponModLgtBadge;
        private Label _ammoValue;
        private Label _weaponNoiseProfileValue;
        private Label _weaponSlotHint;
        private VisualElement _crosshairReticle;
        private VisualElement _hitmarkerRing;
        private Label _meleeRangeBadge;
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
        private Label _spectatorModSdBadge;
        private Label _spectatorModOptBadge;
        private Label _spectatorModMagBadge;
        private Label _spectatorModLgtBadge;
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
        private float _hudScale = GameplaySettingsState.HudScaleStandard;
        private float _fpsSampleAccum;
        private int _fpsSampleFrames;
        private float _fpsDisplayValue;
        private float _adsCrosshairBlend01;
        private bool _meleeTargetInRange;
        private float _hitmarkerRemainingSeconds;
        private bool _hitmarkerIsKill;
        private double _timerDisplaySeconds;
        private bool _timerIsCritical;
        private int _antidoteCount;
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
        private ulong _squadLocalClientId;
        private string _lastSquadSummary = string.Empty;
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
            Label badge = flag switch
            {
                WeaponAttachmentFlags.Suppressor => _weaponModSdBadge,
                WeaponAttachmentFlags.Optic => _weaponModOptBadge,
                WeaponAttachmentFlags.ExtendedMagazine => _weaponModMagBadge,
                WeaponAttachmentFlags.TacticalLight => _weaponModLgtBadge,
                _ => null
            };
            return badge != null && !badge.ClassListContains("hidden");
        }
        public bool IsInfectionAlertVisible => _infectionAlertCard != null && !_infectionAlertCard.ClassListContains("hidden");
        public string CurrentInfectionCountdownText => _infectionCountdownValue != null ? _infectionCountdownValue.text : string.Empty;
        public bool IsExtractionVisible => _extractionCard != null && !_extractionCard.ClassListContains("hidden");
        public bool IsMeleeRangeBadgeVisible => _meleeRangeBadge != null && !_meleeRangeBadge.ClassListContains("hidden");
        public bool IsHitmarkerVisible => _hitmarkerRing != null && !_hitmarkerRing.ClassListContains("hidden");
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
            Label badge = flag switch
            {
                WeaponAttachmentFlags.Suppressor => _spectatorModSdBadge,
                WeaponAttachmentFlags.Optic => _spectatorModOptBadge,
                WeaponAttachmentFlags.ExtendedMagazine => _spectatorModMagBadge,
                WeaponAttachmentFlags.TacticalLight => _spectatorModLgtBadge,
                _ => null
            };
            return badge != null && !badge.ClassListContains("hidden");
        }

        public event Action UseAntidoteRequested;
        public event Action SpectatorShowSummaryRequested;
        public event Action SpectatorLeaveRequested;
        public event Action SpectatorHostEmergencyAbortRequested;

        /// <summary>Issue #39: Raised by the spectator card buttons (-1 = previous, +1 = next teammate).</summary>
        public event Action<int> SpectatorCycleTargetRequested;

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

            Root = null;
            _rootContainer = null;
            _lastReloadVersion = -1;
        }

        private void Update()
        {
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
                    RenderCrosshairFeedback();
                }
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
            _hitmarkerIsKill = isKill;
            _hitmarkerRemainingSeconds = Mathf.Max(0.05f, durationSeconds);
            RenderCrosshairFeedback();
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
            _hudScale = GameplaySettingsState.SnapHudScale(gameplay.HudScale);

            SetVisible(_fpsCounterLabel, _showFpsCounter);
            if (_showFpsCounter && _fpsCounterLabel != null && string.IsNullOrWhiteSpace(_fpsCounterLabel.text))
            {
                _fpsCounterLabel.text = "0 FPS";
            }

            ApplyHudScale();
            RenderCrosshairFeedback();
        }

        private void ApplyHudScale()
        {
            var scale = new StyleScale(new Scale(new Vector3(_hudScale, _hudScale, 1f)));
            ApplyCornerScale(_raidTimerCard, scale, 0f, 0f);
            ApplyCornerScale(_fpsCounterLabel, scale, 0f, 0f);
            ApplyCornerScale(_controlsCard, scale, 100f, 0f);
            ApplyCornerScale(_topCenterStack, scale, 50f, 0f);
            ApplyCornerScale(_squadStatusCard, scale, 0f, 0f);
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
        /// BUG-060: Smoothly fades and hides the hipfire crosshair reticle during ADS while keeping hitmarkers active.
        /// </summary>
        public void SetAdsCrosshairBlend(float adsBlend01)
        {
            float clamped = Mathf.Clamp01(adsBlend01);
            if (Mathf.Abs(clamped - _adsCrosshairBlend01) < 0.005f)
            {
                return;
            }

            _adsCrosshairBlend01 = clamped;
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
            _squadStatuses.Clear();
            _squadLocalClientId = localClientId;
            if (squadPoses != null)
            {
                for (int i = 0; i < squadPoses.Count && i < 4; i++)
                {
                    if (squadPoses[i].Occupied)
                    {
                        _squadStatuses.Add(squadPoses[i]);
                    }
                }
            }

            RequestRender();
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
            _combatState = new PlayerCombatState(CombatAndNoiseConfig.Default());
            _antidoteCount = 1;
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
            Render();
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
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

            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            _rootContainer = Root.Q("raid-hud-root");
            _fpsCounterLabel = Root.Q<Label>("hud-fps-counter");
            _raidTimerCard = Root.Q("raid-timer-card");
            _controlsCard = Root.Q("controls-card");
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
            _antidoteStatusValue = Root.Q<Label>("antidote-status-value");
            _flashlightStatusValue = Root.Q<Label>("flashlight-status-value");

            _bleedingAlertBadge = Root.Q("bleeding-alert-badge");
            _bleedingAlertText = Root.Q<Label>("bleeding-alert-text");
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

            _weaponNameValue = Root.Q<Label>("weapon-name-value");
            _weaponCaliberPill = Root.Q<Label>("weapon-caliber-pill");
            _weaponFireModeBadge = Root.Q<Label>("weapon-firemode-badge");
            _weaponModSdBadge = Root.Q<Label>("weapon-mod-sd-badge");
            _weaponModOptBadge = Root.Q<Label>("weapon-mod-opt-badge");
            _weaponModMagBadge = Root.Q<Label>("weapon-mod-mag-badge");
            _weaponModLgtBadge = Root.Q<Label>("weapon-mod-lgt-badge");
            _ammoValue = Root.Q<Label>("ammo-value");
            _weaponNoiseProfileValue = Root.Q<Label>("weapon-noise-profile-value");
            _weaponSlotHint = Root.Q<Label>("weapon-slot-hint");
            _crosshairReticle = Root.Q("crosshair-reticle");
            _hitmarkerRing = Root.Q("hitmarker-ring");
            _meleeRangeBadge = Root.Q<Label>("melee-range-badge");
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
            _spectatorCard = Root.Q("spectator-card");
            _spectatorLifeStatePill = Root.Q<Label>("spectator-lifestate-pill");
            _spectatorTargetName = Root.Q<Label>("spectator-target-name");
            _spectatorHpValue = Root.Q<Label>("spectator-hp-value");
            _spectatorHpBarFill = Root.Q("spectator-hp-bar-fill");
            _spectatorWeaponValue = Root.Q<Label>("spectator-weapon-value");
            _spectatorModSdBadge = Root.Q<Label>("spectator-mod-sd-badge");
            _spectatorModOptBadge = Root.Q<Label>("spectator-mod-opt-badge");
            _spectatorModMagBadge = Root.Q<Label>("spectator-mod-mag-badge");
            _spectatorModLgtBadge = Root.Q<Label>("spectator-mod-lgt-badge");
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

            Render();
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

            if (_raidTimerValue != null)
            {
                _raidTimerValue.text = FormatClock(_timerDisplaySeconds);
                _raidTimerValue.RemoveFromClassList("hud-timer-critical");
                if (_timerIsCritical)
                {
                    _raidTimerValue.AddToClassList("hud-timer-critical");
                }
            }

            if (_antidoteStatusValue != null)
            {
                _antidoteStatusValue.text = string.Format(CultureInfo.InvariantCulture, "Gegenmittel: {0}", _antidoteCount);
            }

            if (_flashlightStatusValue != null)
            {
                string mode = _isNightMode ? "NACHT" : "TAG";
                string lamp = _isFlashlightOn ? "EIN" : "AUS";
                _flashlightStatusValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · [F] Lampe {1} ({2:0}%)",
                    mode,
                    lamp,
                    _flashlightBatteryPct);
            }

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
                    _extractionCountdownValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", _extractionRemainingSeconds);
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

            SetVisible(_bleedingAlertBadge, _bleedStacks > 0);
            if (_bleedStacks > 0 && _bleedingAlertText != null)
            {
                _bleedingAlertText.text = _bleedStacks >= 2
                    ? "SCHWERE BLUTUNG · [B] VERBAND"
                    : "BLUTUNG · [B] VERBAND";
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

                if (_weaponNameValue != null)
                {
                    _weaponNameValue.text = _combatState.GetActiveWeaponDisplayName();
                }

                WeaponStatsSnapshot activeWeaponStats = _combatState.GetWeaponStatsSnapshot(_combatState.ActiveSlot);
                bool showFirearmDetails = _combatState.ActiveSlot == ActiveWeaponSlot.Firearm && _combatState.HasFirearm;
                WeaponAttachmentFlags equippedMods = showFirearmDetails
                    ? _combatState.ActiveFirearmAttachments
                    : WeaponAttachmentFlags.None;

                if (_weaponCaliberPill != null)
                {
                    _weaponCaliberPill.text = showFirearmDetails
                        ? WeaponUiFormatter.GetCaliberLabel(_combatState.ActiveAmmoItemId)
                        : "NAHKAMPF";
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
                        _weaponFireModeBadge.text = _combatState.CanToggleFireMode ? $"{badge} [X]" : badge;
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

                SetVisible(_weaponModSdBadge, (equippedMods & WeaponAttachmentFlags.Suppressor) != 0);
                SetVisible(_weaponModOptBadge, (equippedMods & WeaponAttachmentFlags.Optic) != 0);
                SetVisible(_weaponModMagBadge, (equippedMods & WeaponAttachmentFlags.ExtendedMagazine) != 0);
                SetVisible(_weaponModLgtBadge, (equippedMods & WeaponAttachmentFlags.TacticalLight) != 0);

                if (_ammoValue != null)
                {
                    if (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm)
                    {
                        _ammoValue.text = _combatState.IsReloading
                            ? string.Format(CultureInfo.InvariantCulture, "NACHLADEN... {0:0.0}s", _combatState.ReloadRemainingSeconds)
                            : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", _combatState.AmmoInMagazine, _combatState.AmmoInReserve);
                    }
                    else
                    {
                        _ammoValue.text = "NAHKAMPF · LEISE";
                    }
                }

                if (_weaponNoiseProfileValue != null)
                {
                    string baseNoise = WeaponUiFormatter.FormatNoiseProfileDe(activeWeaponStats, out bool isStealthNoise);
                    if (!showFirearmDetails && _combatState.ActiveSlot == ActiveWeaponSlot.Melee)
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
                    string meleeState = _combatState.HasMeleeWeapon
                        ? $"[1] {WeaponUiFormatter.GetWeaponDisplayName(_combatState.ActiveMeleeWeaponId)}"
                        : "[1] Fäuste";
                    string gunState = _combatState.HasFirearm
                        ? $"[2] {WeaponUiFormatter.GetWeaponDisplayName(_combatState.ActiveFirearmWeaponId)}"
                        : "[2] Keine Pistole";
                    _weaponSlotHint.text = $"{meleeState}  |  {gunState}";
                }
            }

            RenderCrosshairFeedback();
            RenderCoopDownedReviveAndSquad();
            UpdateLowHpBloodOverlayVisual();
            SetVisible(_fpsCounterLabel, _showFpsCounter);
            ApplyHudScale();
        }

        /// <summary>
        /// Issue #32: Drives the fullscreen Nano Banana low-HP blood splatter &amp; vein screen-edge vignette.
        /// Keeps central sightline 100% unobstructed while making low HP (e.g. 10/100) unmistakably visceral.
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
                // Smooth steep ramp: 50% -> 0.16, 30% -> 0.50, 15% -> 0.78, 10% -> 0.88, 1% -> 0.96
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

                SetVisible(_spectatorModSdBadge, (_spectatorTargetAttachments & WeaponAttachmentFlags.Suppressor) != 0);
                SetVisible(_spectatorModOptBadge, (_spectatorTargetAttachments & WeaponAttachmentFlags.Optic) != 0);
                SetVisible(_spectatorModMagBadge, (_spectatorTargetAttachments & WeaponAttachmentFlags.ExtendedMagazine) != 0);
                SetVisible(_spectatorModLgtBadge, (_spectatorTargetAttachments & WeaponAttachmentFlags.TacticalLight) != 0);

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

            bool showSquad = _squadStatuses.Count > 1;
            SetVisible(_squadStatusCard, showSquad);
            if (showSquad && _squadStatusList != null)
            {
                _squadStatusList.Clear();
                var summaryParts = new List<string>(_squadStatuses.Count);
                for (int i = 0; i < _squadStatuses.Count; i++)
                {
                    CoopPlayerPoseNetData member = _squadStatuses[i];
                    var row = new VisualElement();
                    row.AddToClassList("squad-member-row");

                    string labelName = member.ClientId == _squadLocalClientId
                        ? $"{member.DisplayName} (DU)"
                        : member.DisplayName;
                    var nameLbl = new Label(labelName);
                    nameLbl.AddToClassList("squad-member-name");

                    var state = (PlayerLifeState)member.LifeState;
                    if (member.IsDead && state == PlayerLifeState.Alive)
                    {
                        state = PlayerLifeState.Dead;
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
                            int maxHp = member.MaxHp > 0 ? member.MaxHp : 100;
                            badgeText = string.Format(CultureInfo.InvariantCulture, "{0}/{1} HP", Math.Max(0, member.Hp), maxHp);
                            badgeClass = "squad-state-alive";
                            break;
                    }

                    var badgeLbl = new Label(badgeText);
                    badgeLbl.AddToClassList("squad-member-state");
                    badgeLbl.AddToClassList(badgeClass);

                    row.Add(nameLbl);
                    row.Add(badgeLbl);
                    _squadStatusList.Add(row);
                    summaryParts.Add($"{labelName}:{badgeText}");
                }

                _lastSquadSummary = string.Join(" | ", summaryParts);
            }
            else if (!showSquad)
            {
                _lastSquadSummary = string.Empty;
            }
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

            SetVisible(_meleeRangeBadge, _showCrosshairSetting && !_crosshairSuppressed && _meleeTargetInRange && _adsCrosshairBlend01 < 0.25f);

            // BUG-060: Hitmarker stays visible during ADS so aimed shots retain clear hit/kill feedback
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
        }

        private void HandleUseAntidoteClicked()
        {
            UseAntidoteRequested?.Invoke();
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

        private void HandleSpectatorShowSummaryClicked()
        {
            SpectatorShowSummaryRequested?.Invoke();
        }

        private void HandleSpectatorClientLeaveClicked()
        {
            SpectatorLeaveRequested?.Invoke();
        }

        private void HandleSpectatorHostAbortClicked()
        {
            SpectatorHostEmergencyAbortRequested?.Invoke();
        }

        private void HandleSpectatorPrevClicked()
        {
            SpectatorCycleTargetRequested?.Invoke(-1);
        }

        private void HandleSpectatorNextClicked()
        {
            SpectatorCycleTargetRequested?.Invoke(1);
        }

        /// <summary>Issue #39: Shows "index / count" and the prev/next buttons whenever more than one teammate is observable.</summary>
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

        /// <summary>
        /// Issue #39: True when an Input-System screen position (origin bottom-left) is over the visible spectator card
        /// or any HUD button. Global spectator clicks are ignored there so a button click is never handled twice.
        /// </summary>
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
