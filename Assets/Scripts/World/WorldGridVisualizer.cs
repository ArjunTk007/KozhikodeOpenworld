using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Draws the 8x8 (64-chunk) Kozhikode world grid in the Scene View for easy spatial reference.
    /// Has zero runtime cost outside the Editor.
    /// </summary>
    public class WorldGridVisualizer : MonoBehaviour
    {
        [SerializeField] private bool showGrid = true;
        [SerializeField] private bool showChunkLabels = true;
        [SerializeField] private int highlightedChunkId = 25;
        [SerializeField] private float gridY = 0.5f;

        private void OnDrawGizmos()
        {
            if (!showGrid)
            {
                return;
            }

            Gizmos.color = new Color(1f, 1f, 1f, 0.25f);
            float size = WorldGridConfig.ChunkSizeMeters;

            for (int col = 0; col <= WorldGridConfig.GridColumns; col++)
            {
                float x = col * size;
                Gizmos.DrawLine(new Vector3(x, gridY, 0f), new Vector3(x, gridY, WorldGridConfig.WorldLengthMeters));
            }

            for (int row = 0; row <= WorldGridConfig.GridRows; row++)
            {
                float z = row * size;
                Gizmos.DrawLine(new Vector3(0f, gridY, z), new Vector3(WorldGridConfig.WorldWidthMeters, gridY, z));
            }

            if (highlightedChunkId >= 1 && highlightedChunkId <= WorldGridConfig.TotalChunks)
            {
                Vector3 center = WorldGridConfig.GetChunkCenter(highlightedChunkId);
                center.y = gridY;
                Gizmos.color = new Color(0.2f, 0.9f, 0.4f, 0.9f);
                Gizmos.DrawWireCube(center, new Vector3(size, 2f, size));
            }

#if UNITY_EDITOR
            if (showChunkLabels)
            {
                GUIStyle style = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f, 0.95f, 0.6f, 0.85f) }
                };

                for (int id = 1; id <= WorldGridConfig.TotalChunks; id++)
                {
                    Vector3 center = WorldGridConfig.GetChunkCenter(id);
                    center.y = gridY + 5f;
                    Handles.Label(center, $"Chunk {id:00}", style);
                }
            }
#endif
        }
    }
}
