using System;
using System.Collections.Generic;
using Luna.Bootstrap;
using Luna.Combat;
using Luna.Player;
using UnityEngine;

namespace Luna.Campaign
{
    // Local presentation only. Movement, hit attribution and rewards are confirmed by GameLogic.
    public sealed class P01Guide : MonoBehaviour
    {
        LunaClient client;
        Anchor anvil, turn, lesson, approach;
        Transform bird, hammer, bracelet, pin;
        AudioSource sound;
        GameObject echo;
        Material bronze, iron, timber, gold, light;
        Mesh silhouette;
        string step;
        Vector3 guide;
        float ringAt, secondAt, swingAt = -10, refreshAt;
        bool aligned, hadSlime, verifying;
        public bool ShowBeacon { set { if (pin && value!=pin.gameObject.activeSelf) pin.gameObject.SetActive(value); } }
        public int KnockCount { get; private set; }
        public bool BirdFlying => bird && bird.gameObject.activeSelf;
        public Vector3 GuidePosition => guide;
        public MonsterEntityView Slime { get; private set; }

        bool forgeOnly;
        public void Strike(float pitch) { if (forgeOnly && sound) Ring(pitch); }

        public void Bind(LunaClient owner, CampaignData data)
        {
            client = owner;
            approach = Array.Find(data.anchors, a=>a.id=="R_36");
            anvil = Array.Find(data.anchors, a => a.id == "WELL_ANVIL");
            turn = Array.Find(data.anchors, a => a.id == "BIRD_STEP");
            lesson = Array.Find(data.anchors, a => a.id == "SLIME_LESSON");
            if (anvil == null || turn == null || lesson == null) { enabled = false; return; }
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Material Finish(string name, Color color, float metal)
            {
                var mat = new Material(shader) { name = name, color = color };
                mat.SetFloat("_Metallic",metal);
                mat.SetFloat("_Smoothness",.38f);
                return mat;
            }
            bronze = Finish("Copper",new Color(.72f,.35f,.13f),.48f);
            timber = Finish("Ash",new Color(.36f,.19f,.09f),0);
            iron = Finish("Forged iron",new Color(.21f,.28f,.37f),.58f);
            gold = Finish("Warm gold",new Color(1,.71f,.24f),.3f);
            light = Finish("Ember",new Color(1,.84f,.39f),0);
            light.EnableKeyword("_EMISSION");
            light.SetColor("_EmissionColor",new Color(1.6f,.88f,.25f));
            Forge();
            var fx = Array.Find(data.resources, r => r.id=="GLOW");
            var cue = Array.Find(data.resources, r => r.id=="KNOCK");
            var effect = fx == null ? null : Resources.Load<GameObject>(fx.key);
            if (effect)
            {
                echo = Instantiate(effect,transform);
                echo.SetActive(false);
                echo.transform.position = anvil.Position + Vector3.up*1.1f;
                echo.transform.localScale = Vector3.one*.45f;
            }
            var source = new GameObject("AnvilEcho");
            source.transform.SetParent(transform,false);
            source.transform.position = anvil.Position+Vector3.up;
            sound = source.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = .35f;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.maxDistance = 38;
            sound.clip = cue == null ? null : Resources.Load<AudioClip>(cue.key);
            forgeOnly=client.CampaignState?.QuestId!="P01";
            if(forgeOnly) return;
            var prefab = Resources.Load<GameObject>("Campaign/Xiaowang");
            bird = prefab ? Instantiate(prefab,transform).transform :
                Part(transform,"Guide",PrimitiveType.Sphere,light,Vector3.zero,Vector3.one*.36f);
            bird.name = "Xiaowang";
            var bounds = new Bounds();
            foreach (var renderer in bird.GetComponentsInChildren<Renderer>())
                if (renderer.enabled) bounds.Encapsulate(renderer.bounds);
            if (prefab && bounds.size.y > .01f)
                bird.localScale *= Mathf.Clamp(.76f/bounds.size.y,.05f,5);
            bird.gameObject.SetActive(false);
            pin = new GameObject("TaskBeacon").transform;
            pin.SetParent(transform,false);
            pin.gameObject.SetActive(false);
            var jewel = Part(pin,"Moon",PrimitiveType.Cube,light,Vector3.zero,new Vector3(.23f,.23f,.23f));
            jewel.localRotation = Quaternion.Euler(45,0,45);
            Part(pin,"Spark",PrimitiveType.Sphere,gold,Vector3.down*.34f,Vector3.one*.09f);
            ringAt = Time.time+.4f;
            refreshAt = Time.time+7;
        }

