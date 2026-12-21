using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Milestone 4.2 PlayMode verification gate:
    /// - Dynamic equipping of all 7 FP weapons (3 melee + 4 firearm) via Resources prefabs
    /// - Visible mod mounting onto Anchor_Muzzle, Anchor_Optic, Anchor_Mag, Anchor_Rail
    /// - Strict ShadowCastingMode.Off on all dynamic weapon & mod renderers (BUG-012)
    /// - Smooth ADS pivot + FOV transition and Optic spread tightening
    /// - 12G multi-pellet hitscan (Physics.RaycastNonAlloc)
    /// - Suppressor noise radius reduction (Zombie perception) + dimmed muzzle flash/smoke
    /// - TacticalLight upgrading the single [F] PlayerFlashlight SpotLight (no duplicate light)
    /// - Distinct procedural weapon audio clip selection
    /// - SurvivorAppearanceRig 3rd-person world weapon + mod mounting in Hub_Bunker
    /// </summary>
    [TestFixture]
    public sealed class Milestone42WeaponsAndModdingPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";

        private sealed class DummyDamageTarget : MonoBehaviour, IDamageableTarget
        {
            public int Hp { get; private set; } = 500;
            public int HitCount { get; private set; }
            public int TotalDamageReceived { get; private set; }
            public bool IsAlive => Hp > 0;
            public Vector3 WorldPosition => transform.position;
            public Vector3 HeadWorldPosition => transform.position + Vector3.up * CombatImpactRules.DefaultHeadCenterOffsetMeters;
            public float HeadHitRadiusMeters => CombatImpactRules.DefaultHeadRadiusMeters;

            public bool ApplyHostDamage(int damage, Vector3 hitPoint)
            {
                if (!IsAlive || damage <= 0) return false;
                HitCount++;
                TotalDamageReceived += damage;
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
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator All7Weapons_And4Mods_EquipCleanly_WithAnchors_ShadowOff_AndDistinctAudioVfx()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            ZseCombatAndWorldVfx vfx = Object.FindAnyObjectByType<ZseCombatAndWorldVfx>();

            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(audio, Is.Not.Null);
            Assert.That(vfx, Is.Not.Null);

            // Verify all 7 FP weapon Resources prefabs + 4 Mod Resources prefabs exist
            string[] allWeaponIds =
            {
                "melee_crowbar",
                "melee_combat_knife",
                "melee_fire_axe",
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556"
            };

            for (int i = 0; i < allWeaponIds.Length; i++)
            {
                string path = PlayerCombatBridge.GetFirstPersonWeaponResourcePath(allWeaponIds[i]);
                GameObject prefab = Resources.Load<GameObject>(path);
                Assert.That(prefab, Is.Not.Null, $"Missing FP weapon Resources prefab for '{allWeaponIds[i]}' at '{path}'.");
            }

            WeaponAttachmentFlags[] modFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < modFlags.Length; i++)
            {
                string path = PlayerCombatBridge.GetAttachmentResourcePath(modFlags[i]);
                if (string.IsNullOrEmpty(path))
                {
                    continue;
                }

                GameObject modPrefab = Resources.Load<GameObject>(path);
                Assert.That(modPrefab, Is.Not.Null, $"Missing mod Resources prefab for '{modFlags[i]}' at '{path}'.");
            }

            // Test all 3 melee weapons + distinct procedural audio
            string[] meleeIds = { "melee_crowbar", "melee_combat_knife", "melee_fire_axe" };
            string[] expectedMeleeClips = { "ZSE_CrowbarSwing", "ZSE_KnifeSwing", "ZSE_FireAxeSwing" };

            for (int i = 0; i < meleeIds.Length; i++)
            {
                combat.EquipWeaponsAndAttachments(meleeIds[i], "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: false);
                yield return null;

                Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo(meleeIds[i]));
                Assert.That(combat.ActiveMeleeViewModel, Is.Not.Null);
                Assert.That(combat.ActiveMeleeViewModel.activeSelf, Is.True);
                AssertAllLocalRenderersShadowOff(combat.gameObject, meleeIds[i]);

                combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
                AttackAttemptResult meleeAttack = combat.RequestAttack(combat.transform.forward);
                Assert.That(meleeAttack.Succeeded, Is.True, $"Melee attack failed for {meleeIds[i]}");
                Assert.That(audio.LastPlayedClipName, Is.EqualTo(expectedMeleeClips[i]));
            }

            // Test all 4 firearms + anchor presence + distinct procedural audio
            string[] firearmIds = { "gun_pistol_9mm", "gun_smg_9mm", "gun_shotgun_12g", "gun_carbine_556" };
            string[] expectedGunClips = { "ZSE_Gunshot9mm", "ZSE_GunshotSmg9mm", "ZSE_GunshotShotgun12g", "ZSE_GunshotCarbine556" };

            for (int i = 0; i < firearmIds.Length; i++)
            {
                combat.EquipWeaponsAndAttachments("melee_crowbar", firearmIds[i], WeaponAttachmentFlags.None, 40, switchToFirearm: true);
                yield return null;

                Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo(firearmIds[i]));
                Assert.That(combat.ActiveFirearmViewModel, Is.Not.Null);
                Assert.That(combat.ActiveFirearmViewModel.activeSelf, Is.True);
                Assert.That(combat.FindActiveFirearmAnchor("Anchor_Muzzle"), Is.Not.Null, $"{firearmIds[i]} missing Anchor_Muzzle.");
                Assert.That(combat.FindActiveFirearmAnchor("Anchor_Optic"), Is.Not.Null, $"{firearmIds[i]} missing Anchor_Optic.");
                Assert.That(combat.FindActiveFirearmAnchor("Anchor_Mag"), Is.Not.Null, $"{firearmIds[i]} missing Anchor_Mag.");
                Assert.That(combat.FindActiveFirearmAnchor("Anchor_Rail"), Is.Not.Null, $"{firearmIds[i]} missing Anchor_Rail.");
                AssertAllLocalRenderersShadowOff(combat.gameObject, firearmIds[i]);

                combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
                AttackAttemptResult gunAttack = combat.RequestAttack(combat.transform.forward);
                Assert.That(gunAttack.Succeeded, Is.True, $"Firearm attack failed for {firearmIds[i]}");
                Assert.That(audio.LastPlayedClipName, Is.EqualTo(expectedGunClips[i]));
                Assert.That(vfx.LastMuzzleSmokeSuppressed, Is.False);
            }

            // Mount all 4 mods onto 5.56 Carbine and verify Anchor_* parenting + ShadowCastingMode.Off + suppressed audio/VFX
            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.Suppressor |
                                            WeaponAttachmentFlags.Optic |
                                            WeaponAttachmentFlags.ExtendedMagazine |
                                            WeaponAttachmentFlags.TacticalLight;
            combat.EquipWeaponsAndAttachments("melee_combat_knife", "gun_carbine_556", allMods, 60, switchToFirearm: true);
            yield return null;

            WeaponAttachmentFlags[] coreFourMods =
            {
                WeaponAttachmentFlags.Suppressor,
                WeaponAttachmentFlags.Optic,
                WeaponAttachmentFlags.ExtendedMagazine,
                WeaponAttachmentFlags.TacticalLight
            };
            for (int i = 0; i < coreFourMods.Length; i++)
            {
                WeaponAttachmentFlags f = coreFourMods[i];
                GameObject modGo = combat.GetMountedAttachmentObject(f);
                Assert.That(modGo, Is.Not.Null, $"Mod {f} was not mounted on gun_carbine_556.");
                Transform expectedAnchor = combat.FindActiveFirearmAnchor(PlayerCombatBridge.GetAnchorNameForFlag(f));
                Assert.That(modGo.transform.parent, Is.EqualTo(expectedAnchor), $"Mod {f} must be parented to {expectedAnchor.name}.");
                Assert.That(modGo.activeInHierarchy, Is.True);
            }

            AssertAllLocalRenderersShadowOff(combat.gameObject, "gun_carbine_556_AllMods");

            combat.TickLocomotionAndTimers(1.0, isMoving: false, wantsSprint: false);
            AttackAttemptResult supShot = combat.RequestAttack(combat.transform.forward);
            Assert.That(supShot.Succeeded, Is.True);
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_GunshotSuppressed"));
            Assert.That(vfx.LastMuzzleSmokeSuppressed, Is.True);
            Assert.That(vfx.LastMuzzleSmokeEmitCount, Is.LessThanOrEqualTo(3));

            // Shotgun does not support Suppressor -> verify Suppressor is NOT mounted while other 3 mods mount
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_shotgun_12g", allMods, 24, switchToFirearm: true);
            yield return null;
            Assert.That(combat.GetMountedAttachmentObject(WeaponAttachmentFlags.Suppressor), Is.Null);
            Assert.That(combat.GetMountedAttachmentObject(WeaponAttachmentFlags.Optic), Is.Not.Null);
            Assert.That(combat.GetMountedAttachmentObject(WeaponAttachmentFlags.ExtendedMagazine), Is.Not.Null);
            Assert.That(combat.GetMountedAttachmentObject(WeaponAttachmentFlags.TacticalLight), Is.Not.Null);
            AssertAllLocalRenderersShadowOff(combat.gameObject, "gun_shotgun_12g_Mods");
        }

        [UnityTest]
        public IEnumerator AdsTransition_SmoothlyMovesPivotAndFov_AndOpticTightensSpread()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            yield return null;

            float hipFov = combat.CurrentCameraFov;
            Vector3 hipPivotPos = combat.ActiveWeaponPivot.localPosition;
            float hipSpread = combat.GetCurrentSpreadDegrees();

            combat.SetAimDownSightsInput(true);
            float deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 < 0.98f)
            {
                yield return null;
            }

            Assert.That(combat.IsAimingDownSights, Is.True);
            Assert.That(combat.AdsBlend01, Is.GreaterThan(0.95f));
            Assert.That(combat.CurrentCameraFov, Is.LessThan(hipFov - 8.0f), "ADS must smoothly narrow camera FOV.");
            Assert.That(Vector3.Distance(combat.ActiveWeaponPivot.localPosition, hipPivotPos), Is.GreaterThan(0.10f),
                "ADS must move weapon pivot toward center sightline.");
            float adsSpreadNoOptic = combat.GetCurrentSpreadDegrees();
            Assert.That(adsSpreadNoOptic, Is.LessThan(hipSpread * 0.35f));

            // Equip Optic and verify even tighter ADS spread and zoom
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.Optic, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 < 0.98f)
            {
                yield return null;
            }

            float adsSpreadWithOptic = combat.GetCurrentSpreadDegrees();
            Assert.That(adsSpreadWithOptic, Is.LessThan(adsSpreadNoOptic * 0.70f), "RedDot Optic must noticeably tighten ADS spread.");

            // Verify RedDot ADS sightline aligns dead-on CameraTarget center (no horizontal/vertical drift)
            Transform camTarget = combat.ActiveWeaponPivot != null ? combat.ActiveWeaponPivot.parent : null;
            if (camTarget != null)
            {
                Vector3 sightInCamTarget = camTarget.InverseTransformPoint(combat.GetActiveAdsSightWorldPosition());
                Assert.That(Mathf.Abs(sightInCamTarget.x), Is.LessThan(0.012f),
                    $"ADS sightline must be horizontally centered on crosshair (x={sightInCamTarget.x:F4}).");
                Assert.That(Mathf.Abs(sightInCamTarget.y), Is.LessThan(0.012f),
                    $"ADS sightline must be vertically centered on crosshair (y={sightInCamTarget.y:F4}).");
            }

            // Release ADS and verify smooth return
            combat.SetAimDownSightsInput(false);
            deadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 > 0.02f)
            {
                yield return null;
            }

            Assert.That(combat.IsAimingDownSights, Is.False);
            Assert.That(combat.CurrentCameraFov, Is.EqualTo(hipFov).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator Shotgun12g_MultiPelletHitscan_AppliesMultiplePelletHits()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_shotgun_12g", WeaponAttachmentFlags.None, 18, switchToFirearm: true);
            yield return null;

            GameObject targetGo = new GameObject("ShotgunPelletTarget");
            try
            {
                Vector3 aimOrigin = combat.transform.position + Vector3.up * 0.85f;
                Vector3 fwd = combat.transform.forward;
                targetGo.transform.position = aimOrigin + (fwd * 3.5f);
                BoxCollider box = targetGo.AddComponent<BoxCollider>();
                box.size = new Vector3(1.8f, 2.6f, 0.5f);
                DummyDamageTarget dummy = targetGo.AddComponent<DummyDamageTarget>();

                combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
                AttackAttemptResult res = combat.RequestAttack(fwd);

                Assert.That(res.Succeeded, Is.True);
                Assert.That(res.PelletCount, Is.EqualTo(8));
                Assert.That(combat.LastShotPelletCount, Is.EqualTo(8));
                Assert.That(dummy.HitCount, Is.GreaterThanOrEqualTo(4), "12G close-range blast should land multiple pellets on target.");
                Assert.That(dummy.TotalDamageReceived, Is.EqualTo(res.Damage * dummy.HitCount));
            }
            finally
            {
                Object.Destroy(targetGo);
            }
        }

        [UnityTest]
        public IEnumerator Suppressor_ReducesNoiseRadiusAndFlash_SoDistantZombieDoesNotHearShot()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // Find an active Walker and warp to ~26m away (outside suppressed 15.4m radius, inside loud 44m radius)
            ZombieEnemyController walker = null;
            for (int i = 0; i < coordinator.ActiveZombies.Count; i++)
            {
                if (coordinator.ActiveZombies[i] != null && coordinator.ActiveZombies[i].Archetype == EnemyArchetype.Walker)
                {
                    walker = coordinator.ActiveZombies[i];
                    break;
                }
            }

            Assert.That(walker, Is.Not.Null, "Expected a Walker zombie in Map01.");
            walker.gameObject.SetActive(true);
            walker.ResetForNewRaid();

            Vector3 playerPos = combat.transform.position;
            Vector3 desiredZombiePos = playerPos - (combat.transform.forward * 26f);
            if (NavMesh.SamplePosition(desiredZombiePos, out NavMeshHit navHit, 12f, NavMesh.AllAreas))
            {
                desiredZombiePos = navHit.position;
            }
            walker.NavAgent.Warp(desiredZombiePos);
            walker.transform.rotation = Quaternion.LookRotation(-combat.transform.forward, Vector3.up);
            yield return null;

            // 1) Fire suppressed pistol -> noise radius 15.4m (< 26m), dimmed flash, zombie stays IdlePatrol
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor, 24, switchToFirearm: true);
            yield return null;

            combat.TickLocomotionAndTimers(1.0, isMoving: false, wantsSprint: false);
            AttackAttemptResult supShot = combat.RequestAttack(combat.transform.forward);
            Assert.That(supShot.Succeeded, Is.True);
            Assert.That(supShot.EmittedNoise.RadiusMeters, Is.LessThan(20f));
            Assert.That(combat.LastFireWasSuppressed, Is.True);
            Assert.That(combat.LastMuzzleFlashScale, Is.LessThan(0.5f));

            for (int f = 0; f < 8; f++) yield return null;
            Assert.That(walker.State.State, Is.EqualTo(EnemyAiState.IdlePatrol),
                "Distant Walker (~26m) should NOT be alerted by suppressed 9mm pistol shot (radius 15.4m).");

            // 2) Fire unsuppressed pistol -> noise radius 44m (> 26m), full flash, zombie hears gunshot!
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: true);
            yield return null;

            combat.TickLocomotionAndTimers(1.0, isMoving: false, wantsSprint: false);
            AttackAttemptResult loudShot = combat.RequestAttack(combat.transform.forward);
            Assert.That(loudShot.Succeeded, Is.True);
            Assert.That(loudShot.EmittedNoise.RadiusMeters, Is.GreaterThan(35f));
            Assert.That(combat.LastFireWasSuppressed, Is.False);
            Assert.That(combat.LastMuzzleFlashScale, Is.GreaterThanOrEqualTo(0.99f));

            float waitEnd = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < waitEnd && walker.State.State == EnemyAiState.IdlePatrol)
            {
                yield return null;
            }

            Assert.That(
                walker.State.State == EnemyAiState.InvestigateNoise || walker.State.State == EnemyAiState.Chase,
                Is.True,
                $"Walker should investigate/chase loud unsuppressed gunshot (got {walker.State.State}).");
        }

        [UnityTest]
        public IEnumerator TacticalLight_UpgradesSinglePlayerFlashlight_WithZeroDuplicateLights_AndLowerDrain()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            SuburbAtmosphereController atmosphereCtrl = Object.FindAnyObjectByType<SuburbAtmosphereController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(atmosphereCtrl, Is.Not.Null);

            // Switch to QuarantineNight and enable [F] flashlight
            coordinator.RequestToggleTimeOfDay();
            if (!coordinator.Atmosphere.IsFlashlightOn)
            {
                coordinator.RequestToggleFlashlight();
            }

            // 1) Baseline firearm without TacticalLight
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: true);
            yield return null;

            Light[] rigLightsBaseline = combat.GetComponentsInChildren<Light>(includeInactive: true);
            Assert.That(rigLightsBaseline.Length, Is.EqualTo(1), "PlayerRig must contain strictly 1 Light (PlayerFlashlight).");
            Light flashlight = atmosphereCtrl.PlayerFlashlight;
            Assert.That(flashlight, Is.Not.Null);
            Assert.That(flashlight.type, Is.EqualTo(LightType.Spot));
            Assert.That(flashlight.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(flashlight.enabled, Is.True);

            float baselineRange = flashlight.range;
            float baselineIntensity = flashlight.intensity;
            float drainBaselineBefore = coordinator.Atmosphere.BatteryPercent;
            coordinator.Atmosphere.Tick(4.0 * combat.ActiveTacticalLightDrainMultiplier);
            float baselineDrain = drainBaselineBefore - coordinator.Atmosphere.BatteryPercent;

            // 2) Mount TacticalLight -> upgrades single SpotLight range/intensity + slower drain, NO second Light!
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.TacticalLight, 24, switchToFirearm: true);
            yield return null;

            Light[] rigLightsUpgraded = combat.GetComponentsInChildren<Light>(includeInactive: true);
            Assert.That(rigLightsUpgraded.Length, Is.EqualTo(1), "TacticalLight mod must NEVER create a second Light component!");
            Assert.That(flashlight.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(flashlight.range, Is.GreaterThan(baselineRange * 1.25f), "TacticalLight must extend PlayerFlashlight range.");
            Assert.That(flashlight.intensity, Is.GreaterThan(baselineIntensity * 1.15f), "TacticalLight must boost PlayerFlashlight intensity.");
            AssertAllLocalRenderersShadowOff(combat.gameObject, "TacticalLight_Equipped");

            float drainTacBefore = coordinator.Atmosphere.BatteryPercent;
            coordinator.Atmosphere.Tick(4.0 * combat.ActiveTacticalLightDrainMultiplier);
            float tacDrain = drainTacBefore - coordinator.Atmosphere.BatteryPercent;
            Assert.That(tacDrain, Is.LessThan(baselineDrain * 0.85f), "TacticalLight must reduce flashlight battery drain.");
        }

        [UnityTest]
        public IEnumerator SurvivorAppearanceRig_MountsWorldWeaponsAndMods_InHubBunker()
        {
            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            HubBunkerSceneController hubScene = Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(hubScene, Is.Not.Null);
            SurvivorAppearanceRig rig = hubScene.SurvivorAppearance;
            Assert.That(rig, Is.Not.Null, "Hub_Bunker missing SurvivorAppearanceRig.");

            // Verify all 7 World weapon Resources prefabs exist
            string[] worldIds =
            {
                "melee_crowbar",
                "melee_combat_knife",
                "melee_fire_axe",
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556"
            };

            for (int i = 0; i < worldIds.Length; i++)
            {
                string path = SurvivorAppearanceRig.GetWorldWeaponResourcePath(worldIds[i]);
                Assert.That(Resources.Load<GameObject>(path), Is.Not.Null, $"Missing World weapon prefab '{path}'.");
            }

            // Test FireAxe + Carbine556 with all 4 mods on Hub 3D Survivor
            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.Suppressor |
                                            WeaponAttachmentFlags.Optic |
                                            WeaponAttachmentFlags.ExtendedMagazine |
                                            WeaponAttachmentFlags.TacticalLight;

            rig.ApplyWeaponLoadout(
                takeMelee: true,
                meleeWeaponId: "melee_fire_axe",
                takeFirearm: true,
                firearmWeaponId: "gun_carbine_556",
                firearmAttachments: allMods);
            yield return null;

            Assert.That(rig.IsMeleeVisible, Is.True);
            Assert.That(rig.IsFirearmVisible, Is.True);
            Assert.That(rig.IsCrowbarVisible, Is.True);
            Assert.That(rig.IsPistolVisible, Is.True);
            Assert.That(rig.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(rig.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(rig.ActiveMeleeWorldObject, Is.Not.Null);
            Assert.That(rig.ActiveFirearmWorldObject, Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.Suppressor), Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.Optic), Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.ExtendedMagazine), Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.TacticalLight), Is.Not.Null);

            // Test Knife + Suppressed 9mm Pistol
            rig.ApplyWeaponLoadout(
                takeMelee: true,
                meleeWeaponId: "melee_combat_knife",
                takeFirearm: true,
                firearmWeaponId: "gun_pistol_9mm",
                firearmAttachments: WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.TacticalLight);
            yield return null;

            Assert.That(rig.ActiveMeleeWeaponId, Is.EqualTo("melee_combat_knife"));
            Assert.That(rig.ActiveFirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.Suppressor), Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.TacticalLight), Is.Not.Null);
            Assert.That(rig.GetMountedAttachmentObject(WeaponAttachmentFlags.Optic), Is.Null);

            // Test empty loadout hides both
            rig.ApplyLoadout(new LoadoutSelection(takeMelee: false, takeFirearm: false, ammoCount: 0, putAntidoteInSecureContainer: false));
            yield return null;

            Assert.That(rig.IsMeleeVisible, Is.False);
            Assert.That(rig.IsFirearmVisible, Is.False);
        }

        [UnityTest]
        public IEnumerator Phase2All7Weapons_UseFpViktorArms_LockPalmsInHipAndAds_TransparentReflex_PreciseAds_AndWearMpb()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);

            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.Suppressor |
                                            WeaponAttachmentFlags.Optic |
                                            WeaponAttachmentFlags.ExtendedMagazine |
                                            WeaponAttachmentFlags.TacticalLight;

            // 1) Verify all 3 v2 Melee weapons show FP_Viktor_Arms & lock palm(s) tightly onto Anchor_Grip_R (/L)
            string[] meleeIds = { "melee_crowbar", "melee_combat_knife", "melee_fire_axe" };
            for (int i = 0; i < meleeIds.Length; i++)
            {
                combat.EquipWeaponsAndAttachments(meleeIds[i], "gun_carbine_556", WeaponAttachmentFlags.None, 30, switchToFirearm: false);
                yield return null;

                Assert.That(combat.FpArmsController, Is.Not.Null);
                Assert.That(combat.FpArmsController.HasValidRig, Is.True);
                Assert.That(combat.FpArmsController.IsArmsVisible, Is.True, $"FP_Viktor_Arms must be visible on v2 {meleeIds[i]}.");
                AssertAllLocalRenderersShadowOff(combat.gameObject, $"Phase2_{meleeIds[i]}");

                Transform gripR = FindDescendantByName(combat.ActiveMeleeViewModel.transform, "Anchor_Grip_R");
                Assert.That(gripR, Is.Not.Null, $"{meleeIds[i]} missing Anchor_Grip_R.");
                float rErr = Vector3.Distance(combat.FpArmsController.RightPalmWorldPosition, gripR.position);
                Assert.That(rErr, Is.LessThan(0.035f), $"{meleeIds[i]} right palm drifted from Anchor_Grip_R ({rErr:F4}m).");

                Transform gripL = FindDescendantByName(combat.ActiveMeleeViewModel.transform, "Anchor_Grip_L");
                if (gripL != null)
                {
                    float lErr = Vector3.Distance(combat.FpArmsController.LeftPalmWorldPosition, gripL.position);
                    Assert.That(lErr, Is.LessThan(0.035f), $"{meleeIds[i]} left palm drifted from Anchor_Grip_L ({lErr:F4}m).");
                }
            }

            // 2) Verify all 4 v2 Firearms lock BOTH palms tightly onto Anchor_Grip_R & Anchor_Grip_L in HIP and FULL ADS + < 4mm sightline!
            string[] firearmIds = { "gun_pistol_9mm", "gun_smg_9mm", "gun_shotgun_12g", "gun_carbine_556" };
            Transform camTarget = combat.ActiveWeaponPivot != null ? combat.ActiveWeaponPivot.parent : null;
            Assert.That(camTarget, Is.Not.Null);

            for (int i = 0; i < firearmIds.Length; i++)
            {
                string fid = firearmIds[i];
                combat.EquipWeaponsAndAttachments("melee_fire_axe", fid, allMods, 60, switchToFirearm: true);
                combat.SetAimDownSightsInput(false);
                yield return null;
                yield return null;

                Assert.That(combat.FpArmsController.IsArmsVisible, Is.True, $"FP_Viktor_Arms must be visible on v2 {fid}.");
                SkinnedMeshRenderer[] armSmrs = combat.FpArmsController.ArmsInstance.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                Assert.That(armSmrs.Length, Is.GreaterThanOrEqualTo(1));
                for (int s = 0; s < armSmrs.Length; s++)
                {
                    Assert.That(armSmrs[s].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                    Assert.That(armSmrs[s].updateWhenOffscreen, Is.True);
                }
                AssertAllLocalRenderersShadowOff(combat.gameObject, $"Phase2_{fid}_Hip");

                Transform gripR = combat.FindActiveFirearmAnchor("Anchor_Grip_R");
                Transform gripL = combat.FindActiveFirearmAnchor("Anchor_Grip_L");
                Assert.That(gripR, Is.Not.Null, $"{fid} missing Anchor_Grip_R.");
                Assert.That(gripL, Is.Not.Null, $"{fid} missing Anchor_Grip_L.");

                float hipRErr = Vector3.Distance(combat.FpArmsController.RightPalmWorldPosition, gripR.position);
                float hipLErr = Vector3.Distance(combat.FpArmsController.LeftPalmWorldPosition, gripL.position);
                Assert.That(hipRErr, Is.LessThan(0.035f), $"{fid} HIP right palm drifted ({hipRErr:F4}m).");
                Assert.That(hipLErr, Is.LessThan(0.035f), $"{fid} HIP left palm drifted ({hipLErr:F4}m).");

                // Enter FULL ADS and verify BOTH sightline < 4mm AND hands track weapon cleanly into ADS!
                combat.SetAimDownSightsInput(true);
                float deadline = Time.realtimeSinceStartup + 1.5f;
                while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 < 0.99f)
                {
                    yield return null;
                }
                yield return null;

                Vector3 opticSight = camTarget.InverseTransformPoint(combat.GetActiveAdsSightWorldPosition());
                Assert.That(Mathf.Abs(opticSight.x), Is.LessThan(0.004f), $"{fid} ADS optic X drift: {opticSight.x:F5}m");
                Assert.That(Mathf.Abs(opticSight.y), Is.LessThan(0.004f), $"{fid} ADS optic Y drift: {opticSight.y:F5}m");

                float adsRErr = Vector3.Distance(combat.FpArmsController.RightPalmWorldPosition, gripR.position);
                float adsLErr = Vector3.Distance(combat.FpArmsController.LeftPalmWorldPosition, gripL.position);
                Assert.That(adsRErr, Is.LessThan(0.035f), $"{fid} ADS right palm failed to follow grip ({adsRErr:F4}m).");
                Assert.That(adsLErr, Is.LessThan(0.035f), $"{fid} ADS left palm failed to follow forend ({adsLErr:F4}m).");
                combat.SetAimDownSightsInput(false);
            }

            // 3) Verify RedDot uses transparent ZSE/ReflexGlass + ZSE/ReflexReticle (never opaque Mat_WindowDark)
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", allMods, 60, switchToFirearm: true);
            yield return null;
            GameObject redDotGo = combat.GetMountedAttachmentObject(WeaponAttachmentFlags.Optic);
            Assert.That(redDotGo, Is.Not.Null);
            bool foundGlassShader = false;
            bool foundReticleShader = false;
            Renderer[] redDotRenderers = redDotGo.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < redDotRenderers.Length; i++)
            {
                Material[] mats = redDotRenderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || mats[m].shader == null) continue;
                    string sName = mats[m].shader.name;
                    if (sName == "ZSE/ReflexGlass") foundGlassShader = true;
                    if (sName == "ZSE/ReflexReticle") foundReticleShader = true;
                    Assert.That(mats[m].name, Does.Not.Contain("WindowDark"), "RedDot lens must never use opaque Mat_WindowDark.");
                }
            }
            Assert.That(foundGlassShader, Is.True, "WP_Mod_RedDot must render glass with ZSE/ReflexGlass.");
            Assert.That(foundReticleShader, Is.True, "WP_Mod_RedDot must render reticle with ZSE/ReflexReticle.");

            // 4) IronSight ADS sightline precision < 0.004m without optic
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            float ironDeadline = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < ironDeadline && combat.AdsBlend01 < 0.99f)
            {
                yield return null;
            }
            Vector3 ironSight = camTarget.InverseTransformPoint(combat.GetActiveAdsSightWorldPosition());
            Assert.That(Mathf.Abs(ironSight.x), Is.LessThan(0.004f), $"IronSight ADS X drift too large: {ironSight.x:F5}m");
            Assert.That(Mathf.Abs(ironSight.y), Is.LessThan(0.004f), $"IronSight ADS Y drift too large: {ironSight.y:F5}m");
            combat.SetAimDownSightsInput(false);

            // 5) Wear/Dirt MaterialPropertyBlock check (zero sharedMaterial cloning)
            Renderer carbineRenderer = combat.ActiveFirearmViewModel.GetComponentInChildren<MeshRenderer>(includeInactive: true);
            Assert.That(carbineRenderer, Is.Not.Null);
            Material originalSharedMat = carbineRenderer.sharedMaterial;
            combat.SetActiveWeaponWearAndDirt(0.72f, 0.38f);
            Assert.That(ReferenceEquals(carbineRenderer.sharedMaterial, originalSharedMat), Is.True, "MPB wear must NEVER clone sharedMaterial.");
            var mpbCheck = new MaterialPropertyBlock();
            carbineRenderer.GetPropertyBlock(mpbCheck);
            Assert.That(mpbCheck.GetFloat("_WearAmount"), Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(mpbCheck.GetFloat("_DirtAmount"), Is.EqualTo(0.38f).Within(0.001f));
        }

        private static Transform FindDescendantByName(Transform root, string name)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
            return null;
        }

        private static void AssertAllLocalRenderersShadowOff(GameObject playerRig, string label)
        {
            Renderer[] renderers = playerRig.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    $"{label}: Local renderer '{r.name}' must have ShadowCastingMode.Off (BUG-012).");

                Material[] mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null || !mat.HasProperty("_BumpMap")) continue;
                    Texture bump = mat.GetTexture("_BumpMap");
                    if (bump != null)
                    {
                        Assert.That(bump.name, Does.Not.Contain("Plaster").IgnoreCase,
                            $"{label}: Weapon/rig material '{mat.name}' must not use plaster normal '{bump.name}'.");
                    }
                }
            }
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
