using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 10 setup: creates stylized Kerala pedestrian NPC prefabs, builds PedestrianWalkNetwork
    /// from roads.geojson (SM Street + road sidewalks), and configures PedestrianManager.
    /// </summary>
    public static class Stage10PedestrianSetupEditor
    {
        private const string RoadsGeoJsonPath = "Assets/Maps/ProcessedData/roads.geojson";
        private const string NpcPrefabsFolder = "Assets/Prefabs/NPC";
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Stage 10/Build Pedestrians & NPCs (SM Street + Sidewalks)", false, 100)]
        public static void BuildPedestrianSystem()
        {
            EnsureFolders();

            List<GameObject> prefabs = new List<GameObject>
            {
                CreateNpcPrefab("NPC_Kerala_Mundu", new Color(0.20f, 0.45f, 0.72f, 1f), new Color(0.94f, 0.93f, 0.88f, 1f)),
                CreateNpcPrefab("NPC_Kerala_Saree", new Color(0.76f, 0.22f, 0.34f, 1f), new Color(0.88f, 0.65f, 0.22f, 1f)),
                CreateNpcPrefab("NPC_Kerala_Casual", new Color(0.26f, 0.54f, 0.35f, 1f), new Color(0.22f, 0.24f, 0.28f, 1f)),
                CreateNpcPrefab("NPC_Kerala_Shopper", new Color(0.84f, 0.56f, 0.22f, 1f), new Color(0.18f, 0.20f, 0.24f, 1f))
            };

            List<PedestrianWalkNetwork.WalkPath> walkPaths = BuildWalkPathsFromGeoJson();
            if (walkPaths.Count == 0)
            {
                Debug.LogWarning("[KozhikodeStage10] No walkable paths found in Assets/Maps/ProcessedData/roads.geojson.");
                return;
            }

            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");

            PedestrianWalkNetwork network = managers.GetComponent<PedestrianWalkNetwork>();
            if (network == null)
            {
                network = managers.AddComponent<PedestrianWalkNetwork>();
            }
            network.SetPaths(walkPaths);
            EditorUtility.SetDirty(network);

            PedestrianManager mgr = managers.GetComponent<PedestrianManager>();
            if (mgr == null)
            {
                mgr = managers.AddComponent<PedestrianManager>();
            }

            GameObject player = GameObject.Find("Player_Kozhikode");

            SerializedObject so = new SerializedObject(mgr);
            so.FindProperty("walkNetwork").objectReferenceValue = network;
            if (player != null)
            {
                so.FindProperty("playerTransform").objectReferenceValue = player.transform;
            }

            SerializedProperty prefabsProp = so.FindProperty("pedestrianPrefabs");
            prefabsProp.arraySize = prefabs.Count;
            for (int i = 0; i < prefabs.Count; i++)
            {
                prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(mgr);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = managers;
            Debug.Log($"[KozhikodeStage10] Pedestrian system ready with {walkPaths.Count} walkable paths (SM Street + road sidewalks). Press Play (Ctrl+P)!");
        }

        private static GameObject CreateNpcPrefab(string prefabName, Color topColor, Color bottomColor)
        {
            string prefabPath = $"{NpcPrefabsFolder}/{prefabName}.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null)
            {
                return existing;
            }

            GameObject root = new GameObject(prefabName);

            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 0.9f, 0f);
            cap.height = 1.8f;
            cap.radius = 0.28f;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 68f;
            rb.isKinematic = true;
            rb.useGravity = false;

            Material topMat = GetOrCreateMat($"Mat_{prefabName}_Top", topColor);
            Material bottomMat = GetOrCreateMat($"Mat_{prefabName}_Bottom", bottomColor);
            Material skinMat = GetOrCreateMat("Mat_NPC_Skin", new Color(0.55f, 0.37f, 0.27f, 1f));
            Material hairMat = GetOrCreateMat("Mat_NPC_Hair", new Color(0.08f, 0.08f, 0.09f, 1f));

            // Torso & Head.
            CreatePart("Torso", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.42f, 0.56f, 0.24f), topMat);
            CreatePart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.58f, 0f), new Vector3(0.26f, 0.28f, 0.26f), skinMat);
            CreatePart("Hair", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.64f, -0.02f), new Vector3(0.27f, 0.18f, 0.27f), hairMat);

            // Limb pivots for procedural walking swing.
            Transform leftLeg = CreateLimbPivot("LeftLegPivot", root.transform, new Vector3(-0.11f, 0.84f, 0f), new Vector3(0f, -0.42f, 0f), new Vector3(0.15f, 0.84f, 0.16f), bottomMat);
            Transform rightLeg = CreateLimbPivot("RightLegPivot", root.transform, new Vector3(0.11f, 0.84f, 0f), new Vector3(0f, -0.42f, 0f), new Vector3(0.15f, 0.84f, 0.16f), bottomMat);
            Transform leftArm = CreateLimbPivot("LeftArmPivot", root.transform, new Vector3(-0.28f, 1.36f, 0f), new Vector3(0f, -0.30f, 0f), new Vector3(0.11f, 0.60f, 0.12f), skinMat);
            Transform rightArm = CreateLimbPivot("RightArmPivot", root.transform, new Vector3(0.28f, 1.36f, 0f), new Vector3(0f, -0.30f, 0f), new Vector3(0.11f, 0.60f, 0.12f), skinMat);

            PedestrianNPC npc = root.AddComponent<PedestrianNPC>();
            SerializedObject so = new SerializedObject(npc);
            so.FindProperty("leftLegPivot").objectReferenceValue = leftLeg;
            so.FindProperty("rightLegPivot").objectReferenceValue = rightLeg;
            so.FindProperty("leftArmPivot").objectReferenceValue = leftArm;
            so.FindProperty("rightArmPivot").objectReferenceValue = rightArm;
            so.ApplyModifiedProperties();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static Transform CreateLimbPivot(
            string pivotName,
            Transform parent,
            Vector3 pivotLocalPos,
            Vector3 meshOffset,
            Vector3 meshScale,
            Material mat)
        {
            GameObject pivot = new GameObject(pivotName);
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pivotLocalPos;

            CreatePart("Mesh", PrimitiveType.Cube, pivot.transform, meshOffset, meshScale, mat);
            return pivot.transform;
        }

        private static List<PedestrianWalkNetwork.WalkPath> BuildWalkPathsFromGeoJson()
        {
            List<PedestrianWalkNetwork.WalkPath> results = new List<PedestrianWalkNetwork.WalkPath>();
            if (!File.Exists(RoadsGeoJsonPath))
            {
                return results;
            }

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
                return results;
            }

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

                string highway = GetString(props, "highway");
                string roadName = GetString(props, "name");
                bool isPedestrian = highway == "pedestrian" || highway == "footway" || highway == "path";
                float sidewalkOffset = GetSidewalkOffset(highway);

                string geomType = GetString(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (geomType == "LineString")
                {
                    AddWalkPathsForPolyline(coordsObj as List<object>, roadName, isPedestrian, sidewalkOffset, results);
                }
                else if (geomType == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines)
                    {
                        AddWalkPathsForPolyline(line as List<object>, roadName, isPedestrian, sidewalkOffset, results);
                    }
                }
            }

            return results;
        }

        private static float GetSidewalkOffset(string highway)
        {
            switch (highway)
            {
                case "trunk":
                case "primary":
                case "primary_link":
                    return 9.6f;
                case "secondary":
                case "secondary_link":
                    return 8.1f;
                case "tertiary":
                case "tertiary_link":
                    return 6.6f;
                default:
                    return 5.0f;
            }
        }

        private static void AddWalkPathsForPolyline(
            List<object> coordList,
            string roadName,
            bool isPedestrianStreet,
            float sidewalkOffset,
            List<PedestrianWalkNetwork.WalkPath> results)
        {
            if (coordList == null || coordList.Count < 2) return;

            List<Vector3> centerPts = new List<Vector3>();
            bool anyInside = false;

            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (WorldGridConfig.WorldToChunkId(p) != -1) anyInside = true;
                p.y = SampleGroundHeight(p);

                if (centerPts.Count == 0 || Vector3.Distance(centerPts[centerPts.Count - 1], p) > 1.2f)
                {
                    centerPts.Add(p);
                }
            }

            if (!anyInside || centerPts.Count < 2) return;

            if (isPedestrianStreet)
            {
                // Add SM Street / pedestrian zone twice so shoppers naturally populate it heavily.
                results.Add(new PedestrianWalkNetwork.WalkPath
                {
                    pathName = string.IsNullOrEmpty(roadName) ? "PedestrianZone" : roadName,
                    isPedestrianStreet = true,
                    points = centerPts
                });
                return;
            }

            // Generate left and right sidewalks alongside the road edges.
            List<Vector3> leftSidewalk = OffsetPolyline(centerPts, -sidewalkOffset);
            List<Vector3> rightSidewalk = OffsetPolyline(centerPts, sidewalkOffset);

            results.Add(new PedestrianWalkNetwork.WalkPath
            {
                pathName = $"{roadName}_SidewalkL",
                isPedestrianStreet = false,
                points = leftSidewalk
            });
            results.Add(new PedestrianWalkNetwork.WalkPath
            {
                pathName = $"{roadName}_SidewalkR",
                isPedestrianStreet = false,
                points = rightSidewalk
            });
        }

        private static List<Vector3> OffsetPolyline(List<Vector3> pts, float offset)
        {
            List<Vector3> result = new List<Vector3>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 fwd = i == 0 ? pts[1] - pts[0]
                            : i == pts.Count - 1 ? pts[i] - pts[i - 1]
                            : pts[i + 1] - pts[i - 1];
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                fwd.Normalize();

                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                Vector3 shifted = pts[i] + right * offset;
                shifted.y = SampleGroundHeight(shifted);
                result.Add(shifted);
            }
            return result;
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

            return 4.0f;
        }

        private static void CreatePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            Collider col = part.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object v) && v is string s) return s;
            return string.Empty;
        }

        private static Material GetOrCreateMat(string matName, Color color)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(lit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(NpcPrefabsFolder);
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
