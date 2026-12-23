using System;
using System.Threading.Tasks;
using Luna.Campaign;
using Luna.Network;
using Luna.Player;
using Luna.Protocol;
using UnityEngine;

namespace Luna.Bootstrap
{
    public sealed partial class LunaClient
    {
        public bool InEmberTrial => Session.MapTemplateId==2199 && IsOnMap;
        public bool CanEnterEmber => IsOnSuzhou && ObjectiveReady && CampaignState.StepId=="P03_TRIAL" &&
            CampaignState.Level>=3 && !CampaignPending && NearbyDungeon?.PortalId=="outpost_trial";
        public CampaignSnapshot CampaignState { get; private set; }
        public CampaignReceipt LastCampaignReceipt { get; private set; }
        public string CampaignTitle { get; private set; }
        public string CampaignHint { get; private set; }
        public HoofPlan Investigation { get; private set; }
        public string ActiveInteraction => Investigation?.Action?.id ?? _campaignStep?.target;
        public string CampaignPrompt { get; private set; }
        public string CampaignError { get; private set; }
        public bool CampaignPending => _campaignPending != null;
        public bool CampaignAvailable => !string.IsNullOrEmpty(_campaignVersion);
        public bool CanInteractCampaign => CampaignAtAnchor() && _campaignStep.action == "interact";
        public CampaignData Chapter => _chapter;
        public QuestStep CurrentObjective => _campaignStep;
        public bool CanConfirmDialogue => CampaignAtAnchor() && _campaignStep.action=="dialogue";
        public Task<bool> ConfirmDialogueAsync(string target, ulong version) =>
            CanConfirmDialogue && CampaignState.Version==version && _campaignStep.target==target
                ? SubmitCurrentStepAsync() : Task.FromResult(false);
        public string GrowthSummary { get; private set; }
        public string LevelNotice { get; private set; }
        public float NoticeEnds { get; private set; }

        public int LockedUntil(uint skill)
        {
            if (!CampaignAvailable || skill==901) return 0;
            if (_chapterBlocked || _chapter==null || CampaignState==null ||
                CampaignState.PlayerId!=Session.PlayerId) return -1;
            var required=_chapter.RequiredLevel(Session.Attributes.ProfessionId,skill);
            if (required==int.MaxValue) return -1;
            return CampaignState.Level>=required || CampaignState.Flags.Contains("LEGACY_SKILLS")
                ? 0 : required;
        }

        async Task RefreshGrowthStatsAsync(int epoch, uint level)
        {
            try
            {
                var response=await RequestAsync(new GameRequest {
                    GetSelfProfile=new GetSelfProfileReq { PlayerId=Session.PlayerId }
                });
                var profile=response.GetSelfProfile?.Profile;
                if (!SameChapter(epoch) || CampaignState?.Level!=level || profile==null ||
                    profile.PlayerId!=Session.PlayerId || response.GetSelfProfile.Ok!=true) return;
                // A hit may already have arrived. Never restore HP or cooldowns from this read.
                var a=Session.Attributes;
                a.Attack=profile.Attack;
                a.SpellPower=profile.SpellPower;
                a.Defense=profile.Defense;
                a.MagicResist=profile.MagicResistance;
                ProfileUpdated?.Invoke(a);
            }
            catch (Exception e) { LunaLog.Warn("campaign profile: "+e.Message); }
        }

