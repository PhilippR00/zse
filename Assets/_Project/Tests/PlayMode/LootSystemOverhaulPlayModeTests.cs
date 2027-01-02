using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode verification suite for the Loot-System-Overhaul (Paket 2D):
    /// - Deterministic seed materialization across Map01 with real Prop_Loot_* meshes and zero illogical residential loot
    /// - Extraction search start/cancel/complete, popup card interactions (Backpack, SECURE cap guard, Reopen 0s, Take All, Empty)
    /// - Issue #155 3-point solid-wall LOS blocking on searchable containers (search + take + Co-op server validation)
    /// - Full 2-peer NGO Co-op seed parity, shared search state replication, atomic anti-dupe take & take-all replication
    /// </summary>
    [TestFixture]
    public sealed class LootSystemOverhaulPlayModeTests
    {
        private const string Map01SceneName = "Map01_Lindenstrasse";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();
        private string _tempSaveDir;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            ZseGameApp.DestroySingletonForTests();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;

            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                try
                {
                    Directory.Delete(_tempSaveDir, recursive: true);
                }
                catch
                {
                    // Ignore transient OS locks in temp directories.
                }
            }

            _tempSaveDir = null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator SeedMaterialization_TwoDifferentSeeds_ProduceDifferentContainersAndPositionsOnMap01()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(Map01SceneName, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            LargeMapWorldRuntime runtime = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(runtime, Is.Not.Null, "Map01_Lindenstrasse missing LargeMapWorldRuntime.");
            Assert.That(coord, Is.Not.Null, "Map01_Lindenstrasse missing RaidGameCoordinator.");
            Assert.That(runtime.SpawnOutdoorCrates, Is.False, "Random outdoor crates must stay disabled (Issue #61).");
            Assert.That(runtime.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60), "Expected >= 60 CandidateLootSlots on Map01.");

            var slotClassById = new Dictionary<int, LootBuildingClass>(runtime.CandidateLootSlots.Count);
            for (int i = 0; i < runtime.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot s = runtime.CandidateLootSlots[i];
                slotClassById[s.SlotId] = (LootBuildingClass)s.BuildingClass;
            }

            var looseClassById = new Dictionary<int, LootBuildingClass>(runtime.LooseItemAnchors.Count);
            for (int i = 0; i < runtime.LooseItemAnchors.Count; i++)
            {
                LooseWorldItemAnchor a = runtime.LooseItemAnchors[i];
                looseClassById[a.AnchorId] = (LootBuildingClass)a.BuildingClass;
            }

            // Seed 101
            int spawned101 = runtime.SpawnSeededWorldLoot(coord, explicitSeed: 101);
            yield return null;
            Assert.That(spawned101, Is.GreaterThan(20));
            Assert.That(runtime.ActiveSearchableContainerCount, Is.GreaterThan(20),
                "Seed 101 must materialize > 20 searchable containers on Map01.");

            var snapshot101 = CaptureAndAuditSpawnedWorldLoot(coord, slotClassById, looseClassById, "Seed101");

            // Seed 202
            int spawned202 = runtime.SpawnSeededWorldLoot(coord, explicitSeed: 202);
            yield return null;
            Assert.That(spawned202, Is.GreaterThan(20));
            Assert.That(runtime.ActiveSearchableContainerCount, Is.GreaterThan(20),
                "Seed 202 must materialize > 20 searchable containers on Map01.");

            var snapshot202 = CaptureAndAuditSpawnedWorldLoot(coord, slotClassById, looseClassById, "Seed202");

            int slotSetDiff = 0;
            int visualKindDiff = 0;
            int contentDiff = 0;

            foreach (var kv in snapshot202)
            {
                if (!snapshot101.TryGetValue(kv.Key, out var prev))
                {
                    slotSetDiff++;
                    continue;
                }

                if (prev.VisualKind != kv.Value.VisualKind)
                {
                    visualKindDiff++;
                }

                if (!string.Equals(prev.ItemSignature, kv.Value.ItemSignature, StringComparison.Ordinal))
                {
                    contentDiff++;
                }
            }

            foreach (var kv in snapshot101)
            {
                if (!snapshot202.ContainsKey(kv.Key))
                {
                    slotSetDiff++;
                }
            }

            Assert.That(slotSetDiff, Is.GreaterThan(0), "Seeds 101 vs 202 must activate different slot sets.");
            Assert.That(visualKindDiff + contentDiff, Is.GreaterThan(0), "Seeds 101 vs 202 must vary container visuals or contents.");
            Assert.That(contentDiff, Is.GreaterThan(0), "Seeds 101 vs 202 must vary container loot contents.");
        }

        [UnityTest]
        public IEnumerator ExtractionSearch_StartCancelCompletePopupTakeSecureTakeAllReopenAndEmpty()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(Map01SceneName, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.PlayerController, Is.Not.Null);
            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            // Disable nearby AI so search is not interrupted by downed/death during the UI flow test.
            DisableActiveEnemiesForIsolatedTest(coord);

            Vector3 startBodyPos = coord.PlayerController.transform.position;
            Vector3 startPos = coord.PlayerController.FootWorldPosition;
            Vector3 forward = coord.PlayerController.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();

            // Place a dedicated 3-item searchable container cleanly in front of player with unobstructed LOS.
            Vector3 containerPos = startPos + forward * 1.45f;
            LootContainerInteractable container = CreateTestSearchableContainer(
                slotId: 99001,
                displayLabel: "Test-Vorratsschrank",
                subtitleLabel: "Küche · Wohnhaus",
                position: containerPos,
                searchDurationSeconds: 0.8f,
                items: new[]
                {
                    new LootContainerSlotItem(0, "loot_canned_food", 2),
                    new LootContainerSlotItem(1, "med_bandage", 1),
                    new LootContainerSlotItem(2, "loot_water_bottle", 1)
                });
            coord.RegisterSeededSearchableContainer(container);
            coord.PlayerController.transform.LookAt(new Vector3(containerPos.x, coord.PlayerController.transform.position.y, containerPos.z));
            Physics.SyncTransforms();

            // Ensure overlay is initialized and wait for UI Toolkit reload callback.
            Assert.That(coord.LootContainerOverlay, Is.Not.Null, "Map01 must wire LootContainerOverlay on RaidGameCoordinator.");
            coord.LootContainerOverlay.EnsureVisualTreeBound();
            yield return null;
            yield return null;

            // 1. Prompt before search
            Assert.That(container.FormatInteractionPrompt(), Is.EqualTo("[E] Durchsuchen: Test-Vorratsschrank"));

            // 2. Start search -> move > 0.50m away -> must cancel cleanly
            Assert.That(coord.TryStartOrOpenSearchableContainer(container), Is.True);
            Assert.That(coord.LootSearchSession.IsActive, Is.True);
            Assert.That(coord.LootContainerOverlay.IsSearchBarVisible, Is.True);
            Assert.That(container.RuntimeState.IsSearched, Is.False);
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.False);

            coord.PlayerController.TeleportTo(startBodyPos + (forward * -0.65f), coord.PlayerController.transform.rotation);
            Physics.SyncTransforms();
            float cancelDeadline = Time.realtimeSinceStartup + 1.5f;
            while (coord.LootSearchSession.IsActive && Time.realtimeSinceStartup < cancelDeadline)
            {
                yield return null;
            }

            Assert.That(coord.LootSearchSession.IsActive, Is.False, "Moving > 0.50 m away must cancel active search.");
            Assert.That(container.RuntimeState.IsSearched, Is.False, "Cancelled search must not mark container searched.");
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.False, "Cancelled search must not open popup.");
            Assert.That(coord.LootContainerOverlay.IsSearchBarVisible, Is.False, "Cancelled search must hide progress bar.");

            // 3. Return to start position, start search again, stand still until completed
            coord.PlayerController.TeleportTo(startBodyPos, coord.PlayerController.transform.rotation);
            Physics.SyncTransforms();
            yield return null;

            Assert.That(coord.TryStartOrOpenSearchableContainer(container), Is.True);
            float completeDeadline = Time.realtimeSinceStartup + 2.5f;
            while (!container.RuntimeState.IsSearched && Time.realtimeSinceStartup < completeDeadline)
            {
                yield return null;
            }

            yield return null;
            Assert.That(container.RuntimeState.IsSearched, Is.True, "Holding still until duration completes must mark container searched.");
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.True, "Completing search must open LootContainerOverlay popup.");

            VisualElement overlayRoot = GetOverlayRoot(coord.LootContainerOverlay);
            Assert.That(overlayRoot, Is.Not.Null, "LootContainerOverlay UI Toolkit root must be bound.");
            VisualElement card0 = overlayRoot.Q("loot-item-card-0");
            VisualElement card1 = overlayRoot.Q("loot-item-card-1");
            VisualElement card2 = overlayRoot.Q("loot-item-card-2");
            Assert.That(card0, Is.Not.Null, "Expected loot-item-card-0.");
            Assert.That(card1, Is.Not.Null, "Expected loot-item-card-1.");
            Assert.That(card2, Is.Not.Null, "Expected loot-item-card-2.");
            Assert.That(overlayRoot.Q<Label>("loot-weight-label"), Is.Not.Null, "Expected weight label.");
            Label securePill = overlayRoot.Q<Label>("loot-secure-pill");
            Assert.That(securePill, Is.Not.Null, "Expected SCHUTZFACH pill.");
            Assert.That(securePill.text, Does.StartWith("SCHUTZFACH "));
            Assert.That(securePill.text, Does.Contain("/3"));
            Assert.That(securePill.text, Does.Not.Contain("SECURE"));
            Button secureBtn0 = overlayRoot.Q<Button>("loot-item-secure-btn-0");
            Assert.That(secureBtn0, Is.Not.Null, "Expected loot-item-secure-btn-0.");
            Assert.That(secureBtn0.text, Is.EqualTo("SCHUTZFACH"));
            Assert.That(secureBtn0.text, Does.Not.Contain("SECURE"));

            // 4. Click slot 0 -> lands in backpack, RemainingItemCount == 2, prompt updated
            int foodBefore = coord.Session.CurrentRaid.BackpackGrid.GetCount("loot_canned_food");
            DispatchClickEvent(card0);
            yield return null;

            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(foodBefore + 2),
                "Clicking loot-item-card-0 must move slot 0 (loot_canned_food x2) into Backpack.");
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(2));
            Assert.That(container.FormatInteractionPrompt(), Is.EqualTo("[E] Öffnen: Test-Vorratsschrank (2)"));

            // 5. Fill Secure container to 3/3 -> SECURE take must reject cleanly without backpack fallback
            InventoryGrid secGrid = coord.Session.CurrentRaid.SecureGrid;
            InventoryGrid bpGrid = coord.Session.CurrentRaid.BackpackGrid;
            int fillerAdded = 0;
            while (secGrid.EntryCount < secGrid.MaxEntries)
            {
                string fillerId = fillerAdded == 0 ? "loot_electronics" : (fillerAdded == 1 ? "loot_scrap_metal" : "loot_med_kit");
                Assert.That(secGrid.TryAutoAdd(fillerId, 1, coord.Session.Config), Is.True);
                fillerAdded++;
            }

            int bandageBpBefore = bpGrid.GetCount("med_bandage");
            int bandageSecBefore = secGrid.GetCount("med_bandage");
            Assert.That(coord.TryTakeContainerItemSlotLocal(container.ContainerSlotId, 1, toSecure: true), Is.False,
                "Full 3/3 SECURE container must reject SECURE take without silent backpack fallback.");
            Assert.That(bpGrid.GetCount("med_bandage"), Is.EqualTo(bandageBpBefore), "Rejected SECURE take must not fall back to backpack.");
            Assert.That(secGrid.GetCount("med_bandage"), Is.EqualTo(bandageSecBefore), "Rejected SECURE take must not alter secure grid.");
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(2), "Rejected SECURE take must retain slot 1 in container.");
            Assert.That(container.RuntimeState.Slots[1].IsTaken, Is.False);

            // Free 1 secure slot -> click SECURE button on slot 1 -> lands in SecureGrid
            string firstSecureInstId = secGrid.Placements[0].InstanceId;
            int firstSecureQty = secGrid.Placements[0].Quantity;
            Assert.That(secGrid.TryRemoveInstance(firstSecureInstId, firstSecureQty, out _), Is.True);
            coord.CloseLootContainerPopup();
            yield return null;

            // 6. Reopen same searched container -> must open immediately (0.0 s) without restarting search!
            Assert.That(coord.TryStartOrOpenSearchableContainer(container), Is.True);
            Assert.That(coord.LootSearchSession.IsActive, Is.False, "Already-searched container must reopen instantly without search timer.");
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.True);
            yield return null;

            Button secureBtn1 = overlayRoot.Q<Button>("loot-item-secure-btn-1");
            Assert.That(secureBtn1, Is.Not.Null, "Expected loot-item-secure-btn-1.");
            Assert.That(secureBtn1.text, Is.EqualTo("SCHUTZFACH"));
            Assert.That(secureBtn1.enabledSelf, Is.True, "SCHUTZFACH button must be enabled when Secure container has room.");
            DispatchSubmitEvent(secureBtn1);
            yield return null;

            Assert.That(secGrid.GetCount("med_bandage"), Is.EqualTo(bandageSecBefore + 1),
                "SECURE button on slot 1 must place med_bandage directly into SecureGrid.");
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(1));

            // 7. Take All -> last slot moves to backpack, container becomes empty, popup closes automatically
            int waterBefore = bpGrid.GetCount("loot_water_bottle");
            Button takeAllBtn = overlayRoot.Q<Button>("loot-popup-take-all-btn");
            Assert.That(takeAllBtn, Is.Not.Null, "Expected loot-popup-take-all-btn.");
            DispatchSubmitEvent(takeAllBtn);
            yield return null;

            Assert.That(bpGrid.GetCount("loot_water_bottle"), Is.EqualTo(waterBefore + 1));
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(0));
            Assert.That(container.IsFullyLooted, Is.True);
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.False, "Take All emptying the container must auto-close popup.");
            Assert.That(container.FormatInteractionPrompt(), Is.EqualTo("Test-Vorratsschrank (Leer)"));

            // 8. Reopen empty container -> displays calm empty state
            Assert.That(coord.TryStartOrOpenSearchableContainer(container), Is.True);
            Assert.That(coord.LootContainerOverlay.IsOpen, Is.True);
            yield return null;

            Label emptyState = overlayRoot.Q<Label>("loot-popup-empty-state");
            Assert.That(emptyState, Is.Not.Null, "Expected loot-popup-empty-state.");
            Assert.That(emptyState.ClassListContains("hidden"), Is.False, "Empty container popup must show loot-popup-empty-state.");
            Assert.That(emptyState.text, Does.Contain("Behälter ist leer"));
            Assert.That(emptyState.text, Does.Not.Contain("Container"));

            coord.CloseLootContainerPopup();
        }

        [UnityTest]
        public IEnumerator SearchableContainer_BlockedBySolidWall_RejectsLosSearchAndLoot_Issue155()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(Map01SceneName, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.PlayerController, Is.Not.Null);
            DisableActiveEnemiesForIsolatedTest(coord);

            Vector3 startPos = coord.PlayerController.FootWorldPosition;
            Vector3 forward = coord.PlayerController.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

            Vector3 containerPos = startPos + forward * 1.9f;
            LootContainerInteractable container = CreateTestSearchableContainer(
                slotId: 99002,
                displayLabel: "Wand-Test-Schrank",
                subtitleLabel: "Wachposten · Sicherheit",
                position: containerPos,
                searchDurationSeconds: 0.8f,
                items: new[] { new LootContainerSlotItem(0, "loot_med_kit", 1) });
            coord.RegisterSeededSearchableContainer(container);

            // Solid thick wall blocking 3-point LOS between player eye and container
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Issue155_SolidTestWall";
            _cleanupObjects.Add(wall);
            wall.transform.position = startPos + forward * 0.95f + Vector3.up * 1.4f;
            wall.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            wall.transform.localScale = new Vector3(4.0f, 3.5f, 0.35f);
            Physics.SyncTransforms();

            Vector3 eyePos = startPos + Vector3.up * 1.55f;
            Assert.That(container.HasLineOfSight(eyePos, coord.PlayerController.transform), Is.False,
                "Issue #155: Solid wall must block 3-point LOS to searchable container.");

            // Searching via TryLootNearestContainer must reject through the wall.
            Assert.That(coord.TryLootNearestContainer(), Is.False, "Must not interact with searchable container through solid wall.");
            Assert.That(coord.LootSearchSession.IsActive, Is.False);
            Assert.That(container.RuntimeState.IsSearched, Is.False);

            // Even if marked searched, taking items must still be blocked by wall LOS!
            container.RuntimeState.MarkSearched();
            Assert.That(coord.TryTakeContainerItemSlotLocal(container.ContainerSlotId, 0, toSecure: false), Is.False,
                "Issue #155: Taking single item through wall must be rejected.");
            Assert.That(coord.TryTakeAllContainerItemsLocal(container.ContainerSlotId), Is.False,
                "Issue #155: Take All through wall must be rejected.");
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(1));

            // Co-op server validation must also reject through the wall.
            Assert.That(coord.TryCompleteSearchContainerForClientOnHost(
                1234UL, container.ContainerSlotId, startPos, out _, out _), Is.False);
            Assert.That(coord.TryTakeContainerItemForClientOnHost(
                1234UL, container.ContainerSlotId, 0, false, startPos, out _, out _, out _, out _), Is.False);
            Assert.That(container.RuntimeState.RemainingItemCount, Is.EqualTo(1));

            // Sanity: move wall aside -> LOS becomes clear again
            wall.transform.position = startPos + right * 12f;
            Physics.SyncTransforms();
            Assert.That(container.HasLineOfSight(eyePos, coord.PlayerController.transform), Is.True,
                "Removing solid wall must restore LOS.");
        }

        [UnityTest]
        public IEnumerator CoopHostClient_ContainerSeedParitySharedSearchAndAtomicAntiDupe()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7891, ctx);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState hostClientState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostClientState, Is.Not.Null);
            Assert.That(ctx.HostCoordinator.LargeMapRuntime, Is.Not.Null);

            // 1. Verify Host & Client planner materialize identical container SlotIds / Positions / VisualKinds from the same RaidLootSeed
            int sharedSeed = ctx.HostCoordinator.LargeMapRuntime.ActiveWorldLootSeed;
            Assert.That(sharedSeed, Is.Not.EqualTo(0), "ActiveWorldLootSeed must be initialized.");
            bool isNight = ctx.HostCoordinator.LargeMapRuntime.ActiveWorldLootIsNight ?? false;

            IReadOnlyList<LootContainerInteractable> hostContainers = ctx.HostCoordinator.ActiveSearchableContainers;
            Assert.That(hostContainers.Count, Is.GreaterThan(20), "Host must materialize > 20 searchable containers on Map01.");

            LargeMapWorldRuntime runtime = ctx.HostCoordinator.LargeMapRuntime;
            var candidateSpecs = new List<LootCandidateSlotSpec>(runtime.CandidateLootSlots.Count);
            for (int i = 0; i < runtime.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot s = runtime.CandidateLootSlots[i];
                if (s.SlotId <= 0) continue;
                candidateSpecs.Add(new LootCandidateSlotSpec(
                    s.SlotId,
                    s.BuildingId ?? string.Empty,
                    (LootBuildingClass)s.BuildingClass,
                    (LootRoomType)s.RoomType,
                    new SimVector3(s.WorldPosition.x, s.WorldPosition.y, s.WorldPosition.z),
                    s.YawDegrees,
                    s.MaxFootprintWidth > 0f ? s.MaxFootprintWidth : 1.5f,
                    s.MaxFootprintDepth > 0f ? s.MaxFootprintDepth : 1.0f,
                    s.AllowedVisualKindsMask,
                    s.IsOutdoorCurated,
                    s.DisplayContextLabel ?? string.Empty,
                    s.AllowPrivateSafe));
            }

            List<PlannedContainerSpawn> clientPlanned = RaidLootContainerPlanner.PlanContainers(
                sharedSeed,
                runtime.SectorId,
                isNight,
                candidateSpecs,
                runtime.LoadLootSystemConfig());

            var clientPlannedBySlot = new Dictionary<int, PlannedContainerSpawn>(clientPlanned.Count);
            for (int i = 0; i < clientPlanned.Count; i++)
            {
                clientPlannedBySlot[clientPlanned[i].SlotId] = clientPlanned[i];
            }

            Assert.That(hostContainers.Count, Is.LessThanOrEqualTo(clientPlanned.Count),
                "Host must never materialize containers outside the deterministic RaidLootSeed plan.");
            Assert.That(hostContainers.Count, Is.GreaterThanOrEqualTo(Mathf.Max(20, clientPlanned.Count - 12)),
                "Host and Client planner must materialize matching searchable container sets from RaidLootSeed.");
            for (int i = 0; i < hostContainers.Count; i++)
            {
                LootContainerInteractable hc = hostContainers[i];
                Assert.That(clientPlannedBySlot.TryGetValue(hc.ContainerSlotId, out PlannedContainerSpawn cp), Is.True,
                    $"Unexpected SlotId {hc.ContainerSlotId} missing from client RaidLootSeed plan.");
                Assert.That(hc.VisualKind, Is.EqualTo(cp.VisualKind), $"VisualKind mismatch for slot {cp.SlotId}.");
                Assert.That(hc.transform.position.x, Is.EqualTo(cp.Position.X).Within(0.05f), $"X position mismatch for slot {cp.SlotId}.");
                Assert.That(hc.transform.position.z, Is.EqualTo(cp.Position.Z).Within(0.05f), $"Z position mismatch for slot {cp.SlotId}.");
            }

            // Pick a deterministic non-empty searchable container with >= 2 items and a clear unobstructed standing position.
            LootContainerInteractable targetContainer = null;
            PlannedContainerSpawn targetPlanned = null;
            Vector3 nearPos = Vector3.zero;
            for (int i = 0; i < hostContainers.Count; i++)
            {
                LootContainerInteractable c = hostContainers[i];
                if (c == null || c.RuntimeState == null || c.RuntimeState.RemainingItemCount < 2)
                {
                    continue;
                }

                for (int di = 0; di < 8; di++)
                {
                    float ang = di * (Mathf.PI * 0.25f);
                    Vector3 candidateStanding = c.transform.position + new Vector3(Mathf.Cos(ang) * 1.15f, 0f, Mathf.Sin(ang) * 1.15f);
                    Vector3 candidateEye = candidateStanding + Vector3.up * 1.52f;
                    if (c.HasLineOfSight(candidateEye, ignoredPlayerRoot: null))
                    {
                        targetContainer = c;
                        targetPlanned = clientPlannedBySlot[c.ContainerSlotId];
                        nearPos = candidateStanding;
                        break;
                    }
                }

                if (targetContainer != null)
                {
                    break;
                }
            }

            Assert.That(targetContainer, Is.Not.Null, "Expected at least one unobstructed searchable container with >= 2 items on Map01.");
            int slotId = targetContainer.ContainerSlotId;
            int initialItemCount = targetContainer.RuntimeState.RemainingItemCount;
            string slot0ItemId = targetContainer.RuntimeState.Slots[0].ItemId;
            int slot0Qty = targetContainer.RuntimeState.Slots[0].Quantity;

            // Register a SEPARATE mirror instance on ClientCoord so we genuinely prove snapshot state replication (no shared object shortcut).
            GameObject mirrorGo = new GameObject($"ClientMirrorContainer_{slotId}");
            _cleanupObjects.Add(mirrorGo);
            mirrorGo.transform.position = targetContainer.transform.position;
            LootContainerInteractable clientMirror = mirrorGo.AddComponent<LootContainerInteractable>();
            clientMirror.ConfigureSeededContainer(targetPlanned, highlightRenderer: null);
            ctx.ClientCoord.RegisterSeededSearchableContainer(clientMirror);
            Assert.That(clientMirror.RuntimeState.IsSearched, Is.False);

            // Position Client safely right next to the container with clear LOS and sync authoritative server pose
            ctx.ClientController.TeleportTo(nearPos + (Vector3.up * 1.08f), Quaternion.identity);
            ctx.HostNetAuth.ApplyValidatedClientPoseOnServer(clientId, nearPos, 0f, true, true, "CoopLootClient");
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, nearPos.x, nearPos.y, nearPos.z);
            Physics.SyncTransforms();

            // 2. Client completes search via RequestClientCompleteSearchContainerServerRpc -> Host validates, sets IsSearched & replicates to Client mirror
            ctx.ClientNetAuth.RequestClientCompleteSearchContainerServerRpc(slotId, nearPos);
            yield return PumpUntil(ctx, () => targetContainer.RuntimeState.IsSearched && clientMirror.RuntimeState.IsSearched, 3.5f);
            Assert.That(targetContainer.RuntimeState.IsSearched, Is.True,
                "Client search completion RPC must mark container searched on Host.");
            Assert.That(clientMirror.RuntimeState.IsSearched, Is.True,
                "Searched state must replicate from Host to Client mirror container.");

            // 3. Atomic Anti-Dupe: fire TWO simultaneous take requests for the exact same (slotId, itemSlotIndex = 0)
            int clientBpSlot0Before = hostClientState.Loadout.BackpackGrid.GetCount(slot0ItemId);
            int hostBpSlot0Before = ctx.HostCoordinator.Session.CurrentRaid.BackpackGrid.GetCount(slot0ItemId);

            bool okClientRpcRace = ctx.HostCoordinator.TryTakeContainerItemForClientOnHost(
                clientId, slotId, 0, false, nearPos,
                out LootContainerSlotItem _, out byte _, out _, out _);
            bool okHostRace = ctx.HostCoordinator.TryTakeContainerItemSlotLocal(slotId, 0, toSecure: false);

            int totalWins = (okClientRpcRace ? 1 : 0) + (okHostRace ? 1 : 0);
            Assert.That(totalWins, Is.EqualTo(1),
                "Atomic anti-dupe: Two simultaneous takes on (slotId, 0) must produce EXACTLY 1 winner.");

            // Fire duplicate ServerRpc for slot 0 from Client -> must grant 0 extra items
            ctx.ClientNetAuth.RequestClientTakeContainerItemServerRpc(slotId, 0, false, nearPos);
            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return PumpUntil(ctx, () => (clientMirror.RuntimeState.TakenMask & 1) != 0, 2.5f);

            int gainedClient = hostClientState.Loadout.BackpackGrid.GetCount(slot0ItemId) - clientBpSlot0Before;
            int gainedHost = ctx.HostCoordinator.Session.CurrentRaid.BackpackGrid.GetCount(slot0ItemId) - hostBpSlot0Before;
            Assert.That(gainedClient + gainedHost, Is.EqualTo(slot0Qty),
                $"Atomic anti-dupe: Expected exactly {slot0Qty} total units of '{slot0ItemId}', got client={gainedClient} + host={gainedHost}.");
            Assert.That(targetContainer.RuntimeState.RemainingItemCount, Is.EqualTo(initialItemCount - 1));
            Assert.That(clientMirror.RuntimeState.TakenMask, Is.EqualTo(targetContainer.RuntimeState.TakenMask),
                "Replicated TakenMask must match identically between Host and Client mirror.");

            // 4. Take All remaining items via RequestClientTakeAllContainerItemsServerRpc -> replicates IsFullyLooted
            var remainingIds = new List<(string id, int qty)>();
            for (int i = 0; i < targetContainer.RuntimeState.Slots.Count; i++)
            {
                LootContainerSlotItem slot = targetContainer.RuntimeState.Slots[i];
                if (!slot.IsTaken)
                {
                    remainingIds.Add((slot.ItemId, slot.Quantity));
                }
            }

            Assert.That(remainingIds.Count, Is.GreaterThanOrEqualTo(1));
            var beforeTakeAll = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < remainingIds.Count; i++)
            {
                string id = remainingIds[i].id;
                beforeTakeAll[id] = hostClientState.Loadout.BackpackGrid.GetCount(id);
            }

            ctx.ClientNetAuth.RequestClientTakeAllContainerItemsServerRpc(slotId, nearPos);
            yield return PumpUntil(ctx, () => targetContainer.IsFullyLooted && clientMirror.IsFullyLooted, 3.5f);

            Assert.That(targetContainer.IsFullyLooted, Is.True,
                "RequestClientTakeAllContainerItemsServerRpc must empty container and mark IsFullyLooted.");
            Assert.That(clientMirror.IsFullyLooted, Is.True,
                "IsFullyLooted state must replicate to Client mirror container.");
            Assert.That(clientMirror.RuntimeState.TakenMask, Is.EqualTo(targetContainer.RuntimeState.TakenMask));
            Assert.That(targetContainer.RuntimeState.RemainingItemCount, Is.EqualTo(0));

            for (int i = 0; i < remainingIds.Count; i++)
            {
                string id = remainingIds[i].id;
                Assert.That(hostClientState.Loadout.BackpackGrid.GetCount(id), Is.GreaterThanOrEqualTo(beforeTakeAll[id] + remainingIds[i].qty),
                    $"Participant inventory must receive remaining item '{id}' from TakeAll RPC.");
            }

            // Replicated container snapshot includes our container with IsSearched=true and exact TakenMask
            var snapEntries = new List<CoopContainerStateNetEntry>();
            ctx.HostCoordinator.FillReplicatedContainerStates(snapEntries);
            bool foundSnap = false;
            for (int i = 0; i < snapEntries.Count; i++)
            {
                if (snapEntries[i].SlotId == slotId)
                {
                    foundSnap = true;
                    Assert.That(snapEntries[i].IsSearched, Is.True);
                    Assert.That(snapEntries[i].TakenMask, Is.EqualTo(targetContainer.RuntimeState.TakenMask));
                    break;
                }
            }

            Assert.That(foundSnap, Is.True, "Host FillReplicatedContainerStates must emit searched/looted container state.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        private readonly struct SeededContainerSnapshot
        {
            public readonly LootContainerVisualKind VisualKind;
            public readonly Vector3 Position;
            public readonly string ItemSignature;

            public SeededContainerSnapshot(LootContainerVisualKind kind, Vector3 pos, string itemSig)
            {
                VisualKind = kind;
                Position = pos;
                ItemSignature = itemSig;
            }
        }

        private static Dictionary<int, SeededContainerSnapshot> CaptureAndAuditSpawnedWorldLoot(
            RaidGameCoordinator coord,
            Dictionary<int, LootBuildingClass> slotClassById,
            Dictionary<int, LootBuildingClass> looseClassById,
            string label)
        {
            var result = new Dictionary<int, SeededContainerSnapshot>();
            IReadOnlyList<LootContainerInteractable> containers = coord.ActiveSearchableContainers;

            for (int i = 0; i < containers.Count; i++)
            {
                LootContainerInteractable c = containers[i];
                Assert.That(c, Is.Not.Null, $"{label}: Null searchable container at index {i}.");

                MeshFilter mf = c.GetComponentInChildren<MeshFilter>(includeInactive: false);
                Assert.That(mf != null && mf.sharedMesh != null, Is.True,
                    $"{label}: Container '{c.name}' missing real Prop_Loot_* MeshFilter.");
                Assert.That(mf.sharedMesh.name, Is.Not.EqualTo("Cube"),
                    $"{label}: Container '{c.name}' must not use PrimitiveType.Cube fallback.");

                if (slotClassById.TryGetValue(c.ContainerSlotId, out LootBuildingClass bClass))
                {
                    Assert.That(LootSystemConfig.IsVisualKindForbiddenInBuildingClass(c.VisualKind, bClass), Is.False,
                        $"{label}: Forbidden container {c.VisualKind} spawned in {bClass} slot {c.ContainerSlotId}.");
                }

                var itemParts = new List<string>(3);
                if (c.RuntimeState != null && c.RuntimeState.Slots != null)
                {
                    for (int si = 0; si < c.RuntimeState.Slots.Count; si++)
                    {
                        LootContainerSlotItem item = c.RuntimeState.Slots[si];
                        itemParts.Add($"{item.ItemId}:{item.Quantity}");
                    }
                }

                result[c.ContainerSlotId] = new SeededContainerSnapshot(
                    c.VisualKind,
                    c.transform.position,
                    string.Join(",", itemParts));
            }

            // Audit loose 3D items in Residential zones: 0 firearms, 0 weapon mods, 0 med_antidote
            IReadOnlyList<LootContainerInteractable> looseItems = coord.WorldSeedLootContainers;
            for (int i = 0; i < looseItems.Count; i++)
            {
                LootContainerInteractable lci = looseItems[i];
                if (lci == null || lci.IsSearchableContainer)
                {
                    continue;
                }

                if (looseClassById.TryGetValue(lci.WorldLootSlotId, out LootBuildingClass bClass) &&
                    bClass == LootBuildingClass.Residential)
                {
                    string itemId = lci.ItemId ?? string.Empty;
                    Assert.That(itemId.StartsWith("gun_", StringComparison.Ordinal), Is.False,
                        $"{label}: Loose residential item must not be firearm '{itemId}' (slot {lci.WorldLootSlotId}).");
                    Assert.That(itemId.StartsWith("mod_", StringComparison.Ordinal), Is.False,
                        $"{label}: Loose residential item must not be weapon mod '{itemId}' (slot {lci.WorldLootSlotId}).");
                    Assert.That(itemId, Is.Not.EqualTo("med_antidote"),
                        $"{label}: Loose residential item must not be med_antidote (slot {lci.WorldLootSlotId}).");
                }
            }

            return result;
        }

        private LootContainerInteractable CreateTestSearchableContainer(
            int slotId,
            string displayLabel,
            string subtitleLabel,
            Vector3 position,
            float searchDurationSeconds,
            LootContainerSlotItem[] items)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"TestSearchableContainer_{slotId}";
            _cleanupObjects.Add(go);
            go.transform.position = position + Vector3.up * 0.45f;
            go.transform.localScale = new Vector3(0.65f, 0.9f, 0.5f);

            LootContainerInteractable lci = go.AddComponent<LootContainerInteractable>();
            var planned = new PlannedContainerSpawn(
                slotId,
                "test_building",
                LootBuildingClass.Residential,
                LootRoomType.KitchenPantry,
                LootContainerVisualKind.KitchenPantry,
                LootContainerSizeClass.Small,
                displayLabel,
                subtitleLabel,
                new SimVector3(position.x, position.y, position.z),
                0f,
                searchDurationSeconds,
                isOutdoorCurated: false,
                items);
            lci.ConfigureSeededContainer(planned, go.GetComponent<Renderer>());
            return lci;
        }

        private static void DisableActiveEnemiesForIsolatedTest(RaidGameCoordinator coord)
        {
            if (coord == null) return;
            for (int i = 0; i < coord.ActiveZombies.Count; i++)
            {
                if (coord.ActiveZombies[i] != null) coord.ActiveZombies[i].gameObject.SetActive(false);
            }

            for (int i = 0; i < coord.ActiveRaiders.Count; i++)
            {
                if (coord.ActiveRaiders[i] != null) coord.ActiveRaiders[i].gameObject.SetActive(false);
            }
        }

        private static VisualElement GetOverlayRoot(LootContainerOverlayController overlay)
        {
            FieldInfo fi = typeof(LootContainerOverlayController).GetField("_root", BindingFlags.Instance | BindingFlags.NonPublic);
            return fi != null ? fi.GetValue(overlay) as VisualElement : null;
        }

        private static void DispatchClickEvent(VisualElement target)
        {
            Assert.That(target, Is.Not.Null, "Cannot dispatch ClickEvent to null target.");
            using var evt = ClickEvent.GetPooled();
            evt.target = target;
            target.SendEvent(evt);
        }

        private static void DispatchSubmitEvent(VisualElement target)
        {
            Assert.That(target, Is.Not.Null, "Cannot dispatch NavigationSubmitEvent to null target.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = target;
            target.SendEvent(evt);
        }

        private sealed class TwoPeerContext
        {
            public RaidGameCoordinator HostCoordinator;
            public RaidAuthorityNetworkState HostNetAuth;
            public NetworkManager HostNm;
            public RaidGameCoordinator ClientCoord;
            public RaidAuthorityNetworkState ClientNetAuth;
            public NetworkManager ClientNm;
            public ThirdPersonCapsuleController ClientController;
        }

        private IEnumerator SetupTwoPeerCoopSession(ushort testPort, TwoPeerContext context)
        {
#if UNITY_EDITOR
            ZseGameApp.DestroySingletonForTests();
            yield return null;

            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            DisableActiveEnemiesForIsolatedTest(hostCoordinator);

            NetworkManager[] existingNms = UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) UnityEngine.Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) UnityEngine.Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            PanelSettings panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            VisualTreeAsset hudUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);

            var hostNmGo = new GameObject($"LootOverhaul_HostNm_{testPort}");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig { NetworkTransport = hostUtp, EnableSceneManagement = false };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = UnityEngine.Object.Instantiate(raidCorePrefab);
            hostNetGo.name = $"LootOverhaul_HostAuth_{testPort}";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            GameObject clientPlayerGo = UnityEngine.Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = $"LootOverhaul_ClientRig_{testPort}";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            GameObject clientHudGo = new GameObject($"LootOverhaul_ClientHud_{testPort}");
            clientHudGo.SetActive(false);
            _cleanupObjects.Add(clientHudGo);
            PanelRenderer clientHudPanel = clientHudGo.AddComponent<PanelRenderer>();
            clientHudPanel.panelSettings = panelSettings;
            clientHudPanel.visualTreeAsset = hudUxml;
            RaidHudController clientHud = clientHudGo.AddComponent<RaidHudController>();
            clientHudGo.SetActive(true);
            yield return null;

            var clientNmGo = new GameObject($"LootOverhaul_ClientNm_{testPort}");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float deadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }

                    if (clientNetAuth != null) break;
                }

                yield return null;
            }

            Assert.That(clientNetAuth, Is.Not.Null);
            _cleanupObjects.Add(clientNetAuth.gameObject);
            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, clientHud, null);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            context.HostCoordinator = hostCoordinator;
            context.HostNetAuth = hostNetAuth;
            context.HostNm = hostNm;
            context.ClientCoord = clientCoord;
            context.ClientNetAuth = clientNetAuth;
            context.ClientNm = clientNm;
            context.ClientController = clientController;

            yield return PumpUntil(context, () =>
                clientNetAuth.ClientHasAppliedSquadSpawn &&
                clientCoord.HasAppliedClientRaidInit &&
                hostCoordinator.ParticipantSystem.GetParticipant(clientNm.LocalClientId) != null &&
                hostNetAuth.ActiveRemoteAvatars.Count >= 1, 4.0f);
