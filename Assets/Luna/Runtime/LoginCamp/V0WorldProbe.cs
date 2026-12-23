#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Luna.Bootstrap;
using Luna.Network;
using Luna.Map;
using Luna.Protocol;
using Luna.UI;
using Luna.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Luna.Bootstrap
{
    public sealed partial class LunaClient
    {
        // Simulate the destination request never reaching the gateway after a confirmed leave.
        internal async Task ProbeLostReturnAsync()
        {
            var generation = Connection.Generation;
            if (!IsDungeon || !await LeaveCurrentMapAsync() || IsOnMap)
                throw new InvalidOperationException("missing confirmed leave");
            await RecoverTransferAsync(generation);
            Debug.Log("[V0] interrupted return recovered=" + IsOnSuzhou);
        }
    }
}

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampDirector
    {
        internal async Task ProbeReenter(uint hero, ulong account, string password)
        {
            var c = LunaClient.Instance;
            _roster = await c.AccountLoginAsync(account,password,c.Config.port,false,false);
            _selected = _roster.Characters.Single(ch => ch.HeroId == hero);
            PresentRoster();
            await Task.Delay(450);
            await BeginEnterWorldAsync();
        }
    }

    public sealed partial class SixHeroProbe
    {
        static Vector3 Position(LunaClient c)
        {
            if (!c.TryLastAcceptedPose(out var p)) throw new InvalidOperationException("no server position");
            return p;
        }

        static void V0Trace(LunaClient c, string label)
        {
            c.TryLastAcceptedPose(out var p);
            int mobs=c.Aoi.Entities.Values.Count(e=>e.IsMonster);
            int peers=c.Aoi.Entities.Count(k=>!k.Value.IsMonster && k.Key!=c.Session.PlayerId);
            Debug.Log($"[V0] {label} scene={SceneManager.GetActiveScene().name} tpl={c.Session.MapTemplateId} inst={c.Session.MapInstanceId} gen={c.Session.Generation} pos={p} mob={mobs} peer={peers} state={c.Connection.State} error={c.LastErrorCode}");
        }

        async Task V0Reconnect(LunaClient c)
        {
            var generation=c.Session.Generation;
            var id=c.Session.MapInstanceId;
            var tpl=c.Session.MapTemplateId;
            var old=Position(c);
            var scene=SceneManager.GetActiveScene().name;
            int next=FormalCampaignProbe ? (c.Config.port==8081?8083:8081) : (c.Config.port==29081?29083:29081);
            c.Config.portB=c.Config.port;
            c.Config.port=next;
            await c.Connection.DisconnectAsync(DisconnectReason.RemoteClose,CancellationToken.None);
            await Wait(()=>c.Session.Generation>generation && !c.Reconnect.InFlight &&
                c.Connection.State==ConnectionState.InWorld && c.IsOnMap,"resume",35000);
            await Task.Delay(500);
            V0Trace(c,"resumed:"+c.Config.port);
            Require(id==c.Session.MapInstanceId && tpl==c.Session.MapTemplateId &&
                c.Config.port==next && SceneManager.GetActiveScene().name==scene,"cross-gateway restore");
            Require(await c.RequestWorldSnapshotAsync(),"post-reconnect authoritative snapshot");
            Require((Position(c)-old).sqrMagnitude<25f,"restore position drift");
        }

        async Task V0Walk(LunaClient c, Vector3 point)
        {
            var binder=c.GetComponent<LunaWorldBinder>();
            await Wait(()=>binder && binder.LocalPawn && c.IsOnMap,"pawn");
            float until=Time.realtimeSinceStartup+90;
            // A local stop can precede the last accepted move by several frames.
            // Wait for the actual position. If corrected, continue on foot.
            for(int attempt=0;attempt<3 && Time.realtimeSinceStartup<until;attempt++)
            {
                try
                {
                    Driving=true;
                    while(Time.realtimeSinceStartup<until && !c.Session.IsDead)
                    {
                        var delta=point-binder.LocalPawn.position;
                        delta.y=0;
                        if(delta.sqrMagnitude<1.6f)break;
                        Approach=delta.normalized;
                        await Task.Delay(60);
                    }
                }
                finally { Approach=Vector3.zero; Driving=false; }
                await Task.Delay(700);
                if(!FormalCampaignProbe || c.Session.IsDead) break;
                bool AtStop()
                {
                    var offset=Position(c)-point;
                    offset.y=0;
                    return offset.sqrMagnitude<=4f;
                }
                for(int i=0;i<17 && !AtStop() && !c.Session.IsDead;i++) await Task.Delay(110);
                if(AtStop() || c.Session.IsDead) break;
                V0Trace(c,"await walk correction");
                await c.RequestWorldSnapshotAsync();
                if(AtStop()) break;
            }
            V0Trace(c,"walk");
            var err=Position(c)-point;
            err.y=0;
            Require(!c.Session.IsDead && err.sqrMagnitude<=16f,"walk target "+point+" actual "+Position(c));
        }

        async Task CheckDenied(LunaClient c, string expected)
        {
            var before = c.Session.MapInstanceId;
            var req = new GameRequest();
            string op = Guid.NewGuid().ToString("N");
            var realm = c.Session.RealmId != 0 ? c.Session.RealmId : c.Config.realmId;
            if (expected == "ERR_PORTAL_REQUIRED")
            {
                req.CreateDungeon = new CreateDungeonReq { PlayerId=c.Session.PlayerId, RealmId=realm,
                    MapTemplateId=2199, OperationId=op };
                req.CreateDungeon.MemberPlayerIds.Add(c.Session.PlayerId);
            }
            else
            {
                req.InteractPortal = new InteractPortalReq { PlayerId=c.Session.PlayerId, RealmId=realm,
                    PortalId="outpost_trial", OperationId=op, MapDataVersion=1,
                    MapDataSha256=expected=="ERR_MAP_DATA_MISMATCH" ? new string('0',64) : c.Maps.Find(2199).Sha256 };
            }
            var reply = await c.RequestAsync(req);
            string code = ProtocolMapper.ExtractErrorCode(reply);
            Require(!reply.Ok && code == expected, "wanted "+expected+" got "+code);
            Require(await c.RequestWorldSnapshotAsync() && c.IsOnSuzhou && c.Session.MapInstanceId==before,
                "failed request lost world placement");
            Debug.Log("[V0] denied "+code+" source retained");
        }

        async Task TestTransferButtons(LunaClient c, bool leaving)
        {
            UnityEngine.UI.Button FindButton(string name) =>
                GameObject.Find(name)?.GetComponent<UnityEngine.UI.Button>();
            async Task Click(string name)
            {
                await Wait(()=>FindButton(name)?.IsInteractable()==true, name, 5000);
                FindButton(name).onClick.Invoke();
                await Task.Delay(250);
            }
            var source=c.Session.MapInstanceId;
            await Click("MoonVaultGate");
            var modal=GameObject.Find("ConfirmDialogOverlay");
            var label=leaving ? "返回大世界" : "个人试炼";
            Require(modal && modal.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text.Contains(label)),
                "wrong dialog "+label);
            if (!leaving)
            {
                await Click("CancelBtn");
                Require(!c.IsDungeon && source==c.Session.MapInstanceId && !c.IsBusy,"cancel failed");
                await Click("MoonVaultGate");
            }
            await Click("ConfirmBtn");
            await Wait(()=>c.IsOnMap && !c.IsBusy && c.IsDungeon!=leaving, "UI transfer");
            V0Trace(c,leaving ? "UI return" : "UI cancel and confirm");
        }

        async Task V0Run(LunaClient c)
        {
            c.Config.host="127.0.0.1";
            bool second=scope.EndsWith("B",StringComparison.Ordinal);
            bool pair=scope.StartsWith("v0pair",StringComparison.Ordinal);
            bool HasPeer() => c.Aoi.Entities.Any(k=>!k.Value.IsMonster && k.Key!=c.Session.PlayerId);
            c.Config.port=second?29083:29081;
            c.Config.portB=second?29081:29083;
            var password="Qa"+Guid.NewGuid().ToString("N");
            uint hero=second?4u:0u;
            var account=await LoginCampDirector.Instance.ProbeEnter(hero,0,password);
            var player=c.Session.PlayerId;
            await Task.Delay(1400);
            V0Trace(c,"login");
            Require(c.IsOnSuzhou && c.Maps.Find(1002)?.Sha256==HelloMapCatalog.LineHash,"1002 manifest");
            Require(c.Maps.KindOf(2199)=="DUNGEON","trial missing");
            if (scope.StartsWith("v0old",StringComparison.Ordinal))
            {
                await V0Reconnect(c);
                await c.EnterDungeonAsync();
                await Wait(()=>c.IsDungeon && !c.IsBusy,"2102 enter");
                V0Trace(c,"old dungeon");
                Require(c.Session.MapTemplateId==2102 && SceneManager.GetActiveScene().name==MoonVault.SceneName,"old vault");
                await V0Reconnect(c);
            }
            else
            {
                await Task.Delay(3500);
                if (pair) await Wait(HasPeer,"other tester in public line");
                V0Trace(c,"peers");
                Require(c.NearbyDungeon==null,"spawn must be outside trial");
                await CheckDenied(c,"ERR_PORTAL_REQUIRED");
                await CheckDenied(c,"ERR_PORTAL_TOO_FAR");
                await V0Walk(c,new Vector3(235,0,316));
                await V0Walk(c,new Vector3(316,0,204));
                Require(c.NearbyDungeon?.PortalId=="outpost_trial" && !c.IsDungeon,"manual trial gate");
                await CheckDenied(c,"ERR_MAP_DATA_MISMATCH");
                if (pair) await TestTransferButtons(c,false);
                else
                {
                    var first=c.InteractPortalAsync("outpost_trial");
                    await c.InteractPortalAsync("outpost_trial");
                    await first;
                }
                await Task.Delay(1500);
                V0Trace(c,"trial");
                Require(c.IsDungeon && c.Session.MapTemplateId==2199 && SceneManager.GetActiveScene().name==MoonVault.SceneName,"trial enter");
                Require(!c.Aoi.Entities.Keys.Any(id=>id!=c.Session.PlayerId),"foreign entities in trial");
                await V0Reconnect(c);
                await Task.Delay(2400);
            }
            if (pair)
                await TestTransferButtons(c,true);
            else if (scope.StartsWith("v0lost",StringComparison.Ordinal))
                await c.ProbeLostReturnAsync();
            else
                await c.EnterSuzhouAsync();
            await Wait(()=>c.IsOnSuzhou && !c.IsBusy,"return");
            await Task.Delay(1300);
            if (pair)
            {
                await Wait(HasPeer,"other tester after return",25000);
                await Task.Delay(2600);
            }
            V0Trace(c,"returned");
            Require(SceneManager.GetActiveScene().name==HelloMapCatalog.LineScene,"world visual");
            if (!scope.StartsWith("v0old",StringComparison.Ordinal))
                Require(c.NearbyDungeon?.PortalId=="outpost_trial" && Mathf.Abs(Position(c).y+10.7f)<1f,
                    "lost return gate");
            Require((await c.LogoutAsync()).AuthorityOk,"logout");
            CharacterSelectLoginFlow.Instance.ReturnToCampFromLogout();
            await Task.Delay(2200);
            Require(CharacterSelectLoginFlow.IsOpen,"back to camp");
            await LoginCampDirector.Instance.ProbeReenter(hero,account,password);
            await Task.Delay(1300);
            V0Trace(c,"relogin");
            Require(c.Session.PlayerId==player && c.IsOnSuzhou && c.Connection.State==ConnectionState.InWorld,
                "existing character login");
            Require((await c.LogoutAsync()).AuthorityOk,"relogin logout");
            Debug.Log("[V0] PASS "+scope);
        }
    }
}
#endif
