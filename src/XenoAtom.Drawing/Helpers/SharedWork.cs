// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Work in chunks that several threads do together: the one that asks for it, and some of the thread pool.</summary>
/// <remarks>
/// The thread that asks works too, so a busy thread pool makes it slower, but does not stop it. No thread stays alive for this, and once there are enough
/// helpers, nothing is allocated, except by the first sleep of another thread that asks. One thread at a time can ask. A helper that the pool has not started when all is done does not keep the work in memory.
/// </remarks>
/// <param name="maxHelpers">How many threads can help the one that asks.</param>
/// <param name="costPerHelper">How much work there must be for each of them.</param>
internal abstract class SharedWork(int maxHelpers, int costPerHelper)
{
    /// <summary>The work for which it is worth to wake up a thread: about 50 µs. The unit is 10 ns.</summary>
    public const int DefaultCostPerHelper = 5000;

    // Added to the number of chunks that are not done while the thread that asked sleeps. It is the sign, so no number of chunks looks like it.
    private const int IsAsleep = int.MinValue;

    // More than most chunks take: 50 µs. A busy system can wake up a thread many milliseconds after its signal, so it is worth to sleep only when a helper has been
    // stopped, or has a long chunk.
    private static readonly long s_timeBeforeSleep = Stopwatch.Frequency / 20_000;

    public FrameCancellation? Cancellation { get; set; }

    private Helper[] _helpers = [];

    // Wakes up the thread that asked. Null until there are helpers, and on Windows.
    private AutoResetEvent? _end;
    private Exception? _exception;
    private int _chunkCount;

    // The chunks that nobody has taken yet. Below 0, there is nothing to do, and no other field is safe to read.
    private int _waitingChunks;

    // The chunks that are not done, and IsAsleep. Both are one number, so who does the last chunk knows for sure whether to wake up the thread that asked.
    private int _unfinishedChunks;

    /// <summary>Gets or sets how many threads can help the one that asks.</summary>
    public int MaxHelpers { get; set; } = maxHelpers;

    /// <summary>Gets how much work there must be for each of them.</summary>
    protected int CostPerHelper => costPerHelper;

    /// <summary>Gets how many threads are worth to be asked.</summary>
    /// <param name="chunkCount">The number of chunks.</param>
    /// <param name="cost">The time of all of them for one thread, in units of about 10 ns.</param>
    protected int GetHelperCount(int chunkCount, long cost) => (int)Math.Max(Math.Min(Math.Min(cost / CostPerHelper, chunkCount - 1), MaxHelpers), 0);

    /// <summary>Does some of the work. What several chunks change belongs to a worker, or needs a lock.</summary>
    /// <param name="chunk">Which chunk. They are taken from the first one to the last one.</param>
    /// <param name="worker">
    /// Who does it: 0 for the thread that asked, and up to the largest number of helpers of any call until now, because one can be late. A worker does one
    /// chunk at a time.
    /// </param>
    protected abstract void Work(int chunk, int worker);

    /// <summary>Does all chunks, and returns when they are done.</summary>
    /// <param name="chunkCount">The number of chunks.</param>
    /// <param name="helperCount">How many threads of the pool are asked to help, see <see cref="GetHelperCount"/>. They come if they are free.</param>
    protected void DoAll(int chunkCount, int helperCount)
    {
        if (chunkCount <= 0)
        {
            return;
        }
        if (_helpers.Length < helperCount)
        {
            AddHelpers(helperCount);
        }
        _exception = null;
        _unfinishedChunks = chunkCount;
        _chunkCount = chunkCount;

        // From here on, everything belongs to who takes a chunk, also to a thread that is late from the last time.
        Volatile.Write(ref _waitingChunks, chunkCount);
        for (var i = 0; i < helperCount; i++)
        {
            _helpers[i].Start(this);
        }
        TakeChunks(worker: 0);
        WaitForHelpers();

        // All chunks are done, also if one has failed. This waits for no helper: one that starts now finds no work, or no chunk.
        for (var i = 0; i < helperCount; i++)
        {
            _helpers[i].Forget();
        }
        if (_exception is { } exception)
        {
            _exception = null;
            ExceptionDispatchInfo.Throw(exception);
        }
    }

