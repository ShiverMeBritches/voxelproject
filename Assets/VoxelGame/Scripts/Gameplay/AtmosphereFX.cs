using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Dust in the air. One particle system for puffs (kicked up by boots, cuts, shots and blasts, coloured by
    /// the material that was disturbed) and one for faint motes that drift around the player. Physics gravity
    /// is zero in this game so particles hang and drift instead of falling, which is the low-gravity feel.
    /// </summary>
    public class AtmosphereFX : MonoBehaviour
    {
        public static AtmosphereFX Instance { get; private set; }

        public SpacePlayerController player;
        [Tooltip("Motes per second drifting around the player.")]
        public float moteRate = 10f;
        public float footstepInterval = 0.13f;

        private ParticleSystem _puffs, _motes;
        private float _nextStep;
        private static Texture2D _softDot;

        private void Awake()
        {
            Instance = this;
            _puffs = MakeSystem("DustPuffs", 2500, false);
            _motes = MakeSystem("DustMotes", 1200, true);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private static Texture2D SoftDot()
        {
            if (_softDot != null) return _softDot;
            const int n = 32;
            _softDot = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "SoftDot" };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            _softDot.SetPixels32(px); _softDot.Apply(true, true);
            return _softDot;
        }

        private ParticleSystem MakeSystem(string name, int max, bool motes)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = 0f;
            main.startLifetime = motes ? new ParticleSystem.MinMaxCurve(6f, 11f) : new ParticleSystem.MinMaxCurve(2.5f, 5f);
            main.startSize = motes ? new ParticleSystem.MinMaxCurve(0.015f, 0.04f) : new ParticleSystem.MinMaxCurve(0.03f, 0.11f);
            main.startSpeed = 0f;
            main.playOnAwake = false;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true; lim.dampen = motes ? 0.05f : 0.35f; lim.limit = 0.6f;
            var noise = ps.noise;
            noise.enabled = true; noise.strength = motes ? 0.08f : 0.25f; noise.frequency = 0.4f; noise.scrollSpeed = 0.2f;

            var r = ps.GetComponent<ParticleSystemRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Unlit")) { name = name + " (runtime)" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", SoftDot());
            mat.mainTexture = SoftDot();
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            r.material = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingFudge = motes ? 10f : 0f;
            ps.Play();
            return ps;
        }

        /// <summary>A burst of dust at a point, drifting away from the surface. Colour is the disturbed material.</summary>
        public void Puff(Vector3 position, Vector3 up, int count, Color color, float speed = 1f, float spread = 0.3f)
        {
            if (_puffs == null) return;
            var ep = new ParticleSystem.EmitParams();
            Color c = new Color(color.r * 1.15f, color.g * 1.1f, color.b, 0.75f);
            for (int i = 0; i < count; i++)
            {
                ep.position = position + Random.insideUnitSphere * spread;
                ep.velocity = (up * Random.Range(0.4f, 1f) + Random.insideUnitSphere * 0.7f) * speed;
                ep.startColor = c * Random.Range(0.8f, 1.1f);
                _puffs.Emit(ep, 1);
            }
        }

        /// <summary>Dust from the terrain under a point (looks up what block is there).</summary>
        public void PuffFromGround(VoxelUniverse universe, Vector3 position, Vector3 up, int count, float speed = 1f, float spread = 0.3f)
        {
            byte id = universe.GetBlockAtWorld(position - up * 0.3f, out _);
            if (id == 0) id = universe.GetBlockAtWorld(position - up * 0.8f, out _);
            Color c = id != 0 ? universe.GetDefinition(id).sideColor : new Color(0.5f, 0.45f, 0.4f);
            Puff(position, up, count, c, speed, spread);
        }

        private void Update()
        {
            var universe = VoxelUniverse.Instance;
            if (universe == null || player == null) return;
            Vector3 up = player.transform.up;

            // Boots kicking up dust while walking.
            Vector3 ground = player.GravityPlanet != null ? player.GravityPlanet.Velocity : Vector3.zero;
            float speed = Vector3.ProjectOnPlane(player.Velocity - ground, up).magnitude;
            if (player.IsGrounded && player.CurrentMode == SpacePlayerController.Mode.Walking && speed > 0.8f && Time.time >= _nextStep)
            {
                _nextStep = Time.time + footstepInterval / Mathf.Clamp(speed / 4f, 0.6f, 2f);
                Vector3 foot = player.transform.position + up * 0.08f - Vector3.ProjectOnPlane(player.Velocity - ground, up).normalized * 0.2f;
                PuffFromGround(universe, foot, up, 3, 0.6f, 0.2f);
            }

            // Motes drifting around the player.
            if (_motes != null)
            {
                float rate = moteRate * (player.InGravity ? 1f : 0.4f) * Time.deltaTime;
                int n = Mathf.FloorToInt(rate) + (Random.value < rate - Mathf.Floor(rate) ? 1 : 0);
                var ep = new ParticleSystem.EmitParams();
                for (int i = 0; i < n; i++)
                {
                    ep.position = player.transform.position + Random.insideUnitSphere * 9f + up * 1.5f;
                    ep.velocity = Random.insideUnitSphere * 0.15f + up * 0.03f;
                    ep.startColor = new Color(0.9f, 0.85f, 0.75f, Random.Range(0.18f, 0.4f));
                    _motes.Emit(ep, 1);
                }
            }
        }
    }
}
