using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class GameSettingsStateTests
    {
        [Test]
        public void CreateDefault_UsesFullscreenAnd16By9WindowFallback()
        {
            GameSettingsState def = GameSettingsState.CreateDefault();

            Assert.That(def.SchemaVersion, Is.EqualTo(GameSettingsState.CurrentSchemaVersion));
            Assert.That(def.DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(def.WindowWidth, Is.EqualTo(1280));
            Assert.That(def.WindowHeight, Is.EqualTo(720));
            Assert.That(def.Audio, Is.Not.Null);
            Assert.That(def.Audio.MasterVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Audio.EffectsVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Audio.AmbientVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Audio.MusicVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Audio.UiVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Audio.Muted, Is.False);
            Assert.That(def.Audio.MuteInBackground, Is.False);
            Assert.That(def.Controls, Is.Not.Null);
            Assert.That(def.Controls.MouseSensitivity, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Controls.AdsSensitivityMultiplier, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Controls.InvertYAxis, Is.False);
            Assert.That(def.Controls.SprintMode, Is.EqualTo(InputHoldToggleMode.Hold));
            Assert.That(def.Controls.CrouchMode, Is.EqualTo(InputHoldToggleMode.Hold));
            Assert.That(def.Controls.AdsMode, Is.EqualTo(InputHoldToggleMode.Hold));
            Assert.That(def.Graphics, Is.Not.Null);
            Assert.That(def.Graphics.QualityPreset, Is.EqualTo(GraphicsQualityPreset.High));
            Assert.That(def.Graphics.RenderScale, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Graphics.ShadowQuality, Is.EqualTo(ShadowQualityLevel.High));
            Assert.That(def.Graphics.AntiAliasing, Is.EqualTo(AntiAliasingLevel.Msaa2x));
            Assert.That(def.Gameplay, Is.Not.Null);
            Assert.That(def.Gameplay.ShowFpsCounter, Is.False);
            Assert.That(def.Gameplay.ShowCrosshair, Is.True);
            Assert.That(def.Gameplay.ShowControlsHint, Is.False);
            Assert.That(def.Gameplay.ShowCompassStrip, Is.True);
            Assert.That(def.Gameplay.CameraBobIntensity, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.Gameplay.HudScale, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(def.UseNativeResolutionInFullscreen, Is.True);
            Assert.That(def.VSyncEnabled, Is.True);
            Assert.That(def.FpsLimit, Is.EqualTo(0));
            Assert.That(def.FieldOfView, Is.EqualTo(68f).Within(0.01f));
        }

        [Test]
        public void SerializeAndDeserialize_WindowedAudioAndControlsSection_RoundTripsLosslessly()
        {
            var original = new GameSettingsState
            {
                DisplayMode = GameDisplayMode.Windowed,
                WindowWidth = 1600,
                WindowHeight = 900,
                Audio = new AudioSettingsState
                {
                    MasterVolume = 0.75f,
                    EffectsVolume = 0.6f,
                    AmbientVolume = 0.45f,
                    MusicVolume = 0.35f,
                    Muted = true
                },
                Controls = new ControlsSettingsState
                {
                    MouseSensitivity = 1.75f
                }
            };

            string json = GameSettingsSerializer.Serialize(original);
            Assert.That(json, Does.Contain("\"displayMode\": \"Windowed\""));
            Assert.That(json, Does.Contain("\"audio\""));
            Assert.That(json, Does.Contain("\"musicVolume\""));
            Assert.That(json, Does.Contain("\"controls\""));
            Assert.That(json, Does.Contain("\"mouseSensitivity\""));

            bool ok = GameSettingsSerializer.TryDeserialize(json, out GameSettingsState restored, out string error);
            Assert.That(ok, Is.True, error);
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.DisplayMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(restored.WindowWidth, Is.EqualTo(1600));
            Assert.That(restored.WindowHeight, Is.EqualTo(900));
            Assert.That(restored.Audio.MasterVolume, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(restored.Audio.EffectsVolume, Is.EqualTo(0.60f).Within(0.001f));
            Assert.That(restored.Audio.AmbientVolume, Is.EqualTo(0.45f).Within(0.001f));
            Assert.That(restored.Audio.MusicVolume, Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(restored.Audio.Muted, Is.True);
            Assert.That(restored.Controls.MouseSensitivity, Is.EqualTo(1.75f).Within(0.001f));
            Assert.That(original.SettingsEqual(restored), Is.True);
        }

        [Test]
        public void Normalize_ClampsOutOfRangeWindowDimensionsVolumesAndMouseSensitivity()
        {
            var broken = new GameSettingsState
            {
                SchemaVersion = 0,
                DisplayMode = (GameDisplayMode)99,
                WindowWidth = 200,
                WindowHeight = 99999,
                Audio = new AudioSettingsState
                {
                    MasterVolume = 5.0f,
                    EffectsVolume = -2.0f,
                    AmbientVolume = float.NaN,
                    MusicVolume = -0.5f,
                    Muted = false
                },
                Controls = new ControlsSettingsState
                {
                    MouseSensitivity = 12.5f
                }
            };

            broken.Normalize();

            Assert.That(broken.SchemaVersion, Is.EqualTo(GameSettingsState.CurrentSchemaVersion));
            Assert.That(broken.DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(broken.WindowWidth, Is.EqualTo(GameSettingsState.MinWindowWidth));
            Assert.That(broken.WindowHeight, Is.EqualTo(GameSettingsState.MaxWindowHeight));
            Assert.That(broken.Audio.MasterVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(broken.Audio.EffectsVolume, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(broken.Audio.AmbientVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(broken.Audio.MusicVolume, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(broken.Controls.MouseSensitivity, Is.EqualTo(ControlsSettingsState.MaxMouseSensitivity).Within(0.001f));
        }

        [Test]
        public void ControlsSettingsState_ParseAndFormat_SupportsDotCommaClampingAndInvalidRejection()
        {
            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("1.75", out float v1), Is.True);
            Assert.That(v1, Is.EqualTo(1.75f).Within(0.001f));

            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("0,50", out float v2), Is.True);
            Assert.That(v2, Is.EqualTo(0.50f).Within(0.001f));

            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("0.01", out float vMin), Is.True);
            Assert.That(vMin, Is.EqualTo(ControlsSettingsState.MinMouseSensitivity).Within(0.001f));

            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("9,99", out float vMax), Is.True);
            Assert.That(vMax, Is.EqualTo(ControlsSettingsState.MaxMouseSensitivity).Within(0.001f));

            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("", out _), Is.False);
            Assert.That(ControlsSettingsState.TryParseMouseSensitivity("abc", out _), Is.False);
            Assert.That(ControlsSettingsState.FormatMouseSensitivity(1.0f), Is.EqualTo("1.00"));
            Assert.That(ControlsSettingsState.FormatMouseSensitivity(0.5f), Is.EqualTo("0.50"));
        }

        [Test]
        public void TryDeserialize_LegacyJsonWithoutMusicOrControls_DefaultsCleanly()
        {
            const string legacyJson = "{\"schemaVersion\":1,\"displayMode\":\"Fullscreen\",\"windowWidth\":1280,\"windowHeight\":720,\"audio\":{\"masterVolume\":0.8,\"effectsVolume\":0.6,\"ambientVolume\":0.5,\"muted\":false}}";
            bool ok = GameSettingsSerializer.TryDeserialize(legacyJson, out GameSettingsState state, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(state.Audio.MasterVolume, Is.EqualTo(0.8f).Within(0.001f));
            Assert.That(state.Audio.EffectsVolume, Is.EqualTo(0.6f).Within(0.001f));
            Assert.That(state.Audio.MusicVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(state.Controls.MouseSensitivity, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void TryDeserialize_MalformedOrEmptyJson_ReturnsFalseWithoutThrowing()
        {
            Assert.That(GameSettingsSerializer.TryDeserialize("", out _, out _), Is.False);
            Assert.That(GameSettingsSerializer.TryDeserialize("{not json", out _, out _), Is.False);
            Assert.That(GameSettingsSerializer.TryDeserialize("[1,2,3]", out _, out _), Is.False);

            GameSettingsState fallback = GameSettingsSerializer.DeserializeOrDefault("{corrupt");
            Assert.That(fallback.DisplayMode, Is.EqualTo(GameDisplayMode.Fullscreen));
            Assert.That(fallback.WindowWidth, Is.EqualTo(1280));
            Assert.That(fallback.WindowHeight, Is.EqualTo(720));
        }

        [Test]
        public void TryDeserialize_PartialJson_PreservesSpecifiedModeAndDefaultsMissingFields()
        {
            const string partialJson = "{ \"displayMode\": \"windowed\" }";
            bool ok = GameSettingsSerializer.TryDeserialize(partialJson, out GameSettingsState state, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(state.DisplayMode, Is.EqualTo(GameDisplayMode.Windowed));
            Assert.That(state.WindowWidth, Is.EqualTo(1280));
            Assert.That(state.WindowHeight, Is.EqualTo(720));
            Assert.That(state.Audio.MasterVolume, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void ComputeClampedWindowSize_RespectsSmallAndLargeDesktops()
        {
            // 1080p desktop: 1280x720 fits comfortably untouched
            GameSettingsState.ComputeClampedWindowSize(1280, 720, 1920, 1080, out int w1, out int h1);
            Assert.That(w1, Is.EqualTo(1280));
            Assert.That(h1, Is.EqualTo(720));

            // Small 1366x768 laptop desktop: shrinks cleanly below desktop bounds keeping ~16:9
            GameSettingsState.ComputeClampedWindowSize(1280, 720, 1366, 768, out int w2, out int h2);
            Assert.That(w2, Is.LessThanOrEqualTo(1256));
            Assert.That(h2, Is.LessThanOrEqualTo(691));
            Assert.That((double)w2 / h2, Is.EqualTo(16.0 / 9.0).Within(0.03));

            // Ultrawide 3440x1440 desktop: 1280x720 fits cleanly
            GameSettingsState.ComputeClampedWindowSize(1280, 720, 3440, 1440, out int w3, out int h3);
            Assert.That(w3, Is.EqualTo(1280));
            Assert.That(h3, Is.EqualTo(720));

            // Invalid desktop metrics (0x0): falls back to requested normalized size
            GameSettingsState.ComputeClampedWindowSize(1280, 720, 0, 0, out int w4, out int h4);
            Assert.That(w4, Is.EqualTo(1280));
            Assert.That(h4, Is.EqualTo(720));
        }

        [Test]
        public void BuildAvailableResolutions_Includes4KAndNative3840x2126_DeduplicatedAndSortedDescending()
        {
            var native = new[]
            {
                (3840, 2126),
                (3840, 2160), // duplicate of standard preset
                (1920, 1080), // duplicate of standard preset
                (1366, 768),
                (640, 480)    // below MinWindowWidth/Height -> ignored
            };

            var list = GameSettingsState.BuildAvailableResolutions(native, currentWidth: 2560, currentHeight: 1600);

            Assert.That(list.Exists(r => r.Width == 3840 && r.Height == 2160), Is.True);
            Assert.That(list.Exists(r => r.Width == 3840 && r.Height == 2126), Is.True);
            Assert.That(list.Exists(r => r.Width == 3440 && r.Height == 1440), Is.True);
            Assert.That(list.Exists(r => r.Width == 2560 && r.Height == 1600), Is.True);
            Assert.That(list.Exists(r => r.Width == 2560 && r.Height == 1440), Is.True);
            Assert.That(list.Exists(r => r.Width == 1920 && r.Height == 1080), Is.True);
            Assert.That(list.Exists(r => r.Width == 1600 && r.Height == 900), Is.True);
            Assert.That(list.Exists(r => r.Width == 1280 && r.Height == 720), Is.True);
            Assert.That(list.Exists(r => r.Width == 640 && r.Height == 480), Is.False);

            Assert.That(list.FindAll(r => r.Width == 3840 && r.Height == 2160).Count, Is.EqualTo(1));
            Assert.That(list[0].Width, Is.EqualTo(3840));
            Assert.That(list[0].Height, Is.EqualTo(2160));
            Assert.That(list[1].Width, Is.EqualTo(3840));
            Assert.That(list[1].Height, Is.EqualTo(2126));

            for (int i = 1; i < list.Count; i++)
            {
                long prevArea = (long)list[i - 1].Width * list[i - 1].Height;
                long curArea = (long)list[i].Width * list[i].Height;
                Assert.That(prevArea, Is.GreaterThanOrEqualTo(curArea));
            }
        }

        [Test]
        public void ResolveTargetResolution_4KFullscreenAndExclusive_NeverCapsAt1080p_AndDefaultUsesNative()
        {
            GameSettingsState def = GameSettingsState.CreateDefault();
            GameSettingsState.ResolveTargetResolution(def, 3840, 2126, out int nativeW, out int nativeH);
            Assert.That(nativeW, Is.EqualTo(3840));
            Assert.That(nativeH, Is.EqualTo(2126));

            var explicit4k = GameSettingsState.CreateDefault();
            explicit4k.DisplayMode = GameDisplayMode.ExclusiveFullscreen;
            explicit4k.SetExplicitResolution(3840, 2160);
            GameSettingsState.ResolveTargetResolution(explicit4k, 1920, 1080, out int exW, out int exH);
            Assert.That(exW, Is.EqualTo(3840));
            Assert.That(exH, Is.EqualTo(2160));

            explicit4k.DisplayMode = GameDisplayMode.Fullscreen;
            GameSettingsState.ResolveTargetResolution(explicit4k, 2560, 1440, out int fsW, out int fsH);
            Assert.That(fsW, Is.EqualTo(3840));
            Assert.That(fsH, Is.EqualTo(2160));
        }

        [Test]
        public void GraphicsSettingsState_PresetsApplyConsistently_AndTweaksSwitchToCustom()
        {
            var gfx = new GraphicsSettingsState();

            gfx.ApplyPreset(GraphicsQualityPreset.Low);
            Assert.That(gfx.RenderScale, Is.EqualTo(0.70f).Within(0.005f));
            Assert.That(gfx.ShadowQuality, Is.EqualTo(ShadowQualityLevel.Low));
            Assert.That(gfx.AntiAliasing, Is.EqualTo(AntiAliasingLevel.Off));
            Assert.That(gfx.TextureQuality, Is.EqualTo(TextureQualityLevel.Quarter));
            Assert.That(gfx.AnisotropicFiltering, Is.EqualTo(AnisotropicFilteringMode.Disable));
            Assert.That(gfx.LodQuality, Is.EqualTo(LodQualityLevel.Low));
            Assert.That(gfx.DetectMatchingPreset(), Is.EqualTo(GraphicsQualityPreset.Low));

            gfx.ApplyPreset(GraphicsQualityPreset.Ultra);
            Assert.That(gfx.RenderScale, Is.EqualTo(1.00f).Within(0.005f));
            Assert.That(gfx.ShadowQuality, Is.EqualTo(ShadowQualityLevel.Ultra));
            Assert.That(gfx.AntiAliasing, Is.EqualTo(AntiAliasingLevel.Msaa4x));
            Assert.That(gfx.AnisotropicFiltering, Is.EqualTo(AnisotropicFilteringMode.ForceEnable));
            Assert.That(GraphicsSettingsState.GetShadowDistance(gfx.ShadowQuality), Is.EqualTo(150f).Within(0.01f));
            Assert.That(GraphicsSettingsState.GetUrpMsaaSampleCount(gfx.AntiAliasing), Is.EqualTo(4));
            Assert.That(gfx.DetectMatchingPreset(), Is.EqualTo(GraphicsQualityPreset.Ultra));

            gfx.RenderScale = 0.80f;
            gfx.RefreshPresetFromFields();
            Assert.That(gfx.QualityPreset, Is.EqualTo(GraphicsQualityPreset.Custom));
        }

        [Test]
        public void SerializeAndDeserialize_FullV2SettingsWithAllCategories_RoundTripsLosslessly()
        {
            var original = new GameSettingsState
            {
                DisplayMode = GameDisplayMode.ExclusiveFullscreen,
                VSyncEnabled = false,
                FpsLimit = 144,
                FieldOfView = 92f,
                Graphics = new GraphicsSettingsState
                {
                    RenderScale = 0.85f,
                    ShadowQuality = ShadowQualityLevel.Medium,
                    AntiAliasing = AntiAliasingLevel.Msaa2x,
                    TextureQuality = TextureQualityLevel.Half,
                    AnisotropicFiltering = AnisotropicFilteringMode.ForceEnable,
                    LodQuality = LodQualityLevel.Medium
                },
                Audio = new AudioSettingsState
                {
                    MasterVolume = 0.8f,
                    EffectsVolume = 0.7f,
                    AmbientVolume = 0.5f,
                    MusicVolume = 0.4f,
                    UiVolume = 0.65f,
                    Muted = false,
                    MuteInBackground = true
                },
                Controls = new ControlsSettingsState
                {
                    MouseSensitivity = 1.6f,
                    AdsSensitivityMultiplier = 0.65f,
                    InvertYAxis = true,
                    SprintMode = InputHoldToggleMode.Toggle,
                    CrouchMode = InputHoldToggleMode.Toggle,
                    AdsMode = InputHoldToggleMode.Toggle
                },
                Gameplay = new GameplaySettingsState
                {
                    ShowFpsCounter = true,
                    ShowCrosshair = false,
                    ShowControlsHint = true,
                    ShowCompassStrip = false,
                    CameraBobIntensity = 0.35f,
                    HudScale = GameplaySettingsState.HudScaleLarge
                }
            };
            original.SetExplicitResolution(3840, 2160);
            original.Graphics.RefreshPresetFromFields();

            string json = GameSettingsSerializer.Serialize(original);
            bool ok = GameSettingsSerializer.TryDeserialize(json, out GameSettingsState restored, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(original.SettingsEqual(restored), Is.True);
            Assert.That(restored.DisplayMode, Is.EqualTo(GameDisplayMode.ExclusiveFullscreen));
            Assert.That(restored.WindowWidth, Is.EqualTo(3840));
            Assert.That(restored.WindowHeight, Is.EqualTo(2160));
            Assert.That(restored.UseNativeResolutionInFullscreen, Is.False);
            Assert.That(restored.VSyncEnabled, Is.False);
            Assert.That(restored.FpsLimit, Is.EqualTo(144));
            Assert.That(restored.FieldOfView, Is.EqualTo(92f).Within(0.01f));
            Assert.That(restored.Graphics.QualityPreset, Is.EqualTo(GraphicsQualityPreset.Custom));
            Assert.That(restored.Audio.UiVolume, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(restored.Audio.MuteInBackground, Is.True);
            Assert.That(restored.Controls.AdsSensitivityMultiplier, Is.EqualTo(0.65f).Within(0.005f));
            Assert.That(restored.Controls.InvertYAxis, Is.True);
            Assert.That(restored.Controls.SprintMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(restored.Controls.CrouchMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(restored.Controls.AdsMode, Is.EqualTo(InputHoldToggleMode.Toggle));
            Assert.That(restored.Gameplay.ShowFpsCounter, Is.True);
            Assert.That(restored.Gameplay.ShowCrosshair, Is.False);
            Assert.That(restored.Gameplay.ShowControlsHint, Is.True);
            Assert.That(restored.Gameplay.ShowCompassStrip, Is.False);
            Assert.That(restored.Gameplay.CameraBobIntensity, Is.EqualTo(0.35f).Within(0.005f));
            Assert.That(restored.Gameplay.HudScale, Is.EqualTo(GameplaySettingsState.HudScaleLarge).Within(0.001f));
        }

        [Test]
        public void Normalize_ClampsNewDisplayGraphicsControlsAndGameplayRanges()
        {
            var broken = new GameSettingsState
            {
                FpsLimit = 137, // snaps to nearest supported (144)
                FieldOfView = 200f,
                Graphics = new GraphicsSettingsState
                {
                    RenderScale = 0.1f,
                    AntiAliasing = (AntiAliasingLevel)99
                },
                Audio = new AudioSettingsState
                {
                    UiVolume = 3.0f
                },
                Controls = new ControlsSettingsState
                {
                    AdsSensitivityMultiplier = 4.2f,
                    SprintMode = (InputHoldToggleMode)77
                },
                Gameplay = new GameplaySettingsState
                {
                    CameraBobIntensity = -1f,
                    HudScale = 1.4f
                }
            };

            broken.Normalize();

            Assert.That(broken.FpsLimit, Is.EqualTo(144));
            Assert.That(broken.FieldOfView, Is.EqualTo(GameSettingsState.MaxFieldOfView).Within(0.01f));
            Assert.That(broken.Graphics.RenderScale, Is.EqualTo(GraphicsSettingsState.MinRenderScale).Within(0.001f));
            Assert.That(broken.Graphics.AntiAliasing, Is.EqualTo(AntiAliasingLevel.Msaa2x));
            Assert.That(broken.Audio.UiVolume, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(broken.Controls.AdsSensitivityMultiplier, Is.EqualTo(ControlsSettingsState.MaxAdsSensitivityMultiplier).Within(0.001f));
            Assert.That(broken.Controls.SprintMode, Is.EqualTo(InputHoldToggleMode.Hold));
            Assert.That(broken.Gameplay.CameraBobIntensity, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(broken.Gameplay.HudScale, Is.EqualTo(GameplaySettingsState.HudScaleLarge).Within(0.001f));
        }

        [Test]
        public void ControlsSettingsState_AdsSensitivityParseAndFormat_Works()
        {
            Assert.That(ControlsSettingsState.TryParseAdsSensitivity("0,65", out float v1), Is.True);
            Assert.That(v1, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(ControlsSettingsState.TryParseAdsSensitivity("0.05", out float vMin), Is.True);
            Assert.That(vMin, Is.EqualTo(ControlsSettingsState.MinAdsSensitivityMultiplier).Within(0.001f));
            Assert.That(ControlsSettingsState.TryParseAdsSensitivity("3.0", out float vMax), Is.True);
            Assert.That(vMax, Is.EqualTo(ControlsSettingsState.MaxAdsSensitivityMultiplier).Within(0.001f));
            Assert.That(ControlsSettingsState.FormatAdsSensitivity(0.75f), Is.EqualTo("0.75"));
        }

        [Test]
        public void GameplaySettingsState_ControlsHintAndCompassStrip_CloneEqualsAndLegacyJsonDefaults()
        {
            var custom = GameplaySettingsState.CreateDefault();
            Assert.That(custom.ShowControlsHint, Is.False);
            Assert.That(custom.ShowCompassStrip, Is.True);

            custom.ShowControlsHint = true;
            custom.ShowCompassStrip = false;

            GameplaySettingsState cloned = custom.Clone();
            Assert.That(cloned.ShowControlsHint, Is.True);
            Assert.That(cloned.ShowCompassStrip, Is.False);
            Assert.That(custom.SettingsEqual(cloned), Is.True);

            cloned.ShowControlsHint = false;
            Assert.That(custom.SettingsEqual(cloned), Is.False);
            cloned.ShowControlsHint = true;
            cloned.ShowCompassStrip = true;
            Assert.That(custom.SettingsEqual(cloned), Is.False);

            const string legacyGameplayJson =
                "{\"schemaVersion\":2,\"displayMode\":\"Fullscreen\",\"windowWidth\":1280,\"windowHeight\":720," +
                "\"gameplay\":{\"showFpsCounter\":true,\"showCrosshair\":false,\"cameraBobIntensity\":0.5,\"hudScale\":1.15}}";
            bool ok = GameSettingsSerializer.TryDeserialize(legacyGameplayJson, out GameSettingsState restored, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(restored.Gameplay.ShowFpsCounter, Is.True);
            Assert.That(restored.Gameplay.ShowCrosshair, Is.False);
            Assert.That(restored.Gameplay.ShowControlsHint, Is.False);
            Assert.That(restored.Gameplay.ShowCompassStrip, Is.True);
            Assert.That(restored.Gameplay.CameraBobIntensity, Is.EqualTo(0.5f).Within(0.005f));
            Assert.That(restored.Gameplay.HudScale, Is.EqualTo(GameplaySettingsState.HudScaleLarge).Within(0.001f));

            string serialized = GameSettingsSerializer.Serialize(restored);
            Assert.That(serialized, Does.Contain("\"showControlsHint\": false"));
            Assert.That(serialized, Does.Contain("\"showCompassStrip\": true"));

            // Also verify top-level legacy settings JSON with no "gameplay" object at all.
            const string noGameplayJson = "{\"schemaVersion\":1,\"displayMode\":\"Windowed\",\"windowWidth\":1280,\"windowHeight\":720}";
            bool okLegacy = GameSettingsSerializer.TryDeserialize(noGameplayJson, out GameSettingsState legacyState, out string legacyError);
            Assert.That(okLegacy, Is.True, legacyError);
            Assert.That(legacyState.Gameplay.ShowControlsHint, Is.False);
            Assert.That(legacyState.Gameplay.ShowCompassStrip, Is.True);
        }

        [Test]
        public void GetSupportedFpsLimits_ReturnsExactly60_120_144_AndUnlimited()
        {
            int[] supported = GameSettingsState.GetSupportedFpsLimits();

            Assert.That(supported, Is.EqualTo(new[] { 60, 120, 144, 0 }));
        }

        [Test]
        public void NormalizeFpsLimit_MapsNegativeZeroAndLegacyValuesToSupportedSet()
        {
            Assert.That(GameSettingsState.NormalizeFpsLimit(-10), Is.EqualTo(0));
            Assert.That(GameSettingsState.NormalizeFpsLimit(0), Is.EqualTo(0));
            Assert.That(GameSettingsState.NormalizeFpsLimit(30), Is.EqualTo(60));
            Assert.That(GameSettingsState.NormalizeFpsLimit(60), Is.EqualTo(60));
            Assert.That(GameSettingsState.NormalizeFpsLimit(80), Is.EqualTo(60));
            Assert.That(GameSettingsState.NormalizeFpsLimit(100), Is.EqualTo(120));
            Assert.That(GameSettingsState.NormalizeFpsLimit(120), Is.EqualTo(120));
            Assert.That(GameSettingsState.NormalizeFpsLimit(137), Is.EqualTo(144));
            Assert.That(GameSettingsState.NormalizeFpsLimit(144), Is.EqualTo(144));
            Assert.That(GameSettingsState.NormalizeFpsLimit(165), Is.EqualTo(144));
            Assert.That(GameSettingsState.NormalizeFpsLimit(240), Is.EqualTo(144));
        }

        [TestCase(60)]
        [TestCase(120)]
        [TestCase(144)]
        [TestCase(0)]
        public void SerializeAndDeserialize_AllSupportedFpsLimits_RoundTripLosslessly(int fpsLimit)
        {
            GameSettingsState original = GameSettingsState.CreateDefault();
            original.VSyncEnabled = fpsLimit == 0;
            original.FpsLimit = fpsLimit;

            string json = GameSettingsSerializer.Serialize(original);
            bool ok = GameSettingsSerializer.TryDeserialize(json, out GameSettingsState restored, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(restored.FpsLimit, Is.EqualTo(fpsLimit));
            Assert.That(restored.VSyncEnabled, Is.EqualTo(fpsLimit == 0));
            Assert.That(original.SettingsEqual(restored), Is.True);
        }
    }
}
