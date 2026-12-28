using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelGame.Gameplay
{
    /// <summary>Counts of items by id. Block items use the block's name; tools and explosives use theirs.</summary>
    public class Inventory : MonoBehaviour
    {
        private readonly Dictionary<string, int> _items = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _order = new List<string>(); // insertion order for stable UI

        private readonly Dictionary<string, float> _partials = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public event Action Changed;

        /// <summary>Add a fraction of an item (e.g. voxels mined / voxels per item); whole items land when the fraction fills up.</summary>
        public void AddFraction(string itemId, float amount)
        {
            if (string.IsNullOrEmpty(itemId) || amount <= 0f) return;
            _partials.TryGetValue(itemId, out var p);
            p += amount;
            int whole = (int)p;
            _partials[itemId] = p - whole;
            if (whole > 0) Add(itemId, whole);
        }

        public float Partial(string itemId) => _partials.TryGetValue(itemId, out var p) ? p : 0f;

        public IReadOnlyList<string> Order => _order;
        public int Count(string itemId) => _items.TryGetValue(itemId, out var n) ? n : 0;
        public bool Has(string itemId, int amount = 1) => Count(itemId) >= amount;

        public void Add(string itemId, int amount = 1)
        {
            if (string.IsNullOrEmpty(itemId) || amount <= 0) return;
            if (_items.TryGetValue(itemId, out var n)) _items[itemId] = n + amount;
            else { _items[itemId] = amount; _order.Add(itemId); }
            Changed?.Invoke();
        }

        public bool Remove(string itemId, int amount = 1)
        {
            if (!_items.TryGetValue(itemId, out var n) || n < amount) return false;
            n -= amount;
            if (n <= 0) { _items.Remove(itemId); _order.Remove(itemId); }
            else _items[itemId] = n;
            Changed?.Invoke();
            return true;
        }

        public void Clear()
        {
            _items.Clear();
            _order.Clear();
            _partials.Clear();
            Changed?.Invoke();
        }
    }
}
