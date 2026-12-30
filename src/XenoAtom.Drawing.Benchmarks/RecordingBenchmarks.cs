using BenchmarkDotNet.Attributes;
using SkiaSharp;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Records 1000 rows of a list: a background, a rounded rectangle with a border, a line, and an icon that is a path.</summary>
[MemoryDiagnoser]
public class RecordingBenchmarks
{
    private const int Rows = 1000;

    private readonly PictureRecorder _recorder = new();
    private readonly PictureRecorder _last = new();
    private readonly GeometryPath _icon = PathData.Create("Circle");
    private readonly SKPictureRecorder _skiaRecorder = new();
    private readonly SKPath _skiaIcon = PathData.ToSkia(PathData.Create("Circle"));
    private readonly SKPaint _skiaFill = new() { IsAntialias = true, Color = SKColors.SteelBlue };
    private readonly SKPaint _skiaStroke = new() { IsAntialias = true, Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };

    [Benchmark(Baseline = true)]
    public RectF64 Record()
    {
        _recorder.Clear();
        AddRows();
        return _recorder.Bounds;
    }

    [GlobalSetup(Target = nameof(CompareWithTheLastOne))]
    public void SetupCompare()
    {
        Record();
        _last.Draw(_recorder);
    }

    /// <summary>Finds that all rows are the same as before.</summary>
    [Benchmark]
    public bool CompareWithTheLastOne() => _recorder.HasSameContent(_last);

    [Benchmark]
    public Picture RecordAndFinish()
    {
        AddRows();
        return _recorder.Finish();
    }

    [Benchmark]
    public float Skia()
    {
        var canvas = _skiaRecorder.BeginRecording(new(0, 0, 800, Rows * 40));
        for (var i = 0; i < Rows; i++)
        {
            var y = i * 40;
            canvas.DrawRect(0, y, 800, 40, _skiaFill);
            canvas.DrawRoundRect(new(4, y + 4, 200, y + 36), 6, 6, _skiaFill);
            canvas.DrawRoundRect(new(4, y + 4, 200, y + 36), 6, 6, _skiaStroke);
            canvas.DrawLine(0, y + 40, 800, y + 40, _skiaStroke);
            canvas.Save();
            canvas.Translate(210, y + 8);
            canvas.DrawPath(_skiaIcon, _skiaFill);
            canvas.Restore();
        }
        using var picture = _skiaRecorder.EndRecording();
        return picture.CullRect.Width;
    }

    private void AddRows()
    {
        var stroke = new Stroke(1);
        for (var i = 0; i < Rows; i++)
        {
            var y = i * 40;
            _recorder.FillRect(new(0, y, 800, y + 40), Colors.SteelBlue);
            _recorder.FillRoundedRect(new(new(4, y + 4, 200, y + 36), 6), Colors.SteelBlue);
            _recorder.StrokeRoundedRect(new(new(4, y + 4, 200, y + 36), 6), stroke, Colors.Black);
            _recorder.StrokeLine(new(0, y + 40), new(800, y + 40), stroke, Colors.Black);
            _recorder.Fill(_icon, Colors.SteelBlue, Matrix3x2F64.CreateTranslation(210, y + 8));
        }
    }
}
