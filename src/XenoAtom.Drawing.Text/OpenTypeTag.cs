// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Text;

/// <summary>The name of an axis or of a feature in an OpenType font: four characters, such as <c>wght</c> or <c>liga</c>.</summary>
[DebuggerDisplay("{ToString(),nq}")]
public readonly struct OpenTypeTag : IEquatable<OpenTypeTag>
{
    internal OpenTypeTag(uint value) => Value = value;

    /// <summary>Creates a tag.</summary>
    /// <param name="text">One to four printable characters of ASCII. A shorter text is filled with spaces. Upper and lower case differ.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, longer than four characters, or has other characters.</exception>
    public OpenTypeTag(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!TryParse(text, out this))
        {
            throw new ArgumentException($"'{text}' is not a tag of OpenType: it needs one to four printable characters of ASCII.", nameof(text));
        }
    }

    /// <summary>Gets the tag as OpenType stores it: the first character is the highest byte.</summary>
    public uint Value { get; }

    /// <summary>Reads a tag from a span of characters.</summary>
    /// <param name="text">One to four printable characters of ASCII. A shorter text is filled with spaces. Upper and lower case differ.</param>
    /// <returns>The tag.</returns>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, longer than four characters, or has other characters.</exception>
    public static OpenTypeTag Parse(ReadOnlySpan<char> text)
    {
        if (!TryParse(text, out var tag))
        {
            throw new ArgumentException($"'{text}' is not a tag of OpenType: it needs one to four printable characters of ASCII.", nameof(text));
        }
        return tag;
    }

    /// <summary>Reads a tag.</summary>
    /// <param name="text">One to four printable characters of ASCII. A shorter text is filled with spaces.</param>
    /// <param name="tag">The tag, or the default value when the text is none.</param>
    /// <returns><see langword="true"/> if <paramref name="text"/> is a tag.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out OpenTypeTag tag)
    {
        tag = default;
        if (text.IsEmpty || text.Length > 4 || text.ContainsAnyExceptInRange(' ', '~'))
        {
            return false;
        }

        var value = 0U;
        for (var i = 0; i < 4; i++)
        {
            value = value << 8 | (i < text.Length ? text[i] : ' ');
        }
        tag = new OpenTypeTag(value);
        return true;
    }

    /// <inheritdoc />
    public bool Equals(OpenTypeTag other) => Value == other.Value;

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is OpenTypeTag other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Value.GetHashCode();

    /// <summary>Compares two tags.</summary>
    public static bool operator ==(OpenTypeTag left, OpenTypeTag right) => left.Equals(right);

    /// <summary>Compares two tags.</summary>
    public static bool operator !=(OpenTypeTag left, OpenTypeTag right) => !left.Equals(right);

    /// <summary>Returns the four characters, with the spaces at the end of a shorter tag.</summary>
    public override string ToString() => string.Create(4, Value, static (text, value) =>
    {
        for (var i = 0; i < 4; i++)
        {
            text[i] = (char)(byte)(value >> 24 - 8 * i);
        }
    });
}
