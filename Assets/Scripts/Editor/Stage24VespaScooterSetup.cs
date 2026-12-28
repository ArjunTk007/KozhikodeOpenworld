using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Builds and spawns the drivable 2-Stroke Vespa PX Scooter prefab from
    /// Assets/Art/Vehicles/Kozhikode_Vespa_Scooter.fbx with:
    /// - Steering fork pivot (handlebars + fender + headlight turn with steering)
    /// - Separable wheels (Tire_F/R + Rim_F/R) for GTA tire-popping onto spinning rims
    /// - Modular breakable parts (Headlight, Taillight, 4 Indicators, SideCowls, FrontFender, Tires)
    /// - 2-Stroke Vespa physics, 4-speed RPM range, audio profile, and bluish-white exhaust smoke.
    /// </summary>
    public static class Stage24VespaScooterSetup
    {
        private const string VespaFbxPath = "Assets/Art/Vehicles/Kozhikode_Vespa_Scooter.fbx";
        private const string VespaAudioFolder = "Assets/Art/Vehicles/vespa";
        private const string VespaPrefabPath = "Assets/Prefabs/Vehicles/Kozhikode_Vespa_Scooter.prefab";

        [MenuItem("Kozhikode/Stage 24/Apply Real 2-Stroke RPM, Gears & Audio (Keep Prefab)", false, 241)]
        public static void WireVespaAudioOnly()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(VespaPrefabPath);
            if (prefabRoot == null)
            {
                EditorUtility.DisplayDialog("Vespa Prefab Missing", $"Could not open {VespaPrefabPath}. Run Build & Spawn first.", "OK");
                return;
            }

            KeralaVehicleController ctrl = prefabRoot.GetComponent<KeralaVehicleController>();
            if (ctrl != null)
            {
                SerializedObject ctrlSo = new SerializedObject(ctrl);
                ApplyRealTwoStrokeDrivetrain(ctrlSo);
                ctrlSo.ApplyModifiedPropertiesWithoutUndo();
            }

            KeralaVehiclePolish polish = prefabRoot.GetComponent<KeralaVehiclePolish>();
            if (polish != null)
            {
                SerializedObject polSo = new SerializedObject(polish);
                polSo.FindProperty("audioProfile").enumValueIndex = (int)VehicleAudioProfile.TwoStrokeScooter;
                int wired = ApplyVespaAudioClips(polSo);
                polSo.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[Stage24Vespa] Applied real 2-stroke PX 150 RPM/gear curve and wired {wired}/6 audio clips.");
            }
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, VespaPrefabPath);
            PrefabUtility.UnloadPrefabContents(prefabRoot);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Kozhikode/Stage 24/Build & Spawn 2-Stroke Vespa Scooter", false, 240)]
        public static void BuildAndSpawnVespa()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ModelImporter mi = AssetImporter.GetAtPath(VespaFbxPath) as ModelImporter;
            if (mi != null && !mi.preserveHierarchy)
            {
                mi.preserveHierarchy = true;
                mi.SaveAndReimport();
            }
            AssetDatabase.ImportAsset(VespaFbxPath, ImportAssetOptions.ForceUpdate);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(VespaFbxPath);
            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog(
                    "Vespa FBX Missing",
                    $"Could not find {VespaFbxPath}. Run BlenderSource/build_vespa_scooter.py in Blender first.",
                    "OK");
                return;
            }

            GameObject prefabAsset = BuildVespaPrefab(modelAsset);
            if (prefabAsset == null) return;

            // Remove any previous Vespa test instance near player before spawning the updated prefab.
            foreach (KeralaVehicleController existing in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (existing != null && existing.VehicleName.Contains("Vespa"))
                {
                    Object.DestroyImmediate(existing.gameObject);
                }
            }

            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            Vector3 spawnPos = player != null
                ? player.transform.position + player.transform.right * 2.8f + player.transform.forward * 2.4f
                : new Vector3(7205f, 15f, 5200f);
            Quaternion spawnRot = player != null
                ? Quaternion.LookRotation(player.transform.forward, Vector3.up)
                : Quaternion.identity;

            if (Physics.Raycast(new Vector3(spawnPos.x, 150f, spawnPos.z), Vector3.down, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos.y = hit.point.y + 0.08f;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.transform.SetPositionAndRotation(spawnPos, spawnRot);
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Stage24Vespa] Built Kozhikode_Vespa_Scooter.prefab and spawned it near the player!");
        }

        public static GameObject BuildVespaPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(VespaPrefabPath) ?? "Assets/Prefabs/Vehicles");

            GameObject root = new GameObject("Kozhikode_Vespa_Scooter");

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 185f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 0.42f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider bodyCol = root.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 0.54f, -0.02f);
            bodyCol.size = new Vector3(0.46f, 0.72f, 1.50f);

            GameObject leanPivot = new GameObject("LeanPivot");
            leanPivot.transform.SetParent(root.transform, false);

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(leanPivot.transform, false);

            CleanAndUpgradeUrpMaterials(visuals);
            AlignVespaVisuals(visuals);
            FitBodyBoxCollider(bodyCol, visuals.transform);

            // Rider seat anchor: centered on forward-shifted Vespa saddle so hands reach grips & feet rest on floorboard.
            GameObject seatAnchor = new GameObject("RiderSeatAnchor");
            seatAnchor.transform.SetParent(leanPivot.transform, false);
            seatAnchor.transform.localPosition = new Vector3(0f, 0.24f, -0.17f);

            GameObject wheelsRoot = new GameObject("Wheels");
            wheelsRoot.transform.SetParent(root.transform, false);

            SetupWheel(visuals.transform, leanPivot.transform, wheelsRoot.transform,
                "Wheel_Front", "Wheel_F", "Tire_F",
                new Vector3(0f, 0.217f, 0.583f), isFront: true,
                out WheelCollider frontWc, out Transform frontVisPivot, out GameObject frontTireGo);

            SetupWheel(visuals.transform, leanPivot.transform, wheelsRoot.transform,
                "Wheel_Rear", "Wheel_R", "Tire_R",
                new Vector3(0f, 0.22f, -0.58f), isFront: false,
                out WheelCollider rearWc, out Transform rearVisPivot, out GameObject rearTireGo);

            Transform steeringFork = FindDeepChild(visuals.transform, "Steering_Fork");
            Transform steeringForkPivotTarget = null;
            if (steeringFork != null)
            {
                // Wrap Blender's Steering_Fork in a Unity-space pivot whose local Y matches the raked headtube axis,
                // so KeralaVehicleController's local Y steering rotates handlebars, headlight & fender cleanly left/right.
                Vector3 headtubeAxis = (steeringFork.position - frontVisPivot.position).normalized;
                if (headtubeAxis.y < 0.35f) headtubeAxis = Vector3.up;
                Vector3 fwdProj = Vector3.ProjectOnPlane(Vector3.forward, headtubeAxis).normalized;

                GameObject forkPivotGo = new GameObject("Steering_Fork_Pivot");
                forkPivotGo.transform.SetParent(leanPivot.transform, false);
                forkPivotGo.transform.position = steeringFork.position;
                forkPivotGo.transform.rotation = Quaternion.LookRotation(fwdProj, headtubeAxis);
                steeringFork.SetParent(forkPivotGo.transform, true);
                steeringForkPivotTarget = forkPivotGo.transform;
            }
            Transform headlightGlass = FindDeepChild(leanPivot.transform, "Headlight_Glass");
            Transform taillightLens = FindDeepChild(leanPivot.transform, "Taillight_Lens");
            Transform exhaustPipe = FindDeepChild(leanPivot.transform, "Exhaust_Pipe");

            // Headlight SpotLight inside Headlight_Glass (turns off automatically if headlight is broken!).
            Light headlightSpot = null;
            if (headlightGlass != null)
            {
                GameObject beamGo = new GameObject("HeadlightBeam");
                beamGo.transform.SetParent(headlightGlass, false);
                beamGo.transform.position = headlightGlass.position + Vector3.forward * 0.06f;
                beamGo.transform.rotation = Quaternion.Euler(7f, 0f, 0f);
                headlightSpot = beamGo.AddComponent<Light>();
                headlightSpot.type = LightType.Spot;
                headlightSpot.range = 28f;
                headlightSpot.spotAngle = 58f;
                headlightSpot.intensity = 18f;
                headlightSpot.color = new Color(1f, 0.94f, 0.78f);
                headlightSpot.shadows = LightShadows.None;
            }

            // Exhaust anchor at the rear tip of the 2-stroke expansion pipe.
            GameObject exhaustAnchor = new GameObject("ExhaustAnchor");
            exhaustAnchor.transform.SetParent(leanPivot.transform, false);
            if (exhaustPipe != null && exhaustPipe.TryGetComponent(out Renderer exRend))
            {
                Bounds eb = exRend.bounds;
                exhaustAnchor.transform.position = new Vector3(eb.center.x, eb.min.y + 0.02f, eb.min.z - 0.02f);
            }
            else
            {
                exhaustAnchor.transform.localPosition = new Vector3(0.11f, 0.14f, -0.83f);
            }

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 0.98f, 0f);

            GameObject exitLeft = new GameObject("ExitPointLeft");
            exitLeft.transform.SetParent(root.transform, false);
            exitLeft.transform.localPosition = new Vector3(-0.92f, 0.10f, 0f);

            GameObject exitRight = new GameObject("ExitPointRight");
            exitRight.transform.SetParent(root.transform, false);
            exitRight.transform.localPosition = new Vector3(0.92f, 0.10f, 0f);

            // Wire KeralaVehicleController (2-Stroke Vespa PX 150)
            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject ctrlSo = new SerializedObject(ctrl);
            ctrlSo.FindProperty("vehicleName").stringValue = "Vespa PX 150 (2-Stroke)";
            ctrlSo.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            ctrlSo.FindProperty("exitPointLeft").objectReferenceValue = exitLeft.transform;
            ctrlSo.FindProperty("exitPointRight").objectReferenceValue = exitRight.transform;

            ApplyRealTwoStrokeDrivetrain(ctrlSo);

            ctrlSo.FindProperty("steerResponseSpeed").floatValue = 6.2f;
            ctrlSo.FindProperty("isMotorcycle").boolValue = true;
            ctrlSo.FindProperty("riderSeatAnchor").objectReferenceValue = seatAnchor.transform;
            ctrlSo.FindProperty("leanVisualPivot").objectReferenceValue = leanPivot.transform;
            ctrlSo.FindProperty("steeringForkPivot").objectReferenceValue = steeringForkPivotTarget;
            ctrlSo.FindProperty("maxLeanAngle").floatValue = 34f;
            ctrlSo.FindProperty("leanSpeed").floatValue = 5.2f;
            ctrlSo.FindProperty("leanFullSpeedKmh").floatValue = 38f;
            ctrlSo.FindProperty("overrideMassKg").floatValue = 185f;
            ctrlSo.FindProperty("defaultVehicleMaxHealth").floatValue = 380f;

            SerializedProperty wheelsProp = ctrlSo.FindProperty("wheels");
            wheelsProp.arraySize = 2;

            SerializedProperty w0 = wheelsProp.GetArrayElementAtIndex(0);
            w0.FindPropertyRelative("collider").objectReferenceValue = frontWc;
            w0.FindPropertyRelative("visualTransform").objectReferenceValue = frontVisPivot;
            w0.FindPropertyRelative("steerable").boolValue = true;
            w0.FindPropertyRelative("motorized").boolValue = false;
            w0.FindPropertyRelative("handbrake").boolValue = false;

            SerializedProperty w1 = wheelsProp.GetArrayElementAtIndex(1);
            w1.FindPropertyRelative("collider").objectReferenceValue = rearWc;
            w1.FindPropertyRelative("visualTransform").objectReferenceValue = rearVisPivot;
            w1.FindPropertyRelative("steerable").boolValue = false;
            w1.FindPropertyRelative("motorized").boolValue = true;
            w1.FindPropertyRelative("handbrake").boolValue = true;
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            // DamageableTarget + VehicleDamageVfx
            DamageableTarget dmg = root.AddComponent<DamageableTarget>();
            SerializedObject dmgSo = new SerializedObject(dmg);
            dmgSo.FindProperty("maxHealth").floatValue = 380f;
            dmgSo.FindProperty("isVehicle").boolValue = true;
            dmgSo.FindProperty("dropCashOnDefeat").boolValue = false;
            dmgSo.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<VehicleDamageVfx>();

            // KeralaVehiclePolish (2-Stroke Scooter audio + bluish-white smoke + lights)
            KeralaVehiclePolish polish = root.AddComponent<KeralaVehiclePolish>();
            SerializedObject polSo = new SerializedObject(polish);
            polSo.FindProperty("audioProfile").enumValueIndex = (int)VehicleAudioProfile.TwoStrokeScooter;
            polSo.FindProperty("autoDetectAudioProfile").boolValue = true;
            if (headlightSpot != null) polSo.FindProperty("headlightBeam").objectReferenceValue = headlightSpot;
            if (headlightGlass != null && headlightGlass.TryGetComponent(out Renderer hlRend))
            {
                SerializedProperty hlArr = polSo.FindProperty("headlightRenderers");
                hlArr.arraySize = 1;
                hlArr.GetArrayElementAtIndex(0).objectReferenceValue = hlRend;
            }
            if (taillightLens != null && taillightLens.TryGetComponent(out Renderer tlRend))
            {
                SerializedProperty tlArr = polSo.FindProperty("taillightRenderers");
                tlArr.arraySize = 1;
                tlArr.GetArrayElementAtIndex(0).objectReferenceValue = tlRend;
            }
            polSo.FindProperty("exhaustAnchor").objectReferenceValue = exhaustAnchor.transform;
            polSo.FindProperty("exhaustSizeScale").floatValue = 0.85f;
            polSo.FindProperty("idleExhaustRate").floatValue = 7f;
            polSo.FindProperty("throttleExhaustRate").floatValue = 26f;
            int audioWired = ApplyVespaAudioClips(polSo);
            polSo.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Stage24Vespa] Wired {audioWired}/6 custom Vespa audio clips from {VespaAudioFolder}.");

            // BreakableVehicleParts (GTA-style breakable headlight, taillight, indicators, cowls, fender, tires)
            BreakableVehicleParts breakable = root.AddComponent<BreakableVehicleParts>();
            SetupBreakableParts(breakable, leanPivot.transform, frontTireGo, rearTireGo);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, VespaPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void ApplyRealTwoStrokeDrivetrain(SerializedObject ctrlSo)
        {
            // Real-world Vespa PX 150 (150cc 2-stroke, 4-speed manual grip shift):
            // 1st: 0-23 km/h, 2nd: 23-45 km/h, 3rd: 45-68 km/h, 4th: 68-92 km/h.
            ctrlSo.FindProperty("motorTorque").floatValue = 460f;
            ctrlSo.FindProperty("brakeTorque").floatValue = 2400f;
            ctrlSo.FindProperty("maxSteerAngle").floatValue = 34f;
            ctrlSo.FindProperty("highSpeedSteerAngle").floatValue = 13f;
            ctrlSo.FindProperty("maxSpeedKmh").floatValue = 92f;
            ctrlSo.FindProperty("downforce").floatValue = 22f;
            ctrlSo.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.32f, 0f);

            ctrlSo.FindProperty("lowGearTorqueBoost").floatValue = 1.32f;
            ctrlSo.FindProperty("topSpeedTorqueScale").floatValue = 0.30f;
            ctrlSo.FindProperty("powerCurveExponent").floatValue = 1.65f;
            ctrlSo.FindProperty("aeroDragMultiplier").floatValue = 0.90f;
            ctrlSo.FindProperty("gearShiftDuration").floatValue = 0.19f;
            ctrlSo.FindProperty("driveInertia").floatValue = 1.45f;
            ctrlSo.FindProperty("rpmResponseScale").floatValue = 1.42f;
            ctrlSo.FindProperty("topGearShiftRatio").floatValue = 0.74f;
            ctrlSo.FindProperty("upshiftRpmDropFloor").floatValue = 0.50f;

            ctrlSo.FindProperty("idleRpm").floatValue = 1250f;
            ctrlSo.FindProperty("redlineRpm").floatValue = 7200f;
            ctrlSo.FindProperty("gaugeMaxRpm").floatValue = 8500f;
            ctrlSo.FindProperty("forwardGearCount").intValue = 4;
        }

        private static int ApplyVespaAudioClips(SerializedObject polSo)
        {
            var bindings = new (string propName, string fileName)[]
            {
                ("customEngineStartClip", "vespa_start.wav"),
                ("customEngineIdleClip",  "vespa_idle.wav"),
                ("customEngineLowClip",   "vespa_low.wav"),
                ("customEngineHighClip",  "vespa_high.wav"),
                ("customHornClip",        "vespa_horn.wav"),
                ("customSkidClip",        "vespa_skid.wav"),
            };

            int count = 0;
            foreach (var (propName, fileName) in bindings)
            {
                string path = $"{VespaAudioFolder}/{fileName}";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null)
                {
                    Debug.LogWarning($"[Stage24Vespa] Missing audio clip at {path}");
                    continue;
                }
                polSo.FindProperty(propName).objectReferenceValue = clip;
                count++;
            }

            // Balanced levels after normalizing quiet idle/horn/skid WAVs.
            polSo.FindProperty("playEngineStartupOnEnter").boolValue = true;
            polSo.FindProperty("startupFlareSeconds").floatValue = 0.75f;
            polSo.FindProperty("startupVolumeScale").floatValue = 1.05f;
            polSo.FindProperty("minIdleEngineVolume").floatValue = 0.58f;
            polSo.FindProperty("engineVolumeScale").floatValue = 1.0f;
            polSo.FindProperty("hornVolumeScale").floatValue = 1.0f;
            polSo.FindProperty("skidVolumeScale").floatValue = 1.05f;
            return count;
        }

        private static void SetupBreakableParts(BreakableVehicleParts breakable, Transform visuals, GameObject frontTireGo, GameObject rearTireGo)
        {
            SerializedObject so = new SerializedObject(breakable);
            SerializedProperty partsProp = so.FindProperty("parts");
            var specs = new List<(string name, BreakablePartKind kind, GameObject target, float hp, ImpactSide side, float crashSpd, bool debris, int wheelIdx, Vector3 colSize, float sphereR)>
            {
                ("Headlight", BreakablePartKind.Headlight, FindDeepChild(visuals, "Headlight_Glass")?.gameObject, 18f, ImpactSide.Front, 10.0f, false, -1, Vector3.zero, 0.085f),
                ("Taillight", BreakablePartKind.Taillight, FindDeepChild(visuals, "Taillight_Lens")?.gameObject, 18f, ImpactSide.Rear, 9.5f, false, -1, Vector3.zero, 0.075f),
                ("Indicator_FL", BreakablePartKind.Indicator, FindDeepChild(visuals, "Indicator_FL")?.gameObject, 14f, ImpactSide.Front, 9.5f, false, -1, Vector3.zero, 0.06f),
                ("Indicator_FR", BreakablePartKind.Indicator, FindDeepChild(visuals, "Indicator_FR")?.gameObject, 14f, ImpactSide.Front, 9.5f, false, -1, Vector3.zero, 0.06f),
                ("Indicator_RL", BreakablePartKind.Indicator, FindDeepChild(visuals, "Indicator_RL")?.gameObject, 14f, ImpactSide.Rear, 9.5f, false, -1, Vector3.zero, 0.06f),
                ("Indicator_RR", BreakablePartKind.Indicator, FindDeepChild(visuals, "Indicator_RR")?.gameObject, 14f, ImpactSide.Rear, 9.5f, false, -1, Vector3.zero, 0.06f),
                ("Front_Fender", BreakablePartKind.Panel, FindDeepChild(visuals, "Front_Fender")?.gameObject, 65f, ImpactSide.Front, 15.5f, true, -1, new Vector3(0.24f, 0.16f, 0.36f), 0f),
                ("SideCowl_L", BreakablePartKind.Panel, FindDeepChild(visuals, "SideCowl_L")?.gameObject, 55f, ImpactSide.Left, 13.0f, true, -1, new Vector3(0.12f, 0.32f, 0.52f), 0f),
                ("SideCowl_R", BreakablePartKind.Panel, FindDeepChild(visuals, "SideCowl_R")?.gameObject, 55f, ImpactSide.Right, 13.0f, true, -1, new Vector3(0.12f, 0.32f, 0.52f), 0f),
                // Tire SphereColliders use radius 0.155m (< 0.22m wheel radius) so they stay 6.5cm clear of the road while catching shots cleanly.
                ("Tire_F", BreakablePartKind.Tire, frontTireGo, 36f, ImpactSide.None, 99f, false, 0, Vector3.zero, 0.155f),
                ("Tire_R", BreakablePartKind.Tire, rearTireGo, 36f, ImpactSide.None, 99f, false, 1, Vector3.zero, 0.155f),
            };

            var valid = new List<(string name, BreakablePartKind kind, GameObject target, Collider col, float hp, ImpactSide side, float crashSpd, bool debris, int wheelIdx)>();
            foreach (var s in specs)
            {
                if (s.target == null) continue;
                Collider col = AttachHitCollider(s.target, s.colSize, s.sphereR);
                valid.Add((s.name, s.kind, s.target, col, s.hp, s.side, s.crashSpd, s.debris, s.wheelIdx));
            }

            partsProp.arraySize = valid.Count;
            for (int i = 0; i < valid.Count; i++)
            {
                var v = valid[i];
                SerializedProperty elem = partsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("partName").stringValue = v.name;
                elem.FindPropertyRelative("kind").enumValueIndex = (int)v.kind;
                elem.FindPropertyRelative("targetObject").objectReferenceValue = v.target;
                elem.FindPropertyRelative("hitCollider").objectReferenceValue = v.col;
                elem.FindPropertyRelative("maxHealth").floatValue = v.hp;
                elem.FindPropertyRelative("crashSide").enumValueIndex = (int)v.side;
                elem.FindPropertyRelative("crashBreakSpeed").floatValue = v.crashSpd;
                elem.FindPropertyRelative("spawnDetachedDebris").boolValue = v.debris;
                elem.FindPropertyRelative("wheelIndex").intValue = v.wheelIdx;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Collider AttachHitCollider(GameObject target, Vector3 boxSize, float sphereRadius)
        {
            if (sphereRadius > 0.01f)
            {
                SphereCollider sc = target.GetComponent<SphereCollider>();
                if (sc == null) sc = target.AddComponent<SphereCollider>();
                if (target.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    sc.center = mf.sharedMesh.bounds.center;
                }
                sc.radius = sphereRadius;
                return sc;
            }

            BoxCollider bc = target.GetComponent<BoxCollider>();
            if (bc == null) bc = target.AddComponent<BoxCollider>();
            if (target.TryGetComponent(out MeshFilter mf2) && mf2.sharedMesh != null)
            {
                bc.center = mf2.sharedMesh.bounds.center;
                Vector3 sz = mf2.sharedMesh.bounds.size;
                bc.size = new Vector3(
                    Mathf.Max(0.06f, Mathf.Min(sz.x, boxSize.x > 0f ? boxSize.x : sz.x)),
                    Mathf.Max(0.06f, Mathf.Min(sz.y, boxSize.y > 0f ? boxSize.y : sz.y)),
                    Mathf.Max(0.06f, Mathf.Min(sz.z, boxSize.z > 0f ? boxSize.z : sz.z)));
            }
            else if (boxSize.sqrMagnitude > 0.001f)
            {
                bc.size = boxSize;
            }
            return bc;
        }

        private static void SetupWheel(
            Transform visuals,
            Transform leanPivot,
            Transform wheelsRoot,
            string wheelColName,
            string wheelNodeName,
            string tireMeshName,
            Vector3 fallbackPos,
            bool isFront,
            out WheelCollider wheelCollider,
            out Transform wheelVisualPivot,
            out GameObject tireGo)
        {
            Transform wheelNode = FindDeepChild(visuals, wheelNodeName);
            Transform tireNode = FindDeepChild(visuals, tireMeshName);
            tireGo = tireNode != null ? tireNode.gameObject : null;

            Vector3 wheelPos = fallbackPos;
            float wheelRadius = 0.22f;

            if (tireNode != null && tireNode.TryGetComponent(out Renderer tr))
            {
                wheelPos = tr.bounds.center;
                wheelRadius = Mathf.Clamp(tr.bounds.extents.y, 0.18f, 0.30f);
            }
            else if (wheelNode != null)
            {
                wheelPos = wheelNode.position;
            }

            GameObject pivotGo = new GameObject(wheelColName + "_VisualPivot");
            pivotGo.transform.SetParent(leanPivot, false);
            pivotGo.transform.position = wheelPos;
            pivotGo.transform.rotation = Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;

            if (wheelNode != null)
            {
                // Reparent Wheel_F / Wheel_R (containing Tire_X and Rim_X) to pivotGo so WheelCollider steers & spins both cleanly.
                wheelNode.SetParent(pivotGo.transform, true);
            }
            wheelVisualPivot = pivotGo.transform;

            GameObject wcGo = new GameObject(wheelColName);
            wcGo.transform.SetParent(wheelsRoot, false);
            wcGo.transform.localPosition = wheelPos;

            wheelCollider = wcGo.AddComponent<WheelCollider>();
            wheelCollider.mass = 16f;
            wheelCollider.radius = wheelRadius;
            wheelCollider.wheelDampingRate = 0.06f;
            wheelCollider.suspensionDistance = 0.15f;
            wheelCollider.forceAppPointDistance = 0.06f;

            JointSpring js = wheelCollider.suspensionSpring;
            js.spring = isFront ? 16000f : 18000f;
            js.damper = isFront ? 2400f : 2600f;
            js.targetPosition = 0.45f;
            wheelCollider.suspensionSpring = js;
        }

        private static void AlignVespaVisuals(GameObject visuals)
        {
            Transform tf = FindDeepChild(visuals.transform, "Tire_F");
            Transform tr = FindDeepChild(visuals.transform, "Tire_R");
            Transform hl = FindDeepChild(visuals.transform, "Headlight_Glass");
            Transform tl = FindDeepChild(visuals.transform, "Taillight_Lens");

            // Guard: if the FBX ever arrives standing vertically (e.g. preserveHierarchy reset), lay it flat right-side up first.
            if (tf != null && tr != null && Mathf.Abs(tf.position.y - tr.position.y) > 0.25f)
            {
                bool frontIsHigher = tf.position.y > tr.position.y;
                float pitch = frontIsHigher ? 90f : -90f;
                visuals.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            // Ensure Headlight faces +Z and Taillight faces -Z in Unity.
            if (hl != null && tl != null)
            {
                Vector3 delta = hl.position - tl.position;
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.z))
                {
                    float yaw = delta.x > 0f ? -90f : 90f;
                    visuals.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * visuals.transform.localRotation;
                }
                else if (delta.z < 0f)
                {
                    visuals.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * visuals.transform.localRotation;
                }
            }

            // Snap tires cleanly onto Y = 0 and center X = 0.
            float minY = float.MaxValue;
            float centerX = 0f;
            if (tf != null && tr != null && tf.TryGetComponent(out Renderer rF) && tr.TryGetComponent(out Renderer rR))
            {
                minY = Mathf.Min(rF.bounds.min.y, rR.bounds.min.y);
                centerX = (rF.bounds.center.x + rR.bounds.center.x) * 0.5f;
            }
            else
            {
                Renderer[] renderers = visuals.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) return;
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                minY = b.min.y;
                centerX = b.center.x;
            }

            visuals.transform.position += new Vector3(-centerX, -minY, 0f);
        }

        private static void FitBodyBoxCollider(BoxCollider bodyCol, Transform visualsRoot)
        {
            string[] bodyParts =
            {
                "Chassis_MainFrame", "Chassis_Legshield", "Seat_Main",
                "SideCowl_L", "SideCowl_R", "Front_Fender",
                "Headlight_Bezel", "Taillight_Lens", "Rear_PlateFrame"
            };

            bool hasBounds = false;
            Bounds combined = default;
            foreach (string name in bodyParts)
            {
                Transform t = FindDeepChild(visualsRoot, name);
                if (t == null || !t.TryGetComponent(out Renderer r)) continue;
                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds) return;

            // Keep bottom of BoxCollider cleared above the road so WheelCollider suspension drives cleanly.
            float minY = Mathf.Max(0.16f, combined.min.y);
            float maxY = Mathf.Max(minY + 0.45f, combined.max.y);
            float width = Mathf.Clamp(combined.size.x, 0.38f, 0.60f);
            float length = Mathf.Clamp(combined.size.z, 1.35f, 1.95f);

            bodyCol.center = new Vector3(0f, (minY + maxY) * 0.5f, combined.center.z);
            bodyCol.size = new Vector3(width, maxY - minY, length);
            Debug.Log($"[Stage24Vespa] Fitted BoxCollider center={bodyCol.center} size={bodyCol.size}");
        }

        private static void CleanAndUpgradeUrpMaterials(GameObject visuals)
        {
            foreach (Camera cam in visuals.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(cam.gameObject);
            foreach (Light l in visuals.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            foreach (Collider col in visuals.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            foreach (Renderer r in visuals.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m != null && m.shader != null && m.shader.name == "Standard")
                    {
                        Color col = m.color;
                        m.shader = urpLit;
                        m.SetColor("_BaseColor", col);
                    }
                }
            }
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            if (root.name == exactName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeepChild(root.GetChild(i), exactName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
