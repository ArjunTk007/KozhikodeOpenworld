using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 6 & 7 setup: spawns a prototype third-person player character on SM Street / Mananchira
    /// and configures Main Camera with the GTA-style orbit camera controller.
    /// </summary>
    public static class Stage6PlayerSetupEditor
    {
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Stage 6/Spawn Third-Person Player & GTA Camera", false, 60)]
        public static void SpawnPlayerAndCamera()
        {
            EnsureMaterialsFolder();

            GameObject existingPlayer = GameObject.Find("Player_Kozhikode");
            if (existingPlayer != null)
            {
                Object.DestroyImmediate(existingPlayer);
            }

            // Spawn right at Mananchira / SM Street intersection (11.2535 N, 75.7798 E).
            Vector3 spawnPos = KozhikodeGeoReference.LatLonToUnity(11.2535, 75.7798);
            spawnPos.y = FindSpawnGroundY(spawnPos);

            GameObject playerGo = new GameObject("Player_Kozhikode");
            playerGo.tag = "Player";
            playerGo.transform.position = spawnPos;
            playerGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // Facing south down SM Street.

            CharacterController cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 45f;

            BuildPrototypeCharacterVisuals(playerGo.transform);

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(playerGo.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.45f, 0f);

            ThirdPersonPlayerController controller = playerGo.AddComponent<ThirdPersonPlayerController>();

            Camera mainCam = SetupMainCamera(camTarget.transform, playerGo.transform);
            SetupDebugHud(controller);

            if (mainCam != null)
            {
                SerializedObject so = new SerializedObject(controller);
                SerializedProperty camProp = so.FindProperty("cameraTransform");
                if (camProp != null)
                {
                    camProp.objectReferenceValue = mainCam.transform;
                    so.ApplyModifiedProperties();
                }
            }

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(
                    spawnPos + Vector3.up * 1.2f,
                    Quaternion.Euler(20f, 160f, 0f),
                    12f);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = playerGo;
            Debug.Log($"[KozhikodeStage6] Spawned Player_Kozhikode at {spawnPos} (Mananchira / SM Street). Press Play (Ctrl+P) to walk & explore!");
        }

        private static void BuildPrototypeCharacterVisuals(Transform root)
        {
            Material shirtMat = GetOrCreateMat("Mat_Player_Shirt", new Color(0.16f, 0.44f, 0.68f, 1f));
            Material munduMat = GetOrCreateMat("Mat_Player_Mundu", new Color(0.93f, 0.92f, 0.87f, 1f));
            Material skinMat = GetOrCreateMat("Mat_Player_Skin", new Color(0.55f, 0.37f, 0.27f, 1f));
            Material hairMat = GetOrCreateMat("Mat_Player_Hair", new Color(0.08f, 0.08f, 0.09f, 1f));

            // Lower body (white mundu / trousers).
            CreatePart("LowerBody", PrimitiveType.Cylinder, root, new Vector3(0f, 0.46f, 0f), new Vector3(0.42f, 0.46f, 0.32f), munduMat);
            // Torso (blue shirt).
            CreatePart("Torso", PrimitiveType.Capsule, root, new Vector3(0f, 1.12f, 0f), new Vector3(0.46f, 0.38f, 0.28f), shirtMat);
            // Head.
            CreatePart("Head", PrimitiveType.Sphere, root, new Vector3(0f, 1.62f, 0f), new Vector3(0.28f, 0.30f, 0.28f), skinMat);
            // Hair / sunglasses visor so forward facing direction is obvious.
            CreatePart("Hair", PrimitiveType.Sphere, root, new Vector3(0f, 1.68f, -0.02f), new Vector3(0.29f, 0.20f, 0.29f), hairMat);
            CreatePart("Sunglasses", PrimitiveType.Cube, root, new Vector3(0f, 1.63f, 0.13f), new Vector3(0.18f, 0.05f, 0.04f), hairMat);
        }

        private static void CreatePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;

            Collider col = part.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }

            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Camera SetupMainCamera(Transform camTarget, Transform playerRoot)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                mainCam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            mainCam.farClipPlane = 2500f;
            mainCam.transform.position = camTarget.position + new Vector3(0f, 1.5f, 4.5f);
            mainCam.transform.LookAt(camTarget);

            ThirdPersonCameraController orbitCam = mainCam.GetComponent<ThirdPersonCameraController>();
            if (orbitCam == null)
            {
                orbitCam = mainCam.gameObject.AddComponent<ThirdPersonCameraController>();
            }
            orbitCam.SetTargets(camTarget, playerRoot);
            SerializedObject camSo = new SerializedObject(orbitCam);
            camSo.FindProperty("target").objectReferenceValue = camTarget;
            camSo.FindProperty("playerRoot").objectReferenceValue = playerRoot;
            camSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(orbitCam);
            return mainCam;
        }

        private static void SetupDebugHud(ThirdPersonPlayerController controller)
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");
            PlayerDebugHUD hud = managers.GetComponent<PlayerDebugHUD>();
            if (hud == null)
            {
                hud = managers.AddComponent<PlayerDebugHUD>();
            }
            hud.SetPlayer(controller);
            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("player").objectReferenceValue = controller;
            hudSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(hud);
        }

        private static float FindSpawnGroundY(Vector3 pos)
        {
            Vector3 rayOrigin = new Vector3(pos.x, 120f, pos.z);
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 250f))
            {
                return hit.point.y + 0.05f;
            }

            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (pos.x >= tPos.x && pos.x <= tPos.x + size.x &&
                    pos.z >= tPos.z && pos.z <= tPos.z + size.z)
                {
                    return terrain.SampleHeight(pos) + tPos.y + 0.05f;
                }
            }

            return 4.5f;
        }

        private static Material GetOrCreateMat(string matName, Color color)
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
            mat.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureMaterialsFolder()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }
        }
    }
}
