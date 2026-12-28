using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VoxelGame.Gameplay
{
    /// <summary>
    /// Three graphics presets switched with F2 and remembered between runs. Low is meant for weak PCs: it uses
    /// the "Mobile" URP asset (no light shadows, no SSAO, small shadow map), renders at 80 percent resolution,
    /// turns off every shadow except the sun's and halves the debris budgets.
    /// </summary>
    public class QualityController : MonoBehaviour
    {
        public enum Preset { Low, Medium, High }

        public static QualityController Instance { get; private set; }
        public Preset Current { get; private set; } = Preset.High;

        private const string PrefKey = "VoxelGame.Quality";
        private float _applyAt = -1f;

        private void Awake()
        {
            Instance = this;
            Current = (Preset)PlayerPrefs.GetInt(PrefKey, (int)Preset.High);
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Start() => Apply(Current);

        private void Update()
        {
            if (GameInput.QualityCycle)
            {
                Apply((Preset)(((int)Current + 1) % 3));
                PlayerInteraction.Instance?.ShowMessage($"Graphics: {Current}  (F2 cycles)");
            }
            // Lights spawned after the switch (ship lamps, beacons) are caught by a late re-apply.
            if (_applyAt > 0f && Time.time >= _applyAt) { _applyAt = -1f; ApplyLights(); }
        }

        public void Apply(Preset preset)
        {
            Current = preset;
            PlayerPrefs.SetInt(PrefKey, (int)preset);

            // Pick the URP asset by quality level name: "Mobile" is the stripped-down one.
            string want = preset == Preset.Low ? "Mobile" : "PC";
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++) if (names[i] == want) { QualitySettings.SetQualityLevel(i, true); break; }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                switch (preset)
                {
                    case Preset.Low:
                        urp.renderScale = 0.8f; urp.shadowDistance = 45f; urp.shadowCascadeCount = 1; urp.msaaSampleCount = 1;
                        break;
                    case Preset.Medium:
                        urp.renderScale = 1f; urp.shadowDistance = 90f; urp.shadowCascadeCount = 2; urp.msaaSampleCount = 1;
                        break;
                    default:
                        urp.renderScale = 1f; urp.shadowDistance = 160f; urp.shadowCascadeCount = 4; urp.msaaSampleCount = 1;
                        break;
                }
            }

            // SSAO is a renderer feature sub-asset; toggle every loaded instance.
            foreach (var ssao in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>())
                ssao.SetActive(preset == Preset.High);

            VoxelEffects.MaxDebris = preset == Preset.Low ? 120 : preset == Preset.Medium ? 220 : 350;
            MinedChunk.MaxLive = preset == Preset.Low ? 90 : preset == Preset.Medium ? 150 : 220;
            var scanner = FindFirstObjectByType<Scanner>();
            if (scanner != null) scanner.maxCubes = preset == Preset.Low ? 15000 : preset == Preset.Medium ? 25000 : 40000;

            ApplyLights();
            _applyAt = Time.time + 2f;
        }

        private void ApplyLights()
        {
            bool shadows = Current == Preset.High;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) continue;
                if (l.name == "Headlamp") { l.shadows = Current == Preset.Low ? LightShadows.None : LightShadows.Soft; continue; }
                l.shadows = shadows && l.type == LightType.Spot ? LightShadows.Soft : LightShadows.None;
            }
        }
    }
}
