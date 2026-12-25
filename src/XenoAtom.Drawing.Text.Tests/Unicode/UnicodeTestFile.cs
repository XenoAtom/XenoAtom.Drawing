using System.Globalization;
using System.IO.Compression;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Tests.Unicode;

/// <summary>The files of the Unicode Character Database, and the texts in them.</summary>
internal static class UnicodeTestFile
{
    /// <summary>Reads the lines of a file with their comments.</summary>
    public static IEnumerable<string> ReadAllLines(string name)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Unicode", "Data", name + ".br"));
        using var reader = new StreamReader(new BrotliStream(file, CompressionMode.Decompress));
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    /// <summary>Reads the lines with data, without comments.</summary>
    public static IEnumerable<string> ReadLines(string name) =>
        ReadAllLines(name).Select(line => line.Split('#')[0].Trim()).Where(line => line.Length > 0);

    /// <summary>Reads a test of boundaries, such as <c>÷ 0020 × 0308 ÷</c>.</summary>
    public static IEnumerable<(string Line, string Text, List<int> Boundaries)> ReadBoundaryTests(string name)
    {
        foreach (var line in ReadLines(name))
        {
            var text = "";
            var boundaries = new List<int>();
            foreach (var token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                switch (token)
                {
                    case "÷":
                        boundaries.Add(text.Length);
                        break;
                    case "×":
                        break;
                    default:
                        text += ParseCharacter(token);
                        break;
                }
            }
            yield return (line, text, boundaries);
        }
    }

    public static string ParseText(string codePoints) => string.Concat(codePoints.Split(' ').Select(ParseCharacter));

    public static CharacterProperties[] GetProperties(string text)
    {
        var properties = new CharacterProperties[text.Length];
        UnicodeData.GetProperties(text, properties);
        return properties;
    }

    /// <summary>Gets the places that have a flag.</summary>
    public static List<int> GetPlaces(ReadOnlySpan<TextBoundaries> boundaries, TextBoundaries flag)
    {
        var places = new List<int>();
        for (var i = 0; i < boundaries.Length; i++)
        {
            if ((boundaries[i] & flag) != 0)
            {
                places.Add(i);
            }
        }
        return places;
    }

    // Some tests have surrogates alone, which ConvertFromUtf32 refuses.
    private static string ParseCharacter(string codePoint)
    {
        var value = int.Parse(codePoint, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return value < 0x10000 ? ((char)value).ToString() : char.ConvertFromUtf32(value);
    }
}
