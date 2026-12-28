using System;
using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// Generates tiling albedo and normal-map texture arrays for the smooth terrain shader, one slice per block
    /// material, from the colours and TextureStyle in the database. Everything is procedural (tileable fractal
    /// noise, cells, grain), so no art assets are needed and new blocks get textures automatically.
    /// </summary>
    public static class TerrainTextureGenerator
    {
        public sealed class Result
        {
            public Texture2DArray albedo;
            public Texture2DArray normal;
        }

        public static Result Build(BlockDatabase db, int size = 192, int seed = 777)
        {
            int slices = Math.Max(1, db.blocks.Count);
            var albedo = new Texture2DArray(size, size, slices, TextureFormat.RGBA32, true, false)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "TerrainAlbedo"
            };
            var normal = new Texture2DArray(size, size, slices, TextureFormat.RGBA32, true, true)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "TerrainNormal"
            };

            var colors = new Color32[size * size];
            var height = new float[size * size];
            var normals = new Color32[size * size];
            byte dirtId = db.GetId("Dirt");

            for (int i = 0; i < slices; i++)
            {
                var b = db.blocks[i];
                b.materialSlice = i;
                b.topMaterialSlice = i;
                if (b.sideHasTopStrip && dirtId != 0) b.materialSlice = dirtId; // grass: dirt on the sides
                PaintSlice(b, size, seed + i * 31, colors, height);
                HeightToNormal(height, size, StyleNormalStrength(b.style), normals);
                albedo.SetPixels32(colors, i);
                normal.SetPixels32(normals, i);
            }
            albedo.Apply(true, false);
            normal.Apply(true, false);
            db.Initialize(force: true);
            return new Result { albedo = albedo, normal = normal };
        }

        private static float StyleNormalStrength(TextureStyle s) => s switch
        {
            TextureStyle.Rock => 6f, TextureStyle.Ore => 6f, TextureStyle.Gravel => 7f, TextureStyle.Bark => 6f,
            TextureStyle.Planks => 3f, TextureStyle.Dirt => 4f, TextureStyle.Grass => 3f, TextureStyle.Sand => 2.5f,
            TextureStyle.Leaves => 4f, _ => 2f
        };

        // ------------------------------------------------------------------ painting

        private static void PaintSlice(BlockDefinition b, int size, int seed, Color32[] colors, float[] height)
        {
            var noise = new Noise(seed);
            Color baseColor = b.sideColor;
            Color accent = b.accentColor;
            float inv = 1f / size;

            for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                float u = px * inv, v = py * inv;
                float h; Color c;
                switch (b.style)
                {
                    case TextureStyle.Dirt: Dirt(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Grass: Grass(noise, u, v, b.topColor, seed, out c, out h); break;
                    case TextureStyle.Sand: Sand(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Gravel: Gravel(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Planks: Planks(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Bark: Bark(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Leaves: Leaves(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Smooth: Smooth(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Lava: Lava(noise, u, v, baseColor, seed, out c, out h); break;
                    case TextureStyle.Ore: Rock(noise, u, v, baseColor, seed, out c, out h); OreSpecks(noise, u, v, accent, seed, ref c, ref h); break;
                    default: Rock(noise, u, v, baseColor, seed, out c, out h); break;
                }
                if (b.style != TextureStyle.Lava) c.a = 1f;   // lava keeps its glow mask in alpha
                colors[py * size + px] = c;
                height[py * size + px] = h;
            }
        }

        /// <summary>Tileable fbm in [-1,1]: four noise reads blended by position so the edges wrap.</summary>
        private static float TFbm(Noise n, float u, float v, float freq, int octaves, float offset)
        {
            float x = u * freq + offset, y = v * freq + offset * 1.7f;
            float a = n.Fbm2(x, y, octaves), b = n.Fbm2(x + freq, y, octaves), c = n.Fbm2(x, y + freq, octaves), d = n.Fbm2(x + freq, y + freq, octaves);
            float wx = 1f - u, wy = 1f - v;
            return (a * wx * wy + b * u * wy + c * wx * v + d * u * v) * 1.35f;
        }

        /// <summary>Tileable cellular noise: distance to nearest feature point (0..~1) and the cell's random value.</summary>
        private static void TCells(float u, float v, int cells, int seed, out float dist, out float cellValue)
        {
            float x = u * cells, y = v * cells;
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            dist = 10f; cellValue = 0f;
            for (int oy = -1; oy <= 1; oy++)
            for (int ox = -1; ox <= 1; ox++)
            {
                int cx = ix + ox, cy = iy + oy;
                int wx = ((cx % cells) + cells) % cells, wy = ((cy % cells) + cells) % cells;
                float fx = cx + Noise.Hash01(wx, wy, 1, seed), fy = cy + Noise.Hash01(wx, wy, 2, seed);
                float d = (fx - x) * (fx - x) + (fy - y) * (fy - y);
                if (d < dist) { dist = d; cellValue = Noise.Hash01(wx, wy, 3, seed); }
            }
            dist = Mathf.Sqrt(dist);
        }

        private static float Grain(float u, float v, int size, int seed) => Noise.Hash01((int)(u * size), (int)(v * size), 9, seed) - 0.5f;

        private static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        private static void Rock(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float large = TFbm(n, u, v, 3f, 4, 0f);
            float mid = TFbm(n, u, v, 9f, 3, 5f);
            float ridged = 1f - Mathf.Abs(TFbm(n, u, v, 4f, 2, 11f));
            float crack = Mathf.Clamp01((ridged - 0.78f) / 0.22f);
            h = 0.5f + large * 0.25f + mid * 0.12f - crack * 0.35f + Grain(u, v, 192, seed) * 0.04f;
            float k = 0.78f + large * 0.22f + mid * 0.12f - crack * 0.45f + Grain(u, v, 192, seed) * 0.08f;
            float tint = TFbm(n, u, v, 2f, 2, 23f) * 0.08f;
            c = new Color(baseColor.r * (k + tint), baseColor.g * k, baseColor.b * (k - tint * 0.5f), 1f);
        }

        private static void OreSpecks(Noise n, float u, float v, Color accent, int seed, ref Color c, ref float h)
        {
            TCells(u, v, 9, seed + 5, out float d, out float cell);
            if (cell > 0.42f) return;                       // only some cells carry ore
            float r = 0.16f + cell * 0.3f;
            if (d > r) return;
            float t = 1f - d / r;
            float shine = 0.85f + 0.5f * t * t;
            c = Color.Lerp(c, Shade(accent, shine), Mathf.Clamp01(t * 2.2f));
            h += t * 0.25f;
        }

        private static void Dirt(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float large = TFbm(n, u, v, 4f, 3, 2f);
            float fine = TFbm(n, u, v, 18f, 2, 7f);
            TCells(u, v, 14, seed + 1, out float d, out float cell);
            float pebble = cell > 0.7f ? Mathf.Clamp01((0.2f - d) / 0.2f) : 0f;
            h = 0.5f + large * 0.15f + fine * 0.15f + pebble * 0.3f + Grain(u, v, 192, seed) * 0.08f;
            float k = 0.8f + large * 0.2f + fine * 0.15f + Grain(u, v, 192, seed) * 0.18f + pebble * 0.3f;
            c = Shade(baseColor, k);
        }

        private static void Grass(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float blades = TFbm(n, u, v, 26f, 2, 3f);                 // fine clumps
            float patches = TFbm(n, u, v, 3f, 3, 9f);                 // yellow / green patches
            float streak = Mathf.Sin((u * 40f + patches * 3f) * Mathf.PI) * 0.5f;
            h = 0.5f + blades * 0.25f + streak * 0.1f + Grain(u, v, 192, seed) * 0.1f;
            float k = 0.82f + blades * 0.25f + Grain(u, v, 192, seed) * 0.15f;
            float yellow = Mathf.Clamp01(patches * 0.8f);
            c = new Color(baseColor.r * (k + yellow * 0.35f), baseColor.g * (k + yellow * 0.1f), baseColor.b * (k - yellow * 0.1f), 1f);
        }

        private static void Sand(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float ripple = Mathf.Sin((v * 7f + TFbm(n, u, v, 2f, 2, 4f) * 0.8f) * Mathf.PI * 2f) * 0.5f;
            float fine = TFbm(n, u, v, 20f, 2, 6f);
            h = 0.5f + ripple * 0.12f + fine * 0.08f + Grain(u, v, 192, seed) * 0.08f;
            float k = 0.9f + ripple * 0.08f + fine * 0.08f + Grain(u, v, 192, seed) * 0.12f;
            c = Shade(baseColor, k);
        }

        private static void Gravel(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            TCells(u, v, 11, seed + 2, out float d, out float cell);
            float dome = Mathf.Clamp01(1f - d * 2.4f);
            h = 0.3f + dome * 0.6f + Grain(u, v, 192, seed) * 0.05f;
            float k = 0.6f + cell * 0.6f * (0.6f + 0.4f * dome) + Grain(u, v, 192, seed) * 0.1f;
            float tint = (cell - 0.5f) * 0.1f;
            c = new Color(baseColor.r * (k + tint), baseColor.g * k, baseColor.b * (k - tint), 1f);
        }

        private static void Planks(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            const int boards = 4;
            float bv = v * boards;
            int board = (int)bv;
            float within = bv - board;
            float gap = within < 0.05f || within > 0.95f ? 1f : 0f;
            float grain = TFbm(n, u * 1f, v * 8f + board * 3f, 6f, 3, 2f + board);
            float lines = Mathf.Sin((v * 60f + grain * 2f) * Mathf.PI) * 0.5f;
            h = 0.5f + lines * 0.08f + grain * 0.1f - gap * 0.4f;
            float k = 0.82f + grain * 0.22f + lines * 0.08f - gap * 0.5f + Noise.Hash01(board, 0, 4, seed) * 0.12f;
            c = Shade(baseColor, k);
        }

        private static void Bark(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float ridges = TFbm(n, u * 1f, v * 0.25f, 14f, 3, 5f);          // stretched vertically
            float cracks = Mathf.Clamp01((Mathf.Abs(TFbm(n, u, v * 0.3f, 7f, 2, 8f)) - 0.1f) * 3f);
            h = 0.5f + ridges * 0.3f - (1f - cracks) * 0.35f;
            float k = 0.7f + ridges * 0.35f - (1f - cracks) * 0.45f + Grain(u, v, 192, seed) * 0.08f;
            c = Shade(baseColor, k);
        }

        private static void Leaves(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            TCells(u, v, 12, seed + 3, out float d, out float cell);
            float leaf = Mathf.Clamp01(1f - d * 2.6f);
            float patches = TFbm(n, u, v, 4f, 2, 6f);
            h = 0.3f + leaf * 0.6f;
            float k = 0.55f + leaf * 0.6f + cell * 0.25f + patches * 0.15f;
            c = new Color(baseColor.r * (k + patches * 0.25f), baseColor.g * k, baseColor.b * k, 1f);
        }

        private static void Smooth(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            float soft = TFbm(n, u, v, 3f, 3, 1f);
            h = 0.5f + soft * 0.1f + Grain(u, v, 192, seed) * 0.03f;
            float k = 0.92f + soft * 0.1f + Grain(u, v, 192, seed) * 0.05f;
            c = Shade(baseColor, k);
        }

        /// <summary>Dark cooled crust plates with bright molten cracks between them (the base colour is the glow).</summary>
        private static void Lava(Noise n, float u, float v, Color baseColor, int seed, out Color c, out float h)
        {
            TCells(u, v, 5, seed + 7, out float d, out float cell);
            float ridged = 1f - Mathf.Abs(TFbm(n, u, v, 5f, 3, 3f));
            float crack = Mathf.Clamp01((ridged - 0.72f) / 0.28f);
            float plateEdge = Mathf.Clamp01((d - 0.32f) / 0.12f);         // cells are plates; between them it glows
            float glow = Mathf.Clamp01(Mathf.Max(crack * crack, plateEdge) + TFbm(n, u, v, 2f, 2, 9f) * 0.15f);
            var crust = new Color(0.10f, 0.05f, 0.04f, 1f);
            var hot = new Color(baseColor.r, baseColor.g, baseColor.b, 1f);
            var white = new Color(1f, 0.92f, 0.7f, 1f);
            c = Color.Lerp(crust, Color.Lerp(hot, white, glow * glow * 0.6f), glow);
            c.a = glow;                                                    // alpha carries the emission mask
            h = 0.5f - glow * 0.3f + cell * 0.1f + Grain(u, v, 192, seed) * 0.03f;
        }

        private static void HeightToNormal(float[] height, int size, float strength, Color32[] normals)
        {
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int xl = (x - 1 + size) % size, xr = (x + 1) % size, yd = (y - 1 + size) % size, yu = (y + 1) % size;
                float dx = (height[y * size + xr] - height[y * size + xl]) * strength;
                float dy = (height[yu * size + x] - height[yd * size + x]) * strength;
                var nrm = new Vector3(-dx, -dy, 1f).normalized;
                normals[y * size + x] = new Color32(
                    (byte)Mathf.RoundToInt((nrm.x * 0.5f + 0.5f) * 255f),
                    (byte)Mathf.RoundToInt((nrm.y * 0.5f + 0.5f) * 255f),
                    (byte)Mathf.RoundToInt((nrm.z * 0.5f + 0.5f) * 255f), 255);
            }
        }
    }
}