#else
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Capture_LootOverhaul_1080pScreenshots()
        {
            const string flagPath = "Temp/zse_capture_loot_overhaul.flag";
            if (!File.Exists(flagPath))
            {
                yield break;
            }

            string outDir = Path.GetFullPath("Temp/LootOverhaulVerify");
            Directory.CreateDirectory(outDir);

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(Map01SceneName, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.LargeMapRuntime, Is.Not.Null);
            DisableActiveEnemiesForIsolatedTest(coord);

            // Materialize deterministic daytime residential containers on Map01.
            coord.LargeMapRuntime.SpawnSeededWorldLoot(coord, explicitSeed: 424242, explicitIsNight: false);
            yield return null;
            yield return null;

            // Find a real materialized residential everyday container (prefer one of the 4 new everyday kinds: Fridge/Dresser/WoodShelf/DuffelBag)
            // with an unobstructed indoor camera vantage ~1.85m in front of its face.
            LootContainerInteractable heroContainer = null;
            Vector3 vantageBodyPos = Vector3.zero;
            Quaternion vantageRot = Quaternion.identity;
            IReadOnlyList<LootContainerInteractable> containers = coord.ActiveSearchableContainers;
            for (int pass = 0; pass < 2 && heroContainer == null; pass++)
            {
                for (int i = 0; i < containers.Count; i++)
                {
                    LootContainerInteractable c = containers[i];
                    if (c == null || c.RuntimeState == null) continue;
                    bool isNewKind = c.VisualKind == LootContainerVisualKind.Fridge ||
                                     c.VisualKind == LootContainerVisualKind.Dresser ||
                                     c.VisualKind == LootContainerVisualKind.WoodShelf ||
                                     c.VisualKind == LootContainerVisualKind.DuffelBag;
                    if (pass == 0 && !isNewKind) continue;
                    if (c.ContainerSubtitle.IndexOf("Wohnhaus", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    Vector3 fwd = c.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                    fwd.Normalize();

                    float[] dists = { 2.0f, 1.65f, 2.35f };
                    float[] angles = { 0f, 25f, -25f, 45f, -45f };
                    for (int di = 0; di < dists.Length && heroContainer == null; di++)
                    {
                        for (int ai = 0; ai < angles.Length && heroContainer == null; ai++)
                        {
                            Vector3 dir = Quaternion.Euler(0f, angles[ai], 0f) * fwd;
                            Vector3 candFoot = c.transform.position + dir * dists[di];
                            Vector3 candEye = candFoot + Vector3.up * 1.50f;
                            if (!Physics.CheckSphere(candFoot + Vector3.up * 0.9f, 0.34f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                                c.HasLineOfSight(candEye, ignoredPlayerRoot: null))
                            {
                                heroContainer = c;
                                vantageBodyPos = candFoot + Vector3.up * 1.08f;
                                Vector3 look = (c.transform.position + Vector3.up * 0.85f) - candEye;
                                look.y = 0f;
                                vantageRot = Quaternion.LookRotation(look.normalized, Vector3.up);
                            }
                        }
                    }
                }
            }

            Assert.That(heroContainer, Is.Not.Null, "Expected an unobstructed residential everyday container on Map01.");

            // Place the player inside the residential room looking right at the real container.
            coord.PlayerController.TeleportTo(vantageBodyPos, vantageRot);
            Physics.SyncTransforms();

            // Add a soft local fill light just for clear interior readability during capture if the room is shadowed.
            var fillLightGo = new GameObject("_TempCaptureInteriorFill");
            _cleanupObjects.Add(fillLightGo);
            fillLightGo.transform.position = vantageBodyPos + Vector3.up * 0.65f;
            Light fillLight = fillLightGo.AddComponent<Light>();
            fillLight.type = LightType.Point;
            fillLight.range = 8f;
            fillLight.intensity = 1.6f;
            fillLight.color = new Color(1.0f, 0.96f, 0.90f);

            // Also ensure a 3-item state for the popup showcase on our real hero container so all 3 slots, icons, kg, CR & SECURE buttons are visible!
            var showcasePlan = new PlannedContainerSpawn(
                heroContainer.ContainerSlotId,
                "res_showcase",
                LootBuildingClass.Residential,
                LootRoomType.LivingBedroomHall,
                heroContainer.VisualKind,
                LootSystemConfig.GetSizeClass(heroContainer.VisualKind),
                heroContainer.ContainerLabel,
                heroContainer.ContainerSubtitle,
                new SimVector3(heroContainer.transform.position.x, heroContainer.transform.position.y, heroContainer.transform.position.z),
                heroContainer.transform.eulerAngles.y,
                LootSystemConfig.GetSearchDurationSeconds(heroContainer.VisualKind),
                isOutdoorCurated: false,
                new[]
                {
                    new LootContainerSlotItem(0, "loot_canned_food", 2),
                    new LootContainerSlotItem(1, "med_bandage", 2),
                    new LootContainerSlotItem(2, "loot_electronics", 1)
                });
            heroContainer.ConfigureSeededContainer(showcasePlan, heroContainer.HighlightRenderer);

            coord.LootContainerOverlay.EnsureVisualTreeBound();
            yield return null;
            yield return null;
            yield return new WaitForSecondsRealtime(0.4f);

            // Shot 1: Residential interior with real everyday container + context HUD prompt "[E] Durchsuchen: ..."
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "01_residential_interior.png"));
            yield return null;
            yield return new WaitForSecondsRealtime(0.35f);

            // Shot 2: Active Extraction Search Progress HUD (~62% progress)
            coord.LootContainerOverlay.ShowSearchProgress(heroContainer.ContainerLabel, 0.62f, 0.53f);
            yield return null;
            yield return new WaitForSecondsRealtime(0.35f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "02_search_progress_hud.png"));
            yield return null;
            yield return new WaitForSecondsRealtime(0.35f);

            // Shot 3: Completed search -> open sleek right-docked Container UI Popup with 3 items, weight bar & Secure pill
            coord.LootContainerOverlay.HideSearchProgress();
            heroContainer.RuntimeState.MarkSearched();
            coord.TryStartOrOpenSearchableContainer(heroContainer);
            yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, "03_container_popup_ui.png"));
            yield return null;
            yield return new WaitForSecondsRealtime(0.5f);

            coord.CloseLootContainerPopup();
        }

        private static IEnumerator PumpUntil(TwoPeerContext ctx, Func<bool> predicate, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                ctx.ClientCoord.ForceClientHudSyncTick();
                if (predicate()) yield break;
                yield return null;
            }
        }
    }
}
