using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelGame.Engine
{
    /// <summary>
    /// The engine's front door for a universe of voxel planets. Creates planets from their definitions,
    /// generates and meshes them on worker threads, and exposes the edit API every gameplay system uses:
    /// Raycast, GetBlock, SetBlock, RemoveSphere, FillBox, Explode, GravityAt. Single edits re-mesh at once;
    /// bulk edits go through BeginEdit / EndEdit and re-mesh once.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class VoxelUniverse : MonoBehaviour
    {
        public static VoxelUniverse Instance { get; private set; }

        [Header("Content")]
        public BlockDatabase database;
        [Tooltip("Atlas material for props (tools, ship, debris). Empty = URP Lit created at runtime.")]
        public Material voxelMaterial;
        public Material emissiveMaterial;
        [Tooltip("Smooth terrain material using the VoxelGame/Terrain shader. Empty or unsupported = flat grey fallback.")]
        public Material terrainMaterial;

        [Header("Universe")]
        [Tooltip("Metres per voxel. Change only before entering Play mode.")]
        public float voxelSize = 0.25f;
        public List<PlanetDefinition> planets = new List<PlanetDefinition>();

        [Header("Jobs")]
        public Transform viewer;
        public int meshUploadsPerFrame = 16;
        [Tooltip("0 = processor count minus one.")]
        public int workerThreads = 0;

        public IReadOnlyList<Planet> Planets => _planets;
        public Material SharedMaterial => _material;
        public Material EmissiveMaterial => _emissive;
        public Material TerrainMaterial => _terrain;
        public Texture2D Atlas { get; private set; }
        public int VoxelsPerItem { get; private set; } = 64;
        public int PendingJobs => _jobsInFlight + _generationInFlight + (_meshQueue.Count - _meshQueueHead);
        public int FramesPumped { get; private set; }
        public int MeshesApplied { get; private set; }

        public string DebugStats =>
            $"frame={Time.frameCount} pumped={FramesPumped} applied={MeshesApplied} inFlight={_jobsInFlight} gen={_generationInFlight} " +
            $"queued={_meshQueue.Count - _meshQueueHead} results={_meshedQueue.Count} workers={_meshWorkers?.ThreadCount} busy={_meshWorkers?.Busy} workerQueue={_meshWorkers?.Queued} rescues={FallThroughRescues}";

        /// <summary>Synchronously mesh one section on the main thread and time it (diagnostics).</summary>
        public string TimeOneSection(Planet planet)
        {
            var vol = planet.Volume;
            int n = vol.sections;
            for (int i = 0; i < vol.sectionSolid.Length; i++)
            {
                if (vol.IsUniform(i)) continue;
                int sx = i % n, sz = (i / n) % n, sy = i / (n * n);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                SmoothMesher.BuildSection(vol, sx, sy, sz, _infos, _mainBuffer, _mainScratch);
                sw.Stop();
                string s = $"section {sx},{sy},{sz}: {sw.Elapsed.TotalMilliseconds:0.00} ms, {_mainBuffer.VertexCount} verts, {_mainBuffer.triangles.Count / 3} tris";
                _mainBuffer.Clear();
                return s;
            }
            return "no allocated sections";
        }
        public bool AllGenerated { get; private set; }

        /// <summary>Fired after any voxel changes: planet, voxel, old id, new id.</summary>
        public event Action<Planet, Vector3Int, byte, byte> BlockChanged;

        // ------------------------------------------------------------------ internals

        private sealed class MeshJob
        {
            public Planet planet;
            public int sx, sy, sz, index, version;
            public float priority;
            public MeshBuffer buffer;
            public SmoothMeshScratch scratch;
        }

        private readonly List<Planet> _planets = new List<Planet>();
        private readonly ConcurrentQueue<Planet> _generatedQueue = new ConcurrentQueue<Planet>();
        private readonly ConcurrentQueue<MeshJob> _meshedQueue = new ConcurrentQueue<MeshJob>();
        private readonly ConcurrentBag<MeshBuffer> _bufferPool = new ConcurrentBag<MeshBuffer>();
        private readonly ConcurrentBag<SmoothMeshScratch> _scratchPool = new ConcurrentBag<SmoothMeshScratch>();
        private readonly List<MeshJob> _meshQueue = new List<MeshJob>();
        private int _meshQueueHead;
        private WorkerPool _meshWorkers;
        private readonly HashSet<(Planet, int)> _dirty = new HashSet<(Planet, int)>();
        private readonly MeshBuffer _mainBuffer = new MeshBuffer();
        private readonly SmoothMeshScratch _mainScratch = new SmoothMeshScratch();
        private int _jobsInFlight;
        private int _batchDepth;
        private Material _material, _emissive, _terrain;
        private BlockInfo[] _infos;
        private MaterialPropertyBlock _mpb;

        /// <summary>Fired once per body when its first full meshing pass completes.</summary>
        public event Action<Planet> PlanetMeshed;

        public BlockInfo[] Infos => _infos;

        private int MaxJobs => workerThreads > 0 ? workerThreads : Mathf.Max(1, SystemInfo.processorCount - 1);

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            Instance = this;
            Application.runInBackground = true; // keep generating and meshing when the window loses focus
            voxelSize = Mathf.Clamp(voxelSize, 0.05f, 2f);
            int perMetre = Mathf.Max(1, Mathf.RoundToInt(1f / voxelSize));
            VoxelsPerItem = perMetre * perMetre * perMetre;

            if (database == null) database = BlockDatabase.Load();
            _meshWorkers = new WorkerPool(MaxJobs, "VoxelMesh");
            Atlas = TextureAtlasGenerator.Build(database);
            var textures = TerrainTextureGenerator.Build(database);
            _infos = database.Infos;
            SetupMaterials(textures);
            CreatePlanets();
        }

        private void SetupMaterials(TerrainTextureGenerator.Result textures)
        {
            Material source = voxelMaterial;
            if (source == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                source = shader != null ? new Material(shader) : new Material(GraphicsSettings.currentRenderPipeline.defaultMaterial);
                if (source.HasProperty("_Smoothness")) source.SetFloat("_Smoothness", 0.1f);
            }
            _material = new Material(source) { name = "VoxelMaterial (runtime)" };
            _material.mainTexture = Atlas;
            if (_material.HasProperty("_BaseMap")) _material.SetTexture("_BaseMap", Atlas);

            _emissive = new Material(emissiveMaterial != null ? emissiveMaterial : _material) { name = "VoxelEmissive (runtime)" };
            _emissive.mainTexture = Atlas;
            if (_emissive.HasProperty("_BaseMap")) _emissive.SetTexture("_BaseMap", Atlas);
            if (_emissive.HasProperty("_EmissionMap")) _emissive.SetTexture("_EmissionMap", Atlas);
            if (_emissive.HasProperty("_EmissionColor")) _emissive.SetColor("_EmissionColor", Color.white * 2.5f);
            _emissive.EnableKeyword("_EMISSION");
            _emissive.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            bool terrainOk = terrainMaterial != null && terrainMaterial.shader != null && terrainMaterial.shader.isSupported;
            if (terrainOk)
            {
                _terrain = new Material(terrainMaterial) { name = "VoxelTerrain (runtime)" };
                _terrain.SetTexture("_AlbedoArray", textures.albedo);
                _terrain.SetTexture("_NormalArray", textures.normal);
                byte lava = database.GetId("Lava");
                if (_terrain.HasProperty("_EmissiveSlice")) _terrain.SetFloat("_EmissiveSlice", lava != 0 ? database.blocks[lava].materialSlice : -1f);
            }
            else
            {
                Debug.LogWarning("VoxelUniverse: terrain material/shader missing or unsupported, using a flat fallback.");
                _terrain = new Material(_material) { name = "VoxelTerrain (fallback)" };
                _terrain.mainTexture = null;
                if (_terrain.HasProperty("_BaseMap")) _terrain.SetTexture("_BaseMap", null);
                if (_terrain.HasProperty("_BaseColor")) _terrain.SetColor("_BaseColor", new Color(0.45f, 0.42f, 0.4f));
            }
        }

        private void CreatePlanets()
        {
            for (int i = 0; i < planets.Count; i++)
            {
                var def = planets[i];
                if (def.seed == 0) def.seed = 1000 + i * 7919;
                var go = new GameObject(string.IsNullOrEmpty(def.name) ? $"Planet {i}" : def.name);
                go.transform.SetParent(transform, false);
                var planet = go.AddComponent<Planet>();
                planet.Setup(def, new PlanetGenerator(def, voxelSize, database), voxelSize);
                _planets.Add(planet);
                StartGeneration(planet);
            }
            for (int i = 0; i < _planets.Count; i++)
            {
                var def = planets[i];
                if (def.orbitsIndex >= 0 && def.orbitsIndex < _planets.Count && def.orbitsIndex != i)
                    _planets[i].SetOrbit(_planets[def.orbitsIndex], def.orbitPeriodMinutes, def.orbitAxis);
            }
        }

        private int _generationInFlight;

        /// <summary>Generation runs on its own threads and is not counted against the mesh-job limit, so a big
        /// planet generating in the background never starves the meshing of the planet the player is on.</summary>
        private void StartGeneration(Planet planet)
        {
            var generator = planet.Generator;
            var volume = planet.Volume;
            Interlocked.Increment(ref _generationInFlight);
            var thread = new Thread(() =>
            {
                try { generator.Generate(volume); _generatedQueue.Enqueue(planet); }
                catch (Exception e) { Debug.LogException(e); }
                finally { Interlocked.Decrement(ref _generationInFlight); }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "PlanetGen " + planet.name };
            thread.Start();
        }

        private void OnDestroy()
        {
            _meshWorkers?.Dispose();
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
            FramesPumped++;
            PumpGenerated();
            DispatchJobs();
            PumpMeshed();
            UpdateColliders();
        }

        // ------------------------------------------------------------------ meshing pipeline

        private void PumpGenerated()
        {
            bool added = false;
            while (_generatedQueue.TryDequeue(out var planet))
            {
                if (planet == null) continue;
                var vol = planet.Volume;
                planet.initialSolid = vol.SolidCount;
                planet.meshQueued = true;
                int n = vol.sections;
                for (int sy = 0; sy < n; sy++)
                for (int sz = 0; sz < n; sz++)
                for (int sx = 0; sx < n; sx++)
                {
                    int index = vol.SectionIndex(sx, sy, sz);
                    if (vol.sectionSolid[index] == 0 || !vol.MayHaveSurface(sx, sy, sz)) continue;
                    planet.pendingMeshes++;
                    _meshQueue.Add(new MeshJob { planet = planet, sx = sx, sy = sy, sz = sz, index = index, version = vol.sectionVersion[index] });
                }
                added = true;
            }
            if (added)
            {
                if (_meshQueueHead > 0) { _meshQueue.RemoveRange(0, _meshQueueHead); _meshQueueHead = 0; }
                Vector3 vp = viewer != null ? viewer.position : Vector3.zero;
                foreach (var job in _meshQueue) job.priority = (SectionCenterWorld(job.planet, job.sx, job.sy, job.sz) - vp).sqrMagnitude;
                _meshQueue.Sort((a, b) => a.priority.CompareTo(b.priority));
            }
            if (!AllGenerated)
            {
                bool all = true;
                foreach (var p in _planets) if (!p.IsGenerated) { all = false; break; }
                AllGenerated = all;
            }
        }

        private Vector3 SectionCenterWorld(Planet p, int sx, int sy, int sz)
        {
            const int S = VoxelVolume.SectionSize;
            return p.VoxelToWorld(new Vector3Int(sx * S + S / 2, sy * S + S / 2, sz * S + S / 2));
        }

        private void DispatchJobs()
        {
            // Keep a couple of jobs queued per worker so threads never idle between dispatches.
            int limit = MaxJobs * 3;
            while (_jobsInFlight < limit && _meshQueueHead < _meshQueue.Count)
            {
                var job = _meshQueue[_meshQueueHead];
                _meshQueue[_meshQueueHead] = null;
                _meshQueueHead++;
                if (job == null || job.planet == null) continue;
                StartMeshJob(job);
            }
            if (_meshQueueHead >= _meshQueue.Count) { _meshQueue.Clear(); _meshQueueHead = 0; }
        }

        private void StartMeshJob(MeshJob job)
        {
            if (!_bufferPool.TryTake(out job.buffer)) job.buffer = new MeshBuffer();
            if (!_scratchPool.TryTake(out job.scratch)) job.scratch = new SmoothMeshScratch();
            var vol = job.planet.Volume;
            var infos = _infos;
            Interlocked.Increment(ref _jobsInFlight);
            _meshWorkers.Enqueue(() =>
            {
                try { SmoothMesher.BuildSection(vol, job.sx, job.sy, job.sz, infos, job.buffer, job.scratch); }
                catch (Exception e) { Debug.LogException(e); job.buffer.Clear(); }
                finally { _meshedQueue.Enqueue(job); Interlocked.Decrement(ref _jobsInFlight); }
            });
        }

        private void PumpMeshed()
        {
            int budget = Mathf.Max(1, meshUploadsPerFrame);
            while (budget > 0 && _meshedQueue.TryDequeue(out var job))
            {
                var planet = job.planet;
                if (planet != null)
                {
                    planet.pendingMeshes--;
                    if (job.version == planet.Volume.sectionVersion[job.index])
                    {
                        ApplyMesh(planet, job.index, job.sx, job.sy, job.sz, job.buffer);
                        MeshesApplied++;
                        if (job.buffer.triangles.Count > 0) budget--;
                    }
                    if (planet.pendingMeshes == 0 && !planet.announcedMeshed)
                    {
                        planet.announcedMeshed = true;
                        PlanetMeshed?.Invoke(planet);
                    }
                }
                job.buffer.Clear();
                _bufferPool.Add(job.buffer);
                _scratchPool.Add(job.scratch);
            }
        }

        private void ApplyMesh(Planet planet, int index, int sx, int sy, int sz, MeshBuffer buffer)
        {
            var sec = planet.sections[index];
            if (buffer.VertexCount < 3 || buffer.triangles.Count < 3)
            {
                DestroySection(sec);
                return;
            }
            if (sec == null) sec = planet.sections[index] = new Planet.Section();
            if (sec.go == null)
            {
                const int S = VoxelVolume.SectionSize;
                sec.go = new GameObject($"Section {sx},{sy},{sz}");
                sec.go.transform.SetParent(planet.transform, false);
                sec.go.transform.localPosition = new Vector3(sx * S - planet.Half, sy * S - planet.Half, sz * S - planet.Half);
                sec.filter = sec.go.AddComponent<MeshFilter>();
                var renderer = sec.go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _terrain;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                // Body-space texturing: the shader needs the section's offset inside the body so textures do not
                // slide across orbiting moons.
                _mpb ??= new MaterialPropertyBlock();
                _mpb.Clear();
                _mpb.SetVector("_SectionOffset", sec.go.transform.localPosition);
                _mpb.SetFloat("_VoxelSize", voxelSize);
                renderer.SetPropertyBlock(_mpb);
                sec.collider = sec.go.AddComponent<MeshCollider>();
            }
            if (sec.mesh == null) sec.mesh = new Mesh { name = $"{planet.name} {sx},{sy},{sz}" };
            buffer.ApplyTo(sec.mesh, SmoothMesher.SectionBounds);
            sec.filter.sharedMesh = sec.mesh;
            // Collision meshes are only cooked near the player (see UpdateColliders); far sections stay visual-only.
            sec.collider.sharedMesh = null;
            sec.colliderDirty = true;
            if (IsNearViewer(sec.go.transform.position)) { sec.collider.sharedMesh = sec.mesh; sec.colliderDirty = false; }
        }

        [Tooltip("Sections closer than this to the viewer get collision meshes.")]
        public float colliderRange = 90f;
        private float _nextColliderPass;

        private bool IsNearViewer(Vector3 worldPos)
        {
            Vector3 vp = viewer != null ? viewer.position : Vector3.zero;
            float r = colliderRange + VoxelVolume.SectionSize * voxelSize;
            return (worldPos - vp).sqrMagnitude < r * r;
        }

        /// <summary>
        /// Synchronously cook collision meshes for every section within a radius of a point. Call before
        /// dropping something fast (the player, a warp arrival) onto terrain that was only visual so far.
        /// </summary>
        public int EnsureCollidersAround(Vector3 world, float radius)
        {
            int cooked = 0;
            foreach (var planet in _planets)
            {
                if (planet.sections == null) continue;
                float planetDist = (planet.Center - world).magnitude - planet.Radius - planet.def.terrainAmplitude * 2f;
                if (planetDist > radius) continue;
                // Only visit the sections whose box can lie within the radius (the giant has >100k sections).
                const int S = VoxelVolume.SectionSize;
                var vol = planet.Volume;
                Vector3 c = planet.WorldToVoxelSpace(world);
                float rv = radius / voxelSize;
                int n = vol.sections;
                int x0 = Mathf.Clamp((int)((c.x - rv) / S), 0, n - 1), x1 = Mathf.Clamp((int)((c.x + rv) / S), 0, n - 1);
                int y0 = Mathf.Clamp((int)((c.y - rv) / S), 0, n - 1), y1 = Mathf.Clamp((int)((c.y + rv) / S), 0, n - 1);
                int z0 = Mathf.Clamp((int)((c.z - rv) / S), 0, n - 1), z1 = Mathf.Clamp((int)((c.z + rv) / S), 0, n - 1);
                for (int sy = y0; sy <= y1; sy++)
                for (int sz = z0; sz <= z1; sz++)
                for (int sx = x0; sx <= x1; sx++)
                {
                    var sec = planet.sections[vol.SectionIndex(sx, sy, sz)];
                    if (sec == null || !sec.colliderDirty || sec.go == null || sec.mesh == null) continue;
                    sec.collider.sharedMesh = sec.mesh;
                    sec.colliderDirty = false;
                    cooked++;
                }
            }
            return cooked;
        }

        /// <summary>Times a physics object was found inside terrain and pushed back out (diagnostics).</summary>
        public int FallThroughRescues { get; set; }

        /// <summary>
        /// Safety net under the collider system: if a point lies inside solid voxels, returns the nearest point
        /// along the local "up" that is in open air (plus a small clearance). False when the point is already clear.
        /// </summary>
        public bool PushOutOfTerrain(Vector3 world, out Vector3 safe, float maxClimb = 8f)
        {
            safe = world;
            var planet = PlanetContaining(world);
            if (planet == null) return false;
            Vector3 up = (world - planet.Center).normalized;
            // The rounded surface can sit a little above the blocky one on slopes, so only count it as "inside"
            // when the point and the voxel above it are both solid (at least one voxel deep).
            var v0 = planet.WorldToVoxel(world);
            var v1 = planet.WorldToVoxel(world + up * voxelSize);
            if (planet.Volume.Get(v0.x, v0.y, v0.z) == 0 || planet.Volume.Get(v1.x, v1.y, v1.z) == 0) return false;
            float step = voxelSize;
            for (float h = step; h <= maxClimb; h += step)
            {
                Vector3 p = world + up * h;
                var v = planet.WorldToVoxel(p);
                if (planet.Volume.Get(v.x, v.y, v.z) == 0)
                {
                    safe = p + up * (voxelSize * 1.5f);
                    FallThroughRescues++;
                    return true;
                }
            }
            safe = world + up * maxClimb;
            FallThroughRescues++;
            return true;
        }

        /// <summary>Periodically cook colliders for sections that came within range of the viewer.</summary>
        private void UpdateColliders()
        {
            if (Time.time < _nextColliderPass) return;
            _nextColliderPass = Time.time + 0.2f;
            // Close range is cooked at once so nothing moving at speed meets uncooked ground.
            if (viewer != null) EnsureCollidersAround(viewer.position, 35f);
            int budget = 48;
            foreach (var planet in _planets)
            {
                if (planet.sections == null) continue;
                Vector3 vp = viewer != null ? viewer.position : Vector3.zero;
                float planetDist = (planet.Center - vp).magnitude - planet.Radius - planet.def.terrainAmplitude;
                if (planetDist > colliderRange + 40f) continue;
                foreach (var sec in planet.sections)
                {
                    if (sec == null || !sec.colliderDirty || sec.go == null || sec.mesh == null) continue;
                    if (!IsNearViewer(sec.go.transform.position)) continue;
                    sec.collider.sharedMesh = sec.mesh;
                    sec.colliderDirty = false;
                    if (--budget <= 0) return;
                }
            }
        }

        private static void DestroySection(Planet.Section s)
        {
            if (s == null) return;
            if (s.mesh != null) Destroy(s.mesh);
            if (s.go != null) Destroy(s.go);
            s.mesh = null; s.go = null;
        }

        // ------------------------------------------------------------------ queries

        public BlockDefinition GetDefinition(byte id) => database.Get(id);

        public Planet PlanetContaining(Vector3 world)
        {
            foreach (var p in _planets) if (p.IsGenerated && p.WorldBounds.Contains(world)) return p;
            return null;
        }

        public Planet NearestPlanet(Vector3 world)
        {
            Planet best = null; float bestD = float.MaxValue;
            foreach (var p in _planets)
            {
                float d = (p.Center - world).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>Strongest planet gravity at a point: strength in m/s^2 and unit direction toward that planet's core.</summary>
        public float GravityAt(Vector3 world, out Vector3 direction, out Planet source)
        {
            float best = 0f; direction = Vector3.zero; source = null;
            foreach (var p in _planets)
            {
                float g = p.GravityAt(world, out var dir);
                if (g > best) { best = g; direction = dir; source = p; }
            }
            return best;
        }

        public byte GetBlock(Planet planet, Vector3Int v) => planet != null && planet.IsGenerated ? planet.Volume.Get(v.x, v.y, v.z) : (byte)0;
        public bool IsSolid(Planet planet, Vector3Int v) => _infos[GetBlock(planet, v)].isSolid;

        public byte GetBlockAtWorld(Vector3 world, out Planet planet)
        {
            planet = PlanetContaining(world);
            return planet != null ? GetBlock(planet, planet.WorldToVoxel(world)) : (byte)0;
        }

        /// <summary>Ray in world metres against every generated planet; nearest hit wins.</summary>
        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out VoxelHit hit)
        {
            hit = default;
            float best = maxDistance;
            bool any = false;
            direction.Normalize();
            foreach (var p in _planets)
            {
                if (!p.IsGenerated) continue;
                Vector3 o = p.WorldToVoxelSpace(origin);
                if (!VoxelRaycast.Cast(p.Volume, _infos, o, direction, best / voxelSize, out var block, out var normal, out var t, out var id)) continue;
                float dist = t * voxelSize;
                if (dist >= best) continue;
                best = dist; any = true;
                hit = new VoxelHit { planet = p, block = block, normal = normal, distance = dist, point = origin + direction * dist, id = id };
            }
            return any;
        }

        // ------------------------------------------------------------------ editing

        public void BeginEdit() => _batchDepth++;

        public void EndEdit()
        {
            if (--_batchDepth > 0) return;
            _batchDepth = 0;
            FlushDirty();
        }

        public bool SetBlock(Planet planet, Vector3Int v, byte id)
        {
            BeginEdit();
            bool changed = SetBlockInternal(planet, v.x, v.y, v.z, id);
            EndEdit();
            return changed;
        }

        public bool SetBlockBatched(Planet planet, Vector3Int v, byte id) => SetBlockInternal(planet, v.x, v.y, v.z, id);

        private bool SetBlockInternal(Planet planet, int x, int y, int z, byte id)
        {
            if (planet == null || !planet.IsGenerated) return false;
            var vol = planet.Volume;
            if (!vol.InBounds(x, y, z)) return false;
            byte old = vol.Set(x, y, z, id);
            if (old == id) return false;
            vol.IsModified = true;
            MarkDirtyAround(planet, x, y, z);
            BlockChanged?.Invoke(planet, new Vector3Int(x, y, z), old, id);
            return true;
        }

        /// <summary>The smooth mesher reads two voxels past each section edge, so edits near a border dirty the neighbours too.</summary>
        private void MarkDirtyAround(Planet planet, int x, int y, int z)
        {
            var vol = planet.Volume;
            int n = vol.sections, last = n - 1;
            int sx0 = Mathf.Clamp((x - 2) >> VoxelVolume.SectionShift, 0, last), sx1 = Mathf.Clamp((x + 2) >> VoxelVolume.SectionShift, 0, last);
            int sy0 = Mathf.Clamp((y - 2) >> VoxelVolume.SectionShift, 0, last), sy1 = Mathf.Clamp((y + 2) >> VoxelVolume.SectionShift, 0, last);
            int sz0 = Mathf.Clamp((z - 2) >> VoxelVolume.SectionShift, 0, last), sz1 = Mathf.Clamp((z + 2) >> VoxelVolume.SectionShift, 0, last);
            for (int sy = sy0; sy <= sy1; sy++)
            for (int sz = sz0; sz <= sz1; sz++)
            for (int sx = sx0; sx <= sx1; sx++)
                _dirty.Add((planet, vol.SectionIndex(sx, sy, sz)));
        }

        private void FlushDirty()
        {
            if (_dirty.Count == 0) return;
            foreach (var (planet, index) in _dirty) RemeshSectionNow(planet, index);
            _dirty.Clear();
        }

        private void RemeshSectionNow(Planet planet, int index)
        {
            var vol = planet.Volume;
            vol.sectionVersion[index]++;
            int n = vol.sections;
            int sx = index % n, sz = (index / n) % n, sy = index / (n * n);
            if (!vol.MayHaveSurface(sx, sy, sz))
            {
                DestroySection(planet.sections[index]);
                return;
            }
            SmoothMesher.BuildSection(vol, sx, sy, sz, _infos, _mainBuffer, _mainScratch);
            ApplyMesh(planet, index, sx, sy, sz, _mainBuffer);
            if (planet.sections[index] != null && planet.sections[index].collider != null && planet.sections[index].mesh != null && _mainBuffer.triangles.Count > 0)
            {
                // Edits happen near the player: make sure the edited section collides right away.
                planet.sections[index].collider.sharedMesh = planet.sections[index].mesh;
                planet.sections[index].colliderDirty = false;
            }
            _mainBuffer.Clear();
        }

        /// <summary>Remove every voxel inside a world-space sphere that the predicate allows, on every planet it touches.</summary>
        public int RemoveSphere(Vector3 centerWorld, float radiusMetres, Predicate<byte> canRemove, Dictionary<byte, int> removedCounts = null)
        {
            int removed = 0;
            var sphereBounds = new Bounds(centerWorld, Vector3.one * (radiusMetres * 2f));
            BeginEdit();
            foreach (var p in _planets)
            {
                if (!p.IsGenerated || !p.WorldBounds.Intersects(sphereBounds)) continue;
                Vector3 c = p.WorldToVoxelSpace(centerWorld);
                float r = radiusMetres / voxelSize;
                int ri = Mathf.CeilToInt(r);
                var cv = Vector3Int.FloorToInt(c);
                var vol = p.Volume;
                for (int dz = -ri; dz <= ri; dz++)
                for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                {
                    int x = cv.x + dx, y = cv.y + dy, z = cv.z + dz;
                    if (!vol.InBounds(x, y, z)) continue;
                    float ddx = x + 0.5f - c.x, ddy = y + 0.5f - c.y, ddz = z + 0.5f - c.z;
                    if (ddx * ddx + ddy * ddy + ddz * ddz > r * r) continue;
                    byte id = vol.Get(x, y, z);
                    if (id == 0 || !canRemove(id)) continue;
                    if (!SetBlockInternal(p, x, y, z, 0)) continue;
                    removed++;
                    if (removedCounts != null) removedCounts[id] = removedCounts.TryGetValue(id, out var cnt) ? cnt + 1 : 1;
                }
            }
            EndEdit();
            return removed;
        }

        public int FillBox(Planet planet, Vector3Int min, Vector3Int max, byte id, bool onlyAir)
        {
            int written = 0;
            BeginEdit();
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (onlyAir && GetBlock(planet, new Vector3Int(x, y, z)) != 0) continue;
                if (SetBlockInternal(planet, x, y, z, id)) written++;
            }
            EndEdit();
            return written;
        }

        /// <summary>Blast a world-space sphere: voxels with blast resistance below the local strength are destroyed.</summary>
        public List<(Planet planet, Vector3Int position, byte id)> Explode(Vector3 centerWorld, float radiusMetres, float power)
        {
            var destroyed = new List<(Planet, Vector3Int, byte)>();
            var sphereBounds = new Bounds(centerWorld, Vector3.one * (radiusMetres * 2f));
            BeginEdit();
            foreach (var p in _planets)
            {
                if (!p.IsGenerated || !p.WorldBounds.Intersects(sphereBounds)) continue;
                Vector3 c = p.WorldToVoxelSpace(centerWorld);
                float r = radiusMetres / voxelSize;
                int ri = Mathf.CeilToInt(r);
                var cv = Vector3Int.FloorToInt(c);
                var vol = p.Volume;
                for (int dz = -ri; dz <= ri; dz++)
                for (int dy = -ri; dy <= ri; dy++)
                for (int dx = -ri; dx <= ri; dx++)
                {
                    int x = cv.x + dx, y = cv.y + dy, z = cv.z + dz;
                    if (!vol.InBounds(x, y, z)) continue;
                    float ddx = x + 0.5f - c.x, ddy = y + 0.5f - c.y, ddz = z + 0.5f - c.z;
                    float d = Mathf.Sqrt(ddx * ddx + ddy * ddy + ddz * ddz);
                    if (d > r) continue;
                    byte id = vol.Get(x, y, z);
                    if (id == 0) continue;
                    float strength = power * (1f - 0.5f * d / r);
                    if (database.Get(id).blastResistance > strength) continue;
                    if (SetBlockInternal(p, x, y, z, 0)) destroyed.Add((p, new Vector3Int(x, y, z), id));
                }
            }
            EndEdit();
            return destroyed;
        }
    }
}
