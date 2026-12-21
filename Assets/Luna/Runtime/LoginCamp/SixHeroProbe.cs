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

    public sealed class SixHeroProbe : MonoBehaviour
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
        float limit;
        int failures, total, hits, echoes, observed;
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
                foreach(var id in new uint[]{0,1,2,3,4,5})
                {
                    FindAnyObjectByType<LoginCampHeroStage>().SetSelectedHero((int)id,true,true);
                    await Task.Delay(250);
                    var actor=FindObjectsByType<LiveHero>(FindObjectsSortMode.None).FirstOrDefault(x=>x.HeroId==id);
                    Require(actor && actor.Selected==SixHeroes.VisualIndex(id) &&
                        actor.GetComponentsInChildren<SkinnedMeshRenderer>().Any(x=>x.enabled && x.sharedMaterial && x.sharedMaterial.shader.isSupported),"preview "+id);
                    Debug.Log("[P0] preview "+id+" visual="+actor.Selected);
                }
                if(scope=="offline") { Debug.Log("[P0] offline PASS");Application.Quit(0);return; }
                c.Combat.DamageReceived += d=>{
                    if(d.TargetType!=0) hits++;
                    if(d.AttackerId==c.Session.PlayerId && d.TargetType==1)
                        Debug.Log($"[P0] impact skill={d.SkillId} target={d.TargetId} amount={d.Damage} t={d.ServerTimeMs}");
                };
                c.Combat.BuffReceived += b=>{
                    if (b.BuffId==1099 && b.TargetId==c.Session.PlayerId)
                        Debug.Log("[P0] interrupted");
                };
                c.Combat.SkillCastReceived += cast=>{
                    if(cast.CasterType!=0)return;
                    if(cast.CasterId==c.Session.PlayerId) ++echoes;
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
                    await MapSkills(c,def,false);
                    int spent=await ReadMana(c);
                    float transition=Time.realtimeSinceStartup;
                    await c.EnterDungeonAsync();
                    await Wait(()=>c.IsDungeon && c.IsOnMap && !c.IsBusy,"dungeon");
                    await CheckMana(c,spent,transition);
                    await MapSkills(c,def,true);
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
            catch(Exception e) { Debug.LogError("[P0] "+e);++failures; }
            finally
            {
                foreach(var pair in before)
                    if(pair.Value==null) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetString(pair.Key,pair.Value);
                foreach(var pair in prior)
                    if(pair.Value==int.MinValue) PlayerPrefs.DeleteKey(pair.Key); else PlayerPrefs.SetInt(pair.Key,pair.Value);
                PlayerPrefs.Save();
            }
            Debug.Log("[P0] end failures="+failures+" accepted="+total);
            Application.Quit(failures==0?0:2);
        }
        async Task<int> ReadMana(LunaClient client)
        {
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

        void Capture(uint hero,uint id)
        {
            if(!System.Environment.GetCommandLineArgs().Contains("-luna-cast-frames")) return;
            var camera=Camera.main;
            Require(camera,"game camera");
            var rt=RenderTexture.GetTemporary(960,540,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt });
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                var path=System.IO.Path.GetDirectoryName(Application.consoleLogPath);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(path,$"cast-{hero}-{id}.png"),tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(tex);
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
            foreach(var slot in h.SkillSlots)
            {
                float remain=c.Combat.State.RemainingCooldown(slot.SkillId);
                if(remain>0) Debug.Log("[P0] retained cooldown skill="+slot.SkillId+" remain="+remain);
                await Wait(()=>c.Combat.State.RemainingCooldown(slot.SkillId)<=0,"cooldown");
                if(c.Session.IsDead) await Wait(()=>!c.Session.IsDead,"respawn");
                var pos=binder.LocalPawn.position;
                var nearest=presenter.FindNearestAliveMonster(pos,Mathf.Max(1,slot.Range-.15f));
                Vector3 aim=slot.IsSelfBuff ? pos : nearest ? nearest.transform.position :
                    pos+binder.LocalPawn.forward*Mathf.Min(slot.Range*.8f,4);
                var yaw=Quaternion.LookRotation((aim-pos).sqrMagnitude>.001f ? aim-pos : binder.LocalPawn.forward).eulerAngles.y;
                var reply=await c.Combat.CastSkillAsync(slot.SkillId,nearest && !slot.IsSelfBuff ? nearest.MonsterId : 0UL,aim,yaw,CancellationToken.None);
                var ok=reply!=null && reply.Ok;
                Debug.Log("[P0] cast hero="+h.HeroId+" map="+c.Session.MapTemplateId+" skill="+slot.SkillId+" ok="+ok+" code="+reply?.ErrorCode+" mp="+reply?.RemainMp+" cd="+reply?.CooldownMs);
                if(ok)
                {
                    ++total;
                    Require(Mathf.Abs(reply.CooldownMs-slot.Cooldown*1000)<1,"catalog cooldown");
                }
                else ++failures;
                var tech=MoonGallery.Book[(int)h.Profession-1,Array.IndexOf(h.SkillSlots,slot)];
                int contact=(int)((tech.windup+(tech.hits>1 || slot.IsSelfBuff ? tech.flight+.11f : tech.flight*.76f))*1000);
                await Task.Delay(contact);
                if(!dungeon && ok) Capture(h.HeroId,slot.SkillId);
                await Task.Delay(Mathf.Max(1160,(int)(MoonGallery.ActionLock(slot.SkillId)*1000)+220)-contact);
                if(ok && actor && actor.LastSkill!=slot.SkillId)
                {
                    Debug.LogWarning("[P0] missed display "+slot.SkillId+" actual="+actor.LastSkill);
                    failures++;
                }
            }
            Debug.Log("[P0] sample duration="+(Time.realtimeSinceStartup-start)+" frames="+(Time.frameCount-frames)+" gen0="+(GC.CollectionCount(0)-beforeGC));
            Debug.Log("[P0] map complete dungeon="+dungeon+" template="+h.HeroId+" failures="+failures);
        }
    }
}
#endif

