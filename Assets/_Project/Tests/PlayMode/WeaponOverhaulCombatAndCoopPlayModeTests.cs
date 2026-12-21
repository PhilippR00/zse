using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class WeaponOverhaulCombatAndCoopPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private readonly List<GameObject> _tempObjects = new List<GameObject>();

        private sealed class DummyDamageableTarget : MonoBehaviour, IDamageableTarget
        {
            public int Hp = 100;
            public int HitCount;
            public int TotalDamageReceived;

            public bool IsAlive => Hp > 0;
            public Vector3 WorldPosition => transform.position;
            public Vector3 HeadWorldPosition => transform.position + Vector3.up * CombatImpactRules.DefaultHeadCenterOffsetMeters;
            public float HeadHitRadiusMeters => CombatImpactRules.DefaultHeadRadiusMeters;

            public bool ApplyHostDamage(int damage, Vector3 hitPoint)
            {
                if (!IsAlive) return false;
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
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    Object.Destroy(_tempObjects[i]);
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

        private DummyDamageableTarget CreateDummyTarget(string name, Vector3 worldPos, int hp = 200)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.position = worldPos + Vector3.up;
            var wrapper = new GameObject(name + "_Root");
            wrapper.transform.position = worldPos;
            go.transform.SetParent(wrapper.transform, true);
            DummyDamageableTarget target = wrapper.AddComponent<DummyDamageableTarget>();
            target.Hp = hp;
            _tempObjects.Add(wrapper);
            return target;
        }

        private GameObject CreateSolidWall(string name, Vector3 centerPos, Vector3 size)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.position = centerPos;
            wall.transform.localScale = size;
            _tempObjects.Add(wall);
            return wall;
        }

        [UnityTest]
        public IEnumerator All12Weapons_LoadViewmodelsShadowOff_WithValidIconsAndAudio()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(audio, Is.Not.Null);

            WeaponCatalogConfig catalog = combat.WeaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponVisualCatalog visuals = WeaponVisualCatalog.Shared;
            Assert.That(catalog.Weapons.Count, Is.EqualTo(14));

            string[] meleeIds =
            {
                "melee_crowbar",
                "melee_combat_knife",
                "melee_fire_axe",
                "melee_police_baton",
                "melee_machete",
                "melee_pipe_wrench",
                "melee_baseball_bat",
                "melee_sledgehammer"
            };

            string[] firearmIds =
            {
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_sniper_308"
            };

            for (int i = 0; i < meleeIds.Length; i++)
            {
                string id = meleeIds[i];
                combat.EquipWeaponsAndAttachments(id, "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: false);
                yield return null;

                Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo(id));
                Assert.That(combat.ActiveMeleeViewModel, Is.Not.Null, $"Missing melee viewmodel for {id}");
                AssertShadowOff(combat.ActiveMeleeViewModel, id);

                Assert.That(visuals.TryGetWeaponOrFallback(id, out WeaponVisualEntry vEntry), Is.True, $"Missing visual entry for {id}");
                Assert.That(string.IsNullOrWhiteSpace(vEntry.IconResourcePath), Is.False, $"Missing icon path for {id}");
                AudioClip swingClip = audio.SelectMeleeClip(id, hitTarget: false, out float swingVol);
                AudioClip hitClip = audio.SelectMeleeClip(id, hitTarget: true, out float hitVol);
                Assert.That(swingClip, Is.Not.Null, $"Missing swing clip for {id}");
                Assert.That(hitClip, Is.Not.Null, $"Missing hit clip for {id}");
                Assert.That(swingVol, Is.GreaterThan(0f));
                Assert.That(hitVol, Is.GreaterThan(swingVol));
            }

            for (int i = 0; i < firearmIds.Length; i++)
            {
                string id = firearmIds[i];
                combat.EquipWeaponsAndAttachments("melee_crowbar", id, WeaponAttachmentFlags.None, 30, switchToFirearm: true);
                yield return null;

                Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo(id));
                Assert.That(combat.ActiveFirearmViewModel, Is.Not.Null, $"Missing firearm viewmodel for {id}");
                AssertShadowOff(combat.ActiveFirearmViewModel, id);

                Assert.That(visuals.TryGetWeaponOrFallback(id, out WeaponVisualEntry vEntry), Is.True, $"Missing visual entry for {id}");
                Assert.That(string.IsNullOrWhiteSpace(vEntry.IconResourcePath), Is.False, $"Missing icon path for {id}");
                AudioClip shotClip = audio.SelectFirearmClip(id, isSuppressed: false, out float vol);
                Assert.That(shotClip, Is.Not.Null, $"Missing shot clip for {id}");
                Assert.That(vol, Is.GreaterThan(0f));
            }

            // Fallback resolution safety check for unknown IDs
            Assert.That(visuals.TryGetWeaponOrFallback("melee_unknown_future", out WeaponVisualEntry meleeFb), Is.True);
            Assert.That(meleeFb.WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(visuals.TryGetWeaponOrFallback("gun_unknown_future", out WeaponVisualEntry gunFb), Is.True);
            Assert.That(gunFb.WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(visuals.GetFirstPersonResourcePath("melee_unknown_future"), Does.Contain("WP_Crowbar_Hero"));
            Assert.That(visuals.GetWorldResourcePath("gun_unknown_future"), Does.Contain("WP_Pistol9mm_World"));
        }

        [UnityTest]
        public IEnumerator MeleeArc_WallOcclusion_And2HCleave_WorkConsistently()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // Move player to a clean open test patch well away from existing scene geometry
            Vector3 arenaOrigin = new Vector3(140f, 120f, 140f);
            GameObject testFloor = CreateSolidWall("MeleeTestFloor", arenaOrigin - new Vector3(0f, 0.5f, 0f), new Vector3(24f, 1f, 24f));
            Assert.That(testFloor, Is.Not.Null);
            player.enabled = false;
            player.TeleportTo(arenaOrigin + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;
            Physics.SyncTransforms();

            Vector3 fwd = player.transform.forward;
            Vector3 right = player.transform.right;

            // 1) Behind player's back -> NOT detected and NOT hit
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_pistol_9mm", WeaponAttachmentFlags.None, 12, switchToFirearm: false);
            combat.TickLocomotionAndTimers(1.0, false, false);
            DummyDamageableTarget behindTarget = CreateDummyTarget("BehindTarget", arenaOrigin - (fwd * 1.4f));
            Physics.SyncTransforms();

            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.False, "Target behind back must not count as in melee range.");
            combat.RequestAttack(fwd);
            Assert.That(behindTarget.HitCount, Is.EqualTo(0), "Target behind back must not be hit.");
            Object.Destroy(behindTarget.gameObject);
            yield return null;

            // 2) Wall between player and front target -> NOT detected and NOT hit
            DummyDamageableTarget walledTarget = CreateDummyTarget("WalledTarget", arenaOrigin + (fwd * 1.8f));
            GameObject wall = CreateSolidWall("BlockingWall", arenaOrigin + (fwd * 0.9f) + (Vector3.up * 1.25f), new Vector3(4f, 3f, 0.3f));
            Physics.SyncTransforms();

            combat.TickLocomotionAndTimers(1.5, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.False, "Target behind solid wall must not count as in melee range.");
            combat.RequestAttack(fwd);
            Assert.That(walledTarget.HitCount, Is.EqualTo(0), "Target behind solid wall must not be hit.");
            Object.Destroy(wall);
            Object.Destroy(walledTarget.gameObject);
            yield return null;

            // 3) 2H cleave (melee_fire_axe) hits 2 targets in front arc; 1H (melee_combat_knife) hits only 1
            DummyDamageableTarget frontLeft = CreateDummyTarget("FrontLeft", arenaOrigin + (fwd * 1.5f) - (right * 0.45f));
            DummyDamageableTarget frontRight = CreateDummyTarget("FrontRight", arenaOrigin + (fwd * 1.7f) + (right * 0.45f));
            Physics.SyncTransforms();

            combat.TickLocomotionAndTimers(1.5, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.True);
            AttackAttemptResult axeRes = combat.RequestAttack(fwd);
            Assert.That(axeRes.Succeeded, Is.True);
            Assert.That(frontLeft.HitCount, Is.EqualTo(1), "2H fire axe should cleave first target.");
            Assert.That(frontRight.HitCount, Is.EqualTo(1), "2H fire axe should cleave second target.");

            // Switch to 1H knife (MeleeMaxTargets == 1) -> hits ONLY closest target (frontLeft)
            frontLeft.HitCount = 0;
            frontRight.HitCount = 0;
            combat.EquipWeaponsAndAttachments("melee_combat_knife", "gun_pistol_9mm", WeaponAttachmentFlags.None, 12, switchToFirearm: false);
            combat.TickLocomotionAndTimers(1.5, false, false);
            AttackAttemptResult knifeRes = combat.RequestAttack(fwd);
            Assert.That(knifeRes.Succeeded, Is.True);
            Assert.That(frontLeft.HitCount + frontRight.HitCount, Is.EqualTo(1), "1H knife must hit only 1 target.");
            Assert.That(frontLeft.HitCount, Is.EqualTo(1), "1H knife must prioritize the closer target.");
        }

        [UnityTest]
        public IEnumerator FireMode_CycleAudio_AndTriggerHandling_RespectSemiFullAutoBurst()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(audio, Is.Not.Null);

            var observedModes = new List<WeaponFireMode>();
            combat.FireModeChanged += mode => observedModes.Add(mode);

            // 1) Semi-only pistol rejects cycle without event or phantom click
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 24, switchToFirearm: true);
            combat.TickLocomotionAndTimers(1.0, false, false);
            string clipBefore = audio.LastPlayedClipName;
            Assert.That(combat.RequestCycleFireMode(), Is.False);
            Assert.That(observedModes.Count, Is.EqualTo(0));
            Assert.That(audio.LastPlayedClipName, Is.EqualTo(clipBefore));

            // 2) SMG cycles FullAuto -> Semi -> Burst -> FullAuto and plays selector click
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_smg_9mm", WeaponAttachmentFlags.None, 90, switchToFirearm: true);
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));

            Assert.That(combat.RequestCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_FireModeClick"));

            Assert.That(combat.RequestCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Burst));

            Assert.That(combat.RequestCycleFireMode(), Is.True);
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));
            Assert.That(observedModes, Is.EqualTo(new[] { WeaponFireMode.Semi, WeaponFireMode.Burst, WeaponFireMode.FullAuto }));

            // 3) FullAuto fires multiple shots while held
            int magBeforeAuto = combat.CombatState.AmmoInMagazine;
            combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: true, triggerHeld: true);
            for (int step = 0; step < 5; step++)
            {
                combat.TickLocomotionAndTimers(0.12, false, false);
                combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: false, triggerHeld: true);
            }
            Assert.That(magBeforeAuto - combat.CombatState.AmmoInMagazine, Is.GreaterThanOrEqualTo(3),
                "FullAuto must fire multiple rounds while trigger is held.");

            // 4) Semi fires exactly 1 round even while held
            Assert.That(combat.RequestCycleFireMode(), Is.True); // -> Semi
            combat.TickLocomotionAndTimers(1.0, false, false);
            int magBeforeSemi = combat.CombatState.AmmoInMagazine;
            combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: true, triggerHeld: true);
            for (int step = 0; step < 5; step++)
            {
                combat.TickLocomotionAndTimers(0.25, false, false);
                combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: false, triggerHeld: true);
            }
            Assert.That(magBeforeSemi - combat.CombatState.AmmoInMagazine, Is.EqualTo(1),
                "Semi must fire exactly 1 round when trigger stays held.");

            // 5) Burst fires exactly 3 rounds from 1 click
            Assert.That(combat.RequestCycleFireMode(), Is.True); // -> Burst
            combat.TickLocomotionAndTimers(1.0, false, false);
            int magBeforeBurst = combat.CombatState.AmmoInMagazine;
            combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: true, triggerHeld: false);
            for (int step = 0; step < 6; step++)
            {
                combat.TickLocomotionAndTimers(0.10, false, false);
                combat.HandleAttackInput(combat.transform.forward, triggerPressedThisFrame: false, triggerHeld: false);
            }
            Assert.That(magBeforeBurst - combat.CombatState.AmmoInMagazine, Is.EqualTo(3),
                "Burst must fire exactly 3 rounds from a single trigger press.");
        }

        [UnityTest]
        public IEnumerator CoopHostAuthority_EnforcesAttackCooldown_AndCyclesFireMode()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(coordinator.IsAuthority, Is.True);

            const ulong remoteClientId = 42UL;
            Vector3 remotePos = new Vector3(0f, 1f, -20f);
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteClientId,
                "Tester",
                "melee_crowbar",
                "gun_smg_9mm",
                "ammo_9mm",
                WeaponAttachmentFlags.None,
                totalAmmo: 60,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: remotePos);

            CoopRaidParticipantState p = coordinator.ParticipantSystem.GetParticipant(remoteClientId);
            Assert.That(p, Is.Not.Null);
            Assert.That(p.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));

            // 1) Cycle fire mode host-authoritatively
            coordinator.ApplyClientCycleFireModeOnHost(remoteClientId);
            Assert.That(p.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));

            // 2) First remote attack succeeds (consumes 1 round), immediate second attack inside cooldown is rejected
            int magStart = p.AmmoInMag;
            Vector3 origin = remotePos + Vector3.up * 1.4f;
            coordinator.ApplyClientAttackOnHost(remoteClientId, origin, Vector3.forward, weaponIndex: 1);
            Assert.That(p.AmmoInMag, Is.EqualTo(magStart - 1), "First remote shot should succeed.");

            coordinator.ApplyClientAttackOnHost(remoteClientId, origin, Vector3.forward, weaponIndex: 1);
            Assert.That(p.AmmoInMag, Is.EqualTo(magStart - 1), "Immediate second shot inside cooldown must be rejected without ammo loss.");

            // 3) Advance real raid elapsed clock past Semi cooldown -> next attack succeeds
            double startElapsed = coordinator.CurrentRaidElapsedSeconds;
            WeaponStatsSnapshot smgStats = coordinator.WeaponCatalog.BuildWeaponStatsSnapshot("gun_smg_9mm");
            float waitTarget = smgStats.CooldownSeconds + 0.12f;
            float timeout = Time.realtimeSinceStartup + 3.0f;
            while (coordinator.CurrentRaidElapsedSeconds - startElapsed < waitTarget && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(coordinator.CurrentRaidElapsedSeconds - startElapsed, Is.GreaterThanOrEqualTo(smgStats.CooldownSeconds));
            coordinator.ApplyClientAttackOnHost(remoteClientId, origin, Vector3.forward, weaponIndex: 1);
            Assert.That(p.AmmoInMag, Is.EqualTo(magStart - 2), "Shot after cooldown elapsed should succeed.");
        }

        private static void AssertShadowOff(GameObject root, string weaponId)
        {
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(rends.Length, Is.GreaterThan(0), $"Weapon '{weaponId}' has no renderers.");
            for (int i = 0; i < rends.Length; i++)
            {
                Assert.That(rends[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    $"FP renderer '{rends[i].name}' on '{weaponId}' must have ShadowCastingMode.Off.");
            }
        }
    }
}
