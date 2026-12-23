using System.Collections.Generic;
using System.Threading;
using Luna.Bootstrap;
using Luna.Player;
using Luna.UI;
using Unity.FPS.Gameplay;
using UnityEngine;

namespace Luna.Combat
{
    // 输入只预测表现。连招依据命中回执，翻滚受权威冷却与动作锁约束。
    public sealed class PlayerCombatController : MonoBehaviour
    {
        public static PlayerCombatController Instance { get; private set; }

        public float LastQuickComboAt { get; private set; } = -10f;
        public uint LastCastSkillId { get; private set; }
        public float LastCastAt { get; private set; } = -10f;

        float _recoverUntil;
        int _castSerial;
        bool _connected;
        uint _buffered;
        float _bufferUntil, _rollUntil;
        Vector2 _rollAxis;

        public static uint Next(uint id) => id switch
        {
            101=>112, 112=>113, 301=>303, 303=>302, 401=>402, 402=>403, _=>0
        };

        public void ConfirmContact(uint id)
        {
            if (LastCastSkillId == id) _connected = true;
        }

        float LastImpact => LastCastSkillId switch
        {
            101=>.13f, 112=>.24f, 301=>.47f, 303=>.80f, 401=>.09f, 402=>.24f, _=>0
        };
        public uint ComboHint => _connected && Time.unscaledTime - LastCastAt < LastImpact + 2f
            ? Next(LastCastSkillId) : 0;

        public bool RollMovement(out Vector2 axis)
        {
            axis = _rollAxis;
            return Time.unscaledTime < _rollUntil;
        }

        float _heldAt, _rootUntil;
        bool _choosing, _brace;
        public bool Braced => Time.unscaledTime<_rootUntil;
        static bool HasShadow(LunaClient client)
        {
            if(client.Combat.State.EntityBuffs.TryGetValue(client.Session.PlayerId,out var list))
                foreach(var b in list)
                    if(b.BuffId==1006 && b.ExpireUnscaledTime>Time.unscaledTime) return true;
            return false;
        }

        void OnEnable()
        {
            ++_castSerial;
            _recoverUntil = 0;
            _connected = false;
            _buffered = LastCastSkillId = 0;
            _rollUntil = _rootUntil = 0;
            _choosing = _brace = false;
            Instance = this;
        }

        void OnDisable()
        {
            ++_castSerial;
            if (Instance == this)
                Instance = null;
        }

        void Update()
        {
            var client = LunaClient.Instance;
            if (client == null || !client.IsOnMap || client.Combat == null || client.Session.IsDead)
                return;
            if (LunaUiRoot.BlocksCombatInput)
            {
                _buffered = 0;
                _choosing = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.X))
            {
                _choosing=false;
                TryCastSkill(901);
                return;
            }
            if (_buffered != 0)
            {
                if (Time.unscaledTime >= _bufferUntil) _buffered = 0;
                else if (Time.unscaledTime >= _recoverUntil ||
                         (ComboHint == _buffered && Time.unscaledTime >= LastCastAt + LastImpact + .04f))
                {
                    var id = _buffered;
                    _buffered = 0;
                    TryCastSkill(id);
                    return;
                }
            }

            var pointerOverUi = LunaUiRoot.IsPointerOverUi();
            if (Input.GetKeyDown(KeyCode.Tab))
                CycleTarget(client);

