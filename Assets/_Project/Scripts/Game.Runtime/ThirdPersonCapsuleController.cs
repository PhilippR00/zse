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

        private bool _useSimulatedInput;
        private Vector2 _simulatedMoveInput;
        private bool _simulatedSprint;

        public Vector2 CurrentMoveInput { get; private set; }
        public bool IsSprinting { get; private set; }
        public float CurrentYawDegrees => _yawDegrees;
        public float CurrentPitchDegrees => _pitchDegrees;
        public bool IsCursorLocked => _cursorLockedForRaid;
        public bool IsInventoryOverlayOpen => _inventoryOverlayOpen;
        public float MoveSpeedMultiplier => _moveSpeedMultiplier;
        public float MouseSensitivityMultiplier => _mouseSensitivityMultiplier;
        public Vector3 AimDirection => ComputeCrosshairAimDirection();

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

            _yawDegrees = transform.eulerAngles.y;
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
        }

        public void SyncLookFromTransform()
        {
            _verticalVelocity = 0f;
            _yawDegrees = transform.eulerAngles.y;
            _pitchDegrees = _defaultPitchDegrees;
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
        }

        public void SetMouseSensitivityMultiplier(float multiplier)
        {
            _mouseSensitivityMultiplier = ControlsSettingsState.ClampMouseSensitivity(multiplier);
        }

        private void ApplySettingsFromApp(GameSettingsState settings)
        {
            if (settings?.Controls != null)
            {
                SetMouseSensitivityMultiplier(settings.Controls.MouseSensitivity);
            }
        }

        private void HandleGameSettingsChanged(GameSettingsState settings)
        {
            ApplySettingsFromApp(settings);
        }

        public void ApplyLookDelta(Vector2 deltaPixels)
        {
            float scale = _mouseSensitivityMultiplier;
            _yawDegrees = Mathf.Repeat(_yawDegrees + (deltaPixels.x * _mouseSensitivityX * scale), 360f);
            _pitchDegrees = Mathf.Clamp(_pitchDegrees - (deltaPixels.y * _mouseSensitivityY * scale), _minPitchDegrees, _maxPitchDegrees);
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
            bool wantsSprint = !uiModalBlocked && (_useSimulatedInput
                ? _simulatedSprint
                : (_sprintAction != null && _sprintAction.IsPressed()));

            bool isMoving = moveInput.sqrMagnitude > 0.01f;
            CurrentMoveInput = moveInput;

            bool actuallySprinting = _combatBridge != null
                ? _combatBridge.TickLocomotionAndTimers(Time.deltaTime, isMoving, wantsSprint)
                : (isMoving && wantsSprint);
            IsSprinting = actuallySprinting;

            // Classic over-the-shoulder WASD strafe & forward/back relative to facing yaw
            Vector3 moveDirection = ComputeFacingRelativeDirection(moveInput);
            float speed = (actuallySprinting ? _sprintSpeed : _walkSpeed) * _moveSpeedMultiplier;

            if (_characterController.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += _gravity * Time.deltaTime;
            }

            Vector3 velocity = moveDirection * speed;
            velocity.y = _verticalVelocity;
            _characterController.Move(velocity * Time.deltaTime);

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
            }

            bool attackPressed = (_attackAction != null && _attackAction.WasPressedThisFrame()) ||
                                 (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
            if (attackPressed)
            {
                _combatBridge.RequestAttack(ComputeCrosshairAimDirection());
            }
        }

        private void ApplyCameraRigRotation()
        {
            transform.rotation = Quaternion.Euler(0f, _yawDegrees, 0f);
            if (_cameraTarget != null)
            {
                _cameraTarget.localRotation = Quaternion.Euler(_pitchDegrees, 0f, 0f);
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
