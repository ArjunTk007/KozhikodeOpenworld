using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 5 tools: generates matching Kozhikode terrain chunks under your imported OSM footprint,
    /// converts roads.geojson into drivable 3D asphalt road meshes with colliders, and extrudes
    /// buildings.geojson into oriented 3D building meshes ready for player/vehicle navigation.
    /// </summary>
    public static class Stage5RoadsAndTerrainEditor
    {
        private const string ProcessedDataFolder = "Assets/Maps/ProcessedData";
        private const string TerrainFolder = "Assets/Environment/Terrain";
        private const string MaterialsFolder = "Assets/Materials";
        private const float SeaFloorOffset = 6f;
        private const float MaxTerrainHeight = 120f;

        [MenuItem("Kozhikode/Stage 5/Run Full Stage 5 (Terrains + Roads + Buildings)", false, 50)]
        public static void RunFullStage5()
        {
            GenerateCoreCityTerrains();
            BuildRoadsAndBuildingsFromGeoJson();
        }

        [MenuItem("Kozhikode/Stage 5/1. Generate Terrains Under Map Area", false, 51)]
        public static void GenerateCoreCityTerrains()
        {
            EnsureFolders();

            TerrainLayer sandLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_CoastalSand.terrainlayer");
            TerrainLayer grassLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_TropicalGrass.terrainlayer");

            if (sandLayer == null || grassLayer == null)
            {
                Debug.LogWarning("[KozhikodeStage5] Starter terrain layers not found. Running Stage 3 setup first...");
                Stage3TerrainSetup.CreateStarterCoastalTerrain();
                sandLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_CoastalSand.terrainlayer");
                grassLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{TerrainFolder}/Layer_TropicalGrass.terrainlayer");
            }

            // Cover Beach + Mananchira + SM Street + Railway Station + Kallai area (Chunks 25-27, 33-35, 41-43, 50-51).
            HashSet<int> targetChunks = CollectChunksFromGeoJson();
            targetChunks.Add(25);
            targetChunks.Add(26);
            targetChunks.Add(33);
            targetChunks.Add(34);
            targetChunks.Add(35);
            targetChunks.Add(41);
            targetChunks.Add(42);
            targetChunks.Add(43);

            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform terrainsRoot = worldRoot.transform.Find("City_Terrains");
            if (terrainsRoot == null)
            {
                terrainsRoot = new GameObject("City_Terrains").transform;
                terrainsRoot.SetParent(worldRoot.transform, false);
            }

            // Remove old standalone Chunk_25_Terrain if moving into City_Terrains to avoid duplicate overlap.
            GameObject oldChunk25 = GameObject.Find("Chunk_25_Terrain");
            if (oldChunk25 != null && oldChunk25.transform.parent != terrainsRoot)
            {
                UnityEngine.Object.DestroyImmediate(oldChunk25);
            }

            Dictionary<int, Terrain> spawned = new Dictionary<int, Terrain>();
            foreach (int chunkId in targetChunks)
            {
                if (chunkId < 1 || chunkId > WorldGridConfig.TotalChunks)
                {
                    continue;
                }

                TerrainData data = CreateOrUpdateChunkTerrainData(chunkId, sandLayer, grassLayer);
                Terrain t = CreateOrReplaceChunkTerrain(chunkId, data, terrainsRoot);
                spawned[chunkId] = t;
            }

            // Link neighbors so adjacent 1 km chunks stitch seamlessly.
            foreach (var kvp in spawned)
            {
                var (col, rowFromNorth) = WorldGridConfig.GetGridCoords(kvp.Key);
                spawned.TryGetValue(WorldGridConfig.GetChunkId(col - 1, rowFromNorth), out Terrain left);
                spawned.TryGetValue(WorldGridConfig.GetChunkId(col + 1, rowFromNorth), out Terrain right);
                spawned.TryGetValue(WorldGridConfig.GetChunkId(col, rowFromNorth - 1), out Terrain top);
                spawned.TryGetValue(WorldGridConfig.GetChunkId(col, rowFromNorth + 1), out Terrain bottom);
                kvp.Value.SetNeighbors(left, top, right, bottom);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[KozhikodeStage5] Generated {spawned.Count} seamless 1 km x 1 km terrain chunk(s).");
        }

        [MenuItem("Kozhikode/Stage 5/2. Build Drivable Roads & 3D Buildings", false, 52)]
        public static void BuildRoadsAndBuildingsFromGeoJson()
        {
            EnsureFolders();

            string roadsPath = Path.Combine(ProcessedDataFolder, "roads.geojson");
            string buildingsPath = Path.Combine(ProcessedDataFolder, "buildings.geojson");

            if (!File.Exists(roadsPath) && !File.Exists(buildingsPath))
            {
                Debug.LogWarning("[KozhikodeStage5] No roads.geojson or buildings.geojson found in Assets/Maps/ProcessedData.");
                return;
            }

            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");

            // Hide raw Stage 4 preview overlay so it doesn't overlap our 3D meshes.
            Transform previewOverlay = worldRoot.transform.Find("GeoJSON_Overlay");
            if (previewOverlay != null)
            {
                previewOverlay.gameObject.SetActive(false);
            }

            int roadMeshes = 0;
            if (TryReadGeoJsonFeatures(roadsPath, out List<object> roadFeatures))
            {
                roadMeshes = BuildRoadMeshes(worldRoot.transform, roadFeatures);
            }

            int buildingMeshes = 0;
            if (TryReadGeoJsonFeatures(buildingsPath, out List<object> buildingFeatures))
            {
                buildingMeshes = BuildExtrudedBuildings(worldRoot.transform, buildingFeatures);
            }

            // Focus Scene View on Mananchira / SM Street (around Crown Theatre / Town Hall).
            Vector3 focusTarget = KozhikodeGeoReference.LatLonToUnity(11.2537, 75.7769);
            focusTarget.y = SampleGroundHeight(focusTarget);
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(
                    focusTarget,
                    Quaternion.Euler(35f, 35f, 0f),
                    350f);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[KozhikodeStage5] Built {roadMeshes} drivable road meshes and {buildingMeshes} extruded 3D buildings.");
        }

        private static HashSet<int> CollectChunksFromGeoJson()
        {
            HashSet<int> chunks = new HashSet<int>();
            string[] candidatePaths =
            {
                Path.Combine(ProcessedDataFolder, "roads.geojson"),
                Path.Combine(ProcessedDataFolder, "buildings.geojson")
            };

            foreach (string path in candidatePaths)
            {
                if (!TryReadGeoJsonFeatures(path, out List<object> features))
                {
                    continue;
                }

                foreach (object fObj in features)
                {
                    if (!(fObj is Dictionary<string, object> feature) ||
                        !feature.TryGetValue("geometry", out object gObj) ||
                        !(gObj is Dictionary<string, object> geom) ||
                        !geom.TryGetValue("coordinates", out object coords))
                    {
                        continue;
                    }

                    CollectChunksRecursive(coords, chunks);
                }
            }

            return chunks;
        }

        private static void CollectChunksRecursive(object node, HashSet<int> chunks)
        {
            if (!(node is List<object> list) || list.Count == 0)
            {
                return;
            }

            if (list.Count >= 2 && list[0] is double lon && list[1] is double lat)
            {
                Vector3 pos = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                int id = WorldGridConfig.WorldToChunkId(pos);
                if (id != -1)
                {
                    chunks.Add(id);
                }
                return;
            }

            foreach (object child in list)
            {
                CollectChunksRecursive(child, chunks);
            }
        }

        private static TerrainData CreateOrUpdateChunkTerrainData(int chunkId, TerrainLayer sandLayer, TerrainLayer grassLayer)
        {
            string dataPath = $"{TerrainFolder}/Terrain_Chunk_{chunkId:00}.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            const int heightRes = 257; // Lightweight for 8GB RAM across multiple chunks (~264 KB each).
            const int alphaRes = 256;

            data.heightmapResolution = heightRes;
            data.size = new Vector3(WorldGridConfig.ChunkSizeMeters, MaxTerrainHeight, WorldGridConfig.ChunkSizeMeters);
            data.alphamapResolution = alphaRes;
            data.baseMapResolution = 256;
            data.terrainLayers = new[] { sandLayer, grassLayer };

            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);
            float[,] heights = new float[heightRes, heightRes];

            for (int z = 0; z < heightRes; z++)
            {
                float worldZ = origin.z + (z / (float)(heightRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                for (int x = 0; x < heightRes; x++)
                {
                    float worldX = origin.x + (x / (float)(heightRes - 1)) * WorldGridConfig.ChunkSizeMeters;
                    float worldY = EvaluateKozhikodeElevation(worldX, worldZ);
                    heights[z, x] = Mathf.Clamp01((worldY + SeaFloorOffset) / MaxTerrainHeight);
                }
            }

            data.SetHeights(0, 0, heights);

            float[,,] splat = new float[alphaRes, alphaRes, 2];
            for (int z = 0; z < alphaRes; z++)
            {
                float zNorm = z / (float)(alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float xNorm = x / (float)(alphaRes - 1);
                    float worldY = data.GetInterpolatedHeight(xNorm, zNorm) - SeaFloorOffset;
                    float grassWeight = Mathf.InverseLerp(2.3f, 3.6f, worldY);
                    splat[z, x, 0] = 1f - grassWeight;
                    splat[z, x, 1] = grassWeight;
                }
            }

            data.SetAlphamaps(0, 0, splat);
            EditorUtility.SetDirty(data);
            return data;
        }

        private static float EvaluateKozhikodeElevation(float worldX, float worldZ)
        {
            // Kozhikode Beach coastline curves gently inland toward the south (Beach Road ~75.771 E -> ~1630m).
            float southFactor = Mathf.InverseLerp(5000f, 1000f, worldZ);
            float coastX = Mathf.Lerp(140f, 1280f, southFactor) + Mathf.Sin(worldZ * 0.003f) * 35f;
            float distFromCoast = worldX - coastX;

            if (distFromCoast < 0f)
            {
                float t = Mathf.Clamp01(-distFromCoast / 160f);
                return Mathf.Lerp(0f, -5.5f, t);
            }

            if (distFromCoast < 95f)
            {
                float t = distFromCoast / 95f;
                return Mathf.Lerp(0f, 3.2f, Mathf.SmoothStep(0f, 1f, t));
            }

            // Smooth coastal urban plateau (keeps roads/buildings clean and drivable without steep slopes).
            float urbanRolling = (Mathf.PerlinNoise(worldX * 0.0018f, worldZ * 0.0018f) - 0.5f) * 1.8f;
            if (distFromCoast < 2200f)
            {
                return 3.8f + urbanRolling;
            }

            // Gentle inland Kerala laterite hills further east.
            float hillMask = Mathf.Clamp01((distFromCoast - 2200f) / 1200f);
            float hills = Mathf.PerlinNoise(worldX * 0.0022f + 12f, worldZ * 0.0022f + 12f) * 16f;
            return 3.8f + urbanRolling + hills * Mathf.SmoothStep(0f, 1f, hillMask);
        }

        private static Terrain CreateOrReplaceChunkTerrain(int chunkId, TerrainData data, Transform parent)
        {
            string name = $"Chunk_{chunkId:00}_Terrain";
            Transform existing = parent.Find(name);
            if (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = name;
            go.transform.SetParent(parent, false);
            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(chunkId);
            go.transform.position = new Vector3(origin.x, -SeaFloorOffset, origin.z);

            Terrain t = go.GetComponent<Terrain>();
            t.drawInstanced = true;
            t.groupingID = 1;
            t.heightmapPixelError = 5f;
            t.basemapDistance = 700f;
            return t;
        }

        private static int BuildRoadMeshes(Transform worldRoot, List<object> features)
        {
            Transform old = worldRoot.Find("Kozhikode_Roads");
            if (old != null)
            {
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            GameObject roadsRoot = new GameObject("Kozhikode_Roads");
            roadsRoot.transform.SetParent(worldRoot, false);

            Material asphaltMat = GetOrCreateRoadMaterial(
                "Mat_KeralaAsphaltRoad",
                "Tex_KeralaAsphaltRoad",
                new Color(0.18f, 0.19f, 0.21f, 1f),
                drawCenterDash: true);

            Material pedestrianMat = GetOrCreateRoadMaterial(
                "Mat_SMStreetPaving",
                "Tex_SMStreetPaving",
                new Color(0.46f, 0.42f, 0.37f, 1f),
                drawCenterDash: false);

            int count = 0;
            foreach (object fObj in features)
            {
                if (!(fObj is Dictionary<string, object> feature) ||
                    !feature.TryGetValue("geometry", out object geomObj) ||
                    !(geomObj is Dictionary<string, object> geom))
                {
                    continue;
                }

                string geomType = GetStringProp(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj))
                {
                    continue;
                }

                Dictionary<string, object> props = feature.TryGetValue("properties", out object pObj)
                    ? pObj as Dictionary<string, object>
                    : null;

                string roadName = GetStringProp(props, "name");
                string highwayType = GetStringProp(props, "highway");
                GetRoadSpec(highwayType, out float width, out float heightOffset, out bool isPedestrian);
                Material mat = isPedestrian ? pedestrianMat : asphaltMat;

                if (geomType == "LineString")
                {
                    if (CreateRoadRibbon(coordsObj as List<object>, roadsRoot.transform, mat, roadName, highwayType, width, heightOffset, ref count))
                    {
                    }
                }
                else if (geomType == "MultiLineString" && coordsObj is List<object> lines)
                {
                    foreach (object line in lines)
                    {
                        CreateRoadRibbon(line as List<object>, roadsRoot.transform, mat, roadName, highwayType, width, heightOffset, ref count);
                    }
                }
            }

            return count;
        }

        private static void GetRoadSpec(string highwayType, out float width, out float heightOffset, out bool isPedestrian)
        {
            isPedestrian = false;
            switch (highwayType)
            {
                case "trunk":
                case "primary":
                case "primary_link":
                    width = 17.5f;
                    heightOffset = 0.12f;
                    break;
                case "secondary":
                case "secondary_link":
                    width = 14.5f;
                    heightOffset = 0.10f;
                    break;
                case "tertiary":
                case "tertiary_link":
                    width = 11.5f;
                    heightOffset = 0.08f;
                    break;
                case "pedestrian":
                case "footway":
                    width = 8.5f;
                    heightOffset = 0.09f;
                    isPedestrian = true;
                    break;
                default:
                    width = 8.5f;
                    heightOffset = 0.06f;
                    break;
            }
        }

        private static bool CreateRoadRibbon(
            List<object> coordList,
            Transform parent,
            Material mat,
            string roadName,
            string highwayType,
            float width,
            float heightOffset,
            ref int count)
        {
            if (coordList == null || coordList.Count < 2)
            {
                return false;
            }

            List<Vector3> pts = new List<Vector3>(coordList.Count);
            bool anyInside = false;

            foreach (object cObj in coordList)
            {
                if (!TryReadLonLat(cObj, out double lon, out double lat))
                {
                    continue;
                }

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                if (WorldGridConfig.WorldToChunkId(p) != -1)
                {
                    anyInside = true;
                }

                p.y = SampleGroundHeight(p) + heightOffset;
                if (pts.Count == 0 || Vector3.Distance(pts[pts.Count - 1], p) > 0.3f)
                {
                    pts.Add(p);
                }
            }

            if (!anyInside || pts.Count < 2)
            {
                return false;
            }

            int vertCount = pts.Count * 2;
            Vector3[] vertices = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            int[] triangles = new int[(pts.Count - 1) * 6];

            float halfW = width * 0.5f;
            float accumulatedDist = 0f;

            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0)
                {
                    accumulatedDist += Vector3.Distance(pts[i - 1], pts[i]);
                }

                Vector3 forward;
                if (i == 0)
                {
                    forward = pts[1] - pts[0];
                }
                else if (i == pts.Count - 1)
                {
                    forward = pts[i] - pts[i - 1];
                }
                else
                {
                    forward = (pts[i + 1] - pts[i - 1]);
                }

                forward.y = 0f;
                if (forward.sqrMagnitude < 0.0001f)
                {
                    forward = Vector3.forward;
                }
                forward.Normalize();

                Vector3 right = new Vector3(forward.z, 0f, -forward.x) * halfW;
                vertices[i * 2] = pts[i] - right;
                vertices[i * 2 + 1] = pts[i] + right;

                float v = accumulatedDist / 8f;
                uvs[i * 2] = new Vector2(0f, v);
                uvs[i * 2 + 1] = new Vector2(1f, v);
            }

            for (int i = 0; i < pts.Count - 1; i++)
            {
                int v0 = i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;

                int tri = i * 6;
                triangles[tri] = v0;
                triangles[tri + 1] = v2;
                triangles[tri + 2] = v1;
                triangles[tri + 3] = v1;
                triangles[tri + 4] = v2;
                triangles[tri + 5] = v3;
            }

            count++;
            string cleanName = string.IsNullOrEmpty(roadName)
                ? $"Road_{count:0000}_{highwayType}"
                : $"Road_{count:0000}_{roadName}";

            Mesh mesh = new Mesh { name = cleanName };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject(cleanName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return true;
        }

        private static int BuildExtrudedBuildings(Transform worldRoot, List<object> features)
        {
            Transform old = worldRoot.Find("Kozhikode_Buildings");
            if (old != null)
            {
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            }

            GameObject buildingsRoot = new GameObject("Kozhikode_Buildings");
            buildingsRoot.transform.SetParent(worldRoot, false);

            Material[] wallPalette =
            {
                GetOrCreateSimpleMaterial("Mat_KeralaWall_Cream", new Color(0.87f, 0.83f, 0.75f, 1f)),
                GetOrCreateSimpleMaterial("Mat_KeralaWall_Ochre", new Color(0.84f, 0.72f, 0.54f, 1f)),
                GetOrCreateSimpleMaterial("Mat_KeralaWall_Terracotta", new Color(0.76f, 0.50f, 0.41f, 1f)),
                GetOrCreateSimpleMaterial("Mat_KeralaWall_White", new Color(0.90f, 0.90f, 0.89f, 1f))
            };

            int count = 0;
            foreach (object fObj in features)
            {
                if (!(fObj is Dictionary<string, object> feature) ||
                    !feature.TryGetValue("geometry", out object geomObj) ||
                    !(geomObj is Dictionary<string, object> geom))
                {
                    continue;
                }

                string geomType = GetStringProp(geom, "type");
                if (!geom.TryGetValue("coordinates", out object coordsObj))
                {
                    continue;
                }

                Dictionary<string, object> props = feature.TryGetValue("properties", out object pObj)
                    ? pObj as Dictionary<string, object>
                    : null;

                string bName = GetStringProp(props, "name");
                float height = DetermineBuildingHeight(props);
                Material mat = wallPalette[count % wallPalette.Length];

                if (geomType == "Polygon" && coordsObj is List<object> rings && rings.Count > 0)
                {
                    CreateExtrudedBuilding(rings[0] as List<object>, buildingsRoot.transform, mat, bName, height, ref count);
                }
                else if (geomType == "MultiPolygon" && coordsObj is List<object> polys)
                {
                    foreach (object poly in polys)
                    {
                        if (poly is List<object> polyRings && polyRings.Count > 0)
                        {
                            CreateExtrudedBuilding(polyRings[0] as List<object>, buildingsRoot.transform, mat, bName, height, ref count);
                        }
                    }
                }
            }

            return count;
        }

        private static float DetermineBuildingHeight(Dictionary<string, object> props)
        {
            if (props != null)
            {
                string levelsStr = GetStringProp(props, "building:levels");
                if (float.TryParse(levelsStr, NumberStyles.Float, CultureInfo.InvariantCulture, out float levels) && levels > 0)
                {
                    return Mathf.Clamp(levels * 3.4f, 4f, 45f);
                }

                string amenity = GetStringProp(props, "amenity");
                string building = GetStringProp(props, "building");
                if (amenity == "cinema" || amenity == "townhall" || building == "hospital")
                {
                    return 11f;
                }
            }

            return 7f;
        }

        private static void CreateExtrudedBuilding(
            List<object> ring,
            Transform parent,
            Material mat,
            string bName,
            float height,
            ref int count)
        {
            if (ring == null || ring.Count < 3)
            {
                return;
            }

            List<Vector2> poly2D = new List<Vector2>();
            foreach (object cObj in ring)
            {
                if (!TryReadLonLat(cObj, out double lon, out double lat))
                {
                    continue;
                }

                Vector3 p = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 v2 = new Vector2(p.x, p.z);
                if (poly2D.Count == 0 || Vector2.Distance(poly2D[poly2D.Count - 1], v2) > 0.2f)
                {
                    poly2D.Add(v2);
                }
            }

            if (poly2D.Count > 2 && Vector2.Distance(poly2D[0], poly2D[poly2D.Count - 1]) < 0.2f)
            {
                poly2D.RemoveAt(poly2D.Count - 1);
            }

            if (poly2D.Count < 3)
            {
                return;
            }

            Vector2 center2D = Vector2.zero;
            foreach (Vector2 v in poly2D)
            {
                center2D += v;
            }
            center2D /= poly2D.Count;

            Vector3 centerWorld = new Vector3(center2D.x, 0f, center2D.y);
            if (WorldGridConfig.WorldToChunkId(centerWorld) == -1)
            {
                return;
            }

            // Sink foundation slightly (-0.4m) so sloped ground never leaves buildings floating.
            float minGroundY = float.MaxValue;
            foreach (Vector2 v in poly2D)
            {
                float gy = SampleGroundHeight(new Vector3(v.x, 0f, v.y));
                if (gy < minGroundY)
                {
                    minGroundY = gy;
                }
            }
            float baseY = minGroundY - 0.4f;
            float roofY = SampleGroundHeight(centerWorld) + height;

            // Ensure counter-clockwise winding in (x, z) for upward roof & outward walls.
            if (ComputeSignedArea(poly2D) < 0f)
            {
                poly2D.Reverse();
            }

            // Convert polygon vertices to local space around (center2D.x, baseY, center2D.y).
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();

            int n = poly2D.Count;
            // Side walls (4 verts per edge for crisp flat-shaded normals).
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly2D[i] - center2D;
                Vector2 b = poly2D[(i + 1) % n] - center2D;
                float edgeLen = Vector2.Distance(a, b);
                float wallH = roofY - baseY;

                int idx = verts.Count;
                verts.Add(new Vector3(a.x, 0f, a.y));
                verts.Add(new Vector3(b.x, 0f, b.y));
                verts.Add(new Vector3(b.x, wallH, b.y));
                verts.Add(new Vector3(a.x, wallH, a.y));

                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(edgeLen * 0.25f, 0f));
                uvs.Add(new Vector2(edgeLen * 0.25f, wallH * 0.25f));
                uvs.Add(new Vector2(0f, wallH * 0.25f));

                // Outward-facing clockwise winding in Unity's left-handed space for CCW XZ footprint.
                tris.Add(idx);
                tris.Add(idx + 2);
                tris.Add(idx + 1);
                tris.Add(idx);
                tris.Add(idx + 3);
                tris.Add(idx + 2);
            }

            // Roof cap via ear-clipping triangulation.
            List<int> roofTris = TriangulatePolygon(poly2D);
            if (roofTris.Count >= 3)
            {
                int roofOffset = verts.Count;
                float wallH = roofY - baseY;
                for (int i = 0; i < n; i++)
                {
                    Vector2 local = poly2D[i] - center2D;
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

            count++;
            string label = string.IsNullOrEmpty(bName)
                ? $"Building_{count:0000}"
                : $"Building_{count:0000}_{bName}";

            Mesh mesh = new Mesh { name = label };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject(label);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(center2D.x, baseY, center2D.y);
            go.isStatic = true; // Enables baked lighting & static batching / occlusion later.
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static float ComputeSignedArea(List<Vector2> pts)
        {
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[(i + 1) % pts.Count];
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
                    int prev = indices[(i - 1 + indices.Count) % indices.Count];
                    int curr = indices[i];
                    int next = indices[(i + 1) % indices.Count];

                    Vector2 a = pts[prev];
                    Vector2 b = pts[curr];
                    Vector2 c = pts[next];

                    if (Cross(b - a, c - a) <= 0f)
                    {
                        continue;
                    }

                    bool containsAny = false;
                    for (int j = 0; j < indices.Count; j++)
                    {
                        int testIdx = indices[j];
                        if (testIdx == prev || testIdx == curr || testIdx == next) continue;
                        if (PointInTriangle(pts[testIdx], a, b, c))
                        {
                            containsAny = true;
                            break;
                        }
                    }

                    if (!containsAny)
                    {
                        result.Add(prev);
                        result.Add(curr);
                        result.Add(next);
                        indices.RemoveAt(i);
                        clipped = true;
                        break;
                    }
                }

                if (!clipped)
                {
                    break;
                }
            }

            if (indices.Count == 3)
            {
                result.Add(indices[0]);
                result.Add(indices[1]);
                result.Add(indices[2]);
            }

            return result;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float c1 = Cross(b - a, p - a);
            float c2 = Cross(c - b, p - b);
            float c3 = Cross(a - c, p - c);
            return c1 >= 0f && c2 >= 0f && c3 >= 0f;
        }

        private static Material GetOrCreateRoadMaterial(string matName, string texName, Color baseColor, bool drawCenterDash)
        {
            string matPath = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat != null)
            {
                return mat;
            }

            string texPath = $"{MaterialsFolder}/{texName}.png";
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                tex = GenerateRoadTexture(texPath, baseColor, drawCenterDash);
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(lit);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.15f);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
        }

        private static Texture2D GenerateRoadTexture(string assetPath, Color baseColor, bool drawCenterDash)
        {
            const int w = 128;
            const int h = 128;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            Color[] pixels = new Color[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float grain = (Mathf.PerlinNoise(x * 0.35f, y * 0.35f) - 0.5f) * 0.05f;
                    Color c = new Color(
                        Mathf.Clamp01(baseColor.r + grain),
                        Mathf.Clamp01(baseColor.g + grain),
                        Mathf.Clamp01(baseColor.b + grain),
                        1f);

                    // Crisp white shoulder edges (Indian highway / city road markings).
                    if (drawCenterDash)
                    {
                        if (x >= 4 && x <= 7 || x >= w - 8 && x <= w - 5)
                        {
                            c = new Color(0.86f, 0.86f, 0.84f, 1f);
                        }
                        else if (x >= w / 2 - 2 && x <= w / 2 + 1 && (y % 64) < 34)
                        {
                            c = new Color(0.92f, 0.86f, 0.45f, 1f);
                        }
                    }

                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 8;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material GetOrCreateSimpleMaterial(string matName, Color color)
        {
            string matPath = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat != null)
            {
                return mat;
            }

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(lit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
        }

        private static bool TryReadGeoJsonFeatures(string path, out List<object> features)
        {
            features = null;
            if (!File.Exists(path))
            {
                return false;
            }

            string json;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(fs))
                {
                    json = reader.ReadToEnd();
                }
            }
            catch (IOException ex)
            {
                Debug.LogWarning($"[KozhikodeStage5] Could not read {path}: {ex.Message}");
                return false;
            }

            if (!(MiniJson.Parse(json) is Dictionary<string, object> root) ||
                !root.TryGetValue("features", out object fObj) ||
                !(fObj is List<object> list))
            {
                return false;
            }

            features = list;
            return true;
        }

        private static bool TryReadLonLat(object coordObj, out double lon, out double lat)
        {
            lon = 0;
            lat = 0;
            if (coordObj is List<object> pair && pair.Count >= 2 &&
                pair[0] is double dLon && pair[1] is double dLat)
            {
                lon = dLon;
                lat = dLat;
                return true;
            }
            return false;
        }

        private static string GetStringProp(Dictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out object val) && val is string s)
            {
                return s;
            }
            return string.Empty;
        }

        private static float SampleGroundHeight(Vector3 worldPos)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 tPos = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (worldPos.x >= tPos.x && worldPos.x <= tPos.x + size.x &&
                    worldPos.z >= tPos.z && worldPos.z <= tPos.z + size.z)
                {
                    return terrain.SampleHeight(worldPos) + tPos.y;
                }
            }

            return EvaluateKozhikodeElevation(worldPos.x, worldPos.z);
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Environment");
            EnsureFolder(TerrainFolder);
            EnsureFolder(MaterialsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int lastSlash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, lastSlash));
            AssetDatabase.CreateFolder(path.Substring(0, lastSlash), path.Substring(lastSlash + 1));
        }

        private static class MiniJson
        {
            public static object Parse(string json)
            {
                int i = 0;
                return ParseValue(json, ref i);
            }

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
                var dict = new Dictionary<string, object>();
                i++;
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
                var list = new List<object>();
                i++;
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
                i++;
                int start = i;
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
                string token = s.Substring(start, i - start);
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }
        }
    }
}
