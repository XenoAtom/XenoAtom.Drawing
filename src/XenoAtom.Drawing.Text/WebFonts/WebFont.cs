// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>Unpacks the font files of web pages, WOFF and WOFF2, to files of the format OpenType.</summary>
/// <remarks>
/// It accepts and refuses the same files as the specifications and the browsers. Whether the tables themselves make sense is up to HarfBuzz,
/// except for those that WOFF2 stores in another form.
/// </remarks>
internal static class WebFont
{
    /// <summary>Gets whether data starts like a font that has to be unpacked.</summary>
    public static bool IsPacked(ReadOnlySpan<byte> data) => data.StartsWith("wOFF"u8) || data.StartsWith("wOF2"u8);

    /// <summary>Unpacks a font for which <see cref="IsPacked"/> is <see langword="true"/>.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="limit">The largest number of bytes of the result.</param>
    /// <returns>A font or a collection of the format OpenType.</returns>
    /// <exception cref="InvalidDataException">The file is damaged, or its font is larger than the limit.</exception>
    public static byte[] Unpack(ReadOnlySpan<byte> data, long limit)
    {
        var maxBytes = (int)Math.Min(limit, Array.MaxLength); // So that no sum of a length and a few bytes more is too large for a number
        return data[3] == (byte)'2' ? Woff2Reader.Unpack(data, maxBytes) : WoffReader.Unpack(data, maxBytes);
    }

    /// <summary>Checks what follows the font in its file: a description and data of the maker. There must be nothing else.</summary>
    /// <param name="end">Where the font ends, without zeros behind it.</param>
    /// <param name="blocks">The part of the header that has the places of the two.</param>
    /// <param name="length">The length of the file.</param>
    /// <exception cref="InvalidDataException">Something else is in the file, or lies in two places.</exception>
    public static void CheckEnd(long end, ReadOnlySpan<byte> blocks, int length)
    {
        var reader = new FontDataReader(blocks);
        var (descriptionStart, descriptionLength, _) = (reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32());
        var (privateStart, privateLength) = (reader.ReadUInt32(), reader.ReadUInt32());
        AddBlock(descriptionStart, descriptionLength, ref end);
        AddBlock(privateStart, privateLength, ref end);

        // The last part has zeros behind it in some files, and in others not.
        if (end > length || FontFileWriter.Align(end) != FontFileWriter.Align(length))
        {
            throw CreateException();
        }

        static void AddBlock(uint start, uint length, ref long end)
        {
            if (start != 0)
            {
                end = FontFileWriter.Align(end) == start ? (long)start + length : throw CreateException();
            }
        }

        static InvalidDataException CreateException() => new("The parts of the font file do not follow each other.");
    }
}
