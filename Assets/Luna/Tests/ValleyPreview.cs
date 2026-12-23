#if LUNA_WINDMILL_REVIEW && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Luna.Bootstrap;
using Luna.Network;
using Luna.Player;
using Luna.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
namespace Luna.Tests
{
    public sealed class ValleyPreview : MonoBehaviour
    {
        string directory;
        bool walk,ready;
        FreeOrbitCamera orbit;
        Terrain tile;
        int errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            var args=Environment.GetCommandLineArgs();
            int k=Array.IndexOf(args,"-luna-valley-visit");
            bool walk=Array.IndexOf(args,"-luna-valley-walk")>=0;
            if(!walk && (k<0||k+1>=args.Length))return;
            var probe=new GameObject("Windmill field visit").AddComponent<ValleyPreview>();
            probe.walk=walk;
            if(!walk)probe.directory=args[k+1];
            if(!walk)Application.runInBackground=true;
            Application.logMessageReceived+=probe.Errors;
        }
        void Errors(string message,string trace,LogType type)
        {
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors++;
        }
        void Update()
        {
            if(!walk && Time.realtimeSinceStartup>160)Application.Quit(2);
            if(!ready)return;
            if(Input.GetKeyDown(KeyCode.F6))Place(137,263.65f,107,6,7.1f);
            if(Input.GetKeyDown(KeyCode.F7))Place(183,243,133,7,9.5f);
            if(Input.GetKeyDown(KeyCode.F8))Place(211,224,151,2,9.6f);
        }
        Vector3 At(float x,float z)=>new Vector3(x,tile.GetPosition().y+tile.SampleHeight(new Vector3(x,0,z))+.07f,z);
        void Place(float x,float z,float yaw,float pitch,float distance)
        {
            if(LunaClient.Instance.Connection.State!=ConnectionState.Disconnected)
                throw new InvalidOperationException("Expected offline");
            var hero=orbit.Target;
            var controller=hero.GetComponent<CharacterController>();
            if(controller)controller.enabled=false;
            hero.SetPositionAndRotation(At(x,z),Quaternion.Euler(0,yaw,0));
            if(controller)controller.enabled=true;
            orbit.Initialize(hero,yaw,pitch,distance);
            Physics.SyncTransforms();
        }
        IEnumerator Shot(string name,float x,float z,float yaw,float pitch,float distance)
        {
            Place(x,z,yaw,pitch,distance);
            var hero=orbit.Target;
            for(int i=0;i<12;i++)yield return null;
            var cam=Camera.main;
            var rt=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32);
            var prev=RenderTexture.active;
            RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});
            RenderTexture.active=rt;
            var frame=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            frame.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);frame.Apply();
            RenderTexture.active=prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(directory,name+".png"),frame.EncodeToPNG());
            int pink=0;
            foreach(var c in frame.GetPixels32())if(c.r>220&&c.b>220&&c.g<35)pink++;
            if(pink>200)Debug.LogError("Missing shader: "+name);
            Destroy(frame);
            Debug.Log($"[Field] {name} hero={hero.position} camera={cam.transform.position} pink={pink}");
        }
        void CheckRoute(string route,params Vector2[] points)
        {
            var hits=new System.Collections.Generic.HashSet<Collider>();
            var radius=.52f;
            var cc=orbit.Target.GetComponent<CharacterController>();
            if(cc) radius=Mathf.Max(radius,cc.radius*cc.transform.lossyScale.x);
            int samples=0;
            var buffer=new Collider[32];
            for(int i=1;i<points.Length;i++)
            {
                int n=Mathf.CeilToInt(Vector2.Distance(points[i-1],points[i])*3);
                for(int j=0;j<=n;j++)
                {
                    var uv=Vector2.Lerp(points[i-1],points[i],(float)j/n);
                    var p=At(uv.x,uv.y);
                    int count=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*(radius+.07f),p+Vector3.up*(2.28f-radius),radius,buffer,~0,QueryTriggerInteraction.Ignore);
                    samples++;
                    for(int l=0;l<count;l++)
                    {
                        var hit=buffer[l];
                        if(hit is TerrainCollider || hit.transform.IsChildOf(orbit.Target))continue;
                        if(hits.Add(hit))
                            Debug.LogWarning($"[Field] obstruction {route} {hit.name} at {p:F2}, object={hit.transform.position:F2}");
                    }
                }
            }
            if(hits.Count>0)errors++;
            Debug.Log($"[Field] walk {route} radius={radius:F2} samples={samples} obstructions={hits.Count}");
        }

        IEnumerator Start()
        {
            if(!walk)Directory.CreateDirectory(directory);
            yield return new WaitForSecondsRealtime(3.4f);
            if(!GameObject.Find("Windmill Valley - Broken Moon"))throw new InvalidOperationException("Valley missing");
            if(CharacterSelectLoginFlow.Instance)Destroy(CharacterSelectLoginFlow.Instance.gameObject);
            yield return null;
            var player=FindAnyObjectByType<PlayableScenePlayer>();
            player.SpawnOrSwitchHero(0);
            for(int i=0;i<18;i++)yield return null;
            orbit=Camera.main.GetComponent<FreeOrbitCamera>();
            tile=Array.Find(Terrain.activeTerrains,t=>t.GetPosition().x==0 && t.GetPosition().z==0);
            Debug.Log("[Field] scene="+SceneManager.GetActiveScene().name+" tile="+tile.name);
            if(walk)
            {
                Place(137,263.65f,107,6,7.1f);
                ready=true;
                Debug.Log("[Field] offline walk ready");
                yield break;
            }
            yield return Shot("01-Village",140,264.9f,111,9,8.4f);
            yield return Shot("02-Meadow",172,253,132,9,9.3f);
            yield return Shot("03-Windmill",203,231,145,2,11);
            yield return Shot("04-Square",156,258,313,9,8f);
            yield return Shot("05-North",179.3f,324.2f,189,14,10);
            yield return Shot("06-Road",160,258.4f,109,8,8.5f);
            yield return Shot("07-Farm",183,242,129,12,12);
            yield return Shot("08-Overview",171,250,309,38,28);
            yield return Shot("09-Arrival",157,278,205,14,9.1f);
            yield return Shot("10-WellRoad",145.1f,262,110,6,7.6f);
            yield return Shot("11-Harvest",163,257,115,6,7.7f);
            yield return Shot("12-Square",151,259,300,7,8.5f);
            yield return Shot("13-Lane",138,266,112,6,7.4f);
            yield return Shot("14-Windward",186,245,133,5,8.2f);
            yield return Shot("15-Bend",149,260,105,7,8.2f);
            yield return Shot("16-Well",141,264,111,6,7.8f);
            yield return Shot("17-Farmland",183,243,133,7,9.5f);
            yield return Shot("18-Sails",211,224,151,2,9.6f);
            yield return Shot("19-VillageGreen",144,262,113,7,9.1f);
            yield return Shot("20-FarmRoad",192,241,137,5.5f,10);
            yield return Shot("21-Mill",202,230,143,1,8.6f);
            yield return Shot("22-Start",143,262.5f,111,7,7.8f);
            yield return Shot("23-Wheat",157.5f,256.45f,120,6,7.4f);
            yield return Shot("24-Sign",215,237,158,6,10.6f);
            yield return Shot("25-Hill",195,239,140,2,9.6f);
            yield return Shot("26-Grain",184,240,135,8,8.6f);
            yield return Shot("27-MillRoad",198,235,142,1,9.6f);
            yield return Shot("28-Fields",175,251,132,6,8.3f);
            yield return Shot("29-Market",140.6f,263.4f,110,5,7.2f);
            yield return Shot("30-WellPath",142,262.7f,110,6,7.5f);
            yield return Shot("31-Street",138.7f,264.76f,110,5,8.7f);
            yield return Shot("32-Thatch",136.2f,265.9f,110,6,8.1f);
            yield return Shot("33-Brook",137,263.65f,107,6,7.1f);
            yield return Shot("34-Gate",134,263,105,5,7.3f);
            yield return Shot("35-Wares",144.5f,264,43,9,5.6f);
            yield return Shot("36-Farmer",174.9f,245.5f,149,12,6.2f);
            yield return Shot("37-Hoe",177,237,358,10,5.9f);
            yield return Shot("38-Gather",222,210.3f,121,11,6.2f);
            yield return Shot("39-Yard",216,214.5f,143,6,7.9f);
            yield return Shot("40-Plaza",144,262.9f,70,7,6.6f);
            yield return Shot("41-Hills",171,246,132,5,8.6f);
            yield return Shot("42-Square",139.2f,264,106,4,7.6f);
            yield return Shot("43-Market",141,263,103,4.8f,8.8f);
            yield return Shot("44-Lane",137.5f,264,107,5,9.1f);
            yield return Shot("45-Bridge",138,262,104,5,7.6f);
            yield return Shot("46-Tiller",182,242,260,9,5);
            yield return Shot("47-Tower",194.6f,239.7f,141,1.5f,10.4f);
            yield return Shot("48-Caravan",169,245,125,6,8);
            var worker=FindAnyObjectByType<HarvestHands>();
            if(!worker)throw new InvalidOperationException("Farmhand missing");
            yield return Shot("49-Fields",173.2f,244.7f,122,7,7.3f);
            var pose=worker.implement.transform.rotation;
            var distance=0f;
            float change=0;
            var startPos=worker.implement.transform.position;
            // Check a whole in-game motion cycle even on a slow or background window.
            float begin=Time.time;
            float minGrip=100,lead=0;int poses=0;
            do
            {
                yield return null;
                change=Mathf.Max(change,Quaternion.Angle(pose,worker.implement.transform.rotation));
                distance=Mathf.Max(distance,Vector3.Distance(startPos,worker.implement.transform.position));
                float h=(worker.implement.position+worker.implement.up*.15f-worker.transform.position).y;
                if(h<minGrip)
                {
                    minGrip=h;
                    lead=Vector3.Dot(worker.implement.up,worker.transform.forward);
                }
                poses++;
            }
            while(Time.time-begin<2.36f);
            Debug.Log($"[Life] stroke samples={poses} grip height={minGrip:F2}m blade forward={lead:F3}");
            if(lead<.12f||minGrip>1.2f)Debug.LogError("Incorrect hoe orientation");
            Debug.Log($"[Life] plow travel={distance:F2}m");
            Debug.Log($"[Life] plow change={change:F2} degrees");
            if(change<.1f)Debug.LogError("Inactive field animation");
            yield return Shot("50-View",136,263,108,4,7.9f);
            yield return Shot("51-Sun",136.2f,262.7f,108,5,7.6f);
            yield return Shot("52-Home",135.3f,263.3f,106,5,7.2f);
            yield return Shot("53-Till",173.45f,242.67f,137,9,6.9f);
            yield return Shot("54-Harvest",172.3f,244.6f,136,4,8.65f);
            yield return Shot("55-Head",144,262,82,6,5.8f);
            yield return Shot("56-Sales",145,263.6f,54,7,5.2f);
            yield return Shot("57-Sails",200.3f,232.7f,141,-5,11.5f);
            yield return Shot("58-Rye",171,243.8f,132,5,7.2f);
            yield return Shot("59-Lane",135.62f,264.25f,110,5,7.5f);
            yield return Shot("60-Mill",219.1f,214,153,7,10.5f);
            yield return Shot("61-Grain",174,244.55f,141,5,6.7f);
            yield return Shot("62-Loam",173f,242.5f,120,6,7.5f);
            yield return Shot("63-Crop",174.5f,244,132,8,6.3f);
            yield return Shot("64-Wheatfield",172.7f,244.3f,136,4,9.2f);
            yield return Shot("65-Millward",199.3f,237,142,1.9f,9.7f);
            yield return Shot("66-Wagon",214,220,145,5,9);
            yield return Shot("67-March",135.7f,263.25f,111,5.7f,7.4f);
            yield return Shot("68-Market",135.4f,264.08f,109,5,7.3f);
            yield return Shot("69-Harvest",172.4f,242.5f,136,6,7.3f);
            yield return Shot("70-Tending",172.3f,241.6f,138,7,7.5f);
            yield return Shot("71-Stubble",172.1f,242.3f,142,6,8.9f);
            yield return Shot("72-Bend",172.3f,241.4f,139,6,7.1f);
            yield return Shot("73-Road",170.1f,242.55f,133,6,7.6f);
            yield return Shot("74-Gold",171.5f,242.2f,137,7,7.7f);
            yield return Shot("75-Country",171.3f,243.1f,133,6,7.5f);
            yield return Shot("76-Evening",172.8f,242.0f,139,6,7.1f);
            var valley=GameObject.Find("Windmill Valley - Broken Moon");
            foreach(var fx in valley.GetComponentsInChildren<ParticleSystem>())
                Debug.Log($"[Life] chimney={fx.name} count={fx.particleCount} loop={fx.main.loop} renderer={fx.GetComponent<Renderer>().sharedMaterial.shader.name}");
            foreach(var actor in valley.GetComponentsInChildren<Animator>())
            {
                if(!actor.isHuman)continue;
                Debug.Log($"[Life] resident {actor.name} controller={actor.runtimeAnimatorController.name} height={actor.humanScale} active={actor.isActiveAndEnabled}");
            }
            Transform sail=null;
            foreach(var t in valley.GetComponentsInChildren<Transform>())
                if(t.name.Contains("Sails")){ sail=t;break; }
            if(!sail)Debug.LogError("Missing sails");
            else
            {
                var initial=sail.rotation;
                yield return new WaitForSecondsRealtime(.55f);
                float delta=Quaternion.Angle(initial,sail.rotation);
                Debug.Log($"[Field] windmill rotation={delta:F2} deg");
                if(delta<.2f)Debug.LogError("Windmill stopped");
            }
            CheckRoute("Arrival",new Vector2(179.3f,324.2f),new Vector2(179,308),new Vector2(172,292),new Vector2(157,277),new Vector2(153,269),new Vector2(147,262));
            CheckRoute("Mill",new Vector2(147,262),new Vector2(161,258),new Vector2(177,258),new Vector2(192,252),new Vector2(212,252),new Vector2(220,236),new Vector2(236,212));
            CheckRoute("Wheat",new Vector2(164,258),new Vector2(173,254),new Vector2(190,243),new Vector2(206,227),new Vector2(217,218),new Vector2(222,210),new Vector2(236,212));
            CheckRoute("Village",new Vector2(137,267),new Vector2(147,262),new Vector2(131,254),new Vector2(108,244));
            Debug.Log("[Field] done errors="+errors);
            Application.Quit(errors==0?0:1);
        }
    }
}
#endif
