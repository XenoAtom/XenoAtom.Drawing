// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime;

namespace XenoAtom.Drawing.Testing;

/// <summary>Counts what code allocates that rents arrays from a shared pool, such as <see cref="ArrayPool{T}.Shared"/>.</summary>
/// <remarks>
/// A full collection empties the shared pools if the memory of the computer is nearly full. Any code can cause one, and code that then needs its arrays again
/// has to allocate them, although nothing is wrong with it. So the action that fills the pools and the one that is counted run without collections.
/// </remarks>
public static class AllocatedBytes
{
    /// <summary>What both actions can allocate together, also when they run twice. With more, a collection could come between them.</summary>
    private const long MaxBytes = 32 << 20;

    /// <summary>Runs two actions, and counts what the second one allocates in this thread.</summary>
    /// <remarks>
    /// Something else can make the second action allocate once. .NET makes its table for the results of casts larger. Another thread has arrays of the pool in the
    /// moment in which the action needs them. Or the GPU is late, so XenoAtom.Graphics needs one more buffer for uploads, which it had freed after ten seconds
    /// without a use. So if the second action has allocated, both run again, up to two times, and only the last number counts. What the action allocates in each run
    /// is still found. To find what happens only every hundred frames, one run must have more frames than that.
    /// </remarks>
    /// <param name="fillPools">
    /// Uses the same arrays as the other action, so that they are in the pools after it. It also prepares what the other action can use only once.
    /// </param>
    /// <param name="action">The action that is counted.</param>
    /// <returns>The number of bytes.</returns>
    /// <exception cref="InvalidOperationException">A collection was possible, so the number would mean nothing.</exception>
    public static long Count(Action fillPools, Action action)
    {
        if (!GC.TryStartNoGCRegion(MaxBytes))
        {
            throw new InvalidOperationException($"There is no memory for {MaxBytes} bytes without a collection");
        }
        try
        {
            // The region begins with a full collection, and the pools hear of it from a finalizer.
            GC.WaitForPendingFinalizers();
            var allocated = RunBoth(fillPools, action);
            for (var i = 0; i < 2 && allocated != 0; i++)
            {
                allocated = RunBoth(fillPools, action);
            }
            if (GCSettings.LatencyMode != GCLatencyMode.NoGCRegion)
            {
                throw new InvalidOperationException($"There was a collection, because the actions have allocated more than {MaxBytes} bytes. The second one: {allocated}");
            }
            return allocated;
        }
        finally
        {
            // Without this check, it would throw if the region has already ended.
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }
    }

    private static long RunBoth(Action fillPools, Action action)
    {
        fillPools();
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Puts two arrays of each size into the shared pool of bytes.</summary>
    /// <remarks>
    /// With only one, the pool can allocate later: it keeps the first array for this thread, and when another one of this size comes back, it creates a list
    /// for each core. It does this once for each size.
    /// </remarks>
    /// <param name="maxLength">The length that the largest arrays have at most.</param>
    public static void FillPool(int maxLength)
    {
        for (var length = 16; length <= maxLength; length *= 2)
        {
            byte[] first = ArrayPool<byte>.Shared.Rent(length), second = ArrayPool<byte>.Shared.Rent(length);
            ArrayPool<byte>.Shared.Return(first);
            ArrayPool<byte>.Shared.Return(second);
        }
    }
}
