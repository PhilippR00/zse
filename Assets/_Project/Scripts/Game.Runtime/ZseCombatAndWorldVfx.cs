using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Spawns palette-disciplined URP particle VFX: combat impact bursts and weapon-aware muzzle smoke
    /// (dimmed/reduced wisps when a Suppressor is mounted, fuller plume for 12G shotgun).
    /// </summary>
    public sealed class ZseCombatAndWorldVfx : MonoBehaviour
    {
        [SerializeField] private Material _particleMaterialAsset;

        private PlayerCombatBridge _combat;
        private ParticleSystem _hitBurstPs;
        private ParticleSystem _muzzleSmokePs;
        private Material _particleMat;
        private bool _ownsParticleMat;
        private Camera _cachedMainCamera;

        public int LastMuzzleSmokeEmitCount { get; private set; }
        public bool LastMuzzleSmokeSuppressed { get; private set; }

        private void Awake()
        {
            if (_particleMaterialAsset != null)
            {
                _particleMat = _particleMaterialAsset;
                _ownsParticleMat = false;
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null)
                {
                    _particleMat = new Material(shader);
                    _particleMat.SetColor("_BaseColor", Color.white);
                    _ownsParticleMat = true;
                }
            }

            _hitBurstPs = CreateBurstSystem("VFX_ImpactBurst", 0.22f, 0.38f, 3.8f, ZseArtPalette.MedicalInfectionRed);
            _muzzleSmokePs = CreateBurstSystem("VFX_MuzzleSmoke", 0.16f, 0.45f, 1.6f, ZseArtPalette.WeatheredPlaster);
        }

        private void OnEnable()
        {
            _combat = FindAnyObjectByType<PlayerCombatBridge>();
            if (_combat != null)
            {
                _combat.AttackResolved += HandleAttackResolved;
            }
        }

        private void OnDisable()
        {
            if (_combat != null)
            {
                _combat.AttackResolved -= HandleAttackResolved;
            }
        }

        private void OnDestroy()
        {
            if (_ownsParticleMat && _particleMat != null)
            {
                Destroy(_particleMat);
                _particleMat = null;
                _ownsParticleMat = false;
            }
        }

        public void EmitImpactAt(Vector3 position, bool isFlesh)
        {
            if (_hitBurstPs == null) return;
            _hitBurstPs.transform.position = position;
            ParticleSystem.MainModule main = _hitBurstPs.main;
            main.startColor = isFlesh ? ZseArtPalette.MedicalInfectionRed : ZseArtPalette.QuarantineAmber;
            _hitBurstPs.Emit(isFlesh ? 16 : 10);
        }

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            if (!result.Succeeded || _combat == null) return;

            if (_cachedMainCamera == null)
            {
                _cachedMainCamera = Camera.main;
            }

            if (result.WeaponSlot == ActiveWeaponSlot.Firearm && _muzzleSmokePs != null)
            {
                WeaponStatsSnapshot stats = _combat.ActiveFirearmStats;
                bool suppressed = stats.IsSuppressed;
                bool isShotgun = result.PelletCount > 1;

                Vector3 pos = _combat.ActiveMuzzleWorldPosition;
                if (pos.sqrMagnitude < 0.0001f)
                {
                    Camera cam = _cachedMainCamera;
                    pos = cam != null
                        ? cam.transform.position + cam.transform.forward * 0.72f + cam.transform.right * 0.18f - cam.transform.up * 0.14f
                        : _combat.transform.position + Vector3.up * 1.55f + _combat.transform.forward * 0.75f;
                }

                ParticleSystem.MainModule main = _muzzleSmokePs.main;
                if (suppressed)
                {
                    main.startSize = 0.07f;
                    main.startLifetime = 0.25f;
                    main.startSpeed = 0.65f;
                    main.startColor = ZseArtPalette.AsphaltSlate;
                    LastMuzzleSmokeEmitCount = 2;
                }
                else if (isShotgun)
                {
                    main.startSize = 0.22f;
                    main.startLifetime = 0.55f;
                    main.startSpeed = 2.1f;
                    main.startColor = ZseArtPalette.WeatheredPlaster;
                    LastMuzzleSmokeEmitCount = 12;
                }
                else
                {
                    main.startSize = 0.16f;
                    main.startLifetime = 0.45f;
                    main.startSpeed = 1.6f;
                    main.startColor = ZseArtPalette.WeatheredPlaster;
                    LastMuzzleSmokeEmitCount = 7;
                }

                LastMuzzleSmokeSuppressed = suppressed;
                _muzzleSmokePs.transform.position = pos;
                _muzzleSmokePs.Emit(LastMuzzleSmokeEmitCount);
            }

            if (hitTarget)
            {
                Camera cam = _cachedMainCamera;
                Vector3 hitPos = cam != null
                    ? cam.transform.position + cam.transform.forward * (result.WeaponSlot == ActiveWeaponSlot.Melee ? 1.8f : 6.0f)
                    : _combat.transform.position + _combat.transform.forward * 2.0f + Vector3.up * 1.3f;
                EmitImpactAt(hitPos, isFlesh: true);
            }
        }

        private ParticleSystem CreateBurstSystem(string goName, float size, float lifetime, float speed, Color color)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startSize = size;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startColor = color;
            main.gravityModifier = 0.85f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null && _particleMat != null)
            {
                psr.sharedMaterial = _particleMat;
            }

            return ps;
        }
    }
}
