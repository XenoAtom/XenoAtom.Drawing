// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Writes and reads colors in the syntax of CSS, the same in every culture.</summary>
internal static class ColorText
{
    private const string LinearStart = "color(srgb-linear ";

    /// <summary>Writes <c>#rrggbb</c>, or <c>#rrggbbaa</c> if the color is not opaque.</summary>
    public static bool TryFormatHex(ColorRgba8 color, Span<char> destination, out int charsWritten, bool isUpper)
    {
        var length = color.A == 255 ? 7 : 9;
        if (destination.Length < length)
        {
            charsWritten = 0;
            return false;
        }

        destination[0] = '#';
        ReadOnlySpan<byte> values = [color.R, color.G, color.B, color.A];
        for (var i = 1; i < length; i++)
        {
            var value = values[(i - 1) / 2];
            var digit = (i & 1) == 0 ? value & 15 : value >> 4;
            destination[i] = (char)(digit + (digit < 10 ? '0' : isUpper ? 'A' - 10 : 'a' - 10));
        }
        charsWritten = length;
        return true;
    }

    /// <summary>Writes <c>color(srgb-linear 0.5 0.25 1)</c>, and an alpha such as <c>/ 0.5</c> if the color is not opaque.</summary>
    public static bool TryFormatLinear(Color color, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format)
    {
        charsWritten = 0;
        var writer = new Writer(destination, format);
        if (!writer.Append(LinearStart) || !writer.Append(color.R) || !writer.Append(" ") || !writer.Append(color.G) || !writer.Append(" ") || !writer.Append(color.B))
        {
            return false;
        }
        if (color.A != 1 && !(writer.Append(" / ") && writer.Append(color.A)))
        {
            return false;
        }
        if (!writer.Append(")"))
        {
            return false;
        }
        charsWritten = writer.Position;
        return true;
    }

    /// <summary>Reads <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, or a name of CSS.</summary>
    public static bool TryParse(ReadOnlySpan<char> text, out ColorRgba8 color)
    {
        color = default;
        text = text.Trim();
        return text is ['#', .. var digits] ? TryParseHex(digits, out color) : TryParseName(text, out color);
    }

    /// <summary>Reads what <see cref="TryFormatLinear"/> writes.</summary>
    public static bool TryParseLinear(ReadOnlySpan<char> text, out Color color)
    {
        color = default;
        text = text.Trim();
        if (!text.StartsWith(LinearStart, StringComparison.OrdinalIgnoreCase) || text[^1] != ')')
        {
            return false;
        }

        text = text[LinearStart.Length..^1];
        var alpha = 1f;
        var slash = text.IndexOf('/');
        if (slash >= 0)
        {
            if (!TryParseNumber(text[(slash + 1)..], out alpha))
            {
                return false;
            }
            text = text[..slash];
        }

        Span<float> values = stackalloc float[3];
        for (var i = 0; i < values.Length; i++)
        {
            text = text.TrimStart();
            var end = i < values.Length - 1 ? text.IndexOf(' ') : text.Length;
            if (end < 0 || !TryParseNumber(text[..end], out values[i]))
            {
                return false;
            }
            text = text[end..];
        }
        color = Color.FromLinear(values[0], values[1], values[2], alpha);
        return true;
    }

    private static bool TryParseNumber(ReadOnlySpan<char> text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool TryParseHex(ReadOnlySpan<char> digits, out ColorRgba8 color)
    {
        color = default;
        if (digits.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        var isShort = digits.Length <= 4;
        Span<byte> values = [0, 0, 0, 255];
        for (var i = 0; i < digits.Length; i++)
        {
            if (!char.IsAsciiHexDigit(digits[i]))
            {
                return false;
            }
            var digit = char.IsAsciiDigit(digits[i]) ? digits[i] - '0' : (digits[i] | 0x20) - 'a' + 10;
            if (isShort)
            {
                // #369 is #336699.
                values[i] = (byte)(digit * 17);
            }
            else
            {
                values[i / 2] = (byte)((i & 1) == 0 ? digit << 4 : values[i / 2] | digit);
            }
        }
        color = new(values[0], values[1], values[2], values[3]);
        return true;
    }

    private static bool TryParseName(ReadOnlySpan<char> text, out ColorRgba8 color)
    {
        color = default;
        Span<char> name = stackalloc char[ColorNames.MaxLength];
        if (text.IsEmpty || text.Length > name.Length)
        {
            return false;
        }

        name = name[..text.ToLowerInvariant(name)];
        if (ColorNames.TryGetRgb(name, out var rgb))
        {
            color = new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            return true;
        }
        return name is "transparent";
    }

    private ref struct Writer(Span<char> destination, ReadOnlySpan<char> format)
    {
        private readonly Span<char> _destination = destination;
        private readonly ReadOnlySpan<char> _format = format;

        public int Position { get; private set; }

        public bool Append(string text)
        {
            if (!text.TryCopyTo(_destination[Position..]))
            {
                return false;
            }
            Position += text.Length;
            return true;
        }

        public bool Append(float value)
        {
            if (!value.TryFormat(_destination[Position..], out var written, _format, CultureInfo.InvariantCulture))
            {
                return false;
            }
            Position += written;
            return true;
        }
    }
}
