using System;
using System.Collections.Generic;
using System.IO;
using KozhikodeOpenWorld.Managers;
using KozhikodeOpenWorld.NPC;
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
    /// Automatically widens existing Kozhikode road meshes across all built chunk scenes
    /// and World_Development to GTA San Andreas avenue widths (17.5m / 14.5m / 11.5m / 8.5m),
    /// shifts roadside streetlights off the widened asphalt, and widens AI traffic & sidewalk lanes.
    /// Runs automatically once after compilation with no manual menu clicks needed.
    /// </summary>
    [InitializeOnLoad]
    public static class AutoGtaRoadWidener
    {
        private const string PrefKey = "Kozhikode_GtaWideRoads_v1";
        private const string ChunksFolder = "Assets/Maps/Chunks";

        static AutoGtaRoadWidener()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            EditorApplication.delayCall += RunAutomaticRoadWideningOnce;
        }

        private static void RunAutomaticRoadWideningOnce()
        {
            if (EditorPrefs.GetBool(PrefKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RunAutomaticRoadWideningOnce;
                return;
            }

            int roadsWidened = 0;
            int polesMoved = 0;
            int chunksUpdated = 0;

            try
            {
                // 1. Widen any roads currently in open non-chunk scenes + update traffic/pedestrian networks.
                for (int s = 0; s < SceneManager.sceneCount; s++)
                {
                    Scene sc = SceneManager.GetSceneAt(s);
                    if (!sc.isLoaded || sc.name.StartsWith("Chunk_")) continue;

                    int rw = WidenRoadsInScene(sc);
                    int pm = PushStreetlightsOffRoads(sc);
                    roadsWidened += rw;
                    polesMoved += pm;

                    if (WidenTrafficAndPedNetworksInScene(sc) || rw > 0 || pm > 0)
                    {
                        EditorSceneManager.MarkSceneDirty(sc);
                    }
                }

                // 2. Widen roads inside every built Chunk_*.unity scene one at a time (8GB RAM safe).
                if (Directory.Exists(ChunksFolder))
                {
                    string[] chunkFiles = Directory.GetFiles(ChunksFolder, "Chunk_*.unity", SearchOption.TopDirectoryOnly);
                    Array.Sort(chunkFiles);

                    for (int i = 0; i < chunkFiles.Length; i++)
                    {
                        string path = chunkFiles[i].Replace('\\', '/');
                        EditorUtility.DisplayProgressBar(
                            "Widening Kozhikode Roads (GTA San Andreas Widths)",
                            $"Updating {Path.GetFileNameWithoutExtension(path)} ({i + 1}/{chunkFiles.Length})...",
                            (i + 1) / (float)Mathf.Max(1, chunkFiles.Length));

                        Scene existing = SceneManager.GetSceneByPath(path);
                        bool wasLoaded = existing.isLoaded;
                        Scene chunkScene = wasLoaded ? existing : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);

                        int rw = WidenRoadsInScene(chunkScene);
                        int pm = PushStreetlightsOffRoads(chunkScene);
                        if (rw > 0 || pm > 0)
                        {
                            roadsWidened += rw;
                            polesMoved += pm;
                            chunksUpdated++;
                            EditorSceneManager.SaveScene(chunkScene);
                        }

                        if (!wasLoaded)
                        {
                            EditorSceneManager.CloseScene(chunkScene, true);
                        }
                    }
                }

                EditorSceneManager.SaveOpenScenes();
                AssetDatabase.SaveAssets();
                EditorPrefs.SetBool(PrefKey, true);
                Debug.Log($"[KozhikodeRoads] Widened {roadsWidened} road meshes across {chunksUpdated} chunk(s) to GTA San Andreas widths (17.5m / 14.5m / 11.5m / 8.5m), adjusted {polesMoved} streetlights, and widened AI traffic lanes!");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static int WidenRoadsInScene(Scene scene)
        {
            int count = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || !mf.gameObject.name.StartsWith("Road_")) continue;
                    if (WidenRoadMesh(mf)) count++;
                }
            }
            return count;
        }

        private static bool WidenRoadMesh(MeshFilter mf)
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || mesh.vertexCount < 4 || (mesh.vertexCount % 2) != 0) return false;

            Vector3[] verts = mesh.vertices;
            float oldWidth = new Vector2(verts[1].x - verts[0].x, verts[1].z - verts[0].z).magnitude;
            if (oldWidth < 2.5f || oldWidth >= 12.2f) return false;

            float targetWidth;
            if (oldWidth >= 10.2f) targetWidth = 17.5f;      // Primary / Trunk avenues
            else if (oldWidth >= 8.3f) targetWidth = 14.5f;  // Secondary roads
            else if (oldWidth >= 7.0f) targetWidth = 11.5f;  // Tertiary roads
            else if (oldWidth >= 6.0f) targetWidth = 8.5f;   // Pedestrian / SM Street
            else targetWidth = 8.5f;                         // Residential / side streets

            float targetHalf = targetWidth * 0.5f;
            int pairCount = verts.Length / 2;

            for (int i = 0; i < pairCount; i++)
            {
                Vector3 left = verts[i * 2];
                Vector3 right = verts[i * 2 + 1];
                Vector3 mid = (left + right) * 0.5f;
                Vector3 halfXZ = new Vector3(right.x - mid.x, 0f, right.z - mid.z);

                if (halfXZ.sqrMagnitude < 0.0001f) continue;
                Vector3 offset = halfXZ.normalized * targetHalf;

                verts[i * 2] = new Vector3(mid.x - offset.x, left.y, mid.z - offset.z);
                verts[i * 2 + 1] = new Vector3(mid.x + offset.x, right.y, mid.z + offset.z);
            }

            mesh.vertices = verts;
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);

            MeshCollider mc = mf.GetComponent<MeshCollider>();
            if (mc != null)
            {
                mc.sharedMesh = null;
                mc.sharedMesh = mesh;
            }
            return true;
        }

        private static int PushStreetlightsOffRoads(Scene scene)
        {
            Physics.SyncTransforms();
            int moved = 0;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (StreetlightNode node in root.GetComponentsInChildren<StreetlightNode>(true))
                {
                    if (node == null) continue;
                    Transform t = node.transform;
                    if (Physics.Raycast(t.position + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider != null && hit.collider.gameObject.name.StartsWith("Road_"))
                        {
                            Vector3 pushed = t.position - t.forward * 3.1f;
                            pushed.y = SampleChunkOrTerrainY(scene, pushed, t.position.y);
                            t.position = pushed;
                            moved++;
                        }
                    }
                }
            }
            return moved;
        }

        private static float SampleChunkOrTerrainY(Scene scene, Vector3 pos, float fallbackY)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Terrain t = root.GetComponentInChildren<Terrain>(true);
                if (t == null || t.terrainData == null) continue;
                Vector3 tp = t.transform.position;
                Vector3 sz = t.terrainData.size;
                if (pos.x >= tp.x && pos.x <= tp.x + sz.x && pos.z >= tp.z && pos.z <= tp.z + sz.z)
                {
                    return t.SampleHeight(pos) + tp.y;
                }
            }
            return fallbackY;
        }

        private static bool WidenTrafficAndPedNetworksInScene(Scene scene)
        {
            bool changed = false;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                TrafficRoadNetwork tNet = root.GetComponentInChildren<TrafficRoadNetwork>(true);
                if (tNet != null)
                {
                    SerializedObject so = new SerializedObject(tNet);
                    SerializedProperty roadsProp = so.FindProperty("roads");
                    if (roadsProp != null)
                    {
                        for (int i = 0; i < roadsProp.arraySize; i++)
                        {
                            SerializedProperty laneProp = roadsProp.GetArrayElementAtIndex(i).FindPropertyRelative("laneOffset");
                            float oldLane = laneProp.floatValue;
                            if (oldLane >= 2.0f && oldLane < 3.4f)
                            {
                                laneProp.floatValue = 4.0f;
                                changed = true;
                            }
                            else if (oldLane > 0.1f && oldLane < 2.0f)
                            {
                                laneProp.floatValue = 2.45f;
                                changed = true;
                            }
                        }
                        if (changed) so.ApplyModifiedProperties();
                    }
                }

                PedestrianWalkNetwork pNet = root.GetComponentInChildren<PedestrianWalkNetwork>(true);
                if (pNet != null)
                {
                    SerializedObject so = new SerializedObject(pNet);
                    SerializedProperty pathsProp = so.FindProperty("paths");
                    bool pedChanged = false;
                    if (pathsProp != null)
                    {
                        for (int i = 0; i < pathsProp.arraySize; i++)
                        {
                            SerializedProperty el = pathsProp.GetArrayElementAtIndex(i);
                            if (el.FindPropertyRelative("isPedestrianStreet").boolValue) continue;
                            string pName = el.FindPropertyRelative("pathName").stringValue;
                            float dirSign = pName.EndsWith("_SidewalkL") ? -1f
                                          : pName.EndsWith("_SidewalkR") ? 1f : 0f;
                            if (dirSign == 0f) continue;

                            SerializedProperty ptsProp = el.FindPropertyRelative("points");
                            int count = ptsProp.arraySize;
                            if (count < 2) continue;

                            Vector3[] pts = new Vector3[count];
                            for (int k = 0; k < count; k++) pts[k] = ptsProp.GetArrayElementAtIndex(k).vector3Value;

                            for (int k = 0; k < count; k++)
                            {
                                Vector3 fwd = k == 0 ? pts[1] - pts[0]
                                            : k == count - 1 ? pts[k] - pts[k - 1]
                                            : pts[k + 1] - pts[k - 1];
                                fwd.y = 0f;
                                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                                fwd.Normalize();
                                Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                                ptsProp.GetArrayElementAtIndex(k).vector3Value = pts[k] + right * (dirSign * 2.6f);
                            }
                            pedChanged = true;
                        }
                        if (pedChanged)
                        {
                            so.ApplyModifiedProperties();
                            changed = true;
                        }
                    }
                }
            }

            return changed;
        }
    }
}
