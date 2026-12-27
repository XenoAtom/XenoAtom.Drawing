using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>What CSS, SVG and a canvas also need: borders, icons in one color, sharp edges, lines that keep their width, and paths that move.</summary>
internal sealed class WebShapesPage : Page
{
    private readonly RoundedRectF64 _outer = new(new RectF64(46, 104, 190, 224), 30);
    private readonly RoundedRectF64 _inner;

    private readonly Bitmap _frame = CreateFrame();
    private readonly ImagePattern _topEdge;
    private readonly ImagePattern _leftEdge;
    private readonly Bitmap _icon = CreateIcon();
    private readonly Bitmap _building = CreateBuilding();

    private readonly GeometryPath _paw = GeometryPath.Parse("M0 6C16 6 34 26 30 42C26 56 10 46 0 46C-10 46-26 56-30 42C-34 26-16 6 0 6Z");
    private readonly GeometryPath _toe = new PathBuilder().AddEllipse(new RectF64(-11, -16, 11, 16)).Build();
    private readonly Bitmap[] _edges = [CreateEdges(isSharp: false), CreateEdges(isSharp: true)];
    private readonly PathBuilder _wave = new();

    private readonly Picture _captions = Captions.Create("Borders, icons and edges", "What a browser also needs: the same picture as with CSS, SVG or a canvas",
        ("a border with four widths", 118, 246), ("`Source`: edges that repeat", 306, 246), ("`TintColor`: one white icon", 494, 246), ("`Nearest`", 640, 246), ("`Pixelated`", 724, 246),
        ("several shapes as one clip", 118, 446), ("without and with `SharpEdges`", 306, 446), ("lines that keep their width", 494, 446), ("a `PathBuilder` that moves", 682, 446));

    public WebShapesPage()
    {
        _inner = _outer.Deflate(new InsetsF64(18, 4, 4, 4));

        // The image has 3 × 3 parts of 30 pixels, which are 24 units large here
        var place = new RectF64(230, 98, 382, 230);
        _topEdge = new ImagePattern(_frame) { Source = new RectF64(30, 0, 60, 30), TileX = ImageTile.Repeat, Transform = Matrix3x2F64.CreateFromRects(new RectF64(30, 0, 60, 30), RectF64.FromSize(place.Left + 24, place.Top, 26, 24)) };
        _leftEdge = new ImagePattern(_frame) { Source = new RectF64(0, 30, 30, 60), TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateFromRects(new RectF64(0, 30, 30, 60), RectF64.FromSize(place.Left, place.Top + 24, 24, 28)) };
    }

