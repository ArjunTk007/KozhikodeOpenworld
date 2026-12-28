using System.Collections;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Player
{
    /// <summary>
    /// Tracks player Health, Armor, Cash (INR), and GTA Wanted Stars (0..5) with automatic cooldown.
    /// F2 adds a test Wanted Star, F3 clears Wanted Stars.
    /// </summary>
    public class PlayerStatsAndWanted : MonoBehaviour
    {
        [Header("Vitals & Cash")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float health = 100f;
        [SerializeField] private float maxArmor = 100f;
        [SerializeField] private float armor = 50f;
        [SerializeField] private int cashInr = 1500;

        [Header("Wanted System")]
        [SerializeField] private int wantedStars = 0;
        [SerializeField] private float wantedCooldownSeconds = 24f;

        private float _cooldownTimer;
        private int _crimePoints;

        public static PlayerStatsAndWanted Instance { get; private set; }

        public float Health => health;
        public float MaxHealth => maxHealth;
        public float Armor => armor;
        public float MaxArmor => maxArmor;
        public int CashInr => cashInr;
        public int WantedStars => wantedStars;
        public bool IsIncapacitated { get; private set; }
        public bool IsWantedFlashing => wantedStars > 0 && _cooldownTimer > wantedCooldownSeconds - 5f;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (IsIncapacitated) Time.timeScale = 1f;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f2Key.wasPressedThisFrame) ReportCrime(2);
                if (kb.f3Key.wasPressedThisFrame) ClearWanted();
            }

            // Entering an interior (e.g. Safe House) clears heat after a short moment.
            if (wantedStars > 0 && transform.position.y < -10f)
            {
                ClearWanted();
                return;
            }

            if (wantedStars > 0)
            {
                _cooldownTimer += Time.deltaTime;
                if (_cooldownTimer >= wantedCooldownSeconds)
                {
                    wantedStars = Mathf.Max(0, wantedStars - 1);
                    _cooldownTimer = 0f;
                    if (wantedStars == 0) _crimePoints = 0;
                }
            }
        }

        public void ReportCrime(int severity = 1)
        {
            _crimePoints += Mathf.Max(1, severity);
            _cooldownTimer = 0f;

            // Balanced GTA star thresholds: 1-2 = 1★ (arrest attempt), 3-5 = 2★ (gunfire chase), 6-9 = 3★, 10-14 = 4★, 15+ = 5★.
            int targetStars = _crimePoints >= 15 ? 5
                            : _crimePoints >= 10 ? 4
                            : _crimePoints >= 6 ? 3
                            : _crimePoints >= 3 ? 2
                            : 1;

            if (targetStars > wantedStars)
            {
                wantedStars = targetStars;
            }
        }

        public void ResetCooldownFromPoliceSight()
        {
            if (wantedStars > 0)
            {
                _cooldownTimer = 0f;
            }
        }

        public void ClearWanted()
        {
            wantedStars = 0;
            _crimePoints = 0;
            _cooldownTimer = 0f;
        }

        public void AddCash(int amount)
        {
            cashInr = Mathf.Max(0, cashInr + amount);
        }

        public void RestoreSavedState(float savedHealth, float savedArmor, int savedCash)
        {
            health = Mathf.Clamp(savedHealth, 10f, maxHealth);
            armor = Mathf.Clamp(savedArmor, 0f, maxArmor);
            cashInr = Mathf.Max(0, savedCash);
            ClearWanted();
        }

        public void RestoreFullHealth()
        {
            health = maxHealth;
            ClearWanted();
        }

        public void ApplyDamage(float amount)
        {
            if (IsIncapacitated || amount <= 0f) return;
            if (armor > 0f)
            {
                float absorbed = Mathf.Min(armor, amount * 0.65f);
                armor -= absorbed;
                amount -= absorbed;
            }

            health = Mathf.Max(0f, health - amount);
            if (health <= 0f)
            {
                TriggerWasted();
            }
        }

        public void TriggerWasted()
        {
            if (IsIncapacitated) return;
            health = 0f;
            StartCoroutine(HandleOutcomeCoroutine(
                "WASTED",
                "Kasaba General Hospital  •  Medical Bill ₹ 100",
                new Color(0.92f, 0.22f, 0.22f),
                11.2567,
                75.7723,
                100,
                true));
        }

        public void TriggerBusted()
        {
            if (IsIncapacitated) return;
            StartCoroutine(HandleOutcomeCoroutine(
                "BUSTED",
                "Town Police Station  •  Bail Fine ₹ 250",
                new Color(0.24f, 0.58f, 0.96f),
                11.2546,
                75.7780,
                250,
                false));
        }

        private IEnumerator HandleOutcomeCoroutine(
            string title,
            string subtitle,
            Color accentColor,
            double targetLat,
            double targetLon,
            int feeInr,
            bool restoreFullHealth)
        {
            IsIncapacitated = true;
            Time.timeScale = 0.35f;

            GtaHudManager hud = FindAnyObjectByType<GtaHudManager>();
            if (hud != null)
            {
                hud.ShowOutcomeOverlay(title, subtitle, accentColor, 2.8f);
            }

            yield return new WaitForSecondsRealtime(1.85f);
            Time.timeScale = 1f;

            PlayerVehicleInteractor interactor = GetComponent<PlayerVehicleInteractor>();
            if (interactor != null && interactor.CurrentVehicle != null)
            {
                interactor.ForceExitForRespawn();
            }

            ClearWanted();
            PoliceManager policeMgr = FindAnyObjectByType<PoliceManager>();
            if (policeMgr != null)
            {
                policeMgr.DespawnAllActivePolice();
            }

            cashInr = Mathf.Max(0, cashInr - feeInr);
            if (restoreFullHealth)
            {
                health = maxHealth;
                armor = 0f;
            }
            else
            {
                health = Mathf.Max(health, 50f);
            }

            Vector3 targetPos = KozhikodeGeoReference.LatLonToUnity(targetLat, targetLon);
            if (WorldChunkStreamer.Instance != null)
            {
                bool done = false;
                WorldChunkStreamer.Instance.TeleportSafely(transform, targetPos, () => done = true);
                float timeout = 4f;
                while (!done && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
            }
            else
            {
                targetPos.y = 6f;
                CharacterController cc = GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                transform.position = targetPos;
                if (cc != null) cc.enabled = true;
            }

            yield return new WaitForSecondsRealtime(0.55f);
            if (hud != null)
            {
                hud.HideOutcomeOverlay();
            }

            IsIncapacitated = false;
        }
    }
}
