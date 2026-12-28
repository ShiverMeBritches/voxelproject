using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Makes a rigidbody fall toward the nearest planet (or the mothership deck). Used by debris, dynamite,
    /// glow sticks, chunks and pods. Also owns the two things that keep small fast objects from vanishing into
    /// the ground: speculative continuous collision, and a voxel check that cooks collision around the object
    /// and pushes it back out of the terrain if it ever ends up inside.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class GravityBody : MonoBehaviour
    {
        public float scale = 1f;
        [Tooltip("Seconds between voxel checks.")]
        public float guardInterval = 0.2f;

        private Rigidbody _rb;
        private float _nextGuard;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.useGravity = false;
            if (_rb.collisionDetectionMode == CollisionDetectionMode.Discrete)
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _nextGuard = Time.time + Random.Range(0f, guardInterval);
        }

        private void FixedUpdate()
        {
            if (_rb.isKinematic) return;
            var ship = Mothership.Instance;
            if (ship != null && ship.IsInGravityZone(transform.position))
            {
                _rb.AddForce(-ship.transform.up * (ship.artificialGravity * scale), ForceMode.Acceleration);
                return;
            }
            var universe = VoxelUniverse.Instance;
            if (universe == null) return;
            float g = universe.GravityAt(transform.position, out var dir, out _);
            if (g > 0f) _rb.AddForce(dir * (g * scale), ForceMode.Acceleration);

            if (Time.time >= _nextGuard)
            {
                _nextGuard = Time.time + guardInterval;
                // Make sure the ground under us (and just ahead of us) has collision cooked.
                Vector3 ahead = transform.position + _rb.linearVelocity * (guardInterval * 1.5f);
                universe.EnsureCollidersAround(ahead, 3f);
                if (universe.PushOutOfTerrain(transform.position, out var safe))
                {
                    _rb.position = safe;
                    transform.position = safe;
                    _rb.linearVelocity = Vector3.zero;
                }
            }
        }
    }
}
