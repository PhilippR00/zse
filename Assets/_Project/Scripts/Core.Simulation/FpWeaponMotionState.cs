using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Procedural first-person weapon pivot and left-hand IK pose offset emitted by Core.Simulation curves.
    /// Zero UnityEngine references and zero static mutable/reference fields.
    /// </summary>
    public readonly struct FpWeaponPoseOffset
    {
        public float PosX { get; }
        public float PosY { get; }
        public float PosZ { get; }
        public float PitchDeg { get; }
        public float YawDeg { get; }
        public float RollDeg { get; }
        public float LeftHandIkBlend01 { get; }
        public float LeftHandLocalOffsetX { get; }
        public float LeftHandLocalOffsetY { get; }
        public float LeftHandLocalOffsetZ { get; }

        public FpWeaponPoseOffset(
            float posX,
            float posY,
            float posZ,
            float pitchDeg,
            float yawDeg,
            float rollDeg,
            float leftHandIkBlend01 = 0f,
            float leftHandLocalOffsetX = 0f,
            float leftHandLocalOffsetY = 0f,
            float leftHandLocalOffsetZ = 0f)
        {
            PosX = SimMath.SanitizeFinite(posX, 0f);
            PosY = SimMath.SanitizeFinite(posY, 0f);
            PosZ = SimMath.SanitizeFinite(posZ, 0f);
            PitchDeg = SimMath.SanitizeFinite(pitchDeg, 0f);
            YawDeg = SimMath.SanitizeFinite(yawDeg, 0f);
            RollDeg = SimMath.SanitizeFinite(rollDeg, 0f);
            LeftHandIkBlend01 = SimMath.ClampFinite(leftHandIkBlend01, 0f, 1f, 0f);
            LeftHandLocalOffsetX = SimMath.SanitizeFinite(leftHandLocalOffsetX, 0f);
            LeftHandLocalOffsetY = SimMath.SanitizeFinite(leftHandLocalOffsetY, 0f);
            LeftHandLocalOffsetZ = SimMath.SanitizeFinite(leftHandLocalOffsetZ, 0f);
        }

        public static FpWeaponPoseOffset Zero => default;
    }

    /// <summary>
    /// Deterministic procedural keyframe curves for weapon switches, magazine/shotgun reloads,
    /// and item-use weapon lowering. Guarantees zero offsets at boundary states and PosZ &gt;= -0.06 m.
    /// </summary>
    public static class FpWeaponMotionCurves
    {
        public const float MinSafePosZ = -0.06f;
        public const float SwitchSwapPoint01 = 0.45f;

        public static FpWeaponPoseOffset EvaluateSwitchPose(float progress01, bool isHeavy)
        {
            float t = SimMath.ClampFinite(progress01, 0f, 1f, 0f);
            if (t <= 0f || t >= 1f)
            {
                return FpWeaponPoseOffset.Zero;
            }

            float dipY = isHeavy ? -0.30f : -0.24f;
            float dipX = isHeavy ? 0.045f : 0.032f;
            float dipZ = isHeavy ? -0.052f : -0.038f;
            float dipPitch = isHeavy ? 30.0f : 22.0f;
            float dipYaw = isHeavy ? -10.0f : -7.0f;
            float dipRoll = isHeavy ? 10.0f : 6.0f;

            if (t < SwitchSwapPoint01)
            {
                float u = t / SwitchSwapPoint01;
                float e = u * u;
                return new FpWeaponPoseOffset(
                    dipX * e,
                    dipY * e,
                    ClampSafeZ(dipZ * e),
                    dipPitch * e,
                    dipYaw * e,
                    dipRoll * e);
            }

            float r = (t - SwitchSwapPoint01) / (1f - SwitchSwapPoint01);
            float settle = 1f - EaseOutCubic(r);
            float overshootAmp = isHeavy ? 0.14f : 0.08f;
            float overshoot = (float)Math.Sin(r * Math.PI) * r * overshootAmp;
            float factor = settle - overshoot;

            return new FpWeaponPoseOffset(
                dipX * factor,
                dipY * factor,
                ClampSafeZ(dipZ * factor),
                dipPitch * factor,
                dipYaw * factor,
                dipRoll * factor);
        }

        public static FpWeaponPoseOffset EvaluateReloadPose(
            bool isShotgun,
            ShotgunReloadPhase shotgunPhase,
            float progress01,
            float shotgunStageProgress01)
        {
            return isShotgun
                ? EvaluateShotgunReloadPose(shotgunPhase, shotgunStageProgress01)
                : EvaluateMagazineReloadPose(progress01);
        }

        public static FpWeaponPoseOffset EvaluateItemUseLowerPose(float lowerBlend01)
        {
            float b = SimMath.ClampFinite(lowerBlend01, 0f, 1f, 0f);
            if (b <= 0f)
            {
                return FpWeaponPoseOffset.Zero;
            }

            return new FpWeaponPoseOffset(
                posX: -0.08f * b,
                posY: -0.22f * b,
                posZ: ClampSafeZ(-0.045f * b),
                pitchDeg: 28.0f * b,
                yawDeg: -18.0f * b,
                rollDeg: 14.0f * b);
        }

        private static FpWeaponPoseOffset EvaluateMagazineReloadPose(float progress01)
        {
            float t = SimMath.ClampFinite(progress01, 0f, 1f, 0f);
            if (t <= 0f || t >= 1f)
            {
                return FpWeaponPoseOffset.Zero;
            }

            // Piecewise smoothstep segments returning identically to zero at t=0 and t=1.
            float posX;
            float posY;
            float posZ;
            float pitch;
            float yaw;
            float roll;
            float ikBlend;
            float lhX;
            float lhY;
            float lhZ;

            if (t < 0.18f)
            {
                float e = SmoothStep01(t / 0.18f);
                posX = -0.020f * e;
                posY = -0.045f * e;
                posZ = -0.025f * e;
                pitch = -10.0f * e;
                yaw = 8.0f * e;
                roll = -16.0f * e;
                ikBlend = e;
                lhX = -0.020f * e;
                lhY = -0.140f * e;
                lhZ = -0.040f * e;
            }
            else if (t < 0.42f)
            {
                float e = SmoothStep01((t - 0.18f) / 0.24f);
                float kick = (float)Math.Sin(e * Math.PI);
                posX = Lerp(-0.020f, -0.028f, e);
                posY = Lerp(-0.045f, -0.068f, e) - (0.012f * kick);
                posZ = Lerp(-0.025f, -0.032f, e);
                pitch = Lerp(-10.0f, -15.0f, e);
                yaw = Lerp(8.0f, 11.0f, e);
                roll = Lerp(-16.0f, -21.0f, e);
                ikBlend = 1.0f;
                lhX = Lerp(-0.020f, -0.030f, e);
                lhY = Lerp(-0.140f, -0.260f, e);
                lhZ = Lerp(-0.040f, -0.055f, e);
            }
            else if (t < 0.64f)
            {
                float e = SmoothStep01((t - 0.42f) / 0.22f);
                float seatBump = (float)Math.Sin(Math.Clamp((e - 0.72f) / 0.28f, 0f, 1f) * Math.PI);
                posX = Lerp(-0.028f, -0.018f, e);
                posY = Lerp(-0.068f, -0.040f, e) + (0.018f * seatBump);
                posZ = Lerp(-0.032f, -0.022f, e);
                pitch = Lerp(-15.0f, -9.0f, e) + (3.5f * seatBump);
                yaw = Lerp(11.0f, 7.0f, e);
                roll = Lerp(-21.0f, -14.0f, e) + (4.0f * seatBump);
                ikBlend = 1.0f;
                lhX = Lerp(-0.030f, -0.015f, e);
                lhY = Lerp(-0.260f, -0.100f, e) + (0.025f * seatBump);
                lhZ = Lerp(-0.055f, -0.030f, e);
            }
            else if (t < 0.88f)
            {
                float e = SmoothStep01((t - 0.64f) / 0.24f);
                float rackPulse = (float)Math.Sin(Math.Clamp((e - 0.45f) / 0.55f, 0f, 1f) * Math.PI);
                posX = Lerp(-0.018f, -0.008f, e);
                posY = Lerp(-0.040f, -0.018f, e);
                posZ = Lerp(-0.022f, -0.028f, e) - (0.018f * rackPulse);
                pitch = Lerp(-9.0f, -3.5f, e) - (3.0f * rackPulse);
                yaw = Lerp(7.0f, 2.0f, e);
                roll = Lerp(-14.0f, 6.0f, e);
                ikBlend = Lerp(1.0f, 0.72f, e);
                lhX = Lerp(-0.015f, -0.040f, e);
                lhY = Lerp(-0.100f, 0.035f, e);
                lhZ = Lerp(-0.030f, -0.052f, e) - (0.020f * rackPulse);
            }
            else
            {
                float e = 1f - SmoothStep01((t - 0.88f) / 0.12f);
                posX = -0.008f * e;
                posY = -0.018f * e;
                posZ = -0.028f * e;
                pitch = -3.5f * e;
                yaw = 2.0f * e;
                roll = 6.0f * e;
                ikBlend = 0.72f * e;
                lhX = -0.040f * e;
                lhY = 0.035f * e;
                lhZ = -0.052f * e;
            }

            return new FpWeaponPoseOffset(
                posX,
                posY,
                ClampSafeZ(posZ),
                pitch,
                yaw,
                roll,
                ikBlend,
                lhX,
                lhY,
                lhZ);
        }

        private static FpWeaponPoseOffset EvaluateShotgunReloadPose(ShotgunReloadPhase phase, float stageProgress01)
        {
            if (phase == ShotgunReloadPhase.None)
            {
                return FpWeaponPoseOffset.Zero;
            }

            float s = SimMath.ClampFinite(stageProgress01, 0f, 1f, 0f);
            const float portPosX = -0.025f;
            const float portPosY = -0.042f;
            const float portPosZ = -0.030f;
            const float portPitch = -12.0f;
            const float portYaw = 14.0f;
            const float portRoll = -28.0f;
            const float portLhX = -0.020f;
            const float portLhY = -0.095f;
            const float portLhZ = -0.038f;

            if (phase == ShotgunReloadPhase.Start)
            {
                if (s <= 0f)
                {
                    return FpWeaponPoseOffset.Zero;
                }

                float e = SmoothStep01(s);
                return new FpWeaponPoseOffset(
                    portPosX * e,
                    portPosY * e,
                    ClampSafeZ(portPosZ * e),
                    portPitch * e,
                    portYaw * e,
                    portRoll * e,
                    0.85f * e,
                    portLhX * e,
                    portLhY * e,
                    portLhZ * e);
            }

            if (phase == ShotgunReloadPhase.InsertShell)
            {
                float push = (float)Math.Sin(s * Math.PI);
                return new FpWeaponPoseOffset(
                    portPosX + (0.006f * push),
                    portPosY + (0.014f * push),
                    ClampSafeZ(portPosZ - (0.010f * push)),
                    portPitch - (3.5f * push),
                    portYaw + (2.5f * push),
                    portRoll - (4.0f * push),
                    0.85f + (0.15f * push),
                    portLhX + (0.018f * push),
                    portLhY + (0.048f * push),
                    portLhZ + (0.018f * push));
            }

            // EndPump: return from loading port to ready with a tactile forend pump stroke.
            if (s >= 1f)
            {
                return FpWeaponPoseOffset.Zero;
            }

            float ret = 1f - SmoothStep01(s);
            float pumpStroke = (float)Math.Sin(s * Math.PI);
            return new FpWeaponPoseOffset(
                portPosX * ret,
                (portPosY * ret) - (0.010f * pumpStroke),
                ClampSafeZ((portPosZ * ret) - (0.026f * pumpStroke)),
                (portPitch * ret) + (6.0f * pumpStroke),
                portYaw * ret,
                portRoll * ret,
                0.85f * ret,
                portLhX * ret,
                portLhY * ret,
                (portLhZ * ret) - (0.048f * pumpStroke));
        }

        private static float ClampSafeZ(float z) => Math.Max(MinSafePosZ, SimMath.SanitizeFinite(z, 0f));

        private static float SmoothStep01(float x)
        {
            float c = Math.Clamp(x, 0f, 1f);
            return c * c * (3f - (2f * c));
        }

        private static float EaseOutCubic(float x)
        {
            float c = 1f - Math.Clamp(x, 0f, 1f);
            return 1f - (c * c * c);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + ((b - a) * Math.Clamp(t, 0f, 1f));
        }
    }

    /// <summary>
    /// Deterministic state machine for weapon switch draw animations, mid-dip model swap signaling,
    /// and draw-phase fire/ADS gating.
    /// Zero UnityEngine references and zero static mutable/reference fields.
    /// </summary>
    public sealed class FpWeaponMotionState
    {
        public const float LightDrawDurationSeconds = 0.30f;
        public const float HeavyDrawDurationSeconds = 0.48f;
        public const float SwapPoint01 = FpWeaponMotionCurves.SwitchSwapPoint01;

        public bool EnforceDrawFireGuard { get; set; } = true;
        public bool IsDrawing { get; private set; }
        public float DrawDurationSeconds { get; private set; }
        public float DrawElapsedSeconds { get; private set; }
        public float DrawProgress01 => IsDrawing && DrawDurationSeconds > 0.0001f
            ? Math.Clamp(DrawElapsedSeconds / DrawDurationSeconds, 0f, 1f)
            : 0f;
        public bool ShouldSwapVisualModel { get; private set; }
        public bool HasSwappedVisualModelThisSwitch { get; private set; }
        public bool IsCurrentSwitchHeavy { get; private set; }
        public ActiveWeaponSlot FromSlot { get; private set; }
        public ActiveWeaponSlot ToSlot { get; private set; }
        public string TargetWeaponId { get; private set; } = string.Empty;
        public bool CanFireOrAds => !EnforceDrawFireGuard || !IsDrawing;

        public static bool IsHeavyWeapon(string weaponId, WeaponClass weaponClass, float weightKg)
        {
            if (weaponClass == WeaponClass.Sniper ||
                weaponClass == WeaponClass.Dmr ||
                weaponClass == WeaponClass.Shotgun ||
                weaponClass == WeaponClass.MeleeHeavy)
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(weaponId))
            {
                string id = weaponId.Trim();
                if (string.Equals(id, "gun_sniper_308", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "gun_dmr_sks", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_sledgehammer", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_fire_axe", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return SimMath.IsFinite(weightKg) && weightKg >= 2.60f;
        }

        public static float ComputeDrawDurationSeconds(string weaponId, WeaponClass weaponClass, float weightKg)
        {
            if (!string.IsNullOrWhiteSpace(weaponId))
            {
                string id = weaponId.Trim();
                if (string.Equals(id, "gun_sniper_308", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "gun_dmr_sks", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_sledgehammer", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_fire_axe", StringComparison.OrdinalIgnoreCase))
                {
                    return HeavyDrawDurationSeconds;
                }

                if (string.Equals(id, "gun_pistol_9mm", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_combat_knife", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, "melee_police_baton", StringComparison.OrdinalIgnoreCase))
                {
                    return LightDrawDurationSeconds;
                }
            }

            if (weaponClass == WeaponClass.Sniper || weaponClass == WeaponClass.Dmr)
            {
                return HeavyDrawDurationSeconds;
            }

            if (weaponClass == WeaponClass.Pistol || weaponClass == WeaponClass.MeleeLight)
            {
                return LightDrawDurationSeconds;
            }

            float w = SimMath.ClampFinite(weightKg, 0.45f, 4.50f, 1.15f);
            float t = Math.Clamp((w - 1.15f) / (3.75f - 1.15f), 0f, 1f);
            return LightDrawDurationSeconds + ((HeavyDrawDurationSeconds - LightDrawDurationSeconds) * t);
        }

        public void BeginWeaponSwitch(
            ActiveWeaponSlot fromSlot,
            ActiveWeaponSlot toSlot,
            string targetWeaponId,
            WeaponClass targetClass,
            float targetWeightKg)
        {
            FromSlot = fromSlot;
            ToSlot = toSlot;
            TargetWeaponId = targetWeaponId ?? string.Empty;
            IsCurrentSwitchHeavy = IsHeavyWeapon(TargetWeaponId, targetClass, targetWeightKg);
            DrawDurationSeconds = ComputeDrawDurationSeconds(TargetWeaponId, targetClass, targetWeightKg);
            DrawElapsedSeconds = 0f;
            ShouldSwapVisualModel = false;
            HasSwappedVisualModelThisSwitch = false;
            IsDrawing = true;
        }

        /// <summary>
        /// Advances the active weapon switch animation by deltaSeconds.
        /// Returns true on the single step where progress reaches or crosses SwapPoint01 (0.45).
        /// </summary>
        public bool Tick(float deltaSeconds)
        {
            ShouldSwapVisualModel = false;
            if (!IsDrawing || !SimMath.IsFinite(deltaSeconds) || deltaSeconds <= 0f)
            {
                return false;
            }

            DrawElapsedSeconds += deltaSeconds;
            float progress = DrawDurationSeconds > 0.0001f
                ? Math.Clamp(DrawElapsedSeconds / DrawDurationSeconds, 0f, 1f)
                : 1f;

            bool swappedThisStep = false;
            if (!HasSwappedVisualModelThisSwitch && progress >= SwapPoint01)
            {
                HasSwappedVisualModelThisSwitch = true;
                ShouldSwapVisualModel = true;
                swappedThisStep = true;
            }

            if (DrawElapsedSeconds >= DrawDurationSeconds - 1e-6f)
            {
                IsDrawing = false;
                DrawElapsedSeconds = DrawDurationSeconds;
            }

            return swappedThisStep;
        }

        public bool ConsumeSwapSignal()
        {
            if (!ShouldSwapVisualModel)
            {
                return false;
            }

            ShouldSwapVisualModel = false;
            return true;
        }

        public FpWeaponPoseOffset EvaluateCurrentSwitchPose()
        {
            return IsDrawing
                ? FpWeaponMotionCurves.EvaluateSwitchPose(DrawProgress01, IsCurrentSwitchHeavy)
                : FpWeaponPoseOffset.Zero;
        }

        public void Reset()
        {
            IsDrawing = false;
            DrawDurationSeconds = 0f;
            DrawElapsedSeconds = 0f;
            ShouldSwapVisualModel = false;
            HasSwappedVisualModelThisSwitch = false;
            IsCurrentSwitchHeavy = false;
            FromSlot = ActiveWeaponSlot.Unarmed;
            ToSlot = ActiveWeaponSlot.Unarmed;
            TargetWeaponId = string.Empty;
        }
    }

    /// <summary>
    /// Stateless camera-space wrist and guard-angle offsets for first-person unarmed boxing fists.
    /// Zero UnityEngine references and zero static mutable/reference fields.
    /// </summary>
    public readonly struct FpUnarmedMotionPose
    {
        public float RightPosX { get; }
        public float RightPosY { get; }
        public float RightPosZ { get; }
        public float LeftPosX { get; }
        public float LeftPosY { get; }
        public float LeftPosZ { get; }
        public float RightPitchDeg { get; }
        public float RightYawDeg { get; }
        public float LeftPitchDeg { get; }
        public float LeftYawDeg { get; }

        public FpUnarmedMotionPose(
            float rightPosX,
            float rightPosY,
            float rightPosZ,
            float leftPosX,
            float leftPosY,
            float leftPosZ,
            float rightPitchDeg,
            float rightYawDeg,
            float leftPitchDeg,
            float leftYawDeg)
        {
            RightPosX = SimMath.SanitizeFinite(rightPosX, 0f);
            RightPosY = SimMath.SanitizeFinite(rightPosY, 0f);
            RightPosZ = SimMath.SanitizeFinite(rightPosZ, 0f);
            LeftPosX = SimMath.SanitizeFinite(leftPosX, 0f);
            LeftPosY = SimMath.SanitizeFinite(leftPosY, 0f);
            LeftPosZ = SimMath.SanitizeFinite(leftPosZ, 0f);
            RightPitchDeg = SimMath.SanitizeFinite(rightPitchDeg, 0f);
            RightYawDeg = SimMath.SanitizeFinite(rightYawDeg, 0f);
            LeftPitchDeg = SimMath.SanitizeFinite(leftPitchDeg, 0f);
            LeftYawDeg = SimMath.SanitizeFinite(leftYawDeg, 0f);
        }

        public static FpUnarmedMotionPose Zero => default;
    }

    /// <summary>
    /// Deterministic procedural breathing, walk bob, counter-phase arm swing, sprint pump,
    /// and crouch dampening curves for first-person unarmed fists ([3] Fäuste).
    /// Returns exact Zero at idlePhaseRad=0 and moveBlend01=0, and yields cleanly during punches.
    /// </summary>
    public static class FpUnarmedMotionCurves
    {
        public const float IdleSpeedRadPerSec = 1.65f;
        public const float WalkStrideSpeedRadPerSec = 7.60f;
        public const float SprintStrideSpeedRadPerSec = 11.80f;
        public const float CrouchStrideSpeedMultiplier = 0.72f;
        public const float CrouchAmplitudeMultiplier = 0.55f;
        public const float MinSafeWristZ = 0.24f;

        public static float ComputeStrideSpeedRadPerSec(float sprintBlend01, float crouchBlend01)
        {
            float sprint = SimMath.ClampFinite(sprintBlend01, 0f, 1f, 0f);
            float crouch = SimMath.ClampFinite(crouchBlend01, 0f, 1f, 0f);
            float baseSpeed = WalkStrideSpeedRadPerSec + ((SprintStrideSpeedRadPerSec - WalkStrideSpeedRadPerSec) * sprint);
            return baseSpeed * (1f + ((CrouchStrideSpeedMultiplier - 1f) * crouch));
        }

        public static FpUnarmedMotionPose Evaluate(
            float idlePhaseRad,
            float stridePhaseRad,
            float moveBlend01,
            float sprintBlend01,
            float crouchBlend01,
            float bobIntensity = 1f,
            float punchSuppress01 = 0f)
        {
            float idlePhase = SimMath.SanitizeFinite(idlePhaseRad, 0f);
            float stridePhase = SimMath.SanitizeFinite(stridePhaseRad, 0f);
            float move = SimMath.ClampFinite(moveBlend01, 0f, 1f, 0f);
            float sprint = SimMath.ClampFinite(sprintBlend01, 0f, 1f, 0f);
            float crouch = SimMath.ClampFinite(crouchBlend01, 0f, 1f, 0f);
            float intensity = SimMath.ClampFinite(bobIntensity, 0f, 1.5f, 1f);
            float suppress = 1f - SimMath.ClampFinite(punchSuppress01, 0f, 1f, 0f);

            if (intensity <= 0.0001f || suppress <= 0.0001f)
            {
                return FpUnarmedMotionPose.Zero;
            }

            float crouchMul = 1f + ((CrouchAmplitudeMultiplier - 1f) * crouch);
            float idleAmp = crouchMul * intensity * suppress;
            float moveAmp = move * crouchMul * intensity * suppress;

            // Subtle breathing sway (zero at idlePhase=0 so base guard bind pose stays untouched).
            float idleSin = (float)Math.Sin(idlePhase);
            float idleHalfSin = (float)Math.Sin(idlePhase * 0.5f);
            float idleRX = idleHalfSin * 0.0035f * idleAmp;
            float idleRY = idleSin * 0.0085f * idleAmp;
            float idleRZ = idleSin * 0.0045f * idleAmp;
            float idleLX = idleHalfSin * 0.0035f * idleAmp;
            float idleLY = idleSin * 0.0070f * idleAmp;
            float idleLZ = -idleSin * 0.0020f * idleAmp;
            float idlePitchR = -idleSin * 1.1f * idleAmp;
            float idlePitchL = -idleSin * 0.9f * idleAmp;

            if (moveAmp <= 0.0001f)
            {
                return new FpUnarmedMotionPose(
                    idleRX, idleRY, idleRZ,
                    idleLX, idleLY, idleLZ,
                    idlePitchR, 0f,
                    idlePitchL, 0f);
            }

            // C1-smooth double-frequency footstep dip + counter-phase boxing-guard arm pump.
            float s = (float)Math.Sin(stridePhase);
            float stepDip = -(0.5f - (0.5f * (float)Math.Cos(2.0 * stridePhase)));

            float dipAmp = (0.018f + ((0.028f - 0.018f) * sprint)) * moveAmp;
            float sprintDropY = -0.010f * sprint * moveAmp;
            float liftAmp = (0.014f + ((0.022f - 0.014f) * sprint)) * moveAmp;
            float swayX = (0.016f + ((0.024f - 0.016f) * sprint)) * moveAmp * s;
            float pumpZ = (0.028f + ((0.058f - 0.028f) * sprint)) * moveAmp * s;
            float pitchAmp = (4.5f + ((10.0f - 4.5f) * sprint)) * moveAmp;
            float yawAmp = (3.5f + ((6.0f - 3.5f) * sprint)) * moveAmp;

            return new FpUnarmedMotionPose(
                rightPosX: idleRX + swayX,
                rightPosY: idleRY + sprintDropY + (dipAmp * stepDip) + (liftAmp * s),
                rightPosZ: idleRZ + pumpZ,
                leftPosX: idleLX + swayX,
                leftPosY: idleLY + sprintDropY + (dipAmp * stepDip) - (liftAmp * s),
                leftPosZ: idleLZ - pumpZ,
                rightPitchDeg: idlePitchR - (pitchAmp * s),
                rightYawDeg: -yawAmp * s,
                leftPitchDeg: idlePitchL + (pitchAmp * s),
                leftYawDeg: -yawAmp * s);
        }
    }
}
