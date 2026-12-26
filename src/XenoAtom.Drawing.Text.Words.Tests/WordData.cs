using System.IO.Compression;
using XenoAtom.Drawing.WordPacker;

namespace XenoAtom.Drawing.Text.Words.Tests;

/// <summary>The files of ICU that the lists come from.</summary>
internal static class WordData
{
    public static readonly (UnicodeScript Script, string Name, char FirstLetter, string File)[] Lists =
    [
        (UnicodeScript.Thai, "Thai", WordEdge.FirstThaiLetter, "thaidict.txt"),
        (UnicodeScript.Lao, "Lao", WordEdge.FirstLaoLetter, "laodict.txt"),
        (UnicodeScript.Khmer, "Khmer", WordEdge.FirstKhmerLetter, "khmerdict.txt"),
        (UnicodeScript.Myanmar, "Burmese", WordEdge.FirstBurmeseLetter, "burmesedict.txt"),
    ];

    private static readonly Dictionary<UnicodeScript, WordFile> s_files = Lists.ToDictionary(list => list.Script, list => WordFile.Parse(Read(list.File)));

    public static WordFile Get(UnicodeScript script) => s_files[script];

    public static string GetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);

    public static byte[] Read(string name)
    {
        using var stream = new BrotliStream(File.OpenRead(GetPath(name + ".br")), CompressionMode.Decompress);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }
}
