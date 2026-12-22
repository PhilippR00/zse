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

        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private Transform _cameraTarget;
        [SerializeField] private float _walkSpeed = 4.6f;
        [SerializeField] private float _sprintSpeed = 7.4f;
        [SerializeField] private float _gravity = -18f;
        [SerializeField] private float _mouseSensitivityX = 0.16f;
        [SerializeField] private float _mouseSensitivityY = 0.14f;
        [SerializeField] private float _minPitchDegrees = -75f;
        [SerializeField] private float _maxPitchDegrees = 75f;
        [SerializeField] private float _defaultPitchDegrees = 0f;

        private CharacterController _characterController;
        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _attackAction;
        private float _verticalVelocity;
        private float _yawDegrees;
        private float _pitchDegrees;
        private bool _cursorLockedForRaid;
        private bool _inventoryOverlayOpen;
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
        public bool InvertYAxis => _invertYAxis;
        public float AdsSensitivityMultiplier => _adsSensitivityMultiplier;
        public InputHoldToggleMode SprintMode => _sprintMode;
        public InputHoldToggleMode CrouchMode => _crouchMode;
        public InputHoldToggleMode AdsMode => _adsMode;
        public float CameraBobIntensity => _cameraBobIntensity;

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
        public float CurrentCameraRollDegrees => _cameraRollDegrees;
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
            _yawDegrees = transform.eulerAngles.y;
        }

        private void CaptureStandingCameraPosIfNeeded()
        {
            if (!_hasCapturedStandingCameraPos && _cameraTarget != null)
            {
                _standingCameraTargetLocalPos = _cameraTarget.localPosition;
                _hasCapturedStandingCameraPos = true;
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
                    _attackAction = playerMap.FindAction("Attack", throwIfNotFound: false);
                    playerMap.Enable();
                }
            }

            if (!_useSimulatedInput && !Application.isBatchMode)
            {
                SetCursorLock(true);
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
        }

        public void SyncLookFromTransform()
        {
            _verticalVelocity = 0f;
            _yawDegrees = transform.eulerAngles.y;
            _pitchDegrees = _defaultPitchDegrees;
            ResetCameraKick();
            ApplyCameraRigRotation();
        }

        public void TeleportTo(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController != null)
            {
                bool wasEnabled = _characterController.enabled;
                _characterController.enabled = false;
                transform.SetPositionAndRotation(worldPosition, worldRotation);
                _verticalVelocity = 0f;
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
            ResetCameraKick();
            ResetExternalKnockback();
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
            _cameraLifeState = lifeState;
            if (lifeState != PlayerLifeState.Alive)
            {
                ResetCameraKick();
            }

            float capsuleCenterH = CapsuleCenterHeightAboveFeet;
            Vector3 targetPos = _standingCameraTargetLocalPos;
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

            _cameraTarget.localRotation = Quaternion.Euler(targetPitchOverride, 0f, _cameraRollDegrees);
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
                if (_sprintMode == InputHoldToggleMode.Hold) _sprintToggleActive = false;
                if (_crouchMode == InputHoldToggleMode.Hold) _crouchToggleActive = false;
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

        public void SetInventoryOverlayOpen(bool isOpen)
        {
            _inventoryOverlayOpen = isOpen;
            if (isOpen)
            {
                SetCursorLock(false);
            }
            else if (enabled && !_useSimulatedInput && !Application.isBatchMode)
            {
                SetCursorLock(true);
            }
        }

        private void Update()
        {
            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            bool uiModalBlocked = _inventoryOverlayOpen ||
                                  AlphaBugReportController.IsAnyModalOpenOrCapturing ||
                                  AlphaBugReportController.DidConsumeEscapeThisFrame;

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
            if (!_useSimulatedInput && !uiModalBlocked)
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
            }

            if (uiModalBlocked)
            {
                _crouchToggleActive = false;
                _isCrouching = false;
                _sprintToggleActive = false;
            }
            else if (_crouchMode == InputHoldToggleMode.Toggle)
            {
                if (crouchPressedThisFrame)
                {
                    _crouchToggleActive = !_crouchToggleActive;
                }

                if (sprintPressedThisFrame)
                {
                    _crouchToggleActive = false;
                }

                _isCrouching = _crouchToggleActive;
            }
            else
            {
                _crouchToggleActive = false;
                _isCrouching = crouchHeld;
            }

            bool wantsSprint;
            if (uiModalBlocked || _isCrouching)
            {
                _sprintToggleActive = false;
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

            bool wasSprinting = IsSprinting;
            CurrentMoveInput = moveInput;
            IsSprintRequested = isMoving && wantsSprint;

            bool actuallySprinting = _combatBridge != null
                ? _combatBridge.TickLocomotionAndTimers(Time.deltaTime, isMoving, wantsSprint)
                : (isMoving && wantsSprint);
            if (_sprintMode == InputHoldToggleMode.Toggle && wasSprinting && !actuallySprinting)
            {
                _sprintToggleActive = false;
            }

            IsSprinting = actuallySprinting;

            // Classic over-the-shoulder WASD strafe & forward/back relative to facing yaw
            float dt = Time.deltaTime;
            Vector3 moveDirection = ComputeFacingRelativeDirection(moveInput);
            float crouchSpeedMul = (_combatBridge != null && _combatBridge.CombatState != null && _combatBridge.CombatState.ProgressionModifiers != null)
                ? _combatBridge.CombatState.ProgressionModifiers.CrouchSpeedMultiplier
                : 1.0f;
            float postureSpeedMul = _isCrouching ? (0.60f * crouchSpeedMul) : 1.0f;
            float slowMul = (_combatBridge != null && _combatBridge.CombatState != null)
                ? _combatBridge.CombatState.ActiveMoveSlowMultiplier
                : 1.0f;
            float speed = (actuallySprinting ? _sprintSpeed : _walkSpeed) * _moveSpeedMultiplier * postureSpeedMul * slowMul;

            if (_characterController.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += _gravity * dt;
            }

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
            _characterController.Move(displacement);

            UpdateAliveCameraPostureAndBob(Time.deltaTime, isMoving, actuallySprinting);
            UpdateCameraKickSpring(Time.deltaTime);

            if (!_useSimulatedInput && !uiModalBlocked && !consumedClickForRelock)
            {
                HandleCombatInputs();
            }
        }

        private bool HandleCursorLockAndMouseLook()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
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
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame)
                {
                    _combatBridge.RequestSwitchWeapon(ActiveWeaponSlot.Melee);
                }
                else if (kb.digit2Key.wasPressedThisFrame)
                {
                    _combatBridge.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
                }

                if (kb.rKey.wasPressedThisFrame)
                {
                    _combatBridge.RequestReload();
                }

                if (kb.xKey.wasPressedThisFrame)
                {
                    _combatBridge.RequestCycleFireMode();
                }
            }

            bool attackPressed = (_attackAction != null && _attackAction.WasPressedThisFrame()) ||
                                 (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            bool attackHeld = (_attackAction != null && _attackAction.IsPressed()) ||
                              (Mouse.current != null && Mouse.current.leftButton.isPressed);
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

            if (isMoving && _cameraBobIntensity > 0.001f)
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

            _cameraTarget.localPosition = _standingCameraTargetLocalPos + new Vector3(0f, _crouchCameraOffsetY + _currentCameraBobOffsetY, 0f);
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
                        _cameraRollDegrees + _cameraKickOffset.z);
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
            _cursorLockedForRaid = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
