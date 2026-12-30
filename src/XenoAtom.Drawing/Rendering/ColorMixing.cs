// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How the colors of a frame, or of a layer in it, are mixed.</summary>
/// <param name="BlendSpace">What they mix. It is a space that exists.</param>
/// <param name="IsClipped">Whether there are only numbers from 0 to 1, because the target of the frame has no others.</param>
internal readonly record struct ColorMixing(BlendSpace BlendSpace, bool IsClipped)
{
    /// <summary>
    /// Gets the way of a layer with some space in it. If the layer has other primaries, it keeps the colors that the target does not have in these numbers, and
    /// they are cut at the end.
    /// </summary>
    public ColorMixing GetInLayer(BlendSpace space) => space == BlendSpace ? this : new(space, IsClipped && space.IsDisplayP3() == BlendSpace.IsDisplayP3());

    /// <summary>Gets the way of a layer, which can have a space of its own.</summary>
    public ColorMixing GetInLayer(in PictureLayerStyle style) => style.HasSpaceOf(BlendSpace) ? this : GetInLayer(style.BlendSpace!.Value);

    /// <summary>Gets the steps from the numbers of such a layer to these ones.</summary>
    /// <param name="space">The space of the layer.</param>
    public GpuFilterColors GetConversionFrom(BlendSpace space)
    {
        if (space == BlendSpace)
        {
            return GpuFilterColors.None;
        }
        var steps = space switch
        {
            BlendSpace.EncodedSrgb => GpuFilterColors.DecodeSrgb,
            BlendSpace.EncodedDisplayP3 => GpuFilterColors.DecodeDisplayP3,
            _ => GpuFilterColors.None,
        };
        steps |= BlendSpace switch
        {
            BlendSpace.EncodedSrgb => GpuFilterColors.EncodeSrgb,
            BlendSpace.EncodedDisplayP3 => GpuFilterColors.EncodeDisplayP3,
            _ => GpuFilterColors.None,
        };
        return IsClipped && space.IsDisplayP3() != BlendSpace.IsDisplayP3() ? steps | GpuFilterColors.Cut : steps;
    }
}
