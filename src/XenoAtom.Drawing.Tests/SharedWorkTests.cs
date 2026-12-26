using XenoAtom.Drawing.Helpers;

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
