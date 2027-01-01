using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;

namespace ZSE.Tests.Headless
{
    /// <summary>
    /// Regression test for Issue #263: verifies weapon_visuals.json parity and that
    /// melee_sledgehammer is mounted high enough on Anchor_Back_Crowbar to compensate
    /// for its centered shaft pivot (-0.440..+0.480m vs WP_FireAxe -0.164..+0.696m).
    /// </summary>
    [TestFixture]
    public sealed class SledgehammerBackpackMountTests
    {
        private sealed class WeaponEntryDto
        {
            public string weaponId { get; set; }
            public List<float> worldBackpackPos { get; set; }
            public List<float> worldBackpackEuler { get; set; }
        }

        private sealed class WeaponVisualsRootDto
        {
            public List<WeaponEntryDto> weapons { get; set; }
        }

        private static string FindRepoRoot()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string candidate = Path.Combine(dir, "Assets", "_Project", "Data", "weapon_visuals.json");
                if (File.Exists(candidate))
                {
                    return dir;
                }

                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent != null ? parent.FullName : null;
            }

            Assert.Fail($"Could not locate repo root above '{TestContext.CurrentContext.TestDirectory}'.");
            return string.Empty;
        }

        [Test]
        public void WeaponVisualsMirror_IsByteIdentical_AndSledgehammerBackpackMountIsRaised_Issue263()
        {
            string repoRoot = FindRepoRoot();
            string dataPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "weapon_visuals.json");
            string resPath = Path.Combine(repoRoot, "Assets", "_Project", "Resources", "Weapons", "weapon_visuals.json");

            Assert.That(File.Exists(dataPath), Is.True, $"Missing {dataPath}");
            Assert.That(File.Exists(resPath), Is.True, $"Missing {resPath}");

            byte[] dataBytes = File.ReadAllBytes(dataPath);
            byte[] resBytes = File.ReadAllBytes(resPath);
            Assert.That(resBytes, Is.EqualTo(dataBytes),
                "Assets/_Project/Resources/Weapons/weapon_visuals.json must be byte-identical to Assets/_Project/Data/weapon_visuals.json.");

            WeaponVisualsRootDto root = JsonSerializer.Deserialize<WeaponVisualsRootDto>(dataBytes);
            Assert.That(root, Is.Not.Null);
            Assert.That(root.weapons, Is.Not.Null);

            WeaponEntryDto sledge = null;
            WeaponEntryDto fireAxe = null;
            WeaponEntryDto baseballBat = null;
            for (int i = 0; i < root.weapons.Count; i++)
            {
                WeaponEntryDto entry = root.weapons[i];
                if (string.Equals(entry.weaponId, "melee_sledgehammer", StringComparison.Ordinal)) sledge = entry;
                else if (string.Equals(entry.weaponId, "melee_fire_axe", StringComparison.Ordinal)) fireAxe = entry;
                else if (string.Equals(entry.weaponId, "melee_baseball_bat", StringComparison.Ordinal)) baseballBat = entry;
            }

            Assert.That(sledge, Is.Not.Null, "Missing melee_sledgehammer in weapon_visuals.json.");
            Assert.That(fireAxe, Is.Not.Null, "Missing melee_fire_axe in weapon_visuals.json.");
            Assert.That(baseballBat, Is.Not.Null, "Missing melee_baseball_bat in weapon_visuals.json.");
            Assert.That(sledge.worldBackpackPos, Is.Not.Null.And.Count.EqualTo(3));
            Assert.That(sledge.worldBackpackEuler, Is.Not.Null.And.Count.EqualTo(3));
            Assert.That(fireAxe.worldBackpackPos, Is.Not.Null.And.Count.EqualTo(3));
            Assert.That(baseballBat.worldBackpackPos, Is.Not.Null.And.Count.EqualTo(3));

            Assert.That(sledge.worldBackpackPos[0], Is.EqualTo(0.006f).Within(0.0001f));
            Assert.That(sledge.worldBackpackPos[1], Is.EqualTo(0.06f).Within(0.0001f));
            Assert.That(sledge.worldBackpackPos[2], Is.EqualTo(-0.01f).Within(0.0001f));
            Assert.That(sledge.worldBackpackEuler[0], Is.EqualTo(0f).Within(0.01f));
            Assert.That(sledge.worldBackpackEuler[1], Is.EqualTo(180f).Within(0.01f));
            Assert.That(sledge.worldBackpackEuler[2], Is.EqualTo(0f).Within(0.01f));

            // Exact Char_Survivor_Hub.fbx Anchor_Back_Crowbar rest height & 5 deg rake:
            const float anchorWorldY = 1.235f;
            const float cosRake = 0.9961947f;
            float bpY = sledge.worldBackpackPos[1];
            float sledgeBottomY = anchorWorldY + (-0.440f + bpY) * cosRake;
            float sledgeHeadBottomY = anchorWorldY + (0.380f + bpY) * cosRake;
            float sledgeTopY = anchorWorldY + (0.480f + bpY) * cosRake;
            float sledgeMidY = 0.5f * (sledgeBottomY + sledgeTopY);

            float axeMidY = anchorWorldY + (0.5f * (-0.164f + 0.696f) + fireAxe.worldBackpackPos[1]) * cosRake;
            float batMidY = anchorWorldY + (0.5f * (-0.175f + 0.665f) + baseballBat.worldBackpackPos[1]) * cosRake;

            // Hammer head must clear pack top (1.573m) and butt must stay near hip/jacket hem (~0.85-0.92m, well above knee 0.523m).
            Assert.That(sledgeHeadBottomY, Is.GreaterThan(1.60f),
                $"Sledgehammer head bottom ({sledgeHeadBottomY:F3}m) must sit cleanly above backpack top (1.573m).");
            Assert.That(sledgeTopY, Is.LessThan(1.817f),
                $"Sledgehammer top ({sledgeTopY:F3}m) should stay below beanie top (1.817m).");
            Assert.That(sledgeBottomY, Is.GreaterThan(0.82f),
                $"Sledgehammer butt ({sledgeBottomY:F3}m) must end near hip/jacket hem instead of hanging toward the knee.");
            Assert.That(Math.Abs(sledgeMidY - axeMidY), Is.LessThan(0.03f),
                $"Sledgehammer midpoint ({sledgeMidY:F3}m) should align with fire axe ({axeMidY:F3}m).");
            Assert.That(Math.Abs(sledgeMidY - batMidY), Is.LessThan(0.03f),
                $"Sledgehammer midpoint ({sledgeMidY:F3}m) should align with baseball bat ({batMidY:F3}m).");
        }
    }
}
