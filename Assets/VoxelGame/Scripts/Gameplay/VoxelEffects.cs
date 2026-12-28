using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>Debris, embers, flashes and tracers. Everything is a voxel cube or a light; debris feels planet gravity.</summary>
    public static class VoxelEffects
    {
        private static readonly Dictionary<int, Mesh> CubeMeshes = new Dictionary<int, Mesh>();
        private static readonly Queue<GameObject> LiveDebris = new Queue<GameObject>();
        public static int MaxDebris = 350;

        public static Mesh GetCubeMesh(int tile, float size = 0.15f)
        {
            int key = tile * 100000 + Mathf.RoundToInt(size * 10000f);
            if (!CubeMeshes.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = VoxelModel.CubeMesh(tile, size);
                CubeMeshes[key] = mesh;
            }
            return mesh;
        }

        private static void Track(GameObject go)
        {
            LiveDebris.Enqueue(go);
            while (LiveDebris.Count > MaxDebris)
            {
                var old = LiveDebris.Dequeue();
                if (old != null) Object.Destroy(old);
            }
        }

        /// <summary>Physics fragments for a removal: count scales with the voxels destroyed, textured by what broke.</summary>
        public static void SpawnDebrisFor(VoxelUniverse universe, Vector3 center, Dictionary<byte, int> removed, float spread, float speed)
        {
            int total = 0;
            foreach (var kv in removed) total += kv.Value;
            if (total <= 0) return;
            int count = Mathf.Clamp(total / 6, 4, 45);
            var ids = new List<byte>(removed.Keys);
            var weights = new List<int>(removed.Values);
            for (int i = 0; i < count; i++)
            {
                int pick = Random.Range(0, total), acc = 0; byte id = ids[0];
                for (int k = 0; k < ids.Count; k++) { acc += weights[k]; if (pick < acc) { id = ids[k]; break; } }
                SpawnDebrisCube(universe, center + Random.insideUnitSphere * spread, universe.GetDefinition(id).sideTile, Random.Range(0.07f, 0.26f), speed);
            }
        }

        public static void SpawnDebris(VoxelUniverse universe, Vector3 center, int tile, int count, float speed = 3f)
        {
            for (int i = 0; i < count; i++)
                SpawnDebrisCube(universe, center + Random.insideUnitSphere * 0.3f, tile, Random.Range(0.07f, 0.2f), speed);
        }

        private static void SpawnDebrisCube(VoxelUniverse universe, Vector3 position, int tile, float size, float speed)
        {
            var go = new GameObject("Debris");
            go.transform.position = position;
            go.transform.rotation = Random.rotation;
            go.AddComponent<MeshFilter>().sharedMesh = GetCubeMesh(tile, size);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = universe.SharedMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = Vector3.one * size;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.linearVelocity = (Random.insideUnitSphere + Random.onUnitSphere * 0.5f).normalized * speed * Random.Range(0.5f, 1.4f);
            rb.angularVelocity = Random.insideUnitSphere * 9f;
            go.AddComponent<GravityBody>();
            go.AddComponent<Debris>().lifetime = Random.Range(5f, 9f);
            Track(go);
        }

        /// <summary>Glowing embers thrown out by an explosion.</summary>
        public static void SpawnFireBurst(VoxelUniverse universe, Vector3 center, float radius)
        {
            if (universe == null) return;
            int hot = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.Orange);
            int yellow = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.Yellow);
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 8f), 10, 40);
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Ember");
                go.transform.position = center + Random.insideUnitSphere * 0.4f;
                go.transform.rotation = Random.rotation;
                float size = Random.Range(0.06f, 0.16f);
                go.AddComponent<MeshFilter>().sharedMesh = GetCubeMesh(i % 2 == 0 ? hot : yellow, size);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = universe.EmissiveMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.05f;
                rb.linearDamping = 0.4f;
                rb.linearVelocity = Random.onUnitSphere * radius * Random.Range(1.5f, 3.5f);
                go.AddComponent<GravityBody>().scale = 0.5f;
                go.AddComponent<Debris>().lifetime = Random.Range(0.5f, 1.2f);
                Track(go);
            }
        }

        public static void SpawnFlash(Vector3 position, float radius, float intensity = 40f, float duration = 0.5f)
        {
            var go = new GameObject("Flash");
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.75f, 0.4f);
            light.range = radius * 4f;
            light.intensity = intensity;
            go.AddComponent<FadingLight>().duration = duration;
        }

        public static void SpawnTracer(Vector3 from, Vector3 to, Color color, float width = 0.012f, float life = 0.05f)
        {
            var go = new GameObject("Tracer");
            var lr = go.AddComponent<LineRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color); else mat.color = color;
            lr.material = mat;
            lr.positionCount = 2;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
            lr.widthMultiplier = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.startColor = lr.endColor = color;
            go.AddComponent<Debris>().lifetime = life;
        }

        public class Debris : MonoBehaviour
        {
            public float lifetime = 1.5f;
            private float _age;
            private Vector3 _scale;

            private void Start() => _scale = transform.localScale;

            private void Update()
            {
                _age += Time.deltaTime;
                float t = _age / lifetime;
                if (t >= 1f) { Destroy(gameObject); return; }
                if (t > 0.75f) transform.localScale = _scale * Mathf.Lerp(1f, 0f, (t - 0.75f) / 0.25f);
            }
        }

        public class FadingLight : MonoBehaviour
        {
            public float duration = 0.5f;
            private float _age;
            private Light _light;
            private float _intensity;

            private void Start() { _light = GetComponent<Light>(); _intensity = _light.intensity; }

            private void Update()
            {
                _age += Time.deltaTime;
                float t = _age / duration;
                if (t >= 1f) { Destroy(gameObject); return; }
                if (_light != null) _light.intensity = _intensity * (1f - t) * (1f - t);
            }
        }
    }
}
