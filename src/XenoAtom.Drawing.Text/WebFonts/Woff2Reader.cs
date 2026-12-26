// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>
/// Unpacks files of the format <see href="https://www.w3.org/TR/WOFF2/">WOFF2</see>. It compresses all tables together, and has another form for
/// the outlines and for the widths, which are built back here.
/// </summary>
internal static class Woff2Reader
{
    // The tags that a file names by a number, from 0 to 62. The number 63 says that the tag itself follows.
    private static ReadOnlySpan<byte> KnownTags =>
        "cmapheadhheahmtxmaxpnameOS/2postcvt fpgmglyflocaprepCFF VORGEBDTEBLCgasphdmxkernLTSHPCLTVDMXvheavmtxBASEGDEFGPOSGSUBEBSCJSTFMATH"u8
        + "CBDTCBLCCOLRCPALSVG sbixacntavarbdatblocbslncvarfdscfeatfmtxfvargvarhstyjustlcarmortmorxopbdproptrakZapfSilfGlatGlocFeatSill"u8;

    private const uint Glyf = 0x676C7966, Loca = 0x6C6F6361, Hmtx = 0x686D7478, Hhea = 0x68686561, Head = 0x68656164, Maxp = 0x6D617870;

    /// <summary>What a file says about a table, and where its content is.</summary>
    private struct Table
    {
        /// <summary>The place in the unpacked bytes, or in the rebuilt ones.</summary>
        public FontTable Content;

        /// <summary>The length that the table had in the font. The one of a rebuilt table can be another one.</summary>
        public uint OriginalLength;

        /// <summary>Whether the table has another form than in a font. It is <see langword="false"/> again once it is rebuilt.</summary>
        public bool IsTransformed;

        /// <summary>Whether the content is among the rebuilt bytes.</summary>
        public bool IsRebuilt;

        /// <summary>
        /// What another table said when this one was rebuilt: the form of the places, or the number of widths. It must be the same in each font that
        /// shares the table.
        /// </summary>
        public int RebuiltFor;

        /// <summary>Whether a font of the file has the table.</summary>
        public bool IsUsed;
    }

    /// <inheritdoc cref="WebFont.Unpack"/>
    public static byte[] Unpack(ReadOnlySpan<byte> data, int limit)
    {
        var reader = new FontDataReader(data);
        reader.Read(4);
        var version = reader.ReadUInt32();
        var length = reader.ReadUInt32();
        var count = reader.ReadUInt16();
        reader.Read(6); // A reserved number, and a length of the font that must not be believed
        var packedLength = reader.ReadUInt32();
        reader.Read(4); // The version of the font for people
        var blocks = reader.Read(20);
        if (length != data.Length)
        {
            throw new InvalidDataException("The header of the font is damaged.");
        }

        var tables = ReadTables(ref reader, count, out var unpackedLength);
        var contents = new FontTable[tables.Length];
        for (var i = 0; i < contents.Length; i++)
        {
            contents[i] = tables[i].Content;
        }

        var isCollection = version == FontContent.Collection;
        var fonts = isCollection ? ReadFonts(ref reader, contents, limit) : [FontContent.Create(version, CreateNumbers(count), contents)];
        var packed = reader.Read(packedLength);
        WebFont.CheckEnd(data.Length - reader.Length, blocks, data.Length);

        if (unpackedLength > limit)
        {
            throw GrowingBytes.CreateLimitException(limit);
        }
        using var unpacked = new GrowingBytes(limit);
        using var rebuilt = new GrowingBytes(limit);
        Decompress(packed, unpackedLength, unpacked);
        foreach (var font in fonts)
        {
            Rebuild(font, tables, contents, unpacked, rebuilt);
        }

        for (var i = 0; i < contents.Length; i++)
        {
            contents[i].Length = tables[i].IsUsed ? tables[i].Content.Length : 0;
        }
        var writer = new FontFileWriter(fonts, contents, isCollection, limit);
        for (var i = 0; i < contents.Length; i++)
        {
            if (tables[i].IsUsed)
            {
                GetContent(tables[i], unpacked, rebuilt).CopyTo(writer.GetTable(i));
            }
        }
        return writer.Finish();
    }

