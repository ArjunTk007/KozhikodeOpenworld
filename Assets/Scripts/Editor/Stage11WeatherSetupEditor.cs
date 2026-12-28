using System.Collections.Generic;
using KozhikodeOpenWorld.Managers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 11 setup: adds TimeOfDayManager, KeralaWeatherManager, monsoon rain particles,
    /// and wet-road material wiring onto --- MANAGERS --- and --- ENVIRONMENT ---.
    /// </summary>
    public static class Stage11WeatherSetupEditor
    {
        private const string MaterialsFolder = "Assets/Materials";

        [MenuItem("Kozhikode/Stage 11/Setup Kerala Weather & Day-Night Cycle", false, 110)]
        public static void SetupWeatherAndDayNight()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }

            GameObject envRoot = GameObject.Find("--- ENVIRONMENT ---") ?? new GameObject("--- ENVIRONMENT ---");
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");

            ParticleSystem rainPs = CreateOrReplaceRainParticles(envRoot.transform);

            KeralaWeatherManager weather = managers.GetComponent<KeralaWeatherManager>();
            if (weather == null)
            {
                weather = managers.AddComponent<KeralaWeatherManager>();
            }

            TimeOfDayManager tod = managers.GetComponent<TimeOfDayManager>();
            if (tod == null)
            {
                tod = managers.AddComponent<TimeOfDayManager>();
            }

            List<Material> roadMats = new List<Material>();
            Material asphalt = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_KeralaAsphaltRoad.mat");
            Material smPaving = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsFolder}/Mat_SMStreetPaving.mat");
            if (asphalt != null) roadMats.Add(asphalt);
            if (smPaving != null) roadMats.Add(smPaving);

            SerializedObject wSo = new SerializedObject(weather);
            wSo.FindProperty("rainParticles").objectReferenceValue = rainPs;
            if (Camera.main != null)
            {
                wSo.FindProperty("followCamera").objectReferenceValue = Camera.main.transform;
            }

            SerializedProperty matsProp = wSo.FindProperty("roadMaterials");
            matsProp.arraySize = roadMats.Count;
            for (int i = 0; i < roadMats.Count; i++)
            {
                matsProp.GetArrayElementAtIndex(i).objectReferenceValue = roadMats[i];
            }
            wSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(weather);

            Light sun = FindDirectionalLight();
            SerializedObject tSo = new SerializedObject(tod);
            if (sun != null) tSo.FindProperty("sunLight").objectReferenceValue = sun;
            tSo.FindProperty("weatherManager").objectReferenceValue = weather;
            tSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(tod);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = managers;
            Debug.Log("[KozhikodeStage11] Kerala Weather & Day/Night Cycle ready! Press Play (Ctrl+P) and use T (Time) & R (Weather/Rain).");
        }

        private static ParticleSystem CreateOrReplaceRainParticles(Transform envRoot)
        {
            const string rainName = "Monsoon_Rain_Particles";
            Transform old = envRoot.Find(rainName);
            if (old != null)
            {
                Object.DestroyImmediate(old.gameObject);
            }

            GameObject go = new GameObject(rainName);
            go.transform.SetParent(envRoot, false);
            go.transform.rotation = Quaternion.Euler(96f, 0f, 8f); // Slight coastal wind slant.

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.85f;
            main.startSpeed = 24f;
            main.startSize = 0.08f;
            main.startColor = new Color(0.82f, 0.88f, 0.95f, 0.45f);
            main.maxParticles = 900;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 36f, 1f);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 5.5f;
            psr.velocityScale = 0.08f;
            psr.sharedMaterial = GetOrCreateRainMaterial();

            return ps;
        }

        private static Material GetOrCreateRainMaterial()
        {
            string path = $"{MaterialsFolder}/Mat_MonsoonRain.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                         ?? Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", new Color(0.82f, 0.88f, 0.96f, 0.42f));
            mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static Light FindDirectionalLight()
        {
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light l in lights)
            {
                if (l.type == LightType.Directional) return l;
            }
            return null;
        }
    }
}
