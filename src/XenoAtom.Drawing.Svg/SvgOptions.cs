// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>What an SVG file cannot say itself, and how much it may cost. The same options can serve many threads.</summary>
public sealed class SvgOptions
{
    /// <summary>Gets the options of the methods that take none.</summary>
    public static SvgOptions Default { get; } = new();

    /// <summary>Gets the fonts for the texts of the file. A file only has the names of its fonts.</summary>
    /// <value>
    /// The default is <see cref="FontCollection.System"/>, so a text can look different on another computer. Nothing is read from it before there is a text.
    /// </value>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public FontCollection Fonts
    {
        get => field ?? FontCollection.System;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    }

    /// <summary>Gets the color that <c>currentColor</c> means outside of an element with a <c>color</c>. Icons use it to take the color of the text beside them.</summary>
    /// <value>The default is <see cref="Colors.Black"/>.</value>
    public Color CurrentColor { get; init; } = Colors.Black;

    /// <summary>Gets a function that gives an image which is not in the file.</summary>
    /// <value>
    /// The function gets the link as it stands in the file, and returns <see langword="null"/> for no image. It is called once for each element with such a link. The
    /// default is <see langword="null"/>: the reader never opens another file or an address itself, and leaves such an image out.
    /// </value>
    /// <remarks>
    /// The link comes from the file. So for a file that you do not trust, do not open each path or address that it names. For an image that is not there yet,
    /// return an <see cref="ImageSlot"/>.
    /// </remarks>
    public Func<string, ImageSource?>? LoadImage { get; init; }

    /// <summary>Gets how many pixels a pattern has for a unit of the picture.</summary>
    /// <value>The default is 2, which is sharp up to a scale of 200 %.</value>
    /// <remarks>
    /// Only the tiles of a pattern that repeats are pixels, and those of a larger scale look soft. All else is sharp at any scale. If you know the largest scale at which
    /// the picture is shown, with the one of the screen, take it. The memory of the tiles grows with its square.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive, or not finite.</exception>
    public double PatternScale
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(value), false, nameof(value));
            field = value;
        }
    } = 2;

    /// <summary>Gets the largest number of bytes of a file or a stream, or of characters of a text.</summary>
    /// <value>The default is 32 MiB.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public int MaxLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 32 << 20;

    /// <summary>Gets the largest number of elements.</summary>
    /// <value>The default is 250,000. This bounds the time to about a second, and the memory to some hundred megabytes.</value>
    /// <remarks>
    /// An element counts each time it is drawn, so one <c>use</c> counts as all that it repeats. Work that takes longer than an element does counts as several ones,
    /// such as long texts and style sheets with many rules.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public int MaxElements
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 250_000;

    /// <summary>Gets the largest number of bytes for the pixels of all images that are in the file. An image for which there is no room is left out.</summary>
    /// <value>The default is 256 MiB.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public long MaxImageBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 256L << 20;

    /// <summary>Gets the size of a text without one, which CSS calls <c>medium</c>. The one of browsers is 16. resvg has 12, for its pictures.</summary>
    internal double MediumFontSize { get; init; } = 16;
}
