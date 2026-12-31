// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>How a text becomes lines. It is immutable, and the default values give lines that end only where the text has a line break.</summary>
public sealed record TextLayoutOptions
{
    /// <summary>Gets the options with the default values.</summary>
    public static TextLayoutOptions Default { get; } = new();

    /// <summary>Gets the width for the lines. It is infinite by default.</summary>
    /// <remarks>With an infinite width, <see cref="Alignment"/> places the lines inside of the widest one.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a number.</exception>
    public double MaxWidth
    {
        get;
        init
        {
            if (!(value >= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The width must not be negative.");
            }
            field = value;
        }
    } = double.PositiveInfinity;

    /// <summary>Gets where the lines stand.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of its type.</exception>
    public TextAlignment Alignment
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)TextAlignment.Justify, nameof(value));
            field = value;
        }
    }

    /// <summary>Gets what happens to a line that is longer than <see cref="MaxWidth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of its type.</exception>
    public TextWrapping Wrapping
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)TextWrapping.NoWrap, nameof(value));
            field = value;
        }
    }

    /// <summary>Gets the direction of the paragraphs.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of its type.</exception>
    public TextDirection Direction
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)value, (uint)TextDirection.RightToLeft, nameof(value));
            field = value;
        }
    }

    /// <summary>
    /// Gets what knows the words of a script without spaces, such as Thai, for the ends of the lines and for <see cref="TextLayoutBase.GetWord"/>. Without it, a line
    /// can end between any two characters of such a script.
    /// </summary>
    /// <remarks>It gets the <see cref="TextStyle.Language"/> of the text. The package <c>XenoAtom.Drawing.Text.Words</c> has one for Thai, Lao, Khmer and Burmese.</remarks>
    public IWordSegmenter? Segmenter { get; init; }

    /// <summary>Gets the distance from one line to the next one, or 0 for the distance that the fonts of each line ask for.</summary>
    /// <remarks>
    /// With a distance, all lines have the same height, also those with characters from other fonts. Only an inline box can make a line higher.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public double LineHeight
    {
        get;
        init => field = ThrowIfNotALength(value);
    }

    /// <summary>Gets the distance between two tab stops, or 0 for eight spaces of the first font.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or not a finite number.</exception>
    public double TabWidth
    {
        get;
        init => field = ThrowIfNotALength(value);
    }

    /// <summary>Gets the highest number of lines. The text after them is not shown.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxLines
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = int.MaxValue;

    /// <summary>
    /// Gets the text at the end of a line that does not show all of its text, such as <c>…</c>, or <see langword="null"/> for none. It stands
    /// in the last line when <see cref="MaxLines"/> hides text, and in each line that would be wider than <see cref="MaxWidth"/>.
    /// </summary>
    public string? Ellipsis { get; init; }

    /// <summary>
    /// Gets whether the glyphs of the runs have their text: <see cref="GlyphRun.Text"/> and <see cref="GlyphRun.Clusters"/>. Only a target that
    /// keeps the text needs it, such as a file in which somebody can search. A screen does not.
    /// </summary>
    public bool IncludeTextInGlyphs { get; init; }

    private static double ThrowIfNotALength(double value) =>
        value >= 0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The distance must be a finite number and not negative.");
}
