#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using ZSE.Core.Simulation;

namespace ZSE.Game.Editor
{
    /// <summary>
    /// Idempotently creates and verifies Assets/_Project/Resources/Audio/ZSE_MasterMixer.mixer
    /// using reflection over UnityEditor's internal AudioMixerController APIs (Unity 6 compatible).
    /// CLI entry point: ZSE.Game.Editor.AudioMixerAssetBuilder.BuildOrVerifyMasterMixerCli
    /// </summary>
    public static class AudioMixerAssetBuilder
    {
        private readonly struct ChannelSpec
        {
            public ChannelSpec(string groupName, string volumeParamName)
            {
                GroupName = groupName;
                VolumeParamName = volumeParamName;
            }

            public string GroupName { get; }
            public string VolumeParamName { get; }
        }

        private const string ControllerTypeName = "UnityEditor.Audio.AudioMixerController";
        private const string ExposedParamTypeName = "UnityEditor.Audio.ExposedAudioParameter";
        private const float AudioBankV2VorbisQuality = 0.65f;
        private const float ShortClipLoadTypeThresholdSec = 0.601f;
        private const string SectorBedAssetPrefix = "Assets/_Project/Resources/Audio/Ambience/Sectors/bed_sector_";

        private static ChannelSpec[] GetChannelSpecs()
        {
            return new[]
            {
                new ChannelSpec(AudioMixerRoutingRules.EffectsGroupName, AudioMixerRoutingRules.EffectsVolumeParam),
                new ChannelSpec(AudioMixerRoutingRules.AmbientGroupName, AudioMixerRoutingRules.AmbientVolumeParam),
                new ChannelSpec(AudioMixerRoutingRules.MusicGroupName, AudioMixerRoutingRules.MusicVolumeParam),
                new ChannelSpec(AudioMixerRoutingRules.UiGroupName, AudioMixerRoutingRules.UiVolumeParam)
            };
        }

        [MenuItem("ZSE/Audio/Build or Verify Master AudioMixer")]
        public static void BuildOrVerifyMasterMixerCli()
        {
            AudioMixer mixer = BuildOrVerifyMasterMixer();
            Debug.Log(
                $"[ZSE AudioMixerAssetBuilder] Verified AudioMixer '{mixer.name}' at '{AudioMixerRoutingRules.MasterMixerAssetPath}' " +
                "with groups Master/Effects/Ambient/Music/UI and exposed attenuation parameters.");
        }

        [MenuItem("ZSE/Audio/Configure Audio Bank v2 Importers")]
        public static void ConfigureAudioBankV2ImportersCli()
        {
            int reimportedCount = ConfigureAudioBankV2Importers();
            Debug.Log(
                $"[ZSE AudioMixerAssetBuilder] Audio Bank v2 importers verified (reimported {reimportedCount} WAV asset(s)).");
        }

        public static int ConfigureAudioBankV2Importers()
        {
            string[] roots =
            {
                "Assets/_Project/Resources/Audio/Zombies",
                "Assets/_Project/Resources/Audio/Footsteps",
                "Assets/_Project/Resources/Audio/Ambience",
                "Assets/_Project/Resources/Audio/Foley",
                "Assets/_Project/Resources/Audio/UI",
                "Assets/_Project/Resources/Audio/Combat"
            };

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!projectRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                projectRoot += Path.DirectorySeparatorChar;
            }

            int reimportedCount = 0;
            for (int r = 0; r < roots.Length; r++)
            {
                string fullRoot = Path.GetFullPath(Path.Combine(projectRoot, roots[r]));
                if (!Directory.Exists(fullRoot))
                {
                    continue;
                }

                string[] files = Directory.GetFiles(fullRoot, "*.wav", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string fullPath = Path.GetFullPath(files[i]);
                    if (!fullPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string assetPath = fullPath.Substring(projectRoot.Length).Replace('\\', '/');
                    if (ConfigureSingleWavImporter(assetPath))
                    {
                        reimportedCount++;
                    }
                }
            }

            return reimportedCount;
        }

