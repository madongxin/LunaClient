using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using Luna.Aoi;
using Luna.Network;
using Luna.Protocol;
using UnityEngine;

namespace Luna.LoadTest
{
    public struct BotMonsterTarget
    {
        public ulong Id;
        public uint TemplateId;
        public float X;
        public float Y;
        public float Z;
        public float Hp;
        public float MaxHp;
        public bool Alive;
    }

    /// <summary>
    /// Minimal reliable-push book for one bot. GameResponse.Seq is never a push seq.
    /// A seq is stored only after the event is accepted as the next contiguous server_seq.
    /// </summary>
    public sealed class BotPushTracker
    {
        readonly HashSet<ulong> _visible = new HashSet<ulong>();
        readonly HashSet<ulong> _recentlyLeft = new HashSet<ulong>();
        readonly ConcurrentDictionary<ulong, BotMonsterTarget> _monsters =
            new ConcurrentDictionary<ulong, BotMonsterTarget>();
        // P1-06: 记录本机器人观测到过的怪物/战斗坐标锚点（上限 16 个），用于连续无目标时回返活跃怪区
        readonly ConcurrentDictionary<ulong, Vector3> _monsterHotspots =
            new ConcurrentDictionary<ulong, Vector3>();
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        const long AoiLogIntervalMs = 30000;
        const int RecentlyLeftCap = 256;
        int _unknownMove;
        int _duplicateLeave;
        int _aoiEnterEvents;
        int _aoiLeaveEvents;
        int _aoiMoveEvents;
        int _leaveThenMove;
        int _moveWithStartMs;
        int _visiblePeak;
        int _gapSkipped;
        int _bareFrames;
        long _nextAoiLogMs;

        public ulong MapInstanceId { get; private set; }
        public ulong OwnerEpoch { get; private set; }
        public ulong LastAppliedServerSeq { get; private set; }
        public bool HasGap { get; private set; }
        public bool Healthy { get; private set; }
        public int VisibleCount => _visible.Count;
        public int UnknownMoveCount => _unknownMove;
        public int DuplicateLeaveCount => _duplicateLeave;
        public int AoiEnterEvents => _aoiEnterEvents;
        public int AoiLeaveEvents => _aoiLeaveEvents;
        public int AoiMoveEvents => _aoiMoveEvents;
        public int LeaveThenMoveCount => _leaveThenMove;
        public int MoveWithStartMsCount => _moveWithStartMs;
        public int VisiblePeak => _visiblePeak;
        public int AoiGapSkipped => _gapSkipped;
        public int AoiBareFrames => _bareFrames;

        public void BindInstance(ulong mapInstanceId, ulong ownerEpoch)
        {
            if (mapInstanceId != 0 && MapInstanceId != 0 && mapInstanceId != MapInstanceId)
                ResetForOtherInstance(mapInstanceId, ownerEpoch);
            else
            {
                if (mapInstanceId != 0)
                    MapInstanceId = mapInstanceId;
                if (ownerEpoch != 0)
                    OwnerEpoch = ownerEpoch;
            }
        }

