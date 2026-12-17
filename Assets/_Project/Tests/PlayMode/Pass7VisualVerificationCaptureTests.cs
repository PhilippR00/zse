using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Captures visual verification screenshots for Pass 7 visible fixes (BUG-059, BUG-060, BUG-065, BUG-066, BUG-067)
    /// into Docs/Bugs/Screenshots/Pass7_Verify/.
    /// </summary>
    [TestFixture]
    public sealed class Pass7VisualVerificationCaptureTests
    {
        private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTest]
        public IEnumerator Capture_Pass7_HubAndMenuScreenshots_Bug059_And_Bug067()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                HubBunkerScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            // 1. BUG-067: Profile selection menu with SPIEL BEENDEN below OPTIONEN
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass7_Verify/05_bug067_main_menu_quit_button.png");

            // 2. BUG-059: Hub Armory Rack with 4 mixed weapons hanging vertically side-by-side
            HubBunkerLiveStageController stage = Object.FindAnyObjectByType<HubBunkerLiveStageController>();
            HubBunkerUiController hubUi = Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(stage, Is.Not.Null);
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            session.Profile.Stash.TryAdd("gun_carbine_556", 1);
            session.Profile.Stash.TryAdd("gun_shotgun_12g", 1);
            session.Profile.Stash.TryAdd("gun_smg_9mm", 1);
            session.Profile.Stash.TryAdd("melee_crowbar", 1);
            stage.ApplyFullState(
                session.Profile,
                cfg.CreateDefaultLoadoutSelection(),
                SectorCatalogConfig.Default(),
                "sec_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                null,
                null,
                snapAnimations: true);

            // Position a clean verification camera directly in front of the open Armory Rack
            if (hubUi != null && hubUi.Root != null)
            {
                hubUi.Root.style.display = DisplayStyle.None;
            }
            var camGo = new GameObject("Pass7_VerifyCam_Bug059");
            try
            {
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 45f;
                cam.depth = 100f;
                cam.transform.position = new Vector3(0.45f, 1.38f, 0.72f);
                cam.transform.LookAt(new Vector3(0.62f, 1.34f, 2.48f), Vector3.up);
                yield return null;
                yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass7_Verify/01_bug059_hub_armory_rack_vertical.png");
            }
            finally
            {
                Object.Destroy(camGo);
                if (hubUi != null && hubUi.Root != null)
                {
                    hubUi.Root.style.display = DisplayStyle.Flex;
                }
            }
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Capture_Pass7_RaidScreenshots_Bug060_Bug065_Bug066()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            HubOverlayController hubOverlay = Object.FindAnyObjectByType<HubOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // 1. BUG-060: ADS active -> hipfire crosshair hidden
            combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
            combat.SetAimDownSightsInput(true);
            float deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 < 0.9f)
            {
                yield return null;
            }
            yield return null;
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass7_Verify/02_bug060_ads_crosshair_hidden.png");
            combat.SetAimDownSightsInput(null);

            // 2. BUG-065: In-Raid Inventory with split stack & HALBIEREN button
            coord.RequestAddRaidLoot("ammo_9mm", 12, preferSecureContainer: false);
            GridItemPlacement ammoStack = null;
            for (int i = 0; i < coord.Session.CurrentRaid.BackpackGrid.Placements.Count; i++)
            {
                GridItemPlacement p = coord.Session.CurrentRaid.BackpackGrid.Placements[i];
                if (p != null && p.ItemId == "ammo_9mm" && p.Quantity >= 2)
                {
                    ammoStack = p;
                    break;
                }
            }
            coord.SetInventoryOverlayOpen(true);
            yield return null;
            if (ammoStack != null)
            {
                coord.RequestSplitRaidItem(false, ammoStack.InstanceId);
                yield return null;
            }
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass7_Verify/03_bug065_inventory_stack_split.png");
            coord.SetInventoryOverlayOpen(false);
            yield return null;

            // 3. BUG-066: Post-Exfil Raid Summary with MITSPIELER ZUSCHAUEN button visible
            coord.Session.CompleteExtraction(false, 94.5, 4);
            if (hubOverlay != null)
            {
                hubOverlay.SetCoopSpectateAvailability(true, "EXTRAHIERT · Warte auf aktive Mitspieler … (Fortschritt gespeichert)");
                hubOverlay.ApplySessionState(coord.Session);
            }
            yield return null;
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass7_Verify/04_bug066_post_exfil_summary_with_spectate.png");
#else
            yield return null;
#endif
        }

        private static IEnumerator CaptureScreenPng(string relativePath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
            {
                yield break;
            }

            try
            {
                string fullPath = Path.Combine(Directory.GetCurrentDirectory(), relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                Object.Destroy(tex);
            }
        }
    }
}
