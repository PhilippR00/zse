using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class BootstrapConfigFileTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true
        };

        [Test]
        public void ProjectBootstrapConfigJson_DeserializesAndValidates()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            string configPath = Path.Combine(repoRoot, "Assets", "_Project", "Data", "bootstrap_config.json");

            Assert.That(File.Exists(configPath), Is.True, $"Missing config file at {configPath}");

            string json = File.ReadAllText(configPath);
            var data = JsonSerializer.Deserialize<BootstrapConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = BootstrapSessionConfig.FromData(data);
            Assert.That(config.SessionId, Is.EqualTo("ZSE-SPRINT0-BOOTSTRAP"));
            Assert.That(config.ZoneName, Is.EqualTo("Map01_Lindenstrasse"));
            Assert.That(config.TargetTickRateHz, Is.EqualTo(20));
            Assert.That(config.MaxPlayers, Is.EqualTo(4));
            Assert.That(config.AutoStartHost, Is.True);
        }
    }
}
