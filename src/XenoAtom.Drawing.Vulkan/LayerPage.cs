// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A texture of a frame in which layers have their places. None of them reads another one, as <see cref="LayerPlan"/> says.</summary>
internal sealed class LayerPage : TexturePage
{
    // A frame can have millions of layers, so not every one looks at all rows.
    private const int MaxOpenShelves = 16;

    // Rows of layers with a similar height, from the top to the bottom.
    private UnsafeList<Shelf> _shelves = new();

    /// <summary>Gets its number in the frame.</summary>
    public int Index { get; init; }

    /// <summary>Gets the pixels that are in use, from the upper left corner on.</summary>
    public Size32 Size { get; private set; }

    /// <summary>Gets the number of its results, or 0 for a page of other layers.</summary>
    public int Number { get; private set; }

    /// <summary>Gets how the colors in it are mixed. All of its layers have the same.</summary>
    public ColorMixing Mixing { get; private set; }

    /// <summary>The page before this one for layers that are as deep, or for results with the same number, or null.</summary>
    public LayerPage? Previous;

    /// <summary>Whether the page has a depth target for opaque shapes.</summary>
    public bool HasDepth { get; private set; }

    /// <summary>
    /// Whether a filter reads it between its pixels. Then its texture has a length that <see cref="LayerTargets.GetExactLength"/> gives, so that a layer
    /// has the same colors wherever it is in the page.
    /// </summary>
    public bool HasFilter;

    /// <summary>The first pass that draws into it, or -1 for none.</summary>
    public int FirstPass;

    /// <summary>The last pass that needs it. Then its texture is free for another page.</summary>
    public int LastPass;

    /// <summary>The next one of <see cref="LayerPass.LastPages"/>.</summary>
    public LayerPage? NextLastPage;

    /// <summary>The texture, or null if there is no memory for it. Then nothing of its layers is drawn.</summary>
    public WorkingTarget? Target;

    /// <inheritdoc />
    public override BindableResource Resource => Target!.Texture;

    /// <summary>Starts with an empty page.</summary>
    /// <param name="previous">The page before it, or null.</param>
    /// <param name="number">The number of its results, or 0 for other layers.</param>
    /// <param name="mixing">How the colors in it are mixed.</param>
    /// <param name="hasDepth">Whether the page has a depth target for opaque shapes.</param>
    public void Clear(LayerPage? previous, int number, ColorMixing mixing, bool hasDepth)
    {
        _shelves.Clear();
        Size = default;
        (Previous, Number, Mixing, HasDepth) = (previous, number, mixing, hasDepth);
        HasFilter = false;
        (FirstPass, LastPass) = (-1, -1);
    }

    /// <summary>Finds a place for a layer.</summary>
    /// <param name="size">The size of the layer.</param>
    /// <param name="maxSize">The size that the page can have. The first layer can be larger.</param>
    /// <param name="place">The upper left corner of the place.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryAdd(Size32 size, Size32 maxSize, out Point32 place)
    {
        // The row with the least waste. If more than half of it would be lost, a new one is better.
        var best = -1;
        for (var i = _shelves.Count - 1; i >= Math.Max(_shelves.Count - MaxOpenShelves, 0); i--)
        {
            ref readonly var shelf = ref _shelves.UnsafeGetRefAt(i);
            if (size.Height <= shelf.Height && size.Width <= maxSize.Width - shelf.Right && (best < 0 || shelf.Height < _shelves[best].Height))
            {
                best = i;
            }
        }
        var hasPlaceBelow = _shelves.Count == 0 || size.Height <= maxSize.Height - Size.Height;
        if (hasPlaceBelow && (best < 0 || size.Height * 2L < _shelves[best].Height))
        {
            best = _shelves.Count;
            _shelves.Add(new() { Top = Size.Height, Height = size.Height });
        }
        if (best < 0)
        {
            place = default;
            return false;
        }

        ref var row = ref _shelves.UnsafeGetRefAt(best);
        place = new(row.Right, row.Top);
        row.Right += size.Width;
        Size = new(Math.Max(Size.Width, row.Right), Math.Max(Size.Height, row.Top + row.Height));
        return true;
    }

    private struct Shelf
    {
        public int Top;
        public int Height;
        public int Right;
    }
}
