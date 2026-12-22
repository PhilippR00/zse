using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class SectorLoadingKeyArtTests
    {
        private static readonly string[] ExpectedSectorIds =
        {
            "sector_01_lindenstrasse",
            "sector_02_altstadt",
            "sector_03_klaerwerk",
            "sector_04_klinik",
            "sector_05_bahnhof",
            "sector_06_chemiepark"
        };

        private static readonly string[] ExpectedKeyArtResources =
        {
            "UI/T_UI_LoadingKeyArt",
            "UI/T_UI_LoadingKeyArt_Sector02",
            "UI/T_UI_LoadingKeyArt_Sector03",
            "UI/T_UI_LoadingKeyArt_Sector04",
            "UI/T_UI_LoadingKeyArt_Sector05",
            "UI/T_UI_LoadingKeyArt_Sector06"
        };

        [Test]
        public void DefaultCatalog_HasSixDistinctLoadingKeyArtResources()
        {
            SectorCatalogConfig catalog = SectorCatalogConfig.Default();
            AssertSixDistinctLoadingKeyArtResources(catalog);
        }

        [Test]
        public void SectorsJson_ParsesSixDistinctLoadingKeyArtResources()
        {
            string sectorsJsonPath = SectorLoadingKeyArtTestPaths.TryLocateSectorsJsonPath();
            Assert.That(sectorsJsonPath, Is.Not.Null, "Could not locate Assets/_Project/Data/sectors.json.");

            string json = File.ReadAllText(sectorsJsonPath);
            bool ok = SectorCatalogConfig.TryFromJson(json, out SectorCatalogConfig catalog, out string error);
            Assert.That(ok, Is.True, $"sectors.json parse failed: {error}");
            Assert.That(catalog, Is.Not.Null);

            AssertSixDistinctLoadingKeyArtResources(catalog);

            SectorCatalogConfig defaults = SectorCatalogConfig.Default();
            for (int i = 0; i < defaults.Sectors.Count; i++)
            {
                SectorDefinition expected = defaults.Sectors[i];
                SectorDefinition actual = catalog.FindById(expected.SectorId);
                Assert.That(actual, Is.Not.Null, $"Missing sector '{expected.SectorId}' in sectors.json.");
                Assert.That(actual.LoadingKeyArtResource, Is.EqualTo(expected.LoadingKeyArtResource));
            }
        }

        [Test]
        public void TryParseJson_LegacySectorWithoutLoadingKeyArtResource_FallsBackToDefault()
        {
            const string legacyJson =
                "{\"sectors\":[{\"sectorId\":\"sector_legacy\",\"displayName\":\"Legacy\",\"sceneName\":\"MapLegacy\",\"travelMode\":\"Foot\",\"isPlayableInBuild\":true}]}";

            bool ok = SectorCatalogConfig.TryFromJson(legacyJson, out SectorCatalogConfig catalog, out string error);
            Assert.That(ok, Is.True, error);
            Assert.That(catalog, Is.Not.Null);

            SectorDefinition sector = catalog.FindById("sector_legacy");
            Assert.That(sector, Is.Not.Null);
            Assert.That(sector.LoadingKeyArtResource, Is.EqualTo(SectorCatalogConfig.DefaultLoadingKeyArtResource));
        }

        [Test]
        public void TryParseJson_EmptyOrNonStringLoadingKeyArtResource_FailsValidation()
        {
            string[] badJsons =
            {
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":\"\"}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":\"   \"}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":null}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":42}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":true}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"loadingKeyArtResource\":[\"UI/T_UI_LoadingKeyArt\"]}]}"
            };

            for (int i = 0; i < badJsons.Length; i++)
            {
                bool ok = SectorCatalogConfig.TryFromJson(badJsons[i], out _, out string error);
                Assert.That(ok, Is.False, $"Expected validation failure for payload index {i}.");
                Assert.That(error, Is.Not.Empty, $"Expected error message for payload index {i}.");
            }
        }

        private static void AssertSixDistinctLoadingKeyArtResources(SectorCatalogConfig catalog)
        {
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6));

            var uniqueResources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ExpectedSectorIds.Length; i++)
            {
                SectorDefinition sector = catalog.FindById(ExpectedSectorIds[i]);
                Assert.That(sector, Is.Not.Null, $"Missing sector '{ExpectedSectorIds[i]}'.");
                Assert.That(sector.LoadingKeyArtResource, Is.EqualTo(ExpectedKeyArtResources[i]));
                Assert.That(uniqueResources.Add(sector.LoadingKeyArtResource), Is.True,
                    $"Duplicate loadingKeyArtResource '{sector.LoadingKeyArtResource}'.");
            }

            Assert.That(uniqueResources.Count, Is.EqualTo(6));
        }
    }

    internal static class SectorLoadingKeyArtTestPaths
    {
        public static string TryLocateRepoRoot()
        {
            string[] roots =
            {
                TestContext.CurrentContext.TestDirectory,
                Directory.GetCurrentDirectory()
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string current = roots[r];
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(current); depth++)
                {
                    string candidate = Path.Combine(current, "Assets", "_Project", "Data", "sectors.json");
                    if (File.Exists(candidate))
                    {
                        return current;
                    }

                    DirectoryInfo parent = Directory.GetParent(current);
                    current = parent != null ? parent.FullName : null;
                }
            }

            return null;
        }

        public static string TryLocateSectorsJsonPath()
        {
            string repoRoot = TryLocateRepoRoot();
            return repoRoot != null
                ? Path.Combine(repoRoot, "Assets", "_Project", "Data", "sectors.json")
                : null;
        }
    }

