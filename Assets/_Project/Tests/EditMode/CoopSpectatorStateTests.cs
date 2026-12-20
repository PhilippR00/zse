using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CoopSpectatorStateTests
    {
        [Test]
        public void SoloPlayer_NeverEntersSpectatorMode_AndTransitionsStraightToSummary()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterParticipant(0UL, "Solo");
            var spectator = new CoopSpectatorState();

            CoopSpectatorEvaluationResult aliveEval = spectator.EvaluateLifecycle(sys, 0UL, isHost: false);
            Assert.That(aliveEval.IsSpectating, Is.False);
            Assert.That(aliveEval.ShouldTransitionToSquadCompletionSummary, Is.False);

            sys.ApplyDamage(0UL, 150f);
            CoopSpectatorEvaluationResult deadEval = spectator.EvaluateLifecycle(sys, 0UL, isHost: false);
            Assert.That(deadEval.IsSpectating, Is.False);
            Assert.That(deadEval.ShouldTransitionToSquadCompletionSummary, Is.True);
            Assert.That(deadEval.ObservedClientId, Is.EqualTo(CoopSpectatorState.NoTargetClientId));
        }

        [Test]
        public void HostAndClientSpectator_AutoSelectsAliveTeammates_CyclesTargets_AndEndsOnSquadCompletion()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterParticipant(0UL, "Host");
            sys.RegisterParticipant(101UL, "Ally1");
            sys.RegisterParticipant(102UL, "Ally2");
            sys.RegisterParticipant(103UL, "Ally3");

            var hostSpectator = new CoopSpectatorState();

            // Host extracts early while all 3 allies are still in raid -> Host enters Spectator Mode!
            Assert.That(sys.MarkExtracted(0UL, isInfected: false), Is.True);
            CoopSpectatorEvaluationResult startSpec = hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(startSpec.IsSpectating, Is.True);
            Assert.That(startSpec.ShouldTransitionToSquadCompletionSummary, Is.False);
            Assert.That(startSpec.CanClientLeaveEarlyImmediately, Is.False);
            Assert.That(startSpec.ObservedClientId, Is.EqualTo(101UL));
            Assert.That(startSpec.TargetChanged, Is.True);

            // Cycle +1 -> 102 -> 103 -> wraps to 101; Cycle -1 -> wraps back to 103
            Assert.That(hostSpectator.CycleTarget(sys, +1), Is.True);
            Assert.That(hostSpectator.ObservedClientId, Is.EqualTo(102UL));
            Assert.That(hostSpectator.CycleTarget(sys, +1), Is.True);
            Assert.That(hostSpectator.ObservedClientId, Is.EqualTo(103UL));
            Assert.That(hostSpectator.CycleTarget(sys, +1), Is.True);
            Assert.That(hostSpectator.ObservedClientId, Is.EqualTo(101UL));
            Assert.That(hostSpectator.CycleTarget(sys, -1), Is.True);
            Assert.That(hostSpectator.ObservedClientId, Is.EqualTo(103UL));

            // Observed teammate 103 dies via bleedout -> auto-switches to 101 (Alive)
            sys.ApplyDamage(103UL, 100f);
            Assert.That(hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true).ObservedClientId, Is.EqualTo(103UL), "Downed teammate remains observable until Dead/Extracted.");
            sys.Tick(30.5);
            CoopSpectatorEvaluationResult after103Died = hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(after103Died.IsSpectating, Is.True);
            Assert.That(after103Died.ObservedClientId, Is.EqualTo(101UL));
            Assert.That(after103Died.TargetChanged, Is.True);

            // Ally 101 extracts, Ally 102 is still Alive -> auto-switches to 102
            Assert.That(sys.MarkExtracted(101UL, isInfected: false), Is.True);
            CoopSpectatorEvaluationResult after101Extracted = hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(after101Extracted.IsSpectating, Is.True);
            Assert.That(after101Extracted.ObservedClientId, Is.EqualTo(102UL));

            // Ally 102 (last survivor) drops -> Squad Wipe -> exits Spectator Mode -> Squad Completion Summary!
            sys.ApplyDamage(102UL, 100f);
            CoopSpectatorEvaluationResult allDone = hostSpectator.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(allDone.IsSpectating, Is.False);
            Assert.That(allDone.ShouldTransitionToSquadCompletionSummary, Is.True);
            Assert.That(allDone.ObservedClientId, Is.EqualTo(CoopSpectatorState.NoTargetClientId));
        }

        [Test]
        public void ClientCanLeaveEarly_WhileHostRequiresTwoStepEmergencyAbortConfirmation()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterParticipant(0UL, "Host");
            sys.RegisterParticipant(101UL, "Client");

            // Case 1: Client dies while Host stays Alive -> Client can leave immediately, cannot call Host abort
            sys.ApplyDamage(101UL, 100f);
            sys.Tick(30.5);

            var clientSpec = new CoopSpectatorState();
            CoopSpectatorEvaluationResult clientEval = clientSpec.EvaluateLifecycle(sys, 101UL, isHost: false);
            Assert.That(clientEval.IsSpectating, Is.True);
            Assert.That(clientEval.CanClientLeaveEarlyImmediately, Is.True);
            Assert.That(clientEval.ObservedClientId, Is.EqualTo(0UL));
            Assert.That(clientSpec.RequestHostEmergencyAbortStep(), Is.EqualTo(HostEmergencyAbortStepResult.NotAllowed));

            // Case 2: Host dies in fresh squad while Client stays Alive -> 2-step abort arm -> confirm
            var sys2 = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys2.RegisterParticipant(0UL, "Host");
            sys2.RegisterParticipant(101UL, "Client");
            sys2.ApplyDamage(0UL, 100f);
            sys2.Tick(30.5);

            var hostSpec = new CoopSpectatorState();
            CoopSpectatorEvaluationResult hostEval = hostSpec.EvaluateLifecycle(sys2, 0UL, isHost: true);
            Assert.That(hostEval.IsSpectating, Is.True);
            Assert.That(hostEval.CanClientLeaveEarlyImmediately, Is.False);
            Assert.That(hostSpec.HostEmergencyAbortArmed, Is.False);

            // Step 1: Arm warning
            Assert.That(hostSpec.RequestHostEmergencyAbortStep(), Is.EqualTo(HostEmergencyAbortStepResult.Armed));
            Assert.That(hostSpec.HostEmergencyAbortArmed, Is.True);

            // Cancel resets arm
            hostSpec.CancelHostEmergencyAbort();
            Assert.That(hostSpec.HostEmergencyAbortArmed, Is.False);

            // Re-arm + confirm on second step
            Assert.That(hostSpec.RequestHostEmergencyAbortStep(), Is.EqualTo(HostEmergencyAbortStepResult.Armed));
            Assert.That(hostSpec.RequestHostEmergencyAbortStep(), Is.EqualTo(HostEmergencyAbortStepResult.Confirmed));
            Assert.That(hostSpec.HostEmergencyAbortArmed, Is.False);
        }

        [Test]
        public void Issue39_HostExtracted_TwoActiveTeammates_CycleSwitchesAndPersistsAcrossLifecycleTicks()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterParticipant(0UL, "Tester");
            sys.RegisterParticipant(11UL, "John");
            sys.RegisterParticipant(12UL, "Kikkinikki");
            sys.ApplyDamage(11UL, 77f);
            sys.ApplyDamage(12UL, 60f);

            var spec = new CoopSpectatorState();
            Assert.That(sys.MarkExtracted(0UL, isInfected: false), Is.True);
            CoopSpectatorEvaluationResult eval = spec.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(eval.IsSpectating, Is.True);
            Assert.That(spec.ObservedClientId, Is.EqualTo(11UL));
            Assert.That(spec.ObservableTargetCount, Is.EqualTo(2));
            Assert.That(spec.ObservedTargetIndex, Is.EqualTo(0));

            // [E] / NÄCHSTER > -> Kikkinikki, and the next lifecycle tick must NOT snap back to John.
            Assert.That(spec.CycleTarget(sys, 1), Is.True);
            Assert.That(spec.ObservedClientId, Is.EqualTo(12UL));
            Assert.That(spec.ObservedTargetIndex, Is.EqualTo(1));
            for (int i = 0; i < 5; i++)
            {
                spec.EvaluateLifecycle(sys, 0UL, isHost: true);
            }
            Assert.That(spec.ObservedClientId, Is.EqualTo(12UL), "Manual spectator choice must survive per-frame lifecycle evaluation.");

            // Wrap-around both directions
            Assert.That(spec.CycleTarget(sys, 1), Is.True);
            Assert.That(spec.ObservedClientId, Is.EqualTo(11UL));
            Assert.That(spec.CycleTarget(sys, -1), Is.True);
            Assert.That(spec.ObservedClientId, Is.EqualTo(12UL));

            // Direction 0 never moves
            Assert.That(spec.CycleTarget(sys, 0), Is.False);
            Assert.That(spec.ObservedClientId, Is.EqualTo(12UL));

            // Direct selection: only observable teammates (never self / finished players)
            Assert.That(spec.TrySelectTarget(sys, 11UL), Is.True);
            Assert.That(spec.ObservedClientId, Is.EqualTo(11UL));
            Assert.That(spec.TrySelectTarget(sys, 0UL), Is.False);
            Assert.That(sys.MarkExtracted(12UL, isInfected: false), Is.True);
            Assert.That(spec.TrySelectTarget(sys, 12UL), Is.False);
            spec.EvaluateLifecycle(sys, 0UL, isHost: true);
            Assert.That(spec.ObservableTargetCount, Is.EqualTo(1));
            Assert.That(spec.CycleTarget(sys, 1), Is.False, "Single remaining teammate cannot be cycled away from.");
        }

        [Test]
        public void Issue39_CycleInputRule_KeysAlwaysWork_ClicksIgnoredOverHudButtons_AndModalsBlock()
        {
            // Keys: Q = previous, E = next (even while the free cursor hovers the spectator card)
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(true, false, false, false, false, false), Is.EqualTo(-1));
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, true, false, false, false, false), Is.EqualTo(1));
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(true, false, false, false, true, false), Is.EqualTo(-1));
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(true, true, false, false, false, false), Is.EqualTo(0));

            // Clicks outside the HUD: left = next, right = previous
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, false, true, false, false, false), Is.EqualTo(1));
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, false, false, true, false, false), Is.EqualTo(-1));

            // Click on a spectator card button: handled by the button only (no double switch that cancels out with 2 teammates)
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, false, true, false, true, false), Is.EqualTo(0));
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, false, false, true, true, false), Is.EqualTo(0));

            // Key + click in the same frame never double-switches
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, true, true, false, false, false), Is.EqualTo(1));

            // Bug-report / modal capture blocks everything
            Assert.That(CoopSpectatorState.ResolveCycleInputDirection(false, true, true, false, false, true), Is.EqualTo(0));
        }
    }
}
