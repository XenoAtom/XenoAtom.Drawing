using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>What is between two colors, colors by their hue, and transparent colors over others.</summary>
internal sealed class ColorMixingPage : Page
{
    private static readonly ColorInterpolation[] s_interpolations = [ColorInterpolation.Oklab, ColorInterpolation.EncodedSrgb, ColorInterpolation.Linear];
    private static readonly (Color From, Color To)[] s_pairs = [(Color.Parse("#0028ff"), Color.Parse("#ffe600")), (Color.Parse("#ff2a1f"), Color.Parse("#00a86b")), (Color.Parse("#e000c8"), Colors.White)];

    // Two targets with the same picture. The page shows them as images, because the option is one of the whole target
    private readonly Bitmap _linear = CreateLights(BlendSpace.Linear);
    private readonly Bitmap _encoded = CreateLights(BlendSpace.EncodedSrgb);

    private readonly Picture _picture;

    public ColorMixingPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 768, 246));
        DrawCard(recorder, new RectF64(32, 260, 392, 470));
        DrawCard(recorder, new RectF64(408, 260, 768, 470));
        recorder.Draw(Captions.Create("Mixing colors", "The same two colors have other colors between them, depending on how they are mixed",
            ("`Interpolation` of a gradient, and `Color.Lerp`", 400, 222),
            ("`FromHsl`: not equally bright", 122, 446), ("`FromOklch`: equally bright", 292, 446),
            ("`BlendSpace.Linear`: as light", 498, 446), ("`BlendSpace.EncodedSrgb`", 678, 446)));

        using (var pen = new TextPen(recorder))
        {
            for (var row = 0; row < s_interpolations.Length; row++)
            {
                pen.Write(s_interpolations[row].ToString(), Fonts.GetMono(10.5), Palette.Ink, 52, 104 + row * 39);
                for (var column = 0; column < s_pairs.Length; column++)
                {
                    // Above a gradient, and below it single colors
                    var (from, to) = s_pairs[column];
                    var bar = RectF64.FromSize(136 + column * 206, 98 + row * 39, 196, 18);
                    recorder.FillRoundedRect(new RoundedRectF64(bar, topLeft: 6, topRight: 6, bottomRight: 0, bottomLeft: 0),
                        new LinearGradient(bar.TopLeft, bar.TopRight, from, to) { Interpolation = s_interpolations[row] });
                    for (var i = 0; i < 9; i++)
                    {
                        var color = Color.Lerp(from, to, i / 8.0, s_interpolations[row]);
                        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(bar.Left + i * bar.Width / 9, bar.Bottom + 1, bar.Width / 9 - 1, 9), 2), color);
                    }
                }
            }
        }

        DrawWheel(recorder, new PointF64(122, 350), hue => Color.FromHsl(hue, 0.95, 0.55));
        DrawWheel(recorder, new PointF64(292, 350), hue => Color.FromOklch(0.75, 0.125, hue));

        recorder.DrawImage(_linear, RectF64.FromSize(422, 274, 158, 160));
        recorder.DrawImage(_encoded, RectF64.FromSize(596, 274, 158, 160));
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    /// <summary>Draws all hues, and inside of them how bright each one is.</summary>
    private static void DrawWheel(PictureRecorder recorder, PointF64 center, Func<double, Color> getColor)
    {
        const int Count = 24;
        DrawRing(76, 46);
        using (recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateSaturation(0) }))
        {
            DrawRing(43, 26);
        }

        void DrawRing(double outerRadius, double innerRadius)
        {
            for (var i = 0; i < Count; i++)
            {
                const double Sweep = Math.Tau / Count * 0.9;
                var start = i * Math.Tau / Count - Sweep / 2;
                var part = new PathBuilder().ArcAround(center, outerRadius, start, Sweep).ArcAround(center, innerRadius, start + Sweep, -Sweep).Close().Build();
                recorder.Fill(part, getColor(i * 360.0 / Count));
            }
        }
    }

    /// <summary>Draws soft lights that lie on each other, and thin lines.</summary>
    private static Bitmap CreateLights(BlendSpace blendSpace)
    {
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RoundedRectF64(new RectF64(0, 0, 158, 160), 12)))
        {
            recorder.FillRect(new RectF64(0, 0, 158, 160), Color.Parse("#0b5a66"));
            (double X, double Y, Color Color)[] lights = [(52, 48, Palette.Coral), (108, 52, Palette.Pink), (80, 94, Palette.Amber)];
            foreach (var (x, y, color) in lights)
            {
                using (recorder.Layer(new LayerOptions { Blur = 14 }))
                {
                    recorder.FillEllipse(GetCircle(new(x, y), 28), color);
                }
            }
            for (var i = 0; i < 26; i++)
            {
                recorder.StrokeLine(new(6 + i * 6, 154), new(-8 + i * 7, 128), new Stroke(1), Color.Parse("#fff3dc"));
            }
        }
        return recorder.ToBitmap(316, 320, new RenderOptions { BlendSpace = blendSpace, Transform = Matrix3x2F64.CreateScale(2) });
    }
}
