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
    /// Upgrades Assets/Prefabs/Vehicles/Kerala_Police_Jeep.prefab in-place (preserving its GUID
    /// so PoliceManager spawns the new jeep automatically!) using the Blender Mahindra Commander /
    /// CL 550 MDI Kerala Police Jeep model with real-world 4WD diesel specs, beacons, and breakables.
    /// </summary>
    public static class Stage26KeralaPoliceJeepSetup
    {
        private const string JeepFbxPath = "Assets/Art/Vehicles/KeralaPoliceJeep/Kozhikode_Kerala_Police_Jeep.fbx";
        private const string JeepPrefabPath = "Assets/Prefabs/Vehicles/Kerala_Police_Jeep.prefab";

        [MenuItem("Kozhikode/Stage 26/Upgrade Kerala Police Jeep (Mahindra CL 550)", false, 260)]
        public static void UpgradeAndSpawnPoliceJeep()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ModelImporter mi = AssetImporter.GetAtPath(JeepFbxPath) as ModelImporter;
            if (mi != null && !mi.preserveHierarchy)
            {
                mi.preserveHierarchy = true;
                mi.SaveAndReimport();
            }
            AssetDatabase.ImportAsset(JeepFbxPath, ImportAssetOptions.ForceUpdate);

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(JeepFbxPath);
            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog(
                    "Police Jeep FBX Missing",
                    $"Could not find {JeepFbxPath}. Run BlenderSource/build_kerala_police_jeep.py first.",
                    "OK");
                return;
            }

            GameObject prefabAsset = BuildPoliceJeepPrefab(modelAsset);
            if (prefabAsset == null) return;

            // Spawn one parked showcase copy near the player to inspect immediately.
            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            Vector3 spawnPos = player != null
                ? player.transform.position + player.transform.right * -4.2f + player.transform.forward * 3.8f
                : new Vector3(7202f, 15f, 5204f);
            Quaternion spawnRot = player != null
                ? Quaternion.LookRotation(player.transform.forward, Vector3.up)
                : Quaternion.identity;

            if (Physics.Raycast(new Vector3(spawnPos.x, 150f, spawnPos.z), Vector3.down, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore))
            {
                spawnPos.y = hit.point.y + 0.12f;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            instance.transform.SetPositionAndRotation(spawnPos, spawnRot);
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Stage26PoliceJeep] Upgraded Kerala_Police_Jeep.prefab to Mahindra CL 550 MDI and spawned a preview unit!");
        }

        public static GameObject BuildPoliceJeepPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(JeepPrefabPath) ?? "Assets/Prefabs/Vehicles");

            GameObject root = new GameObject("Kerala_Police_Jeep");

            // Real-world Mahindra Commander / CL 550 MDI curb mass (~1,460 kg)
            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1460f;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 0.36f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider bodyCol = root.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 1.10f, 0f);
            bodyCol.size = new Vector3(1.70f, 1.48f, 3.80f);

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(root.transform, false);

            CleanAndUpgradeUrpMaterials(visuals);
            AlignJeepVisuals(visuals);
            FitBodyBoxCollider(bodyCol, visuals.transform);

            GameObject wheelsRoot = new GameObject("Wheels");
            wheelsRoot.transform.SetParent(root.transform, false);

            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_FL", "Tire_FL", new Vector3(-0.67f, 0.365f, 1.18f), isFront: true,
                out WheelCollider wcFL, out Transform visFL, out GameObject tireFL);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_FR", "Tire_FR", new Vector3(0.67f, 0.365f, 1.18f), isFront: true,
                out WheelCollider wcFR, out Transform visFR, out GameObject tireFR);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_RL", "Tire_RL", new Vector3(-0.67f, 0.365f, -1.13f), isFront: false,
                out WheelCollider wcRL, out Transform visRL, out GameObject tireRL);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_RR", "Tire_RR", new Vector3(0.67f, 0.365f, -1.13f), isFront: false,
                out WheelCollider wcRR, out Transform visRR, out GameObject tireRR);

            Transform hlL = FindDeepChild(visuals.transform, "Headlight_L");
            Transform hlR = FindDeepChild(visuals.transform, "Headlight_R");
            Transform tlL = FindDeepChild(visuals.transform, "Taillight_L");
            Transform tlR = FindDeepChild(visuals.transform, "Taillight_R");
            Transform beaconRed = FindDeepChild(visuals.transform, "BeaconRed");
            Transform beaconBlue = FindDeepChild(visuals.transform, "BeaconBlue");
            Transform exhaustPipe = FindDeepChild(visuals.transform, "Exhaust_Pipe");

            // Headlight SpotLight centered between both round headlights.
            Light headlightSpot = null;
            if (hlL != null && hlR != null &&
                hlL.TryGetComponent(out Renderer rHlL) && hlR.TryGetComponent(out Renderer rHlR))
            {
                Vector3 beamPos = (rHlL.bounds.center + rHlR.bounds.center) * 0.5f + Vector3.forward * 0.14f;
                GameObject beamGo = new GameObject("HeadlightBeam");
                beamGo.transform.SetParent(root.transform, false);
                beamGo.transform.position = beamPos;
                beamGo.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
                headlightSpot = beamGo.AddComponent<Light>();
                headlightSpot.type = LightType.Spot;
                headlightSpot.range = 42f;
                headlightSpot.spotAngle = 62f;
                headlightSpot.intensity = 28f;
                headlightSpot.color = new Color(1f, 0.94f, 0.78f);
                headlightSpot.shadows = LightShadows.None;
            }

            GameObject exhaustAnchor = new GameObject("ExhaustAnchor");
            exhaustAnchor.transform.SetParent(root.transform, false);
            if (exhaustPipe != null && exhaustPipe.TryGetComponent(out Renderer exRend))
            {
                Bounds eb = exRend.bounds;
                exhaustAnchor.transform.position = new Vector3(eb.center.x, eb.min.y + 0.04f, eb.min.z - 0.04f);
            }
            else
            {
                exhaustAnchor.transform.localPosition = new Vector3(0.56f, 0.40f, -1.72f);
            }

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.38f, 0f);

            GameObject exitLeft = new GameObject("ExitPointLeft");
            exitLeft.transform.SetParent(root.transform, false);
            exitLeft.transform.localPosition = new Vector3(-1.45f, 0.10f, 0.25f);

            GameObject exitRight = new GameObject("ExitPointRight");
            exitRight.transform.SetParent(root.transform, false);
            exitRight.transform.localPosition = new Vector3(1.45f, 0.10f, 0.25f);

            // Real-world MDI 2523cc 4WD diesel tuning
            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject ctrlSo = new SerializedObject(ctrl);
            ctrlSo.FindProperty("vehicleName").stringValue = "Kerala Police Jeep (CL 550)";
            ctrlSo.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            ctrlSo.FindProperty("exitPointLeft").objectReferenceValue = exitLeft.transform;
            ctrlSo.FindProperty("exitPointRight").objectReferenceValue = exitRight.transform;

            ctrlSo.FindProperty("motorTorque").floatValue = 1350f;
            ctrlSo.FindProperty("brakeTorque").floatValue = 3000f;
            ctrlSo.FindProperty("maxSteerAngle").floatValue = 34f;
            ctrlSo.FindProperty("highSpeedSteerAngle").floatValue = 14f;
            ctrlSo.FindProperty("maxSpeedKmh").floatValue = 110f;
            ctrlSo.FindProperty("downforce").floatValue = 50f;
            ctrlSo.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.52f, 0.05f);
            ctrlSo.FindProperty("steerResponseSpeed").floatValue = 5.4f;
            ctrlSo.FindProperty("antiRollTorque").floatValue = 2.8f;

            ctrlSo.FindProperty("idleRpm").floatValue = 800f;
            ctrlSo.FindProperty("redlineRpm").floatValue = 3800f;
            ctrlSo.FindProperty("gaugeMaxRpm").floatValue = 4500f;
            ctrlSo.FindProperty("forwardGearCount").intValue = 4;
            ctrlSo.FindProperty("overrideMassKg").floatValue = 1460f;
            ctrlSo.FindProperty("defaultVehicleMaxHealth").floatValue = 1200f;

            SerializedProperty wheelsProp = ctrlSo.FindProperty("wheels");
            wheelsProp.arraySize = 4;
            BindWheel(wheelsProp.GetArrayElementAtIndex(0), wcFL, visFL, true, true, false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(1), wcFR, visFR, true, true, false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(2), wcRL, visRL, false, true, true);
            BindWheel(wheelsProp.GetArrayElementAtIndex(3), wcRR, visRR, false, true, true);
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            // DamageableTarget + VehicleDamageVfx
            DamageableTarget dmg = root.AddComponent<DamageableTarget>();
            SerializedObject dmgSo = new SerializedObject(dmg);
            dmgSo.FindProperty("maxHealth").floatValue = 1200f;
            dmgSo.FindProperty("isVehicle").boolValue = true;
            dmgSo.FindProperty("dropCashOnDefeat").boolValue = false;
            dmgSo.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<VehicleDamageVfx>();

            // KeralaVehiclePolish (SUV diesel audio + lights + exhaust)
            KeralaVehiclePolish polish = root.AddComponent<KeralaVehiclePolish>();
            SerializedObject polSo = new SerializedObject(polish);
            polSo.FindProperty("audioProfile").enumValueIndex = (int)VehicleAudioProfile.Suv;
            polSo.FindProperty("autoDetectAudioProfile").boolValue = true;
            if (headlightSpot != null) polSo.FindProperty("headlightBeam").objectReferenceValue = headlightSpot;
            AddRendererRefs(polSo.FindProperty("headlightRenderers"), hlL, hlR);
            AddRendererRefs(polSo.FindProperty("taillightRenderers"), tlL, tlR);
            polSo.FindProperty("exhaustAnchor").objectReferenceValue = exhaustAnchor.transform;
            polSo.FindProperty("exhaustSizeScale").floatValue = 1.15f;
            polSo.ApplyModifiedPropertiesWithoutUndo();

            // PolicePatrolAI wired directly to BeaconRed & BeaconBlue!
            PolicePatrolAI policeAi = root.AddComponent<PolicePatrolAI>();
            SerializedObject pSo = new SerializedObject(policeAi);
            if (beaconRed != null && beaconRed.TryGetComponent(out Renderer rRed)) pSo.FindProperty("redBeacon").objectReferenceValue = rRed;
            if (beaconBlue != null && beaconBlue.TryGetComponent(out Renderer rBlue)) pSo.FindProperty("blueBeacon").objectReferenceValue = rBlue;
            pSo.FindProperty("chaseMaxSpeedKmh").floatValue = 82f;
            pSo.FindProperty("stopDistance").floatValue = 7.5f;
            pSo.ApplyModifiedPropertiesWithoutUndo();

            // BreakableVehicleParts (lights, fogs, windshield, rear vinyl window, mirrors, bumpers, hood, tailgate & 4 poppable tires!)
            BreakableVehicleParts breakable = root.AddComponent<BreakableVehicleParts>();
            SetupBreakableParts(breakable, root.transform, tireFL, tireFR, tireRL, tireRR);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, JeepPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void BindWheel(SerializedProperty prop, WheelCollider wc, Transform vis, bool steerable, bool motorized, bool handbrake)
        {
            prop.FindPropertyRelative("collider").objectReferenceValue = wc;
            prop.FindPropertyRelative("visualTransform").objectReferenceValue = vis;
            prop.FindPropertyRelative("steerable").boolValue = steerable;
            prop.FindPropertyRelative("motorized").boolValue = motorized;
            prop.FindPropertyRelative("handbrake").boolValue = handbrake;
        }

        private static void AddRendererRefs(SerializedProperty arrayProp, params Transform[] nodes)
        {
            var list = new List<Renderer>();
            foreach (Transform t in nodes)
            {
                if (t != null && t.TryGetComponent(out Renderer r)) list.Add(r);
            }
            arrayProp.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++) arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
        }

        private static void SetupBreakableParts(
            BreakableVehicleParts breakable,
            Transform searchRoot,
            GameObject tireFL, GameObject tireFR, GameObject tireRL, GameObject tireRR)
        {
            SerializedObject so = new SerializedObject(breakable);
            SerializedProperty partsProp = so.FindProperty("parts");

            var specs = new List<(string name, BreakablePartKind kind, GameObject objOverride, float hp, ImpactSide side, float spd, bool debris, int wIdx, float sphereR)>
            {
                ("Headlight_L",       BreakablePartKind.Headlight, null,   20f, ImpactSide.Front, 10.5f, false, -1, 0f),
                ("Headlight_R",       BreakablePartKind.Headlight, null,   20f, ImpactSide.Front, 10.5f, false, -1, 0f),
                ("FogLamp_Center",    BreakablePartKind.Indicator, null,   16f, ImpactSide.Front,  9.5f, false, -1, 0f),
                ("AuxLamp_L",         BreakablePartKind.Indicator, null,   16f, ImpactSide.Front,  9.5f, false, -1, 0f),
                ("AuxLamp_R",         BreakablePartKind.Indicator, null,   16f, ImpactSide.Front,  9.5f, false, -1, 0f),
                ("Indicator_FL",      BreakablePartKind.Indicator, null,   16f, ImpactSide.Front,  9.5f, false, -1, 0f),
                ("Indicator_FR",      BreakablePartKind.Indicator, null,   16f, ImpactSide.Front,  9.5f, false, -1, 0f),
                ("RoofLamp_L",        BreakablePartKind.Indicator, null,   14f, ImpactSide.None,  99.0f, false, -1, 0f),
                ("RoofLamp_R",        BreakablePartKind.Indicator, null,   14f, ImpactSide.None,  99.0f, false, -1, 0f),
                ("Taillight_L",       BreakablePartKind.Taillight, null,   20f, ImpactSide.Rear,  10.0f, false, -1, 0f),
                ("Taillight_R",       BreakablePartKind.Taillight, null,   20f, ImpactSide.Rear,  10.0f, false, -1, 0f),
                ("Windshield_Glass",  BreakablePartKind.Glass,     null,   24f, ImpactSide.Front, 15.0f, false, -1, 0f),
                ("RearCanvas_Window", BreakablePartKind.Glass,     null,   18f, ImpactSide.Rear,  14.0f, false, -1, 0f),
                ("Mirror_L",          BreakablePartKind.Mirror,    null,   16f, ImpactSide.Left,   9.0f, true,  -1, 0f),
                ("Mirror_R",          BreakablePartKind.Mirror,    null,   16f, ImpactSide.Right,  9.0f, true,  -1, 0f),
                ("Front_Bumper",      BreakablePartKind.Panel,     null,  110f, ImpactSide.Front, 15.5f, true,  -1, 0f),
                ("Rear_Bumper",       BreakablePartKind.Panel,     null,  110f, ImpactSide.Rear,  15.5f, true,  -1, 0f),
                ("Hood",              BreakablePartKind.Panel,     null,  120f, ImpactSide.Front, 18.5f, true,  -1, 0f),
                ("Rear_Tailgate",     BreakablePartKind.Panel,     null,  120f, ImpactSide.Rear,  18.5f, true,  -1, 0f),
                // Tire SphereColliders stay 10cm smaller than 0.365m outer tire radius so they never drag on asphalt.
                ("Tire_FL", BreakablePartKind.Tire, tireFL, 45f, ImpactSide.None, 99f, false, 0, 0.255f),
                ("Tire_FR", BreakablePartKind.Tire, tireFR, 45f, ImpactSide.None, 99f, false, 1, 0.255f),
                ("Tire_RL", BreakablePartKind.Tire, tireRL, 45f, ImpactSide.None, 99f, false, 2, 0.255f),
                ("Tire_RR", BreakablePartKind.Tire, tireRR, 45f, ImpactSide.None, 99f, false, 3, 0.255f),
            };

            var valid = new List<(string name, BreakablePartKind kind, GameObject target, Collider col, float hp, ImpactSide side, float spd, bool debris, int wIdx)>();
            foreach (var s in specs)
            {
                GameObject tgt = s.objOverride != null ? s.objOverride : FindDeepChild(searchRoot, s.name)?.gameObject;
                if (tgt == null) continue;
                Collider col = AttachHitCollider(tgt, s.sphereR);
                valid.Add((s.name, s.kind, tgt, col, s.hp, s.side, s.spd, s.debris, s.wIdx));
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
                elem.FindPropertyRelative("crashBreakSpeed").floatValue = v.spd;
                elem.FindPropertyRelative("spawnDetachedDebris").boolValue = v.debris;
                elem.FindPropertyRelative("wheelIndex").intValue = v.wIdx;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Stage26PoliceJeep] Wired {valid.Count} breakable/detachable parts.");
        }

        private static Collider AttachHitCollider(GameObject target, float sphereRadius)
        {
            if (sphereRadius > 0.01f)
            {
                SphereCollider sc = target.GetComponent<SphereCollider>();
                if (sc == null) sc = target.AddComponent<SphereCollider>();
                if (target.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) sc.center = mf.sharedMesh.bounds.center;
                sc.radius = sphereRadius;
                return sc;
            }

            BoxCollider bc = target.GetComponent<BoxCollider>();
            if (bc == null) bc = target.AddComponent<BoxCollider>();
            if (target.TryGetComponent(out MeshFilter mf2) && mf2.sharedMesh != null)
            {
                Bounds b = mf2.sharedMesh.bounds;
                bc.center = b.center;
                bc.size = new Vector3(
                    Mathf.Max(0.06f, b.size.x),
                    Mathf.Max(0.06f, b.size.y),
                    Mathf.Max(0.06f, b.size.z));
            }
            return bc;
        }

        private static void SetupWheel(
            Transform visuals, Transform root, Transform wheelsRoot,
            string wheelNodeName, string tireName, Vector3 fallbackPos, bool isFront,
            out WheelCollider wc, out Transform visPivot, out GameObject tireGo)
        {
            Transform wheelNode = FindDeepChild(visuals, wheelNodeName);
            Transform tireNode = FindDeepChild(visuals, tireName);
            tireGo = tireNode != null ? tireNode.gameObject : null;

            Vector3 wheelPos = fallbackPos;
            float wheelRadius = 0.365f;
            if (tireNode != null && tireNode.TryGetComponent(out Renderer tr))
            {
                wheelPos = tr.bounds.center;
                wheelRadius = Mathf.Clamp(tr.bounds.extents.y, 0.28f, 0.48f);
            }

            GameObject pivotGo = new GameObject(wheelNodeName + "_VisualPivot");
            pivotGo.transform.SetParent(root, false);
            pivotGo.transform.position = wheelPos;
            pivotGo.transform.rotation = Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;
            if (wheelNode != null) wheelNode.SetParent(pivotGo.transform, true);
            visPivot = pivotGo.transform;

            GameObject wcGo = new GameObject(wheelNodeName);
            wcGo.transform.SetParent(wheelsRoot, false);
            wcGo.transform.localPosition = wheelPos;
            wc = wcGo.AddComponent<WheelCollider>();
            wc.mass = 26f;
            wc.radius = wheelRadius;
            wc.wheelDampingRate = 0.08f;
            wc.suspensionDistance = 0.22f;
            wc.forceAppPointDistance = 0.10f;
            JointSpring js = wc.suspensionSpring;
            js.spring = isFront ? 29000f : 31000f;
            js.damper = isFront ? 3600f : 3800f;
            js.targetPosition = 0.45f;
            wc.suspensionSpring = js;
        }

        private static void AlignJeepVisuals(GameObject visuals)
        {
            Transform fl = FindDeepChild(visuals.transform, "Tire_FL");
            Transform rl = FindDeepChild(visuals.transform, "Tire_RL");
            Transform hl = FindDeepChild(visuals.transform, "Headlight_L");
            Transform tl = FindDeepChild(visuals.transform, "Taillight_L");

            if (fl != null && rl != null && Mathf.Abs(fl.position.y - rl.position.y) > 0.35f)
            {
                visuals.transform.localRotation = Quaternion.Euler(fl.position.y > rl.position.y ? 90f : -90f, 0f, 0f);
            }
            if (hl != null && tl != null)
            {
                Vector3 delta = hl.position - tl.position;
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.z))
                {
                    visuals.transform.localRotation = Quaternion.Euler(0f, delta.x > 0f ? -90f : 90f, 0f) * visuals.transform.localRotation;
                }
                else if (delta.z < 0f)
                {
                    visuals.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * visuals.transform.localRotation;
                }
            }

            string[] tires = { "Tire_FL", "Tire_FR", "Tire_RL", "Tire_RR" };
            bool hasBounds = false;
            Bounds tb = default;
            foreach (string tn in tires)
            {
                Transform t = FindDeepChild(visuals.transform, tn);
                if (t == null || !t.TryGetComponent(out Renderer r)) continue;
                if (!hasBounds) { tb = r.bounds; hasBounds = true; }
                else tb.Encapsulate(r.bounds);
            }
            if (hasBounds) visuals.transform.position += new Vector3(-tb.center.x, -tb.min.y, 0f);
        }

        private static void FitBodyBoxCollider(BoxCollider bodyCol, Transform visualsRoot)
        {
            string[] parts = { "Tub_Floor", "Tub_CowlTop", "Hood", "SoftTop_Canopy", "Front_Bumper", "Rear_Bumper", "Fender_FL", "Fender_FR" };
            bool hasBounds = false;
            Bounds b = default;
            foreach (string pn in parts)
            {
                Transform t = FindDeepChild(visualsRoot, pn);
                if (t == null || !t.TryGetComponent(out Renderer r)) continue;
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            if (!hasBounds) return;

            float minY = Mathf.Max(0.32f, b.min.y);
            float maxY = Mathf.Max(minY + 1.0f, b.max.y);
            bodyCol.center = new Vector3(0f, (minY + maxY) * 0.5f, b.center.z);
            bodyCol.size = new Vector3(Mathf.Clamp(b.size.x, 1.50f, 1.85f), maxY - minY, Mathf.Clamp(b.size.z, 3.4f, 4.2f));
            Debug.Log($"[Stage26PoliceJeep] Fitted BoxCollider center={bodyCol.center} size={bodyCol.size}");
        }

        private static void CleanAndUpgradeUrpMaterials(GameObject visuals)
        {
            foreach (Camera c in visuals.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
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
                        Color c = m.color;
                        m.shader = urpLit;
                        m.SetColor("_BaseColor", c);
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
