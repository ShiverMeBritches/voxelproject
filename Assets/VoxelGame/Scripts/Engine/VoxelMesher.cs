using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelGame.Engine
{
    /// <summary>Layout constants for the generated texture atlas used by props (tools, ships, debris).</summary>
    public static class TextureAtlas
    {
        public const int TilesPerRow = 16;
        public const int TilePixels = 16;
        public const int AtlasPixels = TilesPerRow * TilePixels;
        public const float Inset = 0.5f / TilePixels;

        public static Vector2 TileUv(int tile, Vector2 uv01)
        {
            int col = tile % TilesPerRow;
            int row = tile / TilesPerRow;
            float u = (col + Inset + uv01.x * (1f - 2f * Inset)) / TilesPerRow;
            float v = (row + Inset + uv01.y * (1f - 2f * Inset)) / TilesPerRow;
            return new Vector2(u, v);
        }
    }

    /// <summary>Cube face tables for voxel models. Face order: +X, -X, +Y, -Y, +Z, -Z; corners wound clockwise from outside.</summary>
    public static class VoxelFaces
    {
        public const int PosX = 0, NegX = 1, PosY = 2, NegY = 3, PosZ = 4, NegZ = 5;

        public static readonly Vector3Int[] Normals =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0),
            new Vector3Int(0, 1, 0), new Vector3Int(0, -1, 0),
            new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        public static readonly Vector3[][] Corners =
        {
            new[] { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
            new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(0, 1, 0) },
            new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0) },
            new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1) },
            new[] { new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1) },
            new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) },
        };

        public static readonly Vector2[][] Uvs = BuildUvs();

        private static Vector2[][] BuildUvs()
        {
            var result = new Vector2[6][];
            for (int f = 0; f < 6; f++)
            {
                var n = Normals[f];
                result[f] = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    var c = Corners[f][i];
                    if (n.y != 0) result[f][i] = new Vector2(c.x, c.z);
                    else if (n.x != 0) result[f][i] = new Vector2(c.z, c.y);
                    else result[f][i] = new Vector2(c.x, c.y);
                }
            }
            return result;
        }
    }

    /// <summary>Reusable CPU-side mesh storage. One per worker job, pooled.</summary>
    public sealed class MeshBuffer
    {
        public readonly List<Vector3> vertices = new List<Vector3>(4096);
        public readonly List<Vector3> normals = new List<Vector3>(4096);
        public readonly List<Vector2> uvs = new List<Vector2>(4096);
        public readonly List<Color32> colors = new List<Color32>(4096);
        public readonly List<int> triangles = new List<int>(6144);

        public int VertexCount => vertices.Count;

        public void Clear()
        {
            vertices.Clear(); normals.Clear(); uvs.Clear(); colors.Clear(); triangles.Clear();
        }

        public void AddFace(int face, Vector3 origin, float size, int tile)
        {
            int baseIndex = vertices.Count;
            var corners = VoxelFaces.Corners[face];
            var faceUvs = VoxelFaces.Uvs[face];
            Vector3 n = VoxelFaces.Normals[face];
            for (int i = 0; i < 4; i++)
            {
                vertices.Add(origin + corners[i] * size);
                normals.Add(n);
                uvs.Add(TextureAtlas.TileUv(tile, faceUvs[i]));
            }
            triangles.Add(baseIndex); triangles.Add(baseIndex + 1); triangles.Add(baseIndex + 2);
            triangles.Add(baseIndex); triangles.Add(baseIndex + 2); triangles.Add(baseIndex + 3);
        }

        public void ApplyTo(Mesh mesh, Bounds bounds)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            if (colors.Count == vertices.Count) mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = bounds;
        }

        public void ApplyTo(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            if (colors.Count == vertices.Count) mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, true);
        }
    }

    /// <summary>Per-job scratch memory for the smooth mesher, pooled.</summary>
    public sealed class SmoothMeshScratch
    {
        public const int Pad = 3;
        public const int S = VoxelVolume.SectionSize;
        public const int N = S + 2 * Pad;
        public const int CellsN = S + 2;
        public readonly byte[] ids = new byte[N * N * N];
        public readonly float[] density = new float[N * N * N];
        public readonly int[] cellVertex = new int[CellsN * CellsN * CellsN];
        public readonly float[] corner = new float[8];

        public static int VoxelIndex(int x, int y, int z) => ((z + Pad) * N + (y + Pad)) * N + (x + Pad);
        public static int CellIndex(int x, int y, int z) => ((z + 1) * CellsN + (y + 1)) * CellsN + (x + 1);
    }

    /// <summary>
    /// Surface-nets mesher: voxel data rendered as a smooth, rounded surface instead of cubes. Occupancy is
    /// blurred into a density field so edges round off while flat areas stay flat. One vertex per cell that
    /// straddles the surface, one quad per voxel edge that crosses it. Vertices carry the material slices of
    /// the nearest solid voxel (uv0) and an ambient-occlusion term (vertex colour). Thread-safe.
    /// </summary>
    public static class SmoothMesher
    {
        private const int S = VoxelVolume.SectionSize;
        private const float Iso = 0.5f;

        private static readonly Vector3[] CornerPos =
        {
            new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(0,1,0), new Vector3(1,1,0),
            new Vector3(0,0,1), new Vector3(1,0,1), new Vector3(0,1,1), new Vector3(1,1,1)
        };
        private static readonly int[,] Edges =
        {
            {0,1},{2,3},{4,5},{6,7}, {0,2},{1,3},{4,6},{5,7}, {0,4},{1,5},{2,6},{3,7}
        };

        public static Bounds SectionBounds => new Bounds(
            new Vector3(S * 0.5f, S * 0.5f, S * 0.5f), new Vector3(S + 3f, S + 3f, S + 3f));

        public static void BuildSection(VoxelVolume vol, int sx, int sy, int sz, BlockInfo[] infos,
            MeshBuffer buffer, SmoothMeshScratch scratch)
        {
            buffer.Clear();
            const int pad = SmoothMeshScratch.Pad;
            const int n = SmoothMeshScratch.N;
            var ids = scratch.ids;
            var dens = scratch.density;
            var cellV = scratch.cellVertex;
            var d = scratch.corner;
            int ox = sx * S, oy = sy * S, oz = sz * S;

            // 1. Gather block ids for the padded cube around the section (outside the volume is empty space).
            //    Reads go through the sparse volume so uniform neighbours resolve to their single value.
            for (int z = -pad; z < S + pad; z++)
            for (int y = -pad; y < S + pad; y++)
            for (int x = -pad; x < S + pad; x++)
                ids[SmoothMeshScratch.VoxelIndex(x, y, z)] = vol.Get(ox + x, oy + y, oz + z);

            // 2. Density: weighted 3x3x3 blur of occupancy (centre 6, faces 2, edges 1, corners 0; total 30).
            //    Flat ground stays exactly flat, one-voxel walls survive, and single-voxel steps on slopes
            //    become ramps instead of ledges.
            for (int z = -pad + 1; z < S + pad - 1; z++)
            for (int y = -pad + 1; y < S + pad - 1; y++)
            for (int x = -pad + 1; x < S + pad - 1; x++)
            {
                int i = SmoothMeshScratch.VoxelIndex(x, y, z);
                int sum = Occ(ids[i], infos) * 6
                        + (Occ(ids[i + 1], infos) + Occ(ids[i - 1], infos)
                         + Occ(ids[i + n], infos) + Occ(ids[i - n], infos)
                         + Occ(ids[i + n * n], infos) + Occ(ids[i - n * n], infos)) * 2
                        + Occ(ids[i + 1 + n], infos) + Occ(ids[i - 1 + n], infos) + Occ(ids[i + 1 - n], infos) + Occ(ids[i - 1 - n], infos)
                        + Occ(ids[i + 1 + n * n], infos) + Occ(ids[i - 1 + n * n], infos) + Occ(ids[i + 1 - n * n], infos) + Occ(ids[i - 1 - n * n], infos)
                        + Occ(ids[i + n + n * n], infos) + Occ(ids[i - n + n * n], infos) + Occ(ids[i + n - n * n], infos) + Occ(ids[i - n - n * n], infos);
                dens[i] = sum / 30f;
            }

            // 3. One vertex per surface cell. Cells -1..S-1 (cell c spans voxels c..c+1).
            int vertCount = 0;
            for (int cz = -1; cz < S; cz++)
            for (int cy = -1; cy < S; cy++)
            for (int cx = -1; cx < S; cx++)
            {
                int mask = 0;
                for (int i = 0; i < 8; i++)
                {
                    d[i] = dens[SmoothMeshScratch.VoxelIndex(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))];
                    if (d[i] >= Iso) mask |= 1 << i;
                }
                int ci = SmoothMeshScratch.CellIndex(cx, cy, cz);
                if (mask == 0 || mask == 255) { cellV[ci] = -1; continue; }

                Vector3 sum = Vector3.zero;
                int count = 0;
                for (int e = 0; e < 12; e++)
                {
                    int a = Edges[e, 0], b = Edges[e, 1];
                    if (((mask >> a) & 1) == ((mask >> b) & 1)) continue;
                    float t = (Iso - d[a]) / (d[b] - d[a]);
                    sum += CornerPos[a] + (CornerPos[b] - CornerPos[a]) * t;
                    count++;
                }
                Vector3 p = sum / count;

                float gx = (d[1] + d[3] + d[5] + d[7]) - (d[0] + d[2] + d[4] + d[6]);
                float gy = (d[2] + d[3] + d[6] + d[7]) - (d[0] + d[1] + d[4] + d[5]);
                float gz = (d[4] + d[5] + d[6] + d[7]) - (d[0] + d[1] + d[2] + d[3]);
                var normal = new Vector3(-gx, -gy, -gz);
                normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;

                byte matId = 0;
                float bestDist = float.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    byte id = ids[SmoothMeshScratch.VoxelIndex(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))];
                    if (!infos[id].isSolid) continue;
                    float dist = (CornerPos[i] - p).sqrMagnitude;
                    if (dist < bestDist) { bestDist = dist; matId = id; }
                }
                if (matId == 0) matId = 1;

                int solidCorners = PopCount(mask);
                float ao = 1f - Mathf.Max(0, solidCorners - 4) / 3f * 0.55f;

                cellV[ci] = vertCount++;
                buffer.vertices.Add(new Vector3(cx + 0.5f + p.x, cy + 0.5f + p.y, cz + 0.5f + p.z));
                buffer.normals.Add(normal);
                buffer.uvs.Add(new Vector2(infos[matId].topSlice, infos[matId].sideSlice));
                buffer.colors.Add(new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(ao) * 255f), 255, 255, 255));
            }

            // 4. Quads: one per voxel edge (owned by the voxel at its lower end) that crosses the surface.
            for (int z = 0; z < S; z++)
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool inside = dens[SmoothMeshScratch.VoxelIndex(x, y, z)] >= Iso;
                if (inside != (dens[SmoothMeshScratch.VoxelIndex(x + 1, y, z)] >= Iso))
                    AddQuad(buffer, cellV, x, y - 1, z - 1, x, y, z - 1, x, y, z, x, y - 1, z, !inside);
                if (inside != (dens[SmoothMeshScratch.VoxelIndex(x, y + 1, z)] >= Iso))
                    AddQuad(buffer, cellV, x - 1, y, z - 1, x, y, z - 1, x, y, z, x - 1, y, z, inside);
                if (inside != (dens[SmoothMeshScratch.VoxelIndex(x, y, z + 1)] >= Iso))
                    AddQuad(buffer, cellV, x - 1, y - 1, z, x, y - 1, z, x, y, z, x - 1, y, z, !inside);
            }
        }

        private static int Occ(byte id, BlockInfo[] infos) => infos[id].isSolid ? 1 : 0;

        private static int PopCount(int v)
        {
            int c = 0;
            while (v != 0) { v &= v - 1; c++; }
            return c;
        }

        private static void AddQuad(MeshBuffer buffer, int[] cellV,
            int ax, int ay, int az, int bx, int by, int bz, int cx, int cy, int cz, int dx, int dy, int dz, bool flip)
        {
            int a = cellV[SmoothMeshScratch.CellIndex(ax, ay, az)];
            int b = cellV[SmoothMeshScratch.CellIndex(bx, by, bz)];
            int c = cellV[SmoothMeshScratch.CellIndex(cx, cy, cz)];
            int d = cellV[SmoothMeshScratch.CellIndex(dx, dy, dz)];
            if (a < 0 || b < 0 || c < 0 || d < 0) return;
            if (flip) { int t = b; b = d; d = t; }

            var tris = buffer.triangles;
            var v = buffer.vertices;
            if ((v[a] - v[c]).sqrMagnitude <= (v[b] - v[d]).sqrMagnitude)
            {
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(d);
            }
            else
            {
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }
    }
}
