using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-VRAM deterministic silhouette, tint, mounted 3D gear, and special posture presenter for zombies.
    /// Owned per <see cref="ZombieEnemyController"/> instance; uses an instance <see cref="MaterialPropertyBlock"/>
    /// (0-GC) and cleans up all runtime materials via <see cref="Dispose"/> (0 static object fields, UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class ZombieVisualVariationPresenter : IDisposable
    {
        private const string GearPrefix = "ZSE_Gear_";

        private readonly int _baseColorPropId;
        private readonly MaterialPropertyBlock _mpb;
        private readonly List<Material> _ownedMaterials = new List<Material>(6);

        private Mesh _cubeMesh;
        private Mesh _sphereMesh;
        private Mesh _cylinderMesh;

        private bool _gearInitialized;
        private Animator _gearBoundAnimator;
        private Transform _gearFallbackRoot;

        private Transform _headBone;
        private Transform _neckBone;
        private Transform _chestBone;
        private Transform _spineBone;

        private GameObject _riotHelmetRoot;
        private GameObject _riotVestRoot;
        private GameObject _bruiserHarnessRoot;
        private GameObject _howlerThroatRoot;

        private Material _matRiotDark;
        private Material _matRiotVisor;
        private Material _matRiotStripe;
        private Material _matHarnessWebbing;
        private Material _matHarnessStripe;
        private Material _matHowlerBlood;

        private bool _disposed;
        private bool _activeUseCrouchedBase;

        public bool IsRiotHelmetActive => _riotHelmetRoot != null && _riotHelmetRoot.activeSelf;
        public bool IsRiotVestActive => _riotVestRoot != null && _riotVestRoot.activeSelf;
        public bool IsBruiserHarnessActive => _bruiserHarnessRoot != null && _bruiserHarnessRoot.activeSelf;
        public bool IsHowlerThroatStainActive => _howlerThroatRoot != null && _howlerThroatRoot.activeSelf;
        public int LastAppliedRendererCount { get; private set; }
        public Color LastClothingTint { get; private set; } = Color.white;
        public Color LastSkinTint { get; private set; } = Color.white;

        public ZombieVisualVariationPresenter()
        {
            _baseColorPropId = Shader.PropertyToID("_BaseColor");
            _mpb = new MaterialPropertyBlock();
        }

        public void ApplyProfile(
            ZombieVisualProfile profile,
            Transform visualRoot,
            Vector3 baseVisualScale,
            Vector3 baseVisualLocalPos,
            Animator animator,
            Renderer[] visualRenderers)
        {
            if (_disposed)
            {
                return;
            }

            _activeUseCrouchedBase = profile.UseCrouchedAmbushPosture;

            // Temporarily restore unscaled visual root before lazy-creating bone-mounted gear so worldPositionStays
            // captures exact unit proportions regardless of the first archetype spawned in a pooled instance.
            bool needsGearBuild = !_gearInitialized ||
                                  (animator != _gearBoundAnimator) ||
                                  (visualRoot != _gearFallbackRoot);
            if (needsGearBuild && visualRoot != null)
            {
                visualRoot.localScale = baseVisualScale;
                visualRoot.localPosition = baseVisualLocalPos;
                EnsureGearBuilt(visualRoot, animator);
            }

            if (visualRoot != null)
            {
                visualRoot.localScale = new Vector3(
                    baseVisualScale.x * profile.ScaleX,
                    baseVisualScale.y * profile.ScaleY,
                    baseVisualScale.z * profile.ScaleZ);
                float baseCrouchOffset = _activeUseCrouchedBase ? -0.08f : 0f;
                visualRoot.localPosition = new Vector3(
                    baseVisualLocalPos.x,
                    baseVisualLocalPos.y + baseCrouchOffset,
                    baseVisualLocalPos.z);
            }

            ToggleGearObjects(profile);
            ApplyTintPropertyBlocks(profile, visualRenderers);
        }

        public void ApplySpecialPostureVisual(EnemySpecialPhase phase, float timeSeconds, Vector3 baseLocalPos, Transform visualRoot)
        {
            if (_disposed || visualRoot == null)
            {
                return;
            }

            Vector3 targetPos = baseLocalPos;
            switch (phase)
            {
                case EnemySpecialPhase.HowlerWindup:
                {
                    float tremorX = Mathf.Sin(timeSeconds * 44f) * 0.022f;
                    float tremorZ = Mathf.Cos(timeSeconds * 37f) * 0.015f;
                    targetPos = new Vector3(
                        baseLocalPos.x + tremorX,
                        baseLocalPos.y + 0.03f,
                        baseLocalPos.z + tremorZ);
                    break;
                }

                case EnemySpecialPhase.BruiserChargeWindup:
                {
                    float pulse = Mathf.Sin(timeSeconds * 28f) * 0.014f;
                    targetPos = new Vector3(
                        baseLocalPos.x + pulse,
                        baseLocalPos.y - 0.08f,
                        baseLocalPos.z + 0.08f);
                    break;
                }

                case EnemySpecialPhase.CrawlerAmbushCrouch:
                {
                    targetPos = new Vector3(
                        baseLocalPos.x,
                        baseLocalPos.y - 0.16f,
                        baseLocalPos.z);
                    break;
                }

                case EnemySpecialPhase.DormantResting:
                {
                    float breath = Mathf.Sin(timeSeconds * 1.15f) * 0.012f;
                    targetPos = new Vector3(
                        baseLocalPos.x,
                        baseLocalPos.y - 0.24f + breath,
                        baseLocalPos.z);
                    break;
                }

                default:
                {
                    if (_activeUseCrouchedBase)
                    {
                        targetPos = new Vector3(
                            baseLocalPos.x,
                            baseLocalPos.y - 0.08f,
                            baseLocalPos.z);
                    }
                    break;
                }
            }

            visualRoot.localPosition = targetPos;
        }

        public float GetPosturePitchOffsetDegrees(EnemySpecialPhase phase, float timeSeconds)
        {
            switch (phase)
            {
                case EnemySpecialPhase.HowlerWindup:
                    return -8.0f + (Mathf.Sin(timeSeconds * 36f) * 2.5f);
                case EnemySpecialPhase.BruiserChargeWindup:
                    return 13.5f;
                case EnemySpecialPhase.CrawlerAmbushCrouch:
                    return 16.0f;
                case EnemySpecialPhase.DormantResting:
                    return 18.0f;
                default:
                    return _activeUseCrouchedBase ? 8.0f : 0f;
            }
        }

        /// <summary>
        /// Applies subtle world-axis bone posture offsets in <c>LateUpdate</c> after Animator evaluation.
        /// Works consistently across Mixamo and MPFB2 bone local-axis conventions.
        /// </summary>
        public void ApplyPostureBoneOverlay(EnemySpecialPhase phase, float timeSeconds, Transform visualRoot)
        {
            if (_disposed || visualRoot == null || _headBone == null)
            {
                return;
            }

            Vector3 charRight = visualRoot.right;
            switch (phase)
            {
                case EnemySpecialPhase.HowlerWindup:
                {
                    float headShake = Mathf.Sin(timeSeconds * 32f) * 4.5f;
                    Quaternion tilt = Quaternion.AngleAxis(-34f, charRight) * Quaternion.AngleAxis(headShake, visualRoot.forward);
                    _headBone.rotation = tilt * _headBone.rotation;
                    if (_neckBone != null)
                    {
                        _neckBone.rotation = Quaternion.AngleAxis(-14f, charRight) * _neckBone.rotation;
                    }
                    break;
                }

                case EnemySpecialPhase.BruiserChargeWindup:
                {
                    if (_spineBone != null)
                    {
                        _spineBone.rotation = Quaternion.AngleAxis(12f, charRight) * _spineBone.rotation;
                    }
                    _headBone.rotation = Quaternion.AngleAxis(-10f, charRight) * _headBone.rotation;
                    break;
                }

                case EnemySpecialPhase.DormantResting:
                {
                    _headBone.rotation = Quaternion.AngleAxis(24f, charRight) * _headBone.rotation;
                    break;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DestroyGearObject(ref _riotHelmetRoot);
            DestroyGearObject(ref _riotVestRoot);
            DestroyGearObject(ref _bruiserHarnessRoot);
            DestroyGearObject(ref _howlerThroatRoot);

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                Material mat = _ownedMaterials[i];
                if (mat != null)
                {
                    DestroyUnityObject(mat);
                }
            }
            _ownedMaterials.Clear();

            _matRiotDark = null;
            _matRiotVisor = null;
            _matRiotStripe = null;
            _matHarnessWebbing = null;
            _matHarnessStripe = null;
            _matHowlerBlood = null;
            _gearInitialized = false;
        }

        private void ApplyTintPropertyBlocks(ZombieVisualProfile profile, Renderer[] visualRenderers)
        {
            Color upperClothingTint = ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01, isLowerGarment: false);
            Color lowerClothingTint = ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01 * 0.55f, isLowerGarment: true);
            Color skinTint = ComputeCleanGrittySkinTint(profile.SkinTint, profile.GrimeAmount01, profile.BloodAmount01);

            LastClothingTint = upperClothingTint;
            LastSkinTint = skinTint;

            int applied = 0;
            if (visualRenderers != null)
            {
                for (int i = 0; i < visualRenderers.Length; i++)
                {
                    Renderer r = visualRenderers[i];
                    if (r == null || IsMountedGearRenderer(r.transform))
                    {
                        continue;
                    }

                    string rendererName = r.name;
                    Material[] sharedMats = r.sharedMaterials;
                    if (sharedMats == null || sharedMats.Length == 0)
                    {
                        continue;
                    }

                    for (int m = 0; m < sharedMats.Length; m++)
                    {
                        Material mat = sharedMats[m];
                        string matName = mat != null ? mat.name : string.Empty;
                        if (ShouldSkipTinting(matName, rendererName))
                        {
                            continue;
                        }

                        Color slotColor;
                        if (IsSkinSlot(matName, rendererName))
                        {
                            slotColor = skinTint;
                        }
                        else if (IsLowerGarmentSlot(matName, rendererName))
                        {
                            slotColor = lowerClothingTint;
                        }
                        else
                        {
                            slotColor = upperClothingTint;
                        }

                        _mpb.Clear();
                        _mpb.SetColor(_baseColorPropId, slotColor);
                        r.SetPropertyBlock(_mpb, m);
                        applied++;
                    }
                }
            }

            LastAppliedRendererCount = applied;
        }

        private static Color ComputeCleanGrittyClothingTint(SimColorRgb baseRgb, float grime01, float blood01, bool isLowerGarment)
        {
            // Lift slightly above raw mid-dark multipliers so existing PBR albedo maps keep legible fabric variation.
            float lift = isLowerGarment ? 1.12f : 1.42f;
            Color col = new Color(
                Mathf.Clamp(baseRgb.R * lift, 0.18f, 0.94f),
                Mathf.Clamp(baseRgb.G * lift, 0.18f, 0.94f),
                Mathf.Clamp(baseRgb.B * lift, 0.18f, 0.94f),
                1f);

            if (isLowerGarment)
            {
                col = Color.Lerp(col, ZseArtPalette.AsphaltSlate, 0.36f);
            }

            float grimeMix = Mathf.Clamp01(grime01) * 0.24f;
            col = Color.Lerp(col, ZseArtPalette.AutumnGroundAmbient, grimeMix);

            float bloodMix = Mathf.Clamp01(blood01) * 0.18f;
            col = Color.Lerp(col, ZseArtPalette.BloodStainDark, bloodMix);

            col.a = 1f;
            return col;
        }

        private static Color ComputeCleanGrittySkinTint(SimColorRgb skinRgb, float grime01, float blood01)
        {
            const float skinLift = 1.48f;
            Color col = new Color(
                Mathf.Clamp(skinRgb.R * skinLift, 0.38f, 0.92f),
                Mathf.Clamp(skinRgb.G * skinLift, 0.38f, 0.92f),
                Mathf.Clamp(skinRgb.B * skinLift, 0.36f, 0.88f),
                1f);

            col = Color.Lerp(col, ZseArtPalette.ZombieSkinPale, 0.18f);
            col = Color.Lerp(col, ZseArtPalette.AutumnGroundAmbient, Mathf.Clamp01(grime01) * 0.14f);
            col = Color.Lerp(col, ZseArtPalette.BloodStainDark, Mathf.Clamp01(blood01) * 0.14f);
            col.a = 1f;
            return col;
        }

        private static bool IsMountedGearRenderer(Transform t)
        {
            while (t != null)
            {
                if (t.name.StartsWith(GearPrefix, StringComparison.Ordinal))
                {
                    return true;
                }

                t = t.parent;
            }

            return false;
        }

        private static bool ShouldSkipTinting(string matName, string rendererName)
        {
            if (ContainsToken(matName, "Eye") ||
                ContainsToken(matName, "Eyebrow") ||
                ContainsToken(matName, "Hair") ||
                ContainsToken(matName, "Teeth") ||
                ContainsToken(matName, "Tongue") ||
                ContainsToken(matName, "Lash") ||
                ContainsToken(matName, "Boot") ||
                ContainsToken(matName, "Sneaker") ||
                ContainsToken(matName, "Shoe"))
            {
                return true;
            }

            if (ContainsToken(rendererName, "Eye") ||
                ContainsToken(rendererName, "Hair") ||
                ContainsToken(rendererName, "Teeth") ||
                ContainsToken(rendererName, "Eyebrow") ||
                ContainsToken(rendererName, "HeadHitbox"))
            {
                return true;
            }

            return false;
        }

        private static bool IsSkinSlot(string matName, string rendererName)
        {
            if (ContainsToken(matName, "Skin"))
            {
                return true;
            }

            if (string.IsNullOrEmpty(matName))
            {
                return ContainsToken(rendererName, "Head") || ContainsToken(rendererName, "Limbs") || ContainsToken(rendererName, "Skin");
            }

            return false;
        }

        private static bool IsLowerGarmentSlot(string matName, string rendererName)
        {
            return ContainsToken(matName, "Jeans") ||
                   ContainsToken(matName, "Pants") ||
                   ContainsToken(matName, "Trouser") ||
                   (string.IsNullOrEmpty(matName) && (ContainsToken(rendererName, "Jeans") || ContainsToken(rendererName, "Pants")));
        }

        private static bool ContainsToken(string source, string token)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void EnsureGearBuilt(Transform visualRoot, Animator animator)
        {
            DestroyGearObject(ref _riotHelmetRoot);
            DestroyGearObject(ref _riotVestRoot);
            DestroyGearObject(ref _bruiserHarnessRoot);
            DestroyGearObject(ref _howlerThroatRoot);

            _gearBoundAnimator = animator;
            _gearFallbackRoot = visualRoot;
            _headBone = null;
            _neckBone = null;
            _chestBone = null;
            _spineBone = null;

            if (animator != null && animator.isHuman)
            {
                _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                _neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
                _chestBone = animator.GetBoneTransform(HumanBodyBones.Chest) ??
                             animator.GetBoneTransform(HumanBodyBones.UpperChest) ??
                             animator.GetBoneTransform(HumanBodyBones.Spine);
                _spineBone = animator.GetBoneTransform(HumanBodyBones.Spine) ?? _chestBone;
            }

            EnsureMaterialsAndMeshes();

            BuildRiotHelmet(visualRoot);
            BuildRiotVest(visualRoot);
            BuildBruiserHarness(visualRoot);
            BuildHowlerThroatBand(visualRoot);

            _gearInitialized = true;
        }

        private void ToggleGearObjects(ZombieVisualProfile profile)
        {
            if (_riotHelmetRoot != null) _riotHelmetRoot.SetActive(profile.HasRiotHelmet);
            if (_riotVestRoot != null) _riotVestRoot.SetActive(profile.HasRiotVest);
            if (_bruiserHarnessRoot != null) _bruiserHarnessRoot.SetActive(profile.HasBruiserHarness);
            if (_howlerThroatRoot != null) _howlerThroatRoot.SetActive(profile.HasHowlerThroatStain);
        }

        private void BuildRiotHelmet(Transform visualRoot)
        {
            Transform parent = _headBone != null ? _headBone : visualRoot;
            Vector3 anchorPos;
            Quaternion anchorRot;

            if (_headBone != null)
            {
                Vector3 up = Vector3.up;
                if (_neckBone != null)
                {
                    Vector3 diff = _headBone.position - _neckBone.position;
                    if (diff.sqrMagnitude > 0.0004f)
                    {
                        up = diff.normalized;
                    }
                }

                Vector3 fwd = Vector3.ProjectOnPlane(visualRoot.forward, up);
                if (fwd.sqrMagnitude < 0.0004f)
                {
                    fwd = visualRoot.forward;
                }

                anchorPos = _headBone.position;
                anchorRot = Quaternion.LookRotation(fwd.normalized, up);
            }
            else
            {
                anchorPos = visualRoot.TransformPoint(new Vector3(0f, 1.56f, 0f));
                anchorRot = visualRoot.rotation;
            }

            _riotHelmetRoot = CreateGearAnchor("ZSE_Gear_RiotHelmet", parent, anchorPos, anchorRot);

            AddPart(_riotHelmetRoot.transform, "HelmetShell", _sphereMesh, _matRiotDark,
                new Vector3(0f, 0.10f, 0.005f), Quaternion.identity, new Vector3(0.255f, 0.230f, 0.275f));
            AddPart(_riotHelmetRoot.transform, "HelmetRim", _cylinderMesh, _matRiotDark,
                new Vector3(0f, 0.055f, -0.01f), Quaternion.identity, new Vector3(0.265f, 0.022f, 0.285f));
            AddPart(_riotHelmetRoot.transform, "HelmetNeckGuard", _cubeMesh, _matRiotDark,
                new Vector3(0f, -0.01f, -0.11f), Quaternion.Euler(18f, 0f, 0f), new Vector3(0.22f, 0.10f, 0.045f));
            AddPart(_riotHelmetRoot.transform, "HelmetVisor", _cubeMesh, _matRiotVisor,
                new Vector3(0f, 0.088f, 0.122f), Quaternion.Euler(-8f, 0f, 0f), new Vector3(0.235f, 0.105f, 0.085f));

            _riotHelmetRoot.SetActive(false);
        }

        private void BuildRiotVest(Transform visualRoot)
        {
            Transform parent = _chestBone != null ? _chestBone : visualRoot;
            Vector3 anchorPos = _chestBone != null
                ? _chestBone.position
                : visualRoot.TransformPoint(new Vector3(0f, 1.24f, 0f));
            Quaternion anchorRot = visualRoot.rotation;

            _riotVestRoot = CreateGearAnchor("ZSE_Gear_RiotVest", parent, anchorPos, anchorRot);

            AddPart(_riotVestRoot.transform, "VestTorso", _cubeMesh, _matRiotDark,
                new Vector3(0f, 0.04f, 0.01f), Quaternion.identity, new Vector3(0.36f, 0.36f, 0.24f));
            AddPart(_riotVestRoot.transform, "VestFrontPlate", _cubeMesh, _matRiotDark,
                new Vector3(0f, 0.05f, 0.132f), Quaternion.identity, new Vector3(0.27f, 0.27f, 0.048f));
            AddPart(_riotVestRoot.transform, "VestShoulderL", _cubeMesh, _matRiotDark,
                new Vector3(-0.21f, 0.20f, 0f), Quaternion.Euler(0f, 0f, 18f), new Vector3(0.115f, 0.095f, 0.19f));
            AddPart(_riotVestRoot.transform, "VestShoulderR", _cubeMesh, _matRiotDark,
                new Vector3(0.21f, 0.20f, 0f), Quaternion.Euler(0f, 0f, -18f), new Vector3(0.115f, 0.095f, 0.19f));
            AddPart(_riotVestRoot.transform, "VestStripe", _cubeMesh, _matRiotStripe,
                new Vector3(0f, 0.09f, 0.01f), Quaternion.identity, new Vector3(0.372f, 0.036f, 0.305f));
            AddPart(_riotVestRoot.transform, "VestCollar", _cylinderMesh, _matRiotDark,
                new Vector3(0f, 0.235f, 0f), Quaternion.identity, new Vector3(0.22f, 0.032f, 0.20f));

            _riotVestRoot.SetActive(false);
        }

        private void BuildBruiserHarness(Transform visualRoot)
        {
            Transform parent = _chestBone != null ? _chestBone : (_spineBone != null ? _spineBone : visualRoot);
            Vector3 anchorPos = parent != visualRoot
                ? parent.position
                : visualRoot.TransformPoint(new Vector3(0f, 1.20f, 0f));
            Quaternion anchorRot = visualRoot.rotation;

            _bruiserHarnessRoot = CreateGearAnchor("ZSE_Gear_BruiserHarness", parent, anchorPos, anchorRot);

            AddPart(_bruiserHarnessRoot.transform, "ToolBelt", _cubeMesh, _matHarnessWebbing,
                new Vector3(0f, -0.17f, 0f), Quaternion.identity, new Vector3(0.39f, 0.075f, 0.27f));
            AddPart(_bruiserHarnessRoot.transform, "ToolPouchL", _cubeMesh, _matHarnessWebbing,
                new Vector3(-0.215f, -0.16f, 0.02f), Quaternion.identity, new Vector3(0.075f, 0.105f, 0.11f));
            AddPart(_bruiserHarnessRoot.transform, "ToolPouchR", _cubeMesh, _matHarnessWebbing,
                new Vector3(0.215f, -0.16f, 0.02f), Quaternion.identity, new Vector3(0.075f, 0.105f, 0.11f));
            AddPart(_bruiserHarnessRoot.transform, "HarnessStrapL", _cubeMesh, _matHarnessWebbing,
                new Vector3(0f, 0.04f, 0.008f), Quaternion.Euler(0f, 0f, 28f), new Vector3(0.052f, 0.42f, 0.258f));
            AddPart(_bruiserHarnessRoot.transform, "HarnessStrapR", _cubeMesh, _matHarnessWebbing,
                new Vector3(0f, 0.04f, 0.008f), Quaternion.Euler(0f, 0f, -28f), new Vector3(0.052f, 0.42f, 0.258f));
            AddPart(_bruiserHarnessRoot.transform, "WarningStripeL", _cubeMesh, _matHarnessStripe,
                new Vector3(-0.068f, 0.11f, 0.01f), Quaternion.Euler(0f, 0f, 28f), new Vector3(0.058f, 0.056f, 0.266f));
            AddPart(_bruiserHarnessRoot.transform, "WarningStripeR", _cubeMesh, _matHarnessStripe,
                new Vector3(0.068f, 0.11f, 0.01f), Quaternion.Euler(0f, 0f, -28f), new Vector3(0.058f, 0.056f, 0.266f));

            _bruiserHarnessRoot.SetActive(false);
        }

        private void BuildHowlerThroatBand(Transform visualRoot)
        {
            Transform parent = _neckBone != null ? _neckBone : (_headBone != null ? _headBone : visualRoot);
            Vector3 anchorPos = parent != visualRoot
                ? parent.position
                : visualRoot.TransformPoint(new Vector3(0f, 1.44f, 0f));
            Quaternion anchorRot = visualRoot.rotation;

            _howlerThroatRoot = CreateGearAnchor("ZSE_Gear_HowlerThroat", parent, anchorPos, anchorRot);

            AddPart(_howlerThroatRoot.transform, "ThroatBand", _cylinderMesh, _matHowlerBlood,
                new Vector3(0f, 0.01f, 0.012f), Quaternion.identity, new Vector3(0.155f, 0.048f, 0.165f));
            AddPart(_howlerThroatRoot.transform, "ThroatStainDrip", _cubeMesh, _matHowlerBlood,
                new Vector3(0f, -0.055f, 0.088f), Quaternion.Euler(10f, 0f, 0f), new Vector3(0.095f, 0.11f, 0.042f));

            _howlerThroatRoot.SetActive(false);
        }

        private static GameObject CreateGearAnchor(string name, Transform parent, Vector3 worldPos, Quaternion worldRot)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(worldPos, worldRot);
            go.transform.SetParent(parent, worldPositionStays: true);
            go.layer = parent.gameObject.layer;
            return go;
        }

        private static void AddPart(
            Transform parent,
            string name,
            Mesh mesh,
            Material material,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale)
        {
            if (mesh == null)
            {
                return;
            }

            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (material != null)
            {
                mr.sharedMaterial = material;
            }
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            mr.renderingLayerMask = ZseRenderingLayers.CharacterMask;
        }

        private void EnsureMaterialsAndMeshes()
        {
            if (_cubeMesh == null) _cubeMesh = ExtractBuiltinPrimitiveMesh(PrimitiveType.Cube);
            if (_sphereMesh == null) _sphereMesh = ExtractBuiltinPrimitiveMesh(PrimitiveType.Sphere);
            if (_cylinderMesh == null) _cylinderMesh = ExtractBuiltinPrimitiveMesh(PrimitiveType.Cylinder);

            if (_matRiotDark == null)
            {
                _matRiotDark = CreateGearMaterial("ZSE_RiotGearDark", new Color(0.11f, 0.13f, 0.16f, 1f), smoothness: 0.30f, metallic: 0.16f);
            }

            if (_matRiotVisor == null)
            {
                _matRiotVisor = CreateGearMaterial("ZSE_RiotVisor", new Color(0.06f, 0.08f, 0.11f, 1f), smoothness: 0.84f, metallic: 0.48f);
            }

            if (_matRiotStripe == null)
            {
                // Muted dusty yellow-grey Katastrophenschutz stripe (clean-gritty PBR, never neon).
                _matRiotStripe = CreateGearMaterial("ZSE_RiotStripe", new Color(0.55f, 0.50f, 0.28f, 1f), smoothness: 0.22f, metallic: 0.04f);
            }

            if (_matHarnessWebbing == null)
            {
                _matHarnessWebbing = CreateGearMaterial("ZSE_BruiserHarnessWebbing", new Color(0.15f, 0.13f, 0.11f, 1f), smoothness: 0.24f, metallic: 0.08f);
            }

            if (_matHarnessStripe == null)
            {
                _matHarnessStripe = CreateGearMaterial("ZSE_BruiserHarnessStripe", new Color(0.60f, 0.48f, 0.20f, 1f), smoothness: 0.22f, metallic: 0.04f);
            }

            if (_matHowlerBlood == null)
            {
                // Clean-gritty dried dark-red (#4A1412)
                _matHowlerBlood = CreateGearMaterial("ZSE_HowlerThroatBlood", new Color(0.29f, 0.078f, 0.071f, 1f), smoothness: 0.34f, metallic: 0.0f);
            }
        }

        private Material CreateGearMaterial(string name, Color color, float smoothness, float metallic)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            if (shader == null)
            {
                return null;
            }

            var mat = new Material(shader)
            {
                name = name,
                enableInstancing = true
            };
            if (mat.HasProperty(_baseColorPropId))
            {
                mat.SetColor(_baseColorPropId, color);
            }
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness", smoothness);
            }
            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", metallic);
            }

            _ownedMaterials.Add(mat);
            return mat;
        }

        private static Mesh ExtractBuiltinPrimitiveMesh(PrimitiveType type)
        {
            GameObject temp = GameObject.CreatePrimitive(type);
            MeshFilter mf = temp.GetComponent<MeshFilter>();
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            DestroyUnityObject(temp);
            return mesh;
        }

        private static void DestroyGearObject(ref GameObject go)
        {
            if (go != null)
            {
                DestroyUnityObject(go);
                go = null;
            }
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }
}
