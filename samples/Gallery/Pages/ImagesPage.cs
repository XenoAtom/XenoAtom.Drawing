using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>Bitmaps: as they are, transparent, turned, in parts, larger and smaller, in nine parts, and with pixels that the program writes.</summary>
internal sealed class ImagesPage : Page
{
    private readonly WritableBitmap[] _day = LoadFrames("day.gif");
    private readonly Bitmap _bubble = CreateBubble();
    private readonly WritableBitmap _plot = CreatePlot();
    private readonly Picture _captions = Captions.Create("Images", "`DrawImage` draws a bitmap in any place and size, whole or in parts",
        ("`BitmapDecoder`: a small GIF", 118, 246), ("`Opacity` 1, 0.6 and 0.3", 306, 246), ("with a matrix", 494, 246), ("`Source`: a part of it", 682, 246),
        ("`Nearest`", 88, 446), ("`Linear`", 176, 446), ("`Cubic`", 264, 446), ("`LinearMipmap`", 352, 446),
        ("`NineSliceCenter` or not", 500, 446), ("`WritableBitmap`", 686, 446));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        for (var i = 0; i < 4; i++)
        {
            DrawCard(recorder, RectF64.FromSize(32 + i * 188, 84, 172, 186));
        }
        DrawCard(recorder, new RectF64(32, 284, 402, 470));
        DrawCard(recorder, new RectF64(418, 284, 582, 470));
        DrawCard(recorder, new RectF64(598, 284, 768, 470));
        recorder.Draw(_captions);

        // An animated file, with its frames beside each other. Each pixel of it becomes a square
        for (var i = 0; i < _day.Length; i++)
        {
            recorder.DrawImage(_day[i], RectF64.FromSize(49 + i % 2 * 72, 97 + i / 2 * 46, 66, 42), new ImageOptions { Filter = ImageFilter.Nearest });
        }

        for (var i = 0; i < 3; i++)
        {
            recorder.DrawImage(SampleImages.Dunes, RectF64.FromSize(236 + i * 15, 100 + i * 32, 111, 74), new ImageOptions { Opacity = 0.3 * (i + 1) + 0.1 * (i / 2) });
        }

        // Prints on a table
        ReadOnlySpan<double> angles = [0.22, -0.16, 0.05];
        for (var i = 0; i < 3; i++)
        {
            var place = Matrix3x2F64.CreateRotation(angles[i]) * Matrix3x2F64.CreateTranslation(494 + (i - 1) * 16, 162 + i * 5);
            var paper = new RectF64(-53, -42, 53, 46);
            recorder.DrawShadow(paper, new Shadow { Color = Palette.Ink.WithAlpha(0.35), Offset = new SizeF64(0, 3), Blur = 10 }, place);
            recorder.FillRect(paper, Colors.White, place);
            recorder.DrawImage(i switch { 0 => SampleImages.City, 1 => SampleImages.Beach, _ => SampleImages.Forest }, new RectF64(-48, -37, 48, 27), new ImageOptions { Source = new RectF64(0, 0, 720, 480) }, place);
        }

        // What the frame shows in the small image is enlarged above it
        var source = new RectF64(66, 100, 266, 380);
        recorder.DrawImage(SampleImages.Balloons, RectF64.FromSize(608, 102, 92, 128.8), new ImageOptions { Source = source });
        recorder.DrawImage(SampleImages.Balloons, RectF64.FromSize(710, 186, 48, 32));
        recorder.StrokeRect(RectF64.FromSize(710 + source.Left / 15, 186 + source.Top / 15, source.Width / 15, source.Height / 15), new Stroke(1.5), Palette.Coral);

