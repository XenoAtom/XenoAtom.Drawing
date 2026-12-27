using System.Globalization;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;

namespace Gallery.Pages;

/// <summary>Display P3 colors beyond sRGB, light brighter than normal white, and the three output gamuts.</summary>
internal sealed class WideGamutPage : Page
{
    private static readonly (string Name, double R, double G, double B)[] s_swatches =
    [
        ("Red", 1.0, 0.0, 0.0),
        ("Green", 0.0, 1.0, 0.0),
        ("Cyan", 0.0, 0.95, 0.95),
        ("Yellow", 1.0, 0.95, 0.0),
        ("Pink", 1.0, 0.0, 0.85),
    ];

    private static readonly double[] s_hdrSteps = [0.5, 1.0, 1.5, 2.0, 3.0, 4.0];

    private readonly Picture _picture;

    public override BitmapFormat Format => BitmapFormat.Rgba8DisplayP3;

    public WideGamutPage()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 768, 254));
        DrawCard(recorder, new RectF64(32, 268, 392, 472));
        DrawCard(recorder, new RectF64(408, 268, 768, 472));
        recorder.Draw(Captions.Create("Wide gamut and HDR", "Display P3 colors beyond sRGB, and light brighter than normal white",
            ("Top: `FromDisplayP3`, bottom: `FromSrgb`", 234, 224),
            ("Gradients between Display P3 colors", 598, 224),
            ("Linear light above 1 (`Headroom` > 1)", 212, 446),
            ("`ColorPrimaries` and `OutputCurve`", 588, 446)));

        DrawSwatchesAndGradients(recorder);
        DrawHdrPanel(recorder);
        DrawGamutDiagram(recorder);
        _picture = recorder.Finish();
    }

    public override void Draw(PictureRecorder recorder, double seconds) => recorder.Draw(_picture);

    private static void DrawSwatchesAndGradients(PictureRecorder recorder)
    {
        var labelFont = Fonts.GetSans(9.5, 500);
        var tagFont = Fonts.GetMono(8.5);
        using var pen = new TextPen(recorder);

        for (var i = 0; i < s_swatches.Length; i++)
        {
            var (name, r, g, b) = s_swatches[i];
            var x = 48.0 + i * 76.0;
            var topRect = RectF64.FromSize(x, 96, 68, 45);
            var bottomRect = RectF64.FromSize(x, 142, 68, 45);

            recorder.FillRoundedRect(new RoundedRectF64(topRect, topLeft: 8, topRight: 8, bottomRight: 0, bottomLeft: 0), Color.FromDisplayP3(r, g, b));
            recorder.FillRoundedRect(new RoundedRectF64(bottomRect, topLeft: 0, topRight: 0, bottomRight: 8, bottomLeft: 8), Color.FromSrgbF32((float)r, (float)g, (float)b));
            recorder.StrokeLine(new(x, 141.5), new(x + 68, 141.5), new Stroke(1), Colors.White.WithAlpha(0.75));

            if (i == 0)
            {
                pen.Write("P3", tagFont, Colors.White, x + 7, 104);
                pen.Write("sRGB", tagFont, Colors.White, x + 7, 150);
            }
            pen.Write(name, labelFont, Palette.Muted, x + 4, 194);
        }

        // Wide-gamut gradients between Display P3 primaries and a subtle dark P3 ramp.
        var bar1 = RectF64.FromSize(444, 98, 308, 40);
        recorder.FillRoundedRect(new RoundedRectF64(bar1, 8),
            new LinearGradient(bar1.TopLeft, bar1.TopRight, Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0)) { Interpolation = ColorSpace.Oklab });

        var bar2 = RectF64.FromSize(444, 146, 308, 28);
        recorder.FillRoundedRect(new RoundedRectF64(bar2, 6),
            new LinearGradient(bar2.TopLeft, bar2.TopRight, Color.FromDisplayP3(0, 0.95, 1), Color.FromDisplayP3(1, 0, 0.85)) { Interpolation = ColorSpace.Linear });

        var bar3 = RectF64.FromSize(444, 182, 308, 22);
        recorder.FillRoundedRect(new RoundedRectF64(bar3, 6),
            new LinearGradient(bar3.TopLeft, bar3.TopRight, Color.FromDisplayP3(0.03, 0.05, 0.11), Color.FromDisplayP3(0.24, 0.05, 0.16)) { Interpolation = ColorSpace.Linear });
    }

    private static void DrawHdrPanel(PictureRecorder recorder)
    {
        var panel = new RectF64(46, 282, 378, 438);
        using (recorder.Clip(new RoundedRectF64(panel, 10)))
        {
            recorder.FillRect(panel, Palette.Night);

            // HDR sun with soft wide-gamut corona.
            var sun = new PointF64(114, 336);
            using (recorder.Layer(new LayerOptions { Blur = 18 }))
            {
                recorder.FillEllipse(GetCircle(sun, 34), Color.FromDisplayP3(1.8, 0.55, 0.12, 0.55));
            }
            using (recorder.Layer(new LayerOptions { Blur = 6 }))
            {
                recorder.FillEllipse(GetCircle(sun, 24), Color.FromLinear(2.2, 1.5, 0.7));
            }
            recorder.FillEllipse(GetCircle(sun, 16), Color.FromLinear(4.0, 3.7, 2.9));

            // Three HDR Display P3 glow bars.
            (double Y, Color Glow, Color Core, string Label)[] bars =
            [
                (300, Color.FromDisplayP3(2.0, 0.25, 0.2, 0.5), Color.FromDisplayP3(2.4, 0.25, 0.2), "P3 2.4x"),
                (328, Color.FromDisplayP3(0.2, 1.8, 0.35, 0.5), Color.FromDisplayP3(0.2, 2.2, 0.4), "P3 2.2x"),
                (356, Color.FromDisplayP3(0.2, 1.5, 2.2, 0.5), Color.FromDisplayP3(0.2, 1.8, 2.6), "P3 2.6x"),
            ];
            var tagFont = Fonts.GetMono(8.5);
            using var pen = new TextPen(recorder);
            foreach (var (y, glow, core, label) in bars)
            {
                var pill = RectF64.FromSize(184, y, 118, 16);
                using (recorder.Layer(new LayerOptions { Blur = 6 }))
                {
                    recorder.FillRoundedRect(new RoundedRectF64(pill, 8), glow);
                }
                recorder.FillRoundedRect(new RoundedRectF64(pill, 8), core);
                pen.Write(label, tagFont, Colors.White.WithAlpha(0.78), 310, y + 3);
            }

            // Linear luminance ramp from 0.5x to 4x normal white.
            var stepWidth = 48.0;
            for (var i = 0; i < s_hdrSteps.Length; i++)
            {
                var v = s_hdrSteps[i];
                var x = 58.0 + i * 52.0;
                var box = RectF64.FromSize(x, 394, stepWidth, 24);
                recorder.FillRoundedRect(new RoundedRectF64(box, 5), Color.FromLinear(v, v, v));
                var label = string.Create(CultureInfo.InvariantCulture, $"{v:0.#}x");
                pen.Write(label, tagFont, Palette.Ink, x + (label.Length > 2 ? 12 : 17), 400.5);
            }
        }
    }

    private static void DrawGamutDiagram(PictureRecorder recorder)
    {
        // CIE 1931 xy plot: x in [0, 0.78], y in [0, 0.88] mapped to (426..610, 284..434).
        static PointF64 Map(double x, double y) => new(426.0 + x / 0.78 * 184.0, 434.0 - y / 0.88 * 150.0);

        var plot = new RectF64(424, 282, 612, 436);
        recorder.FillRoundedRect(new RoundedRectF64(plot, 8), Palette.Paper);

        // Faint coordinate grid.
        var gridStroke = new Stroke(0.75);
        var gridColor = Palette.Line;
        for (var i = 1; i <= 3; i++)
        {
            var gx = Map(i * 0.2, 0).X;
            recorder.StrokeLine(new(gx, plot.Top + 4), new(gx, plot.Bottom - 4), gridStroke, gridColor);
            var gy = Map(0, i * 0.2).Y;
            recorder.StrokeLine(new(plot.Left + 4, gy), new(plot.Right - 4, gy), gridStroke, gridColor);
        }

        DrawTriangle(recorder,
            Map(0.708, 0.292), Map(0.170, 0.797), Map(0.131, 0.046),
            Palette.Indigo.WithAlpha(0.14), Palette.Indigo);
        DrawTriangle(recorder,
            Map(0.680, 0.320), Map(0.265, 0.690), Map(0.150, 0.060),
            Color.FromDisplayP3(1.0, 0.28, 0.2, 0.16), Color.FromDisplayP3(0.95, 0.25, 0.18));
        DrawTriangle(recorder,
            Map(0.640, 0.330), Map(0.300, 0.600), Map(0.150, 0.060),
            Palette.Teal.WithAlpha(0.20), Palette.Ink);

        // D65 white point.
        var d65 = Map(0.3127, 0.3290);
        recorder.FillEllipse(GetCircle(d65, 3.5), Colors.White);
        recorder.StrokeEllipse(GetCircle(d65, 3.5), new Stroke(1.2), Palette.Ink);

        // Legend and output curves on the right.
        using var pen = new TextPen(recorder);
        var titleFont = Fonts.GetSans(10, 600);
        var monoFont = Fonts.GetMono(9.5);
        (string Label, Color Color)[] gamuts =
        [
            ("Rec. 2020", Palette.Indigo),
            ("Display P3", Color.FromDisplayP3(0.95, 0.25, 0.18)),
            ("sRGB", Palette.Ink),
        ];
        for (var i = 0; i < gamuts.Length; i++)
        {
            var y = 290.0 + i * 20.0;
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(626, y + 3, 12, 8), 2), gamuts[i].Color);
            pen.Write(gamuts[i].Label, titleFont, Palette.Ink, 644, y);
        }

        recorder.StrokeLine(new(626, 354), new(752, 354), new Stroke(1), Palette.Line);
        pen.Write("OutputCurve", titleFont, Palette.Muted, 626, 364);
        string[] curves = ["Srgb", "Linear · ScRgb", "Pq · Hlg"];
        for (var i = 0; i < curves.Length; i++)
        {
            pen.Write(curves[i], monoFont, Palette.Ink, 626, 382 + i * 16);
        }
    }

    private static void DrawTriangle(PictureRecorder recorder, PointF64 a, PointF64 b, PointF64 c, Color fill, Color stroke)
    {
        var path = new PathBuilder().MoveTo(a).LineTo(b).LineTo(c).Close().Build();
        recorder.Fill(path, fill);
        recorder.Stroke(path, new Stroke(1.5) { Join = LineJoin.Round }, stroke);
    }
}
