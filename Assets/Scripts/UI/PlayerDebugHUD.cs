using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.UI
{
    /// <summary>
    /// Lightweight development HUD showing current Kozhikode chunk, GPS coordinates,
    /// movement/driving speed, vehicle interaction prompt, and controls (toggle with F1).
    /// </summary>
    public class PlayerDebugHUD : MonoBehaviour
    {
        [SerializeField] private ThirdPersonPlayerController player;
        [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
        [SerializeField] private TimeOfDayManager timeManager;
        [SerializeField] private KeralaWeatherManager weatherManager;
        private bool _visible = true;

        public void SetPlayer(ThirdPersonPlayerController controller)
        {
            player = controller;
            vehicleInteractor = controller != null ? controller.GetComponent<PlayerVehicleInteractor>() : null;
        }

        private void Awake()
        {
            if (vehicleInteractor == null && player != null)
            {
                vehicleInteractor = player.GetComponent<PlayerVehicleInteractor>();
            }
            if (timeManager == null) timeManager = GetComponent<TimeOfDayManager>();
            if (weatherManager == null) weatherManager = GetComponent<KeralaWeatherManager>();
            if (FindFirstObjectByType<GtaHudManager>() != null)
            {
                _visible = false; // Hide dev overlay when real GTA HUD is active (press F1 to toggle).
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame)
            {
                _visible = !_visible;
            }
        }

        private void OnGUI()
        {
            if (!_visible || player == null)
            {
                return;
            }

            if (vehicleInteractor == null)
            {
                vehicleInteractor = player.GetComponent<PlayerVehicleInteractor>();
            }
            if (timeManager == null) timeManager = GetComponent<TimeOfDayManager>();
            if (weatherManager == null) weatherManager = GetComponent<KeralaWeatherManager>();

            KeralaVehicleController driving = vehicleInteractor != null ? vehicleInteractor.CurrentVehicle : null;
            KeralaVehicleController nearby = vehicleInteractor != null ? vehicleInteractor.NearbyVehicle : null;

            Vector3 pos = driving != null ? driving.transform.position : player.transform.position;
            int chunkId = WorldGridConfig.WorldToChunkId(pos);
            var (lat, lon) = KozhikodeGeoReference.UnityToLatLon(pos);
            float kmh = driving != null ? driving.SpeedKmh : player.CurrentSpeed * 3.6f;

            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 13,
                padding = new RectOffset(10, 10, 8, 8)
            };

            string chunkText = chunkId > 0 ? $"Chunk {chunkId:00}" : "Outside Grid";
            if (WorldChunkStreamer.Instance != null)
            {
                chunkText += $" (Loaded: {WorldChunkStreamer.Instance.LoadedChunkCount})";
            }
            string timeText = timeManager != null ? timeManager.GetFormattedTime() : "10:30 AM";
            string weatherText = weatherManager != null ? weatherManager.GetWeatherDisplayName() : "Sunshine";

            string text;
            if (driving != null)
            {
                text =
                    $"Kozhikode Open World | {timeText} ({weatherText}) | Driving: {driving.VehicleName}\n" +
                    $"Location: {chunkText} | GPS: {lat:F5} N, {lon:F5} E | Speed: {kmh:F1} km/h\n" +
                    $"Controls: WASD Drive | Space Handbrake | L Lights | H Horn | V View | T Time | R Rain | F Exit";
                GUI.Box(new Rect(14, 14, 710, 72), text, boxStyle);
            }
            else
            {
                InteriorPortal portal = InteriorPortal.ActivePromptPortal;
                string extraPrompts = string.Empty;
                if (nearby != null) extraPrompts += $"\n[Press F to enter {nearby.VehicleName}]";
                if (portal != null) extraPrompts += $"\n[Press E to {portal.PromptLabel}]";

                int boxHeight = 72 + (nearby != null ? 20 : 0) + (portal != null ? 20 : 0);
                text =
                    $"Kozhikode Open World | {timeText} ({weatherText}) | On Foot\n" +
                    $"Location: {chunkText} | GPS: {lat:F5} N, {lon:F5} E | Speed: {kmh:F1} km/h\n" +
                    $"Controls: WASD Move | Shift Sprint | Space Jump | V View | T Time | R Rain | F1 Hide{extraPrompts}";
                GUI.Box(new Rect(14, 14, 680, boxHeight), text, boxStyle);
            }
        }
    }
}