    private void AddHelpers(int count)
    {
        if (_end is null && !OperatingSystem.IsWindows())
        {
            _end = new(false);
            WaitForSignal(milliseconds: 0); // The first wait of a thread allocates. So it is this one, and not one in a later frame.
        }
        var helpers = new Helper[count];
        _helpers.CopyTo(helpers);
        for (var i = _helpers.Length; i < count; i++)
        {
            helpers[i] = new(i + 1);
        }
        _helpers = helpers;
    }

    private void TakeChunks(int worker)
    {
        while (Interlocked.Decrement(ref _waitingChunks) is var waiting and >= 0)
        {
            try
            {
                Cancellation?.Check();
                Work(_chunkCount - 1 - waiting, worker);
            }
            catch (Exception exception)
            {
                if (exception is OperationCanceledException canceled && Cancellation?.IsCancellation(canceled) == true)
                {
                    // A fault from another worker wins, whichever came first.
                    Interlocked.CompareExchange(ref _exception, exception, null);
                    // Count the untaken chunks with this one. The caller still waits for every chunk already claimed.
                    var skipped = Interlocked.Exchange(ref _waitingChunks, 0);
                    Finish(1 + Math.Max(0, skipped));
                    return;
                }
                Interlocked.Exchange(ref _exception, exception);
            }
            Finish(1);
        }
    }

    private void Finish(int chunkCount)
    {
        if (Interlocked.Add(ref _unfinishedChunks, -chunkCount) == IsAsleep)
        {
            _end!.Set();
        }
    }

    // Thread.Yield, Thread.Sleep(0), and SpinWait.SpinOnce, which calls them, give the processor to other programs. On a busy computer it comes back after a time
    // slice: 10 ms on macOS, also when the helpers are done after a microsecond. That is more than a frame.
    private void WaitForHelpers()
    {
        if (Volatile.Read(ref _unfinishedChunks) == 0)
        {
            return;
        }
        var start = Stopwatch.GetTimestamp();
        do
        {
            Thread.SpinWait(8);
            if (Volatile.Read(ref _unfinishedChunks) == 0)
            {
                return;
            }
        }
        while (Stopwatch.GetTimestamp() - start < s_timeBeforeSleep);

        if (OperatingSystem.IsWindows())
        {
            // The thread of a window often is in a single-threaded apartment. There, each wait of .NET can call other code of the program, which could draw with the
            // same renderer in the middle of this frame.
            while (Volatile.Read(ref _unfinishedChunks) != 0)
            {
                Thread.Yield();
            }
            return;
        }
        SleepUntilEnd();
    }

    private void SleepUntilEnd()
    {
        if (Interlocked.Add(ref _unfinishedChunks, IsAsleep) == IsAsleep)
        {
            return; // The last chunk was done just before this, so there is no signal
        }
        var isInterrupted = false;
        while (true)
        {
            try
            {
                WaitForSignal(Timeout.Infinite);
                break;
            }
            catch (ThreadInterruptedException)
            {
                // The helpers still use what belongs to the caller. So the interruption is for its next wait.
                isInterrupted = true;
            }
        }
        if (isInterrupted)
        {
            Thread.CurrentThread.Interrupt();
        }
    }

    // A SynchronizationContext can ask to do the waits of its thread itself. Then it could end this one with an exception, or call other code of the program.
    private void WaitForSignal(int milliseconds)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            _end!.WaitOne(milliseconds);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private sealed class Helper(int worker) : IThreadPoolWorkItem
    {
        // Null when all is done: a busy thread pool can have this helper for a long time, and the work has large lists. This does not decide who takes part.
        // Only the decrement in TakeChunks does: a helper that still sees the work after the end gets no chunk, and changes nothing.
        private SharedWork? _work;
        private int _isStarted;

        /// <summary>Asks the thread pool to work, unless it is still going to do so from the last time.</summary>
        /// <param name="work">What to do.</param>
        public void Start(SharedWork work)
        {
            Volatile.Write(ref _work, work);
            if (Interlocked.Exchange(ref _isStarted, 1) == 0)
            {
                ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
            }
        }

        /// <summary>There is nothing to do any more.</summary>
        public void Forget() => Volatile.Write(ref _work, null);

        void IThreadPoolWorkItem.Execute()
        {
            Volatile.Read(ref _work)?.TakeChunks(worker);
            Volatile.Write(ref _isStarted, 0);
        }
    }
}
