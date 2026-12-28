using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Auto-spawns iconic Kozhikode hero landmarks across the 12 km x 8 km map
    /// (Beach &amp; Twin Piers, Mananchira, SM Street, Railway Station, Kovoor Safe House &amp; Medical College,
    /// KSRTC Bus Stand, Kallai Bridge &amp; Timber Yard, Beypore Port &amp; Pulimuttu, Thondayad Mall Hub,
    /// Kappad Coast, and Thamarassery Churam 320m+ Peak) and snaps them cleanly to terrain as chunks stream in.
    /// </summary>
    public class KozhikodeLandmarksSpawner : MonoBehaviour
    {
        private class LandmarkEntry
        {
            public Transform Root;
            public bool GroundSnapped;
            public float YOffset;
        }

        private readonly List<LandmarkEntry> _landmarks = new List<LandmarkEntry>();
        private readonly List<Material> _nightEmissives = new List<Material>();
        private LandmarkEntry _home;
        private Transform _medicalCollege;
        private Transform _lighthouseBeacon;
        private TimeOfDayManager _timeManager;
        private Shader _litShader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawnLandmarks()
        {
            if (FindAnyObjectByType<PlayerStatsAndWanted>() == null) return;
            if (FindAnyObjectByType<KozhikodeLandmarksSpawner>() != null) return;

            GameObject go = new GameObject("--- KOZHIKODE LANDMARKS ---");
            go.AddComponent<KozhikodeLandmarksSpawner>();
        }

        private void Awake()
        {
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _timeManager = FindAnyObjectByType<TimeOfDayManager>();

            BuildBeachLighthouseAndPier();
            BuildMananchiraSquare();
            BuildSmStreetArch();
            BuildRailwayStation();
            BuildKovoorSafeHouseAndMedicalCollege();
            BuildKsrtcBusStand();
            BuildKallaiBridgeAndTimberYard();
            BuildBeyporePortAndPulimuttu();
            BuildThondayadBypassAndMall();
            BuildKappadCoastMonument();
            BuildThamarasseryChuramPeak();
        }

        private void Update()
        {
            if (_lighthouseBeacon != null)
            {
                _lighthouseBeacon.Rotate(0f, 55f * Time.deltaTime, 0f);
            }

            PlayerStatsAndWanted player = PlayerStatsAndWanted.Instance;
            if (player != null)
            {
                Vector3 pPos = player.transform.position;
                for (int i = 0; i < _landmarks.Count; i++)
                {
                    LandmarkEntry entry = _landmarks[i];
                    if (entry.GroundSnapped || entry.Root == null) continue;

                    Vector3 delta = pPos - entry.Root.position;
                    delta.y = 0f;
                    if ((entry == _home || delta.sqrMagnitude < 450f * 450f) && WorldChunkStreamer.IsWorldPosLoaded(entry.Root.position))
                    {
                        TrySnapToGround(entry);
                    }
                }
            }

            bool isNight = _timeManager == null || _timeManager.TimeOfDayHours < 6.2f || _timeManager.TimeOfDayHours >= 18.0f;
            Color emit = isNight ? new Color(1.0f, 0.82f, 0.42f) * 2.2f : new Color(0.25f, 0.20f, 0.10f) * 0.35f;
            for (int i = 0; i < _nightEmissives.Count; i++)
            {
                if (_nightEmissives[i] != null)
                {
                    _nightEmissives[i].SetColor("_EmissionColor", emit);
                }
            }
        }

        private void BuildBeachLighthouseAndPier()
        {
            // Kozhikode Beach Lighthouse on Beach Road promenade (11.2582 N, 75.7696 E)
            Transform root = CreateLandmarkRoot("Landmark_BeachLighthouse", 11.2582, 75.7696, 0f);

            Material whiteMat = MakeMat(new Color(0.94f, 0.94f, 0.92f), 0.2f);
            Material redMat = MakeMat(new Color(0.78f, 0.14f, 0.12f), 0.25f);
            Material darkMat = MakeMat(new Color(0.16f, 0.18f, 0.20f), 0.4f);
            Material pierMat = MakeMat(new Color(0.46f, 0.34f, 0.24f), 0.1f);
            Material beaconMat = MakeEmissiveMat(new Color(1.0f, 0.92f, 0.68f));

            // Base plinth
            MakeBox(root, "BasePlinth", new Vector3(0f, 1.2f, 0f), new Vector3(6.4f, 2.4f, 6.4f), whiteMat);

            // Alternating red/white tower rings
            for (int i = 0; i < 6; i++)
            {
                float y = 3.8f + i * 3.1f;
                float radius = Mathf.Lerp(4.2f, 2.4f, i / 5f);
                MakeCylinder(root, $"TowerRing_{i}", new Vector3(0f, y, 0f), new Vector3(radius, 1.6f, radius), i % 2 == 0 ? whiteMat : redMat);
            }

            // Lantern gallery & rotating beacon
            MakeCylinder(root, "GalleryDeck", new Vector3(0f, 21.4f, 0f), new Vector3(3.4f, 0.35f, 3.4f), darkMat);
            GameObject lantern = MakeCylinder(root, "LanternRoom", new Vector3(0f, 22.8f, 0f), new Vector3(2.1f, 1.1f, 2.1f), beaconMat);
            _lighthouseBeacon = lantern.transform;
            MakeCylinder(root, "LanternCap", new Vector3(0f, 24.1f, 0f), new Vector3(2.5f, 0.45f, 2.5f), redMat);

            // Beach pier extending west (-X) toward the Arabian Sea + ruined second sea pier south of lighthouse
            MakeBox(root, "SeaPierDeck", new Vector3(-22f, 1.4f, 0f), new Vector3(36f, 0.45f, 4.8f), pierMat);
            for (int p = 0; p < 5; p++)
            {
                float px = -8f - p * 7.5f;
                MakeBox(root, $"PierPilingL_{p}", new Vector3(px, -0.5f, -2.0f), new Vector3(0.45f, 4.0f, 0.45f), darkMat);
                MakeBox(root, $"PierPilingR_{p}", new Vector3(px, -0.5f, 2.0f), new Vector3(0.45f, 4.0f, 0.45f), darkMat);
            }

            // Iconic old ruined south pier pilings & promenade bollards
            for (int r = 0; r < 6; r++)
            {
                float rx = -6f - r * 6.5f;
                float h = r < 2 ? 3.2f : 2.3f;
                MakeBox(root, $"OldPierStumpL_{r}", new Vector3(rx, -0.4f, -34f), new Vector3(0.55f, h, 0.55f), darkMat);
                MakeBox(root, $"OldPierStumpR_{r}", new Vector3(rx, -0.4f, -30.5f), new Vector3(0.55f, h, 0.55f), darkMat);
            }

            AddSign(root, new Vector3(0f, 3.0f, 3.4f), "KOZHIKODE BEACH\nLIGHTHOUSE", 0.14f, Color.white);
        }

        private void BuildMananchiraSquare()
        {
            // Mananchira Square Park Gate & Fountain (11.2538 N, 75.7793 E)
            Transform root = CreateLandmarkRoot("Landmark_MananchiraSquare", 11.2538, 75.7793, 0f);

            Material lateriteMat = MakeMat(new Color(0.56f, 0.22f, 0.16f), 0.12f);
            Material creamMat = MakeMat(new Color(0.92f, 0.88f, 0.78f), 0.15f);
            Material roofTileMat = MakeMat(new Color(0.62f, 0.24f, 0.14f), 0.2f);
            Material waterMat = MakeMat(new Color(0.14f, 0.56f, 0.68f), 0.82f);
            Material lampMat = MakeEmissiveMat(new Color(1.0f, 0.86f, 0.45f));

            // Heritage Kerala Archway
            MakeBox(root, "PillarLeft", new Vector3(-4.2f, 3.0f, 0f), new Vector3(1.2f, 6.0f, 1.2f), lateriteMat);
            MakeBox(root, "PillarRight", new Vector3(4.2f, 3.0f, 0f), new Vector3(1.2f, 6.0f, 1.2f), lateriteMat);
            MakeBox(root, "ArchBeam", new Vector3(0f, 5.6f, 0f), new Vector3(10.2f, 1.1f, 1.4f), creamMat);
            MakeBox(root, "KeralaRoof", new Vector3(0f, 6.6f, 0f), new Vector3(11.4f, 0.7f, 2.8f), roofTileMat);
            MakeBox(root, "LampL", new Vector3(-4.2f, 6.3f, 0f), new Vector3(0.5f, 0.5f, 0.5f), lampMat);
            MakeBox(root, "LampR", new Vector3(4.2f, 6.3f, 0f), new Vector3(0.5f, 0.5f, 0.5f), lampMat);

            // Fountain inside square
            MakeCylinder(root, "FountainRim", new Vector3(0f, 0.45f, 12f), new Vector3(7.5f, 0.45f, 7.5f), creamMat);
            MakeCylinder(root, "FountainWater", new Vector3(0f, 0.75f, 12f), new Vector3(6.6f, 0.12f, 6.6f), waterMat);
            MakeCylinder(root, "FountainSpire", new Vector3(0f, 1.8f, 12f), new Vector3(1.1f, 1.3f, 1.1f), lateriteMat);

            AddSign(root, new Vector3(0f, 5.65f, -0.82f), "MANANCHIRA SQUARE", 0.16f, new Color(0.22f, 0.10f, 0.06f));
        }

        private void BuildSmStreetArch()
        {
            // S.M. Street (Mittayi Theruvu) Entrance Arch (11.2512 N, 75.7812 E)
            Transform root = CreateLandmarkRoot("Landmark_SMStreetArch", 11.2512, 75.7812, 0f);

            Material stoneMat = MakeMat(new Color(0.86f, 0.80f, 0.68f), 0.18f);
            Material goldMat = MakeMat(new Color(0.88f, 0.68f, 0.22f), 0.55f);
            Material festiveMat = MakeEmissiveMat(new Color(1.0f, 0.82f, 0.32f));

            MakeBox(root, "ArchPillarL", new Vector3(-5.2f, 3.4f, 0f), new Vector3(1.1f, 6.8f, 1.1f), stoneMat);
            MakeBox(root, "ArchPillarR", new Vector3(5.2f, 3.4f, 0f), new Vector3(1.1f, 6.8f, 1.1f), stoneMat);
            MakeBox(root, "HeaderBoard", new Vector3(0f, 6.2f, 0f), new Vector3(11.8f, 1.4f, 1.2f), stoneMat);
            MakeBox(root, "GoldTrim", new Vector3(0f, 7.05f, 0f), new Vector3(12.2f, 0.3f, 1.4f), goldMat);

            for (int b = -4; b <= 4; b++)
            {
                MakeBox(root, $"FestiveLight_{b}", new Vector3(b * 1.15f, 5.35f, 0f), new Vector3(0.28f, 0.28f, 0.28f), festiveMat);
            }

            AddSign(root, new Vector3(0f, 6.25f, -0.72f), "S.M. STREET  •  MITTAYI THERUVU", 0.14f, new Color(0.45f, 0.12f, 0.08f));
        }

        private void BuildRailwayStation()
        {
            // Kozhikode Railway Station (11.2468 N, 75.7804 E)
            Transform root = CreateLandmarkRoot("Landmark_RailwayStation", 11.2468, 75.7804, 0f);

            Material wallMat = MakeMat(new Color(0.94f, 0.90f, 0.80f), 0.15f);
            Material roofMat = MakeMat(new Color(0.64f, 0.22f, 0.14f), 0.22f);
            Material trimMat = MakeMat(new Color(0.54f, 0.20f, 0.15f), 0.2f);
            Material clockMat = MakeEmissiveMat(new Color(0.98f, 0.94f, 0.78f));

            // Main facade + portico
            MakeBox(root, "StationHall", new Vector3(0f, 4.5f, 0f), new Vector3(26f, 9.0f, 10f), wallMat);
            MakeBox(root, "MainRoof", new Vector3(0f, 9.5f, 0f), new Vector3(27.5f, 1.1f, 11.2f), roofMat);
            MakeBox(root, "PorticoCanopy", new Vector3(0f, 4.4f, -6.5f), new Vector3(12f, 0.55f, 3.6f), trimMat);

            // Central clock tower
            MakeBox(root, "ClockTower", new Vector3(0f, 11.8f, -1.5f), new Vector3(4.2f, 6.0f, 4.2f), wallMat);
            MakeBox(root, "ClockTowerRoof", new Vector3(0f, 15.2f, -1.5f), new Vector3(4.8f, 1.0f, 4.8f), roofMat);
            MakeCylinder(root, "ClockDial", new Vector3(0f, 12.6f, -3.65f), new Vector3(1.8f, 0.18f, 1.8f), clockMat)
                .transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            AddSign(root, new Vector3(0f, 5.2f, -5.15f), "KOZHIKODE RAILWAY STATION", 0.16f, new Color(0.55f, 0.12f, 0.10f));
        }

        private void BuildKovoorHome(Vector3 location)
        {
            var prefab = Resources.Load<GameObject>("Kovoor/kovoor_safehouse");
            if (prefab == null)
            {
                Debug.LogError("Missing Kovoor/kovoor_safehouse FBX in Resources.");
                return;
            }

            // Snap at the house itself, independently of the hospital and driveway.
            Transform site = CreateLandmarkRootAtWorldPos("Kovoor_SafeHouse", location, 0.045f);
            _home = _landmarks[_landmarks.Count - 1];
            GameObject model = Instantiate(prefab, site, false);
            model.name = "Kovoor_Exterior";
            // Blender -Y faces the road. Unity's FBX import reverses X and Z.
            model.transform.Rotate(0f, 180f, 0f, Space.World);

            var finishes = new Dictionary<string, Material>();
            foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string key = slots[i] != null ? slots[i].name : "Limewash";
                    if (!finishes.TryGetValue(key, out Material finish))
                    {
                        string hex = key switch
                        {
                            "Rose" => "#E599AC", "Steel" => "#24252A", "Teak" => "#643834",
                            "Glass" => "#42575A", "Stone" => "#9E9B91", "Paving" => "#C8C5BA",
                            "Zinc" => "#999F9F", "Ivory" => "#FFFBED", "Brass" => "#E4C48B",
                            "Basalt" => "#393636", _ => "#F5F3E7"
                        };
                        ColorUtility.TryParseHtmlString(hex, out Color tint);
                        finish = MakeMat(tint, key == "Glass" ? 0.72f : 0.22f);
                        finish.name = "Kovoor_" + key;
                        finishes.Add(key, finish);
                    }
                    slots[i] = finish;
                }
                renderer.sharedMaterials = slots;

                // Static surfaces only. Keep the porch steps, balcony and carport open.
                if (renderer.name == "Structure" || renderer.name == "Courtyard" ||
                    renderer.name == "Balcony" || renderer.name == "Roof steelwork")
                {
                    var collider = renderer.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                }
            }

            MakeBox(site, "PorchLight", new Vector3(-2.1f, 3.085f, -0.835f),
                new Vector3(0.24f, 0.06f, 0.24f), MakeEmissiveMat(new Color(1f, 0.86f, 0.52f)))
                .GetComponent<Collider>().enabled = false;

            // The approved porch floor is at 0.385 m, with the door facing west.
            var entry = GameObject.Find("Portal_Enter_SafeHouse")?.GetComponent<InteriorPortal>();
            if (entry != null) entry.BindKovoorHome(site);
            else Debug.LogWarning("Kovoor exterior loaded without the safe house portal.");
        }


        private void BuildKovoorSafeHouseAndMedicalCollege()
        {
            // Kovoor Safe House & Medical College Hub (11.2690 N, 75.8220 E)
            // Offset buildings around the player spawn & parked vehicles so driveways remain completely clear.
            Vector3 driveway = KozhikodeGeoReference.LatLonToUnity(11.2690, 75.8220, 4f);

            Material hospitalMat = MakeMat(new Color(0.92f, 0.95f, 0.98f), 0.22f);
            Material accentTealMat = MakeMat(new Color(0.10f, 0.45f, 0.52f), 0.3f);
            Material crossRedMat = MakeEmissiveMat(new Color(0.95f, 0.16f, 0.16f));

            BuildKovoorHome(driveway + new Vector3(-12f, 0f, 20f));

            // 2. Kozhikode Medical College Wing (east side of Kovoor compound)
            Transform root = CreateLandmarkRootAtWorldPos("Landmark_KovoorSafeHouseAndMedicalCollege",
                driveway + new Vector3(44f, 0f, 26f), -0.15f);
            _medicalCollege = root;
            MakeBox(root, "MedCollege_MainBlock", new Vector3(0f, 6.0f, 0f), new Vector3(28f, 12.0f, 14f), hospitalMat);
            MakeBox(root, "MedCollege_TrimBand", new Vector3(0f, 11.4f, 0f), new Vector3(28.6f, 1.1f, 14.6f), accentTealMat);
            MakeBox(root, "MedCollege_Portico", new Vector3(0f, 4.2f, -9.0f), new Vector3(10f, 0.6f, 4.5f), accentTealMat);
            MakeBox(root, "MedCollege_PorticoColL", new Vector3(-4.2f, 2.1f, -10.8f), new Vector3(0.6f, 4.2f, 0.6f), hospitalMat);
            MakeBox(root, "MedCollege_PorticoColR", new Vector3(4.2f, 2.1f, -10.8f), new Vector3(0.6f, 4.2f, 0.6f), hospitalMat);
            MakeBox(root, "MedCollege_CrossH", new Vector3(0f, 8.6f, -7.15f), new Vector3(2.8f, 0.75f, 0.25f), crossRedMat);
            MakeBox(root, "MedCollege_CrossV", new Vector3(0f, 8.6f, -7.15f), new Vector3(0.75f, 2.8f, 0.25f), crossRedMat);
            AddSign(root, new Vector3(0f, 5.2f, -7.35f), "KOZHIKODE MEDICAL COLLEGE", 0.14f, new Color(0.10f, 0.35f, 0.42f));
        }

        private void BuildKsrtcBusStand()
        {
            // KSRTC Bus Terminus on Mavoor Road (11.2564 N, 75.7878 E)
            Transform root = CreateLandmarkRoot("Landmark_KSRTCBusStand", 11.2564, 75.7878, 0f);

            Material concreteMat = MakeMat(new Color(0.78f, 0.78f, 0.75f), 0.18f);
            Material ksrtcRedMat = MakeMat(new Color(0.80f, 0.15f, 0.14f), 0.28f);
            Material ksrtcYellowMat = MakeMat(new Color(0.95f, 0.72f, 0.14f), 0.32f);
            Material darkSteelMat = MakeMat(new Color(0.18f, 0.20f, 0.24f), 0.45f);
            Material signGlowMat = MakeEmissiveMat(new Color(1.0f, 0.78f, 0.28f));

            // Terminal building & ticket hall
            MakeBox(root, "Terminal_Hall", new Vector3(0f, 4.2f, 12f), new Vector3(32f, 8.4f, 10f), concreteMat);
            MakeBox(root, "Terminal_RedBand", new Vector3(0f, 7.6f, 12f), new Vector3(32.6f, 1.3f, 10.6f), ksrtcRedMat);
            MakeBox(root, "Terminal_YellowStrip", new Vector3(0f, 6.7f, 12f), new Vector3(32.6f, 0.45f, 10.6f), ksrtcYellowMat);

            // Cantilever bus boarding bay shelter
            MakeBox(root, "BusBay_Canopy", new Vector3(0f, 4.9f, 2f), new Vector3(30f, 0.55f, 9f), ksrtcRedMat);
            for (int i = -2; i <= 2; i++)
            {
                MakeBox(root, $"BayPillar_{i + 2}", new Vector3(i * 6.8f, 2.4f, 5.5f), new Vector3(0.65f, 4.8f, 0.65f), darkSteelMat);
                MakeBox(root, $"BayDivider_{i + 2}", new Vector3(i * 6.8f, 0.45f, -0.5f), new Vector3(0.45f, 0.9f, 5.5f), ksrtcYellowMat);
            }
            MakeBox(root, "StationBoardLight", new Vector3(0f, 5.5f, -2.55f), new Vector3(14f, 0.3f, 0.25f), signGlowMat);
            AddSign(root, new Vector3(0f, 8.0f, 6.6f), "KSRTC BUS STAND  •  KOZHIKODE", 0.15f, Color.white);
        }

        private void BuildKallaiBridgeAndTimberYard()
        {
            // Kallai Steel Truss Bridge & Timber Yard (11.2368 N, 75.7845 E)
            Transform root = CreateLandmarkRoot("Landmark_KallaiBridgeAndTimberYard", 11.2368, 75.7845, 0f);

            Material steelMat = MakeMat(new Color(0.28f, 0.34f, 0.38f), 0.48f);
            Material deckMat = MakeMat(new Color(0.24f, 0.25f, 0.26f), 0.15f);
            Material timberMat = MakeMat(new Color(0.44f, 0.28f, 0.16f), 0.12f);
            Material shedRoofMat = MakeMat(new Color(0.55f, 0.24f, 0.16f), 0.2f);
            Material lanternMat = MakeEmissiveMat(new Color(1.0f, 0.84f, 0.42f));

            // Bridge side truss portals positioned clear on east/west flanks of north-south road
            MakeBox(root, "BridgeSideCurbL", new Vector3(-6.4f, 0.6f, 0f), new Vector3(0.8f, 1.2f, 44f), deckMat);
            MakeBox(root, "BridgeSideCurbR", new Vector3(6.4f, 0.6f, 0f), new Vector3(0.8f, 1.2f, 44f), deckMat);
            for (int z = -18; z <= 18; z += 9)
            {
                MakeBox(root, $"TrussPostL_{z}", new Vector3(-6.4f, 3.6f, z), new Vector3(0.55f, 6.2f, 0.55f), steelMat);
                MakeBox(root, $"TrussPostR_{z}", new Vector3(6.4f, 3.6f, z), new Vector3(0.55f, 6.2f, 0.55f), steelMat);
            }
            MakeBox(root, "TrussTopChordL", new Vector3(-6.4f, 6.7f, 0f), new Vector3(0.55f, 0.55f, 38f), steelMat);
            MakeBox(root, "TrussTopChordR", new Vector3(6.4f, 6.7f, 0f), new Vector3(0.55f, 0.55f, 38f), steelMat);
            MakeBox(root, "PortalArchNorth", new Vector3(0f, 6.8f, 18f), new Vector3(13.4f, 0.7f, 0.7f), steelMat);
            MakeBox(root, "PortalArchSouth", new Vector3(0f, 6.8f, -18f), new Vector3(13.4f, 0.7f, 0.7f), steelMat);
            MakeBox(root, "BridgeLampN", new Vector3(0f, 7.25f, 18f), new Vector3(0.9f, 0.35f, 0.35f), lanternMat);

            // Timber sawmill shed & stacked logs east of bridge
            Vector3 yard = new Vector3(22f, 0f, -6f);
            MakeBox(root, "TimberShedRoof", yard + new Vector3(0f, 4.4f, 0f), new Vector3(14f, 0.5f, 10f), shedRoofMat);
            MakeBox(root, "TimberShedPost1", yard + new Vector3(-6f, 2.1f, -4f), new Vector3(0.45f, 4.2f, 0.45f), steelMat);
            MakeBox(root, "TimberShedPost2", yard + new Vector3(6f, 2.1f, -4f), new Vector3(0.45f, 4.2f, 0.45f), steelMat);
            MakeBox(root, "TimberShedPost3", yard + new Vector3(-6f, 2.1f, 4f), new Vector3(0.45f, 4.2f, 0.45f), steelMat);
            MakeBox(root, "TimberShedPost4", yard + new Vector3(6f, 2.1f, 4f), new Vector3(0.45f, 4.2f, 0.45f), steelMat);
            for (int l = 0; l < 4; l++)
            {
                GameObject log = MakeCylinder(root, $"TeakLog_{l}", yard + new Vector3(-2f + l * 1.3f, 0.65f, 0f), new Vector3(0.95f, 3.6f, 0.95f), timberMat);
                log.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            AddSign(root, new Vector3(0f, 7.5f, -18.5f), "KALLAI BRIDGE & TIMBER YARD", 0.14f, new Color(0.96f, 0.86f, 0.48f));
        }

        private void BuildBeyporePortAndPulimuttu()
        {
            // Beypore Port & Pulimuttu Stone Breakwater (11.2290 N, 75.7860 E)
            Transform root = CreateLandmarkRoot("Landmark_BeyporePort", 11.2290, 75.7860, 0f);

            Material stoneMat = MakeMat(new Color(0.42f, 0.43f, 0.45f), 0.12f);
            Material warehouseMat = MakeMat(new Color(0.76f, 0.72f, 0.64f), 0.18f);
            Material craneYellowMat = MakeMat(new Color(0.92f, 0.66f, 0.14f), 0.45f);
            Material containerBlueMat = MakeMat(new Color(0.16f, 0.36f, 0.62f), 0.3f);
            Material portBeaconMat = MakeEmissiveMat(new Color(0.35f, 0.95f, 0.55f));

            // Cargo warehouse & port crane
            MakeBox(root, "PortWarehouse", new Vector3(14f, 3.6f, 8f), new Vector3(18f, 7.2f, 12f), warehouseMat);
            MakeBox(root, "CargoContainer_A", new Vector3(12f, 1.4f, -6f), new Vector3(6.2f, 2.8f, 2.6f), containerBlueMat);
            MakeBox(root, "PortCrane_Mast", new Vector3(-2f, 7.5f, 4f), new Vector3(1.6f, 15f, 1.6f), craneYellowMat);
            MakeBox(root, "PortCrane_Boom", new Vector3(-9f, 14.5f, 4f), new Vector3(16f, 1.1f, 1.2f), craneYellowMat);

            // Long Pulimuttu stone breakwater jetty extending west (-X) toward sea
            MakeBox(root, "Pulimuttu_Jetty", new Vector3(-36f, 0.9f, 0f), new Vector3(68f, 2.0f, 6.2f), stoneMat);
            MakeCylinder(root, "Pulimuttu_TipMarker", new Vector3(-69f, 3.4f, 0f), new Vector3(2.2f, 3.2f, 2.2f), stoneMat);
            MakeCylinder(root, "Pulimuttu_GreenBeacon", new Vector3(-69f, 6.9f, 0f), new Vector3(0.9f, 0.6f, 0.9f), portBeaconMat);

            AddSign(root, new Vector3(4.5f, 5.2f, 2.2f), "BEYPORE PORT  •  PULIMUTTU", 0.14f, Color.white);
        }

        private void BuildThondayadBypassAndMall()
        {
            // Thondayad Bypass Flyover & HiLITE-style Mall Hub (11.2545 N, 75.8145 E)
            Transform root = CreateLandmarkRoot("Landmark_ThondayadBypassMall", 11.2545, 75.8145, 0f);

            Material concreteMat = MakeMat(new Color(0.84f, 0.85f, 0.86f), 0.24f);
            Material glassMat = MakeMat(new Color(0.16f, 0.42f, 0.56f), 0.88f);
            Material neonCyanMat = MakeEmissiveMat(new Color(0.22f, 0.88f, 0.98f));
            Material neonGoldMat = MakeEmissiveMat(new Color(1.0f, 0.78f, 0.28f));

            // HiLITE-style Modern Mall Towers
            MakeBox(root, "Mall_Podium", new Vector3(24f, 4.5f, 0f), new Vector3(28f, 9.0f, 22f), concreteMat);
            MakeBox(root, "Mall_GlassTowerL", new Vector3(18f, 14.5f, 0f), new Vector3(11f, 14f, 13f), glassMat);
            MakeBox(root, "Mall_GlassTowerR", new Vector3(31f, 12.5f, 0f), new Vector3(10f, 10f, 12f), glassMat);
            MakeBox(root, "Mall_NeonCrownL", new Vector3(18f, 21.8f, 0f), new Vector3(11.4f, 0.55f, 13.4f), neonCyanMat);
            MakeBox(root, "Mall_NeonCrownR", new Vector3(31f, 17.8f, 0f), new Vector3(10.4f, 0.55f, 12.4f), neonGoldMat);

            // Thondayad Bypass Flyover Span (elevated portal over road)
            MakeBox(root, "Flyover_PierW", new Vector3(-9.5f, 3.8f, 0f), new Vector3(1.8f, 7.6f, 4.2f), concreteMat);
            MakeBox(root, "Flyover_PierE", new Vector3(9.5f, 3.8f, 0f), new Vector3(1.8f, 7.6f, 4.2f), concreteMat);
            MakeBox(root, "Flyover_Deck", new Vector3(0f, 7.8f, 0f), new Vector3(24f, 1.3f, 9.5f), concreteMat);

            AddSign(root, new Vector3(24f, 8.2f, -11.3f), "THONDAYAD  •  HiLITE MALL", 0.16f, Color.white);
        }

        private void BuildKappadCoastMonument()
        {
            // North Rocky Coast / Kappad Monument (11.2865 N, 75.7655 E)
            Transform root = CreateLandmarkRoot("Landmark_KappadCoast", 11.2865, 75.7655, 0f);

            Material stoneMat = MakeMat(new Color(0.68f, 0.62f, 0.52f), 0.15f);
            Material bronzeMat = MakeMat(new Color(0.32f, 0.24f, 0.16f), 0.65f);
            Material lanternMat = MakeEmissiveMat(new Color(1.0f, 0.86f, 0.45f));

            MakeBox(root, "Monument_Base", new Vector3(0f, 0.8f, 0f), new Vector3(6.5f, 1.6f, 6.5f), stoneMat);
            MakeBox(root, "Monument_Obelisk", new Vector3(0f, 5.2f, 0f), new Vector3(1.8f, 7.5f, 1.8f), stoneMat);
            MakeBox(root, "Monument_Plaque", new Vector3(0f, 2.8f, -1.0f), new Vector3(1.2f, 1.6f, 0.25f), bronzeMat);
            MakeCylinder(root, "Monument_TopLight", new Vector3(0f, 9.3f, 0f), new Vector3(0.8f, 0.45f, 0.8f), lanternMat);

            AddSign(root, new Vector3(0f, 1.8f, -3.45f), "KAPPAD ROCKY COAST", 0.14f, Color.white);
        }

        private void BuildThamarasseryChuramPeak()
        {
            // Western Ghats / Mini Thamarassery Churam Summit Overlook (Chunks 92 & 96, Bottom-Right Peak)
            Transform root = CreateLandmarkRootAtWorldPos("Landmark_ThamarasseryChuramPeak", new Vector3(11550f, 320f, 950f), 0f);

            Material stoneMat = MakeMat(new Color(0.46f, 0.44f, 0.40f), 0.15f);
            Material roofMat = MakeMat(new Color(0.62f, 0.24f, 0.14f), 0.22f);
            Material timberMat = MakeMat(new Color(0.42f, 0.26f, 0.15f), 0.15f);
            Material beaconMat = MakeEmissiveMat(new Color(1.0f, 0.78f, 0.30f));

            // Viewpoint stone deck & parapet walls
            MakeBox(root, "Peak_Platform", new Vector3(0f, 0.45f, 0f), new Vector3(14f, 0.9f, 12f), stoneMat);
            MakeBox(root, "Peak_ParapetW", new Vector3(-6.6f, 1.35f, 0f), new Vector3(0.7f, 1.1f, 12f), stoneMat);
            MakeBox(root, "Peak_ParapetS", new Vector3(0f, 1.35f, -5.6f), new Vector3(14f, 1.1f, 0.7f), stoneMat);

            // Hilltop Kerala Watch Pavilion
            MakeBox(root, "Pavilion_Col1", new Vector3(-3.2f, 2.6f, 2.4f), new Vector3(0.45f, 3.6f, 0.45f), timberMat);
            MakeBox(root, "Pavilion_Col2", new Vector3(3.2f, 2.6f, 2.4f), new Vector3(0.45f, 3.6f, 0.45f), timberMat);
            MakeBox(root, "Pavilion_Col3", new Vector3(-3.2f, 2.6f, -2.4f), new Vector3(0.45f, 3.6f, 0.45f), timberMat);
            MakeBox(root, "Pavilion_Col4", new Vector3(3.2f, 2.6f, -2.4f), new Vector3(0.45f, 3.6f, 0.45f), timberMat);
            MakeBox(root, "Pavilion_Roof", new Vector3(0f, 4.7f, 0f), new Vector3(8.2f, 0.7f, 6.4f), roofMat);
            MakeCylinder(root, "Peak_Beacon", new Vector3(0f, 5.45f, 0f), new Vector3(1.1f, 0.55f, 1.1f), beaconMat);

            AddSign(root, new Vector3(0f, 3.5f, -2.85f), "THAMARASSERY CHURAM\n320m PEAK VIEWPOINT", 0.14f, Color.white);
        }

        private Transform CreateLandmarkRoot(string objName, double lat, double lon, float yOffset)
        {
            Vector3 pos = KozhikodeGeoReference.LatLonToUnity(lat, lon);
            pos.y = 4f;
            return CreateLandmarkRootAtWorldPos(objName, pos, yOffset);
        }

        private Transform CreateLandmarkRootAtWorldPos(string objName, Vector3 worldPos, float yOffset)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.position = worldPos;

            _landmarks.Add(new LandmarkEntry
            {
                Root = go.transform,
                GroundSnapped = false,
                YOffset = yOffset
            });
            return go.transform;
        }

        private GameObject MakeBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private GameObject MakeCylinder(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private void AddSign(Transform parent, Vector3 localPos, string text, float charSize, Color color)
        {
            GameObject go = new GameObject("SignText");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 42;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
        }

        private Material MakeMat(Color color, float smoothness)
        {
            Material m = new Material(_litShader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private Material MakeEmissiveMat(Color color)
        {
            Material m = MakeMat(color, 0.7f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * 2.0f);
            _nightEmissives.Add(m);
            return m;
        }

        private void PlaceHomeOnTerrain(Terrain terrain)
        {
            // Sample the entire paved lot once. Its origin is the house, not the lot centre.
            Transform site = _home.Root;
            Vector3 pos = site.position;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int x = 0; x <= 16; x++)
            for (int z = 0; z <= 14; z++)
            {
                Vector3 point = pos + new Vector3(-8.6f + 0.9f * x, 0f, -9.8f + z);
                float y = terrain.SampleHeight(point) + terrain.transform.position.y;
                low = Mathf.Min(y, low);
                high = Mathf.Max(y, high);
            }
            pos.y = high + _home.YOffset;
            site.position = pos;
            float depth = pos.y - low + 0.12f;
            MakeBox(site, "Courtyard_Foundation", new Vector3(-1.4f, -0.03f - depth * 0.5f, -2.8f),
                new Vector3(14.38f, depth, 13.98f), MakeMat(new Color(0.56f, 0.50f, 0.43f), 0.15f));
            _home.GroundSnapped = true;
        }

        private void TrySnapToGround(LandmarkEntry entry)
        {
            Vector3 pos = entry.Root.position;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(pos.x, 500f, pos.z), Vector3.down, 650f, ~0, QueryTriggerInteraction.Ignore);

            float bestPriorityY = float.NegativeInfinity;
            float bestFallbackY = float.NegativeInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (h.transform == entry.Root || h.transform.IsChildOf(entry.Root)) continue;

                if (entry == _home)
                {
                    if (h.collider is TerrainCollider && h.collider.TryGetComponent(out Terrain terrain))
                    {
                        PlaceHomeOnTerrain(terrain);
                        return;
                    }
                    continue;
                }

                // The raised road at the old shared origin is above the actual lot.
                if (entry.Root == _medicalCollege && !(h.collider is TerrainCollider)) continue;
                float hitY = h.point.y;
                if (h.collider is TerrainCollider || h.collider.gameObject.name.StartsWith("Road_"))
                {
                    if (hitY > bestPriorityY) bestPriorityY = hitY;
                }
                if (hitY > bestFallbackY) bestFallbackY = hitY;
            }

            float chosenY = bestPriorityY > float.NegativeInfinity ? bestPriorityY : bestFallbackY;
            if (chosenY > float.NegativeInfinity)
            {
                entry.Root.position = new Vector3(pos.x, chosenY + entry.YOffset, pos.z);
                entry.GroundSnapped = true;
            }
        }
    }
}
