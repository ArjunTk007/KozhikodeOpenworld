using System.Collections;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Player
{
    public enum WeaponSlot
    {
        Fists = 0,
        Pistol = 1,
        Rifle = 2
    }

    /// <summary>
    /// GTA-style combat & weapons controller: 1/2/3 or Q weapon switch (Fists, Pistol, Rifle),
    /// Right-Click over-the-shoulder aim, Left-Click punch/shoot, X reload, tracers, muzzle flash, and audio.
    /// </summary>
    public class PlayerCombatController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private PlayerVehicleInteractor vehicleInteractor;
        [SerializeField] private GameObject pistolModel;
        [SerializeField] private GameObject rifleModel;
        [SerializeField] private Transform muzzleAnchor;

        [Header("Weapon Stats")]
        [SerializeField] private float punchDamage = 32f;
        [SerializeField] private float pistolDamage = 35f;
        [SerializeField] private float rifleDamage = 24f;

        private WeaponSlot _activeSlot = WeaponSlot.Fists;
        private int _pistolAmmo = 12;
        private int _rifleAmmo = 30;
        private const int PistolMagSize = 12;
        private const int RifleMagSize = 30;

        private float _nextFireTime;
        private bool _isReloading;
        private bool _isAiming;

        private AudioSource _audioSource;
        private Light _muzzleLight;
        private LineRenderer _tracerLine;
        private Coroutine _tracerRoutine;

        private static AudioClip _punchClip;
        private static AudioClip _pistolClip;
        private static AudioClip _rifleClip;
        private static AudioClip _reloadClip;
        private static Material _tracerMat;

        public WeaponSlot ActiveSlot => _activeSlot;
        public bool IsAiming => _isAiming;
        public bool IsReloading => _isReloading;
        public event System.Action<WeaponSlot> OnAttack;
        public int CurrentAmmo => _activeSlot == WeaponSlot.Pistol ? _pistolAmmo
                              : _activeSlot == WeaponSlot.Rifle ? _rifleAmmo
                              : 0;
        public int CurrentMagSize => _activeSlot == WeaponSlot.Pistol ? PistolMagSize
                                 : _activeSlot == WeaponSlot.Rifle ? RifleMagSize
                                 : 0;

        public string GetHudWeaponText()
        {
            if (_isReloading) return $"{_activeSlot.ToString().ToUpperInvariant()}  •  RELOADING...";
            if (_activeSlot == WeaponSlot.Fists) return "FISTS (MELEE)";
            string label = _activeSlot == WeaponSlot.Pistol ? "9MM PISTOL" : "CARBINE RIFLE";
            return $"{label}  •  {CurrentAmmo} / {CurrentMagSize}";
        }

        private void Awake()
        {
            if (vehicleInteractor == null) vehicleInteractor = GetComponent<PlayerVehicleInteractor>();
            if (cameraController == null && Camera.main != null)
            {
                cameraController = Camera.main.GetComponent<ThirdPersonCameraController>();
            }

            EnsureWeaponModels();
            EnsureAudioAndFx();
            SelectWeapon(WeaponSlot.Fists);
        }

        private void Update()
        {
            if (Time.timeScale <= 0.0001f) return;

            bool inVehicle = vehicleInteractor != null && vehicleInteractor.CurrentVehicle != null;
            if (inVehicle || transform.position.y < -10f)
            {
                SetAimingState(false);
                if (pistolModel != null && pistolModel.activeSelf) pistolModel.SetActive(false);
                if (rifleModel != null && rifleModel.activeSelf) rifleModel.SetActive(false);
                return;
            }

            // Re-show equipped weapon if exiting vehicle.
            UpdateModelVisibility();

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            HandleWeaponSwitchInput(kb);

            if (kb != null && kb.xKey.wasPressedThisFrame && !_isReloading)
            {
                TryStartReload();
            }

            bool wantAim = mouse != null
                        && Cursor.lockState == CursorLockMode.Locked
                        && _activeSlot != WeaponSlot.Fists
                        && mouse.rightButton.isPressed;
            SetAimingState(wantAim);

            if (_isAiming && Camera.main != null)
            {
                Vector3 camFwd = Camera.main.transform.forward;
                camFwd.y = 0f;
                if (camFwd.sqrMagnitude > 0.001f)
                {
                    Quaternion aimRot = Quaternion.LookRotation(camFwd.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, Time.deltaTime * 18f);
                }
            }

            if (mouse == null || Cursor.lockState != CursorLockMode.Locked || _isReloading) return;

            bool fireInput = _activeSlot == WeaponSlot.Rifle
                ? mouse.leftButton.isPressed
                : mouse.leftButton.wasPressedThisFrame;

            if (fireInput && Time.time >= _nextFireTime)
            {
                FireActiveWeapon();
            }
        }

        private void HandleWeaponSwitchInput(Keyboard kb)
        {
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame) SelectWeapon(WeaponSlot.Fists);
            else if (kb.digit2Key.wasPressedThisFrame) SelectWeapon(WeaponSlot.Pistol);
            else if (kb.digit3Key.wasPressedThisFrame) SelectWeapon(WeaponSlot.Rifle);
            else if (kb.qKey.wasPressedThisFrame)
            {
                int next = ((int)_activeSlot + 1) % 3;
                SelectWeapon((WeaponSlot)next);
            }
        }

        public void SelectWeapon(WeaponSlot slot)
        {
            if (_activeSlot != slot)
            {
                _isReloading = false;
                _activeSlot = slot;
            }
            UpdateModelVisibility();
        }

        private void UpdateModelVisibility()
        {
            if (pistolModel != null) pistolModel.SetActive(_activeSlot == WeaponSlot.Pistol);
            if (rifleModel != null) rifleModel.SetActive(_activeSlot == WeaponSlot.Rifle);
        }

        private void SetAimingState(bool aiming)
        {
            if (_isAiming == aiming) return;
            _isAiming = aiming;
            if (cameraController != null)
            {
                cameraController.SetAiming(aiming);
            }
        }

        private void FireActiveWeapon()
        {
            if (_activeSlot == WeaponSlot.Fists)
            {
                _nextFireTime = Time.time + 0.42f;
                PerformMeleePunch();
                return;
            }

            if (_activeSlot == WeaponSlot.Pistol)
            {
                if (_pistolAmmo <= 0)
                {
                    TryStartReload();
                    return;
                }
                _pistolAmmo--;
                _nextFireTime = Time.time + 0.28f;
                FireBullet(pistolDamage, 75f, _pistolClip, 0.55f);
                if (_pistolAmmo <= 0) TryStartReload();
                return;
            }

            if (_activeSlot == WeaponSlot.Rifle)
            {
                if (_rifleAmmo <= 0)
                {
                    TryStartReload();
                    return;
                }
                _rifleAmmo--;
                _nextFireTime = Time.time + 0.11f;
                FireBullet(rifleDamage, 100f, _rifleClip, 0.45f);
                if (_rifleAmmo <= 0) TryStartReload();
            }
        }

        private void PerformMeleePunch()
        {
            OnAttack?.Invoke(WeaponSlot.Fists);
            if (Camera.main != null)
            {
                Vector3 fwd = Camera.main.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(fwd.normalized);
            }

            if (_audioSource != null && _punchClip != null)
            {
                _audioSource.pitch = Random.Range(0.9f, 1.15f);
                _audioSource.PlayOneShot(_punchClip, 0.55f);
            }

            Vector3 origin = transform.position + Vector3.up * 1.15f + transform.forward * 1.1f;
            Collider[] hits = Physics.OverlapSphere(origin, 1.1f, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider col in hits)
            {
                if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) continue;

                BreakablePartHitbox partHit = col.GetComponent<BreakablePartHitbox>() ?? col.GetComponentInParent<BreakablePartHitbox>();
                if (partHit != null)
                {
                    partHit.ApplyHit(punchDamage, col.ClosestPoint(origin), transform.forward);
                    FindAnyObjectByType<GtaHudManager>()?.FlashCrosshairHit();
                }

                DamageableTarget target = col.GetComponentInParent<DamageableTarget>();
                if (target != null && !target.IsDefeated)
                {
                    target.TakeDamage(punchDamage, col.ClosestPoint(origin), transform.forward, fromPlayer: true);
                    FindAnyObjectByType<GtaHudManager>()?.FlashCrosshairHit();
                    break;
                }
            }
        }

        private void FireBullet(float damage, float maxRange, AudioClip shotClip, float vol)
        {
            if (Camera.main == null) return;
            OnAttack?.Invoke(_activeSlot);

            Vector3 fwd = Camera.main.transform.forward;
            Vector3 flatFwd = fwd;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
            }

            if (_audioSource != null && shotClip != null)
            {
                _audioSource.pitch = Random.Range(0.94f, 1.06f);
                _audioSource.PlayOneShot(shotClip, vol);
            }
            PedestrianNPC.NotifyGunshotOrChaos(transform.position, 36f);

            Ray aimRay = new Ray(Camera.main.transform.position, fwd);
            Vector3 startPos = muzzleAnchor != null ? muzzleAnchor.position : transform.position + Vector3.up * 1.35f + transform.forward * 0.6f;
            Vector3 endPos = aimRay.origin + aimRay.direction * maxRange;

            RaycastHit[] hits = Physics.RaycastAll(aimRay, maxRange, ~0, QueryTriggerInteraction.Ignore);
            float closestDist = maxRange;
            RaycastHit? validHit = null;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (Vector3.Dot(h.point - transform.position, aimRay.direction) < -0.25f) continue; // Only hit targets in front of player.
                if (h.distance < closestDist)
                {
                    closestDist = h.distance;
                    validHit = h;
                }
            }

            if (validHit.HasValue)
            {
                endPos = validHit.Value.point;
                BreakablePartHitbox partHit = validHit.Value.collider.GetComponent<BreakablePartHitbox>()
                                          ?? validHit.Value.collider.GetComponentInParent<BreakablePartHitbox>();
                if (partHit != null)
                {
                    partHit.ApplyHit(damage, validHit.Value.point, aimRay.direction);
                    FindAnyObjectByType<GtaHudManager>()?.FlashCrosshairHit();
                }

                DamageableTarget target = validHit.Value.collider.GetComponentInParent<DamageableTarget>();
                if (target != null && !target.IsDefeated)
                {
                    target.TakeDamage(damage, validHit.Value.point, aimRay.direction, fromPlayer: true);
                    FindAnyObjectByType<GtaHudManager>()?.FlashCrosshairHit();
                }
            }

            if (_tracerRoutine != null) StopCoroutine(_tracerRoutine);
            _tracerRoutine = StartCoroutine(ShowShotFxRoutine(startPos, endPos));
        }

        private void TryStartReload()
        {
            if (_activeSlot == WeaponSlot.Fists) return;
            if (_activeSlot == WeaponSlot.Pistol && _pistolAmmo >= PistolMagSize) return;
            if (_activeSlot == WeaponSlot.Rifle && _rifleAmmo >= RifleMagSize) return;

            StartCoroutine(ReloadRoutine());
        }

        private IEnumerator ReloadRoutine()
        {
            _isReloading = true;
            if (_audioSource != null && _reloadClip != null)
            {
                _audioSource.pitch = 1f;
                _audioSource.PlayOneShot(_reloadClip, 0.5f);
            }

            yield return new WaitForSeconds(0.95f);

            if (_activeSlot == WeaponSlot.Pistol) _pistolAmmo = PistolMagSize;
            else if (_activeSlot == WeaponSlot.Rifle) _rifleAmmo = RifleMagSize;

            _isReloading = false;
        }

        private IEnumerator ShowShotFxRoutine(Vector3 start, Vector3 end)
        {
            if (_muzzleLight != null) _muzzleLight.enabled = true;
            if (_tracerLine != null)
            {
                _tracerLine.enabled = true;
                _tracerLine.SetPosition(0, start);
                _tracerLine.SetPosition(1, end);
            }

            yield return new WaitForSeconds(0.05f);

            if (_muzzleLight != null) _muzzleLight.enabled = false;
            if (_tracerLine != null) _tracerLine.enabled = false;
        }

        public void AttachWeaponHolderTo(Transform rightHandSocket)
        {
            if (rightHandSocket == null) return;
            EnsureWeaponModels();
            Transform holder = transform.Find("WeaponHolder");
            if (holder == null && pistolModel != null)
            {
                holder = pistolModel.transform.parent;
            }
            if (holder != null)
            {
                holder.SetParent(rightHandSocket, false);
                holder.localPosition = Vector3.zero;
                holder.localRotation = Quaternion.identity;
            }
        }

        private void EnsureWeaponModels()
        {
            if (pistolModel != null && rifleModel != null && muzzleAnchor != null) return;

            Transform holder = transform.Find("WeaponHolder");
            if (holder == null)
            {
                GameObject holderGo = new GameObject("WeaponHolder");
                holderGo.transform.SetParent(transform, false);
                holderGo.transform.localPosition = new Vector3(0.26f, 1.24f, 0.34f);
                holder = holderGo.transform;
            }

            Material gunDarkMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            gunDarkMat.SetColor("_BaseColor", new Color(0.14f, 0.15f, 0.17f, 1f));
            gunDarkMat.SetFloat("_Smoothness", 0.55f);

            if (pistolModel == null)
            {
                GameObject p = new GameObject("PistolModel");
                p.transform.SetParent(holder, false);
                CreateGunBox(p.transform, new Vector3(0f, 0.04f, 0.08f), new Vector3(0.05f, 0.07f, 0.24f), gunDarkMat);
                CreateGunBox(p.transform, new Vector3(0f, -0.03f, 0.0f), new Vector3(0.04f, 0.11f, 0.06f), gunDarkMat);
                pistolModel = p;
            }

            if (rifleModel == null)
            {
                GameObject r = new GameObject("RifleModel");
                r.transform.SetParent(holder, false);
                CreateGunBox(r.transform, new Vector3(0f, 0.04f, 0.22f), new Vector3(0.06f, 0.09f, 0.65f), gunDarkMat);
                CreateGunBox(r.transform, new Vector3(0f, -0.05f, 0.18f), new Vector3(0.045f, 0.14f, 0.07f), gunDarkMat);
                CreateGunBox(r.transform, new Vector3(0f, 0.04f, 0.60f), new Vector3(0.025f, 0.025f, 0.26f), gunDarkMat);
                rifleModel = r;
            }

            if (muzzleAnchor == null)
            {
                GameObject muz = new GameObject("MuzzleAnchor");
                muz.transform.SetParent(holder, false);
                muz.transform.localPosition = new Vector3(0f, 0.05f, 0.55f);
                muzzleAnchor = muz.transform;
            }
        }

        private static void CreateGunBox(Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(parent, false);
            box.transform.localPosition = pos;
            box.transform.localScale = scale;
            Collider c = box.GetComponent<Collider>();
            if (c != null) Destroy(c);
            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private void EnsureAudioAndFx()
        {
            EnsureClips();

            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0f;

            if (muzzleAnchor != null)
            {
                _muzzleLight = muzzleAnchor.gameObject.AddComponent<Light>();
                _muzzleLight.type = LightType.Point;
                _muzzleLight.color = new Color(1f, 0.78f, 0.35f);
                _muzzleLight.range = 6f;
                _muzzleLight.intensity = 10f;
                _muzzleLight.shadows = LightShadows.None;
                _muzzleLight.enabled = false;
            }

            if (_tracerMat == null)
            {
                _tracerMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                _tracerMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.45f, 1f));
            }

            GameObject tracerGo = new GameObject("BulletTracer");
            tracerGo.transform.SetParent(transform, false);
            _tracerLine = tracerGo.AddComponent<LineRenderer>();
            _tracerLine.positionCount = 2;
            _tracerLine.startWidth = 0.035f;
            _tracerLine.endWidth = 0.015f;
            _tracerLine.sharedMaterial = _tracerMat;
            _tracerLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _tracerLine.enabled = false;
        }

        private static void EnsureClips()
        {
            const int sr = 22050;
            System.Random rng = new System.Random(2026);

            if (_punchClip == null)
            {
                int len = sr / 8;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 32f);
                    data[i] = Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * 115f * t) * 0.7f + (float)(rng.NextDouble() * 2 - 1) * 0.3f) * env * 0.85f, -0.9f, 0.9f);
                }
                _punchClip = AudioClip.Create("ProceduralPunch", len, 1, sr, false);
                _punchClip.SetData(data, 0);
            }

            if (_pistolClip == null)
            {
                int len = sr / 5;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 26f);
                    float crack = (float)(rng.NextDouble() * 2 - 1) * 0.85f + Mathf.Sin(2f * Mathf.PI * 190f * t) * 0.45f;
                    data[i] = Mathf.Clamp(crack * env * 0.9f, -0.95f, 0.95f);
                }
                _pistolClip = AudioClip.Create("ProceduralPistolShot", len, 1, sr, false);
                _pistolClip.SetData(data, 0);
            }

            if (_rifleClip == null)
            {
                int len = sr / 6;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 34f);
                    float snap = (float)(rng.NextDouble() * 2 - 1) * 0.9f + Mathf.Sin(2f * Mathf.PI * 260f * t) * 0.4f;
                    data[i] = Mathf.Clamp(snap * env * 0.9f, -0.95f, 0.95f);
                }
                _rifleClip = AudioClip.Create("ProceduralRifleShot", len, 1, sr, false);
                _rifleClip.SetData(data, 0);
            }

            if (_reloadClip == null)
            {
                int len = sr / 5;
                float[] data = new float[len];
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float click1 = Mathf.Exp(-Mathf.Abs(t - 0.03f) * 140f);
                    float click2 = Mathf.Exp(-Mathf.Abs(t - 0.14f) * 140f);
                    float tone = Mathf.Sin(2f * Mathf.PI * 950f * t);
                    data[i] = Mathf.Clamp(tone * (click1 + click2) * 0.5f, -0.7f, 0.7f);
                }
                _reloadClip = AudioClip.Create("ProceduralReloadClick", len, 1, sr, false);
                _reloadClip.SetData(data, 0);
            }
        }
    }
}
