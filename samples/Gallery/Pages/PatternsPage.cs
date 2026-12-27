using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>An image as a paint: repeated, mirrored and turned, for shapes, lines and letters.</summary>
internal sealed class PatternsPage : Page
{
    private static readonly RectF64 s_view = new(0, 0, 148, 138);
    private static readonly RectF64 s_tile = new(50, 45, 98, 93);

    private readonly ImagePattern[] _tiles;
    private readonly ImagePattern _paper;
    private readonly ImagePattern _stripes;
    private readonly ImagePattern _fruit;
    private readonly ImagePattern _border;
    private readonly GeometryPath _cane = new PathBuilder().MoveTo(new(302, 420)).LineTo(new(302, 344)).ArcAround(new(326, 344), 24, Math.PI, Math.PI).LineTo(new(350, 356)).Build();
    private readonly GeometryPath _bow = GeometryPath.Parse("M0 0C-10-26-40-30-40-14C-40 0-14 2 0 0C14 2 40 0 40-14C40-30 10-26 0 0Z");
    private readonly GeometryPath _word;

    private readonly Picture _captions = Captions.Create("Patterns", "An image can paint a shape, a line or a text, once or again and again",
        ("`ImageTile.Clamp`", 118, 246), ("`ImageTile.Repeat`", 306, 246), ("`ImageTile.Mirror`", 494, 246), ("`ImageTile.None`", 682, 246),
        ("`Transform`: small and turned", 118, 446), ("along a line", 306, 446), ("a `PictureImage` in a text", 494, 446), ("`TileX` repeats, `TileY` mirrors", 682, 446));

