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
    /// EditMode audit for Issue #50: verifies every item in items_and_loadouts.json
    /// resolves to a unique dedicated icon in Resources/UI/Icons/ (mirrored with Art/UI/),
    /// that dedicated Resources icons take precedence over serialized fallbacks, and that
    /// Hub/Raid UI icon switches contain no cross-item placeholder mappings.
    /// </summary>
    [TestFixture]
    public sealed class ItemIconCoverageAuditTests
    {
        private const string ItemsJsonPath = "Assets/_Project/Data/items_and_loadouts.json";
        private const string ArtUiRoot = "Assets/_Project/Art/UI";
        private const string ResourcesUiIconsRoot = "Assets/_Project/Resources/UI/Icons";
        private const string HubWidgetsPath = "Assets/_Project/Scripts/Game.Runtime/HubBunkerUiController.Widgets.cs";
        private const string RaidOverlayPath = "Assets/_Project/Scripts/Game.Runtime/RaidInventoryOverlayController.cs";

        private static Type GetItemIconLookupType()
        {
            Type lookupType = Type.GetType("ZSE.Game.Runtime.ItemIconLookup, ZSE.Game.Runtime");
            Assert.That(lookupType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ItemIconLookup.");
            return lookupType;
        }

        private static MethodInfo GetResourceNameMethod(Type lookupType)
        {
            MethodInfo method = lookupType.GetMethod(
                "GetIconResourceName",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(string), typeof(ItemCategory) },
                null);
            Assert.That(method, Is.Not.Null, "Could not locate ItemIconLookup.GetIconResourceName(string, ItemCategory).");
            return method;
        }

        private static MethodInfo GetResolveMethod(Type lookupType)
        {
            MethodInfo method = lookupType.GetMethod(
                "Resolve",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(string), typeof(ItemCategory), typeof(Texture2D) },
                null);
            Assert.That(method, Is.Not.Null, "Could not locate ItemIconLookup.Resolve(string, ItemCategory, Texture2D).");
            return method;
        }

        private static ItemsAndLoadoutsConfig LoadItemsConfig()
        {
            Assert.That(File.Exists(ItemsJsonPath), Is.True, $"Missing {ItemsJsonPath}");
            ItemsAndLoadoutsConfigData raw = JsonUtility.FromJson<ItemsAndLoadoutsConfigData>(File.ReadAllText(ItemsJsonPath));
            Assert.That(raw, Is.Not.Null, $"Failed to parse {ItemsJsonPath}");
            return ItemsAndLoadoutsConfig.FromData(raw);
        }

        [Test]
        public void AllCatalogItems_HaveUniqueIconResourceNames_AndDedicatedResourcesTextures()
        {
            ItemsAndLoadoutsConfig config = LoadItemsConfig();
            Assert.That(config.ItemsById.Count, Is.EqualTo(42),
                "Expected 42 catalog items in items_and_loadouts.json (update count if new items were intentionally added).");

            Type lookupType = GetItemIconLookupType();
            MethodInfo getResourceName = GetResourceNameMethod(lookupType);
            MethodInfo resolve = GetResolveMethod(lookupType);
            object lookupInstance = Activator.CreateInstance(lookupType);

            var resourceToItem = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var textureToItem = new Dictionary<Texture2D, string>();

            foreach (ItemDefinition item in config.ItemsById.Values)
            {
                string resourceName = (string)getResourceName.Invoke(null, new object[] { item.Id, item.Category });
                Assert.That(string.IsNullOrWhiteSpace(resourceName), Is.False,
                    $"Item '{item.Id}' ({item.Category}) resolved to an empty icon resource name.");

                if (resourceToItem.TryGetValue(resourceName, out string existingItemId))
                {
                    Assert.Fail(
                        $"Duplicate icon resource '{resourceName}' shared by '{existingItemId}' and '{item.Id}'.");
                }
                resourceToItem[resourceName] = item.Id;

                string resFile = $"{ResourcesUiIconsRoot}/{resourceName}.png";
                Assert.That(File.Exists(resFile), Is.True,
                    $"Missing Resources icon PNG '{resFile}' for item '{item.Id}'.");

                string artFile = $"{ArtUiRoot}/{resourceName}.png";
                if (File.Exists(artFile))
                {
                    Assert.That(File.ReadAllBytes(resFile), Is.EqualTo(File.ReadAllBytes(artFile)),
                        $"Resources icon '{resFile}' must be byte-identical to '{artFile}'.");
                }

                Texture2D resourceTex = Resources.Load<Texture2D>("UI/Icons/" + resourceName);
                Assert.That(resourceTex, Is.Not.Null,
                    $"Resources.Load<Texture2D>(\"UI/Icons/{resourceName}\") returned null for item '{item.Id}'.");

                Texture2D resolvedTex = (Texture2D)resolve.Invoke(lookupInstance, new object[] { item.Id, item.Category, null });
                Assert.That(resolvedTex, Is.SameAs(resourceTex),
                    $"ItemIconLookup.Resolve('{item.Id}') did not return its dedicated Resources texture '{resourceName}'.");

                if (textureToItem.TryGetValue(resolvedTex, out string existingTexOwner))
                {
                    Assert.Fail(
                        $"Item '{item.Id}' resolved to the same Texture2D instance ('{resolvedTex.name}') as '{existingTexOwner}'.");
                }
                textureToItem[resolvedTex] = item.Id;
            }
        }

        [Test]
        public void NewWeaponsModsAmmoAndElectronics_ResolveToDistinctDedicatedIcons_EvenWhenFallbackPassed()
        {
            ItemsAndLoadoutsConfig config = LoadItemsConfig();
            Type lookupType = GetItemIconLookupType();
            MethodInfo getResourceName = GetResourceNameMethod(lookupType);
            MethodInfo resolve = GetResolveMethod(lookupType);
            object lookupInstance = Activator.CreateInstance(lookupType);

            string[] targetItemIds =
            {
                "gun_dmr_sks",
                "gun_sniper_308",
                "melee_police_baton",
                "melee_machete",
                "melee_pipe_wrench",
                "melee_baseball_bat",
                "melee_sledgehammer",
                "mod_muzzle_brake",
                "mod_scope_3x",
                "mod_scope_6x",
                "mod_quick_mag",
                "mod_laser_sight",
                "mod_vertical_grip",
                "mod_bipod",
                "mod_tactical_stock",
                "ammo_762",
                "ammo_308",
                "loot_electronics",
                "loot_fuel_canister",
                "key_raider_outpost"
            };

            var dummyFallback = new Texture2D(2, 2);
            dummyFallback.name = "Issue50_DummyPlaceholderFallback";
            try
            {
                var seenTextures = new HashSet<Texture2D>();
                for (int i = 0; i < targetItemIds.Length; i++)
                {
                    string itemId = targetItemIds[i];
                    Assert.That(config.TryGetItem(itemId, out ItemDefinition def), Is.True,
                        $"Missing item '{itemId}' in items_and_loadouts.json.");

                    string resourceName = (string)getResourceName.Invoke(null, new object[] { def.Id, def.Category });
                    Texture2D expected = Resources.Load<Texture2D>("UI/Icons/" + resourceName);
                    Assert.That(expected, Is.Not.Null, $"Missing Resources texture 'UI/Icons/{resourceName}' for '{itemId}'.");

                    Texture2D resolved = (Texture2D)resolve.Invoke(lookupInstance, new object[] { def.Id, def.Category, dummyFallback });
                    Assert.That(resolved, Is.Not.Null, $"ItemIconLookup.Resolve returned null for '{itemId}'.");
                    Assert.That(resolved, Is.Not.SameAs(dummyFallback),
                        $"Serialized fallback wrongly masked Resources icon '{resourceName}' for '{itemId}'.");
                    Assert.That(resolved, Is.SameAs(expected),
                        $"Resolved texture for '{itemId}' did not match 'UI/Icons/{resourceName}'.");
                    Assert.That(seenTextures.Add(resolved), Is.True,
                        $"Duplicate Texture2D '{resolved.name}' returned for new item '{itemId}'.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dummyFallback);
            }
        }

        [Test]
        public void UiControllers_ContainNoCrossItemIconPlaceholderMappings()
        {
            AssertNoDuplicateSerializedIconTargets(HubWidgetsPath, "ResolveItemIcon");
            AssertNoDuplicateSerializedIconTargets(RaidOverlayPath, "ResolveIcon");
        }

        private static void AssertNoDuplicateSerializedIconTargets(string relativePath, string methodName)
        {
            Assert.That(File.Exists(relativePath), Is.True, $"Missing {relativePath}");
            string source = File.ReadAllText(relativePath);
            int methodIndex = source.IndexOf("private Texture2D " + methodName + "(", StringComparison.Ordinal);
            Assert.That(methodIndex, Is.GreaterThanOrEqualTo(0),
                $"Could not find 'private Texture2D {methodName}(' in {relativePath}.");

            int switchEnd = source.IndexOf("};", methodIndex, StringComparison.Ordinal);
            Assert.That(switchEnd, Is.GreaterThan(methodIndex),
                $"Could not locate end of serialized icon switch in {relativePath}.");

            string switchBlock = source.Substring(methodIndex, switchEnd - methodIndex);
            var targetToItem = new Dictionary<string, string>(StringComparer.Ordinal);
            var armRegex = new Regex("\"([^\"]+)\"\\s*=>\\s*([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant);

            foreach (Match match in armRegex.Matches(switchBlock))
            {
                string itemId = match.Groups[1].Value;
                string targetField = match.Groups[2].Value;
                if (string.Equals(targetField, "null", StringComparison.Ordinal))
                {
                    continue;
                }

                if (targetToItem.TryGetValue(targetField, out string existingItem))
                {
                    Assert.Fail(
                        $"{relativePath} maps both '{existingItem}' and '{itemId}' to serialized icon field '{targetField}'.");
                }

                targetToItem[targetField] = itemId;
            }
        }
    }
}
#endif
