using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode regression test for Issue #202:
    /// hiring crew specialists via the Crew tab immediately seats their V3 3D characters
    /// inside the Bunker mess table view while keeping legacy Mod_Crew_Spec_* placeholder items hidden.
    /// </summary>
    [TestFixture]
    public sealed class HubBunkerCrewSeatingPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_CrewSeating_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator CrewTab_HiringCrewMembers_ShowsSeated3DCharacters_AndHidesLegacyPlaceholderItems()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerLiveStageController stage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(stage, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("CrewSeatTester");
            app.Session.Profile.AddCredits(2000);
            app.Session.Profile.AddToStash("loot_canned_food", 6);
            app.Session.Profile.AddToStash("loot_water_bottle", 6);
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

            Assert.That(stage.RegisteredCrewCharacterCount, Is.EqualTo(5),
                "All 5 V3 crew characters must be registered even though they start inactive.");
            Assert.That(stage.ActiveCrewCharacterCount, Is.EqualTo(0));

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("tab-crew"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return null;

            // Exact Issue #202 repro: hire Sven Richter (crew_armor)
            ClickButton(ui.Root.Q<Button>("crew-hire-crew_armor"));
            yield return null;

            Assert.That(stage.ActiveCrewCharacterCount, Is.EqualTo(1));
            Assert.That(stage.IsCrewCharacterVisible("crew_armor"), Is.True,
                "CrewChar_Armor must appear seated at the bunker table immediately after hiring.");
            Assert.That(stage.IsCrewSpecBayVisible("crew_armor"), Is.False,
                "Legacy armor stand placeholder Mod_Crew_Spec_Armor must stay hidden.");

            GameObject armorGo = GameObject.Find("CrewChar_Armor");
            Assert.That(armorGo, Is.Not.Null);
            Vector3 armorHeadVp = sceneCtrl.HubCamera.WorldToViewportPoint(armorGo.transform.position + Vector3.up * 0.86f);
            Assert.That(armorHeadVp.z, Is.GreaterThan(1f));
            Assert.That(armorHeadVp.x, Is.InRange(0.20f, 0.80f));
            Assert.That(armorHeadVp.y, Is.InRange(0.48f, 0.88f));

            // Hire 3 more crew roles -> 4/4 active seated characters, 0 legacy items visible
            ClickButton(ui.Root.Q<Button>("crew-hire-crew_medic"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("crew-hire-crew_weapons"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("crew-hire-crew_cook"));
            yield return null;

            Assert.That(stage.ActiveCrewCharacterCount, Is.EqualTo(4));
            foreach (string hiredRole in new[] { "crew_medic", "crew_weapons", "crew_armor", "crew_cook" })
            {
                Assert.That(stage.IsCrewCharacterVisible(hiredRole), Is.True, $"{hiredRole} should be seated and visible.");
                Assert.That(stage.IsCrewSpecBayVisible(hiredRole), Is.False, $"Legacy prop for {hiredRole} must remain hidden.");
            }
            Assert.That(stage.IsCrewCharacterVisible("crew_mechanic"), Is.False);
            Assert.That(stage.IsCrewSpecBayVisible("crew_mechanic"), Is.False);

            // Dismiss Sven Richter -> hire Marek Kowalski (crew_mechanic)
            ClickButton(ui.Root.Q<Button>("crew-dismiss-crew_armor"));
            yield return null;
            Assert.That(stage.IsCrewCharacterVisible("crew_armor"), Is.False);
            Assert.That(stage.IsCrewSpecBayVisible("crew_armor"), Is.False);
            Assert.That(stage.ActiveCrewCharacterCount, Is.EqualTo(3));

            ClickButton(ui.Root.Q<Button>("crew-hire-crew_mechanic"));
            yield return null;
            Assert.That(stage.IsCrewCharacterVisible("crew_mechanic"), Is.True);
            Assert.That(stage.IsCrewSpecBayVisible("crew_mechanic"), Is.False);
            Assert.That(stage.ActiveCrewCharacterCount, Is.EqualTo(4));
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
