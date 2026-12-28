using System.Threading;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// An autonomous mining drone. It hovers near the player, searches the ground around them for material
    /// that matches its filter (everything, any ore, or one specific ore), flies over it and cuts down to it
    /// with a small laser. What it cuts becomes chunks that home in on the player's backpack (or the ship's
    /// beam once that is unlocked). Every stat scales with its upgrade level.
    /// </summary>
    public class MiningDrone : MonoBehaviour
    {
        public enum State { Idle, Travel, Mine, Return, Recall }
        public enum FilterMode { Everything, AnyOre, Specific }

        public Transform owner;
        public int level = 1;
        public FilterMode filter = FilterMode.Everything;
        public string specificBlock = "";

        public State Current { get; private set; }
        public string Status { get; private set; } = "booting";
        public bool RecallRequested { get; private set; }
        public float MinedTotal { get; private set; }

        // Level scaling.
        private float Speed => 5f + level * 1.5f;
        private float MineInterval => 0.8f / (0.7f + level * 0.5f);
        private float MineRadius => 0.45f + level * 0.08f;
        private float SearchRadius => 9f + level * 3f;
        private float MaxDigDepth => 2.5f + level * 1.5f;
        private int MaxTier => level >= 4 ? 3 : level >= 2 ? 2 : 1;

        private readonly System.Collections.Generic.Dictionary<byte, int> _scratch = new System.Collections.Generic.Dictionary<byte, int>();
        private Planet _planet;
        private Vector3Int _targetVoxel;
        private Vector3 _approach;
        private float _nextSearch, _nextCut, _mineStarted, _bobPhase, _stateTime;
        private volatile bool _searching, _searchDone, _searchHit;
        private Vector3Int _searchResult;
        private Planet _searchPlanet;
        private LineRenderer _beam;
        private Light _light, _beamLight;
        private Transform _rotor;
        private int _noTargetStreak;

        public static MiningDrone Spawn(VoxelUniverse universe, Transform owner, Vector3 position, int level)
        {
            var db = universe.database;
            int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
            int light = TextureAtlasGenerator.PaletteTile(db, PaletteColor.LightGrey);
            int cyan = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Cyan);
            int yellow = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Yellow);
            int orange = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Orange);

            var go = new GameObject("Mining Drone");
            go.transform.position = position;

            // Blocky design at 11 cm voxels, rounded by the smooth mesher (x2 upscale).
            var hull = new VoxelModel(11, 5, 11);
            hull.Fill(3, 1, 3, 7, 3, 7, dark);                 // core
            hull.Fill(4, 0, 4, 6, 0, 6, light);                // belly
            hull.Fill(4, 4, 4, 6, 4, 6, orange);               // top cap
            hull.Fill(0, 1, 0, 2, 2, 2, dark); hull.Fill(8, 1, 0, 10, 2, 2, dark);   // rotor pods
            hull.Fill(0, 1, 8, 2, 2, 10, dark); hull.Fill(8, 1, 8, 10, 2, 10, dark);
            hull.Fill(2, 1, 2, 3, 2, 3, dark); hull.Fill(7, 1, 2, 8, 2, 3, dark);     // arms
            hull.Fill(2, 1, 7, 3, 2, 8, dark); hull.Fill(7, 1, 7, 8, 2, 8, dark);
            hull.Fill(4, 1, 8, 6, 2, 10, yellow);              // laser nozzle (front = +z)
            var pivot = new Vector3(5.5f, 2f, 5.5f);
            Part(go.transform, "Hull", hull.BuildSmoothMesh(0.11f, pivot, 2, 0.8f), universe.SharedMaterial);

            var glow = new VoxelModel(11, 5, 11);
            glow.Fill(1, 3, 1, 1, 3, 1, cyan); glow.Fill(9, 3, 1, 9, 3, 1, cyan);
            glow.Fill(1, 3, 9, 1, 3, 9, cyan); glow.Fill(9, 3, 9, 9, 3, 9, cyan);
            glow.Fill(4, 3, 8, 6, 3, 8, cyan);                 // eye strip
            var glowGo = Part(go.transform, "Glow", glow.BuildSmoothMesh(0.11f, pivot, 2, 0.5f), universe.EmissiveMaterial);
            glowGo.transform.localPosition = new Vector3(-0.001f, -0.001f, -0.001f);

            var rotor = new VoxelModel(11, 1, 11);
            rotor.Fill(0, 0, 1, 2, 0, 1, light); rotor.Fill(1, 0, 0, 1, 0, 2, light);
            rotor.Fill(8, 0, 1, 10, 0, 1, light); rotor.Fill(9, 0, 0, 9, 0, 2, light);
            rotor.Fill(0, 0, 9, 2, 0, 9, light); rotor.Fill(1, 0, 8, 1, 0, 10, light);
            rotor.Fill(8, 0, 9, 10, 0, 9, light); rotor.Fill(9, 0, 8, 9, 0, 10, light);
            var rotorGo = Part(go.transform, "Rotors", rotor.BuildMesh(0.11f, new Vector3(5.5f, 0f, 5.5f)), universe.SharedMaterial);
            rotorGo.transform.localPosition = new Vector3(0f, 0.14f, 0f);

            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(go.transform, false);
            l.transform.localPosition = new Vector3(0f, -0.2f, 0.3f);
            l.type = LightType.Point; l.color = new Color(0.5f, 0.95f, 1f); l.range = 9f; l.intensity = 3f; l.shadows = LightShadows.None;

            var beam = new GameObject("Beam").AddComponent<LineRenderer>();
            beam.transform.SetParent(go.transform, false);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            var c = new Color(1f, 0.85f, 0.3f) * 1.4f;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c); else mat.color = c;
            beam.material = mat; beam.positionCount = 2; beam.widthMultiplier = 0.04f; beam.useWorldSpace = true; beam.enabled = false;
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var bl = new GameObject("BeamLight").AddComponent<Light>();
            bl.transform.SetParent(go.transform, false);
            bl.type = LightType.Point; bl.color = new Color(1f, 0.8f, 0.4f); bl.range = 3f; bl.intensity = 2f; bl.shadows = LightShadows.None; bl.enabled = false;

            var d = go.AddComponent<MiningDrone>();
            d.owner = owner; d.level = Mathf.Clamp(level, 1, 5);
            d._beam = beam; d._light = l; d._beamLight = bl; d._rotor = rotorGo.transform;
            d.Current = State.Idle;
            return d;
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public void Recall() { RecallRequested = true; }

        public string FilterLabel => filter switch
        {
            FilterMode.Everything => "dig everything",
            FilterMode.AnyOre => "ore only",
            _ => string.IsNullOrEmpty(specificBlock) ? "ore only" : specificBlock + " only"
        };

        private void SetState(State s, string status)
        {
            Current = s; Status = status; _stateTime = 0f;
            _beam.enabled = false; _beamLight.enabled = false;
        }

        private void Update()
        {
            var universe = VoxelUniverse.Instance;
            if (universe == null || owner == null) return;
            float dt = Time.deltaTime;
            _stateTime += dt;
            _bobPhase += dt * 2.2f;
            _rotor.Rotate(0f, 900f * dt, 0f, Space.Self);
            _light.intensity = 2.5f + Mathf.Sin(Time.time * 5f) * 0.5f;

            Vector3 up = UpAt(transform.position);
            if (RecallRequested && Current != State.Recall) SetState(State.Recall, "returning to you");

            switch (Current)
            {
                case State.Idle: Idle(universe, up, dt); break;
                case State.Travel: Travel(up, dt); break;
                case State.Mine: Mine(universe, up, dt); break;
                case State.Return:
                case State.Recall: ReturnToOwner(up, dt); break;
            }
        }

        private Vector3 UpAt(Vector3 p)
        {
            var universe = VoxelUniverse.Instance;
            float g = universe.GravityAt(p, out var dir, out _);
            return g > 0.01f ? -dir : (owner != null ? owner.up : Vector3.up);
        }

        private Vector3 HoverPoint() => owner.position + owner.up * 3.2f + owner.right * 2.2f - owner.forward * 0.6f;

        private void FlyTowards(Vector3 goal, Vector3 up, float dt, float speed, bool faceGoal = true)
        {
            Vector3 carried = _planet != null ? _planet.Velocity * dt : Vector3.zero;
            Vector3 bob = up * Mathf.Sin(_bobPhase) * 0.08f;
            Vector3 next = Vector3.MoveTowards(transform.position, goal, speed * dt) + carried;
            Vector3 vel = (next - transform.position) / Mathf.Max(dt, 1e-4f);
            transform.position = next + bob * dt;
            Vector3 fwd = faceGoal ? Vector3.ProjectOnPlane(goal - transform.position, up) : Vector3.ProjectOnPlane(transform.forward, up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(transform.forward, up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(owner.forward, up);
            float tilt = Mathf.Clamp(Vector3.ProjectOnPlane(vel, up).magnitude / Mathf.Max(1f, Speed), 0f, 1f) * 14f;
            var rot = Quaternion.LookRotation(fwd.normalized, up) * Quaternion.Euler(tilt, 0f, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, 5f * dt);
        }

        // ------------------------------------------------------------------ states

        private void Idle(VoxelUniverse universe, Vector3 up, float dt)
        {
            FlyTowards(HoverPoint(), up, dt, Speed * 1.5f, faceGoal: false);
            Vector3 fwd = Vector3.ProjectOnPlane(owner.forward, up);
            if (fwd.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd, up), 3f * dt);

            if (_searching) return;
            if (_searchDone)
            {
                _searchDone = false;
                if (_searchHit)
                {
                    _noTargetStreak = 0;
                    _planet = _searchPlanet; _targetVoxel = _searchResult;
                    Vector3 world = _planet.VoxelCenterToWorld(_targetVoxel);
                    Vector3 dir = (world - _planet.Center).normalized;
                    _approach = _planet.SurfacePoint(dir, 3f);
                    SetState(State.Travel, "flying to " + universe.GetDefinition(universe.GetBlock(_planet, _targetVoxel)).name);
                }
                else
                {
                    _noTargetStreak++;
                    Status = _noTargetStreak > 2 ? $"nothing matching '{FilterLabel}' within {SearchRadius:0} m" : "searching";
                }
                return;
            }
            var pack = Backpack.Instance;
            if (pack != null && pack.Active && pack.IsFull) { Status = "waiting: your backpack is full"; return; }
            if (Time.time >= _nextSearch)
            {
                _nextSearch = Time.time + 3f;
                StartSearch(universe);
            }
        }

        private void Travel(Vector3 up, float dt)
        {
            if (_planet == null) { SetState(State.Idle, "searching"); return; }
            if ((owner.position - transform.position).magnitude > 90f) { SetState(State.Return, "too far from you: coming back"); return; }
            FlyTowards(_approach, up, dt, Speed);
            if ((transform.position - _approach).sqrMagnitude < 0.6f || _stateTime > 30f)
            {
                _mineStarted = Time.time; _nextCut = Time.time + 0.3f;
                SetState(State.Mine, "cutting");
            }
        }

        private void Mine(VoxelUniverse universe, Vector3 up, float dt)
        {
            if (_planet == null) { SetState(State.Idle, "searching"); return; }
            Vector3 targetWorld = _planet.VoxelCenterToWorld(_targetVoxel);
            transform.position = Vector3.MoveTowards(transform.position, _approach, Speed * 0.5f * dt) + _planet.Velocity * dt + up * (Mathf.Sin(_bobPhase) * 0.1f * dt);
            Vector3 fwd = Vector3.ProjectOnPlane(targetWorld - transform.position, up);
            if (fwd.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd, up) * Quaternion.Euler(25f, 0f, 0f), 4f * dt);

            byte current = universe.GetBlock(_planet, _targetVoxel);
            var pack = Backpack.Instance;
            bool packFull = pack != null && pack.Active && pack.IsFull;
            if (current == 0 || Time.time - _mineStarted > 25f || packFull)
            {
                _nextSearch = Time.time + 0.5f;
                SetState(State.Idle, packFull ? "waiting: your backpack is full" : "searching");
                return;
            }

            Vector3 muzzle = transform.position + transform.forward * 0.55f - transform.up * 0.05f;
            Vector3 dir = (targetWorld - muzzle).normalized;
            if (universe.Raycast(muzzle, dir, 8f, out var hit))
            {
                _beam.enabled = true; _beamLight.enabled = true;
                _beam.SetPosition(0, muzzle); _beam.SetPosition(1, hit.point);
                _beam.widthMultiplier = 0.03f + 0.02f * Mathf.PerlinNoise(Time.time * 20f, 0.3f);
                _beamLight.transform.position = hit.point + (Vector3)hit.normal * 0.2f;
                if (Time.time >= _nextCut)
                {
                    _nextCut = Time.time + MineInterval;
                    int tier = MaxTier;
                    _scratch.Clear();
                    // Two overlapping cuts per tick: a wider, rougher bite than the hand laser.
                    Vector3 center = hit.point - (Vector3)hit.normal * (MineRadius * 0.5f);
                    universe.BeginEdit();
                    int removed = 0;
                    for (int i = 0; i < 2; i++)
                        removed += universe.RemoveSphere(center + Random.insideUnitSphere * (MineRadius * 0.45f), MineRadius,
                            id => { var d = universe.GetDefinition(id); return d.IsBreakable && d.requiredToolTier <= tier; }, _scratch);
                    universe.EndEdit();
                    if (removed > 0)
                    {
                        MinedTotal += removed / (float)universe.VoxelsPerItem;
                        MinedChunk.SpawnForRemoval(universe, center, _scratch, MineRadius * 0.6f, 1f, homing: true);
                        VoxelEffects.SpawnDebrisFor(universe, hit.point, _scratch, 0.2f, 2f);
                        AtmosphereFX.Instance?.PuffFromGround(universe, hit.point, (Vector3)hit.normal, 8, 1.2f, 0.4f);
                    }
                }
            }
            else
            {
                _beam.enabled = false; _beamLight.enabled = false;
                _approach = Vector3.MoveTowards(_approach, targetWorld, 0.5f);
                if ((_approach - targetWorld).sqrMagnitude < 1f) { _nextSearch = Time.time + 0.5f; SetState(State.Idle, "searching"); }
            }
        }

        private void ReturnToOwner(Vector3 up, float dt)
        {
            Vector3 goal = HoverPoint();
            FlyTowards(goal, up, dt, Speed * 2f);
            if ((transform.position - goal).sqrMagnitude < 1.5f || _stateTime > 60f)
            {
                if (Current == State.Recall) { Destroy(gameObject); return; }
                _nextSearch = Time.time + 1f;
                SetState(State.Idle, "searching");
            }
        }

        // ------------------------------------------------------------------ target search (worker thread)

        private void StartSearch(VoxelUniverse universe)
        {
            var planet = universe.NearestPlanet(owner.position);
            if (planet == null || !planet.IsGenerated) return;
            float surfaceDist = Vector3.Distance(owner.position, planet.Center) - planet.Radius;
            if (surfaceDist > 60f) { Status = "no ground nearby"; return; }

            var vol = planet.Volume;
            var gen = planet.Generator;
            var db = universe.database;
            Vector3 centre = planet.WorldToVoxelSpace(owner.position);
            float rVox = SearchRadius / planet.VoxelSize;
            float rV = planet.Radius / planet.VoxelSize;
            float half = planet.Half;
            float maxDepthVox = MaxDigDepth / planet.VoxelSize;
            float voxelSize = planet.VoxelSize;

            var allowed = new bool[db.blocks.Count];
            for (int i = 1; i < allowed.Length; i++)
            {
                var b = db.blocks[i];
                if (!b.IsBreakable || b.DropsNothing || b.requiredToolTier > MaxTier) continue;
                switch (filter)
                {
                    case FilterMode.Everything: allowed[i] = b.style != TextureStyle.Leaves; break;
                    case FilterMode.AnyOre: allowed[i] = b.style == TextureStyle.Ore; break;
                    default: allowed[i] = string.Equals(b.name, specificBlock, System.StringComparison.OrdinalIgnoreCase); break;
                }
            }

            _searching = true; _searchDone = false; _searchHit = false; _searchPlanet = planet;
            var thread = new Thread(() =>
            {
                int x0 = Mathf.Max(0, (int)(centre.x - rVox)), x1 = Mathf.Min(vol.size - 1, (int)(centre.x + rVox));
                int y0 = Mathf.Max(0, (int)(centre.y - rVox)), y1 = Mathf.Min(vol.size - 1, (int)(centre.y + rVox));
                int z0 = Mathf.Max(0, (int)(centre.z - rVox)), z1 = Mathf.Min(vol.size - 1, (int)(centre.z + rVox));
                float bestScore = float.MaxValue; Vector3Int best = default; bool found = false;
                for (int y = y0; y <= y1; y += 2)
                for (int z = z0; z <= z1; z += 2)
                for (int x = x0; x <= x1; x += 2)
                {
                    byte id = vol.Get(x, y, z);
                    if (id == 0 || !allowed[id]) continue;
                    float dx = x + 0.5f - centre.x, dy = y + 0.5f - centre.y, dz = z + 0.5f - centre.z;
                    float d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 > rVox * rVox) continue;
                    float px = x + 0.5f - half, py = y + 0.5f - half, pz = z + 0.5f - half;
                    float dist = Mathf.Sqrt(px * px + py * py + pz * pz);
                    if (dist < 1f) continue;
                    float depth = rV + gen.Height(new Vector3(px, py, pz) / dist) / voxelSize - dist;
                    if (depth < -0.5f || depth > maxDepthVox) continue;
                    float score = depth * 4f + Mathf.Sqrt(d2) - (db.blocks[id].style == TextureStyle.Ore ? 30f : 0f);
                    if (score < bestScore) { bestScore = score; best = new Vector3Int(x, y, z); found = true; }
                }
                _searchResult = best; _searchHit = found;
                _searching = false; _searchDone = true;
            }) { IsBackground = true, Name = "DroneSearch" };
            thread.Start();
        }
    }
}
