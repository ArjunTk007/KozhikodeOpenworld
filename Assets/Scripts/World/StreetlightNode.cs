using KozhikodeOpenWorld.Managers;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Registers a streetlight's PointLight dynamically with StreetlightManager
    /// as its chunk streams in and out of memory.
    /// </summary>
    public class StreetlightNode : MonoBehaviour
    {
        [SerializeField] private Light pointLight;

        private void Awake()
        {
            if (pointLight == null)
            {
                pointLight = GetComponentInChildren<Light>(true);
            }
        }

        private void OnEnable()
        {
            if (pointLight == null) pointLight = GetComponentInChildren<Light>(true);
            if (pointLight != null)
            {
                pointLight.enabled = false;
                StreetlightManager.RegisterDynamicLight(pointLight);
            }
        }

        private void OnDisable()
        {
            if (pointLight != null)
            {
                StreetlightManager.UnregisterDynamicLight(pointLight);
            }
        }
    }
}
