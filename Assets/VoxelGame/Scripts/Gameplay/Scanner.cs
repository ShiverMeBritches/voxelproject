using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Ore scanner (V). A pulse expands from the player through the ground; every ore vein it crosses within
    /// scanRadius and scanDepth lights up as an X-ray wireframe, colour-coded by ore, along with the rock and
    /// soil right around the player. scanDepth is the knob for later unlocks (start it at a couple of metres).
    /// </summary>
    public class Scanner : MonoBehaviour
    {
        [Tooltip("How far around the player the pulse reaches (metres).")]
        public float scanRadius = 30f;
        [Tooltip("How far below the surface ore is revealed (metres). Lower this for the first unlock tier.")]
        public float scanDepth = 999f;
        [Tooltip("Within this distance plain rock and soil are drawn too.")]
        public float rockRadius = 3f;
        [Tooltip("How fast the pulse front travels (m/s).")]
        public float waveSpeed = 10f;
        public float displaySeconds = 30f;
        public int maxCubes = 40000;

        public bool IsScanning { get; private set; }
        public float Remaining { get; private set; }
        public Planet LastBody { get; private set; }
        public int LastCubeCount { get; private set; }
        public float WaveRadius { get; private set; }
        public bool WaveActive => _wave != null;
        public readonly List<(string name, Color color)> Legend = new List<(string, Color)>();

        /// <summary>One ore cluster found by the last scan (position in body voxel units, relative to the body centre).</summary>
        public class Vein
        {
            public string name;
            public Color color;
            public Vector3 localPos;
            public int voxels;
            public float distFromOrigin;    // metres from where the scan was fired
        }
        public readonly List<Vein> Veins = new List<Vein>();
        private List<Vein> _veinResult;

        public Vector3 VeinWorld(Vein v) => LastBody != null ? LastBody.transform.TransformPoint(v.localPos) : v.localPos;
        /// <summary>True once the pulse front has passed the vein.</summary>
        public bool VeinRevealed(Vein v) => _wave == null || WaveRadius >= v.distFromOrigin;

        private Material _material, _waveMaterial;
        private GameObject _overlay, _wave;
        private Mesh _mesh;
        private List<Vector3> _verts;
        private List<Vector2> _uvs, _dists;
        private List<int> _tris;
        private List<Color32> _colors;
        private List<(string, Color)> _legendResult;
        private int _cubes;
        private volatile bool _resultReady;
        private Vector3 _waveOriginLocal;
        private float _waveStart;
        private Planet _waveBody;

        private void Awake()
        {
            var shader = Shader.Find("VoxelGame/XRay");
            _material = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Unlit"));
            var waveShader = Shader.Find("VoxelGame/ScanWave");
            _waveMaterial = new Material(waveShader != null ? waveShader : Shader.Find("Universal Render Pipeline/Unlit"));
        }

        private void Update()
        {
            if (GameInput.ScanPressed && !IsScanning && Cursor.lockState == CursorLockMode.Locked) StartScan();

            if (_resultReady)
            {
                _resultReady = false;
                ApplyResult();
            }

            if (_wave != null)
            {
                WaveRadius = (Time.time - _waveStart) * waveSpeed;
                float maxR = scanRadius * 1.08f;
                _wave.transform.localScale = Vector3.one * (Mathf.Min(WaveRadius, maxR) * 2f / _waveBody.VoxelSize);
                float fade = Mathf.Clamp01((maxR + 6f - WaveRadius) / 6f);
                if (_waveMaterial.HasProperty("_Alpha")) _waveMaterial.SetFloat("_Alpha", fade);
                if (fade <= 0f) { Destroy(_wave); _wave = null; }
                if (_material.HasProperty("_WaveRadius")) _material.SetFloat("_WaveRadius", WaveRadius / _waveBody.VoxelSize);
            }

            if (_overlay != null)
            {
                Remaining -= Time.deltaTime;
                if (Remaining <= 0f) { Destroy(_overlay); _overlay = null; Legend.Clear(); Veins.Clear(); }
                else if (_material.HasProperty("_Alpha")) _material.SetFloat("_Alpha", Mathf.Clamp01(Remaining / 6f));
            }
        }

        public void StartScan()
        {
            var universe = VoxelUniverse.Instance;
            if (universe == null) return;
            var body = universe.NearestPlanet(transform.position);
            if (body == null || !body.IsGenerated) return;
            if (_overlay != null) { Destroy(_overlay); _overlay = null; }
            if (_wave != null) { Destroy(_wave); _wave = null; }

            IsScanning = true;
            LastBody = body;
            var vol = body.Volume;
            var gen = body.Generator;
            var db = universe.database;
            Vector3 center = body.WorldToVoxelSpace(transform.position);
            float radiusVox = scanRadius / body.VoxelSize;
            float rockVox = rockRadius / body.VoxelSize;
            float rV = body.Radius / body.VoxelSize;
            float depthVox = scanDepth / body.VoxelSize;
            float half = body.Half;
            float maxOreVox = (gen.MaxOreDepth + 2f) / body.VoxelSize;

            // The pulse starts right away; the overlay reveals itself behind the front once the thread is done.
            StartWave(body, center);

            var isOre = new bool[db.blocks.Count];
            foreach (var id in gen.OreIds) isOre[id] = true;
            var colors = new Color32[db.blocks.Count];
            for (int i = 0; i < colors.Length; i++)
            {
                var b = db.blocks[i];
                Color c = isOre[i] && b.accentColor.a > 0f ? b.accentColor : b.sideColor;
                c.a = isOre[i] ? 0.85f : 0.12f;      // plain ground stays faint so it never washes out the view
                colors[i] = c;
            }
            int maxCubesLocal = maxCubes;

            var thread = new Thread(() =>
            {
                var verts = new List<Vector3>(1 << 16);
                var uvs = new List<Vector2>(1 << 16);
                var dists = new List<Vector2>(1 << 16);
                var tris = new List<int>(1 << 16);
                var cols = new List<Color32>(1 << 16);
                var seen = new HashSet<byte>();
                var clusters = new List<(byte id, Vector3 sum, int n, Vector3 centroid)>();
                float mergeVox = 4f / body.VoxelSize;
                int cubes = 0;
                const int S = VoxelVolume.SectionSize;
                int n = vol.sections;
                int s0 = Mathf.Max(0, (int)((center.x - radiusVox) / S)), s1 = Mathf.Min(n - 1, (int)((center.x + radiusVox) / S));
                int t0 = Mathf.Max(0, (int)((center.y - radiusVox) / S)), t1 = Mathf.Min(n - 1, (int)((center.y + radiusVox) / S));
                int u0 = Mathf.Max(0, (int)((center.z - radiusVox) / S)), u1 = Mathf.Min(n - 1, (int)((center.z + radiusVox) / S));

                // Pass 0: ore across the whole scan radius. Pass 1: plain rock and soil close to the player.
                for (int pass = 0; pass < 2 && cubes < maxCubesLocal; pass++)
                for (int sy = t0; sy <= t1 && cubes < maxCubesLocal; sy++)
                for (int sz = u0; sz <= u1 && cubes < maxCubesLocal; sz++)
                for (int sx = s0; sx <= s1 && cubes < maxCubesLocal; sx++)
                {
                    float scx = sx * S + S * 0.5f - half, scy = sy * S + S * 0.5f - half, scz = sz * S + S * 0.5f - half;
                    if (pass == 1)
                    {
                        float ddx = sx * S + S * 0.5f - center.x, ddy = sy * S + S * 0.5f - center.y, ddz = sz * S + S * 0.5f - center.z;
                        if (ddx * ddx + ddy * ddy + ddz * ddz > (rockVox + S) * (rockVox + S)) continue;
                    }
                    int index = vol.SectionIndex(sx, sy, sz);
                    byte[] data = vol.SectionData(index);
                    if (data == null)
                    {
                        if (vol.UniformValue(index) == 0) continue;
                        float sd = Mathf.Sqrt(scx * scx + scy * scy + scz * scz);
                        if (sd < rV - maxOreVox - S) continue;      // too deep for any ore
                        if (pass == 1) continue;                        // uniform rock has no surface to draw
                        data = gen.BuildSection(sx, sy, sz);
                    }
                    for (int y = 0; y < S && cubes < maxCubesLocal; y++)
                    for (int z = 0; z < S; z++)
                    for (int x = 0; x < S; x++)
                    {
                        int li = (y * S + z) * S + x;
                        byte id = data[li];
                        if (id == 0) continue;
                        bool ore = isOre[id];
                        if (ore != (pass == 0)) continue;
                        int gx = sx * S + x, gy = sy * S + y, gz = sz * S + z;
                        float dx = gx + 0.5f - center.x, dy = gy + 0.5f - center.y, dz = gz + 0.5f - center.z;
                        float d2 = dx * dx + dy * dy + dz * dz;
                        if (ore ? d2 > radiusVox * radiusVox : d2 > rockVox * rockVox) continue;
                        bool interior =
                            x > 0 && data[li - 1] == id && x < S - 1 && data[li + 1] == id &&
                            z > 0 && data[li - S] == id && z < S - 1 && data[li + S] == id &&
                            y > 0 && data[li - S * S] == id && y < S - 1 && data[li + S * S] == id;
                        if (interior) continue;
                        if (ore && depthVox < 1e6f)
                        {
                            float px = gx + 0.5f - half, py = gy + 0.5f - half, pz = gz + 0.5f - half;
                            float dist = Mathf.Sqrt(px * px + py * py + pz * pz);
                            float depth = rV + gen.Height(new Vector3(px, py, pz) / Mathf.Max(dist, 1e-3f)) / body.VoxelSize - dist;
                            if (depth > depthVox) continue;
                        }
                        seen.Add(id);
                        AddCube(verts, uvs, dists, tris, cols, gx - half, gy - half, gz - half, colors[id], Mathf.Sqrt(d2));
                        cubes++;
                        if (ore)
                        {
                            // Group ore voxels into veins: join the first cluster of the same ore within 4 m.
                            var p = new Vector3(gx + 0.5f - half, gy + 0.5f - half, gz + 0.5f - half);
                            int found = -1;
                            for (int k = 0; k < clusters.Count; k++)
                                if (clusters[k].id == id && (clusters[k].centroid - p).sqrMagnitude < mergeVox * mergeVox) { found = k; break; }
                            if (found < 0) clusters.Add((id, p, 1, p));
                            else
                            {
                                var cl = clusters[found];
                                cl.sum += p; cl.n++; cl.centroid = cl.sum / cl.n;
                                clusters[found] = cl;
                            }
                        }
                    }
                }
                var legend = new List<(string, Color)>();
                foreach (var id in seen) legend.Add((db.blocks[id].name, colors[id]));
                var veins = new List<Vein>();
                Vector3 originLocal = center - Vector3.one * half;
                foreach (var cl in clusters)
                {
                    if (cl.n < 3) continue;
                    veins.Add(new Vein { name = db.blocks[cl.id].name, color = colors[cl.id], localPos = cl.centroid, voxels = cl.n,
                                         distFromOrigin = (cl.centroid - originLocal).magnitude * body.VoxelSize });
                }
                _verts = verts; _uvs = uvs; _dists = dists; _tris = tris; _colors = cols; _cubes = cubes; _legendResult = legend; _veinResult = veins;
                _resultReady = true;
            }) { IsBackground = true, Name = "Scanner" };
            thread.Start();
        }

        private void StartWave(Planet body, Vector3 centerVoxel)
        {
            _waveBody = body;
            _waveOriginLocal = centerVoxel - Vector3.one * body.Half;
            _waveStart = Time.time;
            WaveRadius = 0f;
            _wave = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _wave.name = "ScanWave";
            Destroy(_wave.GetComponent<Collider>());
            _wave.transform.SetParent(body.transform, false);             // body space, voxel units
            _wave.transform.localPosition = _waveOriginLocal;
            _wave.transform.localScale = Vector3.zero;
            var r = _wave.GetComponent<MeshRenderer>();
            r.sharedMaterial = _waveMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_waveMaterial.HasProperty("_Alpha")) _waveMaterial.SetFloat("_Alpha", 1f);
            if (_material.HasProperty("_WaveRadius")) _material.SetFloat("_WaveRadius", 0f);
        }

        private static void AddCube(List<Vector3> v, List<Vector2> uv, List<Vector2> dist, List<int> t, List<Color32> c, float x, float y, float z, Color32 col, float d)
        {
            const float e = 0.1f, s = 1f - 2f * 0.1f;
            var origin = new Vector3(x + e, y + e, z + e);
            var dv = new Vector2(d, 0f);
            for (int f = 0; f < 6; f++)
            {
                int b = v.Count;
                var corners = VoxelFaces.Corners[f];
                var faceUv = VoxelFaces.Uvs[f];
                for (int i = 0; i < 4; i++) { v.Add(origin + corners[i] * s); uv.Add(faceUv[i]); dist.Add(dv); c.Add(col); }
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
        }

        private void ApplyResult()
        {
            IsScanning = false;
            LastCubeCount = _cubes;
            Legend.Clear();
            if (_legendResult != null) Legend.AddRange(_legendResult);
            Veins.Clear();
            if (_veinResult != null) Veins.AddRange(_veinResult);
            if (_verts == null || _verts.Count == 0 || LastBody == null) return;

            _mesh = new Mesh { name = "ScanOverlay", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetUVs(1, _dists);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_tris, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (LastBody.Volume.size + 2));

            _overlay = new GameObject("ScanOverlay");
            _overlay.transform.SetParent(LastBody.transform, false);   // moves with the body; in voxel units
            _overlay.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _overlay.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_material.HasProperty("_Alpha")) _material.SetFloat("_Alpha", 1f);
            Remaining = displaySeconds + scanRadius / Mathf.Max(0.1f, waveSpeed);
            _verts = null; _uvs = null; _dists = null; _tris = null; _colors = null;
        }
    }
}
