using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 14 setup: creates circular GTA radar minimap, UGUI HUD Canvas (Health, Armor, Cash,
    /// 5 Wanted Stars, Neighborhood, Speedometer), PlayerStatsAndWanted, and Kerala Police Jeep chase system.
    /// </summary>
    public static class Stage14GtaHudSetupEditor
    {
        private const string UiFolder = "Assets/UI";
        private const string MaterialsFolder = "Assets/Materials";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";

        [MenuItem("Kozhikode/Stage 14/Build GTA HUD, Radar Minimap & Wanted System", false, 140)]
        public static void BuildGtaHudAndWantedSystem()
        {
            EnsureFolders();

            GameObject player = GameObject.Find("Player_Kozhikode");
            if (player == null)
            {
                Debug.LogWarning("[KozhikodeStage14] Player_Kozhikode not found. Run Stage 6 first!");
                return;
            }

            PlayerStatsAndWanted stats = player.GetComponent<PlayerStatsAndWanted>() ?? player.AddComponent<PlayerStatsAndWanted>();
            EditorUtility.SetDirty(stats);

            GameObject policePrefab = CreateOrLoadPoliceJeepPrefab();
            PoliceManager policeMgr = SetupPoliceManager(policePrefab);

            Sprite circleMaskSprite = CreateCircleSprite($"{UiFolder}/RadarCircleMask.png", 256, filled: true);
            Sprite ringSprite = CreateRingSprite($"{UiFolder}/RadarRingBorder.png", 256, 224);
            Sprite arrowSprite = CreateArrowSprite($"{UiFolder}/RadarPlayerArrow.png", 64);
            Sprite dotSprite = CreateCircleSprite($"{UiFolder}/RadarBlipDot.png", 32, filled: true);
            Sprite starSprite = CreateStarSprite($"{UiFolder}/HudWantedStar.png", 64);
            Sprite whiteSprite = CreateSolidSprite($"{UiFolder}/HudSolidWhite.png");

            RenderTexture minimapRt = CreateOrLoadMinimapRenderTexture();
            Camera minimapCam = CreateOrReplaceMinimapCamera(minimapRt);

            BuildGtaHudCanvas(
                stats,
                player.GetComponent<PlayerVehicleInteractor>(),
                policeMgr,
                minimapCam,
                minimapRt,
                circleMaskSprite,
                ringSprite,
                arrowSprite,
                dotSprite,
                starSprite,
                whiteSprite);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeStage14] GTA HUD, Circular Radar Minimap, Wanted Stars & Kerala Police Chase ready! Press Play (Ctrl+P). Test F2 (+Wanted) / F3 (Clear).");
        }

        private static GameObject CreateOrLoadPoliceJeepPrefab()
        {
            string prefabPath = $"{VehiclePrefabsFolder}/Kerala_Police_Jeep.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing != null) return existing;

            GameObject root = new GameObject("Kerala_Police_Jeep");
            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1480f;
            rb.linearDamping = 0.03f;
            rb.angularDamping = 0.28f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.92f, 0f);
            col.size = new Vector3(1.88f, 1.28f, 4.15f);

            Material whiteMat = GetOrCreateMat("Mat_Police_White", new Color(0.94f, 0.95f, 0.97f, 1f), 0.6f, false);
            Material blueMat = GetOrCreateMat("Mat_Police_Blue", new Color(0.08f, 0.24f, 0.62f, 1f), 0.5f, false);
            Material glassMat = GetOrCreateMat("Mat_Vehicle_Glass", new Color(0.18f, 0.28f, 0.34f, 1f), 0.85f, false);
            Material tireMat = GetOrCreateMat("Mat_Vehicle_Tire", new Color(0.08f, 0.08f, 0.08f, 1f), 0.1f, false);
            Material redBeaconMat = GetOrCreateMat("Mat_Police_BeaconRed", new Color(0.9f, 0.1f, 0.1f, 1f), 0.8f, true);
            Material blueBeaconMat = GetOrCreateMat("Mat_Police_BeaconBlue", new Color(0.1f, 0.45f, 0.95f, 1f), 0.8f, true);
            Material headMat = GetOrCreateMat("Mat_Vehicle_Headlight", new Color(1f, 0.96f, 0.82f, 1f), 0.9f, true);
            Material tailMat = GetOrCreateMat("Mat_Vehicle_Taillight", new Color(0.88f, 0.12f, 0.12f, 1f), 0.6f, true);

            Transform visuals = new GameObject("Visuals").transform;
            visuals.SetParent(root.transform, false);

            CreatePart("LowerBody", PrimitiveType.Cube, visuals, new Vector3(0f, 0.65f, 0f), new Vector3(1.84f, 0.66f, 4.10f), whiteMat);
            CreatePart("BlueStripe", PrimitiveType.Cube, visuals, new Vector3(0f, 0.68f, 0f), new Vector3(1.86f, 0.22f, 4.12f), blueMat);
            CreatePart("Cabin", PrimitiveType.Cube, visuals, new Vector3(0f, 1.24f, -0.30f), new Vector3(1.68f, 0.62f, 2.35f), whiteMat);
            CreatePart("Windshield", PrimitiveType.Cube, visuals, new Vector3(0f, 1.22f, 0.90f), new Vector3(1.52f, 0.48f, 0.08f), glassMat, Quaternion.Euler(-16f, 0f, 0f));
            CreatePart("BeaconRed", PrimitiveType.Cube, visuals, new Vector3(-0.32f, 1.62f, -0.10f), new Vector3(0.45f, 0.16f, 0.24f), redBeaconMat);
            CreatePart("BeaconBlue", PrimitiveType.Cube, visuals, new Vector3(0.32f, 1.62f, -0.10f), new Vector3(0.45f, 0.16f, 0.24f), blueBeaconMat);
            CreatePart("HeadlightL", PrimitiveType.Cube, visuals, new Vector3(-0.62f, 0.72f, 2.06f), new Vector3(0.30f, 0.16f, 0.06f), headMat);
            CreatePart("HeadlightR", PrimitiveType.Cube, visuals, new Vector3(0.62f, 0.72f, 2.06f), new Vector3(0.30f, 0.16f, 0.06f), headMat);
            CreatePart("TaillightL", PrimitiveType.Cube, visuals, new Vector3(-0.62f, 0.72f, -2.06f), new Vector3(0.30f, 0.16f, 0.06f), tailMat);
            CreatePart("TaillightR", PrimitiveType.Cube, visuals, new Vector3(0.62f, 0.72f, -2.06f), new Vector3(0.30f, 0.16f, 0.06f), tailMat);

            List<KeralaVehicleController.WheelUnit> wheels = new List<KeralaVehicleController.WheelUnit>
            {
                CreateJeepWheel(root.transform, visuals, "Wheel_FL", new Vector3(-0.84f, 0.45f, 1.34f), tireMat, true, true, false),
                CreateJeepWheel(root.transform, visuals, "Wheel_FR", new Vector3(0.84f, 0.45f, 1.34f), tireMat, true, true, false),
                CreateJeepWheel(root.transform, visuals, "Wheel_RL", new Vector3(-0.84f, 0.45f, -1.28f), tireMat, false, true, true),
                CreateJeepWheel(root.transform, visuals, "Wheel_RR", new Vector3(0.84f, 0.45f, -1.28f), tireMat, false, true, true)
            };

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.55f, 0f);

            GameObject exitL = new GameObject("ExitPoint_Left");
            exitL.transform.SetParent(root.transform, false);
            exitL.transform.localPosition = new Vector3(-1.7f, 0.1f, 0f);

            GameObject exitR = new GameObject("ExitPoint_Right");
            exitR.transform.SetParent(root.transform, false);
            exitR.transform.localPosition = new Vector3(1.7f, 0.1f, 0f);

            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("vehicleName").stringValue = "Kerala Police Jeep";
            so.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            so.FindProperty("exitPointLeft").objectReferenceValue = exitL.transform;
            so.FindProperty("exitPointRight").objectReferenceValue = exitR.transform;
            so.FindProperty("motorTorque").floatValue = 2800f;
            so.FindProperty("brakeTorque").floatValue = 4200f;
            so.FindProperty("maxSteerAngle").floatValue = 34f;
            so.FindProperty("highSpeedSteerAngle").floatValue = 14f;
            so.FindProperty("maxSpeedKmh").floatValue = 125f;
            so.FindProperty("downforce").floatValue = 55f;
            so.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.50f, 0f);

            SerializedProperty wheelsProp = so.FindProperty("wheels");
            wheelsProp.arraySize = wheels.Count;
            for (int i = 0; i < wheels.Count; i++)
            {
                SerializedProperty elem = wheelsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("collider").objectReferenceValue = wheels[i].collider;
                elem.FindPropertyRelative("visualTransform").objectReferenceValue = wheels[i].visualTransform;
                elem.FindPropertyRelative("steerable").boolValue = wheels[i].steerable;
                elem.FindPropertyRelative("motorized").boolValue = wheels[i].motorized;
                elem.FindPropertyRelative("handbrake").boolValue = wheels[i].handbrake;
            }
            so.ApplyModifiedProperties();

            KeralaVehiclePolish polish = root.AddComponent<KeralaVehiclePolish>();
            SerializedObject pSo = new SerializedObject(polish);
            pSo.FindProperty("audioProfile").enumValueIndex = (int)VehicleAudioProfile.Sedan;
            pSo.ApplyModifiedProperties();

            root.AddComponent<PolicePatrolAI>();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static KeralaVehicleController.WheelUnit CreateJeepWheel(
            Transform root, Transform visualsParent, string name, Vector3 localPos, Material tireMat,
            bool steerable, bool motorized, bool handbrake)
        {
            const float radius = 0.37f;
            const float width = 0.24f;

            GameObject wcGo = new GameObject(name + "_Collider");
            wcGo.transform.SetParent(root, false);
            wcGo.transform.localPosition = localPos;

            WheelCollider wc = wcGo.AddComponent<WheelCollider>();
            wc.radius = radius;
            wc.suspensionDistance = 0.18f;
            wc.mass = 24f;
            wc.wheelDampingRate = 0.25f;

            JointSpring js = wc.suspensionSpring;
            js.spring = 34000f;
            js.damper = 3800f;
            js.targetPosition = 0.5f;
            wc.suspensionSpring = js;

            WheelFrictionCurve fwd = wc.forwardFriction;
            fwd.extremumSlip = 0.4f; fwd.extremumValue = 1.3f; fwd.asymptoteSlip = 0.8f; fwd.asymptoteValue = 0.85f; fwd.stiffness = 1.5f;
            wc.forwardFriction = fwd;

            WheelFrictionCurve side = wc.sidewaysFriction;
            side.extremumSlip = 0.25f; side.extremumValue = 1.2f; side.asymptoteSlip = 0.5f; side.asymptoteValue = 0.85f; side.stiffness = 1.65f;
            wc.sidewaysFriction = side;

            GameObject holder = new GameObject(name + "_Visual");
            holder.transform.SetParent(visualsParent, false);
            holder.transform.localPosition = localPos;

            GameObject tire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tire.name = "TireMesh";
            tire.transform.SetParent(holder.transform, false);
            tire.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            tire.transform.localScale = new Vector3(radius * 2f, width * 0.5f, radius * 2f);
            Collider c = tire.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            tire.GetComponent<MeshRenderer>().sharedMaterial = tireMat;

            return new KeralaVehicleController.WheelUnit
            {
                collider = wc, visualTransform = holder.transform,
                steerable = steerable, motorized = motorized, handbrake = handbrake
            };
        }

        private static PoliceManager SetupPoliceManager(GameObject policePrefab)
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");
            PoliceManager mgr = managers.GetComponent<PoliceManager>() ?? managers.AddComponent<PoliceManager>();

            SerializedObject so = new SerializedObject(mgr);
            so.FindProperty("roadNetwork").objectReferenceValue = managers.GetComponent<TrafficRoadNetwork>();
            so.FindProperty("policeJeepPrefab").objectReferenceValue = policePrefab;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(mgr);
            return mgr;
        }

        private static RenderTexture CreateOrLoadMinimapRenderTexture()
        {
            string rtPath = $"{UiFolder}/MinimapRenderTexture.renderTexture";
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
            if (rt != null) return rt;

            rt = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32)
            {
                name = "MinimapRenderTexture",
                filterMode = FilterMode.Bilinear
            };
            AssetDatabase.CreateAsset(rt, rtPath);
            return rt;
        }

        private static Camera CreateOrReplaceMinimapCamera(RenderTexture rt)
        {
            GameObject old = GameObject.Find("MinimapCamera");
            if (old != null) Object.DestroyImmediate(old);

            GameObject camGo = new GameObject("MinimapCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 72f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.25f, 0.32f, 1f);
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 220f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.targetTexture = rt;
            cam.enabled = false;
            return cam;
        }

        private static void BuildGtaHudCanvas(
            PlayerStatsAndWanted stats,
            PlayerVehicleInteractor interactor,
            PoliceManager policeMgr,
            Camera minimapCam,
            RenderTexture rt,
            Sprite circleMask,
            Sprite ringBorder,
            Sprite arrowSprite,
            Sprite dotSprite,
            Sprite starSprite,
            Sprite whiteSprite)
        {
            GameObject oldCanvas = GameObject.Find("GTA_HUD_Canvas");
            if (oldCanvas != null) Object.DestroyImmediate(oldCanvas);

            GameObject canvasGo = new GameObject("GTA_HUD_Canvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // --- 1. BOTTOM-LEFT: CIRCULAR RADAR MINIMAP + HEALTH/ARMOR ---
            RectTransform radarHolder = CreateRect("RadarHolder", canvasGo.transform,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(36f, 48f), new Vector2(210f, 210f));

            // Circular Mask + RawImage feed.
            RectTransform maskGo = CreateRect("RadarMask", radarHolder,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image maskImg = maskGo.gameObject.AddComponent<Image>();
            maskImg.sprite = circleMask;
            Mask mask = maskGo.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            RectTransform feedRect = CreateRect("RadarFeed", maskGo,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            RawImage raw = feedRect.gameObject.AddComponent<RawImage>();
            raw.texture = rt;

            // Dark outer circular border ring.
            RectTransform borderRect = CreateRect("RadarBorder", radarHolder,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image borderImg = borderRect.gameObject.AddComponent<Image>();
            borderImg.sprite = ringBorder;
            borderImg.color = new Color(0.08f, 0.09f, 0.11f, 0.95f);
            borderImg.raycastTarget = false;

            // Static landmark blips + dynamic police blip pool inside radar.
            List<MinimapRadar.StaticBlip> staticBlips = new List<MinimapRadar.StaticBlip>
            {
                CreateStaticBlip("Blip_SafeHouse", radarHolder, dotSprite, new Color(0.22f, 0.95f, 0.40f), KozhikodeGeoReference.LatLonToUnity(11.2535, 75.7795)),
                CreateStaticBlip("Blip_ChayaKada", radarHolder, dotSprite, new Color(1.0f, 0.82f, 0.16f), KozhikodeGeoReference.LatLonToUnity(11.2524, 75.7814)),
                CreateStaticBlip("Blip_Beach", radarHolder, dotSprite, new Color(0.25f, 0.85f, 1.0f), KozhikodeGeoReference.LatLonToUnity(11.2620, 75.7640))
            };

            List<RectTransform> policeBlips = new List<RectTransform>();
            for (int i = 0; i < 3; i++)
            {
                RectTransform pBlip = CreateRect($"PoliceBlip_{i}", radarHolder,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(14f, 14f));
                Image img = pBlip.gameObject.AddComponent<Image>();
                img.sprite = dotSprite;
                img.color = Color.red;
                pBlip.gameObject.SetActive(false);
                policeBlips.Add(pBlip);
            }

            // Player directional arrow (center).
            RectTransform arrowRect = CreateRect("PlayerArrow", radarHolder,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(22f, 22f));
            Image arrowImg = arrowRect.gameObject.AddComponent<Image>();
            arrowImg.sprite = arrowSprite;
            arrowImg.color = Color.white;

            // Rotating North ('N') badge around rim.
            RectTransform northRect = CreateRect("NorthBadge", radarHolder,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 92f), new Vector2(24f, 24f));
            Image northBg = northRect.gameObject.AddComponent<Image>();
            northBg.sprite = dotSprite;
            northBg.color = new Color(0.08f, 0.09f, 0.11f, 0.92f);
            Text northTxt = CreateText("N", northRect, uiFont, 14, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            northTxt.rectTransform.anchorMin = Vector2.zero;
            northTxt.rectTransform.anchorMax = Vector2.one;
            northTxt.rectTransform.sizeDelta = Vector2.zero;

            // Health & Armor Bars below radar.
            Image healthFill = CreateBar("HealthBar", canvasGo.transform, new Vector2(36f, 26f), new Vector2(102f, 12f), new Color(0.24f, 0.80f, 0.34f), whiteSprite);
            Image armorFill = CreateBar("ArmorBar", canvasGo.transform, new Vector2(144f, 26f), new Vector2(102f, 12f), new Color(0.24f, 0.72f, 0.94f), whiteSprite);

            // --- 2. TOP-RIGHT: CASH, WANTED STARS, NEIGHBORHOOD + TIME ---
            RectTransform topRight = CreateRect("TopRightStats", canvasGo.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-34f, -26f), new Vector2(460f, 140f));

            Text cashText = CreateText("₹ 1,500", topRight, uiFont, 34, FontStyle.Bold, new Color(0.32f, 0.88f, 0.40f), TextAnchor.MiddleRight);
            cashText.rectTransform.anchorMin = new Vector2(0f, 1f);
            cashText.rectTransform.anchorMax = new Vector2(1f, 1f);
            cashText.rectTransform.pivot = new Vector2(1f, 1f);
            cashText.rectTransform.anchoredPosition = Vector2.zero;
            cashText.rectTransform.sizeDelta = new Vector2(0f, 42f);

            List<Image> starIcons = new List<Image>();
            for (int i = 0; i < 5; i++)
            {
                RectTransform sRect = CreateRect($"WantedStar_{i + 1}", topRight,
                    new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-(4 - i) * 34f, -48f), new Vector2(30f, 30f));
                Image sImg = sRect.gameObject.AddComponent<Image>();
                sImg.sprite = starSprite;
                sImg.color = new Color(0.18f, 0.20f, 0.24f, 0.55f);
                starIcons.Add(sImg);
            }

            Text locText = CreateText("MANANCHIRA  •  10:30 AM  •  SUNSHINE", topRight, uiFont, 16, FontStyle.Bold, Color.white, TextAnchor.MiddleRight);
            locText.rectTransform.anchorMin = new Vector2(0f, 1f);
            locText.rectTransform.anchorMax = new Vector2(1f, 1f);
            locText.rectTransform.pivot = new Vector2(1f, 1f);
            locText.rectTransform.anchoredPosition = new Vector2(0f, -86f);
            locText.rectTransform.sizeDelta = new Vector2(0f, 28f);

            // --- 3. BOTTOM-RIGHT: VEHICLE SPEEDOMETER ---
            RectTransform vehPanel = CreateRect("VehiclePanel", canvasGo.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-34f, 28f), new Vector2(320f, 76f));
            Image vehBg = vehPanel.gameObject.AddComponent<Image>();
            vehBg.color = new Color(0.05f, 0.06f, 0.08f, 0.72f);

            Text vehName = CreateText("KERALA AUTO-RICKSHAW", vehPanel, uiFont, 15, FontStyle.Bold, new Color(0.95f, 0.78f, 0.16f), TextAnchor.MiddleRight);
            vehName.rectTransform.anchorMin = new Vector2(0f, 0.55f); vehName.rectTransform.anchorMax = new Vector2(1f, 1f);
            vehName.rectTransform.offsetMin = new Vector2(12f, 0f); vehName.rectTransform.offsetMax = new Vector2(-14f, -4f);

            Text vehSpeed = CreateText("0 KM/H", vehPanel, uiFont, 28, FontStyle.Bold, Color.white, TextAnchor.MiddleRight);
            vehSpeed.rectTransform.anchorMin = new Vector2(0f, 0f); vehSpeed.rectTransform.anchorMax = new Vector2(1f, 0.6f);
            vehSpeed.rectTransform.offsetMin = new Vector2(12f, 4f); vehSpeed.rectTransform.offsetMax = new Vector2(-14f, 0f);
            vehPanel.gameObject.SetActive(false);

            // --- 4. BOTTOM-CENTER: CONTEXT PROMPT ---
            RectTransform promptRect = CreateRect("ContextPromptPanel", canvasGo.transform,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 32f), new Vector2(420f, 44f));
            Image promptBg = promptRect.gameObject.AddComponent<Image>();
            promptBg.color = new Color(0.05f, 0.06f, 0.08f, 0.80f);
            Text promptTxt = CreateText("Press [ F ] to drive", promptRect, uiFont, 18, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            promptTxt.rectTransform.anchorMin = Vector2.zero; promptTxt.rectTransform.anchorMax = Vector2.one;
            promptTxt.rectTransform.sizeDelta = Vector2.zero;
            promptRect.gameObject.SetActive(false);

            // Wire MinimapRadar & GtaHudManager.
            MinimapRadar radar = canvasGo.AddComponent<MinimapRadar>();
            SerializedObject rSo = new SerializedObject(radar);
            rSo.FindProperty("minimapCamera").objectReferenceValue = minimapCam;
            rSo.FindProperty("playerTransform").objectReferenceValue = stats.transform;
            rSo.FindProperty("vehicleInteractor").objectReferenceValue = interactor;
            rSo.FindProperty("policeManager").objectReferenceValue = policeMgr;
            rSo.FindProperty("playerArrow").objectReferenceValue = arrowRect;
            rSo.FindProperty("northBadge").objectReferenceValue = northRect;

            SerializedProperty sProp = rSo.FindProperty("staticBlips");
            sProp.arraySize = staticBlips.Count;
            for (int i = 0; i < staticBlips.Count; i++)
            {
                SerializedProperty el = sProp.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("label").stringValue = staticBlips[i].label;
                el.FindPropertyRelative("worldPosition").vector3Value = staticBlips[i].worldPosition;
                el.FindPropertyRelative("iconRect").objectReferenceValue = staticBlips[i].iconRect;
            }

            SerializedProperty pProp = rSo.FindProperty("policeBlipPool");
            pProp.arraySize = policeBlips.Count;
            for (int i = 0; i < policeBlips.Count; i++)
            {
                pProp.GetArrayElementAtIndex(i).objectReferenceValue = policeBlips[i];
            }
            rSo.ApplyModifiedProperties();

            GtaHudManager hud = canvasGo.AddComponent<GtaHudManager>();
            SerializedObject hSo = new SerializedObject(hud);
            hSo.FindProperty("playerStats").objectReferenceValue = stats;
            hSo.FindProperty("vehicleInteractor").objectReferenceValue = interactor;
            hSo.FindProperty("timeManager").objectReferenceValue = Object.FindFirstObjectByType<TimeOfDayManager>();
            hSo.FindProperty("weatherManager").objectReferenceValue = Object.FindFirstObjectByType<KeralaWeatherManager>();
            hSo.FindProperty("healthFill").objectReferenceValue = healthFill;
            hSo.FindProperty("armorFill").objectReferenceValue = armorFill;
            hSo.FindProperty("cashText").objectReferenceValue = cashText;
            hSo.FindProperty("locationTimeText").objectReferenceValue = locText;

            SerializedProperty starsProp = hSo.FindProperty("wantedStarIcons");
            starsProp.arraySize = starIcons.Count;
            for (int i = 0; i < starIcons.Count; i++)
            {
                starsProp.GetArrayElementAtIndex(i).objectReferenceValue = starIcons[i];
            }

            hSo.FindProperty("vehiclePanel").objectReferenceValue = vehPanel.gameObject;
            hSo.FindProperty("vehicleNameText").objectReferenceValue = vehName;
            hSo.FindProperty("speedText").objectReferenceValue = vehSpeed;
            hSo.FindProperty("promptPanel").objectReferenceValue = promptRect.gameObject;
            hSo.FindProperty("promptText").objectReferenceValue = promptTxt;
            hSo.ApplyModifiedProperties();
        }

        private static MinimapRadar.StaticBlip CreateStaticBlip(string name, Transform parent, Sprite dot, Color color, Vector3 worldPos)
        {
            RectTransform rect = CreateRect(name, parent,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(14f, 14f));
            Image img = rect.gameObject.AddComponent<Image>();
            img.sprite = dot;
            img.color = color;
            return new MinimapRadar.StaticBlip { label = name, worldPosition = worldPos, iconRect = rect };
        }

        private static Image CreateBar(string name, Transform parent, Vector2 anchoredPos, Vector2 size, Color fillColor, Sprite whiteSprite)
        {
            RectTransform bg = CreateRect(name + "_BG", parent, Vector2.zero, Vector2.zero, Vector2.zero, anchoredPos, size);
            Image bgImg = bg.gameObject.AddComponent<Image>();
            bgImg.sprite = whiteSprite;
            bgImg.color = new Color(0.08f, 0.09f, 0.11f, 0.85f);

            RectTransform fill = CreateRect(name + "_Fill", bg, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-2f, -2f));
            Image fillImg = fill.gameObject.AddComponent<Image>();
            fillImg.sprite = whiteSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.color = fillColor;
            return fillImg;
        }

        private static Sprite CreateSolidSprite(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) is Sprite existing) return existing;
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            return SaveSpritePng(tex, px, path);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private static Text CreateText(string content, Transform parent, Font font, int size, FontStyle style, Color color, TextAnchor align)
        {
            GameObject go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            Text t = go.AddComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;

            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return t;
        }

        private static Sprite CreateCircleSprite(string path, int size, bool filled)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) is Sprite existing) return existing;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float center = (size - 1) * 0.5f;
            float r = center - 1.5f;
            Color[] px = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float alpha = filled ? Mathf.Clamp01(r - d + 0.5f) : 0f;
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return SaveSpritePng(tex, px, path);
        }

        private static Sprite CreateRingSprite(string path, int size, int innerDiameter)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) is Sprite existing) return existing;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float center = (size - 1) * 0.5f;
            float outerR = center - 1f;
            float innerR = innerDiameter * 0.5f;
            Color[] px = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                    float aOuter = Mathf.Clamp01(outerR - d + 0.5f);
                    float aInner = Mathf.Clamp01(d - innerR + 0.5f);
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Min(aOuter, aInner));
                }
            }
            return SaveSpritePng(tex, px, path);
        }

        private static Sprite CreateArrowSprite(string path, int size)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) is Sprite existing) return existing;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = Mathf.Abs((x / (float)(size - 1)) * 2f - 1f);
                    bool inside = ny <= 0.85f && ny >= -0.75f && nx <= (0.85f - ny) * 0.52f && (ny > -0.35f || nx > (0.35f + ny) * 0.6f);
                    px[y * size + x] = inside ? Color.white : Color.clear;
                }
            }
            return SaveSpritePng(tex, px, path);
        }

        private static Sprite CreateStarSprite(string path, int size)
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) is Sprite existing) return existing;

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] px = new Color[size * size];
            float center = (size - 1) * 0.5f;
            float outerR = center * 0.9f;
            float innerR = outerR * 0.42f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx) - Mathf.PI * 0.5f;
                    float sector = Mathf.Repeat(ang, Mathf.PI * 2f / 5f);
                    float half = Mathf.PI / 5f;
                    float t = Mathf.Abs(sector - half) / half;
                    float maxR = Mathf.Lerp(innerR, outerR, t);
                    float alpha = Mathf.Clamp01(maxR - r + 1.0f);
                    px[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return SaveSpritePng(tex, px, path);
        }

        private static Sprite SaveSpritePng(Texture2D tex, Color[] px, string path)
        {
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void CreatePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, Quaternion? localRot = null)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            if (localRot.HasValue) go.transform.localRotation = localRot.Value;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness, bool emissive)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", smoothness);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/UI");
            EnsureFolder("Assets/Materials");
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(VehiclePrefabsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int lastSlash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, lastSlash));
            AssetDatabase.CreateFolder(path.Substring(0, lastSlash), path.Substring(lastSlash + 1));
        }
    }
}