    private static Table[] ReadTables(ref FontDataReader reader, int count, out int unpackedLength)
    {
        if (count > reader.Length / 2)
        {
            throw new InvalidDataException("The font ends too early."); // Each table needs at least two bytes here.
        }

        var tables = new Table[count];
        long start = 0;
        foreach (ref var table in tables.AsSpan())
        {
            var flags = reader.ReadByte();
            var known = flags & 63;
            var tag = known == 63 ? reader.ReadUInt32() : BinaryPrimitives.ReadUInt32BigEndian(KnownTags[(4 * known)..]);
            table.OriginalLength = reader.ReadBase128();

            // For the outlines and their places, the number 3 stands for the form that they have in a font, and for each other table 0.
            var form = flags >> 6;
            var isOutline = tag is Glyf or Loca;
            table.IsTransformed = form != (isOutline ? 3 : 0);
            if (table.IsTransformed && form != (isOutline ? 0 : tag == Hmtx ? 1 : -1))
            {
                throw new InvalidDataException("The font has a table in an unknown form.");
            }

            var length = table.IsTransformed ? reader.ReadBase128() : table.OriginalLength;
            if (table.IsTransformed && tag == Loca && length != 0)
            {
                throw new InvalidDataException("The font has places of glyphs that belong nowhere.");
            }
            if (start + length > int.MaxValue)
            {
                throw new InvalidDataException("The font is too large.");
            }
            table.Content = new FontTable { Tag = tag, Start = (int)start, Length = (int)length };
            start += length;
        }
        unpackedLength = (int)start;
        return tables;
    }

    // The fonts of a collection, which can share tables
    private static FontContent[] ReadFonts(ref FontDataReader reader, FontTable[] tables, int limit)
    {
        var version = reader.ReadUInt32();
        var count = reader.ReadPacked16();
        if (version is not (0x00010000 or 0x00020000) || count == 0 || count > reader.Length / 6)
        {
            throw new InvalidDataException("The collection of fonts is damaged."); // Each font needs at least six bytes.
        }

        var fonts = new FontContent[count];
        long headerLength = 0;
        for (var i = 0; i < fonts.Length; i++)
        {
            var tableCount = reader.ReadPacked16();
            var fontVersion = reader.ReadUInt32();
            if (tableCount > reader.Length)
            {
                throw new InvalidDataException("The font ends too early.");
            }

            // A table that many fonts share takes one byte here for each of them, and 16 bytes in the unpacked file.
            headerLength += FontFileWriter.GetHeaderLength(tableCount);
            if (headerLength > limit)
            {
                throw GrowingBytes.CreateLimitException(limit);
            }

            var numbers = new int[tableCount];
            foreach (ref var number in numbers.AsSpan())
            {
                number = reader.ReadPacked16();
                if (number >= tables.Length)
                {
                    throw new InvalidDataException("A font of the collection has a table that the file does not have.");
                }
            }
            fonts[i] = FontContent.Create(fontVersion, numbers, tables);

            // A file can have several pairs of outlines and their places. Both of a pair must be used together.
            var (glyf, loca) = (fonts[i].Find(Glyf, tables), fonts[i].Find(Loca, tables));
            if (glyf >= 0 && loca != glyf + 1)
            {
                throw new InvalidDataException("A font of the collection has the outlines of one font and the places of another one.");
            }
        }
        return fonts;
    }

    private static int[] CreateNumbers(int count)
    {
        var numbers = new int[count];
        for (var i = 0; i < count; i++)
        {
            numbers[i] = i;
        }
        return numbers;
    }

