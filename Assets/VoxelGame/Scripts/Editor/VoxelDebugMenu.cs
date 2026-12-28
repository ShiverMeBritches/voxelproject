using UnityEditor;
using UnityEngine;
using VoxelGame.Engine;
using VoxelGame.Gameplay;

namespace VoxelGame.EditorTools
{
    /// <summary>Play-mode helpers under Voxel Game/Debug: report state, teleport, dig, explode, warp, screenshot.</summary>
    public static class VoxelDebugMenu
    {
        private static VoxelUniverse Universe => VoxelUniverse.Instance != null ? VoxelUniverse.Instance : Object.FindFirstObjectByType<VoxelUniverse>();
        private static SpacePlayerController Player => Object.FindFirstObjectByType<SpacePlayerController>();
        private static PlayerInteraction Interaction => Object.FindFirstObjectByType<PlayerInteraction>();
        private static Camera Cam => Camera.main;

        private static bool Playing()
        {
            if (Application.isPlaying && Universe != null) return true;
            Debug.LogWarning("Voxel Debug: enter Play mode first.");
            return false;
        }

        [MenuItem("Voxel Game/Debug/Report State")]
        public static void ReportState()
        {
            if (!Playing()) return;
            var u = Universe; var pi = Interaction; var gm = GameManager.Instance; var p = Player;
            int sections = 0, verts = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                if (mf.sharedMesh != null && mf.name.StartsWith("Section")) { sections++; verts += mf.sharedMesh.vertexCount; }
            var sb = new System.Text.StringBuilder();
            sb.Append($"[VoxelDebug] ready={(gm != null && gm.IsReady)} pendingJobs={u.PendingJobs} sections={sections} verts={verts} fps~{1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0} time={Time.realtimeSinceStartup:0.0}s\n");
            sb.Append("  ").Append(u.DebugStats).Append('\n');
            if (u.Planets.Count > 0 && u.Planets[0].IsGenerated) sb.Append("  sync mesh test: ").Append(u.TimeOneSection(u.Planets[0])).Append('\n');
            foreach (var pl in u.Planets)
            {
                int allocated = 0;
                if (pl.Volume != null) for (int i = 0; i < pl.Volume.sectionSolid.Length; i++) if (!pl.Volume.IsUniform(i)) allocated++;
                sb.Append($"  {pl.name}: size={pl.Volume.size} sections={pl.Volume.sections}^3 allocated={allocated} ({allocated * 32 / 1024f:0.0} MB) generated={pl.IsGenerated} meshed={pl.IsMeshed} pending={pl.PendingMeshes} solid={pl.Volume.SolidCount} mined={pl.MinedFraction:P2}\n");
            }
            if (p != null) sb.Append($"  player={p.transform.position} mode={p.CurrentMode} grounded={p.IsGrounded} g={p.GravityStrength:0.0} vel={p.Velocity.magnitude:0.0}\n");
            if (pi != null) sb.Append($"  selected={(pi.Selected != null ? pi.Selected.itemId : "none")} slots={pi.Slots.Count} target={(pi.HasTarget ? u.GetDefinition(pi.Target.id).name + "@" + pi.Target.block : "none")}\n");
            var ship = Mothership.Instance;
            if (ship != null)
            {
                sb.Append($"  ship={ship.transform.position} orbiting={(ship.CurrentPlanet != null ? ship.CurrentPlanet.name : "-")} cargo:");
                foreach (var id in ship.Cargo.Order) sb.Append(' ').Append(id).Append(" x").Append(ship.Cargo.Count(id));
                sb.Append('\n');
            }
            int sticks = 0, buried = 0;
            foreach (var g in Object.FindObjectsByType<GlowStick>(FindObjectsSortMode.None))
            {
                sticks++;
                // Buried = at least two voxels deep (resting on the rounded surface can put the centre one voxel in).
                Vector3 pos = g.transform.position;
                var pl = u.PlanetContaining(pos);
                if (pl == null) continue;
                Vector3 up = (pos - pl.Center).normalized;
                if (u.GetBlockAtWorld(pos, out _) != 0 && u.GetBlockAtWorld(pos + up * u.voxelSize, out _) != 0 && u.GetBlockAtWorld(pos + up * u.voxelSize * 2f, out _) != 0) buried++;
            }
            sb.Append($"  glow sticks={sticks} buried (3+ voxels deep)={buried} rescues={u.FallThroughRescues}");
            Debug.Log(sb.ToString());
        }

        [MenuItem("Voxel Game/Debug/Teleport: Ship Deck")]
        public static void ToShip() { if (Playing()) GameManager.Instance.ReturnToShip(); }

