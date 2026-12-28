using KozhikodeOpenWorld.Player;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Auto-spawns a compact GTA-style Vehicle &amp; Bike Proving Ground ~220m south of Kovoor Safe House
    /// with stunt ramps, speed bumps, off-road moguls, steep hill-climb grades, and a slalom drift pad.
    /// </summary>
    public class KozhikodeVehicleTestTrack : MonoBehaviour
    {
        private const double TrackLat = 11.2670;
        private const double TrackLon = 75.8225;

        private bool _groundSnapped;
        private Shader _litShader;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawnTestTrack()
        {
            if (FindAnyObjectByType<PlayerStatsAndWanted>() == null) return;
            if (FindAnyObjectByType<KozhikodeVehicleTestTrack>() != null) return;

            Vector3 pos = KozhikodeGeoReference.LatLonToUnity(TrackLat, TrackLon);
            pos.y = 8.0f;

            GameObject go = new GameObject("--- VEHICLE PROVING GROUND ---");
            go.transform.position = pos;
            go.AddComponent<KozhikodeVehicleTestTrack>();
        }

        private void Awake()
        {
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            BuildProvingGround();
            TrySnapToGround();
        }

        private void Update()
        {
            if (_groundSnapped) return;

            PlayerStatsAndWanted player = PlayerStatsAndWanted.Instance;
            if (player == null) return;

            Vector3 delta = player.transform.position - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < 240f * 240f)
            {
                TrySnapToGround();
            }
        }

        private void BuildProvingGround()
        {
            Material asphaltMat = MakeMat(new Color(0.18f, 0.19f, 0.21f), 0.18f);
            Material concreteMat = MakeMat(new Color(0.55f, 0.54f, 0.50f), 0.12f);
            Material yellowMat = MakeMat(new Color(0.95f, 0.72f, 0.12f), 0.35f);
            Material orangeMat = MakeMat(new Color(0.96f, 0.36f, 0.08f), 0.35f);
            Material dirtMat = MakeMat(new Color(0.44f, 0.28f, 0.18f), 0.06f);

            // Main flat 130m x 85m Proving Ground pad
            MakeBox("BasePad", new Vector3(0f, -0.2f, 0f), new Vector3(130f, 0.5f, 85f), Vector3.zero, asphaltMat);

            // 1. Stunt Launch Ramps (Small, Medium, Large) on West lane
            MakeBox("Ramp_Small", new Vector3(-42f, 0.9f, -10f), new Vector3(8f, 0.5f, 12f), new Vector3(-11f, 0f, 0f), yellowMat);
            MakeBox("Ramp_Medium", new Vector3(-28f, 1.8f, -10f), new Vector3(8f, 0.6f, 14f), new Vector3(-18f, 0f, 0f), orangeMat);
            MakeBox("Ramp_BigStunt", new Vector3(-14f, 3.0f, -10f), new Vector3(9f, 0.7f, 16f), new Vector3(-25f, 0f, 0f), yellowMat);

            // 2. Washboard Speed Bumps (tests suspension & fork bounce)
            for (int i = 0; i < 8; i++)
            {
                float bz = -24f + i * 3.8f;
                MakeCylinder($"SpeedBump_{i}", new Vector3(2f, 0.06f, bz), new Vector3(0.55f, 4.2f, 0.55f), new Vector3(0f, 0f, 90f), yellowMat);
            }

            // 3. Off-Road Articulation Moguls (alternating left/right mounds for 4x4 SUV flex)
            MakeBox("OffRoad_Strip", new Vector3(18f, 0.08f, -8f), new Vector3(12f, 0.16f, 44f), Vector3.zero, dirtMat);
            for (int m = 0; m < 7; m++)
            {
                float mx = (m % 2 == 0) ? 15.2f : 20.8f;
                float mz = -22f + m * 5.2f;
                MakeCylinder($"Mogul_{m}", new Vector3(mx, 0.22f, mz), new Vector3(4.2f, 0.45f, 4.2f), Vector3.zero, dirtMat);
            }

            // 4. Steep Hill-Climb Test (18 deg & 26 deg climbs with flat top deck)
            MakeBox("HillClimb_18Deg", new Vector3(36f, 2.4f, -12f), new Vector3(8f, 0.6f, 16f), new Vector3(-18f, 0f, 0f), concreteMat);
            MakeBox("HillClimb_TopDeck", new Vector3(42f, 4.8f, 2f), new Vector3(20f, 0.6f, 12f), Vector3.zero, concreteMat);
            MakeBox("HillClimb_26Deg", new Vector3(48f, 3.2f, -12f), new Vector3(8f, 0.6f, 15f), new Vector3(-26f, 0f, 0f), orangeMat);

            // 5. Slalom & Handbrake Drift Cones on North lane
            for (int c = 0; c < 8; c++)
            {
                float cx = -44f + c * 9.5f;
                MakeCylinder($"SlalomCone_{c}", new Vector3(cx, 0.45f, 22f), new Vector3(0.5f, 0.45f, 0.5f), Vector3.zero, orangeMat);
            }

            // Entrance Sign
            GameObject signGo = new GameObject("ProvingGroundSign");
            signGo.transform.SetParent(transform, false);
            signGo.transform.localPosition = new Vector3(0f, 4.5f, -40f);
            TextMesh tm = signGo.AddComponent<TextMesh>();
            tm.text = "KOZHIKODE VEHICLE PROVING GROUND\nRAMPS  •  MOGULS  •  HILL CLIMB  •  DRIFT SLALOM";
            tm.fontSize = 36;
            tm.characterSize = 0.20f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1.0f, 0.86f, 0.22f);
        }

        private void MakeBox(string name, Vector3 localPos, Vector3 scale, Vector3 localEuler, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private void MakeCylinder(string name, Vector3 localPos, Vector3 scale, Vector3 localEuler, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private Material MakeMat(Color color, float smoothness)
        {
            Material m = new Material(_litShader);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            else m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private void TrySnapToGround()
        {
            Vector3 p = transform.position;
            if (Physics.Raycast(new Vector3(p.x, 180f, p.z), Vector3.down, out RaycastHit hit, 320f, ~0, QueryTriggerInteraction.Ignore))
            {
                // Avoid snapping onto our own proving ground colliders.
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) return;
                transform.position = new Vector3(p.x, hit.point.y + 0.12f, p.z);
                _groundSnapped = true;
            }
        }
    }
}
