using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Pass 7 Block D (BUG-060 + BUG-059) PlayMode regression suite:
    /// 1. BUG-060: Hipfire crosshair reticle fades and hides cleanly during ADS while hitmarker remains visible,
    ///    and restores when exiting ADS.
    /// 2. BUG-059: Hub Bunker armory weapon rack mounts 4 mixed firearms + melee vertically side-by-side
    ///    with zero bounds overlap and strictly inside the open cabinet interior.
    /// </summary>
    [TestFixture]
    public sealed class Pass7AdsCrosshairAndArmoryRackPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";

        [UnityTest]
        public IEnumerator Bug060_AdsHidesHipfireCrosshair_KeepsHitmarkerActive_AndRestoresOnExit()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = Object.FindAnyObjectByType<RaidHudController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // Switch to firearm so ADS can activate
            combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
            combat.SetAimDownSightsInput(false);
            yield return null;

            VisualElement reticle = hud.Root.Q("crosshair-reticle");
            VisualElement hitmarker = hud.Root.Q("hitmarker-ring");
            Assert.That(reticle, Is.Not.Null);
            Assert.That(hitmarker, Is.Not.Null);
            Assert.That(reticle.ClassListContains("hidden"), Is.False, "Hipfire crosshair must be visible before ADS.");

            // Enter ADS and pump frames until AdsBlend01 >= 0.85
            combat.SetAimDownSightsInput(true);
            float deadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < deadline && combat.AdsBlend01 < 0.85f)
            {
                yield return null;
            }
            yield return null;

            Assert.That(combat.AdsBlend01, Is.GreaterThanOrEqualTo(0.85f), "ADS blend must reach >= 0.85.");
            Assert.That(reticle.ClassListContains("hidden"), Is.True,
                "BUG-060: Hipfire crosshair reticle must be hidden during ADS.");

            // Trigger hitmarker while in ADS -> hitmarker must remain visible!
            hud.TriggerHitmarker(isKill: false, durationSeconds: 0.4f);
            Assert.That(hitmarker.ClassListContains("hidden"), Is.False,
                "BUG-060: Hitmarker must remain visible during ADS.");

            // Exit ADS -> hipfire crosshair must return cleanly
            combat.SetAimDownSightsInput(false);
            float exitDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < exitDeadline && combat.AdsBlend01 > 0.1f)
            {
                yield return null;
            }
            yield return null;

            Assert.That(reticle.ClassListContains("hidden"), Is.False,
                "BUG-060: Hipfire crosshair reticle must reappear after exiting ADS.");

            combat.SetAimDownSightsInput(null);
            yield return null;
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Bug059_HubArmoryWeaponRack_HangsFourMixedWeaponsVerticallyWithZeroOverlap()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                HubBunkerScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            HubBunkerLiveStageController stage = Object.FindAnyObjectByType<HubBunkerLiveStageController>();
            Assert.That(stage, Is.Not.Null, "Hub_Bunker must have HubBunkerLiveStageController.");

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            session.Profile.Stash.TryAdd("gun_carbine_556", 1);
            session.Profile.Stash.TryAdd("gun_shotgun_12g", 1);
            session.Profile.Stash.TryAdd("gun_smg_9mm", 1);
            session.Profile.Stash.TryAdd("melee_crowbar", 1);

            stage.ApplyFullState(
                session.Profile,
                cfg.CreateDefaultLoadoutSelection(),
                SectorCatalogConfig.Default(),
                "sec_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                null,
                null,
                snapAnimations: true);
            yield return null;

            var rackBounds = new List<(string name, Bounds bounds)>();
            Transform[] allTransforms = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null || !t.name.StartsWith("ArmoryRack_")) continue;
                if (t.name.StartsWith("ArmoryRack_Back") || t.name.StartsWith("ArmoryRack_Side") ||
                    t.name.StartsWith("ArmoryRack_Top") || t.name.StartsWith("ArmoryRack_Plinth") ||
                    t.name.StartsWith("ArmoryRack_Peg") || t.name.StartsWith("ArmoryRack_BaseShelf") ||
                    t.name.StartsWith("ArmoryRack_Ammo") || t.name.StartsWith("ArmoryRack_Helmet"))
                {
                    continue;
                }

                Renderer[] renderers = t.GetComponentsInChildren<Renderer>(includeInactive: false);
                bool has = false;
                Bounds combined = default;
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (renderers[r] == null || !renderers[r].enabled) continue;
                    if (!has) { combined = renderers[r].bounds; has = true; }
                    else combined.Encapsulate(renderers[r].bounds);
                }

                if (has)
                {
                    rackBounds.Add((t.name, combined));
                }
            }

            Assert.That(rackBounds.Count, Is.EqualTo(4), "BUG-059: Expected 4 mixed weapons mounted on the Armory rack.");

            for (int i = 0; i < rackBounds.Count; i++)
            {
                var (name, b) = rackBounds[i];
                Assert.That(b.size.y, Is.GreaterThan(b.size.x),
                    $"BUG-059: {name} must hang vertically (size.y={b.size.y:0.00} > size.x={b.size.x:0.00}).");
                Assert.That(b.size.y, Is.GreaterThan(b.size.z),
                    $"BUG-059: {name} must hang vertically (size.y={b.size.y:0.00} > size.z={b.size.z:0.00}).");
                Assert.That(b.min.y, Is.GreaterThan(0.70f),
                    $"BUG-059: {name} must sit cleanly above base shelf/helmet (min.y={b.min.y:0.00}).");
                Assert.That(b.max.y, Is.LessThan(1.99f),
                    $"BUG-059: {name} must stay below cabinet top (max.y={b.max.y:0.00}).");

                for (int j = i + 1; j < rackBounds.Count; j++)
                {
                    var (otherName, ob) = rackBounds[j];
                    Assert.That(b.Intersects(ob), Is.False,
                        $"BUG-059: Armory rack weapons {name} and {otherName} must NOT overlap!");
                }
            }

            yield return null;
#else
            yield return null;
#endif
        }
    }
}
