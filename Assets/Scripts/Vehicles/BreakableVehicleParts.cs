using System;
using System.Collections.Generic;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Vehicles
{
    public enum BreakablePartKind
    {
        Headlight = 0,
        Taillight = 1,
        Indicator = 2,
        Mirror = 3,
        Panel = 4,
        Tire = 5,
        Glass = 6
    }

    public enum ImpactSide
    {
        None = 0,
        Front = 1,
        Rear = 2,
        Left = 3,
        Right = 4
    }

    /// <summary>
    /// GTA-style modular breakable vehicle parts handler.
    /// Supports gunshots/melee on specific part hitboxes, directional crash breakage,
    /// flying detached debris (cowls/fenders/mirrors), shattering headlights/taillights/indicators,
    /// and poppable tires that drop onto spinning rims with grip loss and asphalt sparks.
    /// </summary>
    public class BreakableVehicleParts : MonoBehaviour
    {
        [Serializable]
        public class BreakablePart
        {
            public string partName = "Headlight";
            public BreakablePartKind kind = BreakablePartKind.Headlight;
            public GameObject targetObject;
            public Collider hitCollider;
            [Min(1f)] public float maxHealth = 24f;
            public ImpactSide crashSide = ImpactSide.Front;
            [Min(2f)] public float crashBreakSpeed = 10.5f;
            public bool spawnDetachedDebris;
            [Tooltip("WheelCollider index in KeralaVehicleController (0 = front, 1 = rear) when Kind == Tire.")]
            public int wheelIndex = -1;

            [HideInInspector] public float currentHealth;
            [HideInInspector] public bool isBroken;
            [HideInInspector] public float baseWheelRadius;
            [HideInInspector] public float baseForwardStiffness;
            [HideInInspector] public float baseSidewaysStiffness;
        }

        [Header("Breakable Parts")]
        [SerializeField] private List<BreakablePart> parts = new List<BreakablePart>();

        [Header("GTA Tire Blowout Tuning")]
        [SerializeField, Range(0.15f, 0.9f)] private float flatTireForwardGripScale = 0.62f;
        [SerializeField, Range(0.10f, 0.8f)] private float flatTireSidewaysGripScale = 0.36f;
        [SerializeField, Min(0f)] private float flatTireRadiusDrop = 0.042f;
        [SerializeField, Min(0f)] private float flatTirePullTorque = 18f;

        private KeralaVehicleController _vehicle;
        private KeralaVehiclePolish _polish;
        private Rigidbody _rb;
        private ParticleSystem _rimSparkPs;
        private readonly List<int> _poppedWheelIndices = new List<int>();

        private static AudioClip _glassShatterClip;
        private static AudioClip _panelSnapClip;
        private static AudioClip _tirePopClip;

        public IReadOnlyList<BreakablePart> Parts => parts;

        private void Awake()
        {
            _vehicle = GetComponent<KeralaVehicleController>();
            _polish = GetComponent<KeralaVehiclePolish>();
            _rb = GetComponent<Rigidbody>();

            BindHitboxes();
        }

        private void Start()
        {
            InitializeParts();
        }

        private void BindHitboxes()
        {
            for (int i = 0; i < parts.Count; i++)
            {
                BreakablePart p = parts[i];
                if (p != null && p.hitCollider != null)
                {
                    BreakablePartHitbox hb = p.hitCollider.GetComponent<BreakablePartHitbox>();
                    if (hb == null) hb = p.hitCollider.gameObject.AddComponent<BreakablePartHitbox>();
                    hb.Bind(this, i);
                }
            }
        }

        private void FixedUpdate()
        {
            if (_poppedWheelIndices.Count == 0 || _vehicle == null || _rb == null || _rb.isKinematic) return;

            float speedKmh = _vehicle.SpeedKmh;
            if (speedKmh < 6f) return;

            // Slight flat-tire pull/wobble & rim spark emissions when rolling on a blown tire.
            float wobble = Mathf.Sin(Time.fixedTime * 18f) * 0.45f + 0.55f;
            float sideSign = (_poppedWheelIndices[0] == 0) ? -1f : 1f;
            _rb.AddTorque(transform.up * (sideSign * flatTirePullTorque * wobble * Mathf.Clamp01(speedKmh / 45f)));

            UpdateRimSparks(speedKmh);
        }

        public void SetParts(List<BreakablePart> newParts)
        {
            parts = newParts ?? new List<BreakablePart>();
            InitializeParts();
        }

        public void InitializeParts()
        {
            for (int i = 0; i < parts.Count; i++)
            {
                BreakablePart p = parts[i];
                if (p == null) continue;
                p.currentHealth = p.maxHealth;
                p.isBroken = false;

                if (p.hitCollider != null)
                {
                    BreakablePartHitbox hb = p.hitCollider.GetComponent<BreakablePartHitbox>();
                    if (hb == null) hb = p.hitCollider.gameObject.AddComponent<BreakablePartHitbox>();
                    hb.Bind(this, i);
                }

                if (p.kind == BreakablePartKind.Tire && _vehicle != null &&
                    p.wheelIndex >= 0 && p.wheelIndex < _vehicle.Wheels.Count)
                {
                    WheelCollider wc = _vehicle.Wheels[p.wheelIndex].collider;
                    if (wc != null)
                    {
                        p.baseWheelRadius = wc.radius;
                        p.baseForwardStiffness = wc.forwardFriction.stiffness;
                        p.baseSidewaysStiffness = wc.sidewaysFriction.stiffness;
                    }
                }
            }
        }

        public void DamagePart(int index, float amount, Vector3 hitPoint, Vector3 hitDir)
        {
            if (index < 0 || index >= parts.Count || amount <= 0f) return;
            BreakablePart p = parts[index];
            if (p == null || p.isBroken) return;

            p.currentHealth -= amount;
            if (p.currentHealth <= 0f)
            {
                BreakPart(p, hitPoint, hitDir);
            }
            else if (p.kind == BreakablePartKind.Headlight || p.kind == BreakablePartKind.Taillight
                  || p.kind == BreakablePartKind.Indicator || p.kind == BreakablePartKind.Glass)
            {
                // Even a grazing shot shatters glass/plastic lenses immediately in GTA style.
                BreakPart(p, hitPoint, hitDir);
            }
        }

        public void NotifyCollision(Collision collision, float impactSpeed)
        {
            if (collision == null || impactSpeed < 8.5f || parts.Count == 0) return;

            Vector3 contactWorld = collision.contactCount > 0 ? collision.GetContact(0).point : collision.transform.position;
            Vector3 normalWorld = collision.contactCount > 0 ? collision.GetContact(0).normal : -transform.forward;

            Vector3 localPt = transform.InverseTransformPoint(contactWorld);
            Vector3 localNormal = transform.InverseTransformDirection(normalWorld);
            Vector3 hitDir = collision.relativeVelocity.sqrMagnitude > 0.1f ? collision.relativeVelocity.normalized : -transform.forward;

            bool hitFront = localPt.z > 0.34f || localNormal.z < -0.45f;
            bool hitRear = localPt.z < -0.34f || localNormal.z > 0.45f;
            bool hitLeft = localPt.x < -0.14f || localNormal.x > 0.55f;
            bool hitRight = localPt.x > 0.14f || localNormal.x < -0.55f;

            for (int i = 0; i < parts.Count; i++)
            {
                BreakablePart p = parts[i];
                if (p == null || p.isBroken || p.crashSide == ImpactSide.None) continue;
                if (impactSpeed < p.crashBreakSpeed) continue;

                bool matches = (p.crashSide == ImpactSide.Front && hitFront)
                            || (p.crashSide == ImpactSide.Rear && hitRear)
                            || (p.crashSide == ImpactSide.Left && hitLeft)
                            || (p.crashSide == ImpactSide.Right && hitRight);

                if (matches)
                {
                    BreakPart(p, contactWorld, hitDir);
                }
            }
        }

        public void RepairAllParts()
        {
            _poppedWheelIndices.Clear();
            if (_rimSparkPs != null)
            {
                var em = _rimSparkPs.emission;
                em.enabled = false;
                _rimSparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            for (int i = 0; i < parts.Count; i++)
            {
                BreakablePart p = parts[i];
                if (p == null) continue;
                p.isBroken = false;
                p.currentHealth = p.maxHealth;

                if (p.targetObject != null) p.targetObject.SetActive(true);
                if (p.hitCollider != null) p.hitCollider.enabled = true;

                if (p.kind == BreakablePartKind.Tire && _vehicle != null &&
                    p.wheelIndex >= 0 && p.wheelIndex < _vehicle.Wheels.Count)
                {
                    WheelCollider wc = _vehicle.Wheels[p.wheelIndex].collider;
                    if (wc != null && p.baseWheelRadius > 0.05f)
                    {
                        wc.radius = p.baseWheelRadius;
                        WheelFrictionCurve fwd = wc.forwardFriction;
                        fwd.stiffness = p.baseForwardStiffness;
                        wc.forwardFriction = fwd;

                        WheelFrictionCurve side = wc.sidewaysFriction;
                        side.stiffness = p.baseSidewaysStiffness;
                        wc.sidewaysFriction = side;
                    }
                    _vehicle.SetWheelTireDamaged(p.wheelIndex, 1f);
                }
            }

            _polish?.RestoreBrokenLights();
        }

        private void BreakPart(BreakablePart p, Vector3 hitPoint, Vector3 hitDir)
        {
            p.isBroken = true;
            p.currentHealth = 0f;

            if (p.hitCollider != null)
            {
                p.hitCollider.enabled = false;
            }

            if (p.spawnDetachedDebris && p.targetObject != null)
            {
                SpawnDetachedDebris(p.targetObject, hitDir);
            }

            if (p.targetObject != null)
            {
                p.targetObject.SetActive(false);
            }

            Vector3 fxPos = p.targetObject != null ? p.targetObject.transform.position : hitPoint;

            switch (p.kind)
            {
                case BreakablePartKind.Headlight:
                    SpawnShatterBurst(fxPos, new Color(0.92f, 0.96f, 1.0f, 0.95f), 14);
                    PlayClip(_glassShatterClip ?? (_glassShatterClip = BuildGlassShatterClip()), fxPos, 0.72f);
                    SyncLightBreakState();
                    break;

                case BreakablePartKind.Taillight:
                    SpawnShatterBurst(fxPos, new Color(0.98f, 0.16f, 0.12f, 0.95f), 12);
                    PlayClip(_glassShatterClip ?? (_glassShatterClip = BuildGlassShatterClip()), fxPos, 0.68f);
                    SyncLightBreakState();
                    break;

                case BreakablePartKind.Indicator:
                    SpawnShatterBurst(fxPos, new Color(1.0f, 0.55f, 0.08f, 0.95f), 9);
                    PlayClip(_glassShatterClip ?? (_glassShatterClip = BuildGlassShatterClip()), fxPos, 0.52f);
                    break;

                case BreakablePartKind.Glass:
                    SpawnShatterBurst(fxPos, new Color(0.82f, 0.91f, 0.97f, 0.90f), 16);
                    PlayClip(_glassShatterClip ?? (_glassShatterClip = BuildGlassShatterClip()), fxPos, 0.72f);
                    break;

                case BreakablePartKind.Mirror:
                case BreakablePartKind.Panel:
                    SpawnShatterBurst(fxPos, new Color(0.20f, 0.20f, 0.22f, 0.85f), 8);
                    PlayClip(_panelSnapClip ?? (_panelSnapClip = BuildPanelSnapClip()), fxPos, 0.70f);
                    break;

                case BreakablePartKind.Tire:
                    ApplyFlatTirePhysics(p);
                    SpawnShatterBurst(fxPos, new Color(0.14f, 0.14f, 0.15f, 0.9f), 16);
                    PlayClip(_tirePopClip ?? (_tirePopClip = BuildTirePopClip()), fxPos, 0.85f);
                    break;
            }
        }

        private void SyncLightBreakState()
        {
            if (_polish == null) return;

            if (TryCheckAllBroken(BreakablePartKind.Headlight, out bool allHeadsBroken))
            {
                _polish.SetHeadlightBroken(allHeadsBroken);
            }

            if (TryCheckAllBroken(BreakablePartKind.Taillight, out bool allTailsBroken))
            {
                _polish.SetTaillightBroken(allTailsBroken);
            }
        }

        private bool TryCheckAllBroken(BreakablePartKind kind, out bool allBroken)
        {
            bool anyFound = false;
            allBroken = true;
            for (int i = 0; i < parts.Count; i++)
            {
                BreakablePart p = parts[i];
                if (p == null || p.kind != kind) continue;
                anyFound = true;
                if (!p.isBroken)
                {
                    allBroken = false;
                    break;
                }
            }
            return anyFound;
        }

        private void ApplyFlatTirePhysics(BreakablePart p)
        {
            if (_vehicle == null || p.wheelIndex < 0 || p.wheelIndex >= _vehicle.Wheels.Count) return;
            WheelCollider wc = _vehicle.Wheels[p.wheelIndex].collider;
            if (wc == null) return;

            if (p.baseWheelRadius <= 0.05f) p.baseWheelRadius = wc.radius;
            if (p.baseForwardStiffness <= 0.05f) p.baseForwardStiffness = wc.forwardFriction.stiffness;
            if (p.baseSidewaysStiffness <= 0.05f) p.baseSidewaysStiffness = wc.sidewaysFriction.stiffness;

            wc.radius = Mathf.Max(0.11f, p.baseWheelRadius - flatTireRadiusDrop);

            WheelFrictionCurve fwd = wc.forwardFriction;
            fwd.stiffness = p.baseForwardStiffness * flatTireForwardGripScale;
            wc.forwardFriction = fwd;

            _vehicle.SetWheelTireDamaged(p.wheelIndex, flatTireSidewaysGripScale);

            if (!_poppedWheelIndices.Contains(p.wheelIndex))
            {
                _poppedWheelIndices.Add(p.wheelIndex);
            }
            EnsureRimSparks();
        }

        private void EnsureRimSparks()
        {
            if (_rimSparkPs != null) return;

            GameObject go = new GameObject("RimSparkPS");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.08f, -0.55f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.35f, 1f), new Color(1f, 0.45f, 0.10f, 1f));
            main.gravityModifier = 0.9f;
            main.maxParticles = 64;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = 24f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.06f;

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = VehicleDamageVfx.GetSharedFireMaterial();
            rend.renderMode = ParticleSystemRenderMode.Billboard;

            go.SetActive(true);
            _rimSparkPs = ps;
        }

        private void UpdateRimSparks(float speedKmh)
        {
            if (_rimSparkPs == null || _vehicle == null) return;

            int idx = _poppedWheelIndices[0];
            if (idx >= 0 && idx < _vehicle.Wheels.Count && _vehicle.Wheels[idx].collider != null)
            {
                WheelCollider wc = _vehicle.Wheels[idx].collider;
                Vector3 wp = wc.transform.position - wc.transform.up * wc.radius;
                _rimSparkPs.transform.position = wp;
                _rimSparkPs.transform.rotation = Quaternion.LookRotation(-transform.forward + Vector3.up * 0.25f);
            }

            var em = _rimSparkPs.emission;
            bool emit = speedKmh > 12f;
            em.enabled = emit;
            if (emit)
            {
                em.rateOverTime = Mathf.Lerp(10f, 38f, Mathf.Clamp01((speedKmh - 12f) / 55f));
                if (!_rimSparkPs.isPlaying) _rimSparkPs.Play();
            }
            else if (_rimSparkPs.isEmitting)
            {
                _rimSparkPs.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static void SpawnDetachedDebris(GameObject source, Vector3 hitDir)
        {
            GameObject debris = Instantiate(source, source.transform.position, source.transform.rotation);
            debris.name = source.name + "_Debris";
            debris.transform.localScale = source.transform.lossyScale;

            foreach (BreakablePartHitbox hb in debris.GetComponentsInChildren<BreakablePartHitbox>(true))
            {
                Destroy(hb);
            }
            foreach (Collider c in debris.GetComponentsInChildren<Collider>(true))
            {
                Destroy(c);
            }

            BoxCollider bc = debris.AddComponent<BoxCollider>();
            if (debris.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                bc.center = mf.sharedMesh.bounds.center;
                Vector3 sz = mf.sharedMesh.bounds.size;
                bc.size = new Vector3(
                    Mathf.Clamp(sz.x, 0.08f, 0.8f),
                    Mathf.Clamp(sz.y, 0.08f, 0.8f),
                    Mathf.Clamp(sz.z, 0.08f, 0.9f));
            }
            else
            {
                bc.size = new Vector3(0.22f, 0.22f, 0.32f);
            }

            Rigidbody drb = debris.AddComponent<Rigidbody>();
            drb.mass = 3.5f;
            Vector3 launch = (hitDir.sqrMagnitude > 0.01f ? hitDir.normalized : Vector3.up) * 3.8f
                           + Vector3.up * 3.4f
                           + UnityEngine.Random.insideUnitSphere * 1.6f;
            drb.AddForce(launch, ForceMode.VelocityChange);
            drb.AddTorque(UnityEngine.Random.insideUnitSphere * 11f, ForceMode.VelocityChange);

            Destroy(debris, 8.5f);
        }

        private static void SpawnShatterBurst(Vector3 worldPos, Color tint, int count)
        {
            GameObject go = new GameObject("PartShatterBurst");
            go.SetActive(false);
            go.transform.position = worldPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.065f);
            main.startColor = tint;
            main.gravityModifier = 1.15f;
            main.maxParticles = count + 4;

            var em = ps.emission;
            em.enabled = true;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.07f;

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = VehicleDamageVfx.GetSharedSmokeMaterial();
            rend.renderMode = ParticleSystemRenderMode.Billboard;

            go.SetActive(true);
            ps.Play();
            Destroy(go, 1.4f);
        }

        private static void PlayClip(AudioClip clip, Vector3 pos, float volume)
        {
            if (clip != null)
            {
                AudioSource.PlayClipAtPoint(clip, pos, volume);
            }
        }

        private static AudioClip BuildGlassShatterClip()
        {
            const int sr = 22050;
            int samples = sr / 3;
            float[] data = new float[samples];
            System.Random rng = new System.Random(3031);
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 16f);
                float tinkle = Mathf.Sin(2f * Mathf.PI * 2450f * t) * 0.35f
                             + Mathf.Sin(2f * Mathf.PI * 3680f * t) * 0.25f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.72f;
                data[i] = Mathf.Clamp((tinkle + noise) * env * 0.85f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("ProceduralGlassShatter", samples, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip BuildPanelSnapClip()
        {
            const int sr = 22050;
            int samples = sr / 4;
            float[] data = new float[samples];
            System.Random rng = new System.Random(4041);
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 22f);
                float clang = Mathf.Sin(2f * Mathf.PI * 310f * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.30f;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f;
                data[i] = Mathf.Clamp((clang + noise) * env * 0.82f, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("ProceduralPanelSnap", samples, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip BuildTirePopClip()
        {
            const int sr = 22050;
            int samples = Mathf.RoundToInt(sr * 0.45f);
            float[] data = new float[samples];
            System.Random rng = new System.Random(5051);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sr;
                float popEnv = Mathf.Exp(-t * 36f);
                float hissEnv = Mathf.Exp(-t * 7.5f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, white, 0.42f);
                float bang = Mathf.Sin(2f * Mathf.PI * 95f * t) * popEnv * 0.8f;
                float hiss = (white * 0.6f + lp * 0.4f) * hissEnv * 0.55f;
                data[i] = Mathf.Clamp(bang + hiss, -0.9f, 0.9f);
            }
            AudioClip c = AudioClip.Create("ProceduralTireBlowout", samples, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }
    }

    /// <summary>
    /// Child hitbox collider forwarding bullet/melee hits to BreakableVehicleParts.
    /// </summary>
    public class BreakablePartHitbox : MonoBehaviour
    {
        [SerializeField] private BreakableVehicleParts owner;
        [SerializeField] private int partIndex = -1;

        public void Bind(BreakableVehicleParts partsOwner, int index)
        {
            owner = partsOwner;
            partIndex = index;
        }

        public void ApplyHit(float damage, Vector3 hitPoint, Vector3 hitDir)
        {
            if (owner != null && partIndex >= 0)
            {
                owner.DamagePart(partIndex, damage, hitPoint, hitDir);
            }
        }
    }
}
