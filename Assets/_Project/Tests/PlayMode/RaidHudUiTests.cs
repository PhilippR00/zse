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

            // Issue #191: Melee range popup removed; hitmarker remains visible
            Assert.That(controller.IsMeleeRangeBadgeVisible, Is.False);
            Assert.That(controller.IsHitmarkerVisible, Is.True);

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator RaidHud_FireModeBadge_HiddenForMelee_StaticForPistol_AndCyclesForSmg()
        {
            var camGo = new GameObject("RaidHudFireModeTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("RaidHudFireModeTest");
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

            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig itemsConfig = ItemsAndLoadoutsConfig.Default();

            // 1. Controls help panel [F1] lists X / Feuermodus and renders SPACE Springen visibly
            VisualElement statusClusterCard = rootVisualElement.Q("status-cluster-card");
            VisualElement controlsHelpPanel = rootVisualElement.Q("controls-help-panel");
            Assert.That(statusClusterCard, Is.Not.Null);
            Assert.That(controlsHelpPanel, Is.Not.Null);

            controller.SetHudVisible(true);
            controller.ToggleControlsHelp();
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsControlsHelpVisible, Is.True);
            Assert.That(controlsHelpPanel.ClassListContains("hidden"), Is.False);
            Assert.That(controlsHelpPanel.layout.width, Is.GreaterThan(0f));
            Assert.That(controlsHelpPanel.layout.height, Is.GreaterThan(0f));
            Assert.That(statusClusterCard.worldBound.yMax, Is.LessThanOrEqualTo(controlsHelpPanel.worldBound.yMin + 1.5f),
                "Steuerungshilfe ([F1]) überlappt die Status-Karte.");
            Assert.That(controlsHelpPanel.worldBound.xMax, Is.LessThanOrEqualTo(rootVisualElement.worldBound.xMax + 1.5f),
                "Steuerungshilfe ([F1]) ragt rechts über den HUD-Rand hinaus.");
            Assert.That(controlsHelpPanel.worldBound.yMax, Is.LessThanOrEqualTo(rootVisualElement.worldBound.yMax + 1.5f),
                "Steuerungshilfe ([F1]) ragt unten über den HUD-Rand hinaus.");

            bool hasFireModeHint = false;
            Label jumpHintLabel = null;
            foreach (Label lbl in controlsHelpPanel.Query<Label>().ToList())
            {
                if (string.IsNullOrEmpty(lbl.text))
                {
                    continue;
                }

                if (lbl.text.Contains("X") && lbl.text.Contains("Feuermodus"))
                {
                    hasFireModeHint = true;
                }

                if (lbl.text.Contains("SPACE Springen"))
                {
                    jumpHintLabel = lbl;
                }
            }
            Assert.That(hasFireModeHint, Is.True, "Steuerungshilfe ([F1]) muss 'X' und 'Feuermodus' enthalten.");
            Assert.That(jumpHintLabel, Is.Not.Null, "Steuerungshilfe ([F1]) muss 'SPACE Springen' enthalten.");
            Assert.That(jumpHintLabel.resolvedStyle.display, Is.Not.EqualTo(DisplayStyle.None));
            Assert.That(jumpHintLabel.resolvedStyle.visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(jumpHintLabel.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpHintLabel.layout.height, Is.GreaterThan(0f));
            Assert.That(jumpHintLabel.worldBound.xMax, Is.LessThanOrEqualTo(controlsHelpPanel.worldBound.xMax + 1.5f),
                "Hinweis 'SPACE Springen' wird im Steuerungshinweis-Panel abgeschnitten.");
            Assert.That(jumpHintLabel.worldBound.yMax, Is.LessThanOrEqualTo(controlsHelpPanel.worldBound.yMax + 1.5f),
                "Hinweis 'SPACE Springen' ragt vertikal über das Steuerungshinweis-Panel hinaus.");

            controller.ToggleControlsHelp();
            simulate.FrameUpdate();

            // 2. Melee active (cleave weapon: Baseballschläger) -> badge hidden, ammo text preserved, noise profile shows reach & cleave
            var pistolLoadout = new ActiveRaidLoadout("melee_baseball_bat", "gun_pistol_9mm", 2, itemsConfig, ammoItemId: "ammo_9mm");
            Assert.That(pistolLoadout.TryAddInitialBackpackItem("ammo_9mm", 24), Is.True);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(pistolLoadout, "ammo_9mm", weaponCatalog);

            controller.SetHudVisible(true);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 12.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsFireModeBadgeVisible, Is.False);
            Assert.That(controller.CurrentAmmoText, Is.EqualTo("NAHKAMPF · LEISE"));
            Assert.That(controller.CurrentNoiseProfileText, Does.StartWith("LEISE · "));
            Assert.That(controller.CurrentNoiseProfileText, Does.Contain("2.6 m"));
            Assert.That(controller.CurrentNoiseProfileText, Does.Contain("2×"));

            // 3. Semi-only Pistol active -> visible, "EINZEL" without "[X]"
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 13.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsFireModeBadgeVisible, Is.True);
            Assert.That(controller.CurrentFireModeBadgeText, Is.EqualTo("EINZEL"));
            Assert.That(controller.CurrentFireModeBadgeText, Does.Not.Contain("[X]"));

            // 4. SMG (FullAuto default, Semi/Burst/FullAuto) -> cycles AUTO [X] -> EINZEL [X] -> SALVE [X] -> AUTO [X]
            var smgLoadout = new ActiveRaidLoadout("melee_combat_knife", "gun_smg_9mm", 2, itemsConfig, ammoItemId: "ammo_9mm");
            Assert.That(smgLoadout.TryAddInitialBackpackItem("ammo_9mm", 56), Is.True);
            combat.ResetFromRaidLoadout(smgLoadout, "ammo_9mm", weaponCatalog);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 14.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsFireModeBadgeVisible, Is.True);
            Assert.That(controller.CurrentFireModeBadgeText, Is.EqualTo("AUTO [X]"));

            Assert.That(combat.TryCycleFireMode(), Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 15.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(controller.CurrentFireModeBadgeText, Is.EqualTo("EINZEL [X]"));

            Assert.That(combat.TryCycleFireMode(), Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 16.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(controller.CurrentFireModeBadgeText, Is.EqualTo("SALVE [X]"));

            Assert.That(combat.TryCycleFireMode(), Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 17.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(controller.CurrentFireModeBadgeText, Is.EqualTo("AUTO [X]"));

            // Switching back to melee hides badge again
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Melee), Is.True);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 18.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(controller.IsFireModeBadgeVisible, Is.False);

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator RaidHud_ExtractionBanner_ShowsExtraktionInCountdown_ForQuietAndLoudZones()
        {
            var camGo = new GameObject("RaidHudExtractionTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("RaidHudExtractionTest");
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

            VisualElement extractionCard = rootVisualElement.Q("extraction-card");
            Label extractionCountdown = rootVisualElement.Q<Label>("extraction-countdown-value");
            Assert.That(extractionCard, Is.Not.Null);
            Assert.That(extractionCountdown, Is.Not.Null);

            // Quiet edge extraction (mirrors Issue #135 screenshot state: 0.3s remaining)
            controller.SetHudVisible(true);
            controller.SetExtractionBanner(true, "RUHIGE RAND-EXTRAKTION", isLoud: false, progress01: 0.9625f, remainingSeconds: 0.3);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsExtractionVisible, Is.True);
            Assert.That(controller.CurrentExtractionTitleText, Is.EqualTo("RUHIGE RAND-EXTRAKTION"));
            Assert.That(controller.CurrentExtractionCountdownText, Is.EqualTo("Extraktion in 0.3s"));
            Assert.That(extractionCountdown.text, Is.EqualTo("Extraktion in 0.3s"));
            Assert.That(extractionCard.ClassListContains("extraction-card-loud"), Is.False);
            Assert.That(extractionCountdown.layout.width, Is.GreaterThan(0f));
            Assert.That(extractionCountdown.layout.height, Is.GreaterThan(0f));
            Assert.That(extractionCountdown.worldBound.xMin, Is.GreaterThanOrEqualTo(extractionCard.worldBound.xMin - 1.5f),
                "Extraktions-Countdown ragt links über die Karte hinaus.");
            Assert.That(extractionCountdown.worldBound.xMax, Is.LessThanOrEqualTo(extractionCard.worldBound.xMax + 1.5f),
                "Extraktions-Countdown ragt rechts über die Karte hinaus.");
            Assert.That(extractionCountdown.worldBound.yMax, Is.LessThanOrEqualTo(extractionCard.worldBound.yMax + 1.5f),
                "Extraktions-Countdown ragt unten über die Karte hinaus.");

            // Loud early extraction with longer countdown (20.0s)
            controller.SetExtractionBanner(true, "LAUTE KURZ-EXTRAKTION · ALARM!", isLoud: true, progress01: 0.0f, remainingSeconds: 20.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(controller.IsExtractionVisible, Is.True);
            Assert.That(controller.CurrentExtractionTitleText, Is.EqualTo("LAUTE KURZ-EXTRAKTION · ALARM!"));
            Assert.That(controller.CurrentExtractionCountdownText, Is.EqualTo("Extraktion in 20.0s"));
            Assert.That(extractionCard.ClassListContains("extraction-card-loud"), Is.True);
            Assert.That(extractionCountdown.worldBound.xMax, Is.LessThanOrEqualTo(extractionCard.worldBound.xMax + 1.5f),
                "Lauter Extraktions-Countdown (20.0s) ragt rechts über die Karte hinaus.");

            // Non-positive and non-finite edge cases clamp cleanly to 0.0s
            controller.SetExtractionBanner(true, "RUHIGE RAND-EXTRAKTION", isLoud: false, progress01: 1.0f, remainingSeconds: -1.5);
            simulate.FrameUpdate();
            Assert.That(controller.CurrentExtractionCountdownText, Is.EqualTo("Extraktion in 0.0s"));
            Assert.That(RaidHudController.FormatExtractionCountdown(double.NaN), Is.EqualTo("Extraktion in 0.0s"));
            Assert.That(RaidHudController.FormatExtractionCountdown(double.PositiveInfinity), Is.EqualTo("Extraktion in 0.0s"));

            // Leaving the zone hides the banner
            controller.SetExtractionBanner(false, string.Empty, isLoud: false, progress01: 0f, remainingSeconds: 0.0);
            simulate.FrameUpdate();
            Assert.That(controller.IsExtractionVisible, Is.False);

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }
    }
}
