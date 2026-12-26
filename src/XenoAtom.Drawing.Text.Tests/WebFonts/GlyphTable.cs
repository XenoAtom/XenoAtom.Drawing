using System.Buffers.Binary;

namespace XenoAtom.Drawing.Text.Tests.WebFonts;

/// <summary>Reads the glyphs of a font as they are in its file, so also what an outline does not show.</summary>
internal static class GlyphTable
{
    /// <summary>Gets each glyph as text. Two texts are only equal if the glyphs are, although their flags can be written in two ways.</summary>
    public static string[] Describe(IReadOnlyDictionary<string, byte[]> tables)
    {
        var glyphs = new string[ReadOffsets(tables).Length - 1];
        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = GetGlyph(tables, i);
            glyphs[i] = glyph.IsEmpty ? "" : BinaryPrimitives.ReadInt16BigEndian(glyph) < 0 ? Convert.ToHexString(glyph.TrimEnd((byte)0)) : DescribeOutline(glyph);
        }
        return glyphs;
    }

    /// <summary>Gets the bytes of a glyph.</summary>
    public static ReadOnlySpan<byte> GetGlyph(IReadOnlyDictionary<string, byte[]> tables, int glyph)
    {
        var offsets = ReadOffsets(tables);
        return tables["glyf"].AsSpan(offsets[glyph]..offsets[glyph + 1]);
    }

    /// <summary>Gets the points of a glyph with an outline of its own, and whether each one is on the curve.</summary>
    public static (int X, int Y, bool IsOnCurve)[] ReadPoints(ReadOnlySpan<byte> glyph)
    {
        var contourCount = BinaryPrimitives.ReadInt16BigEndian(glyph);
        var place = 10 + 2 * contourCount;
        var count = BinaryPrimitives.ReadUInt16BigEndian(glyph[(place - 2)..]) + 1;
        place += 2 + BinaryPrimitives.ReadUInt16BigEndian(glyph[place..]);
        var flags = new List<byte>();
        while (flags.Count < count)
        {
            var flag = glyph[place++];
            flags.AddRange(Enumerable.Repeat(flag, (flag & 8) != 0 ? glyph[place++] + 1 : 1));
        }
        Assert.HasCount(count, flags);
        var x = ReadSteps(glyph, flags, 2, 16, ref place);
        var y = ReadSteps(glyph, flags, 4, 32, ref place);
        Assert.IsLessThan(4, glyph.Length - place, "The glyph is longer than its points");
        Assert.AreEqual(-1, glyph[place..].IndexOfAnyExcept((byte)0));
        return [.. flags.Select((flag, i) => (x[i], y[i], (flag & 1) != 0))];
    }

    private static string DescribeOutline(ReadOnlySpan<byte> glyph)
    {
        var place = 10 + 2 * BinaryPrimitives.ReadInt16BigEndian(glyph);
        var instructionLength = 2 + BinaryPrimitives.ReadUInt16BigEndian(glyph[place..]);
        var overlaps = (glyph[place + instructionLength] & 64) != 0;
        return $"{Convert.ToHexString(glyph[..(place + instructionLength)])} {overlaps} {string.Join(' ', ReadPoints(glyph))}";
    }

    private static int[] ReadSteps(ReadOnlySpan<byte> glyph, List<byte> flags, int shortFlag, int sameFlag, ref int place)
    {
        var values = new int[flags.Count];
        var value = 0;
        for (var i = 0; i < values.Length; i++)
        {
            if ((flags[i] & shortFlag) != 0)
            {
                value += (flags[i] & sameFlag) != 0 ? glyph[place] : -glyph[place];
                place++;
            }
            else if ((flags[i] & sameFlag) == 0)
            {
                value += BinaryPrimitives.ReadInt16BigEndian(glyph[place..]);
                place += 2;
            }
            values[i] = value;
        }
        return values;
    }

    private static int[] ReadOffsets(IReadOnlyDictionary<string, byte[]> tables)
    {
        var offsets = tables["loca"];
        return tables["head"][51] != 0
            ? [.. Enumerable.Range(0, offsets.Length / 4).Select(i => BinaryPrimitives.ReadInt32BigEndian(offsets.AsSpan(4 * i)))]
            : [.. Enumerable.Range(0, offsets.Length / 2).Select(i => 2 * BinaryPrimitives.ReadUInt16BigEndian(offsets.AsSpan(2 * i)))];
    }
}
