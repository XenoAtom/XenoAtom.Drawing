// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the pixels of a <see cref="PictureImage"/> show that a renderer keeps.</summary>
/// <param name="drawsFallbacks">See <see cref="PictureComparer.DrawsFallbacks"/>.</param>
internal sealed class PictureImageState(bool drawsFallbacks)
{
    private PictureComparer? _comparer;
    private Look _look;
    private long _turn;

    /// <summary>Gets whether there are pixels, and the last call of <see cref="Update"/> has found no reason to draw them again.</summary>
    public bool HasPixels { get; private set; }

    /// <summary>Gets what is missing in the pixels, or why there are none.</summary>
    public RenderResult Result { get; private set; }

    /// <summary>Compares the picture with the pixels, once in each frame that needs them.</summary>
    /// <param name="image">The image.</param>
    /// <param name="size">The size with which it is drawn.</param>
    /// <param name="options">The options of the frame.</param>
    /// <param name="slots">The table of the frame.</param>
    /// <param name="turn">The turn of the thread, see <see cref="IPictureImagePixels.HasPixels"/>.</param>
    /// <param name="canBeKept">Whether the pixels are the right ones as long as there is no change. If not, there are none in this frame yet.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    public void Update(PictureImage image, Size32 size, in RenderOptions options, FrameSlots slots, long turn, bool canBeKept, double? headroom = null)
    {
        var info = slots.GetInfo(image);
        var look = new Look(info.FollowsFrame ? options.BlendSpace : null, options.TextWeightCorrection, options.IsSmallTextFitted, info.DependsOnHeadroom ? headroom : null);
        var isSame = HasPixels && canBeKept && _look == look && !CanLackLess(turn);
        (_look, _turn) = (look, turn);
        HasPixels = false; // If an exception ends the comparison, nobody knows what has changed
        if (canBeKept && image.Picture.HasLiveImages)
        {
            // Also without pixels: from now on, it knows what the ones have that are drawn next.
            var content = image.Picture.Content;
            _comparer ??= new() { DrawsFallbacks = drawsFallbacks };
            var changes = _comparer.Compare(content, content, image.GetMatrix(size), slots);
            isSame &= changes.Intersect(new Rect32(Point32.Zero, size)).IsEmpty;
        }
        HasPixels = isSame;
    }

    /// <summary>Says that the pixels are drawn, as the last call of <see cref="Update"/> wanted them.</summary>
    /// <param name="result">What is missing in them.</param>
    /// <param name="isReduced">Whether there are fewer than the image has.</param>
    public void SetDrawn(RenderResult result, bool isReduced)
        => (HasPixels, Result) = (true, isReduced ? result with { ReducedBy = result.ReducedBy | RenderLimitKinds.ImageSize } : result);

    /// <summary>Says that there are no pixels.</summary>
    /// <param name="reason">Why.</param>
    public void LeaveOut(RenderLimitKinds reason) => (HasPixels, Result) = (false, new() { OmittedBy = reason });

    /// <summary>Gets the options for the picture, which is a frame of its own.</summary>
    /// <param name="image">The image, or one of several that are drawn together.</param>
    /// <param name="options">The options of the frame that shows the image.</param>
    /// <param name="transform">Moves the picture to pixels.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    public static RenderOptions GetOptions(PictureImage image, in RenderOptions options, in Matrix3x2F64 transform, double? headroom = null) => new()
    {
        Transform = transform,
        Background = default(Color),
        BlendSpace = image.BlendSpace ?? options.BlendSpace,
        TextWeightCorrection = options.TextWeightCorrection,
        IsSmallTextFitted = options.IsSmallTextFitted,
        Output = headroom is { } h ? new OutputColor { Headroom = h } : default,
    };

    // There can be more memory now, and another thread can have more stack for what is deep. If it had its turn in between, it can also have drawn an image in
    // this one again.
    private bool CanLackLess(long turn) => ((Result.OmittedBy | Result.ReducedBy) & RenderLimitKinds.Memory) != 0 || ((Result.OmittedBy & RenderLimitKinds.Nesting) != 0 && _turn != turn);

    // All options of the frame that change the pixels.
    private readonly record struct Look(BlendSpace? BlendSpace, double TextWeightCorrection, bool IsSmallTextFitted, double? Headroom);
}
