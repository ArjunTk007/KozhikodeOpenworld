using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 9 setup: creates the iconic Kerala KSRTC Bus prefab, builds the TrafficRoadNetwork
    /// from roads.geojson (skipping pedestrian SM Street), and configures TrafficManager on --- MANAGERS ---.
    /// </summary>
    public static class Stage9TrafficSetupEditor
    {
        private const string RoadsGeoJsonPath = "Assets/Maps/ProcessedData/roads.geojson";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Stage 9/Build Kozhikode Traffic System (Autos, Cars & KSRTC Bus)", false, 90)]
        public static void BuildTrafficSystem()
        {
            EnsureFolders();

            GameObject ksrtcPrefab = CreateOrUpdateKsrtcBusPrefab();
            GameObject autoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehiclePrefabsFolder}/Kerala_Auto_Rickshaw.prefab");
            GameObject sedanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehiclePrefabsFolder}/Kozhikode_Sedan_Car.prefab");

            if (autoPrefab == null || sedanPrefab == null)
            {
                Stage8VehicleSetupEditor.SpawnStarterVehicles();
                autoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehiclePrefabsFolder}/Kerala_Auto_Rickshaw.prefab");
                sedanPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{VehiclePrefabsFolder}/Kozhikode_Sedan_Car.prefab");
            }

            List<TrafficRoadNetwork.RoadPath> roadPaths = ParseDrivableRoads();
            if (roadPaths.Count == 0)
            {
                Debug.LogWarning("[KozhikodeStage9] No drivable roads found in Assets/Maps/ProcessedData/roads.geojson.");
                return;
            }

            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");

            TrafficRoadNetwork network = managers.GetComponent<TrafficRoadNetwork>();
            if (network == null)
            {
                network = managers.AddComponent<TrafficRoadNetwork>();
            }
            network.SetRoads(roadPaths);
            EditorUtility.SetDirty(network);

            TrafficManager trafficMgr = managers.GetComponent<TrafficManager>();
            if (trafficMgr == null)
            {
                trafficMgr = managers.AddComponent<TrafficManager>();
            }

            GameObject player = GameObject.Find("Player_Kozhikode");

            SerializedObject so = new SerializedObject(trafficMgr);
            so.FindProperty("roadNetwork").objectReferenceValue = network;
            if (player != null)
            {
                so.FindProperty("playerTransform").objectReferenceValue = player.transform;
            }

            // Weight Auto-Rickshaws higher so traffic feels authentically like Kozhikode!
            List<GameObject> weightedPool = new List<GameObject>();
            if (autoPrefab != null)
            {
                weightedPool.Add(autoPrefab);
                weightedPool.Add(autoPrefab);
                weightedPool.Add(autoPrefab);
            }
            if (sedanPrefab != null)
            {
                weightedPool.Add(sedanPrefab);
                weightedPool.Add(sedanPrefab);
            }
            if (ksrtcPrefab != null)
            {
                weightedPool.Add(ksrtcPrefab);
            }

            SerializedProperty prefabsProp = so.FindProperty("vehiclePrefabs");
            prefabsProp.arraySize = weightedPool.Count;
            for (int i = 0; i < weightedPool.Count; i++)
            {
                prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = weightedPool[i];
            }
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(trafficMgr);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = managers;
            Debug.Log($"[KozhikodeStage9] Traffic system ready with {roadPaths.Count} drivable Kozhikode road segments (Auto-Rickshaws, Sedans & KSRTC Buses). Press Play (Ctrl+P)!");
        }

        private static GameObject CreateOrUpdateKsrtcBusPrefab()
        {
            string prefabPath = $"{VehiclePrefabsFolder}/KSRTC_Bus.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null)
            {
                return existing;
            }

            GameObject root = new GameObject("KSRTC_Bus");

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 6500f;
            rb.linearDamping = 0.04f;
            rb.angularDamping = 0.35f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.75f, 0f);
            col.size = new Vector3(2.42f, 2.75f, 8.6f);

            Material ksrtcRed = GetOrCreateMat("Mat_KSRTC_Red", new Color(0.78f, 0.11f, 0.12f, 1f), 0.35f);
            Material ksrtcYellow = GetOrCreateMat("Mat_KSRTC_Yellow", new Color(0.95f, 0.80f, 0.18f, 1f), 0.3f);
            Material ksrtcRoof = GetOrCreateMat("Mat_KSRTC_Cream", new Color(0.92f, 0.90f, 0.84f, 1f), 0.25f);
            Material glassMat = GetOrCreateMat("Mat_Vehicle_Glass", new Color(0.18f, 0.28f, 0.34f, 1f), 0.85f);
            Material tireMat = GetOrCreateMat("Mat_Vehicle_Tire", new Color(0.08f, 0.08f, 0.08f, 1f), 0.1f);
            Material headlightMat = GetOrCreateMat("Mat_Vehicle_Headlight", new Color(1f, 0.96f, 0.82f, 1f), 0.9f);

            Transform visuals = new GameObject("Visuals").transform;
            visuals.SetParent(root.transform, false);

            // Classic Kerala KSRTC Fast Passenger red/yellow/cream livery.
            CreateVisualPart("LowerRedBody", PrimitiveType.Cube, visuals, new Vector3(0f, 1.05f, 0f), new Vector3(2.40f, 1.25f, 8.55f), ksrtcRed);
            CreateVisualPart("YellowStripe", PrimitiveType.Cube, visuals, new Vector3(0f, 1.72f, 0f), new Vector3(2.42f, 0.22f, 8.56f), ksrtcYellow);
            CreateVisualPart("WindowBand", PrimitiveType.Cube, visuals, new Vector3(0f, 2.25f, 0f), new Vector3(2.34f, 0.85f, 8.35f), glassMat);
            CreateVisualPart("CreamRoof", PrimitiveType.Cube, visuals, new Vector3(0f, 2.86f, 0f), new Vector3(2.38f, 0.40f, 8.50f), ksrtcRoof);
            CreateVisualPart("HeadlightL", PrimitiveType.Cube, visuals, new Vector3(-0.82f, 0.85f, 4.29f), new Vector3(0.35f, 0.18f, 0.06f), headlightMat);
            CreateVisualPart("HeadlightR", PrimitiveType.Cube, visuals, new Vector3(0.82f, 0.85f, 4.29f), new Vector3(0.35f, 0.18f, 0.06f), headlightMat);

            List<KeralaVehicleController.WheelUnit> wheels = new List<KeralaVehicleController.WheelUnit>
            {
                CreateBusWheel(root.transform, visuals, "Wheel_FL", new Vector3(-1.05f, 0.54f, 2.65f), tireMat, true, false, false),
                CreateBusWheel(root.transform, visuals, "Wheel_FR", new Vector3(1.05f, 0.54f, 2.65f), tireMat, true, false, false),
                CreateBusWheel(root.transform, visuals, "Wheel_RL", new Vector3(-1.05f, 0.54f, -2.55f), tireMat, false, true, true),
                CreateBusWheel(root.transform, visuals, "Wheel_RR", new Vector3(1.05f, 0.54f, -2.55f), tireMat, false, true, true)
            };

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 2.2f, 0f);

            GameObject exitL = new GameObject("ExitPoint_Left");
            exitL.transform.SetParent(root.transform, false);
            exitL.transform.localPosition = new Vector3(-2.0f, 0.1f, 2.2f);

            GameObject exitR = new GameObject("ExitPoint_Right");
            exitR.transform.SetParent(root.transform, false);
            exitR.transform.localPosition = new Vector3(2.0f, 0.1f, 2.2f);

            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("vehicleName").stringValue = "KSRTC Bus";
            so.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            so.FindProperty("exitPointLeft").objectReferenceValue = exitL.transform;
            so.FindProperty("exitPointRight").objectReferenceValue = exitR.transform;
            so.FindProperty("motorTorque").floatValue = 6800f;
            so.FindProperty("brakeTorque").floatValue = 11000f;
            so.FindProperty("maxSteerAngle").floatValue = 32f;
            so.FindProperty("highSpeedSteerAngle").floatValue = 12f;
            so.FindProperty("maxSpeedKmh").floatValue = 82f;
            so.FindProperty("downforce").floatValue = 70f;
            so.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.65f, 0f);

            SerializedProperty wheelsProp = so.FindProperty("wheels");
            wheelsProp.arraySize = wheels.Count;
            for (int i = 0; i < wheels.Count; i++)
            {
                SerializedProperty elem = wheelsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("collider").objectReferenceValue = wheels[i].collider;
                elem.FindPropertyRelative("visualTransform").objectReferenceValue = wheels[i].visualTransform;
                elem.FindPropertyRelative("steerable").boolValue = wheels[i].steerable;
                elem.FindPropertyRelative("motorized").boolValue = wheels[i].motorized;
                elem.FindPropertyRelative("handbrake").boolValue = wheels[i].handbrake;
            }
            so.ApplyModifiedProperties();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static KeralaVehicleController.WheelUnit CreateBusWheel(
            Transform root,
            Transform visualsParent,
            string wheelName,
            Vector3 localPos,
            Material tireMat,
            bool steerable,
            bool motorized,
            bool handbrake)
        {
            const float radius = 0.46f;
            const float width = 0.30f;

            GameObject wcGo = new GameObject(wheelName + "_Collider");
            wcGo.transform.SetParent(root, false);
            wcGo.transform.localPosition = localPos;

            WheelCollider wc = wcGo.AddComponent<WheelCollider>();
            wc.radius = radius;
            wc.suspensionDistance = 0.18f;
            wc.mass = 45f;
            wc.wheelDampingRate = 0.35f;

            JointSpring js = wc.suspensionSpring;
            js.spring = 140000f;
            js.damper = 16000f;
            js.targetPosition = 0.5f;
            wc.suspensionSpring = js;

            WheelFrictionCurve fwd = wc.forwardFriction;
            fwd.extremumSlip = 0.4f;
            fwd.extremumValue = 1.25f;
            fwd.asymptoteSlip = 0.8f;
            fwd.asymptoteValue = 0.8f;
            fwd.stiffness = 1.5f;
            wc.forwardFriction = fwd;

            WheelFrictionCurve side = wc.sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.extremumValue = 1.15f;
            side.asymptoteSlip = 0.5f;
            side.asymptoteValue = 0.8f;
            side.stiffness = 1.6f;
            wc.sidewaysFriction = side;

            GameObject visualHolder = new GameObject(wheelName + "_Visual");
            visualHolder.transform.SetParent(visualsParent, false);
            visualHolder.transform.localPosition = localPos;

            GameObject tireMesh = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tireMesh.name = "TireMesh";
            tireMesh.transform.SetParent(visualHolder.transform, false);
            tireMesh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            tireMesh.transform.localScale = new Vector3(radius * 2f, width * 0.5f, radius * 2f);

            Collider col = tireMesh.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            tireMesh.GetComponent<MeshRenderer>().sharedMaterial = tireMat;

            return new KeralaVehicleController.WheelUnit
            {
                collider = wc,
                visualTransform = visualHolder.transform,
                steerable = steerable,
                motorized = motorized,
                handbrake = handbrake
            };
        }

        private static List<TrafficRoadNetwork.RoadPath> ParseDrivableRoads()
        {
            List<TrafficRoadNetwork.RoadPath> results = new List<TrafficRoadNetwork.RoadPath>();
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
                if (highway == "pedestrian" || highway == "footway" || highway == "steps" || highway == "path")
                {
                    continue;
                }

                string roadName = GetString(props, "name");
                bool oneWay = GetString(props, "oneway") == "yes";
                float laneOffset = (highway == "primary" || highway == "secondary" || highway == "trunk") ? 4.0f : 2.45f;

                string geomType = GetString(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (geomType == "LineString")
                {
                    TryAddRoadPath(coordsObj as List<object>, roadName, oneWay, laneOffset, results);
                }
                else if (geomType == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines)
                    {
                        TryAddRoadPath(line as List<object>, roadName, oneWay, laneOffset, results);
                    }
                }
            }

            return results;
        }

        private static void TryAddRoadPath(
            List<object> coordList,
            string roadName,
            bool oneWay,
            float laneOffset,
            List<TrafficRoadNetwork.RoadPath> results)
        {
            if (coordList == null || coordList.Count < 2) return;

            List<Vector3> pts = new List<Vector3>();
            bool anyInside = false;

            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (WorldGridConfig.WorldToChunkId(p) != -1) anyInside = true;

                p.y = SampleGroundHeight(p);
                if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], p) > 1.0f)
                {
                    pts.Add(p);
                }
            }

            if (!anyInside || pts.Count < 2) return;

            results.Add(new TrafficRoadNetwork.RoadPath
            {
                roadName = roadName,
                oneWay = oneWay,
                laneOffset = laneOffset,
                points = pts
            });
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
                    return t.SampleHeight(pos) + tPos.y + 0.1f;
                }
            }

            return 4.0f;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object v) && v is string s) return s;
            return string.Empty;
        }

        private static void CreateVisualPart(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat)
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

        private static Material GetOrCreateMat(string matName, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(lit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(VehiclePrefabsFolder);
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
