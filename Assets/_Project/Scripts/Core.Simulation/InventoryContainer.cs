using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Deterministic item container supporting optional slot/distinct-entry capacity limits.
    /// Used for Hub Stash, Carried Raid Backpack, and Protected Secure Container.
    /// </summary>
    public sealed class InventoryContainer
    {
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);

        public int MaxDistinctItems { get; }
        public int DistinctItemCount => _counts.Count;
        public bool IsEmpty => _counts.Count == 0;

        public InventoryContainer(int maxDistinctItems = int.MaxValue)
        {
            if (maxDistinctItems < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDistinctItems), "Capacity must be >= 1.");
            }

            MaxDistinctItems = maxDistinctItems;
        }

        public int GetCount(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return 0;
            }

            return _counts.TryGetValue(itemId.Trim(), out int qty) ? qty : 0;
        }

        public int GetTotalUnits()
        {
            long total = 0;
            foreach (KeyValuePair<string, int> kv in _counts)
            {
                total += kv.Value;
            }

            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public bool CanAdd(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            string normalized = itemId.Trim();
            if (_counts.ContainsKey(normalized))
            {
                return true;
            }

            return _counts.Count < MaxDistinctItems;
        }

        public bool TryAdd(string itemId, int quantity)
        {
            if (!CanAdd(itemId, quantity))
            {
                return false;
            }

            string normalized = itemId.Trim();
            if (_counts.TryGetValue(normalized, out int current))
            {
                long next = (long)current + quantity;
                _counts[normalized] = next > int.MaxValue ? int.MaxValue : (int)next;
            }
            else
            {
                _counts.Add(normalized, quantity);
            }

            return true;
        }

        public bool TryRemove(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            string normalized = itemId.Trim();
            if (!_counts.TryGetValue(normalized, out int current) || current < quantity)
            {
                return false;
            }

            int remaining = current - quantity;
            if (remaining == 0)
            {
                _counts.Remove(normalized);
            }
            else
            {
                _counts[normalized] = remaining;
            }

            return true;
        }

        public int RemoveUpTo(string itemId, int maxQuantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || maxQuantity <= 0)
            {
                return 0;
            }

            int available = GetCount(itemId);
            int toRemove = Math.Min(available, maxQuantity);
            if (toRemove > 0)
            {
                TryRemove(itemId, toRemove);
            }

            return toRemove;
        }

        public void Clear()
        {
            _counts.Clear();
        }

        public List<ItemStack> ToSortedList()
        {
            var keys = new List<string>(_counts.Keys);
            keys.Sort(StringComparer.Ordinal);

            var result = new List<ItemStack>(keys.Count);
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                result.Add(new ItemStack(key, _counts[key]));
            }

            return result;
        }
    }
}
