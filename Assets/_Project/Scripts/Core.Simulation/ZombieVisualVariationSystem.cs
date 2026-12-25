using System;

namespace ZSE.Core.Simulation
{
    public enum ZombieOutfitTheme
    {
        CivilianParka = 0,
        MechanicBlue = 1,
        ParcelService = 2,
        SupermarketApron = 3,
        MedicalCoat = 4,
        QuarantineHiVis = 5,
        RiotTactical = 6
    }

    public enum ZombieSpawnContext
    {
        OutdoorStreet = 0,
        ResidentialHouse = 1,
        MainPoiCommercial = 2,
        MainPoiIndustrial = 3,
        MainPoiMedical = 4,
        CheckpointOrExfil = 5,
        WanderingHorde = 6,
        LoudExfilSurge = 7
    }

    /// <summary>
    /// Pure-C# linear-safe RGB color tint (no UnityEngine dependency).
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public readonly struct SimColorRgb : IEquatable<SimColorRgb>
    {
        public float R { get; }
        public float G { get; }
        public float B { get; }

        public SimColorRgb(float r, float g, float b)
        {
            R = SimMath.ClampFinite(r, 0f, 1f, 0.5f);
            G = SimMath.ClampFinite(g, 0f, 1f, 0.5f);
            B = SimMath.ClampFinite(b, 0f, 1f, 0.5f);
        }

        public float MaxChannel => Math.Max(R, Math.Max(G, B));

        public float MinChannel => Math.Min(R, Math.Min(G, B));

        public float Saturation
        {
            get
            {
                float max = MaxChannel;
                return max <= 0.0001f ? 0f : (max - MinChannel) / max;
            }
        }

        public bool IsFiniteAndUnitRange =>
            SimMath.IsFinite(R) && SimMath.IsFinite(G) && SimMath.IsFinite(B) &&
            R >= 0f && R <= 1f &&
            G >= 0f && G <= 1f &&
            B >= 0f && B <= 1f;

        public bool Equals(SimColorRgb other)
        {
            return R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B);
        }

        public override bool Equals(object obj)
        {
            return obj is SimColorRgb other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(R, G, B);
        }

