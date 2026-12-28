using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Automatically builds/updates the drivable Kozhikode_JawaCustom_Bike prefab from
    /// Assets/Art/Vehicles/jawa custom/source/yawa.fbx with URP materials,
    /// GTA IV motorcycle physics, aligned spinning wheels, and seated rider anchor.
    /// </summary>
    public static class Stage17MotorcycleSetup
    {
        private const string BikeFolder = "Assets/Art/Vehicles/jawa custom";
        private const string JawaFbxPath = BikeFolder + "/source/yawa.fbx";
        private const string BikePrefabPath = "Assets/Prefabs/Vehicles/Kozhikode_JawaCustom_Bike.prefab";

        [MenuItem("Kozhikode/Spawn Jawa Custom Motorcycle")]
        public static void EnsureJawaBikeReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            // Never overwrite an existing manually tuned bike prefab.
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BikePrefabPath);
            if (prefabAsset == null)
            {
                GameObject modelAsset = FindBikeModelAsset();
                if (modelAsset == null)
                {
                    Debug.LogWarning($"[MotorcycleSetup] No .fbx/.obj model found in {BikeFolder}.");
                    return;
                }
                prefabAsset = BuildMotorcyclePrefab(modelAsset);
            }

            if (prefabAsset == null) return;

            foreach (KeralaVehicleController v in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (v != null && v.IsMotorcycle)
                {
                    Debug.Log("[MotorcycleSetup] Motorcycle already in scene; preserving your manual setup.");
                    return;
                }
            }

            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            if (player == null) return;

            Vector3 spawnPos = player.transform.position + player.transform.right * 3.6f + player.transform.forward * 2.5f;
            Quaternion spawnRot = Quaternion.LookRotation(player.transform.forward, Vector3.up);
            if (Physics.Raycast(new Vector3(spawnPos.x, 120f, spawnPos.z), Vector3.down, out RaycastHit hit, 240f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos.y = hit.point.y + 0.10f;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.transform.SetPositionAndRotation(spawnPos, spawnRot);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[MotorcycleSetup] Spawned preserved Kozhikode_JawaCustom_Bike.prefab.");
        }

        private static GameObject FindBikeModelAsset()
        {
            GameObject preferred = AssetDatabase.LoadAssetAtPath<GameObject>(JawaFbxPath);
            if (preferred != null) return preferred;

            if (!AssetDatabase.IsValidFolder(BikeFolder)) return null;
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { BikeFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) ||
                    p.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase))
                {
                    return AssetDatabase.LoadAssetAtPath<GameObject>(p);
                }
            }
            return null;
        }

        private static GameObject BuildMotorcyclePrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BikePrefabPath) ?? "Assets/Prefabs/Vehicles");

            GameObject root = new GameObject("Kozhikode_JawaCustom_Bike");

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 240f;
            rb.linearDamping = 0.06f;
            rb.angularDamping = 0.45f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider bodyCol = root.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 0.58f, 0f);
            bodyCol.size = new Vector3(0.56f, 0.76f, 1.85f);

            GameObject leanPivot = new GameObject("LeanPivot");
            leanPivot.transform.SetParent(root.transform, false);

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(leanPivot.transform, false);

            CleanAndUpgradeUrpMaterials(visuals);
            NormalizeMotorcycleVisuals(visuals, 2.10f);

            // Player transform.position is at the feet (~0.52m below seated hips), so 0.22m puts hips at ~0.74m saddle height.
            GameObject seatAnchor = new GameObject("RiderSeatAnchor");
            seatAnchor.transform.SetParent(leanPivot.transform, false);
            seatAnchor.transform.localPosition = new Vector3(0f, 0.22f, -0.16f);

            GameObject wheelsRoot = new GameObject("Wheels");
            wheelsRoot.transform.SetParent(root.transform, false);

            // Group front/rear wheel parts (tire + rim + spokes) by axle proximity since FBX uses generic Blender names.
            BuildGroupedWheelPivot(visuals.transform, leanPivot.transform, wheelsRoot.transform, "Wheel_Front", isFront: true, new Vector3(0f, 0.34f, 0.68f), 26000f, 3200f, 1.45f, 1.55f, out WheelCollider frontWheel, out Transform frontWheelVis);
            BuildGroupedWheelPivot(visuals.transform, leanPivot.transform, wheelsRoot.transform, "Wheel_Rear", isFront: false, new Vector3(0f, 0.34f, -0.68f), 28000f, 3400f, 1.55f, 1.45f, out WheelCollider rearWheel, out Transform rearWheelVis);

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.05f, 0f);

            GameObject exitLeft = new GameObject("ExitPointLeft");
            exitLeft.transform.SetParent(root.transform, false);
            exitLeft.transform.localPosition = new Vector3(-1.05f, 0.1f, 0f);

            GameObject exitRight = new GameObject("ExitPointRight");
            exitRight.transform.SetParent(root.transform, false);
            exitRight.transform.localPosition = new Vector3(1.05f, 0.1f, 0f);

            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            root.AddComponent<KeralaVehiclePolish>();

            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("vehicleName").stringValue = "Jawa Custom 350";
            so.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            so.FindProperty("exitPointLeft").objectReferenceValue = exitLeft.transform;
            so.FindProperty("exitPointRight").objectReferenceValue = exitRight.transform;

            so.FindProperty("motorTorque").floatValue = 1400f;
            so.FindProperty("brakeTorque").floatValue = 2800f;
            so.FindProperty("maxSteerAngle").floatValue = 32f;
            so.FindProperty("highSpeedSteerAngle").floatValue = 10f;
            so.FindProperty("maxSpeedKmh").floatValue = 115f;
            so.FindProperty("downforce").floatValue = 24f;
            so.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.35f, 0f);

            so.FindProperty("isMotorcycle").boolValue = true;
            so.FindProperty("riderSeatAnchor").objectReferenceValue = seatAnchor.transform;
            so.FindProperty("leanVisualPivot").objectReferenceValue = leanPivot.transform;
            so.FindProperty("maxLeanAngle").floatValue = 38f;
            so.FindProperty("leanSpeed").floatValue = 6.5f;

            SerializedProperty wheelsProp = so.FindProperty("wheels");
            wheelsProp.arraySize = 2;

            SerializedProperty w0 = wheelsProp.GetArrayElementAtIndex(0);
            w0.FindPropertyRelative("collider").objectReferenceValue = frontWheel;
            w0.FindPropertyRelative("visualTransform").objectReferenceValue = frontWheelVis;
            w0.FindPropertyRelative("steerable").boolValue = true;
            w0.FindPropertyRelative("motorized").boolValue = false;
            w0.FindPropertyRelative("handbrake").boolValue = false;

            SerializedProperty w1 = wheelsProp.GetArrayElementAtIndex(1);
            w1.FindPropertyRelative("collider").objectReferenceValue = rearWheel;
            w1.FindPropertyRelative("visualTransform").objectReferenceValue = rearWheelVis;
            w1.FindPropertyRelative("steerable").boolValue = false;
            w1.FindPropertyRelative("motorized").boolValue = true;
            w1.FindPropertyRelative("handbrake").boolValue = true;

            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, BikePrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void CleanAndUpgradeUrpMaterials(GameObject visuals)
        {
            foreach (Camera cam in visuals.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
            foreach (Light l in visuals.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (Collider col in visuals.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            foreach (Renderer r in visuals.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.shader != null && m.shader.name == "Standard")
                    {
                        Texture tex = m.mainTexture;
                        Color col = m.color;
                        m.shader = urpLit;
                        if (tex != null) m.SetTexture("_BaseMap", tex);
                        m.SetColor("_BaseColor", col);
                    }
                }
            }
        }

        private static void BuildGroupedWheelPivot(
            Transform visualsRoot,
            Transform leanPivot,
            Transform wheelsRoot,
            string wheelName,
            bool isFront,
            Vector3 fallbackPos,
            float spring,
            float damper,
            float fwdStiff,
            float sideStiff,
            out WheelCollider wheelCollider,
            out Transform wheelVisualPivot)
        {
            // 1. Find the main tire/wheel mesh at the front (z > 0.35) or rear (z < -0.35) with low center (y < 0.60).
            Renderer mainTire = null;
            float bestScore = -1f;
            foreach (Renderer r in visualsRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Bounds b = r.bounds;
                if (b.center.y > 0.62f) continue;
                if (isFront && b.center.z < 0.35f) continue;
                if (!isFront && b.center.z > -0.35f) continue;

                // Prefer round wheel-sized meshes (~0.45m - 0.85m diameter).
                if (b.size.y > 0.32f && b.size.z > 0.32f && b.size.x < 0.35f)
                {
                    float score = b.size.y * b.size.z;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        mainTire = r;
                    }
                }
            }

            Vector3 wheelPos = fallbackPos;
            float wheelRadius = 0.33f;
            wheelVisualPivot = null;

            if (mainTire != null)
            {
                Bounds tb = mainTire.bounds;
                wheelPos = tb.center;
                wheelRadius = Mathf.Clamp(tb.extents.y, 0.24f, 0.48f);

                GameObject pivotGo = new GameObject(wheelName + "_VisualPivot");
                pivotGo.transform.SetParent(leanPivot, false);
                pivotGo.transform.position = wheelPos;
                pivotGo.transform.rotation = Quaternion.identity;
                pivotGo.transform.localScale = Vector3.one;

                int grouped = 0;
                // Collect all tire/rim/spoke parts clustered around this axle.
                var toMove = new List<Transform>();
                foreach (Renderer r in visualsRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null) continue;
                    Vector3 c = r.bounds.center;
                    if (c.y > 0.66f) continue;
                    float distYZ = Vector2.Distance(new Vector2(c.y, c.z), new Vector2(wheelPos.y, wheelPos.z));
                    if (distYZ <= wheelRadius * 1.05f && Mathf.Abs(c.x - wheelPos.x) <= 0.25f)
                    {
                        toMove.Add(r.transform);
                    }
                }

                for (int i = 0; i < toMove.Count; i++)
                {
                    toMove[i].SetParent(pivotGo.transform, true);
                    grouped++;
                }

                wheelVisualPivot = pivotGo.transform;
                Debug.Log($"[MotorcycleSetup] Grouped {grouped} mesh(es) into {wheelName}_VisualPivot at {wheelPos} (r={wheelRadius:F2}m)");
            }

            GameObject go = new GameObject(wheelName);
            go.transform.SetParent(wheelsRoot, false);
            go.transform.localPosition = wheelPos;

            wheelCollider = go.AddComponent<WheelCollider>();
            wheelCollider.mass = 22f;
            wheelCollider.radius = wheelRadius;
            wheelCollider.wheelDampingRate = 0.06f;
            wheelCollider.suspensionDistance = 0.20f;
            wheelCollider.forceAppPointDistance = 0.08f;

            JointSpring js = wheelCollider.suspensionSpring;
            js.spring = spring;
            js.damper = damper;
            js.targetPosition = 0.5f;
            wheelCollider.suspensionSpring = js;

            WheelFrictionCurve fwd = wheelCollider.forwardFriction;
            fwd.stiffness = fwdStiff;
            wheelCollider.forwardFriction = fwd;

            WheelFrictionCurve side = wheelCollider.sidewaysFriction;
            side.stiffness = sideStiff;
            wheelCollider.sidewaysFriction = side;
        }

        private static void NormalizeMotorcycleVisuals(GameObject visuals, float targetLength)
        {
            Renderer[] renderers = visuals.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds b = ComputeCombinedBounds(renderers);
            // Flip 180° from previous orientation so headlight faces +Z forward.
            if (b.size.x > b.size.z * 1.15f)
            {
                visuals.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            }
            else
            {
                visuals.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }
            b = ComputeCombinedBounds(renderers);

            float currentLength = Mathf.Max(0.01f, b.size.z);
            float scale = targetLength / currentLength;
            visuals.transform.localScale = Vector3.one * scale;

            b = ComputeCombinedBounds(renderers);
            visuals.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }

        private static Bounds ComputeCombinedBounds(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
