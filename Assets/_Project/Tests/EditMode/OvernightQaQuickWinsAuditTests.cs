#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode guardrail audits for Overnight-QA Quick-Wins:
    /// - R6-04: RTX 3070 8 GB VRAM configuration guardrails (QualitySettings, PC_RPAsset, PC_Renderer, DefaultVolumeProfile)
    /// - R4-13: Data/item_visuals.json &amp; Resources/Items/item_visuals.json completeness (including ammo_762 &amp; ammo_308)
    /// - R4-04: Live Assets/_Project/Data/traders.json anti-arbitrage invariant across Rep 1-5 &amp; Max Economy skills
    /// </summary>
    [TestFixture]
    public sealed class OvernightQaQuickWinsAuditTests
    {
        private const string QualitySettingsPath = "ProjectSettings/QualitySettings.asset";
        private const string PcRpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string DefaultVolumeProfilePath = "Assets/Settings/DefaultVolumeProfile.asset";
        private const string DataItemVisualsPath = "Assets/_Project/Data/item_visuals.json";
        private const string ResourcesItemVisualsPath = "Assets/_Project/Resources/Items/item_visuals.json";
        private const string ItemsJsonPath = "Assets/_Project/Data/items_and_loadouts.json";
        private const string TradersJsonPath = "Assets/_Project/Data/traders.json";

        [Test]
        public void R6_04_Rtx3070_8GbVramGuardrails_AreConfiguredInQualityAndUrpAssets()
        {
            // 1. QualitySettings.asset -> PC tier must enable Texture Streaming Mipmaps with 3072..4096 MB budget.
            Assert.That(File.Exists(QualitySettingsPath), Is.True, $"Missing {QualitySettingsPath}");
            string qualityYaml = File.ReadAllText(QualitySettingsPath);
            int pcIdx = qualityYaml.IndexOf("name: PC", StringComparison.Ordinal);
            Assert.That(pcIdx, Is.GreaterThan(0), "Could not locate PC quality level in QualitySettings.asset.");
            string pcBlock = qualityYaml.Substring(pcIdx);

            Assert.That(pcBlock, Does.Contain("streamingMipmapsActive: 1"),
                "R6-04: PC QualitySettings must enable streamingMipmapsActive: 1 for 8 GB VRAM safety.");
            Match budgetMatch = Regex.Match(pcBlock, @"streamingMipmapsMemoryBudget:\s*(\d+)");
            Assert.That(budgetMatch.Success, Is.True, "Missing streamingMipmapsMemoryBudget on PC quality level.");
            int budgetMb = int.Parse(budgetMatch.Groups[1].Value);
            Assert.That(budgetMb, Is.InRange(3072, 4096),
                $"R6-04: streamingMipmapsMemoryBudget ({budgetMb} MB) should stay within 3072..4096 MB for RTX 3070 8 GB.");

            // 2. PC_RPAsset.asset -> APV memory budget capped at Low (512 MB), never 1024+ MB.
            Assert.That(File.Exists(PcRpAssetPath), Is.True, $"Missing {PcRpAssetPath}");
            string rpYaml = File.ReadAllText(PcRpAssetPath);
            Match apvMatch = Regex.Match(rpYaml, @"m_ProbeVolumeMemoryBudget:\s*(\d+)");
            Assert.That(apvMatch.Success, Is.True, "Missing m_ProbeVolumeMemoryBudget in PC_RPAsset.asset.");
            int apvBudget = int.Parse(apvMatch.Groups[1].Value);
            Assert.That(apvBudget, Is.LessThanOrEqualTo(512),
                $"R6-04: m_ProbeVolumeMemoryBudget ({apvBudget}) must be <= 512 (ProbeVolumeTextureMemoryBudget.MemoryBudgetLow).");

            // 3. PC_Renderer.asset -> SSAO Downsample: 1 (Half-Res) & DecalRendererFeature decalLayers: 1 intact.
            Assert.That(File.Exists(PcRendererPath), Is.True, $"Missing {PcRendererPath}");
            string rendererYaml = File.ReadAllText(PcRendererPath);
            int ssaoIdx = rendererYaml.IndexOf("m_Name: ScreenSpaceAmbientOcclusion", StringComparison.Ordinal);
            Assert.That(ssaoIdx, Is.GreaterThan(0), "Missing ScreenSpaceAmbientOcclusion in PC_Renderer.asset.");
            string ssaoBlock = rendererYaml.Substring(ssaoIdx);
            Assert.That(ssaoBlock, Does.Contain("Downsample: 1"),
                "R6-04: ScreenSpaceAmbientOcclusion must use Downsample: 1 (Half-Res) on RTX 3070 8 GB.");
            Assert.That(rendererYaml, Does.Contain("decalLayers: 1"),
                "Issue #5 guardrail: DecalRendererFeature must keep decalLayers: 1.");

            // 4. DefaultVolumeProfile.asset -> SurfaceCacheGIVolumeOverride disabled (GEMINI.md §4).
            Assert.That(File.Exists(DefaultVolumeProfilePath), Is.True, $"Missing {DefaultVolumeProfilePath}");
            string volYaml = File.ReadAllText(DefaultVolumeProfilePath);
            int scgiIdx = volYaml.IndexOf("m_Name: SurfaceCacheGIVolumeOverride", StringComparison.Ordinal);
            Assert.That(scgiIdx, Is.GreaterThan(0), "Missing SurfaceCacheGIVolumeOverride in DefaultVolumeProfile.asset.");
            int scgiEnd = volYaml.IndexOf("--- !u!", scgiIdx, StringComparison.Ordinal);
            string scgiBlock = scgiEnd > scgiIdx ? volYaml.Substring(scgiIdx, scgiEnd - scgiIdx) : volYaml.Substring(scgiIdx);
            Assert.That(scgiBlock, Does.Contain("active: 0"),
                "R6-04 / GEMINI.md §4: SurfaceCacheGIVolumeOverride must be inactive (active: 0).");
            Assert.That(Regex.IsMatch(scgiBlock, @"enabled:\s*\r?\n\s*m_OverrideState:\s*\d+\s*\r?\n\s*m_Value:\s*0"), Is.True,
                "R6-04 / GEMINI.md §4: SurfaceCacheGIVolumeOverride.enabled.m_Value must be 0.");
        }

        [Test]
        public void R4_13_ItemVisualsJson_IncludesAmmo762AndAmmo308_MirrorsResources_AndCoversAllNonWeaponItems()
        {
            Assert.That(File.Exists(DataItemVisualsPath), Is.True, $"Missing {DataItemVisualsPath}");
            Assert.That(File.Exists(ResourcesItemVisualsPath), Is.True, $"Missing {ResourcesItemVisualsPath}");
            Assert.That(File.Exists(ItemsJsonPath), Is.True, $"Missing {ItemsJsonPath}");

            byte[] dataBytes = File.ReadAllBytes(DataItemVisualsPath);
            byte[] resBytes = File.ReadAllBytes(ResourcesItemVisualsPath);
            Assert.That(resBytes, Is.EqualTo(dataBytes),
                "Resources/Items/item_visuals.json must stay byte-identical to Data/item_visuals.json.");

            Type catalogType = Type.GetType("ZSE.Game.Runtime.ItemVisualCatalog, ZSE.Game.Runtime");
            Assert.That(catalogType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ItemVisualCatalog.");
            Type entryType = Type.GetType("ZSE.Game.Runtime.ItemVisualEntry, ZSE.Game.Runtime");
            Assert.That(entryType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ItemVisualEntry.");

            MethodInfo clearCache = catalogType.GetMethod("ClearCache", BindingFlags.Public | BindingFlags.Static);
            clearCache?.Invoke(null, null);

            MethodInfo tryFromJson = catalogType.GetMethod("TryFromJson", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
            MethodInfo defaultMethod = catalogType.GetMethod("Default", BindingFlags.Public | BindingFlags.Static);
            MethodInfo tryGetItem = catalogType.GetMethod("TryGetItem", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), entryType.MakeByRefType() }, null);
            PropertyInfo worldPathProp = entryType.GetProperty("WorldResourcePath", BindingFlags.Public | BindingFlags.Instance);
            Assert.That(tryFromJson, Is.Not.Null);
            Assert.That(defaultMethod, Is.Not.Null);
            Assert.That(tryGetItem, Is.Not.Null);
            Assert.That(worldPathProp, Is.Not.Null);

            object catalog = tryFromJson.Invoke(null, new object[] { File.ReadAllText(DataItemVisualsPath) });
            Assert.That(catalog, Is.Not.Null, "Failed to parse Data/item_visuals.json.");
            object defaults = defaultMethod.Invoke(null, null);
            Assert.That(defaults, Is.Not.Null);

            object[] a762Args = { "ammo_762", null };
            Assert.That((bool)tryGetItem.Invoke(catalog, a762Args), Is.True, "R4-13: ammo_762 must have an explicit entry in item_visuals.json.");
            object[] a308Args = { "ammo_308", null };
            Assert.That((bool)tryGetItem.Invoke(catalog, a308Args), Is.True, "R4-13: ammo_308 must have an explicit entry in item_visuals.json.");

            object[] a762DefArgs = { "ammo_762", null };
            Assert.That((bool)tryGetItem.Invoke(defaults, a762DefArgs), Is.True, "R4-13: ItemVisualCatalog.Default() must include ammo_762.");
            object[] a308DefArgs = { "ammo_308", null };
            Assert.That((bool)tryGetItem.Invoke(defaults, a308DefArgs), Is.True, "R4-13: ItemVisualCatalog.Default() must include ammo_308.");

            string ammo762Path = (string)worldPathProp.GetValue(a762Args[1]);
            string ammo308Path = (string)worldPathProp.GetValue(a308Args[1]);
            Assert.That(Resources.Load<GameObject>(ammo762Path), Is.Not.Null, $"R4-13: ammo_762 prefab '{ammo762Path}' failed to load.");
            Assert.That(Resources.Load<GameObject>(ammo308Path), Is.Not.Null, $"R4-13: ammo_308 prefab '{ammo308Path}' failed to load.");

            ItemsAndLoadoutsConfigData itemsRaw = JsonUtility.FromJson<ItemsAndLoadoutsConfigData>(File.ReadAllText(ItemsJsonPath));
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(itemsRaw);

            var missing = new List<string>();
            foreach (ItemDefinition item in itemsCfg.ItemsById.Values)
            {
                if (item.Category == ItemCategory.Firearm ||
                    item.Category == ItemCategory.MeleeWeapon ||
                    item.Category == ItemCategory.WeaponAttachment)
                {
                    continue;
                }

                object[] lookupArgs = { item.Id, null };
                if (!(bool)tryGetItem.Invoke(catalog, lookupArgs) || lookupArgs[1] == null)
                {
                    missing.Add($"{item.Id} (missing from item_visuals.json)");
                    continue;
                }

                string wp = (string)worldPathProp.GetValue(lookupArgs[1]);
                if (Resources.Load<GameObject>(wp) == null)
                {
                    missing.Add($"{item.Id} (Resources prefab '{wp}' missing)");
                }
            }

            Assert.That(missing, Is.Empty, "item_visuals.json coverage gaps:\n- " + string.Join("\n- ", missing));
        }

        [Test]
        public void R4_04_LiveTradersJson_HasZeroArbitrageAcrossAllOffersAndRepLevels()
        {
            Assert.That(File.Exists(TradersJsonPath), Is.True, $"Missing {TradersJsonPath}");
            Assert.That(File.Exists(ItemsJsonPath), Is.True, $"Missing {ItemsJsonPath}");

            TraderCatalogConfigData tradersRaw = JsonUtility.FromJson<TraderCatalogConfigData>(File.ReadAllText(TradersJsonPath));
            TraderCatalogConfig tradersCfg = TraderCatalogConfig.FromData(tradersRaw);
            ItemsAndLoadoutsConfigData itemsRaw = JsonUtility.FromJson<ItemsAndLoadoutsConfigData>(File.ReadAllText(ItemsJsonPath));
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(itemsRaw);

            CrewAndSkillsConfig crewSkills = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(100000);
            for (int i = 0; i < crewSkills.Skills.Count; i++)
            {
                SkillDefinition sk = crewSkills.Skills[i];
                if (sk.TraderBuyDiscountPerRank > 0f || sk.TraderSellPriceBonusPerRank > 0f || sk.TraderLootSellPriceBonusPerRank > 0f)
                {
                    profile.SetSkillRank(sk.SkillId, sk.MaxRank);
                }
            }
            CrewSystem.TryHireRole(profile, "crew_mechanic", crewSkills);
            PlayerProgressionModifiers maxMods = SkillTreeSystem.ComputeModifiers(profile, crewSkills);

            for (int ti = 0; ti < tradersCfg.Traders.Count; ti++)
            {
                TraderDefinition td = tradersCfg.Traders[ti];
                profile.SetTraderVolume(td.TraderId, td.RepLevel5VolumeCredits);
                for (int c = 0; c < td.RepLevel5RequiredContracts; c++)
                {
                    profile.AddTraderContractCompletion(td.TraderId, 25);
                }
            }

            for (int bi = 0; bi < tradersCfg.Traders.Count; bi++)
            {
                TraderDefinition buyTrader = tradersCfg.Traders[bi];
                for (int oi = 0; oi < buyTrader.Offers.Count; oi++)
                {
                    TraderOfferDefinition offer = buyTrader.Offers[oi];
                    int buy0 = TraderService.ComputeBuyOfferPriceCredits(offer, null);
                    int buyMax = TraderService.ComputeBuyOfferPriceCredits(offer, maxMods);
                    int cap0 = (int)Math.Floor(buy0 * TraderService.AntiArbitrageMaxSellToBuyRatio);
                    int capMax = (int)Math.Floor(buyMax * TraderService.AntiArbitrageMaxSellToBuyRatio);

                    for (int si = 0; si < tradersCfg.Traders.Count; si++)
                    {
                        string sellId = tradersCfg.Traders[si].TraderId;
                        Assert.That(
                            TraderService.ComputeSellTotalCredits(profile, sellId, offer.ItemId, offer.BundleQuantity, tradersCfg, itemsCfg, null),
                            Is.LessThanOrEqualTo(cap0),
                            $"0-skill arbitrage on {offer.OfferId} -> {sellId}");
                        Assert.That(
                            TraderService.ComputeSellTotalCredits(profile, sellId, offer.ItemId, offer.BundleQuantity, tradersCfg, itemsCfg, maxMods),
                            Is.LessThanOrEqualTo(capMax),
                            $"Max-skill arbitrage on {offer.OfferId} -> {sellId}");
                    }
                }
            }
        }
    }
}
#endif
