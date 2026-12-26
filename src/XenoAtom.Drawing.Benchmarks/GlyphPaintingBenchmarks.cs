using BenchmarkDotNet.Attributes;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Text.Tests;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>One emoji of a color font, given to a painter that draws nothing. The time is what the font needs.</summary>
[MemoryDiagnoser]
public class GlyphPaintingBenchmarks
{
    private readonly Counter _painter = new();
    private FontFace _face = null!;
    private GlyphSource _source = null!;
    private uint _glyph;

    /// <summary>Layers with one color each, a graph with gradients, and a bitmap of 136 x 128 pixels. The first two have as many outlines.</summary>
    [Params("Layers", "Graph", "Bitmap")]
    public string Kind { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var data = File.ReadAllBytes(TestFonts.GetPath(Kind == "Bitmap" ? TestFonts.EmojiBitmaps : TestFonts.EmojiLayers));
        Load(data);
        Paint();
        if (Kind == "Layers")
        {
            var layers = Enumerable.Range(1, _face.GlyphCount - 1).Where(glyph => _source.GetKind((uint)glyph) == GlyphKind.Outline).Take(_painter.Outlines).Select(glyph => (glyph, 0));
            data = FontBuilder.WithTable(data, "COLR", ColorTables.CreateLayers((int)_glyph, [.. layers]));
            Load(FontBuilder.WithTable(data, "CPAL", ColorTables.CreatePalettes([new ColorRgba8(250, 200, 20)])));
        }

        (_painter.Calls, _painter.Outlines, _painter.Points) = (0, 0, 0);
        if (!Paint())
        {
            throw new InvalidOperationException("The emoji is not a painting.");
        }
        Console.WriteLine($"// {Kind}: {_painter.Calls} calls, {_painter.Outlines} outlines with {_painter.Points} points");
    }

    /// <summary>What a renderer does once for each emoji, to record it. The bounds are known already.</summary>
    [Benchmark]
    public bool Paint() => _source.TryPaint(_glyph, _painter);

    private void Load(byte[] data)
    {
        _face = FontFace.Load(data);
        using var builder = new TextLayoutBuilder(FontCollection.FromFaces([]));
        var glyphs = builder.Append("😀", new TextStyle(new Font(_face, 16))).Build().Runs[0].Glyphs!;
        (_source, _glyph) = (glyphs.Source, glyphs.Glyphs[0]);
    }

    private sealed class Counter : IGlyphPainter
    {
        public int Calls;
        public int Outlines;
        public int Points;

        public void PushTransform(in Matrix3x2F64 transform) => Calls++;

        public void PopTransform() => Calls++;

        public void PushClip(GeometryPath outline)
        {
            Calls++;
            Outlines++;
            Points += outline.Points.Length;
        }

        public void PushClip(RectF64 rect) => Calls++;

        public void PopClip() => Calls++;

        public void PushGroup() => Calls++;

        public void PopGroup(BlendMode mode) => Calls++;

        public void Fill(GlyphColor color) => Calls++;

        public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors) => Calls++;

        public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors) => Calls++;

        public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors) => Calls++;

        public void DrawBitmap(in GlyphBitmap bitmap) => Calls++;
    }
}
