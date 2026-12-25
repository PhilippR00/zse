using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class ZombieArchetypesPhase2PlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map01SceneName = "Map01_Lindenstrasse";
        private const string Map04ScenePath = "Assets/_Project/Scenes/Map04_Klinik.unity";
        private const string Map04SceneName = "Map04_Klinik";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        private static IEnumerator LoadMap01()
        {
            yield return LoadMap(Map01ScenePath, Map01SceneName);
        }

        private static IEnumerator LoadMap(string scenePath, string sceneName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllSixArchetypes_ConfigureDistinctVisualSilhouettesGearAndHitboxes()
        {
            yield return LoadMap01();

            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(largeMap, Is.Not.Null);

            EnemyArchetype[] allArchetypes =
            {
                EnemyArchetype.Walker,
                EnemyArchetype.Runner,
                EnemyArchetype.Howler,
                EnemyArchetype.Riot,
                EnemyArchetype.Crawler,
                EnemyArchetype.Bruiser
            };

            string[][] allowedModelNames =
            {
                new[] { "Char_Zombie_Walker_MaleA", "Char_Zombie_Walker_FemaleA", "Char_Zombie_Walker_MaleB" },
                new[] { "Char_Zombie_Runner_Male", "Char_Zombie_Runner_Female" },
                new[] { "Char_Zombie_Howler" },
                new[] { "Char_Zombie_Riot" },
                new[] { "Char_Zombie_Crawler" },
                new[] { "Char_Zombie_Bruiser" }
            };

            var seenScaleSignatures = new HashSet<string>();
            var seenModelNames = new HashSet<string>();
            var seenPrimaryMeshAssets = new HashSet<Mesh>();

            for (int i = 0; i < allArchetypes.Length; i++)
            {
                EnemyArchetype arch = allArchetypes[i];
                GameObject prefab = largeMap.ResolvePrefabForArchetype(arch);
                Assert.That(prefab, Is.Not.Null, $"Missing prefab for {arch}.");

                GameObject go = Object.Instantiate(prefab, new Vector3(120f + i * 3f, 5f, 120f), Quaternion.identity);
                try
                {
                    ZombieEnemyController zombie = go.GetComponent<ZombieEnemyController>();
                    Assert.That(zombie, Is.Not.Null, $"Missing ZombieEnemyController on {arch} prefab.");
                    if (zombie.NavAgent != null)
                    {
                        zombie.NavAgent.enabled = false;
                    }

                    CapsuleCollider bodyCollider = go.GetComponent<CapsuleCollider>();
                    Assert.That(bodyCollider, Is.Not.Null, $"Missing torso CapsuleCollider on {arch} prefab.");

                    zombie.ConfigureArchetypeAndVariation(arch, 4242 + i * 37, ZombieSpawnContext.OutdoorStreet);
                    yield return null;

                    ZombieVisualProfile profile = zombie.ActiveVisualProfile;
                    Assert.That(zombie.Archetype, Is.EqualTo(arch));
                    Assert.That(profile.Archetype, Is.EqualTo(arch));
                    Assert.That(profile.ClothingTint.IsFiniteAndUnitRange, Is.True, $"Invalid clothing tint for {arch}.");
                    Assert.That(profile.SkinTint.IsFiniteAndUnitRange, Is.True, $"Invalid skin tint for {arch}.");
                    Assert.That(zombie.ActiveAmbientTrait, Is.EqualTo(profile.AmbientTrait));

                    // Humanoid rig + Animator invariants
                    Assert.That(zombie.HasValidHumanoidAnimator, Is.True, $"{arch} must have a valid Humanoid Avatar.");
                    Assert.That(zombie.CharacterAnimator, Is.Not.Null, $"{arch} must have an Animator.");
                    Assert.That(zombie.CharacterAnimator.applyRootMotion, Is.False, $"{arch} must disable applyRootMotion.");
                    Assert.That(zombie.CharacterAnimator.GetComponent<ZombieAnimatorIkRelay>(), Is.Not.Null,
                        $"{arch} must carry ZombieAnimatorIkRelay on the Animator GameObject.");

                    // Dedicated v3 child model, LODGroup (3 levels), BlendShapes & ZSE/CharacterPBR materials
                    Transform visualRoot = go.transform.Find("VisualRoot");
                    Assert.That(visualRoot, Is.Not.Null, $"{arch} must have VisualRoot.");
                    Transform modelTransform = null;
                    for (int n = 0; n < allowedModelNames[i].Length; n++)
                    {
                        Transform candidate = visualRoot.Find(allowedModelNames[i][n]);
                        if (candidate != null)
                        {
                            modelTransform = candidate;
                            break;
                        }
                    }

                    Assert.That(modelTransform, Is.Not.Null,
                        $"{arch} must instantiate one of [{string.Join(", ", allowedModelNames[i])}].");
                    seenModelNames.Add(modelTransform.name);

                    LODGroup lodGroup = go.GetComponentInChildren<LODGroup>(true);
                    Assert.That(lodGroup, Is.Not.Null, $"{arch} must include a LODGroup.");
                    Assert.That(lodGroup.lodCount, Is.EqualTo(3), $"{arch} LODGroup must expose 3 LOD levels.");

                    SkinnedMeshRenderer[] smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    Assert.That(smrs.Length, Is.GreaterThan(0), $"{arch} must have at least one SkinnedMeshRenderer.");
                    Mesh primaryMesh = null;
                    bool hasJawOpen = false;
                    bool hasBrowAngry = false;
                    bool hasHeadPbr = false;
                    bool hasOutfitPbr = false;
                    bool hasHairPbr = false;
                    for (int s = 0; s < smrs.Length; s++)
                    {
                        SkinnedMeshRenderer smr = smrs[s];
                        Assert.That(smr.updateWhenOffscreen, Is.True,
                            $"{arch} SMR '{smr.name}' must have updateWhenOffscreen=true (BUG-043).");
                        Assert.That(smr.renderingLayerMask, Is.EqualTo(ZseRenderingLayers.CharacterMask),
                            $"{arch} SMR '{smr.name}' must use ZseRenderingLayers.CharacterMask.");

                        if (smr.sharedMesh != null)
                        {
                            if (smr.sharedMesh.GetBlendShapeIndex("JawOpen") >= 0) hasJawOpen = true;
                            if (smr.sharedMesh.GetBlendShapeIndex("BrowAngry") >= 0) hasBrowAngry = true;
                            if (primaryMesh == null) primaryMesh = smr.sharedMesh;
                        }

                        Material[] sharedMats = smr.sharedMaterials;
                        for (int m = 0; m < sharedMats.Length; m++)
                        {
                            Material mat = sharedMats[m];
                            if (mat == null || mat.shader == null) continue;
                            if (string.Equals(mat.shader.name, "ZSE/CharacterPBR", System.StringComparison.Ordinal))
                            {
                                if (mat.name.EndsWith("_Head", System.StringComparison.OrdinalIgnoreCase)) hasHeadPbr = true;
                                else if (mat.name.EndsWith("_Outfit", System.StringComparison.OrdinalIgnoreCase)) hasOutfitPbr = true;
                                else if (mat.name.EndsWith("_Hair", System.StringComparison.OrdinalIgnoreCase)) hasHairPbr = true;
                            }

                            if (mat.name.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0 && smr.sharedMesh != null)
                            {
                                primaryMesh = smr.sharedMesh;
                            }
                        }
                    }

                    Assert.That(hasJawOpen, Is.True, $"{arch} must include 'JawOpen' BlendShape.");
                    Assert.That(hasBrowAngry, Is.True, $"{arch} must include 'BrowAngry' BlendShape.");
                    Assert.That(hasHeadPbr && hasOutfitPbr && hasHairPbr, Is.True,
                        $"{arch} must use ZSE/CharacterPBR on Head ({hasHeadPbr}), Outfit ({hasOutfitPbr}), and Hair ({hasHairPbr}).");
                    Assert.That(primaryMesh, Is.Not.Null, $"{arch} must expose a valid primary SkinnedMesh.");
                    seenPrimaryMeshAssets.Add(primaryMesh);

                    // 0 legacy primitive gear attachments anywhere in hierarchy
                    Transform[] allTransforms = go.GetComponentsInChildren<Transform>(true);
                    for (int t = 0; t < allTransforms.Length; t++)
                    {
                        string tn = allTransforms[t].name;
                        Assert.That(tn, Is.Not.EqualTo("ZSE_Gear_RiotHelmet"), $"{arch} must not have legacy primitive helmet.");
                        Assert.That(tn, Is.Not.EqualTo("ZSE_Gear_RiotVest"), $"{arch} must not have legacy primitive vest.");
                        Assert.That(tn, Is.Not.EqualTo("ZSE_Gear_BruiserHarness"), $"{arch} must not have legacy primitive harness.");
                        Assert.That(tn, Is.Not.EqualTo("ZSE_Gear_HowlerThroat"), $"{arch} must not have legacy primitive throat band.");
                        Assert.That(tn.StartsWith("ZSE_Gear_", System.StringComparison.Ordinal), Is.False,
                            $"{arch} must not contain any legacy ZSE_Gear_* object ('{tn}').");
                    }

                    // Clean hitboxes across all 6 archetypes: HeadHitbox present and torso strictly below skull center
                    Assert.That(zombie.HasDedicatedHeadCollider, Is.True, $"{arch} must have an enabled HeadHitbox.");
                    Assert.That(bodyCollider.bounds.max.y, Is.LessThan(zombie.HeadWorldPosition.y),
                        $"{arch} torso collider max.y must stay below skull center.");

                    if (arch == EnemyArchetype.Riot)
                    {
                        Assert.That(profile.HasRiotHelmet, Is.True, "Riot must enable helmet profile flag.");
                        Assert.That(profile.HasRiotVest, Is.True, "Riot must enable vest profile flag.");
                        Assert.That(profile.OutfitTheme, Is.EqualTo(ZombieOutfitTheme.RiotTactical));
                        Assert.That(zombie.VariationPresenter.HasDedicatedArchetypeMesh, Is.True);
                    }
                    else if (arch == EnemyArchetype.Bruiser)
                    {
                        Assert.That(profile.HasBruiserHarness, Is.True, "Bruiser must enable harness profile flag.");
                        Assert.That(profile.ColliderHeightMeters, Is.GreaterThan(1.9f), "Bruiser standing profile must be enlarged.");
                        Assert.That(bodyCollider.height, Is.GreaterThan(1.45f), "Bruiser torso hitbox must exceed Walker torso (~1.36m) while keeping headshots unobstructed.");
                        Assert.That(zombie.VariationPresenter.HasDedicatedArchetypeMesh, Is.True);
                    }
                    else if (arch == EnemyArchetype.Crawler)
                    {
                        Assert.That(profile.UseCrouchedAmbushPosture, Is.True, "Crawler must enable crouched ambush posture.");
                        Assert.That(profile.ColliderHeightMeters, Is.LessThanOrEqualTo(1.15f));
                        Assert.That(bodyCollider.height, Is.LessThanOrEqualTo(1.15f), "Crawler hitbox height must be <= 1.15m.");
                        Assert.That(zombie.VariationPresenter.HasDedicatedArchetypeMesh, Is.True);
                    }
                    else if (arch == EnemyArchetype.Howler)
                    {
                        Assert.That(profile.HasHowlerThroatStain, Is.True, "Howler must enable throat stain profile flag.");
                        Assert.That(zombie.VariationPresenter.HasDedicatedArchetypeMesh, Is.True);
                    }

                    seenScaleSignatures.Add($"{profile.ScaleX:F2}x{profile.ScaleY:F2}x{profile.ScaleZ:F2}");
                }
                finally
                {
                    Object.Destroy(go);
                }
            }

            Assert.That(seenModelNames.Count, Is.EqualTo(6), "All 6 archetypes must use 6 distinct dedicated model names.");
            Assert.That(seenPrimaryMeshAssets.Count, Is.EqualTo(6), "All 6 archetypes must use 6 distinct SkinnedMesh assets.");
            Assert.That(seenScaleSignatures.Count, Is.GreaterThanOrEqualTo(4),
                "All 6 archetypes must produce distinct silhouette profile signatures.");
        }

        [UnityTest]
        public IEnumerator RiotZombie_Mitigates9mmBodyShots_WhileHeadshotAndHeavyWeaponsBreakThrough()
        {
            yield return LoadMap01();

            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(largeMap, Is.Not.Null);
            GameObject riotPrefab = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Riot);
            Assert.That(riotPrefab, Is.Not.Null);

            GameObject go = Object.Instantiate(riotPrefab, new Vector3(130f, 5f, 130f), Quaternion.identity);
            try
            {
                ZombieEnemyController riot = go.GetComponent<ZombieEnemyController>();
                Assert.That(riot, Is.Not.Null);
                if (riot.NavAgent != null)
                {
                    riot.NavAgent.enabled = false;
                }

                riot.ConfigureArchetypeAndVariation(EnemyArchetype.Riot, 7001, ZombieSpawnContext.CheckpointOrExfil);
                Assert.That(riot.ActiveVisualProfile.HasRiotHelmet, Is.True);
                Assert.That(riot.ActiveVisualProfile.HasRiotVest, Is.True);

                Vector3 hitPos = riot.transform.position + Vector3.up * 1.1f;
                Vector3 hitDir = Vector3.forward;

                // 1. 9mm Body shot -> mitigated by Riot armor (70% reduction -> 12 dmg from 40)
                ArmorMitigationResult expected9mmBody = riot.EvaluateArmorMitigation(40, CombatHitZone.Body, "gun_pistol_9mm", isMelee: false);
                Assert.That(expected9mmBody.WasMitigatedByArmor, Is.True);
                Assert.That(expected9mmBody.FinalDamage, Is.LessThan(20));

                int hpBefore = riot.State.CurrentHp;
                riot.ApplyHostDamage(40, hitPos, hitDir, 1.0f, CombatHitZone.Body, "gun_pistol_9mm", isMelee: false, out bool bodyMitigated);
                Assert.That(bodyMitigated, Is.True);
                Assert.That(riot.LastHitWasMitigatedByArmor, Is.True);
                Assert.That(hpBefore - riot.State.CurrentHp, Is.EqualTo(expected9mmBody.FinalDamage));

                // 2. 9mm Headshot -> bypasses body armor
                hpBefore = riot.State.CurrentHp;
                riot.ApplyHostDamage(40, hitPos + Vector3.up * 0.5f, hitDir, 1.0f, CombatHitZone.Head, "gun_pistol_9mm", isMelee: false, out bool headMitigated);
                Assert.That(headMitigated, Is.False);
                Assert.That(riot.LastHitWasMitigatedByArmor, Is.False);
                Assert.That(hpBefore - riot.State.CurrentHp, Is.EqualTo(40));

                // 3. Heavy DMR (SKS) body shot -> armor-piercing breakthrough
                ArmorMitigationResult expectedSks = riot.EvaluateArmorMitigation(60, CombatHitZone.Body, "gun_dmr_sks", isMelee: false);
                Assert.That(expectedSks.WasMitigatedByArmor, Is.False);
                hpBefore = riot.State.CurrentHp;
                riot.ApplyHostDamage(60, hitPos, hitDir, 1.0f, CombatHitZone.Body, "gun_dmr_sks", isMelee: false, out bool sksMitigated);
                Assert.That(sksMitigated, Is.False);
                Assert.That(riot.LastHitWasMitigatedByArmor, Is.False);
                Assert.That(hpBefore - riot.State.CurrentHp, Is.EqualTo(expectedSks.FinalDamage));
                Assert.That(hpBefore - riot.State.CurrentHp, Is.GreaterThanOrEqualTo(48));

                // 4. Crowbar melee body hit -> armor-piercing breakthrough
                riot.ConfigureArchetypeAndVariation(EnemyArchetype.Riot, 7002, ZombieSpawnContext.CheckpointOrExfil);
                ArmorMitigationResult expectedCrowbar = riot.EvaluateArmorMitigation(40, CombatHitZone.Body, "melee_crowbar", isMelee: true);
                Assert.That(expectedCrowbar.WasMitigatedByArmor, Is.False);
                hpBefore = riot.State.CurrentHp;
                riot.ApplyHostDamage(40, hitPos, hitDir, 1.0f, CombatHitZone.Body, "melee_crowbar", isMelee: true, out bool crowbarMitigated);
                Assert.That(crowbarMitigated, Is.False);
                Assert.That(riot.LastHitWasMitigatedByArmor, Is.False);
                Assert.That(hpBefore - riot.State.CurrentHp, Is.EqualTo(expectedCrowbar.FinalDamage));
                Assert.That(hpBefore - riot.State.CurrentHp, Is.GreaterThanOrEqualTo(32));

                yield return null;
            }
            finally
            {
                Object.Destroy(go);
            }
        }

        [UnityTest]
        public IEnumerator HowlerScream_Emits85mNoise_AndPullsDistantZombiesIntoFrenziedChase()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            GameObject howlerPrefab = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Howler);
            GameObject walkerPrefab = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker);
            Assert.That(howlerPrefab, Is.Not.Null);
            Assert.That(walkerPrefab, Is.Not.Null);

            // Isolate test from all existing scene zombies/raiders so nothing interrupts perception.
            for (int i = 0; i < coordinator.ActiveZombies.Count; i++)
            {
                if (coordinator.ActiveZombies[i] != null)
                {
                    coordinator.ActiveZombies[i].gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < coordinator.ActiveRaiders.Count; i++)
            {
                if (coordinator.ActiveRaiders[i] != null)
                {
                    coordinator.ActiveRaiders[i].gameObject.SetActive(false);
                }
            }

            player.SetSimulatedInput(Vector2.zero, sprint: false);

            Vector3 playerPos = player.transform.position;
            Vector3 howlerPos = FindOpenLineOfSightPosition(playerPos, player.transform.forward, 8.0f, player.transform);
            Vector3 toPlayer = playerPos - howlerPos;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f) toPlayer = Vector3.back;
            toPlayer.Normalize();

            // Place distant walker 30m behind the player (~38m from Howler): outside sight, inside 85m scream & 55m Near LOD.
            Vector3 walkerDesired = playerPos - toPlayer * 30.0f;
            Vector3 walkerPos = NavMesh.SamplePosition(walkerDesired, out NavMeshHit wHit, 12f, NavMesh.AllAreas)
                ? wHit.position
                : walkerDesired;

            var calmRoam = new RoamBehaviorConfig(
                enabled: false,
                roamRadiusMeters: 20f,
                minStepMeters: 5f,
                maxStepMeters: 10f,
                minPauseSeconds: 5f,
                maxPauseSeconds: 8f,
                reanchorAfterAlert: true,
                worldMinBoundMeters: 18f,
                worldMaxBoundMeters: 582f);
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            GameObject howlerGo = Object.Instantiate(howlerPrefab, howlerPos, Quaternion.LookRotation(toPlayer, Vector3.up));
            GameObject walkerGo = Object.Instantiate(walkerPrefab, walkerPos, Quaternion.LookRotation(-toPlayer, Vector3.up));
            ZombieEnemyController howler = howlerGo.GetComponent<ZombieEnemyController>();
            ZombieEnemyController distantWalker = walkerGo.GetComponent<ZombieEnemyController>();
            Assert.That(howler, Is.Not.Null);
            Assert.That(distantWalker, Is.Not.Null);

            try
            {
                howler.ConfigureDynamicEnemyId(49201);
                distantWalker.ConfigureDynamicEnemyId(49202);
                howler.ConfigureArchetypeAndVariation(EnemyArchetype.Howler, 8801, ZombieSpawnContext.OutdoorStreet);
                distantWalker.ConfigureArchetypeAndVariation(EnemyArchetype.Walker, 8802, ZombieSpawnContext.OutdoorStreet);
                howler.ConfigureLivingWorldProfile(calmRoam, cfg, isPooledOutdoorRoamer: false);
                distantWalker.ConfigureLivingWorldProfile(calmRoam, cfg, isPooledOutdoorRoamer: false);

                coordinator.RegisterDynamicZombie(howler);
                coordinator.RegisterDynamicZombie(distantWalker);
                coordinator.NoiseBus.Clear();

                bool sawHowlerScream = false;
                float observedScreamRadius = 0f;
                float simElapsed = 0f;
                float wallDeadline = Time.realtimeSinceStartup + 12.0f;

                while (simElapsed < 4.0f && Time.realtimeSinceStartup < wallDeadline)
                {
                    simElapsed += Time.deltaTime;
                    if (coordinator.NoiseBus.TryGetLatest(out NoiseEvent latest) &&
                        latest.SourceType == NoiseSourceType.HowlerScream)
                    {
                        sawHowlerScream = true;
                        if (latest.RadiusMeters > observedScreamRadius)
                        {
                            observedScreamRadius = latest.RadiusMeters;
                        }
                    }

                    if (sawHowlerScream &&
                        distantWalker.State.State == EnemyAiState.Chase &&
                        distantWalker.State.IsFrenzied)
                    {
                        break;
                    }

                    yield return null;
                }

                Assert.That(sawHowlerScream, Is.True,
                    $"Expected Howler to emit NoiseSourceType.HowlerScream after wind-up (phase={howler.ActiveSpecialPhase}, state={howler.State.State}).");
                Assert.That(observedScreamRadius, Is.GreaterThanOrEqualTo(80f),
                    $"Expected ~85m Howler scream noise radius, got {observedScreamRadius:F1}m.");
                Assert.That(distantWalker.State.State, Is.EqualTo(EnemyAiState.Chase),
                    $"Distant walker should be pulled into Chase by Howler scream (state={distantWalker.State.State}).");
                Assert.That(distantWalker.State.IsFrenzied, Is.True,
                    "Distant walker pulled by Howler scream must gain Frenzy boost.");
            }
            finally
            {
                player.ClearSimulatedInput();
                coordinator.UnregisterDynamicZombie(howler);
                coordinator.UnregisterDynamicZombie(distantWalker);
                Object.Destroy(howlerGo);
                Object.Destroy(walkerGo);
            }
        }

        [UnityTest]
        public IEnumerator CrawlerSlow_And_BruiserChargeStaminaDrain_ApplyCleanlyToPlayer()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            PlayerCombatBridge combatBridge = coordinator.CombatBridge;
            Assert.That(combatBridge, Is.Not.Null);
            Assert.That(combatBridge.CombatState, Is.Not.Null);

            // 1. Crawler slow applies cleanly to player CombatState
            coordinator.NotifySquadMemberAttackedByZombie(
                coordinator.LocalClientId,
                5,
                0f,
                EnemyArchetype.Crawler,
                moveSlowSeconds: 1.8f,
                moveSlowMultiplier: 0.58f);

            Assert.That(combatBridge.CombatState.MoveSlowRemainingSeconds, Is.GreaterThan(0f));
            Assert.That(combatBridge.CombatState.ActiveMoveSlowMultiplier, Is.LessThan(0.7f),
                $"Expected Crawler slow multiplier < 0.7f, got {combatBridge.CombatState.ActiveMoveSlowMultiplier:F2}.");

            // 2. Bruiser charge arm-stamina drain + knockback apply cleanly to player
            float staminaBefore = combatBridge.CombatState.CurrentCombatStamina;
            Vector3 attackerPos = player.transform.position - player.transform.forward * 2.0f;
            coordinator.NotifySquadMemberAttackedByZombie(
                coordinator.LocalClientId,
                5,
                0f,
                EnemyArchetype.Bruiser,
                combatStaminaDrain: 32f,
                knockbackMeters: 2.4f,
                attackerWorldPos: attackerPos);

            float staminaAfter = combatBridge.CombatState.CurrentCombatStamina;
            Assert.That(staminaAfter, Is.LessThanOrEqualTo(staminaBefore - 25f),
                $"Expected Bruiser hit to drain ~32 arm stamina (before={staminaBefore:F1}, after={staminaAfter:F1}).");

            // Advance a few frames to verify knockback & slow tick cleanly without NaN or errors
            yield return null;
            yield return null;
            yield return null;

            Vector3 p = player.transform.position;
            Assert.That(float.IsNaN(p.x) || float.IsInfinity(p.x), Is.False);
            Assert.That(float.IsNaN(p.z) || float.IsInfinity(p.z), Is.False);
        }

        [UnityTest]
        public IEnumerator Map01_LivingWorldPhase2_SpawnsSpecialArchetypesAndVariationsAcrossWorld()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(largeMap.ActiveLivingWorldConfig.AllowedArchetypesMask, Is.EqualTo(EnemyArchetypeMask.BaseFootSector));

            var seenArchetypes = new HashSet<EnemyArchetype>();
            var distinctThemes = new HashSet<ZombieOutfitTheme>();
            var seenWalkerModels = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < 6; i++)
            {
                largeMap.TickHost(2.6f, player.transform.position, coordinator);
                yield return null;
                RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes, seenWalkerModels);
            }

            ExtractionZoneBehaviour[] exfils = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            Assert.That(exfils.Length, Is.GreaterThanOrEqualTo(1));
            ExtractionZoneBehaviour surgeExfil = SelectPreferredSurgeExfil(exfils, out ExtractionZoneBehaviour secondaryExfil);

            if (secondaryExfil != null)
            {
                TeleportPlayer(player, secondaryExfil.transform.position + Vector3.up * 0.5f);
                largeMap.TickHost(0.6f, player.transform.position, coordinator);
                yield return null;
                RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes, seenWalkerModels);
            }

            TeleportPlayer(player, surgeExfil.transform.position + Vector3.up * 0.5f);
            largeMap.TickHost(0.6f, player.transform.position, coordinator);
            yield return null;
            largeMap.TriggerLoudExfilSurgeWave(surgeExfil.transform.position, 0, player.transform.forward, coordinator);
            largeMap.TriggerLoudExfilSurgeWave(surgeExfil.transform.position, 1, player.transform.forward, coordinator);
            largeMap.TickHost(0.6f, player.transform.position, coordinator);
            yield return null;

            int livingActive = RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes, seenWalkerModels);

            Assert.That(livingActive, Is.GreaterThanOrEqualTo(20),
                $"Expected active living world population on Map01, got {livingActive}.");
            Assert.That(seenArchetypes, Has.No.Member(EnemyArchetype.Crawler),
                "Sector 01 (Map01) must never spawn Crawler zombies.");
            Assert.That(seenArchetypes, Has.No.Member(EnemyArchetype.Howler),
                "Sector 01 (Map01) must never spawn Howler zombies.");
            Assert.That(seenArchetypes, Has.No.Member(EnemyArchetype.Riot),
                "Sector 01 (Map01) must never spawn Riot zombies.");
            Assert.That(seenArchetypes, Has.Member(EnemyArchetype.Walker),
                "Expected Walker zombies to spawn on Map01.");
            Assert.That(seenArchetypes, Has.Member(EnemyArchetype.Runner),
                "Expected Runner zombies to spawn on Map01.");
            Assert.That(seenArchetypes, Has.Member(EnemyArchetype.Bruiser),
                "Expected Bruiser zombies to spawn on Map01.");
            Assert.That(distinctThemes.Count, Is.GreaterThanOrEqualTo(3),
                $"Expected >= 3 distinct ZombieOutfitThemes active in Map01, got {distinctThemes.Count}.");
            Assert.That(seenWalkerModels.Count, Is.GreaterThanOrEqualTo(2),
                $"Expected mixed v3 Walker variants (MaleA/FemaleA/MaleB) on Map01, saw [{string.Join(", ", seenWalkerModels)}].");
            bool sawMaleWalker = seenWalkerModels.Contains("Char_Zombie_Walker_MaleA") || seenWalkerModels.Contains("Char_Zombie_Walker_MaleB");
            bool sawFemaleWalker = seenWalkerModels.Contains("Char_Zombie_Walker_FemaleA");
            Assert.That(sawMaleWalker && sawFemaleWalker, Is.True,
                $"Expected both male and female Walker variants on Map01, saw [{string.Join(", ", seenWalkerModels)}].");
        }

        [UnityTest]
        public IEnumerator Map04_Klinik_LivingWorld_SpawnsFullSixArchetypesEscalation()
        {
            yield return LoadMap(Map04ScenePath, Map04SceneName);

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(largeMap.ActiveLivingWorldConfig.AllowedArchetypesMask, Is.EqualTo(EnemyArchetypeMask.All));

            var seenArchetypes = new HashSet<EnemyArchetype>();
            var distinctThemes = new HashSet<ZombieOutfitTheme>();

            for (int i = 0; i < 6; i++)
            {
                largeMap.TickHost(2.6f, player.transform.position, coordinator);
                yield return null;
                RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes);
            }

            ExtractionZoneBehaviour[] exfils = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            Assert.That(exfils.Length, Is.GreaterThanOrEqualTo(1));
            ExtractionZoneBehaviour surgeExfil = SelectPreferredSurgeExfil(exfils, out ExtractionZoneBehaviour secondaryExfil);

            if (secondaryExfil != null)
            {
                TeleportPlayer(player, secondaryExfil.transform.position + Vector3.up * 0.5f);
                largeMap.TickHost(0.6f, player.transform.position, coordinator);
                yield return null;
                RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes);
            }

            TeleportPlayer(player, surgeExfil.transform.position + Vector3.up * 0.5f);
            largeMap.TickHost(0.6f, player.transform.position, coordinator);
            yield return null;
            largeMap.TriggerLoudExfilSurgeWave(surgeExfil.transform.position, 0, player.transform.forward, coordinator);
            largeMap.TriggerLoudExfilSurgeWave(surgeExfil.transform.position, 1, player.transform.forward, coordinator);
            largeMap.TickHost(0.6f, player.transform.position, coordinator);
            yield return null;

            int livingActive = RecordLivingActiveZombies(coordinator, seenArchetypes, distinctThemes);

            var escalatedSpecials = new HashSet<EnemyArchetype>();
            var distinctSpecials = new HashSet<EnemyArchetype>();
            foreach (EnemyArchetype arch in seenArchetypes)
            {
                if (arch == EnemyArchetype.Crawler ||
                    arch == EnemyArchetype.Howler ||
                    arch == EnemyArchetype.Riot)
                {
                    escalatedSpecials.Add(arch);
                    distinctSpecials.Add(arch);
                }
                else if (arch == EnemyArchetype.Bruiser)
                {
                    distinctSpecials.Add(arch);
                }
            }

            Assert.That(livingActive, Is.GreaterThanOrEqualTo(20),
                $"Expected active living world population on Map04_Klinik, got {livingActive}.");
            Assert.That(escalatedSpecials.Count, Is.GreaterThanOrEqualTo(2),
                $"Expected >= 2 distinct escalated archetypes (Crawler/Howler/Riot) on Map04_Klinik, got {escalatedSpecials.Count}.");
            Assert.That(distinctSpecials.Count, Is.GreaterThanOrEqualTo(3),
                $"Expected >= 3 distinct special archetypes (Crawler/Howler/Riot/Bruiser) on Map04_Klinik, got {distinctSpecials.Count}.");
            Assert.That(distinctThemes.Count, Is.GreaterThanOrEqualTo(3),
                $"Expected >= 3 distinct ZombieOutfitThemes active in Map04_Klinik, got {distinctThemes.Count}.");
        }

        private static ExtractionZoneBehaviour SelectPreferredSurgeExfil(
            ExtractionZoneBehaviour[] exfils,
            out ExtractionZoneBehaviour secondaryExfil)
        {
            ExtractionZoneBehaviour preferred = exfils[0];
            for (int i = 0; i < exfils.Length; i++)
            {
                if (exfils[i] != null && exfils[i].ZoneType == ExtractionZoneType.LoudEarly)
                {
                    preferred = exfils[i];
                    break;
                }
            }

            secondaryExfil = null;
            for (int i = 0; i < exfils.Length; i++)
            {
                if (exfils[i] != null && exfils[i] != preferred)
                {
                    secondaryExfil = exfils[i];
                    break;
                }
            }

            return preferred;
        }

        private static int RecordLivingActiveZombies(
            RaidGameCoordinator coordinator,
            HashSet<EnemyArchetype> seenArchetypes,
            HashSet<ZombieOutfitTheme> distinctThemes,
            HashSet<string> seenWalkerModels = null)
        {
            int livingActive = 0;
            for (int i = 0; i < coordinator.ActiveZombies.Count; i++)
            {
                ZombieEnemyController z = coordinator.ActiveZombies[i];
                if (z == null || !z.gameObject.activeInHierarchy || !z.IsAlive)
                {
                    continue;
                }

                livingActive++;
                seenArchetypes.Add(z.Archetype);
                distinctThemes.Add(z.ActiveVisualProfile.OutfitTheme);

                if (seenWalkerModels != null && z.Archetype == EnemyArchetype.Walker)
                {
                    Transform vRoot = z.transform.Find("VisualRoot");
                    if (vRoot != null)
                    {
                        for (int c = 0; c < vRoot.childCount; c++)
                        {
                            string cn = vRoot.GetChild(c).name;
                            if (cn.StartsWith("Char_Zombie_Walker_", System.StringComparison.OrdinalIgnoreCase))
                            {
                                seenWalkerModels.Add(cn);
                                break;
                            }
                        }
                    }
                }
            }

            return livingActive;
        }

        private static Vector3 FindOpenLineOfSightPosition(Vector3 origin, Vector3 preferredForward, float distance, Transform ignoreRoot)
        {
            Vector3 fwd = preferredForward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3[] dirs = { fwd, right, -right, -fwd };
            for (int i = 0; i < dirs.Length; i++)
            {
                Vector3 candidate = origin + dirs[i] * distance;
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    candidate = hit.position;
                }

                Vector3 a = origin + Vector3.up * 1.45f;
                Vector3 b = candidate + Vector3.up * 1.45f;
                Vector3 delta = b - a;
                float len = delta.magnitude;
                if (len <= 0.1f)
                {
                    continue;
                }

                bool blocked = false;
                RaycastHit[] hits = Physics.RaycastAll(a, delta / len, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < hits.Length; h++)
                {
                    Transform ht = hits[h].transform;
                    if (ht == null || ht == ignoreRoot || ht.IsChildOf(ignoreRoot))
                    {
                        continue;
                    }

                    blocked = true;
                    break;
                }

                if (!blocked)
                {
                    return candidate;
                }
            }

            return origin + fwd * distance;
        }

        private static void TeleportPlayer(ThirdPersonCapsuleController player, Vector3 pos)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }
    }
}
