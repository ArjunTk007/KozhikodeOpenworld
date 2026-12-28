using System;
using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace KozhikodeOpenWorld.UI
{
    /// <summary>
    /// Controls the bottom-left circular GTA-style radar minimap, camera zoom-with-speed,
    /// rotating North badge, player arrow, and dynamic landmark/police blips.
    /// </summary>
    public class MinimapRadar : MonoBehaviour
    {
        [Serializable]
        public class StaticBlip
        {
            public string label;
            public Vector3 worldPosition;
            public RectTransform iconRect;
        }

        [Header("Camera & Player")]
        [SerializeField] private Camera minimapCamera;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
        [SerializeField] private PoliceManager policeManager;

        [Header("Zoom & Height")]
        [SerializeField] private float onFootOrthoSize = 72f;
        [SerializeField] private float drivingOrthoSize = 115f;
        [SerializeField] private float cameraHeight = 110f;

        [Header("UI Elements")]
        [SerializeField] private float radarRadiusPx = 94f;
        [SerializeField] private RectTransform playerArrow;
        [SerializeField] private RectTransform northBadge;
        [SerializeField] private List<StaticBlip> staticBlips = new List<StaticBlip>();
        [SerializeField] private List<RectTransform> policeBlipPool = new List<RectTransform>();
        [SerializeField] private RectTransform waypointBlip;

        private float _currentOrthoSize;

        public static Vector3? ActiveWaypoint { get; private set; }

        public static void SetWaypoint(Vector3? worldPos)
        {
            ActiveWaypoint = worldPos;
        }

        internal void SetSafeHousePosition(Vector3 position)
        {
            foreach (StaticBlip blip in staticBlips)
                if (blip.label == "Blip_SafeHouse") blip.worldPosition = position;
        }

        private void Awake()
        {
            _currentOrthoSize = onFootOrthoSize;
            if (minimapCamera != null)
            {
                minimapCamera.enabled = false; // Driven manually in LateUpdate after camera rotates.
            }

            EnsureWaypointIcon();
        }

        private void LateUpdate()
        {
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null)
                {
                    playerTransform = p.transform;
                    vehicleInteractor = p.GetComponent<PlayerVehicleInteractor>();
                }
                else
                {
                    return;
                }
            }

            KeralaVehicleController vehicle = vehicleInteractor != null ? vehicleInteractor.CurrentVehicle : null;
            Transform activeTransform = vehicle != null ? vehicle.transform : playerTransform;

            float speedKmh = vehicle != null ? vehicle.SpeedKmh : 0f;
            float targetOrtho = vehicle != null
                ? Mathf.Lerp(onFootOrthoSize + 15f, drivingOrthoSize, Mathf.Clamp01(speedKmh / 80f))
                : onFootOrthoSize;
            _currentOrthoSize = Mathf.Lerp(_currentOrthoSize, targetOrtho, Time.deltaTime * 4f);

            float camYaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : activeTransform.eulerAngles.y;

            if (minimapCamera != null)
            {
                minimapCamera.orthographicSize = _currentOrthoSize;
                minimapCamera.transform.position = new Vector3(activeTransform.position.x, activeTransform.position.y + cameraHeight, activeTransform.position.z);
                minimapCamera.transform.rotation = Quaternion.Euler(90f, camYaw, 0f);
                minimapCamera.Render();
            }

            if (playerArrow != null)
            {
                float relYaw = activeTransform.eulerAngles.y - camYaw;
                playerArrow.localRotation = Quaternion.Euler(0f, 0f, -relYaw);
            }

            if (northBadge != null)
            {
                float rad = camYaw * Mathf.Deg2Rad;
                Vector2 nPos = new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad)) * (radarRadiusPx - 2f);
                northBadge.anchoredPosition = nPos;
            }

            UpdateStaticBlips(activeTransform.position, camYaw);
            UpdatePoliceBlips(activeTransform.position, camYaw);
            UpdateWaypointBlip(activeTransform.position, camYaw);
        }

        private void EnsureWaypointIcon()
        {
            if (waypointBlip != null || northBadge == null || northBadge.parent == null) return;
            GameObject go = new GameObject("WaypointBlip");
            go.transform.SetParent(northBadge.parent, false);
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.86f, 0.30f, 1.0f, 1f);
            img.raycastTarget = false;
            waypointBlip = img.rectTransform;
            waypointBlip.sizeDelta = new Vector2(13f, 13f);
            waypointBlip.localRotation = Quaternion.Euler(0f, 0f, 45f);
            waypointBlip.gameObject.SetActive(false);
        }

        private void UpdateWaypointBlip(Vector3 centerPos, float camYaw)
        {
            if (waypointBlip == null) return;
            if (!ActiveWaypoint.HasValue)
            {
                if (waypointBlip.gameObject.activeSelf) waypointBlip.gameObject.SetActive(false);
                return;
            }

            if (!waypointBlip.gameObject.activeSelf) waypointBlip.gameObject.SetActive(true);
            waypointBlip.anchoredPosition = ProjectToRadar(ActiveWaypoint.Value, centerPos, camYaw, clampToEdge: true);
        }

        private void UpdateStaticBlips(Vector3 centerPos, float camYaw)
        {
            for (int i = 0; i < staticBlips.Count; i++)
            {
                StaticBlip blip = staticBlips[i];
                if (blip.iconRect == null) continue;
                blip.iconRect.anchoredPosition = ProjectToRadar(blip.worldPosition, centerPos, camYaw, clampToEdge: true);
            }
        }

        private void UpdatePoliceBlips(Vector3 centerPos, float camYaw)
        {
            if (policeBlipPool.Count == 0) return;

            var activeUnits = policeManager != null ? policeManager.ActivePolice : null;
            int count = activeUnits != null ? activeUnits.Count : 0;

            for (int i = 0; i < policeBlipPool.Count; i++)
            {
                RectTransform icon = policeBlipPool[i];
                if (icon == null) continue;

                if (i < count && activeUnits[i] != null)
                {
                    icon.gameObject.SetActive(true);
                    icon.anchoredPosition = ProjectToRadar(activeUnits[i].transform.position, centerPos, camYaw, clampToEdge: true);

                    Image img = icon.GetComponent<Image>();
                    if (img != null)
                    {
                        bool flashRed = Mathf.FloorToInt(Time.time * 6f) % 2 == 0;
                        img.color = flashRed ? new Color(1f, 0.2f, 0.2f) : new Color(0.2f, 0.55f, 1f);
                    }
                }
                else
                {
                    icon.gameObject.SetActive(false);
                }
            }
        }

        private Vector2 ProjectToRadar(Vector3 worldPos, Vector3 centerPos, float camYaw, bool clampToEdge)
        {
            Vector3 delta = worldPos - centerPos;
            float rad = camYaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float xLocal = delta.x * cos - delta.z * sin;
            float yLocal = delta.x * sin + delta.z * cos;

            Vector2 uiPos = new Vector2(xLocal, yLocal) / Mathf.Max(1f, _currentOrthoSize) * radarRadiusPx;
            if (clampToEdge)
            {
                float maxR = radarRadiusPx - 8f;
                if (uiPos.magnitude > maxR)
                {
                    uiPos = uiPos.normalized * maxR;
                }
            }

            return uiPos;
        }
    }
}
