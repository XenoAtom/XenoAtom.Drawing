// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing;

/// <summary>Runs a test, or a part of it, in a thread of its own.</summary>
/// <remarks>
/// A test needs it if the size of the stack matters. And it needs it if it makes strokes, and counts what its thread allocates or looks at the lists of the
/// strokes: a thread keeps these lists for the next stroke, and drops large ones that no stroke has needed for 10 seconds. After the large stroke of another
/// test in the same thread, this can happen in the middle of this one, and then a stroke creates new lists. A new thread only has what the test leaves there.
/// </remarks>
public static class NewThread
{
    /// <summary>The size of a stack with room for 64 layers in each other. The thread of a test can have less, as on Windows without SIMD.</summary>
    public const int LargeStack = 16 << 20;

    /// <summary>Runs a test in a new thread with a stack of the usual size, and waits for it. An exception reaches the caller as it is.</summary>
    public static void Run(Action test) => Run(stackSize: 0, () =>
    {
        test();
        return true;
    });

    /// <summary>Runs a function in a new thread with a stack of this size, and waits for it. An exception, such as the one of an assertion, reaches the caller as it is.</summary>
    public static T Run<T>(int stackSize, Func<T> run)
    {
        // A task that runs synchronously would go to another thread if the stack is small.
        var result = new TaskCompletionSource<T>();
        new Thread(() =>
        {
            try
            {
                result.SetResult(run());
            }
            catch (Exception e)
            {
                result.SetException(e);
            }
        }, stackSize).Start();
        return result.Task.GetAwaiter().GetResult();
    }

    /// <summary>Runs a function in new threads, each with a little more stack than the one before, until there is enough for a first part of its work.</summary>
    /// <param name="run">The function.</param>
    /// <param name="hasPart">Whether a result has a part of the work.</param>
    /// <remarks>How much a level needs depends on the processor, on its vectors, and on whether the methods are optimized by now.</remarks>
    public static T RunWithLittleStack<T>(Func<T> run, Predicate<T> hasPart)
    {
        for (var size = 160; size <= 400; size += 16)
        {
            var result = Run(size * 1024, run);
            if (hasPart(result))
            {
                return result;
            }
        }
        throw new InvalidOperationException("Not even the first part of the work has enough stack.");
    }
}
