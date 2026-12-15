using UnityEngine;
using UnityEngine.InputSystem;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Minimal Sprint 0 Third-Person capsule locomotion driven by the Unity Input System.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonCapsuleController : MonoBehaviour
    {
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private float _walkSpeed = 4.5f;
        [SerializeField] private float _sprintSpeed = 7.2f;
        [SerializeField] private float _turnSpeedDegrees = 540f;
        [SerializeField] private float _gravity = -18f;

        private CharacterController _characterController;
        private InputAction _moveAction;
        private InputAction _sprintAction;
        private float _verticalVelocity;

        public Vector2 CurrentMoveInput { get; private set; }
        public bool IsSprinting { get; private set; }

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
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

        private void Update()
        {
            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            Vector2 moveInput = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
            bool sprinting = _sprintAction != null && _sprintAction.IsPressed();
            CurrentMoveInput = moveInput;
            IsSprinting = sprinting;

            Vector3 moveDirection = ComputeCameraRelativeDirection(moveInput);
            float speed = sprinting ? _sprintSpeed : _walkSpeed;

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

            if (moveDirection.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    targetRotation,
                    _turnSpeedDegrees * Time.deltaTime);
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

            Vector3 combined = forward * input.y + right * input.x;
            return combined.sqrMagnitude > 1f ? combined.normalized : combined;
        }
    }
}
