using System;
using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Bulk-replaces old procedural Kerala_Coconut_Palm instances across World_Development.unity
    /// and all Assets/Maps/Chunks/Chunk_XX.unity scenes with one or more new coconut tree prefabs
    /// (preserving ground placement, randomization, RTX 3050 GPU instancing, and trunk collision).
    /// </summary>
    public class Stage23CoconutTreeReplacer : EditorWindow
    {
        private const string OldPalmPrefabPath = "Assets/Prefabs/Environment/Kerala_Coconut_Palm.prefab";
        private const string MainScenePath = "Assets/Scenes/World_Development.unity";
        private const string ChunksFolder = "Assets/Maps/Chunks";

        [Header("New Coconut Tree Prefabs (1 or more variants)")]
        [SerializeField] private List<GameObject> newCoconutPrefabs = new List<GameObject>();

        [Header("Placement & Scale")]
        [SerializeField] private bool alignTrunkBaseToGround = true;
        [SerializeField] private bool normalizeHeight = false;
        [SerializeField, Min(1f)] private float targetHeightMeters = 9.5f;
        [SerializeField] private Vector2 randomScaleRange = new Vector2(0.88f, 1.18f);
        [SerializeField, Range(0f, 10f)] private float maxRandomTiltDegrees = 4f;
        [SerializeField] private bool snapDownToGround = false;

        [Header("Physics & RTX 3050 Optimization")]
        [SerializeField] private bool addTrunkColliderIfMissing = true;
        [SerializeField] private bool enableGpuInstancingOnMaterials = true;
        [SerializeField] private bool markOccludeeStatic = false;

        private SerializedObject _so;
        private SerializedProperty _prefabsProp;
        private Vector2 _scroll;
        private readonly List<float> _measuredHeights = new List<float>();

        private struct PrefabMetrics
        {
            public GameObject Prefab;
            public Vector3 BaseLocalScale;
            public float MinY;
            public float Height;
            public bool HasAnyCollider;
        }

        [MenuItem("Kozhikode/Atmosphere/Replace Old Coconut Trees...", false, 126)]
        public static void OpenWindow()
        {
            Stage23CoconutTreeReplacer win = GetWindow<Stage23CoconutTreeReplacer>("Coconut Tree Replacer");
            win.minSize = new Vector2(450f, 480f);
            win.AutoDetectNewTreePrefabs();
            win.Show();
        }

        private void OnEnable()
        {
            _so = new SerializedObject(this);
            _prefabsProp = _so.FindProperty("newCoconutPrefabs");
            if (newCoconutPrefabs.Count == 0)
            {
                AutoDetectNewTreePrefabs();
            }
            else
            {
                RefreshMeasuredHeights();
            }
        }

        private void OnGUI()
        {
            if (_so == null) _so = new SerializedObject(this);
            _so.Update();

            EditorGUILayout.Space(6);
            EditorGUILayout.HelpBox(
                "Replaces all old procedural Kerala_Coconut_Palm instances across World_Development.unity " +
                "and every Chunk_XX.unity scene with your new coconut tree prefab(s), keeping positions and natural variation.",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Auto-Find Coconut / Palm Prefabs in Project", GUILayout.Height(26)))
            {
                AutoDetectNewTreePrefabs();
            }
            if (GUILayout.Button("Clear List", GUILayout.Width(90), GUILayout.Height(26)))
            {
                newCoconutPrefabs.Clear();
                _measuredHeights.Clear();
                _so.Update();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(4);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.PropertyField(_prefabsProp, new GUIContent("New Coconut Prefabs"), includeChildren: true);

            if (newCoconutPrefabs.Count > 0)
            {
                if (_measuredHeights.Count != newCoconutPrefabs.Count)
                {
                    RefreshMeasuredHeights();
                }

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Detected Prefab Heights (before scaling):", EditorStyles.boldLabel);
                for (int i = 0; i < newCoconutPrefabs.Count; i++)
                {
                    GameObject p = newCoconutPrefabs[i];
                    if (p == null) continue;
                    float h = i < _measuredHeights.Count ? _measuredHeights[i] : 0f;
                    string status = h <= 0.01f ? "No Renderer bounds"
                                  : (h < 3f || h > 25f) ? $"{h:F2} m  (Consider enabling Normalize Height)"
                                  : $"{h:F2} m  (Good real-world palm scale)";
                    EditorGUILayout.LabelField($"• {p.name}", status);
                }
                EditorGUILayout.EndVertical();
            }
            else
            {
                EditorGUILayout.HelpBox(
                    "No new coconut/palm prefabs auto-detected yet. Drag your new prefab(s) into 'New Coconut Prefabs' above.",
                    MessageType.Warning);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Placement & Scale", EditorStyles.boldLabel);
            alignTrunkBaseToGround = EditorGUILayout.Toggle("Align Trunk Base to Ground", alignTrunkBaseToGround);
            normalizeHeight = EditorGUILayout.Toggle("Normalize Height (Meters)", normalizeHeight);
            if (normalizeHeight)
            {
                EditorGUI.indentLevel++;
                targetHeightMeters = EditorGUILayout.FloatField("Target Height (m)", Mathf.Max(1f, targetHeightMeters));
                EditorGUI.indentLevel--;
            }
            randomScaleRange = EditorGUILayout.Vector2Field("Random Scale Range (Min, Max)", randomScaleRange);
            randomScaleRange.x = Mathf.Max(0.1f, randomScaleRange.x);
            randomScaleRange.y = Mathf.Max(randomScaleRange.x, randomScaleRange.y);
            maxRandomTiltDegrees = EditorGUILayout.Slider("Max Random Tilt (deg)", maxRandomTiltDegrees, 0f, 10f);
            snapDownToGround = EditorGUILayout.Toggle("Re-Snap Y Down to Terrain/Ground", snapDownToGround);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Physics & Optimization", EditorStyles.boldLabel);
            addTrunkColliderIfMissing = EditorGUILayout.Toggle("Add Trunk CapsuleCollider If Missing", addTrunkColliderIfMissing);
            enableGpuInstancingOnMaterials = EditorGUILayout.Toggle("Enable GPU Instancing on Materials", enableGpuInstancingOnMaterials);
            markOccludeeStatic = EditorGUILayout.Toggle("Mark Occludee Static (Keep GPU Instancing)", markOccludeeStatic);

            EditorGUILayout.EndScrollView();

            _so.ApplyModifiedProperties();

            EditorGUILayout.Space(8);
            GUI.enabled = HasValidNewPrefabs() && !EditorApplication.isPlayingOrWillChangePlaymode;
            if (GUILayout.Button("Replace All Old Trees (World + All Chunks)", GUILayout.Height(36)))
            {
                ReplaceAllOldTrees();
            }
            GUI.enabled = true;
            EditorGUILayout.Space(6);
        }

        private bool HasValidNewPrefabs()
        {
            for (int i = 0; i < newCoconutPrefabs.Count; i++)
            {
                if (newCoconutPrefabs[i] != null) return true;
            }
            return false;
        }

        private void AutoDetectNewTreePrefabs()
        {
            newCoconutPrefabs.Clear();
            string oldFullPath = OldPalmPrefabPath.ToLowerInvariant();
            var seen = new HashSet<string>();

            // 1) Look for prefabs across Assets/ matching coconut/palm/tree (excluding the old procedural palm).
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab");
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                if (string.IsNullOrEmpty(path)) continue;
                string lower = path.ToLowerInvariant();
                if (lower == oldFullPath) continue;
                if (lower.Contains("/easyroads3d/") || lower.Contains("/tutorialinfo/")) continue;

                bool matchesName = lower.Contains("coconut") || lower.Contains("palm") || lower.Contains("theng")
                                || (lower.Contains("/vegetation/") && (lower.Contains("tree") || lower.Contains("palm")));
                if (!matchesName) continue;

                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset != null && asset.GetComponentInChildren<Renderer>(true) != null && seen.Add(path))
                {
                    newCoconutPrefabs.Add(asset);
                }
            }

            // 2) Fallback: if no .prefab found, look for imported model assets in Assets/Art/Vegetation.
            if (newCoconutPrefabs.Count == 0 && AssetDatabase.IsValidFolder("Assets/Art/Vegetation"))
            {
                string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Vegetation" });
                for (int i = 0; i < modelGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                    if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (asset != null && asset.GetComponentInChildren<Renderer>(true) != null)
                    {
                        newCoconutPrefabs.Add(asset);
                    }
                }
            }

            if (_so != null) _so.Update();
            RefreshMeasuredHeights();
        }

        private void RefreshMeasuredHeights()
        {
            _measuredHeights.Clear();
            for (int i = 0; i < newCoconutPrefabs.Count; i++)
            {
                GameObject p = newCoconutPrefabs[i];
                if (p == null)
                {
                    _measuredHeights.Add(0f);
                    continue;
                }
                PrefabMetrics m = MeasurePrefab(p);
                _measuredHeights.Add(m.Height);
            }
        }

        private void ReplaceAllOldTrees()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("Exit Play Mode", "Please stop Play mode before replacing scene trees.", "OK");
                return;
            }

            var metricsList = new List<PrefabMetrics>();
            var newAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < newCoconutPrefabs.Count; i++)
            {
                GameObject p = newCoconutPrefabs[i];
                if (p == null) continue;
                string assetPath = AssetDatabase.GetAssetPath(p);
                if (string.Equals(assetPath, OldPalmPrefabPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                newAssetPaths.Add(assetPath);
                if (enableGpuInstancingOnMaterials)
                {
                    EnableInstancingForPrefabMaterials(p);
                }
                metricsList.Add(MeasurePrefab(p));
            }

            if (metricsList.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    "No New Prefabs Selected",
                    "Please add at least one new coconut tree prefab (other than the old Kerala_Coconut_Palm.prefab).",
                    "OK");
                return;
            }

            GameObject oldPalmAsset = AssetDatabase.LoadAssetAtPath<GameObject>(OldPalmPrefabPath);

            var scenePaths = new List<string>();
            if (File.Exists(Path.GetFullPath(MainScenePath)))
            {
                scenePaths.Add(MainScenePath);
            }

            if (Directory.Exists(ChunksFolder))
            {
                string[] chunkFiles = Directory.GetFiles(ChunksFolder, "Chunk_*.unity", SearchOption.TopDirectoryOnly);
                Array.Sort(chunkFiles);
                for (int i = 0; i < chunkFiles.Length; i++)
                {
                    scenePaths.Add(chunkFiles[i].Replace('\\', '/'));
                }
            }

            int totalReplaced = 0;
            int scenesModified = 0;

            try
            {
                for (int i = 0; i < scenePaths.Count; i++)
                {
                    string scenePath = scenePaths[i];
                    EditorUtility.DisplayProgressBar(
                        "Replacing Old Coconut Trees",
                        $"Scanning {Path.GetFileName(scenePath)} ({i + 1}/{scenePaths.Count})...",
                        (i + 1) / (float)Mathf.Max(1, scenePaths.Count));

                    Scene existing = SceneManager.GetSceneByPath(scenePath);
                    bool wasLoaded = existing.isLoaded;
                    Scene scene = wasLoaded
                        ? existing
                        : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);

                    int replacedInScene = ReplaceTreesInScene(scene, oldPalmAsset, newAssetPaths, metricsList);
                    if (replacedInScene > 0)
                    {
                        totalReplaced += replacedInScene;
                        scenesModified++;
                        EditorSceneManager.MarkSceneDirty(scene);
                        EditorSceneManager.SaveScene(scene);
                    }

                    if (!wasLoaded)
                    {
                        EditorSceneManager.CloseScene(scene, true);
                    }
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log($"[CoconutTreeReplacer] Replaced {totalReplaced} old tree(s) across {scenesModified} scene(s) using {metricsList.Count} new prefab variant(s).");
            EditorUtility.DisplayDialog(
                "Coconut Trees Replaced",
                $"Replaced {totalReplaced} old tree(s) across {scenesModified} scene(s) using {metricsList.Count} new prefab variant(s).",
                "OK");
        }

        private int ReplaceTreesInScene(
            Scene scene,
            GameObject oldPalmAsset,
            HashSet<string> newAssetPaths,
            List<PrefabMetrics> metricsList)
        {
            if (!scene.IsValid() || !scene.isLoaded) return 0;

            var oldTrees = new List<GameObject>();
            GameObject[] roots = scene.GetRootGameObjects();

            for (int r = 0; r < roots.Length; r++)
            {
                CollectOldTreesRecursive(roots[r].transform, oldPalmAsset, newAssetPaths, oldTrees);
            }

            if (oldTrees.Count == 0) return 0;

            Terrain[] sceneTerrains = FindTerrainsInScene(roots);
            int replaced = 0;

            for (int i = 0; i < oldTrees.Count; i++)
            {
                GameObject oldGo = oldTrees[i];
                if (oldGo == null) continue;

                Transform parent = oldGo.transform.parent;
                int siblingIndex = oldGo.transform.GetSiblingIndex();
                Vector3 pos = oldGo.transform.position;
                Vector3 oldEuler = oldGo.transform.rotation.eulerAngles;

                // Deterministic seed from world position so variant & scale stay stable.
                int seed = Mathf.RoundToInt(pos.x * 13f) ^ Mathf.RoundToInt(pos.z * 31f) ^ (i * 197);
                Random.State prevState = Random.state;
                Random.InitState(seed);

                PrefabMetrics chosen = metricsList[Random.Range(0, metricsList.Count)];
                float randScale = Random.Range(randomScaleRange.x, randomScaleRange.y);
                float tiltX = maxRandomTiltDegrees > 0.01f ? Random.Range(-maxRandomTiltDegrees, maxRandomTiltDegrees) : 0f;
                float tiltZ = maxRandomTiltDegrees > 0.01f ? Random.Range(-maxRandomTiltDegrees, maxRandomTiltDegrees) : 0f;
                float yaw = oldEuler.y;

                Random.state = prevState;

                float baseScale = 1f;
                if (normalizeHeight && chosen.Height > 0.05f)
                {
                    baseScale = targetHeightMeters / chosen.Height;
                }
                float finalScale = baseScale * randScale;

                if (snapDownToGround)
                {
                    pos.y = SampleSceneGroundY(pos, sceneTerrains, pos.y);
                }

                if (alignTrunkBaseToGround)
                {
                    pos.y -= chosen.MinY * finalScale;
                }

                GameObject newGo = (GameObject)PrefabUtility.InstantiatePrefab(chosen.Prefab, scene);
                if (newGo == null) continue;

                if (parent != null)
                {
                    newGo.transform.SetParent(parent, false);
                    newGo.transform.SetSiblingIndex(siblingIndex);
                }

                newGo.transform.position = pos;
                newGo.transform.rotation = Quaternion.Euler(tiltX, yaw, tiltZ);
                newGo.transform.localScale = chosen.BaseLocalScale * finalScale;

                if (addTrunkColliderIfMissing && !chosen.HasAnyCollider && newGo.GetComponentInChildren<Collider>(true) == null)
                {
                    CapsuleCollider col = newGo.AddComponent<CapsuleCollider>();
                    float scaleY = Mathf.Max(0.001f, Mathf.Abs(chosen.BaseLocalScale.y));
                    float scaleXZ = Mathf.Max(0.001f, Mathf.Abs(chosen.BaseLocalScale.x));
                    float h = Mathf.Max(4f, chosen.Height > 0.5f ? chosen.Height : 9f);
                    col.center = new Vector3(0f, (chosen.MinY + h * 0.45f) / scaleY, 0f);
                    col.radius = 0.24f / scaleXZ;
                    col.height = (h * 0.9f) / scaleY;
                }

                if (markOccludeeStatic)
                {
                    MarkStaticRecursive(newGo, StaticEditorFlags.OccludeeStatic);
                }

                Object.DestroyImmediate(oldGo);
                replaced++;
            }

            return replaced;
        }

        private static void CollectOldTreesRecursive(
            Transform t,
            GameObject oldPalmAsset,
            HashSet<string> newAssetPaths,
            List<GameObject> results)
        {
            if (t == null) return;

            GameObject go = t.gameObject;
            GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(go);
            string srcPath = src != null ? AssetDatabase.GetAssetPath(src) : string.Empty;

            if (!string.IsNullOrEmpty(srcPath) && newAssetPaths.Contains(srcPath))
            {
                return;
            }

            bool isOldPalmPrefab = (oldPalmAsset != null && src == oldPalmAsset)
                                || string.Equals(srcPath, OldPalmPrefabPath, StringComparison.OrdinalIgnoreCase);

            bool isChildUnderPalmsGroup = t.parent != null
                && (t.parent.name == "Palms" || t.parent.name == "Kerala_Coconut_Palms")
                && go.name.StartsWith("Kerala_Coconut_Palm", StringComparison.OrdinalIgnoreCase);

            if (isOldPalmPrefab || isChildUnderPalmsGroup)
            {
                results.Add(go);
                return;
            }

            for (int i = 0; i < t.childCount; i++)
            {
                CollectOldTreesRecursive(t.GetChild(i), oldPalmAsset, newAssetPaths, results);
            }
        }

        private static PrefabMetrics MeasurePrefab(GameObject prefab)
        {
            var metrics = new PrefabMetrics
            {
                Prefab = prefab,
                BaseLocalScale = prefab.transform.localScale,
                MinY = 0f,
                Height = 9f,
                HasAnyCollider = prefab.GetComponentInChildren<Collider>(true) != null
            };

            GameObject temp = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            temp.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                Renderer[] renderers = temp.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                    {
                        b.Encapsulate(renderers[i].bounds);
                    }
                    metrics.MinY = b.min.y;
                    metrics.Height = Mathf.Max(0.01f, b.size.y);
                }
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }

            return metrics;
        }

        private static void EnableInstancingForPrefabMaterials(GameObject prefab)
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat != null && !mat.enableInstancing)
                    {
                        mat.enableInstancing = true;
                        EditorUtility.SetDirty(mat);
                    }
                }
            }
        }

        private static Terrain[] FindTerrainsInScene(GameObject[] roots)
        {
            var list = new List<Terrain>();
            for (int i = 0; i < roots.Length; i++)
            {
                list.AddRange(roots[i].GetComponentsInChildren<Terrain>(true));
            }
            return list.ToArray();
        }

        private static float SampleSceneGroundY(Vector3 worldPos, Terrain[] terrains, float fallbackY)
        {
            if (Physics.Raycast(new Vector3(worldPos.x, 450f, worldPos.z), Vector3.down, out RaycastHit hit, 600f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider is TerrainCollider)
                {
                    return hit.point.y;
                }
            }

            for (int i = 0; i < terrains.Length; i++)
            {
                Terrain t = terrains[i];
                if (t == null || t.terrainData == null) continue;
                Vector3 tp = t.transform.position;
                Vector3 sz = t.terrainData.size;
                if (worldPos.x >= tp.x && worldPos.x <= tp.x + sz.x && worldPos.z >= tp.z && worldPos.z <= tp.z + sz.z)
                {
                    return t.SampleHeight(worldPos) + tp.y;
                }
            }

            return fallbackY;
        }

        private static void MarkStaticRecursive(GameObject go, StaticEditorFlags flags)
        {
            GameObjectUtility.SetStaticEditorFlags(go, flags);
            Transform tr = go.transform;
            for (int i = 0; i < tr.childCount; i++)
            {
                MarkStaticRecursive(tr.GetChild(i).gameObject, flags);
            }
        }
    }
}
