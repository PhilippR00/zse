using System;

namespace ZSE.Core.Simulation
{
    public enum DirectionalDamageSourceKind : byte
    {
        Undirected = 0,
        ZombieMelee = 1,
        ZombieBruiserCharge = 2,
        RaiderGunshot = 3,
        RaiderMelee = 4,
        Tripwire = 5
    }

    public readonly struct DirectionalDamageCameraPunch
    {
        public static DirectionalDamageCameraPunch Zero => default;

        public float PitchDegrees { get; }
        public float YawDegrees { get; }
        public float RollDegrees { get; }

        public DirectionalDamageCameraPunch(float pitchDegrees, float yawDegrees, float rollDegrees)
        {
            PitchDegrees = pitchDegrees;
            YawDegrees = yawDegrees;
            RollDegrees = rollDegrees;
        }
    }

    public readonly struct DirectionalDamageIndicatorSlot
    {
        public static DirectionalDamageIndicatorSlot Inactive => default;

        public bool IsActive { get; }
        public float RelativeAngleDegrees { get; }
        public float Alpha01 { get; }
        public float Severity01 { get; }
        public DirectionalDamageSourceKind SourceKind { get; }
        public float RemainingSeconds { get; }

        public DirectionalDamageIndicatorSlot(
            bool isActive,
            float relativeAngleDegrees,
            float alpha01,
            float severity01,
            DirectionalDamageSourceKind sourceKind,
            float remainingSeconds)
        {
            IsActive = isActive;
            RelativeAngleDegrees = relativeAngleDegrees;
            Alpha01 = alpha01;
            Severity01 = severity01;
            SourceKind = sourceKind;
            RemainingSeconds = remainingSeconds;
        }
    }

    /// <summary>
    /// Deterministic, allocation-free tracker for up to 3 simultaneous directional damage arcs
    /// and calibrated camera punch impulses. Pure C# with zero UnityEngine dependencies and zero static fields.
    /// </summary>
    public sealed class DirectionalDamageIndicatorTracker
    {
        public const int MaxIndicators = 3;
        public const float FadeDurationSeconds = 1.15f;
        public const float MinSeverity = 0.2f;
        public const float MaxSeverity = 1.0f;
        public const float AdsGunshotPunchMultiplier = 0.6f;
        public const float MaxAbsPitchDegrees = 4.5f;
        public const float MaxAbsYawDegrees = 3.5f;
        public const float MaxAbsRollDegrees = 4.5f;

        private const float YawToRollRatio = 0.5f;

        private struct ActiveSlot
        {
            public bool IsActive;
            public SimVector3 AttackerWorldPos;
            public float Severity01;
            public DirectionalDamageSourceKind SourceKind;
            public float RemainingSeconds;
            public uint Sequence;
        }

        private readonly ActiveSlot[] _slots = new ActiveSlot[MaxIndicators];
        private uint _nextSequence;

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxIndicators; i++)
                {
                    if (_slots[i].IsActive)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < MaxIndicators; i++)
            {
                _slots[i] = default;
            }

