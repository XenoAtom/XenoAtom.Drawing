// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How many bytes a renderer can keep between frames in each cache.</summary>
/// <remarks>
/// Each property defaults to <see langword="null"/>, which keeps the renderer's usual limits and aging rules.
/// Zero keeps nothing. A frame can use more while it draws. The budgets never change
/// the pixels of a complete frame at full quality, whose <see cref="RenderResult"/> is <see langword="default"/>.
/// They exclude frame lists, worker buffers, minimum GPU buffers, resources of the caller and memory
/// still in use by recorded commands.
/// </remarks>
public readonly record struct CacheBudgets
{
    /// <summary>Gets the budget in bytes for copies of images, including picture images and smaller levels.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The budget is negative.</exception>
    public long? Images { get; init => field = Check(value, nameof(Images)); }

    /// <summary>Gets the budget in bytes for edges, tiles, glyphs and lists of cells.</summary>
    /// <remarks>
    /// A frame missing clips because of <see cref="RenderLimitKinds.Shapes"/> can get further next time if the GPU
    /// keeps the grids it made. With too little room, every frame can omit the same clips. Increase this budget or
    /// draw fewer clips instead of retrying until the frame is complete.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The budget is negative.</exception>
    public long? Shapes { get; init => field = Check(value, nameof(Shapes)); }

    /// <summary>Gets the budget in bytes for spare targets of layers, filters, planes and conversions.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The budget is negative.</exception>
    public long? Layers { get; init => field = Check(value, nameof(Layers)); }

    private static long? Check(long? value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value.GetValueOrDefault(), name);
        return value;
    }
}
