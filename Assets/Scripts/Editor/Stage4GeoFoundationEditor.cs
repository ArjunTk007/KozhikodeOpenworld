using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 4 tools: places real Kozhikode geographic landmark pins and imports
    /// QGIS-exported GeoJSON (EPSG:4326) road/building overlays into Assets/Maps/ProcessedData.
    /// </summary>
    public static class Stage4GeoFoundationEditor
    {
        private const string ProcessedDataFolder = "Assets/Maps/ProcessedData";

        private readonly struct LandmarkPin
        {
            public readonly string Name;
            public readonly double Lat;
            public readonly double Lon;
            public readonly Color Color;

            public LandmarkPin(string name, double lat, double lon, Color color)
            {
                Name = name;
                Lat = lat;
                Lon = lon;
                Color = color;
            }
        }

        private static readonly LandmarkPin[] KozhikodeLandmarks =
        {
            new LandmarkPin("Kozhikode Beach", 11.2620, 75.7640, new Color(0.2f, 0.85f, 1f)),
            new LandmarkPin("Vellayil Harbour", 11.2665, 75.7625, new Color(0.2f, 0.7f, 1f)),
            new LandmarkPin("Mananchira Square", 11.2537, 75.7769, new Color(0.25f, 0.95f, 0.35f)),
            new LandmarkPin("SM Street (Mittayi Theruvu)", 11.2517, 75.7798, new Color(1f, 0.8f, 0.2f)),
            new LandmarkPin("Kozhikode Railway Station", 11.2468, 75.7805, new Color(1f, 0.55f, 0.2f)),
            new LandmarkPin("KSRTC Bus Stand (Mavoor Rd)", 11.2578, 75.7850, new Color(0.95f, 0.25f, 0.25f)),
            new LandmarkPin("Kallai Bridge", 11.2356, 75.7834, new Color(0.75f, 0.45f, 1f)),
            new LandmarkPin("Kozhikode Medical College", 11.2720, 75.8373, new Color(1f, 1f, 1f))
        };

        [MenuItem("Kozhikode/Stage 4/1. Place Real Kozhikode Landmark Pins", false, 40)]
        public static void PlaceLandmarkPins()
        {
            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform pinsRoot = worldRoot.transform.Find("Geo_Landmark_Pins");
            if (pinsRoot != null)
            {
                UnityEngine.Object.DestroyImmediate(pinsRoot.gameObject);
            }

            GameObject rootGo = new GameObject("Geo_Landmark_Pins");
            rootGo.transform.SetParent(worldRoot.transform, false);

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

            foreach (LandmarkPin pin in KozhikodeLandmarks)
            {
                Vector3 pos = KozhikodeGeoReference.LatLonToUnity(pin.Lat, pin.Lon);
                float groundY = SampleGroundHeight(pos);
                pos.y = groundY;

                int chunkId = WorldGridConfig.WorldToChunkId(pos);
                string chunkLabel = chunkId > 0 ? $"Chunk {chunkId:00}" : "Outside 8x8 km Grid";

                GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beacon.name = $"{pin.Name} [{chunkLabel}]";
                beacon.transform.SetParent(rootGo.transform, false);
                beacon.transform.position = new Vector3(pos.x, pos.y + 18f, pos.z);
                beacon.transform.localScale = new Vector3(6f, 18f, 6f);

                Collider col = beacon.GetComponent<Collider>();
                if (col != null)
                {
                    UnityEngine.Object.DestroyImmediate(col);
                }

                if (litShader != null)
                {
                    Material mat = new Material(litShader);
                    mat.SetColor("_BaseColor", pin.Color);
                    beacon.GetComponent<MeshRenderer>().sharedMaterial = mat;
                }

                Debug.Log($"[KozhikodeGeo] {pin.Name} -> Unity ({pos.x:F0}m, {pos.z:F0}m) -> {chunkLabel}");
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = rootGo;
            Debug.Log("[KozhikodeOpenWorld] Landmark pins placed! Use Scene View to inspect how real Kozhikode aligns with your 64-chunk grid.");
        }

        [MenuItem("Kozhikode/Stage 4/2. Import GeoJSON from Maps/ProcessedData", false, 41)]
        public static void ImportGeoJsonFromProcessedData()
        {
            List<string> found = new List<string>();
            if (Directory.Exists(ProcessedDataFolder))
            {
                found.AddRange(Directory.GetFiles(ProcessedDataFolder, "*.geojson", SearchOption.AllDirectories));
                found.AddRange(Directory.GetFiles(ProcessedDataFolder, "*.json", SearchOption.AllDirectories));
            }

            if (found.Count == 0 && Directory.Exists("Assets/Maps/RawData"))
            {
                found.AddRange(Directory.GetFiles("Assets/Maps/RawData", "*.geojson", SearchOption.AllDirectories));
                found.AddRange(Directory.GetFiles("Assets/Maps/RawData", "*.json", SearchOption.AllDirectories));
            }

            if (found.Count == 0)
            {
                bool browse = EditorUtility.DisplayDialog(
                    "No GeoJSON Files Found",
                    $"No .geojson or .json files were found in:\n{ProcessedDataFolder}\n\nWould you like to browse your PC to pick a QGIS GeoJSON file?",
                    "Browse File",
                    "Cancel");
                if (browse)
                {
                    PickGeoJsonFileManually();
                }
                return;
            }

            ImportGeoJsonFiles(found.ToArray(), replaceExisting: true);
        }

        [MenuItem("Kozhikode/Stage 4/3. Pick GeoJSON File Manually...", false, 42)]
        public static void PickGeoJsonFileManually()
        {
            string picked = EditorUtility.OpenFilePanel("Select QGIS GeoJSON File", "", "geojson");
            if (string.IsNullOrEmpty(picked))
            {
                return;
            }

            ImportGeoJsonFiles(new[] { picked }, replaceExisting: false);
        }

        private static void ImportGeoJsonFiles(string[] files, bool replaceExisting)
        {
            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform existingOverlay = worldRoot.transform.Find("GeoJSON_Overlay");
            if (replaceExisting && existingOverlay != null)
            {
                UnityEngine.Object.DestroyImmediate(existingOverlay.gameObject);
                existingOverlay = null;
            }

            GameObject overlayGo = existingOverlay != null ? existingOverlay.gameObject : new GameObject("GeoJSON_Overlay");
            if (existingOverlay == null)
            {
                overlayGo.transform.SetParent(worldRoot.transform, false);
            }

            Material roadMat = CreateOverlayMaterial("RoadOverlayMat", new Color(0.18f, 0.18f, 0.20f, 1f));
            Material buildingMat = CreateOverlayMaterial("BuildingOverlayMat", new Color(0.75f, 0.72f, 0.68f, 1f));

            int roadCount = 0;
            int buildingCount = 0;

            foreach (string file in files)
            {
                if (!TryReadAllTextShared(file, out string json))
                {
                    continue;
                }

                object parsed = MiniGeoJson.Parse(json);
                if (!(parsed is Dictionary<string, object> root))
                {
                    continue;
                }

                if (!root.TryGetValue("features", out object featuresObj) || !(featuresObj is List<object> features))
                {
                    continue;
                }

                string fileName = Path.GetFileNameWithoutExtension(file);
                Transform oldGroup = overlayGo.transform.Find(fileName);
                if (oldGroup != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldGroup.gameObject);
                }

                GameObject fileGroup = new GameObject(fileName);
                fileGroup.transform.SetParent(overlayGo.transform, false);

                foreach (object fObj in features)
                {
                    if (!(fObj is Dictionary<string, object> feature))
                    {
                        continue;
                    }

                    if (!feature.TryGetValue("geometry", out object geomObj) || !(geomObj is Dictionary<string, object> geom))
                    {
                        continue;
                    }

                    string featureName = ExtractFeatureName(feature);
                    string geomType = geom.TryGetValue("type", out object tObj) ? tObj as string : string.Empty;
                    if (!geom.TryGetValue("coordinates", out object coordsObj))
                    {
                        continue;
                    }

                    if (geomType == "LineString")
                    {
                        TryBuildLine(coordsObj as List<object>, fileGroup.transform, roadMat, featureName, ref roadCount);
                    }
                    else if (geomType == "MultiLineString" && coordsObj is List<object> lines)
                    {
                        foreach (object line in lines)
                        {
                            TryBuildLine(line as List<object>, fileGroup.transform, roadMat, featureName, ref roadCount);
                        }
                    }
                    else if (geomType == "Polygon" && coordsObj is List<object> rings && rings.Count > 0)
                    {
                        TryBuildBuildingBlock(rings[0] as List<object>, fileGroup.transform, buildingMat, featureName, ref buildingCount);
                    }
                    else if (geomType == "MultiPolygon" && coordsObj is List<object> polys)
                    {
                        foreach (object poly in polys)
                        {
                            if (poly is List<object> polyRings && polyRings.Count > 0)
                            {
                                TryBuildBuildingBlock(polyRings[0] as List<object>, fileGroup.transform, buildingMat, featureName, ref buildingCount);
                            }
                        }
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = overlayGo;
            Debug.Log($"[KozhikodeGeo] GeoJSON import complete: {roadCount} road segments, {buildingCount} building footprints.");
        }

        private static bool TryReadAllTextShared(string path, out string content)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(fs))
                {
                    content = reader.ReadToEnd();
                    return true;
                }
            }
            catch (IOException ex)
            {
                Debug.LogWarning($"[KozhikodeGeo] Could not read '{path}' because another program (like QGIS) still has it locked. Close or remove the layer from QGIS and try again.\n{ex.Message}");
                content = null;
                return false;
            }
        }

        private static string ExtractFeatureName(Dictionary<string, object> feature)
        {
            if (feature.TryGetValue("properties", out object propsObj) &&
                propsObj is Dictionary<string, object> props &&
                props.TryGetValue("name", out object nameObj) &&
                nameObj is string name &&
                !string.IsNullOrWhiteSpace(name))
            {
                return name;
            }

            return null;
        }

        private static bool TryBuildLine(List<object> coordList, Transform parent, Material mat, string featureName, ref int roadCount)
        {
            if (coordList == null || coordList.Count < 2)
            {
                return false;
            }

            List<Vector3> pts = new List<Vector3>(coordList.Count);
            bool anyInside = false;

            foreach (object cObj in coordList)
            {
                if (!TryReadLonLat(cObj, out double lon, out double lat))
                {
                    continue;
                }

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (WorldGridConfig.WorldToChunkId(p) != -1)
                {
                    anyInside = true;
                }

                p.y = SampleGroundHeight(p) + 0.35f;
                pts.Add(p);
            }

            if (!anyInside || pts.Count < 2)
            {
                return false;
            }

            roadCount++;
            string label = string.IsNullOrEmpty(featureName) ? $"Road_{roadCount:0000}" : $"Road_{roadCount:0000}_{featureName}";
            GameObject roadGo = new GameObject(label);
            roadGo.transform.SetParent(parent, false);
            LineRenderer lr = roadGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = pts.Count;
            lr.SetPositions(pts.ToArray());
            lr.startWidth = 5f;
            lr.endWidth = 5f;
            lr.sharedMaterial = mat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return true;
        }

        private static void TryBuildBuildingBlock(List<object> ring, Transform parent, Material mat, string featureName, ref int buildingCount)
        {
            if (ring == null || ring.Count < 3)
            {
                return;
            }

            Vector3 min = new Vector3(float.MaxValue, 0f, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, 0f, float.MinValue);
            int validCount = 0;

            foreach (object cObj in ring)
            {
                if (!TryReadLonLat(cObj, out double lon, out double lat))
                {
                    continue;
                }

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                validCount++;
            }

            if (validCount < 3)
            {
                return;
            }

            Vector3 center = (min + max) * 0.5f;
            if (WorldGridConfig.WorldToChunkId(center) == -1)
            {
                return;
            }

            float width = Mathf.Max(3f, max.x - min.x);
            float depth = Mathf.Max(3f, max.z - min.z);
            float height = 6f;
            float groundY = SampleGroundHeight(center);

            buildingCount++;
            string label = string.IsNullOrEmpty(featureName) ? $"Building_{buildingCount:0000}" : $"Building_{buildingCount:0000}_{featureName}";
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = label;
            box.transform.SetParent(parent, false);
            box.transform.position = new Vector3(center.x, groundY + height * 0.5f, center.z);
            box.transform.localScale = new Vector3(width, height, depth);
            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static bool TryReadLonLat(object coordObj, out double lon, out double lat)
        {
            lon = 0;
            lat = 0;
            if (!(coordObj is List<object> pair) || pair.Count < 2)
            {
                return false;
            }

            if (pair[0] is double dLon && pair[1] is double dLat)
            {
                lon = dLon;
                lat = dLat;
                return true;
            }

            return false;
        }

        private static float SampleGroundHeight(Vector3 worldPos)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (worldPos.x >= tPos.x && worldPos.x <= tPos.x + size.x &&
                    worldPos.z >= tPos.z && worldPos.z <= tPos.z + size.z)
                {
                    return terrain.SampleHeight(worldPos) + tPos.y;
                }
            }

            return 0f;
        }

        private static Material CreateOverlayMaterial(string name, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(shader) { name = name };
            mat.SetColor("_BaseColor", color);
            return mat;
        }

        /// <summary>
        /// Minimal dependency-free JSON parser for GeoJSON FeatureCollections.
        /// </summary>
        private static class MiniGeoJson
        {
            public static object Parse(string json)
            {
                int index = 0;
                return ParseValue(json, ref index);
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
                i++; // skip '{'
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
                i++; // skip '['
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
                    if (s[i] == '"')
                    {
                        string result = s.Substring(start, i - start);
                        i++;
                        return result;
                    }
                    i++;
                }
                return s.Substring(start);
            }

            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E'))
                {
                    i++;
                }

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
