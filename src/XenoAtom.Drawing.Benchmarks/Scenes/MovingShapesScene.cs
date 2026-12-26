using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>10,000 shapes that turn and move in each frame: circles, rounded rectangles, outlines, lines and stars.</summary>
internal sealed class MovingShapesScene : Scene
{
    private static readonly SceneColor s_background = new ColorRgba8(20, 22, 30);

    private readonly record struct Item(PointF64 Place, PointF64 Speed, double Turn, double Size, SceneColor Color);

    private Item[] _items = [];
    private GeometryPath _star = null!;

    public override string Name => "Moving shapes";

    public override bool MovesByItself => true;

    public override void Load(SceneCanvas canvas)
    {
        var random = new RandomNumbers(13);
        _items = new Item[10_000];
        for (var i = 0; i < _items.Length; i++)
        {
            var color = new ColorRgba8((byte)random.Next(60, 255), (byte)random.Next(60, 255), (byte)random.Next(60, 255), (byte)(i % 3 == 0 ? 160 : 255));
            _items[i] = new(new(random.Next(0, Width), random.Next(0, Height)), new(random.Next(-3, 3), random.Next(-3, 3)), random.Next(-0.05, 0.05), random.Next(8, 40), color);
        }
        var points = new PointF64[10];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
            points[i] = new((i % 2 == 0 ? 0.5 : 0.2) * cos, (i % 2 == 0 ? 0.5 : 0.2) * sin);
        }
        _star = new PathBuilder().AddPolygon(points).Build();
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_background, Matrix3x2F64.Identity);
        for (var i = 0; i < _items.Length; i++)
        {
            ref readonly var item = ref _items[i];
            var half = item.Size / 2;
            var box = new RectF64(-half, -half * 0.7, half, half * 0.7);
            var (sin, cos) = Math.SinCos(item.Turn * frame.Index);
            var matrix = new Matrix3x2F64(cos, sin, -sin, cos, Wrap(item.Place.X + item.Speed.X * frame.Index, Width), Wrap(item.Place.Y + item.Speed.Y * frame.Index, Height));
            switch (i % 5)
            {
                case 0:
                    canvas.FillEllipse(box, item.Color, matrix);
                    break;
                case 1:
                    canvas.FillRoundedRect(box, half * 0.2, item.Color, matrix);
                    break;
                case 2:
                    canvas.StrokeRoundedRect(box, half * 0.2, 2, item.Color, matrix);
                    break;
                case 3:
                    canvas.StrokeLine(new(-half, 0), new(half, 0), 2, item.Color, matrix);
                    break;
                default:
                    canvas.Fill(_star, item.Color, Matrix3x2F64.CreateScale(item.Size) * matrix);
                    break;
            }
        }
    }

    private static double Wrap(double value, double size) => value - Math.Floor(value / size) * size;
}
