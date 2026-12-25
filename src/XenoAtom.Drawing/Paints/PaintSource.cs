// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a <see cref="Paint"/> refers to when it is not one color, such as a <see cref="LinearGradient"/>.</summary>
/// <remarks>
/// <para>
/// A source never changes, and all threads can use it. Its coordinates are in the space of the shape that it fills, so the matrix of the shape
/// moves both. Only this library has classes for sources, because each renderer has to know them.
/// </para>
/// <para>Nothing throws because of its numbers. With one that is infinite or <c>NaN</c>, nothing is drawn.</para>
/// </remarks>
public abstract class PaintSource
{
    private protected PaintSource()
    {
    }

    /// <summary>Gets whether the source leaves a mark: its numbers are finite, and not everything is transparent.</summary>
    internal abstract bool IsVisible { get; }

    /// <summary>Gets whether no place is transparent.</summary>
    internal abstract bool IsOpaque { get; }
}