        private static void ToPlanetSurface(int index)
        {
            if (!Playing()) return;
            var u = Universe;
            if (index >= u.Planets.Count) { Debug.Log("[VoxelDebug] no such planet"); return; }
            var planet = u.Planets[index];
            Vector3 dir = (Vector3.up + Vector3.forward * 0.3f).normalized;
            Vector3 pos = planet.SurfacePoint(dir, 1.2f);
            GameManager.Instance.TeleportPlayer(pos, dir, Vector3.Cross(dir, Vector3.right));
            Debug.Log($"[VoxelDebug] teleported to {planet.name} surface at {pos}");
        }

        [MenuItem("Voxel Game/Debug/Teleport: Planet 1 Surface")] public static void ToPlanet1() => ToPlanetSurface(0);
        [MenuItem("Voxel Game/Debug/Teleport: Planet 2 Surface")] public static void ToPlanet2() => ToPlanetSurface(1);
        [MenuItem("Voxel Game/Debug/Teleport: Planet 3 Surface")] public static void ToPlanet3() => ToPlanetSurface(2);

        [MenuItem("Voxel Game/Debug/Look Down 35")]
        public static void LookDown() { if (Playing()) Player.SetPitch(35f); }

        [MenuItem("Voxel Game/Debug/Look Level")]
        public static void LookLevel() { if (Playing()) Player.SetPitch(0f); }

        [MenuItem("Voxel Game/Debug/Look Down 75")]
        public static void LookDownSteep() { if (Playing()) Player.SetPitch(75f); }

        [MenuItem("Voxel Game/Debug/Toggle Help Panel")]
        public static void ToggleHelp() { if (Playing()) GameManager.Instance.ToggleHelp(); }

        [MenuItem("Voxel Game/Debug/Shuttle To Next Body")]
        public static void Warp() { if (Playing()) GameManager.Instance.ShuttleToNext(); }

        [MenuItem("Voxel Game/Debug/Scan Here")]
        public static void Scan() { if (Playing()) Player.GetComponent<Scanner>()?.StartScan(); }

        [MenuItem("Voxel Game/Debug/Dig Tunnel Forward (6 m)")]
        public static void DigForward()
        {
            if (!Playing()) return;
            var u = Universe; var c = Cam.transform;
            var counts = new System.Collections.Generic.Dictionary<byte, int>();
            int removed = 0;
            u.BeginEdit();
            for (float d = 0.6f; d <= 6f; d += 0.4f)
                removed += u.RemoveSphere(c.position + c.forward * d, 0.8f, id => u.GetDefinition(id).IsBreakable, counts);
            u.EndEdit();
            if (removed > 0) MinedChunk.SpawnForRemoval(u, c.position + c.forward * 3f, counts, 1f);
            Debug.Log($"[VoxelDebug] dug {removed} voxels forward");
        }

        [MenuItem("Voxel Game/Debug/Explode 6m Ahead")]
        public static void ExplodeAhead()
        {
            if (!Playing()) return;
            var c = Cam.transform;
            var def = Universe.database.explosives[0];
            var d = Dynamite.Spawn(Universe, def, c.position + c.forward * 6f, Vector3.zero);
            d.Detonate();
        }

        [MenuItem("Voxel Game/Debug/Fire Rifle Burst (10)")]
        public static void FireRifle()
        {
            if (!Playing()) return;
            var c = Cam.transform;
            var w = Universe.database.weapons[0];
            for (int i = 0; i < 10; i++)
                Weapons.FireRifle(Universe, w, c.position, (c.forward + Random.insideUnitSphere * 0.02f).normalized, c.position + c.forward * 0.5f + c.right * 0.25f - c.up * 0.2f);
        }

        [MenuItem("Voxel Game/Debug/Fire RPG")]
        public static void FireRpg()
        {
            if (!Playing()) return;
            var c = Cam.transform;
            Weapons.FireRocket(Universe, Universe.database.GetWeapon("RPG"), c.position + c.forward * 0.5f, c.forward, Vector3.zero);
        }

        [MenuItem("Voxel Game/Debug/Toggle Tractor Beam Unlock")]
        public static void ToggleTractor()
        {
            if (!Playing()) return;
            var up = PlayerUpgrades.Instance;
            up.tractorBeamUnlocked = !up.tractorBeamUnlocked;
            Debug.Log("[VoxelDebug] tractor beam unlocked = " + up.tractorBeamUnlocked);
        }

        [MenuItem("Voxel Game/Debug/Drone: Deploy or Recall")]
        public static void DroneToggle() { if (Playing()) DroneController.Instance?.Toggle(); }

        [MenuItem("Voxel Game/Debug/Drone: Next Filter")]
        public static void DroneFilter() { if (Playing()) DroneController.Instance?.CycleFilter(); }

        [MenuItem("Voxel Game/Debug/Drone: Upgrade Level")]
        public static void DroneUpgrade()
        {
            if (!Playing()) return;
            var up = PlayerUpgrades.Instance;
            up.droneLevel = up.droneLevel % 5 + 1;
            Debug.Log("[VoxelDebug] drone level = " + up.droneLevel);
        }

