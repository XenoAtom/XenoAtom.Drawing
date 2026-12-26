using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The pictures of doc/layers.md and doc/effects.md.</summary>
internal static class LayerPictures
{
    /// <summary>Draws them all.</summary>
    /// <param name="write">Writes a picture with a name, a width and a height. The last number says how many times larger its pixels are in the file.</param>
    public static void Write(Action<string, int, int, Action<PictureRecorder>, int> write)
    {
        write("layers.png", 400, 150, DrawOpacities, 1);
        write("blend-modes.png", 700, 520, DrawModes, 1);
        write("seams.png", 100, 40, DrawSeams, 6);
        write("effects.png", 750, 170, DrawEffects, 1);
    }

    // The same two shapes, with an opacity for each of them and with one for both.
    private static void DrawOpacities(PictureRecorder recorder)
    {
        recorder.FillRect(new(0, 0, 400, 150), Colors.White);
        AddShapes(0.5f, 40);
        using (recorder.Layer(0.5f))
        {
            AddShapes(1, 230);
        }

        void AddShapes(float opacity, double left)
        {
            recorder.FillEllipse(RectF64.FromSize(left, 20, 80, 80), Colors.Red.WithAlpha(opacity));
            recorder.FillRect(RectF64.FromSize(left + 45, 55, 80, 75), Colors.Blue.WithAlpha(opacity));
        }
    }

    // A circle over a square, both with a transparent ground.
    private static void DrawModes(PictureRecorder recorder)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = new TextStyle(new Font(SceneText.Regular.Face, 12), Colors.Black);
        recorder.FillRect(new(0, 0, 700, 520), Colors.White);
        var modes = Enum.GetValues<BlendMode>();
        for (var i = 0; i < modes.Length; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(i % 7 * 100, i / 7 * 130);
            using (recorder.Clip(new RectF64(10, 10, 90, 90), place))
            using (recorder.Layer(1))
            {
                recorder.FillRect(new(10, 10, 65, 65), new LinearGradient(new(10, 10), new(65, 65), Colors.Gold, Colors.OrangeRed), place);
                using (recorder.Layer(new LayerOptions { BlendMode = modes[i] }))
                {
                    recorder.FillEllipse(new(30, 30, 90, 90), new LinearGradient(new(30, 30), new(90, 90), Colors.LightSkyBlue, Colors.SlateBlue), place);
                }
            }
            builder.Clear().Append(modes[i].ToString(), style).Build(new() { MaxWidth = 100, MaxLines = 1, Alignment = TextAlignment.Center }).Draw(recorder, Matrix3x2F64.CreateTranslation(0, 96) * place);
        }
    }

    // Two shapes that share a slanted edge, on a dark ground: with a seam, and without it.
    private static void DrawSeams(PictureRecorder recorder)
    {
        var left = new PathBuilder().AddPolygon(new(4, 4), new(30, 4), new(20, 36), new(4, 36)).Build();
        var right = new PathBuilder().AddPolygon(new(30, 4), new(46, 4), new(46, 36), new(20, 36)).Build();
        recorder.FillRect(new(0, 0, 100, 40), Colors.Black);
        AddShapes(Matrix3x2F64.Identity);
        using (recorder.Layer(new LayerOptions { IsSeamless = true }))
        {
            AddShapes(Matrix3x2F64.CreateTranslation(50, 0));
        }

        void AddShapes(in Matrix3x2F64 place)
        {
            recorder.Fill(left, Colors.Gold, place);
            recorder.Fill(right, Colors.Orange, place);
        }
    }

    // A shadow, a blur, frosted glass, the shadow of a shape, and weak colors.
    private static void DrawEffects(PictureRecorder recorder)
    {
        var icons = SceneIcons.Create(8);
        recorder.FillRect(new(0, 0, 750, 170), Colors.WhiteSmoke);

        var card = new RoundedRectF64(new RectF64(25, 40, 125, 125), 10);
        recorder.DrawShadow(card, new Shadow { Color = Colors.Black.WithAlpha(0.35f), Offset = new SizeF64(0, 6), Blur = 20 });
        recorder.FillRoundedRect(card, Colors.White);

        using (recorder.Layer(new LayerOptions { Blur = 8 }))
        {
            recorder.Fill(icons[2], Colors.Crimson, GetPlace(150));
        }

        recorder.FillEllipse(new(315, 25, 385, 95), Colors.Gold);
        recorder.FillEllipse(new(370, 70, 440, 140), Colors.DeepSkyBlue);
        recorder.StrokeLine(new(310, 140), new(440, 30), new Stroke(5), Colors.Black);
        var glass = new RoundedRectF64(new RectF64(330, 50, 420, 120), 10);
        recorder.DrawBackdrop(glass, new Backdrop { Blur = 16 });
        recorder.FillRoundedRect(glass, Colors.White.WithAlpha(0.35f));

        using (recorder.Layer(new LayerOptions { Blur = 10, TintColor = Colors.Black.WithAlpha(0.5f) }))
        {
            recorder.Fill(icons[1], Colors.Black, GetPlace(450) * Matrix3x2F64.CreateTranslation(0, 7));
        }
        recorder.Fill(icons[1], Colors.Gold, GetPlace(450));

        for (var i = 0; i < 2; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(i == 0 ? 1 : 0.2f) });
            recorder.Fill(icons[5], Colors.RoyalBlue, Matrix3x2F64.CreateScale(2.5) * Matrix3x2F64.CreateTranslation(612 + i * 66, 40));
            recorder.Fill(icons[4], Colors.SeaGreen, Matrix3x2F64.CreateScale(2) * Matrix3x2F64.CreateTranslation(618 + i * 66, 100));
        }

        static Matrix3x2F64 GetPlace(double left) => Matrix3x2F64.CreateScale(4) * Matrix3x2F64.CreateTranslation(left + 27, 37);
    }
}
