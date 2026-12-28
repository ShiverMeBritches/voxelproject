using System;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// One kind of voxel. Add a new entry to the BlockDatabase asset to add a new material to the game.
    /// The index in the database list is the block id stored in chunk memory (byte), so Air must stay at 0
    /// and existing entries should not be reordered once worlds are saved.
    /// </summary>
    [Serializable]
    public class BlockDefinition
    {
        public string name = "New Block";

        [Tooltip("Solid blocks have collision and hide the faces of their neighbours.")]
        public bool isSolid = true;

        [Tooltip("Seconds per pickaxe swing (one swing clears the tool's dig radius) with a tool of speed 1. Zero or less = unbreakable.")]
        public float hardness = 1f;

        [Tooltip("Minimum tool tier that can harvest this block. 0 = bare hands.")]
        public int requiredToolTier = 0;

        [Tooltip("How much explosive power is needed to destroy this block.")]
        public float blastResistance = 1f;

        [Tooltip("Item added to the inventory when mined (one item per cubic metre of voxels). Empty = this block's own name. A dash drops nothing.")]
        public string dropItem = "";

        [Header("Appearance (atlas tiles are generated from these)")]
        public Color topColor = Color.gray;
        public Color sideColor = Color.gray;
        public Color bottomColor = Color.gray;
        [Tooltip("Colour of ore specks / detail. Alpha 0 disables specks.")]
        public Color accentColor = Color.clear;
        [Range(0f, 1f)] public float noiseAmount = 0.12f;
        [Tooltip("Grass style: paint a strip of the top colour along the top of the side tile.")]
        public bool sideHasTopStrip = false;

        [Tooltip("How the realistic tiling texture for this material is generated.")]
        public TextureStyle style = TextureStyle.Rock;

        [HideInInspector] public int topTile;
        [HideInInspector] public int sideTile;
        [HideInInspector] public int bottomTile;
        [HideInInspector] public int materialSlice;     // texture array slice for sides/bottom
        [HideInInspector] public int topMaterialSlice;  // texture array slice for upward-facing surfaces

        public bool IsBreakable => hardness > 0f;
        public bool DropsNothing => dropItem == "-";
        public string DropItemId => string.IsNullOrEmpty(dropItem) ? name : dropItem;
    }

    /// <summary>Procedural texture families for the smooth terrain renderer.</summary>
    public enum TextureStyle { Rock, Dirt, Grass, Sand, Gravel, Planks, Bark, Leaves, Smooth, Ore, Lava }

    /// <summary>A mining tool. Tier gates what can be harvested, speed scales how fast, radius how much per swing.</summary>
    [Serializable]
    public class ToolDefinition
    {
        public string name = "Stone Pickaxe";
        public int tier = 1;
        public float miningSpeed = 1f;
        [Tooltip("Radius in metres of the sphere of voxels removed by one completed swing.")]
        public float digRadius = 0.65f;
        public Color headColor = Color.gray;
        public Color handleColor = new Color(0.45f, 0.3f, 0.15f);
        [HideInInspector] public int headTile;
        [HideInInspector] public int handleTile;
    }

    /// <summary>A throwable explosive.</summary>
    [Serializable]
    public class ExplosiveDefinition
    {
        public string name = "Dynamite";
        public float fuseSeconds = 3f;
        public float radius = 4f;
        [Tooltip("Blocks with blastResistance below power * falloff are destroyed.")]
        public float power = 3f;
        [Range(0f, 1f)] public float dropChance = 0.5f;
        public Color bodyColor = new Color(0.8f, 0.1f, 0.1f);
        [HideInInspector] public int bodyTile;
    }

    public enum WeaponKind { Rifle, RocketLauncher, Laser }

    /// <summary>A gun. Rifles chip voxels where they hit; rocket launchers fire an explosive projectile.</summary>
    [Serializable]
    public class WeaponDefinition
    {
        public string name = "Assault Rifle";
        public WeaponKind kind = WeaponKind.Rifle;
        [Tooltip("Shots per second (hold to auto-fire). Rocket launchers use it as a cooldown.")]
        public float fireRate = 9f;
        public float range = 60f;
        [Tooltip("Rifle: radius in metres of voxels chipped away per hit.")]
        public float breakRadius = 0.35f;
        [Tooltip("Rifle: highest block tier a bullet can break.")]
        public int maxBreakTier = 1;
        [Tooltip("Rocket launcher: name of the explosive definition the projectile uses.")]
        public string explosive = "";
        public float projectileSpeed = 28f;
        public Color bodyColor = new Color(0.18f, 0.18f, 0.2f);
        public Color accentColor = new Color(0.45f, 0.35f, 0.2f);
        [HideInInspector] public int bodyTile;
        [HideInInspector] public int accentTile;
    }

    /// <summary>A non-block item (ingots, plates, parts) that needs a colour for pickups and belts.</summary>
    [Serializable]
    public class ItemDefinition
    {
        public string name = "Iron Ingot";
        public Color color = Color.gray;
        [HideInInspector] public int tile;
    }

    public enum MachineKind { Torch, ConveyorBelt, Smelter, Assembler }

    /// <summary>A placeable object that snaps to the 1 metre machine grid: torches, belts, machines.</summary>
    [Serializable]
    public class MachineDefinition
    {
        public string name = "Conveyor Belt";
        public MachineKind kind = MachineKind.ConveyorBelt;
        [Tooltip("Footprint in 1 m cells (x = width, y = height, z = depth along its forward axis).")]
        public Vector3Int sizeCells = Vector3Int.one;
        [Tooltip("Torches: can be stuck onto walls as well as floors.")]
        public bool attachToWalls = false;
        [Tooltip("Belts: metres per second. Smelter/Assembler: speed multiplier on recipe time.")]
        public float speed = 1f;
        [Tooltip("Light emitted while active (0 = none).")]
        public float lightIntensity = 0f;
        public float lightRange = 8f;
        public Color lightColor = new Color(1f, 0.6f, 0.25f);
        public bool lightCastsShadows = false;
        public Color primaryColor = Color.gray;
        public Color secondaryColor = Color.yellow;
        [HideInInspector] public int primaryTile;
        [HideInInspector] public int secondaryTile;
    }

    [Serializable]
    public class ItemStack
    {
        public string item;
        public int count = 1;
        public ItemStack() { }
        public ItemStack(string item, int count) { this.item = item; this.count = count; }
    }

    /// <summary>What a machine turns into what. Smelter recipes take one input; assembler recipes can take several.</summary>
    [Serializable]
    public class Recipe
    {
        public MachineKind machine = MachineKind.Smelter;
        public List<ItemStack> inputs = new List<ItemStack>();
        public ItemStack output = new ItemStack();
        public float seconds = 3f;
    }

    /// <summary>
    /// Compact, thread-safe copy of the per-block data the mesher and generator need.
    /// Built once from the database on the main thread.
    /// </summary>
    public struct BlockInfo
    {
        public bool isSolid;
        public int topTile, sideTile, bottomTile;
        public int topSlice, sideSlice;
    }

    [CreateAssetMenu(menuName = "Voxel Game/Block Database", fileName = "BlockDatabase")]
    public class BlockDatabase : ScriptableObject
    {
        public const string ResourcePath = "BlockDatabase";

        public List<BlockDefinition> blocks = new List<BlockDefinition>();
        public List<ToolDefinition> tools = new List<ToolDefinition>();
        public List<ExplosiveDefinition> explosives = new List<ExplosiveDefinition>();
        public List<WeaponDefinition> weapons = new List<WeaponDefinition>();
        public List<ItemDefinition> items = new List<ItemDefinition>();
        public List<MachineDefinition> machines = new List<MachineDefinition>();
        public List<Recipe> recipes = new List<Recipe>();

        [Tooltip("First atlas tile used for flat palette colours (voxel models). Set by the atlas generator.")]
        [HideInInspector] public int paletteStartTile;

        [NonSerialized] private Dictionary<string, byte> _idsByName;
        [NonSerialized] private BlockInfo[] _infos;
        [NonSerialized] private bool _initialized;

        public BlockInfo[] Infos { get { Initialize(); return _infos; } }

        public void Initialize(bool force = false)
        {
            if (_initialized && !force) return;
            _idsByName = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            _infos = new BlockInfo[Math.Max(blocks.Count, 1)];
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!_idsByName.ContainsKey(b.name)) _idsByName.Add(b.name, (byte)i);
                _infos[i] = new BlockInfo
                {
                    isSolid = b.isSolid && i != 0,
                    topTile = b.topTile,
                    sideTile = b.sideTile,
                    bottomTile = b.bottomTile,
                    topSlice = b.topMaterialSlice,
                    sideSlice = b.materialSlice
                };
            }
            _initialized = true;
        }

        public byte GetId(string blockName)
        {
            Initialize();
            if (string.IsNullOrEmpty(blockName)) return 0;
            return _idsByName.TryGetValue(blockName, out var id) ? id : (byte)0;
        }

        public bool TryGetId(string blockName, out byte id)
        {
            Initialize();
            id = 0;
            return !string.IsNullOrEmpty(blockName) && _idsByName.TryGetValue(blockName, out id);
        }

        public BlockDefinition Get(byte id) => id < blocks.Count ? blocks[id] : blocks[0];

        public ToolDefinition GetTool(string n) => tools.Find(t => string.Equals(t.name, n, StringComparison.OrdinalIgnoreCase));
        public ExplosiveDefinition GetExplosive(string n) => explosives.Find(e => string.Equals(e.name, n, StringComparison.OrdinalIgnoreCase));
        public WeaponDefinition GetWeapon(string n) => weapons.Find(w => string.Equals(w.name, n, StringComparison.OrdinalIgnoreCase));
        public ItemDefinition GetItem(string n) => items.Find(i => string.Equals(i.name, n, StringComparison.OrdinalIgnoreCase));
        public MachineDefinition GetMachine(string n) => machines.Find(m => string.Equals(m.name, n, StringComparison.OrdinalIgnoreCase));

        /// <summary>Is this item consumed by any recipe of the given machine kind?</summary>
        public bool IsRecipeInput(MachineKind kind, string item)
        {
            foreach (var r in recipes)
                if (r.machine == kind) foreach (var s in r.inputs) if (string.Equals(s.item, item, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Atlas tile that best represents an item id, for pickups and belt items.</summary>
        public int GetItemTile(string itemId)
        {
            if (TryGetId(itemId, out var blockId) && blockId != 0) return blocks[blockId].sideTile;
            var item = GetItem(itemId); if (item != null) return item.tile;
            var machine = GetMachine(itemId); if (machine != null) return machine.primaryTile;
            var explosive = GetExplosive(itemId); if (explosive != null) return explosive.bodyTile;
            var tool = GetTool(itemId); if (tool != null) return tool.headTile;
            var weapon = GetWeapon(itemId); if (weapon != null) return weapon.bodyTile;
            return paletteStartTile + (int)PaletteColor.LightGrey;
        }

        public static BlockDatabase Load()
        {
            var db = Resources.Load<BlockDatabase>(ResourcePath);
            if (db == null)
            {
                Debug.LogWarning("BlockDatabase asset not found in Resources, using in-memory defaults.");
                db = CreateInstance<BlockDatabase>();
                db.ResetToDefaults();
            }
            db.Initialize();
            return db;
        }

        /// <summary>The starter content. Safe to call again: it rebuilds the lists from scratch.</summary>
        public void ResetToDefaults()
        {
            var stone = C(0.34f, 0.34f, 0.37f);
            blocks = new List<BlockDefinition>
            {
                new BlockDefinition { name = "Air", isSolid = false, hardness = 0 },
                Block("Grass", 0.6f, 0, 0.6f, C(0.30f, 0.44f, 0.17f), C(0.33f, 0.24f, 0.14f), C(0.30f, 0.21f, 0.13f), strip: true, drop: "Dirt", style: TextureStyle.Grass),
                Block("Dirt", 0.5f, 0, 0.5f, C(0.33f, 0.24f, 0.14f), style: TextureStyle.Dirt),
                Block("Stone", 1.5f, 1, 1.5f, stone, noise: 0.16f, style: TextureStyle.Rock),
                Ore("Coal Ore", 2.0f, 1, 2f, C(0.07f, 0.07f, 0.08f), drop: "Coal"),
                Ore("Copper Ore", 2.5f, 1, 2f, C(0.72f, 0.40f, 0.17f)),
                Ore("Iron Ore", 3.0f, 1, 2f, C(0.74f, 0.60f, 0.50f)),
                Ore("Gold Ore", 4.0f, 2, 2.5f, C(0.92f, 0.74f, 0.16f)),
                Ore("Diamond Ore", 5.0f, 3, 3f, C(0.35f, 0.88f, 0.92f)),
                new BlockDefinition { name = "Bedrock", hardness = 0, requiredToolTier = 99, blastResistance = 9999f, style = TextureStyle.Rock,
                    topColor = C(0.12f,0.12f,0.14f), sideColor = C(0.12f,0.12f,0.14f), bottomColor = C(0.12f,0.12f,0.14f), noiseAmount = 0.3f, dropItem = "-" },
                Block("Sand", 0.5f, 0, 0.5f, C(0.66f, 0.60f, 0.45f), style: TextureStyle.Sand),
                Block("Gravel", 0.6f, 0, 0.6f, C(0.42f, 0.40f, 0.38f), noise: 0.3f, style: TextureStyle.Gravel),
                Block("Planks", 1.0f, 0, 1.5f, C(0.48f, 0.35f, 0.20f), noise: 0.08f, style: TextureStyle.Planks),
                Block("Log", 1.2f, 0, 1.5f, C(0.36f, 0.27f, 0.16f), C(0.26f, 0.18f, 0.10f), C(0.36f, 0.27f, 0.16f), style: TextureStyle.Bark),
                Block("Leaves", 0.2f, 0, 0.2f, C(0.16f, 0.34f, 0.13f), noise: 0.28f, style: TextureStyle.Leaves),
                Block("Clay", 0.6f, 0, 0.6f, C(0.45f, 0.47f, 0.52f), style: TextureStyle.Smooth),
                Block("Regolith", 0.4f, 0, 0.5f, C(0.48f, 0.46f, 0.44f), style: TextureStyle.Dirt),
                Block("Snow", 0.3f, 0, 0.3f, C(0.88f, 0.9f, 0.95f), style: TextureStyle.Smooth),
                Block("Basalt", 1.8f, 1, 2f, C(0.2f, 0.19f, 0.2f), noise: 0.2f, style: TextureStyle.Rock),
                Block("Lava", 0.8f, 0, 1f, C(1f, 0.42f, 0.06f), noise: 0.2f, drop: "-", style: TextureStyle.Lava),
            };

            tools = new List<ToolDefinition>
            {
                new ToolDefinition { name = "Stone Pickaxe", tier = 1, miningSpeed = 1.0f, digRadius = 0.65f, headColor = C(0.45f, 0.45f, 0.48f) },
                new ToolDefinition { name = "Iron Pickaxe", tier = 2, miningSpeed = 1.8f, digRadius = 0.75f, headColor = C(0.72f, 0.72f, 0.76f) },
                new ToolDefinition { name = "Diamond Pickaxe", tier = 3, miningSpeed = 3.0f, digRadius = 0.9f, headColor = C(0.35f, 0.85f, 0.9f) },
            };

            explosives = new List<ExplosiveDefinition>
            {
                new ExplosiveDefinition { name = "Dynamite", fuseSeconds = 3f, radius = 4f, power = 3.5f },
                new ExplosiveDefinition { name = "Big Dynamite", fuseSeconds = 4f, radius = 7f, power = 6f, bodyColor = C(0.5f, 0.05f, 0.05f) },
                new ExplosiveDefinition { name = "RPG Rocket", fuseSeconds = 6f, radius = 3.5f, power = 5f, dropChance = 0.4f, bodyColor = C(0.25f, 0.3f, 0.2f) },
            };

            weapons = new List<WeaponDefinition>
            {
                new WeaponDefinition { name = "Laser Cutter", kind = WeaponKind.Laser, fireRate = 12f, range = 40f, breakRadius = 0.42f, maxBreakTier = 1,
                    bodyColor = C(0.24f, 0.26f, 0.30f), accentColor = C(0.2f, 0.95f, 1f) },
                new WeaponDefinition { name = "Assault Rifle", kind = WeaponKind.Rifle, fireRate = 9f, range = 60f, breakRadius = 0.35f, maxBreakTier = 1,
                    bodyColor = C(0.17f, 0.18f, 0.20f), accentColor = C(0.36f, 0.3f, 0.22f) },
                new WeaponDefinition { name = "RPG", kind = WeaponKind.RocketLauncher, fireRate = 0.7f, range = 80f, explosive = "RPG Rocket", projectileSpeed = 28f,
                    bodyColor = C(0.24f, 0.28f, 0.22f), accentColor = C(0.14f, 0.14f, 0.15f) },
            };

            items = new List<ItemDefinition>
            {
                new ItemDefinition { name = "Coal", color = C(0.08f, 0.08f, 0.09f) },
                new ItemDefinition { name = "Iron Ingot", color = C(0.75f, 0.75f, 0.78f) },
                new ItemDefinition { name = "Copper Ingot", color = C(0.80f, 0.45f, 0.20f) },
                new ItemDefinition { name = "Gold Ingot", color = C(0.95f, 0.78f, 0.20f) },
                new ItemDefinition { name = "Diamond", color = C(0.45f, 0.92f, 0.95f) },
                new ItemDefinition { name = "Iron Plate", color = C(0.6f, 0.6f, 0.64f) },
                new ItemDefinition { name = "Iron Gear", color = C(0.42f, 0.42f, 0.46f) },
                new ItemDefinition { name = "Circuit", color = C(0.2f, 0.6f, 0.3f) },
            };

            machines = new List<MachineDefinition>
            {
                new MachineDefinition { name = "Torch", kind = MachineKind.Torch, attachToWalls = true, lightIntensity = 3f, lightRange = 9f,
                    lightColor = C(1f, 0.62f, 0.28f), lightCastsShadows = true, primaryColor = C(0.35f, 0.24f, 0.12f), secondaryColor = C(1f, 0.55f, 0.1f) },
                new MachineDefinition { name = "Conveyor Belt", kind = MachineKind.ConveyorBelt, speed = 1.2f,
                    primaryColor = C(0.16f, 0.16f, 0.18f), secondaryColor = C(0.85f, 0.7f, 0.15f) },
                new MachineDefinition { name = "Smelter", kind = MachineKind.Smelter, speed = 1f, lightIntensity = 2.5f, lightRange = 6f,
                    lightColor = C(1f, 0.5f, 0.15f), primaryColor = C(0.22f, 0.21f, 0.22f), secondaryColor = C(1f, 0.45f, 0.08f) },
                new MachineDefinition { name = "Assembler", kind = MachineKind.Assembler, speed = 1f,
                    primaryColor = C(0.25f, 0.3f, 0.36f), secondaryColor = C(0.85f, 0.7f, 0.15f) },
            };

            recipes = new List<Recipe>
            {
                R(MachineKind.Smelter, 4f, new ItemStack("Iron Ingot", 1), new ItemStack("Iron Ore", 1)),
                R(MachineKind.Smelter, 4f, new ItemStack("Copper Ingot", 1), new ItemStack("Copper Ore", 1)),
                R(MachineKind.Smelter, 6f, new ItemStack("Gold Ingot", 1), new ItemStack("Gold Ore", 1)),
                R(MachineKind.Smelter, 8f, new ItemStack("Diamond", 1), new ItemStack("Diamond Ore", 1)),
                R(MachineKind.Assembler, 3f, new ItemStack("Iron Plate", 1), new ItemStack("Iron Ingot", 2)),
                R(MachineKind.Assembler, 4f, new ItemStack("Iron Gear", 1), new ItemStack("Iron Plate", 3)),
                R(MachineKind.Assembler, 5f, new ItemStack("Circuit", 1), new ItemStack("Copper Ingot", 1), new ItemStack("Iron Plate", 1)),
                R(MachineKind.Assembler, 2f, new ItemStack("Planks", 4), new ItemStack("Log", 1)),
                R(MachineKind.Assembler, 2f, new ItemStack("Torch", 4), new ItemStack("Planks", 1), new ItemStack("Coal", 1)),
                R(MachineKind.Assembler, 4f, new ItemStack("Conveyor Belt", 2), new ItemStack("Iron Plate", 2), new ItemStack("Iron Gear", 1)),
                R(MachineKind.Assembler, 8f, new ItemStack("Smelter", 1), new ItemStack("Stone", 8), new ItemStack("Iron Plate", 2)),
                R(MachineKind.Assembler, 10f, new ItemStack("Assembler", 1), new ItemStack("Iron Plate", 6), new ItemStack("Iron Gear", 2), new ItemStack("Circuit", 2)),
            };
            _initialized = false;
        }

        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);

        private static Recipe R(MachineKind kind, float seconds, ItemStack output, params ItemStack[] inputs) =>
            new Recipe { machine = kind, seconds = seconds, output = output, inputs = new List<ItemStack>(inputs) };

        private static BlockDefinition Block(string name, float hardness, int tier, float blast, Color color,
            Color? side = null, Color? bottom = null, float noise = 0.12f, bool strip = false, string drop = "",
            TextureStyle style = TextureStyle.Rock)
        {
            return new BlockDefinition
            {
                name = name, hardness = hardness, requiredToolTier = tier, blastResistance = blast,
                topColor = color, sideColor = side ?? color, bottomColor = bottom ?? side ?? color,
                noiseAmount = noise, sideHasTopStrip = strip, dropItem = drop, style = style
            };
        }

        private static BlockDefinition Ore(string name, float hardness, int tier, float blast, Color accent, string drop = "")
        {
            var stone = C(0.34f, 0.34f, 0.37f);
            return new BlockDefinition
            {
                name = name, hardness = hardness, requiredToolTier = tier, blastResistance = blast,
                topColor = stone, sideColor = stone, bottomColor = stone, accentColor = accent, noiseAmount = 0.16f, dropItem = drop,
                style = TextureStyle.Ore
            };
        }
    }
}
