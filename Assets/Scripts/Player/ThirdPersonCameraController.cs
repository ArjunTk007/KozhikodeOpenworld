using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Player
{
    public enum CameraFollowMode
    {
        OnFoot,
        Vehicle
    }

    /// <summary>
    /// GTA-style third-person orbit camera with view distance presets (V), recenter (C),
    /// dynamic speed FOV, shoulder framing, collision avoidance, and vehicle mode support.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ThirdPersonCameraController : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private Transform target;
        [SerializeField] private Transform playerRoot;

        [Header("Orbit Settings")]
        [SerializeField] private float distance = 4.6f;
        [SerializeField] private float minDistance = 2.0f;
        [SerializeField] private float maxDistance = 10.5f;
        [SerializeField] private float zoomSpeed = 0.8f;
        [SerializeField] private float mouseSensitivity = 0.18f;
        [SerializeField] private float minPitch = -25f;
        [SerializeField] private float maxPitch = 70f;

        [Header("Stage 7 Polish")]
        [SerializeField] private float shoulderOffset = 0.35f;
        [SerializeField] private float baseFov = 60f;
        [SerializeField] private float maxSpeedFov = 68f;
        [SerializeField] private float autoAlignDelay = 1.8f;
        [SerializeField] private float autoAlignSpeed = 2.2f;

        [Header("Collision")]
        [SerializeField] private float cameraRadius = 0.25f;
        [SerializeField] private LayerMask collisionLayers = ~0;

        private static readonly float[] OnFootPresets = { 2.65f, 3.95f, 5.65f };
        private static readonly float[] VehiclePresets = { 4.9f, 6.45f, 8.6f };
        private static readonly float[] BikePresets = { 3.45f, 4.85f, 6.6f };

        private Camera _camera;
        private CameraFollowMode _mode;
        private bool _bike, _ready, _isAiming, _recentering, _lookBehind, _skipMouse, _paused;
        private readonly int[] _preset = { 1, 1, 1 };
        private readonly float[] _zoom = new float[3];
        private float _yaw, _pitch, _wantedYaw, _wantedPitch, _lastLook, _rearAngle;
        private float _boom, _clearance, _shoulder, _defaultNear;
        private Vector3 _pivot, _previous, _motion;
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private bool Driving => _mode == CameraFollowMode.Vehicle;
        private int Profile => !Driving ? 0 : _bike ? 2 : 1;
        private float[] Presets => !Driving ? OnFootPresets : _bike ? BikePresets : VehiclePresets;
        private float RestPitch => !Driving ? 11f : _bike ? 10f : 12f;
        private float Heading => (playerRoot ? playerRoot : target).eulerAngles.y;
        private static float Blend(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

        public void SetAiming(bool aiming) => _isAiming = aiming && !Driving;

        public void SetTargets(Transform followTarget, Transform rootToIgnore)
            => SetCameraMode(CameraFollowMode.OnFoot, followTarget, rootToIgnore);

        public void SetCameraMode(CameraFollowMode mode, Transform followTarget, Transform rootToIgnore)
        {
            if (_ready && mode == _mode && followTarget == target && rootToIgnore == playerRoot) return;
            target = followTarget;
            playerRoot = rootToIgnore;
            _mode = mode;
            _bike = Driving && playerRoot && playerRoot.TryGetComponent<Vehicles.KeralaVehicleController>(out var vehicle)
                    && vehicle.IsMotorcycle;
            distance = _zoom[Profile] > 0f ? _zoom[Profile] : Presets[_preset[Profile]];
            _isAiming = _lookBehind = _recentering = false;
            if (!target) { _ready = false; return; }
            if (!_ready) return;

            // Preserve the current orbit and follow position through mounting and dismounting.
            _previous = target.position;
            _motion = Vector3.zero;
            _lastLook = Time.time;
            _wantedPitch = RestPitch;
            if ((_previous - _pivot).sqrMagnitude > 64f) Snap();
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _defaultNear = _camera.nearClipPlane;
        }

        private void Start()
        {
            if (target)
            {
                SetCameraMode(_mode, target, playerRoot);
                Snap();
            }
            LockCursor(true);
        }

        private void Snap()
        {
            _ready = true;
            _pivot = _previous = target.position;
            _motion = Vector3.zero;
            _yaw = _wantedYaw = Heading;
            _pitch = _wantedPitch = RestPitch;
            _boom = _clearance = distance;
            _rearAngle = 0f;
            _shoulder = Driving ? 0f : shoulderOffset;
            _camera.fieldOfView = baseFov;
            _recentering = false;
            _skipMouse = true;
        }

        private void LateUpdate()
        {
            if (!target) return;
            if (Time.timeScale <= .0001f || Time.deltaTime <= 0f)
            {
                _paused = true;
                return;
            }
            if (!_ready || (target.position - _previous).sqrMagnitude > 64f) Snap();
            // The map consumes Escape and restores cursor lock on its closing frame.
            if (_paused)
            {
                _paused = false;
                _skipMouse = true;
                _lookBehind = false;
            }
            else ReadInput();
            Follow(Time.deltaTime);
        }

        private void OnApplicationFocus(bool focused) => _skipMouse = true;

        private void ReadInput()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            _lookBehind = false;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) LockCursor(false);
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse != null && mouse.leftButton.wasPressedThisFrame) LockCursor(true);
                _skipMouse = true;
                return;
            }

            if (kb != null && kb.vKey.wasPressedThisFrame)
            {
                _preset[Profile] = (_preset[Profile] + 1) % Presets.Length;
                _zoom[Profile] = distance = Presets[_preset[Profile]];
            }
            if (kb != null && kb.cKey.wasPressedThisFrame) _recentering = true;
            _lookBehind = Driving && ((kb != null && kb.bKey.isPressed) ||
                                         (mouse != null && mouse.middleButton.isPressed));
            if (mouse == null) return;
            Vector2 delta = mouse.delta.ReadValue();
            if (!_skipMouse && delta.sqrMagnitude > .01f && !_lookBehind)
            {
                float scale = mouseSensitivity * (_isAiming ? .62f : 1f);
                _wantedYaw += delta.x * scale;
                _wantedPitch = Mathf.Clamp(_wantedPitch - delta.y * scale, minPitch, maxPitch);
                _lastLook = Time.time;
                _recentering = false;
            }
            _skipMouse = false;
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .01f)
                _zoom[Profile] = distance = Mathf.Clamp(distance - Mathf.Sign(scroll) * zoomSpeed,
                    Driving ? Mathf.Max(minDistance, _bike ? 2.75f : 3.85f) : minDistance, maxDistance);
        }

        private void Follow(float dt)
        {
            Vector3 anchor = target.position;
            Vector3 velocity = (anchor - _previous) / dt;
            _previous = anchor;
            velocity.y = 0f;
            _motion = Vector3.Lerp(_motion, Vector3.ClampMagnitude(velocity, 85f), Blend(8f, dt));
            float speed = _motion.magnitude;
            float speedT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Driving ? 5f : 4f, Driving ? 26f : 9f, speed));
            if (_recentering)
            {
                _wantedYaw = Mathf.LerpAngle(_wantedYaw, Heading, Blend(9f, dt));
                _wantedPitch = Mathf.Lerp(_wantedPitch, RestPitch, Blend(9f, dt));
                if (Mathf.Abs(Mathf.DeltaAngle(_wantedYaw, Heading)) < .35f &&
                    Mathf.Abs(_wantedPitch - RestPitch) < .2f) _recentering = false;
            }
            else if (Driving && !_lookBehind && playerRoot && speed > 1.5f &&
                     Vector3.Dot(playerRoot.forward, _motion) > .15f * speed)
            {
                float idle = Time.time - _lastLook;
                float weight = Mathf.SmoothStep(0f, 1f, (idle - autoAlignDelay * .55f) / .55f)
                               * Mathf.InverseLerp(1.5f, 5f, speed);
                float travel = Mathf.Atan2(_motion.x, _motion.z) * Mathf.Rad2Deg;
                float course = Mathf.LerpAngle(Heading, travel, _bike ? .35f : .52f);
                _wantedYaw = Mathf.LerpAngle(_wantedYaw, course, Blend(autoAlignSpeed * (1.55f + speedT) * weight, dt));
                _wantedPitch = Mathf.Lerp(_wantedPitch, RestPitch - speedT * 1.5f, Blend(1.6f * weight, dt));
            }
            float response = Blend(_isAiming ? 50f : 30f, dt);
            _yaw = Mathf.LerpAngle(_yaw, _wantedYaw, response);
            _pitch = Mathf.Lerp(_pitch, _wantedPitch, response);
            _rearAngle = Mathf.Lerp(_rearAngle, _lookBehind ? 180f : 0f, Blend(18f, dt));
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw + _rearAngle, 0f);

            // Follow bumps more softly than steering. Compensate for horizontal lag at speed.
            Vector3 focus = anchor + Vector3.up * (_bike ? .34f : Driving ? .18f : 0f);
            if (Driving)
            {
                // Compensate for the discrete follow filter's steady-speed delay at this frame rate.
                float lag = dt / (Mathf.Exp(18f * dt) - 1f);
                focus += Vector3.ClampMagnitude(_motion * (lag + .032f * speedT), 2.05f);
            }
            float height = Mathf.Lerp(_pivot.y, focus.y, Blend(_isAiming ? 28f : Driving ? 9f : 13f, dt));
            _pivot = Vector3.Lerp(_pivot, focus, Blend(_isAiming ? 40f : Driving ? 18f : 24f, dt));
            _pivot.y = height;
            _shoulder = Mathf.Lerp(_shoulder, Driving ? 0f : shoulderOffset * (_isAiming ? 1.65f : 1f), Blend(12f, dt));
            float desired = _isAiming ? Mathf.Min(distance, 2.25f) : distance + (Driving ? .65f : .16f) * speedT;
            _boom = Mathf.Lerp(_boom, desired, Blend(_isAiming ? 14f : 8f, dt));
            float fov = _isAiming ? 46f : Mathf.Lerp(baseFov, Driving ? maxSpeedFov : baseFov + 3f, speedT);
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fov, Blend(_isAiming ? 15f : 7f, dt));
            Place(anchor, rotation, dt);
        }

        private void Place(Vector3 anchor, Quaternion rotation, float dt)
        {
            // Keep the near-plane corners inside the swept sphere, including ultrawide displays.
            float radius = Mathf.Max(.1f, cameraRadius);
            float tan = Mathf.Tan(.5f * Mathf.Deg2Rad * _camera.fieldOfView);
            float diagonal = Mathf.Sqrt(1f + tan * tan * (1f + _camera.aspect * _camera.aspect));
            _camera.nearClipPlane = Mathf.Min(_defaultNear, radius / diagonal);
            Vector3 offset = _pivot + rotation * Vector3.right * _shoulder - anchor;
            float length = offset.magnitude;
            Vector3 pivot = anchor;
            if (length > .001f)
            {
                Vector3 axis = offset / length;
                pivot += axis * FreePath(anchor, axis, length, radius);
            }
            Vector3 back = rotation * Vector3.back;
            float limit = FreePath(pivot, back, _boom, radius);
            // Never interpolate through a blocking surface. Only damp the return into free space.
            _clearance = limit < _clearance ? limit : Mathf.Lerp(_clearance, limit, Blend(10f, dt));
            transform.SetPositionAndRotation(pivot + back * _clearance, rotation);
        }

        private float FreePath(Vector3 origin, Vector3 direction, float reach, float radius)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, _hits, reach,
                collisionLayers, QueryTriggerInteraction.Ignore);
            var hits = _hits;
            if (count == hits.Length)
            {
                hits = Physics.SphereCastAll(origin, radius, direction, reach, collisionLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float limit = Nearest(hits, count, reach, .035f);
            // A sphere cast skips colliders already touching the start of the sweep.
            if (limit > 0f)
            {
                count = Physics.RaycastNonAlloc(origin, direction, _hits, limit + radius,
                    collisionLayers, QueryTriggerInteraction.Ignore);
                limit = Nearest(_hits, count, limit, radius + .035f);
            }
            return limit;
        }

        private float Nearest(RaycastHit[] hits, int count, float limit, float padding)
        {
            for (int i = 0; i < count; i++)
            {
                Collider obstacle = hits[i].collider;
                if (!obstacle || (playerRoot && obstacle.transform.IsChildOf(playerRoot))) continue;
                limit = Mathf.Min(limit, Mathf.Max(0f, hits[i].distance - padding));
            }
            return limit;
        }

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}


