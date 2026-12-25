using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>
/// A large board: 2,000 lines of text, 2,000 images, 2,000 small pictures and 2,000 paths, of which the window shows a quarter. It is no
/// <see cref="Scene"/>, because it only measures what the CPU does with things that nobody sees.
/// </summary>
internal static class Board
{
    private const int KindCount = 20;

    public static void Draw(PictureRecorder recorder)
    {
        var random = new RandomNumbers(17);
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        var style = new TextStyle(new Font(SceneText.Regular.Face, 14), Colors.Black);
        var texts = Enumerable.Range(0, KindCount).Select(i => builder.Clear().Append(SceneText.CreateText(i, 4), style).Build(new() { MaxLines = 1 })).ToArray();
        var images = Enumerable.Range(0, KindCount).Select(CreateImage).ToArray();
        var pictures = Enumerable.Range(0, KindCount).Select(CreatePicture).ToArray();
        var paths = Enumerable.Range(0, KindCount).Select(CreatePath).ToArray();
        for (var i = 0; i < 8000; i++)
        {
            var place = Matrix3x2F64.CreateTranslation(random.NextInt(2 * Scene.Width), random.NextInt(2 * Scene.Height));
            var kind = i / 4 % KindCount;
            switch (i % 4)
            {
                case 0:
                    texts[kind].Draw(recorder, place);
                    break;
                case 1:
                    recorder.DrawImage(images[kind], new(0, 0, 32, 32), default, place);
                    break;
                case 2:
                    recorder.Draw(pictures[kind], place);
                    break;
                default:
                    recorder.Fill(paths[kind], Colors.Teal, place);
                    break;
            }
        }
    }

    private static Bitmap CreateImage(int seed) => Bitmap.Create(new(32, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, seed, static (pixels, seed) => new Random(seed).NextBytes(pixels));

    private static Picture CreatePicture(int seed)
    {
        var recorder = new PictureRecorder();
        recorder.FillRoundedRect(new(new RectF64(0, 0, 60 + seed, 30), 6), Colors.White);
        recorder.StrokeRoundedRect(new(new RectF64(0, 0, 60 + seed, 30), 6), new Stroke(1), Colors.Gray);
        recorder.FillEllipse(new(8, 8, 22, 22), Colors.Orange);
        return recorder.Finish();
    }

    private static GeometryPath CreatePath(int seed)
    {
        var points = new PointF64[10];
        for (var i = 0; i < points.Length; i++)
        {
            var (y, x) = Math.SinCos(i * Math.Tau / points.Length);
            var radius = i % 2 == 0 ? 20 : 8 + 0.4 * seed;
            points[i] = new(20 + radius * x, 20 + radius * y);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }
}
