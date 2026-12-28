using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// A lump of mined material. Tumbles under planet gravity for a moment, then is collected: by the
    /// mothership's tractor beam once that is unlocked, otherwise by the player's backpack when they are close
    /// (or from any distance for chunks the drone cut, which home in on the player).
    /// Its voxels become items (one per cubic metre of voxels).
    /// </summary>
    public class MinedChunk : MonoBehaviour
    {
        public string itemId;
        public int voxels;
        public float freeTime = 0.5f;
        [Tooltip("Pulled to the player from any distance (drone pickups).")]
        public bool homing;

        private static readonly List<MinedChunk> Live = new List<MinedChunk>();
        public static int MaxLive = 220;

        private Rigidbody _rb;
        private Collider _col;
        private GravityBody _gravity;
        private Mothership _ship;
        private float _age, _speed, _retry;
        private bool _tractor, _toBackpack;

        public bool IsTractored => _tractor;

        public static void GetTractored(List<MinedChunk> into)
        {
            into.Clear();
            foreach (var c in Live) if (c != null && c._tractor) into.Add(c);
        }

        /// <summary>Whether the ship's beam currently collects chunks (an unlock).</summary>
        public static bool ShipTractorActive => PlayerUpgrades.Instance == null || PlayerUpgrades.Instance.tractorBeamUnlocked;

        /// <summary>Spawn chunks for a batch of removed voxels (per block id), merged into a handful of lumps.</summary>
        public static void SpawnForRemoval(VoxelUniverse universe, Vector3 center, Dictionary<byte, int> removed, float spread, float scale = 1f, bool homing = false)
        {
            int total = 0;
            foreach (var kv in removed) total += kv.Value;
            if (total <= 0) return;
            int lumps = Mathf.Clamp(total / 10, 2, 14);

            foreach (var kv in removed)
            {
                var def = universe.GetDefinition(kv.Key);
                if (def.DropsNothing) continue;
                int amount = Mathf.RoundToInt(kv.Value * scale);
                if (amount <= 0) continue;
                int n = Mathf.Max(1, Mathf.RoundToInt(lumps * (kv.Value / (float)total)));
                int per = Mathf.Max(1, amount / n);
                int left = amount;
                for (int i = 0; i < n && left > 0; i++)
                {
                    int v = i == n - 1 ? left : Mathf.Min(per, left);
                    left -= v;
                    if (Live.Count >= MaxLive) { DirectDeposit(universe, def.DropItemId, v); continue; }
                    Spawn(universe, def, v, center + Random.insideUnitSphere * spread, homing);
                }
            }
        }

        /// <summary>Over the chunk budget: skip the physics object and bank the material straight away.</summary>
        private static void DirectDeposit(VoxelUniverse universe, string itemId, int voxels)
        {
            if (ShipTractorActive) { if (Mothership.Instance != null) Mothership.Instance.Cargo.AddFraction(itemId, voxels / (float)universe.VoxelsPerItem); }
            else Backpack.Instance?.TryStore(itemId, voxels, universe.VoxelsPerItem);
        }

        private static void Spawn(VoxelUniverse universe, BlockDefinition def, int voxels, Vector3 position, bool homing)
        {
            var go = new GameObject("Chunk " + def.DropItemId);
            go.transform.position = position;
            go.transform.rotation = Random.rotation;
            float size = Mathf.Clamp(0.28f * Mathf.Pow(voxels / 8f, 1f / 3f), 0.14f, 0.55f);
            go.AddComponent<MeshFilter>().sharedMesh = VoxelEffects.GetCubeMesh(def.sideTile, size);
            go.AddComponent<MeshRenderer>().sharedMaterial = universe.SharedMaterial;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = Vector3.one * size;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.3f;
            rb.linearVelocity = (Random.insideUnitSphere + Random.onUnitSphere).normalized * Random.Range(2f, 5f);
            rb.angularVelocity = Random.insideUnitSphere * 5f;
            go.AddComponent<GravityBody>();
            var chunk = go.AddComponent<MinedChunk>();
            chunk.itemId = def.DropItemId;
            chunk.voxels = voxels;
            chunk.homing = homing;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _col = GetComponent<Collider>();
            _gravity = GetComponent<GravityBody>();
            Live.Add(this);
        }

        private void OnDestroy() => Live.Remove(this);

        private void StartPull()
        {
            _rb.isKinematic = true;
            _col.isTrigger = true;
            if (_gravity != null) _gravity.enabled = false;
            _speed = 2f;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_ship == null) _ship = Mothership.Instance;
            var universe = VoxelUniverse.Instance;
            var pack = Backpack.Instance;

            if (!_tractor && !_toBackpack)
            {
                if (_age < freeTime) return;
                if (ShipTractorActive)
                {
                    if (_ship != null && (transform.position - _ship.CollectorWorld).sqrMagnitude < _ship.tractorRange * _ship.tractorRange)
                    { _tractor = true; StartPull(); }
                }
                else if (pack != null && !pack.IsFull && Time.time >= _retry &&
                         (homing || (transform.position - pack.IntakeWorld).sqrMagnitude < pack.pullRange * pack.pullRange))
                {
                    _toBackpack = true; StartPull();
                }
                if (_age > 180f) Destroy(gameObject);          // nobody came for it
                return;
            }

            if (_tractor)
            {
                Vector3 goal = _ship.CollectorWorld;
                _speed = Mathf.Min(_speed + 40f * Time.deltaTime, 60f);
                transform.position = Vector3.MoveTowards(transform.position, goal, _speed * Time.deltaTime);
                transform.Rotate(Vector3.one * (360f * Time.deltaTime), Space.Self);
                if ((transform.position - goal).sqrMagnitude < 1.4f)
                {
                    if (universe != null) _ship.Cargo.AddFraction(itemId, voxels / (float)universe.VoxelsPerItem);
                    Destroy(gameObject);
                }
                return;
            }

            // Backpack pull: accelerates harder the further away it is, so drone pickups arrive in a few seconds.
            if (pack == null) { Destroy(gameObject); return; }
            Vector3 intake = pack.IntakeWorld;
            float dist = Vector3.Distance(transform.position, intake);
            float maxSpeed = homing ? Mathf.Max(pack.pullSpeed, dist * 1.2f) : pack.pullSpeed;
            _speed = Mathf.Min(_speed + 30f * Time.deltaTime, maxSpeed);
            transform.position = Vector3.MoveTowards(transform.position, intake, _speed * Time.deltaTime);
            transform.Rotate(Vector3.one * (300f * Time.deltaTime), Space.Self);
            if ((transform.position - intake).sqrMagnitude < 0.5f)
            {
                if (universe != null && pack.TryStore(itemId, voxels, universe.VoxelsPerItem)) { Destroy(gameObject); return; }
                // Full: drop it back to the ground and try again later.
                _toBackpack = false;
                _rb.isKinematic = false; _col.isTrigger = false;
                if (_gravity != null) _gravity.enabled = true;
                _retry = Time.time + 5f;
            }
        }
    }
}
