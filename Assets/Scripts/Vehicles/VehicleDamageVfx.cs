using KozhikodeOpenWorld.World;
using UnityEngine;

namespace KozhikodeOpenWorld.Vehicles
{
    /// <summary>
    /// GTA San Andreas style engine damage VFX and fire-warning system.
    /// Automatically mounts smoke and fire emitters on the vehicle's engine side
    /// (front hood for cars/SUVs/jeeps/buses, rear bay for auto-rickshaws, center block for bikes),
    /// while exposing every offset, threshold, and custom material/texture in the Inspector.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleDamageVfx : MonoBehaviour
    {
        [Header("Engine Placement (Editable)")]
        [Tooltip("Optional custom engine transform. Leave empty to auto-detect or use Engine Local Offset.")]
        [SerializeField] private Transform engineAnchor;
        [Tooltip("Auto-detect front/rear/center engine position from vehicle type and BoxCollider.")]
        [SerializeField] private bool autoDetectEngineSide = true;
        [Tooltip("Manual local offset from the vehicle root (used when Auto Detect is off, or added as fine-tune offset).")]
        [SerializeField] private Vector3 engineLocalOffset = Vector3.zero;
        [SerializeField, Min(0.2f)] private float vfxScaleMultiplier = 1f;

        [Header("GTA Damage Thresholds")]
        [Tooltip("HP fraction below which light gray smoke begins rising from the engine.")]
        [SerializeField, Range(0.1f, 0.95f)] private float lightSmokeHealthRatio = 0.60f;
        [Tooltip("HP fraction below which thick black engine smoke begins.")]
        [SerializeField, Range(0.05f, 0.8f)] private float heavySmokeHealthRatio = 0.35f;

        [Header("Smoke & Fire Visuals (Editable / Optional Custom Assets)")]
        [SerializeField] private Material customSmokeMaterial;
        [SerializeField] private Texture2D customSmokeTexture;
        [SerializeField] private Material customFireMaterial;
        [SerializeField] private Texture2D customFireTexture;
        [SerializeField] private Color lightSmokeColor = new Color(0.84f, 0.86f, 0.88f, 0.42f);
        [SerializeField] private Color heavySmokeColor = new Color(0.16f, 0.16f, 0.18f, 0.72f);
        [SerializeField] private Color fireStartColor = new Color(1.0f, 0.78f, 0.22f, 0.92f);
        [SerializeField] private Color fireEndColor = new Color(1.0f, 0.24f, 0.04f, 0.85f);
        [SerializeField, Min(1f)] private float lightSmokeRate = 11f;
        [SerializeField, Min(1f)] private float heavySmokeRate = 24f;
        [SerializeField, Min(1f)] private float fireEmissionRate = 30f;
        [SerializeField, Min(0f)] private float fireLightBaseIntensity = 9.5f;
        [SerializeField, Min(1f)] private float fireLightRange = 11f;

        [Header("Wreck Smolder")]
        [SerializeField, Min(0f)] private float postExplosionSmolderSeconds = 9f;

        private static Texture2D _sharedPuffTex;
        private static Material _sharedSmokeMat;
        private static Material _sharedFireMat;
        private static AudioClip _sharedFireLoopClip;

        private Transform _vfxRoot;
        private ParticleSystem _smokePs;
        private ParticleSystem _firePs;
        private ParticleSystem _explosionPs;
        private Light _fireLight;
        private AudioSource _fireAudio;
        private DamageableTarget _target;

        private float _smolderUntil = -1f;
        private float _lastHealthNorm = 1f;
        private bool _lastBurning;
        private bool _lastDefeated;
        private float _computedScale = 1f;

        private void Awake()
        {
            _target = GetComponent<DamageableTarget>();
            BuildVfxHierarchy();
            ApplyState(1f, false, false);
        }

        private void Update()
        {
            if (_fireLight != null && _fireLight.enabled)
            {
                float flicker = 0.78f + 0.36f * Mathf.PerlinNoise(Time.time * 17f, transform.position.x);
                _fireLight.intensity = fireLightBaseIntensity * flicker * _computedScale;
            }

            if (_lastDefeated && _smolderUntil > 0f && Time.time > _smolderUntil)
            {
                _smolderUntil = -1f;
                if (_smokePs != null)
                {
                    var em = _smokePs.emission;
                    em.enabled = false;
                }
            }
        }

        public void UpdateDamageState(float healthNormalized, bool isBurning, bool isDefeated)
        {
            _lastHealthNorm = Mathf.Clamp01(healthNormalized);
            _lastBurning = isBurning;
            _lastDefeated = isDefeated;
            ApplyState(_lastHealthNorm, _lastBurning, _lastDefeated);
        }

        public void PlayExplosionBurst()
        {
            EnsureBuilt();
            if (_explosionPs != null)
            {
                var em = _explosionPs.emission;
                em.enabled = true;
                _explosionPs.Play(true);
            }
            _smolderUntil = postExplosionSmolderSeconds > 0f ? Time.time + postExplosionSmolderSeconds : -1f;
            ApplyState(0f, false, true);
        }

        private void EnsureBuilt()
        {
            if (_vfxRoot == null)
            {
                BuildVfxHierarchy();
            }
        }

        private void ApplyState(float healthNorm, bool isBurning, bool isDefeated)
        {
            EnsureBuilt();

            if (isDefeated)
            {
                SetFireActive(false);
                bool smolder = _smolderUntil > Time.time;
                SetSmokeState(smolder, heavySmokeColor * new Color(1f, 1f, 1f, 0.55f), lightSmokeRate * 0.8f, 1.15f);
                return;
            }

            if (isBurning)
            {
                SetFireActive(true);
                SetSmokeState(true, heavySmokeColor, heavySmokeRate * 1.25f, 1.25f);
                return;
            }

            SetFireActive(false);

            if (healthNorm < heavySmokeHealthRatio)
            {
                float t = Mathf.InverseLerp(heavySmokeHealthRatio, 0f, healthNorm);
                Color c = Color.Lerp(lightSmokeColor, heavySmokeColor, 0.55f + t * 0.45f);
                float rate = Mathf.Lerp(lightSmokeRate * 1.35f, heavySmokeRate, t);
                SetSmokeState(true, c, rate, Mathf.Lerp(0.95f, 1.18f, t));
            }
            else if (healthNorm < lightSmokeHealthRatio)
            {
                float t = Mathf.InverseLerp(lightSmokeHealthRatio, heavySmokeHealthRatio, healthNorm);
                Color c = Color.Lerp(lightSmokeColor * new Color(1f, 1f, 1f, 0.55f), lightSmokeColor, t);
                float rate = Mathf.Lerp(lightSmokeRate * 0.55f, lightSmokeRate, t);
                SetSmokeState(true, c, rate, Mathf.Lerp(0.65f, 0.9f, t));
            }
            else
            {
                SetSmokeState(false, lightSmokeColor, 0f, 1f);
            }
        }

        private void SetSmokeState(bool active, Color color, float rate, float sizeScale)
        {
            if (_smokePs == null) return;

            var main = _smokePs.main;
            main.startColor = color;
            main.startSize = new ParticleSystem.MinMaxCurve(0.42f * _computedScale * sizeScale, 0.78f * _computedScale * sizeScale);

            var em = _smokePs.emission;
            em.enabled = active;
            em.rateOverTime = rate;

            if (active && !_smokePs.isPlaying)
            {
                _smokePs.Play();
            }
            else if (!active && _smokePs.isEmitting)
            {
                _smokePs.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private void SetFireActive(bool active)
        {
            if (_firePs != null)
            {
                var em = _firePs.emission;
                em.enabled = active;
                em.rateOverTime = fireEmissionRate;
                if (active && !_firePs.isPlaying)
                {
                    _firePs.Play();
                }
                else if (!active && _firePs.isPlaying)
                {
                    _firePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            if (_fireLight != null)
            {
                _fireLight.enabled = active;
            }

            if (_fireAudio != null)
            {
                if (active && !_fireAudio.isPlaying)
                {
                    _fireAudio.Play();
                }
                else if (!active && _fireAudio.isPlaying)
                {
                    _fireAudio.Stop();
                }
            }
        }

        private void BuildVfxHierarchy()
        {
            Vector3 localPos = ComputeEngineLocalPosition(out float sizeFactor);
            _computedScale = Mathf.Clamp(sizeFactor * vfxScaleMultiplier, 0.45f, 1.55f);

            if (engineAnchor != null)
            {
                _vfxRoot = engineAnchor;
            }
            else
            {
                GameObject rootGo = new GameObject("EngineDamageVFX");
                rootGo.transform.SetParent(transform, false);
                rootGo.transform.localPosition = localPos;
                _vfxRoot = rootGo.transform;
            }

            Material smokeMat = ResolveSmokeMaterial();
            Material fireMat = ResolveFireMaterial();

            _smokePs = CreateSmokeSystem(_vfxRoot, smokeMat);
            _firePs = CreateFireSystem(_vfxRoot, fireMat);
            _explosionPs = CreateExplosionSystem(_vfxRoot, fireMat);

            GameObject lightGo = new GameObject("EngineFireLight");
            lightGo.transform.SetParent(_vfxRoot, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            _fireLight = lightGo.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.color = new Color(1.0f, 0.48f, 0.12f);
            _fireLight.range = fireLightRange;
            _fireLight.intensity = fireLightBaseIntensity;
            _fireLight.enabled = false;

            EnsureFireAudio(_vfxRoot);
        }

        private Vector3 ComputeEngineLocalPosition(out float sizeFactor)
        {
            BoxCollider box = GetComponent<BoxCollider>();
            KeralaVehicleController veh = GetComponent<KeralaVehicleController>();
            bool isBike = veh != null && veh.IsMotorcycle;
            string vehName = veh != null ? veh.VehicleName.ToLowerInvariant() : gameObject.name.ToLowerInvariant();
            bool isRearEngine = vehName.Contains("auto") || vehName.Contains("rickshaw");

            if (box == null)
            {
                sizeFactor = isBike ? 0.65f : 1f;
                Vector3 fallback = isBike ? new Vector3(0f, 0.55f, 0.05f)
                                 : isRearEngine ? new Vector3(0f, 0.68f, -1.0f)
                                 : new Vector3(0f, 0.92f, 1.35f);
                return autoDetectEngineSide ? fallback + engineLocalOffset : engineLocalOffset;
            }

            Vector3 c = box.center;
            Vector3 s = box.size;
            sizeFactor = Mathf.Clamp(s.x * 0.58f, 0.55f, 1.45f);

            if (!autoDetectEngineSide)
            {
                return engineLocalOffset;
            }

            if (isBike)
            {
                // Motorcycle engine block right beneath the tank between wheels.
                return new Vector3(c.x, Mathf.Min(c.y, 0.58f), c.z + 0.05f) + engineLocalOffset;
            }

            if (isRearEngine)
            {
                // Kerala Auto-Rickshaw rear engine bay.
                float rearZ = c.z - s.z * 0.5f + Mathf.Min(0.26f, s.z * 0.12f);
                return new Vector3(c.x, Mathf.Min(c.y - s.y * 0.22f, 0.66f), rearZ) + engineLocalOffset;
            }

            if (vehName.Contains("bus") || s.y > 1.8f)
            {
                // Front-engine KSRTC Bus: lower front radiator grille / bumper hood.
                float busFrontZ = c.z + s.z * 0.5f - 0.35f;
                return new Vector3(c.x, 1.15f, busFrontZ) + engineLocalOffset;
            }

            // Front-engine cars, SUVs, and Police Jeeps: center of the front hood.
            float frontZ = c.z + s.z * 0.5f - Mathf.Min(0.62f, s.z * 0.16f);
            float hoodY = Mathf.Min(c.y + s.y * 0.04f, 1.05f);
            return new Vector3(c.x, hoodY, frontZ) + engineLocalOffset;
        }

        private ParticleSystem CreateSmokeSystem(Transform parent, Material mat)
        {
            GameObject go = new GameObject("EngineSmokePS");
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.3f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f * _computedScale, 0.8f * _computedScale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.18f;
            main.maxParticles = 160;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = lightSmokeRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.24f * _computedScale;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.45f),
                new Keyframe(0.45f, 1.05f),
                new Keyframe(1f, 1.75f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.75f, 0.75f, 0.75f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.16f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sortMode = ParticleSystemSortMode.Distance;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.SetActive(true);
            return ps;
        }

        private ParticleSystem CreateFireSystem(Transform parent, Material mat)
        {
            GameObject go = new GameObject("EngineFirePS");
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.56f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f * _computedScale, 0.85f * _computedScale);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(fireStartColor, fireEndColor);
            main.gravityModifier = -0.35f;
            main.maxParticles = 120;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = fireEmissionRate;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f * _computedScale;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0f, 0.65f),
                new Keyframe(0.35f, 1.05f),
                new Keyframe(1f, 0.15f));
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.92f, 0.55f), 0f),
                    new GradientColorKey(new Color(1f, 0.42f, 0.08f), 0.5f),
                    new GradientColorKey(new Color(0.55f, 0.08f, 0.02f), 1f)
                },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.SetActive(true);
            return ps;
        }

