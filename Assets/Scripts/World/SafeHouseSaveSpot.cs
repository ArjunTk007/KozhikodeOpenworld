using KozhikodeOpenWorld.Managers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Interactive save point placed inside the Safe House bed area.
    /// Shows [G] Rest & Save Game prompt and triggers SaveGameManager.SaveAtSafeHouse().
    /// </summary>
    public class SafeHouseSaveSpot : MonoBehaviour
    {
        [SerializeField] private float interactRadius = 2.6f;

        private Transform _player;
        private Transform _visualIcon;

        public static SafeHouseSaveSpot ActiveSaveSpot { get; private set; }

        private void Awake()
        {
            _visualIcon = transform.Find("SaveIconMesh");
        }

        private void OnDisable()
        {
            if (ActiveSaveSpot == this) ActiveSaveSpot = null;
        }

        private void Update()
        {
            if (_visualIcon != null)
            {
                _visualIcon.Rotate(0f, 95f * Time.deltaTime, 0f);
            }

            if (_player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _player = p.transform;
                else return;
            }

            bool inRange = (_player.position - transform.position).sqrMagnitude <= interactRadius * interactRadius;
            if (inRange)
            {
                ActiveSaveSpot = this;
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.gKey.wasPressedThisFrame && SaveGameManager.Instance != null)
                {
                    SaveGameManager.Instance.SaveAtSafeHouse();
                }
            }
            else if (ActiveSaveSpot == this)
            {
                ActiveSaveSpot = null;
            }
        }
    }
}
