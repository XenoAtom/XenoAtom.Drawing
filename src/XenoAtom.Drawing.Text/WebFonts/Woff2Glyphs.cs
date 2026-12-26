// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>
/// Builds the table <c>glyf</c> of a font from the form that WOFF2 has for it: there, all numbers of the same kind stand together, and each point
/// of an outline takes 2 to 5 bytes.
/// </summary>
internal ref struct Woff2Glyphs
{
    private const byte OnCurve = 1, ShortX = 2, ShortY = 4, Repeat = 8, SameOrPositiveX = 16, SameOrPositiveY = 32, Overlaps = 64;

    private FontDataReader _contourCounts;
    private FontDataReader _pointCounts;
    private FontDataReader _flags;
    private FontDataReader _coordinates;
    private FontDataReader _components;
    private FontDataReader _boxes;
    private FontDataReader _instructions;
    private readonly ReadOnlySpan<byte> _hasBox;
    private readonly ReadOnlySpan<byte> _hasOverlap;

    /// <summary>Reads what stands before the glyphs.</summary>
    /// <param name="table">The table in the form of WOFF2.</param>
    /// <exception cref="InvalidDataException">The table is damaged.</exception>
    public Woff2Glyphs(ReadOnlySpan<byte> table)
    {
        var reader = new FontDataReader(table);
        reader.Read(2);
        var options = reader.ReadUInt16();
        Count = reader.ReadUInt16();
        var format = reader.ReadUInt16();
        HasLongOffsets = format == 1;
        if (format > 1)
        {
            throw new InvalidDataException("The font has places of glyphs in an unknown form.");
        }

        var lengths = new FontDataReader(reader.Read(7 * 4));
        _contourCounts = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _pointCounts = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _flags = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _coordinates = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _components = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _boxes = new FontDataReader(reader.Read(lengths.ReadUInt32()));
        _instructions = new FontDataReader(reader.Read(lengths.ReadUInt32()));

        // One bit for each glyph, from the highest bit of a byte to the lowest one
        _hasBox = _boxes.Read((uint)(Count + 31 >> 5 << 2));
        _hasOverlap = (options & 1) != 0 ? reader.Read((uint)(Count + 7 >> 3)) : [];
    }

    /// <summary>Gets the number of glyphs.</summary>
    public int Count { get; }

    /// <summary>Gets whether the table <c>loca</c> has the places of the glyphs with 32 bits, and not half of them with 16 bits.</summary>
    public bool HasLongOffsets { get; }

    /// <summary>Builds both tables.</summary>
    /// <param name="glyphs">Gets the table <c>glyf</c>.</param>
    /// <param name="offsets">Gets the table <c>loca</c>. It has a place for one glyph more than there are.</param>
    /// <exception cref="InvalidDataException">The table is damaged, or larger than allowed.</exception>
    public void Write(GrowingBytes glyphs, Span<byte> offsets)
    {
        var start = glyphs.Length;
        for (var i = 0; i < Count; i++)
        {
            WriteOffset(offsets, i, glyphs.Length - start);

            var hasBox = HasBit(_hasBox, i);
            var contourCount = (short)_contourCounts.ReadUInt16();
            switch (contourCount)
            {
                case > 0:
                    WriteOutline(glyphs, contourCount, hasBox, HasBit(_hasOverlap, i));
                    break;
                case 0 when !hasBox:
                    continue;
                case -1 when hasBox:
                    WriteComponents(glyphs);
                    break;
                default:
                    throw new InvalidDataException("The font has a damaged glyph.");
            }

            // Halves of the places need glyphs of an even length. The table itself can begin anywhere.
            var padding = start - glyphs.Length & (HasLongOffsets ? 3 : 1);
            glyphs.GetFree(padding)[..padding].Clear();
            glyphs.Advance(padding);
        }
        WriteOffset(offsets, Count, glyphs.Length - start);
    }

    private static bool HasBit(ReadOnlySpan<byte> bits, int index) => index >> 3 < bits.Length && (bits[index >> 3] << (index & 7) & 0x80) != 0;

    private readonly void WriteOffset(Span<byte> offsets, int glyph, int offset)
    {
        if (HasLongOffsets)
        {
            BinaryPrimitives.WriteInt32BigEndian(offsets[(4 * glyph)..], offset);
        }
        else if (offset >> 1 <= ushort.MaxValue)
        {
            BinaryPrimitives.WriteUInt16BigEndian(offsets[(2 * glyph)..], (ushort)(offset >> 1));
        }
        else
        {
            throw new InvalidDataException("The glyphs of the font are too large for its table of places.");
        }
    }

    // A glyph that consists of other ones. Its parts have the same form as in a font.
    private void WriteComponents(GrowingBytes glyphs)
    {
        const int LongArguments = 1, HasScale = 8, HasMore = 32, HasTwoScales = 64, HasMatrix = 128, HasInstructions = 256;
        var start = _components;
        int flags, allFlags = 0;
        do
        {
            flags = _components.ReadUInt16();
            allFlags |= flags;
            var length = 2 + ((flags & LongArguments) != 0 ? 4 : 2); // The number of the glyph, and where it goes
            length += (flags & HasScale) != 0 ? 2 : (flags & HasTwoScales) != 0 ? 4 : (flags & HasMatrix) != 0 ? 8 : 0;
            _components.Read((uint)length);
        }
        while ((flags & HasMore) != 0);

        var components = start.Read((uint)(start.Length - _components.Length));
        var instructions = (allFlags & HasInstructions) != 0 ? _instructions.Read((uint)_coordinates.ReadPacked16()) : [];
        var glyph = glyphs.GetFree(12 + components.Length + instructions.Length);
        BinaryPrimitives.WriteInt16BigEndian(glyph, -1);
        _boxes.Read(8).CopyTo(glyph[2..]);
        components.CopyTo(glyph[10..]);
        var position = 10 + components.Length;
        if ((allFlags & HasInstructions) != 0)
        {
            BinaryPrimitives.WriteUInt16BigEndian(glyph[position..], (ushort)instructions.Length);
            instructions.CopyTo(glyph[(position + 2)..]);
            position += 2 + instructions.Length;
        }
        glyphs.Advance(position);
    }

    private void WriteOutline(GrowingBytes glyphs, int contourCount, bool hasBox, bool overlaps)
    {
        var pointCounts = _pointCounts;
        var pointCount = 0;
        for (var i = 0; i < contourCount; i++)
        {
            pointCount += _pointCounts.ReadPacked16();
            if (pointCount > ushort.MaxValue + 1)
            {
                throw new InvalidDataException("The font has a glyph with too many points.");
            }
        }

        // The number of instructions follows the coordinates. The flags say how long these are.
        var flags = _flags.Read((uint)pointCount);
        var length = 0;
        foreach (var flag in flags)
        {
            length += GetLength(flag & 0x7F);
        }
        var coordinates = _coordinates.Read((uint)length);
        var instructions = _instructions.Read((uint)_coordinates.ReadPacked16());

        // A point needs at most five bytes.
        var glyph = glyphs.GetFree(12 + 2 * contourCount + instructions.Length + 5 * pointCount);
        BinaryPrimitives.WriteInt16BigEndian(glyph, (short)contourCount);
        var position = 10;
        var end = -1;
        for (var i = 0; i < contourCount; i++)
        {
            end += pointCounts.ReadPacked16();
            if (end < 0)
            {
                throw new InvalidDataException("The font has a glyph that begins with a contour without points."); // There is no number for its end.
            }
            BinaryPrimitives.WriteUInt16BigEndian(glyph[position..], (ushort)end);
            position += 2;
        }
        BinaryPrimitives.WriteUInt16BigEndian(glyph[position..], (ushort)instructions.Length);
        instructions.CopyTo(glyph[(position + 2)..]);
        position += 2 + instructions.Length;

        position += WritePoints(glyph[position..], flags, coordinates, overlaps, glyph.Slice(2, 8));
        if (hasBox)
        {
            _boxes.Read(8).CopyTo(glyph[2..]);
        }
        glyphs.Advance(position);
    }

    private static int GetLength(int code) => code < 84 ? 1 : code < 120 ? 2 : code < 124 ? 3 : 4;

    /// <summary>Writes the points of an outline as a font has them: all flags, then all horizontal steps, then all vertical ones.</summary>
    /// <param name="target">The place for them, with five bytes for each point.</param>
    /// <param name="flags">For each point, whether it is on the curve, and the form of its step.</param>
    /// <param name="coordinates">The steps from each point to the next one. It is exactly as long as the flags say.</param>
    /// <param name="overlaps">Whether the contours overlap.</param>
    /// <param name="box">Gets the box around the points.</param>
    /// <returns>The number of bytes.</returns>
    private static int WritePoints(Span<byte> target, ReadOnlySpan<byte> flags, ReadOnlySpan<byte> coordinates, bool overlaps, Span<byte> box)
    {
        // Equal flags become one with a number, so nobody knows yet where the steps begin. They go behind the largest place, and move at the end.
        var allX = target.Slice(flags.Length, 2 * flags.Length);
        var allY = target.Slice(3 * flags.Length, 2 * flags.Length);
        int flagLength = 0, lengthX = 0, lengthY = 0, lastFlag = -1, repeats = 0;
        int x = 0, y = 0, left = int.MaxValue, bottom = int.MaxValue, right = int.MinValue, top = int.MinValue;
        var position = 0;
        foreach (var packedFlag in flags)
        {
            var code = packedFlag & 0x7F;
            var data = coordinates[position..];
            position += GetLength(code);
            int stepX = 0, stepY = 0;
            switch (code)
            {
                case < 10:
                    stepY = GetSigned(code, ((code & 14) << 7) + data[0]);
                    break;
                case < 20:
                    stepX = GetSigned(code, ((code - 10 & 14) << 7) + data[0]);
                    break;
                case < 84:
                    stepX = GetSigned(code, 1 + (code - 20 & 0x30) + (data[0] >> 4));
                    stepY = GetSigned(code >> 1, 1 + ((code - 20 & 0x0C) << 2) + (data[0] & 15));
                    break;
                case < 120:
                    stepX = GetSigned(code, 1 + ((code - 84) / 12 << 8) + data[0]);
                    stepY = GetSigned(code >> 1, 1 + ((code - 84) % 12 >> 2 << 8) + data[1]);
                    break;
                case < 124:
                    stepX = GetSigned(code, (data[0] << 4) + (data[1] >> 4));
                    stepY = GetSigned(code >> 1, ((data[1] & 15) << 8) + data[2]);
                    break;
                default:
                    stepX = GetSigned(code, (data[0] << 8) + data[1]);
                    stepY = GetSigned(code >> 1, (data[2] << 8) + data[3]);
                    break;
            }

            var flag = (packedFlag < 0x80 ? OnCurve : 0) | (overlaps && lastFlag < 0 ? Overlaps : 0);
            flag |= WriteStep(allX, ref lengthX, stepX, ShortX, SameOrPositiveX) | WriteStep(allY, ref lengthY, stepY, ShortY, SameOrPositiveY);
            if (flag == lastFlag && repeats < 255)
            {
                // The flag that is there already gets a number behind it.
                if (repeats++ == 0)
                {
                    target[flagLength - 1] |= Repeat;
                    flagLength++;
                }
                target[flagLength - 1] = (byte)repeats;
            }
            else
            {
                target[flagLength++] = (byte)flag;
                (lastFlag, repeats) = (flag, 0);
            }

            // Only a damaged font has places that are too large for 32 bits, or for the 16 bits of the box.
            unchecked
            {
                (x, y) = (x + stepX, y + stepY);
            }
            (left, bottom, right, top) = (Math.Min(left, x), Math.Min(bottom, y), Math.Max(right, x), Math.Max(top, y));
        }

        if (flags.Length == 0)
        {
            (left, bottom, right, top) = (0, 0, 0, 0);
        }
        BinaryPrimitives.WriteInt16BigEndian(box, unchecked((short)left));
        BinaryPrimitives.WriteInt16BigEndian(box[2..], unchecked((short)bottom));
        BinaryPrimitives.WriteInt16BigEndian(box[4..], unchecked((short)right));
        BinaryPrimitives.WriteInt16BigEndian(box[6..], unchecked((short)top));

        allX[..lengthX].CopyTo(target[flagLength..]);
        allY[..lengthY].CopyTo(target[(flagLength + lengthX)..]);
        return flagLength + lengthX + lengthY;
    }

    private static int GetSigned(int sign, int value) => (sign & 1) != 0 ? value : -value;

    // Writes nothing for no step, one byte for a small one and otherwise two. The flags of the point say which one it is.
    private static int WriteStep(Span<byte> target, ref int length, int step, int shortFlag, int sameOrPositiveFlag)
    {
        switch (step)
        {
            case 0:
                return sameOrPositiveFlag;
            case > -256 and < 256:
                target[length++] = (byte)Math.Abs(step);
                return shortFlag | (step > 0 ? sameOrPositiveFlag : 0);
            default:
                BinaryPrimitives.WriteInt16BigEndian(target[length..], unchecked((short)step));
                length += 2;
                return 0;
        }
    }
}
