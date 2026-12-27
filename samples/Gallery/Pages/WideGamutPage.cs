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
            ("Display P3 gradients and `EncodedDisplayP3` surface", 598, 224),
            ("Linear light above 1, and `GainMapImage`", 212, 446),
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
            recorder.FillRoundedRect(new RoundedRectF64(bottomRect, topLeft: 0, topRight: 0, bottomRight: 8, bottomLeft: 8), Color.FromEncodedSrgb(r, g, b));
            recorder.StrokeLine(new(x, 141.5), new(x + 68, 141.5), new Stroke(1), Colors.White.WithAlpha(0.75));

            if (i == 0)
            {
                pen.Write("P3", tagFont, Colors.White, x + 7, 104);
                pen.Write("sRGB", tagFont, Colors.White, x + 7, 150);
            }
            pen.Write(name, labelFont, Palette.Muted, x + 4, 194);
        }

        // Wide-gamut gradients between Display P3 primaries and a Display P3 DrawingSurface row.
        var bar1 = RectF64.FromSize(444, 96, 308, 34);
        recorder.FillRoundedRect(new RoundedRectF64(bar1, 7),
            new LinearGradient(bar1.TopLeft, bar1.TopRight, Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0)) { Interpolation = ColorSpace.Oklab });

        var bar2 = RectF64.FromSize(444, 136, 308, 26);
        recorder.FillRoundedRect(new RoundedRectF64(bar2, 6),
            new LinearGradient(bar2.TopLeft, bar2.TopRight, Color.FromDisplayP3(0, 0.95, 1), Color.FromDisplayP3(1, 0, 0.85)) { Interpolation = ColorSpace.Linear });

        var bar3 = RectF64.FromSize(444, 168, 308, 36);
        var p3Canvas = CreateDisplayP3SurfaceBitmap(308, 36);
        using (recorder.Clip(new RoundedRectF64(bar3, 6)))
        {
            recorder.DrawImage(p3Canvas, bar3);
            pen.Write("P3 surface", tagFont, Colors.White.WithAlpha(0.92), bar3.Left + 8, bar3.Top + 12);
        }
        recorder.StrokeRoundedRect(new RoundedRectF64(bar3, 6), new Stroke(1), Palette.Line);
    }

    private static Bitmap CreateDisplayP3SurfaceBitmap(int width, int height)
    {
        var painter = new BitmapRenderer();
        var options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsOpaque = true };
        using var surface = painter.CreateSurface(new Size32(width, height), options);
        var stroke = new PictureRecorder();
        var area = new RectF64(0, 0, width, height);
        stroke.FillRect(area, new LinearGradient(new(0, 0), new(width, 0), Color.FromDisplayP3(0.06, 0.08, 0.14), Color.FromDisplayP3(0.18, 0.05, 0.14)) { Interpolation = ColorSpace.DisplayP3 });
        stroke.FillRect(area, new LinearGradient(new(76, 0), new(width - 12, 0), Color.FromDisplayP3(1, 0, 0, 0.9), Color.FromDisplayP3(0, 1, 0.35, 0.85)) { Interpolation = ColorSpace.DisplayP3 });
        surface.Render(stroke);

        var rect = new Rect32(0, 0, width, height);
        using var read = surface.BeginRead(rect, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
        var pixels = new byte[width * height * 4];
        read.CopyTo(pixels);
        return new Bitmap(new Size32(width, height), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, pixels);
    }

    private static void DrawHdrPanel(PictureRecorder recorder)
    {
        var panel = new RectF64(46, 282, 378, 438);
        using (recorder.Clip(new RoundedRectF64(panel, 10)))
        {
            recorder.FillRect(panel, Palette.Night);

            // HDR sun with soft wide-gamut corona.
            var sun = new PointF64(94, 332);
            using (recorder.Layer(new LayerOptions { Blur = 15 }))
            {
                recorder.FillEllipse(GetCircle(sun, 27), Color.FromDisplayP3(1.8, 0.55, 0.12, 0.55));
            }
            using (recorder.Layer(new LayerOptions { Blur = 5 }))
            {
                recorder.FillEllipse(GetCircle(sun, 19), Color.FromLinear(2.2, 1.5, 0.7));
            }
            recorder.FillEllipse(GetCircle(sun, 12.5), Color.FromLinear(4.0, 3.7, 2.9));

            // Procedural GainMapImage: left half capped with MaxHeadroom = 1, right half uncapped (4x on HDR), with its map inset.
            var gainMap = CreateLanternGainMap();
            var photoRect = RectF64.FromSize(140, 294, 106, 74);
            var tagFont = Fonts.GetMono(8.5);
            using var pen = new TextPen(recorder);
            using (recorder.Clip(new RoundedRectF64(photoRect, 7)))
            {
                var splitX = photoRect.Left + photoRect.Width * 0.5;
                using (recorder.Clip(new RectF64(photoRect.Left, photoRect.Top, splitX, photoRect.Bottom)))
                {
                    recorder.DrawImage(gainMap, photoRect, new ImageOptions { MaxHeadroom = 1.0 });
                }
                using (recorder.Clip(new RectF64(splitX, photoRect.Top, photoRect.Right, photoRect.Bottom)))
                {
                    recorder.DrawImage(gainMap, photoRect);
                }
                recorder.StrokeLine(new(splitX, photoRect.Top), new(splitX, photoRect.Bottom), new Stroke(1), Colors.White.WithAlpha(0.75));
                pen.Write("1x", tagFont, Colors.White.WithAlpha(0.85), photoRect.Left + 5, photoRect.Top + 4);
                pen.Write("4x", tagFont, Colors.White.WithAlpha(0.85), photoRect.Right - 17, photoRect.Top + 4);

                var inset = RectF64.FromSize(photoRect.Right - 30, photoRect.Bottom - 22, 26, 18);
                recorder.DrawImage(gainMap.GainMap, inset);
                recorder.StrokeRect(inset, new Stroke(1), Colors.White.WithAlpha(0.85));
            }
            recorder.StrokeRoundedRect(new RoundedRectF64(photoRect, 7), new Stroke(1), Colors.White.WithAlpha(0.22));

            // Three HDR Display P3 glow bars.
            (double Y, Color Glow, Color Core, string Label)[] bars =
            [
                (299, Color.FromDisplayP3(2.0, 0.25, 0.2, 0.5), Color.FromDisplayP3(2.4, 0.25, 0.2), "2.4x"),
                (324, Color.FromDisplayP3(0.2, 1.8, 0.35, 0.5), Color.FromDisplayP3(0.2, 2.2, 0.4), "2.2x"),
                (349, Color.FromDisplayP3(0.2, 1.5, 2.2, 0.5), Color.FromDisplayP3(0.2, 1.8, 2.6), "2.6x"),
            ];
            foreach (var (y, glow, core, label) in bars)
            {
                var pill = RectF64.FromSize(256, y, 72, 15);
                using (recorder.Layer(new LayerOptions { Blur = 5 }))
                {
                    recorder.FillRoundedRect(new RoundedRectF64(pill, 7.5), glow);
                }
                recorder.FillRoundedRect(new RoundedRectF64(pill, 7.5), core);
                pen.Write(label, tagFont, Colors.White.WithAlpha(0.78), 334, y + 2.5);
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

    private static GainMapImage CreateLanternGainMap()
    {
        const int width = 160;
        const int height = 112;
        var baseRec = new PictureRecorder();
        var bounds = new RectF64(0, 0, width, height);
        baseRec.FillRect(bounds, new LinearGradient(new(0, 0), new(0, 70), Color.FromDisplayP3(0.05, 0.09, 0.24), Color.FromDisplayP3(0.85, 0.34, 0.16)));
        baseRec.FillRect(new RectF64(0, 68, width, height), new LinearGradient(new(0, 68), new(0, height), Color.FromDisplayP3(0.18, 0.14, 0.24), Color.FromDisplayP3(0.04, 0.06, 0.13)));

        // Glowing sun centered right on the split so both halves show the highlight.
        var sun = new PointF64(width * 0.5, 58);
        baseRec.FillEllipse(GetCircle(sun, 34), new RadialGradient(sun, 34, Color.FromDisplayP3(1.0, 0.85, 0.45, 0.85), Color.FromDisplayP3(1.0, 0.35, 0.12, 0)));
        baseRec.FillEllipse(GetCircle(sun, 15), Color.FromDisplayP3(1.0, 0.96, 0.82));

        // Mountain ridges flanking the sun.
        var mountains = new PathBuilder()
            .MoveTo(new(0, 70)).LineTo(new(24, 42)).LineTo(new(54, 62)).LineTo(new(80, 68))
            .LineTo(new(108, 60)).LineTo(new(136, 40)).LineTo(new(width, 66)).LineTo(new(width, 72)).LineTo(new(0, 72)).Close().Build();
        baseRec.Fill(mountains, Color.FromDisplayP3(0.06, 0.07, 0.14));

        // Shimmering reflection on water.
        for (var i = 0; i < 6; i++)
        {
            var ry = 74.0 + i * 6.0;
            var halfW = 24.0 - i * 3.0;
            baseRec.FillRoundedRect(new RoundedRectF64(new RectF64(width * 0.5 - halfW, ry, width * 0.5 + halfW, ry + 3.2), 1.6),
                Color.FromDisplayP3(1.0, 0.86 - i * 0.07, 0.42, 0.85 - i * 0.1));
        }

        var baseTarget = new WritableBitmap(new Size32(width, height), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
        new BitmapRenderer().Render(baseTarget, baseRec, new RenderOptions { Background = Palette.Night });
        var baseBmp = baseTarget.ToBitmap();

        // Half-size grayscale gain map: bright over sun and reflection, 0 on dark sky and mountains.
        const int mapW = width / 2;
        const int mapH = height / 2;
        var mapBytes = new byte[mapW * mapH];
        for (var y = 0; y < mapH; y++)
        {
            var py = (y + 0.5) * 2.0;
            for (var x = 0; x < mapW; x++)
            {
                var px = (x + 0.5) * 2.0;
                var dx = px - sun.X;
                var dy = py - sun.Y;
                var d = Math.Sqrt(dx * dx + dy * dy);
                var v = d < 16 ? 1.0 : Math.Clamp(1.0 - (d - 16.0) / 26.0, 0.0, 1.0);
                if (py >= 70.0)
                {
                    var rx = Math.Abs(px - sun.X) / Math.Max(4.0, 26.0 - (py - 70.0) * 0.45);
                    var refl = Math.Clamp(1.0 - rx, 0.0, 1.0) * Math.Clamp(1.0 - (py - 70.0) / 44.0, 0.0, 1.0) * 0.85;
                    v = Math.Max(v, refl);
                }
                mapBytes[y * mapW + x] = (byte)Math.Round(v * 255.0);
            }
        }
        var mapBmp = new Bitmap(new Size32(mapW, mapH), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes);
        var channel = new GainMapChannel { MinStops = 0, MaxStops = 2, BaseOffset = 1.0 / 64, AlternateOffset = 1.0 / 64 };
        return new GainMapImage(baseBmp, mapBmp, new GainMapMetadata
        {
            Red = channel,
            Green = channel,
            Blue = channel,
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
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
