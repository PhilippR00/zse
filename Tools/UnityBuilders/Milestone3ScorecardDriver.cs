using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class Milestone3ScorecardDriver
{
    private static string _tempDir;

    public static string SetupMainMenuShowcase()
    {
        Application.runInBackground = true;

        if (string.IsNullOrEmpty(_tempDir))
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ZSE_Scorecard_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
        HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
        HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();

        if (app == null || sceneCtrl == null || ui == null)
        {
            throw new Exception("Hub_Bunker controllers not active in PlayMode.");
        }

        app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);

        // Seed 2 realistic survivor profiles so the Main Menu & Hub look rich and authentic
        ProfileSaveRecord p1 = app.CreateProfile("Viktor K.");
        p1.Credits = 840;
        p1.Xp = 720;
        p1.RaidsCompleted = 4;
        p1.RaidsExtracted = 3;
        p1.RaidsDied = 1;
        p1.Stash.Add(new ItemStack("loot_med_kit", 2));
        p1.Stash.Add(new ItemStack("loot_electronics", 2));
        p1.Stash.Add(new ItemStack("loot_canned_food", 3));

        ProfileSaveRecord p2 = app.CreateProfile("Elena W.");
        p2.Credits = 450;
        p2.Xp = 190;
        p2.RaidsCompleted = 1;
        p2.RaidsExtracted = 1;

        app.SaveStore.SaveCatalog(app.Catalog);
        app.SelectProfile(p1.ProfileId);

        ui.SetMainMenuVisible(true);
        sceneCtrl.PushStateToUi();
        sceneCtrl.SnapCameraToTargetPose();

        return "MainMenu showcase ready";
    }

    public static string ShowTabDeploy()
    {
        return SwitchToHubTab(HubBunkerTab.Deploy, "sector_01_lindenstrasse");
    }

    public static string ShowTabLoadout()
    {
        return SwitchToHubTab(HubBunkerTab.Loadout, null);
    }

    public static string ShowTabBunker()
    {
        return SwitchToHubTab(HubBunkerTab.Bunker, null);
    }

    public static string ShowTabTraders()
    {
        return SwitchToHubTab(HubBunkerTab.Traders, null);
    }

    public static string DeployIntoMap01()
    {
        Application.runInBackground = true;
        ZseGameApp app = ZseGameApp.Instance;
        if (app == null) throw new Exception("ZseGameApp missing.");
        app.SelectSector("sector_01_lindenstrasse");
        app.SetTimeOfDay(RaidTimeOfDayPreset.LateAutumnDay);
        if (!app.DeployToSelectedSector(loadScene: true))
        {
            throw new Exception("DeployToSelectedSector failed.");
        }
        return "Deploying to Map01_Lindenstrasse";
    }

    public static string FrameMap01InRaid()
    {
        Application.runInBackground = true;
        var player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
        var coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
        if (coord == null || player == null)
        {
            throw new Exception($"Map01_Lindenstrasse not loaded yet (scene={SceneManager.GetActiveScene().name}).");
        }

        var cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        player.transform.SetPositionAndRotation(new Vector3(-0.8f, 1.0f, -20.5f), Quaternion.Euler(0f, 16f, 0f));
        if (cc != null) cc.enabled = true;
        player.SyncLookFromTransform();
        player.ApplyLookDelta(new Vector2(0f, 22f)); // slight upward framing of Linden-Apotheke & street

        return $"Map01 InRaid framed (phase={coord.CurrentPhase}, persistent={coord.IsUsingPersistentGameApp})";
    }

    public static string CleanupTempSaveDir()
    {
        if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, true); } catch { }
            _tempDir = null;
        }
        return "Temp scorecard save cleaned";
    }

    private static string SwitchToHubTab(HubBunkerTab tab, string selectSectorId)
    {
        Application.runInBackground = true;
        ZseGameApp app = ZseGameApp.Instance;
        HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
        HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();

        if (app == null || sceneCtrl == null || ui == null)
        {
            throw new Exception("Hub_Bunker controllers missing.");
        }

        ui.SetMainMenuVisible(false);
        ui.SelectTab(tab, notify: true);
        if (!string.IsNullOrEmpty(selectSectorId))
        {
            app.SelectSector(selectSectorId);
        }
        sceneCtrl.PushStateToUi();
        sceneCtrl.SnapCameraToTargetPose();

        return $"Hub tab {tab} framed";
    }
}
