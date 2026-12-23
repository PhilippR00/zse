#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode asset audit verifying the Hub soundtrack WAV exists under Resources/Audio,
    /// loads as a long stereo AudioClip, and uses streaming Vorbis import settings.
    /// Guarded by UNITY_EDITOR because Tests.Headless compiles EditMode sources without UnityEngine.
    /// </summary>
    [TestFixture]
    public sealed class HubMusicAssetAuditTests
    {
        private const string SoundtrackAssetPath = "Assets/_Project/Resources/Audio/ZSE_Hub_Soundtrack.wav";
        private const string SoundtrackResourcePath = "Audio/ZSE_Hub_Soundtrack";

        [Test]
        public void SoundtrackWav_ExistsOnDisk()
        {
            string fullPath = Path.GetFullPath(SoundtrackAssetPath);
            Assert.That(File.Exists(fullPath), Is.True, $"Missing hub soundtrack WAV at '{fullPath}'.");
            Assert.That(new FileInfo(fullPath).Length, Is.GreaterThan(0L), "Hub soundtrack WAV must not be empty.");
        }

        [Test]
        public void SoundtrackClip_LoadsFromResources_AsLongStereoClip()
        {
            AudioClip assetClip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundtrackAssetPath);
            Assert.That(assetClip, Is.Not.Null, $"AssetDatabase failed to load AudioClip at '{SoundtrackAssetPath}'.");

            AudioClip resourceClip = Resources.Load<AudioClip>(SoundtrackResourcePath);
            Assert.That(resourceClip, Is.Not.Null, $"Resources.Load<AudioClip>('{SoundtrackResourcePath}') returned null.");

            Assert.That(resourceClip.channels, Is.EqualTo(2), "Hub soundtrack must remain stereo (2 channels).");
            Assert.That(resourceClip.length, Is.GreaterThan(120f), "Hub soundtrack must be longer than 120 seconds.");
        }

        [Test]
        public void SoundtrackImporter_UsesStreamingStereoVorbisSettings()
        {
            AudioImporter importer = AssetImporter.GetAtPath(SoundtrackAssetPath) as AudioImporter;
            Assert.That(importer, Is.Not.Null, $"AudioImporter not found at '{SoundtrackAssetPath}'.");

            Assert.That(importer.forceToMono, Is.False, "Hub soundtrack must not be forced to mono.");
            Assert.That(importer.loadInBackground, Is.True, "Hub soundtrack must load in background to avoid scene hitches.");

            AudioImporterSampleSettings sampleSettings = importer.defaultSampleSettings;
            Assert.That(sampleSettings.loadType, Is.EqualTo(AudioClipLoadType.Streaming),
                "Hub soundtrack must use Streaming loadType.");
            Assert.That(sampleSettings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis),
                "Hub soundtrack must use Vorbis compression.");
            Assert.That(sampleSettings.quality, Is.GreaterThanOrEqualTo(0.6f),
                "Hub soundtrack Vorbis quality must be at least 0.6.");
            Assert.That(sampleSettings.sampleRateSetting, Is.EqualTo(AudioSampleRateSetting.PreserveSampleRate),
                "Hub soundtrack must preserve original sample rate.");

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundtrackAssetPath);
            Assert.That(clip, Is.Not.Null, $"AudioClip not found at '{SoundtrackAssetPath}'.");
            Assert.That(clip.preloadAudioData, Is.False, "Streaming hub soundtrack must not preload audio data.");
        }
    }
}
#endif
