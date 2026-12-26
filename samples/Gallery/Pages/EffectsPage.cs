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
        ColorMatrix.CreateBrightness(2),
        CreateTint(1.15f, 0.8f, 0.5f),
    ];

    // The alpha becomes 18 times as steep around 0.4, so a soft edge is hard again
    private static readonly ColorMatrix s_hardEdge = new([
        1, 0, 0, 0, 0,
        0, 1, 0, 0, 0,
        0, 0, 1, 0, 0,
        0, 0, 0, 18, -7]);

    private readonly Bitmap _photo = SampleImages.Landscape;
    private readonly GeometryPath _heart = GeometryPath.Parse("M12 21.4 10.6 20C5.4 15.4 2 12.3 2 8.5 2 5.4 4.4 3 7.5 3c1.7 0 3.4.8 4.5 2.1C13.1 3.8 14.8 3 16.5 3 19.6 3 22 5.4 22 8.5c0 3.8-3.4 6.9-8.6 11.5z");
    private readonly TextLayout _word;
    private readonly TextLayout _icons;
    private readonly Picture _captions = Captions.Create("Blur and colors",
        ("Without a layer", 112, 188), ("Blur 4", 304, 188), ("Blur 16", 496, 188), ("Blur 16, in a clip", 688, 188),
        ("CreateSaturation(0)", 112, 332), ("CreateSaturation(2)", 304, 332), ("CreateBrightness(2)", 496, 332), ("A matrix of its own", 688, 332),
        ("The shadow of a text: Blur and TintColor", 160, 456), ("A glow", 312, 456), ("Drops: Blur and alpha", 408, 456), ("Icons that are disabled: ColorMatrix and Opacity", 624, 456));

    public EffectsPage()
    {
        using var builder = new TextLayoutBuilder(Fonts.Fallback);
        _word = builder.Append("Shadow", new TextStyle(Fonts.GetSans(56, 800), Colors.MediumSlateBlue)).Build();
        _icons = builder.Clear().Append("😀❤️👍", new TextStyle(new Font(Fonts.Emoji, 36))).Build();
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // A layer becomes larger by its blur, and a clip around it cuts it again
        DrawPhoto(recorder, 0, 76);
        using (recorder.Layer(new LayerOptions { Blur = 4 }))
        {
            DrawPhoto(recorder, 1, 76);
        }
        using (recorder.Layer(new LayerOptions { Blur = 16 }))
        {
            DrawPhoto(recorder, 2, 76);
        }
        using (recorder.Clip(GetCell(3, 76)))
        using (recorder.Layer(new LayerOptions { Blur = 16 }))
        {
            DrawPhoto(recorder, 3, 76);
        }

        for (var i = 0; i < s_matrices.Length; i++)
        {
            using (recorder.Layer(new LayerOptions { ColorMatrix = s_matrices[i] }))
            {
                DrawPhoto(recorder, i, 220);
            }
        }

        // The layer has only one color, and is drawn below the text
        var place = new PointF64(160 - _word.Width / 2, 404 - _word.Height / 2);
        using (recorder.Layer(new LayerOptions { Blur = 8, TintColor = Colors.Black.WithAlpha(0.6) }))
        {
            _word.Draw(recorder, new PointF64(place.X + 2, place.Y + 5));
        }
        _word.Draw(recorder, place);

        // A heart of 24 × 24 units, three times as large. The matrix is not around the layer, so it does not change the blur
        var heart = Matrix3x2F64.CreateScale(3) * Matrix3x2F64.CreateTranslation(276, 368);
        using (recorder.Layer(new LayerOptions { Blur = 24, TintColor = Colors.DeepPink }))
        {
            recorder.Fill(_heart, Colors.Black, heart);
        }
        recorder.Fill(_heart, Colors.HotPink, heart);

        // The blur joins two circles that are close to each other, and the matrix gives them an edge again
        using (recorder.Layer(new LayerOptions { Blur = 16, ColorMatrix = s_hardEdge }))
        {
            var way = 30 + 12 * Math.Sin(seconds * 1.5);
            recorder.FillEllipse(RectF64.FromSize(396 - 24, 404 - 24, 48, 48), Colors.DeepSkyBlue);
            recorder.FillEllipse(RectF64.FromSize(396 + way - 14, 404 - 14, 28, 28), Colors.DeepSkyBlue);
        }

        _icons.Draw(recorder, new PointF64(480, 404 - _icons.Height / 2));
        using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0.1), Opacity = 0.45 }))
        {
            _icons.Draw(recorder, new PointF64(768 - _icons.Width, 404 - _icons.Height / 2));
        }
    }

    private void DrawPhoto(PictureRecorder recorder, int column, double top) => recorder.DrawImage(_photo, GetCell(column, top));

    private static RectF64 GetCell(int column, double top) => RectF64.FromSize(32 + column * 192, top, 160, 104);

    // Each new number is the brightness of the pixel, with its own factor
    private static ColorMatrix CreateTint(float red, float green, float blue)
    {
        var brightness = new Vector4(0.2126f, 0.7152f, 0.0722f, 0);
        return new ColorMatrix(brightness * red, brightness * green, brightness * blue, Vector4.UnitW, Vector4.Zero);
    }
}
