using System.Collections.Generic;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 8 setup: builds drivable Kerala Auto-Rickshaw and Starter Sedan Car prefabs,
    /// spawns them near Player_Kozhikode at Mananchira / SM Street, and enables F-key enter/exit.
    /// </summary>
    public static class Stage8VehicleSetupEditor
    {
        private const string MaterialsFolder = "Assets/Materials";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";

        [MenuItem("Kozhikode/Stage 8/Spawn Kerala Auto-Rickshaw & Car", false, 80)]
        public static void SpawnStarterVehicles()
        {
            EnsureFolders();

            GameObject player = GameObject.Find("Player_Kozhikode");
            if (player == null)
            {
                Stage6PlayerSetupEditor.SpawnPlayerAndCamera();
                player = GameObject.Find("Player_Kozhikode");
            }

            if (player.GetComponent<PlayerVehicleInteractor>() == null)
            {
                player.AddComponent<PlayerVehicleInteractor>();
                EditorUtility.SetDirty(player);
            }

            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform vehiclesRoot = worldRoot.transform.Find("Player_Vehicles");
            if (vehiclesRoot != null)
            {
                Object.DestroyImmediate(vehiclesRoot.gameObject);
            }
            vehiclesRoot = new GameObject("Player_Vehicles").transform;
            vehiclesRoot.SetParent(worldRoot.transform, false);

            // Spawn just south of Player_Kozhikode along Mananchira / SM Street.
            Vector3 basePos = player.transform.position;
            Vector3 autoPos = SnapToRoadOrGround(basePos + new Vector3(-3.5f, 0f, -6.5f));
            Vector3 carPos = SnapToRoadOrGround(basePos + new Vector3(3.5f, 0f, -15.0f));

            GameObject autoGo = CreateAutoRickshaw(autoPos, Quaternion.Euler(0f, 180f, 0f), vehiclesRoot);
            GameObject carGo = CreateSedanCar(carPos, Quaternion.Euler(0f, 180f, 0f), vehiclesRoot);

            SavePrefab(autoGo, $"{VehiclePrefabsFolder}/Kerala_Auto_Rickshaw.prefab");
            SavePrefab(carGo, $"{VehiclePrefabsFolder}/Kozhikode_Sedan_Car.prefab");

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(
                    autoPos + Vector3.up * 1.0f,
                    Quaternion.Euler(22f, 145f, 0f),
                    16f);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = autoGo;
            Debug.Log("[KozhikodeStage8] Spawned Kerala_Auto_Rickshaw and Kozhikode_Sedan_Car! Press Play (Ctrl+P), walk up, and press F to drive.");
        }

        private static GameObject CreateAutoRickshaw(Vector3 pos, Quaternion rot, Transform parent)
        {
            GameObject root = new GameObject("Kerala_Auto_Rickshaw");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, rot);

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 480f;
            rb.linearDamping = 0.04f;
            rb.angularDamping = 0.35f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider chassisCol = root.AddComponent<BoxCollider>();
            chassisCol.center = new Vector3(0f, 0.92f, 0f);
            chassisCol.size = new Vector3(1.28f, 1.25f, 2.55f);

            Material blackBody = GetOrCreateMat("Mat_Auto_Black", new Color(0.10f, 0.10f, 0.11f, 1f), 0.35f);
            Material yellowCanopy = GetOrCreateMat("Mat_Auto_Yellow", new Color(0.95f, 0.76f, 0.08f, 1f), 0.25f);
            Material glassMat = GetOrCreateMat("Mat_Vehicle_Glass", new Color(0.18f, 0.28f, 0.34f, 1f), 0.85f);
            Material tireMat = GetOrCreateMat("Mat_Vehicle_Tire", new Color(0.08f, 0.08f, 0.08f, 1f), 0.1f);
            Material headlightMat = GetOrCreateMat("Mat_Vehicle_Headlight", new Color(1f, 0.96f, 0.82f, 1f), 0.9f);

            Transform visuals = new GameObject("Visuals").transform;
            visuals.SetParent(root.transform, false);

            // Lower black body + rear passenger cabin + iconic yellow Kerala auto canopy.
            CreateVisualPart("LowerChassis", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, -0.05f), new Vector3(1.25f, 0.45f, 2.35f), blackBody);
            CreateVisualPart("FrontNose", PrimitiveType.Cube, visuals, new Vector3(0f, 0.78f, 0.92f), new Vector3(0.88f, 0.65f, 0.52f), blackBody);
            CreateVisualPart("Windshield", PrimitiveType.Cube, visuals, new Vector3(0f, 1.28f, 0.82f), new Vector3(0.84f, 0.48f, 0.08f), glassMat);
            CreateVisualPart("RearBody", PrimitiveType.Cube, visuals, new Vector3(0f, 0.98f, -0.58f), new Vector3(1.26f, 0.75f, 1.25f), blackBody);
            CreateVisualPart("YellowRoof", PrimitiveType.Cube, visuals, new Vector3(0f, 1.56f, -0.15f), new Vector3(1.24f, 0.24f, 2.05f), yellowCanopy);
            CreateVisualPart("YellowRearBack", PrimitiveType.Cube, visuals, new Vector3(0f, 1.26f, -1.16f), new Vector3(1.22f, 0.58f, 0.12f), yellowCanopy);
            CreateVisualPart("Headlight", PrimitiveType.Cylinder, visuals, new Vector3(0f, 0.78f, 1.19f), new Vector3(0.22f, 0.04f, 0.22f), headlightMat, Quaternion.Euler(90f, 0f, 0f));

            // 3 wheels: 1 front steerable, 2 rear motorized.
            List<KeralaVehicleController.WheelUnit> wheels = new List<KeralaVehicleController.WheelUnit>
            {
                CreateWheel(root.transform, visuals, "Wheel_Front", new Vector3(0f, 0.34f, 0.98f), 0.24f, 0.14f, 13000f, 1700f, tireMat, true, false, false),
                CreateWheel(root.transform, visuals, "Wheel_RearLeft", new Vector3(-0.56f, 0.34f, -0.82f), 0.24f, 0.14f, 13000f, 1700f, tireMat, false, true, true),
                CreateWheel(root.transform, visuals, "Wheel_RearRight", new Vector3(0.56f, 0.34f, -0.82f), 0.24f, 0.14f, 13000f, 1700f, tireMat, false, true, true)
            };

            WireVehicleComponent(root, "Kerala Auto-Rickshaw", 880f, 2200f, 36f, 16f, 65f, 30f, new Vector3(0f, -0.45f, 0f), 1.45f, wheels);
            return root;
        }

        private static GameObject CreateSedanCar(Vector3 pos, Quaternion rot, Transform parent)
        {
            GameObject root = new GameObject("Kozhikode_Sedan_Car");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos, rot);

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1280f;
            rb.linearDamping = 0.03f;
            rb.angularDamping = 0.25f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider chassisCol = root.AddComponent<BoxCollider>();
            chassisCol.center = new Vector3(0f, 0.78f, 0f);
            chassisCol.size = new Vector3(1.82f, 0.92f, 4.15f);

            Material carPaint = GetOrCreateMat("Mat_Sedan_White", new Color(0.91f, 0.91f, 0.92f, 1f), 0.65f);
            Material glassMat = GetOrCreateMat("Mat_Vehicle_Glass", new Color(0.18f, 0.28f, 0.34f, 1f), 0.85f);
            Material tireMat = GetOrCreateMat("Mat_Vehicle_Tire", new Color(0.08f, 0.08f, 0.08f, 1f), 0.1f);
            Material headlightMat = GetOrCreateMat("Mat_Vehicle_Headlight", new Color(1f, 0.96f, 0.82f, 1f), 0.9f);
            Material taillightMat = GetOrCreateMat("Mat_Vehicle_Taillight", new Color(0.88f, 0.12f, 0.12f, 1f), 0.6f);

            Transform visuals = new GameObject("Visuals").transform;
            visuals.SetParent(root.transform, false);

            CreateVisualPart("Body", PrimitiveType.Cube, visuals, new Vector3(0f, 0.58f, 0f), new Vector3(1.80f, 0.58f, 4.10f), carPaint);
            CreateVisualPart("Cabin", PrimitiveType.Cube, visuals, new Vector3(0f, 1.06f, -0.18f), new Vector3(1.56f, 0.48f, 2.05f), carPaint);
            CreateVisualPart("WindshieldFront", PrimitiveType.Cube, visuals, new Vector3(0f, 1.04f, 0.86f), new Vector3(1.48f, 0.42f, 0.08f), glassMat, Quaternion.Euler(-22f, 0f, 0f));
            CreateVisualPart("WindshieldRear", PrimitiveType.Cube, visuals, new Vector3(0f, 1.04f, -1.22f), new Vector3(1.48f, 0.42f, 0.08f), glassMat, Quaternion.Euler(22f, 0f, 0f));
            CreateVisualPart("HeadlightL", PrimitiveType.Cube, visuals, new Vector3(-0.62f, 0.62f, 2.05f), new Vector3(0.32f, 0.14f, 0.06f), headlightMat);
            CreateVisualPart("HeadlightR", PrimitiveType.Cube, visuals, new Vector3(0.62f, 0.62f, 2.05f), new Vector3(0.32f, 0.14f, 0.06f), headlightMat);
            CreateVisualPart("TaillightL", PrimitiveType.Cube, visuals, new Vector3(-0.62f, 0.64f, -2.05f), new Vector3(0.36f, 0.14f, 0.06f), taillightMat);
            CreateVisualPart("TaillightR", PrimitiveType.Cube, visuals, new Vector3(0.62f, 0.64f, -2.05f), new Vector3(0.36f, 0.14f, 0.06f), taillightMat);

            List<KeralaVehicleController.WheelUnit> wheels = new List<KeralaVehicleController.WheelUnit>
            {
                CreateWheel(root.transform, visuals, "Wheel_FL", new Vector3(-0.80f, 0.42f, 1.32f), 0.34f, 0.22f, 30000f, 3400f, tireMat, true, false, false),
                CreateWheel(root.transform, visuals, "Wheel_FR", new Vector3(0.80f, 0.42f, 1.32f), 0.34f, 0.22f, 30000f, 3400f, tireMat, true, false, false),
                CreateWheel(root.transform, visuals, "Wheel_RL", new Vector3(-0.80f, 0.42f, -1.28f), 0.34f, 0.22f, 30000f, 3400f, tireMat, false, true, true),
                CreateWheel(root.transform, visuals, "Wheel_RR", new Vector3(0.80f, 0.42f, -1.28f), 0.34f, 0.22f, 30000f, 3400f, tireMat, false, true, true)
            };

            WireVehicleComponent(root, "Kozhikode Sedan", 2200f, 3600f, 32f, 12f, 115f, 45f, new Vector3(0f, -0.45f, 0f), 1.65f, wheels);
            return root;
        }

        private static KeralaVehicleController.WheelUnit CreateWheel(
            Transform root,
            Transform visualsParent,
            string wheelName,
            Vector3 localPos,
            float radius,
            float width,
            float spring,
            float damper,
            Material tireMat,
            bool steerable,
            bool motorized,
            bool handbrake)
        {
            GameObject wcGo = new GameObject(wheelName + "_Collider");
            wcGo.transform.SetParent(root, false);
            wcGo.transform.localPosition = localPos;

            WheelCollider wc = wcGo.AddComponent<WheelCollider>();
            wc.radius = radius;
            wc.suspensionDistance = 0.16f;
            wc.mass = 20f;
            wc.wheelDampingRate = 0.25f;

            JointSpring js = wc.suspensionSpring;
            js.spring = spring;
            js.damper = damper;
            js.targetPosition = 0.5f;
            wc.suspensionSpring = js;

            WheelFrictionCurve fwd = wc.forwardFriction;
            fwd.extremumSlip = 0.4f;
            fwd.extremumValue = 1.25f;
            fwd.asymptoteSlip = 0.8f;
            fwd.asymptoteValue = 0.8f;
            fwd.stiffness = 1.4f;
            wc.forwardFriction = fwd;

            WheelFrictionCurve side = wc.sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.extremumValue = 1.15f;
            side.asymptoteSlip = 0.5f;
            side.asymptoteValue = 0.8f;
            side.stiffness = 1.55f;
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
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }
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

        private static void WireVehicleComponent(
            GameObject root,
            string displayName,
            float motorTorque,
            float brakeTorque,
            float maxSteer,
            float highSpeedSteer,
            float maxSpeedKmh,
            float downforce,
            Vector3 comOffset,
            float exitOffset,
            List<KeralaVehicleController.WheelUnit> wheels)
        {
            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.35f, 0f);

            GameObject exitL = new GameObject("ExitPoint_Left");
            exitL.transform.SetParent(root.transform, false);
            exitL.transform.localPosition = new Vector3(-exitOffset, 0.1f, 0f);

            GameObject exitR = new GameObject("ExitPoint_Right");
            exitR.transform.SetParent(root.transform, false);
            exitR.transform.localPosition = new Vector3(exitOffset, 0.1f, 0f);

            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("vehicleName").stringValue = displayName;
            so.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            so.FindProperty("exitPointLeft").objectReferenceValue = exitL.transform;
            so.FindProperty("exitPointRight").objectReferenceValue = exitR.transform;
            so.FindProperty("motorTorque").floatValue = motorTorque;
            so.FindProperty("brakeTorque").floatValue = brakeTorque;
            so.FindProperty("maxSteerAngle").floatValue = maxSteer;
            so.FindProperty("highSpeedSteerAngle").floatValue = highSpeedSteer;
            so.FindProperty("maxSpeedKmh").floatValue = maxSpeedKmh;
            so.FindProperty("downforce").floatValue = downforce;
            so.FindProperty("centerOfMassOffset").vector3Value = comOffset;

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
            EditorUtility.SetDirty(ctrl);
        }

        private static void CreateVisualPart(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            Quaternion? localRot = null)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            if (localRot.HasValue)
            {
                part.transform.localRotation = localRot.Value;
            }

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }

            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Vector3 SnapToRoadOrGround(Vector3 pos)
        {
            if (Physics.Raycast(new Vector3(pos.x, 120f, pos.z), Vector3.down, out RaycastHit hit, 250f))
            {
                return new Vector3(pos.x, hit.point.y + 0.08f, pos.z);
            }

            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 tPos = t.transform.position;
                Vector3 size = t.terrainData.size;
                if (pos.x >= tPos.x && pos.x <= tPos.x + size.x &&
                    pos.z >= tPos.z && pos.z <= tPos.z + size.z)
                {
                    return new Vector3(pos.x, t.SampleHeight(pos) + tPos.y + 0.08f, pos.z);
                }
            }

            return new Vector3(pos.x, 4.2f, pos.z);
        }

        private static void SavePrefab(GameObject instance, string prefabPath)
        {
            PrefabUtility.SaveAsPrefabAssetAndConnect(instance, prefabPath, InteractionMode.AutomatedAction);
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
            {
                return mat;
            }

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
    }
}
