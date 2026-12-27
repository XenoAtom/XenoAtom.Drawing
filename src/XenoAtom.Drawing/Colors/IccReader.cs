// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace XenoAtom.Drawing;

/// <summary>Reads the parts of an ICC profile that this library can convert: curves, the three colors of a matrix, and tables.</summary>
internal static class IccReader
{
    /// <summary>
    /// The largest number of bytes of a profile. Usual ones have less, also with large tables. The limits for an image do not count its profile, and a table
    /// needs several times its length while its colors are computed.
    /// </summary>
    public const int MaxLength = 8 << 20;

    // Usual profiles have 10 to 20.
    private const int MaxTagCount = 200;

    // How many numbers the kinds of formulas have
    private static ReadOnlySpan<byte> ParameterCounts => [1, 3, 4, 5, 7];

    /// <summary>Creates the profile for one that is longer than <see cref="MaxLength"/>, which a codec can know before it has all of it.</summary>
    public static ColorProfile CreateTooLong() => ColorProfile.CreateUnsupported($"ICC profile with more than {MaxLength >> 20} MiB");

    public static ColorProfile Read(ReadOnlySpan<byte> data)
    {
        if (data.Length > MaxLength)
        {
            return CreateTooLong();
        }

        var hash = ColorProfile.IccHash.Compute(data);
        // The mark at 36 is in each profile.
        if (data.Length < 132 || !data.Slice(36, 4).SequenceEqual("acsp"u8))
        {
            return ColorProfile.CreateUnsupported("ICC profile that is damaged", hash);
        }

        var name = ReadName(data) ?? $"ICC profile for {GetText(data.Slice(16, 4))}";
        if (data.Slice(16, 4).SequenceEqual("GRAY"u8))
        {
            return ReadCurve(FindTag(data, "kTRC"u8)) is { } curve ? ColorProfile.Create(name, [curve], null, hash) : ColorProfile.CreateUnsupported(name, hash);
        }

        // Tables are more exact than a matrix, so they win where a profile has both.
        if (ReadTables(data) is { } tables)
        {
            return ColorProfile.Create(name, tables, hash);
        }

        // A matrix goes to XYZ. A profile whose tables go to Lab can have all other tags of a matrix.
        if (!data.Slice(16, 4).SequenceEqual("RGB "u8) || !data.Slice(20, 4).SequenceEqual("XYZ "u8)
            || ReadCurve(FindTag(data, "rTRC"u8)) is not { } red || ReadCurve(FindTag(data, "gTRC"u8)) is not { } green || ReadCurve(FindTag(data, "bTRC"u8)) is not { } blue
            || ReadColor(FindTag(data, "rXYZ"u8)) is not { } redColor || ReadColor(FindTag(data, "gXYZ"u8)) is not { } greenColor || ReadColor(FindTag(data, "bXYZ"u8)) is not { } blueColor)
        {
            return ColorProfile.CreateUnsupported(name, hash);
        }
        return ColorProfile.Create(name, [red, green, blue], ColorSpaceMatrix.ToSrgb(redColor, greenColor, blueColor), hash);
    }

    // The tables for photos, and if there are none, those that keep the colors as they are measured
    private static IccTables? ReadTables(ReadOnlySpan<byte> data)
    {
        var kind = data.Slice(12, 4);
        var colors = data.Slice(16, 4);
        var connection = data.Slice(20, 4);
        var isLab = connection.SequenceEqual("Lab "u8);
        if (!isLab && !connection.SequenceEqual("XYZ "u8) || !(colors.SequenceEqual("RGB "u8) || colors.SequenceEqual("CMYK"u8))
            || kind.SequenceEqual("link"u8) || kind.SequenceEqual("abst"u8) || kind.SequenceEqual("nmcl"u8))
        {
            return null;
        }
        var model = colors[0] == 'C' ? ColorModel.Cmyk : ColorModel.Rgb;
        return IccTables.TryRead(FindTag(data, "A2B0"u8), model, isLab) ?? IccTables.TryRead(FindTag(data, "A2B1"u8), model, isLab);
    }

    /// <summary>Reads curves that follow each other.</summary>
    /// <param name="data">The first curve, and everything behind it.</param>
    /// <param name="count">The number of curves.</param>
    /// <returns><c>null</c> if one is damaged or missing.</returns>
    public static ToneCurve[]? ReadCurves(ReadOnlySpan<byte> data, int count)
    {
        var curves = new ToneCurve[count];
        for (var i = 0; i < count; i++)
        {
            if (ReadCurve(data) is not { } curve)
            {
                return null;
            }
            curves[i] = curve;

            // Each one starts at a multiple of 4.
            var length = data.StartsWith("curv"u8) ? 12 + (BinaryPrimitives.ReadInt32BigEndian(data[8..]) * 2 + 3 & ~3) : 12 + ParameterCounts[BinaryPrimitives.ReadUInt16BigEndian(data[8..])] * 4;
            data = data[Math.Min(length, data.Length)..];
        }
        return curves;
    }

