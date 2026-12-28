using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Vehicles
{
    public enum VehicleAudioProfile
    {
        AutoRickshaw = 0,
        Sedan = 1,
        KsrtcBus = 2,
        Motorcycle = 3,
        Suv = 4,
        TwoStrokeScooter = 5
    }

    /// <summary>
    /// Adds working night/rain headlights (L toggle), bright red brake taillights + road brake glow,
    /// RPM-reactive exhaust smoke, and dual-layer GTA engine audio, horn, tire skid, door shut, and crash SFX.
    /// Supports per-vehicle custom AudioClips in the Inspector with upgraded per-vehicle procedural fallbacks.
    /// </summary>
    [RequireComponent(typeof(KeralaVehicleController))]
    public class KeralaVehiclePolish : MonoBehaviour
    {
        [Header("Profile & Lights")]
        [SerializeField] private VehicleAudioProfile audioProfile = VehicleAudioProfile.AutoRickshaw;
        [Tooltip("Auto-selects Motorcycle, AutoRickshaw, Suv, KsrtcBus, or Sedan profile from the vehicle name/type.")]
        [SerializeField] private bool autoDetectAudioProfile = true;
        [SerializeField] private Light headlightBeam;
        [SerializeField] private List<Renderer> headlightRenderers = new List<Renderer>();
        [SerializeField] private List<Renderer> taillightRenderers = new List<Renderer>();

        [Header("Custom Audio Clips (Optional Override - Drop .wav/.ogg Here)")]
        [Tooltip("Optional engine ignition / starter crank clip played when entering the vehicle.")]
        [SerializeField] private AudioClip customEngineStartClip;
        [Tooltip("Dedicated idle loop played when stationary / at low RPM.")]
        [SerializeField] private AudioClip customEngineIdleClip;
        [Tooltip("Low / mid-RPM driving loop.")]
        [SerializeField] private AudioClip customEngineLowClip;
        [Tooltip("Optional high-RPM / full-throttle driving loop.")]
        [SerializeField] private AudioClip customEngineHighClip;
        [SerializeField] private AudioClip customHornClip;
        [SerializeField] private AudioClip customSkidClip;
        [SerializeField] private AudioClip customDoorClip;
        [SerializeField] private AudioClip customCrashClip;

        [Header("Audio Tuning (Editable)")]
        [SerializeField] private bool playEngineStartupOnEnter = true;
        [Tooltip("When enabled (GTA IV/V style), engine keeps idling softly after you exit the vehicle.")]
        [SerializeField] private bool keepEngineIdlingOnExit = false;
        [SerializeField, Min(0f)] private float startupFlareSeconds = 0.55f;
        [SerializeField, Range(0f, 1.5f)] private float startupVolumeScale = 1f;
        [SerializeField, Range(0.05f, 1.5f)] private float minIdleEngineVolume = 0.44f;
        [SerializeField, Range(0.3f, 2.5f)] private float enginePitchMultiplier = 1f;
        [SerializeField, Range(0f, 1.5f)] private float engineVolumeScale = 1f;
        [SerializeField, Range(0f, 1.5f)] private float hornVolumeScale = 1f;
        [SerializeField, Range(0f, 1.5f)] private float skidVolumeScale = 1f;
        [SerializeField, Range(0f, 1f)] private float audioSpatialBlend = 0.2f;

        [Header("GTA Exhaust Smoke (Editable)")]
        [SerializeField] private bool enableExhaustSmoke = true;
        [Tooltip("Optional custom tailpipe transform. Leave empty to auto-detect rear exhaust position.")]
        [SerializeField] private Transform exhaustAnchor;
        [SerializeField] private bool autoDetectExhaustPosition = true;
        [SerializeField] private Vector3 exhaustLocalOffset = Vector3.zero;
        [SerializeField, Min(0.2f)] private float exhaustSizeScale = 1f;
        [SerializeField, Min(0f)] private float idleExhaustRate = 5f;
        [SerializeField, Min(0f)] private float throttleExhaustRate = 20f;
        [SerializeField] private bool useVehicleTypeExhaustTint = true;
        [SerializeField] private Color idleExhaustColor = new Color(0.80f, 0.82f, 0.84f, 0.18f);
        [SerializeField] private Color throttleExhaustColor = new Color(0.68f, 0.70f, 0.74f, 0.34f);
        [SerializeField] private Material customExhaustMaterial;
        [SerializeField] private Texture2D customExhaustTexture;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Dictionary<VehicleAudioProfile, AudioClip> SharedStartEngineClips = new Dictionary<VehicleAudioProfile, AudioClip>();
        private static readonly Dictionary<VehicleAudioProfile, AudioClip> SharedIdleEngineClips = new Dictionary<VehicleAudioProfile, AudioClip>();
        private static readonly Dictionary<VehicleAudioProfile, AudioClip> SharedLowEngineClips = new Dictionary<VehicleAudioProfile, AudioClip>();
        private static readonly Dictionary<VehicleAudioProfile, AudioClip> SharedHighEngineClips = new Dictionary<VehicleAudioProfile, AudioClip>();
        private static readonly Dictionary<VehicleAudioProfile, AudioClip> SharedHornClips = new Dictionary<VehicleAudioProfile, AudioClip>();
        private static AudioClip _sharedSkidClip;
        private static AudioClip _sharedDoorClip;
        private static AudioClip _sharedCrashClip;

        private KeralaVehicleController _vehicle;
        private DamageableTarget _damageTarget;
        private ParticleSystem _exhaustPs;
        private float _exhaustBaseSize = 0.24f;
        private AudioSource _engineIdleSource;
        private AudioSource _engineLowSource;
        private AudioSource _engineHighSource;
        private AudioSource _hornSource;
        private float _passHornUntil;

        internal void SignalPass()
        {
            if (!_hornSource || !_hornSource.clip || _vehicle.IsDriven) return;
            _passHornUntil = Time.time + .32f;
            _hornSource.volume = .43f * hornVolumeScale;
            _hornSource.Play();
        }
        private AudioSource _skidSource;
        private AudioSource _sfxSource;
        private AudioClip _activeStartClip;
        private AudioClip _activeCrashClip;
        private AudioClip _activeDoorClip;
        private VehicleAudioProfile _effectiveProfile;
        private Light _brakeGlowLight;

        private TimeOfDayManager _timeManager;
        private KeralaWeatherManager _weatherManager;

        private readonly List<Material> _headMats = new List<Material>();
        private readonly List<Material> _tailMats = new List<Material>();

        private bool _manualLightsOverride;
        private bool _headlightsOn;
        private bool _headlightBroken;
        private bool _taillightBroken;
        private bool _wasDriven;
        private bool _engineRunningIdle;
        private float _lastCrashTime;
        private float _startupFlareUntil = -10f;

        private void Awake()
        {
            _vehicle = GetComponent<KeralaVehicleController>();
            _damageTarget = GetComponent<DamageableTarget>();
            _effectiveProfile = ResolveEffectiveProfile();

            AutoFindLightsIfEmpty();
            CacheInstanceMaterials();
            EnsureBrakeGlowLight();
            EnsureExhaustSmoke();
            EnsureAudioSources();

            _timeManager = FindFirstObjectByType<TimeOfDayManager>();
            _weatherManager = FindFirstObjectByType<KeralaWeatherManager>();

            if (headlightBeam != null) headlightBeam.enabled = false;
            if (_brakeGlowLight != null) _brakeGlowLight.enabled = false;
            ApplyLightVisuals(false, false);
        }

        private void Start()
        {
            if (_damageTarget == null)
            {
                _damageTarget = GetComponent<DamageableTarget>();
            }
        }

        private void Update()
        {
            if (_vehicle == null) return;

            bool driven = _vehicle.IsDriven && (!_vehicle.ChangingSeat || _wasDriven);
            if (_passHornUntil > 0 && (driven || Time.time >= _passHornUntil))
            {
                _passHornUntil = 0;
                if (_hornSource) _hornSource.Stop();
            }
            bool isDefeated = _damageTarget != null && _damageTarget.IsDefeated;
            if (driven != _wasDriven)
            {
                _wasDriven = driven;
                if (!_vehicle.IsMotorcycle) PlayDoorSound();

                if (driven && !isDefeated)
                {
                    if (!_engineRunningIdle)
                    {
                        TriggerEngineStartup();
                    }
                    _engineRunningIdle = true;
                }
                else
                {
                    _manualLightsOverride = false;
                    _startupFlareUntil = -10f;
                    if (keepEngineIdlingOnExit && !isDefeated)
                    {
                        _engineRunningIdle = true;
                        StopDrivingExtrasOnly();
                    }
                    else
                    {
                        _engineRunningIdle = false;
                        StopLoopAudio();
                    }
                }
            }

            if (isDefeated)
            {
                _engineRunningIdle = false;
                _headlightsOn = false;
                StopLoopAudio();
            }
            else if (driven)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.lKey.wasPressedThisFrame)
                {
                    _manualLightsOverride = true;
                    _headlightsOn = !_headlightsOn;
                }
                else if (!_manualLightsOverride)
                {
                    _headlightsOn = ShouldAutoHeadlightsBeOn();
                }

                UpdateEngineHornAndSkidAudio(kb);
            }
            else
            {
                _headlightsOn = ShouldAutoHeadlightsBeOn();
                if (_engineRunningIdle && keepEngineIdlingOnExit)
                {
                    UpdateEngineHornAndSkidAudio(null);
                }
            }

            bool canLight = !isDefeated;
            if (headlightBeam != null)
            {
                headlightBeam.enabled = canLight && driven && _headlightsOn && !_headlightBroken;
            }

            if (_brakeGlowLight != null)
            {
                _brakeGlowLight.enabled = canLight && driven && _vehicle.IsBraking && !_taillightBroken;
            }

            ApplyLightVisuals(canLight && _headlightsOn && !_headlightBroken, canLight && _vehicle.IsBraking && !_taillightBroken);
            UpdateExhaustSmoke();
        }

        public void SetHeadlightBroken(bool broken)
        {
            _headlightBroken = broken;
            if (broken && headlightBeam != null) headlightBeam.enabled = false;
        }

        public void SetTaillightBroken(bool broken)
        {
            _taillightBroken = broken;
            if (broken && _brakeGlowLight != null) _brakeGlowLight.enabled = false;
        }

        public void RestoreBrokenLights()
        {
            _headlightBroken = false;
            _taillightBroken = false;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!_vehicle.IsDriven || _sfxSource == null || _activeCrashClip == null) return;
            if (Time.time - _lastCrashTime < 0.35f) return;

            float impact = collision.relativeVelocity.magnitude;
            if (impact > 3.2f)
            {
                _lastCrashTime = Time.time;
                float vol = Mathf.InverseLerp(3.2f, 22f, impact) * 0.65f + 0.15f;
                _sfxSource.pitch = Random.Range(0.88f, 1.12f);
                _sfxSource.PlayOneShot(_activeCrashClip, vol);
            }
        }

        private bool ShouldAutoHeadlightsBeOn()
        {
            if (_timeManager != null)
            {
                float h = _timeManager.TimeOfDayHours;
                if (h >= 17.6f || h <= 6.2f) return true;
            }

            if (_weatherManager != null && _weatherManager.CurrentWeather == KeralaWeatherType.MonsoonRain)
            {
                return true;
            }

            return false;
        }

        private void UpdateEngineHornAndSkidAudio(Keyboard kb)
        {
            float rpmNorm = _vehicle.RpmNormalized;
            float throttle = _vehicle.IsDriven ? Mathf.Abs(_vehicle.ThrottleInput) : 0f;

            float flare = 0f;
            if (Time.time < _startupFlareUntil && startupFlareSeconds > 0.01f)
            {
                float remain = (_startupFlareUntil - Time.time) / startupFlareSeconds;
                flare = Mathf.Sin(remain * Mathf.PI) * 0.30f;
            }

            bool isTwoStroke = _effectiveProfile == VehicleAudioProfile.TwoStrokeScooter;
            float shiftDuck = _vehicle.IsShifting ? (isTwoStroke ? 0.58f : 0.78f) : 1f;
            float effectiveRpm = Mathf.Clamp01(Mathf.Max(rpmNorm, flare));
            float load = Mathf.Clamp01(effectiveRpm * 0.72f + throttle * 0.38f);
            float pitchLerp = isTwoStroke ? 16f : 11f;
            float volLerp = isTwoStroke ? 14f : 9f;

            bool hasIdleLayer = _engineIdleSource != null && _engineIdleSource.clip != null;
            bool hasLowLayer = _engineLowSource != null && _engineLowSource.clip != null;
            bool hasHighLayer = _engineHighSource != null && _engineHighSource.clip != null;

            if (hasIdleLayer)
            {
                if (!_engineIdleSource.isPlaying) _engineIdleSource.Play();

                float idlePitch = enginePitchMultiplier * ((hasLowLayer || hasHighLayer)
                    ? (isTwoStroke
                        ? Mathf.Lerp(0.94f, 1.32f, effectiveRpm)
                        : Mathf.Lerp(0.96f, 1.18f, effectiveRpm))
                    : Mathf.Lerp(0.94f, 1.58f, effectiveRpm));
                float idleFade = (hasLowLayer || hasHighLayer)
                    ? Mathf.Clamp01(isTwoStroke ? (1.16f - load * 2.05f) : (1.12f - load * 1.65f))
                    : 1f;
                float idleVol = minIdleEngineVolume * idleFade * engineVolumeScale * shiftDuck;

                _engineIdleSource.pitch = Mathf.Lerp(_engineIdleSource.pitch, idlePitch, Time.deltaTime * (isTwoStroke ? 14f : 10f));
                _engineIdleSource.volume = Mathf.Lerp(_engineIdleSource.volume, idleVol, Time.deltaTime * volLerp);
            }

            if (hasLowLayer)
            {
                if (!_engineLowSource.isPlaying) _engineLowSource.Play();

                float lowPitch = enginePitchMultiplier * (hasHighLayer
                    ? (isTwoStroke
                        ? Mathf.Lerp(0.72f, 1.50f, effectiveRpm)
                        : Mathf.Lerp(0.88f, 1.38f, effectiveRpm))
                    : Mathf.Lerp(0.88f, 1.62f, effectiveRpm));

                float lowFade = 1f;
                if (hasIdleLayer && hasHighLayer)
                {
                    lowFade = isTwoStroke
                        ? Mathf.InverseLerp(0.06f, 0.34f, load) * Mathf.Clamp01(1.32f - load * 1.05f)
                        : Mathf.InverseLerp(0.05f, 0.42f, load) * Mathf.Clamp01(1.25f - load * 0.75f);
                }
                else if (hasIdleLayer)
                {
                    lowFade = Mathf.InverseLerp(0.08f, 0.55f, load);
                }
                else if (hasHighLayer)
                {
                    lowFade = Mathf.Clamp01(1.18f - load * 0.78f);
                }

                float lowBaseVol = hasIdleLayer
                    ? Mathf.Lerp(0.20f, isTwoStroke ? 0.62f : 0.56f, load)
                    : Mathf.Lerp(minIdleEngineVolume, Mathf.Max(minIdleEngineVolume, 0.56f), load);
                float lowVol = lowBaseVol * lowFade * engineVolumeScale * shiftDuck;

                _engineLowSource.pitch = Mathf.Lerp(_engineLowSource.pitch, lowPitch, Time.deltaTime * pitchLerp);
                _engineLowSource.volume = Mathf.Lerp(_engineLowSource.volume, lowVol, Time.deltaTime * volLerp);
            }

            if (hasHighLayer)
            {
                if (!_engineHighSource.isPlaying) _engineHighSource.Play();

                float highPitch = enginePitchMultiplier * (isTwoStroke
                    ? Mathf.Lerp(0.96f, 1.88f, effectiveRpm)
                    : Mathf.Lerp(0.82f, 1.50f, effectiveRpm));
                float highFade = isTwoStroke
                    ? Mathf.InverseLerp(0.32f, 0.90f, load)
                    : Mathf.InverseLerp(0.24f, 0.92f, load);
                float highVol = Mathf.Lerp(isTwoStroke ? 0.0f : 0.04f, isTwoStroke ? 0.64f : 0.54f, highFade) * engineVolumeScale * shiftDuck;

                _engineHighSource.pitch = Mathf.Lerp(_engineHighSource.pitch, highPitch, Time.deltaTime * pitchLerp);
                _engineHighSource.volume = Mathf.Lerp(_engineHighSource.volume, highVol, Time.deltaTime * volLerp);
            }

            if (_hornSource != null && _hornSource.clip != null)
            {
                bool hornHeld = (kb != null && kb.hKey.isPressed) || Time.time < _passHornUntil;
                _hornSource.volume = 0.55f * hornVolumeScale;
                if (hornHeld && !_hornSource.isPlaying)
                {
                    _hornSource.pitch = 1f;
                    _hornSource.Play();
                }
                else if (!hornHeld && _hornSource.isPlaying)
                {
                    _hornSource.Stop();
                }
            }

            if (_skidSource != null && _skidSource.clip != null)
            {
                float slip = _vehicle.LateralSlipAmount;
                if (slip > 0.3f)
                {
                    if (!_skidSource.isPlaying) _skidSource.Play();
                    _skidSource.volume = Mathf.Lerp(0f, 0.34f, (slip - 0.3f) / 0.7f) * skidVolumeScale;
                    _skidSource.pitch = Mathf.Lerp(0.88f, 1.22f, slip);
                }
                else if (_skidSource.isPlaying)
                {
                    _skidSource.Stop();
                }
            }
        }

        private void PlayDoorSound()
        {
            if (_sfxSource != null && _activeDoorClip != null)
            {
                _sfxSource.pitch = Random.Range(0.95f, 1.06f);
                _sfxSource.PlayOneShot(_activeDoorClip, 0.52f);
            }
        }

        private void TriggerEngineStartup()
        {
            if (!playEngineStartupOnEnter) return;

            _startupFlareUntil = Time.time + startupFlareSeconds;
            if (_sfxSource != null && _activeStartClip != null)
            {
                _sfxSource.pitch = enginePitchMultiplier;
                _sfxSource.PlayOneShot(_activeStartClip, 0.72f * startupVolumeScale);
            }

            if (_engineIdleSource != null && _engineIdleSource.clip != null && !_engineIdleSource.isPlaying)
            {
                _engineIdleSource.pitch = enginePitchMultiplier * 0.98f;
                _engineIdleSource.volume = minIdleEngineVolume * 0.65f * engineVolumeScale;
                _engineIdleSource.Play();
            }
            else if (_engineLowSource != null && _engineLowSource.clip != null && !_engineLowSource.isPlaying)
            {
                _engineLowSource.pitch = enginePitchMultiplier * 0.96f;
                _engineLowSource.volume = minIdleEngineVolume * 0.5f * engineVolumeScale;
                _engineLowSource.Play();
            }
        }

        private void StopDrivingExtrasOnly()
        {
            if (_hornSource != null && _hornSource.isPlaying) _hornSource.Stop();
            if (_skidSource != null && _skidSource.isPlaying) _skidSource.Stop();
        }

        private void StopLoopAudio()
        {
            if (_engineIdleSource != null && _engineIdleSource.isPlaying) _engineIdleSource.Stop();
            if (_engineLowSource != null && _engineLowSource.isPlaying) _engineLowSource.Stop();
            if (_engineHighSource != null && _engineHighSource.isPlaying) _engineHighSource.Stop();
            if (_hornSource != null && _hornSource.isPlaying) _hornSource.Stop();
            if (_skidSource != null && _skidSource.isPlaying) _skidSource.Stop();
        }

        private void ApplyLightVisuals(bool headlightsOn, bool braking)
        {
            Color headBase = headlightsOn ? new Color(1.0f, 0.98f, 0.88f, 1f) : new Color(0.85f, 0.82f, 0.72f, 1f);
            Color headEmit = headlightsOn ? new Color(1.0f, 0.95f, 0.78f, 1f) * 2.8f : Color.black;
            for (int i = 0; i < _headMats.Count; i++)
            {
                Material m = _headMats[i];
                if (m == null) continue;
                if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, headBase);
                if (m.HasProperty(EmissionColorId)) m.SetColor(EmissionColorId, headEmit);
            }

            Color tailBase = braking
                ? new Color(1.0f, 0.16f, 0.12f, 1f)
                : (headlightsOn ? new Color(0.75f, 0.08f, 0.08f, 1f) : new Color(0.35f, 0.05f, 0.05f, 1f));

            Color tailEmit = braking
                ? new Color(1.0f, 0.08f, 0.05f, 1f) * 4.5f
                : (headlightsOn ? new Color(0.65f, 0.04f, 0.04f, 1f) * 0.9f : Color.black);

            for (int i = 0; i < _tailMats.Count; i++)
            {
                Material m = _tailMats[i];
                if (m == null) continue;
                if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, tailBase);
                if (m.HasProperty(EmissionColorId)) m.SetColor(EmissionColorId, tailEmit);
            }
        }

        private void AutoFindLightsIfEmpty()
        {
            if (headlightBeam == null)
            {
                headlightBeam = GetComponentInChildren<Light>(true);
            }

            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in renderers)
            {
                if (r.gameObject.name.Contains("Headlight") && !headlightRenderers.Contains(r))
                {
                    headlightRenderers.Add(r);
                }
                else if (r.gameObject.name.Contains("Taillight") && !taillightRenderers.Contains(r))
                {
                    taillightRenderers.Add(r);
                }
            }
        }

        private void CacheInstanceMaterials()
        {
            foreach (Renderer r in headlightRenderers)
            {
                if (r == null) continue;
                Material m = r.material; // Creates safe per-vehicle instance for SRP Batcher emission.
                m.EnableKeyword("_EMISSION");
                _headMats.Add(m);
            }

            foreach (Renderer r in taillightRenderers)
            {
                if (r == null) continue;
                Material m = r.material;
                m.EnableKeyword("_EMISSION");
                _tailMats.Add(m);
            }
        }

        private void EnsureBrakeGlowLight()
        {
            Transform existing = transform.Find("BrakeGlowLight");
            if (existing != null)
            {
                _brakeGlowLight = existing.GetComponent<Light>();
                return;
            }

            float backZ = -1.45f;
            if (taillightRenderers.Count > 0 && taillightRenderers[0] != null)
            {
                backZ = transform.InverseTransformPoint(taillightRenderers[0].transform.position).z - 0.35f;
            }

            GameObject go = new GameObject("BrakeGlowLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.72f, backZ);

            _brakeGlowLight = go.AddComponent<Light>();
            _brakeGlowLight.type = LightType.Point;
            _brakeGlowLight.color = new Color(1.0f, 0.08f, 0.05f);
            _brakeGlowLight.range = 5.5f;
            _brakeGlowLight.intensity = 7.5f;
            _brakeGlowLight.shadows = LightShadows.None;
            _brakeGlowLight.enabled = false;
        }

        private void EnsureExhaustSmoke()
        {
            if (!enableExhaustSmoke) return;

            Transform parent = transform;
            Vector3 localPos = ComputeExhaustLocalPosition(out _exhaustBaseSize);
            if (exhaustAnchor != null)
            {
                parent = exhaustAnchor;
                localPos = Vector3.zero;
            }
            else if (_vehicle != null && _vehicle.IsMotorcycle && _vehicle.LeanVisualPivot != null)
            {
                parent = _vehicle.LeanVisualPivot;
            }

            GameObject go = new GameObject("ExhaustSmokePS");
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-10f, 180f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(_exhaustBaseSize * 0.7f, _exhaustBaseSize * 1.25f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = idleExhaustColor;
            main.gravityModifier = -0.10f;
            main.maxParticles = 96;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = idleExhaustRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.05f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.5f, 1.1f),
                new Keyframe(1f, 1.85f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.85f, 0.85f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            Material mat = customExhaustMaterial != null ? customExhaustMaterial
                         : customExhaustTexture != null ? VehicleDamageVfx.CreateUrpParticleMaterial(customExhaustTexture, additive: false)
                         : VehicleDamageVfx.GetSharedSmokeMaterial();

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sortMode = ParticleSystemSortMode.Distance;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.SetActive(true);
            _exhaustPs = ps;
        }

        private Vector3 ComputeExhaustLocalPosition(out float baseSize)
        {
            BoxCollider box = GetComponent<BoxCollider>();
            bool isBike = _vehicle != null && _vehicle.IsMotorcycle;
            string vehName = _vehicle != null ? _vehicle.VehicleName.ToLowerInvariant() : gameObject.name.ToLowerInvariant();
            bool isAuto = _effectiveProfile == VehicleAudioProfile.AutoRickshaw || vehName.Contains("auto") || vehName.Contains("rickshaw");
            bool isBus = _effectiveProfile == VehicleAudioProfile.KsrtcBus || vehName.Contains("bus");

            baseSize = (isBike ? 0.16f : isAuto ? 0.22f : isBus ? 0.34f : 0.22f) * exhaustSizeScale;

            if (!autoDetectExhaustPosition)
            {
                return exhaustLocalOffset;
            }

            Vector3 c = box != null ? box.center : Vector3.zero;
            Vector3 s = box != null ? box.size : new Vector3(1.7f, 1.1f, 3.6f);
            float rearZ = c.z - s.z * 0.5f;

            if (isBike)
            {
                return new Vector3(0.20f, 0.34f, rearZ + 0.04f) + exhaustLocalOffset;
            }

            if (isAuto)
            {
                return new Vector3(0.32f, 0.24f, rearZ - 0.02f) + exhaustLocalOffset;
            }

            if (isBus)
            {
                return new Vector3(s.x * 0.30f, 0.34f, rearZ - 0.02f) + exhaustLocalOffset;
            }

            return new Vector3(-s.x * 0.28f, 0.26f, rearZ - 0.02f) + exhaustLocalOffset;
        }

        private void UpdateExhaustSmoke()
        {
            if (_exhaustPs == null) return;

            bool isDefeated = _damageTarget != null && _damageTarget.IsDefeated;
            bool shouldEmit = enableExhaustSmoke && _vehicle != null && _vehicle.IsEngineRunning && !isDefeated;

            var em = _exhaustPs.emission;
            if (!shouldEmit)
            {
                em.enabled = false;
                if (_exhaustPs.isEmitting)
                {
                    _exhaustPs.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
                return;
            }

            float rpmNorm = _vehicle.RpmNormalized;
            float throttle = Mathf.Abs(_vehicle.ThrottleInput);
            float load = Mathf.Clamp01(Mathf.Max(rpmNorm, throttle));

            Color idleTint = idleExhaustColor;
            Color loadTint = throttleExhaustColor;
            float rateBoost = 1f;

            if (useVehicleTypeExhaustTint)
            {
                if (_effectiveProfile == VehicleAudioProfile.KsrtcBus)
                {
                    // Heavy diesel soot puff on KSRTC Bus under load.
                    idleTint = new Color(0.55f, 0.56f, 0.58f, 0.24f);
                    loadTint = new Color(0.24f, 0.24f, 0.26f, 0.48f);
                    rateBoost = 1.35f;
                }
                else if (_effectiveProfile == VehicleAudioProfile.AutoRickshaw || _effectiveProfile == VehicleAudioProfile.TwoStrokeScooter)
                {
                    // Classic Kerala 2-stroke bluish-white oil-mix exhaust.
                    idleTint = new Color(0.76f, 0.82f, 0.90f, 0.24f);
                    loadTint = new Color(0.62f, 0.70f, 0.82f, 0.44f);
                    rateBoost = _effectiveProfile == VehicleAudioProfile.TwoStrokeScooter ? 1.25f : 1.15f;
                }
            }

            var main = _exhaustPs.main;
            main.startColor = Color.Lerp(idleTint, loadTint, load);
            float speedScale = Mathf.Lerp(0.95f, 3.1f, load);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedScale * 0.75f, speedScale * 1.15f);
            float sizeMul = Mathf.Lerp(0.72f, 1.32f, load);
            main.startSize = new ParticleSystem.MinMaxCurve(_exhaustBaseSize * sizeMul * 0.75f, _exhaustBaseSize * sizeMul * 1.25f);

            em.enabled = true;
            em.rateOverTime = Mathf.Lerp(idleExhaustRate, throttleExhaustRate, load) * rateBoost;

            if (!_exhaustPs.isPlaying)
            {
                _exhaustPs.Play();
            }
        }

        private VehicleAudioProfile ResolveEffectiveProfile()
        {
            if (!autoDetectAudioProfile || _vehicle == null)
            {
                return audioProfile;
            }

            string n = _vehicle.VehicleName.ToLowerInvariant();
            if (n.Contains("vespa") || n.Contains("scooter") || n.Contains("chetak")) return VehicleAudioProfile.TwoStrokeScooter;
            if (_vehicle.IsMotorcycle) return VehicleAudioProfile.Motorcycle;

            if (n.Contains("bus") || n.Contains("ksrtc")) return VehicleAudioProfile.KsrtcBus;
            if (n.Contains("auto") || n.Contains("rickshaw")) return VehicleAudioProfile.AutoRickshaw;
            if (n.Contains("explorer") || n.Contains("suv") || n.Contains("jeep")) return VehicleAudioProfile.Suv;
            return VehicleAudioProfile.Sedan;
        }

        private void EnsureAudioSources()
        {
            EnsureSharedClips(_effectiveProfile);

            bool anyCustomEngine = customEngineIdleClip != null || customEngineLowClip != null || customEngineHighClip != null;

            AudioClip idleClip = customEngineIdleClip != null
                ? customEngineIdleClip
                : (!anyCustomEngine ? SharedIdleEngineClips[_effectiveProfile] : null);

            AudioClip lowClip = customEngineLowClip != null
                ? customEngineLowClip
                : (!anyCustomEngine ? SharedLowEngineClips[_effectiveProfile] : null);

            AudioClip highClip = customEngineHighClip != null
                ? customEngineHighClip
                : (!anyCustomEngine ? SharedHighEngineClips[_effectiveProfile] : null);

            AudioClip hornClip = customHornClip != null ? customHornClip : SharedHornClips[_effectiveProfile];
            AudioClip skidClip = customSkidClip != null ? customSkidClip : _sharedSkidClip;
            _activeStartClip = customEngineStartClip != null ? customEngineStartClip : SharedStartEngineClips[_effectiveProfile];
            _activeDoorClip = customDoorClip != null ? customDoorClip : _sharedDoorClip;
            _activeCrashClip = customCrashClip != null ? customCrashClip : _sharedCrashClip;

            _engineIdleSource = CreateSource(idleClip, loop: true, spatialBlend: audioSpatialBlend, volume: 0.44f);
            _engineLowSource = CreateSource(lowClip, loop: true, spatialBlend: audioSpatialBlend, volume: 0f);
            _engineHighSource = CreateSource(highClip, loop: true, spatialBlend: audioSpatialBlend, volume: 0f);
            _hornSource = CreateSource(hornClip, loop: true, spatialBlend: audioSpatialBlend, volume: 0.55f);
            _skidSource = CreateSource(skidClip, loop: true, spatialBlend: Mathf.Max(audioSpatialBlend, 0.25f), volume: 0.28f);
            _sfxSource = CreateSource(null, loop: false, spatialBlend: audioSpatialBlend, volume: 0.55f);
        }

        private AudioSource CreateSource(AudioClip clip, bool loop, float spatialBlend, float volume)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.volume = volume;
            return src;
        }

        private static void EnsureSharedClips(VehicleAudioProfile profile)
        {
            const int sampleRate = 22050;

            if (!SharedStartEngineClips.ContainsKey(profile))
            {
                SharedStartEngineClips[profile] = BuildEngineStartClip(profile, sampleRate);
            }

            if (!SharedIdleEngineClips.ContainsKey(profile))
            {
                SharedIdleEngineClips[profile] = BuildCombustionEngineClip(profile, highRpm: false, sampleRate, isIdle: true);
            }

            if (!SharedLowEngineClips.ContainsKey(profile))
            {
                SharedLowEngineClips[profile] = BuildCombustionEngineClip(profile, highRpm: false, sampleRate, isIdle: false);
            }

            if (!SharedHighEngineClips.ContainsKey(profile))
            {
                SharedHighEngineClips[profile] = BuildCombustionEngineClip(profile, highRpm: true, sampleRate, isIdle: false);
            }

            if (!SharedHornClips.ContainsKey(profile))
            {
                SharedHornClips[profile] = BuildHornClip(profile, sampleRate);
            }

            if (_sharedSkidClip == null)
            {
                int samples = sampleRate;
                float[] data = new float[samples];
                System.Random rng = new System.Random(101);
                float lp = 0f;
                for (int i = 0; i < samples; i++)
                {
                    float t = i / (float)sampleRate;
                    float mod = Mathf.Sin(2f * Mathf.PI * 19f * t) * 1.1f;
                    float squeal = Mathf.Sin(2f * Mathf.PI * 860f * t + mod) * 0.42f + Mathf.Sin(2f * Mathf.PI * 1290f * t) * 0.18f;
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = Mathf.Lerp(lp, noise, 0.22f);
                    data[i] = Mathf.Clamp((squeal + lp * 0.55f) * 0.40f, -0.8f, 0.8f);
                }
                MakeSeamlessLoop(data, 512);
                _sharedSkidClip = AudioClip.Create("ProceduralTireSkid", samples, 1, sampleRate, false);
                _sharedSkidClip.SetData(data, 0);
            }

            if (_sharedDoorClip == null)
            {
                int samples = sampleRate / 5;
                float[] data = new float[samples];
                for (int i = 0; i < samples; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = Mathf.Exp(-t * 28f);
                    float thump = Mathf.Sin(2f * Mathf.PI * 88f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 195f * t);
                    data[i] = Mathf.Clamp(thump * env * 0.72f, -0.85f, 0.85f);
                }
                _sharedDoorClip = AudioClip.Create("ProceduralDoorThud", samples, 1, sampleRate, false);
                _sharedDoorClip.SetData(data, 0);
            }

            if (_sharedCrashClip == null)
            {
                int samples = sampleRate / 3;
                float[] data = new float[samples];
                System.Random rng = new System.Random(777);
                float lp = 0f;
                for (int i = 0; i < samples; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = Mathf.Exp(-t * 14f);
                    float boom = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.72f;
                    float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = Mathf.Lerp(lp, noise, 0.28f);
                    data[i] = Mathf.Clamp((boom + lp * 0.65f) * env * 0.85f, -0.9f, 0.9f);
                }
                _sharedCrashClip = AudioClip.Create("ProceduralCrashImpact", samples, 1, sampleRate, false);
                _sharedCrashClip.SetData(data, 0);
            }
        }

        private static AudioClip BuildCombustionEngineClip(VehicleAudioProfile profile, bool highRpm, int sampleRate, bool isIdle)
        {
            int samples = sampleRate;
            float[] data = new float[samples];
            System.Random rng = new System.Random((int)profile * 97 + (highRpm ? 31 : (isIdle ? 5 : 11)));

            float pulseHz;
            float bodyHz;
            float pulseSharpness;
            float noiseAmount;
            float filterAlpha;

            switch (profile)
            {
                case VehicleAudioProfile.Motorcycle:
                    // Deep single-cylinder Jawa 350 thump clearly audible at idle & rev.
                    pulseHz = highRpm ? 38f : (isIdle ? 13f : 22f);
                    bodyHz = highRpm ? 140f : (isIdle ? 86f : 104f);
                    pulseSharpness = 3.0f;
                    noiseAmount = highRpm ? 0.36f : (isIdle ? 0.18f : 0.26f);
                    filterAlpha = highRpm ? 0.28f : 0.20f;
                    break;

                case VehicleAudioProfile.TwoStrokeScooter:
                    // Distinct classic Vespa 2-stroke reed-valve putt-putt & high-ringing rev.
                    pulseHz = highRpm ? 64f : (isIdle ? 21f : 36f);
                    bodyHz = highRpm ? 196f : (isIdle ? 112f : 142f);
                    pulseSharpness = 3.2f;
                    noiseAmount = highRpm ? 0.34f : (isIdle ? 0.16f : 0.24f);
                    filterAlpha = highRpm ? 0.36f : 0.24f;
                    break;

                case VehicleAudioProfile.AutoRickshaw:
                    // Lively 2-stroke putt-putt / scooter chug.
                    pulseHz = highRpm ? 52f : (isIdle ? 19f : 30f);
                    bodyHz = highRpm ? 165f : (isIdle ? 102f : 122f);
                    pulseSharpness = 2.6f;
                    noiseAmount = highRpm ? 0.34f : (isIdle ? 0.17f : 0.24f);
                    filterAlpha = highRpm ? 0.32f : 0.22f;
                    break;

                case VehicleAudioProfile.KsrtcBus:
                    // Heavy diesel clatter + turbo growl audible on any speaker.
                    pulseHz = highRpm ? 34f : (isIdle ? 12f : 20f);
                    bodyHz = highRpm ? 118f : (isIdle ? 76f : 92f);
                    pulseSharpness = 2.8f;
                    noiseAmount = highRpm ? 0.42f : (isIdle ? 0.24f : 0.30f);
                    filterAlpha = highRpm ? 0.25f : 0.18f;
                    break;

                case VehicleAudioProfile.Suv:
                    // Throaty 4x4 SUV V6 rumble.
                    pulseHz = highRpm ? 44f : (isIdle ? 16f : 26f);
                    bodyHz = highRpm ? 148f : (isIdle ? 94f : 114f);
                    pulseSharpness = 2.2f;
                    noiseAmount = highRpm ? 0.30f : (isIdle ? 0.16f : 0.22f);
                    filterAlpha = highRpm ? 0.28f : 0.20f;
                    break;

                default: // Sedan
                    // Warm 4-cylinder compact car idle & hum.
                    pulseHz = highRpm ? 48f : (isIdle ? 18f : 28f);
                    bodyHz = highRpm ? 156f : (isIdle ? 98f : 118f);
                    pulseSharpness = 1.9f;
                    noiseAmount = highRpm ? 0.26f : (isIdle ? 0.14f : 0.20f);
                    filterAlpha = highRpm ? 0.26f : 0.19f;
                    break;
            }

            float lp = 0f;
            float outLp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float firing = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * pulseHz * t), pulseSharpness);
                float exhaustSub = Mathf.Sin(2f * Mathf.PI * bodyHz * t) * 0.62f
                                 + Mathf.Sin(2f * Mathf.PI * (bodyHz * 1.5f) * t) * 0.28f
                                 + Mathf.Sin(2f * Mathf.PI * (bodyHz * 2.0f) * t) * 0.16f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, filterAlpha * 1.4f);

                float sample = (exhaustSub * (0.45f + firing * 0.85f)) + (lp * noiseAmount * (0.55f + firing));
                outLp = Mathf.Lerp(outLp, sample, filterAlpha);
                data[i] = Mathf.Clamp(outLp * 1.28f, -0.90f, 0.90f);
            }

            MakeSeamlessLoop(data, 512);
            string tag = highRpm ? "High" : (isIdle ? "Idle" : "Low");
            AudioClip clip = AudioClip.Create($"ProceduralEngine_{profile}_{tag}", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildEngineStartClip(VehicleAudioProfile profile, int sampleRate)
        {
            float duration = (profile == VehicleAudioProfile.Motorcycle || profile == VehicleAudioProfile.TwoStrokeScooter) ? 0.56f : 0.78f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];
            System.Random rng = new System.Random((int)profile * 131 + 55);

            float crankRate = profile == VehicleAudioProfile.KsrtcBus ? 6.5f
                            : profile == VehicleAudioProfile.TwoStrokeScooter ? 12.0f
                            : profile == VehicleAudioProfile.Motorcycle ? 10.5f
                            : 8.5f;
            float baseTone = profile == VehicleAudioProfile.KsrtcBus ? 92f
                           : profile == VehicleAudioProfile.TwoStrokeScooter ? 148f
                           : profile == VehicleAudioProfile.Motorcycle ? 115f
                           : profile == VehicleAudioProfile.AutoRickshaw ? 135f
                           : 118f;

            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.24f);

                // Phase 1 (0..0.46): starter motor crank pulses; Phase 2 (0.46..1): engine catch & rev flare.
                float val;
                if (u < 0.46f)
                {
                    float crankEnv = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * crankRate * t), 1.8f);
                    float starterWhine = Mathf.Sin(2f * Mathf.PI * 290f * t) * 0.26f + Mathf.Sin(2f * Mathf.PI * 580f * t) * 0.12f;
                    float compression = Mathf.Sin(2f * Mathf.PI * (baseTone * 0.75f) * t) * 0.48f * crankEnv;
                    val = (starterWhine * (0.55f + 0.45f * crankEnv) + compression + lp * 0.22f) * Mathf.Clamp01(u * 10f);
                }
                else
                {
                    float k = (u - 0.46f) / 0.54f;
                    float flareHz = Mathf.Lerp(baseTone * 1.45f, baseTone, k);
                    float bark = Mathf.Sin(2f * Mathf.PI * flareHz * t) * 0.65f
                               + Mathf.Sin(2f * Mathf.PI * (flareHz * 1.5f) * t) * 0.30f;
                    float env = Mathf.Sin(k * Mathf.PI) * 0.35f + (1f - k) * 0.75f;
                    val = (bark + lp * 0.35f) * env;
                }

                data[i] = Mathf.Clamp(val * 0.92f, -0.90f, 0.90f);
            }

            AudioClip clip = AudioClip.Create($"ProceduralEngineStart_{profile}", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildHornClip(VehicleAudioProfile profile, int sampleRate)
        {
            int samples = sampleRate / 2;
            float[] data = new float[samples];

            float fA;
            float fB;
            if (profile == VehicleAudioProfile.KsrtcBus)
            {
                // Deep brassy Kerala bus air horn.
                fA = 186f;
                fB = 234f;
            }
            else if (profile == VehicleAudioProfile.AutoRickshaw || profile == VehicleAudioProfile.TwoStrokeScooter)
            {
                // Crisp scooter/auto horn.
                fA = profile == VehicleAudioProfile.TwoStrokeScooter ? 490f : 460f;
                fB = profile == VehicleAudioProfile.TwoStrokeScooter ? 495f : 464f;
            }
            else
            {
                // Classic dual-tone car/bike horn.
                fA = 370f;
                fB = 466f;
            }

            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float a = Mathf.Sin(2f * Mathf.PI * fA * t) + 0.28f * Mathf.Sin(2f * Mathf.PI * fA * 2f * t);
                float b = Mathf.Sin(2f * Mathf.PI * fB * t) + 0.22f * Mathf.Sin(2f * Mathf.PI * fB * 2f * t);
                float raw = (a + b) * 0.34f;
                lp = Mathf.Lerp(lp, raw, 0.32f);
                data[i] = Mathf.Clamp(lp, -0.82f, 0.82f);
            }

            MakeSeamlessLoop(data, 256);
            AudioClip clip = AudioClip.Create($"ProceduralHorn_{profile}", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void MakeSeamlessLoop(float[] data, int fadeSamples)
        {
            int n = data.Length;
            int fade = Mathf.Min(fadeSamples, n / 4);
            for (int i = 0; i < fade; i++)
            {
                float w = i / (float)fade;
                float startVal = data[i];
                float endVal = data[n - fade + i];
                data[i] = Mathf.Lerp(endVal, startVal, w);
            }
        }

        private void OnDestroy()
        {
            foreach (Material m in _headMats) { if (m != null) Destroy(m); }
            foreach (Material m in _tailMats) { if (m != null) Destroy(m); }
        }
    }
}
