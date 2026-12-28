using KozhikodeOpenWorld.Vehicles;
using UnityEngine;

namespace KozhikodeOpenWorld.Player
{
    /// <summary>
    /// Procedural GTA-style character animation driver for an articulated Unity character rig.
    /// Animates walking, sprinting, jumping, boxer fist guard/punches, one-handed pistol aim/recoil,
    /// two-handed rifle hold/aim/recoil, and reload motions without requiring external animation clips.
    /// </summary>
    public class PlayerProceduralAnimator : MonoBehaviour
    {
        [Header("Articulated Pivots")]
        [SerializeField] private Transform hipsPivot;
        [SerializeField] private Transform torsoPivot;
        [SerializeField] private Transform headPivot;
        [SerializeField] private Transform leftShoulderPivot;
        [SerializeField] private Transform leftElbowPivot;
        [SerializeField] private Transform rightShoulderPivot;
        [SerializeField] private Transform rightElbowPivot;
        [SerializeField] private Transform rightHandWeaponAnchor;
        [SerializeField] private Transform leftHipPivot;
        [SerializeField] private Transform leftKneePivot;
        [SerializeField] private Transform rightHipPivot;
        [SerializeField] private Transform rightKneePivot;

        private ThirdPersonPlayerController _player;
        private PlayerCombatController _combat;
        private PlayerVehicleInteractor _vehicleInteractor;

        private float _walkPhase;
        private float _idleBreathPhase;
        private float _punchTimer;
        private bool _punchLeft;
        private float _recoilAmount;
        private float _recentFireTimer;
        private float _hipsBaseY = 0.88f;

        private void Awake()
        {
            _player = GetComponent<ThirdPersonPlayerController>();
            _combat = GetComponent<PlayerCombatController>();
            _vehicleInteractor = GetComponent<PlayerVehicleInteractor>();

            if (hipsPivot != null)
            {
                _hipsBaseY = hipsPivot.localPosition.y;
            }
        }

        private void OnEnable()
        {
            if (_combat != null)
            {
                _combat.OnAttack += HandleAttack;
            }
        }

        private void OnDisable()
        {
            if (_combat != null)
            {
                _combat.OnAttack -= HandleAttack;
            }
        }

        private void Start()
        {
            if (_combat != null && rightHandWeaponAnchor != null)
            {
                _combat.AttachWeaponHolderTo(rightHandWeaponAnchor);
            }
            if (_vehicleInteractor != null)
            {
                _vehicleInteractor.RefreshRenderers();
            }
        }

        private void HandleAttack(WeaponSlot slot)
        {
            if (slot == WeaponSlot.Fists)
            {
                _punchTimer = 0.30f;
                _punchLeft = !_punchLeft;
            }
            else
            {
                _recoilAmount = slot == WeaponSlot.Rifle ? 0.75f : 1.0f;
                _recentFireTimer = 0.45f;
            }
        }

