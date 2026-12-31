using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class OvernightQaUiRegressionPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        [UnityTest]
        public IEnumerator R5_05_And_R6_01_RaidHud_SquadStatusAndContracts_NeverOverlap_AndContractRowsDoNotRebuildEveryFrame()
        {
            var camGo = new GameObject("OvernightQaHudTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("OvernightQaRaidHud");
            hudGo.SetActive(false);

            PanelRenderer panelRenderer = hudGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            RaidHudController controller = hudGo.AddComponent<RaidHudController>();
            hudGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 24);

            controller.SetHudVisible(true);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 30.0);

            var poses = new List<CoopPlayerPoseNetData>
            {
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 0, DisplayName = "Host", Hp = 100, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive },
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 2, DisplayName = "Partner", Hp = 80, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive }
            };
            controller.SetSquadStatusList(poses, localClientId: 0);

            var entries = new List<RaidContractTrackerEntry>
            {
                new RaidContractTrackerEntry("c1", "trader_medic", "Apotheke sichern", false, "obj1", "Besuche Linden-Apotheke", 0, 0, 1, false, false, "0/1"),
                new RaidContractTrackerEntry("c2", "trader_quartermaster", "Beißer abwehren", false, "obj2", "Eliminiere Zombies", 2, 0, 5, false, false, "2/5")
            };
            controller.SetContractTrackerVisible(true);
            controller.SetContractTrackerEntries(entries);

            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement timerCard = rootVisualElement.Q("raid-timer-card");
            VisualElement squadCard = rootVisualElement.Q("squad-status-card");
            VisualElement contractCard = rootVisualElement.Q("contract-tracker-card");
            VisualElement contractList = rootVisualElement.Q("contract-tracker-list");
            Assert.That(timerCard, Is.Not.Null);
            Assert.That(squadCard, Is.Not.Null);
            Assert.That(contractCard, Is.Not.Null);
            Assert.That(contractList, Is.Not.Null);
            Assert.That(contractList.childCount, Is.EqualTo(2));

            // R5-05: Timer, SquadStatus, and ContractTracker must stack cleanly in top-left-col without overlapping
            Assert.That(squadCard.worldBound.height, Is.GreaterThan(0f));
            Assert.That(contractCard.worldBound.height, Is.GreaterThan(0f));
            Assert.That(timerCard.worldBound.Overlaps(squadCard.worldBound), Is.False,
                $"raid-timer-card {timerCard.worldBound} must not overlap squad-status-card {squadCard.worldBound}.");
            Assert.That(squadCard.worldBound.Overlaps(contractCard.worldBound), Is.False,
                $"squad-status-card {squadCard.worldBound} must not overlap contract-tracker-card {contractCard.worldBound}.");

            // R6-01: Repeated HUD combat updates must NOT clear & rebuild contract-tracker-list children every frame
            VisualElement firstRowBefore = contractList[0];
            for (int frame = 0; frame < 5; frame++)
            {
                controller.BeginBatchUpdate();
                controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 30.0 + frame);
                controller.EndBatchUpdate();
                simulate.FrameUpdate();
            }

            Assert.That(contractList.childCount, Is.EqualTo(2));
            Assert.That(ReferenceEquals(firstRowBefore, contractList[0]), Is.True,
                "ContractTracker rows must not be destroyed and recreated on every HUD Render() frame.");

            // CR-07: At 115% HUD scale with 4 squad members, scaling top-left-col as one unit prevents overlap!
            GameSettingsState scaled = GameSettingsState.CreateDefault();
            scaled.HudScale = 1.15f;
            controller.ApplySettings(scaled);
            var fourPoses = new List<CoopPlayerPoseNetData>
            {
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 0, DisplayName = "Host", Hp = 100, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive },
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 2, DisplayName = "Partner2", Hp = 85, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive },
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 3, DisplayName = "Partner3", Hp = 60, MaxHp = 100, LifeState = (byte)PlayerLifeState.Downed },
                new CoopPlayerPoseNetData { Occupied = true, ClientId = 4, DisplayName = "Partner4", Hp = 100, MaxHp = 100, LifeState = (byte)PlayerLifeState.Alive }
            };
            controller.SetSquadStatusList(fourPoses, localClientId: 0);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(timerCard.worldBound.Overlaps(squadCard.worldBound), Is.False,
                $"At 115% HUD scale timer {timerCard.worldBound} must not overlap 4-player squad card {squadCard.worldBound}.");
            Assert.That(squadCard.worldBound.Overlaps(contractCard.worldBound), Is.False,
                $"At 115% HUD scale 4-player squad card {squadCard.worldBound} must not overlap contract card {contractCard.worldBound}.");

            // CR-01: ResetForNewRaid must clear stale contract tracker rows immediately!
            controller.ResetForNewRaid();
            simulate.FrameUpdate();
            Assert.That(contractList.childCount, Is.EqualTo(0),
                "ResetForNewRaid must immediately clear rendered contract tracker rows.");

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }
    }
}
