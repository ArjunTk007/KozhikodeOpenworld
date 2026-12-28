using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Builds and places the Kozhikode KSRTC Bus Terminal Complex (KTDFC Twin Towers, Mavoor Rd)
    /// from Assets/Art/Buildings/KSRTCBusStand/Kozhikode_KSRTC_Bus_Stand.fbx.
    /// - Enforces preserveHierarchy=true so Blender root orientation stays intact
    /// - Generates accurate static MeshColliders on ground concourse, ramps, stairs, podium, columns &amp; towers
    ///   so KSRTC buses drive right through the magenta-column terminal and players can climb ramps &amp; stairs!
    /// </summary>
    public static class Stage27KsrtcBusStandSetup
    {
        private const string BusStandFbxPath = "Assets/Art/Buildings/KSRTCBusStand/Kozhikode_KSRTC_Bus_Stand.fbx";
        private const string BusStandPrefabPath = "Assets/Prefabs/Buildings/Kozhikode_KSRTC_Bus_Stand.prefab";

        // Real-world GPS anchor for Kozhikode KSRTC Bus Stand (Mavoor Road)
        private const double KsrtcLat = 11.2578;
        private const double KsrtcLon = 75.7850;

        [MenuItem("Kozhikode/Stage 27/Build & Place KSRTC Bus Stand (Mavoor Rd)", false, 270)]
        public static void BuildAndPlaceKsrtcBusStand()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ModelImporter mi = AssetImporter.GetAtPath(BusStandFbxPath) as ModelImporter;
            if (mi != null && !mi.preserveHierarchy)
            {
                mi.preserveHierarchy = true;
                mi.SaveAndReimport();
            }
            AssetDatabase.ImportAsset(BusStandFbxPath, ImportAssetOptions.ForceUpdate);

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BusStandFbxPath);
            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog(
                    "KSRTC Bus Stand FBX Missing",
                    $"Could not find {BusStandFbxPath}. Run BlenderSource/build_ksrtc_bus_stand.py first.",
                    "OK");
                return;
            }

            GameObject prefabAsset = BuildPrefab(modelAsset);
            if (prefabAsset == null) return;

            // Remove any previous copy of this landmark prefab before placing the new one.
            GameObject existing = GameObject.Find("Kozhikode_KSRTC_Bus_Stand");
            if (existing != null) Object.DestroyImmediate(existing);

            Vector3 pos = KozhikodeGeoReference.LatLonToUnity(KsrtcLat, KsrtcLon);
            if (Physics.Raycast(new Vector3(pos.x, 120f, pos.z), Vector3.down, out RaycastHit hit, 240f, ~0, QueryTriggerInteraction.Ignore))
            {
                pos.y = hit.point.y;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.name = "Kozhikode_KSRTC_Bus_Stand";
            instance.transform.SetPositionAndRotation(pos, Quaternion.identity);
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[Stage27KSRTC] Built {BusStandPrefabPath} and placed at Mavoor Rd ({pos}).");
        }

        private static GameObject BuildPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BusStandPrefabPath) ?? "Assets/Prefabs/Buildings");

            GameObject root = new GameObject("Kozhikode_KSRTC_Bus_Stand");
            root.isStatic = true;

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(root.transform, false);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            int colCount = 0;

            foreach (MeshFilter mf in visuals.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                GameObject go = mf.gameObject;
                go.isStatic = true;

                // Upgrade legacy Standard materials to URP Lit cleanly (preserving base + emission maps).
                if (urpLit != null && go.TryGetComponent(out Renderer r))
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m != null && m.shader != null && m.shader.name == "Standard")
                        {
                            Color c = m.color;
                            Texture tex = m.mainTexture;
                            bool hasEm = m.HasProperty("_EmissionColor");
                            Color emCol = hasEm ? m.GetColor("_EmissionColor") : Color.black;
                            Texture emTex = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;
                            m.shader = urpLit;
                            m.SetColor("_BaseColor", c);
                            if (tex != null) m.SetTexture("_BaseMap", tex);
                            if (hasEm && (emCol.maxColorComponent > 0.01f || emTex != null))
                            {
                                m.EnableKeyword("_EMISSION");
                                m.SetColor("_EmissionColor", emCol);
                                if (emTex != null) m.SetTexture("_EmissionMap", emTex);
                            }
                        }
                    }
                }

                // Skip thin decals/paint lines/foliage/window panes/hanging signs for clean lightweight colliders (RTX 3050 friendly).
                string nm = go.name;
                if (nm.Contains("Decal") || nm.Contains("Line") || nm.Contains("BayLight")
                    || nm.Contains("LobbyLight") || nm.Contains("StallGlow") || nm.Contains("SnackGlow")
                    || nm.Contains("Bush") || nm.Contains("Soil") || nm.Contains("Leaf") || nm.Contains("Mullion")
                    || nm.Contains("WinF_") || nm.Contains("WinB_") || nm.Contains("WinL_") || nm.Contains("WinR_")
                    || nm.Contains("Zebra") || nm.Contains("Skylight") || nm.Contains("HipRidge")
                    || nm.Contains("HangingSign") || nm.Contains("DepartureBoard") || nm.Contains("EnquirySign")
                    || nm.Contains("GlassDoorOpen") || nm.Contains("HandleOpen") || nm.Contains("StallGlass")
                    || nm.Contains("Stool") || nm.Contains("Monitor") || nm.Contains("TileInlay"))
                {
                    continue;
                }

                if (go.GetComponent<Collider>() == null)
                {
                    MeshCollider mc = go.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    colCount++;
                }
            }

            // Ground cleanly to Y = 0 on the main ground slab.
            Transform groundSlab = FindDeepChild(visuals.transform, "Ground_TerminalSlab");
            if (groundSlab != null && groundSlab.TryGetComponent(out Renderer sr))
            {
                visuals.transform.position += new Vector3(0f, -sr.bounds.max.y, 0f);
            }

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, BusStandPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Stage27KSRTC] Saved prefab with {colCount} static MeshColliders.");
            return saved;
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform f = FindDeepChild(root.GetChild(i), exactName);
                if (f != null) return f;
            }
            return null;
        }
    }
}