        private void LateUpdate()
        {
            if (hipsPivot == null || torsoPivot == null) return;
            if (Time.timeScale <= 0.0001f) return;
            float dt = Time.deltaTime;
            if (_vehicleInteractor != null && _vehicleInteractor.CurrentVehicle != null)
            {
                if (_vehicleInteractor.CurrentVehicle.IsMotorcycle)
                {
                    ApplyMotorcycleRiderPose(dt, _vehicleInteractor.CurrentVehicle);
                }
                return;
            }
            if (_punchTimer > 0f) _punchTimer = Mathf.Max(0f, _punchTimer - dt);
            if (_recentFireTimer > 0f) _recentFireTimer = Mathf.Max(0f, _recentFireTimer - dt);
            _recoilAmount = Mathf.MoveTowards(_recoilAmount, 0f, dt * 6.5f);

            float speed = _player != null ? _player.CurrentSpeed : 0f;
            bool grounded = _player == null || _player.IsGrounded;
            float speedNorm = Mathf.Clamp01(speed / 8.5f);
            bool isMoving = speed > 0.25f;

            _idleBreathPhase += dt * 2.1f;
            if (isMoving && grounded)
            {
                _walkPhase += dt * Mathf.Lerp(5.5f, 12.8f, speedNorm);
            }
            else
            {
                _walkPhase = Mathf.Lerp(_walkPhase, Mathf.Round(_walkPhase / Mathf.PI) * Mathf.PI, dt * 8f);
            }

            // 1. Lower Body (Hips & Legs)
            float strideAngle = Mathf.Lerp(0f, 44f, speedNorm);
            float swing = isMoving ? Mathf.Sin(_walkPhase) : 0f;
            float oppSwing = isMoving ? Mathf.Sin(_walkPhase + Mathf.PI) : 0f;

            float lHipX = grounded ? -swing * strideAngle : -22f;
            float rHipX = grounded ? -oppSwing * strideAngle : 14f;
            float lKneeX = grounded ? (isMoving ? Mathf.Clamp01(-Mathf.Cos(_walkPhase) * 0.5f + 0.5f) * speedNorm * 58f : 2f) : 48f;
            float rKneeX = grounded ? (isMoving ? Mathf.Clamp01(-Mathf.Cos(_walkPhase + Mathf.PI) * 0.5f + 0.5f) * speedNorm * 58f : 2f) : 28f;

            float bob = grounded
                ? (isMoving ? Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.045f * speedNorm : Mathf.Sin(_idleBreathPhase) * 0.008f)
                : 0.04f;

            Vector3 hipsPos = hipsPivot.localPosition;
            hipsPos.y = Mathf.Lerp(hipsPos.y, _hipsBaseY + bob, dt * 16f);
            hipsPivot.localPosition = hipsPos;

            LerpRot(leftHipPivot, new Vector3(lHipX, 0f, -1.5f), dt * 16f);
            LerpRot(rightHipPivot, new Vector3(rHipX, 0f, 1.5f), dt * 16f);
            LerpRot(leftKneePivot, new Vector3(lKneeX, 0f, 0f), dt * 16f);
            LerpRot(rightKneePivot, new Vector3(rKneeX, 0f, 0f), dt * 16f);

            // 2. Upper Body & Combat Stances
            WeaponSlot slot = _combat != null ? _combat.ActiveSlot : WeaponSlot.Fists;
            bool isAiming = _combat != null && _combat.IsAiming;
            bool isReloading = _combat != null && _combat.IsReloading;
            bool combatRaised = isAiming || _recentFireTimer > 0f;

            float camPitch = 0f;
            if (Camera.main != null && combatRaised)
            {
                camPitch = Vector3.SignedAngle(
                    Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized,
                    Camera.main.transform.forward,
                    Camera.main.transform.right);
                camPitch = Mathf.Clamp(camPitch, -38f, 38f);
            }

            float torsoX = isMoving ? Mathf.Lerp(0f, 10f, speedNorm) : Mathf.Sin(_idleBreathPhase) * 1.2f;
            float torsoY = isMoving ? swing * 6f * speedNorm : 0f;

            float lShX = oppSwing * strideAngle * 0.72f;
            float lShY = 0f;
            float lShZ = 5f;
            float lElbX = isMoving ? -Mathf.Lerp(12f, 52f, speedNorm) : -10f;

            float rShX = swing * strideAngle * 0.72f;
            float rShY = 0f;
            float rShZ = -5f;
            float rElbX = isMoving ? -Mathf.Lerp(12f, 52f, speedNorm) : -10f;

            if (!grounded)
            {
                lShX = -35f; lShZ = 24f; lElbX = -45f;
                rShX = -35f; rShZ = -24f; rElbX = -45f;
            }
            else if (isReloading)
            {
                float reloadPulse = Mathf.Sin(Time.time * 10f) * 12f;
                rShX = -48f; rShY = -12f; rElbX = -62f + reloadPulse * 0.4f;
                lShX = -54f; lShY = 28f; lElbX = -68f - reloadPulse * 0.6f;
                torsoX += 5f;
            }
            else if (slot == WeaponSlot.Fists)
            {
                if (_punchTimer > 0f)
                {
                    float t = Mathf.Sin((_punchTimer / 0.30f) * Mathf.PI);
                    if (_punchLeft)
                    {
                        lShX = Mathf.Lerp(-38f, -96f, t);
                        lElbX = Mathf.Lerp(-86f, -6f, t);
                        rShX = -36f; rElbX = -86f;
                        torsoY = Mathf.Lerp(0f, 26f, t);
                    }
                    else
                    {
                        rShX = Mathf.Lerp(-38f, -96f, t);
                        rElbX = Mathf.Lerp(-86f, -6f, t);
                        lShX = -36f; lElbX = -86f;
                        torsoY = Mathf.Lerp(0f, -26f, t);
                    }
                }
                else if (isAiming || _recentFireTimer > 0f || !isMoving)
                {
                    // Subtle relaxed ready arms when idle; boxer guard only right after melee.
                    if (_recentFireTimer > 0f)
                    {
                        lShX = -38f; lElbX = -86f;
                        rShX = -38f; rElbX = -86f;
                    }
                }
            }
            else if (slot == WeaponSlot.Pistol)
            {
                if (combatRaised)
                {
                    rShX = -88f + camPitch * 0.85f - _recoilAmount * 18f;
                    rShY = -4f;
                    rShZ = -2f;
                    rElbX = -8f - _recoilAmount * 10f;
                    torsoX += -_recoilAmount * 5f;
                    torsoY = 12f;
                }
                else
                {
                    // Casual GTA pistol carry at hip.
                    rShX = -26f + swing * 16f * speedNorm;
                    rElbX = -46f;
                }
            }
            else if (slot == WeaponSlot.Rifle)
            {
                if (combatRaised)
                {
                    rShX = -84f + camPitch * 0.85f - _recoilAmount * 13f;
                    rShY = 6f;
                    rShZ = -4f;
                    rElbX = -26f - _recoilAmount * 6f;

                    lShX = -68f + camPitch * 0.7f - _recoilAmount * 9f;
                    lShY = 34f;
                    lShZ = 8f;
                    lElbX = -58f;

                    torsoX += 4f - _recoilAmount * 4f;
                    torsoY = 16f;
                }
                else
                {
                    // Low-ready tactical rifle carry.
                    rShX = -34f; rShY = 10f; rElbX = -52f;
                    lShX = -42f; lShY = 32f; lElbX = -64f;
                }
            }

            LerpRot(torsoPivot, new Vector3(torsoX, torsoY, 0f), dt * 18f);
            LerpRot(leftShoulderPivot, new Vector3(lShX, lShY, lShZ), dt * 20f);
            LerpRot(leftElbowPivot, new Vector3(lElbX, 0f, 0f), dt * 20f);
            LerpRot(rightShoulderPivot, new Vector3(rShX, rShY, rShZ), dt * 20f);
            LerpRot(rightElbowPivot, new Vector3(rElbX, 0f, 0f), dt * 20f);

            float headX = combatRaised ? camPitch * 0.35f : Mathf.Sin(_idleBreathPhase * 0.7f) * 1.5f;
            float headY = -torsoY * 0.65f;
            LerpRot(headPivot, new Vector3(headX, headY, 0f), dt * 14f);
        }