        void ShowGrowth(CampaignSnapshot old, CampaignSnapshot state)
        {
            var keep=state.Flags.Contains("LEGACY_SKILLS");
            GrowthSummary="经验  "+_chapter.Experience(state.Level,state.Xp)+"     技能点  "+
                (state.Level-1)+(keep ? "    原有招式保留" : "");
            if (old!=null && old.Level==state.Level) {
                if(old.QuestId=="C101" && state.QuestId=="C102") {
                    LevelNotice="《三处蹄印》完成     经验 +"+(state.Xp-old.Xp)+"     已接取《护花车》\n走田埂能更快赶到，绕旧岗可以先看见伏兵";
                    NoticeEnds=Time.unscaledTime+5;
                }
                if(old.QuestId=="P03" && state.QuestId=="P04" && state.Flags.Contains("FORGE_SEAL")) {
                    LevelNotice="《盾后的光》完成    经验 +"+(state.Xp-old.Xp)+"    锻材 +"+(state.ForgeMaterial-old.ForgeMaterial)+
                        "    获得锻印\n瑟恩：带上它去井边。你母亲给你留了一张图。";
                    NoticeEnds=Time.unscaledTime+8;
                }
                return;
            }
            _=RefreshGrowthStatsAsync(_chapterEpoch,state.Level);
            if (old==null || state.Level<=old.Level) return;
            var job=Session.Attributes.ProfessionId;
            var bonus=Array.Find(_chapter.growth,r=>r.profession==job);
            int delta=(int)(state.Level-old.Level);
            string moves="";
            if (!keep)
                foreach(var row in _chapter.skill_unlocks)
                    if(row.profession==job && row.level>old.Level && row.level<=state.Level)
                    {
                        var slot=HeroCatalog.FindSkillSlot((uint)row.skill_id);
                        if (slot!=null) moves+="    ["+slot.HotkeyLabel+"] "+slot.DisplayName;
                    }
            var cleared=Array.Find(_chapter.quests,q=>q.id==old.QuestId);
            LevelNotice=(cleared!=null && state.CompletedQuests.Contains(cleared.id) ?
                "《"+cleared.title+"》完成    " : "")+"经验 +"+(state.Xp-old.Xp)+"    等级 "+state.Level+
                "    技能点 +"+delta+moves;
            if (state.ForgeMaterial>old.ForgeMaterial)
                LevelNotice+="    锻材 +"+(state.ForgeMaterial-old.ForgeMaterial);
            if (bonus!=null && old.WeaponRank<state.WeaponRank) {
                LevelNotice+="\n"+bonus.Weapon+" +"+state.WeaponRank+"    锻材 -2    解锁神器地图";
                NoticeEnds=Time.unscaledTime+4;
                return;
            }
            if (bonus!=null) LevelNotice+="\n攻击 +"+(delta*bonus.attack)+"    法强 +"+
                (delta*bonus.spell_power)+"    物防 +"+(delta*bonus.defense)+"    魔抗 +"+(delta*bonus.magic_resistance);
            NoticeEnds=Time.unscaledTime+6;
        }

        public int CampaignPushCount { get; private set; }

        public P01Guide WristguardGuide { get; private set; }
        public int ObjectiveEpoch => _chapterEpoch;
        public bool ObjectiveReady => ChapterReady && !_chapterRefresh && SameChapter(_chapterEpoch) &&
            IsOnSuzhou && !Session.IsDead && CampaignState!=null && CampaignState.PlayerId==Session.PlayerId &&
            _campaignStep!=null && _campaignStep.id==CampaignState.StepId;

        void UpdateWristguard()
        {
            // Retain the physical anvil while a dropped interaction receipt is reconciled.
            if (ChapterReady && SameChapter(_chapterEpoch) && IsOnSuzhou && !Session.IsDead &&
                (CampaignState?.QuestId=="P01" || CampaignState?.QuestId=="P04" ||
                 CampaignState?.QuestId=="C101") && CampaignState.PlayerId==Session.PlayerId)
            {
                if (!WristguardGuide)
                {
                    WristguardGuide = new GameObject("P01 · 旧护腕").AddComponent<P01Guide>();
                    WristguardGuide.Bind(this,_chapter);
                }
            }
            else if (WristguardGuide)
            {
                Destroy(WristguardGuide.gameObject);
                WristguardGuide = null;
            }
        }

        CampaignData _chapter;
        QuestStep _campaignStep;
        Anchor _campaignAnchor;
        string _campaignVersion;
        CampaignInteractReq _campaignPending, _campaignRetry;
#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        internal bool ProbeLoseAnvilReply, ProbeLoseRepairReply;
#endif
        ulong _chapterPlayer, _chapterMap, _chapterSession;
        int _chapterConnection, _chapterEpoch;
        bool _chapterBusy, _chapterRefresh, _chapterBlocked;
        float _nextChapterQuery, _nextReach;

