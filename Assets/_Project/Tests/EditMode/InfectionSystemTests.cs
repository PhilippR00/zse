using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class InfectionSystemTests
    {
        [Test]
        public void Bite_StartsTimer_ProgressesToCritical_AndCuresImmediatelyWithRaidAntidote()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);

            var infCfg = InfectionConfig.Default();
            var infection = new InfectionState(infCfg);

            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.Clean));
            Assert.That(infection.ApplyBiteWithRoll(0.35f, roll01: 0.80), Is.False);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.Clean));

            // Infectious bite triggers timer
            Assert.That(infection.ApplyBiteWithRoll(0.35f, roll01: 0.10), Is.True);
            Assert.That(infection.IsInfected, Is.True);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.InfectedWarning));
            Assert.That(infection.RemainingSeconds, Is.EqualTo(infCfg.InfectionTimerSeconds).Within(0.01));

            // Advance into critical warning stage
            Assert.That(infection.Tick(infCfg.InfectionTimerSeconds - 20.0), Is.False);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.InfectedCritical));

            // Use antidote from Secure Container -> immediate cure
            Assert.That(session.CurrentRaid.GetTotalCount("med_antidote"), Is.EqualTo(1));
            Assert.That(infection.TryUseAntidote(session), Is.True);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.Clean));
            Assert.That(infection.IsInfected, Is.False);
            Assert.That(infection.RemainingSeconds, Is.EqualTo(0.0));
            Assert.That(session.CurrentRaid.GetTotalCount("med_antidote"), Is.EqualTo(0));
            Assert.That(infection.AntidotesUsed, Is.EqualTo(1));
        }

        [Test]
        public void TimerExpiry_TriggersZombification_AndHardcoreDeathRuleApplies()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);

            var infCfg = InfectionConfig.Default();
            var infection = new InfectionState(infCfg);
            Assert.That(infection.ForceInfect(), Is.True);

            // Second infectious bite reduces remaining timer
            double beforeSecondBite = infection.RemainingSeconds;
            Assert.That(infection.ApplyBiteWithRoll(1.0f, 0.0), Is.True);
            Assert.That(infection.RemainingSeconds, Is.LessThan(beforeSecondBite));

            // Timer hits 0 -> zombification returns true exactly once
            bool zombified = infection.Tick(infection.RemainingSeconds + 1.0);
            Assert.That(zombified, Is.True);
            Assert.That(infection.IsZombified, Is.True);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.Zombified));
            Assert.That(infection.Tick(10.0), Is.False);

            // Hardcore death rule: gear & loot lost, stash & XP preserved
            Assert.That(session.CompleteDeath(RaidOutcome.DiedZombified, raidDurationSeconds: 115.0, kills: 1), Is.True);
            Assert.That(session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.DiedZombified));
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.Xp, Is.GreaterThan(0));
        }

        [Test]
        public void InfectedExtraction_RequiresHubTreatmentBeforeNextRaid()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var infCfg = InfectionConfig.Default();
            var infection = new InfectionState(infCfg);

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(infection.ForceInfect(), Is.True);
            Assert.That(infection.TryUseAntidote(session), Is.False, "No antidote carried, cure should fail.");

            // Extract while infected
            Assert.That(session.CompleteExtraction(isInfected: infection.IsInfected, raidDurationSeconds: 60.0, kills: 2), Is.True);
            Assert.That(session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.ExtractedInfected));
            Assert.That(session.LastSummary.ExtractedInfected, Is.True);
            Assert.That(session.Profile.IsInfectedInHub, Is.True);

            Assert.That(session.ReturnToHub(), Is.True);
            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.False);

            int creditsBefore = session.Profile.Credits;
            Assert.That(session.TryPayHubTreatment(infCfg.HubTreatmentCostCredits), Is.True);
            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBefore - infCfg.HubTreatmentCostCredits));
            Assert.That(session.Profile.IsInfectedInHub, Is.False);
            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
        }

        [Test]
        public void DeterministicSeed_ProducesReproducibleBiteOutcomes()
        {
            var cfg = InfectionConfig.Default();
            var a = new InfectionState(cfg, seedOverride: 12345);
            var b = new InfectionState(cfg, seedOverride: 12345);

            for (int i = 0; i < 20; i++)
            {
                a.ResetForRaid();
                b.ResetForRaid();
                Assert.That(a.ApplyBiteDeterministic(0.35f), Is.EqualTo(b.ApplyBiteDeterministic(0.35f)));
            }
        }
    }
}