        public bool ObserveServerPush(ServerPushEnvelope envelope, GameResponse inner)
        {
            if (envelope == null || envelope.ServerSeq == 0)
                return false;
            NoteAoiClock(Clock.ElapsedMilliseconds);
            if (!envelope.Reliable)
            {
                // Stats only: unreliable AOI still counts for export; reliability cursor unchanged.
                if (inner != null && inner.AoiDelta != null)
                    ApplyDelta(inner.AoiDelta);
                return false;
            }

            if (inner != null && inner.AoiDelta != null &&
                inner.AoiDelta.MapInstanceId != 0 &&
                MapInstanceId != 0 &&
                inner.AoiDelta.MapInstanceId != MapInstanceId)
            {
                ResetForOtherInstance(inner.AoiDelta.MapInstanceId, 0);
                return false;
            }

            if (LastAppliedServerSeq != 0 && envelope.ServerSeq <= LastAppliedServerSeq)
                return false;
            if (LastAppliedServerSeq != 0 && envelope.ServerSeq > LastAppliedServerSeq + 1)
            {
                // F5: gaps used to drop all counters. Keep counting for export without advancing
                // the reliable cursor (move loop behavior unchanged).
                HasGap = true;
                Healthy = false;
                _gapSkipped++;
                if (inner != null && inner.AoiDelta != null)
                    ApplyDelta(inner.AoiDelta);
                else if (inner != null && inner.FullSnapshot != null)
                    ApplySnapshotForStats(inner.FullSnapshot);
                return false;
            }

            if (inner == null)
            {
                Healthy = false;
                return false;
            }

            if (inner.FullSnapshot != null)
            {
                if (!ApplySnapshot(inner.FullSnapshot))
                    return false;
                if (envelope.ServerSeq > LastAppliedServerSeq)
                    LastAppliedServerSeq = envelope.ServerSeq;
                return true;
            }

            if (inner.AoiDelta != null)
                ApplyDelta(inner.AoiDelta);
            LastAppliedServerSeq = envelope.ServerSeq;
            HasGap = false;
            return true;
        }

        /// <summary>
        /// Bare AoiDelta frames (not wrapped in ServerPush). Stats only — no server_seq cursor.
        /// </summary>
        public void ObserveBareAoiDelta(AoiDelta delta)
        {
            if (delta == null)
                return;
            _bareFrames++;
            if (delta.MapInstanceId != 0 && MapInstanceId != 0 && delta.MapInstanceId != MapInstanceId)
                ResetForOtherInstance(delta.MapInstanceId, 0);
            ApplyDelta(delta);
        }

        public bool ApplySnapshot(FullStateSnapshotRsp snap)
        {
            if (snap == null || !snap.Ok)
            {
                Healthy = false;
                return false;
            }

            if (!WorldSnapshotApplier.AcceptsEpoch(OwnerEpoch, snap.OwnerEpoch))
            {
                Healthy = false;
                return false;
            }

            if (snap.MapInstanceId != 0 && MapInstanceId != 0 && snap.MapInstanceId != MapInstanceId)
            {
                ResetForOtherInstance(snap.MapInstanceId, snap.OwnerEpoch);
            }

            var wire = snap.AoiEntities != null ? snap.AoiEntities.Count : 0;
            if (!WorldSnapshotApplier.ShouldReplaceEntities(VisibleCount, wire, true, snap.RecoveryReason))
            {
                Healthy = false;
                return false;
            }

            _visible.Clear();
            _recentlyLeft.Clear();
            _monsters.Clear();
            if (snap.AoiEntities != null)
            {
                for (var i = 0; i < snap.AoiEntities.Count; i++)
                {
                    var ent = snap.AoiEntities[i];
                    var id = ent != null ? ent.PlayerId : 0;
                    if (id != 0)
                    {
                        _visible.Add(id);
                        TrackMonsterSnapshot(ent);
                    }
                }
            }

            NoteVisiblePeak();
            if (snap.MapInstanceId != 0)
                MapInstanceId = snap.MapInstanceId;
            if (snap.OwnerEpoch != 0)
                OwnerEpoch = snap.OwnerEpoch;
            if (snap.BaselineServerSeq > LastAppliedServerSeq)
                LastAppliedServerSeq = snap.BaselineServerSeq;
            HasGap = false;
            Healthy = true;
            return true;
        }

        void ApplySnapshotForStats(FullStateSnapshotRsp snap)
        {
            if (snap == null || snap.AoiEntities == null)
                return;
            for (var i = 0; i < snap.AoiEntities.Count; i++)
            {
                var id = snap.AoiEntities[i] != null ? snap.AoiEntities[i].PlayerId : 0;
                if (id == 0)
                    continue;
                _visible.Add(id);
                _aoiEnterEvents++;
            }

            NoteVisiblePeak();
        }

