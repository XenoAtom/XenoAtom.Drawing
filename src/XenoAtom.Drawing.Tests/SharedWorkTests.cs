using System.Diagnostics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

[TestClass]
public sealed class SharedWorkTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(12)]
    public void EachChunk_IsDoneOnce(int helperCount)
    {
        // Again and again, so that threads that are late from the last time meet the next one.
        var work = new Counter();
        for (var i = 0; i < 300; i++)
        {
            work.Run(1 + i % 90, helperCount);
        }
        Assert.IsFalse(work.HasSharedWorker, "Two threads were the same worker");
        Assert.IsLessThanOrEqualTo(helperCount, work.LastWorker);
    }

    [TestMethod]
    public void CancellationWaitsForTheOutstandingChunk()
    {
        using var source = new CancellationTokenSource();
        using var claimed = new ManualResetEventSlim();
        using var scope = new CellShared(CellLimits.Default).BeginCancellation(source.Token);
        var work = new InterruptedWork(source, claimed) { Cancellation = scope };
        var error = Assert.ThrowsExactly<OperationCanceledException>(work.Run);
        Assert.AreEqual(source.Token, error.CancellationToken);
        Assert.IsTrue(work.HasFinished);
    }

    private sealed class InterruptedWork(CancellationTokenSource source, ManualResetEventSlim claimed) : SharedWork(1, 1)
    {
        public bool HasFinished { get; private set; }

        public void Run() => DoAll(100, 1);

        protected override void Work(int chunk, int worker)
        {
            if (worker == 0)
            {
                Assert.IsTrue(claimed.Wait(TimeSpan.FromSeconds(5)));
                source.Cancel();
            }
            else
            {
                claimed.Set();
                Assert.IsTrue(source.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(5)));
                HasFinished = true;
            }
        }
    }

    [TestMethod]
    public void CancellationDoesNotHideAWorkerFailure()
    {
        Check(new InvalidOperationException());
        Check(new OperationCanceledException(new CancellationToken(canceled: true)));

        static void Check<T>(T fault) where T : Exception
        {
            using var source = new CancellationTokenSource();
            var shared = new CellShared(CellLimits.Default);
            using var scope = shared.BeginCancellation(source.Token);
            var checks = 0;
            shared.OnCancellationCheck = () => checks++;
            var work = new FailingWork(source, fault) { Cancellation = scope };
            Assert.AreSame(fault, Assert.ThrowsExactly<T>(work.Run));
            Assert.AreEqual(2, checks);
        }
    }

    private sealed class FailingWork(CancellationTokenSource source, Exception fault) : SharedWork(0, 1)
    {
        public void Run() => DoAll(2, 0);

        protected override void Work(int chunk, int worker)
        {
            // The first chunk fails. The check of the second sees cancellation.
            source.Cancel();
            throw fault;
        }
    }

    [TestMethod]
    public void Exception_ComesToTheCaller()
    {
        var work = new Counter { BadChunk = 20 };
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => work.Run(50, 4));
        Assert.AreEqual("Chunk 20", exception.Message);
        work.BadChunk = -1;
        work.Run(50, 4);
    }

    [TestMethod]
    [DataRow(100, 1000L, 7)]
    [DataRow(100, 450L, 4)]
    [DataRow(100, 99L, 0)]
    [DataRow(3, 1000L, 2)]
    [DataRow(0, 1000L, 0)]
    public void Helpers_NeedChunksAndWork(int chunkCount, long cost, int expected) => Assert.AreEqual(expected, new Counter().GetHelpers(chunkCount, cost));

    [TestMethod]
    public void SecondTime_AllocatesNothing()
    {
        var work = new Counter();
        work.Run(90, 5);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            work.Run(90, 5);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Each time in a new thread, because what a thread needs to sleep is allocated the first time. What most runs allocate counts: in a few of them the pool
    // starts a thread, or the helper is done before this thread begins to wait.
    [TestMethod]
    public void WaitForASlowHelper_AllocatesNothing()
    {
        var work = new SlowHelper();
        var allocated = new List<long>();
        for (var i = 0; i < 100 && allocated.Count < 21; i++)
        {
            if (NewThread.Run(stackSize: 0, work.Run) is { } bytes)
            {
                allocated.Add(bytes);
            }
        }
        allocated.Sort();
        Assert.HasCount(21, allocated);
        Assert.AreEqual(0, allocated[10], string.Join(", ", allocated));
    }

    // What all threads do besides the work. Others also use the threads of the pool, but not between all runs.
    [TestMethod]
    public void Runs_AllocateNothingInAnyThread()
    {
        var work = new Meeting(helperCount: 3);
        long? least = null;
        for (var i = 0; i < 100 && least != 0; i++)
        {
            if (work.Run() is { } allocated)
            {
                least = Math.Min(least ?? long.MaxValue, allocated);
            }
        }
        Assert.AreEqual(0, least);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HelpersThatHaveNotStarted_DoNotKeepTheWork(bool isBad)
    {
        // All threads of the pool wait, and there is more work for them before the helpers. So the helpers stay in the queue until the end of the test.
        using var end = new ManualResetEvent(false);
        ThreadPool.GetMinThreads(out var count, out _);
        count = 4 * Math.Max(count, ThreadPool.ThreadCount) + 100;
        using var blocked = new CountdownEvent(count);
        for (var i = 0; i < count; i++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(_ =>
            {
                end.WaitOne();
                blocked.Signal();
            }, null);
        }
        try
        {
            var work = RunAndDrop(isBad);
            GC.Collect();
            Assert.IsFalse(work.IsAlive);
        }
        finally
        {
            end.Set();
            blocked.Wait();
        }

        // Nothing here has the work after this returns, also if the JIT has not optimized the code.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference RunAndDrop(bool isBad)
        {
            var work = new Counter();
            work.Run(90, 5);
            if (isBad)
            {
                work.BadChunk = 20;
                Assert.ThrowsExactly<InvalidOperationException>(() => work.Run(90, 5));
            }
            Assert.AreEqual(0, work.LastWorker, "A helper has started");
            return new(work);
        }
    }

    // Each thread waits in its chunk until all others have one too. So every helper takes part, and does the same number of chunks.
    private sealed class Meeting(int helperCount) : SharedWork(helperCount, costPerHelper: 1)
    {
        private const int ChunksOfAThread = 3;

        // What this thread had allocated at the end of its last chunk.
        [ThreadStatic] private static long? t_last;

        private readonly int _threadCount = helperCount + 1;
        private long _allocated;
        private int _arrivals;
        private bool _hasNewThread;
        private bool _isLate;

        // Returns what the threads have allocated since their last chunk in the run before, or null if one was not in a run before, or did not come.
        public long? Run()
        {
            (_allocated, _arrivals, _hasNewThread, _isLate) = (0, 0, false, false);
            DoAll(ChunksOfAThread * _threadCount, _threadCount - 1);
            return _hasNewThread || _isLate ? null : _allocated;
        }

        protected override void Work(int chunk, int worker)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            if (t_last is { } last)
            {
                Interlocked.Add(ref _allocated, allocated - last);
            }
            else
            {
                Volatile.Write(ref _hasNewThread, true);
            }

            // A helper that is still leaving the run before is not asked again, so this one ends without it.
            var all = (Interlocked.Increment(ref _arrivals) + _threadCount - 1) / _threadCount * _threadCount;
            var start = Environment.TickCount64;
            var wait = new SpinWait();
            while (Volatile.Read(ref _arrivals) < all && !Volatile.Read(ref _isLate))
            {
                if (Environment.TickCount64 - start > 1000)
                {
                    Volatile.Write(ref _isLate, true);
                }
                wait.SpinOnce();
            }
            t_last = GC.GetAllocatedBytesForCurrentThread();
        }
    }

    // The helper is still in its chunk when the thread that asked has nothing more to do.
    private sealed class SlowHelper() : SharedWork(maxHelpers: 1, costPerHelper: 1)
    {
        private bool _hasHelper;

        // Returns what this thread has allocated, or null if the helper did not come: one that is still leaving the run before is not asked again.
        public long? Run()
        {
            _hasHelper = false;
            var before = GC.GetAllocatedBytesForCurrentThread();
            DoAll(chunkCount: 2, helperCount: 1);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            return Volatile.Read(ref _hasHelper) ? allocated : null;
        }

        protected override void Work(int chunk, int worker)
        {
            if (worker != 0)
            {
                Volatile.Write(ref _hasHelper, true);
            }
            var start = Stopwatch.GetTimestamp();
            while (worker == 0 ? !Volatile.Read(ref _hasHelper) && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 200 : Stopwatch.GetElapsedTime(start).TotalMilliseconds < 5)
            {
                Thread.SpinWait(10);
            }
        }
    }

    private sealed class Counter() : SharedWork(maxHelpers: 7, costPerHelper: 100)
    {
        private readonly int[] _counts = new int[100];
        private readonly int[] _users = new int[20];
        private int _lastWorker;

        public int BadChunk { get; set; } = -1;

        public bool HasSharedWorker { get; private set; }

        public int LastWorker => _lastWorker;

        public int GetHelpers(int chunkCount, long cost) => GetHelperCount(chunkCount, cost);

        public void Run(int chunkCount, int helperCount)
        {
            _counts.AsSpan().Clear();
            DoAll(chunkCount, helperCount);
            Assert.AreEqual(-1, _counts.AsSpan(0, chunkCount).IndexOfAnyExcept(1));
            Assert.AreEqual(-1, _counts.AsSpan(chunkCount).IndexOfAnyExcept(0));
        }

        protected override void Work(int chunk, int worker)
        {
            HasSharedWorker |= Interlocked.Increment(ref _users[worker]) != 1;
            Interlocked.Increment(ref _counts[chunk]);
            for (var last = _lastWorker; worker > last; last = _lastWorker)
            {
                Interlocked.CompareExchange(ref _lastWorker, worker, last);
            }
            Thread.SpinWait(50);
            Interlocked.Decrement(ref _users[worker]);
            if (chunk == BadChunk)
            {
                throw new InvalidOperationException($"Chunk {chunk}");
            }
        }
    }
}
