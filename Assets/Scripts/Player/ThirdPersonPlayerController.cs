using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Player
{
    /// <summary>
    /// GTA-style third-person character controller using Unity's CharacterController
    /// and the New Input System (Keyboard.current).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class ThirdPersonPlayerController : MonoBehaviour
    {
        [Header("Movement Speeds (m/s)")]
        [SerializeField] private float walkSpeed = 2f;
        [SerializeField] private float jogSpeed = 4.2f;
        [SerializeField] private float sprintSpeed = 7.5f;
        [SerializeField] private float rotationSpeed = 12f;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.35f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float safeFallHeight = 4.2f;
        [SerializeField] private float fallDamagePerMeter = 8.5f;

        [Header("Bike Crash Ejection")]
        [SerializeField, Min(0f)] private float ejectAirDrag = 0.85f;
        [SerializeField, Min(0f)] private float ejectGroundDrag = 9.5f;
        [SerializeField, Min(0.1f)] private float ejectControlLockSeconds = 0.4f;
        [SerializeField, Min(0.2f)] private float maxEjectDuration = 2.2f;

        [Header("References")]
        [SerializeField] private Transform cameraTransform;

        private CharacterController _controller;
        private PlayerCombatController _combat;
        private PlayerParkourController _parkour;
        private Vector3 _verticalVelocity;
        private Vector3 _ejectHorizVelocity;
        private bool _isCrashEjected;
        private float _ejectTimer;
        private float _currentHorizontalSpeed;
        private Vector3 _planarVelocity;
        public Vector3 MeasuredVelocity { get; private set; }
        public float LandingImpact { get; private set; }
        private AudioSource _footstepSource;
        private float _stepAccumulator;
        private Animator _stepAnimator;
        private int _stepIndex = int.MinValue;
        private bool _wasGrounded = true;
        private bool _airborne;
        private float _peakAirY;
        private float _coyoteTimer;
        private float _jumpBufferTimer;

        private static AudioClip _sharedStepClip;

        public bool IsGrounded => _controller != null && _controller.isGrounded;
        internal float VerticalSpeed => _verticalVelocity.y;
        internal float LaunchSpeed => Mathf.Sqrt(jumpHeight * -2f * gravity);
        public float CurrentSpeed => _currentHorizontalSpeed;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _combat = GetComponent<PlayerCombatController>();
            _parkour = GetComponent<PlayerParkourController>();
            if (_parkour == null) _parkour = gameObject.AddComponent<PlayerParkourController>();
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            _stepAnimator = GetComponentInChildren<Animator>();
            EnsureFootstepAudio();
        }

        private void Update()
        {
            MeasuredVelocity = Vector3.zero;
            LandingImpact = 0;
            if (!WorldChunkStreamer.IsInitialLoadDone || Time.timeScale <= 0.0001f)
            {
                return;
            }

            if (PlayerStatsAndWanted.Instance != null && PlayerStatsAndWanted.Instance.IsIncapacitated)
            {
                return;
            }

            if (_isCrashEjected)
            {
                UpdateCrashEjection();
                return;
            }

            if (_parkour != null && _parkour.IsPerformingParkour)
            {
                _parkour.TickParkour(Time.deltaTime);
                return;
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            Keyboard kb = Keyboard.current;
            Vector2 moveInput = ReadMoveInput(kb);
            bool aiming = _combat != null && _combat.IsAiming;
            bool sprint = !aiming && kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            bool jumpPressed = kb != null && kb.spaceKey.wasPressedThisFrame;

            if (_controller.isGrounded)
            {
                _coyoteTimer = 0.12f;
                if (_verticalVelocity.y < 0f) _verticalVelocity.y = -2.5f;
            }
            else
            {
                _coyoteTimer = Mathf.Max(0f, _coyoteTimer - Time.deltaTime);
            }

            if (jumpPressed)
            {
                _jumpBufferTimer = 0.12f;
            }
            else
            {
                _jumpBufferTimer = Mathf.Max(0f, _jumpBufferTimer - Time.deltaTime);
            }

            Vector3 moveDir = ComputeCameraRelativeDirection(moveInput);
            bool jog = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
            float moveCap = aiming ? 3.6f : sprint ? sprintSpeed : jog ? jogSpeed : walkSpeed;
            Steer(moveDir, moveCap, aiming, _controller.isGrounded, Time.deltaTime);

            // GTA V parkour: pressing Space near a wall/ledge/barrier/ridge vaults or climbs it automatically.
            if (!aiming && _parkour != null && jumpPressed)
            {
                if (_parkour.TryStartParkour(moveDir, forceDirectClimb: true, isAirborne: !_controller.isGrounded))
                {
                    _jumpBufferTimer = 0f;
                    _coyoteTimer = 0f;
                    return;
                }
            }

            // Airborne auto-catch: pushing toward or falling near a ledge catches and climbs/hangs automatically.
            if (!aiming && _parkour != null && !_controller.isGrounded && _verticalVelocity.y > -11.5f)
            {
                if (_parkour.TryStartParkour(moveDir, forceDirectClimb: moveDir.sqrMagnitude > 0.2f, isAirborne: true))
                {
                    _jumpBufferTimer = 0f;
                    _coyoteTimer = 0f;
                    return;
                }
            }

            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _verticalVelocity.y = LaunchSpeed;
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
            }

            // Integrate displacement at the midpoint so jump height is consistent across frame rates.
            float gravityStep = gravity * Time.deltaTime;
            Vector3 verticalMotion = _verticalVelocity + Vector3.up * (.5f * gravityStep);
            _verticalVelocity.y += gravityStep;

            bool wasAirborne = !_controller.isGrounded;
            Vector3 before = transform.position;
            _controller.Move((_planarVelocity + verticalMotion) * Time.deltaTime);
            MeasuredVelocity = (transform.position - before) / Mathf.Max(Time.deltaTime, .0001f);
            _currentHorizontalSpeed = Vector3.ProjectOnPlane(MeasuredVelocity, Vector3.up).magnitude;
            if (wasAirborne && _controller.isGrounded)
                LandingImpact = Mathf.InverseLerp(3f, 10f, -_verticalVelocity.y);

            UpdateFallDamage();
            UpdateFootstepAudio();
        }

        private float _turnRate;

        private void Steer(Vector3 direction, float speed, bool aiming, bool grounded, float dt)
        {
            bool moving = direction.sqrMagnitude > .01f;
            float angle = 0f;
            if (moving && !aiming)
            {
                angle = Vector3.SignedAngle(transform.forward, direction, Vector3.up);
                // Keep the chosen pivot side when input passes directly behind the player.
                if (Mathf.Abs(angle) > 172f && Mathf.Abs(_turnRate) > 45f)
                    angle = Mathf.Sign(_turnRate) * Mathf.Abs(angle);
                float run = Mathf.InverseLerp(2f, 7.5f, _planarVelocity.magnitude);
                float limit = grounded ? Mathf.Lerp(585f, 335f, run) : 250f;
                float desired = Mathf.Clamp(angle * rotationSpeed, -limit, limit);
                _turnRate = Mathf.MoveTowards(_turnRate, desired, dt * (grounded ? 4250f : 1800f));
                float step = Mathf.Sign(_turnRate) == Mathf.Sign(angle)
                    ? Mathf.Clamp(_turnRate * dt, -Mathf.Abs(angle), Mathf.Abs(angle)) : 0f;
                transform.Rotate(Vector3.up, step, Space.World);
                angle -= step;
                if (Mathf.Abs(angle) < .1f) _turnRate = 0;
            }
            else _turnRate = 0;

            if (!grounded || aiming)
            {
                float response = grounded ? 16f : 6f;
                _planarVelocity = Vector3.Lerp(_planarVelocity, direction * speed, 1f - Mathf.Exp(-response * dt));
            }
            else
            {
                // Brake into a reversal, then push off in the new direction.
                float corner = Mathf.InverseLerp(12f, 112f, Mathf.Abs(angle));
                bool reversing = Vector3.Dot(_planarVelocity, direction) < -.35f * _planarVelocity.magnitude;
                float cap = reversing ? 0f : speed * (1f - Mathf.SmoothStep(0, 1, corner));
                Vector3 heading = moving ? Vector3.Slerp(transform.forward, direction, .32f) : Vector3.zero;
                float rate = !moving ? 24f : reversing ? 32f : corner > .4f ? 28f :
                    cap < _planarVelocity.magnitude ? 17f : _planarVelocity.magnitude < 2f ? 14f : 10.5f;
                _planarVelocity = Vector3.MoveTowards(_planarVelocity, heading * cap, rate * dt);
            }
            if (_planarVelocity.sqrMagnitude < .0025f) _planarVelocity = Vector3.zero;
        }



        public void ResetFallTracking()
        {
            _airborne = false;
            _peakAirY = transform.position.y;
            _verticalVelocity = Vector3.zero;
        }

        public void OnParkourFinished(float forwardSpeed)
        {
            _airborne = false;
            _peakAirY = transform.position.y;
            _verticalVelocity = new Vector3(0f, -2.5f, 0f);
            _planarVelocity = transform.forward * forwardSpeed;
            _currentHorizontalSpeed = forwardSpeed;
            _coyoteTimer = 0.08f;
            _jumpBufferTimer = 0f;
        }

        private void OnDisable()
        {
            _turnRate = _stepAccumulator = 0;
            _stepIndex = int.MinValue;
            _planarVelocity = MeasuredVelocity = Vector3.zero;
            _currentHorizontalSpeed = LandingImpact = 0;
            _airborne = false;
            _isCrashEjected = false;
        }

        public void LaunchFromBikeCrash(Vector3 launchVelocity, float crashDamage)
        {
            _isCrashEjected = true;
            _planarVelocity = Vector3.zero;
            _ejectTimer = 0f;
            _ejectHorizVelocity = new Vector3(launchVelocity.x, 0f, launchVelocity.z);
            _verticalVelocity = new Vector3(0f, Mathf.Max(launchVelocity.y, 1.5f), 0f);
            _currentHorizontalSpeed = _ejectHorizVelocity.magnitude;
            _airborne = true;
            _peakAirY = transform.position.y;
            _coyoteTimer = 0f;
            _jumpBufferTimer = 0f;

            if (crashDamage > 0f && PlayerStatsAndWanted.Instance != null && !PlayerStatsAndWanted.Instance.IsIncapacitated)
            {
                PlayerStatsAndWanted.Instance.ApplyDamage(crashDamage);
            }
        }

        private void UpdateCrashEjection()
        {
            _ejectTimer += Time.deltaTime;
            _verticalVelocity.y += gravity * Time.deltaTime;

            float drag = _controller.isGrounded ? ejectGroundDrag : ejectAirDrag;
            _ejectHorizVelocity = Vector3.Lerp(_ejectHorizVelocity, Vector3.zero, Time.deltaTime * drag);
            _currentHorizontalSpeed = _ejectHorizVelocity.magnitude;

            Vector3 motion = (_ejectHorizVelocity + _verticalVelocity) * Time.deltaTime;
            _controller.Move(motion);

            if (_controller.isGrounded && _verticalVelocity.y < 0f)
            {
                _verticalVelocity.y = -2.5f;
            }

            UpdateFallDamage();

            if ((_controller.isGrounded && _ejectTimer >= ejectControlLockSeconds && _ejectHorizVelocity.sqrMagnitude < 1.2f)
                || _ejectTimer >= maxEjectDuration)
            {
                _isCrashEjected = false;
            }
        }

        private void UpdateFallDamage()
        {
            if (!_controller.isGrounded)
            {
                if (!_airborne)
                {
                    _airborne = true;
                    _peakAirY = transform.position.y;
                }
                else if (transform.position.y > _peakAirY)
                {
                    _peakAirY = transform.position.y;
                }
                return;
            }

            if (_airborne)
            {
                _airborne = false;
                float fallHeight = _peakAirY - transform.position.y;
                if (fallHeight > safeFallHeight && PlayerStatsAndWanted.Instance != null)
                {
                    float damage = Mathf.Clamp((fallHeight - safeFallHeight) * fallDamagePerMeter, 4f, 120f);
                    PlayerStatsAndWanted.Instance.ApplyDamage(damage);
                }
            }
        }

        private void UpdateFootstepAudio()
        {
            if (_footstepSource == null || _sharedStepClip == null) return;

            bool grounded = _controller.isGrounded;
            if (grounded && !_wasGrounded && _verticalVelocity.y < -4f)
            {
                _footstepSource.pitch = 0.85f;
                _footstepSource.PlayOneShot(_sharedStepClip, 0.45f);
            }
            _wasGrounded = grounded;

            if (grounded && _currentHorizontalSpeed > 1.2f)
            {
                bool contact;
                if (_stepAnimator && _stepAnimator.isActiveAndEnabled && _stepAnimator.isInitialized &&
                    _stepAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"))
                {
                    var state = _stepAnimator.GetCurrentAnimatorStateInfo(0);
                    float run = Mathf.Clamp01(_stepAnimator.GetFloat("Speed") - 1f);
                    float strike = Mathf.Lerp(.31f, .2f, run);
                    int index = Mathf.FloorToInt((state.normalizedTime - strike) * 2f);
                    contact = _stepIndex != int.MinValue && index != _stepIndex;
                    _stepIndex = index;
                }
                else
                {
                    _stepIndex = int.MinValue;
                    float stride = Mathf.Lerp(.81f, 1.63f, Mathf.InverseLerp(2f, 5.4f, _currentHorizontalSpeed));
                    _stepAccumulator += _currentHorizontalSpeed * Time.deltaTime / stride;
                    contact = _stepAccumulator >= 1f;
                    _stepAccumulator %= 1f;
                }
                if (contact)
                {
                    _footstepSource.pitch = Random.Range(0.92f, 1.12f);
                    _footstepSource.PlayOneShot(_sharedStepClip, 0.25f);
                }
            }
            else
            {
                _stepAccumulator = .42f;
                _stepIndex = int.MinValue;
            }
        }

        private void EnsureFootstepAudio()
        {
            if (_sharedStepClip == null)
            {
                const int sampleRate = 22050;
                int samples = sampleRate / 12; // ~83ms crisp soft sole tap.
                float[] data = new float[samples];
                System.Random rng = new System.Random(33);
                for (int i = 0; i < samples; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = Mathf.Exp(-t * 55f);
                    float thump = Mathf.Sin(2f * Mathf.PI * 130f * t) * 0.65f;
                    float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                    data[i] = Mathf.Clamp((thump + grit) * env * 0.65f, -0.8f, 0.8f);
                }
                _sharedStepClip = AudioClip.Create("ProceduralFootstep", samples, 1, sampleRate, false);
                _sharedStepClip.SetData(data, 0);
            }

            _footstepSource = gameObject.AddComponent<AudioSource>();
            _footstepSource.playOnAwake = false;
            _footstepSource.spatialBlend = 0f;
        }

        private Vector3 ComputeCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.001f)
            {
                return Vector3.zero;
            }

            if (cameraTransform == null)
            {
                return new Vector3(input.x, 0f, input.y).normalized;
            }

            Vector3 camForward = cameraTransform.forward;
            Vector3 camRight = cameraTransform.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            return (camForward * input.y + camRight * input.x).normalized;
        }

        private static Vector2 ReadMoveInput(Keyboard kb)
        {
            if (kb == null)
            {
                return Vector2.zero;
            }

            float x = 0f;
            float y = 0f;

            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;

            Vector2 v = new Vector2(x, y);
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }
    }
}
