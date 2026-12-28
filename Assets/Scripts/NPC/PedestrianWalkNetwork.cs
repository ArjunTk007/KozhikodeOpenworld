using System;
using System.Collections.Generic;
using UnityEngine;

namespace KozhikodeOpenWorld.NPC
{
    /// <summary>
    /// Stores walkable pedestrian routes across Kozhikode (SM Street pedestrian zones
    /// plus left/right sidewalks generated alongside drivable roads).
    /// </summary>
    public class PedestrianWalkNetwork : MonoBehaviour
    {
        [Serializable]
        public class WalkPath
        {
            public string pathName;
            public bool isPedestrianStreet;
            public List<Vector3> points = new List<Vector3>();
        }

        [SerializeField] private List<WalkPath> paths = new List<WalkPath>();

        private Dictionary<long, List<int>> _spatialCells;
        private readonly List<int> _queryBuffer = new List<int>(128);
        private const float CellSize = 200f;

        public int PathCount => paths.Count;

        private void Awake()
        {
            RebuildSpatialIndex();
        }

        public void SetPaths(List<WalkPath> newPaths)
        {
            paths = newPaths ?? new List<WalkPath>();
            _spatialCells = null;
        }

        public void GetNearbyPathIndices(Vector3 worldPos, int cellRadius, List<int> results)
        {
            results.Clear();
            if (_spatialCells == null) RebuildSpatialIndex();

            int cx = Mathf.FloorToInt(worldPos.x / CellSize);
            int cz = Mathf.FloorToInt(worldPos.z / CellSize);
            HashSet<int> seen = new HashSet<int>();

            for (int dz = -cellRadius; dz <= cellRadius; dz++)
            {
                for (int dx = -cellRadius; dx <= cellRadius; dx++)
                {
                    long key = PackCell(cx + dx, cz + dz);
                    if (_spatialCells.TryGetValue(key, out List<int> list))
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            int idx = list[i];
                            if (seen.Add(idx)) results.Add(idx);
                        }
                    }
                }
            }
        }

        private void RebuildSpatialIndex()
        {
            _spatialCells = new Dictionary<long, List<int>>();
            HashSet<long> added = new HashSet<long>();

            for (int i = 0; i < paths.Count; i++)
            {
                WalkPath p = paths[i];
                if (p == null || p.points == null || p.points.Count < 2) continue;
                added.Clear();
                for (int k = 0; k < p.points.Count; k++)
                {
                    Vector3 pt = p.points[k];
                    long key = PackCell(Mathf.FloorToInt(pt.x / CellSize), Mathf.FloorToInt(pt.z / CellSize));
                    if (!added.Add(key)) continue;
                    if (!_spatialCells.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>();
                        _spatialCells[key] = list;
                    }
                    list.Add(i);
                }
            }
        }

        private static long PackCell(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        public WalkPath GetPath(int index)
        {
            if (index < 0 || index >= paths.Count) return null;
            return paths[index];
        }

        public bool TryFindNextPath(
            Vector3 endPos,
            Vector3 currentDir,
            int excludePathIndex,
            out int nextPathIndex,
            out int nextPointIndex,
            out int nextDirection)
        {
            nextPathIndex = -1;
            nextPointIndex = 0;
            nextDirection = 1;

            const float maxConnectSq = 18f * 18f;
            float bestScore = float.MinValue;

            GetNearbyPathIndices(endPos, 1, _queryBuffer);

            for (int q = 0; q < _queryBuffer.Count; q++)
            {
                int i = _queryBuffer[q];
                if (i == excludePathIndex) continue;
                WalkPath p = paths[i];
                if (p.points == null || p.points.Count < 2) continue;

                float startDistSq = (p.points[0] - endPos).sqrMagnitude;
                if (startDistSq < maxConnectSq)
                {
                    Vector3 dir = (p.points[1] - p.points[0]);
                    dir.y = 0f;
                    dir.Normalize();
                    float dot = Vector3.Dot(currentDir, dir);
                    if (dot > -0.35f)
                    {
                        float score = dot * 8f - Mathf.Sqrt(startDistSq);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            nextPathIndex = i;
                            nextPointIndex = 1;
                            nextDirection = 1;
                        }
                    }
                }

                int last = p.points.Count - 1;
                float endDistSq = (p.points[last] - endPos).sqrMagnitude;
                if (endDistSq < maxConnectSq)
                {
                    Vector3 dir = (p.points[last - 1] - p.points[last]);
                    dir.y = 0f;
                    dir.Normalize();
                    float dot = Vector3.Dot(currentDir, dir);
                    if (dot > -0.35f)
                    {
                        float score = dot * 8f - Mathf.Sqrt(endDistSq);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            nextPathIndex = i;
                            nextPointIndex = last - 1;
                            nextDirection = -1;
                        }
                    }
                }
            }

            return nextPathIndex != -1;
        }

        private void OnDrawGizmosSelected()
        {
            if (paths == null) return;
            Gizmos.color = new Color(0.25f, 0.95f, 0.45f, 0.65f);
            foreach (WalkPath p in paths)
            {
                if (p.points == null || p.points.Count < 2) continue;
                for (int i = 0; i < p.points.Count - 1; i++)
                {
                    Gizmos.DrawLine(p.points[i] + Vector3.up * 0.25f, p.points[i + 1] + Vector3.up * 0.25f);
                }
            }
        }
    }
}
