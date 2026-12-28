using System.Collections.Generic;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// Spawns and recycles Kerala pedestrian NPCs along SM Street and road sidewalks
    /// within a close radius around the player.
    /// </summary>
    public partial class PedestrianManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PedestrianWalkNetwork walkNetwork;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private List<GameObject> pedestrianPrefabs = new List<GameObject>();

        [Header("Population Budget")]
        [SerializeField] private int maxActivePedestrians = 22;
        [SerializeField] private float minSpawnDistance = 16f;
        [SerializeField] private float maxSpawnDistance = 105f;
        [SerializeField] private float despawnDistance = 135f;
        [SerializeField] private float spawnInterval = 0.45f;

        private readonly List<PedestrianNPC> _activeNpcs = new List<PedestrianNPC>();
        private readonly List<int> _nearbyPathBuffer = new List<int>(128);
        private float _spawnTimer;
        private Transform _npcContainer;

        private void Start()
        {
            if (walkNetwork == null)
            {
                walkNetwork = GetComponent<PedestrianWalkNetwork>();
            }

            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            _npcContainer = new GameObject("Pedestrian_NPCs").transform;
        }

        private void Update()
        {
            if (walkNetwork == null || walkNetwork.PathCount == 0 || pedestrianPrefabs.Count == 0 || playerTransform == null)
            {
                return;
            }

            CleanupDistantNpcs();
            if (KovoorStreet.Near(playerTransform.position) && WorldChunkStreamer.IsInitialLoadDone)
            {
                // Replace stale routes gradually as they leave the camera, preserving visible actors.
                if (_spawnTimer >= .18f)
                {
                    for (int i = _activeNpcs.Count - 1; i >= 0; i--)
                    {
                        var npc = _activeNpcs[i];
                        if (npc.IsKovoorTrip || npc.IsKnockedDown || KovoorStreet.Visible(npc.transform.position)
                            || (npc.transform.position-playerTransform.position).sqrMagnitude < 900f) continue;
                        _activeNpcs.RemoveAt(i);
                        Destroy(npc.gameObject);
                        break;
                    }
                }
                PopulateKovoor();
                return;
            }

            _spawnTimer += Time.deltaTime;
            if (_spawnTimer >= spawnInterval && _activeNpcs.Count < maxActivePedestrians)
            {
                _spawnTimer = 0f;
                TrySpawnPedestrian();
            }
        }

        private void CleanupDistantNpcs()
        {
            Vector3 playerPos = playerTransform.position;
            float despawnSq = despawnDistance * despawnDistance;

            for (int i = _activeNpcs.Count - 1; i >= 0; i--)
            {
                PedestrianNPC npc = _activeNpcs[i];
                if (npc == null)
                {
                    _activeNpcs.RemoveAt(i);
                    continue;
                }

                if ((npc.transform.position - playerPos).sqrMagnitude > despawnSq)
                {
                    _activeNpcs.RemoveAt(i);
                    Destroy(npc.gameObject);
                }
            }
        }

        private void TrySpawnPedestrian()
        {
            Vector3 playerPos = playerTransform.position;
            walkNetwork.GetNearbyPathIndices(playerPos, 1, _nearbyPathBuffer);
            if (_nearbyPathBuffer.Count == 0) return;

            for (int attempt = 0; attempt < 18; attempt++)
            {
                int pathIdx = _nearbyPathBuffer[Random.Range(0, _nearbyPathBuffer.Count)];
                PedestrianWalkNetwork.WalkPath path = walkNetwork.GetPath(pathIdx);
                if (path == null || path.points.Count < 2) continue;

                int dir = Random.value > 0.5f ? 1 : -1;
                int ptIdx = dir > 0
                    ? Random.Range(0, path.points.Count - 1)
                    : Random.Range(1, path.points.Count);

                Vector3 spawnPos = path.points[ptIdx];
                if (KovoorStreet.OnStrip(spawnPos) || !WorldChunkStreamer.IsWorldPosLoaded(spawnPos)) continue;
                float dist = Vector3.Distance(spawnPos, playerPos);
                if (dist < minSpawnDistance || dist > maxSpawnDistance) continue;

                int nextIdx = Mathf.Clamp(ptIdx + dir, 0, path.points.Count - 1);
                Vector3 forward = path.points[nextIdx] - spawnPos;
                forward.y = 0f;
                if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                forward.Normalize();

                float lateral = path.isPedestrianStreet ? Random.Range(-1.8f, 1.8f) : Random.Range(-0.4f, 0.4f);
                Vector3 side = Vector3.Cross(Vector3.up, forward);
                spawnPos += side * lateral;

                GameObject prefab = pedestrianPrefabs[Random.Range(0, pedestrianPrefabs.Count)];
                if (prefab == null) continue;

                GameObject go = Instantiate(prefab, spawnPos, Quaternion.LookRotation(forward, Vector3.up), _npcContainer);
                go.name = $"{prefab.name}_NPC";

                PedestrianNPC npc = go.GetComponent<PedestrianNPC>();
                if (npc != null)
                {
                    npc.Initialize(walkNetwork, pathIdx, nextIdx, dir, Random.Range(1.35f, 1.85f), lateral);
                    npc.OnNeedsRecycle += HandleRecycle;
                    _activeNpcs.Add(npc);
                }

                return;
            }
        }

        internal GameObject GetResidentPrefab(bool preferShopper = false)
        {
            if (pedestrianPrefabs == null || pedestrianPrefabs.Count == 0) return null;
            if (preferShopper)
            {
                GameObject s = pedestrianPrefabs.Find(p => p != null && p.name.Contains("Shopper"));
                if (s != null) return s;
            }
            return pedestrianPrefabs[Random.Range(0, pedestrianPrefabs.Count)];
        }

        private void HandleRecycle(PedestrianNPC npc)
        {
            _activeNpcs.Remove(npc);
            if (npc != null)
            {
                Destroy(npc.gameObject);
            }
        }
    }
}
