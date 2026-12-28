using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// A small friendly saucer (rounded, built from voxels). Visitors cruise the main planet, come up to the
    /// player to talk and warp away. The companion just tags along behind the player and chats now and then.
    /// No physics: it flies on rails.
    /// </summary>
    public class AlienSaucer : MonoBehaviour
    {
        public enum State { Cruise, Approach, Hover, Warp, Hidden, Follow }

        public Planet planet;
        public int visitorIndex;
        public float cruiseAltitude = 40f;
        public float cruiseSpeed = 14f;
        public float approachSpeed = 22f;

        public State Current { get; private set; }
        public bool IsCompanion => Current == State.Follow;

        private Vector3 _axis;
        private float _angle, _phase, _altitudeWobble;
        private Vector3 _basis;
        private Transform _player;
        private Light _light;
        private Transform _lights;
        private float _stateTime, _hiddenUntil;
        private Vector3 _warpForward;
        private System.Action _onArrived;
        private Vector3 _followVel;
        private float _followSide = 1f, _nextSideSwap;

        public static AlienSaucer Spawn(VoxelUniverse universe, Planet planet, int visitorIndex, int seed)
        {
            var db = universe.database;
            int grey = TextureAtlasGenerator.PaletteTile(db, PaletteColor.LightGrey);
            int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
            int glass = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Cyan);
            int lamp = TextureAtlasGenerator.PaletteTile(db, visitorIndex % 3 == 0 ? PaletteColor.Green : visitorIndex % 3 == 1 ? PaletteColor.Magenta : PaletteColor.Yellow);

            var go = new GameObject("Alien Saucer " + visitorIndex);
            // Designed at 6.5 cm voxels (30 wide = 2 m), then rounded.
            const int N = 30; float c = (N - 1) * 0.5f;
            var hull = new VoxelModel(N, 12, N);
            var glow = new VoxelModel(N, 12, N);
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                float dx = x - c, dz = z - c;
                float r = Mathf.Sqrt(dx * dx + dz * dz) / c;          // 0 centre .. 1 rim
                if (r <= 1f) { hull.Set(x, 4, z, grey); hull.Set(x, 5, z, grey); }          // rim disc (2 thick)
                if (r <= 0.82f) { hull.Set(x, 3, z, grey); hull.Set(x, 6, z, grey); }
                if (r <= 0.6f) { hull.Set(x, 2, z, dark); hull.Set(x, 7, z, grey); }
                if (r <= 0.42f) { hull.Set(x, 1, z, dark); glow.Set(x, 8, z, glass); glow.Set(x, 9, z, glass); }   // belly, dome
                if (r <= 0.26f) { hull.Set(x, 0, z, dark); glow.Set(x, 10, z, glass); }
                if (r <= 0.12f) glow.Set(x, 11, z, glass);
                int sector = Mathf.RoundToInt(Mathf.Atan2(dz, dx) / (Mathf.PI * 2f) * 12f + 12f) % 12;
                if (r > 0.86f && r <= 0.98f && sector % 2 == 0 && Mathf.Abs(Mathf.Atan2(dz, dx) / (Mathf.PI * 2f) * 12f - Mathf.Round(Mathf.Atan2(dz, dx) / (Mathf.PI * 2f) * 12f)) < 0.2f)
                { glow.Set(x, 4, z, lamp); glow.Set(x, 5, z, lamp); }                     // rim lights
            }
            var pivot = new Vector3(c, 5f, c);
            Part(go.transform, "Hull", SmoothModelMesher.Build(hull, 0.065f, pivot, 0.85f), universe.SharedMaterial);
            var lights = Part(go.transform, "Glow", SmoothModelMesher.Build(glow, 0.065f, pivot, 0.7f), universe.EmissiveMaterial);
            lights.transform.localPosition = new Vector3(0f, 0.002f, 0f);

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            light.type = LightType.Point; light.range = 14f; light.intensity = 4f; light.shadows = LightShadows.None;
            light.color = visitorIndex % 3 == 0 ? new Color(0.5f, 1f, 0.6f) : visitorIndex % 3 == 1 ? new Color(1f, 0.5f, 0.95f) : new Color(1f, 0.9f, 0.5f);

            var s = go.AddComponent<AlienSaucer>();
            s.planet = planet; s.visitorIndex = visitorIndex; s._light = light; s._lights = lights.transform;
            s._axis = new Vector3(Noise.Hash01(seed, 1, 0, 7) - 0.5f, 1f, Noise.Hash01(seed, 2, 0, 7) - 0.5f).normalized;
            s._basis = Vector3.Cross(s._axis, Vector3.right).normalized;
            if (s._basis.sqrMagnitude < 0.5f) s._basis = Vector3.Cross(s._axis, Vector3.forward).normalized;
            s._angle = Noise.Hash01(seed, 3, 0, 7) * 360f;
            s._phase = Noise.Hash01(seed, 4, 0, 7) * 10f;
            s.cruiseAltitude += Noise.Hash01(seed, 5, 0, 7) * 25f;
            s.Current = State.Cruise;
            s.transform.position = s.CruisePoint();
            return s;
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

        public bool IsAvailable => Current == State.Cruise;

        /// <summary>Fly to the player and call back once hovering in front of them.</summary>
        public void Visit(Transform player, System.Action onArrived)
        {
            _player = player; _onArrived = onArrived;
            Current = State.Approach; _stateTime = 0f;
        }

        /// <summary>Tag along behind the player for good.</summary>
        public void Follow(Transform player)
        {
            _player = player;
            Current = State.Follow; _stateTime = 0f;
        }

        /// <summary>Stretch, flash and vanish; reappears cruising somewhere else a little later.</summary>
        public void WarpOut()
        {
            Current = State.Warp; _stateTime = 0f;
            _warpForward = transform.forward;
            VoxelEffects.SpawnFlash(transform.position, 3f, 20f, 0.4f);
        }

        private Vector3 CruisePoint()
        {
            float wobble = Mathf.Sin(Time.time * 0.3f + _phase) * 6f + _altitudeWobble;
            Vector3 dir = Quaternion.AngleAxis(_angle, _axis) * _basis;
            float lift = Mathf.Sin(_angle * Mathf.Deg2Rad * 3f + _phase) * 0.25f;
            dir = (dir + _axis * lift).normalized;
            return planet.Center + dir * (planet.Radius + planet.def.terrainAmplitude + cruiseAltitude + wobble);
        }

        private Vector3 HoverPoint()
        {
            if (_player == null) return transform.position;
            var cam = Camera.main != null ? Camera.main.transform : _player;
            Vector3 up = _player.up;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = _player.forward;
            return _player.position + fwd * 5.5f + up * 3.2f;
        }

        private Vector3 FollowPoint()
        {
            Vector3 up = _player.up;
            var cam = Camera.main != null ? Camera.main.transform : _player;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = _player.forward;
            Vector3 right = Vector3.Cross(up, fwd);
            // Off to one side and a little ahead, high enough to be seen over the shoulder.
            return _player.position + fwd * 2.5f + right * (3.5f * _followSide) + up * (3.4f + Mathf.Sin(Time.time * 0.9f + _phase) * 0.3f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _stateTime += dt;
            _lights.Rotate(0f, 120f * dt, 0f, Space.Self);
            _light.intensity = 3.5f + Mathf.Sin(Time.time * 7f + _phase) * 1f;

            switch (Current)
            {
                case State.Cruise:
                {
                    float radius = planet.Radius + cruiseAltitude;
                    _angle += cruiseSpeed / radius * Mathf.Rad2Deg * dt;
                    Vector3 next = CruisePoint();
                    Vector3 vel = next - transform.position;
                    transform.position = next;
                    Vector3 up = (next - planet.Center).normalized;
                    if (vel.sqrMagnitude > 1e-6f)
                    {
                        var look = Quaternion.LookRotation(Vector3.ProjectOnPlane(vel, up).normalized, up) * Quaternion.Euler(0f, 0f, 18f);
                        transform.rotation = Quaternion.Slerp(transform.rotation, look, 2f * dt);
                    }
                    break;
                }
                case State.Approach:
                {
                    if (_player == null) { Current = State.Cruise; break; }
                    Vector3 goal = HoverPoint();
                    float speed = Mathf.Min(approachSpeed, 6f + Vector3.Distance(transform.position, goal) * 0.6f);
                    transform.position = Vector3.MoveTowards(transform.position, goal, speed * dt) + planet.Velocity * dt;
                    FacePlayer(dt);
                    if ((transform.position - goal).sqrMagnitude < 1f || _stateTime > 40f)
                    {
                        Current = State.Hover; _stateTime = 0f;
                        _onArrived?.Invoke(); _onArrived = null;
                    }
                    break;
                }
                case State.Hover:
                {
                    Vector3 goal = HoverPoint() + _player.up * Mathf.Sin(Time.time * 1.5f + _phase) * 0.25f;
                    transform.position = Vector3.Lerp(transform.position, goal, 2.5f * dt) + planet.Velocity * dt;
                    FacePlayer(dt);
                    break;
                }
                case State.Follow:
                {
                    if (_player == null) { Current = State.Cruise; break; }
                    if (Time.time > _nextSideSwap) { _nextSideSwap = Time.time + Random.Range(25f, 60f); _followSide = -_followSide; }
                    Vector3 goal = FollowPoint();
                    float far = Vector3.Distance(transform.position, goal);
                    if (far > 60f) transform.position = goal;                      // player shuttled away: catch up instantly
                    transform.position = Vector3.SmoothDamp(transform.position, goal, ref _followVel, 0.9f, 30f, dt);
                    Vector3 up = _player.up;
                    Vector3 fwd = Vector3.ProjectOnPlane(_followVel.sqrMagnitude > 1f ? _followVel : (_player.position - transform.position), up);
                    if (DialogueSystem.Active) fwd = Vector3.ProjectOnPlane(_player.position - transform.position, up);
                    if (fwd.sqrMagnitude > 0.01f)
                    {
                        float bank = Mathf.Clamp(Vector3.Dot(_followVel, Vector3.Cross(up, fwd.normalized)) * 3f, -20f, 20f);
                        var look = Quaternion.LookRotation(fwd.normalized, up) * Quaternion.Euler(6f, 0f, bank);
                        transform.rotation = Quaternion.Slerp(transform.rotation, look, 2.5f * dt);
                    }
                    break;
                }
                case State.Warp:
                {
                    float t = _stateTime / 0.45f;
                    if (t < 1f)
                    {
                        transform.localScale = new Vector3(Mathf.Lerp(1f, 0.25f, t), Mathf.Lerp(1f, 0.25f, t), Mathf.Lerp(1f, 10f, t * t));
                        transform.position += _warpForward * (t * 40f * dt);
                    }
                    else
                    {
                        transform.localScale = Vector3.one;
                        SetVisible(false);
                        Current = State.Hidden; _hiddenUntil = Time.time + 25f;
                    }
                    break;
                }
                case State.Hidden:
                    if (Time.time >= _hiddenUntil)
                    {
                        _angle += 140f + Random.value * 80f;
                        transform.position = CruisePoint();
                        SetVisible(true);
                        Current = State.Cruise;
                    }
                    break;
            }
        }

        private void FacePlayer(float dt)
        {
            Vector3 up = _player.up;
            Vector3 fwd = Vector3.ProjectOnPlane(_player.position - transform.position, up);
            if (fwd.sqrMagnitude < 0.01f) return;
            var look = Quaternion.LookRotation(fwd.normalized, up) * Quaternion.Euler(8f, 0f, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, 3f * dt);
        }

        private void SetVisible(bool visible)
        {
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = visible;
            _light.enabled = visible;
        }
    }
}
