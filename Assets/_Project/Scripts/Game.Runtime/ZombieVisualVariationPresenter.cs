using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-VRAM deterministic silhouette, MaterialPropertyBlock tint, and special posture presenter for zombies.
    /// Owned per <see cref="ZombieEnemyController"/> instance; uses an instance <see cref="MaterialPropertyBlock"/>
    /// (0-GC, 0 static object fields, UAL0010/UAL0013 safe). Dedicated v3 (and legacy v2) archetype meshes keep their
    /// native Cycles PBR silhouettes and hard-surface gear colors intact without primitive proxy attachments.
    /// </summary>
    public sealed class ZombieVisualVariationPresenter : IDisposable
    {
        private readonly int _baseColorPropId;
        private readonly int _secondaryTintPropId;
        private readonly int _dirtAmountPropId;
        private readonly int _bloodAmountPropId;
        private readonly MaterialPropertyBlock _mpb;

        private Animator _boundAnimator;
        private Transform _headBone;
        private Transform _neckBone;
        private Transform _chestBone;
        private Transform _spineBone;
        private Transform _hipsBone;
        private Transform _leftUpperLegBone;
        private Transform _rightUpperLegBone;
        private Transform _leftLowerLegBone;
        private Transform _rightLowerLegBone;

        private bool _disposed;
        private bool _activeUseCrouchedBase;
        private bool _hasDedicatedArchetypeMesh;
        private EnemyArchetype _activeArchetype;

        public bool HasDedicatedArchetypeMesh => _hasDedicatedArchetypeMesh;
        public int LastAppliedRendererCount { get; private set; }
        public Color LastClothingTint { get; private set; } = Color.white;
        public Color LastSecondaryTint { get; private set; } = Color.white;
        public Color LastSkinTint { get; private set; } = Color.white;
        public float LastDirtAmount { get; private set; }
        public float LastBloodAmount { get; private set; }

        public ZombieVisualVariationPresenter()
        {
            _baseColorPropId = Shader.PropertyToID("_BaseColor");
            _secondaryTintPropId = Shader.PropertyToID("_SecondaryTint");
            _dirtAmountPropId = Shader.PropertyToID("_DirtAmount");
            _bloodAmountPropId = Shader.PropertyToID("_BloodAmount");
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
            _activeArchetype = profile.Archetype;
            _hasDedicatedArchetypeMesh = DetectDedicatedArchetypeMesh(visualRoot, profile.Archetype);

            if (animator != _boundAnimator || (animator != null && _headBone == null))
            {
                CachePostureBones(animator);
            }

            if (visualRoot != null)
            {
                if (_hasDedicatedArchetypeMesh)
                {
                    // Preserve exact Cycles-authored v3 m/w heights and proportions (no squashed heads/helmets); only subtle ±3% uniform variance.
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

        public void ApplySpecialPostureVisual(
            EnemySpecialPhase phase,
            float timeSeconds,
            Vector3 baseLocalPos,
            Transform visualRoot,
            bool hasDedicatedCrawlAnimation = false,
            bool hasDedicatedScreamAnimation = false)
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
                    if (hasDedicatedScreamAnimation)
                    {
                        targetPos = baseLocalPos;
                        break;
                    }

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
                    if (hasDedicatedCrawlAnimation)
                    {
                        targetPos = baseLocalPos;
                        break;
                    }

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
                    if (_activeArchetype == EnemyArchetype.Crawler && !hasDedicatedCrawlAnimation)
                    {
                        targetPos = new Vector3(
                            baseLocalPos.x,
                            baseLocalPos.y - 0.16f,
                            baseLocalPos.z);
                    }
                    else if (_activeUseCrouchedBase)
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
        public void ApplyPostureBoneOverlay(
            EnemySpecialPhase phase,
            float timeSeconds,
            Transform visualRoot,
            bool hasDedicatedScreamAnimation = false,
            bool hasDedicatedCrawlAnimation = false)
        {
            if (_disposed || visualRoot == null || _headBone == null)
            {
                return;
            }

            Vector3 charRight = visualRoot.right;
            if (_activeArchetype == EnemyArchetype.Crawler &&
                !hasDedicatedCrawlAnimation &&
                phase != EnemySpecialPhase.DormantResting)
            {
                // Keep crouch solely in the knees so Attack_Bite lunge never stacks extra Spine/Head pitch.
                if (_leftUpperLegBone != null)
                {
                    _leftUpperLegBone.rotation = Quaternion.AngleAxis(-20f, charRight) * _leftUpperLegBone.rotation;
                }
                if (_rightUpperLegBone != null)
                {
                    _rightUpperLegBone.rotation = Quaternion.AngleAxis(-20f, charRight) * _rightUpperLegBone.rotation;
                }
                if (_leftLowerLegBone != null)
                {
                    _leftLowerLegBone.rotation = Quaternion.AngleAxis(26f, charRight) * _leftLowerLegBone.rotation;
                }
                if (_rightLowerLegBone != null)
                {
                    _rightLowerLegBone.rotation = Quaternion.AngleAxis(26f, charRight) * _rightLowerLegBone.rotation;
                }
                return;
            }

            switch (phase)
            {
                case EnemySpecialPhase.HowlerWindup:
                {
                    if (hasDedicatedScreamAnimation)
                    {
                        break;
                    }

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
            _hipsBone = null;
            _leftUpperLegBone = null;
            _rightUpperLegBone = null;
            _leftLowerLegBone = null;
            _rightLowerLegBone = null;
        }

        private void CachePostureBones(Animator animator)
        {
            _boundAnimator = animator;
            _headBone = null;
            _neckBone = null;
            _chestBone = null;
            _spineBone = null;
            _hipsBone = null;
            _leftUpperLegBone = null;
            _rightUpperLegBone = null;
            _leftLowerLegBone = null;
            _rightLowerLegBone = null;

            if (animator != null && animator.isHuman)
            {
                _headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                _neckBone = animator.GetBoneTransform(HumanBodyBones.Neck);
                _chestBone = animator.GetBoneTransform(HumanBodyBones.Chest) ??
                             animator.GetBoneTransform(HumanBodyBones.UpperChest) ??
                             animator.GetBoneTransform(HumanBodyBones.Spine);
                _spineBone = animator.GetBoneTransform(HumanBodyBones.Spine) ?? _chestBone;
                _hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
                _leftUpperLegBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                _rightUpperLegBone = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                _leftLowerLegBone = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                _rightLowerLegBone = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            }
        }

        public static int DetectMeshVariantIndex(Transform visualRoot, EnemyArchetype archetype)
        {
            if (visualRoot == null || ZombieVisualVariantPlanner.GetVariantCount(archetype) <= 1)
            {
                return 0;
            }

            int detected = MatchVariantIndexByName(visualRoot.name, archetype);
            if (detected >= 0)
            {
                return detected;
            }

            for (int i = 0; i < visualRoot.childCount; i++)
            {
                Transform child = visualRoot.GetChild(i);
                if (child == null)
                {
                    continue;
                }

                detected = MatchVariantIndexByName(child.name, archetype);
                if (detected >= 0)
                {
                    return detected;
                }
            }

            return 0;
        }

        private static int MatchVariantIndexByName(string name, EnemyArchetype archetype)
        {
            if (string.IsNullOrEmpty(name))
            {
                return -1;
            }

            if (archetype == EnemyArchetype.Walker)
            {
                if (name.StartsWith("Char_Zombie_Walker_FemaleA", StringComparison.OrdinalIgnoreCase)) return 1;
                if (name.StartsWith("Char_Zombie_Walker_MaleB", StringComparison.OrdinalIgnoreCase)) return 2;
                if (name.StartsWith("Char_Zombie_Walker_MaleA", StringComparison.OrdinalIgnoreCase)) return 0;
            }
            else if (archetype == EnemyArchetype.Runner)
            {
                if (name.StartsWith("Char_Zombie_Runner_Female", StringComparison.OrdinalIgnoreCase)) return 1;
                if (name.StartsWith("Char_Zombie_Runner_Male", StringComparison.OrdinalIgnoreCase)) return 0;
            }

            return -1;
        }

        private static bool DetectDedicatedArchetypeMesh(Transform visualRoot, EnemyArchetype archetype)
        {
            if (visualRoot == null)
            {
                return false;
            }

            if (MatchesDedicatedArchetypeName(visualRoot.name, archetype))
            {
                return true;
            }

            for (int i = 0; i < visualRoot.childCount; i++)
            {
                Transform child = visualRoot.GetChild(i);
                if (child != null && MatchesDedicatedArchetypeName(child.name, archetype))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesDedicatedArchetypeName(string name, EnemyArchetype archetype)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return archetype switch
            {
                EnemyArchetype.Walker =>
                    name.StartsWith("Char_Zombie_Walker_MaleA", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Char_Zombie_Walker_FemaleA", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Char_Zombie_Walker_MaleB", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Char_Zombie_Walker", StringComparison.OrdinalIgnoreCase),
                EnemyArchetype.Runner =>
                    name.StartsWith("Char_Zombie_Runner_Male", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Char_Zombie_Runner_Female", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Char_Zombie_Runner", StringComparison.OrdinalIgnoreCase),
                EnemyArchetype.Howler => name.StartsWith("Char_Zombie_Howler", StringComparison.OrdinalIgnoreCase),
                EnemyArchetype.Riot => name.StartsWith("Char_Zombie_Riot", StringComparison.OrdinalIgnoreCase),
                EnemyArchetype.Crawler => name.StartsWith("Char_Zombie_Crawler", StringComparison.OrdinalIgnoreCase),
                EnemyArchetype.Bruiser => name.StartsWith("Char_Zombie_Bruiser", StringComparison.OrdinalIgnoreCase),
                _ => false
            };
        }

        private static float ComputeSubtleUniformScale(ZombieVisualProfile profile)
        {
            float t = Mathf.Clamp01((profile.GrimeAmount01 * 0.61f) + (profile.BloodAmount01 * 0.39f));
            return Mathf.Lerp(0.97f, 1.03f, t);
        }

        /// <summary>
        /// Vivid signal red for Runner zombie tops (Issue #163) so Runners stand out immediately in combat.
        /// </summary>
        public static Color RunnerSignalRed => new Color(0.90f, 0.14f, 0.14f, 1f);

        private void ApplyTintPropertyBlocks(ZombieVisualProfile profile, Renderer[] visualRenderers)
        {
            bool isRunner = profile.Archetype == EnemyArchetype.Runner;
            Color rawUpperTint = isRunner
                ? RunnerSignalRed
                : ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01, isLowerGarment: false);
            Color rawLowerTint = ComputeCleanGrittyClothingTint(profile.ClothingTint, profile.GrimeAmount01, profile.BloodAmount01 * 0.55f, isLowerGarment: true);
            Color rawSkinTint = ComputeCleanGrittySkinTint(profile.SkinTint, profile.GrimeAmount01, profile.BloodAmount01);

            bool isSpecial = profile.Archetype != EnemyArchetype.Walker && !isRunner;
            float pbrOutfitBlend = isSpecial ? 0.26f : 0.68f;
            // On ZSE/CharacterPBR Runner outfits, keep _BaseColor pure white so the shader preserves the baked
            // vivid signal-red T-shirt (non-white _BaseColor triggers clothLuma * 2.15 darkening!).
            Color pbrUpperTint = isRunner ? Color.white : Color.Lerp(Color.white, rawUpperTint, pbrOutfitBlend);
            Color pbrLowerTint = Color.Lerp(Color.white, rawLowerTint, pbrOutfitBlend);
            Color pbrSkinTint = Color.Lerp(Color.white, rawSkinTint, 0.24f);

            float skinDirt = Mathf.Clamp01(profile.GrimeAmount01 * 0.58f);
            float skinBlood = Mathf.Clamp01(profile.BloodAmount01 * 0.72f);
            float outfitDirt = isRunner
                ? Mathf.Min(Mathf.Clamp01(profile.GrimeAmount01 * 0.62f), 0.14f)
                : Mathf.Clamp01(profile.GrimeAmount01 * 0.62f);
            float outfitBlood = isRunner
                ? Mathf.Min(Mathf.Clamp01(profile.BloodAmount01 * 0.66f), 0.16f)
                : Mathf.Clamp01(profile.BloodAmount01 * 0.66f);

            Color legacyUpperTint = isRunner
                ? RunnerSignalRed
                : (_hasDedicatedArchetypeMesh ? Color.Lerp(Color.white, rawUpperTint, 0.28f) : rawUpperTint);
            Color legacyLowerTint = _hasDedicatedArchetypeMesh ? Color.Lerp(Color.white, rawLowerTint, 0.28f) : rawLowerTint;
            Color legacySkinTint = _hasDedicatedArchetypeMesh ? Color.Lerp(Color.white, rawSkinTint, 0.35f) : rawSkinTint;

            bool sawPbrOutfit = false;
            bool sawPbrSkin = false;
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

                        bool hasDirt = mat != null && mat.HasProperty(_dirtAmountPropId);
                        bool hasBlood = mat != null && mat.HasProperty(_bloodAmountPropId);
                        bool hasSecondary = mat != null && mat.HasProperty(_secondaryTintPropId);
                        bool isCharacterPbr = hasDirt || hasSecondary;
                        bool isSkin = IsSkinSlot(matName, rendererName);

                        _mpb.Clear();
                        if (isCharacterPbr)
                        {
                            if (isSkin)
                            {
                                _mpb.SetColor(_baseColorPropId, pbrSkinTint);
                                if (hasDirt) _mpb.SetFloat(_dirtAmountPropId, skinDirt);
                                if (hasBlood) _mpb.SetFloat(_bloodAmountPropId, skinBlood);
                                sawPbrSkin = true;
                            }
                            else
                            {
                                _mpb.SetColor(_baseColorPropId, pbrUpperTint);
                                if (hasSecondary) _mpb.SetColor(_secondaryTintPropId, pbrLowerTint);
                                if (hasDirt) _mpb.SetFloat(_dirtAmountPropId, outfitDirt);
                                if (hasBlood) _mpb.SetFloat(_bloodAmountPropId, outfitBlood);
                                sawPbrOutfit = true;
                            }
                        }
                        else
                        {
                            Color slotColor;
                            if (isSkin)
                            {
                                slotColor = legacySkinTint;
                            }
                            else if (IsLowerGarmentSlot(matName, rendererName))
                            {
                                slotColor = legacyLowerTint;
                            }
                            else
                            {
                                slotColor = legacyUpperTint;
                            }

                            _mpb.SetColor(_baseColorPropId, slotColor);
                        }

                        r.SetPropertyBlock(_mpb, m);
                        applied++;
                    }
                }
            }

            LastClothingTint = (sawPbrOutfit || applied == 0) ? pbrUpperTint : legacyUpperTint;
            LastSecondaryTint = pbrLowerTint;
            LastSkinTint = (sawPbrSkin || applied == 0) ? pbrSkinTint : legacySkinTint;
            if (!sawPbrOutfit && sawPbrSkin)
            {
                LastDirtAmount = skinDirt;
                LastBloodAmount = skinBlood;
            }
            else
            {
                LastDirtAmount = outfitDirt;
                LastBloodAmount = outfitBlood;
            }

            LastAppliedRendererCount = applied;
        }

        private static Color ComputeCleanGrittyClothingTint(SimColorRgb baseRgb, float grime01, float blood01, bool isLowerGarment)
        {
            // Keep hue variation distinct while normalizing luminance for ZSE/CharacterPBR's clothLuma * 2.15 zone blend
            // so tinted Walkers/Runners never collapse into crushed charcoal-black under URP ACES Linear lighting.
            float r = Mathf.Max(0.01f, baseRgb.R);
            float g = Mathf.Max(0.01f, baseRgb.G);
            float b = Mathf.Max(0.01f, baseRgb.B);
            float maxCh = Mathf.Max(r, Mathf.Max(g, b));
            float targetPeak = isLowerGarment ? 0.64f : 0.80f;
            float normScale = targetPeak / maxCh;
            Color col = new Color(
                Mathf.Clamp(r * normScale, 0.30f, 0.92f),
                Mathf.Clamp(g * normScale, 0.30f, 0.92f),
                Mathf.Clamp(b * normScale, 0.30f, 0.92f),
                1f);

            if (isLowerGarment)
            {
                col = Color.Lerp(col, new Color(0.50f, 0.54f, 0.60f, 1f), 0.28f);
            }

            float grimeMix = Mathf.Clamp01(grime01) * 0.14f;
            col = Color.Lerp(col, new Color(0.54f, 0.48f, 0.42f, 1f), grimeMix);

            float bloodMix = Mathf.Clamp01(blood01) * 0.14f;
            col = Color.Lerp(col, new Color(0.58f, 0.20f, 0.18f, 1f), bloodMix);

            col.a = 1f;
            return col;
        }

        private static Color ComputeCleanGrittySkinTint(SimColorRgb skinRgb, float grime01, float blood01)
        {
            // Subtle necrotic hue shift centered close to 1.0 (ZSE/CharacterPBR skin multiplies _BaseColor directly).
            float r = Mathf.Max(0.01f, skinRgb.R);
            float g = Mathf.Max(0.01f, skinRgb.G);
            float b = Mathf.Max(0.01f, skinRgb.B);
            float maxCh = Mathf.Max(r, Mathf.Max(g, b));
            float normScale = 0.92f / maxCh;
            Color col = new Color(
                Mathf.Clamp(r * normScale, 0.68f, 0.98f),
                Mathf.Clamp(g * normScale, 0.68f, 0.98f),
                Mathf.Clamp(b * normScale, 0.64f, 0.94f),
                1f);

            col = Color.Lerp(col, ZseArtPalette.ZombieSkinPale, 0.14f);
            col = Color.Lerp(col, new Color(0.70f, 0.64f, 0.58f, 1f), Mathf.Clamp01(grime01) * 0.10f);
            col = Color.Lerp(col, new Color(0.72f, 0.36f, 0.32f, 1f), Mathf.Clamp01(blood01) * 0.10f);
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
                ContainsToken(rendererName, "Tongue") ||
                ContainsToken(rendererName, "Lash") ||
                ContainsToken(rendererName, "Eyebrow") ||
                ContainsToken(rendererName, "HeadHitbox") ||
                ContainsToken(rendererName, "Helmet") ||
                ContainsToken(rendererName, "Visor") ||
                ContainsToken(rendererName, "Vest") ||
                ContainsToken(rendererName, "ToolBelt") ||
                ContainsToken(rendererName, "Harness") ||
                ContainsToken(rendererName, "Boot") ||
                ContainsToken(rendererName, "Sneaker") ||
                ContainsToken(rendererName, "Shoe"))
            {
                return true;
            }

            return false;
        }

        private static bool IsSkinSlot(string matName, string rendererName)
        {
            if (ContainsToken(matName, "Skin") || ContainsToken(matName, "_Head"))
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
