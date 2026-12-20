using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum HostEmergencyAbortStepResult
    {
        NotAllowed = 0,
        Armed = 1,
        Confirmed = 2
    }

    public readonly struct CoopSpectatorEvaluationResult
    {
        public bool IsSpectating { get; }
        public ulong ObservedClientId { get; }
        public bool ShouldTransitionToSquadCompletionSummary { get; }
        public bool TargetChanged { get; }
        public bool CanClientLeaveEarlyImmediately { get; }

        public CoopSpectatorEvaluationResult(
            bool isSpectating,
            ulong observedClientId,
            bool shouldTransitionToSquadCompletionSummary,
            bool targetChanged,
            bool canClientLeaveEarlyImmediately)
        {
            IsSpectating = isSpectating;
            ObservedClientId = observedClientId;
            ShouldTransitionToSquadCompletionSummary = shouldTransitionToSquadCompletionSummary;
            TargetChanged = targetChanged;
            CanClientLeaveEarlyImmediately = canClientLeaveEarlyImmediately;
        }
    }

    /// <summary>
    /// Pure deterministic Co-op Spectator state machine for dead or extracted squad members
    /// (including Listen-Server Hosts) while teammates remain Alive or Downed.
    /// Zero UnityEngine references.
    /// </summary>
    public sealed class CoopSpectatorState
    {
        public const ulong NoTargetClientId = ulong.MaxValue;

        public bool IsSpectating { get; private set; }
        public ulong LocalClientId { get; private set; }
        public bool IsHost { get; private set; }
        public ulong ObservedClientId { get; private set; } = NoTargetClientId;
        public bool HostEmergencyAbortArmed { get; private set; }
        public bool ShouldTransitionToSquadCompletionSummary { get; private set; }

        public bool CanClientLeaveEarlyImmediately => IsSpectating && !IsHost;
        public bool HasValidTarget => ObservedClientId != NoTargetClientId;

        /// <summary>Issue #39: Number of currently observable teammates (Alive or Downed, never self/finished).</summary>
        public int ObservableTargetCount { get; private set; }

        /// <summary>Issue #39: Zero-based index of the observed teammate inside the observable list (-1 = none).</summary>
        public int ObservedTargetIndex { get; private set; } = -1;

        private readonly List<ulong> _candidateScratch = new List<ulong>(CoopLobbyState.MaxPlayers);

        /// <summary>
        /// Issue #39: Single deterministic rule turning raw spectator input into a cycle direction.
        /// Keys always work; mouse clicks only cycle when they are NOT aimed at an interactive HUD element
        /// (otherwise a click on a card button would be handled twice and, with exactly two teammates, cancel out).
        /// </summary>
        public static int ResolveCycleInputDirection(
            bool previousKeyPressed,
            bool nextKeyPressed,
            bool primaryClickPressed,
            bool secondaryClickPressed,
            bool pointerOverInteractiveUi,
            bool inputBlockedByModal)
        {
            if (inputBlockedByModal)
            {
                return 0;
            }

            if (previousKeyPressed != nextKeyPressed)
            {
                return nextKeyPressed ? 1 : -1;
            }

            if (previousKeyPressed)
            {
                return 0;
            }

            if (pointerOverInteractiveUi || primaryClickPressed == secondaryClickPressed)
            {
                return 0;
            }

            return primaryClickPressed ? 1 : -1;
        }

        public void Reset()
        {
            IsSpectating = false;
            LocalClientId = 0UL;
            IsHost = false;
            ObservedClientId = NoTargetClientId;
            HostEmergencyAbortArmed = false;
            ShouldTransitionToSquadCompletionSummary = false;
            ObservableTargetCount = 0;
            ObservedTargetIndex = -1;
        }

        public CoopSpectatorEvaluationResult EvaluateLifecycle(
            CoopRaidParticipantSystem system,
            ulong localClientId,
            bool isHost)
        {
            ulong prevTarget = ObservedClientId;
            LocalClientId = localClientId;
            IsHost = isHost;

            if (system == null || system.ParticipantCount <= 1)
            {
                CoopRaidParticipantState soloLocal = system != null ? system.GetParticipant(localClientId) : null;
                bool soloDone = soloLocal != null && soloLocal.IsFinished;
                IsSpectating = false;
                ObservedClientId = NoTargetClientId;
                ObservableTargetCount = 0;
                ObservedTargetIndex = -1;
                HostEmergencyAbortArmed = false;
                ShouldTransitionToSquadCompletionSummary = soloDone;
                return new CoopSpectatorEvaluationResult(
                    isSpectating: false,
                    observedClientId: NoTargetClientId,
                    shouldTransitionToSquadCompletionSummary: soloDone,
                    targetChanged: prevTarget != NoTargetClientId,
                    canClientLeaveEarlyImmediately: false);
            }

            CoopRaidParticipantState local = system.GetParticipant(localClientId);
            bool squadFinished = system.AreAllSquadMembersFinished();

            if (local == null || !local.IsFinished || squadFinished)
            {
                IsSpectating = false;
                ObservedClientId = NoTargetClientId;
                ObservableTargetCount = 0;
                ObservedTargetIndex = -1;
                HostEmergencyAbortArmed = false;
                ShouldTransitionToSquadCompletionSummary = squadFinished;
                return new CoopSpectatorEvaluationResult(
                    isSpectating: false,
                    observedClientId: NoTargetClientId,
                    shouldTransitionToSquadCompletionSummary: squadFinished,
                    targetChanged: prevTarget != NoTargetClientId,
                    canClientLeaveEarlyImmediately: false);
            }

            IsSpectating = true;
            ShouldTransitionToSquadCompletionSummary = false;

            if (!IsObservableTeammate(system, ObservedClientId, localClientId))
            {
                ObservedClientId = PickBestTeammateClientId(system, localClientId);
            }

            RefreshTargetIndex(system);

            return new CoopSpectatorEvaluationResult(
                isSpectating: true,
                observedClientId: ObservedClientId,
                shouldTransitionToSquadCompletionSummary: false,
                targetChanged: ObservedClientId != prevTarget,
                canClientLeaveEarlyImmediately: CanClientLeaveEarlyImmediately);
        }

        public bool CycleTarget(CoopRaidParticipantSystem system, int direction)
        {
            if (!IsSpectating || system == null)
            {
                return false;
            }

            List<ulong> candidates = _candidateScratch;
            GatherObservableTargets(system, candidates);
            if (candidates.Count == 0)
            {
                ObservedClientId = NoTargetClientId;
                RefreshTargetIndex(system);
                return false;
            }

            int currentIndex = candidates.IndexOf(ObservedClientId);
            ulong previous = ObservedClientId;
            if (currentIndex < 0)
            {
                ObservedClientId = candidates[0];
            }
            else if (candidates.Count > 1 && direction != 0)
            {
                int step = direction > 0 ? 1 : -1;
                int nextIndex = ((currentIndex + step) % candidates.Count + candidates.Count) % candidates.Count;
                ObservedClientId = candidates[nextIndex];
            }

            RefreshTargetIndex(system);
            return ObservedClientId != previous;
        }

        /// <summary>Issue #39: Direct target selection (e.g. clicking a teammate) — only observable teammates are accepted.</summary>
        public bool TrySelectTarget(CoopRaidParticipantSystem system, ulong clientId)
        {
            if (!IsSpectating || system == null || !IsObservableTeammate(system, clientId, LocalClientId))
            {
                return false;
            }

            bool changed = ObservedClientId != clientId;
            ObservedClientId = clientId;
            RefreshTargetIndex(system);
            return changed;
        }

        /// <summary>Issue #39: Fills <paramref name="destination"/> with observable teammates in stable squad order.</summary>
        public int GatherObservableTargets(CoopRaidParticipantSystem system, List<ulong> destination)
        {
            if (destination == null)
            {
                return 0;
            }

            destination.Clear();
            if (system == null)
            {
                return 0;
            }

            IReadOnlyList<CoopRaidParticipantState> list = system.Participants;
            for (int i = 0; i < list.Count; i++)
            {
                CoopRaidParticipantState p = list[i];
                if (p != null && p.ClientId != LocalClientId && !p.IsFinished)
                {
                    destination.Add(p.ClientId);
                }
            }

            return destination.Count;
        }

        private void RefreshTargetIndex(CoopRaidParticipantSystem system)
        {
            if (!IsSpectating || system == null)
            {
                ObservableTargetCount = 0;
                ObservedTargetIndex = -1;
                return;
            }

            GatherObservableTargets(system, _candidateScratch);
            ObservableTargetCount = _candidateScratch.Count;
            ObservedTargetIndex = ObservedClientId == NoTargetClientId ? -1 : _candidateScratch.IndexOf(ObservedClientId);
        }

        public CoopRaidParticipantState GetObservedParticipant(CoopRaidParticipantSystem system)
        {
            if (!IsSpectating || system == null || ObservedClientId == NoTargetClientId)
            {
                return null;
            }

            return system.GetParticipant(ObservedClientId);
        }

        public HostEmergencyAbortStepResult RequestHostEmergencyAbortStep()
        {
            if (!IsSpectating || !IsHost)
            {
                HostEmergencyAbortArmed = false;
                return HostEmergencyAbortStepResult.NotAllowed;
            }

            if (!HostEmergencyAbortArmed)
            {
                HostEmergencyAbortArmed = true;
                return HostEmergencyAbortStepResult.Armed;
            }

            HostEmergencyAbortArmed = false;
            return HostEmergencyAbortStepResult.Confirmed;
        }

        public void CancelHostEmergencyAbort()
        {
            HostEmergencyAbortArmed = false;
        }

        private static bool IsObservableTeammate(CoopRaidParticipantSystem system, ulong candidateClientId, ulong localClientId)
        {
            if (candidateClientId == NoTargetClientId || candidateClientId == localClientId)
            {
                return false;
            }

            CoopRaidParticipantState candidate = system.GetParticipant(candidateClientId);
            return candidate != null && !candidate.IsFinished;
        }

        private static ulong PickBestTeammateClientId(CoopRaidParticipantSystem system, ulong localClientId)
        {
            ulong downedFallback = NoTargetClientId;
            IReadOnlyList<CoopRaidParticipantState> list = system.Participants;
            for (int i = 0; i < list.Count; i++)
            {
                CoopRaidParticipantState p = list[i];
                if (p.ClientId == localClientId || p.IsFinished)
                {
                    continue;
                }

                if (p.LifeState == PlayerLifeState.Alive)
                {
                    return p.ClientId;
                }

                if (downedFallback == NoTargetClientId && p.LifeState == PlayerLifeState.Downed)
                {
                    downedFallback = p.ClientId;
                }
            }

            return downedFallback;
        }
    }
}
