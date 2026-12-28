using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// The jettisoned backpack load: one rounded, strapped crate with a beacon. It is thrown like a real object
    /// (physics arc, tumbling), then planet gravity lets go of it over a second or so and it drifts off to the
    /// mothership's collector, spinning the whole way. A guided pod, so it ignores terrain once it is gliding.
    /// </summary>
    public class CargoPod : MonoBehaviour
    {
        [Tooltip("Seconds of ordinary falling before gravity starts to release the pod.")]
        public float freeFallSeconds = 1.1f;
        [Tooltip("Seconds over which gravity fades to nothing.")]
        public float releaseSeconds = 1.2f;
        public float cruiseSpeed = 9f;

        private static readonly List<CargoPod> Live = new List<CargoPod>();
        private static Mesh _mesh, _glowMesh;

        private Mothership _ship;
        private List<(string id, float items)> _contents;
        private float _age, _speed;
        private Rigidbody _rb;
        private GravityBody _gravity;
        private Collider _col;
        private Light _light;
        private LineRenderer _trail;
        private Vector3 _spin;
        private bool _gliding;
        private readonly Queue<Vector3> _trailPoints = new Queue<Vector3>();

        public static IReadOnlyList<CargoPod> All => Live;

        private static void BuildMeshes(VoxelUniverse universe)
        {
            if (_mesh != null) return;
            var db = universe.database;
            int grey = TextureAtlasGenerator.PaletteTile(db, PaletteColor.LightGrey);
            int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
            int orange = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Orange);
            int cyan = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Cyan);
            // 14 voxels at 5 cm = 0.7 m crate: body, two straps, corner bumpers, a handle and a beacon dome.
            var m = new VoxelModel(14, 14, 14);
            m.Fill(1, 1, 1, 12, 12, 12, grey);                       // body
            m.Fill(0, 3, 0, 13, 4, 13, orange);                      // lower strap
            m.Fill(0, 9, 0, 13, 10, 13, orange);                     // upper strap
            m.Fill(3, 0, 3, 10, 0, 10, dark);                        // base plate
            m.Fill(5, 13, 5, 8, 13, 8, dark);                        // handle
            foreach (var c in new[] { (0, 0), (0, 11), (11, 0), (11, 11) })
                m.Fill(c.Item1, 0, c.Item2, c.Item1 + 2, 13, c.Item2 + 2, dark);   // corner bumpers
            _mesh = SmoothModelMesher.Build(m, 0.05f, new Vector3(7f, 7f, 7f), 0.85f);
            var g = new VoxelModel(14, 16, 14);
            g.Fill(5, 13, 5, 8, 15, 8, cyan);                        // beacon
            g.Fill(1, 6, 13, 12, 7, 13, cyan); g.Fill(1, 6, 0, 12, 7, 0, cyan);   // light strips front/back
            _glowMesh = SmoothModelMesher.Build(g, 0.05f, new Vector3(7f, 7f, 7f), 0.6f);
        }

        /// <summary>Throw a pod from a hand position with a velocity; it tumbles, then glides to the ship.</summary>
        public static CargoPod Throw(VoxelUniverse universe, Mothership ship, Vector3 position, Vector3 velocity, List<(string, float)> contents)
        {
            BuildMeshes(universe);
            var go = new GameObject("Cargo Pod");
            go.transform.position = position;
            go.transform.rotation = Random.rotation;
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = universe.SharedMaterial;
            var glow = new GameObject("Glow");
            glow.transform.SetParent(go.transform, false);
            glow.AddComponent<MeshFilter>().sharedMesh = _glowMesh;
            glow.AddComponent<MeshRenderer>().sharedMaterial = universe.EmissiveMaterial;

            var col = go.AddComponent<BoxCollider>();
            col.size = Vector3.one * 0.68f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 6f;
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere.normalized * 4f;
            rb.linearDamping = 0f;
            rb.angularDamping = 0.05f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var gravity = go.AddComponent<GravityBody>();

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.color = new Color(0.4f, 0.9f, 1f); light.range = 7f; light.intensity = 3f; light.shadows = LightShadows.None;

            var trail = go.AddComponent<LineRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            var c = new Color(0.4f, 0.85f, 1f, 0.6f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c); else mat.color = c;
            trail.material = mat; trail.widthMultiplier = 0.06f; trail.positionCount = 0; trail.useWorldSpace = true;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var pod = go.AddComponent<CargoPod>();
            pod._ship = ship; pod._contents = contents; pod._rb = rb; pod._gravity = gravity; pod._col = col; pod._light = light; pod._trail = trail;
            return pod;
        }

        private void OnEnable() => Live.Add(this);
        private void OnDisable() => Live.Remove(this);

        private void Update()
        {
            _age += Time.deltaTime;
            if (_ship == null) { Destroy(gameObject); return; }
            float dt = Time.deltaTime;

            if (!_gliding)
            {
                // Phase 1: a real throw. Phase 2: gravity lets go, the tumble carries on, and it starts to drift.
                float t = Mathf.Clamp01((_age - freeFallSeconds) / releaseSeconds);
                _gravity.scale = 1f - t;
                if (t >= 1f)
                {
                    _gliding = true;
                    _spin = _rb.angularVelocity.sqrMagnitude > 0.5f ? _rb.angularVelocity * Mathf.Rad2Deg : new Vector3(40f, 70f, 25f);
                    _speed = _rb.linearVelocity.magnitude * 0.5f;
                    _rb.isKinematic = true;
                    _col.enabled = false;
                    _gravity.enabled = false;
                }
            }
            else
            {
                Vector3 goal = _ship.CollectorWorld;
                _speed = Mathf.Min(_speed + 4f * dt, cruiseSpeed);
                transform.position = Vector3.MoveTowards(transform.position, goal, _speed * dt) + _ship.Velocity * dt;
                transform.Rotate(_spin * dt, Space.World);
                if ((transform.position - goal).sqrMagnitude < 1.5f) { Deliver(); return; }
            }

            if (_trailPoints.Count == 0 || (_trailPoints.Peek() - transform.position).sqrMagnitude > 0.2f)
            {
                _trailPoints.Enqueue(transform.position);
                while (_trailPoints.Count > 16) _trailPoints.Dequeue();
                _trail.positionCount = _trailPoints.Count;
                int i = 0; foreach (var p in _trailPoints) _trail.SetPosition(i++, p);
            }
            _light.intensity = 2.5f + Mathf.Sin(Time.time * 6f) * 0.8f;
        }

        private void Deliver()
        {
            foreach (var (id, items) in _contents) _ship.Cargo.AddFraction(id, items);
            VoxelEffects.SpawnFlash(transform.position, 1.5f, 8f, 0.25f);
            Destroy(gameObject);
        }
    }
}
