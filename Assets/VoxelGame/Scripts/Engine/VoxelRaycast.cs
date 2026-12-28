using UnityEngine;

namespace VoxelGame.Engine
{
    public struct VoxelHit
    {
        public Planet planet;
        public Vector3Int block;     // voxel coordinates inside the planet's volume
        public Vector3Int normal;    // face normal (planet space == world space, planets do not rotate)
        public Vector3 point;        // world-space hit point
        public float distance;       // world metres
        public byte id;
    }

    /// <summary>Grid traversal (Amanatides and Woo) through one volume, in voxel units. Exact block results.</summary>
    public static class VoxelRaycast
    {
        public static bool Cast(VoxelVolume vol, BlockInfo[] infos, Vector3 origin, Vector3 direction, float maxDistance,
            out Vector3Int block, out Vector3Int normal, out float distance, out byte id)
        {
            block = default; normal = default; distance = 0f; id = 0;
            if (direction.sqrMagnitude < 1e-8f) return false;
            direction.Normalize();

            // Clip to the volume's cube so rays from space start at the boundary.
            float size = vol.size;
            float tEnter = 0f, tExit = maxDistance;
            for (int axis = 0; axis < 3; axis++)
            {
                float o = origin[axis], dd = direction[axis];
                if (Mathf.Abs(dd) < 1e-8f)
                {
                    if (o < 0f || o >= size) return false;
                    continue;
                }
                float t0 = (0f - o) / dd, t1 = (size - o) / dd;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                tEnter = Mathf.Max(tEnter, t0);
                tExit = Mathf.Min(tExit, t1);
                if (tEnter > tExit) return false;
            }
            float tStart = Mathf.Max(0f, tEnter);
            Vector3 start = origin + direction * (tStart + 1e-4f);

            int x = Mathf.FloorToInt(start.x), y = Mathf.FloorToInt(start.y), z = Mathf.FloorToInt(start.z);
            int stepX = direction.x > 0 ? 1 : direction.x < 0 ? -1 : 0;
            int stepY = direction.y > 0 ? 1 : direction.y < 0 ? -1 : 0;
            int stepZ = direction.z > 0 ? 1 : direction.z < 0 ? -1 : 0;

            float tDeltaX = stepX != 0 ? Mathf.Abs(1f / direction.x) : float.PositiveInfinity;
            float tDeltaY = stepY != 0 ? Mathf.Abs(1f / direction.y) : float.PositiveInfinity;
            float tDeltaZ = stepZ != 0 ? Mathf.Abs(1f / direction.z) : float.PositiveInfinity;

            float tMaxX = stepX != 0 ? ((stepX > 0 ? x + 1 - start.x : start.x - x) * tDeltaX) : float.PositiveInfinity;
            float tMaxY = stepY != 0 ? ((stepY > 0 ? y + 1 - start.y : start.y - y) * tDeltaY) : float.PositiveInfinity;
            float tMaxZ = stepZ != 0 ? ((stepZ > 0 ? z + 1 - start.z : start.z - z) * tDeltaZ) : float.PositiveInfinity;

            byte startId = vol.Get(x, y, z);
            if (infos[startId].isSolid)
            {
                block = new Vector3Int(x, y, z);
                id = startId;
                distance = tStart;
                return true; // started inside a solid voxel: no usable face
            }

            float t = 0f;
            Vector3Int n = Vector3Int.zero;
            for (int i = 0; i < 2048; i++)
            {
                if (tMaxX < tMaxY && tMaxX < tMaxZ) { x += stepX; t = tMaxX; tMaxX += tDeltaX; n = new Vector3Int(-stepX, 0, 0); }
                else if (tMaxY < tMaxZ) { y += stepY; t = tMaxY; tMaxY += tDeltaY; n = new Vector3Int(0, -stepY, 0); }
                else { z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; n = new Vector3Int(0, 0, -stepZ); }

                float total = tStart + t;
                if (total > maxDistance) return false;
                if (!vol.InBounds(x, y, z))
                {
                    // Left the cube; if we are past the far side we are done.
                    if ((stepX > 0 && x >= vol.size) || (stepX < 0 && x < 0) ||
                        (stepY > 0 && y >= vol.size) || (stepY < 0 && y < 0) ||
                        (stepZ > 0 && z >= vol.size) || (stepZ < 0 && z < 0)) return false;
                    continue;
                }
                byte v = vol.Get(x, y, z);
                if (infos[v].isSolid)
                {
                    block = new Vector3Int(x, y, z);
                    normal = n;
                    distance = total;
                    id = v;
                    return true;
                }
            }
            return false;
        }
    }
}
