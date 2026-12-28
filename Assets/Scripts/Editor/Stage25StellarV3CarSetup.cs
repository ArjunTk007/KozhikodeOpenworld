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
    /// Builds and spawns the drivable Stellar V3 Sedan prefab from
    /// Assets/Prefabs/Vehicles/StellarV3.fbx with:
    /// - Preserved FBX hierarchy &amp; verified horizontal/+Z alignment
    /// - Auto-fitted BoxCollider cleared above the road for smooth WheelCollider suspension
    /// - 4 aligned WheelColliders (Wheel_FL/FR/RL/RR)
    /// - Full GTA-style breakable parts (headlights, fog lamps, taillights, all glass windows,
    ///   side/cabin mirrors, detachable bumpers, bonnet, trunk, and 4 doors)
    /// - Sedan physics, audio profile, headlight SpotLight, brake emissives, and exhaust smoke.
    /// </summary>
    public static class Stage25StellarV3CarSetup
    {
        private const string StellarFbxPath = "Assets/Prefabs/Vehicles/StellarV3.fbx";
        private const string StellarPrefabPath = "Assets/Prefabs/Vehicles/Kozhikode_StellarV3_Sedan.prefab";

        [MenuItem("Kozhikode/Stage 25/Build & Spawn Stellar V3 Sedan", false, 250)]
        public static void BuildAndSpawnStellarV3()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            ModelImporter mi = AssetImporter.GetAtPath(StellarFbxPath) as ModelImporter;
            if (mi != null && !mi.preserveHierarchy)
            {
                mi.preserveHierarchy = true;
                mi.SaveAndReimport();
            }

            AssetDatabase.ImportAsset(StellarFbxPath, ImportAssetOptions.ForceUpdate);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(StellarFbxPath);
            if (modelAsset == null)
            {
                EditorUtility.DisplayDialog(
                    "Stellar V3 FBX Missing",
                    $"Could not find {StellarFbxPath}. Make sure StellarV3.fbx is inside Assets/Prefabs/Vehicles.",
                    "OK");
                return;
            }

            GameObject prefabAsset = BuildStellarPrefab(modelAsset);
            if (prefabAsset == null) return;

            // Remove any previous Stellar V3 test instance before spawning the updated prefab.
            foreach (KeralaVehicleController existing in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (existing != null && existing.VehicleName.Contains("Stellar"))
                {
                    Object.DestroyImmediate(existing.gameObject);
                }
            }

            PlayerStatsAndWanted player = Object.FindAnyObjectByType<PlayerStatsAndWanted>();
            Vector3 spawnPos = player != null
                ? player.transform.position + player.transform.right * 4.2f + player.transform.forward * 4.2f
                : new Vector3(7208f, 15f, 5204f);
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
            Debug.Log("[Stage25Stellar] Built Kozhikode_StellarV3_Sedan.prefab and spawned it near the player!");
        }

        public static GameObject BuildStellarPrefab(GameObject modelAsset)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StellarPrefabPath) ?? "Assets/Prefabs/Vehicles");

            GameObject root = new GameObject("Kozhikode_StellarV3_Sedan");

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1320f;
            rb.linearDamping = 0.06f;
            rb.angularDamping = 0.34f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;

            BoxCollider bodyCol = root.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0f, 0.80f, -0.02f);
            bodyCol.size = new Vector3(1.74f, 1.24f, 4.35f);

            GameObject visuals = Object.Instantiate(modelAsset);
            visuals.name = "Visuals";
            visuals.transform.SetParent(root.transform, false);

            CleanAndUpgradeUrpMaterials(visuals);
            AlignStellarVisuals(visuals);
            FitBodyBoxCollider(bodyCol, visuals.transform);

            GameObject wheelsRoot = new GameObject("Wheels");
            wheelsRoot.transform.SetParent(root.transform, false);

            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_FL", new Vector3(-0.74f, 0.30f, 1.31f), isFront: true,
                out WheelCollider flWc, out Transform flVis);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_FR", new Vector3(0.74f, 0.30f, 1.31f), isFront: true,
                out WheelCollider frWc, out Transform frVis);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_RL", new Vector3(-0.74f, 0.30f, -1.24f), isFront: false,
                out WheelCollider rlWc, out Transform rlVis);
            SetupWheel(visuals.transform, root.transform, wheelsRoot.transform,
                "Wheel_RR", new Vector3(0.74f, 0.30f, -1.24f), isFront: false,
                out WheelCollider rrWc, out Transform rrVis);

            Transform hlL = FindDeepChild(visuals.transform, "Break_Headlight_L");
            Transform hlR = FindDeepChild(visuals.transform, "Break_Headlight_R");
            Transform tlL = FindDeepChild(visuals.transform, "Break_Taillight_L");
            Transform tlR = FindDeepChild(visuals.transform, "Break_Taillight_R");
            Transform rearBumper = FindDeepChild(visuals.transform, "Rear_Bumper");

            // Headlight SpotLight centered between both front headlight meshes.
            Light headlightSpot = null;
            if (hlL != null && hlR != null &&
                hlL.TryGetComponent(out Renderer rHlL) && hlR.TryGetComponent(out Renderer rHlR))
            {
                Vector3 beamPos = (rHlL.bounds.center + rHlR.bounds.center) * 0.5f + Vector3.forward * 0.16f;
                GameObject beamGo = new GameObject("HeadlightBeam");
                beamGo.transform.SetParent(root.transform, false);
                beamGo.transform.position = beamPos;
                beamGo.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
                headlightSpot = beamGo.AddComponent<Light>();
                headlightSpot.type = LightType.Spot;
                headlightSpot.range = 40f;
                headlightSpot.spotAngle = 64f;
                headlightSpot.intensity = 28f;
                headlightSpot.color = new Color(1f, 0.96f, 0.86f);
                headlightSpot.shadows = LightShadows.None;
            }

            // Exhaust anchor tucked under rear bumper right side.
            GameObject exhaustAnchor = new GameObject("ExhaustAnchor");
            exhaustAnchor.transform.SetParent(root.transform, false);
            if (rearBumper != null && rearBumper.TryGetComponent(out Renderer rbRend))
            {
                Bounds eb = rbRend.bounds;
                exhaustAnchor.transform.position = new Vector3(0.46f, eb.min.y + 0.08f, eb.min.z - 0.04f);
            }
            else
            {
                exhaustAnchor.transform.localPosition = new Vector3(0.46f, 0.26f, -2.24f);
            }

            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.25f, 0f);

            GameObject exitLeft = new GameObject("ExitPointLeft");
            exitLeft.transform.SetParent(root.transform, false);
            exitLeft.transform.localPosition = new Vector3(-1.45f, 0.10f, 0.15f);

            GameObject exitRight = new GameObject("ExitPointRight");
            exitRight.transform.SetParent(root.transform, false);
            exitRight.transform.localPosition = new Vector3(1.45f, 0.10f, 0.15f);

            // Wire KeralaVehicleController (sporty modern sedan tuning)
            KeralaVehicleController ctrl = root.AddComponent<KeralaVehicleController>();
            SerializedObject ctrlSo = new SerializedObject(ctrl);
            ctrlSo.FindProperty("vehicleName").stringValue = "Stellar V3 Sedan";
            ctrlSo.FindProperty("cameraTarget").objectReferenceValue = camTarget.transform;
            ctrlSo.FindProperty("exitPointLeft").objectReferenceValue = exitLeft.transform;
            ctrlSo.FindProperty("exitPointRight").objectReferenceValue = exitRight.transform;

            ctrlSo.FindProperty("motorTorque").floatValue = 1650f;
            ctrlSo.FindProperty("brakeTorque").floatValue = 3600f;
            ctrlSo.FindProperty("maxSteerAngle").floatValue = 35f;
            ctrlSo.FindProperty("highSpeedSteerAngle").floatValue = 14f;
            ctrlSo.FindProperty("maxSpeedKmh").floatValue = 158f;
            ctrlSo.FindProperty("downforce").floatValue = 62f;
            ctrlSo.FindProperty("centerOfMassOffset").vector3Value = new Vector3(0f, -0.45f, 0.05f);
            ctrlSo.FindProperty("steerResponseSpeed").floatValue = 6.0f;
            ctrlSo.FindProperty("antiRollTorque").floatValue = 3.8f;

            ctrlSo.FindProperty("idleRpm").floatValue = 900f;
            ctrlSo.FindProperty("redlineRpm").floatValue = 6500f;
            ctrlSo.FindProperty("gaugeMaxRpm").floatValue = 8000f;
            ctrlSo.FindProperty("forwardGearCount").intValue = 5;
            ctrlSo.FindProperty("overrideMassKg").floatValue = 1320f;
            ctrlSo.FindProperty("defaultVehicleMaxHealth").floatValue = 1000f;

            SerializedProperty wheelsProp = ctrlSo.FindProperty("wheels");
            wheelsProp.arraySize = 4;
            BindWheel(wheelsProp.GetArrayElementAtIndex(0), flWc, flVis, steerable: true, motorized: true, handbrake: false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(1), frWc, frVis, steerable: true, motorized: true, handbrake: false);
            BindWheel(wheelsProp.GetArrayElementAtIndex(2), rlWc, rlVis, steerable: false, motorized: true, handbrake: true);
            BindWheel(wheelsProp.GetArrayElementAtIndex(3), rrWc, rrVis, steerable: false, motorized: true, handbrake: true);
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            // DamageableTarget + VehicleDamageVfx
            DamageableTarget dmg = root.AddComponent<DamageableTarget>();
            SerializedObject dmgSo = new SerializedObject(dmg);
            dmgSo.FindProperty("maxHealth").floatValue = 1000f;
            dmgSo.FindProperty("isVehicle").boolValue = true;
            dmgSo.FindProperty("dropCashOnDefeat").boolValue = false;
            dmgSo.ApplyModifiedPropertiesWithoutUndo();
            root.AddComponent<VehicleDamageVfx>();

            // KeralaVehiclePolish (Sedan audio, headlights, brake glow, exhaust smoke)
            KeralaVehiclePolish polish = root.AddComponent<KeralaVehiclePolish>();
            SerializedObject polSo = new SerializedObject(polish);
            polSo.FindProperty("audioProfile").enumValueIndex = (int)VehicleAudioProfile.Sedan;
            polSo.FindProperty("autoDetectAudioProfile").boolValue = true;
            if (headlightSpot != null) polSo.FindProperty("headlightBeam").objectReferenceValue = headlightSpot;

            AddRendererRefs(polSo.FindProperty("headlightRenderers"), hlL, hlR);
            AddRendererRefs(polSo.FindProperty("taillightRenderers"), tlL, tlR);
            polSo.FindProperty("exhaustAnchor").objectReferenceValue = exhaustAnchor.transform;
            polSo.FindProperty("exhaustSizeScale").floatValue = 0.9f;
            polSo.ApplyModifiedPropertiesWithoutUndo();

            // BreakableVehicleParts (all 25 Stellar V3 breakable glass, lights, mirrors & detachable panels!)
            BreakableVehicleParts breakable = root.AddComponent<BreakableVehicleParts>();
            SetupBreakableParts(breakable, visuals.transform);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, StellarPrefabPath);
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
            var renderers = new List<Renderer>();
            foreach (Transform t in nodes)
            {
                if (t != null && t.TryGetComponent(out Renderer r)) renderers.Add(r);
            }
            arrayProp.arraySize = renderers.Count;
            for (int i = 0; i < renderers.Count; i++)
            {
                arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }
        }

        private static void SetupBreakableParts(BreakableVehicleParts breakable, Transform visuals)
        {
            SerializedObject so = new SerializedObject(breakable);
            SerializedProperty partsProp = so.FindProperty("parts");

            var specs = new List<(string name, BreakablePartKind kind, float hp, ImpactSide side, float crashSpd, bool debris)>
            {
                // Lights
                ("Break_Headlight_L", BreakablePartKind.Headlight, 18f, ImpactSide.Front, 10.5f, false),
                ("Break_Headlight_R", BreakablePartKind.Headlight, 18f, ImpactSide.Front, 10.5f, false),
                ("Break_Fog_L",       BreakablePartKind.Indicator, 14f, ImpactSide.Front,  9.5f, false),
                ("Break_Fog_R",       BreakablePartKind.Indicator, 14f, ImpactSide.Front,  9.5f, false),
                ("Break_Taillight_L", BreakablePartKind.Taillight, 18f, ImpactSide.Rear,  10.0f, false),
                ("Break_Taillight_R", BreakablePartKind.Taillight, 18f, ImpactSide.Rear,  10.0f, false),

                // Windows / Glass
                ("Break_Windshield",  BreakablePartKind.Glass, 22f, ImpactSide.Front, 15.0f, false),
                ("Break_RearGlass",   BreakablePartKind.Glass, 22f, ImpactSide.Rear,  15.0f, false),
                ("Break_Quarter_L",   BreakablePartKind.Glass, 18f, ImpactSide.Left,  14.0f, false),
                ("Break_Quarter_R",   BreakablePartKind.Glass, 18f, ImpactSide.Right, 14.0f, false),
                ("Break_Window_FL",   BreakablePartKind.Glass, 18f, ImpactSide.Left,  13.5f, false),
                ("Break_Window_FR",   BreakablePartKind.Glass, 18f, ImpactSide.Right, 13.5f, false),
                ("Break_Window_RL",   BreakablePartKind.Glass, 18f, ImpactSide.Left,  13.5f, false),
                ("Break_Window_RR",   BreakablePartKind.Glass, 18f, ImpactSide.Right, 13.5f, false),

                // Mirrors
                ("Break_Mirror_L",    BreakablePartKind.Mirror, 14f, ImpactSide.Left,  9.0f, false),
                ("Break_Mirror_R",    BreakablePartKind.Mirror, 14f, ImpactSide.Right, 9.0f, false),
                ("Break_CabinMirror", BreakablePartKind.Mirror, 12f, ImpactSide.None, 99.0f, false),

                // Detachable Body Panels (fly off as physics debris!)
                ("Front_Bumper", BreakablePartKind.Panel, 85f, ImpactSide.Front, 14.5f, true),
                ("Rear_Bumper",  BreakablePartKind.Panel, 85f, ImpactSide.Rear,  14.5f, true),
                ("Bonnet",       BreakablePartKind.Panel, 95f, ImpactSide.Front, 18.0f, true),
                ("Trunk",        BreakablePartKind.Panel, 95f, ImpactSide.Rear,  18.0f, true),
                ("Door_FL",      BreakablePartKind.Panel, 90f, ImpactSide.Left,  16.5f, true),
                ("Door_FR",      BreakablePartKind.Panel, 90f, ImpactSide.Right, 16.5f, true),
                ("Door_RL",      BreakablePartKind.Panel, 90f, ImpactSide.Left,  16.5f, true),
                ("Door_RR",      BreakablePartKind.Panel, 90f, ImpactSide.Right, 16.5f, true),
            };

            var valid = new List<(string name, BreakablePartKind kind, GameObject target, Collider col, float hp, ImpactSide side, float crashSpd, bool debris)>();
            foreach (var s in specs)
            {
                Transform t = FindDeepChild(visuals, s.name);
                if (t == null) continue;
                Collider col = AttachMeshBoxCollider(t.gameObject);
                valid.Add((s.name, s.kind, t.gameObject, col, s.hp, s.side, s.crashSpd, s.debris));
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
                elem.FindPropertyRelative("wheelIndex").intValue = -1;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Stage25Stellar] Wired {valid.Count} breakable/detachable parts.");
        }

        private static Collider AttachMeshBoxCollider(GameObject target)
        {
            BoxCollider bc = target.GetComponent<BoxCollider>();
            if (bc == null) bc = target.AddComponent<BoxCollider>();
            if (target.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                bc.center = b.center;
                bc.size = new Vector3(
                    Mathf.Max(0.06f, b.size.x),
                    Mathf.Max(0.06f, b.size.y),
                    Mathf.Max(0.06f, b.size.z));
            }
            return bc;
        }

        private static void SetupWheel(
            Transform visuals,
            Transform root,
            Transform wheelsRoot,
            string wheelName,
            Vector3 fallbackPos,
            bool isFront,
            out WheelCollider wheelCollider,
            out Transform wheelVisualPivot)
        {
            Transform wheelNode = FindDeepChild(visuals, wheelName);
            Vector3 wheelPos = fallbackPos;
            float wheelRadius = 0.30f;

            if (wheelNode != null && wheelNode.TryGetComponent(out Renderer wr))
            {
                wheelPos = wr.bounds.center;
                wheelRadius = Mathf.Clamp(wr.bounds.extents.y, 0.24f, 0.42f);
            }

            GameObject pivotGo = new GameObject(wheelName + "_VisualPivot");
            pivotGo.transform.SetParent(root, false);
            pivotGo.transform.position = wheelPos;
            pivotGo.transform.rotation = Quaternion.identity;
            pivotGo.transform.localScale = Vector3.one;

            if (wheelNode != null)
            {
                wheelNode.SetParent(pivotGo.transform, true);
            }
            wheelVisualPivot = pivotGo.transform;

            GameObject wcGo = new GameObject(wheelName);
            wcGo.transform.SetParent(wheelsRoot, false);
            wcGo.transform.localPosition = wheelPos;

            wheelCollider = wcGo.AddComponent<WheelCollider>();
            wheelCollider.mass = 22f;
            wheelCollider.radius = wheelRadius;
            wheelCollider.wheelDampingRate = 0.08f;
            wheelCollider.suspensionDistance = 0.16f;
            wheelCollider.forceAppPointDistance = 0.08f;

            JointSpring js = wheelCollider.suspensionSpring;
            js.spring = isFront ? 28000f : 30000f;
            js.damper = isFront ? 3400f : 3600f;
            js.targetPosition = 0.45f;
            wheelCollider.suspensionSpring = js;
        }

        private static void AlignStellarVisuals(GameObject visuals)
        {
            Transform fl = FindDeepChild(visuals.transform, "Wheel_FL");
            Transform rl = FindDeepChild(visuals.transform, "Wheel_RL");
            Transform hl = FindDeepChild(visuals.transform, "Break_Headlight_L");
            Transform tl = FindDeepChild(visuals.transform, "Break_Taillight_L");

            // Guard: if FBX ever imports vertically, lay it flat right-side up first.
            if (fl != null && rl != null && Mathf.Abs(fl.position.y - rl.position.y) > 0.35f)
            {
                float pitch = fl.position.y > rl.position.y ? 90f : -90f;
                visuals.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            // Ensure front headlights face +Z and rear taillights face -Z in Unity.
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
            string[] wheelNames = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
            bool hasWheels = false;
            Bounds wb = default;
            foreach (string wn in wheelNames)
            {
                Transform wt = FindDeepChild(visuals.transform, wn);
                if (wt == null || !wt.TryGetComponent(out Renderer r)) continue;
                if (!hasWheels) { wb = r.bounds; hasWheels = true; }
                else wb.Encapsulate(r.bounds);
            }

            if (hasWheels)
            {
                visuals.transform.position += new Vector3(-wb.center.x, -wb.min.y, 0f);
            }
        }

        private static void FitBodyBoxCollider(BoxCollider bodyCol, Transform visualsRoot)
        {
            string[] bodyParts =
            {
                "Chassis", "Bonnet", "Trunk", "Front_Bumper", "Rear_Bumper",
                "Door_FL", "Door_FR", "Door_RL", "Door_RR"
            };

            bool hasBounds = false;
            Bounds combined = default;
            foreach (string name in bodyParts)
            {
                Transform t = FindDeepChild(visualsRoot, name);
                if (t == null || !t.TryGetComponent(out Renderer r)) continue;
                if (!hasBounds) { combined = r.bounds; hasBounds = true; }
                else combined.Encapsulate(r.bounds);
            }

            if (!hasBounds) return;

            float minY = Mathf.Max(0.18f, combined.min.y);
            float maxY = Mathf.Max(minY + 0.8f, combined.max.y);
            bodyCol.center = new Vector3(0f, (minY + maxY) * 0.5f, combined.center.z);
            bodyCol.size = new Vector3(
                Mathf.Clamp(combined.size.x, 1.4f, 2.0f),
                maxY - minY,
                Mathf.Clamp(combined.size.z, 3.6f, 4.9f));

            Debug.Log($"[Stage25Stellar] Fitted BoxCollider center={bodyCol.center} size={bodyCol.size}");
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
