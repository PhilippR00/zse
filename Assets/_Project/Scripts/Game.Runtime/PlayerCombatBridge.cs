using System;
using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative combat bridge connecting Unity physics/visuals to pure-C# <see cref="PlayerCombatState"/>
    /// and the shared <see cref="NoiseEventBus"/>. Includes visible greybox weapon models, melee swing animation,
    /// pistol recoil kick, and melee range detection.
    /// </summary>
    public sealed class PlayerCombatBridge : MonoBehaviour
    {
        [SerializeField] private TextAsset _combatConfigJson;
        [SerializeField] private float _muzzleHeight = 1.60f;
        [SerializeField] private float _tracerDurationSeconds = 0.10f;
        [SerializeField] private Transform _attackOriginOverride;
        [SerializeField] private Transform _weaponPivot;
        [SerializeField] private GameObject _meleeWeaponModel;
        [SerializeField] private GameObject _firearmWeaponModel;
        [SerializeField] private GameObject _bowWeaponModel;
        [SerializeField] private Transform _bowArrowVisual;
        [SerializeField] private Transform _bowDrawHandVisual;
        [SerializeField] private Transform _bowStringVisual;
        [SerializeField] private GameObject _muzzleFlashObject;
        [SerializeField] private Transform _muzzleTip;

        private CombatAndNoiseConfig _config;
        private PlayerCombatState _combatState;
        private NoiseEventBus _noiseBus;
        private LineRenderer _tracerLine;
        private float _tracerRemaining;

        private Vector3 _weaponPivotBaseLocalPos = new Vector3(0.28f, -0.24f, 0.50f);
        private Quaternion _weaponPivotBaseLocalRot = Quaternion.identity;
        private Vector3 _bowArrowBaseLocalPos;
        private Vector3 _bowDrawHandBaseLocalPos;
        private Vector3 _bowStringBaseLocalScale = Vector3.one;
        private bool _bowVisualBasesCached;
        private float _meleeSwingTimer;
        private const float MeleeSwingDuration = 0.24f;
        private float _recoilTimer;
        private const float RecoilDuration = 0.11f;
        private float _bowReleaseKickTimer;
        private const float BowReleaseKickDuration = 0.16f;
        private float _muzzleFlashTimer;
        private float _bobPhase;
        private bool _isMovingForBob;
        private bool _isSprintingForBob;

        public CombatAndNoiseConfig Config => _config;
        public PlayerCombatState CombatState => _combatState;
        public NoiseEventBus NoiseBus => _noiseBus;

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public event Action<AttackAttemptResult, bool, bool> AttackResolved;
        public event Action<int> PlayerDamaged;
        public event Action PlayerDied;
        public event Action TargetKilled;

        private void Awake()
        {
            _config = JsonConfigLoader.LoadCombatAndNoise(_combatConfigJson);
            _combatState = new PlayerCombatState(_config);
            _noiseBus = new NoiseEventBus();
            EnsureTracerRenderer();

            if (_weaponPivot != null)
            {
                _weaponPivotBaseLocalPos = _weaponPivot.localPosition;
                _weaponPivotBaseLocalRot = _weaponPivot.localRotation;
            }

            ResolveBowSubVisuals();
            SyncWeaponVisuals();
        }

        private void Update()
        {
            if (_tracerRemaining > 0f && _tracerLine != null)
            {
                _tracerRemaining -= Time.deltaTime;
                if (_tracerRemaining <= 0f)
                {
                    _tracerLine.enabled = false;
                }
            }

            if (_muzzleFlashTimer > 0f && _muzzleFlashObject != null)
            {
                _muzzleFlashTimer -= Time.deltaTime;
                if (_muzzleFlashTimer <= 0f)
                {
                    _muzzleFlashObject.SetActive(false);
                }
            }

            UpdateWeaponAnimation(Time.deltaTime);
        }

        public void BindSharedNoiseBus(NoiseEventBus sharedBus)
        {
            _noiseBus = sharedBus ?? new NoiseEventBus();
        }

        public void InitializeForRaid(
            ActiveRaidLoadout loadout,
            string ammoItemId,
            PlayerProgressionModifiers progressionModifiers = null,
            string arrowItemId = "ammo_arrows")
        {
            EnsureInitialized();
            _combatState.ResetFromRaidLoadout(loadout, ammoItemId, arrowItemId);
            _combatState.ApplyProgressionModifiers(progressionModifiers);
            _meleeSwingTimer = 0f;
            _recoilTimer = 0f;
            _bowReleaseKickTimer = 0f;
            _muzzleFlashTimer = 0f;
            if (_muzzleFlashObject != null) _muzzleFlashObject.SetActive(false);
            if (_tracerLine != null)
            {
                _tracerLine.enabled = false;
            }

            ResolveBowSubVisuals();
            SyncWeaponVisuals();
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            EnsureInitialized();
            _combatState.ApplyProgressionModifiers(modifiers);
        }

        public bool TickLocomotionAndTimers(double deltaSeconds, bool isMoving, bool wantsSprint)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return _combatState.IsSprinting;
            }

            Vector3 pos = transform.position;
            bool sprinting = _combatState.Tick(deltaSeconds, isMoving, wantsSprint, new SimVector3(pos.x, pos.y, pos.z), _noiseBus);
            _isMovingForBob = isMoving;
            _isSprintingForBob = sprinting;
            return sprinting;
        }

        public bool RequestSwitchWeapon(ActiveWeaponSlot slot)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return false;
            }

            bool switched = _combatState.SwitchWeapon(slot);
            if (switched)
            {
                SyncWeaponVisuals();
            }

            return switched;
        }

        public bool RequestReload()
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return false;
            }

            return _combatState.TryStartReload();
        }

        public bool RequestBeginBowDraw()
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return false;
            }

            return _combatState.TryBeginBowDraw();
        }

        public void RequestCancelBowDraw()
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return;
            }

            _combatState.CancelBowDraw();
        }

        public AttackAttemptResult RequestReleaseBowShot(Vector3 aimDirection)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.Dead);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            Vector3 origin = _attackOriginOverride != null
                ? _attackOriginOverride.position
                : transform.position + (Vector3.up * _muzzleHeight);
            var simOrigin = new SimVector3(origin.x, origin.y, origin.z);

            AttackAttemptResult result = _combatState.TryReleaseBowShot(simOrigin, _noiseBus);
            if (!result.Succeeded)
            {
                AttackResolved?.Invoke(result, false, false);
                return result;
            }

            _bowReleaseKickTimer = BowReleaseKickDuration;
            bool hitTarget = ResolveBowHit(origin, dir, result, out bool killedTarget);
            AttackResolved?.Invoke(result, hitTarget, killedTarget);
            return result;
        }

        public bool HasLivingTargetInMeleeRange(out float closestDistance)
        {
            EnsureInitialized();
            closestDistance = float.MaxValue;

            if (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm || _combatState.ActiveSlot == ActiveWeaponSlot.Bow)
            {
                return false;
            }

            float range = _combatState.ActiveSlot == ActiveWeaponSlot.Melee ? _config.MeleeRangeMeters : 1.9f;
            Vector3 origin = transform.position + (Vector3.up * _muzzleHeight);
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();

            Vector3 center = origin + (forward * (range * 0.50f));
            Collider[] hits = Physics.OverlapSphere(center, range * 0.72f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null || col.transform == transform || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                IDamageableTarget target = col.GetComponentInParent<IDamageableTarget>();
                if (target == null || !target.IsAlive)
                {
                    continue;
                }

                Vector3 flat = target.WorldPosition - transform.position;
                flat.y = 0f;
                float dist = flat.magnitude;
                if (dist <= range && (dist < 0.8f || Vector3.Dot(forward, flat.normalized) >= 0.25f))
                {
                    found = true;
                    if (dist < closestDistance)
                    {
                        closestDistance = dist;
                    }
                }
            }

            return found;
        }

        public AttackAttemptResult RequestAttack(Vector3 aimDirection)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.Dead);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            Vector3 origin = _attackOriginOverride != null
                ? _attackOriginOverride.position
                : transform.position + (Vector3.up * _muzzleHeight);
            var simOrigin = new SimVector3(origin.x, origin.y, origin.z);

            AttackAttemptResult result = _combatState.TryAttack(simOrigin, _noiseBus);
            if (!result.Succeeded)
            {
                AttackResolved?.Invoke(result, false, false);
                return result;
            }

            bool hitTarget;
            bool killedTarget;
            if (result.WeaponSlot == ActiveWeaponSlot.Firearm)
            {
                _recoilTimer = RecoilDuration;
                if (_muzzleFlashObject != null)
                {
                    _muzzleFlashObject.SetActive(true);
                    _muzzleFlashTimer = 0.055f;
                }

                hitTarget = ResolveFirearmHit(origin, dir, result, out killedTarget);
            }
            else if (result.WeaponSlot == ActiveWeaponSlot.Bow)
            {
                _bowReleaseKickTimer = BowReleaseKickDuration;
                hitTarget = ResolveBowHit(origin, dir, result, out killedTarget);
            }
            else
            {
                _meleeSwingTimer = MeleeSwingDuration;
                hitTarget = ResolveMeleeHit(origin, dir, result, out killedTarget);
            }

            AttackResolved?.Invoke(result, hitTarget, killedTarget);
            return result;
        }

        public int RequestApplyDamage(int damage, bool applyArmorMitigation = true)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return 0;
            }

            int applied = _combatState.ApplyDamage(damage, applyArmorMitigation);
            if (applied > 0)
            {
                PlayerDamaged?.Invoke(applied);
                if (_combatState.IsDead)
                {
                    PlayerDied?.Invoke();
                }
            }

            return applied;
        }

        public void SyncRemainingAmmoToLoadout(ActiveRaidLoadout loadout, string ammoItemId, string arrowItemId = "ammo_arrows")
        {
            if (loadout == null || _combatState == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                loadout.SyncAmmoCount(ammoItemId, _combatState.TotalAmmo);
            }

            if (!string.IsNullOrWhiteSpace(arrowItemId))
            {
                loadout.SyncAmmoCount(arrowItemId, _combatState.ArrowCount);
            }
        }

        public void SyncReserveAmmoFromLoadout(ActiveRaidLoadout loadout, string ammoItemId, string arrowItemId = "ammo_arrows")
        {
            if (loadout == null || _combatState == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                int gridTotal = loadout.GetTotalCount(ammoItemId);
                int targetReserve = Math.Max(0, gridTotal - _combatState.AmmoInMagazine);
                int delta = targetReserve - _combatState.AmmoInReserve;
                if (delta > 0)
                {
                    _combatState.AddReserveAmmo(delta);
                }
            }

            if (!string.IsNullOrWhiteSpace(arrowItemId))
            {
                _combatState.SetArrowCount(loadout.GetTotalCount(arrowItemId));
            }
        }

        private bool ResolveBowHit(Vector3 origin, Vector3 direction, AttackAttemptResult result, out bool killedTarget)
        {
            killedTarget = false;
            Vector3 endPoint = origin + (direction * result.RangeMeters);
            bool hitAny = false;

            RaycastHit[] hits = Physics.RaycastAll(origin, direction, result.RangeMeters, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            RaycastHit closestHit = default;
            bool foundHit = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (ht == transform || ht.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    closestHit = hits[i];
                    foundHit = true;
                }
            }

            if (foundHit)
            {
                endPoint = closestHit.point;
                IDamageableTarget target = closestHit.collider.GetComponentInParent<IDamageableTarget>();
                if (target != null && target.IsAlive)
                {
                    hitAny = true;
                    killedTarget = target.ApplyHostDamage(result.Damage, closestHit.point);
                    if (killedTarget)
                    {
                        TargetKilled?.Invoke();
                    }
                }
            }

            Vector3 arrowStart = _bowArrowVisual != null
                ? _bowArrowVisual.position
                : (origin - (transform.right * 0.06f) - (Vector3.up * 0.08f));
            ShowTracer(arrowStart, endPoint, new Color(0.86f, 0.90f, 0.78f, 0.85f), 0.018f);
            return hitAny;
        }

        private bool ResolveFirearmHit(Vector3 origin, Vector3 direction, AttackAttemptResult result, out bool killedTarget)
        {
            killedTarget = false;
            Vector3 endPoint = origin + (direction * result.RangeMeters);
            bool hitAny = false;

            RaycastHit[] hits = Physics.RaycastAll(origin, direction, result.RangeMeters, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            RaycastHit closestHit = default;
            bool foundHit = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (ht == transform || ht.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    closestHit = hits[i];
                    foundHit = true;
                }
            }

            if (foundHit)
            {
                endPoint = closestHit.point;
                IDamageableTarget target = closestHit.collider.GetComponentInParent<IDamageableTarget>();
                if (target != null && target.IsAlive)
                {
                    hitAny = true;
                    killedTarget = target.ApplyHostDamage(result.Damage, closestHit.point);
                    if (killedTarget)
                    {
                        TargetKilled?.Invoke();
                    }
                }
            }

            Vector3 tracerStart = _muzzleTip != null ? _muzzleTip.position : (origin + (transform.right * 0.18f) - (Vector3.up * 0.12f));
            ShowTracer(tracerStart, endPoint, new Color(1.0f, 0.86f, 0.42f, 1.0f), 0.032f);
            return hitAny;
        }

        private bool ResolveMeleeHit(Vector3 origin, Vector3 direction, AttackAttemptResult result, out bool killedTarget)
        {
            killedTarget = false;
            Vector3 flatDir = direction;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            flatDir.Normalize();

            Vector3 center = origin + (flatDir * (result.RangeMeters * 0.50f));
            Collider[] hits = Physics.OverlapSphere(center, result.RangeMeters * 0.72f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            IDamageableTarget closest = null;
            float bestDistSq = float.MaxValue;
            Vector3 closestPoint = origin + (flatDir * result.RangeMeters);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                {
                    continue;
                }

                IDamageableTarget target = col.GetComponentInParent<IDamageableTarget>();
                if (target == null || !target.IsAlive)
                {
                    continue;
                }

                Vector3 toTarget = target.WorldPosition - transform.position;
                toTarget.y = 0f;
                float distSq = toTarget.sqrMagnitude;
                if (distSq > result.RangeMeters * result.RangeMeters)
                {
                    continue;
                }

                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    closest = target;
                    closestPoint = target.WorldPosition + Vector3.up;
                }
            }

            bool hitAny = false;
            if (closest != null)
            {
                hitAny = true;
                killedTarget = closest.ApplyHostDamage(result.Damage, closestPoint);
                if (killedTarget)
                {
                    TargetKilled?.Invoke();
                }
            }

            // Crisp melee swing arc line right across the strike zone
            Vector3 side = Vector3.Cross(Vector3.up, flatDir).normalized;
            Vector3 swingStart = origin + (side * -0.75f) + (flatDir * 0.75f) + (Vector3.up * 0.15f);
            Vector3 swingEnd = origin + (side * 0.75f) + (flatDir * (result.RangeMeters * 0.88f)) - (Vector3.up * 0.15f);
            ShowTracer(swingStart, swingEnd, hitAny ? new Color(0.95f, 0.28f, 0.22f, 1f) : new Color(0.90f, 0.86f, 0.70f, 0.95f), 0.10f);
            return hitAny;
        }

        private void SyncWeaponVisuals()
        {
            if (_combatState == null)
            {
                return;
            }

            if (_meleeWeaponModel != null)
            {
                _meleeWeaponModel.SetActive(_combatState.ActiveSlot == ActiveWeaponSlot.Melee);
            }

            if (_firearmWeaponModel != null)
            {
                _firearmWeaponModel.SetActive(_combatState.ActiveSlot == ActiveWeaponSlot.Firearm);
            }

            if (_bowWeaponModel != null)
            {
                _bowWeaponModel.SetActive(_combatState.ActiveSlot == ActiveWeaponSlot.Bow);
            }
        }

        private void ResolveBowSubVisuals()
        {
            if (_bowWeaponModel == null && _weaponPivot != null)
            {
                Transform bowTf = _weaponPivot.Find("Weapon_Bow_FP");
                if (bowTf != null)
                {
                    _bowWeaponModel = bowTf.gameObject;
                }
            }

            if (_bowWeaponModel == null)
            {
                return;
            }

            if (_bowArrowVisual == null)
            {
                _bowArrowVisual = FindDescendantByName(_bowWeaponModel.transform, "Bow_Arrow");
            }

            if (_bowDrawHandVisual == null)
            {
                _bowDrawHandVisual = FindDescendantByName(_bowWeaponModel.transform, "Bow_DrawHand");
            }

            if (_bowStringVisual == null)
            {
                _bowStringVisual = FindDescendantByName(_bowWeaponModel.transform, "Bow_String");
            }

            if (!_bowVisualBasesCached)
            {
                if (_bowArrowVisual != null) _bowArrowBaseLocalPos = _bowArrowVisual.localPosition;
                if (_bowDrawHandVisual != null) _bowDrawHandBaseLocalPos = _bowDrawHandVisual.localPosition;
                if (_bowStringVisual != null) _bowStringBaseLocalScale = _bowStringVisual.localScale;
                _bowVisualBasesCached = true;
            }
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private void UpdateWeaponAnimation(float dt)
        {
            if (_weaponPivot == null)
            {
                return;
            }

            // Subtle First-Person movement sway/bob
            Vector3 bobOffset = Vector3.zero;
            if (_isMovingForBob)
            {
                float bobSpeed = _isSprintingForBob ? 12.5f : 8.0f;
                float bobAmp = _isSprintingForBob ? 0.022f : 0.011f;
                _bobPhase += dt * bobSpeed;
                bobOffset = new Vector3(
                    Mathf.Cos(_bobPhase) * bobAmp,
                    Mathf.Abs(Mathf.Sin(_bobPhase)) * -bobAmp,
                    0f);
            }
            else
            {
                _bobPhase = 0f;
            }

            if (_meleeSwingTimer > 0f)
            {
                _meleeSwingTimer = Mathf.Max(0f, _meleeSwingTimer - dt);
                float progress = 1f - (_meleeSwingTimer / MeleeSwingDuration);
                float swingCurve = Mathf.Sin(progress * Mathf.PI);

                // Punchy First-Person diagonal crowbar sweep across center screen
                Quaternion swingRot = Quaternion.Euler(
                    Mathf.Lerp(-12f, 48f, swingCurve),
                    Mathf.Lerp(10f, -68f, swingCurve),
                    Mathf.Lerp(5f, 52f, swingCurve));
                Vector3 swingOffset = new Vector3(-0.34f * swingCurve, 0.06f * swingCurve, 0.22f * swingCurve);

                _weaponPivot.localPosition = _weaponPivotBaseLocalPos + bobOffset + swingOffset;
                _weaponPivot.localRotation = _weaponPivotBaseLocalRot * swingRot;
                return;
            }

            if (_recoilTimer > 0f)
            {
                _recoilTimer = Mathf.Max(0f, _recoilTimer - dt);
                float kick = Mathf.Sin((1f - (_recoilTimer / RecoilDuration)) * Mathf.PI);
                _weaponPivot.localPosition = _weaponPivotBaseLocalPos + bobOffset + new Vector3(0f, 0.025f * kick, -0.085f * kick);
                _weaponPivot.localRotation = _weaponPivotBaseLocalRot * Quaternion.Euler(-15f * kick, 0f, 0f);
                return;
            }

            if (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Bow)
            {
                float draw01 = _combatState.IsDrawingBow ? _combatState.BowDrawProgress01 : 0f;
                bool hasArrow = _combatState.ArrowCount > 0;
                if (_bowArrowVisual != null)
                {
                    _bowArrowVisual.gameObject.SetActive(hasArrow);
                    if (_bowVisualBasesCached)
                    {
                        _bowArrowVisual.localPosition = _bowArrowBaseLocalPos + new Vector3(0f, 0f, -0.24f * draw01);
                    }
                }

                if (_bowDrawHandVisual != null && _bowVisualBasesCached)
                {
                    _bowDrawHandVisual.localPosition = _bowDrawHandBaseLocalPos + new Vector3(0f, 0f, -0.22f * draw01);
                }

                if (_bowStringVisual != null && _bowVisualBasesCached)
                {
                    _bowStringVisual.localScale = new Vector3(
                        _bowStringBaseLocalScale.x,
                        _bowStringBaseLocalScale.y,
                        _bowStringBaseLocalScale.z * (1f + 0.14f * draw01));
                }

                Vector3 bowOffset = Vector3.Lerp(new Vector3(-0.08f, 0.01f, 0.02f), new Vector3(-0.18f, 0.055f, -0.06f), draw01);
                Quaternion bowRot = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(-2.5f, 3.0f, 6.0f), draw01);

                if (_bowReleaseKickTimer > 0f)
                {
                    _bowReleaseKickTimer = Mathf.Max(0f, _bowReleaseKickTimer - dt);
                    float snap = Mathf.Sin((1f - (_bowReleaseKickTimer / BowReleaseKickDuration)) * Mathf.PI);
                    bowOffset += new Vector3(0f, 0.02f * snap, 0.045f * snap);
                    bowRot *= Quaternion.Euler(-6f * snap, 0f, 0f);
                }
                else if (draw01 > 0.88f)
                {
                    float tremor = Mathf.Sin(Time.time * 28f) * 0.0022f;
                    bowOffset += new Vector3(tremor, tremor * 0.7f, 0f);
                }

                _weaponPivot.localPosition = _weaponPivotBaseLocalPos + bobOffset + bowOffset;
                _weaponPivot.localRotation = _weaponPivotBaseLocalRot * bowRot;
                return;
            }

            _weaponPivot.localPosition = _weaponPivotBaseLocalPos + bobOffset;
            _weaponPivot.localRotation = _weaponPivotBaseLocalRot;
        }

        private void EnsureInitialized()
        {
            if (_config == null)
            {
                _config = JsonConfigLoader.LoadCombatAndNoise(_combatConfigJson);
            }

            if (_combatState == null)
            {
                _combatState = new PlayerCombatState(_config);
            }

            if (_noiseBus == null)
            {
                _noiseBus = new NoiseEventBus();
            }
        }

        private void EnsureTracerRenderer()
        {
            if (_tracerLine != null)
            {
                return;
            }

            var tracerGo = new GameObject("CombatTracerLine");
            tracerGo.transform.SetParent(transform, false);
            _tracerLine = tracerGo.AddComponent<LineRenderer>();
            _tracerLine.positionCount = 2;
            _tracerLine.useWorldSpace = true;
            _tracerLine.enabled = false;
            _tracerLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tracerLine.receiveShadows = false;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader != null)
            {
                _tracerLine.material = new Material(shader);
            }
        }

        private void ShowTracer(Vector3 start, Vector3 end, Color color, float width)
        {
            EnsureTracerRenderer();
            if (_tracerLine == null)
            {
                return;
            }

            _tracerLine.startWidth = width;
            _tracerLine.endWidth = width * 0.5f;
            _tracerLine.startColor = color;
            _tracerLine.endColor = color;
            if (_tracerLine.material != null)
            {
                _tracerLine.material.color = color;
            }

            _tracerLine.SetPosition(0, start);
            _tracerLine.SetPosition(1, end);
            _tracerLine.enabled = true;
            _tracerRemaining = _tracerDurationSeconds;
        }
    }
}
