// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
        ReducedBy = _reducedBy | (_cache.HasTooManyDashes() ? RenderLimitKinds.Paths : RenderLimitKinds.None)
            | (_images.HasFailedLevels || _images.FailedWindows > 0 ? RenderLimitKinds.Memory : RenderLimitKinds.None),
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
}
