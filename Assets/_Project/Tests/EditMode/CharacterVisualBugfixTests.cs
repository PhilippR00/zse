#if UNITY_EDITOR
using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Regression tests for character visual bugfixes:
    /// - #159 Survivor back-of-head skull intact (not collapsed vertically behind ear) and headgear blendshape guard.
    /// - #162 Zombie neck skin topology intact across all 9 zombie FBXs (no stretched shard triangles).
    /// - #163 Runner zombies wear vivid signal-red T-shirts in baked textures, materials, and runtime MPB tinting.
    /// - #266 Survivor left &amp; right shoulder patches intact, symmetric, non-collapsed, and outward-facing.
    /// </summary>
    [TestFixture]
    public sealed class CharacterVisualBugfixTests
    {
        private const string CharacterModelsDir = "Assets/_Project/Art/Models/CharactersAndWeapons";
        private const string CharacterTexturesDir = "Assets/_Project/Art/Textures/Characters";
        private const string CharacterMaterialsDir = "Assets/_Project/Art/Materials/Characters";
        private const string SurvivorFbxPath = CharacterModelsDir + "/Char_Survivor_Hub.fbx";

        private static readonly string[] ZombieFbxNames =
        {
            "Char_Zombie_Walker_MaleA.fbx",
            "Char_Zombie_Walker_FemaleA.fbx",
            "Char_Zombie_Walker_MaleB.fbx",
            "Char_Zombie_Runner_Male.fbx",
            "Char_Zombie_Runner_Female.fbx",
            "Char_Zombie_Howler.fbx",
            "Char_Zombie_Riot.fbx",
            "Char_Zombie_Crawler.fbx",
            "Char_Zombie_Bruiser.fbx"
        };

        [Test]
        public void SurvivorBackOfHead_IsNotCollapsedOrSlicedOff_Issue159()
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
            Assert.That(fbx, Is.Not.Null, $"Missing '{SurvivorFbxPath}'.");

            SkinnedMeshRenderer headSmr = FindSkinnedMeshByPrefix(fbx, "L0_Body_HeadHands_LOD0");
            Assert.That(headSmr, Is.Not.Null, "Missing L0_Body_HeadHands_LOD0 SkinnedMeshRenderer.");
            Assert.That(headSmr.sharedMesh, Is.Not.Null);

            Animator anim = fbx.GetComponentInChildren<Animator>(true);
            Assert.That(anim, Is.Not.Null);
            Transform headBone = anim.GetBoneTransform(HumanBodyBones.Head);
            Transform neckBone = anim.GetBoneTransform(HumanBodyBones.Neck);
            Assert.That(headBone, Is.Not.Null);
            Assert.That(neckBone, Is.Not.Null);

            Mesh mesh = headSmr.sharedMesh;
            int headMatIndex = FindMaterialIndexContaining(headSmr.sharedMaterials, "_Head");
            Assert.That(headMatIndex, Is.GreaterThanOrEqualTo(0), "Missing Mat_Char_V3_Viktor_Head material slot.");

            int[] tris = mesh.GetTriangles(headMatIndex);
            Vector3[] verts = mesh.vertices;

            float headLocalY = headSmr.transform.InverseTransformPoint(headBone.position).y;
            float headLocalZ = headSmr.transform.InverseTransformPoint(headBone.position).z;
            float neckLocalY = headSmr.transform.InverseTransformPoint(neckBone.position).y;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            int rearSkullVerts = 0;

            for (int i = 0; i < tris.Length; i++)
            {
                Vector3 v = verts[tris[i]];
                if (v.y >= neckLocalY && v.y <= headLocalY + 0.14f)
                {
                    if (v.z < minZ) minZ = v.z;
                    if (v.z > maxZ) maxZ = v.z;
                    // Unity +Z is forward, -Z is back of head.
                    if (v.z < headLocalZ - 0.05f)
                    {
                        rearSkullVerts++;
                    }
                }
            }

            float headDepth = maxZ - minZ;
            Assert.That(headDepth, Is.GreaterThan(0.18f),
                $"Survivor head depth ({headDepth:F3}m) is too shallow — back of skull may be collapsed (#159).");
            Assert.That(rearSkullVerts, Is.GreaterThan(150),
                $"Expected intact rear-skull/neck vertices behind head center, found {rearSkullVerts} (#159).");
        }

        [Test]
        public void SurvivorAppearanceRig_DoesNotCompressHairWhenHeadgearMissing_Issue159()
        {
            Type rigType = Type.GetType("ZSE.Game.Runtime.SurvivorAppearanceRig, ZSE.Game.Runtime", false);
            Assert.That(rigType, Is.Not.Null, "Could not resolve ZSE.Game.Runtime.SurvivorAppearanceRig.");

            GameObject root = new GameObject("TestSurvivorRig");
            try
            {
                Component rig = root.AddComponent(rigType);
                string layer0Name = (string)rigType.GetField("Layer0BodyName")?.GetRawConstantValue() ?? "L0_Body_HeadHands_LOD0";
                string blendShapeName = (string)rigType.GetField("BlendShapeCompressedHair")?.GetRawConstantValue() ?? "Compressed_Hair";
                var setVisMethod = rigType.GetMethod("SetLayerVisibility");
                var weightProp = rigType.GetProperty("HairCompressedBlendShapeWeight");
                Assert.That(setVisMethod, Is.Not.Null);
                Assert.That(weightProp, Is.Not.Null);

                GameObject bodyGo = new GameObject(layer0Name);
                bodyGo.transform.SetParent(root.transform, false);

                SkinnedMeshRenderer smr = bodyGo.AddComponent<SkinnedMeshRenderer>();
                Mesh m = new Mesh();
                m.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
                m.triangles = new[] { 0, 1, 2 };
                m.AddBlendShapeFrame(blendShapeName, 100f,
                    new[] { Vector3.zero, Vector3.zero, Vector3.zero }, null, null);
                smr.sharedMesh = m;

                // Headgear object intentionally absent -> Compressed_Hair must remain 0.
                setVisMethod.Invoke(rig, new object[] { true, false, false, true });
                Assert.That((float)weightProp.GetValue(rig), Is.EqualTo(0f).Within(0.01f),
                    "Compressed_Hair must stay at 0 when no headgear layer mesh is present.");

                UnityEngine.Object.DestroyImmediate(m);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AllZombieV3FbxModels_HaveIntactNeckSkinWithoutLongShardEdges_Issue162()
        {
            for (int z = 0; z < ZombieFbxNames.Length; z++)
            {
                string fbxPath = CharacterModelsDir + "/" + ZombieFbxNames[z];
                GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                Assert.That(fbx, Is.Not.Null, $"Missing '{fbxPath}'.");

                SkinnedMeshRenderer l0Smr = FindSkinnedMeshByPrefix(fbx, "L0_");
                Assert.That(l0Smr, Is.Not.Null, $"{ZombieFbxNames[z]}: missing L0_* SkinnedMeshRenderer.");

                Animator anim = fbx.GetComponentInChildren<Animator>(true);
                Assert.That(anim, Is.Not.Null, $"{ZombieFbxNames[z]}: missing Animator.");
                Transform neckBone = anim.GetBoneTransform(HumanBodyBones.Neck);
                Transform headBone = anim.GetBoneTransform(HumanBodyBones.Head);
                Assert.That(neckBone, Is.Not.Null);
                Assert.That(headBone, Is.Not.Null);

                Mesh mesh = l0Smr.sharedMesh;
                int skinMatIdx = FindMaterialIndexContaining(l0Smr.sharedMaterials, "_Head");
                Assert.That(skinMatIdx, Is.GreaterThanOrEqualTo(0), $"{ZombieFbxNames[z]}: missing _Head skin slot.");

                int[] tris = mesh.GetTriangles(skinMatIdx);
                Vector3[] verts = mesh.vertices;
                float neckY = l0Smr.transform.InverseTransformPoint(neckBone.position).y;
                float neckZ = l0Smr.transform.InverseTransformPoint(neckBone.position).z;
                float headY = l0Smr.transform.InverseTransformPoint(headBone.position).y;

                float maxNeckEdge = 0f;
                int backNeckTris = 0;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]];
                    Vector3 b = verts[tris[i + 1]];
                    Vector3 c = verts[tris[i + 2]];
                    Vector3 center = (a + b + c) / 3f;
                    if (center.y < neckY - 0.10f || center.y > headY + 0.06f || Mathf.Abs(center.x) > 0.12f)
                    {
                        continue;
                    }

                    // Unity -Z is back of neck; inspect the actual neck band (neckY-0.05..headY+0.02) on back/side.
                    if (center.z <= neckZ + 0.02f && center.y >= neckY - 0.05f && center.y <= headY + 0.02f)
                    {
                        if (center.z < neckZ - 0.02f)
                        {
                            backNeckTris++;
                        }

                        maxNeckEdge = Mathf.Max(maxNeckEdge, Vector3.Distance(a, b));
                        maxNeckEdge = Mathf.Max(maxNeckEdge, Vector3.Distance(b, c));
                        maxNeckEdge = Mathf.Max(maxNeckEdge, Vector3.Distance(c, a));
                    }
                }

                Assert.That(backNeckTris, Is.GreaterThanOrEqualTo(12),
                    $"{ZombieFbxNames[z]}: back-of-neck skin triangles collapsed ({backNeckTris}) (#162).");
                // Long hanging hair cards on Howler/Crawler share the _Head atlas (~0.10-0.125m); broken #162 skin shards were 0.18-0.30m.
                Assert.That(maxNeckEdge, Is.LessThan(0.145f),
                    $"{ZombieFbxNames[z]}: stretched neck skin shard edge detected ({maxNeckEdge:F3}m) (#162).");
            }
        }

        [Test]
        public void RunnerTextures_HaveBrightSignalRedTShirt_AndBalancedMaterials_Issue163()
        {
            string[] runnerShortNames = { "RunnerM", "RunnerF" };
            for (int i = 0; i < runnerShortNames.Length; i++)
            {
                string shortName = runnerShortNames[i];
                string albPath = $"{CharacterTexturesDir}/T_Char_V3_{shortName}_Outfit_Albedo.png";
                string zonePath = $"{CharacterTexturesDir}/T_Char_V3_{shortName}_Outfit_ZoneMask.png";
                string matPath = $"{CharacterMaterialsDir}/Mat_Char_V3_{shortName}_Outfit.mat";

                Assert.That(File.Exists(albPath), Is.True, $"Missing '{albPath}'.");
                Assert.That(File.Exists(zonePath), Is.True, $"Missing '{zonePath}'.");
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                Assert.That(mat, Is.Not.Null, $"Missing '{matPath}'.");
                Assert.That(mat.GetColor("_BaseColor"), Is.EqualTo(Color.white),
                    $"{shortName} material _BaseColor must be white so ZSE/CharacterPBR preserves the baked signal-red shirt.");
                Assert.That(mat.GetFloat("_AlbedoGain"), Is.InRange(1.0f, 1.25f));

                Texture2D albTex = LoadReadablePng(albPath);
                Texture2D zoneTex = LoadReadablePng(zonePath);
                try
                {
                    Color[] albPx = albTex.GetPixels();
                    Color[] zonePx = zoneTex.GetPixels();
                    int zw = zoneTex.width;
                    int zh = zoneTex.height;
                    int aw = albTex.width;
                    int ah = albTex.height;

                    int sampleCount = 0;
                    double sumR = 0.0, sumG = 0.0, sumB = 0.0;
                    for (int y = 0; y < zh; y += 2)
                    {
                        for (int x = 0; x < zw; x += 2)
                        {
                            Color zc = zonePx[y * zw + x];
                            if (zc.r > 0.85f && zc.g < 0.15f && zc.b < 0.15f)
                            {
                                int ax = Mathf.Clamp((int)((x / (float)zw) * aw), 0, aw - 1);
                                int ay = Mathf.Clamp((int)((y / (float)zh) * ah), 0, ah - 1);
                                Color ac = albPx[ay * aw + ax];
                                sumR += ac.r;
                                sumG += ac.g;
                                sumB += ac.b;
                                sampleCount++;
                            }
                        }
                    }

                    Assert.That(sampleCount, Is.GreaterThan(500), $"{shortName}: expected ZoneMask.R shirt pixels.");
                    double avgR = sumR / sampleCount;
                    double avgG = sumG / sampleCount;
                    double avgB = sumB / sampleCount;
                    Assert.That(avgR, Is.GreaterThan(0.65),
                        $"{shortName}: T-shirt average R={avgR:F3} is not bright signal red (#163).");
                    Assert.That(avgG, Is.LessThan(0.28),
                        $"{shortName}: T-shirt average G={avgG:F3} is too washed out / grey (#163).");
                    Assert.That(avgB, Is.LessThan(0.28),
                        $"{shortName}: T-shirt average B={avgB:F3} is too washed out / grey (#163).");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(albTex);
                    UnityEngine.Object.DestroyImmediate(zoneTex);
                }
            }
        }

        [Test]
        public void ZombieVisualVariationPresenter_PreservesSignalRedOnRunner_Issue163()
        {
            Type presenterType = Type.GetType("ZSE.Game.Runtime.ZombieVisualVariationPresenter, ZSE.Game.Runtime", false);
            Assert.That(presenterType, Is.Not.Null, "Could not resolve ZSE.Game.Runtime.ZombieVisualVariationPresenter.");

            Shader charPbr = Shader.Find("ZSE/CharacterPBR");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(charPbr, Is.Not.Null);
            Assert.That(urpLit, Is.Not.Null);

            GameObject go = new GameObject("RunnerVisualTest");
            Material pbrMat = new Material(charPbr) { name = "Mat_Char_V3_RunnerM_Outfit" };
            Material litMat = new Material(urpLit) { name = "Mat_Legacy_Runner_Top" };
            object presenterObj = Activator.CreateInstance(presenterType);
            Assert.That(presenterObj, Is.Not.Null);
            var applyMethod = presenterType.GetMethod("ApplyProfile");
            var lastTintProp = presenterType.GetProperty("LastClothingTint");
            var lastDirtProp = presenterType.GetProperty("LastDirtAmount");
            var lastBloodProp = presenterType.GetProperty("LastBloodAmount");
            Assert.That(applyMethod, Is.Not.Null);
            Assert.That(lastTintProp, Is.Not.Null);
            Assert.That(lastDirtProp, Is.Not.Null);
            Assert.That(lastBloodProp, Is.Not.Null);
            try
            {
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                ZombieVisualProfile profile = ZombieVisualVariantPlanner.BuildProfile(
                    EnemyArchetype.Runner, seed: 4242, context: ZombieSpawnContext.OutdoorStreet);

                mr.sharedMaterials = new[] { pbrMat };
                applyMethod.Invoke(presenterObj, new object[] { profile, go.transform, Vector3.one, Vector3.zero, null, new Renderer[] { mr } });
                Assert.That((Color)lastTintProp.GetValue(presenterObj), Is.EqualTo(Color.white),
                    "Runner on ZSE/CharacterPBR must keep _BaseColor=white so baked signal red is not darkened.");
                Assert.That((float)lastDirtProp.GetValue(presenterObj), Is.LessThanOrEqualTo(0.15f),
                    "Runner outfit dirt must stay capped so bright red T-shirt stays readable.");
                Assert.That((float)lastBloodProp.GetValue(presenterObj), Is.LessThanOrEqualTo(0.17f),
                    "Runner outfit blood must stay capped so bright red T-shirt stays readable.");

                mr.sharedMaterials = new[] { litMat };
                applyMethod.Invoke(presenterObj, new object[] { profile, go.transform, Vector3.one, Vector3.zero, null, new Renderer[] { mr } });
                Color legacyTint = (Color)lastTintProp.GetValue(presenterObj);
                Assert.That(legacyTint.r, Is.GreaterThan(0.80f));
                Assert.That(legacyTint.g, Is.LessThan(0.25f));
                Assert.That(legacyTint.b, Is.LessThan(0.25f));
            }
            finally
            {
                if (presenterObj is IDisposable disp)
                {
                    disp.Dispose();
                }

                UnityEngine.Object.DestroyImmediate(pbrMat);
                UnityEngine.Object.DestroyImmediate(litMat);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SurvivorShoulderPatches_AreSymmetric_Intact_AndOutwardFacing_Issue266()
        {
            string zonePath = $"{CharacterTexturesDir}/T_Char_V3_Viktor_Outfit_ZoneMask.png";
            Assert.That(File.Exists(SurvivorFbxPath), Is.True, $"Missing '{SurvivorFbxPath}'.");
            Assert.That(File.Exists(zonePath), Is.True, $"Missing '{zonePath}'.");

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
            Assert.That(fbx, Is.Not.Null, $"Could not load '{SurvivorFbxPath}'.");

            SkinnedMeshRenderer l2Smr = FindSkinnedMeshByPrefix(fbx, "L2_Outer_FieldJacket_LOD0");
            Assert.That(l2Smr, Is.Not.Null, "Missing L2_Outer_FieldJacket_LOD0 SkinnedMeshRenderer.");
            Mesh mesh = l2Smr.sharedMesh;
            Assert.That(mesh, Is.Not.Null);

            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uvs = mesh.uv;
            int[] tris = mesh.triangles;
            Assert.That(uvs.Length, Is.EqualTo(verts.Length), "L2 mesh must expose UV0 matching vertices.");
            Assert.That(normals.Length, Is.EqualTo(verts.Length), "L2 mesh must expose vertex normals.");

            Texture2D zoneTex = LoadReadablePng(zonePath);
            try
            {
                int leftTris = 0, rightTris = 0;
                Bounds leftBounds = default, rightBounds = default;
                bool hasLeft = false, hasRight = false;
                float leftOuterAbsX = -1f, rightOuterAbsX = -1f;
                Vector3 leftOuterNormal = Vector3.zero, rightOuterNormal = Vector3.zero;
                float leftMaxEdge = 0f, rightMaxEdge = 0f;

                for (int i = 0; i < tris.Length; i += 3)
                {
                    int ia = tris[i];
                    int ib = tris[i + 1];
                    int ic = tris[i + 2];
                    Vector2 uvC = (uvs[ia] + uvs[ib] + uvs[ic]) / 3f;
                    Color zc = zoneTex.GetPixelBilinear(uvC.x, uvC.y);
                    // GearZone_PatchFabric writes pure blue (0, 0, 1) into ZoneMask.
                    if (zc.b < 0.85f || zc.r > 0.15f || zc.g > 0.15f)
                    {
                        continue;
                    }

                    Vector3 a = fbx.transform.InverseTransformPoint(l2Smr.transform.TransformPoint(verts[ia]));
                    Vector3 b = fbx.transform.InverseTransformPoint(l2Smr.transform.TransformPoint(verts[ib]));
                    Vector3 c = fbx.transform.InverseTransformPoint(l2Smr.transform.TransformPoint(verts[ic]));
                    float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                    if (area < 1e-6f)
                    {
                        continue;
                    }

                    Vector3 center = (a + b + c) / 3f;
                    Vector3 avgN = fbx.transform.InverseTransformDirection(
                        l2Smr.transform.TransformDirection(normals[ia] + normals[ib] + normals[ic])).normalized;
                    float maxEdge = Mathf.Max(
                        Vector3.Distance(a, b),
                        Mathf.Max(Vector3.Distance(b, c), Vector3.Distance(c, a)));

                    if (center.x >= 0f)
                    {
                        leftTris++;
                        if (!hasLeft) { leftBounds = new Bounds(a, Vector3.zero); hasLeft = true; }
                        leftBounds.Encapsulate(a); leftBounds.Encapsulate(b); leftBounds.Encapsulate(c);
                        if (maxEdge > leftMaxEdge) leftMaxEdge = maxEdge;
                        if (Mathf.Abs(center.x) > leftOuterAbsX)
                        {
                            leftOuterAbsX = Mathf.Abs(center.x);
                            leftOuterNormal = avgN;
                        }
                    }
                    else
                    {
                        rightTris++;
                        if (!hasRight) { rightBounds = new Bounds(a, Vector3.zero); hasRight = true; }
                        rightBounds.Encapsulate(a); rightBounds.Encapsulate(b); rightBounds.Encapsulate(c);
                        if (maxEdge > rightMaxEdge) rightMaxEdge = maxEdge;
                        if (Mathf.Abs(center.x) > rightOuterAbsX)
                        {
                            rightOuterAbsX = Mathf.Abs(center.x);
                            rightOuterNormal = avgN;
                        }
                    }
                }

                Assert.That(hasLeft && hasRight, Is.True, "Both upper-arm shoulder patches must exist in L2 (#266).");
                Assert.That(leftTris, Is.GreaterThanOrEqualTo(40), $"Left patch fabric triangles collapsed ({leftTris}) (#266).");
                Assert.That(rightTris, Is.GreaterThanOrEqualTo(40), $"Right patch fabric triangles collapsed ({rightTris}) (#266).");

                // Outermost fabric face normals must point strictly outward (+X on x>=0 side, -X on x<0 side).
                // Catches inverted basis winding (patch_x = patch_z.cross(-patch_n)) that backface-culled patches in Unity.
                Assert.That(leftOuterNormal.x, Is.GreaterThan(0.45f),
                    $"Left (+X) shoulder patch outermost normal points inward/skewed ({leftOuterNormal}) (#266).");
                Assert.That(rightOuterNormal.x, Is.LessThan(-0.45f),
                    $"Right (-X) shoulder patch outermost normal points inward/skewed ({rightOuterNormal}) (#266).");

                // No protruding razor-fin shards; symmetric height/width/depth across both sleeves.
                Assert.That(leftBounds.size.y, Is.InRange(0.030f, 0.055f), $"Left patch height abnormal ({leftBounds.size.y:F4}m) (#266).");
                Assert.That(rightBounds.size.y, Is.InRange(0.030f, 0.055f), $"Right patch height abnormal ({rightBounds.size.y:F4}m) (#266).");
                Assert.That(Mathf.Abs(leftBounds.size.x - rightBounds.size.x), Is.LessThan(0.008f),
                    $"Left/Right patch X-thickness asymmetric ({leftBounds.size.x:F4} vs {rightBounds.size.x:F4}) (#266).");
                Assert.That(Mathf.Abs(leftBounds.size.y - rightBounds.size.y), Is.LessThan(0.008f),
                    $"Left/Right patch height asymmetric ({leftBounds.size.y:F4} vs {rightBounds.size.y:F4}) (#266).");
                Assert.That(Mathf.Abs(leftBounds.size.z - rightBounds.size.z), Is.LessThan(0.008f),
                    $"Left/Right patch width asymmetric ({leftBounds.size.z:F4} vs {rightBounds.size.z:F4}) (#266).");
                Assert.That(leftMaxEdge, Is.LessThan(0.065f), $"Left patch has stretched shard edge ({leftMaxEdge:F4}m) (#266).");
                Assert.That(rightMaxEdge, Is.LessThan(0.065f), $"Right patch has stretched shard edge ({rightMaxEdge:F4}m) (#266).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(zoneTex);
            }
        }

        private static Texture2D LoadReadablePng(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
            Assert.That(tex.LoadImage(bytes, markNonReadable: false), Is.True, $"Failed to decode '{path}'.");
            return tex;
        }

        private static SkinnedMeshRenderer FindSkinnedMeshByPrefix(GameObject root, string prefix)
        {
            SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] != null && smrs[i].name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return smrs[i];
                }
            }

            return null;
        }

        private static int FindMaterialIndexContaining(Material[] mats, string token)
        {
            if (mats == null) return -1;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
#endif
