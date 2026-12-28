using System.Collections.Generic;
using KozhikodeOpenWorld.Player;
using KozhikodeOpenWorld.Vehicles;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Stage 16 (Pure-Unity, No-Blender) upgrade tool:
    /// 1) Converts Player_Kozhikode into an articulated Kerala character with procedural GTA animations.
    /// 2) Upgrades Auto-Rickshaw, Sedan, and KSRTC Bus prefabs with Kerala details, rims, plates, and taillights.
    /// 3) Adds SM Street (Mittayi Theruvu) welcome arch, bilingual Malayalam signboards, bus stops, and street props.
    /// </summary>
    public static class Stage16VisualUpgradeEditor
    {
        private const string MaterialsFolder = "Assets/Materials";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";

        [MenuItem("Kozhikode/Stage 16/Run All Pure-Unity Visual & Animation Upgrades", false, 170)]
        public static void RunAllUpgrades()
        {
            UpgradePlayerRigAndAnimator();
            UpgradeAllKeralaVehicles();
            BuildMalayalamSignboardsAndStreetProps();
            Debug.Log("[KozhikodeStage16] Complete! Player animations, Kerala vehicles, and Malayalam street props upgraded.");
        }

        [MenuItem("Kozhikode/Stage 16/1. Upgrade Player Articulated Body & Procedural Animations", false, 171)]
        public static void UpgradePlayerRigAndAnimator()
        {
            EnsureMaterialsFolder();
            GameObject player = GameObject.Find("Player_Kozhikode");
            if (player == null)
            {
                Debug.LogWarning("[KozhikodeStage16] Player_Kozhikode not found. Run Stage 6 first!");
                return;
            }

            // Remove old static primitives or prior VisualRoot.
            string[] legacyNames = { "LowerBody", "Torso", "Head", "Hair", "Sunglasses", "VisualRoot" };
            foreach (string legacy in legacyNames)
            {
                Transform old = player.transform.Find(legacy);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            // Ensure WeaponHolder is detached cleanly from any destroyed child before building new rig.
            Transform existingWeaponHolder = player.transform.Find("WeaponHolder");
            if (existingWeaponHolder == null)
            {
                foreach (Transform tr in player.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name == "WeaponHolder")
                    {
                        tr.SetParent(player.transform, false);
                        existingWeaponHolder = tr;
                        break;
                    }
                }
            }

            Material shirtMat = GetOrCreateMat("Mat_Player_Shirt", new Color(0.14f, 0.42f, 0.66f, 1f), 0.15f);
            Material shirtDarkMat = GetOrCreateMat("Mat_Player_ShirtAccent", new Color(0.10f, 0.30f, 0.50f, 1f), 0.18f);
            Material munduMat = GetOrCreateMat("Mat_Player_Mundu", new Color(0.95f, 0.94f, 0.90f, 1f), 0.10f);
            Material kasavuMat = GetOrCreateMat("Mat_Player_Kasavu", new Color(0.86f, 0.70f, 0.24f, 1f), 0.45f);
            Material skinMat = GetOrCreateMat("Mat_Player_Skin", new Color(0.55f, 0.37f, 0.27f, 1f), 0.12f);
            Material hairMat = GetOrCreateMat("Mat_Player_Hair", new Color(0.07f, 0.07f, 0.08f, 1f), 0.22f);
            Material shoeMat = GetOrCreateMat("Mat_Player_Sandal", new Color(0.18f, 0.12f, 0.09f, 1f), 0.2f);

            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(player.transform, false);

            Transform hips = CreatePivot("HipsPivot", visualRoot, new Vector3(0f, 0.88f, 0f));
            CreatePart("PelvisMesh", PrimitiveType.Cube, hips, new Vector3(0f, 0.03f, 0f), new Vector3(0.36f, 0.14f, 0.24f), munduMat);
            CreatePart("KasavuBelt", PrimitiveType.Cube, hips, new Vector3(0f, 0.09f, 0f), new Vector3(0.37f, 0.035f, 0.25f), kasavuMat);

            Transform torso = CreatePivot("TorsoPivot", hips, new Vector3(0f, 0.09f, 0f));
            CreatePart("ShirtChest", PrimitiveType.Cube, torso, new Vector3(0f, 0.24f, 0f), new Vector3(0.40f, 0.46f, 0.23f), shirtMat);
            CreatePart("ShirtCollar", PrimitiveType.Cube, torso, new Vector3(0f, 0.47f, 0.01f), new Vector3(0.22f, 0.06f, 0.19f), shirtDarkMat);
            CreatePart("ChestPocket", PrimitiveType.Cube, torso, new Vector3(-0.10f, 0.30f, 0.118f), new Vector3(0.09f, 0.10f, 0.02f), shirtDarkMat);

            Transform head = CreatePivot("HeadPivot", torso, new Vector3(0f, 0.49f, 0f));
            CreatePart("Neck", PrimitiveType.Cylinder, head, new Vector3(0f, 0.05f, 0f), new Vector3(0.11f, 0.07f, 0.11f), skinMat);
            CreatePart("Head", PrimitiveType.Sphere, head, new Vector3(0f, 0.20f, 0f), new Vector3(0.25f, 0.28f, 0.25f), skinMat);
            CreatePart("HairTop", PrimitiveType.Sphere, head, new Vector3(0f, 0.26f, -0.02f), new Vector3(0.265f, 0.18f, 0.265f), hairMat);
            CreatePart("Mustache", PrimitiveType.Cube, head, new Vector3(0f, 0.145f, 0.125f), new Vector3(0.08f, 0.025f, 0.025f), hairMat);
            CreatePart("Sunglasses", PrimitiveType.Cube, head, new Vector3(0f, 0.215f, 0.122f), new Vector3(0.18f, 0.048f, 0.035f), hairMat);

            // Left & Right Arms (Shoulder -> Elbow -> Forearm + Hand).
            Transform lShoulder = CreatePivot("LeftShoulderPivot", torso, new Vector3(-0.255f, 0.42f, 0f));
            CreatePart("SleeveL", PrimitiveType.Cylinder, lShoulder, new Vector3(0f, -0.10f, 0f), new Vector3(0.115f, 0.11f, 0.115f), shirtMat);
            CreatePart("UpperArmL", PrimitiveType.Cylinder, lShoulder, new Vector3(0f, -0.18f, 0f), new Vector3(0.092f, 0.10f, 0.092f), skinMat);
            Transform lElbow = CreatePivot("LeftElbowPivot", lShoulder, new Vector3(0f, -0.26f, 0f));
            CreatePart("ForearmL", PrimitiveType.Cylinder, lElbow, new Vector3(0f, -0.12f, 0f), new Vector3(0.082f, 0.12f, 0.082f), skinMat);
            CreatePart("HandL", PrimitiveType.Sphere, lElbow, new Vector3(0f, -0.25f, 0f), new Vector3(0.09f, 0.10f, 0.08f), skinMat);

            Transform rShoulder = CreatePivot("RightShoulderPivot", torso, new Vector3(0.255f, 0.42f, 0f));
            CreatePart("SleeveR", PrimitiveType.Cylinder, rShoulder, new Vector3(0f, -0.10f, 0f), new Vector3(0.115f, 0.11f, 0.115f), shirtMat);
            CreatePart("UpperArmR", PrimitiveType.Cylinder, rShoulder, new Vector3(0f, -0.18f, 0f), new Vector3(0.092f, 0.10f, 0.092f), skinMat);
            Transform rElbow = CreatePivot("RightElbowPivot", rShoulder, new Vector3(0f, -0.26f, 0f));
            CreatePart("ForearmR", PrimitiveType.Cylinder, rElbow, new Vector3(0f, -0.12f, 0f), new Vector3(0.082f, 0.12f, 0.082f), skinMat);
            CreatePart("HandR", PrimitiveType.Sphere, rElbow, new Vector3(0f, -0.25f, 0f), new Vector3(0.09f, 0.10f, 0.08f), skinMat);

            // Weapon anchor rotated +90X so when arm aims forward (-90X), the weapon sits upright along +Z.
            Transform weaponAnchor = CreatePivot("RightHandWeaponAnchor", rElbow, new Vector3(0f, -0.25f, 0.03f));
            weaponAnchor.localRotation = Quaternion.Euler(90f, 0f, 0f);
            if (existingWeaponHolder != null)
            {
                existingWeaponHolder.SetParent(weaponAnchor, false);
                existingWeaponHolder.localPosition = Vector3.zero;
                existingWeaponHolder.localRotation = Quaternion.identity;
            }

            // Left & Right Legs (Hip -> Knee -> Shin + Foot).
            Transform lHip = CreatePivot("LeftHipPivot", hips, new Vector3(-0.10f, -0.04f, 0f));
            CreatePart("ThighL", PrimitiveType.Cylinder, lHip, new Vector3(0f, -0.20f, 0f), new Vector3(0.165f, 0.21f, 0.165f), munduMat);
            Transform lKnee = CreatePivot("LeftKneePivot", lHip, new Vector3(0f, -0.40f, 0f));
            CreatePart("ShinL", PrimitiveType.Cylinder, lKnee, new Vector3(0f, -0.19f, 0f), new Vector3(0.145f, 0.20f, 0.145f), munduMat);
            CreatePart("SandalL", PrimitiveType.Cube, lKnee, new Vector3(0f, -0.41f, 0.045f), new Vector3(0.12f, 0.06f, 0.24f), shoeMat);

            Transform rHip = CreatePivot("RightHipPivot", hips, new Vector3(0.10f, -0.04f, 0f));
            CreatePart("ThighR", PrimitiveType.Cylinder, rHip, new Vector3(0f, -0.20f, 0f), new Vector3(0.165f, 0.21f, 0.165f), munduMat);
            Transform rKnee = CreatePivot("RightKneePivot", rHip, new Vector3(0f, -0.40f, 0f));
            CreatePart("ShinR", PrimitiveType.Cylinder, rKnee, new Vector3(0f, -0.19f, 0f), new Vector3(0.145f, 0.20f, 0.145f), munduMat);
            CreatePart("SandalR", PrimitiveType.Cube, rKnee, new Vector3(0f, -0.41f, 0.045f), new Vector3(0.12f, 0.06f, 0.24f), shoeMat);

            PlayerProceduralAnimator anim = player.GetComponent<PlayerProceduralAnimator>() ?? player.AddComponent<PlayerProceduralAnimator>();
            SerializedObject so = new SerializedObject(anim);
            so.FindProperty("hipsPivot").objectReferenceValue = hips;
            so.FindProperty("torsoPivot").objectReferenceValue = torso;
            so.FindProperty("headPivot").objectReferenceValue = head;
            so.FindProperty("leftShoulderPivot").objectReferenceValue = lShoulder;
            so.FindProperty("leftElbowPivot").objectReferenceValue = lElbow;
            so.FindProperty("rightShoulderPivot").objectReferenceValue = rShoulder;
            so.FindProperty("rightElbowPivot").objectReferenceValue = rElbow;
            so.FindProperty("rightHandWeaponAnchor").objectReferenceValue = weaponAnchor;
            so.FindProperty("leftHipPivot").objectReferenceValue = lHip;
            so.FindProperty("leftKneePivot").objectReferenceValue = lKnee;
            so.FindProperty("rightHipPivot").objectReferenceValue = rHip;
            so.FindProperty("rightKneePivot").objectReferenceValue = rKnee;
            so.ApplyModifiedProperties();

            EditorUtility.SetDirty(player);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeStage16] Player_Kozhikode upgraded to articulated Kerala rig with procedural walk, punch, pistol/rifle aim & recoil!");
        }

        [MenuItem("Kozhikode/Stage 16/2. Upgrade Auto-Rickshaw, Sedan & KSRTC Bus Visuals", false, 172)]
        public static void UpgradeAllKeralaVehicles()
        {
            EnsureMaterialsFolder();

            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/Kerala_Auto_Rickshaw.prefab", VehicleType.Auto);
            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/Kozhikode_Sedan_Car.prefab", VehicleType.Sedan);
            UpgradeVehiclePrefab($"{VehiclePrefabsFolder}/KSRTC_Bus.prefab", VehicleType.Bus);

            // Also update any unlinked scene vehicles.
            foreach (KeralaVehicleController ctrl in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (PrefabUtility.IsPartOfPrefabInstance(ctrl.gameObject)) continue;
                VehicleType vt = ctrl.VehicleName.Contains("Auto") ? VehicleType.Auto
                               : ctrl.VehicleName.Contains("KSRTC") ? VehicleType.Bus
                               : VehicleType.Sedan;
                RebuildVehicleVisuals(ctrl.gameObject, vt);
                EditorUtility.SetDirty(ctrl.gameObject);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeStage16] Upgraded Kerala Auto-Rickshaw, Kozhikode Sedan, and KSRTC Bus visuals + taillights (player & traffic updated)!");
        }

        [MenuItem("Kozhikode/Stage 16/3. Build Malayalam Signboards & Kerala Street Props", false, 173)]
        public static void BuildMalayalamSignboardsAndStreetProps()
        {
            EnsureMaterialsFolder();

            GameObject worldRoot = GameObject.Find("--- WORLD ---") ?? new GameObject("--- WORLD ---");
            Transform old = worldRoot.transform.Find("Kozhikode_Street_Props");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject propsRoot = new GameObject("Kozhikode_Street_Props");
            propsRoot.transform.SetParent(worldRoot.transform, false);

            // 1. SM Street (Mittayi Theruvu) Welcome Arch across pedestrian entrance.
            BuildSmStreetArch(propsRoot.transform, 11.25285, 75.78146, 0f);

            // 2. Bilingual Malayalam + English signboards along SM Street & Mananchira.
            UpgradeExistingShopSignboards();
            BuildHangingSignboard(propsRoot.transform, "Sign_ChayaKada", 11.25236, 75.78146, 90f,
                "കോഴിക്കോട് ചായക്കട & ഹൽവ\nKOZHIKODE CHAYA KADA", new Color(0.84f, 0.24f, 0.16f));
            BuildHangingSignboard(propsRoot.transform, "Sign_MalabarSilks", 11.25195, 75.78148, 90f,
                "മലബാർ സിൽക്സ്\nMALABAR SILKS", new Color(0.12f, 0.48f, 0.54f));
            BuildHangingSignboard(propsRoot.transform, "Sign_CalicutBakery", 11.25150, 75.78148, 90f,
                "കാലിക്കറ്റ് ബേക്കറി\nCALICUT ROYAL BAKERY", new Color(0.84f, 0.58f, 0.12f));

            // 3. Chaya Kada tea stall bench & table prop.
            BuildTeaStallSet(propsRoot.transform, 11.25238, 75.78138, 90f);

            // 4. KSRTC Bus Shelters (Mavoor Rd Bus Stand & Mananchira).
            BuildBusShelter(propsRoot.transform, "BusShelter_KSRTC_Mavoor", 11.2577, 75.7848, 0f);
            BuildBusShelter(propsRoot.transform, "BusShelter_Mananchira", 11.2542, 75.7785, 90f);

            // 5. Kozhikode Beach Promenade Umbrellas & Benches.
            BuildBeachUmbrellaSet(propsRoot.transform, "BeachSpot_1", 11.2623, 75.7636, 90f, new Color(0.92f, 0.26f, 0.20f));
            BuildBeachUmbrellaSet(propsRoot.transform, "BeachSpot_2", 11.2618, 75.7636, 90f, new Color(0.18f, 0.58f, 0.86f));
            BuildBeachUmbrellaSet(propsRoot.transform, "BeachSpot_3", 11.2613, 75.7636, 90f, new Color(0.94f, 0.72f, 0.16f));

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[KozhikodeStage16] Built Mittayi Theruvu Arch, bilingual Malayalam signboards, Chaya Kada seating, KSRTC bus stops, and Kozhikode Beach props!");
        }

        private enum VehicleType { Auto, Sedan, Bus }

        private static void UpgradeVehiclePrefab(string prefabPath, VehicleType type)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return;
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            RebuildVehicleVisuals(root, type);
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        private static void RebuildVehicleVisuals(GameObject root, VehicleType type)
        {
            Transform oldVisuals = root.transform.Find("Visuals");
            if (oldVisuals != null) Object.DestroyImmediate(oldVisuals.gameObject);

            Transform visuals = new GameObject("Visuals").transform;
            visuals.SetParent(root.transform, false);

            Material glassMat = GetOrCreateMat("Mat_Vehicle_Glass", new Color(0.16f, 0.26f, 0.34f, 1f), 0.88f);
            Material tireMat = GetOrCreateMat("Mat_Vehicle_Tire", new Color(0.08f, 0.08f, 0.09f, 1f), 0.12f);
            Material rimMat = GetOrCreateMat("Mat_Vehicle_Rim", new Color(0.76f, 0.78f, 0.82f, 1f), 0.82f, metallic: 0.75f);
            Material chromeMat = GetOrCreateMat("Mat_Vehicle_Chrome", new Color(0.82f, 0.84f, 0.88f, 1f), 0.90f, metallic: 0.85f);
            Material plateMat = GetOrCreateMat("Mat_Vehicle_Plate", new Color(0.95f, 0.93f, 0.86f, 1f), 0.25f);
            Material headMat = GetOrCreateEmissiveMat("Mat_Vehicle_Headlight", new Color(1f, 0.96f, 0.82f, 1f), 0.9f);
            Material tailMat = GetOrCreateEmissiveMat("Mat_Vehicle_Taillight", new Color(0.88f, 0.12f, 0.12f, 1f), 0.6f);

            List<Transform> wheelVisuals = new List<Transform>();

            if (type == VehicleType.Auto)
            {
                Material black = GetOrCreateMat("Mat_Auto_Black", new Color(0.09f, 0.09f, 0.10f, 1f), 0.42f);
                Material yellow = GetOrCreateMat("Mat_Auto_Yellow", new Color(0.96f, 0.76f, 0.07f, 1f), 0.28f);
                Material seatMat = GetOrCreateMat("Mat_Auto_Seat", new Color(0.24f, 0.12f, 0.09f, 1f), 0.20f);

                // Tapered front nose, front mudguard + fork, handlebar & yellow fare meter.
                CreatePart("LowerFloor", PrimitiveType.Cube, visuals, new Vector3(0f, 0.34f, -0.02f), new Vector3(1.22f, 0.10f, 2.25f), black);
                CreatePart("FrontCowl", PrimitiveType.Cube, visuals, new Vector3(0f, 0.72f, 0.96f), new Vector3(0.76f, 0.66f, 0.44f), black, Quaternion.Euler(-12f, 0f, 0f));
                CreatePart("FrontMudguard", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, 1.02f), new Vector3(0.22f, 0.10f, 0.52f), yellow);
                CreatePart("FrontBumper", PrimitiveType.Cube, visuals, new Vector3(0f, 0.38f, 1.24f), new Vector3(0.82f, 0.08f, 0.08f), chromeMat);
                CreatePart("Handlebar", PrimitiveType.Cylinder, visuals, new Vector3(0f, 0.98f, 0.76f), new Vector3(0.04f, 0.32f, 0.04f), chromeMat, Quaternion.Euler(0f, 0f, 90f));
                CreatePart("FareMeter", PrimitiveType.Cube, visuals, new Vector3(-0.20f, 1.03f, 0.78f), new Vector3(0.11f, 0.13f, 0.09f), yellow);

                // Windshield frame & glass + yellow canopy + canvas ribs + rear passenger bench.
                CreatePart("WindshieldFrame", PrimitiveType.Cube, visuals, new Vector3(0f, 1.28f, 0.79f), new Vector3(0.88f, 0.52f, 0.05f), black, Quaternion.Euler(-10f, 0f, 0f));
                CreatePart("Windshield", PrimitiveType.Cube, visuals, new Vector3(0f, 1.29f, 0.80f), new Vector3(0.78f, 0.44f, 0.07f), glassMat, Quaternion.Euler(-10f, 0f, 0f));
                CreatePart("DriverSeat", PrimitiveType.Cube, visuals, new Vector3(0f, 0.58f, 0.34f), new Vector3(0.38f, 0.18f, 0.34f), seatMat);
                CreatePart("RearSideL", PrimitiveType.Cube, visuals, new Vector3(-0.60f, 0.68f, -0.58f), new Vector3(0.07f, 0.58f, 1.22f), black);
                CreatePart("RearSideR", PrimitiveType.Cube, visuals, new Vector3(0.60f, 0.68f, -0.58f), new Vector3(0.07f, 0.58f, 1.22f), black);
                CreatePart("RearSeatBench", PrimitiveType.Cube, visuals, new Vector3(0f, 0.62f, -0.78f), new Vector3(1.10f, 0.24f, 0.52f), seatMat);
                CreatePart("YellowRearBack", PrimitiveType.Cube, visuals, new Vector3(0f, 1.15f, -1.16f), new Vector3(1.22f, 0.86f, 0.10f), yellow);
                CreatePart("YellowRoof", PrimitiveType.Cube, visuals, new Vector3(0f, 1.62f, -0.18f), new Vector3(1.24f, 0.14f, 2.02f), yellow);
                CreatePart("RoofCrown", PrimitiveType.Cube, visuals, new Vector3(0f, 1.70f, -0.22f), new Vector3(0.96f, 0.08f, 1.82f), yellow);
                CreatePart("PillarFL", PrimitiveType.Cube, visuals, new Vector3(-0.44f, 1.32f, 0.68f), new Vector3(0.05f, 0.58f, 0.05f), black);
                CreatePart("PillarFR", PrimitiveType.Cube, visuals, new Vector3(0.44f, 1.32f, 0.68f), new Vector3(0.05f, 0.58f, 0.05f), black);
                CreatePart("RearPlate", PrimitiveType.Cube, visuals, new Vector3(0f, 0.48f, -1.23f), new Vector3(0.28f, 0.10f, 0.03f), plateMat);

                // Spare tire mounted on back.
                CreatePart("SpareTire", PrimitiveType.Cylinder, visuals, new Vector3(0.36f, 0.72f, -1.25f), new Vector3(0.42f, 0.06f, 0.42f), tireMat, Quaternion.Euler(90f, 0f, 0f));

                CreatePart("Headlight", PrimitiveType.Cylinder, visuals, new Vector3(0f, 0.82f, 1.18f), new Vector3(0.22f, 0.04f, 0.22f), headMat, Quaternion.Euler(90f, 0f, 0f));
                CreatePart("TaillightL", PrimitiveType.Cube, visuals, new Vector3(-0.46f, 0.62f, -1.23f), new Vector3(0.18f, 0.10f, 0.05f), tailMat);
                CreatePart("TaillightR", PrimitiveType.Cube, visuals, new Vector3(0.46f, 0.62f, -1.23f), new Vector3(0.18f, 0.10f, 0.05f), tailMat);

                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_Front_Visual", new Vector3(0f, 0.34f, 0.98f), 0.24f, 0.14f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RearLeft_Visual", new Vector3(-0.56f, 0.34f, -0.82f), 0.24f, 0.14f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RearRight_Visual", new Vector3(0.56f, 0.34f, -0.82f), 0.24f, 0.14f, tireMat, rimMat));
            }
            else if (type == VehicleType.Sedan)
            {
                Material paint = GetOrCreateMat("Mat_Sedan_White", new Color(0.92f, 0.92f, 0.93f, 1f), 0.68f);
                Material darkTrim = GetOrCreateMat("Mat_Sedan_Trim", new Color(0.12f, 0.13f, 0.15f, 1f), 0.35f);

                CreatePart("LowerBody", PrimitiveType.Cube, visuals, new Vector3(0f, 0.54f, 0f), new Vector3(1.80f, 0.52f, 4.10f), paint);
                CreatePart("HoodSlope", PrimitiveType.Cube, visuals, new Vector3(0f, 0.78f, 1.38f), new Vector3(1.74f, 0.14f, 1.28f), paint, Quaternion.Euler(4f, 0f, 0f));
                CreatePart("CabinRoof", PrimitiveType.Cube, visuals, new Vector3(0f, 1.26f, -0.18f), new Vector3(1.44f, 0.09f, 1.72f), paint);
                CreatePart("CabinCore", PrimitiveType.Cube, visuals, new Vector3(0f, 1.03f, -0.18f), new Vector3(1.42f, 0.42f, 1.70f), glassMat);
                CreatePart("PillarFL", PrimitiveType.Cube, visuals, new Vector3(-0.68f, 1.03f, 0.74f), new Vector3(0.08f, 0.48f, 0.08f), paint, Quaternion.Euler(-22f, 0f, 0f));
                CreatePart("PillarFR", PrimitiveType.Cube, visuals, new Vector3(0.68f, 1.03f, 0.74f), new Vector3(0.08f, 0.48f, 0.08f), paint, Quaternion.Euler(-22f, 0f, 0f));
                CreatePart("PillarRL", PrimitiveType.Cube, visuals, new Vector3(-0.68f, 1.03f, -1.10f), new Vector3(0.09f, 0.48f, 0.10f), paint, Quaternion.Euler(24f, 0f, 0f));
                CreatePart("PillarRR", PrimitiveType.Cube, visuals, new Vector3(0.68f, 1.03f, -1.10f), new Vector3(0.09f, 0.48f, 0.10f), paint, Quaternion.Euler(24f, 0f, 0f));

                CreatePart("WindshieldFront", PrimitiveType.Cube, visuals, new Vector3(0f, 1.04f, 0.84f), new Vector3(1.36f, 0.42f, 0.07f), glassMat, Quaternion.Euler(-24f, 0f, 0f));
                CreatePart("WindshieldRear", PrimitiveType.Cube, visuals, new Vector3(0f, 1.04f, -1.20f), new Vector3(1.36f, 0.42f, 0.07f), glassMat, Quaternion.Euler(24f, 0f, 0f));
                CreatePart("SideMirrorL", PrimitiveType.Cube, visuals, new Vector3(-0.96f, 0.86f, 0.62f), new Vector3(0.14f, 0.09f, 0.12f), darkTrim);
                CreatePart("SideMirrorR", PrimitiveType.Cube, visuals, new Vector3(0.96f, 0.86f, 0.62f), new Vector3(0.14f, 0.09f, 0.12f), darkTrim);
                CreatePart("FrontGrille", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, 2.06f), new Vector3(0.84f, 0.22f, 0.04f), darkTrim);
                CreatePart("FrontBumper", PrimitiveType.Cube, visuals, new Vector3(0f, 0.36f, 2.07f), new Vector3(1.82f, 0.16f, 0.12f), darkTrim);
                CreatePart("RearBumper", PrimitiveType.Cube, visuals, new Vector3(0f, 0.36f, -2.07f), new Vector3(1.82f, 0.16f, 0.12f), darkTrim);
                CreatePart("FrontPlate", PrimitiveType.Cube, visuals, new Vector3(0f, 0.38f, 2.13f), new Vector3(0.38f, 0.10f, 0.02f), plateMat);
                CreatePart("RearPlate", PrimitiveType.Cube, visuals, new Vector3(0f, 0.52f, -2.06f), new Vector3(0.38f, 0.10f, 0.02f), plateMat);

                CreatePart("HeadlightL", PrimitiveType.Cube, visuals, new Vector3(-0.66f, 0.62f, 2.05f), new Vector3(0.32f, 0.14f, 0.06f), headMat);
                CreatePart("HeadlightR", PrimitiveType.Cube, visuals, new Vector3(0.66f, 0.62f, 2.05f), new Vector3(0.32f, 0.14f, 0.06f), headMat);
                CreatePart("TaillightL", PrimitiveType.Cube, visuals, new Vector3(-0.64f, 0.64f, -2.05f), new Vector3(0.36f, 0.14f, 0.06f), tailMat);
                CreatePart("TaillightR", PrimitiveType.Cube, visuals, new Vector3(0.64f, 0.64f, -2.05f), new Vector3(0.36f, 0.14f, 0.06f), tailMat);

                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_FL_Visual", new Vector3(-0.80f, 0.42f, 1.32f), 0.34f, 0.22f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_FR_Visual", new Vector3(0.80f, 0.42f, 1.32f), 0.34f, 0.22f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RL_Visual", new Vector3(-0.80f, 0.42f, -1.28f), 0.34f, 0.22f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RR_Visual", new Vector3(0.80f, 0.42f, -1.28f), 0.34f, 0.22f, tireMat, rimMat));
            }
            else
            {
                Material ksrtcRed = GetOrCreateMat("Mat_KSRTC_Red", new Color(0.78f, 0.11f, 0.12f, 1f), 0.35f);
                Material ksrtcYellow = GetOrCreateMat("Mat_KSRTC_Yellow", new Color(0.95f, 0.80f, 0.18f, 1f), 0.30f);
                Material ksrtcCream = GetOrCreateMat("Mat_KSRTC_Cream", new Color(0.92f, 0.90f, 0.84f, 1f), 0.25f);
                Material darkTrim = GetOrCreateMat("Mat_KSRTC_Trim", new Color(0.14f, 0.14f, 0.16f, 1f), 0.30f);

                CreatePart("LowerRedBody", PrimitiveType.Cube, visuals, new Vector3(0f, 1.05f, 0f), new Vector3(2.40f, 1.22f, 8.55f), ksrtcRed);
                CreatePart("YellowStripe", PrimitiveType.Cube, visuals, new Vector3(0f, 1.72f, 0f), new Vector3(2.42f, 0.20f, 8.57f), ksrtcYellow);
                CreatePart("WindowBand", PrimitiveType.Cube, visuals, new Vector3(0f, 2.24f, 0f), new Vector3(2.34f, 0.84f, 8.40f), glassMat);
                CreatePart("CreamRoof", PrimitiveType.Cube, visuals, new Vector3(0f, 2.84f, 0f), new Vector3(2.38f, 0.38f, 8.52f), ksrtcCream);
                CreatePart("RoofLuggageRack", PrimitiveType.Cube, visuals, new Vector3(0f, 3.09f, -0.6f), new Vector3(1.85f, 0.12f, 5.4f), chromeMat);

                // Side window dividers for authentic bus look.
                for (float z = -3.6f; z <= 3.6f; z += 1.2f)
                {
                    CreatePart($"WindowPillar_{z:F1}", PrimitiveType.Cube, visuals, new Vector3(0f, 2.24f, z), new Vector3(2.39f, 0.84f, 0.08f), ksrtcCream);
                }

                // Front grille, bumper, mirrors & Kerala destination board.
                CreatePart("FrontGrille", PrimitiveType.Cube, visuals, new Vector3(0f, 0.96f, 4.29f), new Vector3(1.15f, 0.42f, 0.06f), darkTrim);
                CreatePart("FrontBumper", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, 4.32f), new Vector3(2.42f, 0.22f, 0.14f), chromeMat);
                CreatePart("RearBumper", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, -4.32f), new Vector3(2.42f, 0.22f, 0.14f), darkTrim);
                CreatePart("DestBoard", PrimitiveType.Cube, visuals, new Vector3(0f, 2.82f, 4.27f), new Vector3(1.55f, 0.26f, 0.08f), darkTrim);
                CreatePart("PassengerDoor", PrimitiveType.Cube, visuals, new Vector3(-1.205f, 1.48f, 2.85f), new Vector3(0.04f, 2.05f, 0.95f), darkTrim);
                CreatePart("SideMirrorL", PrimitiveType.Cube, visuals, new Vector3(-1.32f, 2.15f, 4.18f), new Vector3(0.14f, 0.28f, 0.10f), darkTrim);
                CreatePart("SideMirrorR", PrimitiveType.Cube, visuals, new Vector3(1.32f, 2.15f, 4.18f), new Vector3(0.14f, 0.28f, 0.10f), darkTrim);
                CreatePart("FrontPlate", PrimitiveType.Cube, visuals, new Vector3(0f, 0.56f, 4.40f), new Vector3(0.42f, 0.12f, 0.02f), plateMat);
                CreatePart("RearPlate", PrimitiveType.Cube, visuals, new Vector3(0f, 0.72f, -4.29f), new Vector3(0.42f, 0.12f, 0.02f), plateMat);

                GameObject destGo = new GameObject("DestinationText");
                destGo.transform.SetParent(visuals, false);
                destGo.transform.localPosition = new Vector3(0f, 2.82f, 4.32f);
                destGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                destGo.AddComponent<MalayalamDynamicText>().Configure("കോഴിക്കോട്  •  FAST PASSENGER", 34, new Color(1f, 0.86f, 0.22f), 0.036f);

                CreatePart("HeadlightL", PrimitiveType.Cube, visuals, new Vector3(-0.82f, 0.85f, 4.29f), new Vector3(0.35f, 0.18f, 0.06f), headMat);
                CreatePart("HeadlightR", PrimitiveType.Cube, visuals, new Vector3(0.82f, 0.85f, 4.29f), new Vector3(0.35f, 0.18f, 0.06f), headMat);
                CreatePart("TaillightL", PrimitiveType.Cube, visuals, new Vector3(-0.86f, 0.88f, -4.29f), new Vector3(0.36f, 0.18f, 0.06f), tailMat);
                CreatePart("TaillightR", PrimitiveType.Cube, visuals, new Vector3(0.86f, 0.88f, -4.29f), new Vector3(0.36f, 0.18f, 0.06f), tailMat);

                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_FL_Visual", new Vector3(-1.05f, 0.54f, 2.65f), 0.52f, 0.28f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_FR_Visual", new Vector3(1.05f, 0.54f, 2.65f), 0.52f, 0.28f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RL_Visual", new Vector3(-1.05f, 0.54f, -2.55f), 0.52f, 0.28f, tireMat, rimMat));
                wheelVisuals.Add(CreateDetailedWheel(visuals, "Wheel_RR_Visual", new Vector3(1.05f, 0.54f, -2.55f), 0.52f, 0.28f, tireMat, rimMat));
            }

            // Re-bind wheel visualTransforms on KeralaVehicleController.
            KeralaVehicleController ctrl = root.GetComponent<KeralaVehicleController>();
            if (ctrl != null)
            {
                SerializedObject so = new SerializedObject(ctrl);
                SerializedProperty wheelsProp = so.FindProperty("wheels");
                int count = Mathf.Min(wheelsProp.arraySize, wheelVisuals.Count);
                for (int i = 0; i < count; i++)
                {
                    wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("visualTransform").objectReferenceValue = wheelVisuals[i];
                }
                so.ApplyModifiedProperties();
            }

            // Re-bind headlight/taillight renderers on KeralaVehiclePolish if present.
            KeralaVehiclePolish polish = root.GetComponent<KeralaVehiclePolish>();
            if (polish != null)
            {
                List<Renderer> heads = new List<Renderer>();
                List<Renderer> tails = new List<Renderer>();
                foreach (Renderer r in visuals.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.Contains("Headlight")) heads.Add(r);
                    else if (r.gameObject.name.Contains("Taillight")) tails.Add(r);
                }

                SerializedObject pSo = new SerializedObject(polish);
                SetRendererList(pSo.FindProperty("headlightRenderers"), heads);
                SetRendererList(pSo.FindProperty("taillightRenderers"), tails);
                pSo.ApplyModifiedProperties();
            }
        }

        private static Transform CreateDetailedWheel(Transform parent, string name, Vector3 localPos, float radius, float width, Material tireMat, Material rimMat)
        {
            GameObject holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPos;

            CreatePart("TireMesh", PrimitiveType.Cylinder, holder.transform, Vector3.zero,
                new Vector3(radius * 2f, width * 0.5f, radius * 2f), tireMat, Quaternion.Euler(0f, 0f, 90f));
            CreatePart("AlloyRim", PrimitiveType.Cylinder, holder.transform, Vector3.zero,
                new Vector3(radius * 1.15f, width * 0.53f, radius * 1.15f), rimMat, Quaternion.Euler(0f, 0f, 90f));

            return holder.transform;
        }

        private static void BuildSmStreetArch(Transform parent, double lat, double lon, float yaw)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject arch = new GameObject("Mittayi_Theruvu_Welcome_Arch");
            arch.transform.SetParent(parent, false);
            arch.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material pillarMat = GetOrCreateMat("Mat_Arch_Cream", new Color(0.92f, 0.87f, 0.76f, 1f), 0.15f);
            Material accentMat = GetOrCreateMat("Mat_Arch_Maroon", new Color(0.58f, 0.12f, 0.14f, 1f), 0.25f);
            Material goldMat = GetOrCreateMat("Mat_Arch_Gold", new Color(0.92f, 0.74f, 0.20f, 1f), 0.55f);

            CreatePart("PillarL", PrimitiveType.Cube, arch.transform, new Vector3(-4.6f, 2.7f, 0f), new Vector3(0.75f, 5.4f, 0.75f), pillarMat, addCollider: true);
            CreatePart("PillarR", PrimitiveType.Cube, arch.transform, new Vector3(4.6f, 2.7f, 0f), new Vector3(0.75f, 5.4f, 0.75f), pillarMat, addCollider: true);
            CreatePart("TopBeam", PrimitiveType.Cube, arch.transform, new Vector3(0f, 5.45f, 0f), new Vector3(10.2f, 1.35f, 0.85f), accentMat);
            CreatePart("GoldTrimTop", PrimitiveType.Cube, arch.transform, new Vector3(0f, 6.20f, 0f), new Vector3(10.4f, 0.22f, 0.92f), goldMat);
            CreatePart("GoldTrimBot", PrimitiveType.Cube, arch.transform, new Vector3(0f, 4.72f, 0f), new Vector3(10.0f, 0.16f, 0.90f), goldMat);

            CreateMalayalamSignText("ArchTextFront", arch.transform, new Vector3(0f, 5.46f, 0.46f), Quaternion.Euler(0f, 180f, 0f),
                "മിഠായി തെരുവ്  •  S.M. STREET, KOZHIKODE", 44, new Color(1f, 0.88f, 0.30f), 0.085f);
            CreateMalayalamSignText("ArchTextBack", arch.transform, new Vector3(0f, 5.46f, -0.46f), Quaternion.identity,
                "മിഠായി തെരുവ്  •  S.M. STREET, KOZHIKODE", 44, new Color(1f, 0.88f, 0.30f), 0.085f);
        }

        private static void UpgradeExistingShopSignboards()
        {
            GameObject shops = GameObject.Find("SMStreet_Shopfronts");
            if (shops == null) return;

            Dictionary<string, string> bilingualMap = new Dictionary<string, string>
            {
                { "Shop_Kozhikode_Halwa", "കോഴിക്കോട് ഹൽവ & ചായക്കട\nKOZHIKODE HALWA & CHAYA KADA" },
                { "Shop_Malabar_Textiles", "മലബാർ സിൽക്സ്\nMALABAR SILKS & TEXTILES" },
                { "Shop_Calicut_Bakery", "കാലിക്കറ്റ് റോയൽ ബേക്കറി\nCALICUT ROYAL BAKERY" },
                { "Shop_Mananchira_SafeHouse", "സേഫ് ഹൗസ്  •  MANANCHIRA SAFE HOUSE" }
            };

            foreach (var kvp in bilingualMap)
            {
                Transform shop = shops.transform.Find(kvp.Key);
                if (shop == null) continue;
                Transform signTxt = shop.Find("SignText");
                if (signTxt == null) continue;

                MalayalamDynamicText dyn = signTxt.GetComponent<MalayalamDynamicText>() ?? signTxt.gameObject.AddComponent<MalayalamDynamicText>();
                dyn.Configure(kvp.Value, 38, new Color(1f, 0.88f, 0.25f), 0.09f);
                EditorUtility.SetDirty(signTxt.gameObject);
            }
        }

        private static void BuildHangingSignboard(Transform parent, string name, double lat, double lon, float yaw, string text, Color frameCol)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject pole = new GameObject(name);
            pole.transform.SetParent(parent, false);
            pole.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material metalMat = GetOrCreateMat("Mat_Prop_Iron", new Color(0.16f, 0.17f, 0.20f, 1f), 0.5f);
            Material boardMat = GetOrCreateMat($"Mat_Sign_{name}", frameCol, 0.28f);

            CreatePart("Post", PrimitiveType.Cylinder, pole.transform, new Vector3(0f, 1.85f, 0f), new Vector3(0.10f, 1.85f, 0.10f), metalMat, addCollider: true);
            CreatePart("Board", PrimitiveType.Cube, pole.transform, new Vector3(0f, 3.25f, 0f), new Vector3(2.8f, 0.88f, 0.12f), boardMat);
            CreateMalayalamSignText("SignTextFront", pole.transform, new Vector3(0f, 3.25f, 0.08f), Quaternion.Euler(0f, 180f, 0f), text, 34, Color.white, 0.055f);
            CreateMalayalamSignText("SignTextBack", pole.transform, new Vector3(0f, 3.25f, -0.08f), Quaternion.identity, text, 34, Color.white, 0.055f);
        }

        private static void BuildTeaStallSet(Transform parent, double lat, double lon, float yaw)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject stall = new GameObject("Chaya_Kada_Tea_Bench");
            stall.transform.SetParent(parent, false);
            stall.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material woodMat = GetOrCreateMat("Mat_Teak_Wood", new Color(0.42f, 0.24f, 0.12f, 1f), 0.2f);
            Material steelMat = GetOrCreateMat("Mat_Tea_Steel", new Color(0.78f, 0.80f, 0.82f, 1f), 0.78f);

            CreatePart("TableTop", PrimitiveType.Cube, stall.transform, new Vector3(0f, 0.76f, 0f), new Vector3(1.4f, 0.07f, 0.7f), woodMat, addCollider: true);
            CreatePart("Leg1", PrimitiveType.Cube, stall.transform, new Vector3(-0.6f, 0.38f, 0f), new Vector3(0.08f, 0.76f, 0.6f), woodMat);
            CreatePart("Leg2", PrimitiveType.Cube, stall.transform, new Vector3(0.6f, 0.38f, 0f), new Vector3(0.08f, 0.76f, 0.6f), woodMat);
            CreatePart("TeaSamovar", PrimitiveType.Cylinder, stall.transform, new Vector3(-0.35f, 0.98f, 0f), new Vector3(0.24f, 0.20f, 0.24f), steelMat);
            CreatePart("SnackJar", PrimitiveType.Cube, stall.transform, new Vector3(0.25f, 0.94f, 0f), new Vector3(0.24f, 0.28f, 0.22f), steelMat);
            CreatePart("Bench", PrimitiveType.Cube, stall.transform, new Vector3(0f, 0.44f, 0.72f), new Vector3(1.45f, 0.08f, 0.36f), woodMat, addCollider: true);
        }

        private static void BuildBusShelter(Transform parent, string name, double lat, double lon, float yaw)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject shelter = new GameObject(name);
            shelter.transform.SetParent(parent, false);
            shelter.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material blueMat = GetOrCreateMat("Mat_Shelter_Blue", new Color(0.10f, 0.32f, 0.62f, 1f), 0.3f);
            Material yellowMat = GetOrCreateMat("Mat_Auto_Yellow", new Color(0.95f, 0.76f, 0.08f, 1f), 0.25f);
            Material metalMat = GetOrCreateMat("Mat_Prop_Iron", new Color(0.18f, 0.19f, 0.22f, 1f), 0.5f);

            CreatePart("BackWall", PrimitiveType.Cube, shelter.transform, new Vector3(0f, 1.35f, -0.85f), new Vector3(4.2f, 2.5f, 0.14f), blueMat, addCollider: true);
            CreatePart("Roof", PrimitiveType.Cube, shelter.transform, new Vector3(0f, 2.65f, -0.10f), new Vector3(4.4f, 0.16f, 1.85f), yellowMat, Quaternion.Euler(-6f, 0f, 0f));
            CreatePart("PostL", PrimitiveType.Cylinder, shelter.transform, new Vector3(-1.95f, 1.3f, 0.65f), new Vector3(0.09f, 1.3f, 0.09f), metalMat);
            CreatePart("PostR", PrimitiveType.Cylinder, shelter.transform, new Vector3(1.95f, 1.3f, 0.65f), new Vector3(0.09f, 1.3f, 0.09f), metalMat);
            CreatePart("Seat", PrimitiveType.Cube, shelter.transform, new Vector3(0f, 0.48f, -0.52f), new Vector3(3.4f, 0.10f, 0.45f), metalMat, addCollider: true);

            CreateMalayalamSignText("BusSign", shelter.transform, new Vector3(0f, 2.68f, 0.85f), Quaternion.Euler(0f, 180f, 0f),
                "കെ.എസ്.ആർ.ടി.സി ബസ് സ്റ്റോപ്പ്  •  BUS STOP", 32, new Color(0.06f, 0.12f, 0.24f), 0.06f);
        }

        private static void BuildBeachUmbrellaSet(Transform parent, string name, double lat, double lon, float yaw, Color canopyColor)
        {
            Vector3 pos = SnapToGround(KozhikodeGeoReference.LatLonToUnity(lat, lon));
            GameObject beach = new GameObject(name);
            beach.transform.SetParent(parent, false);
            beach.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            Material woodMat = GetOrCreateMat("Mat_Teak_Wood", new Color(0.42f, 0.24f, 0.12f, 1f), 0.2f);
            Material canopyMat = GetOrCreateMat($"Mat_Umbrella_{name}", canopyColor, 0.2f);

            CreatePart("UmbrellaPole", PrimitiveType.Cylinder, beach.transform, new Vector3(0f, 1.25f, 0f), new Vector3(0.07f, 1.25f, 0.07f), woodMat, addCollider: true);
            CreatePart("UmbrellaCanopy", PrimitiveType.Cylinder, beach.transform, new Vector3(0f, 2.35f, 0f), new Vector3(2.3f, 0.12f, 2.3f), canopyMat);
            CreatePart("BeachBench", PrimitiveType.Cube, beach.transform, new Vector3(0f, 0.42f, 0.85f), new Vector3(1.8f, 0.10f, 0.48f), woodMat, addCollider: true);
        }

        private static void CreateMalayalamSignText(string name, Transform parent, Vector3 localPos, Quaternion localRot, string text, int fontSize, Color color, float charSize)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.AddComponent<MalayalamDynamicText>().Configure(text, fontSize, color, charSize);
        }

        private static void SetRendererList(SerializedProperty listProp, List<Renderer> renderers)
        {
            if (listProp == null) return;
            listProp.arraySize = renderers.Count;
            for (int i = 0; i < renderers.Count; i++)
            {
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }
        }

        private static Transform CreatePivot(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void CreatePart(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            Quaternion? localRot = null,
            bool addCollider = false)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            if (localRot.HasValue) part.transform.localRotation = localRot.Value;

            if (!addCollider)
            {
                Collider col = part.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            part.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static Vector3 SnapToGround(Vector3 pos)
        {
            if (Physics.Raycast(new Vector3(pos.x, 120f, pos.z), Vector3.down, out RaycastHit hit, 250f, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point;
            }
            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 tp = t.transform.position;
                Vector3 sz = t.terrainData.size;
                if (pos.x >= tp.x && pos.x <= tp.x + sz.x && pos.z >= tp.z && pos.z <= tp.z + sz.z)
                {
                    return new Vector3(pos.x, t.SampleHeight(pos) + tp.y, pos.z);
                }
            }
            return new Vector3(pos.x, 4.2f, pos.z);
        }

        private static Material GetOrCreateMat(string matName, Color color, float smoothness, float metallic = 0f)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            return mat;
        }

        private static Material GetOrCreateEmissiveMat(string matName, Color color, float smoothness)
        {
            Material mat = GetOrCreateMat(matName, color, smoothness);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 0.25f);
            return mat;
        }

        private static void EnsureMaterialsFolder()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }
        }
    }
}
