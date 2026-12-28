using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// The player's home in space: a small rounded hull with an open deck (artificial gravity), a collector
    /// dish that receives cargo pods (and tractors chunks once that is unlocked), parked in orbit above the
    /// main planet. Designed in 1 m voxels (24 x 11 x 12) and meshed smooth; the layout numbers are metres.
    /// </summary>
    public class Mothership : MonoBehaviour
    {
        public static Mothership Instance { get; private set; }

        public float artificialGravity = 9.8f;
        public float orbitHeight = 26f;
        public float tractorRange = 160f;
        public Vector3 zoneMin = new Vector3(3f, 1.9f, 1.5f);
        public Vector3 zoneMax = new Vector3(20f, 7f, 10.5f);
        public Vector3 collectorLocal = new Vector3(12f, 10.6f, 6f);
        public Vector3 deckSpawnLocal = new Vector3(8f, 2.3f, 6f);

        public Inventory Cargo { get; private set; }
        public Planet CurrentPlanet { get; private set; }
        public int CurrentPlanetIndex { get; private set; } = -1;
        public Vector3 CollectorWorld => transform.TransformPoint(collectorLocal);
        public Vector3 DeckSpawnWorld => transform.TransformPoint(deckSpawnLocal);
        public Vector3 DeckForward => transform.right; // the ship's long axis is +X; the bridge is at the +X end

        private LineRenderer _beam;
        private readonly List<MinedChunk> _beamTargets = new List<MinedChunk>();
        private Rigidbody _body;
        private Vector3 _orbitOffset;

        /// <summary>World velocity (the ship follows the body it is parked above).</summary>
        public Vector3 Velocity { get; private set; }

        private void Awake()
        {
            Instance = this;
            Cargo = GetComponent<Inventory>();
            if (Cargo == null) Cargo = gameObject.AddComponent<Inventory>();
            _body = GetComponent<Rigidbody>();
            if (_body == null) _body = gameObject.AddComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        private void FixedUpdate()
        {
            if (CurrentPlanet == null) { Velocity = Vector3.zero; return; }
            Vector3 target = CurrentPlanet.Center + _orbitOffset;
            Velocity = (target - _body.position) / Time.fixedDeltaTime;
            _body.MovePosition(target);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        public bool IsInGravityZone(Vector3 world)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            return l.x >= zoneMin.x && l.x <= zoneMax.x && l.y >= zoneMin.y && l.y <= zoneMax.y && l.z >= zoneMin.z && l.z <= zoneMax.z;
        }

        /// <summary>Park above a planet's north pole. Anything aboard (the player) is moved by the same offset.</summary>
        public void MoveToOrbit(Planet planet, int index, params Transform[] alsoMove)
        {
            _orbitOffset = Vector3.up * (planet.Radius + planet.def.terrainAmplitude + orbitHeight);
            Vector3 target = planet.Center + _orbitOffset;
            Vector3 delta = target - transform.position;
            transform.position = target;
            if (_body != null) _body.position = target;
            CurrentPlanet = planet;
            CurrentPlanetIndex = index;
            foreach (var t in alsoMove)
            {
                if (t == null) continue;
                var rb = t.GetComponent<Rigidbody>();
                if (rb != null) { rb.position += delta; rb.linearVelocity = Vector3.zero; }
                t.position += delta;
            }
        }

        // ------------------------------------------------------------------ building

        public void Build(VoxelUniverse universe)
        {
            var db = universe.database;
            int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
            int light = TextureAtlasGenerator.PaletteTile(db, PaletteColor.LightGrey);
            int white = TextureAtlasGenerator.PaletteTile(db, PaletteColor.White);
            int blue = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Blue);
            int orange = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Orange);
            int yellow = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Yellow);

            var hull = new VoxelModel(24, 12, 12);
            var glow = new VoxelModel(24, 12, 12);

            hull.Fill(0, 4, 5, 23, 5, 6, dark);                 // spine
            hull.Fill(3, 0, 2, 20, 1, 9, light);                // deck plate (stand on y = 2)
            hull.Fill(3, 2, 1, 20, 2, 1, dark);                 // low rails
            hull.Fill(3, 2, 10, 20, 2, 10, dark);
            for (int x = 4; x <= 20; x += 4)                    // hoops
            {
                hull.Fill(x, 2, 1, x, 7, 1, dark);
                hull.Fill(x, 2, 10, x, 7, 10, dark);
                hull.Fill(x, 7, 1, x, 7, 10, dark);
                glow.Fill(x, 6, 2, x, 6, 2, yellow);             // hoop lamps
                glow.Fill(x, 6, 9, x, 6, 9, yellow);
            }
            hull.Fill(4, 7, 5, 20, 7, 6, dark);                 // roof beam
            hull.Fill(20, 0, 3, 23, 6, 8, light);               // bridge
            glow.Fill(23, 3, 4, 23, 4, 7, blue);                // bridge windows
            hull.Fill(0, 2, 2, 2, 6, 4, dark);                  // engines
            hull.Fill(0, 2, 7, 2, 6, 9, dark);
            glow.Fill(0, 3, 2, 0, 5, 4, orange);
            glow.Fill(0, 3, 7, 0, 5, 9, orange);
            hull.Fill(11, 7, 5, 12, 9, 6, dark);                // collector mast
            hull.Fill(9, 9, 3, 14, 9, 8, light);                // dish
            hull.Fill(10, 10, 4, 13, 10, 7, light);
            glow.Fill(11, 11, 5, 12, 11, 6, white);             // emitter
            hull.Fill(6, 2, 3, 7, 3, 4, light);                 // cargo crates on deck
            hull.Fill(16, 2, 7, 17, 3, 8, light);

            // Meshed smooth at 0.5 m resolution (x2 upscale of the 1 m design).
            var hullMesh = hull.BuildSmoothMesh(1f, Vector3.zero, 2, 0.7f);
            var hullGo = MakePart("Hull", hullMesh, universe.SharedMaterial, true);
            var glowGo = MakePart("Glow", glow.BuildSmoothMesh(1f, Vector3.zero, 2, 0.5f), universe.EmissiveMaterial, false);
            glowGo.transform.localPosition = new Vector3(-0.002f, -0.002f, -0.002f);
            hullGo.transform.localPosition = Vector3.zero;

            for (int x = 4; x <= 20; x += 4)
            {
                AddPointLight(new Vector3(x, 6.2f, 2.4f), 3f, 12f, new Color(1f, 0.9f, 0.72f));
                AddPointLight(new Vector3(x, 6.2f, 9.6f), 3f, 12f, new Color(1f, 0.9f, 0.72f));
            }
            AddSpotLight(new Vector3(9f, 8.6f, 6f), 9f, 24f, 110f, new Color(0.95f, 0.98f, 1f));
            AddSpotLight(new Vector3(15f, 8.6f, 6f), 9f, 24f, 110f, new Color(0.95f, 0.98f, 1f));
            AddPointLight(new Vector3(22f, 4f, 6f), 4f, 12f, new Color(0.6f, 0.8f, 1f));
            AddPointLight(new Vector3(-1f, 4f, 3f), 5f, 10f, new Color(1f, 0.55f, 0.2f));
            AddPointLight(new Vector3(-1f, 4f, 9f), 5f, 10f, new Color(1f, 0.55f, 0.2f));
            AddPointLight(new Vector3(12f, 11.2f, 6f), 4f, 12f, new Color(0.7f, 0.9f, 1f));

            _beam = new GameObject("TractorBeam").AddComponent<LineRenderer>();
            _beam.transform.SetParent(transform, false);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            var beamColor = new Color(0.4f, 0.85f, 1f, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", beamColor); else mat.color = beamColor;
            _beam.material = mat;
            _beam.widthMultiplier = 0.06f;
            _beam.positionCount = 2;
            _beam.useWorldSpace = true;
            _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beam.enabled = false;
        }

        private Light AddPointLight(Vector3 local, float intensity, float range, Color color)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.transform.localPosition = local;
            l.type = LightType.Point; l.intensity = intensity; l.range = range; l.color = color;
            l.shadows = LightShadows.None;
            return l;
        }

        private Light AddSpotLight(Vector3 local, float intensity, float range, float angle, Color color)
        {
            var l = AddPointLight(local, intensity, range, color);
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.6f;
            l.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.6f;
            return l;
        }

        private GameObject MakePart(string name, Mesh mesh, Material material, bool collide)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        /// <summary>What the beam idles on when nothing is in flight (the player).</summary>
        public Transform lockTarget;

        private void LateUpdate()
        {
            if (_beam == null) return;
            MinedChunk.GetTractored(_beamTargets);
            if (_beamTargets.Count > 0)
            {
                Vector3 centroid = Vector3.zero;
                foreach (var c in _beamTargets) centroid += c.transform.position;
                centroid /= _beamTargets.Count;
                _beam.enabled = true;
                _beam.widthMultiplier = 0.08f;
                _beam.SetPosition(0, CollectorWorld);
                _beam.SetPosition(1, centroid);
                return;
            }
            var pods = CargoPod.All;
            if (pods.Count > 0)
            {
                CargoPod nearest = null; float best = float.MaxValue;
                foreach (var p in pods) { float d = (p.transform.position - CollectorWorld).sqrMagnitude; if (d < best) { best = d; nearest = p; } }
                if (nearest != null && best < tractorRange * tractorRange)
                {
                    _beam.enabled = true;
                    _beam.widthMultiplier = 0.05f;
                    _beam.SetPosition(0, CollectorWorld);
                    _beam.SetPosition(1, nearest.transform.position);
                    return;
                }
            }
            if (lockTarget != null && !IsInGravityZone(lockTarget.position) &&
                (lockTarget.position - CollectorWorld).sqrMagnitude < tractorRange * tractorRange)
            {
                _beam.enabled = true;
                _beam.widthMultiplier = 0.02f;
                _beam.SetPosition(0, CollectorWorld);
                _beam.SetPosition(1, lockTarget.position + lockTarget.up * 2.6f);
                return;
            }
            _beam.enabled = false;
        }
    }
}
