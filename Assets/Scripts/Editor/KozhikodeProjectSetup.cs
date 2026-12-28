using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 2 setup utilities for Kozhikode Open World (Unity 6.7 URP).
    /// </summary>
    public static class KozhikodeProjectSetup
    {
        private const string MainScenePath = "Assets/Scenes/World_Development.unity";

        private static readonly string[] PlannedFolders =
        {
            "Assets/Art",
            "Assets/Art/Buildings",
            "Assets/Art/Vehicles",
            "Assets/Art/Characters",
            "Assets/Art/Vegetation",
            "Assets/Art/Roads",
            "Assets/Environment",
            "Assets/Environment/Terrain",
            "Assets/Environment/Water",
            "Assets/Environment/Lighting",
            "Assets/Maps",
            "Assets/Maps/RawData",
            "Assets/Maps/ProcessedData",
            "Assets/Maps/Chunks",
            "Assets/Materials",
            "Assets/Prefabs",
            "Assets/Scenes",
            "Assets/Scripts",
            "Assets/Scripts/World",
            "Assets/Scripts/Player",
            "Assets/Scripts/Vehicles",
            "Assets/Scripts/NPC",
            "Assets/Scripts/Managers",
            "Assets/Scripts/Editor",
            "Assets/Audio",
            "Assets/UI"
        };

        [MenuItem("Kozhikode/Stage 2/Run Full Stage 2 Setup", false, 1)]
        public static void RunFullStage2Setup()
        {
            CreateProjectFolders();
            CreateWorldDevelopmentScene();
            ApplyRtx3050Preset();
            Debug.Log("[KozhikodeOpenWorld] Stage 2 setup complete: folders, World_Development.unity, and RTX 3050 preset applied.");
        }

        [MenuItem("Kozhikode/Stage 2/1. Create Planned Folders", false, 20)]
        public static void CreateProjectFolders()
        {
            int created = 0;
            foreach (string folderPath in PlannedFolders)
            {
                if (AssetDatabase.IsValidFolder(folderPath))
                {
                    continue;
                }

                int lastSlash = folderPath.LastIndexOf('/');
                string parent = folderPath.Substring(0, lastSlash);
                string folderName = folderPath.Substring(lastSlash + 1);
                EnsureParentFolder(parent);
                AssetDatabase.CreateFolder(parent, folderName);
                created++;
            }

            AssetDatabase.Refresh();
            Debug.Log($"[KozhikodeOpenWorld] Folder check complete. Created {created} new folder(s).");
        }

        [MenuItem("Kozhikode/Stage 2/2. Create World_Development Scene", false, 21)]
        public static void CreateWorldDevelopmentScene()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            {
                AssetDatabase.CreateFolder("Assets", "Scenes");
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MainScenePath) != null)
            {
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                Debug.Log($"[KozhikodeOpenWorld] Opened existing scene: {MainScenePath}");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            CreateEmptyGroup("--- WORLD ---");
            CreateEmptyGroup("--- ENVIRONMENT ---");
            CreateEmptyGroup("--- MANAGERS ---");

            bool saved = EditorSceneManager.SaveScene(scene, MainScenePath);
            if (!saved)
            {
                Debug.LogError($"[KozhikodeOpenWorld] Failed to save scene at {MainScenePath}");
                return;
            }

            AddSceneToBuildSettings(MainScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"[KozhikodeOpenWorld] Created and opened {MainScenePath}");
        }

        [MenuItem("Kozhikode/Stage 2/3. Apply RTX 3050 Optimization Preset", false, 22)]
        public static void ApplyRtx3050Preset()
        {
            // Enable mipmap streaming and cap VSync to avoid unnecessary laptop GPU heat/VRAM spikes.
            QualitySettings.streamingMipmapsActive = true;
            QualitySettings.streamingMipmapsAddAllCameras = true;
            QualitySettings.streamingMipmapsMemoryBudget = 768f;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.vSyncCount = 1;
            QualitySettings.lodBias = 1.5f;

            RenderPipelineAsset activeRp = QualitySettings.renderPipeline != null
                ? QualitySettings.renderPipeline
                : GraphicsSettings.defaultRenderPipeline;

            if (activeRp != null)
            {
                SerializedObject so = new SerializedObject(activeRp);
                SetFloatIfPresent(so, "m_ShadowDistance", 100f);
                SetIntIfPresent(so, "m_ShadowCascadeCount", 3);
                SetIntIfPresent(so, "m_MainLightShadowmapResolution", 2048);
                SetIntIfPresent(so, "m_AdditionalLightsShadowmapResolution", 1024);
                SetIntIfPresent(so, "m_SoftShadowQuality", 2); // Medium
                SetIntIfPresent(so, "m_MSAA", 1); // Disabled
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(activeRp);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeOpenWorld] Applied RTX 3050 (4GB VRAM) & 8GB RAM optimization preset.");
        }

        private static void EnsureParentFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            int lastSlash = path.LastIndexOf('/');
            if (lastSlash <= 0)
            {
                return;
            }

            string grandParent = path.Substring(0, lastSlash);
            string name = path.Substring(lastSlash + 1);
            EnsureParentFolder(grandParent);
            AssetDatabase.CreateFolder(grandParent, name);
        }

        private static void CreateEmptyGroup(string groupName)
        {
            if (GameObject.Find(groupName) == null)
            {
                new GameObject(groupName);
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (EditorBuildSettingsScene existing in scenes)
            {
                if (existing.path == scenePath)
                {
                    return;
                }
            }

            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void SetFloatIfPresent(SerializedObject so, string propertyName, float value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null && prop.propertyType == SerializedPropertyType.Float)
            {
                prop.floatValue = value;
            }
        }

        private static void SetIntIfPresent(SerializedObject so, string propertyName, int value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null && prop.propertyType == SerializedPropertyType.Integer)
            {
                prop.intValue = value;
            }
        }
    }
}
