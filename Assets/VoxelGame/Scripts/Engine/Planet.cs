using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// A planet in the scene: owns a VoxelVolume, converts between world metres and voxel cells, and pulls
    /// things toward its centre. Mesh sections are children, created by the universe as they get meshed.
    /// Planets do not rotate, so voxel axes equal world axes.
    /// </summary>
    public class Planet : MonoBehaviour
    {
        public PlanetDefinition def;
        public VoxelVolume Volume { get; private set; }
        public PlanetGenerator Generator { get; private set; }
        public float VoxelSize { get; private set; }

        internal sealed class Section
        {
            public GameObject go;
            public MeshFilter filter;
            public MeshCollider collider;
            public Mesh mesh;
            public bool colliderDirty;
        }

        internal Section[] sections;
        internal int pendingMeshes;
        internal bool meshQueued;
        internal long initialSolid;
        internal bool announcedMeshed;

        public Vector3 Center => _body != null && Application.isPlaying ? _body.position : transform.position;
        public float Radius => def.radius;
        public float Half => Volume.size * 0.5f;
        public float GravityRange => def.radius * 3f + 12f;
        public bool IsGenerated => Volume != null && Volume.IsGenerated;
        public int PendingMeshes => pendingMeshes;
        public bool IsMeshed => IsGenerated && meshQueued && pendingMeshes == 0;
        public float MinedFraction => initialSolid > 0 ? (float)(1.0 - Volume.SolidCount / (double)initialSolid) : 0f;
        /// <summary>Whether the body is a moon of another body (display only).</summary>
        public bool IsMoon => def.radius < 80f;
        public Bounds WorldBounds => new Bounds(Center, Vector3.one * (Volume.size * VoxelSize));

        /// <summary>World velocity of the body (moons orbit), so riders can be carried along.</summary>
        public Vector3 Velocity { get; private set; }

        private Rigidbody _body;
        private Planet _orbitParent;
        private Vector3 _orbitOffset, _orbitAxis;
        private float _orbitAngularSpeed, _orbitAngle;

        public void Setup(PlanetDefinition definition, PlanetGenerator generator, float voxelSize)
        {
            def = definition;
            Generator = generator;
            VoxelSize = voxelSize;
            Volume = new VoxelVolume(generator.SizeVoxels);
            sections = new Section[Volume.sections * Volume.sections * Volume.sections];
            transform.position = def.position;
            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one * voxelSize;
            _body = gameObject.AddComponent<Rigidbody>();
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            // Speculative CCD on the body lets fast small objects (glow sticks, debris) hit it instead of tunnelling.
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        }

        /// <summary>Make this body circle another at its current distance.</summary>
        public void SetOrbit(Planet parent, float periodMinutes, Vector3 axis)
        {
            if (parent == null || periodMinutes <= 0f) return;
            _orbitParent = parent;
            _orbitOffset = Center - parent.Center;
            _orbitAxis = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.up;
            _orbitAngularSpeed = 360f / (periodMinutes * 60f);
            _orbitAngle = 0f;
        }

        private void FixedUpdate()
        {
            if (_orbitParent == null) { Velocity = Vector3.zero; return; }
            _orbitAngle += _orbitAngularSpeed * Time.fixedDeltaTime;
            Vector3 target = _orbitParent.Center + Quaternion.AngleAxis(_orbitAngle, _orbitAxis) * _orbitOffset;
            Velocity = (target - _body.position) / Time.fixedDeltaTime;
            _body.MovePosition(target);
        }

        public Vector3 WorldToVoxelSpace(Vector3 world) => (world - Center) / VoxelSize + Vector3.one * Half;
        public Vector3Int WorldToVoxel(Vector3 world) => Vector3Int.FloorToInt(WorldToVoxelSpace(world));
        public Vector3 VoxelToWorld(Vector3Int voxel) => Center + ((Vector3)voxel - Vector3.one * Half) * VoxelSize;
        public Vector3 VoxelCenterToWorld(Vector3Int voxel) => VoxelToWorld(voxel) + Vector3.one * (VoxelSize * 0.5f);
        public Bounds VoxelBounds(Vector3Int voxel) => new Bounds(VoxelCenterToWorld(voxel), Vector3.one * VoxelSize);

        /// <summary>Gravity strength at a world position and the unit direction toward the core.</summary>
        public float GravityAt(Vector3 position, out Vector3 dirToCenter)
        {
            Vector3 d = Center - position;
            float dist = d.magnitude;
            if (dist > GravityRange || dist < 1e-4f) { dirToCenter = Vector3.zero; return 0f; }
            dirToCenter = d / dist;
            float r = Mathf.Max(dist, Radius);
            float g = def.gravity * Mathf.Min(1f, (Radius * Radius) / (r * r));
            if (dist < 2f) g *= dist * 0.5f; // fades out at the very core
            return g;
        }

        /// <summary>Radius of the surface in a direction from the centre (metres, generated terrain).</summary>
        public float SurfaceRadius(Vector3 dirFromCenter) => Radius + Generator.Height(dirFromCenter.normalized);

        /// <summary>A world-space point just above the generated surface in a direction.</summary>
        public Vector3 SurfacePoint(Vector3 dirFromCenter, float clearance = 1f)
        {
            dirFromCenter.Normalize();
            return Center + dirFromCenter * (SurfaceRadius(dirFromCenter) + clearance);
        }

        /// <summary>Pole beacons, volcano glow lights and the cosmetic ring. Called once the body is meshed.</summary>
        public void CreateLandmarks(VoxelUniverse universe)
        {
            CreatePoleBeacons(universe);
            foreach (var (dir, calderaRadius) in Generator.Volcanoes)
            {
                var go = new GameObject("Volcano Glow");
                go.transform.SetParent(transform, false);
                go.transform.position = SurfacePoint(dir, 2.5f);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point; light.color = new Color(1f, 0.45f, 0.1f);
                light.range = Mathf.Max(14f, calderaRadius * 2.5f); light.intensity = 5f;
                light.shadows = LightShadows.None;
            }
            if (def.hasRing) CreateRing();
        }

        private void CreateRing()
        {
            var shader = Shader.Find("VoxelGame/Ring");
            if (shader == null) return;
            var go = new GameObject("Ring");
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one / VoxelSize;      // metres inside the voxel-scaled body root
            go.transform.localRotation = Quaternion.Euler(def.ringTilt, def.seed % 360, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = RingBuilder.BuildAnnulus(Radius * def.ringInner, Radius * def.ringOuter);
            var r = go.AddComponent<MeshRenderer>();
            var mat = new Material(shader) { name = "Ring (runtime)" };
            mat.SetTexture("_MainTex", RingBuilder.BuildBandTexture(def.ringColor, def.seed));
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        /// <summary>Tall glowing towers at the north (blue) and south (red) poles so the player can orient themselves.</summary>
        public void CreatePoleBeacons(VoxelUniverse universe)
        {
            CreateBeacon(universe, Vector3.up, PaletteColor.Blue, new Color(0.4f, 0.6f, 1f), "North Pole");
            CreateBeacon(universe, Vector3.down, PaletteColor.Red, new Color(1f, 0.35f, 0.3f), "South Pole");
        }

        private void CreateBeacon(VoxelUniverse universe, Vector3 dir, PaletteColor color, Color lightColor, string name)
        {
            int tile = TextureAtlasGenerator.PaletteTile(universe.database, color);
            int white = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.White);
            var model = new VoxelModel(3, 48, 3);
            model.Fill(1, 0, 1, 1, 47, 1, tile);               // 12 m mast
            model.Fill(0, 44, 0, 2, 47, 2, white);             // head
            model.Fill(0, 0, 0, 2, 3, 2, tile);                // base
            var mesh = model.BuildMesh(0.25f, new Vector3(1.5f, 0f, 1.5f));

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one / VoxelSize;  // the body root is scaled to voxels; the beacon is in metres
            go.transform.position = SurfacePoint(dir, -0.5f);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = universe.EmissiveMaterial;

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 12.5f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.color = lightColor; light.range = 40f; light.intensity = 6f;
            light.shadows = LightShadows.None;
        }
    }
}
