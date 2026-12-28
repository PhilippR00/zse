#if UNITY_EDITOR
using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Issue #92 + Zombies v3: Static hitbox audit of all 11 zombie prefabs (9 variants + 2 back-compat aliases,
    /// Prefabs + Resources copies). Uses only prefab GameObjects/Colliders/Animators, SerializedObject and reflection
    /// so this file never references ZSE.Game.Runtime types directly (EditMode asmdef + headless csproj compatibility).
    /// </summary>
    [TestFixture]
    public sealed class ZombieHitboxAuditTests
    {
        private const string RuntimeAssemblyName = "ZSE.Game.Runtime";

        private struct ZombiePrefabSpec
        {
            public string SuffixName;
            public int ArchetypeIndex;
            public int VariantIndex;
        }

        private static ZombiePrefabSpec[] GetPrefabSpecs()
        {
            return new[]
            {
                new ZombiePrefabSpec { SuffixName = "Walker_MaleA", ArchetypeIndex = (int)EnemyArchetype.Walker, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Walker_FemaleA", ArchetypeIndex = (int)EnemyArchetype.Walker, VariantIndex = 1 },
                new ZombiePrefabSpec { SuffixName = "Walker_MaleB", ArchetypeIndex = (int)EnemyArchetype.Walker, VariantIndex = 2 },
                new ZombiePrefabSpec { SuffixName = "Walker", ArchetypeIndex = (int)EnemyArchetype.Walker, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Runner_Male", ArchetypeIndex = (int)EnemyArchetype.Runner, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Runner_Female", ArchetypeIndex = (int)EnemyArchetype.Runner, VariantIndex = 1 },
                new ZombiePrefabSpec { SuffixName = "Runner", ArchetypeIndex = (int)EnemyArchetype.Runner, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Howler", ArchetypeIndex = (int)EnemyArchetype.Howler, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Riot", ArchetypeIndex = (int)EnemyArchetype.Riot, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Crawler", ArchetypeIndex = (int)EnemyArchetype.Crawler, VariantIndex = 0 },
                new ZombiePrefabSpec { SuffixName = "Bruiser", ArchetypeIndex = (int)EnemyArchetype.Bruiser, VariantIndex = 0 }
            };
        }

        private static object[] PrefabCases()
        {
            ZombiePrefabSpec[] specs = GetPrefabSpecs();
            var cases = new object[specs.Length * 2];
            for (int i = 0; i < specs.Length; i++)
            {
                cases[i * 2] = new object[] { specs[i].SuffixName, "Prefabs/Enemies", specs[i].ArchetypeIndex };
                cases[(i * 2) + 1] = new object[] { specs[i].SuffixName, "Resources/Enemies", specs[i].ArchetypeIndex };
            }

            return cases;
        }

        [TestCaseSource(nameof(PrefabCases))]
        public void ZombiePrefab_TorsoCapsuleBelowSkull_HumanoidBonesForBoneHitboxes_AndCleanColliderSetup(
            string archetypeName,
            string folder,
            int archetypeIndex)
        {
            string path = $"Assets/_Project/{folder}/Zombie_{archetypeName}.prefab";
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(path), Is.Not.Null, $"Missing prefab {path}");

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                CapsuleCollider[] rootCapsules = root.GetComponents<CapsuleCollider>();
                Assert.That(rootCapsules.Length, Is.EqualTo(1), $"{path}: exactly one torso CapsuleCollider on the root.");
                CapsuleCollider torso = rootCapsules[0];
                Assert.That(torso.isTrigger, Is.False, $"{path}: torso capsule must be solid for hitscan.");
                Assert.That(torso.enabled, Is.True);
                Assert.That(torso.direction, Is.EqualTo(1), $"{path}: torso capsule must be vertical (Y).");
                Assert.That(Mathf.Abs(torso.center.x) + Mathf.Abs(torso.center.z), Is.LessThan(0.001f));
                Assert.That(torso.radius, Is.InRange(0.25f, 0.50f), $"{path}: torso radius must stay fair (no giant hitbox).");

                Animator anim = root.GetComponentInChildren<Animator>(true);
                Assert.That(anim, Is.Not.Null, $"{path}: missing Animator.");
                Assert.That(anim.avatar, Is.Not.Null);
                Assert.That(anim.avatar.isValid && anim.avatar.isHuman, Is.True, $"{path}: needs a valid Humanoid avatar.");

                HumanBodyBones[] required =
                {
                    HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Neck, HumanBodyBones.Head,
                    HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                    HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                    HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                    HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot
                };
                for (int b = 0; b < required.Length; b++)
                {
                    Assert.That(anim.GetBoneTransform(required[b]), Is.Not.Null,
                        $"{path}: Humanoid bone {required[b]} required by bone-following hitboxes.");
                }

                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                Transform neck = anim.GetBoneTransform(HumanBodyBones.Neck);
                Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                    ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                    ?? anim.GetBoneTransform(HumanBodyBones.Spine);

                float torsoTop = torso.center.y + (torso.height * 0.5f);
                Assert.That(torsoTop, Is.LessThan(head.position.y - 0.05f),
                    $"{path}: torso capsule top {torsoTop:F3} must stay below the head bone {head.position.y:F3} (headshots never swallowed).");
                Assert.That(torsoTop, Is.GreaterThan(hips.position.y * 0.9f),
                    $"{path}: torso capsule top {torsoTop:F3} must reach the pelvis (hips {hips.position.y:F3}).");

                // Bone-following torso segment hips->neck must pass through the chest (spine nearly straight in bind pose).
                float chestToSpineAxis = DistancePointToSegment(chest.position, hips.position, neck.position);
                Assert.That(chestToSpineAxis, Is.LessThan(0.10f),
                    $"{path}: chest bone {chestToSpineAxis:F3}m off the hips->neck torso hitbox axis.");

                // Head hitbox center (head bone + 0.09m along neck->head) must sit inside the skull/helmet silhouette.
                Bounds meshBounds = ComputeSkinnedBounds(root);
                Vector3 skullUp = (head.position - neck.position).normalized;
                Vector3 headCenter = head.position + (skullUp * CombatImpactRules.HeadBoneToCenterOffsetMeters);
                Assert.That(headCenter.y, Is.LessThanOrEqualTo(meshBounds.max.y),
                    $"{path}: head hitbox center {headCenter.y:F3} above mesh top {meshBounds.max.y:F3}.");
                Assert.That(headCenter.y, Is.GreaterThan(meshBounds.max.y - 0.26f),
                    $"{path}: head hitbox center {headCenter.y:F3} too far below skull top {meshBounds.max.y:F3}.");

                Collider[] all = root.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < all.Length; c++)
                {
                    Assert.That(all[c].isTrigger, Is.False, $"{path}: trigger collider '{all[c].name}' would swallow/skip hitscan.");
                    Assert.That(all[c].gameObject.layer, Is.EqualTo(root.layer),
                        $"{path}: collider '{all[c].name}' on mismatching layer {all[c].gameObject.layer}.");
                }

                MonoBehaviour controller = FindComponentByTypeName(root, "ZombieEnemyController");
                Assert.That(controller, Is.Not.Null, $"{path}: missing ZombieEnemyController.");
                var so = new SerializedObject(controller);
                Assert.That(so.FindProperty("_archetype").enumValueIndex, Is.EqualTo(archetypeIndex), $"{path}: serialized archetype mismatch.");
                Assert.That(so.FindProperty("_animator").objectReferenceValue, Is.SameAs(anim), $"{path}: _animator must reference the Humanoid Animator.");
                Assert.That(so.FindProperty("_visualRoot").objectReferenceValue, Is.Not.Null);
                Assert.That(so.FindProperty("_enemiesConfigJson").objectReferenceValue, Is.Not.Null);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void ZombieResourcesCopies_MatchPrefabTorsoCapsuleDimensions()
        {
            ZombiePrefabSpec[] specs = GetPrefabSpecs();
            for (int i = 0; i < specs.Length; i++)
            {
                string name = specs[i].SuffixName;
                GameObject a = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Enemies/Zombie_{name}.prefab");
                GameObject b = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Resources/Enemies/Zombie_{name}.prefab");
                Assert.That(a, Is.Not.Null, name);
                Assert.That(b, Is.Not.Null, name);
                CapsuleCollider ca = a.GetComponent<CapsuleCollider>();
                CapsuleCollider cb = b.GetComponent<CapsuleCollider>();
                Assert.That(ca, Is.Not.Null, name);
                Assert.That(cb, Is.Not.Null, name);
                Assert.That(cb.radius, Is.EqualTo(ca.radius).Within(0.0005f), $"{name} radius");
                Assert.That(cb.height, Is.EqualTo(ca.height).Within(0.0005f), $"{name} height");
                Assert.That((cb.center - ca.center).magnitude, Is.LessThan(0.0005f), $"{name} center");
            }
        }

        [Test]
        public void ZombiePrefabTorsoCapsules_MatchRuntimeVisualProfileDimensions()
        {
            ZombiePrefabSpec[] specs = GetPrefabSpecs();
            for (int i = 0; i < specs.Length; i++)
            {
                var archetype = (EnemyArchetype)specs[i].ArchetypeIndex;
                string name = specs[i].SuffixName;
                ZombieVisualProfile profile = ZombieVisualVariantPlanner.BuildProfile(
                    archetype,
                    0,
                    ZombieSpawnContext.OutdoorStreet,
                    overrideVariantIndex: specs[i].VariantIndex);
                float torsoScale = archetype == EnemyArchetype.Runner ? 0.72f : 0.777f;
                float expectedHeight = Mathf.Clamp(profile.ColliderHeightMeters * torsoScale, 0.75f, 1.60f);

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Enemies/Zombie_{name}.prefab");
                Assert.That(prefab, Is.Not.Null, name);
                CapsuleCollider cap = prefab.GetComponent<CapsuleCollider>();
                Assert.That(cap, Is.Not.Null, name);
                Assert.That(cap.radius, Is.EqualTo(profile.ColliderRadiusMeters).Within(0.001f),
                    $"{name}: prefab torso radius must match runtime profile.");

                Animator anim = prefab.GetComponentInChildren<Animator>(true);
                Transform headBone = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                if (headBone != null)
                {
                    float headAboveFeet = headBone.position.y - prefab.transform.position.y;
                    if (headAboveFeet > 0.65f)
                    {
                        expectedHeight = Mathf.Min(expectedHeight, Mathf.Max(0.75f, headAboveFeet - 0.10f));
                    }
                }

                Assert.That(cap.height, Is.EqualTo(expectedHeight).Within(0.002f), $"{name}: prefab torso height.");
                Assert.That(cap.center.y, Is.EqualTo(expectedHeight * 0.5f).Within(0.002f), $"{name}: prefab torso center.");
            }
        }

        [Test]
        public void RuntimeBoneHitboxRig_ExposesTenSegments_AndFairPerArchetypeRadii()
        {
            Type rigType = FindRuntimeType("ZSE.Game.Runtime.CharacterBoneHitboxRig");
            Type radiiType = FindRuntimeType("ZSE.Game.Runtime.BoneHitboxRadii");
            Type clearanceType = FindRuntimeType("ZSE.Game.Runtime.EnemySpawnClearance");
            Assert.That(rigType, Is.Not.Null, "CharacterBoneHitboxRig must exist in ZSE.Game.Runtime.");
            Assert.That(radiiType, Is.Not.Null, "BoneHitboxRadii must exist in ZSE.Game.Runtime.");
            Assert.That(clearanceType, Is.Not.Null, "EnemySpawnClearance must exist in ZSE.Game.Runtime.");

            FieldInfo segCount = rigType.GetField("SegmentCount", BindingFlags.Public | BindingFlags.Static);
            Assert.That(segCount, Is.Not.Null);
            Assert.That((int)segCount.GetRawConstantValue(), Is.EqualTo(10), "Torso, shoulders, 2x2 arm and 2x2 leg segments.");
            MethodInfo[] clearanceMethods = clearanceType.GetMethods(BindingFlags.Public | BindingFlags.Static);
            Assert.That(Array.Exists(clearanceMethods, m => m.Name == "IsPositionObstructed"), Is.True);
            Assert.That(Array.Exists(clearanceMethods, m => m.Name == "TryFindClearPosition"), Is.True);
            Assert.That(Array.Exists(clearanceMethods, m => m.Name == "TryFindReverseShotBlocker"), Is.True);

            MethodInfo forZombie = radiiType.GetMethod("ForZombie", BindingFlags.Public | BindingFlags.Static);
            Assert.That(forZombie, Is.Not.Null);

            float walkerTorso = 0f;
            for (int i = 0; i < 6; i++)
            {
                object radii = forZombie.Invoke(null, new object[] { (EnemyArchetype)i });
                float torso = (float)radiiType.GetField("Torso").GetValue(radii);
                float shoulders = (float)radiiType.GetField("Shoulders").GetValue(radii);
                float upperArm = (float)radiiType.GetField("UpperArm").GetValue(radii);
                float foreArm = (float)radiiType.GetField("ForeArm").GetValue(radii);
                float thigh = (float)radiiType.GetField("Thigh").GetValue(radii);
                float shin = (float)radiiType.GetField("Shin").GetValue(radii);
                string label = ((EnemyArchetype)i).ToString();

                Assert.That(torso, Is.InRange(0.12f, 0.26f), $"{label} torso radius");
                Assert.That(shoulders, Is.InRange(0.07f, 0.14f), $"{label} shoulder radius");
                Assert.That(upperArm, Is.InRange(0.04f, 0.10f), $"{label} upper arm radius");
                Assert.That(foreArm, Is.InRange(0.035f, 0.09f), $"{label} forearm radius");
                Assert.That(thigh, Is.InRange(0.06f, 0.12f), $"{label} thigh radius");
                Assert.That(shin, Is.InRange(0.045f, 0.10f), $"{label} shin radius");
                if (i == (int)EnemyArchetype.Walker)
                {
                    walkerTorso = torso;
                }
            }

            object bruiser = forZombie.Invoke(null, new object[] { EnemyArchetype.Bruiser });
            object riot = forZombie.Invoke(null, new object[] { EnemyArchetype.Riot });
            Assert.That((float)radiiType.GetField("Torso").GetValue(bruiser), Is.GreaterThan(walkerTorso), "Bruiser broad shoulders/torso.");
            Assert.That((float)radiiType.GetField("Torso").GetValue(riot), Is.GreaterThan(walkerTorso), "Riot vest bulk.");
        }

        private static Type FindRuntimeType(string fullName)
        {
            return Type.GetType($"{fullName}, {RuntimeAssemblyName}", false);
        }

        private static MonoBehaviour FindComponentByTypeName(GameObject root, string typeName)
        {
            MonoBehaviour[] behaviours = root.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] != null && string.Equals(behaviours[i].GetType().Name, typeName, StringComparison.Ordinal))
                {
                    return behaviours[i];
                }
            }

            return null;
        }

        private static Bounds ComputeSkinnedBounds(GameObject root)
        {
            SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(smrs.Length, Is.GreaterThan(0), $"{root.name}: missing SkinnedMeshRenderer.");
            bool hasBounds = false;
            Bounds combined = new Bounds(root.transform.position, Vector3.zero);
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null) continue;
                // Exclude swung-up transparent RiotVisor so skull-crown height check stays strict.
                if (smr.name.IndexOf("Visor", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!hasBounds)
                {
                    combined = smr.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(smr.bounds);
                }
            }

            Assert.That(hasBounds, Is.True, $"{root.name}: no non-visor SkinnedMeshRenderer found.");
            return combined;
        }

        private static float DistancePointToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-8f)
            {
                return Vector3.Distance(p, a);
            }

            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return Vector3.Distance(p, a + (ab * t));
        }
    }
}
#endif
