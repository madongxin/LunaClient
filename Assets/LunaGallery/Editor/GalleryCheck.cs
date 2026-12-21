using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Luna.Gallery;
using Luna.Bootstrap;

[InitializeOnLoad]
public static class GalleryCheck
{
    const string Key="Luna.MoonGallery.Check";
    static string Folder => Path.GetDirectoryName(Application.consoleLogPath);
    static GalleryCheck()
    {
        EditorApplication.playModeStateChanged+= OnPlay;
        EditorApplication.update+=Watch;
    }
    static double exitAt;
    static int exitCode;
    static void Watch()
    {
        if (exitAt>0 && EditorApplication.timeSinceStartup>exitAt)
        {
            exitAt=0;
            EditorApplication.Exit(exitCode);
            return;
        }
        if(!SessionState.GetBool(Key,false))return;
        if(EditorApplication.timeSinceStartup > SessionState.GetFloat(Key+".deadline",float.MaxValue))
        {
            Debug.LogError("[Gallery] timed out");
            Finish(false);
        }
    }
    public static void Run()
    {
        if(!Application.isBatchMode) return;
        try
        {
            EditorSceneManager.OpenScene(GalleryTools.Scene);
            EditorSceneManager.OpenScene("Assets/Luna/Scenes/MoonVault.unity");
            Need(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)=="Assets/TerrainDemoScene_URP/Scenes/TerrainDemoScene.unity","terrain pin not restored");
            EditorSceneManager.OpenScene(GalleryTools.Scene);
            Need(AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene)==GalleryTools.Scene,"offline entry was not pinned");
            Debug.Log("[Gallery] gallery -> game -> gallery pin PASS");
            SessionState.SetBool(Key+".ok",false);
            SessionState.SetBool(Key,true);
            SessionState.SetFloat(Key+".deadline",(float)EditorApplication.timeSinceStartup+440);
            EditorApplication.EnterPlaymode();
        }
        catch(Exception ex){ Debug.LogException(ex);EditorApplication.Exit(1); }
    }
    static void OnPlay(PlayModeStateChange state)
    {
        if(!SessionState.GetBool(Key,false)) return;
        if(state==PlayModeStateChange.EnteredPlayMode)
        {
            var g=UnityEngine.Object.FindAnyObjectByType<MoonGallery>();
            if (!g) {Debug.LogError("[Gallery] wrong play scene");Finish(false);return;}
            g.StartCoroutine(Safe(g));
        }
        if(state==PlayModeStateChange.EnteredEditMode)
        {
            bool ok=SessionState.GetBool(Key+".ok",false);
            SessionState.SetBool(Key,false);
            exitCode=ok?0:1;
            exitAt=EditorApplication.timeSinceStartup+2.5;
        }
    }
    static void Finish(bool ok)
    {
        mix?.Dispose();mix=null;
        SessionState.SetBool(Key+".ok",ok);
        if(EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        else { SessionState.SetBool(Key,false);EditorApplication.Exit(ok?0:1); }
    }
    static IEnumerator RenderMix()
    {
        yield return null;
        while(mix!=null)
        {
            try { mix.Render(); }
            catch(Exception e) { Debug.LogException(e);Finish(false);yield break; }
            yield return null;
        }
    }
    static GalleryMixCheck mix;
    static IEnumerator Safe(MoonGallery g)
    {
        var test=Test(g);
        if(Environment.GetCommandLineArgs().Contains("-galleryMix"))g.StartCoroutine(RenderMix());
        while(true)
        {
            object value;
            try
            {
                if(mix==null && Environment.GetCommandLineArgs().Contains("-galleryMix"))
                    mix=new GalleryMixCheck(Folder);
                if(!test.MoveNext()) {mix?.Check();break;}
                value=test.Current;
            }
            catch(Exception e){ Debug.LogException(e);Finish(false);yield break; }
            yield return value;
        }
        Debug.Log("[Gallery] PLAY PASS");
        Finish(true);
    }
    static void Need(bool ok,string msg)
    {
        if(!ok)throw new Exception("[Gallery] "+msg);
    }
    static void CheckHalo(MoonGallery g,string label)
    {
        // 从法师背饰第一条闭合带的实际顶点测量圆心，避免用生成函数自证。
        var mesh=GameObject.Find("Constellations").GetComponent<MeshFilter>();
        var vertices=mesh.sharedMesh.vertices;
        Vector3 Pair(int i)=>mesh.transform.TransformPoint((vertices[i]+vertices[i+1])*.5f);
        var start=Pair(0);
        var sum=start;
        int count=1;
        while(count*2+1<vertices.Length && (Pair(count*2)-start).sqrMagnitude>1e-8f)
        {
            sum+=Pair(count*2);
            count++;
        }
        Need(count>=10 && count*2+1<vertices.Length,"missing closed ring "+label);
        var rig=g.Subject.GetComponentInChildren<Animator>();
        var left=rig.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        var right=rig.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Vector3 shoulders=(left.position+right.position)*.5f;
        var center=g.lens.WorldToScreenPoint(sum/count);
        var axis=g.lens.WorldToScreenPoint(shoulders);
        float dx=Mathf.Abs(center.x-axis.x);
        Debug.Log($"[Gallery] halo={label} errorX={dx:F4}px center={center} shoulders={axis}");
        Need(dx<1 && center.z>axis.z && center.y>axis.y,"misaligned halo "+label);
    }
    static void Snap(MoonGallery g,string label)
    {
        var cam=g.lens;
        var rt=cam.targetTexture;
        Canvas.ForceUpdateCanvases();
        foreach(var ui in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>())
        {
            var corners=new Vector3[4];
            ((RectTransform)ui.transform).GetWorldCorners(corners);
            Need(corners.Select(cam.WorldToViewportPoint).All(p=>p.x>=0 && p.y>=0 && p.x<=1 && p.y<=1),"clipped button "+ui.name);
        }
        var old=RenderTexture.active;
        var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            cam.Render();
            if(g.Selected==4 || g.Selected==5) CheckHalo(g,label);
            RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            tex.Apply();
            var pixels=tex.GetPixels32();
            if(label=="trial-start" || label.StartsWith("target-"))
            {
                // 比较同一帧中显示与隐藏目标的像素，避免只看到血条和地圈也算通过。
                var body=GameObject.Find("Trial opponent").GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
                var other=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                try
                {
                    foreach(var r in body)r.enabled=false;
                    cam.Render();
                    RenderTexture.active=rt;
                    other.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    other.Apply();
                    var hidden=other.GetPixels32();
                    int changed=0;
                    for(int y=150;y<540;y++)
                    for(int x=425;x<850;x++)
                    {
                        int i=y*rt.width+x;
                        var a=pixels[i];var b=hidden[i];
                        if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>35) changed++;
                    }
                    Debug.Log($"[Trial] visible={label} pixels={changed}");
                    Need(changed>3400 && changed<141000,"incorrect target framing "+label+" count="+changed);
                }
                finally
                {
                    foreach(var r in body)r.enabled=true;
                    UnityEngine.Object.Destroy(other);
                }
            }
            int lit=pixels.Count(c=>c.g>32);
            int pink=pixels.Count(c=>c.r>245 && c.b>245 && c.g<12);
            Debug.Log($"[Gallery] frame={label} lit={lit} pink={pink}");
            File.WriteAllBytes(Path.Combine(Folder,label+".png"),tex.EncodeToPNG());
            Need(lit>5000 && pink<120,"invalid pixels "+label);
        }
        finally
        {
            RenderTexture.active=old;
            UnityEngine.Object.Destroy(tex);
        }
    }
    static string Loadout(MoonGallery g) => string.Join("/",g.Subject.GetComponentsInChildren<Transform>()
        .Select(t=>t.name).Where(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"^(Sword|Bow|Wand|Shield|Arrow)\d+(_[RL])?$")));
    static void Click(string id)
    {
        var button=UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Button>().Single(b=>b.name==id);
        var es=UnityEngine.EventSystems.EventSystem.current;
        var ev=new UnityEngine.EventSystems.PointerEventData(es){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left};
        Need(button.isActiveAndEnabled && button.IsInteractable(),"button "+id);
        Canvas.ForceUpdateCanvases();
        var ray=button.GetComponentInParent<UnityEngine.UI.GraphicRaycaster>();
        // 后台编辑器不绘制 Game View，新生成的按钮必须完成一次实际绘制才有射线深度。
        ray.eventCamera.Render();
        ev.position=ray.eventCamera.WorldToScreenPoint(button.transform.position);
        var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        ray.Raycast(ev,hits);
        Need(hits.Count>0 && hits[0].gameObject==button.gameObject,"blocked "+id+" at "+ev.position+" depth="+button.image.depth+" hits="+string.Join(",",hits.Select(x=>x.gameObject.name)));
        UnityEngine.EventSystems.ExecuteEvents.Execute(hits[0].gameObject,ev,UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
    }
    static IEnumerator Test(MoonGallery g)
    {
        var output=new RenderTexture(1280,720,24);
        g.lens.targetTexture=output;
        g.lens.aspect=1280f/720f;
        for(int i=0;i<5;i++)yield return null;
        Need(LunaClient.Instance==null,"unexpected client");
        Need(g.Welcome && g.roster.Length==12,"invalid roster");
        Need(g.skillMotions.Length==MoonGallery.Heroes*MoonGallery.SkillCount && g.skillMotions.All(c=>c && c.length>0),"skills not linked");
        for(int j=0;j<3;j++)
        for(int k=0;k<MoonGallery.SkillCount;k++)
        {
            int index=2*j*MoonGallery.SkillCount+k;
            Need(g.skillMotions[index]!=g.skillMotions[index+MoonGallery.SkillCount],"identical pair "+index);
        }
        Snap(g,"welcome");
        Click("Login");
        yield return null;
        Need(!g.Welcome,"login button");
        yield return null;
        Click("Trial");
        yield return null;yield return null;
        for(int id=0;id<6;id++)
        {
            Click("Target"+id);
            yield return null;yield return null;
            Snap(g,"target-check-"+id);
        }
        Click("Heroes");
        yield return null;yield return null;
        bool trialOnly=Environment.GetCommandLineArgs().Contains("-galleryTrialOnly");
        for(int i=0;!trialOnly && i<g.roster.Length;i++)
        {
            if(i==6){Click("Bestiary");yield return null; yield return null;}
            Click("Select"+i);
            for(int j=0;j<4;j++) yield return null;
            var anim=g.Subject.GetComponentInChildren<Animator>();
            var renderers=g.Subject.GetComponentsInChildren<SkinnedMeshRenderer>();
            var bones=anim.GetComponentsInChildren<Transform>();
            var before=bones.Select(t=>t.localRotation).ToArray();
            Need(g.Selected==i && anim && renderers.Length>0 && renderers.All(r=>r.sharedMesh) && g.MotionTime>=0,"no actor "+i);
            var weapons=Loadout(g);
            Debug.Log("[Gallery] actor "+i+" "+g.roster[i].prefab.name+" rig="+anim.isHuman+" meshes="+renderers.Length+" weapons="+weapons);
            Snap(g,"actor"+i);
            if(i<MoonGallery.Heroes)
            {
                // 只放大验收截图，保持原机位和视线，方便核对睫毛、刘海和帽檐。
                var camera=g.lens;
                var face=g.Subject.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name.StartsWith("Face"));
                var projection=camera.projectionMatrix;
                var hud=GameObject.Find("Moonlight");
                try
                {
                    var anchor=camera.WorldToViewportPoint(face.bounds.center);
                    var detail=projection;
                    float scale=2.56f;
                    detail.m00*=scale;
                    detail.m11*=scale;
                    detail.m02+=(anchor.x*2-1)*scale;
                    detail.m12+=(anchor.y*2-1)*scale;
                    hud.SetActive(false);
                    camera.projectionMatrix=detail;
                    Snap(g,"portrait-"+i);
                }
                finally { camera.ResetProjectionMatrix();hud.SetActive(true); }
                yield return null;
                Click("Swap");
                yield return null;
                Need(weapons.Length>0 && Loadout(g).Length>0 && weapons!=Loadout(g),"loadout "+i);
                Snap(g,"alt"+i);
                if(i==2 || i==3)
                {
                    string bow=i==2?"Bow1":"Bow2";
                    Need(Loadout(g).Contains(bow),"wrong ranger loadout");
                }
                var decor=g.Subject.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.StartsWith("Gallery ")).ToArray();
                Need(decor.Length==(i%2==1?2:0) && decor.All(r=>r.enabled && r.GetComponent<MeshFilter>().sharedMesh.vertexCount>0),"ornaments "+i);
                if(i%2==1 || i==2 || i==4)
                {
                    const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var yaw=typeof(MoonGallery).GetField("yaw",fields);
                    var zoom=typeof(MoonGallery).GetField("zoom",fields);
                    var savedYaw=yaw.GetValue(g);
                    var savedZoom=zoom.GetValue(g);
                    foreach(var view in new[]{new Vector2(90,5),new Vector2(0,-5),new Vector2(270,0)})
                    {
                        yaw.SetValue(g,view.x);
                        zoom.SetValue(g,view.y);
                        yield return null;
                        yield return null;
                        Snap(g,"angle"+i+"-"+view.x);
                    }
                    yaw.SetValue(g,savedYaw);
                    zoom.SetValue(g,savedZoom);
                    yield return null;
                    yield return null;
                }
            }
            if(i<MoonGallery.Heroes)
            {
                Click("Swap");
                yield return null;
                yield return null;
                var ribbon=GameObject.Find("Constellations").GetComponent<MeshFilter>();
                int idleCount=ribbon.sharedMesh.vertexCount;
                for(int k=1;k<=MoonGallery.SkillCount;k++)
                {
                    var definition=MoonGallery.Book[i/2,k-1];
                    Click("Act"+k);
                    Need(g.ActiveSkill==k,"skill button "+k);
                    yield return new WaitForSeconds(definition.windup+definition.flight+.075f);
                    var motion=bones.Select((t,j)=>Quaternion.Angle(t.localRotation,before[j])).Max();
                    var vfx=GameObject.Find("Constellations").GetComponent<MeshFilter>().sharedMesh;
                    Need(motion>1 && vfx.vertexCount>idleCount+40 && g.HitCount>0,"missing skill "+i+"/"+k+" motion "+motion);
                    Snap(g,"hero"+i+"-skill"+k);
                    if(k==4 && i==1)
                    {
                        Click("Swap");
                        yield return null;
                        Need(g.Alternate && g.ActiveSkill==4,"mid-cast weapon change");
                    }
                    if(k==6)
                    {
                        yield return new WaitForSeconds(.29f);
                        Snap(g,"finale"+i);
                    }
                    yield return new WaitUntil(()=>!g.Acting);
                    Need(g.HitCount==definition.hits && g.Subject.localPosition.sqrMagnitude<.00001f,"skill timeline "+i+"/"+k);
                    Debug.Log($"[Gallery] PASS actor={i} skill={k} hits={g.HitCount} motion={motion:F1} clip={g.skillMotions[i*6+k-1].name}");
                }
                continue;
            }
            for(int k=1;k<=2;k++)
            {
                Click("Act"+k);
                Need(g.Acting,"action "+i);
                yield return new WaitForSeconds((k==1?g.roster[i].action:g.roster[i].special).length*.5f);
                float motion=bones.Select((t,j)=>Quaternion.Angle(t.localRotation,before[j])).Max();
                Debug.Log($"[Gallery] skill={i}/{k} angle={motion}");
                Need(motion>1,"static pose");
                if(k==2) Snap(g,"fx"+i);
            }
        }
        Click("Heroes");
        yield return null;
        yield return null;
        Need(UnityEngine.Object.FindObjectsByType<AudioListener>().Length==1,"audio listener count");
        Click("Trial");
        yield return null;yield return null;
        Need(g.Trial && g.recordings.Length==Enum.GetValues(typeof(GalleryCue)).Length &&
            g.recordings.Select(c=>c.cue).Distinct().Count()==g.recordings.Length &&
            g.recordings.All(c=>c.clip && c.clip.samples>0 && c.clip.loadState==AudioDataLoadState.Loaded &&
                c.gain>0 && c.offset>=0 && c.offset<c.clip.length),"trial audio");
        Debug.Log($"[Trial] loaded {g.recordings.Length} recordings");
        // 六位主角各打一轮古龙，覆盖每个伤害段、第五格不扣血、切目标、死亡去重与复活。
        Click("Target5");
        yield return null;yield return null;
        for(int i=0;i<6;i++)
        {
            Click("Select"+i);
            yield return null;yield return null;
            Need(g.OpponentHP==g.OpponentMax && g.TargetIndex==5,"target reset");
            if(i==0)Snap(g,"trial-start");
            for(int k=1;k<=6;k++)
            {
                int hp=g.OpponentHP,hits=g.TrialHits;
                var def=MoonGallery.Book[i/2,k-1];
                mix?.Mark($"start-{i}-{k}");
                Click("Act"+k);
                if(i==2 || i==3)
                {
                    yield return new WaitForSeconds(def.windup+def.flight*.48f);
                    if(k==4 || k==6)
                    {
                        var active=GameObject.Find("Constellations").GetComponentsInChildren<MeshFilter>();
                        Need(active.Length>=(k==4?6:8),"missing arrow volley");
                        Snap(g,"flight-"+i+"-"+k);
                    }
                    yield return new WaitForSeconds(def.flight*.52f+.095f);
                }
                else yield return new WaitForSeconds(def.windup+def.flight+.095f);
                Need(k==5 ? g.OpponentHP==hp : g.OpponentHP<hp,"damage "+i+"/"+k);
                Need(UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>().Any(t=>t.name=="Combat number" && t.text.Length>0),"missing numbers");
                Snap(g,"trial-"+i+"-"+k);
                yield return new WaitUntil(()=>!g.Acting);
                Need(g.TrialHits==hits+(k==5?0:def.hits) && g.OpponentHP>0,"wrong hit count");
                mix?.Mark($"end-{i}-{k}");
                Debug.Log($"[Trial] PASS actor={i} slot={k} dealt={hp-g.OpponentHP} hp={g.OpponentHP}");
            }
        }
        for(int id=0;id<6;id++)
        {
            Click("Target"+id);
            yield return null;yield return null;
            Snap(g,"target-"+id);
            mix?.Mark("target-"+id);
            int kills=g.Defeated;
            for(int strike=0;strike<6 && g.OpponentHP>0;strike++)
            {
                Click("Act6");
                float deadline=Time.time+3;
                while(g.Acting && g.OpponentHP>0 && Time.time<deadline)yield return null;
            }
            Need(g.OpponentHP==0 && g.Defeated==kills+1,"kill "+id);
            yield return new WaitForSeconds(.19f);
            Snap(g,"defeat-"+id);
            mix?.Mark("defeat-"+id);
            int landed=g.TrialHits;
            g.Act(1);
            yield return new WaitForSeconds(.35f);
            Need(g.TrialHits==landed && g.Defeated==kills+1,"hit corpse "+id);
            yield return new WaitForSeconds(2.18f);
            Need(g.OpponentHP==g.OpponentMax,"respawn "+id);
            Debug.Log($"[Trial] defeat+respawn PASS target={id}");
        }
        Click("Act6");
        yield return null;yield return null;
        Click("ResetTarget");
        yield return new WaitForSeconds(1.15f);
        Need(g.OpponentHP==g.OpponentMax && !g.Acting,"cancel on reset");
        Click("Heroes");
        yield return null;yield return null;
        Click("Select0");
        yield return null;yield return null;
        Need(!g.Trial && GameObject.Find("Trial opponent")==null,"leftover opponent");
        Click("Act6");
        yield return new WaitForSeconds(.18f);
        Click("Audio");
        yield return null;
        Need(!g.lens.GetComponents<AudioSource>().Any(s=>s.isPlaying),"mute did not stop voices");
        Click("Act6");
        yield return null;
        Click("Act1");
        Need(g.Selected==0 && g.ActiveSkill==1 && g.HitCount==0,"interrupt ultimate");
        yield return null;
        Click("Select3");
        yield return null;
        yield return null;
        Click("Act5");
        yield return new WaitForSeconds(.37f);
        Need(g.Subject.localPosition.magnitude>.4f,"no dash");
        Need(!g.lens.GetComponents<AudioSource>().Any(s=>s.isPlaying),"muted skill played");
        Click("Audio");
        Click("Return");
        yield return null;
        Need(g.Welcome && g.Selected==0 && LunaClient.Instance==null,"offline return");
        g.lens.targetTexture=null;
        output.Release();
        UnityEngine.Object.Destroy(output);
    }
}
