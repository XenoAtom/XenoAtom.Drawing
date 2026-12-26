// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>
/// Gives places to rectangles of about the size of a letter: side by side in rows of a few heights. The rows start at the end of the atlas, and
/// the slots of tiles at its beginning.
/// </summary>
internal struct GlyphShelves
{
    /// <summary>The number of pixels in a row.</summary>
    public const int Width = AtlasStore.Columns * TileBuilder.TileSize;

    /// <summary>The largest height of a rectangle.</summary>
    public const int MaxHeight = SmallGlyphs.MaxHeight;

    private static ReadOnlySpan<byte> Heights => [8, 16, 24, 32, 48, 64, MaxHeight];

    // The last row of each height, which has some place left.
    private OpenShelves _open;

    /// <summary>Gets how many rows of pixels are in use, from the end of the atlas.</summary>
    public int Height { get; private set; }

    /// <summary>Gets how many pixels are still free in these rows.</summary>
    public int FreeArea { get; private set; }

    /// <summary>Finds a place.</summary>
    /// <param name="width">The width of the rectangle, at most <see cref="Width"/>.</param>
    /// <param name="height">Its height, at most <see cref="MaxHeight"/>.</param>
    /// <param name="maxHeight">How many rows of pixels can be in use.</param>
    /// <param name="x">Its left side.</param>
    /// <param name="bottom">How far its upper side is from the end of the atlas.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryAdd(int width, int height, int maxHeight, out int x, out int bottom)
    {
        var index = 0;
        while (Heights[index] < height)
        {
            index++;
        }
        height = Heights[index];
        ref var shelf = ref _open[index];
        if (shelf.Bottom == 0 || width > Width - shelf.X)
        {
            if (height > maxHeight - Height)
            {
                (x, bottom) = (0, 0);
                return false;
            }
            FreeArea += (shelf.Bottom == 0 ? Width : shelf.X) * height; // What is left of the last row is lost
            Height += height;
            shelf = (0, Height);
        }
        (x, bottom) = shelf;
        shelf.X += width;
        FreeArea -= width * height;
        return true;
    }

    /// <summary>Gets how much place a rectangle takes: its width times the height of its row.</summary>
    public static int GetArea(int width, int height)
    {
        foreach (var rowHeight in Heights)
        {
            if (height <= rowHeight)
            {
                return width * rowHeight;
            }
        }
        return 0;
    }

    [InlineArray(7)]
    private struct OpenShelves
    {
        private (int X, int Bottom) _first;
    }
}
