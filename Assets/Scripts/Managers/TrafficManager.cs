using System.Collections.Generic;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// Spawns and recycles Kozhikode AI traffic (Auto-Rickshaws, Sedans, KSRTC Buses)
    /// within an active ring around the player to keep 8GB RAM / RTX 3050 usage low.
    /// </summary>
    public partial class TrafficManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TrafficRoadNetwork roadNetwork;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private List<GameObject> vehiclePrefabs = new List<GameObject>();

        [Header("Traffic Budget")]
        [SerializeField] private int maxActiveVehicles = 14;
        [SerializeField] private float minSpawnDistance = 35f;
        [SerializeField] private float maxSpawnDistance = 210f;
        [SerializeField] private float despawnDistance = 270f;
        [SerializeField] private float spawnInterval = 0.75f;

        private readonly List<TrafficVehicleAI> _activeTraffic = new List<TrafficVehicleAI>();
        private readonly Collider[] _spawnOverlapBuffer = new Collider[12];
        private readonly List<int> _nearbyRoadBuffer = new List<int>(128);
        private float _spawnTimer;
        private Transform _trafficContainer;

        private void Start()
        {
            if (roadNetwork == null)
            {
                roadNetwork = GetComponent<TrafficRoadNetwork>();
            }

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            GameObject container = new GameObject("Traffic_Vehicles");
            _trafficContainer = container.transform;
        }

        private void Update()
        {
            if (roadNetwork == null || roadNetwork.RoadCount == 0 || vehiclePrefabs.Count == 0 || playerTransform == null)
            {
                return;
            }

            CleanupDistantOrHijacked();
            if (KovoorStreet.Near(playerTransform.position) && WorldChunkStreamer.IsInitialLoadDone)
            {
                // Replace stale routes gradually as they leave the camera, preserving visible actors.
                if (_spawnTimer >= .18f)
                {
                    for (int i = _activeTraffic.Count - 1; i >= 0; i--)
                    {
                        var ai = _activeTraffic[i];
                        if (ai.IsKovoorTrip || ai.IsHijacked || KovoorStreet.Visible(ai.transform.position)
                            || (ai.transform.position-playerTransform.position).sqrMagnitude < 900f) continue;
                        _activeTraffic.RemoveAt(i);
                        Destroy(ai.gameObject);
                        break;
                    }
                }
                PopulateKovoor();
                return;
            }

            _spawnTimer += Time.deltaTime;
            if (_spawnTimer >= spawnInterval && _activeTraffic.Count < maxActiveVehicles)
            {
                _spawnTimer = 0f;
                TrySpawnTrafficVehicle();
            }
        }

        private void CleanupDistantOrHijacked()
        {
            Vector3 playerPos = playerTransform.position;
            float despawnSq = despawnDistance * despawnDistance;

            for (int i = _activeTraffic.Count - 1; i >= 0; i--)
            {
                TrafficVehicleAI ai = _activeTraffic[i];
                if (ai == null)
                {
                    _activeTraffic.RemoveAt(i);
                    continue;
                }

                // If player hijacked this vehicle, leave it in the world as player property.
                if (ai.IsHijacked)
                {
                    _activeTraffic.RemoveAt(i);
                    continue;
                }

                if ((ai.transform.position - playerPos).sqrMagnitude > despawnSq)
                {
                    _activeTraffic.RemoveAt(i);
                    Destroy(ai.gameObject);
                }
            }
        }

        private void TrySpawnTrafficVehicle()
        {
            Vector3 playerPos = playerTransform.position;
            roadNetwork.GetNearbyRoadIndices(playerPos, 1, _nearbyRoadBuffer);
            if (_nearbyRoadBuffer.Count == 0) return;

            for (int attempt = 0; attempt < 16; attempt++)
            {
                int roadIdx = _nearbyRoadBuffer[Random.Range(0, _nearbyRoadBuffer.Count)];
                TrafficRoadNetwork.RoadPath road = roadNetwork.GetRoad(roadIdx);
                if (road == null || road.points.Count < 2) continue;

                int dir = (!road.oneWay && Random.value > 0.5f) ? -1 : 1;
                int pointIdx = dir > 0
                    ? Random.Range(0, road.points.Count - 1)
                    : Random.Range(1, road.points.Count);

                Vector3 spawnPos = roadNetwork.GetLanePosition(roadIdx, pointIdx, dir);
                if (KovoorStreet.OnStrip(spawnPos) || !WorldChunkStreamer.IsWorldPosLoaded(spawnPos)) continue;
                float dist = Vector3.Distance(spawnPos, playerPos);
                if (dist < minSpawnDistance || dist > maxSpawnDistance) continue;

                // Ensure spawn point isn't crowded by existing cars, player, or buildings (ignore road/terrain).
                if (IsSpawnBlocked(spawnPos))
                {
                    continue;
                }

                GameObject prefab = vehiclePrefabs[Random.Range(0, vehiclePrefabs.Count)];
                if (prefab == null) continue;

                Vector3 forward = roadNetwork.GetDirectionAt(roadIdx, pointIdx, dir);
                Quaternion rot = Quaternion.LookRotation(forward, Vector3.up);

                GameObject go = Instantiate(prefab, spawnPos + Vector3.up * 0.12f, rot, _trafficContainer);
                go.name = $"{prefab.name}_AI";

                TrafficVehicleAI ai = go.GetComponent<TrafficVehicleAI>();
                if (ai == null)
                {
                    ai = go.AddComponent<TrafficVehicleAI>();
                }

                int nextPt = Mathf.Clamp(pointIdx + dir, 0, road.points.Count - 1);
                float speed = prefab.name.Contains("Auto") ? Random.Range(24f, 34f)
                            : prefab.name.Contains("KSRTC") ? Random.Range(26f, 36f)
                            : Random.Range(30f, 42f);

                ai.Initialize(roadNetwork, roadIdx, nextPt, dir, speed);
                ai.OnNeedsRecycle += HandleVehicleRecycle;
                _activeTraffic.Add(ai);
                return;
            }
        }

        private bool IsSpawnBlocked(Vector3 spawnPos)
        {
            int hits = Physics.OverlapSphereNonAlloc(
                spawnPos + Vector3.up * 1.6f,
                3.5f,
                _spawnOverlapBuffer,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits; i++)
            {
                Collider col = _spawnOverlapBuffer[i];
                if (col == null) continue;
                if (col is TerrainCollider || col.gameObject.name.StartsWith("Road_")) continue;
                return true;
            }

            return false;
        }

        private void HandleVehicleRecycle(TrafficVehicleAI ai)
        {
            _activeTraffic.Remove(ai);
            if (ai != null && !ai.IsHijacked)
            {
                Destroy(ai.gameObject);
            }
        }
    }
}
