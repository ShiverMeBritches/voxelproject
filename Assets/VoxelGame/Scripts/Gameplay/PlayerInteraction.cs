using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// What the player does with what they are holding.
    ///   Left mouse : laser cutter cuts, rifle fires, RPG fires, dynamite / glow stick throws (with a swing).
    ///   Right mouse / E : alternate throw for explosives and glow sticks.
    /// Everything mined becomes chunks that the backpack (or, once unlocked, the mothership's beam) collects.
    /// </summary>
    public class PlayerInteraction : MonoBehaviour
    {
        public static PlayerInteraction Instance { get; private set; }

        public enum SlotKind { Tool, Weapon, Explosive, Gadget }

        public class HotbarSlot
        {
            public SlotKind kind;
            public string itemId;
            public int count;
            public ToolDefinition tool;
            public WeaponDefinition weapon;
            public ExplosiveDefinition explosive;
        }

        [Header("References")]
        public Camera viewCamera;
        public Inventory inventory;
        public ToolViewModel viewModel;
        public BlockHighlight highlight;
        public SpacePlayerController controller;

        [Header("Settings")]
        public float reach = 6f;
        public float throwSpeed = 14f;
        public string[] startingItems = { "Laser Cutter", "Assault Rifle", "RPG" };
        public string[] startingStacks = { "Dynamite:8", "Glow Stick:24" };
        [Tooltip("Dynamite and glow sticks never run out (testing).")]
        public bool unlimitedConsumables = true;

        [Header("Laser cutter (testing knobs, override the database entry)")]
        public float laserRange = 40f;
        public float laserRadius = 0.42f;
        public float laserPower = 12f;
        public int laserTier = 3;

        public readonly List<HotbarSlot> Slots = new List<HotbarSlot>();
        public int SelectedIndex { get; private set; }
        public HotbarSlot Selected => SelectedIndex >= 0 && SelectedIndex < Slots.Count ? Slots[SelectedIndex] : null;
        public bool HasTarget { get; private set; }
        public VoxelHit Target => _target;
        public float ActionProgress { get; private set; }
        public bool IsMining { get; private set; }
        public string Message { get; private set; } = "";
        public float MessageAge { get; private set; } = 99f;
        public ToolDefinition EquippedTool => Selected?.tool;

        private VoxelHit _target;
        private Vector3Int _lastTargetBlock = new Vector3Int(int.MinValue, 0, 0);
        private string _selectedItemId;
        private bool _slotsDirty = true;
        private float _nextShot;
        private readonly Dictionary<byte, int> _removed = new Dictionary<byte, int>();
        private WeaponDefinition _laserTuned;
        private float _throwAt = -1f;
        private HotbarSlot _throwSlot;
        private VoxelUniverse Universe => VoxelUniverse.Instance;

        private void Awake()
        {
            Instance = this;
            if (inventory == null) inventory = GetComponent<Inventory>();
            if (controller == null) controller = GetComponent<SpacePlayerController>();
            if (viewCamera == null) viewCamera = Camera.main;
        }

        private void OnEnable() { if (inventory != null) inventory.Changed += MarkDirty; }
        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void MarkDirty() => _slotsDirty = true;

        public void GiveStartingItems()
        {
            foreach (var id in startingItems) if (!string.IsNullOrEmpty(id)) inventory.Add(id, 1);
            foreach (var entry in startingStacks)
            {
                var parts = entry.Split(':');
                int n = parts.Length > 1 && int.TryParse(parts[1], out var c) ? c : 1;
                inventory.Add(parts[0], n);
            }
            _slotsDirty = true;
        }

        // ------------------------------------------------------------------ hotbar

        private void RebuildSlots()
        {
            _slotsDirty = false;
            Slots.Clear();
            var db = Universe.database;
            foreach (var w in db.weapons) if (inventory.Has(w.name)) Slots.Add(new HotbarSlot { kind = SlotKind.Weapon, itemId = w.name, weapon = w, count = 1 });
            foreach (var e in db.explosives) if (inventory.Has(e.name)) Slots.Add(new HotbarSlot { kind = SlotKind.Explosive, itemId = e.name, explosive = e, count = inventory.Count(e.name) });
            if (inventory.Has(GlowStick.ItemId)) Slots.Add(new HotbarSlot { kind = SlotKind.Gadget, itemId = GlowStick.ItemId, count = inventory.Count(GlowStick.ItemId) });

            int idx = Slots.FindIndex(s => s.itemId == _selectedItemId);
            SelectedIndex = idx >= 0 ? idx : Mathf.Clamp(SelectedIndex, 0, Mathf.Max(0, Slots.Count - 1));
            _selectedItemId = Selected?.itemId;
            RefreshViewModel();
        }

        private void Select(int index)
        {
            if (Slots.Count == 0) return;
            SelectedIndex = ((index % Slots.Count) + Slots.Count) % Slots.Count;
            _selectedItemId = Selected?.itemId;
            ActionProgress = 0f;
            RefreshViewModel();
        }

        private void RefreshViewModel()
        {
            if (viewModel == null) return;
            var s = Selected;
            var universe = Universe;
            if (s == null) viewModel.SetEmpty();
            else if (s.kind == SlotKind.Weapon) viewModel.SetWeapon(s.weapon);
            else if (s.kind == SlotKind.Explosive) viewModel.SetThrowable(Dynamite.GetMesh(universe, s.explosive), 1f);
            else if (s.kind == SlotKind.Gadget) viewModel.SetThrowable(GlowStick.GetMesh(universe), 1.3f);
            else viewModel.SetEmpty();
        }

        // ------------------------------------------------------------------ update

        private void Update()
        {
            var universe = Universe;
            if (universe == null || GameManager.Instance == null || !GameManager.Instance.IsReady) return;
            if (_slotsDirty) RebuildSlots();
            MessageAge += Time.deltaTime;

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (locked)
            {
                int key = GameInput.HotbarPressed();
                if (key > 0 && key <= Slots.Count) Select(key - 1);
                float scroll = GameInput.Scroll;
                if (scroll > 0.01f) Select(SelectedIndex - 1);
                else if (scroll < -0.01f) Select(SelectedIndex + 1);
            }

            var camT = viewCamera.transform;
            HasTarget = universe.Raycast(camT.position, camT.forward, reach, out _target) && _target.normal != Vector3Int.zero;
            if (!HasTarget || _target.block != _lastTargetBlock) ActionProgress = 0f;
            _lastTargetBlock = HasTarget ? _target.block : new Vector3Int(int.MinValue, 0, 0);

            IsMining = false;
            _laserOn = false;
            if (locked && GameInput.MineHeld) Primary(universe);
            else ActionProgress = 0f;
            if (locked && GameInput.UsePressed) Secondary(universe);

            // A throw in progress releases its object when the hand snaps forward.
            if (_throwAt >= 0f && Time.time >= _throwAt) { _throwAt = -1f; Release(universe); }

            if (viewModel != null) viewModel.SetBeam(_laserOn, _laserEnd);
            UpdateHighlight(universe);
        }

        private void Primary(VoxelUniverse universe)
        {
            var s = Selected;
            if (s == null) return;
            switch (s.kind)
            {
                case SlotKind.Weapon: Fire(universe, s.weapon); break;
                case SlotKind.Explosive:
                case SlotKind.Gadget: if (GameInput.MinePressed) BeginThrow(s); break;
            }
        }

        private void Secondary(VoxelUniverse universe)
        {
            var s = Selected;
            if (s != null && (s.kind == SlotKind.Explosive || s.kind == SlotKind.Gadget)) BeginThrow(s);
        }

        /// <summary>Play the throwing swing. Returns the seconds until the hand lets go.</summary>
        public float PlayThrow(bool heavy) => viewModel != null ? viewModel.PlayThrow(heavy) : 0.2f;

        private void BeginThrow(HotbarSlot s)
        {
            if (_throwAt >= 0f) return;
            if (!unlimitedConsumables && !inventory.Has(s.itemId)) return;
            _throwSlot = s;
            _throwAt = Time.time + PlayThrow(heavy: false);
        }

        private void Release(VoxelUniverse universe)
        {
            var s = _throwSlot; _throwSlot = null;
            if (s == null) return;
            var camT = viewCamera.transform;
            Vector3 hand = camT.position + camT.forward * 0.75f + camT.right * 0.22f - camT.up * 0.08f;
            Vector3 inherit = controller != null ? controller.Velocity : Vector3.zero;
            if (s.kind == SlotKind.Explosive)
                Dynamite.Spawn(universe, s.explosive, hand, (camT.forward + camT.up * 0.12f).normalized * throwSpeed + inherit);
            else
                GlowStick.Spawn(universe, hand, (camT.forward + camT.up * 0.18f).normalized * 10f + inherit);
            if (!unlimitedConsumables) inventory.Remove(s.itemId, 1);
        }

        private bool _laserOn;
        private Vector3 _laserEnd;

        private WeaponDefinition TunedLaser(WeaponDefinition w)
        {
            _laserTuned ??= new WeaponDefinition();
            _laserTuned.name = w.name; _laserTuned.kind = w.kind;
            _laserTuned.bodyTile = w.bodyTile; _laserTuned.accentTile = w.accentTile;
            _laserTuned.range = Mathf.Max(1f, laserRange);
            _laserTuned.breakRadius = Mathf.Clamp(laserRadius, 0.1f, 6f);
            _laserTuned.fireRate = Mathf.Clamp(laserPower, 0.5f, 60f);
            _laserTuned.maxBreakTier = Mathf.Clamp(laserTier, 0, 99);
            return _laserTuned;
        }

        private void Fire(VoxelUniverse universe, WeaponDefinition w)
        {
            var camT = viewCamera.transform;
            if (w.kind == WeaponKind.Laser)
            {
                w = TunedLaser(w);
                _laserOn = true;
                IsMining = true;
                if (Time.time >= _nextShot)
                {
                    _nextShot = Time.time + 1f / Mathf.Max(0.05f, w.fireRate);
                    Weapons.FireLaserTick(universe, w, camT.position, camT.forward, out _laserEnd);
                    viewModel?.Kick(0.08f);
                }
                else _laserEnd = Weapons.LaserAim(universe, w, camT.position, camT.forward);
                return;
            }
            if (Time.time < _nextShot) return;
            if (w.kind == WeaponKind.RocketLauncher && !GameInput.MinePressed) return;
            _nextShot = Time.time + 1f / Mathf.Max(0.05f, w.fireRate);
            Vector3 muzzle = viewModel != null && viewModel.IsWeapon ? viewModel.MuzzleWorld : camT.position + camT.forward * 0.5f;
            if (w.kind == WeaponKind.Rifle)
            {
                Vector3 dir = (camT.forward + camT.right * Random.Range(-0.01f, 0.01f) + camT.up * Random.Range(-0.01f, 0.01f)).normalized;
                Weapons.FireRifle(universe, w, camT.position, dir, muzzle);
                viewModel?.Kick(0.35f);
            }
            else
            {
                Weapons.FireRocket(universe, w, muzzle, camT.forward, controller != null ? controller.Velocity : Vector3.zero);
                viewModel?.Kick(1f);
            }
        }

        private void UpdateHighlight(VoxelUniverse universe)
        {
            if (highlight != null) highlight.Hide();
        }

        public void ShowMessage(string text)
        {
            Message = text;
            MessageAge = 0f;
        }
    }
}
