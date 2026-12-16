using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Visible 3D Survivor representation (Char_Survivor_Hub + SurvivorAppearanceRig + Animator)
    /// for remote Co-op teammates inside a Raid scene while the local player stays in First-Person.
    /// </summary>
    public sealed class CoopRemotePlayerAvatar : MonoBehaviour
    {
        private ulong _clientId;
        private string _displayName = "Mitspieler";
        private SurvivorAppearanceRig _appearanceRig;
        private Animator _animator;
        private Vector3 _targetPosition;
        private float _targetYawDegrees;
        private bool _hasPose;
        private bool _isDead;

        public ulong ClientId => _clientId;
        public string DisplayName => _displayName;
        public SurvivorAppearanceRig AppearanceRig => _appearanceRig;
        public bool HasValidHumanoidAvatar => _appearanceRig != null && _appearanceRig.HasValidHumanoidAvatar;
        public bool IsDead => _isDead;

        public void Initialize(
            ulong clientId,
            string displayName,
            GameObject survivorPrefabOrModel,
            RuntimeAnimatorController animatorController)
        {
            _clientId = clientId;
            _displayName = string.IsNullOrWhiteSpace(displayName) ? $"Spieler {clientId}" : displayName.Trim();
            gameObject.name = $"CoopTeammate_{clientId}_{_displayName}";

            if (survivorPrefabOrModel != null)
            {
                GameObject model = Instantiate(survivorPrefabOrModel, transform);
                model.name = "Char_Survivor_CoopAvatar";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                // Disable any colliders on remote avatar visual so local player raycasts/movement never snag
                Collider[] cols = model.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    cols[i].enabled = false;
                }

                _animator = model.GetComponent<Animator>() ?? model.GetComponentInChildren<Animator>(true);
                if (_animator != null)
                {
                    if (animatorController != null && _animator.runtimeAnimatorController == null)
                    {
                        _animator.runtimeAnimatorController = animatorController;
                    }

                    _animator.applyRootMotion = false;
                    _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

                _appearanceRig = model.GetComponent<SurvivorAppearanceRig>() ?? model.AddComponent<SurvivorAppearanceRig>();
                _appearanceRig.AutoResolveReferencesIfNeeded();
                _appearanceRig.ConfigureAnimator();
            }
            else
            {
                // Graceful fallback silhouette if prefab not assigned in a lightweight unit scene
                GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                fallback.name = "CoopTeammateFallback";
                fallback.transform.SetParent(transform, false);
                fallback.transform.localPosition = new Vector3(0f, 0.9f, 0f);
                Collider col = fallback.GetComponent<Collider>();
                if (col != null) Destroy(col);
            }
        }

        private bool _hasAppliedLoadout;
        private bool _lastHasMelee;
        private bool _lastHasFirearm;

        public void ApplyReplicatedState(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            bool isDead,
            string displayName)
        {
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                _displayName = displayName.Trim();
            }

            if (!_hasPose)
            {
                transform.position = worldPosition;
                transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                _hasPose = true;
            }

            _targetPosition = worldPosition;
            _targetYawDegrees = yawDegrees;

            if (_appearanceRig != null && (!_hasAppliedLoadout || _lastHasMelee != hasMelee || _lastHasFirearm != hasFirearm))
            {
                _appearanceRig.ApplyLoadout(new LoadoutSelection(hasMelee, hasFirearm, hasFirearm ? 24 : 0, false));
                _hasAppliedLoadout = true;
                _lastHasMelee = hasMelee;
                _lastHasFirearm = hasFirearm;
            }

            if (isDead != _isDead)
            {
                _isDead = isDead;
                transform.localScale = _isDead ? new Vector3(1f, 0.35f, 1f) : Vector3.one;
            }
        }

        private void Update()
        {
            if (!_hasPose)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-14f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, _targetPosition, blend);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _targetYawDegrees, 0f), blend);
        }
    }
}
