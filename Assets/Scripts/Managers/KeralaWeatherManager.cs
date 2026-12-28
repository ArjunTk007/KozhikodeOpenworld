using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.Managers
{
    public enum KeralaWeatherType
    {
        ClearSunshine,
        CloudyOvercast,
        MonsoonRain
    }

    /// <summary>
    /// Controls Kerala weather states (Sunshine, Cloudy, Monsoon Rain),
    /// camera-local rain particles, and wet glossy road surface transitions.
    /// Press R in Play Mode to cycle weather.
    /// </summary>
    public class KeralaWeatherManager : MonoBehaviour
    {
        [Header("Weather State")]
        [SerializeField] private KeralaWeatherType currentWeather = KeralaWeatherType.ClearSunshine;
        [SerializeField] private float transitionSpeed = 0.45f;
        [SerializeField] private bool autoCycleWeather = false;
        [SerializeField] private float autoCycleMinutes = 3f;

        [Header("Rain Particles")]
        [SerializeField] private ParticleSystem rainParticles;
        [SerializeField] private Transform followCamera;
        [SerializeField] private float rainEmissionRate = 520f;

        [Header("Wet Road Materials")]
        [SerializeField] private List<Material> roadMaterials = new List<Material>();
        [SerializeField] private float drySmoothness = 0.15f;
        [SerializeField] private float wetSmoothness = 0.78f;

        private float _cloudiness;
        private float _wetness;
        private float _cycleTimer;
        private AudioSource _rainAudioSource;
        private static AudioClip _sharedRainClip;
        private readonly Dictionary<Material, Color> _originalColors = new Dictionary<Material, Color>();
        private readonly Dictionary<Material, float> _originalSmoothness = new Dictionary<Material, float>();

        public KeralaWeatherType CurrentWeather => currentWeather;
        public float Cloudiness => _cloudiness;
        public float Wetness => _wetness;

        private void Awake()
        {
            if (followCamera == null && Camera.main != null)
            {
                followCamera = Camera.main.transform;
            }

            foreach (Material mat in roadMaterials)
            {
                if (mat == null || _originalColors.ContainsKey(mat)) continue;
                _originalColors[mat] = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                _originalSmoothness[mat] = mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness") : drySmoothness;
            }

            EnsureRainAudio();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.rKey.wasPressedThisFrame)
            {
                CycleWeather();
            }

            if (autoCycleWeather)
            {
                _cycleTimer += Time.deltaTime;
                if (_cycleTimer >= autoCycleMinutes * 60f)
                {
                    _cycleTimer = 0f;
                    CycleWeather();
                }
            }

            float targetCloud = currentWeather == KeralaWeatherType.ClearSunshine ? 0f
                              : currentWeather == KeralaWeatherType.CloudyOvercast ? 0.65f
                              : 1f;

            float targetWet = currentWeather == KeralaWeatherType.MonsoonRain ? 1f : 0f;

            _cloudiness = Mathf.MoveTowards(_cloudiness, targetCloud, Time.deltaTime * transitionSpeed);
            _wetness = Mathf.MoveTowards(_wetness, targetWet, Time.deltaTime * (targetWet > _wetness ? 0.35f : 0.12f));

            UpdateRainEmitter();
            UpdateRoadWetness();
        }

        public void CycleWeather()
        {
            int next = ((int)currentWeather + 1) % 3;
            currentWeather = (KeralaWeatherType)next;
        }

        public void SetWeather(KeralaWeatherType weather)
        {
            currentWeather = weather;
        }

        public string GetWeatherDisplayName()
        {
            switch (currentWeather)
            {
                case KeralaWeatherType.CloudyOvercast: return "Cloudy";
                case KeralaWeatherType.MonsoonRain: return "Monsoon Rain";
                default: return "Sunshine";
            }
        }

        private void UpdateRainEmitter()
        {
            if (rainParticles == null) return;

            if (followCamera == null && Camera.main != null)
            {
                followCamera = Camera.main.transform;
            }

            if (followCamera != null)
            {
                rainParticles.transform.position = followCamera.position + new Vector3(0f, 14f, 0f);
            }

            var emission = rainParticles.emission;
            float rainIntensity = Mathf.InverseLerp(0.65f, 1.0f, _cloudiness);
            emission.rateOverTime = rainEmissionRate * rainIntensity;

            if (rainIntensity > 0.02f && !rainParticles.isPlaying)
            {
                rainParticles.Play();
            }
            else if (rainIntensity <= 0.02f && rainParticles.isPlaying)
            {
                rainParticles.Stop();
            }

            if (_rainAudioSource != null)
            {
                bool indoors = followCamera != null && followCamera.position.y < -10f;
                float targetVol = indoors ? rainIntensity * 0.06f : rainIntensity * 0.24f;
                _rainAudioSource.volume = Mathf.Lerp(_rainAudioSource.volume, targetVol, Time.deltaTime * 3f);
                if (targetVol > 0.01f && !_rainAudioSource.isPlaying) _rainAudioSource.Play();
                else if (targetVol <= 0.01f && _rainAudioSource.isPlaying) _rainAudioSource.Stop();
            }
        }

        private void EnsureRainAudio()
        {
            if (_sharedRainClip == null)
            {
                const int sampleRate = 22050;
                int samples = sampleRate * 2;
                float[] data = new float[samples];
                System.Random rng = new System.Random(555);
                float smooth = 0f;
                for (int i = 0; i < samples; i++)
                {
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    smooth = Mathf.Lerp(smooth, white, 0.22f); // Warm soft rain patter.
                    data[i] = Mathf.Clamp(smooth * 0.75f, -0.6f, 0.6f);
                }
                _sharedRainClip = AudioClip.Create("ProceduralMonsoonRain", samples, 1, sampleRate, false);
                _sharedRainClip.SetData(data, 0);
            }

            _rainAudioSource = gameObject.AddComponent<AudioSource>();
            _rainAudioSource.clip = _sharedRainClip;
            _rainAudioSource.loop = true;
            _rainAudioSource.playOnAwake = false;
            _rainAudioSource.spatialBlend = 0f;
            _rainAudioSource.volume = 0f;
        }

        private void UpdateRoadWetness()
        {
            foreach (Material mat in roadMaterials)
            {
                if (mat == null) continue;
                if (_originalColors.TryGetValue(mat, out Color baseCol) && mat.HasProperty("_BaseColor"))
                {
                    Color wetCol = baseCol * 0.65f;
                    wetCol.a = baseCol.a;
                    mat.SetColor("_BaseColor", Color.Lerp(baseCol, wetCol, _wetness));
                }

                if (mat.HasProperty("_Smoothness"))
                {
                    float baseSmooth = _originalSmoothness.TryGetValue(mat, out float s) ? s : drySmoothness;
                    mat.SetFloat("_Smoothness", Mathf.Lerp(baseSmooth, wetSmoothness, _wetness));
                }
            }
        }

        private void OnDestroy()
        {
            // Restore original material asset values on Play Mode exit.
            foreach (var kvp in _originalColors)
            {
                if (kvp.Key != null && kvp.Key.HasProperty("_BaseColor"))
                {
                    kvp.Key.SetColor("_BaseColor", kvp.Value);
                }
            }

            foreach (var kvp in _originalSmoothness)
            {
                if (kvp.Key != null && kvp.Key.HasProperty("_Smoothness"))
                {
                    kvp.Key.SetFloat("_Smoothness", kvp.Value);
                }
            }
        }
    }
}
