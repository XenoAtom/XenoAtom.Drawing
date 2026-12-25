// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How a <see cref="VulkanRenderer"/> draws a picture. The default value is a good choice.</summary>
public readonly struct RenderOptions
{
    private readonly bool _hasTransform;
    private readonly Matrix3x2F64 _transform;
    private readonly double _missingTextWeight;
    private readonly bool _isSmallTextExact;

    /// <summary>Gets the options without a change.</summary>
    public static RenderOptions Default => default;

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

    /// <summary>Gets what is mixed where a color is transparent. By default, it is linear light.</summary>
    public BlendSpace BlendSpace { get; init; }

    /// <summary>
    /// Gets how much the weight of glyphs is corrected where linear light is mixed, from 0 for not at all to 1, the default. Without it, dark text
    /// is thinner than with <see cref="BlendSpace.EncodedSrgb"/>, which most programs use, and bright text is bolder. With 1, black text on white
    /// and white text on black have the same weight there. Paths have no correction, also when their shape is that of a text.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 1.</exception>
    public double TextWeightCorrection
    {
        get => 1 - _missingTextWeight;
        init
        {
            if (!(value is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The correction must be from 0 to 1.");
            }
            _missingTextWeight = 1 - value;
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
    /// Only choose an order if everything below the text is opaque, and if the pixels of the framebuffer are the ones of the screen: not for a
    /// texture that is drawn again at another size or place. The renderer cannot see this. Text is still gray if its baseline is not horizontal,
    /// if it is slanted or larger than 64 pixels, or if the picture is first drawn into another target. A glyph without an image in the atlas or
    /// cut by a clip in the middle of a pixel is gray too. The device needs <c>GraphicsFeatures.DualSourceBlend</c> for subpixels.
    /// </remarks>
    public SubpixelOrder SubpixelOrder
    {
        get;
        init => field = value is SubpixelOrder.Rgb or SubpixelOrder.Bgr ? value : SubpixelOrder.None;
    }

    /// <summary>
    /// Gets whether the picture is first drawn into a target of the renderer with 16-bit floats, if the framebuffer has none, and converted
    /// once at its end. A target with 8 bits rounds after each draw, which can be seen when many shapes that are almost transparent lie on top
    /// of each other. This way is precise, but it takes 12 bytes more for each pixel, and more time. By default, the renderer only takes it if
    /// it has to.
    /// </summary>
    public bool IsPrecise { get; init; }
}
