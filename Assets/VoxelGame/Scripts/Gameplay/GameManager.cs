using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Boots a session: builds the mothership, parks it over the main planet, waits for that planet to mesh,
    /// then puts the player on the deck with their gear. N shuttles the player to the next body's surface,
    /// H returns them to the deck, F toggles the headlamp, Enter advances alien dialogue. A tether keeps the
    /// player within range of the main planet.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public VoxelUniverse universe;
        public SpacePlayerController player;
        public PlayerInteraction interaction;
        public Mothership ship;
        public Light headlamp;
        [Tooltip("Furthest the player may stray from the main planet before being pushed back.")]
        public float tetherRadius = 1500f;

        public bool IsReady { get; private set; }
        public bool ShowHelp { get; private set; } = true;
        public void ToggleHelp() => ShowHelp = !ShowHelp;
        public Planet MainPlanet { get; private set; }
        public Planet CurrentPlanet => ship != null ? ship.CurrentPlanet : null;

        private bool _gaveStartingItems;
        private int _shuttleIndex;
        private float _tetherMessageTime;

        private void Awake() => Instance = this;
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start()
        {
            if (universe == null) universe = VoxelUniverse.Instance;
            if (player == null) player = FindFirstObjectByType<SpacePlayerController>();
            if (interaction == null && player != null) interaction = player.GetComponent<PlayerInteraction>();
            if (ship == null) ship = FindFirstObjectByType<Mothership>();
            if (headlamp == null && player != null)
                foreach (var l in player.GetComponentsInChildren<Light>()) if (l.name == "Headlamp") headlamp = l;

            // The main planet is the largest body; the ship stays locked in orbit above it.
            int mainIndex = 0;
            for (int i = 1; i < universe.Planets.Count; i++) if (universe.Planets[i].Radius > universe.Planets[mainIndex].Radius) mainIndex = i;
            MainPlanet = universe.Planets.Count > 0 ? universe.Planets[mainIndex] : null;
            _shuttleIndex = mainIndex;

            ship.Build(universe);
            if (MainPlanet != null) ship.MoveToOrbit(MainPlanet, mainIndex);
            ship.lockTarget = player.transform;
            player.Ship = ship;
            player.inputEnabled = false;
            player.Body.isKinematic = true;
            player.Teleport(ship.DeckSpawnWorld, ship.transform.up, ship.DeckForward);
            universe.viewer = player.transform;
            universe.PlanetMeshed += p => p.CreateLandmarks(universe);
            var fx = FindFirstObjectByType<AtmosphereFX>();
            if (fx != null && fx.player == null) fx.player = player;
        }

        private void Update()
        {
            if (GameInput.ToggleHelp) ShowHelp = !ShowHelp;
            if (GameInput.ToggleLamp && headlamp != null) headlamp.enabled = !headlamp.enabled;

            if (!IsReady)
            {
                if (MainPlanet != null && !MainPlanet.IsMeshed) return;
                universe.EnsureCollidersAround(ship.DeckSpawnWorld, 40f);
                player.Body.isKinematic = false;
                player.Teleport(ship.DeckSpawnWorld, ship.transform.up, ship.DeckForward);
                player.inputEnabled = true;
                IsReady = true;
                if (!_gaveStartingItems && interaction != null) { interaction.GiveStartingItems(); _gaveStartingItems = true; }
                return;
            }

            DialogueSystem.Tick(Time.deltaTime);
            if (DialogueSystem.Active && GameInput.Confirm) DialogueSystem.Advance();
            if (GameInput.WarpNext) ShuttleToNext();
            if (GameInput.ReturnToShip) ReturnToShip();
            EnforceTether();
        }

        /// <summary>Hop to the next body's surface (near its north pole, facing the beacon).</summary>
        public void ShuttleToNext()
        {
            if (universe.Planets.Count == 0) return;
            _shuttleIndex = (_shuttleIndex + 1) % universe.Planets.Count;
            var body = universe.Planets[_shuttleIndex];
            if (!body.IsMeshed) { interaction?.ShowMessage($"{body.name} is still loading"); return; }
            Vector3 dir = (Vector3.up + Vector3.forward * 0.35f).normalized;
            TeleportPlayer(body.SurfacePoint(dir, 1.5f), dir, -Vector3.forward);
            interaction?.ShowMessage($"Shuttled to {body.name}  ({(body.IsMoon ? "moon" : "planet")})");
        }

        public void ReturnToShip()
        {
            universe.EnsureCollidersAround(ship.DeckSpawnWorld, 30f);
            player.Teleport(ship.DeckSpawnWorld, ship.transform.up, ship.DeckForward);
        }

        /// <summary>Teleport with the landing area's collision cooked first, so the player never falls through fresh terrain.</summary>
        public void TeleportPlayer(Vector3 position, Vector3 up, Vector3 forward)
        {
            universe.EnsureCollidersAround(position, 45f);
            player.Teleport(position, up, forward);
        }

        private void EnforceTether()
        {
            if (MainPlanet == null) return;
            Vector3 toCenter = MainPlanet.Center - player.transform.position;
            float dist = toCenter.magnitude;
            if (dist <= tetherRadius) return;
            player.Body.linearVelocity = toCenter.normalized * 25f;
            if (Time.time > _tetherMessageTime)
            {
                _tetherMessageTime = Time.time + 3f;
                interaction?.ShowMessage("Mothership tether limit reached: turning back");
            }
        }
    }
}
