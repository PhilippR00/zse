using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
#endif

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode audit for AudioMixer routing rules (runs in both Tests.Headless and Unity EditMode)
    /// and Unity asset/importer/clip-library validation for ZSE_MasterMixer.mixer, the 62-clip
    /// Ambience/Foley/UI library (incl. 6 stereo sector beds & 18 sector stingers), the 45-clip
    /// 44.1 kHz Combat WAV bank, and total 284-clip Vorbis budget.
    /// UnityEngine/UnityEditor references are guarded by UNITY_EDITOR because Tests.Headless compiles
    /// EditMode sources without UnityEngine; ZSE.Game.Runtime is accessed via reflection because
    /// ZSE.Tests.EditMode.asmdef intentionally does not reference ZSE.Game.Runtime directly.
    /// Zero static mutable or reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    [TestFixture]
    public sealed class AudioMixerAndFoleyBankAuditTests
    {
        private const int ExpectedBaseAmbienceWavCount = 12;
        private const int ExpectedSectorBedWavCount = 6;
        private const int ExpectedSectorStingerWavCount = 18;
        private const int ExpectedAmbienceWavCount = 36;
        private const int ExpectedFoleyWavCount = 23;
        private const int ExpectedUiWavCount = 3;
        private const int ExpectedCombatWavCount = 45;
        private const int ExpectedZombiesWavCount = 91;
        private const int ExpectedFootstepsWavCount = 86;
        private const int ExpectedLibraryClipCount = 62;
        private const int ExpectedTotalBankWavCount = 284;

        private const float ExpectedVorbisQuality = 0.65f;
        private const float ShortClipLoadTypeThresholdSec = 0.601f;
        private const float MinValidClipLengthSec = 0.05f;
        private const float MinAmbienceClipLengthSec = 1.15f;
        private const float MaxAmbienceClipLengthSec = 3.60f;
        private const float MinSectorBedClipLengthSec = 6.0f;
        private const float MaxSectorBedClipLengthSec = 11.0f;
        private const int ExpectedCombatSampleRateHz = 44100;
        private const long MaxTotalBankEstimatedCompressedBytes = 10L * 1024L * 1024L;

        [Test]
        public void AudioMixerRoutingRules_ConstantsAndAntiDoubleScaling_AreValid()
        {
            Assert.That(AudioMixerRoutingRules.MasterMixerResourcePath, Is.EqualTo("Audio/ZSE_MasterMixer"));
            Assert.That(AudioMixerRoutingRules.MasterMixerAssetPath, Is.EqualTo("Assets/_Project/Resources/Audio/ZSE_MasterMixer.mixer"));
            Assert.That(AudioMixerRoutingRules.MasterGroupName, Is.EqualTo("Master"));
            Assert.That(AudioMixerRoutingRules.EffectsGroupName, Is.EqualTo("Effects"));
            Assert.That(AudioMixerRoutingRules.AmbientGroupName, Is.EqualTo("Ambient"));
            Assert.That(AudioMixerRoutingRules.MusicGroupName, Is.EqualTo("Music"));
            Assert.That(AudioMixerRoutingRules.UiGroupName, Is.EqualTo("UI"));
            Assert.That(AudioMixerRoutingRules.EffectsVolumeParam, Is.EqualTo("EffectsVolumeDb"));
            Assert.That(AudioMixerRoutingRules.AmbientVolumeParam, Is.EqualTo("AmbientVolumeDb"));
            Assert.That(AudioMixerRoutingRules.MusicVolumeParam, Is.EqualTo("MusicVolumeDb"));
            Assert.That(AudioMixerRoutingRules.UiVolumeParam, Is.EqualTo("UiVolumeDb"));
            Assert.That(AudioMixerRoutingRules.MinDecibels, Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.MaxDecibels, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.SilenceLinearThreshold, Is.EqualTo(0.0001f).Within(0.000001f));

            // Decibel conversion boundaries & roundtrips
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(1.0f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(2.0f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(0.0f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(-0.5f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(0.0001f), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(float.NaN), Is.EqualTo(-80f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.LinearGainToDecibels(float.PositiveInfinity), Is.EqualTo(-80f).Within(0.0001f));

            float[] gains = { 0.05f, 0.25f, 0.30f, 0.40f, 0.50f, 0.60f, 0.75f, 1.0f };
            for (int i = 0; i < gains.Length; i++)
            {
                float db = AudioMixerRoutingRules.LinearGainToDecibels(gains[i]);
                float roundTrip = AudioMixerRoutingRules.DecibelsToLinearGain(db);
                Assert.That(roundTrip, Is.EqualTo(gains[i]).Within(0.0005f),
                    $"Linear<->dB roundtrip drifted for gain={gains[i]}.");
            }

            // Routed to mixer -> NEVER multiply by channelGain01 (single source of truth).
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.36f, 0.40f, isRoutedToMixer: true),
                Is.EqualTo(0.36f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.72f, 0.0f, isRoutedToMixer: true),
                Is.EqualTo(0.72f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.42f, float.NaN, isRoutedToMixer: true),
                Is.EqualTo(0.42f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(1.5f, 0.2f, isRoutedToMixer: true),
                Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(-0.2f, 0.8f, isRoutedToMixer: true),
                Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(float.NaN, 0.8f, isRoutedToMixer: true),
                Is.EqualTo(0f).Within(0.0001f));

            // Unrouted fallback -> software gain scaling applies cleanly.
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.36f, 0.40f, isRoutedToMixer: false),
                Is.EqualTo(0.144f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.72f, 0.0f, isRoutedToMixer: false),
                Is.EqualTo(0f).Within(0.0001f));
            Assert.That(AudioMixerRoutingRules.ComputeSourceVolume(0.50f, float.NaN, isRoutedToMixer: false),
                Is.EqualTo(0.50f).Within(0.0001f));
        }

#if UNITY_EDITOR
        private const string ZombiesAudioRoot = "Assets/_Project/Resources/Audio/Zombies";
        private const string FootstepsAudioRoot = "Assets/_Project/Resources/Audio/Footsteps";
        private const string AmbienceAudioRoot = "Assets/_Project/Resources/Audio/Ambience";
        private const string AmbienceSectorsAudioRoot = "Assets/_Project/Resources/Audio/Ambience/Sectors";
        private const string SectorBedAssetPrefix = "Assets/_Project/Resources/Audio/Ambience/Sectors/bed_sector_";
        private const string FoleyAudioRoot = "Assets/_Project/Resources/Audio/Foley";
        private const string UiAudioRoot = "Assets/_Project/Resources/Audio/UI";
        private const string CombatAudioRoot = "Assets/_Project/Resources/Audio/Combat";

        [Test]
        public void MasterMixerAsset_ExistsWithRequiredGroupsAndExposedDbParameters()
        {
            AudioMixer assetMixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerRoutingRules.MasterMixerAssetPath);
            Assert.That(assetMixer, Is.Not.Null,
                $"Missing master AudioMixer asset at '{AudioMixerRoutingRules.MasterMixerAssetPath}'.");

            AudioMixer resourceMixer = Resources.Load<AudioMixer>(AudioMixerRoutingRules.MasterMixerResourcePath);
            Assert.That(resourceMixer, Is.Not.Null,
                $"Failed to Resources.Load master AudioMixer from '{AudioMixerRoutingRules.MasterMixerResourcePath}'.");
            Assert.That(resourceMixer, Is.EqualTo(assetMixer),
                "Resources.Load and AssetDatabase.LoadAssetAtPath must resolve the same ZSE_MasterMixer asset.");

            string[] requiredGroups =
            {
                AudioMixerRoutingRules.MasterGroupName,
                AudioMixerRoutingRules.EffectsGroupName,
                AudioMixerRoutingRules.AmbientGroupName,
                AudioMixerRoutingRules.MusicGroupName,
                AudioMixerRoutingRules.UiGroupName
            };

            for (int i = 0; i < requiredGroups.Length; i++)
            {
                string groupName = requiredGroups[i];
                AudioMixerGroup[] matches = assetMixer.FindMatchingGroups(groupName);
                Assert.That(matches, Is.Not.Null.And.Not.Empty,
                    $"AudioMixer group '{groupName}' is missing in ZSE_MasterMixer.");

                bool foundExact = false;
                for (int m = 0; m < matches.Length; m++)
                {
                    if (matches[m] != null && string.Equals(matches[m].name, groupName, StringComparison.Ordinal))
                    {
                        foundExact = true;
                        break;
                    }
                }

                Assert.That(foundExact, Is.True,
                    $"Expected exact AudioMixer group name '{groupName}' in ZSE_MasterMixer.");
            }

            string[] exposedParams =
            {
                AudioMixerRoutingRules.EffectsVolumeParam,
                AudioMixerRoutingRules.AmbientVolumeParam,
                AudioMixerRoutingRules.MusicVolumeParam,
                AudioMixerRoutingRules.UiVolumeParam
            };

            for (int i = 0; i < exposedParams.Length; i++)
            {
                string paramName = exposedParams[i];
                bool exists = assetMixer.GetFloat(paramName, out float dbValue);
                Assert.That(exists, Is.True,
                    $"Exposed parameter '{paramName}' is missing in ZSE_MasterMixer.");
                Assert.That(dbValue, Is.EqualTo(0f).Within(0.1f),
                    $"Exposed parameter '{paramName}' must default to 0 dB (got {dbValue:F2} dB).");
            }
        }

        [Test]
        public void AudioBankV2_All284Wavs_HaveValidImporterSettingsAndBudget()
        {
            var ambienceWavs = new List<string>(ExpectedAmbienceWavCount);
            var foleyWavs = new List<string>(ExpectedFoleyWavCount);
            var uiWavs = new List<string>(ExpectedUiWavCount);
            var combatWavs = new List<string>(ExpectedCombatWavCount);
            var zombieWavs = new List<string>(ExpectedZombiesWavCount);
            var footstepWavs = new List<string>(ExpectedFootstepsWavCount);

            CollectWavsInFolder(AmbienceAudioRoot, ambienceWavs);
            CollectWavsInFolder(FoleyAudioRoot, foleyWavs);
            CollectWavsInFolder(UiAudioRoot, uiWavs);
            CollectWavsInFolder(CombatAudioRoot, combatWavs);
            CollectWavsInFolder(ZombiesAudioRoot, zombieWavs);
            CollectWavsInFolder(FootstepsAudioRoot, footstepWavs);

            Assert.That(ambienceWavs.Count, Is.EqualTo(ExpectedAmbienceWavCount),
                $"Expected exactly {ExpectedAmbienceWavCount} WAV clips under '{AmbienceAudioRoot}'.");
            Assert.That(foleyWavs.Count, Is.EqualTo(ExpectedFoleyWavCount),
                $"Expected exactly {ExpectedFoleyWavCount} WAV clips under '{FoleyAudioRoot}'.");
            Assert.That(uiWavs.Count, Is.EqualTo(ExpectedUiWavCount),
                $"Expected exactly {ExpectedUiWavCount} WAV clips under '{UiAudioRoot}'.");
            Assert.That(combatWavs.Count, Is.EqualTo(ExpectedCombatWavCount),
                $"Expected exactly {ExpectedCombatWavCount} WAV clips under '{CombatAudioRoot}'.");
            Assert.That(zombieWavs.Count, Is.EqualTo(ExpectedZombiesWavCount),
                $"Expected exactly {ExpectedZombiesWavCount} WAV clips under '{ZombiesAudioRoot}'.");
            Assert.That(footstepWavs.Count, Is.EqualTo(ExpectedFootstepsWavCount),
                $"Expected exactly {ExpectedFootstepsWavCount} WAV clips under '{FootstepsAudioRoot}'.");

            var auditedWavs = new List<string>(ExpectedAmbienceWavCount + ExpectedFoleyWavCount + ExpectedUiWavCount + ExpectedCombatWavCount);
            auditedWavs.AddRange(ambienceWavs);
            auditedWavs.AddRange(foleyWavs);
            auditedWavs.AddRange(uiWavs);
            auditedWavs.AddRange(combatWavs);
            auditedWavs.Sort(StringComparer.Ordinal);

            int baseAmbienceCount = 0;
            int sectorBedCount = 0;
            int sectorStingerCount = 0;
            for (int i = 0; i < auditedWavs.Count; i++)
            {
                string assetPath = auditedWavs[i];
                bool isSectorAsset = assetPath.StartsWith(AmbienceSectorsAudioRoot + "/", StringComparison.OrdinalIgnoreCase);
                bool isStereoBed = assetPath.StartsWith(SectorBedAssetPrefix, StringComparison.OrdinalIgnoreCase);
                bool isBaseAmbience = assetPath.StartsWith(AmbienceAudioRoot + "/", StringComparison.OrdinalIgnoreCase) && !isSectorAsset;

                if (isStereoBed)
                {
                    sectorBedCount++;
                }
                else if (isSectorAsset)
                {
                    sectorStingerCount++;
                }
                else if (isBaseAmbience)
                {
                    baseAmbienceCount++;
                }

                ValidateWavAndEstimateVorbisBytes(assetPath, isBaseAmbience, isStereoBed);
            }

            Assert.That(baseAmbienceCount, Is.EqualTo(ExpectedBaseAmbienceWavCount));
            Assert.That(sectorBedCount, Is.EqualTo(ExpectedSectorBedWavCount));
            Assert.That(sectorStingerCount, Is.EqualTo(ExpectedSectorStingerWavCount));

            var totalBankWavs = new List<string>(ExpectedTotalBankWavCount);
            totalBankWavs.AddRange(zombieWavs);
            totalBankWavs.AddRange(footstepWavs);
            totalBankWavs.AddRange(auditedWavs);
            totalBankWavs.Sort(StringComparer.Ordinal);
            Assert.That(totalBankWavs.Count, Is.EqualTo(ExpectedTotalBankWavCount),
                $"Expected {ExpectedTotalBankWavCount} total WAV clips across all 6 audio bank folders.");

            double totalEstimatedBytes = 0.0;
            for (int i = 0; i < totalBankWavs.Count; i++)
            {
                totalEstimatedBytes += EstimateVorbisBytesForAsset(totalBankWavs[i]);
            }

            Assert.That(totalEstimatedBytes, Is.GreaterThan(0.0));
            Assert.That(totalEstimatedBytes, Is.LessThan(MaxTotalBankEstimatedCompressedBytes),
                $"Estimated total Vorbis size for all {ExpectedTotalBankWavCount} clips ({totalEstimatedBytes / (1024.0 * 1024.0):F2} MB) must remain under 10.00 MB.");
        }

        [Test]
        public void CombatBank_All45Wavs_LoadAt44100Hz()
        {
            string[] expectedNames = GetExpectedCombatWavClipNames();
            Assert.That(expectedNames.Length, Is.EqualTo(ExpectedCombatWavCount));

            for (int i = 0; i < expectedNames.Length; i++)
            {
                string clipName = expectedNames[i];
                AudioClip clip = Resources.Load<AudioClip>("Audio/Combat/" + clipName);
                Assert.That(clip, Is.Not.Null, $"Combat WAV 'Audio/Combat/{clipName}' failed to load.");
                Assert.That(clip.frequency, Is.EqualTo(ExpectedCombatSampleRateHz),
                    $"Combat WAV '{clipName}' must be 44100 Hz (got {clip.frequency} Hz).");
                Assert.That(clip.length, Is.GreaterThan(0.01f),
                    $"Combat WAV '{clipName}' must have positive duration.");
            }
        }

        [Test]
        public void FoleyAndUiClipLibrary_LoadsAll62ClipsWithoutNulls()
        {
            Type libType = Type.GetType("ZSE.Game.Runtime.ZseFoleyAndUiClipLibrary, ZSE.Game.Runtime");
            Assert.That(libType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ZseFoleyAndUiClipLibrary.");

            object library = Activator.CreateInstance(libType);
            Assert.That(library, Is.Not.Null);

            MethodInfo ensureLoaded = libType.GetMethod("EnsureLoaded", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getAmbient = libType.GetMethod("GetAmbientStingerClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getSectorBed = libType.GetMethod("GetSectorAmbientBedClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getSectorStinger = libType.GetMethod("GetSectorAmbientStingerClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getHeartbeat = libType.GetMethod("GetHeartbeatClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getHeavyBreath = libType.GetMethod("GetHeavyBreathClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getBreathHold = libType.GetMethod("GetBreathHoldClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getItemUse = libType.GetMethod("GetItemUseClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getWeaponEquip = libType.GetMethod("GetWeaponEquipClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getReloadStage = libType.GetMethod("GetReloadStageClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getUiClick = libType.GetMethod("GetUiClickClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getUiConfirm = libType.GetMethod("GetUiConfirmClip", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo getUiError = libType.GetMethod("GetUiErrorClip", BindingFlags.Public | BindingFlags.Instance);

            PropertyInfo expectedProp = libType.GetProperty("ExpectedClipCount", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo loadedProp = libType.GetProperty("LoadedClipCount", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo hasAnyProp = libType.GetProperty("HasAnyLoadedClips", BindingFlags.Public | BindingFlags.Instance);

            Assert.That(ensureLoaded, Is.Not.Null);
            Assert.That(getAmbient, Is.Not.Null);
            Assert.That(getSectorBed, Is.Not.Null);
            Assert.That(getSectorStinger, Is.Not.Null);
            Assert.That(getHeartbeat, Is.Not.Null);
            Assert.That(getHeavyBreath, Is.Not.Null);
            Assert.That(getBreathHold, Is.Not.Null);
            Assert.That(getItemUse, Is.Not.Null);
            Assert.That(getWeaponEquip, Is.Not.Null);
            Assert.That(getReloadStage, Is.Not.Null);
            Assert.That(getUiClick, Is.Not.Null);
            Assert.That(getUiConfirm, Is.Not.Null);
            Assert.That(getUiError, Is.Not.Null);
            Assert.That(expectedProp, Is.Not.Null);
            Assert.That(loadedProp, Is.Not.Null);
            Assert.That(hasAnyProp, Is.Not.Null);

            ensureLoaded.Invoke(library, null);

            Assert.That((int)expectedProp.GetValue(library), Is.EqualTo(ExpectedLibraryClipCount));
            Assert.That((int)loadedProp.GetValue(library), Is.EqualTo(ExpectedLibraryClipCount));
            Assert.That((bool)hasAnyProp.GetValue(library), Is.True);

            var uniqueClipNames = new HashSet<string>(StringComparer.Ordinal);

            // Ambient stingers: 6 categories x 2 variants = 12
            AmbientStingerCategory[] categories =
            {
                AmbientStingerCategory.DayGustFoliage,
                AmbientStingerCategory.DayMetalRattle,
                AmbientStingerCategory.DayBranchCreak,
                AmbientStingerCategory.NightGateCreak,
                AmbientStingerCategory.NightDistantThud,
                AmbientStingerCategory.NightDraftHush
            };
            for (int i = 0; i < categories.Length; i++)
            {
                AudioClip v0 = getAmbient.Invoke(library, new object[] { categories[i], 0 }) as AudioClip;
                AudioClip v1 = getAmbient.Invoke(library, new object[] { categories[i], 1 }) as AudioClip;
                Assert.That(v0, Is.Not.Null, $"Missing ambient clip {categories[i]} variant 0.");
                Assert.That(v1, Is.Not.Null, $"Missing ambient clip {categories[i]} variant 1.");
                Assert.That(v0, Is.Not.EqualTo(v1), $"Ambient variants for {categories[i]} must be distinct clips.");
                uniqueClipNames.Add(v0.name);
                uniqueClipNames.Add(v1.name);
            }

            // Sector ambience: 6 stereo beds + 18 sector stingers = 24
            AmbientSectorProfile[] sectors =
            {
                AmbientSectorProfile.Lindenstrasse,
                AmbientSectorProfile.Altstadt,
                AmbientSectorProfile.Klaerwerk,
                AmbientSectorProfile.Klinik,
                AmbientSectorProfile.Bahnhof,
                AmbientSectorProfile.Chemiepark
            };
            var sectorBedNames = new HashSet<string>(StringComparer.Ordinal);
            var sectorStingerNames = new HashSet<string>(StringComparer.Ordinal);

            AudioClip genericBed = getSectorBed.Invoke(library, new object[] { AmbientSectorProfile.Generic }) as AudioClip;
            AudioClip sector01Bed = getSectorBed.Invoke(library, new object[] { AmbientSectorProfile.Lindenstrasse }) as AudioClip;
            Assert.That(genericBed, Is.Not.Null, "Generic sector bed fallback must resolve bed_sector_01.");
            Assert.That(genericBed, Is.EqualTo(sector01Bed), "Generic sector bed fallback must match Lindenstrasse (bed_sector_01).");

            for (int s = 0; s < sectors.Length; s++)
            {
                AudioClip bed = getSectorBed.Invoke(library, new object[] { sectors[s] }) as AudioClip;
                Assert.That(bed, Is.Not.Null, $"Missing sector ambient bed clip for {sectors[s]}.");
                Assert.That(sectorBedNames.Add(bed.name), Is.True, $"Sector bed clip '{bed.name}' must be distinct.");
                uniqueClipNames.Add(bed.name);

                for (int v = 0; v < 3; v++)
                {
                    AudioClip stinger = getSectorStinger.Invoke(library, new object[] { sectors[s], v }) as AudioClip;
                    Assert.That(stinger, Is.Not.Null, $"Missing sector stinger clip for {sectors[s]} variant {v}.");
                    Assert.That(sectorStingerNames.Add(stinger.name), Is.True, $"Sector stinger clip '{stinger.name}' must be distinct.");
                    uniqueClipNames.Add(stinger.name);
                }
            }

            Assert.That(sectorBedNames.Count, Is.EqualTo(ExpectedSectorBedWavCount));
            Assert.That(sectorStingerNames.Count, Is.EqualTo(ExpectedSectorStingerWavCount));

            // Survival breathing/heartbeat: 6
            for (int v = 0; v < 2; v++)
            {
                AudioClip hb = getHeartbeat.Invoke(library, new object[] { v }) as AudioClip;
                AudioClip br = getHeavyBreath.Invoke(library, new object[] { v }) as AudioClip;
                Assert.That(hb, Is.Not.Null, $"Missing heartbeat clip variant {v}.");
                Assert.That(br, Is.Not.Null, $"Missing heavy breath clip variant {v}.");
                uniqueClipNames.Add(hb.name);
                uniqueClipNames.Add(br.name);
            }

            AudioClip holdIn = getBreathHold.Invoke(library, new object[] { true }) as AudioClip;
            AudioClip holdOut = getBreathHold.Invoke(library, new object[] { false }) as AudioClip;
            Assert.That(holdIn, Is.Not.Null, "Missing breath hold inhale clip.");
            Assert.That(holdOut, Is.Not.Null, "Missing breath hold exhale clip.");
            uniqueClipNames.Add(holdIn.name);
            uniqueClipNames.Add(holdOut.name);

            // Item use foley: all 5 kinds (Antidote has 1 clip, others have 2 = 9)
            ItemUseFoleyKind[] itemKinds =
            {
                ItemUseFoleyKind.Bandage,
                ItemUseFoleyKind.Medkit,
                ItemUseFoleyKind.Antidote,
                ItemUseFoleyKind.Food,
                ItemUseFoleyKind.Drink
            };
            for (int i = 0; i < itemKinds.Length; i++)
            {
                AudioClip v0 = getItemUse.Invoke(library, new object[] { itemKinds[i], 0 }) as AudioClip;
                AudioClip v1 = getItemUse.Invoke(library, new object[] { itemKinds[i], 1 }) as AudioClip;
                Assert.That(v0, Is.Not.Null, $"Missing item use clip {itemKinds[i]} variant 0.");
                Assert.That(v1, Is.Not.Null, $"Missing item use clip {itemKinds[i]} variant 1.");
                uniqueClipNames.Add(v0.name);
                uniqueClipNames.Add(v1.name);
            }

            // Weapon foley: 2 equip + 6 reload = 8
            AudioClip equipLight = getWeaponEquip.Invoke(library, new object[] { false }) as AudioClip;
            AudioClip equipHeavy = getWeaponEquip.Invoke(library, new object[] { true }) as AudioClip;
            Assert.That(equipLight, Is.Not.Null, "Missing weapon_equip_light clip.");
            Assert.That(equipHeavy, Is.Not.Null, "Missing weapon_equip_heavy clip.");
            uniqueClipNames.Add(equipLight.name);
            uniqueClipNames.Add(equipHeavy.name);

            WeaponReloadFoleyStage[] reloadStages = (WeaponReloadFoleyStage[])Enum.GetValues(typeof(WeaponReloadFoleyStage));
            for (int i = 0; i < reloadStages.Length; i++)
            {
                AudioClip r0 = getReloadStage.Invoke(library, new object[] { reloadStages[i], 0 }) as AudioClip;
                Assert.That(r0, Is.Not.Null, $"Missing reload clip for {reloadStages[i]} variant 0.");
                uniqueClipNames.Add(r0.name);

                if (reloadStages[i] == WeaponReloadFoleyStage.ShotgunShell)
                {
                    AudioClip r1 = getReloadStage.Invoke(library, new object[] { reloadStages[i], 1 }) as AudioClip;
                    Assert.That(r1, Is.Not.Null, "Missing reload_shotgun_shell_02 clip.");
                    Assert.That(r1, Is.Not.EqualTo(r0), "Shotgun shell reload variants must be distinct clips.");
                    uniqueClipNames.Add(r1.name);
                }
            }

            // UI feedback: 3
            AudioClip uiClick = getUiClick.Invoke(library, null) as AudioClip;
            AudioClip uiConfirm = getUiConfirm.Invoke(library, null) as AudioClip;
            AudioClip uiError = getUiError.Invoke(library, null) as AudioClip;
            Assert.That(uiClick, Is.Not.Null, "Missing ui_click clip.");
            Assert.That(uiConfirm, Is.Not.Null, "Missing ui_confirm clip.");
            Assert.That(uiError, Is.Not.Null, "Missing ui_error clip.");
            uniqueClipNames.Add(uiClick.name);
            uniqueClipNames.Add(uiConfirm.name);
            uniqueClipNames.Add(uiError.name);

            Assert.That(uniqueClipNames.Count, Is.EqualTo(ExpectedLibraryClipCount),
                $"Expected {ExpectedLibraryClipCount} unique loaded clips across ZseFoleyAndUiClipLibrary.");
        }

        private static string[] GetExpectedCombatWavClipNames()
        {
            return new[]
            {
                "ZSE_Gunshot9mm",
                "ZSE_GunshotSuppressed",
                "ZSE_GunshotSmg9mm",
                "ZSE_GunshotShotgun12g",
                "ZSE_GunshotCarbine556",
                "ZSE_GunshotDmrSks",
                "ZSE_GunshotSniper308",
                "ZSE_RaiderGunshot",
                "ZSE_CrowbarSwing",
                "ZSE_CrowbarHit",
                "ZSE_KnifeSwing",
                "ZSE_KnifeHit",
                "ZSE_FireAxeSwing",
                "ZSE_FireAxeHit",
                "ZSE_WoodBatSwing",
                "ZSE_WoodBatHit",
                "ZSE_SledgeSwing",
                "ZSE_SledgeHit",
                "ZSE_KillThud",
                "ZSE_JumpTakeoff",
                "ZSE_Land_01",
                "ZSE_Land_02",
                "ZSE_Land_03",
                "ZSE_FlashlightClick",
                "ZSE_FireModeClick",
                "ZSE_LootLatch",
                "ZSE_ZombieBite",
                "ZSE_ExfilSiren",
                "ZSE_ReloadSlide",
                "ZSE_DryFireClick",
                "ZSE_ImpactFlesh",
                "ZSE_ImpactHeadshotCrunch",
                "ZSE_ImpactConcrete",
                "ZSE_ImpactMetal",
                "ZSE_ImpactWood",
                "ZSE_ImpactDirt",
                "ZSE_MeleeImpactHard",
                "ZSE_MeleeImpactMetal",
                "ZSE_HowlerScream",
                "ZSE_BruiserRoar",
                "ZSE_DoorKnock",
                "ZSE_RaiderReload",
                "ZSE_RaiderCallout",
                "ZSE_TripwireRattle",
                "ZSE_ChestUnlock"
            };
        }

        private static double ValidateWavAndEstimateVorbisBytes(string assetPath, bool isBaseAmbience, bool isStereoBed)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            Assert.That(importer, Is.Not.Null, $"AudioImporter missing for '{assetPath}'.");
            if (isStereoBed)
            {
                Assert.That(importer.forceToMono, Is.False, $"{assetPath}: stereo sector bed forceToMono must be false.");
            }
            else
            {
                Assert.That(importer.forceToMono, Is.True, $"{assetPath}: forceToMono must be true.");
            }

            Assert.That(importer.loadInBackground, Is.True, $"{assetPath}: loadInBackground must be true.");

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis),
                $"{assetPath}: compressionFormat must be Vorbis.");
            Assert.That(settings.quality, Is.EqualTo(ExpectedVorbisQuality).Within(0.001f),
                $"{assetPath}: Vorbis quality must be {ExpectedVorbisQuality:F2}.");

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            Assert.That(clip, Is.Not.Null, $"{assetPath}: failed to load AudioClip.");

            if (isStereoBed)
            {
                Assert.That(clip.length, Is.InRange(MinSectorBedClipLengthSec, MaxSectorBedClipLengthSec),
                    $"{assetPath}: stereo bed length ({clip.length:F3}s) must be within [{MinSectorBedClipLengthSec:F2}s, {MaxSectorBedClipLengthSec:F2}s].");
                Assert.That(settings.loadType, Is.EqualTo(AudioClipLoadType.CompressedInMemory),
                    $"{assetPath}: stereo bed must use CompressedInMemory.");
            }
            else
            {
                Assert.That(clip.length, Is.GreaterThan(MinValidClipLengthSec),
                    $"{assetPath}: clip.length ({clip.length:F3}s) must exceed {MinValidClipLengthSec:F2}s.");

                if (isBaseAmbience)
                {
                    Assert.That(clip.length, Is.InRange(MinAmbienceClipLengthSec, MaxAmbienceClipLengthSec),
                        $"{assetPath}: ambience clip length ({clip.length:F3}s) must be within [{MinAmbienceClipLengthSec:F2}s, {MaxAmbienceClipLengthSec:F2}s].");
                }

                AudioClipLoadType expectedLoadType = clip.length <= ShortClipLoadTypeThresholdSec
                    ? AudioClipLoadType.DecompressOnLoad
                    : AudioClipLoadType.CompressedInMemory;
                Assert.That(settings.loadType, Is.EqualTo(expectedLoadType),
                    $"{assetPath}: clip.length={clip.length:F3}s expects loadType {expectedLoadType}.");
            }

            return ComputeEstimatedVorbisBytes(importer, clip, settings);
        }

        private static double EstimateVorbisBytesForAsset(string assetPath)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            Assert.That(importer, Is.Not.Null, $"AudioImporter missing for '{assetPath}'.");
            Assert.That(clip, Is.Not.Null, $"AudioClip missing for '{assetPath}'.");

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis),
                $"{assetPath}: expected Vorbis compression for build-size estimate.");

            return ComputeEstimatedVorbisBytes(importer, clip, settings);
        }

        private static double ComputeEstimatedVorbisBytes(
            AudioImporter importer,
            AudioClip clip,
            AudioImporterSampleSettings settings)
        {
            int channels = importer.forceToMono ? 1 : Math.Max(1, clip.channels);
            double rateScale = Math.Max(0.5, clip.frequency / 44100.0);
            double qualityKbps = 48.0 + (Math.Max(0.0, Math.Min(1.0, settings.quality)) * 124.0);
            double bytesPerSec = (qualityKbps * 1000.0 / 8.0) * channels * rateScale;
            return (clip.length * bytesPerSec) + 4096.0;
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
#endif
    }
}
