using UnityEngine;

namespace VoxelGame.Gameplay
{
    /// <summary>Wireframe box: the dig brush under the crosshair, a machine placement preview, or a targeted machine.</summary>
    public class BlockHighlight : MonoBehaviour
    {
        public Color idleColor = new Color(0.9f, 0.9f, 0.9f, 1f);
        public Color progressColor = new Color(1f, 0.85f, 0.2f, 1f);
        public Color validColor = new Color(0.3f, 1f, 0.4f, 1f);
        public Color invalidColor = new Color(1f, 0.3f, 0.25f, 1f);
        public float lineWidth = 0.012f;

        private LineRenderer _line;

        // A walk along the cube edges that covers all 12 of them (some twice).
        private static readonly Vector3[] Path =
        {
            new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(1,0,1), new Vector3(0,0,1), new Vector3(0,0,0),
            new Vector3(0,1,0), new Vector3(1,1,0), new Vector3(1,0,0), new Vector3(1,1,0), new Vector3(1,1,1),
            new Vector3(1,0,1), new Vector3(1,1,1), new Vector3(0,1,1), new Vector3(0,0,1), new Vector3(0,1,1), new Vector3(0,1,0),
        };

        private void Awake()
        {
            _line = gameObject.AddComponent<LineRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            _line.material = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            _line.widthMultiplier = lineWidth;
            _line.positionCount = Path.Length;
            _line.useWorldSpace = true;
            _line.loop = false;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 2;
            Hide();
        }

        public void ShowBox(Vector3 center, Vector3 size, Color color)
        {
            _line.enabled = true;
            for (int i = 0; i < Path.Length; i++)
                _line.SetPosition(i, center + Vector3.Scale(Path[i] - new Vector3(0.5f, 0.5f, 0.5f), size * 1.004f));
            _line.startColor = color;
            _line.endColor = color;
            if (_line.material.HasProperty("_BaseColor")) _line.material.SetColor("_BaseColor", color);
            else _line.material.color = color;
        }

        public void ShowProgress(Vector3 center, float size, float progress) =>
            ShowBox(center, Vector3.one * size, Color.Lerp(idleColor, progressColor, progress));

        public void ShowPlacement(Vector3 center, Vector3 size, bool valid) =>
            ShowBox(center, size, valid ? validColor : invalidColor);

        public void Hide()
        {
            if (_line != null) _line.enabled = false;
        }
    }
}
