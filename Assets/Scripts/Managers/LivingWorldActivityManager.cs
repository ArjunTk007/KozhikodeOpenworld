using System.Collections.Generic;
using KozhikodeOpenWorld.NPC;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// Populates Kozhikode's real tea shops (Chaya Kada outdoor stall &amp; interior),
    /// bakery storefronts, bus shelters, beach benches, and Kovoor street edges with
    /// stationary &amp; working NPCs doing authentic daily routines (pouring meter chaya,
    /// sipping tea, selling snacks, sweeping streets, checking phones, chatting).
    /// Auto-starts at runtime with distance-based activation for low CPU/RAM cost.
    /// </summary>
    public class LivingWorldActivityManager : MonoBehaviour
    {
        private class RoleSpot
        {
            public string id;
            public Vector3 position;
            public Vector3 facing;
            public NpcDailyActivity activity;
            public bool preferShopper;
            public int styleSeed;
            public bool snapToGround;
            public PedestrianNPC spawned;
        }

        private const float SpawnRadius = 92f;
        private const float DespawnRadius = 118f;

        private readonly List<RoleSpot> _spots = new List<RoleSpot>();
        private PedestrianManager _pedMgr;
        private Transform _container;
        private Transform _player;
        private float _checkTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindFirstObjectByType<LivingWorldActivityManager>() != null) return;
            GameObject go = new GameObject("LivingWorld_ActivityManager");
            DontDestroyOnLoad(go);
            go.AddComponent<LivingWorldActivityManager>();
        }

        private void Start()
        {
            _container = new GameObject("LivingWorld_NPCs").transform;
            _pedMgr = FindFirstObjectByType<PedestrianManager>();
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) _player = p.transform;

            DiscoverWorldSpots();
        }

        private void Update()
        {
            _checkTimer += Time.deltaTime;
            if (_checkTimer < 0.75f) return;
            _checkTimer = 0f;

            if (_pedMgr == null) _pedMgr = FindFirstObjectByType<PedestrianManager>();
            if (_player == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) _player = p.transform;
            }
            if (_pedMgr == null || _player == null) return;

            Vector3 pPos = _player.position;
            float spawnSq = SpawnRadius * SpawnRadius;
            float despawnSq = DespawnRadius * DespawnRadius;

            for (int i = 0; i < _spots.Count; i++)
            {
                RoleSpot s = _spots[i];
                float dSq = (s.position - pPos).sqrMagnitude;

                if (s.spawned != null)
                {
                    if (s.spawned.IsKnockedDown || dSq > despawnSq)
                    {
                        Destroy(s.spawned.gameObject);
                        s.spawned = null;
                    }
                    continue;
                }

                if (dSq <= spawnSq)
                {
                    SpawnAtSpot(s);
                }
            }
        }

        private void DiscoverWorldSpots()
        {
            int seed = 100;

            // 1. Outdoor Chaya Kada Tea Stall (Tea Master pouring meter chaya + customers drinking)
            GameObject teaBench = GameObject.Find("Chaya_Kada_Tea_Bench");
            if (teaBench != null)
            {
                Transform t = teaBench.transform;
                AddSpot("ChayaOut_Master", t.position - t.forward * 0.75f, t.forward, NpcDailyActivity.TeaMasterPour, true, seed++);
                AddSpot("ChayaOut_Cust1", t.position + t.forward * 1.15f - t.right * 0.55f, -t.forward, NpcDailyActivity.DrinkTea, false, seed++);
                AddSpot("ChayaOut_Cust2", t.position + t.forward * 1.25f + t.right * 0.60f, -t.forward - t.right * 0.35f, NpcDailyActivity.DrinkTea, false, seed++);
                AddSpot("ChayaOut_Chat", t.position + t.right * 1.85f + t.forward * 0.7f, -t.right, NpcDailyActivity.Chat, false, seed++);
            }

            // 2. Indoor Chaya Kada Tea Shop (behind TeaCounter, standing on interior floor y = counter.y - 0.55)
            GameObject teaCounter = FindByNameAnyScene("TeaCounter");
            if (teaCounter != null)
            {
                Transform c = teaCounter.transform;
                Vector3 floorBase = new Vector3(c.position.x, c.position.y - 0.55f, c.position.z);
                AddSpot("ChayaIn_Master", floorBase + c.forward * 0.78f, -c.forward, NpcDailyActivity.TeaMasterPour, true, seed++, snap: false);
                AddSpot("ChayaIn_Cust1", floorBase - c.forward * 0.92f - c.right * 0.55f, c.forward, NpcDailyActivity.DrinkTea, false, seed++, snap: false);
                AddSpot("ChayaIn_Cust2", floorBase - c.forward * 0.95f + c.right * 0.65f, c.forward - c.right * 0.3f, NpcDailyActivity.DrinkTea, false, seed++, snap: false);
            }

            // 3. Calicut Bakery storefront (vendor + shoppers)
            GameObject bakerySign = GameObject.Find("Sign_CalicutBakery");
            if (bakerySign != null)
            {
                Transform b = bakerySign.transform;
                AddSpot("Bakery_Vendor", b.position - b.forward * 0.45f, b.forward, NpcDailyActivity.BakeryVendor, true, seed++);
                AddSpot("Bakery_Buy1", b.position + b.forward * 1.4f - b.right * 0.5f, -b.forward, NpcDailyActivity.BrowseShop, false, seed++);
                AddSpot("Bakery_Buy2", b.position + b.forward * 1.55f + b.right * 0.65f, -b.forward - b.right * 0.25f, NpcDailyActivity.CheckPhone, false, seed++);
            }

            // 4. Bus Shelters (commuters checking phones & waiting for KSRTC buses)
            AddShelterCommuters("BusShelter_KSRTC_Mavoor", ref seed);
            AddShelterCommuters("BusShelter_Mananchira", ref seed);

            // 5. Beach benches (relaxed chatting & sea watching)
            for (int i = 1; i <= 3; i++)
            {
                GameObject spot = GameObject.Find($"BeachSpot_{i}");
                if (spot != null)
                {
                    Transform bt = spot.transform;
                    AddSpot($"Beach_{i}_A", bt.position + bt.forward * 1.35f - bt.right * 0.55f, bt.forward, NpcDailyActivity.BeachRelax, false, seed++);
                    AddSpot($"Beach_{i}_B", bt.position + bt.forward * 1.25f + bt.right * 0.65f, bt.forward - bt.right * 0.4f, NpcDailyActivity.Chat, false, seed++);
                }
            }

            // 6. Kovoor Street roadside workers & bus-stop regulars (snapped dynamically once chunk loads)
            Vector3 kStop = KovoorStreet.Point(111.5f, -6.15f);
            AddSpot("Kovoor_Stop1", kStop, KovoorStreet.Right, NpcDailyActivity.WaitLookAround, false, seed++);
            AddSpot("Kovoor_Stop2", kStop + KovoorStreet.Forward * 1.3f, KovoorStreet.Right - KovoorStreet.Forward * 0.3f, NpcDailyActivity.CheckPhone, false, seed++);
            Vector3 kSweep = KovoorStreet.Point(126f, 6.2f);
            AddSpot("Kovoor_Sweeper", kSweep, -KovoorStreet.Right, NpcDailyActivity.SweepStreet, true, seed++);
        }

        private void AddShelterCommuters(string objName, ref int seed)
        {
            GameObject shelter = GameObject.Find(objName);
            if (shelter == null) return;
            Transform st = shelter.transform;
            AddSpot($"{objName}_C1", st.position + st.forward * 0.4f - st.right * 0.85f, st.forward, NpcDailyActivity.WaitLookAround, false, seed++);
            AddSpot($"{objName}_C2", st.position + st.forward * 0.5f + st.right * 0.75f, st.forward - st.right * 0.25f, NpcDailyActivity.CheckPhone, false, seed++);
        }

        private void AddSpot(string id, Vector3 pos, Vector3 facing, NpcDailyActivity act, bool preferShopper, int seed, bool snap = true)
        {
            _spots.Add(new RoleSpot
            {
                id = id,
                position = pos,
                facing = facing,
                activity = act,
                preferShopper = preferShopper,
                styleSeed = seed,
                snapToGround = snap
            });
        }

        private void SpawnAtSpot(RoleSpot s)
        {
            if (s.snapToGround && !WorldChunkStreamer.IsWorldPosLoaded(s.position)) return;

            GameObject prefab = _pedMgr.GetResidentPrefab(s.preferShopper);
            if (prefab == null) return;

            Vector3 spawnPos = s.position;
            if (s.snapToGround)
            {
                if (Physics.Raycast(new Vector3(spawnPos.x, spawnPos.y + 30f, spawnPos.z), Vector3.down, out RaycastHit hit, 55f, ~0, QueryTriggerInteraction.Ignore))
                {
                    spawnPos.y = hit.point.y;
                }
                else
                {
                    return;
                }
            }

            GameObject go = Instantiate(prefab, spawnPos, Quaternion.LookRotation(s.facing.sqrMagnitude > 0.01f ? s.facing.normalized : Vector3.forward, Vector3.up), _container);
            go.name = $"NPC_{s.id}";

            PedestrianNPC npc = go.GetComponent<PedestrianNPC>();
            if (npc != null)
            {
                npc.Initialize(null, 0, 0, 1, 1.45f, 0f);
                KovoorStreet.Dress(npc.transform, s.styleSeed);
                npc.AssignRoleActivity(s.activity, s.facing);
                s.spawned = npc;
            }
        }

        private static GameObject FindByNameAnyScene(string exactName)
        {
            foreach (Transform t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t != null && t.gameObject.scene.IsValid() && t.name == exactName)
                {
                    return t.gameObject;
                }
            }
            return null;
        }
    }
}
