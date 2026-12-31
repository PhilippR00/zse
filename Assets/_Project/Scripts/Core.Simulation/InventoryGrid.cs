using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum InventoryStorageMode
    {
        Grid2D = 0,
        UnlimitedList = 1,
        FixedEntryList = 2
    }

    /// <summary>
    /// Serializable snapshot of a single placed stack inside a 2D Tetris inventory grid or list inventory.
    /// </summary>
    public readonly struct GridPlacementSaveData : IEquatable<GridPlacementSaveData>
    {
        public string ItemId { get; }
        public int Quantity { get; }
        public int X { get; }
        public int Y { get; }
        public bool IsRotated { get; }
        public WeaponAttachmentFlags Attachments { get; }

        public GridPlacementSaveData(
            string itemId,
            int quantity,
            int x,
            int y,
            bool isRotated,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            ItemId = string.IsNullOrWhiteSpace(itemId) ? string.Empty : itemId.Trim();
            Quantity = Math.Max(0, quantity);
            X = Math.Max(0, x);
            Y = Math.Max(0, y);
            IsRotated = isRotated;
            Attachments = attachments;
        }

        public bool Equals(GridPlacementSaveData other) =>
            string.Equals(ItemId, other.ItemId, StringComparison.Ordinal) &&
            Quantity == other.Quantity &&
            X == other.X &&
            Y == other.Y &&
            IsRotated == other.IsRotated &&
            Attachments == other.Attachments;

        public override bool Equals(object obj) => obj is GridPlacementSaveData other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(ItemId, Quantity, X, Y, IsRotated, Attachments);
    }

    /// <summary>
    /// Live item stack placed on a 2D Tetris inventory grid with coordinates, dimensions, rotation,
    /// and optional weapon-bound attachments (Issue #18).
    /// </summary>
    public sealed class GridItemPlacement
    {
        public string InstanceId { get; }
        public string ItemId { get; }
        public int Quantity { get; internal set; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int BaseWidth { get; }
        public int BaseHeight { get; }
        public bool IsRotated { get; internal set; }
        public WeaponAttachmentFlags Attachments { get; internal set; }

        public int Width => IsRotated ? BaseHeight : BaseWidth;
        public int Height => IsRotated ? BaseWidth : BaseHeight;
        public int CellArea => Width * Height;

        public GridItemPlacement(
            string instanceId,
            string itemId,
            int quantity,
            int x,
            int y,
            int baseWidth,
            int baseHeight,
            bool isRotated,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(instanceId))
            {
                throw new ArgumentException("InstanceId must not be empty.", nameof(instanceId));
            }

            if (string.IsNullOrWhiteSpace(itemId))
            {
                throw new ArgumentException("ItemId must not be empty.", nameof(itemId));
            }

            if (quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be > 0.");
            }

            InstanceId = instanceId.Trim();
            ItemId = itemId.Trim();
            Quantity = quantity;
            X = Math.Max(0, x);
            Y = Math.Max(0, y);
            BaseWidth = Math.Max(1, baseWidth);
            BaseHeight = Math.Max(1, baseHeight);
            IsRotated = isRotated;
            Attachments = attachments;
        }

        public bool OccupiesCell(int cx, int cy)
        {
            return cx >= X && cx < X + Width && cy >= Y && cy < Y + Height;
        }

        public GridPlacementSaveData ToSaveData()
        {
            return new GridPlacementSaveData(ItemId, Quantity, X, Y, IsRotated, Attachments);
        }
    }

    /// <summary>
    /// Deterministic 2D Tetris inventory grid or weight-based list inventory (unlimited backpack list or
    /// fixed-entry secure container list). Pure C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class InventoryGrid
    {
        private readonly List<GridItemPlacement> _placements = new List<GridItemPlacement>();
        private int _nextInstanceNumber = 1;

        public InventoryStorageMode StorageMode { get; }
        public bool IsListMode => StorageMode != InventoryStorageMode.Grid2D;
        public bool IsUnlimitedList => StorageMode == InventoryStorageMode.UnlimitedList;
        public int MaxEntries { get; }
        public int EntryCount => _placements.Count;
        public int FreeEntries => StorageMode == InventoryStorageMode.FixedEntryList
            ? Math.Max(0, MaxEntries - _placements.Count)
            : int.MaxValue;

        public int Width { get; }
        public int Height { get; }
        public int TotalCells => IsListMode ? MaxEntries : Width * Height;
        public IReadOnlyList<GridItemPlacement> Placements => _placements;
        public bool IsEmpty => _placements.Count == 0;

        public int UsedCells
        {
            get
            {
                if (IsListMode)
                {
                    return _placements.Count;
                }

                int sum = 0;
                for (int i = 0; i < _placements.Count; i++)
                {
                    sum += _placements[i].CellArea;
                }

                return sum;
            }
        }

        public int FreeCells => IsListMode ? FreeEntries : Math.Max(0, TotalCells - UsedCells);

        public int DistinctItemCount
        {
            get
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < _placements.Count; i++)
                {
                    seen.Add(_placements[i].ItemId);
                }

                return seen.Count;
            }
        }

        public InventoryGrid(int width, int height)
        {
            if (width < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Grid width must be >= 1.");
            }

            if (height < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Grid height must be >= 1.");
            }

            StorageMode = InventoryStorageMode.Grid2D;
            Width = width;
            Height = height;
            MaxEntries = 0;
        }

        private InventoryGrid(InventoryStorageMode storageMode, int width, int height, int maxEntries)
        {
            StorageMode = storageMode;
            Width = Math.Max(1, width);
            Height = Math.Max(1, height);
            MaxEntries = maxEntries;
        }

        public static InventoryGrid CreateUnlimitedList()
        {
            return new InventoryGrid(InventoryStorageMode.UnlimitedList, 1, 1, int.MaxValue);
        }

        public static InventoryGrid CreateFixedEntryList(int maxEntries = 3)
        {
            int safeMax = Math.Max(1, maxEntries);
            return new InventoryGrid(InventoryStorageMode.FixedEntryList, 1, safeMax, safeMax);
        }

        public GridItemPlacement FindByInstanceId(string instanceId)
        {
            if (string.IsNullOrWhiteSpace(instanceId))
            {
                return null;
            }

            string trimmed = instanceId.Trim();
            for (int i = 0; i < _placements.Count; i++)
            {
                if (string.Equals(_placements[i].InstanceId, trimmed, StringComparison.Ordinal))
                {
                    return _placements[i];
                }
            }

            return null;
        }

        public GridItemPlacement GetItemAtCell(int x, int y)
        {
            if (IsListMode)
            {
                return x == 0 && y >= 0 && y < _placements.Count ? _placements[y] : null;
            }

            if (x < 0 || y < 0 || x >= Width || y >= Height)
            {
                return null;
            }

            for (int i = 0; i < _placements.Count; i++)
            {
                if (_placements[i].OccupiesCell(x, y))
                {
                    return _placements[i];
                }
            }

            return null;
        }

        public int GetCount(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return 0;
            }

            string normalized = itemId.Trim();
            long total = 0;
            for (int i = 0; i < _placements.Count; i++)
            {
                if (string.Equals(_placements[i].ItemId, normalized, StringComparison.Ordinal))
                {
                    total += _placements[i].Quantity;
                }
            }

            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public int GetTotalUnits()
        {
            long total = 0;
            for (int i = 0; i < _placements.Count; i++)
            {
                total += _placements[i].Quantity;
            }

            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public float ComputeTotalWeightKg(ItemsAndLoadoutsConfig config, WeaponCatalogConfig weaponCatalog = null)
        {
            ItemsAndLoadoutsConfig effective = config ?? ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCatalog = null;
            float total = 0f;
            for (int i = 0; i < _placements.Count; i++)
            {
                GridItemPlacement p = _placements[i];
                float unitWeight = effective.GetUnitWeightKg(p.ItemId);
                total += unitWeight * p.Quantity;
                if (p.Attachments != WeaponAttachmentFlags.None)
                {
                    wCatalog ??= weaponCatalog ?? WeaponCatalogConfig.Default();
                    total += wCatalog.GetAttachmentWeightKg(p.Attachments, effective);
                }
            }

            return Math.Max(0f, total);
        }

        public bool CanPlaceRect(int x, int y, int w, int h, string ignoreInstanceId = null)
        {
            if (IsListMode)
            {
                if (IsUnlimitedList)
                {
                    return true;
                }

                return !string.IsNullOrEmpty(ignoreInstanceId) || _placements.Count < MaxEntries;
            }

            if (x < 0 || y < 0 || w < 1 || h < 1 || x + w > Width || y + h > Height)
            {
                return false;
            }

            for (int i = 0; i < _placements.Count; i++)
            {
                GridItemPlacement existing = _placements[i];
                if (!string.IsNullOrEmpty(ignoreInstanceId) &&
                    string.Equals(existing.InstanceId, ignoreInstanceId, StringComparison.Ordinal))
                {
                    continue;
                }

                bool overlaps = x < existing.X + existing.Width &&
                                x + w > existing.X &&
                                y < existing.Y + existing.Height &&
                                y + h > existing.Y;
                if (overlaps)
                {
                    return false;
                }
            }

            return true;
        }

        public bool CanPlaceAt(string itemId, int x, int y, bool rotated, ItemsAndLoadoutsConfig config, string ignoreInstanceId = null)
        {
            if (IsListMode)
            {
                return IsUnlimitedList || !string.IsNullOrEmpty(ignoreInstanceId) || _placements.Count < MaxEntries;
            }

            GetItemDimensions(itemId, config, out int baseW, out int baseH, out _);
            int w = rotated ? baseH : baseW;
            int h = rotated ? baseW : baseH;
            return CanPlaceRect(x, y, w, h, ignoreInstanceId);
        }

        public bool TryFindFreePlacement(
            string itemId,
            ItemsAndLoadoutsConfig config,
            out int foundX,
            out int foundY,
            out bool foundRotated,
            string ignoreInstanceId = null)
        {
            if (IsListMode)
            {
                foundRotated = false;
                if (IsUnlimitedList || !string.IsNullOrEmpty(ignoreInstanceId) || _placements.Count < MaxEntries)
                {
                    foundX = 0;
                    foundY = _placements.Count;
                    return true;
                }

                foundX = 0;
                foundY = 0;
                return false;
            }

            GetItemDimensions(itemId, config, out int baseW, out int baseH, out _);
            return TryFindFreePlacementForRect(baseW, baseH, out foundX, out foundY, out foundRotated, ignoreInstanceId);
        }

        public bool CanAutoAdd(
            string itemId,
            int quantity,
            ItemsAndLoadoutsConfig config,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (IsUnlimitedList)
            {
                return true;
            }

            string normalized = itemId.Trim();
            GetItemDimensions(normalized, config, out int baseW, out int baseH, out int maxStack);

            int remaining = quantity;
            if (attachments == WeaponAttachmentFlags.None && maxStack > 1)
            {
                for (int i = 0; i < _placements.Count && remaining > 0; i++)
                {
                    GridItemPlacement p = _placements[i];
                    if (string.Equals(p.ItemId, normalized, StringComparison.Ordinal) &&
                        p.Attachments == WeaponAttachmentFlags.None &&
                        p.Quantity < maxStack)
                    {
                        int room = maxStack - p.Quantity;
                        remaining -= Math.Min(room, remaining);
                    }
                }
            }

            if (remaining <= 0)
            {
                return true;
            }

            long stacksNeededLong = ((long)remaining + maxStack - 1L) / maxStack;
            int stacksNeeded = stacksNeededLong > int.MaxValue ? int.MaxValue : (int)stacksNeededLong;
            if (StorageMode == InventoryStorageMode.FixedEntryList)
            {
                return (long)_placements.Count + stacksNeeded <= MaxEntries;
            }

            bool[,] occupied = BuildOccupancyMatrix();

            for (int s = 0; s < stacksNeeded; s++)
            {
                if (!TryFindAndMarkInMatrix(occupied, baseW, baseH, out _, out _, out _))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Atomically checks whether all items in the batch can be auto-added together without mutating the grid.
        /// </summary>
        public bool CanAutoAddBatch(IReadOnlyList<ItemStack> items, ItemsAndLoadoutsConfig config)
        {
            if (items == null || items.Count == 0)
            {
                return true;
            }

            if (IsUnlimitedList)
            {
                return true;
            }

            var simulatedRemainingCapacity = new Dictionary<string, long>(StringComparer.Ordinal);
            for (int i = 0; i < _placements.Count; i++)
            {
                GridItemPlacement p = _placements[i];
                if (p.Attachments != WeaponAttachmentFlags.None)
                {
                    continue;
                }

                GetItemDimensions(p.ItemId, config, out _, out _, out int maxStack);
                long room = Math.Max(0L, (long)maxStack - p.Quantity);
                if (room > 0)
                {
                    simulatedRemainingCapacity[p.ItemId] =
                        (simulatedRemainingCapacity.TryGetValue(p.ItemId, out long cur) ? cur : 0L) + room;
                }
            }

            if (StorageMode == InventoryStorageMode.FixedEntryList)
            {
                long simulatedEntries = _placements.Count;
                for (int i = 0; i < items.Count; i++)
                {
                    ItemStack stack = items[i];
                    if (string.IsNullOrWhiteSpace(stack.ItemId) || stack.Quantity <= 0)
                    {
                        continue;
                    }

                    string normalized = stack.ItemId.Trim();
                    GetItemDimensions(normalized, config, out _, out _, out int maxStack);

                    long remaining = stack.Quantity;
                    if (maxStack > 1 && simulatedRemainingCapacity.TryGetValue(normalized, out long availRoom) && availRoom > 0)
                    {
                        long usedRoom = Math.Min(availRoom, remaining);
                        remaining -= usedRoom;
                        simulatedRemainingCapacity[normalized] = availRoom - usedRoom;
                    }

                    if (remaining > 0)
                    {
                        long newEntries = (remaining + maxStack - 1L) / maxStack;
                        simulatedEntries += newEntries;
                        if (simulatedEntries > MaxEntries)
                        {
                            return false;
                        }

                        long lastChunk = remaining - ((newEntries - 1L) * maxStack);
                        long newRoom = maxStack - lastChunk;
                        if (newRoom > 0)
                        {
                            simulatedRemainingCapacity[normalized] =
                                (simulatedRemainingCapacity.TryGetValue(normalized, out long cur) ? cur : 0L) + newRoom;
                        }
                    }
                }

                return simulatedEntries <= MaxEntries;
            }

            bool[,] occupied = BuildOccupancyMatrix();

            for (int i = 0; i < items.Count; i++)
            {
                ItemStack stack = items[i];
                if (string.IsNullOrWhiteSpace(stack.ItemId) || stack.Quantity <= 0)
                {
                    continue;
                }

                string normalized = stack.ItemId.Trim();
                GetItemDimensions(normalized, config, out int baseW, out int baseH, out int maxStack);

                long remaining = stack.Quantity;
                if (simulatedRemainingCapacity.TryGetValue(normalized, out long availRoom) && availRoom > 0)
                {
                    long usedRoom = Math.Min(availRoom, remaining);
                    remaining -= usedRoom;
                    simulatedRemainingCapacity[normalized] = availRoom - usedRoom;
                }

                while (remaining > 0)
                {
                    if (!TryFindAndMarkInMatrix(occupied, baseW, baseH, out _, out _, out _))
                    {
                        return false;
                    }

                    long chunk = Math.Min(maxStack, remaining);
                    remaining -= chunk;
                    if (chunk < maxStack)
                    {
                        long newRoom = maxStack - chunk;
                        simulatedRemainingCapacity[normalized] =
                            (simulatedRemainingCapacity.TryGetValue(normalized, out long cur) ? cur : 0L) + newRoom;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Returns false with zero mutations if the full quantity cannot fit.
        /// </summary>
        public bool TryAutoAdd(
            string itemId,
            int quantity,
            ItemsAndLoadoutsConfig config,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (!CanAutoAdd(itemId, quantity, config, attachments))
            {
                return false;
            }

            string normalized = itemId.Trim();
            GetItemDimensions(normalized, config, out int baseW, out int baseH, out int maxStack);

            int remaining = quantity;
            if (attachments == WeaponAttachmentFlags.None && maxStack > 1)
            {
                for (int i = 0; i < _placements.Count && remaining > 0; i++)
                {
                    GridItemPlacement p = _placements[i];
                    if (string.Equals(p.ItemId, normalized, StringComparison.Ordinal) &&
                        p.Attachments == WeaponAttachmentFlags.None &&
                        p.Quantity < maxStack)
                    {
                        int add = Math.Min(maxStack - p.Quantity, remaining);
                        p.Quantity += add;
                        remaining -= add;
                    }
                }
            }

            while (remaining > 0)
            {
                int chunk = Math.Min(maxStack, remaining);
                if (IsListMode)
                {
                    _placements.Add(new GridItemPlacement(
                        AllocateInstanceId(),
                        normalized,
                        chunk,
                        0,
                        _placements.Count,
                        baseW,
                        baseH,
                        false,
                        attachments));
                }
                else
                {
                    if (!TryFindFreePlacementForRect(baseW, baseH, out int fx, out int fy, out bool fRot, ignoreInstanceId: null))
                    {
                        return false;
                    }

                    _placements.Add(new GridItemPlacement(
                        AllocateInstanceId(),
                        normalized,
                        chunk,
                        fx,
                        fy,
                        baseW,
                        baseH,
                        fRot,
                        attachments));
                }

                remaining -= chunk;
            }

            if (IsListMode)
            {
                ReindexListPlacements();
            }

            return true;
        }

        public bool TryPlaceNew(
            string itemId,
            int quantity,
            int x,
            int y,
            bool rotated,
            ItemsAndLoadoutsConfig config,
            out GridItemPlacement placed,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            placed = null;
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            string normalized = itemId.Trim();
            GetItemDimensions(normalized, config, out int baseW, out int baseH, out int maxStack);
            int clampedQty = Math.Min(quantity, maxStack);

            if (IsListMode)
            {
                if (StorageMode == InventoryStorageMode.FixedEntryList && _placements.Count >= MaxEntries)
                {
                    return false;
                }

                placed = new GridItemPlacement(AllocateInstanceId(), normalized, clampedQty, 0, _placements.Count, baseW, baseH, false, attachments);
                _placements.Add(placed);
                return true;
            }

            int w = rotated ? baseH : baseW;
            int h = rotated ? baseW : baseH;
            if (!CanPlaceRect(x, y, w, h))
            {
                return false;
            }

            placed = new GridItemPlacement(AllocateInstanceId(), normalized, clampedQty, x, y, baseW, baseH, rotated, attachments);
            _placements.Add(placed);
            return true;
        }

        /// <summary>
        /// Moves an item to (targetX, targetY) with optional rotation, or merges into a matching stack at (targetX, targetY).
        /// Returns false in list mode.
        /// </summary>
        public bool TryMove(string instanceId, int targetX, int targetY, bool targetRotated, ItemsAndLoadoutsConfig config)
        {
            if (IsListMode)
            {
                return false;
            }

            GridItemPlacement item = FindByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            if (targetX < 0 || targetY < 0 || targetX >= Width || targetY >= Height)
            {
                return false;
            }

            // Stack merge check when clicking/dropping onto another stack of the same ItemId
            GridItemPlacement occupant = GetItemAtCell(targetX, targetY);
            if (occupant != null &&
                !string.Equals(occupant.InstanceId, item.InstanceId, StringComparison.Ordinal) &&
                string.Equals(occupant.ItemId, item.ItemId, StringComparison.Ordinal) &&
                occupant.Attachments == WeaponAttachmentFlags.None &&
                item.Attachments == WeaponAttachmentFlags.None)
            {
                GetItemDimensions(item.ItemId, config, out _, out _, out int maxStack);
                int space = Math.Max(0, maxStack - occupant.Quantity);
                if (space > 0)
                {
                    int moved = Math.Min(space, item.Quantity);
                    occupant.Quantity += moved;
                    item.Quantity -= moved;
                    if (item.Quantity <= 0)
                    {
                        _placements.Remove(item);
                    }

                    return true;
                }

                return false;
            }

            int newW = targetRotated ? item.BaseHeight : item.BaseWidth;
            int newH = targetRotated ? item.BaseWidth : item.BaseHeight;
            if (!CanPlaceRect(targetX, targetY, newW, newH, ignoreInstanceId: item.InstanceId))
            {
                return false;
            }

            item.X = targetX;
            item.Y = targetY;
            item.IsRotated = targetRotated;
            return true;
        }

        /// <summary>
        /// Rotates an item 90 degrees in-place. For non-square items near the right/bottom edge,
        /// clamps coordinates by at most the dimension delta so rotating near borders stays ergonomic.
        /// Square items (1x1, 2x2) toggle IsRotated cleanly if desired, returning false only if not found.
        /// Returns false in list mode.
        /// </summary>
        public bool TryRotateInPlace(string instanceId, ItemsAndLoadoutsConfig config)
        {
            if (IsListMode)
            {
                return false;
            }

            GridItemPlacement item = FindByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            bool nextRot = !item.IsRotated;
            int newW = nextRot ? item.BaseHeight : item.BaseWidth;
            int newH = nextRot ? item.BaseWidth : item.BaseHeight;

            // Try exact position first
            if (CanPlaceRect(item.X, item.Y, newW, newH, ignoreInstanceId: item.InstanceId))
            {
                item.IsRotated = nextRot;
                return true;
            }

            // Try clamped border nudge if it only exceeded right/bottom bounds
            int clampedX = Math.Clamp(item.X, 0, Math.Max(0, Width - newW));
            int clampedY = Math.Clamp(item.Y, 0, Math.Max(0, Height - newH));
            if ((clampedX != item.X || clampedY != item.Y) &&
                CanPlaceRect(clampedX, clampedY, newW, newH, ignoreInstanceId: item.InstanceId))
            {
                item.X = clampedX;
                item.Y = clampedY;
                item.IsRotated = nextRot;
                return true;
            }

            return false;
        }

        /// <summary>
        /// BUG-065: Atomically splits a stack (Quantity >= 2) into two placements in this grid.
        /// Default split quantity is half (source.Quantity / 2, e.g. 10 -> 5+5, 7 -> 4+3, 2 -> 1+1).
        /// Guarantees zero item loss when no free slot is available.
        /// </summary>
        public bool TrySplitStack(
            string instanceId,
            ItemsAndLoadoutsConfig config,
            out GridItemPlacement splitStack,
            int? explicitSplitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            splitStack = null;
            GridItemPlacement source = FindByInstanceId(instanceId);
            if (source == null || source.Quantity < 2)
            {
                return false;
            }

            int moveQty = explicitSplitQuantity.HasValue
                ? Math.Clamp(explicitSplitQuantity.Value, 1, source.Quantity - 1)
                : Math.Max(1, source.Quantity / 2);

            if (IsListMode)
            {
                if (StorageMode == InventoryStorageMode.FixedEntryList && _placements.Count >= MaxEntries)
                {
                    return false;
                }

                source.Quantity -= moveQty;
                splitStack = new GridItemPlacement(
                    AllocateInstanceId(),
                    source.ItemId,
                    moveQty,
                    0,
                    _placements.Count,
                    source.BaseWidth,
                    source.BaseHeight,
                    false);
                _placements.Add(splitStack);
                return true;
            }

            int destX;
            int destY;
            bool destRot;

            if (targetX.HasValue && targetY.HasValue)
            {
                destRot = targetRotated ?? source.IsRotated;
                int w = destRot ? source.BaseHeight : source.BaseWidth;
                int h = destRot ? source.BaseWidth : source.BaseHeight;
                if (!CanPlaceRect(targetX.Value, targetY.Value, w, h, ignoreInstanceId: null))
                {
                    return false;
                }

                destX = targetX.Value;
                destY = targetY.Value;
            }
            else
            {
                if (!TryFindFreePlacementForRect(source.BaseWidth, source.BaseHeight, out destX, out destY, out destRot, ignoreInstanceId: null))
                {
                    return false;
                }
            }

            source.Quantity -= moveQty;
            splitStack = new GridItemPlacement(
                AllocateInstanceId(),
                source.ItemId,
                moveQty,
                destX,
                destY,
                source.BaseWidth,
                source.BaseHeight,
                destRot);
            _placements.Add(splitStack);
            return true;
        }

        public bool TryRemoveInstance(string instanceId, int quantity, out GridItemPlacement removedSnapshot)
        {
            removedSnapshot = null;
            if (quantity <= 0)
            {
                return false;
            }

            GridItemPlacement item = FindByInstanceId(instanceId);
            if (item == null || item.Quantity < quantity)
            {
                return false;
            }

            removedSnapshot = new GridItemPlacement(
                item.InstanceId,
                item.ItemId,
                quantity,
                item.X,
                item.Y,
                item.BaseWidth,
                item.BaseHeight,
                item.IsRotated,
                item.Attachments);

            item.Quantity -= quantity;
            if (item.Quantity <= 0)
            {
                _placements.Remove(item);
                if (IsListMode)
                {
                    ReindexListPlacements();
                }
            }

            return true;
        }

        public bool TryRemoveByItemId(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (GetCount(itemId) < quantity)
            {
                return false;
            }

            return RemoveUpToByItemId(itemId, quantity) == quantity;
        }

        /// <summary>
        /// Issue #110: Removes up to quantity of itemId, prioritizing placements whose bound Attachments
        /// exactly match <paramref name="preferredAttachments"/> before falling back to unmodded then modded stacks.
        /// Guarantees zero mutation if total available count is less than quantity.
        /// </summary>
        public bool TryRemoveByItemIdWithAttachments(
            string itemId,
            int quantity,
            WeaponAttachmentFlags preferredAttachments,
            out WeaponAttachmentFlags removedCombinedAttachments)
        {
            removedCombinedAttachments = WeaponAttachmentFlags.None;
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            string normalized = itemId.Trim();
            if (GetCount(normalized) < quantity)
            {
                return false;
            }

            if (preferredAttachments == WeaponAttachmentFlags.None)
            {
                return RemoveUpToByItemId(normalized, quantity, out removedCombinedAttachments) == quantity;
            }

            int remaining = quantity;
            for (int i = _placements.Count - 1; i >= 0 && remaining > 0; i--)
            {
                GridItemPlacement p = _placements[i];
                if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal) ||
                    p.Attachments != preferredAttachments)
                {
                    continue;
                }

                int take = Math.Min(p.Quantity, remaining);
                p.Quantity -= take;
                remaining -= take;
                removedCombinedAttachments |= p.Attachments;
                if (p.Quantity <= 0)
                {
                    _placements.RemoveAt(i);
                }
            }

            if (remaining > 0)
            {
                remaining -= RemoveUpToByItemId(normalized, remaining, out WeaponAttachmentFlags fallbackAttachments);
                removedCombinedAttachments |= fallbackAttachments;
            }

            if (IsListMode)
            {
                ReindexListPlacements();
            }

            return remaining == 0;
        }

        public int RemoveUpToByItemId(string itemId, int maxQuantity)
        {
            return RemoveUpToByItemId(itemId, maxQuantity, out _);
        }

        public int RemoveUpToByItemId(string itemId, int maxQuantity, out WeaponAttachmentFlags removedCombinedAttachments)
        {
            return RemoveUpToByItemId(itemId, maxQuantity, out removedCombinedAttachments, removedPerUnitAttachments: null);
        }

        public int RemoveUpToByItemId(
            string itemId,
            int maxQuantity,
            out WeaponAttachmentFlags removedCombinedAttachments,
            List<WeaponAttachmentFlags> removedPerUnitAttachments)
        {
            removedCombinedAttachments = WeaponAttachmentFlags.None;
            if (string.IsNullOrWhiteSpace(itemId) || maxQuantity <= 0)
            {
                return 0;
            }

            string normalized = itemId.Trim();
            int remaining = maxQuantity;

            // Pass 1: Remove unmodded stacks first so selling/consuming a stock copy preserves modded weapons (Issue #18).
            for (int i = _placements.Count - 1; i >= 0 && remaining > 0; i--)
            {
                GridItemPlacement p = _placements[i];
                if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal) ||
                    p.Attachments != WeaponAttachmentFlags.None)
                {
                    continue;
                }

                int take = Math.Min(p.Quantity, remaining);
                p.Quantity -= take;
                remaining -= take;
                if (p.Quantity <= 0)
                {
                    _placements.RemoveAt(i);
                }
            }

            // Pass 2: Remove modded placements if more units are required.
            for (int i = _placements.Count - 1; i >= 0 && remaining > 0; i--)
            {
                GridItemPlacement p = _placements[i];
                if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal))
                {
                    continue;
                }

                int take = Math.Min(p.Quantity, remaining);
                p.Quantity -= take;
                remaining -= take;
                removedCombinedAttachments |= p.Attachments;
                if (removedPerUnitAttachments != null && p.Attachments != WeaponAttachmentFlags.None)
                {
                    for (int u = 0; u < take; u++)
                    {
                        removedPerUnitAttachments.Add(p.Attachments);
                    }
                }
                if (p.Quantity <= 0)
                {
                    _placements.RemoveAt(i);
                }
            }

            if (IsListMode && remaining != maxQuantity)
            {
                ReindexListPlacements();
            }

            return maxQuantity - remaining;
        }

        /// <summary>
        /// Issue #18: Finds a placed weapon instance in this grid, preferring an explicit instanceId,
        /// then a modded copy, then the first matching copy.
        /// </summary>
        public GridItemPlacement FindWeaponPlacement(string weaponId, string preferredInstanceId = null)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return null;
            }

            string normalized = weaponId.Trim();
            if (!string.IsNullOrWhiteSpace(preferredInstanceId))
            {
                GridItemPlacement exact = FindByInstanceId(preferredInstanceId);
                if (exact != null && string.Equals(exact.ItemId, normalized, StringComparison.Ordinal))
                {
                    return exact;
                }
            }

            GridItemPlacement firstMatch = null;
            for (int i = 0; i < _placements.Count; i++)
            {
                GridItemPlacement p = _placements[i];
                if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal))
                {
                    continue;
                }

                if (firstMatch == null)
                {
                    firstMatch = p;
                }

                if (p.Attachments != WeaponAttachmentFlags.None)
                {
                    return p;
                }
            }

            return firstMatch;
        }

        public bool TryRemovePreferredWeaponInstance(
            string weaponId,
            string preferredInstanceId,
            out GridItemPlacement removedPlacement)
        {
            removedPlacement = null;
            GridItemPlacement target = FindWeaponPlacement(weaponId, preferredInstanceId);
            if (target == null)
            {
                return false;
            }

            return TryRemoveInstance(target.InstanceId, 1, out removedPlacement);
        }

        /// <summary>
        /// Transfers an item stack atomically from source grid to destination grid (auto-place or explicit target cell).
        /// </summary>
        public static bool TryTransfer(
            InventoryGrid source,
            string instanceId,
            InventoryGrid destination,
            ItemsAndLoadoutsConfig config,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (source == null || destination == null || ReferenceEquals(source, destination))
            {
                return false;
            }

            GridItemPlacement item = source.FindByInstanceId(instanceId);
            if (item == null)
            {
                return false;
            }

            if (destination.IsListMode)
            {
                if (!destination.TryAutoAdd(item.ItemId, item.Quantity, config, item.Attachments))
                {
                    return false;
                }

                source._placements.Remove(item);
                if (source.IsListMode)
                {
                    source.ReindexListPlacements();
                }

                return true;
            }

            if (targetX.HasValue && targetY.HasValue)
            {
                bool rot = targetRotated ?? item.IsRotated;
                // Check merge first
                GridItemPlacement occupant = destination.GetItemAtCell(targetX.Value, targetY.Value);
                if (occupant != null &&
                    string.Equals(occupant.ItemId, item.ItemId, StringComparison.Ordinal) &&
                    occupant.Attachments == WeaponAttachmentFlags.None &&
                    item.Attachments == WeaponAttachmentFlags.None)
                {
                    GetItemDimensions(item.ItemId, config, out _, out _, out int maxStack);
                    int space = Math.Max(0, maxStack - occupant.Quantity);
                    if (space <= 0)
                    {
                        return false;
                    }

                    int moved = Math.Min(space, item.Quantity);
                    occupant.Quantity += moved;
                    item.Quantity -= moved;
                    if (item.Quantity <= 0)
                    {
                        source._placements.Remove(item);
                        if (source.IsListMode)
                        {
                            source.ReindexListPlacements();
                        }
                    }

                    return true;
                }

                if (!destination.TryPlaceNew(item.ItemId, item.Quantity, targetX.Value, targetY.Value, rot, config, out GridItemPlacement placed, item.Attachments))
                {
                    return false;
                }

                int movedQty = placed != null ? placed.Quantity : item.Quantity;
                item.Quantity -= movedQty;
                if (item.Quantity <= 0)
                {
                    source._placements.Remove(item);
                    if (source.IsListMode)
                    {
                        source.ReindexListPlacements();
                    }
                }

                return true;
            }

            if (!destination.TryAutoAdd(item.ItemId, item.Quantity, config, item.Attachments))
            {
                return false;
            }

            source._placements.Remove(item);
            if (source.IsListMode)
            {
                source.ReindexListPlacements();
            }

            return true;
        }

        public void Clear()
        {
            _placements.Clear();
            _nextInstanceNumber = 1;
        }

        public List<ItemStack> ToSortedAggregatedStacks()
        {
            var container = new InventoryContainer();
            for (int i = 0; i < _placements.Count; i++)
            {
                container.TryAdd(_placements[i].ItemId, _placements[i].Quantity);
            }

            return container.ToSortedList();
        }

        public List<GridPlacementSaveData> ExportPlacements()
        {
            var list = new List<GridPlacementSaveData>(_placements.Count);
            if (IsListMode)
            {
                ReindexListPlacements();
                for (int i = 0; i < _placements.Count; i++)
                {
                    GridItemPlacement p = _placements[i];
                    list.Add(new GridPlacementSaveData(p.ItemId, p.Quantity, 0, i, false, p.Attachments));
                }

                return list;
            }

            for (int i = 0; i < _placements.Count; i++)
            {
                list.Add(_placements[i].ToSaveData());
            }

            list.Sort((a, b) =>
            {
                int cy = a.Y.CompareTo(b.Y);
                if (cy != 0) return cy;
                int cx = a.X.CompareTo(b.X);
                if (cx != 0) return cx;
                return string.Compare(a.ItemId, b.ItemId, StringComparison.Ordinal);
            });

            return list;
        }

        /// <summary>
        /// Restores grid placements deterministically. Falls back to auto-packing legacy stacks if saved placements are absent.
        /// In list mode, re-indexes entries deterministically to X = 0, Y = i, IsRotated = false.
        /// </summary>
        public void ImportPlacements(
            IReadOnlyList<GridPlacementSaveData> savedPlacements,
            IReadOnlyList<ItemStack> fallbackStacks,
            ItemsAndLoadoutsConfig config)
        {
            Clear();
            ItemsAndLoadoutsConfig effective = config ?? ItemsAndLoadoutsConfig.Default();

            if (savedPlacements != null && savedPlacements.Count > 0)
            {
                if (IsListMode)
                {
                    for (int i = 0; i < savedPlacements.Count; i++)
                    {
                        GridPlacementSaveData entry = savedPlacements[i];
                        if (string.IsNullOrWhiteSpace(entry.ItemId) || entry.Quantity <= 0)
                        {
                            continue;
                        }

                        string normalized = entry.ItemId.Trim();
                        GetItemDimensions(normalized, effective, out int baseW, out int baseH, out int maxStack);
                        int remaining = entry.Quantity;
                        while (remaining > 0)
                        {
                            if (StorageMode == InventoryStorageMode.FixedEntryList && _placements.Count >= MaxEntries)
                            {
                                break;
                            }

                            int chunk = Math.Min(maxStack, remaining);
                            _placements.Add(new GridItemPlacement(
                                AllocateInstanceId(),
                                normalized,
                                chunk,
                                0,
                                _placements.Count,
                                baseW,
                                baseH,
                                false,
                                entry.Attachments));
                            remaining -= chunk;
                        }
                    }

                    ReindexListPlacements();
                    return;
                }

                for (int i = 0; i < savedPlacements.Count; i++)
                {
                    GridPlacementSaveData entry = savedPlacements[i];
                    if (string.IsNullOrWhiteSpace(entry.ItemId) || entry.Quantity <= 0)
                    {
                        continue;
                    }

                    GetItemDimensions(entry.ItemId, effective, out _, out _, out int maxStack);
                    int firstChunk = Math.Min(maxStack, entry.Quantity);
                    int remainder = entry.Quantity - firstChunk;
                    if (!TryPlaceNew(entry.ItemId, firstChunk, entry.X, entry.Y, entry.IsRotated, effective, out _, entry.Attachments))
                    {
                        TryAutoAdd(entry.ItemId, entry.Quantity, effective, entry.Attachments);
                    }
                    else if (remainder > 0)
                    {
                        TryAutoAdd(entry.ItemId, remainder, effective, entry.Attachments);
                    }
                }

                return;
            }

            if (fallbackStacks != null)
            {
                for (int i = 0; i < fallbackStacks.Count; i++)
                {
                    ItemStack stack = fallbackStacks[i];
                    if (!string.IsNullOrWhiteSpace(stack.ItemId) && stack.Quantity > 0)
                    {
                        TryAutoAdd(stack.ItemId, stack.Quantity, effective);
                    }
                }
            }
        }

        private void ReindexListPlacements()
        {
            for (int i = 0; i < _placements.Count; i++)
            {
                _placements[i].X = 0;
                _placements[i].Y = i;
                _placements[i].IsRotated = false;
            }
        }

        private bool TryFindFreePlacementForRect(
            int baseW,
            int baseH,
            out int foundX,
            out int foundY,
            out bool foundRotated,
            string ignoreInstanceId)
        {
            // Try unrotated top-left scan first
            for (int y = 0; y <= Height - baseH; y++)
            {
                for (int x = 0; x <= Width - baseW; x++)
                {
                    if (CanPlaceRect(x, y, baseW, baseH, ignoreInstanceId))
                    {
                        foundX = x;
                        foundY = y;
                        foundRotated = false;
                        return true;
                    }
                }
            }

            // Try rotated if item is not square
            if (baseW != baseH)
            {
                int rotW = baseH;
                int rotH = baseW;
                for (int y = 0; y <= Height - rotH; y++)
                {
                    for (int x = 0; x <= Width - rotW; x++)
                    {
                        if (CanPlaceRect(x, y, rotW, rotH, ignoreInstanceId))
                        {
                            foundX = x;
                            foundY = y;
                            foundRotated = true;
                            return true;
                        }
                    }
                }
            }

            foundX = 0;
            foundY = 0;
            foundRotated = false;
            return false;
        }

        private bool[,] BuildOccupancyMatrix()
        {
            var occupied = new bool[Width, Height];
            for (int i = 0; i < _placements.Count; i++)
            {
                GridItemPlacement p = _placements[i];
                for (int dy = 0; dy < p.Height; dy++)
                {
                    for (int dx = 0; dx < p.Width; dx++)
                    {
                        int gx = p.X + dx;
                        int gy = p.Y + dy;
                        if (gx >= 0 && gx < Width && gy >= 0 && gy < Height)
                        {
                            occupied[gx, gy] = true;
                        }
                    }
                }
            }

            return occupied;
        }

        private bool TryFindAndMarkInMatrix(
            bool[,] occupied,
            int baseW,
            int baseH,
            out int foundX,
            out int foundY,
            out bool foundRotated)
        {
            if (TryFindInMatrixOrientation(occupied, baseW, baseH, out foundX, out foundY))
            {
                MarkMatrix(occupied, foundX, foundY, baseW, baseH);
                foundRotated = false;
                return true;
            }

            if (baseW != baseH && TryFindInMatrixOrientation(occupied, baseH, baseW, out foundX, out foundY))
            {
                MarkMatrix(occupied, foundX, foundY, baseH, baseW);
                foundRotated = true;
                return true;
            }

            foundX = 0;
            foundY = 0;
            foundRotated = false;
            return false;
        }

        private bool TryFindInMatrixOrientation(bool[,] occupied, int w, int h, out int foundX, out int foundY)
        {
            for (int y = 0; y <= Height - h; y++)
            {
                for (int x = 0; x <= Width - w; x++)
                {
                    bool free = true;
                    for (int dy = 0; dy < h && free; dy++)
                    {
                        for (int dx = 0; dx < w; dx++)
                        {
                            if (occupied[x + dx, y + dy])
                            {
                                free = false;
                                break;
                            }
                        }
                    }

                    if (free)
                    {
                        foundX = x;
                        foundY = y;
                        return true;
                    }
                }
            }

            foundX = 0;
            foundY = 0;
            return false;
        }

        private static void MarkMatrix(bool[,] occupied, int x, int y, int w, int h)
        {
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    occupied[x + dx, y + dy] = true;
                }
            }
        }

        private string AllocateInstanceId()
        {
            string id = string.Format(CultureInfo.InvariantCulture, "g{0}", _nextInstanceNumber);
            _nextInstanceNumber++;
            return id;
        }

        private static void GetItemDimensions(
            string itemId,
            ItemsAndLoadoutsConfig config,
            out int baseW,
            out int baseH,
            out int maxStack)
        {
            if (config != null && config.TryGetItem(itemId, out ItemDefinition def))
            {
                baseW = Math.Max(1, def.GridWidth);
                baseH = Math.Max(1, def.GridHeight);
                maxStack = Math.Max(1, def.MaxStack);
                return;
            }

            baseW = 1;
            baseH = 1;
            maxStack = 1;
        }
    }
}
