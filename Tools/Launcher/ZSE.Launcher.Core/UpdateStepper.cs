using System;
using System.Collections.Generic;

namespace ZSE.Launcher.Core
{
    public enum UpdateStepPhase
    {
        CheckVersion = 0,
        Download = 1,
        VerifySha256 = 2,
        Extract = 3,
        Install = 4,
        Ready = 5
    }

    public enum StepVisualStatus
    {
        Pending = 0,
        Active = 1,
        Completed = 2,
        Error = 3
    }

    public sealed class UpdateStepDefinition
    {
        public UpdateStepPhase Phase { get; }
        public int Number { get; }
        public string Label { get; }

        public UpdateStepDefinition(UpdateStepPhase phase, int number, string label)
        {
            Phase = phase;
            Number = number;
            Label = label;
        }
    }

    public sealed class UpdateStepState
    {
        public UpdateStepPhase ActivePhase { get; }
        public bool IsDelta { get; }
        public bool IsCompleted { get; }
        public bool HasError { get; }
        public IReadOnlyList<StepVisualStatus> StepStatuses { get; }

        public UpdateStepState(
            UpdateStepPhase activePhase,
            bool isDelta,
            bool isCompleted,
            bool hasError,
            IReadOnlyList<StepVisualStatus> stepStatuses)
        {
            ActivePhase = activePhase;
            IsDelta = isDelta;
            IsCompleted = isCompleted;
            HasError = hasError;
            StepStatuses = stepStatuses;
        }
    }

    /// <summary>
    /// Maps UpdateProgress reports into the canonical 6-phase launcher stepper:
    /// 1. Version prüfen -> 2. Download -> 3. SHA-256 -> 4. Entpacken -> 5. Installieren -> 6. Bereit.
    /// </summary>
    public static class UpdateStepper
    {
        public static readonly IReadOnlyList<UpdateStepDefinition> Steps = new[]
        {
            new UpdateStepDefinition(UpdateStepPhase.CheckVersion, 1, "Version prüfen"),
            new UpdateStepDefinition(UpdateStepPhase.Download, 2, "Download"),
            new UpdateStepDefinition(UpdateStepPhase.VerifySha256, 3, "SHA-256"),
            new UpdateStepDefinition(UpdateStepPhase.Extract, 4, "Entpacken"),
            new UpdateStepDefinition(UpdateStepPhase.Install, 5, "Installieren"),
            new UpdateStepDefinition(UpdateStepPhase.Ready, 6, "Bereit")
        };

        public static UpdateStepState MapFromProgress(
            UpdateProgress progress,
            bool knownDelta = false,
            UpdateStepPhase? minPhase = null)
        {
            string stage = progress.Stage ?? string.Empty;
            string lower = stage.ToLowerInvariant();
            bool isDelta = knownDelta || lower.Contains("delta") || lower.Contains("chunk");

            UpdateStepPhase mapped = InferPhase(lower, progress.Percent, progress.TotalBytes);
            if (minPhase.HasValue && mapped < minPhase.Value)
            {
                mapped = minPhase.Value;
            }

            bool completed = mapped == UpdateStepPhase.Ready && progress.Percent >= 100;
            return BuildState(mapped, isDelta, completed, hasError: false);
        }

        public static UpdateStepState BuildState(
            UpdateStepPhase activePhase,
            bool isDelta,
            bool isCompleted,
            bool hasError)
        {
            var statuses = new StepVisualStatus[Steps.Count];
            int activeIdx = (int)activePhase;

            for (int i = 0; i < Steps.Count; i++)
            {
                if (isCompleted)
                {
                    statuses[i] = StepVisualStatus.Completed;
                }
                else if (i < activeIdx)
                {
                    statuses[i] = StepVisualStatus.Completed;
                }
                else if (i == activeIdx)
                {
                    statuses[i] = hasError ? StepVisualStatus.Error : StepVisualStatus.Active;
                }
                else
                {
                    statuses[i] = StepVisualStatus.Pending;
                }
            }

            return new UpdateStepState(activePhase, isDelta, isCompleted, hasError, statuses);
        }

        private static UpdateStepPhase InferPhase(string lowerStage, int percent, long totalBytes)
        {
            if (percent >= 100 ||
                lowerStage.Contains("bereit") ||
                lowerStage.Contains("ist aktuell") ||
                lowerStage.Contains("offline-modus"))
            {
                return UpdateStepPhase.Ready;
            }

            if (lowerStage.Contains("atomar") ||
                lowerStage.Contains("installiere") ||
                lowerStage.Contains("verknüpfung") ||
                lowerStage.Contains("starte aktualisierten") ||
                percent >= 93)
            {
                return UpdateStepPhase.Install;
            }

            if (lowerStage.Contains("entpack") ||
                lowerStage.Contains("setze ") ||
                lowerStage.Contains("zusammensetz"))
            {
                return UpdateStepPhase.Extract;
            }

            if (lowerStage.Contains("sha-256") ||
                lowerStage.Contains("prüfsumme") ||
                lowerStage.Contains("verifizier"))
            {
                return UpdateStepPhase.VerifySha256;
            }

            if (lowerStage.Contains("delta-index") ||
                lowerStage.Contains("lokale dateien") ||
                lowerStage.Contains("vorhandene chunks") ||
                lowerStage.Contains("prüfe"))
            {
                return UpdateStepPhase.CheckVersion;
            }

            if (lowerStage.Contains("lade ") ||
                lowerStage.Contains("download") ||
                lowerStage.Contains("herunter") ||
                totalBytes > 0)
            {
                return UpdateStepPhase.Download;
            }

            return UpdateStepPhase.CheckVersion;
        }
    }
}
