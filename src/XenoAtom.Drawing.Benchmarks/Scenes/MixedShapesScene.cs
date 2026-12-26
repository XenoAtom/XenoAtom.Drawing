using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>Which things that a page rarely has are among common shapes.</summary>
internal enum RareThings
{
    /// <summary>None. This is the time that the other frames should have too.</summary>
    None,

    /// <summary>An opaque image that is repeated below everything.</summary>
    Ground,

    /// <summary>A clip by a path around a fifth of the shapes, as around a card with its content.</summary>
    Clip,

    /// <summary>One small thing after every ten common shapes. Each time, a renderer may have to change what the GPU runs.</summary>
    Often,
}

/// <summary>
/// 10,000 common shapes that turn and move in each frame: images, gradients, circles, rounded rectangles, outlines and stars. The GPU can need more for the
/// rare things among them, and the question is whether the common shapes then get slower too.
/// </summary>
/// <param name="rareThings">The rare things. Without them, a common shape is in their place.</param>
internal sealed class MixedShapesScene(RareThings rareThings) : Scene
{
    private const int CardStart = 4000;
    private const int CardEnd = 6000;
    private const double RareSize = 24;

    private static readonly SceneColor s_background = new ColorRgba8(236, 238, 242);
    private static readonly SceneColor s_card = new ColorRgba8(250, 250, 252);
    private static readonly RectF64 s_cardBox = new(700, 400, 2300, 1600);

    private readonly record struct Item(PointF64 Place, PointF64 Speed, double Turn, double Size, SceneColor Color);

    private readonly Bitmap[] _images = new Bitmap[8];
    private readonly LinearGradient[] _gradients = new LinearGradient[8];
    private Item[] _items = [];
    private GeometryPath _star = null!;
    private GeometryPath _cardOutline = null!;
    private ImagePattern _ground = null!;
    private ImagePattern _tiles = null!;
    private ImagePattern _cubic = null!;
    private LinearGradient _stripes = null!;

    public override string Name => rareThings switch
    {
        RareThings.None => "Mixed shapes",
        RareThings.Ground => "Mixed, repeated ground",
        RareThings.Clip => "Mixed, clip by a path",
        _ => "Mixed, often a rare thing",
    };

    public override IReadOnlyList<FrameKind> Kinds => [FrameKind.Changed];

    public override bool MovesByItself => true;