        void ApplyDelta(AoiDelta delta)
        {
            if (delta == null)
                return;
            for (var i = 0; i < delta.Events.Count; i++)
            {
                var ev = delta.Events[i];
                var id = ev != null && ev.Entity != null ? ev.Entity.PlayerId : 0;
                if (id == 0)
                    continue;
                if (ev.Op == (int)AoiOp.Enter)
                {
                    _aoiEnterEvents++;
                    _visible.Add(id);
                    _recentlyLeft.Remove(id);
                    TrackMonsterSnapshot(ev.Entity);
                    NoteVisiblePeak();
                }
                else if (ev.Op == (int)AoiOp.Move)
                {
                    _aoiMoveEvents++;
                    if (ev.Entity != null && ev.Entity.MoveStartMs != 0)
                        _moveWithStartMs++;
                    TrackMonsterSnapshot(ev.Entity);
                    if (!_visible.Contains(id))
                    {
                        _unknownMove++;
                        if (_recentlyLeft.Contains(id))
                            _leaveThenMove++;
                    }
                }
                else if (ev.Op == (int)AoiOp.Leave)
                {
                    _aoiLeaveEvents++;
                    _monsters.TryRemove(id, out _);
                    if (!_visible.Remove(id))
                        _duplicateLeave++;
                    else
                        RememberLeft(id);
                }
            }
        }

        void RememberLeft(ulong id)
        {
            if (_recentlyLeft.Count >= RecentlyLeftCap)
                _recentlyLeft.Clear();
            _recentlyLeft.Add(id);
        }

        void NoteVisiblePeak()
        {
            if (_visible.Count > _visiblePeak)
                _visiblePeak = _visible.Count;
        }

        public void CopyVisibleIds(List<ulong> dest)
        {
            if (dest == null)
                return;
            dest.Clear();
            foreach (var id in _visible)
                dest.Add(id);
            dest.Sort();
        }

        public void CopyInto(BotMovementMetrics metrics)
        {
            if (metrics == null)
                return;
            metrics.AoiEnterEvents = _aoiEnterEvents;
            metrics.AoiLeaveEvents = _aoiLeaveEvents;
            metrics.AoiMoveEvents = _aoiMoveEvents;
            metrics.AoiUnknownMove = _unknownMove;
            metrics.AoiLeaveThenMove = _leaveThenMove;
            metrics.AoiMoveWithStartMs = _moveWithStartMs;
            metrics.AoiVisiblePeak = _visiblePeak;
            metrics.AoiVisibleLast = _visible.Count;
            metrics.AoiGapSkipped = _gapSkipped;
            metrics.AoiBareFrames = _bareFrames;
        }

        internal bool NoteAoiClock(long nowMs)
        {
            if (_nextAoiLogMs == 0)
            {
                _nextAoiLogMs = nowMs + AoiLogIntervalMs;
                return false;
            }

            if (nowMs < _nextAoiLogMs)
                return false;
            _nextAoiLogMs = nowMs + AoiLogIntervalMs;
            LunaLog.Info("aoi visible=" + _visible.Count +
                             " unknown_move=" + _unknownMove +
                             " leave_then_move=" + _leaveThenMove +
                             " duplicate_leave=" + _duplicateLeave);
            return true;
        }

        public void ObserveEnterMapSnapshot(EnterMapRsp rsp)
        {
            if (rsp == null || rsp.AoiSnapshot == null)
                return;
            for (var i = 0; i < rsp.AoiSnapshot.Count; i++)
            {
                var ent = rsp.AoiSnapshot[i];
                if (ent == null || ent.PlayerId == 0)
                    continue;
                TrackMonsterSnapshot(ent);
            }
        }

