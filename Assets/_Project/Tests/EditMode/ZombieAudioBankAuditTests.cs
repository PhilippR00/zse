using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
#endif

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode audit for zombie_audio.json parity (runs in both Tests.Headless and Unity EditMode)
    /// and Unity asset/importer/clip-library validation of the 177-clip WAV bank.
    /// UnityEngine/UnityEditor references are guarded by UNITY_EDITOR because Tests.Headless compiles
    /// EditMode sources without UnityEngine; ZSE.Game.Runtime is accessed via reflection because
    /// ZSE.Tests.EditMode.asmdef intentionally does not reference ZSE.Game.Runtime directly.
    /// </summary>
    [TestFixture]
    public sealed class ZombieAudioBankAuditTests
    {
        private const int ExpectedTotalWavCount = 177;
        private const float ExpectedVorbisQuality = 0.65f;
        private const float ShortClipLoadTypeThresholdSec = 0.601f;
        private const float MinValidClipLengthSec = 0.05f;
        private const long MaxEstimatedCompressedBytes = 6L * 1024L * 1024L;

        private static string FindZombieAudioJsonPath()
        {
            string[] seeds =
            {
                TestContext.CurrentContext.TestDirectory,
                Directory.GetCurrentDirectory()
            };

            for (int s = 0; s < seeds.Length; s++)
            {
                string dir = seeds[s];
                for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
                {
                    string candidate = Path.Combine(dir, "Assets", "_Project", "Data", "zombie_audio.json");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }

                    dir = Path.GetDirectoryName(dir);
                }
            }

            Assert.Fail("Could not locate Assets/_Project/Data/zombie_audio.json.");
            return string.Empty;
        }

        [Test]
        public void ZombieAudioJson_ExistsParsesCleanly_AndMatchesDefaultConfig()
        {
            string path = FindZombieAudioJsonPath();
            Assert.That(File.Exists(path), Is.True, $"Missing config file at '{path}'.");

            string json = File.ReadAllText(path);
            ZombieAudioConfig parsed = ZombieAudioDirector.ParseConfigJson(json);
            ZombieAudioConfig defaults = ZombieAudioConfig.Default();

            // Voice caps, anti-chorus stagger, night scaling, displacement, L/R micro-variation
            Assert.That(parsed.MaxConcurrentVocals, Is.EqualTo(4));
            Assert.That(parsed.MaxConcurrentFootsteps, Is.EqualTo(8));
            Assert.That(parsed.MaxConcurrentVocals, Is.EqualTo(defaults.MaxConcurrentVocals));
            Assert.That(parsed.MaxConcurrentFootsteps, Is.EqualTo(defaults.MaxConcurrentFootsteps));
            Assert.That(parsed.GlobalIdleStaggerSec, Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(parsed.GlobalChaseStaggerSec, Is.EqualTo(0.55f).Within(0.0001f));
            Assert.That(parsed.NightCooldownMultiplier, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(parsed.GlobalIdleStaggerSec, Is.EqualTo(defaults.GlobalIdleStaggerSec).Within(0.0001f));
            Assert.That(parsed.GlobalChaseStaggerSec, Is.EqualTo(defaults.GlobalChaseStaggerSec).Within(0.0001f));
            Assert.That(parsed.NightCooldownMultiplier, Is.EqualTo(defaults.NightCooldownMultiplier).Within(0.0001f));
            Assert.That(parsed.CombatDisplacementMarginMeters, Is.EqualTo(defaults.CombatDisplacementMarginMeters).Within(0.0001f));

            Assert.That(parsed.LrLeftGain, Is.EqualTo(defaults.LrLeftGain).Within(0.0001f));
            Assert.That(parsed.LrRightGain, Is.EqualTo(defaults.LrRightGain).Within(0.0001f));
            Assert.That(parsed.LrLeftPitch, Is.EqualTo(defaults.LrLeftPitch).Within(0.0001f));
            Assert.That(parsed.LrRightPitch, Is.EqualTo(defaults.LrRightPitch).Within(0.0001f));

            // Cooldowns
            Assert.That(parsed.IdleCooldownMinSec, Is.EqualTo(defaults.IdleCooldownMinSec).Within(0.0001f));
            Assert.That(parsed.IdleCooldownMaxSec, Is.EqualTo(defaults.IdleCooldownMaxSec).Within(0.0001f));
            Assert.That(parsed.ChaseCooldownMinSec, Is.EqualTo(defaults.ChaseCooldownMinSec).Within(0.0001f));
            Assert.That(parsed.ChaseCooldownMaxSec, Is.EqualTo(defaults.ChaseCooldownMaxSec).Within(0.0001f));
            Assert.That(parsed.FeederCooldownMinSec, Is.EqualTo(defaults.FeederCooldownMinSec).Within(0.0001f));
            Assert.That(parsed.FeederCooldownMaxSec, Is.EqualTo(defaults.FeederCooldownMaxSec).Within(0.0001f));
            Assert.That(parsed.AggroCooldownSec, Is.EqualTo(defaults.AggroCooldownSec).Within(0.0001f));
            Assert.That(parsed.InvestigateCooldownSec, Is.EqualTo(defaults.InvestigateCooldownSec).Within(0.0001f));
            Assert.That(parsed.PainCooldownSec, Is.EqualTo(defaults.PainCooldownSec).Within(0.0001f));
            Assert.That(parsed.DoorKnockCooldownSec, Is.EqualTo(defaults.DoorKnockCooldownSec).Within(0.0001f));
            Assert.That(parsed.AttackCooldownSec, Is.EqualTo(defaults.AttackCooldownSec).Within(0.0001f));
            Assert.That(parsed.DeathCooldownSec, Is.EqualTo(defaults.DeathCooldownSec).Within(0.0001f));
            Assert.That(parsed.SleeperWakeCooldownSec, Is.EqualTo(defaults.SleeperWakeCooldownSec).Within(0.0001f));
            Assert.That(parsed.HowlerWindupCooldownSec, Is.EqualTo(defaults.HowlerWindupCooldownSec).Within(0.0001f));
            Assert.That(parsed.HowlerScreamCooldownSec, Is.EqualTo(defaults.HowlerScreamCooldownSec).Within(0.0001f));
            Assert.That(parsed.BruiserRoarCooldownSec, Is.EqualTo(defaults.BruiserRoarCooldownSec).Within(0.0001f));

            // Footstep max distances
            Assert.That(parsed.PlayerWalkMaxDistance, Is.EqualTo(defaults.PlayerWalkMaxDistance).Within(0.0001f));
            Assert.That(parsed.PlayerSprintMaxDistance, Is.EqualTo(defaults.PlayerSprintMaxDistance).Within(0.0001f));
            Assert.That(parsed.PlayerCrouchMaxDistance, Is.EqualTo(defaults.PlayerCrouchMaxDistance).Within(0.0001f));
            Assert.That(parsed.WalkerShuffleMaxDistance, Is.EqualTo(defaults.WalkerShuffleMaxDistance).Within(0.0001f));
            Assert.That(parsed.RunnerSprintMaxDistance, Is.EqualTo(defaults.RunnerSprintMaxDistance).Within(0.0001f));
            Assert.That(parsed.RiotBootMaxDistance, Is.EqualTo(defaults.RiotBootMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserStompMaxDistance, Is.EqualTo(defaults.BruiserStompMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserChargeRangeBonusMeters, Is.EqualTo(defaults.BruiserChargeRangeBonusMeters).Within(0.0001f));
            Assert.That(parsed.CrawlerScrapeMaxDistance, Is.EqualTo(defaults.CrawlerScrapeMaxDistance).Within(0.0001f));
            Assert.That(parsed.HowlerLightMaxDistance, Is.EqualTo(defaults.HowlerLightMaxDistance).Within(0.0001f));
            Assert.That(parsed.RaiderBootMaxDistance, Is.EqualTo(defaults.RaiderBootMaxDistance).Within(0.0001f));

            // Vocal max distances
            Assert.That(parsed.IdleVocalMaxDistance, Is.EqualTo(defaults.IdleVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.FeederVocalMaxDistance, Is.EqualTo(defaults.FeederVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.DoorKnockVocalMaxDistance, Is.EqualTo(defaults.DoorKnockVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.InvestigateVocalMaxDistance, Is.EqualTo(defaults.InvestigateVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.PainVocalMaxDistance, Is.EqualTo(defaults.PainVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.DeathVocalMaxDistance, Is.EqualTo(defaults.DeathVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.SleeperWakeVocalMaxDistance, Is.EqualTo(defaults.SleeperWakeVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.HowlerWindupVocalMaxDistance, Is.EqualTo(defaults.HowlerWindupVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.AggroVocalMaxDistance, Is.EqualTo(defaults.AggroVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.ChaseVocalMaxDistance, Is.EqualTo(defaults.ChaseVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.AttackVocalMaxDistance, Is.EqualTo(defaults.AttackVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.BruiserRoarVocalMaxDistance, Is.EqualTo(defaults.BruiserRoarVocalMaxDistance).Within(0.0001f));
            Assert.That(parsed.HowlerScreamVocalMaxDistance, Is.EqualTo(defaults.HowlerScreamVocalMaxDistance).Within(0.0001f));

            // Occlusion
            Assert.That(parsed.OcclusionOpenCutoffHz, Is.EqualTo(defaults.OcclusionOpenCutoffHz).Within(0.0001f));
            Assert.That(parsed.OcclusionOpenVolumeFactor, Is.EqualTo(defaults.OcclusionOpenVolumeFactor).Within(0.0001f));
            Assert.That(parsed.OcclusionSingleWallCutoffHz, Is.EqualTo(defaults.OcclusionSingleWallCutoffHz).Within(0.0001f));
            Assert.That(parsed.OcclusionSingleWallVolumeFactor, Is.EqualTo(defaults.OcclusionSingleWallVolumeFactor).Within(0.0001f));
            Assert.That(parsed.OcclusionMultiWallCutoffHz, Is.EqualTo(defaults.OcclusionMultiWallCutoffHz).Within(0.0001f));
            Assert.That(parsed.OcclusionMultiWallVolumeFactor, Is.EqualTo(defaults.OcclusionMultiWallVolumeFactor).Within(0.0001f));

            // Archetype pitch ranges
            Assert.That(parsed.WalkerPitchMin, Is.EqualTo(defaults.WalkerPitchMin).Within(0.0001f));
            Assert.That(parsed.WalkerPitchMax, Is.EqualTo(defaults.WalkerPitchMax).Within(0.0001f));
            Assert.That(parsed.RunnerPitchMin, Is.EqualTo(defaults.RunnerPitchMin).Within(0.0001f));
            Assert.That(parsed.RunnerPitchMax, Is.EqualTo(defaults.RunnerPitchMax).Within(0.0001f));
            Assert.That(parsed.HowlerPitchMin, Is.EqualTo(defaults.HowlerPitchMin).Within(0.0001f));
            Assert.That(parsed.HowlerPitchMax, Is.EqualTo(defaults.HowlerPitchMax).Within(0.0001f));
            Assert.That(parsed.RiotPitchMin, Is.EqualTo(defaults.RiotPitchMin).Within(0.0001f));
            Assert.That(parsed.RiotPitchMax, Is.EqualTo(defaults.RiotPitchMax).Within(0.0001f));
            Assert.That(parsed.CrawlerPitchMin, Is.EqualTo(defaults.CrawlerPitchMin).Within(0.0001f));
            Assert.That(parsed.CrawlerPitchMax, Is.EqualTo(defaults.CrawlerPitchMax).Within(0.0001f));
            Assert.That(parsed.BruiserPitchMin, Is.EqualTo(defaults.BruiserPitchMin).Within(0.0001f));
            Assert.That(parsed.BruiserPitchMax, Is.EqualTo(defaults.BruiserPitchMax).Within(0.0001f));
        }

#if UNITY_EDITOR
        private const string ZombiesAudioRoot = "Assets/_Project/Resources/Audio/Zombies";
        private const string FootstepsAudioRoot = "Assets/_Project/Resources/Audio/Footsteps";

        private static List<string> CollectAllBankWavAssetPaths()
        {
            var result = new List<string>(ExpectedTotalWavCount);
            CollectWavsInFolder(ZombiesAudioRoot, result);
            CollectWavsInFolder(FootstepsAudioRoot, result);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        private static void CollectWavsInFolder(string assetRoot, List<string> target)
        {
            string fullRoot = Path.GetFullPath(assetRoot);
            if (!Directory.Exists(fullRoot))
            {
                Assert.Fail($"Missing audio directory '{assetRoot}' ({fullRoot}).");
                return;
            }

            string projectRoot = Path.GetFullPath(".");
            if (!projectRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                projectRoot += Path.DirectorySeparatorChar;
            }

            string[] files = Directory.GetFiles(fullRoot, "*.wav", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string full = Path.GetFullPath(files[i]);
                Assert.That(full.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase), Is.True,
                    $"WAV path '{full}' is outside project root '{projectRoot}'.");
                string relative = full.Substring(projectRoot.Length).Replace('\\', '/');
                target.Add(relative);
            }
        }

        [Test]
        public void AudioBank_All177Wavs_HaveValidImporterSettingsCoverageAndLengths()
        {
            List<string> assetPaths = CollectAllBankWavAssetPaths();
            Assert.That(assetPaths.Count, Is.EqualTo(ExpectedTotalWavCount),
                $"Expected exactly {ExpectedTotalWavCount} WAV clips under Zombies/ and Footsteps/.");

            var folderCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < assetPaths.Count; i++)
            {
                string assetPath = assetPaths[i];
                string folderKey = Path.GetDirectoryName(assetPath).Replace('\\', '/');
                folderCounts.TryGetValue(folderKey, out int currentCount);
                folderCounts[folderKey] = currentCount + 1;

                AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                Assert.That(importer, Is.Not.Null, $"AudioImporter missing for '{assetPath}'.");
                Assert.That(importer.forceToMono, Is.True, $"{assetPath}: forceToMono must be true.");
                Assert.That(importer.loadInBackground, Is.True, $"{assetPath}: loadInBackground must be true.");

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis),
                    $"{assetPath}: compressionFormat must be Vorbis.");
                Assert.That(settings.quality, Is.EqualTo(ExpectedVorbisQuality).Within(0.001f),
                    $"{assetPath}: Vorbis quality must be {ExpectedVorbisQuality:F2}.");

                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                Assert.That(clip, Is.Not.Null, $"{assetPath}: failed to load AudioClip.");
                Assert.That(clip.length, Is.GreaterThan(MinValidClipLengthSec),
                    $"{assetPath}: clip.length ({clip.length:F3}s) must exceed {MinValidClipLengthSec:F2}s.");

                AudioClipLoadType expectedLoadType = clip.length <= ShortClipLoadTypeThresholdSec
                    ? AudioClipLoadType.DecompressOnLoad
                    : AudioClipLoadType.CompressedInMemory;
                Assert.That(settings.loadType, Is.EqualTo(expectedLoadType),
                    $"{assetPath}: clip.length={clip.length:F3}s expects loadType {expectedLoadType}.");
            }

            // All 6 zombie archetypes + ambient
            string[] zombieFolders = { "Walker", "Runner", "Howler", "Riot", "Crawler", "Bruiser", "Ambient" };
            for (int i = 0; i < zombieFolders.Length; i++)
            {
                string key = $"{ZombiesAudioRoot}/{zombieFolders[i]}";
                Assert.That(folderCounts.ContainsKey(key) && folderCounts[key] > 0, Is.True,
                    $"Missing WAV clips for zombie bank folder '{key}'.");
            }

            // All 4 surfaces (20 clips each: 5 gaits x 4 variants) + foley (6 clips)
            string[] surfaceFolders = { "ConcreteAsphalt", "Wood", "DirtFoliage", "Metal" };
            for (int i = 0; i < surfaceFolders.Length; i++)
            {
                string key = $"{FootstepsAudioRoot}/{surfaceFolders[i]}";
                Assert.That(folderCounts.ContainsKey(key) && folderCounts[key] == 20, Is.True,
                    $"Expected 20 WAV clips in footstep surface folder '{key}'.");
            }

            string foleyKey = $"{FootstepsAudioRoot}/Foley";
            Assert.That(folderCounts.ContainsKey(foleyKey) && folderCounts[foleyKey] == 6, Is.True,
                $"Expected 6 WAV clips in foley folder '{foleyKey}'.");
        }

        [Test]
        public void ClipLibrary_LoadsAll177Clips_AcrossAllArchetypesAndSurfaces_WithoutNulls()
        {
            Type libType = Type.GetType("ZSE.Game.Runtime.ZseAudioClipLibrary, ZSE.Game.Runtime");
            Assert.That(libType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ZseAudioClipLibrary.");

            object library = Activator.CreateInstance(libType);
            Assert.That(library, Is.Not.Null);

            MethodInfo ensureLoaded = libType.GetMethod("EnsureLoaded", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getVocals = libType.GetMethod("GetZombieVocalClips", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getFootsteps = libType.GetMethod("GetFootstepClips", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo expectedProp = libType.GetProperty("ExpectedClipCount", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo loadedProp = libType.GetProperty("LoadedClipCount", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo hasAnyProp = libType.GetProperty("HasAnyLoadedClips", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo riotRattleProp = libType.GetProperty("RiotGearRattleClips", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo bodyFallProp = libType.GetProperty("BodyFallClips", BindingFlags.Public | BindingFlags.Instance);

            Assert.That(ensureLoaded, Is.Not.Null);
            Assert.That(getVocals, Is.Not.Null);
            Assert.That(getFootsteps, Is.Not.Null);
            Assert.That(expectedProp, Is.Not.Null);
            Assert.That(loadedProp, Is.Not.Null);
            Assert.That(hasAnyProp, Is.Not.Null);
            Assert.That(riotRattleProp, Is.Not.Null);
            Assert.That(bodyFallProp, Is.Not.Null);

            ensureLoaded.Invoke(library, null);

            Assert.That((int)expectedProp.GetValue(library), Is.EqualTo(ExpectedTotalWavCount));
            Assert.That((int)loadedProp.GetValue(library), Is.EqualTo(ExpectedTotalWavCount));
            Assert.That((bool)hasAnyProp.GetValue(library), Is.True);

            EnemyArchetype[] archetypes = (EnemyArchetype[])Enum.GetValues(typeof(EnemyArchetype));
            ZombieVocalKind[] vocalKinds = (ZombieVocalKind[])Enum.GetValues(typeof(ZombieVocalKind));
            for (int a = 0; a < archetypes.Length; a++)
            {
                for (int k = 0; k < vocalKinds.Length; k++)
                {
                    AudioClip[] clips = getVocals.Invoke(library, new object[] { archetypes[a], vocalKinds[k] }) as AudioClip[];
                    Assert.That(clips, Is.Not.Null.And.Not.Empty,
                        $"Empty vocal bank for {archetypes[a]} / {vocalKinds[k]}.");
                    for (int c = 0; c < clips.Length; c++)
                    {
                        Assert.That(clips[c], Is.Not.Null,
                            $"Null vocal clip at index {c} for {archetypes[a]} / {vocalKinds[k]}.");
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
                    AudioClip[] clips = getFootsteps.Invoke(library, new object[] { surfaces[s], profiles[p] }) as AudioClip[];
                    Assert.That(clips, Is.Not.Null.And.Not.Empty,
                        $"Empty footstep bank for {surfaces[s]} / {profiles[p]}.");
                    for (int c = 0; c < clips.Length; c++)
                    {
                        Assert.That(clips[c], Is.Not.Null,
                            $"Null footstep clip at index {c} for {surfaces[s]} / {profiles[p]}.");
                    }
                }
            }

            AudioClip[] riotRattle = riotRattleProp.GetValue(library) as AudioClip[];
            Assert.That(riotRattle, Is.Not.Null.And.Length.EqualTo(3));
            for (int i = 0; i < riotRattle.Length; i++)
            {
                Assert.That(riotRattle[i], Is.Not.Null);
            }

            AudioClip[] bodyFall = bodyFallProp.GetValue(library) as AudioClip[];
            Assert.That(bodyFall, Is.Not.Null.And.Length.EqualTo(3));
            for (int i = 0; i < bodyFall.Length; i++)
            {
                Assert.That(bodyFall[i], Is.Not.Null);
            }
        }

        [Test]
        public void AudioBank_EstimatedVorbisCompressedSize_IsUnder6MB()
        {
            List<string> assetPaths = CollectAllBankWavAssetPaths();
            Assert.That(assetPaths.Count, Is.EqualTo(ExpectedTotalWavCount));

            double totalEstimatedBytes = 0.0;
            for (int i = 0; i < assetPaths.Count; i++)
            {
                string assetPath = assetPaths[i];
                AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                Assert.That(importer, Is.Not.Null, $"AudioImporter missing for '{assetPath}'.");
                Assert.That(clip, Is.Not.Null, $"AudioClip missing for '{assetPath}'.");

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis),
                    $"{assetPath}: expected Vorbis compression for build-size estimate.");

                // Conservative mono Ogg/Vorbis estimate scaled by sample rate and importer quality
                // (q=0.65 at 44.1 kHz mono -> ~128 kbps payload + ~4 KB container framing per clip).
                int channels = importer.forceToMono ? 1 : Math.Max(1, clip.channels);
                double rateScale = Math.Max(0.5, clip.frequency / 44100.0);
                double qualityKbps = 48.0 + (Math.Max(0.0, Math.Min(1.0, settings.quality)) * 124.0);
                double bytesPerSec = (qualityKbps * 1000.0 / 8.0) * channels * rateScale;
                totalEstimatedBytes += (clip.length * bytesPerSec) + 4096.0;
            }

            Assert.That(totalEstimatedBytes, Is.GreaterThan(0.0));
            Assert.That(totalEstimatedBytes, Is.LessThan(MaxEstimatedCompressedBytes),
                $"Estimated Vorbis bank size ({totalEstimatedBytes / (1024.0 * 1024.0):F2} MB) must remain under 6.00 MB.");
        }
#endif
    }
}
