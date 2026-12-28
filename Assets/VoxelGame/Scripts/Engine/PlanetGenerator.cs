using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace VoxelGame.Engine
{
    public enum PlanetKind { Grassland, Desert, Rocky, Ice, Volcanic }

    /// <summary>
    /// Where and how one ore appears inside a body. Depths are metres below the local surface, measured toward
    /// the core, so the same rules hold on every planet and moon. Ore comes in veins: ellipsoid clusters.
    /// </summary>
    [Serializable]
    public class OreSettings
    {
        public string block = "Coal Ore";
        public float minDepth = 0.5f;
        public float maxDepth = 5f;
        [Tooltip("Grid spacing of vein candidates in metres. Smaller = more veins.")]
        public float clusterSpacing = 7f;
        [Range(0f, 1f)] public float clusterChance = 0.5f;
        public float minRadius = 0.8f;
        public float maxRadius = 2f;
        [Range(0.1f, 1f)] public float density = 0.9f;
    }

    /// <summary>One planet or moon. Edit in the inspector on the VoxelUniverse component.</summary>
    [Serializable]
    public class PlanetDefinition
    {
        public string name = "Planet";
        public Vector3 position;
        [Tooltip("Mean radius in metres.")]
        public float radius = 30f;
        public int seed = 1;
        public PlanetKind kind = PlanetKind.Grassland;
        [Tooltip("Surface gravity in m/s^2.")]
        public float gravity = 12f;
        public float terrainAmplitude = 2.5f;
        [Tooltip("Hill frequency: cycles around the body.")]
        public float terrainFrequency = 2.2f;
        public int craterCount = 5;
        [Tooltip("Multiplies vein chance for every ore on this body.")]
        public float oreRichness = 1f;
        [Tooltip("Optional overrides. Empty = chosen by kind.")]
        public string surfaceBlock = "";
        public string subSurfaceBlock = "";
        public string rockBlock = "";
        public float subSurfaceDepth = 1.5f;
        [Header("Vegetation (grassland)")]
        [Tooltip("Trees and bushes per 100 square metres. 0 = none. Grassland bodies get vegetation by default.")]
        public float vegetationDensity = -1f;
        [Header("Landforms")]
        [Tooltip("Volcano cones with glowing lava calderas. -1 = chosen by kind.")]
        public int volcanoCount = -1;
        [Tooltip("Cone height in metres above the local terrain (capped for small bodies).")]
        public float volcanoHeight = 16f;
        [Tooltip("Long winding trenches. -1 = chosen by kind.")]
        public int valleyCount = -1;
        public float valleyDepth = 7f;
        [Tooltip("Half-width of a valley floor in metres.")]
        public float valleyWidth = 12f;
        [Header("Ring (cosmetic)")]
        public bool hasRing = false;
        [Tooltip("Inner and outer ring radius as multiples of the body radius.")]
        public float ringInner = 1.5f;
        public float ringOuter = 2.4f;
        [Tooltip("Tilt of the ring plane in degrees.")]
        public float ringTilt = 20f;
        public Color ringColor = new Color(0.82f, 0.74f, 0.62f, 1f);
        [Header("Orbit (moons)")]
        [Tooltip("Index of the body this one orbits, or -1 for a fixed body.")]
        public int orbitsIndex = -1;
        [Tooltip("Minutes for one full orbit. 0 = does not move.")]
        public float orbitPeriodMinutes = 0f;
        public Vector3 orbitAxis = Vector3.up;
        public List<OreSettings> ores = DefaultOres();

        public static List<OreSettings> DefaultOres() => new List<OreSettings>
        {
            new OreSettings { block = "Gravel",      minDepth = 0.3f, maxDepth = 30f, clusterSpacing = 7f,  clusterChance = 0.25f, minRadius = 0.8f, maxRadius = 1.8f, density = 1f },
            new OreSettings { block = "Coal Ore",    minDepth = 0.5f, maxDepth = 6f,  clusterSpacing = 6f,  clusterChance = 0.55f, minRadius = 0.9f, maxRadius = 2.0f, density = 0.9f },
            new OreSettings { block = "Copper Ore",  minDepth = 1.5f, maxDepth = 9f,  clusterSpacing = 7f,  clusterChance = 0.45f, minRadius = 0.8f, maxRadius = 1.8f, density = 0.85f },
            new OreSettings { block = "Iron Ore",    minDepth = 2f,   maxDepth = 12f, clusterSpacing = 7f,  clusterChance = 0.5f,  minRadius = 0.9f, maxRadius = 2.0f, density = 0.85f },
            new OreSettings { block = "Gold Ore",    minDepth = 5f,   maxDepth = 18f, clusterSpacing = 8f,  clusterChance = 0.35f, minRadius = 0.6f, maxRadius = 1.4f, density = 0.7f },
            new OreSettings { block = "Diamond Ore", minDepth = 8f,   maxDepth = 40f, clusterSpacing = 9f,  clusterChance = 0.3f,  minRadius = 0.5f, maxRadius = 1.1f, density = 0.6f },
        };
    }

    /// <summary>Height offsets around a sphere stored on a cube map, so the voxel fill can look them up cheaply.</summary>
    public sealed class CubeHeightMap
    {
        public readonly int res;
        private readonly float[] _data;

        public CubeHeightMap(int res, Func<Vector3, float> sample)
        {
            this.res = res;
            _data = new float[6 * res * res];
            for (int f = 0; f < 6; f++)
            for (int v = 0; v < res; v++)
            for (int u = 0; u < res; u++)
                _data[(f * res + v) * res + u] = sample(FaceUvToDir(f, (u + 0.5f) / res, (v + 0.5f) / res));
        }

        private static Vector3 FaceUvToDir(int face, float u, float v)
        {
            float a = u * 2f - 1f, b = v * 2f - 1f;
            switch (face)
            {
                case 0: return new Vector3(1f, b, -a).normalized;
                case 1: return new Vector3(-1f, b, a).normalized;
                case 2: return new Vector3(a, 1f, -b).normalized;
                case 3: return new Vector3(a, -1f, b).normalized;
                case 4: return new Vector3(a, b, 1f).normalized;
                default: return new Vector3(-a, b, -1f).normalized;
            }
        }

        private static void DirToFaceUv(Vector3 d, out int face, out float u, out float v)
        {
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y), az = Mathf.Abs(d.z);
            float a, b;
            if (ax >= ay && ax >= az)
            {
                if (d.x > 0f) { face = 0; a = -d.z / ax; b = d.y / ax; }
                else { face = 1; a = d.z / ax; b = d.y / ax; }
            }
            else if (ay >= az)
            {
                if (d.y > 0f) { face = 2; a = d.x / ay; b = -d.z / ay; }
                else { face = 3; a = d.x / ay; b = d.z / ay; }
            }
            else
            {
                if (d.z > 0f) { face = 4; a = d.x / az; b = d.y / az; }
                else { face = 5; a = -d.x / az; b = d.y / az; }
            }
            u = (a + 1f) * 0.5f; v = (b + 1f) * 0.5f;
        }

        public float Sample(Vector3 dir)
        {
            DirToFaceUv(dir, out int face, out float u, out float v);
            float fx = Mathf.Clamp(u * res - 0.5f, 0f, res - 1f), fy = Mathf.Clamp(v * res - 0.5f, 0f, res - 1f);
            int x0 = (int)fx, y0 = (int)fy;
            int x1 = Math.Min(x0 + 1, res - 1), y1 = Math.Min(y0 + 1, res - 1);
            float tx = fx - x0, ty = fy - y0;
            int b = face * res * res;
            float h00 = _data[b + y0 * res + x0], h10 = _data[b + y0 * res + x1];
            float h01 = _data[b + y1 * res + x0], h11 = _data[b + y1 * res + x1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), ty);
        }
    }

    /// <summary>
    /// Fills a sparse VoxelVolume with a round body: hills and craters on a sphere, surface layers by depth, ore
    /// veins by radial depth bands. Sections entirely outside the body stay empty and sections deep inside stay
    /// "uniform rock" until something digs into them; BuildSection regenerates any section deterministically.
    /// Constructed on the main thread (resolves block names); Generate() and BuildSection() are thread-safe.
    /// </summary>
    public sealed class PlanetGenerator
    {
        public readonly PlanetDefinition def;
        public readonly float voxelSize;
        public readonly int SizeVoxels;

        private readonly Noise _noise;
        private readonly CubeHeightMap _heights;
        private readonly byte _surface, _sub, _rock, _log, _leaves, _lava;
        private readonly byte[] _oreIds;
        private readonly OreSettings[] _ores;
        private readonly float _maxCraterDepth;
        private float _center, _radiusVox, _bandVox, _bandAboveVox;
        private readonly float _vegetation;
        private readonly int _vegSpacing, _vegReach;

        // Volcanoes: direction from the centre, cone radius (radians), cone height (metres).
        private readonly Vector3[] _volcDir;
        private readonly float[] _volcAng, _volcHeight;
        private readonly float _lavaDepthVox;

        /// <summary>Block ids this generator uses for ore veins (for the scanner).</summary>
        public byte[] OreIds => _oreIds;
        public byte RockId => _rock;
        public byte LavaId => _lava;
        public float MaxOreDepth { get { float m = 0f; foreach (var o in _ores) m = Mathf.Max(m, o.maxDepth); return m; } }
        /// <summary>Volcano calderas: unit direction from the centre and the caldera radius in metres (for lights).</summary>
        public (Vector3 dir, float calderaRadius)[] Volcanoes
        {
            get
            {
                var r = new (Vector3, float)[_volcDir.Length];
                for (int i = 0; i < r.Length; i++) r[i] = (_volcDir[i], _volcAng[i] * CalderaT * def.radius);
                return r;
            }
        }
        private const float CalderaT = 0.3f;   // caldera radius as a fraction of the cone radius

        public PlanetGenerator(PlanetDefinition def, float voxelSize, BlockDatabase db)
        {
            this.def = def;
            this.voxelSize = voxelSize;
            _noise = new Noise(def.seed);

            ResolveKind(def, out string surf, out string sub, out string rock);
            _surface = db.GetId(string.IsNullOrEmpty(def.surfaceBlock) ? surf : def.surfaceBlock);
            _sub = db.GetId(string.IsNullOrEmpty(def.subSurfaceBlock) ? sub : def.subSurfaceBlock);
            _rock = db.GetId(string.IsNullOrEmpty(def.rockBlock) ? rock : def.rockBlock);
            if (_rock == 0) _rock = db.GetId("Stone");
            if (_sub == 0) _sub = _rock;
            if (_surface == 0) _surface = _sub;
            _log = db.GetId("Log");
            _leaves = db.GetId("Leaves");
            _lava = db.GetId("Lava");
            _vegetation = def.vegetationDensity >= 0f ? def.vegetationDensity : (def.kind == PlanetKind.Grassland ? 1.2f : 0f);
            if (_log == 0 || _leaves == 0) _vegetation = 0f;
            _vegSpacing = Mathf.Max(2, Mathf.RoundToInt(7f / voxelSize));
            _vegReach = Mathf.RoundToInt(9f / voxelSize);

            var ores = new List<OreSettings>(); var ids = new List<byte>();
            foreach (var o in def.ores)
                if (db.TryGetId(o.block, out var id)) { ores.Add(o); ids.Add(id); }
            _ores = ores.ToArray(); _oreIds = ids.ToArray();

            int craters = Mathf.Max(0, def.craterCount);
            var cDir = new Vector3[craters]; var cRad = new float[craters]; var cDepth = new float[craters];
            _maxCraterDepth = 0f;
            for (int i = 0; i < craters; i++)
            {
                cDir[i] = new Vector3(Noise.Hash01(i, 1, 0, def.seed) - 0.5f, Noise.Hash01(i, 2, 0, def.seed) - 0.5f, Noise.Hash01(i, 3, 0, def.seed) - 0.5f).normalized;
                cRad[i] = Mathf.Lerp(0.08f, 0.26f, Noise.Hash01(i, 4, 0, def.seed));
                cDepth[i] = Mathf.Min(cRad[i] * def.radius * Mathf.Lerp(0.25f, 0.45f, Noise.Hash01(i, 5, 0, def.seed)), def.terrainAmplitude * 2.5f + 2f);
                _maxCraterDepth = Mathf.Max(_maxCraterDepth, cDepth[i]);
            }

            // Volcanoes: cones with a bowl on top. Placed away from the poles (beacons) and from each other.
            int volcanoes = def.volcanoCount >= 0 ? def.volcanoCount : DefaultVolcanoes(def.kind);
            if (_lava == 0) volcanoes = 0;
            float volcH = Mathf.Min(def.volcanoHeight, def.radius * 0.4f);
            _volcDir = new Vector3[volcanoes]; _volcAng = new float[volcanoes]; _volcHeight = new float[volcanoes];
            for (int i = 0; i < volcanoes; i++)
            {
                float lat = Mathf.Lerp(-0.9f, 0.9f, Noise.Hash01(i, 11, 0, def.seed));               // sin(latitude), away from the poles
                float lon = (i + Noise.Hash01(i, 12, 0, def.seed) * 0.6f) / volcanoes * Mathf.PI * 2f;  // spread around
                float cl = Mathf.Sqrt(1f - lat * lat);
                _volcDir[i] = new Vector3(cl * Mathf.Cos(lon), lat, cl * Mathf.Sin(lon));
                _volcHeight[i] = volcH * Mathf.Lerp(0.8f, 1.2f, Noise.Hash01(i, 13, 0, def.seed));
                float coneRadiusM = Mathf.Max(14f, _volcHeight[i] * 2.0f);
                _volcAng[i] = Mathf.Min(0.7f, coneRadiusM / def.radius);
            }
            _lavaDepthVox = 2.5f / voxelSize;

            // Valleys: winding trenches along great-circle arcs.
            int valleys = def.valleyCount >= 0 ? def.valleyCount : DefaultValleys(def.kind);
            float valleyDepth = Mathf.Min(def.valleyDepth, def.radius * 0.25f);
            float valleyW = Mathf.Min(0.5f, def.valleyWidth / def.radius);
            var vC = new Vector3[valleys]; var vT = new Vector3[valleys]; var vN = new Vector3[valleys]; var vL = new float[valleys]; var vPhase = new float[valleys];
            for (int i = 0; i < valleys; i++)
            {
                var c = new Vector3(Noise.Hash01(i, 21, 0, def.seed) - 0.5f, Noise.Hash01(i, 22, 0, def.seed) - 0.5f, Noise.Hash01(i, 23, 0, def.seed) - 0.5f).normalized;
                var any = new Vector3(Noise.Hash01(i, 24, 0, def.seed) - 0.5f, Noise.Hash01(i, 25, 0, def.seed) - 0.5f, Noise.Hash01(i, 26, 0, def.seed) - 0.5f);
                var t = Vector3.ProjectOnPlane(any, c).normalized;
                if (t.sqrMagnitude < 0.5f) t = Vector3.Cross(c, Vector3.up).normalized;
                vC[i] = c; vT[i] = t; vN[i] = Vector3.Cross(c, t);
                vL[i] = Mathf.Min(1.3f, Mathf.Lerp(0.8f, 1.4f, Noise.Hash01(i, 27, 0, def.seed)) * (def.radius * 1.1f) / def.radius);
                vPhase[i] = Noise.Hash01(i, 28, 0, def.seed) * 6.28f;
            }

            float freq = def.terrainFrequency;
            int res = Mathf.Clamp(Mathf.RoundToInt(def.radius * 2f), 64, 384);
            _heights = new CubeHeightMap(res, dir =>
            {
                float h = _noise.Fbm3(dir.x * freq + 10f, dir.y * freq + 20f, dir.z * freq + 30f, 5) * def.terrainAmplitude;
                h += Mathf.Abs(_noise.Perlin3(dir.x * freq * 3f, dir.y * freq * 3f, dir.z * freq * 3f)) * def.terrainAmplitude * 0.3f;
                for (int i = 0; i < craters; i++)
                {
                    float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(dir, cDir[i]), -1f, 1f));
                    float t = ang / cRad[i];
                    if (t < 1f) h -= cDepth[i] * (1f - t * t);
                    if (t < 1.35f) h += cDepth[i] * 0.3f * Mathf.Exp(-((t - 1f) * (t - 1f)) / 0.03f);
                }
                for (int i = 0; i < valleys; i++)
                {
                    float along = Mathf.Atan2(Vector3.Dot(dir, vT[i]), Vector3.Dot(dir, vC[i]));
                    if (Mathf.Abs(along) > vL[i] + valleyW) continue;
                    float lat = Mathf.Asin(Mathf.Clamp(Vector3.Dot(dir, vN[i]), -1f, 1f));
                    lat += Mathf.Sin(along * 5f + vPhase[i]) * valleyW * 0.7f;                      // meander
                    float w = lat / valleyW;
                    if (Mathf.Abs(w) >= 1.6f) continue;
                    float endFade = Mathf.Clamp01((vL[i] - Mathf.Abs(along)) / 0.25f);
                    float widthVar = 0.8f + 0.4f * Mathf.Sin(along * 3f + vPhase[i] * 2f);
                    float profile = Mathf.Clamp01(1f - (w * w) / widthVar);
                    h -= valleyDepth * profile * profile * endFade;
                    if (Mathf.Abs(w) > 1f) h += valleyDepth * 0.12f * endFade * Mathf.Exp(-(Mathf.Abs(w) - 1.2f) * (Mathf.Abs(w) - 1.2f) / 0.08f);
                }
                for (int i = 0; i < volcanoes; i++)
                {
                    float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(dir, _volcDir[i]), -1f, 1f));
                    float t = ang / _volcAng[i];
                    if (t >= 1f) continue;
                    float cone = 1f - t;
                    cone = cone * cone * (3f - 2f * cone);                                           // soft foot, steep near the top
                    h += _volcHeight[i] * cone;
                    float ct = t / CalderaT;
                    if (ct < 1f) h -= _volcHeight[i] * 0.5f * (1f - ct * ct);                     // caldera bowl
                }
                return h;
            });

            float maxUp = def.terrainAmplitude * 1.6f + (volcanoes > 0 ? volcH * 1.2f : 0f);
            float maxDown = def.terrainAmplitude * 1.6f + Mathf.Max(_maxCraterDepth * 0.4f, valleys > 0 ? valleyDepth : 0f);
            float band = Mathf.Max(maxUp, maxDown) + 1f;
            float extent = def.radius + band + (_vegetation > 0f ? 9f : 0f);
            SizeVoxels = Mathf.CeilToInt(extent * 2f / voxelSize);
            int sections = (SizeVoxels + VoxelVolume.SectionSize - 1) / VoxelVolume.SectionSize;
            _center = sections * VoxelVolume.SectionSize * 0.5f;
            _radiusVox = def.radius / voxelSize;
            _bandVox = band / voxelSize;
            _bandAboveVox = _bandVox + (_vegetation > 0f ? 9f / voxelSize : 0f);
        }

        private static int DefaultVolcanoes(PlanetKind kind) => kind switch
        {
            PlanetKind.Volcanic => 3, PlanetKind.Rocky => 1, PlanetKind.Grassland => 1, _ => 0
        };

        private static int DefaultValleys(PlanetKind kind) => kind switch
        {
            PlanetKind.Grassland => 3, PlanetKind.Rocky => 2, PlanetKind.Desert => 2, PlanetKind.Ice => 1, PlanetKind.Volcanic => 1, _ => 0
        };

        /// <summary>True when a direction lies on a volcano's cone (no vegetation there).</summary>
        private bool OnVolcano(Vector3 dir)
        {
            for (int i = 0; i < _volcDir.Length; i++)
                if (Vector3.Dot(dir, _volcDir[i]) > Mathf.Cos(_volcAng[i] * 0.8f)) return true;
            return false;
        }

        /// <summary>True when a direction lies inside a volcano's caldera (lava lake).</summary>
        private bool InCaldera(Vector3 dir)
        {
            for (int i = 0; i < _volcDir.Length; i++)
            {
                float cosA = Vector3.Dot(dir, _volcDir[i]);
                float limit = Mathf.Cos(_volcAng[i] * CalderaT * 0.85f);
                if (cosA > limit) return true;
            }
            return false;
        }

        private static void ResolveKind(PlanetDefinition def, out string surface, out string sub, out string rock)
        {
            switch (def.kind)
            {
                case PlanetKind.Desert: surface = "Sand"; sub = "Sand"; rock = "Stone"; break;
                case PlanetKind.Rocky: surface = "Regolith"; sub = "Gravel"; rock = "Stone"; break;
                case PlanetKind.Ice: surface = "Snow"; sub = "Snow"; rock = "Stone"; break;
                case PlanetKind.Volcanic: surface = "Basalt"; sub = "Basalt"; rock = "Basalt"; break;
                default: surface = "Grass"; sub = "Dirt"; rock = "Stone"; break;
            }
        }

        /// <summary>Height offset (metres) of the surface in a direction from the centre.</summary>
        public float Height(Vector3 dir) => _heights.Sample(dir);

        public void Generate(VoxelVolume vol)
        {
            vol.sectionFactory = BuildSection;
            int n = vol.sections;
            const int S = VoxelVolume.SectionSize;
            float outer = _radiusVox + _bandAboveVox, inner = Mathf.Max(0f, _radiusVox - _bandVox);
            int total = n * n * n;

            // Half the cores: the other half mesh what has already been generated.
            Parallel.For(0, total, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, index =>
            {
                int sx = index % n, sz = (index / n) % n, sy = index / (n * n);
                // Distance range from the centre to this section's box.
                float minD2 = 0f, maxD2 = 0f;
                for (int axis = 0; axis < 3; axis++)
                {
                    float lo = (axis == 0 ? sx : axis == 1 ? sy : sz) * S - _center, hi = lo + S;
                    float nearest = lo > 0f ? lo : hi < 0f ? -hi : 0f;
                    float farthest = Mathf.Max(Mathf.Abs(lo), Mathf.Abs(hi));
                    minD2 += nearest * nearest; maxD2 += farthest * farthest;
                }
                if (minD2 > outer * outer) { vol.SetUniform(index, 0); return; }
                if (maxD2 < inner * inner) { vol.SetUniform(index, _rock); return; }
                var data = BuildSection(sx, sy, sz);
                int solid = 0;
                for (int i = 0; i < data.Length; i++) if (data[i] != 0) solid++;
                // Only sections the surface actually passes through are stored. Fully solid ones (ore veins
                // included) stay uniform rock and regenerate, ore and all, the moment something digs into them.
                if (solid == 0) vol.SetUniform(index, 0);
                else if (solid == VoxelVolume.SectionVoxels) vol.SetUniform(index, _rock);
                else vol.SetSection(index, data, solid);
            });

            vol.RecountTotal();
            vol.IsGenerated = true;
        }

        /// <summary>Deterministic contents of one section: layers by depth, then ore veins. Safe on any thread.</summary>
        public byte[] BuildSection(int sx, int sy, int sz)
        {
            const int S = VoxelVolume.SectionSize;
            var data = new byte[VoxelVolume.SectionVoxels];
            int ox = sx * S, oy = sy * S, oz = sz * S;
            float c = _center, rV = _radiusVox, band = _bandVox;
            float outer2 = (rV + band) * (rV + band), inner2 = Mathf.Max(0f, rV - band) * Mathf.Max(0f, rV - band);
            float surfaceVox = Mathf.Max(1f, 1f / voxelSize * 0.35f);
            bool anyTerrain = false;
            {
                // Quick reject for sections entirely above the terrain band (only vegetation can live there).
                float minD2 = 0f;
                for (int axis = 0; axis < 3; axis++)
                {
                    float lo = (axis == 0 ? ox : axis == 1 ? oy : oz) - c, hi = lo + S;
                    float nearest = lo > 0f ? lo : hi < 0f ? -hi : 0f;
                    minD2 += nearest * nearest;
                }
                anyTerrain = minD2 <= outer2;
            }
            float subVox = def.subSurfaceDepth / voxelSize;
            bool hasLava = _volcDir.Length > 0;

            if (anyTerrain)
            for (int y = 0; y < S; y++)
            {
                float py = oy + y + 0.5f - c;
                for (int z = 0; z < S; z++)
                {
                    float pz = oz + z + 0.5f - c;
                    int row = (y * S + z) * S;
                    for (int x = 0; x < S; x++)
                    {
                        float px = ox + x + 0.5f - c;
                        float d2 = px * px + py * py + pz * pz;
                        if (d2 > outer2) continue;
                        if (d2 < inner2) { data[row + x] = _rock; continue; }
                        float dist = Mathf.Sqrt(d2);
                        if (dist < 1e-3f) { data[row + x] = _rock; continue; }
                        var dir = new Vector3(px / dist, py / dist, pz / dist);
                        float depth = rV + _heights.Sample(dir) / voxelSize - dist;
                        if (depth < 0f) continue;
                        if (hasLava && depth < _lavaDepthVox && InCaldera(dir)) { data[row + x] = _lava; continue; }
                        data[row + x] = depth < surfaceVox ? _surface : depth < subVox ? _sub : _rock;
                    }
                }
            }

            if (anyTerrain) for (int o = 0; o < _ores.Length; o++) StampVeins(data, ox, oy, oz, o);
            if (_vegetation > 0f) StampVegetation(data, ox, oy, oz);
            return data;
        }

        /// <summary>
        /// Trees and bushes. Candidates sit on a global 3D grid; the ones whose cell straddles the surface grow
        /// there, "up" being the radial direction. Logs and leaves are ordinary minable voxels.
        /// </summary>
        private void StampVegetation(byte[] data, int ox, int oy, int oz)
        {
            const int S = VoxelVolume.SectionSize;
            int sp = _vegSpacing, reach = _vegReach;
            float c = _center, rV = _radiusVox;
            float chance = Mathf.Clamp01(_vegetation * 0.3f);
            int gx0 = FloorDiv(ox - reach, sp), gx1 = FloorDiv(ox + S + reach, sp);
            int gy0 = FloorDiv(oy - reach, sp), gy1 = FloorDiv(oy + S + reach, sp);
            int gz0 = FloorDiv(oz - reach, sp), gz1 = FloorDiv(oz + S + reach, sp);

            for (int gz = gz0; gz <= gz1; gz++)
            for (int gy = gy0; gy <= gy1; gy++)
            for (int gx = gx0; gx <= gx1; gx++)
            {
                int salt = 900;
                if (Noise.Hash01(gx, gy, gz, def.seed + salt) >= chance) continue;
                float cx = gx * sp + Noise.Hash01(gx, gy, gz, def.seed + salt + 1) * sp;
                float cy = gy * sp + Noise.Hash01(gx, gy, gz, def.seed + salt + 2) * sp;
                float cz = gz * sp + Noise.Hash01(gx, gy, gz, def.seed + salt + 3) * sp;
                float px = cx - c, py = cy - c, pz = cz - c;
                float dist = Mathf.Sqrt(px * px + py * py + pz * pz);
                if (dist < 1f) continue;
                var dir = new Vector3(px / dist, py / dist, pz / dist);
                float surf = rV + _heights.Sample(dir) / voxelSize;
                if (Mathf.Abs(dist - surf) > sp * 0.6f) continue;       // only the grid layer at the surface
                if (OnVolcano(dir)) continue;                            // bare slopes around the calderas
                // Skip crater floors and steep spots: compare with the height a little way off.
                Vector3 baseV = new Vector3(c, c, c) + dir * (surf - 0.5f / voxelSize);

                bool bush = Noise.Hash01(gx, gy, gz, def.seed + salt + 4) < 0.45f;
                float h = bush ? 0f : (3f + Noise.Hash01(gx, gy, gz, def.seed + salt + 5) * 3.5f) / voxelSize;
                float trunkR = Mathf.Max(0.6f, 0.3f / voxelSize);
                float canopyR = (bush ? 0.6f + Noise.Hash01(gx, gy, gz, def.seed + salt + 6) * 0.5f
                                      : 1.4f + Noise.Hash01(gx, gy, gz, def.seed + salt + 6) * 1.2f) / voxelSize;
                Vector3 canopyC = baseV + dir * (h + canopyR * 0.6f);
                float extent = h + canopyR + 1f;

                int x0 = Mathf.Max(ox, (int)(baseV.x - extent)), x1 = Mathf.Min(ox + S - 1, (int)(baseV.x + extent) + 1);
                int y0 = Mathf.Max(oy, (int)(baseV.y - extent)), y1 = Mathf.Min(oy + S - 1, (int)(baseV.y + extent) + 1);
                int z0 = Mathf.Max(oz, (int)(baseV.z - extent)), z1 = Mathf.Min(oz + S - 1, (int)(baseV.z + extent) + 1);
                if (x0 > x1 || y0 > y1 || z0 > z1) continue;

                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = ((y - oy) * S + (z - oz)) * S + (x - ox);
                    if (data[i] != 0) continue;                              // never overwrite terrain
                    var v = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
                    Vector3 rel = v - baseV;
                    float t = Vector3.Dot(rel, dir);
                    if (!bush && t >= -1f && t <= h)
                    {
                        float q = (rel - dir * t).magnitude;
                        if (q <= trunkR) { data[i] = _log; continue; }
                    }
                    Vector3 d = v - canopyC;
                    float rough = 1f + (Noise.Hash01(x, y, z, def.seed + salt) - 0.5f) * 0.35f;
                    if (d.sqrMagnitude <= canopyR * canopyR * rough) data[i] = _leaves;
                }
            }
        }

        /// <summary>Stamp every vein whose bounds touch this section. Veins hash from a global grid, so neighbours agree.</summary>
        private void StampVeins(byte[] data, int ox, int oy, int oz, int o)
        {
            const int S = VoxelVolume.SectionSize;
            var ore = _ores[o];
            byte oreId = _oreIds[o];
            int spacing = Mathf.Max(2, Mathf.RoundToInt(ore.clusterSpacing / voxelSize));
            int maxR = Mathf.CeilToInt(ore.maxRadius * 1.6f / voxelSize) + 1;
            int salt = 500 + o * 13;
            float chance = Mathf.Clamp01(ore.clusterChance * def.oreRichness);
            float c = _center, rV = _radiusVox;

            int gx0 = FloorDiv(ox - maxR, spacing), gx1 = FloorDiv(ox + S + maxR, spacing);
            int gy0 = FloorDiv(oy - maxR, spacing), gy1 = FloorDiv(oy + S + maxR, spacing);
            int gz0 = FloorDiv(oz - maxR, spacing), gz1 = FloorDiv(oz + S + maxR, spacing);

            for (int gz = gz0; gz <= gz1; gz++)
            for (int gy = gy0; gy <= gy1; gy++)
            for (int gx = gx0; gx <= gx1; gx++)
            {
                if (Noise.Hash01(gx, gy, gz, def.seed + salt) >= chance) continue;
                float cx = gx * spacing + Noise.Hash01(gx, gy, gz, def.seed + salt + 1) * spacing;
                float cy = gy * spacing + Noise.Hash01(gx, gy, gz, def.seed + salt + 2) * spacing;
                float cz = gz * spacing + Noise.Hash01(gx, gy, gz, def.seed + salt + 3) * spacing;
                float px = cx - c, py = cy - c, pz = cz - c;
                float dist = Mathf.Sqrt(px * px + py * py + pz * pz);
                if (dist < 1f) continue;
                var dir = new Vector3(px / dist, py / dist, pz / dist);
                float depth = (rV + _heights.Sample(dir) / voxelSize - dist) * voxelSize;
                if (depth < ore.minDepth || depth > ore.maxDepth) continue;

                float r = Mathf.Lerp(ore.minRadius, ore.maxRadius, Noise.Hash01(gx, gy, gz, def.seed + salt + 4)) / voxelSize;
                float rx = r * (0.7f + 0.9f * Noise.Hash01(gx, gy, gz, def.seed + salt + 5));
                float ry = r * (0.7f + 0.9f * Noise.Hash01(gx, gy, gz, def.seed + salt + 6));
                float rz = r * (0.7f + 0.9f * Noise.Hash01(gx, gy, gz, def.seed + salt + 7));
                int x0 = Mathf.Max(ox, (int)(cx - rx) - 1), x1 = Mathf.Min(ox + S - 1, (int)(cx + rx) + 1);
                int y0 = Mathf.Max(oy, (int)(cy - ry) - 1), y1 = Mathf.Min(oy + S - 1, (int)(cy + ry) + 1);
                int z0 = Mathf.Max(oz, (int)(cz - rz) - 1), z1 = Mathf.Min(oz + S - 1, (int)(cz + rz) + 1);
                if (x0 > x1 || y0 > y1 || z0 > z1) continue;

                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = (x + 0.5f - cx) / rx, dy = (y + 0.5f - cy) / ry, dz = (z + 0.5f - cz) / rz;
                    float e = dx * dx + dy * dy + dz * dz;
                    float edge = 1f + (Noise.Hash01(x, y, z, def.seed + salt) - 0.5f) * 0.6f;
                    if (e > edge) continue;
                    if (ore.density < 1f && Noise.Hash01(x, y, z, def.seed + salt + 9) > ore.density) continue;
                    int i = ((y - oy) * S + (z - oz)) * S + (x - ox);
                    if (data[i] == _rock) data[i] = oreId;
                }
            }
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
    }
}