    // The length comes from the file, so memory is only taken for what is really there: four times the file, and then more step by step.
    private static void Decompress(ReadOnlySpan<byte> packed, int length, GrowingBytes unpacked)
    {
        using var decoder = new BrotliDecoder();
        OperationStatus status;
        do
        {
            var free = unpacked.GetFree((int)Math.Max(1, Math.Min(4L * packed.Length, length - unpacked.Length)));
            status = decoder.Decompress(packed, free, out var read, out var written);
            packed = packed[read..];
            unpacked.Advance(written);
        }
        while (status == OperationStatus.DestinationTooSmall && unpacked.Length < length);

        if (status != OperationStatus.Done || unpacked.Length != length)
        {
            throw new InvalidDataException("The font cannot be decompressed.");
        }
    }

    private static ReadOnlySpan<byte> GetContent(in Table table, GrowingBytes unpacked, GrowingBytes rebuilt)
        => (table.IsRebuilt ? rebuilt : unpacked).AsSpan().Slice(table.Content.Start, table.Content.Length);

    // Gives the tables of a font the form that they have in a font. A table that several fonts share is rebuilt once.
    private static void Rebuild(in FontContent font, Table[] tables, FontTable[] contents, GrowingBytes unpacked, GrowingBytes rebuilt)
    {
        foreach (var number in font.Tables)
        {
            tables[number].IsUsed = true;
        }

        var (glyf, loca, hmtx) = (font.Find(Glyf, contents), font.Find(Loca, contents), font.Find(Hmtx, contents));
        if ((glyf < 0) != (loca < 0) || glyf >= 0 && tables[glyf].IsTransformed != tables[loca].IsTransformed)
        {
            throw new InvalidDataException("The font has outlines without their places, or places without the outlines.");
        }
        if (glyf < 0)
        {
            if (hmtx >= 0 && tables[hmtx].IsTransformed)
            {
                throw new InvalidDataException("The font has widths that need outlines, and no outlines.");
            }
            return;
        }

        var form = ReadNumber(font, Head, 50, tables, contents, unpacked);
        if (form > 1)
        {
            throw new InvalidDataException("The font has the places of its outlines in an unknown form.");
        }
        if (tables[glyf].IsTransformed)
        {
            RebuildOutlines(ref tables[glyf], ref tables[loca], form, unpacked, rebuilt);
        }
        CheckRebuilt(tables[loca], form);

        if (hmtx >= 0 && (tables[hmtx].IsTransformed || tables[hmtx].IsRebuilt))
        {
            var widthCount = ReadNumber(font, Hhea, 34, tables, contents, unpacked);
            if (tables[hmtx].IsTransformed)
            {
                var glyphCount = ReadNumber(font, Maxp, 4, tables, contents, unpacked);
                RebuildWidths(ref tables[hmtx], widthCount, glyphCount, tables[glyf], tables[loca], form == 1, unpacked, rebuilt);
            }
            CheckRebuilt(tables[hmtx], widthCount);
        }
    }

    // Reads a number of a table that always has the form of a font.
    private static int ReadNumber(in FontContent font, uint tag, int place, Table[] tables, FontTable[] contents, GrowingBytes unpacked)
        => font.Find(tag, contents) is >= 0 and var number && tables[number].Content.Length >= place + 2
            ? BinaryPrimitives.ReadUInt16BigEndian(unpacked.AsSpan()[(tables[number].Content.Start + place)..])
            : throw new InvalidDataException("The font has no table that describes its outlines or widths, or one that is too short.");

    private static void CheckRebuilt(in Table table, int value)
    {
        if (table.IsRebuilt && table.RebuiltFor != value)
        {
            throw new InvalidDataException("Two fonts of the collection share a table and describe it in different ways.");
        }
    }

