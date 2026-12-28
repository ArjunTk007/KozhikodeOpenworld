using System;
using KozhikodeOpenWorld.Player;
using UnityEngine;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// AI driver attached to traffic vehicles. Follows TrafficRoadNetwork lanes with
    /// forward obstacle braking and permanently yields control if hijacked by the player.
    /// </summary>
    [RequireComponent(typeof(KeralaVehicleController))]
    public partial class TrafficVehicleAI : MonoBehaviour
    {
        [SerializeField] private float cruiseSpeedKmh = 30f;
        [SerializeField] private float waypointReachRadius = 5.5f;
        [SerializeField] private float obstacleCheckDistance = 13.5f;

        private KeralaVehicleController _vehicle;
        private TrafficRoadNetwork _network;
        private int _roadIndex;
        private int _pointIndex;
        private int _direction = 1;
        private float _stuckTimer;
        private float _reverseTimer;
        private bool _hijacked;
        private readonly RaycastHit[] _sensorHits = new RaycastHit[8];

        public event Action<TrafficVehicleAI> OnNeedsRecycle;
        internal bool IsStreetBus => _bus || name.Contains("KSRTC") || name.Contains("Bus");
        public bool IsHijacked => _hijacked;

        public void Initialize(TrafficRoadNetwork network, int roadIndex, int pointIndex, int direction, float speedKmh)
        {
            _network = network;
            _roadIndex = roadIndex;
            _pointIndex = pointIndex;
            _direction = direction;
            cruiseSpeedKmh = speedKmh;
            _stuckTimer = 0f;
            _hijacked = false;

            if (_vehicle == null)
            {
                _vehicle = GetComponent<KeralaVehicleController>();
            }
        }

        private void Awake()
        {
            _vehicle = GetComponent<KeralaVehicleController>();
        }

        private void Update()
        {
            if (_hijacked || _vehicle == null || _network == null)
            {
                return;
            }

            if (_vehicle.IsDriven)
            {
                _hijacked = true;
                if (_rider) Destroy(_rider);
                enabled = false;
                if (PlayerStatsAndWanted.Instance != null)
                {
                    PlayerStatsAndWanted.Instance.ReportCrime(1);
                }
                return;
            }

            if (_kovoor) { DriveKovoor(); return; }

            TrafficRoadNetwork.RoadPath road = _network.GetRoad(_roadIndex);
            if (road == null || road.points.Count < 2)
            {
                Recycle();
                return;
            }

            Vector3 targetPos = _network.GetLanePosition(_roadIndex, _pointIndex, _direction);
            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude < waypointReachRadius)
            {
                AdvanceWaypoint(road);
                targetPos = _network.GetLanePosition(_roadIndex, _pointIndex, _direction);
                toTarget = targetPos - transform.position;
                toTarget.y = 0f;
            }

            float angle = Vector3.SignedAngle(transform.forward, toTarget.normalized, Vector3.up);
            float steer = Mathf.Clamp(angle / 32f, -1f, 1f);

            if (_reverseTimer > 0f)
            {
                _reverseTimer -= Time.deltaTime;
                _vehicle.SetAIInput(true, -0.6f, -steer * 0.8f, false, 14f);
                return;
            }

            bool blocked = CheckForwardObstacle(out float obstacleDist);
            float throttle = 0.78f;
            bool brake = false;
            float speedCap = cruiseSpeedKmh;

            if (blocked)
            {
                if (obstacleDist < 6.0f)
                {
                    throttle = 0f;
                    brake = true;
                }
                else
                {
                    throttle = 0.25f;
                    speedCap = 12f;
                }
            }
            else if (Mathf.Abs(angle) > 35f)
            {
                speedCap = Mathf.Min(cruiseSpeedKmh, 20f);
            }

            _vehicle.SetAIInput(true, throttle, steer, brake, speedCap);

            // Reverse briefly if stuck on a curb/corner; recycle only if persistently stuck.
            if (!blocked && _vehicle.SpeedKmh < 1.0f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer > 2.4f && _stuckTimer < 3.0f)
                {
                    _reverseTimer = 1.1f;
                }
                else if (_stuckTimer > 6.5f)
                {
                    Recycle();
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
        }

        private void AdvanceWaypoint(TrafficRoadNetwork.RoadPath road)
        {
            int nextIdx = _pointIndex + _direction;
            if (nextIdx >= 0 && nextIdx < road.points.Count)
            {
                _pointIndex = nextIdx;
                return;
            }

            Vector3 currentDir = _network.GetDirectionAt(_roadIndex, _pointIndex, _direction);
            if (_network.TryFindNextRoad(road.points[_pointIndex], currentDir, _roadIndex,
                out int nextRoad, out int nextPoint, out int nextDir))
            {
                _roadIndex = nextRoad;
                _pointIndex = nextPoint;
                _direction = nextDir;
                return;
            }

            Recycle();
        }

        private bool CheckForwardObstacle(out float closestDist)
        {
            closestDist = float.MaxValue;
            Vector3 origin = transform.position + Vector3.up * 0.9f + transform.forward * 1.4f;
            int count = Physics.SphereCastNonAlloc(
                origin,
                0.75f,
                transform.forward,
                _sensorHits,
                obstacleCheckDistance,
                ~0,
                QueryTriggerInteraction.Ignore);

            bool hitObstacle = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _sensorHits[i];
                if (hit.collider == null) continue;
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;

                // Ignore ground/roads; yield for vehicles, player, and pedestrians.
                bool isVehicleOrPerson = hit.collider.GetComponentInParent<KeralaVehicleController>() != null
                                      || hit.collider.CompareTag("Player")
                                      || hit.collider.GetComponentInParent<KozhikodeOpenWorld.NPC.PedestrianNPC>() != null;

                if (!isVehicleOrPerson)
                {
                    continue;
                }

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    hitObstacle = true;
                }
            }

            return hitObstacle;
        }

        private void Recycle()
        {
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
