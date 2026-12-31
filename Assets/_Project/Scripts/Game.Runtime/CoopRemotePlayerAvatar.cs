using System;
using System.Collections.Generic;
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
        private const float LookAtIkMaxDistanceSq = 24f * 24f;
        private const float FootIkMaxDistanceSq = 22f * 22f;
        private const float LeftHandIkMaxDistanceSq = 22f * 22f;
        private const float DeadCorpseFallDuration = 0.72f;
        private const float MaxRemoteSpineLeanRollDegrees = 16.0f;

        private readonly RaycastHit[] _groundHits = new RaycastHit[4];
        private readonly RaycastHit[] _ikFootHitsBuffer = new RaycastHit[4];
        private readonly List<Renderer> _renderersBuffer = new List<Renderer>(16);

        private int _hashSpeed;
        private int _hashMoveAnimSpeed;
        private int _hashWeaponStance;
        private int _hashIsAiming;
        private int _hashFire;
        private int _hashAttackMelee;
        private int _hashHit;
        private int _hashIsDowned;
        private int _hashIsDead;
        private int _hashLocomotionRifle;
        private int _hashAimPistol;
        private int _hashFirePistol;
        private int _hashAimRifle;
        private int _hashFireRifle;
        private int _hashMeleeSwing;
        private int _hashHitReact;
        private bool _hasAnimSpeedParam;
        private bool _hasAnimMoveSpeedParam;
        private bool _hasAnimWeaponStanceParam;
        private bool _hasAnimIsAimingParam;
        private bool _hasAnimFireParam;
        private bool _hasAnimAttackMeleeParam;
        private bool _hasAnimHitParam;
        private bool _hasAnimIsDownedParam;
        private bool _hasAnimIsDeadParam;

        private float _smoothedSpeed;
        private float _smoothedVerticalSpeed;
        private bool _isAirborne;
        private float _footIkAirborneBlend = 1f;
        private float _currentMoveAnimSpeed = 1f;
        private Vector3 _lastFramePosition;
        private float _aliveGroundOffsetY;
        private float _downedGroundOffsetY;
        private float _previousYawDegrees;
        private float _yawVelocity;
        private float _smoothedBankDegrees;
        private float _targetLeanNormalized;
        private float _smoothedLeanNormalized;
        private Transform _spineBone;
        private Transform _chestBone;
        private bool _torsoBonesResolved;
        private float _deadCorpseElapsed;
        private bool _deadCorpseSettled;
        private bool _isAiming;
        private bool _hasActionSeqSeeded;
        private byte _lastActionEventSeq;
        private SurvivorAnimatorIkRelay _ikRelay;
        private Camera _cachedMainCamera;
        private Vector3 _smoothedLookAtPos;
        private float _lookAtWeight;
        private float _smoothedPelvisOffset;
        private float _leftHandIkWeight;
        private Transform _leftHandBone;
        private Transform _leftUpperArmBone;
        private float _leftArmLength = 0.56f;
        private Vector3 _leftHandFwdLocal;
        private Vector3 _leftHandPalmLocal;
        private bool _leftHandBasisResolved;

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

        private bool _usingDualSlotPose;
        private byte _activeSlotIndex;
        private string _slot1WeaponId = string.Empty;
        private string _slot2WeaponId = string.Empty;
        private WeaponAttachmentFlags _slot1Attachments;
        private WeaponAttachmentFlags _slot2Attachments;
        private string _lastSlot1WeaponId = string.Empty;
        private string _lastSlot2WeaponId = string.Empty;
        private WeaponAttachmentFlags _lastSlot1Attachments;
        private WeaponAttachmentFlags _lastSlot2Attachments;
        private byte _lastActiveSlotIndex = 255;
        private bool _isFlashlightOn;
        private Light _flashlightSpotLight;

        private bool _hasAppliedLoadout;
        private bool _lastHasMelee;
        private bool _lastHasFirearm;
        private string _lastMeleeId = string.Empty;
        private string _lastFirearmId = string.Empty;
        private WeaponAttachmentFlags _lastAttachments;
        private byte _lastWeaponIndex = 255;
        private ZseProceduralAudio _proceduralAudio;
        private ZseCombatAndWorldVfx _cachedVfx;
        private float _remoteFootstepTimer;
        private float _barrelHeat01;
        private float _afterSmokeTimer;
        private float _lastExplicitVfxTime = -10f;
        private int _cachedFirearmPelletCount = 1;

        private MaterialPropertyBlock _callsignMpb;
        private int _callsignSlotIndex;
        private CharacterFacialExpressionController _facialController;
        private float _facialCombatPulseTimer;

        public ulong ClientId => _clientId;
        public string DisplayName => _displayName;
        public int CallsignSlotIndex => _callsignSlotIndex;
        public SurvivorAppearanceRig AppearanceRig => _appearanceRig;
        public bool HasValidHumanoidAvatar => _appearanceRig != null && _appearanceRig.HasValidHumanoidAvatar;
        public bool IsDead => _isDead;
        public PlayerLifeState LifeState => _lifeState;
        public bool IsDowned => _lifeState == PlayerLifeState.Downed;
        public float BleedoutNormalized => _bleedoutPct / 255f;
        public float ReviveNormalized => _revivePct / 255f;
        public byte EquippedWeaponIndex => _weaponIndex;
        public byte ActiveSlotIndex => _usingDualSlotPose ? _activeSlotIndex : _weaponIndex;
        public bool IsFlashlightActive => _flashlightSpotLight != null && _flashlightSpotLight.enabled;
        public WeaponAttachmentFlags AttachmentFlags => _attachmentFlags;
        public Animator CharacterAnimator => _animator;
        public bool HasActiveAnimator => _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;
        public float SmoothedMoveSpeed => _smoothedSpeed;
        public float SmoothedVerticalSpeed => _smoothedVerticalSpeed;
        public bool IsAirborne => _isAirborne;
        public float CurrentMoveAnimSpeed => _currentMoveAnimSpeed;
        public int CurrentWeaponStance => ResolveWeaponStance(_lastHasFirearm);
        public bool IsAiming => _isAiming;
        public float CurrentLeanNormalized => _smoothedLeanNormalized;
        public float LeftHandIkWeight => _leftHandIkWeight;
        public int RemoteMuzzleVfxCount { get; private set; }

        public bool TryGetMuzzleWorldPose(out Vector3 position, out Vector3 forward)
        {
            return TryGetMuzzleWorldPose(out position, out forward, out _, out _);
        }

        public bool TryGetMuzzleWorldPose(out Vector3 position, out Vector3 forward, out Vector3 right, out Vector3 up)
        {
            if (_appearanceRig != null &&
                _appearanceRig.TryGetHeldFirearmMuzzleAnchor(out Transform anchor) &&
                anchor != null)
            {
                position = anchor.position;
                Vector3 anchorFwd = anchor.forward;
                if (anchorFwd.sqrMagnitude > 0.0001f && Vector3.Dot(anchorFwd.normalized, transform.forward) > 0.2f)
                {
                    forward = anchorFwd.normalized;
                    right = anchor.right.sqrMagnitude > 0.0001f ? anchor.right.normalized : transform.right;
                    up = anchor.up.sqrMagnitude > 0.0001f ? anchor.up.normalized : transform.up;
                }
                else
                {
                    forward = transform.forward;
                    right = transform.right;
                    up = transform.up;
                }

                return true;
            }

            position = transform.position + (Vector3.up * 1.42f) + (transform.forward * 0.55f);
            forward = transform.forward;
            right = transform.right;
            up = transform.up;
            return false;
        }

        public void PlayRemoteMuzzleVfx(Vector3 aimOrImpactPoint, bool hasExplicitImpact)
        {
            if (hasExplicitImpact)
            {
                _lastExplicitVfxTime = Time.unscaledTime;
            }

            TryGetMuzzleWorldPose(out Vector3 muzzlePos, out Vector3 muzzleFwd, out Vector3 muzzleRight, out Vector3 muzzleUp);
            if (hasExplicitImpact)
            {
                Vector3 toImpact = aimOrImpactPoint - muzzlePos;
                if (toImpact.sqrMagnitude > 0.0001f)
                {
                    muzzleFwd = toImpact.normalized;
                    muzzleRight = Vector3.Cross(Vector3.up, muzzleFwd);
                    if (muzzleRight.sqrMagnitude < 0.0001f)
                    {
                        muzzleRight = transform.right;
                    }
                    else
                    {
                        muzzleRight.Normalize();
                    }

                    muzzleUp = Vector3.Cross(muzzleFwd, muzzleRight).normalized;
                }
            }

            ResolveActiveFirearmInfo(out string activeGunId, out WeaponAttachmentFlags activeGunMods);
            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(activeGunId, activeGunMods);
            _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, 0f, 1, profile.HeatPerShot, out _);

            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            if (vfx != null)
            {
                vfx.PlayMuzzleFire(new CombatMuzzleFireEvent
                {
                    MuzzlePosition = muzzlePos,
                    MuzzleForward = muzzleFwd,
                    MuzzleRight = muzzleRight,
                    MuzzleUp = muzzleUp,
                    WeaponId = activeGunId,
                    Attachments = activeGunMods,
                    PelletCount = Mathf.Max(1, _cachedFirearmPelletCount),
                    IsFirstPerson = false,
                    BarrelHeat01 = _barrelHeat01
                });
                RemoteMuzzleVfxCount++;
            }
        }

        public bool TryComputeWorldRendererBounds(out Bounds combined)
        {
            combined = default;
            if (_visualModelTransform == null)
            {
                return false;
            }

            _renderersBuffer.Clear();
            _visualModelTransform.GetComponentsInChildren(includeInactive: false, _renderersBuffer);
            bool any = false;
            for (int i = 0; i < _renderersBuffer.Count; i++)
            {
                Renderer r = _renderersBuffer[i];
                if (r == null || !r.enabled) continue;
                string rName = r.name;
                if (rName.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase) ||
                    rName.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (!any)
                {
                    combined = r.bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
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

                    _ikRelay = _animator.gameObject.GetComponent<SurvivorAnimatorIkRelay>()
                        ?? _animator.gameObject.AddComponent<SurvivorAnimatorIkRelay>();
                    _ikRelay.Bind(this);
                    ResolveTorsoBonesIfNeeded();
                }

                _appearanceRig = model.GetComponent<SurvivorAppearanceRig>() ?? model.AddComponent<SurvivorAppearanceRig>();
                _appearanceRig.AutoResolveReferencesIfNeeded();
                _appearanceRig.ConfigureAnimator();
                ConfigureLodGroupIfPresent(model);
                _facialController = model.GetComponent<CharacterFacialExpressionController>()
                    ?? model.AddComponent<CharacterFacialExpressionController>();
                _facialController.Configure(FacialExpressionRole.SurvivorViktor, model.transform, _animator, unchecked((int)_clientId));
                ZseRenderingLayers.ApplyRendererLayerMask(model.transform, ZseRenderingLayers.CharacterMask);
                ApplyCallsignSlot(CoopPlayerCallsignPalette.ResolveSlotIndex(clientId));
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
                ZseRenderingLayers.ApplyRendererLayerMask(fallback.transform, ZseRenderingLayers.CharacterMask);
            }
        }

        public void ApplyCallsignSlot(int slotIndex)
        {
            _callsignSlotIndex = ((slotIndex % CoopPlayerCallsignPalette.SlotCount) + CoopPlayerCallsignPalette.SlotCount) % CoopPlayerCallsignPalette.SlotCount;
            if (_visualModelTransform == null)
            {
                return;
            }

            if (_callsignMpb == null)
            {
                _callsignMpb = new MaterialPropertyBlock();
            }

            CoopPlayerCallsignPalette.ApplyToAvatar(_visualModelTransform, _callsignSlotIndex, _callsignMpb);
        }

        private static void ConfigureLodGroupIfPresent(GameObject model)
        {
            if (model == null ||
                model.GetComponent<LODGroup>() != null ||
                model.GetComponentInChildren<LODGroup>(includeInactive: true) != null)
            {
                return;
            }

            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(includeInactive: true);
            var lod0 = new List<Renderer>(renderers.Length);
            var lod1 = new List<Renderer>(renderers.Length);
            var lod2 = new List<Renderer>(renderers.Length);

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;

                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                }

                string name = r.name;
                if (name.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase))
                {
                    lod1.Add(r);
                }
                else if (name.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase))
                {
                    lod2.Add(r);
                }
                else if (name.EndsWith("_LOD0", StringComparison.OrdinalIgnoreCase) ||
                         IsUnderHierarchyPrefix(r.transform, model.transform, "Attach_Weapon_"))
                {
                    lod0.Add(r);
                }
            }

            if (lod0.Count > 0 && lod1.Count > 0 && lod2.Count > 0)
            {
                LODGroup lodGroup = model.AddComponent<LODGroup>();
                lodGroup.fadeMode = LODFadeMode.None;
                lodGroup.SetLODs(new[]
                {
                    new LOD(0.14f, lod0.ToArray()),
                    new LOD(0.055f, lod1.ToArray()),
                    new LOD(0.008f, lod2.ToArray())
                });
                lodGroup.RecalculateBounds();
            }
        }

        private static bool IsUnderHierarchyPrefix(Transform candidate, Transform rootStop, string prefix)
        {
            Transform cur = candidate;
            while (cur != null && cur != rootStop)
            {
                if (cur.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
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
            ApplyReplicatedState(
                worldPosition,
                yawDegrees,
                hasMelee,
                hasFirearm,
                lifeState,
                bleedoutPct,
                revivePct,
                weaponIndex,
                attachments,
                meleeWeaponId,
                firearmWeaponId,
                isAiming: false,
                actionEventSeq: 0,
                actionEventKind: 0,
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
            bool isAiming,
            byte actionEventSeq,
            byte actionEventKind,
            string displayName)
        {
            ApplyReplicatedState(
                worldPosition,
                yawDegrees,
                hasMelee,
                hasFirearm,
                lifeState,
                bleedoutPct,
                revivePct,
                weaponIndex,
                attachments,
                meleeWeaponId,
                firearmWeaponId,
                isAiming,
                actionEventSeq,
                actionEventKind,
                displayName,
                leanNormalized: (sbyte)0);
        }

        public void ApplyReplicatedPose(in CoopPlayerPoseNetData pose)
        {
            var replicatedLife = (PlayerLifeState)pose.LifeState;
            if (pose.IsDead && replicatedLife == PlayerLifeState.Alive)
            {
                replicatedLife = PlayerLifeState.Dead;
            }

            _isFlashlightOn = pose.IsFlashlightOn;

            bool hasDualSlotData =
                !string.IsNullOrEmpty(pose.Slot1WeaponId) ||
                !string.IsNullOrEmpty(pose.Slot2WeaponId) ||
                pose.Slot1AttachmentFlags != 0 ||
                pose.Slot2AttachmentFlags != 0 ||
                (!pose.HasMelee && !pose.HasFirearm);

            if (!hasDualSlotData)
            {
                _usingDualSlotPose = false;
                ApplyReplicatedState(
                    pose.Position,
                    pose.YawDegrees,
                    pose.HasMelee,
                    pose.HasFirearm,
                    replicatedLife,
                    pose.BleedoutPct,
                    pose.RevivePct,
                    pose.WeaponIndex,
                    (WeaponAttachmentFlags)pose.AttachmentFlags,
                    pose.MeleeWeaponId,
                    pose.FirearmWeaponId,
                    pose.IsAiming,
                    pose.ActionEventSeq,
                    pose.ActionEventKind,
                    pose.DisplayName,
                    pose.LeanNormalized);
                SyncFlashlightState();
                return;
            }

            _usingDualSlotPose = true;
            if (!string.IsNullOrWhiteSpace(pose.DisplayName))
            {
                _displayName = pose.DisplayName.Trim();
            }

            _targetLeanNormalized = replicatedLife == PlayerLifeState.Alive
                ? PlayerLeanState.DequantizeNetworkValue(pose.LeanNormalized)
                : 0f;

            bool firstPose = !_hasPose;
            if (firstPose)
            {
                transform.position = pose.Position;
                transform.rotation = Quaternion.Euler(0f, pose.YawDegrees, 0f);
                _lastFramePosition = pose.Position;
                _previousYawDegrees = pose.YawDegrees;
                _yawVelocity = 0f;
                _smoothedBankDegrees = 0f;
                _smoothedSpeed = 0f;
                _smoothedVerticalSpeed = 0f;
                _isAirborne = false;
                _footIkAirborneBlend = 1f;
                _currentMoveAnimSpeed = 1f;
                _hasPose = true;
            }

            PlayerLifeState prevLifeState = _lifeState;
            _targetPosition = pose.Position;
            _targetYawDegrees = pose.YawDegrees;
            _lifeState = replicatedLife;
            _bleedoutPct = pose.BleedoutPct;
            _revivePct = pose.RevivePct;
            _isDead = replicatedLife == PlayerLifeState.Dead;
            _activeSlotIndex = pose.ActiveSlotIndex <= 2 ? pose.ActiveSlotIndex : (byte)2;
            _slot1WeaponId = string.IsNullOrWhiteSpace(pose.Slot1WeaponId) ? string.Empty : pose.Slot1WeaponId.Trim();
            _slot2WeaponId = string.IsNullOrWhiteSpace(pose.Slot2WeaponId) ? string.Empty : pose.Slot2WeaponId.Trim();
            _slot1Attachments = (WeaponAttachmentFlags)pose.Slot1AttachmentFlags;
            _slot2Attachments = (WeaponAttachmentFlags)pose.Slot2AttachmentFlags;

            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            bool s1IsFirearm = !string.IsNullOrEmpty(_slot1WeaponId) && wCat.TryGetWeapon(_slot1WeaponId, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
            bool s2IsFirearm = !string.IsNullOrEmpty(_slot2WeaponId) && wCat.TryGetWeapon(_slot2WeaponId, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;
            bool hasAnyFirearm = s1IsFirearm || s2IsFirearm;
            bool hasAnyMelee = (!string.IsNullOrEmpty(_slot1WeaponId) && !s1IsFirearm) || (!string.IsNullOrEmpty(_slot2WeaponId) && !s2IsFirearm);
            bool activeIsFirearm = (_activeSlotIndex == 0 && s1IsFirearm) || (_activeSlotIndex == 1 && s2IsFirearm);

            _lastHasFirearm = hasAnyFirearm;
            _lastHasMelee = hasAnyMelee;
            _weaponIndex = _activeSlotIndex == 2 ? (byte)2 : (activeIsFirearm ? (byte)1 : (byte)0);
            _firearmWeaponId = activeIsFirearm
                ? (_activeSlotIndex == 0 ? _slot1WeaponId : _slot2WeaponId)
                : (s1IsFirearm ? _slot1WeaponId : (s2IsFirearm ? _slot2WeaponId : string.Empty));
            _attachmentFlags = activeIsFirearm
                ? (_activeSlotIndex == 0 ? _slot1Attachments : _slot2Attachments)
                : (s1IsFirearm ? _slot1Attachments : (s2IsFirearm ? _slot2Attachments : WeaponAttachmentFlags.None));
            _meleeWeaponId = ResolveActiveMeleeWeaponId();
            _isAiming = replicatedLife == PlayerLifeState.Alive && pose.IsAiming && activeIsFirearm;

            if (replicatedLife != PlayerLifeState.Dead || prevLifeState != PlayerLifeState.Dead)
            {
                _deadCorpseElapsed = 0f;
                _deadCorpseSettled = false;
            }

            bool loadoutDirty = !_hasAppliedLoadout ||
                                !string.Equals(_lastSlot1WeaponId, _slot1WeaponId, StringComparison.Ordinal) ||
                                !string.Equals(_lastSlot2WeaponId, _slot2WeaponId, StringComparison.Ordinal) ||
                                _lastSlot1Attachments != _slot1Attachments ||
                                _lastSlot2Attachments != _slot2Attachments;

            if (loadoutDirty || _lastActiveSlotIndex != _activeSlotIndex)
            {
                _cachedFirearmPelletCount = !string.IsNullOrEmpty(_firearmWeaponId) && wCat.TryGetWeapon(_firearmWeaponId, out WeaponDefinition fDef)
                    ? Mathf.Max(1, fDef.PelletCount)
                    : 1;
            }

            if (_appearanceRig != null && loadoutDirty)
            {
                _appearanceRig.ApplyDualSlotWeaponLoadout(
                    _slot1WeaponId,
                    _slot1Attachments,
                    _slot2WeaponId,
                    _slot2Attachments,
                    _activeSlotIndex);
                ZseRenderingLayers.ApplyRendererLayerMask(_visualModelTransform, ZseRenderingLayers.CharacterMask);
                _hasAppliedLoadout = true;
                _lastSlot1WeaponId = _slot1WeaponId;
                _lastSlot2WeaponId = _slot2WeaponId;
                _lastSlot1Attachments = _slot1Attachments;
                _lastSlot2Attachments = _slot2Attachments;
                _lastActiveSlotIndex = _activeSlotIndex;
                _lastWeaponIndex = _weaponIndex;
            }
            else if (_appearanceRig != null && _lastActiveSlotIndex != _activeSlotIndex)
            {
                _appearanceRig.SetHeldDualWeaponSlot(_activeSlotIndex);
                _lastActiveSlotIndex = _activeSlotIndex;
                _lastWeaponIndex = _weaponIndex;
            }

            ProcessActionEvent(pose.ActionEventSeq, pose.ActionEventKind, replicatedLife);
            UpdateLifeStatePose(lifeStateChanged: firstPose || replicatedLife != prevLifeState);
            SyncFlashlightState();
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
            bool isAiming,
            byte actionEventSeq,
            byte actionEventKind,
            string displayName,
            sbyte leanNormalized)
        {
            _usingDualSlotPose = false;
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                _displayName = displayName.Trim();
            }

            _targetLeanNormalized = lifeState == PlayerLifeState.Alive
                ? PlayerLeanState.DequantizeNetworkValue(leanNormalized)
                : 0f;

            bool firstPose = !_hasPose;
            if (firstPose)
            {
                transform.position = worldPosition;
                transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                _lastFramePosition = worldPosition;
                _previousYawDegrees = yawDegrees;
                _yawVelocity = 0f;
                _smoothedBankDegrees = 0f;
                _smoothedSpeed = 0f;
                _smoothedVerticalSpeed = 0f;
                _isAirborne = false;
                _footIkAirborneBlend = 1f;
                _currentMoveAnimSpeed = 1f;
                _hasPose = true;
            }

            PlayerLifeState prevLifeState = _lifeState;
            _targetPosition = worldPosition;
            _targetYawDegrees = yawDegrees;
            _lifeState = lifeState;
            _bleedoutPct = bleedoutPct;
            _revivePct = revivePct;
            _weaponIndex = weaponIndex;
            _attachmentFlags = attachments;
            _meleeWeaponId = weaponIndex == 2
                ? string.Empty
                : (string.IsNullOrWhiteSpace(meleeWeaponId) ? (hasMelee ? "melee_crowbar" : string.Empty) : meleeWeaponId.Trim());
            _firearmWeaponId = string.IsNullOrWhiteSpace(firearmWeaponId) ? (hasFirearm ? "gun_pistol_9mm" : string.Empty) : firearmWeaponId.Trim();
            _isDead = lifeState == PlayerLifeState.Dead;
            _isAiming = lifeState == PlayerLifeState.Alive && isAiming && _weaponIndex == 1 && hasFirearm;

            if (lifeState == PlayerLifeState.Dead && prevLifeState != PlayerLifeState.Dead)
            {
                _deadCorpseElapsed = 0f;
                _deadCorpseSettled = false;
            }
            else if (lifeState != PlayerLifeState.Dead)
            {
                _deadCorpseElapsed = 0f;
                _deadCorpseSettled = false;
            }

            bool weaponDirty = !_hasAppliedLoadout ||
                               _lastHasMelee != hasMelee ||
                               _lastHasFirearm != hasFirearm ||
                               !string.Equals(_lastMeleeId, _meleeWeaponId, StringComparison.Ordinal) ||
                               !string.Equals(_lastFirearmId, _firearmWeaponId, StringComparison.Ordinal) ||
                               _lastAttachments != _attachmentFlags;

            if (weaponDirty)
            {
                _cachedFirearmPelletCount = !string.IsNullOrEmpty(_firearmWeaponId) && WeaponCatalogConfig.Default().TryGetWeapon(_firearmWeaponId, out WeaponDefinition fDef)
                    ? Mathf.Max(1, fDef.PelletCount)
                    : 1;
            }

            if (_appearanceRig != null && weaponDirty)
            {
                _appearanceRig.ApplyWeaponLoadout(
                    hasMelee,
                    _meleeWeaponId,
                    hasFirearm,
                    _firearmWeaponId,
                    _attachmentFlags);
                ZseRenderingLayers.ApplyRendererLayerMask(_visualModelTransform, ZseRenderingLayers.CharacterMask);
                _hasAppliedLoadout = true;
                _lastHasMelee = hasMelee;
                _lastHasFirearm = hasFirearm;
                _lastMeleeId = _meleeWeaponId;
                _lastFirearmId = _firearmWeaponId;
                _lastAttachments = _attachmentFlags;
            }
            else if (_appearanceRig == null)
            {
                _lastHasMelee = hasMelee;
                _lastHasFirearm = hasFirearm;
            }

            if (_appearanceRig != null && (_lastWeaponIndex != _weaponIndex || weaponDirty))
            {
                // Unarmed [3] (weaponIndex == 2) stows BOTH weapons on back with empty hands.
                bool isUnarmed = _weaponIndex == 2;
                bool holdFirearm = !isUnarmed && _weaponIndex == 1 && hasFirearm;
                bool holdMelee = !isUnarmed && !holdFirearm && hasMelee;
                _appearanceRig.SetHeldWeaponSlots(holdMeleeInHand: holdMelee, holdFirearmInHand: holdFirearm);
                _lastWeaponIndex = _weaponIndex;
            }

            ProcessActionEvent(actionEventSeq, actionEventKind, lifeState);
            UpdateLifeStatePose(lifeStateChanged: firstPose || lifeState != prevLifeState);
            SyncFlashlightState();
        }

        private void ProcessActionEvent(byte actionEventSeq, byte actionEventKind, PlayerLifeState lifeState)
        {
            if (!_hasActionSeqSeeded)
            {
                _hasActionSeqSeeded = true;
                _lastActionEventSeq = actionEventSeq;
                return;
            }

            if (actionEventSeq == _lastActionEventSeq)
            {
                return;
            }

            _lastActionEventSeq = actionEventSeq;
            if (lifeState != PlayerLifeState.Alive)
            {
                return;
            }

            if (HasActiveAnimator)
            {
                if (actionEventKind == 1 && _hasAnimFireParam)
                {
                    _animator.SetTrigger(_hashFire);
                }
                else if (actionEventKind == 2 && _hasAnimAttackMeleeParam)
                {
                    _animator.SetTrigger(_hashAttackMelee);
                }
                else if (actionEventKind == 3 && _hasAnimHitParam)
                {
                    _animator.SetTrigger(_hashHit);
                }
            }

            // BUG-064: Play distance-attenuated Co-op teammate weapon shots & melee swings (never crowbar audio on Unarmed fists!).
            if (actionEventKind == 1)
            {
                _facialCombatPulseTimer = 0.65f;
                if ((Time.unscaledTime - _lastExplicitVfxTime) > 0.06f)
                {
                    PlayRemoteMuzzleVfx(Vector3.zero, hasExplicitImpact: false);
                }

                ResolveActiveFirearmInfo(out string gunId, out WeaponAttachmentFlags gunMods);
                bool suppressed = (gunMods & WeaponAttachmentFlags.Suppressor) != 0;
                ResolveProceduralAudio()?.PlayWorldFirearmShot(gunId, suppressed, transform.position);
            }
            else if (actionEventKind == 2)
            {
                _facialCombatPulseTimer = 0.65f;
                bool isUnarmed = _usingDualSlotPose ? _activeSlotIndex == 2 : _weaponIndex == 2;
                string swingWeaponId = isUnarmed ? string.Empty : ResolveActiveMeleeWeaponId();
                if (!isUnarmed && !string.IsNullOrEmpty(swingWeaponId))
                {
                    ResolveProceduralAudio()?.PlayWorldMeleeSwing(swingWeaponId, transform.position);
                }
            }
        }

        private bool IsHoldingFirearmNow()
        {
            if (_usingDualSlotPose)
            {
                if (_activeSlotIndex != 0 && _activeSlotIndex != 1)
                {
                    return false;
                }

                string id = _activeSlotIndex == 0 ? _slot1WeaponId : _slot2WeaponId;
                return !string.IsNullOrEmpty(id) &&
                       WeaponCatalogConfig.Default().TryGetWeapon(id, out WeaponDefinition def) &&
                       def.Slot == ActiveWeaponSlot.Firearm;
            }

            return _weaponIndex == 1 && _lastHasFirearm;
        }

        private void ResolveActiveFirearmInfo(out string firearmId, out WeaponAttachmentFlags attachments)
        {
            if (_usingDualSlotPose)
            {
                if (_activeSlotIndex == 0 && !string.IsNullOrEmpty(_slot1WeaponId))
                {
                    firearmId = _slot1WeaponId;
                    attachments = _slot1Attachments;
                    return;
                }

                if (_activeSlotIndex == 1 && !string.IsNullOrEmpty(_slot2WeaponId))
                {
                    firearmId = _slot2WeaponId;
                    attachments = _slot2Attachments;
                    return;
                }
            }

            firearmId = _firearmWeaponId;
            attachments = _attachmentFlags;
        }

        private string ResolveActiveMeleeWeaponId()
        {
            if (_usingDualSlotPose)
            {
                if (_activeSlotIndex == 0 || _activeSlotIndex == 1)
                {
                    string activeId = _activeSlotIndex == 0 ? _slot1WeaponId : _slot2WeaponId;
                    if (!string.IsNullOrEmpty(activeId) &&
                        WeaponCatalogConfig.Default().TryGetWeapon(activeId, out WeaponDefinition def) &&
                        def.Slot != ActiveWeaponSlot.Firearm)
                    {
                        return activeId;
                    }
                }

                return string.Empty;
            }

            return _weaponIndex == 2 ? string.Empty : _meleeWeaponId;
        }

        private void SyncFlashlightState()
        {
            bool shouldEnable = _isFlashlightOn && !_isDead && _lifeState != PlayerLifeState.Dead && _lifeState != PlayerLifeState.Extracted;
            if (!shouldEnable)
            {
                if (_flashlightSpotLight != null && _flashlightSpotLight.enabled)
                {
                    _flashlightSpotLight.enabled = false;
                }
                return;
            }

            if (_flashlightSpotLight == null)
            {
                var lightGo = new GameObject("RemoteFlashlightSpot");
                lightGo.transform.SetParent(transform, worldPositionStays: false);
                lightGo.transform.localPosition = new Vector3(0f, 1.52f, 0.26f);
                lightGo.transform.localRotation = Quaternion.identity;

                Light spot = lightGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = new Color(1.0f, 0.96f, 0.86f, 1.0f);
                spot.intensity = 2.2f;
                spot.range = 22f;
                spot.spotAngle = 54f;
                spot.shadows = LightShadows.None;
                spot.renderMode = LightRenderMode.ForcePixel;
                _flashlightSpotLight = spot;
            }

            if (!_flashlightSpotLight.enabled)
            {
                _flashlightSpotLight.enabled = true;
            }
        }

        private void OnDestroy()
        {
            if (_flashlightSpotLight != null)
            {
                _flashlightSpotLight.enabled = false;
                _flashlightSpotLight = null;
            }
        }

        private void UpdateLifeStatePose(bool lifeStateChanged)
        {
            if (_facialController != null)
            {
                bool isDeadNow = _lifeState == PlayerLifeState.Dead;
                bool isCombatAngry = _lifeState == PlayerLifeState.Alive && (_isAiming || _facialCombatPulseTimer > 0f);
                _facialController.SetCombatState(false, false, false, false, isCombatAngry, isDeadNow);
            }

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

            bool hasController = _animator != null && _animator.runtimeAnimatorController != null;

            if (_lifeState == PlayerLifeState.Dead)
            {
                if (hasController)
                {
                    if (!_animator.enabled) _animator.enabled = true;
                    if (HasActiveAnimator)
                    {
                        if (_hasAnimSpeedParam) _animator.SetFloat(_hashSpeed, 0f);
                        if (_hasAnimIsAimingParam) _animator.SetBool(_hashIsAiming, false);
                        if (_hasAnimIsDownedParam) _animator.SetBool(_hashIsDowned, false);
                        if (_hasAnimIsDeadParam) _animator.SetBool(_hashIsDead, true);
                    }
                }
                else
                {
                    EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                        transform,
                        _visualModelTransform,
                        null,
                        Vector3.zero,
                        DeadCorpseFallDuration,
                        DeadCorpseFallDuration,
                        _groundHits);
                }

                return;
            }

            if (_lifeState == PlayerLifeState.Downed)
            {
                if (hasController)
                {
                    if (!_animator.enabled) _animator.enabled = true;
                    if (HasActiveAnimator)
                    {
                        if (_hasAnimSpeedParam) _animator.SetFloat(_hashSpeed, 0f);
                        if (_hasAnimIsAimingParam) _animator.SetBool(_hashIsAiming, false);
                        if (_hasAnimIsDeadParam) _animator.SetBool(_hashIsDead, false);
                        if (_hasAnimIsDownedParam) _animator.SetBool(_hashIsDowned, true);
                    }

                    if (lifeStateChanged)
                    {
                        ApplyDownedGroundContact(immediate: true);
                    }
                }
                else
                {
                    float groundDelta = ResolveGroundOffsetY(transform.position);
                    _visualModelTransform.localPosition = new Vector3(0f, groundDelta + 0.16f, 0f);
                    _visualModelTransform.localRotation = Quaternion.Euler(82f, 0f, 0f);
                }

                return;
            }

            if (_animator != null && !_animator.enabled)
            {
                _animator.enabled = true;
            }

            if (HasActiveAnimator)
            {
                if (_hasAnimIsDeadParam) _animator.SetBool(_hashIsDead, false);
                if (_hasAnimIsDownedParam) _animator.SetBool(_hashIsDowned, false);
                if (_hasAnimWeaponStanceParam) _animator.SetInteger(_hashWeaponStance, ResolveWeaponStance(_lastHasFirearm));
                if (_hasAnimIsAimingParam) _animator.SetBool(_hashIsAiming, _isAiming);
            }

            _visualModelTransform.localRotation = Quaternion.Euler(0f, 0f, _smoothedBankDegrees);
            if (lifeStateChanged)
            {
                ApplyAliveGroundContact(immediate: true);
            }
        }

        private void ApplyAliveGroundContact(bool immediate)
        {
            if (_visualModelTransform == null || _lifeState != PlayerLifeState.Alive)
            {
                return;
            }

            // BUG-051: Keep Alive avatar flush on ground/slopes & compensate if a retargeted animation clip dips boots slightly below surface,
            // while never snapping airborne/jumping teammates back onto the floor.
            float groundDelta = ResolveGroundOffsetY(transform.position);
            bool airborneNow = EvaluateAirborneState(groundDelta, _smoothedVerticalSpeed);
            _isAirborne = airborneNow;

            float desiredOffset = 0f;
            if (groundDelta > 0f)
            {
                desiredOffset = groundDelta <= 0.35f ? groundDelta : 0f;
            }
            else if (!airborneNow && groundDelta >= -0.20f)
            {
                desiredOffset = groundDelta;
            }

            if (!airborneNow && TryComputeWorldRendererBounds(out Bounds wb))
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
                _footIkAirborneBlend = airborneNow ? 0f : 1f;
            }
            else
            {
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                _aliveGroundOffsetY = Mathf.Lerp(_aliveGroundOffsetY, desiredOffset, 1f - Mathf.Exp(-18f * dt));
            }

            _visualModelTransform.localPosition = new Vector3(0f, _aliveGroundOffsetY, 0f);
        }

        private static bool EvaluateAirborneState(float groundDelta, float verticalSpeed)
        {
            float heightAboveGround = -groundDelta;
            return heightAboveGround > 0.20f ||
                   (heightAboveGround > 0.05f && Mathf.Abs(verticalSpeed) > 1.25f) ||
                   verticalSpeed > 1.50f;
        }

        private void ApplyDownedGroundContact(bool immediate)
        {
            if (_visualModelTransform == null || _lifeState != PlayerLifeState.Downed)
            {
                return;
            }

            bool hasHit = EnemyCorpseGroundingHelper.SampleGroundSurface(
                transform.position,
                transform,
                _groundHits,
                out float groundY,
                out Vector3 groundNormal);
            if (!hasHit)
            {
                groundY = transform.position.y + ResolveGroundOffsetY(transform.position);
                groundNormal = Vector3.up;
            }

            Vector3 clampedNormal = Vector3.RotateTowards(Vector3.up, groundNormal, 18f * Mathf.Deg2Rad, 0f);
            Quaternion worldSlopeDelta = Quaternion.FromToRotation(Vector3.up, clampedNormal);
            _visualModelTransform.localRotation = Quaternion.Inverse(transform.rotation) * worldSlopeDelta * transform.rotation;

            float desiredOffset = Mathf.Clamp(groundY - transform.position.y, -0.45f, 0.35f);
            if (_animator != null && _animator.isHuman)
            {
                float minContactY = float.MaxValue;
                Transform lf = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform rf = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform lk = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform rk = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                if (lf != null) minContactY = Mathf.Min(minContactY, lf.position.y - 0.06f);
                if (rf != null) minContactY = Mathf.Min(minContactY, rf.position.y - 0.06f);
                if (lk != null) minContactY = Mathf.Min(minContactY, lk.position.y - 0.07f);
                if (rk != null) minContactY = Mathf.Min(minContactY, rk.position.y - 0.07f);

                if (minContactY < float.MaxValue)
                {
                    float rawMinY = minContactY - _visualModelTransform.localPosition.y;
                    desiredOffset = Mathf.Clamp(groundY - rawMinY, -0.45f, 0.35f);
                }

                if (TryComputeWorldRendererBounds(out Bounds downedWb))
                {
                    float rawBoundsMinY = downedWb.min.y - _visualModelTransform.localPosition.y;
                    float penetration = (groundY - 0.04f) - (rawBoundsMinY + desiredOffset);
                    if (penetration > 0.0f && penetration <= 0.35f)
                    {
                        desiredOffset = Mathf.Clamp(desiredOffset + penetration, -0.45f, 0.35f);
                    }
                }
            }
            else if (TryComputeWorldRendererBounds(out Bounds wb))
            {
                float rawMinY = wb.min.y - _visualModelTransform.localPosition.y;
                desiredOffset = Mathf.Clamp(groundY - rawMinY, -0.45f, 0.35f);
            }

            if (immediate)
            {
                _downedGroundOffsetY = desiredOffset;
            }
            else
            {
                float dt = Mathf.Max(0.0001f, Time.deltaTime);
                _downedGroundOffsetY = Mathf.Lerp(_downedGroundOffsetY, desiredOffset, 1f - Mathf.Exp(-14f * dt));
            }

            _visualModelTransform.localPosition = new Vector3(0f, _downedGroundOffsetY, 0f);
        }

        private int ResolveWeaponStance(bool hasFirearm)
        {
            if (!IsHoldingFirearmNow())
            {
                return 0;
            }

            ResolveActiveFirearmInfo(out string activeGunId, out _);
            if (WeaponVisualCatalog.Shared.TryGetWeapon(activeGunId, out WeaponVisualEntry entry))
            {
                switch (entry.GripType)
                {
                    case WeaponGripType.TwoHandRifle:
                    case WeaponGripType.TwoHandShotgun:
                    case WeaponGripType.TwoHandSksWood:
                    case WeaponGripType.TwoHandSniperThumbhole:
                        return 2;
                    case WeaponGripType.OneHandMelee:
                    case WeaponGripType.TwoHandMelee:
                    case WeaponGripType.TwoHandMeleePaired:
                        return 0;
                    default:
                        return 1;
                }
            }

            if (!string.IsNullOrEmpty(activeGunId) &&
                (activeGunId.IndexOf("smg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("shotgun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("carbine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("rifle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("dmr", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("sks", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("sniper", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 activeGunId.IndexOf("awp", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return 2;
            }

            return 1;
        }

        private static float ComputeStrideMatchedAnimSpeed(float actualSpeed)
        {
            if (actualSpeed < 0.18f)
            {
                return 1.0f;
            }

            if (actualSpeed <= 1.80f)
            {
                return Mathf.Clamp(actualSpeed / 1.80f, 0.78f, 1.25f);
            }

            if (actualSpeed <= 5.20f)
            {
                return 1.0f;
            }

            return Mathf.Clamp(actualSpeed / 5.20f, 1.0f, 1.38f);
        }

        private void CacheAnimatorParameters()
        {
            _hashSpeed = Animator.StringToHash("Speed");
            _hashMoveAnimSpeed = Animator.StringToHash("MoveAnimSpeed");
            _hashWeaponStance = Animator.StringToHash("WeaponStance");
            _hashIsAiming = Animator.StringToHash("IsAiming");
            _hashFire = Animator.StringToHash("Fire");
            _hashAttackMelee = Animator.StringToHash("AttackMelee");
            _hashHit = Animator.StringToHash("Hit");
            _hashIsDowned = Animator.StringToHash("IsDowned");
            _hashIsDead = Animator.StringToHash("IsDead");
            _hashLocomotionRifle = Animator.StringToHash("Locomotion_Rifle");
            _hashAimPistol = Animator.StringToHash("Aim_Pistol");
            _hashFirePistol = Animator.StringToHash("Fire_Pistol");
            _hashAimRifle = Animator.StringToHash("Aim_Rifle");
            _hashFireRifle = Animator.StringToHash("Fire_Rifle");
            _hashMeleeSwing = Animator.StringToHash("Melee_Swing");
            _hashHitReact = Animator.StringToHash("Hit_React");

            _hasAnimSpeedParam = false;
            _hasAnimMoveSpeedParam = false;
            _hasAnimWeaponStanceParam = false;
            _hasAnimIsAimingParam = false;
            _hasAnimFireParam = false;
            _hasAnimAttackMeleeParam = false;
            _hasAnimHitParam = false;
            _hasAnimIsDownedParam = false;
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
                else if (hash == _hashWeaponStance) _hasAnimWeaponStanceParam = true;
                else if (hash == _hashIsAiming) _hasAnimIsAimingParam = true;
                else if (hash == _hashFire) _hasAnimFireParam = true;
                else if (hash == _hashAttackMelee) _hasAnimAttackMeleeParam = true;
                else if (hash == _hashHit) _hasAnimHitParam = true;
                else if (hash == _hashIsDowned) _hasAnimIsDownedParam = true;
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
                    hit.collider.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                    hit.point.y > worldOrigin.y + 0.55f)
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
            float dt = Mathf.Max(0.0001f, Time.deltaTime);
            if (_facialCombatPulseTimer > 0f)
            {
                _facialCombatPulseTimer = Mathf.Max(0f, _facialCombatPulseTimer - dt);
            }

            if (_facialController != null)
            {
                bool isCombatAngry = _lifeState == PlayerLifeState.Alive && (_isAiming || _facialCombatPulseTimer > 0f);
                _facialController.SetCombatState(false, false, false, false, isCombatAngry, _lifeState == PlayerLifeState.Dead);
            }

            if (_barrelHeat01 > 0f)
            {
                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, dt, 0, 0f, out bool emitAfterSmoke);
                if (emitAfterSmoke && _hasPose && _lifeState == PlayerLifeState.Alive && IsHoldingFirearmNow())
                {
                    _afterSmokeTimer -= dt;
                    if (_afterSmokeTimer <= 0f)
                    {
                        _afterSmokeTimer = 0.09f;
                        ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
                        if (vfx != null && TryGetMuzzleWorldPose(out Vector3 muzzlePos, out _, out _, out _))
                        {
                            vfx.EmitBarrelAfterSmoke(muzzlePos, Vector3.up, _barrelHeat01);
                        }
                    }
                }
            }

            if (!_hasPose)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-14f * dt);
            Vector3 nextPos = Vector3.Lerp(transform.position, _targetPosition, blend);
            Vector3 posDelta = nextPos - _lastFramePosition;
            float rawVerticalSpeed = posDelta.y / dt;
            if (Mathf.Abs(rawVerticalSpeed) > 20f)
            {
                rawVerticalSpeed = 0f;
            }
            Vector3 flatDelta = posDelta;
            flatDelta.y = 0f;
            float instantSpeed = flatDelta.magnitude / dt;
            if (instantSpeed > 15f)
            {
                // Ignore large teleports/snaps
                instantSpeed = 0f;
            }

            transform.position = nextPos;
            float currentYaw = transform.eulerAngles.y;
            float nextYaw = Mathf.SmoothDampAngle(currentYaw, _targetYawDegrees, ref _yawVelocity, 0.08f, 720f, dt);
            transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);
            _lastFramePosition = nextPos;

            float smoothAlpha = 1f - Mathf.Exp(-12f * dt);
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, instantSpeed, smoothAlpha);
            if (_smoothedSpeed < 0.03f && instantSpeed < 0.03f)
            {
                _smoothedSpeed = 0f;
            }

            _smoothedVerticalSpeed = Mathf.Lerp(_smoothedVerticalSpeed, rawVerticalSpeed, 1f - Mathf.Exp(-18f * dt));
            if (Mathf.Abs(_smoothedVerticalSpeed) < 0.02f && Mathf.Abs(rawVerticalSpeed) < 0.02f)
            {
                _smoothedVerticalSpeed = 0f;
            }

            float targetBank = 0f;
            if (_lifeState == PlayerLifeState.Alive && _smoothedSpeed > 0.35f)
            {
                float yawRate = Mathf.DeltaAngle(_previousYawDegrees, nextYaw) / dt;
                targetBank = Mathf.Clamp(-yawRate * 0.025f, -5.0f, 5.0f);
            }
            _previousYawDegrees = nextYaw;
            _smoothedBankDegrees = Mathf.Lerp(_smoothedBankDegrees, targetBank, 1f - Mathf.Exp(-10f * dt));

            float desiredLean = (!_isDead && _lifeState == PlayerLifeState.Alive) ? _targetLeanNormalized : 0f;
            float leanAlpha = 1f - Mathf.Exp(-PlayerLeanState.InterpolationSpeed * dt);
            _smoothedLeanNormalized = Mathf.Lerp(_smoothedLeanNormalized, desiredLean, leanAlpha);
            if (Mathf.Abs(desiredLean - _smoothedLeanNormalized) < 0.002f)
            {
                _smoothedLeanNormalized = desiredLean;
            }

            if (_lifeState == PlayerLifeState.Downed || _lifeState == PlayerLifeState.Dead)
            {
                if (_lifeState == PlayerLifeState.Dead)
                {
                    _deadCorpseElapsed += dt;
                }

                UpdateLifeStatePose(lifeStateChanged: false);
            }
            else if (_lifeState == PlayerLifeState.Alive)
            {
                float currentGroundDelta = ResolveGroundOffsetY(transform.position);
                _isAirborne = EvaluateAirborneState(currentGroundDelta, _smoothedVerticalSpeed);
                _currentMoveAnimSpeed = ComputeStrideMatchedAnimSpeed(_smoothedSpeed);

                if (!_isAirborne && _smoothedSpeed > 0.65f)
                {
                    _remoteFootstepTimer -= Time.deltaTime;
                    if (_remoteFootstepTimer <= 0f)
                    {
                        bool sprinting = _smoothedSpeed > 4.2f;
                        _remoteFootstepTimer = sprinting ? 0.32f : 0.50f;
                        ResolveProceduralAudio()?.PlayWorldFootstep(transform.position, sprinting);
                    }
                }
                else
                {
                    _remoteFootstepTimer = 0.12f;
                }

                if (_visualModelTransform != null)
                {
                    ResolveTorsoBonesIfNeeded();
                    float fallbackLeanDeg = (_spineBone == null && _chestBone == null)
                        ? (-_smoothedLeanNormalized * MaxRemoteSpineLeanRollDegrees)
                        : 0f;
                    _visualModelTransform.localRotation = Quaternion.Euler(0f, 0f, _smoothedBankDegrees + fallbackLeanDeg);
                }

                if (HasActiveAnimator)
                {
                    if (_hasAnimSpeedParam)
                    {
                        _animator.SetFloat(_hashSpeed, _smoothedSpeed);
                    }

                    if (_hasAnimMoveSpeedParam)
                    {
                        _animator.SetFloat(_hashMoveAnimSpeed, _currentMoveAnimSpeed);
                    }

                    if (_hasAnimWeaponStanceParam)
                    {
                        _animator.SetInteger(_hashWeaponStance, ResolveWeaponStance(_lastHasFirearm));
                    }

                    if (_hasAnimIsAimingParam)
                    {
                        _animator.SetBool(_hashIsAiming, _isAiming);
                    }

                    if (_hasAnimIsDownedParam)
                    {
                        _animator.SetBool(_hashIsDowned, false);
                    }

                    if (_hasAnimIsDeadParam)
                    {
                        _animator.SetBool(_hashIsDead, false);
                    }
                }
            }
        }

        private ZseProceduralAudio ResolveProceduralAudio()
        {
            if (_proceduralAudio == null)
            {
                _proceduralAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }
            return _proceduralAudio;
        }

        private void LateUpdate()
        {
            if (!_hasPose || _visualModelTransform == null || _lifeState == PlayerLifeState.Extracted)
            {
                return;
            }

            if (_lifeState == PlayerLifeState.Dead)
            {
                if (_deadCorpseSettled)
                {
                    return;
                }

                float settleElapsed = HasActiveAnimator ? Mathf.Max(0f, _deadCorpseElapsed - 0.55f) : DeadCorpseFallDuration;
                EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                    transform,
                    _visualModelTransform,
                    HasActiveAnimator ? _animator : null,
                    Vector3.zero,
                    settleElapsed,
                    DeadCorpseFallDuration,
                    _groundHits);
                if (!HasActiveAnimator || settleElapsed >= DeadCorpseFallDuration + 0.15f)
                {
                    _deadCorpseSettled = true;
                }
                return;
            }

            if (_lifeState == PlayerLifeState.Downed)
            {
                if (HasActiveAnimator)
                {
                    ApplyDownedGroundContact(immediate: false);
                }
                return;
            }

            // Apply ground contact AFTER Animator evaluates bones so boot soles sit strictly flush on terrain!
            ApplyAliveGroundContact(immediate: false);
            ApplyRemoteTorsoLean();
        }

        private void ResolveTorsoBonesIfNeeded()
        {
            if (_torsoBonesResolved || _animator == null || !_animator.isHuman)
            {
                return;
            }

            _torsoBonesResolved = true;
            _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
            _chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
        }

        private void ApplyRemoteTorsoLean()
        {
            if (_isDead || _lifeState != PlayerLifeState.Alive || Mathf.Abs(_smoothedLeanNormalized) < 0.002f)
            {
                return;
            }

            ResolveTorsoBonesIfNeeded();
            // Positive lean = lean right = negative roll around forward axis (Unity left-handed rule).
            float totalAngleDeg = -_smoothedLeanNormalized * MaxRemoteSpineLeanRollDegrees;
            if (_spineBone != null && _chestBone != null)
            {
                Vector3 fwd = transform.forward;
                _spineBone.rotation = Quaternion.AngleAxis(totalAngleDeg * 0.55f, fwd) * _spineBone.rotation;
                _chestBone.rotation = Quaternion.AngleAxis(totalAngleDeg * 0.45f, fwd) * _chestBone.rotation;
            }
            else if (_spineBone != null)
            {
                _spineBone.rotation = Quaternion.AngleAxis(totalAngleDeg, transform.forward) * _spineBone.rotation;
            }
            else if (_chestBone != null)
            {
                _chestBone.rotation = Quaternion.AngleAxis(totalAngleDeg, transform.forward) * _chestBone.rotation;
            }
            else if (_visualModelTransform != null)
            {
                _visualModelTransform.localRotation = Quaternion.Euler(0f, 0f, _smoothedBankDegrees + totalAngleDeg);
            }
        }

        /// <summary>
        /// Zero-GC distance-gated Humanoid Look-At IK (&lt; 24m) and slope Foot-IK (&lt; 22m),
        /// invoked via <see cref="SurvivorAnimatorIkRelay"/> on Base Layer (<c>layerIndex == 0</c>).
        /// Cleanly disabled when Downed or Dead.
        /// </summary>
        public void HandleAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || !HasActiveAnimator || _animator.avatar == null || !_animator.avatar.isValid || !_animator.avatar.isHuman)
            {
                return;
            }

            if (_lifeState != PlayerLifeState.Alive)
            {
                _lookAtWeight = 0f;
                _smoothedPelvisOffset = 0f;
                _leftHandIkWeight = 0f;
                _animator.SetLookAtWeight(0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                return;
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }

            float distSq = _cachedMainCamera != null
                ? (_cachedMainCamera.transform.position - transform.position).sqrMagnitude
                : 0f;
            float dt = Time.deltaTime;

            // 1. Subtle gaze Look-At IK (< 24m)
            float targetLookW = distSq <= LookAtIkMaxDistanceSq ? (_isAiming ? 0.72f : 0.45f) : 0f;
            _lookAtWeight = Mathf.MoveTowards(_lookAtWeight, targetLookW, dt * 5f);
            if (_lookAtWeight > 0.005f)
            {
                Vector3 desiredLookPos = transform.position + (Vector3.up * 1.58f) + (transform.forward * 6.0f);
                _smoothedLookAtPos = _smoothedLookAtPos.sqrMagnitude < 0.01f
                    ? desiredLookPos
                    : Vector3.Lerp(_smoothedLookAtPos, desiredLookPos, 1f - Mathf.Exp(-10f * dt));
                _animator.SetLookAtWeight(_lookAtWeight, 0.20f, 0.70f, 0.45f, 0.55f);
                _animator.SetLookAtPosition(_smoothedLookAtPos);
            }
            else
            {
                _animator.SetLookAtWeight(0f);
            }

            // 2. Third-Person Left-Hand-IK (< 22m, 0-GC, active only on 2H firearms & aimed/firing pistols with torso-clearance & reach guard)
            ApplyLeftHandGripIk(distSq, dt);

            // 3. Slope/Stair Foot-IK (< 22m, 0-GC RaycastNonAlloc) — smoothly suppressed while jumping/airborne
            float targetFootIkBlend = _isAirborne ? 0f : 1f;
            _footIkAirborneBlend = Mathf.MoveTowards(_footIkAirborneBlend, targetFootIkBlend, dt * 12f);
            if (distSq > FootIkMaxDistanceSq || _footIkAirborneBlend <= 0.01f)
            {
                _smoothedPelvisOffset = Mathf.Lerp(_smoothedPelvisOffset, 0f, 1f - Mathf.Exp(-14f * dt));
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                return;
            }

            float rootY = transform.position.y;
            float leftDelta = ApplyFootSlopeIk(AvatarIKGoal.LeftFoot, rootY, _footIkAirborneBlend, out bool leftHit);
            float rightDelta = ApplyFootSlopeIk(AvatarIKGoal.RightFoot, rootY, _footIkAirborneBlend, out bool rightHit);

            float targetPelvisOffset = 0f;
            if (leftHit && rightHit)
            {
                targetPelvisOffset = Mathf.Clamp(Mathf.Min(leftDelta, rightDelta), -0.18f, 0.04f);
            }
            else if (leftHit)
            {
                targetPelvisOffset = Mathf.Clamp(leftDelta, -0.16f, 0.03f);
            }
            else if (rightHit)
            {
                targetPelvisOffset = Mathf.Clamp(rightDelta, -0.16f, 0.03f);
            }

            targetPelvisOffset *= _footIkAirborneBlend;
            _smoothedPelvisOffset = Mathf.Lerp(_smoothedPelvisOffset, targetPelvisOffset, 1f - Mathf.Exp(-12f * dt));
            if (Mathf.Abs(_smoothedPelvisOffset) > 0.002f)
            {
                Vector3 bodyPos = _animator.bodyPosition;
                bodyPos.y += _smoothedPelvisOffset;
                _animator.bodyPosition = bodyPos;
            }
        }

        private float ApplyFootSlopeIk(AvatarIKGoal goal, float rootY, float airborneBlend, out bool hitGround)
        {
            hitGround = false;
            Vector3 footPos = _animator.GetIKPosition(goal);
            Quaternion footRot = _animator.GetIKRotation(goal);

            float footHeightAboveRoot = footPos.y - rootY;
            float stanceWeight = Mathf.Clamp01(1f - ((footHeightAboveRoot - 0.06f) / 0.22f)) * airborneBlend;
            if (stanceWeight <= 0.02f)
            {
                _animator.SetIKPositionWeight(goal, 0f);
                _animator.SetIKRotationWeight(goal, 0f);
                return 0f;
            }

            Vector3 rayOrigin = footPos + (Vector3.up * 0.55f);
            int hitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                Vector3.down,
                _ikFootHitsBuffer,
                1.15f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = _ikFootHitsBuffer[i].collider;
                if (c == null ||
                    c.transform == transform ||
                    c.transform.IsChildOf(transform) ||
                    c is CharacterController)
                {
                    continue;
                }

                if (_ikFootHitsBuffer[i].distance < bestDist)
                {
                    bestDist = _ikFootHitsBuffer[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                _animator.SetIKPositionWeight(goal, 0f);
                _animator.SetIKRotationWeight(goal, 0f);
                return 0f;
            }

            hitGround = true;
            RaycastHit hit = _ikFootHitsBuffer[bestIdx];
            const float footSoleOffset = 0.075f;
            Vector3 targetPos = hit.point + (hit.normal * footSoleOffset);
            targetPos.x = footPos.x;
            targetPos.z = footPos.z;
            Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, hit.normal);
            Quaternion targetRot = slopeAlign * footRot;

            _animator.SetIKPositionWeight(goal, stanceWeight * 0.85f);
            _animator.SetIKRotationWeight(goal, stanceWeight * 0.70f);
            _animator.SetIKPosition(goal, targetPos);
            _animator.SetIKRotation(goal, targetRot);

            return hit.point.y - rootY;
        }

        /// <summary>
        /// Determines whether third-person left-hand grip IK may run for the current stance and Animator layer states.
        /// Melee stances (0) never have a 2H ready carry clip on AC_Survivor_Coop (right arm hangs at hip),
        /// so pulling the left hand onto Anchor_Grip_L folds the arm backward through the torso/backpack (Issue #134).
        /// Pistols (1) only enable left-hand IK while aiming or firing with both hands raised forward.
        /// </summary>
        public static bool IsLeftHandGripIkAllowedForStance(
            int weaponStance,
            bool isAiming,
            bool hasUpperBodyLayer,
            bool baseIsRifle,
            bool upperIsAimOrFirePistol,
            bool upperIsAimOrFireRifle,
            bool upperIsCombatDisruptive)
        {
            if (upperIsCombatDisruptive)
            {
                return false;
            }

            if (weaponStance == 2)
            {
                return !hasUpperBodyLayer || baseIsRifle || upperIsAimOrFireRifle;
            }

            if (weaponStance == 1)
            {
                return hasUpperBodyLayer ? upperIsAimOrFirePistol : isAiming;
            }

            return false;
        }

        /// <summary>
        /// Validates that a left-hand grip anchor expressed in avatar-root local space (+X right, +Y up, +Z forward)
        /// sits anatomically in front of the torso, above the hip danger zone, within arm reach, and not excessively
        /// across the right side of the body.
        /// </summary>
        public static bool IsLeftHandGripTargetAnatomicallyValid(
            Vector3 targetLocal,
            Vector3 leftShoulderLocal,
            float leftArmLength)
        {
            float safeArmLen = leftArmLength > 0.25f ? leftArmLength : 0.56f;
            float minForwardZ = Mathf.Max(0.12f, leftShoulderLocal.z + 0.12f);
            if (targetLocal.z < minForwardZ)
            {
                return false;
            }

            float maxDropBelowShoulder = Mathf.Max(0.45f, safeArmLen * 0.90f);
            if (targetLocal.y < leftShoulderLocal.y - maxDropBelowShoulder ||
                targetLocal.y > leftShoulderLocal.y + 0.30f)
            {
                return false;
            }

            if (targetLocal.x > 0.24f || targetLocal.x < leftShoulderLocal.x - safeArmLen)
            {
                return false;
            }

            float reach = Vector3.Distance(leftShoulderLocal, targetLocal);
            return reach >= 0.08f && reach <= safeArmLen * 1.18f;
        }

        /// <summary>
        /// Computes an outward, downward, forward-of-shoulder left-elbow IK hint in avatar-root local space
        /// so the forearm bends naturally rather than collapsing behind the hip or torso.
        /// </summary>
        public static Vector3 ComputeLeftElbowHintLocal(
            Vector3 leftShoulderLocal,
            Vector3 targetLocal,
            bool isVerticalGrip)
        {
            Vector3 midLocal = (leftShoulderLocal + targetLocal) * 0.5f;
            float hintX = Mathf.Clamp(
                Mathf.Min(leftShoulderLocal.x - 0.14f, midLocal.x - (isVerticalGrip ? 0.18f : 0.22f)),
                -0.58f,
                -0.24f);
            float maxHintY = Mathf.Min(leftShoulderLocal.y - 0.10f, targetLocal.y + 0.04f);
            float hintY = Mathf.Clamp(
                midLocal.y - (isVerticalGrip ? 0.18f : 0.22f),
                0.86f,
                Mathf.Max(0.86f, maxHintY));
            float hintZ = Mathf.Clamp(
                midLocal.z,
                leftShoulderLocal.z + 0.04f,
                leftShoulderLocal.z + 0.34f);
            return new Vector3(hintX, hintY, hintZ);
        }

        private void ClearLeftHandGripIk()
        {
            _leftHandIkWeight = 0f;
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
            _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
            _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
        }

        private bool IsLeftHandGripIkAllowedNow()
        {
            int stance = ResolveWeaponStance(_lastHasFirearm);
            if (stance == 0)
            {
                return false;
            }

            bool hasUpperLayer = _animator != null && _animator.layerCount > 1;
            bool baseIsRifle = true;
            bool upperIsAimOrFirePistol = false;
            bool upperIsAimOrFireRifle = false;
            bool upperIsCombatDisruptive = false;

            if (_animator != null && _animator.layerCount > 0)
            {
                bool baseInTrans = _animator.IsInTransition(0);
                int baseHash = baseInTrans
                    ? _animator.GetNextAnimatorStateInfo(0).shortNameHash
                    : _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                baseIsRifle = baseHash == _hashLocomotionRifle;
            }

            if (hasUpperLayer)
            {
                AnimatorStateInfo curUpper = _animator.GetCurrentAnimatorStateInfo(1);
                bool upperInTrans = _animator.IsInTransition(1);
                int curHash = curUpper.shortNameHash;
                int effectiveHash = upperInTrans
                    ? _animator.GetNextAnimatorStateInfo(1).shortNameHash
                    : curHash;

                upperIsCombatDisruptive =
                    curHash == _hashMeleeSwing ||
                    curHash == _hashHitReact ||
                    effectiveHash == _hashMeleeSwing ||
                    effectiveHash == _hashHitReact;
                upperIsAimOrFirePistol = effectiveHash == _hashAimPistol || effectiveHash == _hashFirePistol;
                upperIsAimOrFireRifle = effectiveHash == _hashAimRifle || effectiveHash == _hashFireRifle;
            }

            return IsLeftHandGripIkAllowedForStance(
                stance,
                _isAiming,
                hasUpperLayer,
                baseIsRifle,
                upperIsAimOrFirePistol,
                upperIsAimOrFireRifle,
                upperIsCombatDisruptive);
        }

        private void ApplyLeftHandGripIk(float distSq, float dt)
        {
            Transform leftGrip = null;
            bool isVertGrip = false;
            bool hasLeftGrip = distSq <= LeftHandIkMaxDistanceSq &&
                               IsLeftHandGripIkAllowedNow() &&
                               _appearanceRig != null &&
                               _appearanceRig.TryGetHeldWeaponLeftGripAnchor(out leftGrip, out isVertGrip) &&
                               leftGrip != null;

            if (!hasLeftGrip)
            {
                ClearLeftHandGripIk();
                return;
            }

            ResolveLeftHandBasisIfNeeded();
            Vector3 leftShoulderLocal = _leftUpperArmBone != null
                ? transform.InverseTransformPoint(_leftUpperArmBone.position)
                : new Vector3(-0.18f, 1.40f, -0.02f);
            Vector3 targetLocal = transform.InverseTransformPoint(leftGrip.position);
            if (!IsLeftHandGripTargetAnatomicallyValid(targetLocal, leftShoulderLocal, _leftArmLength))
            {
                ClearLeftHandGripIk();
                return;
            }

            float targetWeight = isVertGrip ? 0.94f : 0.88f;
            _leftHandIkWeight = Mathf.MoveTowards(_leftHandIkWeight, targetWeight, dt * 8f);

            if (_leftHandIkWeight <= 0.005f)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                return;
            }

            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _leftHandIkWeight);
            _animator.SetIKPosition(AvatarIKGoal.LeftHand, leftGrip.position);

            Vector3 elbowHintLocal = ComputeLeftElbowHintLocal(leftShoulderLocal, targetLocal, isVertGrip);
            Vector3 elbowHint = transform.TransformPoint(elbowHintLocal);
            _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, _leftHandIkWeight * 0.65f);
            _animator.SetIKHintPosition(AvatarIKHint.LeftElbow, elbowHint);

            if (_leftHandBone != null && _leftHandFwdLocal.sqrMagnitude > 1e-4f && _leftHandPalmLocal.sqrMagnitude > 1e-4f)
            {
                Vector3 desiredFwd;
                Vector3 desiredPalm;
                if (isVertGrip)
                {
                    desiredFwd = (leftGrip.forward * 0.92f + leftGrip.right * 0.28f - leftGrip.up * 0.10f).normalized;
                    desiredPalm = (leftGrip.right * 0.95f + leftGrip.up * 0.16f).normalized;
                }
                else
                {
                    WeaponGripType gripType = WeaponGripType.TwoHandRifle;
                    ResolveActiveFirearmInfo(out string heldGunId, out _);
                    if (IsHoldingFirearmNow() &&
                        WeaponVisualCatalog.Shared.TryGetWeapon(heldGunId, out WeaponVisualEntry fEntry))
                    {
                        gripType = fEntry.GripType;
                    }

                    if (gripType == WeaponGripType.OneHandPistol)
                    {
                        desiredFwd = (leftGrip.forward * 0.72f + leftGrip.right * 0.66f - leftGrip.up * 0.18f).normalized;
                        desiredPalm = (leftGrip.right * 0.80f - leftGrip.forward * 0.58f + leftGrip.up * 0.12f).normalized;
                    }
                    else
                    {
                        desiredFwd = (leftGrip.forward * 0.78f + leftGrip.right * 0.56f + leftGrip.up * 0.24f).normalized;
                        desiredPalm = (leftGrip.up * 0.72f + leftGrip.right * 0.69f).normalized;
                    }
                }

                Vector3 curFwd = _leftHandBone.TransformDirection(_leftHandFwdLocal).normalized;
                Vector3 curPalm = _leftHandBone.TransformDirection(_leftHandPalmLocal).normalized;
                Vector3 orthoCurPalm = curPalm - curFwd * Vector3.Dot(curPalm, curFwd);
                Vector3 orthoDesPalm = desiredPalm - desiredFwd * Vector3.Dot(desiredPalm, desiredFwd);
                if (orthoCurPalm.sqrMagnitude > 1e-5f && orthoDesPalm.sqrMagnitude > 1e-5f)
                {
                    Quaternion curBasis = Quaternion.LookRotation(curFwd, orthoCurPalm.normalized);
                    Quaternion desBasis = Quaternion.LookRotation(desiredFwd, orthoDesPalm.normalized);
                    Quaternion targetRot = desBasis * Quaternion.Inverse(curBasis) * _animator.GetIKRotation(AvatarIKGoal.LeftHand);
                    _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, _leftHandIkWeight * (isVertGrip ? 0.55f : 0.42f));
                    _animator.SetIKRotation(AvatarIKGoal.LeftHand, targetRot);
                    return;
                }
            }

            _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        }

        private void ResolveLeftHandBasisIfNeeded()
        {
            if (_leftHandBasisResolved || _animator == null || !_animator.isHuman)
            {
                return;
            }

            _leftHandBasisResolved = true;
            _leftHandBone = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            _leftUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lowerArm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            if (_leftUpperArmBone != null && lowerArm != null && _leftHandBone != null)
            {
                float measuredLen = Vector3.Distance(_leftUpperArmBone.position, lowerArm.position)
                                    + Vector3.Distance(lowerArm.position, _leftHandBone.position);
                if (measuredLen > 0.25f && measuredLen < 1.25f)
                {
                    _leftArmLength = measuredLen;
                }
            }

            if (_leftHandBone == null)
            {
                return;
            }

            Transform mid1 = _animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            Transform thumb1 = _animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal);

            Vector3 fingerVec = mid1 != null
                ? (mid1.position - _leftHandBone.position)
                : (lowerArm != null ? (_leftHandBone.position - lowerArm.position) : transform.forward);
            Vector3 fingerDir = fingerVec.sqrMagnitude > 1e-6f ? fingerVec.normalized : transform.forward;
            Vector3 thumbVec = (thumb1 != null && mid1 != null)
                ? (thumb1.position - mid1.position)
                : transform.right;
            Vector3 thumbSide = thumbVec.sqrMagnitude > 1e-6f ? thumbVec.normalized : transform.right;
            Vector3 palmNormal = Vector3.Cross(thumbSide, fingerDir);
            if (palmNormal.sqrMagnitude < 1e-5f)
            {
                palmNormal = -transform.up;
            }
            else
            {
                palmNormal.Normalize();
            }

            _leftHandFwdLocal = _leftHandBone.InverseTransformDirection(fingerDir).normalized;
            _leftHandPalmLocal = _leftHandBone.InverseTransformDirection(palmNormal).normalized;
        }
    }
}
