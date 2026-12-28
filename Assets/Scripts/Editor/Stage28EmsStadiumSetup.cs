using System.IO;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Builds and places the weathered 1977 EMS Corporation Stadium (Rajaji Rd, Kozhikode)
    /// from Assets/Art/Buildings/EMSStadium/Kozhikode_EMS_Stadium.fbx.
    /// - Enforces preserveHierarchy=true so Blender root orientation stays intact
    /// - Upgrades legacy Standard materials to URP Lit (preserving base + alpha + emission maps)
    /// - Generates clean static MeshColliders on ground base, pitch, laterite ring, galleries, towers &amp; floodlights
    ///   while skipping thin nets, decals, flags, ad ribbons &amp; temporary chair rows for fast RTX 3050 gameplay.
    /// </summary>
    public static class Stage28EmsStadiumSetup
    {
        private const string StadiumFbxPath = "Assets/Art/Buildings/EMSStadium/Kozhikode_EMS_Stadium.fbx";
        private const string StadiumPrefabPath = "Assets/Prefabs/Buildings/Kozhikode_EMS_Stadium.prefab";

        // Real-world GPS anchor for EMS Corporation Stadium (Rajaji Rd, Kozhikode)
        private const double EmsLat = 11.2564;
        private const double EmsLon = 75.7853;

        [MenuItem("Kozhikode/Stage 28/Build & Place EMS Stadium (Rajaji Rd)", false, 280)]
        public static void BuildAndPlaceEmsStadium()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ModelImporter mi = AssetImporter.GetAtPath(StadiumFbxPath) as ModelImporter;
            if (mi != null && !mi.preserveHierarchy)
            {
                mi.preserveHierarchy = true;
                mi.SaveAndReimport();
            }
            AssetDatabase.ImportAsset(StadiumFbxPath, ImportAssetOptions.ForceUpdate);

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(StadiumFbxPath);
            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog(
                    "EMS Stadium FBX Missing",
                    $"Could not find {StadiumFbxPath}. Run BlenderSource/build_ems_stadium.py first.",
                    "OK");
                return;
            }

            GameObject prefabAsset = BuildPrefab(modelAsset);
            if (prefabAsset == null) return;

            GameObject existing = GameObject.Find("Kozhikode_EMS_Stadium");
            if (existing != null) Object.DestroyImmediate(existing);

            Vector3 pos = KozhikodeGeoReference.LatLonToUnity(EmsLat, EmsLon);
            if (Physics.Raycast(new Vector3(pos.x, 120f, pos.z), Vector3.down, out RaycastHit hit, 240f, ~0, QueryTriggerInteraction.Ignore))
            {
                pos.y = hit.point.y;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.name = "Kozhikode_EMS_Stadium";
            instance.transform.SetPositionAndRotation(pos, Quaternion.identity);
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[Stage28EMS] Built {StadiumPrefabPath} and placed at Rajaji Rd ({pos}).");
        }

        private static GameObject BuildPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StadiumPrefabPath) ?? "Assets/Prefabs/Buildings");

            GameObject root = new GameObject("Kozhikode_EMS_Stadium");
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
                            if (c.a < 0.99f)
                            {
                                m.SetFloat("_Surface", 1f); // Transparent (goal nets)
                                m.renderQueue = 3000;
                            }
                            if (hasEm && (emCol.maxColorComponent > 0.01f || emTex != null))
                            {
                                m.EnableKeyword("_EMISSION");
                                m.SetColor("_EmissionColor", emCol);
                                if (emTex != null) m.SetTexture("_EmissionMap", emTex);
                            }
                        }
                    }
                }

                string nm = go.name;
                if (nm.Contains("GoalNet") || nm.Contains("CornerFlag") || nm.Contains("CornerPennant")
                    || nm.Contains("SponsorRibbon") || nm.Contains("TempChairs_Row")
                    || nm.Contains("MainSign_Front") || nm.Contains("MainSign_Back")
                    || nm.Contains("ShopL") || nm.Contains("ShopR")
                    || nm.Contains("FloodLenses") || nm.Contains("FloodBeacon")
                    || nm.Contains("TunnelCanopy_Cloth") || nm.Contains("RubberRunner")
                    || nm.Contains("SignDecal") || nm.Contains("Poster") || nm.Contains("Plaque")
                    || nm.Contains("TacticsBoard") || nm.Contains("_Sign")
                    || nm.Contains("TubeLight") || nm.Contains("FanBlade") || nm.Contains("FanRod") || nm.Contains("FanHub")
                    || nm.Contains("Jersey") || nm.Contains("Towel") || nm.Contains("Boot")
                    || nm.Contains("Bottle") || nm.Contains("Football"))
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
            Transform groundSlab = FindDeepChild(visuals.transform, "Stadium_GroundBase");
            if (groundSlab != null && groundSlab.TryGetComponent(out Renderer sr))
            {
                visuals.transform.position += new Vector3(0f, -sr.bounds.max.y, 0f);
            }

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, StadiumPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Stage28EMS] Saved prefab with {colCount} static MeshColliders.");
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
