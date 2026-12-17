using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated UI Toolkit unit tests for OptionsModalController (BUG-049).
    /// Separated from scene-loading tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class Bug049OptionsModalUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string OptionsModalUxmlPath = "Assets/_Project/UI/Shared/OptionsModal.uxml";

        [UnityTest]
        public IEnumerator OptionsModal_GraphicsAudioControlsTabs_AndRaidPauseFlow_WorkCleanly()
        {
            var camGo = new GameObject("Bug049UiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var modalGo = new GameObject("Bug049OptionsModal");
            modalGo.SetActive(false);
            PanelRenderer pr = modalGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(OptionsModalUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            OptionsModalController ctrl = modalGo.AddComponent<OptionsModalController>();
            modalGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            GameDisplayMode? lastSelectedMode = null;
            GameSettingsState lastChangedSettings = null;
            int closeCount = 0;
            ctrl.DisplayModeSelected += mode => lastSelectedMode = mode;
            ctrl.SettingsChanged += (state, _) => lastChangedSettings = state;
            ctrl.Closed += () => closeCount++;

            Assert.That(ctrl.IsOpen, Is.False);
            Assert.That(ctrl.Root.Q("options-modal-backdrop").ClassListContains("hidden"), Is.True);

            // 1. Open directly in Options mode
            ctrl.OpenOptions(GameSettingsState.CreateDefault(), openedFromRaid: false);
            simulate.FrameUpdate();

            Assert.That(ctrl.IsOpen, Is.True);
            Assert.That(ctrl.IsShowingOptionsCard, Is.True);
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Graphics));
            Assert.That(ctrl.Root.Q("options-panel-graphics").ClassListContains("hidden"), Is.False);
            Assert.That(ctrl.Root.Q("options-panel-audio").ClassListContains("hidden"), Is.True);
            Assert.That(ctrl.Root.Q("options-panel-controls").ClassListContains("hidden"), Is.True);

            // Verify all 3 category tabs fit cleanly inside left nav rail without overlap
            Button tabGraphics = ctrl.Root.Q<Button>("options-tab-graphics");
            Button tabAudio = ctrl.Root.Q<Button>("options-tab-audio");
            Button tabControls = ctrl.Root.Q<Button>("options-tab-controls");
            Assert.That(tabGraphics.worldBound.yMax, Is.LessThanOrEqualTo(tabAudio.worldBound.yMin + 1f));
            Assert.That(tabAudio.worldBound.yMax, Is.LessThanOrEqualTo(tabControls.worldBound.yMin + 1f));

            // 2. Toggle to Windowed
            ClickButton(ctrl.Root.Q<Button>("options-display-windowed-btn"));
            simulate.FrameUpdate();

            Assert.That(lastSelectedMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(ctrl.Root.Q<Label>("options-display-active-pill").text, Is.EqualTo("FENSTERMODUS"));
            Assert.That(ctrl.Root.Q<Button>("options-display-windowed-btn").ClassListContains("options-segment-btn-active"), Is.True);
            Assert.That(ctrl.Root.Q<Button>("options-display-fullscreen-btn").ClassListContains("options-segment-btn-active"), Is.False);

            // 3. Switch to Audio tab and drive all 3 live sliders (Master, Effects/Sounds, Music)
            ClickButton(tabAudio);
            simulate.FrameUpdate();

            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Audio));
            Assert.That(ctrl.Root.Q("options-panel-audio").ClassListContains("hidden"), Is.False);
            Assert.That(ctrl.Root.Q("options-panel-graphics").ClassListContains("hidden"), Is.True);
            Assert.That(ctrl.Root.Q("options-panel-controls").ClassListContains("hidden"), Is.True);

            Slider masterSlider = ctrl.Root.Q<Slider>("options-audio-master-slider");
            Slider effectsSlider = ctrl.Root.Q<Slider>("options-audio-effects-slider");
            Slider musicSlider = ctrl.Root.Q<Slider>("options-audio-music-slider");
            Assert.That(masterSlider, Is.Not.Null);
            Assert.That(effectsSlider, Is.Not.Null);
            Assert.That(musicSlider, Is.Not.Null);
            Assert.That(masterSlider.worldBound.yMax, Is.LessThanOrEqualTo(effectsSlider.worldBound.yMin + 1f), "Master & Effects sliders overlap.");
            Assert.That(effectsSlider.worldBound.yMax, Is.LessThanOrEqualTo(musicSlider.worldBound.yMin + 1f), "Effects & Music sliders overlap.");

            masterSlider.value = 65f;
            effectsSlider.value = 40f;
            musicSlider.value = 25f;
            simulate.FrameUpdate();

            Assert.That(ctrl.Root.Q<Label>("options-audio-master-value").text, Is.EqualTo("65 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-effects-value").text, Is.EqualTo("40 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-music-value").text, Is.EqualTo("25 %"));
            Assert.That(lastChangedSettings, Is.Not.Null);
            Assert.That(lastChangedSettings.Audio.MasterVolume, Is.EqualTo(0.65f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.EffectsVolume, Is.EqualTo(0.40f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.MusicVolume, Is.EqualTo(0.25f).Within(0.01f));

            // 4. Switch to Controls tab ("STEUERUNG"): check default "1.00", comma/dot parse & Reset button
            ClickButton(tabControls);
            simulate.FrameUpdate();

            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Controls));
            Assert.That(ctrl.Root.Q("options-panel-controls").ClassListContains("hidden"), Is.False);
            Assert.That(ctrl.Root.Q("options-panel-audio").ClassListContains("hidden"), Is.True);

            TextField sensField = ctrl.Root.Q<TextField>("options-controls-mouse-sens-field");
            Button resetBtn = ctrl.Root.Q<Button>("options-controls-mouse-sens-reset-btn");
            Assert.That(sensField, Is.Not.Null);
            Assert.That(resetBtn, Is.Not.Null);
            Assert.That(sensField.value, Is.EqualTo("1.00"), "Default mouse sensitivity must be visibly pre-filled as 1.00.");
            Assert.That(sensField.worldBound.xMax, Is.LessThanOrEqualTo(resetBtn.worldBound.xMin + 1f), "Sensitivity field and Reset button overlap.");

            // Comma input "1,75"
            sensField.value = "1,75";
            Assert.That(ctrl.CommitMouseSensitivityInput(), Is.True);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.75"));
            Assert.That(lastChangedSettings.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.005f));

            // Invalid text reverts cleanly to active 1.75
            sensField.value = "nope";
            Assert.That(ctrl.CommitMouseSensitivityInput(), Is.False);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.75"));

            // Reset button restores 1.00
            ClickButton(resetBtn);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.00"));
            Assert.That(lastChangedSettings.Controls.MouseSensitivity, Is.EqualTo(1.00f).Within(0.005f));

            // 5. Switch back to Graphics and Fullscreen
            ClickButton(tabGraphics);
            simulate.FrameUpdate();
            ClickButton(ctrl.Root.Q<Button>("options-display-fullscreen-btn"));
            simulate.FrameUpdate();

            Assert.That(lastSelectedMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(ctrl.Root.Q<Label>("options-display-active-pill").text, Is.EqualTo("VOLLBILD"));

            // 6. Close via Done button
            ClickButton(ctrl.Root.Q<Button>("options-btn-done"));
            simulate.FrameUpdate();

            Assert.That(ctrl.IsOpen, Is.False);
            Assert.That(closeCount, Is.EqualTo(1));
            Assert.That(ctrl.Root.Q("options-modal-backdrop").pickingMode, Is.EqualTo(PickingMode.Ignore));

            // 7. Verify Raid Pause Menu flow
            ctrl.OpenRaidPauseMenu(GameSettingsState.CreateDefault());
            simulate.FrameUpdate();

            Assert.That(ctrl.IsShowingRaidPauseMenu, Is.True);
            Assert.That(ctrl.Root.Q("options-raid-pause-card").ClassListContains("hidden"), Is.False);

            ClickButton(ctrl.Root.Q<Button>("raid-pause-options-button"));
            simulate.FrameUpdate();
            Assert.That(ctrl.IsShowingOptionsCard, Is.True);
            Assert.That(ctrl.Root.Q<Button>("options-btn-back-pause").ClassListContains("hidden"), Is.False);

            ClickButton(ctrl.Root.Q<Button>("options-btn-back-pause"));
            simulate.FrameUpdate();
            Assert.That(ctrl.IsShowingRaidPauseMenu, Is.True);

            ClickButton(ctrl.Root.Q<Button>("raid-pause-resume-button"));
            simulate.FrameUpdate();
            Assert.That(ctrl.IsOpen, Is.False);

            UnityEngine.Object.Destroy(modalGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }

    /// <summary>
    /// End-to-end scene integration tests for BUG-049:
    /// Main Menu &amp; Hub Topbar options entry, layout safety, atomic JSON persistence roundtrip,
    /// and In-Raid Pause/Options overlay without altering Time.timeScale.
    /// </summary>
    [TestFixture]
    public sealed class Bug049OptionsIntegrationPlayModeTests
    {
        private string _tempRoot;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZSE_Bug049_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.volume = 1f;
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator Bug049_MainMenuAndHubOptions_PersistAcrossReload_AndTopbarHasNoOverlap()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(optionsModal, Is.Not.Null, "OptionsModalUI must be wired in Hub_Bunker.unity.");

            string profilesDir = Path.Combine(_tempRoot, "ZSE_Profiles");
            string settingsDir = Path.Combine(_tempRoot, "ZSE_Settings");
            app.ConfigureIsolatedSaveStore(profilesDir, reloadCatalog: true);
            app.ConfigureIsolatedSettingsStore(settingsDir, reloadSettings: true);
            app.CreateProfile("OptionsTester");
            sceneCtrl.PushStateToUi();
            yield return null;

            // 1. Open Options from Main Menu
            Button menuOptBtn = hubUi.Root.Q<Button>("menu-options-button");
            Assert.That(menuOptBtn, Is.Not.Null, "Main menu OPTIONEN button missing.");
            ClickButton(menuOptBtn);
            yield return null;

            Assert.That(optionsModal.IsOpen, Is.True);
            Assert.That(optionsModal.ActiveCategory, Is.EqualTo(OptionsCategory.Graphics));

            // 2. Toggle to Windowed & verify persistence roundtrip on disk
            ClickButton(optionsModal.Root.Q<Button>("options-display-windowed-btn"));
            yield return null;

            Assert.That(app.GameSettings.DisplayMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(app.LastAppliedDisplay.FullScreenMode, Is.EqualTo(FullScreenMode.Windowed));
            Assert.That(File.Exists(app.SettingsStore.SettingsFilePath), Is.True);

            var freshStore = new GameSettingsStore(settingsDir);
            GameSettingsState reloaded = freshStore.Load();
            Assert.That(reloaded.DisplayMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(reloaded.WindowWidth, Is.EqualTo(GameSettingsState.DefaultWindowWidth));
            Assert.That(reloaded.WindowHeight, Is.EqualTo(GameSettingsState.DefaultWindowHeight));

            // 3. Click Audio tab
            ClickButton(optionsModal.Root.Q<Button>("options-tab-audio"));
            yield return null;
            Assert.That(optionsModal.ActiveCategory, Is.EqualTo(OptionsCategory.Audio));
            Assert.That(optionsModal.Root.Q("options-panel-audio").ClassListContains("hidden"), Is.False);

            // 4. Close modal and enter Hub
            ClickButton(optionsModal.Root.Q<Button>("options-btn-done"));
            yield return null;
            Assert.That(optionsModal.IsOpen, Is.False);

            ClickButton(hubUi.Root.Q<Button>("enter-hub-button"));
            yield return null;
            yield return null;

            // 5. Verify Hub Topbar layout safety for OPTIONEN button
            VisualElement topBar = hubUi.Root.Q("hub-top-bar");
            VisualElement navStrip = hubUi.Root.Q("hub-nav-strip");
            Label raidsBadge = hubUi.Root.Q<Label>("hub-raids-value");
            Button hubOptBtn = hubUi.Root.Q<Button>("hub-options-button");

            Assert.That(topBar, Is.Not.Null);
            Assert.That(hubOptBtn, Is.Not.Null, "Hub topbar OPTIONEN button missing.");
            Rect barRect = topBar.worldBound;
            Rect btnRect = hubOptBtn.worldBound;
            Rect navRect = navStrip.worldBound;
            Rect raidsRect = raidsBadge.worldBound;

            Assert.That(btnRect.width, Is.GreaterThanOrEqualTo(60f), $"Hub OPTIONEN button collapsed: {btnRect.width:F1}px");
            Assert.That(btnRect.height, Is.GreaterThanOrEqualTo(24f), $"Hub OPTIONEN button squished: {btnRect.height:F1}px");
            Assert.That(btnRect.xMax, Is.LessThanOrEqualTo(barRect.xMax + 1.5f), "Hub OPTIONEN button clipped on right edge of topbar.");
            Assert.That(btnRect.xMin, Is.GreaterThanOrEqualTo(raidsRect.xMax - 1.5f), "Hub OPTIONEN button overlaps raids badge.");
            Assert.That(navRect.xMax, Is.LessThanOrEqualTo(raidsRect.xMin + 1.5f), "Hub nav strip overlaps resource badges.");

            // 6. Open Options from Hub Topbar, verify Windowed persisted, toggle back to Fullscreen
            ClickButton(hubOptBtn);
            yield return null;
            Assert.That(optionsModal.IsOpen, Is.True);
            Assert.That(optionsModal.CurrentSettings.DisplayMode, Is.EqualTo(GameDisplayMode.Windowed));

            ClickButton(optionsModal.Root.Q<Button>("options-display-fullscreen-btn"));
            yield return null;
            Assert.That(app.GameSettings.DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(app.LastAppliedDisplay.FullScreenMode, Is.EqualTo(FullScreenMode.FullScreenWindow));
            Assert.That(freshStore.Load().DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));

            ClickButton(optionsModal.Root.Q<Button>("options-btn-close"));
            yield return null;
            Assert.That(optionsModal.IsOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator Bug049_InRaidOptionsPauseOverlay_UnlocksCursorAndNeverZeroesTimeScale()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.OptionsModal, Is.Not.Null, "OptionsModalUI must be wired in Map01_Lindenstrasse.unity.");
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));

            coord.SetOptionsModalOpen(true);
            yield return null;

            Assert.That(coord.IsOptionsModalOpen, Is.True);
            Assert.That(coord.OptionsModal.IsShowingRaidPauseMenu, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f), "Raid pause/options must NEVER pause Time.timeScale (Co-op safety).");
            if (coord.PlayerController != null)
            {
                Assert.That(coord.PlayerController.IsInventoryOverlayOpen, Is.True, "Camera look & movement must be locked while Raid options are open.");
                Assert.That(coord.PlayerController.IsCursorLocked, Is.False, "Cursor must be unlocked while Raid options are open.");
            }

            // Open full Options card from Raid Pause card
            ClickButton(coord.OptionsModal.Root.Q<Button>("raid-pause-options-button"));
            yield return null;
            Assert.That(coord.OptionsModal.IsShowingOptionsCard, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));

            // Close and verify gameplay resumes cleanly
            ClickButton(coord.OptionsModal.Root.Q<Button>("options-btn-done"));
            yield return null;

            Assert.That(coord.IsOptionsModalOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));
            if (coord.PlayerController != null)
            {
                Assert.That(coord.PlayerController.IsInventoryOverlayOpen, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator Bug055_OptionsAudioAndControls_LiveApplyPersist_AndCaptureVerifyScreenshots()
        {
            AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(optionsModal, Is.Not.Null);

            string profilesDir = Path.Combine(_tempRoot, "ZSE_Profiles_Bug055");
            string settingsDir = Path.Combine(_tempRoot, "ZSE_Settings_Bug055");
            app.ConfigureIsolatedSaveStore(profilesDir, reloadCatalog: true);
            app.ConfigureIsolatedSettingsStore(settingsDir, reloadSettings: true);
            app.CreateProfile("Bug055Tester");
            sceneCtrl.PushStateToUi();
            yield return null;

            // 1. Open Options -> Audio tab
            ClickButton(hubUi.Root.Q<Button>("menu-options-button"));
            yield return null;
            ClickButton(optionsModal.Root.Q<Button>("options-tab-audio"));
            yield return null;
            yield return null;

            Slider masterSlider = optionsModal.Root.Q<Slider>("options-audio-master-slider");
            Slider effectsSlider = optionsModal.Root.Q<Slider>("options-audio-effects-slider");
            Slider musicSlider = optionsModal.Root.Q<Slider>("options-audio-music-slider");
            masterSlider.value = 70f;
            effectsSlider.value = 45f;
            musicSlider.value = 30f;
            yield return null;
            yield return null;

            Assert.That(AudioListener.volume, Is.EqualTo(0.70f).Within(0.01f),
                "BUG-055: Master slider must immediately update AudioListener.volume.");
            Assert.That(app.GameSettings.Audio.EffectsVolume, Is.EqualTo(0.45f).Within(0.01f));
            Assert.That(app.GameSettings.Audio.MusicVolume, Is.EqualTo(0.30f).Within(0.01f));

            // Capture verification screenshot for Audio tab
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass6_Verify/02_bug055_options_audio_sliders.png");

            // 2. Switch to Controls tab ("STEUERUNG"), verify default 1.00, set "1,75"
            ClickButton(optionsModal.Root.Q<Button>("options-tab-controls"));
            yield return null;
            yield return null;

            TextField sensField = optionsModal.Root.Q<TextField>("options-controls-mouse-sens-field");
            Assert.That(sensField.value, Is.EqualTo("1.00"));
            sensField.value = "1,75";
            Assert.That(optionsModal.CommitMouseSensitivityInput(), Is.True);
            yield return null;
            yield return null;

            Assert.That(app.GameSettings.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.005f));

            // Capture verification screenshot for Controls tab
            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass6_Verify/03_bug055_options_controls_mouse_sens.png");

            // Verify JSON persistence on disk
            var freshStore = new GameSettingsStore(settingsDir);
            GameSettingsState persisted = freshStore.Load();
            Assert.That(persisted.Audio.MasterVolume, Is.EqualTo(0.70f).Within(0.01f));
            Assert.That(persisted.Audio.EffectsVolume, Is.EqualTo(0.45f).Within(0.01f));
            Assert.That(persisted.Audio.MusicVolume, Is.EqualTo(0.30f).Within(0.01f));
            Assert.That(persisted.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.005f));

            // 3. Load Map01_Lindenstrasse and verify ZseProceduralAudio & ThirdPersonCapsuleController live-apply persisted settings!
            AsyncOperation loadRaid = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (!loadRaid.isDone) yield return null;
            yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ZseProceduralAudio procAudio = UnityEngine.Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.PlayerController, Is.Not.Null);
            Assert.That(procAudio, Is.Not.Null);

            Assert.That(AudioListener.volume, Is.EqualTo(0.70f).Within(0.01f));
            Assert.That(procAudio.CurrentEffectsGain, Is.EqualTo(0.45f).Within(0.01f));
            Assert.That(procAudio.CurrentMusicGain, Is.EqualTo(0.30f).Within(0.01f));
            Assert.That(coord.PlayerController.MouseSensitivityMultiplier, Is.EqualTo(1.75f).Within(0.005f));

            // Verify ApplyLookDelta scales linearly with MouseSensitivityMultiplier
            float yawStart = coord.PlayerController.CurrentYawDegrees;
            coord.PlayerController.ApplyLookDelta(new Vector2(20f, 0f));
            float deltaAt175 = Mathf.DeltaAngle(yawStart, coord.PlayerController.CurrentYawDegrees);

            // Live-reset to 1.00 via in-raid Options -> STEUERUNG -> STANDARD
            coord.SetOptionsModalOpen(true, directToOptions: true);
            yield return null;
            ClickButton(coord.OptionsModal.Root.Q<Button>("options-tab-controls"));
            yield return null;
            ClickButton(coord.OptionsModal.Root.Q<Button>("options-controls-mouse-sens-reset-btn"));
            yield return null;
            ClickButton(coord.OptionsModal.Root.Q<Button>("options-btn-done"));
            yield return null;

            Assert.That(coord.PlayerController.MouseSensitivityMultiplier, Is.EqualTo(1.00f).Within(0.005f));
            float yawResetStart = coord.PlayerController.CurrentYawDegrees;
            coord.PlayerController.ApplyLookDelta(new Vector2(20f, 0f));
            float deltaAt100 = Mathf.DeltaAngle(yawResetStart, coord.PlayerController.CurrentYawDegrees);
            Assert.That(deltaAt100, Is.GreaterThan(0.5f));
            Assert.That(deltaAt175 / deltaAt100, Is.EqualTo(1.75f).Within(0.02f),
                "BUG-055: MouseSensitivity 1.75 must scale ApplyLookDelta yaw by exactly 1.75x.");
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
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }
}
