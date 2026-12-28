using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>Cosmetic planetary rings: a flat annulus mesh plus a procedural band texture (gaps, density waves, grain).</summary>
    public static class RingBuilder
    {
        public static Mesh BuildAnnulus(float inner, float outer, int segments = 160, int rings = 6)
        {
            int cols = segments + 1;
            var verts = new Vector3[cols * (rings + 1)];
            var uvs = new Vector2[verts.Length];
            var normals = new Vector3[verts.Length];
            var tris = new int[segments * rings * 6];
            for (int r = 0; r <= rings; r++)
            {
                float t = r / (float)rings;
                float rad = Mathf.Lerp(inner, outer, t);
                for (int s = 0; s < cols; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    int i = r * cols + s;
                    verts[i] = new Vector3(Mathf.Cos(a) * rad, 0f, Mathf.Sin(a) * rad);
                    uvs[i] = new Vector2(t, s / (float)segments * 8f);
                    normals[i] = Vector3.up;
                }
            }
            int k = 0;
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * cols + s, b = a + 1, c = a + cols, d = c + 1;
                tris[k++] = a; tris[k++] = c; tris[k++] = b;
                tris[k++] = b; tris[k++] = c; tris[k++] = d;
            }
            var mesh = new Mesh { name = "Ring" };
            mesh.vertices = verts; mesh.uv = uvs; mesh.normals = normals; mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>u = radial position (inner to outer). Bands of varying density with a couple of clear gaps.</summary>
        public static Texture2D BuildBandTexture(Color tint, int seed, int width = 512, int height = 8)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "RingBands" };
            var noise = new Noise(seed);
            var px = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u / 0.08f, (1f - u) / 0.12f));
                float density = 0.55f + 0.45f * noise.Fbm2(u * 9f + seed * 0.1f, 0.3f, 4);
                density += 0.25f * Mathf.Sin(u * 90f + noise.Perlin2(u * 4f, 1.7f) * 5f);
                float gaps = 1f;
                gaps *= 1f - 0.9f * Mathf.Exp(-Mathf.Pow((u - 0.42f) / 0.02f, 2f));
                gaps *= 1f - 0.7f * Mathf.Exp(-Mathf.Pow((u - 0.71f) / 0.012f, 2f));
                gaps *= 1f - 0.5f * Mathf.Exp(-Mathf.Pow((u - 0.86f) / 0.008f, 2f));
                float a = Mathf.Clamp01(density) * gaps * edge;
                float shade = 0.75f + 0.35f * noise.Fbm2(u * 25f, 7.1f, 3);
                var c = new Color(tint.r * shade, tint.g * shade, tint.b * shade, a);
                for (int y = 0; y < height; y++) px[y * width + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
