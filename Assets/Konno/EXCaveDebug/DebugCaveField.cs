#if UNITY_EDITOR
using UnityEngine;
namespace Konno.CaveDebugOnly
{
    // 再生時のデバッグ専用グリッド
    [DefaultExecutionOrder(-100)]
    public sealed class DebugCaveField : MonoBehaviour
    {
        public string[] rows;
        public Transform[] walls;
        public bool cutFront = true;
        public int level;
        public Material emberMaterial;
        Light[] lights;
        ParticleSystem sparks;
        ParticleSystem.EmitParams emission;
        readonly System.Collections.Generic.List<Vector3> lava = new();
        readonly System.Random random = new(647);
        float delay;

        public void Apply(BattleGrid grid)
        {
            if (grid.Width != 20 || grid.Height != 30 || rows.Length != 30)
                throw new System.InvalidOperationException("EX洞窟には20×30のBattleGridが必要です。");
            transform.SetParent(grid.transform,false);
            transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one * grid.CellSize;
            for (int y=0;y<30;y++)
            for (int x=0;x<20;x++)
                grid.SetWalkable(new Vector2Int(x,y), ".SG".IndexOf(rows[y][x])>=0);
        }

        void Awake()
        {
            var grid = GetComponentInParent<BattleGrid>();
            if (grid != null) Apply(grid);
            lights=GetComponentsInChildren<Light>(true);
            if (level==1) return;
            for(int y=1;y<29;y++)
            for(int x=1;x<19;x++)
                if(rows[y][x]=='L') lava.Add(new Vector3(x+.5f,-.62f,y+.5f));
            var go = new GameObject("Lava embers");
            go.transform.SetParent(transform,false);
            sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=sparks.main;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.maxParticles=400;
            main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            var shape=sparks.shape; shape.enabled=false;
            var rate=sparks.emission; rate.enabled=false;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial=emberMaterial;
            sparks.Play();
        }
        float R() => (float)random.NextDouble();
        void Update()
        {
            float t=Time.time;
            for(int i=0;i<lights.Length;i++)
                lights[i].intensity=1.1f+.22f*Mathf.Sin(13*t+i)+.09f*Mathf.Sin(19*t-i);
            if(!sparks || lava.Count==0) return;
            delay-=Time.deltaTime;
            if(delay>0)return;
            delay=.024f+.045f*R();
            for(int j=0;j<4;j++){
                bool dust=level==2 && j>=2;
                float speed=2+4*R();
                emission.position=lava[random.Next(lava.Count)];
                emission.velocity=new Vector3(R()-.5f,dust?.75f:speed,R()-.5f);
                emission.startSize=dust?.034f:.045f+.07f*R();
                emission.startLifetime=dust?6f:2*speed/9.81f;
                emission.rotation=R()*90;
                sparks.Emit(emission,1);
            }
            int count=sparks.GetParticles(buffer);
            for(int i=0;i<count;i++)
                if(buffer[i].startSize>.04f)buffer[i].velocity+=Vector3.down*(9.81f*elapsed);
            sparks.SetParticles(buffer,count);
            elapsed=0;
        }
        readonly ParticleSystem.Particle[] buffer=new ParticleSystem.Particle[400];
        float elapsed;
        void LateUpdate()
        {
            elapsed+=Time.deltaTime;
            Camera cam=SpectatorCamera.ActiveCamera ? SpectatorCamera.ActiveCamera : Camera.main;
            if (!cam)return;
            Vector3 f=transform.InverseTransformDirection(cam.transform.forward);
            for(int i=0;i<4;i++){
                float dot=i==0?f.z:i==1?f.x:i==2?-f.z:-f.x;
                bool visible=!cutFront || dot<.06f;
                if(walls[i].gameObject.activeSelf!=visible) walls[i].gameObject.SetActive(visible);
            }
        }
    }
}

#endif
