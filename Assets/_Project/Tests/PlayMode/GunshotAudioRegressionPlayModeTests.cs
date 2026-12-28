using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for Issue #205: shooting a zombie (especially with a suppressed weapon such as
    /// gun_smg_9mm + Suppressor) must always play the player's gunshot clearly alongside the impact cue,
    /// on a dedicated priority-0 sibling AudioSource pool isolated from impacts, kill-confirm thuds, and footsteps.
    /// Zero static mutable/reference state (Unity 6.7 LTS UAL0010/UAL0013 safe).
    /// </summary>
    [TestFixture]
    public sealed class GunshotAudioRegressionPlayModeTests
    {
        private sealed class DummyTarget : MonoBehaviour, IDamageableTarget
        {
            public int Hp = 1000;
            public int HitCount;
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
                if (!IsAlive)
                {
                    return false;
                }

                HitCount++;
                Hp = Mathf.Max(0, Hp - Mathf.Max(0, damage));
                return Hp <= 0;
            }
        }

        private readonly List<GameObject> _tempObjects = new List<GameObject>();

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
            yield return null;
        }

        private void CreateCombatAndAudioRig(out PlayerCombatBridge combat, out ZseProceduralAudio audio, out GameObject targetGo, out DummyTarget target)
        {
            GameObject[] stalePools = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            for (int i = 0; i < stalePools.Length; i++)
            {
                GameObject go = stalePools[i];
                if (go != null && go.GetComponent<ZseProceduralAudio>() != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            var listenerGo = new GameObject("Test_AudioListener");
            listenerGo.AddComponent<AudioListener>();
            _tempObjects.Add(listenerGo);

            // Spawn ZseProceduralAudio BEFORE PlayerCombatBridge to exercise late-bind safety.
            var audioGo = new GameObject("Test_GunshotRegressionAudio");
            _tempObjects.Add(audioGo);
            audio = audioGo.AddComponent<ZseProceduralAudio>();

            var playerGo = new GameObject("Test_GunshotRegressionPlayer");
            playerGo.transform.position = new Vector3(0f, 0f, 0f);
            playerGo.transform.forward = Vector3.forward;
            _tempObjects.Add(playerGo);
            combat = playerGo.AddComponent<PlayerCombatBridge>();

            targetGo = new GameObject("Test_GunshotRegressionTarget");
            targetGo.transform.position = new Vector3(0f, 0f, 2.0f);
            var bodyCol = targetGo.AddComponent<CapsuleCollider>();
            bodyCol.center = new Vector3(0f, 0.95f, 0f);
            bodyCol.radius = 0.45f;
            bodyCol.height = 1.9f;
            target = targetGo.AddComponent<DummyTarget>();
            target.HeadRadius = 0.22f;
            _tempObjects.Add(targetGo);
        }

        [UnityTest]
        public IEnumerator GunshotAudioPool_UsesDedicatedPriority0Sibling_PreservesDirectSixSources_AndCleansUp()
        {
            CreateCombatAndAudioRig(out _, out ZseProceduralAudio audio, out _, out _);
            yield return null;

            AudioSource[] directSources = audio.GetComponentsInChildren<AudioSource>(true);
            Assert.That(directSources.Length, Is.EqualTo(6),
                "ZseProceduralAudio must keep exactly 6 direct AudioSources (Issue #90/#137).");

            GameObject poolRoot = audio.GunshotAudioPoolRoot;
            Assert.That(poolRoot, Is.Not.Null);
            Assert.That(poolRoot.transform.parent, Is.Not.EqualTo(audio.transform),
                "ZSE_GunshotAudioPool must live on a managed sibling GameObject.");

            AudioMixer masterMixer = AudioSettingsApplier.LoadMasterMixer();
            audio.RefreshMixerRouting(masterMixer);

            Assert.That(audio.GunshotVoicePoolSize, Is.EqualTo(6));
            for (int i = 0; i < audio.GunshotVoicePoolSize; i++)
            {
                AudioSource src = audio.GetGunshotPoolSource(i);
                Assert.That(src, Is.Not.Null, $"Gunshot pool voice {i} missing.");
                Assert.That(src.loop, Is.False);
                Assert.That(src.playOnAwake, Is.False);
                Assert.That(src.priority, Is.EqualTo(0), "Gunshot voices must use highest priority (0).");
                if (masterMixer != null)
                {
                    Assert.That(src.outputAudioMixerGroup, Is.Not.Null);
                    Assert.That(src.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.EffectsGroupName));
                }
            }

            Object.Destroy(audio.gameObject);
            yield return null;
            Assert.That(poolRoot == null, Is.True, "ZSE_GunshotAudioPool sibling must be destroyed with ZseProceduralAudio.");
        }

        [UnityTest]
        public IEnumerator SameFrameHit_PlaysBothGunshotAndImpact_OnDisjointSources_ForAllWeaponsWithAndWithoutSuppressor()
        {
            CreateCombatAndAudioRig(out PlayerCombatBridge combat, out ZseProceduralAudio audio, out GameObject targetGo, out DummyTarget target);
            yield return null;

            string[] weaponIds =
            {
                "gun_smg_9mm",
                "gun_pistol_9mm",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_shotgun_12g",
                "gun_sniper_308"
            };
            string[] expectedLoudClips =
            {
                "ZSE_GunshotSmg9mm",
                "ZSE_Gunshot9mm",
                "ZSE_GunshotCarbine556",
                "ZSE_GunshotDmrSks",
                "ZSE_GunshotShotgun12g",
                "ZSE_GunshotSniper308"
            };
            bool[] supportsSuppressor = { true, true, true, true, false, true };

            // Exact height matching PlayerCombatBridge default muzzle origin (1.60m).
            Vector3 origin = combat.transform.position + (Vector3.up * 1.60f);

            for (int i = 0; i < weaponIds.Length; i++)
            {
                string id = weaponIds[i];

                // 1) Unsuppressed body hit
                target.Hp = 1000;
                target.HitCount = 0;
                combat.EquipWeaponsAndAttachments("melee_crowbar", id, WeaponAttachmentFlags.None, 60, switchToFirearm: true);
                yield return null;
                Physics.SyncTransforms();

                int shotsBefore = audio.GunshotPlayCount;
                int impactsBefore = audio.ImpactPlayCount;
                Vector3 bodyDir = ((targetGo.transform.position + (Vector3.up * 1.0f)) - origin).normalized;
                combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
                AttackAttemptResult resLoud = combat.RequestAttack(bodyDir);

                Assert.That(resLoud.Succeeded, Is.True, $"{id} unsuppressed attack failed.");
                Assert.That(target.HitCount, Is.GreaterThanOrEqualTo(1), $"{id} unsuppressed shot did not hit target.");
                Assert.That(audio.GunshotPlayCount, Is.EqualTo(shotsBefore + 1), $"{id} unsuppressed gunshot count mismatch.");
                Assert.That(audio.ImpactPlayCount, Is.EqualTo(impactsBefore + 1), $"{id} unsuppressed impact count mismatch.");
                Assert.That(audio.LastPlayedClipName, Is.EqualTo(expectedLoudClips[i]));
                Assert.That(audio.LastPlayedGunshotClipName, Is.EqualTo(expectedLoudClips[i]));
                Assert.That(audio.LastPlayedImpactClipName, Is.EqualTo("ZSE_ImpactFlesh"));
                Assert.That(audio.LastPlayedGunshotVolume, Is.GreaterThan(audio.LastPlayedImpactVolume),
                    $"{id} unsuppressed shot volume must exceed flesh impact volume.");

                AudioSource shotSrc = audio.GetGunshotPoolSource(audio.LastPlayedGunshotVoiceIndex);
                AudioSource impactSrc = audio.GetSfxPoolSource(audio.LastPlayedImpactVoiceIndex);
                Assert.That(shotSrc, Is.Not.Null);
                Assert.That(impactSrc, Is.Not.Null);
                Assert.That(shotSrc, Is.Not.SameAs(impactSrc),
                    $"{id} gunshot and impact must play on disjoint AudioSource instances.");

                // 2) Suppressed headshot kill (exact scenario of Issue #205 with gun_smg_9mm + Suppressor)
                if (!supportsSuppressor[i])
                {
                    continue;
                }

                target.Hp = 1;
                target.HitCount = 0;
                combat.EquipWeaponsAndAttachments("melee_crowbar", id, WeaponAttachmentFlags.Suppressor, 60, switchToFirearm: true);
                yield return null;
                Physics.SyncTransforms();

                shotsBefore = audio.GunshotPlayCount;
                impactsBefore = audio.ImpactPlayCount;
                Vector3 headDir = (target.HeadWorldPosition - origin).normalized;
                combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
                AttackAttemptResult resSup = combat.RequestAttack(headDir);

                Assert.That(resSup.Succeeded, Is.True, $"{id} suppressed headshot failed.");
                Assert.That(target.HitCount, Is.EqualTo(1), $"{id} suppressed shot did not hit target.");
                Assert.That(target.IsAlive, Is.False, $"{id} suppressed headshot should kill 1-HP target.");
                Assert.That(combat.LastHitZone, Is.EqualTo(CombatHitZone.Head), $"{id} suppressed shot should register a headshot.");
                Assert.That(audio.GunshotPlayCount, Is.EqualTo(shotsBefore + 1), $"{id} suppressed gunshot count mismatch.");
                Assert.That(audio.ImpactPlayCount, Is.EqualTo(impactsBefore + 1), $"{id} suppressed impact count mismatch.");
                Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_GunshotSuppressed"));
                Assert.That(audio.LastPlayedGunshotClipName, Is.EqualTo("ZSE_GunshotSuppressed"));
                Assert.That(audio.LastPlayedImpactClipName, Is.EqualTo("ZSE_ImpactHeadshotCrunch"));
                Assert.That(audio.LastPlayedGunshotVolume, Is.GreaterThan(audio.LastPlayedImpactVolume),
                    $"{id} suppressed shot must remain louder than headshot-kill crunch.");
            }
        }

        [UnityTest]
        public IEnumerator CoopClientFeedback_AndDualWeaponSlots_PlayGunshotAndImpactSeparatelyWithCorrectWeaponClip()
        {
            CreateCombatAndAudioRig(out PlayerCombatBridge combat, out ZseProceduralAudio audio, out GameObject targetGo, out DummyTarget target);
            yield return null;

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            ActiveRaidLoadout dualLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_smg_9mm",
                WeaponAttachmentFlags.Suppressor,
                "gun_shotgun_12g",
                WeaponAttachmentFlags.None,
                itemsCfg.SecureContainerCapacity,
                itemsCfg,
                "ammo_9mm",
                "ammo_12g");
            dualLoadout.TryAddInitialBackpackItem("ammo_9mm", 60);
            dualLoadout.TryAddInitialBackpackItem("ammo_12g", 24);
            combat.InitializeForRaid(dualLoadout, "ammo_9mm");
            yield return null;
            Physics.SyncTransforms();

            Vector3 origin = combat.transform.position + (Vector3.up * 1.60f);
            Vector3 bodyDir = ((targetGo.transform.position + (Vector3.up * 1.0f)) - origin).normalized;

            // Slot 1: suppressed 9mm SMG
            Assert.That(combat.RequestSwitchWeaponSlot(0, animateDraw: false), Is.True);
            target.Hp = 1000;
            int shotsBefore = audio.GunshotPlayCount;
            int impactsBefore = audio.ImpactPlayCount;
            combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
            Assert.That(combat.RequestAttack(bodyDir).Succeeded, Is.True);
            Assert.That(audio.GunshotPlayCount, Is.EqualTo(shotsBefore + 1));
            Assert.That(audio.ImpactPlayCount, Is.EqualTo(impactsBefore + 1));
            Assert.That(audio.LastPlayedGunshotClipName, Is.EqualTo("ZSE_GunshotSuppressed"));
            Assert.That(audio.LastPlayedImpactClipName, Is.EqualTo("ZSE_ImpactFlesh"));

            // Co-op client replicated feedback parity on Slot 1 (suppressed headshot kill)
            shotsBefore = audio.GunshotPlayCount;
            impactsBefore = audio.ImpactPlayCount;
            combat.PlayClientReplicatedCombatFeedback(
                feedbackKind: 0,
                weaponSlot: 1,
                hitTarget: true,
                killedTarget: true,
                impactPoint: target.HeadWorldPosition,
                impactNormal: Vector3.back,
                surfaceType: CombatSurfaceType.Flesh,
                hitZone: CombatHitZone.Head,
                hitEnvironment: false);
            Assert.That(audio.GunshotPlayCount, Is.EqualTo(shotsBefore + 1));
            Assert.That(audio.ImpactPlayCount, Is.EqualTo(impactsBefore + 1));
            Assert.That(audio.LastPlayedGunshotClipName, Is.EqualTo("ZSE_GunshotSuppressed"));
            Assert.That(audio.LastPlayedImpactClipName, Is.EqualTo("ZSE_ImpactHeadshotCrunch"));
            Assert.That(audio.LastPlayedGunshotVolume, Is.GreaterThan(audio.LastPlayedImpactVolume));

            // Slot 2: unsuppressed 12G shotgun
            Assert.That(combat.RequestSwitchWeaponSlot(1, animateDraw: false), Is.True);
            target.Hp = 1000;
            shotsBefore = audio.GunshotPlayCount;
            impactsBefore = audio.ImpactPlayCount;
            combat.TickLocomotionAndTimers(1.5, isMoving: false, wantsSprint: false);
            Assert.That(combat.RequestAttack(bodyDir).Succeeded, Is.True);
            Assert.That(audio.GunshotPlayCount, Is.EqualTo(shotsBefore + 1));
            Assert.That(audio.ImpactPlayCount, Is.EqualTo(impactsBefore + 1));
            Assert.That(audio.LastPlayedGunshotClipName, Is.EqualTo("ZSE_GunshotShotgun12g"));
            Assert.That(audio.LastPlayedImpactClipName, Is.EqualTo("ZSE_ImpactFlesh"));
            Assert.That(audio.LastPlayedGunshotVolume, Is.GreaterThan(audio.LastPlayedImpactVolume));
        }
    }
}
