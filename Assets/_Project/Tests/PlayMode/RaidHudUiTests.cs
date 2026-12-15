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
    public sealed class RaidHudUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        [UnityTest]
        public IEnumerator RaidHud_DisplaysHpStaminaWeaponAmmoAndNoise_Accurately()
        {
            var camGo = new GameObject("RaidHudUiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("RaidHudTest");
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
            var bus = new NoiseEventBus();

            controller.SetHudVisible(true);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 45.0);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement vitalsCard = rootVisualElement.Q("vitals-card");
            VisualElement weaponCard = rootVisualElement.Q("weapon-card");
            Assert.That(vitalsCard.layout.width, Is.GreaterThan(0f));
            Assert.That(weaponCard.layout.width, Is.GreaterThan(0f));
            Assert.That(rootVisualElement.Q<Label>("move-stamina-value").text, Is.EqualTo("100%"));
            Assert.That(rootVisualElement.Q<Label>("combat-stamina-value").text, Is.EqualTo("100%"));
            Assert.That(controller.CurrentWeaponText, Is.EqualTo("Brechstange"));
            Assert.That(controller.CurrentAmmoText, Is.EqualTo("NAHKAMPF · LEISE"));

            // Switch to firearm and shoot -> loud noise & ammo decrements
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            AttackAttemptResult shot = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(shot.Succeeded, Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 46.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.CurrentWeaponText, Is.EqualTo("9mm Pistole"));
            Assert.That(controller.CurrentAmmoText, Is.EqualTo("11 / 12"));
            Assert.That(controller.CurrentNoiseText, Does.StartWith("LAUT"));

            // Verify crosshair, melee range indicator, and hitmarker feedback
            VisualElement crosshair = rootVisualElement.Q("crosshair-reticle");
            Assert.That(crosshair, Is.Not.Null);
            Assert.That(crosshair.layout.width, Is.GreaterThan(0f));

            controller.SetMeleeTargetInRange(true);
            controller.TriggerHitmarker(isKill: true, durationSeconds: 1.0f);
            simulate.FrameUpdate();

            Assert.That(controller.IsMeleeRangeBadgeVisible, Is.True);
            Assert.That(controller.IsHitmarkerVisible, Is.True);

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }
    }
}
