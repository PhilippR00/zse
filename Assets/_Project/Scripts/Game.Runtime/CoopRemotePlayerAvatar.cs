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

        private int _hashSpeed;
        private int _hashMoveAnimSpeed;
        private int _hashIsAiming;
        private int _hashIsDead;
        private bool _hasAnimSpeedParam;
        private bool _hasAnimMoveSpeedParam;
        private bool _hasAnimIsAimingParam;
        private bool _hasAnimIsDeadParam;
        private float _smoothedSpeed;
        private Vector3 _lastFramePosition;
        private float _aliveGroundOffsetY;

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
        public Animator CharacterAnimator => _animator;
        public float SmoothedMoveSpeed => _smoothedSpeed;

        public bool TryComputeWorldRendererBounds(out Bounds combined)
        {
            combined = default;
            if (_visualModelTransform == null)
            {
                return false;
            }

            Renderer[] renderers = _visualModelTransform.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool any = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled) continue;
                if (!any)
                {
                    combined = renderers[i].bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            return any;
        }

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

                // BUG-056: Keep skinned submeshes visible across all animation poses (analog BUG-043)
                SkinnedMeshRenderer[] skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < skinned.Length; i++)
                {
                    if (skinned[i] != null)
                    {
                        skinned[i].updateWhenOffscreen = true;
                    }
                }

                _animator = model.GetComponent<Animator>() ?? model.GetComponentInChildren<Animator>(true);
                if (_animator != null)
                {
                    if (animatorController != null)
                    {
                        _animator.runtimeAnimatorController = animatorController;
                    }

                    _animator.applyRootMotion = false;
                    _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    CacheAnimatorParameters();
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
                _lastFramePosition = worldPosition;
                _smoothedSpeed = 0f;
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
                    if (_hasAnimIsDeadParam) _animator.SetBool(_hashIsDead, _lifeState == PlayerLifeState.Dead);
                    if (_hasAnimSpeedParam) _animator.SetFloat(_hashSpeed, 0f);
                    _animator.enabled = false;
                }
            }
            else
            {
                _visualModelTransform.localRotation = Quaternion.identity;
                if (_animator != null && !_animator.enabled)
                {
                    _animator.enabled = true;
                }

                if (_animator != null && _hasAnimIsDeadParam)
                {
                    _animator.SetBool(_hashIsDead, false);
                }

                ApplyAliveGroundContact(immediate: true);
            }
        }

        private void ApplyAliveGroundContact(bool immediate)
        {
            if (_visualModelTransform == null || _lifeState != PlayerLifeState.Alive)
            {
                return;
            }

            // BUG-051: Keep Alive avatar flush on ground/slopes & compensate if a retargeted animation clip dips boots slightly below surface.
            float groundDelta = ResolveGroundOffsetY(transform.position);
            float desiredOffset = Mathf.Abs(groundDelta) <= 0.35f ? groundDelta : 0f;
            if (TryComputeWorldRendererBounds(out Bounds wb))
            {
                float surfaceY = transform.position.y + desiredOffset;
                float currentMinWithoutOffset = wb.min.y - _visualModelTransform.localPosition.y;
                float solePenetration = surfaceY - currentMinWithoutOffset;
                if (solePenetration > 0.005f && solePenetration <= 0.35f)
                {
                    desiredOffset += solePenetration;
                }
            }

            if (immediate)
            {
                _aliveGroundOffsetY = desiredOffset;
            }
            else
            {
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                _aliveGroundOffsetY = Mathf.Lerp(_aliveGroundOffsetY, desiredOffset, 1f - Mathf.Exp(-18f * dt));
            }

            _visualModelTransform.localPosition = new Vector3(0f, _aliveGroundOffsetY, 0f);
        }

        private void CacheAnimatorParameters()
        {
            _hashSpeed = Animator.StringToHash("Speed");
            _hashMoveAnimSpeed = Animator.StringToHash("MoveAnimSpeed");
            _hashIsAiming = Animator.StringToHash("IsAiming");
            _hashIsDead = Animator.StringToHash("IsDead");
            _hasAnimSpeedParam = false;
            _hasAnimMoveSpeedParam = false;
            _hasAnimIsAimingParam = false;
            _hasAnimIsDeadParam = false;

            if (_animator == null || _animator.runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == _hashSpeed) _hasAnimSpeedParam = true;
                else if (hash == _hashMoveAnimSpeed) _hasAnimMoveSpeedParam = true;
                else if (hash == _hashIsAiming) _hasAnimIsAimingParam = true;
                else if (hash == _hashIsDead) _hasAnimIsDeadParam = true;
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
                if (hit.collider == null ||
                    hit.collider.transform.IsChildOf(transform) ||
                    hit.collider is CharacterController ||
                    hit.collider.GetComponentInParent<ThirdPersonCapsuleController>() != null)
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

            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            float blend = 1f - Mathf.Exp(-14f * dt);
            Vector3 nextPos = Vector3.Lerp(transform.position, _targetPosition, blend);
            Vector3 flatDelta = nextPos - _lastFramePosition;
            flatDelta.y = 0f;
            float instantSpeed = flatDelta.magnitude / dt;
            if (instantSpeed > 15f)
            {
                // Ignore large teleports/snaps
                instantSpeed = 0f;
            }

            transform.position = nextPos;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _targetYawDegrees, 0f), blend);
            _lastFramePosition = nextPos;

            float smoothAlpha = 1f - Mathf.Exp(-12f * dt);
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, instantSpeed, smoothAlpha);
            if (_smoothedSpeed < 0.03f && instantSpeed < 0.03f)
            {
                _smoothedSpeed = 0f;
            }

            if (_lifeState == PlayerLifeState.Downed || _lifeState == PlayerLifeState.Dead)
            {
                UpdateLifeStatePose();
            }
            else if (_lifeState == PlayerLifeState.Alive)
            {
                // BUG-056: Drive AC_Survivor_Coop humanoid locomotion & combat parameters
                if (_animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
                {
                    if (_hasAnimSpeedParam)
                    {
                        _animator.SetFloat(_hashSpeed, _smoothedSpeed);
                    }

                    if (_hasAnimMoveSpeedParam)
                    {
                        float moveAnimSpeed = _smoothedSpeed > 4.8f
                            ? Mathf.Clamp(_smoothedSpeed / 6.8f, 0.85f, 1.35f)
                            : (_smoothedSpeed > 0.25f ? Mathf.Clamp(_smoothedSpeed / 4.2f, 0.75f, 1.40f) : 1.0f);
                        _animator.SetFloat(_hashMoveAnimSpeed, moveAnimSpeed);
                    }

                    if (_hasAnimIsAimingParam)
                    {
                        bool aimingAtRest = _weaponIndex == 1 && _smoothedSpeed < 0.22f;
                        _animator.SetBool(_hashIsAiming, aimingAtRest);
                    }

                    if (_hasAnimIsDeadParam)
                    {
                        _animator.SetBool(_hashIsDead, false);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!_hasPose || _lifeState != PlayerLifeState.Alive)
            {
                return;
            }

            // Apply ground contact AFTER Animator evaluates bones so boot soles sit strictly flush on terrain!
            ApplyAliveGroundContact(immediate: false);
        }
    }
}
