using UnityEngine;
using UnityEngine.InputSystem;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Third-Person capsule locomotion and combat input driver (Unity Input System).
    /// Delegates stamina, cooldowns, ammo, and noise rules to <see cref="PlayerCombatBridge"/> / <see cref="PlayerCombatState"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonCapsuleController : MonoBehaviour
    {
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private float _walkSpeed = 4.6f;
        [SerializeField] private float _sprintSpeed = 7.4f;
        [SerializeField] private float _turnSpeedDegrees = 720f;
        [SerializeField] private float _gravity = -18f;
        [SerializeField] private float _mouseAimYawSensitivity = 0.16f;

        private CharacterController _characterController;
        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _attackAction;
        private float _verticalVelocity;

        private bool _useSimulatedInput;
        private Vector2 _simulatedMoveInput;
        private bool _simulatedSprint;

        public Vector2 CurrentMoveInput { get; private set; }
        public bool IsSprinting { get; private set; }
        public Vector3 AimDirection => transform.forward;

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
            if (_combatBridge == null)
            {
                _combatBridge = GetComponent<PlayerCombatBridge>();
            }
        }

        private void OnEnable()
        {
            if (_combatBridge == null)
            {
                _combatBridge = GetComponent<PlayerCombatBridge>();
            }

            if (_inputActions == null)
            {
                return;
            }

            InputActionMap playerMap = _inputActions.FindActionMap("Player", throwIfNotFound: false);
            if (playerMap == null)
            {
                return;
            }

            _moveAction = playerMap.FindAction("Move", throwIfNotFound: false);
            _sprintAction = playerMap.FindAction("Sprint", throwIfNotFound: false);
            _attackAction = playerMap.FindAction("Attack", throwIfNotFound: false);
            playerMap.Enable();
        }

        private void OnDisable()
        {
            if (_inputActions == null)
            {
                return;
            }

            InputActionMap playerMap = _inputActions.FindActionMap("Player", throwIfNotFound: false);
            playerMap?.Disable();
        }

        public void SetSimulatedInput(Vector2 moveInput, bool sprint)
        {
            _useSimulatedInput = true;
            _simulatedMoveInput = moveInput;
            _simulatedSprint = sprint;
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

            UpdateAiming(moveInput);

            Vector3 moveDirection = ComputeCameraRelativeDirection(moveInput);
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

        private void UpdateAiming(Vector2 moveInput)
        {
            Mouse mouse = Mouse.current;
            if (!_useSimulatedInput && mouse != null && mouse.rightButton.isPressed)
            {
                float yawDelta = mouse.delta.ReadValue().x * _mouseAimYawSensitivity;
                if (Mathf.Abs(yawDelta) > 0.0001f)
                {
                    transform.Rotate(0f, yawDelta, 0f, Space.World);
                    return;
                }
            }

            if (!_useSimulatedInput && mouse != null && Camera.main != null)
            {
                Vector2 mousePos = mouse.position.ReadValue();
                if (mousePos.x >= 0f && mousePos.y >= 0f && mousePos.x <= Screen.width && mousePos.y <= Screen.height)
                {
                    Ray ray = Camera.main.ScreenPointToRay(mousePos);
                    var groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
                    if (groundPlane.Raycast(ray, out float enter) && enter > 0.1f && enter < 120f)
                    {
                        Vector3 aimPoint = ray.GetPoint(enter);
                        Vector3 flatDir = aimPoint - transform.position;
                        flatDir.y = 0f;
                        if (flatDir.sqrMagnitude > 0.15f)
                        {
                            Quaternion targetRot = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, _turnSpeedDegrees * Time.deltaTime);
                            return;
                        }
                    }
                }
            }

            Vector3 moveDir = ComputeCameraRelativeDirection(moveInput);
            if (moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, _turnSpeedDegrees * Time.deltaTime);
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
                _combatBridge.RequestAttack(transform.forward);
            }
        }

        private static Vector3 ComputeCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            Camera mainCam = Camera.main;
            Vector3 forward = mainCam != null ? mainCam.transform.forward : Vector3.forward;
            Vector3 right = mainCam != null ? mainCam.transform.right : Vector3.right;

            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 combined = (forward * input.y) + (right * input.x);
            return combined.sqrMagnitude > 1f ? combined.normalized : combined;
        }
    }
}
