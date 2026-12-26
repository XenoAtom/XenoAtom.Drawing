// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>The look of a piece of text. It is immutable: <c>style with { Color = Colors.Red }</c> makes another one.</summary>
public sealed record TextStyle
{
    /// <summary>Creates a style for black text.</summary>
    /// <param name="font">The font.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    public TextStyle(Font font)
        : this(font, Colors.Black)
    {
    }

    /// <summary>Creates a style.</summary>
    /// <param name="font">The font.</param>
    /// <param name="color">The color.</param>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    public TextStyle(Font font, Color color)
    {
        Font = font;
        Color = color;
    }

    /// <summary>Gets the font. Characters that it does not have come from another font of the same size and a similar style.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public Font Font
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    }

    /// <summary>Gets the color of the text and its lines.</summary>
    public Color Color { get; init; }

    /// <summary>Gets the language as a tag of BCP 47, such as <c>ja</c> or <c>zh-Hant</c>, or <see langword="null"/> if it is not known.</summary>
    /// <remarks>
    /// The same character can have another look in another language. That matters most for Chinese, Japanese and Korean. Without a language, a
    /// paragraph with Kana is Japanese, one with Hangul is Korean, and other Han characters get a font for simplified Chinese.
    /// </remarks>
    public string? Language { get; init; }

    /// <summary>Gets the space between two characters. It can be negative. Ligatures such as "fi" are off when it is not 0.</summary>
    /// <remarks>
    /// <para>
    /// A half of it is on each side of a character, so two characters with different values have the mean of both between them. There is none at
    /// the left and at the right end of a line, and none beside a tab.
    /// </para>
    /// <para>Scripts whose letters join, such as Arabic, get no space, because it would tear the words apart.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double LetterSpacing
    {
        get;
        init => field = ThrowIfNotFinite(value);
    }

    /// <summary>Gets the space that is added to each space between words. It can be negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number.</exception>
    public double WordSpacing
    {
        get;
        init => field = ThrowIfNotFinite(value);
    }

    /// <summary>Gets the lines that belong to the text.</summary>
    public TextDecorations Decorations { get; init; }

    private static double ThrowIfNotFinite(double value) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The space must be a finite number.");
}
