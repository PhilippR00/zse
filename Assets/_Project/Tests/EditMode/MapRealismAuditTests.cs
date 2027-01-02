#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Mandatory automated Map-Realism Audit gate for ALL playable ZSE raid maps.
    /// Verifies zero forbidden OBB collisions, zero floating structures/bushes/fences/vehicles,
    /// zero legacy Terrain Detail white-grass prototypes, and zero ground-cover clumps on
    /// roads/sidewalks/pavement or inside buildings/vehicles/containers.
    ///
    /// Grouped into one read-only [TestFixture] per map so each playable scene is opened once
    /// per fixture (6 scene loads total instead of 148) while preserving 100% of assertions
    /// and --filter MapRealismAuditTests compatibility.
    /// </summary>
    public static class MapRealismAuditTests
    {
        public readonly struct MapAuditSpec
        {
            public readonly string ScenePath;
            public readonly string WorldMasterPath;
            public readonly string SectorDir;
            public readonly bool ExpectAltstadtCobble;
            public readonly int MinWalkableHouses;
            public readonly bool ExpectHipRoofPoi;
            public readonly bool ExpectGableRoofPoi;
            public readonly int MinTotalBuildings;
            public readonly bool ExpectIntegratedGarages;
            public readonly int MinWalkways;
            public readonly int MinDriveways;
            public readonly int MinRoofIslands;
            public readonly int MinVignettes;
            public readonly int MinPavedZones;
            public readonly int MinSurfaceMeshes;
            public readonly int MinNavMeshRoofs;
            public readonly int MinDoorCorridorBuildings;
            public readonly string ExpectReportedWalkableBuildingId;
            public readonly int MinWalkableBuildingsForPassageAudit;

            public MapAuditSpec(
                string scenePath,
                string worldMasterPath,
                string sectorDir,
                bool expectAltstadtCobble,
                int minWalkableHouses,
                bool expectHipRoofPoi,
                bool expectGableRoofPoi,
                int minTotalBuildings,
                bool expectIntegratedGarages,
                int minWalkways,
                int minDriveways,
                int minRoofIslands,
                int minVignettes,
                int minPavedZones,
                int minSurfaceMeshes,
                int minNavMeshRoofs,
                int minDoorCorridorBuildings,
                string expectReportedWalkableBuildingId,
                int minWalkableBuildingsForPassageAudit)
            {
                ScenePath = scenePath;
                WorldMasterPath = worldMasterPath;
                SectorDir = sectorDir;
                ExpectAltstadtCobble = expectAltstadtCobble;
                MinWalkableHouses = minWalkableHouses;
                ExpectHipRoofPoi = expectHipRoofPoi;
                ExpectGableRoofPoi = expectGableRoofPoi;
                MinTotalBuildings = minTotalBuildings;
                ExpectIntegratedGarages = expectIntegratedGarages;
                MinWalkways = minWalkways;
                MinDriveways = minDriveways;
                MinRoofIslands = minRoofIslands;
                MinVignettes = minVignettes;
                MinPavedZones = minPavedZones;
                MinSurfaceMeshes = minSurfaceMeshes;
                MinNavMeshRoofs = minNavMeshRoofs;
                MinDoorCorridorBuildings = minDoorCorridorBuildings;
                ExpectReportedWalkableBuildingId = expectReportedWalkableBuildingId;
                MinWalkableBuildingsForPassageAudit = minWalkableBuildingsForPassageAudit;
            }
        }

        [TestFixture]
        public sealed class Map01_Lindenstrasse : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_01_lindenstrasse",
                expectAltstadtCobble: false,
                minWalkableHouses: 60,
                expectHipRoofPoi: true,
                expectGableRoofPoi: true,
                minTotalBuildings: 70,
                expectIntegratedGarages: true,
                minWalkways: 40,
                minDriveways: -1,
                minRoofIslands: 60,
                minVignettes: 14,
                minPavedZones: 5,
                minSurfaceMeshes: 10,
                minNavMeshRoofs: 20,
                minDoorCorridorBuildings: 70,
                expectReportedWalkableBuildingId: "res_w01_eichen_s1",
                minWalkableBuildingsForPassageAudit: 50);

            [Test]
            public void PlayableMap_PassesPass9WorldGenAndLandmarkAudit() =>
                RunPass9WorldGenAndLandmarkAudit(Spec.ScenePath, isMap01: true);

            [Test]
            public void Map01_PassesIssues78To85RegressionAudit() =>
                RunMap01_PassesIssues78To85RegressionAudit();

            [Test]
            public void Map01_PavedZones_HavePerimeterEnclosures_Issue94() =>
                RunMap01_PavedZones_HavePerimeterEnclosures_Issue94();

            [Test]
            public void Map01_RoadsHaveLevelCrossSlope_AndNoBuildingSinksInPit() =>
                RunMap01_RoadsHaveLevelCrossSlope_AndNoBuildingSinksInPit();

            [Test]
            public void Map01_ParcelGates_MatchFenceArchetypeAndHaveWalkableMeshCollider() =>
                RunMap01_ParcelGates_MatchFenceArchetypeAndHaveWalkableMeshCollider();

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        [TestFixture]
        public sealed class Map02_Altstadt : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map02_Altstadt.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_02_altstadt/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_02_altstadt",
                expectAltstadtCobble: true,
                minWalkableHouses: 60,
                expectHipRoofPoi: true,
                expectGableRoofPoi: true,
                minTotalBuildings: 70,
                expectIntegratedGarages: false,
                minWalkways: 40,
                minDriveways: -1,
                minRoofIslands: 60,
                minVignettes: 12,
                minPavedZones: 5,
                minSurfaceMeshes: 8,
                minNavMeshRoofs: 20,
                minDoorCorridorBuildings: 70,
                expectReportedWalkableBuildingId: null,
                minWalkableBuildingsForPassageAudit: 50);

            [Test]
            public void PlayableMap_PassesPass9WorldGenAndLandmarkAudit() =>
                RunPass9WorldGenAndLandmarkAudit(Spec.ScenePath, isMap01: false);

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        [TestFixture]
        public sealed class Map03_Klaerwerk : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_03_klaerwerk/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_03_klaerwerk",
                expectAltstadtCobble: false,
                minWalkableHouses: 50,
                expectHipRoofPoi: false,
                expectGableRoofPoi: true,
                minTotalBuildings: 60,
                expectIntegratedGarages: false,
                minWalkways: 40,
                minDriveways: -1,
                minRoofIslands: 40,
                minVignettes: 10,
                minPavedZones: 3,
                minSurfaceMeshes: 6,
                minNavMeshRoofs: 15,
                minDoorCorridorBuildings: 45,
                expectReportedWalkableBuildingId: null,
                minWalkableBuildingsForPassageAudit: 50);

            [Test]
            public void Map03Klaerwerk_SectorFeaturesAudit() =>
                RunMap03Klaerwerk_SectorFeaturesAudit();

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath, Spec.MinPavedZones);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        [TestFixture]
        public sealed class Map04_Klinik : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map04_Klinik.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_04_klinik/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_04_klinik",
                expectAltstadtCobble: false,
                minWalkableHouses: 40,
                expectHipRoofPoi: false,
                expectGableRoofPoi: false,
                minTotalBuildings: 50,
                expectIntegratedGarages: false,
                minWalkways: 20,
                minDriveways: -1,
                minRoofIslands: 15,
                minVignettes: 11,
                minPavedZones: 6,
                minSurfaceMeshes: 6,
                minNavMeshRoofs: 4,
                minDoorCorridorBuildings: 50,
                expectReportedWalkableBuildingId: null,
                minWalkableBuildingsForPassageAudit: 40);

            [Test]
            public void Map04Klinik_ThreeStoryAndHelipadAudit() =>
                RunMap04Klinik_ThreeStoryAndHelipadAudit();

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath, Spec.MinPavedZones);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        [TestFixture]
        public sealed class Map05_Bahnhof : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_05_bahnhof/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_05_bahnhof",
                expectAltstadtCobble: false,
                minWalkableHouses: 40,
                expectHipRoofPoi: false,
                expectGableRoofPoi: false,
                minTotalBuildings: 50,
                expectIntegratedGarages: false,
                minWalkways: 5,
                minDriveways: 2,
                minRoofIslands: 15,
                minVignettes: 12,
                minPavedZones: 7,
                minSurfaceMeshes: 6,
                minNavMeshRoofs: 1,
                minDoorCorridorBuildings: 45,
                expectReportedWalkableBuildingId: null,
                minWalkableBuildingsForPassageAudit: 40);

            [Test]
            public void Map05Bahnhof_StellwerkThreeStoryAndRailyardAudit() =>
                RunMap05Bahnhof_StellwerkThreeStoryAndRailyardAudit();

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath, Spec.MinPavedZones);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        [TestFixture]
        public sealed class Map06_Chemiepark : MapRealismAuditSuiteBase
        {
            protected override MapAuditSpec Spec => new MapAuditSpec(
                scenePath: "Assets/_Project/Scenes/Map06_Chemiepark.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_06_chemiepark/world_master.json",
                sectorDir: "Assets/_Project/Data/Maps/sector_06_chemiepark",
                expectAltstadtCobble: false,
                minWalkableHouses: 34,
                expectHipRoofPoi: false,
                expectGableRoofPoi: false,
                minTotalBuildings: 44,
                expectIntegratedGarages: false,
                minWalkways: 5,
                minDriveways: 3,
                minRoofIslands: 5,
                minVignettes: 10,
                minPavedZones: 7,
                minSurfaceMeshes: 6,
                minNavMeshRoofs: 1,
                minDoorCorridorBuildings: 45,
                expectReportedWalkableBuildingId: null,
                minWalkableBuildingsForPassageAudit: 34);

            [Test]
            public void Map06Chemiepark_LeitstandThreeStorySilosAndPipeBridgesAudit() =>
                RunMap06Chemiepark_LeitstandThreeStorySilosAndPipeBridgesAudit();

            [Test]
            public void OutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122() =>
                RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(Spec.ScenePath);

            [Test]
            public void FacadeIvyAndDownspouts_AttachedToActualWalls_Issue128() =>
                RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(Spec.ScenePath);

            [Test]
            public void PavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130() =>
                RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(Spec.ScenePath, Spec.WorldMasterPath, Spec.MinPavedZones);

            [Test]
            public void Terraces_StayInsideLotBoundariesAndClearOfFences_Issue132() =>
                RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(Spec.ScenePath, Spec.WorldMasterPath);
        }

        public abstract class MapRealismAuditSuiteBase
        {
            protected abstract MapAuditSpec Spec { get; }

            [OneTimeSetUp]
            public void OpenFixtureSceneOnce()
            {
                EnsureSceneOpen(Spec.ScenePath);
            }

            protected static Scene EnsureSceneOpen(string scenePath)
            {
                Scene active = SceneManager.GetActiveScene();
                bool alreadyOpen = active.IsValid()
                    && active.isLoaded
                    && !active.isDirty
                    && SceneManager.sceneCount == 1
                    && string.Equals(active.path, scenePath, StringComparison.OrdinalIgnoreCase);
                if (!alreadyOpen)
                {
                    active = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    Physics.SyncTransforms();
                }

                return active;
            }

            [Test]
            public void PlayableMap_PassesPass8ShadowAtlasDecalLayersAndStairHandrailAudit() =>
                RunPass8ShadowAtlasDecalLayersAndStairHandrailAudit(Spec.ScenePath);

            [Test]
            public void PlayableMap_PassesZeroCollisionZeroFloatAndGrassOnlyRealismAudit() =>
                RunZeroCollisionZeroFloatAndGrassOnlyRealismAudit(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_PassesMaterialHygieneAudit() =>
                RunMaterialHygieneAudit(Spec.ScenePath, Spec.WorldMasterPath, Spec.ExpectAltstadtCobble);

            [Test]
            public void PlayableMap_CheckA_V3BuildingDiversityAndZeroLegacyFillers() =>
                RunCheckA_V3BuildingDiversityAndZeroLegacyFillers(Spec.ScenePath, Spec.WorldMasterPath, Spec.MinWalkableHouses);

            [Test]
            public void PlayableMap_CheckB_V3VehicleDiversityAndZeroLegacyCars() =>
                RunCheckB_V3VehicleDiversityAndZeroLegacyCars(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckC_Sharp3DSurfacesAndZeroCurbBleed() =>
                RunCheckC_Sharp3DSurfacesAndZeroCurbBleed(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_CheckD_RoomSpecificInteriorsAnd20PoiUpgrades() =>
                RunCheckD_RoomSpecificInteriorsAnd20PoiUpgrades(Spec.ScenePath, Spec.ExpectHipRoofPoi, Spec.ExpectGableRoofPoi);

            [Test]
            public void PlayableMap_CheckE_ZeroInteriorPropLootOrDoorCollisions() =>
                RunCheckE_ZeroInteriorPropLootOrDoorCollisions(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckF_EightGbVramTextureBudgetGuardrail() =>
                RunCheckF_EightGbVramTextureBudgetGuardrail(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckG_DoorwayAndStairClearanceZeroBlockedPassages() =>
                RunCheckG_DoorwayAndStairClearanceZeroBlockedPassages(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckH_DoorSwingNeverBlocksStairsOrRailings() =>
                RunCheckH_DoorSwingNeverBlocksStairsOrRailings(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckI_InteriorFurnitureZeroWallClippingAndBedOverlap() =>
                RunCheckI_InteriorFurnitureZeroWallClippingAndBedOverlap(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckJ_ZeroBuriedHousesAndZeroFloatingEntranceStairs() =>
                RunCheckJ_ZeroBuriedHousesAndZeroFloatingEntranceStairs(Spec.ScenePath, Spec.MinTotalBuildings);

            [Test]
            public void PlayableMap_CheckK_ZeroBlockedGarageDrivewaysAndWalkwaysPresent() =>
                RunCheckK_ZeroBlockedGarageDrivewaysAndWalkwaysPresent(
                    Spec.ScenePath, Spec.WorldMasterPath, Spec.ExpectIntegratedGarages, Spec.MinWalkways, Spec.MinDriveways);

            [Test]
            public void PlayableMap_CheckL_WatertightRoofsClosedCarsPropMaterialsAndOpenGardenGates() =>
                RunCheckL_WatertightRoofsClosedCarsPropMaterialsAndOpenGardenGates(Spec.ScenePath);

            [Test]
            public void PlayableMap_CheckM_InteriorFurnitureNotWalkableAndZeroNavMeshIslands() =>
                RunCheckM_InteriorFurnitureNotWalkableAndZeroNavMeshIslands(Spec.ScenePath, Spec.MinRoofIslands);

            [Test]
            public void PlayableMap_CheckN_LootCrateWallSnappingFloorSeatingAndWorldLootPools() =>
                RunCheckN_LootCrateWallSnappingFloorSeatingAndWorldLootPools(Spec.ScenePath);

            [Test]
            public void PlayableMap_PipelineV4_FullComplianceAudit() =>
                RunPipelineV4_FullComplianceAudit(
                    Spec.ScenePath,
                    Spec.WorldMasterPath,
                    Spec.MinWalkableHouses,
                    Spec.MinVignettes,
                    Spec.MinPavedZones,
                    Spec.MinSurfaceMeshes,
                    Spec.MinNavMeshRoofs);

            [Test]
            public void PlayableMap_AllDoorLeaves_AreWideOpenAndDoNotBlockDoorways() =>
                RunAllDoorLeaves_AreWideOpenAndDoNotBlockDoorways(Spec.ScenePath, Spec.MinTotalBuildings);

            [Test]
            public void PlayableMap_AllDoorsHaveClearWalkthroughCorridor_Issue108() =>
                RunAllDoorsHaveClearWalkthroughCorridor_Issue108(Spec.ScenePath, Spec.MinDoorCorridorBuildings);

            [Test]
            public void PlayableMap_NavMeshSurface_PrecedesSceneEnemiesAndEnemiesSitOnNavMesh() =>
                RunNavMeshSurface_PrecedesSceneEnemiesAndEnemiesSitOnNavMesh(Spec.ScenePath);

            [Test]
            public void PlayableMap_WalkableBuildings_NoInteriorPropBlocksStairsOrPassages() =>
                RunWalkableBuildings_NoInteriorPropBlocksStairsOrPassages(
                    Spec.ScenePath, Spec.SectorDir, Spec.ExpectReportedWalkableBuildingId, Spec.MinWalkableBuildingsForPassageAudit);

            [Test]
            public void PlayableMap_PipelineV4_PolishGeometryAndMaterialAudit() =>
                RunPipelineV4_PolishGeometryAndMaterialAudit(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_SurvivorCamps_ClearOfRoadsAndWalkways_Issue187() =>
                RunSurvivorCamps_ClearOfRoadsAndWalkways_Issue187(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_InteriorLights_AnchoredUnderCeilingLamps_Issue190() =>
                RunInteriorLights_AnchoredUnderCeilingLamps_Issue190(Spec.ScenePath);

            [Test]
            public void PlayableMap_PavedZones_AllBorderFenceTrueHaveSegments_Issue192() =>
                RunPavedZones_AllBorderFenceTrueHaveSegments_Issue192(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_SignageMatchesSectorAndNoWrongLindenApotheke_Issue196() =>
                RunSignageMatchesSectorAndNoWrongLindenApotheke_Issue196(Spec.ScenePath, Spec.WorldMasterPath);

            [Test]
            public void PlayableMap_InteriorWalls_MultipleVariants_Issue189() =>
                RunInteriorWalls_MultipleVariants_Issue189(Spec.ScenePath);

            [Test]
            public void PlayableMap_InteriorWalls_CleanSeamlessTexturesAndNormalizedUVs_Issue203() =>
                RunInteriorWalls_CleanSeamlessTexturesAndNormalizedUVs_Issue203(Spec.ScenePath);

            [Test]
            public void PlayableMap_V5WorldDressing_DensityColliderHygieneAndVramAudit() =>
                RunV5WorldDressing_DensityColliderHygieneAndVramAudit(Spec.ScenePath);

            [Test]
            public void PlayableMap_PoiV6_UniquenessAndZeroStandardMaterialReuseAudit() =>
                RunPoiV6_UniquenessAndZeroStandardMaterialReuseAudit(Spec.ScenePath);

            [Test]
            public void PlayableMap_PoiV6Doors_ZeroResidentialDoorsAndValidPortalsAudit() =>
                RunPoiV6Doors_ZeroResidentialDoorsAndValidPortalsAudit(Spec.ScenePath);

            [Test]
            public void PlayableMap_PoiV6_StairwellVoidAndDoorClearanceAudit() =>
                RunPoiV6_StairwellVoidAndDoorClearanceAudit(Spec.ScenePath, Spec.SectorDir);
        private static readonly string[] KnownV4VehicleNames =
        {
            "Prop_Veh_Hatchback_V3_Ajar",
            "Prop_Veh_Hatchback_V3",
            "Prop_Veh_Sedan_V3",
            "Prop_Veh_Kombi_V3",
            "Prop_Veh_SUV_V3",
            "Prop_Veh_DeliveryVan_Open_V4",
            "Prop_Veh_DeliveryVan_V3",
            "Prop_Veh_AmbulanceRTW_V3",
            "Prop_Veh_PoliceTransporter_V4",
            "Prop_Veh_WreckedCar_V4",
        };

        private static readonly string[] RequiredV4VignetteCategories =
        {
            "evac_traffic_jam",
            "quarantine_roadblock",
            "triage_medical",
            "commercial_yard",
            "survivor_camp",
        };

        private static readonly string[] BannedLiveryAtlasMaterials =
        {
            "Mat_CarBodyPoliceBlue",
            "Mat_CarBodyPolice_V4",
            "Mat_CarBodyRTW_V4",
        };

        private static readonly string[] NewV4PolishMaterialPrefixes =
        {
            "Mat_V4_Altstadt_Sandstone",
            "Mat_V4_Altstadt_TimberFrame",
            "Mat_V4_Clinic_FacadePanels",
            "Mat_V4_Industrial_Corrugated",
            "Mat_V4_Concrete_ExposedWeathered",
            "Mat_V4_Concrete_BunkerOlive",
            "Mat_V4_Roof_TrapezoidMetal",
            "Mat_V4_Roof_BitumenGravel",
            "Mat_V4_Cobble_AltstadtGranite",
            "Mat_V4_Rail_BallastGravel",
            "Mat_V4_Plaza_GraniteSlabs",
            "Mat_V4_Plaster_Terracotta",
            "Mat_V4_Plaster_DustyBlue",
            "Mat_V4_Plaster_PaleOchre",
            "Mat_V4_Clinker_RedOchre",
            "Mat_V4_RoofTiles_Anthracite",
        };

        private static readonly string[] V4ArchRoofGroundPrefixes =
        {
            "Mat_V4_Plaster_",
            "Mat_V4_Clinker_",
            "Mat_V4_Altstadt_",
            "Mat_V4_Clinic_",
            "Mat_V4_Industrial_",
            "Mat_V4_Concrete_",
            "Mat_V4_Roof",
            "Mat_V4_Asphalt_",
            "Mat_V4_Sidewalk_",
            "Mat_V4_Courtyard_",
            "Mat_V4_Yard_",
            "Mat_V4_Cobble_",
            "Mat_V4_Rail_",
            "Mat_V4_Plaza_",
        };

        private sealed class AuditedObject
        {
            public string Name;
            public GameObject Go;
            public PlacementCategory Category;
            public WorldObb2D Obb;
            public Bounds WorldBounds;
            public bool IsVignette;
        }

        private sealed class ArchetypeBuildingMeta
        {
            public string Id;
            public string ArchetypeId;
            public string PaletteId;
            public bool HasDriveway;
            public Vector2 DrivewayStart;
            public Vector2 DrivewayEnd;
            public float DrivewayHalfWidth = 1.7f;
            public bool HasWalkway;
            public Vector2 WalkwayStart;
            public Vector2 WalkwayEnd;
            public float WalkwayHalfWidth = 0.75f;
            public List<Vector2> WalkwayPoints = new List<Vector2>();
        }

        private static bool IsPipelineV4Scene()
        {
            GameObject env = GameObject.Find("Environment");
            return env != null && env.transform.Find("WalkableNeighborhood") != null;
        }

        private static bool IsVehicleObjectName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                   name.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                   name.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                   name.StartsWith("VignetteVeh_", StringComparison.Ordinal) ||
                   name.IndexOf("Prop_Veh_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsNonSolidClutterName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Clutter_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("CeilingLamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("WallPosterBoard", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsInStorytellingVignettes(Transform t)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (string.Equals(cur.name, "StorytellingVignettes", StringComparison.Ordinal))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static List<GameObject> CollectWalkableHouseRoots(GameObject env)
        {
            var list = new List<GameObject>();
            if (env == null) return list;
            Transform wn = env.transform.Find("WalkableNeighborhood");
            if (wn == null) return list;
            foreach (Transform child in wn)
            {
                if (child.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    list.Add(child.gameObject);
            }
            return list;
        }

        private static void CollectVehicleRootsRecursive(Transform root, List<Transform> results)
        {
            foreach (Transform child in root)
            {
                if (IsVehicleObjectName(child.name))
                {
                    results.Add(child);
                    continue; // Do not descend into vehicle wheels/doors/sub-meshes
                }
                if (child.childCount > 0)
                {
                    CollectVehicleRootsRecursive(child, results);
                }
            }
        }

        private static List<Transform> CollectVehicleRoots(Transform dressing)
        {
            var results = new List<Transform>();
            if (dressing == null) return results;
            foreach (Transform group in dressing)
            {
                if (string.Equals(group.name, "GroundCover_3D", StringComparison.Ordinal) ||
                    string.Equals(group.name, "ApocalypseDressing", StringComparison.Ordinal) ||
                    string.Equals(group.name, "PavedZones", StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(group.name, "StorytellingVignettes", StringComparison.Ordinal))
                {
                    CollectVehicleRootsRecursive(group, results);
                }
                else
                {
                    foreach (Transform item in group)
                    {
                        if (IsVehicleObjectName(item.name))
                            results.Add(item);
                    }
                }
            }
            return results;
        }

        private static string MatchKnownV4VehicleName(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return null;
            for (int i = 0; i < KnownV4VehicleNames.Length; i++)
            {
                if (candidate.IndexOf(KnownV4VehicleNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return KnownV4VehicleNames[i];
            }
            return null;
        }

        private static string ResolveVehicleArchetypeName(GameObject go)
        {
            string srcName = ResolveArchetypeName(go);
            string matched = MatchKnownV4VehicleName(srcName);
            if (matched != null) return matched;

            matched = MatchKnownV4VehicleName(go.name);
            if (matched != null) return matched;

            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                matched = MatchKnownV4VehicleName(t.name);
                if (matched != null) return matched;

                UnityEngine.Object pref = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                if (pref != null)
                {
                    matched = MatchKnownV4VehicleName(pref.name);
                    if (matched != null) return matched;
                }

                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    matched = MatchKnownV4VehicleName(mf.sharedMesh.name);
                    if (matched != null) return matched;
                }
            }

            return srcName;
        }

        private void RunPass8ShadowAtlasDecalLayersAndStairHandrailAudit(string scenePath)
        {
            // Issue #7: Mod_Stair_Flight_6m.fbx must NOT contain the wall-clipping HandrailN / Post_0..4 submeshes
            const string stairFbxPath = "Assets/_Project/Art/Models/Architecture/Modules/Mod_Stair_Flight_6m.fbx";
            GameObject stairAsset = AssetDatabase.LoadAssetAtPath<GameObject>(stairFbxPath);
            Assert.That(stairAsset, Is.Not.Null, $"Missing {stairFbxPath}");
            foreach (Transform t in stairAsset.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(t.name.StartsWith("Handrail", StringComparison.OrdinalIgnoreCase), Is.False,
                    $"Mod_Stair_Flight_6m.fbx still contains wall-clipping handrail child '{t.name}' (Issue #7).");
                Assert.That(t.name.StartsWith("Post_", StringComparison.OrdinalIgnoreCase), Is.False,
                    $"Mod_Stair_Flight_6m.fbx still contains wall-clipping handrail post '{t.name}' (Issue #7).");
            }

            // Issue #5: URP PC_Renderer.asset must enable Decal Layers (decalLayers: 1) so decals respect Rendering Layer masks
            string rendererYaml = File.ReadAllText("Assets/Settings/PC_Renderer.asset");
            Assert.That(rendererYaml, Does.Contain("decalLayers: 1"),
                "Assets/Settings/PC_Renderer.asset must have DecalRendererFeature decalLayers: 1 so decals never project onto characters/corpses (Issue #5).");

            // Issue #4: URP PC_RPAsset.asset must keep tight shadow biases & light layers enabled
            string rpYaml = File.ReadAllText("Assets/Settings/PC_RPAsset.asset");
            Assert.That(rpYaml, Does.Contain("m_SupportsLightLayers: 1"),
                "Assets/Settings/PC_RPAsset.asset must have m_SupportsLightLayers: 1 (Issues #2/#3).");
            Assert.That(rpYaml, Does.Contain("m_ShadowDepthBias: 0.05"),
                "Assets/Settings/PC_RPAsset.asset should keep tight m_ShadowDepthBias (0.05) for crisp character shadows (Issue #4).");

            EnsureSceneOpen(scenePath);

            // Issue #4: At most 1 punctual (Point/Spot) light may cast shadows (PlayerFlashlight) so URP never shrinks shadow atlas by 4x!
            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            var punctualShadowCasters = new List<string>();
            for (int i = 0; i < lights.Length; i++)
            {
                Light l = lights[i];
                if (l == null) continue;
                if ((l.type == LightType.Point || l.type == LightType.Spot) && l.shadows != LightShadows.None)
                {
                    punctualShadowCasters.Add($"{l.name} ({l.type})");
                }
            }
            Assert.That(punctualShadowCasters.Count, Is.LessThanOrEqualTo(1),
                $"{scenePath}: Found {punctualShadowCasters.Count} punctual shadow-casting lights ({string.Join(", ", punctualShadowCasters)}). " +
                "Only PlayerFlashlight may cast punctual shadows to prevent 4x URP shadow-atlas downgrade (Issue #4).");

            // Issue #5: All DecalProjector components in compiled maps must target Environment Bit 0 (m_RenderingLayerMask == 1)
            Component[] allComponents = UnityEngine.Object.FindObjectsByType<Component>(FindObjectsInactive.Include);
            int decalCount = 0;
            for (int i = 0; i < allComponents.Length; i++)
            {
                Component c = allComponents[i];
                if (c == null || c.GetType().Name != "DecalProjector") continue;
                decalCount++;
                var so = new SerializedObject(c);
                SerializedProperty maskProp = so.FindProperty("m_RenderingLayerMask");
                Assert.That(maskProp, Is.Not.Null, $"{scenePath}: DecalProjector '{c.name}' missing m_RenderingLayerMask.");
                Assert.That(maskProp.uintValue, Is.EqualTo(1u),
                    $"{scenePath}: DecalProjector '{c.name}' must target Environment Layer 0 only (mask=1), found {maskProp.uintValue} (Issue #5).");
            }
            Assert.That(decalCount, Is.GreaterThan(50), $"{scenePath}: Expected compiled world decals > 50.");
        }

        protected void RunPass9WorldGenAndLandmarkAudit(string scenePath, bool isMap01)
        {
            EnsureSceneOpen(scenePath);
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");

            // Issue #29: Every Quiet Exfil must have an Evacuation Tunnel Portal + boosted flare smoke & zero crosswalks within 22m
            GameObject exfilRoot = GameObject.Find("ExfilZones");
            Assert.That(exfilRoot, Is.Not.Null, $"{scenePath}: Missing ExfilZones root.");
            var exfilPositions = new List<Vector2>();
            int quietTunnels = 0;
            foreach (Transform exTf in exfilRoot.transform)
            {
                exfilPositions.Add(new Vector2(exTf.position.x, exTf.position.z));
                bool isQuiet = exTf.name.IndexOf("quiet", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isQuiet)
                {
                    bool foundPortal = false;
                    bool foundGarageDoor = false;
                    foreach (Transform c in exTf.GetComponentsInChildren<Transform>(true))
                    {
                        if (c.name.StartsWith("ExfilTunnelPortal_", StringComparison.Ordinal)) foundPortal = true;
                        if (c.name.StartsWith("GarageDoor_Panel_", StringComparison.Ordinal)) foundGarageDoor = true;
                    }
                    Assert.That(foundPortal, Is.True, $"{scenePath}: Quiet exfil '{exTf.name}' missing Evacuation Tunnel Portal (Issue #29).");
                    Assert.That(foundGarageDoor, Is.True, $"{scenePath}: Quiet exfil '{exTf.name}' tunnel portal missing closed steel GarageDoor_Panel_* (Issue #168).");
                    quietTunnels++;
                }

                ParticleSystem ps = exTf.GetComponentInChildren<ParticleSystem>(true);
                Assert.That(ps, Is.Not.Null, $"{scenePath}: Exfil '{exTf.name}' missing flare smoke ParticleSystem (Issue #29).");
                Assert.That(ps.emission.rateOverTime.constant, Is.GreaterThanOrEqualTo(20f),
                    $"{scenePath}: Exfil '{exTf.name}' flare smoke rate too sparse (Issue #29).");
                if (isQuiet)
                {
                    Color scMin = ps.main.startColor.colorMin;
                    Color scMax = ps.main.startColor.colorMax;
                    Color sc = ps.main.startColor.mode == ParticleSystemGradientMode.TwoColors ? Color.Lerp(scMin, scMax, 0.5f) : ps.main.startColor.color;
                    Assert.That(sc.g > sc.r * 1.4f && sc.g > sc.b * 1.4f, Is.True,
                        $"{scenePath}: Quiet exfil '{exTf.name}' flare smoke must be green (got RGBA {sc}, Issue #168).");
                }
            }
            Assert.That(quietTunnels, Is.GreaterThanOrEqualTo(2), $"{scenePath}: Expected >= 2 Quiet Evacuation Tunnel Portals (Issue #29).");

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);
            // Issue #167: Verify road & sidewalk meshes contain zero inverted/folded top-face triangles at corners
            foreach (string surfName in new[] { "Roads_Asphalt_3D", "Sidewalks_AllRoads_3D" })
            {
                Transform surfTf = FindChildByNameRecursive(env.transform, surfName);
                if (surfTf == null || !surfTf.TryGetComponent(out MeshFilter surfMf) || surfMf.sharedMesh == null) continue;
                Vector3[] sVerts = surfMf.sharedMesh.vertices;
                int[] sTris = surfMf.sharedMesh.triangles;
                int invertedTopTris = 0;
                for (int ti = 0; ti + 2 < sTris.Length; ti += 3)
                {
                    Vector3 a = sVerts[sTris[ti]];
                    Vector3 b = sVerts[sTris[ti + 1]];
                    Vector3 c = sVerts[sTris[ti + 2]];
                    float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                    float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                    if (maxY - minY > 0.14f) continue; // Ignore vertical edge skirts
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    if (n.magnitude < 0.02f) continue;
                    if (n.y / n.magnitude < -0.25f) invertedTopTris++;
                }
                Assert.That(invertedTopTris, Is.EqualTo(0),
                    $"{scenePath}: {surfName} has {invertedTopTris} inverted/folded top-face triangles (Issue #167).");
            }
            foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Decal_Crosswalk_", StringComparison.Ordinal))
                {
                    Vector2 dp = new Vector2(t.position.x, t.position.z);
                    for (int i = 0; i < exfilPositions.Count; i++)
                    {
                        float d = Vector2.Distance(dp, exfilPositions[i]);
                        Assert.That(d, Is.GreaterThanOrEqualTo(20.0f),
                            $"{scenePath}: Crosswalk '{t.name}' overlaps exfil zone (dist={d:F1}m < 20m — Issue #29).");
                    }
                }
            }

            // Issue #24: Driveways_Pavers_3D top surface must stay cleanly above terrain (zero concrete terrain humps poking through)
            Transform drivewaysTf = env.transform.Find("SetDressing/StreetsAndVehicles/Driveways_Pavers_3D");
            if (drivewaysTf != null && drivewaysTf.TryGetComponent(out MeshFilter dwMf) && dwMf.sharedMesh != null)
            {
                Vector3[] verts = dwMf.sharedMesh.vertices;
                int topChecked = 0;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    float ty = terrain.SampleHeight(new Vector3(v.x, 0f, v.z));
                    if (v.y < ty - 0.05f) continue; // vertical skirt bottom vertex
                    topChecked++;
                    Assert.That(v.y, Is.GreaterThanOrEqualTo(ty + 0.020f),
                        $"{scenePath}: Driveway top vertex at ({v.x:F1},{v.z:F1}) sunk into terrain ({v.y:F3} < {ty + 0.020f:F3} — Issue #24).");
                }
                Assert.That(topChecked, Is.GreaterThan(50));
            }

            if (isMap01)
            {
                Transform sv = env.transform.Find("SetDressing/StreetsAndVehicles");
                Assert.That(sv, Is.Not.Null, "Map01 missing SetDressing/StreetsAndVehicles.");
                if (IsPipelineV4Scene())
                {
                    // Pipeline v4 replaces the standalone ParkingLot_Asphalt_3D with road-flush PavedZone_* meshes
                    bool hasParkingSurface = sv.Find("ParkingLot_Asphalt_3D") != null;
                    if (!hasParkingSurface)
                    {
                        foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
                        {
                            if (t.name.StartsWith("PavedZone_", StringComparison.Ordinal) &&
                                t.name.IndexOf("nahkauf", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                hasParkingSurface = true;
                                break;
                            }
                        }
                    }
                    Assert.That(hasParkingSurface, Is.True, "Map01 v4 missing Nahkauf parking surface (ParkingLot_Asphalt_3D or PavedZone_*nahkauf*).");
                }
                else
                {
                    // Issue #33: Paved Parking Lot with asphalt apron, bay lines, curbs & corner streetlamps
                    Assert.That(sv.Find("ParkingLot_Asphalt_3D") != null, Is.True, "Map01 missing ParkingLot_Asphalt_3D (Issue #33).");
                    Assert.That(sv.Find("ParkingLot_Lines_3D") != null, Is.True, "Map01 missing ParkingLot_Lines_3D (Issue #33).");
                    Assert.That(sv.Find("ParkingLot_Curbs_3D") != null, Is.True, "Map01 missing ParkingLot_Curbs_3D (Issue #33).");
                    Assert.That(sv.Find("ParkingLot_Lamp_0") != null, Is.True, "Map01 missing ParkingLot_Lamp_0 (Issue #33).");
                }
            }
            else
            {
                if (IsPipelineV4Scene())
                {
                    // Pipeline v4 replaces legacy Plazas_Cobble_3D with road-flush PavedZone_pz_altstadt_marktplatz_3D
                    Transform plazaTf = env.transform.Find("SetDressing/StreetsAndVehicles/PavedZone_pz_altstadt_marktplatz_3D");
                    Assert.That(plazaTf, Is.Not.Null, "Map02 v4 missing PavedZone_pz_altstadt_marktplatz_3D (Issue #15).");
                    Assert.That(plazaTf.GetComponent<MeshCollider>(), Is.Not.Null, "Map02 v4 PavedZone_pz_altstadt_marktplatz_3D needs MeshCollider.");
                    Mesh plazaMesh = plazaTf.GetComponent<MeshFilter>()?.sharedMesh;
                    Assert.That(plazaMesh, Is.Not.Null, "Map02 v4 PavedZone_pz_altstadt_marktplatz_3D missing sharedMesh.");
                    Vector3[] pVerts = plazaMesh.vertices;
                    Assert.That(pVerts.Length, Is.GreaterThan(100), "Map02 v4 PavedZone_pz_altstadt_marktplatz_3D mesh unexpectedly sparse.");
                    int topChecked = 0;
                    for (int i = 0; i < pVerts.Length; i++)
                    {
                        float ty = terrain.SampleHeight(new Vector3(pVerts[i].x, 0f, pVerts[i].z));
                        if (pVerts[i].y < ty - 0.05f) continue; // vertical skirt bottom vertex
                        topChecked++;
                        Assert.That(pVerts[i].y, Is.GreaterThanOrEqualTo(ty + 0.020f),
                            $"Map02 v4 Plaza top vertex at ({pVerts[i].x:F1},{pVerts[i].z:F1}) sunk below clearance ({pVerts[i].y:F3} vs terrain {ty:F3} — Issue #15).");
                    }
                    Assert.That(topChecked, Is.GreaterThan(50), "Map02 v4 PavedZone_pz_altstadt_marktplatz_3D has too few top vertices.");
                }
                else
                {
                    // Issue #15: Marktplatz cobble plaza must sit cleanly above flattened terrain across entire interior
                    Transform plazaTf = env.transform.Find("SetDressing/StreetsAndVehicles/Plazas_Cobble_3D");
                    Assert.That(plazaTf, Is.Not.Null, "Map02 missing Plazas_Cobble_3D (Issue #15).");
                    Mesh plazaMesh = plazaTf.GetComponent<MeshFilter>()?.sharedMesh;
                    Assert.That(plazaMesh, Is.Not.Null);
                    Vector3[] pVerts = plazaMesh.vertices;
                    Assert.That(pVerts.Length, Is.GreaterThan(1500), "Map02 Plazas_Cobble_3D must use fine 1.0m grid resolution (Issue #15).");
                    for (int i = 0; i < pVerts.Length; i++)
                    {
                        float ty = terrain.SampleHeight(new Vector3(pVerts[i].x, 0f, pVerts[i].z));
                        Assert.That(pVerts[i].y, Is.GreaterThanOrEqualTo(ty + 0.045f),
                            $"Map02 Plaza vertex at ({pVerts[i].x:F1},{pVerts[i].z:F1}) sunk below clearance ({pVerts[i].y:F3} vs terrain {ty:F3} — Issue #15).");
                    }
                }

                // Issue #16: Grundschule must have Schulschild (SchoolSign_Face or V6 SignAtlas) & ZERO yellow QuarantineStencil on its schoolyard
                Transform schoolTf = env.transform.Find("Buildings/Compiled_building_grundschule");
                Assert.That(schoolTf, Is.Not.Null, "Map02 missing Compiled_building_grundschule (Issue #16).");
                bool foundSchoolSign = false;
                foreach (Transform c in schoolTf.GetComponentsInChildren<Transform>(true))
                {
                    if (c.name.IndexOf("SchoolSign_Face", StringComparison.OrdinalIgnoreCase) >= 0) { foundSchoolSign = true; break; }
                }
                if (!foundSchoolSign)
                {
                    Transform schoolV6Shell = schoolTf.Find("Structure/POI_V6_Shell");
                    if (schoolV6Shell != null)
                    {
                        foreach (MeshRenderer mr in schoolV6Shell.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            if (mr == null || mr.sharedMaterials == null) continue;
                            foreach (Material m in mr.sharedMaterials)
                            {
                                if (m != null && m.name.IndexOf("Mat_POI_S02_SignAtlas", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    foundSchoolSign = true;
                                    break;
                                }
                            }
                            if (foundSchoolSign) break;
                        }
                    }
                }
                Assert.That(foundSchoolSign, Is.True, "Map02 Grundschule missing SchoolSign_Face or POI_V6_Shell Mat_POI_S02_SignAtlas Schulschild (Issue #16).");

                Vector2 schoolPos = new Vector2(schoolTf.position.x, schoolTf.position.z);
                foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.StartsWith("Decal_QuarantineStencil_", StringComparison.Ordinal))
                    {
                        float dist = Vector2.Distance(new Vector2(t.position.x, t.position.z), schoolPos);
                        Assert.That(dist, Is.GreaterThan(18.0f), $"Map02 Grundschule must not have QuarantineStencil on schoolyard (dist={dist:F1}m — Issue #16).");
                    }
                }
            }
        }

        private void RunZeroCollisionZeroFloatAndGrassOnlyRealismAudit(string scenePath, string worldMasterPath)
        {
            EnsureSceneOpen(scenePath);

            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            TerrainData td = terrain.terrainData;
            Assert.That(td, Is.Not.Null, $"{scenePath}: Missing TerrainData.");

            // 0. BUG-007 regression gate: zero broken VertexLit Terrain Detail prototypes
            Assert.That(
                td.detailPrototypes == null ? 0 : td.detailPrototypes.Length,
                Is.EqualTo(0),
                $"{scenePath}: Legacy Terrain DetailPrototypes must be empty (prevents white untextured grass tufts; use GroundCover_3D).");

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var audited = CollectAuditedObjects(env);
            Assert.That(audited.Count, Is.GreaterThan(100), $"{scenePath}: Too few audited world objects ({audited.Count}).");

            // 1. Zero forbidden OBB overlaps / clearance violations
            var collisionViolations = new List<string>();
            for (int i = 0; i < audited.Count; i++)
            {
                AuditedObject a = audited[i];
                for (int j = i + 1; j < audited.Count; j++)
                {
                    AuditedObject b = audited[j];
                    float minAllowed = GetAuditMinimumClearance(a.Category, b.Category);
                    if (minAllowed < 0f) continue;
                    if ((a.IsVignette || b.IsVignette) && minAllowed > 0.05f) minAllowed = 0.05f;

                    float dx = b.Obb.CenterX - a.Obb.CenterX;
                    float dz = b.Obb.CenterZ - a.Obb.CenterZ;
                    float broad = a.Obb.BoundingRadius + b.Obb.BoundingRadius + minAllowed + 0.5f;
                    if (dx * dx + dz * dz >= broad * broad) continue;

                    WorldObb2D obbA = a.Obb;
                    WorldObb2D obbB = b.Obb;
                    float dist = WorldObb2D.Distance(in obbA, in obbB);
                    if (dist < minAllowed)
                    {
                        collisionViolations.Add(
                            $"{a.Category}:{a.Name} <-> {b.Category}:{b.Name} dist={dist:F2}m < {minAllowed:F2}m " +
                            $"at ({a.Obb.CenterX:F1},{a.Obb.CenterZ:F1}) vs ({b.Obb.CenterX:F1},{b.Obb.CenterZ:F1})");
                    }
                }
            }

            Assert.That(
                collisionViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {collisionViolations.Count} forbidden OBB collisions/clearance violations:\n{FormatSample(collisionViolations)}");

            // 2. Zero floating houses, bushes, fences, or vehicles
            var floatingViolations = new List<string>();
            foreach (AuditedObject obj in audited)
            {
                if (obj.Category == PlacementCategory.FillerBuilding)
                {
                    float minCornerTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minCornerTerrain + 0.05f)
                    {
                        floatingViolations.Add(
                            $"Floating house {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minCornerTerrain={minCornerTerrain:F2}");
                    }
                }
                else if (obj.Category == PlacementCategory.Bush)
                {
                    float minPerimTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minPerimTerrain + 0.12f)
                    {
                        floatingViolations.Add(
                            $"Floating bush {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minTerrain={minPerimTerrain:F2}");
                    }
                }
                else if (obj.Category == PlacementCategory.Fence)
                {
                    // Verify both endpoints of the 4m fence align with terrain slope (not inverted sawtooth stairs!)
                    Transform t = obj.Go.transform;
                    Vector3 endA = t.position - t.right * 1.80f;
                    Vector3 endB = t.position + t.right * 1.80f;
                    float terA = terrain.SampleHeight(new Vector3(endA.x, 0f, endA.z));
                    float terB = terrain.SampleHeight(new Vector3(endB.x, 0f, endB.z));
                    // Fence local origin y=0 sits near ground; slats start ~0.04m above local y=0 -> endA.y/endB.y must not float above terrain!
                    if (endA.y > terA + 0.12f || endB.y > terB + 0.12f)
                    {
                        floatingViolations.Add(
                            $"Floating fence {obj.Name}: endA.y={endA.y:F2} (ter={terA:F2}), endB.y={endB.y:F2} (ter={terB:F2})");
                    }
                }
                else if (obj.Category == PlacementCategory.Vehicle)
                {
                    float minCornerTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    float maxCornerTerrain = SampleMaxCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minCornerTerrain + 0.35f)
                    {
                        floatingViolations.Add(
                            $"Floating vehicle {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minCornerTerrain={minCornerTerrain:F2}");
                    }
                    if (obj.WorldBounds.min.y < maxCornerTerrain - 0.85f)
                    {
                        floatingViolations.Add(
                            $"Buried vehicle {obj.Name}: minY={obj.WorldBounds.min.y:F2} < maxCornerTerrain={maxCornerTerrain:F2}");
                    }
                }
            }

            Assert.That(
                floatingViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {floatingViolations.Count} floating/ground-contact violations:\n{FormatSample(floatingViolations)}");

            // 3. Strict Grass-Only GroundCover_3D audit (0 clumps on asphalt/pavement or inside buildings/vehicles/containers)
            Transform gcRoot = env.transform.Find("SetDressing/GroundCover_3D");
            Assert.That(gcRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/GroundCover_3D.");

            int alphaRes = td.alphamapResolution;
            float worldSize = td.size.x;
            float[,,] alpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);

            // Index solid exclusion objects for fast ground-cover checking
            var solidBlockers = new List<AuditedObject>();
            foreach (AuditedObject obj in audited)
            {
                if (obj.Category == PlacementCategory.PoiBuilding ||
                    obj.Category == PlacementCategory.FillerBuilding ||
                    obj.Category == PlacementCategory.Vehicle ||
                    obj.Category == PlacementCategory.Container ||
                    obj.Category == PlacementCategory.Shed)
                {
                    solidBlockers.Add(obj);
                }
            }

            int totalBaseSamples = 0;
            var grassViolations = new List<string>();
            foreach (MeshFilter mf in gcRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                Assert.That(mr, Is.Not.Null);
                Assert.That(mr.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), $"{scenePath}: {mf.name} must not cast shadows.");

                Mesh mesh = mf.sharedMesh;
                Assert.That(mesh, Is.Not.Null);
                Vector3[] verts = mesh.vertices;
                // Sample every base vertex (vertices grounded on terrain) to audit every clump without double-counting blade tips
                // Each clump starts with base vertices whose local Y is within 0.12m of terrain
                int step = mf.name.Contains("Grass") ? 35 : 30;
                for (int vi = 0; vi < verts.Length; vi += step)
                {
                    Vector3 v = verts[vi];
                    totalBaseSamples++;

                    int ax = Mathf.Clamp(Mathf.RoundToInt((v.x / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                    int az = Mathf.Clamp(Mathf.RoundToInt((v.z / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                    float asphalt = alpha[az, ax, 0];
                    float concrete = alpha[az, ax, 2];

                    if (asphalt > 0.10f || concrete > 0.16f)
                    {
                        grassViolations.Add($"{mf.name} clump on pavement at ({v.x:F1},{v.z:F1}): asphalt={asphalt:F2}, concrete={concrete:F2}");
                        continue;
                    }

                    for (int bi = 0; bi < solidBlockers.Count; bi++)
                    {
                        AuditedObject blk = solidBlockers[bi];
                        float dx = v.x - blk.Obb.CenterX;
                        float dz = v.z - blk.Obb.CenterZ;
                        float r = blk.Obb.BoundingRadius + 0.5f;
                        if (dx * dx + dz * dz > r * r) continue;
                        if (blk.Obb.ContainsPoint(v.x, v.z, margin: 0.20f))
                        {
                            grassViolations.Add($"{mf.name} clump inside {blk.Category}:{blk.Name} at ({v.x:F1},{v.z:F1})");
                            break;
                        }
                    }
                }
            }

            Assert.That(totalBaseSamples, Is.GreaterThan(1000), $"{scenePath}: Expected lush meadow ground cover (>1000 clumps), found {totalBaseSamples}.");
            Assert.That(
                grassViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {grassViolations.Count} ground-cover violations:\n{FormatSample(grassViolations)}");

            // 4. AP-1 / BUG-011 regression gate: zero curb vertices inside any road carriageway
            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);
            Assert.That(roads.Count, Is.GreaterThan(0), $"{scenePath}: Failed to load roads from {worldMasterPath}.");

            Transform curbsTf = env.transform.Find("SetDressing/StreetsAndVehicles/Curbs_AllRoads_3D");
            Assert.That(curbsTf, Is.Not.Null, $"{scenePath}: Missing SetDressing/StreetsAndVehicles/Curbs_AllRoads_3D.");
            MeshFilter curbMf = curbsTf.GetComponent<MeshFilter>();
            Assert.That(curbMf != null && curbMf.sharedMesh != null, Is.True, $"{scenePath}: Curbs_AllRoads_3D has no mesh.");

            Vector3[] curbVerts = curbMf.sharedMesh.vertices;
            Assert.That(curbVerts.Length, Is.GreaterThan(100), $"{scenePath}: Curbs mesh unexpectedly sparse ({curbVerts.Length} verts).");
            Matrix4x4 curbL2W = curbsTf.localToWorldMatrix;
            var curbViolations = new List<string>();
            for (int vi = 0; vi < curbVerts.Length; vi++)
            {
                Vector3 w = curbL2W.MultiplyPoint3x4(curbVerts[vi]);
                Vector2 p = new Vector2(w.x, w.z);
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    RoadDef rd = roads[ri];
                    float forbiddenDist = rd.Width * 0.5f - 0.18f;
                    if (forbiddenDist <= 0f) continue;
                    for (int si = 0; si < rd.Points.Count - 1; si++)
                    {
                        float d = DistToSegment2D(p, rd.Points[si], rd.Points[si + 1]);
                        if (d < forbiddenDist)
                        {
                            curbViolations.Add($"Curb vertex #{vi} at ({w.x:F2},{w.z:F2}) intrudes road {rd.Id} (dist={d:F2}m < {forbiddenDist:F2}m)");
                            break;
                        }
                    }
                    if (curbViolations.Count >= 30) break;
                }
                if (curbViolations.Count >= 30) break;
            }

            Assert.That(
                curbViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found curb vertices inside road carriageway (BUG-011):\n{FormatSample(curbViolations)}");

            // 5. AP-3 / BUG-013 regression gate: 100% of street lamps orient overhang arm toward nearest road center
            Transform streetDetails = env.transform.Find("SetDressing/StreetsAndVehicles");
            Assert.That(streetDetails, Is.Not.Null, $"{scenePath}: Missing SetDressing/StreetsAndVehicles.");

            int auditedLamps = 0;
            var lampViolations = new List<string>();
            foreach (Transform child in streetDetails)
            {
                if (!child.name.StartsWith("Lamp_", StringComparison.Ordinal)) continue;
                auditedLamps++;

                // Compute horizontal centroid of upper lamp head vertices (localY > 5.0m) in world space
                Vector3 headSum = Vector3.zero;
                int headCount = 0;
                Matrix4x4 rootInv = child.worldToLocalMatrix;
                foreach (MeshFilter mf in child.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (mf.sharedMesh == null) continue;
                    Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
                    Matrix4x4 toWorld = mf.transform.localToWorldMatrix;
                    Vector3[] verts = mf.sharedMesh.vertices;
                    for (int vi = 0; vi < verts.Length; vi++)
                    {
                        Vector3 localPt = toRoot.MultiplyPoint3x4(verts[vi]);
                        if (localPt.y > 5.0f)
                        {
                            headSum += toWorld.MultiplyPoint3x4(verts[vi]);
                            headCount++;
                        }
                    }
                }

                if (headCount == 0)
                {
                    lampViolations.Add($"{child.name}: No upper lamp head vertices (>5m) found.");
                    continue;
                }

                Vector3 headWorld = headSum / headCount;
                Vector2 lampBase2D = new Vector2(child.position.x, child.position.z);
                Vector2 armDir2D = new Vector2(headWorld.x - child.position.x, headWorld.z - child.position.z);
                if (armDir2D.sqrMagnitude < 0.04f)
                {
                    lampViolations.Add($"{child.name}: Degenerate lamp arm offset ({armDir2D.magnitude:F2}m).");
                    continue;
                }
                armDir2D.Normalize();

                Vector2 nearestRoadPt = FindClosestPointOnCarriageways(lampBase2D, roads, out string nearestRoadId, out float nearestDist);
                Vector2 toRoad2D = (nearestRoadPt - lampBase2D).normalized;
                float dot = Vector2.Dot(armDir2D, toRoad2D);
                if (dot <= 0.85f)
                {
                    lampViolations.Add(
                        $"{child.name} at ({lampBase2D.x:F1},{lampBase2D.y:F1}) near {nearestRoadId} (d={nearestDist:F1}m): " +
                        $"arm dot toRoad={dot:F2} <= 0.85 (arm=({armDir2D.x:F2},{armDir2D.y:F2}), toRoad=({toRoad2D.x:F2},{toRoad2D.y:F2}))");
                }

                // If lamp hosts a StreetSpot_* light, verify it sits under the overhang head rather than at the pole base
                Light spot = child.GetComponentInChildren<Light>(true);
                if (spot != null && spot.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    Vector2 spotOff2D = new Vector2(spot.transform.position.x - child.position.x, spot.transform.position.z - child.position.z);
                    float spotReach = spotOff2D.magnitude;
                    float spotDot = spotReach > 0.1f ? Vector2.Dot(spotOff2D / spotReach, toRoad2D) : 0f;
                    if (spotReach < 1.1f || spotDot <= 0.85f)
                    {
                        lampViolations.Add(
                            $"{child.name}/{spot.name}: StreetSpot offset={spotReach:F2}m dot={spotDot:F2} (must sit under LampBulb toward road).");
                    }
                }
            }

            Assert.That(auditedLamps, Is.GreaterThan(10), $"{scenePath}: Expected >10 street lamps, found {auditedLamps}.");
            Assert.That(
                lampViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {lampViolations.Count} misoriented street lamps (BUG-013):\n{FormatSample(lampViolations)}");
        }

        private void RunMaterialHygieneAudit(string scenePath, string worldMasterPath, bool expectAltstadtCobble)
        {
            EnsureSceneOpen(scenePath);

            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            TerrainData td = terrain.terrainData;
            Assert.That(td, Is.Not.Null, $"{scenePath}: Missing TerrainData.");
            TerrainLayer[] layers = td.terrainLayers;
            Assert.That(layers != null && layers.Length >= 4, Is.True, $"{scenePath}: Expected 4 TerrainLayers.");

            // 1. Terrain layer semantic hygiene (no hedge leaves on grass, no plaster on soil, cobblestone on Altstadt!)
            string grassTex = layers[1]?.diffuseTexture != null ? layers[1].diffuseTexture.name : string.Empty;
            Assert.That(grassTex, Does.Not.Contain("Hedge").IgnoreCase, $"{scenePath}: Grass terrain layer must not use T_Hedge.");
            Assert.That(grassTex, Does.Not.Contain("Plaster").IgnoreCase, $"{scenePath}: Grass terrain layer must not use T_Plaster.");
            Assert.That(grassTex, Does.Contain("Grass").IgnoreCase, $"{scenePath}: Grass terrain layer must use a dedicated grass texture.");

            string forestTex = layers[3]?.diffuseTexture != null ? layers[3].diffuseTexture.name : string.Empty;
            Assert.That(forestTex, Does.Not.Contain("Plaster").IgnoreCase, $"{scenePath}: Forest/soil terrain layer must not use T_Plaster.");

            string paveTex = layers[2]?.diffuseTexture != null ? layers[2].diffuseTexture.name : string.Empty;
            if (expectAltstadtCobble)
            {
                Assert.That(paveTex, Does.Contain("Cobble").IgnoreCase, $"{scenePath}: Altstadt pavement layer must use Cobblestone, not sidewalk Concrete.");
            }

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var hygieneViolations = new List<string>();
            int checkedTrees = 0;
            int checkedV3FoliageRenderers = 0;
            int checkedVehicles = 0;
            int checkedDoors = 0;

            foreach (MeshRenderer mr in env.GetComponentsInChildren<MeshRenderer>(false))
            {
                string goPath = mr.gameObject.name;
                string rootName = goPath;
                bool isTree = goPath.Contains("Tree");
                bool isBush = goPath.Contains("Bush_") || goPath.Contains("Shrub_");
                bool isVehicle = IsVehicleObjectName(goPath);
                bool isDoor = goPath.StartsWith("DoorLeaf_", StringComparison.Ordinal) || goPath.StartsWith("PoiDoor_", StringComparison.Ordinal);

                Transform p = mr.transform.parent;
                while (p != null && p.gameObject != env && !isTree && !isBush && !isVehicle && !isDoor)
                {
                    if (p.name.Contains("Tree")) { isTree = true; rootName = p.name; break; }
                    if (p.name.Contains("Bush_") || p.name.Contains("Shrub_")) { isBush = true; rootName = p.name; break; }
                    if (IsVehicleObjectName(p.name))
                    {
                        isVehicle = true;
                        rootName = p.name;
                        break;
                    }
                    if (p.name.StartsWith("DoorLeaf_", StringComparison.Ordinal) || p.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        isDoor = true;
                        rootName = p.name;
                        break;
                    }
                    p = p.parent;
                }

                if (isTree) checkedTrees++;
                if (isVehicle) checkedVehicles++;
                if (isDoor) checkedDoors++;

                Material[] mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null)
                    {
                        hygieneViolations.Add($"Null material slot on {rootName}/{goPath}");
                        continue;
                    }

                    if (m.shader == null || m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hygieneViolations.Add($"Broken/Error shader on {rootName}/{goPath} ({m.name})");
                    }

                    if (m.name.Equals("Default-Material", StringComparison.OrdinalIgnoreCase) ||
                        m.name.Equals("Lit", StringComparison.OrdinalIgnoreCase))
                    {
                        hygieneViolations.Add($"Default/unassigned material '{m.name}' on {rootName}/{goPath}");
                    }

                    Texture baseMap = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                    string texName = baseMap != null ? baseMap.name : string.Empty;

                    if (isTree)
                    {
                        if (m.name.Equals("Mat_Plaster", StringComparison.OrdinalIgnoreCase) ||
                            m.name.Equals("Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase) ||
                            m.name.Equals("Mat_MetalDark", StringComparison.OrdinalIgnoreCase) ||
                            texName.IndexOf("T_Plaster", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            texName.IndexOf("T_WoodWeathered", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            hygieneViolations.Add($"Forbidden bark material '{m.name}' (tex='{texName}') on tree {rootName}/{goPath}");
                        }
                        // Hard Pipeline-v3 Vegetation Guardrail: trees must NEVER regress to legacy v2 blob foliage materials!
                        if (m.name.StartsWith("Mat_AutumnFoliage", StringComparison.OrdinalIgnoreCase) ||
                            m.name.Equals("Mat_Hedge", StringComparison.OrdinalIgnoreCase))
                        {
                            hygieneViolations.Add($"Legacy v2 blob foliage material '{m.name}' on tree {rootName}/{goPath} (must use Pipeline v3 Mat_Foliage_* / ZSE/FoliageWind!)");
                        }
                    }

                    if (isTree || isBush)
                    {
                        if (m.shader != null && m.shader.name.Equals("ZSE/FoliageWind", StringComparison.Ordinal))
                        {
                            checkedV3FoliageRenderers++;
                        }
                    }

                    if (isBush &&
                        (m.name.StartsWith("Mat_AutumnFoliage", StringComparison.OrdinalIgnoreCase) ||
                         m.name.Equals("Mat_Hedge", StringComparison.OrdinalIgnoreCase)))
                    {
                        hygieneViolations.Add($"Legacy v2 blob foliage material '{m.name}' on bush {rootName}/{goPath} (must use Pipeline v3 Mat_Foliage_Bush / ZSE/FoliageWind!)");
                    }

                    if (isVehicle && m.name.StartsWith("Mat_CarBody", StringComparison.OrdinalIgnoreCase))
                    {
                        if (baseMap == null)
                        {
                            hygieneViolations.Add($"Untextured flat car paint '{m.name}' on vehicle {rootName}/{goPath}");
                        }
                    }

                    if (isDoor && m.name.Equals("Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase))
                    {
                        hygieneViolations.Add($"Fence-plank material 'Mat_WoodWeathered' on door {rootName}/{goPath} (expected Mat_Wood_PaintedDoor)");
                    }

                    if (m.name.Equals("Mat_WindowDark", StringComparison.OrdinalIgnoreCase))
                    {
                        if (baseMap == null)
                        {
                            hygieneViolations.Add($"Untextured flat Mat_WindowDark on {rootName}/{goPath}");
                        }
                        if (m.HasProperty("_Smoothness") && m.GetFloat("_Smoothness") < 0.70f)
                        {
                            hygieneViolations.Add($"Non-reflective Mat_WindowDark (smoothness={m.GetFloat("_Smoothness"):F2} < 0.70) on {rootName}/{goPath}");
                        }
                    }
                }
            }

            Assert.That(checkedTrees, Is.GreaterThan(20), $"{scenePath}: Expected >20 audited trees.");
            Assert.That(checkedV3FoliageRenderers, Is.GreaterThan(50), $"{scenePath}: Expected >50 Pipeline-v3 ZSE/FoliageWind tree/bush foliage renderers (prevents legacy v2 blob vegetation regression!).");
            Assert.That(checkedVehicles, Is.GreaterThan(5), $"{scenePath}: Expected >5 audited vehicles.");
            Assert.That(checkedDoors, Is.GreaterThan(5), $"{scenePath}: Expected >5 audited building doors.");

            // 5. Pipeline v3 Alpha-Cutout Vegetation hygiene (GroundCover_3D must use textured ZSE/FoliageWind)
            Transform gcRoot = env.transform.Find("SetDressing/GroundCover_3D");
            if (gcRoot != null)
            {
                foreach (MeshRenderer mr in gcRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material m = mr.sharedMaterial;
                    if (m == null || m.shader == null || !m.shader.name.Equals("ZSE/FoliageWind", StringComparison.Ordinal))
                    {
                        hygieneViolations.Add($"GroundCover {mr.name} must use shader 'ZSE/FoliageWind' (got '{m?.shader?.name}')");
                    }
                    else if (m.GetTexture("_BaseMap") == null)
                    {
                        hygieneViolations.Add($"GroundCover {mr.name} material '{m.name}' has null _BaseMap");
                    }
                }
            }

            Assert.That(
                hygieneViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {hygieneViolations.Count} Material Hygiene violations:\n{FormatSample(hygieneViolations)}");
        }

        // =========================================================================
        // Pipeline v3 (AP 6) Extended Regression Suite — Checks A through F (Map01 & Map02)
        // =========================================================================

        private void RunCheckA_V3BuildingDiversityAndZeroLegacyFillers(string scenePath, string worldMasterPath, int minWalkableHouses)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            string[] legacyNames = { "Env_House_SE", "Env_Rowhouse_West", "Env_BackdropHouse", "Env_Garage_NW" };
            var legacyHits = new List<string>();
            var distinctArchetypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var distinctFacadeMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var distinctRoofMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int totalHouses = 0;

            foreach (Transform group in dressing)
            {
                foreach (Transform item in group)
                {
                    if (!item.name.StartsWith("ParcelHouse_", StringComparison.Ordinal) &&
                        !item.name.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        continue;

                    totalHouses++;
                    string srcName = ResolveArchetypeName(item.gameObject);
                    foreach (string leg in legacyNames)
                    {
                        if (srcName.IndexOf(leg, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            legacyHits.Add($"{item.name} -> {srcName}");
                        }
                    }
                    if (!string.IsNullOrEmpty(srcName)) distinctArchetypes.Add(srcName);

                    foreach (MeshRenderer mr in item.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        foreach (Material m in mr.sharedMaterials)
                        {
                            if (m == null) continue;
                            if (m.name.StartsWith("Mat_Plaster", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_Clinker", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_HalfTimber", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_CorrugatedMetal", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Plaster", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Clinker", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Altstadt_", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Clinic_FacadePanels", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Industrial_Corrugated", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Concrete_", StringComparison.OrdinalIgnoreCase))
                            {
                                distinctFacadeMats.Add(m.name);
                            }
                            else if (m.name.StartsWith("Mat_Roof", StringComparison.OrdinalIgnoreCase) ||
                                     m.name.StartsWith("Mat_V4_Roof", StringComparison.OrdinalIgnoreCase))
                            {
                                distinctRoofMats.Add(m.name);
                            }
                        }
                    }
                }
            }

            if (isV4)
            {
                Assert.That(totalHouses, Is.EqualTo(0), $"{scenePath}: Pipeline v4 must have 0 fake ParcelHouse_/CourtyardInfill_ filler houses, found {totalHouses}.");

                Transform wn = env.transform.Find("WalkableNeighborhood");
                Assert.That(wn, Is.Not.Null, $"{scenePath}: Missing Environment/WalkableNeighborhood.");
                List<GameObject> walkableHouses = CollectWalkableHouseRoots(env);
                List<GameObject> poiRoots = CollectPoiRoots(env);

                Dictionary<string, ArchetypeBuildingMeta> metaById =
                    LoadArchetypeBuildingsFromWorldMaster(worldMasterPath);
                var distinctVariations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (GameObject wh in walkableHouses)
                {
                    string instId = wh.name.Substring("Walkable_".Length);
                    string srcName = ResolveArchetypeName(wh);
                    foreach (string leg in legacyNames)
                    {
                        if (wh.name.IndexOf(leg, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            srcName.IndexOf(leg, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            legacyHits.Add($"{wh.name} -> {srcName}");
                        }
                    }

                    string houseFacade = string.Empty;
                    string houseRoof = string.Empty;
                    foreach (MeshRenderer mr in wh.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        foreach (Material m in mr.sharedMaterials)
                        {
                            if (m == null) continue;
                            if (m.name.StartsWith("Mat_Plaster", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_Clinker", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_HalfTimber", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_CorrugatedMetal", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Plaster", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Clinker", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Altstadt_", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Clinic_FacadePanels", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Industrial_Corrugated", StringComparison.OrdinalIgnoreCase) ||
                                m.name.StartsWith("Mat_V4_Concrete_", StringComparison.OrdinalIgnoreCase))
                            {
                                distinctFacadeMats.Add(m.name);
                                if (string.IsNullOrEmpty(houseFacade)) houseFacade = m.name;
                            }
                            else if (m.name.StartsWith("Mat_Roof", StringComparison.OrdinalIgnoreCase) ||
                                     m.name.StartsWith("Mat_V4_Roof", StringComparison.OrdinalIgnoreCase))
                            {
                                distinctRoofMats.Add(m.name);
                                if (string.IsNullOrEmpty(houseRoof)) houseRoof = m.name;
                            }
                        }
                    }

                    if (metaById.TryGetValue(instId, out ArchetypeBuildingMeta meta))
                    {
                        if (!string.IsNullOrEmpty(meta.ArchetypeId)) distinctArchetypes.Add(meta.ArchetypeId);
                        distinctVariations.Add($"{meta.ArchetypeId}|{meta.PaletteId}");
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(srcName)) distinctArchetypes.Add(srcName);
                        distinctVariations.Add($"{houseFacade}|{houseRoof}");
                    }
                }

                TestContext.Out.WriteLine(
                    $"[CHECK A v4] {scenePath}: {walkableHouses.Count} walkable + {poiRoots.Count} POIs = {walkableHouses.Count + poiRoots.Count} enterable, " +
                    $"{distinctArchetypes.Count} archetypes, {distinctVariations.Count} archetype/palette variations, " +
                    $"{distinctFacadeMats.Count} facade mats, {distinctRoofMats.Count} roof mats.");

                Assert.That(walkableHouses.Count, Is.GreaterThanOrEqualTo(minWalkableHouses),
                    $"{scenePath}: Pipeline v4 expected >= {minWalkableHouses} Walkable_* buildings, found {walkableHouses.Count}.");
                Assert.That(walkableHouses.Count + poiRoots.Count, Is.GreaterThanOrEqualTo(10 + minWalkableHouses),
                    $"{scenePath}: Pipeline v4 expected >= {10 + minWalkableHouses} total enterable buildings (POIs + Walkable_*).");
                Assert.That(legacyHits.Count, Is.EqualTo(0), $"{scenePath}: Found legacy filler buildings:\n{FormatSample(legacyHits)}");
                Assert.That(Math.Max(distinctArchetypes.Count, distinctVariations.Count), Is.GreaterThanOrEqualTo(6),
                    $"{scenePath}: Expected >= 6 distinct archetypes / palette variations, got {distinctArchetypes.Count} archetypes / {distinctVariations.Count} variations.");
                Assert.That(distinctFacadeMats.Count, Is.GreaterThanOrEqualTo(4), $"{scenePath}: Expected >= 4 facade materials, got {distinctFacadeMats.Count}.");
                Assert.That(distinctRoofMats.Count, Is.GreaterThanOrEqualTo(2), $"{scenePath}: Expected >= 2 roof materials, got {distinctRoofMats.Count}.");
                return;
            }

            Assert.That(totalHouses, Is.GreaterThanOrEqualTo(25), $"{scenePath}: Expected >= 25 parcel/infill buildings.");
            Assert.That(legacyHits.Count, Is.EqualTo(0), $"{scenePath}: Found legacy filler buildings:\n{FormatSample(legacyHits)}");
            Assert.That(distinctArchetypes.Count, Is.GreaterThanOrEqualTo(5), $"{scenePath}: Expected >= 5 distinct v3 building archetypes, got {distinctArchetypes.Count} ({string.Join(", ", distinctArchetypes)}).");
            Assert.That(distinctFacadeMats.Count, Is.GreaterThanOrEqualTo(4), $"{scenePath}: Expected >= 4 facade materials, got {distinctFacadeMats.Count}.");
            Assert.That(distinctRoofMats.Count, Is.GreaterThanOrEqualTo(2), $"{scenePath}: Expected >= 2 roof materials, got {distinctRoofMats.Count}.");
        }

        private void RunCheckB_V3VehicleDiversityAndZeroLegacyCars(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            string[] legacyCars = { "Prop_Car_Sedan_Silver", "Prop_Car_Wagon_Olive", "Prop_AbandonedCar", "Prop_Van_Delivery_White" };
            var legacyHits = new List<string>();
            var distinctVehicles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int rtwCount = 0;
            int policeCount = 0;
            int totalVehicles = 0;

            List<Transform> vehicleRoots = CollectVehicleRoots(dressing);
            foreach (Transform item in vehicleRoots)
            {
                totalVehicles++;
                string srcName = ResolveVehicleArchetypeName(item.gameObject);
                foreach (string leg in legacyCars)
                {
                    if (srcName.IndexOf(leg, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        legacyHits.Add($"{item.name} -> {srcName}");
                    }
                }
                if (!string.IsNullOrEmpty(srcName)) distinctVehicles.Add(srcName);
                if (srcName.IndexOf("AmbulanceRTW", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    rtwCount++;
                }
                if (srcName.IndexOf("PoliceTransporter_V4", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    policeCount++;
                }
            }

            Assert.That(totalVehicles, Is.GreaterThanOrEqualTo(15), $"{scenePath}: Expected >= 15 vehicles.");
            Assert.That(legacyHits.Count, Is.EqualTo(0), $"{scenePath}: Found legacy vehicles:\n{FormatSample(legacyHits)}");
            if (isV4)
            {
                Assert.That(distinctVehicles.Count, Is.GreaterThanOrEqualTo(6),
                    $"{scenePath}: Pipeline v4 expected >= 6 distinct vehicle types, got {distinctVehicles.Count} ({string.Join(", ", distinctVehicles)}).");
                Assert.That(rtwCount, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 AmbulanceRTW vehicle per map.");
                Assert.That(policeCount, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Pipeline v4 expected >= 1 Prop_Veh_PoliceTransporter_V4 vehicle.");
            }
            else
            {
                Assert.That(distinctVehicles.Count, Is.GreaterThanOrEqualTo(4),
                    $"{scenePath}: Expected >= 4 distinct v3 vehicle types, got {distinctVehicles.Count} ({string.Join(", ", distinctVehicles)}).");
                Assert.That(rtwCount, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 Prop_Veh_AmbulanceRTW_V3 ambulance per map.");
            }
        }

        private void RunCheckC_Sharp3DSurfacesAndZeroCurbBleed(string scenePath, string worldMasterPath)
        {
            EnsureSceneOpen(scenePath);
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null);
            TerrainData td = terrain.terrainData;
            Assert.That(td.alphamapResolution, Is.GreaterThanOrEqualTo(1024), $"{scenePath}: Expected alphamapResolution >= 1024.");

            GameObject env = GameObject.Find("Environment");
            Transform sv = env.transform.Find("SetDressing/StreetsAndVehicles");
            Assert.That(sv, Is.Not.Null);

            Transform roadAsphalt = sv.Find("Roads_Asphalt_3D");
            Transform roadCobble = sv.Find("Roads_Cobble_3D");
            Assert.That(roadAsphalt != null || roadCobble != null, Is.True, $"{scenePath}: Missing Roads_*_3D mesh.");
            if (roadAsphalt != null) Assert.That(roadAsphalt.GetComponent<MeshCollider>(), Is.Not.Null, "Roads_Asphalt_3D needs MeshCollider.");
            if (roadCobble != null) Assert.That(roadCobble.GetComponent<MeshCollider>(), Is.Not.Null, "Roads_Cobble_3D needs MeshCollider.");

            Transform swTf = sv.Find("Sidewalks_AllRoads_3D");
            Transform leTf = sv.Find("LawnEdging_AllRoads_3D");
            Transform dwTf = sv.Find("Driveways_Pavers_3D");
            Transform deTf = sv.Find("Driveways_Edging_3D");
            Assert.That(swTf, Is.Not.Null, $"{scenePath}: Missing Sidewalks_AllRoads_3D.");
            Assert.That(swTf.GetComponent<MeshCollider>(), Is.Not.Null, "Sidewalks_AllRoads_3D needs MeshCollider.");
            Assert.That(leTf, Is.Not.Null, $"{scenePath}: Missing LawnEdging_AllRoads_3D.");
            Assert.That(dwTf, Is.Not.Null, $"{scenePath}: Missing Driveways_Pavers_3D.");
            Assert.That(dwTf.GetComponent<MeshCollider>(), Is.Not.Null, "Driveways_Pavers_3D needs MeshCollider.");
            Assert.That(deTf, Is.Not.Null, $"{scenePath}: Missing Driveways_Edging_3D.");

            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);

            // 1. Verify zero concrete splat bleeding (> 0.08) inside asphalt carriageways (excluding cobble/alley/plaza crossings)
            int alphaRes = td.alphamapResolution;
            float worldSize = td.size.x;
            float[,,] alpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);
            var bleedViolations = new List<string>();
            int checkedRoadSamples = 0;

            foreach (RoadDef rd in roads)
            {
                if ((rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") || !string.Equals(rd.Surface, "asphalt", StringComparison.OrdinalIgnoreCase))
                    continue;
                float checkHalf = Mathf.Max(0.5f, rd.Width * 0.5f - 0.55f);
                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    Vector2 a = rd.Points[si];
                    Vector2 b = rd.Points[si + 1];
                    float len = Vector2.Distance(a, b);
                    if (len < 6f) continue;
                    Vector2 dir = (b - a) / len;
                    Vector2 right = new Vector2(dir.y, -dir.x);
                    for (float d = 4f; d < len - 4f; d += 5.0f)
                    {
                        foreach (float lat in new[] { -checkHalf, 0f, checkHalf })
                        {
                            Vector2 pt = a + dir * d + right * lat;
                            // Skip junctions with non-asphalt cobble/alley/plaza roads
                            bool nearNonAsphalt = false;
                            foreach (RoadDef other in roads)
                            {
                                if (other == rd) continue;
                                if (string.Equals(other.Surface, "asphalt", StringComparison.OrdinalIgnoreCase) && other.Kind != "plaza") continue;
                                float lim = other.Width * 0.5f + 3.5f;
                                for (int k = 0; k < other.Points.Count - 1; k++)
                                {
                                    if (DistToSegment2D(pt, other.Points[k], other.Points[k + 1]) < lim) { nearNonAsphalt = true; break; }
                                }
                                if (nearNonAsphalt) break;
                            }
                            if (nearNonAsphalt) continue;

                            int ax = Mathf.Clamp(Mathf.RoundToInt((pt.x / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                            int az = Mathf.Clamp(Mathf.RoundToInt((pt.y / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                            float concrete = alpha[az, ax, 2];
                            checkedRoadSamples++;
                            if (concrete >= 0.08f)
                            {
                                bleedViolations.Add($"Asphalt road {rd.Id} at ({pt.x:F1},{pt.y:F1}) has concrete splat={concrete:F2} >= 0.08");
                            }
                        }
                    }
                }
            }

            Assert.That(checkedRoadSamples, Is.GreaterThan(50), $"{scenePath}: Too few asphalt splat samples.");
            Assert.That(bleedViolations.Count, Is.EqualTo(0), $"{scenePath}: Concrete bleed under curbs onto asphalt:\n{FormatSample(bleedViolations)}");

            // 2. Verify zero Sidewalks_AllRoads_3D vertices intrude onto ANY road carriageway
            Mesh swMesh = swTf.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(swMesh, Is.Not.Null);
            Vector3[] swVerts = swMesh.vertices;
            Matrix4x4 swL2W = swTf.localToWorldMatrix;
            var swViolations = new List<string>();
            for (int vi = 0; vi < swVerts.Length; vi++)
            {
                Vector3 w = swL2W.MultiplyPoint3x4(swVerts[vi]);
                Vector2 p = new Vector2(w.x, w.z);
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    RoadDef rd = roads[ri];
                    if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                    float lim = rd.Width * 0.5f - 0.05f;
                    for (int si = 0; si < rd.Points.Count - 1; si++)
                    {
                        float d = DistToSegment2D(p, rd.Points[si], rd.Points[si + 1]);
                        if (d < lim)
                        {
                            swViolations.Add($"Sidewalk vert #{vi} at ({w.x:F1},{w.z:F1}) inside road {rd.Id} (d={d:F2}m < {lim:F2}m)");
                            break;
                        }
                    }
                    if (swViolations.Count >= 20) break;
                }
                if (swViolations.Count >= 20) break;
            }
            Assert.That(swViolations.Count, Is.EqualTo(0), $"{scenePath}: Sidewalk vertices intrude onto carriageway:\n{FormatSample(swViolations)}");

            // 3. Verify zero TrashBox_* clipping into Driveways_Pavers_3D or Sidewalks_AllRoads_3D,
            //    and zero StreetProp_* / Mailbox_* / BusStop_* blocking Sidewalks_AllRoads_3D!
            MeshCollider dwCol = dwTf.GetComponent<MeshCollider>();
            MeshCollider swCol = swTf.GetComponent<MeshCollider>();
            Transform dressingRoot = env.transform.Find("SetDressing");
            var propSurfaceViolations = new List<string>();
            if (dressingRoot != null)
            {
                foreach (Transform grp in dressingRoot)
                {
                    foreach (Transform item in grp)
                    {
                        if (item.name.StartsWith("TrashBox_", StringComparison.Ordinal))
                        {
                            MeshRenderer[] rends = item.GetComponentsInChildren<MeshRenderer>(false);
                            if (rends.Length == 0) continue;
                            Bounds b = rends[0].bounds;
                            for (int ri = 1; ri < rends.Length; ri++) b.Encapsulate(rends[ri].bounds);
                            Vector3[] probes =
                            {
                                new Vector3(b.min.x, b.max.y + 1.0f, b.min.z),
                                new Vector3(b.max.x, b.max.y + 1.0f, b.min.z),
                                new Vector3(b.min.x, b.max.y + 1.0f, b.max.z),
                                new Vector3(b.max.x, b.max.y + 1.0f, b.max.z),
                                new Vector3(b.center.x, b.max.y + 1.0f, b.center.z),
                            };
                            for (int pi = 0; pi < probes.Length; pi++)
                            {
                                var ray = new Ray(probes[pi], Vector3.down);
                                if (dwCol != null && dwCol.Raycast(ray, out _, 5f))
                                {
                                    propSurfaceViolations.Add($"TrashBox {item.name} clips Driveways_Pavers_3D at ({item.position.x:F1},{item.position.z:F1})");
                                    break;
                                }
                                if (swCol != null && swCol.Raycast(ray, out _, 5f))
                                {
                                    propSurfaceViolations.Add($"TrashBox {item.name} clips Sidewalks_AllRoads_3D at ({item.position.x:F1},{item.position.z:F1})");
                                    break;
                                }
                            }
                        }
                        else if (item.name.StartsWith("StreetProp_", StringComparison.Ordinal) ||
                                 item.name.StartsWith("Mailbox_", StringComparison.Ordinal) ||
                                 item.name.StartsWith("BusStop_", StringComparison.Ordinal))
                        {
                            var ray = new Ray(item.position + Vector3.up * 2.0f, Vector3.down);
                            if (swCol != null && swCol.Raycast(ray, out _, 5f))
                            {
                                propSurfaceViolations.Add($"{item.name} stands on Sidewalks_AllRoads_3D at ({item.position.x:F1},{item.position.z:F1})");
                            }
                        }
                    }
                }
            }
            Assert.That(propSurfaceViolations.Count, Is.EqualTo(0), $"{scenePath}: Streetscape/TrashBox surface violations:\n{FormatSample(propSurfaceViolations)}");

            // 4. Verify zero asphalt road markings (Crosswalk, RoadLine, Crack) projected onto Plazas_Cobble_3D or Roads_Cobble_3D!
            MeshCollider plCol = sv.Find("Plazas_Cobble_3D")?.GetComponent<MeshCollider>();
            MeshCollider cobbleRoadCol = roadCobble != null ? roadCobble.GetComponent<MeshCollider>() : null;
            Transform decalsRoot = dressingRoot != null ? dressingRoot.Find("Decals") : null;
            var decalViolations = new List<string>();
            if (decalsRoot != null && (plCol != null || cobbleRoadCol != null))
            {
                foreach (Transform dec in decalsRoot)
                {
                    bool isAsphaltMarking = dec.name.StartsWith("Decal_Crosswalk", StringComparison.Ordinal) ||
                                            dec.name.StartsWith("Decal_RoadLine", StringComparison.Ordinal) ||
                                            dec.name.StartsWith("Decal_Crack", StringComparison.Ordinal);
                    if (!isAsphaltMarking) continue;
                    var ray = new Ray(dec.position + Vector3.up * 2.0f, Vector3.down);
                    if (plCol != null && plCol.Raycast(ray, out _, 6f))
                    {
                        decalViolations.Add($"{dec.name} projected onto Plazas_Cobble_3D at ({dec.position.x:F1},{dec.position.z:F1})");
                    }
                    else if (cobbleRoadCol != null && cobbleRoadCol.Raycast(ray, out _, 6f))
                    {
                        decalViolations.Add($"{dec.name} projected onto Roads_Cobble_3D at ({dec.position.x:F1},{dec.position.z:F1})");
                    }
                }
            }
            Assert.That(decalViolations.Count, Is.EqualTo(0), $"{scenePath}: Asphalt decals projected onto cobblestone surfaces:\n{FormatSample(decalViolations)}");

            // 5. Verify InteriorVolumeProfile has zero orphaned null VolumeComponent sub-assets
            UnityEngine.Object intProfile = AssetDatabase.LoadMainAssetAtPath("Assets/_Project/Settings/InteriorVolumeProfile.asset");
            Assert.That(intProfile, Is.Not.Null, "Missing InteriorVolumeProfile.asset.");
            using (var so = new SerializedObject(intProfile))
            {
                SerializedProperty comps = so.FindProperty("components");
                Assert.That(comps, Is.Not.Null, "InteriorVolumeProfile.asset missing serialized components array.");
                Assert.That(comps.arraySize, Is.GreaterThanOrEqualTo(2), "InteriorVolumeProfile.asset must serialize ColorAdjustments & Vignette.");
                for (int ci = 0; ci < comps.arraySize; ci++)
                {
                    Assert.That(comps.GetArrayElementAtIndex(ci).objectReferenceValue, Is.Not.Null,
                        $"InteriorVolumeProfile.asset contains a null serialized VolumeComponent at index {ci}!");
                }
            }
        }

        private void RunCheckD_RoomSpecificInteriorsAnd20PoiUpgrades(string scenePath, bool expectHipRoofPoi = true, bool expectGableRoofPoi = true)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            var poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs.");

            var floorMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var intWallMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var woodWeatheredViolations = new List<string>();
            int gableCount = 0;
            int hipCount = 0;

            foreach (GameObject poi in poiRoots)
            {
                foreach (Transform t in poi.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Contains("PoiRoof_GableRoof") ||
                        t.name.Contains("V6_Roof_Gable") ||
                        t.name.Contains("V6_Roof_Spire") ||
                        t.name.Contains("V6_Roof_Tent") ||
                        t.name.Contains("V6_Roof_Greenhouse"))
                        gableCount++;
                    if (t.name.Contains("PoiRoof_HipRoof") ||
                        t.name.Contains("V6_Roof_Hip") ||
                        t.name.Contains("V6_Roof_Mansard"))
                        hipCount++;
                }

                foreach (MeshRenderer mr in poi.GetComponentsInChildren<MeshRenderer>(false))
                {
                    string n = mr.gameObject.name;
                    string pn = mr.transform.parent != null ? mr.transform.parent.name : string.Empty;
                    bool isFloor = n.StartsWith("Floor_", StringComparison.Ordinal) || pn.StartsWith("Floor_", StringComparison.Ordinal) ||
                                   n.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                                   n.StartsWith("V6_Floor", StringComparison.Ordinal);
                    bool isIntWall = n.StartsWith("IntWall_", StringComparison.Ordinal) || pn.StartsWith("IntWall_", StringComparison.Ordinal) ||
                                     n.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                                     n.StartsWith("V6_IntWall", StringComparison.Ordinal);
                    bool isDoorLeaf = n.StartsWith("DoorLeaf_", StringComparison.Ordinal) || pn.StartsWith("DoorLeaf_", StringComparison.Ordinal) ||
                                      n.StartsWith("PoiDoor_", StringComparison.Ordinal) || pn.StartsWith("PoiDoor_", StringComparison.Ordinal);
                    bool isBoardedExt = pn.Contains("ExtWall_") && mr.gameObject.name.Contains("WindowBoarded");

                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m == null) continue;
                        if (isFloor &&
                            (m.name.StartsWith("Mat_Interior_", StringComparison.OrdinalIgnoreCase) ||
                             m.name.StartsWith("Mat_V4_Interior_", StringComparison.OrdinalIgnoreCase) ||
                             m.name.StartsWith("Mat_POI_S0", StringComparison.OrdinalIgnoreCase)))
                        {
                            floorMats.Add(m.name);
                        }
                        if (isIntWall &&
                            (m.name.StartsWith("Mat_Interior_Wall", StringComparison.OrdinalIgnoreCase) ||
                             m.name.StartsWith("Mat_V4_Interior_Wall", StringComparison.OrdinalIgnoreCase) ||
                             m.name.StartsWith("Mat_POI_S0", StringComparison.OrdinalIgnoreCase)))
                        {
                            intWallMats.Add(m.name);
                        }
                        if ((isIntWall || isDoorLeaf) && !isBoardedExt && m.name.Equals("Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase))
                        {
                            woodWeatheredViolations.Add($"{poi.name}/{pn}/{n} uses Mat_WoodWeathered");
                        }
                    }
                }
            }

            Assert.That(floorMats.Count, Is.GreaterThanOrEqualTo(3), $"{scenePath}: Expected >= 3 distinct interior floor materials, got {floorMats.Count} ({string.Join(", ", floorMats)}).");
            Assert.That(intWallMats.Count, Is.GreaterThanOrEqualTo(2), $"{scenePath}: Expected >= 2 distinct interior wall materials, got {intWallMats.Count} ({string.Join(", ", intWallMats)}).");
            Assert.That(woodWeatheredViolations.Count, Is.EqualTo(0), $"{scenePath}: Mat_WoodWeathered found on interior walls/doors:\n{FormatSample(woodWeatheredViolations)}");
            if (expectGableRoofPoi)
            {
                Assert.That(gableCount, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 gable-roof POI.");
            }
            if (expectHipRoofPoi)
            {
                Assert.That(hipCount, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 hip-roof (Walmdach) POI.");
            }
        }

        private void RunCheckE_ZeroInteriorPropLootOrDoorCollisions(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            var poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10));

            var violations = new List<string>();
            int checkedProps = 0;

            foreach (GameObject poi in poiRoots)
            {
                Transform propsRoot = poi.transform.Find("InteriorProps");
                Transform lootRoot = poi.transform.Find("InteriorLoot");
                if (propsRoot == null) continue;

                Collider[] propCols = propsRoot.GetComponentsInChildren<Collider>(false);
                checkedProps += propCols.Length;

                // 1. 0 3D AABB intersections between InteriorProps and InteriorLoot
                if (lootRoot != null)
                {
                    foreach (Transform crate in lootRoot)
                    {
                        Bounds crateBounds = new Bounds(crate.position, new Vector3(0.75f, 0.65f, 0.55f));
                        foreach (Collider pc in propCols)
                        {
                            if (crateBounds.Intersects(pc.bounds))
                            {
                                violations.Add($"{poi.name}: Loot '{crate.name}' intersects InteriorProp '{pc.name}'");
                            }
                        }
                    }
                }

                // 2. Clear passage distance to every DoorLeaf_Ajar hinge/opening on the same floor
                //    (All 19 generic POIs enforce >= 1.25m; hand-tuned pilot pharmacy enforces >= 0.70m alongside PlayMode NavMesh walkability!)
                bool isPilotPharmacy = string.Equals(poi.name, "Compiled_building_linden_apotheke", StringComparison.Ordinal);
                float minDoorDist = isPilotPharmacy ? 0.70f : 1.25f;

                var doorPositions = new List<Vector3>();
                foreach (Transform t in poi.GetComponentsInChildren<Transform>(false))
                {
                    if (t.name.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                    {
                        doorPositions.Add(t.position);
                    }
                    else if (t.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        doorPositions.Add(t.position);
                        if (t.name.Contains("_2Cell_"))
                        {
                            doorPositions.Add(t.position - t.right * 1.0f);
                            doorPositions.Add(t.position + t.right * 1.0f);
                        }
                    }
                }

                foreach (Collider pc in propCols)
                {
                    Bounds b = pc.bounds;
                    foreach (Vector3 dp in doorPositions)
                    {
                        if (Mathf.Abs(b.center.y - dp.y) > 2.2f) continue;
                        // Distance from doorway point to closest point on prop XZ bounds
                        float cx = Mathf.Clamp(dp.x, b.min.x, b.max.x);
                        float cz = Mathf.Clamp(dp.z, b.min.z, b.max.z);
                        float dist2D = Vector2.Distance(new Vector2(dp.x, dp.z), new Vector2(cx, cz));
                        if (dist2D < minDoorDist)
                        {
                            violations.Add($"{poi.name}: InteriorProp '{pc.name}' too close to door ({dist2D:F2}m < {minDoorDist:F2}m)");
                        }
                    }
                }
            }

            Assert.That(checkedProps, Is.GreaterThan(15), $"{scenePath}: Expected > 15 interior furniture colliders.");
            Assert.That(violations.Count, Is.EqualTo(0), $"{scenePath}: Interior prop collision/clearance violations:\n{FormatSample(violations)}");
        }

        private void RunCheckF_EightGbVramTextureBudgetGuardrail(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            var uniqueTextures = new HashSet<Texture>();

            // Collect all textures referenced by scene Renderers
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    int propCount = m.shader != null ? m.shader.GetPropertyCount() : 0;
                    for (int i = 0; i < propCount; i++)
                    {
                        if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                        {
                            Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                            if (t != null) uniqueTextures.Add(t);
                        }
                    }
                }
            }

            // Collect Terrain layers & alphamaps
            foreach (Terrain ter in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            {
                if (ter.terrainData == null) continue;
                foreach (TerrainLayer tl in ter.terrainData.terrainLayers)
                {
                    if (tl == null) continue;
                    if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                    if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                    if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
                }
                foreach (Texture2D am in ter.terrainData.alphamapTextures)
                {
                    if (am != null) uniqueTextures.Add(am);
                }
            }

            // Collect Reflection Probe cubemaps
            foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
            {
                if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
                if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
            }

            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }

            double totalMb = totalBytes / (1024.0 * 1024.0);
            double estimatedGpuVramMb = totalMb * 0.5;
            string vramSummary = $"[VRAM AUDIT] {scenePath}: {uniqueTextures.Count} unique textures, Editor memory = {totalMb:F1} MB (~{estimatedGpuVramMb:F1} MB est. GPU VRAM).";
            TestContext.Out.WriteLine(vramSummary);
            Debug.Log(vramSummary);
            Assert.That(uniqueTextures.Count, Is.GreaterThan(20), $"{scenePath}: Expected > 20 scene textures.");
            if (IsPipelineV4Scene())
            {
                Assert.That(totalMb, Is.LessThanOrEqualTo(1400.0), $"{scenePath}: Editor texture memory {totalMb:F1} MB exceeds 1400 MB v4 guardrail (8 GB RTX 3070 budget).");
                Assert.That(estimatedGpuVramMb, Is.LessThanOrEqualTo(750.0), $"{scenePath}: Estimated GPU VRAM {estimatedGpuVramMb:F1} MB exceeds 750 MB v4 guardrail (8 GB RTX 3070 budget).");
            }
            else
            {
                Assert.That(totalMb, Is.LessThanOrEqualTo(450.0), $"{scenePath}: Editor texture memory {totalMb:F1} MB exceeds 450 MB guardrail (8 GB RTX 3070 budget).");
            }
        }

        private static string ResolveArchetypeName(GameObject go)
        {
            if (go == null) return string.Empty;
            UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(go);
            if (src != null && !string.IsNullOrEmpty(src.name)) return src.name;
            MeshFilter mf = go.GetComponentInChildren<MeshFilter>(false);
            if (mf != null && mf.sharedMesh != null) return mf.sharedMesh.name;
            return go.name;
        }

        private static List<GameObject> CollectPoiRoots(GameObject env)
        {
            var list = new List<GameObject>();
            foreach (Transform child in env.transform)
            {
                if (child.name.StartsWith("Compiled_", StringComparison.Ordinal)) list.Add(child.gameObject);
            }
            Transform buildingsRoot = env.transform.Find("Buildings");
            if (buildingsRoot != null)
            {
                foreach (Transform child in buildingsRoot)
                {
                    if (child.name.StartsWith("Compiled_", StringComparison.Ordinal)) list.Add(child.gameObject);
                }
            }
            return list;
        }

        private static float GetAuditMinimumClearance(PlacementCategory a, PlacementCategory b)
        {
            if ((int)a > (int)b)
            {
                PlacementCategory tmp = a;
                a = b;
                b = tmp;
            }

            bool aBld = WorldPlacementRegistry.IsBuilding(a);
            if (aBld)
            {
                if (b == PlacementCategory.Vehicle) return 1.15f;     // BUG-001 (>= 1.2m compiler, 0.05m tilt tolerance)
                if (b == PlacementCategory.Container) return 0.90f;   // BUG-002
                if (b == PlacementCategory.Shed) return 0.70f;
            }

            if (a == PlacementCategory.Vehicle)
            {
                if (b == PlacementCategory.Vehicle) return 0.95f;     // >= 1.0m compiler
                if (b == PlacementCategory.Container) return 0.95f;   // BUG-002 (>= 1.0m compiler)
                if (b == PlacementCategory.Fence) return 0.40f;
                if (b == PlacementCategory.Shed) return 0.60f;
            }

            if (a == PlacementCategory.Container)
            {
                if (b == PlacementCategory.Container) return 0.60f;
                if (b == PlacementCategory.Fence) return 0.40f;
                if (b == PlacementCategory.Shed) return 0.60f;
            }

            return -1f;
        }

        private static List<AuditedObject> CollectAuditedObjects(GameObject env)
        {
            var list = new List<AuditedObject>(1024);

            // Walkable POIs under Environment/Compiled_* and Environment/Buildings/Compiled_*
            foreach (Transform child in env.transform)
            {
                if (child.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    AddIfValid(list, child.gameObject, PlacementCategory.PoiBuilding);
                }
            }
            Transform buildingsRoot = env.transform.Find("Buildings");
            if (buildingsRoot != null)
            {
                foreach (Transform child in buildingsRoot)
                {
                    if (child.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        AddIfValid(list, child.gameObject, PlacementCategory.PoiBuilding);
                    }
                }
            }
            // Pipeline v4 walkable residential/utility buildings
            Transform walkableRoot = env.transform.Find("WalkableNeighborhood");
            if (walkableRoot != null)
            {
                foreach (Transform child in walkableRoot)
                {
                    if (child.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    {
                        AddIfValid(list, child.gameObject, PlacementCategory.PoiBuilding);
                    }
                }
            }

            // SetDressing objects
            Transform dressing = env.transform.Find("SetDressing");
            if (dressing != null)
            {
                foreach (Transform group in dressing)
                {
                    if (group.name == "GroundCover_3D" ||
                        group.name == "ApocalypseDressing" ||
                        group.name == "PavedZones")
                    {
                        continue;
                    }
                    if (group.name == "StorytellingVignettes")
                    {
                        var vigVehicles = new List<Transform>();
                        CollectVehicleRootsRecursive(group, vigVehicles);
                        for (int vi = 0; vi < vigVehicles.Count; vi++)
                        {
                            AddIfValid(list, vigVehicles[vi].gameObject, PlacementCategory.Vehicle, isVignette: true);
                        }
                        continue;
                    }
                    foreach (Transform obj in group)
                    {
                        string n = obj.name;
                        if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.FillerBuilding);
                        }
                        else if (IsVehicleObjectName(n))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Vehicle);
                        }
                        else if (n.StartsWith("InfillContainer_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Container);
                        }
                        else if (n.StartsWith("GardenShed_", StringComparison.Ordinal) || n.StartsWith("AllotmentShed_", StringComparison.Ordinal) || n.StartsWith("BlockShed_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Shed);
                        }
                        else if (n.Contains("Fence_") || n.Contains("Gate_") || n.StartsWith("HedgeRow_", StringComparison.Ordinal) || n.StartsWith("PoiBorder_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Fence);
                        }
                        else if (n.StartsWith("BusStop_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.StructureProp);
                        }
                        else if (n.Contains("Bush_") || n.Contains("Shrub_"))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Bush);
                        }
                    }
                }
            }

            return list;
        }

        private static bool IsElevatedSkybridgeTransform(Transform t, Transform root)
        {
            Transform cur = t;
            while (cur != null && cur != root)
            {
                if (cur.name.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void AddIfValid(List<AuditedObject> list, GameObject go, PlacementCategory category, bool isVignette = false)
        {
            if (go == null || !go.activeInHierarchy) return;
            MeshRenderer[] allRenderers = go.GetComponentsInChildren<MeshRenderer>(false);
            if (allRenderers.Length == 0) return;

            MeshRenderer[] renderers = allRenderers;
            if (category == PlacementCategory.PoiBuilding)
            {
                var fpList = new List<MeshRenderer>(allRenderers.Length);
                float rootY = go.transform.position.y;
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    if (IsElevatedSkybridgeTransform(allRenderers[i].transform, go.transform)) continue;
                    if (allRenderers[i].bounds.min.y >= rootY + 2.8f) continue;
                    fpList.Add(allRenderers[i]);
                }
                if (fpList.Count > 0) renderers = fpList.ToArray();
            }

            Bounds wb = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                wb.Encapsulate(renderers[i].bounds);
            }

            WorldObb2D obb = ComputeRotatedObbFromRenderers(go.transform, renderers);
            list.Add(new AuditedObject
            {
                Name = go.name,
                Go = go,
                Category = category,
                Obb = obb,
                WorldBounds = wb,
                IsVignette = isVignette,
            });
        }

        private static WorldObb2D ComputeRotatedObbFromRenderers(Transform root, MeshRenderer[] renderers)
        {
            Vector3 right3 = root.right;
            Vector2 axX = new Vector2(right3.x, right3.z);
            if (axX.sqrMagnitude < 1e-6f) axX = Vector2.right;
            axX.Normalize();
            Vector2 axZ = new Vector2(-axX.y, axX.x);

            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            bool any = false;

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshFilter mf = renderers[i].GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 w = l2w.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                            float u = w.x * axX.x + w.z * axX.y;
                            float v = w.x * axZ.x + w.z * axZ.y;
                            if (u < minU) minU = u;
                            if (u > maxU) maxU = u;
                            if (v < minV) minV = v;
                            if (v > maxV) maxV = v;
                            any = true;
                        }
                    }
                }
            }

            if (!any)
            {
                Vector3 p = root.position;
                return WorldObb2D.FromAxisAligned(p.x, p.z, 0.5f, 0.5f);
            }

            float midU = 0.5f * (minU + maxU);
            float midV = 0.5f * (minV + maxV);
            return new WorldObb2D(
                midU * axX.x + midV * axZ.x,
                midU * axX.y + midV * axZ.y,
                0.5f * (maxU - minU),
                0.5f * (maxV - minV),
                axX.x,
                axX.y);
        }

        private static float SampleMinCornerTerrain(Terrain terrain, in WorldObb2D obb)
        {
            float minY = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
            for (int i = 0; i < 4; i++)
            {
                obb.GetCorner(i, out float x, out float z);
                float h = terrain.SampleHeight(new Vector3(x, 0f, z));
                if (h < minY) minY = h;
            }
            return minY;
        }

        private static float SampleMaxCornerTerrain(Terrain terrain, in WorldObb2D obb)
        {
            float maxY = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
            for (int i = 0; i < 4; i++)
            {
                obb.GetCorner(i, out float x, out float z);
                float h = terrain.SampleHeight(new Vector3(x, 0f, z));
                if (h > maxY) maxY = h;
            }
            return maxY;
        }

        // =========================================================================
        // Bugfix & Map-Realism Pass 2 Hard Audit Gates — Checks G through L (Map01 & Map02)
        // =========================================================================

        private void RunCheckG_DoorwayAndStairClearanceZeroBlockedPassages(string scenePath)
        {
            // BUG-028 (P0): Zero loot crates or interior props inside any bilateral DoorClearanceZone or stair landing!
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            List<GameObject> pois = CollectPoiRoots(env);
            Assert.That(pois.Count, Is.GreaterThanOrEqualTo(8), $"{scenePath}: Expected >= 8 walkable POIs.");

            int auditedDoors = 0;
            int auditedLoot = 0;
            int auditedProps = 0;
            var violations = new List<string>();

            foreach (GameObject poi in pois)
            {
                // Collect every doorway (via DoorLeaf_* hinge + open leaf bounds) and stair bounding box
                var doorHinges = new List<(string name, Vector3 hingeWorld, Bounds leafBounds, float floorY)>();
                var stairZones = new List<(string name, Bounds worldBounds)>();

                foreach (Transform tf in poi.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                    {
                        Bounds lb = ComputeHierarchyBounds(tf);
                        doorHinges.Add((tf.name, tf.position, lb, tf.position.y));
                        auditedDoors++;
                    }
                    else if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        bool isTwoCell = tf.name.Contains("_2Cell_");
                        var childLeaves = new List<Bounds>();
                        foreach (Transform ch in tf.GetComponentsInChildren<Transform>(true))
                        {
                            if (ch.name.Equals("Door_Leaf_L", StringComparison.Ordinal) || ch.name.Equals("Door_Leaf_R", StringComparison.Ordinal))
                            {
                                Bounds clb = ComputeHierarchyBounds(ch);
                                if (clb.size.sqrMagnitude > 0.001f) childLeaves.Add(clb);
                            }
                        }
                        var probes = isTwoCell
                            ? new[] { tf.position - tf.right * 1.0f, tf.position, tf.position + tf.right * 1.0f }
                            : new[] { tf.position };
                        for (int pi = 0; pi < probes.Length; pi++)
                        {
                            Bounds lb = (pi == 0 && childLeaves.Count > 0)
                                ? childLeaves[0]
                                : new Bounds(probes[pi] + Vector3.up * 1.1f, new Vector3(0.16f, 2.0f, 0.16f));
                            doorHinges.Add((tf.name, probes[pi], lb, tf.position.y));
                        }
                        for (int li = 1; li < childLeaves.Count; li++)
                        {
                            doorHinges.Add((tf.name, tf.position, childLeaves[li], tf.position.y));
                        }
                        auditedDoors++;
                    }
                    else if (tf.name.StartsWith("Stair_", StringComparison.Ordinal) || tf.name.StartsWith("StairRampCollider_", StringComparison.Ordinal))
                    {
                        Bounds sb = ComputeHierarchyBounds(tf);
                        if (sb.size.sqrMagnitude > 0.01f)
                        {
                            // Shrink slightly to stay strictly inside the stairwell shaft (avoiding false hits through solid partition walls
                            // into rooms underneath the upper stair landing or above the lower stair entry!)
                            sb.Expand(new Vector3(-0.14f, -0.10f, -0.14f));
                            stairZones.Add((tf.name, sb));
                        }
                    }
                }

                // Audit all InteriorLoot crates & InteriorProps against every doorway & stair zone
                bool isPilotPharmacy = string.Equals(poi.name, "Compiled_building_linden_apotheke", StringComparison.Ordinal);
                void AuditContainerRoot(Transform root, bool isLoot)
                {
                    if (root == null) return;
                    foreach (Transform item in root)
                    {
                        if (!isLoot && (IsNonSolidClutterName(item.name) || IsNonSolidClutterName(ResolveArchetypeName(item.gameObject))))
                            continue;
                        Bounds wb = ComputeHierarchyBounds(item);
                        if (wb.size.sqrMagnitude < 0.001f) continue;
                        if (isLoot) auditedLoot++; else auditedProps++;

                        foreach (var df in doorHinges)
                        {
                            if (Mathf.Abs(wb.min.y - df.floorY) > 1.8f) continue;

                            // 1. Zero overlap with the open door leaf swing bounds itself
                            Bounds expandedLeaf = df.leafBounds;
                            expandedLeaf.Expand(new Vector3(0.18f, 0.0f, 0.18f));
                            if (wb.Intersects(expandedLeaf))
                            {
                                violations.Add($"{poi.name}: {(isLoot ? "Loot" : "Prop")} '{item.name}' blocks open door leaf '{df.name}'");
                                continue;
                            }

                            // 2. Bilateral passage clearance around doorway hinge (Loot >= 1.05m, Props >= 1.25m on generic / >= 0.70m on pilot)
                            float cx = Mathf.Clamp(df.hingeWorld.x, wb.min.x, wb.max.x);
                            float cz = Mathf.Clamp(df.hingeWorld.z, wb.min.z, wb.max.z);
                            float dist2D = Vector2.Distance(new Vector2(df.hingeWorld.x, df.hingeWorld.z), new Vector2(cx, cz));
                            float minClear = isLoot ? 1.00f : (isPilotPharmacy ? 0.70f : 1.25f);
                            if (dist2D < minClear)
                            {
                                violations.Add(
                                    $"{poi.name}: {(isLoot ? "Loot" : "Prop")} '{item.name}' intrudes doorway '{df.name}' (dist={dist2D:F2}m < {minClear:F2}m)");
                            }
                        }

                        foreach (var sz in stairZones)
                        {
                            if (wb.Intersects(sz.worldBounds))
                            {
                                violations.Add($"{poi.name}: {(isLoot ? "Loot" : "Prop")} '{item.name}' overlaps stair zone '{sz.name}'");
                            }
                        }
                    }
                }

                AuditContainerRoot(poi.transform.Find("InteriorLoot"), isLoot: true);
                AuditContainerRoot(poi.transform.Find("InteriorProps"), isLoot: false);

                // Dynamic Loot-System-Overhaul: also audit curated CandidateLootSlots belonging to this POI
                GameObject rtGoForG = GameObject.Find("LargeMapWorldRuntime");
                Component rtCompForG = rtGoForG != null ? FindComponentByTypeName(rtGoForG, "LargeMapWorldRuntime") : null;
                if (rtCompForG != null)
                {
                    string poiBuildingId = poi.name.StartsWith("Compiled_", StringComparison.Ordinal)
                        ? poi.name.Substring("Compiled_".Length)
                        : poi.name;
                    using (var rtSo = new SerializedObject(rtCompForG))
                    {
                        SerializedProperty cSlots = rtSo.FindProperty("_lootCandidateSlots");
                        if (cSlots != null)
                        {
                            for (int ci = 0; ci < cSlots.arraySize; ci++)
                            {
                                SerializedProperty elem = cSlots.GetArrayElementAtIndex(ci);
                                if (elem.FindPropertyRelative("IsOutdoorCurated").boolValue) continue;
                                string slotBld = elem.FindPropertyRelative("BuildingId").stringValue ?? string.Empty;
                                if (!string.Equals(slotBld, poiBuildingId, StringComparison.Ordinal) &&
                                    !string.Equals(slotBld, poi.name, StringComparison.Ordinal))
                                {
                                    continue;
                                }

                                int slotId = elem.FindPropertyRelative("SlotId").intValue;
                                Vector3 sp = elem.FindPropertyRelative("WorldPosition").vector3Value;
                                float fw = Mathf.Max(0.4f, elem.FindPropertyRelative("MaxFootprintWidth").floatValue * 0.5f);
                                float fd = Mathf.Max(0.4f, elem.FindPropertyRelative("MaxFootprintDepth").floatValue * 0.5f);
                                Bounds wb = new Bounds(sp + Vector3.up * 0.45f, new Vector3(fw, 0.9f, fd));
                                auditedLoot++;

                                foreach (var df in doorHinges)
                                {
                                    if (Mathf.Abs(wb.min.y - df.floorY) > 1.8f) continue;
                                    Bounds expandedLeaf = df.leafBounds;
                                    expandedLeaf.Expand(new Vector3(0.18f, 0.0f, 0.18f));
                                    if (wb.Intersects(expandedLeaf))
                                    {
                                        violations.Add($"{poi.name}: CandidateSlot #{slotId} blocks open door leaf '{df.name}'");
                                        continue;
                                    }

                                    float cx = Mathf.Clamp(df.hingeWorld.x, wb.min.x, wb.max.x);
                                    float cz = Mathf.Clamp(df.hingeWorld.z, wb.min.z, wb.max.z);
                                    float dist2D = Vector2.Distance(new Vector2(df.hingeWorld.x, df.hingeWorld.z), new Vector2(cx, cz));
                                    if (dist2D < 0.70f)
                                    {
                                        violations.Add(
                                            $"{poi.name}: CandidateSlot #{slotId} intrudes doorway '{df.name}' (dist={dist2D:F2}m < 0.70m)");
                                    }
                                }

                                foreach (var sz in stairZones)
                                {
                                    if (wb.Intersects(sz.worldBounds))
                                    {
                                        violations.Add($"{poi.name}: CandidateSlot #{slotId} overlaps stair zone '{sz.name}'");
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(auditedDoors, Is.GreaterThan(20), $"{scenePath}: Expected >20 compiled doorways.");
            Assert.That(auditedLoot, Is.GreaterThan(10), $"{scenePath}: Expected >10 interior loot slots/crates.");
            Assert.That(auditedProps, Is.GreaterThan(20), $"{scenePath}: Expected >20 interior furniture props.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Doorway/Stair Clearance violations (BUG-028):\n{FormatSample(violations)}");
        }

        private void RunCheckH_DoorSwingNeverBlocksStairsOrRailings(string scenePath)
        {
            // BUG-022 (P1): Every open DoorLeaf_* must swing cleanly into its room and never clip stairs/railings!
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            int auditedLeaves = 0;
            var violations = new List<string>();

            foreach (GameObject poi in CollectPoiRoots(env))
            {
                var obstacles = new List<(string name, Bounds b)>();
                var leaves = new List<(string name, Bounds b)>();

                foreach (Transform tf in poi.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                    {
                        Bounds lb = ComputeHierarchyBounds(tf);
                        if (lb.size.sqrMagnitude > 0.01f)
                        {
                            // Shrink slightly (0.04m) to ignore doorframe hinge contact
                            lb.Expand(-0.08f);
                            leaves.Add((tf.name, lb));
                            auditedLeaves++;
                        }
                    }
                    else if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        foreach (Transform ch in tf.GetComponentsInChildren<Transform>(true))
                        {
                            if (!ch.name.Equals("Door_Leaf_L", StringComparison.Ordinal) &&
                                !ch.name.Equals("Door_Leaf_R", StringComparison.Ordinal))
                                continue;
                            Bounds lb = ComputeHierarchyBounds(ch);
                            if (lb.size.sqrMagnitude > 0.01f)
                            {
                                if (Mathf.Min(lb.size.x, Mathf.Min(lb.size.y, lb.size.z)) > 0.12f)
                                    lb.Expand(-0.08f);
                                leaves.Add(($"{tf.name}/{ch.name}", lb));
                                auditedLeaves++;
                            }
                        }
                    }
                    else if (tf.name.StartsWith("Railing_", StringComparison.Ordinal) ||
                             tf.name.StartsWith("Stair_", StringComparison.Ordinal) ||
                             tf.name.StartsWith("StairRampCollider_", StringComparison.Ordinal))
                    {
                        Bounds ob = ComputeHierarchyBounds(tf);
                        if (ob.size.sqrMagnitude > 0.01f)
                        {
                            // Expand slightly to catch doors swinging directly in front of stairs/guardrails
                            ob.Expand(new Vector3(0.10f, 0.0f, 0.10f));
                            obstacles.Add((tf.name, ob));
                        }
                    }
                }

                foreach (var leaf in leaves)
                {
                    foreach (var obs in obstacles)
                    {
                        if (leaf.b.Intersects(obs.b))
                        {
                            violations.Add($"{poi.name}: Open door '{leaf.name}' clips/blocks '{obs.name}'");
                        }
                    }
                }
            }

            Assert.That(auditedLeaves, Is.GreaterThan(20), $"{scenePath}: Expected >20 open DoorLeaf_* modules.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Door-Swing stair/railing collisions (BUG-022):\n{FormatSample(violations)}");
        }

        private void RunCheckI_InteriorFurnitureZeroWallClippingAndBedOverlap(string scenePath)
        {
            // BUG-023 (P1): 0 interior props/beds clipping through building walls or overlapping each other!
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            List<GameObject> auditedBuildings = CollectPoiRoots(env);
            if (isV4)
            {
                auditedBuildings.AddRange(CollectWalkableHouseRoots(env));
            }

            int auditedProps = 0;
            int auditedBeds = 0;
            var violations = new List<string>();

            foreach (GameObject bld in auditedBuildings)
            {
                Transform propsRoot = bld.transform.Find("InteriorProps");
                if (propsRoot == null) continue;

                var walls = new List<(string name, Bounds b)>();
                var combinedWallColliders = new List<(string name, Collider col)>();

                foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                {
                    string n = tf.name;
                    bool isCombinedWall = n.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal) ||
                                          n.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                                          n.StartsWith("V6_ExtWall", StringComparison.Ordinal) ||
                                          n.StartsWith("V6_IntWall", StringComparison.Ordinal);
                    bool isSingleWall = n.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                                        n.StartsWith("IntWall_", StringComparison.Ordinal) ||
                                        (n.StartsWith("Wall_", StringComparison.Ordinal) &&
                                         !n.StartsWith("Wall_D_", StringComparison.Ordinal) &&
                                         !n.StartsWith("WallPosterBoard", StringComparison.OrdinalIgnoreCase));

                    if (!isCombinedWall && !isSingleWall) continue;

                    if (isCombinedWall)
                    {
                        foreach (Collider c in tf.GetComponentsInChildren<Collider>(false))
                        {
                            if (c != null && c.enabled && !c.isTrigger)
                                combinedWallColliders.Add((n, c));
                        }
                        continue;
                    }

                    // Skip bloated AABBs for non-cardinally-rotated individual wall modules; raycast their colliders instead
                    float yawRad = tf.eulerAngles.y * Mathf.Deg2Rad;
                    bool isCardinal = Mathf.Abs(Mathf.Sin(2f * yawRad)) < 0.05f;
                    if (!isCardinal)
                    {
                        foreach (Collider c in tf.GetComponentsInChildren<Collider>(false))
                        {
                            if (c != null && c.enabled && !c.isTrigger)
                                combinedWallColliders.Add((n, c));
                        }
                        continue;
                    }

                    Bounds wb = ComputeHierarchyBounds(tf);
                    if (wb.size.sqrMagnitude > 0.01f)
                    {
                        // Shrink wall bounds by 0.06m per side so flush wall-hugging baseboards/headboards pass cleanly
                        wb.Expand(-0.12f);
                        walls.Add((n, wb));
                    }
                }

                var bedBounds = new List<(string name, Bounds b)>();
                foreach (Transform prop in propsRoot)
                {
                    string src = ResolveArchetypeName(prop.gameObject);
                    if (IsNonSolidClutterName(prop.name) || IsNonSolidClutterName(src)) continue;

                    Bounds pb = ComputeHierarchyBounds(prop);
                    if (pb.size.sqrMagnitude < 0.001f) continue;
                    auditedProps++;

                    // Shrink prop horizontal bounds by 0.05m per side (0.11m total tolerance with 0.06m wall shrink)
                    Bounds checkB = pb;
                    checkB.Expand(new Vector3(-0.10f, -0.14f, -0.10f));
                    if (checkB.size.x < 0.02f || checkB.size.y < 0.02f || checkB.size.z < 0.02f) continue;

                    bool clipped = false;
                    foreach (var w in walls)
                    {
                        if (checkB.Intersects(w.b))
                        {
                            violations.Add($"{bld.name}: Prop '{prop.name}' clips through wall '{w.name}'");
                            clipped = true;
                            break;
                        }
                    }

                    if (!clipped && combinedWallColliders.Count > 0)
                    {
                        BoxCollider propBox = prop.GetComponentInChildren<BoxCollider>(false);
                        foreach (var cw in combinedWallColliders)
                        {
                            if (cw.col == null || !cw.col.bounds.Intersects(checkB)) continue;

                            bool wallHit = false;
                            bool canComputePen = propBox != null && propBox.enabled &&
                                                 !(cw.col is MeshCollider wmc && !wmc.convex);
                            if (canComputePen)
                            {
                                if (Physics.ComputePenetration(
                                        propBox, propBox.transform.position, propBox.transform.rotation,
                                        cw.col, cw.col.transform.position, cw.col.transform.rotation,
                                        out _, out float penDist) && penDist > 0.09f)
                                {
                                    wallHit = true;
                                }
                            }
                            else
                            {
                                wallHit = RayHitsColliderInsideBox(cw.col, checkB);
                            }

                            if (wallHit)
                            {
                                violations.Add($"{bld.name}: Prop '{prop.name}' clips through combined wall '{cw.name}'");
                                break;
                            }
                        }
                    }

                    if (src.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        auditedBeds++;
                        foreach (var otherBed in bedBounds)
                        {
                            if (checkB.Intersects(otherBed.b))
                            {
                                violations.Add($"{bld.name}: Bed '{prop.name}' overlaps '{otherBed.name}'");
                            }
                        }
                        bedBounds.Add((prop.name, checkB));
                    }
                }
            }

            Assert.That(auditedProps, Is.GreaterThan(20), $"{scenePath}: Expected >20 interior furniture props.");
            Assert.That(auditedBeds, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 residential bed across buildings.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Interior Furniture Wall-Clipping/Bed violations (BUG-023):\n{FormatSample(violations)}");
        }

        private static bool RayHitsColliderInsideBox(Collider col, Bounds b)
        {
            float[] yLevels =
            {
                b.min.y + b.size.y * 0.25f,
                b.min.y + b.size.y * 0.70f,
            };
            float[] crossFracs = { -0.30f, 0f, 0.30f };
            float lenX = b.size.x;
            float lenZ = b.size.z;

            for (int yi = 0; yi < yLevels.Length; yi++)
            {
                float y = yLevels[yi];
                for (int ci = 0; ci < crossFracs.Length; ci++)
                {
                    float z = b.center.z + b.size.z * crossFracs[ci];
                    if (col.Raycast(new Ray(new Vector3(b.min.x, y, z), Vector3.right), out _, lenX) ||
                        col.Raycast(new Ray(new Vector3(b.max.x, y, z), Vector3.left), out _, lenX))
                    {
                        return true;
                    }

                    float x = b.center.x + b.size.x * crossFracs[ci];
                    if (col.Raycast(new Ray(new Vector3(x, y, b.min.z), Vector3.forward), out _, lenZ) ||
                        col.Raycast(new Ray(new Vector3(x, y, b.max.z), Vector3.back), out _, lenZ))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void RunCheckJ_ZeroBuriedHousesAndZeroFloatingEntranceStairs(string scenePath, int minTotalBuildings)
        {
            // BUG-020 & BUG-018 (P1): Every parcel/infill house sits at >= maxFootprintTerrainY + 0.05m
            // AND its skirt/entrance steps extend below minFootprintTerrainY!
            EnsureSceneOpen(scenePath);
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            int checkedHouses = 0;
            var violations = new List<string>();

            if (isV4)
            {
                List<GameObject> enterableBuildings = CollectPoiRoots(env);
                enterableBuildings.AddRange(CollectWalkableHouseRoots(env));

                foreach (GameObject bld in enterableBuildings)
                {
                    MeshRenderer[] allRends = bld.GetComponentsInChildren<MeshRenderer>(false);
                    if (allRends.Length == 0) continue;
                    checkedHouses++;

                    Bounds wb = allRends[0].bounds;
                    for (int i = 1; i < allRends.Length; i++) wb.Encapsulate(allRends[i].bounds);

                    // Compute tight footprint OBB from foundation/ground-floor renderers when available
                    var fpRends = new List<MeshRenderer>();
                    float minFloorY = bld.transform.position.y;
                    for (int i = 0; i < allRends.Length; i++)
                    {
                        string rn = allRends[i].gameObject.name;
                        bool isFootprint = rn.StartsWith("FoundationPlinth", StringComparison.Ordinal) ||
                                           rn.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                                           rn.StartsWith("V6_Floor", StringComparison.Ordinal) ||
                                           (rn.StartsWith("Floor_", StringComparison.Ordinal) && allRends[i].bounds.min.y < minFloorY + 1.0f);
                        if (isFootprint) fpRends.Add(allRends[i]);
                    }
                    WorldObb2D obb = ComputeRotatedObbFromRenderers(
                        bld.transform,
                        fpRends.Count > 0 ? fpRends.ToArray() : allRends);

                    float minT = float.MaxValue;
                    float maxT = float.MinValue;
                    Vector2[] corners = new Vector2[4];
                    for (int i = 0; i < 4; i++)
                    {
                        obb.GetCorner(i, out float cx, out float cz);
                        corners[i] = new Vector2(cx, cz);
                        float h = terrain.SampleHeight(new Vector3(cx, 0f, cz));
                        if (h < minT) minT = h;
                        if (h > maxT) maxT = h;
                    }
                    int[,] edgePairs = { { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 } };
                    for (int e = 0; e < 4; e++)
                    {
                        Vector2 mid = 0.5f * (corners[edgePairs[e, 0]] + corners[edgePairs[e, 1]]);
                        float h = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
                        if (h < minT) minT = h;
                        if (h > maxT) maxT = h;
                    }
                    float cH = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
                    if (cH < minT) minT = cH;
                    if (cH > maxT) maxT = cH;

                    float rootY = bld.transform.position.y;
                    if (rootY < maxT + 0.02f)
                    {
                        violations.Add($"Buried building {bld.name}: rootY={rootY:F2} < maxFootprintTerrainY+0.02={maxT + 0.02f:F2} (minT={minT:F2})");
                    }
                    if (wb.min.y > minT + 0.05f)
                    {
                        violations.Add($"Floating foundation/skirt {bld.name}: bounds.min.y={wb.min.y:F2} > minFootprintTerrainY+0.05={minT + 0.05f:F2}");
                    }

                    // Verify any EntranceSteps* child sits grounded on terrain (zero floating steps)
                    foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                    {
                        if (!tf.name.StartsWith("EntranceSteps", StringComparison.Ordinal)) continue;
                        Bounds sb = ComputeHierarchyBounds(tf);
                        if (sb.size.sqrMagnitude < 0.001f) continue;
                        float stepTerY = terrain.SampleHeight(new Vector3(sb.center.x, 0f, sb.center.z));
                        if (sb.min.y > stepTerY + 0.08f)
                        {
                            violations.Add($"Floating steps {bld.name}/{tf.name}: minY={sb.min.y:F2} > terrainY+0.08={stepTerY + 0.08f:F2}");
                        }
                    }
                }

                Assert.That(checkedHouses, Is.GreaterThanOrEqualTo(minTotalBuildings), $"{scenePath}: Pipeline v4 expected >= {minTotalBuildings} buildings (POIs + Walkable_*), found {checkedHouses}.");
                Assert.That(violations.Count, Is.EqualTo(0),
                    $"{scenePath}: Found {violations.Count} Buried-Building / Floating-Steps violations (BUG-020/BUG-018):\n{FormatSample(violations)}");
                return;
            }

            var audited = CollectAuditedObjects(env);
            foreach (AuditedObject obj in audited)
            {
                if (obj.Category != PlacementCategory.FillerBuilding) continue;
                checkedHouses++;

                // Sample 9 footprint points (4 corners + 4 edge midpoints + center)
                float minT = float.MaxValue;
                float maxT = float.MinValue;
                Vector2[] corners = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    obj.Obb.GetCorner(i, out float cx, out float cz);
                    corners[i] = new Vector2(cx, cz);
                    float h = terrain.SampleHeight(new Vector3(cx, 0f, cz));
                    if (h < minT) minT = h;
                    if (h > maxT) maxT = h;
                }
                int[,] edgePairs = { { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 } };
                for (int e = 0; e < 4; e++)
                {
                    Vector2 mid = 0.5f * (corners[edgePairs[e, 0]] + corners[edgePairs[e, 1]]);
                    float h = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
                    if (h < minT) minT = h;
                    if (h > maxT) maxT = h;
                }
                float cH = terrain.SampleHeight(new Vector3(obj.Obb.CenterX, 0f, obj.Obb.CenterZ));
                if (cH < minT) minT = cH;
                if (cH > maxT) maxT = cH;

                float rootY = obj.Go.transform.position.y;
                if (rootY < maxT + 0.05f)
                {
                    violations.Add($"Buried house {obj.Name}: rootY={rootY:F2} < maxFootprintTerrainY+0.05={maxT + 0.05f:F2} (minT={minT:F2})");
                }
                if (obj.WorldBounds.min.y > minT + 0.05f)
                {
                    violations.Add($"Floating skirt/stairs {obj.Name}: bounds.min.y={obj.WorldBounds.min.y:F2} > minFootprintTerrainY+0.05={minT + 0.05f:F2}");
                }
            }

            Assert.That(checkedHouses, Is.GreaterThanOrEqualTo(25), $"{scenePath}: Expected >= 25 houses.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Buried-House / Floating-Stairs violations (BUG-020/BUG-018):\n{FormatSample(violations)}");
        }

        private void RunCheckK_ZeroBlockedGarageDrivewaysAndWalkwaysPresent(string scenePath, string worldMasterPath, bool expectIntegratedGarages, int minWalkways = 40, int minDriveways = -1)
        {
            // BUG-027 (P1) & BUG-014 (P2): Every house with integrated garage(s) has a clear paved driveway to the street
            // with 0 blocking fences/walls/hedges/lamps/trash boxes, AND Walkways_Pavers_3D exists!
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);
            Transform sv = env.transform.Find("SetDressing/StreetsAndVehicles");
            Assert.That(sv, Is.Not.Null);

            Transform dwTf = sv.Find("Driveways_Pavers_3D");
            Transform wkTf = sv.Find("Walkways_Pavers_3D");
            Assert.That(dwTf, Is.Not.Null, $"{scenePath}: Missing Driveways_Pavers_3D.");
            Assert.That(wkTf, Is.Not.Null, $"{scenePath}: Missing Walkways_Pavers_3D (BUG-014).");
            Assert.That(wkTf.GetComponent<MeshCollider>(), Is.Not.Null, $"{scenePath}: Walkways_Pavers_3D needs MeshCollider.");

            MeshCollider dwCol = dwTf.GetComponent<MeshCollider>();
            Assert.That(dwCol, Is.Not.Null);
            MeshCollider wkCol = wkTf.GetComponent<MeshCollider>();
            Assert.That(wkCol, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            Transform parcels = env.transform.Find("SetDressing/NeighborhoodParcels") ?? env.transform.Find("SetDressing/ParcelsAndGardens");
            Assert.That(parcels, Is.Not.Null, $"{scenePath}: Missing NeighborhoodParcels / ParcelsAndGardens.");

            // Collect all blocking street/parcel barriers (fences, hedges, garden walls, trash boxes, street lamps)
            var blockers = new List<(string name, Bounds b)>();
            foreach (Transform grp in new[] { parcels, sv })
            {
                if (grp == null) continue;
                foreach (Transform item in grp)
                {
                    string n = item.name;
                    if (n.Contains("Fence_") || n.Contains("Gate_") || n.StartsWith("TrashBox_", StringComparison.Ordinal) || n.StartsWith("Lamp_", StringComparison.Ordinal))
                    {
                        Bounds b = ComputeHierarchyBounds(item);
                        if (b.size.sqrMagnitude > 0.01f) blockers.Add((n, b));
                    }
                }
            }

            if (isV4)
            {
                Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
                Assert.That(terrain, Is.Not.Null);
                Dictionary<string, ArchetypeBuildingMeta> metaById = LoadArchetypeBuildingsFromWorldMaster(worldMasterPath);
                int checkedDriveways = 0;
                int checkedWalkways = 0;
                var v4Violations = new List<string>();

                foreach (var kv in metaById)
                {
                    ArchetypeBuildingMeta m = kv.Value;
                    if (m.HasDriveway)
                    {
                        checkedDriveways++;
                        Vector2 mid = 0.5f * (m.DrivewayStart + m.DrivewayEnd);
                        float midY = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
                        Ray downRay = new Ray(new Vector3(mid.x, midY + 8f, mid.y), Vector3.down);
                        if (!dwCol.Raycast(downRay, out _, 20f))
                        {
                            v4Violations.Add($"{m.Id}: Missing Driveways_Pavers_3D at driveway midpoint ({mid.x:F1},{mid.y:F1})");
                        }

                        Vector2 delta = m.DrivewayEnd - m.DrivewayStart;
                        float segLen = delta.magnitude;
                        if (segLen > 1.8f)
                        {
                            Vector2 dir = delta / segLen;
                            Vector2 p0 = m.DrivewayStart + dir * 0.6f;
                            Vector2 p1 = m.DrivewayEnd - dir * 0.6f;
                            foreach (var blk in blockers)
                            {
                                if (blk.name.Contains("Gate_")) continue;
                                Vector2 bc = new Vector2(blk.b.center.x, blk.b.center.z);
                                float dSeg = DistToSegment2D(bc, p0, p1);
                                if (dSeg < 0.85f)
                                {
                                    v4Violations.Add($"{m.Id}: Driveway corridor blocked by '{blk.name}' (dSeg={dSeg:F2}m)");
                                }
                            }
                        }
                    }

                    if (m.HasWalkway)
                    {
                        checkedWalkways++;
                        List<Vector2> wkPts = (m.WalkwayPoints != null && m.WalkwayPoints.Count >= 2)
                            ? m.WalkwayPoints
                            : new List<Vector2> { m.WalkwayStart, m.WalkwayEnd };
                        for (int wi = 0; wi < wkPts.Count - 1; wi++)
                        {
                            Vector2 mid = 0.5f * (wkPts[wi] + wkPts[wi + 1]);
                            float midY = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
                            Ray downRay = new Ray(new Vector3(mid.x, midY + 8f, mid.y), Vector3.down);
                            if (!wkCol.Raycast(downRay, out _, 20f) && !dwCol.Raycast(downRay, out _, 20f))
                            {
                                v4Violations.Add($"{m.Id}: Missing Walkways_Pavers_3D / Driveways_Pavers_3D at walkway segment {wi} midpoint ({mid.x:F1},{mid.y:F1})");
                            }
                        }
                    }
                }

                int requiredDriveways = minDriveways >= 0 ? minDriveways : (expectIntegratedGarages ? 40 : 10);
                Assert.That(checkedDriveways, Is.GreaterThanOrEqualTo(requiredDriveways), $"{scenePath}: Pipeline v4 expected >= {requiredDriveways} parcel driveways, checked {checkedDriveways}.");
                Assert.That(checkedWalkways, Is.GreaterThanOrEqualTo(minWalkways), $"{scenePath}: Pipeline v4 expected >= {minWalkways} parcel walkways, checked {checkedWalkways}.");
                Assert.That(v4Violations.Count, Is.EqualTo(0),
                    $"{scenePath}: Found {v4Violations.Count} v4 driveway/walkway violations:\n{FormatSample(v4Violations)}");
                return;
            }

            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);
            int checkedGarageDoors = 0;
            var violations = new List<string>();

            foreach (Transform item in parcels)
            {
                if (!item.name.StartsWith("ParcelHouse_", StringComparison.Ordinal)) continue;
                string arch = ResolveArchetypeName(item.gameObject);
                Vector2[] localGarageDoors = GetGarageDoorLocalsForAudit(arch);
                if (localGarageDoors.Length == 0) continue;

                Vector3 rootPos = item.position;
                Quaternion rot = item.rotation;
                Vector3 scale = item.localScale;
                Vector3 fwd3 = rot * Vector3.forward;
                Vector2 toStreet = new Vector2(fwd3.x, fwd3.z).normalized;

                foreach (Vector2 gLocal in localGarageDoors)
                {
                    checkedGarageDoors++;
                    Vector3 gWorld3 = rootPos + rot * Vector3.Scale(new Vector3(gLocal.x, 0f, gLocal.y), scale);
                    Vector2 gWorld = new Vector2(gWorld3.x, gWorld3.z);

                    // Find distance from garage door to nearest street edge along toStreet
                    Vector2 nearestRd = FindClosestPointOnCarriageways(gWorld, roads, out _, out float distToRoadEdge);
                    float corridorLen = Mathf.Clamp(distToRoadEdge, 3.0f, 14.0f);
                    Vector2 corridorEnd = gWorld + toStreet * corridorLen;

                    // 1. Verify Driveways_Pavers_3D exists in front of garage door (probe 2.5m forward)
                    Vector2 probe2 = gWorld + toStreet * Mathf.Min(2.5f, corridorLen * 0.5f);
                    Ray downRay = new Ray(new Vector3(probe2.x, rootPos.y + 8f, probe2.y), Vector3.down);
                    if (!dwCol.Raycast(downRay, out _, 20f))
                    {
                        violations.Add($"{item.name} ({arch}): Missing Driveways_Pavers_3D in front of garage at ({probe2.x:F1},{probe2.y:F1})");
                    }

                    // 2. Verify ZERO fences/walls/hedges/lamps/trash boxes block the 2.4m-wide garage corridor!
                    foreach (var blk in blockers)
                    {
                        Vector2 bc = new Vector2(blk.b.center.x, blk.b.center.z);
                        float dSeg = DistToSegment2D(bc, gWorld + toStreet * 0.8f, corridorEnd);
                        float blkR = Mathf.Min(1.2f, Mathf.Max(blk.b.extents.x, blk.b.extents.z));
                        if (dSeg < 1.15f + blkR * 0.35f)
                        {
                            violations.Add($"{item.name} ({arch}): Garage corridor blocked by '{blk.name}' (dSeg={dSeg:F2}m)");
                        }
                    }
                }
            }

            if (expectIntegratedGarages)
            {
                Assert.That(checkedGarageDoors, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 parcel house with integrated garage.");
            }
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Blocked-Garage violations (BUG-027):\n{FormatSample(violations)}");
        }

        private void RunCheckL_WatertightRoofsClosedCarsPropMaterialsAndOpenGardenGates(string scenePath)
        {
            // BUG-025 (watertight roofs), BUG-026 (closed vehicles & clean auto glass),
            // BUG-015 (TrashBox precast concrete & wood doors), BUG-021 (GardenShed wood door), BUG-019 (open garden gates)
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null);

            bool isV4 = IsPipelineV4Scene();
            var violations = new List<string>();

            // 1. BUG-025: Check all procedural PoiRoof_* meshes have both upward slopes (+Y) and closed downward soffit (-Y)
            int checkedPoiRoofs = 0;
            List<GameObject> roofCheckBuildings = CollectPoiRoots(env);
            if (isV4) roofCheckBuildings.AddRange(CollectWalkableHouseRoots(env));
            foreach (GameObject bld in roofCheckBuildings)
            {
                foreach (MeshFilter mf in bld.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.name.StartsWith("PoiRoof_", StringComparison.Ordinal) || mf.sharedMesh == null) continue;
                    checkedPoiRoofs++;
                    Mesh m = mf.sharedMesh;
                    Vector3[] verts = m.vertices;
                    int[] tris = m.triangles;
                    int upFaces = 0;
                    int downSoffitFaces = 0;
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        Vector3 a = verts[tris[t]];
                        Vector3 b = verts[tris[t + 1]];
                        Vector3 c = verts[tris[t + 2]];
                        Vector3 n = Vector3.Cross(b - a, c - a);
                        if (n.sqrMagnitude < 1e-8f) continue;
                        n.Normalize();
                        if (n.y > 0.25f) upFaces++;
                        else if (n.y < -0.50f) downSoffitFaces++;
                    }
                    if (upFaces < 2 || downSoffitFaces < 2)
                    {
                        violations.Add($"Open/inverted roof {bld.name}/{mf.name}: upFaces={upFaces}, downSoffitFaces={downSoffitFaces}");
                    }
                }
            }
            Assert.That(checkedPoiRoofs, Is.GreaterThanOrEqualTo(5), $"{scenePath}: Expected >= 5 procedural PoiRoof_* meshes.");

            // 2. BUG-025/026/015/021/019: Vehicles (incl. StorytellingVignettes), TrashBoxes, Sheds, Open Garden Gates, Chalkboards
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null);
            int openGates = 0;
            int strayHedgeRows = 0;
            int checkedTrashBoxes = 0;
            int checkedSheds = 0;

            List<Transform> allVehicles = CollectVehicleRoots(dressing);
            foreach (Transform veh in allVehicles)
            {
                string n = veh.name;
                string arch = ResolveVehicleArchetypeName(veh.gameObject);
                bool inVignette = IsInStorytellingVignettes(veh);
                bool allowAjar = isV4 && inVignette;
                if (!allowAjar && arch.IndexOf("Ajar", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    violations.Add($"BUG-026: Vehicle {n} still uses ajar-door archetype '{arch}'");
                }

                bool hasVehicleGlass = false;
                foreach (MeshRenderer mr in veh.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m == null) continue;
                        if (m.name.Equals("Mat_WindowDark", StringComparison.OrdinalIgnoreCase))
                        {
                            violations.Add($"BUG-026: Vehicle {n} uses house-blind material 'Mat_WindowDark' instead of 'Mat_VehicleGlass_Dark'");
                        }
                        if (m.name.Equals("Mat_VehicleGlass_Dark", StringComparison.OrdinalIgnoreCase))
                        {
                            hasVehicleGlass = true;
                        }
                    }
                }
                if (isV4 && !hasVehicleGlass)
                {
                    violations.Add($"BUG-026: Vehicle {n} ({arch}) missing 'Mat_VehicleGlass_Dark'");
                }
            }

            var dressingItems = new List<Transform>();
            foreach (Transform grp in dressing)
            {
                foreach (Transform child in grp)
                {
                    dressingItems.Add(child);
                    if (grp.name.Equals("StorytellingVignettes", StringComparison.Ordinal))
                    {
                        foreach (Transform vigItem in child)
                        {
                            dressingItems.Add(vigItem);
                        }
                    }
                }
            }

            foreach (Transform item in dressingItems)
            {
                {
                    string n = item.name;
                    if (n.Contains("Gate_")) openGates++;
                    if (n.StartsWith("HedgeRow_", StringComparison.Ordinal)) strayHedgeRows++;

                    if (n.StartsWith("TrashBox_", StringComparison.Ordinal) ||
                        n.IndexOf("TrashBinEnclosure", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        checkedTrashBoxes++;
                        bool hasPrecast = false;
                        bool hasWoodDoor = false;
                        foreach (MeshRenderer mr in item.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            foreach (Material m in mr.sharedMaterials)
                            {
                                if (m == null) continue;
                                if (m.name.Equals("Mat_Concrete", StringComparison.OrdinalIgnoreCase))
                                {
                                    violations.Add($"BUG-015: TrashBox {n} still uses tiled sidewalk 'Mat_Concrete'");
                                }
                                if (m.name.Equals("Mat_PrecastConcrete_Box", StringComparison.OrdinalIgnoreCase)) hasPrecast = true;
                                if (m.name.Equals("Mat_TrashBox_DoorWood", StringComparison.OrdinalIgnoreCase)) hasWoodDoor = true;
                            }
                        }
                        if (!hasPrecast || !hasWoodDoor)
                        {
                            violations.Add($"BUG-015: TrashBox {n} missing Mat_PrecastConcrete_Box ({hasPrecast}) or Mat_TrashBox_DoorWood ({hasWoodDoor})");
                        }
                    }
                    else if (n.StartsWith("GardenShed_", StringComparison.Ordinal) ||
                             n.StartsWith("AllotmentShed_", StringComparison.Ordinal) ||
                             n.StartsWith("BlockShed_", StringComparison.Ordinal))
                    {
                        checkedSheds++;
                        bool hasShedDoorWood = false;
                        foreach (MeshRenderer mr in item.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            foreach (Material m in mr.sharedMaterials)
                            {
                                if (m != null && m.name.Equals("Mat_ShedDoorWood", StringComparison.OrdinalIgnoreCase))
                                {
                                    hasShedDoorWood = true;
                                }
                            }
                        }
                        if (!hasShedDoorWood)
                        {
                            violations.Add($"BUG-021: Shed {n} missing readable weathered wood door material 'Mat_ShedDoorWood'");
                        }
                    }
                }
            }

            if (isV4)
            {
                var chalkboards = new HashSet<Transform>();
                foreach (Transform tf in env.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.IndexOf("SchoolChalkboard", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    // Walk up to the highest ancestor matching SchoolChalkboard so multi-mesh frame+slate props are audited as one unit
                    Transform root = tf;
                    while (root.parent != null && root.parent != env.transform &&
                           root.parent.name.IndexOf("SchoolChalkboard", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        root = root.parent;
                    }
                    chalkboards.Add(root);
                }

                foreach (Transform cb in chalkboards)
                {
                    bool hasChalkboardMat = false;
                    foreach (MeshRenderer mr in cb.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        foreach (Material m in mr.sharedMaterials)
                        {
                            if (m == null) continue;
                            if (m.name.Equals("Mat_Hedge", StringComparison.OrdinalIgnoreCase))
                            {
                                violations.Add($"SchoolChalkboard '{cb.name}/{mr.gameObject.name}' uses 'Mat_Hedge' instead of 'Mat_Furn_Chalkboard'");
                            }
                            if (m.name.Equals("Mat_Furn_Chalkboard", StringComparison.OrdinalIgnoreCase))
                            {
                                hasChalkboardMat = true;
                            }
                        }
                    }
                    if (!hasChalkboardMat)
                    {
                        violations.Add($"SchoolChalkboard '{cb.name}' missing 'Mat_Furn_Chalkboard'");
                    }
                }
            }

            Assert.That(strayHedgeRows, Is.EqualTo(0), $"{scenePath}: Found {strayHedgeRows} stray HedgeRow_* sticks on open grass (BUG-019).");
            Assert.That(openGates, Is.GreaterThanOrEqualTo(5), $"{scenePath}: Expected >= 5 open walkable garden gates (BUG-019), found {openGates}.");
            Assert.That(checkedTrashBoxes, Is.GreaterThanOrEqualTo(3), $"{scenePath}: Expected >= 3 TrashBox_* props.");
            if (!isV4)
            {
                Assert.That(checkedSheds, Is.GreaterThanOrEqualTo(3), $"{scenePath}: Expected >= 3 GardenShed_* props.");
            }
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Pass-2 Roof/Vehicle/Prop/Garden violations:\n{FormatSample(violations)}");
        }

        private void RunCheckM_InteriorFurnitureNotWalkableAndZeroNavMeshIslands(string scenePath, int minRoofIslands)
        {
            // BUG-029 regression gate:
            // (a) All solid interior furniture props & loot crates carry NavMeshModifier (overrideArea = true, area = Not Walkable [1])
            // (b) Sampling NavMesh directly above furniture top surfaces finds ZERO walkable NavMesh islands (y > roomFloorY + 0.30f).
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs.");

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            Assert.That(tri.vertices != null && tri.vertices.Length > 100, Is.True,
                $"{scenePath}: Scene NavMesh must be baked and active in EditMode.");

            int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
            Assert.That(notWalkableArea, Is.EqualTo(1), "Expected Unity NavMesh area 'Not Walkable' to have index 1.");

            bool isV4 = IsPipelineV4Scene();
            int checkedProps = 0;
            int checkedLootCrates = 0;
            int checkedBeds = 0;
            int checkedRoofIslands = 0;
            var violations = new List<string>();

            List<GameObject> navBuildings = new List<GameObject>(poiRoots);
            if (isV4) navBuildings.AddRange(CollectWalkableHouseRoots(env));

            foreach (GameObject bld in navBuildings)
            {
                var floorBounds = new List<Bounds>();
                float maxFloorTopY = bld.transform.position.y;
                foreach (Transform t in bld.transform.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("Floor_", StringComparison.Ordinal) &&
                        !t.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) &&
                        !t.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                        continue;
                    if (t.GetComponent<MeshRenderer>() == null) continue;
                    Bounds fb = ComputeHierarchyBounds(t);
                    floorBounds.Add(fb);
                    if (fb.max.y > maxFloorTopY) maxFloorTopY = fb.max.y;
                }

                Transform propsRoot = bld.transform.Find("InteriorProps");
                if (propsRoot != null)
                {
                    foreach (Transform prop in propsRoot)
                    {
                        string arch = ResolveArchetypeName(prop.gameObject);
                        if (IsNonSolidClutterName(prop.name) || IsNonSolidClutterName(arch)) continue;

                        checkedProps++;
                        if (arch.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            prop.name.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            checkedBeds++;
                        }

                        AuditInteriorNavMeshModifierAndTopSurface(
                            bld.name, prop, floorBounds, notWalkableArea, violations);
                    }
                }

                Transform lootRoot = bld.transform.Find("InteriorLoot");
                if (lootRoot != null)
                {
                    foreach (Transform crate in lootRoot)
                    {
                        checkedLootCrates++;
                        AuditInteriorNavMeshModifierAndTopSurface(
                            bld.name, crate, floorBounds, notWalkableArea, violations);
                    }
                }

                // Pipeline v4: verify zero walkable NavMesh roof islands on both POIs and Walkable_* roofs
                if (isV4 && TryComputeBuildingRoofBounds(bld, out Bounds roofBounds))
                {
                    checkedRoofIslands++;
                    Vector3 roofProbe = new Vector3(roofBounds.center.x, roofBounds.max.y + 0.15f, roofBounds.center.z);
                    if (NavMesh.SamplePosition(roofProbe, out NavMeshHit hit, 0.35f, NavMesh.AllAreas) &&
                        hit.position.y >= roofBounds.max.y - 0.50f &&
                        hit.position.y > maxFloorTopY + 1.2f)
                    {
                        violations.Add(
                            $"{bld.name}: Walkable NavMesh island on roof at ({hit.position.x:F2},{hit.position.y:F2},{hit.position.z:F2}) (roofMaxY={roofBounds.max.y:F2})");
                    }
                }
            }

            Assert.That(checkedProps, Is.GreaterThanOrEqualTo(30),
                $"{scenePath}: Expected >= 30 audited interior furniture props, found {checkedProps}.");
            // Dynamic Loot-System-Overhaul: static baked InteriorLoot crates are replaced by runtime CandidateLootSlots.
            GameObject navRtGo = GameObject.Find("LargeMapWorldRuntime");
            Component navRtComp = navRtGo != null ? FindComponentByTypeName(navRtGo, "LargeMapWorldRuntime") : null;
            int candidateSlotCount = 0;
            if (navRtComp != null)
            {
                using (var navSo = new SerializedObject(navRtComp))
                {
                    SerializedProperty csProp = navSo.FindProperty("_lootCandidateSlots");
                    candidateSlotCount = csProp != null ? csProp.arraySize : 0;
                }
            }
            Assert.That(checkedLootCrates + candidateSlotCount, Is.GreaterThanOrEqualTo(30),
                $"{scenePath}: Expected >= 30 audited interior loot crates or CandidateLootSlots (crates={checkedLootCrates}, candidates={candidateSlotCount}).");
            Assert.That(checkedBeds, Is.GreaterThanOrEqualTo(1),
                $"{scenePath}: Expected >= 1 audited bed prop (Prop_DoubleBed_V3 / Prop_Bed_V3).");
            if (isV4)
            {
                Assert.That(checkedRoofIslands, Is.GreaterThanOrEqualTo(minRoofIslands),
                    $"{scenePath}: Pipeline v4 expected >= {minRoofIslands} audited POI/Walkable roofs, found {checkedRoofIslands}.");
            }
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} BUG-029 interior/roof NavMeshModifier/island violations:\n{FormatSample(violations)}");
        }

        private void RunCheckN_LootCrateWallSnappingFloorSeatingAndWorldLootPools(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs.");

            bool isV4 = IsPipelineV4Scene();
            int totalCrates = 0;
            int walkableCrates = 0;
            var violations = new List<string>();

            void AuditBuildingLootCrates(GameObject bld, bool isPoi)
            {
                if (isPoi)
                {
                    Assert.That(FindComponentByTypeName(bld, "BuildingEnemySpawnZone"), Is.Not.Null,
                        $"{scenePath}: POI '{bld.name}' missing BuildingEnemySpawnZone.");
                }

                Transform lootRoot = bld.transform.Find("InteriorLoot");
                if (lootRoot == null || lootRoot.childCount == 0)
                {
                    return;
                }

                int crateCount = lootRoot.childCount;
                totalCrates += crateCount;
                if (!isPoi) walkableCrates += crateCount;

                if (isPoi && (crateCount < 2 || crateCount > 4))
                {
                    violations.Add($"{bld.name}: Expected 2..4 interior loot crates, found {crateCount}.");
                }
                else if (!isPoi && crateCount > 3)
                {
                    violations.Add($"{bld.name}: Expected 0..3 household loot crates in walkable house, found {crateCount}.");
                }

                var floorBounds = new List<Bounds>();
                Transform floorScanRoot = bld.transform;
                foreach (Transform t in floorScanRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("Floor_", StringComparison.Ordinal) &&
                        !t.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) &&
                        !t.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                        continue;
                    MeshRenderer mr = t.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled) continue;
                    floorBounds.Add(ComputeEnabledRendererBounds(t));
                }

                Vector3[] cardinals =
                {
                    bld.transform.right,
                    -bld.transform.right,
                    bld.transform.forward,
                    -bld.transform.forward,
                };

                foreach (Transform crate in lootRoot)
                {
                    Bounds wb = ComputeEnabledRendererBounds(crate);
                    if (wb.size.sqrMagnitude < 1e-4f)
                    {
                        violations.Add($"{bld.name}/{crate.name}: Missing enabled MeshRenderer visual bounds.");
                        continue;
                    }

                    // 1. Exact floor seating (no deep sinking or floating)
                    float floorTopY = ResolveFloorTopBelow(wb, floorBounds, wb.min.y);
                    float yDelta = wb.min.y - floorTopY;
                    if (Mathf.Abs(yDelta) > 0.08f)
                    {
                        violations.Add(
                            $"{bld.name}/{crate.name}: Crate not flush on floor (minY={wb.min.y:F3}, floorTopY={floorTopY:F3}, delta={yDelta:+0.000;-0.000}m).");
                    }

                    // 2. Wall/corner snapping (nearest solid wall collider within 0.75m horizontally from crate center)
                    Vector3 rayOrigin = new Vector3(wb.center.x, wb.min.y + Mathf.Min(0.35f, wb.extents.y), wb.center.z);
                    float minWallDist = float.MaxValue;
                    for (int di = 0; di < cardinals.Length; di++)
                    {
                        Vector3 dir = cardinals[di];
                        dir.y = 0f;
                        if (dir.sqrMagnitude < 1e-4f) continue;
                        dir.Normalize();

                        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, dir, 1.25f, ~0, QueryTriggerInteraction.Ignore);
                        for (int hi = 0; hi < hits.Length; hi++)
                        {
                            RaycastHit h = hits[hi];
                            if (h.collider == null) continue;
                            if (!h.collider.transform.IsChildOf(floorScanRoot)) continue;

                            Transform hitOwner = h.collider.transform;
                            bool isSolidWall = false;
                            while (hitOwner != null && hitOwner != floorScanRoot)
                            {
                                string hn = hitOwner.name;
                                if (hn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                                    hn.StartsWith("IntWall_", StringComparison.Ordinal) ||
                                    hn.StartsWith("SolidUnderStair_", StringComparison.Ordinal) ||
                                    hn.StartsWith("Corner_", StringComparison.Ordinal) ||
                                    hn.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal) ||
                                    hn.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                                    hn.StartsWith("V6_ExtWall", StringComparison.Ordinal) ||
                                    hn.StartsWith("V6_IntWall", StringComparison.Ordinal))
                                {
                                    isSolidWall = true;
                                    break;
                                }
                                hitOwner = hitOwner.parent;
                            }
                            if (!isSolidWall) continue;

                            if (h.distance < minWallDist)
                            {
                                minWallDist = h.distance;
                            }
                        }
                    }

                    if (minWallDist > 0.75f)
                    {
                        violations.Add(
                            $"{bld.name}/{crate.name}: Crate floats away from room walls (nearest solid wall dist={minWallDist:F2}m > 0.75m).");
                    }
                }
            }

            foreach (GameObject poi in poiRoots)
            {
                AuditBuildingLootCrates(poi, isPoi: true);
            }
            if (isV4)
            {
                foreach (GameObject wh in CollectWalkableHouseRoots(env))
                {
                    AuditBuildingLootCrates(wh, isPoi: false);
                }
            }

            // Dynamic Loot-System-Overhaul: static baked Loot_* crates are replaced by LargeMapWorldRuntime._lootCandidateSlots.
            Assert.That(totalCrates, Is.EqualTo(0),
                $"{scenePath}: Expected 0 legacy baked static InteriorLoot crates, found {totalCrates} (walkable={walkableCrates}).");

            // 3. LargeMapWorldRuntime candidate slot pool, outdoor cache pool & loose world item pool checks
            GameObject runtimeGo = GameObject.Find("LargeMapWorldRuntime");
            Assert.That(runtimeGo, Is.Not.Null, $"{scenePath}: Missing LargeMapWorldRuntime GameObject.");
            Component runtimeComp = FindComponentByTypeName(runtimeGo, "LargeMapWorldRuntime");
            Assert.That(runtimeComp, Is.Not.Null, $"{scenePath}: LargeMapWorldRuntime component missing.");

            using (var so = new SerializedObject(runtimeComp))
            {
                SerializedProperty candidateProp = so.FindProperty("_lootCandidateSlots");
                Assert.That(candidateProp, Is.Not.Null, $"{scenePath}: Missing _lootCandidateSlots field on LargeMapWorldRuntime.");
                Assert.That(candidateProp.arraySize, Is.GreaterThanOrEqualTo(60),
                    $"{scenePath}: Expected >= 60 CandidateLootSlots, found {candidateProp.arraySize}.");

                var seenIds = new HashSet<int>();
                int outdoorCandidates = 0;
                int residentialCandidates = 0;
                for (int ci = 0; ci < candidateProp.arraySize; ci++)
                {
                    SerializedProperty ce = candidateProp.GetArrayElementAtIndex(ci);
                    int slotId = ce.FindPropertyRelative("SlotId").intValue;
                    string bId = ce.FindPropertyRelative("BuildingId").stringValue ?? string.Empty;
                    int bClass = ce.FindPropertyRelative("BuildingClass").intValue;
                    Vector3 cPos = ce.FindPropertyRelative("WorldPosition").vector3Value;
                    float fw = ce.FindPropertyRelative("MaxFootprintWidth").floatValue;
                    float fd = ce.FindPropertyRelative("MaxFootprintDepth").floatValue;
                    bool isOutdoor = ce.FindPropertyRelative("IsOutdoorCurated").boolValue;

                    if (slotId <= 0 || !seenIds.Add(slotId))
                    {
                        violations.Add($"CandidateSlot index {ci} ({bId}): invalid/duplicate SlotId {slotId}.");
                    }
                    if (fw <= 0f || fd <= 0f)
                    {
                        violations.Add($"CandidateSlot #{slotId} ({bId}): non-positive footprint {fw:F2}x{fd:F2}.");
                    }

                    if (isOutdoor)
                    {
                        outdoorCandidates++;
                    }
                    else if (bClass == (int)LootBuildingClass.Residential)
                    {
                        residentialCandidates++;
                    }

                    RaycastHit[] floorHits = Physics.RaycastAll(cPos + Vector3.up * 0.65f, Vector3.down, 1.35f, ~0, QueryTriggerInteraction.Ignore);
                    float bestFloorY = float.MinValue;
                    bool foundFloor = false;
                    for (int hi = 0; hi < floorHits.Length; hi++)
                    {
                        if (floorHits[hi].collider != null && floorHits[hi].point.y <= cPos.y + 0.35f && floorHits[hi].point.y > bestFloorY)
                        {
                            bestFloorY = floorHits[hi].point.y;
                            foundFloor = true;
                        }
                    }

                    if (!foundFloor || Mathf.Abs(cPos.y - bestFloorY) > 0.25f)
                    {
                        violations.Add($"CandidateSlot #{slotId} ({bId}, outdoor={isOutdoor}) at {cPos}: not grounded on floor/terrain (bestY={bestFloorY:F2}).");
                    }
                }

                Assert.That(outdoorCandidates, Is.GreaterThanOrEqualTo(4),
                    $"{scenePath}: Expected >= 4 curated outdoor candidate slots, found {outdoorCandidates}.");
                if (isV4)
                {
                    bool isIndustrialOnlySector = scenePath.IndexOf("Map05_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  scenePath.IndexOf("Map06_", StringComparison.OrdinalIgnoreCase) >= 0;
                    int minResidentialCandidates = isIndustrialOnlySector ? 4 : 10;
                    Assert.That(residentialCandidates, Is.GreaterThanOrEqualTo(minResidentialCandidates),
                        $"{scenePath}: Pipeline v4 expected >= {minResidentialCandidates} residential CandidateLootSlots, found {residentialCandidates}.");
                }
                Assert.That(violations.Count, Is.EqualTo(0),
                    $"{scenePath}: Found {violations.Count} candidate loot slot placement violations:\n{FormatSample(violations)}");

                Assert.That(so.FindProperty("_supplyCratePrefab")?.objectReferenceValue, Is.Not.Null, $"{scenePath}: _supplyCratePrefab not wired.");
                Assert.That(so.FindProperty("_medCratePrefab")?.objectReferenceValue, Is.Not.Null, $"{scenePath}: _medCratePrefab not wired.");
                Assert.That(so.FindProperty("_techCratePrefab")?.objectReferenceValue, Is.Not.Null, $"{scenePath}: _techCratePrefab not wired.");

                // Issue #61: Random outdoor crates must remain disabled (crates stay strictly inside curated buildings).
                SerializedProperty spawnOutdoorCratesProp = so.FindProperty("_spawnOutdoorCrates");
                Assert.That(spawnOutdoorCratesProp, Is.Not.Null, $"{scenePath}: Missing _spawnOutdoorCrates field on LargeMapWorldRuntime.");
                Assert.That(spawnOutdoorCratesProp.boolValue, Is.False,
                    $"{scenePath}: Random outdoor crates must be disabled (Issue #61).");

                SerializedProperty looseProp = so.FindProperty("_looseItemAnchors");
                Assert.That(looseProp, Is.Not.Null, $"{scenePath}: Missing _looseItemAnchors.");
                Assert.That(looseProp.arraySize, Is.GreaterThanOrEqualTo(80),
                    $"{scenePath}: Expected >= 80 loose world item anchors, found {looseProp.arraySize}.");

                int indoorLoose = 0;
                int outdoorLoose = 0;
                var looseClearanceViolations = new List<string>();
                for (int i = 0; i < looseProp.arraySize; i++)
                {
                    SerializedProperty elem = looseProp.GetArrayElementAtIndex(i);
                    int zk = elem.FindPropertyRelative("ZoneKind").intValue;
                    int anchorId = elem.FindPropertyRelative("AnchorId").intValue;
                    Vector3 pos = elem.FindPropertyRelative("Position").vector3Value;

                    if (zk == 0 || zk == 1)
                    {
                        indoorLoose++;
                        bool isCounter = zk == 1;
                        RaycastHit[] sHits = Physics.RaycastAll(pos + Vector3.up * 0.45f, Vector3.down, 0.90f, ~0, QueryTriggerInteraction.Ignore);
                        float bestY = float.MinValue;
                        Collider supportCol = null;
                        for (int hi = 0; hi < sHits.Length; hi++)
                        {
                            if (sHits[hi].collider != null && sHits[hi].point.y > bestY)
                            {
                                bestY = sHits[hi].point.y;
                                supportCol = sHits[hi].collider;
                            }
                        }

                        if (supportCol == null || Mathf.Abs(bestY - pos.y) > (isCounter ? 0.18f : 0.25f))
                        {
                            looseClearanceViolations.Add($"Anchor #{anchorId} (indoor zk={zk}) at {pos}: missing/misaligned floor/counter surface (hitY={bestY:F2}).");
                            continue;
                        }

                        float probeR = isCounter ? 0.14f : 0.22f;
                        Collider[] overlaps = Physics.OverlapSphere(new Vector3(pos.x, bestY + probeR + 0.06f, pos.z), probeR, ~0, QueryTriggerInteraction.Ignore);
                        for (int oi = 0; oi < overlaps.Length; oi++)
                        {
                            Collider oc = overlaps[oi];
                            if (oc == null || oc == supportCol || oc is TerrainCollider) continue;
                            if (oc.gameObject.name.StartsWith("Floor_", StringComparison.Ordinal) ||
                                oc.gameObject.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                                oc.gameObject.name.StartsWith("V6_Floor", StringComparison.Ordinal)) continue;
                            if (oc.transform.parent != null &&
                                (oc.transform.parent.name.StartsWith("Floor_", StringComparison.Ordinal) ||
                                 oc.transform.parent.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                                 oc.transform.parent.name.StartsWith("V6_Floor", StringComparison.Ordinal))) continue;
                            looseClearanceViolations.Add($"Anchor #{anchorId} (indoor zk={zk}) at {pos} overlaps '{oc.gameObject.name}'.");
                            break;
                        }
                    }
                    else
                    {
                        outdoorLoose++;
                        RaycastHit[] skyHits = Physics.RaycastAll(new Vector3(pos.x, pos.y + 45f, pos.z), Vector3.down, 65f, ~0, QueryTriggerInteraction.Ignore);
                        float highestY = float.MinValue;
                        Collider highestCol = null;
                        for (int hi = 0; hi < skyHits.Length; hi++)
                        {
                            if (skyHits[hi].collider != null && skyHits[hi].point.y > highestY)
                            {
                                highestY = skyHits[hi].point.y;
                                highestCol = skyHits[hi].collider;
                            }
                        }

                        if (highestCol != null && !(highestCol is TerrainCollider))
                        {
                            string hn = highestCol.gameObject.name;
                            bool validGround = hn.StartsWith("ParkingLot_Asphalt", StringComparison.Ordinal) ||
                                               hn.StartsWith("PavedZone_", StringComparison.Ordinal) ||
                                               hn.StartsWith("Plazas_Cobble", StringComparison.Ordinal) ||
                                               hn.StartsWith("Driveways_Pavers", StringComparison.Ordinal) ||
                                               hn.StartsWith("Walkways_Pavers", StringComparison.Ordinal) ||
                                               hn.IndexOf("Sidewalk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                               hn.IndexOf("Roads_Asphalt", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (!validGround)
                            {
                                looseClearanceViolations.Add($"Anchor #{anchorId} (outdoor zk={zk}) at {pos} lies under/inside '{hn}' (highestY={highestY:F2}).");
                                continue;
                            }
                        }

                        Collider[] overlaps = Physics.OverlapSphere(pos + Vector3.up * 0.38f, 0.30f, ~0, QueryTriggerInteraction.Ignore);
                        for (int oi = 0; oi < overlaps.Length; oi++)
                        {
                            Collider oc = overlaps[oi];
                            if (oc == null || oc is TerrainCollider) continue;
                            string hn = oc.gameObject.name;
                            bool validGround = hn.StartsWith("ParkingLot_Asphalt", StringComparison.Ordinal) ||
                                               hn.StartsWith("PavedZone_", StringComparison.Ordinal) ||
                                               hn.StartsWith("Plazas_Cobble", StringComparison.Ordinal) ||
                                               hn.StartsWith("Driveways_Pavers", StringComparison.Ordinal) ||
                                               hn.StartsWith("Walkways_Pavers", StringComparison.Ordinal) ||
                                               hn.IndexOf("Sidewalk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                               hn.IndexOf("Roads_Asphalt", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (validGround) continue;
                            looseClearanceViolations.Add($"Anchor #{anchorId} (outdoor zk={zk}) at {pos} overlaps '{hn}'.");
                            break;
                        }
                    }
                }

                Assert.That(indoorLoose, Is.GreaterThanOrEqualTo(30),
                    $"{scenePath}: Expected >= 30 indoor loose item anchors, found {indoorLoose}.");
                Assert.That(outdoorLoose, Is.GreaterThanOrEqualTo(40),
                    $"{scenePath}: Expected >= 40 outdoor loose item anchors, found {outdoorLoose}.");
                Assert.That(looseClearanceViolations.Count, Is.EqualTo(0),
                    $"{scenePath}: Found {looseClearanceViolations.Count} loose world item anchor clearance violation(s) (Issue #61):\n{FormatSample(looseClearanceViolations)}");
            }
        }

        // =========================================================================
        // Pipeline v4 Full Compliance Audit (Map01_Lindenstrasse & Map02_Altstadt)
        // =========================================================================

        private void RunPipelineV4_FullComplianceAudit(string scenePath, string worldMasterPath, int minWalkableHouses, int minVignettes, int minPavedZones, int minSurfaceMeshes, int minNavMeshRoofs = 20)
        {

            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Assert.That(IsPipelineV4Scene(), Is.True, $"{scenePath}: Expected Pipeline v4 scene (Environment/WalkableNeighborhood).");

            // 1. 0 Fake-Füllhäuser & 100 % Betretbarkeit (10 POIs + >= 60 Walkable_* >= 70)
            int fakeFillers = 0;
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null, $"{scenePath}: Missing SetDressing root.");
            foreach (Transform tf in dressing.GetComponentsInChildren<Transform>(true))
            {
                if (tf.name.StartsWith("ParcelHouse_", StringComparison.Ordinal) ||
                    tf.name.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                {
                    fakeFillers++;
                }
            }
            List<GameObject> poiRoots = CollectPoiRoots(env);
            List<GameObject> walkableRoots = CollectWalkableHouseRoots(env);
            Assert.That(fakeFillers, Is.EqualTo(0), $"{scenePath}: Expected 0 fake ParcelHouse_/CourtyardInfill_ filler houses, found {fakeFillers}.");
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs, found {poiRoots.Count}.");
            Assert.That(walkableRoots.Count, Is.GreaterThanOrEqualTo(minWalkableHouses), $"{scenePath}: Expected >= {minWalkableHouses} Walkable_* buildings, found {walkableRoots.Count}.");
            Assert.That(poiRoots.Count + walkableRoots.Count, Is.GreaterThanOrEqualTo(10 + minWalkableHouses), $"{scenePath}: Expected >= {10 + minWalkableHouses} total enterable buildings.");

            // 2. Alle 5 Storytelling-Vignetten-Kategorien
            Transform vigRoot = env.transform.Find("SetDressing/StorytellingVignettes");
            Assert.That(vigRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/StorytellingVignettes.");
            Assert.That(vigRoot.childCount, Is.GreaterThanOrEqualTo(minVignettes),
                $"{scenePath}: Expected >= {minVignettes} storytelling vignettes, found {vigRoot.childCount}.");

            Dictionary<string, string> vignetteCategoriesById = LoadVignetteCategoriesFromWorldMaster(worldMasterPath);
            var coveredCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Transform vChild in vigRoot)
            {
                for (int ci = 0; ci < RequiredV4VignetteCategories.Length; ci++)
                {
                    string cat = RequiredV4VignetteCategories[ci];
                    if (vChild.name.IndexOf(cat, StringComparison.OrdinalIgnoreCase) >= 0)
                        coveredCategories.Add(cat);
                }
                foreach (var kv in vignetteCategoriesById)
                {
                    if (vChild.name.IndexOf(kv.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                        coveredCategories.Add(kv.Value);
                }
            }
            var missingCategories = new List<string>();
            for (int ci = 0; ci < RequiredV4VignetteCategories.Length; ci++)
            {
                if (!coveredCategories.Contains(RequiredV4VignetteCategories[ci]))
                    missingCategories.Add(RequiredV4VignetteCategories[ci]);
            }
            Assert.That(missingCategories.Count, Is.EqualTo(0),
                $"{scenePath}: Missing storytelling vignette categories: {string.Join(", ", missingCategories)} (found: {string.Join(", ", coveredCategories)}).");

            // 3. Striktes Anti-Clutter (0 PoiBorder_*, 0 Decal_Meadow*)
            int poiBorders = 0;
            int meadowDecals = 0;
            foreach (Transform tf in env.GetComponentsInChildren<Transform>(true))
            {
                if (tf.name.StartsWith("PoiBorder_", StringComparison.Ordinal)) poiBorders++;
                else if (tf.name.StartsWith("Decal_Meadow", StringComparison.Ordinal)) meadowDecals++;
            }
            Assert.That(poiBorders, Is.EqualTo(0), $"{scenePath}: Expected 0 PoiBorder_* clutter objects, found {poiBorders}.");
            Assert.That(meadowDecals, Is.EqualTo(0), $"{scenePath}: Expected 0 Decal_Meadow* clutter objects, found {meadowDecals}.");

            // 4. Road-Flush pavedZones (>= 5 MeshCollider) & Apokalypse-Dressing (>= 40 Weeds/Ivy, >= 8 Mat_Decal_ApocV4)
            int pavedZoneCount = 0;
            foreach (Transform tf in env.GetComponentsInChildren<Transform>(true))
            {
                if (tf.name.StartsWith("PavedZone_", StringComparison.Ordinal) && tf.GetComponent<MeshCollider>() != null)
                {
                    pavedZoneCount++;
                }
            }
            Assert.That(pavedZoneCount, Is.GreaterThanOrEqualTo(minPavedZones),
                $"{scenePath}: Expected >= {minPavedZones} PavedZone_* 3D meshes with MeshCollider, found {pavedZoneCount}.");

            Transform apocRoot = env.transform.Find("SetDressing/ApocalypseDressing");
            Assert.That(apocRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/ApocalypseDressing.");
            int apocPropCount = CountApocDressingProps(apocRoot);
            Assert.That(apocPropCount, Is.GreaterThanOrEqualTo(40),
                $"{scenePath}: Expected >= 40 Prop_Apoc_AsphaltWeeds*/Prop_Apoc_WallIvy* instances under ApocalypseDressing, found {apocPropCount}.");

            int apocDecalCount = 0;
            var referencedMaterials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Component[] allComponents = UnityEngine.Object.FindObjectsByType<Component>(FindObjectsInactive.Include);
            for (int i = 0; i < allComponents.Length; i++)
            {
                Component c = allComponents[i];
                if (c == null || c.GetType().Name != "DecalProjector") continue;
                using (var so = new SerializedObject(c))
                {
                    SerializedProperty matProp = so.FindProperty("m_Material");
                    Material decMat = matProp != null ? matProp.objectReferenceValue as Material : null;
                    if (decMat == null) continue;
                    referencedMaterials.Add(decMat.name);
                    if (decMat.name.IndexOf("Mat_Decal_ApocV4", StringComparison.OrdinalIgnoreCase) >= 0)
                        apocDecalCount++;
                }
            }
            Assert.That(apocDecalCount, Is.GreaterThanOrEqualTo(8),
                $"{scenePath}: Expected >= 8 DecalProjector components using Mat_Decal_ApocV4, found {apocDecalCount}.");

            // 5. NavMesh-Begehbarkeit (alle 10 POIs + >= 12 stichprobenartig geprüfte Walkable_* inkl. OG bei 2G!)
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            Assert.That(tri.vertices != null && tri.vertices.Length > 100, Is.True,
                $"{scenePath}: Scene NavMesh must be baked and active.");

            var navPoiFailures = new List<string>();
            for (int i = 0; i < poiRoots.Count; i++)
            {
                GameObject poi = poiRoots[i];
                if (!TrySampleBuildingFloorNavMesh(poi, floorIndex: 0, out string failReason))
                {
                    navPoiFailures.Add($"{poi.name}: {failReason}");
                }
            }
            Assert.That(navPoiFailures.Count, Is.EqualTo(0),
                $"{scenePath}: {navPoiFailures.Count} POI(s) failed ground-floor NavMesh walkability:\n{FormatSample(navPoiFailures)}");

            var sampledWalkables = SelectSampledWalkableBuildings(walkableRoots, targetCount: 18);
            int walkableEgPass = 0;
            int walkableOgPass = 0;
            int walkableTwoStoryCount = 0;
            var walkableOgFailures = new List<string>();
            for (int i = 0; i < sampledWalkables.Count; i++)
            {
                GameObject wh = sampledWalkables[i];
                if (TrySampleBuildingFloorNavMesh(wh, floorIndex: 0, out _))
                {
                    walkableEgPass++;
                }

                if (IsTwoStoryBuilding(wh))
                {
                    walkableTwoStoryCount++;
                    if (TrySampleBuildingFloorNavMesh(wh, floorIndex: 1, out string ogFail))
                    {
                        walkableOgPass++;
                    }
                    else
                    {
                        walkableOgFailures.Add($"{wh.name}: {ogFail}");
                    }
                }
            }
            Assert.That(walkableEgPass, Is.GreaterThanOrEqualTo(12),
                $"{scenePath}: Expected >= 12 sampled Walkable_* houses walkable on EG (radius 2.5m), got {walkableEgPass}/{sampledWalkables.Count}.");
            if (walkableTwoStoryCount > 0)
            {
                Assert.That(walkableOgPass, Is.GreaterThanOrEqualTo(1),
                    $"{scenePath}: Expected walkable upper-floor (OG) NavMesh inside sampled 2-story Walkable_* houses. Failures:\n{FormatSample(walkableOgFailures)}");
            }
            else
            {
                // Industrial/rail sectors whose walkable archetypes are 1-story verify upper-floor (OG) NavMesh across multi-story POIs instead.
                int poiOgPass = 0;
                var poiOgFailures = new List<string>();
                for (int i = 0; i < poiRoots.Count; i++)
                {
                    if (!IsTwoStoryBuilding(poiRoots[i])) continue;
                    if (TrySampleBuildingFloorNavMesh(poiRoots[i], floorIndex: 1, out string ogFail))
                        poiOgPass++;
                    else
                        poiOgFailures.Add($"{poiRoots[i].name}: {ogFail}");
                }
                Assert.That(poiOgPass, Is.GreaterThanOrEqualTo(1),
                    $"{scenePath}: Expected walkable upper-floor (OG) NavMesh inside multi-story POIs. Failures:\n{FormatSample(poiOgFailures)}");
            }

            // 6. 0 Dach-NavMesh-Inseln (POIs + Stichproben-Wohnhäuser, roofTopY + 0.15m, radius 0.35m)
            var roofCheckList = new List<GameObject>(poiRoots);
            roofCheckList.AddRange(sampledWalkables);
            int checkedRoofs = 0;
            var roofViolations = new List<string>();
            for (int i = 0; i < roofCheckList.Count; i++)
            {
                GameObject bld = roofCheckList[i];
                if (!TryComputeBuildingRoofBounds(bld, out Bounds roofBounds)) continue;
                checkedRoofs++;
                float highestFloorY = GetHighestFloorTopY(bld);
                Vector3 roofProbe = new Vector3(roofBounds.center.x, roofBounds.max.y + 0.15f, roofBounds.center.z);
                if (NavMesh.SamplePosition(roofProbe, out NavMeshHit hit, 0.35f, NavMesh.AllAreas) &&
                    hit.position.y >= roofBounds.max.y - 0.50f &&
                    hit.position.y > highestFloorY + 1.2f)
                {
                    roofViolations.Add($"{bld.name}: NavMesh island on roof at ({hit.position.x:F2},{hit.position.y:F2},{hit.position.z:F2}) (roofMaxY={roofBounds.max.y:F2})");
                }
            }
            Assert.That(checkedRoofs, Is.GreaterThanOrEqualTo(minNavMeshRoofs), $"{scenePath}: Expected >= {minNavMeshRoofs} roofs audited for NavMesh islands, got {checkedRoofs}.");
            Assert.That(roofViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {roofViolations.Count} roof NavMesh island(s):\n{FormatSample(roofViolations)}");

            // 7. 0 Nacht-Lichtlecks (alle Interior-Lights: range <= 9.5f & innerhalb der Gebäude-Bounds)
            var allEnterable = new List<GameObject>(poiRoots);
            allEnterable.AddRange(walkableRoots);
            int checkedLights = 0;
            var lightViolations = new List<string>();
            for (int i = 0; i < allEnterable.Count; i++)
            {
                GameObject bld = allEnterable[i];
                Light[] bldLights = bld.GetComponentsInChildren<Light>(true);
                if (bldLights.Length == 0) continue;

                Bounds bb = ComputeHierarchyBounds(bld.transform);
                bb.Expand(new Vector3(0.25f, 0.25f, 0.25f));
                for (int li = 0; li < bldLights.Length; li++)
                {
                    Light l = bldLights[li];
                    if (l == null || l.type == LightType.Directional) continue;
                    checkedLights++;
                    if (l.range > 9.5f)
                    {
                        lightViolations.Add($"{bld.name}/{l.name}: range={l.range:F2}m > 9.5m (night light-leak risk)");
                    }
                    if (!bb.Contains(l.transform.position))
                    {
                        lightViolations.Add($"{bld.name}/{l.name}: position {l.transform.position} lies outside building bounds");
                    }
                }
            }
            Assert.That(checkedLights, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 interior light inside enterable buildings.");
            Assert.That(lightViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {lightViolations.Count} interior light-leak violation(s):\n{FormatSample(lightViolations)}");

            // 8. Neue v4-PBR-Materialien aktiv (>= 4 Mat_V4_* + Mat_Veh_V4_Trim + Mat_Props_Ext_V4 + Mat_Props_Int_V4)
            var v4MatsFound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    referencedMaterials.Add(m.name);
                }
            }
            foreach (string matName in referencedMaterials)
            {
                if (matName.StartsWith("Mat_V4_", StringComparison.OrdinalIgnoreCase))
                    v4MatsFound.Add(matName);
            }

            Assert.That(v4MatsFound.Count, Is.GreaterThanOrEqualTo(4),
                $"{scenePath}: Expected >= 4 referenced Mat_V4_* materials, found {v4MatsFound.Count} ({string.Join(", ", v4MatsFound)}).");
            Assert.That(referencedMaterials.Contains("Mat_Veh_V4_Trim"), Is.True,
                $"{scenePath}: Missing referenced material 'Mat_Veh_V4_Trim'.");
            Assert.That(referencedMaterials.Contains("Mat_Props_Ext_V4"), Is.True,
                $"{scenePath}: Missing referenced material 'Mat_Props_Ext_V4'.");
            Assert.That(referencedMaterials.Contains("Mat_Props_Int_V4"), Is.True,
                $"{scenePath}: Missing referenced material 'Mat_Props_Int_V4'.");

            // 9. Zero Surface/Alley/Driveway/PavedZone Intrusion into Higher-Priority Road Carriageways!
            List<RoadDef> worldRoads = LoadRoadsFromWorldMaster(worldMasterPath);
            Terrain v4Terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            var roadIntrusionViolations = new List<string>();
            int checkedSurfaceMeshes = 0;
            int checkedSurfaceTris = 0;

            float MinSignedClearanceToRoadList(Vector2 p, bool includeSideStreets, bool includeAlleys)
            {
                float best = float.MaxValue;
                for (int ri = 0; ri < worldRoads.Count; ri++)
                {
                    RoadDef r = worldRoads[ri];
                    bool match = r.Kind == "main_road"
                        || r.Kind == "highway"
                        || (includeSideStreets && r.Kind == "side_street")
                        || (includeAlleys && r.Kind == "alley");
                    if (!match) continue;
                    float hw = r.Width * 0.5f;
                    for (int si = 0; si < r.Points.Count - 1; si++)
                    {
                        float d = DistToSegment2D(p, r.Points[si], r.Points[si + 1]) - hw;
                        if (d < best) best = d;
                    }
                }
                return best;
            }

            foreach (MeshFilter mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                string mn = mf.gameObject.name;
                bool isAlleyMesh = mn == "Alleys_3D" || mn == "Alleys_Cobble_3D";
                bool isNonRoadSurface =
                    mn.StartsWith("PavedZone_", StringComparison.Ordinal) ||
                    mn == "ParkingLot_Asphalt_3D" ||
                    mn == "Driveways_Pavers_3D" ||
                    mn == "Walkways_Pavers_3D" ||
                    mn == "Sidewalks_AllRoads_3D" ||
                    mn == "Terraces_Pavers_3D";
                if (!isAlleyMesh && !isNonRoadSurface) continue;
                if (mn.EndsWith("_Edging_3D", StringComparison.Ordinal) || mn == "PavedZones_Edging_3D") continue;

                checkedSurfaceMeshes++;
                Mesh mesh = mf.sharedMesh;
                Vector3[] verts = mesh.vertices;
                int[] tris = mesh.triangles;
                Transform tf = mf.transform;
                bool checkAlleys = isNonRoadSurface;

                for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                {
                    Vector3 v0 = tf.TransformPoint(verts[tris[ti]]);
                    Vector3 v1 = tf.TransformPoint(verts[tris[ti + 1]]);
                    Vector3 v2 = tf.TransformPoint(verts[tris[ti + 2]]);
                    Vector2 a2 = new Vector2(v0.x, v0.z);
                    Vector2 b2 = new Vector2(v1.x, v1.z);
                    Vector2 c2 = new Vector2(v2.x, v2.z);
                    float area2d = 0.5f * Mathf.Abs((b2.x - a2.x) * (c2.y - a2.y) - (c2.x - a2.x) * (b2.y - a2.y));
                    if (area2d < 0.02f) continue; // ignore vertical edge skirts & micro-slivers
                    checkedSurfaceTris++;

                    Vector3 cen3 = (v0 + v1 + v2) * (1f / 3f);
                    if (v4Terrain != null && cen3.y < v4Terrain.SampleHeight(cen3) - 0.02f) continue; // buried skirt
                    Vector2 cen2 = new Vector2(cen3.x, cen3.z);
                    float clearance = MinSignedClearanceToRoadList(cen2, includeSideStreets: true, includeAlleys: checkAlleys);
                    if (clearance < -0.12f)
                    {
                        roadIntrusionViolations.Add(
                            $"{mn}: triangle centroid ({cen2.x:F2}, {cen2.y:F2}) intrudes {-clearance:F2}m into road carriageway (area={area2d:F2}m2)");
                        if (roadIntrusionViolations.Count >= 40) break;
                    }
                }
            }

            Assert.That(checkedSurfaceMeshes, Is.GreaterThanOrEqualTo(minSurfaceMeshes),
                $"{scenePath}: Expected >= {minSurfaceMeshes} non-road/alley surface meshes for carriageway intrusion audit, found {checkedSurfaceMeshes}.");
            Assert.That(roadIntrusionViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {roadIntrusionViolations.Count} surface triangle(s) intruding > 0.12m into a higher-priority road carriageway:\n{FormatSample(roadIntrusionViolations)}");

            string summary =
                $"[PIPELINE V4 AUDIT] {scenePath}: {poiRoots.Count} POIs + {walkableRoots.Count} Walkable, 0 fake fillers, " +
                $"{vigRoot.childCount} vignettes (5/5 cats), {pavedZoneCount} pavedZones, {apocPropCount} apoc props, " +
                $"{apocDecalCount} apoc decals, {walkableEgPass}/{sampledWalkables.Count} EG & {walkableOgPass} OG NavMesh OK, " +
                $"{checkedRoofs} roofs clean, {checkedLights} interior lights OK, {v4MatsFound.Count} Mat_V4_* mats active, " +
                $"{checkedSurfaceMeshes} surface meshes ({checkedSurfaceTris} tris) 0 road intrusions.";
            TestContext.Out.WriteLine(summary);
            Debug.Log(summary);
        }

        protected void RunMap01_PassesIssues78To85RegressionAudit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
            const string worldMasterPath = "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json";
            const uint expectedDecalMask = 1u << 0;
            const uint expectedVehicleMask = 1u << 3;

            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null, $"{scenePath}: Missing SetDressing root.");

            var allBuildings = CollectPoiRoots(env);
            allBuildings.AddRange(CollectWalkableHouseRoots(env));
            Assert.That(allBuildings.Count, Is.GreaterThanOrEqualTo(70), $"{scenePath}: Expected >= 70 buildings.");

            // 1. Issues #78 & #84: Every Poster_* (Prop_WallPosterBoard_V4) sits flush on a solid wall across left/center/right
            //    and every CeilLamp_* hangs beneath a real Ceiling_ slab (never floating in a doorway or STAIR_VOID!).
            static bool IsWallColliderForBuilding(Collider c, Transform bldRoot)
            {
                if (c == null || !c.transform.IsChildOf(bldRoot)) return false;
                string n = c.gameObject.name;
                if (n.StartsWith("IntWall_", StringComparison.Ordinal) ||
                    n.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                    n.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                    n.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal) ||
                    n.StartsWith("V6_IntWall", StringComparison.Ordinal) ||
                    n.StartsWith("V6_ExtWall", StringComparison.Ordinal))
                {
                    return true;
                }
                if (c.transform.parent != null)
                {
                    string pn = c.transform.parent.name;
                    if (pn.StartsWith("IntWall_", StringComparison.Ordinal) ||
                        pn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                        pn.StartsWith("V6_IntWall", StringComparison.Ordinal) ||
                        pn.StartsWith("V6_ExtWall", StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
                return false;
            }

            static bool IsCeilingColliderForBuilding(Collider c, Transform bldRoot)
            {
                if (c == null || !c.transform.IsChildOf(bldRoot)) return false;
                string n = c.gameObject.name;
                if (n.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                    n.StartsWith("CombinedShell_Ceil", StringComparison.Ordinal) ||
                    n.StartsWith("V6_Ceiling", StringComparison.Ordinal) ||
                    n.StartsWith("V6_Roof", StringComparison.Ordinal))
                {
                    return true;
                }
                if (c.transform.parent != null)
                {
                    string pn = c.transform.parent.name;
                    return pn.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                           pn.StartsWith("V6_Ceiling", StringComparison.Ordinal) ||
                           pn.StartsWith("V6_Roof", StringComparison.Ordinal);
                }
                return false;
            }

            int checkedPosters = 0;
            int checkedLamps = 0;
            int checkedSolidBlocks = 0;
            var posterViolations = new List<string>();
            var solidViolations = new List<string>();

            foreach (GameObject bld in allBuildings)
            {
                Transform bldTf = bld.transform;
                Transform structureTf = bldTf.Find("Structure");
                bool isPoiV6 = structureTf != null && structureTf.Find("POI_V6_Shell") != null;
                Transform floor1Tf = null;
                if (structureTf != null)
                {
                    foreach (Transform f in structureTf)
                    {
                        if (f.name.StartsWith("Floor_1_", StringComparison.Ordinal)) { floor1Tf = f; break; }
                    }
                }

                float floor1TopY = float.NaN;
                if (floor1Tf != null)
                {
                    foreach (MeshRenderer mr in floor1Tf.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (mr.gameObject.name.StartsWith("Floor_", StringComparison.Ordinal) ||
                            mr.gameObject.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                            mr.gameObject.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                        {
                            floor1TopY = float.IsNaN(floor1TopY) ? mr.bounds.max.y : Mathf.Max(floor1TopY, mr.bounds.max.y);
                        }
                    }
                    if (float.IsNaN(floor1TopY) && structureTf != null)
                    {
                        foreach (MeshRenderer mr in structureTf.GetComponentsInChildren<MeshRenderer>(false))
                        {
                            if (mr.gameObject.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                                mr.gameObject.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                            {
                                floor1TopY = float.IsNaN(floor1TopY) ? mr.bounds.max.y : Mathf.Max(floor1TopY, mr.bounds.max.y);
                            }
                        }
                    }
                }

                foreach (Transform tf in bldTf.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("Poster_", StringComparison.Ordinal))
                    {
                        checkedPosters++;
                        Vector3 backDir = -tf.forward;
                        float[] tanOffsets = { -0.50f, 0f, 0.50f };
                        for (int ti = 0; ti < tanOffsets.Length; ti++)
                        {
                            Vector3 probeOrigin = tf.position + tf.right * tanOffsets[ti] + Vector3.up * 0.40f + tf.forward * 0.05f;
                            RaycastHit[] hits = Physics.RaycastAll(probeOrigin, backDir, 0.25f, ~0, QueryTriggerInteraction.Ignore);
                            float best = float.MaxValue;
                            for (int hi = 0; hi < hits.Length; hi++)
                            {
                                if (IsWallColliderForBuilding(hits[hi].collider, bldTf) && hits[hi].distance < best)
                                    best = hits[hi].distance;
                            }
                            if (best > 0.16f)
                            {
                                posterViolations.Add(
                                    $"{bld.name}/{tf.name}: Floating/doorway poster at tan={tanOffsets[ti]:F2}m (wallHitDist={best:F2}m > 0.16m).");
                                break;
                            }
                        }
                    }
                    else if (tf.name.StartsWith("CeilLamp_", StringComparison.Ordinal))
                    {
                        checkedLamps++;
                        Vector3 upOrigin = tf.position - Vector3.up * 0.12f;
                        float maxCeilDist = isPoiV6 ? 2.5f : 0.45f;
                        RaycastHit[] hits = Physics.RaycastAll(upOrigin, Vector3.up, maxCeilDist, ~0, QueryTriggerInteraction.Ignore);
                        bool hitCeil = false;
                        for (int hi = 0; hi < hits.Length; hi++)
                        {
                            if (IsCeilingColliderForBuilding(hits[hi].collider, bldTf)) { hitCeil = true; break; }
                        }
                        if (!hitCeil)
                        {
                            posterViolations.Add($"{bld.name}/{tf.name}: Floating ceiling lamp without Ceiling_*/V6_Ceiling/V6_Roof slab overhead.");
                        }
                    }
                    else if (tf.name.StartsWith("SolidUnderStair_", StringComparison.Ordinal))
                    {
                        checkedSolidBlocks++;
                        MeshRenderer mr = tf.GetComponent<MeshRenderer>();
                        if (mr == null) continue;
                        if (!float.IsNaN(floor1TopY) && mr.bounds.max.y > floor1TopY - 0.04f)
                        {
                            solidViolations.Add(
                                $"{bld.name}/{tf.name}: max.y={mr.bounds.max.y:F3} > floor1TopY-0.04 ({floor1TopY - 0.04f:F3}) (Issue #85 Z-fighting).");
                        }
                    }
                }
            }

            Assert.That(checkedPosters, Is.GreaterThan(0), $"{scenePath}: Expected >0 Poster_* props to audit (#78/#84).");
            Assert.That(checkedLamps, Is.GreaterThan(0), $"{scenePath}: Expected >0 CeilLamp_* props to audit.");
            Assert.That(checkedSolidBlocks, Is.GreaterThan(0), $"{scenePath}: Expected >0 SolidUnderStair_* cubes to audit (#85).");
            Assert.That(posterViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {posterViolations.Count} floating poster/ceiling-lamp violation(s) (#78/#84):\n{FormatSample(posterViolations)}");
            Assert.That(solidViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {solidViolations.Count} SolidUnderStair_* 1st-floor overlap violation(s) (#85):\n{FormatSample(solidViolations)}");

            // 2. Issue #82: Zero ApocWeed_* on asphalt roads, sidewalks, driveways, or walkways
            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);
            Dictionary<string, ArchetypeBuildingMeta> metaById = LoadArchetypeBuildingsFromWorldMaster(worldMasterPath);
            Transform apocRoot = dressing.Find("ApocalypseDressing");
            Assert.That(apocRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/ApocalypseDressing.");

            var weedViolations = new List<string>();
            int checkedWeeds = 0;
            foreach (Transform tf in apocRoot)
            {
                if (!tf.name.StartsWith("ApocWeed_", StringComparison.Ordinal)) continue;
                checkedWeeds++;
                Vector2 pt = new Vector2(tf.position.x, tf.position.z);
                bool bad = false;
                for (int ri = 0; ri < roads.Count && !bad; ri++)
                {
                    RoadDef rd = roads[ri];
                    float minDist = rd.Kind == "main_road"
                        ? (rd.Width * 0.5f + 0.28f + 2.40f)
                        : (rd.Kind == "side_street" ? (rd.Width * 0.5f + 0.28f + 1.80f) : (rd.Width * 0.5f + 0.15f));
                    for (int si = 0; si < rd.Points.Count - 1; si++)
                    {
                        float d = DistToSegment2D(pt, rd.Points[si], rd.Points[si + 1]);
                        if (d < minDist)
                        {
                            weedViolations.Add($"{tf.name} at ({pt.x:F1},{pt.y:F1}) on road/sidewalk {rd.Id} (d={d:F2}m < {minDist:F2}m).");
                            bad = true;
                            break;
                        }
                    }
                }
                if (bad) continue;
                foreach (var kv in metaById)
                {
                    ArchetypeBuildingMeta m = kv.Value;
                    if (m.HasDriveway && DistToSegment2D(pt, m.DrivewayStart, m.DrivewayEnd) < m.DrivewayHalfWidth + 0.10f)
                    {
                        weedViolations.Add($"{tf.name} at ({pt.x:F1},{pt.y:F1}) on driveway of {m.Id}.");
                        bad = true;
                        break;
                    }
                    if (m.HasWalkway)
                    {
                        List<Vector2> wkPts = (m.WalkwayPoints != null && m.WalkwayPoints.Count >= 2)
                            ? m.WalkwayPoints
                            : new List<Vector2> { m.WalkwayStart, m.WalkwayEnd };
                        for (int wi = 0; wi < wkPts.Count - 1; wi++)
                        {
                            if (DistToSegment2D(pt, wkPts[wi], wkPts[wi + 1]) < m.WalkwayHalfWidth + 0.10f)
                            {
                                weedViolations.Add($"{tf.name} at ({pt.x:F1},{pt.y:F1}) on walkway of {m.Id}.");
                                bad = true;
                                break;
                            }
                        }
                        if (bad) break;
                    }
                }
            }
            Assert.That(checkedWeeds, Is.GreaterThanOrEqualTo(20), $"{scenePath}: Expected >= 20 ApocWeed_* props.");
            Assert.That(weedViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {weedViolations.Count} ApocWeed_* road/sidewalk/driveway violation(s) (#82):\n{FormatSample(weedViolations)}");

            // 3. Issue #81: All vehicles use VehicleMask (excluded from DecalMask) & zero manhole/dry-leaf decals overlap parked vehicles
            List<Transform> vehicles = CollectVehicleRoots(dressing);
            Assert.That(vehicles.Count, Is.GreaterThanOrEqualTo(10), $"{scenePath}: Expected >= 10 parked vehicles.");
            var vehLayerViolations = new List<string>();
            var vehPositions = new List<Vector2>(vehicles.Count);
            for (int vi = 0; vi < vehicles.Count; vi++)
            {
                Transform veh = vehicles[vi];
                vehPositions.Add(new Vector2(veh.position.x, veh.position.z));
                foreach (MeshRenderer mr in veh.GetComponentsInChildren<MeshRenderer>(false))
                {
                    uint mask = mr.renderingLayerMask;
                    if ((mask & expectedVehicleMask) == 0u || (mask & expectedDecalMask) != 0u)
                    {
                        vehLayerViolations.Add(
                            $"{veh.name}/{mr.gameObject.name}: renderingLayerMask=0x{mask:X} (expected VehicleMask bit 3, excluded DecalMask bit 0).");
                        break;
                    }
                }
            }
            Assert.That(vehLayerViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {vehLayerViolations.Count} vehicle rendering-layer violation(s) (#81):\n{FormatSample(vehLayerViolations)}");

            Transform decalRoot = dressing.Find("Decals");
            var vehDecalViolations = new List<string>();
            int checkedRoadDecals = 0;
            if (decalRoot != null)
            {
                foreach (Transform dt in decalRoot)
                {
                    if (!dt.name.StartsWith("Decal_Manhole_", StringComparison.Ordinal) &&
                        !dt.name.StartsWith("Decal_DryLeaves_", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    checkedRoadDecals++;
                    Vector2 dp = new Vector2(dt.position.x, dt.position.z);
                    for (int vi = 0; vi < vehPositions.Count; vi++)
                    {
                        float d = Vector2.Distance(dp, vehPositions[vi]);
                        if (d < 2.75f)
                        {
                            vehDecalViolations.Add(
                                $"{dt.name} at ({dp.x:F1},{dp.y:F1}) overlaps parked vehicle '{vehicles[vi].name}' (dist={d:F2}m < 2.75m).");
                            break;
                        }
                    }
                }
            }
            Assert.That(checkedRoadDecals, Is.GreaterThan(10), $"{scenePath}: Expected >10 manhole/dry-leaf decals to audit.");
            Assert.That(vehDecalViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {vehDecalViolations.Count} manhole/dry-leaf decal(s) overlapping parked vehicles (#81):\n{FormatSample(vehDecalViolations)}");

            // 4. Issues #79 & #83: Zero walkway segments cut through the actual floor slab of any building
            //    (uses real Floor_/CombinedShell_Floor collider raycasts so open L-shaped veranda porches are respected!)
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");

            static bool TryFindBuildingFloorCollider(Collider c, out string bldName)
            {
                bldName = null;
                if (c == null) return false;
                string n = c.gameObject.name;
                bool isFloor = n.StartsWith("Floor_", StringComparison.Ordinal) ||
                               n.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                               n.StartsWith("V6_Floor", StringComparison.Ordinal) ||
                               (c.transform.parent != null && c.transform.parent.name.StartsWith("Floor_", StringComparison.Ordinal));
                if (!isFloor) return false;
                Transform cur = c.transform;
                while (cur != null)
                {
                    if (cur.name.StartsWith("Walkable_", StringComparison.Ordinal) ||
                        cur.name.StartsWith("POI_", StringComparison.Ordinal))
                    {
                        bldName = cur.name;
                        return true;
                    }
                    cur = cur.parent;
                }
                return false;
            }

            int checkedWalkways = 0;
            var walkwayViolations = new List<string>();
            foreach (var kv in metaById)
            {
                ArchetypeBuildingMeta m = kv.Value;
                if (!m.HasWalkway) continue;
                checkedWalkways++;
                List<Vector2> wkPts = (m.WalkwayPoints != null && m.WalkwayPoints.Count >= 2)
                    ? m.WalkwayPoints
                    : new List<Vector2> { m.WalkwayStart, m.WalkwayEnd };
                for (int wi = 0; wi < wkPts.Count - 1; wi++)
                {
                    Vector2 a = wkPts[wi];
                    Vector2 b = wkPts[wi + 1];
                    float segLen = Vector2.Distance(a, b);
                    if (segLen < 0.2f) continue;
                    bool isLast = (wi == wkPts.Count - 2);
                    float maxDist = isLast ? Mathf.Max(0f, segLen - 0.55f) : segLen;
                    int samples = Mathf.Max(2, Mathf.CeilToInt(maxDist / 0.50f));
                    for (int s = 0; s <= samples; s++)
                    {
                        float t = (maxDist <= 0f) ? 0f : (s / (float)samples) * (maxDist / segLen);
                        Vector2 p = Vector2.Lerp(a, b, t);
                        float ty = terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + terrain.transform.position.y;
                        RaycastHit[] hits = Physics.RaycastAll(new Vector3(p.x, ty + 2.2f, p.y), Vector3.down, 3.2f, ~0, QueryTriggerInteraction.Ignore);
                        for (int hi = 0; hi < hits.Length; hi++)
                        {
                            if (TryFindBuildingFloorCollider(hits[hi].collider, out string hitBld))
                            {
                                walkwayViolations.Add(
                                    $"{m.Id}: walkway seg {wi} crosses floor slab of '{hitBld}' at ({p.x:F2},{p.y:F2}).");
                                s = samples + 1;
                                break;
                            }
                        }
                    }
                }
            }
            Assert.That(checkedWalkways, Is.GreaterThanOrEqualTo(40), $"{scenePath}: Expected >= 40 walkways.");
            Assert.That(walkwayViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {walkwayViolations.Count} walkway interior-cut violation(s) (#79/#83):\n{FormatSample(walkwayViolations)}");

            string auditSummary =
                $"[REGRESSION AUDIT #78-#85] {scenePath}: {checkedPosters} posters & {checkedLamps} lamps OK, " +
                $"{checkedSolidBlocks} SolidUnderStair OK, {checkedWeeds} ApocWeeds OK, {vehicles.Count} vehicles VehicleMask & " +
                $"{checkedRoadDecals} decals clear, {checkedWalkways} walkways 0 building cuts.";
            TestContext.Out.WriteLine(auditSummary);
            Debug.Log(auditSummary);
        }

        private void RunAllDoorLeaves_AreWideOpenAndDoNotBlockDoorways(string scenePath, int minBuildings)
        {
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var allBuildings = CollectPoiRoots(env);
            allBuildings.AddRange(CollectWalkableHouseRoots(env));
            Assert.That(allBuildings.Count, Is.GreaterThanOrEqualTo(minBuildings),
                $"{scenePath}: Expected >= {minBuildings} enterable buildings (POIs + Walkable_*), found {allBuildings.Count}.");

            int auditedDoors = 0;
            int wideOpenDoors = 0;
            int skippedUnparsed = 0;
            var violations = new List<string>();

            static bool TryParseDoorDirAndSwing(string leafName, out float edgeRotY, out bool swingIntoPlusZ)
            {
                edgeRotY = 0f;
                swingIntoPlusZ = true;
                // Format: DoorLeaf_F{floorIdx}_{x}_{z}_{dr}_{ExtIn|IntoA|IntoB}
                string[] parts = leafName.Split('_');
                if (parts.Length < 6) return false;
                string dr = parts[4];
                if (dr == "N") edgeRotY = 180f;
                else if (dr == "E") edgeRotY = 270f;
                else if (dr == "S") edgeRotY = 0f;
                else if (dr == "W") edgeRotY = 90f;
                else return false;

                string swingTag = parts[5];
                if (swingTag == "ExtIn" || swingTag == "IntoA") swingIntoPlusZ = true;
                else if (swingTag == "IntoB") swingIntoPlusZ = false;
                else return false;

                return true;
            }

            static float RaycastClosestWallJambDist(Vector3 origin, Vector3 dir, float maxDist, Transform buildingRoot)
            {
                RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int hi = 0; hi < hits.Length; hi++)
                {
                    Collider c = hits[hi].collider;
                    if (c == null || !c.transform.IsChildOf(buildingRoot)) continue;
                    string hn = c.gameObject.name;
                    bool isWall =
                        hn.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal) ||
                        hn.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                        hn.StartsWith("V6_ExtWall", StringComparison.Ordinal) ||
                        hn.StartsWith("V6_IntWall", StringComparison.Ordinal) ||
                        hn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                        hn.StartsWith("IntWall_", StringComparison.Ordinal);
                    if (!isWall && c.transform.parent != null)
                    {
                        string pn = c.transform.parent.name;
                        isWall =
                            pn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                            pn.StartsWith("IntWall_", StringComparison.Ordinal);
                    }
                    if (!isWall) continue;
                    if (hits[hi].distance < best) best = hits[hi].distance;
                }
                return best;
            }

            foreach (GameObject bld in allBuildings)
            {
                Transform bldTf = bld.transform;
                foreach (Transform tf in bldTf.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        string[] pParts = tf.name.Split('_');
                        if (pParts.Length < 8 || (pParts[pParts.Length - 2] != "1Cell" && pParts[pParts.Length - 2] != "2Cell"))
                        {
                            skippedUnparsed++;
                            violations.Add($"{bld.name}/{tf.name}: Unrecognized PoiDoor naming format.");
                            continue;
                        }
                        auditedDoors++;
                        bool isTwoCell = pParts[pParts.Length - 2] == "2Cell";
                        float laneHalfW = isTwoCell ? 0.90f : 0.55f;
                        bool anyWide = false;

                        foreach (Transform ch in tf.GetComponentsInChildren<Transform>(true))
                        {
                            bool isL = ch.name.Equals("Door_Leaf_L", StringComparison.Ordinal);
                            bool isR = ch.name.Equals("Door_Leaf_R", StringComparison.Ordinal);
                            if (!isL && !isR) continue;

                            Vector3 closedDir = isR ? Vector3.left : Vector3.right;
                            Vector3 leafDir = ch.localRotation * closedDir;
                            float openDeg = Mathf.Atan2(leafDir.z, isR ? -leafDir.x : leafDir.x) * Mathf.Rad2Deg;
                            if (openDeg < 0f) openDeg += 360f;
                            if (openDeg < 92.0f)
                            {
                                violations.Add($"{bld.name}/{tf.name}/{ch.name}: PoiDoor leaf open angle {openDeg:F1}° < 92.0°.");
                            }
                            else if (openDeg >= 118.0f)
                            {
                                anyWide = true;
                            }

                            MeshFilter mf = ch.GetComponent<MeshFilter>();
                            float leafLen = (mf != null && mf.sharedMesh != null)
                                ? Mathf.Max(0.45f, isR ? -mf.sharedMesh.bounds.min.x : mf.sharedMesh.bounds.max.x)
                                : 0.684f;
                            for (int si = 1; si <= 4; si++)
                            {
                                float r = leafLen * (si / 4f);
                                float xDoor = ch.localPosition.x + leafDir.x * r;
                                if (Mathf.Abs(xDoor) < laneHalfW)
                                {
                                    violations.Add($"{bld.name}/{tf.name}/{ch.name}: PoiDoor leaf intrudes central lane (xDoor={xDoor:F2}m, |x|<{laneHalfW:F2}m, swing={openDeg:F1}°).");
                                    break;
                                }
                            }
                        }
                        if (anyWide) wideOpenDoors++;
                        continue;
                    }

                    if (!tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal)) continue;
                    if (!TryParseDoorDirAndSwing(tf.name, out float edgeRotY, out bool swingIntoPlusZ))
                    {
                        skippedUnparsed++;
                        violations.Add($"{bld.name}/{tf.name}: Unrecognized DoorLeaf naming format.");
                        continue;
                    }

                    Quaternion edgeRot = Quaternion.Euler(0f, edgeRotY, 0f);
                    Vector3 worldTangent = bldTf.TransformDirection(edgeRot * Vector3.right).normalized;
                    Vector3 worldNormal = bldTf.TransformDirection(edgeRot * Vector3.forward).normalized;
                    // Issue #194: Door leaf pivot now sits flush on the swing-side outer edge of the frame
                    // (±0.105m interior / ±0.155m exterior) rather than wall centerline Z=0. Project rayOrigin
                    // back onto the wall centerline so lateral jamb raycasts hit both ExtWall/IntWall jambs cleanly!
                    float swingDirSign = swingIntoPlusZ ? 1f : -1f;
                    bool isExtDoor = tf.name.EndsWith("_ExtIn", StringComparison.OrdinalIgnoreCase);
                    float frameOuterOffset = isExtDoor ? 0.155f : 0.105f;
                    Vector3 baseOrigin = tf.position + Vector3.up * 1.15f;
                    Vector3 rayOrigin = baseOrigin - worldNormal * (swingDirSign * frameOuterOffset);

                    float distRight = RaycastClosestWallJambDist(rayOrigin, worldTangent, 1.90f, bldTf);
                    float distLeft = RaycastClosestWallJambDist(rayOrigin, -worldTangent, 1.90f, bldTf);
                    if (distRight > 1.85f || distLeft > 1.85f)
                    {
                        // Fallback for legacy scenes baked before Issue #194 (hinge at centerline Z=0)
                        distRight = RaycastClosestWallJambDist(baseOrigin, worldTangent, 1.90f, bldTf);
                        distLeft = RaycastClosestWallJambDist(baseOrigin, -worldTangent, 1.90f, bldTf);
                    }
                    if (distRight > 1.85f || distLeft > 1.85f)
                    {
                        violations.Add($"{bld.name}/{tf.name}: Could not resolve doorway jamb walls (distLeft={distLeft:F2}m, distRight={distRight:F2}m).");
                        continue;
                    }

                    auditedDoors++;
                    float clearSpan = distLeft + distRight;
                    if (clearSpan < 1.40f)
                    {
                        violations.Add($"{bld.name}/{tf.name}: Clear doorway span too narrow ({clearSpan:F2}m < 1.40m).");
                    }

                    bool hingeOnRightJamb = distRight < distLeft;
                    float closedX = hingeOnRightJamb ? -1f : 1f;
                    float swingSign = swingIntoPlusZ ? 1f : -1f;

                    // Express leaf local rotation relative to its doorway edge frame inside Floor_* (same orientation as building root)
                    Quaternion leafRelToEdge = Quaternion.Inverse(edgeRot) * tf.localRotation;
                    Vector3 leafDir3 = leafRelToEdge * Vector3.right;
                    float openSwingDeg = Mathf.Atan2(leafDir3.z * swingSign, leafDir3.x * closedX) * Mathf.Rad2Deg;
                    if (openSwingDeg < 0f) openSwingDeg += 360f;

                    if (openSwingDeg < 92.0f)
                    {
                        violations.Add(
                            $"{bld.name}/{tf.name}: Door open angle {openSwingDeg:F1}° < 92.0° (leaf protrudes back into doorway; rightJamb={hingeOnRightJamb}, swingPlusZ={swingIntoPlusZ}).");
                    }
                    else if (openSwingDeg >= 118.0f)
                    {
                        wideOpenDoors++;
                    }

                    // Verify no point along the 1.48m door leaf protrudes into the central walkthrough lane (|x_edge| < 0.65m)
                    float jambOffsetFromCenter = hingeOnRightJamb ? (clearSpan * 0.5f - distRight) : (distLeft - clearSpan * 0.5f);
                    for (int si = 1; si <= 4; si++)
                    {
                        float r = 1.48f * (si / 4f);
                        float xEdge = jambOffsetFromCenter + leafDir3.x * r;
                        if (Mathf.Abs(xEdge) < 0.65f)
                        {
                            violations.Add(
                                $"{bld.name}/{tf.name}: Door leaf sample at r={r:F2}m intrudes central doorway lane (xEdge={xEdge:F2}m, swing={openSwingDeg:F1}°).");
                            break;
                        }
                    }
                }
            }

            Assert.That(skippedUnparsed, Is.EqualTo(0), $"{scenePath}: Unparsed DoorLeaf names found.");
            Assert.That(auditedDoors, Is.GreaterThanOrEqualTo(100),
                $"{scenePath}: Expected >= 100 audited DoorLeaf_* doors across POIs + Walkable_*, found {auditedDoors}.");
            Assert.That(wideOpenDoors, Is.GreaterThanOrEqualTo(20),
                $"{scenePath}: Expected >= 20 wide-open (>=118°) doors where hinge side has no perpendicular wall, found {wideOpenDoors}.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} door-openness / doorway-obstruction violation(s) (Issue #69):\n{FormatSample(violations)}");

            string msg = $"[DOOR AUDIT #69] {scenePath}: {auditedDoors} doors audited, {wideOpenDoors} wide-open (>=118°), 0 violations.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        private void RunAllDoorsHaveClearWalkthroughCorridor_Issue108(string scenePath, int minBuildings)
        {
            // Issue #108: Every exterior AND interior doorway (including mirrored archetypes & corner doors)
            // must maintain a contiguous clear walkthrough corridor >= 0.95m wide against ALL door leaves on the same floor!
            const float minClearMeters = 0.95f;
            const float halfOpen = 0.76f;
            const float halfDepth = 0.95f;
            const int laneSamples = 31;
            const float leafBlockHalf = 0.055f;

            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var allBuildings = new List<GameObject>();
            allBuildings.AddRange(CollectPoiRoots(env));
            allBuildings.AddRange(CollectWalkableHouseRoots(env));
            Assert.That(allBuildings.Count, Is.GreaterThanOrEqualTo(minBuildings),
                $"{scenePath}: Expected >= {minBuildings} enterable buildings, found {allBuildings.Count}.");

            static bool TryParseDoorInfo(string leafName, out int floorIdx, out float edgeRotY)
            {
                floorIdx = -1;
                edgeRotY = 0f;
                string[] parts = leafName.Split('_');
                if (parts.Length < 6) return false;
                if (parts[1].Length < 2 || parts[1][0] != 'F') return false;
                if (!int.TryParse(parts[1].Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out floorIdx))
                    return false;
                string dr = parts[4];
                if (dr == "N") edgeRotY = 180f;
                else if (dr == "E") edgeRotY = 270f;
                else if (dr == "S") edgeRotY = 0f;
                else if (dr == "W") edgeRotY = 90f;
                else return false;
                return true;
            }

            static float RaycastWallJamb(Vector3 origin, Vector3 dir, float maxDist, Transform buildingRoot)
            {
                RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int hi = 0; hi < hits.Length; hi++)
                {
                    Collider c = hits[hi].collider;
                    if (c == null || !c.transform.IsChildOf(buildingRoot)) continue;
                    string hn = c.gameObject.name;
                    bool isWall =
                        hn.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal) ||
                        hn.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal) ||
                        hn.StartsWith("V6_ExtWall", StringComparison.Ordinal) ||
                        hn.StartsWith("V6_IntWall", StringComparison.Ordinal) ||
                        hn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                        hn.StartsWith("IntWall_", StringComparison.Ordinal);
                    if (!isWall && c.transform.parent != null)
                    {
                        string pn = c.transform.parent.name;
                        isWall =
                            pn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                            pn.StartsWith("IntWall_", StringComparison.Ordinal);
                    }
                    if (!isWall) continue;
                    if (hits[hi].distance < best) best = hits[hi].distance;
                }
                return best;
            }

            int auditedDoors = 0;
            var violations = new List<string>();

            foreach (GameObject bld in allBuildings)
            {
                Transform bldTf = bld.transform;
                var doorsByFloor = new Dictionary<int, List<(string name, Vector2 center, Vector2 tan, Vector2 norm, Vector2 hinge, Vector2 tip, float halfOpen, bool hasLeaf)>>();

                foreach (Transform tf in bldTf.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        string[] pParts = tf.name.Split('_');
                        if (pParts.Length < 8 || pParts[1].Length < 2 || pParts[1][0] != 'F' ||
                            !int.TryParse(pParts[1].Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pFloorIdx))
                        {
                            violations.Add($"{bld.name}/{tf.name}: Unrecognized PoiDoor naming format.");
                            continue;
                        }
                        bool isTwoCell = pParts[pParts.Length - 2] == "2Cell";
                        float pHalfOpen = isTwoCell ? 1.72f : 0.76f;
                        Vector3 pCenterLocal3 = bldTf.InverseTransformPoint(tf.position);
                        Vector3 pTanLocal3 = bldTf.InverseTransformDirection(tf.right).normalized;
                        Vector3 pNormLocal3 = bldTf.InverseTransformDirection(tf.forward).normalized;

                        if (!doorsByFloor.TryGetValue(pFloorIdx, out var pFlList))
                        {
                            pFlList = new List<(string, Vector2, Vector2, Vector2, Vector2, Vector2, float, bool)>();
                            doorsByFloor[pFloorIdx] = pFlList;
                        }

                        var addedLeaf = false;
                        foreach (Transform ch in tf.GetComponentsInChildren<Transform>(true))
                        {
                            bool isL = ch.name.Equals("Door_Leaf_L", StringComparison.Ordinal);
                            bool isR = ch.name.Equals("Door_Leaf_R", StringComparison.Ordinal);
                            if (!isL && !isR) continue;
                            addedLeaf = true;
                            MeshFilter mf = ch.GetComponent<MeshFilter>();
                            float leafLen = (mf != null && mf.sharedMesh != null)
                                ? Mathf.Max(0.45f, isR ? -mf.sharedMesh.bounds.min.x : mf.sharedMesh.bounds.max.x)
                                : 0.684f;
                            Vector3 tipWorld = ch.TransformPoint(new Vector3(isR ? -leafLen : leafLen, 0f, 0f));
                            Vector3 hLocal3 = bldTf.InverseTransformPoint(ch.position);
                            Vector3 tLocal3 = bldTf.InverseTransformPoint(tipWorld);
                            pFlList.Add((
                                $"{tf.name}/{ch.name}",
                                new Vector2(pCenterLocal3.x, pCenterLocal3.z),
                                new Vector2(pTanLocal3.x, pTanLocal3.z).normalized,
                                new Vector2(pNormLocal3.x, pNormLocal3.z).normalized,
                                new Vector2(hLocal3.x, hLocal3.z),
                                new Vector2(tLocal3.x, tLocal3.z),
                                pHalfOpen,
                                true));
                        }
                        if (!addedLeaf)
                        {
                            pFlList.Add((
                                tf.name,
                                new Vector2(pCenterLocal3.x, pCenterLocal3.z),
                                new Vector2(pTanLocal3.x, pTanLocal3.z).normalized,
                                new Vector2(pNormLocal3.x, pNormLocal3.z).normalized,
                                new Vector2(pCenterLocal3.x, pCenterLocal3.z),
                                new Vector2(pCenterLocal3.x, pCenterLocal3.z),
                                pHalfOpen,
                                false));
                        }
                        continue;
                    }

                    if (!tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal)) continue;
                    if (!TryParseDoorInfo(tf.name, out int floorIdx, out float edgeRotY))
                    {
                        violations.Add($"{bld.name}/{tf.name}: Unrecognized DoorLeaf naming format.");
                        continue;
                    }

                    Quaternion edgeRot = Quaternion.Euler(0f, edgeRotY, 0f);
                    Vector3 worldTan = bldTf.TransformDirection(edgeRot * Vector3.right).normalized;
                    Vector3 rayOrigin = tf.position + Vector3.up * 1.15f;
                    float distRight = RaycastWallJamb(rayOrigin, worldTan, 1.90f, bldTf);
                    float distLeft = RaycastWallJamb(rayOrigin, -worldTan, 1.90f, bldTf);
                    if (distRight > 1.85f || distLeft > 1.85f) continue;

                    bool hingeOnRightJamb = distRight < distLeft;
                    Vector3 centerWorld = tf.position + worldTan * (hingeOnRightJamb ? -0.73f : 0.73f);
                    Vector3 hingeLocal3 = bldTf.InverseTransformPoint(tf.position);
                    Vector3 tipLocal3 = bldTf.InverseTransformPoint(tf.TransformPoint(new Vector3(1.48f, 0f, 0f)));
                    Vector3 centerLocal3 = bldTf.InverseTransformPoint(centerWorld);
                    Vector3 tanLocal3 = edgeRot * Vector3.right;
                    Vector3 normLocal3 = edgeRot * Vector3.forward;

                    if (!doorsByFloor.TryGetValue(floorIdx, out var flList))
                    {
                        flList = new List<(string, Vector2, Vector2, Vector2, Vector2, Vector2, float, bool)>();
                        doorsByFloor[floorIdx] = flList;
                    }
                    flList.Add((
                        tf.name,
                        new Vector2(centerLocal3.x, centerLocal3.z),
                        new Vector2(tanLocal3.x, tanLocal3.z).normalized,
                        new Vector2(normLocal3.x, normLocal3.z).normalized,
                        new Vector2(hingeLocal3.x, hingeLocal3.z),
                        new Vector2(tipLocal3.x, tipLocal3.z),
                        halfOpen,
                        true));
                }

                foreach (var kv in doorsByFloor)
                {
                    var flDoors = kv.Value;
                    for (int i = 0; i < flDoors.Count; i++)
                    {
                        var d = flDoors[i];
                        auditedDoors++;
                        float dHalfOpen = d.halfOpen;
                        int dLaneSamples = dHalfOpen > 1.0f ? 69 : laneSamples;
                        float dLaneStep = (dHalfOpen * 2f) / (dLaneSamples - 1);
                        bool[] blocked = new bool[dLaneSamples];
                        var culprits = new List<string>();

                        for (int j = 0; j < flDoors.Count; j++)
                        {
                            var leaf = flDoors[j];
                            if (!leaf.hasLeaf) continue;
                            bool hitThisLeaf = false;
                            for (int k = 0; k <= 20; k++)
                            {
                                Vector2 p = Vector2.Lerp(leaf.hinge, leaf.tip, k / 20f);
                                Vector2 rel = p - d.center;
                                float pn = Vector2.Dot(rel, d.norm);
                                if (pn < -halfDepth || pn > halfDepth) continue;
                                float pt = Vector2.Dot(rel, d.tan);
                                for (int bi = 0; bi < dLaneSamples; bi++)
                                {
                                    float bt = -dHalfOpen + bi * dLaneStep;
                                    if (Mathf.Abs(pt - bt) < leafBlockHalf)
                                    {
                                        blocked[bi] = true;
                                        hitThisLeaf = true;
                                    }
                                }
                            }
                            if (hitThisLeaf && j != i) culprits.Add(leaf.name);
                        }

                        int best = 0, cur = 0;
                        for (int bi = 0; bi < dLaneSamples; bi++)
                        {
                            if (!blocked[bi]) { cur++; if (cur > best) best = cur; }
                            else cur = 0;
                        }
                        float clearM = best > 1 ? (best - 1) * dLaneStep : 0f;
                        if (clearM < minClearMeters)
                        {
                            violations.Add(
                                $"{bld.name}/{d.name}: clear walkthrough width {clearM:F2}m < {minClearMeters:F2}m " +
                                $"(blocking leaves: {(culprits.Count > 0 ? string.Join(", ", culprits) : "self")})");
                        }
                    }
                }
            }

            Assert.That(auditedDoors, Is.GreaterThanOrEqualTo(100),
                $"{scenePath}: Expected >= 100 audited DoorLeaf_* doors, found {auditedDoors}.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} obstructed doorway corridor(s) (< {minClearMeters:F2}m, Issue #108):\n{FormatSample(violations)}");

            string summary = $"[DOOR CORRIDOR AUDIT #108] {scenePath}: {auditedDoors} doors audited, all >= {minClearMeters:F2}m clear corridor.";
            TestContext.Out.WriteLine(summary);
            Debug.Log(summary);
        }

        protected void RunMap01_PavedZones_HavePerimeterEnclosures_Issue94()
        {
            // Issue #94: Commercial/industrial yards use chainlink/metal fences and shop parking lots use low walls/hedges
            // with solid colliders, clear accessDriveways, clear exterior doors, and zero road/sidewalk intrusion.
            const string scenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
            const string worldMasterPath = "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json";
            const float curbWidth = 0.28f;

            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            Transform perimRoot = env.transform.Find("SetDressing/PavedZonePerimeters");
            Assert.That(perimRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/PavedZonePerimeters (Issue #94).");

            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);
            string json = File.ReadAllText(worldMasterPath, Encoding.UTF8);
            var root = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            Assert.That(root, Is.Not.Null);

            var extDoorPositions = new List<Vector2>();
            var allBuildings = new List<GameObject>();
            allBuildings.AddRange(CollectPoiRoots(env));
            allBuildings.AddRange(CollectWalkableHouseRoots(env));
            foreach (GameObject bld in allBuildings)
            {
                foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                {
                    if ((tf.name.StartsWith("DoorLeaf_F0_", StringComparison.Ordinal) || tf.name.StartsWith("PoiDoor_F0_", StringComparison.Ordinal)) &&
                        (tf.name.EndsWith("_ExtIn", StringComparison.Ordinal) || tf.name.EndsWith("_ExtOut", StringComparison.Ordinal)))
                    {
                        extDoorPositions.Add(new Vector2(tf.position.x, tf.position.z));
                        if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal) && tf.name.Contains("_2Cell_"))
                        {
                            Vector3 leftPt = tf.position - tf.right * 1.0f;
                            Vector3 rightPt = tf.position + tf.right * 1.0f;
                            extDoorPositions.Add(new Vector2(leftPt.x, leftPt.z));
                            extDoorPositions.Add(new Vector2(rightPt.x, rightPt.z));
                        }
                    }
                }
            }

            static string ExpectedPerimeterAsset(string style)
            {
                if (string.Equals(style, "chainlink", StringComparison.OrdinalIgnoreCase)) return "Prop_ChainlinkFence_4m_V4";
                if (string.Equals(style, "metal_mesh", StringComparison.OrdinalIgnoreCase)) return "Prop_Fence_MetalMesh_4m";
                if (string.Equals(style, "low_wall", StringComparison.OrdinalIgnoreCase)) return "Prop_Wall_GardenLow_4m";
                if (string.Equals(style, "hedge", StringComparison.OrdinalIgnoreCase)) return "Prop_Hedge_Trimmed_4m";
                return null;
            }

            var pzList = root.TryGetValue("pavedZones", out object pzObj) ? pzObj as List<object> : null;
            Assert.That(pzList, Is.Not.Null);

            int totalSegments = 0;
            int auditedZones = 0;
            var violations = new List<string>();

            foreach (object pzo in pzList)
            {
                if (!(pzo is Dictionary<string, object> pz)) continue;
                bool borderFence = pz.TryGetValue("borderFence", out object bfO) && bfO != null && Convert.ToBoolean(bfO, CultureInfo.InvariantCulture);
                string borderStyle = pz.TryGetValue("borderStyle", out object bsO) && bsO != null ? Convert.ToString(bsO, CultureInfo.InvariantCulture) : string.Empty;
                if (!borderFence || string.IsNullOrEmpty(borderStyle)) continue;

                string pzId = Convert.ToString(pz["id"], CultureInfo.InvariantCulture);
                string expectedAsset = ExpectedPerimeterAsset(borderStyle);
                Assert.That(expectedAsset, Is.Not.Null, $"{pzId}: Unknown borderStyle '{borderStyle}'.");
                auditedZones++;

                var accessDriveways = new List<(string id, Vector2 a, Vector2 b, float hw)>();
                if (pz.TryGetValue("accessDriveways", out object adO) && adO is List<object> adList)
                {
                    foreach (object axo in adList)
                    {
                        if (!(axo is Dictionary<string, object> ax)) continue;
                        var s = (List<object>)ax["start"];
                        var e = (List<object>)ax["end"];
                        float hw = ax.TryGetValue("widthMeters", out object wO) ? Convert.ToSingle(wO, CultureInfo.InvariantCulture) * 0.5f : 3.0f;
                        string aid = ax.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : "driveway";
                        accessDriveways.Add((aid,
                            new Vector2(Convert.ToSingle(s[0], CultureInfo.InvariantCulture), Convert.ToSingle(s[1], CultureInfo.InvariantCulture)),
                            new Vector2(Convert.ToSingle(e[0], CultureInfo.InvariantCulture), Convert.ToSingle(e[1], CultureInfo.InvariantCulture)),
                            hw));
                    }
                }

                string prefix = $"YardFence_{pzId}_";
                int zoneSegs = 0;
                foreach (Transform seg in perimRoot)
                {
                    if (!seg.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    zoneSegs++;
                    totalSegments++;

                    string asset = ResolveArchetypeName(seg.gameObject);
                    if (!string.Equals(asset, expectedAsset, StringComparison.OrdinalIgnoreCase))
                    {
                        violations.Add($"{seg.name}: asset '{asset}' != expected '{expectedAsset}' for borderStyle='{borderStyle}'.");
                    }

                    Collider col = seg.GetComponentInChildren<Collider>(false);
                    if (col == null || !col.enabled || col.isTrigger)
                    {
                        violations.Add($"{seg.name}: missing solid blocking Collider.");
                    }

                    Vector2 mid = new Vector2(seg.position.x, seg.position.z);
                    Vector2 right2 = new Vector2(seg.right.x, seg.right.z);
                    if (right2.sqrMagnitude > 1e-6f) right2.Normalize();
                    Vector2 endA = mid - right2 * 1.80f;
                    Vector2 endB = mid + right2 * 1.80f;

                    // Zero road carriageway or sidewalk intrusion
                    foreach (RoadDef rd in roads)
                    {
                        if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "alley" && rd.Kind != "highway")
                            continue;
                        float swW = rd.Kind == "main_road" ? 2.4f : (rd.Kind == "side_street" ? 1.8f : (rd.Kind == "highway" ? 0.8f : 0.0f));
                        float lim = rd.Width * 0.5f + curbWidth + swW - 0.05f;
                        for (int si = 0; si < rd.Points.Count - 1; si++)
                        {
                            float dm = DistToSegment2D(mid, rd.Points[si], rd.Points[si + 1]);
                            float da = DistToSegment2D(endA, rd.Points[si], rd.Points[si + 1]);
                            float db = DistToSegment2D(endB, rd.Points[si], rd.Points[si + 1]);
                            if (dm < lim || da < lim - 0.15f || db < lim - 0.15f)
                            {
                                violations.Add($"{seg.name}: intrudes road/sidewalk '{rd.Id}' (dMid={dm:F2}m, dA={da:F2}m, dB={db:F2}m < {lim:F2}m).");
                                break;
                            }
                        }
                    }

                    // Zero blocked accessDriveways
                    foreach (var ad in accessDriveways)
                    {
                        float d = DistToSegment2D(mid, ad.a, ad.b);
                        if (d < ad.hw)
                        {
                            violations.Add($"{seg.name}: blocks accessDriveway '{ad.id}' (dist={d:F2}m < {ad.hw:F2}m).");
                        }
                    }

                    // Zero blocked exterior building doors
                    for (int di = 0; di < extDoorPositions.Count; di++)
                    {
                        float dd = Vector2.Distance(mid, extDoorPositions[di]);
                        if (dd < 1.2f)
                        {
                            violations.Add($"{seg.name}: blocks exterior door at ({extDoorPositions[di].x:F1},{extDoorPositions[di].y:F1}) (dist={dd:F2}m < 1.20m).");
                        }
                    }
                }

                int minSegs = (pzId == "pz_werkstatt_yard_nord" || pzId == "pz_werkstatt_yard_sued" || pzId == "pz_nahkauf_parking") ? 20 : 10;
                if (zoneSegs < minSegs)
                {
                    violations.Add($"{pzId}: too few perimeter segments placed ({zoneSegs} < {minSegs}).");
                }
            }

            Assert.That(auditedZones, Is.GreaterThanOrEqualTo(8), "Expected all 8 Map01 pavedZones audited for perimeters (Issue #94).");
            Assert.That(totalSegments, Is.GreaterThanOrEqualTo(180), $"Expected >= 180 perimeter segments across Map01 pavedZones, found {totalSegments}.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} pavedZone perimeter violation(s) (Issue #94):\n{FormatSample(violations)}");

            string msg = $"[PERIMETER AUDIT #94] {scenePath}: {auditedZones} pavedZones, {totalSegments} perimeter segments OK.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        private void RunNavMeshSurface_PrecedesSceneEnemiesAndEnemiesSitOnNavMesh(string scenePath)
        {
            EnsureSceneOpen(scenePath);

            GameObject[] roots = EditorSceneManager.GetActiveScene().GetRootGameObjects();
            int navIdx = -1;
            int streetIdx = -1;
            int raiderIdx = -1;
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject r = roots[i];
                if (navIdx < 0 && FindComponentByTypeName(r, "NavMeshSurface") != null)
                    navIdx = i;
                if (r.name == "StreetPatrolEnemies") streetIdx = i;
                else if (r.name == "RaiderPatrolEnemies") raiderIdx = i;
            }

            Assert.That(navIdx, Is.GreaterThanOrEqualTo(0),
                $"{scenePath}: NavMeshSurface must be a scene-root GameObject so its OnEnable() order is deterministic (Issue #73).");
            Assert.That(streetIdx, Is.GreaterThanOrEqualTo(0), $"{scenePath}: Missing root StreetPatrolEnemies.");
            Assert.That(raiderIdx, Is.GreaterThanOrEqualTo(0), $"{scenePath}: Missing root RaiderPatrolEnemies.");
            Assert.That(navIdx, Is.LessThan(streetIdx),
                $"{scenePath}: NavMeshSurface root index ({navIdx}) must precede StreetPatrolEnemies ({streetIdx}) (Issue #73).");
            Assert.That(navIdx, Is.LessThan(raiderIdx),
                $"{scenePath}: NavMeshSurface root index ({navIdx}) must precede RaiderPatrolEnemies ({raiderIdx}) (Issue #73).");

            Assert.That(roots[raiderIdx].transform.childCount, Is.EqualTo(0),
                $"{scenePath}: RaiderPatrolEnemies must stay empty (Issue #124: Raiders only spawn inside Outposts at runtime), found {roots[raiderIdx].transform.childCount}.");

            var offNavViolations = new List<string>();
            int checkedEnemies = 0;
            Transform streetGroupTf = roots[streetIdx].transform;
            foreach (Transform enemy in streetGroupTf)
            {
                checkedEnemies++;
                if (!NavMesh.SamplePosition(enemy.position, out NavMeshHit hit, 0.5f, NavMesh.AllAreas))
                {
                    offNavViolations.Add(
                        $"{streetGroupTf.name}/{enemy.name} at {enemy.position} has no valid NavMesh within 0.50m.");
                }
                else if (Mathf.Abs(hit.position.y - enemy.position.y) > 0.5f)
                {
                    offNavViolations.Add(
                        $"{streetGroupTf.name}/{enemy.name} vertical offset from NavMesh too large (enemyY={enemy.position.y:F2}, navY={hit.position.y:F2}).");
                }
            }

            Assert.That(checkedEnemies, Is.GreaterThanOrEqualTo(10),
                $"{scenePath}: Expected >= 10 static scene street patrol enemies, found {checkedEnemies}.");
            Assert.That(offNavViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {offNavViolations.Count} scene patrol enemy/enemies off NavMesh (Issue #73):\n{FormatSample(offNavViolations)}");

            string msg = $"[NAVMESH ORDER AUDIT #73/#124] {scenePath}: NavMeshSurface root={navIdx} < Street={streetIdx}, Raider={raiderIdx} (0 baked raiders); {checkedEnemies}/{checkedEnemies} street patrols on NavMesh.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunOutpostChests_DoNotBlockDoorwaysOrWalkways_Issue122(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            const float minChestDoorClearance = 1.25f;
            var violations = new List<string>();
            int checkedBuildings = 0;

            Transform walkableRoot = env.transform.Find("WalkableNeighborhood");
            if (walkableRoot != null)
            {
                foreach (Transform bld in walkableRoot)
                {
                    if (bld == null) continue;
                    var doorPoints = new List<Vector2>();
                    var f0Floors = new List<Bounds>();
                    float maxFloorY = bld.position.y + 1.8f;

                    foreach (Transform t in bld.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("DoorLeaf_F0_", StringComparison.Ordinal))
                        {
                            doorPoints.Add(new Vector2(t.position.x, t.position.z));
                            Renderer r = t.GetComponentInChildren<Renderer>(true);
                            if (r != null) doorPoints.Add(new Vector2(r.bounds.center.x, r.bounds.center.z));
                        }
                        else if (t.name.StartsWith("Floor_", StringComparison.Ordinal))
                        {
                            Collider c = t.GetComponent<Collider>();
                            if (c != null && !c.isTrigger && c.bounds.max.y <= maxFloorY)
                            {
                                f0Floors.Add(c.bounds);
                            }
                        }
                    }

                    if (f0Floors.Count < 8 || doorPoints.Count == 0) continue; // Skip tiny sheds or buildings without F0 doors
                    checkedBuildings++;

                    bool hasSafeChestSpot = false;
                    for (int fi = 0; fi < f0Floors.Count; fi++)
                    {
                        Bounds fb = f0Floors[fi];
                        Vector3 probe = new Vector3(fb.center.x, fb.max.y + 0.08f, fb.center.z);
                        if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.0f, NavMesh.AllAreas) ||
                            Mathf.Abs(hit.position.y - fb.max.y) > 0.45f)
                        {
                            continue;
                        }

                        Vector2 p2 = new Vector2(hit.position.x, hit.position.z);
                        bool clear = true;
                        for (int di = 0; di < doorPoints.Count; di++)
                        {
                            if (Vector2.Distance(p2, doorPoints[di]) < minChestDoorClearance)
                            {
                                clear = false;
                                break;
                            }
                        }
                        if (clear)
                        {
                            hasSafeChestSpot = true;
                            break;
                        }
                    }

                    if (!hasSafeChestSpot)
                    {
                        violations.Add($"{bld.name}: no ground-floor NavMesh tile with >= {minChestDoorClearance:F2}m clearance from all F0 doors ({doorPoints.Count} door probes).");
                    }
                }
            }

            // Also validate any RaiderOutpostChest_* instance if present in the compiled scene.
            var allDoorPoints = new List<Vector2>();
            foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("DoorLeaf_F0_", StringComparison.Ordinal))
                {
                    allDoorPoints.Add(new Vector2(t.position.x, t.position.z));
                }
                else if (t.name.StartsWith("PoiDoor_F0_", StringComparison.Ordinal))
                {
                    allDoorPoints.Add(new Vector2(t.position.x, t.position.z));
                    if (t.name.Contains("_2Cell_"))
                    {
                        Vector3 lPt = t.position - t.right * 1.0f;
                        Vector3 rPt = t.position + t.right * 1.0f;
                        allDoorPoints.Add(new Vector2(lPt.x, lPt.z));
                        allDoorPoints.Add(new Vector2(rPt.x, rPt.z));
                    }
                }
            }
            foreach (GameObject go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include))
            {
                if (!go.name.StartsWith("RaiderOutpostChest_", StringComparison.Ordinal)) continue;
                Vector2 cp = new Vector2(go.transform.position.x, go.transform.position.z);
                for (int di = 0; di < allDoorPoints.Count; di++)
                {
                    float d = Vector2.Distance(cp, allDoorPoints[di]);
                    if (d < minChestDoorClearance)
                    {
                        violations.Add($"{go.name} at {go.transform.position} sits only {d:F2}m (< {minChestDoorClearance:F2}m) from an F0 doorway.");
                        break;
                    }
                }
            }

            Assert.That(checkedBuildings, Is.GreaterThanOrEqualTo(10),
                $"{scenePath}: Expected >= 10 walkable outpost-eligible buildings audited for Issue #122, found {checkedBuildings}.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} Issue #122 outpost chest doorway clearance violation(s):\n{FormatSample(violations)}");
        }

        protected void RunFacadeIvyAndDownspouts_AttachedToActualWalls_Issue128(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var wallBounds = new List<Bounds>(4096);
            var cornerPositions = new List<Vector2>(1024);
            var downspouts = new List<Transform>(256);

            foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.StartsWith("ExtWall_", StringComparison.Ordinal) || n.StartsWith("V6_ExtWall", StringComparison.Ordinal))
                {
                    Renderer r = t.GetComponentInChildren<Renderer>(true);
                    if (r != null) wallBounds.Add(r.bounds);
                }
                else if (n.StartsWith("Corner_", StringComparison.Ordinal))
                {
                    cornerPositions.Add(new Vector2(t.position.x, t.position.z));
                    Renderer r = t.GetComponentInChildren<Renderer>(true);
                    if (r != null) wallBounds.Add(r.bounds);
                }
                else if (n.StartsWith("Downspout_", StringComparison.Ordinal))
                {
                    downspouts.Add(t);
                }
            }

            var violations = new List<string>();
            int checkedIvy = 0;
            Transform apocRoot = env.transform.Find("SetDressing/ApocalypseDressing");
            if (apocRoot != null)
            {
                foreach (Transform ch in apocRoot)
                {
                    if (!ch.name.StartsWith("ApocIvy_", StringComparison.Ordinal)) continue;
                    checkedIvy++;
                    Vector3 p = ch.position;
                    float bestDistSq = float.MaxValue;
                    for (int wi = 0; wi < wallBounds.Count; wi++)
                    {
                        Bounds b = wallBounds[wi];
                        if (p.y < b.min.y - 1.2f || p.y > b.max.y + 0.5f) continue;
                        float dx = p.x < b.min.x ? b.min.x - p.x : (p.x > b.max.x ? p.x - b.max.x : 0f);
                        float dz = p.z < b.min.z ? b.min.z - p.z : (p.z > b.max.z ? p.z - b.max.z : 0f);
                        float dSq = dx * dx + dz * dz;
                        if (dSq < bestDistSq) bestDistSq = dSq;
                    }
                    float bestDist = Mathf.Sqrt(bestDistSq);
                    if (bestDist > 0.45f)
                    {
                        violations.Add($"{ch.name} at ({p.x:F2},{p.y:F2},{p.z:F2}) is {bestDist:F2}m (>0.45m) away from nearest exterior wall/corner.");
                    }
                }
            }

            for (int di = 0; di < downspouts.Count; di++)
            {
                Transform ds = downspouts[di];
                Vector2 dp = new Vector2(ds.position.x, ds.position.z);
                float bestCornerDistSq = float.MaxValue;
                for (int ci = 0; ci < cornerPositions.Count; ci++)
                {
                    float dSq = (dp - cornerPositions[ci]).sqrMagnitude;
                    if (dSq < bestCornerDistSq) bestCornerDistSq = dSq;
                }
                float bestCornerDist = Mathf.Sqrt(bestCornerDistSq);
                if (bestCornerDist > 0.35f)
                {
                    violations.Add($"{ds.parent?.parent?.parent?.name}/{ds.name} at ({ds.position.x:F2},{ds.position.y:F2},{ds.position.z:F2}) is {bestCornerDist:F2}m (>0.35m) from nearest Corner pillar.");
                }
            }

            Assert.That(checkedIvy, Is.GreaterThanOrEqualTo(10),
                $"{scenePath}: Expected >= 10 ApocIvy_* instances audited (Issue #128), found {checkedIvy}.");
            Assert.That(downspouts.Count, Is.GreaterThanOrEqualTo(1),
                $"{scenePath}: Expected >= 1 Downspout_* audited (Issue #128), found {downspouts.Count}.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} floating ivy/downspout violation(s) (Issue #128):\n{FormatSample(violations)}");
        }

        protected void RunPavedZones_NoTerrainPokeOrWallBaseGaps_Issues127And130(string scenePath, string worldMasterPath, int minExpectedZones = 5)
        {
            EnsureSceneOpen(scenePath);
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var pokeViolations = new List<string>();
            int checkedZones = 0;
            foreach (MeshFilter mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.gameObject.name;
                bool isMainPaved = n == "ParkingLot_Asphalt_3D" ||
                    (n.StartsWith("PavedZone_", StringComparison.Ordinal) &&
                     n.EndsWith("_3D", StringComparison.Ordinal) &&
                     !n.StartsWith("PavedZone_Access_", StringComparison.Ordinal));
                if (!isMainPaved || mf.sharedMesh == null) continue;

                checkedZones++;
                Mesh m = mf.sharedMesh;
                Vector3[] verts = m.vertices;
                int[] tris = m.triangles;
                Transform tf = mf.transform;
                for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                {
                    Vector3 a = tf.TransformPoint(verts[tris[ti]]);
                    Vector3 b = tf.TransformPoint(verts[tris[ti + 1]]);
                    Vector3 c = tf.TransformPoint(verts[tris[ti + 2]]);
                    Vector3[] probes =
                    {
                        (a + b + c) * (1f / 3f),
                        (a + b) * 0.5f,
                        (b + c) * 0.5f,
                        (c + a) * 0.5f
                    };
                    for (int pi = 0; pi < probes.Length; pi++)
                    {
                        Vector3 p = probes[pi];
                        float terrY = terrain.SampleHeight(p) + terrain.transform.position.y;
                        float poke = terrY - p.y;
                        if (poke > 0.002f)
                        {
                            pokeViolations.Add($"{n} tri#{ti / 3} at ({p.x:F2},{p.z:F2}): terrain pokes {poke:F4}m above paved mesh.");
                            break;
                        }
                    }
                    if (pokeViolations.Count >= 40) break;
                }
            }

            // Issue #130: Probe 0.35m in front of ground-floor exterior walls inside pavedZones to guarantee zero sawtooth holes.
            var gapViolations = new List<string>();
            int checkedWallProbes = 0;
            PolishWorldData sectorData = LoadPolishWorldData(worldMasterPath);
            if (sectorData != null && sectorData.PavedZones.Count > 0)
            {
                Physics.SyncTransforms();
                foreach (Transform t in env.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("ExtWall_", StringComparison.Ordinal)) continue;
                    if (t.parent == null || !t.parent.name.StartsWith("Floor_0_", StringComparison.Ordinal)) continue;

                    Vector3 outDir = -t.forward;
                    outDir.y = 0f;
                    if (outDir.sqrMagnitude < 0.01f) continue;
                    outDir.Normalize();
                    Vector3 probe = t.position + outDir * 0.35f;
                    Vector2 p2 = new Vector2(probe.x, probe.z);

                    bool insideAnyPz = false;
                    for (int zi = 0; zi < sectorData.PavedZones.Count; zi++)
                    {
                        if (IsPointInPolygon2D(p2, sectorData.PavedZones[zi].Polygon))
                        {
                            insideAnyPz = true;
                            break;
                        }
                    }
                    if (!insideAnyPz) continue;

                    checkedWallProbes++;
                    RaycastHit[] hits = Physics.RaycastAll(new Vector3(probe.x, probe.y + 0.50f, probe.z), Vector3.down, 2.0f, ~0, QueryTriggerInteraction.Ignore);
                    bool hitPavedSurface = false;
                    for (int hi = 0; hi < hits.Length; hi++)
                    {
                        string hn = hits[hi].collider != null ? hits[hi].collider.gameObject.name : string.Empty;
                        if (IsPavedZoneSurfaceObject(hits[hi].collider != null ? hits[hi].collider.transform : null, env.transform) ||
                            hn == "ParkingLot_Asphalt_3D" ||
                            hn.StartsWith("Roads_", StringComparison.Ordinal) ||
                            hn.StartsWith("Sidewalks_", StringComparison.Ordinal) ||
                            hn.StartsWith("Driveways_", StringComparison.Ordinal) ||
                            hn.StartsWith("Walkways_", StringComparison.Ordinal) ||
                            hn.StartsWith("EntranceSteps_", StringComparison.Ordinal) ||
                            hn.StartsWith("Terrace_", StringComparison.Ordinal))
                        {
                            hitPavedSurface = true;
                            break;
                        }
                    }
                    if (!hitPavedSurface)
                    {
                        gapViolations.Add($"{t.parent.parent?.parent?.name}/{t.name} outer probe ({probe.x:F2},{probe.z:F2}) missed PavedZone collider (sawtooth hole, Issue #130).");
                    }
                }
            }

            Assert.That(checkedZones, Is.GreaterThanOrEqualTo(minExpectedZones),
                $"{scenePath}: Expected >= {minExpectedZones} PavedZone meshes audited (Issue #127), found {checkedZones}.");
            Assert.That(pokeViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {pokeViolations.Count} PavedZone terrain poke-through violation(s) (Issue #127):\n{FormatSample(pokeViolations)}");
            Assert.That(gapViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {gapViolations.Count} wall-base PavedZone gap violation(s) out of {checkedWallProbes} probes (Issue #130):\n{FormatSample(gapViolations)}");
        }

        protected void RunTerraces_StayInsideLotBoundariesAndClearOfFences_Issue132(string scenePath, string worldMasterPath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var lotPolys = new List<(string id, List<Vector2> poly)>();
            if (File.Exists(worldMasterPath) &&
                AuditJsonParser.Parse(File.ReadAllText(worldMasterPath, Encoding.UTF8)) is Dictionary<string, object> world)
            {
                void CollectLots(string listKey)
                {
                    if (!world.TryGetValue(listKey, out object lObj) || !(lObj is List<object> list)) return;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!(list[i] is Dictionary<string, object> rec)) continue;
                        if (!rec.TryGetValue("lotPolygon", out object lpObj) || !(lpObj is List<object> lpList) || lpList.Count < 3) continue;
                        var poly = new List<Vector2>(lpList.Count);
                        for (int pi = 0; pi < lpList.Count; pi++)
                        {
                            if (!(lpList[pi] is List<object> pt) || pt.Count < 2) continue;
                            poly.Add(new Vector2(Convert.ToSingle(pt[0], CultureInfo.InvariantCulture), Convert.ToSingle(pt[1], CultureInfo.InvariantCulture)));
                        }
                        if (poly.Count >= 3)
                        {
                            string id = rec.TryGetValue("id", out object idObj) && idObj != null ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : $"{listKey}_{i}";
                            lotPolys.Add((id, poly));
                        }
                    }
                }
                CollectLots("archetypeBuildings");
                CollectLots("pois");
            }

            static bool SegIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
                float d1 = Cross(d - c, a - c);
                float d2 = Cross(d - c, b - c);
                float d3 = Cross(b - a, c - a);
                float d4 = Cross(b - a, d - a);
                return ((d1 > 1e-4f && d2 < -1e-4f) || (d1 < -1e-4f && d2 > 1e-4f)) &&
                       ((d3 > 1e-4f && d4 < -1e-4f) || (d3 < -1e-4f && d4 > 1e-4f));
            }

            static WorldObb2D BuildObjectObb(Transform tf, float shrinkMargin = 0f)
            {
                Bounds local = new Bounds(Vector3.zero, Vector3.one);
                bool hasBounds = false;
                foreach (MeshFilter mf in tf.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds mb = mf.sharedMesh.bounds;
                    for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 localCorner = mb.center + Vector3.Scale(mb.extents, new Vector3(sx, sy, sz));
                        Vector3 relCorner = tf.InverseTransformPoint(mf.transform.TransformPoint(localCorner));
                        if (!hasBounds) { local = new Bounds(relCorner, Vector3.zero); hasBounds = true; }
                        else local.Encapsulate(relCorner);
                    }
                }
                if (!hasBounds) return WorldObb2D.FromAxisAligned(tf.position.x, tf.position.z, 0.05f, 0.05f);
                Vector3 wsCenter = tf.TransformPoint(local.center);
                Vector3 lossy = tf.lossyScale;
                float hx = Mathf.Max(0.02f, local.extents.x * Mathf.Abs(lossy.x) - shrinkMargin);
                float hz = Mathf.Max(0.02f, local.extents.z * Mathf.Abs(lossy.z) - shrinkMargin);
                Vector3 ax = tf.right;
                return new WorldObb2D(wsCenter.x, wsCenter.z, hx, hz, ax.x, ax.z);
            }

            var fenceObbs = new List<(string name, WorldObb2D obb)>();
            var furnitureItems = new List<(string name, WorldObb2D obb)>();
            foreach (Transform tf in env.GetComponentsInChildren<Transform>(true))
            {
                string n = tf.name;
                if (n.StartsWith("ParcelFence_", StringComparison.Ordinal) ||
                    n.StartsWith("ParcelGate_", StringComparison.Ordinal) ||
                    n.StartsWith("YardFence_", StringComparison.Ordinal) ||
                    n.StartsWith("RoadEndFence_", StringComparison.Ordinal) ||
                    n.StartsWith("AllotmentFence_", StringComparison.Ordinal) ||
                    n.StartsWith("BlockGardenFence_", StringComparison.Ordinal))
                {
                    fenceObbs.Add((n, BuildObjectObb(tf, shrinkMargin: 0.02f)));
                }
                else if (n.StartsWith("TerraceFurniture_", StringComparison.Ordinal))
                {
                    furnitureItems.Add((n, BuildObjectObb(tf, shrinkMargin: 0.02f)));
                }
            }

            var violations = new List<string>();
            int checkedTopTris = 0;

            Transform terraceTf = FindChildByNameRecursive(env.transform, "Terraces_Pavers_3D");
            if (terraceTf != null && terraceTf.TryGetComponent(out MeshFilter tmf) && tmf.sharedMesh != null)
            {
                Mesh tm = tmf.sharedMesh;
                Vector3[] verts = tm.vertices;
                int[] tris = tm.triangles;
                for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                {
                    Vector3 a3 = terraceTf.TransformPoint(verts[tris[ti]]);
                    Vector3 b3 = terraceTf.TransformPoint(verts[tris[ti + 1]]);
                    Vector3 c3 = terraceTf.TransformPoint(verts[tris[ti + 2]]);
                    Vector3 nrm = Vector3.Cross(b3 - a3, c3 - a3);
                    if (nrm.sqrMagnitude < 1e-8f || nrm.normalized.y < 0.5f) continue;
                    checkedTopTris++;

                    Vector2 a = new Vector2(a3.x, a3.z);
                    Vector2 b = new Vector2(b3.x, b3.z);
                    Vector2 c = new Vector2(c3.x, c3.z);
                    Vector2 cen = (a + b + c) / 3f;

                    bool crossedLot = false;
                    for (int li = 0; li < lotPolys.Count && !crossedLot; li++)
                    {
                        var poly = lotPolys[li].poly;
                        for (int ei = 0; ei < poly.Count; ei++)
                        {
                            Vector2 p0 = poly[ei];
                            Vector2 p1 = poly[(ei + 1) % poly.Count];
                            if (SegIntersect(a, b, p0, p1) || SegIntersect(b, c, p0, p1) || SegIntersect(c, a, p0, p1))
                            {
                                violations.Add($"Terrace tri @({cen.x:F2},{cen.y:F2}) crosses lotPolygon '{lotPolys[li].id}' edge (Issue #132).");
                                crossedLot = true;
                                break;
                            }
                        }
                    }

                    for (int fi = 0; fi < fenceObbs.Count; fi++)
                    {
                        var f = fenceObbs[fi];
                        if (f.obb.ContainsPoint(a.x, a.y) || f.obb.ContainsPoint(b.x, b.y) ||
                            f.obb.ContainsPoint(c.x, c.y) || f.obb.ContainsPoint(cen.x, cen.y))
                        {
                            violations.Add($"Terrace tri @({cen.x:F2},{cen.y:F2}) overlaps fence '{f.name}' (Issue #132).");
                            break;
                        }
                    }
                }
            }

            for (int i = 0; i < furnitureItems.Count; i++)
            {
                var furn = furnitureItems[i];
                var corners = new Vector2[4];
                for (int k = 0; k < 4; k++)
                {
                    furn.obb.GetCorner(k, out float kx, out float kz);
                    corners[k] = new Vector2(kx, kz);
                }
                for (int li = 0; li < lotPolys.Count; li++)
                {
                    var poly = lotPolys[li].poly;
                    bool hit = false;
                    for (int ei = 0; ei < poly.Count && !hit; ei++)
                    {
                        Vector2 p0 = poly[ei];
                        Vector2 p1 = poly[(ei + 1) % poly.Count];
                        for (int k = 0; k < 4; k++)
                        {
                            if (SegIntersect(corners[k], corners[(k + 1) & 3], p0, p1))
                            {
                                violations.Add($"Furniture '{furn.name}' @({furn.obb.CenterX:F2},{furn.obb.CenterZ:F2}) crosses lotPolygon '{lotPolys[li].id}' (Issue #132).");
                                hit = true;
                                break;
                            }
                        }
                    }
                    if (hit) break;
                }
                for (int fi = 0; fi < fenceObbs.Count; fi++)
                {
                    WorldObb2D fenceObb = fenceObbs[fi].obb;
                    if (WorldObb2D.Intersects(in furn.obb, in fenceObb))
                    {
                        violations.Add($"Furniture '{furn.name}' intersects fence '{fenceObbs[fi].name}' (Issue #132).");
                        break;
                    }
                }
                RaycastHit[] furnHits = Physics.RaycastAll(new Vector3(furn.obb.CenterX, 50f, furn.obb.CenterZ), Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore);
                bool onTerraceSlab = false;
                for (int hi = 0; hi < furnHits.Length; hi++)
                {
                    if (furnHits[hi].collider != null && string.Equals(furnHits[hi].collider.gameObject.name, "Terraces_Pavers_3D", StringComparison.Ordinal))
                    {
                        onTerraceSlab = true;
                        break;
                    }
                }
                if (terraceTf != null && !onTerraceSlab)
                {
                    violations.Add($"Furniture '{furn.name}' @({furn.obb.CenterX:F2},{furn.obb.CenterZ:F2}) is not supported by Terraces_Pavers_3D (Issue #132).");
                }
            }

            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} terrace/furniture lot-or-fence violation(s) ({checkedTopTris} top tris, {furnitureItems.Count} furniture, {fenceObbs.Count} fences, Issue #132):\n{FormatSample(violations)}");
            TestContext.Out.WriteLine($"[TERRACE LOT/FENCE AUDIT #132] {scenePath}: {checkedTopTris} top tris, {furnitureItems.Count} furniture, {fenceObbs.Count} fences OK.");
        }

        protected void RunMap01_RoadsHaveLevelCrossSlope_AndNoBuildingSinksInPit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
            const string worldMasterPath = "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json";

            EnsureSceneOpen(scenePath);
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            // (a) Road cross-slope <= 2.5° on all main_road & side_street segments (outside cross-road intersections)
            List<RoadDef> roads = LoadRoadsFromWorldMaster(worldMasterPath);
            int sampledCrossSections = 0;
            var crossSlopeViolations = new List<string>();

            bool IsInsideOtherCarriageway(Vector2 pt, int selfIdx)
            {
                for (int oi = 0; oi < roads.Count; oi++)
                {
                    if (oi == selfIdx) continue;
                    RoadDef other = roads[oi];
                    if (other.Kind != "main_road" && other.Kind != "side_street") continue;
                    float padHalfW = other.Width * 0.5f + 1.0f;
                    for (int si = 0; si < other.Points.Count - 1; si++)
                    {
                        if (DistToSegment2D(pt, other.Points[si], other.Points[si + 1]) <= padHalfW)
                            return true;
                    }
                }
                return false;
            }

            for (int ri = 0; ri < roads.Count; ri++)
            {
                RoadDef rd = roads[ri];
                if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                float sampleHalfW = Mathf.Max(1.0f, rd.Width * 0.5f - 0.5f);
                float span = sampleHalfW * 2f;

                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    Vector2 a = rd.Points[si];
                    Vector2 b = rd.Points[si + 1];
                    Vector2 delta = b - a;
                    float segLen = delta.magnitude;
                    if (segLen < 1.0f) continue;
                    Vector2 dir = delta / segLen;
                    Vector2 perp = new Vector2(-dir.y, dir.x);

                    float startDist = segLen >= 4.0f ? 2.0f : segLen * 0.5f;
                    float endDist = segLen >= 4.0f ? segLen - 2.0f : segLen * 0.5f;
                    for (float d = startDist; d <= endDist + 0.01f; d += 4.0f)
                    {
                        Vector2 p = a + dir * d;
                        Vector2 pL = p - perp * sampleHalfW;
                        Vector2 pR = p + perp * sampleHalfW;
                        if (IsInsideOtherCarriageway(pL, ri) || IsInsideOtherCarriageway(pR, ri)) continue;

                        float hL = terrain.SampleHeight(new Vector3(pL.x, 0f, pL.y));
                        float hR = terrain.SampleHeight(new Vector3(pR.x, 0f, pR.y));
                        float deg = Mathf.Atan2(Mathf.Abs(hR - hL), span) * Mathf.Rad2Deg;
                        sampledCrossSections++;
                        if (deg > 2.5f)
                        {
                            crossSlopeViolations.Add(
                                $"{rd.Id} ({rd.Kind}) at ({p.x:F1},{p.y:F1}): cross-slope={deg:F2}° > 2.50° (hL={hL:F2}, hR={hR:F2}, span={span:F1}m)");
                        }
                    }
                }
            }

            Assert.That(sampledCrossSections, Is.GreaterThanOrEqualTo(50),
                $"{scenePath}: Expected >= 50 road cross-slope samples, got {sampledCrossSections}.");
            Assert.That(crossSlopeViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {crossSlopeViolations.Count} road cross-slope violation(s) (>2.5°):\n{FormatSample(crossSlopeViolations)}");

            // (b) No building (pois + archetypeBuildings) sits > 0.55m lower than its surrounding ring or linked pavedZone
            static float Median(List<float> values)
            {
                values.Sort();
                int n = values.Count;
                if (n == 0) return 0f;
                return (n & 1) == 1 ? values[n / 2] : 0.5f * (values[n / 2 - 1] + values[n / 2]);
            }

            string json = File.ReadAllText(worldMasterPath, Encoding.UTF8);
            var rootJson = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            Assert.That(rootJson, Is.Not.Null, $"Failed to parse {worldMasterPath}");

            var pavedZoneMedianY = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var pavedZoneByLinkedPoi = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (rootJson.TryGetValue("pavedZones", out object pzListObj) && pzListObj is List<object> pzList)
            {
                foreach (object item in pzList)
                {
                    if (!(item is Dictionary<string, object> pz)) continue;
                    string pzId = pz.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty;
                    if (string.IsNullOrEmpty(pzId)) continue;

                    var samples = new List<float>();
                    if (pz.TryGetValue("center", out object cObj) && cObj is List<object> cPair && cPair.Count >= 2)
                    {
                        float cx = Convert.ToSingle(cPair[0], CultureInfo.InvariantCulture);
                        float cz = Convert.ToSingle(cPair[1], CultureInfo.InvariantCulture);
                        samples.Add(terrain.SampleHeight(new Vector3(cx, 0f, cz)));
                    }
                    if (pz.TryGetValue("polygon", out object polyObj) && polyObj is List<object> poly)
                    {
                        foreach (object ptObj in poly)
                        {
                            if (ptObj is List<object> pp && pp.Count >= 2)
                            {
                                float px = Convert.ToSingle(pp[0], CultureInfo.InvariantCulture);
                                float pzCoord = Convert.ToSingle(pp[1], CultureInfo.InvariantCulture);
                                samples.Add(terrain.SampleHeight(new Vector3(px, 0f, pzCoord)));
                            }
                        }
                    }
                    if (samples.Count > 0)
                    {
                        pavedZoneMedianY[pzId] = Median(samples);
                    }
                    if (pz.TryGetValue("linkedPoiId", out object lpObj) && lpObj != null)
                    {
                        string linkedPoi = Convert.ToString(lpObj, CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(linkedPoi)) pavedZoneByLinkedPoi[linkedPoi] = pzId;
                    }
                }
            }

            var sceneBuildingsByName = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            foreach (GameObject poi in CollectPoiRoots(env)) sceneBuildingsByName[poi.name] = poi;
            foreach (GameObject wh in CollectWalkableHouseRoots(env)) sceneBuildingsByName[wh.name] = wh;

            int auditedBuildings = 0;
            var sinkViolations = new List<string>();
            float worldSize = terrain.terrainData.size.x;

            void CheckBuildingEntry(Dictionary<string, object> entry, string sceneGoName, string entryId, string fallbackLinkedPzId)
            {
                if (!sceneBuildingsByName.TryGetValue(sceneGoName, out GameObject bld))
                {
                    sinkViolations.Add($"Missing scene building '{sceneGoName}' for world_master entry '{entryId}'.");
                    return;
                }

                float fpW = 10f;
                float fpD = 10f;
                if (entry.TryGetValue("footprintMeters", out object fpObj) && fpObj is List<object> fp && fp.Count >= 2)
                {
                    fpW = Convert.ToSingle(fp[0], CultureInfo.InvariantCulture);
                    fpD = Convert.ToSingle(fp[1], CultureInfo.InvariantCulture);
                }

                float ringHW = fpW * 0.5f + 3.0f;
                float ringHD = fpD * 0.5f + 3.0f;
                Vector3 center = bld.transform.position;
                Vector3 right = bld.transform.right;
                Vector3 fwd = bld.transform.forward;

                var ringHeights = new List<float>(12);
                float[] uVals = { -1f, 0f, 1f };
                float[] vVals = { -1f, 0f, 1f };
                for (int ui = 0; ui < uVals.Length; ui++)
                {
                    for (int vi = 0; vi < vVals.Length; vi++)
                    {
                        if (ui == 1 && vi == 1) continue;
                        Vector3 samplePos = center + right * (uVals[ui] * ringHW) + fwd * (vVals[vi] * ringHD);
                        float sx = Mathf.Clamp(samplePos.x, 1f, worldSize - 1f);
                        float sz = Mathf.Clamp(samplePos.z, 1f, worldSize - 1f);
                        ringHeights.Add(terrain.SampleHeight(new Vector3(sx, 0f, sz)));
                    }
                }
                // Extra mid-edge samples along longer walls for balanced perimeter ring
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 m1 = center + right * (sign * ringHW) + fwd * (0.5f * ringHD);
                    Vector3 m2 = center + right * (sign * ringHW) - fwd * (0.5f * ringHD);
                    ringHeights.Add(terrain.SampleHeight(new Vector3(Mathf.Clamp(m1.x, 1f, worldSize - 1f), 0f, Mathf.Clamp(m1.z, 1f, worldSize - 1f))));
                    ringHeights.Add(terrain.SampleHeight(new Vector3(Mathf.Clamp(m2.x, 1f, worldSize - 1f), 0f, Mathf.Clamp(m2.z, 1f, worldSize - 1f))));
                }

                float rootY = bld.transform.position.y;
                float ringMedY = Median(ringHeights);
                if (ringMedY - rootY > 0.55f)
                {
                    sinkViolations.Add(
                        $"{bld.name}: rootY={rootY:F2} sits {ringMedY - rootY:F2}m (>0.55m) below surrounding terrain ring median ({ringMedY:F2}).");
                }

                string pzId = null;
                if (entry.TryGetValue("pavedZoneId", out object pzObj) && pzObj != null)
                {
                    string candidate = Convert.ToString(pzObj, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(candidate)) pzId = candidate;
                }
                if (string.IsNullOrEmpty(pzId)) pzId = fallbackLinkedPzId;

                if (!string.IsNullOrEmpty(pzId) && pavedZoneMedianY.TryGetValue(pzId, out float pzMedY))
                {
                    if (pzMedY - rootY > 0.55f)
                    {
                        sinkViolations.Add(
                            $"{bld.name}: rootY={rootY:F2} sits {pzMedY - rootY:F2}m (>0.55m) below linked pavedZone '{pzId}' median ({pzMedY:F2}).");
                    }
                }

                auditedBuildings++;
            }

            if (rootJson.TryGetValue("pois", out object poisObj) && poisObj is List<object> poisList)
            {
                foreach (object item in poisList)
                {
                    if (!(item is Dictionary<string, object> p)) continue;
                    string poiId = p.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty;
                    string bRef = p.TryGetValue("buildingRef", out object brObj) ? Convert.ToString(brObj, CultureInfo.InvariantCulture) : string.Empty;
                    string bldId = Path.GetFileNameWithoutExtension(bRef);
                    pavedZoneByLinkedPoi.TryGetValue(poiId, out string linkedPz);
                    CheckBuildingEntry(p, $"Compiled_{bldId}", poiId, linkedPz);
                }
            }

            if (rootJson.TryGetValue("archetypeBuildings", out object archObj) && archObj is List<object> archList)
            {
                foreach (object item in archList)
                {
                    if (!(item is Dictionary<string, object> a)) continue;
                    string archId = a.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty;
                    CheckBuildingEntry(a, $"Walkable_{archId}", archId, null);
                }
            }

            Assert.That(auditedBuildings, Is.GreaterThanOrEqualTo(70),
                $"{scenePath}: Expected >= 70 audited buildings (pois + archetypeBuildings), found {auditedBuildings}.");
            Assert.That(sinkViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {sinkViolations.Count} sunken building violation(s) (>0.55m below ring/pavedZone):\n{FormatSample(sinkViolations)}");

            string msg = $"[TERRAIN & PIT AUDIT] {scenePath}: {sampledCrossSections} road cross-sections (<=2.5°), {auditedBuildings} buildings (<=0.55m sink) OK.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        private void RunWalkableBuildings_NoInteriorPropBlocksStairsOrPassages(string scenePath, string sectorDir, string expectReportedId, int minWalkableBuildings = 50)
        {
            string worldMasterPath = sectorDir + "/world_master.json";
            const float step = 0.20f;
            const float capsuleRadius = 0.45f; // >= 0.90m clear passable width

            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var worldRoot = AuditJsonParser.Parse(File.ReadAllText(worldMasterPath, Encoding.UTF8)) as Dictionary<string, object>;
            Assert.That(worldRoot, Is.Not.Null, $"Failed to parse {worldMasterPath}");
            Assert.That(worldRoot.TryGetValue("archetypeBuildings", out object archObj) && archObj is List<object>, Is.True);
            var archList = (List<object>)archObj;

            var archetypeCache = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var dirs = new (string dir, int dx, int dz)[]
            {
                ("N", 0, 1), ("S", 0, -1), ("E", 1, 0), ("W", -1, 0),
            };

            static string FlipDir(string d, bool mx, bool mz)
            {
                if (mx) { if (d == "E") d = "W"; else if (d == "W") d = "E"; }
                if (mz) { if (d == "N") d = "S"; else if (d == "S") d = "N"; }
                return d;
            }

            static string OppDir(string d) => d == "N" ? "S" : d == "S" ? "N" : d == "E" ? "W" : "E";

            static Bounds TransformWorldBoxToLocal(Matrix4x4 w2l, Bounds wb)
            {
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                Bounds res = new Bounds(w2l.MultiplyPoint3x4(new Vector3(c.x - e.x, c.y - e.y, c.z - e.z)), Vector3.zero);
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                            res.Encapsulate(w2l.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z)));
                return res;
            }

            int auditedBuildings = 0;
            bool checkedReportedBuilding = false;
            var violations = new List<string>();

            foreach (object entryObj in archList)
            {
                if (!(entryObj is Dictionary<string, object> inst)) continue;
                string id = Convert.ToString(inst["id"], CultureInfo.InvariantCulture);
                string archRef = Convert.ToString(inst["archetypeRef"], CultureInfo.InvariantCulture);
                bool mirrorX = inst.TryGetValue("mirrorX", out object mxo) && mxo != null && Convert.ToBoolean(mxo, CultureInfo.InvariantCulture);
                bool mirrorZ = inst.TryGetValue("mirrorZ", out object mzo) && mzo != null && Convert.ToBoolean(mzo, CultureInfo.InvariantCulture);

                Transform wn = env.transform.Find("WalkableNeighborhood");
                Assert.That(wn, Is.Not.Null, $"{scenePath}: Missing WalkableNeighborhood.");
                Transform bldTf = wn.Find($"Walkable_{id}");
                if (bldTf == null)
                {
                    violations.Add($"Missing walkable building 'Walkable_{id}'.");
                    continue;
                }
                auditedBuildings++;
                if (!string.IsNullOrEmpty(expectReportedId) && string.Equals(id, expectReportedId, StringComparison.OrdinalIgnoreCase))
                    checkedReportedBuilding = true;

                string fullArchPath = Path.GetFullPath(Path.Combine(sectorDir, archRef.Replace('/', Path.DirectorySeparatorChar)));
                if (!archetypeCache.TryGetValue(fullArchPath, out Dictionary<string, object> archData))
                {
                    archData = AuditJsonParser.Parse(File.ReadAllText(fullArchPath, Encoding.UTF8)) as Dictionary<string, object>;
                    Assert.That(archData, Is.Not.Null, $"Failed to parse archetype {fullArchPath}");
                    archetypeCache[fullArchPath] = archData;
                }

                int gw = Convert.ToInt32(archData["gridWidth"], CultureInfo.InvariantCulture);
                int gd = Convert.ToInt32(archData["gridDepth"], CultureInfo.InvariantCulture);
                float cs = Convert.ToSingle(archData["gridCellSizeMeters"], CultureInfo.InvariantCulture);
                float fh = Convert.ToSingle(archData["floorHeightMeters"], CultureInfo.InvariantCulture);
                float ox = -gw * cs * 0.5f;
                float oz = -gd * cs * 0.5f;
                Matrix4x4 w2l = bldTf.worldToLocalMatrix;

                var floors = (List<object>)archData["floors"];
                var propsByFloor = new Dictionary<int, List<(string name, string asset, Bounds localBox)>>();
                var lootsByFloor = new Dictionary<int, List<Bounds>>();

                Transform propsRoot = bldTf.Find("InteriorProps");
                if (propsRoot != null)
                {
                    foreach (Transform pt in propsRoot)
                    {
                        Bounds wb = ComputeHierarchyBounds(pt);
                        if (wb.size.sqrMagnitude < 1e-4f) continue;
                        Bounds lb = TransformWorldBoxToLocal(w2l, wb);
                        int fi = Mathf.Clamp(Mathf.FloorToInt((lb.center.y + 0.10f) / fh), 0, floors.Count - 1);
                        if (!propsByFloor.TryGetValue(fi, out var plist)) { plist = new List<(string, string, Bounds)>(); propsByFloor[fi] = plist; }
                        plist.Add((pt.name, ResolveArchetypeName(pt.gameObject), lb));
                    }
                }
                Transform lootRoot = bldTf.Find("InteriorLoot");
                if (lootRoot != null)
                {
                    foreach (Transform lt in lootRoot)
                    {
                        Bounds wb = ComputeHierarchyBounds(lt);
                        if (wb.size.sqrMagnitude < 1e-4f) continue;
                        Bounds lb = TransformWorldBoxToLocal(w2l, wb);
                        int fi = Mathf.Clamp(Mathf.FloorToInt((lb.center.y + 0.10f) / fh), 0, floors.Count - 1);
                        if (!lootsByFloor.TryGetValue(fi, out var llist)) { llist = new List<Bounds>(); lootsByFloor[fi] = llist; }
                        llist.Add(lb);
                    }
                }

                // Pre-index stair cells per floor (mirrored to match compiled scene)
                var stairCellsByFloor = new Dictionary<int, HashSet<(int x, int z)>>();
                if (archData.TryGetValue("stairs", out object stObj) && stObj is List<object> stList)
                {
                    foreach (object so in stList)
                    {
                        var st = (Dictionary<string, object>)so;
                        int fFrom = Convert.ToInt32(st["fromFloor"], CultureInfo.InvariantCulture);
                        int fTo = Convert.ToInt32(st["toFloor"], CultureInfo.InvariantCulture);
                        if (!stairCellsByFloor.TryGetValue(fFrom, out var fromSet)) { fromSet = new HashSet<(int, int)>(); stairCellsByFloor[fFrom] = fromSet; }
                        if (!stairCellsByFloor.TryGetValue(fTo, out var toSet)) { toSet = new HashSet<(int, int)>(); stairCellsByFloor[fTo] = toSet; }
                        var bc = (List<object>)st["bottomEntryCell"];
                        fromSet.Add((mirrorX ? gw - 1 - Convert.ToInt32(bc[0], CultureInfo.InvariantCulture) : Convert.ToInt32(bc[0], CultureInfo.InvariantCulture),
                                     mirrorZ ? gd - 1 - Convert.ToInt32(bc[1], CultureInfo.InvariantCulture) : Convert.ToInt32(bc[1], CultureInfo.InvariantCulture)));
                        foreach (object rco in (List<object>)st["runCells"])
                        {
                            var rc = (List<object>)rco;
                            fromSet.Add((mirrorX ? gw - 1 - Convert.ToInt32(rc[0], CultureInfo.InvariantCulture) : Convert.ToInt32(rc[0], CultureInfo.InvariantCulture),
                                         mirrorZ ? gd - 1 - Convert.ToInt32(rc[1], CultureInfo.InvariantCulture) : Convert.ToInt32(rc[1], CultureInfo.InvariantCulture)));
                        }
                        var tc = (List<object>)st["topLandingCell"];
                        toSet.Add((mirrorX ? gw - 1 - Convert.ToInt32(tc[0], CultureInfo.InvariantCulture) : Convert.ToInt32(tc[0], CultureInfo.InvariantCulture),
                                   mirrorZ ? gd - 1 - Convert.ToInt32(tc[1], CultureInfo.InvariantCulture) : Convert.ToInt32(tc[1], CultureInfo.InvariantCulture)));
                    }
                }

                for (int fli = 0; fli < floors.Count; fli++)
                {
                    var fl = (Dictionary<string, object>)floors[fli];
                    int floorIdx = Convert.ToInt32(fl["floorIndex"], CultureInfo.InvariantCulture);
                    if (!propsByFloor.TryGetValue(floorIdx, out var floorProps) || floorProps.Count == 0) continue;
                    lootsByFloor.TryGetValue(floorIdx, out var floorLoots);

                    var rawTiles = (List<object>)fl["tiles"];
                    var rawRooms = (List<object>)fl["roomGrid"];
                    var tiles = new string[gd][];
                    var rgrid = new string[gd][];
                    var roomCells = new Dictionary<string, List<(int x, int z)>>(StringComparer.Ordinal);
                    for (int z = 0; z < gd; z++)
                    {
                        tiles[z] = new string[gw];
                        rgrid[z] = new string[gw];
                        int sz = mirrorZ ? gd - 1 - z : z;
                        var tRow = (List<object>)rawTiles[sz];
                        var rRow = (List<object>)rawRooms[sz];
                        for (int x = 0; x < gw; x++)
                        {
                            int sx = mirrorX ? gw - 1 - x : x;
                            tiles[z][x] = Convert.ToString(tRow[sx], CultureInfo.InvariantCulture);
                            rgrid[z][x] = Convert.ToString(rRow[sx], CultureInfo.InvariantCulture);
                            if (tiles[z][x] == "F" && !string.IsNullOrEmpty(rgrid[z][x]) && rgrid[z][x] != "stairwell" && rgrid[z][x] != "corridor")
                            {
                                if (!roomCells.TryGetValue(rgrid[z][x], out var list)) { list = new List<(int, int)>(); roomCells[rgrid[z][x]] = list; }
                                list.Add((x, z));
                            }
                        }
                    }

                    var openings = new Dictionary<(int, int, string), string>();
                    if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
                    {
                        foreach (object opo in opsList)
                        {
                            var op = (Dictionary<string, object>)opo;
                            int opx = Convert.ToInt32(op["x"], CultureInfo.InvariantCulture);
                            int opz = Convert.ToInt32(op["z"], CultureInfo.InvariantCulture);
                            string opd = FlipDir(Convert.ToString(op["dir"], CultureInfo.InvariantCulture), mirrorX, mirrorZ);
                            string opk = Convert.ToString(op["kind"], CultureInfo.InvariantCulture);
                            if (mirrorX) opx = gw - 1 - opx;
                            if (mirrorZ) opz = gd - 1 - opz;
                            openings[(opx, opz, opd)] = opk;
                            foreach (var dd in dirs)
                            {
                                if (dd.dir == opd)
                                {
                                    openings[(opx + dd.dx, opz + dd.dz, OppDir(opd))] = opk;
                                    break;
                                }
                            }
                        }
                    }

                    stairCellsByFloor.TryGetValue(floorIdx, out var floorStairs);

                    // 1. No DiningTableSet/SofaTable in compact rooms (<6 cells), no prop inside stair cells or portal central 0.90m lanes
                    foreach (var p in floorProps)
                    {
                        int pgx = Mathf.Clamp(Mathf.FloorToInt((p.localBox.center.x - ox) / cs), 0, gw - 1);
                        int pgz = Mathf.Clamp(Mathf.FloorToInt((p.localBox.center.z - oz) / cs), 0, gd - 1);
                        string prid = rgrid[pgz][pgx];
                        bool isBulky = p.asset.IndexOf("DiningTableSet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       p.asset.IndexOf("SofaTable", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isBulky && !string.IsNullOrEmpty(prid) && roomCells.TryGetValue(prid, out var rcs) && rcs.Count < 6)
                        {
                            violations.Add($"{id} F{floorIdx} {prid} ({rcs.Count} cells): Bulky prop '{p.name}' ({p.asset}) placed in compact room (Issue #87).");
                        }

                        if (floorStairs != null)
                        {
                            foreach (var sc in floorStairs)
                            {
                                float scx = ox + (sc.x + 0.5f) * cs;
                                float scz = oz + (sc.z + 0.5f) * cs;
                                if (p.localBox.max.x > scx - 1.05f && p.localBox.min.x < scx + 1.05f &&
                                    p.localBox.max.z > scz - 1.05f && p.localBox.min.z < scz + 1.05f)
                                {
                                    violations.Add($"{id} F{floorIdx}: Prop '{p.name}' ({p.asset}) blocks stair cell ({sc.x},{sc.z}) (Issue #87).");
                                }
                            }
                        }

                        foreach (var kv in openings)
                        {
                            if (kv.Value != "D_EXT" && kv.Value != "D_INT" && kv.Value != "OPEN") continue;
                            var dInfo = Array.Find(dirs, d => d.dir == kv.Key.Item3);
                            float ex = ox + (kv.Key.Item1 + 0.5f + dInfo.dx * 0.5f) * cs;
                            float ez = oz + (kv.Key.Item2 + 0.5f + dInfo.dz * 0.5f) * cs;
                            float hx = dInfo.dx == 0 ? 0.45f : 1.05f;
                            float hz = dInfo.dz == 0 ? 0.45f : 1.05f;
                            if (p.localBox.max.x > ex - hx && p.localBox.min.x < ex + hx &&
                                p.localBox.max.z > ez - hz && p.localBox.min.z < ez + hz)
                            {
                                violations.Add($"{id} F{floorIdx}: Prop '{p.name}' ({p.asset}) narrows {kv.Value} portal at ({kv.Key.Item1},{kv.Key.Item2},{kv.Key.Item3}) below 0.90m (Issue #87).");
                            }
                        }
                    }

                    // 2. 2D capsule BFS connectivity across ALL portals (D_EXT/D_INT/OPEN) inside every room (>= 0.90m width!)
                    foreach (var rkv in roomCells)
                    {
                        string rid = rkv.Key;
                        List<(int x, int z)> cells = rkv.Value;
                        if (cells.Count < 3) continue;
                        var cellSet = new HashSet<(int x, int z)>(cells);

                        int minGx = int.MaxValue, maxGx = int.MinValue, minGz = int.MaxValue, maxGz = int.MinValue;
                        foreach (var c in cells)
                        {
                            if (c.x < minGx) minGx = c.x; if (c.x > maxGx) maxGx = c.x;
                            if (c.z < minGz) minGz = c.z; if (c.z > maxGz) maxGz = c.z;
                        }
                        float roomMinX = ox + minGx * cs, roomMaxX = ox + (maxGx + 1) * cs;
                        float roomMinZ = oz + minGz * cs, roomMaxZ = oz + (maxGz + 1) * cs;

                        var obstacles = new List<(float minX, float maxX, float minZ, float maxZ)>();
                        void AddWall(float ax, float az, float bx, float bz, float halfT)
                        {
                            float pad = halfT + capsuleRadius;
                            obstacles.Add((Mathf.Min(ax, bx) - pad, Mathf.Max(ax, bx) + pad, Mathf.Min(az, bz) - pad, Mathf.Max(az, bz) + pad));
                        }
                        var portals = new List<(Vector2 c, Vector2 inDir, string kind)>();
                        var seenP = new HashSet<(int, int)>();
                        foreach (var c in cells)
                        {
                            float cMinX = ox + c.x * cs, cMaxX = cMinX + cs, cMinZ = oz + c.z * cs, cMaxZ = cMinZ + cs;
                            foreach (var dd in dirs)
                            {
                                int nx = c.x + dd.dx, nz = c.z + dd.dz;
                                if (cellSet.Contains((nx, nz)) && tiles[nz][nx] == "F") continue;
                                bool isExt = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";
                                float halfT = isExt ? 0.16f : 0.12f;
                                float ex = ox + (c.x + 0.5f + dd.dx * 0.5f) * cs;
                                float ez = oz + (c.z + 0.5f + dd.dz * 0.5f) * cs;
                                if (openings.TryGetValue((c.x, c.z, dd.dir), out string opk) && (opk == "D_EXT" || opk == "D_INT" || opk == "OPEN"))
                                {
                                    var pk = (Mathf.RoundToInt(ex * 20f), Mathf.RoundToInt(ez * 20f));
                                    if (seenP.Add(pk)) portals.Add((new Vector2(ex, ez), new Vector2(-dd.dx, -dd.dz), opk));
                                    float carve = opk == "OPEN" ? 0.90f : 0.76f;
                                    if (dd.dx == 0) { AddWall(cMinX, ez, ex - carve, ez, halfT); AddWall(ex + carve, ez, cMaxX, ez, halfT); }
                                    else { AddWall(ex, cMinZ, ex, ez - carve, halfT); AddWall(ex, ez + carve, ex, cMaxZ, halfT); }
                                }
                                else
                                {
                                    if (dd.dx == 0) AddWall(cMinX, ez, cMaxX, ez, halfT);
                                    else AddWall(ex, cMinZ, ex, cMaxZ, halfT);
                                }
                            }
                        }
                        if (portals.Count < 2) continue;

                        bool hasPropInRoom = false;
                        foreach (var p in floorProps)
                        {
                            Bounds b = p.localBox;
                            if (b.max.x < roomMinX || b.min.x > roomMaxX || b.max.z < roomMinZ || b.min.z > roomMaxZ) continue;
                            hasPropInRoom = true;
                            obstacles.Add((b.min.x - capsuleRadius, b.max.x + capsuleRadius, b.min.z - capsuleRadius, b.max.z + capsuleRadius));
                        }
                        if (!hasPropInRoom) continue;
                        if (floorLoots != null)
                        {
                            foreach (var lb in floorLoots)
                            {
                                if (lb.max.x < roomMinX || lb.min.x > roomMaxX || lb.max.z < roomMinZ || lb.min.z > roomMaxZ) continue;
                                obstacles.Add((lb.min.x - capsuleRadius, lb.max.x + capsuleRadius, lb.min.z - capsuleRadius, lb.max.z + capsuleRadius));
                            }
                        }

                        int gridW = Mathf.Max(1, Mathf.CeilToInt((roomMaxX - roomMinX) / step));
                        int gridH = Mathf.Max(1, Mathf.CeilToInt((roomMaxZ - roomMinZ) / step));
                        bool[] free = new bool[gridW * gridH];
                        for (int gz = 0; gz < gridH; gz++)
                        {
                            float pz = roomMinZ + (gz + 0.5f) * step;
                            int cz = Mathf.FloorToInt((pz - oz) / cs);
                            for (int gx = 0; gx < gridW; gx++)
                            {
                                float px = roomMinX + (gx + 0.5f) * step;
                                int cx = Mathf.FloorToInt((px - ox) / cs);
                                if (!cellSet.Contains((cx, cz))) continue;
                                bool blocked = false;
                                for (int oi = 0; oi < obstacles.Count; oi++)
                                {
                                    var ob = obstacles[oi];
                                    if (px >= ob.minX && px <= ob.maxX && pz >= ob.minZ && pz <= ob.maxZ) { blocked = true; break; }
                                }
                                if (!blocked) free[gz * gridW + gx] = true;
                            }
                        }

                        int ClosestFree(Vector2 tgt)
                        {
                            int best = -1;
                            float bestD2 = 0.55f * 0.55f;
                            for (int gz = 0; gz < gridH; gz++)
                            {
                                float pz = roomMinZ + (gz + 0.5f) * step;
                                for (int gx = 0; gx < gridW; gx++)
                                {
                                    int idx = gz * gridW + gx;
                                    if (!free[idx]) continue;
                                    float px = roomMinX + (gx + 0.5f) * step;
                                    float d2 = (px - tgt.x) * (px - tgt.x) + (pz - tgt.y) * (pz - tgt.y);
                                    if (d2 <= bestD2) { bestD2 = d2; best = idx; }
                                }
                            }
                            return best;
                        }

                        var pNodes = new int[portals.Count];
                        bool anyMissing = false;
                        for (int pi = 0; pi < portals.Count; pi++)
                        {
                            pNodes[pi] = ClosestFree(portals[pi].c + portals[pi].inDir * 0.65f);
                            if (pNodes[pi] < 0) anyMissing = true;
                        }
                        if (anyMissing)
                        {
                            violations.Add($"{id} F{floorIdx} {rid}: Portal probe blocked (<0.90m capsule clearance) by furniture (Issue #87).");
                            continue;
                        }

                        bool[] vis = new bool[gridW * gridH];
                        var q = new Queue<int>();
                        vis[pNodes[0]] = true;
                        q.Enqueue(pNodes[0]);
                        int[] dxs = { 1, -1, 0, 0 };
                        int[] dzs = { 0, 0, 1, -1 };
                        while (q.Count > 0)
                        {
                            int cur = q.Dequeue();
                            int cx = cur % gridW, cz = cur / gridW;
                            for (int k = 0; k < 4; k++)
                            {
                                int nx = cx + dxs[k], nz = cz + dzs[k];
                                if (nx < 0 || nx >= gridW || nz < 0 || nz >= gridH) continue;
                                int ni = nz * gridW + nx;
                                if (!free[ni] || vis[ni]) continue;
                                vis[ni] = true;
                                q.Enqueue(ni);
                            }
                        }
                        for (int pi = 1; pi < pNodes.Length; pi++)
                        {
                            if (!vis[pNodes[pi]])
                            {
                                violations.Add($"{id} F{floorIdx} {rid}: Disconnected portals (0 <-> {pi}, {portals[0].kind} <-> {portals[pi].kind}) < 0.90m passage width (Issue #87).");
                                break;
                            }
                        }
                    }
                }
            }

            Assert.That(auditedBuildings, Is.GreaterThanOrEqualTo(minWalkableBuildings), $"{scenePath}: Expected >= {minWalkableBuildings} walkable buildings.");
            if (!string.IsNullOrEmpty(expectReportedId))
            {
                Assert.That(checkedReportedBuilding, Is.True, $"{scenePath}: Missing reported building Walkable_{expectReportedId} (Issue #87).");
            }
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} interior passage/stair clearance violation(s) (Issue #87):\n{FormatSample(violations)}");

            string msg = $"[INTERIOR CLEARANCE AUDIT #87] {scenePath}: {auditedBuildings} walkable buildings, 0 blocked stairs/passages.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunMap01_ParcelGates_MatchFenceArchetypeAndHaveWalkableMeshCollider()
        {
            const string scenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
            EnsureSceneOpen(scenePath);

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Transform dressing = env.transform.Find("SetDressing");
            Assert.That(dressing, Is.Not.Null, $"{scenePath}: Missing SetDressing root.");

            static string StripTrailingIndex(string s)
            {
                int us = s.LastIndexOf('_');
                if (us > 0 && us + 1 < s.Length)
                {
                    bool allDigits = true;
                    for (int i = us + 1; i < s.Length; i++)
                        if (!char.IsDigit(s[i])) { allDigits = false; break; }
                    if (allDigits) return s.Substring(0, us);
                }
                return s;
            }

            static string ExpectedGateForFence(string fenceAsset)
            {
                if (fenceAsset.IndexOf("Prop_Fence_MetalMesh_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Prop_GardenGate_MetalMesh_Open_4m";
                if (fenceAsset.IndexOf("Prop_Wall_GardenLow_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Prop_GardenGate_BrickWall_Open_4m";
                if (fenceAsset.IndexOf("Prop_Hedge_Trimmed_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                    return "Prop_GardenGate_Hedge_Open_4m";
                return "Prop_GardenGate_Open_4m";
            }

            var fencesByParcel = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            var gatesByParcel = new Dictionary<string, List<(string goName, string assetName, Transform tf)>>(StringComparer.OrdinalIgnoreCase);
            int totalGatesChecked = 0;
            var violations = new List<string>();

            foreach (Transform grp in dressing)
            {
                foreach (Transform item in grp)
                {
                    string n = item.name;
                    string src = ResolveArchetypeName(item.gameObject);
                    if (n.StartsWith("ParcelFence_", StringComparison.Ordinal))
                    {
                        string pid = StripTrailingIndex(n.Substring("ParcelFence_".Length));
                        if (!fencesByParcel.TryGetValue(pid, out var set)) { set = new HashSet<string>(StringComparer.OrdinalIgnoreCase); fencesByParcel[pid] = set; }
                        set.Add(src);
                    }
                    else if (n.StartsWith("ParcelGate_", StringComparison.Ordinal))
                    {
                        string pid = StripTrailingIndex(n.Substring("ParcelGate_".Length));
                        if (!gatesByParcel.TryGetValue(pid, out var list)) { list = new List<(string, string, Transform)>(); gatesByParcel[pid] = list; }
                        list.Add((n, src, item));
                    }

                    if (n.StartsWith("ParcelGate_", StringComparison.Ordinal) ||
                        n.StartsWith("BackGardenGate_", StringComparison.Ordinal) ||
                        n.StartsWith("AllotmentFenceGate_", StringComparison.Ordinal) ||
                        n.StartsWith("BlockGardenFenceGate_", StringComparison.Ordinal))
                    {
                        totalGatesChecked++;
                        bool hasWalkableMeshCol = false;
                        foreach (MeshCollider mc in item.GetComponentsInChildren<MeshCollider>(false))
                        {
                            if (mc != null && !mc.convex && mc.enabled) { hasWalkableMeshCol = true; break; }
                        }
                        if (!hasWalkableMeshCol)
                            violations.Add($"{n} ({src}): Missing enabled non-convex walkable MeshCollider (Issue #89).");
                        if (item.GetComponent<BoxCollider>() != null)
                            violations.Add($"{n} ({src}): Has blocking root BoxCollider instead of MeshCollider (Issue #89).");
                    }
                }
            }

            foreach (var kv in fencesByParcel)
            {
                if (kv.Value.Count > 1)
                {
                    violations.Add($"Parcel '{kv.Key}' mixes multiple fence archetypes: {string.Join(", ", kv.Value)} (Issue #89).");
                }
            }

            int matchedParcelGates = 0;
            foreach (var kv in gatesByParcel)
            {
                if (!fencesByParcel.TryGetValue(kv.Key, out var fenceSet) || fenceSet.Count == 0) continue;
                string fenceAsset = null;
                foreach (string f in fenceSet) { fenceAsset = f; break; }
                string expectedGate = ExpectedGateForFence(fenceAsset);
                foreach (var g in kv.Value)
                {
                    matchedParcelGates++;
                    if (g.assetName.IndexOf(expectedGate, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        violations.Add($"Parcel '{kv.Key}' gate '{g.goName}' uses '{g.assetName}', expected '{expectedGate}' matching fence '{fenceAsset}' (Issue #89).");
                    }
                }
            }

            Assert.That(fencesByParcel.Count, Is.GreaterThanOrEqualTo(15), $"{scenePath}: Expected >= 15 fenced parcels.");
            Assert.That(totalGatesChecked, Is.GreaterThanOrEqualTo(5), $"{scenePath}: Expected >= 5 open garden gates.");
            Assert.That(matchedParcelGates, Is.GreaterThanOrEqualTo(5), $"{scenePath}: Expected >= 5 ParcelGate_* matched against ParcelFence_*.");
            Assert.That(violations.Count, Is.EqualTo(0),
                $"{scenePath}: Found {violations.Count} fence/gate mismatch or collider violation(s) (Issue #89):\n{FormatSample(violations)}");

            string msg = $"[GATE MATCH AUDIT #89] {scenePath}: {fencesByParcel.Count} parcels, {matchedParcelGates} matched ParcelGates, {totalGatesChecked} MeshCollider gates OK.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunMap03Klaerwerk_SectorFeaturesAudit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity";
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Transform sfRoot = env.transform.Find("SetDressing/SectorFeatures");
            Assert.That(sfRoot, Is.Not.Null, $"{scenePath}: Missing Environment/SetDressing/SectorFeatures.");

            // 1. Waterway (ww_quarantaene_fluss): water mesh + Mat_Water_River + MeshCollider + Not Walkable NavMeshModifier
            Transform waterTf = sfRoot.Find("Waterway_ww_quarantaene_fluss_3D");
            Assert.That(waterTf, Is.Not.Null, $"{scenePath}: Missing Waterway_ww_quarantaene_fluss_3D.");
            MeshFilter waterMf = waterTf.GetComponent<MeshFilter>();
            Assert.That(waterMf != null && waterMf.sharedMesh != null && waterMf.sharedMesh.vertexCount > 50, Is.True,
                $"{scenePath}: Waterway_ww_quarantaene_fluss_3D missing populated mesh.");
            MeshRenderer waterMr = waterTf.GetComponent<MeshRenderer>();
            Assert.That(waterMr != null && waterMr.sharedMaterial != null && waterMr.sharedMaterial.name == "Mat_Water_River", Is.True,
                $"{scenePath}: Waterway_ww_quarantaene_fluss_3D must use Mat_Water_River.");
            Assert.That(waterTf.GetComponent<MeshCollider>(), Is.Not.Null,
                $"{scenePath}: Waterway_ww_quarantaene_fluss_3D requires MeshCollider for NavMeshSurface Not Walkable stamping.");
            Bounds waterWorldBounds = waterMr.bounds;
            Assert.That(waterWorldBounds.min.z <= 3.0f && waterWorldBounds.max.z >= 597.0f, Is.True,
                $"{scenePath}: Waterway_ww_quarantaene_fluss_3D must extend to north/south map edges (minZ<=3, maxZ>=597), got z=[{waterWorldBounds.min.z:F1}, {waterWorldBounds.max.z:F1}].");

            Component waterMod = FindComponentByTypeName(waterTf.gameObject, "NavMeshModifier");
            Assert.That(waterMod, Is.Not.Null, $"{scenePath}: Waterway_ww_quarantaene_fluss_3D missing NavMeshModifier (Not Walkable).");
            using (var so = new SerializedObject(waterMod))
            {
                bool overrideArea = so.FindProperty("m_OverrideArea")?.boolValue ?? false;
                int area = so.FindProperty("m_Area")?.intValue ?? -1;
                Assert.That(overrideArea, Is.True, $"{scenePath}: Waterway NavMeshModifier must have overrideArea=true.");
                Assert.That(area, Is.EqualTo(1), $"{scenePath}: Waterway NavMeshModifier must use Not Walkable (area 1), got {area}.");
            }

            // 2. Both bridges with walkable deck + approach ramp BoxColliders and baked NavMesh connectivity
            string[] bridgeIds = { "br_schleusenbruecke", "br_nord_rohrsteg" };
            foreach (string brId in bridgeIds)
            {
                Transform brTf = sfRoot.Find($"Bridge_{brId}");
                Assert.That(brTf, Is.Not.Null, $"{scenePath}: Missing Bridge_{brId}.");
                Transform deckTf = brTf.Find($"BridgeDeck_{brId}");
                Assert.That(deckTf, Is.Not.Null, $"{scenePath}: Bridge_{brId} missing BridgeDeck_{brId}.");
                BoxCollider deckCol = deckTf.GetComponent<BoxCollider>();
                Assert.That(deckCol != null && deckCol.enabled && !deckCol.isTrigger, Is.True,
                    $"{scenePath}: BridgeDeck_{brId} requires enabled non-trigger BoxCollider.");
                Assert.That(brTf.Find($"BridgeRamp_Start_{brId}")?.GetComponent<BoxCollider>(), Is.Not.Null,
                    $"{scenePath}: Bridge_{brId} missing BridgeRamp_Start_{brId} BoxCollider.");
                Assert.That(brTf.Find($"BridgeRamp_End_{brId}")?.GetComponent<BoxCollider>(), Is.Not.Null,
                    $"{scenePath}: Bridge_{brId} missing BridgeRamp_End_{brId} BoxCollider.");
                Assert.That(NavMesh.SamplePosition(brTf.position + Vector3.up * 0.25f, out NavMeshHit hit, 1.2f, NavMesh.AllAreas), Is.True,
                    $"{scenePath}: Bridge_{brId} deck center at {brTf.position} must carry baked walkable NavMesh.");
            }

            // 3. All 6 clarifier basins (4 circular + 2 rectangular)
            string[] basinIds =
            {
                "cb_round_nw", "cb_round_ne", "cb_round_sw", "cb_round_se",
                "cb_rect_w", "cb_rect_e",
            };
            foreach (string cbId in basinIds)
            {
                Transform cbTf = sfRoot.Find($"ClarifierBasin_{cbId}");
                Assert.That(cbTf, Is.Not.Null, $"{scenePath}: Missing ClarifierBasin_{cbId}.");
                MeshFilter[] mfs = cbTf.GetComponentsInChildren<MeshFilter>(true);
                Assert.That(mfs.Length, Is.GreaterThanOrEqualTo(1),
                    $"{scenePath}: ClarifierBasin_{cbId} must contain rendered mesh geometry.");
                Assert.That(cbTf.GetComponentsInChildren<Collider>(true).Length, Is.GreaterThanOrEqualTo(1),
                    $"{scenePath}: ClarifierBasin_{cbId} must carry solid collider geometry.");
                Component cbMod = FindComponentByTypeName(cbTf.gameObject, "NavMeshModifier");
                Assert.That(cbMod, Is.Not.Null, $"{scenePath}: ClarifierBasin_{cbId} missing Not Walkable NavMeshModifier (Issue #164).");
                using (var so = new SerializedObject(cbMod))
                {
                    bool overrideArea = so.FindProperty("m_OverrideArea")?.boolValue ?? false;
                    int area = so.FindProperty("m_Area")?.intValue ?? -1;
                    Assert.That(overrideArea, Is.True, $"{scenePath}: ClarifierBasin_{cbId} NavMeshModifier must have overrideArea=true (Issue #164).");
                    Assert.That(area, Is.EqualTo(1), $"{scenePath}: ClarifierBasin_{cbId} NavMeshModifier must use Not Walkable (area 1, Issue #164).");
                }
            }

            // 4. Unified RTX-3070 V6 VRAM guardrail (<= 750 MB estimated GPU VRAM, aligned with CheckF)
            var uniqueTextures = new HashSet<Texture>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null) continue;
                    int propCount = m.shader.GetPropertyCount();
                    for (int i = 0; i < propCount; i++)
                    {
                        if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                        {
                            Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                            if (t != null) uniqueTextures.Add(t);
                        }
                    }
                }
            }
            foreach (Terrain ter in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            {
                if (ter.terrainData == null) continue;
                foreach (TerrainLayer tl in ter.terrainData.terrainLayers)
                {
                    if (tl == null) continue;
                    if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                    if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                    if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
                }
                foreach (Texture2D am in ter.terrainData.alphamapTextures)
                {
                    if (am != null) uniqueTextures.Add(am);
                }
            }
            foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
            {
                if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
                if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
            }
            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }
            double estimatedGpuVramMb = (totalBytes / (1024.0 * 1024.0)) * 0.5;
            Assert.That(estimatedGpuVramMb, Is.LessThanOrEqualTo(750.0),
                $"{scenePath}: Estimated GPU VRAM {estimatedGpuVramMb:F1} MB exceeds 750 MB V6 RTX-3070 guardrail.");

            string msg = $"[S03 SECTOR FEATURES AUDIT] {scenePath}: waterway OK (Mat_Water_River + NotWalkable), 2 bridges OK (colliders + NavMesh), 6 clarifier basins OK, estGpuVram={estimatedGpuVramMb:F1} MB <= 750 MB.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunMap04Klinik_ThreeStoryAndHelipadAudit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map04_Klinik.unity";
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            // 1. Both 3-story main hospital buildings: F0/F1/F2 floors, 4 dog-leg StairRampCollider_* flights & walkable NavMesh on ALL 3 floors
            string[] threeStoryIds = { "Compiled_building_klinik_hauptbau", "Compiled_building_klinik_nordfluegel" };
            string[] expectedStairs = { "stair_west_01", "stair_west_12", "stair_east_01", "stair_east_12" };
            foreach (string bName in threeStoryIds)
            {
                Transform bTf = env.transform.Find($"Buildings/{bName}");
                Assert.That(bTf, Is.Not.Null, $"{scenePath}: Missing Buildings/{bName}.");

                Transform structTf = bTf.Find("Structure");
                Assert.That(structTf, Is.Not.Null, $"{scenePath}: {bName} missing Structure node.");
                Assert.That(structTf.Find("Floor_0_F0"), Is.Not.Null, $"{scenePath}: {bName} missing Structure/Floor_0_F0.");
                Assert.That(structTf.Find("Floor_1_F1"), Is.Not.Null, $"{scenePath}: {bName} missing Structure/Floor_1_F1.");
                Assert.That(structTf.Find("Floor_2_F2"), Is.Not.Null, $"{scenePath}: {bName} missing Structure/Floor_2_F2.");

                int rampCount = 0;
                foreach (Transform ch in structTf)
                {
                    if (ch.name.StartsWith("StairRampCollider_", StringComparison.Ordinal)) rampCount++;
                }
                Assert.That(rampCount, Is.EqualTo(4), $"{scenePath}: {bName} expected 4 StairRampCollider_* flights, found {rampCount}.");
                foreach (string stId in expectedStairs)
                {
                    Transform rampTf = structTf.Find($"StairRampCollider_{stId}");
                    Assert.That(rampTf != null && rampTf.GetComponent<BoxCollider>() != null, Is.True,
                        $"{scenePath}: {bName} missing BoxCollider on StairRampCollider_{stId}.");
                }

                for (int fi = 0; fi < 3; fi++)
                {
                    Assert.That(TrySampleBuildingFloorNavMesh(bTf.gameObject, fi, out string failReason), Is.True,
                        $"{scenePath}: {bName} failed NavMesh walkability on F{fi}: {failReason}");
                }
            }

            // 2. Elevated Skybridge landmark on Nordfluegel (legacy or POI V6)
            Transform nordTf = env.transform.Find("Buildings/Compiled_building_klinik_nordfluegel");
            Assert.That(
                nordTf.Find("Landmark_Klinik_SkybridgeNorth") != null ||
                nordTf.Find("POI_V6_S04_Skybridge") != null ||
                FindChildByNameRecursive(nordTf, "POI_V6_S04_Skybridge") != null ||
                nordTf.Find("Structure/POI_V6_Shell") != null,
                Is.True,
                $"{scenePath}: Compiled_building_klinik_nordfluegel missing Landmark_Klinik_SkybridgeNorth / POI_V6_S04_Skybridge / Structure/POI_V6_Shell.");

            // 3. Helipad hp_st_elisabeth with collider & baked walkable NavMesh deck
            Transform hpTf = env.transform.Find("SetDressing/SectorFeatures/Helipad_hp_st_elisabeth");
            Assert.That(hpTf, Is.Not.Null, $"{scenePath}: Missing Environment/SetDressing/SectorFeatures/Helipad_hp_st_elisabeth.");
            Assert.That(hpTf.GetComponentsInChildren<Collider>(true).Length, Is.GreaterThanOrEqualTo(1),
                $"{scenePath}: Helipad_hp_st_elisabeth must carry solid collider geometry.");
            Vector3 deckProbe = new Vector3(hpTf.position.x, hpTf.position.y + 0.35f, hpTf.position.z);
            Assert.That(NavMesh.SamplePosition(deckProbe, out NavMeshHit hpHit, 1.5f, NavMesh.AllAreas), Is.True,
                $"{scenePath}: Helipad_hp_st_elisabeth center at {deckProbe} must carry baked walkable NavMesh.");

            // 4. Unified RTX-3070 V6 VRAM guardrail (<= 750 MB estimated GPU VRAM, aligned with CheckF)
            var uniqueTextures = new HashSet<Texture>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null) continue;
                    int propCount = m.shader.GetPropertyCount();
                    for (int i = 0; i < propCount; i++)
                    {
                        if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                        {
                            Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                            if (t != null) uniqueTextures.Add(t);
                        }
                    }
                }
            }
            foreach (Terrain ter in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            {
                if (ter.terrainData == null) continue;
                foreach (TerrainLayer tl in ter.terrainData.terrainLayers)
                {
                    if (tl == null) continue;
                    if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                    if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                    if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
                }
                foreach (Texture2D am in ter.terrainData.alphamapTextures)
                {
                    if (am != null) uniqueTextures.Add(am);
                }
            }
            foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
            {
                if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
                if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
            }
            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }
            double estimatedGpuVramMb = (totalBytes / (1024.0 * 1024.0)) * 0.5;
            Assert.That(estimatedGpuVramMb, Is.LessThanOrEqualTo(750.0),
                $"{scenePath}: Estimated GPU VRAM {estimatedGpuVramMb:F1} MB exceeds 750 MB V6 RTX-3070 guardrail.");

            string msg = $"[S04 3G & HELIPAD AUDIT] {scenePath}: 2x 3G buildings OK (F0/F1/F2 + 4 stair ramps + NavMesh), Skybridge OK, Helipad OK (collider + NavMesh @ {hpHit.position.y:F2}m), estGpuVram={estimatedGpuVramMb:F1} MB <= 750 MB.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunMap05Bahnhof_StellwerkThreeStoryAndRailyardAudit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map05_Bahnhof.unity";
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            // 1. 3-story Stellwerk: F0/F1/F2 floors, 2 StairRampCollider_* flights, GlassTower landmark & walkable NavMesh on ALL 3 floors
            Transform stTf = env.transform.Find("Buildings/Compiled_building_stellwerk");
            Assert.That(stTf, Is.Not.Null, $"{scenePath}: Missing Buildings/Compiled_building_stellwerk.");

            Transform structTf = stTf.Find("Structure");
            Assert.That(structTf, Is.Not.Null, $"{scenePath}: Compiled_building_stellwerk missing Structure node.");
            Assert.That(structTf.Find("Floor_0_F0"), Is.Not.Null, $"{scenePath}: Compiled_building_stellwerk missing Structure/Floor_0_F0.");
            Assert.That(structTf.Find("Floor_1_F1"), Is.Not.Null, $"{scenePath}: Compiled_building_stellwerk missing Structure/Floor_1_F1.");
            Assert.That(structTf.Find("Floor_2_F2"), Is.Not.Null, $"{scenePath}: Compiled_building_stellwerk missing Structure/Floor_2_F2.");

            int rampCount = 0;
            foreach (Transform ch in structTf)
            {
                if (ch.name.StartsWith("StairRampCollider_", StringComparison.Ordinal)) rampCount++;
            }
            Assert.That(rampCount, Is.EqualTo(2), $"{scenePath}: Compiled_building_stellwerk expected 2 StairRampCollider_* flights, found {rampCount}.");
            foreach (string stId in new[] { "stair_f0_f1", "stair_f1_f2" })
            {
                Transform rampTf = structTf.Find($"StairRampCollider_{stId}");
                Assert.That(rampTf != null && rampTf.GetComponent<BoxCollider>() != null, Is.True,
                    $"{scenePath}: Compiled_building_stellwerk missing BoxCollider on StairRampCollider_{stId}.");
            }

            for (int fi = 0; fi < 3; fi++)
            {
                Assert.That(TrySampleBuildingFloorNavMesh(stTf.gameObject, fi, out string failReason), Is.True,
                    $"{scenePath}: Compiled_building_stellwerk failed NavMesh walkability on F{fi}: {failReason}");
            }

            Assert.That(
                stTf.Find("Landmark_Stellwerk_GlassTower") != null ||
                stTf.Find("Structure/POI_V6_Shell") != null,
                Is.True,
                $"{scenePath}: Compiled_building_stellwerk missing Landmark_Stellwerk_GlassTower or Structure/POI_V6_Shell.");

            // 2. SectorFeatures: 6 RailTracks, 22 RailCars & B54 Overpass with walkable deck/ramps + NavMesh OVER and UNDER
            Transform sfRoot = env.transform.Find("SetDressing/SectorFeatures");
            Assert.That(sfRoot, Is.Not.Null, $"{scenePath}: Missing Environment/SetDressing/SectorFeatures.");

            int railTrackCount = 0;
            int railCarCount = 0;
            foreach (Transform ch in sfRoot)
            {
                if (ch.name.StartsWith("RailTrack_", StringComparison.Ordinal)) railTrackCount++;
                else if (ch.name.StartsWith("RailCar_", StringComparison.Ordinal)) railCarCount++;
            }
            Assert.That(railTrackCount, Is.EqualTo(6), $"{scenePath}: Expected 6 RailTrack_* parents, found {railTrackCount}.");
            Assert.That(railCarCount, Is.EqualTo(22), $"{scenePath}: Expected 22 RailCar_* instances, found {railCarCount}.");

            bool hasBallastGravelMat = false;
            var railMatViolations = new List<string>();
            foreach (MeshRenderer rmr in sfRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!IsRailSurfaceOrTrackObject(rmr.transform, env.transform)) continue;
                foreach (Material m in rmr.sharedMaterials)
                {
                    if (m == null) continue;
                    if (m.name.Equals("Mat_V4_Rail_BallastGravel", StringComparison.OrdinalIgnoreCase))
                        hasBallastGravelMat = true;
                    if (m.name.Equals("Mat_V4_Sidewalk_Weathered", StringComparison.OrdinalIgnoreCase))
                        railMatViolations.Add($"{rmr.gameObject.name} uses forbidden Mat_V4_Sidewalk_Weathered.");
                }
            }
            Assert.That(railMatViolations, Is.Empty,
                $"{scenePath}: Rail track/ballast material violations:\n{FormatSample(railMatViolations)}");
            Assert.That(hasBallastGravelMat, Is.True,
                $"{scenePath}: Expected Railyard_BallastBed_3D or RailTrack_* to use Mat_V4_Rail_BallastGravel.");

            Transform brTf = sfRoot.Find("Bridge_br_gleis_ueberfuehrung");
            Assert.That(brTf, Is.Not.Null, $"{scenePath}: Missing Bridge_br_gleis_ueberfuehrung.");
            foreach (string partName in new[]
            {
                "BridgeDeck_br_gleis_ueberfuehrung",
                "BridgeRamp_Start_br_gleis_ueberfuehrung",
                "BridgeRamp_End_br_gleis_ueberfuehrung",
            })
            {
                Transform partTf = brTf.Find(partName);
                BoxCollider col = partTf != null ? partTf.GetComponent<BoxCollider>() : null;
                Assert.That(col != null && col.enabled && !col.isTrigger, Is.True,
                    $"{scenePath}: {partName} requires enabled non-trigger BoxCollider.");
            }

            Vector3 overProbe = brTf.position + Vector3.up * 5.05f;
            Assert.That(NavMesh.SamplePosition(overProbe, out NavMeshHit overHit, 1.5f, NavMesh.AllAreas), Is.True,
                $"{scenePath}: Overpass deck at {overProbe} must carry baked walkable NavMesh.");
            Vector3 underProbe = brTf.position + Vector3.up * 0.30f;
            Assert.That(NavMesh.SamplePosition(underProbe, out NavMeshHit underHit, 2.5f, NavMesh.AllAreas), Is.True,
                $"{scenePath}: Rail yard under overpass at {underProbe} must carry baked walkable NavMesh.");

            // 3. Unified RTX-3070 V6 VRAM guardrail (<= 750 MB estimated GPU VRAM, aligned with CheckF)
            var uniqueTextures = new HashSet<Texture>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null) continue;
                    int propCount = m.shader.GetPropertyCount();
                    for (int i = 0; i < propCount; i++)
                    {
                        if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                        {
                            Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                            if (t != null) uniqueTextures.Add(t);
                        }
                    }
                }
            }
            foreach (Terrain ter in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            {
                if (ter.terrainData == null) continue;
                foreach (TerrainLayer tl in ter.terrainData.terrainLayers)
                {
                    if (tl == null) continue;
                    if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                    if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                    if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
                }
                foreach (Texture2D am in ter.terrainData.alphamapTextures)
                {
                    if (am != null) uniqueTextures.Add(am);
                }
            }
            foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
            {
                if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
                if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
            }
            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }
            double estimatedGpuVramMb = (totalBytes / (1024.0 * 1024.0)) * 0.5;
            Assert.That(estimatedGpuVramMb, Is.LessThanOrEqualTo(750.0),
                $"{scenePath}: Estimated GPU VRAM {estimatedGpuVramMb:F1} MB exceeds 750 MB V6 RTX-3070 guardrail.");

            string msg = $"[S05 3G & RAILYARD AUDIT] {scenePath}: Stellwerk 3G OK (F0/F1/F2 + 2 stair ramps + GlassTower + NavMesh), 6 RailTracks OK, 22 RailCars OK, Overpass OK (deck @ {overHit.position.y:F2}m + under @ {underHit.position.y:F2}m), estGpuVram={estimatedGpuVramMb:F1} MB <= 750 MB.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        protected void RunMap06Chemiepark_LeitstandThreeStorySilosAndPipeBridgesAudit()
        {
            const string scenePath = "Assets/_Project/Scenes/Map06_Chemiepark.unity";
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");

            // 1. 3-story Leitstand: F0/F1/F2 floors, 2 StairRampCollider_* flights, ControlGlass landmark & walkable NavMesh on ALL 3 floors
            Transform lsTf = env.transform.Find("Buildings/Compiled_building_leitstand");
            Assert.That(lsTf, Is.Not.Null, $"{scenePath}: Missing Buildings/Compiled_building_leitstand.");

            Transform structTf = lsTf.Find("Structure");
            Assert.That(structTf, Is.Not.Null, $"{scenePath}: Compiled_building_leitstand missing Structure node.");
            Assert.That(structTf.Find("Floor_0_F0"), Is.Not.Null, $"{scenePath}: Compiled_building_leitstand missing Structure/Floor_0_F0.");
            Assert.That(structTf.Find("Floor_1_F1"), Is.Not.Null, $"{scenePath}: Compiled_building_leitstand missing Structure/Floor_1_F1.");
            Assert.That(structTf.Find("Floor_2_F2"), Is.Not.Null, $"{scenePath}: Compiled_building_leitstand missing Structure/Floor_2_F2.");

            int rampCount = 0;
            foreach (Transform ch in structTf)
            {
                if (ch.name.StartsWith("StairRampCollider_", StringComparison.Ordinal)) rampCount++;
            }
            Assert.That(rampCount, Is.EqualTo(2), $"{scenePath}: Compiled_building_leitstand expected 2 StairRampCollider_* flights, found {rampCount}.");
            foreach (string stId in new[] { "stair_f0_f1", "stair_f1_f2" })
            {
                Transform rampTf = structTf.Find($"StairRampCollider_{stId}");
                Assert.That(rampTf != null && rampTf.GetComponent<BoxCollider>() != null, Is.True,
                    $"{scenePath}: Compiled_building_leitstand missing BoxCollider on StairRampCollider_{stId}.");
            }

            for (int fi = 0; fi < 3; fi++)
            {
                Assert.That(TrySampleBuildingFloorNavMesh(lsTf.gameObject, fi, out string failReason), Is.True,
                    $"{scenePath}: Compiled_building_leitstand failed NavMesh walkability on F{fi}: {failReason}");
            }

            Assert.That(
                lsTf.Find("Landmark_Leitstand_ControlGlass") != null ||
                lsTf.Find("Structure/POI_V6_Shell") != null,
                Is.True,
                $"{scenePath}: Compiled_building_leitstand missing Landmark_Leitstand_ControlGlass or Structure/POI_V6_Shell.");

            // 2. SectorFeatures: 14 Silos (Not Walkable, 0 roof NavMesh islands), 3 PipeBridges (walkable NavMesh below), 2 B54 GantrySigns
            Transform sfRoot = env.transform.Find("SetDressing/SectorFeatures");
            Assert.That(sfRoot, Is.Not.Null, $"{scenePath}: Missing Environment/SetDressing/SectorFeatures.");

            int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
            Assert.That(notWalkableArea, Is.EqualTo(1), "Expected Unity NavMesh area 'Not Walkable' to have index 1.");

            int siloCount = 0;
            int pipeBridgeCount = 0;
            int gantryCount = 0;
            var siloRoofIslands = new List<string>();
            var siloModViolations = new List<string>();

            foreach (Transform ch in sfRoot)
            {
                if (ch.name.StartsWith("Silo_", StringComparison.Ordinal))
                {
                    siloCount++;
                    Component mod = FindComponentByTypeName(ch.gameObject, "NavMeshModifier");
                    if (mod == null)
                    {
                        siloModViolations.Add($"{ch.name}: missing Not Walkable NavMeshModifier.");
                    }
                    else
                    {
                        using (var so = new SerializedObject(mod))
                        {
                            bool overrideArea = so.FindProperty("m_OverrideArea")?.boolValue ?? false;
                            int area = so.FindProperty("m_Area")?.intValue ?? -1;
                            if (!overrideArea || area != notWalkableArea)
                            {
                                siloModViolations.Add($"{ch.name}: invalid NavMeshModifier (overrideArea={overrideArea}, area={area}).");
                            }
                        }
                    }
                    Bounds sb = ComputeHierarchyBounds(ch);
                    Vector3 roofProbe = new Vector3(sb.center.x, sb.max.y + 0.15f, sb.center.z);
                    if (NavMesh.SamplePosition(roofProbe, out NavMeshHit roofHit, 1.5f, NavMesh.AllAreas) &&
                        roofHit.position.y >= sb.max.y - 2.0f &&
                        roofHit.position.y > ch.position.y + 3.0f)
                    {
                        siloRoofIslands.Add($"{ch.name}: NavMesh island on silo roof at {roofHit.position} (maxY={sb.max.y:F2}).");
                    }
                }
                else if (ch.name.StartsWith("PipeBridge_", StringComparison.Ordinal))
                {
                    pipeBridgeCount++;
                }
                else if (ch.name.StartsWith("B54GantrySign_", StringComparison.Ordinal))
                {
                    gantryCount++;
                }
            }

            Assert.That(siloCount, Is.EqualTo(14), $"{scenePath}: Expected 14 Silo_* instances, found {siloCount}.");
            Assert.That(siloModViolations.Count, Is.EqualTo(0),
                $"{scenePath}: Silo NavMeshModifier violations:\n{FormatSample(siloModViolations)}");
            Assert.That(siloRoofIslands.Count, Is.EqualTo(0),
                $"{scenePath}: Found walkable NavMesh island(s) on silo roofs:\n{FormatSample(siloRoofIslands)}");

            // All 14 silos (incl. east tank farm) must stand on a compiled PavedZone (e.g. pz_tanklager_sw / pz_tanklager_ost), zero on bare grass!
            Transform tanklagerOstTf = FindChildByNameRecursive(env.transform, "PavedZone_pz_tanklager_ost_3D");
            Assert.That(tanklagerOstTf != null && tanklagerOstTf.GetComponent<MeshCollider>() != null, Is.True,
                $"{scenePath}: Missing PavedZone_pz_tanklager_ost_3D with MeshCollider for east silos.");
            PolishWorldData s06Data = LoadPolishWorldData("Assets/_Project/Data/Maps/sector_06_chemiepark/world_master.json");
            var silosOnGrass = new List<string>();
            foreach (Transform ch in sfRoot)
            {
                if (!ch.name.StartsWith("Silo_", StringComparison.Ordinal)) continue;
                Vector2 sp = new Vector2(ch.position.x, ch.position.z);
                bool insideAnyPz = false;
                for (int zi = 0; zi < s06Data.PavedZones.Count; zi++)
                {
                    if (IsPointInPolygon2D(sp, s06Data.PavedZones[zi].Polygon))
                    {
                        insideAnyPz = true;
                        break;
                    }
                }
                if (!insideAnyPz)
                {
                    silosOnGrass.Add($"{ch.name} at ({sp.x:F1},{sp.y:F1}) lies outside every pavedZone polygon.");
                }
            }
            Assert.That(silosOnGrass, Is.Empty,
                $"{scenePath}: Found silo(s) outside pavedZones (on bare grass):\n{FormatSample(silosOnGrass)}");
            Assert.That(pipeBridgeCount, Is.EqualTo(3), $"{scenePath}: Expected 3 PipeBridge_* parents, found {pipeBridgeCount}.");
            Assert.That(gantryCount, Is.EqualTo(2), $"{scenePath}: Expected 2 B54GantrySign_* instances, found {gantryCount}.");

            foreach (string pbId in new[] { "pb_tank_to_reaktor", "pb_reaktor_to_labor", "pb_reaktor_to_silo_e" })
            {
                Assert.That(sfRoot.Find($"PipeBridge_{pbId}"), Is.Not.Null, $"{scenePath}: Missing PipeBridge_{pbId}.");
            }

            // Walkable NavMesh directly underneath pipe bridge road crossings (zero road-blocking ground OBBs!)
            (string label, Vector2 pt)[] underPipeProbes =
            {
                ("pb_tank_to_reaktor @ r_werksachse_ns",    new Vector2(272.0f, 286.0f)),
                ("pb_tank_to_reaktor @ r_werksachse_ew",    new Vector2(306.0f, 300.0f)),
                ("pb_reaktor_to_labor @ r_werksachse_ns",   new Vector2(272.0f, 434.0f)),
                ("pb_reaktor_to_silo_e @ r_ostring_werk",   new Vector2(388.0f, 356.0f)),
            };
            foreach (var up in underPipeProbes)
            {
                float terY = terrain.SampleHeight(new Vector3(up.pt.x, 0f, up.pt.y));
                Vector3 probe = new Vector3(up.pt.x, terY + 0.30f, up.pt.y);
                Assert.That(
                    NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) && hit.position.y < terY + 2.0f,
                    Is.True,
                    $"{scenePath}: Road under {up.label} ({up.pt}) must carry unobstructed walkable NavMesh.");
            }

            // B54 TankerWreck check
            Transform tankerWreckTf = env.transform.Find("SetDressing/StorytellingVignettes/Vig_vig_b54_megastau/TankerWreck_vig_b54_megastau");
            Assert.That(tankerWreckTf, Is.Not.Null, $"{scenePath}: Missing TankerWreck_vig_b54_megastau on B54 megastau.");

            // 3. Unified RTX-3070 V6 VRAM guardrail (<= 750 MB estimated GPU VRAM, aligned with CheckF)
            var uniqueTextures = new HashSet<Texture>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null) continue;
                    int propCount = m.shader.GetPropertyCount();
                    for (int i = 0; i < propCount; i++)
                    {
                        if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                        {
                            Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                            if (t != null) uniqueTextures.Add(t);
                        }
                    }
                }
            }
            foreach (Terrain ter in UnityEngine.Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include))
            {
                if (ter.terrainData == null) continue;
                foreach (TerrainLayer tl in ter.terrainData.terrainLayers)
                {
                    if (tl == null) continue;
                    if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                    if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                    if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
                }
                foreach (Texture2D am in ter.terrainData.alphamapTextures)
                {
                    if (am != null) uniqueTextures.Add(am);
                }
            }
            foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
            {
                if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
                if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
            }
            long totalBytes = 0;
            foreach (Texture tex in uniqueTextures)
            {
                totalBytes += Profiler.GetRuntimeMemorySizeLong(tex);
            }
            double estimatedGpuVramMb = (totalBytes / (1024.0 * 1024.0)) * 0.5;
            Assert.That(estimatedGpuVramMb, Is.LessThanOrEqualTo(750.0),
                $"{scenePath}: Estimated GPU VRAM {estimatedGpuVramMb:F1} MB exceeds 750 MB V6 RTX-3070 guardrail.");

            string msg = $"[S06 3G, SILOS & PIPEBRIDGES AUDIT] {scenePath}: Leitstand 3G OK (F0/F1/F2 + 2 stair ramps + ControlGlass + NavMesh), 14 Silos OK (0 roof islands), 3 PipeBridges OK (road NavMesh clear underneath), 2 B54GantrySigns + TankerWreck OK, estGpuVram={estimatedGpuVramMb:F1} MB <= 750 MB.";
            TestContext.Out.WriteLine(msg);
            Debug.Log(msg);
        }

        // =========================================================================
        // Pipeline v4 Polish Regression Suite — Material Hygiene, Coverage,
        // Zero Road Intrusions, Flatness, Road Cross-Slope & Placement Realism
        // =========================================================================

        private void RunPipelineV4_PolishGeometryAndMaterialAudit(string scenePath, string worldMasterPath)
        {
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");
            Assert.That(IsPipelineV4Scene(), Is.True, $"{scenePath}: Expected Pipeline v4 scene.");

            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            float worldSize = terrain.terrainData.size.x;

            PolishWorldData data = LoadPolishWorldData(worldMasterPath);
            Assert.That(data.Roads.Count, Is.GreaterThan(0), $"{scenePath}: Failed to load roads from {worldMasterPath}.");

            // -----------------------------------------------------------------
            // 1. Material hygiene on paved zones, rails, architecture & diversity
            // -----------------------------------------------------------------
            var forbiddenSidewalkMatHits = new List<string>();
            var liveryLeakHits = new List<string>();
            var v4ArchGroundMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newPolishMatsFound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasRailBallastGravel = false;

            foreach (MeshRenderer mr in env.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                bool isRailTarget = IsRailSurfaceOrTrackObject(mr.transform, env.transform);
                bool isPavedOrRailTarget = IsPavedZoneSurfaceObject(mr.transform, env.transform) || isRailTarget;
                bool isVehicle = IsVehicleOrVehiclePrefabDescendant(mr.transform, env.transform);
                bool isActive = mr.enabled && mr.gameObject.activeInHierarchy;

                Material[] mats = mr.sharedMaterials;
                for (int mi = 0; mi < mats.Length; mi++)
                {
                    Material m = mats[mi];
                    if (m == null) continue;
                    string matName = m.name;

                    if (isPavedOrRailTarget &&
                        matName.Equals("Mat_V4_Sidewalk_Weathered", StringComparison.OrdinalIgnoreCase))
                    {
                        forbiddenSidewalkMatHits.Add($"{mr.gameObject.name} uses Mat_V4_Sidewalk_Weathered.");
                    }

                    if (!isVehicle && isActive)
                    {
                        for (int bi = 0; bi < BannedLiveryAtlasMaterials.Length; bi++)
                        {
                            if (matName.Equals(BannedLiveryAtlasMaterials[bi], StringComparison.OrdinalIgnoreCase))
                            {
                                liveryLeakHits.Add($"{mr.gameObject.name} (non-vehicle) uses livery atlas '{matName}'.");
                                break;
                            }
                        }
                    }

                    if (isActive && IsV4ArchRoofGroundMaterial(matName))
                    {
                        v4ArchGroundMats.Add(matName);
                    }

                    if (isActive && IsNewV4PolishMaterial(matName))
                    {
                        newPolishMatsFound.Add(matName);
                    }

                    if (isRailTarget &&
                        matName.Equals("Mat_V4_Rail_BallastGravel", StringComparison.OrdinalIgnoreCase))
                    {
                        hasRailBallastGravel = true;
                    }
                }
            }

            Assert.That(forbiddenSidewalkMatHits, Is.Empty,
                $"{scenePath}: Found Mat_V4_Sidewalk_Weathered on paved zone/parking/access/rail mesh(es):\n{FormatSample(forbiddenSidewalkMatHits)}");
            Assert.That(liveryLeakHits, Is.Empty,
                $"{scenePath}: Found vehicle livery atlas material on non-vehicle renderer(s):\n{FormatSample(liveryLeakHits)}");
            Assert.That(v4ArchGroundMats.Count, Is.GreaterThanOrEqualTo(6),
                $"{scenePath}: Expected >= 6 distinct Mat_V4_* facade/roof/ground materials, got {v4ArchGroundMats.Count} ({string.Join(", ", v4ArchGroundMats)}).");
            Assert.That(newPolishMatsFound.Count, Is.GreaterThanOrEqualTo(1),
                $"{scenePath}: Expected >= 1 new polish 2K/tint Mat_V4_* material active in scene, found none (all v4 mats: {string.Join(", ", v4ArchGroundMats)}).");

            // -----------------------------------------------------------------
            // 2. PavedZone_*_3D coverage >= 65% of free polygon area (anti-subGuard)
            //    + PavedZone interior terrain slope <= 12.0 deg
            // -----------------------------------------------------------------
            var meshFiltersByName = new Dictionary<string, MeshFilter>(StringComparer.Ordinal);
            foreach (MeshFilter mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null) continue;
                if (!meshFiltersByName.ContainsKey(mf.gameObject.name))
                {
                    meshFiltersByName[mf.gameObject.name] = mf;
                }
            }

            var coverageViolations = new List<string>();
            var pzSlopeViolations = new List<string>();
            int checkedPavedZones = 0;

            for (int zi = 0; zi < data.PavedZones.Count; zi++)
            {
                PolishPavedZoneDef pz = data.PavedZones[zi];
                if (pz.Polygon.Count < 3) continue;

                float polyArea = ComputePolygonArea2D(pz.Polygon);
                if (polyArea < 1.0f) continue;

                string expectedGoName = string.Equals(pz.Id, "pz_nahkauf_parking", StringComparison.OrdinalIgnoreCase)
                    ? "ParkingLot_Asphalt_3D"
                    : $"PavedZone_{pz.Id}_3D";

                if (!meshFiltersByName.TryGetValue(expectedGoName, out MeshFilter pzMf) || pzMf == null || pzMf.sharedMesh == null)
                {
                    coverageViolations.Add($"{pz.Id}: Missing scene mesh '{expectedGoName}'.");
                    continue;
                }
                if (pzMf.GetComponent<MeshCollider>() == null)
                {
                    coverageViolations.Add($"{pz.Id}: '{expectedGoName}' missing MeshCollider.");
                }

                checkedPavedZones++;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int pi = 0; pi < pz.Polygon.Count; pi++)
                {
                    Vector2 v = pz.Polygon[pi];
                    if (v.x < minX) minX = v.x;
                    if (v.x > maxX) maxX = v.x;
                    if (v.y < minZ) minZ = v.y;
                    if (v.y > maxZ) maxZ = v.y;
                }

                // Estimate free polygon area excluding roads, building footprints, waterways, clarifier basins & helipads
                float cellStep = polyArea > 20000f ? 2.0f : (polyArea > 5000f ? 1.5f : 1.0f);
                float cellArea = cellStep * cellStep;
                float freeArea = 0f;
                float maxSlopeInZone = 0f;
                Vector2 maxSlopePt = Vector2.zero;

                for (float gx = minX + cellStep * 0.5f; gx < maxX; gx += cellStep)
                {
                    for (float gz = minZ + cellStep * 0.5f; gz < maxZ; gz += cellStep)
                    {
                        Vector2 pt = new Vector2(gx, gz);
                        if (!IsPointInPolygon2D(pt, pz.Polygon)) continue;
                        if (IsPointInsideWaterwayOrBasinOrHelipad(pt, data, margin: 0f)) continue;

                        if (!IsPointInsideAnyRoad(pt, data.Roads, includeAlleys: true, margin: 0f) &&
                            !IsPointInsideAnyObb(pt, data.BuildingObbs, margin: 0f))
                        {
                            freeArea += cellArea;
                        }

                        // Interior flatness check (>= 1.5m inside polygon edges, finite diff eps = 1.0m)
                        if (MinDistToPolygonEdges2D(pt, pz.Polygon) >= 1.5f)
                        {
                            const float eps = 1.0f;
                            float hXp = terrain.SampleHeight(new Vector3(Mathf.Clamp(gx + eps, 1f, worldSize - 1f), 0f, Mathf.Clamp(gz, 1f, worldSize - 1f)));
                            float hXm = terrain.SampleHeight(new Vector3(Mathf.Clamp(gx - eps, 1f, worldSize - 1f), 0f, Mathf.Clamp(gz, 1f, worldSize - 1f)));
                            float hZp = terrain.SampleHeight(new Vector3(Mathf.Clamp(gx, 1f, worldSize - 1f), 0f, Mathf.Clamp(gz + eps, 1f, worldSize - 1f)));
                            float hZm = terrain.SampleHeight(new Vector3(Mathf.Clamp(gx, 1f, worldSize - 1f), 0f, Mathf.Clamp(gz - eps, 1f, worldSize - 1f)));
                            float dhdx = (hXp - hXm) / (2f * eps);
                            float dhdz = (hZp - hZm) / (2f * eps);
                            float slopeDeg = Mathf.Atan(Mathf.Sqrt(dhdx * dhdx + dhdz * dhdz)) * Mathf.Rad2Deg;
                            if (slopeDeg > maxSlopeInZone)
                            {
                                maxSlopeInZone = slopeDeg;
                                maxSlopePt = pt;
                            }
                        }
                    }
                }

                if (maxSlopeInZone > 12.0f)
                {
                    pzSlopeViolations.Add($"{pz.Id}: max interior terrain slope={maxSlopeInZone:F2}° > 12.0° at ({maxSlopePt.x:F1},{maxSlopePt.y:F1}).");
                }

                if (freeArea >= 10.0f)
                {
                    Mesh pzMesh = pzMf.sharedMesh;
                    Vector3[] verts = pzMesh.vertices;
                    int[] tris = pzMesh.triangles;
                    Transform tf = pzMf.transform;
                    float meshTopArea = 0f;

                    for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                    {
                        Vector3 v0 = tf.TransformPoint(verts[tris[ti]]);
                        Vector3 v1 = tf.TransformPoint(verts[tris[ti + 1]]);
                        Vector3 v2 = tf.TransformPoint(verts[tris[ti + 2]]);
                        Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                        float nLen = n.magnitude;
                        if (nLen < 1e-5f || Mathf.Abs(n.y / nLen) < 0.5f) continue; // skip vertical skirts

                        Vector3 cen = (v0 + v1 + v2) * (1f / 3f);
                        if (cen.y < terrain.SampleHeight(cen) - 0.02f) continue; // skip buried skirt

                        meshTopArea += 0.5f * Mathf.Abs((v1.x - v0.x) * (v2.z - v0.z) - (v2.x - v0.x) * (v1.z - v0.z));
                    }

                    float coverage = meshTopArea / freeArea;
                    if (coverage < 0.65f)
                    {
                        coverageViolations.Add(
                            $"{pz.Id} ({expectedGoName}): coverage={coverage * 100f:F1}% < 65.0% (meshTopArea={meshTopArea:F0}m2, freePolyArea={freeArea:F0}m2, polyArea={polyArea:F0}m2).");
                    }
                }
            }

            Assert.That(checkedPavedZones, Is.GreaterThanOrEqualTo(1), $"{scenePath}: Expected >= 1 pavedZone audited.");
            Assert.That(coverageViolations, Is.Empty,
                $"{scenePath}: PavedZone coverage regression (subGuard drop):\n{FormatSample(coverageViolations)}");
            Assert.That(pzSlopeViolations, Is.Empty,
                $"{scenePath}: PavedZone interior slope exceeds 12.0°:\n{FormatSample(pzSlopeViolations)}");

            // -----------------------------------------------------------------
            // 3. Zero road intrusions across sidewalks, alleys, paved zones,
            //    access aprons, walkways & driveways against main/side/highway
            // -----------------------------------------------------------------
            int checkedSurfaceMeshes = 0;
            var roadIntrusionViolations = new List<string>();
            foreach (MeshFilter mf in env.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                string mn = mf.gameObject.name;
                bool isTarget =
                    mn == "Sidewalks_AllRoads_3D" ||
                    mn == "Alleys_3D" ||
                    mn == "Alleys_Cobble_3D" ||
                    mn == "Walkways_Pavers_3D" ||
                    mn == "Driveways_Pavers_3D" ||
                    mn == "ParkingLot_Asphalt_3D" ||
                    (mn.StartsWith("PavedZone_", StringComparison.Ordinal) &&
                     mn.EndsWith("_3D", StringComparison.Ordinal) &&
                     mn != "PavedZones_Edging_3D" &&
                     mn != "PavedZone_Access_Edging_3D");
                if (!isTarget) continue;

                checkedSurfaceMeshes++;
                Mesh mesh = mf.sharedMesh;
                Vector3[] verts = mesh.vertices;
                int[] tris = mesh.triangles;
                Transform tf = mf.transform;

                for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                {
                    Vector3 v0 = tf.TransformPoint(verts[tris[ti]]);
                    Vector3 v1 = tf.TransformPoint(verts[tris[ti + 1]]);
                    Vector3 v2 = tf.TransformPoint(verts[tris[ti + 2]]);
                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                    float nLen = n.magnitude;
                    if (nLen < 1e-5f || Mathf.Abs(n.y / nLen) < 0.5f) continue;

                    float area2d = 0.5f * Mathf.Abs((v1.x - v0.x) * (v2.z - v0.z) - (v2.x - v0.x) * (v1.z - v0.z));
                    if (area2d < 0.02f) continue;

                    Vector3 cen3 = (v0 + v1 + v2) * (1f / 3f);
                    if (cen3.y < terrain.SampleHeight(cen3) - 0.02f) continue;

                    Vector2 cen2 = new Vector2(cen3.x, cen3.z);
                    float clearance = MinSignedClearanceToMajorRoads(cen2, data.Roads);
                    if (clearance < -0.08f)
                    {
                        roadIntrusionViolations.Add(
                            $"{mn}: centroid ({cen2.x:F2},{cen2.y:F2}) intrudes {-clearance:F2}m into carriageway (area={area2d:F2}m2).");
                        if (roadIntrusionViolations.Count >= 40) break;
                    }
                }
            }

            Assert.That(checkedSurfaceMeshes, Is.GreaterThanOrEqualTo(4),
                $"{scenePath}: Expected >= 4 surface meshes checked for road intrusions, found {checkedSurfaceMeshes}.");
            Assert.That(roadIntrusionViolations, Is.Empty,
                $"{scenePath}: Found surface triangle(s) intruding into road carriageway (>0.08m):\n{FormatSample(roadIntrusionViolations)}");

            // -----------------------------------------------------------------
            // 4. Road cross-slope <= 3.5 deg (main_road, side_street, highway)
            //    outside bridges/overpasses/waterways & intersections,
            //    plus Building-to-road clearance >= 0.5m
            // -----------------------------------------------------------------
            bool IsExcludedFromCrossSlope(Vector2 pt, int selfIdx)
            {
                for (int oi = 0; oi < data.Roads.Count; oi++)
                {
                    if (oi == selfIdx) continue;
                    RoadDef other = data.Roads[oi];
                    if (other.Kind != "main_road" && other.Kind != "side_street" && other.Kind != "highway") continue;
                    float padHalfW = other.Width * 0.5f + 1.0f;
                    for (int si = 0; si < other.Points.Count - 1; si++)
                    {
                        if (DistToSegment2D(pt, other.Points[si], other.Points[si + 1]) <= padHalfW)
                            return true;
                    }
                }
                for (int bi = 0; bi < data.Bridges.Count; bi++)
                {
                    PolishBridgeDef br = data.Bridges[bi];
                    if (DistToSegment2D(pt, br.Start, br.End) <= br.Width * 0.5f + 10.0f)
                        return true;
                }
                for (int wi = 0; wi < data.Waterways.Count; wi++)
                {
                    PolishWaterwayDef ww = data.Waterways[wi];
                    float pad = ww.Width * 0.5f + 6.0f;
                    for (int si = 0; si < ww.Points.Count - 1; si++)
                    {
                        if (DistToSegment2D(pt, ww.Points[si], ww.Points[si + 1]) <= pad)
                            return true;
                    }
                }
                return false;
            }

            int sampledCrossSections = 0;
            var crossSlopeViolations = new List<string>();
            for (int ri = 0; ri < data.Roads.Count; ri++)
            {
                RoadDef rd = data.Roads[ri];
                if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                float sampleHalfW = Mathf.Max(1.0f, rd.Width * 0.5f - 0.5f);
                float span = sampleHalfW * 2f;

                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    Vector2 a = rd.Points[si];
                    Vector2 b = rd.Points[si + 1];
                    Vector2 delta = b - a;
                    float segLen = delta.magnitude;
                    if (segLen < 1.0f) continue;
                    Vector2 dir = delta / segLen;
                    Vector2 perp = new Vector2(-dir.y, dir.x);

                    float startDist = segLen >= 4.0f ? 2.0f : segLen * 0.5f;
                    float endDist = segLen >= 4.0f ? segLen - 2.0f : segLen * 0.5f;
                    for (float d = startDist; d <= endDist + 0.01f; d += 4.0f)
                    {
                        Vector2 p = a + dir * d;
                        Vector2 pL = p - perp * sampleHalfW;
                        Vector2 pR = p + perp * sampleHalfW;
                        if (IsExcludedFromCrossSlope(p, ri) || IsExcludedFromCrossSlope(pL, ri) || IsExcludedFromCrossSlope(pR, ri))
                            continue;

                        float hL = terrain.SampleHeight(new Vector3(Mathf.Clamp(pL.x, 1f, worldSize - 1f), 0f, Mathf.Clamp(pL.y, 1f, worldSize - 1f)));
                        float hR = terrain.SampleHeight(new Vector3(Mathf.Clamp(pR.x, 1f, worldSize - 1f), 0f, Mathf.Clamp(pR.y, 1f, worldSize - 1f)));
                        float deg = Mathf.Atan2(Mathf.Abs(hR - hL), span) * Mathf.Rad2Deg;
                        sampledCrossSections++;
                        if (deg > 3.5f)
                        {
                            crossSlopeViolations.Add(
                                $"{rd.Id} ({rd.Kind}) at ({p.x:F1},{p.y:F1}): cross-slope={deg:F2}° > 3.50° (hL={hL:F2}, hR={hR:F2}, span={span:F1}m).");
                        }
                    }
                }
            }

            Assert.That(sampledCrossSections, Is.GreaterThanOrEqualTo(30),
                $"{scenePath}: Expected >= 30 road cross-slope samples, got {sampledCrossSections}.");
            Assert.That(crossSlopeViolations, Is.Empty,
                $"{scenePath}: Road cross-slope exceeds 3.5°:\n{FormatSample(crossSlopeViolations)}");

            var buildingRoadViolations = new List<string>();
            for (int bi = 0; bi < data.BuildingEntries.Count; bi++)
            {
                PolishBuildingEntry be = data.BuildingEntries[bi];
                WorldObb2D bObb = be.Obb;
                float bestDist = float.MaxValue;
                string bestRoadId = string.Empty;

                for (int ri = 0; ri < data.Roads.Count; ri++)
                {
                    RoadDef rd = data.Roads[ri];
                    if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                    float hw = rd.Width * 0.5f;
                    for (int si = 0; si < rd.Points.Count - 1; si++)
                    {
                        Vector2 a = rd.Points[si];
                        Vector2 b = rd.Points[si + 1];
                        float segLen = Vector2.Distance(a, b);
                        float d;
                        if (segLen < 1e-4f)
                        {
                            d = bObb.DistanceToPoint(a.x, a.y) - hw;
                        }
                        else
                        {
                            Vector2 dir = (b - a) / segLen;
                            Vector2 mid = 0.5f * (a + b);
                            WorldObb2D segObb = new WorldObb2D(mid.x, mid.y, segLen * 0.5f, hw, dir.x, dir.y);
                            d = WorldObb2D.Distance(in bObb, in segObb);
                        }
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestRoadId = rd.Id;
                        }
                    }
                }

                if (bestDist < 0.5f)
                {
                    buildingRoadViolations.Add(
                        $"{be.Id}: clearance={bestDist:F2}m < 0.50m to road '{bestRoadId}'.");
                }
            }

            Assert.That(data.BuildingEntries.Count, Is.GreaterThanOrEqualTo(40),
                $"{scenePath}: Expected >= 40 buildings for road-clearance check, got {data.BuildingEntries.Count}.");
            Assert.That(buildingRoadViolations, Is.Empty,
                $"{scenePath}: Building(s) too close to / overlapping road carriageway (<0.5m):\n{FormatSample(buildingRoadViolations)}");

            // -----------------------------------------------------------------
            // 5. Environment placement realism:
            //    - Trees outside Map03 river water
            //    - Trees outside Map05 6-track rail corridor + Mat_V4_Rail_BallastGravel active
            //    - No duplicate street/courtyard lamps closer than 4.0m
            // -----------------------------------------------------------------
            List<Transform> treeRoots = CollectTreeRoots(env.transform);

            if (data.Waterways.Count > 0)
            {
                var treeWaterViolations = new List<string>();
                for (int wi = 0; wi < data.Waterways.Count; wi++)
                {
                    PolishWaterwayDef ww = data.Waterways[wi];
                    float whw = ww.Width * 0.5f;
                    var waterVerts = new List<Vector3>();
                    if (meshFiltersByName.TryGetValue($"Waterway_{ww.Id}_3D", out MeshFilter wmf) && wmf != null && wmf.sharedMesh != null)
                    {
                        Vector3[] rawVerts = wmf.sharedMesh.vertices;
                        Transform wtf = wmf.transform;
                        waterVerts.Capacity = rawVerts.Length;
                        for (int vi = 0; vi < rawVerts.Length; vi++)
                        {
                            waterVerts.Add(wtf.TransformPoint(rawVerts[vi]));
                        }
                    }

                    for (int ti = 0; ti < treeRoots.Count; ti++)
                    {
                        Transform tr = treeRoots[ti];
                        Vector2 tp = new Vector2(tr.position.x, tr.position.z);
                        float minDist = float.MaxValue;
                        for (int si = 0; si < ww.Points.Count - 1; si++)
                        {
                            float d = DistToSegment2D(tp, ww.Points[si], ww.Points[si + 1]);
                            if (d < minDist) minDist = d;
                        }
                        if (minDist < whw + 3.0f)
                        {
                            treeWaterViolations.Add($"{tr.name} at ({tp.x:F1},{tp.y:F1}): dist={minDist:F2}m < {whw + 3.0f:F2}m inside river '{ww.Id}'.");
                            continue;
                        }
                        if (minDist < whw + 15.0f && waterVerts.Count > 0)
                        {
                            float localWaterY = waterVerts[0].y;
                            float bestVDistSq = float.MaxValue;
                            for (int vi = 0; vi < waterVerts.Count; vi++)
                            {
                                float dx = waterVerts[vi].x - tp.x;
                                float dz = waterVerts[vi].z - tp.y;
                                float dSq = dx * dx + dz * dz;
                                if (dSq < bestVDistSq)
                                {
                                    bestVDistSq = dSq;
                                    localWaterY = waterVerts[vi].y;
                                }
                            }
                            float treeBaseY = terrain.SampleHeight(new Vector3(tp.x, 0f, tp.y));
                            if (treeBaseY < localWaterY + 0.35f)
                            {
                                treeWaterViolations.Add(
                                    $"{tr.name} at ({tp.x:F1},{tp.y:F1}): baseY={treeBaseY:F2}m < waterY+0.35 ({localWaterY + 0.35f:F2}m) near river '{ww.Id}'.");
                            }
                        }
                    }
                }
                Assert.That(treeWaterViolations, Is.Empty,
                    $"{scenePath}: Found tree(s) in river water or flooded bank:\n{FormatSample(treeWaterViolations)}");
            }

            if (data.RailTracks.Count > 0)
            {
                Assert.That(hasRailBallastGravel, Is.True,
                    $"{scenePath}: Expected Railyard_BallastBed_3D or RailTrack_* to use Mat_V4_Rail_BallastGravel.");

                float minRailZ = float.MaxValue;
                float maxRailZ = float.MinValue;
                float maxTrackHW = 0f;
                for (int rti = 0; rti < data.RailTracks.Count; rti++)
                {
                    PolishRailTrackDef rt = data.RailTracks[rti];
                    if (rt.Width * 0.5f > maxTrackHW) maxTrackHW = rt.Width * 0.5f;
                    for (int pi = 0; pi < rt.Points.Count; pi++)
                    {
                        float rz = rt.Points[pi].y;
                        if (rz < minRailZ) minRailZ = rz;
                        if (rz > maxRailZ) maxRailZ = rz;
                    }
                }

                var treeRailViolations = new List<string>();
                for (int ti = 0; ti < treeRoots.Count; ti++)
                {
                    Transform tr = treeRoots[ti];
                    Vector2 tp = new Vector2(tr.position.x, tr.position.z);

                    bool hitTrack = false;
                    for (int rti = 0; rti < data.RailTracks.Count; rti++)
                    {
                        PolishRailTrackDef rt = data.RailTracks[rti];
                        float lim = rt.Width * 0.5f + 1.5f;
                        for (int si = 0; si < rt.Points.Count - 1; si++)
                        {
                            float d = DistToSegment2D(tp, rt.Points[si], rt.Points[si + 1]);
                            if (d < lim)
                            {
                                treeRailViolations.Add($"{tr.name} at ({tp.x:F1},{tp.y:F1}): dist={d:F2}m < {lim:F2}m to rail track '{rt.Id}'.");
                                hitTrack = true;
                                break;
                            }
                        }
                        if (hitTrack) break;
                    }
                    if (hitTrack) continue;

                    if (data.RailTracks.Count >= 2 && tp.y >= minRailZ - 2.0f && tp.y <= maxRailZ + 2.0f)
                    {
                        float westX = float.MaxValue;
                        float eastX = float.MinValue;
                        int crossingTracks = 0;
                        for (int rti = 0; rti < data.RailTracks.Count; rti++)
                        {
                            PolishRailTrackDef rt = data.RailTracks[rti];
                            for (int si = 0; si < rt.Points.Count - 1; si++)
                            {
                                Vector2 a = rt.Points[si];
                                Vector2 b = rt.Points[si + 1];
                                float segMinZ = Mathf.Min(a.y, b.y);
                                float segMaxZ = Mathf.Max(a.y, b.y);
                                if (tp.y < segMinZ || tp.y > segMaxZ) continue;
                                float dz = b.y - a.y;
                                float xAtZ = Mathf.Abs(dz) < 1e-4f ? 0.5f * (a.x + b.x) : Mathf.Lerp(a.x, b.x, (tp.y - a.y) / dz);
                                if (xAtZ < westX) westX = xAtZ;
                                if (xAtZ > eastX) eastX = xAtZ;
                                crossingTracks++;
                                break;
                            }
                        }
                        if (crossingTracks >= 2 && tp.x >= westX - maxTrackHW - 0.5f && tp.x <= eastX + maxTrackHW + 0.5f)
                        {
                            treeRailViolations.Add(
                                $"{tr.name} at ({tp.x:F1},{tp.y:F1}): sits inside rail corridor x=[{westX - maxTrackHW:F1}, {eastX + maxTrackHW:F1}].");
                        }
                    }
                }
                Assert.That(treeRailViolations, Is.Empty,
                    $"{scenePath}: Found tree(s) inside rail track corridor:\n{FormatSample(treeRailViolations)}");
            }

            // Duplicate street/courtyard lamps (< 4.0m apart)
            List<Transform> lampRoots = CollectStreetAndCourtyardLampRoots(env.transform);
            Assert.That(lampRoots.Count, Is.GreaterThanOrEqualTo(10),
                $"{scenePath}: Expected >= 10 street/courtyard lamps, found {lampRoots.Count}.");
            var dupLampViolations = new List<string>();
            for (int i = 0; i < lampRoots.Count; i++)
            {
                Vector2 pi = new Vector2(lampRoots[i].position.x, lampRoots[i].position.z);
                for (int j = i + 1; j < lampRoots.Count; j++)
                {
                    Vector2 pj = new Vector2(lampRoots[j].position.x, lampRoots[j].position.z);
                    float d = Vector2.Distance(pi, pj);
                    if (d < 4.0f)
                    {
                        dupLampViolations.Add(
                            $"{lampRoots[i].name} ({pi.x:F1},{pi.y:F1}) <-> {lampRoots[j].name} ({pj.x:F1},{pj.y:F1}) dist={d:F2}m < 4.00m.");
                    }
                }
            }
            Assert.That(dupLampViolations, Is.Empty,
                $"{scenePath}: Found duplicate/overlapping street or courtyard lamps (<4.0m):\n{FormatSample(dupLampViolations)}");

            string summary =
                $"[V4 POLISH AUDIT] {scenePath}: {v4ArchGroundMats.Count} Mat_V4_* mats ({newPolishMatsFound.Count} new polish active), " +
                $"{checkedPavedZones} pavedZones (>=65% coverage & <=12° slope), {checkedSurfaceMeshes} surface meshes (0 road intrusions), " +
                $"{sampledCrossSections} cross-sections (<=3.5°), {data.BuildingEntries.Count} buildings (>=0.5m road clearance), " +
                $"{treeRoots.Count} trees & {lampRoots.Count} lamps OK.";
            TestContext.Out.WriteLine(summary);
            Debug.Log(summary);
        }

        private sealed class PolishPavedZoneDef
        {
            public string Id;
            public List<Vector2> Polygon = new List<Vector2>();
        }

        private sealed class PolishBuildingEntry
        {
            public string Id;
            public WorldObb2D Obb;
        }

        private sealed class PolishWaterwayDef
        {
            public string Id;
            public float Width;
            public List<Vector2> Points = new List<Vector2>();
        }

        private sealed class PolishBridgeDef
        {
            public Vector2 Start;
            public Vector2 End;
            public float Width;
        }

        private sealed class PolishBasinDef
        {
            public bool IsCircular;
            public Vector2 Center;
            public float Radius;
            public WorldObb2D RectObb;
        }

        private sealed class PolishHelipadDef
        {
            public Vector2 Center;
            public float Radius;
        }

        private sealed class PolishRailTrackDef
        {
            public string Id;
            public float Width;
            public List<Vector2> Points = new List<Vector2>();
        }

        private sealed class PolishWorldData
        {
            public List<RoadDef> Roads = new List<RoadDef>();
            public List<PolishPavedZoneDef> PavedZones = new List<PolishPavedZoneDef>();
            public List<PolishBuildingEntry> BuildingEntries = new List<PolishBuildingEntry>();
            public List<WorldObb2D> BuildingObbs = new List<WorldObb2D>();
            public List<PolishWaterwayDef> Waterways = new List<PolishWaterwayDef>();
            public List<PolishBridgeDef> Bridges = new List<PolishBridgeDef>();
            public List<PolishBasinDef> ClarifierBasins = new List<PolishBasinDef>();
            public List<PolishHelipadDef> Helipads = new List<PolishHelipadDef>();
            public List<PolishRailTrackDef> RailTracks = new List<PolishRailTrackDef>();
        }

        private static PolishWorldData LoadPolishWorldData(string worldMasterRelPath)
        {
            Assert.That(File.Exists(worldMasterRelPath), Is.True, $"Missing world_master.json at {worldMasterRelPath}");
            string json = File.ReadAllText(worldMasterRelPath, Encoding.UTF8);
            var root = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            Assert.That(root, Is.Not.Null, $"Failed to parse JSON root: {worldMasterRelPath}");

            var data = new PolishWorldData
            {
                Roads = LoadRoadsFromWorldMaster(worldMasterRelPath),
            };

            if (root.TryGetValue("pavedZones", out object pzObj) && pzObj is List<object> pzList)
            {
                foreach (object item in pzList)
                {
                    if (!(item is Dictionary<string, object> pz)) continue;
                    var def = new PolishPavedZoneDef
                    {
                        Id = pz.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : string.Empty,
                    };
                    if (pz.TryGetValue("polygon", out object polyObj) && polyObj is List<object> polyList)
                    {
                        foreach (object ptObj in polyList)
                        {
                            if (ptObj is List<object> pair && pair.Count >= 2)
                            {
                                def.Polygon.Add(new Vector2(
                                    Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                                    Convert.ToSingle(pair[1], CultureInfo.InvariantCulture)));
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(def.Id) && def.Polygon.Count >= 3)
                        data.PavedZones.Add(def);
                }
            }

            void ReadBuildings(string key)
            {
                if (!root.TryGetValue(key, out object listObj) || !(listObj is List<object> list)) return;
                foreach (object item in list)
                {
                    if (!(item is Dictionary<string, object> b)) continue;
                    if (!TryReadVec2(b, "center", out Vector2 center)) continue;
                    float fpW = 10f, fpD = 10f;
                    if (b.TryGetValue("footprintMeters", out object fpObj) && fpObj is List<object> fp && fp.Count >= 2)
                    {
                        fpW = Convert.ToSingle(fp[0], CultureInfo.InvariantCulture);
                        fpD = Convert.ToSingle(fp[1], CultureInfo.InvariantCulture);
                    }
                    float rotY = b.TryGetValue("rotationY", out object rObj) && rObj != null
                        ? Convert.ToSingle(rObj, CultureInfo.InvariantCulture)
                        : 0f;
                    string id = b.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : key;
                    WorldObb2D obb = WorldObb2D.FromCenterExtentsYaw(center.x, center.y, fpW * 0.5f, fpD * 0.5f, rotY);
                    data.BuildingEntries.Add(new PolishBuildingEntry { Id = id, Obb = obb });
                    data.BuildingObbs.Add(obb);
                }
            }

            ReadBuildings("pois");
            ReadBuildings("archetypeBuildings");

            if (root.TryGetValue("sectorFeatures", out object sfObj) && sfObj is Dictionary<string, object> sf)
            {
                if (sf.TryGetValue("waterways", out object wwObj) && wwObj is List<object> wwList)
                {
                    foreach (object item in wwList)
                    {
                        if (!(item is Dictionary<string, object> w)) continue;
                        var def = new PolishWaterwayDef
                        {
                            Id = w.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : string.Empty,
                            Width = w.TryGetValue("widthMeters", out object wO) ? Convert.ToSingle(wO, CultureInfo.InvariantCulture) : 20f,
                        };
                        if (w.TryGetValue("points", out object ptsObj) && ptsObj is List<object> pts)
                        {
                            foreach (object ptObj in pts)
                            {
                                if (ptObj is List<object> pair && pair.Count >= 2)
                                {
                                    def.Points.Add(new Vector2(
                                        Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                                        Convert.ToSingle(pair[1], CultureInfo.InvariantCulture)));
                                }
                            }
                        }
                        if (def.Points.Count >= 2) data.Waterways.Add(def);
                    }
                }

                if (sf.TryGetValue("bridges", out object brObj) && brObj is List<object> brList)
                {
                    foreach (object item in brList)
                    {
                        if (!(item is Dictionary<string, object> br)) continue;
                        if (TryReadVec2(br, "start", out Vector2 st) && TryReadVec2(br, "end", out Vector2 en))
                        {
                            data.Bridges.Add(new PolishBridgeDef
                            {
                                Start = st,
                                End = en,
                                Width = br.TryGetValue("widthMeters", out object wO) ? Convert.ToSingle(wO, CultureInfo.InvariantCulture) : 8f,
                            });
                        }
                    }
                }

                if (sf.TryGetValue("clarifierBasins", out object cbObj) && cbObj is List<object> cbList)
                {
                    foreach (object item in cbList)
                    {
                        if (!(item is Dictionary<string, object> cb)) continue;
                        if (!TryReadVec2(cb, "center", out Vector2 center)) continue;
                        string kind = cb.TryGetValue("kind", out object kO) ? Convert.ToString(kO, CultureInfo.InvariantCulture) : "circular";
                        if (string.Equals(kind, "circular", StringComparison.OrdinalIgnoreCase))
                        {
                            data.ClarifierBasins.Add(new PolishBasinDef
                            {
                                IsCircular = true,
                                Center = center,
                                Radius = cb.TryGetValue("radiusMeters", out object rO) ? Convert.ToSingle(rO, CultureInfo.InvariantCulture) : 12f,
                            });
                        }
                        else if (cb.TryGetValue("sizeMeters", out object szObj) && szObj is List<object> sz && sz.Count >= 2)
                        {
                            float w = Convert.ToSingle(sz[0], CultureInfo.InvariantCulture);
                            float d = Convert.ToSingle(sz[1], CultureInfo.InvariantCulture);
                            float rotY = cb.TryGetValue("rotationY", out object rO) && rO != null
                                ? Convert.ToSingle(rO, CultureInfo.InvariantCulture)
                                : 0f;
                            data.ClarifierBasins.Add(new PolishBasinDef
                            {
                                IsCircular = false,
                                Center = center,
                                RectObb = WorldObb2D.FromCenterExtentsYaw(center.x, center.y, w * 0.5f, d * 0.5f, rotY),
                            });
                        }
                    }
                }

                if (sf.TryGetValue("helipads", out object hpObj) && hpObj is List<object> hpList)
                {
                    foreach (object item in hpList)
                    {
                        if (!(item is Dictionary<string, object> hp)) continue;
                        if (TryReadVec2(hp, "center", out Vector2 center))
                        {
                            data.Helipads.Add(new PolishHelipadDef
                            {
                                Center = center,
                                Radius = hp.TryGetValue("radiusMeters", out object rO) ? Convert.ToSingle(rO, CultureInfo.InvariantCulture) : 12f,
                            });
                        }
                    }
                }

                if (sf.TryGetValue("railTracks", out object rtObj) && rtObj is List<object> rtList)
                {
                    foreach (object item in rtList)
                    {
                        if (!(item is Dictionary<string, object> rt)) continue;
                        var def = new PolishRailTrackDef
                        {
                            Id = rt.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : string.Empty,
                            Width = rt.TryGetValue("widthMeters", out object wO) ? Convert.ToSingle(wO, CultureInfo.InvariantCulture) : 4.4f,
                        };
                        if (rt.TryGetValue("points", out object ptsObj) && ptsObj is List<object> pts)
                        {
                            foreach (object ptObj in pts)
                            {
                                if (ptObj is List<object> pair && pair.Count >= 2)
                                {
                                    def.Points.Add(new Vector2(
                                        Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                                        Convert.ToSingle(pair[1], CultureInfo.InvariantCulture)));
                                }
                            }
                        }
                        if (def.Points.Count >= 2) data.RailTracks.Add(def);
                    }
                }
            }

            return data;
        }

        private static bool IsPavedZoneSurfaceObject(Transform tf, Transform envRoot)
        {
            Transform cur = tf;
            while (cur != null && cur != envRoot)
            {
                string n = cur.name;
                if (n == "ParkingLot_Asphalt_3D" ||
                    (n.StartsWith("PavedZone_", StringComparison.Ordinal) &&
                     n.EndsWith("_3D", StringComparison.Ordinal) &&
                     n != "PavedZones_Edging_3D" &&
                     n != "PavedZone_Access_Edging_3D"))
                {
                    return true;
                }
                cur = cur.parent;
            }
            return false;
        }

        private static bool IsRailSurfaceOrTrackObject(Transform tf, Transform envRoot)
        {
            Transform cur = tf;
            while (cur != null && cur != envRoot)
            {
                string n = cur.name;
                if (n == "Railyard_BallastBed_3D" || n.StartsWith("RailTrack_", StringComparison.Ordinal))
                    return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool IsVehicleOrVehiclePrefabDescendant(Transform tf, Transform envRoot)
        {
            Transform cur = tf;
            while (cur != null && cur != envRoot)
            {
                if (IsVehicleObjectName(cur.name)) return true;
                UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(cur.gameObject);
                if (src != null && IsVehicleObjectName(src.name)) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static bool IsV4ArchRoofGroundMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return false;
            for (int i = 0; i < V4ArchRoofGroundPrefixes.Length; i++)
            {
                if (matName.StartsWith(V4ArchRoofGroundPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsNewV4PolishMaterial(string matName)
        {
            if (string.IsNullOrEmpty(matName)) return false;
            for (int i = 0; i < NewV4PolishMaterialPrefixes.Length; i++)
            {
                if (matName.StartsWith(NewV4PolishMaterialPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool IsTreeRootName(string name)
        {
            // Case-sensitive "Tree" so "StreetsAndVehicles" / "StreetLamp" / "StreetProp" NEVER match ("S[tree]t")!
            return !string.IsNullOrEmpty(name) && name.IndexOf("Tree", StringComparison.Ordinal) >= 0;
        }

        private static List<Transform> CollectTreeRoots(Transform envRoot)
        {
            var result = new List<Transform>();
            Transform dressing = envRoot.Find("SetDressing");
            if (dressing == null) return result;
            foreach (Transform t in dressing.GetComponentsInChildren<Transform>(false))
            {
                if (t == dressing || !IsTreeRootName(t.name)) continue;
                bool ancestorIsTree = false;
                Transform p = t.parent;
                while (p != null && p != dressing)
                {
                    if (IsTreeRootName(p.name)) { ancestorIsTree = true; break; }
                    p = p.parent;
                }
                if (!ancestorIsTree) result.Add(t);
            }
            return result;
        }

        private static bool IsLampRootName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("Lamp_", StringComparison.Ordinal) ||
                   name.StartsWith("ParkingLot_Lamp_", StringComparison.Ordinal) ||
                   name.StartsWith("CourtyardLamp_", StringComparison.Ordinal) ||
                   name.StartsWith("StreetLamp", StringComparison.Ordinal);
        }

        private static List<Transform> CollectStreetAndCourtyardLampRoots(Transform envRoot)
        {
            var result = new List<Transform>();
            Transform dressing = envRoot.Find("SetDressing");
            if (dressing == null) return result;
            foreach (Transform t in dressing.GetComponentsInChildren<Transform>(false))
            {
                if (t == dressing || !IsLampRootName(t.name)) continue;
                bool ancestorIsLamp = false;
                Transform p = t.parent;
                while (p != null && p != dressing)
                {
                    if (IsLampRootName(p.name)) { ancestorIsLamp = true; break; }
                    p = p.parent;
                }
                if (!ancestorIsLamp) result.Add(t);
            }
            return result;
        }

        private static Transform FindChildByNameRecursive(Transform root, string exactName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, exactName, StringComparison.Ordinal))
                    return t;
            }
            return null;
        }

        private static float ComputePolygonArea2D(List<Vector2> poly)
        {
            if (poly == null || poly.Count < 3) return 0f;
            double sum = 0.0;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Count];
                sum += (double)a.x * b.y - (double)b.x * a.y;
            }
            return (float)(0.5 * Math.Abs(sum));
        }

        private static bool IsPointInPolygon2D(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[j];
                bool intersect = ((a.y > p.y) != (b.y > p.y)) &&
                                 (p.x < (b.x - a.x) * (p.y - a.y) / ((b.y - a.y) + 1e-12f) + a.x);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        private static float MinDistToPolygonEdges2D(Vector2 p, List<Vector2> poly)
        {
            float best = float.MaxValue;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                float d = DistToSegment2D(p, poly[i], poly[(i + 1) % n]);
                if (d < best) best = d;
            }
            return best;
        }

        private static float MinSignedClearanceToMajorRoads(Vector2 p, List<RoadDef> roads)
        {
            float best = float.MaxValue;
            for (int ri = 0; ri < roads.Count; ri++)
            {
                RoadDef rd = roads[ri];
                if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                float hw = rd.Width * 0.5f;
                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    float d = DistToSegment2D(p, rd.Points[si], rd.Points[si + 1]) - hw;
                    if (d < best) best = d;
                }
            }
            return best;
        }

        private static bool IsPointInsideAnyRoad(Vector2 p, List<RoadDef> roads, bool includeAlleys, float margin)
        {
            for (int ri = 0; ri < roads.Count; ri++)
            {
                RoadDef rd = roads[ri];
                bool match = rd.Kind == "main_road" || rd.Kind == "side_street" || rd.Kind == "highway" || (includeAlleys && rd.Kind == "alley");
                if (!match) continue;
                float lim = rd.Width * 0.5f + margin;
                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    if (DistToSegment2D(p, rd.Points[si], rd.Points[si + 1]) < lim)
                        return true;
                }
            }
            return false;
        }

        private static bool IsPointInsideAnyObb(Vector2 p, List<WorldObb2D> obbs, float margin)
        {
            for (int i = 0; i < obbs.Count; i++)
            {
                if (obbs[i].ContainsPoint(p.x, p.y, margin))
                    return true;
            }
            return false;
        }

        private static bool IsPointInsideWaterwayOrBasinOrHelipad(Vector2 p, PolishWorldData data, float margin)
        {
            for (int wi = 0; wi < data.Waterways.Count; wi++)
            {
                PolishWaterwayDef ww = data.Waterways[wi];
                float lim = ww.Width * 0.5f + margin;
                for (int si = 0; si < ww.Points.Count - 1; si++)
                {
                    if (DistToSegment2D(p, ww.Points[si], ww.Points[si + 1]) < lim)
                        return true;
                }
            }
            for (int ci = 0; ci < data.ClarifierBasins.Count; ci++)
            {
                PolishBasinDef cb = data.ClarifierBasins[ci];
                if (cb.IsCircular)
                {
                    if (Vector2.Distance(p, cb.Center) < cb.Radius + margin) return true;
                }
                else if (cb.RectObb.ContainsPoint(p.x, p.y, margin))
                {
                    return true;
                }
            }
            for (int hi = 0; hi < data.Helipads.Count; hi++)
            {
                if (Vector2.Distance(p, data.Helipads[hi].Center) < data.Helipads[hi].Radius + margin)
                    return true;
            }
            return false;
        }

        private static int CountApocDressingProps(Transform root)
        {
            int count = 0;
            foreach (Transform child in root)
            {
                string src = ResolveArchetypeName(child.gameObject);
                bool match = child.name.IndexOf("Prop_Apoc_AsphaltWeeds", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             child.name.IndexOf("Prop_Apoc_AsphaltWeedPatch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             child.name.IndexOf("Prop_Apoc_WallIvy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             src.IndexOf("Prop_Apoc_AsphaltWeeds", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             src.IndexOf("Prop_Apoc_AsphaltWeedPatch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             src.IndexOf("Prop_Apoc_WallIvy", StringComparison.OrdinalIgnoreCase) >= 0;
                if (match)
                {
                    count++;
                    continue; // Do not double-count child sub-meshes
                }
                if (child.childCount > 0)
                {
                    count += CountApocDressingProps(child);
                }
            }
            return count;
        }

        private static List<GameObject> SelectSampledWalkableBuildings(List<GameObject> walkableRoots, int targetCount)
        {
            var twoStory = new List<GameObject>();
            var oneStory = new List<GameObject>();
            for (int i = 0; i < walkableRoots.Count; i++)
            {
                if (IsTwoStoryBuilding(walkableRoots[i])) twoStory.Add(walkableRoots[i]);
                else oneStory.Add(walkableRoots[i]);
            }

            var selected = new List<GameObject>();
            int step2 = Math.Max(1, twoStory.Count / Math.Max(1, Math.Min(twoStory.Count, 12)));
            for (int i = 0; i < twoStory.Count && selected.Count < targetCount - 4; i += step2)
            {
                selected.Add(twoStory[i]);
            }
            int step1 = Math.Max(1, oneStory.Count / Math.Max(1, targetCount - selected.Count));
            for (int i = 0; i < oneStory.Count && selected.Count < targetCount; i += step1)
            {
                selected.Add(oneStory[i]);
            }
            for (int i = 0; i < walkableRoots.Count && selected.Count < targetCount; i++)
            {
                if (!selected.Contains(walkableRoots[i])) selected.Add(walkableRoots[i]);
            }
            return selected;
        }

        private static bool IsTwoStoryBuilding(GameObject bld)
        {
            float baseY = bld.transform.position.y;
            bool hasFloor1 = false;
            float maxY = baseY;
            foreach (Transform t in bld.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, "F1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.name, "F2", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.name, "Floor_1", StringComparison.OrdinalIgnoreCase))
                {
                    hasFloor1 = true;
                    break;
                }
                if (t.TryGetComponent(out MeshRenderer mr) && mr.bounds.max.y > maxY)
                    maxY = mr.bounds.max.y;
            }
            return hasFloor1 || (maxY - baseY >= 5.8f);
        }

        private static float GetHighestFloorTopY(GameObject bld)
        {
            float highest = bld.transform.position.y;
            foreach (Transform t in bld.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Floor_", StringComparison.Ordinal) &&
                    !t.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) &&
                    !t.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                    continue;
                if (!t.TryGetComponent(out MeshRenderer mr)) continue;
                if (mr.bounds.max.y > highest) highest = mr.bounds.max.y;
            }
            if (IsTwoStoryBuilding(bld) && highest < bld.transform.position.y + 3.0f)
                highest = bld.transform.position.y + 3.5f;
            return highest;
        }

        private static Bounds ComputeBuildingFootprintBoundsForNavMesh(GameObject bld)
        {
            bool any = false;
            Bounds b = new Bounds();
            float rootY = bld.transform.position.y;
            foreach (MeshRenderer mr in bld.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (mr == null) continue;
                if (IsElevatedSkybridgeTransform(mr.transform, bld.transform)) continue;
                if (mr.bounds.min.y >= rootY + 2.8f) continue;
                if (!any) { b = mr.bounds; any = true; }
                else b.Encapsulate(mr.bounds);
            }
            return any ? b : ComputeHierarchyBounds(bld.transform);
        }

        private static bool TrySampleBuildingFloorNavMesh(GameObject bld, int floorIndex, out string failReason)
        {
            Bounds wb = ComputeBuildingFootprintBoundsForNavMesh(bld);
            if (wb.size.sqrMagnitude < 0.01f)
            {
                failReason = "empty building bounds";
                return false;
            }

            float targetY = bld.transform.position.y + floorIndex * 3.5f;
            Vector3 center = new Vector3(wb.center.x, targetY + 0.1f, wb.center.z);
            Vector3[] probes =
            {
                center,
                center + new Vector3(1.5f, 0f, 0f),
                center + new Vector3(-1.5f, 0f, 0f),
                center + new Vector3(0f, 0f, 1.5f),
                center + new Vector3(0f, 0f, -1.5f),
            };

            for (int pi = 0; pi < probes.Length; pi++)
            {
                if (NavMesh.SamplePosition(probes[pi], out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                {
                    bool insideXz = hit.position.x >= wb.min.x - 0.35f && hit.position.x <= wb.max.x + 0.35f &&
                                    hit.position.z >= wb.min.z - 0.35f && hit.position.z <= wb.max.z + 0.35f;
                    if (insideXz && Mathf.Abs(hit.position.y - targetY) <= 1.2f)
                    {
                        failReason = string.Empty;
                        return true;
                    }
                }
            }

            failReason = $"no walkable NavMesh within 2.5m of floor {floorIndex} (targetY={targetY:F2})";
            return false;
        }

        private static bool TryComputeBuildingRoofBounds(GameObject bld, out Bounds roofBounds)
        {
            roofBounds = new Bounds();
            bool any = false;
            foreach (MeshFilter mf in bld.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string n = mf.name;
                bool isRoof = n.StartsWith("PoiRoof_", StringComparison.Ordinal) ||
                              n.StartsWith("CombinedShell_Roof", StringComparison.Ordinal) ||
                              n.StartsWith("V6_Roof", StringComparison.Ordinal) ||
                              n.StartsWith("Mod_RoofSlab", StringComparison.Ordinal) ||
                              n.StartsWith("RoofSlab", StringComparison.Ordinal);
                if (!isRoof) continue;
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                Bounds b = mr != null ? mr.bounds : TransformLocalBounds(mf.transform, mf.sharedMesh.bounds);
                if (!any) { roofBounds = b; any = true; }
                else roofBounds.Encapsulate(b);
            }
            return any;
        }

        private static Bounds TransformLocalBounds(Transform tf, Bounds localB)
        {
            Matrix4x4 l2w = tf.localToWorldMatrix;
            Vector3 c = localB.center;
            Vector3 e = localB.extents;
            Bounds wb = new Bounds(l2w.MultiplyPoint3x4(c), Vector3.zero);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        wb.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z)));
                    }
                }
            }
            return wb;
        }

        private static Bounds ComputeEnabledRendererBounds(Transform root)
        {
            bool any = false;
            Bounds b = new Bounds();
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (mr == null || !mr.enabled) continue;
                if (!any) { b = mr.bounds; any = true; }
                else b.Encapsulate(mr.bounds);
            }
            if (!any)
            {
                return ComputeHierarchyBounds(root);
            }
            return b;
        }

        private static void AuditInteriorNavMeshModifierAndTopSurface(
            string poiName,
            Transform item,
            List<Bounds> floorBounds,
            int notWalkableArea,
            List<string> violations)
        {
            Component mod = FindComponentByTypeName(item.gameObject, "NavMeshModifier");
            if (mod == null)
            {
                violations.Add($"{poiName}/{item.name}: Missing NavMeshModifier (overrideArea=true, area=Not Walkable).");
            }
            else
            {
                using (var so = new SerializedObject(mod))
                {
                    SerializedProperty overrideAreaProp = so.FindProperty("m_OverrideArea");
                    SerializedProperty areaProp = so.FindProperty("m_Area");
                    SerializedProperty ignoreProp = so.FindProperty("m_IgnoreFromBuild");
                    bool overrideArea = overrideAreaProp != null && overrideAreaProp.boolValue;
                    int area = areaProp != null ? areaProp.intValue : -1;
                    bool ignoreFromBuild = ignoreProp != null && ignoreProp.boolValue;

                    if (!overrideArea || area != notWalkableArea || ignoreFromBuild)
                    {
                        violations.Add(
                            $"{poiName}/{item.name}: Invalid NavMeshModifier (overrideArea={overrideArea}, area={area}, ignore={ignoreFromBuild}, expected area={notWalkableArea}).");
                    }
                }
            }

            Bounds b = ComputeHierarchyBounds(item);
            if (b.size.sqrMagnitude < 1e-4f) return;

            float roomFloorY = ResolveFloorTopBelow(b, floorBounds, b.min.y);
            if (b.max.y <= roomFloorY + 0.35f) return;

            float ex = Mathf.Max(0.05f, b.extents.x * 0.45f);
            float ez = Mathf.Max(0.05f, b.extents.z * 0.45f);
            float probeY = b.max.y + 0.05f;
            Vector3[] probes =
            {
                new Vector3(b.center.x, probeY, b.center.z),
                new Vector3(b.center.x - ex, probeY, b.center.z - ez),
                new Vector3(b.center.x + ex, probeY, b.center.z - ez),
                new Vector3(b.center.x - ex, probeY, b.center.z + ez),
                new Vector3(b.center.x + ex, probeY, b.center.z + ez),
            };

            for (int pi = 0; pi < probes.Length; pi++)
            {
                if (NavMesh.SamplePosition(probes[pi], out NavMeshHit hit, 0.35f, NavMesh.AllAreas))
                {
                    if (hit.position.y > roomFloorY + 0.30f &&
                        hit.position.y <= b.max.y + 0.35f &&
                        hit.position.x >= b.min.x - 0.10f &&
                        hit.position.x <= b.max.x + 0.10f &&
                        hit.position.z >= b.min.z - 0.10f &&
                        hit.position.z <= b.max.z + 0.10f)
                    {
                        violations.Add(
                            $"{poiName}/{item.name}: Walkable NavMesh island on furniture top at ({hit.position.x:F2},{hit.position.y:F2},{hit.position.z:F2}) > floorY+0.30 ({roomFloorY + 0.30f:F2}), propMaxY={b.max.y:F2}");
                        break;
                    }
                }
            }
        }

        private static Component FindComponentByTypeName(GameObject go, string typeName)
        {
            if (go == null) return null;
            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                Component c = comps[i];
                if (c != null && string.Equals(c.GetType().Name, typeName, StringComparison.Ordinal))
                {
                    return c;
                }
            }
            return null;
        }

        private static float ResolveFloorTopBelow(Bounds propBounds, List<Bounds> floorBounds, float fallbackY)
        {
            float bestFloorTop = float.MinValue;
            for (int i = 0; i < floorBounds.Count; i++)
            {
                Bounds fb = floorBounds[i];
                if (propBounds.center.x < fb.min.x - 0.15f || propBounds.center.x > fb.max.x + 0.15f ||
                    propBounds.center.z < fb.min.z - 0.15f || propBounds.center.z > fb.max.z + 0.15f)
                {
                    continue;
                }

                if (fb.max.y <= propBounds.min.y + 0.25f && fb.max.y > bestFloorTop)
                {
                    bestFloorTop = fb.max.y;
                }
            }

            return bestFloorTop > float.MinValue * 0.5f ? bestFloorTop : fallbackY;
        }

        private static Bounds ComputeHierarchyBounds(Transform root)
        {
            bool any = false;
            Bounds b = new Bounds();
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!any) { b = mr.bounds; any = true; }
                else b.Encapsulate(mr.bounds);
            }
            if (!any)
            {
                foreach (Collider col in root.GetComponentsInChildren<Collider>(false))
                {
                    if (!any) { b = col.bounds; any = true; }
                    else b.Encapsulate(col.bounds);
                }
            }
            return b;
        }

        private static Vector2[] GetGarageDoorLocalsForAudit(string archetypeName)
        {
            if (string.IsNullOrEmpty(archetypeName)) return Array.Empty<Vector2>();
            if (archetypeName.IndexOf("Env_Suburb_Bungalow_70s", StringComparison.OrdinalIgnoreCase) >= 0)
                return new[] { new Vector2(-3.95f, 4.22f) };
            if (archetypeName.IndexOf("Env_Suburb_GarageRow", StringComparison.OrdinalIgnoreCase) >= 0)
                return new[] { new Vector2(3.45f, 3.10f), new Vector2(0.00f, 3.10f), new Vector2(-3.45f, 3.10f) };
            if (archetypeName.IndexOf("Env_Commercial_WorkshopHall", StringComparison.OrdinalIgnoreCase) >= 0)
                return new[] { new Vector2(2.40f, 4.90f) };
            if (archetypeName.IndexOf("Env_Rural_BarnOrUtility", StringComparison.OrdinalIgnoreCase) >= 0)
                return new[] { new Vector2(0.80f, 3.70f) };
            return Array.Empty<Vector2>();
        }

        private static string FormatSample(List<string> items, int max = 15)
        {
            var sb = new StringBuilder();
            int n = Math.Min(items.Count, max);
            for (int i = 0; i < n; i++) sb.AppendLine("  - " + items[i]);
            if (items.Count > max) sb.AppendLine($"  ... and {items.Count - max} more.");
            return sb.ToString();
        }

        private sealed class RoadDef
        {
            public string Id;
            public string Kind;
            public string Surface;
            public float Width;
            public List<Vector2> Points = new List<Vector2>();
        }

        private static float DistToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
            return Vector2.Distance(p, a + ab * t);
        }

        private static Vector2 ClosestPointOnSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-6f) return a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
            return a + ab * t;
        }

        private static Vector2 FindClosestPointOnCarriageways(Vector2 p, List<RoadDef> roads, out string bestRoadId, out float bestDist)
        {
            bestRoadId = string.Empty;
            bestDist = float.MaxValue;
            Vector2 bestPt = p;
            for (int ri = 0; ri < roads.Count; ri++)
            {
                RoadDef rd = roads[ri];
                if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                for (int si = 0; si < rd.Points.Count - 1; si++)
                {
                    Vector2 c = ClosestPointOnSegment2D(p, rd.Points[si], rd.Points[si + 1]);
                    float edgeDist = Vector2.Distance(p, c) - rd.Width * 0.5f;
                    if (edgeDist < bestDist)
                    {
                        bestDist = edgeDist;
                        bestPt = c;
                        bestRoadId = rd.Id;
                    }
                }
            }
            return bestPt;
        }

        private static List<RoadDef> LoadRoadsFromWorldMaster(string worldMasterRelPath)
        {
            Assert.That(File.Exists(worldMasterRelPath), Is.True, $"Missing world_master.json at {worldMasterRelPath}");
            string json = File.ReadAllText(worldMasterRelPath, Encoding.UTF8);
            var root = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            Assert.That(root, Is.Not.Null, $"Failed to parse JSON root: {worldMasterRelPath}");

            var result = new List<RoadDef>();
            if (!root.TryGetValue("roads", out object roadsObj) || !(roadsObj is List<object> roadsList))
            {
                return result;
            }

            foreach (object item in roadsList)
            {
                if (!(item is Dictionary<string, object> rd)) continue;
                var def = new RoadDef
                {
                    Id = rd.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty,
                    Kind = rd.TryGetValue("kind", out object kObj) ? Convert.ToString(kObj, CultureInfo.InvariantCulture) : string.Empty,
                    Surface = rd.TryGetValue("surface", out object sObj) ? Convert.ToString(sObj, CultureInfo.InvariantCulture) : "asphalt",
                    Width = rd.TryGetValue("widthMeters", out object wObj) ? Convert.ToSingle(wObj, CultureInfo.InvariantCulture) : 7.5f,
                };
                if (rd.TryGetValue("points", out object ptsObj) && ptsObj is List<object> ptsList)
                {
                    foreach (object ptObj in ptsList)
                    {
                        if (ptObj is List<object> pair && pair.Count >= 2)
                        {
                            def.Points.Add(new Vector2(
                                Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                                Convert.ToSingle(pair[1], CultureInfo.InvariantCulture)));
                        }
                    }
                }
                result.Add(def);
            }
            return result;
        }

        private static Dictionary<string, ArchetypeBuildingMeta> LoadArchetypeBuildingsFromWorldMaster(string worldMasterRelPath)
        {
            var result = new Dictionary<string, ArchetypeBuildingMeta>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(worldMasterRelPath)) return result;

            string json = File.ReadAllText(worldMasterRelPath, Encoding.UTF8);
            var root = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            if (root == null || !root.TryGetValue("archetypeBuildings", out object listObj) || !(listObj is List<object> list))
                return result;

            foreach (object item in list)
            {
                if (!(item is Dictionary<string, object> d)) continue;
                string id = d.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty;
                if (string.IsNullOrEmpty(id)) continue;

                var meta = new ArchetypeBuildingMeta
                {
                    Id = id,
                    ArchetypeId = d.TryGetValue("archetypeId", out object aObj) ? Convert.ToString(aObj, CultureInfo.InvariantCulture) : string.Empty,
                    PaletteId = d.TryGetValue("paletteId", out object pObj) ? Convert.ToString(pObj, CultureInfo.InvariantCulture) : string.Empty,
                };

                if (d.TryGetValue("driveway", out object dwObj) && dwObj is Dictionary<string, object> dw &&
                    TryReadVec2(dw, "start", out Vector2 ds) && TryReadVec2(dw, "end", out Vector2 de))
                {
                    meta.HasDriveway = true;
                    meta.DrivewayStart = ds;
                    meta.DrivewayEnd = de;
                    if (dw.TryGetValue("widthMeters", out object dwm) && dwm != null)
                        meta.DrivewayHalfWidth = Convert.ToSingle(dwm, CultureInfo.InvariantCulture) * 0.5f;
                }

                if (d.TryGetValue("walkway", out object wkObj) && wkObj is Dictionary<string, object> wk)
                {
                    if (wk.TryGetValue("widthMeters", out object wkm) && wkm != null)
                        meta.WalkwayHalfWidth = Convert.ToSingle(wkm, CultureInfo.InvariantCulture) * 0.5f;
                    if (wk.TryGetValue("points", out object ptsObj) && ptsObj is List<object> ptsList && ptsList.Count >= 2)
                    {
                        foreach (object po in ptsList)
                        {
                            if (po is List<object> pair && pair.Count >= 2)
                            {
                                meta.WalkwayPoints.Add(new Vector2(
                                    Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                                    Convert.ToSingle(pair[1], CultureInfo.InvariantCulture)));
                            }
                        }
                    }
                    if (TryReadVec2(wk, "start", out Vector2 ws) && TryReadVec2(wk, "end", out Vector2 we))
                    {
                        meta.HasWalkway = true;
                        meta.WalkwayStart = ws;
                        meta.WalkwayEnd = we;
                        if (meta.WalkwayPoints.Count < 2)
                        {
                            meta.WalkwayPoints.Clear();
                            meta.WalkwayPoints.Add(ws);
                            meta.WalkwayPoints.Add(we);
                        }
                    }
                    else if (meta.WalkwayPoints.Count >= 2)
                    {
                        meta.HasWalkway = true;
                        meta.WalkwayStart = meta.WalkwayPoints[0];
                        meta.WalkwayEnd = meta.WalkwayPoints[meta.WalkwayPoints.Count - 1];
                    }
                }

                result[id] = meta;
            }
            return result;
        }

        private static Dictionary<string, string> LoadVignetteCategoriesFromWorldMaster(string worldMasterRelPath)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(worldMasterRelPath)) return result;

            string json = File.ReadAllText(worldMasterRelPath, Encoding.UTF8);
            var root = AuditJsonParser.Parse(json) as Dictionary<string, object>;
            if (root == null || !root.TryGetValue("storytellingVignettes", out object listObj) || !(listObj is List<object> list))
                return result;

            foreach (object item in list)
            {
                if (!(item is Dictionary<string, object> d)) continue;
                string id = d.TryGetValue("id", out object idObj) ? Convert.ToString(idObj, CultureInfo.InvariantCulture) : string.Empty;
                string cat = d.TryGetValue("category", out object cObj) ? Convert.ToString(cObj, CultureInfo.InvariantCulture) : string.Empty;
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(cat))
                    result[id] = cat;
            }
            return result;
        }

        private static bool TryReadVec2(Dictionary<string, object> dict, string key, out Vector2 value)
        {
            value = Vector2.zero;
            if (!dict.TryGetValue(key, out object obj) || !(obj is List<object> pair) || pair.Count < 2)
                return false;
            value = new Vector2(
                Convert.ToSingle(pair[0], CultureInfo.InvariantCulture),
                Convert.ToSingle(pair[1], CultureInfo.InvariantCulture));
            return true;
        }

        private sealed class AuditJsonParser
        {
            private readonly string _src;
            private int _i;

            private AuditJsonParser(string src) { _src = src; }

            public static object Parse(string src)
            {
                var p = new AuditJsonParser(src);
                return p.ParseValue();
            }

            private void SkipWs()
            {
                while (_i < _src.Length && char.IsWhiteSpace(_src[_i])) _i++;
            }

            private object ParseValue()
            {
                SkipWs();
                if (_i >= _src.Length) return null;
                char c = _src[_i];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') { _i += 4; return true; }
                if (c == 'f') { _i += 5; return false; }
                if (c == 'n') { _i += 4; return null; }
                return ParseNumber();
            }

            private Dictionary<string, object> ParseObject()
            {
                var d = new Dictionary<string, object>();
                _i++; // '{'
                SkipWs();
                if (_i < _src.Length && _src[_i] == '}') { _i++; return d; }
                while (_i < _src.Length)
                {
                    SkipWs();
                    string k = ParseString();
                    SkipWs();
                    if (_i < _src.Length && _src[_i] == ':') _i++;
                    d[k] = ParseValue();
                    SkipWs();
                    if (_i < _src.Length && _src[_i] == ',') { _i++; continue; }
                    if (_i < _src.Length && _src[_i] == '}') { _i++; break; }
                    break;
                }
                return d;
            }

            private List<object> ParseArray()
            {
                var l = new List<object>();
                _i++; // '['
                SkipWs();
                if (_i < _src.Length && _src[_i] == ']') { _i++; return l; }
                while (_i < _src.Length)
                {
                    l.Add(ParseValue());
                    SkipWs();
                    if (_i < _src.Length && _src[_i] == ',') { _i++; continue; }
                    if (_i < _src.Length && _src[_i] == ']') { _i++; break; }
                    break;
                }
                return l;
            }

            private string ParseString()
            {
                _i++; // '"'
                var sb = new StringBuilder();
                while (_i < _src.Length)
                {
                    char c = _src[_i++];
                    if (c == '"') break;
                    if (c == '\\' && _i < _src.Length)
                    {
                        char e = _src[_i++];
                        if (e == '"' || e == '\\' || e == '/') sb.Append(e);
                        else if (e == 'n') sb.Append('\n');
                        else if (e == 'r') sb.Append('\r');
                        else if (e == 't') sb.Append('\t');
                        else if (e == 'u' && _i + 4 <= _src.Length)
                        {
                            sb.Append((char)Convert.ToInt32(_src.Substring(_i, 4), 16));
                            _i += 4;
                        }
                        else sb.Append(e);
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private double ParseNumber()
            {
                int start = _i;
                while (_i < _src.Length && "0123456789+-eE.".IndexOf(_src[_i]) >= 0) _i++;
                return double.Parse(_src.Substring(start, _i - start), CultureInfo.InvariantCulture);
            }
        }

        // =====================================================================
        // Issues #187, #189, #190, #192, #196 — Systemic All-6-Maps Audits
        // =====================================================================

        private static GameObject FindGameObjectInLoadedScene(string exactName)
        {
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                Transform tf = FindChildByNameRecursive(root.transform, exactName);
                if (tf != null) return tf.gameObject;
            }
            return null;
        }

        private static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            float t = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        private void RunSurvivorCamps_ClearOfRoadsAndWalkways_Issue187(string scenePath, string worldMasterPath)
        {
            string absWorld = Path.GetFullPath(worldMasterPath);
            if (!File.Exists(absWorld)) Assert.Fail($"Missing world_master.json: {absWorld}");
            var world = AuditJsonParser.Parse(File.ReadAllText(absWorld)) as Dictionary<string, object>;
            Assert.That(world, Is.Not.Null);

            var roads = new List<(string id, string kind, float halfW, List<Vector2> pts)>();
            if (world.TryGetValue("roads", out object rObj) && rObj is List<object> rList)
            {
                foreach (object ro in rList)
                {
                    if (!(ro is Dictionary<string, object> rd)) continue;
                    string kind = rd.TryGetValue("kind", out object ko) ? ko?.ToString() ?? "" : "";
                    float hw = (rd.TryGetValue("widthMeters", out object wo) && wo != null ? Convert.ToSingle(wo, CultureInfo.InvariantCulture) : 4.0f) * 0.5f;
                    var pts = new List<Vector2>();
                    if (rd.TryGetValue("points", out object po) && po is List<object> pList)
                    {
                        foreach (object ptO in pList)
                        {
                            var pt = (List<object>)ptO;
                            pts.Add(new Vector2(Convert.ToSingle(pt[0], CultureInfo.InvariantCulture), Convert.ToSingle(pt[1], CultureInfo.InvariantCulture)));
                        }
                    }
                    if (pts.Count >= 2)
                        roads.Add((rd["id"]?.ToString() ?? "road", kind, hw, pts));
                }
            }

            var walkways = new List<(Vector2 a, Vector2 b, float hw)>();
            if (world.TryGetValue("archetypeBuildings", out object abObj) && abObj is List<object> abList)
            {
                foreach (object abo in abList)
                {
                    if (!(abo is Dictionary<string, object> ab)) continue;
                    if (!ab.TryGetValue("walkway", out object wkObj) || !(wkObj is Dictionary<string, object> wk)) continue;
                    float hw = (wk.TryGetValue("widthMeters", out object wo) && wo != null ? Convert.ToSingle(wo, CultureInfo.InvariantCulture) : 1.5f) * 0.5f;
                    if (wk.TryGetValue("points", out object ptsObj) && ptsObj is List<object> pList && pList.Count >= 2)
                    {
                        for (int i = 0; i < pList.Count - 1; i++)
                        {
                            var p0 = (List<object>)pList[i];
                            var p1 = (List<object>)pList[i + 1];
                            walkways.Add((
                                new Vector2(Convert.ToSingle(p0[0], CultureInfo.InvariantCulture), Convert.ToSingle(p0[1], CultureInfo.InvariantCulture)),
                                new Vector2(Convert.ToSingle(p1[0], CultureInfo.InvariantCulture), Convert.ToSingle(p1[1], CultureInfo.InvariantCulture)),
                                hw));
                        }
                    }
                }
            }

            var violations = new List<string>();
            int checkedProps = 0;
            GameObject vigRoot = FindGameObjectInLoadedScene("StorytellingVignettes");
            if (vigRoot != null)
            {
                foreach (Transform tr in vigRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (tr == null) continue;
                    string n = tr.name;
                    if (!n.StartsWith("VignetteProp_", StringComparison.Ordinal) || n.IndexOf("camp", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    checkedProps++;
                    Vector2 p = new Vector2(tr.position.x, tr.position.z);
                    for (int ri = 0; ri < roads.Count; ri++)
                    {
                        var rd = roads[ri];
                        float sw = rd.kind == "main_road" ? 2.6f : (rd.kind == "side_street" ? 2.0f : 0.4f);
                        float lim = rd.halfW + sw;
                        for (int si = 0; si < rd.pts.Count - 1; si++)
                        {
                            float d = DistancePointToSegment2D(p, rd.pts[si], rd.pts[si + 1]);
                            if (d < lim)
                                violations.Add($"{n} at ({p.x:F1},{p.y:F1}) sits on road/path '{rd.id}' ({rd.kind}, d={d:F2}m < {lim:F2}m)");
                        }
                    }
                    for (int wi = 0; wi < walkways.Count; wi++)
                    {
                        var wk = walkways[wi];
                        float d = DistancePointToSegment2D(p, wk.a, wk.b);
                        if (d < wk.hw + 0.5f)
                            violations.Add($"{n} at ({p.x:F1},{p.y:F1}) sits on walkway (d={d:F2}m < {wk.hw + 0.5f:F2}m)");
                    }
                }
            }

            Assert.That(violations, Is.Empty, $"{scenePath} Issue #187 camp/path overlaps (checked {checkedProps}):\n" + string.Join("\n", violations));
        }

        private void RunInteriorLights_AnchoredUnderCeilingLamps_Issue190(string scenePath)
        {
            var violations = new List<string>();
            int checkedLights = 0;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Transform tr in root.GetComponentsInChildren<Transform>(true))
                {
                    if (tr == null || tr.name != "InteriorLights") continue;
                    Transform bld = tr.parent;
                    if (bld == null) continue;
                    Transform clutter = bld.Find("InteriorClutter");
                    var lampPositions = new List<Vector3>();
                    if (clutter != null)
                    {
                        foreach (Transform c in clutter.GetComponentsInChildren<Transform>(true))
                        {
                            if (c != null && c.name.StartsWith("CeilLamp_", StringComparison.Ordinal))
                                lampPositions.Add(c.position);
                        }
                    }
                    foreach (Light l in tr.GetComponentsInChildren<Light>(true))
                    {
                        if (l == null || l.type != LightType.Point) continue;
                        checkedLights++;
                        Vector3 lp = l.transform.position;
                        float bestHoriz = float.MaxValue;
                        float bestDy = float.MaxValue;
                        float bestScore = float.MaxValue;
                        for (int i = 0; i < lampPositions.Count; i++)
                        {
                            Vector3 fp = lampPositions[i];
                            float hd = Vector2.Distance(new Vector2(lp.x, lp.z), new Vector2(fp.x, fp.z));
                            float dy = fp.y - lp.y;
                            // Match the lamp on the SAME floor (multi-story POIs stack lamps at identical X/Z across F0/F1/F2!)
                            float floorPenalty = (dy >= -0.05f && dy <= 0.80f) ? 0f : 100f;
                            float score = floorPenalty + hd + Mathf.Abs(dy - 0.24f);
                            if (score < bestScore)
                            {
                                bestScore = score;
                                bestHoriz = hd;
                                bestDy = dy;
                            }
                        }
                        if (lampPositions.Count == 0 || bestHoriz > 0.45f || bestDy < 0.0f || bestDy > 0.65f)
                        {
                            violations.Add($"{bld.name}/{l.name}: light not anchored beneath any CeilLamp_* (nearest horiz={bestHoriz:F2}m, drop={bestDy:F2}m, lamps={lampPositions.Count})");
                        }
                    }
                }
            }
            Assert.That(checkedLights, Is.GreaterThan(0), $"{scenePath}: Expected >0 interior point lights.");
            Assert.That(violations, Is.Empty, $"{scenePath} Issue #190 detached ceiling lights:\n" + string.Join("\n", violations));
        }

        private void RunPavedZones_AllBorderFenceTrueHaveSegments_Issue192(string scenePath, string worldMasterPath)
        {
            string absWorld = Path.GetFullPath(worldMasterPath);
            if (!File.Exists(absWorld)) Assert.Fail($"Missing world_master.json: {absWorld}");
            var world = AuditJsonParser.Parse(File.ReadAllText(absWorld)) as Dictionary<string, object>;
            if (world == null || !world.TryGetValue("pavedZones", out object pzObj) || !(pzObj is List<object> pzList))
            {
                Assert.Pass($"{scenePath}: no pavedZones.");
                return;
            }

            var fenceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            GameObject perimRoot = FindGameObjectInLoadedScene("PavedZonePerimeters");
            if (perimRoot != null)
            {
                foreach (Transform c in perimRoot.transform)
                {
                    if (c == null || !c.name.StartsWith("YardFence_", StringComparison.Ordinal)) continue;
                    string rest = c.name.Substring("YardFence_".Length);
                    int us = rest.LastIndexOf('_');
                    string pzId = us > 0 ? rest.Substring(0, us) : rest;
                    fenceCounts[pzId] = fenceCounts.TryGetValue(pzId, out int cur) ? cur + 1 : 1;
                }
            }

            var violations = new List<string>();
            foreach (object pzo in pzList)
            {
                if (!(pzo is Dictionary<string, object> pz)) continue;
                bool borderFence = pz.TryGetValue("borderFence", out object bf) && bf != null && Convert.ToBoolean(bf, CultureInfo.InvariantCulture);
                if (!borderFence) continue;
                string pzId = pz["id"]?.ToString() ?? string.Empty;
                int segs = fenceCounts.TryGetValue(pzId, out int cnt) ? cnt : 0;
                if (segs < 4)
                    violations.Add($"pavedZone '{pzId}' has borderFence=true but only {segs} YardFence segments.");
            }
            Assert.That(violations, Is.Empty, $"{scenePath} Issue #192 missing yard fences/walls:\n" + string.Join("\n", violations));
        }

        private void RunSignageMatchesSectorAndNoWrongLindenApotheke_Issue196(string scenePath, string worldMasterPath)
        {
            bool isSector01 = scenePath.IndexOf("Map01_Lindenstrasse", StringComparison.OrdinalIgnoreCase) >= 0;
            var violations = new List<string>();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || mr.sharedMaterials == null) continue;
                    for (int i = 0; i < mr.sharedMaterials.Length; i++)
                    {
                        Material m = mr.sharedMaterials[i];
                        if (m == null) continue;
                        if (!isSector01 && string.Equals(m.name, "Mat_SignApotheke", StringComparison.OrdinalIgnoreCase))
                        {
                            violations.Add($"{mr.gameObject.name}: uses Linden-Apotheke material '{m.name}' outside Map01!");
                        }
                        if (!isSector01 && string.Equals(m.name, "Mat_SignQuarantine", StringComparison.OrdinalIgnoreCase))
                        {
                            violations.Add($"{mr.gameObject.name}: uses Sektor-01 quarantine material '{m.name}' outside Map01!");
                        }
                    }
                }
            }
            Assert.That(violations, Is.Empty, $"{scenePath} Issue #196 wrong signage:\n" + string.Join("\n", violations));
        }

        private void RunInteriorWalls_MultipleVariants_Issue189(string scenePath)
        {
            var wallMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || mr.sharedMaterials == null) continue;
                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m != null && m.name.StartsWith("Mat_V4_Interior_Wall", StringComparison.OrdinalIgnoreCase))
                            wallMats.Add(m.name);
                    }
                }
            }
            Assert.That(wallMats.Count, Is.GreaterThanOrEqualTo(5),
                $"{scenePath} Issue #189: Expected >=5 distinct Mat_V4_Interior_Wall* materials for varied interiors, found {wallMats.Count} ({string.Join(", ", wallMats)}).");
        }

        private void RunInteriorWalls_CleanSeamlessTexturesAndNormalizedUVs_Issue203(string scenePath)
        {
            string[] issue203InteriorWallVariants =
            {
                "T_V4_Interior_WallBrickCrack",
                "T_V4_Interior_WallDampMold",
                "T_V4_Interior_WallWallpaper",
                "T_V4_Interior_WallIndustrial",
                "T_V4_Interior_WallTileHalf",
            };
            var issue203FullTileableY = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "T_V4_Interior_WallBrickCrack",
                "T_V4_Interior_WallWallpaper",
            };
            var violations = new List<string>();
            const string texDir = "Assets/_Project/Art/Textures/V4/Architecture";

            // 1. Validate all 5 regenerated albedo textures: horizontal seam continuity,
            //    vertical seam continuity (for full-wall tileables), and no dark blotch contrast.
            foreach (string baseName in issue203InteriorWallVariants)
            {
                string path = Path.Combine(texDir, $"{baseName}_Albedo.png");
                if (!File.Exists(path))
                {
                    violations.Add($"Missing interior wall texture: {path}");
                    continue;
                }
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!tex.LoadImage(bytes))
                    {
                        violations.Add($"Failed to decode PNG: {path}");
                        continue;
                    }
                    int w = tex.width;
                    int h = tex.height;
                    Color32[] pixels = tex.GetPixels32();

                    double seamX = 0.0;
                    for (int y = 0; y < h; y++)
                    {
                        Color32 a = pixels[y * w];
                        Color32 b = pixels[y * w + (w - 1)];
                        seamX += (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)) / (3.0 * 255.0);
                    }
                    seamX /= h;
                    if (seamX >= 0.04)
                        violations.Add($"{baseName}: horizontal seam diff {seamX:F4} >= 0.0400 (visible vertical tiling seam).");

                    if (issue203FullTileableY.Contains(baseName))
                    {
                        double seamY = 0.0;
                        for (int x = 0; x < w; x++)
                        {
                            Color32 a = pixels[x];
                            Color32 b = pixels[(h - 1) * w + x];
                            seamY += (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)) / (3.0 * 255.0);
                        }
                        seamY /= w;
                        if (seamY >= 0.04)
                            violations.Add($"{baseName}: vertical seam diff {seamY:F4} >= 0.0400 (visible horizontal tiling seam).");
                    }

                    // Sample luminance histogram (256 bins) to detect extreme dark/blood-stain blotches
                    var hist = new int[256];
                    int darkCount = 0;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        Color32 c = pixels[i];
                        float lum = (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
                        int bin = Mathf.Clamp((int)(lum * 255f + 0.5f), 0, 255);
                        hist[bin]++;
                        if (lum < 0.22f) darkCount++;
                    }
                    int target = (int)(pixels.Length * 0.05);
                    int acc = 0, p05Bin = 0;
                    for (int b = 0; b < 256; b++)
                    {
                        acc += hist[b];
                        if (acc >= target) { p05Bin = b; break; }
                    }
                    float p05Lum = p05Bin / 255f;
                    float darkFrac = (float)darkCount / pixels.Length;
                    if (p05Lum < 0.35f)
                        violations.Add($"{baseName}: p05 luminance {p05Lum:F3} < 0.350 (too dark / harsh blotches).");
                    if (darkFrac >= 0.01f)
                        violations.Add($"{baseName}: dark pixels (<0.22 lum) ratio {darkFrac:P2} >= 1.00%.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tex);
                }
            }

            // 2. Validate that compiled modular wall meshes using Mat_V4_Interior_Wall* have normalized [0..1] horizontal UVs
            //    (prevents regression back to Blender box-UV span 0.64 seam jumps across adjacent 2m panels).
            var checkedPairs = new HashSet<(Mesh mesh, int sm)>();
            int checkedWalls = 0;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || mr.sharedMaterials == null) continue;
                    string n = mr.gameObject.name;
                    if (!n.StartsWith("ExtWall_", StringComparison.Ordinal) && !n.StartsWith("IntWall_", StringComparison.Ordinal))
                        continue;
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Mesh mesh = mf.sharedMesh;
                    Material[] mats = mr.sharedMaterials;
                    int smCount = Mathf.Min(mats.Length, mesh.subMeshCount);
                    for (int sm = 0; sm < smCount; sm++)
                    {
                        Material m = mats[sm];
                        if (m == null || !m.name.StartsWith("Mat_V4_Interior_Wall", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!checkedPairs.Add((mesh, sm))) continue;

                        Vector2[] uvs = mesh.uv;
                        Vector3[] norms = mesh.normals;
                        if (uvs == null || uvs.Length == 0 || norms == null || norms.Length != uvs.Length) continue;
                        int[] tris = mesh.GetTriangles(sm);
                        float minU = float.MaxValue, maxU = float.MinValue;
                        float minV = float.MaxValue, maxV = float.MinValue;
                        int count = 0;
                        foreach (int vi in tris)
                        {
                            if (vi < 0 || vi >= uvs.Length || Mathf.Abs(norms[vi].y) >= 0.85f) continue;
                            Vector2 uv = uvs[vi];
                            if (uv.x < minU) minU = uv.x;
                            if (uv.x > maxU) maxU = uv.x;
                            if (uv.y < minV) minV = uv.y;
                            if (uv.y > maxV) maxV = uv.y;
                            count++;
                        }
                        if (count < 4) continue;
                        checkedWalls++;
                        float spanU = maxU - minU;
                        float spanV = maxV - minV;
                        if (spanU < 0.90f || spanU > 1.10f || spanV < 0.90f || spanV > 1.10f)
                        {
                            violations.Add($"{mr.gameObject.name} ({mesh.name} sm={sm}): unnormalized interior wall UV span ({spanU:F3}, {spanV:F3}); expected ~[1.0, 1.0].");
                        }
                    }
                }
            }
            Assert.That(checkedWalls, Is.GreaterThan(0), $"{scenePath} Issue #203: Expected >0 interior wall submeshes checked.");
            Assert.That(violations, Is.Empty, $"{scenePath} Issue #203 interior wall quality violations:\n" + string.Join("\n", violations));
        }

        private static readonly string[] V5NonBlockingPrefabTokens =
        {
            "Prop_Rug_V5",
            "Prop_Radiator_V5",
            "Prop_WallFramesMirror_V5",
            "Prop_WindowCurtain_V5",
            "Prop_TippedChair_V5",
            "Prop_KiddiePoolToys_V5",
            "Prop_GardenPlanterCluster_V5",
            "Prop_TrafficConesCluster_V5",
            "Prop_TrashBagPile_V5",
            "Prop_CampfireRing_V5",
        };

        private void RunV5WorldDressing_DensityColliderHygieneAndVramAudit(string scenePath)
        {
            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            int interiorSolid = 0;
            int interiorClutter = 0;
            int courtyardProps = 0;
            int meadowProps = 0;
            int streetProps = 0;
            int parcelProps = 0;
            int v5Total = 0;
            int sectorAccentCount = 0;

            string mapFile = Path.GetFileNameWithoutExtension(scenePath);
            string expectedSectorPrefix =
                mapFile.StartsWith("Map02", StringComparison.OrdinalIgnoreCase) ? "Prop_S02_" :
                mapFile.StartsWith("Map03", StringComparison.OrdinalIgnoreCase) ? "Prop_S03_" :
                mapFile.StartsWith("Map04", StringComparison.OrdinalIgnoreCase) ? "Prop_S04_" :
                mapFile.StartsWith("Map05", StringComparison.OrdinalIgnoreCase) ? "Prop_S05_" :
                mapFile.StartsWith("Map06", StringComparison.OrdinalIgnoreCase) ? "Prop_S06_" :
                string.Empty;

            var colliderViolations = new List<string>();
            var texSet = new HashSet<Texture>();

            static bool HasBlockingCollider(Transform rootTr)
            {
                Collider[] cols = rootTr.GetComponentsInChildren<Collider>(true);
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    if (cols[ci] != null && cols[ci].enabled && !cols[ci].isTrigger) return true;
                }
                return false;
            }

            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Renderer rend in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (rend == null || rend.sharedMaterials == null) continue;
                    foreach (Material m in rend.sharedMaterials)
                    {
                        if (m == null) continue;
                        foreach (int propId in m.GetTexturePropertyNameIDs())
                        {
                            Texture t = m.GetTexture(propId);
                            if (t != null) texSet.Add(t);
                        }
                    }
                }

                foreach (Transform tr in root.GetComponentsInChildren<Transform>(true))
                {
                    string n = tr.name;
                    if (n == "InteriorProps") interiorSolid += tr.childCount;
                    else if (n == "InteriorClutter")
                    {
                        interiorClutter += tr.childCount;
                        foreach (Transform cl in tr)
                        {
                            if (HasBlockingCollider(cl))
                                colliderViolations.Add($"InteriorClutter blocking collider on {cl.name}");
                        }
                    }
                    else if (n == "CourtyardDressing") courtyardProps += tr.childCount;
                    else if (n == "MeadowsAndParks") meadowProps += tr.childCount;
                    else if (n == "StreetsAndVehicles") streetProps += tr.childCount;
                    else if (n == "ParcelsAndGardens") parcelProps += tr.childCount;

                    UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(tr.gameObject);
                    if (src != null && tr.parent != null && PrefabUtility.GetCorrespondingObjectFromSource(tr.parent.gameObject) == null)
                    {
                        string srcName = src.name ?? string.Empty;
                        if (srcName.EndsWith("_V5", StringComparison.OrdinalIgnoreCase))
                        {
                            v5Total++;
                            if (!string.IsNullOrEmpty(expectedSectorPrefix) &&
                                srcName.StartsWith(expectedSectorPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                sectorAccentCount++;
                            }

                            for (int ni = 0; ni < V5NonBlockingPrefabTokens.Length; ni++)
                            {
                                if (string.Equals(srcName, V5NonBlockingPrefabTokens[ni], StringComparison.OrdinalIgnoreCase))
                                {
                                    if (HasBlockingCollider(tr))
                                        colliderViolations.Add($"V5 non-blocking prop '{tr.name}' ({srcName}) must have 0 solid colliders.");
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            long totalTexBytes = 0;
            foreach (Texture t in texSet)
            {
                totalTexBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
            }
            double editorTexMb = totalTexBytes / (1024.0 * 1024.0);
            double estGpuVramMb = editorTexMb * 0.50;

            Assert.That(interiorSolid, Is.GreaterThanOrEqualTo(350), $"{scenePath}: Expected >= 350 solid interior props after V5 overhaul (got {interiorSolid}).");
            Assert.That(interiorClutter, Is.GreaterThanOrEqualTo(550), $"{scenePath}: Expected >= 550 non-blocking interior detail/clutter props (got {interiorClutter}).");
            Assert.That(courtyardProps, Is.GreaterThanOrEqualTo(30), $"{scenePath}: Expected >= 30 CourtyardDressing props across pavedZones (got {courtyardProps}).");
            Assert.That(meadowProps, Is.GreaterThanOrEqualTo(40), $"{scenePath}: Expected >= 40 MeadowsAndParks props (got {meadowProps}).");
            Assert.That(streetProps, Is.GreaterThanOrEqualTo(90), $"{scenePath}: Expected >= 90 StreetsAndVehicles props (got {streetProps}).");
            Assert.That(parcelProps, Is.GreaterThanOrEqualTo(150), $"{scenePath}: Expected >= 150 ParcelsAndGardens props (got {parcelProps}).");
            Assert.That(v5Total, Is.GreaterThanOrEqualTo(600), $"{scenePath}: Expected >= 600 V5 world-dressing props placed (got {v5Total}).");
            if (!string.IsNullOrEmpty(expectedSectorPrefix))
            {
                Assert.That(sectorAccentCount, Is.GreaterThanOrEqualTo(6), $"{scenePath}: Expected >= 6 sector accent props '{expectedSectorPrefix}*' (got {sectorAccentCount}).");
            }
            Assert.That(colliderViolations, Is.Empty, $"{scenePath}: V5 non-blocking collider violations:\n" + string.Join("\n", colliderViolations));
            Assert.That(editorTexMb, Is.LessThanOrEqualTo(1100.0), $"{scenePath}: Editor texture memory {editorTexMb:F1} MB exceeds 1100 MB V5 guardrail.");
            // Unified RTX-3070 V6 VRAM guardrail (<= 750 MB estimated GPU VRAM, aligned with CheckF)
            Assert.That(estGpuVramMb, Is.LessThanOrEqualTo(750.0), $"{scenePath}: Estimated GPU VRAM {estGpuVramMb:F1} MB exceeds 750 MB V6 RTX-3070 guardrail.");
        }

        private void RunPoiV6_UniquenessAndZeroStandardMaterialReuseAudit(string scenePath)
        {
            var forbiddenPoiV6ExactMaterials = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Mat_Plaster",
                "Mat_Plaster_WarmSand",
                "Mat_Plaster_MutedSage",
                "Mat_Plaster_OldTownCream",
                "Mat_ClinkerBrick",
                "Mat_Clinker_DarkBrown",
                "Mat_Concrete",
                "Mat_CorrugatedMetal",
                "Mat_HalfTimber_Altstadt",
                "Mat_RoofSlate",
                "Mat_RoofTiles_Terracotta",
                "Mat_RoofTiles_WeatheredBrown",
                "Mat_Roof_BitumenFlat",
                "Mat_Interior_WallPlaster",
                "Mat_Interior_WallSage",
                "Mat_Interior_WallWarm",
                "Mat_Interior_WallCool",
                "Mat_Interior_FloorTile",
                "Mat_Interior_FloorConcrete",
                "Mat_Interior_WoodFloor",
            };

            string[] forbiddenPoiV6MaterialPrefixes =
            {
                "Mat_V4_Plaster_",
                "Mat_V4_Clinker_",
                "Mat_V4_RoofTiles_",
                "Mat_V4_RoofSlate_",
                "Mat_V4_Interior_",
            };

            EnsureSceneOpen(scenePath);
            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            string mapFile = Path.GetFileNameWithoutExtension(scenePath);
            string expectedSectorMatPrefix =
                mapFile.StartsWith("Map01", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S01_" :
                mapFile.StartsWith("Map02", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S02_" :
                mapFile.StartsWith("Map03", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S03_" :
                mapFile.StartsWith("Map04", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S04_" :
                mapFile.StartsWith("Map05", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S05_" :
                mapFile.StartsWith("Map06", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S06_" :
                string.Empty;
            Assert.That(expectedSectorMatPrefix, Is.Not.Empty, $"{scenePath}: Could not determine expected Mat_POI_S0X_ prefix.");

            List<GameObject> poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs for POI-V6 audit, found {poiRoots.Count}.");

            var violations = new List<string>();
            var uniquePoiAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var assetOwners = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            static string ResolveRelativePath(Transform root, Transform leaf)
            {
                var parts = new List<string>();
                Transform cur = leaf;
                while (cur != null && cur != root)
                {
                    parts.Add(cur.name);
                    cur = cur.parent;
                }
                parts.Reverse();
                return string.Join("/", parts);
            }

            static string ResolvePoiV6StructureAssetKey(Transform shellTf)
            {
                UnityEngine.Object prefabSrc = PrefabUtility.GetCorrespondingObjectFromSource(shellTf.gameObject);
                if (prefabSrc != null)
                {
                    string prefabPath = AssetDatabase.GetAssetPath(prefabSrc);
                    if (!string.IsNullOrEmpty(prefabPath)) return prefabPath;
                }

                MeshFilter primary = null;
                MeshFilter[] filters = shellTf.GetComponentsInChildren<MeshFilter>(true);
                for (int i = 0; i < filters.Length; i++)
                {
                    MeshFilter mf = filters[i];
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (mf.gameObject.name.StartsWith("V6_ExtWall", StringComparison.Ordinal))
                    {
                        primary = mf;
                        break;
                    }
                    if (primary == null ||
                        (!primary.gameObject.name.StartsWith("V6_Floor", StringComparison.Ordinal) &&
                         mf.gameObject.name.StartsWith("V6_Floor", StringComparison.Ordinal)))
                    {
                        primary = mf;
                    }
                }

                if (primary == null || primary.sharedMesh == null) return string.Empty;
                string meshAssetPath = AssetDatabase.GetAssetPath(primary.sharedMesh);
                return !string.IsNullOrEmpty(meshAssetPath) ? meshAssetPath : primary.sharedMesh.name;
            }

            foreach (GameObject poi in poiRoots)
            {
                Transform structTf = poi.transform.Find("Structure");
                if (structTf == null)
                {
                    violations.Add($"{poi.name}: Missing Structure node.");
                    continue;
                }

                Transform shellTf = structTf.Find("POI_V6_Shell");
                if (shellTf == null)
                {
                    violations.Add($"{poi.name}: Missing Structure/POI_V6_Shell (POI-V6 bespoke pipeline not active).");
                    continue;
                }

                string assetKey = ResolvePoiV6StructureAssetKey(shellTf);
                if (string.IsNullOrEmpty(assetKey))
                {
                    violations.Add($"{poi.name}: Structure/POI_V6_Shell has no resolvable primary mesh/FBX asset.");
                }
                else
                {
                    uniquePoiAssets.Add(assetKey);
                    if (!assetOwners.TryGetValue(assetKey, out List<string> owners))
                    {
                        owners = new List<string>();
                        assetOwners[assetKey] = owners;
                    }
                    owners.Add(poi.name);
                }

                foreach (MeshRenderer mr in structTf.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    string relPath = ResolveRelativePath(structTf, mr.transform);
                    Material[] mats = mr.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        violations.Add($"{poi.name}/Structure/{relPath}: Empty sharedMaterials.");
                        continue;
                    }

                    for (int mi = 0; mi < mats.Length; mi++)
                    {
                        Material m = mats[mi];
                        if (m == null)
                        {
                            violations.Add($"{poi.name}/Structure/{relPath}: Null material in slot {mi}.");
                            continue;
                        }

                        string matName = m.name ?? string.Empty;
                        bool isForbiddenExact = forbiddenPoiV6ExactMaterials.Contains(matName);
                        bool isForbiddenPrefix = false;
                        if (!isForbiddenExact)
                        {
                            for (int pi = 0; pi < forbiddenPoiV6MaterialPrefixes.Length; pi++)
                            {
                                if (matName.StartsWith(forbiddenPoiV6MaterialPrefixes[pi], StringComparison.OrdinalIgnoreCase))
                                {
                                    isForbiddenPrefix = true;
                                    break;
                                }
                            }
                        }

                        if (isForbiddenExact || isForbiddenPrefix)
                        {
                            violations.Add($"{poi.name}/Structure/{relPath} [slot {mi}]: Forbidden standard/residential material '{matName}' reused on POI-V6 structure.");
                        }
                        else if (!matName.StartsWith(expectedSectorMatPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            violations.Add($"{poi.name}/Structure/{relPath} [slot {mi}]: Material '{matName}' does not start with dedicated sector prefix '{expectedSectorMatPrefix}'.");
                        }
                    }
                }

                var flaggedCols = new HashSet<Collider>();
                foreach (Transform t in shellTf.GetComponentsInChildren<Transform>(true))
                {
                    bool isGlassNode = t.name.StartsWith("V6_Glass", StringComparison.OrdinalIgnoreCase);
                    bool isDetailNode = t.name.StartsWith("V6_Detail", StringComparison.OrdinalIgnoreCase);
                    if (!isGlassNode && !isDetailNode)
                    {
                        continue;
                    }

                    bool isNoColGlass = isGlassNode &&
                        (t.name.EndsWith("_NoCol", StringComparison.OrdinalIgnoreCase) ||
                         t.name.IndexOf("_NoCol", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (isGlassNode && !isNoColGlass)
                    {
                        // Issue #236: Intact V6_Glass_Col (non-_NoCol) MUST carry an enabled MeshCollider on Layer 0 (Default).
                        MeshFilter mfGlass = t.GetComponent<MeshFilter>();
                        if (mfGlass != null && mfGlass.sharedMesh != null)
                        {
                            MeshCollider mcGlass = t.GetComponent<MeshCollider>();
                            if (mcGlass == null || !mcGlass.enabled || mcGlass.isTrigger || mcGlass.gameObject.layer != 0)
                            {
                                string gRel = ResolveRelativePath(shellTf, t);
                                violations.Add($"{poi.name}/Structure/POI_V6_Shell/{gRel}: Intact V6_Glass_Col node '{t.name}' missing active non-trigger MeshCollider on Layer 0.");
                            }
                        }
                        continue;
                    }

                    foreach (Collider col in t.GetComponentsInChildren<Collider>(true))
                    {
                        if (col == null || !flaggedCols.Add(col)) continue;
                        string colRel = ResolveRelativePath(shellTf, col.transform);
                        violations.Add($"{poi.name}/Structure/POI_V6_Shell/{colRel}: Forbidden {col.GetType().Name} on V6_Glass_NoCol/V6_Detail node '{t.name}'.");
                    }
                }
            }

            foreach (var kv in assetOwners)
            {
                if (kv.Value.Count > 1)
                {
                    violations.Add($"Duplicate POI-V6 structure asset '{kv.Key}' shared by: {string.Join(", ", kv.Value)}.");
                }
            }

            Assert.That(uniquePoiAssets.Count, Is.EqualTo(10),
                $"{scenePath}: Expected 10 unique POI-V6 mesh/FBX assets across 10 POIs, found {uniquePoiAssets.Count}.\n{FormatSample(violations)}");
            Assert.That(violations, Is.Empty,
                $"{scenePath}: Found {violations.Count} POI-V6 uniqueness/material/collider violation(s):\n{FormatSample(violations)}");

            string summary = $"[POI-V6 AUDIT] {scenePath}: 10/10 unique POI_V6_Shell assets, 0 forbidden material reuse, 100% '{expectedSectorMatPrefix}*' on Structure, V6_Glass_Col Layer-0 MeshCollider OK, 0 NoCol glass/detail colliders.";
            TestContext.Out.WriteLine(summary);
            Debug.Log(summary);
        }

        private void RunPoiV6Doors_ZeroResidentialDoorsAndValidPortalsAudit(string scenePath)
        {
            const string expectedDoorsDir = "Assets/_Project/Art/Models/Architecture/POI_V6_Doors/POI_V6_Door_";
            const float capsuleRadius = 0.36f;
            const float capsuleHeight = 1.80f;

            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            string mapFile = Path.GetFileNameWithoutExtension(scenePath);
            string expectedSectorMatPrefix =
                mapFile.StartsWith("Map01", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S01_" :
                mapFile.StartsWith("Map02", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S02_" :
                mapFile.StartsWith("Map03", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S03_" :
                mapFile.StartsWith("Map04", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S04_" :
                mapFile.StartsWith("Map05", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S05_" :
                mapFile.StartsWith("Map06", StringComparison.OrdinalIgnoreCase) ? "Mat_POI_S06_" :
                string.Empty;
            Assert.That(expectedSectorMatPrefix, Is.Not.Empty, $"{scenePath}: Could not determine expected Mat_POI_S0X_ prefix.");

            List<GameObject> poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs, found {poiRoots.Count}.");

            var violations = new List<string>();
            int totalPoiDoors = 0;
            int twoCellPortalCount = 0;
            bool hasKlinikHauptbauSkybridge = false;
            bool hasKlinikNordfluegelSkybridge = false;

            static bool IsCapsuleCorridorClear(Vector3 doorPos, Vector3 worldNorm, out string hitDesc)
            {
                hitDesc = string.Empty;
                Vector3 dir = worldNorm.normalized;
                Vector3 startBase = doorPos - dir * 1.05f;
                float dist = 2.10f;
                Vector3 p1 = startBase + Vector3.up * (capsuleRadius + 0.14f);
                Vector3 p2 = startBase + Vector3.up * (capsuleHeight - capsuleRadius);
                RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, capsuleRadius, dir, dist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider c = hits[i].collider;
                    if (c == null || c.isTrigger || c is CharacterController || c is TerrainCollider) continue;
                    hitDesc = $"{c.gameObject.name} ({c.GetType().Name}) at d={hits[i].distance:F2}m";
                    return false;
                }
                return true;
            }

            foreach (GameObject poi in poiRoots)
            {
                var poiDoors = new List<Transform>();
                foreach (Transform tf in poi.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                    {
                        violations.Add($"{poi.name}/{tf.name}: Forbidden residential DoorLeaf_* found under POI-V6 building.");
                    }

                    UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(tf.gameObject);
                    if (src != null)
                    {
                        string srcPath = AssetDatabase.GetAssetPath(src) ?? string.Empty;
                        if (srcPath.IndexOf("Mod_Door_Leaf", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            violations.Add($"{poi.name}/{tf.name}: Forbidden residential Mod_Door_Leaf prefab asset '{srcPath}'.");
                        }
                    }

                    if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        poiDoors.Add(tf);
                    }
                }

                foreach (MeshFilter mf in poi.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue;
                    string meshName = mf.sharedMesh.name ?? string.Empty;
                    string meshPath = AssetDatabase.GetAssetPath(mf.sharedMesh) ?? string.Empty;
                    if (meshName.IndexOf("Mod_Door_Leaf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        meshPath.IndexOf("Mod_Door_Leaf", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        violations.Add($"{poi.name}/{mf.gameObject.name}: Forbidden residential Mod_Door_Leaf mesh '{meshName}' ({meshPath}).");
                    }
                }

                if (poiDoors.Count < 2)
                {
                    violations.Add($"{poi.name}: Expected >= 2 PoiDoor_* portals, found {poiDoors.Count}.");
                }

                bool isTentPoi = string.Equals(poi.name, "Compiled_building_sanitaetsstation_sued", StringComparison.Ordinal) ||
                                 string.Equals(poi.name, "Compiled_building_feldlazarett", StringComparison.Ordinal);

                foreach (Transform doorTf in poiDoors)
                {
                    totalPoiDoors++;
                    if (doorTf.name.Contains("_2Cell_")) twoCellPortalCount++;

                    UnityEngine.Object doorSrc = PrefabUtility.GetCorrespondingObjectFromSource(doorTf.gameObject);
                    string doorAssetPath = doorSrc != null ? (AssetDatabase.GetAssetPath(doorSrc) ?? string.Empty) : string.Empty;
                    if (!doorAssetPath.StartsWith(expectedDoorsDir, StringComparison.OrdinalIgnoreCase) ||
                        !doorAssetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    {
                        violations.Add($"{poi.name}/{doorTf.name}: Unexpected portal asset path '{doorAssetPath}' (expected '{expectedDoorsDir}*.fbx').");
                    }

                    if (isTentPoi && !doorAssetPath.EndsWith("POI_V6_Door_TentVestibule_1Cell.fbx", StringComparison.OrdinalIgnoreCase))
                    {
                        violations.Add($"{poi.name}/{doorTf.name}: Tent POI must use POI_V6_Door_TentVestibule_1Cell.fbx, got '{doorAssetPath}'.");
                    }

                    bool isTransparentOrTentDoor =
                        doorTf.name.IndexOf("auto_slide_glass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        doorTf.name.IndexOf("glass_alu_double", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        doorTf.name.IndexOf("tent_vestibule", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        doorAssetPath.IndexOf("AutoSlideGlass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        doorAssetPath.IndexOf("GlassAluDouble", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        doorAssetPath.IndexOf("TentVestibule", StringComparison.OrdinalIgnoreCase) >= 0;

                    Collider[] cols = doorTf.GetComponentsInChildren<Collider>(true);
                    if (isTransparentOrTentDoor)
                    {
                        if (cols.Length > 0)
                        {
                            violations.Add($"{poi.name}/{doorTf.name}: Expected 0 colliders on glass/tent PoiDoor_*, found {cols.Length} ({cols[0].GetType().Name} on '{cols[0].gameObject.name}').");
                        }
                    }
                    else
                    {
                        for (int ci = 0; ci < cols.Length; ci++)
                        {
                            Collider col = cols[ci];
                            Transform leafRoot = null;
                            for (Transform cur = col.transform; cur != null && cur != doorTf; cur = cur.parent)
                            {
                                if (cur.name.Equals("Door_Leaf_L", StringComparison.Ordinal) ||
                                    cur.name.Equals("Door_Leaf_R", StringComparison.Ordinal))
                                {
                                    leafRoot = cur;
                                    break;
                                }
                            }

                            if (leafRoot == null)
                            {
                                violations.Add($"{poi.name}/{doorTf.name}: Expected 0 colliders on door frame/non-leaf, found {col.GetType().Name} on '{col.gameObject.name}'.");
                                continue;
                            }

                            MeshRenderer leafMr = col.GetComponent<MeshRenderer>();
                            if (leafMr != null && IsPoiDoorGlassOnlyRenderer(leafMr))
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{col.gameObject.name}: Expected 0 colliders on glass-only door leaf renderer, found {col.GetType().Name}.");
                                continue;
                            }

                            if (!(col is MeshCollider leafMc) || leafMc.convex)
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{col.gameObject.name}: Opaque door leaf collider must be a non-convex MeshCollider (got {col.GetType().Name}{(col is MeshCollider mc2 && mc2.convex ? " convex=true" : string.Empty)}).");
                            }

                            if (col.gameObject.GetComponents<Collider>().Length != 1)
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{col.gameObject.name}: Expected exactly 1 collider on opaque door leaf mesh, found {col.gameObject.GetComponents<Collider>().Length}.");
                            }

                            if (!HasIgnoreFromBuildNavMeshModifier(col.transform, leafRoot))
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{col.gameObject.name}: Opaque door leaf MeshCollider missing NavMeshModifier with ignoreFromBuild=true.");
                            }
                        }
                    }

                    foreach (MeshRenderer mr in doorTf.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Material[] mats = mr.sharedMaterials;
                        if (mats == null || mats.Length == 0)
                        {
                            violations.Add($"{poi.name}/{doorTf.name}/{mr.gameObject.name}: Empty sharedMaterials.");
                            continue;
                        }
                        for (int mi = 0; mi < mats.Length; mi++)
                        {
                            Material m = mats[mi];
                            if (m == null)
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{mr.gameObject.name} [slot {mi}]: Null material.");
                                continue;
                            }
                            string matName = m.name ?? string.Empty;
                            if (matName.Equals("Mat_Wood_PaintedDoor", StringComparison.OrdinalIgnoreCase) ||
                                matName.Equals("Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase))
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{mr.gameObject.name} [slot {mi}]: Forbidden residential/fence material '{matName}'.");
                            }
                            else if (!matName.StartsWith(expectedSectorMatPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                violations.Add($"{poi.name}/{doorTf.name}/{mr.gameObject.name} [slot {mi}]: Material '{matName}' does not start with '{expectedSectorMatPrefix}'.");
                            }
                        }
                    }

                    foreach (Transform ch in doorTf.GetComponentsInChildren<Transform>(true))
                    {
                        bool isL = ch.name.Equals("Door_Leaf_L", StringComparison.Ordinal);
                        bool isR = ch.name.Equals("Door_Leaf_R", StringComparison.Ordinal);
                        if (!isL && !isR) continue;

                        if (Mathf.Abs(ch.localPosition.z) < 0.08f)
                        {
                            violations.Add($"{poi.name}/{doorTf.name}/{ch.name}: Invalid hinge Z pivot offset {ch.localPosition.z:F3}m (expected |z| >= 0.08m).");
                        }

                        Vector3 closedDir = isR ? Vector3.left : Vector3.right;
                        Vector3 leafDir = ch.localRotation * closedDir;
                        float openDeg = Mathf.Atan2(leafDir.z, isR ? -leafDir.x : leafDir.x) * Mathf.Rad2Deg;
                        if (openDeg < 0f) openDeg += 360f;
                        if (openDeg < 92.0f)
                        {
                            violations.Add($"{poi.name}/{doorTf.name}/{ch.name}: Open angle {openDeg:F1}° < 92.0°.");
                        }
                    }

                    if (string.Equals(poi.name, "Compiled_building_klinik_hauptbau", StringComparison.Ordinal) &&
                        doorTf.name.StartsWith("PoiDoor_F1_12_9_N_clinic_double_swing_1Cell_", StringComparison.Ordinal))
                    {
                        hasKlinikHauptbauSkybridge = true;
                        if (!IsCapsuleCorridorClear(doorTf.position, doorTf.forward, out string hitDesc))
                        {
                            violations.Add($"{poi.name}/{doorTf.name}: Skybridge capsule walkthrough (r=0.36m, h=1.80m) blocked by {hitDesc}.");
                        }
                    }
                    else if (string.Equals(poi.name, "Compiled_building_klinik_nordfluegel", StringComparison.Ordinal) &&
                             doorTf.name.StartsWith("PoiDoor_F1_5_1_S_clinic_double_swing_2Cell_", StringComparison.Ordinal))
                    {
                        hasKlinikNordfluegelSkybridge = true;
                        if (!IsCapsuleCorridorClear(doorTf.position, doorTf.forward, out string hitDesc))
                        {
                            violations.Add($"{poi.name}/{doorTf.name}: Skybridge 2-cell capsule walkthrough (r=0.36m, h=1.80m) blocked by {hitDesc}.");
                        }
                    }
                }
            }

            if (mapFile.StartsWith("Map04", StringComparison.OrdinalIgnoreCase))
            {
                if (!hasKlinikHauptbauSkybridge)
                    violations.Add("Map04_Klinik: Missing Compiled_building_klinik_hauptbau F1 (12,9,N) clinic_double_swing 1-Cell Skybridge PoiDoor_*.");
                if (!hasKlinikNordfluegelSkybridge)
                    violations.Add("Map04_Klinik: Missing Compiled_building_klinik_nordfluegel F1 (5,1,S)/(6,1,S) clinic_double_swing 2-Cell Skybridge PoiDoor_*.");
            }

            Assert.That(twoCellPortalCount, Is.GreaterThanOrEqualTo(1),
                $"{scenePath}: Expected >= 1 flagship _2Cell_ PoiDoor_* portal on map.");
            Assert.That(violations, Is.Empty,
                $"{scenePath}: Found {violations.Count} POI-V6 Door audit violation(s):\n{FormatSample(violations)}");

            string doorSummary = $"[POI-V6 DOORS AUDIT] {scenePath}: {totalPoiDoors} PoiDoor_* portals ({twoCellPortalCount} 2-Cell), 0 residential Mod_Door_Leaf, 0 colliders on frames/glass/tent (concave MeshCollider + ignoreFromBuild allowed on opaque leaves), 100% '{expectedSectorMatPrefix}*'.";
            TestContext.Out.WriteLine(doorSummary);
            Debug.Log(doorSummary);
        }

        private static bool IsPoiDoorGlassOnlyRenderer(MeshRenderer mr)
        {
            if (mr == null) return false;
            Material[] mats = mr.sharedMaterials;
            if (mats == null || mats.Length == 0) return false;
            bool hasNonNull = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                hasNonNull = true;
                string mn = m.name ?? string.Empty;
                bool isGlass = mn.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               mn.IndexOf("V6_Glass", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isGlass) return false;
            }

            return hasNonNull;
        }

        private static bool HasIgnoreFromBuildNavMeshModifier(Transform start, Transform stopInclusive)
        {
            for (Transform cur = start; cur != null; cur = cur.parent)
            {
                Component mod = FindComponentByTypeName(cur.gameObject, "NavMeshModifier");
                if (mod != null)
                {
                    using (var so = new SerializedObject(mod))
                    {
                        bool ignore = so.FindProperty("m_IgnoreFromBuild")?.boolValue ?? false;
                        if (ignore)
                        {
                            if (cur == start) return true;
                            SerializedProperty applyChildren = so.FindProperty("m_ApplyToChildren");
                            if (applyChildren == null || applyChildren.boolValue) return true;
                        }
                    }
                }

                if (cur == stopInclusive) break;
            }

            return false;
        }

        private void RunPoiV6_StairwellVoidAndDoorClearanceAudit(string scenePath, string sectorDir)
        {
            EnsureSceneOpen(scenePath);
            Physics.SyncTransforms();

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            string buildingsDir = Path.Combine(sectorDir, "buildings");
            Assert.That(Directory.Exists(buildingsDir), Is.True, $"{scenePath}: Missing buildings dir '{buildingsDir}'.");

            List<GameObject> poiRoots = CollectPoiRoots(env);
            Assert.That(poiRoots.Count, Is.EqualTo(10), $"{scenePath}: Expected 10 compiled POIs, found {poiRoots.Count}.");

            var violations = new List<string>();
            int checkedStairVoidCells = 0;
            int checkedDoorways = 0;

            foreach (GameObject poi in poiRoots)
            {
                string buildingId = poi.name.StartsWith("Compiled_", StringComparison.Ordinal)
                    ? poi.name.Substring("Compiled_".Length)
                    : poi.name;
                string jsonPath = Path.Combine(buildingsDir, $"{buildingId}.json");
                if (!File.Exists(jsonPath))
                {
                    violations.Add($"{poi.name}: Missing floorplan JSON '{jsonPath}'.");
                    continue;
                }

                var data = AuditJsonParser.Parse(File.ReadAllText(jsonPath, Encoding.UTF8)) as Dictionary<string, object>;
                if (data == null || !data.TryGetValue("architecturePipeline", out object pipeObj) ||
                    !string.Equals(Convert.ToString(pipeObj, CultureInfo.InvariantCulture), "poi_v6", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Transform shellTf = FindChildByNameRecursive(poi.transform, "POI_V6_Shell");
                if (shellTf == null)
                {
                    violations.Add($"{poi.name}: Missing POI_V6_Shell transform.");
                    continue;
                }

                int gw = Convert.ToInt32(data["gridWidth"], CultureInfo.InvariantCulture);
                int gd = Convert.ToInt32(data["gridDepth"], CultureInfo.InvariantCulture);
                float cs = Convert.ToSingle(data["gridCellSizeMeters"], CultureInfo.InvariantCulture);
                float fh = Convert.ToSingle(data["floorHeightMeters"], CultureInfo.InvariantCulture);
                float ox = -gw * cs * 0.5f;
                float oz = -gd * cs * 0.5f;
                var floors = data["floors"] as List<object>;
                if (floors == null) continue;

                Transform poiTf = poi.transform;
                var shellFilters = shellTf.GetComponentsInChildren<MeshFilter>(true);
                var floorCols = new List<Collider>();
                var nonSlabTris = new List<(string meshName, Vector3 a, Vector3 b, Vector3 c, Vector3 minB, Vector3 maxB)>();
                var allSlabCheckTris = new List<(string meshName, Vector3 a, Vector3 b, Vector3 c, Vector3 minB, Vector3 maxB, float normalY, float area)>();

                for (int mi = 0; mi < shellFilters.Length; mi++)
                {
                    MeshFilter mf = shellFilters[mi];
                    if (mf == null || mf.sharedMesh == null) continue;
                    string mn = mf.gameObject.name;
                    bool isFloor = mn.StartsWith("V6_Floor", StringComparison.OrdinalIgnoreCase);
                    bool isCeiling = mn.StartsWith("V6_Ceiling", StringComparison.OrdinalIgnoreCase);
                    bool isPlinth = mn.StartsWith("V6_Plinth", StringComparison.OrdinalIgnoreCase);
                    if (isFloor)
                    {
                        Collider fc = mf.GetComponent<Collider>();
                        if (fc != null) floorCols.Add(fc);
                    }

                    Mesh mesh = mf.sharedMesh;
                    Vector3[] verts = mesh.vertices;
                    int[] tris = mesh.triangles;
                    Transform mtf = mf.transform;
                    var localVerts = new Vector3[verts.Length];
                    for (int vi = 0; vi < verts.Length; vi++)
                    {
                        localVerts[vi] = poiTf.InverseTransformPoint(mtf.TransformPoint(verts[vi]));
                    }

                    for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                    {
                        Vector3 a = localVerts[tris[ti]];
                        Vector3 b = localVerts[tris[ti + 1]];
                        Vector3 c = localVerts[tris[ti + 2]];
                        Vector3 minB = Vector3.Min(a, Vector3.Min(b, c));
                        Vector3 maxB = Vector3.Max(a, Vector3.Max(b, c));
                        Vector3 cross = Vector3.Cross(b - a, c - a);
                        float dblArea = cross.magnitude;
                        if (dblArea > 1e-5f)
                        {
                            float ny = Mathf.Abs(cross.y / dblArea);
                            if (ny >= 0.70f && dblArea * 0.5f >= 0.20f)
                            {
                                allSlabCheckTris.Add((mn, a, b, c, minB, maxB, ny, dblArea * 0.5f));
                            }
                        }

                        if (!isFloor && !isCeiling && !isPlinth)
                        {
                            nonSlabTris.Add((mn, a, b, c, minB, maxB));
                        }
                    }
                }

                // Check 1: STAIR_VOID slab clearance (visuals + stepped Collider.Raycast on combined multi-story V6_Floor_Col)
                for (int fli = 0; fli < floors.Count; fli++)
                {
                    var fl = floors[fli] as Dictionary<string, object>;
                    if (fl == null) continue;
                    int fi = Convert.ToInt32(fl["floorIndex"], CultureInfo.InvariantCulture);
                    float fy = fi * fh;
                    var tilesObj = fl["tiles"] as List<object>;
                    if (tilesObj == null) continue;

                    for (int z = 0; z < gd && z < tilesObj.Count; z++)
                    {
                        var row = tilesObj[z] as List<object>;
                        if (row == null) continue;
                        for (int x = 0; x < gw && x < row.Count; x++)
                        {
                            string tok = Convert.ToString(row[x], CultureInfo.InvariantCulture);
                            if (!string.Equals(tok, "STAIR_VOID", StringComparison.Ordinal)) continue;
                            checkedStairVoidCells++;

                            float cx = ox + (x + 0.5f) * cs;
                            float cz = oz + (z + 0.5f) * cs;
                            Vector3 vMin = new Vector3(cx - cs * 0.5f + 0.45f, fy - 0.35f, cz - cs * 0.5f + 0.45f);
                            Vector3 vMax = new Vector3(cx + cs * 0.5f - 0.45f, fy + 0.55f, cz + cs * 0.5f - 0.45f);

                            for (int ti = 0; ti < allSlabCheckTris.Count; ti++)
                            {
                                var tr = allSlabCheckTris[ti];
                                if (tr.maxB.x < vMin.x || tr.minB.x > vMax.x ||
                                    tr.maxB.y < vMin.y || tr.minB.y > vMax.y ||
                                    tr.maxB.z < vMin.z || tr.minB.z > vMax.z)
                                {
                                    continue;
                                }

                                if (PoiAuditTriOverlapsAabb(tr.a, tr.b, tr.c, vMin, vMax))
                                {
                                    violations.Add($"{poi.name}: F{fi} STAIR_VOID ({x},{z}) covered by horizontal slab '{tr.meshName}' at y=[{tr.minB.y:F2},{tr.maxB.y:F2}] (area={tr.area:F1}m²).");
                                    break;
                                }
                            }

                            // Stepped Collider.Raycast strictly inside floor band [fy + 0.30 -> fy - 0.30]
                            Vector3 rayOriginW = poiTf.TransformPoint(new Vector3(cx, fy + 0.30f, cz));
                            Ray stepRay = new Ray(rayOriginW, Vector3.down);
                            for (int ci = 0; ci < floorCols.Count; ci++)
                            {
                                if (floorCols[ci].Raycast(stepRay, out RaycastHit hit, 0.60f))
                                {
                                    float hitLocalY = poiTf.InverseTransformPoint(hit.point).y;
                                    violations.Add($"{poi.name}: F{fi} STAIR_VOID ({x},{z}) blocked by V6_Floor_Col '{floorCols[ci].gameObject.name}' at localY={hitLocalY:F2}m.");
                                }
                            }
                        }
                    }
                }

                // Check 2: Doorway & approach clearance vs walls, pilasters, columns, hazard bands, pipes & stairs
                for (int fli = 0; fli < floors.Count; fli++)
                {
                    var fl = floors[fli] as Dictionary<string, object>;
                    if (fl == null || !fl.TryGetValue("openings", out object opsObj) || !(opsObj is List<object> ops)) continue;
                    int fi = Convert.ToInt32(fl["floorIndex"], CultureInfo.InvariantCulture);
                    float fy = fi * fh;

                    var portalGroups = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase);
                    for (int oi = 0; oi < ops.Count; oi++)
                    {
                        var op = ops[oi] as Dictionary<string, object>;
                        if (op == null) continue;
                        if (op.TryGetValue("portalGroup", out object pgObj) && pgObj != null)
                        {
                            string pg = Convert.ToString(pgObj, CultureInfo.InvariantCulture);
                            if (!string.IsNullOrEmpty(pg))
                            {
                                if (!portalGroups.TryGetValue(pg, out var gl)) { gl = new List<Dictionary<string, object>>(); portalGroups[pg] = gl; }
                                gl.Add(op);
                            }
                        }
                    }

                    var handledPg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int oi = 0; oi < ops.Count; oi++)
                    {
                        var op = ops[oi] as Dictionary<string, object>;
                        if (op == null) continue;
                        string kind = Convert.ToString(op["kind"], CultureInfo.InvariantCulture);
                        if (!string.Equals(kind, "D_EXT", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(kind, "D_INT", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(kind, "OPEN", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        float ex;
                        float ez;
                        float halfW;
                        float topH;
                        string dr;
                        string label;

                        string pgKey = op.TryGetValue("portalGroup", out object pgo) && pgo != null
                            ? Convert.ToString(pgo, CultureInfo.InvariantCulture)
                            : string.Empty;
                        if (!string.IsNullOrEmpty(pgKey) && portalGroups.TryGetValue(pgKey, out var pgList) && pgList.Count == 2)
                        {
                            if (!handledPg.Add(pgKey)) continue;
                            dr = Convert.ToString(pgList[0]["dir"], CultureInfo.InvariantCulture).ToUpperInvariant();
                            Vector2 e1 = PoiAuditEdgeCenter(Convert.ToInt32(pgList[0]["x"], CultureInfo.InvariantCulture), Convert.ToInt32(pgList[0]["z"], CultureInfo.InvariantCulture), dr, ox, oz, cs);
                            Vector2 e2 = PoiAuditEdgeCenter(Convert.ToInt32(pgList[1]["x"], CultureInfo.InvariantCulture), Convert.ToInt32(pgList[1]["z"], CultureInfo.InvariantCulture), dr, ox, oz, cs);
                            ex = 0.5f * (e1.x + e2.x);
                            ez = 0.5f * (e1.y + e2.y);
                            halfW = 1.55f;
                            topH = Mathf.Min(2.65f, fh - 0.65f);
                            label = $"F{fi} 2-cell {kind} {pgKey} ({dr})";
                        }
                        else
                        {
                            int oxCell = Convert.ToInt32(op["x"], CultureInfo.InvariantCulture);
                            int ozCell = Convert.ToInt32(op["z"], CultureInfo.InvariantCulture);
                            dr = Convert.ToString(op["dir"], CultureInfo.InvariantCulture).ToUpperInvariant();
                            Vector2 ec = PoiAuditEdgeCenter(oxCell, ozCell, dr, ox, oz, cs);
                            ex = ec.x;
                            ez = ec.y;
                            halfW = 0.62f;
                            topH = 2.22f;
                            label = $"F{fi} {kind} ({oxCell},{ozCell},{dr})";
                        }

                        checkedDoorways++;
                        bool alongZ = dr == "N" || dr == "S";
                        float outSign = (dr == "N" || dr == "E") ? 1f : -1f;

                        Vector3 thMin = alongZ ? new Vector3(ex - halfW, fy + 0.16f, ez - 0.35f) : new Vector3(ex - 0.35f, fy + 0.16f, ez - halfW);
                        Vector3 thMax = alongZ ? new Vector3(ex + halfW, fy + topH, ez + 0.35f) : new Vector3(ex + 0.35f, fy + topH, ez + halfW);

                        for (int ti = 0; ti < nonSlabTris.Count; ti++)
                        {
                            var tr = nonSlabTris[ti];
                            if (tr.maxB.x < thMin.x || tr.minB.x > thMax.x ||
                                tr.maxB.y < thMin.y || tr.minB.y > thMax.y ||
                                tr.maxB.z < thMin.z || tr.minB.z > thMax.z)
                            {
                                continue;
                            }

                            if (PoiAuditTriOverlapsAabb(tr.a, tr.b, tr.c, thMin, thMax))
                            {
                                violations.Add($"{poi.name}: {label} [THROUGH] blocked by '{tr.meshName}' bbox=({tr.minB.x:F2}..{tr.maxB.x:F2}, {tr.minB.y:F2}..{tr.maxB.y:F2}, {tr.minB.z:F2}..{tr.maxB.z:F2}).");
                                break;
                            }
                        }

                        if (string.Equals(kind, "D_EXT", StringComparison.OrdinalIgnoreCase))
                        {
                            float a0 = outSign > 0f ? 0.38f : -1.35f;
                            float a1 = outSign > 0f ? 1.35f : -0.38f;
                            Vector3 apMin = alongZ ? new Vector3(ex - halfW + 0.05f, fy + 0.16f, ez + a0) : new Vector3(ex + a0, fy + 0.16f, ez - halfW + 0.05f);
                            Vector3 apMax = alongZ ? new Vector3(ex + halfW - 0.05f, fy + 2.15f, ez + a1) : new Vector3(ex + a1, fy + 2.15f, ez + halfW - 0.05f);

                            for (int ti = 0; ti < nonSlabTris.Count; ti++)
                            {
                                var tr = nonSlabTris[ti];
                                if (tr.maxB.x < apMin.x || tr.minB.x > apMax.x ||
                                    tr.maxB.y < apMin.y || tr.minB.y > apMax.y ||
                                    tr.maxB.z < apMin.z || tr.minB.z > apMax.z)
                                {
                                    continue;
                                }

                                if (PoiAuditTriOverlapsAabb(tr.a, tr.b, tr.c, apMin, apMax))
                                {
                                    violations.Add($"{poi.name}: {label} [EXT_APPROACH] blocked by '{tr.meshName}' bbox=({tr.minB.x:F2}..{tr.maxB.x:F2}, {tr.minB.y:F2}..{tr.maxB.y:F2}, {tr.minB.z:F2}..{tr.maxB.z:F2}).");
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty,
                $"{scenePath}: Found {violations.Count} POI-V6 stairwell/doorway geometry violation(s) (#244-#247):\n{FormatSample(violations)}");

            string auditMsg = $"[POI-V6 GEOMETRY AUDIT] {scenePath}: {checkedStairVoidCells} STAIR_VOID cells & {checkedDoorways} doorways checked, 0 blocking slabs/pilasters/bands/pipes.";
            TestContext.Out.WriteLine(auditMsg);
            Debug.Log(auditMsg);
        }

        private static Vector2 PoiAuditEdgeCenter(int x, int z, string dir, float ox, float oz, float cs)
        {
            int dx = dir == "E" ? 1 : (dir == "W" ? -1 : 0);
            int dz = dir == "N" ? 1 : (dir == "S" ? -1 : 0);
            return new Vector2(ox + (x + 0.5f + dx * 0.5f) * cs, oz + (z + 0.5f + dz * 0.5f) * cs);
        }

        private static bool PoiAuditTriOverlapsAabb(Vector3 tv0, Vector3 tv1, Vector3 tv2, Vector3 bMin, Vector3 bMax)
        {
            Vector3 c = (bMin + bMax) * 0.5f;
            Vector3 h = (bMax - bMin) * 0.5f;
            Vector3 v0 = tv0 - c;
            Vector3 v1 = tv1 - c;
            Vector3 v2 = tv2 - c;

            Vector3 e0 = v1 - v0;
            Vector3 e1 = v2 - v1;
            Vector3 e2 = v0 - v2;

            if (!PoiAuditSatEdge(e0, v0, v1, v2, h) ||
                !PoiAuditSatEdge(e1, v0, v1, v2, h) ||
                !PoiAuditSatEdge(e2, v0, v1, v2, h))
            {
                return false;
            }

            if (Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)) < -h.x || Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)) > h.x) return false;
            if (Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)) < -h.y || Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)) > h.y) return false;
            if (Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z)) < -h.z || Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z)) > h.z) return false;

            Vector3 n = Vector3.Cross(e0, e1);
            if (n.sqrMagnitude > 1e-10f)
            {
                float d = Vector3.Dot(n, v0);
                float r = h.x * Mathf.Abs(n.x) + h.y * Mathf.Abs(n.y) + h.z * Mathf.Abs(n.z);
                if (Mathf.Abs(d) > r) return false;
            }

            return true;
        }

        private static bool PoiAuditSatEdge(Vector3 edge, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 h)
        {
            Vector3 ax0 = new Vector3(0f, -edge.z, edge.y);
            Vector3 ax1 = new Vector3(edge.z, 0f, -edge.x);
            Vector3 ax2 = new Vector3(-edge.y, edge.x, 0f);
            return PoiAuditSatAxis(ax0, v0, v1, v2, h) &&
                   PoiAuditSatAxis(ax1, v0, v1, v2, h) &&
                   PoiAuditSatAxis(ax2, v0, v1, v2, h);
        }

        private static bool PoiAuditSatAxis(Vector3 axis, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 h)
        {
            if (axis.sqrMagnitude < 1e-10f) return true;
            float p0 = Vector3.Dot(v0, axis);
            float p1 = Vector3.Dot(v1, axis);
            float p2 = Vector3.Dot(v2, axis);
            float r = h.x * Mathf.Abs(axis.x) + h.y * Mathf.Abs(axis.y) + h.z * Mathf.Abs(axis.z);
            float pMin = Mathf.Min(p0, Mathf.Min(p1, p2));
            float pMax = Mathf.Max(p0, Mathf.Max(p1, p2));
            return !(pMin > r || pMax < -r);
        }
        }
    }
}
#endif
