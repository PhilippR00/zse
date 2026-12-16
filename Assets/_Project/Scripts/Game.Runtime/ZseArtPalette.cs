using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Single Source of Truth for the ZSE Mini-Art-Bible color palette (Clean-Gritty Stylized PBR,
    /// Central European Late-Autumn Suburb). Every runtime color, light tint, fog, and VFX reads from here.
    /// </summary>
    public static class ZseArtPalette
    {
        // Core Environment Palette (Mini-Art-Bible §7)
        public static readonly Color AsphaltSlate = Hex("#2D3238");
        public static readonly Color WeatheredPlaster = Hex("#8D8E88");
        public static readonly Color ClinkerRust = Hex("#734232");
        public static readonly Color HedgeMoss = Hex("#374636");
        public static readonly Color CoolShadowBase = Hex("#161E26");

        // Gameplay Signal Accents (Sparse & High-Readability)
        public static readonly Color QuarantineAmber = Hex("#D9A426");
        public static readonly Color MedicalInfectionRed = Hex("#C7382B");

        // Atmospheric Lighting & Late-Autumn Accents (calibrated for Unity Linear HDR — dry crisp late autumn)
        public static readonly Color AutumnSunWarm = Hex("#FFE9CA");
        public static readonly Color AutumnSkyAmbient = Hex("#B2C8DE");
        public static readonly Color AutumnEquatorAmbient = Hex("#929FAB");
        public static readonly Color AutumnGroundAmbient = Hex("#645C52");
        public static readonly Color AutumnFogMist = Hex("#8492A0");

        public static readonly Color NightMoonKey = Hex("#7E9EC9");
        public static readonly Color NightSkyAmbient = Hex("#314661");
        public static readonly Color NightEquatorAmbient = Hex("#223247");
        public static readonly Color NightGroundAmbient = Hex("#16202C");
        public static readonly Color NightFogDeep = Hex("#151F2B");

        public static readonly Color StreetLampWarm = Hex("#FFD48C");
        public static readonly Color FlashlightBeamWarm = Hex("#FFF4E0");
        public static readonly Color AutumnFoliageOchre = Hex("#B8823B");
        public static readonly Color AutumnFoliageRust = Hex("#9E4D2F");
        public static readonly Color ZombieSkinPale = Hex("#6C7466");
        public static readonly Color BloodStainDark = Hex("#5E1C18");
        public static readonly Color TritiumGreen = Hex("#72E588");
        public static readonly Color OffWhitePaint = Hex("#D8D7CE");

        private static Color Hex(string html)
        {
            return ColorUtility.TryParseHtmlString(html, out Color parsed) ? parsed : new Color(0.18f, 0.20f, 0.22f, 1f);
        }
    }
}
