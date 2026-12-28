using System;

namespace VoxelGame.Engine
{
    /// <summary>Seeded Perlin noise (2D / 3D) plus fractal helpers. Pure C#, safe on worker threads.</summary>
    public sealed class Noise
    {
        private readonly int[] _perm = new int[512];

        public Noise(int seed)
        {
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            var rng = new System.Random(seed);
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (p[i], p[j]) = (p[j], p[i]);
            }
            for (int i = 0; i < 512; i++) _perm[i] = p[i & 255];
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);
        private static float Lerp(float a, float b, float t) => a + t * (b - a);

        private static float Grad(int hash, float x, float y, float z)
        {
            int h = hash & 15;
            float u = h < 8 ? x : y;
            float v = h < 4 ? y : (h == 12 || h == 14 ? x : z);
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        /// <summary>3D Perlin in roughly [-1, 1].</summary>
        public float Perlin3(float x, float y, float z)
        {
            int X = FloorToInt(x) & 255, Y = FloorToInt(y) & 255, Z = FloorToInt(z) & 255;
            x -= (float)Math.Floor(x); y -= (float)Math.Floor(y); z -= (float)Math.Floor(z);
            float u = Fade(x), v = Fade(y), w = Fade(z);
            int A = _perm[X] + Y, AA = _perm[A] + Z, AB = _perm[A + 1] + Z;
            int B = _perm[X + 1] + Y, BA = _perm[B] + Z, BB = _perm[B + 1] + Z;
            return Lerp(
                Lerp(Lerp(Grad(_perm[AA], x, y, z), Grad(_perm[BA], x - 1, y, z), u),
                     Lerp(Grad(_perm[AB], x, y - 1, z), Grad(_perm[BB], x - 1, y - 1, z), u), v),
                Lerp(Lerp(Grad(_perm[AA + 1], x, y, z - 1), Grad(_perm[BA + 1], x - 1, y, z - 1), u),
                     Lerp(Grad(_perm[AB + 1], x, y - 1, z - 1), Grad(_perm[BB + 1], x - 1, y - 1, z - 1), u), v), w);
        }

        /// <summary>2D Perlin in roughly [-1, 1].</summary>
        public float Perlin2(float x, float y) => Perlin3(x, y, 0.5f);

        /// <summary>Fractal Brownian motion in roughly [-1, 1].</summary>
        public float Fbm2(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin2(x, y) * amp;
                norm += amp;
                amp *= gain; x *= lacunarity; y *= lacunarity;
            }
            return sum / norm;
        }

        public float Fbm3(float x, float y, float z, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin3(x, y, z) * amp;
                norm += amp;
                amp *= gain; x *= lacunarity; y *= lacunarity; z *= lacunarity;
            }
            return sum / norm;
        }

        private static int FloorToInt(float f) => (int)Math.Floor(f);

        /// <summary>Deterministic integer hash to [0,1). Handy for scattering features (trees, specks).</summary>
        public static float Hash01(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u;
                h += (uint)x * 668265263u; h = (h ^ (h >> 13)) * 1274126177u;
                h += (uint)y * 2246822519u; h = (h ^ (h >> 13)) * 3266489917u;
                h += (uint)z * 3014898611u; h = (h ^ (h >> 16)) * 2654435761u;
                return (h ^ (h >> 15)) / 4294967296f;
            }
        }
    }
}
