// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The limits that a frame has reached. A frame below them does not pay for this: all of it is in branches that it never takes, or at the end.
internal sealed partial class FrameBuilder
{
    // Each build begins with none. So nobody hears of a failure if the frame was built again without it.
    private RenderLimitKinds _omittedBy;
    private RenderLimitKinds _reducedBy;

    /// <summary>Gets what the frame lacks, when it is drawn.</summary>
    public RenderResult GetResult() => new()
    {
        OmittedBy = _omittedBy | Layers.OmittedBy,
        ReducedBy = _reducedBy | (_cache.HasTooManyDashes() ? RenderLimitKinds.Paths : RenderLimitKinds.None) | (HasReducedImages() ? RenderLimitKinds.ImageSize : RenderLimitKinds.None)
            | (_images.HasFailedLevels ? RenderLimitKinds.Memory : RenderLimitKinds.None),
    };

    private void AddLimit(RenderLimitKinds kind) => _omittedBy |= kind;

    // For a shape without instances. If its edges had no place, whoever made its tiles has said so.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLimitOf(in CachedTiles tiles)
    {
        if (tiles.HasTooManyLines)
        {
            AddLimit(RenderLimitKinds.Paths);
        }
        else if (tiles.SolidCount + tiles.TileCount > 0)
        {
            AddLimit(RenderLimitKinds.Shapes);
        }
    }

    // Whether an image is drawn larger than its smaller copy. In its own size or below, it needs no more pixels than this copy has. An image with one row
    // only has fewer columns, and one that is stretched can need them alone, so each side counts for itself.
    private bool HasReducedImages()
    {
        if (!_images.HasReducedImages)
        {
            return false;
        }
        foreach (ref readonly var use in Images.Uses)
        {
            for (var i = 0; i < use.PaintCount && use.Page is ImagePage { IsReduced: true } page; i++)
            {
                var matrix = AsImage(ref Paints.Paints[use.Paint + i]).Matrix;
                if (matrix != default && // One of nine parts can be empty
                    ((page.Size.Width < page.ReducedFrom.Width && IsEnlarged(matrix.X, matrix.Z)) || (page.Size.Height < page.ReducedFrom.Height && IsEnlarged(matrix.Y, matrix.W))))
                {
                    return true;
                }
            }
        }
        return false;

        // How far one goes in the columns, or in the rows, with a step to the next pixel.
        static bool IsEnlarged(float x, float y) => new Vector2(x, y).Length() < 1 - 1e-6;
    }
}
