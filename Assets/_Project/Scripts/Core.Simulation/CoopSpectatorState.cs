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

        public void Reset()
        {
            IsSpectating = false;
            LocalClientId = 0UL;
            IsHost = false;
            ObservedClientId = NoTargetClientId;
            HostEmergencyAbortArmed = false;
            ShouldTransitionToSquadCompletionSummary = false;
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

            List<ulong> candidates = GatherObservableTeammateIds(system, LocalClientId);
            if (candidates.Count == 0)
            {
                ObservedClientId = NoTargetClientId;
                return false;
            }

            int currentIndex = -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i] == ObservedClientId)
                {
                    currentIndex = i;
                    break;
                }
            }

            ulong previous = ObservedClientId;
            if (currentIndex < 0)
            {
                ObservedClientId = candidates[0];
                return ObservedClientId != previous;
            }

            if (candidates.Count == 1)
            {
                ObservedClientId = candidates[0];
                return false;
            }

            int step = direction >= 0 ? 1 : -1;
            int nextIndex = ((currentIndex + step) % candidates.Count + candidates.Count) % candidates.Count;
            ObservedClientId = candidates[nextIndex];
            return ObservedClientId != previous;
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

        private static List<ulong> GatherObservableTeammateIds(CoopRaidParticipantSystem system, ulong localClientId)
        {
            var result = new List<ulong>(CoopLobbyState.MaxPlayers);
            IReadOnlyList<CoopRaidParticipantState> list = system.Participants;
            for (int i = 0; i < list.Count; i++)
            {
                CoopRaidParticipantState p = list[i];
                if (p.ClientId != localClientId && !p.IsFinished)
                {
                    result.Add(p.ClientId);
                }
            }

            return result;
        }
    }
}
