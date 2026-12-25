using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Layouts of a text that the builder knows, so that shaping comes from its cache. The time is for one layout.</summary>
[MemoryDiagnoser]
public class TextLayoutBenchmarks
{
    private readonly TextLayoutOptions _options = new() { MaxWidth = 400 };
    private readonly TextLayoutOptions _otherOptions = new() { MaxWidth = 401 };
    private TextLayoutBuilder _builder = null!;
    private TextLayoutBuilder _paragraph = null!;
    private TextLayout _layout = null!;
    private TextStyle _style = null!;
    private string _text = "";

    /// <summary>A label of 20 units in one line, and paragraphs of 1000 units.</summary>
    [Params("Label", "English", "Arabic", "Fallback")]
    public string Text { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var (file, words) = Text switch
        {
            "Arabic" => (TestFonts.Arabic, "السلام عليكم ورحمة الله وبركاته كيف حالك اليوم"),
            "Fallback" => (TestFonts.NotoSans, "The 日本語 fox السلام over שלום lazy 東京 dog."),
            _ => (TestFonts.NotoSans, "The quick brown fox jumps over the lazy dog. Office, affine, To Wave."),
        };
        _style = new TextStyle(new Font(FontFace.Load(TestFonts.GetPath(file)), 16));

        var random = new Random(1);
        var list = words.Split(' ');
        while (_text.Length < 1000)
        {
            _text += list[random.Next(list.Length)] + " ";
        }
        _text = _text[..(Text == "Label" ? 20 : 1000)];

        var fonts = FontCollection.FromFolder(TestFonts.Folder);
        _builder = new TextLayoutBuilder(fonts);
        _paragraph = new TextLayoutBuilder(fonts);
        _paragraph.Append(_text, _style);
        _layout = Build();
    }

    /// <summary>A text from the start, as an interface does that keeps nothing.</summary>
    [Benchmark]
    public TextLayout Build() => _builder.Clear().Append(_text, _style).Build(_options);

    /// <summary>The same text with another width, as when a window changes its size.</summary>
    [Benchmark(OperationsPerInvoke = 2)]
    public TextLayout ChangeWidth()
    {
        _paragraph.Build(_options);
        return _paragraph.Build(_otherOptions);
    }

    [Benchmark]
    public TextHit HitTest() => _layout.HitTest(new PointF64(_layout.Width / 2, _layout.Height / 2));

    [Benchmark]
    public RectF64 GetCaret() => _layout.GetCaret(new TextPosition(_text.Length / 2));
}
