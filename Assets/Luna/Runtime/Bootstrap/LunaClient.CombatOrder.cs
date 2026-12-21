using System;
using System.Threading;
using System.Threading.Tasks;
using Luna.Network;
using Luna.Protocol;

namespace Luna.Bootstrap
{
    public sealed partial class LunaClient
    {
        // 同类消息保持原有并发。另一类必须等此前所有回包，避免后发的移动抢先推进服务器序号。
        // 由 Unity 主线程登记，等待发生在分配网络序号之前，不阻塞角色本地运动。
        sealed class CombatWindow
        {
            public Task LastDispatch = Task.CompletedTask;
            public Task Moves = Task.CompletedTask;
            public Task Skills = Task.CompletedTask;
            public int ConnectionId;
            public int Epoch;
            public ulong Map;
            public ulong Player;
            public ulong Generation;

            public void Track(bool skill, Task done)
            {
                if (skill) Skills = Join(Skills, done);
                else Moves = Join(Moves, done);
            }

            static Task Join(Task previous, Task next) =>
                previous.IsCompleted ? next : Task.WhenAll(previous, next);
        }

        CombatWindow _combatWindow;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        internal event Action<bool, double> CombatWaitMeasured;
#endif

        bool SameCombatWindow(CombatWindow w) =>
            w != null && w.ConnectionId == Connection.Generation && w.Epoch == _snapshotEpoch &&
            w.Map == Session.MapInstanceId && w.Player == Session.PlayerId &&
            w.Generation == Session.Generation;

        static async Task ReleaseAfterAsync(Task preceding, TaskCompletionSource<bool> dispatched)
        {
            await preceding.ConfigureAwait(false);
            dispatched.TrySetResult(true);
        }

        async Task<GameResponse> SendCombatAsync(GameRequest request, int budgetMs, CancellationToken ct)
        {
            if (!SameCombatWindow(_combatWindow))
                _combatWindow = new CombatWindow
                {
                    ConnectionId = Connection.Generation, Epoch = _snapshotEpoch,
                    Map = Session.MapInstanceId, Player = Session.PlayerId, Generation = Session.Generation
                };

            var window = _combatWindow;
            bool skill = request.ReleaseSkill != null;
            var prior = skill ? window.Moves : window.Skills;
            // 同一回包可能唤醒多个移动请求，按登记顺序写入发送队列。
            var preceding = window.LastDispatch;
            TaskCompletionSource<bool> dispatched = null;
            if (!prior.IsCompleted || !preceding.IsCompleted)
            {
                dispatched = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                window.LastDispatch = dispatched.Task;
                if (!preceding.IsCompleted) prior = Task.WhenAll(preceding, prior);
            }
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Track(skill, done.Task);
            try
            {
                if (!prior.IsCompleted)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        var deadline = Task.Delay(budgetMs, limit.Token);
                        await Task.WhenAny(prior, deadline);
                        limit.Cancel();
                    }

                    ct.ThrowIfCancellationRequested();
                    budgetMs -= (int)clock.ElapsedMilliseconds;
                    if (!prior.IsCompleted || budgetMs <= 0)
                        throw new LunaException(LunaErrorCode.ClientTimeout, "combat order wait timed out");
                    if (!SameCombatWindow(window) || !IsOnMap || _logoutRequested ||
                        Session.SessionReplaced || Reconnect.InFlight || _enterDepth != 0)
                        throw new LunaException(LunaErrorCode.ClientIllegalState, "combat window changed");
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    CombatWaitMeasured?.Invoke(skill, clock.Elapsed.TotalMilliseconds);
#endif
                }

                var pending = Connection.RequestAsync(request, TimeSpan.FromMilliseconds(budgetMs), ct);
                dispatched?.TrySetResult(true);
                return await pending.ConfigureAwait(false);
            }
            finally
            {
                // 前一请求超时或失败也要释放等待者。失败只交回原调用者，不重发。
                if (dispatched != null && !dispatched.Task.IsCompleted)
                {
                    if (preceding.IsCompleted) dispatched.TrySetResult(true);
                    else _ = ReleaseAfterAsync(preceding, dispatched);
                }
                done.TrySetResult(true);
            }
        }
    }
}
