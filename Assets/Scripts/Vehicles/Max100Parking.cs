using UnityEngine;
using UnityEngine.SceneManagement;

namespace KozhikodeOpenWorld.Vehicles
{
    // The main world persists while terrain chunks stream in and out.
    internal static class Max100Parking
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= PlaceBike;
            SceneManager.sceneLoaded += PlaceBike;
        }

        private static void PlaceBike(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != "Assets/Scenes/World_Development.unity") return;
            const string id = "Suzuki_MAX_100";
            foreach (var obj in scene.GetRootGameObjects())
                if (obj.name == id) return;

            var prefab = Resources.Load<GameObject>(id);
            if (!prefab)
            {
                Debug.LogError("Missing Max 100 vehicle prefab.");
                return;
            }

            // Chunk 24, beside the player, clear of the other parked vehicles.
            var bike = Object.Instantiate(prefab, new Vector3(7207.25f, 9.34f, 5171.6f),
                                          Quaternion.Euler(0f, 180f, 0f));
            bike.name = id;
            if (bike.scene != scene) SceneManager.MoveGameObjectToScene(bike, scene);
        }
    }
}
