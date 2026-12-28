using System.Collections.Generic;
using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// The planet treatment for props: build a thing out of voxels, then mesh it as a smooth, rounded surface.
    /// Same surface-nets idea as the terrain mesher, on a small padded grid: occupancy is blurred into a density
    /// field (how much is a knob), one vertex per cell that straddles the iso surface, one quad per crossing edge.
    /// Each vertex takes the atlas tile of the nearest solid voxel, so models keep their flat palette colours
    /// and render with the ordinary atlas material. Thin parts need to be at least two voxels thick at
    /// smoothing 1; lower smoothing keeps thinner parts.
    /// </summary>
    public static class SmoothModelMesher
    {
        private static readonly Vector3[] CornerPos =
        {
            new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(0,1,0), new Vector3(1,1,0),
            new Vector3(0,0,1), new Vector3(1,0,1), new Vector3(0,1,1), new Vector3(1,1,1)
        };
        private static readonly int[,] Edges =
        {
            {0,1},{2,3},{4,5},{6,7}, {0,2},{1,3},{4,6},{5,7}, {0,4},{1,5},{2,6},{3,7}
        };

        /// <param name="model">Voxel grid; -1 = empty, otherwise an atlas tile.</param>
        /// <param name="voxelSize">Metres per voxel.</param>
        /// <param name="pivot">Mesh origin in voxel units.</param>
        /// <param name="smoothing">0 = blocky, 1 = full blur (rounded edges, thin parts may vanish).</param>
        /// <param name="ao">Bake a little ambient occlusion into vertex colour (r).</param>
        public static Mesh Build(VoxelModel model, float voxelSize, Vector3 pivot, float smoothing = 0.75f, bool ao = true)
        {
            const int pad = 2;
            int sx = model.sizeX, sy = model.sizeY, sz = model.sizeZ;
            int nx = sx + 2 * pad, ny = sy + 2 * pad, nz = sz + 2 * pad;
            int Idx(int x, int y, int z) => ((z + pad) * ny + (y + pad)) * nx + (x + pad);

            var tiles = new int[nx * ny * nz];
            var occ = new float[nx * ny * nz];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = -1;
            for (int z = 0; z < sz; z++)
            for (int y = 0; y < sy; y++)
            for (int x = 0; x < sx; x++)
            {
                int t = model.Get(x, y, z);
                if (t < 0) continue;
                tiles[Idx(x, y, z)] = t;
                occ[Idx(x, y, z)] = 1f;
            }

            // Blur: centre 6, faces 2, edges 1 (total 30), then mix with the raw occupancy by `smoothing`.
            var dens = new float[nx * ny * nz];
            int dx1 = 1, dy1 = nx, dz1 = nx * ny;
            for (int z = -pad + 1; z < sz + pad - 1; z++)
            for (int y = -pad + 1; y < sy + pad - 1; y++)
            for (int x = -pad + 1; x < sx + pad - 1; x++)
            {
                int i = Idx(x, y, z);
                float sum = occ[i] * 6f
                    + (occ[i + dx1] + occ[i - dx1] + occ[i + dy1] + occ[i - dy1] + occ[i + dz1] + occ[i - dz1]) * 2f
                    + occ[i + dx1 + dy1] + occ[i - dx1 + dy1] + occ[i + dx1 - dy1] + occ[i - dx1 - dy1]
                    + occ[i + dx1 + dz1] + occ[i - dx1 + dz1] + occ[i + dx1 - dz1] + occ[i - dx1 - dz1]
                    + occ[i + dy1 + dz1] + occ[i - dy1 + dz1] + occ[i + dy1 - dz1] + occ[i - dy1 - dz1];
                dens[i] = Mathf.Lerp(occ[i], sum / 30f, Mathf.Clamp01(smoothing));
            }

            const float iso = 0.5f;
            int cx0 = -1, cx1 = sx, cy0 = -1, cy1 = sy, cz0 = -1, cz1 = sz;      // cells span voxels c..c+1
            int cnx = sx + 2, cny = sy + 2, cnz = sz + 2;
            int CIdx(int x, int y, int z) => ((z + 1) * cny + (y + 1)) * cnx + (x + 1);
            var cellV = new int[cnx * cny * cnz];
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color32>();
            var d = new float[8];

            for (int cz = cz0; cz < cz1; cz++)
            for (int cy = cy0; cy < cy1; cy++)
            for (int cx = cx0; cx < cx1; cx++)
            {
                int mask = 0;
                for (int i = 0; i < 8; i++)
                {
                    d[i] = dens[Idx(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))];
                    if (d[i] >= iso) mask |= 1 << i;
                }
                int ci = CIdx(cx, cy, cz);
                if (mask == 0 || mask == 255) { cellV[ci] = -1; continue; }
                Vector3 sum = Vector3.zero; int count = 0;
                for (int e = 0; e < 12; e++)
                {
                    int a = Edges[e, 0], b = Edges[e, 1];
                    if (((mask >> a) & 1) == ((mask >> b) & 1)) continue;
                    float t = (iso - d[a]) / (d[b] - d[a]);
                    sum += CornerPos[a] + (CornerPos[b] - CornerPos[a]) * t;
                    count++;
                }
                Vector3 p = sum / count;
                float gx = (d[1] + d[3] + d[5] + d[7]) - (d[0] + d[2] + d[4] + d[6]);
                float gy = (d[2] + d[3] + d[6] + d[7]) - (d[0] + d[1] + d[4] + d[5]);
                float gz = (d[4] + d[5] + d[6] + d[7]) - (d[0] + d[1] + d[2] + d[3]);
                var n = new Vector3(-gx, -gy, -gz);
                n = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;

                int tile = -1; float best = float.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    int t = tiles[Idx(cx + (i & 1), cy + ((i >> 1) & 1), cz + ((i >> 2) & 1))];
                    if (t < 0) continue;
                    float dist = (CornerPos[i] - p).sqrMagnitude;
                    if (dist < best) { best = dist; tile = t; }
                }
                if (tile < 0) tile = NearestTile(tiles, Idx, cx, cy, cz, sx, sy, sz);

                int solid = 0; for (int i = 0; i < 8; i++) if (((mask >> i) & 1) != 0) solid++;
                float aoV = ao ? 1f - Mathf.Max(0, solid - 4) / 3f * 0.35f : 1f;

                cellV[ci] = verts.Count;
                verts.Add((new Vector3(cx + 0.5f + p.x, cy + 0.5f + p.y, cz + 0.5f + p.z) - pivot) * voxelSize);
                norms.Add(n);
                uvs.Add(TextureAtlas.TileUv(tile, new Vector2(0.5f, 0.5f)));
                cols.Add(new Color32((byte)Mathf.RoundToInt(aoV * 255f), 255, 255, 255));
            }

            var tris = new List<int>();
            for (int z = -1; z < sz + 1; z++)
            for (int y = -1; y < sy + 1; y++)
            for (int x = -1; x < sx + 1; x++)
            {
                bool inside = dens[Idx(x, y, z)] >= iso;
                if (x + 1 < sx + pad && inside != (dens[Idx(x + 1, y, z)] >= iso))
                    Quad(tris, verts, cellV, CIdx, x, y - 1, z - 1, x, y, z - 1, x, y, z, x, y - 1, z, !inside, cnx, cny, cnz);
                if (y + 1 < sy + pad && inside != (dens[Idx(x, y + 1, z)] >= iso))
                    Quad(tris, verts, cellV, CIdx, x - 1, y, z - 1, x, y, z - 1, x, y, z, x - 1, y, z, inside, cnx, cny, cnz);
                if (z + 1 < sz + pad && inside != (dens[Idx(x, y, z + 1)] >= iso))
                    Quad(tris, verts, cellV, CIdx, x - 1, y - 1, z, x, y - 1, z, x, y, z, x - 1, y, z, !inside, cnx, cny, cnz);
            }

            var mesh = new Mesh { name = "SmoothModel" };
            mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0, true);
            return mesh;
        }

        private static int NearestTile(int[] tiles, System.Func<int, int, int, int> idx, int cx, int cy, int cz, int sx, int sy, int sz)
        {
            for (int r = 1; r <= 2; r++)
            for (int z = -r; z <= r; z++)
            for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                int px = cx + x, py = cy + y, pz = cz + z;
                if (px < 0 || py < 0 || pz < 0 || px >= sx || py >= sy || pz >= sz) continue;
                int t = tiles[idx(px, py, pz)];
                if (t >= 0) return t;
            }
            return 0;
        }

        private static void Quad(List<int> tris, List<Vector3> v, int[] cellV, System.Func<int, int, int, int> cidx,
            int ax, int ay, int az, int bx, int by, int bz, int cx, int cy, int cz, int dx, int dy, int dz, bool flip, int nx, int ny, int nz)
        {
            if (!In(ax, ay, az, nx, ny, nz) || !In(bx, by, bz, nx, ny, nz) || !In(cx, cy, cz, nx, ny, nz) || !In(dx, dy, dz, nx, ny, nz)) return;
            int a = cellV[cidx(ax, ay, az)], b = cellV[cidx(bx, by, bz)], c = cellV[cidx(cx, cy, cz)], d = cellV[cidx(dx, dy, dz)];
            if (a < 0 || b < 0 || c < 0 || d < 0) return;
            if (flip) { int t = b; b = d; d = t; }
            if ((v[a] - v[c]).sqrMagnitude <= (v[b] - v[d]).sqrMagnitude)
            { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
            else
            { tris.Add(a); tris.Add(b); tris.Add(d); tris.Add(b); tris.Add(c); tris.Add(d); }
        }

        private static bool In(int x, int y, int z, int nx, int ny, int nz) => x >= -1 && y >= -1 && z >= -1 && x < nx - 1 && y < ny - 1 && z < nz - 1;

        /// <summary>Convenience for a rounded cube of one tile, centred on its origin.</summary>
        public static Mesh RoundedCube(int tile, float size, int res = 4)
        {
            var m = new VoxelModel(res, res, res);
            m.Fill(0, 0, 0, res - 1, res - 1, res - 1, tile);
            return Build(m, size / res, new Vector3(res * 0.5f, res * 0.5f, res * 0.5f), 0.8f);
        }
    }
}