        public override string ToString()
        {
            return $"({R:F3}, {G:F3}, {B:F3})";
        }
    }

    /// <summary>
    /// Deterministic 0-VRAM visual and silhouette specification for a spawned zombie instance.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public readonly struct ZombieVisualProfile
    {
        public EnemyArchetype Archetype { get; }
        public int VariantIndex { get; }
        public ZombieOutfitTheme OutfitTheme { get; }
        public ZombieAmbientTrait AmbientTrait { get; }

        public float ScaleX { get; }
        public float ScaleY { get; }
        public float ScaleZ { get; }

        public float ColliderHeightMeters { get; }
        public float ColliderRadiusMeters { get; }
        public float EyeHeightMeters { get; }

        public SimColorRgb ClothingTint { get; }
        public SimColorRgb SkinTint { get; }

        public float GrimeAmount01 { get; }
        public float BloodAmount01 { get; }

        public bool HasRiotHelmet { get; }
        public bool HasRiotVest { get; }
        public bool HasBruiserHarness { get; }
        public bool HasHowlerThroatStain { get; }
        public bool UseCrouchedAmbushPosture { get; }

        public ZombieVisualProfile(
            EnemyArchetype archetype,
            ZombieOutfitTheme outfitTheme,
            ZombieAmbientTrait ambientTrait,
            float scaleX,
            float scaleY,
            float scaleZ,
            float colliderHeightMeters,
            float colliderRadiusMeters,
            float eyeHeightMeters,
            SimColorRgb clothingTint,
            SimColorRgb skinTint,
            float grimeAmount01,
            float bloodAmount01,
            bool hasRiotHelmet,
            bool hasRiotVest,
            bool hasBruiserHarness,
            bool hasHowlerThroatStain,
            bool useCrouchedAmbushPosture,
            int variantIndex = 0)
        {
            Archetype = archetype;
            int maxVariantIndex = ZombieVisualVariantPlanner.GetVariantCount(archetype) - 1;
            VariantIndex = Math.Clamp(variantIndex, 0, maxVariantIndex);
            OutfitTheme = outfitTheme;
            AmbientTrait = ambientTrait;
            ScaleX = SimMath.ClampFinite(scaleX, 0.5f, 2.0f, 1.0f);
            ScaleY = SimMath.ClampFinite(scaleY, 0.5f, 2.0f, 1.0f);
            ScaleZ = SimMath.ClampFinite(scaleZ, 0.5f, 2.0f, 1.0f);
            ColliderHeightMeters = SimMath.ClampFinite(colliderHeightMeters, 0.6f, 2.8f, 1.75f);
            ColliderRadiusMeters = SimMath.ClampFinite(colliderRadiusMeters, 0.18f, 0.9f, 0.34f);
            EyeHeightMeters = SimMath.ClampFinite(eyeHeightMeters, 0.4f, 2.5f, 1.45f);
            ClothingTint = clothingTint;
            SkinTint = skinTint;
            GrimeAmount01 = SimMath.ClampFinite(grimeAmount01, 0f, 1f, 0.45f);
            BloodAmount01 = SimMath.ClampFinite(bloodAmount01, 0f, 1f, 0.25f);
            HasRiotHelmet = hasRiotHelmet;
            HasRiotVest = hasRiotVest;
            HasBruiserHarness = hasBruiserHarness;
            HasHowlerThroatStain = hasHowlerThroatStain;
            UseCrouchedAmbushPosture = useCrouchedAmbushPosture;
        }
    }

    /// <summary>
    /// Stateless deterministic planner producing clean-gritty PBR outfit tints, silhouette scales,
    /// collider dimensions, gear toggles, and ambient traits for all 6 zombie archetypes.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class ZombieVisualVariantPlanner
    {
        public static int GetVariantCount(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                    return 3;
                case EnemyArchetype.Runner:
                    return 2;
                default:
                    return 1;
            }
        }

        public static int SelectVariantIndex(EnemyArchetype archetype, int seed)
        {
            int count = GetVariantCount(archetype);
            if (count <= 1)
            {
                return 0;
            }

            uint salt = unchecked(0x56415233u ^ ((uint)((int)archetype + 1) * 0x9E3779B9u));
            uint x = DeterministicRng.MixSeed(seed, salt);
            x ^= x >> 16;
            x = unchecked(x * 0x7FEB352Du);
            x ^= x >> 15;
            x = unchecked(x * 0x846CA68Bu);
            x ^= x >> 16;
            return (int)(x % (uint)count);
        }

        public static string GetVariantSuffix(EnemyArchetype archetype, int variantIndex)
        {
            int count = GetVariantCount(archetype);
            int clamped = Math.Clamp(variantIndex, 0, count - 1);
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                    if (clamped == 1) return "FemaleA";
                    if (clamped == 2) return "MaleB";
                    return "MaleA";
                case EnemyArchetype.Runner:
                    return clamped == 1 ? "Female" : "Male";
                default:
                    return string.Empty;
            }
        }

        public static string GetPrefabBaseName(EnemyArchetype archetype, int variantIndex)
        {
            string archName;
            switch (archetype)
            {
                case EnemyArchetype.Walker: archName = "Walker"; break;
                case EnemyArchetype.Runner: archName = "Runner"; break;
                case EnemyArchetype.Howler: archName = "Howler"; break;
                case EnemyArchetype.Riot: archName = "Riot"; break;
                case EnemyArchetype.Crawler: archName = "Crawler"; break;
                case EnemyArchetype.Bruiser: archName = "Bruiser"; break;
                default: archName = "Walker"; break;
            }

            string suffix = GetVariantSuffix(archetype, variantIndex);
            return string.IsNullOrEmpty(suffix)
                ? $"Zombie_{archName}"
                : $"Zombie_{archName}_{suffix}";
        }

        public static ZombieSpawnContext ClassifyBuildingContext(string buildingId, bool isResidential)
        {
            if (!string.IsNullOrEmpty(buildingId))
            {
                if (ContainsIgnoreCase(buildingId, "kfz") ||
                    ContainsIgnoreCase(buildingId, "werkstatt") ||
                    ContainsIgnoreCase(buildingId, "trafo") ||
                    ContainsIgnoreCase(buildingId, "garagen"))
                {
                    return ZombieSpawnContext.MainPoiIndustrial;
                }

                if (ContainsIgnoreCase(buildingId, "apotheke") ||
                    ContainsIgnoreCase(buildingId, "arzt") ||
                    ContainsIgnoreCase(buildingId, "sanitaet") ||
                    ContainsIgnoreCase(buildingId, "klinik"))
                {
                    return ZombieSpawnContext.MainPoiMedical;
                }

                if (ContainsIgnoreCase(buildingId, "wachposten") ||
                    ContainsIgnoreCase(buildingId, "checkpoint") ||
                    ContainsIgnoreCase(buildingId, "nordtor"))
                {
                    return ZombieSpawnContext.CheckpointOrExfil;
                }
            }

            return isResidential
                ? ZombieSpawnContext.ResidentialHouse
                : ZombieSpawnContext.MainPoiCommercial;
        }

        public static ZombieVisualProfile BuildProfile(
            EnemyArchetype archetype,
            int seed,
            ZombieSpawnContext context = ZombieSpawnContext.OutdoorStreet,
            int? overrideVariantIndex = null)
        {
            int variantCount = GetVariantCount(archetype);
            int rawVariantIndex = overrideVariantIndex.HasValue
                ? overrideVariantIndex.Value
                : SelectVariantIndex(archetype, seed);
            int variantIndex = Math.Clamp(rawVariantIndex, 0, variantCount - 1);

            uint salt = 0x56495331u ^
                        unchecked((uint)((int)archetype + 1) * 0x9E3779B9u) ^
                        unchecked((uint)((int)context + 1) * 0x85EBCA6Bu);
            uint rng = DeterministicRng.MixSeed(seed, salt);

            ZombieOutfitTheme outfit = SelectOutfitTheme(archetype, context, ref rng);
            ZombieAmbientTrait ambientTrait = SelectAmbientTrait(context, ref rng);

            float scaleX;
            float scaleY;
            float scaleZ;
            float colliderHeight;
            float colliderRadius;
            float eyeHeight;
            bool hasRiotHelmet = false;
            bool hasRiotVest = false;
            bool hasBruiserHarness = false;
            bool hasHowlerThroatStain = false;
            bool useCrouchedAmbushPosture = false;

            switch (archetype)
            {
                case EnemyArchetype.Howler:
                    scaleX = 0.88f;
                    scaleY = 1.07f;
                    scaleZ = 0.86f;
                    colliderHeight = 1.75f;
                    colliderRadius = 0.30f;
                    eyeHeight = 1.45f;
                    hasHowlerThroatStain = true;
                    break;

                case EnemyArchetype.Riot:
                    scaleX = 1.06f;
                    scaleY = 1.04f;
                    scaleZ = 1.08f;
                    colliderHeight = 1.75f;
                    colliderRadius = 0.38f;
                    eyeHeight = 1.45f;
                    hasRiotHelmet = true;
                    hasRiotVest = true;
                    break;

                case EnemyArchetype.Crawler:
                    scaleX = 0.98f;
                    scaleY = 0.72f;
                    scaleZ = 1.02f;
                    colliderHeight = 1.05f;
                    colliderRadius = 0.36f;
                    eyeHeight = 0.85f;
                    useCrouchedAmbushPosture = true;
                    break;

                case EnemyArchetype.Bruiser:
                    scaleX = 1.26f;
                    scaleY = 1.15f;
                    scaleZ = 1.24f;
                    colliderHeight = 2.02f;
                    colliderRadius = 0.46f;
                    eyeHeight = 1.68f;
                    hasBruiserHarness = true;
                    break;

                default:
                    // Walker / Runner share natural human height variance (0.94x - 1.08x uniform).
                    float uniformScale = 0.94f + (float)(DeterministicRng.NextUnitDouble(ref rng) * 0.14);
                    scaleX = uniformScale;
                    scaleY = uniformScale;
                    scaleZ = uniformScale;
                    colliderHeight = 1.75f;
                    colliderRadius = 0.34f;
                    eyeHeight = 1.45f;
                    break;
            }

            SimColorRgb clothingTint = RollClothingTint(outfit, ref rng);
            SimColorRgb skinTint = RollSkinTint(archetype, ref rng);

            float grimeBase = (context == ZombieSpawnContext.MainPoiIndustrial || archetype == EnemyArchetype.Crawler || archetype == EnemyArchetype.Bruiser)
                ? 0.52f
                : (context == ZombieSpawnContext.MainPoiMedical ? 0.30f : 0.40f);
            float grimeAmount = Math.Clamp(grimeBase + (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.32), 0.15f, 0.90f);

            float bloodBase = (ambientTrait == ZombieAmbientTrait.Feeder || archetype == EnemyArchetype.Howler || archetype == EnemyArchetype.Bruiser)
                ? 0.52f
                : (context == ZombieSpawnContext.LoudExfilSurge ? 0.44f : 0.28f);
            float bloodAmount = Math.Clamp(bloodBase + (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.30), 0.08f, 0.88f);

            return new ZombieVisualProfile(
                archetype,
                outfit,
                ambientTrait,
                scaleX,
                scaleY,
                scaleZ,
                colliderHeight,
                colliderRadius,
                eyeHeight,
                clothingTint,
                skinTint,
                grimeAmount,
                bloodAmount,
                hasRiotHelmet,
                hasRiotVest,
                hasBruiserHarness,
                hasHowlerThroatStain,
                useCrouchedAmbushPosture,
                variantIndex);
        }

        private static ZombieOutfitTheme SelectOutfitTheme(
            EnemyArchetype archetype,
            ZombieSpawnContext context,
            ref uint rng)
        {
            if (archetype == EnemyArchetype.Riot)
            {
                return ZombieOutfitTheme.RiotTactical;
            }

            if (archetype == EnemyArchetype.Bruiser)
            {
                double bruiserRoll = DeterministicRng.NextUnitDouble(ref rng);
                if (context == ZombieSpawnContext.MainPoiIndustrial)
                {
                    return bruiserRoll < 0.70 ? ZombieOutfitTheme.MechanicBlue : ZombieOutfitTheme.QuarantineHiVis;
                }

                if (context == ZombieSpawnContext.CheckpointOrExfil || context == ZombieSpawnContext.MainPoiMedical)
                {
                    return bruiserRoll < 0.65 ? ZombieOutfitTheme.QuarantineHiVis : ZombieOutfitTheme.MechanicBlue;
                }

                return bruiserRoll < 0.52 ? ZombieOutfitTheme.MechanicBlue : ZombieOutfitTheme.QuarantineHiVis;
            }

            double roll = DeterministicRng.NextUnitDouble(ref rng);
            switch (context)
            {
                case ZombieSpawnContext.ResidentialHouse:
                    if (roll < 0.60) return ZombieOutfitTheme.CivilianParka;
                    if (roll < 0.75) return ZombieOutfitTheme.ParcelService;
                    if (roll < 0.90) return ZombieOutfitTheme.SupermarketApron;
                    return ZombieOutfitTheme.MechanicBlue;

                case ZombieSpawnContext.MainPoiCommercial:
                    if (roll < 0.42) return ZombieOutfitTheme.SupermarketApron;
                    if (roll < 0.66) return ZombieOutfitTheme.ParcelService;
                    if (roll < 0.90) return ZombieOutfitTheme.CivilianParka;
                    return ZombieOutfitTheme.MechanicBlue;

                case ZombieSpawnContext.MainPoiIndustrial:
                    if (roll < 0.55) return ZombieOutfitTheme.MechanicBlue;
                    if (roll < 0.77) return ZombieOutfitTheme.QuarantineHiVis;
                    if (roll < 0.90) return ZombieOutfitTheme.ParcelService;
                    return ZombieOutfitTheme.CivilianParka;

                case ZombieSpawnContext.MainPoiMedical:
                    if (roll < 0.58) return ZombieOutfitTheme.MedicalCoat;
                    if (roll < 0.78) return ZombieOutfitTheme.QuarantineHiVis;
                    return ZombieOutfitTheme.CivilianParka;

                case ZombieSpawnContext.CheckpointOrExfil:
                    if (roll < 0.42) return ZombieOutfitTheme.QuarantineHiVis;
                    if (roll < 0.68) return ZombieOutfitTheme.CivilianParka;
                    if (roll < 0.86) return ZombieOutfitTheme.MechanicBlue;
                    return ZombieOutfitTheme.MedicalCoat;

                default:
                    // OutdoorStreet, WanderingHorde, LoudExfilSurge: full civilian/service variety across all 6 non-Riot themes.
                    if (roll < 0.30) return ZombieOutfitTheme.CivilianParka;
                    if (roll < 0.46) return ZombieOutfitTheme.MechanicBlue;
                    if (roll < 0.62) return ZombieOutfitTheme.ParcelService;
                    if (roll < 0.76) return ZombieOutfitTheme.SupermarketApron;
                    if (roll < 0.88) return ZombieOutfitTheme.MedicalCoat;
                    return ZombieOutfitTheme.QuarantineHiVis;
            }
        }

        private static ZombieAmbientTrait SelectAmbientTrait(ZombieSpawnContext context, ref uint rng)
        {
            if (context == ZombieSpawnContext.WanderingHorde || context == ZombieSpawnContext.LoudExfilSurge)
            {
                return ZombieAmbientTrait.Standard;
            }

            double roll = DeterministicRng.NextUnitDouble(ref rng);
            switch (context)
            {
                case ZombieSpawnContext.ResidentialHouse:
                    if (roll < 0.45) return ZombieAmbientTrait.DormantSleeper;
                    if (roll < 0.60) return ZombieAmbientTrait.DoorKnocker;
                    if (roll < 0.75) return ZombieAmbientTrait.Feeder;
                    return ZombieAmbientTrait.Standard;

                case ZombieSpawnContext.OutdoorStreet:
                    if (roll < 0.12) return ZombieAmbientTrait.Feeder;
                    if (roll < 0.22) return ZombieAmbientTrait.DoorKnocker;
                    return ZombieAmbientTrait.Standard;

                case ZombieSpawnContext.CheckpointOrExfil:
                    if (roll < 0.10) return ZombieAmbientTrait.Feeder;
                    if (roll < 0.18) return ZombieAmbientTrait.DoorKnocker;
                    return ZombieAmbientTrait.Standard;

                default:
                    // MainPoiCommercial, MainPoiIndustrial, MainPoiMedical
                    if (roll < 0.22) return ZombieAmbientTrait.DormantSleeper;
                    if (roll < 0.34) return ZombieAmbientTrait.Feeder;
                    if (roll < 0.44) return ZombieAmbientTrait.DoorKnocker;
                    return ZombieAmbientTrait.Standard;
            }
        }

        private static SimColorRgb RollClothingTint(ZombieOutfitTheme outfit, ref uint rng)
        {
            float baseR;
            float baseG;
            float baseB;
            double sub = DeterministicRng.NextUnitDouble(ref rng);

            switch (outfit)
            {
                case ZombieOutfitTheme.CivilianParka:
                    if (sub < 0.25) { baseR = 0.30f; baseG = 0.34f; baseB = 0.29f; }      // olive-slate
                    else if (sub < 0.50) { baseR = 0.24f; baseG = 0.28f; baseB = 0.35f; } // weathered navy
                    else if (sub < 0.75) { baseR = 0.27f; baseG = 0.27f; baseB = 0.28f; } // faded charcoal
                    else { baseR = 0.38f; baseG = 0.34f; baseB = 0.30f; }                 // taupe-brown
                    break;

                case ZombieOutfitTheme.MechanicBlue:
                    if (sub < 0.50) { baseR = 0.23f; baseG = 0.30f; baseB = 0.38f; }
                    else { baseR = 0.26f; baseG = 0.33f; baseB = 0.41f; }
                    break;

                case ZombieOutfitTheme.ParcelService:
                    if (sub < 0.50) { baseR = 0.44f; baseG = 0.38f; baseB = 0.28f; }
                    else { baseR = 0.36f; baseG = 0.31f; baseB = 0.26f; }
                    break;

                case ZombieOutfitTheme.SupermarketApron:
                    if (sub < 0.50) { baseR = 0.27f; baseG = 0.37f; baseB = 0.32f; }
                    else { baseR = 0.26f; baseG = 0.35f; baseB = 0.36f; }
                    break;

                case ZombieOutfitTheme.MedicalCoat:
                    if (sub < 0.50) { baseR = 0.62f; baseG = 0.63f; baseB = 0.60f; }
                    else { baseR = 0.57f; baseG = 0.60f; baseB = 0.58f; }
                    break;

                case ZombieOutfitTheme.QuarantineHiVis:
                    // Weathered dirty safety ochre (muted saturation, clean-gritty PBR — never neon).
                    if (sub < 0.50) { baseR = 0.57f; baseG = 0.52f; baseB = 0.31f; }
                    else { baseR = 0.54f; baseG = 0.47f; baseB = 0.30f; }
                    break;

                default: // RiotTactical
                    if (sub < 0.50) { baseR = 0.19f; baseG = 0.21f; baseB = 0.24f; }
                    else { baseR = 0.23f; baseG = 0.24f; baseB = 0.26f; }
                    break;
            }

            float jitterR = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.08);
            float jitterG = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.08);
            float jitterB = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.08);
            return new SimColorRgb(
                Math.Clamp(baseR + jitterR, 0.12f, 0.72f),
                Math.Clamp(baseG + jitterG, 0.12f, 0.72f),
                Math.Clamp(baseB + jitterB, 0.12f, 0.72f));
        }

        private static SimColorRgb RollSkinTint(EnemyArchetype archetype, ref uint rng)
        {
            double sub = DeterministicRng.NextUnitDouble(ref rng);
            float baseR;
            float baseG;
            float baseB;

            if (archetype == EnemyArchetype.Howler)
            {
                baseR = 0.50f;
                baseG = 0.52f;
                baseB = 0.48f;
            }
            else if (archetype == EnemyArchetype.Bruiser)
            {
                baseR = 0.44f;
                baseG = 0.46f;
                baseB = 0.41f;
            }
            else if (sub < 0.33)
            {
                baseR = 0.48f;
                baseG = 0.50f;
                baseB = 0.44f;
            }
            else if (sub < 0.66)
            {
                baseR = 0.44f;
                baseG = 0.47f;
                baseB = 0.42f;
            }
            else
            {
                baseR = 0.52f;
                baseG = 0.49f;
                baseB = 0.43f;
            }

            float jR = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.06);
            float jG = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.06);
            float jB = (float)((DeterministicRng.NextUnitDouble(ref rng) - 0.5) * 0.06);
            return new SimColorRgb(
                Math.Clamp(baseR + jR, 0.25f, 0.68f),
                Math.Clamp(baseG + jG, 0.25f, 0.68f),
                Math.Clamp(baseB + jB, 0.25f, 0.64f));
        }

        private static bool ContainsIgnoreCase(string source, string token)
        {
            return source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
