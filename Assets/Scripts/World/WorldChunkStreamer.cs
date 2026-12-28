using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Streams 1 km x 1 km additive chunk scenes (Chunk_01..Chunk_64) asynchronously around
    /// the player with hysteresis to protect 8GB RAM and 4GB VRAM across the 64 km^2 map.
    /// </summary>
    public class WorldChunkStreamer : MonoBehaviour
    {
        [Header("Target & Streaming Distances")]
        [SerializeField] private Transform playerTransform;
        [Tooltip("1 = 3x3 grid (9 chunks), 2 = 5x5 grid.")]
        [SerializeField] private int loadRadiusChunks = 1;
        [Tooltip("Must be >= loadRadiusChunks to prevent border thrashing.")]
        [SerializeField] private int unloadRadiusChunks = 2;
        [SerializeField] private float checkIntervalSeconds = 0.4f;
        [SerializeField] private string chunkScenePrefix = "Chunk_";

        private readonly HashSet<int> _loadedChunks = new HashSet<int>();
        private readonly HashSet<int> _loadingChunks = new HashSet<int>();
        private readonly HashSet<int> _unloadingChunks = new HashSet<int>();
        private float _checkTimer;
        private int _unloadsSinceGc;
        private bool _initialLoadDone;

        public static WorldChunkStreamer Instance { get; private set; }
        public static bool IsInitialLoadDone => Instance == null || Instance._initialLoadDone;
        public int LoadedChunkCount => _loadedChunks.Count;

        public static bool IsWorldPosLoaded(Vector3 worldPos)
        {
            if (Instance == null || Instance._loadedChunks.Count == 0)
            {
                // If scene isn't split into chunk scenes yet, treat world as loaded.
                return true;
            }

            int id = WorldGridConfig.WorldToChunkId(worldPos);
            return id == -1 || Instance._loadedChunks.Contains(id);
        }

        public bool IsChunkLoaded(int chunkId) => _loadedChunks.Contains(chunkId);

        public void TeleportSafely(Transform target, Vector3 targetXZ, System.Action onComplete = null)
        {
            if (target == null) return;
            StartCoroutine(TeleportSafelyRoutine(target, targetXZ, onComplete));
        }

        private IEnumerator TeleportSafelyRoutine(Transform target, Vector3 targetXZ, System.Action onComplete)
        {
            _initialLoadDone = false;

            Rigidbody rb = target.GetComponent<Rigidbody>();
            CharacterController cc = target.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            target.position = new Vector3(targetXZ.x, 40f, targetXZ.z);
            if (rb != null) rb.position = target.position;
            Physics.SyncTransforms();

            EvaluateStreaming();
            while (_loadingChunks.Count > 0)
            {
                yield return null;
            }

            float groundY = 4.2f;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(targetXZ.x, 550f, targetXZ.z), Vector3.down, 700f, ~0, QueryTriggerInteraction.Ignore);
            float bestPriorityY = float.NegativeInfinity;
            float bestFallbackY = float.NegativeInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTf = hits[i].transform;
                if (hitTf == target || hitTf.IsChildOf(target)) continue;

                float hitY = hits[i].point.y;
                if (hits[i].collider is TerrainCollider || hitTf.name.StartsWith("Road_"))
                {
                    if (hitY > bestPriorityY) bestPriorityY = hitY;
                }
                if (hitY > bestFallbackY) bestFallbackY = hitY;
            }

            if (bestPriorityY > float.NegativeInfinity)
                groundY = bestPriorityY + (rb != null ? 0.45f : 0.18f);
            else if (bestFallbackY > float.NegativeInfinity)
                groundY = bestFallbackY + (rb != null ? 0.45f : 0.18f);

            target.position = new Vector3(targetXZ.x, groundY, targetXZ.z);
            if (rb != null)
            {
                rb.position = target.position;
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();

            _initialLoadDone = true;
            onComplete?.Invoke();
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            // Register any chunk scenes already open at startup (e.g., if left open in Editor).
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (TryParseChunkId(s.name, out int id) && s.isLoaded)
                {
                    _loadedChunks.Add(id);
                }
            }

            EvaluateStreaming();
            if (_loadingChunks.Count == 0)
            {
                _initialLoadDone = true;
            }
        }

        private void Update()
        {
            _checkTimer += Time.deltaTime;
            if (_checkTimer < checkIntervalSeconds) return;
            _checkTimer = 0f;

            EvaluateStreaming();
            if (_loadingChunks.Count == 0)
            {
                _initialLoadDone = true;
            }
        }

        private void EvaluateStreaming()
        {
            if (playerTransform == null) return;

            Vector3 pos = playerTransform.position;
            if (pos.y < -10f)
            {
                if (_loadedChunks.Count > 0) return;

                // If game loaded inside an interior, stream the exterior city core around Mananchira.
                GameObject outsideExit = GameObject.Find("OutsideReturn_SafeHouse");
                pos = outsideExit != null ? outsideExit.transform.position : new Vector3(2350f, 4f, 3450f);
            }

            int centerChunkId = WorldGridConfig.WorldToChunkId(pos);
            if (centerChunkId == -1)
            {
                // Clamp to nearest valid grid cell if driving slightly offshore or near edges.
                int colClamp = Mathf.Clamp(Mathf.FloorToInt(pos.x / WorldGridConfig.ChunkSizeMeters), 0, WorldGridConfig.GridColumns - 1);
                int rowFromSouthClamp = Mathf.Clamp(Mathf.FloorToInt(pos.z / WorldGridConfig.ChunkSizeMeters), 0, WorldGridConfig.GridRows - 1);
                centerChunkId = WorldGridConfig.GetChunkId(colClamp, (WorldGridConfig.GridRows - 1) - rowFromSouthClamp);
            }

            var (centerCol, centerRow) = WorldGridConfig.GetGridCoords(centerChunkId);

            // 1. Load nearby chunks within loadRadiusChunks.
            for (int dr = -loadRadiusChunks; dr <= loadRadiusChunks; dr++)
            {
                for (int dc = -loadRadiusChunks; dc <= loadRadiusChunks; dc++)
                {
                    int id = WorldGridConfig.GetChunkId(centerCol + dc, centerRow + dr);
                    if (id == -1) continue;
                    if (_loadedChunks.Contains(id) || _loadingChunks.Contains(id) || _unloadingChunks.Contains(id)) continue;

                    string sceneName = $"{chunkScenePrefix}{id:00}";
                    if (Application.CanStreamedLevelBeLoaded(sceneName))
                    {
                        StartCoroutine(LoadChunkRoutine(id, sceneName));
                    }
                }
            }

            // 2. Unload distant chunks beyond unloadRadiusChunks.
            List<int> toUnload = null;
            foreach (int loadedId in _loadedChunks)
            {
                if (_unloadingChunks.Contains(loadedId)) continue;
                var (c, r) = WorldGridConfig.GetGridCoords(loadedId);
                if (Mathf.Abs(c - centerCol) > unloadRadiusChunks || Mathf.Abs(r - centerRow) > unloadRadiusChunks)
                {
                    if (toUnload == null) toUnload = new List<int>();
                    toUnload.Add(loadedId);
                }
            }

            if (toUnload != null)
            {
                foreach (int id in toUnload)
                {
                    StartCoroutine(UnloadChunkRoutine(id, $"{chunkScenePrefix}{id:00}"));
                }
            }
        }

        private IEnumerator LoadChunkRoutine(int chunkId, string sceneName)
        {
            _loadingChunks.Add(chunkId);
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op != null)
            {
                while (!op.isDone) yield return null;
                _loadedChunks.Add(chunkId);
                StitchTerrainNeighbors();
            }
            _loadingChunks.Remove(chunkId);
            if (!_initialLoadDone && _loadingChunks.Count == 0)
            {
                _initialLoadDone = true;
            }
        }

        private IEnumerator UnloadChunkRoutine(int chunkId, string sceneName)
        {
            _unloadingChunks.Add(chunkId);
            _loadedChunks.Remove(chunkId);

            AsyncOperation op = SceneManager.UnloadSceneAsync(sceneName);
            if (op != null)
            {
                while (!op.isDone) yield return null;
                StitchTerrainNeighbors();

                _unloadsSinceGc++;
                if (_unloadsSinceGc >= 3)
                {
                    _unloadsSinceGc = 0;
                    yield return Resources.UnloadUnusedAssets();
                }
            }
            _unloadingChunks.Remove(chunkId);
        }

        private void StitchTerrainNeighbors()
        {
            Dictionary<int, Terrain> activeByChunk = new Dictionary<int, Terrain>();
            foreach (Terrain t in Terrain.activeTerrains)
            {
                if (t == null) continue;
                Vector3 center = t.transform.position + new Vector3(WorldGridConfig.ChunkSizeMeters * 0.5f, 0f, WorldGridConfig.ChunkSizeMeters * 0.5f);
                int id = WorldGridConfig.WorldToChunkId(center);
                if (id != -1) activeByChunk[id] = t;
            }

            foreach (var kvp in activeByChunk)
            {
                var (col, rowFromNorth) = WorldGridConfig.GetGridCoords(kvp.Key);
                activeByChunk.TryGetValue(WorldGridConfig.GetChunkId(col - 1, rowFromNorth), out Terrain left);
                activeByChunk.TryGetValue(WorldGridConfig.GetChunkId(col + 1, rowFromNorth), out Terrain right);
                activeByChunk.TryGetValue(WorldGridConfig.GetChunkId(col, rowFromNorth - 1), out Terrain top);
                activeByChunk.TryGetValue(WorldGridConfig.GetChunkId(col, rowFromNorth + 1), out Terrain bottom);
                kvp.Value.SetNeighbors(left, top, right, bottom);
            }
        }

        private bool TryParseChunkId(string sceneName, out int id)
        {
            id = -1;
            if (string.IsNullOrEmpty(sceneName) || !sceneName.StartsWith(chunkScenePrefix)) return false;
            return int.TryParse(sceneName.Substring(chunkScenePrefix.Length), out id);
        }
    }
}
