using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative rattling tin-can tripwire trap placed on approaches to a Raider Outpost.
    /// Walking through it triggers a ~45m TripwireAlarm NoiseEvent and alerts the entire outpost squad.
    /// Players can bypass it or quietly disarm it with [E].
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class RaiderTripwireInteractable : MonoBehaviour
    {
        [SerializeField] private float _noiseRadiusMeters = 45.0f;
        [SerializeField] private float _disarmRangeMeters = 2.8f;
        [SerializeField] private Renderer[] _highlightRenderers;

        private RaiderOutpostRuntime _ownerRuntime;
        private RaidGameCoordinator _cachedCoordinator;
        private BoxCollider _triggerCollider;
        private MaterialPropertyBlock _propBlock;
        private Vector3 _initialVisualLocalPos;
        private Quaternion _initialVisualLocalRot = Quaternion.identity;
        private Transform _visualRoot;
        private readonly List<RaidGameCoordinator.SquadCombatTarget> _squadTargetsBuffer = new List<RaidGameCoordinator.SquadCombatTarget>(4);
        private long _alarmTickCounter = 1;
        private float _nextProximityCheckTime;

        public int TripwireIndex { get; private set; }
        public bool IsTriggered { get; private set; }
        public bool IsDisarmed { get; private set; }
        public bool IsArmed => !IsTriggered && !IsDisarmed;
        public float NoiseRadiusMeters => _noiseRadiusMeters;
        public float DisarmRangeMeters => _disarmRangeMeters;

        private bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        private void Awake()
        {
            _propBlock = new MaterialPropertyBlock();
            ResolveVisualAndTrigger();
            ApplyVisualState();
        }

        public void Configure(int tripwireIndex, float noiseRadiusMeters, RaiderOutpostRuntime ownerRuntime)
        {
            TripwireIndex = Mathf.Max(0, tripwireIndex);
            _noiseRadiusMeters = noiseRadiusMeters > 1f ? noiseRadiusMeters : 45.0f;
            _ownerRuntime = ownerRuntime;
            IsTriggered = false;
            IsDisarmed = false;
            ResolveVisualAndTrigger();
            ApplyVisualState();
        }

        public bool IsPlayerInDisarmRange(Vector3 playerPosition)
        {
            if (!IsArmed)
            {
                return false;
            }

            Vector3 delta = transform.position - playerPosition;
            if (Mathf.Abs(delta.y) > 2.2f)
            {
                return false;
            }

            delta.y = 0f;
            return delta.sqrMagnitude <= (_disarmRangeMeters * _disarmRangeMeters);
        }

        public string GetDisarmPrompt()
        {
            return IsArmed ? "Stolperdraht entschärfen [E]" : string.Empty;
        }

        public bool TryDisarmOnHost(RaidGameCoordinator coordinator)
        {
            if (!IsAuthority || !IsArmed)
            {
                return false;
            }

            IsDisarmed = true;
            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            ApplyVisualState();

            RaidGameCoordinator coord = ResolveCoordinator();
            ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
            audio?.PlayFlashlightClick();
            coord?.ShowToast("Stolperdraht leise entschärft.", 2.6f);
            coord?.NotifyTripwireStateChangedOnHost();
            return true;
        }

        public void TriggerAlarmOnHost(Vector3 triggerPosition, RaidGameCoordinator coordinator)
        {
            if (!IsAuthority || !IsArmed)
            {
                return;
            }

            IsTriggered = true;
            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            ApplyVisualState();

            RaidGameCoordinator coord = ResolveCoordinator();
            double simClock = coord != null ? coord.CurrentRaidElapsedSeconds : Time.timeAsDouble;
            if (coord != null && coord.NoiseBus != null)
            {
                coord.NoiseBus.Emit(
                    new SimVector3(transform.position.x, transform.position.y, transform.position.z),
                    _noiseRadiusMeters,
                    0.96f,
                    NoiseSourceType.TripwireAlarm,
                    simClock,
                    _alarmTickCounter++,
                    CombatFaction.Player,
                    0);
            }

            ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
            audio?.PlayTripwireRattle(transform.position);
            _ownerRuntime?.TriggerOutpostSquadAlarm(triggerPosition, CombatFaction.Player, 0);
            const string alarmToast = "STOLPERDRAHT AUSGELÖST! Die Raider sind alarmiert!";
            coord?.ShowToast(alarmToast, 3.8f);
            if (coord != null)
            {
                RaidAuthorityNetworkState netAuth = coord.GetComponent<RaidAuthorityNetworkState>();
                if (netAuth != null && netAuth.IsSpawned && netAuth.IsServer && netAuth.NetworkManager != null)
                {
                    ulong hostId = netAuth.NetworkManager.LocalClientId;
                    IReadOnlyList<ulong> clientIds = netAuth.NetworkManager.ConnectedClientsIds;
                    for (int i = 0; i < clientIds.Count; i++)
                    {
                        if (clientIds[i] != hostId)
                        {
                            netAuth.NotifyClientToastClientRpc(
                                alarmToast,
                                3.8f,
                                netAuth.RpcTarget.Single(clientIds[i], RpcTargetUse.Temp));
                        }
                    }
                }
            }
            coord?.NotifyTripwireStateChangedOnHost();
        }

        public void ApplyClientReplicatedState(bool triggered, bool disarmed)
        {
            bool newlyTriggered = triggered && !IsTriggered;
            bool newlyDisarmed = disarmed && !IsDisarmed && !triggered;
            IsTriggered = triggered;
            IsDisarmed = disarmed && !triggered;
            ApplyVisualState();

            if (!IsAuthority)
            {
                if (newlyTriggered)
                {
                    RaidGameCoordinator coord = ResolveCoordinator();
                    ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayTripwireRattle(transform.position);
                }
                else if (newlyDisarmed)
                {
                    RaidGameCoordinator coord = ResolveCoordinator();
                    ZseProceduralAudio audio = coord != null ? coord.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayFlashlightClick();
                }
            }
        }

        private void Update()
        {
            if (!IsAuthority || !IsArmed)
            {
                return;
            }

            if (Time.time < _nextProximityCheckTime)
            {
                return;
            }

            _nextProximityCheckTime = Time.time + 0.08f;
            RaidGameCoordinator coord = ResolveCoordinator();
            if (coord == null || coord.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            _squadTargetsBuffer.Clear();
            coord.GatherLivingSquadTargetsNonAlloc(_squadTargetsBuffer);
            for (int i = 0; i < _squadTargetsBuffer.Count; i++)
            {
                Vector3 playerPos = _squadTargetsBuffer[i].Position;
                Vector3 localPos = transform.InverseTransformPoint(playerPos);
                if (Mathf.Abs(localPos.x) <= 0.85f &&
                    Mathf.Abs(localPos.z) <= 0.45f &&
                    localPos.y >= -0.6f &&
                    localPos.y <= 1.8f)
                {
                    TriggerAlarmOnHost(playerPos, coord);
                    return;
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsAuthority || !IsArmed || other == null)
            {
                return;
            }

            ThirdPersonCapsuleController player = other.GetComponentInParent<ThirdPersonCapsuleController>();
            if (player == null || player.CameraLifeState != PlayerLifeState.Alive)
            {
                return;
            }

            RaidGameCoordinator coord = ResolveCoordinator();
            if (coord != null && coord.CurrentPhase == GameLoopPhase.InRaid)
            {
                TriggerAlarmOnHost(player.transform.position, coord);
            }
        }

        private void ResolveVisualAndTrigger()
        {
            if (_triggerCollider == null)
            {
                _triggerCollider = GetComponent<BoxCollider>();
                if (_triggerCollider == null)
                {
                    _triggerCollider = gameObject.AddComponent<BoxCollider>();
                }
            }

            _triggerCollider.isTrigger = true;
            _triggerCollider.center = new Vector3(0f, 0.35f, 0f);
            _triggerCollider.size = new Vector3(1.68f, 0.85f, 0.65f);

            if (_visualRoot == null)
            {
                Transform child = transform.childCount > 0 ? transform.GetChild(0) : null;
                if (child != null)
                {
                    _visualRoot = child;
                    _initialVisualLocalPos = child.localPosition;
                    _initialVisualLocalRot = child.localRotation;
                }
            }

            if (_highlightRenderers == null || _highlightRenderers.Length == 0)
            {
                _highlightRenderers = GetComponentsInChildren<Renderer>(includeInactive: true);
            }
        }

        private void ApplyVisualState()
        {
            if (_triggerCollider != null)
            {
                _triggerCollider.enabled = IsArmed;
            }

            if (_visualRoot != null)
            {
                if (IsArmed)
                {
                    _visualRoot.localPosition = _initialVisualLocalPos;
                    _visualRoot.localRotation = _initialVisualLocalRot;
                }
                else if (IsDisarmed)
                {
                    _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, -0.09f, 0f);
                    _visualRoot.localRotation = _initialVisualLocalRot * Quaternion.Euler(14f, 0f, 0f);
                }
                else
                {
                    _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, -0.06f, 0f);
                    _visualRoot.localRotation = _initialVisualLocalRot * Quaternion.Euler(32f, 8f, 12f);
                }
            }

            if (_highlightRenderers == null || _highlightRenderers.Length == 0)
            {
                return;
            }

            if (_propBlock == null)
            {
                _propBlock = new MaterialPropertyBlock();
            }

            for (int i = 0; i < _highlightRenderers.Length; i++)
            {
                Renderer r = _highlightRenderers[i];
                if (r == null)
                {
                    continue;
                }

                if (IsArmed)
                {
                    r.SetPropertyBlock(null);
                }
                else
                {
                    Color tint = IsTriggered
                        ? new Color(0.68f, 0.24f, 0.20f, 1f)
                        : new Color(0.38f, 0.40f, 0.42f, 1f);
                    r.GetPropertyBlock(_propBlock);
                    _propBlock.SetColor("_BaseColor", tint);
                    r.SetPropertyBlock(_propBlock);
                }
            }
        }

        private RaidGameCoordinator ResolveCoordinator()
        {
            if (_cachedCoordinator == null)
            {
                _cachedCoordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            return _cachedCoordinator;
        }
    }
}
