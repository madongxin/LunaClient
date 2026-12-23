using System;
using Luna.Bootstrap;
using Luna.Player;
using UnityEngine;

namespace Luna.Campaign
{
    [DefaultExecutionOrder(850)] // after FreeOrbitCamera, before combat feedback
    public sealed class FirstMapTrail : MonoBehaviour
    {
        LunaClient c;
        LunaWorldBinder binder;
        Transform wrist,actor,fork;
        Material pink,pale,teal,amber,dark;
        Mesh leaf;
        readonly Transform[] petals=new Transform[70];
        readonly LineRenderer[] waves=new LineRenderer[3];
        readonly Vector3[] way=new Vector3[5];
        Light glint;
        float spark=-20;
        public static readonly string[] PathIds={"WELL_ANVIL","BIRD_STEP","R_10","R_09","HOOF_FORK"};
        public void Bind(LunaClient client)
        {
            c=client;
            binder=c.GetComponent<LunaWorldBinder>();
            terrainTiles=Terrain.activeTerrains;
            for(int i=0;i<way.Length;i++) way[i]=Array.Find(c.Chapter.anchors,a=>a.id==PathIds[i]).Position;
            Material Make(Color col) {
                var m=new Material(Shader.Find("Universal Render Pipeline/Unlit")) {color=col};
                if(m.HasProperty("_Cull")) m.SetFloat("_Cull",0);
                return m;
            }
            pink=Make(new Color(1,.31f,.54f));
            pale=Make(new Color(1,.75f,.8f));
            teal=Make(new Color(.55f,1,1));
            amber=Make(new Color(1,.78f,.35f));
            dark=Make(new Color(.22f,.095f,.074f));
            leaf=new Mesh{name="Sakura"};
            leaf.vertices=new[]{new Vector3(0,0,-1),new Vector3(-.62f,.1f,.1f),new Vector3(-.39f,0,.94f),
                new Vector3(0,0,.62f),new Vector3(.39f,0,.94f),new Vector3(.62f,.1f,.1f)};
            leaf.triangles=new[]{0,1,3,1,2,3,0,3,5,3,4,5,0,3,1,1,3,2,0,5,3,3,5,4};
            for(int i=0;i<petals.Length;i++) {
                var o=new GameObject("Petal",typeof(MeshFilter),typeof(MeshRenderer));
                o.GetComponent<MeshFilter>().sharedMesh=leaf;
                o.GetComponent<MeshRenderer>().sharedMaterial=i%3==0?pale:pink;
                petals[i]=o.transform; petals[i].SetParent(transform,false);
                petals[i].localScale=Vector3.one*(.074f+.019f*(i%5));
            }
            for(int j=0;j<waves.Length;j++) {
                var r=new GameObject("Bracer pulse").AddComponent<LineRenderer>();
                r.transform.SetParent(transform,false);
                r.useWorldSpace=false; r.loop=true; r.positionCount=56;
                r.sharedMaterial=j==1?amber:teal;
                for(int k=0;k<56;k++) r.SetPosition(k,Quaternion.Euler(0,k*360f/56,0)*Vector3.forward);
                waves[j]=r;
            }
            glint=new GameObject("Moonlight").AddComponent<Light>();
            glint.transform.SetParent(transform,false); glint.color=new Color(.34f,.87f,1); glint.range=4;
            fork=new GameObject("Hoof trail").transform; fork.SetParent(transform,false);
            // Fade the approach prints out once the distinct investigation sites are visible.
            for(int i=0;i<5;i++) {
                float z=way[4].z+(i%2==0?-.6f:.4f);
                var p=way[4]+new Vector3(-1.5f+i*1.7f,0,z-way[4].z+i*.32f);
                p=Ground(p);
                foreach(int k in new[]{-1,1}) {
                    var toe=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    var col=toe.GetComponent<Collider>(); col.enabled=false; Destroy(col);
                    toe.transform.SetParent(fork,false);
                    toe.transform.position=p+new Vector3(0,.025f,k*.145f);
                    toe.transform.localScale=new Vector3(.71f,.075f,.23f);
                    toe.transform.rotation=Quaternion.Euler(0,-16+11*k,0);
                    toe.GetComponent<Renderer>().sharedMaterial=dark;
                }
            }
        }
        Terrain[] terrainTiles;
        Vector3 Ground(Vector3 p)
        {
            if(terrainTiles==null) return p;
            foreach(var t in terrainTiles) {
                if(!t || !t.terrainData) continue;
                var d=p-t.transform.position; var sz=t.terrainData.size;
                if(d.x>=0 && d.z>=0 && d.x<sz.x && d.z<sz.z) {
                    p.y=t.transform.position.y+t.SampleHeight(p);
                    break;
                }
            }
            return p;
        }
        public void Echo() { spark=Time.unscaledTime; }
        public void StopEcho() { spark=-20; }
        void LateUpdate()
        {
            if(!c || !binder || !binder.LocalPawn || !glint) return;
            if(actor!=binder.LocalPawn) {
                actor=binder.LocalPawn;
                wrist=null;
                var animator=actor.GetComponentInChildren<Animator>();
                if(animator && animator.isHuman) wrist=animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if(!wrist) foreach(var t in actor.GetComponentsInChildren<Transform>())
                    if(t.name=="Bone_LeftHand" || t.name=="LeftHand") { wrist=t; break; }
            }
            float now=Time.unscaledTime;
            float age=now-spark;
            var pos=actor.position;
            var source=wrist?wrist.position:pos+Vector3.up*1.12f-actor.right*.42f;
            glint.enabled=age<6.5f;
            if(glint.enabled) {
                glint.transform.position=source+Vector3.up*.18f;
                glint.intensity=6+Mathf.Cos(age*5)*2;
            }
            for(int j=0;j<waves.Length;j++) {
                var r=waves[j]; r.enabled=glint.enabled;
                if(!r.enabled) continue;
                float f=Mathf.Repeat(age*.76f+j/3f,1);
                r.transform.position=source+Vector3.up*f*.33f;
                r.transform.rotation=Quaternion.Euler(9+j*18,now*62+j*65,0);
                r.transform.localScale=Vector3.one*(.14f+f*.78f);
                r.widthMultiplier=.045f*(1-f);
            }
            var toFork=QuestTrail.Flat(pos-way[4]);
            bool near=toFork.sqrMagnitude<26*26;
            // The west approach runs directly below a tree canopy. Bring the
            // default view in below it without changing player zoom or yaw.
            if(near && Camera.main is Camera camera && camera.TryGetComponent<FreeOrbitCamera>(out var orbit) &&
                orbit.enabled && orbit.Target && orbit.Distance<14f) {
                var tr=camera.transform;
                float approach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.33f,.82f,tr.forward.x));
                float radius=Mathf.SmoothStep(0,1,Mathf.InverseLerp(14,5,toFork.magnitude));
                float manual=Mathf.InverseLerp(14,10,orbit.Distance);
                float pull=Mathf.Max(0,orbit.Distance-5.8f)*radius*approach*manual;
                if(pull>0) {
                    var at=tr.position+tr.forward*pull;
                    if(at.y>Ground(at).y+.65f) tr.position=at;
                }
            }
            near=near && c.CampaignState?.StepId=="C101_TRAIL";
            if(near!=fork.gameObject.activeSelf) fork.gameObject.SetActive(near);
            bool here=c.CampaignState?.StepId=="C101_TRAIL" && pos.x>way[0].x-16 && pos.x<way[4].x+14 && pos.z>218 && pos.z<278;
            for(int i=0;i<petals.Length;i++) {
                var p=petals[i];
                if(p.gameObject.activeSelf!=here) p.gameObject.SetActive(here);
                if(!here) continue;
                float f=Mathf.Repeat(i*.618034f-now*.062f,1);
                float x=Mathf.Clamp(pos.x,way[0].x+5,way[4].x-6)+f*38-17;
                int segment=1;
                while(segment<4 && x>way[segment].x) segment++;
                var a=way[segment-1]; var b=way[segment];
                var pt=Vector3.Lerp(a,b,Mathf.InverseLerp(a.x,b.x,x));
                float flutter=now*1.55f+i;
                pt.x=x; pt.z+=(i%9-4)*.74f+Mathf.Sin(flutter)*.67f;
                pt.y+=.3f+Mathf.Repeat(i*.3157f-now*.085f,1)*3.2f+Mathf.Sin(flutter)*.24f;
                p.position=pt;
                p.localRotation=Quaternion.Euler(now*131+i*9,i*217+now*36,now*64+i);
            }
        }
        void OnDestroy()
        {
            foreach(var m in new[]{pink,pale,teal,amber,dark}) if(m) Destroy(m);
            if(leaf) Destroy(leaf);
        }
    }
}
