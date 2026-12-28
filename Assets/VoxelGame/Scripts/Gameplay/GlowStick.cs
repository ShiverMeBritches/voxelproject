using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>A thrown chemical light: a rounded emissive stick with a point light that falls under planet gravity and fades out after a few minutes.</summary>
    public class GlowStick : MonoBehaviour
    {
        public const string ItemId = "Glow Stick";
        public float lifetime = 240f;
        public float fadeSeconds = 30f;

        private static Mesh _mesh;
        private Light _light;
        private float _age, _intensity;

        /// <summary>Shared rounded stick mesh (also used by the view model while it is in the hand).</summary>
        public static Mesh GetMesh(VoxelUniverse universe)
        {
            if (_mesh != null) return _mesh;
            int tile = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.Green);
            int cap = TextureAtlasGenerator.PaletteTile(universe.database, PaletteColor.LightGrey);
            var m = new VoxelModel(2, 9, 2);
            m.Fill(0, 0, 0, 1, 8, 1, tile);
            m.Fill(0, 0, 0, 1, 0, 1, cap);
            m.Fill(0, 8, 0, 1, 8, 1, cap);
            _mesh = m.BuildSmoothMesh(0.04f, new Vector3(1f, 4.5f, 1f), 2, 0.7f);
            return _mesh;
        }

        public static GlowStick Spawn(VoxelUniverse universe, Vector3 position, Vector3 velocity)
        {
            var go = new GameObject("Glow Stick");
            go.transform.position = position;
            go.transform.rotation = Random.rotation;
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(universe);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = universe.EmissiveMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.08f, 0.36f, 0.08f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 1f;
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * 6f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            go.AddComponent<GravityBody>();

            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(go.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.55f, 1f, 0.6f);
            light.range = 34f;
            light.intensity = 14f;
            light.shadows = LightShadows.None;

            var stick = go.AddComponent<GlowStick>();
            stick._light = light;
            stick._intensity = light.intensity;
            return stick;
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_age >= lifetime) { Destroy(gameObject); return; }
            float left = lifetime - _age;
            if (left < fadeSeconds && _light != null) _light.intensity = _intensity * (left / fadeSeconds);
        }
    }
}
