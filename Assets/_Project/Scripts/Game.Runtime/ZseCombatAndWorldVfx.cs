using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Centralized Zero-GC combat VFX, Forward+ muzzle light, URP decal ringbuffer,
    /// and pooled world-tracer pipeline shared across first-person weapons, raiders,
    /// and co-op remote avatars. All colors strictly follow ZseArtPalette.
    /// </summary>
    public sealed class ZseCombatAndWorldVfx : MonoBehaviour
    {
        public const int MaxBloodDecals = 32;
        public const int MaxBulletHoleDecals = 32;

        private const int MaxMuzzleLights = 4;
        private const int MaxWorldTracers = 8;
        private const int MaxScreamRings = 4;
        private const int ScreamRingSegments = 24;
        private const float ScreamRingDurationSeconds = 0.65f;
        private const int MaxDecalRaycastHits = 12;
        private const float AtlasDecalUvScale = 0.484f;
        private const float AtlasUvMargin = 0.008f;

        private const float SurfaceTypeTransparent = 1f;
        private const float BlendModeAlpha = 0f;
        private const float BlendModeAdditive = 2f;

        private struct MuzzleLightSlot
        {
            public Light Light;
            public float RemainingSeconds;
            public float DurationSeconds;
            public float InitialIntensity;
        }

        private struct ScreamRingSlot
        {
            public LineRenderer Ring;
            public float RemainingSeconds;
        }

        [SerializeField] private Material _particleMaterialAsset;

        private readonly List<Material> _ownedFallbackMaterials = new List<Material>(8);
        private readonly MuzzleLightSlot[] _muzzleLights = new MuzzleLightSlot[MaxMuzzleLights];
        private readonly CombatTracerPresenter[] _worldTracers = new CombatTracerPresenter[MaxWorldTracers];
        private readonly ScreamRingSlot[] _screamRings = new ScreamRingSlot[MaxScreamRings];
        private readonly DecalProjector[] _bloodDecalPool = new DecalProjector[MaxBloodDecals];
        private readonly DecalProjector[] _bulletHoleDecalPool = new DecalProjector[MaxBulletHoleDecals];
        private readonly RaycastHit[] _decalRaycastHits = new RaycastHit[MaxDecalRaycastHits];

        private PlayerCombatBridge _combat;
        private Transform _decalPoolRoot;
        private Transform _lightPoolRoot;
        private Transform _tracerPoolRoot;
        private Transform _screamRingPoolRoot;

        private Material _muzzleFlashMat;
        private Material _smokeDustMat;
        private Material _bloodSprayMat;
        private Material _sparksMat;
        private Material _debrisMat;
        private Material _decalBloodMat;
        private Material _decalBulletHoleMat;

        private ParticleSystem _muzzleFlashPs;
        private ParticleSystem _muzzleFlashConePs;
        private ParticleSystem _muzzleSmokePs;
        private ParticleSystem _barrelAfterSmokePs;
        private ParticleSystem _bloodSprayPs;
        private ParticleSystem _surfaceSparksPs;
        private ParticleSystem _surfaceDebrisPs;
        private ParticleSystem _surfaceDustPs;

        private ParticleSystem.TextureSheetAnimationModule _muzzleFlashTsa;
        private ParticleSystem.TextureSheetAnimationModule _muzzleFlashConeTsa;
        private ParticleSystem.TextureSheetAnimationModule _muzzleSmokeTsa;
        private ParticleSystem.TextureSheetAnimationModule _barrelAfterSmokeTsa;
        private ParticleSystem.TextureSheetAnimationModule _bloodSprayTsa;
        private ParticleSystem.TextureSheetAnimationModule _surfaceSparksTsa;
        private ParticleSystem.TextureSheetAnimationModule _surfaceDebrisTsa;
        private ParticleSystem.TextureSheetAnimationModule _surfaceDustTsa;

        private int _muzzleLightCursor;
        private int _worldTracerCursor;
        private int _screamRingCursor;
        private int _bloodDecalCursor;
        private int _bulletHoleDecalCursor;
        private int _activeBloodDecalCount;
        private int _activeBulletHoleDecalCount;

        private int _lastDirectFpMuzzleFrame = -1;
        private int _lastDirectImpactFrame = -1;
        private Vector3 _lastDirectImpactPoint;
        private CombatSurfaceType _lastDirectImpactSurface;
        private bool _poolsInitialized;

        public int LastMuzzleSmokeEmitCount { get; private set; }
        public bool LastMuzzleSmokeSuppressed { get; private set; }
        public int ActiveBloodDecalCount => _activeBloodDecalCount;
        public int ActiveBulletHoleDecalCount => _activeBulletHoleDecalCount;
        public int TotalActiveDecalCount => _activeBloodDecalCount + _activeBulletHoleDecalCount;
        public int MaxDecalPoolCapacity => MaxBloodDecals + MaxBulletHoleDecals;
        public Vector3 LastImpactPoint { get; private set; }
        public CombatSurfaceType LastImpactSurface { get; private set; }
        public CombatHitZone LastImpactHitZone { get; private set; }
        public int ActiveMuzzleLightCount { get; private set; }
        public bool LastMuzzleLightTriggered { get; private set; }
        public int TotalImpactEmitCount { get; private set; }
        public int TotalMuzzleFireCount { get; private set; }
        public bool LastAfterSmokeEmitted { get; private set; }
        public int TotalScreamRingCount { get; private set; }

        public static ZseCombatAndWorldVfx FindOrResolve(ref ZseCombatAndWorldVfx cached)
        {
            if (cached != null)
            {
                return cached;
            }

            cached = FindAnyObjectByType<ZseCombatAndWorldVfx>();
            return cached;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            TryBindCombatBridge();
        }

        private void OnDisable()
        {
            UnbindCombatBridge();
        }

        private void OnDestroy()
        {
            UnbindCombatBridge();

            for (int i = 0; i < _worldTracers.Length; i++)
            {
                if (_worldTracers[i] != null)
                {
                    _worldTracers[i].Dispose();
                    _worldTracers[i] = null;
                }
            }

            for (int i = 0; i < _ownedFallbackMaterials.Count; i++)
            {
                Material m = _ownedFallbackMaterials[i];
                if (m != null)
                {
                    Destroy(m);
                }
            }
            _ownedFallbackMaterials.Clear();
        }

        private float _nextCombatRebindTime;

        private void Update()
        {
            if (_combat == null && Time.unscaledTime >= _nextCombatRebindTime)
            {
                _nextCombatRebindTime = Time.unscaledTime + 0.5f;
                TryBindCombatBridge();
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            int activeLights = 0;
            for (int i = 0; i < _muzzleLights.Length; i++)
            {
                Light l = _muzzleLights[i].Light;
                if (l == null || _muzzleLights[i].RemainingSeconds <= 0f)
                {
                    continue;
                }

                float remaining = _muzzleLights[i].RemainingSeconds - dt;
                if (remaining <= 0f)
                {
                    _muzzleLights[i].RemainingSeconds = 0f;
                    l.intensity = 0f;
                    l.enabled = false;
                }
                else
                {
                    _muzzleLights[i].RemainingSeconds = remaining;
                    float dur = Mathf.Max(0.001f, _muzzleLights[i].DurationSeconds);
                    float norm = Mathf.Clamp01(remaining / dur);
                    l.intensity = _muzzleLights[i].InitialIntensity * (norm * norm);
                    activeLights++;
                }
            }
            ActiveMuzzleLightCount = activeLights;

            for (int i = 0; i < _worldTracers.Length; i++)
            {
                CombatTracerPresenter tracer = _worldTracers[i];
                if (tracer != null && tracer.IsActive)
                {
                    tracer.Tick(dt);
                }
            }

            TickScreamRings(dt);
        }

        public void PlayMuzzleFire(in CombatMuzzleFireEvent evt)
        {
            EnsureInitialized();

            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(evt.WeaponId, evt.Attachments);
            Vector3 fwd = evt.MuzzleForward.sqrMagnitude > 0.0001f ? evt.MuzzleForward.normalized : Vector3.forward;
            Vector3 up = evt.MuzzleUp.sqrMagnitude > 0.0001f ? evt.MuzzleUp.normalized : Vector3.up;
            Vector3 right = evt.MuzzleRight.sqrMagnitude > 0.0001f
                ? evt.MuzzleRight.normalized
                : Vector3.Cross(up, fwd).normalized;
            if (right.sqrMagnitude < 0.0001f)
            {
                right = Vector3.right;
            }

            float scale = Mathf.Max(0.15f, profile.MuzzleFlashScale);
            if (evt.IsFirstPerson)
            {
                scale *= 0.85f;
                _lastDirectFpMuzzleFrame = Time.frameCount;
            }

            bool isSuppressed = profile.IsSuppressed;
            bool isShotgun = evt.PelletCount > 1 || string.Equals(evt.WeaponId, "gun_shotgun_12g", System.StringComparison.OrdinalIgnoreCase);

            // 1. Muzzle Flash (2x2 atlas: 0 Front-Star, 1 Side-Cone, 2 MuzzleBrake-V-Jet, 3 Suppressor-Micro-Spark)
            if (isSuppressed)
            {
                EmitFlashBillboard(
                    tileIndex: 3,
                    position: evt.MuzzlePosition + fwd * 0.03f,
                    velocity: fwd * 0.35f,
                    size: 0.14f * Mathf.Max(0.75f, scale * 2.2f),
                    lifetime: 0.045f,
                    color: Color.Lerp(ZseArtPalette.QuarantineAmber, ZseArtPalette.WeatheredPlaster, 0.35f),
                    rotationDeg: Random.Range(0f, 360f));
            }
            else
            {
                // Front star flare
                EmitFlashBillboard(
                    tileIndex: 0,
                    position: evt.MuzzlePosition + fwd * 0.03f,
                    velocity: fwd * 0.35f,
                    size: 0.24f * scale,
                    lifetime: 0.040f,
                    color: Color.Lerp(ZseArtPalette.AutumnSunWarm, ZseArtPalette.FlashlightBeamWarm, 0.55f),
                    rotationDeg: Random.Range(0f, 360f));

                // Stretched forward flame cone (compact tactical jet)
                EmitFlashCone(
                    tileIndex: 1,
                    position: evt.MuzzlePosition + fwd * (0.06f * scale),
                    velocity: fwd * (4.6f * scale),
                    size: 0.15f * scale,
                    lifetime: 0.044f,
                    color: Color.Lerp(ZseArtPalette.QuarantineAmber, ZseArtPalette.AutumnSunWarm, 0.45f));

                // MuzzleBrake compensator V-jets (compact port side flames)
                if (profile.HasMuzzleBrakeJets)
                {
                    EmitFlashBillboard(
                        tileIndex: 2,
                        position: evt.MuzzlePosition + fwd * 0.025f,
                        velocity: fwd * 0.35f,
                        size: 0.25f * scale,
                        lifetime: 0.046f,
                        color: ZseArtPalette.AutumnSunWarm,
                        rotationDeg: Random.Range(-10f, 10f));

                    Vector3 leftJet = (-right * 0.86f + fwd * 0.32f).normalized;
                    Vector3 rightJet = (right * 0.86f + fwd * 0.32f).normalized;
                    EmitFlashCone(1, evt.MuzzlePosition + leftJet * 0.04f, leftJet * (4.0f * scale), 0.12f * scale, 0.042f, ZseArtPalette.QuarantineAmber);
                    EmitFlashCone(1, evt.MuzzlePosition + rightJet * 0.04f, rightJet * (4.0f * scale), 0.12f * scale, 0.042f, ZseArtPalette.QuarantineAmber);
                }

                // Hot propellant sparks escaping the muzzle
                int sparkCount = isShotgun ? 8 : 4;
                for (int i = 0; i < sparkCount; i++)
                {
                    Vector3 spread = (fwd + right * Random.Range(-0.32f, 0.32f) + up * Random.Range(-0.24f, 0.28f)).normalized;
                    float spd = Random.Range(7.5f, 16.0f) * Mathf.Clamp(scale, 0.7f, 1.4f);
                    Color sparkColor = i % 2 == 0 ? ZseArtPalette.AutumnSunWarm : ZseArtPalette.QuarantineAmber;
                    EmitSpark(tileIndex: i % 3 == 0 ? 3 : 0, evt.MuzzlePosition, spread * spd, Random.Range(0.025f, 0.055f), Random.Range(0.06f, 0.14f), sparkColor);
                }
            }

            // 2. Gunpowder smoke burst (preserves Milestone42 suppressed <= 3 contract)
            int smokeCount = ComputeMuzzleSmokeCount(evt.WeaponId, isSuppressed, isShotgun);
            LastMuzzleSmokeEmitCount = smokeCount;
            LastMuzzleSmokeSuppressed = isSuppressed;

            if (_muzzleSmokePs != null)
            {
                SetTileStartFrame(ref _muzzleSmokeTsa, 0);
                Color smokeColor = isSuppressed
                    ? new Color(ZseArtPalette.AsphaltSlate.r, ZseArtPalette.AsphaltSlate.g, ZseArtPalette.AsphaltSlate.b, 0.42f)
                    : new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, isShotgun ? 0.52f : 0.40f);

                for (int i = 0; i < smokeCount; i++)
                {
                    Vector3 dir = (fwd + right * Random.Range(-0.45f, 0.45f) + up * Random.Range(-0.10f, 0.48f)).normalized;
                    float spd = isSuppressed
                        ? Random.Range(0.45f, 0.90f)
                        : isShotgun
                            ? Random.Range(1.4f, 3.0f)
                            : Random.Range(1.0f, 2.3f);

                    var ep = new ParticleSystem.EmitParams
                    {
                        position = evt.MuzzlePosition + fwd * Random.Range(0.02f, 0.12f),
                        velocity = dir * spd,
                        startSize = isSuppressed
                            ? Random.Range(0.06f, 0.09f)
                            : isShotgun
                                ? Random.Range(0.18f, 0.28f)
                                : Random.Range(0.12f, 0.21f),
                        startLifetime = isSuppressed
                            ? Random.Range(0.20f, 0.30f)
                            : isShotgun
                                ? Random.Range(0.42f, 0.68f)
                                : Random.Range(0.32f, 0.52f),
                        startColor = smokeColor,
                        rotation = Random.Range(0f, 360f)
                    };
                    _muzzleSmokePs.Emit(ep, 1);
                }
            }

            // 3. Forward+ pooled muzzle flash PointLight (strictly suppressed when Suppressor mounted)
            if (isSuppressed || profile.MuzzleLightIntensity <= 0.01f)
            {
                LastMuzzleLightTriggered = false;
            }
            else
            {
                TriggerMuzzleLight(
                    evt.MuzzlePosition + fwd * 0.14f,
                    profile.MuzzleLightIntensity,
                    profile.MuzzleLightRange,
                    Mathf.Clamp(profile.MuzzleLightDurationSeconds, 0.035f, 0.065f),
                    evt.IsFirstPerson);
                LastMuzzleLightTriggered = true;
            }

            TotalMuzzleFireCount++;
        }

        public void EmitBarrelAfterSmoke(Vector3 muzzlePos, Vector3 muzzleUp, float heat01, bool isFirstPerson = false)
        {
            EnsureInitialized();

            if (heat01 < CombatImpactRules.BarrelAfterSmokeThreshold01 || _barrelAfterSmokePs == null)
            {
                LastAfterSmokeEmitted = false;
                return;
            }

            Vector3 up = muzzleUp.sqrMagnitude > 0.0001f ? muzzleUp.normalized : Vector3.up;
            float normHeat = Mathf.Clamp01((heat01 - CombatImpactRules.BarrelAfterSmokeThreshold01) / (1f - CombatImpactRules.BarrelAfterSmokeThreshold01));
            int count = normHeat > 0.55f ? 2 : 1;

            SetTileStartFrame(ref _barrelAfterSmokeTsa, 1);
            float alpha = Mathf.Lerp(0.16f, 0.34f, normHeat) * (isFirstPerson ? 0.72f : 1.0f);
            Color tint = new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, alpha);

            for (int i = 0; i < count; i++)
            {
                var ep = new ParticleSystem.EmitParams
                {
                    position = muzzlePos + new Vector3(Random.Range(-0.012f, 0.012f), Random.Range(0f, 0.02f), Random.Range(-0.012f, 0.012f)),
                    velocity = (up + Vector3.up * 0.6f).normalized * Random.Range(0.28f, 0.52f) + new Vector3(Random.Range(-0.06f, 0.06f), 0f, Random.Range(-0.06f, 0.06f)),
                    startSize = (isFirstPerson ? Random.Range(0.065f, 0.11f) : Random.Range(0.09f, 0.15f)) * (0.85f + normHeat * 0.35f),
                    startLifetime = Random.Range(0.55f, 0.95f),
                    startColor = tint,
                    rotation = Random.Range(-18f, 18f)
                };
                _barrelAfterSmokePs.Emit(ep, 1);
            }

            LastAfterSmokeEmitted = true;
        }

        public void PlayImpact(in CombatImpactEvent evt)
        {
            EnsureInitialized();

            Vector3 normal = evt.HitNormal.sqrMagnitude > 0.0001f ? evt.HitNormal.normalized : Vector3.up;
            Vector3 attackDir = evt.AttackDirection.sqrMagnitude > 0.0001f ? evt.AttackDirection.normalized : -normal;
            CombatSurfaceType resolvedSurface = evt.SurfaceType == CombatSurfaceType.None
                ? (evt.IsEnvironmentHit ? CombatSurfaceType.ConcreteAsphalt : CombatSurfaceType.Flesh)
                : evt.SurfaceType;

            LastImpactPoint = evt.HitPoint;
            LastImpactSurface = resolvedSurface;
            LastImpactHitZone = evt.HitZone;
            TotalImpactEmitCount++;

            _lastDirectImpactFrame = Time.frameCount;
            _lastDirectImpactPoint = evt.HitPoint;
            _lastDirectImpactSurface = resolvedSurface;

            if (resolvedSurface == CombatSurfaceType.Flesh)
            {
                EmitFleshBloodImpact(evt, normal, attackDir);
                TryProjectBloodDecal(evt.HitPoint, attackDir, evt.HitZone == CombatHitZone.Head, evt.IsKill);
                return;
            }

            EmitEnvironmentSurfaceImpact(evt, resolvedSurface, normal);
            if (!evt.IsMelee)
            {
                PlaceBulletHoleDecal(evt.HitPoint, normal, resolvedSurface);
            }
        }

        public void EmitImpactAt(Vector3 position, bool isFlesh)
        {
            var evt = new CombatImpactEvent
            {
                HitPoint = position,
                HitNormal = Vector3.up,
                AttackDirection = Vector3.forward,
                SurfaceType = isFlesh ? CombatSurfaceType.Flesh : CombatSurfaceType.ConcreteAsphalt,
                HitZone = CombatHitZone.Body,
                WeaponId = string.Empty,
                Attachments = WeaponAttachmentFlags.None,
                PelletCount = 1,
                IsMelee = false,
                IsBlade = false,
                IsKill = false,
                IsLocalPlayerAttacker = true,
                IsEnvironmentHit = !isFlesh
            };
            PlayImpact(in evt);
        }

        public void PlaceBulletHoleDecal(Vector3 hitPoint, Vector3 hitNormal, CombatSurfaceType surface)
        {
            EnsureInitialized();
            if (surface == CombatSurfaceType.None || surface == CombatSurfaceType.Flesh)
            {
                return;
            }

            DecalProjector projector = _bulletHoleDecalPool[_bulletHoleDecalCursor];
            _bulletHoleDecalCursor = (_bulletHoleDecalCursor + 1) % MaxBulletHoleDecals;
            if (projector == null)
            {
                return;
            }

            if (_activeBulletHoleDecalCount < MaxBulletHoleDecals)
            {
                _activeBulletHoleDecalCount++;
            }

            Vector3 n = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;
            Vector3 tangentUp = Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
            float roll = Random.Range(0f, 360f);

            int tileX;
            int tileY;
            float sizeXY;
            float depth;
            switch (surface)
            {
                case CombatSurfaceType.Metal:
                    tileX = 1; tileY = 0; sizeXY = Random.Range(0.10f, 0.14f); depth = 0.22f;
                    break;
                case CombatSurfaceType.Wood:
                    tileX = 0; tileY = 1; sizeXY = Random.Range(0.14f, 0.18f); depth = 0.24f;
                    break;
                case CombatSurfaceType.DirtFoliage:
                    tileX = 1; tileY = 1; sizeXY = Random.Range(0.18f, 0.24f); depth = 0.26f;
                    break;
                default:
                    tileX = 0; tileY = 0; sizeXY = Random.Range(0.14f, 0.20f); depth = 0.24f;
                    break;
            }

            projector.transform.SetPositionAndRotation(hitPoint + n * 0.06f, Quaternion.LookRotation(-n, tangentUp) * Quaternion.Euler(0f, 0f, roll));
            projector.renderingLayerMask = ZseRenderingLayers.DecalMask;
            projector.pivot = new Vector3(0f, 0f, depth * 0.5f);
            projector.size = new Vector3(sizeXY, sizeXY, depth);
            projector.uvScale = new Vector2(AtlasDecalUvScale, AtlasDecalUvScale);
            projector.uvBias = ComputeDecalAtlasUvBias(tileX, tileY);
            projector.fadeFactor = 0.96f;
            projector.enabled = true;
        }

        public void TryProjectBloodDecal(Vector3 hitPoint, Vector3 attackDir, bool isHeadshot, bool isKill)
        {
            EnsureInitialized();
            Vector3 dir = attackDir.sqrMagnitude > 0.0001f ? attackDir.normalized : Vector3.forward;

            bool projectedWall = false;
            if (TryFindNearestEnvironmentHit(hitPoint, dir, 3.2f, out RaycastHit wallHit))
            {
                int wallTile = isHeadshot ? 2 : 0;
                float size = isHeadshot ? Random.Range(0.76f, 1.05f) : (isKill ? Random.Range(0.64f, 0.88f) : Random.Range(0.48f, 0.68f));
                PlaceBloodDecalAt(wallHit.point, wallHit.normal, wallTile, size, depth: 0.38f);
                projectedWall = true;
            }

            if (isHeadshot || isKill || !projectedWall)
            {
                Vector3 horiz = new Vector3(dir.x, 0f, dir.z);
                if (horiz.sqrMagnitude > 0.0001f)
                {
                    horiz.Normalize();
                }

                Vector3 downOrigin = hitPoint + Vector3.up * 0.25f + horiz * Random.Range(0.15f, 0.45f);
                if (TryFindNearestEnvironmentHit(downOrigin, Vector3.down, 2.8f, out RaycastHit floorHit))
                {
                    int floorTile = isKill ? (Random.value < 0.55f ? 1 : 3) : (Random.value < 0.5f ? 3 : 0);
                    float size = (isHeadshot || isKill) ? Random.Range(0.74f, 1.08f) : Random.Range(0.50f, 0.72f);
                    PlaceBloodDecalAt(floorHit.point, floorHit.normal, floorTile, size, depth: 0.42f);
                }
            }
        }

        public void SpawnWorldTracer(Vector3 start, Vector3 end, string weaponId, WeaponAttachmentFlags attachments, int pelletCount = 1)
        {
            EnsureInitialized();
            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(weaponId, attachments);
            if (profile.TracerSpeedMps <= 0.01f)
            {
                return;
            }

            Vector3 delta = end - start;
            float dist = delta.magnitude;
            if (dist < 0.20f)
            {
                return;
            }

            bool isSuppressed = profile.IsSuppressed;
            bool isHeavyRifle = string.Equals(weaponId, "gun_dmr_sks", System.StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(weaponId, "gun_sniper_308", System.StringComparison.OrdinalIgnoreCase);

            Color headColor = isSuppressed
                ? new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, 0.42f)
                : isHeavyRifle
                    ? ZseArtPalette.FlashlightBeamWarm
                    : Color.Lerp(ZseArtPalette.AutumnSunWarm, ZseArtPalette.FlashlightBeamWarm, 0.65f);

            Color tailColor = isSuppressed
                ? new Color(ZseArtPalette.AsphaltSlate.r, ZseArtPalette.AsphaltSlate.g, ZseArtPalette.AsphaltSlate.b, 0.16f)
                : new Color(ZseArtPalette.QuarantineAmber.r, ZseArtPalette.QuarantineAmber.g, ZseArtPalette.QuarantineAmber.b, 0.68f);

            int streakCount = pelletCount > 1 ? 2 : 1;
            Vector3 right = Vector3.Cross(Vector3.up, delta / dist).normalized;
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.right;
            }

            for (int i = 0; i < streakCount; i++)
            {
                CombatTracerPresenter slot = _worldTracers[_worldTracerCursor];
                _worldTracerCursor = (_worldTracerCursor + 1) % MaxWorldTracers;
                if (slot == null)
                {
                    continue;
                }

                Vector3 endPos = i == 0
                    ? end
                    : end + right * Random.Range(-0.18f, 0.18f) + Vector3.up * Random.Range(-0.14f, 0.14f);

                slot.ShowAnimatedSegment(
                    _tracerPoolRoot,
                    start,
                    endPos,
                    headColor,
                    tailColor,
                    Mathf.Max(0.012f, profile.TracerWidthMeters),
                    profile.TracerSpeedMps,
                    Mathf.Max(1.6f, profile.TracerLengthMeters));
            }
        }

        public void PlayHowlerScreamRing(Vector3 worldPos)
        {
            EnsureInitialized();
            int idx = _screamRingCursor;
            _screamRingCursor = (_screamRingCursor + 1) % MaxScreamRings;

            LineRenderer ring = _screamRings[idx].Ring;
            if (ring != null)
            {
                ring.transform.position = worldPos + (Vector3.up * 1.15f);
                ring.transform.localScale = new Vector3(0.4f, 1f, 0.4f);
                Color startCol = Color.Lerp(ZseArtPalette.WeatheredPlaster, ZseArtPalette.BloodStainDark, 0.52f);
                startCol.a = 0.55f;
                ring.startColor = startCol;
                ring.endColor = startCol;
                ring.widthMultiplier = 0.14f;
                ring.enabled = true;
                _screamRings[idx].RemainingSeconds = ScreamRingDurationSeconds;
            }

            Color dustTint = Color.Lerp(ZseArtPalette.WeatheredPlaster, ZseArtPalette.BloodStainDark, 0.35f);
            dustTint.a = 0.36f;
            EmitDustCluster(2, worldPos + (Vector3.up * 1.15f), Vector3.up, 6, dustTint, 0.24f, 0.46f);
            TotalScreamRingCount++;
        }

        public void ClearAllDecals()
        {
            for (int i = 0; i < _bloodDecalPool.Length; i++)
            {
                if (_bloodDecalPool[i] != null)
                {
                    _bloodDecalPool[i].enabled = false;
                }
            }
            for (int i = 0; i < _bulletHoleDecalPool.Length; i++)
            {
                if (_bulletHoleDecalPool[i] != null)
                {
                    _bulletHoleDecalPool[i].enabled = false;
                }
            }
            _activeBloodDecalCount = 0;
            _activeBulletHoleDecalCount = 0;
            _bloodDecalCursor = 0;
            _bulletHoleDecalCursor = 0;
        }

        private void EmitFleshBloodImpact(in CombatImpactEvent evt, Vector3 normal, Vector3 attackDir)
        {
            if (_bloodSprayPs == null)
            {
                return;
            }

            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(evt.WeaponId, evt.Attachments);
            float scale = Mathf.Clamp(profile.BloodScale, 0.6f, 1.8f);
            bool isHeadshot = evt.HitZone == CombatHitZone.Head;

            if (evt.IsMelee && evt.IsBlade)
            {
                // Fine directional blade slash spray (Tile 2)
                int bladeCount = isHeadshot ? 12 : (evt.IsKill ? 10 : 7);
                SetTileStartFrame(ref _bloodSprayTsa, 2);
                for (int i = 0; i < bladeCount; i++)
                {
                    Vector3 dir = (normal * 0.65f + attackDir * 0.50f + Random.insideUnitSphere * 0.48f).normalized;
                    Color col = i % 3 == 0 ? ZseArtPalette.MedicalInfectionRed : ZseArtPalette.BloodStainDark;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(2.1f, 4.8f), Random.Range(0.10f, 0.20f) * scale, Random.Range(0.18f, 0.34f), col);
                }
            }
            else if (evt.IsMelee)
            {
                // Heavy blunt impact blood + dust burst (Tile 0 + Tile 1)
                int dropCount = isHeadshot ? 12 : (evt.IsKill ? 10 : 7);
                SetTileStartFrame(ref _bloodSprayTsa, 0);
                for (int i = 0; i < dropCount; i++)
                {
                    Vector3 dir = (normal * 0.75f + attackDir * 0.40f + Random.insideUnitSphere * 0.58f).normalized;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(1.8f, 4.2f), Random.Range(0.11f, 0.22f) * scale, Random.Range(0.20f, 0.38f), ZseArtPalette.BloodStainDark);
                }

                SetTileStartFrame(ref _bloodSprayTsa, 1);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 dir = (normal + Random.insideUnitSphere * 0.65f).normalized;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(1.0f, 2.2f), Random.Range(0.16f, 0.28f) * scale, Random.Range(0.24f, 0.42f), Color.Lerp(ZseArtPalette.BloodStainDark, ZseArtPalette.MedicalInfectionRed, 0.35f));
                }

                EmitDustCluster(tileIndex: 2, evt.HitPoint, normal, 4, new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, 0.34f), 0.14f, 0.24f);
            }
            else
            {
                // Firearm entry spray (along HitNormal)
                int entryDrops = Mathf.Clamp(Mathf.RoundToInt((evt.PelletCount > 1 ? 5 : 7) * scale), 4, 12);
                SetTileStartFrame(ref _bloodSprayTsa, 0);
                for (int i = 0; i < entryDrops; i++)
                {
                    Vector3 dir = (normal * 0.82f + Random.insideUnitSphere * 0.58f).normalized;
                    Color col = i % 3 == 0 ? ZseArtPalette.MedicalInfectionRed : ZseArtPalette.BloodStainDark;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(1.8f, 4.6f), Random.Range(0.10f, 0.21f) * scale, Random.Range(0.20f, 0.38f), col);
                }

                // Exit wound spray (along AttackDirection)
                int exitCount = Mathf.Clamp(Mathf.RoundToInt(6 * scale), 4, 9);
                SetTileStartFrame(ref _bloodSprayTsa, 1);
                for (int i = 0; i < exitCount; i++)
                {
                    Vector3 dir = (attackDir * 0.92f + Random.insideUnitSphere * 0.42f).normalized;
                    EmitBloodParticle(evt.HitPoint + attackDir * 0.12f, dir * Random.Range(2.6f, 6.2f), Random.Range(0.13f, 0.26f) * scale, Random.Range(0.22f, 0.42f), ZseArtPalette.BloodStainDark);
                }
            }

            if (isHeadshot)
            {
                // Escalated dark headshot arterial burst (Tile 3)
                SetTileStartFrame(ref _bloodSprayTsa, 3);
                for (int i = 0; i < 10; i++)
                {
                    Vector3 dir = (attackDir * 0.55f + Vector3.up * 0.35f + Random.insideUnitSphere * 0.68f).normalized;
                    Color col = i % 4 == 0 ? ZseArtPalette.MedicalInfectionRed : ZseArtPalette.BloodStainDark;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(2.2f, 5.6f), Random.Range(0.16f, 0.34f) * scale, Random.Range(0.26f, 0.52f), col);
                }
            }

            if (evt.IsKill)
            {
                SetTileStartFrame(ref _bloodSprayTsa, 1);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 dir = (attackDir * 0.45f + Vector3.up * 0.40f + Random.insideUnitSphere * 0.7f).normalized;
                    EmitBloodParticle(evt.HitPoint, dir * Random.Range(1.2f, 3.0f), Random.Range(0.28f, 0.50f), Random.Range(0.36f, 0.62f), ZseArtPalette.BloodStainDark);
                }
            }
        }

        private void EmitEnvironmentSurfaceImpact(in CombatImpactEvent evt, CombatSurfaceType surface, Vector3 normal)
        {
            float intensity = evt.IsMelee ? 0.75f : 1.0f;

            switch (surface)
            {
                case CombatSurfaceType.Metal:
                    {
                        int sparkCount = evt.IsMelee ? 8 : 14;
                        for (int i = 0; i < sparkCount; i++)
                        {
                            Vector3 dir = (normal * 0.72f + Random.insideUnitSphere * 0.68f).normalized;
                            Color sparkCol = i % 3 == 0 ? ZseArtPalette.AutumnSunWarm : ZseArtPalette.QuarantineAmber;
                            EmitSpark(i % 4 == 0 ? 3 : 0, evt.HitPoint + normal * 0.02f, dir * Random.Range(4.2f, 10.5f) * intensity, Random.Range(0.032f, 0.075f), Random.Range(0.10f, 0.24f), sparkCol);
                        }
                        EmitDustCluster(2, evt.HitPoint, normal, 2, new Color(ZseArtPalette.AsphaltSlate.r, ZseArtPalette.AsphaltSlate.g, ZseArtPalette.AsphaltSlate.b, 0.36f), 0.12f, 0.22f);
                        break;
                    }
                case CombatSurfaceType.Wood:
                    {
                        SetTileStartFrame(ref _surfaceDebrisTsa, 1);
                        int splinterCount = evt.IsMelee ? 5 : 9;
                        for (int i = 0; i < splinterCount; i++)
                        {
                            Vector3 dir = (normal * 0.85f + Random.insideUnitSphere * 0.58f).normalized;
                            Color woodCol = i % 2 == 0 ? ZseArtPalette.ClinkerRust : ZseArtPalette.AutumnFoliageOchre;
                            EmitDebris(evt.HitPoint + normal * 0.02f, dir * Random.Range(2.0f, 5.2f) * intensity, Random.Range(0.055f, 0.12f), Random.Range(0.28f, 0.58f), woodCol);
                        }
                        EmitDustCluster(2, evt.HitPoint, normal, 4, new Color(ZseArtPalette.AutumnGroundAmbient.r, ZseArtPalette.AutumnGroundAmbient.g, ZseArtPalette.AutumnGroundAmbient.b, 0.42f), 0.14f, 0.26f);
                        break;
                    }
                case CombatSurfaceType.DirtFoliage:
                    {
                        EmitDustCluster(3, evt.HitPoint, normal, evt.IsMelee ? 5 : 8, new Color(ZseArtPalette.AutumnGroundAmbient.r, ZseArtPalette.AutumnGroundAmbient.g, ZseArtPalette.AutumnGroundAmbient.b, 0.58f), 0.16f, 0.34f);
                        SetTileStartFrame(ref _surfaceDebrisTsa, 2);
                        for (int i = 0; i < 6; i++)
                        {
                            Vector3 dir = (normal * 0.90f + Vector3.up * 0.35f + Random.insideUnitSphere * 0.50f).normalized;
                            Color soilCol = i % 2 == 0 ? ZseArtPalette.AutumnGroundAmbient : ZseArtPalette.AsphaltSlate;
                            EmitDebris(evt.HitPoint + normal * 0.02f, dir * Random.Range(1.8f, 4.4f) * intensity, Random.Range(0.045f, 0.095f), Random.Range(0.28f, 0.52f), soilCol);
                        }
                        break;
                    }
                default: // ConcreteAsphalt
                    {
                        EmitDustCluster(2, evt.HitPoint, normal, evt.IsMelee ? 5 : 8, new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, 0.55f), 0.16f, 0.34f);
                        SetTileStartFrame(ref _surfaceDebrisTsa, 2);
                        for (int i = 0; i < (evt.IsMelee ? 4 : 7); i++)
                        {
                            Vector3 dir = (normal * 0.85f + Random.insideUnitSphere * 0.58f).normalized;
                            EmitDebris(evt.HitPoint + normal * 0.02f, dir * Random.Range(2.0f, 4.8f) * intensity, Random.Range(0.040f, 0.090f), Random.Range(0.25f, 0.52f), ZseArtPalette.WeatheredPlaster);
                        }
                        // Subtle concrete ricochet sparks
                        for (int i = 0; i < (evt.IsMelee ? 2 : 4); i++)
                        {
                            Vector3 dir = (normal * 0.78f + Random.insideUnitSphere * 0.62f).normalized;
                            EmitSpark(3, evt.HitPoint + normal * 0.02f, dir * Random.Range(3.2f, 6.8f), Random.Range(0.028f, 0.052f), Random.Range(0.08f, 0.16f), ZseArtPalette.QuarantineAmber);
                        }
                        break;
                    }
            }
        }

        private void PlaceBloodDecalAt(Vector3 point, Vector3 normal, int tileIndex, float sizeXY, float depth)
        {
            DecalProjector projector = _bloodDecalPool[_bloodDecalCursor];
            _bloodDecalCursor = (_bloodDecalCursor + 1) % MaxBloodDecals;
            if (projector == null)
            {
                return;
            }

            if (_activeBloodDecalCount < MaxBloodDecals)
            {
                _activeBloodDecalCount++;
            }

            Vector3 n = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            Vector3 tangentUp = Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
            float roll = Random.Range(0f, 360f);

            int tileX = tileIndex % 2;
            int tileY = tileIndex / 2;

            projector.transform.SetPositionAndRotation(point + n * 0.08f, Quaternion.LookRotation(-n, tangentUp) * Quaternion.Euler(0f, 0f, roll));
            projector.renderingLayerMask = ZseRenderingLayers.DecalMask;
            projector.pivot = new Vector3(0f, 0f, depth * 0.5f);
            projector.size = new Vector3(sizeXY, sizeXY, depth);
            projector.uvScale = new Vector2(AtlasDecalUvScale, AtlasDecalUvScale);
            projector.uvBias = ComputeDecalAtlasUvBias(tileX, tileY);
            projector.fadeFactor = 0.92f;
            projector.enabled = true;
        }

        private bool TryFindNearestEnvironmentHit(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit bestHit)
        {
            bestHit = default;
            int count = Physics.RaycastNonAlloc(origin, direction, _decalRaycastHits, maxDistance, ZsePhysicsLayers.BallisticRaycastMask, QueryTriggerInteraction.Ignore);
            float closestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _decalRaycastHits[i];
                Collider col = hit.collider;
                if (col == null || hit.distance <= 0.001f || hit.distance >= closestDist)
                {
                    continue;
                }

                if (col is CharacterController ||
                    col.GetComponentInParent<IDamageableTarget>() != null ||
                    col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                    col.GetComponentInParent<CoopRemotePlayerAvatar>() != null)
                {
                    continue;
                }

                closestDist = hit.distance;
                bestHit = hit;
                found = true;
            }

            return found;
        }

        private void TriggerMuzzleLight(Vector3 worldPos, float intensity, float range, float durationSeconds, bool isFirstPerson)
        {
            int slotIndex = _muzzleLightCursor;
            _muzzleLightCursor = (_muzzleLightCursor + 1) % MaxMuzzleLights;

            Light light = _muzzleLights[slotIndex].Light;
            if (light == null)
            {
                return;
            }

            light.transform.position = worldPos;
            light.color = Color.Lerp(ZseArtPalette.AutumnSunWarm, ZseArtPalette.QuarantineAmber, isFirstPerson ? 0.35f : 0.45f);
            light.intensity = intensity;
            light.range = range;
            light.enabled = true;

            _muzzleLights[slotIndex].InitialIntensity = intensity;
            _muzzleLights[slotIndex].DurationSeconds = durationSeconds;
            _muzzleLights[slotIndex].RemainingSeconds = durationSeconds;
        }

        private void HandleImpactResolved(CombatImpactEvent evt)
        {
            // Deduplicate if PlayerCombatBridge already invoked PlayImpact directly on the same frame
            if (_lastDirectImpactFrame == Time.frameCount &&
                evt.SurfaceType == _lastDirectImpactSurface &&
                (evt.HitPoint - _lastDirectImpactPoint).sqrMagnitude < 0.0025f)
            {
                return;
            }

            PlayImpact(in evt);
        }

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            _ = hitTarget;
            _ = killedTarget;
            if (!result.Succeeded || _combat == null || result.WeaponSlot != ActiveWeaponSlot.Firearm)
            {
                return;
            }

            // Fallback muzzle fire if a caller fired AttackResolved without calling PlayMuzzleFire directly
            if (_lastDirectFpMuzzleFrame == Time.frameCount)
            {
                return;
            }

            WeaponStatsSnapshot stats = _combat.ActiveFirearmStats;
            Transform camTransform = Camera.main != null ? Camera.main.transform : _combat.transform;
            Vector3 muzzlePos = _combat.ActiveMuzzleWorldPosition;
            if (muzzlePos.sqrMagnitude < 0.0001f)
            {
                muzzlePos = camTransform.position + camTransform.forward * 0.72f + camTransform.right * 0.18f - camTransform.up * 0.14f;
            }

            var muzzleEvt = new CombatMuzzleFireEvent
            {
                MuzzlePosition = muzzlePos,
                MuzzleForward = camTransform.forward,
                MuzzleRight = camTransform.right,
                MuzzleUp = camTransform.up,
                WeaponId = stats.WeaponId,
                Attachments = stats.Attachments,
                PelletCount = result.PelletCount,
                IsFirstPerson = true,
                BarrelHeat01 = 0f
            };
            PlayMuzzleFire(in muzzleEvt);
        }

        private void TryBindCombatBridge()
        {
            PlayerCombatBridge found = FindAnyObjectByType<PlayerCombatBridge>();
            if (found == _combat)
            {
                return;
            }

            UnbindCombatBridge();
            _combat = found;
            if (_combat != null)
            {
                _combat.AttackResolved += HandleAttackResolved;
                _combat.ImpactResolved += HandleImpactResolved;
            }
        }

        private void UnbindCombatBridge()
        {
            if (_combat != null)
            {
                _combat.AttackResolved -= HandleAttackResolved;
                _combat.ImpactResolved -= HandleImpactResolved;
                _combat = null;
            }
        }

        private void EnsureInitialized()
        {
            if (_poolsInitialized)
            {
                return;
            }

            _poolsInitialized = true;
            LoadMaterials();
            BuildParticlePools();
            BuildMuzzleLightPool();
            BuildDecalPools();
            BuildWorldTracerPool();
            BuildScreamRingPool();
        }

        private void LoadMaterials()
        {
            _muzzleFlashMat = LoadOrCreateParticleMaterial("VFX/Mat_VFX_MuzzleFlash_Additive", additive: true);
            _smokeDustMat = LoadOrCreateParticleMaterial("VFX/Mat_VFX_SmokeDust_Alpha", additive: false);
            _bloodSprayMat = LoadOrCreateParticleMaterial("VFX/Mat_VFX_BloodSpray_Alpha", additive: false);
            _sparksMat = LoadOrCreateParticleMaterial("VFX/Mat_VFX_Sparks_Additive", additive: true);
            _debrisMat = LoadOrCreateParticleMaterial("VFX/Mat_VFX_Debris_Alpha", additive: false);

            _decalBloodMat = LoadOrCreateDecalMaterial("VFX/Mat_VFX_Decal_Blood", normalBlend: 0.45f);
            _decalBulletHoleMat = LoadOrCreateDecalMaterial("VFX/Mat_VFX_Decal_BulletHole", normalBlend: 0.72f);
        }

        private Material LoadOrCreateParticleMaterial(string resourcePath, bool additive)
        {
            Material loaded = Resources.Load<Material>(resourcePath);
            if (loaded != null)
            {
                return loaded;
            }

            if (_particleMaterialAsset != null)
            {
                return _particleMaterialAsset;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", SurfaceTypeTransparent);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? BlendModeAdditive : BlendModeAlpha);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Back);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            _ownedFallbackMaterials.Add(mat);
            return mat;
        }

        private Material LoadOrCreateDecalMaterial(string resourcePath, float normalBlend)
        {
            Material loaded = Resources.Load<Material>(resourcePath);
            if (loaded != null)
            {
                return loaded;
            }

            Shader shader = Shader.Find("Shader Graphs/Decal");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Decal");
            }
            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader)
            {
                enableInstancing = true
            };
            if (mat.HasProperty("Normal_Blend")) mat.SetFloat("Normal_Blend", normalBlend);
            if (mat.HasProperty("_NormalBlend")) mat.SetFloat("_NormalBlend", normalBlend);
            _ownedFallbackMaterials.Add(mat);
            return mat;
        }

        private void BuildParticlePools()
        {
            _muzzleFlashPs = CreatePooledParticleSystem("VFX_MuzzleFlash", _muzzleFlashMat, 64, 0f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 1.15f, out _muzzleFlashTsa);
            _muzzleFlashConePs = CreatePooledParticleSystem("VFX_MuzzleFlashCone", _muzzleFlashMat, 48, 0f, ParticleSystemRenderMode.Stretch, 0.014f, 1.75f, fadeAlphaOut: true, growEndScale: 1.1f, out _muzzleFlashConeTsa);
            _muzzleSmokePs = CreatePooledParticleSystem("VFX_MuzzleSmoke", _smokeDustMat, 96, -0.05f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 1.65f, out _muzzleSmokeTsa);
            _barrelAfterSmokePs = CreatePooledParticleSystem("VFX_BarrelAfterSmoke", _smokeDustMat, 64, -0.08f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 1.55f, out _barrelAfterSmokeTsa);
            _bloodSprayPs = CreatePooledParticleSystem("VFX_BloodSpray", _bloodSprayMat, 192, 1.15f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 1.15f, out _bloodSprayTsa);
            _surfaceSparksPs = CreatePooledParticleSystem("VFX_SurfaceSparks", _sparksMat, 128, 1.35f, ParticleSystemRenderMode.Stretch, 0.032f, 1.9f, fadeAlphaOut: true, growEndScale: 0.35f, out _surfaceSparksTsa);
            _surfaceDebrisPs = CreatePooledParticleSystem("VFX_SurfaceDebris", _debrisMat, 128, 1.85f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 0.85f, out _surfaceDebrisTsa);
            _surfaceDustPs = CreatePooledParticleSystem("VFX_SurfaceDust", _smokeDustMat, 128, 0.14f, ParticleSystemRenderMode.Billboard, 0f, 1f, fadeAlphaOut: true, growEndScale: 1.60f, out _surfaceDustTsa);
        }

        private ParticleSystem CreatePooledParticleSystem(
            string goName,
            Material mat,
            int maxParticles,
            float gravityModifier,
            ParticleSystemRenderMode renderMode,
            float velocityScale,
            float lengthScale,
            bool fadeAlphaOut,
            float growEndScale,
            out ParticleSystem.TextureSheetAnimationModule tsaOut)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            // Unity 6.7 requirement: stop before modifying main.duration
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.duration = 1.0f;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravityModifier;
            main.maxParticles = maxParticles;
            main.stopAction = ParticleSystemStopAction.None;
            main.startColor = Color.white;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 2;
            tsa.numTilesY = 2;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f);
            tsa.cycleCount = 1;
            tsaOut = tsa;

            if (fadeAlphaOut)
            {
                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.42f), new GradientAlphaKey(0f, 1f) });
                col.color = grad;
            }

            if (Mathf.Abs(growEndScale - 1f) > 0.01f)
            {
                ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
                sol.enabled = true;
                var curve = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(1f, growEndScale));
                sol.size = new ParticleSystem.MinMaxCurve(1f, curve);
            }

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = renderMode;
                if (renderMode == ParticleSystemRenderMode.Stretch)
                {
                    psr.velocityScale = velocityScale;
                    psr.lengthScale = lengthScale;
                }
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.renderingLayerMask = ZseRenderingLayers.WorldLightMask;
                if (mat != null)
                {
                    psr.sharedMaterial = mat;
                }
            }

            return ps;
        }

        private void BuildMuzzleLightPool()
        {
            var rootGo = new GameObject("PooledMuzzleLights");
            rootGo.transform.SetParent(transform, false);
            _lightPoolRoot = rootGo.transform;

            for (int i = 0; i < MaxMuzzleLights; i++)
            {
                var lGo = new GameObject($"MuzzleLight_{i}");
                lGo.transform.SetParent(_lightPoolRoot, false);
                Light l = lGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.intensity = 0f;
                l.range = 6f;
                l.color = ZseArtPalette.AutumnSunWarm;
                l.enabled = false;
                ZseRenderingLayers.ConfigureLightRenderingLayers(l, ZseRenderingLayers.WorldLightMask);

                _muzzleLights[i] = new MuzzleLightSlot
                {
                    Light = l,
                    RemainingSeconds = 0f,
                    DurationSeconds = 0.045f,
                    InitialIntensity = 0f
                };
            }
        }

        private void BuildDecalPools()
        {
            var rootGo = new GameObject("PooledDecals");
            rootGo.transform.SetParent(transform, false);
            _decalPoolRoot = rootGo.transform;

            for (int i = 0; i < MaxBloodDecals; i++)
            {
                _bloodDecalPool[i] = CreatePooledDecal($"BloodDecal_{i}", _decalBloodMat);
            }

            for (int i = 0; i < MaxBulletHoleDecals; i++)
            {
                _bulletHoleDecalPool[i] = CreatePooledDecal($"BulletHoleDecal_{i}", _decalBulletHoleMat);
            }
        }

        private DecalProjector CreatePooledDecal(string goName, Material mat)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(_decalPoolRoot, false);
            DecalProjector projector = go.AddComponent<DecalProjector>();
            projector.enabled = false;
            projector.renderingLayerMask = ZseRenderingLayers.DecalMask;
            projector.scaleMode = DecalScaleMode.ScaleInvariant;
            projector.drawDistance = 65f;
            projector.uvScale = new Vector2(AtlasDecalUvScale, AtlasDecalUvScale);
            projector.uvBias = ComputeDecalAtlasUvBias(0, 0);
            projector.pivot = new Vector3(0f, 0f, 0.125f);
            projector.size = new Vector3(0.25f, 0.25f, 0.25f);
            projector.fadeFactor = 1f;
            if (mat != null)
            {
                projector.material = mat;
            }
            return projector;
        }

        private void BuildWorldTracerPool()
        {
            var rootGo = new GameObject("PooledWorldTracers");
            rootGo.transform.SetParent(transform, false);
            _tracerPoolRoot = rootGo.transform;

            for (int i = 0; i < MaxWorldTracers; i++)
            {
                _worldTracers[i] = new CombatTracerPresenter($"WorldTracer_{i}");
            }
        }

        private void BuildScreamRingPool()
        {
            var rootGo = new GameObject("PooledScreamRings");
            rootGo.transform.SetParent(transform, false);
            _screamRingPoolRoot = rootGo.transform;

            var unitCircle = new Vector3[ScreamRingSegments];
            for (int s = 0; s < ScreamRingSegments; s++)
            {
                float angle = (s / (float)ScreamRingSegments) * Mathf.PI * 2f;
                unitCircle[s] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }

            for (int i = 0; i < MaxScreamRings; i++)
            {
                var ringGo = new GameObject($"HowlerScreamRing_{i}");
                ringGo.transform.SetParent(_screamRingPoolRoot, false);
                LineRenderer lr = ringGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.loop = true;
                lr.positionCount = ScreamRingSegments;
                lr.SetPositions(unitCircle);
                lr.widthMultiplier = 0.14f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.renderingLayerMask = ZseRenderingLayers.WorldLightMask;
                if (_smokeDustMat != null)
                {
                    lr.sharedMaterial = _smokeDustMat;
                }

                lr.enabled = false;
                _screamRings[i] = new ScreamRingSlot
                {
                    Ring = lr,
                    RemainingSeconds = 0f
                };
            }
        }

        private void TickScreamRings(float dt)
        {
            for (int i = 0; i < _screamRings.Length; i++)
            {
                float remaining = _screamRings[i].RemainingSeconds;
                LineRenderer ring = _screamRings[i].Ring;
                if (ring == null || remaining <= 0f)
                {
                    continue;
                }

                remaining -= dt;
                if (remaining <= 0f)
                {
                    _screamRings[i].RemainingSeconds = 0f;
                    ring.enabled = false;
                    continue;
                }

                _screamRings[i].RemainingSeconds = remaining;
                float t = Mathf.Clamp01(1f - (remaining / ScreamRingDurationSeconds));
                float eased = 1f - ((1f - t) * (1f - t));
                float radius = Mathf.Lerp(0.4f, 9.5f, eased);
                ring.transform.localScale = new Vector3(radius, 1f, radius);
                ring.widthMultiplier = Mathf.Lerp(0.16f, 0.03f, t);

                Color c = Color.Lerp(ZseArtPalette.WeatheredPlaster, ZseArtPalette.BloodStainDark, 0.52f);
                c.a = Mathf.Lerp(0.55f, 0f, t);
                ring.startColor = c;
                ring.endColor = c;
            }
        }

        private void EmitFlashBillboard(int tileIndex, Vector3 position, Vector3 velocity, float size, float lifetime, Color color, float rotationDeg)
        {
            if (_muzzleFlashPs == null) return;
            SetTileStartFrame(ref _muzzleFlashTsa, tileIndex);
            var ep = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = rotationDeg
            };
            _muzzleFlashPs.Emit(ep, 1);
        }

        private void EmitFlashCone(int tileIndex, Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (_muzzleFlashConePs == null) return;
            SetTileStartFrame(ref _muzzleFlashConeTsa, tileIndex);
            var ep = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color
            };
            _muzzleFlashConePs.Emit(ep, 1);
        }

        private void EmitBloodParticle(Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (_bloodSprayPs == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = Random.Range(0f, 360f)
            };
            _bloodSprayPs.Emit(ep, 1);
        }

        private void EmitSpark(int tileIndex, Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (_surfaceSparksPs == null) return;
            SetTileStartFrame(ref _surfaceSparksTsa, tileIndex);
            var ep = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color
            };
            _surfaceSparksPs.Emit(ep, 1);
        }

        private void EmitDebris(Vector3 position, Vector3 velocity, float size, float lifetime, Color color)
        {
            if (_surfaceDebrisPs == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = Random.Range(0f, 360f)
            };
            _surfaceDebrisPs.Emit(ep, 1);
        }

        private void EmitDustCluster(int tileIndex, Vector3 position, Vector3 normal, int count, Color color, float minSize, float maxSize)
        {
            if (_surfaceDustPs == null) return;
            SetTileStartFrame(ref _surfaceDustTsa, tileIndex);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (normal * 0.85f + Random.insideUnitSphere * 0.65f).normalized;
                var ep = new ParticleSystem.EmitParams
                {
                    position = position + normal * 0.03f,
                    velocity = dir * Random.Range(0.9f, 2.2f),
                    startSize = Random.Range(minSize, maxSize),
                    startLifetime = Random.Range(0.32f, 0.58f),
                    startColor = color,
                    rotation = Random.Range(0f, 360f)
                };
                _surfaceDustPs.Emit(ep, 1);
            }
        }

        private static void SetTileStartFrame(ref ParticleSystem.TextureSheetAnimationModule tsa, int tileIndex)
        {
            int clamped = Mathf.Clamp(tileIndex, 0, 3);
            // Offset +0.1 prevents floating-point floor rounding down across 2x2 tile boundaries
            tsa.startFrame = new ParticleSystem.MinMaxCurve((clamped + 0.1f) * 0.25f);
        }

        private static Vector2 ComputeDecalAtlasUvBias(int tileX, int tileY)
        {
            // Python generator packs row 0 at top of PNG (Unity UV v=0.5..1.0), row 1 at bottom (v=0.0..0.5)
            float u = tileX == 0 ? AtlasUvMargin : 0.5f + AtlasUvMargin;
            float v = tileY == 0 ? 0.5f + AtlasUvMargin : AtlasUvMargin;
            return new Vector2(u, v);
        }

        private static int ComputeMuzzleSmokeCount(string weaponId, bool isSuppressed, bool isShotgun)
        {
            if (isSuppressed)
            {
                return 2;
            }

            if (isShotgun)
            {
                return 12;
            }

            if (string.Equals(weaponId, "gun_sniper_308", System.StringComparison.OrdinalIgnoreCase))
            {
                return 9;
            }

            if (string.Equals(weaponId, "gun_dmr_sks", System.StringComparison.OrdinalIgnoreCase))
            {
                return 8;
            }

            if (string.Equals(weaponId, "gun_carbine_556", System.StringComparison.OrdinalIgnoreCase))
            {
                return 7;
            }

            return 6;
        }
    }
}
