// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>The result of a step of a filter in <see cref="double"/>, with colors that are multiplied by their alpha.</summary>
public sealed class FilterPixels
{
    private readonly Vector4D[] _colors;

    /// <summary>Creates pixels.</summary>
    /// <param name="width">The number of columns.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="getColor">Gets the color of a column and a row.</param>
    public FilterPixels(int width, int height, Func<int, int, Vector4D> getColor)
    {
        (Width, Height, _colors) = (width, height, new Vector4D[width * height]);
        for (var i = 0; i < _colors.Length; i++)
        {
            _colors[i] = getColor(i % width, i / width);
        }
    }

    /// <summary>Gets the number of columns.</summary>
    public int Width { get; }

    /// <summary>Gets the number of rows.</summary>
    public int Height { get; }

    /// <summary>Gets all pixels.</summary>
    public Rect32 Area => new(0, 0, Width, Height);

    /// <summary>Gets a color, or nothing outside of the pixels.</summary>
    public Vector4D this[int x, int y] => x >= 0 && x < Width && y >= 0 && y < Height ? _colors[y * Width + x] : default;

    /// <summary>Gets a color of an area, or what stands for it outside of the area.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="area">The area, which can be larger than the pixels.</param>
    /// <param name="edges">What is outside of the area.</param>
    public Vector4D Get(int x, int y, Rect32 area, ImageTile edges)
        => BlurReference.TryGetPlace(x, area.Left, area.Right, edges, out var column) && BlurReference.TryGetPlace(y, area.Top, area.Bottom, edges, out var row) ? this[column, row] : default;

    /// <summary>Changes each color for itself.</summary>
    public FilterPixels Change(Func<Vector4D, Vector4D> change) => new(Width, Height, (x, y) => change(this[x, y]));
}