        static Transform Part(Transform parent,string name,PrimitiveType shape,Material mat,Vector3 p,Vector3 size)
        {
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = name;
            obj.transform.SetParent(parent,false);
            obj.transform.localPosition = p;
            obj.transform.localScale = size;
            obj.GetComponent<Renderer>().sharedMaterial = mat;
            var collider = obj.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            return obj.transform;
        }

        void Forge()
        {
            var root = new GameObject("WellAnvil").transform;
            root.SetParent(transform,false);
            root.SetPositionAndRotation(anvil.Position,Quaternion.Euler(0,anvil.yaw,0));
            // Keep the local CharacterController outside the stump. Only the server
            // confirms interaction distance, irrespective of collision or camera angle.
            var solid=root.gameObject.AddComponent<BoxCollider>();
            solid.center=new Vector3(0,.56f,0);
            solid.size=new Vector3(.93f,1.12f,.68f);
            void Block(string tag,Material mat,float y,Vector3 size) =>
                Part(root,tag,PrimitiveType.Cube,mat,Vector3.up*y,size);
            Part(root,"Stump",PrimitiveType.Cylinder,timber,Vector3.up*.25f,new Vector3(.9f,.37f,.9f));
            foreach (float y in new[]{.08f,.52f})
                Part(root,"Hoop",PrimitiveType.Cylinder,bronze,Vector3.up*y,new Vector3(.93f,.038f,.93f));
            Block("Foot",iron,.67f,new Vector3(.8f,.12f,.55f));
            // Extruded waist, heel and tapered horn, with separate normals at the forged edges.
            var profile = new [] {
                new Vector4(-.80f,.98f,1.04f,.02f), new Vector4(-.48f,.90f,1.09f,.14f),
                new Vector4(-.32f,.72f,1.12f,.22f), new Vector4(-.17f,.80f,1.12f,.22f),
                new Vector4(.19f,.80f,1.12f,.22f), new Vector4(.33f,.72f,1.12f,.22f),
                new Vector4(.36f,.92f,1.12f,.22f), new Vector4(.60f,1.0f,1.12f,.22f)};
            var points = new List<Vector3>();
            var faces = new List<int>();
            Vector3 Corner(int i,int j)
            {
                var p=profile[i]; j%=4;
                return new Vector3(p.x,j==0 || j==3?p.y:p.z,j<2?-p.w:p.w);
            }
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int start=points.Count;
                points.AddRange(new[]{a,b,c,d});
                faces.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
            }
            for (int i=1;i<profile.Length;i++)
                for (int j=0;j<4;j++)
                    Quad(Corner(i-1,j),Corner(i-1,j+1),Corner(i,j+1),Corner(i,j));
            int k=profile.Length-1;
            Quad(Corner(0,3),Corner(0,2),Corner(0,1),Corner(0,0));
            Quad(Corner(k,0),Corner(k,1),Corner(k,2),Corner(k,3));
            silhouette = new Mesh { name="Blacksmith anvil" };
            silhouette.SetVertices(points);
            silhouette.SetTriangles(faces,0);
            silhouette.RecalculateNormals();
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = silhouette;
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterial = iron;
            Block("Face",bronze,1.13f,new Vector3(.94f,.025f,.47f));
            bracelet = Part(root,"Old wristguard",PrimitiveType.Cylinder,gold,
                new Vector3(.26f,1.25f,0),new Vector3(.22f,.14f,.22f));
            bracelet.localRotation = Quaternion.Euler(90,0,0);
            hammer=new GameObject("ReturnKnock").transform;
            hammer.SetParent(root,false);
            hammer.localPosition = new Vector3(-.46f,1.27f,.02f);
            Part(hammer,"Handle",PrimitiveType.Cylinder,timber,new Vector3(.26f,0,0),
                new Vector3(.065f,.32f,.065f)).localRotation=Quaternion.Euler(0,0,90);
            Part(hammer,"Mallet",PrimitiveType.Cube,iron,new Vector3(.53f,0,0),new Vector3(.21f,.25f,.2f));
            Part(hammer,"Band",PrimitiveType.Cube,gold,new Vector3(.53f,0,0),new Vector3(.22f,.07f,.21f));
        }

        void Ring(float pitch)
        {
            ++KnockCount;
            swingAt=Time.time;
            sound.pitch=pitch;
            if (sound.clip) sound.PlayOneShot(sound.clip,.75f);
            if (echo) { echo.SetActive(false); echo.SetActive(true); }
        }

        void OnDestroy()
        {
            foreach (var mat in new[]{bronze,iron,timber,gold,light}) if (mat) Destroy(mat);
            if (silhouette) Destroy(silhouette);
        }

        static float Distance(Vector3 a,Vector3 b)
        {
            a.y=b.y=0;
            return (a-b).magnitude;
        }

