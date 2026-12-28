using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 15 setup: splits the open world into 1 km x 1 km additive chunk scenes
    /// (Assets/Maps/Chunks/Chunk_XX.unity), configures WorldChunkStreamer, and applies
    /// RTX 3050 (4GB VRAM) + 8GB RAM optimization passes.
    /// </summary>
    public static class Stage15ChunkStreamingEditor
    {
        private const string MainScenePath = "Assets/Scenes/World_Development.unity";
        private const string BackupScenePath = "Assets/Scenes/World_Development_Backup_SingleScene.unity";
        private const string ChunksFolder = "Assets/Maps/Chunks";
        private const string MaterialsFolder = "Assets/Materials";
        private const string StreetlightPrefabPath = "Assets/Prefabs/Environment/Kerala_Streetlight.prefab";

        private struct ChunkItem
        {
            public GameObject Go;
            public string Category;
        }

        [MenuItem("Kozhikode/Stage 15/1. Split World into Streamed Chunk Scenes", false, 150)]
        public static void SplitWorldIntoChunkScenes()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != MainScenePath)
            {
                EditorUtility.DisplayDialog(
                    "Open World_Development First",
                    $"Please open {MainScenePath} before splitting into chunk scenes.",
                    "OK");
                return;
            }

            EnsureFolder("Assets/Maps");
            EnsureFolder(ChunksFolder);

            UpgradeStreetlightPrefabWithNode();

            Dictionary<int, List<ChunkItem>> itemsByChunk = CollectChunkItems();
            if (itemsByChunk.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "Nothing to Split",
                    "No City_Terrains, Kozhikode_Roads, Kozhikode_Buildings, or Palms found in World_Development.unity (or they are already split into chunk scenes).",
                    "OK");
                return;
            }

            // Save a single-scene backup before moving objects out of World_Development.unity.
            EditorSceneManager.SaveScene(activeScene);
            AssetDatabase.CopyAsset(MainScenePath, BackupScenePath);

            List<string> chunkScenePaths = new List<string>();
            foreach (var kvp in itemsByChunk)
            {
                int chunkId = kvp.Key;
                string chunkPath = $"{ChunksFolder}/Chunk_{chunkId:00}.unity";
                chunkScenePaths.Add(chunkPath);

                Scene chunkScene = File.Exists(chunkPath)
                    ? EditorSceneManager.OpenScene(chunkPath, OpenSceneMode.Additive)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

                Dictionary<string, Transform> categoryRoots = new Dictionary<string, Transform>();

                foreach (ChunkItem item in kvp.Value)
                {
                    if (item.Go == null) continue;
                    if (!categoryRoots.TryGetValue(item.Category, out Transform catRoot))
                    {
                        catRoot = GetOrCreateRootInScene(chunkScene, item.Category);
                        categoryRoots[item.Category] = catRoot;
                    }

                    item.Go.transform.SetParent(null, true);
                    SceneManager.MoveGameObjectToScene(item.Go, chunkScene);
                    item.Go.transform.SetParent(catRoot, true);
                }

                EditorSceneManager.SaveScene(chunkScene, chunkPath);
                EditorSceneManager.CloseScene(chunkScene, true);
            }

            RegisterChunksInBuildSettings();
            WireStreamerAndManagers();

            EditorSceneManager.SaveScene(activeScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[KozhikodeStage15] Split world into {chunkScenePaths.Count} streamed chunk scenes in {ChunksFolder} (backup saved at {BackupScenePath}). Press Play (Ctrl+P) to stream dynamically!");
        }

        [MenuItem("Kozhikode/Stage 15/2. Apply RTX 3050 & 8GB RAM Optimization Pass", false, 151)]
        public static void ApplyOptimizationPass()
        {
            QualitySettings.streamingMipmapsActive = true;
            QualitySettings.streamingMipmapsAddAllCameras = true;
            QualitySettings.streamingMipmapsMemoryBudget = 640f;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.vSyncCount = 1;
            QualitySettings.lodBias = 1.35f;

            RenderPipelineAsset activeRp = QualitySettings.renderPipeline != null
                ? QualitySettings.renderPipeline
                : GraphicsSettings.defaultRenderPipeline;

            if (activeRp != null)
            {
                SerializedObject so = new SerializedObject(activeRp);
                SerializedProperty shadowDist = so.FindProperty("m_ShadowDistance");
                if (shadowDist != null) shadowDist.floatValue = 90f;
                SerializedProperty cascades = so.FindProperty("m_ShadowCascadeCount");
                if (cascades != null) cascades.intValue = 3;
                SerializedProperty soft = so.FindProperty("m_SoftShadowQuality");
                if (soft != null) soft.intValue = 1; // Low/Fast soft shadows for 4GB VRAM.
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(activeRp);
            }

            // Enable GPU instancing across static materials.
            if (AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
                foreach (string guid in matGuids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) continue;
                    if (path.Contains("Bulb") || path.Contains("Taillight") || path.Contains("Headlight") || path.Contains("Beacon"))
                    {
                        continue;
                    }
                    if (!mat.enableInstancing)
                    {
                        mat.enableInstancing = true;
                        EditorUtility.SetDirty(mat);
                    }
                }
            }

            // Mark static buildings & shopfronts for Batching + Occlusion Culling in active scenes.
            int staticMarked = 0;
            StaticEditorFlags flags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;
            foreach (MeshRenderer mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                string name = mr.gameObject.name;
                if (name.StartsWith("Building_") || name.StartsWith("Facade"))
                {
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, flags);
                    staticMarked++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[KozhikodeStage15] Optimization pass complete: 640 MB Texture Streaming, 90m fast shadows, GPU Instancing, and {staticMarked} occlusion-ready static meshes.");
        }

        private const string EditableFolder = "Assets/Concept04/Editable/";

        private static bool IsWorldChunk(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                (path.StartsWith(ChunksFolder + "/Chunk_") || path.StartsWith(EditableFolder + "Chunk_")) &&
                int.TryParse(Path.GetFileNameWithoutExtension(path).Substring(6), out _);
        }

        // Streaming uses the scene name. Never load two asset paths for the same name.
        private static SortedDictionary<string,string> BuiltChunks()
        {
            var paths = new SortedDictionary<string,string>();
            foreach (var item in EditorBuildSettings.scenes)
            {
                if (!item.enabled || !IsWorldChunk(item.path)) continue;
                var key = Path.GetFileName(item.path);
                if (paths.TryGetValue(key, out var old) && old != item.path)
                {
                    Debug.LogError($"[Stage 15] Duplicate enabled scene {key} in Build Settings. Check {old} and {item.path}.");
                    return null;
                }
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(item.path) == null)
                {
                    Debug.LogError("[Stage 15] Could not find " + item.path);
                    return null;
                }
                paths[key] = item.path;
            }
            return paths;
        }

        // Only remove a stale twin when its enabled replacement is already loaded.
        // This never opens a scene, so unloading for Play Mode survives script reloads.
        [InitializeOnLoadMethod]
        private static void ScheduleOverlapCheck()
        {
            if (!Application.isBatchMode) EditorApplication.delayCall += RepairLoadedOverlap;
        }

        internal static void RepairLoadedOverlap()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !SceneManager.GetSceneByPath(MainScenePath).isLoaded) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RepairLoadedOverlap;
                return;
            }
            var paths = BuiltChunks();
            if (paths == null) return;
            int closed = 0;
            for (int i = SceneManager.sceneCount - 1; i >= 0; --i)
            {
                var s = SceneManager.GetSceneAt(i);
                if (!IsWorldChunk(s.path) || !paths.TryGetValue(Path.GetFileName(s.path), out var use) || use == s.path) continue;
                var preferred = SceneManager.GetSceneByPath(use);
                if (!preferred.isLoaded) continue;
                if (s.isDirty)
                {
                    Debug.LogWarning("[Stage 15] Left unsaved duplicate open: " + s.path);
                    continue;
                }
                if (s == SceneManager.GetActiveScene()) SceneManager.SetActiveScene(preferred);
                if (EditorSceneManager.CloseScene(s,true)) ++closed;
            }
            if (closed > 0) Debug.Log($"[Stage 15] Closed {closed} redundant sections. No files modified.");
        }

        [MenuItem("Kozhikode/Stage 15/3. Open All Built Chunks in Editor (for Editing)", false, 165)]
        public static void OpenAllChunksInEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var paths = BuiltChunks();
            if (paths == null || paths.Count == 0) return;
            int opened = 0, skipped = 0;
            foreach (var item in paths)
            {
                var path = item.Value;
                var other = (path.StartsWith(EditableFolder) ? ChunksFolder + "/" : EditableFolder) + item.Key;
                var old = SceneManager.GetSceneByPath(other);
                if (old.isLoaded && old.isDirty)
                {
                    Debug.LogWarning("[Stage 15] Kept unsaved section open: " + other + ". Resolve your edits before switching versions.");
                    ++skipped;
                    continue;
                }
                var scene = SceneManager.GetSceneByPath(path);
                if (!scene.isLoaded)
                {
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                    ++opened;
                }
                if (!scene.isLoaded || !old.isLoaded) continue;
                if (old == SceneManager.GetActiveScene()) SceneManager.SetActiveScene(scene);
                if (old.isDirty || !EditorSceneManager.CloseScene(old,true)) ++skipped;
            }
            Debug.Log($"[Stage 15] {paths.Count} configured sections, opened {opened}, skipped {skipped}.");
        }

        [MenuItem("Kozhikode/Stage 15/4. Unload Chunk Scenes in Editor (Before Play)", false, 166)]
        public static void UnloadChunksInEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var list = new List<Scene>();
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var s = SceneManager.GetSceneAt(i);
                if (IsWorldChunk(s.path) && s.isLoaded) list.Add(s);
            }
            // Retain Stage 15's save-on-unload behaviour, and keep edits open if a save fails.
            foreach (var s in list)
            {
                if (!s.isDirty) continue;
                if (!EditorSceneManager.SaveScene(s) || s.isDirty)
                {
                    Debug.LogError("[Stage 15] Unable to save " + s.path + ". Unload cancelled.");
                    return;
                }
            }
            var main = SceneManager.GetSceneByPath(MainScenePath);
            if (main.isLoaded && IsWorldChunk(SceneManager.GetActiveScene().path)) SceneManager.SetActiveScene(main);
            int closed = 0;
            foreach (var s in list)
                if (!s.isDirty && EditorSceneManager.CloseScene(s, true)) ++closed;
            Debug.Log($"[Stage 15] Closed {closed} of {list.Count} sections. Play Mode streams nearby sections.");
        }


        private static Dictionary<int, List<ChunkItem>> CollectChunkItems()
        {
            Dictionary<int, List<ChunkItem>> map = new Dictionary<int, List<ChunkItem>>();

            CollectGroupChildren("City_Terrains", "Terrains", map, useTerrainCenter: true);
            CollectGroupChildren("Kozhikode_Roads", "Roads", map, useBoundsCenter: true);
            CollectGroupChildren("Kozhikode_Buildings", "Buildings", map);
            CollectGroupChildren("SMStreet_Shopfronts", "Shopfronts", map);
            CollectGroupChildren("Kerala_Coconut_Palms", "Palms", map);
            CollectGroupChildren("Kozhikode_Streetlights", "Streetlights", map, addStreetlightNode: true);
            CollectGroupChildren("Kozhikode_WaterBodies", "WaterBodies", map, useBoundsCenter: true, skipWideSpan: true);

            return map;
        }

        private static void CollectGroupChildren(
            string groupName,
            string categoryName,
            Dictionary<int, List<ChunkItem>> map,
            bool useTerrainCenter = false,
            bool useBoundsCenter = false,
            bool addStreetlightNode = false,
            bool skipWideSpan = false)
        {
            GameObject group = GameObject.Find(groupName);
            if (group == null) return;

            List<Transform> children = new List<Transform>();
            for (int i = 0; i < group.transform.childCount; i++)
            {
                children.Add(group.transform.GetChild(i));
            }

            foreach (Transform child in children)
            {
                Vector3 samplePos = child.position;

                if (useTerrainCenter)
                {
                    Terrain t = child.GetComponent<Terrain>();
                    if (t != null && t.terrainData != null)
                    {
                        samplePos = child.position + new Vector3(t.terrainData.size.x * 0.5f, 0f, t.terrainData.size.z * 0.5f);
                    }
                }
                else if (useBoundsCenter)
                {
                    Renderer r = child.GetComponent<Renderer>();
                    if (r != null)
                    {
                        if (skipWideSpan && (r.bounds.size.x > 900f || r.bounds.size.z > 900f))
                        {
                            // Keep multi-chunk rivers like Kallai River in the persistent scene.
                            continue;
                        }
                        samplePos = r.bounds.center;
                    }
                }

                if (addStreetlightNode && child.GetComponent<StreetlightNode>() == null)
                {
                    child.gameObject.AddComponent<StreetlightNode>();
                }

                int chunkId = WorldGridConfig.WorldToChunkId(samplePos);
                if (chunkId == -1) continue;

                if (!map.TryGetValue(chunkId, out List<ChunkItem> list))
                {
                    list = new List<ChunkItem>();
                    map[chunkId] = list;
                }

                list.Add(new ChunkItem { Go = child.gameObject, Category = categoryName });
            }
        }

        private static void UpgradeStreetlightPrefabWithNode()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(StreetlightPrefabPath) == null) return;
            GameObject root = PrefabUtility.LoadPrefabContents(StreetlightPrefabPath);
            if (root.GetComponent<StreetlightNode>() == null)
            {
                root.AddComponent<StreetlightNode>();
                PrefabUtility.SaveAsPrefabAsset(root, StreetlightPrefabPath);
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        private static Transform GetOrCreateRootInScene(Scene scene, string rootName)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == rootName) return root.transform;
            }

            GameObject go = new GameObject(rootName);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go.transform;
        }

        private static void RegisterChunksInBuildSettings()
        {
            List<EditorBuildSettingsScene> buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            HashSet<string> existingPaths = new HashSet<string>();
            foreach (EditorBuildSettingsScene s in buildScenes) existingPaths.Add(Path.GetFileName(s.path));

            string[] files = Directory.GetFiles(ChunksFolder, "Chunk_*.unity", SearchOption.TopDirectoryOnly);
            System.Array.Sort(files);

            foreach (string file in files)
            {
                string assetPath = file.Replace('\\', '/');
                if (!existingPaths.Contains(Path.GetFileName(assetPath)))
                {
                    buildScenes.Add(new EditorBuildSettingsScene(assetPath, true));
                    existingPaths.Add(Path.GetFileName(assetPath));
                }
            }

            EditorBuildSettings.scenes = buildScenes.ToArray();
        }

        private static void WireStreamerAndManagers()
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");
            WorldChunkStreamer streamer = managers.GetComponent<WorldChunkStreamer>() ?? managers.AddComponent<WorldChunkStreamer>();

            GameObject player = GameObject.Find("Player_Kozhikode");
            SerializedObject sSo = new SerializedObject(streamer);
            if (player != null) sSo.FindProperty("playerTransform").objectReferenceValue = player.transform;
            sSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(streamer);

            // Clear stale cross-scene list on StreetlightManager; StreetlightNode now registers dynamically.
            StreetlightManager slMgr = managers.GetComponent<StreetlightManager>();
            if (slMgr != null)
            {
                SerializedObject slSo = new SerializedObject(slMgr);
                slSo.FindProperty("streetLights").ClearArray();
                slSo.ApplyModifiedProperties();
                EditorUtility.SetDirty(slMgr);
            }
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
