using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.UI;
using KozhikodeOpenWorld.Vehicles;
using UnityEngine;

namespace KozhikodeOpenWorld.World
{
    /// <summary>
    /// Auto-spawning Kerala Motor Works / Pay 'n' Spray bay near Mavoor Rd &amp; Mananchira.
    /// Driving or walking inside repairs/resprays the vehicle, restores health, and clears Wanted Stars.
    /// </summary>
    public class PayNSprayGarage : MonoBehaviour
    {
        private const double GarageLat = 11.2572;
        private const double GarageLon = 75.7825;

        [SerializeField] private float triggerRadius = 6.5f;
        [SerializeField] private int serviceCostInr = 100;
        [SerializeField] private float retriggerCooldown = 10f;

        private static readonly Color[] ResprayPalette =
        {
            new Color(0.92f, 0.94f, 0.96f), // Pearl White
            new Color(0.16f, 0.36f, 0.68f), // Kozhikode Blue
            new Color(0.76f, 0.16f, 0.16f), // Cherry Red
            new Color(0.18f, 0.50f, 0.34f), // Kerala Green
            new Color(0.94f, 0.68f, 0.12f), // Auto Gold
            new Color(0.24f, 0.26f, 0.30f)  // Graphite
        };

        private float _cooldownTimer;
        private bool _groundSnapped;
        private int _colorIndex;
        private Transform _markerBeacon;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoSpawnPayNSpray()
        {
            if (FindAnyObjectByType<PlayerStatsAndWanted>() == null) return;
            if (FindAnyObjectByType<PayNSprayGarage>() != null) return;

            Vector3 pos = KozhikodeGeoReference.LatLonToUnity(GarageLat, GarageLon);
            pos.y = 4f;

            GameObject go = new GameObject("PayNSpray_KozhikodeMotorWorks");
            go.transform.position = pos;
            PayNSprayGarage garage = go.AddComponent<PayNSprayGarage>();
            garage.BuildVisuals();
            garage.TrySnapToGround();
        }

        private void BuildVisuals()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            // Ground spray pad
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "SprayBayPad";
            pad.transform.SetParent(transform, false);
            pad.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            pad.transform.localScale = new Vector3(9.5f, 0.08f, 9.5f);
            Destroy(pad.GetComponent<Collider>());
            Renderer padRend = pad.GetComponent<Renderer>();
            if (padRend != null && litShader != null)
            {
                Material padMat = new Material(litShader);
                padMat.color = new Color(0.08f, 0.62f, 0.72f, 1f);
                padMat.EnableKeyword("_EMISSION");
                padMat.SetColor("_EmissionColor", new Color(0.05f, 0.42f, 0.50f));
                padRend.sharedMaterial = padMat;
            }

            // Overhead canopy
            GameObject canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
            canopy.name = "GarageCanopy";
            canopy.transform.SetParent(transform, false);
            canopy.transform.localPosition = new Vector3(0f, 4.4f, 0f);
            canopy.transform.localScale = new Vector3(8.5f, 0.45f, 8.5f);
            Destroy(canopy.GetComponent<Collider>());
            Renderer canopyRend = canopy.GetComponent<Renderer>();
            if (canopyRend != null && litShader != null)
            {
                Material canopyMat = new Material(litShader);
                canopyMat.color = new Color(0.14f, 0.16f, 0.20f);
                canopyRend.sharedMaterial = canopyMat;
            }

            // Corner pillars
            Vector3[] pillarOffsets =
            {
                new Vector3(-3.8f, 2.2f, -3.8f),
                new Vector3(3.8f, 2.2f, -3.8f),
                new Vector3(-3.8f, 2.2f, 3.8f),
                new Vector3(3.8f, 2.2f, 3.8f)
            };
            for (int i = 0; i < pillarOffsets.Length; i++)
            {
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = $"Pillar_{i}";
                pillar.transform.SetParent(transform, false);
                pillar.transform.localPosition = pillarOffsets[i];
                pillar.transform.localScale = new Vector3(0.45f, 4.4f, 0.45f);
                Destroy(pillar.GetComponent<Collider>());
            }

