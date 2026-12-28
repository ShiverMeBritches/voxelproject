using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>Generates a starfield cubemap: pin-point stars of varying brightness, a faint band, and soft nebula colour.</summary>
    public static class StarfieldGenerator
    {
        public static Cubemap Build(int size = 512, int seed = 42)
        {
            var cube = new Cubemap(size, TextureFormat.RGBA32, false) { name = "Starfield" };
            var noise = new Noise(seed);
            var pixels = new Color[size * size];
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector3 dir = FaceDir((CubemapFace)face, (x + 0.5f) / size, (y + 0.5f) / size);
                    float band = Mathf.Exp(-Mathf.Abs(dir.y + dir.x * 0.25f) * 6f);
                    float neb = Mathf.Max(0f, noise.Fbm3(dir.x * 2.5f, dir.y * 2.5f, dir.z * 2.5f, 4));
                    Color c = new Color(0.012f, 0.014f, 0.03f) + new Color(0.09f, 0.05f, 0.14f) * neb * neb * 1.4f + new Color(0.05f, 0.06f, 0.08f) * band * 0.6f;

                    // Stars: hashed per texel, denser in the band.
                    float h = Noise.Hash01(x, y, face, seed);
                    float threshold = 0.994f - band * 0.004f;
                    if (h > threshold)
                    {
                        float b = Mathf.Pow((h - threshold) / (1f - threshold), 2.2f) * 2.5f + 0.15f;
                        float tint = Noise.Hash01(x, y, face + 7, seed);
                        Color star = tint < 0.3f ? new Color(0.8f, 0.85f, 1f) : tint < 0.8f ? Color.white : new Color(1f, 0.85f, 0.65f);
                        c += star * b;
                    }
                    c.a = 1f;
                    pixels[y * size + x] = c;
                }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply(false, false);
            return cube;
        }

        // Unity cubemap face conventions (pixel rows start at the top).
        private static Vector3 FaceDir(CubemapFace face, float u, float v)
        {
            float a = u * 2f - 1f, b = 1f - v * 2f;
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, b, -a).normalized;
                case CubemapFace.NegativeX: return new Vector3(-1f, b, a).normalized;
                case CubemapFace.PositiveY: return new Vector3(a, 1f, -b).normalized;
                case CubemapFace.NegativeY: return new Vector3(a, -1f, b).normalized;
                case CubemapFace.PositiveZ: return new Vector3(a, b, 1f).normalized;
                default: return new Vector3(-a, b, -1f).normalized;
            }
        }
    }
}
