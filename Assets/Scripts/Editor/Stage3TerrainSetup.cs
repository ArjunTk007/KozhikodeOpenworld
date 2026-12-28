using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 3 setup: creates the first 1 km x 1 km coastal terrain chunk (Chunk 25),
    /// starter sand/tropical-grass textures, Arabian Sea water plane, and Kozhikode daylight.
    /// </summary>
    public static class Stage3TerrainSetup
    {
        private const int StarterChunkId = 25;
        private const string TerrainFolder = "Assets/Environment/Terrain";
        private const string TerrainTexturesFolder = "Assets/Environment/Terrain/Textures";
        private const string WaterFolder = "Assets/Environment/Water";

        [MenuItem("Kozhikode/Stage 3/Create Starter Coastal Terrain (Chunk 25)", false, 30)]
        public static void CreateStarterCoastalTerrain()
        {
            EnsureFolders();

            Transform worldRoot = GetOrCreateGroup("--- WORLD ---");
            Transform envRoot = GetOrCreateGroup("--- ENVIRONMENT ---");

            AttachGridVisualizer(worldRoot);

            TerrainLayer sandLayer = CreateTerrainLayer(
                "Layer_CoastalSand",
                "Tex_CoastalSand",
                new Color(0.76f, 0.67f, 0.50f, 1f),
                0.04f,
                14f);

            TerrainLayer grassLayer = CreateTerrainLayer(
                "Layer_TropicalGrass",
                "Tex_TropicalGrass",
                new Color(0.20f, 0.39f, 0.16f, 1f),
                0.06f,
                16f);

            TerrainData terrainData = CreateOrUpdateChunk25TerrainData(sandLayer, grassLayer);
            GameObject terrainGo = CreateOrReplaceChunk25TerrainObject(terrainData, worldRoot);

            CreateOrUpdateArabianSea(envRoot);
            ConfigureKozhikodeDaylight(envRoot);
            PositionCamerasOnChunk25(terrainGo);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeGameObject = terrainGo;
            Debug.Log("[KozhikodeOpenWorld] Stage 3 complete: Chunk 25 (1 km x 1 km coastal terrain), Arabian Sea plane, and Kozhikode daylight created.");
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Environment");
            EnsureFolder(TerrainFolder);
            EnsureFolder(TerrainTexturesFolder);
            EnsureFolder(WaterFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            int lastSlash = path.LastIndexOf('/');
            string parent = path.Substring(0, lastSlash);
            string name = path.Substring(lastSlash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static Transform GetOrCreateGroup(string name)
        {
            GameObject existing = GameObject.Find(name);
            if (existing != null)
            {
                return existing.transform;
            }

            return new GameObject(name).transform;
        }

        private static void AttachGridVisualizer(Transform worldRoot)
        {
            if (worldRoot.GetComponent<WorldGridVisualizer>() == null)
            {
                worldRoot.gameObject.AddComponent<WorldGridVisualizer>();
            }
        }

        private static TerrainLayer CreateTerrainLayer(
            string layerName,
            string textureName,
            Color baseColor,
            float noiseAmount,
            float tileSizeMeters)
        {
            string texPath = $"{TerrainTexturesFolder}/{textureName}.png";
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                tex = GenerateProceduralTexture(texPath, baseColor, noiseAmount);
            }

            string layerPath = $"{TerrainFolder}/{layerName}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, layerPath);
            }

            layer.diffuseTexture = tex;
            layer.tileSize = new Vector2(tileSizeMeters, tileSizeMeters);
            layer.smoothness = 0.05f;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static Texture2D GenerateProceduralTexture(string assetPath, Color baseColor, float noiseAmount)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 0.6f
                            + Mathf.PerlinNoise(x * 0.25f, y * 0.25f) * 0.4f;
                    float offset = (n - 0.5f) * 2f * noiseAmount;
                    pixels[y * size + x] = new Color(
                        Mathf.Clamp01(baseColor.r + offset),
                        Mathf.Clamp01(baseColor.g + offset),
                        Mathf.Clamp01(baseColor.b + offset),
                        1f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            System.IO.File.WriteAllBytes(assetPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static TerrainData CreateOrUpdateChunk25TerrainData(TerrainLayer sandLayer, TerrainLayer grassLayer)
        {
            string dataPath = $"{TerrainFolder}/Terrain_Chunk_{StarterChunkId:00}.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            const float maxHeight = 120f;
            const float seaFloorOffset = 6f; // World Y = -6m so Y=0 sea level sits cleanly above seabed.
            const int heightRes = 513;
            const int alphaRes = 512;

            data.heightmapResolution = heightRes;
            data.size = new Vector3(WorldGridConfig.ChunkSizeMeters, maxHeight, WorldGridConfig.ChunkSizeMeters);
            data.alphamapResolution = alphaRes;
            data.baseMapResolution = 512;
            data.terrainLayers = new[] { sandLayer, grassLayer };

            float[,] heights = new float[heightRes, heightRes];
            for (int z = 0; z < heightRes; z++)
            {
                float zNorm = z / (float)(heightRes - 1);
                float worldZ = zNorm * WorldGridConfig.ChunkSizeMeters;

                for (int x = 0; x < heightRes; x++)
                {
                    float xNorm = x / (float)(heightRes - 1);
                    float worldX = xNorm * WorldGridConfig.ChunkSizeMeters;

                    // Slight natural curve to the Kozhikode shoreline.
                    float coastCurve = Mathf.Sin(worldZ * 0.0045f) * 28f + Mathf.PerlinNoise(0.5f, worldZ * 0.003f) * 22f;
                    float distFromCoast = worldX - (110f + coastCurve);

                    float worldY;
                    if (distFromCoast < 0f)
                    {
                        // Slopes gently down into the Arabian Sea (-5.5m to 0m).
                        float t = Mathf.Clamp01(-distFromCoast / 140f);
                        worldY = Mathf.Lerp(0f, -5.5f, t);
                    }
                    else if (distFromCoast < 90f)
                    {
                        // Sandy beach rising to ~2.8m.
                        float t = distFromCoast / 90f;
                        worldY = Mathf.Lerp(0f, 2.8f, Mathf.SmoothStep(0f, 1f, t));
                    }
                    else if (distFromCoast < 420f)
                    {
                        // Flat coastal town/road belt (~2.8m to ~5.5m).
                        float t = (distFromCoast - 90f) / 330f;
                        float microNoise = (Mathf.PerlinNoise(worldX * 0.005f, worldZ * 0.005f) - 0.5f) * 1.4f;
                        worldY = Mathf.Lerp(2.8f, 5.5f, t) + microNoise;
                    }
                    else
                    {
                        // Gentle Kerala laterite hills inland (~5.5m to ~24m).
                        float t = Mathf.Clamp01((distFromCoast - 420f) / 480f);
                        float hills = Mathf.PerlinNoise(worldX * 0.0025f + 10f, worldZ * 0.0025f + 10f) * 18f
                                    + Mathf.PerlinNoise(worldX * 0.008f, worldZ * 0.008f) * 4f;
                        worldY = 5.5f + hills * Mathf.SmoothStep(0f, 1f, t);
                    }

                    heights[z, x] = Mathf.Clamp01((worldY + seaFloorOffset) / maxHeight);
                }
            }

            data.SetHeights(0, 0, heights);

            // Paint beach sand near low elevation (< 3.4m above sea level) and tropical grass inland.
            float[,,] splat = new float[alphaRes, alphaRes, 2];
            for (int z = 0; z < alphaRes; z++)
            {
                float zNorm = z / (float)(alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float xNorm = x / (float)(alphaRes - 1);
                    float worldY = data.GetInterpolatedHeight(xNorm, zNorm) - seaFloorOffset;
                    float grassWeight = Mathf.InverseLerp(2.4f, 4.0f, worldY);
                    splat[z, x, 0] = 1f - grassWeight;
                    splat[z, x, 1] = grassWeight;
                }
            }

            data.SetAlphamaps(0, 0, splat);
            EditorUtility.SetDirty(data);
            return data;
        }

        private static GameObject CreateOrReplaceChunk25TerrainObject(TerrainData terrainData, Transform worldRoot)
        {
            string terrainName = $"Chunk_{StarterChunkId:00}_Terrain";
            GameObject existing = GameObject.Find(terrainName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = terrainName;
            terrainGo.transform.SetParent(worldRoot, false);

            // Offset Y by -6m so Y = 0 aligns cleanly with Arabian Sea water level.
            Vector3 origin = WorldGridConfig.GetChunkWorldOrigin(StarterChunkId);
            terrainGo.transform.position = new Vector3(origin.x, -6f, origin.z);

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.groupingID = 1;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 800f;

            return terrainGo;
        }

        private static void CreateOrUpdateArabianSea(Transform envRoot)
        {
            const string seaName = "ArabianSea_Starter";
            GameObject sea = GameObject.Find(seaName);
            if (sea == null)
            {
                sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
                sea.name = seaName;
            }

            // Unity default Plane is 10m x 10m. Scale to cover West coast (X = -1500..250, Z = 0..8000).
            sea.transform.SetParent(envRoot, false);
            sea.transform.position = new Vector3(-625f, 0f, 4000f);
            sea.transform.localScale = new Vector3(175f, 1f, 800f);

            // Remove collider on visual ocean plane for now; buoyancy/water triggers come later.
            Collider col = sea.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }

            string matPath = $"{WaterFolder}/Mat_ArabianSea_Starter.mat";
            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (waterMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                waterMat = new Material(urpLit);
                AssetDatabase.CreateAsset(waterMat, matPath);
            }

            waterMat.SetColor("_BaseColor", new Color(0.05f, 0.30f, 0.38f, 0.82f));
            waterMat.SetFloat("_Smoothness", 0.88f);
            waterMat.SetFloat("_Metallic", 0.05f);
            waterMat.SetFloat("_Surface", 1f); // Transparent
            waterMat.SetOverrideTag("RenderType", "Transparent");
            waterMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            waterMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            waterMat.SetInt("_ZWrite", 0);
            waterMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            waterMat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(waterMat);

            MeshRenderer renderer = sea.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = waterMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void ConfigureKozhikodeDaylight(Transform envRoot)
        {
            Light sun = Object.FindFirstObjectByType<Light>();
            if (sun != null && sun.type == LightType.Directional)
            {
                sun.transform.SetParent(envRoot, true);
                sun.transform.rotation = Quaternion.Euler(42f, -125f, 0f);
                sun.color = new Color(1.0f, 0.96f, 0.89f);
                sun.intensity = 1.4f;
                sun.shadows = LightShadows.Soft;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.74f, 0.84f, 0.92f, 1f);
            RenderSettings.fogDensity = 0.0009f;
        }

        private static void PositionCamerasOnChunk25(GameObject terrainGo)
        {
            Camera mainCam = Camera.main;
            Vector3 lookTarget = new Vector3(140f, 2f, 4500f);
            Vector3 camPos = new Vector3(260f, 45f, 4280f);

            if (mainCam != null)
            {
                mainCam.transform.position = camPos;
                mainCam.transform.LookAt(lookTarget);
                mainCam.farClipPlane = 2500f;
            }

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(
                    lookTarget,
                    Quaternion.LookRotation((lookTarget - camPos).normalized),
                    320f);
            }
        }
    }
}
