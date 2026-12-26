// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// A picture that something reads again instead of a bitmap. It gets the numbers of the cells as they are, and all of its pixels are replaced.
internal readonly ref partial struct CellTarget
{
    // The largest number of a layer, as with the GPU. A sum of such colors is always a number.
    private const float MaxLight = 65504;

    /// <summary>Creates a target that replaces all pixels of a surface.</summary>
    /// <param name="surface">The surface.</param>
    /// <param name="way">How far the pixels of the cells are from its pixels.</param>
    public CellTarget(LightSurface surface, Size32 way) : this(default, surface.Pixels.Offset(way), isEncoded: false, null)
    {
        (_surface, _way, Background) = (surface, way, Vector4.Zero);
    }

    private Span<Vector4> GetColors(Rect32 area, int y)
        => _surface!.GetRow(y - _way.Height).Slice(area.Left - _way.Width - _surface.Pixels.Left, area.Width);

    private void FillSurface(Rect32 area, Vector4 color)
    {
        color = Limit(color);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            GetColors(area, y).Fill(color);
        }
    }

    [SkipLocalsInit]
    private void WriteToSurface(int column, int row, ReadOnlySpan<float> cell, bool isOpaque)
    {
        const int rowsAtOnce = 4;
        Span<Vector4> colors = stackalloc Vector4[TileSize * rowsAtOnce];
        var (area, left, top) = (GetArea(column, row), column * TileSize, row * TileSize);
        for (var y = 0; y < TileSize; y += rowsAtOnce)
        {
            int first = Math.Max(top + y, area.Top), end = Math.Min(top + y + rowsAtOnce, area.Bottom);
            if (first >= end)
            {
                continue;
            }
            TileBlendKernels.ReadRows(cell, y, colors);
            for (var i = first; i < end; i++)
            {
                var source = colors.Slice((i - top - y) * TileSize + area.Left - left, area.Width);
                var pixels = GetColors(area, i);
                for (var x = 0; x < pixels.Length; x++)
                {
                    pixels[x] = isOpaque ? Limit(source[x]) with { W = 1 } : Limit(source[x]);
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Limit(Vector4 color) => Vector4.ClampNative(color, new(-MaxLight), new(MaxLight));
}
