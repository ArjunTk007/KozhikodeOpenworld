using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Ensures a 3D TextMesh always loads an OS font supporting Malayalam Unicode + English
    /// (Nirmala UI / Kartika on Windows) so shop signboards survive scene saves & Play Mode cleanly.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(TextMesh))]
    public class MalayalamDynamicText : MonoBehaviour
    {
        [SerializeField] private string displayText = "മിഠായി തെരുവ്  •  SM STREET";
        [SerializeField] private int fontSize = 42;
        [SerializeField] private Color textColor = Color.white;
        [SerializeField] private float characterSize = 0.12f;

        private Font _runtimeFont;

        public void Configure(string text, int size, Color color, float charSize = 0.12f)
        {
            displayText = text;
            fontSize = size;
            textColor = color;
            characterSize = charSize;
            ApplyFont();
        }

        private void OnEnable()
        {
            ApplyFont();
        }

        private void OnDestroy()
        {
            if (_runtimeFont != null)
            {
                if (Application.isPlaying) Destroy(_runtimeFont);
                else DestroyImmediate(_runtimeFont);
                _runtimeFont = null;
            }
        }

        private void ApplyFont()
        {
            TextMesh tm = GetComponent<TextMesh>();
            if (tm == null) return;

            if (_runtimeFont == null)
            {
                _runtimeFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Nirmala UI", "Kartika", "Noto Sans Malayalam", "Segoe UI", "Arial" },
                    Mathf.Clamp(fontSize, 18, 72));
            }

            if (_runtimeFont != null)
            {
                tm.font = _runtimeFont;
                MeshRenderer mr = GetComponent<MeshRenderer>();
                if (mr != null && _runtimeFont.material != null)
                {
                    mr.sharedMaterial = _runtimeFont.material;
                }
            }

            tm.text = displayText;
            tm.fontSize = fontSize;
            tm.characterSize = characterSize;
            tm.color = textColor;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
        }
    }
}