        // A cat of 13 × 18 pixels, with three ways to make them larger: 7.5 units each. And a photo that gets smaller
        for (var i = 0; i < 3; i++)
        {
            var filter = i switch { 0 => ImageFilter.Nearest, 1 => ImageFilter.Linear, _ => ImageFilter.Cubic };
            recorder.DrawImage(SampleImages.Cat, RectF64.FromSize(39 + i * 88, 294.5, 97.5, 135), new ImageOptions { Filter = filter });
        }
        recorder.DrawImage(SampleImages.City, RectF64.FromSize(310.5, 302, 82.5, 120), new ImageOptions { Filter = ImageFilter.LinearMipmap, Source = new RectF64(330, 0, 660, 480) });

        // One image of 64 × 64 pixels. Its corners keep their size, and only the part in the middle is stretched
        var parts = new ImageOptions { NineSliceCenter = new RectF64(26, 24, 30, 28), NineSlicePixelsPerUnit = 2 };
        recorder.DrawImage(_bubble, RectF64.FromSize(434, 304, 32, 32), parts);
        recorder.DrawImage(_bubble, RectF64.FromSize(476, 304, 92, 32), parts);
        recorder.DrawImage(_bubble, RectF64.FromSize(434, 348, 62, 80), parts);
        recorder.DrawImage(_bubble, RectF64.FromSize(506, 348, 62, 80), parts with { NineSlicePixelsPerUnit = 1 });

        recorder.DrawImage(_plot, RectF64.FromSize(610, 296, 146, 138));
    }

    /// <summary>Decodes all frames of an animation.</summary>
    private static WritableBitmap[] LoadFrames(string name)
    {
        using var decoder = BitmapCodecs.Gif.CreateDecoder(BitmapDecodeOptions.Default);
        decoder.Update(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Images", name)), isComplete: true);
        var frames = new WritableBitmap[decoder.FrameCount];
        for (var i = 0; i < frames.Length; i++)
        {
            frames[i] = decoder.CreateTarget();
            decoder.Decode(i, frames[i]);
        }
        return frames;
    }

    /// <summary>Draws a small image without a GPU.</summary>
    private static Bitmap CreateBubble()
    {
        var recorder = new PictureRecorder();
        var shape = new RoundedRectF64(new RectF64(3, 3, 61, 51), 18);
        recorder.Fill(new PathBuilder().AddRoundedRect(shape).AddPolygon(new(12, 40), new(26, 50), new(8, 62)).Build(), Palette.Indigo);
        recorder.FillRoundedRect(shape.Deflate(4), Color.Parse("#eceafe"));
        return recorder.ToBitmap(64, 64);
    }

    /// <summary>Computes each pixel of a Julia set.</summary>
    private static WritableBitmap CreatePlot()
    {
        var plot = new WritableBitmap(new Size32(292, 276), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        using var writer = plot.LockWrite();
        for (var y = 0; y < plot.Height; y++)
        {
            var row = MemoryMarshal.Cast<byte, ColorRgba8>(writer.GetRow(y));
            for (var x = 0; x < plot.Width; x++)
            {
                // The mean of four places in the pixel, because the colors change quickly from one to the next
                var sum = Vector4.Zero;
                for (var i = 0; i < 4; i++)
                {
                    sum += GetColor((x + i % 2 * 0.5 - 146) / 104, (y + i / 2 * 0.5 - 138) / 104).ToLinear();
                }
                row[x] = (ColorRgba8)Color.FromLinear(sum / 4);
            }
        }
        return plot;

        static Color GetColor(double x, double y)
        {
            const int MaxCount = 120;
            var z = new Complex(x, y);
            var count = 0;
            while (count < MaxCount && z.Real * z.Real + z.Imaginary * z.Imaginary < 256)
            {
                z = z * z + new Complex(-0.79, 0.155);
                count++;
            }

            // The length at the end makes the steps between the counts smooth
            var share = count == MaxCount ? 1 : Math.Min((count + 1 - Math.Log2(Math.Log(z.Magnitude))) / 70, 1);
            var light = Math.Pow(share, 0.6);
            return Color.FromOklch(0.17 + 0.78 * light, 0.05 + 0.42 * light * (1 - light * 0.82), 285 + 165 * light);
        }
    }
}
