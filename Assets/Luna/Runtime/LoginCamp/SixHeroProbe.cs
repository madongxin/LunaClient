#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine.Rendering;
using System.Threading;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Combat;
using Luna.Gallery;
using Luna.Player;
using Luna.UI;
using UnityEngine;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampDirector
    {
        // 验收构建走营地原有选择和入场逻辑；此入口不进入普通构建。
        internal async Task<ulong> ProbeEnter(uint id, ulong account, string password)
        {
            var c = LunaClient.Instance;
            await c.AccountLoginAsync(account,password,c.Config.port,account==0,false);
            _roster = await c.CreateCharacterAsync("月测"+Guid.NewGuid().ToString("N").Substring(0,7),
                id,Guid.NewGuid().ToString("N"));
            _selected = _roster.Characters.First(ch=>ch.HeroId==id);
            var owner = _roster.AccountId;
            PresentRoster();
            await Task.Delay(450);
            await BeginEnterWorldAsync();
            if(!c.IsOnMap || _state!=CampVisualState.InGame)
                throw new InvalidOperationException("entry "+_errorText);
            return owner;
        }
    }

    public sealed partial class SixHeroProbe : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-luna-six-probe");
            if(i<0 || i+1>=args.Length) return;
            var go=new GameObject("P0 live QA");
            DontDestroyOnLoad(go);
            go.AddComponent<SixHeroProbe>().scope=args[i+1];
        }
        string scope;
        internal static Vector3 Approach;
        static Transform orbit;
        static bool circling;

        // 月轮圣殿中心附近为空旷可行走区。沿半径约 10m 的圆周保持机动，
        // 使用正常的 WASD 输入、角色转身和服务器移动验收，避免站在预警圈内。
        internal static Vector3 DriveAxis()
        {
            if (!circling || !orbit) return Approach;
            var radial=orbit.position-new Vector3(0,0,-7.25f);
            radial.y=0;
            float radius=radial.magnitude;
            if(radius<.5f) return Vector3.right;
            var normal=radial/radius;
            var tangent=Vector3.Cross(Vector3.up,normal);
            return (tangent+normal*Mathf.Clamp((9.5f-radius)*.65f,-1.2f,1.2f)).normalized;
        }
        internal static bool Driving;
        internal static Task EntryChecks = Task.CompletedTask;
        ulong guardedBoss;
        int phases, breaks, rings;
        bool slain;
        float limit;
        int failures, total, hits, echoes, observed, cancels;
        long quickCast;
        bool quickPending;
        void Update()
        {
            if(limit>0 && Time.realtimeSinceStartup>limit)
            {
                Debug.LogError("[P0] timeout");
                Application.Quit(9);
            }
        }
        async Task Wait(Func<bool> done,string phase,int timeout=22000)
        {
            var start=Time.realtimeSinceStartup;
            while(!done())
            {
                if ((Time.realtimeSinceStartup-start)*1000>timeout)
                    throw new TimeoutException(phase+" "+LunaClient.Instance.LastErrorUi);
                await Task.Delay(100);
            }
        }
        void Require(bool ok,string reason)
        {
            if(!ok) throw new InvalidOperationException(reason);
        }

        async void Start()
        {
            // 测试结束后还原独立客户端原有的账号和地图偏好，测试密码仅保存在内存。
            string[] keys={"Luna.LastPasswordAccount","Luna.PlayerId","Luna.DeviceId","Luna.Host",
                "Luna.DisplayName","Luna.LastMapInstanceId","Luna.LastMapTemplateId"};
            string[] ints={"Luna.CharacterGender","Luna.Port","Luna.HeroId"};
            var before=keys.ToDictionary(k=>k,k=>PlayerPrefs.HasKey(k)?PlayerPrefs.GetString(k):null);
            var prior=ints.ToDictionary(k=>k,k=>PlayerPrefs.GetInt(k,int.MinValue));
            Application.runInBackground=true;
            Application.targetFrameRate=45;
            limit=Time.realtimeSinceStartup+660;
            try
            {
                await Task.Delay(5000);
                var c=LunaClient.Instance;
                Require(c && CharacterSelectLoginFlow.IsOpen,"camp");
                var dir=LoginCampDirector.Instance;
                await Wait(()=>dir.State==CampVisualState.LoginIdle,"login stage");
                var ui=FindAnyObjectByType<LoginCampUi>();
                Require(ui,"camp UI");
                await Task.Delay(1000);
                if(FifthStage || scope=="w04" || scope=="p01" || scope=="campaign" || scope=="campaignLegacy")
                    await CampaignRun(c);
                else if(scope.StartsWith("v0", StringComparison.Ordinal))
                    await V0Run(c);
                else
                {
                if(scope=="offline") await CheckLoginFields(ui);
                foreach(var id in new uint[]{0,1,2,3,4,5})
                {
                    ui.Exhibit((int)id,0,false);
                    await Task.Delay(150);
                    var def=HeroCatalog.Get(id);
                    if(scope=="offline") { await Task.Delay(380); Capture(id,0,true); }
                    int previewCount=scope=="offline" ? 6 : 1;
                    for(int k=0;k<previewCount;k++)
                    {
                        var button=GameObject.Find("Exhibit"+k).GetComponent<UnityEngine.UI.Button>();
                        button.onClick.Invoke();
                        var tech=MoonGallery.Book[(int)def.Profession-1,k];
                        await Task.Delay(scope=="offline" ? (int)(1000*(tech.windup+tech.flight+.08f)) : 200);
                        var preview=FindAnyObjectByType<LiveHero>();
                        Require(preview && preview.LastSkill==def.SkillSlots[k].SkillId,"showcase "+id+"/"+k);
                        if(scope=="offline") Capture(id,def.SkillSlots[k].SkillId,true);
                    }
                    var actor=FindObjectsByType<LiveHero>(FindObjectsSortMode.None).FirstOrDefault(x=>x.HeroId==id);
                    Require(actor && actor.Selected==SixHeroes.VisualIndex(id) &&
                        actor.GetComponentsInChildren<SkinnedMeshRenderer>().Any(x=>x.enabled && x.sharedMaterial && x.sharedMaterial.shader.isSupported),"preview "+id);
                    Debug.Log("[P0] preview "+id+" visual="+actor.Selected);
                }
                if(scope=="offline") { Debug.Log("[P0] offline PASS");Application.Quit(0);return; }
                c.Combat.DamageReceived += d=>{
                    if(d.TargetType!=0) hits++;
                    if(d.AttackerId==c.Session.PlayerId && d.SkillId==101 && d.TargetType==1 && quickPending)
                    {
                        quickPending=false;
                        Debug.Log("[Verdant] Q server contact ms="+(d.ServerTimeMs-quickCast));
                    }
                    if(guardedBoss!=0 && d.TargetId==guardedBoss && d.TargetKilled) slain=true;
                    if(d.AttackerId==c.Session.PlayerId && d.TargetType==1)
                        Debug.Log($"[P0] impact skill={d.SkillId} target={d.TargetId} amount={d.Damage} t={d.ServerTimeMs}");
                };
                c.Combat.TelegraphReceived += t=>{
                    if(guardedBoss!=0 && t.CasterId==guardedBoss)
                    {
                        ++rings;
                        Debug.Log("[Duel] warning delay="+(t.TriggerAtMs-t.ServerTimeMs));
                    }
                };
                c.Combat.BuffReceived += b=>{
                    if(b.BuffId==1006 || (b.BuffId>=1201 && b.BuffId<=1222))
                        Debug.Log($"[Verdant] state={b.BuffId} on={b.Active} mine={b.TargetId==c.Session.PlayerId || b.CasterPlayer==c.Session.PlayerId} dt={b.ExpireAtMs-b.ServerTimeMs}");
                    if(guardedBoss!=0 && b.TargetId==guardedBoss)
                    {
                        if(b.BuffId==1122) phases|=1;
                        if(b.BuffId==1123) phases|=2;
                        if(b.BuffId==1114) ++breaks;
                    }
                    if (b.BuffId>=1100 && b.BuffId<=1123)
                    {
                        if (b.BuffId==1100 && b.TargetId==c.Session.PlayerId) ++cancels;
                        Debug.Log($"[Duel] signal={b.BuffId} self={b.TargetId==c.Session.PlayerId}");
                    }
                    if (b.BuffId==1099 && b.TargetId==c.Session.PlayerId)
                        Debug.Log("[P0] interrupted");
                };
                c.Combat.SkillCastReceived += cast=>{
                    if(cast.CasterType!=0)return;
                    if(cast.CasterId==c.Session.PlayerId)
                    {
                        ++echoes;
                        if(cast.SkillId==101) { quickCast=cast.ServerTimeMs; quickPending=true; }
                    }
                    else
                    {
                        ++observed;
                        if(c.GetComponent<LunaWorldBinder>().TryGetRemoteTransform(cast.CasterId,out var remote))
                        {
                            var actor = remote.GetComponentInChildren<LiveHero>();
                            if(actor) Debug.Log("[P0] observed hero="+actor.HeroId+" cast="+cast.SkillId+" visual="+actor.Selected+" last="+actor.LastSkill);
                        }
                        else Debug.Log("[P0] caster outside view skill="+cast.SkillId+" inAOI="+c.Aoi.Entities.ContainsKey(cast.CasterId));
                    }
                };
                string password = null;
                ulong account = 0;
                int count = 0;
                foreach(char ch in scope)
                {
                    uint id=(uint)(ch-'0');
                    Require(id<6,"template");
                    await Wait(()=>CharacterSelectLoginFlow.IsOpen && !c.IsBusy,"camp ready");
                    Debug.Log("[P0] registering template="+id);
                    if(count++%3==0)
                    {
                        account=0;
                        password="Qa"+Guid.NewGuid().ToString("N");
                    }
                    account=await LoginCampDirector.Instance.ProbeEnter(id,account,password);
                    var def=HeroCatalog.Get(id);
                    Require(c.Session.Attributes.HeroId==id && c.Session.Attributes.ProfessionId==(uint)def.Profession,"profile");
                    Debug.Log("[P0] entry="+id+" job="+def.Profession+" player="+c.Session.PlayerId+" map="+c.Session.MapTemplateId);
                    if (Environment.GetCommandLineArgs().Contains("-luna-valley-battle"))
                    {
                        await TestValley(c,def);
                        Require((await c.LogoutAsync()).AuthorityOk,"valley logout");
                        CharacterSelectLoginFlow.Instance.ReturnToCampFromLogout();
                        await Task.Delay(1800);
                        Require(CharacterSelectLoginFlow.IsOpen,"valley return");
                        Debug.Log("[Valley] return PASS hero="+id);
                        continue;
                    }
                    await MapSkills(c,def,false);
                    int spent=await ReadMana(c);
                    float transition=Time.realtimeSinceStartup;
                    await c.EnterDungeonAsync();
                    await Wait(()=>c.IsDungeon && c.IsOnMap && !c.IsBusy,"dungeon");
                    await CheckMana(c,spent,transition);
                    await MapSkills(c,def,true);
                    if (id>=4 && Environment.GetCommandLineArgs().Contains("-luna-phase-probe"))
                        await TestPhases(c,def);
                    spent=await ReadMana(c);
                    transition=Time.realtimeSinceStartup;
                    await c.EnterSuzhouAsync();
                    await Wait(()=>!c.IsDungeon && c.IsOnMap && !c.IsBusy,"world");
                    await CheckMana(c,spent,transition);
                    await Task.Delay(1800);
                    Require((await c.LogoutAsync()).AuthorityOk,"logout");
                    CharacterSelectLoginFlow.Instance.ReturnToCampFromLogout();
                    await Task.Delay(1800);
                    Require(CharacterSelectLoginFlow.IsOpen,"return");
                    Debug.Log("[P0] return PASS hero="+id+" ok="+total+" echoes="+echoes+" damageEvents="+hits+" observed="+observed);
                }
                }
            }
            catch(Exception e) { Debug.LogError("[P0] "+e);++failures; }
            finally
            {
                Driving=false;
                orbit=null;
                circling=false;
                Approach=Vector3.zero;
                foreach(var pair in before)
                    if(pair.Value==null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key,pair.Value);
                foreach(var pair in prior)
                    if(pair.Value==int.MinValue) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetInt(pair.Key,pair.Value);
                PlayerPrefs.Save();
            }
            Debug.Log("[P0] end failures="+failures+(Environment.GetCommandLineArgs().Contains("-luna-valley-battle")
                ? " castEchoes="+echoes : " accepted="+total));
            Application.Quit(failures==0?0:2);
        }
        async Task<int> ReadMana(LunaClient client)
        {
            await EntryChecks;
            var rsp=await client.RequestAsync(new Luna.Protocol.GameRequest {
                GetSelfProfile=new Luna.Protocol.GetSelfProfileReq { PlayerId=client.Session.PlayerId }
            });
            Require(rsp.Ok && rsp.GetSelfProfile?.Ok==true && rsp.GetSelfProfile.Profile!=null,"profile query");
            return rsp.GetSelfProfile.Profile.Mp;
        }

        async Task CheckMana(LunaClient client,int prior,float start)
        {
            int current=await ReadMana(client);
            float elapsed=Time.realtimeSinceStartup-start;
            float cap=client.Session.Attributes.MaxMp;
            Debug.Log($"[P0] transition prior={prior} current={current} cap={cap} elapsed={elapsed:F2}");
            // 两台 GameLogic 回蓝 tick 的秒边界不同，各预留一次边界。
            Require(current>=prior && current<=cap && current-prior<=3*(Mathf.CeilToInt(elapsed)+1),
                "server mana outside regen budget");
        }

        void VerifyIcons(HeroDefinition def)
        {
            var hud=LunaGameHud.Instance;
            Require(hud,"HUD");
            var widgets=hud.GetComponentsInChildren<UnityEngine.UI.RawImage>()
                .Where(w=>w.enabled && w.texture && w.texture.name=="LunaCombatSkills")
                .OrderBy(w=>w.transform.position.x).ToArray();
            Require(widgets.Length==6,"active HUD icons "+widgets.Length);
            for(int i=0;i<6;i++)
            {
                var tex=LunaIllustrations.Skill(def.SkillSlots[i],i,out var uv);
                Require(widgets[i].texture==tex && widgets[i].uvRect==uv,"HUD index "+i);
            }
            Debug.Log($"[P0] HUD PASS hero={def.HeroId}");
        }

        // 仅离线验收。走真实的画布射线、控件选中与字符校验，不发认证请求。
        async Task CheckLoginFields(LoginCampUi ui)
        {
            var canvas=LunaUiRoot.Instance.WindowCanvas;
            var es=UnityEngine.EventSystems.EventSystem.current;
            var fields=canvas.GetComponentsInChildren<UnityEngine.UI.InputField>();
            var account=fields.Single(x=>x.name=="NickInput");
            var password=fields.Single(x=>x.name=="Password");
            var normal=account.image.color;
            async Task Select(UnityEngine.UI.InputField field)
            {
                var rect=field.image.rectTransform;
                var data=new UnityEngine.EventSystems.PointerEventData(es) {
                    position=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
                };
                var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
                es.RaycastAll(data,hits);
                Require(hits.Count>0 && hits[0].gameObject==field.gameObject,"login hit "+field.name);
                field.OnPointerDown(data);
                field.OnPointerClick(data);
                await Task.Delay(200);
                Require(field.isFocused && field.image.color!=normal && field.caretWidth>=3,"focus "+field.name);
            }

            account.SetTextWithoutNotify("");
            await Select(account);
            account.text="１２3x456";
            Require(ui.AccountText=="123456","digit normalization");
            Capture(9,1,true,true);
            await Select(password);
            Require(!account.isFocused && account.image.color==normal,"blur account");
            password.text="sample";
            Require(password.inputType==UnityEngine.UI.InputField.InputType.Password && !ui.UsingSavedPassword,
                "manual password");
            Capture(9,2,true,true);
            Require(ui.TakePassword(false)=="sample" && password.text=="","consume once");
            es.SetSelectedGameObject(null);
            var testVault=new Luna.Auth.CampCredential("probe-"+Guid.NewGuid().ToString("N"));
            try
            {
                // 独立目标，绝不读写该玩家的 Windows 登录凭据。
                var secret=Guid.NewGuid().ToString("N");
                ui.RestorePassword(testVault,true);
                ui.OnLoginSuccess(123456,secret,true);
                ui.RestorePassword(testVault,true);
                Require(ui.UsingSavedPassword && password.text=="" && ui.TakePassword(false)==secret,"remember password");
                Require(ui.TakePassword(true)=="" && testVault.Matches("123456"),"guest isolation");
                account.text="123457";
                Require(!ui.UsingSavedPassword && ui.TakePassword(false)=="","switch account");
                account.text="123456";
                ui.RestorePassword(testVault,true);
                GameObject.Find("KeepPassword").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Require(!ui.UsingSavedPassword && !testVault.Matches("123456"),"forget password");
            }
            finally { testVault.Forget(); }
            account.SetTextWithoutNotify("");
            await Task.Delay(200);
            Capture(9,0,true);
            Debug.Log("[Moon] account / password focus and input PASS");
        }

        void Capture(uint hero,uint id,bool camp=false,bool syntheticFields=false)
        {
            if(!System.Environment.GetCommandLineArgs().Contains("-luna-cast-frames")) return;
            var camera=Camera.main;
            Require(camera,"game camera");
            var canvas=camp && (FifthStage || scope=="w04") && LunaGameHud.Instance
                ? LunaGameHud.Instance.GetComponentInParent<Canvas>().rootCanvas
                : LunaUiRoot.Instance.WindowCanvas;
            var mode=canvas.renderMode;
            var lens=canvas.worldCamera;
            var depth=canvas.planeDistance;
            if (camp)
            {
                if (!syntheticFields)
                    foreach (var field in canvas.GetComponentsInChildren<UnityEngine.UI.InputField>())
                        field.SetTextWithoutNotify("");
                canvas.renderMode=RenderMode.ScreenSpaceCamera;
                canvas.worldCamera=camera;
                canvas.planeDistance=.32f;
                Canvas.ForceUpdateCanvases();
            }
            var rt=RenderTexture.GetTemporary(camp?1600:960,camp?900:540,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt });
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                var path=System.IO.Path.GetDirectoryName(Application.consoleLogPath);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(path,(camp?"camp":"cast")+$"-{hero}-{id}.png"),tex.EncodeToPNG());
            }
            finally
            {
                if(camp)
                {
                    canvas.renderMode=mode;
                    canvas.worldCamera=lens;
                    canvas.planeDistance=depth;
                }
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(tex);
            }
        }

        // 开发包内使用正常第三人称移动、施法和冷却，禁止上传自造伤害或改写位置。
        void ValleyShot(uint hero,uint index)
        {
            var ui=LunaUiRoot.Instance;
            var layers=new[]{ui.WorldOverlayCanvas,ui.HudCanvas};
            var modes=layers.Select(l=>l.renderMode).ToArray();
            var depths=layers.Select(l=>l.planeDistance).ToArray();
            var cams=layers.Select(l=>l.worldCamera).ToArray();
            try
            {
                foreach(var canvas in layers)
                {
                    canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera=Camera.main;
                    canvas.planeDistance=.36f;
                }
                Canvas.ForceUpdateCanvases();
                Capture(hero,index);
            }
            finally
            {
                for(int i=0;i<layers.Length;i++)
                {
                    layers[i].renderMode=modes[i];
                    layers[i].worldCamera=cams[i];
                    layers[i].planeDistance=depths[i];
                }
            }
        }

        // 仅在显式指定验收参数时沿村外道路行走。使用正式的移动、技能和血条，不干预随机结果。
        async Task TestValley(LunaClient c,HeroDefinition hero)
        {
            var view=c.GetComponent<CombatWorldPresenter>();
            var binder=c.GetComponent<LunaWorldBinder>();
            await Wait(()=>binder && binder.LocalPawn && view && view.Monsters.Count>0,"valley spawn");
            await Task.Delay(1800);
            Require(GameObject.Find("Windmill Valley - Broken Moon"),"Windmill scene");
            bool march=Environment.GetCommandLineArgs().Contains("-luna-valley-march");
            var waypoints=march ? new[]{new Vector3(215,0,305),new Vector3(227,0,283),
                new Vector3(236,0,255),new Vector3(243,0,222),new Vector3(250,0,202)}
                : new[]{new Vector3(187,0,309)};
            var seen=new System.Collections.Generic.HashSet<uint>();
            var spells=new System.Collections.Generic.HashSet<uint>();
            int control=0, castStart=echoes;
            bool closeToBoss=false, veiled=false;
            void OnWarning(Luna.Protocol.CombatTelegraphPush t)
            {
                if(spells.Add(t.SkillId))Debug.Log($"[Valley] warning={t.SkillId} duration={t.TriggerAtMs-t.ServerTimeMs}");
            }
            void OnControl(Luna.Protocol.CombatBuffPush b)
            {
                if(b.Active && b.BuffId==1208 && b.CasterPlayer==c.Session.PlayerId)
                {
                    control++;
                    Debug.Log($"[Valley] stun ms={b.ExpireAtMs-b.ServerTimeMs}");
                }
            }
            c.Combat.TelegraphReceived+=OnWarning;
            c.Combat.BuffReceived+=OnControl;
            Driving=true;
            try
            {
                foreach(var wp in waypoints)
                {
                    float until=Time.realtimeSinceStartup+12;
                    while(Time.realtimeSinceStartup<until && !c.Session.IsDead)
                    {
                        foreach(var m in view.Monsters.Values)
                            if(m && seen.Add(m.TemplateId)) Debug.Log($"[Valley] template={m.TemplateId} name={m.DisplayName}");
                        var delta=wp-binder.LocalPawn.position;
                        delta.y=0;
                        if(delta.magnitude<1.6f) break;
                        Approach=delta.normalized;
                        await Task.Delay(85);
                    }
                    Debug.Log("[Valley] position="+binder.LocalPawn.position+" goal="+wp);
                    if(c.Session.IsDead) break;
                }
                Approach=Vector3.zero;
                await Task.Delay(430);
                var start=Time.realtimeSinceStartup;
                var next=start;
                uint[] order=hero.HeroId>=4 ? new uint[]{404,402,401,403,406,405,401,403,401}
                    : new uint[]{101,103,113,115,116,101,112,101};
                int n=0;
                uint frame=0;
                bool stunned=false, warning=false;
                while(Time.realtimeSinceStartup-start<19 && !c.Session.IsDead)
                {
                    var mob=view.FindNearestAliveMonster(binder.LocalPawn.position,22);
                    if(mob) c.Combat.State.SelectedTargetId=mob.MonsterId;
                    if(march && mob && mob.TemplateId==2002)
                    {
                        closeToBoss=true;
                        var curtain=mob.GetComponent<VaultSightline>();
                        Require(curtain,"guardian sightline");
                        if(!veiled && curtain.Coverage>.95f)
                        {
                            veiled=true;
                            ValleyShot(hero.HeroId,850);
                        }
                    }
                    if(Time.realtimeSinceStartup>=next && mob)
                    {
                        var skill=order[n++%order.Length];
                        if(c.Combat.State.RemainingCooldown(skill)<=0)
                        {
                            PlayerCombatController.Instance.TryCastSkill(skill);
                            next=Time.realtimeSinceStartup+1.15f;
                        }
                        else next=Time.realtimeSinceStartup+.15f;
                    }
                    var elapsed=Time.realtimeSinceStartup-start;
                    bool snap=(!warning && c.Combat.State.Telegraphs.Count>0) || (!stunned && control>0);
                    if(snap || (frame<5 && elapsed>frame*2.3f+1.5f))
                    {
                        warning|=c.Combat.State.Telegraphs.Count>0;
                        stunned|=control>0;
                        ValleyShot(hero.HeroId,800+frame++);
                        var badges=LunaUiRoot.Instance.GetComponentsInChildren<UnityEngine.UI.Text>()
                            .Where(t=>t.name=="State" && t.gameObject.activeInHierarchy).Select(t=>t.text);
                        Debug.Log("[Valley] badges="+string.Join("|",badges));
                    }
                    await Task.Delay(65);
                }
                int casts=echoes-castStart;
                Debug.Log($"[Valley] seen={seen.Count} attacks={spells.Count} stuns={control} hp={c.Session.Attributes.Hp} castEchoes={casts} veil={veiled}");
                Require(spells.Count>0 && casts>0 && (!march || closeToBoss),"valley encounter");
            }
            finally
            {
                c.Combat.TelegraphReceived-=OnWarning;
                c.Combat.BuffReceived-=OnControl;
                Approach=Vector3.zero;
                Driving=false;
            }
        }

        async Task TestPhases(LunaClient client,HeroDefinition hero)
        {
            var presenter=client.GetComponent<CombatWorldPresenter>();
            var binder=client.GetComponent<LunaWorldBinder>();
            await Wait(()=>presenter.Monsters.Values.Any(v=>v && v.IsBoss && !v.IsDead),"boss visible");
            var boss=presenter.Monsters.Values.First(v=>v && v.IsBoss && !v.IsDead);
            guardedBoss=boss.MonsterId;
            Driving=true;
            bool closing=true;
            Debug.Log($"[Duel] approach hero={hero.HeroId} pawn={binder.LocalPawn.position} boss={boss.transform.position} frozen={client.MovesFrozen}");
            phases=breaks=rings=0;
            slain=false;
            var start=Time.realtimeSinceStartup;
            try
            {
                while (boss && !slain && !boss.IsDead && !client.Session.IsDead && Time.realtimeSinceStartup-start<165)
                {
                    var delta=boss.transform.position-binder.LocalPawn.position;
                    delta.y=0;
                    if (closing && delta.magnitude>16)
                    {
                        Approach=delta.normalized;
                        await Task.Delay(80);
                        continue;
                    }
                    Approach=Vector3.zero;
                    if (closing)
                    {
                        await Task.Delay(550);
                        Require(client.TryLastAcceptedPose(out var pos),"boss approach ack");
                        var range=Vector3.ProjectOnPlane(boss.transform.position-pos,Vector3.up).magnitude;
                        Debug.Log($"[Duel] approach ack={pos} pawn={binder.LocalPawn.position} bossDistance={range:F2}");
                        Require(range<19,"boss range");
                        closing=false;
                        orbit=binder.LocalPawn;
                        circling=true;
                    }
                    int mp=(int)client.Session.Attributes.Mp;
                    bool Ready(uint id)=>client.Combat.State.RemainingCooldown(id)<=0 &&
                        mp>=HeroCatalog.FindSkillSlot(id).MpCost;
                    // 远离近战，优先单体锁定。只在读条或破防的静止窗口投下范围技能。
                    bool stationary=client.Combat.State.Telegraphs.Any(t=>t.CasterId==guardedBoss) ||
                        (client.Combat.State.EntityBuffs.TryGetValue(guardedBoss,out var list) && list.Any(b=>b.BuffId==1114));
                    uint skill=Ready(405) && mp>45 && delta.magnitude<6 ? 405u :
                        Ready(402) && mp>20 && delta.magnitude<16 ? 402u :
                        stationary && Ready(403) && mp>18 && delta.magnitude<16 ? 403u :
                        stationary && Ready(406) && mp>58 && delta.magnitude<18 ? 406u : 401u;
                    if(!Ready(skill) || delta.magnitude>21) { await Task.Delay(95); continue; }
                    var aim=skill==405?binder.LocalPawn.position:boss.transform.position;
                    var result=await client.Combat.CastSkillAsync(skill,skill==405?0:guardedBoss,aim,
                        Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,CancellationToken.None);
                    Require(result!=null && result.Ok,"boss cast "+skill+" "+result?.ErrorCode);
                    await Task.Delay((int)(MoonGallery.ActionLock(skill)*1000)+165);
                }
                Debug.Log($"[Duel] boss hero={hero.HeroId} phaseMask={phases} breaks={breaks} rings={rings} slain={slain} elapsed={Time.realtimeSinceStartup-start:F1}");
                Require(phases==3 && breaks>0 && rings>0 && slain,"boss phases");
            }
            finally
            {
                guardedBoss=0;
                circling=false;
                orbit=null;
                await Task.Delay(600);
                Driving=false;
                Approach=Vector3.zero;
            }
        }

        async Task MapSkills(LunaClient c,HeroDefinition h,bool dungeon)
        {
            var beforeGC = GC.CollectionCount(0);
            int frames = Time.frameCount;
            float start = Time.realtimeSinceStartup;
            await Task.Delay(2500);
            var binder=c.GetComponent<LunaWorldBinder>();
            await Wait(()=>binder && binder.LocalPawn && binder.LocalPawn.GetComponentInChildren<LiveHero>(),"visual");
            var actor=binder.LocalPawn.GetComponentInChildren<LiveHero>();
            Require(actor.HeroId==h.HeroId,"model identity");
            VerifyIcons(h);
            var presenter=c.GetComponent<CombatWorldPresenter>();
            var order = h.HeroId/2==1 ? new[]{0,2,1,3,4,5} :
                h.HeroId>=4 ? new[]{3,1,0,2,5,4} : new[]{0,1,2,3,4,5};
            if(dungeon && (h.HeroId<2 || h.HeroId>=4))
            {
                // 从出生点用普通行走接近目标，绝不写入坐标或跳过地图校验。
                Driving=true;
                var until=Time.realtimeSinceStartup+8;
                try
                {
                    while(Time.realtimeSinceStartup<until && !c.Session.IsDead)
                    {
                        var mob=presenter.FindNearestAliveMonster(binder.LocalPawn.position,45);
                        if(!mob) break;
                        var delta=mob.transform.position-binder.LocalPawn.position;
                        delta.y=0;
                        if(delta.magnitude<(h.HeroId<2?3.3f:12f)) break;
                        Approach=delta.normalized;
                        await Task.Delay(70);
                    }
                    Approach=Vector3.zero;
                    await Task.Delay(350);
                }
                finally { Approach=Vector3.zero; Driving=false; }
            }
            foreach(var slot in order.Select(i=>h.SkillSlots[i]))
            {
                float remain=c.Combat.State.RemainingCooldown(slot.SkillId);
                if(remain>0) Debug.Log("[P0] retained cooldown skill="+slot.SkillId+" remain="+remain);
                await Wait(()=>c.Combat.State.RemainingCooldown(slot.SkillId)<=0,"cooldown");
                if(c.Session.IsDead) await Wait(()=>!c.Session.IsDead,"respawn");
                if(c.Session.Attributes.Mp<slot.MpCost)
                {
                    var deadline=Time.realtimeSinceStartup+12;
                    while(await ReadMana(c)<slot.MpCost && Time.realtimeSinceStartup<deadline)
                        await Task.Delay(1050);
                }
                var pos=binder.LocalPawn.position;
                var nearest=presenter.FindNearestAliveMonster(pos,Mathf.Max(1,slot.Range-.15f));
                Vector3 aim=slot.IsSelfBuff ? pos : nearest ? nearest.transform.position :
                    pos+binder.LocalPawn.forward*Mathf.Min(slot.Range*.8f,4);
                var yaw=Quaternion.LookRotation((aim-pos).sqrMagnitude>.001f ? aim-pos : binder.LocalPawn.forward).eulerAngles.y;
                var reply=await c.Combat.CastSkillAsync(slot.SkillId,nearest && !slot.IsSelfBuff ? nearest.MonsterId : 0UL,aim,yaw,CancellationToken.None,dungeon && slot.SkillId==113);
                if(reply!=null && slot.SkillId==112)
                    Debug.Log("[Verdant] step="+reply.Stepped+" targeted="+(nearest!=null));
                if(reply!=null && slot.SkillId==113)
                {
                    Debug.Log("[Verdant] brace="+reply.Braced);
                    if(reply.Braced) actor.Brace();
                }
                var ok=reply!=null && reply.Ok;
                Debug.Log("[P0] cast hero="+h.HeroId+" map="+c.Session.MapTemplateId+" skill="+slot.SkillId+" ok="+ok+" code="+reply?.ErrorCode+" mp="+reply?.RemainMp+" cd="+reply?.CooldownMs);
                if(ok)
                {
                    ++total;
                    Require(Mathf.Abs(reply.CooldownMs-slot.Cooldown*1000)<1,"catalog cooldown");
                }
                else ++failures;
                var tech=MoonGallery.Book[(int)h.Profession-1,Array.IndexOf(h.SkillSlots,slot)];
                int contact=(int)((tech.windup+(tech.hits>1 || slot.IsSelfBuff ? tech.flight+.11f : Mathf.Max(.066f,tech.flight*.76f)))*1000);
                await Task.Delay(contact);
                if(!dungeon && ok) Capture(h.HeroId,slot.SkillId);
                await Task.Delay(Mathf.Max(1160,(int)(MoonGallery.ActionLock(slot.SkillId)*1000)+220)-contact);
                if(ok && slot.SkillId==112 && reply.Stepped)
                {
                    Require(c.TryLastAcceptedPose(out var landing),"step receipt");
                    var approved=new Vector3(reply.StepX,0,reply.StepZ);
                    Require(Vector3.ProjectOnPlane(landing-approved,Vector3.up).magnitude<.45f &&
                        Vector3.ProjectOnPlane(binder.LocalPawn.position-approved,Vector3.up).magnitude<.45f,
                        "step landing drift");
                    Debug.Log("[Verdant] step landing PASS hero="+h.HeroId);
                }
                if(ok && actor && actor.LastSkill!=slot.SkillId)
                {
                    Debug.LogWarning("[P0] missed display "+slot.SkillId+" actual="+actor.LastSkill);
                    failures++;
                }
            }
            if (!dungeon)
            {
                // 用足够长的前摇测取消，130ms 快斩在高 RTT 下可能已不可取消。
                var first=h.SkillSlots[h.HeroId<2 ? 2 : h.HeroId>=4 ? 1 : 0].SkillId;
                await Wait(()=>c.Combat.State.RemainingCooldown(first)<=0,"cancel cooldown");
                var pos=binder.LocalPawn.position;
                var before=cancels;
                var prepare=await c.Combat.CastSkillAsync(first,0,pos+binder.LocalPawn.forward*2,0,CancellationToken.None);
                Require(prepare!=null && prepare.Ok,"prepare roll");
                Driving=true;
                PlayerCombatController.Instance.TryCastSkill(901);
                await Wait(()=>actor && actor.LastSkill==901 && c.Combat.State.RemainingCooldown(901)>0,"roll");
                await Task.Delay(850);
                // 换角后 MOVE 成功也要检查回执是否进入当前角色的位置缓存。
                await Wait(()=>c.TryLastAcceptedPose(out var p) &&
                    Vector3.ProjectOnPlane(p-binder.LocalPawn.position,Vector3.up).magnitude<.55f,
                    "roll receipt convergence");
                Driving=false;
                Require(c.TryLastAcceptedPose(out var ack),"roll position");
                float distance=Vector3.ProjectOnPlane(ack-pos,Vector3.up).magnitude;
                Debug.Log($"[Duel] roll ack={ack} initial={pos} pawn={binder.LocalPawn.position} distance={distance:F2}");
                Require(distance>1.5f && distance<6,"roll displacement");
                Require(cancels==before+1 && !actor.Rolling,"cancel receipt");
                Debug.Log("[Duel] roll + cancel PASS hero="+h.HeroId);
                if(h.HeroId<2)
                {
                    bool previous=false;
                    for(int hit=0;hit<2;hit++)
                    {
                        await Wait(()=>c.Combat.State.RemainingCooldown(101)<=0,"slash cooldown");
                        int frame=Time.frameCount;
                        PlayerCombatController.Instance.TryCastSkill(101,true);
                        Require(actor.LastSkill==101 && frame==Time.frameCount &&
                            (hit==0 || actor.ReversedStrike!=previous),"instant alternating slash");
                        previous=actor.ReversedStrike;
                        await Wait(()=>c.Combat.State.RemainingCooldown(101)>0,"slash ack");
                        await Task.Delay(720);
                    }
                    Debug.Log("[Verdant] same-frame Q / alternate + ack PASS hero="+h.HeroId);
                }
            }
            Debug.Log("[P0] sample duration="+(Time.realtimeSinceStartup-start)+" frames="+(Time.frameCount-frames)+" gen0="+(GC.CollectionCount(0)-beforeGC));
            Debug.Log("[P0] map complete dungeon="+dungeon+" template="+h.HeroId+" failures="+failures);
        }
    }
}
#endif