            // Rotating spray icon above canopy
            GameObject icon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            icon.name = "SprayBeacon";
            icon.transform.SetParent(transform, false);
            icon.transform.localPosition = new Vector3(0f, 6.2f, 0f);
            icon.transform.localScale = new Vector3(1.1f, 1.1f, 1.1f);
            Destroy(icon.GetComponent<Collider>());
            Renderer iconRend = icon.GetComponent<Renderer>();
            if (iconRend != null && litShader != null)
            {
                Material iconMat = new Material(litShader);
                iconMat.color = new Color(1.0f, 0.68f, 0.12f);
                iconMat.EnableKeyword("_EMISSION");
                iconMat.SetColor("_EmissionColor", new Color(0.95f, 0.55f, 0.08f));
                iconRend.sharedMaterial = iconMat;
            }
            _markerBeacon = icon.transform;

            // Sign text
            GameObject signGo = new GameObject("PayNSpraySign");
            signGo.transform.SetParent(transform, false);
            signGo.transform.localPosition = new Vector3(0f, 5.15f, 0f);
            TextMesh tm = signGo.AddComponent<TextMesh>();
            tm.text = "KOZHIKODE MOTOR WORKS\nPAY 'N' SPRAY  (₹ 100)";
            tm.fontSize = 36;
            tm.characterSize = 0.16f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.98f, 0.85f, 0.25f);
        }

        private void Update()
        {
            if (_markerBeacon != null)
            {
                _markerBeacon.Rotate(0f, 75f * Time.deltaTime, 0f);
            }

            if (_cooldownTimer > 0f)
            {
                _cooldownTimer -= Time.deltaTime;
            }

            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (stats == null || stats.IsIncapacitated) return;

            Vector3 delta = stats.transform.position - transform.position;
            delta.y = 0f;
            float distSq = delta.sqrMagnitude;

            if (!_groundSnapped && distSq < 180f * 180f)
            {
                TrySnapToGround();
            }

            if (_cooldownTimer > 0f || distSq > triggerRadius * triggerRadius) return;

            PlayerVehicleInteractor interactor = stats.GetComponent<PlayerVehicleInteractor>();
            KeralaVehicleController vehicle = interactor != null ? interactor.CurrentVehicle : null;
            bool needsService = stats.WantedStars > 0 || stats.Health < stats.MaxHealth || vehicle != null;
            if (!needsService) return;

            ApplyResprayService(stats, vehicle);
        }

        private void ApplyResprayService(PlayerStatsAndWanted stats, KeralaVehicleController vehicle)
        {
            _cooldownTimer = retriggerCooldown;

            int paid = stats.CashInr >= serviceCostInr ? serviceCostInr : 0;
            if (paid > 0)
            {
                stats.AddCash(-paid);
            }

            stats.RestoreFullHealth();
            PoliceManager policeMgr = FindAnyObjectByType<PoliceManager>();
            if (policeMgr != null)
            {
                policeMgr.DespawnAllActivePolice();
            }

            if (vehicle != null)
            {
                DamageableTarget vehDmg = vehicle.GetComponent<DamageableTarget>();
                if (vehDmg != null)
                {
                    vehDmg.RepairFull();
                }
                ResprayVehicle(vehicle);
            }

            GtaHudManager hud = FindAnyObjectByType<GtaHudManager>();
            if (hud != null)
            {
                string subtitle = paid > 0
                    ? $"Wanted Cleared  •  Health Restored  (-₹ {paid})"
                    : "Wanted Cleared  •  On the House!";
                hud.ShowBanner("KOZHIKODE MOTOR WORKS", subtitle, 3.4f);
            }
        }

        private void ResprayVehicle(KeralaVehicleController vehicle)
        {
            _colorIndex = (_colorIndex + 1) % ResprayPalette.Length;
            Color newColor = ResprayPalette[_colorIndex];

            Renderer[] renderers = vehicle.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                string n = r.gameObject.name.ToLowerInvariant();
                if (n.Contains("wheel") || n.Contains("tire") || n.Contains("glass") || n.Contains("beacon") || n.Contains("light"))
                {
                    continue;
                }

                Material[] mats = r.materials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].HasProperty("_BaseColor"))
                    {
                        mats[m].SetColor("_BaseColor", newColor);
                    }
                    else if (mats[m] != null && mats[m].HasProperty("_Color"))
                    {
                        mats[m].color = newColor;
                    }
                }
            }
        }

        private void TrySnapToGround()
        {
            Vector3 origin = new Vector3(transform.position.x, 220f, transform.position.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 400f, ~0, QueryTriggerInteraction.Ignore))
            {
                transform.position = new Vector3(transform.position.x, hit.point.y + 0.02f, transform.position.z);
                _groundSnapped = true;
            }
        }
    }
}
