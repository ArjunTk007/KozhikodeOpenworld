using System;
using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Automatically configures Mixamo character &amp; animation FBXs in Assets/Art/Player as Humanoid,
    /// builds Kozhikode_Player_Animator.controller (Idle/Walk/Run blend tree, Jump, Aim, Punch, Bike),
    /// and equips Player_Kozhikode cleanly while keeping all existing gameplay components intact.
    /// </summary>
    [InitializeOnLoad]
    public static class Stage22PlayerHumanoidSetup
    {
        private const string PlayerArtFolder = "Assets/Art/Player";
        private const string ControllerPath = PlayerArtFolder + "/Kozhikode_Player_Animator.controller";

        static Stage22PlayerHumanoidSetup()
        {
            EditorApplication.delayCall += () =>
            {
                // Never replace an existing controller or rebuild a live character on recompilation.
                if (!File.Exists(ControllerPath) && GameObject.Find("Player_Kozhikode"))
                    SetupMixamoPlayer();
            };
        }

        [MenuItem("Kozhikode/Setup Mixamo Player Character & Animations")]
        public static void SetupMixamoPlayer()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!AssetDatabase.IsValidFolder(PlayerArtFolder)) return;

            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { PlayerArtFolder });
            if (modelGuids.Length == 0) return;

            string charPath = null;
            var animPaths = new List<string>();

            for (int i = 0; i < modelGuids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;

                bool hasMesh = go.GetComponentInChildren<SkinnedMeshRenderer>(true) != null
                            || go.GetComponentInChildren<MeshRenderer>(true) != null;
                if (hasMesh && (charPath == null || p.ToLowerInvariant().Contains("character") || p.ToLowerInvariant().Contains("t-pose")))
                {
                    charPath = p;
                }
                else
                {
                    animPaths.Add(p);
                }
            }

            if (string.IsNullOrEmpty(charPath))
            {
                Debug.LogWarning("[PlayerAnimatorSetup] Found FBXs in Assets/Art/Player, but none with a character SkinnedMeshRenderer (make sure character uses 'With Skin').");
                return;
            }

            // 1. Configure character FBX as Humanoid & extract embedded Mixamo textures
            Directory.CreateDirectory(PlayerArtFolder + "/Textures");
            Directory.CreateDirectory(PlayerArtFolder + "/Materials");

            ModelImporter charImporter = AssetImporter.GetAtPath(charPath) as ModelImporter;
            if (charImporter != null)
            {
                bool needsReimport = false;
                if (charImporter.animationType != ModelImporterAnimationType.Human)
                {
                    charImporter.animationType = ModelImporterAnimationType.Human;
                    charImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    needsReimport = true;
                }
                if (needsReimport) charImporter.SaveAndReimport();

                try
                {
                    if (charImporter.ExtractTextures(PlayerArtFolder + "/Textures"))
                    {
                        AssetDatabase.Refresh();
                    }
                }
                catch { /* ignore if no embedded textures */ }
            }

            Avatar charAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(charPath);
            if (charAvatar == null)
            {
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(charPath))
                {
                    if (sub is Avatar av) { charAvatar = av; break; }
                }
            }

            // 2. Configure animation FBXs as Humanoid copying charAvatar + loop flags
            AnimationClip idleClip = null, walkClip = null, runClip = null, jumpClip = null;
            AnimationClip pistolClip = null, rifleClip = null, punchClip = null, bikeClip = null;

            foreach (string ap in animPaths)
            {
                string low = Path.GetFileNameWithoutExtension(ap).ToLowerInvariant();
                bool shouldLoop = !low.Contains("jump") && !low.Contains("punch");

                ModelImporter imp = AssetImporter.GetAtPath(ap) as ModelImporter;
                if (imp != null)
                {
                    bool dirty = false;
                    if (imp.animationType != ModelImporterAnimationType.Human)
                    {
                        imp.animationType = ModelImporterAnimationType.Human;
                        dirty = true;
                    }
                    if (charAvatar != null && imp.sourceAvatar != charAvatar)
                    {
                        imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                        imp.sourceAvatar = charAvatar;
                        dirty = true;
                    }

                    ModelImporterClipAnimation[] activeClips = (imp.clipAnimations != null && imp.clipAnimations.Length > 0)
                        ? imp.clipAnimations
                        : imp.defaultClipAnimations;
                    if (activeClips != null && activeClips.Length > 0 && activeClips[0].loopTime != shouldLoop)
                    {
                        activeClips[0].loopTime = shouldLoop;
                        imp.clipAnimations = activeClips;
                        dirty = true;
                    }

                    if (dirty) imp.SaveAndReimport();
                }

                AnimationClip clip = LoadFirstClip(ap);
                if (clip == null) continue;

                if (low.Contains("pistol")) pistolClip = clip;
                else if (low.Contains("rifle")) rifleClip = clip;
                else if (low.Contains("walk")) walkClip = clip;
                else if (low.Contains("run")) runClip = clip;
                else if (low.Contains("jump")) jumpClip = clip;
                else if (low.Contains("punch")) punchClip = clip;
                else if (low.Contains("bike") || low.Contains("sit") || low.Contains("driv")) bikeClip = clip;
                else if (low.Contains("idle")) idleClip = clip;
            }

            if (idleClip == null)
            {
                Debug.LogWarning("[PlayerAnimatorSetup] Missing Idle clip in Assets/Art/Player.");
                return;
            }

            // Fallbacks for missing optional clips
            if (walkClip == null) walkClip = idleClip;
            if (runClip == null) runClip = walkClip;
            if (pistolClip == null) pistolClip = idleClip;
            if (rifleClip == null) rifleClip = pistolClip;
            if (bikeClip == null) bikeClip = idleClip;

            // 3. Build AnimatorController
            AnimatorController controller = BuildAnimatorController(idleClip, walkClip, runClip, jumpClip, pistolClip, rifleClip, punchClip, bikeClip);

            // 4. Attach character onto Player_Kozhikode cleanly
            GameObject player = GameObject.Find("Player_Kozhikode");
            if (player == null) return;

            Transform existingVis = player.transform.Find("HumanoidVisuals");
            if (existingVis != null) Object.DestroyImmediate(existingVis.gameObject);

            // Disable ALL old blocky character renderers & their GameObjects under Player_Kozhikode (keep weapon meshes & root intact).
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                if (r.gameObject.name.Contains("Weapon") || IsUnderWeaponHolder(r.transform)) continue;
                r.enabled = false;
                if (r.gameObject != player)
                {
                    r.gameObject.SetActive(false);
                }
            }

            GameObject charAsset = AssetDatabase.LoadAssetAtPath<GameObject>(charPath);
            GameObject vis = Object.Instantiate(charAsset);
            vis.name = "HumanoidVisuals";
            vis.transform.SetParent(player.transform, false);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;

            NormalizeCharacterHeight(vis, 1.78f);
            UpgradeUrpMaterials(vis, charPath);

            // Disable old blocky procedural animator
            PlayerProceduralAnimator oldProc = player.GetComponent<PlayerProceduralAnimator>();
            if (oldProc != null) oldProc.enabled = false;

            Animator anim = vis.GetComponent<Animator>();
            if (anim == null) anim = vis.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            if (charAvatar != null) anim.avatar = charAvatar;
            anim.applyRootMotion = false;

            PlayerHumanoidAnimatorBridge bridge = player.GetComponent<PlayerHumanoidAnimatorBridge>();
            if (bridge == null) bridge = player.AddComponent<PlayerHumanoidAnimatorBridge>();
            SerializedObject bridgeSo = new SerializedObject(bridge);
            bridgeSo.FindProperty("animator").objectReferenceValue = anim;
            bridgeSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(player);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log("[PlayerAnimatorSetup] Mixamo Humanoid character & AnimatorController wired onto Player_Kozhikode!");
        }

        private static bool IsUnderWeaponHolder(Transform t)
        {
            while (t != null)
            {
                if (t.name.Contains("Weapon")) return true;
                t = t.parent;
            }
            return false;
        }

        private static AnimationClip LoadFirstClip(string fbxPath)
        {
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }
            return null;
        }

        private static AnimatorController BuildAnimatorController(
            AnimationClip idle, AnimationClip walk, AnimationClip run,
            AnimationClip jump, AnimationClip pistol, AnimationClip rifle,
            AnimationClip punch, AnimationClip bike)
        {
            if (File.Exists(Path.GetFullPath(ControllerPath)))
            {
                return AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            }

            AnimatorController ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("IsAiming", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("WeaponSlot", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("IsOnBike", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

            // Locomotion Blend Tree (useAutomaticThresholds MUST be false so 0=Idle, 1=Walk, 2=Run hold exact values)
            AnimatorState locoState = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.name = "LocomotionTree";
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);
            tree.AddChild(run, 2f);
            sm.defaultState = locoState;
            // One complete cycle per 1.55 m walking or 3.10 m sprinting.
            var clips = tree.children;
            clips[1].timeScale = walk.length * 2f / 1.55f;
            clips[2].timeScale = run.length * 7.5f / 3.10f;
            tree.children = clips;
            locoState.iKOnFeet = true;
            ctrl.AddParameter(new AnimatorControllerParameter {
                name = "GaitRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f
            });
            locoState.speedParameter = "GaitRate";
            locoState.speedParameterActive = true;

            // Jump
            if (jump != null)
            {
                AnimatorState jumpState = sm.AddState("Jump");
                jumpState.motion = jump;
                ctrl.AddParameter("JumpPhase", AnimatorControllerParameterType.Float);
                jumpState.timeParameter = "JumpPhase";
                jumpState.timeParameterActive = true;
                AnimatorStateTransition toJump = locoState.AddTransition(jumpState);
                toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
                toJump.duration = 0.072f;
                toJump.offset = 0f;
                toJump.hasExitTime = false;

                AnimatorStateTransition fromJump = jumpState.AddTransition(locoState);
                fromJump.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                fromJump.duration = 0.115f;
                fromJump.hasExitTime = false;
            }

            // Keep locomotion and weapon handling independent.
            var mask = new AvatarMask { name = "Upper body" };
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; ++i)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
            foreach (var part in new[] { AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers })
                mask.SetHumanoidBodyPartActive(part, true);
            AssetDatabase.AddObjectToAsset(mask, ctrl);
            ctrl.AddLayer("Aim");
            var layers = ctrl.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 0f;
            ctrl.layers = layers;
            var upper = layers[1].stateMachine;
            var pistolState = upper.AddState("PistolAim");
            pistolState.motion = pistol;
            upper.defaultState = pistolState;
            var rifleState = upper.AddState("RifleAim");
            rifleState.motion = rifle;
            var toRifle = pistolState.AddTransition(rifleState);
            toRifle.AddCondition(AnimatorConditionMode.Equals, 2, "WeaponSlot");
            var toPistol = rifleState.AddTransition(pistolState);
            toPistol.AddCondition(AnimatorConditionMode.NotEqual, 2, "WeaponSlot");
            toRifle.hasExitTime = toPistol.hasExitTime = false;
            toRifle.duration = toPistol.duration = .12f;

            // Punch
            if (punch != null)
            {
                AnimatorState punchState = sm.AddState("Punch");
                punchState.motion = punch;
                AnimatorStateTransition toPunch = sm.AddAnyStateTransition(punchState);
                toPunch.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                toPunch.canTransitionToSelf = false;
                toPunch.duration = 0.08f;
                toPunch.hasExitTime = false;

                AnimatorStateTransition fromPunch = punchState.AddTransition(locoState);
                fromPunch.hasExitTime = true;
                fromPunch.exitTime = 0.85f;
                fromPunch.duration = 0.12f;
            }

            // Bike Sit
            AnimatorState bikeState = sm.AddState("BikeSit");
            bikeState.motion = bike;
            AnimatorStateTransition toBike = sm.AddAnyStateTransition(bikeState);
            toBike.AddCondition(AnimatorConditionMode.If, 0f, "IsOnBike");
            toBike.canTransitionToSelf = false;
            toBike.duration = 0.15f;
            toBike.hasExitTime = false;

            AnimatorStateTransition fromBike = bikeState.AddTransition(locoState);
            fromBike.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsOnBike");
            fromBike.duration = 0.15f;
            fromBike.hasExitTime = false;

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        private static void NormalizeCharacterHeight(GameObject vis, float targetHeight)
        {
            Renderer[] rends = vis.GetComponentsInChildren<Renderer>(true);
            if (rends.Length == 0) return;
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

            if (b.size.y > 0.01f)
            {
                float scale = targetHeight / b.size.y;
                vis.transform.localScale = Vector3.one * scale;
            }
        }

        private static void UpgradeUrpMaterials(GameObject vis, string charPath)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (urpLit == null) return;

            // Find any extracted Mixamo textures in Assets/Art/Player/Textures (e.g., Ch06_1001_Diffuse, Normal, Glossiness/Specular).
            Texture2D diffuseTex = null;
            Texture2D normalTex = null;
            string texDir = PlayerArtFolder + "/Textures";
            if (AssetDatabase.IsValidFolder(texDir))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    string low = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                    if (low.Contains("normal")) normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    else if (low.Contains("diffuse") || low.Contains("albedo") || low.Contains("color") || diffuseTex == null)
                    {
                        diffuseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    }
                }
            }

            if (diffuseTex == null)
            {
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(charPath))
                {
                    if (sub is Texture2D subTex)
                    {
                        string low = subTex.name.ToLowerInvariant();
                        if (low.Contains("normal")) normalTex = subTex;
                        else if (low.Contains("diffuse") || low.Contains("albedo") || low.Contains("color") || diffuseTex == null)
                        {
                            diffuseTex = subTex;
                        }
                    }
                }
            }

            foreach (Renderer r in vis.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                bool changed = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    string matName = src != null ? src.name : $"PlayerMat_{i}";
                    string savedPath = $"{PlayerArtFolder}/Materials/{matName}.mat";
                    Material urpMat = AssetDatabase.LoadAssetAtPath<Material>(savedPath);
                    if (urpMat != null && urpMat.shader == urpLit)
                    {
                        mats[i] = urpMat;
                        changed = true;
                        continue;
                    }
                    if (urpMat == null)
                    {
                        urpMat = new Material(urpLit);
                        AssetDatabase.CreateAsset(urpMat, savedPath);
                    }
                    else if (urpMat.shader != urpLit)
                    {
                        urpMat.shader = urpLit;
                    }

                    Texture tex = (src != null && src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null)
                        ? src.GetTexture("_BaseMap")
                        : (src != null && src.mainTexture != null ? src.mainTexture : diffuseTex);

                    string tile = matName == "Ch06_body1" ? "1002" : "1001";
                    if (matName.StartsWith("Ch06_"))
                    {
                        string prefix = $"{PlayerArtFolder}/Textures/Ch06_{tile}_";
                        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Diffuse.png") ?? tex;
                        normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + "Normal.png");
                    }
                    if (tex != null) urpMat.SetTexture("_BaseMap", tex);
                    urpMat.SetColor("_BaseColor", tex != null ? Color.white : new Color(0.28f, 0.42f, 0.62f));
                    if (normalTex != null)
                    {
                        urpMat.SetTexture("_BumpMap", normalTex);
                        urpMat.EnableKeyword("_NORMALMAP");
                    }
                    urpMat.SetFloat("_Smoothness", 0.25f);
                    EditorUtility.SetDirty(urpMat);

                    mats[i] = urpMat;
                    changed = true;
                }

                if (changed) r.sharedMaterials = mats;
            }
        }
    }
}
