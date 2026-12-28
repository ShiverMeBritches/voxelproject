using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// First-person physics capsule that works on small round planets and in open space. Near a planet (or on
    /// the mothership deck) the body aligns to the local "up" and walks, jumps and hovers on the jetpack; in
    /// zero-G it flies freely with the jetpack.
    /// The body itself only ever rotates to follow gravity (in FixedUpdate, through the rigidbody). Mouse look
    /// lives entirely on the camera pivot (yaw and pitch) so it updates every rendered frame and never fights
    /// the rigidbody's interpolation, which used to make the view stick after a teleport.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public class SpacePlayerController : MonoBehaviour
    {
        public enum Mode { Walking, Jetpack, ShipDeck }

        public Transform cameraPivot;
        public float walkSpeed = 5f;
        public float sprintSpeed = 8.5f;
        public float jumpSpeed = 6f;
        public float jetThrust = 16f;
        public float jetMaxSpeed = 24f;
        public float spaceDrag = 0.7f;
        public float lookSensitivity = 0.1f;
        public float alignSpeed = 6f;
        public bool inputEnabled = true;

        public Rigidbody Body { get; private set; }
        public bool IsGrounded { get; private set; }
        public bool InGravity { get; private set; }
        public Mode CurrentMode { get; private set; }
        public Planet GravityPlanet { get; private set; }
        public float GravityStrength { get; private set; }
        public Vector3 Velocity => Body.linearVelocity;
        public Mothership Ship { get; set; }
        public float Pitch { get; private set; }
        public float Yaw { get; private set; }

        /// <summary>Where the player is looking, flattened onto the ground plane.</summary>
        public Vector3 LookForward
        {
            get
            {
                Vector3 f = Quaternion.AngleAxis(Yaw, transform.up) * transform.forward;
                return f.sqrMagnitude > 1e-6f ? f.normalized : transform.forward;
            }
        }
        public Vector3 LookRight => Vector3.Cross(transform.up, LookForward);

        private CapsuleCollider _capsule;
        private Vector3 _gravityDir;
        private bool _jumpQueued;
        private int _settleFrames;

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            Body.useGravity = false;
            Body.constraints = RigidbodyConstraints.FreezeRotation;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Body.mass = 80f;
            Body.linearDamping = 0f;
            Body.angularDamping = 0f;
        }

        private void Start() => LockCursor(true);

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Update()
        {
            if (GameInput.ToggleCursor) LockCursor(false);
            else if (Cursor.lockState != CursorLockMode.Locked && GameInput.AnyClick) LockCursor(true);

            if (!inputEnabled || Cursor.lockState != CursorLockMode.Locked) return;
            if (GameInput.JumpPressed) _jumpQueued = true;
            Vector2 look = GameInput.LookDelta * lookSensitivity;
            // Ignore the odd huge delta the mouse reports right after a teleport or focus change.
            if (look.sqrMagnitude > 90f * 90f) look = Vector2.zero;
            Yaw = Mathf.Repeat(Yaw + look.x, 360f);
            Pitch = Mathf.Clamp(Pitch - look.y, -89f, 89f);
            ApplyLook();
        }

        private void ApplyLook()
        {
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(Pitch, Yaw, 0f);
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (_settleFrames > 0 && --_settleFrames == 0) Body.interpolation = RigidbodyInterpolation.Interpolate;
            ComputeGravity();
            if (Body.isKinematic) { IsGrounded = false; return; }   // parked while the universe loads

            // Align the body to local up (or keep the current orientation in zero-G).
            Vector3 targetUp = InGravity ? -_gravityDir : transform.up;
            Quaternion target = AlignUp(transform.rotation, targetUp);
            Body.MoveRotation(Quaternion.Slerp(transform.rotation, target, Mathf.Clamp01(alignSpeed * dt)));

            Vector3 up = transform.up;
            IsGrounded = InGravity && Physics.SphereCast(transform.position + up * (_capsule.radius + 0.05f), _capsule.radius * 0.9f, -up,
                out _, 0.25f, ~0, QueryTriggerInteraction.Ignore);

            Vector3 vel = Body.linearVelocity;
            bool canControl = inputEnabled && Cursor.lockState == CursorLockMode.Locked;
            Vector2 move = canControl ? GameInput.Move : Vector2.zero;
            bool jumpHeld = canControl && GameInput.JumpHeld;
            bool jumpPressed = canControl && _jumpQueued;
            _jumpQueued = false;
            bool down = canControl && GameInput.DescendHeld;
            float speed = canControl && GameInput.Sprint ? sprintSpeed : walkSpeed;

            if (InGravity)
            {
                bool onShip = Ship != null && Ship.IsInGravityZone(transform.position);
                CurrentMode = onShip ? Mode.ShipDeck : Mode.Walking;
                // Work relative to the ground we stand on: moons orbit and the ship rides along with them.
                Vector3 ground = onShip ? Ship.Velocity : GravityPlanet != null ? GravityPlanet.Velocity : Vector3.zero;
                vel -= ground;
                float vertical = Vector3.Dot(vel, up);
                Vector3 planar = vel - up * vertical;
                Vector3 fwd = LookForward, right = LookRight;
                Vector3 desired = (right * move.x + fwd * move.y) * speed;
                if (IsGrounded)
                {
                    planar = Vector3.MoveTowards(planar, desired, 70f * dt);
                    if (jumpPressed) vertical = jumpSpeed;
                }
                else
                {
                    planar = Vector3.MoveTowards(planar, desired, 18f * dt);
                    if (jumpHeld) vertical += jetThrust * dt;          // jetpack hover / climb
                    if (down) vertical -= jetThrust * 0.6f * dt;
                }
                vertical -= GravityStrength * dt;
                Body.linearVelocity = planar + up * vertical + ground;
            }
            else
            {
                CurrentMode = Mode.Jetpack;
                Transform cam = cameraPivot != null ? cameraPivot : transform;
                Vector3 thrust = cam.forward * move.y + cam.right * move.x + up * ((jumpHeld ? 1f : 0f) - (down ? 1f : 0f));
                if (thrust.sqrMagnitude > 1f) thrust.Normalize();
                vel += thrust * (jetThrust * (GameInput.Sprint && canControl ? 1.8f : 1f)) * dt;
                vel -= vel * Mathf.Clamp01(spaceDrag * dt);
                if (vel.magnitude > jetMaxSpeed) vel = vel.normalized * jetMaxSpeed;
                Body.linearVelocity = vel;
            }
        }

        /// <summary>Rotation that turns `rotation`'s up onto `up` by the shortest arc. When they point opposite
        /// ways (hopping to the far side of a planet) FromToRotation picks a random axis; spin about forward instead.</summary>
        private static Quaternion AlignUp(Quaternion rotation, Vector3 up)
        {
            Vector3 current = rotation * Vector3.up;
            float d = Vector3.Dot(current, up);
            if (d < -0.999f) return Quaternion.AngleAxis(180f, rotation * Vector3.forward) * rotation;
            return Quaternion.FromToRotation(current, up) * rotation;
        }

        private void ComputeGravity()
        {
            if (Ship != null && Ship.IsInGravityZone(transform.position))
            {
                _gravityDir = -Ship.transform.up;
                GravityStrength = Ship.artificialGravity;
                GravityPlanet = null;
                InGravity = true;
                return;
            }
            var universe = VoxelUniverse.Instance;
            if (universe == null) { InGravity = false; GravityStrength = 0f; return; }
            GravityStrength = universe.GravityAt(transform.position, out _gravityDir, out var planet);
            GravityPlanet = planet;
            InGravity = GravityStrength > 0.3f;
        }

        /// <summary>Set the camera pitch directly (debug tools, cutscenes).</summary>
        public void SetPitch(float pitch)
        {
            Pitch = Mathf.Clamp(pitch, -89f, 89f);
            ApplyLook();
        }

        /// <summary>Move the player instantly, facing a direction with a given up.</summary>
        public void Teleport(Vector3 position, Vector3 up, Vector3 forward)
        {
            forward = Vector3.ProjectOnPlane(forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(Vector3.right, up);
            var rot = Quaternion.LookRotation(forward.normalized, up);

            // Interpolation would smear the view from the old spot to the new one over the next physics step.
            Body.interpolation = RigidbodyInterpolation.None;
            _settleFrames = 2;
            Body.position = position;
            Body.rotation = rot;
            transform.SetPositionAndRotation(position, rot);
            if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
            Physics.SyncTransforms();
            _gravityDir = -up;
            Pitch = 0f;
            Yaw = 0f;
            ApplyLook();
        }
    }
}
