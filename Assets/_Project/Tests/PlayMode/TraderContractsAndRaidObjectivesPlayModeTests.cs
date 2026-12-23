using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode tests and visual verification capture for ZSE Paket B:
    /// Trader Contracts (Story chains, Repeatables, Dual-Gate Light Rep, Alert Dots, Deploy Dossier),
    /// Raid Objectives (Fixed POI visits, Kills, Outpost Chest, Compass no-spoiler rule, HUD tracker [J],
    /// Death vs Extraction commit, Co-op NGO event roundtrip), and Options toggle persistence.
    /// </summary>
    [TestFixture]
    public sealed class TraderContractsAndRaidObjectivesPlayModeTests
    {
        private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string MedicTraderId = "trader_medic";
        private const string TechTraderId = "trader_tech";
        private const string QmTraderId = "trader_quartermaster";
        private const string Sector01Id = "sector_01_lindenstrasse";

        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_PaketB_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (ZseGameApp.Instance != null &&
                ZseGameApp.Instance.GameSettings != null &&
                ZseGameApp.Instance.GameSettings.Gameplay != null &&
                !ZseGameApp.Instance.GameSettings.Gameplay.ShowContractTracker)
            {
                ZseGameApp.Instance.SetGameplayShowContractTracker(true);
            }

            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS file lock during teardown
                }
            }
        }

        [UnityTest]
        public IEnumerator HubUi_ContractsMode_AcceptAbandonClaim_RepUp_AlertDot_AndDeployDossier()
        {
            yield return LoadSceneAsync(HubBunkerScenePath, "Hub_Bunker");
            yield return WaitFrames(2);

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("ContractTester");
            app.SetGameplayShowContractTracker(true);
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(2);

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return WaitFrames(2);

            // Switch to HÄNDLER tab and toggle [HANDEL] <-> [AUFTRÄGE] across all 3 traders
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return WaitFrames(2);
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Traders));
            Assert.That(ui.IsTradersTabAlertDotVisible, Is.False);

            string[] traderIds = { MedicTraderId, TechTraderId, QmTraderId };
            for (int i = 0; i < traderIds.Length; i++)
            {
                ClickButton(ui.Root.Q<Button>("trader-select-" + traderIds[i]));
                yield return WaitFrames(1);
                Assert.That(ui.SelectedTraderId, Is.EqualTo(traderIds[i]));

                ClickButton(ui.Root.Q<Button>("trader-mode-contracts-btn"));
                yield return WaitFrames(1);
                Assert.That(ui.IsTraderContractsModeActive, Is.True, $"Contracts mode must activate for {traderIds[i]}.");

                ClickButton(ui.Root.Q<Button>("trader-mode-trade-btn"));
                yield return WaitFrames(1);
                Assert.That(ui.IsTraderContractsModeActive, Is.False, $"Trade mode must activate for {traderIds[i]}.");
            }

            // Select Dr. Mara Lindner -> [AUFTRÄGE] -> contract_medic_01: Accept, Abandon, Re-accept
            ClickButton(ui.Root.Q<Button>("trader-select-" + MedicTraderId));
            yield return WaitFrames(1);
            ClickButton(ui.Root.Q<Button>("trader-mode-contracts-btn"));
            yield return WaitFrames(1);
            ClickButton(ui.Root.Q<Button>("contract-select-contract_medic_01"));
            yield return WaitFrames(1);

            ClickButton(ui.Root.Q<Button>("contract-accept-btn"));
            yield return WaitFrames(2);
            Assert.That(app.Session.Profile.FindActiveContract("contract_medic_01"), Is.Not.Null);
            Assert.That(ui.Root.Q<Button>("active-contract-chip-contract_medic_01"), Is.Not.Null);

            ClickButton(ui.Root.Q<Button>("contract-abandon-btn"));
            yield return WaitFrames(2);
            Assert.That(app.Session.Profile.FindActiveContract("contract_medic_01"), Is.Null);
            Assert.That(ui.Root.Q<Button>("active-contract-chip-contract_medic_01"), Is.Null);

            ClickButton(ui.Root.Q<Button>("contract-accept-btn"));
            yield return WaitFrames(2);
            Assert.That(app.Session.Profile.FindActiveContract("contract_medic_01"), Is.Not.Null);

            // Switch to EINSATZ tab: sector pin dot + deploy-contracts-box must reflect contract_medic_01
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            yield return WaitFrames(2);
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Deploy));
            Label sectorDot = ui.Root.Q<Label>("sector-pin-contract-dot-" + Sector01Id);
            Assert.That(sectorDot, Is.Not.Null, "Sector 01 pin must display active contract indicator dot.");
            Assert.That(sectorDot.text, Does.Contain("1"));

            VisualElement deployContractsBox = ui.Root.Q("deploy-contracts-box");
            Assert.That(deployContractsBox, Is.Not.Null);
            Assert.That(deployContractsBox.ClassListContains("hidden"), Is.False, "deploy-contracts-box must be visible for Sector 01.");
            Assert.That(ui.CurrentDeploySectorContractsSummary, Does.Contain("Linden-Apotheke"));

            // Seed volume past Rep Level 2 threshold (still Rep 1 because 0 contracts completed — Dual-Gate Light!)
            PlayerProfileState profile = app.Session.Profile;
            TraderDefinition medicDef = app.TraderCatalog.FindById(MedicTraderId);
            profile.AddTraderVolume(MedicTraderId, medicDef.RepLevel2VolumeCredits);
            Assert.That(medicDef.GetReputationLevel(profile), Is.EqualTo(1), "Volume alone must not grant Rep Level 2.");

            // Simulate field completion of contract_medic_01 -> Alert-Dot appears on HÄNDLER tab!
            ActiveContractObjectiveState visitObj = profile.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke");
            Assert.That(visitObj, Is.Not.Null);
            visitObj.CurrentCount = 1;
            visitObj.PendingExtractCount = 0;

            sceneCtrl.PushStateToUi();
            yield return WaitFrames(2);
            Assert.That(ui.IsTradersTabAlertDotVisible, Is.True, "tab-alert-traders must be visible when a contract is ready to claim.");

            // Claim contract_medic_01 -> awards credits, XP, bandage×2, medkit×1, triggers Rep Level 2, clears Alert-Dot!
            int creditsBefore = profile.Credits;
            int xpBefore = profile.Xp;
            int bandagesBefore = profile.Stash.GetCount("med_bandage");
            int medkitsBefore = profile.Stash.GetCount("loot_med_kit");

            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return WaitFrames(1);
            ClickButton(ui.Root.Q<Button>("trader-mode-contracts-btn"));
            yield return WaitFrames(1);
            ClickButton(ui.Root.Q<Button>("contract-select-contract_medic_01"));
            yield return WaitFrames(1);

            Button claimBtn1 = ui.Root.Q<Button>("contract-claim-btn");
            Assert.That(claimBtn1, Is.Not.Null);
            Assert.That(claimBtn1.enabledSelf, Is.True);
            ClickButton(claimBtn1);
            yield return WaitFrames(2);

            Assert.That(profile.HasCompletedStoryContract("contract_medic_01"), Is.True);
            Assert.That(profile.FindActiveContract("contract_medic_01"), Is.Null);
            Assert.That(profile.Credits, Is.EqualTo(creditsBefore + 160));
            Assert.That(profile.Xp, Is.EqualTo(xpBefore + 120));
            Assert.That(profile.Stash.GetCount("med_bandage"), Is.EqualTo(bandagesBefore + 2));
            Assert.That(profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(medkitsBefore + 1));
            Assert.That(medicDef.GetReputationLevel(profile), Is.GreaterThanOrEqualTo(2), "Dual-Gate Light must promote Medic to Rep Level 2 after contract #1.");
            Assert.That(ui.IsTradersTabAlertDotVisible, Is.False, "tab-alert-traders must hide once no contract is ready to claim.");

            // Chain unlocks contract_medic_02 (DeliverItems: 2× loot_med_supplies + 2× med_bandage) -> Stash check + deduction + reward!
            ClickButton(ui.Root.Q<Button>("contract-select-contract_medic_02"));
            yield return WaitFrames(1);
            ClickButton(ui.Root.Q<Button>("contract-accept-btn"));
            yield return WaitFrames(2);
            Assert.That(profile.FindActiveContract("contract_medic_02"), Is.Not.Null);

            // Guarantee >= 2 loot_med_supplies & >= 2 med_bandage in Stash
            int medSupNeed = Math.Max(0, 2 - profile.Stash.GetCount("loot_med_supplies"));
            int bandageNeed = Math.Max(0, 2 - profile.Stash.GetCount("med_bandage"));
            if (medSupNeed > 0) profile.AddToStash("loot_med_supplies", medSupNeed);
            if (bandageNeed > 0) profile.AddToStash("med_bandage", bandageNeed);
            int medSupBeforeClaim = profile.Stash.GetCount("loot_med_supplies");
            int bandagesBeforeClaim2 = profile.Stash.GetCount("med_bandage");
            int medkitsBeforeClaim2 = profile.Stash.GetCount("loot_med_kit");

            sceneCtrl.PushStateToUi();
            yield return WaitFrames(2);
            Assert.That(ui.IsTradersTabAlertDotVisible, Is.True, "DeliverItems contract satisfied by Stash must light up tab-alert-traders.");

            ClickButton(ui.Root.Q<Button>("contract-select-contract_medic_02"));
            yield return WaitFrames(1);
            Button claimBtn2 = ui.Root.Q<Button>("contract-claim-btn");
            Assert.That(claimBtn2, Is.Not.Null);
            Assert.That(claimBtn2.enabledSelf, Is.True);
            ClickButton(claimBtn2);
            yield return WaitFrames(2);

            Assert.That(profile.HasCompletedStoryContract("contract_medic_02"), Is.True);
            Assert.That(profile.Stash.GetCount("loot_med_supplies"), Is.EqualTo(medSupBeforeClaim - 2));
            Assert.That(profile.Stash.GetCount("med_bandage"), Is.EqualTo(bandagesBeforeClaim2 - 2));
            Assert.That(profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(medkitsBeforeClaim2 + 1));
            Assert.That(ui.IsTradersTabAlertDotVisible, Is.False);

            // Verify OptionsModal gameplay toggle persists ShowContractTracker
            OptionsModalController optCtrl = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(optCtrl, Is.Not.Null);
            optCtrl.OpenOptions(app.GameSettings, openedFromRaid: false);
            yield return WaitFrames(2);
            ClickButton(optCtrl.Root.Q<Button>("options-tab-gameplay"));
            yield return WaitFrames(2);

            Toggle trackerToggle = optCtrl.Root.Q<Toggle>("options-gameplay-show-contracts-toggle");
            Assert.That(trackerToggle, Is.Not.Null, "options-gameplay-show-contracts-toggle must exist in OptionsModal Gameplay tab.");
            Assert.That(trackerToggle.value, Is.True);

            trackerToggle.value = false;
            yield return WaitFrames(2);
            Assert.That(app.GameSettings.Gameplay.ShowContractTracker, Is.False, "Toggling off must persist ShowContractTracker = false.");

            trackerToggle.value = true;
            yield return WaitFrames(2);
            Assert.That(app.GameSettings.Gameplay.ShowContractTracker, Is.True);
            optCtrl.Close(notify: false);
        }

        [UnityTest]
        public IEnumerator Raid_Contracts_PoiVisit_Kills_OutpostChest_HudTracker_CompassNoSpoiler_AndCoopSync()
        {
            // Seed Hub profile with 3 active Sector-01 / global contracts, then deploy into Map01_Lindenstrasse
            yield return LoadSceneAsync(HubBunkerScenePath, "Hub_Bunker");
            yield return WaitFrames(2);

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("RaidContractTester");
            app.SetGameplayShowContractTracker(true);
            PlayerProfileState profile = app.Session.Profile;

            // Unlock prerequisite chain for contract_tech_04 (OpenOutpostChest, any sector)
            profile.MarkStoryContractCompleted("contract_tech_01");
            profile.MarkStoryContractCompleted("contract_tech_02");
            profile.MarkStoryContractCompleted("contract_tech_03");

            Assert.That(app.TryAcceptContract("contract_medic_01").Succeeded, Is.True);
            Assert.That(app.TryAcceptContract("contract_qm_01").Succeeded, Is.True);
            Assert.That(app.TryAcceptContract("contract_tech_04").Succeeded, Is.True);
            Assert.That(app.SelectSector(Sector01Id), Is.True);
            Assert.That(app.DeployToSelectedSector(loadScene: false), Is.True);

            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return WaitFrames(4);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            HubOverlayController summary = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(summary, Is.Not.Null);
            Assert.That(coord.ContractTracker, Is.Not.Null);

            // 1. HUD tracker displays active Sector-01 contracts
            Assert.That(hud.IsContractTrackerVisible, Is.True, "Contract tracker must be visible when active Sector-01 contracts exist.");
            Assert.That(hud.RenderedContractTrackerRowCount, Is.GreaterThanOrEqualTo(2));

            // 2. Compass shows ONLY known fixed POI (Linden-Apotheke), NEVER rotating Raider Outpost!
            Assert.That(hud.RenderedCompassPoiMarkerCount, Is.EqualTo(1), "Only fixed VisitPoi target must appear on compass (never Raider Outpost).");
            IReadOnlyList<string> labels = hud.GetVisibleCompassPoiLabels();
            Assert.That(labels.Count, Is.EqualTo(1));
            // RaidHudController truncates compass labels > 14 chars to 13 chars + "…" ("LINDEN-APOTHE…").
            Assert.That(labels[0], Does.Contain("LINDEN-APOTHE").IgnoreCase);

            // 3. [J] Toggle collapses and restores tracker
            hud.ToggleContractTracker();
            yield return WaitFrames(1);
            Assert.That(hud.IsContractTrackerCollapsed, Is.True);
            Assert.That(hud.IsContractTrackerVisible, Is.False);
            hud.ToggleContractTracker();
            yield return WaitFrames(1);
            Assert.That(hud.IsContractTrackerCollapsed, Is.False);
            Assert.That(hud.IsContractTrackerVisible, Is.True);

            // 4. Verify Co-op NGO binary serialization roundtrip for CoopSquadContractEventNetData
            var netEvt = new CoopSquadContractEventNetData
            {
                EventKind = CoopSquadContractEventNetData.KindVisitPoi,
                SubType = 0,
                SectorId = Sector01Id,
                SectorRiskLevel = 1,
                PoiId = "poi_linden_apotheke",
                IsNight = false
            };
            CoopSquadContractEventNetData decodedEvt;
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(in netEvt);
                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out decodedEvt);
                }
            }
            Assert.That(decodedEvt.EventKind, Is.EqualTo(netEvt.EventKind));
            Assert.That(decodedEvt.SectorId, Is.EqualTo(netEvt.SectorId));
            Assert.That(decodedEvt.PoiId, Is.EqualTo(netEvt.PoiId));

            // 5. Simulate cooperative squad events on Host-authoritative coordinator (POI visit, zombie kills, raider kill, outpost chest)
            Assert.That(coord.NotifyPoiVisitedForTesting("poi_linden_apotheke"), Is.True);
            coord.RecordSquadZombieKill(EnemyArchetype.Walker);
            coord.RecordSquadZombieKill(EnemyArchetype.Runner);
            coord.RecordSquadZombieKill(EnemyArchetype.Walker);
            coord.RecordSquadRaiderKill(RaiderRole.Scout);
            coord.NotifyOutpostChestOpenedOnHost("house_linden_test", 3, isNight: false);
            yield return WaitFrames(2);

            ActiveContractObjectiveState medicVisitObj = coord.Session.Profile.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke");
            ActiveContractObjectiveState qmKillObj = coord.Session.Profile.FindActiveContract("contract_qm_01").FindObjective("obj_kill_zombies_s01");
            Assert.That(medicVisitObj.CurrentCount, Is.EqualTo(0), "VisitPoi must stay uncommitted on Profile until extraction.");
            Assert.That(qmKillObj.CurrentCount, Is.EqualTo(0), "Cumulative progress is committed at raid end.");

            // Check live tracker reflects pending extract for VisitPoi & live counts for kills/chest
            List<RaidContractTrackerEntry> liveEntries = coord.ContractTracker.GetRelevantTrackerEntries(Sector01Id, 1, 3);
            bool sawPendingVisit = false;
            bool sawLiveKills = false;
            for (int i = 0; i < liveEntries.Count; i++)
            {
                if (liveEntries[i].ContractId == "contract_medic_01" && liveEntries[i].IsPendingExtract && liveEntries[i].PendingExtractCount == 1)
                {
                    sawPendingVisit = true;
                }
                if (liveEntries[i].ContractId == "contract_qm_01" && liveEntries[i].ObjectiveId == "obj_kill_zombies_s01" && liveEntries[i].CurrentCount == 3)
                {
                    sawLiveKills = true;
                }
            }
            Assert.That(sawPendingVisit, Is.True, "Tracker must flag VisitPoi as pending extraction (PendingExtractCount == 1).");
            Assert.That(sawLiveKills, Is.True, "Tracker must reflect cumulative zombie kills live.");

            // Verify cooperative tracker accepts remote client kill/chest/POI events directly without kill stealing
            var remoteProfile = new PlayerProfileState(ItemsAndLoadoutsConfig.Default());
            remoteProfile.SetContractRotationState(ContractService.DeriveRotationSeed("CoopClient"), 0);
            ContractService.EnsureRepeatableOffersInitialized(remoteProfile, coord.ContractCatalog, SectorCatalogConfig.Default());
            remoteProfile.MarkStoryContractCompleted("contract_tech_01");
            remoteProfile.MarkStoryContractCompleted("contract_tech_02");
            remoteProfile.MarkStoryContractCompleted("contract_tech_03");
            Assert.That(ContractService.TryAcceptContract(remoteProfile, "contract_medic_01", coord.ContractCatalog).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(remoteProfile, "contract_qm_01", coord.ContractCatalog).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(remoteProfile, "contract_tech_04", coord.ContractCatalog).Succeeded, Is.True);
            RaidContractTracker clientTracker = RaidContractTracker.CreateForRaid(remoteProfile, coord.ContractCatalog);
            Assert.That(clientTracker.RecordZombieKill(EnemyArchetype.Walker, Sector01Id, 1, isNight: false), Is.GreaterThan(0));
            Assert.That(clientTracker.RecordOutpostChestOpened(Sector01Id, 1, isNight: false), Is.GreaterThan(0));
            Assert.That(clientTracker.RecordPoiVisited("poi_linden_apotheke", Sector01Id, 1, isNight: false), Is.GreaterThan(0));
            List<RaidContractProgressSummaryEntry> clientCommit = clientTracker.CommitRaidEnd(survived: true, Sector01Id, 1, isNight: false);
            Assert.That(clientCommit.Count, Is.GreaterThanOrEqualTo(3));

            // 6. Simulate DEATH on active raid -> VisitPoi (RequireExtract) resets with BEI TOD VERFALLEN, kills & outpost chest stay!
            Assert.That(coord.RequestCompleteDeath(RaidOutcome.Died), Is.True);
            yield return WaitFrames(2);

            Assert.That(summary.IsSummaryVisible, Is.True);
            Assert.That(summary.IsContractSummaryVisible, Is.True, "summary-contracts-panel must be visible after raid with contract activity.");
            Assert.That(summary.RenderedContractSummaryCount, Is.GreaterThanOrEqualTo(2));

            bool summaryShowsLost = false;
            List<Label> summaryLabels = summary.Root.Query<Label>().ToList();
            for (int i = 0; i < summaryLabels.Count; i++)
            {
                if (string.Equals(summaryLabels[i].text, "BEI TOD VERFALLEN", StringComparison.Ordinal))
                {
                    summaryShowsLost = true;
                    break;
                }
            }
            Assert.That(summaryShowsLost, Is.True, "Summary must mark RequireExtract VisitPoi as 'BEI TOD VERFALLEN' on death.");

            // Check persisted profile state: VisitPoi reset, cumulative kills & outpost chest preserved!
            ActiveContractState postDeathMedic = coord.Session.Profile.FindActiveContract("contract_medic_01");
            ActiveContractState postDeathQm = coord.Session.Profile.FindActiveContract("contract_qm_01");
            ActiveContractState postDeathTech = coord.Session.Profile.FindActiveContract("contract_tech_04");
            Assert.That(postDeathMedic.FindObjective("obj_visit_apotheke").CurrentCount, Is.EqualTo(0));
            Assert.That(postDeathMedic.FindObjective("obj_visit_apotheke").PendingExtractCount, Is.EqualTo(0));
            Assert.That(postDeathQm.FindObjective("obj_kill_zombies_s01").CurrentCount, Is.EqualTo(3), "Cumulative zombie kills must survive death.");
            Assert.That(postDeathTech.Objectives[0].CurrentCount, Is.EqualTo(1), "Outpost chest opening must survive death.");
        }

        [UnityTest]
        public IEnumerator Raid_Contracts_Extraction_CompletesVisitPoiAndExtract_AndRotatesRepeatables()
        {
            yield return LoadSceneAsync(HubBunkerScenePath, "Hub_Bunker");
            yield return WaitFrames(2);

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("ExfilContractTester");
            Assert.That(app.TryAcceptContract("contract_medic_01").Succeeded, Is.True);
            Assert.That(app.TryAcceptContract("contract_qm_01").Succeeded, Is.True);
            int rotationBefore = app.Session.Profile.ContractRotationCounter;

            Assert.That(app.SelectSector(Sector01Id), Is.True);
            Assert.That(app.DeployToSelectedSector(loadScene: false), Is.True);

            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return WaitFrames(4);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            HubOverlayController summary = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(summary, Is.Not.Null);

            Assert.That(coord.NotifyPoiVisitedForTesting("poi_linden_apotheke"), Is.True);
            for (int i = 0; i < 8; i++)
            {
                coord.RecordSquadZombieKill(EnemyArchetype.Walker);
            }

            Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            yield return WaitFrames(2);

            Assert.That(summary.IsContractSummaryVisible, Is.True);
            bool sawReadyInBunker = false;
            List<Label> summaryLabels = summary.Root.Query<Label>().ToList();
            for (int i = 0; i < summaryLabels.Count; i++)
            {
                if (string.Equals(summaryLabels[i].text, "ABGABEREIT IM BUNKER", StringComparison.Ordinal))
                {
                    sawReadyInBunker = true;
                    break;
                }
            }
            Assert.That(sawReadyInBunker, Is.True, "Summary must display 'ABGABEREIT IM BUNKER' when contracts complete on extraction.");

            Assert.That(ContractService.CanClaimContract(coord.Session.Profile, "contract_medic_01", coord.ContractCatalog, coord.Session.Config, out _, out _), Is.True);
            Assert.That(ContractService.CanClaimContract(coord.Session.Profile, "contract_qm_01", coord.ContractCatalog, coord.Session.Config, out _, out _), Is.True);
            Assert.That(coord.Session.Profile.ContractRotationCounter, Is.GreaterThan(rotationBefore), "Repeatable contract rotation counter must advance after extraction.");
        }

        [UnityTest]
        public IEnumerator CapturePaketBVisualVerificationScreenshots()
        {
#if UNITY_EDITOR
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "PaketB_Visuals");
            Directory.CreateDirectory(outDir);

            // --- HUB CAPTURES (01..04) ---
            yield return LoadSceneAsync(HubBunkerScenePath, "Hub_Bunker");
            yield return WaitFrames(3);

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("VisualVerify");
            app.SetGameplayShowContractTracker(true);

            PlayerProfileState p = app.Session.Profile;
            p.AddCredits(1200);
            p.AddTraderVolume(MedicTraderId, 380);
            p.AddTraderVolume(TechTraderId, 260);
            p.AddTraderVolume(QmTraderId, 190);
            p.MarkStoryContractCompleted("contract_tech_01");
            p.MarkStoryContractCompleted("contract_tech_02");
            p.MarkStoryContractCompleted("contract_tech_03");
            Assert.That(app.TryAcceptContract("contract_medic_01").Succeeded, Is.True);
            Assert.That(app.TryAcceptContract("contract_qm_01").Succeeded, Is.True);
            Assert.That(app.TryAcceptContract("contract_tech_04").Succeeded, Is.True);
            // Make contract_medic_01 appear ready-to-claim for rich visual state
            p.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke").CurrentCount = 1;

            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return WaitFrames(3);

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return WaitFrames(4);

            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return WaitFrames(2);
            ClickButton(ui.Root.Q<Button>("trader-mode-contracts-btn"));
            yield return WaitFrames(2);

            // 01: Medic contracts
            ClickButton(ui.Root.Q<Button>("trader-select-" + MedicTraderId));
            yield return WaitFrames(2);
            ClickButton(ui.Root.Q<Button>("contract-select-contract_medic_01"));
            yield return WaitFrames(3);
            yield return CapturePng(Path.Combine(outDir, "01_hub_traders_contracts_medic.png"));

            // 02: Tech contracts
            ClickButton(ui.Root.Q<Button>("trader-select-" + TechTraderId));
            yield return WaitFrames(2);
            ClickButton(ui.Root.Q<Button>("contract-select-contract_tech_04"));
            yield return WaitFrames(3);
            yield return CapturePng(Path.Combine(outDir, "02_hub_traders_contracts_tech.png"));

            // 03: Quartermaster contracts
            ClickButton(ui.Root.Q<Button>("trader-select-" + QmTraderId));
            yield return WaitFrames(2);
            ClickButton(ui.Root.Q<Button>("contract-select-contract_qm_01"));
            yield return WaitFrames(3);
            yield return CapturePng(Path.Combine(outDir, "03_hub_traders_contracts_qm.png"));

            // 04: Deploy tab sector pin dot + deploy-contracts-box (wait for 3D camera blend onto tactical map table)
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            yield return new WaitForSeconds(1.2f);
            ClickButton(ui.Root.Q<Button>("sector-pin-" + Sector01Id));
            yield return WaitFrames(4);
            yield return CapturePng(Path.Combine(outDir, "04_hub_deploy_sector_contracts.png"));

            // Reset contract_medic_01 progress before deploying to Map01 for live raid captures
            p.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke").CurrentCount = 0;
            Assert.That(app.SelectSector(Sector01Id), Is.True);
            Assert.That(app.DeployToSelectedSector(loadScene: false), Is.True);

            // --- RAID CAPTURES (05..07) ---
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return WaitFrames(5);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            // Aim player + compass straight at Linden-Apotheke so the amber POI marker is framed cleanly
            float poiBearing = 0f;
            if (coord.LargeMapRuntime != null &&
                coord.LargeMapRuntime.TryGetFixedPoiAnchor("poi_linden_apotheke", out FixedPoiWorldAnchor apothekeAnchor) &&
                coord.PlayerController != null)
            {
                Vector3 delta = apothekeAnchor.WorldPosition - coord.PlayerController.transform.position;
                poiBearing = Mathf.Repeat(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 360f);
                coord.PlayerController.transform.rotation = Quaternion.Euler(0f, poiBearing, 0f);
            }

            coord.RecordSquadZombieKill(EnemyArchetype.Walker);
            coord.RecordSquadZombieKill(EnemyArchetype.Runner);
            coord.RecordSquadZombieKill(EnemyArchetype.Walker);
            hud.SetHudPreferences(showControlsHint: false, showCompassStrip: true);
            hud.SetCompassHeading(poiBearing, poiBearing + 42f, poiBearing - 38f);
            yield return WaitFrames(4);

            // 05: Raid HUD tracker expanded + amber compass POI marker
            yield return CapturePng(Path.Combine(outDir, "05_raid_hud_tracker_and_compass.png"));

            // 06: Raid HUD tracker collapsed via [J]
            hud.ToggleContractTracker();
            yield return WaitFrames(3);
            yield return CapturePng(Path.Combine(outDir, "06_raid_hud_tracker_collapsed_j.png"));
            hud.ToggleContractTracker();

            // 07: Raid Summary with mixed contract progress (ABGABEREIT IM BUNKER + +3 (3/8))
            Assert.That(coord.NotifyPoiVisitedForTesting("poi_linden_apotheke"), Is.True);
            coord.NotifyOutpostChestOpenedOnHost("house_linden_visual", 3, isNight: false);
            Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            yield return WaitFrames(4);
            yield return CapturePng(Path.Combine(outDir, "07_raid_summary_contracts.png"));

            string[] expectedFiles =
            {
                "01_hub_traders_contracts_medic.png",
                "02_hub_traders_contracts_tech.png",
                "03_hub_traders_contracts_qm.png",
                "04_hub_deploy_sector_contracts.png",
                "05_raid_hud_tracker_and_compass.png",
                "06_raid_hud_tracker_collapsed_j.png",
                "07_raid_summary_contracts.png"
            };
            for (int i = 0; i < expectedFiles.Length; i++)
            {
                string fullPath = Path.Combine(outDir, expectedFiles[i]);
                Assert.That(File.Exists(fullPath), Is.True, $"Missing screenshot: {fullPath}");
                Assert.That(new FileInfo(fullPath).Length, Is.GreaterThan(0), $"Screenshot is empty: {fullPath}");
            }
#else
            yield return null;
#endif
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        private static IEnumerator CapturePng(string fullPath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            Assert.That(tex, Is.Not.Null, $"ScreenCapture returned null for {fullPath}");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }
    }
}
