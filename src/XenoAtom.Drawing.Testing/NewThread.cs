// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing;

/// <summary>Runs a part of a test in a thread of its own.</summary>
public static class NewThread
{
    /// <summary>The size of a stack with room for 64 layers in each other. The thread of a test can have less, as on Windows without SIMD.</summary>
    public const int LargeStack = 16 << 20;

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
}