    // Empty if there is no such tag, or if it is not completely inside of the profile.
    private static ReadOnlySpan<byte> FindTag(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        var count = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(data[128..]), MaxTagCount);
        for (var entries = data[132..]; count > 0 && entries.Length >= 12; count--, entries = entries[12..])
        {
            if (entries[..4].SequenceEqual(signature))
            {
                var (offset, length) = (BinaryPrimitives.ReadUInt32BigEndian(entries[4..]), BinaryPrimitives.ReadUInt32BigEndian(entries[8..]));
                return offset <= data.Length && length <= data.Length - offset && length >= 8 ? data.Slice((int)offset, (int)length) : default;
            }
        }
        return default;
    }

    /// <summary>Reads a number with 16 bits before and behind the point.</summary>
    public static double ReadFixed(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt32BigEndian(data) / 65536.0;

    private static ColorVector? ReadColor(ReadOnlySpan<byte> tag)
        => tag.StartsWith("XYZ "u8) && tag.Length >= 20 ? new(ReadFixed(tag[8..]), ReadFixed(tag[12..]), ReadFixed(tag[16..])) : null;

    private static ToneCurve? ReadCurve(ReadOnlySpan<byte> tag)
    {
        if (tag.Length < 12)
        {
            return null;
        }
        if (tag.StartsWith("curv"u8))
        {
            var count = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
            var values = tag[12..];
            if (count > values.Length / 2)
            {
                return null;
            }
            switch (count)
            {
                case 0:
                    return ToneCurve.Linear;
                case 1:
                    // A single value is a power with 8 bits behind the point.
                    return ToneCurve.CreateGamma(BinaryPrimitives.ReadUInt16BigEndian(values) / 256.0);
            }
            var points = new ushort[count];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = BinaryPrimitives.ReadUInt16BigEndian(values[(i * 2)..]);
            }
            return ToneCurve.CreateTable(points);
        }

        if (!tag.StartsWith("para"u8))
        {
            return null;
        }
        var kind = BinaryPrimitives.ReadUInt16BigEndian(tag[8..]);
        if (kind >= ParameterCounts.Length || tag.Length < 12 + ParameterCounts[kind] * 4)
        {
            return null;
        }
        Span<double> p = stackalloc double[7];
        p.Clear();
        for (var i = 0; i < ParameterCounts[kind]; i++)
        {
            p[i] = ReadFixed(tag[(12 + i * 4)..]);
        }
        return kind switch
        {
            0 => ToneCurve.CreateGamma(p[0]),
            1 => ToneCurve.CreateParametric(p[0], p[1], p[2], 0, -p[2] / p[1], 0, 0),
            2 => ToneCurve.CreateParametric(p[0], p[1], p[2], 0, -p[2] / p[1], p[3], p[3]),
            _ => ToneCurve.CreateParametric(p[0], p[1], p[2], p[3], p[4], p[5], p[6]),
        };
    }

    // The description, which is a text in ASCII in version 2, and texts in several languages in version 4.
    private static string? ReadName(ReadOnlySpan<byte> data)
    {
        var tag = FindTag(data, "desc"u8);
        if (tag.StartsWith("desc"u8) && tag.Length >= 12)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
            return length <= tag.Length - 12 ? Clean(Encoding.Latin1.GetString(tag.Slice(12, (int)length))) : null;
        }
        if (!tag.StartsWith("mluc"u8) || tag.Length < 28)
        {
            return null;
        }

        // English if it is there, otherwise the first one.
        var count = Math.Min(BinaryPrimitives.ReadUInt32BigEndian(tag[8..]), (tag.Length - 16) / 12);
        if (count == 0)
        {
            return null;
        }
        var record = tag.Slice(16, 12);
        for (var i = 0; i < count; i++)
        {
            if (tag.Slice(16 + i * 12, 2).SequenceEqual("en"u8))
            {
                record = tag.Slice(16 + i * 12, 12);
                break;
            }
        }
        var (textLength, textStart) = (BinaryPrimitives.ReadUInt32BigEndian(record[4..]), BinaryPrimitives.ReadUInt32BigEndian(record[8..]));
        return textStart <= tag.Length && textLength <= tag.Length - textStart ? Clean(Encoding.BigEndianUnicode.GetString(tag.Slice((int)textStart, (int)textLength))) : null;
    }

    private static string GetText(ReadOnlySpan<byte> signature) => Clean(Encoding.Latin1.GetString(signature)) ?? "unknown colors";

    // The text goes into messages, so it has one line and is not too long.
    private static string? Clean(string text)
    {
        var end = text.IndexOf('\0');
        text = new string(Array.FindAll((end < 0 ? text : text[..end]).ToCharArray(), static letter => !char.IsControl(letter))).Trim();
        if (text.Length <= 100)
        {
            return text.Length == 0 ? null : text;
        }
        // The text decoders give complete characters. Keep a surrogate pair together when shortening a name.
        return text[..(char.IsHighSurrogate(text[99]) ? 99 : 100)];
    }
}
