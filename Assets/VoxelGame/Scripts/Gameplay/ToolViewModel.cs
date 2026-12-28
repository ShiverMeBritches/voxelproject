using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// The player's arms and whatever they hold, under the camera so they follow the view. Two suit arms with
    /// green alien hands stretch from off-screen shoulders to wherever the hands need to be: on a weapon's grip
    /// and fore-grip, around a throwable, or hanging empty. Everything is voxel-built and meshed smooth.
    /// Throwing plays a wind-up and swing; the caller releases the object at the moment the hand snaps forward.
    /// </summary>
    public class ToolViewModel : MonoBehaviour
    {
        [Header("Weapon pose")]
        public Vector3 weaponPosition = new Vector3(0.26f, -0.26f, 0.42f);
        public Vector3 weaponEuler = Vector3.zero;
        public float weaponVoxel = 0.03f;

        [Header("Throwable pose")]
        public Vector3 throwablePosition = new Vector3(0.30f, -0.22f, 0.46f);
        public Vector3 throwableEuler = new Vector3(-20f, 10f, -70f);

        [Header("Arms")]
        public Vector3 rightShoulder = new Vector3(0.40f, -0.52f, -0.08f);
        public Vector3 leftShoulder = new Vector3(-0.40f, -0.54f, -0.08f);
        public float armVoxel = 0.028f;

        [Header("Bob")]
        public float bobAmount = 0.015f;
        public float bobSpeed = 9f;
        public SpacePlayerController controller;

        public Vector3 MuzzleWorld => _item.TransformPoint(_muzzleLocal);
        public bool IsWeapon => _weapon != null;
        public float ReleaseDelay => 0.22f;

        private Transform _item;
        private MeshFilter _itemFilter;
        private MeshRenderer _itemRenderer;
        private WeaponDefinition _weapon;
        private Mesh _throwableMesh;
        private float _throwableScale = 1f;
        private float _bobPhase, _kick, _throwTime = -1f;
        private bool _throwHeavy;
        private Vector3 _muzzleLocal;
        private Transform _rightArm, _leftArm;
        private float _armLength;
        private Material _heldMaterial;
        private LineRenderer _beam;
        private Light _impactLight;
        private Vector3 _rightTarget, _leftTarget, _rightCurrent, _leftCurrent;

        private void Awake()
        {
            var go = new GameObject("HeldItem");
            _item = go.transform;
            _item.SetParent(transform, false);
            _itemFilter = go.AddComponent<MeshFilter>();
            _itemRenderer = go.AddComponent<MeshRenderer>();
            _itemRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _itemRenderer.receiveShadows = false;

            var beamGo = new GameObject("LaserBeam");
            beamGo.transform.SetParent(transform, false);
            _beam = beamGo.AddComponent<LineRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            var beamColor = new Color(0.3f, 1f, 1.2f) * 3f;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", beamColor); else mat.color = beamColor;
            _beam.material = mat;
            _beam.positionCount = 2;
            _beam.useWorldSpace = true;
            _beam.widthMultiplier = 0.045f;
            _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _beam.enabled = false;

            var lightGo = new GameObject("LaserImpact");
            lightGo.transform.SetParent(transform, false);
            _impactLight = lightGo.AddComponent<Light>();
            _impactLight.type = LightType.Point; _impactLight.color = new Color(0.4f, 0.95f, 1f); _impactLight.range = 6f; _impactLight.intensity = 6f;
            _impactLight.shadows = LightShadows.None;
            _impactLight.enabled = false;
        }

        private void EnsureBuilt()
        {
            var universe = VoxelUniverse.Instance;
            if (universe == null) return;
            if (_heldMaterial == null)
            {
                _heldMaterial = new Material(universe.SharedMaterial) { name = "HeldItem (runtime)" };
                if (_heldMaterial.HasProperty("_Smoothness")) _heldMaterial.SetFloat("_Smoothness", 0.55f);
                if (_heldMaterial.HasProperty("_Metallic")) _heldMaterial.SetFloat("_Metallic", 0.45f);
            }
            if (_itemRenderer.sharedMaterial != _heldMaterial) _itemRenderer.sharedMaterial = _heldMaterial;
            if (_rightArm == null)
            {
                var db = universe.database;
                int suit = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Orange);
                int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
                int skin = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Green);
                // An arm pointing along +z: sleeve, a cuff, then a chunky three-fingered hand.
                var m = new VoxelModel(7, 7, 19);
                m.Fill(1, 1, 0, 5, 5, 12, suit);
                m.Fill(0, 0, 12, 6, 6, 13, dark);               // cuff
                m.Fill(1, 1, 14, 5, 5, 16, skin);               // palm
                m.Fill(1, 2, 17, 2, 4, 18, skin);               // fingers
                m.Fill(4, 2, 17, 5, 4, 18, skin);
                m.Fill(0, 2, 14, 0, 4, 16, skin);               // thumb
                var mesh = SmoothModelMesher.Build(m, armVoxel, new Vector3(3.5f, 3.5f, 0f), 0.8f);
                _armLength = 19f * armVoxel;
                _rightArm = Arm("RightArm", mesh, universe.SharedMaterial);
                _leftArm = Arm("LeftArm", mesh, universe.SharedMaterial);
                _rightCurrent = _rightTarget = rightShoulder + new Vector3(0f, 0.05f, 0.5f);
                _leftCurrent = _leftTarget = leftShoulder + new Vector3(0f, 0.05f, 0.5f);
            }
        }

        private Transform Arm(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Show the continuous laser from the muzzle to a world point (or hide it).</summary>
        public void SetBeam(bool on, Vector3 end)
        {
            _beam.enabled = on;
            _impactLight.enabled = on;
            if (!on) return;
            Vector3 start = IsWeapon ? MuzzleWorld : transform.position;
            _beam.SetPosition(0, start);
            _beam.SetPosition(1, end);
            _beam.widthMultiplier = 0.035f + 0.02f * Mathf.PerlinNoise(Time.time * 30f, 0.5f);
            _impactLight.transform.position = end + (start - end).normalized * 0.25f;
        }

        private void Swap(Mesh mesh)
        {
            if (_itemFilter.sharedMesh != null && _itemFilter.sharedMesh != _throwableMesh) Destroy(_itemFilter.sharedMesh);
            _itemFilter.sharedMesh = mesh;
        }

        /// <summary>Tools are gone; this now just means empty hands.</summary>
        public void SetTool(ToolDefinition tool) => SetEmpty();

        public void SetWeapon(WeaponDefinition weapon)
        {
            EnsureBuilt();
            if (weapon == _weapon && _itemFilter.sharedMesh != null) return;
            _weapon = weapon; _throwableMesh = null;
            if (weapon == null) { Swap(null); return; }
            _item.localScale = Vector3.one;
            Swap(weapon.kind == WeaponKind.Rifle ? BuildRifle(weapon, weaponVoxel, out _muzzleLocal)
               : weapon.kind == WeaponKind.Laser ? BuildLaser(weapon, weaponVoxel, out _muzzleLocal)
               : BuildLauncher(weapon, weaponVoxel, out _muzzleLocal));
        }

        /// <summary>Hold a throwable (shared mesh, not destroyed on swap).</summary>
        public void SetThrowable(Mesh mesh, float scale = 1f)
        {
            EnsureBuilt();
            _weapon = null;
            if (_itemFilter.sharedMesh != null && _itemFilter.sharedMesh != _throwableMesh) Destroy(_itemFilter.sharedMesh);
            _throwableMesh = mesh; _throwableScale = scale;
            _itemFilter.sharedMesh = mesh;
            _item.localScale = Vector3.one * scale;
        }

        public void SetEmpty()
        {
            EnsureBuilt();
            _weapon = null;
            if (_itemFilter.sharedMesh != null && _itemFilter.sharedMesh != _throwableMesh) Destroy(_itemFilter.sharedMesh);
            _throwableMesh = null;
            _itemFilter.sharedMesh = null;
        }

        public void SetSwinging(bool swinging) { }

        /// <summary>Recoil impulse, 0..1.</summary>
        public void Kick(float amount) => _kick = Mathf.Clamp01(_kick + amount);

        /// <summary>Start a throw. Returns how long until the hand lets go (spawn the object then).</summary>
        public float PlayThrow(bool heavy)
        {
            _throwTime = 0f; _throwHeavy = heavy;
            return ReleaseDelay;
        }

        private static Mesh BuildLaser(WeaponDefinition w, float voxel, out Vector3 muzzle)
        {
            var m = new VoxelModel(3, 6, 16);
            m.Fill(0, 2, 2, 2, 4, 10, w.bodyTile);
            m.Fill(0, 3, 11, 2, 3, 13, w.bodyTile);
            m.Fill(1, 3, 12, 1, 3, 15, w.accentTile);
            m.Fill(0, 5, 4, 2, 5, 9, w.accentTile);
            m.Fill(1, 0, 5, 1, 1, 6, w.accentTile);
            m.Fill(0, 1, 0, 2, 2, 1, w.bodyTile);
            var pivot = new Vector3(1.5f, 0f, 6f);
            muzzle = (new Vector3(1.5f, 3.5f, 16f) - pivot) * voxel;
            return m.BuildSmoothMesh(voxel, pivot, 2, 0.7f);
        }

        private static Mesh BuildRifle(WeaponDefinition w, float voxel, out Vector3 muzzle)
        {
            var m = new VoxelModel(3, 6, 18);
            m.Fill(0, 2, 3, 2, 4, 12, w.bodyTile);
            m.Fill(1, 3, 13, 1, 3, 17, w.bodyTile);
            m.Fill(0, 4, 12, 2, 4, 14, w.accentTile);
            m.Fill(0, 1, 0, 2, 3, 2, w.accentTile);
            m.Fill(1, 0, 6, 1, 1, 7, w.accentTile);
            m.Fill(1, 0, 9, 1, 1, 10, w.bodyTile);
            m.Fill(1, 5, 7, 1, 5, 9, w.bodyTile);
            var pivot = new Vector3(1.5f, 0f, 6f);
            muzzle = (new Vector3(1.5f, 3.5f, 18f) - pivot) * voxel;
            return m.BuildSmoothMesh(voxel, pivot, 2, 0.7f);
        }

        private static Mesh BuildLauncher(WeaponDefinition w, float voxel, out Vector3 muzzle)
        {
            var m = new VoxelModel(3, 6, 20);
            m.Fill(0, 2, 0, 2, 4, 15, w.bodyTile);
            m.Fill(0, 1, 16, 2, 5, 19, w.accentTile);
            m.Fill(1, 0, 5, 1, 1, 6, w.accentTile);
            m.Fill(1, 5, 8, 1, 5, 10, w.accentTile);
            var pivot = new Vector3(1.5f, 0f, 6f);
            muzzle = (new Vector3(1.5f, 3.5f, 20f) - pivot) * voxel;
            return m.BuildSmoothMesh(voxel, pivot, 2, 0.7f);
        }

        private void Update()
        {
            EnsureBuilt();
            if (_rightArm == null) return;
            float dt = Time.deltaTime;
            float speed = controller != null ? Vector3.ProjectOnPlane(controller.Velocity, controller.transform.up).magnitude : 0f;
            bool grounded = controller == null || controller.IsGrounded;
            if (speed > 0.5f && grounded) _bobPhase += dt * bobSpeed * Mathf.Clamp(speed / 4.5f, 0.5f, 1.6f);
            Vector3 bob = new Vector3(Mathf.Sin(_bobPhase) * bobAmount, -Mathf.Abs(Mathf.Cos(_bobPhase)) * bobAmount, 0f) * Mathf.Clamp01(speed);
            _kick = Mathf.Max(0f, _kick - dt * 6f);

            // Throw animation offset for the throwing hand (and the item in it).
            Vector3 throwOffset = Vector3.zero;
            bool holdingItem = _throwableMesh != null;
            bool itemVisible = true;
            if (_throwTime >= 0f)
            {
                _throwTime += dt;
                float k = _throwHeavy ? 1.4f : 1f;
                if (_throwTime < 0.12f) throwOffset = Vector3.Lerp(Vector3.zero, new Vector3(0.06f, 0.16f, -0.22f) * k, _throwTime / 0.12f);
                else if (_throwTime < ReleaseDelay) throwOffset = Vector3.Lerp(new Vector3(0.06f, 0.16f, -0.22f) * k, new Vector3(-0.04f, 0.04f, 0.34f) * k, (_throwTime - 0.12f) / (ReleaseDelay - 0.12f));
                else if (_throwTime < 0.55f) { throwOffset = Vector3.Lerp(new Vector3(-0.04f, 0.04f, 0.34f) * k, Vector3.zero, (_throwTime - ReleaseDelay) / 0.33f); itemVisible = false; }
                else _throwTime = -1f;
                // Smooth the keyframes a touch.
                throwOffset = Vector3.Lerp(throwOffset, throwOffset, 1f);
            }

            if (_weapon != null)
            {
                _item.localPosition = weaponPosition + bob + new Vector3(0f, 0.01f, -0.07f) * _kick;
                _item.localRotation = Quaternion.Euler(weaponEuler) * Quaternion.Euler(-9f * _kick, 0f, 0f);
                _rightTarget = _item.localPosition + new Vector3(0.01f, -0.06f, -0.03f);
                _leftTarget = _item.localPosition + _item.localRotation * new Vector3(-0.05f, -0.05f, 0.30f);
            }
            else if (holdingItem)
            {
                _item.localPosition = throwablePosition + bob + throwOffset;
                _item.localRotation = Quaternion.Euler(throwableEuler) * Quaternion.Euler(throwOffset.z * -120f, 0f, 0f);
                _rightTarget = _item.localPosition + new Vector3(0f, -0.04f, -0.03f);
                _leftTarget = leftShoulder + new Vector3(0.02f, 0.05f, 0.42f) + (_throwHeavy ? throwOffset * 0.8f : Vector3.zero);
            }
            else
            {
                _item.localPosition = throwablePosition + bob + throwOffset;
                _rightTarget = rightShoulder + new Vector3(-0.02f, 0.06f, 0.46f) + bob + throwOffset;
                _leftTarget = leftShoulder + new Vector3(0.02f, 0.06f, 0.46f) + bob + (_throwHeavy ? throwOffset : Vector3.zero);
            }
            _itemRenderer.enabled = _itemFilter.sharedMesh != null && itemVisible;

            _rightCurrent = Vector3.Lerp(_rightCurrent, _rightTarget, 1f - Mathf.Exp(-22f * dt));
            _leftCurrent = Vector3.Lerp(_leftCurrent, _leftTarget, 1f - Mathf.Exp(-22f * dt));
            PoseArm(_rightArm, rightShoulder, _rightCurrent);
            PoseArm(_leftArm, leftShoulder, _leftCurrent);
        }

        /// <summary>Point an arm from its shoulder to a hand position (local to the camera), stretching to fit.</summary>
        private void PoseArm(Transform arm, Vector3 shoulder, Vector3 hand)
        {
            Vector3 d = hand - shoulder;
            float len = Mathf.Max(0.05f, d.magnitude);
            arm.localPosition = shoulder;
            arm.localRotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            arm.localScale = new Vector3(1f, 1f, len / _armLength);
        }
    }
}
