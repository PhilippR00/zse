using System;

namespace ZSE.Core.Simulation
{
    public enum ItemUseCancelReason
    {
        None = 0,
        Sprint = 1,
        Fire = 2,
        WeaponSwitch = 3
    }

    public readonly struct ItemUseCancelDecision
    {
        private readonly string _cancelToastDe;

        public static ItemUseCancelDecision KeepUsing => default;

        public bool ShouldCancel { get; }
        public ItemUseCancelReason Reason { get; }
        public bool SuppressFireThisFrame { get; }
        public string CancelToastDe => _cancelToastDe ?? string.Empty;

        public ItemUseCancelDecision(
            bool shouldCancel,
            ItemUseCancelReason reason,
            bool suppressFireThisFrame,
            string cancelToastDe)
        {
            ShouldCancel = shouldCancel;
            Reason = reason;
            SuppressFireThisFrame = suppressFireThisFrame;
            _cancelToastDe = cancelToastDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Stateless movement, action-block, cancel, and weapon-lowering rules for timed in-raid item use.
    /// Pure deterministic C# with zero UnityEngine dependencies and zero static fields.
    /// </summary>
    public static class ItemUseMovementRules
    {
        public const float ItemUseMoveSpeedMultiplier = 0.55f;
        public const float WeaponLowerSpeed = 9.0f;
        public const float WeaponRaiseSpeed = 7.5f;
        public const string CancelToastMessageDe = "Anwendung abgebrochen";

        public static ItemUseCancelDecision EvaluateCancelInput(
            bool isUsingItem,
            bool isMoving,
            bool sprintPressedOrHeld,
            bool firePressedThisFrame,
            bool weaponSwitchPressedThisFrame)
        {
            if (!isUsingItem)
            {
                return ItemUseCancelDecision.KeepUsing;
            }

            if (weaponSwitchPressedThisFrame)
            {
                return new ItemUseCancelDecision(
                    shouldCancel: true,
                    reason: ItemUseCancelReason.WeaponSwitch,
                    suppressFireThisFrame: firePressedThisFrame,
                    cancelToastDe: CancelToastMessageDe);
            }

            if (firePressedThisFrame)
            {
                return new ItemUseCancelDecision(
                    shouldCancel: true,
                    reason: ItemUseCancelReason.Fire,
                    suppressFireThisFrame: true,
                    cancelToastDe: CancelToastMessageDe);
            }

            if (isMoving && sprintPressedOrHeld)
            {
                return new ItemUseCancelDecision(
                    shouldCancel: true,
                    reason: ItemUseCancelReason.Sprint,
                    suppressFireThisFrame: false,
                    cancelToastDe: CancelToastMessageDe);
            }

            return ItemUseCancelDecision.KeepUsing;
        }

        public static float GetMoveSpeedMultiplier(bool isUsingItem)
        {
            return isUsingItem ? ItemUseMoveSpeedMultiplier : 1.0f;
        }

        /// <summary>
        /// Blocks jump, ADS, and reload while applying a timed item.
        /// Normal walking, crouching, looking around, and taking damage/bleeding remain allowed.
        /// </summary>
        public static bool AreCombatActionsBlocked(bool isUsingItem)
        {
            return isUsingItem;
        }

        public static float StepWeaponLowerBlend(float currentBlend01, bool isUsingItem, float dt)
        {
            float current = SimMath.ClampFinite(currentBlend01, 0f, 1f, 0f);
            float safeDt = (float)SimMath.SanitizeDelta(dt);
            if (safeDt <= 0f)
            {
                return current;
            }

            float target = isUsingItem ? 1f : 0f;
            float speed = isUsingItem ? WeaponLowerSpeed : WeaponRaiseSpeed;
            float maxStep = speed * safeDt;
            float delta = target - current;
            if (Math.Abs(delta) <= maxStep)
            {
                return target;
            }

            return delta > 0f ? current + maxStep : current - maxStep;
        }
    }
}
