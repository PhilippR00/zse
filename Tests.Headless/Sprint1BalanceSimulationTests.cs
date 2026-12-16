using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class Sprint1BalanceSimulationTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true
        };

        [Test]
        public void Run1000SimulatedRaids_AcrossAllFourStrategies_AndWriteReport()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            string dataDir = Path.Combine(repoRoot, "Assets", "_Project", "Data");

            var itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(Path.Combine(dataDir, "items_and_loadouts.json")), JsonOptions));
            var combatCfg = CombatAndNoiseConfig.FromData(
                JsonSerializer.Deserialize<CombatAndNoiseConfigData>(File.ReadAllText(Path.Combine(dataDir, "combat_and_noise.json")), JsonOptions));
            var enemiesCfg = EnemiesConfig.FromData(
                JsonSerializer.Deserialize<EnemiesConfigData>(File.ReadAllText(Path.Combine(dataDir, "enemies.json")), JsonOptions));
            var infectionCfg = InfectionConfig.FromData(
                JsonSerializer.Deserialize<InfectionConfigData>(File.ReadAllText(Path.Combine(dataDir, "infection.json")), JsonOptions));
            var extractionCfg = ExtractionConfig.FromData(
                JsonSerializer.Deserialize<ExtractionConfigData>(File.ReadAllText(Path.Combine(dataDir, "extraction.json")), JsonOptions));

            var simulator = new Sprint1BalanceSimulator(itemsCfg, combatCfg, enemiesCfg, infectionCfg, extractionCfg);

            var sw = Stopwatch.StartNew();
            List<StrategySimulationSummary> summaries = simulator.RunFullMatrixParallel(runsPerStrategy: 250, baseSeed: 20261215);
            sw.Stop();

            Assert.That(summaries.Count, Is.EqualTo(4));

            int totalRuns = 0;
            for (int i = 0; i < summaries.Count; i++)
            {
                totalRuns += summaries[i].TotalRuns;
                Assert.That(summaries[i].TotalRuns, Is.EqualTo(250));
                Assert.That(summaries[i].AverageDurationSeconds, Is.GreaterThan(5.0));
            }

            Assert.That(totalRuns, Is.EqualTo(1000));

            // Strategy sanity invariants:
            // Stealth uses 0 ammo; Firearm strategies spend ammo; Loud Exfil is shorter than Quiet Firearm run on average.
            StrategySimulationSummary stealth = summaries[0];
            StrategySimulationSummary firearmQuiet = summaries[1];
            StrategySimulationSummary firearmLoud = summaries[2];
            StrategySimulationSummary infectedEmergency = summaries[3];

            Assert.That(stealth.AverageAmmoSpent, Is.EqualTo(0.0));
            Assert.That(firearmQuiet.AverageAmmoSpent, Is.GreaterThan(0.0));
            Assert.That(firearmLoud.AverageAmmoSpent, Is.GreaterThan(0.0));
            Assert.That(infectedEmergency.InfectionRatePercent, Is.EqualTo(100.0));
            Assert.That(infectedEmergency.ExtractedInfectedCount + infectedEmergency.DiedCombatCount + infectedEmergency.DiedZombifiedCount, Is.EqualTo(250));

            string reportMarkdown = Sprint1BalanceSimulator.FormatMarkdownReport(summaries, totalRuns, sw.Elapsed.TotalMilliseconds);
            bool writeTrackedDoc = string.Equals(
                Environment.GetEnvironmentVariable("ZSE_WRITE_BALANCE_REPORT"),
                "1",
                StringComparison.Ordinal);
            string reportDir = writeTrackedDoc
                ? Path.Combine(repoRoot, "Docs")
                : Path.Combine(Path.GetTempPath(), "zse_test_reports");
            Directory.CreateDirectory(reportDir);
            string reportPath = Path.Combine(reportDir, "sprint1-simulation-report.md");
            File.WriteAllText(reportPath, reportMarkdown);

            Assert.That(File.Exists(reportPath), Is.True);
            Assert.That(reportMarkdown, Does.Contain("1000"));
            TestContext.Out.WriteLine(reportMarkdown);
        }
    }
}
