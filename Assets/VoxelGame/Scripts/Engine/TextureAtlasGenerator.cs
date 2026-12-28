using System.Collections.Generic;
using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>Fixed colours available to voxel models (debris, fuses, etc.). Tile = database.paletteStartTile + index.</summary>
    public enum PaletteColor
    {
        Black, White, Red, DarkRed, Yellow, Orange, Green, Blue, Brown, Grey, LightGrey, Rope, Cyan, Magenta
    }

    /// <summary>
    /// Builds the one texture every voxel in the game uses, straight from the colours in the BlockDatabase.
    /// No art assets needed: a block gets three 16x16 noise tiles (top / side / bottom), tools and explosives get
    /// flat tiles for their models, and a small palette of fixed colours comes last.
    /// Deterministic, so runtime and editor builds always agree on tile indices.
    /// </summary>
    public static class TextureAtlasGenerator
    {
        public static readonly Color[] Palette =
        {
            new Color(0.05f, 0.05f, 0.05f), Color.white, new Color(0.85f, 0.1f, 0.1f), new Color(0.45f, 0.05f, 0.05f),
            new Color(0.95f, 0.85f, 0.2f), new Color(0.95f, 0.5f, 0.1f), new Color(0.2f, 0.7f, 0.25f), new Color(0.2f, 0.4f, 0.9f),
            new Color(0.45f, 0.3f, 0.15f), new Color(0.4f, 0.4f, 0.42f), new Color(0.7f, 0.7f, 0.72f), new Color(0.75f, 0.65f, 0.4f),
            new Color(0.2f, 0.95f, 1f), new Color(1f, 0.25f, 0.9f)
        };

        private const int T = TextureAtlas.TilePixels;

        /// <summary>Assigns tile indices into the database and returns the painted atlas.</summary>
        public static Texture2D Build(BlockDatabase db, int seed = 12345)
        {
            var tex = new Texture2D(TextureAtlas.AtlasPixels, TextureAtlas.AtlasPixels, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "VoxelAtlas"
            };
            var pixels = new Color32[TextureAtlas.AtlasPixels * TextureAtlas.AtlasPixels];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 0, 255, 255);

            int next = 0;
            foreach (var b in db.blocks)
            {
                b.topTile = next++;    PaintNoiseTile(pixels, b.topTile, b.topColor, b.accentColor, b.noiseAmount, seed, false, Color.clear);
                b.sideTile = next++;   PaintNoiseTile(pixels, b.sideTile, b.sideColor, b.accentColor, b.noiseAmount, seed, b.sideHasTopStrip, b.topColor);
                b.bottomTile = next++; PaintNoiseTile(pixels, b.bottomTile, b.bottomColor, b.accentColor, b.noiseAmount, seed, false, Color.clear);
            }
            foreach (var t in db.tools)
            {
                t.headTile = next++;   PaintNoiseTile(pixels, t.headTile, t.headColor, Color.clear, 0.06f, seed, false, Color.clear);
                t.handleTile = next++; PaintNoiseTile(pixels, t.handleTile, t.handleColor, Color.clear, 0.08f, seed, false, Color.clear);
            }
            foreach (var e in db.explosives)
            {
                e.bodyTile = next++;   PaintNoiseTile(pixels, e.bodyTile, e.bodyColor, Color.clear, 0.05f, seed, false, Color.clear);
            }
            foreach (var w in db.weapons)
            {
                // Weapons get flat, clean tiles (no grain) so the held models read as machined metal.
                w.bodyTile = next++;   PaintNoiseTile(pixels, w.bodyTile, w.bodyColor, Color.clear, 0.008f, seed, false, Color.clear);
                w.accentTile = next++; PaintNoiseTile(pixels, w.accentTile, w.accentColor, Color.clear, 0.008f, seed, false, Color.clear);
            }
            foreach (var it in db.items)
            {
                it.tile = next++;      PaintNoiseTile(pixels, it.tile, it.color, Color.clear, 0.08f, seed, false, Color.clear);
            }
            foreach (var m in db.machines)
            {
                m.primaryTile = next++;   PaintNoiseTile(pixels, m.primaryTile, m.primaryColor, Color.clear, 0.07f, seed, false, Color.clear);
                m.secondaryTile = next++; PaintNoiseTile(pixels, m.secondaryTile, m.secondaryColor, Color.clear, 0.05f, seed, false, Color.clear);
            }
            db.paletteStartTile = next;
            foreach (var c in Palette)
            {
                PaintNoiseTile(pixels, next++, c, Color.clear, 0.04f, seed, false, Color.clear);
            }
            if (next > TextureAtlas.TilesPerRow * TextureAtlas.TilesPerRow)
                Debug.LogError($"Voxel atlas overflow: {next} tiles requested, atlas holds {TextureAtlas.TilesPerRow * TextureAtlas.TilesPerRow}. Increase TextureAtlas.TilesPerRow.");

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            db.Initialize(force: true);
            return tex;
        }

        public static int PaletteTile(BlockDatabase db, PaletteColor c) => db.paletteStartTile + (int)c;

        private static void PaintNoiseTile(Color32[] pixels, int tile, Color baseColor, Color accent, float noise, int seed,
            bool topStrip, Color stripColor)
        {
            int ox = (tile % TextureAtlas.TilesPerRow) * T;
            int oy = (tile / TextureAtlas.TilesPerRow) * T;

            for (int py = 0; py < T; py++)
            for (int px = 0; px < T; px++)
            {
                // Two octaves of hashed noise: coarse 4x4 blobs plus per-pixel grain.
                float coarse = Noise.Hash01(px >> 2, py >> 2, tile, seed) - 0.5f;
                float fine = Noise.Hash01(px, py, tile, seed + 1) - 0.5f;
                float v = 1f + (coarse * 0.6f + fine * 0.4f) * 2f * noise;
                Color c = baseColor * v;

                if (topStrip && py >= T - 3)
                {
                    float edge = Noise.Hash01(px, 0, tile, seed + 2);
                    if (py > T - 3 || edge > 0.4f) c = stripColor * (1f + fine * 0.3f);
                }

                if (accent.a > 0f)
                {
                    // Ore specks: 2x2 blobs seeded per 4x4 cell, roughly one cell in three.
                    int cx = px >> 2, cy = py >> 2;
                    if (Noise.Hash01(cx, cy, tile, seed + 3) > 0.62f)
                    {
                        int sx = (int)(Noise.Hash01(cx, cy, tile, seed + 4) * 3f);
                        int sy = (int)(Noise.Hash01(cx, cy, tile, seed + 5) * 3f);
                        int lx = px & 3, ly = py & 3;
                        if (lx >= sx && lx < sx + 2 && ly >= sy && ly < sy + 2)
                            c = accent * (1f + fine * 0.5f);
                    }
                }

                c.a = 1f;
                pixels[(oy + py) * TextureAtlas.AtlasPixels + ox + px] = c;
            }
        }
    }
}
