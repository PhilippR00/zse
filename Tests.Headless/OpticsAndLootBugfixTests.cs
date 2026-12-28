using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    public sealed class OpticsAndLootBugfixTests
    {
        private static string FindRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                if (Directory.Exists(Path.Combine(dir, "Assets", "_Project", "Data")))
                {
                    return dir;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            Assert.Fail("Could not locate repo root containing Assets/_Project/Data.");
            return null;
        }

        [Test]
        public void ModRedDot_DisplayNameIsRotpunktvisier_InDefaultsAndJsonConfigs()
        {
            ItemsAndLoadoutsConfig defaultItems = ItemsAndLoadoutsConfig.Default();
            Assert.That(defaultItems.TryGetItem("mod_red_dot", out ItemDefinition defaultRedDot), Is.True);
            Assert.That(defaultRedDot.DisplayName, Is.EqualTo("Rotpunktvisier"));
            Assert.That(defaultRedDot.DisplayName, Does.Not.Contain("Rotpunkt-Optik"));

            WeaponCatalogConfig defaultWeapons = WeaponCatalogConfig.Default();
            Assert.That(defaultWeapons.TryGetAttachmentByItemId("mod_red_dot", out WeaponAttachmentDefinition defaultAtt), Is.True);
            Assert.That(defaultAtt.DisplayName, Is.EqualTo("Rotpunktvisier"));
            Assert.That(defaultAtt.Flag, Is.EqualTo(WeaponAttachmentFlags.Optic));

            string repoRoot = FindRepoRoot();
            string itemsJsonPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "items_and_loadouts.json");
            string weaponsJsonPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "weapons.json");
            string itemsJson = File.ReadAllText(itemsJsonPath);
            string weaponsJson = File.ReadAllText(weaponsJsonPath);

            Assert.That(itemsJson, Does.Contain("\"Rotpunktvisier\""));
            Assert.That(itemsJson, Does.Not.Contain("Rotpunkt-Optik"));
            Assert.That(weaponsJson, Does.Contain("\"Rotpunktvisier\""));
            Assert.That(weaponsJson, Does.Not.Contain("Rotpunkt-Optik"));
        }

        [Test]
        public void ReticleMaterialsAndShader_UseSmallRedDotAndThinRedScopeCrosshairs()
        {
            string repoRoot = FindRepoRoot();
            string shaderPath = Path.Combine(repoRoot, "Assets", "_Project", "Shaders", "ZSE_ReflexReticle.shader");
            string redDotMatPath = Path.Combine(repoRoot, "Assets", "_Project", "Art", "Materials", "Weapons", "Mat_WP_ReflexReticle.mat");
            string scope3xMatPath = Path.Combine(repoRoot, "Assets", "_Project", "Art", "Materials", "Weapons", "Mat_WP_Scope3xReticle.mat");
            string scope6xMatPath = Path.Combine(repoRoot, "Assets", "_Project", "Art", "Materials", "Weapons", "Mat_WP_Scope6xReticle.mat");

            string shaderSrc = File.ReadAllText(shaderPath);
            Assert.That(shaderSrc, Does.Not.Contain("max(_DotRadius, 0.014h)"));
            Assert.That(shaderSrc, Does.Contain("half innerH"));
            Assert.That(shaderSrc, Does.Contain("half innerV"));

            string redDotMat = File.ReadAllText(redDotMatPath);
            Assert.That(redDotMat, Does.Contain("_DotRadius: 0.018"));
            Assert.That(redDotMat, Does.Contain("_RingIntensity: 0"));
            Assert.That(redDotMat, Does.Contain("_ReticleColor: {r: 2.4, g: 0.08, b: 0.06, a: 1}"));

            string scope3xMat = File.ReadAllText(scope3xMatPath);
            Assert.That(scope3xMat, Does.Contain("_DotRadius: 0.009"));
            Assert.That(scope3xMat, Does.Contain("_ReticleStyle: 1"));
            Assert.That(scope3xMat, Does.Contain("_RingIntensity: 0"));
            Assert.That(scope3xMat, Does.Contain("_ReticleColor: {r: 2.1, g: 0.07, b: 0.06, a: 1}"));

            string scope6xMat = File.ReadAllText(scope6xMatPath);
            Assert.That(scope6xMat, Does.Contain("_DotRadius: 0.007"));
            Assert.That(scope6xMat, Does.Contain("_ReticleStyle: 2"));
            Assert.That(scope6xMat, Does.Contain("_RingIntensity: 0"));
            Assert.That(scope6xMat, Does.Contain("_ReticleColor: {r: 2, g: 0.06, b: 0.05, a: 1}"));
        }
    }
}
