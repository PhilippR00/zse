#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Configures Unity AudioImporter settings across the ZSE audio bank (Zombies, Footsteps, Ambience, Foley, UI).
/// Usage:
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/AudioBankImporterEditor.cs --entry AudioBankImporterEditor.ConfigureAudioBankImporters
/// </summary>
public static class AudioBankImporterEditor
{
    private const string ZombiesFolder = "Assets/_Project/Resources/Audio/Zombies";
    private const string FootstepsFolder = "Assets/_Project/Resources/Audio/Footsteps";
    private const string AmbienceFolder = "Assets/_Project/Resources/Audio/Ambience";
    private const string FoleyFolder = "Assets/_Project/Resources/Audio/Foley";
    private const string UiFolder = "Assets/_Project/Resources/Audio/UI";
    private const float DecompressOnLoadMaxDurationSec = 0.6f;
    private const float VorbisQuality = 0.65f;

    public static void ConfigureAudioBankImporters()
    {
        int totalClips = 0;
        int reimportedCount = 0;
        int decompressOnLoadCount = 0;
        int compressedInMemoryCount = 0;
        int failedCount = 0;

        string[] roots = { ZombiesFolder, FootstepsFolder, AmbienceFolder, FoleyFolder, UiFolder };
        for (int r = 0; r < roots.Length; r++)
        {
            string rootAssetPath = roots[r];
            string fullRoot = Path.GetFullPath(rootAssetPath);
            if (!Directory.Exists(fullRoot))
            {
                Debug.LogWarning($"[AudioBankImporterEditor] Directory not found: {rootAssetPath}");
                continue;
            }

            string[] wavFiles = Directory.GetFiles(fullRoot, "*.wav", SearchOption.AllDirectories);
            Array.Sort(wavFiles, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < wavFiles.Length; i++)
            {
                string fullPath = wavFiles[i];
                string assetPath = ToAssetPath(fullPath, fullRoot, rootAssetPath);
                if (string.IsNullOrEmpty(assetPath))
                {
                    failedCount++;
                    continue;
                }

                AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                if (importer == null)
                {
                    Debug.LogError($"[AudioBankImporterEditor] AudioImporter missing for: {assetPath}");
                    failedCount++;
                    continue;
                }

                float durationSec = ReadWavDurationSeconds(fullPath);
                if (durationSec <= 0f)
                {
                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    if (clip != null)
                    {
                        durationSec = clip.length;
                    }
                }

                AudioClipLoadType desiredLoadType = durationSec <= DecompressOnLoadMaxDurationSec
                    ? AudioClipLoadType.DecompressOnLoad
                    : AudioClipLoadType.CompressedInMemory;

                bool changed = false;
                if (!importer.forceToMono)
                {
                    importer.forceToMono = true;
                    changed = true;
                }

                if (!importer.loadInBackground)
                {
                    importer.loadInBackground = true;
                    changed = true;
                }

                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.compressionFormat != AudioCompressionFormat.Vorbis)
                {
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    changed = true;
                }

                if (Mathf.Abs(settings.quality - VorbisQuality) > 0.005f)
                {
                    settings.quality = VorbisQuality;
                    changed = true;
                }

                if (settings.loadType != desiredLoadType)
                {
                    settings.loadType = desiredLoadType;
                    changed = true;
                }

                if (changed)
                {
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                    reimportedCount++;
                }

                totalClips++;
                if (desiredLoadType == AudioClipLoadType.DecompressOnLoad)
                {
                    decompressOnLoadCount++;
                }
                else
                {
                    compressedInMemoryCount++;
                }
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log(
            $"[AudioBankImporterEditor] Done: total={totalClips}, reimported={reimportedCount}, " +
            $"DecompressOnLoad={decompressOnLoadCount}, CompressedInMemory={compressedInMemoryCount}, failed={failedCount}");

        if (failedCount > 0)
        {
            throw new InvalidOperationException($"AudioBankImporterEditor finished with {failedCount} failed clip(s).");
        }
    }

    private static string ToAssetPath(string fullWavPath, string fullRootDir, string rootAssetPath)
    {
        string normalizedWav = fullWavPath.Replace('\\', '/');
        string normalizedRoot = fullRootDir.Replace('\\', '/').TrimEnd('/');
        if (!normalizedWav.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        string relative = normalizedWav.Substring(normalizedRoot.Length).TrimStart('/');
        return $"{rootAssetPath}/{relative}";
    }

    private static float ReadWavDurationSeconds(string fullPath)
    {
        try
        {
            using (FileStream fs = File.OpenRead(fullPath))
            using (BinaryReader br = new BinaryReader(fs))
            {
                if (fs.Length < 44)
                {
                    return 0f;
                }

                uint riff = br.ReadUInt32();
                br.ReadUInt32(); // RIFF chunk size
                uint wave = br.ReadUInt32();
                // "RIFF" = 0x46464952, "WAVE" = 0x45564157 (little-endian)
                if (riff != 0x46464952u || wave != 0x45564157u)
                {
                    return 0f;
                }

                uint byteRate = 0;
                uint dataSize = 0;
                bool hasFmt = false;
                bool hasData = false;

                while (fs.Position + 8 <= fs.Length)
                {
                    uint chunkId = br.ReadUInt32();
                    uint chunkSize = br.ReadUInt32();
                    long chunkStart = fs.Position;

                    if (chunkId == 0x20746D66u && chunkSize >= 16) // "fmt "
                    {
                        br.ReadUInt16(); // audioFormat
                        br.ReadUInt16(); // channels
                        br.ReadUInt32(); // sampleRate
                        byteRate = br.ReadUInt32();
                        hasFmt = true;
                    }
                    else if (chunkId == 0x61746164u) // "data"
                    {
                        dataSize = chunkSize;
                        hasData = true;
                    }

                    if (hasFmt && hasData)
                    {
                        break;
                    }

                    long nextPos = chunkStart + chunkSize + (chunkSize & 1u);
                    if (nextPos > fs.Length || nextPos <= chunkStart)
                    {
                        break;
                    }

                    fs.Position = nextPos;
                }

                if (hasFmt && hasData && byteRate > 0)
                {
                    return (float)((double)dataSize / byteRate);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[AudioBankImporterEditor] Could not read WAV header for {fullPath}: {ex.Message}");
        }

        return 0f;
    }
}
#endif
