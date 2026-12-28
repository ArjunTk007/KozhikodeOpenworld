using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using UnityEngine;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// AI chase behavior for Kerala Police Jeeps with flashing red/blue rooftop lights.
    /// Pursues the player while WantedStars > 0 and yields if hijacked by the player.
    /// </summary>
    [RequireComponent(typeof(KeralaVehicleController))]
    public class PolicePatrolAI : MonoBehaviour
    {
        [SerializeField] private Renderer redBeacon;
        [SerializeField] private Renderer blueBeacon;
        [SerializeField] private float chaseMaxSpeedKmh = 72f;
        [SerializeField] private float stopDistance = 7.5f;

        [Header("GTA Bust Rules")]
        [Tooltip("Maximum distance (m) for a police unit to arrest/bust the player at 1 star.")]
        [SerializeField, Min(2f)] private float bustDistance = 4.6f;
        [Tooltip("Seconds the player must stay cornered/stopped next to police before BUSTED triggers.")]
        [SerializeField, Min(1.5f)] private float bustHoldSeconds = 4.5f;
        [SerializeField, Min(0.5f)] private float bustMaxPlayerFootSpeed = 2.6f;
        [SerializeField, Min(1f)] private float bustMaxVehicleSpeedKmh = 4.5f;
        [SerializeField, Min(15f)] private float sightRange = 46f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private KeralaVehicleController _vehicle;
        private Transform _target;
        private Material _redMat;
        private Material _blueMat;
        private bool _hijacked;
        private float _flashTimer;
        private float _reverseTimer;
        private float _stuckTimer;
        private float _shootTimer;
        private float _bustWarningCooldown;
        private float _officerDeployCooldown;
        private int _deployedCount;
        private AudioSource _sirenSource;
        private static AudioClip _policeShotClip;
        private static AudioClip _sirenClip;

        // Shared bust progress across all jeeps & foot officers so HUD bar shows cleanly without duplicate timers.
        private static float _globalBustTimer;
        private static int _lastBustUpdateFrame = -1;
        private static bool _officerCloseThisFrame;
        private static float _globalBustHoldSeconds = 4.5f;

        public static float GlobalBustProgress => Mathf.Clamp01(_globalBustTimer / Mathf.Max(0.5f, _globalBustHoldSeconds));

        public static void ClearGlobalBustIfStale()
        {
            if (_lastBustUpdateFrame != Time.frameCount && _globalBustTimer > 0f)
            {
                _globalBustTimer = Mathf.Max(0f, _globalBustTimer - Time.deltaTime * 3.5f);
                _officerCloseThisFrame = false;
                FindAnyObjectByType<GtaHudManager>()?.SetBustProgress(GlobalBustProgress);
            }
        }

        public static void NotifyOfficerCloseForBust(PoliceOfficerAI officer)
        {
            if (officer != null && officer.IsActiveOfficer)
            {
                _officerCloseThisFrame = true;
            }
        }

        public bool IsHijacked => _hijacked;

        public void Initialize(Transform playerTarget)
        {
            _target = playerTarget;
            _hijacked = false;
        }

        private void Awake()
        {
            _vehicle = GetComponent<KeralaVehicleController>();

            if (redBeacon == null)
            {
                Transform r = transform.Find("Visuals/BeaconRed");
                if (r != null) redBeacon = r.GetComponent<Renderer>();
            }
            if (blueBeacon == null)
            {
                Transform b = transform.Find("Visuals/BeaconBlue");
                if (b != null) blueBeacon = b.GetComponent<Renderer>();
            }

            if (redBeacon != null)
            {
                _redMat = redBeacon.material;
                _redMat.EnableKeyword("_EMISSION");
            }
            if (blueBeacon != null)
            {
                _blueMat = blueBeacon.material;
                _blueMat.EnableKeyword("_EMISSION");
            }

            EnsureSirenAudio();
        }

        private void Update()
        {
            if (_vehicle == null) return;

            if (_vehicle.IsDestroyed)
            {
                SetBeacons(false, false);
                SetSirenActive(false, 1);
                enabled = false;
                return;
            }

            if (_vehicle.IsDriven)
            {
                _hijacked = true;
                SetBeacons(false, false);
                SetSirenActive(false, 1);
                enabled = false;
                return;
            }

            if (_target == null && PlayerStatsAndWanted.Instance != null)
            {
                _target = PlayerStatsAndWanted.Instance.transform;
            }

            bool activeChase = PlayerStatsAndWanted.Instance != null && PlayerStatsAndWanted.Instance.WantedStars > 0;
            int stars = PlayerStatsAndWanted.Instance != null ? PlayerStatsAndWanted.Instance.WantedStars : 0;
            UpdateFlashingBeacons(activeChase);
            SetSirenActive(activeChase, stars);

            if (!activeChase || _target == null)
            {
                _deployedCount = 0;
                if (_lastBustUpdateFrame != Time.frameCount)
                {
                    _lastBustUpdateFrame = Time.frameCount;
                    _globalBustTimer = 0f;
                    _officerCloseThisFrame = false;
                    FindAnyObjectByType<GtaHudManager>()?.SetBustProgress(0f);
                }
                _vehicle.SetAIInput(false, 0f, 0f, true);
                return;
            }

            Vector3 toTarget = _target.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;

            bool hasLineOfSight = dist <= sightRange && CheckClearLineOfSight(transform, transform.position + Vector3.up * 1.6f, _target);
            if (hasLineOfSight && PlayerStatsAndWanted.Instance != null)
            {
                PlayerStatsAndWanted.Instance.ResetCooldownFromPoliceSight();
            }

            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;

            // Deploy on-foot Kerala Police officers when the jeep closes in near the player.
            _officerDeployCooldown -= Time.deltaTime;
            int maxOfficersForJeep = stars >= 3 ? 2 : 1;
            float deployDist = stars >= 2 ? 19f : 14.5f;
            if (_deployedCount < maxOfficersForJeep && _officerDeployCooldown <= 0f
                && dist <= deployDist && hasLineOfSight && _vehicle.SpeedKmh < 24f && _target.position.y > -10f)
            {
                Vector3 sideExit = transform.position + transform.right * (_deployedCount % 2 == 0 ? 1.9f : -1.9f) + Vector3.up * 0.1f;
                PoliceOfficerAI officer = PoliceOfficerAI.SpawnFromJeep(sideExit, toTarget.normalized, _target);
                if (officer != null)
                {
                    _deployedCount++;
                    _officerDeployCooldown = 5.5f;
                }
            }

            // Shared GTA bust meter (updated once per frame across all jeeps and foot officers).
            if (_lastBustUpdateFrame != Time.frameCount)
            {
                _lastBustUpdateFrame = Time.frameCount;
                _globalBustHoldSeconds = bustHoldSeconds;
                bool jeepClose = dist <= bustDistance && hasLineOfSight;
                bool anyClose = jeepClose || _officerCloseThisFrame;
                _officerCloseThisFrame = false;

                if (stats != null && stars == 1 && !stats.IsIncapacitated && !WorldMapPauseMenu.IsPaused)
                {
                    PlayerVehicleInteractor interactor = stats.GetComponent<PlayerVehicleInteractor>();
                    ThirdPersonPlayerController footCtrl = stats.GetComponent<ThirdPersonPlayerController>();
                    PlayerParkourController parkour = stats.GetComponent<PlayerParkourController>();

                    bool inVehicle = interactor != null && interactor.CurrentVehicle != null;
                    bool isMovingFastOrClimbing = inVehicle
                        ? interactor.CurrentVehicle.SpeedKmh > bustMaxVehicleSpeedKmh
                        : ((footCtrl != null && footCtrl.CurrentSpeed > bustMaxPlayerFootSpeed)
                           || (parkour != null && parkour.IsPerformingParkour));

                    if (anyClose && !isMovingFastOrClimbing)
                    {
                        _globalBustTimer += Time.deltaTime;
                        if (_globalBustTimer >= 0.8f && Time.time >= _bustWarningCooldown)
                        {
                            _bustWarningCooldown = Time.time + 2.2f;
                            FindAnyObjectByType<GtaHudManager>()?.ShowBanner("POLICE CLOSING IN", "Sprint, climb, or drive away before you get BUSTED!", 1.8f);
                        }

                        if (_globalBustTimer >= bustHoldSeconds)
                        {
                            _globalBustTimer = 0f;
                            FindAnyObjectByType<GtaHudManager>()?.SetBustProgress(0f);
                            stats.TriggerBusted();
                            return;
                        }
                    }
                    else
                    {
                        _globalBustTimer = Mathf.Max(0f, _globalBustTimer - Time.deltaTime * 2.8f);
                    }
                }
                else
                {
                    _globalBustTimer = Mathf.Max(0f, _globalBustTimer - Time.deltaTime * 3.5f);
                }

                FindAnyObjectByType<GtaHudManager>()?.SetBustProgress(GlobalBustProgress);
            }
            else if (dist <= bustDistance && hasLineOfSight && stats != null && stars == 1)
            {
                _officerCloseThisFrame = true;
            }

            if (dist < 24f && hasLineOfSight && stats != null && stars >= 2)
            {
                _shootTimer += Time.deltaTime;
                float fireInterval = stars >= 4 ? 1.45f : stars == 3 ? 1.85f : 2.35f;
                if (_shootTimer >= fireInterval)
                {
                    _shootTimer = 0f;
                    FireAtPlayer(dist, stars);
                }
            }

            float effectiveStopDist = stars >= 3 ? Mathf.Min(stopDistance, 5.5f) : stopDistance;

            if (dist <= effectiveStopDist)
            {
                _vehicle.SetAIInput(true, 0f, 0f, true, 0f);
                return;
            }

            if (_reverseTimer > 0f)
            {
                _reverseTimer -= Time.deltaTime;
                _vehicle.SetAIInput(true, -0.7f, -0.8f, false, 20f);
                return;
            }

            if (_vehicle.SpeedKmh < 2.0f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer > 2.8f)
                {
                    _stuckTimer = 0f;
                    _reverseTimer = 1.2f;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            float angle = Vector3.SignedAngle(transform.forward, toTarget.normalized, Vector3.up);
            float steer = Mathf.Clamp(angle / 32f, -1f, 1f);
            float starMaxSpeed = stars >= 4 ? 108f : stars == 3 ? 94f : stars == 2 ? 82f : chaseMaxSpeedKmh;
            float speedCap = Mathf.Abs(angle) > 55f ? 32f : starMaxSpeed;

            _vehicle.SetAIInput(true, 0.95f, steer, false, speedCap);
        }

        private void UpdateFlashingBeacons(bool active)
        {
            if (!active)
            {
                SetBeacons(false, false);
                return;
            }

            _flashTimer += Time.deltaTime * 7f;
            bool redOn = Mathf.FloorToInt(_flashTimer) % 2 == 0;
            SetBeacons(redOn, !redOn);
        }

        private void SetBeacons(bool redOn, bool blueOn)
        {
            if (_redMat != null)
            {
                _redMat.SetColor(EmissionColorId, redOn ? Color.red * 3.8f : Color.black);
            }

            if (_blueMat != null)
            {
                _blueMat.SetColor(EmissionColorId, blueOn ? new Color(0.1f, 0.45f, 1f) * 3.8f : Color.black);
            }
        }

        public static bool CheckClearLineOfSight(Transform self, Vector3 from, Transform target)
        {
            Vector3 to = target.position + Vector3.up * 1.15f;
            Vector3 dir = to - from;
            float len = dir.magnitude;
            if (len < 0.5f) return true;

            RaycastHit[] hits = Physics.RaycastAll(from, dir / len, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (ht == null || ht == self || ht.IsChildOf(self)) continue;
                if (ht == target || ht.IsChildOf(target)) continue;
                if (ht.GetComponentInParent<KeralaVehicleController>() != null) continue;
                if (ht.GetComponentInParent<PedestrianNPC>() != null) continue;
                if (ht.GetComponentInParent<PoliceOfficerAI>() != null) continue;
                return false;
            }
            return true;
        }

        private void EnsureSirenAudio()
        {
            if (_sirenClip == null)
            {
                // Seamless 1.6s dual-tone Indian/GTA police wail siren.
                const int sr = 22050;
                int len = Mathf.RoundToInt(sr * 1.6f);
                float[] data = new float[len];
                float phase = 0f;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)len;
                    float sweep = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                    float freq = Mathf.Lerp(640f, 1180f, sweep);
                    phase += (2f * Mathf.PI * freq) / sr;
                    float tone = Mathf.Sin(phase) * 0.72f + Mathf.Sin(phase * 2f) * 0.16f;
                    data[i] = Mathf.Clamp(tone * 0.55f, -0.85f, 0.85f);
                }
                _sirenClip = AudioClip.Create("ProceduralPoliceSiren", len, 1, sr, false);
                _sirenClip.SetData(data, 0);
            }

            _sirenSource = gameObject.AddComponent<AudioSource>();
            _sirenSource.clip = _sirenClip;
            _sirenSource.loop = true;
            _sirenSource.playOnAwake = false;
            _sirenSource.spatialBlend = 1f;
            _sirenSource.minDistance = 12f;
            _sirenSource.maxDistance = 115f;
            _sirenSource.rolloffMode = AudioRolloffMode.Linear;
            _sirenSource.volume = 0.42f;
        }

        private void SetSirenActive(bool active, int stars)
        {
            if (_sirenSource == null) return;
            if (active && !_hijacked)
            {
                _sirenSource.pitch = stars >= 3 ? 1.28f : stars == 2 ? 1.12f : 0.96f;
                _sirenSource.volume = stars >= 3 ? 0.48f : 0.36f;
                if (!_sirenSource.isPlaying) _sirenSource.Play();
            }
            else if (_sirenSource.isPlaying)
            {
                _sirenSource.Stop();
            }
        }

        private void FireAtPlayer(float dist, int stars)
        {
            if (PlayerStatsAndWanted.Instance == null || _target == null) return;
            if (_target.position.y < -10f) return;

            if (_policeShotClip == null)
            {
                const int sr = 22050;
                int len = sr / 6;
                float[] data = new float[len];
                System.Random rng = new System.Random(404);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 26f);
                    data[i] = Mathf.Clamp(((float)(rng.NextDouble() * 2 - 1) * 0.8f + Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.4f) * env * 0.7f, -0.9f, 0.9f);
                }
                _policeShotClip = AudioClip.Create("ProceduralPoliceShot", len, 1, sr, false);
                _policeShotClip.SetData(data, 0);
            }

            AudioSource.PlayClipAtPoint(_policeShotClip, transform.position + Vector3.up * 1.5f, 0.55f);

            // Balanced GTA accuracy & damage scaling with star level and range.
            float hitChance = dist < 12f ? (0.48f + stars * 0.05f) : (0.28f + stars * 0.04f);
            if (Random.value < hitChance)
            {
                PlayerStatsAndWanted.Instance.ApplyDamage(stars >= 4 ? 10f : 7f);
            }
        }

        private void OnDestroy()
        {
            if (_redMat != null) Destroy(_redMat);
            if (_blueMat != null) Destroy(_blueMat);
        }
    }
}
