using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Audio;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;
using UnityEngine.TestTools;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification for ZSE's 16-voice 3D spatial audio pool, live Effects-only gain scaling
    /// (no Master double-scaling), wall low-pass occlusion, 177-clip library coverage, horde voice-cap
    /// &amp; priority displacement, 4-surface footstep probing, and zombie/raider footsteps &amp; replica events.
    /// </summary>
    [TestFixture]
    public sealed class ZombieAudioAndFootstepsPlayModeTests
    {
        private readonly List<GameObject> _tempObjects = new List<GameObject>();
        private readonly List<GameObject> _suppressedPreExistingAudio = new List<GameObject>();
        private bool _startedNetworkManager;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_startedNetworkManager)
            {
                _startedNetworkManager = false;
                yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            }

            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
            for (int i = _suppressedPreExistingAudio.Count - 1; i >= 0; i--)
            {
                if (_suppressedPreExistingAudio[i] != null)
                {
                    _suppressedPreExistingAudio[i].SetActive(true);
                }
            }

            _suppressedPreExistingAudio.Clear();
            AudioListener.volume = 1f;
            AudioSettingsApplier.Apply(GameSettingsState.CreateDefault(), isApplicationFocused: true);
            yield return null;
        }

        private ZseProceduralAudio CreateTestAudioRig(out GameObject listenerGo)
        {
            ZseProceduralAudio[] preExisting = UnityEngine.Object.FindObjectsByType<ZseProceduralAudio>(FindObjectsInactive.Exclude);
            for (int i = 0; i < preExisting.Length; i++)
            {
                ZseProceduralAudio existing = preExisting[i];
                if (existing != null &&
                    existing.gameObject != null &&
                    existing.gameObject.activeInHierarchy &&
                    !_tempObjects.Contains(existing.gameObject))
                {
                    existing.gameObject.SetActive(false);
                    _suppressedPreExistingAudio.Add(existing.gameObject);
                }
            }

            listenerGo = new GameObject("Test_AudioListenerOverride");
            listenerGo.transform.position = new Vector3(0f, 1.5f, 0f);
            _tempObjects.Add(listenerGo);

            var audioGo = new GameObject("Test_ZseProceduralAudio");
            _tempObjects.Add(audioGo);
            ZseProceduralAudio audio = audioGo.AddComponent<ZseProceduralAudio>();
            audio.SpatialAudioPool.SetListenerOverride(listenerGo.transform);
            return audio;
        }

        private GameObject CreateSolidBox(string name, Vector3 position, Vector3 size, bool isTrigger = false)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.size = size;
            col.isTrigger = isTrigger;
            _tempObjects.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator SpatialPool_Configures16True3DVoices_AndRespectsLiveEffectsGainWithoutMasterDoubleScaling()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out GameObject listenerGo);
            yield return null;

            // Issue #137 compatibility: ZseProceduralAudio itself keeps exactly 6 direct SFX child AudioSources.
            AudioSource[] directSources = audio.GetComponentsInChildren<AudioSource>(true);
            Assert.That(directSources.Length, Is.EqualTo(6),
                "ZseProceduralAudio must retain exactly 6 direct child AudioSources (Issue #137 compatibility).");

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            Assert.That(pool, Is.Not.Null);
            Assert.That(pool.transform.parent, Is.Not.EqualTo(audio.transform),
                "ZseSpatialAudioPool must live on a managed sibling GameObject, not under ZseProceduralAudio.");
            Assert.That(pool.PoolSize, Is.EqualTo(16));

            for (int i = 0; i < pool.PoolSize; i++)
            {
                AudioSource src = pool.GetVoiceSource(i);
                Assert.That(src, Is.Not.Null, $"Spatial voice {i} AudioSource missing.");
                Assert.That(src.spatialBlend, Is.EqualTo(1f).Within(0.001f), $"Voice {i} spatialBlend must be 1.0 (3D).");
                Assert.That(src.rolloffMode, Is.EqualTo(AudioRolloffMode.Logarithmic), $"Voice {i} rolloffMode must be Logarithmic.");
                Assert.That(src.minDistance, Is.EqualTo(1.8f).Within(0.001f), $"Voice {i} minDistance must be 1.8m.");
                Assert.That(src.dopplerLevel, Is.EqualTo(0f).Within(0.001f), $"Voice {i} dopplerLevel must be 0.");
                Assert.That(src.spread, Is.EqualTo(24f).Within(0.001f), $"Voice {i} spread must be 24 deg.");
                Assert.That(src.loop, Is.False, $"Voice {i} must not loop.");
                Assert.That(src.playOnAwake, Is.False, $"Voice {i} must not playOnAwake.");
                Assert.That(pool.GetVoiceLowPass(i), Is.Not.Null, $"Voice {i} AudioLowPassFilter missing.");
            }

            // Master=0.5, Effects=0.4 -> AudioListener.volume=0.5, EffectsVolumeDb=LinearGainToDecibels(0.4),
            // pool.CurrentEffectsGain=0.4 telemetry, and routed AudioSource.volume keeps pure Base * Occlusion (0.36f).
            AudioMixer masterMixer = AudioSettingsApplier.LoadMasterMixer();
            Assert.That(masterMixer, Is.Not.Null, "ZSE_MasterMixer must load via AudioSettingsApplier.LoadMasterMixer().");

            GameSettingsState settings = GameSettingsState.CreateDefault();
            settings.Audio.MasterVolume = 0.5f;
            settings.Audio.EffectsVolume = 0.4f;
            settings.Audio.Muted = false;
            AudioSettingsApplier.Apply(settings, isApplicationFocused: true);
            audio.ApplyAudioSettings(settings);

            Assert.That(AudioListener.volume, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(pool.CurrentEffectsGain, Is.EqualTo(0.4f).Within(0.001f));
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.EffectsVolumeParam, out float effectsDb), Is.True);
            Assert.That(effectsDb, Is.EqualTo(AudioMixerRoutingRules.LinearGainToDecibels(0.4f)).Within(0.15f));

            bool played = audio.PlayWorldZombieVocal(
                entityId: 700,
                archetype: EnemyArchetype.Walker,
                kind: ZombieVocalKind.Idle,
                worldPos: listenerGo.transform.position + (Vector3.forward * 4f),
                isNight: false);
            Assert.That(played, Is.True);
            AudioSource activeVoice = pool.GetVoiceSource(0);
            Assert.That(activeVoice.outputAudioMixerGroup, Is.Not.Null,
                "Spatial pool voice must route to the Effects AudioMixerGroup.");
            Assert.That(activeVoice.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.EffectsGroupName));
            Assert.That(activeVoice.volume, Is.EqualTo(0.36f).Within(0.005f),
                "Routed spatial voice volume must equal pure Base * Occlusion (no Effects or Master double-scaling).");

            // Muted=true -> AudioListener.volume=0, pool.CurrentEffectsGain=0, and EffectsVolumeDb=-80 dB.
            settings.Audio.Muted = true;
            AudioSettingsApplier.Apply(settings, isApplicationFocused: true);
            audio.ApplyAudioSettings(settings);

            Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.001f));
            Assert.That(pool.CurrentEffectsGain, Is.EqualTo(0f).Within(0.001f));
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.EffectsVolumeParam, out float mutedEffectsDb), Is.True);
            Assert.That(mutedEffectsDb, Is.EqualTo(AudioMixerRoutingRules.MinDecibels).Within(0.15f));
            Assert.That(activeVoice.volume, Is.EqualTo(0.36f).Within(0.005f),
                "Routed spatial voice volume must remain unscaled while Master and EffectsVolumeDb mute the output.");

            // Managed sibling pool must be cleaned up when ZseProceduralAudio is destroyed.
            GameObject poolGo = pool.gameObject;
            UnityEngine.Object.Destroy(audio.gameObject);
            yield return null;
            Assert.That(poolGo == null, Is.True, "ZseSpatialAudioPool sibling must be destroyed alongside ZseProceduralAudio.");
        }

        [UnityTest]
        public IEnumerator WallOcclusion_AttenuatesCutoffAndGainForZeroOneAndTwoWalls_AndIgnoresTriggersAndActors()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out GameObject listenerGo);
            yield return null;

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            Vector3 listenerPos = listenerGo.transform.position;
            Vector3 soundPos = new Vector3(0f, 1.5f, 10f);
            Physics.SyncTransforms();

            // 0 walls (clear LOS)
            Assert.That(pool.CountOcclusionHits(listenerPos, soundPos, null), Is.EqualTo(0));
            Assert.That(audio.PlayWorldZombieVocal(1001, EnemyArchetype.Walker, ZombieVocalKind.Aggro, soundPos, false), Is.True);
            Assert.That(pool.LastOcclusionHitCount, Is.EqualTo(0));
            Assert.That(pool.LastOcclusionCutoffHz, Is.EqualTo(22000f).Within(1f));
            Assert.That(pool.LastOcclusionVolumeFactor, Is.EqualTo(1.0f).Within(0.001f));

            // 1 solid wall
            GameObject wall1 = CreateSolidBox("Wall_One", new Vector3(0f, 1.5f, 4f), new Vector3(4f, 4f, 0.5f));
            Physics.SyncTransforms();
            Assert.That(pool.CountOcclusionHits(listenerPos, soundPos, null), Is.EqualTo(1));
            Assert.That(audio.PlayWorldZombieVocal(1002, EnemyArchetype.Walker, ZombieVocalKind.Aggro, soundPos, false), Is.True);
            Assert.That(pool.LastOcclusionHitCount, Is.EqualTo(1));
            Assert.That(pool.LastOcclusionCutoffHz, Is.EqualTo(1650f).Within(1f));
            Assert.That(pool.LastOcclusionVolumeFactor, Is.EqualTo(0.58f).Within(0.001f));

            // 2 separated solid walls
            GameObject wall2 = CreateSolidBox("Wall_Two", new Vector3(0f, 1.5f, 7f), new Vector3(4f, 4f, 0.5f));
            Physics.SyncTransforms();
            Assert.That(pool.CountOcclusionHits(listenerPos, soundPos, null), Is.EqualTo(2));
            Assert.That(audio.PlayWorldZombieVocal(1003, EnemyArchetype.Walker, ZombieVocalKind.Aggro, soundPos, false), Is.True);
            Assert.That(pool.LastOcclusionHitCount, Is.EqualTo(2));
            Assert.That(pool.LastOcclusionCutoffHz, Is.EqualTo(950f).Within(1f));
            Assert.That(pool.LastOcclusionVolumeFactor, Is.EqualTo(0.38f).Within(0.001f));

            // Remove solid walls, place trigger + ZombieEnemyController + RaiderEnemyController in the LOS -> still 0 hits.
            wall1.SetActive(false);
            wall2.SetActive(false);
            CreateSolidBox("Trigger_Zone", new Vector3(0f, 1.5f, 3f), new Vector3(4f, 4f, 0.5f), isTrigger: true);

            var zombieActorGo = new GameObject("OcclusionIgnore_Zombie");
            zombieActorGo.SetActive(false);
            zombieActorGo.transform.position = new Vector3(0f, 0.5f, 5f);
            zombieActorGo.AddComponent<NavMeshAgent>().enabled = false;
            zombieActorGo.AddComponent<ZombieEnemyController>();
            BoxCollider zombieBlockCol = zombieActorGo.AddComponent<BoxCollider>();
            zombieBlockCol.center = new Vector3(0f, 1.0f, 0f);
            zombieBlockCol.size = new Vector3(2f, 4f, 0.8f);
            zombieActorGo.SetActive(true);
            _tempObjects.Add(zombieActorGo);

            var raiderActorGo = new GameObject("OcclusionIgnore_Raider");
            raiderActorGo.SetActive(false);
            raiderActorGo.transform.position = new Vector3(0f, 0.5f, 7f);
            var flashlightAnchor = new GameObject("Anchor_Flashlight");
            flashlightAnchor.transform.SetParent(raiderActorGo.transform, false);
            raiderActorGo.AddComponent<NavMeshAgent>().enabled = false;
            raiderActorGo.AddComponent<RaiderEnemyController>();
            BoxCollider raiderBlockCol = raiderActorGo.AddComponent<BoxCollider>();
            raiderBlockCol.center = new Vector3(0f, 1.0f, 0f);
            raiderBlockCol.size = new Vector3(2f, 4f, 0.8f);
            raiderActorGo.SetActive(true);
            _tempObjects.Add(raiderActorGo);

            yield return null;
            Physics.SyncTransforms();

            Assert.That(pool.CountOcclusionHits(listenerPos, soundPos, null), Is.EqualTo(0),
                "Triggers, ZombieEnemyController, and RaiderEnemyController must never occlude spatial audio.");
            Assert.That(audio.PlayWorldZombieVocal(1004, EnemyArchetype.Walker, ZombieVocalKind.Aggro, soundPos, false), Is.True);
            Assert.That(pool.LastOcclusionHitCount, Is.EqualTo(0));
            Assert.That(pool.LastOcclusionCutoffHz, Is.EqualTo(22000f).Within(1f));
            Assert.That(pool.LastOcclusionVolumeFactor, Is.EqualTo(1.0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ClipLibrary_CoversAllSixArchetypesAndFourSurfaces_WithDistinctBanks()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            ZseAudioClipLibrary library = audio.AudioClipLibrary;
            Assert.That(library.ExpectedClipCount, Is.EqualTo(177));
            Assert.That(library.LoadedClipCount, Is.EqualTo(177));
            Assert.That(library.HasAnyLoadedClips, Is.True);

            EnemyArchetype[] archetypes = (EnemyArchetype[])Enum.GetValues(typeof(EnemyArchetype));
            ZombieVocalKind[] vocalKinds = (ZombieVocalKind[])Enum.GetValues(typeof(ZombieVocalKind));
            Assert.That(archetypes.Length, Is.EqualTo(6));

            for (int a = 0; a < archetypes.Length; a++)
            {
                for (int k = 0; k < vocalKinds.Length; k++)
                {
                    AudioClip[] clips = library.GetZombieVocalClips(archetypes[a], vocalKinds[k]);
                    Assert.That(clips, Is.Not.Null.And.Not.Empty,
                        $"Missing vocal bank for {archetypes[a]} / {vocalKinds[k]}.");
                    for (int c = 0; c < clips.Length; c++)
                    {
                        Assert.That(clips[c], Is.Not.Null);
                        Assert.That(clips[c].length, Is.GreaterThan(0.05f));
                    }
                }
            }

            CombatSurfaceType[] surfaces =
            {
                CombatSurfaceType.ConcreteAsphalt,
                CombatSurfaceType.Wood,
                CombatSurfaceType.DirtFoliage,
                CombatSurfaceType.Metal
            };
            FootstepGaitProfile[] profiles = (FootstepGaitProfile[])Enum.GetValues(typeof(FootstepGaitProfile));
            for (int s = 0; s < surfaces.Length; s++)
            {
                for (int p = 0; p < profiles.Length; p++)
                {
                    AudioClip[] clips = library.GetFootstepClips(surfaces[s], profiles[p]);
                    Assert.That(clips, Is.Not.Null.And.Not.Empty,
                        $"Missing footstep bank for {surfaces[s]} / {profiles[p]}.");
                    for (int c = 0; c < clips.Length; c++)
                    {
                        Assert.That(clips[c], Is.Not.Null);
                        Assert.That(clips[c].length, Is.GreaterThan(0.05f));
                    }
                }

                AssertAllNamesStartWith(library.GetFootstepClips(surfaces[s], FootstepGaitProfile.CrawlerScrape), "crawl_scrape_");
                AssertAllNamesStartWith(library.GetFootstepClips(surfaces[s], FootstepGaitProfile.BruiserStomp), "heavy_stomp_");
                AssertAllNamesStartWith(library.GetFootstepClips(surfaces[s], FootstepGaitProfile.WalkerShuffle), "shuffle_");
            }

            AssertAllNamesStartWith(library.GetZombieVocalClips(EnemyArchetype.Howler, ZombieVocalKind.HowlerScream), "scream_");
            AssertAllNamesStartWith(library.GetZombieVocalClips(EnemyArchetype.Bruiser, ZombieVocalKind.BruiserRoar), "charge_roar_");

            AudioClip[] riotIdle = library.GetZombieVocalClips(EnemyArchetype.Riot, ZombieVocalKind.Idle);
            AudioClip[] walkerIdle = library.GetZombieVocalClips(EnemyArchetype.Walker, ZombieVocalKind.Idle);
            Assert.That(riotIdle[0], Is.Not.EqualTo(walkerIdle[0]), "Riot idle vocals must use a distinct bank from Walker.");
            Assert.That(library.RiotGearRattleClips.Length, Is.EqualTo(3));
            Assert.That(library.BodyFallClips.Length, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator HordeOf18Zombies_NeverExceedsVoiceCaps_AndRespectsOcclusion()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            CreateSolidBox("Horde_Wall", new Vector3(0f, 1.5f, 6f), new Vector3(8f, 4f, 0.5f));
            Physics.SyncTransforms();

            Vector3 hordePos = new Vector3(0f, 1.5f, 10f);
            for (int i = 0; i < 18; i++)
            {
                EnemyArchetype archetype = (EnemyArchetype)(i % 6);
                audio.PlayWorldZombieVocal(2000 + i, archetype, ZombieVocalKind.Aggro, hordePos, isNight: false);
                audio.PlayWorldFootstep3D(
                    entityId: 2000 + i,
                    profile: FootstepGaitProfile.WalkerShuffle,
                    surface: CombatSurfaceType.ConcreteAsphalt,
                    worldPos: hordePos,
                    isCharging: false,
                    isLeftFoot: (i % 2) == 0);

                Assert.That(pool.ActiveVocalVoiceCount, Is.LessThanOrEqualTo(4),
                    $"Vocal voice cap exceeded at zombie index {i}.");
                Assert.That(pool.ActiveFootstepVoiceCount, Is.LessThanOrEqualTo(8),
                    $"Footstep voice cap exceeded at zombie index {i}.");
            }

            Assert.That(pool.ActiveVocalVoiceCount, Is.EqualTo(4));
            Assert.That(pool.ActiveFootstepVoiceCount, Is.EqualTo(8));
            Assert.That(pool.LastOcclusionHitCount, Is.EqualTo(1));
            Assert.That(pool.LastOcclusionCutoffHz, Is.EqualTo(1650f).Within(1f));
            Assert.That(pool.LastOcclusionVolumeFactor, Is.EqualTo(0.58f).Within(0.001f));

            // Higher-priority HowlerScream must displace an active low-priority Idle voice.
            pool.StopAll();
            audio.AudioDirector.Reset();

            AudioClip[] idleClips = audio.AudioClipLibrary.GetZombieVocalClips(EnemyArchetype.Walker, ZombieVocalKind.Idle);
            double nowSec = Time.timeAsDouble;
            for (int i = 0; i < 4; i++)
            {
                double staggeredTime = nowSec - ((3 - i) * 2.0);
                VocalPlayDecision idleDecision = audio.AudioDirector.TryAcquireVocal(
                    entityId: 3000 + i,
                    archetype: EnemyArchetype.Walker,
                    kind: ZombieVocalKind.Idle,
                    distanceMeters: 10f,
                    isNight: false,
                    nowSec: staggeredTime,
                    variantCount: idleClips.Length,
                    estimatedDurationSec: 20f);
                Assert.That(idleDecision.Allowed, Is.True, $"Expected staggered Idle slot {i} to acquire.");
                bool started = pool.PlayVocal(
                    idleDecision.VoiceSlot,
                    3000 + i,
                    idleClips[idleDecision.VariantIndex],
                    hordePos,
                    0.36f,
                    idleDecision.Pitch,
                    idleDecision.MaxDistance,
                    nowSec,
                    20f);
                Assert.That(started, Is.True);
            }

            Assert.That(pool.ActiveVocalVoiceCount, Is.EqualTo(4));
            Assert.That(audio.PlayWorldZombieVocal(9999, EnemyArchetype.Howler, ZombieVocalKind.HowlerScream, hordePos, false), Is.True,
                "HowlerScream (Signature) must displace an active Idle (Ambient) voice.");
            Assert.That(pool.ActiveVocalVoiceCount, Is.EqualTo(4));
            Assert.That(pool.LastPlayedZombieClipName, Does.StartWith("scream_"));

            bool foundScreamInPool = false;
            for (int i = 0; i < ZseSpatialAudioPool.VocalSlotCount; i++)
            {
                AudioSource src = pool.GetVoiceSource(ZseSpatialAudioPool.VocalSlotStart + i);
                if (src != null && src.clip != null && src.clip.name.StartsWith("scream_", StringComparison.Ordinal))
                {
                    foundScreamInPool = true;
                    break;
                }
            }

            Assert.That(foundScreamInPool, Is.True, "Displacing HowlerScream clip must occupy one of the 4 vocal slots.");
        }

        [UnityTest]
        public IEnumerator FourSurfaceProbes_SwitchFootstepClipBank_ForPlayerAndWorldFootsteps()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out GameObject listenerGo);
            yield return null;

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            var surfaces = new[]
            {
                new { Name = "Surface_Asphalt", X = 0f, Expected = CombatSurfaceType.ConcreteAsphalt },
                new { Name = "Surface_Wood_Plank", X = 20f, Expected = CombatSurfaceType.Wood },
                new { Name = "Surface_Dirt_Grass", X = 40f, Expected = CombatSurfaceType.DirtFoliage },
                new { Name = "Surface_Metal_Steel", X = 60f, Expected = CombatSurfaceType.Metal }
            };

            for (int i = 0; i < surfaces.Length; i++)
            {
                CreateSolidBox(surfaces[i].Name, new Vector3(surfaces[i].X, -0.5f, 0f), new Vector3(8f, 1f, 8f));
            }

            Physics.SyncTransforms();

            var probe = new GroundSurfaceProbe();
            var distinctClips = new HashSet<AudioClip>();

            for (int i = 0; i < surfaces.Length; i++)
            {
                Vector3 footPos = new Vector3(surfaces[i].X, 0.1f, 0f);
                listenerGo.transform.position = new Vector3(surfaces[i].X, 1.5f, 0f);
                pool.StopAll();

                CombatSurfaceType immediateSurface = GroundSurfaceProbe.SampleSurfaceImmediate(footPos, null);
                Assert.That(immediateSurface, Is.EqualTo(surfaces[i].Expected),
                    $"SampleSurfaceImmediate failed on '{surfaces[i].Name}'.");

                CombatSurfaceType cachedSurface = probe.SampleSurface(footPos, null, Time.timeAsDouble + (i * 1.0));
                Assert.That(cachedSurface, Is.EqualTo(surfaces[i].Expected),
                    $"GroundSurfaceProbe.SampleSurface failed on '{surfaces[i].Name}'.");

                audio.PlayWorldFootstep(footPos, isSprinting: false);

                Assert.That(pool.LastPlayedSurfaceType, Is.EqualTo(surfaces[i].Expected));
                Assert.That(pool.LastPlayedFootstepClipName, Does.StartWith("boot_walk_"));
                Assert.That(audio.LastPlayedClipName, Does.StartWith("ZSE_Footstep_"),
                    "ZseProceduralAudio.LastPlayedClipName must preserve legacy ZSE_Footstep_* telemetry.");

                AudioClip[] expectedBank = audio.AudioClipLibrary.GetFootstepClips(surfaces[i].Expected, FootstepGaitProfile.PlayerWalk);
                AudioClip activeClip = null;
                for (int s = 0; s < ZseSpatialAudioPool.FootstepSlotCount; s++)
                {
                    AudioSource src = pool.GetVoiceSource(ZseSpatialAudioPool.FootstepSlotStart + s);
                    if (src != null && src.clip != null)
                    {
                        activeClip = src.clip;
                        break;
                    }
                }

                Assert.That(activeClip, Is.Not.Null, $"Expected active footstep clip for {surfaces[i].Expected}.");
                Assert.That(expectedBank, Has.Member(activeClip),
                    $"Played clip '{activeClip.name}' does not belong to bank {surfaces[i].Expected}/PlayerWalk.");
                distinctClips.Add(activeClip);
            }

            Assert.That(distinctClips.Count, Is.EqualTo(4), "Each of the 4 surfaces must select a distinct AudioClip bank.");
        }

        [UnityTest]
        public IEnumerator ZombieAndRaider_FootstepsAndReplicaEvents_BehaveCorrectly()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            CreateSolidBox("Surface_Asphalt", new Vector3(0f, -0.5f, 4f), new Vector3(24f, 1f, 24f));
            Physics.SyncTransforms();
            yield return null;

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;

            // --- Part A: ZombieEnemyController client replica footsteps & event kinds ---
            var zombieGo = new GameObject("Test_ZombieReplica");
            zombieGo.SetActive(false);
            zombieGo.transform.position = new Vector3(0f, 0f, 4f);
            zombieGo.AddComponent<NavMeshAgent>().enabled = false;
            ZombieEnemyController zombie = zombieGo.AddComponent<ZombieEnemyController>();
            zombieGo.SetActive(true);
            _tempObjects.Add(zombieGo);
            yield return null;

            zombie.ConfigureAsClientReplica(501, EnemyArchetype.Walker);
            Assert.That(zombie.IsAuthority, Is.False);
            Assert.That(zombie.IsClientReplicaOnly, Is.True);

            // Stillness -> 0 footsteps
            pool.StopAll();
            audio.AudioDirector.Reset();
            zombie.ApplyClientReplicatedState(new Vector3(0f, 0f, 4f), 0f, moveSpeed: 0f, isChasing: false, isDead: false, eventSeq: 0, eventKind: 0);
            for (int f = 0; f < 10; f++)
            {
                yield return null;
            }

            Assert.That(pool.ActiveFootstepVoiceCount, Is.EqualTo(0));
            Assert.That(pool.LastPlayedFootstepClipName, Is.Empty);

            // Movement -> emits footsteps
            zombie.ApplyClientReplicatedState(new Vector3(0f, 0f, 4f), 0f, moveSpeed: 3.5f, isChasing: true, isDead: false, eventSeq: 0, eventKind: 0);
            float deadline = Time.realtimeSinceStartup + 2.5f;
            while (string.IsNullOrEmpty(pool.LastPlayedFootstepClipName) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(pool.LastPlayedFootstepClipName, Does.StartWith("shuffle_"),
                "Moving Walker replica must emit shuffle_* footsteps.");

            // Death -> 0 footsteps
            zombie.ApplyClientReplicatedState(new Vector3(0f, 0f, 4f), 0f, moveSpeed: 3.5f, isChasing: false, isDead: true, eventSeq: 1, eventKind: 0);
            Assert.That(zombie.IsAlive, Is.False);
            pool.StopAll();
            audio.AudioDirector.Reset();
            for (int f = 0; f < 15; f++)
            {
                yield return null;
            }

            Assert.That(pool.ActiveFootstepVoiceCount, Is.EqualTo(0));
            AssertAllFootstepSourcesClear(pool);

            // Revive (same eventSeq=1 so no spurious event fires) and verify EventKinds 1, 2, 4, 5, 6, 7, 8
            zombie.ApplyClientReplicatedState(new Vector3(0f, 0f, 4f), 0f, moveSpeed: 0f, isChasing: false, isDead: false, eventSeq: 1, eventKind: 0);
            Assert.That(zombie.IsAlive, Is.True);

            var events = new[]
            {
                new { Seq = (byte)2, Kind = (byte)1, Prefix = "attack_" },
                new { Seq = (byte)3, Kind = (byte)2, Prefix = "pain_" },
                new { Seq = (byte)4, Kind = (byte)4, Prefix = "aggro_" },
                new { Seq = (byte)5, Kind = (byte)5, Prefix = "scream_" },
                new { Seq = (byte)6, Kind = (byte)6, Prefix = "charge_roar_" },
                new { Seq = (byte)7, Kind = (byte)7, Prefix = "door_knock_" },
                new { Seq = (byte)8, Kind = (byte)8, Prefix = "sleeper_wake_" }
            };

            for (int i = 0; i < events.Length; i++)
            {
                pool.StopAll();
                audio.AudioDirector.Reset();
                zombie.ApplyClientReplicatedState(
                    new Vector3(0f, 0f, 4f),
                    0f,
                    moveSpeed: 0f,
                    isChasing: false,
                    isDead: false,
                    eventSeq: events[i].Seq,
                    eventKind: events[i].Kind);

                Assert.That(pool.ActiveVocalVoiceCount, Is.EqualTo(1),
                    $"Replica eventKind={events[i].Kind} must trigger a 3D vocal voice.");
                Assert.That(pool.LastPlayedZombieClipName, Does.StartWith(events[i].Prefix),
                    $"Replica eventKind={events[i].Kind} must play prefix '{events[i].Prefix}'.");
            }

            // --- Part B: Lethal headshot kill suppresses Pain and plays Death ---
            var killZombieGo = new GameObject("Test_ZombieHeadshotKill");
            killZombieGo.SetActive(false);
            killZombieGo.transform.position = new Vector3(2f, 0f, 4f);
            killZombieGo.AddComponent<NavMeshAgent>().enabled = false;
            ZombieEnemyController killZombie = killZombieGo.AddComponent<ZombieEnemyController>();
            killZombieGo.SetActive(true);
            _tempObjects.Add(killZombieGo);
            yield return null;

            Assert.That(killZombie.IsAuthority, Is.True);
            Assert.That(killZombie.IsAlive, Is.True);
            pool.StopAll();
            audio.AudioDirector.Reset();

            bool killed = killZombie.ApplyHostDamage(9999, killZombie.HeadWorldPosition, Vector3.forward, 0.5f, CombatHitZone.Head);
            Assert.That(killed, Is.True);
            Assert.That(killZombie.IsAlive, Is.False);
            Assert.That(pool.LastPlayedZombieClipName, Does.StartWith("death_"),
                "Instant lethal headshot must play Death vocal directly and suppress Pain.");

            for (int i = 0; i < ZseSpatialAudioPool.VocalSlotCount; i++)
            {
                AudioSource src = pool.GetVoiceSource(ZseSpatialAudioPool.VocalSlotStart + i);
                if (src != null && src.clip != null)
                {
                    Assert.That(src.clip.name.StartsWith("pain_", StringComparison.Ordinal), Is.False,
                        "Instant lethal headshot must never trigger a Pain vocal.");
                }
            }

            // --- Part C: RaiderEnemyController client replica footsteps, stillness, and death silence ---
            var clientNmGo = new GameObject("Test_RaiderAudio_ClientNm");
            _tempObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", 7819);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.SetSingleton();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            _startedNetworkManager = true;
            Assert.That(clientNm.StartClient(), Is.True);
            yield return null;

            var raiderGo = new GameObject("Test_RaiderReplica");
            raiderGo.SetActive(false);
            raiderGo.transform.position = new Vector3(-2f, 0f, 5f);
            var flashlightAnchor = new GameObject("Anchor_Flashlight");
            flashlightAnchor.transform.SetParent(raiderGo.transform, false);
            raiderGo.AddComponent<NavMeshAgent>().enabled = false;
            RaiderEnemyController raider = raiderGo.AddComponent<RaiderEnemyController>();
            raiderGo.SetActive(true);
            _tempObjects.Add(raiderGo);
            yield return null;

            Assert.That(raider.IsAuthority, Is.False);

            // Stillness -> 0 footsteps
            pool.StopAll();
            audio.AudioDirector.Reset();
            raider.ApplyClientReplicatedState(
                RaiderCombatStyle.FirearmLoud,
                new Vector3(-2f, 0f, 5f),
                0f,
                moveSpeed: 0f,
                isAiming: false,
                isDead: false,
                eventSeq: 0,
                eventKind: 0);
            for (int f = 0; f < 10; f++)
            {
                yield return null;
            }

            Assert.That(pool.ActiveFootstepVoiceCount, Is.EqualTo(0));
            AssertAllFootstepSourcesClear(pool);

            // Moving (> 0.25 m/s) -> RaiderBoot footsteps (boot_walk_*)
            raider.ApplyClientReplicatedState(
                RaiderCombatStyle.FirearmLoud,
                new Vector3(-2f, 0f, 5f),
                0f,
                moveSpeed: 3.5f,
                isAiming: false,
                isDead: false,
                eventSeq: 0,
                eventKind: 0);
            deadline = Time.realtimeSinceStartup + 2.5f;
            while (pool.ActiveFootstepVoiceCount == 0 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(pool.ActiveFootstepVoiceCount, Is.GreaterThan(0),
                "Moving Raider client replica must emit RaiderBoot footsteps.");
            Assert.That(pool.LastPlayedFootstepClipName, Does.StartWith("boot_walk_"));
            Assert.That(pool.LastPlayedSurfaceType, Is.EqualTo(CombatSurfaceType.ConcreteAsphalt));

            // Dead -> 0 footsteps even with non-zero moveSpeed
            raider.ApplyClientReplicatedState(
                RaiderCombatStyle.FirearmLoud,
                new Vector3(-2f, 0f, 5f),
                0f,
                moveSpeed: 3.5f,
                isAiming: false,
                isDead: true,
                eventSeq: 1,
                eventKind: 0);
            Assert.That(raider.IsAlive, Is.False);
            pool.StopAll();
            audio.AudioDirector.Reset();
            for (int f = 0; f < 15; f++)
            {
                yield return null;
            }

            Assert.That(pool.ActiveFootstepVoiceCount, Is.EqualTo(0));
            AssertAllFootstepSourcesClear(pool);
        }

        private static void AssertAllNamesStartWith(AudioClip[] clips, string prefix)
        {
            Assert.That(clips, Is.Not.Null.And.Not.Empty, $"Expected non-empty clip bank for prefix '{prefix}'.");
            for (int i = 0; i < clips.Length; i++)
            {
                Assert.That(clips[i], Is.Not.Null);
                Assert.That(clips[i].name, Does.StartWith(prefix),
                    $"Clip '{clips[i].name}' must start with '{prefix}'.");
            }
        }

        private static void AssertAllFootstepSourcesClear(ZseSpatialAudioPool pool)
        {
            for (int i = 0; i < ZseSpatialAudioPool.FootstepSlotCount; i++)
            {
                AudioSource src = pool.GetVoiceSource(ZseSpatialAudioPool.FootstepSlotStart + i);
                if (src != null)
                {
                    Assert.That(src.clip, Is.Null, $"Footstep slot {i} should remain silent.");
                }
            }
        }
    }
}
