using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class BootstrapHudUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HudUxmlPath = "Assets/_Project/UI/HUD/BootstrapHud.uxml";

        [UnityTest]
        public IEnumerator BootstrapHud_RendersLayout_UpdatesFromSimulation_AndHandlesPauseButtonClick()
        {
            var camGo = new GameObject("UiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("BootstrapHudTest");
            hudGo.SetActive(false);

            PanelRenderer panelRenderer = hudGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null, $"Missing PanelSettings at {PanelSettingsPath}");
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null, $"Missing UXML at {HudUxmlPath}");
#endif

            BootstrapHudController controller = hudGo.AddComponent<BootstrapHudController>();
            hudGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var sim = new BootstrapSessionState(BootstrapSessionConfig.Default());
            sim.StartHost();
            sim.AdvanceTime(0.5);
            controller.ApplySnapshot(sim.CreateSnapshot(), ngoListening: true);

            for (int i = 0; i < 3; i++)
            {
                simulate.FrameUpdate();
            }

            VisualElement telemetryPanel = rootVisualElement.Q("telemetry-panel");
            Label phaseLabel = rootVisualElement.Q<Label>("phase-value");
            Label tickLabel = rootVisualElement.Q<Label>("tick-value");
            Label ngoLabel = rootVisualElement.Q<Label>("ngo-value");
            Button pauseButton = rootVisualElement.Q<Button>("pause-button");

            Assert.That(telemetryPanel, Is.Not.Null);
            Assert.That(telemetryPanel.layout.width, Is.GreaterThan(0f));
            Assert.That(telemetryPanel.layout.height, Is.GreaterThan(0f));
            Assert.That(phaseLabel.text, Is.EqualTo("RUNNING"));
            Assert.That(tickLabel.text, Is.EqualTo("10"));
            Assert.That(ngoLabel.text, Is.EqualTo("LISTENING"));
            Assert.That(pauseButton.enabledSelf, Is.True);

            bool pauseClicked = false;
            controller.PauseToggleRequested += () =>
            {
                pauseClicked = true;
                sim.SetPaused(true);
                controller.ApplySnapshot(sim.CreateSnapshot(), ngoListening: true);
            };

            simulate.Click(pauseButton);
            simulate.FrameUpdate();

            Assert.That(pauseClicked, Is.True, "Clicking pause-button did not raise PauseToggleRequested.");
            Assert.That(phaseLabel.text, Is.EqualTo("PAUSED"));
            Assert.That(pauseButton.text, Is.EqualTo("RESUME SIM"));

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }
    }
}
