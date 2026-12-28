using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Editor
{
    /// <summary>
    /// Sets up SaveGameManager and SafeHouseSaveSpot inside Interior_SafeHouse
    /// on --- MANAGERS ---, plus a menu utility to clear saved local progress during testing.
    /// </summary>
    public static class StageSaveAndRadioSetupEditor
    {
        [MenuItem("Kozhikode/Save/1. Setup Safe House Save", false, 145)]
        public static void SetupSaveAndRadio()
        {
            GameObject managers = GameObject.Find("--- MANAGERS ---") ?? new GameObject("--- MANAGERS ---");

            SaveGameManager saveMgr = managers.GetComponent<SaveGameManager>() ?? managers.AddComponent<SaveGameManager>();

            InteriorEnvironmentZone safeHouseZone = FindSafeHouseZone();
            if (safeHouseZone != null)
            {
                SetupSafeHouseSaveSpot(safeHouseZone.transform);
            }
            else
            {
                Debug.LogWarning("[KozhikodeSave] Interior_SafeHouse not found—run Stage 12 first if you want the physical bed save spot.");
            }

            SerializedObject sSo = new SerializedObject(saveMgr);
            if (safeHouseZone != null)
            {
                sSo.FindProperty("safeHouseZone").objectReferenceValue = safeHouseZone;
            }
            sSo.ApplyModifiedProperties();
            EditorUtility.SetDirty(saveMgr);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = managers;
            Debug.Log("[KozhikodeSave] Safe House Save/Load (G at bed / F5 / F9) ready!");
        }

        [MenuItem("Kozhikode/Save/2. Delete Local Save File (Reset Progress)", false, 146)]
        public static void DeleteLocalSaveFile()
        {
            string savePath = Path.Combine(Application.persistentDataPath, "kozhikode_save.json");
            if (File.Exists(savePath))
            {
                File.Delete(savePath);
                Debug.Log($"[KozhikodeSave] Deleted save file at: {savePath}");
            }
            else
            {
                Debug.Log($"[KozhikodeSave] No save file found at: {savePath}");
            }
        }

        private static InteriorEnvironmentZone FindSafeHouseZone()
        {
            foreach (InteriorEnvironmentZone zone in Resources.FindObjectsOfTypeAll<InteriorEnvironmentZone>())
            {
                if (zone.gameObject.scene.IsValid() && zone.gameObject.name == "Interior_SafeHouse")
                {
                    return zone;
                }
            }
            return null;
        }

        private static void SetupSafeHouseSaveSpot(Transform safeHouseRoot)
        {
            Transform old = safeHouseRoot.Find("SafeHouse_SaveSpot");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject spot = new GameObject("SafeHouse_SaveSpot");
            spot.transform.SetParent(safeHouseRoot, false);
            // Place right beside the BedFrame inside Interior_SafeHouse.
            spot.transform.localPosition = new Vector3(-1.55f, 0.85f, 2.3f);

            GameObject icon = GameObject.CreatePrimitive(PrimitiveType.Cube);
            icon.name = "SaveIconMesh";
            icon.transform.SetParent(spot.transform, false);
            icon.transform.localPosition = Vector3.zero;
            icon.transform.localRotation = Quaternion.Euler(35f, 45f, 35f);
            icon.transform.localScale = new Vector3(0.38f, 0.38f, 0.38f);

            Collider col = icon.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.22f, 0.95f, 0.45f, 1f));
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.18f, 0.85f, 0.36f, 1f));
            icon.GetComponent<MeshRenderer>().sharedMaterial = mat;

            spot.AddComponent<SafeHouseSaveSpot>();
        }
    }
}
