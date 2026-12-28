using System;
using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace KozhikodeOpenWorld.UI
{
    /// <summary>
    /// Full GTA-style Pause & Interactive 8x8 km Kozhikode World Map (toggle with M or Esc).
    /// Supports scroll zoom, drag pan, right-click GPS waypoint pinning, landmark focus,
    /// safe chunk-aware Fast Travel, Save/Load, and quick Time/Weather switching.
    /// </summary>
    public class WorldMapPauseMenu : MonoBehaviour
    {
        [Serializable]
        public class MapLandmark
        {
            public string title;
            public Vector3 worldPos;
            public Color markerColor = Color.white;
            [HideInInspector] public RectTransform markerRect;
        }

        [Header("Root & Canvas")]
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private Canvas parentCanvas;

        [Header("Map Viewport & Content")]
        [SerializeField] private RectTransform mapViewport;
        [SerializeField] private RectTransform mapContent;
        [SerializeField] private RectTransform playerMarker;
        [SerializeField] private RectTransform waypointMarker;
        [SerializeField] private Text statusInfoText;
        [SerializeField] private Text selectedPinText;

        [Header("Landmarks")]
        [SerializeField] private List<MapLandmark> landmarks = new List<MapLandmark>();

        private float _zoom = 1.6f;
        private bool _isDragging;
        private Vector2 _lastMouseScreen;
        private Vector3 _focusedTargetPos = new Vector3(2350f, 0f, 3450f);
        private string _focusedLabel = "Mananchira / SM Street";
        private float _prevTimeScale = 1f;
        private bool _mapLayoutAdjustedFor12x8;

        public static bool IsPaused { get; private set; }

        private void Awake()
        {
            if (parentCanvas == null) parentCanvas = GetComponentInParent<Canvas>();
            // Stage 19 moved Home to Kovoor but left the Stage 12 button caption.
            if (menuRoot != null && landmarks.Count > 0 && landmarks[0].title.Contains("Kovoor"))
            {
                landmarks[0].title = "Kovoor Safe House";
                foreach (Button button in menuRoot.GetComponentsInChildren<Button>(true))
                {
                    if (button.name != "Btn_Landmark_0") continue;
                    Text caption = button.GetComponentInChildren<Text>(true);
                    if (caption != null) caption.text = landmarks[0].title;
                    break;
                }
            }
            if (menuRoot != null) menuRoot.SetActive(false);
            IsPaused = false;
        }

        private void OnDestroy()
        {
            if (IsPaused)
            {
                IsPaused = false;
                Time.timeScale = 1f;
                AudioListener.pause = false;
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.mKey.wasPressedThisFrame)
                {
                    ToggleMenu();
                    return;
                }

                if (IsPaused && kb.escapeKey.wasPressedThisFrame)
                {
                    CloseMenu();
                    return;
                }
            }

            if (!IsPaused) return;

            HandleMapMouseInput();
            UpdateMapMarkers();
            UpdateInfoLabels();
        }

        public void ToggleMenu()
        {
            if (IsPaused) CloseMenu();
            else OpenMenu();
        }

        public void OpenMenu()
        {
            if (menuRoot == null) return;
            IsPaused = true;
            _prevTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            menuRoot.SetActive(true);
            Ensure12x8MapAlignment();

            Vector3 pPos = GetActiveWorldPosition();
            if (pPos.y < -10f) pPos = new Vector3(2350f, 0f, 3450f);
            CenterMapOnWorld(pPos, 1.8f);
            UpdateMapMarkers();
            UpdateInfoLabels();
        }

        public void CloseMenu()
        {
            if (menuRoot != null) menuRoot.SetActive(false);
            IsPaused = false;
            _isDragging = false;
            Time.timeScale = _prevTimeScale;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void FocusLandmark(int index)
        {
            if (index < 0 || index >= landmarks.Count) return;
            MapLandmark lm = landmarks[index];
            _focusedTargetPos = lm.worldPos;
            _focusedLabel = lm.title;
            MinimapRadar.SetWaypoint(lm.worldPos);
            CenterMapOnWorld(lm.worldPos, Mathf.Max(_zoom, 2.4f));
        }

        public void FastTravelToWaypoint()
        {
            Vector3 target = MinimapRadar.ActiveWaypoint ?? _focusedTargetPos;
            Transform traveler = GetTravelerTransform();
            CloseMenu();

            if (traveler == null) return;

            // Exit Safe House / Chaya Kada interior cleanly if fast traveling from indoors.
            foreach (InteriorEnvironmentZone zone in FindObjectsByType<InteriorEnvironmentZone>(FindObjectsSortMode.None))
            {
                if (zone.IsPlayerInside) zone.ExitZone();
            }

            if (WorldChunkStreamer.Instance != null)
            {
                WorldChunkStreamer.Instance.TeleportSafely(traveler, target, () =>
                {
                    GtaHudManager hud = FindFirstObjectByType<GtaHudManager>();
                    if (hud != null) hud.ShowBanner("FAST TRAVEL COMPLETE", _focusedLabel);
                });
            }
            else
            {
                CharacterController cc = traveler.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                traveler.position = new Vector3(target.x, 8f, target.z);
                if (cc != null) cc.enabled = true;
            }
        }

        public void ClearWaypoint()
        {
            MinimapRadar.SetWaypoint(null);
            _focusedLabel = "None";
        }

        public void TriggerQuickSave()
        {
            if (SaveGameManager.Instance != null) SaveGameManager.Instance.QuickSave();
        }

        public void TriggerQuickLoad()
        {
            if (SaveGameManager.Instance != null)
            {
                CloseMenu();
                SaveGameManager.Instance.LoadGame(showBanner: true);
            }
        }

        public void SetTimePreset(float hours)
        {
            TimeOfDayManager tod = FindFirstObjectByType<TimeOfDayManager>();
            if (tod != null) tod.SetTimeOfDay(hours);
        }

        public void SetWeatherPreset(int weatherIndex)
        {
            KeralaWeatherManager wm = FindFirstObjectByType<KeralaWeatherManager>();
            if (wm != null) wm.SetWeather((KeralaWeatherType)Mathf.Clamp(weatherIndex, 0, 2));
        }

        private void HandleMapMouseInput()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || mapViewport == null || mapContent == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            bool insideViewport = RectTransformUtility.RectangleContainsScreenPoint(mapViewport, mousePos, null);

            if (insideViewport)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float oldZoom = _zoom;
                    _zoom = Mathf.Clamp(_zoom * (scrollY > 0f ? 1.18f : 0.85f), 0.9f, 6.0f);
                    if (Mathf.Abs(_zoom - oldZoom) > 0.001f)
                    {
                        float factor = _zoom / oldZoom;
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(mapViewport, mousePos, null, out Vector2 viewLocal);
                        Vector2 offset = mapContent.anchoredPosition - viewLocal;
                        mapContent.localScale = new Vector3(_zoom, _zoom, 1f);
                        mapContent.anchoredPosition = viewLocal + offset * factor;
                        ClampPan();
                    }
                }

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    _isDragging = true;
                    _lastMouseScreen = mousePos;
                }

                if (mouse.rightButton.wasPressedThisFrame)
                {
                    if (TryScreenToWorld(mousePos, out Vector3 worldPt))
                    {
                        if (MinimapRadar.ActiveWaypoint.HasValue &&
                            Vector2.Distance(new Vector2(MinimapRadar.ActiveWaypoint.Value.x, MinimapRadar.ActiveWaypoint.Value.z),
                                             new Vector2(worldPt.x, worldPt.z)) < 160f / _zoom)
                        {
                            ClearWaypoint();
                        }
                        else
                        {
                            MinimapRadar.SetWaypoint(worldPt);
                            _focusedTargetPos = worldPt;
                            _focusedLabel = "Custom GPS Pin";
                        }
                    }
                }
            }

            if (_isDragging)
            {
                if (mouse.leftButton.isPressed)
                {
                    float scaleFactor = parentCanvas != null && parentCanvas.scaleFactor > 0f ? parentCanvas.scaleFactor : 1f;
                    Vector2 delta = (mousePos - _lastMouseScreen) / scaleFactor;
                    _lastMouseScreen = mousePos;
                    mapContent.anchoredPosition += delta;
                    ClampPan();
                }
                else
                {
                    _isDragging = false;
                }
            }
        }

        private void CenterMapOnWorld(Vector3 worldPos, float targetZoom)
        {
            if (mapContent == null) return;
            _zoom = Mathf.Clamp(targetZoom, 0.9f, 6.0f);
            mapContent.localScale = new Vector3(_zoom, _zoom, 1f);

            Vector2 localMapPos = WorldToMapLocal(worldPos);
            mapContent.anchoredPosition = -localMapPos * _zoom;
            ClampPan();
        }

        private void ClampPan()
        {
            if (mapViewport == null || mapContent == null) return;
            float halfContentW = mapContent.rect.width * 0.5f * _zoom;
            float halfContentH = mapContent.rect.height * 0.5f * _zoom;
            float maxX = Mathf.Max(80f, halfContentW - mapViewport.rect.width * 0.25f);
            float maxY = Mathf.Max(80f, halfContentH - mapViewport.rect.height * 0.25f);

            Vector2 p = mapContent.anchoredPosition;
            p.x = Mathf.Clamp(p.x, -maxX, maxX);
            p.y = Mathf.Clamp(p.y, -maxY, maxY);
            mapContent.anchoredPosition = p;
        }

        private void UpdateMapMarkers()
        {
            if (mapContent == null) return;

            if (playerMarker != null)
            {
                Transform t = GetTravelerTransform();
                Vector3 pPos = t != null ? t.position : new Vector3(2350f, 0f, 3450f);
                if (pPos.y < -10f) pPos = new Vector3(2350f, 0f, 3450f);
                playerMarker.anchoredPosition = WorldToMapLocal(pPos);
                if (t != null) playerMarker.localRotation = Quaternion.Euler(0f, 0f, -t.eulerAngles.y);
            }

            if (waypointMarker != null)
            {
                bool hasWp = MinimapRadar.ActiveWaypoint.HasValue;
                if (waypointMarker.gameObject.activeSelf != hasWp) waypointMarker.gameObject.SetActive(hasWp);
                if (hasWp)
                {
                    waypointMarker.anchoredPosition = WorldToMapLocal(MinimapRadar.ActiveWaypoint.Value);
                }
            }

            foreach (MapLandmark lm in landmarks)
            {
                if (lm.markerRect != null)
                {
                    lm.markerRect.anchoredPosition = WorldToMapLocal(lm.worldPos);
                    lm.markerRect.localScale = Vector3.one / Mathf.Max(0.75f, _zoom * 0.65f);
                }
            }

            if (playerMarker != null) playerMarker.localScale = Vector3.one / Mathf.Max(0.75f, _zoom * 0.65f);
            if (waypointMarker != null) waypointMarker.localScale = Vector3.one / Mathf.Max(0.75f, _zoom * 0.65f);
        }

        private void UpdateInfoLabels()
        {
            Vector3 pPos = GetActiveWorldPosition();
            if (statusInfoText != null)
            {
                var (lat, lon) = KozhikodeGeoReference.UnityToLatLon(pPos);
                int chunk = WorldGridConfig.WorldToChunkId(pPos);
                int loaded = WorldChunkStreamer.Instance != null ? WorldChunkStreamer.Instance.LoadedChunkCount : 0;
                PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
                int cash = stats != null ? stats.CashInr : 0;
                statusInfoText.text = $"Chunk {(chunk > 0 ? chunk.ToString("00") : "--")}  |  Loaded: {loaded}  |  GPS: {lat:F4} N, {lon:F4} E  |  Cash: ₹ {cash:N0}";
            }

            if (selectedPinText != null)
            {
                if (MinimapRadar.ActiveWaypoint.HasValue)
                {
                    float distM = Vector2.Distance(new Vector2(pPos.x, pPos.z), new Vector2(MinimapRadar.ActiveWaypoint.Value.x, MinimapRadar.ActiveWaypoint.Value.z));
                    selectedPinText.text = $"GPS PIN: {_focusedLabel}  ({distM / 1000f:F2} km away)";
                }
                else
                {
                    selectedPinText.text = "Right-click anywhere on map to place GPS Pin";
                }
            }
        }

        private Vector2 WorldToMapLocal(Vector3 worldPos)
        {
            float nx = Mathf.Clamp01(worldPos.x / WorldGridConfig.WorldWidthMeters) - 0.5f;
            float nz = Mathf.Clamp01(worldPos.z / WorldGridConfig.WorldLengthMeters) - 0.5f;
            return new Vector2(nx * mapContent.rect.width, nz * mapContent.rect.height);
        }

        private bool TryScreenToWorld(Vector2 screenPos, out Vector3 worldPos)
        {
            worldPos = Vector3.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapContent, screenPos, null, out Vector2 localPt))
            {
                return false;
            }

            float nx = localPt.x / mapContent.rect.width + 0.5f;
            float nz = localPt.y / mapContent.rect.height + 0.5f;
            if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) return false;

            worldPos = new Vector3(nx * WorldGridConfig.WorldWidthMeters, 0f, nz * WorldGridConfig.WorldLengthMeters);
            return true;
        }

        private Vector3 GetActiveWorldPosition()
        {
            Transform t = GetTravelerTransform();
            return t != null ? t.position : new Vector3(2350f, 0f, 3450f);
        }

        private static Transform GetTravelerTransform()
        {
            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (stats == null) return null;

            PlayerVehicleInteractor interactor = stats.GetComponent<PlayerVehicleInteractor>();
            if (interactor != null && interactor.CurrentVehicle != null)
            {
                return interactor.CurrentVehicle.transform;
            }
            return stats.transform;
        }

        private void Ensure12x8MapAlignment()
        {
            if (_mapLayoutAdjustedFor12x8 || mapContent == null || WorldGridConfig.GridColumns != 12)
            {
                return;
            }
            _mapLayoutAdjustedFor12x8 = true;

            RawImage baseRaw = mapContent.GetComponent<RawImage>();
            Image baseImg = mapContent.GetComponent<Image>();
            if (baseRaw == null && baseImg == null) return;

            // Expand mapContent 1.5x horizontally so the 8x8 km baked map stays 1:1 in the left 2/3 (0..8000m)
            // and the 4x8 km East extension (8000..12000m) occupies the right 1/3.
            Vector2 sd = mapContent.sizeDelta;
            mapContent.sizeDelta = new Vector2(sd.x * 1.5f, sd.y);

            GameObject eastPanel = new GameObject("MapEast_4x8");
            eastPanel.transform.SetParent(mapContent, false);
            eastPanel.transform.SetAsFirstSibling();
            Image eastImg = eastPanel.AddComponent<Image>();
            eastImg.color = new Color(0.13f, 0.22f, 0.14f, 1f);
            eastImg.raycastTarget = false;
            RectTransform eastRt = eastImg.rectTransform;
            eastRt.anchorMin = new Vector2(8f / 12f, 0f);
            eastRt.anchorMax = new Vector2(1f, 1f);
            eastRt.offsetMin = Vector2.zero;
            eastRt.offsetMax = Vector2.zero;

            GameObject westPanel = new GameObject("Map8x8_Base");
            westPanel.transform.SetParent(mapContent, false);
            westPanel.transform.SetAsFirstSibling();
            RectTransform westRt = westPanel.AddComponent<RectTransform>();
            westRt.anchorMin = new Vector2(0f, 0f);
            westRt.anchorMax = new Vector2(8f / 12f, 1f);
            westRt.offsetMin = Vector2.zero;
            westRt.offsetMax = Vector2.zero;

            if (baseRaw != null)
            {
                RawImage wRaw = westPanel.AddComponent<RawImage>();
                wRaw.texture = baseRaw.texture;
                wRaw.color = baseRaw.color;
                wRaw.raycastTarget = false;
                baseRaw.enabled = false;
            }
            else if (baseImg != null)
            {
                Image wImg = westPanel.AddComponent<Image>();
                wImg.sprite = baseImg.sprite;
                wImg.color = baseImg.color;
                wImg.raycastTarget = false;
                baseImg.enabled = false;
            }
        }
    }
}
