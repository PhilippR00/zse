using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-VRAM deterministic silhouette, MaterialPropertyBlock tint, and special posture presenter for zombies.
    /// Owned per <see cref="ZombieEnemyController"/> instance; uses an instance <see cref="MaterialPropertyBlock"/>
    /// (0-GC, 0 static object fields, UAL0010/UAL0013 safe). Dedicated v2 archetype meshes keep their native Cycles PBR
    /// silhouettes and hard-surface gear colors intact without primitive proxy attachments.
    /// </summary>
    public sealed class ZombieVisualVariationPresenter : IDisposable
    {
        private readonly int _baseColorPropId;
        private readonly MaterialPropertyBlock _mpb;

        private Animator _boundAnimator;
        private Transform _headBone;
        private Transform _neckBone;
        private Transform _chestBone;
        private Transform _spineBone;

        private bool _disposed;
        private bool _activeUseCrouchedBase;
        private bool _hasDedicatedArchetypeMesh;

        public bool HasDedicatedArchetypeMesh => _hasDedicatedArchetypeMesh;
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
            _hasDedicatedArchetypeMesh = HasDedicatedSpecialArchetypeMesh(visualRoot, profile.Archetype);

            if (animator != _boundAnimator || (animator != null && _headBone == null))
            {
                CachePostureBones(animator);
            }

            if (visualRoot != null)
            {
                if (_hasDedicatedArchetypeMesh)
                {
                    // Preserve exact Cycles-authored v2 proportions (no squashed heads/helmets); only subtle ±3% uniform variance.
                    float uniformScale = ComputeSubtleUniformScale(profile);
                    visualRoot.localScale = baseVisualScale * uniformScale;
                }
                else
                {
                    visualRoot.localScale = new Vector3(
                        baseVisualScale.x * profile.ScaleX,
                        baseVisualScale.y * profile.ScaleY,
                        baseVisualScale.z * profile.ScaleZ);
                }

                float baseCrouchOffset = _activeUseCrouchedBase ? -0.08f : 0f;
                visualRoot.localPosition = new Vector3(
                    baseVisualLocalPos.x,
                    baseVisualLocalPos.y + baseCrouchOffset,
                    baseVisualLocalPos.z);
            }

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
            _boundAnimator = null;
            _headBone = null;
            _neckBone = null;
            _chestBone = null;
            _spineBone = null;
        }

        private void CachePostureBones(Animator animator)
        {
            _boundAnimator = animator;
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
        }

        private static bool HasDedicatedSpecialArchetypeMesh(Transform visualRoot, EnemyArchetype archetype)
        {
            if (visualRoot == null)
            {
                return false;
            }

            string expectedModelName = archetype switch
            {
                EnemyArchetype.Howler => "Char_Zombie_Howler",
                EnemyArchetype.Riot => "Char_Zombie_Riot",
                EnemyArchetype.Crawler => "Char_Zombie_Crawler",
                EnemyArchetype.Bruiser => "Char_Zombie_Bruiser",
                _ => null
            };

            if (expectedModelName == null)
            {
                return false;
            }

            for (int i = 0; i < visualRoot.childCount; i++)
            {
                Transform child = visualRoot.GetChild(i);
                if (child != null && child.name.StartsWith(expectedModelName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static float ComputeSubtleUniformScale(ZombieVisualProfile profile)
        {
            float t = Mathf.Clamp01((profile.GrimeAmount01 * 0.61f) + (profile.BloodAmount01 * 0.39f));
            return Mathf.Lerp(0.97f, 1.03f, t);
        }

        private void ApplyTintPropertyBlocks(ZombieVisualProfile profile, Renderer[] visualRenderers)
        {
            Color upperClothingTint = ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01, isLowerGarment: false);
            Color lowerClothingTint = ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01 * 0.55f, isLowerGarment: true);
            Color skinTint = ComputeCleanGrittySkinTint(profile.SkinTint, profile.GrimeAmount01, profile.BloodAmount01);

            if (_hasDedicatedArchetypeMesh)
            {
                // Keep Cycles-baked PBR stains, oil, blood & reflective markings crisp on the 4 dedicated special models.
                upperClothingTint = Color.Lerp(Color.white, upperClothingTint, 0.28f);
                lowerClothingTint = Color.Lerp(Color.white, lowerClothingTint, 0.28f);
                skinTint = Color.Lerp(Color.white, skinTint, 0.35f);
            }

            LastClothingTint = upperClothingTint;
            LastSkinTint = skinTint;

            int applied = 0;
            if (visualRenderers != null)
            {
                for (int i = 0; i < visualRenderers.Length; i++)
                {
                    Renderer r = visualRenderers[i];
                    if (r == null)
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
                ContainsToken(matName, "Shoe") ||
                ContainsToken(matName, "Helmet") ||
                ContainsToken(matName, "Visor") ||
                ContainsToken(matName, "Vest") ||
                ContainsToken(matName, "ToolBelt") ||
                ContainsToken(matName, "Harness") ||
                ContainsToken(matName, "Gunmetal") ||
                ContainsToken(matName, "Rubber"))
            {
                return true;
            }

            if (ContainsToken(rendererName, "Eye") ||
                ContainsToken(rendererName, "Hair") ||
                ContainsToken(rendererName, "Teeth") ||
                ContainsToken(rendererName, "Eyebrow") ||
                ContainsToken(rendererName, "HeadHitbox") ||
                ContainsToken(rendererName, "Helmet") ||
                ContainsToken(rendererName, "Visor") ||
                ContainsToken(rendererName, "Vest") ||
                ContainsToken(rendererName, "ToolBelt") ||
                ContainsToken(rendererName, "Harness"))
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
    }
}