    private static void RebuildOutlines(ref Table glyf, ref Table loca, int form, GrowingBytes unpacked, GrowingBytes rebuilt)
    {
        var glyphs = new Woff2Glyphs(GetContent(glyf, unpacked, rebuilt));
        var offsetsLength = (glyphs.Count + 1) * (glyphs.HasLongOffsets ? 4 : 2);
        if (glyphs.HasLongOffsets != (form == 1) || loca.OriginalLength != offsetsLength)
        {
            throw new InvalidDataException("The font has a wrong number of glyphs, or their places in a wrong form.");
        }

        var offsets = ArrayPool<byte>.Shared.Rent(offsetsLength);
        try
        {
            var start = rebuilt.Length;
            glyphs.Write(rebuilt, offsets.AsSpan(0, offsetsLength));
            SetRebuilt(ref glyf, start, form, rebuilt);

            start = rebuilt.Length;
            offsets.AsSpan(0, offsetsLength).CopyTo(rebuilt.GetFree(offsetsLength));
            rebuilt.Advance(offsetsLength);
            SetRebuilt(ref loca, start, form, rebuilt);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(offsets);
        }
    }

    // The table has a width and a left side for each glyph, and after the last width only left sides. A left side that is also the left end of the
    // outline is not in the file.
    private static void RebuildWidths(ref Table hmtx, int widthCount, int glyphCount, in Table glyf, in Table loca, bool hasLongOffsets,
        GrowingBytes unpacked, GrowingBytes rebuilt)
    {
        if (widthCount == 0 || widthCount > glyphCount || (glyphCount + 1) * (hasLongOffsets ? 4 : 2) > loca.Content.Length)
        {
            throw new InvalidDataException("The font has a wrong number of widths or glyphs.");
        }

        var length = 2 * widthCount + 2 * glyphCount;
        var target = rebuilt.GetFree(length);
        var glyphs = GetContent(glyf, unpacked, rebuilt);
        var offsets = GetContent(loca, unpacked, rebuilt);
        var reader = new FontDataReader(GetContent(hmtx, unpacked, rebuilt));
        var flags = reader.ReadByte();
        if (flags is 0 or > 3)
        {
            throw new InvalidDataException("The font has widths in an unknown form.");
        }

        var widths = reader.Read(2 * (uint)widthCount);
        var firstSides = (flags & 1) == 0 ? reader.Read(2 * (uint)widthCount) : [];
        var lastSides = (flags & 2) == 0 ? reader.Read(2 * (uint)(glyphCount - widthCount)) : [];
        for (var i = 0; i < glyphCount; i++)
        {
            var sides = lastSides;
            var index = i - widthCount;
            if (index < 0)
            {
                widths.Slice(2 * i, 2).CopyTo(target);
                target = target[2..];
                sides = firstSides;
                index = i;
            }

            var side = sides.IsEmpty ? GetLeft(glyphs, offsets, hasLongOffsets, i) : sides.Slice(2 * index, 2);
            side.CopyTo(target);
            target = target[2..];
        }

        var start = rebuilt.Length;
        rebuilt.Advance(length);
        SetRebuilt(ref hmtx, start, widthCount, rebuilt);
    }

    // Gets the bytes of the left end of an outline, or two zeros for a glyph without one.
    private static ReadOnlySpan<byte> GetLeft(ReadOnlySpan<byte> glyphs, ReadOnlySpan<byte> offsets, bool hasLongOffsets, int glyph)
    {
        var (start, end) = hasLongOffsets
            ? (BinaryPrimitives.ReadUInt32BigEndian(offsets[(4 * glyph)..]), BinaryPrimitives.ReadUInt32BigEndian(offsets[(4 * glyph + 4)..]))
            : (2u * BinaryPrimitives.ReadUInt16BigEndian(offsets[(2 * glyph)..]), 2u * BinaryPrimitives.ReadUInt16BigEndian(offsets[(2 * glyph + 2)..]));
        return end > start && end <= (uint)glyphs.Length && end - start >= 4 ? glyphs.Slice((int)start + 2, 2) : "\0\0"u8;
    }

    private static void SetRebuilt(ref Table table, int start, int rebuiltFor, GrowingBytes rebuilt)
    {
        (table.Content.Start, table.Content.Length) = (start, rebuilt.Length - start);
        (table.IsTransformed, table.IsRebuilt, table.RebuiltFor) = (false, true, rebuiltFor);
    }
}
