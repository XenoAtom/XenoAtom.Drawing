using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Tests.Pictures;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

[TestClass]
public sealed class GlyphPainterTests
{
    private static readonly Color s_blue = Color.FromLinear(0, 0, 1, 0.5f);

    [TestMethod]
    public void Layers_AreFilledOutlines()
    {
        var font = CreateFont().Add(10, new Layers(new Shape(1, new Solid(0, 0.5f)), new Transformed(Matrix3x2F64.CreateTranslation(100, 0), new Shape(1, new Solid(TextColor, 0.5f)))));
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(font, 10, s_blue, out var picture));
        Assert.IsTrue(painter.HasTextColor);
        Assert.IsGreaterThan(256, painter.Size);

        var commands = picture.Content.Commands;
        Assert.AreEqual(2, commands.Length);
        Assert.AreEqual(Color.FromLinear(1, 0, 0, 0.5f), commands[0].Color);
        Assert.AreEqual(Color.FromLinear(0, 0, 1, 0.5f), commands[1].Color, "The alpha of the text belongs to where the picture is drawn.");
        Assert.IsLessThan(1e-9, Math.Abs(picture.Bounds.Left) + Math.Abs(picture.Bounds.Right - 0.6) + Math.Abs(picture.Bounds.Top + 0.5) + Math.Abs(picture.Bounds.Bottom), $"{picture.Bounds}");
    }

    [TestMethod]
    public void AFillWithoutAnOutline_FillsTheClip()
    {
        // The box of the font is the only clip.
        var font = CreateFont().Add(10, new Solid(0, 1));
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(font, 10, Colors.Black, out var picture));
        Assert.IsFalse(painter.HasTextColor);
        Assert.AreEqual(font.GetBounds(10), picture.Bounds);
        Assert.AreEqual(1, picture.Content.Clips.Length);
    }

    [TestMethod]
    public void Gradients_GoFromTheirFirstToTheirLastColor()
    {
        var gradient = (LinearGradient)Record(new Linear(new(0, 0), new(100, 0), new(0, 100), GradientSpread.Repeat, (-0.5, 0, 1), (0, TextColor, 0.5f), (1.5, 0, 0.5f)), s_blue);
        Assert.AreEqual((new PointF64(-50, 0), new PointF64(150, 0), GradientSpread.Repeat, ColorSpace.Linear), (gradient.Start, gradient.End, gradient.Spread, gradient.Interpolation));
        CollectionAssert.AreEqual(
            (GradientStop[])[new(0, Color.FromLinear(1, 0, 0)), new(0.25, Color.FromLinear(0, 0, 1, 0.5f)), new(1, Color.FromLinear(1, 0, 0, 0.5f))], gradient.Stops.ToArray());

        // The first color ends where the last one starts.
        gradient = (LinearGradient)Record(new Linear(new(0, 0), new(100, 0), new(0, 100), GradientSpread.Pad, (0.5, 0, 1), (0.5, TextColor, 1)), Colors.Black);
        Assert.AreEqual((new PointF64(50, 0), new PointF64(150, 0)), (gradient.Start, gradient.End));
        CollectionAssert.AreEqual((GradientStop[])[new(0, Color.FromLinear(1, 0, 0)), new(0, Colors.Black)], gradient.Stops.ToArray());

        var sweep = (SweepGradient)Record(new Sweep(new(3, 4), 0, 180, GradientSpread.Reflect, (0.5, 0, 1), (1, TextColor, 1)), Colors.Black);
        Assert.AreEqual((new PointF64(3, 4), Math.PI / 2, Math.PI), (sweep.Center, sweep.StartAngle, sweep.EndAngle));
    }

    [TestMethod]
    [DataRow(GradientSpread.Pad, 0.0, 0.0, 2.0, 200.0)] // Radius 0 is at the offset 0
    [DataRow(GradientSpread.Repeat, 2.0, 200.0, 5.0, 500.0)] // From -1 to 2, and one repetition later
    [DataRow(GradientSpread.Reflect, 5.0, 500.0, 8.0, 800.0)] // The one after that has the same direction
    public void Circles_HaveNoRadiusBelowZero(GradientSpread spread, double start, double startRadius, double end, double endRadius)
    {
        var gradient = (RadialGradient)Record(new Radial(new(0, 0), 0, new(10, 0), 100, spread, (-1, 0, 1), (2, TextColor, 1)), Colors.Black);
        Assert.AreEqual((new PointF64(start * 10, 0), startRadius, new PointF64(end * 10, 0), endRadius), (gradient.StartCenter, gradient.StartRadius, gradient.EndCenter, gradient.EndRadius));
        Assert.AreEqual(spread == GradientSpread.Pad ? 2 / 3f : 1, GetColor(gradient, 0).R, 1e-6f);

        // The same circles from the other side
        gradient = (RadialGradient)Record(new Radial(new(10, 0), 100, new(0, 0), 0, spread, (-1, TextColor, 1), (2, 0, 1)), Colors.Black);
        Assert.AreEqual(startRadius, gradient.EndRadius);
        Assert.AreEqual(endRadius, gradient.StartRadius);
        Assert.AreEqual(spread == GradientSpread.Pad ? 2 / 3f : 1, GetColor(gradient, 1).R, 1e-6f);

        // The color of a font that is at the start or the end can be between two stops.
        static Color GetColor(Gradient gradient, double offset)
        {
            var stops = gradient.Stops;
            var next = 1;
            while (next < stops.Length - 1 && stops[next].Offset <= offset)
            {
                next++;
            }
            var (before, after) = (stops[next - 1], stops[next]);
            return Color.Lerp(before.Color, after.Color, (offset - before.Offset) / (after.Offset - before.Offset));
        }
    }

    [TestMethod]
    public void Gradient_HasTheSpaceOfItsPaint()
    {
        // The outline is moved, and its paint is larger.
        var paint = new Transformed(Matrix3x2F64.CreateScale(2), new Linear(new(0, 0), new(100, 0), new(0, 100), GradientSpread.Pad, (0, 0, 1), (1, TextColor, 1)));
        var gradient = Record(new Transformed(Matrix3x2F64.CreateTranslation(30, 0), new Shape(1, paint)), Colors.Black, isShape: true);
        Assert.IsLessThan(1e-9, (gradient.Transform.Transform(new PointF64(100, 100)) - new PointF64(200, 200)).Length);
    }

    [TestMethod]
    public void OutlinesInOutlines_AreClips()
    {
        var painter = new GlyphPainter();
        var font = CreateFont().Add(2, new PathBuilder().AddPolygon(new(0, 0), new(400, 100), new(100, 400)).Build())
            .Add(10, new Layers(new Shape(2, new Layers(new Shape(1, new Solid(0, 1)), new Solid(0, 1))), new Shape(1, new Solid(0, 1))));
        Assert.IsTrue(painter.TryRecord(font, 10, Colors.Black, out var picture));
        var content = picture.Content;
        Assert.AreEqual(3, content.Commands.Length);
        Assert.AreEqual(2, content.Clips.Length, "The box of the font, and the outline around the first shape");
        Assert.AreEqual((2, 1, 1), (content.Commands[0].Clip, content.Commands[1].Clip, content.Commands[2].Clip));
    }

    [TestMethod]
    public void Groups_AreLayers()
    {
        var (fill, shape) = (new Solid(0, 1), new Shape(2, new Solid(TextColor, 1)));
        CheckGraph(new Composite(shape, BlendMode.SourceOver, fill), "Rect, Path"); // The same without the group
        CheckGraph(new Composite(fill, BlendMode.SourceIn, shape), "SourceOver(Path, SourceIn(Rect))");
        CheckGraph(new Composite(shape, BlendMode.Destination, fill), "Rect");

        // An outline cuts a group once. If there is only one shape in it, both are the same.
        CheckGraph(new Shape(1, new Composite(shape, BlendMode.SourceOver, fill)), "Clip SourceOver(Rect, Path)");
        CheckGraph(new Shape(1, new Composite(shape, BlendMode.Multiply, fill)), "Clip SourceOver(Rect, Multiply(Path))");
        CheckGraph(new Shape(1, new Composite(shape, BlendMode.Destination, fill)), "Clip Rect");

        // In the group, only its own outlines count, and after it the one around it again.
        CheckGraph(new Shape(1, new Layers(new Composite(new Shape(2, shape), BlendMode.Xor, fill), fill)), "Clip SourceOver(Rect, Xor(Clip Path)), Rect");

        static void CheckGraph(InventedFont.Paint graph, string expected)
        {
            // Glyph 1 is a square, and glyph 2 is none.
            var font = CreateFont().Add(2, new PathBuilder().AddPolygon(new(0, 0), new(400, 100), new(100, 400)).Build()).Add(10, graph);
            Assert.IsTrue(new GlyphPainter().TryRecord(font, 10, Colors.Black, out var picture));

            // The box of the font is around everything.
            Assert.AreEqual(expected, Describe(picture.Content, 1), $"{graph}");
            Assert.AreEqual(PictureEffects.None, picture.Effects);
        }
    }

    [TestMethod]
    [DataRow(BlendMode.Multiply, "Rect, Multiply(Rect)")]
    [DataRow(BlendMode.Clear, "Rect, Clear()")]
    [DataRow((BlendMode)(-1), "Rect, Rect")]
    [DataRow((BlendMode)99, "Rect, Rect")]
    public void AModeWithoutAGroupAroundIt_IsAnEffect(BlendMode mode, string expected)
    {
        var painter = new GlyphPainter();
        var source = new PaintedSource(target =>
        {
            target.Fill(new GlyphColor(Colors.Red));
            target.PushGroup();
            target.Fill(new GlyphColor(Colors.Blue));
            target.PopGroup(mode);
        });
        Assert.IsTrue(painter.TryRecord(source, 0, Colors.Black, out var picture));
        Assert.AreEqual(expected, Describe(picture.Content, 0));
        Assert.AreEqual(expected.Contains('(') ? mode.GetEffects() : PictureEffects.None, picture.Effects);

        // An exception in a group leaves nothing for the next glyph.
        var broken = new PaintedSource(target =>
        {
            target.PushClip(new RectF64(0, 0, 1, 1));
            target.PushGroup();
            throw new InvalidOperationException();
        });
        Assert.ThrowsExactly<InvalidOperationException>(() => painter.TryRecord(broken, 0, Colors.Black, out _));
        Assert.IsTrue(painter.TryRecord(source, 0, Colors.Black, out picture));
        Assert.AreEqual(expected, Describe(picture.Content, 0));
    }

    [TestMethod]
    public void AnOutline_IsNotRecorded() => Assert.IsFalse(new GlyphPainter().TryRecord(CreateFont(), 1, Colors.Black, out _));

    [TestMethod]
    public void Bitmaps_AreDecoded()
    {
        byte[] pixels = [255, 0, 0, 255, 0, 0, 128, 128];
        var bounds = new RectF64(0, -1, 2, 0);
        var painter = new GlyphPainter();
        Assert.IsTrue(painter.TryRecord(new BitmapFont(BitmapFont.Raw, pixels), 0, s_blue, out var picture));
        CheckImage(picture, BitmapFormat.Bgra8Srgb);

        using var file = new MemoryStream();
        new Bitmap(new(2, 1), BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear, pixels).Save(file, new PngEncodeOptions());
        Assert.IsTrue(painter.TryRecord(new BitmapFont(BitmapFont.File, file.ToArray()), 0, s_blue, out picture));
        CheckImage(picture, BitmapFormat.Rgba8Srgb);

        foreach (var damaged in (byte[][])[[], [1, 2, 3], file.ToArray()[..40]])
        {
            Assert.IsFalse(painter.TryRecord(new BitmapFont(BitmapFont.File, damaged), 0, s_blue, out _));
        }

        void CheckImage(Picture picture, BitmapFormat format)
        {
            var content = picture.Content;
            Assert.AreEqual(1, content.Commands.Length);
            Assert.AreEqual(bounds, picture.Bounds);
            Assert.AreEqual(1, content.Commands[0].Opacity);
            var image = (Bitmap)content.GetImage(content.Commands[0]);
            Assert.AreEqual((new Size32(2, 1), format), (image.Size, image.Format));
        }
    }

    [TestMethod]
    public void AnIncompletePaintingReleasesItsRecording()
    {
        WeakReference<GeometryPath>? outline = null;
        var source = new PaintedSource(target =>
        {
            // The path and the decoded bitmap belong to the same abandoned recording.
            var path = new PathBuilder().AddPolygon(new(0, 0), new(1, 0), new(0, -1)).Build();
            outline = new(path);
            target.PushClip(path);
            target.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded([0, 0, 255, 255], new(1, 1), path.Bounds));
            target.PopClip();
            target.DrawBitmap(GlyphBitmap.FromFile([1, 2, 3], path.Bounds));
        });
        var paintings = new GlyphPaintings();
        Assert.IsNull(paintings.Get(source, 0, Colors.Black));
        paintings.TrimTo(0);
        Assert.IsNotNull(outline);
        GC.Collect();
        Assert.IsFalse(outline.TryGetTarget(out _));
        GC.KeepAlive(paintings);
    }

    [TestMethod]
    public void RawPixels_AreMultipliedAfterEncoding()
    {
        // A row for each alpha, with all numbers for blue
        var pixels = new byte[256 * 256 * 4];
        for (var i = 0; i < 256 * 256; i++)
        {
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 3]) = ((byte)i, 255, (byte)(i >> 8));
        }
        var source = new PaintedSource(target => target.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded(pixels, new(256, 256), new(0, -1, 1, 0))));
        Assert.IsTrue(new GlyphPainter().TryRecord(source, 0, Colors.Black, out var picture));
        var image = (Bitmap)picture.Content.GetImage(picture.Content.Commands[0]);
        Assert.AreEqual((BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded), (image.Format, image.Alpha));
        CollectionAssert.AreEqual(pixels, image.Pixels.ToArray());
        var straight = image.ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight);
        for (var i = 0; i < 256 * 256; i++)
        {
            // More than the alpha is no color. It counts as the largest one.
            var (blue, alpha) = (i & 255, i >> 8);
            var expected = alpha == 0 ? 0 : Math.Min(blue * 255.0 / alpha, 255);
            var actual = straight.Pixels.Slice(i * 4, 4);
            Assert.AreEqual(expected, actual[0], 0.5001, $"{blue} with the alpha {alpha}");
            Assert.AreEqual((alpha == 0 ? 0 : 255, 0, alpha), ((int)actual[1], (int)actual[2], (int)actual[3]));
        }
    }

    // The kinds of the commands, with the ones in a layer behind its mode. The first clips are around everything.
    private static string Describe(PictureContent content, int clipCount)
    {
        var commands = new List<string>();
        foreach (ref readonly var command in content.Commands)
        {
            var text = $"{command.Kind}";
            if (command.Kind == PictureCommandKind.Layer)
            {
                ref readonly var layer = ref content.GetLayer(command);
                text = $"{layer.Style.BlendMode}({Describe(content.GetContent(layer), 0)})";
            }
            commands.Add(command.Clip > clipCount ? $"Clip {text}" : text);
        }
        return string.Join(", ", commands);
    }

    // Gets the gradient of a paint in an outline.
    private static Gradient Record(InventedFont.Paint paint, Color textColor, bool isShape = false)
    {
        Assert.IsTrue(new GlyphPainter().TryRecord(CreateFont().Add(10, isShape ? paint : new Shape(1, paint)), 10, textColor, out var picture));
        return (Gradient)picture.Content.GetSource(picture.Content.Commands[0]);
    }

    // Glyph 1 is a square with a side of half the font.
    private static InventedFont CreateFont() => new InventedFont(Color.FromLinear(1, 0, 0)).Add(1, new PathBuilder().AddRect(new(0, 0, 500, 500)).Build());

    private sealed class PaintedSource(Action<IGlyphPainter> paint) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            paint(painter);
            return true;
        }
    }

    private sealed class BitmapFont(bool isFile, byte[] data) : GlyphSource
    {
        public const bool File = true;
        public const bool Raw = false;

        public override GlyphKind GetKind(uint glyph) => GlyphKind.Painting;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 2, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            painter.DrawBitmap(isFile ? GlyphBitmap.FromFile(data, GetBounds(glyph)) : GlyphBitmap.FromBgra8PremultipliedEncoded(data, new(2, 1), GetBounds(glyph)));
            return true;
        }
    }
}
