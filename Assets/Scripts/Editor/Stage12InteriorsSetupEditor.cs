using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 12 setup: adds SM Street Kerala shopfront awnings/signboards plus two enterable
    /// interiors (Kozhikode Chaya Kada & Halwa, and Player Safe House) with E-key doorway portals.
    /// </summary>
    public static class Stage12InteriorsSetupEditor
    {
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Stage 12/Build Enterable Interiors & SM Street Shopfronts", false, 120)]
        public static void BuildInteriorsAndShopfronts()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }

            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform oldInteriors = worldRoot.transform.Find("Kozhikode_Interiors");
            if (oldInteriors != null) Object.DestroyImmediate(oldInteriors.gameObject);
            Transform oldShops = worldRoot.transform.Find("SMStreet_Shopfronts");
            if (oldShops != null) Object.DestroyImmediate(oldShops.gameObject);

            GameObject interiorsRoot = new GameObject("Kozhikode_Interiors");
            interiorsRoot.transform.SetParent(worldRoot.transform, false);

            GameObject shopsRoot = new GameObject("SMStreet_Shopfronts");
            shopsRoot.transform.SetParent(worldRoot.transform, false);

            // Place Kerala shopfronts along SM Street (Mittayi Theruvu).
            BuildShopfront(shopsRoot.transform, "Shop_Kozhikode_Halwa", 11.2524, 75.7815, 90f, "KOZHIKODE HALWA & CHAYA KADA", new Color(0.84f, 0.24f, 0.18f));
            BuildShopfront(shopsRoot.transform, "Shop_Malabar_Textiles", 11.2520, 75.78155, 90f, "MALABAR SILKS & TEXTILES", new Color(0.14f, 0.48f, 0.52f));
            BuildShopfront(shopsRoot.transform, "Shop_Calicut_Bakery", 11.2515, 75.78155, 90f, "CALICUT ROYAL BAKERY", new Color(0.88f, 0.62f, 0.14f));
            BuildShopfront(shopsRoot.transform, "Shop_Mananchira_SafeHouse", 11.2535, 75.7795, 180f, "KOZHIKODE SAFE HOUSE", new Color(0.22f, 0.44f, 0.26f));

            // 1) Enterable Chaya Kada & Halwa Shop on SM Street.
            BuildEnterableChayaKada(
                interiorsRoot.transform,
                KozhikodeGeoReference.LatLonToUnity(11.2524, 75.78142),
                Quaternion.Euler(0f, 90f, 0f),
                new Vector3(2400f, -45f, 3400f));

            // 2) Enterable Player Safe House near Mananchira / Player spawn.
            BuildEnterableSafeHouse(
                interiorsRoot.transform,
                KozhikodeGeoReference.LatLonToUnity(11.2535, 75.7795),
                Quaternion.Euler(0f, 180f, 0f),
                new Vector3(2500f, -45f, 3400f));

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = interiorsRoot;
            Debug.Log("[KozhikodeStage12] Built SM Street shopfronts and 2 enterable interiors (Chaya Kada & Safe House). Walk up to a glowing door marker and press E!");
        }

        private static void BuildShopfront(
            Transform parent,
            string name,
            double lat,
            double lon,
            float yaw,
            string signText,
            Color awningColor)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject shop = new GameObject(name);
            shop.transform.SetParent(parent, false);
            shop.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material wallMat = GetOrCreateMat("Mat_ShopWall_Cream", new Color(0.91f, 0.87f, 0.78f, 1f), 0.1f);
            Material awningMat = GetOrCreateMat($"Mat_Awning_{name}", awningColor, 0.2f);
            Material boardMat = GetOrCreateMat("Mat_Signboard_Dark", new Color(0.11f, 0.13f, 0.16f, 1f), 0.35f);
            Material glassMat = GetOrCreateMat("Mat_ShopGlass", new Color(0.22f, 0.34f, 0.40f, 1f), 0.85f);

            // Shop facade & doorway frame.
            CreateBox("Facade", shop.transform, new Vector3(0f, 2.2f, 0f), new Vector3(7.5f, 4.4f, 0.4f), wallMat, true);
            CreateBox("ShopWindow", shop.transform, new Vector3(-1.4f, 1.5f, 0.22f), new Vector3(3.4f, 1.8f, 0.08f), glassMat, false);
            CreateBox("Awning", shop.transform, new Vector3(0f, 2.85f, 0.85f), new Vector3(7.6f, 0.18f, 1.6f), awningMat, false, Quaternion.Euler(14f, 0f, 0f));
            CreateBox("SignboardBacking", shop.transform, new Vector3(0f, 3.65f, 0.28f), new Vector3(6.4f, 0.95f, 0.14f), boardMat, false);

            GameObject textGo = new GameObject("SignText");
            textGo.transform.SetParent(shop.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 3.65f, 0.38f);
            textGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Faces outward (+Z).
            TextMesh tm = textGo.AddComponent<TextMesh>();
            tm.text = signText;
            tm.fontSize = 36;
            tm.characterSize = 0.09f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1f, 0.92f, 0.45f, 1f);
        }

        private static void BuildEnterableChayaKada(Transform parent, Vector3 exteriorDoorPos, Quaternion exteriorRot, Vector3 interiorOrigin)
        {
            exteriorDoorPos = SnapToGround(exteriorDoorPos);

            // Furnish the interior room (10m x 4m x 8m).
            GameObject roomGo = new GameObject("Interior_ChayaKada");
            roomGo.transform.SetParent(parent, false);
            roomGo.transform.position = interiorOrigin;
            InteriorEnvironmentZone zone = roomGo.AddComponent<InteriorEnvironmentZone>();

            BuildRoomShell(roomGo.transform, 10f, 3.8f, 8f,
                GetOrCreateMat("Mat_Int_FloorTile", new Color(0.74f, 0.70f, 0.64f, 1f), 0.35f),
                GetOrCreateMat("Mat_Int_ChayaWall", new Color(0.92f, 0.88f, 0.76f, 1f), 0.1f));

            Material woodMat = GetOrCreateMat("Mat_Int_Wood", new Color(0.45f, 0.27f, 0.14f, 1f), 0.25f);
            Material steelMat = GetOrCreateMat("Mat_Int_Steel", new Color(0.75f, 0.77f, 0.80f, 1f), 0.8f);
            Material halwaMat = GetOrCreateMat("Mat_Int_Halwa", new Color(0.82f, 0.38f, 0.08f, 1f), 0.4f);

            // Tea counter + samovar + glass halwa display + 2 wooden tables with benches.
            CreateBox("TeaCounter", roomGo.transform, new Vector3(0f, 0.55f, 2.3f), new Vector3(5.6f, 1.1f, 1.0f), woodMat, true);
            CreateBox("SamovarKettle", roomGo.transform, new Vector3(-1.4f, 1.38f, 2.3f), new Vector3(0.45f, 0.55f, 0.45f), steelMat, false);
            CreateBox("HalwaDisplayCase", roomGo.transform, new Vector3(1.2f, 1.38f, 2.3f), new Vector3(1.4f, 0.55f, 0.65f), halwaMat, false);

            CreateTableSet(roomGo.transform, new Vector3(-2.6f, 0f, -0.8f), woodMat);
            CreateTableSet(roomGo.transform, new Vector3(2.6f, 0f, -0.8f), woodMat);

            AddInteriorLight(roomGo.transform, new Vector3(0f, 3.3f, 0f), new Color(1f, 0.90f, 0.72f), 14f, 2.2f);

            // Spawn points & portals.
            Transform insideSpawn = CreateMarker("InsideSpawn", roomGo.transform, new Vector3(0f, 0.1f, -2.2f), Quaternion.identity);
            GameObject outsideReturnGo = new GameObject("OutsideReturn_ChayaKada");
            outsideReturnGo.transform.SetParent(parent, false);
            outsideReturnGo.transform.SetPositionAndRotation(exteriorDoorPos + exteriorRot * new Vector3(0f, 0.1f, 2.2f), exteriorRot);

            CreatePortalBeacon(
                parent,
                "Portal_Enter_ChayaKada",
                exteriorDoorPos + new Vector3(0f, 0.05f, 0f),
                "enter Kozhikode Chaya Kada",
                insideSpawn,
                zone,
                null,
                new Color(1f, 0.82f, 0.18f, 0.65f));

            CreatePortalBeacon(
                roomGo.transform,
                "Portal_Exit_ChayaKada",
                interiorOrigin + new Vector3(0f, 0.05f, -3.3f),
                "exit to SM Street",
                outsideReturnGo.transform,
                null,
                zone,
                new Color(0.2f, 0.9f, 1f, 0.65f));
        }

        private static void BuildEnterableSafeHouse(Transform parent, Vector3 exteriorDoorPos, Quaternion exteriorRot, Vector3 interiorOrigin)
        {
            exteriorDoorPos = SnapToGround(exteriorDoorPos);

            GameObject roomGo = new GameObject("Interior_SafeHouse");
            roomGo.transform.SetParent(parent, false);
            roomGo.transform.position = interiorOrigin;
            InteriorEnvironmentZone zone = roomGo.AddComponent<InteriorEnvironmentZone>();

            BuildRoomShell(roomGo.transform, 10f, 3.6f, 9f,
                GetOrCreateMat("Mat_Int_WoodFloor", new Color(0.55f, 0.39f, 0.25f, 1f), 0.35f),
                GetOrCreateMat("Mat_Int_HomeWall", new Color(0.86f, 0.90f, 0.85f, 1f), 0.1f));

            Material bedMat = GetOrCreateMat("Mat_Int_BedSheet", new Color(0.24f, 0.45f, 0.68f, 1f), 0.15f);
            Material sofaMat = GetOrCreateMat("Mat_Int_Sofa", new Color(0.56f, 0.26f, 0.22f, 1f), 0.2f);
            Material woodMat = GetOrCreateMat("Mat_Int_Wood", new Color(0.45f, 0.27f, 0.14f, 1f), 0.25f);
            Material tvMat = GetOrCreateMat("Mat_Int_TV", new Color(0.08f, 0.08f, 0.10f, 1f), 0.7f);

            // Bed, Sofa, Coffee Table, TV Stand.
            CreateBox("BedFrame", roomGo.transform, new Vector3(-3.0f, 0.32f, 2.5f), new Vector3(2.2f, 0.6f, 2.8f), bedMat, true);
            CreateBox("Sofa", roomGo.transform, new Vector3(2.8f, 0.42f, 2.2f), new Vector3(2.6f, 0.82f, 1.0f), sofaMat, true);
            CreateBox("CoffeeTable", roomGo.transform, new Vector3(2.8f, 0.28f, 0.6f), new Vector3(1.4f, 0.48f, 0.8f), woodMat, true);
            CreateBox("TVScreen", roomGo.transform, new Vector3(2.8f, 1.35f, -0.9f), new Vector3(1.6f, 0.9f, 0.1f), tvMat, false);

            AddInteriorLight(roomGo.transform, new Vector3(0f, 3.1f, 0.5f), new Color(1f, 0.93f, 0.80f), 14f, 2.0f);

            Transform insideSpawn = CreateMarker("InsideSpawn", roomGo.transform, new Vector3(0f, 0.1f, -2.4f), Quaternion.identity);
            GameObject outsideReturnGo = new GameObject("OutsideReturn_SafeHouse");
            outsideReturnGo.transform.SetParent(parent, false);
            outsideReturnGo.transform.SetPositionAndRotation(exteriorDoorPos + exteriorRot * new Vector3(0f, 0.1f, 2.2f), exteriorRot);

            CreatePortalBeacon(
                parent,
                "Portal_Enter_SafeHouse",
                exteriorDoorPos + new Vector3(0f, 0.05f, 0f),
                "enter Kozhikode Safe House",
                insideSpawn,
                zone,
                null,
                new Color(0.3f, 0.95f, 0.45f, 0.65f));

            CreatePortalBeacon(
                roomGo.transform,
                "Portal_Exit_SafeHouse",
                interiorOrigin + new Vector3(0f, 0.05f, -3.7f),
                "exit to Mananchira",
                outsideReturnGo.transform,
                null,
                zone,
                new Color(0.2f, 0.9f, 1f, 0.65f));
        }

        private static void BuildRoomShell(Transform parent, float w, float h, float d, Material floorMat, Material wallMat)
        {
            CreateBox("Floor", parent, new Vector3(0f, -0.1f, 0f), new Vector3(w, 0.2f, d), floorMat, true);
            CreateBox("Ceiling", parent, new Vector3(0f, h + 0.1f, 0f), new Vector3(w, 0.2f, d), wallMat, true);
            CreateBox("Wall_North", parent, new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, 0.25f), wallMat, true);
            CreateBox("Wall_South", parent, new Vector3(0f, h * 0.5f, -d * 0.5f), new Vector3(w, h, 0.25f), wallMat, true);
            CreateBox("Wall_West", parent, new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(0.25f, h, d), wallMat, true);
            CreateBox("Wall_East", parent, new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(0.25f, h, d), wallMat, true);
        }

        private static void CreateTableSet(Transform parent, Vector3 localPos, Material woodMat)
        {
            CreateBox("Table", parent, localPos + new Vector3(0f, 0.42f, 0f), new Vector3(1.5f, 0.82f, 0.9f), woodMat, true);
            CreateBox("BenchL", parent, localPos + new Vector3(0f, 0.24f, -0.8f), new Vector3(1.4f, 0.45f, 0.4f), woodMat, true);
            CreateBox("BenchR", parent, localPos + new Vector3(0f, 0.24f, 0.8f), new Vector3(1.4f, 0.45f, 0.4f), woodMat, true);
        }

        private static void CreatePortalBeacon(
            Transform parent,
            string name,
            Vector3 worldPos,
            string prompt,
            Transform dest,
            InteriorEnvironmentZone enterZone,
            InteriorEnvironmentZone exitZone,
            Color markerColor)
        {
            GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = name;
            beacon.transform.SetParent(parent, true);
            beacon.transform.position = worldPos + new Vector3(0f, 0.8f, 0f);
            beacon.transform.localScale = new Vector3(1.1f, 0.8f, 1.1f);

            Collider col = beacon.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            Material mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", markerColor);
            mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            beacon.GetComponent<MeshRenderer>().sharedMaterial = mat;

            InteriorPortal portal = beacon.AddComponent<InteriorPortal>();
            SerializedObject so = new SerializedObject(portal);
            so.FindProperty("promptLabel").stringValue = prompt;
            so.FindProperty("destinationPoint").objectReferenceValue = dest;
            so.FindProperty("enterInterior").objectReferenceValue = enterZone;
            so.FindProperty("exitInterior").objectReferenceValue = exitZone;
            so.ApplyModifiedProperties();
        }

        private static void AddInteriorLight(Transform parent, Vector3 localPos, Color color, float range, float intensity)
        {
            GameObject lightGo = new GameObject("CeilingLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = localPos;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        private static Transform CreateMarker(string name, Transform parent, Vector3 localPos, Quaternion localRot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            return go.transform;
        }

        private static void CreateBox(
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            bool keepCollider,
            Quaternion? localRot = null)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = localScale;
            if (localRot.HasValue) box.transform.localRotation = localRot.Value;

            if (!keepCollider)
            {
                Collider col = box.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }

            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Vector3 SnapToGround(Vector3 pos)
        {
            if (Physics.Raycast(new Vector3(pos.x, 120f, pos.z), Vector3.down, out RaycastHit hit, 250f))
            {
                return hit.point;
            }

            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 tPos = t.transform.position;
                Vector3 size = t.terrainData.size;
                if (pos.x >= tPos.x && pos.x <= tPos.x + size.x &&
                    pos.z >= tPos.z && pos.z <= tPos.z + size.z)
                {
                    return new Vector3(pos.x, t.SampleHeight(pos) + tPos.y, pos.z);
                }
            }

            return new Vector3(pos.x, 4.0f, pos.z);
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Material matNew = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            matNew.SetColor("_BaseColor", color);
            matNew.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(matNew, path);
            return matNew;
        }
    }
}