        void ConfigureCampaign(ServerHelloRsp hello)
        {
            _campaignVersion = hello.Capabilities.Contains("campaign.v1") ? hello.CampaignContentVersion : "";
            ResetChapter(false);
            _chapterBlocked = false;
            if (!CampaignAvailable) return;
            try
            {
                _chapter = CampaignData.Load();
                if (_chapter.content_version != _campaignVersion) BlockChapter();
            }
            catch (Exception e)
            {
                LunaLog.Warn("campaign config: " + e.Message);
                BlockChapter();
            }
        }

        void BlockChapter()
        {
            _chapterBlocked = true;
            CampaignError = "任务配置已更新，请更新客户端";
        }

        void ResetChapter(bool forgetPending)
        {
            ++_chapterEpoch;
            _chapterBusy = false;
            _chapterRefresh = true;
            _nextChapterQuery = _nextReach = 0;
            _chapterMap = 0;
            CampaignState = null;
            LastCampaignReceipt = null;
            CampaignTitle = CampaignHint = CampaignPrompt = "";
            GrowthSummary=LevelNotice="";
            NoticeEnds=0;
            if (!_chapterBlocked) CampaignError = "";
            Investigation=null;
            _campaignAnchor = null;
            _campaignStep = null;
            if (forgetPending)
            {
                if (WristguardGuide) Destroy(WristguardGuide.gameObject);
                WristguardGuide = null;
                _campaignPending = null;
                _campaignRetry = null;
                CampaignPushCount = 0;
                _chapterPlayer = 0;
            }
        }

        bool ChapterReady => CampaignAvailable && !_chapterBlocked && !_logoutRequested &&
            HelloOk && _sessionLive && Session.HasIdentity && !Session.SessionReplaced &&
            IsOnMap && !MovesFrozen;

        bool SameChapter(int epoch) => epoch == _chapterEpoch && Connection != null &&
            Session.PlayerId == _chapterPlayer && Session.Generation == _chapterSession &&
            Connection.Generation == _chapterConnection && Session.MapInstanceId == _chapterMap &&
            Session.HasIdentity && !Session.SessionReplaced && !_logoutRequested;

        void TickChapter()
        {
            if (_logoutRequested || Session.SessionReplaced || !Session.HasIdentity ||
                Session.PlayerId != _chapterPlayer)
            {
                if (_chapterPlayer != 0) ResetChapter(true);
            }
            if (!ChapterReady) return;
            if (_chapterMap == 0 || !SameChapter(_chapterEpoch))
            {
                ResetChapter(false);
                _chapterMap = Session.MapInstanceId;
                _chapterPlayer = Session.PlayerId;
                _chapterSession = Session.Generation;
                _chapterConnection = Connection.Generation;
            }
            if (Investigation!=null && ObjectiveReady && !CampaignPending) AimInvestigation();
            if (_chapterBusy) return;
            if (_chapterRefresh)
            {
                if (Time.unscaledTime >= _nextChapterQuery) _ = RefreshCampaignAsync();
            }
            else if (_campaignStep?.action == "reach" && CampaignAtAnchor())
                _ = SubmitCurrentStepAsync();
        }

        void AimInvestigation() {
            if(!TryLastAcceptedPose(out var p)) { _campaignAnchor=null;return; }
            Investigation.Point(CampaignState,p);
            _campaignAnchor=Investigation.Goal;
            CampaignPrompt=Investigation.Action.prompt;
        }

        bool CampaignAtAnchor()
        {
            if (!ChapterReady || _chapterRefresh || _chapterBusy || CampaignPending ||
                !SameChapter(_chapterEpoch) || Session.IsDead || _campaignAnchor == null ||
                Session.MapTemplateId != (ulong)_chapter.map_id || Time.unscaledTime < _nextReach ||
                !TryLastAcceptedPose(out var position)) return false;
            var delta = position - _campaignAnchor.Position;
            return delta.x*delta.x + delta.z*delta.z <= _campaignAnchor.radius*_campaignAnchor.radius;
        }

        public Task<bool> InteractCampaignAsync() =>
            CanInteractCampaign && _campaignStep.id!="P04_FORGE" ? SubmitCurrentStepAsync() : Task.FromResult(false);

