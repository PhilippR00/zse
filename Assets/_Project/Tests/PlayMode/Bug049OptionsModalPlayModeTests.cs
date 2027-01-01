using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated UI Toolkit unit tests for OptionsModalController (BUG-049 + Issue #35 5-tab overhaul).
    /// Separated from scene-loading tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class Bug049OptionsModalUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string OptionsModalUxmlPath = "Assets/_Project/UI/Shared/OptionsModal.uxml";

        [UnityTest]
        public IEnumerator OptionsModal_AllFiveTabs_4KResolution_ResetDefaults_AndRaidPauseFlow_WorkCleanly()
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

            // 1. Open directly in Options mode (defaults to ANZEIGE / Display tab)
            ctrl.OpenOptions(GameSettingsState.CreateDefault(), openedFromRaid: false);
            simulate.FrameUpdate();

            Assert.That(ctrl.IsOpen, Is.True);
            Assert.That(ctrl.IsShowingOptionsCard, Is.True);
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Display));
            Assert.That(ctrl.Root.Q("options-panel-display").ClassListContains("hidden"), Is.False);
            Assert.That(ctrl.Root.Q("options-panel-graphics").ClassListContains("hidden"), Is.True);
            Assert.That(ctrl.Root.Q("options-panel-audio").ClassListContains("hidden"), Is.True);
            Assert.That(ctrl.Root.Q("options-panel-controls").ClassListContains("hidden"), Is.True);
            Assert.That(ctrl.Root.Q("options-panel-gameplay").ClassListContains("hidden"), Is.True);

            // Verify all 5 horizontal top tabs sit side-by-side without overlap
            Button tabDisplay = ctrl.Root.Q<Button>("options-tab-display");
            Button tabGraphics = ctrl.Root.Q<Button>("options-tab-graphics");
            Button tabAudio = ctrl.Root.Q<Button>("options-tab-audio");
            Button tabControls = ctrl.Root.Q<Button>("options-tab-controls");
            Button tabGameplay = ctrl.Root.Q<Button>("options-tab-gameplay");
            Assert.That(tabDisplay.worldBound.xMax, Is.LessThanOrEqualTo(tabGraphics.worldBound.xMin + 1f));
            Assert.That(tabGraphics.worldBound.xMax, Is.LessThanOrEqualTo(tabAudio.worldBound.xMin + 1f));
            Assert.That(tabAudio.worldBound.xMax, Is.LessThanOrEqualTo(tabControls.worldBound.xMin + 1f));
            Assert.That(tabControls.worldBound.xMax, Is.LessThanOrEqualTo(tabGameplay.worldBound.xMin + 1f));

            // 2. Display tab: 4K resolution, display modes, VSync, FPS limit, FOV
            DropdownField resDropdown = ctrl.Root.Q<DropdownField>("options-display-resolution-dropdown");
            Assert.That(resDropdown, Is.Not.Null);
            string fourKLabel = GameSettingsState.FormatResolutionLabel(3840, 2160);
            Assert.That(resDropdown.choices, Does.Contain(fourKLabel));
            resDropdown.value = fourKLabel;
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.WindowWidth, Is.EqualTo(3840));
            Assert.That(lastChangedSettings.WindowHeight, Is.EqualTo(2160));
            Assert.That(lastChangedSettings.UseNativeResolutionInFullscreen, Is.False);

            ClickButton(ctrl.Root.Q<Button>("options-display-exclusive-btn"));
            simulate.FrameUpdate();
            Assert.That(lastSelectedMode, Is.EqualTo(GameDisplayMode.ExclusiveFullscreen));
            Assert.That(ctrl.Root.Q<Label>("options-display-active-pill").text, Is.EqualTo("EXKLUSIV"));

            ClickButton(ctrl.Root.Q<Button>("options-display-windowed-btn"));
            simulate.FrameUpdate();
            Assert.That(lastSelectedMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(ctrl.Root.Q<Label>("options-display-active-pill").text, Is.EqualTo("FENSTERMODUS"));
            Assert.That(ctrl.Root.Q<Button>("options-display-windowed-btn").ClassListContains("options-segment-btn-active"), Is.True);
            Assert.That(ctrl.Root.Q<Button>("options-display-fullscreen-btn").ClassListContains("options-segment-btn-active"), Is.False);

            Toggle vsyncToggle = ctrl.Root.Q<Toggle>("options-display-vsync-toggle");
            Button fps60Btn = ctrl.Root.Q<Button>("options-display-fps-60-btn");
            Button fps120Btn = ctrl.Root.Q<Button>("options-display-fps-120-btn");
            Button fps144Btn = ctrl.Root.Q<Button>("options-display-fps-144-btn");
            Button fpsUnlimitedBtn = ctrl.Root.Q<Button>("options-display-fps-unlimited-btn");
            Slider fovSlider = ctrl.Root.Q<Slider>("options-display-fov-slider");

            // Issue #49: Legacy dropdown replaced by 4 always-clickable segmented buttons (60, 120, 144, UNBEGRENZT)
            Assert.That(ctrl.Root.Q<DropdownField>("options-display-fps-dropdown"), Is.Null);
            Assert.That(fps60Btn, Is.Not.Null);
            Assert.That(fps120Btn, Is.Not.Null);
            Assert.That(fps144Btn, Is.Not.Null);
            Assert.That(fpsUnlimitedBtn, Is.Not.Null);
            Assert.That(vsyncToggle.value, Is.True);
            Assert.That(fps60Btn.enabledSelf, Is.True);
            Assert.That(fps120Btn.enabledSelf, Is.True);
            Assert.That(fps144Btn.enabledSelf, Is.True);
            Assert.That(fpsUnlimitedBtn.enabledSelf, Is.True);
            Assert.That(fpsUnlimitedBtn.ClassListContains("options-segment-btn-active"), Is.True);
            Assert.That(fps60Btn.worldBound.xMax, Is.LessThanOrEqualTo(fps120Btn.worldBound.xMin + 1f));
            Assert.That(fps120Btn.worldBound.xMax, Is.LessThanOrEqualTo(fps144Btn.worldBound.xMin + 1f));
            Assert.That(fps144Btn.worldBound.xMax, Is.LessThanOrEqualTo(fpsUnlimitedBtn.worldBound.xMin + 1f));
            VisualElement optionsCard = ctrl.Root.Q("options-modal-card");
            Assert.That(fpsUnlimitedBtn.worldBound.xMax, Is.LessThanOrEqualTo(optionsCard.worldBound.xMax + 1f));

            // Clicking 60 while VSync is ON works immediately and disables VSync
            ClickButton(fps60Btn);
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.VSyncEnabled, Is.False);
            Assert.That(vsyncToggle.value, Is.False);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(60));
            Assert.That(fps60Btn.ClassListContains("options-segment-btn-active"), Is.True);
            DisplayApplyOutcome apply60 = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(apply60.VSyncEnabled, Is.False);
            Assert.That(apply60.TargetFrameRate, Is.EqualTo(60));

            // Turning VSync ON keeps all 4 buttons clickable while applier yields targetFrameRate -1
            vsyncToggle.value = true;
            simulate.FrameUpdate();
            Assert.That(fps60Btn.enabledSelf, Is.True);
            Assert.That(fps120Btn.enabledSelf, Is.True);
            Assert.That(fps144Btn.enabledSelf, Is.True);
            Assert.That(fpsUnlimitedBtn.enabledSelf, Is.True);
            DisplayApplyOutcome applyVsyncOn = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(applyVsyncOn.VSyncEnabled, Is.True);
            Assert.That(applyVsyncOn.TargetFrameRate, Is.EqualTo(-1));

            // Clicking 120 while VSync is ON disables VSync and sets 120 FPS
            ClickButton(fps120Btn);
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.VSyncEnabled, Is.False);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(120));
            Assert.That(fps120Btn.ClassListContains("options-segment-btn-active"), Is.True);
            DisplayApplyOutcome apply120 = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(apply120.VSyncEnabled, Is.False);
            Assert.That(apply120.TargetFrameRate, Is.EqualTo(120));

            // Clicking Unbegrenzt with VSync ON leaves VSync ON; with VSync OFF leaves VSync OFF
            vsyncToggle.value = true;
            simulate.FrameUpdate();
            ClickButton(fpsUnlimitedBtn);
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.VSyncEnabled, Is.True);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(0));
            Assert.That(fpsUnlimitedBtn.ClassListContains("options-segment-btn-active"), Is.True);
            DisplayApplyOutcome applyUnlimitedVsync = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(applyUnlimitedVsync.VSyncEnabled, Is.True);
            Assert.That(applyUnlimitedVsync.TargetFrameRate, Is.EqualTo(-1));

            vsyncToggle.value = false;
            simulate.FrameUpdate();
            ClickButton(fpsUnlimitedBtn);
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.VSyncEnabled, Is.False);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(0));
            DisplayApplyOutcome applyUnlimited = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(applyUnlimited.VSyncEnabled, Is.False);
            Assert.That(applyUnlimited.TargetFrameRate, Is.EqualTo(-1));

            // Clicking 144 while VSync is ON disables VSync and sets 144 FPS
            vsyncToggle.value = true;
            simulate.FrameUpdate();
            ClickButton(fps144Btn);
            fovSlider.value = 90f;
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.VSyncEnabled, Is.False);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(144));
            Assert.That(fps144Btn.ClassListContains("options-segment-btn-active"), Is.True);
            DisplayApplyOutcome apply144 = DisplaySettingsApplier.ComputeApplyRequest(lastChangedSettings, 1920, 1080);
            Assert.That(apply144.VSyncEnabled, Is.False);
            Assert.That(apply144.TargetFrameRate, Is.EqualTo(144));
            Assert.That(lastChangedSettings.FieldOfView, Is.EqualTo(90f).Within(0.1f));
            Assert.That(ctrl.Root.Q<Label>("options-display-fov-value").text, Is.EqualTo("90°"));

            // 3. Graphics tab: Preset -> Ultra, then Render Scale tweak -> Custom
            ClickButton(tabGraphics);
            simulate.FrameUpdate();
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Graphics));
            DropdownField presetDropdown = ctrl.Root.Q<DropdownField>("options-graphics-preset-dropdown");
            presetDropdown.value = "Ultra";
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.Graphics.QualityPreset, Is.EqualTo(GraphicsQualityPreset.Ultra));
            Assert.That(lastChangedSettings.Graphics.AntiAliasing, Is.EqualTo(AntiAliasingLevel.Msaa4x));
            Assert.That(ctrl.Root.Q<Label>("options-graphics-preset-pill").text, Is.EqualTo("ULTRA"));

            Slider renderScaleSlider = ctrl.Root.Q<Slider>("options-graphics-renderscale-slider");
            renderScaleSlider.value = 75f;
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.Graphics.RenderScale, Is.EqualTo(0.75f).Within(0.01f));
            Assert.That(lastChangedSettings.Graphics.QualityPreset, Is.EqualTo(GraphicsQualityPreset.Custom));
            Assert.That(ctrl.Root.Q<Label>("options-graphics-preset-pill").text, Is.EqualTo("BENUTZERDEF."));

            // 4. Audio tab: all 5 live sliders + Mute in Background
            ClickButton(tabAudio);
            simulate.FrameUpdate();
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Audio));
            Slider masterSlider = ctrl.Root.Q<Slider>("options-audio-master-slider");
            Slider effectsSlider = ctrl.Root.Q<Slider>("options-audio-effects-slider");
            Slider musicSlider = ctrl.Root.Q<Slider>("options-audio-music-slider");
            Slider ambientSlider = ctrl.Root.Q<Slider>("options-audio-ambient-slider");
            Slider uiSlider = ctrl.Root.Q<Slider>("options-audio-ui-slider");
            Toggle muteBgToggle = ctrl.Root.Q<Toggle>("options-audio-mute-bg-toggle");
            Assert.That(masterSlider.worldBound.yMax, Is.LessThanOrEqualTo(effectsSlider.worldBound.yMin + 1f), "Master & Effects sliders overlap.");
            Assert.That(effectsSlider.worldBound.yMax, Is.LessThanOrEqualTo(musicSlider.worldBound.yMin + 1f), "Effects & Music sliders overlap.");

            masterSlider.value = 65f;
            effectsSlider.value = 40f;
            musicSlider.value = 25f;
            ambientSlider.value = 55f;
            uiSlider.value = 80f;
            muteBgToggle.value = true;
            simulate.FrameUpdate();

            Assert.That(ctrl.Root.Q<Label>("options-audio-master-value").text, Is.EqualTo("65 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-effects-value").text, Is.EqualTo("40 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-music-value").text, Is.EqualTo("25 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-ambient-value").text, Is.EqualTo("55 %"));
            Assert.That(ctrl.Root.Q<Label>("options-audio-ui-value").text, Is.EqualTo("80 %"));
            Assert.That(lastChangedSettings.Audio.MasterVolume, Is.EqualTo(0.65f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.EffectsVolume, Is.EqualTo(0.40f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.MusicVolume, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.AmbientVolume, Is.EqualTo(0.55f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.UiVolume, Is.EqualTo(0.80f).Within(0.01f));
            Assert.That(lastChangedSettings.Audio.MuteInBackground, Is.True);

            // 5. Controls tab: Mouse sens, ADS sens, Invert Y, Hold/Toggle modes, keybinds table
            ClickButton(tabControls);
            simulate.FrameUpdate();
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Controls));
            TextField sensField = ctrl.Root.Q<TextField>("options-controls-mouse-sens-field");
            Button resetBtn = ctrl.Root.Q<Button>("options-controls-mouse-sens-reset-btn");
            Assert.That(sensField.value, Is.EqualTo("1.00"));
            Assert.That(sensField.worldBound.xMax, Is.LessThanOrEqualTo(resetBtn.worldBound.xMin + 1f));
            VisualElement keybindsTable = ctrl.Root.Q("options-keybinds-table");
            Assert.That(keybindsTable, Is.Not.Null);
            VisualElement keybindGrid = keybindsTable.Q(className: "options-keybind-grid");
            Assert.That(keybindGrid, Is.Not.Null);
            VisualElement jumpKeybindItem = null;
            Label jumpKeyBadge = null;
            Label jumpKeyAction = null;
            foreach (VisualElement item in keybindGrid.Query(className: "options-keybind-item").ToList())
            {
                Label badge = item.Q<Label>(className: "options-key-badge");
                Label action = item.Q<Label>(className: "options-key-action");
                if (badge != null && action != null &&
                    string.Equals(badge.text, "LEERTASTE", StringComparison.Ordinal) &&
                    string.Equals(action.text, "Springen", StringComparison.Ordinal))
                {
                    jumpKeybindItem = item;
                    jumpKeyBadge = badge;
                    jumpKeyAction = action;
                    break;
                }
            }
            Assert.That(jumpKeybindItem, Is.Not.Null, "Tastenbelegung im OptionsModal muss 'LEERTASTE' · 'Springen' enthalten.");
            Assert.That(jumpKeybindItem.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpKeybindItem.layout.height, Is.GreaterThan(0f));
            Assert.That(jumpKeyBadge.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpKeyAction.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpKeyBadge.worldBound.xMax, Is.LessThanOrEqualTo(jumpKeyAction.worldBound.xMin + 1f));

            sensField.value = "1,75";
            Assert.That(ctrl.CommitMouseSensitivityInput(), Is.True);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.75"));
            Assert.That(lastChangedSettings.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.005f));

            sensField.value = "nope";
            Assert.That(ctrl.CommitMouseSensitivityInput(), Is.False);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.75"));

            ctrl.Root.Q<Slider>("options-controls-ads-sens-slider").value = 0.65f;
            ctrl.Root.Q<Toggle>("options-controls-invert-y-toggle").value = true;
            ClickButton(ctrl.Root.Q<Button>("options-controls-sprint-toggle-btn"));
            ClickButton(ctrl.Root.Q<Button>("options-controls-crouch-toggle-btn"));
            ClickButton(ctrl.Root.Q<Button>("options-controls-ads-toggle-btn"));
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.Controls.AdsSensitivityMultiplier, Is.EqualTo(0.65f).Within(0.01f));
            Assert.That(lastChangedSettings.Controls.InvertYAxis, Is.True);
            Assert.That(lastChangedSettings.Controls.SprintMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(lastChangedSettings.Controls.CrouchMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(lastChangedSettings.Controls.AdsMode, Is.EqualTo(InputHoldToggleMode.Toggle));

            ClickButton(resetBtn);
            simulate.FrameUpdate();
            Assert.That(sensField.value, Is.EqualTo("1.00"));

            // 6. Gameplay tab: FPS, Crosshair, Headbob, HUD scale
            ClickButton(tabGameplay);
            simulate.FrameUpdate();
            Assert.That(ctrl.ActiveCategory, Is.EqualTo(OptionsCategory.Gameplay));
            ctrl.Root.Q<Toggle>("options-gameplay-fps-toggle").value = true;
            ctrl.Root.Q<Toggle>("options-gameplay-crosshair-toggle").value = false;
            ctrl.Root.Q<Slider>("options-gameplay-headbob-slider").value = 30f;
            ClickButton(ctrl.Root.Q<Button>("options-gameplay-hudscale-large-btn"));
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.Gameplay.ShowFpsCounter, Is.True);
            Assert.That(lastChangedSettings.Gameplay.ShowCrosshair, Is.False);
            Assert.That(lastChangedSettings.Gameplay.CameraBobIntensity, Is.EqualTo(0.30f).Within(0.01f));
            Assert.That(lastChangedSettings.Gameplay.HudScale, Is.EqualTo(GameplaySettingsState.HudScaleLarge).Within(0.01f));

            // 7. Global STANDARDWERTE reset button restores all defaults
            ClickButton(ctrl.Root.Q<Button>("options-btn-defaults"));
            simulate.FrameUpdate();
            Assert.That(lastChangedSettings.DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(lastChangedSettings.UseNativeResolutionInFullscreen, Is.True);
            Assert.That(lastChangedSettings.VSyncEnabled, Is.True);
            Assert.That(lastChangedSettings.FpsLimit, Is.EqualTo(0));
            Assert.That(fpsUnlimitedBtn.ClassListContains("options-segment-btn-active"), Is.True);
            Assert.That(fps60Btn.enabledSelf, Is.True);
            Assert.That(fps120Btn.enabledSelf, Is.True);
            Assert.That(fps144Btn.enabledSelf, Is.True);
            Assert.That(fpsUnlimitedBtn.enabledSelf, Is.True);
            Assert.That(lastChangedSettings.Graphics.QualityPreset, Is.EqualTo(GraphicsQualityPreset.High));
            Assert.That(lastChangedSettings.Audio.MasterVolume, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(lastChangedSettings.Controls.InvertYAxis, Is.False);
            Assert.That(lastChangedSettings.Gameplay.ShowFpsCounter, Is.False);
            Assert.That(lastChangedSettings.Gameplay.ShowCrosshair, Is.True);
            Assert.That(lastChangedSettings.Gameplay.HudScale, Is.EqualTo(1.0f).Within(0.01f));

            // 8. Close via Done button & verify Raid Pause flow
            ClickButton(ctrl.Root.Q<Button>("options-btn-done"));
            simulate.FrameUpdate();
            Assert.That(ctrl.IsOpen, Is.False);
            Assert.That(closeCount, Is.EqualTo(1));
            Assert.That(ctrl.Root.Q("options-modal-backdrop").pickingMode, Is.EqualTo(PickingMode.Ignore));

            ctrl.OpenRaidPauseMenu(GameSettingsState.CreateDefault());
            simulate.FrameUpdate();
            Assert.That(ctrl.IsShowingRaidPauseMenu, Is.True);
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
    /// End-to-end scene integration tests for BUG-049, BUG-055, and Issue #35:
    /// Main Menu &amp; Hub Topbar options entry, 4K resolution/VSync/FPS/Graphics/Audio/Controls/Gameplay
    /// persistence roundtrip, live application to scene systems, and In-Raid Pause/Options overlay.
    /// </summary>
    [TestFixture]
    public sealed class Bug049OptionsIntegrationPlayModeTests
    {
        private string _tempRoot;
        private int _origVSync;
        private int _origTargetFps;
        private int _origMipmapLimit;
        private UnityEngine.AnisotropicFiltering _origAniso;
        private float _origLodBias;
        private float _origUrpRenderScale;
        private float _origUrpShadowDist;
        private int _origUrpShadowCascades;
        private int _origUrpMsaa;
        private bool _capturedUrp;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZSE_Bug049_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            _origVSync = QualitySettings.vSyncCount;
            _origTargetFps = Application.targetFrameRate;
            _origMipmapLimit = QualitySettings.globalTextureMipmapLimit;
            _origAniso = QualitySettings.anisotropicFiltering;
            _origLodBias = QualitySettings.lodBias;
            UniversalRenderPipelineAsset urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                                               ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                _capturedUrp = true;
                _origUrpRenderScale = urp.renderScale;
                _origUrpShadowDist = urp.shadowDistance;
                _origUrpShadowCascades = urp.shadowCascadeCount;
                _origUrpMsaa = urp.msaaSampleCount;
            }
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.volume = 1f;
            QualitySettings.vSyncCount = _origVSync;
            Application.targetFrameRate = _origTargetFps;
            QualitySettings.globalTextureMipmapLimit = _origMipmapLimit;
            QualitySettings.anisotropicFiltering = _origAniso;
            QualitySettings.lodBias = _origLodBias;
            if (_capturedUrp)
            {
                UniversalRenderPipelineAsset urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                                                   ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (urp != null)
                {
                    urp.renderScale = _origUrpRenderScale;
                    urp.shadowDistance = _origUrpShadowDist;
                    urp.shadowCascadeCount = _origUrpShadowCascades;
                    urp.msaaSampleCount = _origUrpMsaa;
                }
            }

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
            Assert.That(optionsModal.ActiveCategory, Is.EqualTo(OptionsCategory.Display));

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
            Label xpBadge = hubUi.Root.Q<Label>("hub-xp-value");
            Button hubOptBtn = hubUi.Root.Q<Button>("hub-options-button");

            Assert.That(hubUi.Root.Q("hub-raids-value"), Is.Null, "Legacy #hub-raids-value badge must be removed from Hub topbar.");
            Assert.That(topBar, Is.Not.Null);
            Assert.That(xpBadge, Is.Not.Null, "Hub topbar XP badge missing.");
            Assert.That(hubOptBtn, Is.Not.Null, "Hub topbar OPTIONEN button missing.");
            Rect barRect = topBar.worldBound;
            Rect btnRect = hubOptBtn.worldBound;
            Rect navRect = navStrip.worldBound;
            Rect xpRect = xpBadge.worldBound;

            Assert.That(btnRect.width, Is.GreaterThanOrEqualTo(60f), $"Hub OPTIONEN button collapsed: {btnRect.width:F1}px");
            Assert.That(btnRect.height, Is.GreaterThanOrEqualTo(24f), $"Hub OPTIONEN button squished: {btnRect.height:F1}px");
            Assert.That(btnRect.xMax, Is.LessThanOrEqualTo(barRect.xMax + 1.5f), "Hub OPTIONEN button clipped on right edge of topbar.");
            Assert.That(btnRect.xMin, Is.GreaterThanOrEqualTo(xpRect.xMax - 1.5f), "Hub OPTIONEN button overlaps XP badge.");
            Assert.That(navRect.xMax, Is.LessThanOrEqualTo(xpRect.xMin + 1.5f), "Hub nav strip overlaps resource badges.");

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

            ClickButton(coord.OptionsModal.Root.Q<Button>("raid-pause-options-button"));
            yield return null;
            Assert.That(coord.OptionsModal.IsShowingOptionsCard, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1f).Within(0.001f));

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

            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass6_Verify/02_bug055_options_audio_sliders.png");

            // 2. Controls tab ("STEUERUNG"), verify default 1.00, set "1,75"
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

            yield return CaptureScreenPng("Docs/Bugs/Screenshots/Pass6_Verify/03_bug055_options_controls_mouse_sens.png");

            // Verify JSON persistence on disk
            var freshStore = new GameSettingsStore(settingsDir);
            GameSettingsState persisted = freshStore.Load();
            Assert.That(persisted.Audio.MasterVolume, Is.EqualTo(0.70f).Within(0.01f));
            Assert.That(persisted.Audio.EffectsVolume, Is.EqualTo(0.45f).Within(0.01f));
            Assert.That(persisted.Audio.MusicVolume, Is.EqualTo(0.30f).Within(0.01f));
            Assert.That(persisted.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.005f));

            // 3. Load Map01_Lindenstrasse and verify live-apply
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

            float yawStart = coord.PlayerController.CurrentYawDegrees;
            coord.PlayerController.ApplyLookDelta(new Vector2(20f, 0f));
            float deltaAt175 = Mathf.DeltaAngle(yawStart, coord.PlayerController.CurrentYawDegrees);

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
            Assert.That(deltaAt175 / deltaAt100, Is.EqualTo(1.75f).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator Issue35_FullSettings_LiveApplyToDisplayGraphicsAudioControlsHud_AndPersist()
        {
            AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(optionsModal, Is.Not.Null);

            string settingsDir = Path.Combine(_tempRoot, "ZSE_Settings_Issue35");
            app.ConfigureIsolatedSettingsStore(settingsDir, reloadSettings: true);
            yield return null;

            GameSettingsState target = GameSettingsState.CreateDefault();
            target.DisplayMode = GameDisplayMode.ExclusiveFullscreen;
            target.SetExplicitResolution(3840, 2160);
            target.VSyncEnabled = false;
            target.FpsLimit = 144;
            target.FieldOfView = 92f;
            target.Graphics.ApplyPreset(GraphicsQualityPreset.Medium);
            target.Audio.MasterVolume = 0.8f;
            target.Audio.AmbientVolume = 0.35f;
            target.Audio.UiVolume = 0.55f;
            target.Controls.InvertYAxis = true;
            target.Controls.AdsSensitivityMultiplier = 0.60f;
            target.Controls.SprintMode = InputHoldToggleMode.Toggle;
            target.Gameplay.ShowFpsCounter = true;
            target.Gameplay.ShowCrosshair = false;
            target.Gameplay.CameraBobIntensity = 0.25f;
            target.Gameplay.HudScale = GameplaySettingsState.HudScaleLarge;

            DisplayApplyOutcome outcome = app.ApplyAndSaveGameSettings(target);
            yield return null;

            Assert.That(outcome.Width, Is.EqualTo(3840));
            Assert.That(outcome.Height, Is.EqualTo(2160));
            Assert.That(outcome.FullScreenMode, Is.EqualTo(FullScreenMode.ExclusiveFullScreen));
            Assert.That(QualitySettings.vSyncCount, Is.EqualTo(0));
            Assert.That(Application.targetFrameRate, Is.EqualTo(144));
            Assert.That(QualitySettings.globalTextureMipmapLimit, Is.EqualTo(1));

            // Load Map01_Lindenstrasse and verify every runtime system picked up persisted settings
            AsyncOperation loadRaid = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (!loadRaid.isDone) yield return null;
            yield return null;
            yield return null;

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ZseProceduralAudio procAudio = UnityEngine.Object.FindAnyObjectByType<ZseProceduralAudio>();
            RaidHudController raidHud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(procAudio, Is.Not.Null);
            Assert.That(raidHud, Is.Not.Null);

            Assert.That(procAudio.CurrentAmbientGain, Is.EqualTo(0.35f).Within(0.01f));
            Assert.That(procAudio.CurrentUiGain, Is.EqualTo(0.55f).Within(0.01f));
            Assert.That(coord.PlayerController.InvertYAxis, Is.True);
            Assert.That(coord.PlayerController.AdsSensitivityMultiplier, Is.EqualTo(0.60f).Within(0.01f));
            Assert.That(coord.PlayerController.SprintMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(coord.PlayerController.CameraBobIntensity, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(coord.CombatBridge.BaseCameraFov, Is.EqualTo(92f).Within(0.1f));
            Assert.That(raidHud.IsFpsCounterVisible, Is.True);
            Assert.That(raidHud.IsCrosshairSettingEnabled, Is.False);
            Assert.That(raidHud.CurrentHudScale, Is.EqualTo(GameplaySettingsState.HudScaleLarge).Within(0.01f));

            // Verify InvertY actually flips pitch direction
            float pitchBefore = coord.PlayerController.CurrentPitchDegrees;
            coord.PlayerController.ApplyLookDelta(new Vector2(0f, 10f));
            Assert.That(coord.PlayerController.CurrentPitchDegrees, Is.GreaterThan(pitchBefore));
        }

        [UnityTest]
        public IEnumerator Issue49_FpsLimitButtons_WorkWithVsyncOn_AndPersistAllFourOptions()
        {
            AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);
            Assert.That(optionsModal, Is.Not.Null);

            string settingsDir = Path.Combine(_tempRoot, "ZSE_Settings_Issue49");
            app.ConfigureIsolatedSettingsStore(settingsDir, reloadSettings: true);
            var freshStore = new GameSettingsStore(settingsDir);
            yield return null;

            ClickButton(hubUi.Root.Q<Button>("menu-options-button"));
            yield return null;

            Toggle vsyncToggle = optionsModal.Root.Q<Toggle>("options-display-vsync-toggle");
            Button fps60Btn = optionsModal.Root.Q<Button>("options-display-fps-60-btn");
            Button fps120Btn = optionsModal.Root.Q<Button>("options-display-fps-120-btn");
            Button fps144Btn = optionsModal.Root.Q<Button>("options-display-fps-144-btn");
            Button fpsUnlimitedBtn = optionsModal.Root.Q<Button>("options-display-fps-unlimited-btn");

            Assert.That(vsyncToggle, Is.Not.Null);
            Assert.That(fps60Btn, Is.Not.Null);
            Assert.That(fps120Btn, Is.Not.Null);
            Assert.That(fps144Btn, Is.Not.Null);
            Assert.That(fpsUnlimitedBtn, Is.Not.Null);
            Assert.That(app.GameSettings.VSyncEnabled, Is.True);
            Assert.That(fps60Btn.enabledSelf, Is.True);
            Assert.That(fps120Btn.enabledSelf, Is.True);
            Assert.That(fps144Btn.enabledSelf, Is.True);
            Assert.That(fpsUnlimitedBtn.enabledSelf, Is.True);

            int[] cappedLimits = { 60, 120, 144 };
            Button[] cappedButtons = { fps60Btn, fps120Btn, fps144Btn };
            for (int i = 0; i < cappedLimits.Length; i++)
            {
                // Turn VSync back ON before each cap click to confirm caps always work immediately
                vsyncToggle.value = true;
                yield return null;

                int expectedFps = cappedLimits[i];
                ClickButton(cappedButtons[i]);
                yield return null;

                Assert.That(app.GameSettings.VSyncEnabled, Is.False);
                Assert.That(app.GameSettings.FpsLimit, Is.EqualTo(expectedFps));
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(0));
                Assert.That(Application.targetFrameRate, Is.EqualTo(expectedFps));

                GameSettingsState reloadedCap = freshStore.Load();
                Assert.That(reloadedCap.VSyncEnabled, Is.False);
                Assert.That(reloadedCap.FpsLimit, Is.EqualTo(expectedFps));
            }

            ClickButton(fpsUnlimitedBtn);
            yield return null;

            Assert.That(app.GameSettings.FpsLimit, Is.EqualTo(0));
            Assert.That(Application.targetFrameRate, Is.EqualTo(-1));
            Assert.That(freshStore.Load().FpsLimit, Is.EqualTo(0));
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
