using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// The player's own body as seen from the first-person camera: a stubby cartoon spacesuit (torso with a
    /// backpack and chest panel, two legs with boots) built from voxels and meshed smooth. No head: the camera
    /// is the head. Legs swing with a simple walk cycle; arms live on the view model so they follow the aim.
    /// </summary>
    public class PlayerBody : MonoBehaviour
    {
        public SpacePlayerController controller;
        public float voxel = 0.05f;
        public float legSwing = 32f;

        private Transform _leftLeg, _rightLeg, _torso;
        private float _phase;
        private bool _built;

        private void Update()
        {
            if (!_built) { var u = VoxelUniverse.Instance; if (u != null) Build(u); return; }
            if (controller == null) return;
            float dt = Time.deltaTime;
            Vector3 up = controller.transform.up;
            Vector3 ground = controller.GravityPlanet != null ? controller.GravityPlanet.Velocity
                           : controller.CurrentMode == SpacePlayerController.Mode.ShipDeck && controller.Ship != null ? controller.Ship.Velocity : Vector3.zero;
            Vector3 planar = Vector3.ProjectOnPlane(controller.Velocity - ground, up);
            float speed = planar.magnitude;
            float target;
            if (controller.IsGrounded && speed > 0.4f)
            {
                _phase += dt * speed * 2.3f;
                target = Mathf.Sin(_phase) * legSwing;
            }
            else
            {
                _phase = Mathf.Repeat(_phase, Mathf.PI * 2f) * 0.9f;
                target = controller.InGravity ? -10f : -25f;         // legs trail a little in the air, more in space
            }
            float l = controller.IsGrounded && speed > 0.4f ? target : target;
            float r = controller.IsGrounded && speed > 0.4f ? -target : target;
            _leftLeg.localRotation = Quaternion.Slerp(_leftLeg.localRotation, Quaternion.Euler(l, 0f, 0f), 12f * dt);
            _rightLeg.localRotation = Quaternion.Slerp(_rightLeg.localRotation, Quaternion.Euler(r, 0f, 0f), 12f * dt);

            // The body yaws with the look direction so the chest faces where the player faces.
            float yaw = controller.Yaw;
            transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.Euler(0f, yaw, 0f), 10f * dt);
            // A slight forward lean while sprinting.
            _torso.localRotation = Quaternion.Slerp(_torso.localRotation, Quaternion.Euler(Mathf.Clamp(speed * 1.2f, 0f, 9f), 0f, 0f), 5f * dt);
        }

        private void Build(VoxelUniverse universe)
        {
            _built = true;
            var db = universe.database;
            int suit = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Orange);
            int dark = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Grey);
            int light = TextureAtlasGenerator.PaletteTile(db, PaletteColor.LightGrey);
            int cyan = TextureAtlasGenerator.PaletteTile(db, PaletteColor.Cyan);

            // Torso: x width, y up, z forward (+z = chest). Backpack on -z, chest panel on +z.
            // Kept short (top well below the camera) and set back so looking down shows chest and legs, not a wall.
            var torso = new VoxelModel(14, 11, 10);
            torso.Fill(2, 0, 4, 11, 9, 7, suit);                // chest and belly
            torso.Fill(2, 0, 4, 11, 1, 7, dark);                // belt
            torso.Fill(0, 7, 4, 1, 10, 7, suit);                // shoulders
            torso.Fill(12, 7, 4, 13, 10, 7, suit);
            torso.Fill(3, 1, 0, 10, 9, 3, light);               // backpack
            torso.Fill(4, 3, 0, 9, 7, 0, dark);                 // backpack panel
            torso.Fill(5, 5, 8, 8, 7, 9, dark);                 // chest unit
            torso.Fill(6, 6, 9, 7, 6, 9, cyan);                 // its light (plain tile, no glow)
            _torso = Part("Torso", SmoothModelMesher.Build(torso, voxel, new Vector3(7f, 0f, 6f), 0.8f), universe.SharedMaterial);
            _torso.localPosition = new Vector3(0f, 0.72f, -0.2f);   // chest front ends just behind the eyes

            _leftLeg = Leg(universe, suit, dark, "LeftLeg", new Vector3(-0.15f, 0.74f, -0.02f));
            _rightLeg = Leg(universe, suit, dark, "RightLeg", new Vector3(0.15f, 0.74f, -0.02f));
        }

        private Transform Leg(VoxelUniverse universe, int suit, int dark, string name, Vector3 local)
        {
            var m = new VoxelModel(5, 15, 9);
            m.Fill(0, 3, 1, 4, 14, 5, suit);                     // thigh and shin as one stubby tube
            m.Fill(0, 11, 1, 4, 12, 5, dark);                    // knee band
            m.Fill(0, 0, 0, 4, 2, 8, dark);                      // boot, toes well forward so they show when looking down
            var leg = Part(name, SmoothModelMesher.Build(m, voxel, new Vector3(2.5f, 15f, 3f), 0.8f), universe.SharedMaterial);
            leg.localPosition = local;
            return leg;
        }

        private Transform Part(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go.transform;
        }
    }
}