    public override void Load(SceneCanvas canvas)
    {
        var random = new RandomNumbers(29);
        _items = new Item[10_000];
        for (var i = 0; i < _items.Length; i++)
        {
            var color = new ColorRgba8((byte)random.Next(40, 230), (byte)random.Next(40, 230), (byte)random.Next(40, 230), (byte)(i % 3 == 0 ? 160 : 255));
            _items[i] = new(new(random.Next(0, 1), random.Next(0, 1)), new(random.Next(-3, 3), random.Next(-3, 3)), random.Next(-0.05, 0.05), random.Next(12, 48), color);
        }
        for (var i = 0; i < _images.Length; i++)
        {
            _images[i] = SceneImages.CreatePhoto(40 + i, 64, 48);
            _gradients[i] = new LinearGradient(new(-20, 0), new(20, 10), _items[i].Color.Srgb, _items[i + 8].Color.Srgb) { Interpolation = ColorInterpolation.EncodedSrgb };
        }
        var points = new PointF64[10];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
            points[i] = new((i % 2 == 0 ? 0.5 : 0.2) * cos, (i % 2 == 0 ? 0.5 : 0.2) * sin);
        }
        _star = new PathBuilder().AddPolygon(points).Build();
        var (left, top, right, bottom) = (s_cardBox.Left, s_cardBox.Top, s_cardBox.Right, s_cardBox.Bottom);
        _cardOutline = new PathBuilder().MoveTo(new(left, top)).LineTo(new(right, top)).LineTo(new(right, bottom - 60)).CubicTo(new(right - 500, bottom + 60), new(left + 500, bottom - 180), new(left, bottom)).Close().Build();
        _ground = new ImagePattern(SceneImages.CreatePhoto(50, 96, 64)) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat };
        _tiles = new ImagePattern(SceneImages.CreateTile(1, 8, 0.9)) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat };
        _cubic = new ImagePattern(SceneImages.CreatePhoto(1, 16, 16)) { Filter = ImageFilter.Cubic, Transform = Matrix3x2F64.CreateScale(RareSize / 16) };
        _stripes = new LinearGradient(new(0, 0), new(6, 6), [new(0, Colors.Teal), new(0.5, Colors.Teal), new(0.5, Colors.Gold), new(1, Colors.Gold)]) { Spread = GradientSpread.Repeat, Interpolation = ColorInterpolation.EncodedSrgb };
    }

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        var identity = Matrix3x2F64.Identity;
        if (rareThings == RareThings.Ground)
        {
            canvas.FillTiles(new(0, 0, Width, Height), _ground, identity);
        }
        else
        {
            canvas.FillRect(new(0, 0, Width, Height), s_background, identity);
        }
        for (var i = 0; i < _items.Length; i++)
        {
            if (i == CardStart)
            {
                if (rareThings == RareThings.Clip)
                {
                    canvas.BeginClip(_cardOutline, identity);
                }
                canvas.FillRect(s_cardBox, s_card, identity);
            }
            ref readonly var item = ref _items[i];
            var place = i is >= CardStart and < CardEnd ? s_cardBox : new RectF64(0, 0, Width, Height);
            var (sin, cos) = Math.SinCos(item.Turn * frame.Index);
            var (x, y) = (Wrap(item.Place.X * place.Width + item.Speed.X * frame.Index, place.Width), Wrap(item.Place.Y * place.Height + item.Speed.Y * frame.Index, place.Height));
            var matrix = new Matrix3x2F64(cos, sin, -sin, cos, place.Left + x, place.Top + y);
            DrawShape(canvas, i, item, matrix);
            if (i % 10 == 9)
            {
                DrawRareThing(canvas, i / 10, item.Color, matrix);
            }
            if (i == CardEnd - 1 && rareThings == RareThings.Clip)
            {
                canvas.EndClip();
            }
        }
    }

    private void DrawShape(SceneCanvas canvas, int index, in Item item, in Matrix3x2F64 matrix)
    {
        var half = item.Size / 2;
        var box = new RectF64(-half, -half * 0.75, half, half * 0.75);
        switch (index % 6)
        {
            case 0:
                canvas.DrawImage(_images[index / 6 % _images.Length], box, matrix);
                break;
            case 1:
                canvas.FillRoundedRect(box, half * 0.2, _gradients[index / 6 % _gradients.Length], matrix);
                break;
            case 2:
                canvas.FillEllipse(box, item.Color, matrix);
                break;
            case 3:
                canvas.FillRoundedRect(box, half * 0.2, item.Color, matrix);
                break;
            case 4:
                canvas.StrokeRoundedRect(box, half * 0.2, 2, item.Color, matrix);
                break;
            default:
                canvas.Fill(_star, item.Color, Matrix3x2F64.CreateScale(item.Size) * matrix);
                break;
        }
    }

    private void DrawRareThing(SceneCanvas canvas, int index, in SceneColor color, in Matrix3x2F64 matrix)
    {
        var box = new RectF64(0, 0, RareSize, RareSize);
        switch (rareThings == RareThings.Often ? index % 5 : -1)
        {
            case 0:
                canvas.FillTiles(box, _tiles, matrix);
                break;
            case 1:
                canvas.FillTiles(box, _cubic, matrix);
                break;
            case 2:
                canvas.FillRoundedRect(box, 3, _stripes, matrix);
                break;
            case 3:
                canvas.BeginClipOut(new(6, 6, RareSize - 6, RareSize - 6), 3, matrix);
                canvas.FillRoundedRect(box, 3, color, matrix);
                canvas.EndClip();
                break;
            case 4:
                canvas.BeginClip(_star, Matrix3x2F64.CreateScale(RareSize) * matrix);
                canvas.FillRoundedRect(new(-RareSize / 2, -RareSize / 2, RareSize / 2, RareSize / 2), 3, color, matrix);
                canvas.EndClip();
                break;
            default:
                canvas.FillRoundedRect(box, 3, color, matrix);
                break;
        }
    }

    private static double Wrap(double value, double size) => value - Math.Floor(value / size) * size;
}
