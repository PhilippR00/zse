using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Scene-/Combat-/Co-op-PlayMode tests for parabolic ballistics, ADS zoom FOV + sensitivity scaling,
    /// bipod crouch bonuses, and host-authoritative co-op parity.
    /// Kept strictly separate from RuntimeUITestFixture per UITK isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class WeaponBallisticsAndModdingPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private readonly List<GameObject> _tempObjects = new List<GameObject>();

        private sealed class BallisticDummyTarget : MonoBehaviour, IDamageableTarget
        {
            public int Hp = 200;
            public int HitCount;
            public int TotalDamageReceived;
            public Vector3 LastHitPoint;

            public bool IsAlive => Hp > 0;
            public Vector3 WorldPosition => transform.position;
            public Vector3 HeadWorldPosition => transform.position + Vector3.up * CombatImpactRules.DefaultHeadCenterOffsetMeters;
            public float HeadHitRadiusMeters => CombatImpactRules.DefaultHeadRadiusMeters;

            public bool ApplyHostDamage(int damage, Vector3 hitPoint)
            {
                if (!IsAlive) return false;
                HitCount++;
                TotalDamageReceived += damage;
                LastHitPoint = hitPoint;
                Hp = Mathf.Max(0, Hp - damage);
                return Hp <= 0;
            }

            public bool ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)
            {
                return ApplyHostDamage(damage, hitPoint);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            if (combat != null)
            {
                combat.SetCrouchOverrideForTest(null);
                combat.SetAimDownSightsInput(null);
            }

            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        private static IEnumerator LoadMap01()
        {
            ZseGameApp.DestroySingletonForTests();
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private BallisticDummyTarget CreateBoxTarget(string name, Vector3 centerWorldPos, Vector3 boxSize, int hp = 200)
        {
            var wrapper = new GameObject(name);
            wrapper.transform.position = centerWorldPos;
            BoxCollider col = wrapper.AddComponent<BoxCollider>();
            col.center = Vector3.zero;
            col.size = boxSize;
            BallisticDummyTarget target = wrapper.AddComponent<BallisticDummyTarget>();
            target.Hp = hp;
            _tempObjects.Add(wrapper);
            return target;
        }

        [UnityTest]
        public IEnumerator ParabolicBallistics_Pistol60m_HitsBeyondEffectiveRangeWithFalloffDamage()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            Vector3 arenaOrigin = new Vector3(140f, 120f, 140f);
            player.enabled = false;
            player.TeleportTo(arenaOrigin + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            for (int step = 0; step < 60 && combat.AdsBlend01 < 0.99f; step++)
            {
                yield return null;
            }
            Assert.That(combat.AdsBlend01, Is.GreaterThanOrEqualTo(0.99f));

            WeaponStatsSnapshot pistolStats = combat.ActiveFirearmStats;
            Assert.That(pistolStats.EffectiveRangeMeters, Is.EqualTo(35.0f).Within(0.01f));
            Assert.That(pistolStats.MaxBallisticRangeMeters, Is.EqualTo(120.0f).Within(0.01f));

            const float distance = 60.0f;
            float dropMeters = BallisticsRules.EvaluateDropMeters(
                distance,
                pistolStats.MuzzleVelocityMps,
                pistolStats.BulletDropGravityScale,
                pistolStats.ZeroingRangeMeters);
            Assert.That(dropMeters, Is.LessThan(0f));

            Transform camTarget = combat.transform.Find("CameraTarget");
            Vector3 origin = camTarget != null ? camTarget.position : (combat.transform.position + (Vector3.up * 1.60f));
            Vector3 fwd = Vector3.forward;
            Vector3 expectedHitCenter = origin + (fwd * distance) + (Vector3.up * dropMeters);
            BallisticDummyTarget target = CreateBoxTarget("Pistol60mTarget", expectedHitCenter, new Vector3(1.2f, 0.8f, 0.8f), hp: 200);
            Physics.SyncTransforms();

            AttackAttemptResult shot = combat.RequestAttack(fwd);
            Assert.That(shot.Succeeded, Is.True);
            Assert.That(target.HitCount, Is.EqualTo(1), "9mm shot must follow parabola past 35m effective range and hit target at 60m.");
            Assert.That(target.TotalDamageReceived, Is.LessThan(45).And.GreaterThanOrEqualTo(20));

            int expectedFalloffDmg = BallisticsRules.EvaluateDamageAtDistance(
                pistolStats.Damage,
                distance,
                pistolStats.EffectiveRangeMeters,
                pistolStats.MaxBallisticRangeMeters,
                pistolStats.MinDamageFalloffMultiplier);
            Assert.That(target.TotalDamageReceived, Is.EqualTo(expectedFalloffDmg).Within(1));
        }

        [UnityTest]
        public IEnumerator AdsZoomFov_SensitivityScale_AndBipodCrouchBonus_WorkOnAwp()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);
            combat.SetBaseFieldOfView(68.0f);

            // 1) 6× Scope on .308 AWP reduces TargetAdsFov <= 26° (against 68° base) & ActiveAdsZoomSensitivityScale < 0.45
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.Scope6x, 10, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            for (int step = 0; step < 80 && combat.AdsBlend01 < 0.99f; step++)
            {
                yield return null;
            }
            Assert.That(combat.AdsBlend01, Is.GreaterThanOrEqualTo(0.99f));

            float baseFov = combat.BaseCameraFov;
            float fov6x = combat.TargetAdsFov;
            float sens6x = combat.ActiveAdsZoomSensitivityScale;
            Assert.That(baseFov, Is.EqualTo(68.0f).Within(2.0f));
            Assert.That(fov6x, Is.LessThanOrEqualTo(26.0f));
            Assert.That(sens6x, Is.LessThan(0.45f));

            // 2) 3× Scope sits cleanly between 6× and Base FOV (~38° at 68° base)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.Scope3x, 10, switchToFirearm: true);
            for (int step = 0; step < 80 && combat.AdsBlend01 < 0.99f; step++)
            {
                yield return null;
            }
            float fov3x = combat.TargetAdsFov;
            Assert.That(fov3x, Is.GreaterThan(fov6x + 8.0f).And.LessThan(baseFov - 18.0f));
            Assert.That(fov3x, Is.EqualTo(38.0f).Within(3.0f));

            // 3) Bipod halves spread & strongly lowers recoil while crouching vs standing
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.Bipod, 10, switchToFirearm: true);
            for (int step = 0; step < 80 && combat.AdsBlend01 < 0.99f; step++)
            {
                yield return null;
            }

            combat.SetCrouchOverrideForTest(false);
            float standSpread = combat.GetCurrentSpreadDegrees();
            float standRecoil = combat.GetCurrentRecoilScale();

            combat.SetCrouchOverrideForTest(true);
            float crouchSpread = combat.GetCurrentSpreadDegrees();
            float crouchRecoil = combat.GetCurrentRecoilScale();

            Assert.That(crouchSpread, Is.EqualTo(standSpread * 0.50f).Within(0.01f));
            Assert.That(crouchRecoil, Is.EqualTo(standRecoil * 0.55f).Within(0.01f));
            combat.SetCrouchOverrideForTest(null);
        }

        [UnityTest]
        public IEnumerator CoopHostParity_Sniper308LongRange_AppliesBallisticDropFalloffAmmoAnd16BitFlags()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(coordinator.IsAuthority, Is.True);

            ZombieEnemyController targetZombie = FindAnyAliveZombie();
            Assert.That(targetZombie, Is.Not.Null, "Expected at least one alive ZombieEnemyController in Map01.");

            const ulong remoteClientId = 77UL;
            WeaponAttachmentFlags kit = WeaponAttachmentFlags.Scope6x | WeaponAttachmentFlags.Bipod | WeaponAttachmentFlags.Suppressor;
            Vector3 remotePos = new Vector3(140f, 120f, 140f);
            Vector3 origin = remotePos + (Vector3.up * 1.40f);

            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteClientId,
                "SniperClient",
                "melee_crowbar",
                "gun_sniper_308",
                "ammo_308",
                kit,
                totalAmmo: 15,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: remotePos);

            CoopRaidParticipantState p = coordinator.ParticipantSystem.GetParticipant(remoteClientId);
            Assert.That(p, Is.Not.Null);
            Assert.That((ushort)p.ActiveAttachments, Is.EqualTo((ushort)kit));
            Assert.That(p.ActiveFirearmWeaponId, Is.EqualTo("gun_sniper_308"));
            Assert.That(p.AmmoInMag, Is.EqualTo(5));
            Assert.That(p.AmmoReserve, Is.EqualTo(10));

            WeaponStatsSnapshot snap = (coordinator.WeaponCatalog ?? WeaponCatalogConfig.Default())
                .BuildWeaponStatsSnapshot("gun_sniper_308", kit);
            const float distance = 320.0f;
            Assert.That(distance, Is.GreaterThan(snap.EffectiveRangeMeters).And.LessThan(snap.MaxBallisticRangeMeters));

            float dropMeters = BallisticsRules.EvaluateDropMeters(
                distance,
                snap.MuzzleVelocityMps,
                snap.BulletDropGravityScale,
                snap.ZeroingRangeMeters);
            Assert.That(dropMeters, Is.LessThan(0f));

            Vector3 targetCenter = origin + (Vector3.forward * distance) + (Vector3.up * dropMeters);
            if (targetZombie.NavAgent != null)
            {
                targetZombie.NavAgent.enabled = false;
            }
            targetZombie.enabled = false;
            targetZombie.transform.position = targetCenter;

            BoxCollider hitBox = targetZombie.gameObject.AddComponent<BoxCollider>();
            hitBox.center = Vector3.zero;
            hitBox.size = new Vector3(1.6f, 1.4f, 0.8f);
            Physics.SyncTransforms();

            int hpBefore = targetZombie.State.CurrentHp;
            int expectedDmg = BallisticsRules.EvaluateDamageAtDistance(
                snap.Damage,
                distance,
                snap.EffectiveRangeMeters,
                snap.MaxBallisticRangeMeters,
                snap.MinDamageFalloffMultiplier);
            Assert.That(expectedDmg, Is.LessThan(snap.Damage));

            coordinator.ApplyClientAttackOnHost(remoteClientId, origin, Vector3.forward, weaponIndex: 1);

            Assert.That(p.AmmoInMag, Is.EqualTo(4), "Remote AWP shot should consume 1 round from magazine.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_308"), Is.EqualTo(14), "ammo_308 total must stay synced after shot.");
            Assert.That((ushort)p.ActiveAttachments, Is.EqualTo((ushort)kit), "16-bit AttachmentFlags must stay lossless.");

            if (expectedDmg >= hpBefore)
            {
                Assert.That(targetZombie.IsAlive, Is.False, "Parabolic 320m AWP shot should eliminate the zombie.");
                Assert.That(p.Kills, Is.GreaterThanOrEqualTo(1));
            }
            else
            {
                Assert.That(targetZombie.State.CurrentHp, Is.EqualTo(hpBefore - expectedDmg),
                    "Parabolic 320m AWP shot should apply exact falloff damage.");
            }
        }

        private static ZombieEnemyController FindAnyAliveZombie()
        {
            ZombieEnemyController[] all = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsAlive && all[i].State != null)
                {
                    return all[i];
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Isolated UI Toolkit PlayMode tests for the 6-slot Hub modding panel, ballistics readout,
    /// dynamic 12-mod Raid HUD badges, and ADS scope zoom indicator.
    /// </summary>
    [TestFixture]
    public sealed class WeaponBallisticsAndModdingUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void CleanupUiObjects()
        {
            if (_uiGo != null)
            {
                UnityEngine.Object.Destroy(_uiGo);
                _uiGo = null;
            }

            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
            }
        }

        private static TextAsset LoadDataTextAsset(string fileName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/" + fileName);
#else
            return null;
#endif
        }

        private HubBunkerUiController SetupHubUi(out PanelRenderer panelRenderer)
        {
            _camGo = new GameObject("BallisticsHubUiTestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("BallisticsHubUiTest");
            _uiGo.SetActive(false);

            panelRenderer = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController controller = _uiGo.AddComponent<HubBunkerUiController>();
            _uiGo.SetActive(true);
            return controller;
        }

        private RaidHudController SetupRaidHudUi(out PanelRenderer panelRenderer)
        {
            _camGo = new GameObject("BallisticsRaidHudCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("BallisticsRaidHudTest");
            _uiGo.SetActive(false);

            panelRenderer = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            RaidHudController controller = _uiGo.AddComponent<RaidHudController>();
            _uiGo.SetActive(true);
            return controller;
        }

        [UnityTest]
        public IEnumerator HubLoadout_SixSlotModdingAndBallistics_SwapsRedDotToScope6xAtomically()
        {
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            TraderCatalogConfig traderCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            BunkerAndCraftingConfig bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));
            WeaponCatalogConfig weaponCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("SniperModder", itemsCfg, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCfg);

            session.Profile.TryAddToStashAtomic("gun_sniper_308", 1);
            session.Profile.TryAddToStashAtomic("ammo_308", 20);
            session.Profile.TryAddToStashAtomic("mod_red_dot", 1);
            session.Profile.TryAddToStashAtomic("mod_scope_6x", 1);
            session.Profile.TryAddToStashAtomic("mod_bipod", 1);
            session.Profile.TryAddToStashAtomic("mod_tactical_stock", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_sniper_308").Succeeded, Is.True);

            ui.ModAttachRequested += modItemId =>
            {
                WeaponModdingActionResult res = session.TryAttachMod(modItemId);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModDetachRequested += flag =>
            {
                WeaponModdingActionResult res = session.TryDetachMod(flag);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModAttachInstanceRequested += (target, modItemId) =>
            {
                WeaponModdingActionResult res = session.TryAttachModToInstance(target, modItemId);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModDetachInstanceRequested += (target, flag) =>
            {
                WeaponModdingActionResult res = session.TryDetachModFromInstance(target, flag);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            Button slot2ModBtn = rootVisualElement.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtn, Is.Not.Null);
            loadoutScroll?.ScrollTo(slot2ModBtn);
            simulate.FrameUpdate();
            simulate.Click(slot2ModBtn);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));

            string[] slots = { "Muzzle", "Optic", "Magazine", "Rail", "Underbarrel", "Stock" };
            for (int i = 0; i < slots.Length; i++)
            {
                Assert.That(rootVisualElement.Q("modding-slot-card-" + slots[i]), Is.Not.Null, $"Missing slot card '{slots[i]}'.");
            }

            Assert.That(rootVisualElement.Q<Label>("modding-stat-eff-range").text, Is.EqualTo("260 m"));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-max-range").text, Is.EqualTo("580 m"));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-velocity").text, Is.EqualTo("920 m/s"));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-zoom").text, Does.Contain("KIMME"));

            ScrollView modSlotsScroll = rootVisualElement.Q<ScrollView>("modding-slots-scroll");
            Button redDotOptBtn = rootVisualElement.Q<Button>("modding-attach-btn-mod_red_dot");
            Assert.That(redDotOptBtn, Is.Not.Null, "Expected optic attach button for mod_red_dot.");
            modSlotsScroll?.ScrollTo(redDotOptBtn);
            simulate.FrameUpdate();
            simulate.Click(redDotOptBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.OpticSlotMask, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-zoom").text, Does.Contain("1× OPT"));

            Button scope6xOptBtn = rootVisualElement.Q<Button>("modding-attach-btn-mod_scope_6x");
            Assert.That(scope6xOptBtn, Is.Not.Null, "Expected optic swap button for mod_scope_6x while red dot is mounted.");
            modSlotsScroll?.ScrollTo(scope6xOptBtn);
            simulate.FrameUpdate();
            simulate.Click(scope6xOptBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.OpticSlotMask, Is.EqualTo(WeaponAttachmentFlags.Scope6x));
            Assert.That(session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1), "Atomic swap must return mod_red_dot to stash.");
            Assert.That(session.Profile.Stash.GetCount("mod_scope_6x"), Is.EqualTo(0));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-zoom").text, Does.Contain("6×"));
            Assert.That(rootVisualElement.Q<Label>("modding-detail-badges-pill").text, Does.Contain("[6X]"));
        }

        [UnityTest]
        public IEnumerator RaidHud_Dynamic12ModBadgesAndScopeZoomIndicator_DisplayCorrectly()
        {
            RaidHudController controller = SetupRaidHudUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            WeaponCatalogConfig weaponCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("HudSniper", itemsCfg, new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCfg);

            session.Profile.TryAddToStashAtomic("gun_sniper_308", 1);
            session.Profile.TryAddToStashAtomic("ammo_308", 15);
            session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            session.Profile.TryAddToStashAtomic("mod_scope_6x", 1);
            session.Profile.TryAddToStashAtomic("mod_bipod", 1);
            session.Profile.TryAddToStashAtomic("mod_tactical_stock", 1);

            WeaponAttachmentFlags kit =
                WeaponAttachmentFlags.Suppressor |
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.Bipod |
                WeaponAttachmentFlags.TacticalStock;

            var loadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 15,
                putAntidoteInSecureContainer: false,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 1,
                waterCount: 1,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_sniper_308",
                ammoItemId: "ammo_308",
                firearmAttachments: kit);
            Assert.That(session.TryStartRaid(loadout), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: weaponCfg);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);

            controller.SetHudVisible(true);
            controller.ApplyCombatState(combat, antidoteCount: 0, raidTimeSeconds: 60.0);
            controller.SetScopeZoomState(combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm), adsBlend01: 0.90f);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement badgesRow = rootVisualElement.Q("weapon-mod-badges-row");
            Assert.That(badgesRow, Is.Not.Null);

            Assert.That(badgesRow.Q<Label>("weapon-mod-badge-Suppressor")?.text, Is.EqualTo("[SD]"));
            Assert.That(badgesRow.Q<Label>("weapon-mod-badge-Scope6x")?.text, Is.EqualTo("[6X]"));
            Assert.That(badgesRow.Q<Label>("weapon-mod-badge-Bipod")?.text, Is.EqualTo("[BIP]"));
            Assert.That(badgesRow.Q<Label>("weapon-mod-badge-TacticalStock")?.text, Is.EqualTo("[STK]"));

            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Scope6x), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Bipod), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.TacticalStock), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Optic), Is.False);

            Label scopeIndicator = rootVisualElement.Q<Label>("scope-zoom-indicator");
            Assert.That(scopeIndicator, Is.Not.Null);
            Assert.That(scopeIndicator.ClassListContains("hidden"), Is.False, "Scope zoom indicator must be visible during 6× ADS.");
            Assert.That(scopeIndicator.text, Does.Contain("6×"));

            // Leaving ADS hides scope indicator again
            controller.SetScopeZoomState(combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm), adsBlend01: 0.0f);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(scopeIndicator.ClassListContains("hidden"), Is.True, "Scope zoom indicator must hide outside ADS.");
        }
    }
}
