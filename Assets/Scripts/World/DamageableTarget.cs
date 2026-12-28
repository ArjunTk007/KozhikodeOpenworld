using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Universal health & destruction handler for NPCs and Vehicles.
    /// Drops CashPickups when NPCs fall and triggers smoke/explosion when vehicles reach 0 HP.
    /// </summary>
    public class DamageableTarget : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 60f;
        [SerializeField] private bool isVehicle = false;
        [SerializeField] private bool dropCashOnDefeat = true;

        [Header("Vehicle Fire Warning (GTA Style)")]
        [Tooltip("When enabled for vehicles, reaching 0 HP ignites the engine for a few seconds so you can bail out before explosion.")]
        [SerializeField] private bool enableFireCountdownBeforeExplosion = true;
        [SerializeField, Min(0f)] private float fireBurnDuration = 3.5f;
        [SerializeField, Min(0f)] private float explosionBlastRadius = 6.5f;
        [SerializeField, Min(0f)] private float explosionDriverDamage = 75f;
        [SerializeField, Min(0f)] private float explosionNearbyPlayerMaxDamage = 55f;

        private float _health;
        private bool _defeated;
        private bool _isBurning;
        private float _burnTimer;
        private bool _burningFromPlayer;
        private float _lastMinorCrimeTime = -10f;
        private VehicleDamageVfx _vfx;
        private static AudioClip _explosionClip;

        public float Health => _health;
        public float MaxHealth => maxHealth;
        public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_health / maxHealth) : 0f;
        public bool IsBurning => _isBurning;
        public float BurnProgress => (_isBurning && fireBurnDuration > 0f) ? Mathf.Clamp01(_burnTimer / fireBurnDuration) : 0f;
        public bool IsDefeated => _defeated;

        private void Awake()
        {
            _health = maxHealth;
            if (isVehicle)
            {
                _vfx = GetComponent<VehicleDamageVfx>() ?? gameObject.AddComponent<VehicleDamageVfx>();
            }
        }

        private void Update()
        {
            if (_isBurning && !_defeated)
            {
                _burnTimer += Time.deltaTime;
                if (_burnTimer >= fireBurnDuration)
                {
                    HandleDefeat(Vector3.up, _burningFromPlayer);
                }
            }
        }

        public void Configure(float maxHp, bool vehicle, bool dropsCash)
        {
            maxHealth = maxHp;
            _health = maxHp;
            _defeated = false;
            _isBurning = false;
            _burnTimer = 0f;
            isVehicle = vehicle;
            dropCashOnDefeat = dropsCash;
            if (isVehicle && _vfx == null)
            {
                _vfx = GetComponent<VehicleDamageVfx>() ?? gameObject.AddComponent<VehicleDamageVfx>();
            }
            _vfx?.UpdateDamageState(1f, false, false);
        }

        public void RepairFull()
        {
            _health = maxHealth;
            _defeated = false;
            _isBurning = false;
            _burnTimer = 0f;
            _vfx?.UpdateDamageState(1f, false, false);
            GetComponent<BreakableVehicleParts>()?.RepairAllParts();
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDirection, bool fromPlayer = true)
        {
            if (_defeated || amount <= 0f) return;

            if (_isBurning)
            {
                _burnTimer += amount * 0.04f;
                if (fromPlayer) _burningFromPlayer = true;
                if (_burnTimer >= fireBurnDuration)
                {
                    HandleDefeat(hitDirection, _burningFromPlayer);
                }
                return;
            }

            _health = Mathf.Max(0f, _health - amount);

            if (fromPlayer && PlayerStatsAndWanted.Instance != null && Time.time - _lastMinorCrimeTime >= 1.8f)
            {
                _lastMinorCrimeTime = Time.time;
                PlayerStatsAndWanted.Instance.ReportCrime(1);
            }

            if (_health <= 0f)
            {
                if (isVehicle && enableFireCountdownBeforeExplosion && fireBurnDuration > 0.05f)
                {
                    _isBurning = true;
                    _burnTimer = 0f;
                    _burningFromPlayer = fromPlayer;
                    _vfx?.UpdateDamageState(0f, true, false);
                    return;
                }

                HandleDefeat(hitDirection, fromPlayer);
            }
            else
            {
                _vfx?.UpdateDamageState(HealthNormalized, false, false);
                if (!isVehicle && fromPlayer)
                {
                    PedestrianNPC npc = GetComponent<PedestrianNPC>();
                    if (npc != null)
                    {
                        PlayerCombatController combat = PlayerStatsAndWanted.Instance != null
                            ? PlayerStatsAndWanted.Instance.GetComponent<PlayerCombatController>()
                            : null;
                        bool armed = combat != null && combat.ActiveSlot != WeaponSlot.Fists;
                        npc.OnProvokedByPlayer(amount, armed);
                    }
                }
            }
        }

        private void HandleDefeat(Vector3 hitDirection, bool fromPlayer)
        {
            _defeated = true;
            _isBurning = false;

            if (!isVehicle)
            {
                PedestrianNPC npc = GetComponent<PedestrianNPC>();
                if (npc != null)
                {
                    npc.TriggerKnockdown((hitDirection.normalized + Vector3.up * 0.45f) * 6.5f);
                }

                if (dropCashOnDefeat)
                {
                    CashPickup.Spawn(transform.position, Random.Range(60, 220));
                }
                return;
            }

            // Vehicle destruction: explosion impulse, dark charred tint, and wanted escalation.
            if (fromPlayer && PlayerStatsAndWanted.Instance != null)
            {
                PlayerStatsAndWanted.Instance.ReportCrime(2);
            }

            PlayExplosionSound(transform.position);
            _vfx?.PlayExplosionBurst();

            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.AddExplosionForce(18f, transform.position + Vector3.down * 0.5f, 6f, 2.2f, ForceMode.VelocityChange);
            }

            KeralaVehicleController veh = GetComponent<KeralaVehicleController>();
            bool damagedDriverDirectly = false;
            if (veh != null)
            {
                bool wasDriven = veh.IsDriven;
                if (wasDriven && PlayerStatsAndWanted.Instance != null)
                {
                    PlayerStatsAndWanted.Instance.ApplyDamage(explosionDriverDamage);
                    damagedDriverDirectly = true;
                }
                veh.NotifyDestroyed();
            }

            if (!damagedDriverDirectly && explosionBlastRadius > 0.1f && PlayerStatsAndWanted.Instance != null && !PlayerStatsAndWanted.Instance.IsIncapacitated)
            {
                float dist = Vector3.Distance(PlayerStatsAndWanted.Instance.transform.position, transform.position);
                if (dist < explosionBlastRadius)
                {
                    float blastDmg = Mathf.Lerp(explosionNearbyPlayerMaxDamage, 6f, dist / explosionBlastRadius);
                    PlayerStatsAndWanted.Instance.ApplyDamage(blastDmg);
                }
            }

            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r != null && r.material != null && r.material.HasProperty("_BaseColor"))
                {
                    r.material.SetColor("_BaseColor", new Color(0.14f, 0.14f, 0.14f, 1f));
                }
            }
        }

        private static void PlayExplosionSound(Vector3 pos)
        {
            if (_explosionClip == null)
            {
                const int sr = 22050;
                int samples = sr;
                float[] data = new float[samples];
                System.Random rng = new System.Random(999);
                for (int i = 0; i < samples; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 4.2f);
                    float boom = Mathf.Sin(2f * Mathf.PI * 52f * t) * 0.7f;
                    float roar = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.65f;
                    data[i] = Mathf.Clamp((boom + roar) * env * 0.9f, -0.95f, 0.95f);
                }
                _explosionClip = AudioClip.Create("ProceduralExplosion", samples, 1, sr, false);
                _explosionClip.SetData(data, 0);
            }

            AudioSource.PlayClipAtPoint(_explosionClip, pos, 0.9f);
        }
    }
}