        private static bool ConfigureSingleWavImporter(string assetPath)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
            {
                return false;
            }

            bool isStereoBed = assetPath.StartsWith(SectorBedAssetPrefix, StringComparison.OrdinalIgnoreCase);
            bool expectedForceToMono = !isStereoBed;
            const bool expectedLoadInBackground = true;

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;

            AudioClipLoadType expectedLoadType = settings.loadType;
            if (isStereoBed)
            {
                expectedLoadType = AudioClipLoadType.CompressedInMemory;
            }
            else if (clip != null)
            {
                expectedLoadType = clip.length <= ShortClipLoadTypeThresholdSec
                    ? AudioClipLoadType.DecompressOnLoad
                    : AudioClipLoadType.CompressedInMemory;
            }

            bool changed = false;
            if (importer.forceToMono != expectedForceToMono)
            {
                importer.forceToMono = expectedForceToMono;
                changed = true;
            }

            if (importer.loadInBackground != expectedLoadInBackground)
            {
                importer.loadInBackground = expectedLoadInBackground;
                changed = true;
            }

            if (settings.compressionFormat != AudioCompressionFormat.Vorbis)
            {
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                changed = true;
            }

            if (Mathf.Abs(settings.quality - AudioBankV2VorbisQuality) > 0.0005f)
            {
                settings.quality = AudioBankV2VorbisQuality;
                changed = true;
            }

            if (settings.loadType != expectedLoadType)
            {
                settings.loadType = expectedLoadType;
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            return true;
        }

        public static AudioMixer BuildOrVerifyMasterMixer()
        {
            string assetPath = AudioMixerRoutingRules.MasterMixerAssetPath;
            int lastSlash = assetPath.LastIndexOf('/');
            if (lastSlash <= 0)
            {
                throw new InvalidOperationException($"Invalid mixer asset path: '{assetPath}'.");
            }

            EnsureFolder(assetPath.Substring(0, lastSlash));

            Type controllerType = ResolveType(ControllerTypeName);
            Type exposedParamType = ResolveType(ExposedParamTypeName);

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(assetPath);
            if (mixer == null)
            {
                MethodInfo createMethod = controllerType.GetMethod(
                    "CreateMixerControllerAtPath",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null,
                    new[] { typeof(string) },
                    null);
                if (createMethod == null)
                {
                    throw new MissingMethodException(ControllerTypeName, "CreateMixerControllerAtPath(string)");
                }

                mixer = createMethod.Invoke(null, new object[] { assetPath }) as AudioMixer;
                if (mixer == null)
                {
                    throw new InvalidOperationException($"CreateMixerControllerAtPath returned null for '{assetPath}'.");
                }
            }

            object controller = mixer;
            if (!controllerType.IsInstanceOfType(controller))
            {
                throw new InvalidOperationException(
                    $"Loaded asset at '{assetPath}' is '{mixer.GetType().FullName}', expected '{ControllerTypeName}'.");
            }

            object masterGroup = GetPropertyValue(controller, "masterGroup");
            if (masterGroup == null)
            {
                throw new InvalidOperationException($"AudioMixer '{assetPath}' has no masterGroup.");
            }

            ChannelSpec[] channels = GetChannelSpecs();
            var resolvedGroups = new List<object>(channels.Length);
            var volumeGuidByParam = new List<KeyValuePair<string, object>>(channels.Length);

            foreach (ChannelSpec spec in channels)
            {
                object childGroup = FindChildGroupByName(masterGroup, spec.GroupName);
                if (childGroup == null)
                {
                    object existingAnywhere = FindGroupInController(controller, spec.GroupName);
                    if (existingAnywhere != null)
                    {
                        childGroup = existingAnywhere;
                        InvokeAddChildToParent(controller, childGroup, masterGroup);
                    }
                    else
                    {
                        childGroup = InvokeCreateNewGroup(controller, spec.GroupName);
                        InvokeAddChildToParent(controller, childGroup, masterGroup);
                    }
                }

                if (childGroup == null)
                {
                    throw new InvalidOperationException($"Failed to create or resolve AudioMixer group '{spec.GroupName}'.");
                }

                object volumeGuid = InvokeGetGuidForVolume(childGroup);
                if (volumeGuid == null)
                {
                    throw new InvalidOperationException($"GetGUIDForVolume returned null for group '{spec.GroupName}'.");
                }

                resolvedGroups.Add(childGroup);
                volumeGuidByParam.Add(new KeyValuePair<string, object>(spec.VolumeParamName, volumeGuid));
            }

            // Ensure default/all snapshots start Master and all 4 sub-groups at 0 dB.
            object masterGuid = InvokeGetGuidForVolume(masterGroup);
            SetZeroDecibelsOnSnapshots(controller, masterGuid, resolvedGroups);

            // Sync exposed attenuation parameter names cleanly without duplicates.
            SyncExposedParameters(controller, exposedParamType, volumeGuidByParam);

            EditorUtility.SetDirty(mixer);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Re-load and verify public UnityEngine.Audio.AudioMixer runtime contract.
            AudioMixer verified = AssetDatabase.LoadAssetAtPath<AudioMixer>(assetPath);
            if (verified == null)
            {
                throw new InvalidOperationException($"Failed to reload saved AudioMixer at '{assetPath}'.");
            }

            VerifyGroupExists(verified, AudioMixerRoutingRules.MasterGroupName);
            foreach (ChannelSpec spec in channels)
            {
                VerifyGroupExists(verified, spec.GroupName);
                if (!verified.GetFloat(spec.VolumeParamName, out _))
                {
                    throw new InvalidOperationException(
                        $"AudioMixer '{assetPath}' verification failed: exposed parameter '{spec.VolumeParamName}' is not accessible via GetFloat.");
                }
            }

            return verified;
        }

