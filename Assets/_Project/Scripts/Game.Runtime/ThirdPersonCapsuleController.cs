using System;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;
using UnityEngine.InputSystem;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// First-Person character controller with mouse-look camera rig, centered crosshair aiming,
    /// and Input System combat actions. Class name/GUID retained for scene serialization compatibility.
    /// Delegates stamina, cooldowns, ammo, and noise rules to <see cref="PlayerCombatBridge"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonCapsuleController : MonoBehaviour
    {
        private const float MaxFirstPersonNearClipPlane = 0.08f;
        private const float CameraKickSpringFrequency = 18f;
        private const float CameraKickMinPitchDegrees = -8f;
        private const float CameraKickMaxPitchDegrees = 6f;
        private const float CameraKickMaxAbsYawDegrees = 4f;
        private const float CameraKickMaxAbsRollDegrees = 4.5f;
        private const float CameraKickSettleThresholdSq = 0.000001f;
        private const float ExternalKnockbackDurationSeconds = 0.18f;
        private const float MaxExternalKnockbackMeters = 6.0f;
        private const float JumpCoyoteTimeSeconds = 0.10f;
        private const float JumpBufferTimeSeconds = 0.12f;
        private const float GroundedStickVelocity = -2f;
        private const float CrouchHeightReductionMeters = 0.52f;
        private const float LandingCameraKickBasePitchDegrees = 1.6f;
        private const int CursorLockDeltaIgnoreFrames = 4;
        private const int SpawnDeltaIgnoreFrames = 8;
        private const float SpawnDeltaIgnoreSeconds = 0.25f;

        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private Transform _cameraTarget;
        [SerializeField] private float _walkSpeed = 4.6f;
        [SerializeField] private float _sprintSpeed = 7.4f;
        [SerializeField] private float _jumpHeight = 1.15f;
        [SerializeField] private float _gravity = -18f;
        [SerializeField] private float _mouseSensitivityX = 0.16f;
        [SerializeField] private float _mouseSensitivityY = 0.14f;
        [SerializeField] private float _minPitchDegrees = -75f;
        [SerializeField] private float _maxPitchDegrees = 75f;
        [SerializeField] private float _defaultPitchDegrees = 0f;

        private CharacterController _characterController;
        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _attackAction;
        private float _verticalVelocity;
        private bool _simulatedJumpRequested;
        private float _coyoteTimeRemaining;
        private float _jumpBufferRemaining;
        private bool _wasGroundedLastFrame;
        private bool _hasGroundedSample;
        private bool _suppressNextLandingEvent = true;
        private float _peakAirborneFallSpeedMps;
        private bool _isAirborne;
        private float _standingCapsuleHeight = 2.0f;
        private Vector3 _standingCapsuleCenter;
        private bool _hasCapturedStandingCapsuleGeometry;
        private readonly Collider[] _headroomOverlapBuffer = new Collider[24];
        private float _yawDegrees;
        private float _pitchDegrees;
        private bool _cursorLockedForRaid;
        private int _ignoreMouseLookFrames;
        private float _ignoreMouseLookUntilUnscaledTime;
        private bool _inventoryOverlayOpen;
        private int _lastEscapeConsumedFrame = -1;
        private float _moveSpeedMultiplier = 1.0f;
        private float _mouseSensitivityMultiplier = ControlsSettingsState.DefaultMouseSensitivity;
        private Vector3 _standingCameraTargetLocalPos;
        private bool _hasCapturedStandingCameraPos;
        private float _cameraRollDegrees;
        private PlayerLifeState _cameraLifeState = PlayerLifeState.Alive;

        private bool _useSimulatedInput;
        private Vector2 _simulatedMoveInput;
        private bool _simulatedSprint;
        private bool _invertYAxis;
        private float _adsSensitivityMultiplier = ControlsSettingsState.DefaultAdsSensitivityMultiplier;
        private InputHoldToggleMode _sprintMode = InputHoldToggleMode.Hold;
        private InputHoldToggleMode _crouchMode = InputHoldToggleMode.Hold;
        private InputHoldToggleMode _adsMode = InputHoldToggleMode.Hold;
        private InputHoldToggleMode _leanMode = InputHoldToggleMode.Hold;
        private readonly PlayerLeanState _leanState = new PlayerLeanState();
        private readonly RaycastHit[] _leanWallHits = new RaycastHit[16];
        private bool _isItemUseActive;
        private float _lastWeaponScrollSwitchTime;
        private bool _isSpectatorModeActive;
        private bool _hasInteractableTargetInRange;
        private bool _interactionTriggeredByEThisFrame;
        private bool _isSprintCancelRequestedThisFrame;
        private bool _hasLeanInputOverride;
        private bool? _leanQHeldOverride;
        private bool? _leanQPressedOverride;
        private bool? _leanEHeldOverride;
        private bool? _leanEPressedOverride;
        private bool? _leanEReleasedOverride;
        private bool _sprintToggleActive;
        private bool _crouchToggleActive;
        private bool _isCrouching;
        private float _crouchCameraOffsetY;
        private float _cameraBobIntensity = GameplaySettingsState.DefaultCameraBobIntensity;
        private float _cameraBobPhase;
        private float _currentCameraBobOffsetY;
        private Vector3 _cameraKickOffset;
        private Vector3 _cameraKickVelocity;
        private Vector3 _externalKnockbackVelocity;
        private float _externalKnockbackRemainingSeconds;

        public Vector2 CurrentMoveInput { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsCrouching => _isCrouching;
        public bool IsGrounded => _hasGroundedSample
            ? !_isAirborne
            : (_characterController != null && _characterController.isGrounded);
        public bool IsAirborne => _isAirborne;
        public float VerticalVelocity => _verticalVelocity;
        public float JumpHeight => _jumpHeight;
        public bool InvertYAxis => _invertYAxis;
        public float AdsSensitivityMultiplier => _adsSensitivityMultiplier;
        public InputHoldToggleMode SprintMode => _sprintMode;
        public InputHoldToggleMode CrouchMode => _crouchMode;
        public InputHoldToggleMode AdsMode => _adsMode;
        public InputHoldToggleMode LeanMode => _leanMode;
        public PlayerLeanState LeanState => _leanState;
        public float CurrentLeanNormalized => _leanState.EffectiveLean;
        public sbyte QuantizedLeanNormalized => _leanState.QuantizedNetworkValue;
        public bool IsLeaning => _leanState.IsLeaning;
        public bool IsItemUseActive => _isItemUseActive;
        public bool IsSprintCancelRequestedThisFrame => _isSprintCancelRequestedThisFrame;
        public bool SuppressFireThisFrame { get; set; }
        public float CameraBobIntensity => _cameraBobIntensity;

        public event Action<ItemUseCancelReason> ItemUseCancelRequested;

        public void SetItemUseActive(bool isUsingItem)
        {
            _isItemUseActive = isUsingItem;
            if (!isUsingItem)
            {
                _isSprintCancelRequestedThisFrame = false;
            }
        }

        public void SetSpectatorModeActive(bool isSpectating)
        {
            _isSpectatorModeActive = isSpectating;
            if (isSpectating)
            {
                _leanState.Reset();
            }
        }

        public void SetInteractableTargetInRange(bool hasTarget)
        {
            _hasInteractableTargetInRange = hasTarget;
        }

        public void NotifyInteractionTriggeredByEThisFrame()
        {
            _interactionTriggeredByEThisFrame = true;
        }

        public void SetLeanInputOverrideForTests(bool? qHeld, bool? qPressed, bool? eHeld, bool? ePressed, bool? eReleased)
        {
            _hasLeanInputOverride = qHeld.HasValue || qPressed.HasValue || eHeld.HasValue || ePressed.HasValue || eReleased.HasValue;
            _leanQHeldOverride = qHeld;
            _leanQPressedOverride = qPressed;
            _leanEHeldOverride = eHeld;
            _leanEPressedOverride = ePressed;
            _leanEReleasedOverride = eReleased;
        }

        public void ClearLeanInputOverrideForTests()
        {
            _hasLeanInputOverride = false;
            _leanQHeldOverride = null;
            _leanQPressedOverride = null;
            _leanEHeldOverride = null;
            _leanEPressedOverride = null;
            _leanEReleasedOverride = null;
        }

        public void StepLeanForTests(float dt)
        {
            bool uiModalBlocked = _inventoryOverlayOpen ||
                                  AlphaBugReportController.IsAnyModalOpenOrCapturing ||
                                  AlphaBugReportController.DidConsumeEscapeThisFrame;
            bool isAlive = _cameraLifeState == PlayerLifeState.Alive;
            StepLean(dt, uiModalBlocked, isAlive, wantsSprint: false, jumpedThisFrame: false);
            ApplyAliveCameraTargetLocalPosition();
            ApplyCameraRigRotation();
        }

        /// <summary>Issue #38: Raw local sprint request (moving + sprint held), sent to the Host as Co-op intent.</summary>
        public bool IsSprintRequested { get; private set; }
        public float CurrentYawDegrees => _yawDegrees;
        public float CurrentPitchDegrees => _pitchDegrees;
        public bool IsCursorLocked => _cursorLockedForRaid;
        public bool IsInventoryOverlayOpen => _inventoryOverlayOpen;
        public float MoveSpeedMultiplier => _moveSpeedMultiplier;
        public float MouseSensitivityMultiplier => _mouseSensitivityMultiplier;
        public Vector3 AimDirection => ComputeCrosshairAimDirection();
        public PlayerLifeState CameraLifeState => _cameraLifeState;
        public float CurrentCameraRollDegrees => _cameraLifeState == PlayerLifeState.Alive
            ? (_cameraRollDegrees + _cameraKickOffset.z + _leanState.RollDegrees)
            : _cameraRollDegrees;
        public Vector3 CurrentCameraKickEuler => _cameraKickOffset;
        public Vector3 CurrentCameraTargetLocalPosition => _cameraTarget != null ? _cameraTarget.localPosition : Vector3.zero;

        /// <summary>
        /// BUG-051: Exact vertical offset from the player's foot sole to the CharacterController transform pivot.
        /// </summary>
        public float CapsuleCenterHeightAboveFeet
        {
            get
            {
                CharacterController cc = _characterController != null ? _characterController : GetComponent<CharacterController>();
                if (cc != null)
                {
                    return Mathf.Max(0f, (cc.height * 0.5f) + cc.skinWidth - cc.center.y);
                }

                return 1.08f;
            }
        }

        /// <summary>
        /// BUG-051: World position at the player's feet (ground contact level), used consistently
        /// for Co-op pose replication, Remote Avatars, Spectator camera, Loot/Drop/Revive RPCs.
        /// </summary>
        public Vector3 FootWorldPosition => transform.position - (Vector3.up * CapsuleCenterHeightAboveFeet);

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
            if (_combatBridge == null)
            {
                _combatBridge = GetComponent<PlayerCombatBridge>();
            }

            if (_cameraTarget == null)
            {
                _cameraTarget = transform.Find("CameraTarget");
            }

            CaptureStandingCameraPosIfNeeded();
            CaptureStandingCapsuleGeometryIfNeeded();
            _yawDegrees = transform.eulerAngles.y;
            _pitchDegrees = Mathf.Clamp(_defaultPitchDegrees, _minPitchDegrees, _maxPitchDegrees);
        }

        private void CaptureStandingCameraPosIfNeeded()
        {
            if (!_hasCapturedStandingCameraPos && _cameraTarget != null)
            {
                _standingCameraTargetLocalPos = _cameraTarget.localPosition;
                _hasCapturedStandingCameraPos = true;
            }
        }

        private void CaptureStandingCapsuleGeometryIfNeeded()
        {
            if (!_hasCapturedStandingCapsuleGeometry && _characterController != null)
            {
                _standingCapsuleHeight = Mathf.Max(0.2f, _characterController.height);
                _standingCapsuleCenter = _characterController.center;
                _hasCapturedStandingCapsuleGeometry = true;
            }
        }

        private void OnEnable()
        {
            if (_combatBridge == null)
            {
                _combatBridge = GetComponent<PlayerCombatBridge>();
            }

            if (_cameraTarget == null)
            {
                _cameraTarget = transform.Find("CameraTarget");
            }

            _yawDegrees = transform.eulerAngles.y;
            ApplyCameraRigRotation();
            EnsureFirstPersonCinemachineAlignment(invalidatePreviousState: true);

            if (_inputActions != null)
            {
                InputActionMap playerMap = _inputActions.FindActionMap("Player", throwIfNotFound: false);
                if (playerMap != null)
                {
                    _moveAction = playerMap.FindAction("Move", throwIfNotFound: false);
                    _sprintAction = playerMap.FindAction("Sprint", throwIfNotFound: false);
                    _jumpAction = playerMap.FindAction("Jump", throwIfNotFound: false);
                    _attackAction = playerMap.FindAction("Attack", throwIfNotFound: false);
                    playerMap.Enable();
                }
            }

            if (!_useSimulatedInput && !Application.isBatchMode)
            {
                bool modalBlocksLock = _inventoryOverlayOpen || AlphaBugReportController.IsAnyModalOpenOrCapturing;
                SetCursorLock(!modalBlocksLock);
            }

            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
                app.SettingsChanged += HandleGameSettingsChanged;
                ApplySettingsFromApp(app.GameSettings);
            }
        }

        private void OnDisable()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
            }

            SetCursorLock(false);

            if (_inputActions != null)
            {
                InputActionMap playerMap = _inputActions.FindActionMap("Player", throwIfNotFound: false);
                playerMap?.Disable();
            }

            ResetExternalKnockback();
            ResetJumpAndAirborneState(resetGroundSample: true, suppressNextLanding: true);
            ResetTransientInteractionAndLeanState();
        }

        public void SyncLookFromTransform()
        {
            _verticalVelocity = 0f;
            float cleanYaw = Mathf.Repeat(transform.eulerAngles.y, 360f);
            transform.rotation = Quaternion.Euler(0f, cleanYaw, 0f);
            _yawDegrees = cleanYaw;
            _pitchDegrees = Mathf.Clamp(_defaultPitchDegrees, _minPitchDegrees, _maxPitchDegrees);
            ArmMouseLookDeltaGuard(SpawnDeltaIgnoreFrames, SpawnDeltaIgnoreSeconds);
            ResetCameraKick();
            ApplyCameraRigRotation();
        }

        /// <summary>
        /// Issue #153: Forces eye-level horizon pitch (0°) and arms the mouse-delta spike guard on raid spawn.
        /// </summary>
        public void ResetLookToHorizon()
        {
            _pitchDegrees = Mathf.Clamp(0f, _minPitchDegrees, _maxPitchDegrees);
            _cameraRollDegrees = 0f;
            float cleanYaw = Mathf.Repeat(transform.eulerAngles.y, 360f);
            _yawDegrees = cleanYaw;
            transform.rotation = Quaternion.Euler(0f, cleanYaw, 0f);
            ArmMouseLookDeltaGuard(SpawnDeltaIgnoreFrames, SpawnDeltaIgnoreSeconds);
            ResetCameraKick();
            ApplyCameraRigRotation();
        }

        public bool IsMouseLookDeltaGuardActive => _ignoreMouseLookFrames > 0 || Time.unscaledTime < _ignoreMouseLookUntilUnscaledTime;

        private void ArmMouseLookDeltaGuard(int frames, float minSeconds = 0f)
        {
            if (frames > _ignoreMouseLookFrames)
            {
                _ignoreMouseLookFrames = frames;
            }

            if (minSeconds > 0f)
            {
                float deadline = Time.unscaledTime + minSeconds;
                if (deadline > _ignoreMouseLookUntilUnscaledTime)
                {
                    _ignoreMouseLookUntilUnscaledTime = deadline;
                }
            }
        }

        public void TeleportTo(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController != null)
            {
                CaptureStandingCapsuleGeometryIfNeeded();
                bool wasEnabled = _characterController.enabled;
                _characterController.enabled = false;
                transform.SetPositionAndRotation(worldPosition, worldRotation);
                _verticalVelocity = 0f;
                ApplyCapsulePosture(crouching: false);
                _characterController.enabled = wasEnabled;
            }
            else
            {
                transform.SetPositionAndRotation(worldPosition, worldRotation);
                _verticalVelocity = 0f;
            }

            SyncLookFromTransform();
            _sprintToggleActive = false;
            _crouchToggleActive = false;
            _isCrouching = false;
            _crouchCameraOffsetY = 0f;
            _currentCameraBobOffsetY = 0f;
            _cameraBobPhase = 0f;
            ResetJumpAndAirborneState(resetGroundSample: true, suppressNextLanding: true);
            ResetCameraKick();
            ResetExternalKnockback();
            ResetTransientInteractionAndLeanState();
            ApplyLifeStateCameraPose(PlayerLifeState.Alive, 0f, immediate: true);
            EnsureFirstPersonCinemachineAlignment(invalidatePreviousState: true);
        }

        /// <summary>
        /// Issue #34: Lowers and tilts the First-Person camera rig cleanly onto the ground while Downed or Dead
        /// so a downed/dead player never visually remains standing upright at full eye height.
        /// </summary>
        public void ApplyLifeStateCameraPose(PlayerLifeState lifeState, float deltaTime, bool immediate = false)
        {
            if (_cameraTarget == null)
            {
                _cameraTarget = transform.Find("CameraTarget");
            }

            if (_cameraTarget == null)
            {
                _cameraLifeState = lifeState;
                return;
            }

            CaptureStandingCameraPosIfNeeded();
            bool wasAlive = _cameraLifeState == PlayerLifeState.Alive;
            _cameraLifeState = lifeState;
            if (lifeState != PlayerLifeState.Alive)
            {
                _leanState.Reset();
                ResetCameraKick();
                if (wasAlive || _coyoteTimeRemaining > 0f || _jumpBufferRemaining > 0f || _isAirborne || _simulatedJumpRequested)
                {
                    ResetJumpAndAirborneState(resetGroundSample: false, suppressNextLanding: false);
                }
            }

            float capsuleCenterH = CapsuleCenterHeightAboveFeet;
            Vector3 targetPos = lifeState == PlayerLifeState.Alive
                ? new Vector3(
                    _standingCameraTargetLocalPos.x + _leanState.LateralOffsetMeters,
                    _standingCameraTargetLocalPos.y + _crouchCameraOffsetY + _currentCameraBobOffsetY,
                    _standingCameraTargetLocalPos.z)
                : _standingCameraTargetLocalPos;
            float targetRoll = 0f;
            float targetPitchOverride = _pitchDegrees;

            if (lifeState == PlayerLifeState.Downed)
            {
                // Lie close to the ground (~0.34m above feet) with a clear Dutch roll and slight upward tilt
                float downedLocalY = -capsuleCenterH + 0.34f;
                targetPos = new Vector3(
                    _standingCameraTargetLocalPos.x,
                    Mathf.Min(_standingCameraTargetLocalPos.y - 0.85f, downedLocalY),
                    _standingCameraTargetLocalPos.z);
                targetRoll = 24f;
                targetPitchOverride = Mathf.Clamp(_pitchDegrees, -25f, 12f);
            }
            else if (lifeState == PlayerLifeState.Dead)
            {
                // Collapsed flat on the ground (~0.16m above feet) with heavy roll
                float deadLocalY = -capsuleCenterH + 0.16f;
                targetPos = new Vector3(
                    _standingCameraTargetLocalPos.x,
                    Mathf.Min(_standingCameraTargetLocalPos.y - 1.05f, deadLocalY),
                    _standingCameraTargetLocalPos.z);
                targetRoll = 62f;
                targetPitchOverride = -10f;
            }

            if (immediate || deltaTime <= 0f)
            {
                _cameraTarget.localPosition = targetPos;
                _cameraRollDegrees = targetRoll;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-7.5f * Mathf.Max(0.0001f, deltaTime));
                _cameraTarget.localPosition = Vector3.Lerp(_cameraTarget.localPosition, targetPos, alpha);
                _cameraRollDegrees = Mathf.Lerp(_cameraRollDegrees, targetRoll, alpha);
            }

            if (lifeState == PlayerLifeState.Alive)
            {
                ApplyCameraRigRotation();
            }
            else
            {
                _cameraTarget.localRotation = Quaternion.Euler(targetPitchOverride, 0f, _cameraRollDegrees);
            }
        }

        public void SetMouseSensitivityMultiplier(float multiplier)
        {
            _mouseSensitivityMultiplier = ControlsSettingsState.ClampMouseSensitivity(multiplier);
        }

        public void ApplyControlsAndGameplaySettings(GameSettingsState settings)
        {
            if (settings == null)
            {
                return;
            }

            if (settings.Controls != null)
            {
                SetMouseSensitivityMultiplier(settings.Controls.MouseSensitivity);
                _adsSensitivityMultiplier = ControlsSettingsState.ClampAdsSensitivity(settings.Controls.AdsSensitivityMultiplier);
                _invertYAxis = settings.Controls.InvertYAxis;
                _sprintMode = settings.Controls.SprintMode;
                _crouchMode = settings.Controls.CrouchMode;
                _adsMode = settings.Controls.AdsMode;
                _leanMode = settings.Controls.LeanMode;
                if (_sprintMode == InputHoldToggleMode.Hold) _sprintToggleActive = false;
                if (_crouchMode == InputHoldToggleMode.Hold) _crouchToggleActive = false;
                if (_leanMode == InputHoldToggleMode.Hold) _leanState.Reset();
            }

            if (settings.Gameplay != null)
            {
                _cameraBobIntensity = GameplaySettingsState.ClampCameraBob(settings.Gameplay.CameraBobIntensity);
                if (_cameraBobIntensity <= 0.001f && HasActiveCameraKick())
                {
                    ResetCameraKick();
                    ApplyCameraRigRotation();
                }
            }
        }

        private void ApplySettingsFromApp(GameSettingsState settings)
        {
            ApplyControlsAndGameplaySettings(settings);
        }

        private void HandleGameSettingsChanged(GameSettingsState settings)
        {
            ApplySettingsFromApp(settings);
        }

        public void ApplyLookDelta(Vector2 deltaPixels)
        {
            float adsFactor = 1.0f;
            if (_combatBridge != null)
            {
                if (_combatBridge.IsAimingDownSights)
                {
                    adsFactor = _adsSensitivityMultiplier;
                }

                if (_combatBridge.AdsBlend01 > 0.01f)
                {
                    adsFactor *= _combatBridge.ActiveAdsZoomSensitivityScale;
                }
            }

            float scale = _mouseSensitivityMultiplier * adsFactor;
            float ySign = _invertYAxis ? 1f : -1f;
            _yawDegrees = Mathf.Repeat(_yawDegrees + (deltaPixels.x * _mouseSensitivityX * scale), 360f);
            _pitchDegrees = Mathf.Clamp(_pitchDegrees + (ySign * deltaPixels.y * _mouseSensitivityY * scale), _minPitchDegrees, _maxPitchDegrees);
            ApplyCameraRigRotation();
        }

        /// <summary>
        /// Applies a zero-GC spring-damped camera kick on the Cinemachine tracking target's local rotation.
        /// Respects <see cref="GameplaySettingsState.CameraBobIntensity"/> (disabled at 0 for motion comfort).
        /// </summary>
        public void AddCameraKick(float pitchDegrees, float yawDegrees, float rollDegrees)
        {
            if (_cameraLifeState != PlayerLifeState.Alive || _cameraBobIntensity <= 0.001f)
            {
                return;
            }

            float intensity = _cameraBobIntensity;
            _cameraKickOffset.x = Mathf.Clamp(
                _cameraKickOffset.x + (pitchDegrees * intensity),
                CameraKickMinPitchDegrees,
                CameraKickMaxPitchDegrees);
            _cameraKickOffset.y = Mathf.Clamp(
                _cameraKickOffset.y + (yawDegrees * intensity),
                -CameraKickMaxAbsYawDegrees,
                CameraKickMaxAbsYawDegrees);
            _cameraKickOffset.z = Mathf.Clamp(
                _cameraKickOffset.z + (rollDegrees * intensity),
                -CameraKickMaxAbsRollDegrees,
                CameraKickMaxAbsRollDegrees);
            _cameraKickVelocity = Vector3.zero;
            ApplyCameraRigRotation();
        }

        public void SetSimulatedInput(Vector2 moveInput, bool sprint)
        {
            _useSimulatedInput = true;
            _simulatedMoveInput = moveInput;
            _simulatedSprint = sprint;
            SetCursorLock(false);
        }

        public void ClearSimulatedInput()
        {
            _useSimulatedInput = false;
            _simulatedMoveInput = Vector2.zero;
            _simulatedSprint = false;
            _simulatedJumpRequested = false;
        }

        public void RequestSimulatedJump()
        {
            _simulatedJumpRequested = true;
        }

        public void SetMoveSpeedMultiplier(float multiplier)
        {
            _moveSpeedMultiplier = Mathf.Clamp(multiplier, 0.5f, 1.25f);
        }

        public void ApplyExternalKnockback(Vector3 horizontalImpulse)
        {
            if (float.IsNaN(horizontalImpulse.x) || float.IsInfinity(horizontalImpulse.x) ||
                float.IsNaN(horizontalImpulse.z) || float.IsInfinity(horizontalImpulse.z))
            {
                return;
            }

            Vector3 flat = new Vector3(horizontalImpulse.x, 0f, horizontalImpulse.z);
            float mag = flat.magnitude;
            if (mag < 0.01f)
            {
                return;
            }

            if (mag > MaxExternalKnockbackMeters)
            {
                flat *= MaxExternalKnockbackMeters / mag;
            }

            // Linear decay from v0 to 0 over ExternalKnockbackDurationSeconds yields total distance == flat.
            _externalKnockbackVelocity = flat * (2f / ExternalKnockbackDurationSeconds);
            _externalKnockbackRemainingSeconds = ExternalKnockbackDurationSeconds;
        }

        private void ResetExternalKnockback()
        {
            _externalKnockbackVelocity = Vector3.zero;
            _externalKnockbackRemainingSeconds = 0f;
        }

        public void NotifyEscapeConsumedThisFrame()
        {
            _lastEscapeConsumedFrame = Time.frameCount;
        }

        public void SetInventoryOverlayOpen(bool isOpen)
        {
            _inventoryOverlayOpen = isOpen;
            if (isOpen)
            {
                SetCursorLock(false);
            }
            else
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.escapeKey != null && kb.escapeKey.wasPressedThisFrame)
                {
                    _lastEscapeConsumedFrame = Time.frameCount;
                }

                if (enabled && !_useSimulatedInput && !Application.isBatchMode && !AlphaBugReportController.IsAnyModalOpenOrCapturing)
                {
                    SetCursorLock(true);
                }
            }
        }

        private void Update()
        {
            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            _isSprintCancelRequestedThisFrame = false;

            bool uiModalBlocked = _inventoryOverlayOpen ||
                                  AlphaBugReportController.IsAnyModalOpenOrCapturing ||
                                  AlphaBugReportController.DidConsumeEscapeThisFrame;
            bool isAlive = _cameraLifeState == PlayerLifeState.Alive;
            bool isAdsActive = _combatBridge != null && _combatBridge.IsAimingDownSights;

            bool consumedClickForRelock = false;
            if (!_useSimulatedInput && !uiModalBlocked)
            {
                consumedClickForRelock = HandleCursorLockAndMouseLook();
            }

            Vector2 moveInput = uiModalBlocked
                ? Vector2.zero
                : (_useSimulatedInput
                    ? _simulatedMoveInput
                    : (_moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero));

            bool isMoving = moveInput.sqrMagnitude > 0.01f;
            bool crouchPressedThisFrame = false;
            bool crouchHeld = false;
            bool sprintPressedThisFrame = false;
            bool sprintHeld = false;
            bool jumpPressedThisFrame = _simulatedJumpRequested;
            _simulatedJumpRequested = false;
            if (!_useSimulatedInput && !uiModalBlocked && isAlive)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    crouchPressedThisFrame = kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame;
                    crouchHeld = kb.leftCtrlKey.isPressed || kb.cKey.isPressed;
                }

                if (_sprintAction != null)
                {
                    sprintPressedThisFrame = _sprintAction.WasPressedThisFrame();
                    sprintHeld = _sprintAction.IsPressed();
                }

                if ((_jumpAction != null && _jumpAction.WasPressedThisFrame()) ||
                    (kb != null && kb.spaceKey.wasPressedThisFrame))
                {
                    jumpPressedThisFrame = true;
                }
            }

            if (uiModalBlocked || !isAlive || ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive))
            {
                jumpPressedThisFrame = false;
                _jumpBufferRemaining = 0f;
                if (uiModalBlocked || !isAlive)
                {
                    _coyoteTimeRemaining = 0f;
                }
            }

            bool desiredCrouch;
            if (uiModalBlocked)
            {
                _crouchToggleActive = false;
                desiredCrouch = false;
                _sprintToggleActive = false;
            }
            else if (_crouchMode == InputHoldToggleMode.Toggle)
            {
                if (crouchPressedThisFrame)
                {
                    _crouchToggleActive = !_crouchToggleActive;
                }

                if (sprintPressedThisFrame && !isAdsActive && !_isItemUseActive)
                {
                    _crouchToggleActive = false;
                }

                desiredCrouch = _crouchToggleActive;
            }
            else
            {
                _crouchToggleActive = false;
                desiredCrouch = crouchHeld;
            }

            // Prevent standing up directly into a low ceiling; remain crouched until headroom clears.
            _isCrouching = desiredCrouch || (_isCrouching && !HasStandingHeadroom());
            ApplyCapsulePosture(_isCrouching);

            bool rawSprintPressedOrHeld = sprintPressedThisFrame || sprintHeld || (_useSimulatedInput && _simulatedSprint);
            if (_isItemUseActive && !uiModalBlocked && isAlive)
            {
                ItemUseCancelDecision sprintCancelDecision = ItemUseMovementRules.EvaluateCancelInput(
                    isUsingItem: true,
                    isMoving: isMoving,
                    sprintPressedOrHeld: rawSprintPressedOrHeld,
                    firePressedThisFrame: false,
                    weaponSwitchPressedThisFrame: false);
                if (sprintCancelDecision.ShouldCancel && sprintCancelDecision.Reason == ItemUseCancelReason.Sprint)
                {
                    _isSprintCancelRequestedThisFrame = true;
                    ItemUseCancelRequested?.Invoke(ItemUseCancelReason.Sprint);
                }
            }

            bool wantsSprint;
            if (uiModalBlocked || _isCrouching || isAdsActive || _isItemUseActive)
            {
                if (!isAdsActive)
                {
                    _sprintToggleActive = false;
                }

                wantsSprint = false;
            }
            else if (_useSimulatedInput)
            {
                wantsSprint = _simulatedSprint;
            }
            else if (_sprintMode == InputHoldToggleMode.Toggle)
            {
                if (sprintPressedThisFrame)
                {
                    _sprintToggleActive = !_sprintToggleActive;
                }

                if (!isMoving)
                {
                    _sprintToggleActive = false;
                }

                wantsSprint = _sprintToggleActive;
            }
            else
            {
                _sprintToggleActive = false;
                wantsSprint = sprintHeld;
            }

            float dt = Time.deltaTime;
            bool groundedBeforeMove = _characterController.isGrounded;
            if (isAlive && !uiModalBlocked)
            {
                if (groundedBeforeMove)
                {
                    _coyoteTimeRemaining = JumpCoyoteTimeSeconds;
                }
                else if (_coyoteTimeRemaining > 0f)
                {
                    _coyoteTimeRemaining = Mathf.Max(0f, _coyoteTimeRemaining - dt);
                }

                if (jumpPressedThisFrame)
                {
                    _jumpBufferRemaining = JumpBufferTimeSeconds;
                }
                else if (_jumpBufferRemaining > 0f)
                {
                    _jumpBufferRemaining = Mathf.Max(0f, _jumpBufferRemaining - dt);
                }
            }

            bool isGroundedForTick = groundedBeforeMove && !_isAirborne;
            bool wasSprinting = IsSprinting;
            CurrentMoveInput = moveInput;
            IsSprintRequested = isMoving && wantsSprint;

            bool actuallySprinting = _combatBridge != null
                ? _combatBridge.TickLocomotionAndTimers(dt, isMoving, wantsSprint, isGroundedForTick)
                : (isMoving && wantsSprint && isGroundedForTick);
            if (_sprintMode == InputHoldToggleMode.Toggle && wasSprinting && !actuallySprinting)
            {
                _sprintToggleActive = false;
            }

            bool jumpedThisFrame = false;
            if (!uiModalBlocked && isAlive && _jumpBufferRemaining > 0f && _coyoteTimeRemaining > 0f)
            {
                bool canStandToJump = !_isCrouching || HasStandingHeadroom();
                if (!canStandToJump)
                {
                    _jumpBufferRemaining = 0f;
                }
                else
                {
                    bool allowedByCombat = _combatBridge == null || _combatBridge.TryRequestJump();
                    if (allowedByCombat)
                    {
                        if (_isCrouching)
                        {
                            _crouchToggleActive = false;
                            _isCrouching = false;
                            ApplyCapsulePosture(crouching: false);
                        }

                        _verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(_gravity) * Mathf.Max(0.1f, _jumpHeight));
                        _coyoteTimeRemaining = 0f;
                        _jumpBufferRemaining = 0f;
                        _peakAirborneFallSpeedMps = 0f;
                        _suppressNextLandingEvent = false;
                        jumpedThisFrame = true;
                        actuallySprinting = false;
                        _sprintToggleActive = false;
                    }
                    else
                    {
                        _jumpBufferRemaining = 0f;
                    }
                }
            }

            IsSprinting = actuallySprinting;

            float prevEffectiveLean = _leanState.EffectiveLean;
            StepLean(dt, uiModalBlocked, isAlive, actuallySprinting, jumpedThisFrame);

            // Classic over-the-shoulder WASD strafe & forward/back relative to facing yaw
            Vector3 moveDirection = ComputeFacingRelativeDirection(moveInput);
            float crouchSpeedMul = (_combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.ProgressionModifiers != null)
                ? _combatBridge.CombatState.ProgressionModifiers.CrouchSpeedMultiplier
                : 1.0f;
            float postureSpeedMul = _isCrouching ? (0.60f * crouchSpeedMul) : 1.0f;
            float slowMul = (_combatBridge != null && _combatBridge.CombatState != null)
                ? _combatBridge.CombatState.ActiveMoveSlowMultiplier
                : 1.0f;
            float leanSpeedMul = _leanState.MoveSpeedMultiplier;
            float itemUseSpeedMul = ItemUseMovementRules.GetMoveSpeedMultiplier(_isItemUseActive);
            float speed = (actuallySprinting ? _sprintSpeed : _walkSpeed) * _moveSpeedMultiplier * postureSpeedMul * slowMul * leanSpeedMul * itemUseSpeedMul;

            if (!jumpedThisFrame)
            {
                if (groundedBeforeMove && _verticalVelocity < 0f)
                {
                    _verticalVelocity = GroundedStickVelocity;
                }
                else
                {
                    _verticalVelocity += _gravity * dt;
                }
            }

            float preMoveVerticalVelocity = _verticalVelocity;

            Vector3 displacement = (moveDirection * speed) * dt;
            if (_externalKnockbackRemainingSeconds > 0f && dt > 0f)
            {
                float activeDt = Mathf.Min(dt, _externalKnockbackRemainingSeconds);
                float tStart = _externalKnockbackRemainingSeconds / ExternalKnockbackDurationSeconds;
                float tEnd = (_externalKnockbackRemainingSeconds - activeDt) / ExternalKnockbackDurationSeconds;
                displacement += _externalKnockbackVelocity * (0.5f * (tStart + tEnd) * activeDt);
                _externalKnockbackRemainingSeconds -= activeDt;
                if (_externalKnockbackRemainingSeconds <= 0.0001f)
                {
                    ResetExternalKnockback();
                }
            }

            displacement.y = _verticalVelocity * dt;
            CollisionFlags collisionFlags = _characterController.Move(displacement);
            if ((collisionFlags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
            {
                _verticalVelocity = 0f;
            }

            bool groundedAfterMove = _characterController.isGrounded && _verticalVelocity <= 0.01f;
            if (_hasGroundedSample && !_wasGroundedLastFrame && groundedAfterMove && !_suppressNextLandingEvent)
            {
                float impactSpeed = Mathf.Max(_peakAirborneFallSpeedMps, Mathf.Max(0f, -preMoveVerticalVelocity));
                HandlePlayerLanded(impactSpeed);
            }

            if (groundedAfterMove)
            {
                _suppressNextLandingEvent = false;
                _peakAirborneFallSpeedMps = 0f;
                if (_verticalVelocity < GroundedStickVelocity)
                {
                    _verticalVelocity = GroundedStickVelocity;
                }
            }
            else if (_verticalVelocity < 0f)
            {
                _peakAirborneFallSpeedMps = Mathf.Max(_peakAirborneFallSpeedMps, -_verticalVelocity);
            }

            _wasGroundedLastFrame = groundedAfterMove;
            _hasGroundedSample = true;
            _isAirborne = !groundedAfterMove;

            UpdateAliveCameraPostureAndBob(dt, isMoving, actuallySprinting);
            bool leanChanged = Mathf.Abs(_leanState.EffectiveLean - prevEffectiveLean) > 0.0001f;
            bool kickUpdated = HasActiveCameraKick();
            UpdateCameraKickSpring(dt);
            if (!kickUpdated && _cameraLifeState == PlayerLifeState.Alive && (leanChanged || _leanState.IsLeaning))
            {
                ApplyCameraRigRotation();
            }

            if (!_useSimulatedInput && !uiModalBlocked && !consumedClickForRelock && _cameraLifeState == PlayerLifeState.Alive)
            {
                HandleCombatInputs();
            }
            else
            {
                SuppressFireThisFrame = false;
            }
        }

        private bool HandleCursorLockAndMouseLook()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame && _lastEscapeConsumedFrame != Time.frameCount)
            {
                SetCursorLock(false);
                return false;
            }

            if (mouse == null)
            {
                return false;
            }

            // Re-lock cursor when player clicks in the game view while unlocked (except right-click drag also rotates)
            if (!_cursorLockedForRaid && !Application.isBatchMode)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 dragDelta = mouse.delta.ReadValue();
                    if (dragDelta.sqrMagnitude > 0.0001f)
                    {
                        ApplyLookDelta(dragDelta);
                    }
                }

                if (mouse.leftButton.wasPressedThisFrame && IsPointerInsideGameView(mouse))
                {
                    SetCursorLock(true);
                    return true;
                }

                return false;
            }

            if (_ignoreMouseLookFrames > 0 || Time.unscaledTime < _ignoreMouseLookUntilUnscaledTime)
            {
                if (_ignoreMouseLookFrames > 0)
                {
                    _ignoreMouseLookFrames--;
                }

                // Drain hardware delta spike during scene load / cursor-lock transition without rotating camera
                _ = mouse.delta.ReadValue();
                return false;
            }

            Vector2 lookDelta = mouse.delta.ReadValue();
            if (lookDelta.sqrMagnitude > 0.0001f)
            {
                ApplyLookDelta(lookDelta);
            }

            return false;
        }

        private void HandleCombatInputs()
        {
            if (_combatBridge == null)
            {
                SuppressFireThisFrame = false;
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool switchSlot1Pressed = kb != null && kb.digit1Key.wasPressedThisFrame;
            bool switchSlot2Pressed = kb != null && kb.digit2Key.wasPressedThisFrame;
            bool switchFistsPressed = kb != null && kb.digit3Key.wasPressedThisFrame;
            int scrollCycleDelta = 0;
            if (mouse != null && (Cursor.lockState == CursorLockMode.Locked))
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.1f && Time.unscaledTime - _lastWeaponScrollSwitchTime >= 0.08f)
                {
                    scrollCycleDelta = scrollY > 0f ? -1 : 1;
                    _lastWeaponScrollSwitchTime = Time.unscaledTime;
                }
            }

            bool weaponSwitchPressed = switchSlot1Pressed || switchSlot2Pressed || switchFistsPressed || scrollCycleDelta != 0;

            bool attackPressed = (_attackAction != null && _attackAction.WasPressedThisFrame()) ||
                                 (mouse != null && mouse.leftButton.wasPressedThisFrame);
            bool attackHeld = (_attackAction != null && _attackAction.IsPressed()) ||
                              (mouse != null && mouse.leftButton.isPressed);

            if (_isItemUseActive)
            {
                ItemUseCancelDecision cancelDecision = ItemUseMovementRules.EvaluateCancelInput(
                    isUsingItem: true,
                    isMoving: false,
                    sprintPressedOrHeld: false,
                    firePressedThisFrame: attackPressed,
                    weaponSwitchPressedThisFrame: weaponSwitchPressed);
                if (cancelDecision.ShouldCancel)
                {
                    if (cancelDecision.SuppressFireThisFrame)
                    {
                        SuppressFireThisFrame = true;
                    }

                    ItemUseCancelRequested?.Invoke(cancelDecision.Reason);
                }
            }

            if (switchSlot1Pressed)
            {
                _combatBridge.RequestSwitchWeaponSlot(0, animateDraw: true);
            }
            else if (switchSlot2Pressed)
            {
                _combatBridge.RequestSwitchWeaponSlot(1, animateDraw: true);
            }
            else if (switchFistsPressed)
            {
                _combatBridge.RequestSwitchWeaponSlot(2, animateDraw: true);
            }
            else if (scrollCycleDelta != 0)
            {
                _combatBridge.RequestCycleWeaponSlot(scrollCycleDelta, animateDraw: true);
            }

            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame)
                {
                    _combatBridge.RequestReload();
                }

                if (kb.xKey.wasPressedThisFrame)
                {
                    _combatBridge.RequestCycleFireMode();
                }
            }

            if (SuppressFireThisFrame)
            {
                SuppressFireThisFrame = false;
                attackPressed = false;
                attackHeld = false;
            }

            _combatBridge.HandleAttackInput(ComputeCrosshairAimDirection(), attackPressed, attackHeld);
        }

        private void UpdateAliveCameraPostureAndBob(float dt, bool isMoving, bool isSprinting)
        {
            if (_cameraTarget == null || _cameraLifeState != PlayerLifeState.Alive)
            {
                return;
            }

            CaptureStandingCameraPosIfNeeded();
            if (!_hasCapturedStandingCameraPos)
            {
                return;
            }

            float targetCrouchY = _isCrouching ? -0.52f : 0f;
            float alpha = 1f - Mathf.Exp(-10f * Mathf.Max(0.0001f, dt));
            _crouchCameraOffsetY = Mathf.Lerp(_crouchCameraOffsetY, targetCrouchY, alpha);
            if (Mathf.Abs(_crouchCameraOffsetY - targetCrouchY) < 0.0005f)
            {
                _crouchCameraOffsetY = targetCrouchY;
            }

            if (isMoving && !_isAirborne && _cameraBobIntensity > 0.001f)
            {
                float speed = isSprinting ? 12.0f : (_isCrouching ? 5.5f : 7.5f);
                float amp = (isSprinting ? 0.042f : (_isCrouching ? 0.012f : 0.022f)) * _cameraBobIntensity;
                _cameraBobPhase += dt * speed;
                _currentCameraBobOffsetY = Mathf.Sin(_cameraBobPhase) * amp;
            }
            else
            {
                _cameraBobPhase = 0f;
                _currentCameraBobOffsetY = Mathf.Lerp(_currentCameraBobOffsetY, 0f, alpha);
                if (Mathf.Abs(_currentCameraBobOffsetY) < 0.0005f)
                {
                    _currentCameraBobOffsetY = 0f;
                }
            }

            ApplyAliveCameraTargetLocalPosition();
        }

        private void ApplyAliveCameraTargetLocalPosition()
        {
            if (_cameraTarget == null || _cameraLifeState != PlayerLifeState.Alive)
            {
                return;
            }

            CaptureStandingCameraPosIfNeeded();
            if (!_hasCapturedStandingCameraPos)
            {
                return;
            }

            _cameraTarget.localPosition = _standingCameraTargetLocalPos + new Vector3(
                _leanState.LateralOffsetMeters,
                _crouchCameraOffsetY + _currentCameraBobOffsetY,
                0f);
        }

        private void StepLean(float dt, bool uiModalBlocked, bool isAlive, bool wantsSprint, bool jumpedThisFrame)
        {
            bool qHeld = false;
            bool qPressed = false;
            bool eHeld = false;
            bool ePressed = false;
            bool eReleased = false;

            if (_hasLeanInputOverride)
            {
                qHeld = _leanQHeldOverride ?? false;
                qPressed = _leanQPressedOverride ?? false;
                eHeld = _leanEHeldOverride ?? false;
                ePressed = _leanEPressedOverride ?? false;
                eReleased = _leanEReleasedOverride ?? false;
            }
            else if (!_useSimulatedInput && !uiModalBlocked && isAlive && !_isSpectatorModeActive)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    qHeld = kb.qKey.isPressed;
                    qPressed = kb.qKey.wasPressedThisFrame;
                    eHeld = kb.eKey.isPressed;
                    ePressed = kb.eKey.wasPressedThisFrame;
                    eReleased = kb.eKey.wasReleasedThisFrame;
                }
            }

            bool isAdsActive = _combatBridge != null && _combatBridge.IsAimingDownSights;
            bool forceReset = uiModalBlocked ||
                              !isAlive ||
                              _isSpectatorModeActive ||
                              _isItemUseActive ||
                              wantsSprint ||
                              jumpedThisFrame ||
                              _isAirborne;

            float maxAllowedLeft01 = 1f;
            float maxAllowedRight01 = 1f;
            bool shouldProbeWalls = !forceReset && (
                qHeld || eHeld || qPressed || ePressed ||
                _leanState.LeanTarget != 0 ||
                Mathf.Abs(_leanState.CurrentLean) > 0.001f ||
                _hasLeanInputOverride);
            if (shouldProbeWalls)
            {
                CaptureStandingCameraPosIfNeeded();
                Vector3 unleanedLocal = _standingCameraTargetLocalPos + new Vector3(0f, _crouchCameraOffsetY + _currentCameraBobOffsetY, 0f);
                Vector3 headCenterWorld = transform.TransformPoint(unleanedLocal);
                maxAllowedLeft01 = ComputeMaxAllowedLean01(headCenterWorld, -transform.right);
                maxAllowedRight01 = ComputeMaxAllowedLean01(headCenterWorld, transform.right);
            }

            _leanState.Step(
                dt,
                _leanMode,
                qHeld,
                qPressed,
                eHeld,
                ePressed,
                eReleased,
                isAdsActive,
                _hasInteractableTargetInRange,
                _interactionTriggeredByEThisFrame,
                forceReset,
                maxAllowedLeft01,
                maxAllowedRight01);
            _interactionTriggeredByEThisFrame = false;
        }

        private float ComputeMaxAllowedLean01(Vector3 headCenterWorld, Vector3 sideDirWorld)
        {
            float maxProbeDist = PlayerLeanState.MaxLateralOffsetMeters + PlayerLeanState.WallSafetyMarginMeters;
            int hitCount = Physics.SphereCastNonAlloc(
                headCenterWorld,
                PlayerLeanState.CollisionProbeRadiusMeters,
                sideDirWorld,
                _leanWallHits,
                maxProbeDist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float minHitDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _leanWallHits[i];
                Collider col = hit.collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform ht = col.transform;
                if (ht == transform || ht.IsChildOf(transform))
                {
                    continue;
                }

                if (hit.distance < minHitDist)
                {
                    minHitDist = hit.distance;
                }
            }

            if (minHitDist == float.MaxValue)
            {
                return 1f;
            }

            float safeDist = Mathf.Max(0f, minHitDist - PlayerLeanState.WallSafetyMarginMeters);
            return Mathf.Clamp01(safeDist / PlayerLeanState.MaxLateralOffsetMeters);
        }

        private void ResetTransientInteractionAndLeanState()
        {
            _leanState.Reset();
            _isItemUseActive = false;
            _isSpectatorModeActive = false;
            _hasInteractableTargetInRange = false;
            _interactionTriggeredByEThisFrame = false;
            _isSprintCancelRequestedThisFrame = false;
            SuppressFireThisFrame = false;
        }

        private void EnsureFirstPersonCinemachineAlignment(bool invalidatePreviousState)
        {
            if (_cameraTarget == null)
            {
                return;
            }

            CinemachineCamera[] cmCameras = FindObjectsByType<CinemachineCamera>(FindObjectsInactive.Include);
            for (int i = 0; i < cmCameras.Length; i++)
            {
                CinemachineCamera cmCam = cmCameras[i];
                if (cmCam == null || cmCam.Target.TrackingTarget != _cameraTarget)
                {
                    continue;
                }

                CinemachineFollow follow = cmCam.GetComponent<CinemachineFollow>();
                if (follow != null)
                {
                    follow.FollowOffset = Vector3.zero;
                    TrackerSettings tracker = follow.TrackerSettings;
                    tracker.BindingMode = BindingMode.LockToTarget;
                    tracker.PositionDamping = Vector3.zero;
                    tracker.AngularDampingMode = AngularDampingMode.Quaternion;
                    tracker.RotationDamping = Vector3.zero;
                    tracker.QuaternionDamping = 0f;
                    follow.TrackerSettings = tracker;
                }

                CinemachineRotationComposer composer = cmCam.GetComponent<CinemachineRotationComposer>();
                if (composer != null)
                {
                    composer.Damping = Vector2.zero;
                    composer.TargetOffset = Vector3.zero;
                    composer.CenterOnActivate = true;
                    ScreenComposerSettings composition = composer.Composition;
                    composition.ScreenPosition = Vector2.zero;
                    composition.DeadZone.Enabled = false;
                    composition.DeadZone.Size = Vector2.zero;
                    composition.HardLimits.Enabled = false;
                    composition.HardLimits.Size = Vector2.zero;
                    composition.HardLimits.Offset = Vector2.zero;
                    composer.Composition = composition;
                    composer.Lookahead.Enabled = false;
                }

                LensSettings lens = cmCam.Lens;
                if (lens.NearClipPlane <= 0f || lens.NearClipPlane > MaxFirstPersonNearClipPlane)
                {
                    lens.NearClipPlane = MaxFirstPersonNearClipPlane;
                    cmCam.Lens = lens;
                }

                if (invalidatePreviousState)
                {
                    cmCam.transform.SetPositionAndRotation(_cameraTarget.position, _cameraTarget.rotation);
                    cmCam.PreviousStateIsValid = false;
                }
            }
        }

        private void ResetJumpAndAirborneState(bool resetGroundSample, bool suppressNextLanding)
        {
            _coyoteTimeRemaining = 0f;
            _jumpBufferRemaining = 0f;
            _peakAirborneFallSpeedMps = 0f;
            _isAirborne = false;
            _simulatedJumpRequested = false;
            _verticalVelocity = 0f;
            if (resetGroundSample)
            {
                _wasGroundedLastFrame = false;
                _hasGroundedSample = false;
            }

            if (suppressNextLanding)
            {
                _suppressNextLandingEvent = true;
            }
        }

        private void HandlePlayerLanded(float impactSpeedMps)
        {
            if (_combatBridge != null)
            {
                _combatBridge.NotifyLanded(impactSpeedMps);
            }

            if (impactSpeedMps >= LegStaminaRules.MinLandNoiseImpactSpeedMps)
            {
                float speedRatio = Mathf.Clamp(
                    impactSpeedMps / LegStaminaRules.ReferenceLandImpactSpeedMps,
                    0.25f,
                    2.0f);
                // AddCameraKick enforces Alive state and CameraBobIntensity == 0 motion-comfort guard.
                AddCameraKick(LandingCameraKickBasePitchDegrees * speedRatio, 0f, 0f);
            }
        }

        private float GetTargetCapsuleHeight(bool crouching)
        {
            CaptureStandingCapsuleGeometryIfNeeded();
            if (!crouching || _characterController == null)
            {
                return _standingCapsuleHeight;
            }

            float minHeight = Mathf.Max(0.1f, (_characterController.radius * 2f) + 0.05f);
            return Mathf.Clamp(_standingCapsuleHeight - CrouchHeightReductionMeters, minHeight, _standingCapsuleHeight);
        }

        private void ApplyCapsulePosture(bool crouching)
        {
            if (_characterController == null)
            {
                return;
            }

            CaptureStandingCapsuleGeometryIfNeeded();
            float targetHeight = GetTargetCapsuleHeight(crouching);
            float standingBottomY = _standingCapsuleCenter.y - (_standingCapsuleHeight * 0.5f);
            Vector3 targetCenter = new Vector3(
                _standingCapsuleCenter.x,
                standingBottomY + (targetHeight * 0.5f),
                _standingCapsuleCenter.z);

            if (Mathf.Abs(_characterController.height - targetHeight) > 0.0001f ||
                (_characterController.center - targetCenter).sqrMagnitude > 0.000001f)
            {
                _characterController.height = targetHeight;
                _characterController.center = targetCenter;
            }
        }

        private bool HasStandingHeadroom()
        {
            if (_characterController == null)
            {
                return true;
            }

            CaptureStandingCapsuleGeometryIfNeeded();
            float scaleY = Mathf.Abs(transform.lossyScale.y);
            float scaleXZ = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z));
            if (scaleY < 0.001f) scaleY = 1f;
            if (scaleXZ < 0.001f) scaleXZ = 1f;

            float radius = Mathf.Max(0.05f, (_characterController.radius * scaleXZ) - 0.02f);
            float standingHeightWorld = Mathf.Max((radius * 2f) + 0.02f, _standingCapsuleHeight * scaleY);
            float crouchedHeightWorld = GetTargetCapsuleHeight(crouching: true) * scaleY;
            Vector3 standingCenterWorld = transform.TransformPoint(_standingCapsuleCenter);
            float halfSpan = Mathf.Max(0f, (standingHeightWorld * 0.5f) - radius);
            float topSphereY = standingCenterWorld.y + halfSpan;
            float crouchedTopWorldY = (standingCenterWorld.y - (standingHeightWorld * 0.5f)) + crouchedHeightWorld;
            float bottomSphereY = Mathf.Min(topSphereY, Mathf.Max(standingCenterWorld.y - halfSpan, crouchedTopWorldY + radius - 0.05f));

            Vector3 p0 = new Vector3(standingCenterWorld.x, bottomSphereY, standingCenterWorld.z);
            Vector3 p1 = new Vector3(standingCenterWorld.x, topSphereY, standingCenterWorld.z);

            int hitCount = Physics.OverlapCapsuleNonAlloc(
                p0,
                p1,
                radius,
                _headroomOverlapBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _headroomOverlapBuffer[i];
                if (col == null || col == _characterController)
                {
                    continue;
                }

                Transform ct = col.transform;
                if (ct == transform || ct.IsChildOf(transform))
                {
                    continue;
                }

                if (col is TerrainCollider && col.bounds.max.y <= standingCenterWorld.y)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        private bool HasActiveCameraKick()
        {
            return _cameraKickOffset.sqrMagnitude > CameraKickSettleThresholdSq ||
                   _cameraKickVelocity.sqrMagnitude > CameraKickSettleThresholdSq;
        }

        private void ResetCameraKick()
        {
            _cameraKickOffset = Vector3.zero;
            _cameraKickVelocity = Vector3.zero;
        }

        private void UpdateCameraKickSpring(float dt)
        {
            if (!HasActiveCameraKick())
            {
                return;
            }

            if (_cameraLifeState != PlayerLifeState.Alive || _cameraBobIntensity <= 0.001f)
            {
                ResetCameraKick();
                if (_cameraLifeState == PlayerLifeState.Alive)
                {
                    ApplyCameraRigRotation();
                }

                return;
            }

            if (dt <= 0f)
            {
                return;
            }

            float omega = CameraKickSpringFrequency;
            float exp = Mathf.Exp(-omega * dt);

            StepCriticallyDampedAxis(ref _cameraKickOffset.x, ref _cameraKickVelocity.x, omega, dt, exp);
            StepCriticallyDampedAxis(ref _cameraKickOffset.y, ref _cameraKickVelocity.y, omega, dt, exp);
            StepCriticallyDampedAxis(ref _cameraKickOffset.z, ref _cameraKickVelocity.z, omega, dt, exp);

            if (!HasActiveCameraKick())
            {
                ResetCameraKick();
            }

            ApplyCameraRigRotation();
        }

        private static void StepCriticallyDampedAxis(ref float x, ref float v, float omega, float dt, float exp)
        {
            float temp = (v + (omega * x)) * dt;
            v = (v - (omega * temp)) * exp;
            x = (x + temp) * exp;
        }

        private void ApplyCameraRigRotation()
        {
            transform.rotation = Quaternion.Euler(0f, _yawDegrees, 0f);
            if (_cameraTarget != null)
            {
                if (_cameraLifeState == PlayerLifeState.Alive)
                {
                    _cameraTarget.localRotation = Quaternion.Euler(
                        _pitchDegrees + _cameraKickOffset.x,
                        _cameraKickOffset.y,
                        _cameraRollDegrees + _cameraKickOffset.z + _leanState.RollDegrees);
                }
                else
                {
                    _cameraTarget.localRotation = Quaternion.Euler(_pitchDegrees, 0f, _cameraRollDegrees);
                }
            }
        }

        private Vector3 ComputeFacingRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            Vector3 forward = transform.forward;
            Vector3 right = transform.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 combined = (forward * input.y) + (right * input.x);
            return combined.sqrMagnitude > 1f ? combined.normalized : combined;
        }

        private Vector3 ComputeCrosshairAimDirection()
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                return mainCam.transform.forward;
            }

            if (_cameraTarget != null)
            {
                return _cameraTarget.forward;
            }

            return transform.forward;
        }

        private static bool IsPointerInsideGameView(Mouse mouse)
        {
            Vector2 pos = mouse.position.ReadValue();
            return pos.x >= 0f && pos.y >= 0f && pos.x <= Screen.width && pos.y <= Screen.height;
        }

        private void SetCursorLock(bool locked)
        {
            bool newlyLocked = locked && (!_cursorLockedForRaid || Cursor.lockState != CursorLockMode.Locked);
            _cursorLockedForRaid = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
            if (newlyLocked)
            {
                ArmMouseLookDeltaGuard(CursorLockDeltaIgnoreFrames);
            }
        }
    }
}
