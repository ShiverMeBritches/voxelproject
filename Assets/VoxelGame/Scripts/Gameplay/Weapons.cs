using System.Collections.Generic;
using UnityEngine;
using VoxelGame.Engine;

namespace VoxelGame.Gameplay
{
    /// <summary>Firing logic for guns. Rifles chip voxels where they hit; rocket launchers lob an explosive.</summary>
    public static class Weapons
    {
        private static readonly Dictionary<byte, int> Scratch = new Dictionary<byte, int>();

        public static bool FireRifle(VoxelUniverse universe, WeaponDefinition weapon, Vector3 origin, Vector3 direction, Vector3 muzzle)
        {
            Vector3 end = origin + direction * weapon.range;
            bool hitSomething = false;
            VoxelEffects.SpawnFlash(muzzle, 1.5f, 6f, 0.06f);

            if (Physics.Raycast(origin, direction, out var phys, weapon.range, ~0, QueryTriggerInteraction.Ignore))
            {
                end = phys.point;
                var rb = phys.rigidbody;
                if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(direction * 6f, phys.point, ForceMode.Impulse);
            }

            if (universe.Raycast(origin, direction, weapon.range, out var hit) && hit.distance <= Vector3.Distance(origin, end) + 0.05f)
            {
                end = hit.point;
                hitSomething = true;
                var def = universe.GetDefinition(hit.id);
                Scratch.Clear();
                Vector3 center = hit.point - (Vector3)hit.normal * (weapon.breakRadius * 0.6f);
                int removed = universe.RemoveSphere(center, weapon.breakRadius,
                    id => { var d = universe.GetDefinition(id); return d.IsBreakable && d.requiredToolTier <= weapon.maxBreakTier; }, Scratch);
                if (removed > 0)
                {
                    MinedChunk.SpawnForRemoval(universe, center, Scratch, 0.2f);
                    VoxelEffects.SpawnDebrisFor(universe, hit.point, Scratch, 0.15f, 2.5f);
                }
                else VoxelEffects.SpawnDebris(universe, hit.point, def.sideTile, 2, 1.5f);
                VoxelEffects.SpawnFlash(hit.point + (Vector3)hit.normal * 0.15f, 1f, 3f, 0.08f);
                AtmosphereFX.Instance?.Puff(hit.point, hit.normal, 6, def.sideColor, 1.4f, 0.15f);
            }

            VoxelEffects.SpawnTracer(muzzle, end, new Color(1f, 0.85f, 0.5f));
            return hitSomething;
        }

        /// <summary>One tick of a continuous laser: melts a small sphere where the beam lands. Returns the beam end point.</summary>
        public static bool FireLaserTick(VoxelUniverse universe, WeaponDefinition weapon, Vector3 origin, Vector3 direction, out Vector3 end)
        {
            end = origin + direction * weapon.range;
            if (!universe.Raycast(origin, direction, weapon.range, out var hit)) return false;
            end = hit.point;
            var def = universe.GetDefinition(hit.id);
            Scratch.Clear();
            Vector3 center = hit.point - (Vector3)hit.normal * (weapon.breakRadius * 0.5f);
            int removed = universe.RemoveSphere(center, weapon.breakRadius,
                id => { var d = universe.GetDefinition(id); return d.IsBreakable && d.requiredToolTier <= weapon.maxBreakTier; }, Scratch);
            if (removed > 0)
            {
                MinedChunk.SpawnForRemoval(universe, center, Scratch, 0.2f);
                if (Random.value < 0.35f) VoxelEffects.SpawnDebrisFor(universe, hit.point, Scratch, 0.15f, 2f);
                AtmosphereFX.Instance?.Puff(hit.point, hit.normal, 4, def.sideColor, 0.9f, 0.2f);
            }
            else VoxelEffects.SpawnDebris(universe, hit.point, def.sideTile, 1, 1f);
            return true;
        }

        /// <summary>Where a laser beam would end right now, without cutting anything.</summary>
        public static Vector3 LaserAim(VoxelUniverse universe, WeaponDefinition weapon, Vector3 origin, Vector3 direction)
        {
            return universe.Raycast(origin, direction, weapon.range, out var hit) ? hit.point : origin + direction * weapon.range;
        }

        public static void FireRocket(VoxelUniverse universe, WeaponDefinition weapon, Vector3 origin, Vector3 direction, Vector3 inheritedVelocity)
        {
            var explosive = universe.database.GetExplosive(weapon.explosive) ?? universe.database.explosives[0];
            Dynamite.Spawn(universe, explosive, origin + direction * 0.8f, direction * weapon.projectileSpeed + inheritedVelocity, rocket: true);
            VoxelEffects.SpawnFlash(origin + direction * 0.6f, 2f, 10f, 0.12f);
        }
    }
}
