using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using KozhikodeOpenWorld.Editor;

namespace Kozhikode.Concept04.EditorTools
{
    public static class RoadWorkspace
    {
        [MenuItem("Kozhikode/Concept 04/Show editable roads")]
        public static void Show()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!SceneManager.GetSceneByPath("Assets/Scenes/World_Development.unity").isLoaded)
            {
                Debug.LogWarning("Open World_Development first.");
                return;
            }
            Stage15ChunkStreamingEditor.OpenAllChunksInEditor();
            Kovoor();
        }
        static void Look(float x,float y,float z,float size,float yaw)
        {
            var v=SceneView.lastActiveSceneView;
            if(!v)return;
            v.in2DMode=false;
            v.LookAt(new Vector3(x,y,z),Quaternion.Euler(34,yaw,0),size,false,true);
            v.Repaint();
        }
        [MenuItem("Kozhikode/Concept 04/Go to Kovoor")]
        public static void Kovoor()=>Look(7260,10,5220,88,55);
        [MenuItem("Kozhikode/Concept 04/Go to Medical College")]
        public static void College()=>Look(8160,18,5350,210,45);
        [MenuItem("Kozhikode/Concept 04/Go to Mukkam")]
        public static void Mukkam()=>Look(9670,17,4160,145,140);
        [MenuItem("Kozhikode/Concept 04/Go to Churam")]
        public static void Churam()=>Look(9900,130,2180,750,-90);
        [MenuItem("Kozhikode/Concept 04/Go to Mountain City")]
        public static void City()=>Look(11000,215,6260,470,0);
    }
}