            _nextSequence = 0;
        }

        public void Tick(float deltaSeconds)
        {
            float dt = (float)SimMath.SanitizeDelta(deltaSeconds);
            if (dt <= 0f)
            {
                return;
            }

            for (int i = 0; i < MaxIndicators; i++)
            {
                if (!_slots[i].IsActive)
                {
                    continue;
                }

                float remaining = _slots[i].RemainingSeconds - dt;
                if (remaining <= 0f)
                {
                    _slots[i] = default;
                }
                else
                {
                    _slots[i].RemainingSeconds = remaining;
                }
            }
        }

        public DirectionalDamageCameraPunch RecordDirectionalHit(
            SimVector3 attackerWorldPos,
            SimVector3 playerWorldPos,
            float playerYawDegrees,
            int damage,
            int maxHp,
            DirectionalDamageSourceKind sourceKind,
            bool isAimingDownSights,
            float cameraBobIntensity)
        {
            if (sourceKind == DirectionalDamageSourceKind.Undirected ||
                !Enum.IsDefined(typeof(DirectionalDamageSourceKind), sourceKind) ||
                damage <= 0)
            {
                return DirectionalDamageCameraPunch.Zero;
            }

            float rawSeverity = maxHp > 0 ? (float)damage / maxHp : 1.0f;
            float severity01 = SimMath.ClampFinite(rawSeverity, MinSeverity, MaxSeverity, MinSeverity);

            int slotIndex = SelectTargetSlotIndex();
            _slots[slotIndex] = new ActiveSlot
            {
                IsActive = true,
                AttackerWorldPos = attackerWorldPos,
                Severity01 = severity01,
                SourceKind = sourceKind,
                RemainingSeconds = FadeDurationSeconds,
                Sequence = unchecked(++_nextSequence)
            };

            float relativeAngleDeg = ComputeRelativeScreenAngleDegrees(playerWorldPos, playerYawDegrees, attackerWorldPos);
            return ComputeCameraPunch(relativeAngleDeg, severity01, sourceKind, isAimingDownSights, cameraBobIntensity);
        }

        public DirectionalDamageIndicatorSlot GetSlotView(
            int slotIndex,
            SimVector3 currentPlayerWorldPos,
            float currentPlayerYawDegrees)
        {
            if (slotIndex < 0 || slotIndex >= MaxIndicators)
            {
                return DirectionalDamageIndicatorSlot.Inactive;
            }

            ref ActiveSlot slot = ref _slots[slotIndex];
            if (!slot.IsActive)
            {
                return DirectionalDamageIndicatorSlot.Inactive;
            }

            float relativeAngleDeg = ComputeRelativeScreenAngleDegrees(
                currentPlayerWorldPos,
                currentPlayerYawDegrees,
                slot.AttackerWorldPos);
            float alpha01 = Math.Clamp(slot.RemainingSeconds / FadeDurationSeconds, 0f, 1f);

            return new DirectionalDamageIndicatorSlot(
                isActive: true,
                relativeAngleDegrees: relativeAngleDeg,
                alpha01: alpha01,
                severity01: slot.Severity01,
                sourceKind: slot.SourceKind,
                remainingSeconds: slot.RemainingSeconds);
        }

        /// <summary>
        /// Computes the signed horizontal angle in [-180, +180] degrees from player forward to attacker.
        /// Unity yaw convention: yaw = 0 faces +Z (forward), yaw = +90 faces +X (right).
        /// Result: 0 = front, +90 = right, -90 = left, +-180 = behind.
        /// </summary>
        public static float ComputeRelativeScreenAngleDegrees(
            SimVector3 playerPos,
            float playerYawDegrees,
            SimVector3 attackerPos)
        {
            if (!SimMath.IsFinite(playerPos.X) || !SimMath.IsFinite(playerPos.Z) ||
                !SimMath.IsFinite(attackerPos.X) || !SimMath.IsFinite(attackerPos.Z) ||
                !SimMath.IsFinite(playerYawDegrees))
            {
                return 0f;
            }

            double dx = (double)attackerPos.X - playerPos.X;
            double dz = (double)attackerPos.Z - playerPos.Z;
            if ((dx * dx) + (dz * dz) < 1e-8)
            {
                return 0f;
            }

            double yawRad = playerYawDegrees * (Math.PI / 180.0);
            double sinYaw = Math.Sin(yawRad);
            double cosYaw = Math.Cos(yawRad);

            double forwardDot = (dx * sinYaw) + (dz * cosYaw);
            double rightDot = (dx * cosYaw) - (dz * sinYaw);

            double angleDeg = Math.Atan2(rightDot, forwardDot) * (180.0 / Math.PI);
            return (float)angleDeg;
        }

        private int SelectTargetSlotIndex()
        {
            for (int i = 0; i < MaxIndicators; i++)
            {
                if (!_slots[i].IsActive)
                {
                    return i;
                }
            }

            int bestIndex = 0;
            for (int i = 1; i < MaxIndicators; i++)
            {
                if (IsSlotMoreReplaceable(ref _slots[i], ref _slots[bestIndex]))
                {
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        private static bool IsSlotMoreReplaceable(ref ActiveSlot candidate, ref ActiveSlot currentBest)
        {
            if (Math.Abs(candidate.RemainingSeconds - currentBest.RemainingSeconds) > 1e-4f)
            {
                return candidate.RemainingSeconds < currentBest.RemainingSeconds;
            }

            if (Math.Abs(candidate.Severity01 - currentBest.Severity01) > 1e-4f)
            {
                return candidate.Severity01 < currentBest.Severity01;
            }

            return unchecked((int)(candidate.Sequence - currentBest.Sequence)) < 0;
        }

        private static DirectionalDamageCameraPunch ComputeCameraPunch(
            float relativeAngleDegrees,
            float severity01,
            DirectionalDamageSourceKind sourceKind,
            bool isAimingDownSights,
            float cameraBobIntensity)
        {
            float bobScale = SimMath.ClampFinite(cameraBobIntensity, 0f, 1f, 1f);
            if (bobScale <= 0f)
            {
                return DirectionalDamageCameraPunch.Zero;
            }

            float severityT = (severity01 - MinSeverity) / (MaxSeverity - MinSeverity);
            float baseDegrees = GetBasePunchDegrees(sourceKind, severityT);

            if (sourceKind == DirectionalDamageSourceKind.RaiderGunshot && isAimingDownSights)
            {
                baseDegrees *= AdsGunshotPunchMultiplier;
            }

            float scaledDegrees = baseDegrees * bobScale;
            double angleRad = relativeAngleDegrees * (Math.PI / 180.0);
            float sinA = (float)Math.Sin(angleRad);
            float cosA = (float)Math.Cos(angleRad);

            // Unity left-handed FPS camera:
            // - Front hit (cosA > 0) kicks head back (look up -> negative X pitch).
            // - Right hit (sinA > 0) rolls head away to the left (positive Z roll) and yaws slightly left (negative Y yaw).
            float pitch = Math.Clamp(-cosA * scaledDegrees, -MaxAbsPitchDegrees, MaxAbsPitchDegrees);
            float yaw = Math.Clamp(-sinA * scaledDegrees * YawToRollRatio, -MaxAbsYawDegrees, MaxAbsYawDegrees);
            float roll = Math.Clamp(sinA * scaledDegrees, -MaxAbsRollDegrees, MaxAbsRollDegrees);

            return new DirectionalDamageCameraPunch(
                pitch == 0f ? 0f : pitch,
                yaw == 0f ? 0f : yaw,
                roll == 0f ? 0f : roll);
        }

        private static float GetBasePunchDegrees(DirectionalDamageSourceKind sourceKind, float severityT)
        {
            switch (sourceKind)
            {
                case DirectionalDamageSourceKind.ZombieBruiserCharge:
                    return Lerp(3.1f, 4.0f, severityT);
                case DirectionalDamageSourceKind.Tripwire:
                    return Lerp(2.6f, 3.5f, severityT);
                case DirectionalDamageSourceKind.ZombieMelee:
                    return Lerp(2.5f, 3.4f, severityT);
                case DirectionalDamageSourceKind.RaiderMelee:
                    return Lerp(2.5f, 3.3f, severityT);
                case DirectionalDamageSourceKind.RaiderGunshot:
                    return Lerp(1.0f, 1.8f, severityT);
                default:
                    return 0f;
            }
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + ((b - a) * Math.Clamp(t, 0f, 1f));
        }
    }
}
