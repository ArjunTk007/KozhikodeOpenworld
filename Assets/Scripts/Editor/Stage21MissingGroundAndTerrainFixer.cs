using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Scans all 96 chunk slots (12x8 grid):
    /// 1. Fixes any existing chunk Terrain that has missing terrainLayers or blank alphamaps (e.g. Chunks 65..96).
    /// 2. Builds textured ground Terrain for any missing land chunks (such as Kovoor / Col 7) while skipping SW open sea.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage21MissingGroundAndTerrainFixer
    {
        private const string PrefKey = "Kozhikode_GroundFix_v1";
        private const string ChunksFolder = "Assets/Maps/Chunks";
        private const string TerrainFolder = "Assets/Environment/Terrain";
        private const string GrassLayerPath = TerrainFolder + "/Layer_TropicalGrass.terrainlayer";

        static Stage21MissingGroundAndTerrainFixer()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            EditorApplication.delayCall += RunOnce;
        }

        private static void RunOnce()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RunOnce;
                return;
            }

            FixAllMissingGroundAndTextures();
            EditorPrefs.SetBool(PrefKey, true);
        }

        [MenuItem("Kozhikode/Fix Missing Ground & Terrain Textures")]
        public static void FixAllMissingGroundAndTextures()
        {
            Directory.CreateDirectory(ChunksFolder);
            Directory.CreateDirectory(TerrainFolder);

            TerrainLayer grassLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(GrassLayerPath);
            if (grassLayer == null)
            {
                Debug.LogWarning($"[GroundFixer] Missing {GrassLayerPath}.");
                return;
            }

            int fixedExisting = 0;
            int createdMissing = 0;

            try
            {
                for (int id = 1; id <= WorldGridConfig.TotalChunks; id++)
                {
                    var (col, rowFromNorth) = WorldGridConfig.GetGridCoords(id);
                    // Skip pure open Arabian Sea chunks on the SW edge.
                    if ((col == 0 && rowFromNorth >= 4) || (col == 1 && rowFromNorth >= 6))
                    {
                        continue;
                    }

                    string scenePath = $"{ChunksFolder}/Chunk_{id:00}.unity";
                    EditorUtility.DisplayProgressBar(
                        "Checking Kozhikode Ground & Terrain Textures",
                        $"Checking Chunk_{id:00} ({id}/{WorldGridConfig.TotalChunks})...",
                        id / (float)WorldGridConfig.TotalChunks);

                    if (File.Exists(Path.GetFullPath(scenePath)))
                    {
                        Scene existing = SceneManager.GetSceneByPath(scenePath);
                        bool wasLoaded = existing.isLoaded;
                        Scene sc = wasLoaded ? existing : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);

                        bool dirty = EnsureTerrainTexturedInScene(sc, grassLayer);
                        if (dirty)
                        {
                            fixedExisting++;
                            EditorSceneManager.SaveScene(sc);
                        }

                        if (!wasLoaded)
                        {
                            EditorSceneManager.CloseScene(sc, true);
                        }
                    }
                    else
                    {
                        CreateTexturedLandChunk(id, scenePath, grassLayer);
                        createdMissing++;
                    }
                }

                RegisterAllChunksInBuildSettings();
                AssetDatabase.SaveAssets();
                Debug.Log($"[GroundFixer] Fixed {fixedExisting} existing chunk terrain(s) and created {createdMissing} missing land chunk(s) with grass textures!");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static bool EnsureTerrainTexturedInScene(Scene sc, TerrainLayer grassLayer)
        {
            bool changed = false;
            foreach (GameObject root in sc.GetRootGameObjects())
            {
                foreach (Terrain t in root.GetComponentsInChildren<Terrain>(true))
                {
                    if (t == null || t.terrainData == null) continue;
                    TerrainData td = t.terrainData;

                    bool needsLayer = td.terrainLayers == null || td.terrainLayers.Length == 0 || td.terrainLayers[0] == null;
                    if (needsLayer)
                    {
                        td.terrainLayers = new[] { grassLayer };
                        FillSingleLayerAlphamap(td);
                        EditorUtility.SetDirty(td);
                        changed = true;
                    }
                    else if (td.alphamapLayers == 1 && !HasAnyAlphaWeight(td))
                    {
                        FillSingleLayerAlphamap(td);
                        EditorUtility.SetDirty(td);
                        changed = true;
                    }
                }
            }
            return changed;
        }

        private static bool HasAnyAlphaWeight(TerrainData td)
        {
            float[,,] sample = td.GetAlphamaps(td.alphamapWidth / 2, td.alphamapHeight / 2, 1, 1);
            return sample[0, 0, 0] > 0.05f;
        }

        private static void FillSingleLayerAlphamap(TerrainData td)
        {
            int res = td.alphamapResolution;
            int layers = Mathf.Max(1, td.terrainLayers.Length);
            float[,,] splat = new float[res, res, layers];
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    splat[z, x, 0] = 1f;
                }
            }
            td.SetAlphamaps(0, 0, splat);
        }

        private static void CreateTexturedLandChunk(int chunkId, string scenePath, TerrainLayer grassLayer)
        {
            Scene sc = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);

            string tdPath = $"{TerrainFolder}/Chunk_{chunkId:00}_TerrainData.asset";
            TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
            if (td == null)
            {
                td = new TerrainData();
                AssetDatabase.CreateAsset(td, tdPath);
            }

            const float seaFloorOffset = 6f;
            const float maxHeight = 120f;
            const int res = 129;

            td.heightmapResolution = res;
            td.size = new Vector3(WorldGridConfig.ChunkSizeMeters, maxHeight, WorldGridConfig.ChunkSizeMeters);

            float[,] heights = new float[res, res];
            for (int z = 0; z < res; z++)
            {
                float wz = origin.z + (z / (float)(res - 1)) * WorldGridConfig.ChunkSizeMeters;
                for (int x = 0; x < res; x++)
                {
                    float wx = origin.x + (x / (float)(res - 1)) * WorldGridConfig.ChunkSizeMeters;
                    float hills = Mathf.PerlinNoise(wx * 0.002f + 5f, wz * 0.002f + 5f) * 8f;
                    float worldY = 6.5f + hills;
                    heights[z, x] = Mathf.Clamp01((worldY + seaFloorOffset) / maxHeight);
                }
            }
            td.SetHeights(0, 0, heights);
            td.terrainLayers = new[] { grassLayer };
            FillSingleLayerAlphamap(td);
            EditorUtility.SetDirty(td);

            GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
            terrainGo.name = $"Chunk_{chunkId:00}_Terrain";
            terrainGo.transform.position = new Vector3(origin.x, -seaFloorOffset, origin.z);
            SceneManager.MoveGameObjectToScene(terrainGo, sc);

            EditorSceneManager.SaveScene(sc, scenePath);
            EditorSceneManager.CloseScene(sc, true);
        }

        private static void RegisterAllChunksInBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            var existing = new HashSet<string>();
            foreach (EditorBuildSettingsScene s in scenes) existing.Add(s.path);

            for (int id = 1; id <= WorldGridConfig.TotalChunks; id++)
            {
                string path = $"{ChunksFolder}/Chunk_{id:00}.unity";
                if (!existing.Contains(path) && File.Exists(Path.GetFullPath(path)))
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                    existing.Add(path);
                }
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
