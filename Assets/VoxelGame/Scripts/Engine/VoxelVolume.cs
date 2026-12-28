using System;
using System.Threading;

namespace VoxelGame.Engine
{
    /// <summary>
    /// Sparse cubic voxel storage for one planet. The grid is split into 32-voxel sections; a section is either
    /// allocated (32768 bytes of mixed content) or "uniform" (a single byte: 0 for empty space, a rock id for
    /// the deep interior). Uniform sections cost nothing until something digs into them, at which point the
    /// section factory regenerates their exact contents (including ore veins) deterministically.
    /// Plain data, no Unity objects, so it can be generated and meshed on worker threads.
    /// </summary>
    public sealed class VoxelVolume
    {
        public const int SectionSize = 32;
        public const int SectionShift = 5;
        public const int SectionMask = SectionSize - 1;
        public const int SectionVoxels = SectionSize * SectionSize * SectionSize;

        public readonly int size;        // voxels per axis (multiple of SectionSize)
        public readonly int sections;    // sections per axis
        public readonly int[] sectionSolid;
        public readonly int[] sectionVersion;

        private readonly byte[][] _data;      // null = uniform
        private readonly byte[] _uniform;     // value of a uniform section

        /// <summary>Builds a section's 32768 voxels on demand (sx, sy, sz). Set by the generator.</summary>
        public Func<int, int, int, byte[]> sectionFactory;

        private int _generated;
        public bool IsGenerated { get => Volatile.Read(ref _generated) == 1; set => Volatile.Write(ref _generated, value ? 1 : 0); }
        public bool IsModified;
        public long SolidCount;

        public VoxelVolume(int sizeVoxels)
        {
            sections = Math.Max(1, (sizeVoxels + SectionSize - 1) / SectionSize);
            size = sections * SectionSize;
            int count = sections * sections * sections;
            _data = new byte[count][];
            _uniform = new byte[count];
            sectionSolid = new int[count];
            sectionVersion = new int[count];
        }

        public bool InBounds(int x, int y, int z) => (uint)x < size && (uint)y < size && (uint)z < size;
        public int SectionIndex(int sx, int sy, int sz) => (sy * sections + sz) * sections + sx;
        public int SectionIndexOfVoxel(int x, int y, int z) => SectionIndex(x >> SectionShift, y >> SectionShift, z >> SectionShift);
        public static int LocalIndex(int x, int y, int z) => (((y & SectionMask) << SectionShift) + (z & SectionMask) << SectionShift) + (x & SectionMask);

        public bool IsUniform(int sectionIndex) => _data[sectionIndex] == null;
        public byte UniformValue(int sectionIndex) => _uniform[sectionIndex];
        public byte[] SectionData(int sectionIndex) => _data[sectionIndex];

        public byte Get(int x, int y, int z)
        {
            if (!InBounds(x, y, z)) return 0;
            int s = SectionIndexOfVoxel(x, y, z);
            var d = _data[s];
            return d == null ? _uniform[s] : d[LocalIndex(x, y, z)];
        }

        /// <summary>Install generated content for a section (generation time). Thread-safe per distinct section.</summary>
        public void SetSection(int sectionIndex, byte[] data, int solid)
        {
            _data[sectionIndex] = data;
            sectionSolid[sectionIndex] = solid;
        }

        public void SetUniform(int sectionIndex, byte value)
        {
            _data[sectionIndex] = null;
            _uniform[sectionIndex] = value;
            sectionSolid[sectionIndex] = value == 0 ? 0 : SectionVoxels;
        }

        /// <summary>Make a uniform section editable by regenerating its contents. Returns its data.</summary>
        public byte[] Allocate(int sectionIndex)
        {
            var d = _data[sectionIndex];
            if (d != null) return d;
            int sx = sectionIndex % sections, sz = (sectionIndex / sections) % sections, sy = sectionIndex / (sections * sections);
            d = sectionFactory != null ? sectionFactory(sx, sy, sz) : new byte[SectionVoxels];
            if (sectionFactory == null && _uniform[sectionIndex] != 0) Array.Fill(d, _uniform[sectionIndex]);
            _data[sectionIndex] = d;
            int solid = 0;
            for (int i = 0; i < d.Length; i++) if (d[i] != 0) solid++;
            SolidCount += solid - sectionSolid[sectionIndex];
            sectionSolid[sectionIndex] = solid;
            return d;
        }

        /// <summary>Returns the previous id. Keeps the solid counters current; the caller bumps versions.</summary>
        public byte Set(int x, int y, int z, byte id)
        {
            if (!InBounds(x, y, z)) return 0;
            int s = SectionIndexOfVoxel(x, y, z);
            var d = _data[s];
            if (d == null)
            {
                if (_uniform[s] == id) return id;
                d = Allocate(s);
            }
            int i = LocalIndex(x, y, z);
            byte old = d[i];
            if (old == id) return old;
            d[i] = id;
            if (old == 0) { sectionSolid[s]++; SolidCount++; }
            if (id == 0) { sectionSolid[s]--; SolidCount--; }
            return old;
        }

        /// <summary>True when this section or any of its 26 neighbours differs from it, i.e. a surface may pass through here.</summary>
        public bool MayHaveSurface(int sx, int sy, int sz)
        {
            int self = SectionIndex(sx, sy, sz);
            if (_data[self] != null) return true;
            byte u = _uniform[self];
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = sx + dx, y = sy + dy, z = sz + dz;
                if ((uint)x >= sections || (uint)y >= sections || (uint)z >= sections) { if (u != 0) return true; continue; }
                int n = SectionIndex(x, y, z);
                if (_data[n] != null || _uniform[n] != u) return true;
            }
            return false;
        }

        public void RecountTotal()
        {
            long total = 0;
            for (int i = 0; i < sectionSolid.Length; i++) total += sectionSolid[i];
            SolidCount = total;
        }
    }
}
