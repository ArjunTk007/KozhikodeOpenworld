using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Scalable neighborhood expander: reads all road, building, coastline, and water GeoJSON files
    /// from Assets/Maps/ProcessedData (deduplicating overlapping OSM IDs), builds 1 km x 1 km
    /// streamed Chunk_XX.unity scenes one at a time for 8GB RAM safety, and updates AI traffic & NPC networks.
    /// </summary>
    public static class NeighborhoodExpansionEditor
    {
        private const string ProcessedDataFolder = "Assets/Maps/ProcessedData";
        private const string ChunksFolder = "Assets/Maps/Chunks";
        private const string TerrainFolder = "Assets/Environment/Terrain";
        private const string MaterialsFolder = "Assets/Materials";
        private const string WaterFolder = "Assets/Environment/Water";
        private const string PalmPrefabPath = "Assets/Prefabs/Environment/Kerala_Coconut_Palm.prefab";
        private const string LampPrefabPath = "Assets/Prefabs/Environment/Kerala_Streetlight.prefab";

        private const float SeaFloorOffset = 6f;
        private const float MaxTerrainHeight = 120f;

        private struct Segment2D { public Vector2 A; public Vector2 B; }

        private class RoadFeatureData
        {
            public string Name;
            public string Highway;
            public bool OneWay;
            public List<Vector3> Points2D; // XZ world points (Y filled per terrain).
            public int ChunkId;
        }

        private class BuildingFeatureData
        {
            public string Name;
            public float Height;
            public List<Vector2> Ring2D;
            public Vector2 Center;
            public int ChunkId;
            public int Variant;
        }

        private class WaterPolyData
        {
            public string Name;
            public bool IsInlandPond;
            public List<Vector2> Points;
            public Vector2 Min;
            public Vector2 Max;
        }

        [MenuItem("Kozhikode/Expansion/1. Build New Neighborhood Chunks Only (Safe)", false, 170)]
        public static void ExpandNewChunksOnly()
        {
            RunExpansion(rebuildExistingChunks: false);
        }

        [MenuItem("Kozhikode/Expansion/2. Rebuild All Chunks from ProcessedData (Full Refresh)", false, 171)]
        public static void RebuildAllChunksFromProcessedData()
        {
            if (EditorUtility.DisplayDialog(
                "Rebuild All Touched Chunks?",
                "This will regenerate Terrains, Roads, Buildings, Palms, and Streetlights inside every chunk covered by Assets/Maps/ProcessedData.",
                "Rebuild All",
                "Cancel"))
            {
                RunExpansion(rebuildExistingChunks: true);
            }
        }

        private static void RunExpansion(bool rebuildExistingChunks)
        {
            if (!Directory.Exists(ProcessedDataFolder))
            {
                Debug.LogWarning($"[KozhikodeExpand] Missing folder: {ProcessedDataFolder}");
                return;
            }

            EnsureFolders();

            string[] allGeoJson = Directory.GetFiles(ProcessedDataFolder, "*.geojson", SearchOption.AllDirectories);
            if (allGeoJson.Length == 0)
            {
                Debug.LogWarning("[KozhikodeExpand] No .geojson files found in Assets/Maps/ProcessedData.");
                return;
            }

            List<Segment2D> coastSegments = new List<Segment2D>();
            List<WaterPolyData> waterPolys = new List<WaterPolyData>();
            List<Segment2D> waterLines = new List<Segment2D>();
            List<RoadFeatureData> allRoads = new List<RoadFeatureData>();
            List<BuildingFeatureData> allBuildings = new List<BuildingFeatureData>();

            HashSet<string> seenRoadIds = new HashSet<string>();
            HashSet<string> seenBuildingIds = new HashSet<string>();

            foreach (string file in allGeoJson)
            {
                string fname = Path.GetFileName(file).ToLowerInvariant();
                if (fname.Contains("coast"))
                {
                    ParseCoastSegments(file, coastSegments);
                }
                else if (fname.Contains("water"))
                {
                    ParseWaterFeatures(file, waterPolys, waterLines);
                }
                else if (fname.Contains("road") || fname.Contains("highway"))
                {
                    ParseRoadFeatures(file, seenRoadIds, allRoads);
                }
                else if (fname.Contains("building"))
                {
                    ParseBuildingFeatures(file, seenBuildingIds, allBuildings);
                }
            }

            float[] coastXByZ = BuildCoastLookupTable(coastSegments);

            // Group roads and buildings by Chunk ID.
            HashSet<int> touchedChunks = new HashSet<int>();
            Dictionary<int, List<RoadFeatureData>> roadsByChunk = new Dictionary<int, List<RoadFeatureData>>();
            Dictionary<int, List<BuildingFeatureData>> buildingsByChunk = new Dictionary<int, List<BuildingFeatureData>>();

            foreach (RoadFeatureData r in allRoads)
            {
                touchedChunks.Add(r.ChunkId);
                if (!roadsByChunk.TryGetValue(r.ChunkId, out var list)) roadsByChunk[r.ChunkId] = list = new List<RoadFeatureData>();
                list.Add(r);
            }

            foreach (BuildingFeatureData b in allBuildings)
            {
                touchedChunks.Add(b.ChunkId);
                if (!buildingsByChunk.TryGetValue(b.ChunkId, out var list)) buildingsByChunk[b.ChunkId] = list = new List<BuildingFeatureData>();
                list.Add(b);
            }

            if (touchedChunks.Count == 0)
            {
                Debug.LogWarning("[KozhikodeExpand] No roads or buildings inside the 8x8 km Kozhikode bounds were found.");
                return;
            }

            TerrainLayer sandLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_CoastalSand.terrainlayer");
            TerrainLayer grassLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_TropicalGrass.terrainlayer");
            Material asphaltMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_KeralaAsphaltRoad.mat") ?? CreateSimpleMat("Mat_ExpandAsphalt", new Color(0.18f, 0.19f, 0.21f), 0.15f);
            Material smPaveMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_SMStreetPaving.mat") ?? CreateSimpleMat("Mat_ExpandPaving", new Color(0.46f, 0.42f, 0.37f), 0.15f);
            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>($"{WaterFolder}/Mat_ArabianSea_Starter.mat") ?? CreateSimpleMat("Mat_ExpandWater", new Color(0.06f, 0.34f, 0.42f, 0.85f), 0.88f);
            Material[] wallPalette =
            {
                GetOrCreateMat("Mat_KeralaWall_Cream", new Color(0.87f, 0.83f, 0.75f, 1f), 0.1f, true),
                GetOrCreateMat("Mat_KeralaWall_Ochre", new Color(0.84f, 0.72f, 0.54f, 1f), 0.1f, true),
                GetOrCreateMat("Mat_KeralaWall_Terracotta", new Color(0.76f, 0.50f, 0.41f, 1f), 0.1f, true),
                GetOrCreateMat("Mat_KeralaWall_White", new Color(0.90f, 0.90f, 0.89f, 1f), 0.1f, true)
            };

            GameObject palmPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PalmPrefabPath);
            GameObject lampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LampPrefabPath);

            int builtCount = 0;
            int skippedCount = 0;

            foreach (int chunkId in touchedChunks)
            {
                string chunkPath = $"{ChunksFolder}/Chunk_{chunkId:00}.unity";
                bool exists = File.Exists(chunkPath);
                if (exists && !rebuildExistingChunks)
                {
                    skippedCount++;
                    continue;
                }

                // Close any currently open copy of this chunk before rebuilding.
                Scene openAlready = SceneManager.GetSceneByPath(chunkPath);
                if (openAlready.isLoaded)
                {
                    EditorSceneManager.CloseScene(openAlready, true);
                }

                Scene chunkScene = exists
                    ? EditorSceneManager.OpenScene(chunkPath, OpenSceneMode.Additive)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

                if (exists)
                {
                    ClearGeneratedRootsExceptShopfronts(chunkScene);
                }

                TerrainData tData = BuildChunkTerrainData(chunkId, coastXByZ, coastSegments.Count > 0, waterPolys, waterLines, sandLayer, grassLayer);
                Terrain chunkTerrain = SpawnTerrainInScene(chunkScene, chunkId, tData);

                roadsByChunk.TryGetValue(chunkId, out List<RoadFeatureData> chunkRoads);
                buildingsByChunk.TryGetValue(chunkId, out List<BuildingFeatureData> chunkBuildings);

                BuildChunkRoads(chunkScene, chunkTerrain, chunkRoads, asphaltMat, smPaveMat);
                BuildChunkBuildings(chunkScene, chunkTerrain, chunkBuildings, wallPalette);
                BuildChunkWaterMeshes(chunkScene, chunkTerrain, waterPolys, waterMat);
                Physics.SyncTransforms();
                ScatterChunkPalms(chunkScene, chunkTerrain, chunkId, palmPrefab);
                PlaceChunkStreetlights(chunkScene, chunkTerrain, chunkRoads, lampPrefab);

                EditorSceneManager.SaveScene(chunkScene, chunkPath);
                EditorSceneManager.CloseScene(chunkScene, true);
                builtCount++;
            }

            ExtendWaterPlaneAcrossMap();
            RegisterChunksInBuildSettings();
            UpdateMergedTrafficAndWalkNetworks(allRoads, coastXByZ, coastSegments.Count > 0, waterPolys, waterLines);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[KozhikodeExpand] Expansion complete! Built/updated {builtCount} chunk(s), skipped {skippedCount} existing chunk(s). " +
                      $"Merged {allRoads.Count} roads & {allBuildings.Count} buildings into Traffic & Pedestrian networks.");
        }

        private static void ClearGeneratedRootsExceptShopfronts(Scene chunkScene)
        {
            string[] clearNames = { "Terrains", "Roads", "Buildings", "WaterBodies", "Palms", "Streetlights" };
            HashSet<string> toClear = new HashSet<string>(clearNames);

            foreach (GameObject root in chunkScene.GetRootGameObjects())
            {
                if (toClear.Contains(root.name))
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        private static TerrainData BuildChunkTerrainData(
            int chunkId,
            float[] coastXByZ,
            bool hasCoastline,
            List<WaterPolyData> waterPolys,
            List<Segment2D> waterLines,
            TerrainLayer sandLayer,
            TerrainLayer grassLayer)
        {
            string dataPath = $"{TerrainFolder}/Terrain_Chunk_{chunkId:00}.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            const int hRes = 257;
            const int aRes = 256;
            data.heightmapResolution = hRes;
            data.size = new Vector3(WorldGridConfig.ChunkSizeMeters, MaxTerrainHeight, WorldGridConfig.ChunkSizeMeters);
            data.alphamapResolution = aRes;
            data.baseMapResolution = 256;
            if (sandLayer != null && grassLayer != null)
            {
                data.terrainLayers = new[] { sandLayer, grassLayer };
            }

            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);
            float[,] heights = new float[hRes, hRes];

            for (int z = 0; z < hRes; z++)
            {
                float wz = origin.z + (z / (float)(hRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                for (int x = 0; x < hRes; x++)
                {
                    float wx = origin.x + (x / (float)(hRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                    float wy = EvaluateElevation(wx, wz, coastXByZ, hasCoastline, waterPolys, waterLines);
                    heights[z, x] = Mathf.Clamp01((wy + SeaFloorOffset) / MaxTerrainHeight);
                }
            }

            data.SetHeights(0, 0, heights);

            if (data.terrainLayers != null && data.terrainLayers.Length >= 2)
            {
                float[,,] splat = new float[aRes, aRes, data.terrainLayers.Length];
                for (int z = 0; z < aRes; z++)
                {
                    float zNorm = z / (float)(aRes - 1);
                    for (int x = 0; x < aRes; x++)
                    {
                        float xNorm = x / (float)(aRes - 1);
                        float wy = data.GetInterpolatedHeight(xNorm, zNorm) - SeaFloorOffset;
                        float grass = Mathf.InverseLerp(2.1f, 3.5f, wy);
                        splat[z, x, 0] = 1f - grass;
                        splat[z, x, 1] = grass;
                    }
                }
                data.SetAlphamaps(0, 0, splat);
            }

            EditorUtility.SetDirty(data);
            return data;
        }

        private static Terrain SpawnTerrainInScene(Scene chunkScene, int chunkId, TerrainData data)
        {
            Transform root = GetOrCreateRootInScene(chunkScene, "Terrains");
            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = $"Chunk_{chunkId:00}_Terrain";
            SceneManager.MoveGameObjectToScene(go, chunkScene);
            go.transform.SetParent(root, false);

            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);
            go.transform.position = new Vector3(origin.x, -SeaFloorOffset, origin.z);

            Terrain t = go.GetComponent<Terrain>();
            t.drawInstanced = true;
            t.groupingID = 1;
            t.heightmapPixelError = 5f;
            t.basemapDistance = 700f;
            return t;
        }

        private static void BuildChunkRoads(
            Scene chunkScene,
            Terrain terrain,
            List<RoadFeatureData> roads,
            Material asphaltMat,
            Material smPaveMat)
        {
            if (roads == null || roads.Count == 0) return;
            Transform root = GetOrCreateRootInScene(chunkScene, "Roads");

            int idx = 0;
            foreach (RoadFeatureData road in roads)
            {
                if (road.Points2D == null || road.Points2D.Count < 2) continue;
                GetRoadSpec(road.Highway, out float width, out float heightOffset, out bool isPedestrian);
                Material mat = isPedestrian ? smPaveMat : asphaltMat;

                List<Vector3> pts = new List<Vector3>(road.Points2D.Count);
                foreach (Vector3 p in road.Points2D)
                {
                    Vector3 wp = p;
                    wp.y = SampleTerrainY(terrain, wp) + heightOffset;
                    pts.Add(wp);
                }

                int vertCount = pts.Count * 2;
                Vector3[] verts = new Vector3[vertCount];
                Vector2[] uvs = new Vector2[vertCount];
                int[] tris = new int[(pts.Count - 1) * 6];

                float halfW = width * 0.5f;
                float dist = 0f;

                for (int i = 0; i < pts.Count; i++)
                {
                    if (i > 0) dist += Vector3.Distance(pts[i - 1], pts[i]);
                    Vector3 fwd = i == 0 ? pts[1] - pts[0]
                                : i == pts.Count - 1 ? pts[i] - pts[i - 1]
                                : pts[i + 1] - pts[i - 1];
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                    fwd.Normalize();

                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x) * halfW;
                    verts[i * 2] = pts[i] - right;
                    verts[i * 2 + 1] = pts[i] + right;
                    float v = dist / 8f;
                    uvs[i * 2] = new Vector2(0f, v);
                    uvs[i * 2 + 1] = new Vector2(1f, v);
                }

                for (int i = 0; i < pts.Count - 1; i++)
                {
                    int v0 = i * 2, v1 = v0 + 1, v2 = v0 + 2, v3 = v0 + 3, tri = i * 6;
                    tris[tri] = v0; tris[tri + 1] = v2; tris[tri + 2] = v1;
                    tris[tri + 3] = v1; tris[tri + 4] = v2; tris[tri + 5] = v3;
                }

                idx++;
                string label = string.IsNullOrEmpty(road.Name) ? $"Road_{idx:0000}_{road.Highway}" : $"Road_{idx:0000}_{road.Name}";
                Mesh mesh = new Mesh { name = label, vertices = verts, uv = uvs, triangles = tris };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                GameObject go = new GameObject(label);
                SceneManager.MoveGameObjectToScene(go, chunkScene);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        private static void BuildChunkBuildings(
            Scene chunkScene,
            Terrain terrain,
            List<BuildingFeatureData> buildings,
            Material[] wallPalette)
        {
            if (buildings == null || buildings.Count == 0) return;
            Transform root = GetOrCreateRootInScene(chunkScene, "Buildings");

            StaticEditorFlags staticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;
            int idx = 0;

            foreach (BuildingFeatureData b in buildings)
            {
                if (b.Ring2D == null || b.Ring2D.Count < 3) continue;

                List<Vector2> poly = new List<Vector2>(b.Ring2D);
                if (ComputeSignedArea(poly) < 0f) poly.Reverse();

                float minGroundY = float.MaxValue;
                foreach (Vector2 v in poly)
                {
                    float gy = SampleTerrainY(terrain, new Vector3(v.x, 0f, v.y));
                    if (gy < minGroundY) minGroundY = gy;
                }
                float baseY = minGroundY - 0.4f;
                float roofY = SampleTerrainY(terrain, new Vector3(b.Center.x, 0f, b.Center.y)) + b.Height;
                float wallH = Mathf.Max(2.5f, roofY - baseY);

                List<Vector3> verts = new List<Vector3>();
                List<Vector2> uvs = new List<Vector2>();
                List<int> tris = new List<int>();

                int n = poly.Count;
                for (int i = 0; i < n; i++)
                {
                    Vector2 va = poly[i] - b.Center;
                    Vector2 vb = poly[(i + 1) % n] - b.Center;
                    float edgeLen = Vector2.Distance(va, vb);

                    int vIdx = verts.Count;
                    verts.Add(new Vector3(va.x, 0f, va.y));
                    verts.Add(new Vector3(vb.x, 0f, vb.y));
                    verts.Add(new Vector3(vb.x, wallH, vb.y));
                    verts.Add(new Vector3(va.x, wallH, va.y));

                    uvs.Add(new Vector2(0f, 0f));
                    uvs.Add(new Vector2(edgeLen * 0.25f, 0f));
                    uvs.Add(new Vector2(edgeLen * 0.25f, wallH * 0.25f));
                    uvs.Add(new Vector2(0f, wallH * 0.25f));

                    tris.Add(vIdx); tris.Add(vIdx + 2); tris.Add(vIdx + 1);
                    tris.Add(vIdx); tris.Add(vIdx + 3); tris.Add(vIdx + 2);
                }

                List<int> roofTris = TriangulatePolygon(poly);
                if (roofTris.Count >= 3)
                {
                    int roofOffset = verts.Count;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 local = poly[i] - b.Center;
                        verts.Add(new Vector3(local.x, wallH, local.y));
                        uvs.Add(local * 0.1f);
                    }
                    for (int i = 0; i < roofTris.Count; i += 3)
                    {
                        tris.Add(roofOffset + roofTris[i]);
                        tris.Add(roofOffset + roofTris[i + 2]);
                        tris.Add(roofOffset + roofTris[i + 1]);
                    }
                }

                idx++;
                string label = string.IsNullOrEmpty(b.Name) ? $"Building_{idx:0000}" : $"Building_{idx:0000}_{b.Name}";
                Mesh mesh = new Mesh { name = label };
                mesh.SetVertices(verts);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                GameObject go = new GameObject(label);
                SceneManager.MoveGameObjectToScene(go, chunkScene);
                go.transform.SetParent(root, false);
                go.transform.position = new Vector3(b.Center.x, baseY, b.Center.y);
                GameObjectUtility.SetStaticEditorFlags(go, staticFlags);

                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = wallPalette[b.Variant % wallPalette.Length];
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        private static void BuildChunkWaterMeshes(Scene chunkScene, Terrain terrain, List<WaterPolyData> waterPolys, Material waterMat)
        {
            if (waterPolys == null || waterPolys.Count == 0 || terrain == null) return;

            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            Transform root = null;
            int idx = 0;

            foreach (WaterPolyData poly in waterPolys)
            {
                if (poly.Points.Count < 3) continue;
                Vector2 center = (poly.Min + poly.Max) * 0.5f;
                int ownerChunk = WorldGridConfig.WorldToChunkId(new Vector3(center.x, 0f, center.y));
                int terrainChunk = WorldGridConfig.WorldToChunkId(tPos + tSize * 0.5f);
                if (ownerChunk != terrainChunk) continue;
                if (poly.Max.x - poly.Min.x > 900f || poly.Max.y - poly.Min.y > 900f) continue;

                List<Vector2> pts = new List<Vector2>(poly.Points);
                if (ComputeSignedArea(pts) < 0f) pts.Reverse();
                List<int> tris = TriangulatePolygon(pts);
                if (tris.Count < 3) continue;

                if (root == null) root = GetOrCreateRootInScene(chunkScene, "WaterBodies");

                Vector3[] verts = new Vector3[pts.Count];
                Vector2[] uvs = new Vector2[pts.Count];
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector2 local = pts[i] - center;
                    verts[i] = new Vector3(local.x, 0f, local.y);
                    uvs[i] = local * 0.05f;
                }

                int[] cwTris = new int[tris.Count];
                for (int i = 0; i < tris.Count; i += 3)
                {
                    cwTris[i] = tris[i]; cwTris[i + 1] = tris[i + 2]; cwTris[i + 2] = tris[i + 1];
                }

                idx++;
                string label = string.IsNullOrEmpty(poly.Name) ? $"WaterBody_{idx:00}" : $"Water_{idx:00}_{poly.Name}";
                Mesh mesh = new Mesh { name = label, vertices = verts, uv = uvs, triangles = cwTris };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();

                GameObject go = new GameObject(label);
                SceneManager.MoveGameObjectToScene(go, chunkScene);
                go.transform.SetParent(root, false);
                go.transform.position = new Vector3(center.x, poly.IsInlandPond ? 2.25f : 0f, center.y);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = waterMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void ScatterChunkPalms(Scene chunkScene, Terrain terrain, int chunkId, GameObject palmPrefab)
        {
            if (palmPrefab == null || terrain == null) return;
            Transform root = GetOrCreateRootInScene(chunkScene, "Palms");

            UnityEngine.Random.State prev = UnityEngine.Random.state;
            UnityEngine.Random.InitState(1000 + chunkId * 37);

            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            int placed = 0;

            for (int attempt = 0; attempt < 150 && placed < 26; attempt++)
            {
                float wx = tPos.x + UnityEngine.Random.Range(15f, tSize.x - 15f);
                float wz = tPos.z + UnityEngine.Random.Range(15f, tSize.z - 15f);
                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + tPos.y;
                if (wy < 1.35f) continue;

                Vector3 candidate = new Vector3(wx, wy, wz);
                if (!IsSpotClear(candidate, 3.6f)) continue;

                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(palmPrefab, chunkScene);
                go.transform.SetParent(root, false);
                go.transform.position = candidate;
                go.transform.rotation = Quaternion.Euler(UnityEngine.Random.Range(-4f, 4f), UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-4f, 4f));
                float s = UnityEngine.Random.Range(0.85f, 1.25f);
                go.transform.localScale = new Vector3(s, s * UnityEngine.Random.Range(0.9f, 1.15f), s);
                placed++;
            }

            UnityEngine.Random.state = prev;
        }

        private static void PlaceChunkStreetlights(Scene chunkScene, Terrain terrain, List<RoadFeatureData> roads, GameObject lampPrefab)
        {
            if (lampPrefab == null || roads == null || roads.Count == 0) return;
            Transform root = GetOrCreateRootInScene(chunkScene, "Streetlights");

            List<Vector3> placed = new List<Vector3>();
            const float spacing = 38f;
            const float minDistSq = 25f * 25f;

            foreach (RoadFeatureData road in roads)
            {
                if (road.Highway != "primary" && road.Highway != "secondary" && road.Highway != "tertiary" && road.Highway != "pedestrian")
                {
                    continue;
                }

                float edgeOffset = road.Highway == "primary" ? 9.4f
                                 : road.Highway == "secondary" ? 7.8f
                                 : road.Highway == "tertiary" ? 6.3f : 4.8f;

                float carry = spacing * 0.5f;
                for (int i = 0; i < road.Points2D.Count - 1; i++)
                {
                    Vector3 a = road.Points2D[i];
                    Vector3 b = road.Points2D[i + 1];
                    float segLen = Vector3.Distance(a, b);
                    if (segLen < 1f) continue;

                    Vector3 fwd = (b - a).normalized;
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    float cursor = carry;

                    while (cursor <= segLen)
                    {
                        Vector3 onRoad = Vector3.Lerp(a, b, cursor / segLen);
                        Vector3 sidePos = onRoad - right * edgeOffset;
                        sidePos.y = SampleTerrainY(terrain, sidePos);

                        if (sidePos.y > 1.0f && !IsTooClose(sidePos, placed, minDistSq) && IsSpotClear(sidePos, 1.3f))
                        {
                            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, chunkScene);
                            go.transform.SetParent(root, false);
                            go.transform.position = sidePos;
                            go.transform.rotation = Quaternion.LookRotation(right, Vector3.up);
                            if (go.GetComponent<StreetlightNode>() == null) go.AddComponent<StreetlightNode>();
                            placed.Add(sidePos);
                        }

                        cursor += spacing;
                    }

                    carry = cursor - segLen;
                }
            }
        }

        private static void UpdateMergedTrafficAndWalkNetworks(
            List<RoadFeatureData> allRoads,
            float[] coastXByZ,
            bool hasCoastline,
            List<WaterPolyData> waterPolys,
            List<Segment2D> waterLines)
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");

            List<TrafficRoadNetwork.RoadPath> trafficPaths = new List<TrafficRoadNetwork.RoadPath>();
            List<PedestrianWalkNetwork.WalkPath> walkPaths = new List<PedestrianWalkNetwork.WalkPath>();

            foreach (RoadFeatureData road in allRoads)
            {
                if (road.Points2D.Count < 2) continue;
                bool isPed = road.Highway == "pedestrian" || road.Highway == "footway" || road.Highway == "path";

                List<Vector3> pts3D = new List<Vector3>(road.Points2D.Count);
                foreach (Vector3 p in road.Points2D)
                {
                    float y = EvaluateElevation(p.x, p.z, coastXByZ, hasCoastline, waterPolys, waterLines);
                    pts3D.Add(new Vector3(p.x, y + 0.12f, p.z));
                }

                if (!isPed && road.Highway != "steps")
                {
                    float laneOffset = (road.Highway == "primary" || road.Highway == "secondary" || road.Highway == "trunk") ? 4.0f : 2.45f;
                    trafficPaths.Add(new TrafficRoadNetwork.RoadPath
                    {
                        roadName = road.Name,
                        oneWay = road.OneWay,
                        laneOffset = laneOffset,
                        points = pts3D
                    });
                }

                if (isPed)
                {
                    walkPaths.Add(new PedestrianWalkNetwork.WalkPath
                    {
                        pathName = string.IsNullOrEmpty(road.Name) ? "PedestrianZone" : road.Name,
                        isPedestrianStreet = true,
                        points = pts3D
                    });
                }
                else
                {
                    float swOffset = road.Highway == "primary" ? 9.6f
                                   : road.Highway == "secondary" ? 8.1f
                                   : road.Highway == "tertiary" ? 6.6f : 5.0f;

                    walkPaths.Add(new PedestrianWalkNetwork.WalkPath
                    {
                        pathName = $"{road.Name}_SidewalkL",
                        isPedestrianStreet = false,
                        points = OffsetPolyline(pts3D, -swOffset, coastXByZ, hasCoastline, waterPolys, waterLines)
                    });
                    walkPaths.Add(new PedestrianWalkNetwork.WalkPath
                    {
                        pathName = $"{road.Name}_SidewalkR",
                        isPedestrianStreet = false,
                        points = OffsetPolyline(pts3D, swOffset, coastXByZ, hasCoastline, waterPolys, waterLines)
                    });
                }
            }

            TrafficRoadNetwork tNet = managers.GetComponent<TrafficRoadNetwork>();
            if (tNet != null)
            {
                tNet.SetRoads(trafficPaths);
                EditorUtility.SetDirty(tNet);
            }

            PedestrianWalkNetwork pNet = managers.GetComponent<PedestrianWalkNetwork>();
            if (pNet != null)
            {
                pNet.SetPaths(walkPaths);
                EditorUtility.SetDirty(pNet);
            }
        }

        private static List<Vector3> OffsetPolyline(
            List<Vector3> pts,
            float offset,
            float[] coastXByZ,
            bool hasCoastline,
            List<WaterPolyData> waterPolys,
            List<Segment2D> waterLines)
        {
            List<Vector3> res = new List<Vector3>(pts.Count);
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 fwd = i == 0 ? pts[1] - pts[0] : i == pts.Count - 1 ? pts[i] - pts[i - 1] : pts[i + 1] - pts[i - 1];
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                fwd.Normalize();

                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                Vector3 shifted = pts[i] + right * offset;
                shifted.y = EvaluateElevation(shifted.x, shifted.z, coastXByZ, hasCoastline, waterPolys, waterLines);
                res.Add(shifted);
            }
            return res;
        }

        private static void ExtendWaterPlaneAcrossMap()
        {
            GameObject sea = GameObject.Find("ArabianSea_Starter");
            if (sea != null)
            {
                // Cover X = -1500..8000m, Z = 0..8000m at Y = 0 so Kallai River & Conolly Canal fill across all chunks.
                sea.transform.position = new Vector3(3250f, 0f, 4000f);
                sea.transform.localScale = new Vector3(950f, 1f, 800f);
            }
        }

        private static void RegisterChunksInBuildSettings()
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            HashSet<string> existing = new HashSet<string>();
            foreach (var s in scenes) existing.Add(s.path);

            string[] files = Directory.GetFiles(ChunksFolder, "Chunk_*.unity", SearchOption.TopDirectoryOnly);
            Array.Sort(files);
            foreach (string f in files)
            {
                string path = f.Replace('\\', '/');
                if (!existing.Contains(path))
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                    existing.Add(path);
                }
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static float EvaluateElevation(
            float wx, float wz, float[] coastXByZ, bool hasCoastline, List<WaterPolyData> waterPolys, List<Segment2D> waterLines)
        {
            float coastX = 500f;
            if (hasCoastline)
            {
                float idxF = Mathf.Clamp(wz / 10f, 0f, coastXByZ.Length - 1.001f);
                int i0 = Mathf.FloorToInt(idxF);
                int i1 = Mathf.Min(i0 + 1, coastXByZ.Length - 1);
                float v = Mathf.Lerp(coastXByZ[i0], coastXByZ[i1], idxF - i0);
                if (!float.IsNaN(v)) coastX = v;
            }
            else
            {
                float south = Mathf.InverseLerp(5000f, 1000f, wz);
                coastX = Mathf.Lerp(140f, 1280f, south);
            }

            float distFromCoast = wx - coastX;
            float wy;
            if (distFromCoast < 0f)
            {
                wy = Mathf.Lerp(0f, -5.5f, Mathf.Clamp01(-distFromCoast / 140f));
            }
            else if (distFromCoast < 80f)
            {
                wy = Mathf.Lerp(0f, 3.2f, Mathf.SmoothStep(0f, 1f, distFromCoast / 80f));
            }
            else
            {
                float urbanNoise = (Mathf.PerlinNoise(wx * 0.0018f, wz * 0.0018f) - 0.5f) * 1.6f;
                if (distFromCoast < 2200f)
                {
                    wy = 3.8f + urbanNoise;
                }
                else
                {
                    float mask = Mathf.Clamp01((distFromCoast - 2200f) / 1200f);
                    float hills = Mathf.PerlinNoise(wx * 0.0022f + 12f, wz * 0.0022f + 12f) * 16f;
                    wy = 3.8f + urbanNoise + hills * Mathf.SmoothStep(0f, 1f, mask);
                }
            }

            Vector2 p = new Vector2(wx, wz);
            const float margin = 4.5f;
            foreach (WaterPolyData poly in waterPolys)
            {
                if (p.x < poly.Min.x - margin || p.x > poly.Max.x + margin || p.y < poly.Min.y - margin || p.y > poly.Max.y + margin) continue;
                float bedY = poly.IsInlandPond ? 0.1f : -2.6f;
                if (IsPointInPolygon(p, poly.Points)) return Mathf.Min(wy, bedY);
                float edgeD = DistanceToPolygonEdges(p, poly.Points);
                if (edgeD < margin) return Mathf.Min(wy, Mathf.Lerp(bedY, wy, Mathf.SmoothStep(0f, 1f, edgeD / margin)));
            }

            float minLine = float.MaxValue;
            foreach (Segment2D seg in waterLines)
            {
                float d = DistancePointToSegment(p, seg.A, seg.B);
                if (d < minLine) minLine = d;
            }
            if (minLine < 12f)
            {
                wy = Mathf.Min(wy, Mathf.Lerp(-2.5f, wy, Mathf.InverseLerp(5f, 12f, minLine)));
            }

            return wy;
        }

        private static float SampleTerrainY(Terrain t, Vector3 worldPos)
        {
            if (t == null) return 3.8f;
            return t.SampleHeight(worldPos) + t.transform.position.y;
        }

        private static void ParseRoadFeatures(string path, HashSet<string> seenIds, List<RoadFeatureData> output)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object obj in features)
            {
                if (!(obj is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> geom)) continue;
                Dictionary<string, object> props = f.TryGetValue("properties", out object pObj) ? pObj as Dictionary<string, object> : null;

                string id = GetStr(props, "full_id");
                if (string.IsNullOrEmpty(id)) id = GetStr(props, "osm_id");
                if (!string.IsNullOrEmpty(id) && !seenIds.Add(id)) continue;

                string name = GetStr(props, "name");
                string highway = GetStr(props, "highway");
                bool oneWay = GetStr(props, "oneway") == "yes";
                string gType = GetStr(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (gType == "LineString") AddRoadLine(coordsObj as List<object>, name, highway, oneWay, output);
                else if (gType == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines) AddRoadLine(line as List<object>, name, highway, oneWay, output);
                }
            }
        }

        private static void AddRoadLine(List<object> coordList, string name, string highway, bool oneWay, List<RoadFeatureData> output)
        {
            if (coordList == null || coordList.Count < 2) return;
            List<Vector3> pts = new List<Vector3>(coordList.Count);
            Vector3 sum = Vector3.zero;

            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], p) > 0.3f)
                {
                    pts.Add(p);
                    sum += p;
                }
            }

            if (pts.Count < 2) return;
            Vector3 mid = sum / pts.Count;
            int chunkId = WorldGridConfig.WorldToChunkId(mid);
            if (chunkId == -1) return;

            output.Add(new RoadFeatureData { Name = name, Highway = highway, OneWay = oneWay, Points2D = pts, ChunkId = chunkId });
        }

        private static void ParseBuildingFeatures(string path, HashSet<string> seenIds, List<BuildingFeatureData> output)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            int variantCounter = output.Count;

            foreach (object obj in features)
            {
                if (!(obj is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> geom)) continue;
                Dictionary<string, object> props = f.TryGetValue("properties", out object pObj) ? pObj as Dictionary<string, object> : null;

                string id = GetStr(props, "full_id");
                if (string.IsNullOrEmpty(id)) id = GetStr(props, "osm_id");
                if (!string.IsNullOrEmpty(id) && !seenIds.Add(id)) continue;

                string name = GetStr(props, "name");
                float h = DetermineBuildingHeight(props);
                string gType = GetStr(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (gType == "Polygon" && coordsObj is List<object> rings && rings.Count > 0)
                {
                    AddBuildingRing(rings[0] as List<object>, name, h, variantCounter++, output);
                }
                else if (gType == "MultiPolygon" && coordsObj is List<object> polys)
                {
                    foreach (object poly in polys)
                    {
                        if (poly is List<object> pRings && pRings.Count > 0)
                        {
                            AddBuildingRing(pRings[0] as List<object>, name, h, variantCounter++, output);
                        }
                    }
                }
            }
        }

        private static void AddBuildingRing(List<object> ring, string name, float height, int variant, List<BuildingFeatureData> output)
        {
            if (ring == null || ring.Count < 3) return;
            List<Vector2> poly = new List<Vector2>();
            Vector2 sum = Vector2.zero;

            foreach (object cObj in ring)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 v2 = new Vector2(wp.x, wp.z);
                if (poly.Count == 0 || Vector2.Distance(poly[poly.Count - 1], v2) > 0.2f)
                {
                    poly.Add(v2);
                    sum += v2;
                }
            }

            if (poly.Count > 2 && Vector2.Distance(poly[0], poly[poly.Count - 1]) < 0.2f)
            {
                sum -= poly[poly.Count - 1];
                poly.RemoveAt(poly.Count - 1);
            }
            if (poly.Count < 3) return;

            Vector2 center = sum / poly.Count;
            int chunkId = WorldGridConfig.WorldToChunkId(new Vector3(center.x, 0f, center.y));
            if (chunkId == -1) return;

            output.Add(new BuildingFeatureData { Name = name, Height = height, Ring2D = poly, Center = center, ChunkId = chunkId, Variant = variant });
        }

        private static float DetermineBuildingHeight(Dictionary<string, object> props)
        {
            if (props != null)
            {
                string lvls = GetStr(props, "building:levels");
                if (float.TryParse(lvls, NumberStyles.Float, CultureInfo.InvariantCulture, out float l) && l > 0f)
                {
                    return Mathf.Clamp(l * 3.4f, 4f, 45f);
                }
                string amenity = GetStr(props, "amenity");
                string building = GetStr(props, "building");
                if (amenity == "cinema" || amenity == "townhall" || building == "hospital") return 11f;
            }
            return 7f;
        }

        private static void GetRoadSpec(string highwayType, out float width, out float heightOffset, out bool isPedestrian)
        {
            isPedestrian = false;
            switch (highwayType)
            {
                case "trunk": case "primary": case "primary_link": width = 17.5f; heightOffset = 0.12f; break;
                case "secondary": case "secondary_link": width = 14.5f; heightOffset = 0.10f; break;
                case "tertiary": case "tertiary_link": width = 11.5f; heightOffset = 0.08f; break;
                case "pedestrian": case "footway": width = 8.5f; heightOffset = 0.09f; isPedestrian = true; break;
                default: width = 8.5f; heightOffset = 0.06f; break;
            }
        }

        private static void ParseCoastSegments(string path, List<Segment2D> outSegments)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object obj in features)
            {
                if (!(obj is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> geom)) continue;
                string type = GetStr(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;
                if (type == "LineString") AddPolylineSegments(coordsObj as List<object>, outSegments);
                else if (type == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines) AddPolylineSegments(line as List<object>, outSegments);
                }
            }
        }

        private static void ParseWaterFeatures(string path, List<WaterPolyData> outPolys, List<Segment2D> outLines)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object obj in features)
            {
                if (!(obj is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> geom)) continue;
                Dictionary<string, object> props = f.TryGetValue("properties", out object pObj) ? pObj as Dictionary<string, object> : null;
                string name = GetStr(props, "name");
                string wKind = GetStr(props, "water");
                bool isPond = wKind != "river" && wKind != "canal";
                string type = GetStr(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj)) continue;

                if (type == "LineString") AddPolylineSegments(coordsObj as List<object>, outLines);
                else if (type == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines) AddPolylineSegments(line as List<object>, outLines);
                }
                else if (type == "Polygon" && coordsObj is List<object> rings && rings.Count > 0)
                {
                    AddWaterPoly(rings[0] as List<object>, name, isPond, outPolys);
                }
                else if (type == "MultiPolygon" && coordsObj is List<object> polys)
                {
                    foreach (object p in polys)
                    {
                        if (p is List<object> pRings && pRings.Count > 0) AddWaterPoly(pRings[0] as List<object>, name, isPond, outPolys);
                    }
                }
            }
        }

        private static void AddPolylineSegments(List<object> coordList, List<Segment2D> outSegments)
        {
            if (coordList == null || coordList.Count < 2) return;
            Vector2? prev = null;
            foreach (object cObj in coordList)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 cur = new Vector2(wp.x, wp.z);
                if (prev.HasValue) outSegments.Add(new Segment2D { A = prev.Value, B = cur });
                prev = cur;
            }
        }

        private static void AddWaterPoly(List<object> ring, string name, bool isPond, List<WaterPolyData> outPolys)
        {
            if (ring == null || ring.Count < 3) return;
            List<Vector2> pts = new List<Vector2>();
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            foreach (object cObj in ring)
            {
                if (!(cObj is List<object> pair) || pair.Count < 2) continue;
                if (!(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 v = new Vector2(wp.x, wp.z);
                if (pts.Count == 0 || Vector2.Distance(pts[pts.Count - 1], v) > 0.5f)
                {
                    pts.Add(v);
                    min = Vector2.Min(min, v);
                    max = Vector2.Max(max, v);
                }
            }
            if (pts.Count > 2 && Vector2.Distance(pts[0], pts[pts.Count - 1]) < 0.5f) pts.RemoveAt(pts.Count - 1);
            if (pts.Count >= 3) outPolys.Add(new WaterPolyData { Name = name, IsInlandPond = isPond, Points = pts, Min = min, Max = max });
        }

        private static float[] BuildCoastLookupTable(List<Segment2D> segments)
        {
            const int steps = 801;
            float[] table = new float[steps];
            for (int i = 0; i < steps; i++) table[i] = float.NaN;
            if (segments.Count == 0) return table;

            for (int i = 0; i < steps; i++)
            {
                float z = i * 10f;
                float bestX = float.MaxValue;
                bool hit = false;
                foreach (Segment2D seg in segments)
                {
                    float minZ = Mathf.Min(seg.A.y, seg.B.y);
                    float maxZ = Mathf.Max(seg.A.y, seg.B.y);
                    if (z < minZ || z > maxZ || Mathf.Abs(seg.B.y - seg.A.y) < 0.001f) continue;
                    float x = Mathf.Lerp(seg.A.x, seg.B.x, (z - seg.A.y) / (seg.B.y - seg.A.y));
                    if (x < bestX) { bestX = x; hit = true; }
                }
                if (hit) table[i] = bestX;
            }

            int first = -1;
            for (int i = 0; i < steps; i++) { if (!float.IsNaN(table[i])) { first = i; break; } }
            if (first == -1) return table;
            for (int i = 0; i < first; i++) table[i] = table[first];

            int last = first;
            for (int i = first + 1; i < steps; i++)
            {
                if (!float.IsNaN(table[i]))
                {
                    for (int k = last + 1; k < i; k++) table[k] = Mathf.Lerp(table[last], table[i], (k - last) / (float)(i - last));
                    last = i;
                }
            }
            for (int i = last + 1; i < steps; i++) table[i] = table[last];
            return table;
        }

        private static bool IsSpotClear(Vector3 groundPos, float radius)
        {
            Collider[] hits = Physics.OverlapSphere(groundPos + Vector3.up * (radius + 0.35f), radius, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider c in hits) { if (!(c is TerrainCollider)) return false; }
            if (Physics.Raycast(groundPos + Vector3.up * 3f, Vector3.down, out RaycastHit h, 5f) && h.collider != null && h.collider.gameObject.name.StartsWith("Road_")) return false;
            return true;
        }

        private static bool IsTooClose(Vector3 pos, List<Vector3> existing, float minDistSq)
        {
            for (int i = 0; i < existing.Count; i++) { if ((existing[i] - pos).sqrMagnitude < minDistSq) return true; }
            return false;
        }

        private static bool IsPointInPolygon(Vector2 p, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if (((a.y > p.y) != (b.y > p.y)) && (p.x < (b.x - a.x) * (p.y - a.y) / ((b.y - a.y) + 1e-6f) + a.x)) inside = !inside;
            }
            return inside;
        }

        private static float DistanceToPolygonEdges(Vector2 p, List<Vector2> poly)
        {
            float min = float.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                float d = DistancePointToSegment(p, poly[j], poly[i]);
                if (d < min) min = d;
            }
            return min;
        }

        private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-5f) return Vector2.Distance(p, a);
            return Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq));
        }

        private static float ComputeSignedArea(List<Vector2> pts)
        {
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                area += (a.x * b.y) - (b.x * a.y);
            }
            return area * 0.5f;
        }

        private static List<int> TriangulatePolygon(List<Vector2> pts)
        {
            List<int> result = new List<int>();
            int n = pts.Count;
            if (n < 3) return result;
            List<int> indices = new List<int>(n);
            for (int i = 0; i < n; i++) indices.Add(i);

            int guard = 0;
            while (indices.Count > 3 && guard < n * n)
            {
                guard++;
                bool clipped = false;
                for (int i = 0; i < indices.Count; i++)
                {
                    int prev = indices[(i - 1 + indices.Count) % indices.Count], curr = indices[i], next = indices[(i + 1) % indices.Count];
                    Vector2 a = pts[prev], b = pts[curr], c = pts[next];
                    if (Cross(b - a, c - a) <= 0f) continue;

                    bool anyInside = false;
                    for (int j = 0; j < indices.Count; j++)
                    {
                        int t = indices[j];
                        if (t == prev || t == curr || t == next) continue;
                        if (Cross(b - a, pts[t] - a) >= 0f && Cross(c - b, pts[t] - b) >= 0f && Cross(a - c, pts[t] - c) >= 0f)
                        { anyInside = true; break; }
                    }
                    if (!anyInside) { result.Add(prev); result.Add(curr); result.Add(next); indices.RemoveAt(i); clipped = true; break; }
                }
                if (!clipped) break;
            }
            if (indices.Count == 3) { result.Add(indices[0]); result.Add(indices[1]); result.Add(indices[2]); }
            return result;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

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

        private static Material CreateSimpleMat(string name, Color color, float smoothness)
        {
            return GetOrCreateMat(name, color, smoothness, true);
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness, bool instanced)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                mat.enableInstancing = instanced;
                AssetDatabase.CreateAsset(mat, path);
            }
            return mat;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Maps");
            EnsureFolder(ChunksFolder);
            EnsureFolder("Assets/Environment");
            EnsureFolder(TerrainFolder);
            EnsureFolder(MaterialsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int last = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, last));
            AssetDatabase.CreateFolder(path.Substring(0, last), path.Substring(last + 1));
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object v) && v is string s) return s;
            return string.Empty;
        }

        private static bool TryReadFeatures(string path, out List<object> features)
        {
            features = null;
            if (!File.Exists(path)) return false;
            string json;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs)) json = sr.ReadToEnd();
            if (!(MiniJson.Parse(json) is Dictionary<string, object> root) || !root.TryGetValue("features", out object fObj) || !(fObj is List<object> list)) return false;
            features = list;
            return true;
        }

        private static class MiniJson
        {
            public static object Parse(string json) { int i = 0; return ParseValue(json, ref i); }
            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length) return null;
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                return ParseNumber(s, ref i);
            }
            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(); i++;
                while (i < s.Length)
                {
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return dict; }
                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    object val = ParseValue(s, ref i);
                    if (key != null) dict[key] = val;
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }
                return dict;
            }
            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>(); i++;
                while (i < s.Length)
                {
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    list.Add(ParseValue(s, ref i));
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }
                return list;
            }
            private static string ParseString(string s, ref int i)
            {
                if (i >= s.Length || s[i] != '"') return null;
                i++; int start = i;
                while (i < s.Length)
                {
                    if (s[i] == '\\') { i += 2; continue; }
                    if (s[i] == '"') { string res = s.Substring(start, i - start); i++; return res; }
                    i++;
                }
                return s.Substring(start);
            }
            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                return double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
            private static void SkipWhitespace(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        }
    }
}
