using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Text-first JSON configuration loader with safe deterministic fallbacks.
    /// </summary>
    public static class JsonConfigLoader
    {
        public static ItemsAndLoadoutsConfig LoadItemsAndLoadouts(TextAsset configAsset) =>
            LoadConfig<ItemsAndLoadoutsConfigData, ItemsAndLoadoutsConfig>(
                configAsset, "items_and_loadouts.json", ItemsAndLoadoutsConfig.FromData, ItemsAndLoadoutsConfig.Default);

        public static CombatAndNoiseConfig LoadCombatAndNoise(TextAsset configAsset) =>
            LoadConfig<CombatAndNoiseConfigData, CombatAndNoiseConfig>(
                configAsset, "combat_and_noise.json", CombatAndNoiseConfig.FromData, CombatAndNoiseConfig.Default);

        public static EnemiesConfig LoadEnemies(TextAsset configAsset) =>
            LoadConfig<EnemiesConfigData, EnemiesConfig>(
                configAsset, "enemies.json", EnemiesConfig.FromData, EnemiesConfig.Default);

        public static InfectionConfig LoadInfection(TextAsset configAsset) =>
            LoadConfig<InfectionConfigData, InfectionConfig>(
                configAsset, "infection.json", InfectionConfig.FromData, InfectionConfig.Default);

        public static ExtractionConfig LoadExtraction(TextAsset configAsset) =>
            LoadConfig<ExtractionConfigData, ExtractionConfig>(
                configAsset, "extraction.json", ExtractionConfig.FromData, ExtractionConfig.Default);

        public static AtmosphereConfig LoadAtmosphere(TextAsset configAsset) =>
            LoadConfig<AtmosphereConfigData, AtmosphereConfig>(
                configAsset, "atmosphere.json", AtmosphereConfig.FromData, AtmosphereConfig.Default);

        public static SectorCatalogConfig LoadSectorCatalog(TextAsset configAsset) =>
            LoadConfig<SectorCatalogConfigData, SectorCatalogConfig>(
                configAsset, "sectors.json", SectorCatalogConfig.FromData, SectorCatalogConfig.Default);

        public static SurvivalConfig LoadSurvival(TextAsset configAsset) =>
            LoadConfig<SurvivalConfigData, SurvivalConfig>(
                configAsset, "survival.json", SurvivalConfig.FromData, SurvivalConfig.Default);

        public static TraderCatalogConfig LoadTraderCatalog(TextAsset configAsset) =>
            LoadConfig<TraderCatalogConfigData, TraderCatalogConfig>(
                configAsset, "traders.json", TraderCatalogConfig.FromData, TraderCatalogConfig.Default);

        public static ContractCatalogConfig LoadContractCatalog(TextAsset configAsset) =>
            LoadConfig<ContractCatalogConfigData, ContractCatalogConfig>(
                configAsset, "contracts.json", ContractCatalogConfig.FromData, ContractCatalogConfig.Default);

        public static BunkerAndCraftingConfig LoadBunkerAndCrafting(TextAsset configAsset) =>
            LoadConfig<BunkerAndCraftingConfigData, BunkerAndCraftingConfig>(
                configAsset, "bunker_and_crafting.json", BunkerAndCraftingConfig.FromData, BunkerAndCraftingConfig.Default);

        public static CrewAndSkillsConfig LoadCrewAndSkills(TextAsset configAsset) =>
            LoadConfig<CrewAndSkillsConfigData, CrewAndSkillsConfig>(
                configAsset, "crew_and_skills.json", CrewAndSkillsConfig.FromData, CrewAndSkillsConfig.Default);

        public static WeaponCatalogConfig LoadWeaponCatalog(TextAsset configAsset) =>
            LoadConfig<WeaponCatalogConfigData, WeaponCatalogConfig>(
                configAsset, "weapons.json", WeaponCatalogConfig.FromData, WeaponCatalogConfig.Default);

        public static CoopRaidConfig LoadCoopRaidConfig(TextAsset configAsset) =>
            LoadConfig<CoopRaidConfigData, CoopRaidConfig>(
                configAsset, "coop_raid.json", CoopRaidConfig.FromData, CoopRaidConfig.Default);

        public static ZombieAudioConfig LoadZombieAudio(TextAsset configAsset) =>
            LoadConfig<ZombieAudioConfigData, ZombieAudioConfig>(
                configAsset, "zombie_audio.json", ZombieAudioConfig.FromData, ZombieAudioConfig.Default);

        private static TConfig LoadConfig<TData, TConfig>(
            TextAsset configAsset,
            string fileName,
            Func<TData, TConfig> fromData,
            Func<TConfig> fallback)
            where TData : class
        {
            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return fallback();
            }

            try
            {
                TData data = JsonUtility.FromJson<TData>(configAsset.text);
                return data != null ? fromData(data) : fallback();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse {fileName}; using defaults. {ex.Message}");
                return fallback();
            }
        }
    }
}
