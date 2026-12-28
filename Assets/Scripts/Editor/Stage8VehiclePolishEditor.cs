using KozhikodeOpenWorld.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Upgrades vehicle prefabs and active scene vehicles with Headlight SpotLights,
    /// rear Taillight meshes, emissive materials, and KeralaVehiclePolish audio/lighting.
    /// </summary>
    public static class Stage8VehiclePolishEditor
    {
        private const string MaterialsFolder = "Assets/Materials";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";

        [MenuItem("Kozhikode/Stage 8/Upgrade Vehicles (Headlights, Taillights & Audio)", false, 81)]
        public static void UpgradeAllVehicles()
        {
            EnableLightEmissionKeywords();

            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/Kerala_Auto_Rickshaw.prefab", VehicleAudioProfile.AutoRickshaw,
                new Vector3(0f, 0.85f, 1.25f), new Vector3(-0.46f, 0.62f, -1.23f), new Vector3(0.46f, 0.62f, -1.23f), new Vector3(0.18f, 0.12f, 0.05f));

            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/Kozhikode_Sedan_Car.prefab", VehicleAudioProfile.Sedan,
                new Vector3(0f, 0.70f, 2.08f), new Vector3(-0.62f, 0.64f, -2.05f), new Vector3(0.62f, 0.64f, -2.05f), new Vector3(0.36f, 0.14f, 0.06f));

            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/KSRTC_Bus.prefab", VehicleAudioProfile.KsrtcBus,
                new Vector3(0f, 0.92f, 4.35f), new Vector3(-0.82f, 0.85f, -4.29f), new Vector3(0.82f, 0.85f, -4.29f), new Vector3(0.35f, 0.18f, 0.06f));

            // Also ensure scene-placed starter vehicles get upgraded if unconnected.
            KeralaVehicleController[] sceneVehicles = Object.FindObjectsByType<KeralaVehicleController>(FindObjectsSortMode.None);
            foreach (KeralaVehicleController v in sceneVehicles)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(v.gameObject)) continue;
                VehicleAudioProfile prof = v.VehicleName.Contains("Auto") ? VehicleAudioProfile.AutoRickshaw
                                         : v.VehicleName.Contains("KSRTC") ? VehicleAudioProfile.KsrtcBus
                                         : VehicleAudioProfile.Sedan;
                ApplyPolishComponents(v.gameObject, prof, new Vector3(0f, 0.8f, 1.4f),
                    new Vector3(-0.5f, 0.62f, -1.3f), new Vector3(0.5f, 0.62f, -1.3f), new Vector3(0.22f, 0.12f, 0.06f));
                EditorUtility.SetDirty(v.gameObject);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeStage8] Upgraded Auto-Rickshaw, Sedan, and KSRTC Bus with headlights, brake lights, anti-roll stability, engine RPM, and H-key horn!");
        }

        private static void UpgradeVehiclePrefab(
            string prefabPath,
            VehicleAudioProfile profile,
            Vector3 beamPos,
            Vector3 tailLPos,
            Vector3 tailRPos,
            Vector3 tailSize)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            ApplyPolishComponents(root, profile, beamPos, tailLPos, tailRPos, tailSize);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        private static void ApplyPolishComponents(
            GameObject root,
            VehicleAudioProfile profile,
            Vector3 beamPos,
            Vector3 tailLPos,
            Vector3 tailRPos,
            Vector3 tailSize)
        {
            Transform visuals = root.transform.Find("Visuals") ?? root.transform;
            Material tailMat = GetOrCreateEmissiveMat("Mat_Vehicle_Taillight", new Color(0.88f, 0.12f, 0.12f, 1f), 0.6f);

            if (visuals.Find("TaillightL") == null)
            {
                CreateTaillightMesh("TaillightL", visuals, tailLPos, tailSize, tailMat);
            }
            if (visuals.Find("TaillightR") == null)
            {
                CreateTaillightMesh("TaillightR", visuals, tailRPos, tailSize, tailMat);
            }

            Transform existingBeam = root.transform.Find("HeadlightBeam");
            Light spot;
            if (existingBeam == null)
            {
                GameObject beamGo = new GameObject("HeadlightBeam");
                beamGo.transform.SetParent(root.transform, false);
                beamGo.transform.localPosition = beamPos;
                beamGo.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
                spot = beamGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = new Color(1.0f, 0.96f, 0.85f);
                spot.range = 48f;
                spot.spotAngle = 64f;
                spot.intensity = 32f;
                spot.shadows = LightShadows.None;
                spot.enabled = false;
            }
            else
            {
                spot = existingBeam.GetComponent<Light>();
            }

            KeralaVehiclePolish polish = root.GetComponent<KeralaVehiclePolish>();
            if (polish == null)
            {
                polish = root.AddComponent<KeralaVehiclePolish>();
            }

            SerializedObject so = new SerializedObject(polish);
            so.FindProperty("audioProfile").enumValueIndex = (int)profile;
            so.FindProperty("headlightBeam").objectReferenceValue = spot;
            so.ApplyModifiedProperties();
        }

        private static void EnableLightEmissionKeywords()
        {
            Material headMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_Vehicle_Headlight.mat");
            if (headMat != null)
            {
                headMat.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(headMat);
            }

            Material tailMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_Vehicle_Taillight.mat");
            if (tailMat != null)
            {
                tailMat.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(tailMat);
            }
        }

        private static void CreateTaillightMesh(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material GetOrCreateEmissiveMat(string matName, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
