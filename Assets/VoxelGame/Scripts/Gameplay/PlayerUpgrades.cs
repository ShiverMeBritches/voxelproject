using UnityEngine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// What the player has unlocked so far. Everything here is a plain inspector field so progression can be
    /// tested by flipping switches; a real unlock tree can drive these later.
    /// </summary>
    public class PlayerUpgrades : MonoBehaviour
    {
        public static PlayerUpgrades Instance { get; private set; }

        [Header("Mothership")]
        [Tooltip("When off, mined material goes into the player's backpack and has to be jettisoned to the ship.")]
        public bool tractorBeamUnlocked = false;

        [Header("Mining drone")]
        public bool droneUnlocked = true;
        [Range(1, 5)] public int droneLevel = 1;

        [Header("Backpack")]
        [Tooltip("Cubic metres of material the backpack holds at level 1.")]
        public int backpackBaseCapacity = 240;
        [Range(1, 5)] public int backpackLevel = 1;

        public int BackpackCapacity => backpackBaseCapacity + (backpackLevel - 1) * 160;

        private void Awake() => Instance = this;
        private void OnDestroy() { if (Instance == this) Instance = null; }
    }
}
