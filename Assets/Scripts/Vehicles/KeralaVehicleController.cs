using System;
using System.Collections.Generic;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// GTA-style arcade/physics vehicle controller supporting 3-wheel Kerala auto-rickshaws
    /// and 4-wheel cars via Unity WheelColliders and the New Input System.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class KeralaVehicleController : MonoBehaviour
    {
        [Serializable]
        public class WheelUnit
        {
            public WheelCollider collider;
            public Transform visualTransform;
            public bool steerable;
            public bool motorized;
            public bool handbrake;
        }

        [Header("Identity & Anchors")]
        [SerializeField] private string vehicleName = "Kerala Auto-Rickshaw";
        [SerializeField] private Transform cameraTarget;
        [SerializeField] private Transform exitPointLeft;
        [SerializeField] private Transform exitPointRight;

        [Header("Performance")]
        [SerializeField] private float motorTorque = 950f;
        [SerializeField] private float brakeTorque = 2400f;
        [SerializeField] private float maxSteerAngle = 34f;
        [SerializeField] private float highSpeedSteerAngle = 14f;
        [SerializeField] private float maxSpeedKmh = 68f;
        [SerializeField] private float downforce = 35f;
        [SerializeField] private Vector3 centerOfMassOffset = new Vector3(0f, -0.45f, 0f);

        [Header("GTA Drivetrain, Power Curve & Drag")]
        [Tooltip("Extra low-end torque multiplier in 1st gear / launch (GTA fEngineAcceleration feel).")]
        [SerializeField, Range(1f, 1.8f)] private float lowGearTorqueBoost = 1.22f;
        [Tooltip("Fraction of motorTorque remaining near top speed before drag balances it.")]
        [SerializeField, Range(0.05f, 1f)] private float topSpeedTorqueScale = 0.22f;
        [Tooltip("Shape of torque drop-off toward Max Speed Kmh (higher = pulls stronger through mid-range, then tapers).")]
        [SerializeField, Range(0.5f, 3f)] private float powerCurveExponent = 1.45f;
        [Tooltip("Quadratic air drag scaled relative to Max Speed Kmh (GTA fDragMult). Keeps low-speed coasting free while balancing top speed.")]
        [SerializeField, Range(0f, 3f)] private float aeroDragMultiplier = 1.0f;
        [Tooltip("Brief clutch torque cut (seconds) on upshifts 1->2->3->4 (GTA IV/V shift feel).")]
        [SerializeField, Range(0f, 0.35f)] private float gearShiftDuration = 0.11f;
        [Tooltip("How fast throttle spools up (0.5 = heavy truck/bus inertia, 1.0 = car, 1.4 = snappy bike).")]
        [SerializeField, Range(0.3f, 2f)] private float driveInertia = 1.0f;
        [Tooltip("How fast engine RPM climbs and drops (0.5 = deep long-revving cruiser/Jawa, 1.0 = normal, 1.5 = quick sportbike).")]
        [SerializeField, Range(0.25f, 2f)] private float rpmResponseScale = 1.0f;
        [Tooltip("Normalized speed (0..1 of Max Speed Kmh) where top gear engages (0.76 = normal, 0.88 = long-geared bike).")]
        [SerializeField, Range(0.55f, 0.92f)] private float topGearShiftRatio = 0.76f;
        [Tooltip("Normalized RPM band floor right after an upshift (0.42 = default, 0.50 = wide-spaced 4-speed Vespa).")]
        [SerializeField, Range(0.25f, 0.70f)] private float upshiftRpmDropFloor = 0.42f;

        [Header("Realistic RPM Meter & Gears (Editable)")]
        [Tooltip("Engine idle RPM for this vehicle (e.g. Diesel Bus ~650, SUV ~750, Sedan ~850, Bike ~1100, Auto ~1200).")]
        [SerializeField, Min(300f)] private float idleRpm = 900f;
        [Tooltip("Redline / peak RPM for this vehicle (e.g. Bus ~3000, Auto ~5600, SUV ~5800, Sedan ~6500, Jawa Bike ~7500).")]
        [SerializeField, Min(1000f)] private float redlineRpm = 7200f;
        [Tooltip("Max RPM shown on the tachometer bar (0 = auto-rounded above Redline, e.g. 4000, 7000, 8000, 9000).")]
        [SerializeField, Min(0f)] private float gaugeMaxRpm = 0f;
        [Tooltip("Number of forward gears for this vehicle (e.g. Auto = 4, Sedan/SUV/Bike = 5, KSRTC Bus = 6).")]
        [SerializeField, Range(3, 6)] private int forwardGearCount = 4;

        [Header("Stability & Handling Polish")]
        [SerializeField] private float steerResponseSpeed = 6.5f;
        [SerializeField] private float antiRollTorque = 3.2f;

        [Header("Motorcycle Settings (GTA IV Style)")]
        [SerializeField] private bool isMotorcycle;
        [SerializeField] private Transform riderSeatAnchor;
        [SerializeField] private Transform leanVisualPivot;
        [SerializeField] private Transform steeringForkPivot;
        [SerializeField] private float maxLeanAngle = 32f;
        [SerializeField] private float leanSpeed = 4.8f;
        [SerializeField, Min(10f)] private float leanFullSpeedKmh = 45f;
        [SerializeField] private float wheelieTorque = 16f;
        [SerializeField] private float stoppieTorque = 14f;

        [Header("Weight & GTA Collision Physics")]
        [Tooltip("Optional mass override in kg (<= 0 uses Rigidbody.mass). Bike ~240, Auto ~480, Sedan ~1280, Jeep ~1480, SUV ~1850, Bus ~6500.")]
        [SerializeField, Min(0f)] private float overrideMassKg = 0f;
        [Tooltip("Minimum forward momentum kept when hitting a walking pedestrian (0..1).")]
        [SerializeField, Range(0f, 1f)] private float minPedestrianMomentumRetention = 0.72f;
        [Tooltip("Scales pedestrian collision resistance (1 = realistic ~72 kg body). Lower = easier plow-through.")]
        [SerializeField, Min(0f)] private float pedestrianResistanceScale = 1f;
        [Tooltip("Damps bounce/pitch/yaw jolts when hitting a pedestrian (1 = smooth GTA plow-through).")]
        [SerializeField, Range(0f, 1f)] private float pedestrianStabilityPreservation = 0.9f;
        [Tooltip("Seconds to ignore a knocked-down pedestrian's collider so the vehicle doesn't snag or ramp over them.")]
        [SerializeField, Min(0f)] private float knockedPedestrianPassThroughSeconds = 0.65f;

        [Header("GTA Vehicle-vs-Vehicle & Crash Damage")]
        [Tooltip("Extra momentum authority when ramming lighter vehicles (0 = raw PhysX impulse, 1 = heavy GTA ramming).")]
        [SerializeField, Range(0f, 1f)] private float heavyVehicleRamRetention = 0.55f;
        [SerializeField, Min(1f)] private float crashDamageThresholdSpeed = 11.5f;
        [SerializeField, Min(0f)] private float crashDamageMultiplier = 2.1f;
        [SerializeField, Min(0f)] private float maxCrashDamagePerHit = 55f;
        [SerializeField, Min(0.05f)] private float crashDamageCooldownSeconds = 0.65f;
        [Tooltip("Fallback vehicle max HP if this vehicle has no DamageableTarget component yet.")]
        [SerializeField, Min(25f)] private float defaultVehicleMaxHealth = 260f;
        [Tooltip("Automatically add DamageableTarget at runtime if missing so every vehicle has vehicle health.")]
        [SerializeField] private bool autoAddVehicleHealthIfMissing = true;
        [Tooltip("When false (GTA standard), vehicle collisions damage vehicle health instead of the rider's health.")]
        [SerializeField] private bool applyCollisionDamageToDriver = false;
        [SerializeField] private bool applyCollisionDamageToAiVehicles = false;
        [SerializeField] private bool dealCrashDamageOnPedestrians = false;
        [Tooltip("Damage dealt to other vehicles on hard rams, scaled by vehicle mass advantage.")]
        [SerializeField, Min(0f)] private float vehicleRamDamageScale = 1.4f;

        [Header("GTA Motorcycle Crash Ejection")]
        [Tooltip("When enabled (GTA SA style), severe head-on crashes on a motorcycle throw the rider off.")]
        [SerializeField] private bool enableBikeCrashEjection = true;
        [Tooltip("Minimum perpendicular impact speed (m/s) to eject the rider (~18 m/s = 65 km/h head-on). Grazing scrapes will not eject.")]
        [SerializeField, Min(4f)] private float bikeEjectImpactSpeed = 18f;
        [Tooltip("Surface normal Y threshold above which bumps, curbs, and landings do not eject below 1.65x eject speed.")]
        [SerializeField, Range(0f, 1f)] private float bikeEjectMaxGroundNormalY = 0.55f;
        [SerializeField, Min(0f)] private float bikeEjectForwardMultiplier = 0.82f;
        [SerializeField, Min(0f)] private float bikeEjectUpwardVelocity = 5.4f;
        [SerializeField, Min(0f)] private float bikeEjectMinLaunchSpeed = 7.5f;
        [SerializeField, Min(0f)] private float bikeEjectMaxLaunchSpeed = 22f;
        [SerializeField, Min(0f)] private float bikeEjectPlayerDamageScale = 1.65f;
        [SerializeField, Min(0f)] private float bikeEjectMaxPlayerDamage = 48f;
        [SerializeField, Min(0.1f)] private float bikeEjectCooldownSeconds = 1.25f;
        [SerializeField, Min(0f)] private float bikeEjectReenterDelay = 0.9f;
        [SerializeField] private bool ejectOnPedestrianCollision = false;

        [Header("Wheels")]
        [SerializeField] private List<WheelUnit> wheels = new List<WheelUnit>();

        private Rigidbody _rb;
        private DamageableTarget _damageableTarget;
        private PlayerVehicleInteractor _activeDriver;
        private Collider[] _solidColliders;
        private Vector3 _preStepVelocity;
        private Vector3 _preStepAngularVelocity;
        private float _preStepTime = -10f;
        private bool _isDriven;
        private bool _aiControlled;
        private float _aiThrottle;
        private float _aiSteer;
        private bool _aiBrake;
        private float _aiSpeedCapKmh = 36f;
        private float _smoothedSteer;
        private float _smoothedThrottle;
        private float _engineRpm = 900f;
        private int _currentGear = 1;
        private int _lastForwardGear = 1;
        private float _shiftCutTimer;
        private float _lastCrashDamageTime;
        private float _lastEjectTime = -10f;
        private float _currentLeanAngle;
        private float _leanVelocity;
        private float[] _baseSidewaysStiffness;
        private float[] _tireDamageGripScale;
        private Quaternion _steeringForkBaseRot = Quaternion.identity;
        private BreakableVehicleParts _breakableParts;

        public const float IdleRpm = 900f;
        public const float RedlineRpm = 7200f;

        public string VehicleName => vehicleName;
        public float MassKg => _rb != null ? _rb.mass : (overrideMassKg > 0f ? overrideMassKg : 1000f);
        public float KnockedPedestrianPassThroughSeconds => knockedPedestrianPassThroughSeconds;
        public bool IsMotorcycle => isMotorcycle;
        public IReadOnlyList<WheelUnit> Wheels => wheels;
        public Transform RiderSeatAnchor => riderSeatAnchor;
        public Transform LeanVisualPivot => leanVisualPivot;
        public float SteerNormalized => _smoothedSteer;
        public float LeanAngleDeg => _currentLeanAngle;
        public bool IsTucking { get; private set; }
        public bool IsDriven => _isDriven;
        public bool ChangingSeat => _activeDriver && _activeDriver.ChangingSeat;
        public bool IsDestroyed
        {
            get
            {
                if (_damageableTarget == null) _damageableTarget = GetComponent<DamageableTarget>();
                return _damageableTarget != null && _damageableTarget.IsDefeated;
            }
        }
        public bool IsEngineRunning => !IsDestroyed && (_isDriven || _aiControlled);
        public bool IsBraking { get; private set; }
        public bool IsReversing { get; private set; }
        public float ThrottleInput { get; private set; }
        public float EngineRpm => _engineRpm;
        public float VehicleIdleRpm => Mathf.Max(300f, idleRpm);
        public float VehicleRedlineRpm => Mathf.Max(VehicleIdleRpm + 500f, redlineRpm);
        public float GaugeMaxRpm => gaugeMaxRpm > VehicleRedlineRpm
            ? gaugeMaxRpm
            : Mathf.Ceil((VehicleRedlineRpm * 1.12f) / 500f) * 500f;
        public int ForwardGearCount => Mathf.Clamp(forwardGearCount, 3, 6);
        public float RpmNormalized => Mathf.InverseLerp(VehicleIdleRpm, VehicleRedlineRpm, _engineRpm);
        public float GaugeRpmNormalized => Mathf.Clamp01(_engineRpm / Mathf.Max(1000f, GaugeMaxRpm));
        public int CurrentGear => _currentGear;
        public bool IsShifting => _shiftCutTimer > 0f;
        public float LateralSlipAmount { get; private set; }
        public Transform CameraTarget => cameraTarget != null ? cameraTarget : transform;
        public float SpeedKmh => _rb != null ? _rb.linearVelocity.magnitude * 3.6f : 0f;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _engineRpm = VehicleIdleRpm;
            if (overrideMassKg > 0f)
            {
                _rb.mass = overrideMassKg;
            }
            _rb.centerOfMass += centerOfMassOffset;

            _damageableTarget = GetComponent<DamageableTarget>();
            _breakableParts = GetComponent<BreakableVehicleParts>();
            if (steeringForkPivot != null)
            {
                _steeringForkBaseRot = steeringForkPivot.localRotation;
            }
            if (_damageableTarget == null && autoAddVehicleHealthIfMissing)
            {
                _damageableTarget = gameObject.AddComponent<DamageableTarget>();
                _damageableTarget.Configure(defaultVehicleMaxHealth, true, false);
            }
            if (_damageableTarget != null && GetComponent<VehicleDamageVfx>() == null)
            {
                gameObject.AddComponent<VehicleDamageVfx>();
            }

            List<Collider> solids = new List<Collider>(8);
            foreach (Collider col in GetComponentsInChildren<Collider>(true))
            {
                if (col != null && !(col is WheelCollider))
                {
                    solids.Add(col);
                }
            }
            _solidColliders = solids.ToArray();

            _baseSidewaysStiffness = new float[wheels.Count];
            _tireDamageGripScale = new float[wheels.Count];
            for (int i = 0; i < wheels.Count; i++)
            {
                _tireDamageGripScale[i] = 1f;
                if (wheels[i].collider != null)
                {
                    if (isMotorcycle)
                    {
                        // Plush, well-damped GTA motorcycle suspension & snappy tire grip (preserves manual position/radius).
                        WheelCollider wc = wheels[i].collider;
                        JointSpring js = wc.suspensionSpring;
                        js.spring = 18000f;
                        js.damper = 2600f;
                        js.targetPosition = 0.45f;
                        wc.suspensionSpring = js;

                        WheelFrictionCurve fwd = wc.forwardFriction;
                        fwd.stiffness = 1.85f;
                        wc.forwardFriction = fwd;

                        WheelFrictionCurve side = wc.sidewaysFriction;
                        side.stiffness = 3.2f;
                        side.extremumSlip = 0.25f;
                        wc.sidewaysFriction = side;
                    }

                    _baseSidewaysStiffness[i] = wheels[i].collider.sidewaysFriction.stiffness;
                    wheels[i].collider.wheelDampingRate = 0.06f;
                }
                else
                {
                    _baseSidewaysStiffness[i] = 1.2f;
                }
            }
        }

        private void OnValidate()
        {
            if (overrideMassKg > 0f)
            {
                Rigidbody rb = GetComponent<Rigidbody>();
                if (rb != null) rb.mass = overrideMassKg;
            }
        }

        public Collider[] GetSolidColliders() => _solidColliders;

        public void SetDriven(bool driven, PlayerVehicleInteractor driver = null)
        {
            if (driven && IsDestroyed)
            {
                return;
            }

            _isDriven = driven;
            if (driven)
            {
                _activeDriver = driver;
                _aiControlled = false;
                if (_rb != null) _rb.linearDamping = 0.02f;
            }
            else
            {
                _activeDriver = null;
                if (!_aiControlled)
                {
                    if (_rb != null) _rb.linearDamping = 0.08f;
                    ApplyIdleParkingBrake();
                }
            }
        }

        public void NotifyDestroyed()
        {
            _aiControlled = false;
            _aiThrottle = 0f;
            _aiSteer = 0f;
            _aiBrake = true;
            _engineRpm = 0f;
            _currentGear = 0;

            if (_activeDriver != null)
            {
                PlayerVehicleInteractor driver = _activeDriver;
                _activeDriver = null;
                driver.ForceExitForRespawn();
            }
            else
            {
                _isDriven = false;
                ApplyIdleParkingBrake();
            }
        }

        public void SetAIInput(bool active, float throttle, float steer, bool brake, float speedCapKmh = 36f)
        {
            if (IsDestroyed)
            {
                _aiControlled = false;
                _aiThrottle = 0f;
                _aiSteer = 0f;
                _aiBrake = true;
                return;
            }

            if (_isDriven)
            {
                _aiControlled = false;
                return;
            }

            _aiControlled = active;
            _aiThrottle = Mathf.Clamp(throttle, -1f, 1f);
            _aiSteer = Mathf.Clamp(steer, -1f, 1f);
            _aiBrake = brake;
            _aiSpeedCapKmh = speedCapKmh;
        }

        public Vector3 GetSafeExitPosition()
        {
            if (exitPointLeft != null && !IsExitBlocked(exitPointLeft.position))
            {
                return exitPointLeft.position;
            }

            if (exitPointRight != null && !IsExitBlocked(exitPointRight.position))
            {
                return exitPointRight.position;
            }

            return transform.position + Vector3.up * 1.5f;
        }

        private readonly Collider[] _overlapBuffer = new Collider[8];

        private bool IsExitBlocked(Vector3 candidate)
        {
            int count = Physics.OverlapSphereNonAlloc(
                candidate + Vector3.up * 0.95f,
                0.4f,
                _overlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                return true;
            }

            return false;
        }

        private void FixedUpdate()
        {
            if (_rb == null)
            {
                return;
            }

            if (!WorldChunkStreamer.IsInitialLoadDone)
            {
                if (!_rb.isKinematic) _rb.isKinematic = true;
                return;
            }

            if (_rb.isKinematic)
            {
                _rb.isKinematic = false;
            }

            if (IsDestroyed)
            {
                IsBraking = false;
                IsReversing = false;
                IsTucking = false;
                ThrottleInput = 0f;
                _smoothedThrottle = 0f;
                _shiftCutTimer = 0f;
                _isDriven = false;
                _aiControlled = false;
                _lastForwardGear = 1;
                LateralSlipAmount = 0f;
                _engineRpm = 0f;
                _currentGear = 0;
                ApplyIdleParkingBrake();
                SyncWheelVisuals();
                RecordPreStepMotion();
                return;
            }

            if ((!_isDriven && !_aiControlled) || ChangingSeat)
            {
                IsBraking = false;
                IsReversing = false;
                IsTucking = false;
                ThrottleInput = 0f;
                _smoothedThrottle = 0f;
                _shiftCutTimer = 0f;
                _lastForwardGear = 1;
                LateralSlipAmount = 0f;
                _engineRpm = Mathf.Lerp(_engineRpm, VehicleIdleRpm, Time.fixedDeltaTime * 5f);
                _currentGear = 0;
                ApplyIdleParkingBrake();
                if (isMotorcycle)
                {
                    ApplyMotorcycleStabilization(0f, 0f, false, false, true);
                }
                SyncWheelVisuals();
                RecordPreStepMotion();
                return;
            }

            float throttle;
            float steer;
            bool handbrake;
            float activeMaxSpeed = maxSpeedKmh;

            if (_isDriven)
            {
                ReadDrivingInput(out throttle, out steer, out handbrake);
                Keyboard kb = Keyboard.current;
                IsTucking = isMotorcycle && kb != null && kb.leftShiftKey.isPressed && throttle > 0.2f;
                if (IsTucking)
                {
                    activeMaxSpeed *= 1.12f;
                }
            }
            else
            {
                IsTucking = false;
                throttle = _aiThrottle;
                steer = _aiSteer;
                handbrake = _aiBrake;
                activeMaxSpeed = Mathf.Min(maxSpeedKmh, _aiSpeedCapKmh);
            }

            ThrottleInput = throttle;
            float throttleRate = Mathf.Abs(throttle) < 0.05f ? 12f : 6.5f * driveInertia;
            _smoothedThrottle = Mathf.MoveTowards(_smoothedThrottle, throttle, Time.fixedDeltaTime * throttleRate);

            _smoothedSteer = Mathf.MoveTowards(_smoothedSteer, steer, Time.fixedDeltaTime * Mathf.Max(1f, steerResponseSpeed));

            float speedKmh = _rb.linearVelocity.magnitude * 3.6f;
            float forwardDot = Vector3.Dot(_rb.linearVelocity, transform.forward);
            float rightDot = Mathf.Abs(Vector3.Dot(_rb.linearVelocity, transform.right));
            LateralSlipAmount = speedKmh > 12f ? Mathf.Clamp01(rightDot / 7f) : 0f;
            if (handbrake && speedKmh > 10f) LateralSlipAmount = Mathf.Max(LateralSlipAmount, 0.85f);

            // Speed-sensitive steering keeps high-speed driving controllable.
            float speedFactor = Mathf.Clamp01(speedKmh / Mathf.Max(20f, maxSpeedKmh));
            float activeSteer = Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, speedFactor) * _smoothedSteer;

            bool braking = _aiControlled && _aiBrake;
            bool reversing = false;
            float appliedMotor = 0f;

            if (!braking && throttle > 0.05f)
            {
                if (forwardDot < -0.5f)
                {
                    braking = true;
                }
                else
                {
                    float curveScale = ComputePowerCurveScale(speedKmh, activeMaxSpeed);
                    appliedMotor = Mathf.Max(0f, _smoothedThrottle) * motorTorque * curveScale;
                }
            }
            else if (!braking && throttle < -0.05f)
            {
                if (forwardDot > 0.25f)
                {
                    braking = true;
                }
                else
                {
                    reversing = true;
                    float revCap = activeMaxSpeed * 0.45f;
                    float revCurve = ComputePowerCurveScale(speedKmh, revCap);
                    appliedMotor = Mathf.Min(0f, _smoothedThrottle) * (motorTorque * 0.7f) * revCurve;
                }
            }

            IsBraking = braking || handbrake;
            IsReversing = reversing;
            UpdateRpmAndGear(speedKmh, throttle, reversing);

            if (_shiftCutTimer > 0f)
            {
                _shiftCutTimer = Mathf.Max(0f, _shiftCutTimer - Time.fixedDeltaTime);
                if (appliedMotor > 0.01f)
                {
                    appliedMotor *= 0.22f;
                }
            }

            // GTA Hill-Climb Low-End Torque Boost for steep Western Ghats / Churam hairpins.
            if (appliedMotor > 0.01f && transform.forward.y > 0.07f && speedKmh < 42f)
            {
                float climbBoost = 1f + Mathf.Clamp01(transform.forward.y * 2.5f) * 0.55f;
                appliedMotor *= climbBoost;
            }

            if (IsTucking && appliedMotor > 0.01f)
            {
                appliedMotor *= 1.15f;
            }

            bool isDrifting = _isDriven && handbrake && speedKmh > 14f;
            int groundedWheels = 0;

            for (int i = 0; i < wheels.Count; i++)
            {
                WheelUnit wheel = wheels[i];
                if (wheel.collider == null) continue;

                if (wheel.collider.isGrounded) groundedWheels++;

                if (wheel.steerable)
                {
                    wheel.collider.steerAngle = activeSteer;
                }

                wheel.collider.motorTorque = wheel.motorized ? appliedMotor : 0f;

                // GTA Handbrake Drift + Popped Tire Grip Loss
                if (_baseSidewaysStiffness != null && i < _baseSidewaysStiffness.Length)
                {
                    WheelFrictionCurve side = wheel.collider.sidewaysFriction;
                    float baseStiff = _baseSidewaysStiffness[i];
                    float tireScale = (_tireDamageGripScale != null && i < _tireDamageGripScale.Length) ? _tireDamageGripScale[i] : 1f;
                    float targetStiff = (isDrifting && wheel.handbrake)
                        ? baseStiff * tireScale * (isMotorcycle ? 0.34f : 0.36f)
                        : baseStiff * tireScale;
                    side.stiffness = Mathf.Lerp(side.stiffness, targetStiff, Time.fixedDeltaTime * 12f);
                    wheel.collider.sidewaysFriction = side;
                }

                if (handbrake && wheel.handbrake)
                {
                    wheel.collider.brakeTorque = isDrifting ? brakeTorque * 0.45f : brakeTorque * 1.4f;
                }
                else if (braking)
                {
                    wheel.collider.brakeTorque = brakeTorque;
                }
                else
                {
                    wheel.collider.brakeTorque = 0f;
                }
            }

            // Crisp GTA handbrake yaw kick so powerslides initiate cleanly.
            if (isDrifting && Mathf.Abs(_smoothedSteer) > 0.1f && groundedWheels > 0)
            {
                _rb.AddTorque(transform.up * (_smoothedSteer * _rb.mass * (isMotorcycle ? 2.6f : 2.1f)));
            }

            // GTA mid-air pitch/roll stunt control when airborne off ramps or hills.
            if (_isDriven && groundedWheels == 0)
            {
                _rb.AddTorque(transform.right * (throttle * _rb.mass * 1.8f));
                _rb.AddTorque(transform.forward * (-steer * _rb.mass * 1.6f));
            }

            // Anti-roll stabilization & downforce keep 3-wheelers, bikes, and cars planted in corners.
            if (isMotorcycle)
            {
                ApplyMotorcycleStabilization(speedKmh, throttle, braking, handbrake, false);
            }
            else
            {
                // Anti-roll spring-damper: allows realistic corner lean & off-road flex without rolling over from turning.
                float rollTilt = Vector3.Dot(transform.right, Vector3.up);
                float rollVel = Vector3.Dot(_rb.angularVelocity, transform.forward);
                float rollStiffness = Mathf.Max(14f, antiRollTorque * 6.5f);
                float rollDamper = rollStiffness * 0.28f;
                _rb.AddTorque(transform.forward * (-rollTilt * _rb.mass * rollStiffness - rollVel * _rb.mass * rollDamper));

                // Extra anti-tipping guard when grounded so high-speed turns never flip the vehicle sideways.
                if (groundedWheels > 0 && Mathf.Abs(rollTilt) > 0.20f)
                {
                    _rb.AddTorque(transform.forward * (-rollTilt * _rb.mass * 36f));
                }

                // GTA-style flip recovery when holding A/D while tipped on side/roof.
                if (_isDriven && Vector3.Dot(transform.up, Vector3.up) < 0.25f && Mathf.Abs(steer) > 0.1f)
                {
                    _rb.AddTorque(transform.forward * (-steer * _rb.mass * 4.5f));
                }
            }

            if (steeringForkPivot != null)
            {
                steeringForkPivot.localRotation = _steeringForkBaseRot * Quaternion.Euler(0f, activeSteer, 0f);
            }

            _rb.AddForce(-transform.up * (downforce * _rb.linearVelocity.magnitude));
            ApplyAeroDrag(activeMaxSpeed, groundedWheels);
            SyncWheelVisuals();
            RecordPreStepMotion();
        }

        private float ComputePowerCurveScale(float speedKmh, float activeMax)
        {
            float maxRef = Mathf.Max(15f, activeMax);
            float speedRatio = Mathf.Clamp01(speedKmh / maxRef);
            float curveT = Mathf.Pow(speedRatio, powerCurveExponent);
            float torqueCurve = Mathf.Lerp(lowGearTorqueBoost, topSpeedTorqueScale, curveT);
            float softTopFade = 1f - Mathf.InverseLerp(maxRef - 4f, maxRef + 4f, speedKmh);
            return torqueCurve * softTopFade;
        }

        private void ApplyAeroDrag(float activeMax, int groundedWheels)
        {
            if (aeroDragMultiplier <= 0f || _rb.linearVelocity.sqrMagnitude < 0.25f) return;

            float speedMs = _rb.linearVelocity.magnitude;
            float maxMs = Mathf.Max(5f, activeMax / 3.6f);
            float ratio = speedMs / maxMs;
            float airFactor = groundedWheels > 0 ? 1f : 0.30f;
            float dragDecel = aeroDragMultiplier * 1.15f * ratio * ratio * airFactor;
            _rb.AddForce(-(_rb.linearVelocity / speedMs) * (_rb.mass * dragDecel));
        }

        private void RecordPreStepMotion()
        {
            if (_rb == null || _rb.isKinematic) return;
            _preStepVelocity = _rb.linearVelocity;
            _preStepAngularVelocity = _rb.angularVelocity;
            _preStepTime = Time.fixedTime;
        }

        private void ApplyMotorcycleStabilization(float speedKmh, float throttle, bool braking, bool handbrake, bool parked)
        {
            // Strong gyroscopic upright spring-damper keeps 2-wheel physics stable over bumps & landings.
            float rollTilt = Vector3.Dot(transform.right, Vector3.up);
            float rollVel = Vector3.Dot(_rb.angularVelocity, transform.forward);
            _rb.AddTorque(transform.forward * (-rollTilt * _rb.mass * 38f - rollVel * _rb.mass * 8.0f));

            // Gentle pitch damping so suspension landings feel weighty without bouncing.
            float pitchVel = Vector3.Dot(_rb.angularVelocity, transform.right);
            _rb.AddTorque(-transform.right * (pitchVel * _rb.mass * 2.2f));

            if (!parked)
            {
                Keyboard kb = Keyboard.current;
                bool wheelieInput = _isDriven && kb != null && kb.leftCtrlKey.isPressed && throttle > 0.25f;
                float noseUp = Vector3.Dot(transform.forward, Vector3.up);

                // Controlled GTA SA/IV wheelie (caps ~26° so it holds without flipping backwards) & fork-dive stoppie.
                if (wheelieInput && speedKmh < 90f && noseUp < 0.44f)
                {
                    _rb.AddTorque(-transform.right * (_rb.mass * wheelieTorque * 0.34f));
                }
                else if (throttle > 0.45f && speedKmh < 55f && noseUp < 0.18f)
                {
                    float launchBoost = IsTucking ? 0.4f : 1.0f;
                    _rb.AddTorque(-transform.right * (_rb.mass * wheelieTorque * throttle * launchBoost * 0.12f));
                }
                else if (braking && speedKmh > 18f && noseUp > -0.22f)
                {
                    _rb.AddTorque(transform.right * (_rb.mass * stoppieTorque * 0.14f));
                }

                // Crisp GTA motorcycle carving without sideways sliding: gentle yaw + lateral slip damping.
                if (!handbrake)
                {
                    float sideVel = Vector3.Dot(_rb.linearVelocity, transform.right);
                    _rb.AddForce(-transform.right * (sideVel * _rb.mass * 4.5f));
                }

                if (Mathf.Abs(_smoothedSteer) > 0.06f && speedKmh > 4f)
                {
                    float speedT = Mathf.Clamp01(speedKmh / 55f);
                    float yawAssist = handbrake ? 2.6f : Mathf.Lerp(0.95f, 0.38f, speedT);
                    _rb.AddTorque(transform.up * (_smoothedSteer * _rb.mass * yawAssist));
                }
            }

            if (leanVisualPivot != null)
            {
                float speedLeanT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(speedKmh / Mathf.Max(10f, leanFullSpeedKmh)));
                float targetLean = parked
                    ? -5.5f
                    : -_smoothedSteer * maxLeanAngle * speedLeanT;
                float smoothTime = Mathf.Clamp(1.1f / Mathf.Max(0.5f, leanSpeed), 0.06f, 0.6f);
                if (parked) smoothTime *= 1.3f;
                _currentLeanAngle = Mathf.SmoothDamp(_currentLeanAngle, targetLean, ref _leanVelocity, smoothTime, 180f, Time.fixedDeltaTime);
                leanVisualPivot.localRotation = Quaternion.Euler(0f, 0f, _currentLeanAngle);
            }
        }

        private void UpdateRpmAndGear(float speedKmh, float throttle, bool reversing)
        {
            float idle = VehicleIdleRpm;
            float redline = VehicleRedlineRpm;
            float rpmSpan = redline - idle;

            if (reversing)
            {
                _currentGear = -1;
                float revNorm = Mathf.Clamp01(speedKmh / Mathf.Max(15f, maxSpeedKmh * 0.4f));
                float targetRpm = Mathf.Lerp(idle + rpmSpan * 0.05f, idle + rpmSpan * 0.78f, revNorm) + Mathf.Abs(throttle) * (rpmSpan * 0.10f);
                _engineRpm = Mathf.Lerp(_engineRpm, Mathf.Clamp(targetRpm, idle, redline), Time.fixedDeltaTime * 8f * rpmResponseScale);
                return;
            }

            if (speedKmh < 1.2f && Mathf.Abs(throttle) < 0.05f)
            {
                _lastForwardGear = 1;
                _currentGear = 1;
                _engineRpm = Mathf.Lerp(_engineRpm, idle, Time.fixedDeltaTime * 7f * rpmResponseScale);
                return;
            }

            // Dynamic N-speed (3..6 gears) automatic transmission with hysteresis & upshift clutch pause.
            int totalGears = ForwardGearCount;
            float normSpeed = Mathf.Clamp01(speedKmh / Mathf.Max(20f, maxSpeedKmh));
            int gear = Mathf.Clamp(_lastForwardGear, 1, totalGears);

            float prevUp = gear > 1 ? GetGearUpshiftNorm(gear - 1, totalGears) : 0f;
            float nextUp = gear < totalGears ? GetGearUpshiftNorm(gear, totalGears) : 1.05f;
            float downThreshold = gear > 1 ? Mathf.Max(prevUp * 0.55f, prevUp - 0.055f) : -1f;

            if (gear < totalGears && normSpeed >= nextUp)
            {
                gear++;
            }
            else if (gear > 1 && normSpeed < downThreshold)
            {
                gear--;
            }

            if (gear > _lastForwardGear && throttle > 0.25f && gearShiftDuration > 0.01f)
            {
                _shiftCutTimer = gearShiftDuration;
            }
            _lastForwardGear = gear;
            _currentGear = gear;

            float curUp = gear < totalGears ? GetGearUpshiftNorm(gear, totalGears) : 1.04f;
            float curPrevUp = gear > 1 ? GetGearUpshiftNorm(gear - 1, totalGears) : 0f;

            // Lower gears start near idle; higher gears drop to upshiftRpmDropFloor of the RPM band on upshift.
            float gearFloorT = gear == 1 ? 0.05f : upshiftRpmDropFloor;
            float inGearRaw = Mathf.InverseLerp(curPrevUp, curUp, normSpeed);
            float gearT = Mathf.Lerp(gearFloorT, 0.96f, inGearRaw);

            float loadRev = _shiftCutTimer > 0f ? -(rpmSpan * 0.10f) : Mathf.Max(0f, throttle) * (rpmSpan * 0.13f);
            float desiredRpm = idle + rpmSpan * gearT + loadRev;

            float rpmRate = _shiftCutTimer > 0f ? 16f : 7f * rpmResponseScale;
            _engineRpm = Mathf.Lerp(_engineRpm, Mathf.Clamp(desiredRpm, idle, redline), Time.fixedDeltaTime * rpmRate);
        }

        private float GetGearUpshiftNorm(int gearIndex, int totalGears)
        {
            if (totalGears <= 1 || gearIndex >= totalGears) return 1.04f;
            float frac = gearIndex / (float)(totalGears - 1);
            return Mathf.Pow(frac, 0.92f) * topGearShiftRatio;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_rb == null || _rb.isKinematic) return;

            PedestrianNPC npc = collision.collider.GetComponentInParent<PedestrianNPC>();
            if (npc != null)
            {
                ApplyPedestrianMomentumPassthrough(npc);
                if (isMotorcycle && enableBikeCrashEjection && ejectOnPedestrianCollision && _isDriven)
                {
                    TryEjectMotorcycleRider(collision);
                }
                if (!dealCrashDamageOnPedestrians) return;
            }
            else if (collision.rigidbody != null && !collision.rigidbody.isKinematic)
            {
                ApplyHeavyVehicleRamMomentum(collision.rigidbody);
            }

            if (isMotorcycle && enableBikeCrashEjection && _isDriven && npc == null)
            {
                TryEjectMotorcycleRider(collision);
            }

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (npc == null && _breakableParts != null && impactSpeed >= 8.5f)
            {
                _breakableParts.NotifyCollision(collision, impactSpeed);
            }

            if ((!_isDriven && !applyCollisionDamageToAiVehicles) || Time.time - _lastCrashDamageTime < crashDamageCooldownSeconds) return;

            if (impactSpeed < crashDamageThresholdSpeed * 0.9f) return;

            if (collision.contactCount > 0 && Mathf.Abs(collision.GetContact(0).normal.y) > 0.75f && impactSpeed < 16f)
            {
                return;
            }

            Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : collision.transform.position;
            Vector3 hitDir = _preStepVelocity.sqrMagnitude > 0.1f ? _preStepVelocity.normalized : transform.forward;

            // Mass-scaled ramming damage to other dynamic vehicles when rammed hard by the player.
            if (_isDriven && npc == null && vehicleRamDamageScale > 0f)
            {
                DamageableTarget otherDmg = collision.collider.GetComponentInParent<DamageableTarget>();
                if (otherDmg != null && !otherDmg.IsDefeated)
                {
                    float otherMass = collision.rigidbody != null && !collision.rigidbody.isKinematic
                        ? Mathf.Max(50f, collision.rigidbody.mass)
                        : _rb.mass;
                    float advantage = Mathf.Clamp(_rb.mass / otherMass, 0.25f, 3.0f);
                    float ramDamage = (impactSpeed - crashDamageThresholdSpeed * 0.85f) * vehicleRamDamageScale * advantage;
                    if (ramDamage >= 4f)
                    {
                        otherDmg.TakeDamage(ramDamage, hitPt, hitDir, true);
                    }
                }
            }

            // Mass-scaled crash damage: a 6500 kg bus hitting a 480 kg auto takes minimal vehicle impact.
            float massImpactFactor = 1f;
            if (collision.rigidbody != null && !collision.rigidbody.isKinematic)
            {
                float otherMass = Mathf.Max(1f, collision.rigidbody.mass);
                massImpactFactor = Mathf.Clamp01((2f * otherMass) / (_rb.mass + otherMass));
            }
            float effectiveImpactSpeed = impactSpeed * Mathf.Lerp(0.35f, 1f, massImpactFactor);
            if (effectiveImpactSpeed < crashDamageThresholdSpeed) return;

            _lastCrashDamageTime = Time.time;
            float damage = Mathf.Clamp((effectiveImpactSpeed - crashDamageThresholdSpeed) * crashDamageMultiplier, 3f, maxCrashDamagePerHit);

            if (_damageableTarget == null) _damageableTarget = GetComponent<DamageableTarget>();
            if (_damageableTarget != null && !_damageableTarget.IsDefeated)
            {
                _damageableTarget.TakeDamage(damage, hitPt, -hitDir, fromPlayer: false);
            }

            if (applyCollisionDamageToDriver && _isDriven)
            {
                PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
                if (stats != null && !stats.IsIncapacitated)
                {
                    stats.ApplyDamage(damage);
                }
            }
        }

        private void TryEjectMotorcycleRider(Collision collision)
        {
            if (Time.time - _lastEjectTime < bikeEjectCooldownSeconds) return;

            float impactSpeed = collision.relativeVelocity.magnitude;
            if (impactSpeed < bikeEjectImpactSpeed) return;

            // Measure perpendicular impact across contacts so side-swipes/grazes keep the rider on the bike.
            float maxNormalImpact = 0f;
            float bestNormalY = 0f;
            int contactCount = collision.contactCount;
            for (int i = 0; i < contactCount; i++)
            {
                ContactPoint cp = collision.GetContact(i);
                float normalImpact = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, cp.normal));
                if (normalImpact > maxNormalImpact)
                {
                    maxNormalImpact = normalImpact;
                    bestNormalY = Mathf.Abs(cp.normal.y);
                }
            }

            if (contactCount > 0 && maxNormalImpact < bikeEjectImpactSpeed)
            {
                return;
            }

            if (contactCount > 0 && bestNormalY > bikeEjectMaxGroundNormalY && maxNormalImpact < bikeEjectImpactSpeed * 1.65f)
            {
                return;
            }

            if (collision.rigidbody != null && !collision.rigidbody.isKinematic)
            {
                float otherMass = Mathf.Max(20f, collision.rigidbody.mass);
                float massFactor = Mathf.Clamp01((2f * otherMass) / (_rb.mass + otherMass));
                if (maxNormalImpact * Mathf.Lerp(0.45f, 1f, massFactor) < bikeEjectImpactSpeed)
                {
                    return;
                }
            }

            PlayerVehicleInteractor driver = _activeDriver;
            if (driver == null)
            {
                PlayerVehicleInteractor found = FindAnyObjectByType<PlayerVehicleInteractor>();
                if (found != null && found.CurrentVehicle == this)
                {
                    driver = found;
                }
            }
            if (driver == null) return;

            _lastEjectTime = Time.time;

            Vector3 carryVel = _preStepVelocity.sqrMagnitude > 1f ? _preStepVelocity : transform.forward * impactSpeed;
            Vector3 horizCarry = new Vector3(carryVel.x, 0f, carryVel.z);
            if (horizCarry.sqrMagnitude < 0.25f)
            {
                horizCarry = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized * impactSpeed;
            }

            float horizSpeed = Mathf.Clamp(horizCarry.magnitude * bikeEjectForwardMultiplier, bikeEjectMinLaunchSpeed, bikeEjectMaxLaunchSpeed);
            Vector3 launchVelocity = horizCarry.normalized * horizSpeed + Vector3.up * bikeEjectUpwardVelocity;

            float riderDamage = Mathf.Clamp((impactSpeed - bikeEjectImpactSpeed) * bikeEjectPlayerDamageScale + 6f, 6f, bikeEjectMaxPlayerDamage);

            // Also apply vehicle crash damage to the bike itself.
            float bikeDamage = Mathf.Clamp((impactSpeed - crashDamageThresholdSpeed) * crashDamageMultiplier, 4f, maxCrashDamagePerHit);
            if (_damageableTarget == null) _damageableTarget = GetComponent<DamageableTarget>();
            if (_damageableTarget != null && !_damageableTarget.IsDefeated)
            {
                Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
                _damageableTarget.TakeDamage(bikeDamage, hitPt, -horizCarry.normalized, fromPlayer: false);
            }

            driver.EjectFromVehicle(launchVelocity, riderDamage, bikeEjectReenterDelay);
        }

        private void ApplyPedestrianMomentumPassthrough(PedestrianNPC npc)
        {
            if (Time.fixedTime - _preStepTime > Time.fixedDeltaTime * 2f) return;

            float preSpeed = _preStepVelocity.magnitude;
            if (preSpeed < 0.5f) return;

            float effectiveNpcMass = Mathf.Max(10f, npc.BodyMassKg) * Mathf.Max(0f, pedestrianResistanceScale);
            float retention = Mathf.Clamp(_rb.mass / Mathf.Max(1f, _rb.mass + effectiveNpcMass), minPedestrianMomentumRetention, 1f);

            Vector3 dir = _preStepVelocity / preSpeed;
            float currentForward = Vector3.Dot(_rb.linearVelocity, dir);
            float targetForward = preSpeed * retention;
            if (currentForward < targetForward)
            {
                Vector3 idealVel = _preStepVelocity * retention;
                idealVel.y = Mathf.Min(_rb.linearVelocity.y, _preStepVelocity.y);
                _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, idealVel, Mathf.Max(0.85f, pedestrianStabilityPreservation));
            }

            _rb.angularVelocity = Vector3.Lerp(_rb.angularVelocity, _preStepAngularVelocity, pedestrianStabilityPreservation);

            if (preSpeed * 3.6f >= npc.VehicleKnockdownSpeedKmh || npc.IsKnockedDown)
            {
                npc.IgnoreVehicleTemporarily(this, knockedPedestrianPassThroughSeconds);
            }
        }

        private void ApplyHeavyVehicleRamMomentum(Rigidbody otherRb)
        {
            if (heavyVehicleRamRetention <= 0f) return;
            if (Time.fixedTime - _preStepTime > Time.fixedDeltaTime * 2f) return;
            if (_rb.mass <= otherRb.mass * 1.35f) return;

            float preSpeed = _preStepVelocity.magnitude;
            if (preSpeed < 2f) return;

            float massRatio = Mathf.Clamp(_rb.mass / (_rb.mass + otherRb.mass), 0.5f, 0.99f);
            Vector3 dir = _preStepVelocity / preSpeed;
            float currentForward = Vector3.Dot(_rb.linearVelocity, dir);
            float targetForward = preSpeed * massRatio;
            if (currentForward < targetForward)
            {
                Vector3 idealVel = _preStepVelocity * massRatio;
                idealVel.y = Mathf.Min(_rb.linearVelocity.y, _preStepVelocity.y);
                _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, idealVel, heavyVehicleRamRetention * 0.65f);
            }
        }

        private void ApplyIdleParkingBrake()
        {
            foreach (WheelUnit wheel in wheels)
            {
                if (wheel.collider == null) continue;
                wheel.collider.motorTorque = 0f;
                wheel.collider.steerAngle = 0f;
                wheel.collider.brakeTorque = 350f;
            }
        }

        public void SetWheelTireDamaged(int wheelIndex, float sidewaysGripScale)
        {
            if (_tireDamageGripScale == null || wheelIndex < 0 || wheelIndex >= _tireDamageGripScale.Length) return;
            _tireDamageGripScale[wheelIndex] = Mathf.Clamp(sidewaysGripScale, 0.1f, 1f);
        }

        private void SyncWheelVisuals()
        {
            foreach (WheelUnit wheel in wheels)
            {
                if (wheel.collider == null || wheel.visualTransform == null) continue;
                wheel.collider.GetWorldPose(out Vector3 pos, out Quaternion rot);
                if (isMotorcycle && Mathf.Abs(_currentLeanAngle) > 0.01f)
                {
                    rot = Quaternion.AngleAxis(_currentLeanAngle, transform.forward) * rot;
                    pos += transform.right * (-Mathf.Sin(_currentLeanAngle * Mathf.Deg2Rad) * wheel.collider.radius * 0.85f);
                }
                wheel.visualTransform.position = pos;
                wheel.visualTransform.rotation = rot;
            }
        }

        private static void ReadDrivingInput(out float throttle, out float steer, out bool handbrake)
        {
            throttle = 0f;
            steer = 0f;
            handbrake = false;

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steer += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steer -= 1f;
            handbrake = kb.spaceKey.isPressed;
        }
    }
}
