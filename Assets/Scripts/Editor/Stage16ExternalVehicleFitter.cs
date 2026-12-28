using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using KozhikodeOpenWorld.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Inspects downloaded vehicle models (e.g., Maruti 800 from Sketchfab) inside
    /// Assets/Art/Vehicles or Assets/Prefabs/Vehicles, checks format/polycount/scale/URP shaders,
    /// and auto-fits selected or detected .fbx/.obj models onto Kozhikode_Sedan_Car.prefab.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage16ExternalVehicleFitter
    {
        private const string ArtVehiclesFolder = "Assets/Art/Vehicles";
        private const string PrefabVehiclesFolder = "Assets/Prefabs/Vehicles";
        private const string ImportedMatsFolder = "Assets/Materials/ImportedVehicles";

        static Stage16ExternalVehicleFitter()
        {
            EditorApplication.delayCall += EnsureMaruti800ForwardOrientation;
        }

        private static void EnsureMaruti800ForwardOrientation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            const string sedanPrefabPath = PrefabVehiclesFolder + "/Kozhikode_Sedan_Car.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sedanPrefabPath) == null) return;

            bool changed = false;
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(sedanPrefabPath);
            if (NeedsMarutiFlip(prefabRoot))
            {
                FlipRootVisuals180(prefabRoot);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, sedanPrefabPath);
                changed = true;
            }
            PrefabUtility.UnloadPrefabContents(prefabRoot);

            foreach (KeralaVehicleController ctrl in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (PrefabUtility.IsPartOfPrefabInstance(ctrl.gameObject)) continue;
                if (NeedsMarutiFlip(ctrl.gameObject))
                {
                    FlipRootVisuals180(ctrl.gameObject);
                    EditorUtility.SetDirty(ctrl.gameObject);
                    changed = true;
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
                Debug.Log("[VehicleFitter] Automatically flipped Maruti 800 forward (180°) and updated wheel bindings!");
            }
        }

        private static bool NeedsMarutiFlip(GameObject root)
        {
            Transform visuals = root.transform.Find("Visuals");
            if (visuals == null) return false;
            foreach (Transform child in visuals)
            {
                string low = child.name.ToLowerInvariant();
                if (low.Contains("maruti") || low.Contains("800"))
                {
                    return Mathf.Abs(Mathf.DeltaAngle(child.localEulerAngles.y, 180f)) > 5f;
                }
            }
            return false;
        }

        [MenuItem("Kozhikode/Stage 16/5. Inspect & Check Vehicle Models in Project", false, 175)]
        public static void InspectVehicleModels()
        {
            ExtractNestedZips(ArtVehiclesFolder);
            AssetDatabase.Refresh();
            List<string> searchRoots = new List<string>();
            if (Directory.Exists(ArtVehiclesFolder)) searchRoots.Add(ArtVehiclesFolder);
            if (Directory.Exists(PrefabVehiclesFolder)) searchRoots.Add(PrefabVehiclesFolder);

            int modelCount = 0;
            foreach (string rootDir in searchRoots)
            {
                foreach (string rawPath in Directory.GetFiles(rootDir, "*.*", SearchOption.AllDirectories))
                {
                    string path = rawPath.Replace('\\', '/');
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext == ".meta") continue;

                    if (ext == ".zip")
                    {
                        string extractedDir = $"{Path.GetDirectoryName(path).Replace('\\', '/')}/{Path.GetFileNameWithoutExtension(path)}_Extracted";
                        if (!Directory.Exists(extractedDir))
                        {
                            Debug.LogWarning($"[VehicleCheck] Unextracted archive found: {path}. Extract it first!");
                        }
                        continue;
                    }
                    if (ext == ".glb" || ext == ".gltf")
                    {
                        modelCount++;
                        Debug.LogWarning($"[VehicleCheck] {path} is {ext}. Unity needs .fbx/.obj (or glTFast). Open Blender -> File -> Import -> glTF 2.0 -> File -> Export -> FBX (.fbx) into Assets/Art/Vehicles/!");
                        continue;
                    }
                    if (ext == ".blend")
                    {
                        Debug.LogWarning($"[VehicleCheck] {path} is a raw .blend file. Save .blend in BlenderSource/ and export .fbx into Assets/Art/Vehicles/ for best reliability.");
                        continue;
                    }

                    if (ext != ".fbx" && ext != ".obj" && ext != ".dae") continue;

                    modelCount++;
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (asset == null)
                    {
                        Debug.LogError($"[VehicleCheck] Could not load model asset: {path}");
                        continue;
                    }

                    AnalyzeLoadedModel(path, asset);
                }
            }

            if (modelCount == 0)
            {
                Debug.LogWarning("[VehicleCheck] No .fbx/.obj/.glb models found in Assets/Art/Vehicles or Assets/Prefabs/Vehicles. Click into Unity after unzipping so it imports, or check the folder path.");
            }
            else
            {
                Debug.Log($"[VehicleCheck] Finished checking {modelCount} model file(s). Look above for triangle count, size, URP material status, and wheel names!");
            }
        }

        [MenuItem("Kozhikode/Stage 16/6. Auto-Fit Selected (or Maruti 800) Model onto Sedan", false, 176)]
        public static void AutoFitModelOntoSedan()
        {
            ExtractNestedZips(ArtVehiclesFolder);
            AssetDatabase.Refresh();
            string modelPath = FindTargetModelPath();
            if (string.IsNullOrEmpty(modelPath))
            {
                Debug.LogWarning("[VehicleFitter] No downloaded .fbx/.obj vehicle model found! Click your Maruti 800 .fbx/.obj in the Project window and run this menu item again (if it is a .glb file, export it as .fbx from Blender first).");
                return;
            }

            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer != null && importer.addCollider)
            {
                importer.addCollider = false;
                importer.SaveAndReimport();
            }

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null)
            {
                Debug.LogError($"[VehicleFitter] Failed to load model at {modelPath}");
                return;
            }

            const string sedanPrefabPath = PrefabVehiclesFolder + "/Kozhikode_Sedan_Car.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sedanPrefabPath) == null)
            {
                Stage8VehicleSetupEditor.SpawnStarterVehicles();
            }

            EnsureFolder(ImportedMatsFolder);

            GameObject root = PrefabUtility.LoadPrefabContents(sedanPrefabPath);
            FitModelIntoSedanRoot(root, modelAsset, modelPath);
            PrefabUtility.SaveAsPrefabAsset(root, sedanPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);

            foreach (KeralaVehicleController ctrl in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (PrefabUtility.IsPartOfPrefabInstance(ctrl.gameObject)) continue;
                string vn = ctrl.VehicleName.ToLowerInvariant();
                if (vn.Contains("sedan") || vn.Contains("ambassador") || vn.Contains("maruti") || ctrl.gameObject.name.Contains("Sedan"))
                {
                    FitModelIntoSedanRoot(ctrl.gameObject, modelAsset, modelPath);
                    EditorUtility.SetDirty(ctrl.gameObject);
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[VehicleFitter] Fitted '{Path.GetFileName(modelPath)}' onto Kozhikode_Sedan_Car (Player + AI Sedan Traffic)! Press Play (Ctrl+P) and drive with F.");
        }

        public static void FlipFittedSedan180()
        {
            const string sedanPrefabPath = PrefabVehiclesFolder + "/Kozhikode_Sedan_Car.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(sedanPrefabPath) != null)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(sedanPrefabPath);
                FlipRootVisuals180(root);
                PrefabUtility.SaveAsPrefabAsset(root, sedanPrefabPath);
                PrefabUtility.UnloadPrefabContents(root);
            }

            foreach (KeralaVehicleController ctrl in Object.FindObjectsByType<KeralaVehicleController>())
            {
                if (PrefabUtility.IsPartOfPrefabInstance(ctrl.gameObject)) continue;
                string vn = ctrl.VehicleName.ToLowerInvariant();
                if (vn.Contains("sedan") || vn.Contains("ambassador") || vn.Contains("maruti") || ctrl.gameObject.name.Contains("Sedan"))
                {
                    FlipRootVisuals180(ctrl.gameObject);
                    EditorUtility.SetDirty(ctrl.gameObject);
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[VehicleFitter] Flipped Sedan visuals & wheel bindings 180°! Press Play (Ctrl+P) to check.");
        }

        private static void FlipRootVisuals180(GameObject root)
        {
            Transform visuals = root.transform.Find("Visuals");
            if (visuals == null) return;

            foreach (Transform child in visuals)
            {
                child.localPosition = new Vector3(-child.localPosition.x, child.localPosition.y, -child.localPosition.z);
                child.localRotation = Quaternion.Euler(0f, 180f, 0f) * child.localRotation;
            }

            KeralaVehicleController ctrl = root.GetComponent<KeralaVehicleController>();
            if (ctrl == null) return;

            SerializedObject so = new SerializedObject(ctrl);
            SerializedProperty wheelsProp = so.FindProperty("wheels");
            List<Transform> wheelVisuals = new List<Transform>();
            for (int i = 0; i < wheelsProp.arraySize; i++)
            {
                Transform wt = wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("visualTransform").objectReferenceValue as Transform;
                if (wt != null) wheelVisuals.Add(wt);
            }

            if (wheelVisuals.Count == 4)
            {
                wheelVisuals.Sort((a, b) =>
                {
                    Bounds ba = CalculateLocalBounds(root.transform, a);
                    Bounds bb = CalculateLocalBounds(root.transform, b);
                    bool aFront = ba.center.z >= 0f;
                    bool bFront = bb.center.z >= 0f;
                    if (aFront != bFront) return aFront ? -1 : 1;
                    return ba.center.x.CompareTo(bb.center.x);
                });

                for (int i = 0; i < 4; i++)
                {
                    wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("visualTransform").objectReferenceValue = wheelVisuals[i];
                    WheelCollider wc = wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("collider").objectReferenceValue as WheelCollider;
                    if (wc != null)
                    {
                        Bounds wb = CalculateLocalBounds(root.transform, wheelVisuals[i]);
                        wc.transform.localPosition = new Vector3(wb.center.x, Mathf.Max(0.24f, wb.extents.y + 0.04f), wb.center.z);
                    }
                }
                so.ApplyModifiedProperties();
            }
        }

        private static void AnalyzeLoadedModel(string path, GameObject asset)
        {
            int totalTris = 0;
            int nonUrpMats = 0;
            Bounds? combinedBounds = null;
            List<string> wheelCandidates = new List<string>();

            foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                totalTris += mf.sharedMesh.triangles.Length / 3;
            }

            foreach (Renderer r in asset.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || !m.shader.name.Contains("Universal Render Pipeline"))
                    {
                        nonUrpMats++;
                    }
                }
            }
            combinedBounds = CalculateLocalBounds(asset.transform, asset.transform);

            foreach (Transform t in asset.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre") || n.Contains("rim"))
                {
                    wheelCandidates.Add(t.name);
                }
            }

            Vector3 sz = combinedBounds.HasValue ? combinedBounds.Value.size : Vector3.zero;
            string polyNote = totalTris > 45000 ? "HIGH POLY (consider Decimate in Blender for 8GB RAM)" : "Game-ready polycount";
            string sizeNote = (sz.magnitude < 0.8f || sz.magnitude > 12f) ? "NEEDS SCALE FIX (Auto-Fit will resize)" : "Good real-world scale";
            string matNote = nonUrpMats > 0 ? $"{nonUrpMats} non-URP material(s) (will look pink until converted)" : "URP-ready materials";
            string wheelNote = wheelCandidates.Count > 0 ? string.Join(", ", wheelCandidates.GetRange(0, Mathf.Min(8, wheelCandidates.Count))) : "None detected by name";

            Debug.Log($"[VehicleCheck] {path}\n" +
                      $"   Tris: {totalTris:N0} ({polyNote})  |  Size: {sz.x:F2}m x {sz.y:F2}m x {sz.z:F2}m ({sizeNote})\n" +
                      $"   Materials: {matNote}  |  Wheel objects: {wheelNote}");
        }

        private static string FindTargetModelPath()
        {
            if (Selection.activeObject != null)
            {
                string selPath = AssetDatabase.GetAssetPath(Selection.activeObject);
                string ext = Path.GetExtension(selPath).ToLowerInvariant();
                if (ext == ".fbx" || ext == ".obj" || ext == ".dae")
                {
                    return selPath;
                }
            }

            List<string> candidates = new List<string>();
            foreach (string folder in new[] { ArtVehiclesFolder, PrefabVehiclesFolder })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string raw in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
                {
                    string p = raw.Replace('\\', '/');
                    string ext = Path.GetExtension(p).ToLowerInvariant();
                    if (ext == ".fbx" || ext == ".obj" || ext == ".dae")
                    {
                        candidates.Add(p);
                    }
                }
            }

            foreach (string p in candidates)
            {
                string lower = p.ToLowerInvariant();
                if (lower.Contains("maruti") || lower.Contains("800") || lower.Contains("suzuki")) return p;
            }
            foreach (string p in candidates)
            {
                if (!p.ToLowerInvariant().Contains("ambassador")) return p;
            }
            return candidates.Count > 0 ? candidates[0] : null;
        }

        private static void FitModelIntoSedanRoot(GameObject root, GameObject modelAsset, string modelPath)
        {
            Transform oldVisuals = root.transform.Find("Visuals");
            if (oldVisuals != null) Object.DestroyImmediate(oldVisuals.gameObject);

            GameObject visualsGo = new GameObject("Visuals");
            visualsGo.transform.SetParent(root.transform, false);

            GameObject modelInst = Object.Instantiate(modelAsset, visualsGo.transform);
            modelInst.name = Path.GetFileNameWithoutExtension(modelPath);
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;

            // Remove any mesh colliders on imported visual meshes so WheelColliders work cleanly.
            foreach (Collider col in modelInst.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            // Fix non-URP / Standard materials -> URP Lit editable copies (+ match Sketchfab textures/ folder).
            ConvertMaterialsToUrp(modelInst, Path.GetFileNameWithoutExtension(modelPath), modelPath);

            // Strip oversized Sketchfab ground AO / shadow planes before measuring car bounds!
            RemoveGroundShadowPlanes(modelInst, visualsGo.transform);

            string lowerName = modelPath.ToLowerInvariant();
            bool isCompact800 = lowerName.Contains("800") || lowerName.Contains("maruti");
            float yaw = 0f;

            // Measure world-aligned local bounds inside root.
            Bounds b = CalculateLocalBounds(visualsGo.transform, modelInst.transform);
            if (b.size.x > b.size.z * 1.25f)
            {
                // Model was authored sideways along X; rotate 90 deg so length aligns with Z.
                yaw += 90f;
            }
            if (isCompact800)
            {
                // Maruti 800 Sketchfab FBX is authored facing -Z; flip 180 deg to face +Z forward.
                yaw += 180f;
            }

            if (Mathf.Abs(yaw) > 0.1f)
            {
                modelInst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                b = CalculateLocalBounds(visualsGo.transform, modelInst.transform);
                Debug.Log($"[VehicleFitter] Oriented model by Y={yaw:F0}° so front aligns with +Z.");
            }

            // Maruti 800 GTA-balanced scale (~3.75m long); larger sedans (~4.15m).
            float targetLength = isCompact800 ? 3.75f : 4.15f;

            float currentLength = Mathf.Max(0.001f, b.size.z);
            float scaleFactor = targetLength / currentLength;
            modelInst.transform.localScale = Vector3.one * scaleFactor;

            b = CalculateLocalBounds(visualsGo.transform, modelInst.transform);
            // Center X and Z, sit bottom of tires at Y = 0.04m.
            modelInst.transform.localPosition = new Vector3(-b.center.x, -b.min.y + 0.04f, -b.center.z);

            // Fit root BoxCollider cleanly around the scaled body.
            b = CalculateLocalBounds(visualsGo.transform, modelInst.transform);
            Debug.Log($"[VehicleFitter] True Fitted Car Size: {b.size.x:F2}m (W) x {b.size.y:F2}m (H) x {b.size.z:F2}m (L), scale={scaleFactor:F3}");
            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.center = new Vector3(0f, b.min.y + b.size.y * 0.56f, 0f);
                box.size = new Vector3(Mathf.Clamp(b.size.x * 0.96f, 1.35f, 2.2f), Mathf.Clamp(b.size.y * 0.68f, 0.7f, 1.4f), Mathf.Clamp(b.size.z * 0.98f, 3.0f, 4.8f));
            }

            // Detect 4 wheel transforms and align WheelColliders if matched cleanly.
            List<Transform> detectedWheels = FindFourWheelTransforms(modelInst.transform);
            KeralaVehicleController ctrl = root.GetComponent<KeralaVehicleController>();
            if (ctrl != null)
            {
                SerializedObject so = new SerializedObject(ctrl);
                so.FindProperty("vehicleName").stringValue = isCompact800 ? "Maruti 800" : Path.GetFileNameWithoutExtension(modelPath);
                SerializedProperty wheelsProp = so.FindProperty("wheels");

                if (detectedWheels.Count == 4)
                {
                    for (int i = 0; i < 4 && i < wheelsProp.arraySize; i++)
                    {
                        Transform wVisual = detectedWheels[i];
                        Bounds wb = CalculateLocalBounds(root.transform, wVisual);

                        // Wrap in a centered pivot at the wheel's true geometric center so rotation never wobbles.
                        Transform wheelPivot = wVisual;
                        if (Vector3.Distance(root.transform.InverseTransformPoint(wVisual.position), wb.center) > 0.06f)
                        {
                            GameObject pivotGo = new GameObject($"WheelPivot_{i}");
                            pivotGo.transform.SetParent(visualsGo.transform, false);
                            pivotGo.transform.localPosition = wb.center;
                            wVisual.SetParent(pivotGo.transform, true);
                            wheelPivot = pivotGo.transform;
                        }

                        wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("visualTransform").objectReferenceValue = wheelPivot;

                        WheelCollider wc = wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("collider").objectReferenceValue as WheelCollider;
                        if (wc != null)
                        {
                            Vector3 wcPos = wb.center;
                            wc.transform.localPosition = new Vector3(wcPos.x, Mathf.Max(0.24f, wb.extents.y + 0.04f), wcPos.z);
                            wc.radius = Mathf.Clamp(wb.extents.y, 0.20f, 0.42f);
                        }
                    }
                    Debug.Log("[VehicleFitter] Auto-detected and centered all 4 wheels + WheelColliders!");
                }
                else
                {
                    // Fallback: clear broken visualTransform refs so car still drives without null warnings.
                    for (int i = 0; i < wheelsProp.arraySize; i++)
                    {
                        wheelsProp.GetArrayElementAtIndex(i).FindPropertyRelative("visualTransform").objectReferenceValue = null;
                    }
                    Debug.LogWarning($"[VehicleFitter] Found {detectedWheels.Count} wheel objects by name/position; car body fitted cleanly, and you can manually assign the 4 wheel objects into KeralaVehicleController -> Wheels if separate.");
                }
                so.ApplyModifiedProperties();
            }

            // Re-wire headlights / taillights by name if present.
            KeralaVehiclePolish polish = root.GetComponent<KeralaVehiclePolish>();
            if (polish != null)
            {
                List<Renderer> heads = new List<Renderer>();
                List<Renderer> tails = new List<Renderer>();
                foreach (Renderer r in visualsGo.GetComponentsInChildren<Renderer>(true))
                {
                    string rn = r.gameObject.name.ToLowerInvariant();
                    if (rn.Contains("headlight") || rn.Contains("head_light")) heads.Add(r);
                    else if (rn.Contains("taillight") || rn.Contains("tail_light") || rn.Contains("brakelight")) tails.Add(r);
                }

                SerializedObject pSo = new SerializedObject(polish);
                SetRendererList(pSo.FindProperty("headlightRenderers"), heads);
                SetRendererList(pSo.FindProperty("taillightRenderers"), tails);
                pSo.ApplyModifiedProperties();
            }
        }

        private static void RemoveGroundShadowPlanes(GameObject modelInst, Transform spaceRoot)
        {
            List<GameObject> toDestroy = new List<GameObject>();
            foreach (MeshFilter mf in modelInst.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                string objName = mf.gameObject.name.ToLowerInvariant();
                bool badName = objName.Contains("ground_ao") || objName.Contains("shadow") || objName.Contains("groundplane");

                Renderer r = mf.GetComponent<Renderer>();
                bool badMat = false;
                if (r != null)
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        string mn = m.name.ToLowerInvariant();
                        Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                        string tn = tex != null ? tex.name.ToLowerInvariant() : string.Empty;
                        if (mn.Contains("ground_ao") || mn.Contains("shadow") || tn.Contains("ground_ao"))
                        {
                            badMat = true;
                            break;
                        }
                    }
                }

                Bounds mb = CalculateLocalBounds(spaceRoot, mf.transform);
                bool flatFloorQuad = mb.size.y < 0.06f && Mathf.Max(mb.size.x, mb.size.z) > 4.2f;

                if (badName || badMat || flatFloorQuad)
                {
                    toDestroy.Add(mf.gameObject);
                }
            }

            foreach (GameObject go in toDestroy)
            {
                if (go != null && go != modelInst)
                {
                    Debug.Log($"[VehicleFitter] Removed oversized Sketchfab ground/shadow plane '{go.name}' before sizing.");
                    Object.DestroyImmediate(go);
                }
            }
        }

        private static List<Transform> FindFourWheelTransforms(Transform modelRoot)
        {
            List<Transform> candidates = CollectWheelCandidates(modelRoot, includeRims: false);
            if (candidates.Count != 4)
            {
                List<Transform> rimCandidates = CollectWheelCandidates(modelRoot, includeRims: true);
                if (rimCandidates.Count == 4) candidates = rimCandidates;
            }

            if (candidates.Count != 4) return candidates;

            // Sort into FL (-X, +Z), FR (+X, +Z), RL (-X, -Z), RR (+X, -Z).
            candidates.Sort((a, b) =>
            {
                Bounds ba = CalculateLocalBounds(modelRoot.parent, a);
                Bounds bb = CalculateLocalBounds(modelRoot.parent, b);
                bool aFront = ba.center.z >= 0f;
                bool bFront = bb.center.z >= 0f;
                if (aFront != bFront) return aFront ? -1 : 1;
                return ba.center.x.CompareTo(bb.center.x);
            });
            return candidates;
        }

        private static List<Transform> CollectWheelCandidates(Transform modelRoot, bool includeRims)
        {
            List<Transform> candidates = new List<Transform>();
            foreach (Transform t in modelRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t == modelRoot) continue;
                string n = t.name.ToLowerInvariant();
                bool match = includeRims
                    ? n.Contains("rim")
                    : (n.Contains("wheel") || n.Contains("tire") || n.Contains("tyre"));

                if (match && !n.Contains("steering") && !n.Contains("dummy") && t.GetComponentInChildren<Renderer>(true) != null)
                {
                    bool parentAlreadyPicked = false;
                    foreach (Transform prev in candidates)
                    {
                        if (t.IsChildOf(prev)) { parentAlreadyPicked = true; break; }
                    }
                    if (!parentAlreadyPicked) candidates.Add(t);
                }
            }
            return candidates;
        }

        private static void ConvertMaterialsToUrp(GameObject instance, string modelTag, string modelPath)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            Dictionary<string, Texture2D> availableTextures = CollectNearbyTextures(modelPath);
            Dictionary<Material, Material> cache = new Dictionary<Material, Material>();
            int matIdx = 0;

            foreach (Renderer r in instance.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    if (src != null && src.shader != null && src.shader.name.Contains("Universal Render Pipeline"))
                    {
                        continue;
                    }

                    if (src != null && cache.TryGetValue(src, out Material cached))
                    {
                        mats[i] = cached;
                        changed = true;
                        continue;
                    }

                    string safeName = $"{modelTag}_Mat_{matIdx++}";
                    if (src != null && !string.IsNullOrEmpty(src.name))
                    {
                        string cleanSrc = src.name;
                        foreach (char bad in Path.GetInvalidFileNameChars()) cleanSrc = cleanSrc.Replace(bad, '_');
                        safeName = $"{modelTag}_{cleanSrc}_{matIdx}";
                    }

                    string matPath = $"{ImportedMatsFolder}/{safeName}.mat";
                    Material urpMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (urpMat == null)
                    {
                        urpMat = new Material(urpLit);
                        if (src != null)
                        {
                            if (src.HasProperty("_Color")) urpMat.SetColor("_BaseColor", src.GetColor("_Color"));
                            if (src.HasProperty("_MainTex") && src.GetTexture("_MainTex") != null)
                            {
                                urpMat.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
                            }
                            if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null)
                            {
                                urpMat.SetTexture("_BumpMap", src.GetTexture("_BumpMap"));
                                urpMat.EnableKeyword("_NORMALMAP");
                            }
                            if (src.HasProperty("_Metallic")) urpMat.SetFloat("_Metallic", src.GetFloat("_Metallic"));
                            if (src.HasProperty("_Glossiness")) urpMat.SetFloat("_Smoothness", src.GetFloat("_Glossiness"));
                        }

                        if (urpMat.GetTexture("_BaseMap") == null && src != null && !string.IsNullOrEmpty(src.name))
                        {
                            Texture2D matched = MatchTextureByName(src.name, availableTextures);
                            if (matched != null)
                            {
                                urpMat.SetTexture("_BaseMap", matched);
                                urpMat.SetColor("_BaseColor", Color.white);
                            }
                            else if (src.name.ToLowerInvariant().Contains("glass") || src.name.ToLowerInvariant().Contains("window"))
                            {
                                urpMat.SetColor("_BaseColor", new Color(0.14f, 0.22f, 0.28f, 1f));
                                urpMat.SetFloat("_Smoothness", 0.88f);
                            }
                        }
                        AssetDatabase.CreateAsset(urpMat, matPath);
                    }

                    if (src != null) cache[src] = urpMat;
                    mats[i] = urpMat;
                    changed = true;
                }

                if (changed) r.sharedMaterials = mats;
            }
        }

        private static void ExtractNestedZips(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string rawZip in Directory.GetFiles(folder, "*.zip", SearchOption.AllDirectories))
            {
                string zipPath = rawZip.Replace('\\', '/');
                string dir = Path.GetDirectoryName(zipPath).Replace('\\', '/');
                string baseName = Path.GetFileNameWithoutExtension(zipPath);
                string destDir = $"{dir}/{baseName}_Extracted";
                if (Directory.Exists(destDir) && Directory.GetFiles(destDir, "*.*", SearchOption.AllDirectories).Length > 0)
                {
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(destDir);
                    ZipFile.ExtractToDirectory(zipPath, destDir);
                    Debug.Log($"[VehicleFitter] Extracted archive '{Path.GetFileName(zipPath)}' -> {destDir}");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[VehicleFitter] Could not extract '{zipPath}': {ex.Message}");
                }
            }
        }

        private static Dictionary<string, Texture2D> CollectNearbyTextures(string modelPath)
        {
            Dictionary<string, Texture2D> map = new Dictionary<string, Texture2D>();
            string dir = Path.GetDirectoryName(modelPath)?.Replace('\\', '/');
            for (int up = 0; up < 3 && !string.IsNullOrEmpty(dir); up++)
            {
                string texDir = $"{dir}/textures";
                if (Directory.Exists(texDir))
                {
                    foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
                    {
                        string p = AssetDatabase.GUIDToAssetPath(guid);
                        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                        if (tex != null)
                        {
                            string key = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                            if (!map.ContainsKey(key)) map[key] = tex;
                        }
                    }
                    break;
                }
                dir = Path.GetDirectoryName(dir)?.Replace('\\', '/');
            }
            return map;
        }

        private static Texture2D MatchTextureByName(string matName, Dictionary<string, Texture2D> texMap)
        {
            if (texMap.Count == 0 || string.IsNullOrEmpty(matName)) return null;
            string low = matName.ToLowerInvariant().Replace("material", "").Trim('_', ' ', '.');
            if (texMap.TryGetValue(low, out Texture2D exact)) return exact;

            string[] tokens = low.Split(new[] { '_', '-', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var kvp in texMap)
            {
                if (!string.IsNullOrEmpty(low) && kvp.Key.Contains(low)) return kvp.Value;
                foreach (string tok in tokens)
                {
                    if (tok.Length >= 3 && kvp.Key.StartsWith(tok)) return kvp.Value;
                }
            }
            return null;
        }

        private static Bounds CalculateLocalBounds(Transform spaceRoot, Transform target)
        {
            Bounds? combined = null;
            Matrix4x4 worldToLocal = spaceRoot.worldToLocalMatrix;

            foreach (MeshFilter mf in target.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = worldToLocal * mf.transform.localToWorldMatrix;

                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 pt = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!combined.HasValue) combined = new Bounds(pt, Vector3.zero);
                    else
                    {
                        Bounds b = combined.Value;
                        b.Encapsulate(pt);
                        combined = b;
                    }
                }
            }

            return combined ?? new Bounds(Vector3.zero, Vector3.one);
        }

        private static Bounds Encapsulate(Bounds a, Bounds b)
        {
            a.Encapsulate(b.min);
            a.Encapsulate(b.max);
            return a;
        }

        private static void SetRendererList(SerializedProperty prop, List<Renderer> list)
        {
            if (prop == null) return;
            prop.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
