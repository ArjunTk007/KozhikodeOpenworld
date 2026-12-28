using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Represents a self-contained furnished interior room. Activates only while the player
    /// is inside and temporarily disables outdoor monsoon fog while indoors.
    /// </summary>
    public class InteriorEnvironmentZone : MonoBehaviour
    {
        [SerializeField] private string interiorName = "Interior";
        [SerializeField] private bool startsActive = false;

        private bool _previousFogState;
        private bool _playerInside;

        public string InteriorName => interiorName;
        public bool IsPlayerInside => _playerInside;

        private void Awake()
        {
            if (!startsActive && !_playerInside)
            {
                gameObject.SetActive(false);
            }
        }

        public void EnterZone()
        {
            if (!_playerInside)
            {
                _previousFogState = RenderSettings.fog;
            }

            _playerInside = true;
            gameObject.SetActive(true);
            RenderSettings.fog = false;
        }

        public void ExitZone()
        {
            _playerInside = false;
            RenderSettings.fog = _previousFogState;
            gameObject.SetActive(false);
        }
    }
}