    public PatternsPage()
    {
        var bird = CreateBird();
        ImageTile[] tiles = [ImageTile.Clamp, ImageTile.Repeat, ImageTile.Mirror, ImageTile.None];
        _tiles = Array.ConvertAll(tiles, tile => new ImagePattern(bird) { TileX = tile, TileY = tile, Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 0, 96, 96), s_tile) });

        // The images have three pixels for a unit. The matrix says how large they are, and turns them
        _paper = CreateRepeated(CreateDots(), Matrix3x2F64.CreateScale(1 / 3.0) * Matrix3x2F64.CreateRotation(0.5));
        _stripes = CreateRepeated(CreateStripe(), Matrix3x2F64.CreateScale(1 / 3.0) * Matrix3x2F64.CreateRotation(-0.7));
        _fruit = CreateRepeated(CreateFruit(), Matrix3x2F64.CreateScale(1 / 3.0));
        _border = new ImagePattern(CreateWave()) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Transform = Matrix3x2F64.CreateScale(1 / 3.0) * Matrix3x2F64.CreateTranslation(608, 296) };

        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        var layout = builder.Append("YUM", new TextStyle(Fonts.GetDisplay(80, 900))).Build();
        var word = new PathBuilder().AddGlyphs(layout.Runs[0].Glyphs!).Build();
        _word = word.Transform(Matrix3x2F64.CreateFromRects(word.Bounds, new RectF64(424, 320, 564, 406)));
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 8; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 4 * 188, 84 + i / 4 * 200, 172, 186));
        }
        recorder.Draw(_captions);

        // The frame is where the image is. The mode says what is around it
        for (var i = 0; i < _tiles.Length; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(44 + i * 188, 96);
            recorder.FillRoundedRect(new RoundedRectF64(s_view, 8), Color.Parse("#eef0f8"), place);
            recorder.FillRoundedRect(new RoundedRectF64(s_view, 8), _tiles[i], place);
            recorder.StrokeRect(s_tile, new Stroke(1.5), Palette.Ink, place);
        }

        // A present
        var box = new RectF64(60, 336, 176, 426);
        recorder.FillRoundedRect(new RoundedRectF64(box, 5), _paper);
        recorder.FillRect(new RectF64(110, 336, 126, 426), Palette.Amber);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(54, 326, 182, 346), 4), _paper);
        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(54, 326, 182, 346), 4), Palette.Ink.WithAlpha(0.12));
        recorder.FillRect(new RectF64(110, 326, 126, 346), Color.Parse("#ffc45e"));
        recorder.Fill(_bow, Palette.Amber, Matrix3x2F64.CreateTranslation(118, 327));
        recorder.FillEllipse(GetCircle(new(118, 324), 6), Color.Parse("#e8940f"));

        // A sweet
        recorder.Stroke(_cane, new Stroke(21) { Cap = LineCap.Round }, Color.Parse("#d8dcea"));
        recorder.Stroke(_cane, new Stroke(19) { Cap = LineCap.Round }, _stripes);
        recorder.Stroke(_cane, new Stroke(4) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.45), Matrix3x2F64.CreateTranslation(-4, -3));

        recorder.Fill(_word, _fruit);
        StrokeOutside(recorder, _word, new Stroke(2) { Join = LineJoin.Round }, Color.Parse("#c9314b"));

        recorder.FillRoundedRect(new RoundedRectF64(new RectF64(608, 296, 756, 434), 8), _border);
    }

    private static ImagePattern CreateRepeated(ImageSource image, Matrix3x2F64 transform) => new(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = transform };

    private static Bitmap CreateBird()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 96, 96), Palette.Sky);
        recorder.FillRect(new RectF64(0, 74, 96, 96), Palette.Teal);
        recorder.FillEllipse(RectF64.FromSize(68, 8, 20, 20), Palette.Amber);
        recorder.Fill(GeometryPath.Parse("M14 40 34 46C40 30 58 28 66 38L80 42 67 48C66 66 40 70 30 58Z"), Colors.White);
        recorder.Fill(GeometryPath.Parse("M36 50C44 44 54 46 58 52C52 60 42 60 36 50Z"), Color.Parse("#c9d6f2"));
        recorder.FillEllipse(RectF64.FromSize(58, 37, 5, 5), Palette.Ink);
        recorder.StrokeLine(new(46, 64), new(46, 75), new Stroke(3), Palette.Coral);
        recorder.StrokeLine(new(53, 63), new(53, 75), new Stroke(3), Palette.Coral);
        return recorder.ToBitmap(new(96, 96));
    }

    private static Bitmap CreateDots()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 48, 48), Palette.Coral);
        recorder.FillEllipse(GetCircle(new(12, 12), 7), Color.Parse("#fff3dc"));
        recorder.FillEllipse(GetCircle(new(36, 36), 7), Color.Parse("#fff3dc"));
        return recorder.ToBitmap(new(48, 48));
    }

    private static Bitmap CreateStripe()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 48, 48), Colors.White);
        recorder.FillRect(new RectF64(0, 0, 22, 48), Color.Parse("#e5394f"));
        recorder.FillRect(new RectF64(32, 0, 37, 48), Palette.Teal);
        return recorder.ToBitmap(new(48, 48));
    }

    // The renderer draws this picture once, and then it is an image. So it never has to go through a bitmap
    private static PictureImage CreateFruit()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 72, 72), Color.Parse("#ffe9ee"));
        var leaf = GeometryPath.Parse("M0 0C2-9 10-12 17-10C15-3 8 1 0 0Z");
        (double X, double Y, double Size, Color Color)[] fruits = [(18, 22, 13, Color.Parse("#e5394f")), (54, 22, 11, Palette.Amber), (36, 56, 13, Color.Parse("#7a4fd0")), (0, 58, 9, Palette.Coral), (72, 58, 9, Palette.Coral)];
        foreach (var (x, y, size, color) in fruits)
        {
            recorder.FillEllipse(GetCircle(new(x, y), size), color);
            recorder.FillEllipse(GetCircle(new(x - size * 0.35, y - size * 0.35), size * 0.25), Colors.White.WithAlpha(0.7));
            recorder.Fill(leaf, Color.Parse("#3aa65a"), Matrix3x2F64.CreateScale(size / 13) * Matrix3x2F64.CreateTranslation(x, y - size + 2));
        }
        return new PictureImage(recorder.Finish(), new RectF64(0, 0, 72, 72), new(72, 72));
    }

    private static Bitmap CreateWave()
    {
        // Half of a tile. The other half is its mirror image
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 90, 69), Color.Parse("#14305e"));
        Color[] colors = [Palette.Teal, Palette.Sky, Color.Parse("#fff3dc"), Palette.Coral, Palette.Amber];
        for (var i = 0; i < colors.Length; i++)
        {
            recorder.FillEllipse(GetCircle(new(45, 69), 62 - i * 12), colors[i]);
        }
        recorder.FillEllipse(GetCircle(new(0, 0), 22), Palette.Coral);
        recorder.FillEllipse(GetCircle(new(90, 0), 22), Palette.Coral);
        recorder.FillEllipse(GetCircle(new(0, 0), 11), Color.Parse("#fff3dc"));
        recorder.FillEllipse(GetCircle(new(90, 0), 11), Color.Parse("#fff3dc"));
        return recorder.ToBitmap(new(90, 69));
    }
}
