// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>How a renderer draws a picture. The default value is a good choice. All renderers have the same options.</summary>
public readonly struct RenderOptions : IEquatable<RenderOptions>
{
    private readonly bool _hasTransform;
    private readonly Matrix3x2F64 _transform;
    private readonly double? _textWeightCorrection;
    private readonly bool _isSmallTextExact;

    /// <summary>
    /// Gets the matrix from the space of the picture to the pixels of the target, such as the scale of the screen. By default, a unit is a
    /// pixel, and the origin is in the upper left corner. A matrix with an infinite number or <c>NaN</c> draws nothing.
    /// </summary>
    public Matrix3x2F64 Transform
    {
        get => _hasTransform ? _transform : Matrix3x2F64.Identity;
        init
        {
            _transform = value;
            _hasTransform = true;
        }
    }

    /// <summary>
    /// Gets the color that replaces what is in the target, below the picture. It can be transparent, for a window or an image with transparency.
    /// By default, it is <c>null</c>: the picture is drawn over what is there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the fastest way to fill a target. The transparent parts of the picture are mixed with the background as <see cref="BlendSpace"/>
    /// says, in each format. A <see cref="BlendMode"/> does not see this background.
    /// </para>
    /// <para>
    /// The color replaces all pixels, also if the picture draws nothing. In a target without an alpha, a transparent color is over black. If one of its
    /// numbers is infinite or <c>NaN</c>, it is transparent.
    /// </para>
    /// </remarks>
    public Color? Background
    {
        get;
        init => field = value is not { } color ? null : color.IsFinite ? color.WithAlpha(Math.Clamp(color.A, 0, 1)) : default(Color);
    }

    /// <summary>
    /// Gets the pixels of the target that are drawn: those that differ from the last frame. By default, it is
    /// <see cref="PixelArea.Everything"/>. A smaller area needs a <see cref="Background"/>, and the target must still have an earlier frame.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pixels in the area get the same colors as in a complete frame with the same picture and the same options. All others keep what they
    /// have, and with <see cref="PixelArea.Empty"/>, these are all. What is outside of the target does not count. If the <see cref="RenderResult"/> says that
    /// a limit was reached, an area can lack other shapes than the complete frame, because it has fewer of them.
    /// </para>
    /// <para>
    /// A new bitmap is transparent outside of the area, and needs no <see cref="Background"/> for it. <see cref="Picture.ToBitmap(Size32, in RenderOptions)"/>
    /// creates one.
    /// </para>
    /// <para>
    /// The picture must be the one of the whole target, not only what is new. <see cref="RedrawHistory"/> finds the area, also for a window with
    /// several images. If something is missing in it, the old pixels stay there.
    /// </para>
    /// </remarks>
    public PixelArea Area { get; init; }

    /// <summary>
    /// Gets the history whose contents an <see cref="ImageSlot"/> shows: the ones that its last <c>Update</c> has read. By default, it is <c>null</c>, and the
    /// renderer reads the slots itself. It does not set the <see cref="Area"/>.
    /// </summary>
    /// <remarks>
    /// Set it if another thread can call <see cref="ImageSlot.SetContent(ImageSource?)"/> between <c>Update</c> and the renderer. Without it, the area then shows
    /// the new content, and what is around the area still the old one, until the next frame. If the last <c>Update</c> had another picture or recorder, this
    /// has no effect. The renderer must not use it at the same time as another thread.
    /// </remarks>
    public RedrawHistory? History { get; init; }

    /// <summary>Gets whether blend modes and backdrops in the picture see the old target pixels. By default, they do not.</summary>
    /// <remarks>
    /// Each recording adds to what is there. A layer still starts transparent. Give an existing target, no <see cref="Background"/>
    /// or <see cref="History"/>, leave <see cref="Area"/> at <see cref="PixelArea.Everything"/>, and leave <see cref="Output"/> at <c>default</c>.
    /// A <see cref="RedrawHistory"/> compares whole frames and cannot be used with this option. With Vulkan the target must also be readable and mix in the given
    /// <see cref="BlendSpace"/> without a conversion. Text has gray edges whatever the <see cref="SubpixelOrder"/>.
    /// On an opaque target, each draw outside a layer leaves its result over black, with an alpha of one.
    /// </remarks>
    public bool ContinuesTarget { get; init; }

    /// <summary>Gets what is mixed where a color is transparent. By default, it is linear light.</summary>
    public BlendSpace BlendSpace { get; init; }

    /// <summary>
    /// Gets how colors are converted for the display in the last step: primaries, transfer curve, normal white level and display headroom.
    /// By default, the target format decides, with no extra pass.
    /// </summary>
    public OutputColor Output { get; init; }

    /// <summary>
    /// Gets how much the weight of glyphs is corrected where linear light is mixed, from 0 for not at all to 1, the default. Without it, dark text
    /// is thinner than with <see cref="BlendSpace.EncodedSrgb"/>, which most programs use, and bright text is bolder. With 1, black text on white
    /// and white text on black have the same weight there. Paths have no correction, also when their shape is that of a text.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 1.</exception>
    public double TextWeightCorrection
    {
        get => _textWeightCorrection ?? 1;
        init
        {
            if (!(value is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The correction must be from 0 to 1.");
            }
            _textWeightCorrection = value;
        }
    }

    /// <summary>
    /// Gets whether small text gets sharp edges at the top of its letters. This is the default. The heights of x and H are moved to whole pixels,
    /// by 0.6 pixels at most, and what is between them with them. The widths and the places of the letters stay as they are.
    /// </summary>
    /// <remarks>
    /// This is for upright text of 4 to 20 pixels: from 8 to 14 pixels, the heights are whole, and toward both ends the change gets smaller.
    /// Glyphs that do not have the height of an x or an H do not change, such as Chinese or Arabic ones, nor do the glyphs of a
    /// <see cref="GlyphSource"/> that does not know these heights.
    /// </remarks>
    public bool IsSmallTextFitted
    {
        get => !_isSmallTextExact;
        init => _isSmallTextExact = !value;
    }

    /// <summary>
    /// Gets the order of the colors in a pixel of the screen, for text that is sharper on it. By default, and for a value that does not exist, it
    /// is <see cref="SubpixelOrder.None"/>, and text is gray at its edges.
    /// </summary>
    /// <remarks>
    /// Only choose an order if everything below the text is opaque, and if the pixels of the target are the ones of the screen: not for an image
    /// that is drawn again at another size or place. The renderer cannot see this. Text is still gray if its baseline is not horizontal, if it
    /// is slanted or larger than 64 pixels, or if it is in a layer. Where a path clip cuts a glyph, Vulkan draws the whole glyph in gray. The CPU
    /// keeps the colors in cells that the clip leaves whole. The documentation of Vulkan lists other cases in which text is gray.
    /// With <see cref="ContinuesTarget"/> text is always gray so that a later blend mode cannot change its edges.
    /// </remarks>
    public SubpixelOrder SubpixelOrder
    {
        get;
        init => field = value is SubpixelOrder.Rgb or SubpixelOrder.Bgr ? value : SubpixelOrder.None;
    }

    /// <summary>
    /// Gets whether the colors are only rounded once, at the end of the picture. By default, the renderer for Vulkan blends directly into a target
    /// with 8 bits if it can, and this rounds after each draw. It can be seen when many shapes that are almost transparent lie on top of each
    /// other. The precise way goes through a target with 16-bit floats, which takes 12 bytes more for each pixel, and more time.
    /// </summary>
    public bool IsPrecise { get; init; }

    /// <summary>
    /// Gets how blurs balance speed against exactness when a layer, backdrop, or filter does not specify one. By default, and for a value that does not
    /// exist, it is <see cref="BlurQuality.Exact"/>.
    /// </summary>
    public BlurQuality BlurQuality
    {
        get;
        init => field = value.Normalize();
    }

    /// <inheritdoc />
    public bool Equals(RenderOptions other) => Transform.Equals(other.Transform) && Area == other.Area && History == other.History && HasSameColors(other) && Output.Equals(other.Output);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is RenderOptions other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Transform);
        hash.Add(Background);
        hash.Add(Area);
        hash.Add(History);
        hash.Add((int)BlendSpace);
        hash.Add(Output);
        hash.Add(TextWeightCorrection);
        hash.Add(_isSmallTextExact);
        hash.Add((int)SubpixelOrder);
        hash.Add(IsPrecise);
        hash.Add((int)BlurQuality);
        hash.Add(ContinuesTarget);
        return hash.ToHashCode();
    }

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if all their values are equal.</returns>
    public static bool operator ==(in RenderOptions left, in RenderOptions right) => left.Equals(right);

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in RenderOptions left, in RenderOptions right) => !left.Equals(right);

    /// <summary>
    /// Gets whether a picture looks the same with other options. The area and the history do not count: a pixel looks the same with them. A matrix with
    /// <c>NaN</c> never looks the same, not even as itself.
    /// </summary>
    internal bool HasSameLook(in RenderOptions other) => Transform == other.Transform && HasSameColors(other) && Output.HasSameLook(other.Output);

    /// <summary>Gets what the slots of a picture show if the <see cref="History"/> has read them, or null.</summary>
    /// <param name="source">The picture or the recorder that is drawn.</param>
    internal FrameSlots? GetSlots(object source) => History?.GetSlots(source);

    /// <summary>A continuation says nothing about the next whole frame, even when it fills its target.</summary>
    internal FrameExtent GetExtent(in PixelArea area, Size32 size, bool drawsAll = false)
        => ContinuesTarget ? FrameExtent.Small : drawsAll ? FrameExtent.Complete : FrameClock.GetExtent(area, size);

    /// <summary>Gets the order for this recording. A mode later in a continuation must not change earlier glyphs.</summary>
    internal SubpixelOrder TextOrder => ContinuesTarget ? SubpixelOrder.None : SubpixelOrder;

    /// <summary>Checks the options for a renderer that has an existing target.</summary>
    internal void CheckTarget()
    {
        Output.Validate("options");
        if (Output.Curve is OutputCurve.Pq or OutputCurve.Hlg && Background is null)
        {
            throw new ArgumentException("PQ and HLG output require RenderOptions.Background.", "options");
        }
        if (ContinuesTarget && (Background is not null || !Area.IsEverything || History is not null || !Output.IsDefault))
        {
            throw new ArgumentException("ContinuesTarget needs a whole target without a background, history, or output conversion.", "options");
        }
        if (!Area.IsEverything && Background is null)
        {
            throw new ArgumentException("RenderOptions.Area needs a Background. Without it, the picture would be drawn over its own old pixels.", "options");
        }
    }

    /// <summary>Checks the options for a whole frame or a new bitmap.</summary>
    internal void CheckFrame()
    {
        Output.Validate("options");
        if (ContinuesTarget)
        {
            throw new ArgumentException("ContinuesTarget needs an existing target and cannot be used with a redraw history.", "options");
        }
    }

    /// <summary>Checks the options for drawing into a new sRGB bitmap.</summary>
    internal void CheckNewSrgbBitmap()
    {
        CheckFrame();
        if (!Output.IsDefault && (Output.Primaries is not (ColorPrimaries.Automatic or ColorPrimaries.Srgb) || Output.Curve is not (OutputCurve.Automatic or OutputCurve.Srgb)))
        {
            throw new ArgumentException("A new bitmap has Rgba8Srgb pixels and only accepts sRGB output.", "options");
        }
    }

    // Compares all but the transform, the area and the history.
    private bool HasSameColors(in RenderOptions other)
        => Nullable.Equals(Background, other.Background) && BlendSpace == other.BlendSpace && TextWeightCorrection.Equals(other.TextWeightCorrection)
           && _isSmallTextExact == other._isSmallTextExact && SubpixelOrder == other.SubpixelOrder && IsPrecise == other.IsPrecise && BlurQuality == other.BlurQuality && ContinuesTarget == other.ContinuesTarget;
}
