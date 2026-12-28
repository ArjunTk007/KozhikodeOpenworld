using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Generates a crisp 2048x2048 vector-rasterized Kozhikode 8x8 km map texture from all
    /// Assets/Maps/ProcessedData GeoJSON files and builds the GTA-style Pause & World Map menu (M key).
    /// </summary>
    public static class StageMapAndPauseEditor
    {
        private const string ProcessedDataFolder = "Assets/Maps/ProcessedData";
        private const string UiFolder = "Assets/UI";
        private const int MapResolution = 2048;

        private struct Segment2D { public Vector2 A; public Vector2 B; }

        private class RoadVec
        {
            public string Highway;
            public List<Vector2> Points;
        }

        [MenuItem("Kozhikode/Stage 15/5. Build Pause Menu & 2K World Map (M Key)", false, 168)]
        public static void BuildPauseMenuAndWorldMap()
        {
            EnsureFolder(UiFolder);
            EnsureEventSystem();

            Sprite mapSprite = RenderKozhikodeWorldMapSprite();
            BuildWorldMapPauseUi(mapSprite);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeMap] Built 2048x2048 Kozhikode World Map & Pause Menu! Press Play (Ctrl+P) and press M to open.");
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }

            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                // Remove legacy StandaloneInputModule if present (activeInputHandler == 1).
                StandaloneInputModule legacy = es.GetComponent<StandaloneInputModule>();
                if (legacy != null) Object.DestroyImmediate(legacy);
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
        }

        private static Sprite RenderKozhikodeWorldMapSprite()
        {
            List<Segment2D> coast = new List<Segment2D>();
            List<List<Vector2>> waterPolys = new List<List<Vector2>>();
            List<Segment2D> waterLines = new List<Segment2D>();
            List<List<Vector2>> buildingPolys = new List<List<Vector2>>();
            List<RoadVec> roads = new List<RoadVec>();

            if (Directory.Exists(ProcessedDataFolder))
            {
                foreach (string file in Directory.GetFiles(ProcessedDataFolder, "*.geojson", SearchOption.AllDirectories))
                {
                    string fname = Path.GetFileName(file).ToLowerInvariant();
                    if (fname.Contains("coast")) ParseLineSegments(file, coast);
                    else if (fname.Contains("water")) ParseWater(file, waterPolys, waterLines);
                    else if (fname.Contains("road") || fname.Contains("highway")) ParseRoads(file, roads);
                    else if (fname.Contains("building")) ParseBuildings(file, buildingPolys);
                }
            }

            float[] coastXByZ = BuildCoastLookup(coast);
            bool hasCoast = coast.Count > 0;

            Color32[] pixels = new Color32[MapResolution * MapResolution];
            Color32 seaCol = new Color32(16, 46, 64, 255);
            Color32 surfCol = new Color32(28, 76, 100, 255);
            Color32 sandCol = new Color32(115, 104, 82, 255);
            Color32 cityCol = new Color32(36, 40, 47, 255);
            Color32 hillCol = new Color32(43, 52, 43, 255);
            Color32 gridCol = new Color32(55, 62, 72, 255);

            for (int py = 0; py < MapResolution; py++)
            {
                float wz = (py / (float)(MapResolution - 1)) * WorldGridConfig.WorldLengthMeters;
                float coastX = SampleCoast(coastXByZ, wz, hasCoast);
                bool gridH = (py % (MapResolution / 8)) == 0;

                for (int px = 0; px < MapResolution; px++)
                {
                    float wx = (px / (float)(MapResolution - 1)) * WorldGridConfig.WorldWidthMeters;
                    float dist = wx - coastX;

                    Color32 c;
                    if (dist < -18f) c = seaCol;
                    else if (dist < 0f) c = surfCol;
                    else if (dist < 75f) c = sandCol;
                    else if (dist < 2200f) c = cityCol;
                    else c = hillCol;

                    if (gridH || (px % (MapResolution / 8)) == 0)
                    {
                        c = BlendColor(c, gridCol, 0.35f);
                    }

                    pixels[py * MapResolution + px] = c;
                }
            }

            // Rasterize inland water polygons (Mananchira, Kallai River, Conolly Canal).
            Color32 waterCol = new Color32(26, 98, 124, 255);
            foreach (List<Vector2> poly in waterPolys)
            {
                RasterizePolygon(pixels, poly, waterCol);
            }

            // Rasterize water lines (streams/canals).
            foreach (Segment2D seg in waterLines)
            {
                DrawThickLine(pixels, WorldToPixel(seg.A), WorldToPixel(seg.B), 3f, waterCol);
            }

            // Rasterize building footprints.
            Color32 bldgCol = new Color32(58, 63, 73, 255);
            foreach (List<Vector2> poly in buildingPolys)
            {
                RasterizePolygon(pixels, poly, bldgCol);
            }

            // Draw roads ordered by priority (minor roads first, primary highways on top).
            DrawRoadPass(pixels, roads, r => r != "primary" && r != "primary_link" && r != "secondary" && r != "secondary_link" && r != "tertiary" && r != "pedestrian", 1.4f, new Color32(98, 104, 114, 255));
            DrawRoadPass(pixels, roads, r => r == "tertiary" || r == "tertiary_link", 2.4f, new Color32(145, 150, 158, 255));
            DrawRoadPass(pixels, roads, r => r == "pedestrian", 2.4f, new Color32(215, 165, 88, 255));
            DrawRoadPass(pixels, roads, r => r == "secondary" || r == "secondary_link", 3.4f, new Color32(205, 208, 212, 255));
            DrawRoadPass(pixels, roads, r => r == "primary" || r == "primary_link" || r == "trunk", 4.6f, new Color32(242, 198, 86, 255));

            Texture2D tex = new Texture2D(MapResolution, MapResolution, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();

            string path = $"{UiFolder}/KozhikodeWorldMap.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.maxTextureSize = 2048;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        private static void DrawRoadPass(Color32[] pixels, List<RoadVec> roads, Func<string, bool> filter, float thickness, Color32 color)
        {
            foreach (RoadVec r in roads)
            {
                if (!filter(r.Highway) || r.Points.Count < 2) continue;
                for (int i = 0; i < r.Points.Count - 1; i++)
                {
                    DrawThickLine(pixels, WorldToPixel(r.Points[i]), WorldToPixel(r.Points[i + 1]), thickness, color);
                }
            }
        }

        private static void BuildWorldMapPauseUi(Sprite mapSprite)
        {
            GameObject hudGo = GameObject.Find("GTA_HUD_Canvas");
            Canvas canvas = hudGo != null ? hudGo.GetComponent<Canvas>() : Object.FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                Debug.LogWarning("[KozhikodeMap] GTA_HUD_Canvas not found. Run Stage 14 first!");
                return;
            }

            Transform old = canvas.transform.Find("WorldMapPauseRoot");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite dotSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UiFolder}/RadarBlipDot.png");
            Sprite arrowSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UiFolder}/RadarPlayerArrow.png");

            // Fullscreen dark pause backdrop.
            RectTransform rootRect = CreateRect("WorldMapPauseRoot", canvas.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image backdrop = rootRect.gameObject.AddComponent<Image>();
            backdrop.color = new Color(0.04f, 0.05f, 0.07f, 0.94f);

            // Top Header bar.
            RectTransform header = CreateRect("Header", rootRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 70f));
            Image headerBg = header.gameObject.AddComponent<Image>();
            headerBg.color = new Color(0.07f, 0.08f, 0.11f, 0.98f);

            Text titleTxt = CreateText("KOZHIKODE OPEN WORLD  —  CITY MAP & PAUSE MENU", header, font, 24, FontStyle.Bold, new Color(0.98f, 0.80f, 0.22f), TextAnchor.MiddleLeft);
            titleTxt.rectTransform.anchorMin = new Vector2(0f, 0f); titleTxt.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            titleTxt.rectTransform.offsetMin = new Vector2(28f, 0f); titleTxt.rectTransform.offsetMax = Vector2.zero;

            Text statusTxt = CreateText("Chunk -- | GPS: --", header, font, 15, FontStyle.Bold, new Color(0.82f, 0.86f, 0.92f), TextAnchor.MiddleRight);
            statusTxt.rectTransform.anchorMin = new Vector2(0.45f, 0f); statusTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            statusTxt.rectTransform.offsetMin = Vector2.zero; statusTxt.rectTransform.offsetMax = new Vector2(-170f, 0f);

            Button resumeBtn = CreateButton("ResumeButton", header, font, "RESUME (M)", new Color(0.18f, 0.62f, 0.34f),
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-22f, 0f), new Vector2(130f, 40f));

            // Left Sidebar (Landmarks + Fast Travel + Save/Load + Time/Weather + Controls).
            RectTransform sidebar = CreateRect("LeftSidebar", rootRect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, -35f), new Vector2(360f, -100f));
            Image sbBg = sidebar.gameObject.AddComponent<Image>();
            sbBg.color = new Color(0.08f, 0.09f, 0.12f, 0.96f);

            WorldMapPauseMenu menuComp = canvas.GetComponent<WorldMapPauseMenu>() ?? canvas.gameObject.AddComponent<WorldMapPauseMenu>();

            var landmarkDefs = new List<(string title, double lat, double lon, Color col)>
            {
                ("Safe House (Mananchira)", 11.2535, 75.7795, new Color(0.24f, 0.95f, 0.42f)),
                ("SM Street & Chaya Kada", 11.2524, 75.7814, new Color(1.0f, 0.82f, 0.18f)),
                ("Kozhikode Beach", 11.2620, 75.7640, new Color(0.25f, 0.85f, 1.0f)),
                ("Vellayil Harbour", 11.2665, 75.7625, new Color(0.45f, 0.72f, 1.0f)),
                ("KSRTC Bus Stand (Mavoor Rd)", 11.2578, 75.7850, new Color(0.95f, 0.35f, 0.35f)),
                ("Kallai Bridge", 11.2356, 75.7834, new Color(0.80f, 0.52f, 1.0f)),
                ("Sarovaram / Eranhipalam", 11.2690, 75.7890, new Color(0.35f, 0.92f, 0.75f))
            };

            Text sec1 = CreateText("KOZHIKODE LANDMARKS (CLICK TO LOCATE)", sidebar, font, 13, FontStyle.Bold, new Color(0.65f, 0.72f, 0.82f), TextAnchor.MiddleLeft);
            sec1.rectTransform.anchorMin = new Vector2(0f, 1f); sec1.rectTransform.anchorMax = new Vector2(1f, 1f);
            sec1.rectTransform.anchoredPosition = new Vector2(0f, -20f); sec1.rectTransform.sizeDelta = new Vector2(-28f, 24f);

            List<WorldMapPauseMenu.MapLandmark> serializedLandmarks = new List<WorldMapPauseMenu.MapLandmark>();
            float yCursor = -52f;

            // Map Viewport (Right side).
            RectTransform viewport = CreateRect("MapViewport", rootRect, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(190f, -36f), new Vector2(-420f, -110f));
            Image vpBg = viewport.gameObject.AddComponent<Image>();
            vpBg.color = new Color(0.05f, 0.14f, 0.20f, 1f);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = CreateRect("MapContent", viewport, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 1100f));
            Image mapImg = content.gameObject.AddComponent<Image>();
            mapImg.sprite = mapSprite;
            mapImg.raycastTarget = false;

            for (int i = 0; i < landmarkDefs.Count; i++)
            {
                var def = landmarkDefs[i];
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(def.lat, def.lon);

                Button btn = CreateButton($"Btn_Landmark_{i}", sidebar, font, def.title, new Color(0.15f, 0.17f, 0.22f),
                    new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, yCursor), new Vector2(328f, 34f));
                int capturedIdx = i;
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(btn.onClick, menuComp.FocusLandmark, capturedIdx);
                yCursor -= 40f;

                RectTransform lmDot = CreateRect($"MapMarker_{i}", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 16f));
                Image lmImg = lmDot.gameObject.AddComponent<Image>();
                lmImg.sprite = dotSprite;
                lmImg.color = def.col;
                lmImg.raycastTarget = false;

                serializedLandmarks.Add(new WorldMapPauseMenu.MapLandmark
                {
                    title = def.title,
                    worldPos = wp,
                    markerColor = def.col,
                    markerRect = lmDot
                });
            }

            // GPS Pin info & Fast Travel / Clear buttons.
            yCursor -= 10f;
            Text pinInfoTxt = CreateText("Right-click anywhere on map to place GPS Pin", sidebar, font, 13, FontStyle.Normal, new Color(0.92f, 0.72f, 1.0f), TextAnchor.MiddleLeft);
            pinInfoTxt.rectTransform.anchorMin = new Vector2(0f, 1f); pinInfoTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            pinInfoTxt.rectTransform.anchoredPosition = new Vector2(0f, yCursor); pinInfoTxt.rectTransform.sizeDelta = new Vector2(-28f, 34f);
            yCursor -= 38f;

            Button ftBtn = CreateButton("FastTravelBtn", sidebar, font, "FAST TRAVEL TO PIN", new Color(0.52f, 0.24f, 0.72f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, yCursor), new Vector2(215f, 36f));
            Button clrBtn = CreateButton("ClearPinBtn", sidebar, font, "CLEAR PIN", new Color(0.24f, 0.26f, 0.30f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, yCursor), new Vector2(105f, 36f));
            yCursor -= 48f;

            // Save / Load row.
            Button saveBtn = CreateButton("QuickSaveBtn", sidebar, font, "SAVE GAME (F5)", new Color(0.18f, 0.52f, 0.28f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, yCursor), new Vector2(158f, 36f));
            Button loadBtn = CreateButton("QuickLoadBtn", sidebar, font, "LOAD SAVE (F9)", new Color(0.20f, 0.42f, 0.62f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, yCursor), new Vector2(158f, 36f));
            yCursor -= 48f;

            // Time & Weather quick row.
            Text envLabel = CreateText("QUICK TIME & WEATHER", sidebar, font, 12, FontStyle.Bold, new Color(0.65f, 0.72f, 0.82f), TextAnchor.MiddleLeft);
            envLabel.rectTransform.anchorMin = new Vector2(0f, 1f); envLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            envLabel.rectTransform.anchoredPosition = new Vector2(0f, yCursor); envLabel.rectTransform.sizeDelta = new Vector2(-28f, 20f);
            yCursor -= 24f;

            Button tMorn = CreateButton("T_Morn", sidebar, font, "7:30 AM", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, yCursor), new Vector2(78f, 30f));
            Button tNoon = CreateButton("T_Noon", sidebar, font, "12:30 PM", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(99f, yCursor), new Vector2(78f, 30f));
            Button tSun = CreateButton("T_Sun", sidebar, font, "Sunset", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(182f, yCursor), new Vector2(78f, 30f));
            Button tNight = CreateButton("T_Night", sidebar, font, "Night", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(265f, yCursor), new Vector2(78f, 30f));
            yCursor -= 36f;

            Button wSun = CreateButton("W_Sun", sidebar, font, "Sunshine", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, yCursor), new Vector2(104f, 30f));
            Button wCloud = CreateButton("W_Cloud", sidebar, font, "Cloudy", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(128f, yCursor), new Vector2(104f, 30f));
            Button wRain = CreateButton("W_Rain", sidebar, font, "Monsoon Rain", new Color(0.18f, 0.20f, 0.26f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(240f, yCursor), new Vector2(104f, 30f));
            yCursor -= 44f;

            // Controls Cheat Sheet.
            Text controlsTxt = CreateText(
                "MAP: Left-Drag Pan  |  Scroll Zoom  |  Right-Click GPS Pin\n" +
                "ON FOOT: WASD Move | Shift Sprint | 1/2/3/Q Weapons | E Enter | G Save\n" +
                "VEHICLE: F Enter/Exit | L Lights | H Horn | Space Brake",
                sidebar, font, 11, FontStyle.Normal, new Color(0.70f, 0.75f, 0.82f), TextAnchor.UpperLeft);
            controlsTxt.rectTransform.anchorMin = new Vector2(0f, 1f); controlsTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            controlsTxt.rectTransform.anchoredPosition = new Vector2(0f, yCursor); controlsTxt.rectTransform.sizeDelta = new Vector2(-28f, 80f);

            // Player & Waypoint markers on MapContent.
            RectTransform wpMarker = CreateRect("MapWaypointMarker", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22f, 22f));
            Image wpImg = wpMarker.gameObject.AddComponent<Image>();
            wpImg.color = new Color(0.88f, 0.28f, 1.0f, 1f);
            wpImg.raycastTarget = false;
            wpMarker.localRotation = Quaternion.Euler(0f, 0f, 45f);
            wpMarker.gameObject.SetActive(false);

            RectTransform plMarker = CreateRect("MapPlayerArrow", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(24f, 24f));
            Image plImg = plMarker.gameObject.AddComponent<Image>();
            plImg.sprite = arrowSprite;
            plImg.color = new Color(1f, 0.95f, 0.25f, 1f);
            plImg.raycastTarget = false;

            // Persistent Button bindings.
            UnityEditor.Events.UnityEventTools.AddPersistentListener(resumeBtn.onClick, menuComp.CloseMenu);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(ftBtn.onClick, menuComp.FastTravelToWaypoint);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(clrBtn.onClick, menuComp.ClearWaypoint);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(saveBtn.onClick, menuComp.TriggerQuickSave);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(loadBtn.onClick, menuComp.TriggerQuickLoad);
            UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(tMorn.onClick, menuComp.SetTimePreset, 7.5f);
            UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(tNoon.onClick, menuComp.SetTimePreset, 12.5f);
            UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(tSun.onClick, menuComp.SetTimePreset, 17.85f);
            UnityEditor.Events.UnityEventTools.AddFloatPersistentListener(tNight.onClick, menuComp.SetTimePreset, 21.5f);
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(wSun.onClick, menuComp.SetWeatherPreset, 0);
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(wCloud.onClick, menuComp.SetWeatherPreset, 1);
            UnityEditor.Events.UnityEventTools.AddIntPersistentListener(wRain.onClick, menuComp.SetWeatherPreset, 2);

            SerializedObject so = new SerializedObject(menuComp);
            so.FindProperty("menuRoot").objectReferenceValue = rootRect.gameObject;
            so.FindProperty("parentCanvas").objectReferenceValue = canvas;
            so.FindProperty("mapViewport").objectReferenceValue = viewport;
            so.FindProperty("mapContent").objectReferenceValue = content;
            so.FindProperty("playerMarker").objectReferenceValue = plMarker;
            so.FindProperty("waypointMarker").objectReferenceValue = wpMarker;
            so.FindProperty("statusInfoText").objectReferenceValue = statusTxt;
            so.FindProperty("selectedPinText").objectReferenceValue = pinInfoTxt;

            SerializedProperty lmProp = so.FindProperty("landmarks");
            lmProp.arraySize = serializedLandmarks.Count;
            for (int i = 0; i < serializedLandmarks.Count; i++)
            {
                SerializedProperty el = lmProp.GetArrayElementAtIndex(i);
                el.FindPropertyRelative("title").stringValue = serializedLandmarks[i].title;
                el.FindPropertyRelative("worldPos").vector3Value = serializedLandmarks[i].worldPos;
                el.FindPropertyRelative("markerColor").colorValue = serializedLandmarks[i].markerColor;
                el.FindPropertyRelative("markerRect").objectReferenceValue = serializedLandmarks[i].markerRect;
            }
            so.ApplyModifiedProperties();

            rootRect.gameObject.SetActive(false);
        }

        private static Vector2 WorldToPixel(Vector2 worldXZ)
        {
            float px = (worldXZ.x / WorldGridConfig.WorldWidthMeters) * (MapResolution - 1);
            float py = (worldXZ.y / WorldGridConfig.WorldLengthMeters) * (MapResolution - 1);
            return new Vector2(px, py);
        }

        private static void DrawThickLine(Color32[] pixels, Vector2 a, Vector2 b, float radius, Color32 color)
        {
            int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 1), 0, MapResolution - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 1), 0, MapResolution - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 1), 0, MapResolution - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 1), 0, MapResolution - 1);

            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float rSq = radius * radius;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float dSq;
                    if (lenSq < 1e-4f)
                    {
                        dSq = (p - a).sqrMagnitude;
                    }
                    else
                    {
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                        dSq = (p - (a + ab * t)).sqrMagnitude;
                    }

                    if (dSq <= rSq)
                    {
                        pixels[y * MapResolution + x] = color;
                    }
                }
            }
        }

        private static void RasterizePolygon(Color32[] pixels, List<Vector2> worldPoly, Color32 color)
        {
            if (worldPoly == null || worldPoly.Count < 3) return;
            List<Vector2> pxPoly = new List<Vector2>(worldPoly.Count);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;

            foreach (Vector2 w in worldPoly)
            {
                Vector2 p = WorldToPixel(w);
                pxPoly.Add(p);
                if (p.x < minX) minX = p.x; if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y; if (p.y > maxY) maxY = p.y;
            }

            int x0 = Mathf.Clamp(Mathf.FloorToInt(minX), 0, MapResolution - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(maxX), 0, MapResolution - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, MapResolution - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(maxY), 0, MapResolution - 1);

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (IsPointInPoly(x + 0.5f, y + 0.5f, pxPoly))
                    {
                        pixels[y * MapResolution + x] = color;
                    }
                }
            }
        }

        private static bool IsPointInPoly(float x, float y, List<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if (((a.y > y) != (b.y > y)) && (x < (b.x - a.x) * (y - a.y) / ((b.y - a.y) + 1e-6f) + a.x))
                    inside = !inside;
            }
            return inside;
        }

        private static Color32 BlendColor(Color32 a, Color32 b, float t)
        {
            return new Color32(
                (byte)Mathf.Lerp(a.r, b.r, t),
                (byte)Mathf.Lerp(a.g, b.g, t),
                (byte)Mathf.Lerp(a.b, b.b, t),
                255);
        }

        private static float SampleCoast(float[] table, float wz, bool hasCoast)
        {
            if (!hasCoast) return Mathf.Lerp(140f, 1280f, Mathf.InverseLerp(5000f, 1000f, wz));
            float idxF = Mathf.Clamp(wz / 10f, 0f, table.Length - 1.001f);
            int i0 = Mathf.FloorToInt(idxF);
            int i1 = Mathf.Min(i0 + 1, table.Length - 1);
            float v = Mathf.Lerp(table[i0], table[i1], idxF - i0);
            return float.IsNaN(v) ? 500f : v;
        }

        private static float[] BuildCoastLookup(List<Segment2D> segs)
        {
            const int steps = 801;
            float[] table = new float[steps];
            for (int i = 0; i < steps; i++) table[i] = float.NaN;
            if (segs.Count == 0) return table;

            for (int i = 0; i < steps; i++)
            {
                float z = i * 10f, bestX = float.MaxValue; bool hit = false;
                foreach (Segment2D s in segs)
                {
                    float minZ = Mathf.Min(s.A.y, s.B.y), maxZ = Mathf.Max(s.A.y, s.B.y);
                    if (z < minZ || z > maxZ || Mathf.Abs(s.B.y - s.A.y) < 0.001f) continue;
                    float x = Mathf.Lerp(s.A.x, s.B.x, (z - s.A.y) / (s.B.y - s.A.y));
                    if (x < bestX) { bestX = x; hit = true; }
                }
                if (hit) table[i] = bestX;
            }
            int first = -1; for (int i = 0; i < steps; i++) if (!float.IsNaN(table[i])) { first = i; break; }
            if (first == -1) return table;
            for (int i = 0; i < first; i++) table[i] = table[first];
            int last = first;
            for (int i = first + 1; i < steps; i++) if (!float.IsNaN(table[i]))
            {
                for (int k = last + 1; k < i; k++) table[k] = Mathf.Lerp(table[last], table[i], (k - last) / (float)(i - last));
                last = i;
            }
            for (int i = last + 1; i < steps; i++) table[i] = table[last];
            return table;
        }

        private static void ParseLineSegments(string path, List<Segment2D> outSegs)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object o in features)
            {
                if (!(o is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> g) || !g.TryGetValue("coordinates", out object cObj)) continue;
                string t = GetStr(g, "type");
                if (t == "LineString") AddSegs(cObj as List<object>, outSegs);
                else if (t == "MultiLineString" && cObj is List<object> ls) foreach (object l in ls) AddSegs(l as List<object>, outSegs);
            }
        }

        private static void ParseWater(string path, List<List<Vector2>> outPolys, List<Segment2D> outLines)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object o in features)
            {
                if (!(o is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> g) || !g.TryGetValue("coordinates", out object cObj)) continue;
                string t = GetStr(g, "type");
                if (t == "LineString") AddSegs(cObj as List<object>, outLines);
                else if (t == "MultiLineString" && cObj is List<object> ls) foreach (object l in ls) AddSegs(l as List<object>, outLines);
                else if (t == "Polygon" && cObj is List<object> r && r.Count > 0) AddPoly(r[0] as List<object>, outPolys);
                else if (t == "MultiPolygon" && cObj is List<object> ps) foreach (object p in ps) if (p is List<object> pr && pr.Count > 0) AddPoly(pr[0] as List<object>, outPolys);
            }
        }

        private static void ParseRoads(string path, List<RoadVec> outRoads)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object o in features)
            {
                if (!(o is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> g) || !g.TryGetValue("coordinates", out object cObj)) continue;
                var props = f.TryGetValue("properties", out object pObj) ? pObj as Dictionary<string, object> : null;
                string hw = GetStr(props, "highway");
                string t = GetStr(g, "type");
                if (t == "LineString") AddRoad(cObj as List<object>, hw, outRoads);
                else if (t == "MultiLineString" && cObj is List<object> ls) foreach (object l in ls) AddRoad(l as List<object>, hw, outRoads);
            }
        }

        private static void ParseBuildings(string path, List<List<Vector2>> outPolys)
        {
            if (!TryReadFeatures(path, out List<object> features)) return;
            foreach (object o in features)
            {
                if (!(o is Dictionary<string, object> f) || !f.TryGetValue("geometry", out object gObj) || !(gObj is Dictionary<string, object> g) || !g.TryGetValue("coordinates", out object cObj)) continue;
                string t = GetStr(g, "type");
                if (t == "Polygon" && cObj is List<object> r && r.Count > 0) AddPoly(r[0] as List<object>, outPolys);
                else if (t == "MultiPolygon" && cObj is List<object> ps) foreach (object p in ps) if (p is List<object> pr && pr.Count > 0) AddPoly(pr[0] as List<object>, outPolys);
            }
        }

        private static void AddSegs(List<object> list, List<Segment2D> outSegs)
        {
            if (list == null || list.Count < 2) return;
            Vector2? prev = null;
            foreach (object c in list)
            {
                if (!(c is List<object> pair) || pair.Count < 2 || !(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                Vector2 cur = new Vector2(wp.x, wp.z);
                if (prev.HasValue) outSegs.Add(new Segment2D { A = prev.Value, B = cur });
                prev = cur;
            }
        }

        private static void AddRoad(List<object> list, string hw, List<RoadVec> outRoads)
        {
            if (list == null || list.Count < 2) return;
            List<Vector2> pts = new List<Vector2>();
            foreach (object c in list)
            {
                if (!(c is List<object> pair) || pair.Count < 2 || !(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                pts.Add(new Vector2(wp.x, wp.z));
            }
            if (pts.Count >= 2) outRoads.Add(new RoadVec { Highway = hw, Points = pts });
        }

        private static void AddPoly(List<object> ring, List<List<Vector2>> outPolys)
        {
            if (ring == null || ring.Count < 3) return;
            List<Vector2> pts = new List<Vector2>();
            foreach (object c in ring)
            {
                if (!(c is List<object> pair) || pair.Count < 2 || !(pair[0] is double lon) || !(pair[1] is double lat)) continue;
                Vector3 wp = KozhikodeGeoReference.LatLonToUnity(lat, lon);
                pts.Add(new Vector2(wp.x, wp.z));
            }
            if (pts.Count >= 3) outPolys.Add(pts);
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        private static Text CreateText(string content, Transform parent, Font font, int size, FontStyle style, Color col, TextAnchor align)
        {
            GameObject go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            Text t = go.AddComponent<Text>();
            t.text = content; t.font = font; t.fontSize = size; t.fontStyle = style; t.color = col; t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        private static Button CreateButton(string name, Transform parent, Font font, string label, Color bgCol, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            RectTransform rt = CreateRect(name, parent, aMin, aMax, pivot, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = bgCol;
            Button btn = rt.gameObject.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.highlightedColor = bgCol * 1.25f;
            cb.pressedColor = bgCol * 0.85f;
            btn.colors = cb;

            Text t = CreateText(label, rt, font, 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one; t.rectTransform.sizeDelta = Vector2.zero;
            return btn;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            return (dict != null && dict.TryGetValue(key, out object v) && v is string s) ? s : string.Empty;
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
                SkipWs(s, ref i); if (i >= s.Length) return null; char c = s[i];
                if (c == '{') return ParseObj(s, ref i);
                if (c == '[') return ParseArr(s, ref i);
                if (c == '"') return ParseStr(s, ref i);
                if (c == 't' && i + 3 < s.Length && s.Substring(i, 4) == "true") { i += 4; return true; }
                if (c == 'f' && i + 4 < s.Length && s.Substring(i, 5) == "false") { i += 5; return false; }
                if (c == 'n' && i + 3 < s.Length && s.Substring(i, 4) == "null") { i += 4; return null; }
                return ParseNum(s, ref i);
            }
            private static Dictionary<string, object> ParseObj(string s, ref int i)
            {
                var d = new Dictionary<string, object>(); i++;
                while (i < s.Length)
                {
                    SkipWs(s, ref i); if (i < s.Length && s[i] == '}') { i++; return d; }
                    string k = ParseStr(s, ref i); SkipWs(s, ref i); if (i < s.Length && s[i] == ':') i++;
                    object v = ParseValue(s, ref i); if (k != null) d[k] = v;
                    SkipWs(s, ref i); if (i < s.Length && s[i] == ',') i++;
                }
                return d;
            }
            private static List<object> ParseArr(string s, ref int i)
            {
                var l = new List<object>(); i++;
                while (i < s.Length)
                {
                    SkipWs(s, ref i); if (i < s.Length && s[i] == ']') { i++; return l; }
                    l.Add(ParseValue(s, ref i)); SkipWs(s, ref i); if (i < s.Length && s[i] == ',') i++;
                }
                return l;
            }
            private static string ParseStr(string s, ref int i)
            {
                if (i >= s.Length || s[i] != '"') return null; i++; int st = i;
                while (i < s.Length) { if (s[i] == '\\') { i += 2; continue; } if (s[i] == '"') { string r = s.Substring(st, i - st); i++; return r; } i++; }
                return s.Substring(st);
            }
            private static double ParseNum(string s, ref int i)
            {
                int st = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
                return double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0.0;
            }
            private static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        }
    }
}
