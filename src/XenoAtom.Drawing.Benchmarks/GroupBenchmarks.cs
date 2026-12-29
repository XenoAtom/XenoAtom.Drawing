using BenchmarkDotNet.Attributes;

namespace XenoAtom.Drawing.Benchmarks;

/// <summary>Records buttons again and draws them into a window, as after a change in a group of controls. A button has four commands.</summary>
[MemoryDiagnoser]
public class GroupBenchmarks
{
    private readonly PictureRecorder _window = new();
    private readonly PictureRecorder _group = new();
    private readonly GeometryPath _icon = PathData.Create("Circle");

    [Params(1, 40)]
    public int Buttons { get; set; }

    /// <summary>Without drawing them: what both ways need.</summary>
    [Benchmark]
    public RectF64 Record()
    {
        _group.Clear();
        AddButtons();
        return _group.Bounds;
    }

    [Benchmark(Baseline = true)]
    public RectF64 DrawPicture()
    {
        _window.Clear();
        AddButtons();
        _window.Draw(_group.Finish(), Matrix3x2F64.CreateTranslation(20, 40));
        return _window.Bounds;
    }

    [Benchmark]
    public RectF64 DrawRecorder()
    {
        _window.Clear();
        _group.Clear();
        AddButtons();
        _window.Draw(_group, Matrix3x2F64.CreateTranslation(20, 40));
        return _window.Bounds;
    }

    private void AddButtons()
    {
        var stroke = new Stroke(1);
        for (var i = 0; i < Buttons; i++)
        {
            var box = new RectF64(0, i * 30, 80, i * 30 + 24);
            _group.FillRoundedRect(new(box, 4), Colors.SteelBlue);
            _group.StrokeRoundedRect(new(box, 4), stroke, Colors.Black);
            _group.Fill(_icon, Colors.White, Matrix3x2F64.CreateTranslation(4, box.Top + 4));
            _group.FillRect(new(30, box.Top + 10, 70, box.Top + 14), Colors.White);
        }
    }
}