        async System.Threading.Tasks.Task RecoverLessonAsync()
        {
            // A campaign query recovers an unobserved commit. If the chapter is
            // still here, recover a missed monster ENTER from the same map too.
            verifying=true;
            try
            {
                if (await client.RefreshCampaignAsync() && this && client &&
                    client.WristguardGuide==this && client.CampaignState?.StepId=="P01_SLIME" &&
                    !Slime && client.TryLastAcceptedPose(out var p) && Distance(p,lesson.Position)<65)
                    await client.RequestWorldSnapshotAsync(background:true);
            }
            finally { verifying=false; }
        }

        void Update()
        {
            if (!client || client.CampaignState==null || !client.IsOnSuzhou ||
                !client.TryLastAcceptedPose(out var player)) return;
            float now=Time.time;
            if(forgeOnly) {
                float dt=now-swingAt;
                if(echo && dt>1.2f && echo.activeSelf) echo.SetActive(false);
                hammer.localRotation=Quaternion.Euler(0,0,dt<.46f ? Mathf.Sin(dt*6.83f)*52:0);
                bracelet.GetComponent<Renderer>().sharedMaterial=dt<.34f?light:gold;
                return;
            }
            var next=client.CampaignState.StepId;
            if (step!=next)
            {
                if (step=="P01_KNOCK" && next=="P01_FOLLOW")
                {
                    secondAt=0;
                    Ring(.86f);
                }
                step=next;
                guide = step=="P01_FOLLOW" ? anvil.Position : turn.Position;
                bird.gameObject.SetActive(step!="P01_KNOCK");
                refreshAt=now+7;
            }
            var camera=Camera.main;
            var goal=anvil.Position;
            if (step=="P01_KNOCK")
            {
                if (!aligned && camera && Distance(player,goal)>30 &&
                    camera.TryGetComponent<FreeOrbitCamera>(out var orbit) && orbit.Target)
                {
                    var d=(approach!=null && player.z>approach.z+5 ? approach.Position : goal)-player;
                    orbit.Yaw=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
                    aligned=true;
                }
                if (now>=ringAt && Distance(player,goal)<24)
                {
                    Ring(1.05f);
                    secondAt=now+.46f;
                    ringAt=now+10;
                }
                if (secondAt>0 && now>=secondAt) { Ring(1.05f); secondAt=0; }
            }
            else
            {
                goal = turn.Position;
                if (step=="P01_SLIME")
                {
                    goal=lesson.Position;
                    if (!Slime || Slime.IsDead)
                    {
                        Slime=null;
                        var presenter=client.GetComponent<CombatWorldPresenter>();
                        if (presenter)
                            foreach (var m in presenter.Monsters.Values)
                                if (m && !m.IsDead && m.DisplayName==lesson.label) { Slime=m; break; }
                    }
                    if (Slime) goal=Slime.transform.position;
                    if (hadSlime && !Slime) refreshAt=now+1.5f;
                    hadSlime=Slime;
                    if (!Slime && !verifying && now>=refreshAt)
                    {
                        refreshAt=now+12;
                        _=RecoverLessonAsync();
                    }
                }
                var landing=goal;
                if (step=="P01_SLIME") landing+=new Vector3(-2,0,2);
                // Fly short legs and wait when the player falls behind. Resume from
                // the player's projection on the route after a reconnect.
                var from=step=="P01_FOLLOW" ? anvil.Position : turn.Position;
                var path=landing-from;
                var progress=Mathf.Clamp01(Vector3.Dot(player-from,path)/Mathf.Max(.1f,path.sqrMagnitude));
                var lead=Vector3.MoveTowards(from+progress*path,landing,4.25f);
                if (Distance(player,guide)<6 || Distance(player,landing)<Distance(guide,landing))
                    guide=Vector3.MoveTowards(guide,lead,6*Time.deltaTime);
                var direction=landing-guide;
                if (direction.sqrMagnitude<.1f || Distance(player,guide)>5) direction=player-guide;
                direction.y=0;
                if (direction.sqrMagnitude>.01f)
                    bird.rotation=Quaternion.Slerp(bird.rotation,Quaternion.LookRotation(direction),Time.deltaTime*8);
                bird.position=guide+Vector3.up*(1.24f+.13f*Mathf.Sin(now*4));
            }
            var t=now-swingAt;
            if (echo && t>1.1f && echo.activeSelf) echo.SetActive(false);
            hammer.localRotation=Quaternion.Euler(0,0,t<.48f?Mathf.Sin(t*6.54f)*48:0);
            bracelet.GetComponent<Renderer>().sharedMaterial = t<.32f ? light : gold;
            var follow=step=="P01_FOLLOW";
            pin.position=(follow?guide:goal)+Vector3.up*((Slime?3.5f:2.55f)+.13f*Mathf.Sin(now*3));
            pin.Rotate(Vector3.up,75*Time.deltaTime,Space.World);
        }
    }
}
