using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// GTA-style doorway marker allowing the player to enter or exit furnished building interiors with E.
    /// </summary>
    public class InteriorPortal : MonoBehaviour
    {
        [SerializeField] private string promptLabel = "Enter Kozhikode Chaya Kada";
        [SerializeField] private Transform destinationPoint;
        [SerializeField] private float interactRadius = 2.4f;
        [SerializeField] private InteriorEnvironmentZone enterInterior;
        [SerializeField] private InteriorEnvironmentZone exitInterior;

        private Transform _playerTransform;
        private PlayerVehicleInteractor _vehicleInteractor;
        private static float _lastTeleportTime;

        public static InteriorPortal ActivePromptPortal { get; private set; }
        public string PromptLabel => promptLabel;

        internal void BindKovoorHome(Transform site)
        {
            var exit = enterInterior != null
                ? enterInterior.GetComponentInChildren<InteriorPortal>(true) : null;
            if (exit == null || exit.destinationPoint == null)
            {
                Debug.LogError("Kovoor needs the existing safe house interior and outside return point.");
                return;
            }

            // Reuse the scene's furnished room, save spot and paired portal.
            transform.SetParent(site, false);
            transform.localPosition = new Vector3(-2.08f, 0.43f, -0.835f);
            transform.localScale = new Vector3(1.05f, 0.035f, 1.05f);
            promptLabel = "enter Kovoor Safe House";
            interactRadius = 1.55f;
            exit.promptLabel = "exit to Kovoor";
            exit.destinationPoint.SetParent(site, false);
            exit.destinationPoint.localPosition = new Vector3(-3.10f, 0.51f, -0.835f);
            exit.destinationPoint.localRotation = Quaternion.LookRotation(Vector3.left);
            var radar = FindAnyObjectByType<KozhikodeOpenWorld.UI.MinimapRadar>(FindObjectsInactive.Include);
            if (radar != null) radar.SetSafeHousePosition(transform.position);
        }


        private void Update()
        {
            if (_playerTransform == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null)
                {
                    _playerTransform = player.transform;
                    _vehicleInteractor = player.GetComponent<PlayerVehicleInteractor>();
                }
                else
                {
                    return;
                }
            }

            // Don't prompt for building entry while driving a vehicle.
            if (_vehicleInteractor != null && _vehicleInteractor.CurrentVehicle != null)
            {
                if (ActivePromptPortal == this) ActivePromptPortal = null;
                return;
            }

            float distSq = (_playerTransform.position - transform.position).sqrMagnitude;
            bool inRange = distSq <= interactRadius * interactRadius;

            if (inRange)
            {
                ActivePromptPortal = this;
                Keyboard kb = Keyboard.current;
                if (kb != null && kb.eKey.wasPressedThisFrame && Time.time - _lastTeleportTime > 0.45f)
                {
                    TeleportPlayer();
                }
            }
            else if (ActivePromptPortal == this)
            {
                ActivePromptPortal = null;
            }
        }

        private void OnDisable()
        {
            if (ActivePromptPortal == this)
            {
                ActivePromptPortal = null;
            }
        }

        private void TeleportPlayer()
        {
            if (destinationPoint == null || _playerTransform == null)
            {
                return;
            }

            _lastTeleportTime = Time.time;
            ActivePromptPortal = null;

            if (enterInterior != null) enterInterior.EnterZone();
            if (exitInterior != null) exitInterior.ExitZone();

            CharacterController cc = _playerTransform.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            _playerTransform.position = destinationPoint.position;
            _playerTransform.rotation = destinationPoint.rotation;

            if (cc != null) cc.enabled = true;

            if (Camera.main != null)
            {
                ThirdPersonCameraController cam = Camera.main.GetComponent<ThirdPersonCameraController>();
                Transform camTarget = _playerTransform.Find("CameraTarget") ?? _playerTransform;
                if (cam != null)
                {
                    cam.SetCameraMode(CameraFollowMode.OnFoot, camTarget, _playerTransform);
                }
            }
        }
    }
}
