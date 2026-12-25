// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>A rounded rectangle around the origin of its own space, without a smaller one in it. Or a clip whose tiles have a grid.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuShape
{
    public const uint None = uint.MaxValue;

    /// <summary>From pixels to the space of the shape: the two columns.</summary>
    public Vector4 Matrix;

    /// <summary>What the matrix adds.</summary>
    public Vector2 Offset;

    public Vector2 HalfSize;

    /// <summary>The radii of the corners: top left, top right, bottom right, bottom left.</summary>
    public Vector4 RadiusX;

    /// <inheritdoc cref="RadiusX"/>
    public Vector4 RadiusY;

    /// <summary>The point where the four corners meet. It is the middle, 0, unless a corner reaches beyond it.</summary>
    public Vector2 Split;

    /// <summary>How much smaller the half size and the radii of the inner one are. The half size if there is none.</summary>
    public Vector2 Inset;

    /// <summary>The pixel from which the matrix counts, or the first one of the grid.</summary>
    public int X;

    /// <inheritdoc cref="X"/>
    public int Y;

    /// <summary>For a clip, the shape around it that hides something too.</summary>
    public uint Next;

    /// <summary>
    /// For a clip with a grid, the place of the grid between the edges, and 1 in the lowest bit if the clip hides what is inside. Otherwise
    /// <see cref="None"/>.
    /// </summary>
    public uint Tiles;

    /// <summary>Gets whether another shape has the same outline.</summary>
    public readonly bool HasSameFormula(in GpuShape other)
        => Tiles == None && other.Tiles == None && Matrix == other.Matrix && Offset == other.Offset && HalfSize == other.HalfSize && RadiusX == other.RadiusX
           && RadiusY == other.RadiusY && Split == other.Split && Inset == other.Inset && X == other.X && Y == other.Y;
}
