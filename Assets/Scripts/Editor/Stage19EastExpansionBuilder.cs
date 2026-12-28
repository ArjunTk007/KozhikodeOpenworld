using System;
using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Builds the 4 km East extension (Chunks 65..96) for the 12x8 km Kozhikode map:
    /// - Kovoor &amp; Medical College district at Center-Right (X ~ 7.2 km)
    /// - Kunnamangalam Countryside (Cols 8-9)
    /// - Western Ghats High Range (Cols 10-11) rising to a 320m+ Mountain Peak in Chunks 92 &amp; 96 (Bottom-Right)
    /// </summary>
    [InitializeOnLoad]
    public static class Stage19EastExpansionBuilder
    {
        private const string PrefKey = "Kozhikode_East12x8_v2";
        private const string ChunksFolder = "Assets/Maps/Chunks";
        private const string TerrainFolder = "Assets/Environment/Terrain";
        private const string GrassLayerPath = TerrainFolder + "/Layer_TropicalGrass.terrainlayer";
        private const string RoadMatPath = "Assets/Materials/Mat_KeralaAsphaltRoad.mat";

        // Center-right Kovoor / Medical College (~X = 7205m, Z = 5200m)
        private const double KovoorLat = 11.2690;
        private const double KovoorLon = 75.8220;
        private static readonly Vector2 PeakCenterXZ = new Vector2(11550f, 950f); // Chunks 92 & 96 (Bottom-Right)

        private const float SeaFloorOffset = 6f;
        private const float MaxTerrainHeight = 360f;

        static Stage19EastExpansionBuilder()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            EditorApplication.delayCall += RunOnceAfterCompile;
        }

        private static void RunOnceAfterCompile()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RunOnceAfterCompile;
                return;
            }

            Build12x8EastAndMoveSafeHouse();
            EditorPrefs.SetBool(PrefKey, true);
        }

        [MenuItem("Kozhikode/Build 12x8 East Expansion & Kovoor Safe House")]
        public static void Build12x8EastAndMoveSafeHouse()
        {
            Directory.CreateDirectory(ChunksFolder);
            Directory.CreateDirectory(TerrainFolder);

            TerrainLayer grassLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(GrassLayerPath);
            Material roadMat = AssetDatabase.LoadAssetAtPath<Material>(RoadMatPath);
            Vector3 kovoorPos = KozhikodeGeoReference.LatLonToUnity(KovoorLat, KovoorLon);

            List<Vector3> spinePoints = BuildKovoorToPeakRoadSpine(kovoorPos);

            try
            {
                int totalExt = WorldGridConfig.EastExtensionColumns * WorldGridConfig.GridRows; // 32 chunks (65..96)
                for (int i = 0; i < totalExt; i++)
                {
                    int chunkId = (WorldGridConfig.BaseColumns * WorldGridConfig.GridRows) + 1 + i;
                    EditorUtility.DisplayProgressBar(
                        "Building Western Ghats & Churam Peak (Chunks 65..96)",
                        $"Building Chunk_{chunkId:00} ({i + 1}/{totalExt})...",
                        (i + 1) / (float)totalExt);

                    BuildEastChunkScene(chunkId, kovoorPos, spinePoints, grassLayer, roadMat);
                }

                RegisterAllChunksInBuildSettings();
                RelocateSafeHouseAndPlayerToKovoor(kovoorPos);
                UpdateWorldMapLandmarks(kovoorPos);

                EditorSceneManager.SaveOpenScenes();
                AssetDatabase.SaveAssets();
                Debug.Log("[Kozhikode12x8] Built Western Ghats East ridge + 320m+ Peak in Chunks 92/96 and moved Kovoor Safe House to center-right!");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static List<Vector3> BuildKovoorToPeakRoadSpine(Vector3 kovoorPos)
        {
            // Connects Kovoor (7205, 5200) -> Countryside (8000..9800) -> Western Ghats 5-Hairpin climb -> Bottom-Right Peak (11550, 950).
            return new List<Vector3>
            {
                new Vector3(kovoorPos.x, 0f, kovoorPos.z),
                new Vector3(8050f, 0f, 4700f),
                new Vector3(8850f, 0f, 4050f),
                new Vector3(9650f, 0f, 3300f),
                // 5-Hairpin Western Ghats switchbacks climbing toward Chunks 92 & 96
                new Vector3(10350f, 0f, 2750f),
                new Vector3(10100f, 0f, 1900f),
                new Vector3(10850f, 0f, 2150f),
                new Vector3(10650f, 0f, 1200f),
                new Vector3(11350f, 0f, 1550f),
                new Vector3(PeakCenterXZ.x, 0f, PeakCenterXZ.y)
            };
        }

        private static float SampleEastWorldY(float worldX, float worldZ, Vector3 kovoorPos)
        {
            // Countryside rolling hills (8000..9800m): 8m..36m
            float countryHills = Mathf.PerlinNoise(worldX * 0.0018f + 4f, worldZ * 0.0018f + 9f) * 24f
                               + Mathf.PerlinNoise(worldX * 0.006f, worldZ * 0.006f) * 5f;
            float baseY = 7.5f + countryHills;

            // Continuous Western Ghats high ridge along the whole East side (X > 9700m): ~140m..210m
            float ridgeT = Mathf.Clamp01((worldX - 9700f) / 2150f);
            float ghatRidge = Mathf.Pow(ridgeT, 1.35f) * 165f
                            + ridgeT * Mathf.PerlinNoise(worldX * 0.0022f, worldZ * 0.0022f) * 52f;

            // Big Mount Chiliad-style Peak in Bottom-Right (Chunks 92 & 96)
            float distToPeak = Vector2.Distance(new Vector2(worldX, worldZ), PeakCenterXZ);
            float peakCone = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - distToPeak / 1650f)) * 155f;

            return baseY + ghatRidge + peakCone;
        }

        private static void BuildEastChunkScene(
            int chunkId,
            Vector3 kovoorPos,
            List<Vector3> spinePoints,
            TerrainLayer grassLayer,
            Material roadMat)
        {
            string scenePath = $"{ChunksFolder}/Chunk_{chunkId:00}.unity";
            Scene chunkScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);

            string tdPath = $"{TerrainFolder}/Chunk_{chunkId:00}_TerrainData.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, tdPath);
            }

            const int heightRes = 129;
            data.heightmapResolution = heightRes;
            data.size = new Vector3(WorldGridConfig.ChunkSizeMeters, MaxTerrainHeight, WorldGridConfig.ChunkSizeMeters);

            float[,] heights = new float[heightRes, heightRes];
            for (int z = 0; z < heightRes; z++)
            {
                float wz = origin.z + (z / (float)(heightRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                for (int x = 0; x < heightRes; x++)
                {
                    float wx = origin.x + (x / (float)(heightRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                    float worldY = SampleEastWorldY(wx, wz, kovoorPos);
                    heights[z, x] = Mathf.Clamp01((worldY + SeaFloorOffset) / MaxTerrainHeight);
                }
            }
            data.SetHeights(0, 0, heights);
            if (grassLayer != null)
            {
                data.terrainLayers = new[] { grassLayer };
                int alphaRes = data.alphamapResolution;
                float[,,] splat = new float[alphaRes, alphaRes, 1];
                for (int az = 0; az < alphaRes; az++)
                {
                    for (int ax = 0; ax < alphaRes; ax++)
                    {
                        splat[az, ax, 0] = 1f;
                    }
                }
                data.SetAlphamaps(0, 0, splat);
            }
            EditorUtility.SetDirty(data);

            GameObject terrainGo = Terrain.CreateTerrainGameObject(data);
            terrainGo.name = $"Chunk_{chunkId:00}_Terrain";
            terrainGo.transform.position = new Vector3(origin.x, -SeaFloorOffset, origin.z);
            SceneManager.MoveGameObjectToScene(terrainGo, chunkScene);

            BuildRoadSegmentsForChunk(chunkScene, origin, spinePoints, kovoorPos, roadMat);

            EditorSceneManager.SaveScene(chunkScene, scenePath);
            EditorSceneManager.CloseScene(chunkScene, true);
        }

        private static void BuildRoadSegmentsForChunk(
            Scene chunkScene,
            Vector3 origin,
            List<Vector3> spinePoints,
            Vector3 kovoorPos,
            Material roadMat)
        {
            const float roadWidth = 12.5f;
            float halfW = roadWidth * 0.5f;

            for (int i = 0; i < spinePoints.Count - 1; i++)
            {
                Vector3 a = spinePoints[i];
                Vector3 b = spinePoints[i + 1];

                float minX = Mathf.Min(a.x, b.x);
                float maxX = Mathf.Max(a.x, b.x);
                float minZ = Mathf.Min(a.z, b.z);
                float maxZ = Mathf.Max(a.z, b.z);

                if (maxX < origin.x - 40f || minX > origin.x + WorldGridConfig.ChunkSizeMeters + 40f ||
                    maxZ < origin.z - 40f || minZ > origin.z + WorldGridConfig.ChunkSizeMeters + 40f)
                {
                    continue;
                }

                int steps = Mathf.Max(10, Mathf.CeilToInt(Vector3.Distance(a, b) / 20f));
                var verts = new List<Vector3>((steps + 1) * 2);
                var uvs = new List<Vector2>((steps + 1) * 2);
                var tris = new List<int>(steps * 6);

                Vector3 dir = b - a;
                dir.y = 0f;
                Vector3 right = Vector3.Cross(Vector3.up, dir.normalized);
                float distAccum = 0f;

                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    Vector3 p = Vector3.Lerp(a, b, t);
                    p.y = SampleEastWorldY(p.x, p.z, kovoorPos) + 0.16f;

                    verts.Add(p - right * halfW);
                    verts.Add(p + right * halfW);
                    uvs.Add(new Vector2(0f, distAccum * 0.08f));
                    uvs.Add(new Vector2(1f, distAccum * 0.08f));

                    if (s < steps)
                    {
                        int idx = s * 2;
                        tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                        tris.Add(idx + 1); tris.Add(idx + 2); tris.Add(idx + 3);
                        distAccum += Vector3.Distance(a, b) / steps;
                    }
                }

                Mesh m = new Mesh { name = $"Road_Ghat_{i}" };
                m.SetVertices(verts);
                m.SetUVs(0, uvs);
                m.SetTriangles(tris, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();

                GameObject roadGo = new GameObject($"Road_Ghat_{i}");
                roadGo.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = roadGo.AddComponent<MeshRenderer>();
                if (roadMat != null) mr.sharedMaterial = roadMat;
                roadGo.AddComponent<MeshCollider>().sharedMesh = m;
                SceneManager.MoveGameObjectToScene(roadGo, chunkScene);
            }
        }

        private static void RelocateSafeHouseAndPlayerToKovoor(Vector3 kovoorPos)
        {
            Vector3 spawnPos = new Vector3(kovoorPos.x, 8.2f, kovoorPos.z);

            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            if (player != null)
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.position = spawnPos;
                if (cc != null) cc.enabled = true;
                EditorUtility.SetDirty(player.gameObject);
            }

            GameObject outsideReturn = GameObject.Find("OutsideReturn_SafeHouse");
            if (outsideReturn != null)
            {
                outsideReturn.transform.position = new Vector3(kovoorPos.x - 8f, 8.1f, kovoorPos.z + 6f);
                EditorUtility.SetDirty(outsideReturn);
            }

            int vehIdx = 0;
            foreach (KeralaVehicleController v in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (v == null || v.name.Contains("Police") || v.name.Contains("Traffic")) continue;
                v.transform.position = spawnPos + new Vector3(4.2f + vehIdx * 3.6f, 0.25f, 3.0f);
                EditorUtility.SetDirty(v.gameObject);
                vehIdx++;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        private static void UpdateWorldMapLandmarks(Vector3 kovoorPos)
        {
            WorldMapPauseMenu map = Object.FindAnyObjectByType<WorldMapPauseMenu>();
            if (map == null) return;

            SerializedObject so = new SerializedObject(map);
            SerializedProperty list = so.FindProperty("landmarks");
            if (list == null) return;

            float peakY = SampleEastWorldY(PeakCenterXZ.x, PeakCenterXZ.y, kovoorPos) + 2f;
            var entries = new (string title, Vector3 pos, Color col)[]
            {
                ("Kovoor / Medical College (Home)", kovoorPos, new Color(0.25f, 0.92f, 0.45f)),
                ("Western Ghats Peak (Chunks 92/96)", new Vector3(PeakCenterXZ.x, peakY, PeakCenterXZ.y), new Color(0.95f, 0.65f, 0.22f)),
                ("Mananchira Square", KozhikodeGeoReference.LatLonToUnity(11.2538, 75.7793), new Color(0.98f, 0.84f, 0.25f)),
                ("Kozhikode Beach Lighthouse", KozhikodeGeoReference.LatLonToUnity(11.2582, 75.7696), new Color(0.35f, 0.78f, 0.98f)),
                ("Beypore Port / Pulimuttu", KozhikodeGeoReference.LatLonToUnity(11.2290, 75.7860), new Color(0.88f, 0.42f, 0.32f))
            };

            list.arraySize = entries.Length;
            for (int i = 0; i < entries.Length; i++)
            {
                SerializedProperty el = list.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("title").stringValue = entries[i].title;
                el.FindPropertyRelative("worldPos").vector3Value = entries[i].pos;
                el.FindPropertyRelative("markerColor").colorValue = entries[i].col;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(map);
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