        private ParticleSystem CreateExplosionSystem(Transform parent, Material mat)
        {
            GameObject go = new GameObject("EngineExplosionPS");
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 9.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.1f * _computedScale, 2.4f * _computedScale);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.35f, 1f), new Color(1f, 0.32f, 0.06f, 0.95f));
            main.gravityModifier = 0.25f;
            main.maxParticles = 60;

            var em = ps.emission;
            em.enabled = false;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 36) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f * _computedScale;

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.65f), 0f),
                    new GradientColorKey(new Color(1f, 0.38f, 0.05f), 0.4f),
                    new GradientColorKey(new Color(0.25f, 0.08f, 0.04f), 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.35f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = mat;
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            go.SetActive(true);
            return ps;
        }

        private void EnsureFireAudio(Transform parent)
        {
            if (_sharedFireLoopClip == null)
            {
                const int sr = 22050;
                int samples = sr * 2;
                float[] data = new float[samples];
                System.Random rng = new System.Random(737);
                float lp = 0f;
                for (int i = 0; i < samples; i++)
                {
                    float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                    lp = Mathf.Lerp(lp, white, 0.14f);
                    float crackle = rng.NextDouble() > 0.996 ? white * 0.7f : 0f;
                    data[i] = Mathf.Clamp((lp * 0.55f + crackle) * 0.75f, -0.9f, 0.9f);
                }
                _sharedFireLoopClip = AudioClip.Create("ProceduralEngineFire", samples, 1, sr, false);
                _sharedFireLoopClip.SetData(data, 0);
            }

            _fireAudio = parent.gameObject.AddComponent<AudioSource>();
            _fireAudio.clip = _sharedFireLoopClip;
            _fireAudio.loop = true;
            _fireAudio.playOnAwake = false;
            _fireAudio.spatialBlend = 1f;
            _fireAudio.minDistance = 4f;
            _fireAudio.maxDistance = 36f;
            _fireAudio.volume = 0.65f;
        }

        public static Material GetSharedSmokeMaterial()
        {
            if (_sharedSmokeMat == null)
            {
                _sharedSmokeMat = CreateUrpParticleMaterial(GetSharedPuffTexture(), additive: false);
            }
            return _sharedSmokeMat;
        }

        public static Material GetSharedFireMaterial()
        {
            if (_sharedFireMat == null)
            {
                _sharedFireMat = CreateUrpParticleMaterial(GetSharedPuffTexture(), additive: true);
            }
            return _sharedFireMat;
        }

        private Material ResolveSmokeMaterial()
        {
            if (customSmokeMaterial != null) return customSmokeMaterial;
            if (customSmokeTexture != null)
            {
                return CreateUrpParticleMaterial(customSmokeTexture, additive: false);
            }
            return GetSharedSmokeMaterial();
        }

        private Material ResolveFireMaterial()
        {
            if (customFireMaterial != null) return customFireMaterial;
            if (customFireTexture != null)
            {
                return CreateUrpParticleMaterial(customFireTexture, additive: true);
            }
            if (_sharedFireMat == null)
            {
                _sharedFireMat = CreateUrpParticleMaterial(GetSharedPuffTexture(), additive: true);
            }
            return _sharedFireMat;
        }

        public static Material CreateUrpParticleMaterial(Texture2D tex, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Particles/Standard Unlit")
                         ?? Shader.Find("Sprites/Default");

            Material mat = new Material(shader);
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", additive ? new Color(1.45f, 0.95f, 0.55f, 1f) : Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);

            // Configure URP Transparent Alpha (smoke) or Additive (fire).
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = additive ? 3100 : 3000;
            return mat;
        }

        private static Texture2D GetSharedPuffTexture()
        {
            if (_sharedPuffTex != null) return _sharedPuffTex;

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "ProceduralPuffParticle"
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f) / size * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    float radial = Mathf.Clamp01(1f - dist);
                    float noise = Mathf.PerlinNoise(nx * 2.2f + 5.1f, ny * 2.2f + 3.7f);
                    float alpha = Mathf.Pow(radial, 1.55f) * Mathf.Lerp(0.62f, 1.15f, noise);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: false);
            _sharedPuffTex = tex;
            return _sharedPuffTex;
        }
    }
}
