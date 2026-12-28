using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// The player's own material store, used until the mothership's tractor beam is unlocked. Mined chunks
    /// nearby are sucked into it; J throws the whole load as one cargo pod that drifts to the ship.
    /// </summary>
    public class Backpack : MonoBehaviour
    {
        public static Backpack Instance { get; private set; }

        [Tooltip("Chunks closer than this are pulled in.")]
        public float pullRange = 12f;
        public float pullSpeed = 18f;
        public float throwSpeed = 9f;

        public Inventory Items { get; private set; }
        public PlayerUpgrades Upgrades { get; private set; }
        public Vector3 IntakeWorld => transform.position + transform.up * 1.2f - transform.forward * 0.2f;

        public int Capacity => Upgrades != null ? Upgrades.BackpackCapacity : 240;
        /// <summary>Cubic metres currently stored (whole items plus fractions).</summary>
        public float Stored
        {
            get
            {
                float s = 0f;
                foreach (var id in Items.Order) s += Items.Count(id) + Items.Partial(id);
                return s;
            }
        }
        public bool IsFull => Stored >= Capacity - 0.001f;
        public float Fill => Mathf.Clamp01(Stored / Mathf.Max(1, Capacity));
        /// <summary>True while the tractor beam is locked and chunks should come to the player instead of the ship.</summary>
        public bool Active => Upgrades == null || !Upgrades.tractorBeamUnlocked;

        private float _fullMessageTime;
        private float _throwAt = -1f;
        private List<(string id, float items)> _pending;

        private void Awake()
        {
            Instance = this;
            // Its own store, separate from the player's tool inventory on the same object.
            var store = new GameObject("BackpackStore");
            store.transform.SetParent(transform, false);
            Items = store.AddComponent<Inventory>();
            Upgrades = GetComponent<PlayerUpgrades>();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Update()
        {
            if (Cursor.lockState == CursorLockMode.Locked && GameInput.Jettison && !DialogueSystem.Active) Jettison();
            if (_throwAt >= 0f && Time.time >= _throwAt) { _throwAt = -1f; ReleasePod(); }
        }

        /// <summary>Called by a chunk that reached the intake. Returns false when there is no room (the chunk stays put).</summary>
        public bool TryStore(string itemId, int voxels, int voxelsPerItem)
        {
            float amount = voxels / (float)voxelsPerItem;
            float room = Capacity - Stored;
            if (room <= 0.001f)
            {
                if (Time.time > _fullMessageTime)
                {
                    _fullMessageTime = Time.time + 4f;
                    PlayerInteraction.Instance?.ShowMessage("Backpack full: press J to jettison it to the mothership");
                }
                return false;
            }
            Items.AddFraction(itemId, Mathf.Min(amount, room));
            return true;
        }

        /// <summary>Wind up the throw; the pod leaves the hand a moment later (see ReleasePod).</summary>
        public void Jettison()
        {
            if (_pending != null) return;
            if (Items.Order.Count == 0) { PlayerInteraction.Instance?.ShowMessage("Backpack is empty"); return; }
            if (Mothership.Instance == null) return;
            _pending = new List<(string, float)>();
            foreach (var id in Items.Order) _pending.Add((id, Items.Count(id) + Items.Partial(id)));
            Items.Clear();
            float delay = PlayerInteraction.Instance != null ? PlayerInteraction.Instance.PlayThrow(heavy: true) : 0.2f;
            _throwAt = Time.time + delay;
        }

        private void ReleasePod()
        {
            var contents = _pending; _pending = null;
            var universe = VoxelUniverse.Instance;
            var ship = Mothership.Instance;
            if (universe == null || ship == null || contents == null) return;
            var camT = Camera.main != null ? Camera.main.transform : transform;
            var controller = GetComponent<SpacePlayerController>();
            Vector3 hand = camT.position + camT.forward * 0.9f + camT.right * 0.25f - camT.up * 0.1f;
            Vector3 vel = (camT.forward + transform.up * 0.9f).normalized * throwSpeed + (controller != null ? controller.Velocity : Vector3.zero);
            CargoPod.Throw(universe, ship, hand, vel, contents);
            PlayerInteraction.Instance?.ShowMessage("Cargo pod away: it will drift to the mothership");
        }
    }
}
