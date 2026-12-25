// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Globalization;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Writes a path as the path data of SVG, such as <c>M0 50Q50 0 100 50Z</c>.</summary>
internal static class SvgPathWriter
{
    // A letter, and six numbers such as -1.2345678901234567E-308 with a space before all but the first.
    private const int MaxVerbLength = 1 + 6 * 25;

    public static string Write(GeometryPath path)
    {
        if (path.IsEmpty || !path.IsFinite)
        {
            return "";
        }

        var points = path.Points;
        var buffer = ArrayPool<char>.Shared.Rent(MaxVerbLength + (int)Math.Min(16L * points.Length, 1 << 20));
        var length = 0;
        foreach (var verb in path.Verbs)
        {
            if (buffer.Length - length < MaxVerbLength)
            {
                var larger = ArrayPool<char>.Shared.Rent(buffer.Length * 2);
                buffer.AsSpan(0, length).CopyTo(larger);
                ArrayPool<char>.Shared.Return(buffer);
                buffer = larger;
            }

            buffer[length++] = verb switch
            {
                PathVerb.Move => 'M',
                PathVerb.Line => 'L',
                PathVerb.Quadratic => 'Q',
                PathVerb.Cubic => 'C',
                _ => 'Z',
            };
            var count = PathData.GetPointCount(verb);
            for (var i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    buffer[length++] = ' ';
                }
                Write(points[i].X, buffer, ref length);
                buffer[length++] = ' ';
                Write(points[i].Y, buffer, ref length);
            }
            points = points[count..];
        }

        var text = new string(buffer, 0, length);
        ArrayPool<char>.Shared.Return(buffer);
        return text;
    }

    // The shortest text that gives the same number again.
    private static void Write(double value, Span<char> buffer, ref int length)
    {
        value.TryFormat(buffer[length..], out var written, default, CultureInfo.InvariantCulture);
        length += written;
    }
}
