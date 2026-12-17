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
            Assert.That(def.Audio.Muted, Is.False);
            Assert.That(def.Controls, Is.Not.Null);
            Assert.That(def.Controls.MouseSensitivity, Is.EqualTo(1.0f).Within(0.001f));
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
    }
}
