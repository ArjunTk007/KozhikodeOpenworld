using UnityEditor;
using UnityEngine;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Applies EasyRoads3D asphalt &amp; normal textures to Kozhikode road materials only,
    /// and restores Layer_TropicalGrass back to the original Tex_TropicalGrass texture.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage18EasyRoadsTextureSwap
    {
        private const string PrefKey = "Kozhikode_EasyRoadsTextures_v2";

        private const string RoadAlbedoPath = "Assets/EasyRoads3D/textures/roads/road2Lane_A.tga";
        private const string RoadNormalPath = "Assets/EasyRoads3D/textures/roads/road_N.png";
        private const string DirtRoadAlbedoPath = "Assets/EasyRoads3D/textures/roads/dirtRoad_A.tga";

        static Stage18EasyRoadsTextureSwap()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            EditorApplication.delayCall += ApplyEasyRoadsTexturesOnce;
        }

        private static void ApplyEasyRoadsTexturesOnce()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += ApplyEasyRoadsTexturesOnce;
                return;
            }

            if (ApplyEasyRoadsRoadTexturesOnly())
            {
                EditorPrefs.SetBool(PrefKey, true);
            }
        }

        [MenuItem("Kozhikode/Apply EasyRoads Road Textures (Restore Grass)")]
        public static bool ApplyEasyRoadsRoadTexturesOnly()
        {
            Texture2D roadAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(RoadAlbedoPath);
            Texture2D roadNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(RoadNormalPath);
            Texture2D dirtAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(DirtRoadAlbedoPath);

            int updatedMaterials = 0;
            if (roadAlbedo != null)
            {
                string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials", "Assets/Environment" });
                for (int i = 0; i < matGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                    string low = path.ToLowerInvariant();

                    // Restore streetlight pole/bulb materials if previously matched by "street".
                    if (low.Contains("streetlight") || low.Contains("pole") || low.Contains("bulb"))
                    {
                        Material lampMat = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (lampMat != null)
                        {
                            if (lampMat.HasProperty("_BaseMap")) lampMat.SetTexture("_BaseMap", null);
                            if (lampMat.HasProperty("_MainTex")) lampMat.SetTexture("_MainTex", null);
                            if (lampMat.HasProperty("_BumpMap"))
                            {
                                lampMat.SetTexture("_BumpMap", null);
                                lampMat.DisableKeyword("_NORMALMAP");
                            }
                            if (low.Contains("bulb") && lampMat.HasProperty("_BaseColor"))
                            {
                                lampMat.SetColor("_BaseColor", new Color(1f, 0.9f, 0.65f, 1f));
                            }
                            else if (lampMat.HasProperty("_BaseColor"))
                            {
                                lampMat.SetColor("_BaseColor", new Color(0.28f, 0.30f, 0.33f, 1f));
                            }
                            EditorUtility.SetDirty(lampMat);
                        }
                        continue;
                    }

                    if (!low.Contains("road") && !low.Contains("asphalt") && !low.Contains("street") && !low.Contains("highway"))
                    {
                        continue;
                    }

                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) continue;

                    Texture2D targetTex = (low.Contains("dirt") || low.Contains("track") || low.Contains("unpaved")) && dirtAlbedo != null
                        ? dirtAlbedo
                        : roadAlbedo;

                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", targetTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", targetTex);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);

                    if (roadNormal != null && mat.HasProperty("_BumpMap"))
                    {
                        mat.SetTexture("_BumpMap", roadNormal);
                        mat.EnableKeyword("_NORMALMAP");
                    }

                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.22f);
                    EditorUtility.SetDirty(mat);
                    updatedMaterials++;
                }
            }

            // Restore Layer_TropicalGrass back to original Tex_TropicalGrass texture.
            int restoredLayers = 0;
            Texture2D originalGrass = FindOriginalGrassTexture();
            if (originalGrass != null)
            {
                string[] layerGuids = AssetDatabase.FindAssets("t:TerrainLayer", new[] { "Assets/Environment" });
                for (int i = 0; i < layerGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(layerGuids[i]);
                    if (!path.ToLowerInvariant().Contains("grass")) continue;

                    TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
                    if (layer == null) continue;

                    layer.diffuseTexture = originalGrass;
                    layer.tileSize = new Vector2(16f, 16f);
                    layer.smoothness = 0.05f;
                    EditorUtility.SetDirty(layer);
                    restoredLayers++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[EasyRoadsSwap] Applied EasyRoads textures to {updatedMaterials} road material(s) and restored {restoredLayers} grass TerrainLayer(s) to Tex_TropicalGrass!");
            return updatedMaterials > 0 || restoredLayers > 0;
        }

        private static Texture2D FindOriginalGrassTexture()
        {
            string[] guids = AssetDatabase.FindAssets("Tex_TropicalGrass t:Texture2D", new[] { "Assets/Environment" });
            if (guids.Length > 0)
            {
                return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
            return null;
        }
    }
}
