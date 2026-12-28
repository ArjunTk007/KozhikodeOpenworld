using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 5 Geography Upgrade: carves terrain chunks using real OpenStreetMap coastline
    /// (coastline.geojson) and rivers/ponds (water.geojson) exported from QGIS, and builds
    /// exact polygon-shaped water meshes (Mananchira Pond, Kallai River, Conolly Canal).
    /// </summary>
    public static class Stage5CoastAndWaterEditor
    {
        private const string ProcessedDataFolder = "Assets/Maps/ProcessedData";
        private const string WaterFolder = "Assets/Environment/Water";
        private const float SeaFloorOffset = 6f;
        private const float MaxTerrainHeight = 120f;

        private struct Segment2D
        {
            public Vector2 A;
            public Vector2 B;
        }

        private class WaterPolyInfo
        {
            public string Name;
            public bool IsInlandPond;
            public List<Vector2> Points;
            public Vector2 Min;
            public Vector2 Max;
        }

        [MenuItem("Kozhikode/Stage 5/3. Carve Real Coastline & Rivers (from GeoJSON)", false, 53)]
        public static void CarveRealCoastlineAndRivers()
        {
            string coastPath = FindExistingGeoJson("coastline");
            string waterPath = FindExistingGeoJson("water");

            if (string.IsNullOrEmpty(coastPath) && string.IsNullOrEmpty(waterPath))
            {
                EditorUtility.DisplayDialog(
                    "Coastline / Water GeoJSON Not Found",
                    $"Export 'coastline.geojson' (natural=coastline) and/or 'water.geojson' (natural=water) from QGIS into:\n\n{ProcessedDataFolder}",
                    "OK");
                return;
            }

            List<Segment2D> coastSegments = new List<Segment2D>();
            if (!string.IsNullOrEmpty(coastPath))
            {
                ParseLineSegments(coastPath, coastSegments);
            }

            List<WaterPolyInfo> waterPolygons = new List<WaterPolyInfo>();
            List<Segment2D> waterLines = new List<Segment2D>();
            if (!string.IsNullOrEmpty(waterPath))
            {
                ParseWaterFeatures(waterPath, waterPolygons, waterLines);
            }

            float[] coastXByZ = BuildCoastLookupTable(coastSegments);

            Terrain[] terrains = Terrain.activeTerrains;
            if (terrains == null || terrains.Length == 0)
            {
                Debug.LogWarning("[KozhikodeCoast] No active terrains found. Run Stage 5 terrain generation first.");
                return;
            }

            foreach (Terrain terrain in terrains)
            {
                CarveTerrain(terrain, coastXByZ, coastSegments.Count > 0, waterPolygons, waterLines);
            }

            SpawnExactWaterMeshes(waterPolygons, terrains);
            ExtendArabianSeaForDiagonalCoast();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[KozhikodeCoast] Carved real geography into {terrains.Length} terrain chunk(s): " +
                      $"{coastSegments.Count} coastline segments, {waterPolygons.Count} water polygons, {waterLines.Count} river lines.");
        }

        private static string FindExistingGeoJson(string baseName)
        {
            string[] candidates =
            {
                Path.Combine(ProcessedDataFolder, $"{baseName}.geojson"),
                Path.Combine(ProcessedDataFolder, $"{baseName}.json")
            };

            foreach (string path in candidates)
            {
                if (File.Exists(path)) return path;
            }

            return null;
        }

        private static float[] BuildCoastLookupTable(List<Segment2D> segments)
        {
            const int steps = 801; // 10m step across Z = 0..8000m.
            float[] table = new float[steps];
            for (int i = 0; i < steps; i++) table[i] = float.NaN;

            if (segments.Count == 0) return table;

            for (int i = 0; i < steps; i++)
            {
                float z = i * 10f;
                float bestX = float.MaxValue;
                bool hit = false;

                foreach (Segment2D seg in segments)
                {
                    float minZ = Mathf.Min(seg.A.y, seg.B.y);
                    float maxZ = Mathf.Max(seg.A.y, seg.B.y);
                    if (z < minZ || z > maxZ || Mathf.Abs(seg.B.y - seg.A.y) < 0.001f)
                    {
                        continue;
                    }

                    float t = (z - seg.A.y) / (seg.B.y - seg.A.y);
                    float x = Mathf.Lerp(seg.A.x, seg.B.x, t);
                    if (x < bestX)
                    {
                        bestX = x;
                        hit = true;
                    }
                }

                if (hit) table[i] = bestX;
            }

            int firstValid = -1;
            for (int i = 0; i < steps; i++)
            {
                if (!float.IsNaN(table[i]))
                {
                    firstValid = i;
                    break;
                }
            }

            if (firstValid == -1) return table;

            for (int i = 0; i < firstValid; i++) table[i] = table[firstValid];

            int lastValid = firstValid;
            for (int i = firstValid + 1; i < steps; i++)
            {
                if (!float.IsNaN(table[i]))
                {
                    if (i - lastValid > 1)
                    {
                        for (int k = lastValid + 1; k < i; k++)
                        {
                            float t = (k - lastValid) / (float)(i - lastValid);
                            table[k] = Mathf.Lerp(table[lastValid], table[i], t);
                        }
                    }
                    lastValid = i;
                }
            }

            for (int i = lastValid + 1; i < steps; i++) table[i] = table[lastValid];
            return table;
        }

        private static void CarveTerrain(
            Terrain terrain,
            float[] coastXByZ,
            bool hasCoastline,
            List<WaterPolyInfo> waterPolys,
            List<Segment2D> waterLines)
        {
            TerrainData data = terrain.terrainData;
            int hRes = data.heightmapResolution;
            int aRes = data.alphamapResolution;
            Vector3 origin = terrain.transform.position;
            Vector3 size = data.size;

            float[,] heights = new float[hRes, hRes];
            for (int z = 0; z < hRes; z++)
            {
                float worldZ = origin.z + (z / (float)(hRes - 1)) * size.z;
                float coastX = hasCoastline ? SampleCoastX(coastXByZ, worldZ) : 500f;

                for (int x = 0; x < hRes; x++)
                {
                    float worldX = origin.x + (x / (float)(hRes - 1)) * size.x;
                    float worldY = EvaluateBaseLandElevation(worldX, worldZ, coastX, hasCoastline);

                    worldY = ApplyWaterCarve(worldX, worldZ, worldY, waterPolys, waterLines);
                    heights[z, x] = Mathf.Clamp01((worldY + SeaFloorOffset) / MaxTerrainHeight);
                }
            }

            data.SetHeights(0, 0, heights);

            if (data.terrainLayers != null && data.terrainLayers.Length >= 2)
            {
                float[,,] splat = new float[aRes, aRes, data.terrainLayers.Length];
                for (int z = 0; z < aRes; z++)
                {
                    float zNorm = z / (float)(aRes - 1);
                    for (int x = 0; x < aRes; x++)
                    {
                        float xNorm = x / (float)(aRes - 1);
                        float worldY = data.GetInterpolatedHeight(xNorm, zNorm) - SeaFloorOffset;
                        float grassWeight = Mathf.InverseLerp(2.1f, 3.5f, worldY);
                        splat[z, x, 0] = 1f - grassWeight;
                        splat[z, x, 1] = grassWeight;
                    }
                }
                data.SetAlphamaps(0, 0, splat);
            }

            EditorUtility.SetDirty(data);
        }

        private static float SampleCoastX(float[] coastXByZ, float worldZ)
        {
            float idxF = Mathf.Clamp(worldZ / 10f, 0f, coastXByZ.Length - 1.001f);
            int i0 = Mathf.FloorToInt(idxF);
            int i1 = Mathf.Min(i0 + 1, coastXByZ.Length - 1);
            float t = idxF - i0;
            float v = Mathf.Lerp(coastXByZ[i0], coastXByZ[i1], t);
            return float.IsNaN(v) ? 500f : v;
        }

        private static float EvaluateBaseLandElevation(float worldX, float worldZ, float coastX, bool hasCoastline)
        {
            if (!hasCoastline)
            {
                float southFactor = Mathf.InverseLerp(5000f, 1000f, worldZ);
                coastX = Mathf.Lerp(140f, 1280f, southFactor);
            }

            float distFromCoast = worldX - coastX;

            if (distFromCoast < 0f)
            {
                float t = Mathf.Clamp01(-distFromCoast / 140f);
                return Mathf.Lerp(0f, -5.5f, t);
            }

            if (distFromCoast < 80f)
            {
                float t = distFromCoast / 80f;
                return Mathf.Lerp(0f, 3.2f, Mathf.SmoothStep(0f, 1f, t));
            }

            float urbanNoise = (Mathf.PerlinNoise(worldX * 0.0018f, worldZ * 0.0018f) - 0.5f) * 1.6f;
            if (distFromCoast < 2200f)
            {
                return 3.8f + urbanNoise;
            }

            float hillMask = Mathf.Clamp01((distFromCoast - 2200f) / 1200f);
            float hills = Mathf.PerlinNoise(worldX * 0.0022f + 12f, worldZ * 0.0022f + 12f) * 16f;
            return 3.8f + urbanNoise + hills * Mathf.SmoothStep(0f, 1f, hillMask);
        }

        private static float ApplyWaterCarve(
            float x,
            float z,
            float currentY,
            List<WaterPolyInfo> waterPolys,
            List<Segment2D> waterLines)
        {
            Vector2 p = new Vector2(x, z);
            const float bankMargin = 4.5f;

            foreach (WaterPolyInfo poly in waterPolys)
            {
                if (p.x < poly.Min.x - bankMargin || p.x > poly.Max.x + bankMargin ||
                    p.y < poly.Min.y - bankMargin || p.y > poly.Max.y + bankMargin)
                {
                    continue;
                }

                float bedY = poly.IsInlandPond ? 0.1f : -2.6f;
                if (IsPointInPolygon(p, poly.Points))
                {
                    return Mathf.Min(currentY, bedY);
                }

                float edgeDist = DistanceToPolygonEdges(p, poly.Points);
                if (edgeDist < bankMargin)
                {
                    float t = edgeDist / bankMargin;
                    float bankY = Mathf.Lerp(bedY, currentY, Mathf.SmoothStep(0f, 1f, t));
                    return Mathf.Min(currentY, bankY);
                }
            }

            float minLineDist = float.MaxValue;
            foreach (Segment2D seg in waterLines)
            {
                float d = DistancePointToSegment(p, seg.A, seg.B);
                if (d < minLineDist) minLineDist = d;
            }

            if (minLineDist < 12f)
            {
                float t = Mathf.InverseLerp(5f, 12f, minLineDist);
                return Mathf.Min(currentY, Mathf.Lerp(-2.5f, currentY, t));
            }

            return currentY;
        }

        private static void SpawnExactWaterMeshes(List<WaterPolyInfo> waterPolys, Terrain[] terrains)
        {
            if (waterPolys.Count == 0) return;

            GameObject envRoot = GameObject.Find("--- ENVIRONMENT ---") ?? new GameObject("--- ENVIRONMENT ---");
            Transform old = envRoot.transform.Find("Kozhikode_WaterBodies");
            if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

            GameObject waterRoot = new GameObject("Kozhikode_WaterBodies");
            waterRoot.transform.SetParent(envRoot.transform, false);

            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>($"{WaterFolder}/Mat_ArabianSea_Starter.mat");
            if (waterMat == null)
            {
                waterMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                waterMat.SetColor("_BaseColor", new Color(0.06f, 0.34f, 0.42f, 0.85f));
                waterMat.SetFloat("_Smoothness", 0.88f);
            }

            int idx = 0;
            foreach (WaterPolyInfo poly in waterPolys)
            {
                if (poly.Points.Count < 3 || !OverlapsAnyTerrain(poly, terrains))
                {
                    continue;
                }

                List<Vector2> pts = new List<Vector2>(poly.Points);
                if (ComputeSignedArea(pts) < 0f)
                {
                    pts.Reverse();
                }

                List<int> tris = TriangulatePolygon(pts);
                if (tris.Count < 3)
                {
                    continue;
                }

                Vector2 center = (poly.Min + poly.Max) * 0.5f;
                float waterY = poly.IsInlandPond ? 2.25f : 0.0f;

                Vector3[] verts = new Vector3[pts.Count];
                Vector2[] uvs = new Vector2[pts.Count];
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector2 local = pts[i] - center;
                    verts[i] = new Vector3(local.x, 0f, local.y);
                    uvs[i] = local * 0.05f;
                }

                // Flip winding from CCW 2D to CW Unity XZ (+Y normal).
                int[] cwTris = new int[tris.Count];
                for (int i = 0; i < tris.Count; i += 3)
                {
                    cwTris[i] = tris[i];
                    cwTris[i + 1] = tris[i + 2];
                    cwTris[i + 2] = tris[i + 1];
                }

                idx++;
                string label = string.IsNullOrEmpty(poly.Name) ? $"WaterBody_{idx:00}" : $"Water_{idx:00}_{poly.Name}";
                Mesh mesh = new Mesh { name = label };
                mesh.vertices = verts;
                mesh.uv = uvs;
                mesh.triangles = cwTris;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                GameObject go = new GameObject(label);
                go.transform.SetParent(waterRoot.transform, false);
                go.transform.position = new Vector3(center.x, waterY, center.y);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;

                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = waterMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static bool OverlapsAnyTerrain(WaterPolyInfo poly, Terrain[] terrains)
        {
            foreach (Terrain t in terrains)
            {
                Vector3 tPos = t.transform.position;
                Vector3 tSize = t.terrainData.size;
                if (poly.Max.x >= tPos.x && poly.Min.x <= tPos.x + tSize.x &&
                    poly.Max.y >= tPos.z && poly.Min.y <= tPos.z + tSize.z)
                {
                    return true;
                }
            }
            return false;
        }

        private static void ExtendArabianSeaForDiagonalCoast()
        {
            GameObject sea = GameObject.Find("ArabianSea_Starter");
            if (sea != null)
            {
                // Cover X = -1500..2600m, Z = 0..8000m at Y = 0 so diagonal coast & Kallai mouth fill cleanly.
                sea.transform.position = new Vector3(550f, 0f, 4000f);
                sea.transform.localScale = new Vector3(410f, 1f, 800f);
            }
        }

        private static bool IsPointInPolygon(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[j];
                if (((a.y > p.y) != (b.y > p.y)) &&
                    (p.x < (b.x - a.x) * (p.y - a.y) / ((b.y - a.y) + 1e-6f) + a.x))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static float DistanceToPolygonEdges(Vector2 p, List<Vector2> poly)
        {
            float minDist = float.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                float d = DistancePointToSegment(p, poly[j], poly[i]);
                if (d < minDist) minDist = d;
            }
            return minDist;
        }

        private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-5f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + ab * t);
        }

        private static float ComputeSignedArea(List<Vector2> pts)
        {
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Count];
                area += (a.x * b.y) - (b.x * a.y);
            }
            return area * 0.5f;
        }

        private static List<int> TriangulatePolygon(List<Vector2> pts)
        {
            List<int> result = new List<int>();
            int n = pts.Count;
            if (n < 3) return result;

            List<int> indices = new List<int>(n);
            for (int i = 0; i < n; i++) indices.Add(i);

            int guard = 0;
            while (indices.Count > 3 && guard < n * n)
            {
                guard++;
                bool clipped = false;
                for (int i = 0; i < indices.Count; i++)
                {
                    int prev = indices[(i - 1 + indices.Count) % indices.Count];
                    int curr = indices[i];
                    int next = indices[(i + 1) % indices.Count];

                    Vector2 a = pts[prev];
                    Vector2 b = pts[curr];
                    Vector2 c = pts[next];

                    if (Cross(b - a, c - a) <= 0f) continue;

                    bool containsAny = false;
                    for (int j = 0; j < indices.Count; j++)
                    {
                        int testIdx = indices[j];
                        if (testIdx == prev || testIdx == curr || testIdx == next) continue;
                        if (PointInTriangle(pts[testIdx], a, b, c))
                        {
                            containsAny = true;
                            break;
                        }
                    }

                    if (!containsAny)
                    {
                        result.Add(prev);
                        result.Add(curr);
                        result.Add(next);
                        indices.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                }
                if (!clipped) break;
            }

            if (indices.Count == 3)
            {
                result.Add(indices[0]);
                result.Add(indices[1]);
                result.Add(indices[2]);
            }

            return result;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            return Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;
        }

        private static void ParseLineSegments(string path, List<Segment2D> outSegments)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;

            foreach (object fObj in features)
            {
                if (!(fObj is Dictionary<string, object> feature) ||
                    !feature.TryGetValue("geometry", out object gObj) ||
                    !(gObj is Dictionary<string, object> geom) ||
                    !geom.TryGetValue("coordinates", out object coordsObj))
                {
                    continue;
                }

                string type = GetStr(geom, "type");
                if (type == "LineString")
                {
                    AddPolylineSegments(coordsObj as List<object>, outSegments);
                }
                else if (type == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines) AddPolylineSegments(line as List<object>, outSegments);
                }
            }
        }

        private static void ParseWaterFeatures(string path, List<WaterPolyInfo> outPolys, List<Segment2D> outLines)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;

            foreach (object fObj in features)
            {
                if (!(fObj is Dictionary<string, object> feature) ||
                    !feature.TryGetValue("geometry", out object gObj) ||
                    !(gObj is Dictionary<string, object> geom) ||
                    !geom.TryGetValue("coordinates", out object coordsObj))
                {
                    continue;
                }

                Dictionary<string, object> props = feature.TryGetValue("properties", out object pObj)
                    ? pObj as Dictionary<string, object>
                    : null;

                string name = GetStr(props, "name");
                string waterKind = GetStr(props, "water");
                bool isInlandPond = waterKind != "river" && waterKind != "canal";

                string type = GetStr(geom, "type");
                if (type == "LineString")
                {
                    AddPolylineSegments(coordsObj as List<object>, outLines);
                }
                else if (type == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines) AddPolylineSegments(line as List<object>, outLines);
                }
                else if (type == "Polygon" && coordsObj is List<object> rings && rings.Count > 0)
                {
                    AddWaterPolygon(rings[0] as List<object>, name, isInlandPond, outPolys);
                }
                else if (type == "MultiPolygon" && coordsObj is List<object> polys)
                {
                    foreach (object poly in polys)
                    {
                        if (poly is List<object> polyRings && polyRings.Count > 0)
                        {
                            AddWaterPolygon(polyRings[0] as List<object>, name, isInlandPond, outPolys);
                        }
                    }
                }
            }
        }

        private static void AddPolylineSegments(List<object> coordList, List<Segment2D> outSegments)
        {
            if (coordList == null || coordList.Count < 2) return;
            Vector2? prev = null;

            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 cur = new Vector2(p.x, p.z);
                if (prev.HasValue)
                {
                    outSegments.Add(new Segment2D { A = prev.Value, B = cur });
                }
                prev = cur;
            }
        }

        private static void AddWaterPolygon(List<object> ring, string name, bool isInlandPond, List<WaterPolyInfo> outPolys)
        {
            if (ring == null || ring.Count < 3) return;
            List<Vector2> pts = new List<Vector2>();
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            foreach (object cObj in ring)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 v = new Vector2(p.x, p.z);

                if (pts.Count == 0 || Vector2.Distance(pts[pts.Count - 1], v) > 0.5f)
                {
                    pts.Add(v);
                    min = Vector2.Min(min, v);
                    max = Vector2.Max(max, v);
                }
            }

            if (pts.Count > 2 && Vector2.Distance(pts[0], pts[pts.Count - 1]) < 0.5f)
            {
                pts.RemoveAt(pts.Count - 1);
            }

            if (pts.Count >= 3)
            {
                outPolys.Add(new WaterPolyInfo
                {
                    Name = name,
                    IsInlandPond = isInlandPond,
                    Points = pts,
                    Min = min,
                    Max = max
                });
            }
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object v) && v is string s) return s;
            return string.Empty;
        }

        private static bool TryReadFeatures(string path, out List<object> features)
        {
            features = null;
            if (!File.Exists(path)) return false;

            string json;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(fs))
            {
                json = reader.ReadToEnd();
            }

            if (!(MiniJson.Parse(json) is Dictionary<string, object> root) ||
                !root.TryGetValue("features", out object fObj) ||
                !(fObj is List<object> list))
            {
                return false;
            }

            features = list;
            return true;
        }

        private static class MiniJson
        {
            public static object Parse(string json)
            {
                int i = 0;
                return ParseValue(json, ref i);
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length) return null;
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>();
                i++;
                while (i < s.Length)
                {
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return dict; }
                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    object val = ParseValue(s, ref i);
                    if (key != null) dict[key] = val;
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }
                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++;
                while (i < s.Length)
                {
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    list.Add(ParseValue(s, ref i));
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }
                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                if (i >= s.Length || s[i] != '"') return null;
                i++;
                int start = i;
                while (i < s.Length)
                {
                    if (s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '"') { string res = s.Substring(start, i - start); i++; return res; }
                    i++;
                }
                return s.Substring(start);
            }

            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                string token = s.Substring(start, i - start);
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }
        }
    }
}
