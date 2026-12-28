using System;
using System.IO;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Managers
{
    [Serializable]
    public class KozhikodeSaveData
    {
        public float playerX;
        public float playerY;
        public float playerZ;
        public float playerYaw;
        public bool insideSafeHouse;
        public float health;
        public float armor;
        public int cashInr;
        public int activeWeaponSlot;
        public float timeOfDayHours;
        public int weatherType;
        public string savedAtTimestamp;
    }

    /// <summary>
    /// JSON Save/Load manager for player Cash, Health, Armor, Position, Weapon, Time, and Weather.
    /// Runs before WorldChunkStreamer.Start() so saved positions stream the right chunks immediately.
    /// Hotkeys: F5 Quick Save | F9 Quick Load | G inside Safe House.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SaveGameManager : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] private bool autoLoadOnStart = true;
        [SerializeField] private string saveFileName = "kozhikode_save.json";

        [Header("Scene References")]
        [SerializeField] private PlayerStatsAndWanted playerStats;
        [SerializeField] private PlayerCombatController combatController;
        [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
        [SerializeField] private TimeOfDayManager timeManager;
        [SerializeField] private KeralaWeatherManager weatherManager;
        [SerializeField] private InteriorEnvironmentZone safeHouseZone;

        private static AudioClip _saveChimeClip;

        public static SaveGameManager Instance { get; private set; }
        public string SaveFilePath => Path.Combine(Application.persistentDataPath, saveFileName);
        public bool HasSaveFile => File.Exists(SaveFilePath);

        private void Awake()
        {
            Instance = this;
            ResolveReferences();

            if (autoLoadOnStart && HasSaveFile)
            {
                LoadGame(showBanner: false);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.f5Key.wasPressedThisFrame)
            {
                QuickSave();
            }
            else if (kb.f9Key.wasPressedThisFrame)
            {
                LoadGame(showBanner: true);
            }
        }

        public void SaveAtSafeHouse()
        {
            ResolveReferences();
            if (playerStats != null)
            {
                playerStats.RestoreFullHealth();
            }

            if (timeManager != null)
            {
                timeManager.AdvanceHours(6f); // Rest 6 hours like GTA Safe House.
            }

            WriteSaveToDisk(insideSafeHouse: true);
            PlaySaveChime();
            ShowHudBanner("GAME SAVED AT SAFE HOUSE", "Health Restored  •  +6 Hours Elapsed");
        }

        public void QuickSave()
        {
            ResolveReferences();
            if (vehicleInteractor != null && vehicleInteractor.CurrentVehicle != null)
            {
                ShowHudBanner("CANNOT SAVE IN VEHICLE", "Exit vehicle first to save progress");
                return;
            }

            bool inSafeHouse = safeHouseZone != null && safeHouseZone.IsPlayerInside;
            WriteSaveToDisk(insideSafeHouse: inSafeHouse);
            PlaySaveChime();
            ShowHudBanner("GAME SAVED", "Progress stored locally");
        }

        public bool LoadGame(bool showBanner = true)
        {
            if (!HasSaveFile)
            {
                if (showBanner) ShowHudBanner("NO SAVE FOUND", "Save at the Safe House bed or press F5");
                return false;
            }

            ResolveReferences();

            try
            {
                string json = File.ReadAllText(SaveFilePath);
                KozhikodeSaveData data = JsonUtility.FromJson<KozhikodeSaveData>(json);
                if (data == null) return false;

                if (safeHouseZone != null)
                {
                    if (data.insideSafeHouse) safeHouseZone.EnterZone();
                    else if (safeHouseZone.IsPlayerInside) safeHouseZone.ExitZone();
                }

                if (playerStats != null)
                {
                    CharacterController cc = playerStats.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    playerStats.transform.position = new Vector3(data.playerX, data.playerY, data.playerZ);
                    playerStats.transform.rotation = Quaternion.Euler(0f, data.playerYaw, 0f);
                    if (cc != null) cc.enabled = true;

                    playerStats.RestoreSavedState(data.health, data.armor, data.cashInr);
                }

                if (combatController != null)
                {
                    combatController.SelectWeapon((WeaponSlot)Mathf.Clamp(data.activeWeaponSlot, 0, 2));
                }

                if (timeManager != null)
                {
                    timeManager.SetTimeOfDay(data.timeOfDayHours);
                }

                if (weatherManager != null)
                {
                    weatherManager.SetWeather((KeralaWeatherType)Mathf.Clamp(data.weatherType, 0, 2));
                }

                if (showBanner)
                {
                    PlaySaveChime();
                    ShowHudBanner("SAVE LOADED", $"Cash: ₹ {data.cashInr:N0}  •  Health: {Mathf.RoundToInt(data.health)}");
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[KozhikodeSave] Failed to load save: {ex.Message}");
                return false;
            }
        }

        private void WriteSaveToDisk(bool insideSafeHouse)
        {
            if (playerStats == null) return;

            Vector3 pos = playerStats.transform.position;
            KozhikodeSaveData data = new KozhikodeSaveData
            {
                playerX = pos.x,
                playerY = pos.y,
                playerZ = pos.z,
                playerYaw = playerStats.transform.eulerAngles.y,
                insideSafeHouse = insideSafeHouse,
                health = playerStats.Health,
                armor = playerStats.Armor,
                cashInr = playerStats.CashInr,
                activeWeaponSlot = combatController != null ? (int)combatController.ActiveSlot : 0,
                timeOfDayHours = timeManager != null ? timeManager.TimeOfDayHours : 10.5f,
                weatherType = weatherManager != null ? (int)weatherManager.CurrentWeather : 0,
                savedAtTimestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };

            File.WriteAllText(SaveFilePath, JsonUtility.ToJson(data, true));
        }

        private void ResolveReferences()
        {
            if (playerStats == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerStats = p.GetComponent<PlayerStatsAndWanted>();
            }
            if (playerStats != null)
            {
                if (combatController == null) combatController = playerStats.GetComponent<PlayerCombatController>();
                if (vehicleInteractor == null) vehicleInteractor = playerStats.GetComponent<PlayerVehicleInteractor>();
            }
            if (timeManager == null) timeManager = GetComponent<TimeOfDayManager>() ?? FindFirstObjectByType<TimeOfDayManager>();
            if (weatherManager == null) weatherManager = GetComponent<KeralaWeatherManager>() ?? FindFirstObjectByType<KeralaWeatherManager>();

            if (safeHouseZone == null)
            {
                foreach (InteriorEnvironmentZone z in Resources.FindObjectsOfTypeAll<InteriorEnvironmentZone>())
                {
                    if (z.gameObject.scene.IsValid() && z.gameObject.name.Contains("SafeHouse"))
                    {
                        safeHouseZone = z;
                        break;
                    }
                }
            }
        }

        private static void ShowHudBanner(string title, string subtitle)
        {
            GtaHudManager hud = FindFirstObjectByType<GtaHudManager>();
            if (hud != null) hud.ShowBanner(title, subtitle);
        }

        private void PlaySaveChime()
        {
            if (_saveChimeClip == null)
            {
                const int sr = 22050;
                int len = sr / 2;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float f = t < 0.14f ? 523.25f : t < 0.28f ? 659.25f : 783.99f;
                    float env = Mathf.Exp(-((t % 0.14f) * 9f));
                    data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.35f;
                }
                _saveChimeClip = AudioClip.Create("ProceduralSaveChime", len, 1, sr, false);
                _saveChimeClip.SetData(data, 0);
            }

            Vector3 soundPos = Camera.main != null ? Camera.main.transform.position : transform.position;
            AudioSource.PlayClipAtPoint(_saveChimeClip, soundPos, 0.7f);
        }
    }
}
