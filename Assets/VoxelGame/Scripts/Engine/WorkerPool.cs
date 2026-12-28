using System;
using System.Collections.Concurrent;
using System.Threading;
using UnityEngine;

namespace VoxelGame.Engine
{
    /// <summary>
    /// A small pool of dedicated background threads for mesh jobs. Separate from the .NET thread pool so planet
    /// generation (which floods the thread pool with Parallel.For work) cannot starve meshing.
    /// </summary>
    public sealed class WorkerPool : IDisposable
    {
        private readonly BlockingCollection<Action> _jobs = new BlockingCollection<Action>();
        private readonly Thread[] _threads;
        private int _busy;

        public int Busy => Volatile.Read(ref _busy);
        public int Queued => _jobs.Count;
        public int ThreadCount => _threads.Length;

        public WorkerPool(int threads, string name)
        {
            _threads = new Thread[Math.Max(1, threads)];
            for (int i = 0; i < _threads.Length; i++)
            {
                _threads[i] = new Thread(Run) { IsBackground = true, Name = $"{name} {i}" };
                _threads[i].Start();
            }
        }

        public void Enqueue(Action job) => _jobs.Add(job);

        private void Run()
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                Interlocked.Increment(ref _busy);
                try { job(); }
                catch (Exception e) { Debug.LogException(e); }
                finally { Interlocked.Decrement(ref _busy); }
            }
        }

        public void Dispose()
        {
            _jobs.CompleteAdding();
        }
    }
}