            if (!pointerOverUi && Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
                TrySelectMonsterUnderCursor(client);

            var attrs = client.Session.Attributes;
            var activeProf = HeroCatalog.ResolveProfession(attrs.HeroId, attrs.ProfessionId);
            var slots = HeroCatalog.GetSkillSlots(activeProf);

            // 只有持影者需要区分点按和长按。客户端只上传意图，服务器决定是否仍有影子。
            if (_choosing)
            {
                var held=Input.GetKey(KeyCode.Alpha3);
                if(held && Time.unscaledTime-_heldAt<.22f) return;
                _choosing=false;
                if(slots[2].SkillId!=113) return;
                _brace=held;
                TryCastSlot(slots,2);
                _brace=false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.Alpha3) && slots[2].SkillId==113 && HasShadow(client))
            {
                _choosing=true;
                _heldAt=Time.unscaledTime;
                return;
            }
            if (Input.GetKeyDown(KeyCode.Q))
                TryCastSlot(slots, 0);
            else if (Input.GetKeyDown(KeyCode.Alpha1))
                TryCastSlot(slots, 0);
            else if (Input.GetKeyDown(KeyCode.Alpha2))
                TryCastSlot(slots, 1);
            else if (Input.GetKeyDown(KeyCode.Alpha3))
                TryCastSlot(slots, 2);
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.R))
                TryCastSlot(slots, 3);
            else if (Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.E))
                TryCastSlot(slots, 4);
            else if (Input.GetKeyDown(KeyCode.Alpha6) || Input.GetKeyDown(KeyCode.F))
                TryCastSlot(slots, 5);
            else if (!pointerOverUi && Input.GetMouseButtonDown(0) && Cursor.lockState == CursorLockMode.Locked)
                TryCastSlot(slots, 0);
        }

        void TryCastSlot(HeroSkillSlot[] slots, int index)
        {
            if (slots == null || index < 0 || index >= slots.Length || slots[index] == null)
                return;
            TryCastSkill(slots[index].SkillId, slots[index].IsQuick);
        }

        public void TryCastSkill(uint skillId)
        {
            TryCastSkill(skillId, false);
        }

        public void TryCastSkill(uint skillId, bool isQuickCombo)
        {
            var client = LunaClient.Instance;
            if (client == null || !client.IsOnMap || client.Combat == null || client.Session.IsDead)
                return;
            int needed=client.LockedUntil(skillId);
            if (needed!=0)
            {
                client.Combat.State.SetCastError(needed<0 ? "正在确认技能权限" : "等级 "+needed+" 解锁");
                return;
            }
            if (_rollingRequest || client.Combat.State.RemainingCooldown(skillId) > 0.05f) return;
            if (skillId == 901)
            {
                TryRoll(client);
                return;
            }
            bool guard=LastCastSkillId==101 && skillId==115 && Time.unscaledTime>=LastCastAt+.16f;
            if (!guard && Time.unscaledTime < _recoverUntil &&
                (ComboHint != skillId || Time.unscaledTime < LastCastAt + LastImpact + .04f))
            {
                // 只缓冲指定衔接技，且最多保留最后 260ms；不会自动重发被拒请求。
                if (Next(LastCastSkillId) == skillId && _recoverUntil - Time.unscaledTime < .26f)
                {
                    _buffered = skillId;
                    _bufferUntil = Time.unscaledTime + .26f;
                }
                return;
            }

            var presenter = CombatWorldPresenter.Instance;
            var binder = client.GetComponent<LunaWorldBinder>();
            var playerPos = Vector3.zero;
            var playerYaw = 0f;
            var localTransform = binder != null ? binder.LocalPawn : null;
            if (localTransform != null)
            {
                playerPos = localTransform.position;
                playerYaw = localTransform.eulerAngles.y;
            }
            else if (binder != null && binder.TryLocalPosition(out var ppos))
            {
                playerPos = ppos;
            }

            var cam = Camera.main;
            if (localTransform == null)
            {
                var localPawn = FindObjectOfType<PlayerCharacterController>();
                if (localPawn != null)
                {
                    localTransform = localPawn.transform;
                    playerPos = localTransform.position;
                    playerYaw = localTransform.eulerAngles.y;
                }
                else if (cam != null)
                {
                    playerYaw = cam.transform.eulerAngles.y;
                }
            }

            var skEntry = presenter != null ? presenter.Catalog.FindSkill(skillId) : null;
            var slotDef = HeroCatalog.FindSkillSlot(skillId);
            var isSelfBuff = slotDef != null && slotDef.IsSelfBuff;
            var isRanged = !isSelfBuff &&
                           (HeroCatalog.IsArcherSkill(skillId) ||
                            skillId == 112 || skillId == 116 || skillId == 401 || skillId == 402 || skillId == 403 || skillId == 406);
            var isForwardCone = skillId == 101 || skillId == 113 || skillId == 303;
            var skillRange = slotDef != null && slotDef.Range > 0.5f
                ? slotDef.Range
                : (skEntry != null && skEntry.Range > 0.5f
                    ? skEntry.Range
                    : (skillId == 104 ? 32f
                        : (skillId == 107 ? 30f
                            : (skillId == 102 || skillId == 106 ? 28f
                                : (skillId == 105 ? 8.5f
                                    : (skillId == 103 ? 6.5f : 12.0f))))));

            // Use Camera horizontal forward when aiming so rotating the camera while standing still
            // always aims ranged skills (2 / 4) where the player is actually looking!
            var aimForward = Quaternion.Euler(0f, playerYaw, 0f) * Vector3.forward;
            if (cam != null)
            {
                var camFwd = cam.transform.forward;
                camFwd.y = 0f;
                if (camFwd.sqrMagnitude > 0.001f)
                {
                    aimForward = camFwd.normalized;
                    playerYaw = Mathf.Atan2(aimForward.x, aimForward.z) * Mathf.Rad2Deg;
                }
            }

            // Resolve target entity within exact skillRange (prefer selected -> cursor/crosshair -> camera forward cone -> nearest)
            var searchRange = isRanged ? skillRange : Mathf.Max(12f, skillRange + 2.5f);
            ulong targetId = client.Combat.State.SelectedTargetId;
            MonsterEntityView targetView = null;
            if (presenter != null)
            {
                if (targetId != 0 && presenter.TryGetMonster(targetId, out var sel) &&
                    !sel.IsDead && HorizontalDist(playerPos, sel.transform.position) <= searchRange)
                {
                    targetView = sel;
                }
                else
                {
                    targetView = FindBestMonsterForAim(presenter, cam, playerPos, aimForward, searchRange,
                        isRanged || isForwardCone);
                    targetId = targetView != null ? targetView.MonsterId : 0UL;
                    client.Combat.State.SelectedTargetId = targetId;
                }
            }

            Vector3 targetPos;
            Vector3 serverTargetPos;
            if (targetView != null)
            {
                targetPos = targetView.HitWorldPosition;
                serverTargetPos = targetView.transform.position;
                var toTarget = serverTargetPos - playerPos;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.04f)
                    playerYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            }
            else if (isRanged && TryAimGroundPoint(cam, playerPos, aimForward, skillRange, out var groundAim))
            {
                targetPos = groundAim + Vector3.up * 1.1f;
                serverTargetPos = groundAim;
                var toAim = groundAim - playerPos;
                toAim.y = 0f;
                if (toAim.sqrMagnitude > 0.04f)
                    playerYaw = Mathf.Atan2(toAim.x, toAim.z) * Mathf.Rad2Deg;
            }
            else
            {
                // Guaranteed clearly visible forward aim point in front of camera (never behind hero!)
                var fallbackDist = (skillId == 104 || skillId == 106 || skillId == 107) ? 14f : (isRanged ? 18f : 10f);
                serverTargetPos = playerPos + aimForward * fallbackDist;
                serverTargetPos.y = CombatVfxFactory.SampleGroundHeight(serverTargetPos, playerPos.y);
                targetPos = serverTargetPos + Vector3.up * 1.15f;
            }

            // Clamp ranged cast target XZ strictly to skillRange so client VFX & server hit zone stay 1:1
            if (isRanged)
            {
                var delta = new Vector2(serverTargetPos.x - playerPos.x, serverTargetPos.z - playerPos.z);
                if (delta.magnitude > skillRange)
                {
                    delta = delta.normalized * skillRange;
                    serverTargetPos.x = playerPos.x + delta.x;
                    serverTargetPos.z = playerPos.z + delta.y;
                    targetPos.x = serverTargetPos.x;
                    targetPos.z = serverTargetPos.z;
                }
            }

            if (isQuickCombo)
                LastQuickComboAt = Time.unscaledTime;

            // Check MP client-side before firing immediate visual choreography so failed casts don't falsely play VFX
            var requiredMp = slotDef != null ? slotDef.MpCost : (skEntry != null ? skEntry.MpCost : 0);
            var mpEnough = client.Session.Attributes.Mp >= requiredMp;
            if (!mpEnough)
            {
                client.Combat.State.SetCastError($"法力不足（需要 {requiredMp} MP）");
                return;
            }
            _connected = false;
            _buffered = 0;
            LastCastSkillId = skillId;
            LastCastAt = Time.unscaledTime;
            if (isSelfBuff)
            {
                targetId = 0UL;
                serverTargetPos = playerPos;
                targetPos = playerPos + Vector3.up * 1.0f;
            }
            if (localTransform != null)
            {
                var heroAnim = localTransform.GetComponent<HeroCombatAnimator>()
                               ?? localTransform.gameObject.AddComponent<HeroCombatAnimator>();
                heroAnim.PlaySkillChoreography(skillId, isQuickCombo, targetPos, playerYaw,
                    true, presenter != null ? presenter.Catalog : CombatVisualCatalog.LoadOrDefault(), false);
            }

            // 本地阻止连续按键覆盖正在播放的前摇，服务端仍独立检查每次请求。
            _recoverUntil = Time.unscaledTime + Luna.Gallery.MoonGallery.ActionLock(skillId);
            bool brace=skillId==113 && _brace;
            if(brace)
            {
                _recoverUntil+=.3f;
                _rootUntil=LastCastAt+.62f;
                if(localTransform) localTransform.GetComponentInChildren<Luna.Gallery.LiveHero>()?.Brace();
            }
            _ = SendCast(client, skillId, targetId, serverTargetPos, playerYaw, localTransform, ++_castSerial,brace);
        }

        bool _rollingRequest;
        async void TryRoll(LunaClient client)
        {
            if (_rollingRequest || Time.unscaledTime < _rollUntil) return;
            var binder = client.GetComponent<LunaWorldBinder>();
            var pawn = binder ? binder.LocalPawn : null;
            if (!pawn) return;
            var axis = new Vector2((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),
                                   (Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
            axis = axis.sqrMagnitude > 0 ? axis.normalized : Vector2.up;
            var yaw = (Camera.main ? Camera.main.transform.eulerAngles.y : pawn.eulerAngles.y)
                      + Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg;
            _buffered = 0;
            _rollingRequest = true;
            var map = client.Session.MapInstanceId;
            var serial = _castSerial;
            try
            {
                // 必须等权威确认再驱动原移动输入，拒绝翻滚时原技能动画继续。
                var rsp = await client.Combat.CastSkillAsync(901, 0, pawn.position, yaw, CancellationToken.None);
                if (!this || !pawn || serial != _castSerial || map != client.Session.MapInstanceId ||
                    rsp == null || !rsp.Ok || client.Session.IsDead) return;
                ++_castSerial;
                _connected = false;
                _buffered = 0;
                _rootUntil=0;
                LastCastSkillId = 901;
                LastCastAt = Time.unscaledTime;
                _recoverUntil = LastCastAt + .52f;
                _rollAxis = axis;
                _rollUntil = LastCastAt + .44f;
                // 翻滚动作由同一条施法广播播放，本人和观察者各一次。
            }
            finally { _rollingRequest = false; }
        }

        async System.Threading.Tasks.Task SendCast(LunaClient client, uint skillId, ulong targetId,
            Vector3 point, float yaw, Transform pawn, int serial, bool brace)
        {
            var rsp = await client.Combat.CastSkillAsync(skillId, targetId, point, yaw, CancellationToken.None,brace);
            if (!this || serial != _castSerial) return;
            if (rsp != null && rsp.Ok)
            {
                if(brace && !rsp.Braced) { _rootUntil=0; _recoverUntil-=.3f; }
                return;
            }
            _rootUntil=0;
            _recoverUntil = 0;
            _connected = false;
            LastCastSkillId = _buffered = 0;
            if (pawn)
                pawn.GetComponentInChildren<Luna.Gallery.LiveHero>()?.Interrupt();
        }

        static float HorizontalDist(Vector3 a, Vector3 b)
        {
            var dx = a.x - b.x;
            var dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static MonsterEntityView FindBestMonsterForAim(CombatWorldPresenter presenter, Camera cam,
            Vector3 playerPos, Vector3 aimForward, float maxRange, bool preferCameraCone)
        {
            if (cam != null)
            {
                var ray = Cursor.lockState == CursorLockMode.Locked
                    ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                    : cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out var hit, maxRange + 25f, ~0, QueryTriggerInteraction.Collide))
                {
                    var rayMv = hit.collider != null ? hit.collider.GetComponentInParent<MonsterEntityView>() : null;
                    if (rayMv != null && !rayMv.IsDead &&
                        HorizontalDist(playerPos, rayMv.transform.position) <= maxRange)
                    {
                        return rayMv;
                    }
                }
            }

            MonsterEntityView bestCone = null;
            var bestConeScore = float.MaxValue;
            MonsterEntityView bestAny = null;
            var bestAnyDist = float.MaxValue;

            foreach (var kv in presenter.Monsters)
            {
                var mv = kv.Value;
                if (mv == null || mv.IsDead)
                    continue;
                var d = HorizontalDist(playerPos, mv.transform.position);
                if (d > maxRange)
                    continue;
                if (d < bestAnyDist)
                {
                    bestAnyDist = d;
                    bestAny = mv;
                }

                if (preferCameraCone && d > 0.1f)
                {
                    var dir = mv.transform.position - playerPos;
                    dir.y = 0f;
                    dir.Normalize();
                    var dot = Vector3.Dot(aimForward, dir);
                    // Prefer monsters inside the camera's ~63-degree forward cone, ranked by alignment + distance
                    if (dot >= 0.45f)
                    {
                        var score = d * (1.35f - dot);
                        if (score < bestConeScore)
                        {
                            bestConeScore = score;
                            bestCone = mv;
                        }
                    }
                }
            }

            return bestCone != null ? bestCone : bestAny;
        }

        static bool TryAimGroundPoint(Camera cam, Vector3 playerPos, Vector3 aimForward, float maxRange,
            out Vector3 groundPoint)
        {
            groundPoint = playerPos + aimForward * Mathf.Min(maxRange * 0.5f, 14f);
            if (cam == null)
                return false;

            // If cursor is unlocked and hovering over the bottom HUD skill bar (e.g. clicking [4/R]),
            // DO NOT raycast from the bottom of the screen (that hits the ground behind/under the hero!).
            // Aim from the screen center forward instead so the meteor always lands visibly in front!
            var useCenterRay = Cursor.lockState == CursorLockMode.Locked || Input.mousePosition.y < 190f;
            var ray = useCenterRay
                ? cam.ViewportPointToRay(new Vector3(0.5f, 0.52f, 0f))
                : cam.ScreenPointToRay(Input.mousePosition);

            if (Physics.Raycast(ray, out var hit, maxRange + 55f, ~0, QueryTriggerInteraction.Ignore))
            {
                var pt = hit.point;
                var delta3 = pt - playerPos;
                delta3.y = 0f;
                var dist = delta3.magnitude;
                // Must be strictly IN FRONT of the player (dot > 0.4) and at least 6m away so meteor is clearly visible!
                if (dist >= 6.0f && Vector3.Dot(aimForward, delta3 / dist) > 0.4f)
                {
                    if (dist > maxRange)
                    {
                        var clamped = (delta3 / dist) * maxRange;
                        pt.x = playerPos.x + clamped.x;
                        pt.z = playerPos.z + clamped.z;
                        pt.y = CombatVfxFactory.SampleGroundHeight(pt, playerPos.y);
                    }
                    groundPoint = pt;
                    return true;
                }
            }
            return false;
        }

        void TrySelectMonsterUnderCursor(LunaClient client)
        {
            var cam = Camera.main;
            if (cam == null)
                return;
            var ray = cam.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out var hit, 80f, ~0, QueryTriggerInteraction.Collide))
                return;
            var mv = hit.collider != null ? hit.collider.GetComponentInParent<MonsterEntityView>() : null;
            if (mv != null && !mv.IsDead)
                client.Combat.State.SelectedTargetId = mv.MonsterId;
        }

        public void CycleTarget(LunaClient client)
        {
            var presenter = CombatWorldPresenter.Instance;
            if (presenter == null || presenter.Monsters.Count == 0)
                return;

            var binder = client.GetComponent<LunaWorldBinder>();
            var origin = Vector3.zero;
            if (binder != null && binder.TryLocalPosition(out var ppos))
                origin = ppos;

            var candidates = new List<MonsterEntityView>();
            foreach (var kv in presenter.Monsters)
            {
                var mv = kv.Value;
                if (mv == null || mv.IsDead)
                    continue;
                if (Vector3.Distance(origin, mv.transform.position) <= 32f)
                    candidates.Add(mv);
            }
            if (candidates.Count == 0)
            {
                client.Combat.State.SelectedTargetId = 0;
                return;
            }

            candidates.Sort((a, b) =>
                Vector3.Distance(origin, a.transform.position)
                    .CompareTo(Vector3.Distance(origin, b.transform.position)));

            var cur = client.Combat.State.SelectedTargetId;
            var idx = candidates.FindIndex(m => m.MonsterId == cur);
            var next = candidates[(idx + 1) % candidates.Count];
            client.Combat.State.SelectedTargetId = next.MonsterId;
        }
    }
}
