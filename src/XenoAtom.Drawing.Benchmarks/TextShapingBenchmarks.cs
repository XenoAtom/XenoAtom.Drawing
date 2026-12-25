using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Shaping of 100 different lines of 40 UTF-16 units. The time is for one unit.</summary>
[MemoryDiagnoser]
public class TextShapingBenchmarks
{
    private const int LineCount = 100;
    private const int LineLength = 40;

    private readonly TextShaper _shaper = new(0);
    private readonly TextShaper _shaperWithCache = new();
    private string[] _lines = [];
    private Font _font = null!;
    private UnicodeScript _script;
    private bool _isRightToLeft;

    [Params("Latin", "Arabic", "Devanagari", "Japanese")]
    public string Script { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        (var file, var words, _script, _isRightToLeft) = Script switch
        {
            "Latin" => (TestFonts.NotoSans, "The quick brown fox jumps over the lazy dog. Office, affine, To Wave.", UnicodeScript.Latin, false),
            "Arabic" => (TestFonts.Arabic, "السلام عليكم ورحمة الله وبركاته كيف حالك اليوم", UnicodeScript.Arabic, true),
            "Devanagari" => (TestFonts.Devanagari, "हिन्दी क्षत्रिय नमस्ते विद्या शक्ति प्रकाश", UnicodeScript.Devanagari, false),
            _ => (TestFonts.Japanese, "日本語 文字 東京 日本 国人 大文字 漢字 本文", UnicodeScript.Han, false),
        };
        _font = new Font(FontFace.Load(TestFonts.GetPath(file)), 16);

        var random = new Random(1);
        var list = words.Split(' ');
        _lines = new string[LineCount];
        for (var i = 0; i < _lines.Length; i++)
        {
            var line = "";
            while (line.Length < LineLength)
            {
                line += list[random.Next(list.Length)] + " ";
            }
            _lines[i] = line[..LineLength];
        }
        Cached();
    }

    [Benchmark(OperationsPerInvoke = LineCount * LineLength)]
    public long Shape() => ShapeAll(_shaper);

    [Benchmark(OperationsPerInvoke = LineCount * LineLength)]
    public long Cached() => ShapeAll(_shaperWithCache);

    private long ShapeAll(TextShaper shaper)
    {
        var width = 0L;
        foreach (var line in _lines)
        {
            width += shaper.Shape(line, 0, line.Length, _font, _isRightToLeft, _script, null).Width;
        }
        return width;
    }
}