        [MenuItem("Voxel Game/Debug/Jettison Backpack")]
        public static void Jettison() { if (Playing()) Backpack.Instance?.Jettison(); }

        [MenuItem("Voxel Game/Debug/Fill Backpack (test)")]
        public static void FillBackpack()
        {
            if (!Playing()) return;
            var pack = Backpack.Instance; var u = Universe;
            pack.TryStore("Stone", pack.Capacity * u.VoxelsPerItem / 2, u.VoxelsPerItem);
            pack.TryStore("Iron Ore", pack.Capacity * u.VoxelsPerItem / 4, u.VoxelsPerItem);
            pack.TryStore("Coal", pack.Capacity * u.VoxelsPerItem / 4, u.VoxelsPerItem);
        }

        [MenuItem("Voxel Game/Debug/Alien: Visit Now")]
        public static void AlienVisit()
        {
            if (!Playing()) return;
            bool ok = AlienManager.Instance != null && AlienManager.Instance.RequestVisit();
            Debug.Log("[VoxelDebug] alien visit requested: " + ok);
        }

        [MenuItem("Voxel Game/Debug/Alien: Advance Dialogue")]
        public static void AlienAdvance() { if (Playing()) DialogueSystem.Advance(); }

        [MenuItem("Voxel Game/Debug/Cycle Graphics Quality")]
        public static void CycleQuality()
        {
            if (!Playing()) return;
            var q = QualityController.Instance;
            q.Apply((QualityController.Preset)(((int)q.Current + 1) % 3));
            Debug.Log("[VoxelDebug] quality = " + q.Current);
        }

        [MenuItem("Voxel Game/Debug/Teleport: Nearest Volcano")]
        public static void ToVolcano()
        {
            if (!Playing()) return;
            var gm = GameManager.Instance; var planet = gm.MainPlanet;
            var v = planet.Generator.Volcanoes;
            if (v.Length == 0) { Debug.Log("[VoxelDebug] no volcanoes on " + planet.name); return; }
            // Prefer the volcano on the sunlit side.
            Vector3 sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            int best = 0;
            for (int i = 1; i < v.Length; i++) if (Vector3.Dot(v[i].dir, sun) > Vector3.Dot(v[best].dir, sun)) best = i;
            Vector3 side = Vector3.Cross(v[best].dir, Vector3.up).normalized;
            // Hover just outside the caldera rim, looking into it.
            Vector3 dir = (v[best].dir + side * ((v[best].calderaRadius + 3f) / planet.Radius)).normalized;
            Vector3 pos = planet.SurfacePoint(dir, 6f);
            gm.TeleportPlayer(pos, dir, planet.SurfacePoint(v[best].dir, 0f) - pos);
            Debug.Log($"[VoxelDebug] teleported to the rim of volcano {best} on {planet.name}");
        }

        /// <summary>Hurls 40 glow sticks at the ground around the player at speed; Report State then counts any that ended up inside terrain.</summary>
        [MenuItem("Voxel Game/Debug/Collision Test: Throw 40 Glow Sticks")]
        public static void CollisionTest()
        {
            if (!Playing()) return;
            var u = Universe; var p = Player.transform;
            for (int i = 0; i < 40; i++)
            {
                Vector3 pos = p.position + p.up * Random.Range(3f, 12f) + Random.insideUnitSphere * 4f;
                Vector3 vel = -p.up * Random.Range(10f, 40f) + Random.insideUnitSphere * 8f;
                GlowStick.Spawn(u, pos, vel);
            }
            Debug.Log("[VoxelDebug] threw 40 glow sticks; run Report State in a few seconds");
        }

        [MenuItem("Voxel Game/Debug/Give Everything")]
        public static void GiveAll()
        {
            if (!Playing()) return;
            var inv = Interaction.inventory; var db = Universe.database;
            foreach (var t in db.tools) inv.Add(t.name, 1);
            foreach (var wpn in db.weapons) inv.Add(wpn.name, 1);
            foreach (var e in db.explosives) inv.Add(e.name, 20);
            inv.Add(GlowStick.ItemId, 50);
            if (Mothership.Instance != null) { Mothership.Instance.Cargo.Add("Stone", 32); Mothership.Instance.Cargo.Add("Planks", 16); }
        }

        /// <summary>Saves the Game view (with post-processing and all lights) to the project folder as DebugScreenshot.png.</summary>
        [MenuItem("Voxel Game/Debug/Capture Game View")]
        public static void CaptureGameView()
        {
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "DebugScreenshot.png"));
            ScreenCapture.CaptureScreenshot(path);
            Debug.Log("[VoxelDebug] screenshot queued: " + path);
        }
    }
}
