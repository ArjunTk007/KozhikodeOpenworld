using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Builds Kerala Coconut Palm prefabs (with curved trunks & LODs) and Night Streetlight prefabs,
    /// scattering palms along the coast/Mananchira/roadsides and placing streetlights along main Kozhikode roads.
    /// </summary>
    public static class KeralaAtmosphereSetupEditor
    {
        private const string RoadsGeoJsonPath = "Assets/Maps/ProcessedData/roads.geojson";
        private const string EnvPrefabsFolder = "Assets/Prefabs/Environment";
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Atmosphere/Build Coconut Palms & Night Streetlights", false, 125)]
        public static void BuildKeralaAtmosphere()
        {
            EnsureFolders();

            GameObject palmPrefab = CreateOrLoadCoconutPalmPrefab();
            GameObject lampPrefab = CreateOrLoadStreetlightPrefab(out Material bulbMat);

            GameObject envRoot = GameObject.Find("--- ENVIRONMENT ---") ?? new GameObject("--- ENVIRONMENT ---");

            Transform oldPalms = envRoot.transform.Find("Kerala_Coconut_Palms");
            if (oldPalms != null) Object.DestroyImmediate(oldPalms.gameObject);
            Transform oldLamps = envRoot.transform.Find("Kozhikode_Streetlights");
            if (oldLamps != null) Object.DestroyImmediate(oldLamps.gameObject);

            GameObject palmsRoot = new GameObject("Kerala_Coconut_Palms");
            palmsRoot.transform.SetParent(envRoot.transform, false);

            GameObject lampsRoot = new GameObject("Kozhikode_Streetlights");
            lampsRoot.transform.SetParent(envRoot.transform, false);

            int palmCount = ScatterCoconutPalms(palmPrefab, palmsRoot.transform);
            List<Light> placedLights = PlaceRoadStreetlights(lampPrefab, lampsRoot.transform);

            WireStreetlightManager(bulbMat, placedLights);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = palmsRoot;
            Debug.Log($"[KozhikodeAtmosphere] Placed {palmCount} Kerala Coconut Palms (LOD + GPU instanced) and {placedLights.Count} Night Streetlights! Press Play (Ctrl+P) and press T for Night or R for Monsoon Rain.");
        }

        private static GameObject CreateOrLoadCoconutPalmPrefab()
        {
            string prefabPath = $"{EnvPrefabsFolder}/Kerala_Coconut_Palm.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null) return existing;

            GameObject root = new GameObject("Kerala_Coconut_Palm");

            Material trunkMat = GetOrCreateMat("Mat_Coconut_Trunk", new Color(0.42f, 0.32f, 0.23f, 1f), 0.08f, instanced: true);
            Material frondMat = GetOrCreateMat("Mat_Coconut_Frond", new Color(0.16f, 0.42f, 0.14f, 1f), 0.15f, instanced: true);
            Material nutMat = GetOrCreateMat("Mat_Coconut_Green", new Color(0.32f, 0.48f, 0.14f, 1f), 0.25f, instanced: true);

            // Thin trunk collider so cars/player bump trunk realistically, not fronds.
            CapsuleCollider trunkCol = root.AddComponent<CapsuleCollider>();
            trunkCol.center = new Vector3(0f, 4.2f, 0f);
            trunkCol.radius = 0.24f;
            trunkCol.height = 8.4f;

            // LOD 0: curved multi-segment trunk, 8 arching fronds, and coconut cluster.
            GameObject lod0 = new GameObject("LOD0");
            lod0.transform.SetParent(root.transform, false);

            List<Renderer> lod0Renderers = new List<Renderer>();
            Vector3 segPos = Vector3.zero;
            float[] tilts = { 4f, 9f, 13f, 10f };
            float[] segHeights = { 2.4f, 2.3f, 2.2f, 2.0f };
            float[] radii = { 0.24f, 0.20f, 0.16f, 0.13f };

            for (int i = 0; i < 4; i++)
            {
                Quaternion rot = Quaternion.Euler(tilts[i], 0f, tilts[i] * 0.35f);
                Vector3 up = rot * Vector3.up;
                Vector3 mid = segPos + up * (segHeights[i] * 0.5f);

                GameObject seg = CreateMeshPart($"Trunk_{i}", PrimitiveType.Cylinder, lod0.transform, mid,
                    new Vector3(radii[i] * 2f, segHeights[i] * 0.52f, radii[i] * 2f), trunkMat, rot);
                lod0Renderers.Add(seg.GetComponent<Renderer>());
                segPos += up * segHeights[i];
            }

            Vector3 crownPos = segPos;

            // Cluster of 4 green coconuts right under the crown.
            for (int c = 0; c < 4; c++)
            {
                float ang = c * 90f * Mathf.Deg2Rad;
                Vector3 nutPos = crownPos + new Vector3(Mathf.Cos(ang) * 0.22f, -0.18f, Mathf.Sin(ang) * 0.22f);
                GameObject nut = CreateMeshPart($"Coconut_{c}", PrimitiveType.Sphere, lod0.transform, nutPos,
                    new Vector3(0.24f, 0.28f, 0.24f), nutMat, Quaternion.identity);
                lod0Renderers.Add(nut.GetComponent<Renderer>());
            }

            // 8 arching tropical fronds.
            for (int f = 0; f < 8; f++)
            {
                float yaw = f * 45f;
                float pitch = (f % 2 == 0) ? 22f : 38f;
                Quaternion frondRot = Quaternion.Euler(pitch, yaw, 0f);
                Vector3 dir = frondRot * Vector3.forward;
                Vector3 frondPos = crownPos + dir * 1.45f + Vector3.up * 0.1f;

                GameObject frond = CreateMeshPart($"Frond_{f}", PrimitiveType.Cube, lod0.transform, frondPos,
                    new Vector3(0.55f, 0.06f, 2.9f), frondMat, frondRot);
                lod0Renderers.Add(frond.GetComponent<Renderer>());
            }

            // LOD 1 (far distance): single trunk + cross canopy (cuts vertex count by 70%).
            GameObject lod1 = new GameObject("LOD1");
            lod1.transform.SetParent(root.transform, false);
            List<Renderer> lod1Renderers = new List<Renderer>
            {
                CreateMeshPart("Trunk_Simple", PrimitiveType.Cylinder, lod1.transform, crownPos * 0.5f,
                    new Vector3(0.36f, crownPos.magnitude * 0.5f, 0.36f), trunkMat, Quaternion.Euler(8f, 0f, 3f)).GetComponent<Renderer>(),
                CreateMeshPart("Canopy_SimpleA", PrimitiveType.Cube, lod1.transform, crownPos,
                    new Vector3(3.8f, 0.4f, 1.2f), frondMat, Quaternion.Euler(10f, 25f, 0f)).GetComponent<Renderer>(),
                CreateMeshPart("Canopy_SimpleB", PrimitiveType.Cube, lod1.transform, crownPos,
                    new Vector3(1.2f, 0.4f, 3.8f), frondMat, Quaternion.Euler(-10f, 25f, 0f)).GetComponent<Renderer>()
            };

            LODGroup lodGroup = root.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[]
            {
                new LOD(0.18f, lod0Renderers.ToArray()),
                new LOD(0.03f, lod1Renderers.ToArray())
            });
            lodGroup.RecalculateBounds();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static GameObject CreateOrLoadStreetlightPrefab(out Material bulbMat)
        {
            bulbMat = GetOrCreateMat("Mat_Streetlight_Bulb", new Color(1.0f, 0.92f, 0.72f, 1f), 0.9f, instanced: false);
            bulbMat.EnableKeyword("_EMISSION");

            string prefabPath = $"{EnvPrefabsFolder}/Kerala_Streetlight.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null) return existing;

            GameObject root = new GameObject("Kerala_Streetlight");

            Material poleMat = GetOrCreateMat("Mat_Streetlight_Pole", new Color(0.28f, 0.30f, 0.33f, 1f), 0.5f, instanced: true);

            CapsuleCollider poleCol = root.AddComponent<CapsuleCollider>();
            poleCol.center = new Vector3(0f, 3.2f, 0f);
            poleCol.radius = 0.12f;
            poleCol.height = 6.4f;

            CreateMeshPart("Pole", PrimitiveType.Cylinder, root.transform, new Vector3(0f, 3.1f, 0f), new Vector3(0.16f, 3.1f, 0.16f), poleMat, Quaternion.identity);
            CreateMeshPart("Arm", PrimitiveType.Cube, root.transform, new Vector3(0f, 6.1f, 0.75f), new Vector3(0.10f, 0.10f, 1.65f), poleMat, Quaternion.Euler(-10f, 0f, 0f));
            CreateMeshPart("LampHood", PrimitiveType.Cube, root.transform, new Vector3(0f, 6.26f, 1.48f), new Vector3(0.28f, 0.10f, 0.52f), poleMat, Quaternion.identity);
            CreateMeshPart("LampBulb", PrimitiveType.Cube, root.transform, new Vector3(0f, 6.18f, 1.48f), new Vector3(0.22f, 0.06f, 0.42f), bulbMat, Quaternion.identity);

            GameObject lightGo = new GameObject("NightPointLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 5.8f, 1.5f);
            Light pointLight = lightGo.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = new Color(1.0f, 0.78f, 0.42f);
            pointLight.intensity = 12f;
            pointLight.range = 22f;
            pointLight.shadows = LightShadows.None;
            pointLight.enabled = false;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static int ScatterCoconutPalms(GameObject palmPrefab, Transform parent)
        {
            int count = 0;
            Random.State prevState = Random.state;
            Random.InitState(4321); // Deterministic Kozhikode palm placement.

            // 1) Coastal palm groves and inland greenery distributed evenly across all active terrains.
            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 tPos = t.transform.position;
                Vector3 tSize = t.terrainData.size;
                int terrainPalms = 0;
                int beachPalms = 0;

                for (int attempt = 0; attempt < 180 && terrainPalms < 28; attempt++)
                {
                    float wx = tPos.x + Random.Range(15f, tSize.x - 15f);
                    float wz = tPos.z + Random.Range(15f, tSize.z - 15f);
                    float wy = t.SampleHeight(new Vector3(wx, 0f, wz)) + tPos.y;

                    // Plant only on dry ground above beach tide line (Y >= 1.35m).
                    if (wy < 1.35f) continue;

                    // Give coastal beach zone (1.35m..3.5m) priority so the shoreline looks lush.
                    bool isCoast = wy <= 3.5f;
                    if (!isCoast && beachPalms < 10 && attempt < 90) continue;

                    Vector3 candidate = new Vector3(wx, wy, wz);
                    if (!IsSpotClearForProp(candidate, 3.6f)) continue;

                    SpawnPalm(palmPrefab, candidate, parent);
                    terrainPalms++;
                    if (isCoast) beachPalms++;
                    count++;
                }
            }

            // 2) Iconic coconut palms right around Mananchira Square & Beach Road promenade.
            Vector3 mananchiraCenter = KozhikodeGeoReference.LatLonToUnity(11.2544, 75.7799);
            for (int i = 0; i < 14; i++)
            {
                float ang = (i / 14f) * Mathf.PI * 2f;
                Vector3 candidate = mananchiraCenter + new Vector3(Mathf.Cos(ang) * 86f, 0f, Mathf.Sin(ang) * 86f);
                candidate.y = SampleGroundHeight(candidate);
                if (candidate.y > 1.4f && IsSpotClearForProp(candidate, 2.2f))
                {
                    SpawnPalm(palmPrefab, candidate, parent);
                    count++;
                }
            }

            Random.state = prevState;
            return count;
        }

        private static void SpawnPalm(GameObject prefab, Vector3 pos, Transform parent)
        {
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(Random.Range(-4f, 4f), Random.Range(0f, 360f), Random.Range(-4f, 4f));
            float scale = Random.Range(0.85f, 1.25f);
            go.transform.localScale = new Vector3(scale, scale * Random.Range(0.9f, 1.15f), scale);
        }

        private static List<Light> PlaceRoadStreetlights(GameObject lampPrefab, Transform parent)
        {
            List<Light> lights = new List<Light>();
            if (!File.Exists(RoadsGeoJsonPath)) return lights;

            string json;
            using (FileStream fs = new FileStream(RoadsGeoJsonPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader reader = new StreamReader(fs))
            {
                json = reader.ReadToEnd();
            }

            if (!(MiniJson.Parse(json) is Dictionary<string, object> root) ||
                !root.TryGetValue("features", out object fObj) ||
                !(fObj is List<object> features))
            {
                return lights;
            }

            List<Vector3> placedPositions = new List<Vector3>();
            const float spacingAlongRoad = 36f;
            const float minBetweenPolesSq = 24f * 24f;

            foreach (object obj in features)
            {
                if (!(obj is Dictionary<string, object> feature) ||
                    !feature.TryGetValue("geometry", out object gObj) ||
                    !(gObj is Dictionary<string, object> geom))
                {
                    continue;
                }

                Dictionary<string, object> props = feature.TryGetValue("properties", out object pObj)
                    ? pObj as Dictionary<string, object>
                    : null;

                string highway = GetStr(props, "highway");
                if (highway != "primary" && highway != "secondary" && highway != "tertiary" && highway != "pedestrian")
                {
                    continue;
                }

                float edgeOffset = highway == "primary" ? 6.0f
                                 : highway == "secondary" ? 5.0f
                                 : highway == "tertiary" ? 4.2f
                                 : 3.6f;

                string type = GetStr(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (type == "LineString")
                {
                    PlaceLampsAlongPolyline(coordsObj as List<object>, edgeOffset, spacingAlongRoad, minBetweenPolesSq, lampPrefab, parent, placedPositions, lights);
                }
                else if (type == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines)
                    {
                        PlaceLampsAlongPolyline(line as List<object>, edgeOffset, spacingAlongRoad, minBetweenPolesSq, lampPrefab, parent, placedPositions, lights);
                    }
                }
            }

            return lights;
        }

        private static void PlaceLampsAlongPolyline(
            List<object> coordList,
            float edgeOffset,
            float spacing,
            float minDistSq,
            GameObject lampPrefab,
            Transform parent,
            List<Vector3> placedPositions,
            List<Light> lights)
        {
            if (coordList == null || coordList.Count < 2) return;

            List<Vector3> pts = new List<Vector3>();
            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (WorldGridConfig.WorldToChunkId(p) == -1) continue;
                pts.Add(p);
            }

            if (pts.Count < 2) return;

            float distCarry = spacing * 0.5f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 a = pts[i];
                Vector3 b = pts[i + 1];
                float segLen = Vector3.Distance(a, b);
                if (segLen < 1f) continue;

                Vector3 fwd = (b - a).normalized;
                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);

                float cursor = distCarry;
                while (cursor <= segLen)
                {
                    Vector3 onRoad = Vector3.Lerp(a, b, cursor / segLen);
                    Vector3 sidePos = onRoad - right * edgeOffset; // Left sidewalk edge.
                    sidePos.y = SampleGroundHeight(sidePos);

                    if (sidePos.y > 1.0f && !IsTooClose(sidePos, placedPositions, minDistSq) && IsSpotClearForProp(sidePos, 1.4f))
                    {
                        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, parent);
                        go.transform.position = sidePos;
                        go.transform.rotation = Quaternion.LookRotation(right, Vector3.up); // Arm extends over road.

                        placedPositions.Add(sidePos);
                        Light l = go.GetComponentInChildren<Light>(true);
                        if (l != null) lights.Add(l);
                    }

                    cursor += spacing;
                }

                distCarry = cursor - segLen;
            }
        }

        private static void WireStreetlightManager(Material bulbMat, List<Light> placedLights)
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");
            StreetlightManager mgr = managers.GetComponent<StreetlightManager>();
            if (mgr == null) mgr = managers.AddComponent<StreetlightManager>();

            SerializedObject so = new SerializedObject(mgr);
            so.FindProperty("timeManager").objectReferenceValue = managers.GetComponent<TimeOfDayManager>();
            so.FindProperty("weatherManager").objectReferenceValue = managers.GetComponent<KeralaWeatherManager>();
            if (Camera.main != null) so.FindProperty("focusTarget").objectReferenceValue = Camera.main.transform;
            so.FindProperty("lampBulbMaterial").objectReferenceValue = bulbMat;

            SerializedProperty lightsProp = so.FindProperty("streetLights");
            lightsProp.arraySize = placedLights.Count;
            for (int i = 0; i < placedLights.Count; i++)
            {
                lightsProp.GetArrayElementAtIndex(i).objectReferenceValue = placedLights[i];
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(mgr);
        }

        private static bool IsTooClose(Vector3 pos, List<Vector3> existing, float minDistSq)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                if ((existing[i] - pos).sqrMagnitude < minDistSq) return true;
            }
            return false;
        }

        private static bool IsSpotClearForProp(Vector3 groundPos, float radius)
        {
            Collider[] hits = Physics.OverlapSphere(groundPos + Vector3.up * (radius + 0.35f), radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider col in hits)
            {
                if (col is TerrainCollider) continue;
                return false; // Avoid roads, buildings, vehicles, and other props.
            }

            // Extra check directly downward for thin flat road meshes.
            if (Physics.Raycast(groundPos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 5f))
            {
                if (hit.collider != null && hit.collider.gameObject.name.StartsWith("Road_"))
                {
                    return false;
                }
            }

            return true;
        }

        private static float SampleGroundHeight(Vector3 pos)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 tPos = t.transform.position;
                Vector3 size = t.terrainData.size;
                if (pos.x >= tPos.x && pos.x <= tPos.x + size.x &&
                    pos.z >= tPos.z && pos.z <= tPos.z + size.z)
                {
                    return t.SampleHeight(pos) + tPos.y;
                }
            }
            return 3.8f;
        }

        private static GameObject CreateMeshPart(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            Quaternion localRot)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness, bool instanced)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                mat.enableInstancing = instanced;
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (instanced && !mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object v) && v is string s) return s;
            return string.Empty;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(EnvPrefabsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int lastSlash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, lastSlash));
            AssetDatabase.CreateFolder(path.Substring(0, lastSlash), path.Substring(lastSlash + 1));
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
