using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Text-first JSON configuration loader for Sprint 1 configs with safe deterministic fallbacks.
    /// </summary>
    public static class JsonConfigLoader
    {
        public static ItemsAndLoadoutsConfig LoadItemsAndLoadouts(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return ItemsAndLoadoutsConfig.Default();
            }

            try
            {
                ItemsAndLoadoutsConfigData data = JsonUtility.FromJson<ItemsAndLoadoutsConfigData>(configAsset.text);
                return data != null ? ItemsAndLoadoutsConfig.FromData(data) : ItemsAndLoadoutsConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse items_and_loadouts.json; using defaults. {ex.Message}");
                return ItemsAndLoadoutsConfig.Default();
            }
        }

        public static CombatAndNoiseConfig LoadCombatAndNoise(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return CombatAndNoiseConfig.Default();
            }

            try
            {
                CombatAndNoiseConfigData data = JsonUtility.FromJson<CombatAndNoiseConfigData>(configAsset.text);
                return data != null ? CombatAndNoiseConfig.FromData(data) : CombatAndNoiseConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse combat_and_noise.json; using defaults. {ex.Message}");
                return CombatAndNoiseConfig.Default();
            }
        }

        public static EnemiesConfig LoadEnemies(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return EnemiesConfig.Default();
            }

            try
            {
                EnemiesConfigData data = JsonUtility.FromJson<EnemiesConfigData>(configAsset.text);
                return data != null ? EnemiesConfig.FromData(data) : EnemiesConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse enemies.json; using defaults. {ex.Message}");
                return EnemiesConfig.Default();
            }
        }

        public static InfectionConfig LoadInfection(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return InfectionConfig.Default();
            }

            try
            {
                InfectionConfigData data = JsonUtility.FromJson<InfectionConfigData>(configAsset.text);
                return data != null ? InfectionConfig.FromData(data) : InfectionConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse infection.json; using defaults. {ex.Message}");
                return InfectionConfig.Default();
            }
        }

        public static ExtractionConfig LoadExtraction(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return ExtractionConfig.Default();
            }

            try
            {
                ExtractionConfigData data = JsonUtility.FromJson<ExtractionConfigData>(configAsset.text);
                return data != null ? ExtractionConfig.FromData(data) : ExtractionConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse extraction.json; using defaults. {ex.Message}");
                return ExtractionConfig.Default();
            }
        }

        public static AtmosphereConfig LoadAtmosphere(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return AtmosphereConfig.Default();
            }

            try
            {
                AtmosphereConfigData data = JsonUtility.FromJson<AtmosphereConfigData>(configAsset.text);
                return data != null ? AtmosphereConfig.FromData(data) : AtmosphereConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse atmosphere.json; using defaults. {ex.Message}");
                return AtmosphereConfig.Default();
            }
        }

        public static SectorCatalogConfig LoadSectorCatalog(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return SectorCatalogConfig.Default();
            }

            try
            {
                SectorCatalogConfigData data = JsonUtility.FromJson<SectorCatalogConfigData>(configAsset.text);
                return data != null ? SectorCatalogConfig.FromData(data) : SectorCatalogConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse sectors.json; using defaults. {ex.Message}");
                return SectorCatalogConfig.Default();
            }
        }

        public static SurvivalConfig LoadSurvival(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return SurvivalConfig.Default();
            }

            try
            {
                SurvivalConfigData data = JsonUtility.FromJson<SurvivalConfigData>(configAsset.text);
                return data != null ? SurvivalConfig.FromData(data) : SurvivalConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse survival.json; using defaults. {ex.Message}");
                return SurvivalConfig.Default();
            }
        }

        public static TraderCatalogConfig LoadTraderCatalog(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return TraderCatalogConfig.Default();
            }

            try
            {
                TraderCatalogConfigData data = JsonUtility.FromJson<TraderCatalogConfigData>(configAsset.text);
                return data != null ? TraderCatalogConfig.FromData(data) : TraderCatalogConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse traders.json; using defaults. {ex.Message}");
                return TraderCatalogConfig.Default();
            }
        }

        public static BunkerAndCraftingConfig LoadBunkerAndCrafting(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return BunkerAndCraftingConfig.Default();
            }

            try
            {
                BunkerAndCraftingConfigData data = JsonUtility.FromJson<BunkerAndCraftingConfigData>(configAsset.text);
                return data != null ? BunkerAndCraftingConfig.FromData(data) : BunkerAndCraftingConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse bunker_and_crafting.json; using defaults. {ex.Message}");
                return BunkerAndCraftingConfig.Default();
            }
        }

        public static CrewAndSkillsConfig LoadCrewAndSkills(TextAsset configAsset)
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return CrewAndSkillsConfig.Default();
            }

            try
            {
                CrewAndSkillsConfigData data = JsonUtility.FromJson<CrewAndSkillsConfigData>(configAsset.text);
                return data != null ? CrewAndSkillsConfig.FromData(data) : CrewAndSkillsConfig.Default();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse crew_and_skills.json; using defaults. {ex.Message}");
                return CrewAndSkillsConfig.Default();
            }
        }
    }
}
