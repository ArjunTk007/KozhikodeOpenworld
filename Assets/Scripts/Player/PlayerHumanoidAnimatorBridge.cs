using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;


namespace KozhikodeOpenWorld.Player
{
    /// <summary>
    /// Bridges ThirdPersonPlayerController, PlayerCombatController, and PlayerVehicleInteractor
    /// to a Mixamo Humanoid Animator on Player_Kozhikode.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class PlayerHumanoidAnimatorBridge : MonoBehaviour
    {
        [SerializeField] private Animator animator;

        [Header("Procedural Motorcycle Riding Pose (No External Clip Needed)")]
        [Tooltip("Automatically poses the Humanoid rig on motorcycles (saddle sit, handlebar grip, steer, tuck crouch, and stop foot).")]
        [SerializeField] private bool enableProceduralBikePose = true;
        [Tooltip("Meters to lower hips from standing Idle height onto the bike saddle.")]
        [SerializeField, Range(0f, 0.7f)] private float saddleSeatDropMeters = 0.28f;
        [Tooltip("Handlebar grip offset relative to bike seat anchor (X = half-width, Y = height above seat anchor, Z = forward reach).")]
        [SerializeField] private Vector3 handlebarLocalOffset = new Vector3(0.30f, 0.70f, 0.50f);
        [Tooltip("Footpeg offset relative to bike seat anchor (X = half-width, Y = height above seat anchor, Z = forward/back).")]
        [SerializeField] private Vector3 footpegLocalOffset = new Vector3(0.24f, 0.08f, 0.16f);
        [Tooltip("Left foot resting offset on ground when motorcycle is stopped (< 4.5 km/h).")]
        [SerializeField] private Vector3 stopFootLocalOffset = new Vector3(-0.38f, -0.17f, 0.10f);
        [SerializeField, Range(5f, 55f)] private float normalTorsoLeanDeg = 22f;
        [SerializeField, Range(10f, 65f)] private float tuckTorsoLeanDeg = 40f;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int IsAimingHash = Animator.StringToHash("IsAiming");
        private static readonly int WeaponSlotHash = Animator.StringToHash("WeaponSlot");
        private static readonly int IsOnBikeHash = Animator.StringToHash("IsOnBike");
        private static readonly int AttackHash = Animator.StringToHash("Attack");

        private ThirdPersonPlayerController _player;
        private PlayerCombatController _combat;
        private PlayerVehicleInteractor _vehicleInteractor;
        private PlayerParkourController _parkour;
        private float _smoothedSpeed, _bank, _impact, _aimWeight, _legHeading;
        private Vector3 _previousForward;
        private bool _backpedal;
        private static readonly int GaitRateHash = Animator.StringToHash("GaitRate");
        private int _aimLayer = -1;
        private float _bikePoseWeight;
        private float _parkourPoseWeight;
        private float _stopFootBlend;
        private float _tuckBlend;

        private Transform _hips;
        private Transform _spine;
        private Transform _chest;
        private Transform _head;
        private Transform _leftUpperArm;
        private Transform _leftLowerArm;
        private Transform _leftHand;
        private Transform _rightUpperArm;
        private Transform _rightLowerArm;
        private Transform _rightHand;
        private Transform _leftUpperLeg;
        private Transform _leftLowerLeg;
        private Transform _leftFoot;
        private Transform _leftToes;
        private Transform _rightUpperLeg;
        private Transform _rightLowerLeg;
        private Transform _rightFoot;
        private Transform _rightToes;
        private bool _bonesCached;

        private void Awake()
        {
            _player = GetComponent<ThirdPersonPlayerController>();
            _combat = GetComponent<PlayerCombatController>();
            _vehicleInteractor = GetComponent<PlayerVehicleInteractor>();
            _parkour = GetComponent<PlayerParkourController>();

            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }
            ApplyPlayerModel();
        }

        private void ApplyPlayerModel()
        {
            if (!animator || !animator.isHuman) return;
            foreach (var body in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (body.name != "Ch06" || !body.sharedMesh) continue;
                var mesh = Resources.Load<Mesh>("KovoorHero");
                var kit = Resources.Load<Material>("KovoorKit");
                if (!mesh || !kit || !kit.GetTexture("_BaseMap")) return;

                // The custom skin shares the imported player's exact bone order.
                var original = body.sharedMesh.bindposes;
                var poses = mesh.bindposes;
                if (poses.Length != original.Length || poses.Length != body.bones.Length) return;
                for (int i = 0; i < poses.Length; ++i)
                    if (original[i] != poses[i]) return;

                body.sharedMesh = mesh;
                body.sharedMaterials = new[] { kit };
                BindEyes(body);
                return;
            }
        }

        private void OnEnable()
        {
            ResetIdle();
            _focus = _previousFocus = null;
            _attention = _streetBlend = _scanAt = _landingStrength = 0;
            _previousForward = transform.forward;
            _lastSpeed = _pitch = _lead = _pivot = _pivotPhase = 0;
            _bank = _impact = _aimWeight = _legHeading = _smoothedSpeed = 0;
            if (animator != null && animator.runtimeAnimatorController != null)
                _aimLayer = animator.GetLayerIndex("Aim");
            if (_combat != null) _combat.OnAttack += HandleAttack;
        }

        private void OnDisable()
        {
            if (_combat != null) _combat.OnAttack -= HandleAttack;
        }

        private void Start()
        {
            if (_combat != null && animator != null && animator.isHuman)
            {
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (rightHand != null)
                {
                    _combat.AttachWeaponHolderTo(rightHand);
                }
            }

            if (animator != null)
            {
                // The character uses separate UV tiles for the skin and outfit.
                foreach (var renderer in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (renderer.name != "Ch06") continue;
                    var materials = renderer.sharedMaterials;
                    var block = new MaterialPropertyBlock();
                    for (int i = 0; i < materials.Length; i++)
                    {
                        var mat = materials[i];
                        if (!mat || !mat.HasProperty("_BaseMap")) continue;
                        renderer.GetPropertyBlock(block, i);
                        if (mat.GetTexture("_BaseMap") is Texture color) block.SetTexture("_BaseMap", color);
                        if (mat.HasProperty("_BumpMap") && mat.GetTexture("_BumpMap") is Texture normal)
                            block.SetTexture("_BumpMap", normal);
                        renderer.SetPropertyBlock(block, i);
                    }
                }
            }
            if (_vehicleInteractor != null)
            {
                _vehicleInteractor.RefreshRenderers();
            }
        }

        private void HandleAttack(WeaponSlot slot)
        {
            _restUntil = Time.time + 1.6f;
            if (animator != null && slot == WeaponSlot.Fists)
            {
                animator.SetTrigger(AttackHash);
            }
        }

        private float _lastSpeed, _pitch, _lead, _pivot, _pivotPhase;

