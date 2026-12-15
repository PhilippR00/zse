using UnityEngine;
using UnityEngine.InputSystem;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Over-the-shoulder Third-Person character controller with mouse-orbiting camera rig,
    /// centered crosshair aiming, and Input System combat actions.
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
        [SerializeField] private float _mouseSensitivityY = 0.12f;
        [SerializeField] private float _minPitchDegrees = -28f;
        [SerializeField] private float _maxPitchDegrees = 45f;

        private CharacterController _characterController;
        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _attackAction;
        private float _verticalVelocity;
        private float _yawDegrees;
        private float _pitchDegrees = 8f;
        private bool _cursorLockedForRaid;

        private bool _useSimulatedInput;
        private Vector2 _simulatedMoveInput;
        private bool _simulatedSprint;

        public Vector2 CurrentMoveInput { get; private set; }
        public bool IsSprinting { get; private set; }
        public float CurrentYawDegrees => _yawDegrees;
        public float CurrentPitchDegrees => _pitchDegrees;
        public bool IsCursorLocked => _cursorLockedForRaid;
        public Vector3 AimDirection => ComputeCrosshairAimDirection();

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
        }

        private void OnDisable()
        {
            SetCursorLock(false);

            if (_inputActions != null)
            {
                InputActionMap playerMap = _inputActions.FindActionMap("Player", throwIfNotFound: false);
                playerMap?.Disable();
            }
        }

        public void SyncLookFromTransform()
        {
            _yawDegrees = transform.eulerAngles.y;
            _pitchDegrees = 8f;
            ApplyCameraRigRotation();
        }

        public void ApplyLookDelta(Vector2 deltaPixels)
        {
            _yawDegrees = Mathf.Repeat(_yawDegrees + (deltaPixels.x * _mouseSensitivityX), 360f);
            _pitchDegrees = Mathf.Clamp(_pitchDegrees - (deltaPixels.y * _mouseSensitivityY), _minPitchDegrees, _maxPitchDegrees);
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

        private void Update()
        {
            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            if (!_useSimulatedInput)
            {
                HandleCursorLockAndMouseLook();
            }

            Vector2 moveInput = _useSimulatedInput
                ? _simulatedMoveInput
                : (_moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero);
            bool wantsSprint = _useSimulatedInput
                ? _simulatedSprint
                : (_sprintAction != null && _sprintAction.IsPressed());

            bool isMoving = moveInput.sqrMagnitude > 0.01f;
            CurrentMoveInput = moveInput;

            bool actuallySprinting = _combatBridge != null
                ? _combatBridge.TickLocomotionAndTimers(Time.deltaTime, isMoving, wantsSprint)
                : (isMoving && wantsSprint);
            IsSprinting = actuallySprinting;

            // Classic over-the-shoulder WASD strafe & forward/back relative to facing yaw
            Vector3 moveDirection = ComputeFacingRelativeDirection(moveInput);
            float speed = actuallySprinting ? _sprintSpeed : _walkSpeed;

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

            if (!_useSimulatedInput)
            {
                HandleCombatInputs();
            }
        }

        private void HandleCursorLockAndMouseLook()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(false);
                return;
            }

            if (mouse == null)
            {
                return;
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
                }

                return;
            }

            Vector2 lookDelta = mouse.delta.ReadValue();
            if (lookDelta.sqrMagnitude > 0.0001f)
            {
                ApplyLookDelta(lookDelta);
            }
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
            Vector3 muzzleOrigin = transform.position + (Vector3.up * 1.25f);
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                return transform.forward;
            }

            Ray centerRay = mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 aimPoint = centerRay.origin + (centerRay.direction * 40f);

            RaycastHit[] hits = Physics.RaycastAll(centerRay, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                if (hitTransform == transform || hitTransform.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].distance < bestDist && hits[i].distance > 0.8f)
                {
                    bestDist = hits[i].distance;
                    aimPoint = hits[i].point;
                }
            }

            Vector3 dir = aimPoint - muzzleOrigin;
            if (dir.sqrMagnitude < 0.01f)
            {
                return transform.forward;
            }

            return dir.normalized;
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
