using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using KozhikodeOpenWorld.World;

namespace Kozhikode.Concept04
{
    // Own only the assets created in play mode. Original terrain and road assets stay intact.
    public sealed class EasternRoads : MonoBehaviour
    {
        readonly Dictionary<Scene,GameObject> tiles = new Dictionary<Scene,GameObject>();
        readonly List<Material> materials = new List<Material>();
        Scene overlay;
        Material asphalt,white,water,wall,roof,green;
        Font font;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (SceneUtility.GetBuildIndexByScenePath("Assets/Concept04/Editable/Chunk_24.unity") >= 0) return;
            if (!SceneManager.GetSceneByName("World_Development").isLoaded ||
                SceneManager.GetSceneByName("Concept04_Roads").isLoaded) return;
            var go = new GameObject("Concept 04 • Road streaming");
            var app = go.AddComponent<EasternRoads>();
            app.overlay = SceneManager.CreateScene("Concept04_Roads");
            app.asphalt = Resources.Load<Material>("C04/Asphalt");
            app.white = app.Make("Paint",new Color(.96f,.94f,.83f));
            app.water = app.Make("Chaliyar",new Color(.095f,.37f,.41f),.78f);
            app.wall = app.Make("Stucco",new Color(.86f,.815f,.71f));
            app.roof = app.Make("Terracotta",new Color(.49f,.205f,.105f));
            app.green = app.Make("Sign",new Color(.025f,.27f,.20f));
            app.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            SceneManager.sceneLoaded += app.Load;
            SceneManager.sceneUnloaded += app.Unload;
            for(int i=0;i<SceneManager.sceneCount;i++) app.Load(SceneManager.GetSceneAt(i),LoadSceneMode.Additive);
        }
        Material Make(string label,Color c,float gloss=.14f)
        {
            var m = new Material(asphalt.shader){name="C04 "+label,color=c};
            m.SetFloat("_Smoothness",gloss);
            materials.Add(m);
            return m;
        }
        void OnDestroy()
        {
            SceneManager.sceneLoaded -= Load;
            SceneManager.sceneUnloaded -= Unload;
            foreach(var m in materials) if (m) Destroy(m);
        }
        void Unload(Scene scene)
        {
            if (tiles.Remove(scene,out var go) && go) Destroy(go);
        }
        void Load(Scene scene,LoadSceneMode mode)
        {
            if(!scene.isLoaded || !scene.name.StartsWith("Chunk_") || tiles.ContainsKey(scene))return;
            var asset=Resources.Load<TextAsset>("C04/Tile"+scene.name.Substring(6));
            if (!asset)return;
            var roots=scene.GetRootGameObjects();
            Terrain terrain=null;
            foreach(var root in roots) if ((terrain=root.GetComponentInChildren<Terrain>()))break;
            if(!terrain || !terrain.terrainData)return;
            var tile=new GameObject("C04_"+scene.name);
            SceneManager.MoveGameObjectToScene(tile,overlay);
            tile.SetActive(false);
            var owner=tile.AddComponent<RoadTile>();
            try
            {
                using var input=new BinaryReader(new GZipStream(new MemoryStream(asset.bytes),CompressionMode.Decompress));
                int n=input.ReadInt32(), height=input.ReadInt32();
                var original=terrain.terrainData;
                if(original.heightmapResolution!=n || Mathf.Abs(original.size.y-height)>.01f)
                    throw new InvalidDataException("Terrain dimensions changed: "+scene.name);
                float[,] map=new float[n,n];
                System.Buffer.BlockCopy(input.ReadBytes(n*n*4),0,map,0,n*n*4);
                MeshPart(input,owner,"Road_C04_Asphalt",asphalt,true);
                MeshPart(input,owner,"Lane paint",white,false);
                MeshPart(input,owner,"Chaliyar",water,false);
                MeshPart(input,owner,"Building walls",wall,true);
                MeshPart(input,owner,"Building roofs",roof,true);
                MeshPart(input,owner,"Churam barriers",white,true);
                int count=input.ReadInt32();
                for(int i=0;i<count;i++)Sign(input,tile.transform);
                var copy=Instantiate(original);
                owner.assets.Add(copy);
                copy.name="C04_"+original.name;
                copy.SetHeights(0,0,map);
                terrain.terrainData=copy;
                if(terrain.TryGetComponent(out TerrainCollider tc)) tc.terrainData=copy;
                terrain.Flush();
                foreach(var root in roots)
                    foreach(var tf in root.GetComponentsInChildren<Transform>(true))
                        if(tf.name.StartsWith("Road_Ghat_")) tf.gameObject.SetActive(false);
                Crossings(scene,roots,owner);
                tile.SetActive(true);
                tiles.Add(scene,tile);
            }
            catch(System.Exception ex)
            {
                Debug.LogException(ex); Destroy(tile);
            }
        }
        // Adapt imported crossings in memory. Retain their materials, identities and original files.
        static void Crossings(Scene scene,GameObject[] roots,RoadTile owner)
        {
            int id=int.Parse(scene.name.Substring(6));
            if(id>40)return;
            var names=new Dictionary<string,Transform>();
            foreach(var root in roots)
                foreach(var t in root.GetComponentsInChildren<Transform>(true))
                    if(t.name.StartsWith("Building_") || t.name.StartsWith("Road_"))names[t.name]=t;
            var data=Resources.Load<TextAsset>("C04/Crossings");
            using var r=new BinaryReader(new GZipStream(new MemoryStream(data.bytes),CompressionMode.Decompress));
            int count=r.ReadInt32();
            for(int i=0;i<count;i++)
            {
                int chunk=r.ReadInt32();string name=r.ReadString();
                var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                if(chunk==id && names.TryGetValue(name,out var t))t.position=p;
            }
            count=r.ReadInt32();
            for(int i=0;i<count;i++)
            {
                int chunk=r.ReadInt32();string name=r.ReadString();int n=r.ReadInt32();
                var bytes=r.ReadBytes(n*12);
                if(chunk!=id || !names.TryGetValue(name,out var t))continue;
                var v=new Vector3[n];var uv=new Vector2[n];var f=new float[n*3];
                System.Buffer.BlockCopy(bytes,0,f,0,bytes.Length);
                var idx=new List<int>();
                for(int k=0;k<n;k++)
                {
                    v[k]=t.InverseTransformPoint(new Vector3(f[3*k],f[3*k+1],f[3*k+2]));
                    uv[k]=new Vector2(v[k].x,v[k].z)*.125f;
                    if(k<5 || k%5==0)continue;
                    Face(k-6,k-5,k);Face(k-6,k,k-1);
                }
                void Face(int a,int b,int c)
                {
                    float y=Vector3.Cross(v[b]-v[a],v[c]-v[a]).y;
                    if(Mathf.Abs(y)<.00001f)return;
                    idx.Add(a);idx.Add(y>0?b:c);idx.Add(y>0?c:b);
                }
                var mesh=new Mesh{name=name+" crossing",indexFormat=IndexFormat.UInt32};
                owner.assets.Add(mesh);
                mesh.vertices=v;mesh.uv=uv;mesh.SetTriangles(idx,0);mesh.RecalculateNormals();mesh.RecalculateTangents();
                t.GetComponent<MeshFilter>().sharedMesh=mesh;
                if(t.TryGetComponent(out MeshCollider col))col.sharedMesh=mesh;
            }
        }
        static void MeshPart(BinaryReader r,RoadTile tile,string label,Material mat,bool solid)
        {
            int count=r.ReadInt32(),n=r.ReadInt32();
            if(count==0)return;
            var raw=new float[count*3];var indices=new int[n];
            System.Buffer.BlockCopy(r.ReadBytes(count*12),0,raw,0,count*12);
            System.Buffer.BlockCopy(r.ReadBytes(n*4),0,indices,0,n*4);
            var v=new Vector3[count];var uv=new Vector2[count];
            for(int i=0;i<count;i++)
            {
                v[i]=new Vector3(raw[i*3],raw[i*3+1],raw[i*3+2]);
                uv[i]=new Vector2(v[i].x,v[i].z)*.125f;
            }
            var mesh=new Mesh{name=label,indexFormat=count>=65535?IndexFormat.UInt32:IndexFormat.UInt16};
            tile.assets.Add(mesh);
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=indices;mesh.RecalculateNormals();mesh.RecalculateTangents();
            var go=new GameObject(label);
            go.transform.SetParent(tile.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;
            if(!solid || label.StartsWith("Road_"))renderer.shadowCastingMode=ShadowCastingMode.Off;
            if(solid)go.AddComponent<MeshCollider>().sharedMesh=mesh;
        }
        void Sign(BinaryReader r,Transform parent)
        {
            string title=r.ReadString();
            float x=r.ReadSingle(),z=r.ReadSingle(),y=r.ReadSingle(),dx=r.ReadSingle(),dz=r.ReadSingle();
            var sign=new GameObject("Welcome • "+title).transform;
            sign.SetParent(parent,false);sign.position=new Vector3(x,y,z);
            sign.rotation=Quaternion.LookRotation(new Vector3(dx,0,dz));
            void Cube(Vector3 p,Vector3 s,Material m)
            {
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.GetComponent<Collider>().enabled=false;
                cube.transform.SetParent(sign,false);cube.transform.localPosition=p;cube.transform.localScale=s;
                cube.GetComponent<Renderer>().sharedMaterial=m;
            }
            foreach(int dir in new[]{-1,1})Cube(new Vector3(dir*1.75f,1,0),new Vector3(.1f,3.2f,.1f),roof);
            Cube(Vector3.up*3,new Vector3(5.65f,1.27f,.11f),white);
            Cube(Vector3.up*3,new Vector3(5.52f,1.14f,.13f),green);
            foreach(int dir in new[]{-1,1})
            {
                var text=new GameObject("Place").AddComponent<TextMesh>();
                text.transform.SetParent(sign,false);text.transform.localPosition=new Vector3(0,3,dir*.08f);
                text.transform.localRotation=Quaternion.Euler(0,dir<0?0:180,0);
                text.font=font;text.fontSize=64;text.characterSize=.089f;
                text.anchor=TextAnchor.MiddleCenter;text.text=title;
                text.GetComponent<MeshRenderer>().sharedMaterial=font.material;
            }
        }
    }
}



