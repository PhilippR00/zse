#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Automated Weapon-Pipeline v2 Audit Suite (EditMode):
    ///   A. Data Parity: weapons.json <-> weapon_visuals.json <-> Resources/Weapons/weapon_visuals.json <-> weapon_pipeline_manifest.json
    ///   B. Shaders: ZSE/WeaponPBR, ZSE/ReflexGlass, ZSE/ReflexReticle compile cleanly & expose required MPB properties
    ///   C. FP Viktor Arms Rig: FP_Viktor_Arms.fbx & Resources/Weapons/FP/FP_Viktor_Arms.prefab polycount, ShadowOff, updateWhenOffscreen
    ///   D. Prefab Hygiene & v2 Asset Contracts: 0x Plaster normal, 0x Extra Light, 0x Collider, 0x Error shader,
    ///      ShadowCastingMode.Off on all FP/Mod/Arms renderers, Anchor_* & polycount checks on all v2 assets,
    ///      and <= 64 MB weapon texture VRAM guardrail.
    /// </summary>
    [TestFixture]
    public sealed class WeaponPipelineAuditTests
    {
        private const string WeaponsJsonPath = "Assets/_Project/Data/weapons.json";
        private const string VisualsDataPath = "Assets/_Project/Data/weapon_visuals.json";
        private const string VisualsResourcesPath = "Assets/_Project/Resources/Weapons/weapon_visuals.json";
        private const string ManifestPath = "Tools/Blender/weapon_pipeline_manifest.json";
        private const string ModelsRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
        private const string WeaponTexRoot = "Assets/_Project/Art/Textures/Weapons";
        private const string ArtUiRoot = "Assets/_Project/Art/UI";
        private const string ResourcesUiIconsRoot = "Assets/_Project/Resources/UI/Icons";

        [Serializable]
        private sealed class VisualsWeaponDto
        {
            public string weaponId;
            public int assetVersion;
            public string sourceFbxName;
            public string fpPrefabName;
            public string worldPrefabName;
            public string iconResourcePath;
            public List<float> worldBackpackPos = new List<float>();
            public List<float> worldBackpackEuler = new List<float>();
        }

        [Serializable]
        private sealed class VisualsAttachmentDto
        {
            public string itemId;
            public string flag;
            public int assetVersion;
            public string sourceFbxName;
            public string prefabName;
            public string iconResourcePath;
            public string mountAnchorName;
            public string sightAnchorName;
        }

        [Serializable]
        private sealed class VisualsRootDto
        {
            public string schemaVersion;
            public string fpArmsPrefabResourcePath;
            public List<VisualsWeaponDto> weapons = new List<VisualsWeaponDto>();
            public List<VisualsAttachmentDto> attachments = new List<VisualsAttachmentDto>();
        }

        [Serializable]
        private sealed class PolyBudgetDto
        {
            public int minTris;
            public int maxTris;
        }

        [Serializable]
        private sealed class ManifestWeaponDto
        {
            public string weaponId;
            public string fbxName;
            public string iconOutput;
            public PolyBudgetDto polyBudget;
            public List<string> requiredAnchors = new List<string>();
        }

        [Serializable]
        private sealed class ManifestAttachmentDto
        {
            public string itemId;
            public string fbxName;
            public string iconOutput;
            public PolyBudgetDto polyBudget;
            public List<string> requiredAnchors = new List<string>();
        }

        [Serializable]
        private sealed class ManifestRootDto
        {
            public string schemaVersion;
            public List<ManifestWeaponDto> weapons = new List<ManifestWeaponDto>();
            public List<ManifestAttachmentDto> attachments = new List<ManifestAttachmentDto>();
        }

        [Test]
        public void A_DataParity_WeaponsJson_VisualsJson_ResourcesMirror_And_Manifest_Match1To1()
        {
            Assert.That(File.Exists(WeaponsJsonPath), Is.True, $"Missing {WeaponsJsonPath}");
            Assert.That(File.Exists(VisualsDataPath), Is.True, $"Missing {VisualsDataPath}");
            Assert.That(File.Exists(VisualsResourcesPath), Is.True, $"Missing {VisualsResourcesPath}");
            Assert.That(File.Exists(ManifestPath), Is.True, $"Missing {ManifestPath}");

            // Byte-identical mirror between Data/weapon_visuals.json and Resources/Weapons/weapon_visuals.json
            byte[] dataBytes = File.ReadAllBytes(VisualsDataPath);
            byte[] resBytes = File.ReadAllBytes(VisualsResourcesPath);
            Assert.That(resBytes, Is.EqualTo(dataBytes),
                "Assets/_Project/Resources/Weapons/weapon_visuals.json must be byte-identical to Assets/_Project/Data/weapon_visuals.json.");

            Assert.That(WeaponCatalogConfig.TryFromJson(File.ReadAllText(WeaponsJsonPath), out WeaponCatalogConfig simCatalog, out string simErr),
                Is.True, simErr);

            VisualsRootDto visuals = JsonUtility.FromJson<VisualsRootDto>(File.ReadAllText(VisualsDataPath));
            ManifestRootDto manifest = JsonUtility.FromJson<ManifestRootDto>(File.ReadAllText(ManifestPath));
            Assert.That(visuals, Is.Not.Null);
            Assert.That(manifest, Is.Not.Null);
            Assert.That(visuals.schemaVersion, Is.EqualTo("2.0"));
            Assert.That(manifest.schemaVersion, Is.EqualTo("2.0"));

            var simWeaponIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < simCatalog.Weapons.Count; i++) simWeaponIds.Add(simCatalog.Weapons[i].WeaponId);

            var visWeaponIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < visuals.weapons.Count; i++) visWeaponIds.Add(visuals.weapons[i].weaponId);

            var manWeaponIds = new HashSet<string>(StringComparer.Ordinal);
            var manWeaponsById = new Dictionary<string, ManifestWeaponDto>(StringComparer.Ordinal);
            var manFbxNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var manWeaponIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < manifest.weapons.Count; i++)
            {
                ManifestWeaponDto mw = manifest.weapons[i];
                manWeaponIds.Add(mw.weaponId);
                manWeaponsById[mw.weaponId] = mw;
                Assert.That(string.IsNullOrWhiteSpace(mw.fbxName), Is.False,
                    $"weapon_pipeline_manifest.json weapon '{mw.weaponId}' must have a non-empty fbxName.");
                Assert.That(manFbxNames.Add(mw.fbxName), Is.True,
                    $"Duplicate manifest weapon fbxName '{mw.fbxName}' on '{mw.weaponId}'.");
                Assert.That(string.IsNullOrWhiteSpace(mw.iconOutput), Is.False,
                    $"weapon_pipeline_manifest.json weapon '{mw.weaponId}' must have a non-empty iconOutput.");
                Assert.That(manWeaponIcons.Add(mw.iconOutput), Is.True,
                    $"Duplicate manifest weapon iconOutput '{mw.iconOutput}' on '{mw.weaponId}'.");
            }

            Assert.That(visWeaponIds, Is.EquivalentTo(simWeaponIds), "weapon_visuals.json weapons must match weapons.json 1:1.");
            Assert.That(manWeaponIds, Is.EquivalentTo(simWeaponIds), "weapon_pipeline_manifest.json weapons must match weapons.json 1:1.");

            var seenWeaponFbx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenFpPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenWorldPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenWeaponIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < visuals.weapons.Count; i++)
            {
                VisualsWeaponDto vw = visuals.weapons[i];
                Assert.That(string.IsNullOrWhiteSpace(vw.sourceFbxName), Is.False,
                    $"weapon_visuals.json weapon '{vw.weaponId}' must specify a non-empty sourceFbxName.");
                Assert.That(seenWeaponFbx.Add(vw.sourceFbxName), Is.True,
                    $"Duplicate weapon sourceFbxName '{vw.sourceFbxName}' on '{vw.weaponId}'.");
                Assert.That(manFbxNames.Contains(vw.sourceFbxName), Is.True,
                    $"weapon_visuals.json weapon '{vw.weaponId}' references unknown sourceFbxName '{vw.sourceFbxName}' missing from weapon_pipeline_manifest.json.");

                Assert.That(string.IsNullOrWhiteSpace(vw.fpPrefabName), Is.False,
                    $"weapon_visuals.json weapon '{vw.weaponId}' must specify a non-empty fpPrefabName.");
                Assert.That(seenFpPrefabs.Add(vw.fpPrefabName), Is.True,
                    $"Duplicate weapon fpPrefabName '{vw.fpPrefabName}' on '{vw.weaponId}'.");

                Assert.That(string.IsNullOrWhiteSpace(vw.worldPrefabName), Is.False,
                    $"weapon_visuals.json weapon '{vw.weaponId}' must specify a non-empty worldPrefabName.");
                Assert.That(seenWorldPrefabs.Add(vw.worldPrefabName), Is.True,
                    $"Duplicate weapon worldPrefabName '{vw.worldPrefabName}' on '{vw.weaponId}'.");

                Assert.That(string.IsNullOrWhiteSpace(vw.iconResourcePath), Is.False,
                    $"weapon_visuals.json weapon '{vw.weaponId}' must specify a non-empty iconResourcePath.");
                Assert.That(seenWeaponIcons.Add(vw.iconResourcePath), Is.True,
                    $"Duplicate weapon iconResourcePath '{vw.iconResourcePath}' on '{vw.weaponId}'.");

                string iconFile = Path.GetFileName(vw.iconResourcePath) + ".png";
                Assert.That(manWeaponsById[vw.weaponId].iconOutput, Is.EqualTo(iconFile),
                    $"Weapon '{vw.weaponId}' iconResourcePath '{vw.iconResourcePath}' does not match manifest iconOutput '{manWeaponsById[vw.weaponId].iconOutput}'.");
                AssertIconExistsAndMirrored(iconFile, vw.weaponId);
            }

            var simAttIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < simCatalog.Attachments.Count; i++) simAttIds.Add(simCatalog.Attachments[i].ItemId);

            var visAttIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < visuals.attachments.Count; i++) visAttIds.Add(visuals.attachments[i].itemId);

            var manAttIds = new HashSet<string>(StringComparer.Ordinal);
            var manAttsById = new Dictionary<string, ManifestAttachmentDto>(StringComparer.Ordinal);
            var manAttFbxNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var manAttIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < manifest.attachments.Count; i++)
            {
                ManifestAttachmentDto ma = manifest.attachments[i];
                manAttIds.Add(ma.itemId);
                manAttsById[ma.itemId] = ma;
                Assert.That(string.IsNullOrWhiteSpace(ma.fbxName), Is.False,
                    $"weapon_pipeline_manifest.json attachment '{ma.itemId}' must have a non-empty fbxName.");
                Assert.That(manAttFbxNames.Add(ma.fbxName), Is.True,
                    $"Duplicate manifest attachment fbxName '{ma.fbxName}' on '{ma.itemId}'.");
                Assert.That(string.IsNullOrWhiteSpace(ma.iconOutput), Is.False,
                    $"weapon_pipeline_manifest.json attachment '{ma.itemId}' must have a non-empty iconOutput.");
                Assert.That(manAttIcons.Add(ma.iconOutput), Is.True,
                    $"Duplicate manifest attachment iconOutput '{ma.iconOutput}' on '{ma.itemId}'.");
            }

            Assert.That(visAttIds, Is.EquivalentTo(simAttIds), "weapon_visuals.json attachments must match weapons.json 1:1.");
            Assert.That(manAttIds, Is.EquivalentTo(simAttIds), "weapon_pipeline_manifest.json attachments must match weapons.json 1:1.");

            var seenAttFbx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenAttPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenAttIcons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < visuals.attachments.Count; i++)
            {
                VisualsAttachmentDto va = visuals.attachments[i];
                Assert.That(string.IsNullOrWhiteSpace(va.sourceFbxName), Is.False,
                    $"weapon_visuals.json attachment '{va.itemId}' must specify a non-empty sourceFbxName.");
                Assert.That(seenAttFbx.Add(va.sourceFbxName), Is.True,
                    $"Duplicate attachment sourceFbxName '{va.sourceFbxName}' on '{va.itemId}'.");
                Assert.That(manAttFbxNames.Contains(va.sourceFbxName), Is.True,
                    $"weapon_visuals.json attachment '{va.itemId}' references unknown sourceFbxName '{va.sourceFbxName}' missing from weapon_pipeline_manifest.json.");

                Assert.That(string.IsNullOrWhiteSpace(va.prefabName), Is.False,
                    $"weapon_visuals.json attachment '{va.itemId}' must specify a non-empty prefabName.");
                Assert.That(seenAttPrefabs.Add(va.prefabName), Is.True,
                    $"Duplicate attachment prefabName '{va.prefabName}' on '{va.itemId}'.");

                Assert.That(string.IsNullOrWhiteSpace(va.mountAnchorName), Is.False,
                    $"weapon_visuals.json attachment '{va.itemId}' must specify a non-empty mountAnchorName.");

                Assert.That(string.IsNullOrWhiteSpace(va.iconResourcePath), Is.False,
                    $"weapon_visuals.json attachment '{va.itemId}' must specify a non-empty iconResourcePath.");
                Assert.That(seenAttIcons.Add(va.iconResourcePath), Is.True,
                    $"Duplicate attachment iconResourcePath '{va.iconResourcePath}' on '{va.itemId}'.");

                string iconFile = Path.GetFileName(va.iconResourcePath) + ".png";
                Assert.That(manAttsById[va.itemId].iconOutput, Is.EqualTo(iconFile),
                    $"Attachment '{va.itemId}' iconResourcePath '{va.iconResourcePath}' does not match manifest iconOutput '{manAttsById[va.itemId].iconOutput}'.");
                AssertIconExistsAndMirrored(iconFile, va.itemId);
            }
        }

        [Test]
        public void A2_SledgehammerBackpackMount_ClearsPackTopAndMatchesLongMeleeBalance_Issue263()
        {
            Assert.That(File.Exists(VisualsDataPath), Is.True, $"Missing {VisualsDataPath}");
            Assert.That(File.Exists(VisualsResourcesPath), Is.True, $"Missing {VisualsResourcesPath}");
            Assert.That(File.ReadAllBytes(VisualsResourcesPath), Is.EqualTo(File.ReadAllBytes(VisualsDataPath)),
                "Resources/Weapons/weapon_visuals.json must remain byte-identical to Data/weapon_visuals.json.");

            VisualsRootDto visuals = JsonUtility.FromJson<VisualsRootDto>(File.ReadAllText(VisualsDataPath));
            Assert.That(visuals, Is.Not.Null);

            VisualsWeaponDto sledge = null;
            VisualsWeaponDto fireAxe = null;
            for (int i = 0; i < visuals.weapons.Count; i++)
            {
                VisualsWeaponDto w = visuals.weapons[i];
                if (w.weaponId == "melee_sledgehammer") sledge = w;
                else if (w.weaponId == "melee_fire_axe") fireAxe = w;
            }

            Assert.That(sledge, Is.Not.Null, "Missing melee_sledgehammer entry.");
            Assert.That(fireAxe, Is.Not.Null, "Missing melee_fire_axe entry.");
            Assert.That(sledge.worldBackpackPos, Is.Not.Null.And.Count.EqualTo(3));
            Assert.That(sledge.worldBackpackEuler, Is.Not.Null.And.Count.EqualTo(3));
            Assert.That(fireAxe.worldBackpackPos, Is.Not.Null.And.Count.EqualTo(3));

            // WP_Sledgehammer origin is centered in the shaft (-0.440..+0.480m), unlike WP_FireAxe (-0.164..+0.696m).
            // Anchor_Back_Crowbar sits at world Y=1.235m with 5 deg rake (cos 5 deg = 0.9962).
            const float anchorWorldY = 1.235f;
            const float cosRake = 0.9961947f;
            float bpY = sledge.worldBackpackPos[1];
            float sledgeBottomY = anchorWorldY + (-0.440f + bpY) * cosRake;
            float sledgeHeadBottomY = anchorWorldY + (0.380f + bpY) * cosRake;
            float sledgeTopY = anchorWorldY + (0.480f + bpY) * cosRake;
            float sledgeMidY = 0.5f * (sledgeBottomY + sledgeTopY);
            float axeMidY = anchorWorldY + (0.5f * (-0.164f + 0.696f) + fireAxe.worldBackpackPos[1]) * cosRake;

            Assert.That(bpY, Is.GreaterThanOrEqualTo(0.04f).And.LessThanOrEqualTo(0.10f),
                $"Issue #263: melee_sledgehammer worldBackpackPos.y ({bpY:F3}) must be raised to compensate for its centered pivot.");
            Assert.That(sledge.worldBackpackEuler[1], Is.EqualTo(180f).Within(0.01f));
            Assert.That(sledgeHeadBottomY, Is.GreaterThan(1.573f),
                $"Issue #263: sledgehammer head bottom ({sledgeHeadBottomY:F3}m) must clear backpack top (1.573m).");
            Assert.That(sledgeBottomY, Is.GreaterThan(0.82f),
                $"Issue #263: sledgehammer butt ({sledgeBottomY:F3}m) must end near hip/jacket bottom, not near knee.");
            Assert.That(sledgeTopY, Is.LessThan(1.817f),
                $"Issue #263: sledgehammer top ({sledgeTopY:F3}m) should stay below beanie top (1.817m).");
            Assert.That(Mathf.Abs(sledgeMidY - axeMidY), Is.LessThan(0.03f),
                $"Issue #263: sledgehammer midpoint ({sledgeMidY:F3}m) should match fire axe midpoint ({axeMidY:F3}m).");
        }

        private static void AssertIconExistsAndMirrored(string iconFile, string ownerId)
        {
            string artPath = $"{ArtUiRoot}/{iconFile}";
            string resPath = $"{ResourcesUiIconsRoot}/{iconFile}";
            Assert.That(File.Exists(artPath), Is.True, $"Missing Art UI icon '{artPath}' for '{ownerId}'.");
            Assert.That(File.Exists(resPath), Is.True, $"Missing Resources UI icon '{resPath}' for '{ownerId}'.");
            Assert.That(File.ReadAllBytes(resPath), Is.EqualTo(File.ReadAllBytes(artPath)),
                $"Resources icon '{resPath}' must be byte-identical to '{artPath}'.");
        }

        [Test]
        public void B_WeaponV2Shaders_CompileCleanly_WithZeroErrors_AndSrpBatcherSupport()
        {
            string[] shaderNames = { "ZSE/WeaponPBR", "ZSE/ReflexGlass", "ZSE/ReflexReticle" };
            for (int i = 0; i < shaderNames.Length; i++)
            {
                Shader s = Shader.Find(shaderNames[i]);
                Assert.That(s, Is.Not.Null, $"Missing required v2 shader '{shaderNames[i]}'.");
                Assert.That(s.isSupported, Is.True, $"Shader '{shaderNames[i]}' is not supported on current GPU/URP.");
                Assert.That(ShaderUtil.ShaderHasError(s), Is.False, $"Shader '{shaderNames[i]}' has compile errors.");
            }

            Shader weaponPbr = Shader.Find("ZSE/WeaponPBR");
            var probeMat = new Material(weaponPbr);
            try
            {
                Assert.That(probeMat.HasProperty("_MaskMap"), Is.True);
                Assert.That(probeMat.HasProperty("_WearAmount"), Is.True);
                Assert.That(probeMat.HasProperty("_DirtAmount"), Is.True);
                Assert.That(probeMat.HasProperty("_BumpMap"), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probeMat);
            }
            Shader reflexReticle = Shader.Find("ZSE/ReflexReticle");
            var probeReticle = new Material(reflexReticle);
            try
            {
                Assert.That(probeReticle.HasProperty("_ReticleStyle"), Is.True,
                    "ZSE/ReflexReticle must expose _ReticleStyle (0=RedDot, 1=3xACOG, 2=6xMilDot).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probeReticle);
            }
        }

        [Test]
        public void C_FpViktorArms_MeetsPolyBudget_ShadowOff_UpdateWhenOffscreen_AndViktorMaterials()
        {
            string fbxPath = $"{ModelsRoot}/FP_Viktor_Arms.fbx";
            string prefabPath = "Assets/_Project/Resources/Weapons/FP/FP_Viktor_Arms.prefab";

            Assert.That(File.Exists(fbxPath), Is.True, $"Missing {fbxPath}");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, $"Missing built prefab {prefabPath}. Run WeaponVisualAssetBuilder.BuildAll().");

            Assert.That(prefab.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0));
            Assert.That(prefab.GetComponentsInChildren<Light>(true).Length, Is.EqualTo(0));

            SkinnedMeshRenderer[] smrs = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(smrs.Length, Is.GreaterThanOrEqualTo(1), "FP_Viktor_Arms must contain SkinnedMeshRenderer(s).");

            int totalTris = 0;
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                Assert.That(smr.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    $"FP_Viktor_Arms renderer '{smr.name}' must have ShadowCastingMode.Off (BUG-012).");
                Assert.That(smr.updateWhenOffscreen, Is.True,
                    $"FP_Viktor_Arms renderer '{smr.name}' must have updateWhenOffscreen = true.");
                if (smr.sharedMesh != null)
                {
                    totalTris += smr.sharedMesh.triangles.Length / 3;
                }

                AssertCleanMaterials(smr.sharedMaterials, prefabPath);
            }

            Assert.That(totalTris, Is.InRange(1800, 5500),
                $"FP_Viktor_Arms tri count ({totalTris}) outside budget [1800, 5500].");

            Assert.That(FindDescendant(prefab.transform, "mixamorig:RightArm"), Is.Not.Null);
            Assert.That(FindDescendant(prefab.transform, "mixamorig:RightForeArm"), Is.Not.Null);
            Assert.That(FindDescendant(prefab.transform, "mixamorig:RightHand"), Is.Not.Null);
            Assert.That(FindDescendant(prefab.transform, "mixamorig:LeftArm"), Is.Not.Null);
            Assert.That(FindDescendant(prefab.transform, "mixamorig:LeftForeArm"), Is.Not.Null);
            Assert.That(FindDescendant(prefab.transform, "mixamorig:LeftHand"), Is.Not.Null);
        }

        [Test]
        public void D_AllWeaponAndModPrefabs_PassHygiene_AnchorContracts_PolyBudgets_AndVramGuardrail()
        {
            VisualsRootDto visuals = JsonUtility.FromJson<VisualsRootDto>(File.ReadAllText(VisualsDataPath));
            ManifestRootDto manifest = JsonUtility.FromJson<ManifestRootDto>(File.ReadAllText(ManifestPath));

            var manifestWeapons = new Dictionary<string, ManifestWeaponDto>(StringComparer.Ordinal);
            var manifestWeaponsByFbx = new Dictionary<string, ManifestWeaponDto>(StringComparer.Ordinal);
            for (int i = 0; i < manifest.weapons.Count; i++)
            {
                ManifestWeaponDto mwEntry = manifest.weapons[i];
                manifestWeapons[mwEntry.weaponId] = mwEntry;
                if (!string.IsNullOrWhiteSpace(mwEntry.fbxName))
                {
                    manifestWeaponsByFbx[mwEntry.fbxName] = mwEntry;
                }
            }

            var manifestAtts = new Dictionary<string, ManifestAttachmentDto>(StringComparer.Ordinal);
            var manifestAttsByFbx = new Dictionary<string, ManifestAttachmentDto>(StringComparer.Ordinal);
            for (int i = 0; i < manifest.attachments.Count; i++)
            {
                ManifestAttachmentDto maEntry = manifest.attachments[i];
                manifestAtts[maEntry.itemId] = maEntry;
                if (!string.IsNullOrWhiteSpace(maEntry.fbxName))
                {
                    manifestAttsByFbx[maEntry.fbxName] = maEntry;
                }
            }

            for (int i = 0; i < visuals.weapons.Count; i++)
            {
                VisualsWeaponDto w = visuals.weapons[i];
                string fpPath = $"Assets/_Project/Resources/Weapons/FP/{w.fpPrefabName}.prefab";
                string worldPath = $"Assets/_Project/Resources/Weapons/World/{w.worldPrefabName}.prefab";
                GameObject fpPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fpPath);
                GameObject worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(worldPath);
                Assert.That(fpPrefab, Is.Not.Null, $"Missing FP prefab {fpPath}");
                Assert.That(worldPrefab, Is.Not.Null, $"Missing World prefab {worldPath}");

                AssertPrefabHygiene(fpPrefab, fpPath, mustShadowOff: true);
                AssertPrefabHygiene(worldPrefab, worldPath, mustShadowOff: false);

                if (w.assetVersion >= 2)
                {
                    if (!manifestWeapons.TryGetValue(w.weaponId, out ManifestWeaponDto mw))
                    {
                        Assert.That(manifestWeaponsByFbx.TryGetValue(w.sourceFbxName, out mw), Is.True,
                            $"Missing manifest entry for v2 weapon '{w.weaponId}' (sourceFbxName='{w.sourceFbxName}').");
                    }
                    AssertV2Contracts(fpPrefab, fpPath, mw.polyBudget, mw.requiredAnchors);
                    AssertV2Contracts(worldPrefab, worldPath, mw.polyBudget, mw.requiredAnchors);
                }
            }

            for (int i = 0; i < visuals.attachments.Count; i++)
            {
                VisualsAttachmentDto a = visuals.attachments[i];
                Assert.That(string.IsNullOrWhiteSpace(a.prefabName), Is.False,
                    $"Attachment '{a.itemId}' must specify a non-empty prefabName.");
                Assert.That(string.IsNullOrWhiteSpace(a.mountAnchorName), Is.False,
                    $"Attachment '{a.itemId}' must specify a non-empty mountAnchorName.");

                string modPath = $"Assets/_Project/Resources/Weapons/Mods/{a.prefabName}.prefab";
                GameObject modPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modPath);
                Assert.That(modPrefab, Is.Not.Null, $"Missing Mod prefab {modPath}");

                AssertPrefabHygiene(modPrefab, modPath, mustShadowOff: true);
                if (a.assetVersion >= 2)
                {
                    if (!manifestAtts.TryGetValue(a.itemId, out ManifestAttachmentDto ma))
                    {
                        Assert.That(manifestAttsByFbx.TryGetValue(a.sourceFbxName, out ma), Is.True,
                            $"Missing manifest entry for v2 attachment '{a.itemId}' (sourceFbxName='{a.sourceFbxName}').");
                    }
                    AssertV2Contracts(modPrefab, modPath, ma.polyBudget, ma.requiredAnchors);
                }
            }

            if (Directory.Exists(WeaponTexRoot))
            {
                string[] pngs = Directory.GetFiles(WeaponTexRoot, "*.png", SearchOption.TopDirectoryOnly);
                long totalEditorBytes = 0;
                for (int i = 0; i < pngs.Length; i++)
                {
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(pngs[i].Replace("\\", "/"));
                    if (tex != null)
                    {
                        totalEditorBytes += Profiler.GetRuntimeMemorySizeLong(tex);
                    }
                }

                double estGpuMb = (totalEditorBytes * 0.5) / (1024.0 * 1024.0);
                Assert.That(estGpuMb, Is.LessThanOrEqualTo(64.0),
                    $"Weapon v2 estimated GPU texture VRAM ({estGpuMb:F2} MB) exceeds 64 MB guardrail.");
            }
        }

        private static void AssertPrefabHygiene(GameObject prefab, string path, bool mustShadowOff)
        {
            Assert.That(prefab.GetComponentsInChildren<Light>(true).Length, Is.EqualTo(0),
                $"{path} must contain 0 Light components.");
            Assert.That(prefab.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0),
                $"{path} must contain 0 Collider components.");

            Renderer[] rends = prefab.GetComponentsInChildren<Renderer>(true);
            Assert.That(rends.Length, Is.GreaterThan(0), $"{path} has no renderers.");
            for (int i = 0; i < rends.Length; i++)
            {
                if (mustShadowOff)
                {
                    Assert.That(rends[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                        $"{path} renderer '{rends[i].name}' must have ShadowCastingMode.Off.");
                }

                AssertCleanMaterials(rends[i].sharedMaterials, path);
            }
        }

        private static void AssertCleanMaterials(Material[] mats, string ownerPath)
        {
            Assert.That(mats, Is.Not.Null);
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                Assert.That(m, Is.Not.Null, $"{ownerPath} has null material slot.");
                Assert.That(m.name, Does.Not.Contain("Default-Material").IgnoreCase, $"{ownerPath} uses Default-Material.");
                Assert.That(m.shader, Is.Not.Null);
                Assert.That(m.shader.name, Does.Not.Contain("Error").IgnoreCase, $"{ownerPath} material '{m.name}' has error shader.");

                if (m.HasProperty("_BumpMap"))
                {
                    Texture bump = m.GetTexture("_BumpMap");
                    if (bump != null)
                    {
                        Assert.That(bump.name, Does.Not.Contain("Plaster").IgnoreCase,
                            $"{ownerPath} material '{m.name}' uses forbidden plaster normal '{bump.name}'.");
                    }
                }
            }
        }

        private static void AssertV2Contracts(GameObject prefab, string path, PolyBudgetDto budget, List<string> requiredAnchors)
        {
            MeshFilter[] mfs = prefab.GetComponentsInChildren<MeshFilter>(true);
            int totalTris = 0;
            bool hasWeaponPbr = false;
            for (int i = 0; i < mfs.Length; i++)
            {
                Mesh mesh = mfs[i].sharedMesh;
                if (mesh == null) continue;
                totalTris += mesh.triangles.Length / 3;
                Assert.That(mesh.uv != null && mesh.uv.Length == mesh.vertexCount, Is.True,
                    $"{path} mesh '{mesh.name}' missing UVs.");
            }

            if (budget != null && budget.maxTris > 0)
            {
                Assert.That(totalTris, Is.InRange(budget.minTris, budget.maxTris),
                    $"{path} tri count {totalTris} outside manifest budget [{budget.minTris}, {budget.maxTris}].");
            }

            if (requiredAnchors != null)
            {
                for (int i = 0; i < requiredAnchors.Count; i++)
                {
                    string ancName = requiredAnchors[i];
                    if (string.IsNullOrEmpty(ancName)) continue;
                    Transform anc = FindDescendant(prefab.transform, ancName);
                    Assert.That(anc, Is.Not.Null, $"{path} missing required v2 anchor '{ancName}'.");
                    Assert.That(Vector3.Distance(anc.localScale, Vector3.one), Is.LessThan(0.01f),
                        $"{path} anchor '{ancName}' must have unit localScale (got {anc.localScale}).");
                }
            }

            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.shader != null && string.Equals(m.shader.name, "ZSE/WeaponPBR", StringComparison.Ordinal))
                    {
                        hasWeaponPbr = true;
                    }
                }
            }

            Assert.That(hasWeaponPbr, Is.True, $"{path} (v2) must use ZSE/WeaponPBR material.");
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
            return null;
        }
    }
}
#endif
