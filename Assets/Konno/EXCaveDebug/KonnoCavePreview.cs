#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;

namespace Konno.CaveDebugOnly
{
    // 専用シーンだけで利用。通常面、CSV、セーブデータには触れない。
    public sealed class KonnoCavePreview : MonoBehaviour
    {
        const string Root="Assets/Konno/EXCaveDebug/";
        [Range(1,3)] public int initialStage=1;
        BattleGrid grid;
        Shader shader;
        Camera cam;
        readonly List<Object> generated=new();
        GameObject stage,markers,lines;
        int current,pending,invalid,playerCount,enemyCount;
        bool showUnits=true,showGrid=false,cut=true,reverse=false;
        string error;
        readonly string[] names={"洞窟の入り口","溶岩の洞窟","最深部"};

        [MenuItem("Tools/SLG/Konno EXデバッグを開く")]
        static void Open(){
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Root+"EXCaveDebug.unity");
        }
        T Keep<T>(T o) where T:Object { generated.Add(o);return o; }
        void Release(){
            if(stage){stage.SetActive(false);Destroy(stage);}
            foreach(var obj in generated)if(obj)Destroy(obj);
            generated.Clear();
        }
        void OnDestroy(){
            Release();
            if(grid)Destroy(grid.gameObject);
        }
        void Start(){
            cam=GetComponent<Camera>();
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.05f,.042f,.065f);
            grid=new GameObject("Konno EX | DebugBattleGrid").AddComponent<BattleGrid>();
            shader=AssetDatabase.LoadAssetAtPath<Shader>(Root+"Editor/Debug.shader");
            View(false);
            pending=Mathf.Clamp(initialStage,1,3);
        }
        void View(bool back){
            reverse=back;
            cam.orthographic=false;
            cam.fieldOfView=Mathf.Clamp(Mathf.Max(62,2*Mathf.Atan(.61f/cam.aspect)*Mathf.Rad2Deg),62,115);
            cam.transform.position=new Vector3(10,22,back?38:-8);
            cam.transform.LookAt(new Vector3(10,0,back?18:12));
        }
        void Update(){
            if(pending==0)return;
            Release();current=pending;pending=0;error=null;
            try{
                if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidDataException("Debug.shader と URP を確認してください。");
                grid.Initialize(20,30);
                Generate(current);
                CreateMarkers();
                CreateLines();
            }catch(System.Exception e){error=e.Message;Debug.LogException(e,this);}
        }
        Material Tint(float r,float g,float b){
            var m=MaterialFor(current,5,shader);
            m.SetVector("_Tint",new Vector4(r,g,b,1));
            return m;
        }
        void CreateMarkers(){
            markers=Child(stage.transform,"Units").gameObject;
            Material blue=Tint(.14f,.52f,1),red=Tint(1,.15f,.23f),yellow=Tint(1,.85f,.08f);
            playerCount=enemyCount=invalid=0;
            var occupied=new HashSet<Vector2Int>();
            foreach(var row in CaveData.Units){
                string[] a=row.Split(',');
                if(a[0]!=(100+current).ToString())continue;
                var pos=new Vector2Int(int.Parse(a[4])-1,int.Parse(a[5])-1);
                bool ally=a[3]=="Player",ok=grid.IsWalkable(pos)&&occupied.Add(pos);
                if(ally)playerCount++;else enemyCount++;
                if(!ok)invalid++;
                var marker=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name=a[2]+" ("+a[4]+","+a[5]+")";
                marker.transform.SetParent(markers.transform,false);
                marker.transform.position=grid.CellToWorld(pos)+Vector3.up*.43f;
                marker.transform.localScale=new Vector3(.68f,.44f,.68f);
                Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().sharedMaterial=!ok?yellow:ally?blue:red;
            }
            markers.SetActive(showUnits);
        }
        void CreateLines(){
            lines=Child(stage.transform,"Walkable").gameObject;
            var vertices=new List<Vector3>();var indices=new List<int>();
            for(int y=0;y<30;y++)for(int x=0;x<20;x++){
                if(!grid.IsWalkable(new Vector2Int(x,y)))continue;
                int i=vertices.Count;
                vertices.Add(new Vector3(x,.035f,y));
                vertices.Add(new Vector3(x+1,.035f,y));
                vertices.Add(new Vector3(x+1,.035f,y+1));
                vertices.Add(new Vector3(x,.035f,y+1));
                for(int j=0;j<4;j++){indices.Add(i+j);indices.Add(i+(j+1)%4);}
            }
            var m=Keep(new Mesh());m.SetVertices(vertices);
            m.SetIndices(indices.ToArray(),MeshTopology.Lines,0);
            lines.AddComponent<MeshFilter>().sharedMesh=m;
            lines.AddComponent<MeshRenderer>().sharedMaterial=Tint(.45f,.96f,.86f);
            lines.SetActive(showGrid);
        }
        void OnGUI(){
            if(!cam||SpectatorCamera.ActiveCamera)return;
            GUILayout.BeginArea(new Rect(8,8,226,Mathf.Min(Screen.height-16,380)),GUI.skin.box);
            GUILayout.Label("Konno  ／  EX地形デバッグ");
            for(int i=1;i<=3;i++)
                if(GUILayout.Button((current==i?"▶ ":"")+"EX-"+i+"   "+names[i-1]))pending=i;
            if(error!=null)GUILayout.Label(error);
            else if(stage && markers && lines){
                GUILayout.Label($"青 {playerCount}体   赤 {enemyCount}体   配置異常 {invalid}");
                showUnits=GUILayout.Toggle(showUnits,"ユニット位置");
                showGrid=GUILayout.Toggle(showGrid,"通行可能マス");
                cut=GUILayout.Toggle(cut,"手前の壁を隠す");
                markers.SetActive(showUnits);lines.SetActive(showGrid);
                stage.GetComponent<DebugCaveField>().cutFront=cut;
                if(GUILayout.Button(reverse?"入口側に戻る":"反対側を見る"))View(!reverse);
                if(GUILayout.Button("ゲーム視点に戻す"))View(false);
                GUILayout.Label("F5  自由視点");
            }
            GUILayout.EndArea();
        }
        static Transform Child(Transform parent,string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);return t;
        }

        Material MaterialFor(int n,int mode,Shader shader){
            var m=Keep(new Material(shader));
            m.SetFloat("_Mode",mode);m.SetFloat("_Level",n);
            return m;
        }
        void Generate(int n){
            var go=new GameObject("Preview EX-"+n);
            go.SetActive(false);
            go.transform.SetParent(grid.transform,false);
            stage=go;
                var field=go.AddComponent<DebugCaveField>();
                field.level=n;field.rows=CaveData.Maps[n-1];
                field.walls=new Transform[4];
                for(int j=0;j<4;j++)field.walls[j]=Child(go.transform,"Wall-"+j);
                if(n>1)field.emberMaterial=MaterialFor(n,4,shader);
                using var source=File.OpenRead(Root+"Editor/EX"+n+".bytes");
                using var r=new BinaryReader(new GZipStream(source,CompressionMode.Decompress));
                if(r.ReadInt32()!=123399+n)throw new InvalidDataException();
                int batches=r.ReadInt32();
                for(int j=0;j<batches;j++){
                    int key=r.ReadInt32(), count=r.ReadInt32(), size=r.ReadInt32();
                    if(count<1||count>1000000||size<3||size>5000000)throw new InvalidDataException();
                    var points=new Vector3[count];var colors=new Color32[count];var uv=new Vector2[count];
                    for(int i=0;i<count;i++){
                        points[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        uv[i]=new Vector2(r.ReadUInt16()/65535f,r.ReadUInt16()/65535f);
                        colors[i]=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());
                    }
                    var indices=new int[size];
                    for(int i=0;i<size;i++)indices[i]=r.ReadInt32();
                    string id="EX"+n+"_Mesh"+key;
                    Mesh m=Keep(new Mesh{name=id});
                    
                    m.Clear();m.indexFormat=IndexFormat.UInt32;
                    m.vertices=points;m.colors32=colors;m.uv=uv;m.triangles=indices;
                    m.RecalculateBounds();
                    var t=Child(key<10?go.transform:field.walls[key/10-1],id);
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
                    var renderer=t.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=MaterialFor(n,key%10,shader);
                    renderer.shadowCastingMode=ShadowCastingMode.Off;
                }
                if(n==1){
                    float[] xs={2.5f,10.5f,18.5f,6.5f,14.5f,2.5f,8.5f,16.5f,3.5f};
                    float[] zs={5.5f,8.5f,6.5f,13.5f,16.5f,18.5f,24.5f,20.5f,27.5f};
                    for(int i=0;i<xs.Length;i++){
                        var t=Child(go.transform,"Torch "+i);
                        t.localPosition=new Vector3(xs[i],1.24f,zs[i]);
                        var light=t.gameObject.AddComponent<Light>();
                        light.type=LightType.Point;light.range=3.5f;light.color=new Color(1,.48f,.1f);
                        light.shadows=LightShadows.None;
                    }
                }
            field.cutFront=cut;
            go.SetActive(true);
        }
    }
}
#endif
