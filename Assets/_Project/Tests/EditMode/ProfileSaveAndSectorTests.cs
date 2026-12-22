using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class ProfileSaveAndSectorTests
    {
        private static readonly DateTime FixedUtc = new DateTime(2026, 11, 15, 18, 30, 0, DateTimeKind.Utc);

        [Test]
        public void ProfileCatalog_CreateProfile_InitializesDefaultsAndHandlesDuplicateSafeNaming()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();

            ProfileSaveRecord first = catalog.CreateProfile("Philipp", config, FixedUtc);
            ProfileSaveRecord second = catalog.CreateProfile("Philipp", config, FixedUtc.AddMinutes(5));
            ProfileSaveRecord third = catalog.CreateProfile("  ", config, FixedUtc.AddMinutes(10));
            ProfileSaveRecord umlaut = catalog.CreateProfile("Jäger / Ost!", config, FixedUtc.AddMinutes(15));

            Assert.That(catalog.Profiles.Count, Is.EqualTo(4));
            Assert.That(first.DisplayName, Is.EqualTo("Philipp"));
            Assert.That(first.ProfileId, Is.EqualTo("philipp"));
            Assert.That(first.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(first.CreatedUtc, Is.EqualTo("2026-11-15T18:30:00Z"));
            Assert.That(first.LastPlayedUtc, Is.EqualTo("2026-11-15T18:30:00Z"));
            Assert.That(first.Credits, Is.EqualTo(config.StartingCredits));
            Assert.That(first.Xp, Is.EqualTo(config.StartingXp));
            Assert.That(first.SecureContainerCapacity, Is.EqualTo(config.SecureContainerCapacity));
            Assert.That(first.SelectedSectorId, Is.EqualTo("sector_01_lindenstrasse"));
            Assert.That(first.PreferredTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.LateAutumnDay));
            Assert.That(first.VehicleUnlocked, Is.False);
            Assert.That(first.BunkerWorkbenchLevel, Is.EqualTo(1));
            Assert.That(first.BunkerMedbayLevel, Is.EqualTo(1));
            Assert.That(first.BunkerGarageLevel, Is.EqualTo(0));
            Assert.That(first.CrewCount, Is.EqualTo(1));
            Assert.That(first.Stash.Count, Is.EqualTo(8));

            // Duplicate-safe naming and IDs
            Assert.That(second.DisplayName, Is.EqualTo("Philipp 2"));
            Assert.That(second.ProfileId, Is.EqualTo("philipp_2"));
            Assert.That(third.DisplayName, Is.EqualTo(ProfileCatalogState.DefaultDisplayName));
            Assert.That(umlaut.ProfileId, Is.EqualTo("jaeger_ost"));

            // Latest created profile becomes active
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(umlaut.ProfileId));
            Assert.That(catalog.ActiveProfile, Is.SameAs(umlaut));
        }

        [Test]
        public void ProfileCatalog_SelectAndDeleteProfiles_MaintainsValidActiveProfile()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();

            ProfileSaveRecord p1 = catalog.CreateProfile("Alpha", config, FixedUtc);
            ProfileSaveRecord p2 = catalog.CreateProfile("Bravo", config, FixedUtc.AddMinutes(1));
            ProfileSaveRecord p3 = catalog.CreateProfile("Charlie", config, FixedUtc.AddMinutes(2));

            Assert.That(catalog.TrySelectProfile("missing_id"), Is.False);
            Assert.That(catalog.TrySelectProfile(p2.ProfileId), Is.True);
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(p2.ProfileId));

            // Deleting active profile falls back to first remaining profile
            Assert.That(catalog.TryDeleteProfile(p2.ProfileId), Is.True);
            Assert.That(catalog.Profiles.Count, Is.EqualTo(2));
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(p1.ProfileId));

            // Deleting non-active profile keeps current active
            Assert.That(catalog.TryDeleteProfile(p3.ProfileId), Is.True);
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(p1.ProfileId));

            // Deleting last profile clears active ID
            Assert.That(catalog.TryDeleteProfile(p1.ProfileId), Is.True);
            Assert.That(catalog.Profiles.Count, Is.EqualTo(0));
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(string.Empty));
            Assert.That(catalog.ActiveProfile, Is.Null);
            Assert.That(catalog.TryDeleteProfile(p1.ProfileId), Is.False);
        }

        [Test]
        public void ProfileCatalog_CreateSecondProfile_KeepsFirstSelectableAndFlushesLiveSessionStateBeforeSwitching()
        {
            // Issue #40: after creating a new profile the previous profile must stay fully selectable and keep ALL of its state.
            var config = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord tester = catalog.CreateProfile("Tester", config, FixedUtc);
            HubRaidSession testerSession = catalog.ApplyProfileToSession(tester, config);

            // Unsaved live session progress of the currently active profile ...
            testerSession.Profile.AddCredits(1234);
            testerSession.Profile.AddToStash("loot_scrap_metal", 3);
            LoadoutSelection loadout = config.CreateDefaultLoadoutSelection();

            // ... must be flushed into its record before the new profile becomes active.
            Assert.That(catalog.CaptureActiveProfileFromSession(testerSession, loadout, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay, FixedUtc.AddMinutes(1)), Is.True);
            ProfileSaveRecord drakton = catalog.CreateProfile("Drakton", config, FixedUtc.AddMinutes(2));

            Assert.That(catalog.Profiles.Count, Is.EqualTo(2), "Creating a profile must never replace/overwrite existing profiles.");
            Assert.That(catalog.ActiveProfileId, Is.EqualTo(drakton.ProfileId));
            Assert.That(catalog.FindById(tester.ProfileId), Is.SameAs(tester));
            Assert.That(tester.Credits, Is.EqualTo(config.StartingCredits + 1234));
            Assert.That(drakton.Credits, Is.EqualTo(config.StartingCredits));

            // Round-trip through disk format: both profiles survive and either can be activated afterwards.
            ProfileCatalogState reloaded = ProfileSaveSerializer.DeserializeCatalog(ProfileSaveSerializer.SerializeCatalog(catalog));
            Assert.That(reloaded.Profiles.Count, Is.EqualTo(2));
            Assert.That(reloaded.ActiveProfileId, Is.EqualTo(drakton.ProfileId));

            for (int round = 0; round < 3; round++)
            {
                Assert.That(reloaded.TrySelectProfile(tester.ProfileId), Is.True);
                HubRaidSession backToTester = reloaded.ApplyProfileToSession(reloaded.ActiveProfile, config);
                Assert.That(backToTester.Profile.Credits, Is.EqualTo(config.StartingCredits + 1234 + round));
                Assert.That(backToTester.Profile.Stash.GetCount("loot_scrap_metal"), Is.GreaterThanOrEqualTo(3));

                backToTester.Profile.AddCredits(1);
                Assert.That(reloaded.CaptureActiveProfileFromSession(backToTester, loadout, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay, FixedUtc.AddMinutes(10 + round)), Is.True);

                Assert.That(reloaded.TrySelectProfile(drakton.ProfileId), Is.True);
                HubRaidSession drakSession = reloaded.ApplyProfileToSession(reloaded.ActiveProfile, config);
                Assert.That(drakSession.Profile.Credits, Is.EqualTo(config.StartingCredits));
            }

            Assert.That(reloaded.FindById(tester.ProfileId).Credits, Is.EqualTo(config.StartingCredits + 1234 + 3));
        }

        [Test]
        public void ProfileCatalog_CaptureActiveProfile_WithoutActiveProfileOrSession_IsNoOp()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var empty = new ProfileCatalogState();
            HubRaidSession session = new HubRaidSession(config);
            LoadoutSelection loadout = config.CreateDefaultLoadoutSelection();

            Assert.That(empty.CaptureActiveProfileFromSession(session, loadout, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay, FixedUtc), Is.False);

            var catalog = new ProfileCatalogState();
            catalog.CreateProfile("Solo", config, FixedUtc);
            Assert.That(catalog.CaptureActiveProfileFromSession(null, loadout, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay, FixedUtc), Is.False);
        }

        [Test]
        public void ProfileSaveSerializer_RoundTripsCatalogAndProfile_DeterministicallyAcrossCultures()
        {
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                // Verify German locale (comma decimals) never affects serialization
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

                var config = ItemsAndLoadoutsConfig.Default();
                var catalog = new ProfileCatalogState();
                ProfileSaveRecord p1 = catalog.CreateProfile("Dr. \"Krämer\" \\ Nord", config, FixedUtc);
                p1.Credits = 1280;
                p1.Xp = 740;
                p1.RaidsCompleted = 5;
                p1.RaidsExtracted = 4;
                p1.RaidsDied = 1;
                p1.IsInfectedInHub = true;
                p1.SecureContainerCapacity = 3;
                p1.SelectedSectorId = "sector_04_klinik";
                p1.PreferredTimeOfDay = RaidTimeOfDayPreset.QuarantineNight;
                p1.VehicleUnlocked = true;
                p1.BunkerWorkbenchLevel = 3;
                p1.BunkerMedbayLevel = 2;
                p1.BunkerGarageLevel = 1;
                p1.CrewCount = 4;
                p1.LastLoadout = new LoadoutSelection(takeMelee: false, takeFirearm: true, ammoCount: 36, putAntidoteInSecureContainer: false);
                p1.Stash = new List<ItemStack>
                {
                    new ItemStack("loot_electronics", 4),
                    new ItemStack("ammo_9mm", 60),
                    new ItemStack("med_antidote", 2)
                };

                ProfileSaveRecord p2 = catalog.CreateProfile("Scout", config, FixedUtc.AddHours(2));
                catalog.TrySelectProfile(p1.ProfileId);

                string jsonA = ProfileSaveSerializer.SerializeCatalog(catalog);
                string jsonB = ProfileSaveSerializer.SerializeCatalog(catalog);
                Assert.That(jsonA, Is.EqualTo(jsonB), "Catalog serialization must be byte-for-byte deterministic.");

                ProfileCatalogState restoredCatalog = ProfileSaveSerializer.DeserializeCatalog(jsonA);
                Assert.That(restoredCatalog.SchemaVersion, Is.EqualTo(ProfileCatalogState.CurrentSchemaVersion));
                Assert.That(restoredCatalog.ActiveProfileId, Is.EqualTo(p1.ProfileId));
                Assert.That(restoredCatalog.Profiles.Count, Is.EqualTo(2));

                ProfileSaveRecord r1 = restoredCatalog.FindById(p1.ProfileId);
                Assert.That(r1, Is.Not.Null);
                Assert.That(r1.DisplayName, Is.EqualTo("Dr. \"Krämer\" \\ Nord"));
                Assert.That(r1.CreatedUtc, Is.EqualTo("2026-11-15T18:30:00Z"));
                Assert.That(r1.Credits, Is.EqualTo(1280));
                Assert.That(r1.Xp, Is.EqualTo(740));
                Assert.That(r1.RaidsCompleted, Is.EqualTo(5));
                Assert.That(r1.RaidsExtracted, Is.EqualTo(4));
                Assert.That(r1.RaidsDied, Is.EqualTo(1));
                Assert.That(r1.IsInfectedInHub, Is.True);
                Assert.That(r1.SecureContainerCapacity, Is.EqualTo(3));
                Assert.That(r1.SelectedSectorId, Is.EqualTo("sector_04_klinik"));
                Assert.That(r1.PreferredTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight));
                Assert.That(r1.VehicleUnlocked, Is.True);
                Assert.That(r1.BunkerWorkbenchLevel, Is.EqualTo(3));
                Assert.That(r1.BunkerMedbayLevel, Is.EqualTo(2));
                Assert.That(r1.BunkerGarageLevel, Is.EqualTo(1));
                Assert.That(r1.CrewCount, Is.EqualTo(4));
                Assert.That(r1.LastLoadout.TakeMelee, Is.False);
                Assert.That(r1.LastLoadout.TakeFirearm, Is.True);
                Assert.That(r1.LastLoadout.AmmoCount, Is.EqualTo(36));
                Assert.That(r1.LastLoadout.PutAntidoteInSecureContainer, Is.False);

                // Stash should be sorted deterministically by ItemId
                Assert.That(r1.Stash.Count, Is.EqualTo(3));
                Assert.That(r1.Stash[0], Is.EqualTo(new ItemStack("ammo_9mm", 60)));
                Assert.That(r1.Stash[1], Is.EqualTo(new ItemStack("loot_electronics", 4)));
                Assert.That(r1.Stash[2], Is.EqualTo(new ItemStack("med_antidote", 2)));

                // Single-profile roundtrip
                string singleJson = ProfileSaveSerializer.SerializeProfile(r1);
                ProfileSaveRecord r1Single = ProfileSaveSerializer.DeserializeProfile(singleJson);
                Assert.That(r1Single.ProfileId, Is.EqualTo(r1.ProfileId));
                Assert.That(r1Single.Credits, Is.EqualTo(1280));
                Assert.That(r1Single.Stash.Count, Is.EqualTo(3));
                Assert.That(restoredCatalog.FindById(p2.ProfileId), Is.Not.Null);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
            }
        }

        [Test]
        public void ProfileSaveSerializer_HandlesCorruptAndInvalidJsonCleanly()
        {
            Assert.That(ProfileSaveSerializer.TryDeserializeCatalog("", out _, out string emptyErr), Is.False);
            Assert.That(emptyErr, Is.Not.Empty);

            Assert.That(ProfileSaveSerializer.TryDeserializeCatalog("{not valid json", out _, out string syntaxErr), Is.False);
            Assert.That(syntaxErr, Is.Not.Empty);

            Assert.That(ProfileSaveSerializer.TryDeserializeCatalog("[]", out _, out string arrayErr), Is.False);
            Assert.That(arrayErr, Is.Not.Empty);

            Assert.That(ProfileSaveSerializer.TryDeserializeCatalog("{\"schemaVersion\": 1}", out _, out string missingProfilesErr), Is.False);
            Assert.That(missingProfilesErr, Is.Not.Empty);

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile("{\"displayName\": \"NoId\"}", out _, out string missingIdErr), Is.False);
            Assert.That(missingIdErr, Is.Not.Empty);

            Assert.Throws<FormatException>(() => ProfileSaveSerializer.DeserializeCatalog("{broken"));
            Assert.Throws<FormatException>(() => ProfileSaveSerializer.DeserializeProfile("{\"credits\": 100}"));
        }

        [Test]
        public void SectorCatalogConfig_DefaultHasExactSixSectorsAndMatchesSectorsJson()
        {
            SectorCatalogConfig catalog = SectorCatalogConfig.Default();

            Assert.That(catalog.HomeBaseName, Is.EqualTo("ZIVILSCHUTZ-BUNKER 04"));
            Assert.That(catalog.HomeBaseMapX, Is.EqualTo(0.085f).Within(0.0001f));
            Assert.That(catalog.HomeBaseMapY, Is.EqualTo(0.50f).Within(0.0001f));
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6));

            int footCount = 0;
            int vehicleCount = 0;
            int playableCount = 0;
            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition s = catalog.Sectors[i];
                if (s.TravelMode == SectorTravelMode.Foot)
                {
                    footCount++;
                }
                else
                {
                    vehicleCount++;
                }

                if (s.IsPlayableInBuild)
                {
                    playableCount++;
                }
            }

            Assert.That(footCount, Is.EqualTo(3));
            Assert.That(vehicleCount, Is.EqualTo(3));
            Assert.That(playableCount, Is.EqualTo(6));

            AssertSector(catalog.FindById("sector_01_lindenstrasse"), "SEKTOR 01", "Lindenstraße", "Map01_Lindenstrasse", SectorTravelMode.Foot, true, 2, "NIEDRIG–MITTEL", "Entspannt (25:00 Min)", 1500, 0.26f, 0.54f);
            AssertSector(catalog.FindById("sector_02_altstadt"), "SEKTOR 02", "Altstadt-Markt & Schule", "Map02_Altstadt", SectorTravelMode.Foot, true, 3, "MITTEL", "Ausgewogen (28:00 Min)", 1680, 0.43f, 0.31f);
            AssertSector(catalog.FindById("sector_03_klaerwerk"), "SEKTOR 03", "Klärwerk & Kleingärten", "Map03_Klaerwerk", SectorTravelMode.Foot, true, 3, "MITTEL–HOCH", "Taktisch (30:00 Min)", 1800, 0.50f, 0.81f);
            AssertSector(catalog.FindById("sector_04_klinik"), "SEKTOR 04", "St. Elisabeth Klinik & Gewerbe", "Map04_Klinik", SectorTravelMode.Vehicle, true, 4, "HOCH", "Straff (35:00 Min)", 2100, 0.79f, 0.27f);
            AssertSector(catalog.FindById("sector_05_bahnhof"), "SEKTOR 05", "Güterbahnhof & Sperr-Checkpoint", "Map05_Bahnhof", SectorTravelMode.Vehicle, true, 4, "SEHR HOCH", "Hochdruck (35:00 Min)", 2100, 0.69f, 0.51f);
            AssertSector(catalog.FindById("sector_06_chemiepark"), "SEKTOR 06", "Chemiepark & B54", "Map06_Chemiepark", SectorTravelMode.Vehicle, true, 5, "EXTREM", "Brutal (40:00 Min)", 2400, 0.83f, 0.71f);

            // Verify Assets/_Project/Data/sectors.json matches SectorCatalogConfig.Default()
            string sectorsJsonPath = TryLocateSectorsJsonPath();
            Assert.That(sectorsJsonPath, Is.Not.Null, "Could not locate Assets/_Project/Data/sectors.json.");

            string rawJson = File.ReadAllText(sectorsJsonPath);
            SectorCatalogConfig fromFile = SectorCatalogConfig.FromJson(rawJson);
            Assert.That(fromFile.HomeBaseName, Is.EqualTo(catalog.HomeBaseName));
            Assert.That(fromFile.HomeBaseMapX, Is.EqualTo(catalog.HomeBaseMapX).Within(0.0001f));
            Assert.That(fromFile.HomeBaseMapY, Is.EqualTo(catalog.HomeBaseMapY).Within(0.0001f));
            Assert.That(fromFile.Sectors.Count, Is.EqualTo(catalog.Sectors.Count));

            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition expected = catalog.Sectors[i];
                SectorDefinition actual = fromFile.Sectors[i];
                Assert.That(actual.SectorId, Is.EqualTo(expected.SectorId));
                Assert.That(actual.Code, Is.EqualTo(expected.Code));
                Assert.That(actual.DisplayName, Is.EqualTo(expected.DisplayName));
                Assert.That(actual.SceneName, Is.EqualTo(expected.SceneName));
                Assert.That(actual.TravelMode, Is.EqualTo(expected.TravelMode));
                Assert.That(actual.IsPlayableInBuild, Is.EqualTo(expected.IsPlayableInBuild));
                Assert.That(actual.RiskLevel, Is.EqualTo(expected.RiskLevel));
                Assert.That(actual.RiskLabel, Is.EqualTo(expected.RiskLabel));
                Assert.That(actual.RaidTempoLabel, Is.EqualTo(expected.RaidTempoLabel));
                Assert.That(actual.RaidDurationSeconds, Is.EqualTo(expected.RaidDurationSeconds));
                Assert.That(actual.MapX, Is.EqualTo(expected.MapX).Within(0.0001f));
                Assert.That(actual.MapY, Is.EqualTo(expected.MapY).Within(0.0001f));
                Assert.That(actual.RequiredFuelCanisters, Is.EqualTo(expected.RequiredFuelCanisters));
                Assert.That(actual.AllowedZombieArchetypesMask, Is.EqualTo(expected.AllowedZombieArchetypesMask));
                Assert.That(actual.HasFullArchetypeEscalation, Is.EqualTo(expected.HasFullArchetypeEscalation));
                Assert.That(actual.FormatAllowedArchetypesSummaryDe(), Is.EqualTo(expected.FormatAllowedArchetypesSummaryDe()));
                Assert.That(actual.AllowedZombieArchetypes.Count, Is.EqualTo(expected.AllowedZombieArchetypes.Count));
                for (int a = 0; a < expected.AllowedZombieArchetypes.Count; a++)
                {
                    Assert.That(actual.AllowedZombieArchetypes[a], Is.EqualTo(expected.AllowedZombieArchetypes[a]));
                }
            }

            string[] baseFootIds = { "sector_01_lindenstrasse", "sector_02_altstadt", "sector_03_klaerwerk" };
            for (int i = 0; i < baseFootIds.Length; i++)
            {
                SectorDefinition s = fromFile.FindById(baseFootIds[i]);
                Assert.That(s.AllowedZombieArchetypesMask, Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
                Assert.That(s.HasFullArchetypeEscalation, Is.False);
                Assert.That(s.FormatAllowedArchetypesSummaryDe(), Is.EqualTo("Walker · Runner · Bruiser"));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Walker));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Runner));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Bruiser));
                Assert.That(s.AllowedZombieArchetypes, Has.No.Member(EnemyArchetype.Crawler));
                Assert.That(s.AllowedZombieArchetypes, Has.No.Member(EnemyArchetype.Howler));
                Assert.That(s.AllowedZombieArchetypes, Has.No.Member(EnemyArchetype.Riot));
                Assert.That(s.AllowsArchetype(EnemyArchetype.Bruiser), Is.True);
                Assert.That(s.AllowsArchetype(EnemyArchetype.Crawler), Is.False);
                Assert.That(s.AllowsArchetype(EnemyArchetype.Howler), Is.False);
                Assert.That(s.AllowsArchetype(EnemyArchetype.Riot), Is.False);
            }

            string[] fullIds = { "sector_04_klinik", "sector_05_bahnhof", "sector_06_chemiepark" };
            for (int i = 0; i < fullIds.Length; i++)
            {
                SectorDefinition s = fromFile.FindById(fullIds[i]);
                Assert.That(s.AllowedZombieArchetypesMask, Is.EqualTo(EnemyArchetypeMask.All));
                Assert.That(s.HasFullArchetypeEscalation, Is.True);
                Assert.That(s.FormatAllowedArchetypesSummaryDe(), Is.EqualTo("Alle 6 Typen · inkl. Crawler, Howler, Riot"));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Walker));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Runner));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Bruiser));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Crawler));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Howler));
                Assert.That(s.AllowedZombieArchetypes, Has.Member(EnemyArchetype.Riot));
            }
        }

        [Test]
        public void SectorCatalogConfig_ResolveAllowedArchetypesMask_AndJsonValidation()
        {
            SectorCatalogConfig catalog = SectorCatalogConfig.Default();

            Assert.That(catalog.ResolveAllowedArchetypesMask("sector_01_lindenstrasse"), Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
            Assert.That(catalog.ResolveAllowedArchetypesMask("  SECTOR_02_ALTSTADT "), Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
            Assert.That(catalog.ResolveAllowedArchetypesMask(null, "map03_klaerwerk"), Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
            Assert.That(catalog.ResolveAllowedArchetypesMask("unknown_id", "Map01_Lindenstrasse"), Is.EqualTo(EnemyArchetypeMask.BaseFootSector));
            Assert.That(catalog.ResolveAllowedArchetypesMask("sector_04_klinik"), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(catalog.ResolveAllowedArchetypesMask(null, "Map06_Chemiepark"), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(catalog.ResolveAllowedArchetypesMask("missing", "MissingScene"), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(catalog.FindBySceneName("  map05_bahnhof ").SectorId, Is.EqualTo("sector_05_bahnhof"));
            Assert.That(catalog.FindBySceneName(""), Is.Null);

            // Missing allowedZombieArchetypes key keeps backwards compatibility -> All
            const string legacyJson =
                "{\"sectors\":[{\"sectorId\":\"sector_legacy\",\"displayName\":\"Legacy\",\"sceneName\":\"MapLegacy\",\"travelMode\":\"Foot\",\"isPlayableInBuild\":true}]}";
            Assert.That(SectorCatalogConfig.TryFromJson(legacyJson, out SectorCatalogConfig legacyCfg, out string legacyErr), Is.True, legacyErr);
            Assert.That(legacyCfg.FindById("sector_legacy").AllowedZombieArchetypesMask, Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(legacyCfg.FindById("sector_legacy").HasFullArchetypeEscalation, Is.True);

            // Invalid allowedZombieArchetypes payloads must fail cleanly
            string[] badJsons =
            {
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[]}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":\"Walker\"}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":null}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[\"Walker\",\"\"]}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[\"Walker\",42]}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[\"99\"]}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[\"Mutant\"]}]}",
                "{\"sectors\":[{\"sectorId\":\"s1\",\"displayName\":\"Bad\",\"allowedZombieArchetypes\":[\"Walker, Runner\"]}]}"
            };

            for (int i = 0; i < badJsons.Length; i++)
            {
                Assert.That(SectorCatalogConfig.TryFromJson(badJsons[i], out _, out string err), Is.False, $"Expected failure for index {i}");
                Assert.That(err, Is.Not.Empty, $"Expected error message for index {i}");
            }

            Assert.That(EnemyArchetypeMaskHelper.FromNames(null), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(EnemyArchetypeMaskHelper.FromNames(new List<string>()), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.That(EnemyArchetypeMaskHelper.Sanitize(EnemyArchetypeMask.None), Is.EqualTo(EnemyArchetypeMask.All));
            Assert.Throws<ArgumentException>(() => EnemyArchetypeMaskHelper.FromNames(new[] { "Walker", "1" }));
        }

        [Test]
        public void SectorCatalogConfig_EvaluateDeployment_EnforcesPlayableVehicleAndInfectionRules()
        {
            SectorCatalogConfig catalog = SectorCatalogConfig.Default();
            var profileNoVehicle = new ProfileSaveRecord { ProfileId = "p1", VehicleUnlocked = false };
            var profileWithVehicleNoFuel = new ProfileSaveRecord { ProfileId = "p2_dry", VehicleUnlocked = true };
            var profileWithVehicle = new ProfileSaveRecord
            {
                ProfileId = "p2",
                VehicleUnlocked = true,
                Stash = new List<ItemStack> { new ItemStack(SectorCatalogConfig.FuelCanisterItemId, 1) }
            };

            // 1. Playable Foot sector when healthy -> OK
            SectorDeployCheck ok = catalog.EvaluateDeployment("sector_01_lindenstrasse", profileNoVehicle, isInfectedInHub: false);
            Assert.That(ok.CanDeploy, Is.True);
            Assert.That(ok.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            // 2. Infected in hub blocks playable sector
            SectorDeployCheck infected = catalog.EvaluateDeployment("sector_01_lindenstrasse", profileNoVehicle, isInfectedInHub: true);
            Assert.That(infected.CanDeploy, Is.False);
            Assert.That(infected.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeInfectedInHub));
            Assert.That(infected.ReasonMessageDe, Does.Contain("Quarantäne"));

            // 3. Playable Foot sectors 02 Altstadt & 03 Klärwerk (no vehicle required)
            SectorDeployCheck altstadt = catalog.EvaluateDeployment("sector_02_altstadt", profileNoVehicle, isInfectedInHub: false);
            Assert.That(altstadt.CanDeploy, Is.True);
            Assert.That(altstadt.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            SectorDeployCheck klaerwerk = catalog.EvaluateDeployment("sector_03_klaerwerk", profileNoVehicle, isInfectedInHub: false);
            Assert.That(klaerwerk.CanDeploy, Is.True);
            Assert.That(klaerwerk.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            // 4. Vehicle sectors (04, 05, 06) without vehicle -> VEHICLE_REQUIRED
            SectorDeployCheck klinikNoCar = catalog.EvaluateDeployment("sector_04_klinik", profileNoVehicle, isInfectedInHub: false);
            Assert.That(klinikNoCar.CanDeploy, Is.False);
            Assert.That(klinikNoCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));

            SectorDeployCheck bahnhofNoCar = catalog.EvaluateDeployment("sector_05_bahnhof", profileNoVehicle, isInfectedInHub: false);
            Assert.That(bahnhofNoCar.CanDeploy, Is.False);
            Assert.That(bahnhofNoCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));

            SectorDeployCheck chemieNoCar = catalog.EvaluateDeployment("sector_06_chemiepark", profileNoVehicle, isInfectedInHub: false);
            Assert.That(chemieNoCar.CanDeploy, Is.False);
            Assert.That(chemieNoCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));

            // 5. All vehicle sectors (04, 05, 06) WITH vehicle unlocked but 0 fuel -> FUEL_REQUIRED
            SectorDeployCheck klinikNoFuel = catalog.EvaluateDeployment("sector_04_klinik", profileWithVehicleNoFuel, isInfectedInHub: false);
            Assert.That(klinikNoFuel.CanDeploy, Is.False);
            Assert.That(klinikNoFuel.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));

            // 6. All vehicle sectors (04, 05, 06) WITH vehicle unlocked & 1 fuel canister -> OK
            SectorDeployCheck klinikWithCar = catalog.EvaluateDeployment("sector_04_klinik", profileWithVehicle, isInfectedInHub: false);
            Assert.That(klinikWithCar.CanDeploy, Is.True);
            Assert.That(klinikWithCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            SectorDeployCheck bahnhofWithCar = catalog.EvaluateDeployment("sector_05_bahnhof", profileWithVehicle, isInfectedInHub: false);
            Assert.That(bahnhofWithCar.CanDeploy, Is.True);
            Assert.That(bahnhofWithCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            SectorDeployCheck chemieWithCar = catalog.EvaluateDeployment("sector_06_chemiepark", profileWithVehicle, isInfectedInHub: false);
            Assert.That(chemieWithCar.CanDeploy, Is.True);
            Assert.That(chemieWithCar.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            // 6. Unknown sector -> SECTOR_NOT_FOUND
            SectorDeployCheck unknown = catalog.EvaluateDeployment("sector_99_missing", profileWithVehicle, isInfectedInHub: false);
            Assert.That(unknown.CanDeploy, Is.False);
            Assert.That(unknown.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeSectorNotFound));
        }

        [Test]
        public void SectorCatalogConfig_EvaluateDeployment_BlocksNonPlayableSectorInBuild()
        {
            var syntheticCatalog = SectorCatalogConfig.FromData(new SectorCatalogConfigData
            {
                sectors = new List<SectorDefinitionData>
                {
                    new SectorDefinitionData
                    {
                        sectorId = "sector_99_locked",
                        code = "SEKTOR 99",
                        displayName = "Sperrgebiet Test",
                        sceneName = "Map99_Locked",
                        travelMode = "Vehicle",
                        isPlayableInBuild = false,
                        riskLevel = 5,
                        raidDurationSeconds = 2400
                    }
                }
            });

            var profileWithVehicle = new ProfileSaveRecord { ProfileId = "p_veh", VehicleUnlocked = true };
            SectorDeployCheck lockedCheck = syntheticCatalog.EvaluateDeployment("sector_99_locked", profileWithVehicle, isInfectedInHub: false);
            Assert.That(lockedCheck.CanDeploy, Is.False);
            Assert.That(lockedCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeNotPlayableInBuild));
            Assert.That(lockedCheck.ReasonMessageDe, Does.Not.Contain("Sprint"));
            Assert.That(lockedCheck.ReasonMessageDe, Does.Contain("Abgeriegelt"));
        }

        [Test]
        public void SessionHydration_AndHardcoreExtractionAndDeathPersistence_RoundTripAccurately()
        {
            var config = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("Survivor One", config, FixedUtc);

            // --- RAID 1: Extraction while infected ---
            HubRaidSession session1 = catalog.ApplyProfileToSession(profile, config);
            LoadoutSelection loadout1 = config.CreateDefaultLoadoutSelection();
            Assert.That(session1.TryStartRaid(loadout1), Is.True);
            Assert.That(session1.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);
            Assert.That(session1.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true), Is.True);
            Assert.That(session1.CompleteExtraction(isInfected: true, raidDurationSeconds: 112.0, kills: 2), Is.True);
            Assert.That(session1.ReturnToHub(), Is.True);

            Assert.That(catalog.UpdateProfileFromSession(
                profile.ProfileId,
                session1,
                loadout1,
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.QuarantineNight,
                FixedUtc.AddMinutes(12)), Is.True);

            // Persist & reload catalog from JSON
            string savedAfterExtract = ProfileSaveSerializer.SerializeCatalog(catalog);
            ProfileCatalogState reloadedAfterExtract = ProfileSaveSerializer.DeserializeCatalog(savedAfterExtract);
            ProfileSaveRecord reloadedProfile = reloadedAfterExtract.ActiveProfile;

            Assert.That(reloadedProfile, Is.Not.Null);
            Assert.That(reloadedProfile.IsInfectedInHub, Is.True);
            Assert.That(reloadedProfile.RaidsCompleted, Is.EqualTo(1));
            Assert.That(reloadedProfile.RaidsExtracted, Is.EqualTo(1));
            Assert.That(reloadedProfile.RaidsDied, Is.EqualTo(0));
            Assert.That(reloadedProfile.Credits, Is.EqualTo(550)); // 450 + 100
            Assert.That(reloadedProfile.Xp, Is.EqualTo(178));      // 100 + 3*14 + 2*18
            Assert.That(reloadedProfile.PreferredTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight));

            // Hydrate into fresh session -> infected quarantine lock must persist!
            HubRaidSession session2 = reloadedAfterExtract.ApplyProfileToSession(reloadedProfile, config);
            Assert.That(session2.Profile.IsInfectedInHub, Is.True);
            Assert.That(session2.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(2));
            Assert.That(session2.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(2));
            Assert.That(session2.TryStartRaid(loadout1), Is.False, "Infected hydrated profile must block raid start.");

            // Pay treatment in hub -> unlocks raid
            Assert.That(session2.TryPayHubTreatment(200), Is.True);
            Assert.That(session2.Profile.Credits, Is.EqualTo(350));
            Assert.That(session2.Profile.IsInfectedInHub, Is.False);

            // --- RAID 2: Hardcore Death (loses equipped gear & backpack loot, keeps secure container & XP) ---
            Assert.That(session2.TryStartRaid(loadout1), Is.True);
            Assert.That(session2.TryAddRaidLoot("loot_canned_food", 3, preferSecureContainer: false), Is.True);
            Assert.That(session2.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true), Is.True);
            Assert.That(session2.CompleteDeath(RaidOutcome.DiedZombified, raidDurationSeconds: 85.0, kills: 1), Is.True);
            Assert.That(session2.ReturnToHub(), Is.True);

            Assert.That(reloadedAfterExtract.UpdateProfileFromSession(
                reloadedProfile.ProfileId,
                session2,
                loadout1,
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                FixedUtc.AddMinutes(25)), Is.True);

            string savedAfterDeath = ProfileSaveSerializer.SerializeCatalog(reloadedAfterExtract);
            ProfileCatalogState reloadedAfterDeath = ProfileSaveSerializer.DeserializeCatalog(savedAfterDeath);
            HubRaidSession session3 = reloadedAfterDeath.ApplyProfileToSession(reloadedAfterDeath.ActiveProfile, config);

            Assert.That(session3.Profile.RaidsCompleted, Is.EqualTo(2));
            Assert.That(session3.Profile.RaidsExtracted, Is.EqualTo(1));
            Assert.That(session3.Profile.RaidsDied, Is.EqualTo(1));
            Assert.That(session3.Profile.Credits, Is.EqualTo(350));
            Assert.That(session3.Profile.Xp, Is.EqualTo(212)); // 178 + 25 death base + Round(1*18*0.50)
            Assert.That(session3.Profile.IsInfectedInHub, Is.False);

            // Equipped weapons & 24 ammo permanently lost; untouched stash + secure container items survive!
            Assert.That(session3.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(1));
            Assert.That(session3.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session3.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(24));
            Assert.That(session3.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));     // saved via secure container
            Assert.That(session3.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(3));     // 1 starting + 1 from raid 1 + 1 saved via secure container
            Assert.That(session3.Profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(1)); // 1 brought in default loadout + 3 found in raid 2 lost; 1 untouched in stash!
            Assert.That(session3.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(2)); // untouched from raid 1
        }

        private static void AssertSector(
            SectorDefinition sector,
            string code,
            string displayName,
            string sceneName,
            SectorTravelMode travelMode,
            bool isPlayable,
            int riskLevel,
            string riskLabel,
            string tempoLabel,
            int durationSeconds,
            float mapX,
            float mapY)
        {
            Assert.That(sector, Is.Not.Null);
            Assert.That(sector.Code, Is.EqualTo(code));
            Assert.That(sector.DisplayName, Is.EqualTo(displayName));
            Assert.That(sector.SceneName, Is.EqualTo(sceneName));
            Assert.That(sector.TravelMode, Is.EqualTo(travelMode));
            Assert.That(sector.IsPlayableInBuild, Is.EqualTo(isPlayable));
            Assert.That(sector.RiskLevel, Is.EqualTo(riskLevel));
            Assert.That(sector.RiskLabel, Is.EqualTo(riskLabel));
            Assert.That(sector.RaidTempoLabel, Is.EqualTo(tempoLabel));
            Assert.That(sector.RaidDurationSeconds, Is.EqualTo(durationSeconds));
            Assert.That(sector.MapX, Is.EqualTo(mapX).Within(0.0001f));
            Assert.That(sector.MapY, Is.EqualTo(mapY).Within(0.0001f));
        }

        private static string TryLocateSectorsJsonPath()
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
                        return candidate;
                    }

                    DirectoryInfo parent = Directory.GetParent(current);
                    current = parent != null ? parent.FullName : null;
                }
            }

            return null;
        }
    }
}
