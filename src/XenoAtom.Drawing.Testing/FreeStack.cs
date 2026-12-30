// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Testing;

/// <summary>Measures how much of its stack a thread does not need.</summary>
public static class FreeStack
{
    /// <summary>The stack of a thread on Windows, in bytes.</summary>
    public const int StackSize = 1536 * 1024;

    /// <summary>
    /// Gets how many bytes of the stack can be used before something is drawn, so that it is still complete. The size of a stack itself is not exact: Windows rounds
    /// it to 64 KB.
    /// </summary>
    /// <param name="isComplete">Draws it, on a new thread, and returns whether nothing was left out.</param>
    /// <exception cref="InvalidOperationException">The whole stack is too small.</exception>
    public static int Measure(Func<bool> isComplete) => NewThread.Run(StackSize, () =>
    {
        if (!IsComplete(0))
        {
            throw new InvalidOperationException("The whole stack is too small.");
        }
        var (free, used) = (0, StackSize - 64 * 1024);
        while (used - free > 512)
        {
            var middle = (free + used) / 2;
            (free, used) = IsComplete(middle) ? (middle, used) : (free, middle);
        }
        return free;

        [MethodImpl(MethodImplOptions.NoInlining)]
        bool IsComplete(int usedBytes)
        {
            Span<byte> bytes = stackalloc byte[usedBytes + 1];
            bytes[usedBytes] = 1;
            return isComplete() && bytes[usedBytes] == 1;
        }
    });
}
