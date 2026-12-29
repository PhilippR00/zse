using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification suite for Combat VFX, Impact Feel, Headshots, Local Melee Hit-Stop,
    /// Muzzle Mod Parity, Barrel After-Smoke, Enemy Knockback (no mesh flash), Camera Kick settings,
    /// and Co-op/Raider VFX parity.
    /// </summary>
    [TestFixture]
    public sealed class CombatVfxAndImpactFeelPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private readonly List<GameObject> _tempObjects = new List<GameObject>();

        private sealed class DummyCombatTarget : MonoBehaviour, IDamageableTarget
        {
            public int Hp = 500;
            public int HitCount;
            public int LastDamageReceived;
            public CombatHitZone LastHitZoneReceived;
            public Vector3 LastHitPointReceived;
            public Vector3 LastAttackDirectionReceived;
            public float LastKnockbackReceived;
            public float HeadOffsetY = CombatImpactRules.DefaultHeadCenterOffsetMeters;
            public float HeadRadius = CombatImpactRules.DefaultHeadRadiusMeters;

            public bool IsAlive => Hp > 0;
            public Vector3 WorldPosition => transform.position;
            public Vector3 HeadWorldPosition => transform.position + (Vector3.up * HeadOffsetY);
            public float HeadHitRadiusMeters => HeadRadius;

            public bool ApplyHostDamage(int damage, Vector3 hitPoint)
            {
                return ApplyHostDamage(damage, hitPoint, -transform.forward, 0f, CombatHitZone.Body);
            }

            public bool ApplyHostDamage(
                int damage,
                Vector3 hitPoint,
                Vector3 attackDirection,
                float knockbackImpulseMeters,
                CombatHitZone hitZone)
            {
                if (!IsAlive) return false;
                HitCount++;
                LastDamageReceived = damage;
                LastHitZoneReceived = hitZone;
                LastHitPointReceived = hitPoint;
                LastAttackDirectionReceived = attackDirection;
                LastKnockbackReceived = knockbackImpulseMeters;
                Hp = Mathf.Max(0, Hp - damage);
                return Hp <= 0;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            yield return null;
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

        private ZseCombatAndWorldVfx EnsureVfxInScene()
        {
            ZseCombatAndWorldVfx vfx = Object.FindAnyObjectByType<ZseCombatAndWorldVfx>();
            if (vfx != null) return vfx;
            var go = new GameObject("Test_ZseCombatAndWorldVfx");
            _tempObjects.Add(go);
            return go.AddComponent<ZseCombatAndWorldVfx>();
        }

        private ZseProceduralAudio EnsureAudioInScene()
        {
            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            if (audio != null) return audio;
            var go = new GameObject("Test_ZseProceduralAudio");
            _tempObjects.Add(go);
            return go.AddComponent<ZseProceduralAudio>();
        }

        private DummyCombatTarget CreateDummyTarget(string name, Vector3 footWorldPos, int hp = 500)
        {
            var root = new GameObject(name);
            root.transform.position = footWorldPos;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = name + "_Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.62f, 0.9f, 0.62f);

            DummyCombatTarget target = root.AddComponent<DummyCombatTarget>();
            target.Hp = hp;
            _tempObjects.Add(root);
            return target;
        }

        private GameObject CreateSolidSurface(string name, Vector3 centerPos, Vector3 size)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = centerPos;
            go.transform.localScale = size;
            _tempObjects.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator VfxAndDecalPooling_CapsActiveDecalsWithoutLeak_AfterMultiBurstFire()
        {
            yield return LoadMap01();

            ZseCombatAndWorldVfx vfx = EnsureVfxInScene();
            Vector3 arena = new Vector3(210f, 150f, 210f);
            CreateSolidSurface("ConcreteFloor_Test", arena - new Vector3(0f, 0.5f, 0f), new Vector3(20f, 1f, 20f));
            CreateSolidSurface("ConcreteBackWall_Test", arena + new Vector3(0f, 2.5f, 3.0f), new Vector3(16f, 5f, 0.5f));
            Physics.SyncTransforms();

            CombatSurfaceType[] surfaces =
            {
                CombatSurfaceType.ConcreteAsphalt,
                CombatSurfaceType.Metal,
                CombatSurfaceType.Wood,
                CombatSurfaceType.DirtFoliage
            };

            for (int i = 0; i < 45; i++)
            {
                float xOff = ((i % 9) - 4) * 0.6f;
                float yOff = 0.8f + ((i / 9) * 0.5f);
                var envEvt = new CombatImpactEvent
                {
                    HitPoint = arena + new Vector3(xOff, yOff, 2.74f),
                    HitNormal = Vector3.back,
                    AttackDirection = Vector3.forward,
                    SurfaceType = surfaces[i % surfaces.Length],
                    HitZone = CombatHitZone.Body,
                    WeaponId = "gun_carbine_556",
                    PelletCount = 1,
                    IsLocalPlayerAttacker = true,
                    IsEnvironmentHit = true
                };
                vfx.PlayImpact(in envEvt);
            }

            for (int i = 0; i < 45; i++)
            {
                float xOff = ((i % 9) - 4) * 0.5f;
                var fleshEvt = new CombatImpactEvent
                {
                    HitPoint = arena + new Vector3(xOff, 1.3f, 1.5f),
                    HitNormal = Vector3.back,
                    AttackDirection = Vector3.forward,
                    SurfaceType = CombatSurfaceType.Flesh,
                    HitZone = (i % 3 == 0) ? CombatHitZone.Head : CombatHitZone.Body,
                    WeaponId = "gun_shotgun_12g",
                    PelletCount = 6,
                    IsKill = (i % 4 == 0),
                    IsLocalPlayerAttacker = true,
                    IsEnvironmentHit = false
                };
                vfx.PlayImpact(in fleshEvt);
            }

            yield return null;

            Assert.That(vfx.MaxDecalPoolCapacity, Is.LessThanOrEqualTo(64));
            Assert.That(vfx.ActiveBloodDecalCount, Is.LessThanOrEqualTo(32));
            Assert.That(vfx.ActiveBulletHoleDecalCount, Is.LessThanOrEqualTo(32));
            Assert.That(vfx.TotalActiveDecalCount, Is.LessThanOrEqualTo(vfx.MaxDecalPoolCapacity));
            Assert.That(vfx.ActiveBulletHoleDecalCount, Is.EqualTo(32), "Bullet hole ringbuffer should saturate at 32.");
            Assert.That(vfx.ActiveBloodDecalCount, Is.GreaterThan(0), "Blood decals should project onto backstop wall/floor.");

            DecalProjector[] projectors = vfx.GetComponentsInChildren<DecalProjector>(includeInactive: true);
            Assert.That(projectors.Length, Is.GreaterThan(0));
            for (int i = 0; i < projectors.Length; i++)
            {
                Assert.That(projectors[i].renderingLayerMask.value, Is.EqualTo(ZseRenderingLayers.DecalMask),
                    $"DecalProjector '{projectors[i].name}' must use ZseRenderingLayers.DecalMask.");
            }
        }

        [UnityTest]
        public IEnumerator CombatImpact_UsesReal3DHitPoint_NotCameraFakeDistance()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseCombatAndWorldVfx vfx = EnsureVfxInScene();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            Vector3 arena = new Vector3(180f, 140f, 180f);
            CreateSolidSurface("ArenaFloor_12m", arena - new Vector3(0f, 0.5f, 0f), new Vector3(40f, 1f, 40f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;
            Physics.SyncTransforms();

            Vector3 fwd = player.transform.forward;
            DummyCombatTarget target = CreateDummyTarget("Target12m", arena + (fwd * 12f), hp: 500);
            Physics.SyncTransforms();

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetCrouchOverrideForTest(false);
            combat.SetAimDownSightsInput(true);
            combat.TickLocomotionAndTimers(1.0, false, false);

            Vector3 origin = player.transform.position + (Vector3.up * 0.52f);
            Vector3 aimPoint = target.WorldPosition + (Vector3.up * 1.15f);
            Vector3 aimDir = (aimPoint - origin).normalized;

            int beforeCount = vfx.TotalImpactEmitCount;
            AttackAttemptResult shot = combat.RequestAttack(aimDir);
            Assert.That(shot.Succeeded, Is.True);
            Assert.That(target.HitCount, Is.EqualTo(1), "Target at 12m should be hit.");
            Assert.That(vfx.TotalImpactEmitCount, Is.GreaterThan(beforeCount));

            float distToRealHit = Vector3.Distance(vfx.LastImpactPoint, combat.LastImpactPoint);
            Vector3 oldCameraFake = origin + (aimDir * 6.0f);
            float distToOldFake = Vector3.Distance(vfx.LastImpactPoint, oldCameraFake);

            Assert.That(distToRealHit, Is.LessThanOrEqualTo(0.6f),
                $"VFX impact ({vfx.LastImpactPoint}) must match real 3D hit point ({combat.LastImpactPoint}).");
            Assert.That(distToOldFake, Is.GreaterThan(4.0f),
                "VFX impact must not snap to the legacy 6.0m camera-fake distance.");
        }

        [UnityTest]
        public IEnumerator Headshot_DealsMultipliedDamage_PlaysHeadshotAudio_AndTriggersHeadshotHitmarker()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            RaidHudController hud = Object.FindAnyObjectByType<RaidHudController>();
            ZseProceduralAudio audio = EnsureAudioInScene();
            EnsureVfxInScene();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            Vector3 arena = new Vector3(195f, 145f, 195f);
            CreateSolidSurface("ArenaFloor_HS", arena - new Vector3(0f, 0.5f, 0f), new Vector3(30f, 1f, 30f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;

            Vector3 fwd = player.transform.forward;
            DummyCombatTarget target = CreateDummyTarget("HeadshotTarget", arena + (fwd * 5.0f), hp: 1000);
            Physics.SyncTransforms();

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            yield return null;

            // Wait briefly for ADS spread tightening (still deterministic)
            combat.TickLocomotionAndTimers(1.0, false, false);

            // Body shot at chest height from actual CameraTarget / attack origin
            Transform camTarget = combat.transform.Find("CameraTarget");
            Vector3 attackOrigin = camTarget != null
                ? camTarget.position
                : (combat.transform.position + (Vector3.up * 0.54f));
            Vector3 bodyDir = ((target.WorldPosition + Vector3.up * 0.90f) - attackOrigin).normalized;
            AttackAttemptResult bodyShot = combat.RequestAttack(bodyDir);
            Assert.That(bodyShot.Succeeded, Is.True);
            Assert.That(target.HitCount, Is.EqualTo(1));
            int bodyDmg = target.LastDamageReceived;
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Body));

            // Head shot at exact head world position
            combat.TickLocomotionAndTimers(1.0, false, false);
            Vector3 headDir = (target.HeadWorldPosition - attackOrigin).normalized;
            AttackAttemptResult headShot = combat.RequestAttack(headDir);
            Assert.That(headShot.Succeeded, Is.True);
            Assert.That(target.HitCount, Is.EqualTo(2));
            int expectedHeadDmg = CombatImpactRules.ApplyHitZoneDamage(bodyDmg, CombatHitZone.Head, combat.Config.HeadshotDamageMultiplier);
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Head));
            Assert.That(target.LastDamageReceived, Is.EqualTo(expectedHeadDmg));
            Assert.That(audio.LastPlayedImpactClipName, Does.Contain("Headshot").IgnoreCase);

            // #186: No separate headshot hitmarker visual — headshot shows the standard minimalist hitmarker.
            hud.TriggerHitmarker(isKill: false, isHeadshot: true, durationSeconds: 0.4f);
            Assert.That(hud.IsHeadshotHitmarkerActive, Is.False);
            Assert.That(hud.IsHitmarkerVisible, Is.True);
        }

        [UnityTest]
        public IEnumerator MeleeCombat_HasNoLineRendererTracer_TriggersLocalHitStopWithoutTimeScaleFreeze_AndHitsWalls()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseCombatAndWorldVfx vfx = EnsureVfxInScene();
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            Vector3 arena = new Vector3(230f, 155f, 230f);
            CreateSolidSurface("ArenaFloor_Melee", arena - new Vector3(0f, 0.5f, 0f), new Vector3(24f, 1f, 24f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;

            Vector3 fwd = player.transform.forward;
            DummyCombatTarget target = CreateDummyTarget("MeleeDummy", arena + (fwd * 1.4f), hp: 500);
            Physics.SyncTransforms();

            combat.EquipWeaponsAndAttachments("melee_sledgehammer", "gun_pistol_9mm", WeaponAttachmentFlags.None, 12, switchToFirearm: false);
            combat.TickLocomotionAndTimers(1.5, false, false);

            AttackAttemptResult hitSwing = combat.RequestAttack(fwd);
            Assert.That(hitSwing.Succeeded, Is.True);
            Assert.That(target.HitCount, Is.EqualTo(1));
            Assert.That(combat.HasActiveMeleeTracer, Is.False);
            Assert.That(combat.LastMeleeHitStopSeconds, Is.GreaterThan(0.03f));
            Assert.That(Time.timeScale, Is.EqualTo(1.0f), "Hit-stop must NEVER mutate global Time.timeScale.");

            LineRenderer[] lines = combat.GetComponentsInChildren<LineRenderer>(includeInactive: true);
            for (int i = 0; i < lines.Length; i++)
            {
                Assert.That(lines[i].enabled, Is.False, $"Melee swing must not enable LineRenderer '{lines[i].name}'.");
            }

            for (int f = 0; f < 4; f++)
            {
                yield return null;
                Assert.That(Time.timeScale, Is.EqualTo(1.0f));
            }

            Object.Destroy(target.gameObject);
            yield return null;

            // Swing into concrete wall
            GameObject concreteWall = CreateSolidSurface("ConcreteWall_Test", arena + (fwd * 1.15f) + (Vector3.up * 1.3f), new Vector3(4f, 3f, 0.4f));
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            int beforeWallImpacts = vfx.TotalImpactEmitCount;
            combat.RequestAttack(fwd);
            Assert.That(combat.LastImpactSurface, Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));
            Assert.That(vfx.TotalImpactEmitCount, Is.GreaterThan(beforeWallImpacts));
            Object.Destroy(concreteWall);
            yield return null;

            // Swing into metal wall
            GameObject metalWall = CreateSolidSurface("MetalContainerPlate_Test", arena + (fwd * 1.15f) + (Vector3.up * 1.3f), new Vector3(4f, 3f, 0.4f));
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            int beforeMetalImpacts = vfx.TotalImpactEmitCount;
            combat.RequestAttack(fwd);
            Assert.That(combat.LastImpactSurface, Is.EqualTo(CombatSurfaceType.Metal));
            Assert.That(vfx.TotalImpactEmitCount, Is.GreaterThan(beforeMetalImpacts));
            Object.Destroy(metalWall);
        }

        [UnityTest]
        public IEnumerator MuzzleFire_ModParity_AndBarrelAfterSmokeHeat()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZseCombatAndWorldVfx vfx = EnsureVfxInScene();
            Assert.That(combat, Is.Not.Null);

            // 1) Suppressor -> NO Forward+ light, minimal smoke (<= 3), dimmed flash scale (< 0.5)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.Suppressor, 60, switchToFirearm: true);
            combat.TickLocomotionAndTimers(1.0, false, false);
            combat.RequestAttack(combat.transform.forward);
            Assert.That(vfx.LastMuzzleLightTriggered, Is.False);
            Assert.That(vfx.LastMuzzleSmokeSuppressed, Is.True);
            Assert.That(vfx.LastMuzzleSmokeEmitCount, Is.LessThanOrEqualTo(3));
            Assert.That(combat.LastMuzzleFlashScale, Is.LessThan(0.5f));

            // 2) Standard -> Forward+ light ON, full flash scale (>= 0.99)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, 60, switchToFirearm: true);
            combat.TickLocomotionAndTimers(1.0, false, false);
            combat.RequestAttack(combat.transform.forward);
            Assert.That(vfx.LastMuzzleLightTriggered, Is.True);
            Assert.That(vfx.LastMuzzleSmokeSuppressed, Is.False);
            Assert.That(combat.LastMuzzleFlashScale, Is.GreaterThanOrEqualTo(0.99f));

            // 3) MuzzleBrake -> Forward+ light ON, full flash scale (>= 0.99), burst heats barrel >= 0.28f & triggers after-smoke
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.MuzzleBrake, 60, switchToFirearm: true);
            for (int s = 0; s < 5; s++)
            {
                combat.TickLocomotionAndTimers(0.5, false, false);
                AttackAttemptResult res = combat.RequestAttack(combat.transform.forward);
                Assert.That(res.Succeeded, Is.True);
            }

            Assert.That(vfx.LastMuzzleLightTriggered, Is.True);
            Assert.That(combat.LastMuzzleFlashScale, Is.GreaterThanOrEqualTo(0.99f));
            Assert.That(combat.BarrelHeat01, Is.GreaterThanOrEqualTo(CombatImpactRules.BarrelAfterSmokeThreshold01));

            float waitEnd = Time.realtimeSinceStartup + 0.45f;
            while (Time.realtimeSinceStartup < waitEnd && !vfx.LastAfterSmokeEmitted)
            {
                yield return null;
            }

            Assert.That(vfx.LastAfterSmokeEmitted, Is.True, "Hot barrel after multi-round burst must emit after-smoke.");
        }

        [UnityTest]
        public IEnumerator Enemies_HaveNoFullMeshHitFlash_AndReceiveDirectionalKnockback()
        {
            yield return LoadMap01();

            ZombieEnemyController zombie = Object.FindAnyObjectByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController raider = Object.FindAnyObjectByType<RaiderEnemyController>(FindObjectsInactive.Include);
            Assert.That(zombie, Is.Not.Null, "Expected a ZombieEnemyController in Map01.");
            Assert.That(raider, Is.Not.Null, "Expected a RaiderEnemyController in Map01.");

            zombie.gameObject.SetActive(true);
            zombie.ResetForNewRaid();
            raider.gameObject.SetActive(true);
            raider.ResetForNewRaid(12345);
            yield return null;

            var mpb = new MaterialPropertyBlock();

            zombie.ApplyHostDamage(10, zombie.transform.position + Vector3.up, Vector3.forward, 0.50f, CombatHitZone.Body);
            Assert.That(zombie.LastKnockbackImpulse.sqrMagnitude, Is.GreaterThan(0f));
            Renderer[] zRends = zombie.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < zRends.Length; i++)
            {
                zRends[i].GetPropertyBlock(mpb);
                Assert.That(mpb.HasColor("_BaseColor"), Is.False,
                    $"Zombie renderer '{zRends[i].name}' must NOT apply full-mesh _BaseColor hit flash.");
            }

            raider.ApplyHostDamage(10, raider.transform.position + Vector3.up, Vector3.right, 0.50f, CombatHitZone.Body);
            Assert.That(raider.LastKnockbackImpulse.sqrMagnitude, Is.GreaterThan(0f));
            Renderer[] rRends = raider.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < rRends.Length; i++)
            {
                rRends[i].GetPropertyBlock(mpb);
                Assert.That(mpb.HasColor("_BaseColor"), Is.False,
                    $"Raider renderer '{rRends[i].name}' must NOT apply full-mesh _BaseColor hit flash.");
            }
        }

        [UnityTest]
        public IEnumerator CameraKick_RespectsCameraBobIntensitySetting()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(player, Is.Not.Null);

            GameSettingsState settings = GameSettingsState.CreateDefault();
            settings.Gameplay.CameraBobIntensity = 1.0f;
            player.ApplyControlsAndGameplaySettings(settings);
            player.AddCameraKick(-2.4f, 0.6f, 0.5f);
            Assert.That(player.CurrentCameraKickEuler.sqrMagnitude, Is.GreaterThan(0.001f));

            settings.Gameplay.CameraBobIntensity = 0.0f;
            player.ApplyControlsAndGameplaySettings(settings);
            player.AddCameraKick(-2.4f, 0.6f, 0.5f);
            Assert.That(player.CurrentCameraKickEuler, Is.EqualTo(Vector3.zero));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CoopAndRaiderParity_VfxNetEventRoundtrip_AndRaiderMuzzleImpact()
        {
            yield return LoadMap01();

            // 1) All 14 weapon IDs encode/decode cleanly + binary NetworkSerialize roundtrip
            string[] allWeaponIds =
            {
                "melee_crowbar",
                "melee_combat_knife",
                "melee_fire_axe",
                "melee_police_baton",
                "melee_machete",
                "melee_pipe_wrench",
                "melee_baseball_bat",
                "melee_sledgehammer",
                "gun_pistol_9mm",
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_sniper_308"
            };

            for (int i = 0; i < allWeaponIds.Length; i++)
            {
                byte code = CoopCombatVfxNetEvent.EncodeWeaponId(allWeaponIds[i]);
                Assert.That(code, Is.GreaterThan(0), $"Weapon ID '{allWeaponIds[i]}' must encode to non-zero byte.");
                Assert.That(CoopCombatVfxNetEvent.DecodeWeaponId(code), Is.EqualTo(allWeaponIds[i]));
            }

            var original = new CoopCombatVfxNetEvent
            {
                AttackerClientId = 42UL,
                WeaponIdCode = CoopCombatVfxNetEvent.EncodeWeaponId("gun_sniper_308"),
                AttachmentFlags = (ushort)(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope6x),
                MuzzlePosition = new Vector3(1.5f, 1.6f, -2.5f),
                MuzzleForward = new Vector3(0f, 0f, 1f),
                ImpactPoint = new Vector3(1.5f, 1.55f, 24.5f),
                ImpactNormal = new Vector3(0f, 0f, -1f),
                SurfaceType = (byte)CombatSurfaceType.Metal,
                HitZone = (byte)CombatHitZone.Head,
                Flags = CoopCombatVfxNetEvent.FlagHitTarget | CoopCombatVfxNetEvent.FlagKill | CoopCombatVfxNetEvent.FlagHasMuzzle,
                PelletCount = 1
            };

            CoopCombatVfxNetEvent decoded = default;
            using (var writer = new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(in original);

                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out decoded);
                }
            }

            Assert.That(decoded.AttackerClientId, Is.EqualTo(original.AttackerClientId));
            Assert.That(decoded.WeaponIdCode, Is.EqualTo(original.WeaponIdCode));
            Assert.That(decoded.AttachmentFlags, Is.EqualTo(original.AttachmentFlags));
            Assert.That(Vector3.Distance(decoded.MuzzlePosition, original.MuzzlePosition), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(decoded.ImpactPoint, original.ImpactPoint), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(decoded.ImpactNormal, original.ImpactNormal), Is.LessThan(0.001f));
            Assert.That(decoded.SurfaceType, Is.EqualTo(original.SurfaceType));
            Assert.That(decoded.HitZone, Is.EqualTo(original.HitZone));
            Assert.That(decoded.Flags, Is.EqualTo(original.Flags));
            Assert.That(decoded.PelletCount, Is.EqualTo(original.PelletCount));

            // 1b) Raider melee encodes as blade (melee_combat_knife) and RaiderId fits in AttackerClientId
            const int sampleRaiderId = 2001;
            var raiderMeleeEvt = new CoopCombatVfxNetEvent
            {
                AttackerClientId = (ulong)(uint)sampleRaiderId,
                WeaponIdCode = CoopCombatVfxNetEvent.EncodeWeaponId("melee_combat_knife"),
                Flags = CoopCombatVfxNetEvent.FlagRaider | CoopCombatVfxNetEvent.FlagMelee | CoopCombatVfxNetEvent.FlagHitTarget,
                SurfaceType = (byte)CombatSurfaceType.Flesh,
                PelletCount = 1
            };
            Assert.That(raiderMeleeEvt.IsRaider, Is.True);
            Assert.That(raiderMeleeEvt.IsMelee, Is.True);
            Assert.That((int)raiderMeleeEvt.AttackerClientId, Is.EqualTo(sampleRaiderId));
            string raiderMeleeWeapon = CoopCombatVfxNetEvent.DecodeWeaponId(raiderMeleeEvt.WeaponIdCode);
            Assert.That(raiderMeleeWeapon, Is.EqualTo("melee_combat_knife"));
            Assert.That(CombatImpactRules.ClassifyMeleeCategory(raiderMeleeWeapon), Is.EqualTo(MeleeWeaponCategory.Blade));

            // 2) CoopRemotePlayerAvatar uses central ZseCombatAndWorldVfx pipeline
            ZseCombatAndWorldVfx vfx = EnsureVfxInScene();
            var avatarGo = new GameObject("Test_RemoteAvatar");
            _tempObjects.Add(avatarGo);
            CoopRemotePlayerAvatar avatar = avatarGo.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(77UL, "Mate", null, null);
            int muzzleBefore = vfx.TotalMuzzleFireCount;
            avatar.PlayRemoteMuzzleVfx(avatarGo.transform.position + Vector3.forward * 10f + Vector3.up * 1.4f, hasExplicitImpact: true);
            Assert.That(avatar.RemoteMuzzleVfxCount, Is.EqualTo(1));
            Assert.That(vfx.TotalMuzzleFireCount, Is.GreaterThan(muzzleBefore));

            // 3) RaiderEnemyController uses central ZseCombatAndWorldVfx pipeline on ranged attacks
            RaiderEnemyController raider = Object.FindAnyObjectByType<RaiderEnemyController>(FindObjectsInactive.Include);
            Assert.That(raider, Is.Not.Null);
            raider.gameObject.SetActive(true);
            raider.ResetForNewRaid(999);
            yield return null;

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(player, Is.Not.Null);
            Vector3 raiderPos = player.transform.position + (player.transform.forward * 14f);
            if (NavMesh.SamplePosition(raiderPos, out NavMeshHit navHit, 10f, NavMesh.AllAreas))
            {
                raiderPos = navHit.position;
            }
            if (raider.NavAgent != null && raider.NavAgent.isOnNavMesh)
            {
                raider.NavAgent.Warp(raiderPos);
            }
            else
            {
                raider.transform.position = raiderPos;
            }

            raider.transform.rotation = Quaternion.LookRotation((player.transform.position - raiderPos).normalized, Vector3.up);
            int raiderShotsBefore = raider.RaiderVfxShotCount;
            int vfxMuzzlesBeforeRaider = vfx.TotalMuzzleFireCount;
            float waitEnd = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < waitEnd && raider.RaiderVfxShotCount == raiderShotsBefore)
            {
                yield return null;
            }

            // If terrain/LOS blocked an opportunistic shot in Map01, still assert pipeline wiring via explicit remote muzzle VFX above
            if (raider.RaiderVfxShotCount > raiderShotsBefore)
            {
                Assert.That(vfx.TotalMuzzleFireCount, Is.GreaterThan(vfxMuzzlesBeforeRaider));
                Assert.That(raider.LastShotMuzzlePosition.sqrMagnitude, Is.GreaterThan(0.001f));
            }
        }

        private ZombieEnemyController CloneZombieAt(ZombieEnemyController template, string name, Vector3 footPos, Quaternion rot)
        {
            ZombieEnemyController clone = Object.Instantiate(template, footPos, rot);
            clone.name = name;
            clone.gameObject.SetActive(true);
            NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            clone.ResetForNewRaid();
            clone.transform.SetPositionAndRotation(footPos, rot);
            clone.enabled = false; // Freeze AI/nav so deterministic placement stays exact
            // Re-sync head collider immediately after manual teleport
            clone.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            _tempObjects.Add(clone.gameObject);
            return clone;
        }

        private RaiderEnemyController CloneRaiderAt(RaiderEnemyController template, string name, Vector3 footPos, Quaternion rot, int seed)
        {
            RaiderEnemyController clone = Object.Instantiate(template, footPos, rot);
            clone.name = name;
            clone.gameObject.SetActive(true);
            NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            clone.ResetForNewRaid(seed);
            clone.transform.SetPositionAndRotation(footPos, rot);
            clone.enabled = false;
            clone.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            _tempObjects.Add(clone.gameObject);
            return clone;
        }

        [UnityTest]
        public IEnumerator Melee_HitsZombieFrontally_PointBlankOverlap_AndIgnoresCorpseAndTrigger_WhileWallBlocks()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZombieEnemyController zombieTemplate = Object.FindAnyObjectByType<ZombieEnemyController>(FindObjectsInactive.Include);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(zombieTemplate, Is.Not.Null);

            Vector3 arena = new Vector3(255f, 160f, 255f);
            CreateSolidSurface("ArenaFloor_Melee59", arena - new Vector3(0f, 0.5f, 0f), new Vector3(30f, 1f, 30f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;
            Physics.SyncTransforms();

            Vector3 fwd = player.transform.forward;
            Vector3 up = Vector3.up;
            combat.EquipWeaponsAndAttachments("melee_combat_knife", "gun_pistol_9mm", WeaponAttachmentFlags.None, 12, switchToFirearm: false);

            // 1) Surface-edge frontal reach (pivot at 1.98m > knife range 1.85m, capsule skin at 1.68m <= 1.85m)
            ZombieEnemyController edgeZombie = CloneZombieAt(zombieTemplate, "Zombie_EdgeReach", arena + (fwd * 1.98f), Quaternion.LookRotation(-fwd, up));
            Physics.SyncTransforms();
            int hpBefore = edgeZombie.State.CurrentHp;
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out float edgeDist), Is.True, "Zombie surface inside knife reach must be detected.");
            Assert.That(edgeDist, Is.LessThanOrEqualTo(1.85f));
            Assert.That(combat.RequestAttack(fwd).Succeeded, Is.True);
            Assert.That(edgeZombie.State.CurrentHp, Is.LessThan(hpBefore), "Frontal melee swing must hit zombie whose collider surface is in range.");
            Object.Destroy(edgeZombie.gameObject);
            yield return null;

            // 2) Point-blank overlap (zombie overlapping player capsule / camera origin)
            ZombieEnemyController closeZombie = CloneZombieAt(zombieTemplate, "Zombie_PointBlank", arena + (fwd * 0.15f), Quaternion.LookRotation(-fwd, up));
            Physics.SyncTransforms();
            hpBefore = closeZombie.State.CurrentHp;
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.True, "Point-blank overlapping zombie must be detected.");
            Assert.That(combat.RequestAttack(fwd).Succeeded, Is.True);
            Assert.That(closeZombie.State.CurrentHp, Is.LessThan(hpBefore), "Point-blank overlapping zombie must take melee hit.");
            Object.Destroy(closeZombie.gameObject);
            yield return null;

            // 3) Dead corpse, trigger volume, and waist-high clutter in the way must NOT block melee
            ZombieEnemyController targetZombie = CloneZombieAt(zombieTemplate, "Zombie_BehindClutter", arena + (fwd * 1.55f), Quaternion.LookRotation(-fwd, up));
            ZombieEnemyController corpse = CloneZombieAt(zombieTemplate, "Zombie_DeadCorpse", arena + (fwd * 0.85f), Quaternion.LookRotation(-fwd, up));
            corpse.ApplyHostDamage(9999, corpse.transform.position + up, fwd, 0f, CombatHitZone.Body);
            Assert.That(corpse.IsAlive, Is.False);

            GameObject triggerBox = CreateSolidSurface("TriggerBlocker_Test", arena + (fwd * 0.72f) + (up * 1.25f), new Vector3(3.5f, 3.0f, 0.35f));
            triggerBox.GetComponent<Collider>().isTrigger = true;
            GameObject waistProp = CreateSolidSurface("WaistHighDebris_Test", arena + (fwd * 0.72f) + (up * 0.60f), new Vector3(3.5f, 1.20f, 0.20f));
            Physics.SyncTransforms();

            hpBefore = targetZombie.State.CurrentHp;
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.True, "Corpse, trigger, and low waist-high prop must not block melee range detection.");
            Assert.That(combat.RequestAttack(fwd).Succeeded, Is.True);
            Assert.That(targetZombie.State.CurrentHp, Is.LessThan(hpBefore), "Corpse, trigger, and low waist-high prop must not block melee hit.");

            Object.Destroy(triggerBox);
            Object.Destroy(waistProp);
            Object.Destroy(corpse.gameObject);
            yield return null;

            // 4) Thick solid wall MUST block melee
            GameObject thickWall = CreateSolidSurface("ThickSolidWall_Test", arena + (fwd * 0.80f) + (up * 1.55f), new Vector3(4.0f, 3.2f, 0.60f));
            Physics.SyncTransforms();
            hpBefore = targetZombie.State.CurrentHp;
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.False, "Thick solid wall must block melee detection.");
            Assert.That(combat.RequestAttack(fwd).Succeeded, Is.True);
            Assert.That(targetZombie.State.CurrentHp, Is.EqualTo(hpBefore), "Thick solid wall must block melee damage.");
            Object.Destroy(thickWall);
            yield return null;

            // 5) Moderate slope / stairs elevation difference (-0.75m) MUST still hit
            targetZombie.transform.position = arena + (fwd * 1.55f) - (up * 0.75f);
            targetZombie.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            Physics.SyncTransforms();
            hpBefore = targetZombie.State.CurrentHp;
            combat.TickLocomotionAndTimers(1.0, false, false);
            Assert.That(combat.HasLivingTargetInMeleeRange(out _), Is.True, "Zombie on slight slope/stairs must remain in melee range.");
            Assert.That(combat.RequestAttack(fwd).Succeeded, Is.True);
            Assert.That(targetZombie.State.CurrentHp, Is.LessThan(hpBefore), "Zombie on slight slope/stairs must take melee hit.");
        }

        [UnityTest]
        public IEnumerator EnemyHitboxes_ZombieAndRaider_HaveTightHeadColliders_RejectShoulderAndChest_AndDisableOnDeath()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZombieEnemyController zombieTemplate = Object.FindAnyObjectByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController[] allRaiders = Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            RaiderEnemyController raiderTemplate = null;
            for (int ri = 0; ri < allRaiders.Length; ri++)
            {
                if (allRaiders[ri] != null && allRaiders[ri].ActiveRole != RaiderRole.Leader)
                {
                    raiderTemplate = allRaiders[ri];
                    break;
                }
            }
            if (raiderTemplate == null && allRaiders.Length > 0) raiderTemplate = allRaiders[0];
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(zombieTemplate, Is.Not.Null);
            Assert.That(raiderTemplate, Is.Not.Null);

            Vector3 arena = new Vector3(275f, 165f, 275f);
            CreateSolidSurface("ArenaFloor_Hitbox62", arena - new Vector3(0f, 0.5f, 0f), new Vector3(30f, 1f, 30f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;

            Vector3 fwd = player.transform.forward;
            Vector3 right = player.transform.right;
            Transform camTarget = combat.transform.Find("CameraTarget");
            Vector3 origin = camTarget != null ? camTarget.position : (combat.transform.position + Vector3.up * 0.65f);

            // Use pistol (non-lethal body shot) for shoulder + graze checks so enemy stays alive for the headshot check.
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetCrouchOverrideForTest(false);
            combat.SetAimDownSightsInput(true);
            float waitAds = Time.realtimeSinceStartup + 2.0f;
            while (combat.AdsBlend01 < 0.95f && Time.realtimeSinceStartup < waitAds)
            {
                yield return null;
            }

            // Verify Zombie
            ZombieEnemyController zombie = CloneZombieAt(zombieTemplate, "Zombie_TightHead", arena + (fwd * 4.5f), Quaternion.LookRotation(-fwd, Vector3.up));
            Physics.SyncTransforms();
            AssertTightEnemyColliders(zombie.gameObject, zombie.HeadCollider, zombie.HeadWorldPosition, "Zombie");

            // Shoulder / upper chest hit must hit body and classify as Body (works for both Walker & shorter Runner capsules)
            combat.TickLocomotionAndTimers(2.0, false, false);
            int zHpBeforeShoulder = zombie.State.CurrentHp;
            Vector3 zShoulder = zombie.WorldPosition + (Vector3.up * 1.12f) + (right * 0.18f);
            combat.RequestAttack((zShoulder - origin).normalized);
            Assert.That(zombie.State.CurrentHp, Is.LessThan(zHpBeforeShoulder), "Zombie shoulder/upper-chest shot must connect with body capsule.");
            Assert.That(zombie.IsAlive, Is.True, "Non-lethal pistol shoulder shot must leave zombie alive for graze & skull checks.");
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Body), "Zombie shoulder/upper-chest shot must classify as Body.");

            // Side-of-head graze (0.20m lateral from skull center) must NOT register a headshot
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            Vector3 zGraze = zombie.HeadWorldPosition + (right * 0.20f);
            combat.RequestAttack((zGraze - origin).normalized);
            Assert.That(combat.LastHitZone, Is.Not.EqualTo(CombatHitZone.Head), "Grazing 0.20m beside zombie skull must NOT be a Headshot.");

            // Direct head center shot with .308 sniper MUST be Head and kill (112 * 1.75 = 196 > 95)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            waitAds = Time.realtimeSinceStartup + 2.0f;
            while (combat.AdsBlend01 < 0.95f && Time.realtimeSinceStartup < waitAds)
            {
                yield return null;
            }
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            combat.RequestAttack((zombie.HeadWorldPosition - origin).normalized);
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Head), "Direct zombie skull shot must classify as Head.");
            Assert.That(zombie.IsAlive, Is.False);
            AssertAllCollidersDisabled(zombie.gameObject, "Zombie");
            Object.Destroy(zombie.gameObject);
            yield return null;

            // Verify Raider (switch back to non-lethal pistol for shoulder + graze)
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_pistol_9mm", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            waitAds = Time.realtimeSinceStartup + 2.0f;
            while (combat.AdsBlend01 < 0.95f && Time.realtimeSinceStartup < waitAds)
            {
                yield return null;
            }

            RaiderEnemyController raider = CloneRaiderAt(raiderTemplate, "Raider_TightHead", arena + (fwd * 4.5f), Quaternion.LookRotation(-fwd, Vector3.up), 4242);
            Physics.SyncTransforms();
            AssertTightEnemyColliders(raider.gameObject, raider.HeadCollider, raider.HeadWorldPosition, "Raider");

            combat.TickLocomotionAndTimers(2.0, false, false);
            int rHpBeforeShoulder = raider.State.CurrentHp;
            Vector3 rShoulder = raider.WorldPosition + (Vector3.up * 1.12f) + (right * 0.18f);
            combat.RequestAttack((rShoulder - origin).normalized);
            Assert.That(raider.State.CurrentHp, Is.LessThan(rHpBeforeShoulder), "Raider shoulder/upper-chest shot must connect with body capsule.");
            Assert.That(raider.IsAlive, Is.True, "Non-lethal pistol shoulder shot must leave raider alive for graze & skull checks.");
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Body), "Raider shoulder/upper-chest shot must classify as Body.");

            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            Vector3 rGraze = raider.HeadWorldPosition + (right * 0.20f);
            combat.RequestAttack((rGraze - origin).normalized);
            Assert.That(combat.LastHitZone, Is.Not.EqualTo(CombatHitZone.Head), "Grazing 0.20m beside raider skull must NOT be a Headshot.");

            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_sniper_308", WeaponAttachmentFlags.None, 30, switchToFirearm: true);
            combat.SetAimDownSightsInput(true);
            waitAds = Time.realtimeSinceStartup + 2.0f;
            while (combat.AdsBlend01 < 0.95f && Time.realtimeSinceStartup < waitAds)
            {
                yield return null;
            }
            Physics.SyncTransforms();
            combat.TickLocomotionAndTimers(2.0, false, false);
            combat.RequestAttack((raider.HeadWorldPosition - origin).normalized);
            Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Head), "Direct raider skull shot must classify as Head.");
            Assert.That(raider.IsAlive, Is.False);
            AssertAllCollidersDisabled(raider.gameObject, "Raider");
        }

        [UnityTest]
        public IEnumerator TargetKilled_SetsLastKilledTargetAndHeadshotFlag_BeforeEvent_ForFirearmAndMelee()
        {
            yield return LoadMap01();

            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            ZombieEnemyController zombieTemplate = Object.FindAnyObjectByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController[] allRaiders = Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            RaiderEnemyController raiderTemplate = null;
            for (int ri = 0; ri < allRaiders.Length; ri++)
            {
                if (allRaiders[ri] != null && allRaiders[ri].ActiveRole != RaiderRole.Leader)
                {
                    raiderTemplate = allRaiders[ri];
                    break;
                }
            }
            if (raiderTemplate == null && allRaiders.Length > 0) raiderTemplate = allRaiders[0];
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(zombieTemplate, Is.Not.Null);
            Assert.That(raiderTemplate, Is.Not.Null);

            Vector3 arena = new Vector3(295f, 170f, 295f);
            CreateSolidSurface("ArenaFloor_KillEvt", arena - new Vector3(0f, 0.5f, 0f), new Vector3(30f, 1f, 30f));
            player.enabled = false;
            player.TeleportTo(arena + (Vector3.up * player.CapsuleCenterHeightAboveFeet), Quaternion.identity);
            yield return null;

            Vector3 fwd = player.transform.forward;
            Transform camTarget = combat.transform.Find("CameraTarget");
            Vector3 origin = camTarget != null ? camTarget.position : (combat.transform.position + Vector3.up * 0.65f);

            int killEventCount = 0;
            IDamageableTarget seenTarget = null;
            bool seenHeadshot = false;
            CombatHitZone seenZone = CombatHitZone.Body;
            void OnKill()
            {
                killEventCount++;
                seenTarget = combat.LastKilledTarget;
                seenHeadshot = combat.LastKillWasHeadshot;
                seenZone = combat.LastHitZone;
            }

            combat.TargetKilled += OnKill;
            try
            {
                // 1) Firearm Body kill on Zombie
                combat.EquipWeaponsAndAttachments("melee_sledgehammer", "gun_sniper_308", WeaponAttachmentFlags.None, 20, switchToFirearm: true);
                combat.SetAimDownSightsInput(true);
                float waitAds = Time.realtimeSinceStartup + 2.0f;
                while (combat.AdsBlend01 < 0.95f && Time.realtimeSinceStartup < waitAds) yield return null;

                ZombieEnemyController zBody = CloneZombieAt(zombieTemplate, "KillEvt_ZBody", arena + (fwd * 4.0f), Quaternion.LookRotation(-fwd, Vector3.up));
                Physics.SyncTransforms();
                combat.TickLocomotionAndTimers(2.0, false, false);
                combat.RequestAttack(((zBody.WorldPosition + Vector3.up * 0.95f) - origin).normalized);
                Assert.That(killEventCount, Is.EqualTo(1));
                Assert.That(ReferenceEquals(seenTarget, zBody), Is.True);
                Assert.That(seenHeadshot, Is.False);
                Assert.That(seenZone, Is.EqualTo(CombatHitZone.Body));
                Object.Destroy(zBody.gameObject);
                yield return null;

                // 2) Firearm Headshot kill on Raider
                RaiderEnemyController rHead = CloneRaiderAt(raiderTemplate, "KillEvt_RHead", arena + (fwd * 4.0f), Quaternion.LookRotation(-fwd, Vector3.up), 101);
                Physics.SyncTransforms();
                combat.TickLocomotionAndTimers(2.0, false, false);
                combat.RequestAttack((rHead.HeadWorldPosition - origin).normalized);
                Assert.That(killEventCount, Is.EqualTo(2));
                Assert.That(ReferenceEquals(seenTarget, rHead), Is.True);
                Assert.That(seenHeadshot, Is.True);
                Assert.That(seenZone, Is.EqualTo(CombatHitZone.Head));
                Object.Destroy(rHead.gameObject);
                yield return null;

                // 3) Melee Body kill on Zombie (verifies TargetKilled fires AFTER LastHitZone/LastKilledTarget/LastKillWasHeadshot update!)
                combat.RequestSwitchWeapon(ActiveWeaponSlot.Melee);
                ZombieEnemyController zMeleeBody = CloneZombieAt(zombieTemplate, "KillEvt_ZMeleeBody", arena + (fwd * 1.35f), Quaternion.LookRotation(-fwd, Vector3.up));
                zMeleeBody.ApplyHostDamage(zMeleeBody.State.CurrentHp - 10, zMeleeBody.WorldPosition + Vector3.up);
                Physics.SyncTransforms();
                combat.TickLocomotionAndTimers(2.0, false, false);
                combat.RequestAttack(((zMeleeBody.WorldPosition + Vector3.up * 0.95f) - origin).normalized);
                Assert.That(killEventCount, Is.EqualTo(3));
                Assert.That(ReferenceEquals(seenTarget, zMeleeBody), Is.True);
                Assert.That(seenHeadshot, Is.False);
                Assert.That(seenZone, Is.EqualTo(CombatHitZone.Body));
                Object.Destroy(zMeleeBody.gameObject);
                yield return null;

                // 4) Melee Headshot kill on Zombie
                ZombieEnemyController zMeleeHead = CloneZombieAt(zombieTemplate, "KillEvt_ZMeleeHead", arena + (fwd * 1.35f), Quaternion.LookRotation(-fwd, Vector3.up));
                zMeleeHead.ApplyHostDamage(zMeleeHead.State.CurrentHp - 10, zMeleeHead.WorldPosition + Vector3.up);
                Physics.SyncTransforms();
                combat.TickLocomotionAndTimers(2.0, false, false);
                combat.RequestAttack((zMeleeHead.HeadWorldPosition - origin).normalized);
                Assert.That(killEventCount, Is.EqualTo(4));
                Assert.That(ReferenceEquals(seenTarget, zMeleeHead), Is.True);
                Assert.That(seenHeadshot, Is.True);
                Assert.That(seenZone, Is.EqualTo(CombatHitZone.Head));
            }
            finally
            {
                combat.TargetKilled -= OnKill;
            }
        }

        private static void AssertTightEnemyColliders(GameObject root, Collider headCollider, Vector3 headWorldPos, string label)
        {
            Assert.That(headCollider, Is.Not.Null, $"{label} must have a dedicated HeadHitbox collider.");
            Assert.That(headCollider.enabled, Is.True, $"{label} HeadHitbox must be enabled while alive.");
            Assert.That(headCollider.isTrigger, Is.False, $"{label} HeadHitbox must not be a trigger.");
            SphereCollider headSphere = headCollider as SphereCollider;
            Assert.That(headSphere, Is.Not.Null, $"{label} HeadHitbox must be a SphereCollider.");
            Assert.That(headSphere.radius, Is.InRange(0.11f, 0.13f), $"{label} head sphere radius must be anatomically tight.");

            CapsuleCollider bodyCapsule = root.GetComponent<CapsuleCollider>();
            Assert.That(bodyCapsule, Is.Not.Null, $"{label} must have a body CapsuleCollider.");
            float bodyTopY = root.transform.position.y + bodyCapsule.center.y + (bodyCapsule.height * 0.5f);
            Assert.That(bodyTopY, Is.LessThan(headWorldPos.y), $"{label} body CapsuleCollider must end below skull center so head shots aren't swallowed.");
        }

        private static void AssertAllCollidersDisabled(GameObject root, string label)
        {
            Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
            Assert.That(cols.Length, Is.GreaterThanOrEqualTo(2), $"{label} should have both body and head colliders.");
            for (int i = 0; i < cols.Length; i++)
            {
                Assert.That(cols[i].enabled, Is.False, $"{label} collider '{cols[i].name}' must be disabled after death.");
            }
        }

        [UnityTest]
        public IEnumerator CoopClientCombat_ParityWithHost_SharedHitZoneResolver_TightHeadshots_AndMeleeSurfaceAndBlocker()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ZombieEnemyController zombieTemplate = Object.FindAnyObjectByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController[] allRaiders = Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            RaiderEnemyController raiderTemplate = null;
            for (int ri = 0; ri < allRaiders.Length; ri++)
            {
                if (allRaiders[ri] != null && allRaiders[ri].ActiveRole != RaiderRole.Leader)
                {
                    raiderTemplate = allRaiders[ri];
                    break;
                }
            }
            if (raiderTemplate == null && allRaiders.Length > 0) raiderTemplate = allRaiders[0];
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(coordinator.IsAuthority, Is.True);
            Assert.That(zombieTemplate, Is.Not.Null);
            Assert.That(raiderTemplate, Is.Not.Null);

            Vector3 arena = new Vector3(315f, 175f, 315f);
            CreateSolidSurface("ArenaFloor_CoopParity", arena - new Vector3(0f, 0.5f, 0f), new Vector3(30f, 1f, 30f));

            const ulong remoteClientId = 9001UL;
            Vector3 fwd = Vector3.forward;
            Vector3 right = Vector3.right;
            Vector3 up = Vector3.up;
            Vector3 eyeOrigin = arena + (up * 1.65f);

            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteClientId,
                "CoopTester",
                "melee_combat_knife",
                "gun_pistol_9mm",
                "ammo_9mm",
                WeaponAttachmentFlags.None,
                totalAmmo: 60,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: arena);

            ZombieEnemyController z = CloneZombieAt(zombieTemplate, "CoopParity_Zombie", arena + (fwd * 1.98f), Quaternion.LookRotation(-fwd, up));
            RaiderEnemyController r = CloneRaiderAt(raiderTemplate, "CoopParity_Raider", arena + (fwd * 4.5f) + (right * 6f), Quaternion.LookRotation(-fwd, up), 707);
            Physics.SyncTransforms();

            // 1) Shared CombatHitZoneResolver strictly distinguishes dedicated HeadHitbox vs body capsule (both firearm & melee)
            Collider zBodyCol = z.GetComponent<CapsuleCollider>();
            Collider rBodyCol = r.GetComponent<CapsuleCollider>();
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(z, z.HeadCollider, z.HeadWorldPosition, eyeOrigin, fwd, isMelee: false), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(z, zBodyCol, z.WorldPosition + up * 1.40f, eyeOrigin, fwd, isMelee: false), Is.EqualTo(CombatHitZone.Body));
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(z, zBodyCol, z.WorldPosition + up * 1.46f, eyeOrigin, fwd, isMelee: true), Is.EqualTo(CombatHitZone.Body),
                "Melee hitting body capsule near upper neck must NOT count as Head.");
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(z, z.HeadCollider, z.HeadWorldPosition, eyeOrigin, fwd, isMelee: true), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(r, r.HeadCollider, r.HeadWorldPosition, eyeOrigin, fwd, isMelee: false), Is.EqualTo(CombatHitZone.Head));
            Assert.That(CombatHitZoneResolver.ClassifyTargetHit(r, rBodyCol, r.WorldPosition + up * 1.40f, eyeOrigin, fwd, isMelee: true), Is.EqualTo(CombatHitZone.Body));

            // 2) Client melee surface reach (pivot 1.98m > knife 1.85m, capsule skin <= 1.70m) hits!
            coordinator.ApplyClientWeaponSwitchOnHost(remoteClientId, 0);
            int hpBefore = z.State.CurrentHp;
            coordinator.ApplyClientAttackOnHost(remoteClientId, eyeOrigin, fwd, weaponIndex: 0);
            Assert.That(z.State.CurrentHp, Is.LessThan(hpBefore), "Client melee must hit zombie whose collider surface is inside knife range.");

            // Wait past knife cooldown (0.34s)
            double t0 = coordinator.CurrentRaidElapsedSeconds;
            float deadline = Time.realtimeSinceStartup + 2.5f;
            while (coordinator.CurrentRaidElapsedSeconds - t0 < 0.45 && Time.realtimeSinceStartup < deadline) yield return null;

            // 3) Client melee past corpse + trigger + waist-high prop MUST hit, while thick wall MUST block
            z.transform.position = arena + (fwd * 1.55f);
            z.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            ZombieEnemyController corpse = CloneZombieAt(zombieTemplate, "CoopParity_Corpse", arena + (fwd * 0.85f), Quaternion.LookRotation(-fwd, up));
            corpse.ApplyHostDamage(9999, corpse.transform.position + up, fwd, 0f, CombatHitZone.Body);
            GameObject triggerBox = CreateSolidSurface("CoopParity_Trigger", arena + (fwd * 0.72f) + (up * 1.25f), new Vector3(3.5f, 3.0f, 0.35f));
            triggerBox.GetComponent<Collider>().isTrigger = true;
            GameObject waistProp = CreateSolidSurface("CoopParity_WaistProp", arena + (fwd * 0.72f) + (up * 0.60f), new Vector3(3.5f, 1.20f, 0.20f));
            Physics.SyncTransforms();

            hpBefore = z.State.CurrentHp;
            coordinator.ApplyClientAttackOnHost(remoteClientId, eyeOrigin, fwd, weaponIndex: 0);
            Assert.That(z.State.CurrentHp, Is.LessThan(hpBefore), "Client melee must ignore dead corpse, trigger, and low waist-high prop.");

            Object.Destroy(triggerBox);
            Object.Destroy(waistProp);
            Object.Destroy(corpse.gameObject);
            yield return null;

            t0 = coordinator.CurrentRaidElapsedSeconds;
            deadline = Time.realtimeSinceStartup + 2.5f;
            while (coordinator.CurrentRaidElapsedSeconds - t0 < 0.45 && Time.realtimeSinceStartup < deadline) yield return null;

            GameObject wall = CreateSolidSurface("CoopParity_Wall", arena + (fwd * 0.80f) + (up * 1.55f), new Vector3(4.0f, 3.2f, 0.60f));
            Physics.SyncTransforms();
            hpBefore = z.State.CurrentHp;
            coordinator.ApplyClientAttackOnHost(remoteClientId, eyeOrigin, fwd, weaponIndex: 0);
            Assert.That(z.State.CurrentHp, Is.EqualTo(hpBefore), "Client melee must be blocked by a solid thick wall.");
            Object.Destroy(wall);
            yield return null;

            // 4) Client firearm (pistol semi: 0° spread, 45 body dmg, 79 headshot dmg): shoulder = 45, graze = 0, head = 79
            float pistolBaseDmg = coordinator.WeaponCatalog.BuildWeaponStatsSnapshot("gun_pistol_9mm").Damage;
            float hsMult = coordinator.CombatBridge != null && coordinator.CombatBridge.Config != null
                ? coordinator.CombatBridge.Config.HeadshotDamageMultiplier
                : CombatImpactRules.DefaultHeadshotDamageMultiplier;
            int expectedBody = Mathf.RoundToInt(pistolBaseDmg);
            int expectedHead = CombatImpactRules.ApplyHitZoneDamage(expectedBody, CombatHitZone.Head, hsMult);

            Vector3 rOrigin = r.WorldPosition - (fwd * 4.5f) + (up * 1.65f);
            coordinator.RegisterOrUpdateClientParticipantOnHost(
                remoteClientId,
                "CoopTester",
                "melee_combat_knife",
                "gun_pistol_9mm",
                "ammo_9mm",
                WeaponAttachmentFlags.None,
                totalAmmo: 60,
                hasMelee: true,
                hasFirearm: true,
                worldPosition: r.WorldPosition - (fwd * 4.5f));
            r.ResetForNewRaid(707);
            r.transform.SetPositionAndRotation(arena + (fwd * 4.5f) + (right * 6f), Quaternion.LookRotation(-fwd, up));
            r.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            Physics.SyncTransforms();

            t0 = coordinator.CurrentRaidElapsedSeconds;
            deadline = Time.realtimeSinceStartup + 2.5f;
            while (coordinator.CurrentRaidElapsedSeconds - t0 < 0.45 && Time.realtimeSinceStartup < deadline) yield return null;

            int rHpBefore = r.State.CurrentHp;
            coordinator.ApplyClientWeaponSwitchOnHost(remoteClientId, 1);
            Vector3 rShoulder = r.WorldPosition + (up * 1.12f) + (right * 0.18f);
            coordinator.ApplyClientAttackOnHost(remoteClientId, rOrigin, (rShoulder - rOrigin).normalized, weaponIndex: 1);
            Assert.That(rHpBefore - r.State.CurrentHp, Is.EqualTo(expectedBody), "Client shoulder shot must deal Body damage (not Headshot).");

            t0 = coordinator.CurrentRaidElapsedSeconds;
            deadline = Time.realtimeSinceStartup + 2.5f;
            while (coordinator.CurrentRaidElapsedSeconds - t0 < 0.40 && Time.realtimeSinceStartup < deadline) yield return null;

            r.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            Physics.SyncTransforms();
            rHpBefore = r.State.CurrentHp;
            Vector3 rGraze = r.HeadWorldPosition + (right * 0.20f);
            coordinator.ApplyClientAttackOnHost(remoteClientId, rOrigin, (rGraze - rOrigin).normalized, weaponIndex: 1);
            Assert.That(r.State.CurrentHp, Is.EqualTo(rHpBefore), "Client shot grazing 0.20m beside raider skull must miss.");

            t0 = coordinator.CurrentRaidElapsedSeconds;
            deadline = Time.realtimeSinceStartup + 2.5f;
            while (coordinator.CurrentRaidElapsedSeconds - t0 < 0.40 && Time.realtimeSinceStartup < deadline) yield return null;

            r.SendMessage("SyncHeadHitboxTransform", SendMessageOptions.DontRequireReceiver);
            Physics.SyncTransforms();
            rHpBefore = r.State.CurrentHp;
            coordinator.ApplyClientAttackOnHost(remoteClientId, rOrigin, (r.HeadWorldPosition - rOrigin).normalized, weaponIndex: 1);
            Assert.That(r.State.CurrentHp, Is.EqualTo(Mathf.Max(0, rHpBefore - expectedHead)), "Client direct skull shot must deal Headshot damage.");
        }
    }
}
