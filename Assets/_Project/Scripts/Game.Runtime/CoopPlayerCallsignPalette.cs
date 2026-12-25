using System;
using UnityEngine;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC, deterministic 4-slot Co-op Callsign palette for Survivor avatars.
    /// Applies per-slot Primary (jacket), Secondary (pants/beanie), Patch Accent, and base dirt
    /// strictly via a caller-supplied <see cref="MaterialPropertyBlock"/> across LOD0/LOD1/LOD2
    /// renderers (0 extra Materials, 0 extra VRAM, 0 static object fields — UAL0010/UAL0013 safe).
    /// </summary>
    public static class CoopPlayerCallsignPalette
    {
        public const int SlotCount = 4;
        private const string CharacterPbrShaderName = "ZSE/CharacterPBR";

        public readonly struct CallsignPreset
        {
            public readonly int SlotIndex;
            public readonly string Name;
            public readonly Color PrimaryJacketColor;
            public readonly Color SecondaryPantsColor;
            public readonly Color PatchAccentColor;
            public readonly float BaseDirtAmount;

            public CallsignPreset(
                int slotIndex,
                string name,
                Color primaryJacketColor,
                Color secondaryPantsColor,
                Color patchAccentColor,
                float baseDirtAmount)
            {
                SlotIndex = slotIndex;
                Name = name;
                PrimaryJacketColor = primaryJacketColor;
                SecondaryPantsColor = secondaryPantsColor;
                PatchAccentColor = patchAccentColor;
                BaseDirtAmount = baseDirtAmount;
            }
        }

        public static int ResolveSlotIndex(ulong clientId)
        {
            return (int)(clientId % SlotCount);
        }

        public static CallsignPreset GetPresetForSlot(int slotIndex)
        {
            int normalized = ((slotIndex % SlotCount) + SlotCount) % SlotCount;
            switch (normalized)
            {
                case 0:
                    // Oliv: Field Olive Jacket, Dark Slate Pants, Quarantine-Amber Patch #E5A93C
                    return new CallsignPreset(
                        0,
                        "Oliv",
                        new Color(0.56f, 0.64f, 0.42f, 1.0f),
                        new Color(0.42f, 0.45f, 0.49f, 1.0f),
                        new Color(0.898f, 0.663f, 0.235f, 1.0f),
                        0.14f);

                case 1:
                    // Schieferblau: Steel/Slate-Blue Jacket, Charcoal Pants, Signal-Cyan Patch #44C2E8
                    return new CallsignPreset(
                        1,
                        "Schieferblau",
                        new Color(0.34f, 0.50f, 0.68f, 1.0f),
                        new Color(0.32f, 0.36f, 0.42f, 1.0f),
                        new Color(0.267f, 0.761f, 0.910f, 1.0f),
                        0.12f);

                case 2:
                    // Rostbraun: Weathered Rust-Brown Jacket, Khaki-Charcoal Pants, Rescue-Orange/Red Patch #E85B3F
                    return new CallsignPreset(
                        2,
                        "Rostbraun",
                        new Color(0.68f, 0.40f, 0.28f, 1.0f),
                        new Color(0.44f, 0.40f, 0.35f, 1.0f),
                        new Color(0.910f, 0.357f, 0.247f, 1.0f),
                        0.18f);

                default:
                    // Sandgrau: Warm Desert Sand-Grey Jacket, Olive-Drab Pants, Lime/Sage Tactical Patch #8AD655
                    return new CallsignPreset(
                        3,
                        "Sandgrau",
                        new Color(0.78f, 0.73f, 0.63f, 1.0f),
                        new Color(0.45f, 0.49f, 0.38f, 1.0f),
                        new Color(0.541f, 0.839f, 0.333f, 1.0f),
                        0.14f);
            }
        }

        public static void ApplyToAvatar(Transform visualRoot, int slotIndex, MaterialPropertyBlock reusableMpb)
        {
            if (visualRoot == null || reusableMpb == null)
            {
                return;
            }

            CallsignPreset preset = GetPresetForSlot(slotIndex);
            int baseColorId = Shader.PropertyToID("_BaseColor");
            int secondaryTintId = Shader.PropertyToID("_SecondaryTint");
            int patchColorId = Shader.PropertyToID("_PatchColor");
            int dirtAmountId = Shader.PropertyToID("_DirtAmount");

            Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || IsExcludedRendererHierarchy(r.transform, visualRoot))
                {
                    continue;
                }

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null)
                    {
                        continue;
                    }

                    string matName = mat.name;
                    if (IsSkippedMaterial(matName))
                    {
                        continue;
                    }

                    string shaderName = mat.shader != null ? mat.shader.name : string.Empty;
                    bool isCharPbrOutfit =
                        string.Equals(shaderName, CharacterPbrShaderName, StringComparison.Ordinal) &&
                        (ContainsToken(matName, "Outfit") ||
                         ContainsToken(matName, "Jacket") ||
                         ContainsToken(matName, "Pants") ||
                         ContainsToken(matName, "Cloth"));

                    bool isLegacyJacket = ContainsToken(matName, "Mat_Char_Survivor_Jacket");
                    bool isLegacyPants = ContainsToken(matName, "Mat_Char_Survivor_Pants");

                    if (!isCharPbrOutfit && !isLegacyJacket && !isLegacyPants)
                    {
                        continue;
                    }

                    reusableMpb.Clear();
                    if (isCharPbrOutfit)
                    {
                        reusableMpb.SetColor(baseColorId, preset.PrimaryJacketColor);
                        reusableMpb.SetColor(secondaryTintId, preset.SecondaryPantsColor);
                        reusableMpb.SetColor(patchColorId, preset.PatchAccentColor);
                        reusableMpb.SetFloat(dirtAmountId, preset.BaseDirtAmount);
                    }
                    else if (isLegacyJacket)
                    {
                        reusableMpb.SetColor(baseColorId, preset.PrimaryJacketColor);
                        if (mat.HasProperty(dirtAmountId))
                        {
                            reusableMpb.SetFloat(dirtAmountId, preset.BaseDirtAmount);
                        }
                    }
                    else
                    {
                        reusableMpb.SetColor(baseColorId, preset.SecondaryPantsColor);
                        if (mat.HasProperty(dirtAmountId))
                        {
                            reusableMpb.SetFloat(dirtAmountId, preset.BaseDirtAmount);
                        }
                    }

                    r.SetPropertyBlock(reusableMpb, m);
                }
            }
        }

        private static bool IsExcludedRendererHierarchy(Transform candidate, Transform rootStop)
        {
            Transform cur = candidate;
            while (cur != null && cur != rootStop)
            {
                string name = cur.name;
                if (StartsWithToken(name, "WorldMelee_") ||
                    StartsWithToken(name, "WorldFirearm_") ||
                    StartsWithToken(name, "WorldMod_") ||
                    StartsWithToken(name, "Attach_Weapon_") ||
                    StartsWithToken(name, "Anchor_Hand_"))
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        private static bool IsSkippedMaterial(string matName)
        {
            return string.IsNullOrEmpty(matName) ||
                   ContainsToken(matName, "Skin") ||
                   ContainsToken(matName, "Head") ||
                   ContainsToken(matName, "Eye") ||
                   ContainsToken(matName, "Hair") ||
                   ContainsToken(matName, "Beard") ||
                   ContainsToken(matName, "Brow") ||
                   ContainsToken(matName, "Lash") ||
                   ContainsToken(matName, "Teeth") ||
                   ContainsToken(matName, "Tongue") ||
                   ContainsToken(matName, "Weapon") ||
                   ContainsToken(matName, "WP_") ||
                   ContainsToken(matName, "Mod_");
        }

        private static bool ContainsToken(string source, string token)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool StartsWithToken(string source, string token)
        {
            return !string.IsNullOrEmpty(source) && source.StartsWith(token, StringComparison.OrdinalIgnoreCase);
        }
    }
}
