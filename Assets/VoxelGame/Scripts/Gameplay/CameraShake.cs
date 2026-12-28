using UnityEngine;

namespace VoxelGame.Gameplay
{
    /// <summary>Offsets the camera a little when something explodes nearby. Lives on the Camera itself.</summary>
    public class CameraShake : MonoBehaviour
    {
        public float maxOffset = 0.25f;
        public float decay = 2.5f;

        private float _trauma;

        private void OnEnable() => Dynamite.Exploded += OnExploded;
        private void OnDisable() => Dynamite.Exploded -= OnExploded;

        private void OnExploded(Vector3 position, float radius)
        {
            float d = Vector3.Distance(transform.position, position);
            float falloff = Mathf.Clamp01(1f - d / (radius * 5f));
            _trauma = Mathf.Clamp01(_trauma + falloff);
        }

        private void Update()
        {
            if (_trauma <= 0f) { transform.localPosition = Vector3.zero; return; }
            float shake = _trauma * _trauma;
            float t = Time.time * 40f;
            transform.localPosition = new Vector3(
                (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f,
                (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f,
                0f) * (maxOffset * shake);
            _trauma = Mathf.Max(0f, _trauma - decay * Time.deltaTime);
        }
    }
}