#if UNITY_EDITOR
    [TestFixture]
    public sealed class SectorLoadingKeyArtAuditTests
    {
        [Test]
        public void SectorsJson_AllSixKeyArtAssetsExist_LoadDistinct_AndAreWidescreen()
        {
            string repoRoot = SectorLoadingKeyArtTestPaths.TryLocateRepoRoot();
            Assert.That(repoRoot, Is.Not.Null, "Could not locate repository root containing Assets/_Project/Data/sectors.json.");

            string sectorsJsonPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "sectors.json");
            Assert.That(File.Exists(sectorsJsonPath), Is.True, $"Missing {sectorsJsonPath}.");

            bool ok = SectorCatalogConfig.TryFromJson(File.ReadAllText(sectorsJsonPath), out SectorCatalogConfig catalog, out string error);
            Assert.That(ok, Is.True, $"sectors.json parse failed: {error}");
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6));

            var seenResources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenTextures = new HashSet<UnityEngine.Texture2D>();

            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sector = catalog.Sectors[i];
                string resourcePath = sector.LoadingKeyArtResource;

                Assert.That(string.IsNullOrWhiteSpace(resourcePath), Is.False,
                    $"Sector '{sector.SectorId}' has an empty LoadingKeyArtResource.");
                Assert.That(seenResources.Add(resourcePath), Is.True,
                    $"Duplicate LoadingKeyArtResource '{resourcePath}' on sector '{sector.SectorId}'.");

                string jpgPath = Path.Combine(repoRoot, "Assets", "_Project", "Resources", resourcePath.Replace('/', Path.DirectorySeparatorChar) + ".jpg");
                Assert.That(File.Exists(jpgPath), Is.True,
                    $"Missing key art JPG '{jpgPath}' for sector '{sector.SectorId}'.");

                UnityEngine.Texture2D texture = UnityEngine.Resources.Load<UnityEngine.Texture2D>(resourcePath);
                Assert.That(texture, Is.Not.Null,
                    $"Resources.Load<Texture2D>(\"{resourcePath}\") returned null for sector '{sector.SectorId}'.");
                Assert.That(seenTextures.Add(texture), Is.True,
                    $"Sector '{sector.SectorId}' resolved to a duplicate Texture2D instance ('{texture.name}').");
                Assert.That(texture.width, Is.GreaterThan(texture.height),
                    $"Key art '{resourcePath}' must be widescreen (actual {texture.width}x{texture.height}).");
                Assert.That(texture.width, Is.GreaterThanOrEqualTo(1280),
                    $"Key art '{resourcePath}' width must be >= 1280 (actual {texture.width}x{texture.height}).");
            }

            Assert.That(seenResources.Count, Is.EqualTo(6));
            Assert.That(seenTextures.Count, Is.EqualTo(6));
        }
    }
#endif
}
