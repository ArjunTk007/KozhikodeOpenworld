using System;
using System.Collections.Generic;
using UnityEngine;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// Stores drivable Kozhikode road polylines imported from OSM/GeoJSON and provides
    /// Indian left-hand lane waypoints and junction transitions for AI traffic.
    /// </summary>
    public class TrafficRoadNetwork : MonoBehaviour
    {
        [Serializable]
        public class RoadPath
        {
            public string roadName;
            public bool oneWay;
            public float laneOffset = 1.85f;
            public List<Vector3> points = new List<Vector3>();
        }

        [SerializeField] private List<RoadPath> roads = new List<RoadPath>();

        private Dictionary<long, List<int>> _spatialCells;
        private readonly List<int> _queryBuffer = new List<int>(128);
        private const float CellSize = 250f;

        public int RoadCount => roads.Count;

        private void Awake()
        {
            RebuildSpatialIndex();
        }

        public void SetRoads(List<RoadPath> newRoads)
        {
            roads = newRoads ?? new List<RoadPath>();
            _spatialCells = null;
        }

        public void GetNearbyRoadIndices(Vector3 worldPos, int cellRadius, List<int> results)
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
                            int rIdx = list[i];
                            if (seen.Add(rIdx)) results.Add(rIdx);
                        }
                    }
                }
            }
        }

        private void RebuildSpatialIndex()
        {
            _spatialCells = new Dictionary<long, List<int>>();
            HashSet<long> addedForRoad = new HashSet<long>();

            for (int r = 0; r < roads.Count; r++)
            {
                RoadPath road = roads[r];
                if (road == null || road.points == null || road.points.Count < 2) continue;

                addedForRoad.Clear();
                for (int p = 0; p < road.points.Count; p++)
                {
                    Vector3 pt = road.points[p];
                    long key = PackCell(Mathf.FloorToInt(pt.x / CellSize), Mathf.FloorToInt(pt.z / CellSize));
                    if (!addedForRoad.Add(key)) continue;

                    if (!_spatialCells.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>();
                        _spatialCells[key] = list;
                    }
                    list.Add(r);
                }
            }
        }

        private static long PackCell(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        public RoadPath GetRoad(int index)
        {
            if (index < 0 || index >= roads.Count) return null;
            return roads[index];
        }

        /// <summary>
        /// Computes a left-hand Indian lane position along the road segment.
        /// </summary>
        public Vector3 GetLanePosition(int roadIndex, int pointIndex, int direction)
        {
            RoadPath road = GetRoad(roadIndex);
            if (road == null || road.points.Count < 2)
            {
                return Vector3.zero;
            }

            int idx = Mathf.Clamp(pointIndex, 0, road.points.Count - 1);
            Vector3 p = road.points[idx];

            Vector3 forward;
            if (idx < road.points.Count - 1)
            {
                forward = road.points[idx + 1] - road.points[idx];
            }
            else
            {
                forward = road.points[idx] - road.points[idx - 1];
            }

            if (direction < 0)
            {
                forward = -forward;
            }

            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                return p;
            }
            forward.Normalize();

            // In Unity's left-handed space, forward x up points LEFT (Indian driving lane).
            float offset = road.oneWay ? 0f : road.laneOffset;
            Vector3 left = Vector3.Cross(forward, Vector3.up);
            return p + left * offset;
        }

        public Vector3 GetDirectionAt(int roadIndex, int pointIndex, int direction)
        {
            RoadPath road = GetRoad(roadIndex);
            if (road == null || road.points.Count < 2) return Vector3.forward;

            int idx = Mathf.Clamp(pointIndex, 0, road.points.Count - 1);
            Vector3 dir;
            if (direction >= 0)
            {
                dir = idx < road.points.Count - 1
                    ? road.points[idx + 1] - road.points[idx]
                    : road.points[idx] - road.points[idx - 1];
            }
            else
            {
                dir = idx > 0
                    ? road.points[idx - 1] - road.points[idx]
                    : road.points[idx] - road.points[idx + 1];
            }

            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;
        }

        /// <summary>
        /// Attempts to find a connecting road near the given end position heading in a compatible direction.
        /// </summary>
        public bool TryFindNextRoad(
            Vector3 endPos,
            Vector3 currentDir,
            int excludeRoadIndex,
            out int nextRoadIndex,
            out int nextPointIndex,
            out int nextDirection)
        {
            nextRoadIndex = -1;
            nextPointIndex = 0;
            nextDirection = 1;

            const float maxConnectDistSq = 22f * 22f;
            float bestScore = float.MinValue;

            GetNearbyRoadIndices(endPos, 1, _queryBuffer);

            for (int q = 0; q < _queryBuffer.Count; q++)
            {
                int r = _queryBuffer[q];
                if (r == excludeRoadIndex) continue;
                RoadPath road = roads[r];
                if (road.points.Count < 2) continue;

                // Check start of road heading forward (+1).
                float startDistSq = (road.points[0] - endPos).sqrMagnitude;
                if (startDistSq < maxConnectDistSq)
                {
                    Vector3 dir = GetDirectionAt(r, 0, 1);
                    float dot = Vector3.Dot(currentDir, dir);
                    if (dot > -0.2f)
                    {
                        float score = dot * 10f - Mathf.Sqrt(startDistSq);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            nextRoadIndex = r;
                            nextPointIndex = 1;
                            nextDirection = 1;
                        }
                    }
                }

                // Check end of two-way road heading backward (-1).
                if (!road.oneWay)
                {
                    int last = road.points.Count - 1;
                    float endDistSq = (road.points[last] - endPos).sqrMagnitude;
                    if (endDistSq < maxConnectDistSq)
                    {
                        Vector3 dir = GetDirectionAt(r, last, -1);
                        float dot = Vector3.Dot(currentDir, dir);
                        if (dot > -0.2f)
                        {
                            float score = dot * 10f - Mathf.Sqrt(endDistSq);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                nextRoadIndex = r;
                                nextPointIndex = last - 1;
                                nextDirection = -1;
                            }
                        }
                    }
                }
            }

            return nextRoadIndex != -1;
        }

        private void OnDrawGizmosSelected()
        {
            if (roads == null) return;
            Gizmos.color = new Color(0.15f, 0.85f, 1f, 0.7f);
            foreach (RoadPath road in roads)
            {
                if (road.points == null || road.points.Count < 2) continue;
                for (int i = 0; i < road.points.Count - 1; i++)
                {
                    Gizmos.DrawLine(road.points[i] + Vector3.up * 0.4f, road.points[i + 1] + Vector3.up * 0.4f);
                }
            }
        }
    }
}
