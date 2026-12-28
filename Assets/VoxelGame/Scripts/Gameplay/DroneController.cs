using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>Player-side control of the mining drone: G deploys or recalls it, Tab cycles what it digs for.</summary>
    public class DroneController : MonoBehaviour
    {
        public static DroneController Instance { get; private set; }

        public MiningDrone Drone { get; private set; }
        public int FilterIndex { get; private set; }
        public PlayerUpgrades Upgrades { get; private set; }

        private readonly List<(MiningDrone.FilterMode mode, string block, string label)> _filters = new List<(MiningDrone.FilterMode, string, string)>();

        public string FilterLabel => _filters.Count > 0 ? _filters[FilterIndex].label : "dig everything";
        public bool Unlocked => Upgrades == null || Upgrades.droneUnlocked;
        public int Level => Upgrades != null ? Upgrades.droneLevel : 1;

        private void Awake()
        {
            Instance = this;
            Upgrades = GetComponent<PlayerUpgrades>();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void BuildFilters(BlockDatabase db)
        {
            _filters.Clear();
            _filters.Add((MiningDrone.FilterMode.Everything, "", "dig everything"));
            _filters.Add((MiningDrone.FilterMode.AnyOre, "", "any ore"));
            foreach (var b in db.blocks) if (b.style == TextureStyle.Ore) _filters.Add((MiningDrone.FilterMode.Specific, b.name, b.name + " only"));
        }

        private void Update()
        {
            var universe = VoxelUniverse.Instance;
            var gm = GameManager.Instance;
            if (universe == null || gm == null || !gm.IsReady) return;
            if (_filters.Count == 0) BuildFilters(universe.database);
            if (Cursor.lockState != CursorLockMode.Locked) return;

            if (GameInput.DroneToggle) Toggle();
            if (GameInput.DroneFilterNext) CycleFilter();
            if (Drone != null && Drone.level != Level) Drone.level = Level;   // live upgrades
        }

        public void Toggle()
        {
            if (!Unlocked) { PlayerInteraction.Instance?.ShowMessage("Mining drone not unlocked yet"); return; }
            if (Drone == null)
            {
                var universe = VoxelUniverse.Instance;
                Vector3 pos = transform.position + transform.up * 2.5f + transform.right * 1.5f;
                Drone = MiningDrone.Spawn(universe, transform, pos, Level);
                ApplyFilter();
                PlayerInteraction.Instance?.ShowMessage($"Drone deployed (level {Level}): {FilterLabel}. Tab changes the filter, G recalls it");
            }
            else if (!Drone.RecallRequested)
            {
                Drone.Recall();
                PlayerInteraction.Instance?.ShowMessage("Drone recalled");
            }
        }

        public void CycleFilter()
        {
            if (_filters.Count == 0) return;
            FilterIndex = (FilterIndex + 1) % _filters.Count;
            ApplyFilter();
            PlayerInteraction.Instance?.ShowMessage("Drone filter: " + FilterLabel);
        }

        private void ApplyFilter()
        {
            if (Drone == null || _filters.Count == 0) return;
            var f = _filters[FilterIndex];
            Drone.filter = f.mode;
            Drone.specificBlock = f.block;
        }
    }
}
