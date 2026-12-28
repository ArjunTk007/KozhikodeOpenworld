using System.Collections.Generic;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.NPC
{
    /// <summary>
    /// On-foot Kerala Police officer deployed from Police Jeeps during chases.
    /// Chases the player on foot, attempts arrest at 1 star (contributing to the shared bust meter),
    /// and engages with handgun fire at 2+ stars.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(Rigidbody))]
    public class PoliceOfficerAI : MonoBehaviour
    {
        public const int MaxGlobalOfficers = 4;
        private static readonly List<PoliceOfficerAI> ActiveOfficers = new List<PoliceOfficerAI>();
        private static AudioClip _shotClip;
        private static Material _khakiMat;
        private static Material _darkMat;
        private static Material _skinMat;
        private static Material _badgeMat;

        private Transform _target;
        private Rigidbody _rb;
        private DamageableTarget _dmg;
        private Transform _leftLegPivot;
        private Transform _rightLegPivot;
        private Transform _leftArmPivot;
        private Transform _rightArmPivot;

        private float _walkPhase;
        private float _shootTimer;
        private float _knockdownTimer;
        private bool _defeated;
        private readonly RaycastHit[] _groundHits = new RaycastHit[6];

        public bool IsActiveOfficer => !_defeated;
        public static int ActiveCount
        {
            get
            {
                ActiveOfficers.RemoveAll(o => o == null);
                return ActiveOfficers.Count;
            }
        }

        public static PoliceOfficerAI SpawnFromJeep(Vector3 worldPos, Vector3 forward, Transform target)
        {
            if (ActiveCount >= MaxGlobalOfficers) return null;

            GameObject root = new GameObject("Kerala_Police_Officer");
            root.transform.SetPositionAndRotation(worldPos, Quaternion.LookRotation(forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward, Vector3.up));

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.90f, 0f);
            col.height = 1.80f;
            col.radius = 0.28f;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 76f;
            rb.useGravity = false;
            rb.linearDamping = 4.5f;
            rb.angularDamping = 0.2f;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            DamageableTarget dmg = root.AddComponent<DamageableTarget>();
            dmg.Configure(75f, vehicle: false, dropsCash: true);

            PoliceOfficerAI ai = root.AddComponent<PoliceOfficerAI>();
            ai.BuildOfficerVisuals();
            ai._target = target;
            ActiveOfficers.Add(ai);
            return ai;
        }

        public static void DespawnAllOfficers()
        {
            for (int i = ActiveOfficers.Count - 1; i >= 0; i--)
            {
                if (ActiveOfficers[i] != null)
                {
                    Destroy(ActiveOfficers[i].gameObject);
                }
            }
            ActiveOfficers.Clear();
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _dmg = GetComponent<DamageableTarget>();
        }

        private void OnDestroy()
        {
            ActiveOfficers.Remove(this);
        }

        private void Update()
        {
            if (_dmg != null && _dmg.IsDefeated && !_defeated)
            {
                TriggerDowned(Vector3.back * 4f + Vector3.up * 2f);
                return;
            }

            if (_defeated)
            {
                _knockdownTimer += Time.deltaTime;
                if (_knockdownTimer > 7.5f) Destroy(gameObject);
                return;
            }

            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (stats == null || stats.WantedStars <= 0 || stats.transform.position.y < -10f)
            {
                Destroy(gameObject);
                return;
            }

            if (_target == null) _target = stats.transform;

            float dist = Vector3.Distance(transform.position, _target.position);
            if (dist > 95f)
            {
                Destroy(gameObject);
                return;
            }

            bool hasLos = PolicePatrolAI.CheckClearLineOfSight(transform, transform.position + Vector3.up * 1.45f, _target);
            if (hasLos && dist < 38f)
            {
                stats.ResetCooldownFromPoliceSight();
            }

            int stars = stats.WantedStars;
            if (stars == 1 && dist <= 3.8f && hasLos)
            {
                PolicePatrolAI.NotifyOfficerCloseForBust(this);
            }

            if (stars >= 2 && dist <= 26f && hasLos && !stats.IsIncapacitated)
            {
                _shootTimer += Time.deltaTime;
                float interval = stars >= 4 ? 1.15f : stars == 3 ? 1.50f : 1.95f;
                if (_shootTimer >= interval)
                {
                    _shootTimer = 0f;
                    FireAtPlayer(dist, stars);
                }
            }
        }

        private void FixedUpdate()
        {
            if (_defeated || _rb == null || _target == null) return;

            PlayerStatsAndWanted stats = PlayerStatsAndWanted.Instance;
            if (stats == null || stats.WantedStars <= 0 || stats.IsIncapacitated)
            {
                _rb.linearVelocity = Vector3.zero;
                return;
            }

            Vector3 toTarget = _target.position - _rb.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (dist < 0.05f) return;
            Vector3 dir = toTarget / dist;

            int stars = stats.WantedStars;
            float stopRange = stars >= 2 ? 9.5f : 2.1f;

            _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, Quaternion.LookRotation(dir, Vector3.up), Time.fixedDeltaTime * 11f));

            float targetY = SampleGroundY(_rb.position + dir * 0.1f);
            float yVel = Mathf.Clamp((targetY - _rb.position.y) / Time.fixedDeltaTime, -8f, 8f);

            if (dist > stopRange)
            {
                float runSpeed = stars >= 3 ? 5.6f : 4.9f;
                _rb.linearVelocity = new Vector3(dir.x * runSpeed, yVel, dir.z * runSpeed);
                AnimateRunLimbs(Time.fixedDeltaTime);
            }
            else
            {
                _rb.linearVelocity = new Vector3(0f, yVel, 0f);
                ApplyStanceLimbs(stars >= 2);
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_defeated) return;
            KeralaVehicleController veh = collision.collider.GetComponentInParent<KeralaVehicleController>();
            if (veh != null && veh.SpeedKmh >= 10f)
            {
                Vector3 push = (transform.position - veh.transform.position).normalized * Mathf.Clamp(veh.SpeedKmh * 0.25f, 4f, 12f) + Vector3.up * 3.5f;
                TriggerDowned(push);
            }
        }

        private void TriggerDowned(Vector3 impulse)
        {
            if (_defeated) return;
            _defeated = true;
            _knockdownTimer = 0f;
            if (_rb != null)
            {
                _rb.useGravity = true;
                _rb.constraints = RigidbodyConstraints.None;
                _rb.linearDamping = 0.7f;
                _rb.angularDamping = 1.2f;
                _rb.AddForce(impulse, ForceMode.VelocityChange);
                _rb.AddTorque(Random.insideUnitSphere * 7f, ForceMode.VelocityChange);
            }
        }

        private void FireAtPlayer(float dist, int stars)
        {
            if (_shotClip == null)
            {
                const int sr = 22050;
                int len = sr / 6;
                float[] data = new float[len];
                System.Random rng = new System.Random(717);
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)sr;
                    float env = Mathf.Exp(-t * 28f);
                    data[i] = Mathf.Clamp(((float)(rng.NextDouble() * 2 - 1) * 0.78f + Mathf.Sin(2f * Mathf.PI * 195f * t) * 0.38f) * env * 0.7f, -0.9f, 0.9f);
                }
                _shotClip = AudioClip.Create("ProceduralOfficerShot", len, 1, sr, false);
                _shotClip.SetData(data, 0);
            }

            AudioSource.PlayClipAtPoint(_shotClip, transform.position + Vector3.up * 1.45f, 0.58f);

            float hitChance = dist < 11f ? (0.45f + stars * 0.05f) : (0.24f + stars * 0.04f);
            if (Random.value < hitChance && PlayerStatsAndWanted.Instance != null)
            {
                PlayerStatsAndWanted.Instance.ApplyDamage(stars >= 4 ? 9f : 6f);
            }
        }

        private void AnimateRunLimbs(float dt)
        {
            _walkPhase += dt * 11.5f;
            float swing = Mathf.Sin(_walkPhase) * 34f;
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.85f, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(swing * 0.85f, 0f, 0f);
        }

        private void ApplyStanceLimbs(bool aimingGun)
        {
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(-6f, 0f, 0f);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(6f, 0f, 0f);
            if (aimingGun)
            {
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-88f, -6f, 0f);
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-76f, 18f, 0f);
            }
            else
            {
                if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(-62f, 14f, 0f);
                if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(-62f, -14f, 0f);
            }
        }

        private float SampleGroundY(Vector3 pos)
        {
            int hits = Physics.RaycastNonAlloc(new Vector3(pos.x, pos.y + 2.2f, pos.z), Vector3.down, _groundHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = pos.y;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                RaycastHit h = _groundHits[i];
                if (h.collider == null || h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<KeralaVehicleController>() != null) continue;
                if (h.collider.GetComponentInParent<PoliceOfficerAI>() != null) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestY = h.point.y;
                }
            }
            return bestY;
        }

        private void BuildOfficerVisuals()
        {
            EnsureSharedMaterials();

            // Torso (Kerala Police Khaki Shirt)
            MakePart("Torso", PrimitiveType.Cube, transform, new Vector3(0f, 1.12f, 0f), new Vector3(0.42f, 0.56f, 0.24f), _khakiMat);
            // Belt
            MakePart("Belt", PrimitiveType.Cube, transform, new Vector3(0f, 0.86f, 0f), new Vector3(0.44f, 0.08f, 0.26f), _darkMat);
            // Gold chest badge
            MakePart("Badge", PrimitiveType.Cube, transform, new Vector3(-0.10f, 1.24f, 0.125f), new Vector3(0.06f, 0.07f, 0.02f), _badgeMat);
            // Head
            MakePart("Head", PrimitiveType.Sphere, transform, new Vector3(0f, 1.56f, 0f), new Vector3(0.26f, 0.28f, 0.26f), _skinMat);
            // Peaked Police Cap
            MakePart("CapCrown", PrimitiveType.Cylinder, transform, new Vector3(0f, 1.71f, 0f), new Vector3(0.30f, 0.06f, 0.30f), _khakiMat);
            MakePart("CapVisor", PrimitiveType.Cube, transform, new Vector3(0f, 1.66f, 0.12f), new Vector3(0.22f, 0.03f, 0.14f), _darkMat);
            MakePart("CapBadge", PrimitiveType.Cube, transform, new Vector3(0f, 1.72f, 0.145f), new Vector3(0.06f, 0.06f, 0.02f), _badgeMat);

            // Legs
            _leftLegPivot = MakePivot("LeftLegPivot", transform, new Vector3(-0.11f, 0.84f, 0f));
            MakePart("LeftLeg", PrimitiveType.Cube, _leftLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.16f, 0.72f, 0.17f), _khakiMat);
            MakePart("LeftBoot", PrimitiveType.Cube, _leftLegPivot, new Vector3(0f, -0.78f, 0.04f), new Vector3(0.17f, 0.12f, 0.25f), _darkMat);

            _rightLegPivot = MakePivot("RightLegPivot", transform, new Vector3(0.11f, 0.84f, 0f));
            MakePart("RightLeg", PrimitiveType.Cube, _rightLegPivot, new Vector3(0f, -0.38f, 0f), new Vector3(0.16f, 0.72f, 0.17f), _khakiMat);
            MakePart("RightBoot", PrimitiveType.Cube, _rightLegPivot, new Vector3(0f, -0.78f, 0.04f), new Vector3(0.17f, 0.12f, 0.25f), _darkMat);

            // Arms
            _leftArmPivot = MakePivot("LeftArmPivot", transform, new Vector3(-0.28f, 1.36f, 0f));
            MakePart("LeftArm", PrimitiveType.Cube, _leftArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.13f, 0.54f, 0.13f), _khakiMat);
            MakePart("LeftHand", PrimitiveType.Sphere, _leftArmPivot, new Vector3(0f, -0.55f, 0f), new Vector3(0.11f, 0.11f, 0.11f), _skinMat);

            _rightArmPivot = MakePivot("RightArmPivot", transform, new Vector3(0.28f, 1.36f, 0f));
            MakePart("RightArm", PrimitiveType.Cube, _rightArmPivot, new Vector3(0f, -0.26f, 0f), new Vector3(0.13f, 0.54f, 0.13f), _khakiMat);
            MakePart("RightHand", PrimitiveType.Sphere, _rightArmPivot, new Vector3(0f, -0.55f, 0f), new Vector3(0.11f, 0.11f, 0.11f), _skinMat);
        }

        private static Transform MakePivot(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void MakePart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static void EnsureSharedMaterials()
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (_khakiMat == null) _khakiMat = MakeMat(s, "Mat_Police_Khaki", new Color(0.62f, 0.53f, 0.34f));
            if (_darkMat == null) _darkMat = MakeMat(s, "Mat_Police_Dark", new Color(0.14f, 0.11f, 0.09f));
            if (_skinMat == null) _skinMat = MakeMat(s, "Mat_Police_Skin", new Color(0.56f, 0.39f, 0.27f));
            if (_badgeMat == null) _badgeMat = MakeMat(s, "Mat_Police_Badge", new Color(0.95f, 0.78f, 0.22f));
        }

        private static Material MakeMat(Shader s, string name, Color col)
        {
            Material m = new Material(s) { name = name };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
            if (m.HasProperty("_Color")) m.SetColor("_Color", col);
            return m;
        }
    }
}
