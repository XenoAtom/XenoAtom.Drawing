// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// Writes and reads the numbers of a value, such as <c>1.5, 2</c>. The text is the same in every culture, because a decimal comma could
/// not be told from the comma between two numbers.
/// </summary>
internal static class ValueText
{
    private const string Separator = ", ";

    public static string Format<T>(ReadOnlySpan<T> values, string? format) where T : unmanaged, ISpanFormattable
    {
        Span<char> buffer = stackalloc char[256];
        if (TryFormat(values, buffer, out var charsWritten, format))
        {
            return new string(buffer[..charsWritten]);
        }

        // Long numbers, such as 1E+300 with the format F2.
        var parts = new string[values.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = values[i].ToString(format, CultureInfo.InvariantCulture);
        }
        return string.Join(Separator, parts);
    }

    public static bool TryFormat<T>(ReadOnlySpan<T> values, Span<char> destination, out int charsWritten, ReadOnlySpan<char> format) where T : unmanaged, ISpanFormattable
    {
        charsWritten = 0;
        var position = 0;
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0)
            {
                if (!Separator.TryCopyTo(destination[position..]))
                {
                    return false;
                }
                position += Separator.Length;
            }

            if (!values[i].TryFormat(destination[position..], out var written, format, CultureInfo.InvariantCulture))
            {
                return false;
            }
            position += written;
        }

        charsWritten = position;
        return true;
    }

    public static bool TryParse<T>(ReadOnlySpan<char> text, Span<T> values) where T : unmanaged, INumberBase<T>
    {
        var style = typeof(T) == typeof(int) ? NumberStyles.Integer : NumberStyles.Float;
        for (var i = 0; i < values.Length; i++)
        {
            var part = text;
            if (i < values.Length - 1)
            {
                var comma = text.IndexOf(',');
                if (comma < 0)
                {
                    return false;
                }
                part = text[..comma];
                text = text[(comma + 1)..];
            }

            // A comma that is left over makes the last number invalid.
            if (!T.TryParse(part, style, CultureInfo.InvariantCulture, out values[i]))
            {
                return false;
            }
        }
        return true;
    }

    [DoesNotReturn]
    public static void ThrowInvalidFormat(ReadOnlySpan<char> text, string typeName, string expected)
        => throw new FormatException($"`{text}` is not a {typeName}. Expected: {expected}.");
}
