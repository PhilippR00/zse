using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum LootSearchTickOutcome
    {
        None = 0,
        InProgress = 1,
        Completed = 2,
        Cancelled = 3
    }

    public enum LootSearchCancelReason
    {
        None = 0,
        MovementDrift = 1,
        OutOfRange = 2,
        Sprinting = 3,
        WeaponAction = 4,
        DownedOrDead = 5,
        LineOfSightLost = 6,
        PlayerCancelled = 7,
        InvalidState = 8
    }

    /// <summary>
    /// Mutable runtime state of a single spawned loot container (search flag + 0..3 slots + bitmask replication).
    /// Zero UnityEngine dependencies, zero mutable static state.
    /// </summary>
    public sealed class LootContainerRuntimeState
    {
        private readonly LootContainerSlotItem[] _slots;
        private byte _takenMask;

        public int SlotId { get; }
        public LootContainerVisualKind VisualKind { get; }
        public LootContainerSizeClass SizeClass { get; }
        public string DisplayLabel { get; }
        public string SubtitleLabel { get; }
        public float SearchDurationSeconds { get; }
        public bool IsSearched { get; private set; }
        public IReadOnlyList<LootContainerSlotItem> Slots => _slots;
        public byte TakenMask => _takenMask;

        public int RemainingItemCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if ((_takenMask & (byte)(1 << i)) == 0)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public bool IsFullyLooted => IsSearched && RemainingItemCount == 0;

        public LootContainerRuntimeState(PlannedContainerSpawn planned)
            : this(
                planned != null ? planned.SlotId : throw new ArgumentNullException(nameof(planned)),
                planned.VisualKind,
                planned.SizeClass,
                planned.DisplayLabel,
                planned.SubtitleLabel,
                planned.SearchDurationSeconds,
                planned.Items,
                isSearched: false,
                takenMask: 0)
        {
        }

        public LootContainerRuntimeState(
            int slotId,
            LootContainerVisualKind visualKind,
            LootContainerSizeClass sizeClass,
            string displayLabel,
            string subtitleLabel,
            float searchDurationSeconds,
            IReadOnlyList<LootContainerSlotItem> items,
            bool isSearched = false,
            byte takenMask = 0)
        {
            SlotId = slotId;
            VisualKind = visualKind;
            SizeClass = sizeClass;
            DisplayLabel = displayLabel ?? string.Empty;
            SubtitleLabel = subtitleLabel ?? string.Empty;
            SearchDurationSeconds = searchDurationSeconds > 0f ? searchDurationSeconds : 0.8f;

            int count = items != null ? Math.Min(3, items.Count) : 0;
            _slots = new LootContainerSlotItem[count];
            byte initialMask = 0;
            for (int i = 0; i < count; i++)
            {
                LootContainerSlotItem src = items[i];
                bool taken = (takenMask & (byte)(1 << i)) != 0 || (src != null && src.IsTaken);
                string itemId = src != null ? src.ItemId : string.Empty;
                int qty = src != null ? src.Quantity : 1;
                bool preferSecure = src != null && src.PreferSecure;
                WeaponAttachmentFlags attachments = src != null ? src.Attachments : WeaponAttachmentFlags.None;
                _slots[i] = new LootContainerSlotItem(i, itemId, qty, preferSecure, attachments, taken);
                if (taken)
                {
                    initialMask |= (byte)(1 << i);
                }
            }

            _takenMask = initialMask;
            IsSearched = isSearched;
        }

        public void MarkSearched()
        {
            IsSearched = true;
        }

        public bool TryTakeSlot(int slotIndex, out LootContainerSlotItem item)
        {
            item = null;
            if (!IsSearched || slotIndex < 0 || slotIndex >= _slots.Length)
            {
                return false;
            }

            byte bit = (byte)(1 << slotIndex);
            if ((_takenMask & bit) != 0)
            {
                return false;
            }

            _takenMask |= bit;
            LootContainerSlotItem takenCopy = _slots[slotIndex].WithTaken(true);
            _slots[slotIndex] = takenCopy;
            item = takenCopy;
            return true;
        }

        public bool TryRollbackSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _slots.Length)
            {
                return false;
            }

            byte bit = (byte)(1 << slotIndex);
            if ((_takenMask & bit) == 0)
            {
                return false;
            }

            _takenMask &= (byte)~bit;
            _slots[slotIndex] = _slots[slotIndex].WithTaken(false);
            return true;
        }

        public int TakeAllRemaining(List<LootContainerSlotItem> outItems)
        {
            if (!IsSearched || outItems == null)
            {
                return 0;
            }

            int takenCount = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                byte bit = (byte)(1 << i);
                if ((_takenMask & bit) != 0)
                {
                    continue;
                }

                _takenMask |= bit;
                LootContainerSlotItem takenCopy = _slots[i].WithTaken(true);
                _slots[i] = takenCopy;
                outItems.Add(takenCopy);
                takenCount++;
            }

            return takenCount;
        }

        public void ApplyReplicatedState(bool isSearched, byte takenMask)
        {
            IsSearched = isSearched;
            byte validMask = (byte)((1 << _slots.Length) - 1);
            byte clampedMask = (byte)(takenMask & validMask);
            _takenMask = clampedMask;
            for (int i = 0; i < _slots.Length; i++)
            {
                bool taken = (clampedMask & (byte)(1 << i)) != 0;
                _slots[i] = _slots[i].WithTaken(taken);
            }
        }
    }

    /// <summary>
    /// Tracks an in-progress timed container search. Damage deliberately does NOT cancel searching;
    /// only movement drift > 0.45 m, distance > 2.8 m, sprinting, weapon firing/switching,
    /// downed/death, LOS loss, or explicit player cancellation abort the search.
    /// </summary>
    public sealed class LootSearchSessionState
    {
        public const float MaxDriftMeters = 0.45f;
        public const float MaxInteractDistanceMeters = 2.8f;
        public const float SearchNoiseRadiusMeters = 5.0f;

        public bool IsActive { get; private set; }
        public int ActiveSlotId { get; private set; }
        public string ActiveContainerLabel { get; private set; } = string.Empty;
        public float DurationSeconds { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public float Progress01
        {
            get
            {
                if (DurationSeconds <= 0f)
                {
                    return IsActive ? 0f : 1f;
                }

                return Math.Clamp(ElapsedSeconds / DurationSeconds, 0f, 1f);
            }
        }

        public SimVector3 StartPlayerPosition { get; private set; }
        public LootSearchCancelReason LastCancelReason { get; private set; }

        public bool Start(int slotId, string containerLabel, float durationSeconds, SimVector3 startPlayerPos)
        {
            if (slotId <= 0)
            {
                Cancel(LootSearchCancelReason.InvalidState);
                return false;
            }

            IsActive = true;
            ActiveSlotId = slotId;
            ActiveContainerLabel = containerLabel ?? string.Empty;
            DurationSeconds = Math.Max(0f, durationSeconds);
            ElapsedSeconds = 0f;
            StartPlayerPosition = startPlayerPos;
            LastCancelReason = LootSearchCancelReason.None;
            return true;
        }

        public void Cancel(LootSearchCancelReason reason = LootSearchCancelReason.PlayerCancelled)
        {
            IsActive = false;
            ActiveSlotId = 0;
            ActiveContainerLabel = string.Empty;
            ElapsedSeconds = 0f;
            DurationSeconds = 0f;
            LastCancelReason = reason;
        }

        public void Reset()
        {
            IsActive = false;
            ActiveSlotId = 0;
            ActiveContainerLabel = string.Empty;
            ElapsedSeconds = 0f;
            DurationSeconds = 0f;
            StartPlayerPosition = SimVector3.Zero;
            LastCancelReason = LootSearchCancelReason.None;
        }

        public LootSearchTickOutcome Tick(
            float deltaTime,
            SimVector3 currentPlayerPos,
            SimVector3 containerPos,
            bool isSprinting,
            bool weaponFiredOrSwitched,
            bool isDownedOrDead,
            bool hasLineOfSight,
            bool cancelRequested)
        {
            if (!IsActive)
            {
                return LootSearchTickOutcome.None;
            }

            if (isDownedOrDead)
            {
                Cancel(LootSearchCancelReason.DownedOrDead);
                return LootSearchTickOutcome.Cancelled;
            }

            if (cancelRequested)
            {
                Cancel(LootSearchCancelReason.PlayerCancelled);
                return LootSearchTickOutcome.Cancelled;
            }

            if (weaponFiredOrSwitched)
            {
                Cancel(LootSearchCancelReason.WeaponAction);
                return LootSearchTickOutcome.Cancelled;
            }

            if (isSprinting)
            {
                Cancel(LootSearchCancelReason.Sprinting);
                return LootSearchTickOutcome.Cancelled;
            }

            if (!hasLineOfSight)
            {
                Cancel(LootSearchCancelReason.LineOfSightLost);
                return LootSearchTickOutcome.Cancelled;
            }

            if (SimVector3.Distance(currentPlayerPos, StartPlayerPosition) > MaxDriftMeters)
            {
                Cancel(LootSearchCancelReason.MovementDrift);
                return LootSearchTickOutcome.Cancelled;
            }

            if (SimVector3.Distance(currentPlayerPos, containerPos) > MaxInteractDistanceMeters)
            {
                Cancel(LootSearchCancelReason.OutOfRange);
                return LootSearchTickOutcome.Cancelled;
            }

            float dt = deltaTime > 0f ? deltaTime : 0f;
            ElapsedSeconds += dt;

            if (ElapsedSeconds >= DurationSeconds)
            {
                ElapsedSeconds = DurationSeconds;
                IsActive = false;
                LastCancelReason = LootSearchCancelReason.None;
                return LootSearchTickOutcome.Completed;
            }

            return LootSearchTickOutcome.InProgress;
        }
    }
}