    public override bool IsAnimated => true;

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 8; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i % 4 * 188, 84 + i / 4 * 200, 172, 186));
        }
        recorder.Draw(_captions);

        // border-width: 4px 4px 4px 18px
        recorder.FillRoundedRect(_inner, Color.Parse("#eefaf9"));
        using (recorder.ClipOut(_inner))
        {
            recorder.FillRoundedRect(_outer, Palette.Teal);
        }
        for (var i = 0; i < 4; i++)
        {
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(80, 130 + i * 18, i == 3 ? 46 : 88, 6), 3), Palette.Teal.WithAlpha(0.35));
        }

        DrawImageBorder(recorder, new RectF64(230, 98, 382, 230));

        // The colors come at the drawing. The image stays the same
        for (var i = 0; i < 9; i++)
        {
            var color = Palette.Hues[i * 24 / 9].Color;
            recorder.DrawImage(_icon, RectF64.FromSize(425 + i % 3 * 47, 98 + i / 3 * 47, 44, 44), new ImageOptions { TintColor = color, Filter = ImageFilter.LinearMipmap });
        }

        // Each pixel is 1.3 units large. The nearest one alone makes some windows larger than others
        recorder.DrawImage(_building, RectF64.FromSize(603, 98, 74.1, 135.2), new ImageOptions { Filter = ImageFilter.Nearest });
        recorder.DrawImage(_building, RectF64.FromSize(687, 98, 74.1, 135.2), new ImageOptions { Filter = ImageFilter.Pixelated });

        ReadOnlySpan<ClipShape> paw =
        [
            new(_paw) { Transform = Matrix3x2F64.CreateScale(1.25) * Matrix3x2F64.CreateTranslation(118, 364) },
            new(_toe) { Transform = Matrix3x2F64.CreateRotation(-0.5) * Matrix3x2F64.CreateTranslation(70, 362) },
            new(_toe) { Transform = Matrix3x2F64.CreateScale(1.15) * Matrix3x2F64.CreateRotation(-0.12) * Matrix3x2F64.CreateTranslation(99, 326) },
            new(_toe) { Transform = Matrix3x2F64.CreateScale(1.15) * Matrix3x2F64.CreateRotation(0.12) * Matrix3x2F64.CreateTranslation(137, 326) },
            new(_toe) { Transform = Matrix3x2F64.CreateRotation(0.5) * Matrix3x2F64.CreateTranslation(166, 362) },
        ];
        using (recorder.Clip(paw))
        {
            recorder.DrawImage(SampleImages.Dunes, RectF64.FromSize(8, 296, 219, 146));
        }

        // The pixels of two small pictures, enlarged
        for (var i = 0; i < 2; i++)
        {
            recorder.DrawImage(_edges[i], RectF64.FromSize(232 + i * 76, 302, 72, 126), new ImageOptions { Filter = ImageFilter.Nearest });
        }

        // The matrix of the path makes the van larger, and not its lines
        ReadOnlySpan<(double Scale, double Y)> vans = [(0.5, 310), (0.95, 346), (1.6, 405)];
        foreach (var (scale, y) in vans)
        {
            recorder.Stroke(Scenery.VanBody, Matrix3x2F64.CreateScale(scale) * Matrix3x2F64.CreateTranslation(494, y), new Stroke(2.5) { Join = LineJoin.Round }, Palette.Indigo);
        }

        DrawWaves(recorder, new RoundedRectF64(new RectF64(608, 296, 756, 434), 10), seconds);
    }

    private void DrawImageBorder(PictureRecorder recorder, RectF64 border)
    {
        // The corners are drawn once, and the edges repeat a part of the image
        for (var i = 0; i < 4; i++)
        {
            var (x, y) = (i % 2, i / 2);
            recorder.DrawImage(_frame, RectF64.FromSize(x == 0 ? border.Left : border.Right - 24, y == 0 ? border.Top : border.Bottom - 24, 24, 24), new ImageOptions { Source = RectF64.FromSize(x * 60, y * 60, 30, 30) });
        }

        // A matrix moves a pattern with its shape
        var edge = new RectF64(border.Left + 24, border.Top, border.Right - 24, border.Top + 24);
        recorder.FillRect(edge, _topEdge);
        recorder.FillRect(edge, _topEdge, Matrix3x2F64.CreateTranslation(0, border.Height - 24));
        edge = new RectF64(border.Left, border.Top + 24, border.Left + 24, border.Bottom - 24);
        recorder.FillRect(edge, _leftEdge);
        recorder.FillRect(edge, _leftEdge, Matrix3x2F64.CreateTranslation(border.Width - 24, 0));
        recorder.FillEllipse(GetCircle(border.Center, 26), Palette.Amber);
        recorder.FillEllipse(GetCircle(border.Center, 18), Color.Parse("#ffc85f"));
    }

    // Other points in each frame. The recorder copies them, so nothing is allocated
    private void DrawWaves(PictureRecorder recorder, in RoundedRectF64 view, double seconds)
    {
        using (recorder.Clip(view))
        {
            recorder.FillRect(view.Rect, Color.Parse("#dff1ff"));
            ReadOnlySpan<Color> colors = [Palette.Sky.WithAlpha(0.45), Palette.Sky.WithAlpha(0.7), Palette.Indigo];
            for (var i = 0; i < colors.Length; i++)
            {
                _wave.Clear().MoveTo(view.Rect.BottomLeft);
                for (var x = 0; x <= 37; x++)
                {
                    var height = Math.Sin(x * 0.19 + i * 1.9 + seconds * (1.4 - i * 0.3)) * 13 + Math.Sin(x * 0.43 - i * 2.3 - seconds * 2) * 4;
                    _wave.LineTo(new(view.Rect.Left + x * 4, view.Rect.Top + 46 + i * 30 - height));
                }
                recorder.Fill(_wave.LineTo(view.Rect.BottomRight), colors[i]);
            }
        }
    }

    // As the picture that explains border-image in many guides: a circle at each corner, and diamonds between them
    private static Bitmap CreateFrame()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 9; i++)
        {
            var center = new PointF64(15 + i % 3 * 30, 15 + i / 3 * 30);
            if (i is 0 or 2 or 6 or 8)
            {
                recorder.FillEllipse(GetCircle(center, 14), Palette.Coral);
                recorder.FillEllipse(GetCircle(center, 7), Color.Parse("#fff3dc"));
            }
            else if (i != 4)
            {
                recorder.Fill(new PathBuilder().AddPolygon(new(center.X, center.Y - 13), new(center.X + 13, center.Y), new(center.X, center.Y + 13), new(center.X - 13, center.Y)).Build(), Palette.Amber);
            }
        }
        return recorder.ToBitmap(new(90, 90));
    }

    private static Bitmap CreateIcon()
    {
        var recorder = new PictureRecorder();
        var bell = GeometryPath.Parse("M32 6C44 6 50 15 50 27C50 40 54 43 57 47C58 49 57 51 55 51H9C7 51 6 49 7 47C10 43 14 40 14 27C14 15 20 6 32 6Z");
        recorder.Fill(bell, Colors.White);
        recorder.Stroke(new PathBuilder().ArcAround(new(32, 53), 7, 0.25, Math.PI - 0.5).Build(), new Stroke(4) { Cap = LineCap.Round }, Colors.White);
        recorder.StrokeLine(new(32, 4), new(32, 8), new Stroke(5) { Cap = LineCap.Round }, Colors.White);
        return recorder.ToBitmap(new(128, 128), new RenderOptions { Transform = Matrix3x2F64.CreateScale(2) });
    }

    /// <summary>Draws a house with 57 × 104 pixels, where windows and walls are one pixel wide.</summary>
    private static Bitmap CreateBuilding()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 57, 104), Color.Parse("#16204a"));
        recorder.FillRect(new RectF64(8, 16, 49, 104), Color.Parse("#2b3a78"));
        recorder.FillRect(new RectF64(28, 4, 29, 16), Color.Parse("#8f9be0"));
        for (var y = 20; y < 92; y += 2)
        {
            for (var x = 12; x < 45; x += 2)
            {
                recorder.FillRect(RectF64.FromSize(x, y, 1, 1), (x * 7 + y * 13) % 11 < 4 ? Palette.Amber : Color.Parse("#6f7fd0"));
            }
        }
        return recorder.ToBitmap(new(57, 104));
    }

    private static Bitmap CreateEdges(bool isSharp)
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new RectF64(0, 0, 24, 42), Color.Parse("#eef0f8"));
        using (isSharp ? recorder.SharpEdges() : default)
        {
            recorder.FillEllipse(GetCircle(new(12, 11), 8.75), Palette.Pink);
            for (var i = 0; i < 4; i++)
            {
                recorder.StrokeLine(new(2, 24.3 + i * 4.4), new(22, 24.3 + i * 4.4), new Stroke(1), Palette.Ink);
            }
        }
        return recorder.ToBitmap(new(24, 42));
    }
}
