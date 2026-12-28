using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KozhikodeOpenWorld.Managers
{
    /// <summary>
    /// 24-hour Kozhikode day/night cycle driving Directional Light sun angle,
    /// Arabian Sea sunset colors, night lighting, and monsoon-aware fog.
    /// Press T in Play Mode to jump through Morning / Noon / Sunset / Night.
    /// </summary>
    public class TimeOfDayManager : MonoBehaviour
    {
        [Header("Clock (0..24 Hours)")]
        [Range(0f, 24f)]
        [SerializeField] private float timeOfDayHours = 10.5f;
        [SerializeField] private float fullDayDurationMinutes = 12f;
        [SerializeField] private bool pauseTime = false;

        [Header("Scene References")]
        [SerializeField] private Light sunLight;
        [SerializeField] private KeralaWeatherManager weatherManager;

        private static readonly float[] QuickTimePresets = { 6.35f, 12.5f, 17.85f, 21.5f };
        private int _presetIndex = 1;
        private Material _skyMat;
        private VolumeProfile _runtimeProfile;
        private Texture3D _density;
        private Material _haze;
        private HazePass _pass;

        private sealed class HazePass : ScriptableRenderPass
        {
            private sealed class Data { public Material material; }
            private readonly Material _material;
            public HazePass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.AfterRenderingSkybox;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (!resources.cameraDepthTexture.IsValid()) return;
                using var builder = graph.AddRasterRenderPass<Data>("Malabar height fog", out var data);
                data.material = _material;
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) =>
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1));
            }
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += AddHaze;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= AddHaze;
        private void AddHaze(ScriptableRenderContext context, Camera cam)
        {
            if (_pass == null || !RenderSettings.fog || cam != Camera.main || cam.orthographic) return;
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        public float TimeOfDayHours => timeOfDayHours;

        public void SetTimeOfDay(float hours)
        {
            timeOfDayHours = Mathf.Repeat(hours, 24f);
            ApplyLighting();
        }

        public void AdvanceHours(float deltaHours)
        {
            timeOfDayHours = Mathf.Repeat(timeOfDayHours + deltaHours, 24f);
            ApplyLighting();
        }

        private void Awake()
        {
            if (weatherManager == null)
            {
                weatherManager = GetComponent<KeralaWeatherManager>();
            }

            if (sunLight == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                foreach (Light l in lights)
                {
                    if (l.type == LightType.Directional)
                    {
                        sunLight = l;
                        break;
                    }
                }
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            EnsureGtaSkybox();
            var shader = Resources.Load<Shader>("MalabarHaze");
            if (shader && shader.isSupported && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset)
            {
                _haze = new Material(shader);
                _pass = new HazePass(_haze);
            }
            EnsurePostProcessingVolume();
            ApplyLighting();
        }

        private void OnDestroy()
        {
            if (_density) Destroy(_density);
            if (_haze) Destroy(_haze);
            if (_skyMat != null) Destroy(_skyMat);
            if (_runtimeProfile != null) Destroy(_runtimeProfile);
        }

        private void EnsureGtaSkybox()
        {
            Shader skyShader = Shader.Find("Kozhikode/GTA Skybox Clouds");
            if (skyShader == null) return;

            _skyMat = new Material(skyShader);
            var field = Resources.Load<TextAsset>("MalabarDensity");
            if (field && SystemInfo.supports3DTextures && SystemInfo.SupportsTextureFormat(TextureFormat.R8))
            {
                _density = new Texture3D(64,64,64,TextureFormat.R8,true)
                {
                    wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear
                };
                _density.SetPixelData(field.bytes,0);
                _density.Apply(true,true);
                _skyMat.SetTexture("_Density",_density);
                _skyMat.SetFloat("_UseVolume",1f);
            }
            RenderSettings.skybox = _skyMat;
        }

        private void EnsurePostProcessingVolume()
        {
            if (Camera.main != null)
            {
                UniversalAdditionalCameraData camData = Camera.main.GetComponent<UniversalAdditionalCameraData>();
                if (camData != null)
                {
                    camData.renderPostProcessing = true;
                }
            }

            // A low-priority global grade lets local volumes override the outdoor look.

            GameObject volGo = new GameObject("Kozhikode_PostProcessingVolume");
            volGo.transform.SetParent(transform, false);
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = -10f;

            _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();

            Tonemapping tonemapping = _runtimeProfile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            Bloom bloom = _runtimeProfile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.13f);
            bloom.scatter.Override(0.52f);

            ColorAdjustments colorAdj = _runtimeProfile.Add<ColorAdjustments>(true);
            colorAdj.contrast.Override(8f);
            colorAdj.saturation.Override(-7f);
            colorAdj.postExposure.Override(.16f);

            vol.sharedProfile = _runtimeProfile;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame)
            {
                _presetIndex = (_presetIndex + 1) % QuickTimePresets.Length;
                timeOfDayHours = QuickTimePresets[_presetIndex];
            }

            if (!pauseTime && fullDayDurationMinutes > 0.01f)
            {
                float hoursPerSecond = 24f / (fullDayDurationMinutes * 60f);
                timeOfDayHours = (timeOfDayHours + Time.deltaTime * hoursPerSecond) % 24f;
            }

            ApplyLighting();
        }

        public string GetFormattedTime()
        {
            int totalMinutes = Mathf.FloorToInt(timeOfDayHours * 60f) % (24 * 60);
            int hour24 = totalMinutes / 60;
            int min = totalMinutes % 60;
            string ampm = hour24 >= 12 ? "PM" : "AM";
            int hour12 = hour24 % 12;
            if (hour12 == 0) hour12 = 12;
            return $"{hour12:00}:{min:00} {ampm}";
        }

        private void ApplyLighting()
        {
            float clouds = weatherManager ? Mathf.Clamp01(weatherManager.Cloudiness) : 0f;
            float pitch = (timeOfDayHours - 6f) * 15f;
            float elevation = Mathf.Sin(pitch * Mathf.Deg2Rad);
            // Diffuse light persists before sunrise and after sunset.
            float daylight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.19f, .26f, elevation));
            float highSun = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .63f, elevation));
            float warm = daylight * (1 - highSun) * (1 - clouds);
            float mist = Mathf.Exp(-Mathf.Pow((timeOfDayHours - 6.45f) / 1.48f, 2f));
            Color sunTint = Color.Lerp(new Color(1f,.68f,.42f), new Color(1f,.95f,.855f), highSun);
            float direct = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.02f,.19f,elevation))
                * Mathf.Lerp(.86f, 1.65f, Mathf.Sqrt(Mathf.Max(0, elevation))) * Mathf.Lerp(1f,.19f,clouds);
            if (sunLight)
            {
                sunLight.transform.rotation = Quaternion.Euler(pitch, -95f, 0f);
                sunLight.color = Color.Lerp(sunTint, new Color(.88f,.93f,1f), clouds);
                sunLight.intensity = direct;
                sunLight.shadowStrength = Mathf.Lerp(.93f,.30f,clouds) * Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.12f,elevation));
                sunLight.shadows = elevation > 0 ? LightShadows.Soft : LightShadows.None;
            }

            Color sky = Color.Lerp(new Color(.21f,.265f,.36f),new Color(.56f,.675f,.82f),daylight);
            Color bounce = Color.Lerp(new Color(.18f,.205f,.27f),new Color(.59f,.59f,.57f),daylight);
            Color ground = Color.Lerp(new Color(.105f,.12f,.15f),new Color(.39f,.36f,.315f),daylight);
            RenderSettings.ambientSkyColor = Color.Lerp(sky,new Color(.59f,.65f,.695f),clouds*daylight);
            bounce = Color.Lerp(bounce,new Color(.73f,.565f,.44f),warm*.72f);
            RenderSettings.ambientEquatorColor = Color.Lerp(bounce,new Color(.51f,.55f,.57f),clouds*daylight);
            RenderSettings.ambientGroundColor = Color.Lerp(ground,new Color(.32f,.335f,.34f),clouds*daylight);

            Color zenith = Color.Lerp(new Color(.32f,.41f,.56f),new Color(.155f,.415f,.69f),highSun);
            Color rim = Color.Lerp(new Color(1f,.64f,.38f),new Color(.79f,.85f,.89f),highSun);
            zenith = Color.Lerp(zenith,new Color(.365f,.435f,.51f),clouds);
            rim = Color.Lerp(rim,new Color(.63f,.69f,.72f),clouds);
            Color horizon = Color.Lerp(new Color(.135f,.17f,.235f),rim,daylight);
            if (_skyMat)
            {
                _skyMat.SetColor("_SkyTopColor", Color.Lerp(new Color(.045f,.075f,.145f),zenith,daylight));
                _skyMat.SetColor("_SkyHorizonColor", horizon);
                _skyMat.SetColor("_GroundColor", RenderSettings.ambientGroundColor);
                _skyMat.SetVector("_SunDir", sunLight ? -sunLight.transform.forward : Vector3.up);
                _skyMat.SetColor("_SunColor", sunTint);
                _skyMat.SetFloat("_SunIntensity", (1-clouds) * daylight);
                Color lit = Color.Lerp(new Color(1f,.785f,.62f),new Color(1f,.99f,.965f),highSun);
                Color shade = Color.Lerp(new Color(.535f,.48f,.51f),new Color(.625f,.69f,.76f),highSun);
                _skyMat.SetColor("_CloudLitColor",Color.Lerp(new Color(.17f,.2f,.26f),Color.Lerp(lit,new Color(.71f,.75f,.77f),clouds),daylight));
                _skyMat.SetColor("_CloudShadowColor",Color.Lerp(new Color(.085f,.11f,.17f),Color.Lerp(shade,new Color(.375f,.43f,.49f),clouds),daylight));
                _skyMat.SetFloat("_Cloudiness",Mathf.Lerp(.32f,1f,clouds));
                _skyMat.SetFloat("_CloudTime",Time.time);
                _skyMat.SetFloat("_NightAmount",Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.035f, -.2f, elevation)) * (1 - clouds));
            }
            Camera view = Camera.main;
            RenderSettings.fog = !view || view.transform.position.y >= -10f;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = horizon;
            float density = Mathf.Lerp(.00135f,.0047f,clouds) + mist*.0021f;
            // Retain long-range fog for the horizon, transparent geometry and fallback cameras.
            RenderSettings.fogDensity = _haze ? density * .68f : density * 1.2f;
            if (_haze)
            {
                _haze.SetVector("_Mist", new Vector4(density, Mathf.Lerp(.018f,.065f,mist),0,0));
                _haze.SetVector("_LightDir", sunLight ? -sunLight.transform.forward : Vector3.up);
                _haze.SetVector("_Air", horizon.linear);
                _haze.SetVector("_Glow", sunTint.linear * daylight * (1-clouds));
            }
        }
    }
}
