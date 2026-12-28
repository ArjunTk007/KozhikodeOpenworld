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
    /// Stage 14b setup: equips Player_Kozhikode with PlayerCombatController (Fists, Pistol, Rifle)
    /// and attaches DamageableTarget health/cash-drop/explosion handlers to NPC and Vehicle prefabs.
    /// </summary>
    public static class Stage14CombatSetupEditor
    {
        private const string NpcPrefabsFolder = "Assets/Prefabs/NPC";
        private const string VehiclePrefabsFolder = "Assets/Prefabs/Vehicles";

        [MenuItem("Kozhikode/Stage 14/2. Setup Combat, Weapons & Damage", false, 141)]
        public static void SetupCombatAndDamage()
        {
            GameObject player = GameObject.Find("Player_Kozhikode");
            if (player == null)
            {
                Debug.LogWarning("[KozhikodeCombat] Player_Kozhikode not found. Run Stage 6 first!");
                return;
            }

            PlayerCombatController combat = player.GetComponent<PlayerCombatController>() ?? player.AddComponent<PlayerCombatController>();
            EditorUtility.SetDirty(combat);

            int npcUpdated = 0;
            if (AssetDatabase.IsValidFolder(NpcPrefabsFolder))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { NpcPrefabsFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    AttachDamageableToPrefab(path, 60f, isVehicle: false, dropCash: true);
                    npcUpdated++;
                }
            }

            int vehUpdated = 0;
            if (AssetDatabase.IsValidFolder(VehiclePrefabsFolder))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { VehiclePrefabsFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    float hp = path.Contains("KSRTC") ? 450f : path.Contains("Police") ? 320f : 250f;
                    AttachDamageableToPrefab(path, hp, isVehicle: true, dropCash: false);
                    vehUpdated++;
                }
            }

            // Also ensure unconnected scene vehicles get DamageableTarget.
            foreach (KeralaVehicleController v in Object.FindObjectsByType<KeralaVehicleController>(FindObjectsSortMode.None))
            {
                if (v.GetComponent<DamageableTarget>() == null)
                {
                    DamageableTarget dt = v.gameObject.AddComponent<DamageableTarget>();
                    dt.Configure(250f, true, false);
                    EditorUtility.SetDirty(v.gameObject);
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log($"[KozhikodeCombat] Combat system ready! Equipped Player_Kozhikode and configured {npcUpdated} NPC prefabs & {vehUpdated} Vehicle prefabs.");
        }

        private static void AttachDamageableToPrefab(string prefabPath, float maxHp, bool isVehicle, bool dropCash)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            DamageableTarget dt = root.GetComponent<DamageableTarget>() ?? root.AddComponent<DamageableTarget>();

            SerializedObject so = new SerializedObject(dt);
            so.FindProperty("maxHealth").floatValue = maxHp;
            so.FindProperty("isVehicle").boolValue = isVehicle;
            so.FindProperty("dropCashOnDefeat").boolValue = dropCash;
            so.ApplyModifiedProperties();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
