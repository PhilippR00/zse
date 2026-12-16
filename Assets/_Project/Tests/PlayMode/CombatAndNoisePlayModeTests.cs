using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class CombatAndNoisePlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator InRaid_MovementMeleeFirearmNoiseAndLethalDamage_WorkEndToEnd()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            RaidHudController raidHud = Object.FindAnyObjectByType<RaidHudController>();

            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(raidHud, Is.Not.Null);

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(raidHud.IsHudVisible, Is.True);

            // 1) Test movement with simulated sprint input (sim-time + min-frame guarded so slow frames never flake)
            Vector3 startPos = player.transform.position;
            player.SetSimulatedInput(new Vector2(0f, 1f), sprint: true);
            float simElapsed = 0f;
            int simFrames = 0;
            while ((simElapsed < 0.22f || simFrames < 5) && simFrames < 120)
            {
                yield return null;
                simElapsed += Time.deltaTime;
                simFrames++;
            }

            player.ClearSimulatedInput();
            float movedMeters = Vector3.Distance(startPos, player.transform.position);
            Assert.That(movedMeters, Is.GreaterThan(0.25f), "Player capsule did not move under simulated WASD input.");
            Assert.That(combat.CombatState.CurrentMoveStamina, Is.LessThan(combat.CombatState.MaxMoveStamina), "Sprinting should consume movement stamina.");
            Assert.That(combat.CombatState.CurrentCombatStamina, Is.EqualTo(combat.CombatState.MaxCombatStamina).Within(0.01f), "Sprinting must leave combat stamina untouched.");

            // 1b) Verify First-Person mouse-look updates character yaw & camera rig pitch
            float yawBefore = player.CurrentYawDegrees;
            float pitchBefore = player.CurrentPitchDegrees;
            player.ApplyLookDelta(new Vector2(200f, -60f));
            Assert.That(Mathf.DeltaAngle(yawBefore, player.CurrentYawDegrees), Is.GreaterThan(10f));
            Assert.That(player.CurrentPitchDegrees, Is.GreaterThan(pitchBefore + 3f));

            // 2) Test melee attack emits quiet noise
            AttackAttemptResult meleeRes = combat.RequestAttack(player.transform.forward);
            Assert.That(meleeRes.Succeeded, Is.True);
            Assert.That(meleeRes.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.MeleeSwing));
            Assert.That(meleeRes.EmittedNoise.RadiusMeters, Is.LessThan(12f));

            // 3) Switch to firearm, wait for cooldown, fire gunshot -> consumes ammo & emits loud noise
            Assert.That(combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            combat.TickLocomotionAndTimers(1.0, isMoving: false, wantsSprint: false);

            int magBefore = combat.CombatState.AmmoInMagazine;
            AttackAttemptResult gunRes = combat.RequestAttack(player.transform.forward);
            Assert.That(gunRes.Succeeded, Is.True);
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(magBefore - 1));
            Assert.That(gunRes.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));
            Assert.That(gunRes.EmittedNoise.RadiusMeters, Is.GreaterThan(25f));
            Assert.That(coordinator.NoiseBus.TryGetLatest(out NoiseEvent latestNoise), Is.True);
            Assert.That(latestNoise.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));

            // 4) Reload returns magazine to full capacity
            Assert.That(combat.RequestReload(), Is.True);
            combat.TickLocomotionAndTimers(2.0, isMoving: false, wantsSprint: false);
            Assert.That(combat.CombatState.AmmoInMagazine, Is.EqualTo(combat.Config.FirearmMagazineCapacity));

            // 5) Lethal damage ends raid with Died outcome
            combat.RequestApplyDamage(combat.CombatState.MaxHp);
            yield return null;
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Died));
        }
    }
}
