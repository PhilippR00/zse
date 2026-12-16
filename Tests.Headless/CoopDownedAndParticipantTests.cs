using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class CoopDownedAndParticipantTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        [Test]
        public void CoopRaidJson_MatchesDefaultConfigAndTryFromJsonParser()
        {
            string json = File.ReadAllText(GetDataPath("coop_raid.json"));
            var data = JsonSerializer.Deserialize<CoopRaidConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            CoopRaidConfig fromData = CoopRaidConfig.FromData(data);
            Assert.That(CoopRaidConfig.TryFromJson(json, out CoopRaidConfig fromSimpleJson, out string err), Is.True, err);
            CoopRaidConfig def = CoopRaidConfig.Default();

            Assert.That(fromData.MaxPlayers, Is.EqualTo(def.MaxPlayers));
            Assert.That(fromData.DefaultDirectIpPort, Is.EqualTo(def.DefaultDirectIpPort));
            Assert.That(fromData.SteamTransportEnabledByDefault, Is.EqualTo(def.SteamTransportEnabledByDefault));
            Assert.That(fromData.SteamAppId, Is.EqualTo(480U));
            Assert.That(fromData.SteamAppId, Is.EqualTo(def.SteamAppId));
            Assert.That(fromData.SteamJoinTimeoutSeconds, Is.EqualTo(20.0f).Within(0.001f));
            Assert.That(fromData.SteamJoinTimeoutSeconds, Is.EqualTo(def.SteamJoinTimeoutSeconds).Within(0.001f));
            Assert.That(fromData.PreferSteamWhenAvailable, Is.True);
            Assert.That(fromData.PreferSteamWhenAvailable, Is.EqualTo(def.PreferSteamWhenAvailable));
            Assert.That(fromData.BleedoutDurationSeconds, Is.EqualTo(def.BleedoutDurationSeconds).Within(0.001f));
            Assert.That(fromData.ReviveHoldDurationSeconds, Is.EqualTo(def.ReviveHoldDurationSeconds).Within(0.001f));
            Assert.That(fromData.ReviveRangeMeters, Is.EqualTo(def.ReviveRangeMeters).Within(0.001f));
            Assert.That(fromData.ReviveCancelDistanceMeters, Is.EqualTo(def.ReviveCancelDistanceMeters).Within(0.001f));
            Assert.That(fromData.ReviveRestoredHealth, Is.EqualTo(def.ReviveRestoredHealth).Within(0.001f));
            Assert.That(fromData.ZombiesIgnoreDownedPlayers, Is.EqualTo(def.ZombiesIgnoreDownedPlayers));
            Assert.That(fromData.ReviveInterruptedOnRescuerDamage, Is.EqualTo(def.ReviveInterruptedOnRescuerDamage));

            Assert.That(fromSimpleJson.SteamAppId, Is.EqualTo(480U));
            Assert.That(fromSimpleJson.SteamJoinTimeoutSeconds, Is.EqualTo(20.0f).Within(0.001f));
            Assert.That(fromSimpleJson.PreferSteamWhenAvailable, Is.True);
            Assert.That(fromSimpleJson.BleedoutDurationSeconds, Is.EqualTo(30.0f).Within(0.001f));
            Assert.That(fromSimpleJson.ReviveHoldDurationSeconds, Is.EqualTo(4.5f).Within(0.001f));
        }

        [Test]
        public void JsonLoadedCoopRaidConfig_RunsDownedReviveAndDisconnectEvaluation()
        {
            string json = File.ReadAllText(GetDataPath("coop_raid.json"));
            CoopRaidConfig cfg = CoopRaidConfig.FromData(JsonSerializer.Deserialize<CoopRaidConfigData>(json, JsonOptions));

            var sys = new CoopRaidParticipantSystem(cfg);
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState guest = sys.RegisterParticipant(1UL, "Guest");

            sys.ApplyDamage(1UL, 100f);
            Assert.That(guest.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(sys.RemoveOrDisconnectParticipant(1UL), Is.True);
            Assert.That(guest.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(guest.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.Disconnected));
            Assert.That(host.LifeState, Is.EqualTo(PlayerLifeState.Alive));
        }
    }
}