        private void UpdateStride(float speed, float yaw, float dt, bool free)
        {
            // The imported walk and run cover 1.62 and 3.26 metres per cycle.
            // Favour the running pose at a jog, but give it a slower cadence.
            const float jog = 4.2f;
            float blend = speed <= 2f ? speed * .5f :
                speed < jog ? 1f + .74f * Mathf.InverseLerp(2f, jog, speed) :
                1.74f + .26f * Mathf.InverseLerp(jog, 7.5f, speed);
            float response = speed < .15f ? 22f : 16f;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, blend, 1 - Mathf.Exp(-response * dt));
            if (_smoothedSpeed < .005f) _smoothedSpeed = 0;
            float run = Mathf.Clamp01(_smoothedSpeed - 1f);
            float period = Mathf.Lerp(.775f, .41333f, run);
            float distance = Mathf.Lerp(1.62f, 3.26f, run);
            float cadence = Mathf.Clamp(speed * period / distance, .67f, 1.12f);
            cadence = Mathf.Lerp(1f, cadence, Mathf.InverseLerp(.75f, 1f, _smoothedSpeed));
            if (_aimLayer >= 0)
                animator.SetFloat(GaitRateHash, _backpedal ? -cadence : cadence);

            float acceleration = Mathf.Clamp((speed - _lastSpeed) / dt, -18f, 14f);
            _lastSpeed = speed;
            float turn = free ? Mathf.Clamp(yaw / dt, -550f, 550f) : 0;
            float ease = 1 - Mathf.Exp(-11f * dt);
            _lead = Mathf.Lerp(_lead, turn * .039f, ease);
            _bank = Mathf.Lerp(_bank, Mathf.Clamp(turn * .027f, -9f, 9f) * Mathf.Clamp01(speed / 5f), ease);
            float sprint = Mathf.InverseLerp(jog, 7.5f, speed);
            float pitch = acceleration * .35f + sprint * 5f - 2f * run * (1f - sprint);
            _pitch = Mathf.Lerp(_pitch, free ? pitch : 0, ease);
            float pivot = Mathf.InverseLerp(110f, 370f, Mathf.Abs(turn)) * (1 - Mathf.InverseLerp(.2f, 2f, speed));
            if (_pivot < .01f && pivot > .1f) _pivotPhase = turn > 0 ? Mathf.PI : 0;
            _pivot = Mathf.Lerp(_pivot, pivot, 1 - Mathf.Exp(-20f * dt));
            _pivotPhase = Mathf.Repeat(_pivotPhase + Mathf.Abs(yaw) * Mathf.PI / 78f, Mathf.PI * 2f);
        }

        private void PivotStep(Transform thigh, Transform shin, Transform foot, float lift)
        {
            if (!thigh || !shin || !foot || lift <= .001f) return;
            Quaternion sole = foot.rotation;
            thigh.rotation = Quaternion.AngleAxis(-16f * lift, transform.right) * thigh.rotation;
            shin.rotation = Quaternion.AngleAxis(33f * lift, transform.right) * shin.rotation;
            foot.rotation = sole;
        }


        private static readonly int JumpPhaseHash = Animator.StringToHash("JumpPhase");
        private float _landingAge = 1f, _landingStrength;

        private void UpdateFlight(bool active, bool grounded, float verticalSpeed, float launchSpeed,
            float impact, float dt)
        {
            // Sample only the flight in Jumping.fbx. The controller supplies world height.
            float v = Mathf.Clamp(verticalSpeed / Mathf.Max(launchSpeed, 1f), -1, 1);
            float phase = grounded ? .56f : v > 0 ? Mathf.Lerp(.44f, .30f, v) : Mathf.Lerp(.44f, .554f, -v);
            animator.SetFloat(JumpPhaseHash, phase);
            _landingAge += dt;
            if (!active || !grounded) _landingStrength = 0;
            else if (impact > 0)
            {
                _landingAge = 0;
                _landingStrength = impact;
            }
        }

        private void BalanceInAir(float phase, float speed)
        {
            if (!_hips || !_leftUpperArm || !_rightUpperArm || _aimWeight > .01f) return;
            float lift = IdleCurve(phase - .30f, .087f);
            float reach = IdleCurve(phase - .44f, .115f);
            float weight = IdleCurve(phase - .30f, .054f) * (1 - IdleCurve(phase - .49f, .07f));
            if (weight <= 0) return;
            Vector3 up = Vector3.up, front = transform.forward, side = transform.right;
            float stride = Mathf.InverseLerp(.5f, 6f, speed);
            // Keep elbows bent for balance. A running jump carries the opposite arm forward.
            float drive = _leftFoot && _rightFoot
                ? Mathf.Clamp(Vector3.Dot(_rightFoot.position - _leftFoot.position, front) * 4f, -1, 1) * stride : 0;
            Vector3 sweep = front * (.42f - lift * .76f + reach * .88f) - up * (.54f + reach * .25f);
            AimBone(_leftUpperArm, _leftLowerArm, sweep - side * .52f + front * drive, weight * .88f);
            AimBone(_rightUpperArm, _rightLowerArm, sweep + side * .52f - front * drive, weight * .88f);
            Vector3 forearm = front * .84f + up * (.21f - reach * .61f);
            AimBone(_leftLowerArm, _leftHand, forearm - side * .22f, weight * .8f);
            AimBone(_rightLowerArm, _rightHand, forearm + side * .22f, weight * .8f);
            if (_head) _head.rotation = Quaternion.AngleAxis(-11f * lift * weight, side) * _head.rotation;
        }


        private void AbsorbLanding()
        {
            if (_landingStrength <= 0 || _landingAge >= .32f || !_hips || !_spine || !_leftFoot || !_rightFoot) return;
            float compression = _landingStrength * (IdleCurve(_landingAge, .085f) - IdleCurve(_landingAge - .085f, .235f));
            Vector3 l = _leftFoot.position, r = _rightFoot.position;
            Quaternion lr = _leftFoot.rotation, rr = _rightFoot.rotation;
            _hips.position -= Vector3.up * (.092f * compression);
            _spine.rotation = Quaternion.AngleAxis(9f * compression, transform.right) * _spine.rotation;
            float pin = Mathf.Clamp01(compression * 6);
            SolveTwoBoneLimb(_leftUpperLeg, _leftLowerLeg, _leftFoot, l, transform.forward - transform.right * .18f, pin);
            SolveTwoBoneLimb(_rightUpperLeg, _rightLowerLeg, _rightFoot, r, transform.forward + transform.right * .18f, pin);
            _leftFoot.rotation = lr;
            _rightFoot.rotation = rr;
        }


        private readonly Collider[] _streetHits = new Collider[80];
        private readonly RaycastHit[] _sightHits = new RaycastHit[16];
        private Transform _focus, _previousFocus;
        private float _scanAt, _quietUntil, _focusEnd, _ignoreUntil, _focusHeight, _priority;
        private float _attention, _streetYaw, _streetPitch, _eyeYaw, _eyePitch;

        private bool VisibleFromStreet(Transform subject, Vector3 point)
        {
            Vector3 origin = transform.position + Vector3.up * 1.66f;
            Vector3 ray = point - origin;
            int n = Physics.RaycastNonAlloc(origin, ray.normalized, _sightHits, ray.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var hit = _sightHits[i].transform;
                if (!hit.IsChildOf(transform) && !hit.IsChildOf(subject)) return false;
            }
            return n < _sightHits.Length;
        }

        private void ScanStreet(float now)
        {
            _scanAt = now + .18f;
            Transform best = null;
            float high = _focus ? _priority + 1.3f : now < _quietUntil ? 4.2f : 0, height = 0, duration = 0;
            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 16f,
                _streetHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _streetHits[i];
                var vehicle = hit.GetComponentInParent<KeralaVehicleController>();
                var person = vehicle ? null : hit.GetComponentInParent<PedestrianNPC>();
                if (!vehicle && !person) continue;
                Transform subject = vehicle ? vehicle.transform : person.transform;
                if (subject == _focus || subject == best || subject.IsChildOf(transform) ||
                    (subject == _previousFocus && now < _ignoreUntil)) continue;
                Vector3 delta = subject.position - transform.position;
                if (Mathf.Abs(delta.y) > 3f) continue;
                delta.y = 0;
                float range = delta.magnitude;
                if (range < .55f || Vector3.Dot(transform.forward, delta) < -.15f * range) continue;
                float score, y, hold;
                if (vehicle)
                {
                    if (vehicle.IsDestroyed || vehicle.SpeedKmh < 4f) continue;
                    var ai = vehicle.GetComponent<TrafficVehicleAI>();
                    bool bus = ai && ai.IsStreetBus;
                    if (range > (bus ? 16 : 9)) continue;
                    float approach = -Vector3.Dot(delta.normalized, subject.forward);
                    if (approach < -.6f && range > 5) continue;
                    score = (bus ? 7 : 2.2f) + approach + Mathf.Clamp01(vehicle.SpeedKmh / 40f) - range * .13f;
                    y = bus ? 1.88f : 1.2f;
                    hold = bus ? 2.15f : 1.1f;
                }
                else
                {
                    if (!person.isActiveAndEnabled || range > 7) continue;
                    bool alert = person.IsKnockedDown || person.SocialAlert > .3f;
                    bool active = person.CurrentActivity != NpcDailyActivity.None;
                    score = (alert ? 5 : active ? 3.1f : 2.6f) - range * .28f;
                    y = person.IsKnockedDown ? .48f : 1.57f;
                    hold = alert ? 1.7f : active ? 1.45f : 1.05f;
                }
                if (score <= high || !VisibleFromStreet(subject, subject.position + Vector3.up * y)) continue;
                best = subject;
                high = score;
                height = y;
                duration = hold;
            }
            if (!best) return;
            _focus = best;
            _focusHeight = height;
            _priority = high;
            _focusEnd = now + duration * EyeRange(.85f, 1.14f);
        }

        private void WatchStreet(bool standing, float now, float dt)
        {
            bool ready = standing && _stillTime > .42f;
            if (ready && now >= _scanAt)
            {
                if (_focus && !VisibleFromStreet(_focus, _focus.position + Vector3.up * _focusHeight))
                    _focusEnd = now;
                else ScanStreet(now);
            }
            if (_focus)
            {
                Vector3 delta = _focus.position - transform.position;
                float dy = delta.y + _focusHeight - 1.66f;
                delta.y = 0;
                float yaw = Vector3.SignedAngle(transform.forward, delta, Vector3.up);
                if (!ready || now >= _focusEnd || !_focus.gameObject.activeInHierarchy ||
                    Mathf.Abs(yaw) > 109 || delta.sqrMagnitude > 324 || delta.sqrMagnitude < .16f)
                {
                    _previousFocus = _focus;
                    _focus = null;
                    _ignoreUntil = now + 8f;
                    _quietUntil = now + EyeRange(.85f, 1.9f);
                }
                else
                {
                    _eyeYaw = Mathf.Clamp(yaw, -63, 63);
                    _eyePitch = Mathf.Clamp(-Mathf.Atan2(dy, delta.magnitude) * Mathf.Rad2Deg, -12, 21);
                }
            }
            // After a glance fades, start the next one from the current idle pose.
            if (_attention == 0)
            {
                _streetBlend = 0;
                if (!_focus) return;
                _streetYaw = _headFollow * _scanYaw;
                _streetPitch = _headFollow * _scanPitch;
            }
            _attention = Mathf.MoveTowards(_attention, _focus ? 1 : 0, dt * (_focus ? 4f : 2.8f));
            _streetYaw = Mathf.MoveTowards(_streetYaw, _eyeYaw, dt * 155f);
            _streetPitch = Mathf.MoveTowards(_streetPitch, _eyePitch, dt * 65f);
            float w = Mathf.SmoothStep(0, 1, _attention) * Mathf.SmoothStep(0, 1, _idleEase);
            Vector2 eyes = new Vector2((_streetYaw * .72f - _eyeYaw) / 32f, (_streetPitch * .7f - _eyePitch) / 20f);
            _idleGaze = Vector2.Lerp(_idleGaze, Vector2.ClampMagnitude(eyes, .9f), Mathf.Min(1, w * 2.2f));
            _streetBlend = w;
        }
        private float _streetBlend;



        private void Update()
        {
            if (animator == null || Time.timeScale <= 0.0001f) return;

            bool onBike = _vehicleInteractor != null
                       && _vehicleInteractor.CurrentVehicle != null
                       && _vehicleInteractor.CurrentVehicle.IsMotorcycle;

            bool active = _player != null && _player.isActiveAndEnabled && !onBike;
            Vector3 velocity = active ? _player.MeasuredVelocity : Vector3.zero;
            velocity.y = 0;
            float speed = _vehicleInteractor && _vehicleInteractor.ChangingSeat
                ? _vehicleInteractor.ApproachSpeed : velocity.magnitude;
            if (_vehicleInteractor && _vehicleInteractor.ChangingSeat)
                onBike &= _vehicleInteractor.BrakingForExit || (_vehicleInteractor.Posing && _vehicleInteractor.SeatTime > .43f);
            float dt = Time.deltaTime;
            float yaw = Vector3.SignedAngle(_previousForward, transform.forward, Vector3.up);
            _previousForward = transform.forward;
            _impact = Mathf.Max(active ? _player.LandingImpact : 0, Mathf.MoveTowards(_impact, 0, dt * 4.2f));

            if (_parkour == null) _parkour = GetComponent<PlayerParkourController>();
            bool isParkouring = _parkour != null && _parkour.IsPerformingParkour;

            bool aiming = active && !isParkouring && _combat != null && _combat.IsAiming;
            _aimWeight = Mathf.MoveTowards(_aimWeight, aiming ? 1 : 0, dt * 7.5f);
            if (_aimLayer >= 0) animator.SetLayerWeight(_aimLayer, _aimWeight);
            float direction = aiming && speed > .25f ? Vector3.SignedAngle(transform.forward, velocity, Vector3.up) : 0;
            // Hysteresis keeps slight sideways drift from flipping the walk cycle.
            _backpedal = Mathf.Abs(direction) > (_backpedal ? 84f : 96f);
            if (_backpedal) direction -= Mathf.Sign(direction) * 180f;
            bool free = active && !aiming && !isParkouring && _player.IsGrounded &&
                (!_vehicleInteractor || !_vehicleInteractor.ChangingSeat);
            UpdateStride(speed, yaw, Mathf.Max(dt, .0001f), free);
            _legHeading = Mathf.MoveTowards(_legHeading, Mathf.Clamp(direction, -68f, 68f), dt * 610f);
            animator.SetFloat(SpeedHash, isParkouring ? 0.8f : _smoothedSpeed);
            bool grounded = isParkouring || !active || _player.IsGrounded;
            UpdateFlight(active && !isParkouring, grounded, active ? _player.VerticalSpeed : 0,
                active ? _player.LaunchSpeed : 1, active ? _player.LandingImpact : 0, dt);
            animator.SetBool(IsGroundedHash, grounded);
            animator.SetBool(IsAimingHash, aiming);
            animator.SetInteger(WeaponSlotHash, _combat != null ? (int)_combat.ActiveSlot : 0);
            animator.SetBool(IsOnBikeHash, onBike);
        }

        private SkinnedMeshRenderer _face;
        private int _blink, _left, _right, _up, _down;
        private float _nextBlink, _nextLook, _lookStart, _lookDuration;
        private bool _secondBlink;
        private Vector2 _from, _target, _look;
        private readonly System.Random _eyesRandom = new System.Random();

        private float EyeRange(float low, float high) =>
            Mathf.Lerp(low, high, (float)_eyesRandom.NextDouble());

        private void BindEyes(SkinnedMeshRenderer body)
        {
            var mesh = body.sharedMesh;
            _blink = mesh.GetBlendShapeIndex("Blink");
            _left = mesh.GetBlendShapeIndex("LookLeft");
            _right = mesh.GetBlendShapeIndex("LookRight");
            _up = mesh.GetBlendShapeIndex("LookUp");
            _down = mesh.GetBlendShapeIndex("LookDown");
            if (Mathf.Min(_blink, _left, _right, _up, _down) < 0) return;
            _face = body;
            _nextBlink = Time.time + EyeRange(1.2f, 3.8f);
            _nextLook = Time.time + EyeRange(.45f, 1.4f);
            _lookDuration = .1f;
        }

        // Idle is additive to the humanoid's authored breathing and stance.
        private float _stillTime, _idleEase, _idleClock, _restUntil, _breathPhase;
        private float _shiftStart, _shiftDuration, _nextShift, _support, _oldSupport, _newSupport;
        private float _nextScan, _scanStart, _scanHold, _scanTurn, _scanYaw, _scanPitch;
        private float _scanSide, _headFollow, _torsoFollow;
        private Vector2 _idleGaze;

        private void ResetIdle()
        {
            _stillTime = _idleEase = _idleClock = _support = _newSupport = 0;
            _shiftStart = _oldSupport = _headFollow = _torsoFollow = _scanSide = 0;
            _shiftDuration = 1f;
            _idleGaze = Vector2.zero;
            _breathPhase = EyeRange(0, 2f * Mathf.PI);
            _nextScan = EyeRange(.8f, 2.1f);
            _scanStart = -10f;
            _nextShift = EyeRange(.45f, 1.65f);
        }

        private static float IdleCurve(float t, float duration)
        {
            return Mathf.SmoothStep(0, 1, t / duration);
        }

        private void TickIdle(bool standing, float dt)
        {
            _stillTime = standing ? _stillTime + dt : 0;
            bool settled = _stillTime > .38f;
            _idleEase = Mathf.MoveTowards(_idleEase, settled ? 1 : 0, dt * (settled ? 1.45f : 6.5f));
            if (_idleEase == 0)
            {
                if (_idleClock > 0) ResetIdle();
                return;
            }

            _idleClock += dt;
            _breathPhase += dt * (1.51f + .13f * Mathf.Sin(_idleClock * .67f));
            if (_idleClock >= _nextShift)
            {
                _oldSupport = _support;
                float side = Mathf.Abs(_support) < .3f ? (EyeRange(0, 1) < .5f ? -1 : 1) : -Mathf.Sign(_support);
                _newSupport = side * EyeRange(.62f, 1f);
                if (Mathf.Abs(_support) > .3f && EyeRange(0, 1) < .22f) _newSupport = 0;
                _shiftStart = _idleClock;
                _shiftDuration = EyeRange(.8f, 1.4f);
                _nextShift = _shiftStart + _shiftDuration + EyeRange(2.1f, 5.5f);
            }
            _support = Mathf.Lerp(_oldSupport, _newSupport, IdleCurve(_idleClock - _shiftStart, _shiftDuration));

            if (_idleClock >= _nextScan)
            {
                _scanSide = _scanSide == 0 || EyeRange(0, 1) < .25f
                    ? (EyeRange(0, 1) < .5f ? -1 : 1) : -_scanSide;
                _scanYaw = _scanSide * EyeRange(19f, 46f);
                _scanPitch = EyeRange(-7f, 11f);
                _scanStart = _idleClock;
                _scanTurn = EyeRange(.32f, .58f);
                _scanHold = EyeRange(.76f, 2.1f);
                _nextScan = _scanStart + _scanTurn + _scanHold + EyeRange(2.1f, 5.6f);
            }

            float t = _idleClock - _scanStart;
            float back = t - _scanTurn - _scanHold;
            float eyes = IdleCurve(t, .095f) - IdleCurve(back, .12f);
            _headFollow = IdleCurve(t - .085f, _scanTurn) - IdleCurve(back - .075f, .53f);
            _torsoFollow = IdleCurve(t - .2f, _scanTurn + .18f) - IdleCurve(back - .16f, .67f);
            _idleGaze = new Vector2(-_scanYaw / 52f, -_scanPitch / 19f)
                * (eyes - .65f * _headFollow) * Mathf.SmoothStep(0, 1, _idleEase);
        }

        private void ApplyIdlePose()
        {
            if (_idleEase <= 0 || !_hips || !_spine || !_leftFoot || !_rightFoot) return;
            float w = Mathf.SmoothStep(0, 1, _idleEase);
            float weight = w * _support;
            float breath = w * Mathf.Sin(_breathPhase);
            Vector3 right = transform.right, forward = transform.forward;
            Vector3 leftPos = _leftFoot.position, rightPos = _rightFoot.position;
            Quaternion leftRot = _leftFoot.rotation, rightRot = _rightFoot.rotation;

            // Pin the animated contacts, preserving uneven ground and the original foot angles.
            _hips.position += right * (.034f * weight) - Vector3.up * (.007f * Mathf.Abs(weight));
            _hips.rotation = Quaternion.AngleAxis(2.4f * weight, forward) * _hips.rotation;
            Vector3 knee = forward - Vector3.up * .1f;
            float pin = Mathf.Clamp01(Mathf.Abs(weight) * 5f);
            SolveTwoBoneLimb(_leftUpperLeg, _leftLowerLeg, _leftFoot, leftPos, knee - right * .23f, pin);
            SolveTwoBoneLimb(_rightUpperLeg, _rightLowerLeg, _rightFoot, rightPos, knee + right * .23f, pin);
            _leftFoot.rotation = leftRot;
            _rightFoot.rotation = rightRot;

            float twist = w * Mathf.Lerp(_torsoFollow * _scanYaw * .2f, _streetYaw * .27f, _streetBlend);
            float yaw = Mathf.Lerp(_headFollow * _scanYaw, _streetYaw, _streetBlend);
            float pitch = Mathf.Lerp(_headFollow * _scanPitch, _streetPitch, _streetBlend);
            _spine.rotation = Quaternion.AngleAxis(-3.5f * weight, forward)
                * Quaternion.AngleAxis(twist, Vector3.up)
                * Quaternion.AngleAxis(-.85f * breath, right) * _spine.rotation;
            if (_head)
                _head.rotation = Quaternion.AngleAxis(w * yaw - twist, Vector3.up)
                    * Quaternion.AngleAxis(w * pitch + .55f * breath, right)
                    * Quaternion.AngleAxis(.8f * weight, forward) * _head.rotation;

            // Let the arms hang as the ribs and shoulders counter-rotate.
            float swing = 2.2f * weight + .6f * breath;
            if (_leftUpperArm) _leftUpperArm.rotation = Quaternion.AngleAxis(swing, right) * _leftUpperArm.rotation;
            if (_rightUpperArm) _rightUpperArm.rotation = Quaternion.AngleAxis(-swing, right) * _rightUpperArm.rotation;
        }


        private void AnimateEyes(float now)
        {
            if (!_face) return;

            // Quick closure, short contact and a slower release.
            float elapsed = now - _nextBlink;
            if (elapsed >= .225f)
            {
                _secondBlink = !_secondBlink && EyeRange(0, 1) < .095f;
                _nextBlink = now + (_secondBlink ? EyeRange(.08f, .16f) : EyeRange(2.35f, 5.85f));
                elapsed = -1;
            }
            float closed = elapsed < .085f ? elapsed / .085f : 1f - (elapsed - .112f) / .113f;
            _face.SetBlendShapeWeight(_blink, Mathf.SmoothStep(0, 100, closed));

            if (now >= _nextLook)
            {
                _from = _look;
                float attention = Mathf.Lerp(1f, .23f, Mathf.Clamp01(_aimWeight + _smoothedSpeed * .4f));
                bool glance = _look.sqrMagnitude < .065f && EyeRange(0, 1) < .48f;
                _target = new Vector2(EyeRange(-.87f, .87f), EyeRange(-.57f, .36f))
                    * (glance ? attention : .18f);
                _lookStart = now;
                _lookDuration = .055f + .055f * Vector2.Distance(_from, _target);
                _nextLook = now + (glance ? EyeRange(.34f, .98f) : EyeRange(.68f, 2.25f));
            }
            _look = Vector2.Lerp(_from, _target, Mathf.SmoothStep(0, 1, (now - _lookStart) / _lookDuration));
            Vector2 gaze = _idleGaze + _look * (1f - .88f * Mathf.Clamp01(_idleGaze.magnitude * 5f));
            gaze = Vector2.ClampMagnitude(gaze, 1);
            _face.SetBlendShapeWeight(_left, Mathf.Max(0, gaze.x * 100));
            _face.SetBlendShapeWeight(_right, Mathf.Max(0, -gaze.x * 100));
            _face.SetBlendShapeWeight(_up, Mathf.Max(0, gaze.y * 100));
            _face.SetBlendShapeWeight(_down, Mathf.Max(0, -gaze.y * 100));
        }


        private void ApplyStridePose(bool free)
        {
            float lead = free ? _lead : 0;
            Quaternion upper = _spine.rotation;
            _hips.rotation = Quaternion.AngleAxis(_legHeading - lead * .32f, Vector3.up) * _hips.rotation;
            _spine.rotation = Quaternion.AngleAxis(-_bank, transform.forward)
                * Quaternion.AngleAxis(free ? _pitch : 0, transform.right)
                * Quaternion.AngleAxis(lead * .42f, Vector3.up) * upper;
            if (free)
            {
                if (_head) _head.rotation = Quaternion.AngleAxis(lead * .58f, Vector3.up)
                    * Quaternion.AngleAxis(-_pitch * .6f, transform.right) * _head.rotation;
                float lift = Mathf.Sin(_pivotPhase) * _pivot;
                PivotStep(_leftUpperLeg, _leftLowerLeg, _leftFoot, lift);
                PivotStep(_rightUpperLeg, _rightLowerLeg, _rightFoot, -lift);
            }
        }

        private void LateUpdate()
        {
            if (animator == null || !animator.isHuman || Time.timeScale <= 0.0001f)
            {
                return;
            }

            bool locomotion = _player && _player.isActiveAndEnabled && animator.isInitialized &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion");
            bool standing = locomotion && _player.IsGrounded && _player.CurrentSpeed < .08f &&
                _smoothedSpeed < .055f && _impact < .01f && _pivot < .01f && _aimWeight < .01f &&
                !animator.IsInTransition(0) && Time.time > _restUntil &&
                (!_combat || (!_combat.IsAiming && !_combat.IsReloading)) &&
                (!_parkour || !_parkour.IsPerformingParkour) &&
                (!_vehicleInteractor || (!_vehicleInteractor.ChangingSeat && !_vehicleInteractor.CurrentVehicle));
            TickIdle(standing, Time.deltaTime);
            WatchStreet(standing, Time.time, Time.deltaTime);
            AnimateEyes(Time.time);
            if (_parkour == null) _parkour = GetComponent<PlayerParkourController>();
            bool doingParkour = _parkour != null && _parkour.IsPerformingParkour;
            _parkourPoseWeight = Mathf.MoveTowards(_parkourPoseWeight, doingParkour ? 1f : 0f, Time.deltaTime * 14f);
            if (doingParkour && _parkourPoseWeight > 0.001f)
            {
                CacheHumanBones();
                if (_hips != null)
                {
                    ApplyProceduralParkourPose(_parkour, _parkourPoseWeight);
                }
                return;
            }

            if (!locomotion && _player && _player.isActiveAndEnabled && animator.isInitialized &&
                animator.GetCurrentAnimatorStateInfo(0).IsName("Jump") &&
                (!_vehicleInteractor || !_vehicleInteractor.ChangingSeat))
            {
                CacheHumanBones();
                BalanceInAir(animator.GetFloat(JumpPhaseHash), _player.CurrentSpeed);
            }
            if (locomotion)
            {
                CacheHumanBones();
                if (_hips && _spine)
                {
                    bool free = _player.IsGrounded && _aimWeight < .01f &&
                        (!_vehicleInteractor || !_vehicleInteractor.ChangingSeat);
                    ApplyStridePose(free);
                    if (free && !animator.IsInTransition(0)) ApplyIdlePose();
                }
            }
            if (_landingStrength > 0 && _player && _player.isActiveAndEnabled &&
                (!_vehicleInteractor || !_vehicleInteractor.ChangingSeat))
            {
                CacheHumanBones();
                AbsorbLanding();
            }
            if (_vehicleInteractor && _vehicleInteractor.ChangingSeat && !_vehicleInteractor.BrakingForExit)
            {
                _bikePoseWeight=0;
                if (!_vehicleInteractor.Posing) return;
                CacheHumanBones();
                if (!_hips) return;
                if (_vehicleInteractor.CurrentVehicle.IsMotorcycle)
                {
                    _stopFootBlend=1;
                    _tuckBlend=0;
                    _bikePoseWeight=Ramp(.04f,.37f,_vehicleInteractor.SeatTime);
                    ApplyProceduralBikePose(_vehicleInteractor.CurrentVehicle,_bikePoseWeight);
                }
                else ApplyCarPose(_vehicleInteractor);
                return;
            }
            if (!enableProceduralBikePose) return;

            KeralaVehicleController vehicle = _vehicleInteractor != null ? _vehicleInteractor.CurrentVehicle : null;
            bool onBike = vehicle != null && vehicle.IsMotorcycle;

            _bikePoseWeight = Mathf.MoveTowards(_bikePoseWeight, onBike ? 1f : 0f, Time.deltaTime * 8f);
            if (!onBike || _bikePoseWeight <= 0.001f)
            {
                return;
            }

            CacheHumanBones();
            if (_hips == null) return;

            ApplyProceduralBikePose(vehicle, _bikePoseWeight);
        }

        private void CacheHumanBones()
        {
            if (_bonesCached || animator == null || !animator.isHuman) return;
            _bonesCached = true;

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? _spine;
            _head = animator.GetBoneTransform(HumanBodyBones.Head);

            _leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);

            _rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            _rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            _leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            _leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);

            _rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            _rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
        }

        private void ApplyProceduralBikePose(KeralaVehicleController bike, float weight)
        {
            Transform refTr = bike.RiderSeatAnchor != null ? bike.RiderSeatAnchor : bike.transform;
            Vector3 bikeFwd = refTr.forward;
            Vector3 bikeRight = refTr.right;
            Vector3 bikeUp = refTr.up;

            float steer = bike.SteerNormalized;
            float speedKmh = bike.SpeedKmh;
            bool stopped = speedKmh < 4.5f;
            bool tucking = bike.IsTucking || speedKmh > 78f;

            _stopFootBlend = Mathf.MoveTowards(_stopFootBlend, stopped ? 1f : 0f, Time.deltaTime * 6f);
            _tuckBlend = Mathf.MoveTowards(_tuckBlend, tucking ? 1f : 0f, Time.deltaTime * 5f);

            // 1. Drop hips onto saddle and lean torso forward.
            float seatDrop = Mathf.Lerp(saddleSeatDropMeters, saddleSeatDropMeters * 0.85f, _stopFootBlend);
            bool movingSeat = _vehicleInteractor && _vehicleInteractor.Posing;
            float t = movingSeat ? _vehicleInteractor.SeatTime : 1f;
            float side = movingSeat ? _vehicleInteractor.Side : -1;
            float arc = Mathf.Sin(Mathf.PI * Ramp(.22f,.84f,t));
            _hips.position -= bikeUp * (seatDrop * Ramp(.32f,.91f,t) * weight);
            _hips.position += (bikeUp*.012f + bikeFwd*.09f)*arc;

            float leanRad = Mathf.Lerp(normalTorsoLeanDeg + arc*19, tuckTorsoLeanDeg, _tuckBlend) * Mathf.Deg2Rad;
            Vector3 desiredTorsoDir = (bikeUp * Mathf.Cos(leanRad) + bikeFwd * Mathf.Sin(leanRad) + bikeRight * (steer * 0.10f)).normalized;
            if (_spine != null && _head != null)
            {
                AimBone(_spine, _head, desiredTorsoDir, weight * 0.65f);
            }
            if (_chest != null && _head != null && _chest != _spine)
            {
                AimBone(_chest, _head, desiredTorsoDir, weight * 0.55f);
            }

            // Keep head level and looking slightly into turns (world-axis delta preserves any rig's bone axes).
            if (_head != null)
            {
                float unleanDeg = Mathf.Lerp(normalTorsoLeanDeg, tuckTorsoLeanDeg, _tuckBlend) * 0.75f;
                Quaternion headCounterRot = Quaternion.AngleAxis(steer * 16f, bikeUp) * Quaternion.AngleAxis(-unleanDeg, bikeRight);
                _head.rotation = Quaternion.Slerp(_head.rotation, headCounterRot * _head.rotation, weight);
            }

            // 2. Two-bone leg IK onto bike footpegs (left foot drops to road when stopped like GTA IV).
            Vector3 rightFootTarget = refTr.TransformPoint(new Vector3(footpegLocalOffset.x, footpegLocalOffset.y, footpegLocalOffset.z));
            Vector3 leftPegTarget = refTr.TransformPoint(new Vector3(-footpegLocalOffset.x, footpegLocalOffset.y, footpegLocalOffset.z));
            Vector3 leftStopTarget = refTr.TransformPoint(stopFootLocalOffset);
            Vector3 leftFootTarget = Vector3.Lerp(leftPegTarget, leftStopTarget, _stopFootBlend);

            if (movingSeat)
            {
                // Support the rider on the near leg while the other heel clears the pillion.
                Vector3 plant = refTr.TransformPoint(side*.42f,-.115f,.015f);
                Vector3 trailing = refTr.TransformPoint(side*.65f,-.115f,-.17f);
                Vector3 over = refTr.TransformPoint(0,.79f,-.51f);
                Vector3 far = refTr.TransformPoint(-side*.40f,.37f,-.30f);
                Vector3 end = side<0 ? rightFootTarget : leftFootTarget;
                Vector3 swing = t<.51f ? Vector3.Lerp(trailing,over,Ramp(.19f,.51f,t))
                    : t<.68f ? Vector3.Lerp(over,far,Ramp(.51f,.68f,t))
                    : Vector3.Lerp(far,end,Ramp(.68f,.93f,t));
                Vector3 support = Vector3.Lerp(plant,side<0 ? leftFootTarget : rightFootTarget,Ramp(.75f,1,t));
                leftFootTarget = side<0 ? support : swing;
                rightFootTarget = side<0 ? swing : support;
            }
            // Lower the pelvis when the supporting ankle is beyond leg reach.
            if (movingSeat && t<.94f)
            {
                var thigh = side<0 ? _leftUpperLeg : _rightUpperLeg;
                var knee = side<0 ? _leftLowerLeg : _rightLowerLeg;
                var ankle = side<0 ? _leftFoot : _rightFoot;
                if (thigh && knee && ankle)
                {
                    float reach = Vector3.Distance(thigh.position,knee.position)+Vector3.Distance(knee.position,ankle.position)-.012f;
                    float extra = Vector3.Distance(thigh.position,side<0 ? leftFootTarget : rightFootTarget)-reach;
                    _hips.position -= bikeUp * Mathf.Clamp(extra,0,.19f)*weight*(1-Ramp(.72f,.94f,t));
                }
            }
            Vector3 leftKneePole = (bikeFwd * 0.72f - bikeRight * 0.58f + bikeUp * 0.20f).normalized;
            Vector3 rightKneePole = (bikeFwd * 0.72f + bikeRight * 0.58f + bikeUp * 0.20f).normalized;

            Vector3 swingPole = (-bikeRight * side + bikeUp*.52f + bikeFwd*.25f).normalized;
            if (side<0) rightKneePole=Vector3.Slerp(rightKneePole,swingPole,arc);
            else leftKneePole=Vector3.Slerp(leftKneePole,swingPole,arc);
            SolveTwoBoneLimb(_leftUpperLeg, _leftLowerLeg, _leftFoot, leftFootTarget, leftKneePole, weight);
            SolveTwoBoneLimb(_rightUpperLeg, _rightLowerLeg, _rightFoot, rightFootTarget, rightKneePole, weight);

            if (_leftFoot != null && _leftToes != null)
            {
                Vector3 toeDir = Vector3.Lerp((bikeFwd - bikeUp * 0.39f).normalized, (bikeFwd-bikeUp*.43f).normalized, _stopFootBlend);
                AimBone(_leftFoot, _leftToes, toeDir, weight);
            }
            if (_rightFoot != null && _rightToes != null)
            {
                AimBone(_rightFoot, _rightToes, (bikeFwd - bikeUp * 0.39f).normalized, weight);
            }

            // 3. Two-bone arm IK onto motorcycle handlebar grips (tracks steering rotation).
            float barYawRad = steer * 16f * Mathf.Deg2Rad;
            float cosB = Mathf.Cos(barYawRad);
            float sinB = Mathf.Sin(barYawRad);
            float barPivotZ = handlebarLocalOffset.z - 0.08f;

            Vector3 lLocal = RotateBarPoint(new Vector3(-handlebarLocalOffset.x, handlebarLocalOffset.y, handlebarLocalOffset.z), barPivotZ, cosB, sinB);
            Vector3 rLocal = RotateBarPoint(new Vector3(handlebarLocalOffset.x, handlebarLocalOffset.y, handlebarLocalOffset.z), barPivotZ, cosB, sinB);

            Vector3 leftGripWorld = refTr.TransformPoint(lLocal);
            Vector3 rightGripWorld = refTr.TransformPoint(rLocal);

            Vector3 leftElbowPole = (-bikeFwd * 0.55f - bikeUp * 0.65f - bikeRight * 0.45f).normalized;
            Vector3 rightElbowPole = (-bikeFwd * 0.55f - bikeUp * 0.65f + bikeRight * 0.45f).normalized;

            SolveTwoBoneLimb(_leftUpperArm, _leftLowerArm, _leftHand, leftGripWorld, leftElbowPole, side<0 ? weight : weight*Ramp(.21f,.57f,t));
            SolveTwoBoneLimb(_rightUpperArm, _rightLowerArm, _rightHand, rightGripWorld, rightElbowPole, side>0 ? weight : weight*Ramp(.21f,.57f,t));
        }

        private static float Ramp(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        private void ApplyCarPose(PlayerVehicleInteractor ride)
        {
            var tr=ride.CurrentVehicle.transform;
            float t=ride.SeatTime, side=ride.Side;
            float sit=Ramp(.36f,.76f,t);
            float duck=Ramp(.27f,.47f,t)*(1-Ramp(.62f,.85f,t));
            Vector3 front=tr.forward, up=tr.up, outside=tr.right*side;
            _hips.position=Vector3.Lerp(_hips.position,ride.SeatHip,Ramp(.59f,.78f,t));
            if (_spine) _spine.rotation=Quaternion.AngleAxis(duck*36+sit*6,transform.right)
                *Quaternion.AngleAxis(-side*duck*13,front)*_spine.rotation;
            if (_head) _head.rotation=Quaternion.AngleAxis(-duck*14,transform.right)*_head.rotation;

            // The inner foot crosses the sill first. Keep the outer one planted until seated.
            void Leg(Transform thigh, Transform calf, Transform ankle, Transform toes, float sign)
            {
                bool inner=sign!=side;
                float cross=inner ? Ramp(.30f,.63f,t) : Ramp(.53f,.81f,t);
                float lift=Mathf.Sin(Mathf.PI*cross);
                Vector3 foot=ride.SeatHip+front*.48f-up*.265f+tr.right*(sign*.145f);
                Vector3 street=ride.StandPoint+up*.085f+front*(inner?.16f:-.04f)+outside*(inner?-.18f:.04f);
                Vector3 target=Vector3.Lerp(street,foot,cross)+up*(lift*.24f);
                Vector3 knee=Vector3.Slerp(transform.forward,front,cross)+up*.5f+outside*(lift*.62f);
                float w=Ramp(.09f,.31f,t);
                SolveTwoBoneLimb(thigh,calf,ankle,target,knee,w);
                if (ankle && toes) AimBone(ankle,toes,Vector3.Slerp(transform.forward,front,cross)-up*.45f,w);
            }
            Leg(_leftUpperLeg,_leftLowerLeg,_leftFoot,_leftToes,-1);
            Leg(_rightUpperLeg,_rightLowerLeg,_rightFoot,_rightToes,1);

            void Arm(Transform arm, Transform forearm, Transform hand, float sign)
            {
                bool outer=sign==side;
                Vector3 wheel=ride.SeatHip+front*.48f+up*.33f+tr.right*(sign*.16f);
                float grab=outer ? Ramp(.37f,.56f,t)*(1-Ramp(.93f,1,t)) : Ramp(0,.095f,t)*(1-Ramp(.32f,.46f,t));
                float drive=outer ? Ramp(.94f,1,t) : Ramp(.46f,.72f,t);
                Vector3 target=drive>0 ? Vector3.Lerp(ride.DoorHand,wheel,drive) : ride.DoorHand;
                SolveTwoBoneLimb(arm,forearm,hand,target,-up-front*.33f+tr.right*(sign*.5f),Mathf.Max(grab,drive));
            }
            Arm(_leftUpperArm,_leftLowerArm,_leftHand,-1);
            Arm(_rightUpperArm,_rightLowerArm,_rightHand,1);
        }

        private void ApplyProceduralParkourPose(PlayerParkourController pk, float weight)
        {
            ParkourState state = pk.CurrentState;
            float p = pk.Progress;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = Vector3.up;

            // Lean torso into the wall/vault cleanly.
            float leanDeg = state == ParkourState.Vault ? Mathf.Lerp(42f, 18f, p)
                          : state == ParkourState.WallScramble ? 28f
                          : state == ParkourState.LedgeHang ? -8f
                          : Mathf.Lerp(16f, 34f, Mathf.Sin(p * Mathf.PI));
            float leanRad = leanDeg * Mathf.Deg2Rad;
            Vector3 desiredTorso = (up * Mathf.Cos(leanRad) + fwd * Mathf.Sin(leanRad)).normalized;
            if (_spine != null && _head != null) AimBone(_spine, _head, desiredTorso, weight * 0.65f);
            if (_chest != null && _head != null && _chest != _spine) AimBone(_chest, _head, desiredTorso, weight * 0.55f);

            // Plant hands directly onto the detected ledge lip while climbing/hanging/vaulting.
            bool plantHands = state == ParkourState.WallClimb || state == ParkourState.LedgeHang
                           || (state == ParkourState.Vault && p < 0.68f)
                           || (state == ParkourState.Mantle && p < 0.72f)
                           || (state == ParkourState.WallScramble && p > 0.25f && p < 0.85f);

            if (plantHands)
            {
                Vector3 elbowL = (-fwd * 0.45f - right * 0.65f - up * 0.45f).normalized;
                Vector3 elbowR = (-fwd * 0.45f + right * 0.65f - up * 0.45f).normalized;
                float handW = (state == ParkourState.Vault || state == ParkourState.Mantle)
                    ? weight * Mathf.Clamp01(1f - p * 0.6f)
                    : weight;
                SolveTwoBoneLimb(_leftUpperArm, _leftLowerArm, _leftHand, pk.LeftHandTarget, elbowL, handW);
                SolveTwoBoneLimb(_rightUpperArm, _rightLowerArm, _rightHand, pk.RightHandTarget, elbowR, handW);
            }

            // Dynamic knee tuck & scrambling foot motion for believable parkour silhouette.
            float tuck = state == ParkourState.Vault ? Mathf.Sin(p * Mathf.PI)
                       : state == ParkourState.WallScramble ? 0.55f
                       : state == ParkourState.WallClimb ? Mathf.Sin(p * Mathf.PI) * 0.75f
                       : 0.35f;

            float scrambleWave = state == ParkourState.WallScramble ? Mathf.Sin(Time.time * 24f) * 0.22f : 0f;
            Vector3 leftFootTgt = _hips.position - right * 0.16f + fwd * (0.28f * tuck + scrambleWave * 0.6f) - up * Mathf.Lerp(0.84f, 0.42f, tuck + scrambleWave);
            Vector3 rightFootTgt = _hips.position + right * 0.16f + fwd * (0.28f * tuck - scrambleWave * 0.6f) - up * Mathf.Lerp(0.84f, 0.42f, tuck - scrambleWave);
            Vector3 kneeL = (fwd * 0.85f - right * 0.22f + up * 0.25f).normalized;
            Vector3 kneeR = (fwd * 0.85f + right * 0.22f + up * 0.25f).normalized;
            SolveTwoBoneLimb(_leftUpperLeg, _leftLowerLeg, _leftFoot, leftFootTgt, kneeL, weight * 0.82f);
            SolveTwoBoneLimb(_rightUpperLeg, _rightLowerLeg, _rightFoot, rightFootTgt, kneeR, weight * 0.82f);
        }

        private static Vector3 RotateBarPoint(Vector3 pt, float pivotZ, float cosY, float sinY)
        {
            float dz = pt.z - pivotZ;
            return new Vector3(
                pt.x * cosY + dz * sinY,
                pt.y,
                pivotZ - pt.x * sinY + dz * cosY);
        }

        private static void AimBone(Transform bone, Transform childBone, Vector3 desiredWorldDir, float weight)
        {
            if (bone == null || childBone == null || weight <= 0.001f) return;
            Vector3 curDir = childBone.position - bone.position;
            if (curDir.sqrMagnitude < 1e-6f || desiredWorldDir.sqrMagnitude < 1e-6f) return;

            Quaternion delta = Quaternion.FromToRotation(curDir.normalized, desiredWorldDir.normalized);
            Quaternion targetRot = delta * bone.rotation;
            bone.rotation = Quaternion.Slerp(bone.rotation, targetRot, Mathf.Clamp01(weight));
        }

        private static void SolveTwoBoneLimb(
            Transform upper,
            Transform lower,
            Transform end,
            Vector3 targetWorldPos,
            Vector3 poleWorldHint,
            float weight)
        {
            if (upper == null || lower == null || end == null || weight <= 0.001f) return;

            Vector3 rootPos = upper.position;
            float len1 = Vector3.Distance(rootPos, lower.position);
            float len2 = Vector3.Distance(lower.position, end.position);
            if (len1 < 0.01f || len2 < 0.01f) return;

            Vector3 toTarget = targetWorldPos - rootPos;
            if (toTarget.sqrMagnitude < 1e-6f) return;

            float minDist = Mathf.Abs(len1 - len2) + 0.02f;
            float maxDist = len1 + len2 - 0.005f;
            float dist = Mathf.Clamp(toTarget.magnitude, minDist, maxDist);
            Vector3 dir = toTarget.normalized;

            float cosAngle = Mathf.Clamp((len1 * len1 + dist * dist - len2 * len2) / (2f * len1 * dist), -1f, 1f);
            float sinAngle = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngle * cosAngle));

            Vector3 bendNormal = Vector3.ProjectOnPlane(poleWorldHint, dir);
            if (bendNormal.sqrMagnitude < 1e-5f)
            {
                bendNormal = Vector3.ProjectOnPlane(Vector3.up + Vector3.forward, dir);
            }
            bendNormal.Normalize();

            Vector3 midTarget = rootPos + dir * (len1 * cosAngle) + bendNormal * (len1 * sinAngle);

            AimBone(upper, lower, midTarget - upper.position, weight);
            AimBone(lower, end, targetWorldPos - lower.position, weight);
        }
    }
}
