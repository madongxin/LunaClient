using System;
using System.Collections.Concurrent;
using Luna.Network;
using UnityEngine;

namespace Luna.Bootstrap
{
    public sealed class LunaMainThreadDispatcher : MonoBehaviour, IMainThreadDispatcher
    {
        readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
        int _backlog;

        public int Backlog => System.Threading.Interlocked.CompareExchange(ref _backlog, 0, 0);

        public static LunaMainThreadDispatcher Ensure(GameObject host)
        {
            var existing = host.GetComponent<LunaMainThreadDispatcher>();
            return existing != null ? existing : host.AddComponent<LunaMainThreadDispatcher>();
        }

        public void Enqueue(Action action)
        {
            if (action == null)
                return;
            _queue.Enqueue(action);
            System.Threading.Interlocked.Increment(ref _backlog);
        }

        public int Pump(int max = 256)
        {
            var n = 0;
            while (n < max && _queue.TryDequeue(out var action))
            {
                System.Threading.Interlocked.Decrement(ref _backlog);
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    LunaLog.Error(ex.ToString());
                }

                n++;
            }

            return n;
        }

        void Update()
        {
            Pump(2048);
        }
    }
}
