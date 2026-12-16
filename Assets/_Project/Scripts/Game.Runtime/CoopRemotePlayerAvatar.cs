using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Visible 3D Survivor representation (Char_Survivor_Hub + SurvivorAppearanceRig + Animator)
    /// for remote Co-op teammates inside a Raid scene while the local player stays in First-Person.
    /// Renders grounded Downed/Dead poses (raycast-snapped, never floating) and mirrors WP_*_World + WeaponAttachmentFlags.
    /// </summary>
    public sealed class CoopRemotePlayerAvatar : MonoBehaviour
    {
        private readonly RaycastHit[] _groundHits = new RaycastHit[4];

        private ulong _clientId;
        private string _displayName = "Mitspieler";
        private SurvivorAppearanceRig _appearanceRig;
        private Animator _animator;
        private Transform _visualModelTransform;
        private Vector3 _targetPosition;
        private float _targetYawDegrees;
        private bool _hasPose;
        private bool _isDead;
        private PlayerLifeState _lifeState = PlayerLifeState.Alive;
        private byte _bleedoutPct;
        private byte _revivePct;
        private byte _weaponIndex;
        private WeaponAttachmentFlags _attachmentFlags;
        private string _meleeWeaponId = "melee_crowbar";
        private string _firearmWeaponId = "gun_pistol_9mm";

        private bool _hasAppliedLoadout;
        private bool _lastHasMelee;
        private bool _lastHasFirearm;
        private string _lastMeleeId = string.Empty;
        private string _lastFirearmId = string.Empty;
        private WeaponAttachmentFlags _lastAttachments;
        private byte _lastWeaponIndex = 255;

        public ulong ClientId => _clientId;
        public string DisplayName => _displayName;
        public SurvivorAppearanceRig AppearanceRig => _appearanceRig;
        public bool HasValidHumanoidAvatar => _appearanceRig != null && _appearanceRig.HasValidHumanoidAvatar;
        public bool IsDead => _isDead;
        public PlayerLifeState LifeState => _lifeState;
        public bool IsDowned => _lifeState == PlayerLifeState.Downed;
        public float BleedoutNormalized => _bleedoutPct / 255f;
        public float ReviveNormalized => _revivePct / 255f;
        public byte EquippedWeaponIndex => _weaponIndex;
        public WeaponAttachmentFlags AttachmentFlags => _attachmentFlags;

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
                _visualModelTransform = model.transform;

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
                _visualModelTransform = fallback.transform;
            }
        }

        public void ApplyReplicatedState(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            bool isDead,
            string displayName)
        {
            ApplyReplicatedState(
                worldPosition,
                yawDegrees,
                hasMelee,
                hasFirearm,
                isDead ? PlayerLifeState.Dead : PlayerLifeState.Alive,
                bleedoutPct: 0,
                revivePct: 0,
                weaponIndex: hasFirearm ? (byte)1 : (byte)0,
                attachments: WeaponAttachmentFlags.None,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_pistol_9mm",
                displayName: displayName);
        }

        public void ApplyReplicatedState(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            PlayerLifeState lifeState,
            byte bleedoutPct,
            byte revivePct,
            byte weaponIndex,
            WeaponAttachmentFlags attachments,
            string meleeWeaponId,
            string firearmWeaponId,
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
            _lifeState = lifeState;
            _bleedoutPct = bleedoutPct;
            _revivePct = revivePct;
            _weaponIndex = weaponIndex;
            _attachmentFlags = attachments;
            _meleeWeaponId = string.IsNullOrWhiteSpace(meleeWeaponId) ? "melee_crowbar" : meleeWeaponId.Trim();
            _firearmWeaponId = string.IsNullOrWhiteSpace(firearmWeaponId) ? "gun_pistol_9mm" : firearmWeaponId.Trim();
            _isDead = lifeState == PlayerLifeState.Dead;

            bool weaponDirty = !_hasAppliedLoadout ||
                               _lastHasMelee != hasMelee ||
                               _lastHasFirearm != hasFirearm ||
                               !string.Equals(_lastMeleeId, _meleeWeaponId, StringComparison.Ordinal) ||
                               !string.Equals(_lastFirearmId, _firearmWeaponId, StringComparison.Ordinal) ||
                               _lastAttachments != _attachmentFlags;

            if (_appearanceRig != null && weaponDirty)
            {
                _appearanceRig.ApplyWeaponLoadout(
                    hasMelee,
                    _meleeWeaponId,
                    hasFirearm,
                    _firearmWeaponId,
                    _attachmentFlags);
                _hasAppliedLoadout = true;
                _lastHasMelee = hasMelee;
                _lastHasFirearm = hasFirearm;
                _lastMeleeId = _meleeWeaponId;
                _lastFirearmId = _firearmWeaponId;
                _lastAttachments = _attachmentFlags;
            }

            if (_appearanceRig != null && _lastWeaponIndex != _weaponIndex)
            {
                _appearanceRig.SetHoldFirearmInHand(_weaponIndex == 1 && hasFirearm);
                _lastWeaponIndex = _weaponIndex;
            }

            UpdateLifeStatePose();
        }

        private void UpdateLifeStatePose()
        {
            transform.localScale = Vector3.one;
            bool extractedHidden = _lifeState == PlayerLifeState.Extracted;
            if (_visualModelTransform != null && _visualModelTransform.gameObject.activeSelf != !extractedHidden)
            {
                _visualModelTransform.gameObject.SetActive(!extractedHidden);
            }

            if (extractedHidden || _visualModelTransform == null)
            {
                return;
            }

            if (_lifeState == PlayerLifeState.Downed || _lifeState == PlayerLifeState.Dead)
            {
                float groundDelta = ResolveGroundOffsetY(transform.position);
                float bodyThicknessOffset = _lifeState == PlayerLifeState.Downed ? 0.16f : 0.12f;
                float pitch = _lifeState == PlayerLifeState.Downed ? 82f : 90f;
                _visualModelTransform.localPosition = new Vector3(0f, groundDelta + bodyThicknessOffset, 0f);
                _visualModelTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                if (_animator != null && _animator.enabled)
                {
                    _animator.enabled = false;
                }
            }
            else
            {
                _visualModelTransform.localPosition = Vector3.zero;
                _visualModelTransform.localRotation = Quaternion.identity;
                if (_animator != null && !_animator.enabled)
                {
                    _animator.enabled = true;
                }
            }
        }

        private float ResolveGroundOffsetY(Vector3 worldOrigin)
        {
            Vector3 probe = worldOrigin + Vector3.up * 1.25f;
            int hits = Physics.RaycastNonAlloc(probe, Vector3.down, _groundHits, 3.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = worldOrigin.y;
            bool found = false;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit hit = _groundHits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (!found || hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    found = true;
                }
            }

            return found ? (bestY - worldOrigin.y) : 0f;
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

            if (_lifeState == PlayerLifeState.Downed || _lifeState == PlayerLifeState.Dead)
            {
                UpdateLifeStatePose();
            }
        }
    }
}