        public void ObserveCombatDamage(CombatDamagePush dmg)
        {
            if (dmg == null || dmg.TargetType != 1 || dmg.TargetId == 0)
                return;
            if (_monsters.TryGetValue(dmg.TargetId, out var cur))
            {
                cur.Hp = dmg.TargetHp;
                if (dmg.TargetMaxHp > 0)
                    cur.MaxHp = dmg.TargetMaxHp;
                cur.Alive = !dmg.TargetKilled && dmg.TargetHp > 0;
                _monsters[dmg.TargetId] = cur;
            }
        }

        public bool TryFindNearestAliveMonster(Vector3 origin, float maxRange, out BotMonsterTarget best)
        {
            best = default;
            var bestSq = maxRange * maxRange;
            var found = false;
            foreach (var kv in _monsters)
            {
                var m = kv.Value;
                if (!m.Alive || m.Id == 0)
                    continue;
                var dx = m.X - origin.x;
                var dz = m.Z - origin.z;
                var d2 = dx * dx + dz * dz;
                if (d2 < bestSq)
                {
                    bestSq = d2;
                    best = m;
                    found = true;
                }
            }
            return found;
        }

        public int KnownAliveMonsterCount
        {
            get
            {
                var n = 0;
                foreach (var kv in _monsters)
                {
                    if (kv.Value.Alive && kv.Value.Id != 0)
                        n++;
                }
                return n;
            }
        }

        /// <summary>P1-06: 查找最近的历史怪物/战斗活跃坐标，供长期无目标机器人回返怪区。</summary>
        public bool TryFindNearestMonsterHotspot(Vector3 origin, out Vector3 anchor)
        {
            anchor = default;
            var bestSq = float.MaxValue;
            var found = false;
            foreach (var kv in _monsterHotspots)
            {
                var p = kv.Value;
                var dx = p.x - origin.x;
                var dz = p.z - origin.z;
                var d2 = dx * dx + dz * dz;
                if (d2 < bestSq)
                {
                    bestSq = d2;
                    anchor = p;
                    found = true;
                }
            }
            return found;
        }

        void TrackMonsterSnapshot(EntitySnapshot ent)
        {
            if (ent == null || ent.PlayerId == 0 || ent.EntityType != 1)
                return;
            var alive = !string.Equals(ent.LifeState, "DEAD", System.StringComparison.OrdinalIgnoreCase) &&
                        (ent.MaxHp <= 0 || ent.Hp > 0);
            var px = ent.Position != null ? ent.Position.X : 0f;
            var py = ent.Position != null ? ent.Position.Y : 0f;
            var pz = ent.Position != null ? ent.Position.Z : 0f;
            if (ent.Position != null && (_monsterHotspots.Count < 16 || _monsterHotspots.ContainsKey(ent.PlayerId)))
                _monsterHotspots[ent.PlayerId] = new Vector3(px, py, pz);
            _monsters[ent.PlayerId] = new BotMonsterTarget
            {
                Id = ent.PlayerId,
                TemplateId = ent.TemplateId,
                X = px,
                Y = py,
                Z = pz,
                Hp = ent.Hp,
                MaxHp = ent.MaxHp > 0 ? ent.MaxHp : 100f,
                Alive = alive
            };
        }

        void ResetForOtherInstance(ulong mapInstanceId, ulong ownerEpoch)
        {
            _visible.Clear();
            _recentlyLeft.Clear();
            _monsters.Clear();
            _monsterHotspots.Clear();
            _unknownMove = 0;
            _duplicateLeave = 0;
            _aoiEnterEvents = 0;
            _aoiLeaveEvents = 0;
            _aoiMoveEvents = 0;
            _leaveThenMove = 0;
            _moveWithStartMs = 0;
            _visiblePeak = 0;
            _gapSkipped = 0;
            _bareFrames = 0;
            _nextAoiLogMs = 0;
            MapInstanceId = mapInstanceId;
            if (ownerEpoch != 0)
                OwnerEpoch = ownerEpoch;
            LastAppliedServerSeq = 0;
            HasGap = false;
            Healthy = false;
        }
    }
}
