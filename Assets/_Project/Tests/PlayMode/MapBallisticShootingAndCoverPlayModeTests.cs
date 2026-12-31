using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Deterministic PlayMode ballistic shooting, cover, X-ray, fence/hedge/rail permeability,
    /// tree trunk radius, interior furniture/loot clearance, and code-parity QA suite across
    /// all 6 Raid maps (Map01–Map06) plus Hub_Bunker.
    /// Each scene is loaded exactly once per test to avoid DX12 TDR and keep runs fast.
    /// Uses a dynamic MovementOnly layer lookup so the same suite works cleanly as both
    /// baseline diagnostic and post-fix verification gate.
    /// </summary>
    [TestFixture]
    public sealed class MapBallisticShootingAndCoverPlayModeTests
    {
        private const float PlayerCapsuleRadius = 0.38f;
        private const int MaxVehiclesPerMap = 25;
        private const int TargetDoorsPerMap = 24;
        private const int TargetWindowsPerMap = 24;
        private const int MaxDoorsPerMap = 40;
        private const int MaxWindowsPerMap = 40;
        private const int MaxFencesPerMap = 20;
        private const int MaxMetalWallsPerMap = 15;
        private const int MaxHedgesPerMap = 20;
        private const int MaxDoorLeavesPerMap = 10;
        private const int MaxTreesPerMap = 20;
        private const int MaxFurniturePerMap = 20;
        private const int MaxLootPerMap = 15;
        private const int MaxFailuresShown = 50;

        private const float MinOverHoodClearanceMeters = 0.15f;
        private const float PreferredOverHoodClearanceMeters = 0.20f;
        private const float MinWindshieldClearanceMeters = 0.15f;
        private const float WindowWallProbeHalfSpan = 0.45f;
        private const float WindowHeightScanStart = 0.80f;
        private const float WindowHeightScanStep = 0.20f;
        private const float WindowHeightTopMargin = 0.25f;
        private static readonly float[] WindowLateralOffsets = { 0f, -0.32f, 0.32f };
        private static readonly float[] TwoCellPortalLateralOffsets = { 0f, -0.40f, 0.40f };
        private static readonly float[] SingleDoorLateralOffsets = { 0f };
        private const float TreeTrunkProbeHeightMeters = 1.35f;
        private const float TreeMissSideOffsetMeters = 0.12f;
        private const float BridgeRailShotHeightAboveDeck = 1.15f;

        private readonly RaycastHit[] _rayBuffer = new RaycastHit[64];
        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly List<GameObject> _tempObjects = new List<GameObject>();
        private Scene _createdParityScene;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();

            if (_createdParityScene.IsValid() && _createdParityScene.isLoaded && SceneManager.sceneCount > 1)
            {
                AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(_createdParityScene);
                while (unloadOp != null && !unloadOp.isDone)
                {
                    yield return null;
                }
            }

            _createdParityScene = default;
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01_Lindenstrasse_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map01_Lindenstrasse", "sector_01_lindenstrasse");
        }

        [UnityTest]
        public IEnumerator Map02_Altstadt_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map02_Altstadt", "sector_02_altstadt");
        }

        [UnityTest]
        public IEnumerator Map03_Klaerwerk_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map03_Klaerwerk", "sector_03_klaerwerk");
        }

        [UnityTest]
        public IEnumerator Map04_Klinik_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map04_Klinik", "sector_04_klinik");
        }

        [UnityTest]
        public IEnumerator Map05_Bahnhof_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map05_Bahnhof", "sector_05_bahnhof");
        }

        [UnityTest]
        public IEnumerator Map06_Chemiepark_BallisticShootingAndCover()
        {
            yield return RunRaidMapBallisticAudit("Map06_Chemiepark", "sector_06_chemiepark");
        }

        [UnityTest]
        public IEnumerator Hub_Bunker_BallisticAndSurfaceSanity()
        {
            yield return LoadSceneSingle("Hub_Bunker");
            Physics.SyncTransforms();

            var failures = new List<string>();
            if (Camera.main == null)
            {
                failures.Add("[Hub_Bunker] [Camera] Camera.main is null.");
            }

            HubBunkerLiveStageController liveStage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();
            if (liveStage == null)
            {
                failures.Add("[Hub_Bunker] [Scene] Missing HubBunkerLiveStageController.");
            }

            GameObject envBunker = GameObject.Find("BunkerDiorama/Env_HubBunker");
            if (envBunker == null)
            {
                failures.Add("[Hub_Bunker] [Scene] Missing 'BunkerDiorama/Env_HubBunker'.");
            }

            Collider[] colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude);
            int solidCount = 0;
            int invalidSurfaceCount = 0;
            int rayHits = 0;
            int ballisticMask = ZsePhysicsLayers.BallisticRaycastMask;

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || !col.enabled || col.isTrigger)
                {
                    continue;
                }

                solidCount++;
                CombatSurfaceType surf = CombatSurfaceClassifier.Classify(col, col.bounds.center);
                if (surf == CombatSurfaceType.None || surf == CombatSurfaceType.Flesh)
                {
                    invalidSurfaceCount++;
                    failures.Add(
                        $"[Hub_Bunker] [Surface] Collider '{GetPath(col.transform)}' classified as unexpected surface '{surf}'.");
                }

                if (rayHits < 12)
                {
                    Vector3 center = col.bounds.center;
                    Vector3 origin = center + Vector3.up * (col.bounds.extents.y + 0.5f);
                    if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, col.bounds.size.y + 1.0f, ballisticMask, QueryTriggerInteraction.Ignore))
                    {
                        CombatSurfaceType hitSurf = CombatSurfaceClassifier.Classify(hit.collider, hit.point);
                        if (hitSurf == CombatSurfaceType.None || hitSurf == CombatSurfaceType.Flesh)
                        {
                            failures.Add(
                                $"[Hub_Bunker] [Surface] Ray hit '{GetPath(hit.collider.transform)}' returned '{hitSurf}'.");
                        }

                        rayHits++;
                    }
                }
            }

            int movLayer = LayerMask.NameToLayer(ZsePhysicsLayers.MovementOnlyLayerName);
            TestContext.Out.WriteLine(
                $"[Hub_Bunker] Ballistic sanity: solidColliders={solidCount}, rayHits={rayHits}, " +
                $"invalidSurfaces={invalidSurfaceCount}, movementOnlyLayer={movLayer}, liveStage={(liveStage != null)}.");

            LogAssert.NoUnexpectedReceived();

            if (failures.Count > 0)
            {
                Assert.Fail(FormatFailures("Hub_Bunker", failures, null));
            }
        }

        [UnityTest]
        public IEnumerator BallisticCodeParity_PlayerHostRaiderMeleeAndSurfaceClassifier()
        {
            Scene previousActive = SceneManager.GetActiveScene();
            _createdParityScene = SceneManager.CreateScene("BallisticCodeParityTestScene");
            SceneManager.SetActiveScene(_createdParityScene);
            yield return null;

            var failures = new List<string>();
            int movementOnlyLayer = LayerMask.NameToLayer(ZsePhysicsLayers.MovementOnlyLayerName);
            Assert.That(
                movementOnlyLayer,
                Is.EqualTo(ZsePhysicsLayers.MovementOnlyLayer),
                "[Parity] [Layer] 'MovementOnly' physics layer must be registered at ZsePhysicsLayers.MovementOnlyLayer (8).");

            Vector3 basePos = new Vector3(0f, 500f, 0f);
            int fenceLayer = ZsePhysicsLayers.MovementOnlyLayer;

            // Lane 0 (X = 0): MovementOnly fence at Z = 2.0, solid Default concrete backstop wall at Z = 6.0
            GameObject fenceLane0 = CreateBoxObject(
                "Parity_Fence_MovementOnly",
                basePos + new Vector3(0f, 1.3f, 2.0f),
                new Vector3(5.0f, 2.6f, 0.25f),
                fenceLayer);
            GameObject backstopLane0 = CreateBoxObject(
                "ConcreteWall_Backstop_Lane0",
                basePos + new Vector3(0f, 1.6f, 6.0f),
                new Vector3(6.0f, 3.2f, 0.40f),
                0);

            // Lane 1 (X = 12): Solid Default concrete wall at Z = 2.5 (0-X-Ray check), target space behind at Z = 5.0
            GameObject solidWallLane1 = CreateBoxObject(
                "ConcreteWall_Solid_Lane1",
                basePos + new Vector3(12f, 1.6f, 2.5f),
                new Vector3(6.0f, 3.2f, 0.40f),
                0);

            Physics.SyncTransforms();

            // 1. Validate ballistic raycast mask contract against MovementOnly vs Default wall
            int ballisticMask = ZsePhysicsLayers.BallisticRaycastMask;
            bool hitFenceOnBallistic = Physics.Raycast(
                basePos + new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                out RaycastHit maskHit0,
                10f,
                ballisticMask,
                QueryTriggerInteraction.Ignore);
            if (!hitFenceOnBallistic || maskHit0.collider == null || maskHit0.collider.gameObject != backstopLane0)
            {
                failures.Add(
                    $"[Parity] [BallisticMask] Expected ray through MovementOnly fence to hit '{backstopLane0.name}', " +
                    $"hit='{(hitFenceOnBallistic && maskHit0.collider != null ? maskHit0.collider.name : "<none>")}'.");
            }

            bool fenceBlocksMovement = Physics.CheckCapsule(
                basePos + new Vector3(0f, 0.45f, 2.0f),
                basePos + new Vector3(0f, 1.45f, 2.0f),
                PlayerCapsuleRadius,
                ZsePhysicsLayers.MovementAndGroundMask,
                QueryTriggerInteraction.Ignore);
            if (!fenceBlocksMovement)
            {
                failures.Add(
                    $"[Parity] [MovementMask] MovementOnly fence '{fenceLane0.name}' did NOT block player capsule on MovementAndGroundMask.");
            }

            // 2. PlayerCombatBridge.HasMeleeLineOfSight
            var losBuffer = new RaycastHit[32];
            bool meleeThroughFence = PlayerCombatBridge.HasMeleeLineOfSight(
                basePos + new Vector3(0f, 1.4f, 0f),
                basePos + new Vector3(0f, 1.4f, 3.8f),
                ignoredAttackerRoot: null,
                ignoredTarget: null,
                hitBuffer: losBuffer);
            if (!meleeThroughFence)
            {
                failures.Add(
                    "[Parity] [PlayerMeleeLOS] PlayerCombatBridge.HasMeleeLineOfSight was BLOCKED by MovementOnly fence.");
            }

            bool meleeThroughSolidWall = PlayerCombatBridge.HasMeleeLineOfSight(
                basePos + new Vector3(12f, 1.4f, 0f),
                basePos + new Vector3(12f, 1.4f, 4.5f),
                ignoredAttackerRoot: null,
                ignoredTarget: null,
                hitBuffer: losBuffer);
            if (meleeThroughSolidWall)
            {
                failures.Add(
                    "[Parity] [PlayerMeleeLOS] X-RAY: PlayerCombatBridge.HasMeleeLineOfSight passed through solid Default concrete wall.");
            }

            // 3. PlayerCombatBridge Firearm shot (ResolveFirearmHit via RequestAttack)
            var playerGo = new GameObject("Parity_PlayerCombatBridge");
            _tempObjects.Add(playerGo);
            playerGo.transform.position = basePos;
            PlayerCombatBridge combat = playerGo.AddComponent<PlayerCombatBridge>();
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_dmr_sks", WeaponAttachmentFlags.None, totalAmmo: 20, switchToFirearm: true);
            combat.CompleteWeaponDrawImmediately();
            combat.TickLocomotionAndTimers(2.0, isMoving: false, wantsSprint: false);

            AttackAttemptResult lane0Shot = combat.RequestAttack(Vector3.forward);
            if (!lane0Shot.Succeeded)
            {
                failures.Add($"[Parity] [PlayerFirearm] Lane 0 RequestAttack failed: {lane0Shot.FailureReason}.");
            }
            else if (combat.LastImpactPoint.z < 4.5f)
            {
                failures.Add(
                    $"[Parity] [PlayerFirearm] Lane 0 shot stopped early at z={combat.LastImpactPoint.z:F2} (local rel to basePos) " +
                    $"instead of passing MovementOnly fence (z=2.0) to hit backstop wall (z=6.0).");
            }

            playerGo.transform.position = basePos + new Vector3(12f, 0f, 0f);
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, isMoving: false, wantsSprint: false);
            AttackAttemptResult lane1Shot = combat.RequestAttack(Vector3.forward);
            if (!lane1Shot.Succeeded)
            {
                failures.Add($"[Parity] [PlayerFirearm] Lane 1 RequestAttack failed: {lane1Shot.FailureReason}.");
            }
            else if (combat.LastImpactPoint.z > 3.2f)
            {
                failures.Add(
                    $"[Parity] [PlayerFirearm] X-RAY: Lane 1 shot passed through solid Default wall (z=2.5), impact z={combat.LastImpactPoint.z:F2}.");
            }

            // 4. RaidGameCoordinator.TryRaycastWorldIgnoringPlayers (Co-op host raycast parity)
            var coordGo = new GameObject("Parity_RaidGameCoordinator");
            _tempObjects.Add(coordGo);
            RaidGameCoordinator coord = coordGo.AddComponent<RaidGameCoordinator>();
            MethodInfo hostRayMethod = typeof(RaidGameCoordinator).GetMethod(
                "TryRaycastWorldIgnoringPlayers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (hostRayMethod == null)
            {
                failures.Add("[Parity] [HostRaycast] Could not find RaidGameCoordinator.TryRaycastWorldIgnoringPlayers via reflection.");
            }
            else
            {
                object[] hostArgs0 = { basePos + new Vector3(0f, 1.6f, 0f), Vector3.forward, 10.0f, default(RaycastHit) };
                bool hostHit0 = (bool)hostRayMethod.Invoke(coord, hostArgs0);
                RaycastHit hostClosest0 = (RaycastHit)hostArgs0[3];
                if (!hostHit0 || hostClosest0.collider == null || hostClosest0.collider.gameObject != backstopLane0)
                {
                    failures.Add(
                        $"[Parity] [HostRaycast] Lane 0 expected hit on '{backstopLane0.name}' past MovementOnly fence, " +
                        $"got='{(hostHit0 && hostClosest0.collider != null ? hostClosest0.collider.name : "<none>")}'.");
                }

                object[] hostArgs1 = { basePos + new Vector3(12f, 1.6f, 0f), Vector3.forward, 10.0f, default(RaycastHit) };
                bool hostHit1 = (bool)hostRayMethod.Invoke(coord, hostArgs1);
                RaycastHit hostClosest1 = (RaycastHit)hostArgs1[3];
                if (!hostHit1 || hostClosest1.collider == null || hostClosest1.collider.gameObject != solidWallLane1)
                {
                    failures.Add(
                        $"[Parity] [HostRaycast] X-RAY: Lane 1 expected hit on '{solidWallLane1.name}', " +
                        $"got='{(hostHit1 && hostClosest1.collider != null ? hostClosest1.collider.name : "<none>")}'.");
                }
            }

            // 5. RaiderEnemyController (LOS + MeleePath + TryRaycastNearestNonSelf)
            // Keep inactive while adding NavMeshAgent to prevent "no valid NavMesh" warning.
            var raiderGo = new GameObject("Parity_RaiderEnemyController");
            _tempObjects.Add(raiderGo);
            raiderGo.SetActive(false);
            raiderGo.transform.position = basePos;
            var flashlightAnchor = new GameObject("Anchor_Flashlight");
            flashlightAnchor.transform.SetParent(raiderGo.transform, false);
            NavMeshAgent raiderAgent = raiderGo.AddComponent<NavMeshAgent>();
            raiderAgent.enabled = false;
            RaiderEnemyController raider = raiderGo.AddComponent<RaiderEnemyController>();
            raider.enabled = false;
            raiderGo.SetActive(true);

            bool raiderLosLane0 = raider.CheckLineOfSight(basePos, basePos + new Vector3(0f, 0f, 4.0f), null, 1.0f);
            if (!raiderLosLane0)
            {
                failures.Add("[Parity] [RaiderLOS] CheckLineOfSight was BLOCKED by MovementOnly fence on Lane 0.");
            }

            bool raiderMeleeLane0 = raider.HasUnobstructedMeleePath(basePos, basePos + new Vector3(0f, 0f, 4.0f), null);
            if (!raiderMeleeLane0)
            {
                failures.Add("[Parity] [RaiderMeleePath] HasUnobstructedMeleePath was BLOCKED by MovementOnly fence on Lane 0.");
            }

            bool raiderLosLane1 = raider.CheckLineOfSight(
                basePos + new Vector3(12f, 0f, 0f),
                basePos + new Vector3(12f, 0f, 4.5f),
                null,
                1.0f);
            if (raiderLosLane1)
            {
                failures.Add("[Parity] [RaiderLOS] X-RAY: CheckLineOfSight passed through solid Default concrete wall on Lane 1.");
            }

            MethodInfo raiderRayMethod = typeof(RaiderEnemyController).GetMethod(
                "TryRaycastNearestNonSelf",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (raiderRayMethod == null)
            {
                failures.Add("[Parity] [RaiderRaycast] Could not find RaiderEnemyController.TryRaycastNearestNonSelf via reflection.");
            }
            else
            {
                object[] rArgs0 = { basePos + new Vector3(0f, 1.52f, 0f), Vector3.forward, 10.0f, default(RaycastHit) };
                bool rHit0 = (bool)raiderRayMethod.Invoke(raider, rArgs0);
                RaycastHit rClosest0 = (RaycastHit)rArgs0[3];
                if (!rHit0 || rClosest0.collider == null || rClosest0.collider.gameObject != backstopLane0)
                {
                    failures.Add(
                        $"[Parity] [RaiderRaycast] Lane 0 expected hit on '{backstopLane0.name}' past MovementOnly fence, " +
                        $"got='{(rHit0 && rClosest0.collider != null ? rClosest0.collider.name : "<none>")}'.");
                }

                object[] rArgs1 = { basePos + new Vector3(12f, 1.52f, 0f), Vector3.forward, 10.0f, default(RaycastHit) };
                bool rHit1 = (bool)raiderRayMethod.Invoke(raider, rArgs1);
                RaycastHit rClosest1 = (RaycastHit)rArgs1[3];
                if (!rHit1 || rClosest1.collider == null || rClosest1.collider.gameObject != solidWallLane1)
                {
                    failures.Add(
                        $"[Parity] [RaiderRaycast] X-RAY: Lane 1 expected hit on '{solidWallLane1.name}', " +
                        $"got='{(rHit1 && rClosest1.collider != null ? rClosest1.collider.name : "<none>")}'.");
                }
            }

            // 6. CombatSurfaceClassifier.Classify for Root BoxCollider AND Child MeshCollider
            Shader testShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            Material matCarMetal = CreateTempMaterial("Mat_Vehicle_CarMetal_Test", testShader);
            Material matWoodPlank = CreateTempMaterial("Mat_Wood_Plank_Test", testShader);
            Material matConcrete = CreateTempMaterial("Mat_Concrete_Wall_Test", testShader);
            try
            {
                // Case A: Root BoxCollider on vehicle root whose material sits on a child MeshRenderer
                var vehRoot = new GameObject("Prop_Veh_Hatchback_ParityTest");
                _tempObjects.Add(vehRoot);
                vehRoot.transform.position = basePos + new Vector3(30f, 0f, 0f);
                BoxCollider vehRootBox = vehRoot.AddComponent<BoxCollider>();
                GameObject vehChildVis = GameObject.CreatePrimitive(PrimitiveType.Cube);
                vehChildVis.name = "BodyMesh";
                vehChildVis.transform.SetParent(vehRoot.transform, false);
                UnityEngine.Object.DestroyImmediate(vehChildVis.GetComponent<Collider>());
                vehChildVis.GetComponent<MeshRenderer>().sharedMaterial = matCarMetal;

                CombatSurfaceType vehRootSurf = CombatSurfaceClassifier.Classify(vehRootBox, vehRoot.transform.position);
                if (vehRootSurf != CombatSurfaceType.Metal)
                {
                    failures.Add(
                        $"[Parity] [SurfaceClassifier] Root BoxCollider '{vehRoot.name}' with child '{matCarMetal.name}' " +
                        $"expected Metal, got '{vehRootSurf}'.");
                }

                // Case B: Child MeshCollider with wood material on child
                var crateRoot = new GameObject("Prop_Crate_ParityTest");
                _tempObjects.Add(crateRoot);
                crateRoot.transform.position = basePos + new Vector3(34f, 0f, 0f);
                GameObject crateChild = GameObject.CreatePrimitive(PrimitiveType.Cube);
                crateChild.name = "Mesh_01";
                crateChild.transform.SetParent(crateRoot.transform, false);
                UnityEngine.Object.DestroyImmediate(crateChild.GetComponent<Collider>());
                crateChild.GetComponent<MeshRenderer>().sharedMaterial = matWoodPlank;
                MeshCollider crateMeshCol = crateChild.AddComponent<MeshCollider>();
                crateMeshCol.sharedMesh = crateChild.GetComponent<MeshFilter>().sharedMesh;

                CombatSurfaceType crateSurf = CombatSurfaceClassifier.Classify(crateMeshCol, crateChild.transform.position);
                if (crateSurf != CombatSurfaceType.Wood)
                {
                    failures.Add(
                        $"[Parity] [SurfaceClassifier] Child MeshCollider '{crateRoot.name}/{crateChild.name}' with '{matWoodPlank.name}' " +
                        $"expected Wood, got '{crateSurf}'.");
                }

                // Case C: Child MeshCollider WITHOUT Renderer on child, material on sibling/parent
                var wallRoot = new GameObject("Structure_ParityTest");
                _tempObjects.Add(wallRoot);
                wallRoot.transform.position = basePos + new Vector3(38f, 0f, 0f);
                GameObject wallVis = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wallVis.name = "Visual";
                wallVis.transform.SetParent(wallRoot.transform, false);
                UnityEngine.Object.DestroyImmediate(wallVis.GetComponent<Collider>());
                wallVis.GetComponent<MeshRenderer>().sharedMaterial = matConcrete;
                var wallColGo = new GameObject("ColliderMesh");
                wallColGo.transform.SetParent(wallRoot.transform, false);
                MeshCollider wallMeshCol = wallColGo.AddComponent<MeshCollider>();
                wallMeshCol.sharedMesh = wallVis.GetComponent<MeshFilter>().sharedMesh;

                CombatSurfaceType wallSurf = CombatSurfaceClassifier.Classify(wallMeshCol, wallColGo.transform.position);
                if (wallSurf != CombatSurfaceType.ConcreteAsphalt)
                {
                    failures.Add(
                        $"[Parity] [SurfaceClassifier] Child MeshCollider '{wallRoot.name}/{wallColGo.name}' with sibling '{matConcrete.name}' " +
                        $"expected ConcreteAsphalt, got '{wallSurf}'.");
                }

                // Case D: TerrainCollider -> DirtFoliage
                var terrainGo = new GameObject("Parity_Terrain");
                _tempObjects.Add(terrainGo);
                terrainGo.transform.position = basePos + new Vector3(60f, -10f, 0f);
                var terrainData = new TerrainData { size = new Vector3(10f, 2f, 10f) };
                try
                {
                    TerrainCollider terrainCol = terrainGo.AddComponent<TerrainCollider>();
                    terrainCol.terrainData = terrainData;

                    CombatSurfaceType terrainSurf = CombatSurfaceClassifier.Classify(terrainCol, terrainGo.transform.position);
                    if (terrainSurf != CombatSurfaceType.DirtFoliage)
                    {
                        failures.Add(
                            $"[Parity] [SurfaceClassifier] TerrainCollider expected DirtFoliage, got '{terrainSurf}'.");
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(terrainData);
                }
            }
            finally
            {
                if (matCarMetal != null) UnityEngine.Object.DestroyImmediate(matCarMetal);
                if (matWoodPlank != null) UnityEngine.Object.DestroyImmediate(matWoodPlank);
                if (matConcrete != null) UnityEngine.Object.DestroyImmediate(matConcrete);
            }

            if (previousActive.IsValid() && previousActive.isLoaded)
            {
                SceneManager.SetActiveScene(previousActive);
            }

            TestContext.Out.WriteLine(
                $"[Parity] movementOnlyLayer={movementOnlyLayer}, failures={failures.Count}.");

            LogAssert.NoUnexpectedReceived();

            if (failures.Count > 0)
            {
                Assert.Fail(FormatFailures("BallisticCodeParity", failures, null));
            }
        }

        private IEnumerator RunRaidMapBallisticAudit(string sceneName, string sectorId)
        {
            yield return LoadSceneSingle(sceneName);
            Physics.SyncTransforms();

            int ballisticMask = ZsePhysicsLayers.BallisticRaycastMask;
            int movLayer = LayerMask.NameToLayer(ZsePhysicsLayers.MovementOnlyLayerName);
            var failures = new List<string>();
            var stats = new MapAuditStats();

            Transform[] allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);

            AuditVehicles(sceneName, allTransforms, ballisticMask, failures, stats);
            AuditDoorsAndWindows(sceneName, sectorId, ballisticMask, failures, stats);
            AuditDoorLeaves(sceneName, allTransforms, ballisticMask, failures, stats);
            AuditFencesHedgesAndBridgeRails(sceneName, allTransforms, ballisticMask, failures, stats);
            AuditTrees(sceneName, allTransforms, ballisticMask, failures, stats);
            AuditFurnitureAndLoot(sceneName, allTransforms, ballisticMask, failures, stats);

            TestContext.Out.WriteLine(
                $"[{sceneName}] movementOnlyLayer={movLayer} | " +
                $"vehicles={stats.VehiclesTested} (types={stats.VehicleTypesCovered}, hoodRays={stats.VehicleHoodRays}, nonMetal={stats.VehicleNonMetalSurfaces}) | " +
                $"doors={stats.DoorsTested} (v6={stats.V6DoorsTested}), doorLeaves={stats.DoorLeavesTested}, windows={stats.WindowsTested} (v6={stats.V6WindowsTested}), adjWalls={stats.AdjacentWallsTested} | " +
                $"fences={stats.FencesTested}, metalWalls={stats.MetalWallsTested}, hedges={stats.HedgesTested}, bridgeRails={stats.BridgeRailsTested} | " +
                $"trees={stats.TreesTested} (skipped={stats.TreesSkipped}) | " +
                $"furniture={stats.FurnitureTested}, loot={stats.LootTested} | " +
                $"failures={failures.Count}.");

            if (failures.Count > 0)
            {
                Assert.Fail(FormatFailures(sceneName, failures, stats));
            }
        }

        #region Check 1: Vehicles

        private void AuditVehicles(
            string sceneName,
            Transform[] allTransforms,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            var candidates = FindVehicleRoots(allTransforms);
            var buckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidates.Count; i++)
            {
                Transform t = candidates[i];
                string typeKey = ClassifyVehicleTypeKey(t.name);
                if (!buckets.TryGetValue(typeKey, out List<Transform> list))
                {
                    list = new List<Transform>();
                    buckets[typeKey] = list;
                }

                list.Add(t);
            }

            stats.VehicleTypesCovered = buckets.Count;
            List<Transform> sampled = RoundRobinSample(buckets, MaxVehiclesPerMap);

            for (int i = 0; i < sampled.Count; i++)
            {
                Transform veh = sampled[i];
                string typeKey = ClassifyVehicleTypeKey(veh.name);
                string path = GetPath(veh);

                List<MeshFilter> meshFilters = CollectVisibleSolidMeshFilters(veh, includeGlass: true);
                if (meshFilters.Count == 0)
                {
                    continue;
                }

                GameObject proxyRoot = BuildVisualProxyRoot($"__Proxy_Veh_{i}", meshFilters, out List<MeshCollider> proxyCols);
                try
                {
                    Physics.SyncTransforms();
                    if (!TryComputeLocalAxisBounds(veh, meshFilters, out Vector3 localCenter, out Vector3 localSize))
                    {
                        continue;
                    }

                    bool longIsZ = localSize.z >= localSize.x;
                    float scaleY = Mathf.Max(0.01f, Mathf.Abs(veh.lossyScale.y));
                    float scaleLong = Mathf.Max(0.01f, Mathf.Abs(longIsZ ? veh.lossyScale.z : veh.lossyScale.x));
                    float scaleCross = Mathf.Max(0.01f, Mathf.Abs(longIsZ ? veh.lossyScale.x : veh.lossyScale.z));
                    float halfLong = (longIsZ ? localSize.z : localSize.x) * 0.5f;
                    float halfCross = (longIsZ ? localSize.x : localSize.z) * 0.5f;
                    float minY = localCenter.y - localSize.y * 0.5f;
                    float maxY = localCenter.y + localSize.y * 0.5f;
                    float totalHeight = localSize.y * scaleY;
                    if (totalHeight < 0.85f || halfLong * scaleLong < 1.0f)
                    {
                        continue;
                    }

                    stats.VehiclesTested++;

                    // Build 2D longitudinal silhouette profile via raycasts against visual-only MeshCollider proxies
                    const int slices = 24;
                    const int rows = 20;
                    var sliceMaxY = new float[slices];
                    var sliceMinY = new float[slices];
                    var sliceHasHit = new bool[slices];
                    var sliceLongPos = new float[slices];

                    float globalMinY = float.MaxValue;
                    float globalMaxY = float.MinValue;
                    float crossSpan = halfCross + (1.0f / scaleCross);

                    for (int s = 0; s < slices; s++)
                    {
                        float t = (s + 0.5f) / slices;
                        float edgeInset = 0.08f / scaleLong;
                        float l = Mathf.Lerp(-halfLong + edgeInset, halfLong - edgeInset, t);
                        sliceLongPos[s] = l;
                        float sMin = float.MaxValue;
                        float sMax = float.MinValue;
                        bool anyHit = false;

                        for (int r = 0; r < rows; r++)
                        {
                            float ty = (r + 0.5f) / rows;
                            float y = Mathf.Lerp(minY + (0.06f / scaleY), maxY - (0.03f / scaleY), ty);
                            Vector3 lpA = MakeLocalPoint(localCenter, longIsZ, l, -crossSpan, y);
                            Vector3 lpB = MakeLocalPoint(localCenter, longIsZ, l, crossSpan, y);
                            Vector3 wpA = veh.TransformPoint(lpA);
                            Vector3 wpB = veh.TransformPoint(lpB);

                            if (RaycastProxies(proxyCols, wpA, wpB, out _) || RaycastProxies(proxyCols, wpB, wpA, out _))
                            {
                                anyHit = true;
                                if (y < sMin) sMin = y;
                                if (y > sMax) sMax = y;
                                if (y < globalMinY) globalMinY = y;
                                if (y > globalMaxY) globalMaxY = y;
                            }
                        }

                        sliceHasHit[s] = anyHit;
                        sliceMinY[s] = sMin;
                        sliceMaxY[s] = sMax;
                    }

                    if ((globalMaxY - globalMinY) * scaleY <= 0.5f)
                    {
                        continue;
                    }

                    float realHeight = globalMaxY - globalMinY;

                    // 1a. Solid-body 0-X-Ray check (cabin/door/engine core)
                    int bestBodySlice = -1;
                    float bestBodyScore = float.MinValue;
                    for (int s = 2; s < slices - 2; s++)
                    {
                        if (!sliceHasHit[s] || sliceMaxY[s] < globalMinY + realHeight * 0.78f)
                        {
                            continue;
                        }

                        int neighborHits = (sliceHasHit[s - 1] ? 1 : 0) + (sliceHasHit[s + 1] ? 1 : 0);
                        float score = neighborHits * 10f - Mathf.Abs(sliceLongPos[s]);
                        if (score > bestBodyScore)
                        {
                            bestBodyScore = score;
                            bestBodySlice = s;
                        }
                    }

                    if (bestBodySlice >= 0)
                    {
                        float bodyY = Mathf.Lerp(sliceMinY[bestBodySlice], sliceMaxY[bestBodySlice], 0.55f);
                        Vector3 wpA = veh.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[bestBodySlice], -crossSpan, bodyY));
                        Vector3 wpB = veh.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[bestBodySlice], crossSpan, bodyY));
                        if (RaycastProxies(proxyCols, wpA, wpB, out RaycastHit visEntry))
                        {
                            Vector3 rayDir = (wpB - wpA).normalized;
                            Vector3 testStart = visEntry.point - rayDir * 0.45f;
                            float testLen = Vector3.Distance(testStart, wpB);
                            if (TryRaycastSubtree(testStart, rayDir, testLen, veh, ballisticMask, out RaycastHit solidHit))
                            {
                                CombatSurfaceType surf = CombatSurfaceClassifier.Classify(solidHit.collider, solidHit.point);
                                if (surf != CombatSurfaceType.Metal)
                                {
                                    stats.VehicleNonMetalSurfaces++;
                                    stats.AddFailureCategory("Vehicle_Surface");
                                    failures.Add(
                                        $"[{sceneName}] [Vehicle_Surface] {typeKey} '{path}' collider '{GetPath(solidHit.collider.transform)}' " +
                                        $"({solidHit.collider.GetType().Name}) expected CombatSurfaceType.Metal, got '{surf}'.");
                                }
                            }
                            else
                            {
                                stats.AddFailureCategory("Vehicle_SolidBody");
                                failures.Add(
                                    $"[{sceneName}] [Vehicle_SolidBody] X-RAY: {typeKey} '{path}' solid core ray " +
                                    $"@ localY={bodyY:F2}, localL={sliceLongPos[bestBodySlice]:F2} passed through vehicle without stopping.");
                            }
                        }
                    }

                    // 1b. Over-hood / over-trunk / over-pickup-bed check (upper 35% band, >=0.15m above metal & >=0.15m from cabin/windshield)
                    float upperBandMinY = globalMinY + realHeight * 0.65f;
                    int bestHoodSlice = -1;
                    float bestHoodShotY = 0f;
                    float bestHoodClearance = float.MinValue;
                    float minOverHoodLocal = MinOverHoodClearanceMeters / scaleY;
                    float prefOverHoodLocal = PreferredOverHoodClearanceMeters / scaleY;
                    float roofInsetLocal = 0.10f / scaleY;
                    float windshieldMinLocal = (MinWindshieldClearanceMeters + 0.08f) / scaleLong;

                    for (int s = 0; s < slices; s++)
                    {
                        if (!sliceHasHit[s])
                        {
                            continue;
                        }

                        // Lower end must be clearly below the cabin roof line
                        if (sliceMaxY[s] > globalMinY + realHeight * 0.72f)
                        {
                            continue;
                        }

                        float candidateY = Mathf.Max(sliceMaxY[s] + prefOverHoodLocal, upperBandMinY);
                        if (candidateY > globalMaxY - roofInsetLocal)
                        {
                            continue;
                        }

                        if (candidateY < sliceMaxY[s] + minOverHoodLocal)
                        {
                            continue;
                        }

                        // Ensure horizontal distance to any cabin/windshield slice reaching near candidateY is >= 0.23m (> 0.15m world)
                        float minDistToTall = float.MaxValue;
                        bool hasTallCabin = false;
                        for (int j = 0; j < slices; j++)
                        {
                            if (!sliceHasHit[j]) continue;
                            if (sliceMaxY[j] >= globalMinY + realHeight * 0.80f)
                            {
                                hasTallCabin = true;
                            }

                            if (sliceMaxY[j] >= candidateY - (0.16f / scaleY))
                            {
                                float d = Mathf.Abs(sliceLongPos[j] - sliceLongPos[s]);
                                if (d < minDistToTall) minDistToTall = d;
                            }
                        }

                        if (!hasTallCabin || minDistToTall < windshieldMinLocal)
                        {
                            continue;
                        }

                        // Verify 0 visual hits with safety margin around candidate ray
                        if (!IsVisualRayBandClear(veh, proxyCols, localCenter, longIsZ, sliceLongPos[s], candidateY, crossSpan, 0.08f / scaleY, 0.10f / scaleLong))
                        {
                            continue;
                        }

                        float score = (minDistToTall * scaleLong) + ((globalMaxY - sliceMaxY[s]) * scaleY * 0.5f);
                        if (score > bestHoodClearance)
                        {
                            bestHoodClearance = score;
                            bestHoodSlice = s;
                            bestHoodShotY = candidateY;
                        }
                    }

                    if (bestHoodSlice >= 0)
                    {
                        stats.VehicleHoodRays++;
                        Vector3 wpA = veh.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[bestHoodSlice], -crossSpan, bestHoodShotY));
                        Vector3 wpB = veh.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[bestHoodSlice], crossSpan, bestHoodShotY));
                        Vector3 rayDir = (wpB - wpA).normalized;
                        float rayLen = Vector3.Distance(wpA, wpB);

                        if (TryRaycastSubtree(wpA, rayDir, rayLen, veh, ballisticMask, out RaycastHit airHit))
                        {
                            stats.AddFailureCategory("Vehicle_OverHood");
                            failures.Add(
                                $"[{sceneName}] [Vehicle_OverHood] {typeKey} '{path}' blocked in open air above hood/trunk/bed " +
                                $"@ localL={sliceLongPos[bestHoodSlice]:F2}, localY={bestHoodShotY:F2} (meshTop={sliceMaxY[bestHoodSlice]:F2}, roofTop={globalMaxY:F2}) " +
                                $"by '{GetPath(airHit.collider.transform)}' ({airHit.collider.GetType().Name}) at {Fmt(airHit.point)}.");
                        }
                    }
                }
                finally
                {
                    if (proxyRoot != null)
                    {
                        UnityEngine.Object.DestroyImmediate(proxyRoot);
                    }
                }
            }
        }

        private static List<Transform> FindVehicleRoots(Transform[] allTransforms)
        {
            var matches = new List<Transform>();
            var matchSet = new HashSet<Transform>();
            Array.Sort(allTransforms, CompareTransformsByPath);

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || !IsVehicleName(t.name) || HasAncestorInSet(t, matchSet))
                {
                    continue;
                }

                if (t.GetComponentInChildren<Collider>(false) == null ||
                    t.GetComponentInChildren<MeshFilter>(false) == null)
                {
                    continue;
                }

                if (!TryComputeRendererBounds(t, out Bounds b))
                {
                    continue;
                }

                float maxH = Mathf.Max(b.size.x, b.size.z);
                float minH = Mathf.Min(b.size.x, b.size.z);
                if (maxH < 2.2f || maxH > 18.0f || minH < 0.9f || b.size.y < 0.85f || b.size.y > 5.8f)
                {
                    continue;
                }

                matchSet.Add(t);
                matches.Add(t);
            }

            return matches;
        }

        private static bool IsVehicleName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            if (ContainsIgnoreCase(name, "BusStop") ||
                ContainsIgnoreCase(name, "PoliceTape") ||
                ContainsIgnoreCase(name, "TruckSign") ||
                ContainsIgnoreCase(name, "CarWash") ||
                ContainsIgnoreCase(name, "Carport") ||
                ContainsIgnoreCase(name, "ParkingLot") ||
                ContainsIgnoreCase(name, "Driveway_") ||
                ContainsIgnoreCase(name, "Wheel") ||
                ContainsIgnoreCase(name, "Tire") ||
                ContainsIgnoreCase(name, "Door_") ||
                ContainsIgnoreCase(name, "Window") ||
                ContainsIgnoreCase(name, "Shadow") ||
                ContainsIgnoreCase(name, "Decal"))
            {
                return false;
            }

            if (name.StartsWith("Prop_Veh_", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("DrivewayCar_", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("CurbParkedCar_", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RoadCar_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return HasWordToken(name, "Police") ||
                   HasWordToken(name, "Ambulance") ||
                   HasWordToken(name, "Pickup") ||
                   HasWordToken(name, "Sedan") ||
                   HasWordToken(name, "SUV") ||
                   HasWordToken(name, "Kombi") ||
                   HasWordToken(name, "Hatchback") ||
                   HasWordToken(name, "Van") ||
                   HasWordToken(name, "Truck") ||
                   HasWordToken(name, "Tanker") ||
                   HasWordToken(name, "Bus") ||
                   HasWordToken(name, "Tractor");
        }

        private static string ClassifyVehicleTypeKey(string name)
        {
            string[] keys =
            {
                "Ambulance", "Police", "Pickup", "DeliveryVan", "Sedan", "Hatchback",
                "Kombi", "SUV", "Tanker", "Truck", "Bus", "Tractor", "Van"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                if (ContainsIgnoreCase(name, keys[i]))
                {
                    return keys[i];
                }
            }

            return "OtherVehicle";
        }

        #endregion

        #region Check 2: Doors & Windows

        private void AuditDoorsAndWindows(
            string sceneName,
            string sectorId,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            BuildingEnemySpawnZone[] buildings = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            if (buildings.Length == 0)
            {
                stats.AddFailureCategory("Buildings_Missing");
                failures.Add($"[{sceneName}] [Buildings] No BuildingEnemySpawnZone instances found.");
                return;
            }

            string buildingsDir = Path.Combine(Application.dataPath, "_Project", "Data", "Maps", sectorId, "buildings");
            string archetypesDir = Path.Combine(buildingsDir, "archetypes");

            var doorBuckets = new Dictionary<string, List<OpeningSample>>(StringComparer.OrdinalIgnoreCase);
            var windowBuckets = new Dictionary<string, List<OpeningSample>>(StringComparer.OrdinalIgnoreCase);
            var v6PriorityDoors = new List<OpeningSample>();
            var v6PriorityWindows = new List<OpeningSample>();

            Array.Sort(buildings, (a, b) => string.CompareOrdinal(a.name, b.name));

            for (int bi = 0; bi < buildings.Length; bi++)
            {
                BuildingEnemySpawnZone zone = buildings[bi];
                if (zone == null || string.IsNullOrWhiteSpace(zone.BuildingId))
                {
                    continue;
                }

                string jsonPath = ResolveBuildingJsonPath(buildingsDir, archetypesDir, zone.BuildingId);
                if (string.IsNullOrEmpty(jsonPath))
                {
                    continue;
                }

                BuildingLayoutDef layout = ParseBuildingLayout(File.ReadAllText(jsonPath, Encoding.UTF8));
                if (layout == null || layout.GridWidth <= 0 || layout.GridDepth <= 0)
                {
                    continue;
                }

                bool isV6 = string.Equals(layout.ArchitecturePipeline, "poi_v6", StringComparison.OrdinalIgnoreCase);
                string bucketKey = (isV6 ? "0_V6_" : "1_MOD_") + zone.name;

                for (int fi = 0; fi < layout.Floors.Count; fi++)
                {
                    FloorLayoutDef floor = layout.Floors[fi];
                    var edgeMap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int oi = 0; oi < floor.Openings.Count; oi++)
                    {
                        OpeningDef op = floor.Openings[oi];
                        edgeMap.Add(EdgeKey(op.X, op.Z, op.Dir));
                        if (TryGetDirectionVector(op.Dir, out int odx, out int odz))
                        {
                            string oppDir = GetOppositeDir(op.Dir);
                            if (!string.IsNullOrEmpty(oppDir))
                            {
                                edgeMap.Add(EdgeKey(op.X + odx, op.Z + odz, oppDir));
                            }
                        }
                    }

                    var pairedPortalIndices = new HashSet<int>();
                    for (int oi = 0; oi < floor.Openings.Count; oi++)
                    {
                        if (pairedPortalIndices.Contains(oi))
                        {
                            continue;
                        }

                        OpeningDef op = floor.Openings[oi];
                        if (!TryGetDirectionVector(op.Dir, out int dx, out int dz))
                        {
                            continue;
                        }

                        float centerX = op.X + 0.5f + dx * 0.5f;
                        float centerZ = op.Z + 0.5f + dz * 0.5f;
                        bool isTwoCell = false;

                        if (IsDoorKind(op.Kind) && !string.IsNullOrEmpty(op.PortalGroup))
                        {
                            for (int oj = oi + 1; oj < floor.Openings.Count; oj++)
                            {
                                if (pairedPortalIndices.Contains(oj)) continue;
                                OpeningDef op2 = floor.Openings[oj];
                                if (!IsDoorKind(op2.Kind)) continue;
                                if (!string.Equals(op.PortalGroup, op2.PortalGroup, StringComparison.OrdinalIgnoreCase)) continue;
                                if (!string.Equals(op.Dir, op2.Dir, StringComparison.OrdinalIgnoreCase)) continue;
                                if (Mathf.Abs(op.X - op2.X) + Mathf.Abs(op.Z - op2.Z) != 1) continue;

                                pairedPortalIndices.Add(oj);
                                centerX = 0.5f * ((op.X + 0.5f + dx * 0.5f) + (op2.X + 0.5f + dx * 0.5f));
                                centerZ = 0.5f * ((op.Z + 0.5f + dz * 0.5f) + (op2.Z + 0.5f + dz * 0.5f));
                                isTwoCell = true;
                                break;
                            }
                        }

                        var sample = new OpeningSample
                        {
                            Zone = zone,
                            Layout = layout,
                            Floor = floor,
                            Opening = op,
                            Dx = dx,
                            Dz = dz,
                            EdgeCenterX = centerX,
                            EdgeCenterZ = centerZ,
                            IsTwoCell = isTwoCell,
                            IsV6 = isV6,
                            EdgeMap = edgeMap
                        };

                        if (IsDoorKind(op.Kind))
                        {
                            AddToBucket(doorBuckets, bucketKey, sample);
                            if (isV6) v6PriorityDoors.Add(sample);
                        }
                        else if (IsOpenWindowKind(op.Kind))
                        {
                            AddToBucket(windowBuckets, bucketKey, sample);
                            if (isV6) v6PriorityWindows.Add(sample);
                        }
                    }
                }
            }

            List<OpeningSample> sampledDoors = RoundRobinOpeningsWithV6Priority(doorBuckets, v6PriorityDoors, MaxDoorsPerMap);
            List<OpeningSample> sampledWindows = RoundRobinOpeningsWithV6Priority(windowBuckets, v6PriorityWindows, MaxWindowsPerMap);

            float[] doorHeights = { 0.60f, 1.20f, 1.65f };
            for (int i = 0; i < sampledDoors.Count; i++)
            {
                OpeningSample s = sampledDoors[i];
                stats.DoorsTested++;
                if (s.IsV6) stats.V6DoorsTested++;

                Transform root = s.Zone.transform;
                float cs = s.Layout.CellSize;
                float fh = s.Layout.FloorHeight;
                float ox = -s.Layout.GridWidth * cs * 0.5f;
                float oz = -s.Layout.GridDepth * cs * 0.5f;
                float fy = s.Floor.FloorIndex * fh;
                Vector3 outwardLocal = new Vector3(s.Dx, 0f, s.Dz);
                Vector3 tangentLocal = new Vector3(-s.Dz, 0f, s.Dx);
                float[] lateralOffsets = s.IsTwoCell ? TwoCellPortalLateralOffsets : SingleDoorLateralOffsets;

                for (int hi = 0; hi < doorHeights.Length; hi++)
                {
                    float h = doorHeights[hi];
                    for (int li = 0; li < lateralOffsets.Length; li++)
                    {
                        Vector3 edgeLocal = new Vector3(
                            ox + s.EdgeCenterX * cs,
                            fy + h,
                            oz + s.EdgeCenterZ * cs) + tangentLocal * lateralOffsets[li];
                        Vector3 fromW = root.TransformPoint(edgeLocal + outwardLocal * 0.65f);
                        Vector3 toW = root.TransformPoint(edgeLocal - outwardLocal * 0.65f);

                        if (TryRaycastWorldBlocker(fromW, toW, ballisticMask, null, out RaycastHit hit))
                        {
                            stats.AddFailureCategory("Door_OpenShot");
                            failures.Add(
                                $"[{sceneName}] [Door_OpenShot] {s.Zone.name} (v6={s.IsV6}, 2cell={s.IsTwoCell}) F{s.Floor.FloorIndex} " +
                                $"({s.Opening.X},{s.Opening.Z},{s.Opening.Dir},{s.Opening.Kind}) u={lateralOffsets[li]:F2}m @ y={h:F2}m blocked by " +
                                $"'{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                        }
                    }
                }

                if (string.Equals(s.Opening.Kind, "D_EXT", StringComparison.OrdinalIgnoreCase))
                {
                    TestAdjacentExteriorWall(sceneName, "Door_AdjacentWall", s, ballisticMask, failures, stats);
                }
            }

            for (int i = 0; i < sampledWindows.Count; i++)
            {
                OpeningSample s = sampledWindows[i];
                stats.WindowsTested++;
                if (s.IsV6) stats.V6WindowsTested++;

                Transform root = s.Zone.transform;
                float cs = s.Layout.CellSize;
                float fh = s.Layout.FloorHeight;
                float ox = -s.Layout.GridWidth * cs * 0.5f;
                float oz = -s.Layout.GridDepth * cs * 0.5f;
                float fy = s.Floor.FloorIndex * fh;
                float maxWinHeight = Mathf.Max(WindowHeightScanStart, fh - WindowHeightTopMargin);
                Vector3 outwardLocal = new Vector3(s.Dx, 0f, s.Dz);
                Vector3 tangentLocal = new Vector3(-s.Dz, 0f, s.Dx);

                bool isIntactV6Window = s.IsV6 && !string.Equals(s.Opening.Kind, "WIN_BROKEN", StringComparison.OrdinalIgnoreCase);
                int testedRays = 0;
                bool anyClear = false;
                bool anyV6GlassHit = false;
                bool hasFirstBlock = false;
                RaycastHit firstBlockHit = default;
                float firstBlockHeight = 0f;

                for (float h = WindowHeightScanStart; h <= maxWinHeight + 0.001f && !anyClear && !anyV6GlassHit; h += WindowHeightScanStep)
                {
                    for (int li = 0; li < WindowLateralOffsets.Length; li++)
                    {
                        testedRays++;
                        Vector3 edgeLocal = new Vector3(
                            ox + s.EdgeCenterX * cs,
                            fy + h,
                            oz + s.EdgeCenterZ * cs) + tangentLocal * WindowLateralOffsets[li];
                        Vector3 fromW = root.TransformPoint(edgeLocal + outwardLocal * WindowWallProbeHalfSpan);
                        Vector3 toW = root.TransformPoint(edgeLocal - outwardLocal * WindowWallProbeHalfSpan);

                        if (!TryRaycastWorldBlocker(fromW, toW, ballisticMask, null, out RaycastHit hit))
                        {
                            anyClear = true;
                            break;
                        }

                        if (isIntactV6Window && hit.collider != null &&
                            hit.collider.name.IndexOf("V6_Glass_Col", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            // Issue #236: Intact POI V6 glazed windows intentionally block bullets and zombies via V6_Glass_Col.
                            anyV6GlassHit = true;
                            break;
                        }

                        if (!hasFirstBlock)
                        {
                            hasFirstBlock = true;
                            firstBlockHit = hit;
                            firstBlockHeight = h;
                        }
                    }
                }

                if (!anyClear && !anyV6GlassHit)
                {
                    stats.AddFailureCategory("Window_OpenShot");
                    failures.Add(
                        $"[{sceneName}] [Window_OpenShot] {s.Zone.name} (v6={s.IsV6}) F{s.Floor.FloorIndex} " +
                        $"({s.Opening.X},{s.Opening.Z},{s.Opening.Dir},{s.Opening.Kind}) blocked across all {testedRays} ray(s) " +
                        $"(h={WindowHeightScanStart:F2}..{maxWinHeight:F2}m step {WindowHeightScanStep:F2}m, u=0/±0.32m); first @ y={firstBlockHeight:F2}m by " +
                        $"'{(hasFirstBlock && firstBlockHit.collider != null ? GetPath(firstBlockHit.collider.transform) : "<unknown>")}' at {Fmt(firstBlockHit.point)}.");
                }

                TestAdjacentExteriorWall(sceneName, "Window_AdjacentWall", s, ballisticMask, failures, stats);
            }

            if (stats.DoorsTested < Math.Min(TargetDoorsPerMap, doorBuckets.Count))
            {
                TestContext.Out.WriteLine($"[{sceneName}] Note: only {stats.DoorsTested} doors available to sample.");
            }

            if (stats.WindowsTested < Math.Min(TargetWindowsPerMap, windowBuckets.Count))
            {
                TestContext.Out.WriteLine($"[{sceneName}] Note: only {stats.WindowsTested} open windows available to sample.");
            }
        }

        private void TestAdjacentExteriorWall(
            string sceneName,
            string checkId,
            OpeningSample s,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            if (s.Floor.Tiles == null || s.Floor.Tiles.Count == 0)
            {
                return;
            }

            int[] tangentSigns = { 1, -1 };
            int tx = -s.Dz;
            int tz = s.Dx;

            for (int ti = 0; ti < tangentSigns.Length; ti++)
            {
                int nx = s.Opening.X + tx * tangentSigns[ti];
                int nz = s.Opening.Z + tz * tangentSigns[ti];
                if (!IsStrictFloorTileF(s.Floor.Tiles, nx, nz))
                {
                    continue;
                }

                int outX = nx + s.Dx;
                int outZ = nz + s.Dz;
                if (!IsExteriorVoidTile(s.Floor.Tiles, outX, outZ, s.Layout.GridWidth, s.Layout.GridDepth))
                {
                    continue;
                }

                if (s.EdgeMap.Contains(EdgeKey(nx, nz, s.Opening.Dir)))
                {
                    continue;
                }

                stats.AdjacentWallsTested++;
                Transform root = s.Zone.transform;
                float cs = s.Layout.CellSize;
                float fh = s.Layout.FloorHeight;
                float ox = -s.Layout.GridWidth * cs * 0.5f;
                float oz = -s.Layout.GridDepth * cs * 0.5f;
                float fy = s.Floor.FloorIndex * fh;
                Vector3 outwardLocal = new Vector3(s.Dx, 0f, s.Dz);

                Vector3 wallLocal = new Vector3(
                    ox + (nx + 0.5f + s.Dx * 0.5f) * cs,
                    fy + 1.45f,
                    oz + (nz + 0.5f + s.Dz * 0.5f) * cs);
                Vector3 fromW = root.TransformPoint(wallLocal + outwardLocal * 0.60f);
                Vector3 toW = root.TransformPoint(wallLocal - outwardLocal * 0.60f);
                Vector3 rayDir = (toW - fromW).normalized;
                float rayLen = Vector3.Distance(fromW, toW);

                if (!TryRaycastSubtree(fromW, rayDir, rayLen, root, ballisticMask, out _))
                {
                    stats.AddFailureCategory(checkId);
                    failures.Add(
                        $"[{sceneName}] [{checkId}] X-RAY: {s.Zone.name} (v6={s.IsV6}) F{s.Floor.FloorIndex} " +
                        $"solid exterior wall ({nx},{nz},{s.Opening.Dir}) @ {Fmt(root.TransformPoint(wallLocal))} did not stop ballistic ray.");
                }

                return;
            }
        }

        #endregion

        #region Check 2b: Solid Door Leaves (0-X-Ray)

        private void AuditDoorLeaves(
            string sceneName,
            Transform[] allTransforms,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            var leafBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var leafSet = new HashSet<Transform>();
            Array.Sort(allTransforms, CompareTransformsByPath);
            int totalLeaves = 0;
            int withColliderLeaves = 0;

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || HasAncestorInSet(t, leafSet))
                {
                    continue;
                }

                string n = t.name;
                bool isLegacyLeaf = n.StartsWith("DoorLeaf_", StringComparison.Ordinal);
                bool isPoiLeaf = (string.Equals(n, "Door_Leaf_L", StringComparison.Ordinal) ||
                                  string.Equals(n, "Door_Leaf_R", StringComparison.Ordinal)) &&
                                 IsOpaquePoiDoorAncestor(t.parent);
                if (!isLegacyLeaf && !isPoiLeaf)
                {
                    continue;
                }

                if (CollectSolidOpaqueDoorLeafMeshFilters(t).Count == 0)
                {
                    continue;
                }

                leafSet.Add(t);
                totalLeaves++;
                if (HasActiveBallisticColliderInSubtree(t, ballisticMask))
                {
                    withColliderLeaves++;
                    AddToBucket(leafBuckets, isPoiLeaf ? "PoiDoor_Leaf" : "DoorLeaf", t);
                }
            }

            if (totalLeaves > 0 && withColliderLeaves * 20 < totalLeaves * 17)
            {
                stats.AddFailureCategory("DoorLeaf_Coverage");
                failures.Add(
                    $"[{sceneName}] [DoorLeaf_Coverage] Only {withColliderLeaves}/{totalLeaves} " +
                    $"({(withColliderLeaves * 100f / totalLeaves):F1}%) opaque door leaves (DoorLeaf_* + PoiDoor_*) carry a ballistic collider (minimum 85%).");
            }

            List<Transform> sampledLeaves = RoundRobinSample(leafBuckets, MaxDoorLeavesPerMap);
            for (int i = 0; i < sampledLeaves.Count; i++)
            {
                Transform leaf = sampledLeaves[i];
                List<MeshFilter> mfs = CollectSolidOpaqueDoorLeafMeshFilters(leaf);
                if (mfs.Count == 0)
                {
                    continue;
                }

                GameObject proxyRoot = BuildVisualProxyRoot($"__Proxy_DoorLeaf_{i}", mfs, out List<MeshCollider> proxyCols);
                try
                {
                    Physics.SyncTransforms();
                    if (!TryComputeLocalAxisBounds(leaf, mfs, out Vector3 localCenter, out Vector3 localSize))
                    {
                        continue;
                    }

                    float scaleX = Mathf.Max(0.01f, Mathf.Abs(leaf.lossyScale.x));
                    float scaleY = Mathf.Max(0.01f, Mathf.Abs(leaf.lossyScale.y));
                    float scaleZ = Mathf.Max(0.01f, Mathf.Abs(leaf.lossyScale.z));
                    if (localSize.y * scaleY < 0.80f || Mathf.Max(localSize.x * scaleX, localSize.z * scaleZ) < 0.30f)
                    {
                        continue;
                    }

                    bool thinIsX = localSize.x * scaleX <= localSize.z * scaleZ;
                    Vector3 normal = leaf.TransformDirection(thinIsX ? Vector3.right : Vector3.forward);
                    normal.y = 0f;
                    normal = normal.sqrMagnitude < 1e-4f ? Vector3.forward : normal.normalized;

                    Vector3 worldCenter = leaf.TransformPoint(localCenter);
                    float halfHeight = localSize.y * scaleY * 0.5f;
                    float[] heightOffsets = { 0f, -halfHeight * 0.40f, halfHeight * 0.30f };
                    bool foundSolidSample = false;
                    Vector3 probePoint = worldCenter;

                    for (int hi = 0; hi < heightOffsets.Length; hi++)
                    {
                        Vector3 candidate = worldCenter + Vector3.up * heightOffsets[hi];
                        if (RaycastProxies(proxyCols, candidate - normal * 0.50f, candidate + normal * 0.50f, out RaycastHit visHit))
                        {
                            probePoint = visHit.point;
                            foundSolidSample = true;
                            break;
                        }
                    }

                    if (!foundSolidSample)
                    {
                        continue;
                    }

                    stats.DoorLeavesTested++;
                    Vector3 rayOrigin = probePoint - normal * 0.45f;
                    if (!TryRaycastSubtree(rayOrigin, normal, 0.90f, leaf, ballisticMask, out _))
                    {
                        stats.AddFailureCategory("DoorLeaf_XRay");
                        failures.Add(
                            $"[{sceneName}] [DoorLeaf_XRay] X-RAY: solid door leaf '{GetPath(leaf)}' @ {Fmt(probePoint)} " +
                            "did not stop ballistic ray (0-X-Ray violation).");
                    }
                }
                finally
                {
                    if (proxyRoot != null)
                    {
                        UnityEngine.Object.DestroyImmediate(proxyRoot);
                    }
                }
            }
        }

        private static bool HasActiveBallisticColliderInSubtree(Transform root, int ballisticMask)
        {
            Collider[] cols = root.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c != null && c.enabled && !c.isTrigger && (ballisticMask & (1 << c.gameObject.layer)) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOpaquePoiDoorAncestor(Transform parent)
        {
            for (Transform cur = parent; cur != null; cur = cur.parent)
            {
                string n = cur.name;
                if (n.StartsWith("PoiDoor_", StringComparison.Ordinal))
                {
                    return !ContainsIgnoreCase(n, "auto_slide_glass") &&
                           !ContainsIgnoreCase(n, "glass_alu_double") &&
                           !ContainsIgnoreCase(n, "tent_vestibule");
                }

                if (n.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    break;
                }
            }

            return false;
        }

        private static List<MeshFilter> CollectSolidOpaqueDoorLeafMeshFilters(Transform leaf)
        {
            var mfs = CollectVisibleSolidMeshFilters(leaf, includeGlass: false);
            var opaque = new List<MeshFilter>(mfs.Count);
            for (int i = 0; i < mfs.Count; i++)
            {
                MeshRenderer mr = mfs[i].GetComponent<MeshRenderer>();
                if (mr == null)
                {
                    continue;
                }

                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    continue;
                }

                bool hasOpaqueMat = false;
                for (int mi = 0; mi < mats.Length; mi++)
                {
                    Material m = mats[mi];
                    if (m == null)
                    {
                        continue;
                    }

                    string mn = m.name ?? string.Empty;
                    if (!ContainsIgnoreCase(mn, "Glass") &&
                        !ContainsIgnoreCase(mn, "Transparent") &&
                        !ContainsIgnoreCase(mn, "Tent") &&
                        !ContainsIgnoreCase(mn, "Canvas") &&
                        !ContainsIgnoreCase(mn, "Fabric"))
                    {
                        hasOpaqueMat = true;
                        break;
                    }
                }

                if (hasOpaqueMat)
                {
                    opaque.Add(mfs[i]);
                }
            }

            return opaque;
        }

        #endregion

        #region Check 3: Fences, MetalWalls, Hedges & Bridge Railings

        private void AuditFencesHedgesAndBridgeRails(
            string sceneName,
            Transform[] allTransforms,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            var fenceBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var hedgeBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var metalWalls = new List<Transform>();
            var bridgeRails = new List<Transform>();

            var fenceSet = new HashSet<Transform>();
            var hedgeSet = new HashSet<Transform>();
            var metalWallSet = new HashSet<Transform>();

            Array.Sort(allTransforms, CompareTransformsByPath);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null)
                {
                    continue;
                }

                string n = t.name;
                if (n.StartsWith("BridgeRail_", StringComparison.Ordinal))
                {
                    if (t.GetComponent<Collider>() != null || t.GetComponentInChildren<Collider>(false) != null)
                    {
                        bridgeRails.Add(t);
                    }

                    continue;
                }

                if (IsMetalWallName(n) && !HasAncestorInSet(t, metalWallSet))
                {
                    if (FindFirstSolidCollider(t) != null && TryComputeRendererBounds(t, out Bounds mwb) && mwb.size.y >= 1.50f)
                    {
                        metalWallSet.Add(t);
                        metalWalls.Add(t);
                    }

                    continue;
                }

                if (IsFenceName(n) && !HasAncestorInSet(t, fenceSet))
                {
                    Collider col = FindFirstSolidCollider(t);
                    if (col != null && TryComputeRendererBounds(t, out Bounds b))
                    {
                        float maxH = Mathf.Max(b.size.x, b.size.z);
                        if (maxH >= 1.0f && b.size.y >= 0.70f)
                        {
                            fenceSet.Add(t);
                            AddToBucket(fenceBuckets, ClassifyFenceTypeKey(n), t);
                        }
                    }

                    continue;
                }

                if (IsHedgeName(n) && !HasAncestorInSet(t, hedgeSet))
                {
                    Collider col = FindFirstSolidCollider(t);
                    if (col != null && TryComputeRendererBounds(t, out Bounds b))
                    {
                        float maxH = Mathf.Max(b.size.x, b.size.z);
                        if (maxH >= 1.0f && b.size.y >= 0.65f)
                        {
                            hedgeSet.Add(t);
                            AddToBucket(hedgeBuckets, n.StartsWith("ParkingLotHedge", StringComparison.OrdinalIgnoreCase) ? "ParkingLotHedge" : "Prop_Hedge", t);
                        }
                    }
                }
            }

            List<Transform> sampledFences = RoundRobinSample(fenceBuckets, MaxFencesPerMap);
            for (int i = 0; i < sampledFences.Count; i++)
            {
                stats.FencesTested++;
                AuditPermeableBarrier(sceneName, sampledFences[i], "Fence_ShotThrough", "Fence_WalkBlock", 0.55f, ballisticMask, failures, stats);
            }

            int metalWallCount = Math.Min(metalWalls.Count, MaxMetalWallsPerMap);
            for (int i = 0; i < metalWallCount; i++)
            {
                stats.MetalWallsTested++;
                AuditSolidMetalWall(sceneName, metalWalls[i], ballisticMask, failures, stats);
            }

            List<Transform> sampledHedges = RoundRobinSample(hedgeBuckets, MaxHedgesPerMap);
            for (int i = 0; i < sampledHedges.Count; i++)
            {
                stats.HedgesTested++;
                AuditPermeableBarrier(sceneName, sampledHedges[i], "Hedge_ShotThrough", "Hedge_WalkBlock", 0.58f, ballisticMask, failures, stats);
            }

            for (int i = 0; i < bridgeRails.Count; i++)
            {
                Transform rail = bridgeRails[i];
                Collider railCol = rail.GetComponent<Collider>() ?? FindFirstSolidCollider(rail);
                if (railCol == null)
                {
                    continue;
                }

                stats.BridgeRailsTested++;
                Bounds rb = railCol.bounds;
                Vector3 normal = rail.right;
                normal.y = 0f;
                if (normal.sqrMagnitude < 1e-4f)
                {
                    normal = Vector3.right;
                }

                normal.Normalize();
                float deckY = rb.min.y;
                float shotY = deckY + BridgeRailShotHeightAboveDeck;
                Vector3 center = new Vector3(rb.center.x, shotY, rb.center.z);
                Vector3 fromW = center - normal * 0.90f;
                Vector3 toW = center + normal * 0.90f;
                Vector3 dir = (toW - fromW).normalized;

                if (TryRaycastSubtree(fromW, dir, 1.80f, rail, ballisticMask, out RaycastHit railHit))
                {
                    stats.AddFailureCategory("BridgeRail_OverRailShot");
                    failures.Add(
                        $"[{sceneName}] [BridgeRail_OverRailShot] '{GetPath(rail)}' blocked shot at deck+{BridgeRailShotHeightAboveDeck:F2}m " +
                        $"by '{GetPath(railHit.collider.transform)}' (layer={LayerMask.LayerToName(railHit.collider.gameObject.layer)}).");
                }

                Vector3 capBottom = new Vector3(rb.center.x, deckY + 0.45f, rb.center.z);
                Vector3 capTop = new Vector3(rb.center.x, deckY + 1.42f, rb.center.z);
                if (!DoesCapsuleOverlapSubtree(capBottom, capTop, PlayerCapsuleRadius, rail))
                {
                    stats.AddFailureCategory("BridgeRail_WalkBlock");
                    failures.Add(
                        $"[{sceneName}] [BridgeRail_WalkBlock] '{GetPath(rail)}' no longer blocks player movement capsule on MovementAndGroundMask.");
                }
            }
        }

        private void AuditSolidMetalWall(
            string sceneName,
            Transform wall,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            if (!TryComputeRendererBounds(wall, out Bounds worldBounds))
            {
                return;
            }

            List<MeshFilter> mfs = CollectVisibleSolidMeshFilters(wall, includeGlass: true);
            Vector3 normal;
            if (mfs.Count > 0 && TryComputeLocalAxisBounds(wall, mfs, out _, out Vector3 localSize))
            {
                bool thinIsX = localSize.x * Mathf.Abs(wall.lossyScale.x) <= localSize.z * Mathf.Abs(wall.lossyScale.z);
                normal = wall.TransformDirection(thinIsX ? Vector3.right : Vector3.forward);
                normal.y = 0f;
                normal = normal.sqrMagnitude < 1e-4f ? Vector3.forward : normal.normalized;
            }
            else
            {
                normal = worldBounds.size.x <= worldBounds.size.z ? Vector3.right : Vector3.forward;
            }

            float scaleY = Mathf.Max(0.01f, Mathf.Abs(wall.lossyScale.y));
            float baseY = worldBounds.min.y;

            // 0-X-Ray check at solid steel wall height (y = baseY + 1.20m)
            float solidY = baseY + 1.20f * scaleY;
            Vector3 solidCenter = new Vector3(worldBounds.center.x, solidY, worldBounds.center.z);
            if (!TryRaycastSubtree(solidCenter - normal * 0.90f, normal, 1.80f, wall, ballisticMask, out _))
            {
                stats.AddFailureCategory("MetalWall_SolidBody");
                failures.Add(
                    $"[{sceneName}] [MetalWall_SolidBody] X-RAY: solid steel wall '{GetPath(wall)}' did not stop ballistic shot @ y=1.20m (worldY={solidY:F2}m).");
            }

            // Free shot over top edge above clamped wall collider (y = baseY + 2.82m)
            float overY = baseY + 2.82f * scaleY;
            Vector3 overCenter = new Vector3(worldBounds.center.x, overY, worldBounds.center.z);
            if (TryRaycastSubtree(overCenter - normal * 0.90f, normal, 1.80f, wall, ballisticMask, out RaycastHit overHit))
            {
                stats.AddFailureCategory("MetalWall_OverTopShot");
                failures.Add(
                    $"[{sceneName}] [MetalWall_OverTopShot] '{GetPath(wall)}' blocked shot over wall edge @ y=2.82m (worldY={overY:F2}m) " +
                    $"by '{GetPath(overHit.collider.transform)}' (collider maxY={overHit.collider.bounds.max.y:F2}m).");
            }
        }

        private void AuditPermeableBarrier(
            string sceneName,
            Transform barrier,
            string shotCheckId,
            string walkCheckId,
            float heightRatio,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            if (!TryComputeRendererBounds(barrier, out Bounds worldBounds))
            {
                return;
            }

            List<MeshFilter> mfs = CollectVisibleSolidMeshFilters(barrier, includeGlass: true);
            Vector3 normal;
            if (mfs.Count > 0 && TryComputeLocalAxisBounds(barrier, mfs, out _, out Vector3 localSize))
            {
                bool thinIsX = localSize.x * Mathf.Abs(barrier.lossyScale.x) <= localSize.z * Mathf.Abs(barrier.lossyScale.z);
                Vector3 localNormal = thinIsX ? Vector3.right : Vector3.forward;
                normal = barrier.TransformDirection(localNormal);
                normal.y = 0f;
                normal = normal.sqrMagnitude < 1e-4f ? Vector3.forward : normal.normalized;
            }
            else
            {
                normal = worldBounds.size.x <= worldBounds.size.z ? Vector3.right : Vector3.forward;
            }

            float shotY = worldBounds.min.y + worldBounds.size.y * heightRatio;
            Vector3 center = new Vector3(worldBounds.center.x, shotY, worldBounds.center.z);
            Vector3 fromW = center - normal * 0.90f;
            Vector3 toW = center + normal * 0.90f;
            if (TryRaycastSubtree(fromW, (toW - fromW).normalized, 1.80f, barrier, ballisticMask, out RaycastHit hit))
            {
                stats.AddFailureCategory(shotCheckId);
                failures.Add(
                    $"[{sceneName}] [{shotCheckId}] '{GetPath(barrier)}' blocked ballistic shot @ y={shotY:F2}m " +
                    $"by '{GetPath(hit.collider.transform)}' (layer={LayerMask.LayerToName(hit.collider.gameObject.layer)}).");
            }

            Vector3 capBottom = new Vector3(worldBounds.center.x, worldBounds.min.y + 0.45f, worldBounds.center.z);
            Vector3 capTop = new Vector3(worldBounds.center.x, worldBounds.min.y + Mathf.Max(0.55f, worldBounds.size.y - 0.15f), worldBounds.center.z);
            if (!DoesCapsuleOverlapSubtree(capBottom, capTop, PlayerCapsuleRadius, barrier))
            {
                stats.AddFailureCategory(walkCheckId);
                failures.Add(
                    $"[{sceneName}] [{walkCheckId}] '{GetPath(barrier)}' does NOT block player capsule on MovementAndGroundMask.");
            }
        }

        private static bool IsMetalWallName(string name)
        {
            return ContainsIgnoreCase(name, "Prop_Fence_MetalWall");
        }

        private static bool IsFenceName(string name)
        {
            if (ContainsIgnoreCase(name, "Gate") ||
                ContainsIgnoreCase(name, "Post") ||
                ContainsIgnoreCase(name, "MetalWall") ||
                ContainsIgnoreCase(name, "GardenLow") ||
                ContainsIgnoreCase(name, "BrickWall"))
            {
                return false;
            }

            return ContainsIgnoreCase(name, "Prop_ChainlinkFence") ||
                   ContainsIgnoreCase(name, "Prop_Fence_MetalMesh") ||
                   ContainsIgnoreCase(name, "Prop_Fence_WoodPicket") ||
                   ContainsIgnoreCase(name, "Prop_GasCylinderCage") ||
                   ContainsIgnoreCase(name, "Chainlink") ||
                   ContainsIgnoreCase(name, "MetalMesh") ||
                   ContainsIgnoreCase(name, "WoodPicket") ||
                   ContainsIgnoreCase(name, "GasCylinderCage") ||
                   name.StartsWith("RoadEndFence", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("IndFence", StringComparison.OrdinalIgnoreCase);
        }

        private static string ClassifyFenceTypeKey(string name)
        {
            if (ContainsIgnoreCase(name, "Chainlink")) return "Chainlink";
            if (ContainsIgnoreCase(name, "WoodPicket")) return "WoodPicket";
            if (ContainsIgnoreCase(name, "GasCylinderCage")) return "GasCylinderCage";
            if (ContainsIgnoreCase(name, "RoadEndFence")) return "RoadEndFence";
            if (ContainsIgnoreCase(name, "IndFence")) return "IndFence";
            if (ContainsIgnoreCase(name, "MetalMesh")) return "MetalMesh";
            return "FenceOther";
        }

        private static bool IsHedgeName(string name)
        {
            if (ContainsIgnoreCase(name, "Gate"))
            {
                return false;
            }

            return ContainsIgnoreCase(name, "Prop_Hedge") ||
                   ContainsIgnoreCase(name, "ParkingLotHedge");
        }

        #endregion

        #region Check 4: Trees

        private void AuditTrees(
            string sceneName,
            Transform[] allTransforms,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            var treeBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var treeSet = new HashSet<Transform>();
            Array.Sort(allTransforms, CompareTransformsByPath);

            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || !IsTreeName(t.name) || HasAncestorInSet(t, treeSet))
                {
                    continue;
                }

                if (FindFirstSolidCollider(t) == null || t.GetComponentInChildren<MeshFilter>(false) == null)
                {
                    continue;
                }

                treeSet.Add(t);
                AddToBucket(treeBuckets, ClassifyTreeSpeciesKey(t.name), t);
            }

            List<Transform> sampled = RoundRobinSample(treeBuckets, MaxTreesPerMap);
            for (int i = 0; i < sampled.Count; i++)
            {
                Transform tree = sampled[i];
                List<MeshFilter> barkFilters = CollectTreeBarkMeshFilters(tree);
                if (barkFilters.Count == 0)
                {
                    stats.TreesSkipped++;
                    continue;
                }

                GameObject proxyRoot = BuildVisualProxyRoot($"__Proxy_Tree_{i}", barkFilters, out List<MeshCollider> proxyCols);
                try
                {
                    Physics.SyncTransforms();
                    if (!TryComputeRendererBounds(tree, out Bounds treeBounds))
                    {
                        stats.TreesSkipped++;
                        continue;
                    }

                    float probeY = treeBounds.min.y + TreeTrunkProbeHeightMeters;
                    if (!TryMeasureTrunkInBandP85(tree.position, treeBounds.min.y, probeY, proxyCols, out Vector3 trunkCenter, out float trunkRadius))
                    {
                        stats.TreesSkipped++;
                        continue;
                    }

                    if (trunkRadius < 0.06f || trunkRadius > 0.70f)
                    {
                        stats.TreesSkipped++;
                        continue;
                    }

                    stats.TreesTested++;
                    string path = GetPath(tree);

                    // 4a. Center shot straight through real bark trunk MUST hit tree collider
                    Vector3 centerFrom = trunkCenter - Vector3.forward * 2.5f;
                    if (!TryRaycastSubtree(centerFrom, Vector3.forward, 5.0f, tree, ballisticMask, out _))
                    {
                        stats.AddFailureCategory("Tree_HitTrunkCenter");
                        failures.Add(
                            $"[{sceneName}] [Tree_HitTrunkCenter] X-RAY: '{path}' shot straight through trunk center " +
                            $"@ {Fmt(trunkCenter)} (rP85={trunkRadius:F2}m) did not hit tree collider.");
                    }

                    // 4b. Side miss shot at (trunkRadius + 0.12m) MUST fly cleanly past THIS tree collider
                    // (hits on other neighboring objects/trees are ignored by TryRaycastSubtree).
                    float missOffset = trunkRadius + TreeMissSideOffsetMeters;
                    bool foundClearAngle = false;
                    Vector3 missFrom = Vector3.zero;
                    Vector3 missDir = Vector3.forward;

                    for (int ai = 0; ai < 8; ai++)
                    {
                        float angle = ai * (Mathf.PI * 0.25f);
                        Vector3 dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                        Vector3 right = new Vector3(dir.z, 0f, -dir.x);
                        Vector3 offsetCenter = trunkCenter + right * missOffset;
                        Vector3 a = offsetCenter - dir * 2.5f;
                        Vector3 b = offsetCenter + dir * 2.5f;

                        if (!RaycastProxies(proxyCols, a, b, out _) && !RaycastProxies(proxyCols, b, a, out _))
                        {
                            foundClearAngle = true;
                            missFrom = a;
                            missDir = dir;
                            break;
                        }
                    }

                    if (foundClearAngle && TryRaycastSubtree(missFrom, missDir, 5.0f, tree, ballisticMask, out RaycastHit treeHit))
                    {
                        stats.AddFailureCategory("Tree_MissNextToTrunk");
                        failures.Add(
                            $"[{sceneName}] [Tree_MissNextToTrunk] '{path}' bloated collider blocked shot at " +
                            $"trunkRadius(p85)+{TreeMissSideOffsetMeters:F2}m ({missOffset:F2}m from center, y={probeY - treeBounds.min.y:F2}m) " +
                            $"via '{GetPath(treeHit.collider.transform)}' ({treeHit.collider.GetType().Name}).");
                    }
                }
                finally
                {
                    if (proxyRoot != null)
                    {
                        UnityEngine.Object.DestroyImmediate(proxyRoot);
                    }
                }
            }
        }

        private static bool TryMeasureTrunkInBandP85(
            Vector3 treePivot,
            float baseMinY,
            float probeY,
            List<MeshCollider> proxyCols,
            out Vector3 trunkCenter,
            out float trunkRadius)
        {
            trunkCenter = new Vector3(treePivot.x, probeY, treePivot.z);
            trunkRadius = 0f;

            float[] bandHeights = { 0.45f, 0.90f, 1.35f, 1.80f, 2.25f };
            var hitPoints = new List<Vector3>(bandHeights.Length * 16);
            const int rays = 16;
            for (int hi = 0; hi < bandHeights.Length; hi++)
            {
                float y = baseMinY + bandHeights[hi];
                var pivotAtY = new Vector3(treePivot.x, y, treePivot.z);
                for (int i = 0; i < rays; i++)
                {
                    float angle = (i / (float)rays) * Mathf.PI * 2f;
                    Vector3 dirIn = new Vector3(-Mathf.Cos(angle), 0f, -Mathf.Sin(angle));
                    Vector3 start = pivotAtY - dirIn * 2.5f;
                    if (RaycastProxies(proxyCols, start, pivotAtY, out RaycastHit hit))
                    {
                        float distFromPivot = new Vector2(hit.point.x - treePivot.x, hit.point.z - treePivot.z).magnitude;
                        if (distFromPivot <= 0.72f)
                        {
                            hitPoints.Add(hit.point);
                        }
                    }
                }
            }

            if (hitPoints.Count < 8)
            {
                return false;
            }

            Vector3 sum = Vector3.zero;
            for (int i = 0; i < hitPoints.Count; i++)
            {
                sum += hitPoints[i];
            }

            trunkCenter = new Vector3(sum.x / hitPoints.Count, probeY, sum.z / hitPoints.Count);
            var radii = new List<float>(hitPoints.Count);
            for (int i = 0; i < hitPoints.Count; i++)
            {
                radii.Add(new Vector2(hitPoints[i].x - trunkCenter.x, hitPoints[i].z - trunkCenter.z).magnitude);
            }

            radii.Sort();
            int p85Idx = Mathf.Clamp(Mathf.FloorToInt(radii.Count * 0.85f), 0, radii.Count - 1);
            trunkRadius = radii[p85Idx];
            return true;
        }

        private static List<MeshFilter> CollectTreeBarkMeshFilters(Transform root)
        {
            var all = CollectVisibleSolidMeshFilters(root, includeGlass: true);
            var filtered = new List<MeshFilter>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                MeshFilter mf = all[i];
                string n = mf.gameObject.name;
                if (ContainsIgnoreCase(n, "Leaf") ||
                    ContainsIgnoreCase(n, "Leaves") ||
                    ContainsIgnoreCase(n, "Foliage") ||
                    ContainsIgnoreCase(n, "Canopy") ||
                    ContainsIgnoreCase(n, "Crown") ||
                    ContainsIgnoreCase(n, "Needle"))
                {
                    continue;
                }

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr != null && mr.sharedMaterials != null && mr.sharedMaterials.Length > 0)
                {
                    bool allFoliage = true;
                    for (int mi = 0; mi < mr.sharedMaterials.Length; mi++)
                    {
                        Material m = mr.sharedMaterials[mi];
                        string mn = m != null ? m.name : string.Empty;
                        if (!ContainsIgnoreCase(mn, "Leaf") &&
                            !ContainsIgnoreCase(mn, "Leaves") &&
                            !ContainsIgnoreCase(mn, "Foliage") &&
                            !ContainsIgnoreCase(mn, "Canopy") &&
                            !ContainsIgnoreCase(mn, "Crown") &&
                            !ContainsIgnoreCase(mn, "Needle"))
                        {
                            allFoliage = false;
                            break;
                        }
                    }

                    if (allFoliage)
                    {
                        continue;
                    }
                }

                filtered.Add(mf);
            }

            return filtered.Count > 0 ? filtered : all;
        }

        private static bool IsTreeName(string name)
        {
            if (ContainsIgnoreCase(name, "Stump") ||
                ContainsIgnoreCase(name, "Log") ||
                ContainsIgnoreCase(name, "Debris") ||
                ContainsIgnoreCase(name, "Leaf") ||
                ContainsIgnoreCase(name, "Shadow"))
            {
                return false;
            }

            return ContainsIgnoreCase(name, "Tree_");
        }

        private static string ClassifyTreeSpeciesKey(string name)
        {
            if (ContainsIgnoreCase(name, "AutumnOak")) return "AutumnOak";
            if (ContainsIgnoreCase(name, "Birch")) return "Birch";
            if (ContainsIgnoreCase(name, "Spruce")) return "Spruce";
            if (ContainsIgnoreCase(name, "BareAutumn")) return "BareAutumn";
            if (ContainsIgnoreCase(name, "Pine")) return "Pine";
            return "TreeOther";
        }

        #endregion

        #region Check 5: Furniture, Cover & Loot Containers

        private void AuditFurnitureAndLoot(
            string sceneName,
            Transform[] allTransforms,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            var furnitureBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var lootBuckets = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
            var furnitureSet = new HashSet<Transform>();
            var lootSet = new HashSet<Transform>();

            Array.Sort(allTransforms, CompareTransformsByPath);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null)
                {
                    continue;
                }

                bool isLoot = t.GetComponent<LootContainerInteractable>() != null || IsLootContainerName(t.name);
                if (isLoot && !HasAncestorInSet(t, lootSet))
                {
                    if (FindFirstSolidCollider(t) != null && t.GetComponentInChildren<MeshFilter>(false) != null &&
                        TryComputeRendererBounds(t, out Bounds lb) && Mathf.Max(lb.size.x, Mathf.Max(lb.size.y, lb.size.z)) >= 0.35f)
                    {
                        lootSet.Add(t);
                        AddToBucket(lootBuckets, ClassifyPropTypeKey(t.name, "Loot"), t);
                    }

                    continue;
                }

                if (IsFurnitureOrCoverName(t.name) && !HasAncestorInSet(t, furnitureSet) && !HasAncestorInSet(t, lootSet))
                {
                    if (FindFirstSolidCollider(t) != null && t.GetComponentInChildren<MeshFilter>(false) != null &&
                        TryComputeRendererBounds(t, out Bounds fb) && Mathf.Max(fb.size.x, Mathf.Max(fb.size.y, fb.size.z)) >= 0.50f)
                    {
                        furnitureSet.Add(t);
                        AddToBucket(furnitureBuckets, ClassifyPropTypeKey(t.name, "Furniture"), t);
                    }
                }
            }

            List<Transform> sampledFurniture = RoundRobinSample(furnitureBuckets, MaxFurniturePerMap);
            for (int i = 0; i < sampledFurniture.Count; i++)
            {
                if (AuditPropSolidAndOverLow(sceneName, sampledFurniture[i], i, "Furniture_OverLow", "Furniture_SolidBody", ballisticMask, failures, stats))
                {
                    stats.FurnitureTested++;
                }
            }

            List<Transform> sampledLoot = RoundRobinSample(lootBuckets, MaxLootPerMap);
            for (int i = 0; i < sampledLoot.Count; i++)
            {
                if (AuditPropSolidAndOverLow(sceneName, sampledLoot[i], i, "Loot_OverLow", "Loot_SolidBody", ballisticMask, failures, stats))
                {
                    stats.LootTested++;
                }
            }
        }

        private bool AuditPropSolidAndOverLow(
            string sceneName,
            Transform prop,
            int sampleIndex,
            string overLowCheckId,
            string solidCheckId,
            int ballisticMask,
            List<string> failures,
            MapAuditStats stats)
        {
            List<MeshFilter> mfs = CollectVisibleSolidMeshFilters(prop, includeGlass: false);
            if (mfs.Count == 0)
            {
                return false;
            }

            GameObject proxyRoot = BuildVisualProxyRoot($"__Proxy_{solidCheckId}_{sampleIndex}", mfs, out List<MeshCollider> proxyCols);
            try
            {
                Physics.SyncTransforms();
                if (!TryComputeLocalAxisBounds(prop, mfs, out Vector3 localCenter, out Vector3 localSize))
                {
                    return false;
                }

                bool longIsZ = localSize.z >= localSize.x;
                float scaleY = Mathf.Max(0.01f, Mathf.Abs(prop.lossyScale.y));
                float scaleLong = Mathf.Max(0.01f, Mathf.Abs(longIsZ ? prop.lossyScale.z : prop.lossyScale.x));
                float scaleCross = Mathf.Max(0.01f, Mathf.Abs(longIsZ ? prop.lossyScale.x : prop.lossyScale.z));
                float halfLong = (longIsZ ? localSize.z : localSize.x) * 0.5f;
                float halfCross = (longIsZ ? localSize.x : localSize.z) * 0.5f;
                float minY = localCenter.y - localSize.y * 0.5f;
                float maxY = localCenter.y + localSize.y * 0.5f;
                if (localSize.y * scaleY < 0.25f)
                {
                    return false;
                }

                const int slices = 10;
                const int rows = 12;
                var sliceMaxY = new float[slices];
                var sliceMinY = new float[slices];
                var sliceHasHit = new bool[slices];
                var sliceLongPos = new float[slices];
                float globalMaxY = float.MinValue;
                float crossSpan = halfCross + (0.55f / scaleCross);

                for (int s = 0; s < slices; s++)
                {
                    float t = (s + 0.5f) / slices;
                    float l = Mathf.Lerp(-halfLong + (0.04f / scaleLong), halfLong - (0.04f / scaleLong), t);
                    sliceLongPos[s] = l;
                    float sMin = float.MaxValue;
                    float sMax = float.MinValue;
                    bool anyHit = false;

                    for (int r = 0; r < rows; r++)
                    {
                        float ty = (r + 0.5f) / rows;
                        float y = Mathf.Lerp(minY + (0.03f / scaleY), maxY - (0.02f / scaleY), ty);
                        Vector3 wpA = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, l, -crossSpan, y));
                        Vector3 wpB = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, l, crossSpan, y));
                        if (RaycastProxies(proxyCols, wpA, wpB, out _))
                        {
                            anyHit = true;
                            if (y < sMin) sMin = y;
                            if (y > sMax) sMax = y;
                            if (y > globalMaxY) globalMaxY = y;
                        }
                    }

                    sliceHasHit[s] = anyHit;
                    sliceMinY[s] = sMin;
                    sliceMaxY[s] = sMax;
                }

                if ((globalMaxY - minY) * scaleY <= 0.15f)
                {
                    return false;
                }

                string path = GetPath(prop);

                // Solid body check (0 X-Ray)
                bool testedSolid = false;
                for (int s = slices / 2; s < slices && !testedSolid; s++)
                {
                    if (!sliceHasHit[s]) continue;
                    float bodyY = Mathf.Lerp(sliceMinY[s], sliceMaxY[s], 0.5f);
                    Vector3 wpA = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[s], -crossSpan, bodyY));
                    Vector3 wpB = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[s], crossSpan, bodyY));
                    if (RaycastProxies(proxyCols, wpA, wpB, out RaycastHit visEntry))
                    {
                        testedSolid = true;
                        Vector3 dir = (wpB - wpA).normalized;
                        Vector3 start = visEntry.point - dir * 0.30f;
                        float len = Vector3.Distance(start, wpB);
                        if (!TryRaycastSubtree(start, dir, len, prop, ballisticMask, out _))
                        {
                            stats.AddFailureCategory(solidCheckId);
                            failures.Add(
                                $"[{sceneName}] [{solidCheckId}] X-RAY: '{path}' solid core ray @ localY={bodyY:F2} passed right through prop.");
                        }
                    }
                }

                // Over-low-surface check (e.g. above chair seat beside backrest, above table top, or above flat top if box collider is oversized)
                bool foundSteppedSlice = false;
                float stepDiffLocal = 0.24f / scaleY;
                float overLowOffsetLocal = 0.15f / scaleY;
                float maxInsetLocal = 0.08f / scaleY;
                for (int s = 0; s < slices; s++)
                {
                    if (!sliceHasHit[s] || sliceMaxY[s] > globalMaxY - stepDiffLocal)
                    {
                        continue;
                    }

                    float shotY = sliceMaxY[s] + overLowOffsetLocal;
                    if (shotY > globalMaxY - maxInsetLocal)
                    {
                        continue;
                    }

                    if (!IsVisualRayBandClear(prop, proxyCols, localCenter, longIsZ, sliceLongPos[s], shotY, crossSpan, 0.06f / scaleY, 0.06f / scaleLong))
                    {
                        continue;
                    }

                    foundSteppedSlice = true;
                    Vector3 wpA = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[s], -crossSpan, shotY));
                    Vector3 wpB = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, sliceLongPos[s], crossSpan, shotY));
                    Vector3 dir = (wpB - wpA).normalized;
                    if (TryRaycastSubtree(wpA, dir, Vector3.Distance(wpA, wpB), prop, ballisticMask, out RaycastHit hit))
                    {
                        stats.AddFailureCategory(overLowCheckId);
                        failures.Add(
                            $"[{sceneName}] [{overLowCheckId}] '{path}' blocked shot 0.15m above low surface " +
                            $"@ localL={sliceLongPos[s]:F2}, localY={shotY:F2} (sliceTop={sliceMaxY[s]:F2}, maxY={globalMaxY:F2}) " +
                            $"by '{GetPath(hit.collider.transform)}' ({hit.collider.GetType().Name}).");
                    }

                    break;
                }

                if (!foundSteppedSlice)
                {
                    float overTopY = globalMaxY + overLowOffsetLocal;
                    float midL = sliceLongPos[slices / 2];
                    if (IsVisualRayBandClear(prop, proxyCols, localCenter, longIsZ, midL, overTopY, crossSpan, 0.05f / scaleY, 0.05f / scaleLong))
                    {
                        Vector3 wpA = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, midL, -crossSpan, overTopY));
                        Vector3 wpB = prop.TransformPoint(MakeLocalPoint(localCenter, longIsZ, midL, crossSpan, overTopY));
                        Vector3 dir = (wpB - wpA).normalized;
                        if (TryRaycastSubtree(wpA, dir, Vector3.Distance(wpA, wpB), prop, ballisticMask, out RaycastHit hit))
                        {
                            stats.AddFailureCategory(overLowCheckId);
                            failures.Add(
                                $"[{sceneName}] [{overLowCheckId}] '{path}' oversized collider blocked shot 0.15m above top " +
                                $"@ localY={overTopY:F2} (meshTop={globalMaxY:F2}) by '{GetPath(hit.collider.transform)}' ({hit.collider.GetType().Name}).");
                        }
                    }
                }

                return testedSolid;
            }
            finally
            {
                if (proxyRoot != null)
                {
                    UnityEngine.Object.DestroyImmediate(proxyRoot);
                }
            }
        }

        private static bool IsLootContainerName(string name)
        {
            return name.StartsWith("Loot_", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("Prop_Loot_", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("OutpostChest", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFurnitureOrCoverName(string name)
        {
            if (ContainsIgnoreCase(name, "Clutter") ||
                ContainsIgnoreCase(name, "Decal") ||
                ContainsIgnoreCase(name, "Shadow") ||
                ContainsIgnoreCase(name, "Label") ||
                ContainsIgnoreCase(name, "Rug"))
            {
                return false;
            }

            return HasWordToken(name, "Table") ||
                   HasWordToken(name, "Desk") ||
                   HasWordToken(name, "Chair") ||
                   HasWordToken(name, "Bed") ||
                   HasWordToken(name, "Sofa") ||
                   HasWordToken(name, "Couch") ||
                   HasWordToken(name, "Bench") ||
                   HasWordToken(name, "Counter") ||
                   HasWordToken(name, "Shelf") ||
                   HasWordToken(name, "Cabinet") ||
                   HasWordToken(name, "Barrier") ||
                   HasWordToken(name, "Jersey") ||
                   HasWordToken(name, "Sandbag") ||
                   HasWordToken(name, "Pallet") ||
                   HasWordToken(name, "Dumpster") ||
                   HasWordToken(name, "Crate") ||
                   HasWordToken(name, "Gurney") ||
                   ContainsIgnoreCase(name, "OpTable") ||
                   ContainsIgnoreCase(name, "HospitalBed");
        }

        private static string ClassifyPropTypeKey(string name, string fallback)
        {
            string[] tokens =
            {
                "OutpostChest", "Loot_Med", "Loot_Supply", "Loot_Tech",
                "HospitalBed", "OpTable", "Chair", "Table", "Desk", "Bed",
                "Sofa", "Couch", "Bench", "Counter", "Shelf", "Cabinet",
                "Barrier", "Jersey", "Sandbag", "Pallet", "Dumpster", "Crate", "Gurney"
            };
            for (int i = 0; i < tokens.Length; i++)
            {
                if (ContainsIgnoreCase(name, tokens[i]))
                {
                    return tokens[i];
                }
            }

            return fallback;
        }

        #endregion

        #region Physics & Geometry Helpers

        private static IEnumerator LoadSceneSingle(string sceneName)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
        }

        private GameObject CreateBoxObject(string name, Vector3 position, Vector3 size, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.position = position;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            _tempObjects.Add(go);
            return go;
        }

        private Material CreateTempMaterial(string name, Shader shader)
        {
            var mat = new Material(shader) { name = name };
            mat.hideFlags = HideFlags.DontSave;
            return mat;
        }

        private bool TryRaycastSubtree(
            Vector3 origin,
            Vector3 direction,
            float distance,
            Transform targetSubtree,
            int layerMask,
            out RaycastHit nearestTargetHit)
        {
            nearestTargetHit = default;
            int count = Physics.RaycastNonAlloc(
                origin,
                direction,
                _rayBuffer,
                distance,
                layerMask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _rayBuffer[i];
                if (h.collider == null || h.collider.isTrigger)
                {
                    continue;
                }

                Transform ht = h.collider.transform;
                if (ht != targetSubtree && !ht.IsChildOf(targetSubtree))
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    nearestTargetHit = h;
                    found = true;
                }
            }

            return found;
        }

        private bool TryRaycastWorldBlocker(
            Vector3 from,
            Vector3 to,
            int layerMask,
            Transform ignoreSubtree,
            out RaycastHit nearestHit)
        {
            nearestHit = default;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist <= 0.001f)
            {
                return false;
            }

            int count = Physics.RaycastNonAlloc(
                from,
                delta / dist,
                _rayBuffer,
                dist,
                layerMask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _rayBuffer[i];
                if (h.collider == null || ShouldIgnoreActorOrSubtree(h.collider, ignoreSubtree))
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    nearestHit = h;
                    found = true;
                }
            }

            return found;
        }

        private bool DoesCapsuleOverlapSubtree(Vector3 point0, Vector3 point1, float radius, Transform targetSubtree)
        {
            int count = Physics.OverlapCapsuleNonAlloc(
                point0,
                point1,
                radius,
                _overlapBuffer,
                ZsePhysicsLayers.MovementAndGroundMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (col.transform == targetSubtree || col.transform.IsChildOf(targetSubtree))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ShouldIgnoreActorOrSubtree(Collider col, Transform ignoreSubtree)
        {
            if (col.isTrigger || col is CharacterController)
            {
                return true;
            }

            if (ignoreSubtree != null && (col.transform == ignoreSubtree || col.transform.IsChildOf(ignoreSubtree)))
            {
                return true;
            }

            return col.GetComponentInParent<ZombieEnemyController>() != null ||
                   col.GetComponentInParent<RaiderEnemyController>() != null ||
                   col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                   col.GetComponentInParent<CoopRemotePlayerAvatar>() != null;
        }

        private static List<MeshFilter> CollectVisibleSolidMeshFilters(Transform root, bool includeGlass)
        {
            var result = new List<MeshFilter>();
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(false);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3 || mf.sharedMesh.subMeshCount == 0)
                {
                    continue;
                }

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled)
                {
                    continue;
                }

                string n = mf.gameObject.name;
                if (ContainsIgnoreCase(n, "Shadow") ||
                    ContainsIgnoreCase(n, "Decal") ||
                    ContainsIgnoreCase(n, "LightCone") ||
                    ContainsIgnoreCase(n, "Beam") ||
                    ContainsIgnoreCase(n, "Vfx") ||
                    ContainsIgnoreCase(n, "Particle") ||
                    ContainsIgnoreCase(n, "Halo") ||
                    ContainsIgnoreCase(n, "Flare") ||
                    ContainsIgnoreCase(n, "Collider") ||
                    ContainsIgnoreCase(n, "Hitbox") ||
                    ContainsIgnoreCase(n, "Trigger"))
                {
                    continue;
                }

                if (!includeGlass && (ContainsIgnoreCase(n, "Glass") || ContainsIgnoreCase(n, "Window") || ContainsIgnoreCase(n, "Windshield")))
                {
                    continue;
                }

                result.Add(mf);
            }

            return result;
        }

        private static GameObject BuildVisualProxyRoot(
            string name,
            List<MeshFilter> meshFilters,
            out List<MeshCollider> proxyColliders)
        {
            var root = new GameObject(name)
            {
                layer = Physics.IgnoreRaycastLayer,
                hideFlags = HideFlags.DontSave
            };

            proxyColliders = new List<MeshCollider>(meshFilters.Count);
            for (int i = 0; i < meshFilters.Count; i++)
            {
                MeshFilter mf = meshFilters[i];
                var child = new GameObject($"P_{i}")
                {
                    layer = Physics.IgnoreRaycastLayer,
                    hideFlags = HideFlags.DontSave
                };
                child.transform.SetParent(root.transform, false);
                child.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                child.transform.localScale = mf.transform.lossyScale;

                MeshCollider mc = child.AddComponent<MeshCollider>();
                mc.convex = false;
                mc.sharedMesh = mf.sharedMesh;
                proxyColliders.Add(mc);
            }

            return root;
        }

        private static bool RaycastProxies(List<MeshCollider> proxies, Vector3 from, Vector3 to, out RaycastHit bestHit)
        {
            bestHit = default;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist <= 0.0001f)
            {
                return false;
            }

            var ray = new Ray(from, delta / dist);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < proxies.Count; i++)
            {
                MeshCollider mc = proxies[i];
                if (mc == null)
                {
                    continue;
                }

                if (mc.Raycast(ray, out RaycastHit hit, dist) && hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }

            return found;
        }

        private static bool IsVisualRayBandClear(
            Transform owner,
            List<MeshCollider> proxyCols,
            Vector3 localCenter,
            bool longIsZ,
            float localL,
            float localY,
            float crossSpan,
            float yMargin,
            float lMargin)
        {
            float[] dl = { -lMargin, 0f, lMargin };
            float[] dy = { -yMargin, 0f, yMargin };
            for (int li = 0; li < dl.Length; li++)
            {
                for (int yi = 0; yi < dy.Length; yi++)
                {
                    Vector3 wpA = owner.TransformPoint(MakeLocalPoint(localCenter, longIsZ, localL + dl[li], -crossSpan, localY + dy[yi]));
                    Vector3 wpB = owner.TransformPoint(MakeLocalPoint(localCenter, longIsZ, localL + dl[li], crossSpan, localY + dy[yi]));
                    if (RaycastProxies(proxyCols, wpA, wpB, out _) || RaycastProxies(proxyCols, wpB, wpA, out _))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static Vector3 MakeLocalPoint(Vector3 localCenter, bool longIsZ, float l, float cross, float y)
        {
            return longIsZ
                ? new Vector3(localCenter.x + cross, y, localCenter.z + l)
                : new Vector3(localCenter.x + l, y, localCenter.z + cross);
        }

        private static bool TryComputeLocalAxisBounds(
            Transform root,
            List<MeshFilter> meshFilters,
            out Vector3 localCenter,
            out Vector3 localSize)
        {
            localCenter = Vector3.zero;
            localSize = Vector3.zero;
            bool hasAny = false;
            Bounds combined = default;
            Matrix4x4 worldToRoot = root.worldToLocalMatrix;

            for (int i = 0; i < meshFilters.Count; i++)
            {
                MeshFilter mf = meshFilters[i];
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 mat = worldToRoot * mf.transform.localToWorldMatrix;
                Vector3 ext = mb.extents;
                Vector3 c = mb.center;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 corner = mat.MultiplyPoint3x4(c + new Vector3(ext.x * sx, ext.y * sy, ext.z * sz));
                            if (!hasAny)
                            {
                                combined = new Bounds(corner, Vector3.zero);
                                hasAny = true;
                            }
                            else
                            {
                                combined.Encapsulate(corner);
                            }
                        }
                    }
                }
            }

            if (!hasAny)
            {
                return false;
            }

            localCenter = combined.center;
            localSize = combined.size;
            return true;
        }

        private static bool TryComputeRendererBounds(Transform root, out Bounds combined)
        {
            combined = default;
            bool hasBounds = false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            return hasBounds;
        }

        private static Collider FindFirstSolidCollider(Transform root)
        {
            Collider[] cols = root.GetComponentsInChildren<Collider>(false);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i].enabled && !cols[i].isTrigger)
                {
                    return cols[i];
                }
            }

            return null;
        }

        private static bool HasAncestorInSet(Transform t, HashSet<Transform> set)
        {
            Transform cur = t.parent;
            while (cur != null)
            {
                if (set.Contains(cur))
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        private static int CompareTransformsByPath(Transform a, Transform b)
        {
            return string.CompareOrdinal(GetPath(a), GetPath(b));
        }

        private static void AddToBucket<T>(Dictionary<string, List<T>> buckets, string key, T item)
        {
            if (!buckets.TryGetValue(key, out List<T> list))
            {
                list = new List<T>();
                buckets[key] = list;
            }

            list.Add(item);
        }

        private static List<T> RoundRobinSample<T>(Dictionary<string, List<T>> buckets, int maxCount)
        {
            var result = new List<T>(maxCount);
            var keys = new List<string>(buckets.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);

            int round = 0;
            bool addedAny = true;
            while (addedAny && result.Count < maxCount)
            {
                addedAny = false;
                for (int ki = 0; ki < keys.Count && result.Count < maxCount; ki++)
                {
                    List<T> list = buckets[keys[ki]];
                    if (round < list.Count)
                    {
                        result.Add(list[round]);
                        addedAny = true;
                    }
                }

                round++;
            }

            return result;
        }

        private static List<OpeningSample> RoundRobinOpeningsWithV6Priority(
            Dictionary<string, List<OpeningSample>> buckets,
            List<OpeningSample> v6All,
            int maxCount)
        {
            var result = new List<OpeningSample>(maxCount);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Round-robin all buckets (keys prefixed "0_V6_" come before "1_MOD_")
            List<OpeningSample> rr = RoundRobinSample(buckets, maxCount);
            for (int i = 0; i < rr.Count; i++)
            {
                OpeningSample s = rr[i];
                string k = $"{s.Zone.name}|F{s.Floor.FloorIndex}|{s.Opening.X}|{s.Opening.Z}|{s.Opening.Dir}|{s.Opening.Kind}";
                if (seen.Add(k))
                {
                    result.Add(s);
                }
            }

            // Guarantee V6 samples weren't starved if needed
            for (int i = 0; i < v6All.Count && result.Count < maxCount; i++)
            {
                OpeningSample s = v6All[i];
                string k = $"{s.Zone.name}|F{s.Floor.FloorIndex}|{s.Opening.X}|{s.Opening.Z}|{s.Opening.Dir}|{s.Opening.Kind}";
                if (seen.Add(k))
                {
                    result.Add(s);
                }
            }

            return result;
        }

        private static bool IsDoorKind(string kind)
        {
            return string.Equals(kind, "D_EXT", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "D_INT", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "OPEN", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOpenWindowKind(string kind)
        {
            return string.Equals(kind, "WIN", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "WIN_BROKEN", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "WIN_SHOP", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "W", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "W_LARGE", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(kind, "WINDOW", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsStrictFloorTileF(List<List<string>> tiles, int x, int z)
        {
            if (z < 0 || z >= tiles.Count)
            {
                return false;
            }

            List<string> row = tiles[z];
            if (row == null || x < 0 || x >= row.Count)
            {
                return false;
            }

            return string.Equals(row[x], "F", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsExteriorVoidTile(List<List<string>> tiles, int x, int z, int gridWidth, int gridDepth)
        {
            if (x < 0 || x >= gridWidth || z < 0 || z >= gridDepth)
            {
                return true;
            }

            if (z >= tiles.Count || tiles[z] == null || x >= tiles[z].Count)
            {
                return true;
            }

            string t = tiles[z][x];
            return string.IsNullOrEmpty(t) || string.Equals(t, "0", StringComparison.Ordinal);
        }

        private static string GetOppositeDir(string dir)
        {
            if (string.IsNullOrEmpty(dir))
            {
                return string.Empty;
            }

            switch (dir.Trim().ToUpperInvariant())
            {
                case "N": return "S";
                case "S": return "N";
                case "E": return "W";
                case "W": return "E";
                default: return string.Empty;
            }
        }

        private static string EdgeKey(int x, int z, string dir)
        {
            return $"{x},{z},{dir}";
        }

        private static bool TryGetDirectionVector(string dir, out int dx, out int dz)
        {
            dx = 0;
            dz = 0;
            if (string.IsNullOrEmpty(dir))
            {
                return false;
            }

            switch (dir.Trim().ToUpperInvariant())
            {
                case "N": dz = 1; return true;
                case "S": dz = -1; return true;
                case "E": dx = 1; return true;
                case "W": dx = -1; return true;
                default: return false;
            }
        }

        private static string ResolveBuildingJsonPath(string buildingsDir, string archetypesDir, string buildingId)
        {
            string direct = Path.Combine(buildingsDir, $"{buildingId}.json");
            if (File.Exists(direct))
            {
                return direct;
            }

            string arch = Path.Combine(archetypesDir, $"{buildingId}.json");
            if (File.Exists(arch))
            {
                return arch;
            }

            return null;
        }

        private static bool ContainsIgnoreCase(string text, string token)
        {
            return !string.IsNullOrEmpty(text) &&
                   text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasWordToken(string text, string token)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(token))
            {
                return false;
            }

            int start = 0;
            while (start <= text.Length - token.Length)
            {
                int idx = text.IndexOf(token, start, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    return false;
                }

                bool startOk = idx == 0 || !char.IsLetter(text[idx - 1]) || (char.IsLower(text[idx - 1]) && char.IsUpper(text[idx]));
                int end = idx + token.Length;
                bool endOk = end >= text.Length || !char.IsLetter(text[end]) || (char.IsLower(text[end - 1]) && char.IsUpper(text[end]));
                if (startOk && endOk)
                {
                    return true;
                }

                start = idx + 1;
            }

            return false;
        }

        private static string GetPath(Transform t)
        {
            if (t == null)
            {
                return "<null>";
            }

            var sb = new StringBuilder(t.name);
            Transform cur = t.parent;
            while (cur != null)
            {
                sb.Insert(0, '/');
                sb.Insert(0, cur.name);
                cur = cur.parent;
            }

            return sb.ToString();
        }

        private static string Fmt(Vector3 v) =>
            string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);

        private static string FormatFailures(string sceneName, List<string> failures, MapAuditStats stats)
        {
            var sb = new StringBuilder();
            sb.Append(sceneName).Append(" ballistic QA failed with ").Append(failures.Count).AppendLine(" issue(s):");
            if (stats != null && stats.FailureCountsByCategory.Count > 0)
            {
                sb.Append("  Categories: ");
                var keys = new List<string>(stats.FailureCountsByCategory.Keys);
                keys.Sort(StringComparer.Ordinal);
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(keys[i]).Append('=').Append(stats.FailureCountsByCategory[keys[i]]);
                }

                sb.AppendLine();
            }

            int show = Math.Min(failures.Count, MaxFailuresShown);
            for (int i = 0; i < show; i++)
            {
                sb.Append("  - ").AppendLine(failures[i]);
            }

            if (failures.Count > show)
            {
                sb.Append("  ... and ").Append(failures.Count - show).AppendLine(" more.");
            }

            return sb.ToString();
        }

        #endregion

        #region Data & MiniJson

        private sealed class MapAuditStats
        {
            public int VehiclesTested;
            public int VehicleTypesCovered;
            public int VehicleHoodRays;
            public int VehicleNonMetalSurfaces;
            public int DoorsTested;
            public int V6DoorsTested;
            public int DoorLeavesTested;
            public int WindowsTested;
            public int V6WindowsTested;
            public int AdjacentWallsTested;
            public int FencesTested;
            public int MetalWallsTested;
            public int HedgesTested;
            public int BridgeRailsTested;
            public int TreesTested;
            public int TreesSkipped;
            public int FurnitureTested;
            public int LootTested;
            public readonly Dictionary<string, int> FailureCountsByCategory = new Dictionary<string, int>(StringComparer.Ordinal);

            public void AddFailureCategory(string category)
            {
                FailureCountsByCategory.TryGetValue(category, out int current);
                FailureCountsByCategory[category] = current + 1;
            }
        }

        private sealed class OpeningSample
        {
            public BuildingEnemySpawnZone Zone;
            public BuildingLayoutDef Layout;
            public FloorLayoutDef Floor;
            public OpeningDef Opening;
            public int Dx;
            public int Dz;
            public float EdgeCenterX;
            public float EdgeCenterZ;
            public bool IsTwoCell;
            public bool IsV6;
            public HashSet<string> EdgeMap;
        }

        private sealed class BuildingLayoutDef
        {
            public string ArchitecturePipeline;
            public float CellSize;
            public float FloorHeight;
            public int GridWidth;
            public int GridDepth;
            public readonly List<FloorLayoutDef> Floors = new List<FloorLayoutDef>();
        }

        private sealed class FloorLayoutDef
        {
            public int FloorIndex;
            public readonly List<List<string>> Tiles = new List<List<string>>();
            public readonly List<OpeningDef> Openings = new List<OpeningDef>();
        }

        private sealed class OpeningDef
        {
            public int X;
            public int Z;
            public string Dir;
            public string Kind;
            public string PortalGroup;
        }

        private static BuildingLayoutDef ParseBuildingLayout(string json)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null)
            {
                return null;
            }

            var def = new BuildingLayoutDef
            {
                ArchitecturePipeline = GetString(root, "architecturePipeline"),
                CellSize = GetFloat(root, "gridCellSizeMeters", 2.0f),
                FloorHeight = GetFloat(root, "floorHeightMeters", 3.5f),
                GridWidth = GetInt(root, "gridWidth", 0),
                GridDepth = GetInt(root, "gridDepth", 0)
            };

            if (root.TryGetValue("floors", out object floorsObj) && floorsObj is List<object> floorsList)
            {
                for (int fi = 0; fi < floorsList.Count; fi++)
                {
                    if (!(floorsList[fi] is Dictionary<string, object> floorDict))
                    {
                        continue;
                    }

                    var fl = new FloorLayoutDef
                    {
                        FloorIndex = GetInt(floorDict, "floorIndex", fi)
                    };

                    if (floorDict.TryGetValue("tiles", out object tilesObj) && tilesObj is List<object> tilesRows)
                    {
                        for (int rz = 0; rz < tilesRows.Count; rz++)
                        {
                            if (!(tilesRows[rz] is List<object> rowList))
                            {
                                continue;
                            }

                            var row = new List<string>(rowList.Count);
                            for (int cx = 0; cx < rowList.Count; cx++)
                            {
                                row.Add(rowList[cx] != null ? Convert.ToString(rowList[cx], CultureInfo.InvariantCulture) : string.Empty);
                            }

                            fl.Tiles.Add(row);
                        }
                    }

                    if (floorDict.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
                    {
                        for (int oi = 0; oi < opsList.Count; oi++)
                        {
                            if (!(opsList[oi] is Dictionary<string, object> opDict))
                            {
                                continue;
                            }

                            fl.Openings.Add(new OpeningDef
                            {
                                X = GetInt(opDict, "x", 0),
                                Z = GetInt(opDict, "z", 0),
                                Dir = GetString(opDict, "dir"),
                                Kind = GetString(opDict, "kind"),
                                PortalGroup = GetString(opDict, "portalGroup")
                            });
                        }
                    }

                    def.Floors.Add(fl);
                }
            }

            return def;
        }

        private static string GetString(Dictionary<string, object> dict, string key) =>
            dict.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : string.Empty;

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback) =>
            dict.TryGetValue(key, out object v) && v != null ? ToInt(v) : fallback;

        private static float GetFloat(Dictionary<string, object> dict, string key, float fallback) =>
            dict.TryGetValue(key, out object v) && v != null ? Convert.ToSingle(v, CultureInfo.InvariantCulture) : fallback;

        private static int ToInt(object v) =>
            v is double d ? (int)Math.Round(d) : Convert.ToInt32(v, CultureInfo.InvariantCulture);

        /// <summary>
        /// Minimal dependency-free JSON parser for building layout files.
        /// </summary>
        private static class MiniJson
        {
            public static object Parse(string text)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return null;
                }

                int idx = 0;
                return ParseValue(text, ref idx);
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                {
                    return null;
                }

                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
                if (c == 'f' && i + 5 <= s.Length && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
                if (c == 'n' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { i++; break; }
                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    dict[key] = ParseValue(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++;
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    list.Add(ParseValue(s, ref i));
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 4 <= s.Length &&
                                    int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                {
                                    sb.Append((char)code);
                                    i += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length)
                {
                    char c = s[i];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = s.Substring(start, i - start);
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
        }

        #endregion
    }
}
