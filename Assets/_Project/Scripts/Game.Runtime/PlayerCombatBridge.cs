using System;
using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative combat bridge connecting Unity physics/visuals to pure-C# <see cref="PlayerCombatState"/>
    /// and the shared <see cref="NoiseEventBus"/>.
    /// </summary>
    public sealed class PlayerCombatBridge : MonoBehaviour
    {
        [SerializeField] private TextAsset _combatConfigJson;
        [SerializeField] private float _muzzleHeight = 1.25f;
        [SerializeField] private float _tracerDurationSeconds = 0.12f;

        private CombatAndNoiseConfig _config;
        private PlayerCombatState _combatState;
        private NoiseEventBus _noiseBus;
        private LineRenderer _tracerLine;
        private float _tracerRemaining;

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

        public event Action<AttackAttemptResult, bool> AttackResolved;
        public event Action<int> PlayerDamaged;
        public event Action PlayerDied;
        public event Action TargetKilled;

        private void Awake()
        {
            _config = JsonConfigLoader.LoadCombatAndNoise(_combatConfigJson);
            _combatState = new PlayerCombatState(_config);
            _noiseBus = new NoiseEventBus();
            EnsureTracerRenderer();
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
        }

        public void BindSharedNoiseBus(NoiseEventBus sharedBus)
        {
            _noiseBus = sharedBus ?? new NoiseEventBus();
        }

        public void InitializeForRaid(ActiveRaidLoadout loadout, string ammoItemId)
        {
            EnsureInitialized();
            _combatState.ResetFromRaidLoadout(loadout, ammoItemId);
            if (_tracerLine != null)
            {
                _tracerLine.enabled = false;
            }
        }

        public bool TickLocomotionAndTimers(double deltaSeconds, bool isMoving, bool wantsSprint)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return _combatState.IsSprinting;
            }

            Vector3 pos = transform.position;
            return _combatState.Tick(deltaSeconds, isMoving, wantsSprint, new SimVector3(pos.x, pos.y, pos.z), _noiseBus);
        }

        public bool RequestSwitchWeapon(ActiveWeaponSlot slot)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return false;
            }

            return _combatState.SwitchWeapon(slot);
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

        public AttackAttemptResult RequestAttack(Vector3 aimDirection)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.Dead);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            Vector3 origin = transform.position + (Vector3.up * _muzzleHeight);
            var simOrigin = new SimVector3(origin.x, origin.y, origin.z);

            AttackAttemptResult result = _combatState.TryAttack(simOrigin, _noiseBus);
            if (!result.Succeeded)
            {
                AttackResolved?.Invoke(result, false);
                return result;
            }

            bool hitTarget = result.WeaponSlot == ActiveWeaponSlot.Firearm
                ? ResolveFirearmHit(origin, dir, result)
                : ResolveMeleeHit(origin, dir, result);

            AttackResolved?.Invoke(result, hitTarget);
            return result;
        }

        public int RequestApplyDamage(int damage)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return 0;
            }

            int applied = _combatState.ApplyDamage(damage);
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

        public void SyncRemainingAmmoToLoadout(ActiveRaidLoadout loadout, string ammoItemId)
        {
            if (loadout == null || _combatState == null || string.IsNullOrWhiteSpace(ammoItemId))
            {
                return;
            }

            int carried = loadout.CarriedItems.GetCount(ammoItemId);
            int remaining = _combatState.TotalAmmo;
            int spent = carried - remaining;
            if (spent > 0)
            {
                loadout.CarriedItems.RemoveUpTo(ammoItemId, spent);
            }
            else if (spent < 0)
            {
                loadout.CarriedItems.TryAdd(ammoItemId, -spent);
            }
        }

        private bool ResolveFirearmHit(Vector3 origin, Vector3 direction, AttackAttemptResult result)
        {
            Vector3 endPoint = origin + (direction * result.RangeMeters);
            bool hitAny = false;

            if (Physics.Raycast(origin, direction, out RaycastHit hit, result.RangeMeters, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                endPoint = hit.point;
                IDamageableTarget target = hit.collider.GetComponentInParent<IDamageableTarget>();
                if (target != null && target.IsAlive)
                {
                    hitAny = true;
                    bool killed = target.ApplyHostDamage(result.Damage, hit.point);
                    if (killed)
                    {
                        TargetKilled?.Invoke();
                    }
                }
            }

            ShowTracer(origin, endPoint, new Color(1.0f, 0.82f, 0.32f, 1.0f), 0.045f);
            return hitAny;
        }

        private bool ResolveMeleeHit(Vector3 origin, Vector3 direction, AttackAttemptResult result)
        {
            Vector3 center = origin + (direction * (result.RangeMeters * 0.55f));
            Collider[] hits = Physics.OverlapSphere(center, result.RangeMeters * 0.65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            IDamageableTarget closest = null;
            float bestDistSq = float.MaxValue;
            Vector3 closestPoint = origin + (direction * result.RangeMeters);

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
                bool killed = closest.ApplyHostDamage(result.Damage, closestPoint);
                if (killed)
                {
                    TargetKilled?.Invoke();
                }
            }

            Vector3 swingStart = origin + (Vector3.Cross(Vector3.up, direction).normalized * -0.55f) + (direction * 0.65f);
            Vector3 swingEnd = origin + (Vector3.Cross(Vector3.up, direction).normalized * 0.55f) + (direction * result.RangeMeters * 0.8f);
            ShowTracer(swingStart, swingEnd, hitAny ? new Color(0.85f, 0.25f, 0.2f, 1f) : new Color(0.82f, 0.84f, 0.82f, 0.9f), 0.08f);
            return hitAny;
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