        public Task<bool> ConfirmRepairAsync(ulong version) =>
            CanInteractCampaign && _campaignStep.id=="P04_FORGE" && CampaignState.Version==version &&
            CampaignState.WeaponRank==0 && CampaignState.ForgeMaterial>=2 &&
            CampaignState.Flags.Contains("FORGE_SEAL") && CampaignState.Flags.Contains("OPEN_LATCH")
                ? SubmitCurrentStepAsync() : Task.FromResult(false);

        Task<bool> SubmitCurrentStepAsync()
        {
            _campaignPending = new CampaignInteractReq {
                OperationId = _campaignRetry != null && _campaignRetry.MapInstanceId == _chapterMap &&
                    _campaignRetry.KnownVersion == CampaignState.Version && _campaignRetry.StepId == _campaignStep.id &&
                    _campaignRetry.ContentVersion == _campaignVersion && _campaignRetry.TargetId == ActiveInteraction
                    ? _campaignRetry.OperationId : Guid.NewGuid().ToString("N"),
                KnownVersion = CampaignState.Version,
                PlayerId = _chapterPlayer, MapInstanceId = _chapterMap, ContentVersion = _campaignVersion,
                StepId = _campaignStep.id, TargetId = ActiveInteraction
            };
            _campaignRetry = null;
            return SendChapterAsync(false);
        }

        public Task<bool> RefreshCampaignAsync()
        {
            if (!ChapterReady || !SameChapter(_chapterEpoch) || _chapterBusy) return Task.FromResult(false);
            return SendChapterAsync(true);
        }

