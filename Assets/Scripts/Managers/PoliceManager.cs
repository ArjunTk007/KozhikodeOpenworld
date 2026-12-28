using System.Collections.Generic;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// Spawns and manages Kerala Police Jeeps on nearby roads whenever WantedStars >= 1.
    /// Keeps at most 3 active police units to stay light on 8GB RAM.
    /// </summary>
    public class PoliceManager : MonoBehaviour
    {
        [SerializeField] private TrafficRoadNetwork roadNetwork;
        [SerializeField] private GameObject policeJeepPrefab;
        [SerializeField] private int maxPoliceUnits = 3;
        [SerializeField] private float spawnMinDist = 62f;
        [SerializeField] private float spawnMaxDist = 155f;
        [SerializeField] private float despawnDist = 230f;

        private readonly List<PolicePatrolAI> _activePolice = new List<PolicePatrolAI>();
        private readonly List<int> _nearbyRoadBuffer = new List<int>(128);
        private Transform _policeContainer;
        private float _spawnCooldown;

        public IReadOnlyList<PolicePatrolAI> ActivePolice => _activePolice;

        private void Start()
        {
            if (roadNetwork == null) roadNetwork = GetComponent<TrafficRoadNetwork>();
            _policeContainer = new GameObject("Kerala_Police_Units").transform;
        }

        private void Update()
        {
            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (stats == null || roadNetwork == null || policeJeepPrefab == null) return;

            CleanupUnits(stats);
            if (_activePolice.Count == 0 || stats.WantedStars <= 0)
            {
                PolicePatrolAI.ClearGlobalBustIfStale();
            }

            int desiredUnits = stats.WantedStars <= 0 ? 0 : Mathf.Min(maxPoliceUnits, stats.WantedStars);
            _spawnCooldown -= Time.deltaTime;

            if (_activePolice.Count < desiredUnits && _spawnCooldown <= 0f)
            {
                if (TrySpawnPoliceUnit(stats.transform))
                {
                    _spawnCooldown = stats.WantedStars == 1 ? 5.2f : 3.6f;
                }
                else
                {
                    _spawnCooldown = 1.0f;
                }
            }
        }

        public void DespawnAllActivePolice()
        {
            for (int i = _activePolice.Count - 1; i >= 0; i--)
            {
                PolicePatrolAI unit = _activePolice[i];
                if (unit != null && !unit.IsHijacked)
                {
                    Destroy(unit.gameObject);
                }
                _activePolice.RemoveAt(i);
            }
            PoliceOfficerAI.DespawnAllOfficers();
        }

        private void CleanupUnits(PlayerStatsAndWanted stats)
        {
            Vector3 pPos = stats.transform.position;
            float despawnSq = despawnDist * despawnDist;

            for (int i = _activePolice.Count - 1; i >= 0; i--)
            {
                PolicePatrolAI unit = _activePolice[i];
                if (unit == null || unit.IsHijacked)
                {
                    _activePolice.RemoveAt(i);
                    continue;
                }

                KeralaVehicleController ctrl = unit.GetComponent<KeralaVehicleController>();
                if (ctrl != null && ctrl.IsDestroyed)
                {
                    _activePolice.RemoveAt(i);
                    continue;
                }

                float dSq = (unit.transform.position - pPos).sqrMagnitude;
                if ((stats.WantedStars == 0 && dSq > 45f * 45f) || dSq > despawnSq)
                {
                    _activePolice.RemoveAt(i);
                    Destroy(unit.gameObject);
                }
            }
        }

        private bool TrySpawnPoliceUnit(Transform playerTransform)
        {
            Vector3 pPos = playerTransform.position;
            if (pPos.y < -10f) return false; // Player inside interior.

            roadNetwork.GetNearbyRoadIndices(pPos, 1, _nearbyRoadBuffer);
            if (_nearbyRoadBuffer.Count == 0) return false;

            for (int attempt = 0; attempt < 20; attempt++)
            {
                int roadIdx = _nearbyRoadBuffer[Random.Range(0, _nearbyRoadBuffer.Count)];
                TrafficRoadNetwork.RoadPath road = roadNetwork.GetRoad(roadIdx);
                if (road == null || road.points.Count < 2) continue;

                int ptIdx = Random.Range(0, road.points.Count);
                Vector3 pos = road.points[ptIdx];
                if (!WorldChunkStreamer.IsWorldPosLoaded(pos)) continue;
                float d = Vector3.Distance(pos, pPos);
                if (d < spawnMinDist || d > spawnMaxDist) continue;

                Vector3 lookDir = (pPos - pos);
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude < 0.01f) lookDir = Vector3.forward;

                GameObject go = Instantiate(policeJeepPrefab, pos + Vector3.up * 0.2f, Quaternion.LookRotation(lookDir.normalized), _policeContainer);
                PolicePatrolAI ai = go.GetComponent<PolicePatrolAI>() ?? go.AddComponent<PolicePatrolAI>();
                ai.Initialize(playerTransform);
                _activePolice.Add(ai);
                return true;
            }

            return false;
        }
    }
}
