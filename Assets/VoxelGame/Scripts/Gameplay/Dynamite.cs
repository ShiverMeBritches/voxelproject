using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// A thrown stick of dynamite or a fired rocket. Falls toward planets; on detonation it blasts a sphere out
    /// of whatever planet it touches, sends a share of the material to the mothership, and shoves rigidbodies.
    /// </summary>
    public class Dynamite : MonoBehaviour
    {
        public ExplosiveDefinition definition;
        public float fuse;
        public bool detonateOnImpact;

        public static event System.Action<Vector3, float> Exploded;

        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();
        private static readonly List<Dynamite> Live = new List<Dynamite>();

        private Transform _visual;
        private bool _done;
        private float _armTime;

        public static Mesh GetMesh(VoxelUniverse universe, ExplosiveDefinition def)
        {
            if (MeshCache.TryGetValue(def.name, out var mesh) && mesh != null) return mesh;
            int fuseTile = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.Black);
            int ropeTile = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.Rope);
            var model = new VoxelModel(3, 9, 3);
            model.Fill(0, 0, 0, 2, 6, 2, def.bodyTile);
            model.Fill(0, 2, 0, 2, 2, 2, ropeTile);
            model.Fill(0, 5, 0, 2, 5, 2, ropeTile);
            model.Set(1, 7, 1, fuseTile);
            model.Set(1, 8, 1, fuseTile);
            mesh = model.BuildSmoothMesh(0.07f, new Vector3(1.5f, 3.5f, 1.5f), 2, 0.7f);
            MeshCache[def.name] = mesh;
            return mesh;
        }

        public static Dynamite Spawn(VoxelUniverse universe, ExplosiveDefinition def, Vector3 position, Vector3 velocity, bool rocket = false)
        {
            var go = new GameObject(def.name);
            go.transform.position = position;
            go.transform.rotation = rocket ? Quaternion.LookRotation(velocity.normalized) : Random.rotation;

            var visual = new GameObject("Visual");
            visual.transform.SetParent(go.transform, false);
            if (rocket) visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            visual.AddComponent<MeshFilter>().sharedMesh = GetMesh(universe, def);
            visual.AddComponent<MeshRenderer>().sharedMaterial = universe.SharedMaterial;

            var bc = go.AddComponent<BoxCollider>();
            bc.size = rocket ? new Vector3(0.21f, 0.21f, 0.63f) : new Vector3(0.21f, 0.63f, 0.21f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1f;
            rb.useGravity = false;
            rb.linearDamping = rocket ? 0f : 0.1f;
            rb.linearVelocity = velocity;
            rb.angularVelocity = rocket ? Vector3.zero : Random.insideUnitSphere * 6f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            if (!rocket) go.AddComponent<GravityBody>();

            var d = go.AddComponent<Dynamite>();
            d.definition = def;
            d.fuse = def.fuseSeconds;
            d.detonateOnImpact = rocket;
            d._visual = visual.transform;
            d._armTime = Time.time + 0.05f;
            if (rocket)
            {
                var trail = new GameObject("Trail").AddComponent<Light>();
                trail.transform.SetParent(go.transform, false);
                trail.type = LightType.Point; trail.color = new Color(1f, 0.6f, 0.3f); trail.range = 4f; trail.intensity = 2f;
            }
            return d;
        }

        private void OnEnable() => Live.Add(this);
        private void OnDisable() => Live.Remove(this);

        private void OnCollisionEnter(Collision collision)
        {
            if (detonateOnImpact && Time.time >= _armTime) Detonate();
        }

        private void Update()
        {
            if (_done) return;
            fuse -= Time.deltaTime;
            if (!detonateOnImpact && _visual != null)
            {
                float rate = Mathf.Lerp(14f, 4f, Mathf.Clamp01(fuse / Mathf.Max(0.01f, definition.fuseSeconds)));
                _visual.localScale = Vector3.one * (1f + 0.12f * Mathf.Max(0f, Mathf.Sin(Time.time * rate)));
            }
            if (fuse <= 0f) Detonate();
        }

        public void Detonate()
        {
            if (_done) return;
            _done = true;
            var universe = VoxelUniverse.Instance;
            Vector3 center = transform.position;
            float radius = definition.radius;

            if (universe != null)
            {
                var destroyed = universe.Explode(center, radius, definition.power);
                var counts = new Dictionary<byte, int>();
                foreach (var (planet, pos, id) in destroyed) counts[id] = counts.TryGetValue(id, out var n) ? n + 1 : 1;
                if (counts.Count > 0)
                {
                    MinedChunk.SpawnForRemoval(universe, center, counts, radius * 0.5f, definition.dropChance);
                    VoxelEffects.SpawnDebrisFor(universe, center, counts, radius * 0.4f, radius * 2.2f);
                }
                VoxelEffects.SpawnFireBurst(universe, center, radius);
                float g = universe.GravityAt(center, out var down, out _);
                AtmosphereFX.Instance?.PuffFromGround(universe, center, g > 0f ? -down : Vector3.up, Mathf.RoundToInt(radius * 25f), radius * 1.2f, radius * 0.8f);
            }
            VoxelEffects.SpawnFlash(center, radius);

            foreach (var hit in Physics.OverlapSphere(center, radius * 1.5f))
            {
                var rb = hit.attachedRigidbody;
                if (rb != null && !rb.isKinematic && rb.gameObject != gameObject) rb.AddExplosionForce(definition.power * 150f, center, radius * 1.5f, 1f);
            }
            foreach (var other in Live)
            {
                if (other == this || other._done) continue;
                if (Vector3.Distance(other.transform.position, center) <= radius * 1.5f)
                    other.fuse = Mathf.Min(other.fuse, Random.Range(0.1f, 0.4f));
            }

            Exploded?.Invoke(center, radius);
            Destroy(gameObject);
        }
    }
}