        private static void VerifyGroupExists(AudioMixer mixer, string groupName)
        {
            AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
            if (matches == null || matches.Length == 0)
            {
                throw new InvalidOperationException(
                    $"AudioMixer '{AudioMixerRoutingRules.MasterMixerAssetPath}' verification failed: group '{groupName}' not found.");
            }

            for (int i = 0; i < matches.Length; i++)
            {
                if (matches[i] != null && string.Equals(matches[i].name, groupName, StringComparison.Ordinal))
                {
                    return;
                }
            }

            throw new InvalidOperationException(
                $"AudioMixer '{AudioMixerRoutingRules.MasterMixerAssetPath}' verification failed: exact group '{groupName}' not found.");
        }

        private static void SyncExposedParameters(
            object controller,
            Type exposedParamType,
            List<KeyValuePair<string, object>> desiredParams)
        {
            PropertyInfo exposedProp = controller.GetType().GetProperty(
                "exposedParameters",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (exposedProp == null)
            {
                throw new MissingMemberException(ControllerTypeName, "exposedParameters");
            }

            FieldInfo guidField = ResolveField(exposedParamType, "guid");
            FieldInfo nameField = ResolveField(exposedParamType, "name");

            Array current = exposedProp.GetValue(controller, null) as Array;
            var entries = new List<object>();
            var desiredGuids = new HashSet<string>(StringComparer.Ordinal);
            var desiredNames = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < desiredParams.Count; i++)
            {
                desiredNames.Add(desiredParams[i].Key);
                desiredGuids.Add(desiredParams[i].Value.ToString());
            }

            // Keep unrelated existing exposed params untouched; drop duplicates or stale entries targeting our names/guids.
            if (current != null)
            {
                for (int i = 0; i < current.Length; i++)
                {
                    object item = current.GetValue(i);
                    if (item == null)
                    {
                        continue;
                    }

                    object existingGuid = guidField.GetValue(item);
                    string existingName = nameField.GetValue(item) as string;
                    string guidKey = existingGuid != null ? existingGuid.ToString() : string.Empty;

                    if (desiredGuids.Contains(guidKey) ||
                        (!string.IsNullOrEmpty(existingName) && desiredNames.Contains(existingName)))
                    {
                        continue;
                    }

                    entries.Add(item);
                }
            }

            for (int i = 0; i < desiredParams.Count; i++)
            {
                object boxed = Activator.CreateInstance(exposedParamType);
                guidField.SetValue(boxed, desiredParams[i].Value);
                nameField.SetValue(boxed, desiredParams[i].Key);
                entries.Add(boxed);
            }

            Array updated = Array.CreateInstance(exposedParamType, entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                updated.SetValue(entries[i], i);
            }

            exposedProp.SetValue(controller, updated, null);

            MethodInfo onChanged = controller.GetType().GetMethod(
                "OnChangedExposedParameter",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            onChanged?.Invoke(controller, null);
        }

        private static void SetZeroDecibelsOnSnapshots(object controller, object masterGuid, List<object> subGroups)
        {
            var snapshots = new List<object>();

            PropertyInfo startSnapProp = controller.GetType().GetProperty(
                "startSnapshot",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object startSnap = startSnapProp != null ? startSnapProp.GetValue(controller, null) : null;
            if (startSnap != null)
            {
                snapshots.Add(startSnap);
            }

            PropertyInfo targetSnapProp = controller.GetType().GetProperty(
                "TargetSnapshot",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            object targetSnap = targetSnapProp != null ? targetSnapProp.GetValue(controller, null) : null;
            if (targetSnap != null && !snapshots.Contains(targetSnap))
            {
                snapshots.Add(targetSnap);
            }

            PropertyInfo snapsProp = controller.GetType().GetProperty(
                "snapshots",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Array allSnaps = snapsProp != null ? snapsProp.GetValue(controller, null) as Array : null;
            if (allSnaps != null)
            {
                for (int i = 0; i < allSnaps.Length; i++)
                {
                    object s = allSnaps.GetValue(i);
                    if (s != null && !snapshots.Contains(s))
                    {
                        snapshots.Add(s);
                    }
                }
            }

            foreach (object snapshot in snapshots)
            {
                if (masterGuid != null)
                {
                    InvokeSnapshotSetValue(snapshot, masterGuid, 0f);
                }

                for (int i = 0; i < subGroups.Count; i++)
                {
                    object guid = InvokeGetGuidForVolume(subGroups[i]);
                    if (guid != null)
                    {
                        InvokeSnapshotSetValue(snapshot, guid, 0f);
                    }
                }

                if (snapshot is UnityEngine.Object unityObj)
                {
                    EditorUtility.SetDirty(unityObj);
                }
            }
        }

        private static void InvokeSnapshotSetValue(object snapshot, object guid, float dbValue)
        {
            MethodInfo setValue = snapshot.GetType().GetMethod(
                "SetValue",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { guid.GetType(), typeof(float) },
                null);
            if (setValue == null)
            {
                throw new MissingMethodException(snapshot.GetType().FullName, "SetValue(GUID, float)");
            }

            setValue.Invoke(snapshot, new[] { guid, dbValue });
        }

        private static object InvokeCreateNewGroup(object controller, string groupName)
        {
            MethodInfo createGroup = controller.GetType().GetMethod(
                "CreateNewGroup",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(string), typeof(bool) },
                null);
            if (createGroup == null)
            {
                throw new MissingMethodException(ControllerTypeName, "CreateNewGroup(string, bool)");
            }

            return createGroup.Invoke(controller, new object[] { groupName, false });
        }

        private static void InvokeAddChildToParent(object controller, object child, object parent)
        {
            Type groupType = child.GetType();
            MethodInfo addChild = controller.GetType().GetMethod(
                "AddChildToParent",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { groupType, parent.GetType() },
                null);
            if (addChild == null)
            {
                throw new MissingMethodException(ControllerTypeName, "AddChildToParent(AudioMixerGroupController, AudioMixerGroupController)");
            }

            addChild.Invoke(controller, new[] { child, parent });
        }

        private static object InvokeGetGuidForVolume(object group)
        {
            MethodInfo getGuid = group.GetType().GetMethod(
                "GetGUIDForVolume",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            if (getGuid == null)
            {
                throw new MissingMethodException(group.GetType().FullName, "GetGUIDForVolume()");
            }

            return getGuid.Invoke(group, null);
        }

        private static object FindChildGroupByName(object parentGroup, string groupName)
        {
            PropertyInfo childrenProp = parentGroup.GetType().GetProperty(
                "children",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            Array children = childrenProp != null ? childrenProp.GetValue(parentGroup, null) as Array : null;
            if (children == null)
            {
                return null;
            }

            for (int i = 0; i < children.Length; i++)
            {
                object child = children.GetValue(i);
                if (child is UnityEngine.Object unityObj &&
                    string.Equals(unityObj.name, groupName, StringComparison.Ordinal))
                {
                    return child;
                }
            }

            return null;
        }

        private static object FindGroupInController(object controller, string groupName)
        {
            PropertyInfo allGroupsProp = controller.GetType().GetProperty(
                "allGroups",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (allGroupsProp != null && allGroupsProp.GetValue(controller, null) is Array propArray)
            {
                for (int i = 0; i < propArray.Length; i++)
                {
                    object item = propArray.GetValue(i);
                    if (item is UnityEngine.Object unityObj &&
                        string.Equals(unityObj.name, groupName, StringComparison.Ordinal))
                    {
                        return item;
                    }
                }
            }

            MethodInfo getAllMethod = controller.GetType().GetMethod(
                "GetAllAudioGroups",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            if (getAllMethod != null && getAllMethod.Invoke(controller, null) is System.Collections.IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    if (item is UnityEngine.Object unityObj &&
                        string.Equals(unityObj.name, groupName, StringComparison.Ordinal))
                    {
                        return item;
                    }
                }
            }

            return null;
        }

        private static object GetPropertyValue(object target, string propertyName)
        {
            PropertyInfo prop = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (prop == null)
            {
                throw new MissingMemberException(target.GetType().FullName, propertyName);
            }

            return prop.GetValue(target, null);
        }

        private static FieldInfo ResolveField(Type type, string fieldName)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field == null)
            {
                throw new MissingFieldException(type.FullName, fieldName);
            }

            return field;
        }

        private static Type ResolveType(string fullName)
        {
            Type fromEditorWindow = typeof(EditorWindow).Assembly.GetType(fullName, throwOnError: false);
            if (fromEditorWindow != null)
            {
                return fromEditorWindow;
            }

            Type fromEditor = typeof(UnityEditor.Editor).Assembly.GetType(fullName, throwOnError: false);
            if (fromEditor != null)
            {
                return fromEditor;
            }

            Type fromCoreModule = Type.GetType(fullName + ", UnityEditor.CoreModule", throwOnError: false);
            if (fromCoreModule != null)
            {
                return fromCoreModule;
            }

            throw new TypeLoadException($"Could not resolve UnityEditor audio type '{fullName}'.");
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string normalized = assetFolderPath.Replace("\\", "/");
            int slash = normalized.LastIndexOf('/');
            if (slash <= 0)
            {
                throw new ArgumentException($"Invalid asset folder path: '{assetFolderPath}'.");
            }

            EnsureFolder(normalized.Substring(0, slash));
            AssetDatabase.CreateFolder(normalized.Substring(0, slash), normalized.Substring(slash + 1));
        }
    }
}
#endif
