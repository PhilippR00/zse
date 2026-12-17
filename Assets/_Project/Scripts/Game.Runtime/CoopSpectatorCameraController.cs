using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Collision-safe 3rd-person follow camera for Co-op Spectator mode (Host and Clients).
    /// Zero GC in LateUpdate, cleanly suppresses FP weapon viewmodels and local flashlight while active,
    /// cycles targets on [Q]/[E] or mouse clicks, and restores camera/Cinemachine state on exit.
    /// </summary>
    public sealed class CoopSpectatorCameraController : MonoBehaviour
    {
        [SerializeField] private float _followDistance = 3.25f;
        [SerializeField] private float _shoulderOffsetX = 0.45f;
        [SerializeField] private float _heightOffset = 1.65f;
        [SerializeField] private float _positionDampSpeed = 12f;
        [SerializeField] private float _rotationDampSpeed = 14f;
        [SerializeField] private float _wallClearanceMeters = 0.25f;

        private readonly RaycastHit[] _collisionHits = new RaycastHit[6];

        private Camera _mainCamera;
        private CinemachineBrain _cinemachineBrain;
        private bool _hadBrainEnabledBeforeSpectate;
        private PlayerCombatBridge _combatBridge;
        private GameObject _suppressedWeaponPivot;
        private bool _wasWeaponPivotActive = true;

        private bool _isSpectating;
        private bool _hasInitializedPose;
        private Transform _targetTransform;
        private Vector3 _fallbackTargetPos;
        private float _fallbackTargetYaw;

        public bool IsSpectating => _isSpectating;
        public Transform ObservedTargetTransform => _targetTransform;

        public event Action<int> CycleTargetRequested;

        public void BindSceneReferences(Camera mainCamera, PlayerCombatBridge combatBridge)
        {
            if (mainCamera != null)
            {
                _mainCamera = mainCamera;
                _cinemachineBrain = mainCamera.GetComponent<CinemachineBrain>();
            }

            if (combatBridge != null)
            {
                _combatBridge = combatBridge;
            }
        }

        public void EnterSpectatorMode(Transform targetTransform, Vector3 fallbackPos, float fallbackYaw = 0f)
        {
            ResolveCameraAndCombatRefs();

            bool newlyEntering = !_isSpectating;
            _isSpectating = true;
            _targetTransform = targetTransform;
            _fallbackTargetPos = fallbackPos;
            _fallbackTargetYaw = fallbackYaw;

            if (newlyEntering)
            {
                _hasInitializedPose = false;
                SuppressFirstPersonViewmodels(true);
                SetCinemachineSuppressed(true);
            }
        }

        public void UpdateObservedTarget(Transform targetTransform, Vector3 fallbackPos, float fallbackYaw = 0f)
        {
            _targetTransform = targetTransform;
            _fallbackTargetPos = fallbackPos;
            _fallbackTargetYaw = fallbackYaw;
        }

        public void ExitSpectatorMode()
        {
            if (!_isSpectating)
            {
                return;
            }

            _isSpectating = false;
            _targetTransform = null;
            _hasInitializedPose = false;
            SuppressFirstPersonViewmodels(false);
            SetCinemachineSuppressed(false);
        }

        private void OnDisable()
        {
            ExitSpectatorMode();
        }

        private void Update()
        {
            if (!_isSpectating)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.qKey.wasPressedThisFrame)
                {
                    CycleTargetRequested?.Invoke(-1);
                }
                else if (kb.eKey.wasPressedThisFrame)
                {
                    CycleTargetRequested?.Invoke(1);
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CycleTargetRequested?.Invoke(-1);
                }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    CycleTargetRequested?.Invoke(1);
                }
            }
        }

        private void LateUpdate()
        {
            if (!_isSpectating)
            {
                return;
            }

            ResolveCameraAndCombatRefs();
            if (_mainCamera == null)
            {
                return;
            }

            Vector3 targetPos = _targetTransform != null ? _targetTransform.position : _fallbackTargetPos;
            Quaternion targetYawRot = _targetTransform != null
                ? Quaternion.Euler(0f, _targetTransform.eulerAngles.y, 0f)
                : Quaternion.Euler(0f, _fallbackTargetYaw, 0f);

            Vector3 forward = targetYawRot * Vector3.forward;
            Vector3 right = targetYawRot * Vector3.right;
            Vector3 focusPoint = targetPos + (Vector3.up * _heightOffset);
            Vector3 desiredCamPos = focusPoint - (forward * _followDistance) + (right * _shoulderOffsetX) + (Vector3.up * 0.45f);

            Vector3 resolvedCamPos = ResolveCollisionSafeCameraPosition(focusPoint, desiredCamPos);
            Vector3 lookDir = (focusPoint + (forward * 0.6f)) - resolvedCamPos;
            Quaternion desiredRot = lookDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                : targetYawRot;

            Transform camTransform = _mainCamera.transform;
            if (!_hasInitializedPose)
            {
                camTransform.SetPositionAndRotation(resolvedCamPos, desiredRot);
                _hasInitializedPose = true;
            }
            else
            {
                float posBlend = 1f - Mathf.Exp(-_positionDampSpeed * Time.deltaTime);
                float rotBlend = 1f - Mathf.Exp(-_rotationDampSpeed * Time.deltaTime);
                camTransform.position = Vector3.Lerp(camTransform.position, resolvedCamPos, posBlend);
                camTransform.rotation = Quaternion.Slerp(camTransform.rotation, desiredRot, rotBlend);
            }
        }

        private Vector3 ResolveCollisionSafeCameraPosition(Vector3 focusPoint, Vector3 desiredCamPos)
        {
            Vector3 delta = desiredCamPos - focusPoint;
            float dist = delta.magnitude;
            if (dist < 0.05f)
            {
                return desiredCamPos;
            }

            Vector3 dir = delta / dist;
            int hits = Physics.RaycastNonAlloc(
                focusPoint,
                dir,
                _collisionHits,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float closestDist = dist;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit hit = _collisionHits[i];
                if (hit.collider == null || hit.distance <= 0.01f)
                {
                    continue;
                }

                if (_targetTransform != null && hit.collider.transform.IsChildOf(_targetTransform))
                {
                    continue;
                }

                float safeDist = Mathf.Max(0.45f, hit.distance - _wallClearanceMeters);
                if (safeDist < closestDist)
                {
                    closestDist = safeDist;
                }
            }

            return focusPoint + (dir * closestDist);
        }

        private void ResolveCameraAndCombatRefs()
        {
            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera != null)
                {
                    _cinemachineBrain = _mainCamera.GetComponent<CinemachineBrain>();
                }
            }

            if (_combatBridge == null)
            {
                _combatBridge = FindAnyObjectByType<PlayerCombatBridge>();
            }
        }

        private void SuppressFirstPersonViewmodels(bool suppress)
        {
            if (suppress)
            {
                if (_combatBridge != null)
                {
                    if (_combatBridge.ActiveWeaponPivot != null)
                    {
                        _suppressedWeaponPivot = _combatBridge.ActiveWeaponPivot.gameObject;
                        _wasWeaponPivotActive = _suppressedWeaponPivot.activeSelf;
                    }

                    _combatBridge.SetFirstPersonViewmodelsVisible(false);
                }
            }
            else if (_suppressedWeaponPivot != null)
            {
                if (_combatBridge != null)
                {
                    _combatBridge.SetFirstPersonViewmodelsVisible(_wasWeaponPivotActive);
                }
                else
                {
                    _suppressedWeaponPivot.SetActive(_wasWeaponPivotActive);
                }

                _suppressedWeaponPivot = null;
            }
        }

        private void SetCinemachineSuppressed(bool suppress)
        {
            if (_cinemachineBrain == null && _mainCamera != null)
            {
                _cinemachineBrain = _mainCamera.GetComponent<CinemachineBrain>();
            }

            if (_cinemachineBrain == null)
            {
                return;
            }

            if (suppress)
            {
                _hadBrainEnabledBeforeSpectate = _cinemachineBrain.enabled;
                _cinemachineBrain.enabled = false;
            }
            else if (_hadBrainEnabledBeforeSpectate)
            {
                _cinemachineBrain.enabled = true;
            }
        }
    }
}
