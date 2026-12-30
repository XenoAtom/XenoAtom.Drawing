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

    // Each time in a new thread, because what a thread needs to sleep is allocated the first time: it must be there after a run that did not sleep. What most runs
    // allocate counts: in a few of them the pool starts a thread, or the helper is done before this thread begins to wait.
    [TestMethod]
    public void WaitForASlowHelper_AllocatesNothing()
    {
        var allocated = new List<long>();
        for (var i = 0; i < 100 && allocated.Count < 21; i++)
        {
            if (NewThread.Run(stackSize: 0, RunTwice) is { } bytes)
            {
                allocated.Add(bytes);
            }
        }
        allocated.Sort();
        Assert.HasCount(21, allocated);
        Assert.AreEqual(0, allocated[10], string.Join(", ", allocated));

        static long? RunTwice()
        {
            var work = new SlowHelper();
            work.Prepare();
            return work.Run();
        }
    }

    // A thread that waits with Thread.Yield can lose its processor for 10 ms on a busy computer, also when the helper is done after a microsecond. The state of the
    // thread says how it waits, whatever the speed of the computer.
    [TestMethod]
    [OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
    [Timeout(120_000)]
    public void WaitForAStoppedHelper_SleepsUntilItsEnd()
    {
        var work = new StoppedHelper();
        var caller = new Thread(work.Run) { IsBackground = true };
        caller.Start();
        work.WaitForHelper();
        try
        {
            AssertSleeps(caller);
            Assert.IsFalse(work.HasReturned);
        }
        finally
        {
            work.EndHelper();
        }
        caller.Join();
        Assert.IsTrue(work.WasHelperDone);
    }

    private static void AssertSleeps(Thread thread)
        => Assert.IsTrue(SpinWait.SpinUntil(() => (thread.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(30)), "It does not sleep");

    // Such a context, as WPF has one, could end the wait too early or draw with the same renderer in it.
    [TestMethod]
    [Timeout(120_000)]
    public void WaitForAStoppedHelper_DoesNotCallTheSynchronizationContext()
    {
        var work = new StoppedHelper();
        var context = new WaitingContext();
        var isKept = false;
        var caller = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(context);
            work.Run();
            isKept = SynchronizationContext.Current == context;
            SynchronizationContext.SetSynchronizationContext(null);
        }) { IsBackground = true };
        caller.Start();
        work.WaitForHelper();
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                AssertSleeps(caller);
            }
        }
        finally
        {
            work.EndHelper();
        }
        caller.Join();
        Assert.IsTrue(work.WasHelperDone);
        Assert.AreEqual(0, context.WaitCount);
        Assert.IsTrue(isKept);
    }

    private sealed class WaitingContext : SynchronizationContext
    {
        public WaitingContext() => SetWaitNotificationRequired();

        public int WaitCount { get; private set; }

        public override int Wait(IntPtr[] waitHandles, bool waitAll, int millisecondsTimeout)
        {
            WaitCount++;
            return WaitHelper(waitHandles, waitAll, millisecondsTimeout);
        }
    }

    // The helper still uses what belongs to the caller, so an interruption must not end the wait.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [Timeout(120_000)]
    public void Interruption_WaitsForTheHelperAndComesLater(bool isBefore)
    {
        var work = new StoppedHelper();
        var isInterruptedLater = false;
        var caller = new Thread(() =>
        {
            if (isBefore)
            {
                Thread.CurrentThread.Interrupt();
            }
            work.Run();
            try
            {
                Thread.Sleep(Timeout.Infinite);
            }
            catch (ThreadInterruptedException)
            {
                isInterruptedLater = true;
            }
        }) { IsBackground = true };
        caller.Start();
        work.WaitForHelper();
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                AssertSleeps(caller);
            }
            if (!isBefore)
            {
                caller.Interrupt();
            }
            Assert.IsFalse(caller.Join(50));
        }
        finally
        {
            work.EndHelper();
        }
        caller.Join();
        Assert.IsTrue(work.WasHelperDone);
        Assert.IsTrue(isInterruptedLater);
    }

    // The last chunk ends before, while and after the caller goes to sleep. A signal that is lost would keep it there.
    [TestMethod]
    [Timeout(120_000)]
    public void EndOfTheLastChunk_IsNeverMissed()
    {
        var work = new LateHelper();
        for (var i = 0; i < 3000; i++)
        {
            work.Run(TimeSpan.FromMicroseconds(i % 150));
            Assert.IsFalse(work.IsHelperWorking);
        }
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
        private bool _isPrepared;

        /// <summary>Asks for a helper, but has nothing to do.</summary>
        public void Prepare()
        {
            DoAll(chunkCount: 2, helperCount: 1);
            _isPrepared = true;
        }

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
            if (!_isPrepared)
            {
                return;
            }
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

    // The helper is in its chunk until the test lets it go on, as when the system has stopped it.
    private sealed class StoppedHelper() : SharedWork(maxHelpers: 1, costPerHelper: 1)
    {
        private readonly ManualResetEventSlim _hasHelper = new();
        private readonly ManualResetEventSlim _canEnd = new();
        private volatile bool _hasReturned;
        private volatile bool _isHelperDone;

        public bool HasReturned => _hasReturned;

        /// <summary>Gets whether the chunk of the helper was done when the caller went on.</summary>
        public bool WasHelperDone { get; private set; }

        public void Run()
        {
            DoAll(chunkCount: 2, helperCount: 1);
            WasHelperDone = _isHelperDone;
            _hasReturned = true;
        }

        public void WaitForHelper() => _hasHelper.Wait();

        public void EndHelper() => _canEnd.Set();

        protected override void Work(int chunk, int worker)
        {
            if (worker != 0)
            {
                _hasHelper.Set();
                _canEnd.Wait();
                _isHelperDone = true;
                return;
            }

            // It must not sleep here, because the test looks for that.
            while (!_hasHelper.IsSet)
            {
                Thread.SpinWait(10);
            }
        }
    }

    // The helper needs some time more than the caller, if it comes.
    private sealed class LateHelper() : SharedWork(maxHelpers: 1, costPerHelper: 1)
    {
        private TimeSpan _time;
        private volatile bool _hasHelper;
        private volatile bool _isHelperWorking;

        public bool IsHelperWorking => _isHelperWorking;

        public void Run(TimeSpan time)
        {
            (_time, _hasHelper) = (time, false);
            DoAll(chunkCount: 2, helperCount: 1);
        }

        protected override void Work(int chunk, int worker)
        {
            if (worker != 0)
            {
                (_isHelperWorking, _hasHelper) = (true, true);
            }
            var start = Stopwatch.GetTimestamp();
            while (worker == 0 ? !_hasHelper && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1 : Stopwatch.GetElapsedTime(start) < _time)
            {
                Thread.SpinWait(1);
            }
            if (worker != 0)
            {
                _isHelperWorking = false;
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
