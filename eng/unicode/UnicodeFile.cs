// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;

namespace XenoAtom.Drawing.UnicodeGenerator;

/// <summary>A file of the Unicode Character Database: ranges of code points with fields.</summary>
internal static class UnicodeFile
{
    public const int CodePointCount = 0x110000;

    private const string MissingPrefix = "# @missing:";

    public static string DataFolder { get; set; } = "";

    /// <summary>Reads the lines of a file, first those that give defaults (<c>@missing</c>), then the others: a later line wins.</summary>
    public static IEnumerable<(int First, int Last, string[] Fields)> ReadRanges(string name)
    {
        var lines = ReadLines(name);
        foreach (var line in lines)
        {
            if (line.StartsWith(MissingPrefix, StringComparison.Ordinal))
            {
                yield return Parse(line[MissingPrefix.Length..]);
            }
        }
        foreach (var line in lines)
        {
            var comment = line.IndexOf('#');
            var data = comment < 0 ? line : line[..comment];
            if (!string.IsNullOrWhiteSpace(data))
            {
                yield return Parse(data);
            }
        }
    }

    /// <summary>Reads a file with one value for each code point.</summary>
    public static string[] ReadValues(string name)
    {
        var values = new string[CodePointCount];
        foreach (var (first, last, fields) in ReadRanges(name))
        {
            values.AsSpan(first, last - first + 1).Fill(fields[0]);
        }
        return values;
    }

    /// <summary>Reads one property of a file with several. The value of a property without values is its name.</summary>
    public static string?[] ReadProperty(string name, string property)
    {
        var values = new string?[CodePointCount];
        foreach (var (first, last, fields) in ReadRanges(name))
        {
            if (fields[0] == property)
            {
                values.AsSpan(first, last - first + 1).Fill(fields[^1]);
            }
        }
        return values;
    }

    /// <summary>Reads the short and the long names of the values of a property.</summary>
    public static List<(string Short, string Long)> ReadAliases(string property)
    {
        var aliases = new List<(string, string)>();
        foreach (var line in ReadLines("PropertyValueAliases.txt"))
        {
            var fields = line.Split('#')[0].Split(';', StringSplitOptions.TrimEntries);
            if (fields.Length >= 3 && fields[0] == property)
            {
                aliases.Add((fields[1], fields[2]));
            }
        }
        return aliases;
    }

    public static string[] ReadLines(string name)
    {
        using var file = File.OpenRead(Path.Combine(DataFolder, name + ".br"));
        using var reader = new StreamReader(new BrotliStream(file, CompressionMode.Decompress));
        return reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries);
    }

    private static (int First, int Last, string[] Fields) Parse(string line)
    {
        var fields = line.Split(';', StringSplitOptions.TrimEntries);
        var range = fields[0].Split("..");
        var first = int.Parse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var last = int.Parse(range[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (first, last, fields[1..]);
    }
}
