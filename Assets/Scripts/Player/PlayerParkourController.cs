using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Player
{
    public enum ParkourState
    {
        None = 0,
        Vault = 1,
        Mantle = 2,
        WallClimb = 3,
        WallScramble = 4,
        LedgeHang = 5,
        RidgeClamber = 6
    }

    /// <summary>
    /// GTA V-style parkour, vaulting, ledge mantling, wall climbing, vertical scramble,
    /// ledge hanging/shimmying, and steep ridge clambering for ThirdPersonPlayerController.
    /// Probes real collider geometry (no pre-placed trigger boxes required).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public class PlayerParkourController : MonoBehaviour
    {
        [Header("Detection Tuning")]
        [SerializeField, Min(0.3f)] private float probeDistance = 1.05f;
        [SerializeField, Min(0.2f)] private float minLedgeHeight = 0.42f;
        [SerializeField, Min(0.8f)] private float maxVaultHeight = 1.28f;
        [SerializeField, Min(0.8f)] private float maxMantleHeight = 1.50f;
        [SerializeField, Min(1.5f)] private float maxClimbHeight = 2.60f;
        [SerializeField, Min(2.0f)] private float maxScrambleHeight = 3.55f;
        [SerializeField, Range(0.35f, 0.9f)] private float minTopWalkableNormalY = 0.62f;
        [SerializeField] private LayerMask parkourMask = ~0;

        [Header("Action Durations (seconds)")]
        [SerializeField, Min(0.15f)] private float vaultDuration = 0.34f;
        [SerializeField, Min(0.15f)] private float mantleDuration = 0.38f;
        [SerializeField, Min(0.25f)] private float climbDuration = 0.62f;
        [SerializeField, Min(0.35f)] private float scrambleDuration = 0.88f;
        [SerializeField, Min(0.18f)] private float ridgeClamberDuration = 0.40f;
        [SerializeField, Min(0.5f)] private float shimmySpeed = 1.85f;

        private CharacterController _controller;
        private ThirdPersonPlayerController _player;
        private PlayerCombatController _combat;
        private AudioSource _sfxSource;
        private static AudioClip _grabClip;
        private static AudioClip _vaultClip;

        private ParkourState _state = ParkourState.None;
        private float _stateTimer;
        private float _stateDuration = 0.4f;
        private float _cooldownUntil;

        private Vector3 _startPos;
        private Vector3 _ledgePoint;
        private Vector3 _endPos;
        private Vector3 _wallNormal = Vector3.back;
        private Vector3 _forwardDir = Vector3.forward;
        private float _ledgeHeight;
        private float _exitForwardSpeed;
        private bool _hangCanDrop;

        public ParkourState CurrentState => _state;
        public bool IsPerformingParkour => _state != ParkourState.None;
        public float Progress => _stateDuration > 0.01f ? Mathf.Clamp01(_stateTimer / _stateDuration) : 1f;
        public Vector3 WallNormal => _wallNormal;
        public Vector3 LedgePoint => _ledgePoint;
        public Vector3 LeftHandTarget { get; private set; }
        public Vector3 RightHandTarget { get; private set; }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _player = GetComponent<ThirdPersonPlayerController>();
            _combat = GetComponent<PlayerCombatController>();
            EnsureAudio();
        }

        private void OnDisable()
        {
            if (_state != ParkourState.None)
            {
                FinishParkour(restoreSpeed: false);
            }
        }

        /// <summary>
        /// Attempts to start a vault, mantle, wall climb, vertical scramble, or ridge clamber.
        /// Called when Space is pressed or automatically while airborne toward a ledge.
        /// </summary>
        public bool TryStartParkour(Vector3 desiredMoveDir, bool forceDirectClimb, bool isAirborne)
        {
            if (_state != ParkourState.None || Time.time < _cooldownUntil) return false;
            if (_combat != null && _combat.IsAiming) return false;

            Vector3 probeDir = desiredMoveDir.sqrMagnitude > 0.04f
                ? new Vector3(desiredMoveDir.x, 0f, desiredMoveDir.z).normalized
                : transform.forward;
            probeDir.y = 0f;
            if (probeDir.sqrMagnitude < 0.01f) probeDir = transform.forward;
            probeDir.Normalize();

            float reach = isAirborne ? probeDistance * 1.15f : probeDistance;
            Vector3 feetPos = transform.position;
            float bodyRadius = _controller != null ? Mathf.Max(0.22f, _controller.radius) : 0.30f;

            // Try probing at shin, waist, chest, and head height to catch walls, fences, ridges, and car hoods.
            float[] scanHeights = { 0.48f, 0.92f, 1.38f, 1.82f };
            RaycastHit wallHit = default;
            bool foundWall = false;

            foreach (float h in scanHeights)
            {
                Vector3 origin = feetPos + Vector3.up * h - probeDir * 0.08f;
                if (Physics.Raycast(origin, probeDir, out RaycastHit hit, reach + 0.08f, parkourMask, QueryTriggerInteraction.Ignore))
                {
                    if (!IsClimbableCollider(hit.collider)) continue;

                    // Handle steep ridge / slope clamber directly if angled upward between walkable & vertical.
                    if (hit.normal.y >= 0.22f && hit.normal.y < minTopWalkableNormalY && h <= 1.0f)
                    {
                        if (TryBuildRidgeClamber(feetPos, probeDir, hit, bodyRadius, out Vector3 ridgeTop))
                        {
                            BeginAction(ParkourState.RidgeClamber, ridgeClamberDuration, hit.point, ridgeTop, hit.normal, probeDir, ridgeTop.y - feetPos.y, 4.0f);
                            PlayGrabSound(0.45f, 1.05f);
                            return true;
                        }
                    }

                    // Otherwise require a roughly vertical face facing the player.
                    if (hit.normal.y > 0.38f) continue;

                    wallHit = hit;
                    foundWall = true;
                    break;
                }
            }

            if (!foundWall) return false;

            Vector3 flatWallNormal = new Vector3(wallHit.normal.x, 0f, wallHit.normal.z);
            if (flatWallNormal.sqrMagnitude < 0.01f) return false;
            flatWallNormal.Normalize();

            // Must be approaching the face rather than brushing parallel.
            if (Vector3.Dot(probeDir, -flatWallNormal) < 0.32f) return false;

            Vector3 intoWall = -flatWallNormal;
            float maxSearchTop = isAirborne ? maxClimbHeight + 0.35f : maxScrambleHeight;

            // Cast downward just inside the wall edge from above to locate the true walkable ledge top.
            Vector3 edgeScanPos = wallHit.point + intoWall * 0.26f;
            float castStartY = feetPos.y + maxSearchTop + 0.55f;
            Vector3 downOrigin = new Vector3(edgeScanPos.x, castStartY, edgeScanPos.z);
            float castDist = (castStartY - feetPos.y) - minLedgeHeight + 0.2f;

            if (!Physics.Raycast(downOrigin, Vector3.down, out RaycastHit topHit, castDist, parkourMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            if (!IsClimbableCollider(topHit.collider)) return false;
            if (topHit.normal.y < minTopWalkableNormalY) return false;

            float ledgeY = topHit.point.y;
            float relHeight = ledgeY - feetPos.y;
            if (relHeight < minLedgeHeight || relHeight > maxSearchTop) return false;

            // Ensure vertical path up the wall face isn't blocked by an overhang/balcony right over our head.
            float checkHeight = Mathf.Max(0.2f, relHeight - 0.15f);
            Vector3 overhangStart = feetPos + Vector3.up * 1.45f;
            if (relHeight > 1.7f && Physics.Raycast(overhangStart, Vector3.up, checkHeight * 0.85f, parkourMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            Vector3 topStandPos = new Vector3(edgeScanPos.x, ledgeY + 0.04f, edgeScanPos.z) + intoWall * (bodyRadius * 0.72f);
            Vector3 ledgeEdge = new Vector3(wallHit.point.x, ledgeY, wallHit.point.z);

            // 1) Check for low obstacle VAULT (thin wall, fence, barrier, car hood) when clear drop exists behind it.
            if (!isAirborne && relHeight <= maxVaultHeight && desiredMoveDir.sqrMagnitude > 0.05f)
            {
                Vector3 farCheckOrigin = ledgeEdge + intoWall * 1.05f + Vector3.up * 0.35f;
                bool blockedBehind = Physics.Raycast(ledgeEdge + Vector3.up * 0.28f, intoWall, 0.95f, parkourMask, QueryTriggerInteraction.Ignore);
                bool hasFloorImmediately = Physics.Raycast(farCheckOrigin, Vector3.down, out RaycastHit farFloor, 0.45f, parkourMask, QueryTriggerInteraction.Ignore);

                if (!blockedBehind && !hasFloorImmediately)
                {
                    Vector3 landProbe = ledgeEdge + intoWall * 1.15f + Vector3.up * 0.25f;
                    float landY = feetPos.y;
                    if (Physics.Raycast(landProbe, Vector3.down, out RaycastHit landHit, relHeight + 3.0f, parkourMask, QueryTriggerInteraction.Ignore))
                    {
                        landY = landHit.point.y;
                    }

                    Vector3 vaultDest = new Vector3(landProbe.x, landY + 0.04f, landProbe.z);
                    if (HasHeadroom(vaultDest, bodyRadius))
                    {
                        BeginAction(ParkourState.Vault, vaultDuration, ledgeEdge, vaultDest, flatWallNormal, intoWall, relHeight, 6.0f);
                        PlayVaultSound();
                        return true;
                    }
                }
            }

            // Ensure clear headroom standing on top of the ledge.
            if (!HasHeadroom(topStandPos, bodyRadius)) return false;

            // 2) Low/mid ledge MANTLE (0.42m - 1.50m)
            if (relHeight <= maxMantleHeight)
            {
                BeginAction(ParkourState.Mantle, mantleDuration, ledgeEdge, topStandPos, flatWallNormal, intoWall, relHeight, 3.8f);
                PlayVaultSound();
                return true;
            }

            // 3) Airborne neutral catch -> LEDGE HANG (shimmy left/right, pull up with W/Space, drop with S/C)
            if (isAirborne && !forceDirectClimb && desiredMoveDir.sqrMagnitude < 0.2f && relHeight >= 1.65f)
            {
                BeginAction(ParkourState.LedgeHang, 999f, ledgeEdge, topStandPos, flatWallNormal, intoWall, relHeight, 2.5f);
                _hangCanDrop = true;
                PlayGrabSound(0.62f, 0.94f);
                return true;
            }

            // 4) Standard HIGH LEDGE CLIMB (1.50m - 2.60m)
            if (relHeight <= maxClimbHeight)
            {
                BeginAction(ParkourState.WallClimb, climbDuration, ledgeEdge, topStandPos, flatWallNormal, intoWall, relHeight, 2.8f);
                PlayGrabSound(0.65f, 0.96f);
                return true;
            }

            // 5) Tall Wall / Ridge VERTICAL SCRAMBLE (2.60m - 3.55m)
            if (relHeight <= maxScrambleHeight && !isAirborne)
            {
                BeginAction(ParkourState.WallScramble, scrambleDuration, ledgeEdge, topStandPos, flatWallNormal, intoWall, relHeight, 2.6f);
                PlayGrabSound(0.70f, 1.08f);
                return true;
            }

            return false;
        }

        public void TickParkour(float dt)
        {
            if (_state == ParkourState.None) return;

            if (_state == ParkourState.LedgeHang)
            {
                TickLedgeHang(dt);
                return;
            }

            _stateTimer += dt;
            float t = Mathf.Clamp01(_stateTimer / _stateDuration);

            // Smooth face-the-wall rotation throughout the move.
            Quaternion targetRot = Quaternion.LookRotation(_forwardDir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 16f);

            Vector3 newPos;
            switch (_state)
            {
                case ParkourState.Vault:
                {
                    // Snappy parabolic arc over barrier top with subtle mid-air lift.
                    float eased = SmoothStep(t);
                    newPos = Vector3.Lerp(_startPos, _endPos, eased);
                    float peakY = Mathf.Max(_startPos.y, _ledgePoint.y + 0.34f);
                    float baseLinY = Mathf.Lerp(_startPos.y, _endPos.y, eased);
                    newPos.y = Mathf.Lerp(baseLinY, peakY, Mathf.Sin(t * Mathf.PI));
                    break;
                }

                case ParkourState.Mantle:
                case ParkourState.RidgeClamber:
                {
                    float e = EaseOutCubic(t);
                    float yCurve = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.25f));
                    newPos = Vector3.Lerp(_startPos, _endPos, e);
                    newPos.y = Mathf.Lerp(_startPos.y, _endPos.y, yCurve);
                    break;
                }

                case ParkourState.WallClimb:
                {
                    // Two-phase GTA V pull-up: pull straight up to lip -> heave hips over & onto top.
                    Vector3 hangPos = _ledgePoint + _wallNormal * 0.32f + Vector3.down * 1.48f;
                    Vector3 chestUpPos = _ledgePoint + _wallNormal * 0.24f + Vector3.down * 0.55f;
                    if (t < 0.48f)
                    {
                        float p = EaseOutCubic(t / 0.48f);
                        newPos = Vector3.Lerp(Vector3.Lerp(_startPos, hangPos, 0.35f), chestUpPos, p);
                    }
                    else
                    {
                        float p = SmoothStep((t - 0.48f) / 0.52f);
                        newPos = Vector3.Lerp(chestUpPos, _endPos, p);
                        newPos.y += Mathf.Sin(p * Mathf.PI) * 0.14f;
                    }
                    break;
                }

                case ParkourState.WallScramble:
                {
                    // Three-phase sprint-up scramble: vertical kick run -> hand slap lip -> pull & vault over.
                    Vector3 wallFootPos = new Vector3(_ledgePoint.x, _startPos.y, _ledgePoint.z) + _wallNormal * 0.32f;
                    Vector3 lipGrabPos = _ledgePoint + _wallNormal * 0.28f + Vector3.down * 1.15f;
                    Vector3 chestPos = _ledgePoint + _wallNormal * 0.22f + Vector3.down * 0.42f;
                    if (t < 0.38f)
                    {
                        float p = EaseOutQuad(t / 0.38f);
                        newPos = Vector3.Lerp(wallFootPos, lipGrabPos, p);
                    }
                    else if (t < 0.68f)
                    {
                        float p = SmoothStep((t - 0.38f) / 0.30f);
                        newPos = Vector3.Lerp(lipGrabPos, chestPos, p);
                    }
                    else
                    {
                        float p = SmoothStep((t - 0.68f) / 0.32f);
                        newPos = Vector3.Lerp(chestPos, _endPos, p);
                        newPos.y += Mathf.Sin(p * Mathf.PI) * 0.12f;
                    }
                    break;
                }

                default:
                    newPos = _endPos;
                    break;
            }

            ApplyTeleportSafeMove(newPos);
            UpdateHandTargets();

            if (t >= 1f)
            {
                FinishParkour(restoreSpeed: true);
            }
        }

        private void TickLedgeHang(float dt)
        {
            Keyboard kb = Keyboard.current;
            float strafe = 0f;
            if (kb != null)
            {
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) strafe += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) strafe -= 1f;
            }

            // Pull up to stand on top with Space or W.
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame))
            {
                _startPos = transform.position;
                _state = ParkourState.WallClimb;
                _stateTimer = 0.22f; // Already hanging at lip height, so pull up quickly!
                _stateDuration = climbDuration;
                PlayGrabSound(0.55f, 1.04f);
                return;
            }

            // Drop cleanly off ledge with S or C.
            if (_hangCanDrop && kb != null && (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame))
            {
                FinishParkour(restoreSpeed: false);
                _cooldownUntil = Time.time + 0.32f;
                return;
            }

            // Shimmy left/right along continuous ledge.
            if (Mathf.Abs(strafe) > 0.1f)
            {
                Vector3 rightDir = Vector3.Cross(Vector3.up, _forwardDir).normalized;
                Vector3 nextLedgeTest = _ledgePoint + rightDir * (strafe * shimmySpeed * dt);
                Vector3 wallProbeOrigin = nextLedgeTest + _wallNormal * 0.65f + Vector3.down * 0.35f;

                if (Physics.Raycast(wallProbeOrigin, _forwardDir, out RaycastHit wHit, 0.95f, parkourMask, QueryTriggerInteraction.Ignore)
                    && IsClimbableCollider(wHit.collider) && wHit.normal.y < 0.38f)
                {
                    Vector3 topProbe = wHit.point + _forwardDir * 0.26f + Vector3.up * 0.65f;
                    if (Physics.Raycast(topProbe, Vector3.down, out RaycastHit tHit, 1.05f, parkourMask, QueryTriggerInteraction.Ignore)
                        && tHit.normal.y >= minTopWalkableNormalY
                        && Mathf.Abs(tHit.point.y - _ledgePoint.y) < 0.22f)
                    {
                        _wallNormal = new Vector3(wHit.normal.x, 0f, wHit.normal.z).normalized;
                        _forwardDir = -_wallNormal;
                        _ledgePoint = new Vector3(wHit.point.x, tHit.point.y, wHit.point.z);
                        _endPos = new Vector3(tHit.point.x, tHit.point.y + 0.04f, tHit.point.z) + _forwardDir * 0.26f;
                    }
                }
            }

            Vector3 hangTarget = _ledgePoint + _wallNormal * 0.34f + Vector3.down * 1.48f;
            ApplyTeleportSafeMove(Vector3.Lerp(transform.position, hangTarget, dt * 16f));
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_forwardDir, Vector3.up), dt * 16f);
            UpdateHandTargets();
        }

        private void BeginAction(
            ParkourState state,
            float duration,
            Vector3 ledgeEdge,
            Vector3 endPos,
            Vector3 wallNormal,
            Vector3 forwardDir,
            float ledgeHeight,
            float exitSpeed)
        {
            _state = state;
            _stateTimer = 0f;
            _stateDuration = Mathf.Max(0.12f, duration);
            _startPos = transform.position;
            _ledgePoint = ledgeEdge;
            _endPos = endPos;
            _wallNormal = wallNormal;
            _forwardDir = forwardDir;
            _ledgeHeight = ledgeHeight;
            _exitForwardSpeed = exitSpeed;

            if (_controller != null) _controller.enabled = false;
            _player?.ResetFallTracking();
            UpdateHandTargets();
        }

        private void FinishParkour(bool restoreSpeed)
        {
            ParkourState prev = _state;
            _state = ParkourState.None;
            _stateTimer = 0f;
            _cooldownUntil = Time.time + (prev == ParkourState.Vault ? 0.14f : 0.20f);

            if (_controller != null) _controller.enabled = true;
            _player?.OnParkourFinished(restoreSpeed ? _exitForwardSpeed : 0f);
        }

        private void UpdateHandTargets()
        {
            Vector3 right = Vector3.Cross(Vector3.up, _forwardDir).normalized;
            LeftHandTarget = _ledgePoint - right * 0.22f + Vector3.up * 0.02f;
            RightHandTarget = _ledgePoint + right * 0.22f + Vector3.up * 0.02f;
        }

        private bool TryBuildRidgeClamber(Vector3 feetPos, Vector3 probeDir, RaycastHit slopeHit, float radius, out Vector3 dest)
        {
            dest = Vector3.zero;
            Vector3 checkOrigin = slopeHit.point + probeDir * 0.72f + Vector3.up * 1.45f;
            if (!Physics.Raycast(checkOrigin, Vector3.down, out RaycastHit topHit, 2.2f, parkourMask, QueryTriggerInteraction.Ignore))
            {
                return false;
            }
            if (!IsClimbableCollider(topHit.collider) || topHit.normal.y < minTopWalkableNormalY) return false;
            float rise = topHit.point.y - feetPos.y;
            if (rise < 0.30f || rise > 1.55f) return false;

            Vector3 stand = topHit.point + Vector3.up * 0.04f;
            if (!HasHeadroom(stand, radius)) return false;
            dest = stand;
            return true;
        }

        private bool HasHeadroom(Vector3 footWorldPos, float radius)
        {
            float r = Mathf.Max(0.20f, radius * 0.85f);
            Vector3 p1 = footWorldPos + Vector3.up * (r + 0.08f);
            Vector3 p2 = footWorldPos + Vector3.up * 1.62f;
            Collider[] hits = Physics.OverlapCapsule(p1, p2, r, parkourMask, QueryTriggerInteraction.Ignore);
            foreach (Collider c in hits)
            {
                if (c == null || c.transform.IsChildOf(transform) || c.transform == transform) continue;
                return false;
            }
            return true;
        }

        private bool IsClimbableCollider(Collider col)
        {
            if (col == null || col.transform == transform || col.transform.IsChildOf(transform)) return false;
            if (col.GetComponentInParent<PedestrianNPC>() != null) return false;

            KeralaVehicleController veh = col.GetComponentInParent<KeralaVehicleController>();
            if (veh != null)
            {
                // Allow vaulting/climbing onto parked or slow vehicles (GTA V style), skip fast moving traffic.
                if (veh.IsDriven || veh.SpeedKmh > 6f) return false;
            }
            return true;
        }

        private void ApplyTeleportSafeMove(Vector3 targetPos)
        {
            transform.position = targetPos;
        }

        private void EnsureAudio()
        {
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;

            if (_grabClip == null)
            {
                const int sr = 22050;
                int len = sr / 10;
                float[] d = new float[len];
                System.Random rng = new System.Random(612);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 42f);
                    float thud = Mathf.Sin(2f * Mathf.PI * 115f * t) * 0.6f;
                    float scuff = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f;
                    d[i] = Mathf.Clamp((thud + scuff) * env * 0.8f, -0.9f, 0.9f);
                }
                _grabClip = AudioClip.Create("ProceduralParkourGrab", len, 1, sr, false);
                _grabClip.SetData(d, 0);
            }

            if (_vaultClip == null)
            {
                const int sr = 22050;
                int len = sr / 7;
                float[] d = new float[len];
                System.Random rng = new System.Random(613);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Sin(Mathf.Clamp01(t * 7f) * Mathf.PI);
                    float whoosh = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                    d[i] = Mathf.Clamp(whoosh * env * 0.7f, -0.8f, 0.8f);
                }
                _vaultClip = AudioClip.Create("ProceduralParkourVault", len, 1, sr, false);
                _vaultClip.SetData(d, 0);
            }
        }

        private void PlayGrabSound(float vol, float pitch)
        {
            if (_sfxSource != null && _grabClip != null)
            {
                _sfxSource.pitch = pitch;
                _sfxSource.PlayOneShot(_grabClip, vol);
            }
        }

        private void PlayVaultSound()
        {
            if (_sfxSource != null && _vaultClip != null)
            {
                _sfxSource.pitch = Random.Range(0.95f, 1.12f);
                _sfxSource.PlayOneShot(_vaultClip, 0.55f);
            }
        }

        private static float SmoothStep(float t) => t * t * (3f - 2f * t);
        private static float EaseOutCubic(float t) { float u = 1f - t; return 1f - u * u * u; }
        private static float EaseOutQuad(float t) { float u = 1f - t; return 1f - u * u; }
    }
}
