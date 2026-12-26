using System.Numerics;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Layers whose finished picture is blurred, or gets other colors.</summary>
internal sealed class EffectsPage : Page
{
    private static readonly ColorMatrix[] s_matrices =
    [
        ColorMatrix.CreateSaturation(0),
        ColorMatrix.CreateSaturation(2),
        ColorMatrix.CreateBrightness(1.7),
        CreateTint(1.15f, 0.8f, 0.5f),
    ];

    // The alpha becomes 18 times as steep around 0.4, so a soft edge is hard again
    private static readonly ColorMatrix s_hardEdge = new([
        1, 0, 0, 0, 0,
        0, 1, 0, 0, 0,
        0, 0, 1, 0, 0,
        0, 0, 0, 18, -7]);

    private static readonly RectF64 s_sign = new(32, 344, 268, 442);

    private readonly TextLayout _word;
    private readonly TextLayout _icons;
    private readonly GeometryPath _tube;
    private readonly Picture _wall = CreateWall();
    private readonly Picture _captions = Captions.Create("Blur and colors", "`LayerOptions` blur the finished picture of a layer, and give it other colors",
        ("without a layer", 118, 188), ("`Blur = 4`", 306, 188), ("`Blur = 16`", 494, 188), ("`Blur = 16`, in a clip", 682, 188),
        ("`CreateSaturation(0)`", 118, 318), ("`CreateSaturation(2)`", 306, 318), ("`CreateBrightness(1.7)`", 494, 318), ("a matrix of its own", 682, 318),
        ("a glow: `Blur` and `TintColor`", 150, 450), ("drops: `Blur`, then a matrix", 359, 450), ("the shadow of a text", 526, 450), ("icons that are disabled", 693, 450));

    public EffectsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _word = builder.Append("Floating", new TextStyle(Fonts.GetDisplay(32, 800), Palette.Indigo)).Build();
        _icons = builder.Clear().Append("🚀🎨🌻", new TextStyle(new Font(Fonts.Emoji, 31))).Build();

        // The lines of a neon sign are the outlines of letters
        var sign = builder.Clear().Append("OPEN", new TextStyle(Fonts.GetDisplay(58, 500)) { LetterSpacing = 6 }).Build();
        _tube = new PathBuilder().AddGlyphs(sign.Runs[0].Glyphs!).Build();
        _tube = _tube.Transform(Matrix3x2F64.CreateTranslation(s_sign.Center - _tube.Bounds.Center));
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // A layer becomes larger by its blur, and a clip around it cuts it again
        DrawPhoto(recorder, SampleImages.City, 0, 84);
        using (recorder.Layer(new LayerOptions { Blur = 4 }))
        {
            DrawPhoto(recorder, SampleImages.City, 1, 84);
        }
        using (recorder.Layer(new LayerOptions { Blur = 16 }))
        {
            DrawPhoto(recorder, SampleImages.City, 2, 84);
        }
        using (recorder.Clip(GetCell(3, 84)))
        using (recorder.Layer(new LayerOptions { Blur = 16 }))
        {
            DrawPhoto(recorder, SampleImages.City, 3, 84);
        }

        for (var i = 0; i < s_matrices.Length; i++)
        {
            using (recorder.Layer(new LayerOptions { ColorMatrix = s_matrices[i] }))
            {
                DrawPhoto(recorder, SampleImages.Balloons, i, 214);
            }
        }

        // The light of a sign: the same lines three times, less and less blurred
        using (recorder.Clip(new RoundedRectF64(s_sign, 12)))
        {
            recorder.Draw(_wall);
            using (recorder.Layer(new LayerOptions { Blur = 40, TintColor = Palette.Pink, BlendMode = BlendMode.Plus }))
            {
                recorder.Stroke(_tube, new Stroke(12), Colors.Black);
            }
            using (recorder.Layer(new LayerOptions { Blur = 9, TintColor = Color.Parse("#ff3d8f"), BlendMode = BlendMode.Plus }))
            {
                StrokeOutside(recorder, _tube, new Stroke(3), Colors.Black);
            }
            StrokeOutside(recorder, _tube, new Stroke(2.2) { Join = LineJoin.Round }, Color.Parse("#ffe3ef"));
        }

        // The blur joins what is close to each other, and the matrix gives it an edge again
        DrawCard(recorder, GetCard(0));
        using (recorder.Layer(new LayerOptions { Blur = 10, ColorMatrix = s_hardEdge }))
        {
            recorder.FillEllipse(GetCircle(new(326, 402), 24), Palette.Indigo);
            recorder.FillEllipse(GetCircle(new(363, 389), 15), Palette.Sky);
            recorder.FillEllipse(GetCircle(new(386, 406), 12), Palette.Teal);
            recorder.FillEllipse(GetCircle(new(390, 377), 9), Palette.Teal);
            recorder.FillEllipse(GetCircle(new(412, 363), 8), Palette.Teal);
        }

        // The layer has only one color, and is drawn below the text
        DrawCard(recorder, GetCard(1));
        var place = new PointF64(526 - _word.Width / 2, 390 - _word.Height / 2);
        using (recorder.Layer(new LayerOptions { Blur = 9, TintColor = Palette.Ink.WithAlpha(0.5) }))
        {
            _word.Draw(recorder, new PointF64(place.X, place.Y + 10));
        }
        _word.Draw(recorder, place);

        DrawCard(recorder, GetCard(2));
        _icons.Draw(recorder, new PointF64(693 - _icons.Width / 2, 352));
        using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0.1), Opacity = 0.45 }))
        {
            _icons.Draw(recorder, new PointF64(693 - _icons.Width / 2, 393));
        }
    }

    private static void DrawPhoto(PictureRecorder recorder, Bitmap photo, int column, double top) => recorder.DrawImage(photo, GetCell(column, top), new ImageOptions { Source = new RectF64(0, 30, 720, 432) });

    private static RectF64 GetCell(int column, double top) => RectF64.FromSize(32 + column * 188, top, 172, 98);

    private static RectF64 GetCard(int index) => RectF64.FromSize(284 + index * 167, 344, 150, 98);

    // Each new number is the brightness of the pixel, with its own factor
    private static ColorMatrix CreateTint(float red, float green, float blue)
    {
        var brightness = new Vector4(0.2126f, 0.7152f, 0.0722f, 0);
        return new ColorMatrix(brightness * red, brightness * green, brightness * blue, Vector4.UnitW, Vector4.Zero);
    }

    private static Picture CreateWall()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_sign, Color.Parse("#120d1f"));
        var random = new Random(6);
        for (var row = 0; row < 9; row++)
        {
            for (var x = s_sign.Left - row % 2 * 15; x < s_sign.Right; x += 30)
            {
                var color = Color.Lerp(Color.Parse("#3b2540"), Color.Parse("#4d3049"), random.NextDouble());
                recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(x, 345 + row * 11.2, 28.4, 9.6), 1), color);
            }
        }
        recorder.FillRect(s_sign, new RadialGradient(s_sign.Center, 150, Colors.Black.WithAlpha(0), Colors.Black.WithAlpha(0.75)));
        return recorder.Finish();
    }
}
