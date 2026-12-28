using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class KovoorStreetReview
{
    const string Folder = "KovoorStreetVersions/";
    const string AssetsDir = "Assets/Concept04/Editable/";
    static readonly string[] Files = { "Chunk_23.unity", "Chunk_24.unity", "Chunk_32.unity", "Chunk_73.unity" };
    static void Report(string message)
    {
        File.WriteAllText(Folder+"status.txt",message);
        Debug.Log("Kovoor street | "+message);
    }

    [InitializeOnLoadMethod]
    static void StartOnce()
    {
        if (Application.isBatchMode || !File.Exists(Folder+"initial.pending")) return;
        EditorApplication.delayCall += () =>
        {
            if (!File.Exists(Folder+"initial.pending")) return;
            File.Move(Folder+"initial.pending",Folder+"initial.checked");
            Apply();
        };
    }

    [MenuItem("Kozhikode/Kovoor street/Apply street pass")]
    static void Apply() => Switch("Before","Street");

    [MenuItem("Kozhikode/Kovoor street/Restore previous street")]
    static void Restore() => Switch("Street","Before");

    [MenuItem("Kozhikode/Kovoor street/View street")]
    static void Focus()
    {
        var view=SceneView.lastActiveSceneView;
        if(view) view.LookAt(new Vector3(7400,11,5240),Quaternion.Euler(10,78,0),32,false,true);
    }

    static void Switch(string from,string to)
    {
        if (!Directory.Exists(Folder)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
        { Report("Editor busy. Retry from the Kozhikode street menu in Edit mode."); return; }
        if(!AssetDatabase.LoadAssetAtPath<Mesh>("Assets/KovoorStreet/Link.asset"))
        { Report("Waiting for street asset import. Retry from the street menu."); return; }
        var open=new List<string>();
        var original=new Dictionary<string,byte[]>();
        var updated=new Dictionary<string,byte[]>();
        foreach(var name in Files)
        {
            string path=AssetsDir+name;
            var sc=SceneManager.GetSceneByPath(path);
            if(sc.IsValid() && (!sc.isLoaded || sc.isDirty || sc==SceneManager.GetActiveScene()))
            { Report("Protected open scene "+name+". Nothing replaced."); return; }
            if(sc.isLoaded) open.Add(path);
            original[path]=File.ReadAllBytes(path);
            updated[path]=File.ReadAllBytes(Folder+to+"/"+name);
            if(!original[path].SequenceEqual(File.ReadAllBytes(Folder+from+"/"+name)))
            { Report("Protected changed scene "+name+". Nothing replaced."); return; }
        }
        var closed=new List<string>();
        try
        {
            foreach(var path in open)
            {
                var sc=SceneManager.GetSceneByPath(path);
                if(sc.isDirty || !EditorSceneManager.CloseScene(sc,true)) throw new Exception("Could not close "+path);
                closed.Add(path);
            }
            try
            {
                foreach(var item in updated) File.WriteAllBytes(item.Key,item.Value);
                foreach(var path in updated.Keys) AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            }
            catch
            {
                foreach(var item in original) File.WriteAllBytes(item.Key,item.Value);
                AssetDatabase.Refresh();
                throw;
            }
        }
        finally
        {
            foreach(var path in closed) EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
        }
        Report(to+" applied. Reopened "+closed.Count+" scenes.");
        if(open.Contains(AssetsDir+"Chunk_24.unity")) Focus();
    }
}