        private void ApplyMotorcycleRiderPose(float dt, KeralaVehicleController bike)
        {
            float speedKmh = bike.SpeedKmh;
            float steer = bike.SteerNormalized;
            bool stopped = speedKmh < 4.5f;
            bool tucking = bike.IsTucking || speedKmh > 78f;

            // Lower hips onto the motorcycle saddle.
            Vector3 hp = hipsPivot.localPosition;
            hp.y = Mathf.Lerp(hp.y, _hipsBaseY - 0.36f, dt * 14f);
            hipsPivot.localPosition = hp;
            LerpRot(hipsPivot, new Vector3(0f, 0f, -steer * 4f), dt * 12f);

            // Lean forward over the tank (tuck deeper at high speed / Shift).
            float torsoForward = tucking ? 42f : 24f;
            LerpRot(torsoPivot, new Vector3(torsoForward, steer * 8f, -steer * 6f), dt * 12f);

            // Head stays level and looks into the turn.
            LerpRot(headPivot, new Vector3(tucking ? -28f : -16f, steer * 16f, 0f), dt * 12f);

            // Arms reach forward to the handlebars with subtle steer turn.
            float lArmReach = -58f - steer * 8f;
            float rArmReach = -58f + steer * 8f;
            LerpRot(leftShoulderPivot, new Vector3(lArmReach, -10f, 12f), dt * 14f);
            LerpRot(leftElbowPivot, new Vector3(-28f, 0f, 0f), dt * 14f);
            LerpRot(rightShoulderPivot, new Vector3(rArmReach, 10f, -12f), dt * 14f);
            LerpRot(rightElbowPivot, new Vector3(-28f, 0f, 0f), dt * 14f);

            // Legs straddle the tank onto footpegs; drop left foot down when stopped/slow like GTA IV.
            float leftHipX = stopped ? -38f : -66f;
            float leftHipZ = stopped ? 22f : 18f;
            float leftKneeX = stopped ? 36f : 74f;
            LerpRot(leftHipPivot, new Vector3(leftHipX, 0f, leftHipZ), dt * 10f);
            LerpRot(leftKneePivot, new Vector3(leftKneeX, 0f, 0f), dt * 10f);

            LerpRot(rightHipPivot, new Vector3(-66f, 0f, -18f), dt * 10f);
            LerpRot(rightKneePivot, new Vector3(74f, 0f, 0f), dt * 10f);
        }

        private static void LerpRot(Transform target, Vector3 localEuler, float t)
        {
            if (target == null) return;
            target.localRotation = Quaternion.Slerp(target.localRotation, Quaternion.Euler(localEuler), t);
        }
    }
}
