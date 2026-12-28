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
    /// Automatically builds Assets/Prefabs/Vehicles/Kozhikode_FordExplorer_SUV.prefab
    /// from Assets/Art/Vehicles/1990-ford-explorer with heavy 4WD SUV physics
    /// (4-wheel drive, long-travel suspension, higher mass &amp; body roll) and parks one at Kovoor.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage20FordExplorerSuvSetup
    {
        private const string SuvFolder = "Assets/Art/Vehicles/1990-ford-explorer";
        private const string SuvPrefabPath = "Assets/Prefabs/Vehicles/Kozhikode_FordExplorer_SUV.prefab";

        static Stage20FordExplorerSuvSetup()
        {
            EditorApplication.delayCall += EnsureFordExplorerReady;
        }

        [MenuItem("Kozhikode/Spawn 1990 Ford Explorer SUV")]
        public static void EnsureFordExplorerReady()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            // Never overwrite an existing manually tuned SUV prefab (preserves custom audio, torque, etc.).
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SuvPrefabPath);
            if (prefabAsset == null)
            {
                GameObject modelAsset = FindSuvModelAsset();
                if (modelAsset == null)
                {
                    Debug.LogWarning($"[SuvSetup] No .fbx/.obj found in {SuvFolder}. Export from Blender first.");
                    return;
                }
                prefabAsset = BuildSuvPrefab(modelAsset);
            }

            if (prefabAsset == null) return;

            foreach (KeralaVehicleController v in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (v != null && v.VehicleName.Contains("Explorer"))
                {
                    return;
                }
            }

            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            if (player == null) return;

            Vector3 spawnPos = player.transform.position + player.transform.right * -4.2f + player.transform.forward * 4.5f;
            Quaternion spawnRot = Quaternion.LookRotation(player.transform.forward, Vector3.up);
            if (Physics.Raycast(new Vector3(spawnPos.x, 120f, spawnPos.z), Vector3.down, out RaycastHit hit, 240f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos.y = hit.point.y + 0.12f;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.transform.SetPositionAndRotation(spawnPos, spawnRot);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[SuvSetup] Spawned preserved 1990 Ford Explorer 4x4 SUV.");
        }

        private static GameObject FindSuvModelAsset()
        {
            if (!AssetDatabase.IsValidFolder(SuvFolder)) return null;
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { SuvFolder });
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

        private static GameObject BuildSuvPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SuvPrefabPath) ?? "Assets/Prefabs/Vehicles");

            GameObject root = new GameObject("Kozhikode_FordExplorer_SUV");

            // Heavy SUV mass + slightly higher center of mass for authentic GTA body roll.
            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1850f;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 0.35f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider bodyCol = root.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 1.02f, 0f);
            bodyCol.size = new Vector3(1.88f, 1.28f, 4.35f);

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(root.transform, false);
            CleanAndUpgradeVisuals(visuals);
            NormalizeSuvVisuals(visuals, 4.55f);

            GameObject wheelsRoot = new GameObject("Wheels");
            wheelsRoot.transform.SetParent(root.transform, false);

            FindFourWheelRenderers(visuals.transform, out Renderer rFL, out Renderer rFR, out Renderer rRL, out Renderer rRR);

            WheelCollider fl = CreateAlignedSuvWheel(wheelsRoot.transform, "Wheel_FL", rFL, new Vector3(-0.84f, 0.42f, 1.42f), out Transform visFL);
            WheelCollider fr = CreateAlignedSuvWheel(wheelsRoot.transform, "Wheel_FR", rFR, new Vector3(0.84f, 0.42f, 1.42f), out Transform visFR);
            WheelCollider rl = CreateAlignedSuvWheel(wheelsRoot.transform, "Wheel_RL", rRL, new Vector3(-0.84f, 0.42f, -1.38f), out Transform visRL);
            WheelCollider rr = CreateAlignedSuvWheel(wheelsRoot.transform, "Wheel_RR", rRR, new Vector3(0.84f, 0.42f, -1.38f), out Transform visRR);

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.45f, 0f);

            GameObject exitLeft = new GameObject("ExitPointLeft");
            exitLeft.transform.SetParent(root.transform, false);
            exitLeft.transform.localPosition = new Vector3(-1.55f, 0.1f, 0f);

            GameObject exitRight = new GameObject("ExitPointRight");
            exitRight.transform.SetParent(root.transform, false);
            exitRight.transform.localPosition = new Vector3(1.55f, 0.1f, 0f);

            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            root.AddComponent<KeralaVehiclePolish>();

            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("vehicleName").stringValue = "1990 Ford Explorer 4x4";
            so.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            so.FindProperty("exitPointLeft").objectReferenceValue = exitLeft.transform;
            so.FindProperty("exitPointRight").objectReferenceValue = exitRight.transform;

            // Distinct 4x4 SUV physics: realistic 1990 V6 4x4 torque, plush suspension, softer anti-roll, 112 km/h top speed.
            so.FindProperty("motorTorque").floatValue = 1200f;
            so.FindProperty("brakeTorque").floatValue = 2800f;
            so.FindProperty("maxSteerAngle").floatValue = 34f;
            so.FindProperty("highSpeedSteerAngle").floatValue = 13f;
            so.FindProperty("maxSpeedKmh").floatValue = 112f;
            so.FindProperty("downforce").floatValue = 55f;
            so.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.58f, 0f);
            so.FindProperty("steerResponseSpeed").floatValue = 5.4f;
            so.FindProperty("antiRollTorque").floatValue = 2.8f;

            SerializedProperty wheelsProp = so.FindProperty("wheels");
            wheelsProp.arraySize = 4;

            BindWheel(wheelsProp.GetArrayElementAtIndex(0), fl, visFL, steerable: true, motorized: true, handbrake: false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(1), fr, visFR, steerable: true, motorized: true, handbrake: false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(2), rl, visRL, steerable: false, motorized: true, handbrake: true);
            BindWheel(wheelsProp.GetArrayElementAtIndex(3), rr, visRR, steerable: false, motorized: true, handbrake: true);

            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, SuvPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void BindWheel(SerializedProperty prop, WheelCollider wc, Transform vis, bool steerable, bool motorized, bool handbrake)
        {
            prop.FindPropertyRelative("collider").objectReferenceValue = wc;
            prop.FindPropertyRelative("visualTransform").objectReferenceValue = vis;
            prop.FindPropertyRelative("steerable").boolValue = steerable;
            prop.FindPropertyRelative("motorized").boolValue = motorized;
            prop.FindPropertyRelative("handbrake").boolValue = handbrake;
        }

        private static Renderer BakeSkinnedWheelToStatic(SkinnedMeshRenderer skm, string wheelName, Transform pivotParent, Vector3 worldCenter)
        {
            const string meshDir = "Assets/Prefabs/Vehicles/FordExplorerMeshes";
            Directory.CreateDirectory(meshDir);
            string meshPath = $"{meshDir}/{wheelName}.asset";

            // Bake at current world lossyScale so the tire keeps its exact 1:1 visual size.
            Mesh baked = new Mesh();
            skm.BakeMesh(baked, true);
            baked.name = wheelName + "_BakedMesh";
            baked.RecalculateBounds();

            // Center vertices in local space so the tire spins around (0,0,0) of pivotParent.
            Vector3 localCenter = baked.bounds.center;
            Vector3[] verts = baked.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] -= localCenter;
            }
            baked.vertices = verts;
            baked.RecalculateBounds();

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(baked, meshPath);
            Mesh savedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);

            Quaternion worldRot = skm.transform.rotation;
            GameObject go = skm.gameObject;
            Material[] mats = skm.sharedMaterials;
            Object.DestroyImmediate(skm);

            go.transform.SetParent(pivotParent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = worldRot;
            go.transform.localScale = Vector3.one;

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = savedMesh;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            return mr;
        }

        private static WheelCollider CreateAlignedSuvWheel(
            Transform wheelsRoot,
            string name,
            Renderer wheelRenderer,
            Vector3 fallbackPos,
            out Transform centeredPivot)
        {
            Vector3 wheelPos = fallbackPos;
            float wheelRadius = 0.40f;
            centeredPivot = null;

            if (wheelRenderer != null)
            {
                Bounds wb = wheelRenderer.bounds;
                wheelPos = wb.center;
                wheelRadius = Mathf.Clamp(wb.extents.y, 0.28f, 0.55f);

                // Wrap the wheel mesh in a pivot under root (scale 1,1,1) centered at the tire center.
                GameObject pivotGo = new GameObject(name + "_VisualPivot");
                pivotGo.transform.SetParent(wheelsRoot.parent, false);
                pivotGo.transform.position = wheelPos;
                pivotGo.transform.rotation = Quaternion.identity;
                pivotGo.transform.localScale = Vector3.one;

                if (wheelRenderer is SkinnedMeshRenderer skm)
                {
                    wheelRenderer = BakeSkinnedWheelToStatic(skm, name, pivotGo.transform, wheelPos);
                }
                else
                {
                    wheelRenderer.transform.SetParent(pivotGo.transform, true);
                }

                centeredPivot = pivotGo.transform;
            }

            GameObject go = new GameObject(name);
            go.transform.SetParent(wheelsRoot, false);
            go.transform.localPosition = wheelPos;

            WheelCollider wc = go.AddComponent<WheelCollider>();
            wc.mass = 32f;
            wc.radius = wheelRadius;
            wc.wheelDampingRate = 0.25f;
            wc.suspensionDistance = 0.24f;
            wc.forceAppPointDistance = 0.08f;

            JointSpring js = wc.suspensionSpring;
            js.spring = 32000f;
            js.damper = 4600f;
            js.targetPosition = 0.5f;
            wc.suspensionSpring = js;

            WheelFrictionCurve fwd = wc.forwardFriction;
            fwd.stiffness = 1.38f;
            wc.forwardFriction = fwd;

            WheelFrictionCurve side = wc.sidewaysFriction;
            side.stiffness = 1.28f;
            wc.sidewaysFriction = side;

            return wc;
        }

        private static void CleanAndUpgradeVisuals(GameObject visuals)
        {
            // Strip any accidental Blender Camera/Light/Icosphere/glTF_not_exported objects or colliders inside the FBX.
            foreach (Camera cam in visuals.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
            foreach (Light l in visuals.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (Collider col in visuals.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            foreach (Transform t in visuals.GetComponentsInChildren<Transform>(true))
            {
                if (t == null || t == visuals.transform) continue;
                string low = t.name.ToLowerInvariant();
                if (low.Contains("icosphere") || low.Contains("gltf_not_exported"))
                {
                    Object.DestroyImmediate(t.gameObject);
                }
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            foreach (Renderer r in visuals.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string objLow = r.gameObject.name.ToLowerInvariant();
                Material[] mats = r.sharedMaterials;
                bool changed = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) continue;

                    if (m.shader != null && m.shader.name == "Standard")
                    {
                        Texture tex = m.mainTexture;
                        Color col = m.color;
                        m.shader = urpLit;
                        if (tex != null) m.SetTexture("_BaseMap", tex);
                        m.SetColor("_BaseColor", col);
                    }

                    // If untextured white clay, apply saved URP materials (Forest Green body, dark tires, tinted glass).
                    bool hasTex = m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null;
                    if (!hasTex && m.HasProperty("_BaseColor"))
                    {
                        Color cur = m.GetColor("_BaseColor");
                        if (cur.r > 0.88f && cur.g > 0.88f && cur.b > 0.88f)
                        {
                            if (objLow.Contains("wheel") || objLow.Contains("tire"))
                            {
                                mats[i] = GetOrCreateSavedMat(urpLit, "FordExplorer_Tire", new Color(0.14f, 0.15f, 0.16f), 0.28f, 0.1f);
                            }
                            else if (objLow.Contains("glass") || objLow.Contains("window"))
                            {
                                mats[i] = GetOrCreateSavedMat(urpLit, "FordExplorer_Glass", new Color(0.10f, 0.16f, 0.22f), 0.85f, 0.1f);
                            }
                            else
                            {
                                mats[i] = GetOrCreateSavedMat(urpLit, "FordExplorer_Body", new Color(0.12f, 0.30f, 0.20f), 0.62f, 0.25f);
                            }
                            changed = true;
                        }
                    }
                }

                if (changed) r.sharedMaterials = mats;
            }
        }

        private static Material GetOrCreateSavedMat(Shader shader, string matName, Color color, float smoothness, float metallic)
        {
            const string dir = "Assets/Materials/ImportedVehicles";
            Directory.CreateDirectory(dir);
            string path = $"{dir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                mat.SetFloat("_Metallic", metallic);
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private static void NormalizeSuvVisuals(GameObject visuals, float targetLength)
        {
            Renderer[] renderers = visuals.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds b = ComputeCombinedBounds(renderers);
            if (b.size.x > b.size.z * 1.15f)
            {
                visuals.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                b = ComputeCombinedBounds(renderers);
            }

            float scale = targetLength / Mathf.Max(0.01f, b.size.z);
            visuals.transform.localScale = Vector3.one * scale;

            b = ComputeCombinedBounds(renderers);
            visuals.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);
        }

        private static void FindFourWheelRenderers(Transform visualsRoot, out Renderer fl, out Renderer fr, out Renderer rl, out Renderer rr)
        {
            fl = fr = rl = rr = null;
            var candidates = new List<Renderer>();
            foreach (Renderer r in visualsRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre") || n.Contains("rim"))
                {
                    candidates.Add(r);
                }
            }

            foreach (Renderer r in candidates)
            {
                Vector3 c = r.bounds.center;
                if (c.z >= 0f && c.x < 0f && fl == null) fl = r;
                else if (c.z >= 0f && c.x >= 0f && fr == null) fr = r;
                else if (c.z < 0f && c.x < 0f && rl == null) rl = r;
                else if (c.z < 0f && c.x >= 0f && rr == null) rr = r;
            }
        }

        private static Bounds ComputeCombinedBounds(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
