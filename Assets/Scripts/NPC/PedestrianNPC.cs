using System;
using System.Collections.Generic;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.NPC
{
    /// <summary>
    /// Lightweight pedestrian NPC with procedural walk cycle, sidewalk following,
    /// vehicle dodge/reaction, real human body mass, and GTA-style knockdown physics on impact.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public partial class PedestrianNPC : MonoBehaviour
    {
        [Header("Movement & Limbs")]
        [SerializeField] private float walkSpeed = 1.55f;
        [SerializeField] private float turnSpeed = 7f;
        [SerializeField] private float waypointRadius = 1.4f;
        [SerializeField] private Transform leftLegPivot;
        [SerializeField] private Transform rightLegPivot;
        [SerializeField] private Transform leftArmPivot;
        [SerializeField] private Transform rightArmPivot;

        [Header("GTA Body Weight & Physics")]
        [Tooltip("Real human body mass in kg used by PhysX during collisions (default 72 kg).")]
        [SerializeField, Min(10f)] private float bodyMassKg = 72f;
        [Tooltip("Keep dynamic Rigidbody active while walking so vehicles never collide with an infinite-mass kinematic wall.")]
        [SerializeField] private bool dynamicWhileWalking = true;
        [SerializeField, Min(0f)] private float walkingDamping = 4.5f;
        [SerializeField, Min(0f)] private float knockedDownDamping = 0.6f;
        [SerializeField, Min(0f)] private float knockedDownAngularDamping = 1.2f;

        [Header("GTA Vehicle Impact & Knockdown")]
        [Tooltip("Vehicle must be moving at least this fast (km/h) to trigger a knockdown or hit-and-run.")]
        [SerializeField, Min(0f)] private float minMovingVehicleSpeedKmh = 2.5f;
        [Tooltip("Effective impact speed (km/h) required to knock the pedestrian down.")]
        [SerializeField, Min(0f)] private float vehicleKnockdownSpeedKmh = 6f;
        [Tooltip("Minimum vehicle speed (km/h) to gently nudge/stagger the pedestrian without knockdown.")]
        [SerializeField, Min(0f)] private float minNudgeSpeedKmh = 1.5f;
        [SerializeField, Min(0f)] private float nudgeStaggerDuration = 0.2f;
        [SerializeField, Min(0f)] private float speedToImpulseScale = 0.34f;
        [SerializeField, Min(0f)] private float minKnockdownImpulse = 3.5f;
        [SerializeField, Min(0f)] private float maxKnockdownImpulse = 16f;
        [SerializeField, Range(0f, 1.5f)] private float massRatioImpulseBonus = 0.35f;
        [SerializeField, Range(0f, 1.5f)] private float knockdownUpwardLift = 0.55f;
        [SerializeField, Min(0f)] private float knockdownTumbleTorque = 9f;
        [SerializeField, Min(0.5f)] private float knockdownRecycleDelay = 4.5f;
        [SerializeField, Min(0)] private int hitAndRunWantedLevel = 1;

        [Header("Panic & Flee")]
        [SerializeField, Min(0.5f)] private float panicDuration = 6.5f;
        [SerializeField, Min(1f)] private float panicSpeedMultiplier = 2.55f;

        private struct IgnoredColliderEntry
        {
            public Collider collider;
            public float restoreTime;
        }

        private PedestrianWalkNetwork _network;
        private Rigidbody _rb;
        private Collider _selfCollider;
        private int _pathIndex;
        private int _pointIndex;
        private int _direction = 1;
        private float _walkPhase;
        private float _lateralJitter;
        private bool _knockedDown;
        private float _knockdownTimer;
        private float _panicTimer;
        private Vector3 _fleeDir;
        private bool _hasMoveIntent;
        private Vector3 _desiredMoveDir;
        private float _desiredMoveSpeed;
        private float _desiredTurnSpeed;
        private float _bumpStaggerUntil;
        private readonly RaycastHit[] _groundHits = new RaycastHit[6];
        private readonly List<IgnoredColliderEntry> _ignoredColliders = new List<IgnoredColliderEntry>(8);

        public float BodyMassKg => bodyMassKg;
        public float VehicleKnockdownSpeedKmh => vehicleKnockdownSpeedKmh;

        private static Vector3 _lastChaosPos;
        private static float _lastChaosTime = -999f;
        private static float _lastChaosRadiusSq = 36f * 36f;

        public static void NotifyGunshotOrChaos(Vector3 worldPos, float radius = 36f)
        {
            _lastChaosPos = worldPos;
            _lastChaosTime = Time.time;
            _lastChaosRadiusSq = radius * radius;
        }

        public event Action<PedestrianNPC> OnNeedsRecycle;
        public bool IsKnockedDown => _knockedDown;

        public void Initialize(
            PedestrianWalkNetwork network,
            int pathIndex,
            int pointIndex,
            int direction,
            float speed,
            float lateralOffset)
        {
            _network = network;
            _pathIndex = pathIndex;
            _pointIndex = pointIndex;
            _direction = direction;
            walkSpeed = speed;
            _lateralJitter = lateralOffset;
            _knockedDown = false;
            _knockdownTimer = 0f;
            _panicTimer = 0f;
            _hasMoveIntent = false;
            _desiredMoveDir = Vector3.zero;
            _desiredMoveSpeed = 0f;
            _bumpStaggerUntil = 0f;

            RestoreIgnoredColliders();
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            ResetLimbPoses();
            InitCombatState();
            InitDailyLifeState();

            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_selfCollider == null) _selfCollider = GetComponent<Collider>();
            ApplyWalkingPhysicsState();
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _selfCollider = GetComponent<Collider>();
            InitCombatState();
            InitDailyLifeState();
            ApplyWalkingPhysicsState();
        }

        private void OnValidate()
        {
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = Mathf.Max(10f, bodyMassKg);
            }
        }

        private void OnDisable()
        {
            StopFighting();
            ClearDailyActivity();
            RestoreIgnoredColliders();
        }

        private void ApplyWalkingPhysicsState()
        {
            if (_rb == null) return;

            _rb.mass = Mathf.Max(10f, bodyMassKg);
            _rb.useGravity = false;
            _rb.linearDamping = walkingDamping;
            _rb.angularDamping = 0.05f;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;

            bool useDynamic = dynamicWhileWalking && WorldChunkStreamer.IsInitialLoadDone;
            _rb.isKinematic = !useDynamic;
            if (!_rb.isKinematic)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
            }
        }

        private void ResetLimbPoses()
        {
            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.identity;
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.identity;
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.identity;
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.identity;
        }

        private void Update()
        {
            ProcessIgnoredColliderTimeouts();

            if (!Calm)
            {
                if (partner) ClearDailyActivity();
                reactionEnd=glanceUntil=gaze=nod=smile=alert=0;
            }
            if (_knockedDown)
            {
                _hasMoveIntent = false;
                _knockdownTimer += Time.deltaTime;
                if (_knockdownTimer > knockdownRecycleDelay)
                {
                    Recycle();
                }
                return;
            }

            if (Time.time - _lastChaosTime < 0.25f)
            {
                Vector3 away = transform.position - _lastChaosPos;
                away.y = 0f;
                if (away.sqrMagnitude <= _lastChaosRadiusSq && away.sqrMagnitude > 0.01f)
                {
                    if (!_isFighting && ShouldFightFromGunshot(_lastChaosPos))
                    {
                        StartFighting();
                    }
                    else if (!_isFighting)
                    {
                        _panicTimer = panicDuration;
                        _fleeDir = away.normalized;
                    }
                }
            }

            if (TickFighting(Time.deltaTime))
            {
                return;
            }

            if (TickDailyLife(Time.deltaTime))
            {
                return;
            }

            if (_panicTimer > 0f)
            {
                _panicTimer -= Time.deltaTime;
                if (_fleeDir.sqrMagnitude > 0.001f)
                {
                    _hasMoveIntent = true;
                    _desiredMoveDir = _fleeDir.normalized;
                    _desiredMoveSpeed = walkSpeed * panicSpeedMultiplier;
                    _desiredTurnSpeed = turnSpeed * 1.5f;
                    AnimateWalkLimbs(Time.deltaTime * 2.15f);
                    if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-125f, 0f, -14f);
                    if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(-125f, 0f, 14f);
                }
                else
                {
                    _hasMoveIntent = false;
                }
                return;
            }

            if (_kovoor) { WalkKovoor(); return; }

            if (_network == null)
            {
                _hasMoveIntent = false;
                return;
            }

            PedestrianWalkNetwork.WalkPath path = _network.GetPath(_pathIndex);
            if (path == null || path.points.Count < 2)
            {
                _hasMoveIntent = false;
                Recycle();
                return;
            }

            Vector3 target = GetTargetPoint(path);
            Vector3 toTarget = target - transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude < waypointRadius)
            {
                AdvanceWaypoint(path);
                path = _network.GetPath(_pathIndex);
                if (path == null || path.points.Count < 2)
                {
                    _hasMoveIntent = false;
                    Recycle();
                    return;
                }

                target = GetTargetPoint(path);
                toTarget = target - transform.position;
                toTarget.y = 0f;
            }

            if (toTarget.sqrMagnitude > 0.001f)
            {
                Vector3 moveDir = toTarget.normalized;
                // Gentle personal-space steering so strolling pedestrians avoid clipping through each other.
                Collider[] neighbors = Physics.OverlapSphere(transform.position + Vector3.up * 0.9f + moveDir * 0.7f, 0.52f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < neighbors.Length; i++)
                {
                    Collider nc = neighbors[i];
                    if (nc == _selfCollider || nc.transform.IsChildOf(transform)) continue;
                    if (nc.GetComponent<PedestrianNPC>() != null || nc is CharacterController)
                    {
                        Vector3 push = transform.position - nc.transform.position;
                        push.y = 0f;
                        if (push.sqrMagnitude > 0.001f)
                        {
                            moveDir = (moveDir + push.normalized * 0.75f).normalized;
                        }
                    }
                }

                _hasMoveIntent = true;
                _desiredMoveDir = moveDir;
                _desiredMoveSpeed = walkSpeed;
                _desiredTurnSpeed = turnSpeed;
                AnimateWalkLimbs(Time.deltaTime);
            }
            else
            {
                _hasMoveIntent = false;
            }
        }

        private void FixedUpdate()
        {
            if (_rb == null) return;

            if (!WorldChunkStreamer.IsInitialLoadDone)
            {
                if (!_rb.isKinematic) _rb.isKinematic = true;
                return;
            }

            if (_knockedDown)
            {
                return;
            }

            if (dynamicWhileWalking)
            {
                if (_rb.isKinematic)
                {
                    ApplyWalkingPhysicsState();
                }

                if (Time.time < _bumpStaggerUntil)
                {
                    return;
                }

                if (_hasMoveIntent && _desiredMoveDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(_desiredMoveDir, Vector3.up);
                    _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, targetRot, Time.fixedDeltaTime * _desiredTurnSpeed));

                    Vector3 nextPos = _rb.position + _desiredMoveDir * (_desiredMoveSpeed * Time.fixedDeltaTime);
                    float targetY = SampleWalkSurfaceY(nextPos);
                    float yVel = Mathf.Clamp((targetY - _rb.position.y) / Time.fixedDeltaTime, -6f, 6f);
                    _rb.linearVelocity = new Vector3(_desiredMoveDir.x * _desiredMoveSpeed, yVel, _desiredMoveDir.z * _desiredMoveSpeed);
                }
                else
                {
                    float targetY = SampleWalkSurfaceY(_rb.position);
                    float yVel = Mathf.Clamp((targetY - _rb.position.y) / Time.fixedDeltaTime, -6f, 6f);
                    _rb.linearVelocity = new Vector3(0f, yVel, 0f);
                }
            }
            else
            {
                if (!_rb.isKinematic)
                {
                    _rb.isKinematic = true;
                    _rb.useGravity = false;
                }

                if (_hasMoveIntent && _desiredMoveDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(_desiredMoveDir, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.fixedDeltaTime * _desiredTurnSpeed);
                    Vector3 nextPos = transform.position + _desiredMoveDir * (_desiredMoveSpeed * Time.fixedDeltaTime);
                    nextPos.y = SampleWalkSurfaceY(nextPos);
                    transform.position = nextPos;
                }
            }
        }

        private Vector3 GetTargetPoint(PedestrianWalkNetwork.WalkPath path)
        {
            int idx = Mathf.Clamp(_pointIndex, 0, path.points.Count - 1);
            Vector3 basePt = path.points[idx];
            if (Mathf.Abs(_lateralJitter) < 0.05f)
            {
                return basePt;
            }

            int nextIdx = Mathf.Clamp(idx + _direction, 0, path.points.Count - 1);
            Vector3 dir = (path.points[nextIdx] - basePt);
            if (_direction < 0 && nextIdx == idx)
            {
                dir = basePt - path.points[Mathf.Max(0, idx - 1)];
            }
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return basePt;
            Vector3 side = Vector3.Cross(Vector3.up, dir.normalized);
            return basePt + side * _lateralJitter;
        }

        private void AdvanceWaypoint(PedestrianWalkNetwork.WalkPath path)
        {
            int nextIdx = _pointIndex + _direction;
            if (nextIdx >= 0 && nextIdx < path.points.Count)
            {
                _pointIndex = nextIdx;
                return;
            }

            int prevIdx = Mathf.Clamp(_pointIndex - _direction, 0, path.points.Count - 1);
            Vector3 dir = (path.points[_pointIndex] - path.points[prevIdx]);
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
            dir.Normalize();

            if (_network.TryFindNextPath(path.points[_pointIndex], dir, _pathIndex,
                out int nextPath, out int nextPoint, out int nextDir))
            {
                _pathIndex = nextPath;
                _pointIndex = nextPoint;
                _direction = nextDir;
                return;
            }

            // Turn around naturally on dead-end lanes.
            _direction = -_direction;
            _pointIndex = Mathf.Clamp(_pointIndex + _direction, 0, path.points.Count - 1);
        }

        private float SampleWalkSurfaceY(Vector3 pos)
        {
            int hits = Physics.RaycastNonAlloc(
                new Vector3(pos.x, pos.y + 2.2f, pos.z),
                Vector3.down,
                _groundHits,
                8f,
                ~0,
                QueryTriggerInteraction.Ignore);

            float bestY = pos.y;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = _groundHits[i];
                if (h.collider == null) continue;
                if (h.transform == transform || h.transform.IsChildOf(transform)) continue;
                string cn = h.collider.gameObject.name;
                bool validGround = (h.collider is TerrainCollider)
                                || cn.StartsWith("Road_")
                                || cn == "Paving"
                                || cn.Contains("Floor")
                                || cn.Contains("Sidewalk")
                                || cn.Contains("Plaza")
                                || cn.Contains("Footpath");
                if (!validGround)
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestY = h.point.y;
                }
            }

            return bestY;
        }

        private void AnimateWalkLimbs(float dt)
        {
            _walkPhase += dt * walkSpeed * 4.6f;
            float swing = Mathf.Sin(_walkPhase) * 26f;

            if (leftLegPivot != null) leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (rightLegPivot != null) rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 0f);
            if (rightArmPivot != null) rightArmPivot.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 0f);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_knockedDown) return;

            KeralaVehicleController vehicle = collision.collider.GetComponentInParent<KeralaVehicleController>();
            if (vehicle != null)
            {
                float vehicleSpeedKmh = vehicle.SpeedKmh;
                float relSpeedKmh = collision.relativeVelocity.magnitude * 3.6f;
                float effectiveImpactKmh = Mathf.Max(vehicleSpeedKmh, relSpeedKmh);

                if (vehicleSpeedKmh >= minMovingVehicleSpeedKmh && effectiveImpactKmh >= vehicleKnockdownSpeedKmh)
                {
                    Vector3 awayDir = transform.position - vehicle.transform.position;
                    awayDir.y = 0f;
                    if (awayDir.sqrMagnitude < 0.001f) awayDir = vehicle.transform.forward;
                    awayDir.Normalize();

                    Vector3 vehicleVelDir = vehicle.transform.forward;
                    Rigidbody vRb = vehicle.GetComponent<Rigidbody>();
                    if (vRb != null && vRb.linearVelocity.sqrMagnitude > 0.25f)
                    {
                        Vector3 horizVel = new Vector3(vRb.linearVelocity.x, 0f, vRb.linearVelocity.z);
                        if (horizVel.sqrMagnitude > 0.01f)
                        {
                            vehicleVelDir = horizVel.normalized;
                        }
                    }

                    Vector3 horizPush = Vector3.Slerp(awayDir, vehicleVelDir, 0.55f).normalized;
                    Vector3 pushDir = (horizPush + Vector3.up * knockdownUpwardLift).normalized;

                    float massFactor = 1f + massRatioImpulseBonus * Mathf.Clamp01(vehicle.MassKg / 2000f);
                    float impulseSpeed = Mathf.Clamp(effectiveImpactKmh * speedToImpulseScale * massFactor, minKnockdownImpulse, maxKnockdownImpulse);
                    Vector3 tumbleAxis = Vector3.Cross(Vector3.up, horizPush).normalized;

                    TriggerKnockdown(pushDir * impulseSpeed, tumbleAxis * knockdownTumbleTorque);
                    IgnoreVehicleTemporarily(vehicle, vehicle.KnockedPedestrianPassThroughSeconds);

                    if (vehicle.IsDriven && PlayerStatsAndWanted.Instance != null && hitAndRunWantedLevel > 0)
                    {
                        PlayerStatsAndWanted.Instance.ReportCrime(hitAndRunWantedLevel);
                    }
                }
                else if (vehicleSpeedKmh >= minNudgeSpeedKmh)
                {
                    _bumpStaggerUntil = Time.time + nudgeStaggerDuration;
                    if (vehicle.IsDriven && !_isFighting && _bravery > 0.55f && ActiveFighters.Count < MaxActiveFighters)
                    {
                        StartFighting();
                    }
                }
            }
            else
            {
                OnPlayerBumpedNpc(collision);
            }
        }

        public void TriggerKnockdown(Vector3 velocityImpulse)
        {
            Vector3 horiz = new Vector3(velocityImpulse.x, 0f, velocityImpulse.z);
            Vector3 tumbleAxis = horiz.sqrMagnitude > 0.001f
                ? Vector3.Cross(Vector3.up, horiz.normalized)
                : transform.right;
            TriggerKnockdown(velocityImpulse, tumbleAxis * (knockdownTumbleTorque * 0.6f));
        }

        public void TriggerKnockdown(Vector3 velocityImpulse, Vector3 angularImpulse)
        {
            if (_knockedDown) return;
            StopFighting();
            _knockedDown = true;
            _knockdownTimer = 0f;
            _hasMoveIntent = false;

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearDamping = knockedDownDamping;
                _rb.angularDamping = knockedDownAngularDamping;
                _rb.AddForce(velocityImpulse, ForceMode.VelocityChange);
                if (angularImpulse.sqrMagnitude > 0.001f)
                {
                    _rb.AddTorque(angularImpulse, ForceMode.VelocityChange);
                }
            }
        }

        public void IgnoreVehicleTemporarily(KeralaVehicleController vehicle, float duration)
        {
            if (vehicle == null || _selfCollider == null || duration <= 0f) return;

            Collider[] vehicleCols = vehicle.GetSolidColliders();
            if (vehicleCols == null) return;

            float until = Time.time + duration;
            for (int i = 0; i < vehicleCols.Length; i++)
            {
                Collider vc = vehicleCols[i];
                if (vc == null || !vc.enabled) continue;
                Physics.IgnoreCollision(_selfCollider, vc, true);

                bool updated = false;
                for (int j = 0; j < _ignoredColliders.Count; j++)
                {
                    if (_ignoredColliders[j].collider == vc)
                    {
                        IgnoredColliderEntry e = _ignoredColliders[j];
                        e.restoreTime = Mathf.Max(e.restoreTime, until);
                        _ignoredColliders[j] = e;
                        updated = true;
                        break;
                    }
                }

                if (!updated)
                {
                    _ignoredColliders.Add(new IgnoredColliderEntry { collider = vc, restoreTime = until });
                }
            }
        }

        private void ProcessIgnoredColliderTimeouts()
        {
            if (_ignoredColliders.Count == 0) return;

            float now = Time.time;
            for (int i = _ignoredColliders.Count - 1; i >= 0; i--)
            {
                IgnoredColliderEntry entry = _ignoredColliders[i];
                if (entry.collider == null || now >= entry.restoreTime)
                {
                    if (_selfCollider != null && entry.collider != null)
                    {
                        Physics.IgnoreCollision(_selfCollider, entry.collider, false);
                    }
                    _ignoredColliders.RemoveAt(i);
                }
            }
        }

        private void RestoreIgnoredColliders()
        {
            for (int i = 0; i < _ignoredColliders.Count; i++)
            {
                Collider vc = _ignoredColliders[i].collider;
                if (_selfCollider != null && vc != null)
                {
                    Physics.IgnoreCollision(_selfCollider, vc, false);
                }
            }
            _ignoredColliders.Clear();
        }

        private void Recycle()
        {
            RestoreIgnoredColliders();
            if (OnNeedsRecycle != null)
            {
                OnNeedsRecycle.Invoke(this);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}