        async Task<bool> SendChapterAsync(bool query)
        {
            var epoch = _chapterEpoch;
            var op = _campaignPending;
            _chapterBusy = true;
            _chapterRefresh = false;
            CampaignError = "";
            try
            {
                var request = query ? new GameRequest { CampaignQuery = new CampaignQueryReq {
                    PlayerId = _chapterPlayer, OperationId = op?.OperationId ?? "" } }
                    : new GameRequest { CampaignInteract = op.Clone() };
                var rsp = await RequestAsync(request);
                if (!SameChapter(epoch)) return false;
                // A concurrent move can reach the sequence gate first. Only retry
                // an explicitly rejected frame once, retaining the same operation id.
                if (!query && !rsp.Ok && rsp.ErrorCode=="ERR_STALE_SEQ" && op!=null &&
                    _campaignPending==op && CampaignState?.Version==op.KnownVersion)
                {
                    rsp=await RequestAsync(new GameRequest { CampaignInteract=op.Clone() });
                    if (!SameChapter(epoch)) return false;
                }
#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
                if (!query && ProbeLoseRepairReply && op.StepId=="P04_FORGE" && rsp.Ok)
                    throw new TimeoutException("QA dropped post-commit repair response");
                if (!query && ProbeLoseAnvilReply && op.StepId == "P01_KNOCK" && rsp.Ok)
                    throw new TimeoutException("QA dropped post-commit anvil response");
#endif
                var result = query ? rsp.CampaignQuery : rsp.CampaignInteract;
                if (result?.Snapshot != null) ApplyChapter(result.Snapshot, result.Receipt);
                if (result == null || !result.Ok || result.Snapshot == null)
                {
                    var code = result?.ErrorCode ?? rsp.ErrorCode;
                    if (code == "ERR_CAMPAIGN_CONTENT") BlockChapter();
                    else if (query || result == null || code == "ERR_CAMPAIGN_COMMIT_UNKNOWN" ||
                             code == "ERR_DEPENDENCY_UNAVAILABLE")
                        RetryChapter();
                    else
                    {
                        _campaignPending = null;
                        _nextReach = Time.unscaledTime + 2;
                        CampaignError = code == "ERR_CAMPAIGN_TOO_FAR" ? "请靠近目标" : "交互未完成，请重试";
                    }
                    return false;
                }
                if (!query && result.Replayed && op!=null && _campaignPending==op &&
                    result.Snapshot.Flags.Contains(op.TargetId)) _campaignPending=null;
                if (op != null && _campaignPending == op && query)
                {
                    // The previous response was lost. A confirmed receipt or a newer
                    // snapshot settles it. Never invent a second write on timeout.
                    _campaignPending = null;
                    if (result.Receipt == null && result.Snapshot.Version <= op.KnownVersion)
                    {
                        _campaignRetry = op;
                        CampaignError = "尚未确认，请重试";
                        _nextReach = Time.unscaledTime + 2;
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                if (SameChapter(epoch))
                {
                    LunaLog.Warn("campaign request: " + e.Message);
                    RetryChapter();
                }
                return false;
            }
            finally { if (epoch == _chapterEpoch) _chapterBusy = false; }
        }

        void RetryChapter()
        {
            _chapterRefresh = true;
            _nextChapterQuery = Time.unscaledTime + 3;
            CampaignError = "正在重新确认任务进度…";
        }

        void OnCampaignProgress(CampaignProgressPush push)
        {
            if (!ChapterReady || !SameChapter(_chapterEpoch)) { _chapterRefresh = true; return; }
            if (push.Snapshot == null || push.Snapshot.PlayerId != Session.PlayerId) return;
            ++CampaignPushCount;
#if LUNA_UPGRADE_PROBE && UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (ProbeLoseRepairReply && push.Receipt?.StepId=="P04_FORGE") return;
            if (ProbeLoseAnvilReply && push.Receipt?.StepId == "P01_KNOCK") return;
#endif
            if (CampaignState != null && push.Snapshot.Version > CampaignState.Version + 1)
                _chapterRefresh = true;
            ApplyChapter(push.Snapshot, push.Receipt);
        }

        void ApplyChapter(CampaignSnapshot state, CampaignReceipt receipt)
        {
            if (state.PlayerId != _chapterPlayer || state.Version == 0) return;
            if (state.ContentVersion != _campaignVersion) { BlockChapter(); return; }
            if (receipt != null && receipt.OperationId == _campaignPending?.OperationId)
                _campaignPending = null;
            if (CampaignState != null && state.Version < CampaignState.Version) return;
            if (receipt != null && receipt.CommittedVersion == state.Version)
                LastCampaignReceipt = receipt;
            else if (LastCampaignReceipt?.CommittedVersion != state.Version)
                LastCampaignReceipt = null;
            if (CampaignState?.Version == state.Version) return;
            var old=CampaignState;
            CampaignState = state;
            var quest = Array.Find(_chapter.quests, q => q.id == state.QuestId);
            _campaignStep = Array.Find(_chapter.quest_steps, s => s.id == state.StepId);
            _campaignAnchor = Array.Find(_chapter.anchors, a => a.id == _campaignStep?.anchor);
            int total=0;
            foreach (var s in _chapter.quest_steps) if (s.quest==state.QuestId) total++;
            CampaignTitle = "Lv."+state.Level+"  "+(quest?.title ?? "主线已完成")+
                (_campaignStep!=null ? "   "+_campaignStep.order+"/"+total : "");
            CampaignHint = _campaignStep?.text ?? (quest!=null ? "后续任务尚未开放" : "");
            if (_campaignStep!=null && _campaignStep.count>1)
                CampaignHint+="  "+state.StepCount+"/"+_campaignStep.count;
            if (state.StepId=="P03_TRIAL") CampaignHint="余烬试炼 · 3 级单人\n到旧哨所，点右上角进入试炼";
            if (state.StepId=="P04_FORGE") CampaignHint="瑟恩在铁砧旁等你。带上两份锻材和锻印";
            if (state.QuestId=="C101") CampaignTitle="第一章 · 三处蹄印  "+_campaignStep?.order+"/"+total;
            if(state.StepId=="C101_SEARCH") CampaignTitle="三处蹄印   "+state.StepCount+"/3   "+(state.Flags.Contains("LURE_TREE")?"已破树":"枯树");
            if(state.QuestId=="C102") CampaignTitle=state.StepId=="C102_MEET"?"第一章 · 护花车":"护花车 · 已汇合";
            ShowGrowth(old,state);
            CampaignPrompt = Array.Find(_chapter.interactions, i => i.id == _campaignStep?.target)?.prompt ?? "交互";
            if(state.StepId=="C101_SEARCH" || state.StepId=="C102_MEET") {
                if(Investigation==null) Investigation=new HoofPlan(_chapter,state.PlayerId);
                AimInvestigation();
            } else Investigation=null;
            CampaignError = "";
        }
    }
}
