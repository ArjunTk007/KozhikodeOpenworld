using System.Collections.Generic;
using UnityEngine;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// Activates glowing Kerala streetlight bulbs at dusk/night/monsoon and keeps real-time
    /// PointLights enabled only on the nearest lights to the camera to stay fast on RTX 3050 4GB.
    /// </summary>
    public class StreetlightManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TimeOfDayManager timeManager;
        [SerializeField] private KeralaWeatherManager weatherManager;
        [SerializeField] private Transform focusTarget;
        [SerializeField] private Material lampBulbMaterial;
        [SerializeField] private List<Light> streetLights = new List<Light>();

        [Header("Schedule & Budget")]
        [SerializeField] private float duskHour = 17.6f;
        [SerializeField] private float dawnHour = 6.2f;
        [SerializeField] private int maxActivePointLights = 12;
        [SerializeField] private float lightActivationRadius = 85f;
        [SerializeField] private Color warmSodiumEmission = new Color(1.0f, 0.72f, 0.30f, 1f);
        [SerializeField] private float emissionIntensity = 2.6f;

        private static readonly HashSet<Light> DynamicRegistry = new HashSet<Light>();
        private readonly List<(Light light, float distSq)> _candidates = new List<(Light, float)>();
        private float _updateTimer;
        private bool _lampsCurrentlyLit;

        public static void RegisterDynamicLight(Light light)
        {
            if (light != null) DynamicRegistry.Add(light);
        }

        public static void UnregisterDynamicLight(Light light)
        {
            if (light != null) DynamicRegistry.Remove(light);
        }

        private void Awake()
        {
            if (timeManager == null) timeManager = GetComponent<TimeOfDayManager>();
            if (weatherManager == null) weatherManager = GetComponent<KeralaWeatherManager>();
            if (focusTarget == null && Camera.main != null) focusTarget = Camera.main.transform;

            if (lampBulbMaterial != null)
            {
                lampBulbMaterial.EnableKeyword("_EMISSION");
                lampBulbMaterial.SetColor("_EmissionColor", Color.black);
            }

            foreach (Light l in streetLights)
            {
                if (l != null) l.enabled = false;
            }
        }

        private void Update()
        {
            _updateTimer += Time.deltaTime;
            if (_updateTimer < 0.2f)
            {
                return;
            }
            _updateTimer = 0f;

            if (focusTarget == null && Camera.main != null)
            {
                focusTarget = Camera.main.transform;
            }

            bool shouldLight = ShouldLightsBeOn();
            if (shouldLight != _lampsCurrentlyLit)
            {
                _lampsCurrentlyLit = shouldLight;
                UpdateBulbEmission(shouldLight);
            }

            UpdateNearbyPointLights(shouldLight);
        }

        private bool ShouldLightsBeOn()
        {
            if (timeManager != null)
            {
                float h = timeManager.TimeOfDayHours;
                if (h >= duskHour || h <= dawnHour)
                {
                    return true;
                }
            }

            if (weatherManager != null && weatherManager.CurrentWeather == KeralaWeatherType.MonsoonRain)
            {
                return true;
            }

            return false;
        }

        private void UpdateBulbEmission(bool lit)
        {
            if (lampBulbMaterial == null) return;
            lampBulbMaterial.EnableKeyword("_EMISSION");
            lampBulbMaterial.SetColor("_EmissionColor", lit ? warmSodiumEmission * emissionIntensity : Color.black);
        }

        private void UpdateNearbyPointLights(bool lit)
        {
            if (!lit || focusTarget == null)
            {
                DisableAllLights(streetLights);
                DisableAllLights(DynamicRegistry);
                return;
            }

            Vector3 camPos = focusTarget.position;
            float maxDistSq = lightActivationRadius * lightActivationRadius;
            _candidates.Clear();

            CollectCandidates(streetLights, camPos, maxDistSq);
            CollectCandidates(DynamicRegistry, camPos, maxDistSq);

            _candidates.Sort((a, b) => a.distSq.CompareTo(b.distSq));

            for (int i = 0; i < _candidates.Count; i++)
            {
                _candidates[i].light.enabled = i < maxActivePointLights;
            }
        }

        private void CollectCandidates(IEnumerable<Light> source, Vector3 camPos, float maxDistSq)
        {
            if (source == null) return;
            foreach (Light l in source)
            {
                if (l == null) continue;
                float dSq = (l.transform.position - camPos).sqrMagnitude;
                if (dSq <= maxDistSq)
                {
                    _candidates.Add((l, dSq));
                }
                else if (l.enabled)
                {
                    l.enabled = false;
                }
            }
        }

        private static void DisableAllLights(IEnumerable<Light> source)
        {
            if (source == null) return;
            foreach (Light l in source)
            {
                if (l != null && l.enabled) l.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (lampBulbMaterial != null)
            {
                lampBulbMaterial.SetColor("_EmissionColor", Color.black);
            }
        }
    }
}
