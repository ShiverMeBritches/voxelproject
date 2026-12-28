using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// A small voxel grid for props, tools and vehicles: the pickaxe, dynamite sticks, debris, anything that is
    /// not terrain. Each voxel stores an atlas tile so models share the world material. Call BuildMesh to get
    /// face-culled geometry; voxelSize scales the result and pivot (in voxel units) sets the mesh origin.
    /// </summary>
    public sealed class VoxelModel
    {
        public readonly int sizeX, sizeY, sizeZ;
        private readonly int[] _tiles; // -1 = empty

        public VoxelModel(int sizeX, int sizeY, int sizeZ)
        {
            this.sizeX = sizeX; this.sizeY = sizeY; this.sizeZ = sizeZ;
            _tiles = new int[sizeX * sizeY * sizeZ];
            for (int i = 0; i < _tiles.Length; i++) _tiles[i] = -1;
        }

        private int Index(int x, int y, int z) => (y * sizeZ + z) * sizeX + x;

        public bool InBounds(int x, int y, int z) => (uint)x < sizeX && (uint)y < sizeY && (uint)z < sizeZ;

        public int Get(int x, int y, int z) => InBounds(x, y, z) ? _tiles[Index(x, y, z)] : -1;

        public void Set(int x, int y, int z, int tile)
        {
            if (InBounds(x, y, z)) _tiles[Index(x, y, z)] = tile;
        }

        /// <summary>Inclusive box fill.</summary>
        public void Fill(int x0, int y0, int z0, int x1, int y1, int z1, int tile)
        {
            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                Set(x, y, z, tile);
        }

        public Mesh BuildMesh(float voxelSize, Vector3 pivot, MeshBuffer buffer = null)
        {
            buffer ??= new MeshBuffer();
            buffer.Clear();
            for (int y = 0; y < sizeY; y++)
            for (int z = 0; z < sizeZ; z++)
            for (int x = 0; x < sizeX; x++)
            {
                int tile = _tiles[Index(x, y, z)];
                if (tile < 0) continue;
                var origin = (new Vector3(x, y, z) - pivot) * voxelSize;
                for (int f = 0; f < 6; f++)
                {
                    var n = VoxelFaces.Normals[f];
                    if (Get(x + n.x, y + n.y, z + n.z) >= 0) continue;
                    buffer.AddFace(f, origin, voxelSize, tile);
                }
            }
            var mesh = new Mesh { name = "VoxelModel" };
            buffer.ApplyTo(mesh);
            return mesh;
        }

        /// <summary>A copy at k times the resolution (each voxel becomes a k^3 block), for smooth meshing of blocky designs.</summary>
        public VoxelModel Upscaled(int k)
        {
            var m = new VoxelModel(sizeX * k, sizeY * k, sizeZ * k);
            for (int z = 0; z < sizeZ; z++)
            for (int y = 0; y < sizeY; y++)
            for (int x = 0; x < sizeX; x++)
            {
                int t = _tiles[Index(x, y, z)];
                if (t < 0) continue;
                m.Fill(x * k, y * k, z * k, x * k + k - 1, y * k + k - 1, z * k + k - 1, t);
            }
            return m;
        }

        /// <summary>Build this (blocky) design as a rounded mesh: upscale by k, then smooth-mesh at voxelSize / k.</summary>
        public Mesh BuildSmoothMesh(float voxelSize, Vector3 pivot, int k = 2, float smoothing = 0.75f)
        {
            return SmoothModelMesher.Build(Upscaled(k), voxelSize / k, pivot * k, smoothing);
        }

        /// <summary>Convenience: a single solid cube of one tile, centred on its origin.</summary>
        public static Mesh CubeMesh(int tile, float size)
        {
            var m = new VoxelModel(1, 1, 1);
            m.Set(0, 0, 0, tile);
            return m.BuildMesh(size, new Vector3(0.5f, 0.5f, 0.5f));
        }
    }
}
