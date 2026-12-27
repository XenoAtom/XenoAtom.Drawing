using System.Buffers;

namespace XenoAtom.Drawing.Processes.Tests;

// Keep each loop over the public enum. A newly added value must make the trip too.
[TestClass]
public sealed class EnumTests
{
    private static readonly RectF64 s_box = new(0, 0, 32, 32);

    private static readonly GeometryPath s_path = new PathBuilder().MoveTo(new(1, 2)).LineTo(new(15, 2))
        .QuadraticTo(new(30, 2), new(30, 15)).CubicTo(new(22, 32), new(3, 25), new(2, 15)).Close().Build();

    private static Picture Copy(Picture picture)
    {
        var bytes = new ArrayBufferWriter<byte>();
        new PictureWriter().Write(picture, bytes);
        if (!new PictureLoader().TryLoad(bytes.WrittenSpan, out var copy, out var error))
        {
            throw new InvalidDataException(error);
        }
        return copy;
    }

    private static PictureReader First(PictureRecorder recorder)
    {
        var reader = Copy(recorder.Finish()).Read();
        Assert.IsTrue(reader.MoveNext());
        return reader;
    }

    [TestMethod]
    public void ShapesAndGradients()
    {
        var recorder = new PictureRecorder();
        foreach (var cap in Enum.GetValues<LineCap>())
        foreach (var join in Enum.GetValues<LineJoin>())
        {
            var stroke = new Stroke(1) { Cap = cap, Join = join };
            recorder.Stroke(s_path, stroke, Colors.Blue);
            var reader = First(recorder);
            Assert.AreEqual(stroke, reader.Stroke);
            CollectionAssert.AreEquivalent(Enum.GetValues<PathVerb>(), reader.Path.Verbs.ToArray());
        }
        foreach (var rule in Enum.GetValues<FillRule>())
        {
            recorder.Fill(s_path, rule, Colors.Teal);
            Assert.AreEqual(rule, First(recorder).FillRule);
        }
        foreach (var space in Enum.GetValues<ColorSpace>())
        foreach (var spread in Enum.GetValues<GradientSpread>())
        foreach (var hue in Enum.GetValues<HueDirection>())
        {
            var gradient = new LinearGradient(default, new(1, 0), Colors.Red, Colors.Blue)
            {
                Interpolation = space, Spread = spread, HueDirection = hue,
            };
            recorder.FillRect(s_box, gradient);
            var copy = First(recorder).Paint.Source as Gradient;
            Assert.IsNotNull(copy);
            Assert.AreEqual((space, spread, hue), (copy.Interpolation, copy.Spread, copy.HueDirection));
            Assert.IsNull(copy.Gamut);
        }
        foreach (var gamut in Enum.GetValues<ColorSpace>())
        {
            GradientStop[] stops = [new(0, Colors.Red), new(1, Colors.Blue)];
            Gradient[] gradients =
            [
                new LinearGradient(default, new(1, 0), stops) { Gamut = gamut },
                new RadialGradient(default, 1, stops) { Gamut = gamut },
                new SweepGradient(default, stops) { Gamut = gamut },
            ];
            foreach (var gradient in gradients)
            {
                recorder.FillRect(s_box, gradient);
                var copy = First(recorder).Paint.Source as Gradient;
                Assert.IsNotNull(copy);
                Assert.AreEqual(gamut, copy.Gamut, gradient.GetType().Name);
            }
        }
    }

    [TestMethod]
    public void ImagesAndPatterns()
    {
        var recorder = new PictureRecorder();
        var bitmap = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]);
        foreach (var tile in Enum.GetValues<ImageTile>())
        foreach (var filter in Enum.GetValues<ImageFilter>())
        {
            recorder.FillRect(s_box, new ImagePattern(bitmap) { TileX = tile, TileY = tile, Filter = filter });
            var pattern = First(recorder).Paint.Source as ImagePattern;
            Assert.IsNotNull(pattern);
            Assert.AreEqual((tile, tile, filter), (pattern.TileX, pattern.TileY, pattern.Filter));
            recorder.DrawImage(bitmap, s_box, new ImageOptions { Filter = filter });
            Assert.AreEqual(filter, First(recorder).ImageOptions.Filter);
        }

        // All BitmapFormat and BitmapAlpha pairs are also checked for pixel equality in FrameTests.
        foreach (var primaries in Enum.GetValues<ColorPrimaries>())
        {
            var channel = new GainMapChannel { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 };
            var metadata = new GainMapMetadata { Red = channel, Green = channel, Blue = channel, Primaries = primaries, AlternateHeadroom = 4 };
            recorder.DrawImage(new GainMapImage(bitmap, bitmap, metadata), s_box);
            Assert.AreEqual(primaries, ((GainMapImage)First(recorder).Image).Metadata.Primaries);
        }
        foreach (var space in Enum.GetValues<BlendSpace>())
        {
            recorder.FillRect(s_box, Colors.Gold);
            var panel = recorder.Finish();
            recorder.DrawImage(new PictureImage(panel, s_box, new(32, 32)) { BlendSpace = space }, s_box);
            Assert.AreEqual(space, ((PictureImage)First(recorder).Image).BlendSpace);
        }
    }

    [TestMethod]
    public void FilterSteps()
    {
        foreach (var space in Enum.GetValues<BlendSpace>())
        {
            Assert.AreEqual(space, CopyStep(new BlurFilter(2) { BlendSpace = space }).BlendSpace);
        }
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            Assert.AreEqual(mode, CopyStep(new BlendFilter(mode, LayerFilter.Source)).Mode);
        }
        foreach (var channel in Enum.GetValues<ColorChannel>())
        {
            var step = CopyStep(new DisplacementFilter(LayerFilter.Source, 2) { ChannelX = channel, ChannelY = channel });
            Assert.AreEqual((channel, channel), (step.ChannelX, step.ChannelY));
        }
        foreach (var kind in Enum.GetValues<LightSourceKind>())
        {
            var light = kind switch
            {
                LightSourceKind.Distant => LightSource.CreateDistant(35, 40),
                LightSourceKind.Point => LightSource.CreatePoint(new(1, 2), 3),
                LightSourceKind.Spot => LightSource.CreateSpot(new(1, 2), 3, new(4, 5), 6, 7),
                _ => throw new AssertFailedException($"Missing light {kind}."),
            };
            Assert.AreEqual(light, CopyStep(new DiffuseLightFilter(light)).Light);
        }
        foreach (var kind in Enum.GetValues<ColorCurveKind>())
        {
            var curve = kind switch
            {
                ColorCurveKind.None => default,
                ColorCurveKind.Line => ColorCurve.CreateLine(2, 0.1),
                ColorCurveKind.Power => ColorCurve.CreatePower(0.7, 2, 0.1),
                ColorCurveKind.Steps => ColorCurve.CreateSteps(0, 0.7, 1),
                ColorCurveKind.Table => ColorCurve.CreateTable(0, 0.7, 1),
                _ => throw new AssertFailedException($"Missing curve {kind}."),
            };
            Assert.AreEqual(curve, CopyStep(new ColorCurveFilter { Red = curve }).Red);
        }

        static T CopyStep<T>(T filter) where T : LayerFilter
        {
            var recorder = new PictureRecorder();
            // A Clear blend has empty bounds by itself. Keep a second input so every step survives recording.
            using (recorder.Layer(new LayerOptions { Filter = new MergeFilter(LayerFilter.Source, filter) }))
            {
                recorder.FillRect(s_box, Colors.Red);
            }
            var merge = First(recorder).LayerOptions.Filter as MergeFilter;
            Assert.IsNotNull(merge);
            var copy = merge.Inputs[1] as T;
            Assert.IsNotNull(copy);
            return copy;
        }
    }

    [TestMethod]
    public void AllItemsAndGlyphKinds()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(s_box, Colors.Red);
        var child = recorder.Finish();
        var rounded = new RoundedRectF64(s_box, 3);
        var stroke = new Stroke(1);
        using (recorder.Mark(1))
        using (recorder.Space())
        using (recorder.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
        using (recorder.SharpEdges())
        using (recorder.Layer(0.5))
        {
            recorder.Draw(child);
            recorder.FillRect(s_box, Colors.Gold);
            recorder.StrokeRect(s_box, stroke, Colors.Gold);
            recorder.FillRoundedRect(rounded, Colors.Gold);
            recorder.StrokeRoundedRect(rounded, stroke, Colors.Gold);
            recorder.FillEllipse(s_box, Colors.Gold);
            recorder.StrokeEllipse(s_box, stroke, Colors.Gold);
            recorder.StrokeLine(new(1, 1), new(10, 10), stroke, Colors.Gold);
            recorder.Fill(s_path, Colors.Gold);
            recorder.Stroke(s_path, stroke, Colors.Gold);
            recorder.DrawGlyphs(new GlyphRun(new ResourceTests.Icons(), 8, [1, 4, uint.MaxValue], [new(0, 8), new(9, 8), new(18, 8)]), Colors.Blue);
            recorder.DrawImage(new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]), s_box);
            recorder.DrawShadow(rounded, new Shadow { Color = Colors.Blue, Blur = 2 });
            recorder.DrawBackdrop(rounded, new Backdrop { Blur = 2 });
            using (recorder.Clip(s_box))
            using (recorder.Clip(rounded))
            using (recorder.Clip(s_path))
            using (recorder.Clip([new ClipShape(s_path), new ClipShape(s_path) { Transform = Matrix3x2F64.CreateTranslation(1, 0) }]))
            {
                recorder.FillRect(s_box, Colors.Gold);
            }
        }
        var reader = Copy(recorder.Finish()).Read();
        var items = new HashSet<PictureItemKind> { reader.Kind };
        while (reader.MoveNext())
        {
            items.Add(reader.Kind);
            if (reader.Kind == PictureItemKind.Glyphs)
            {
                var source = reader.Glyphs.Source;
                CollectionAssert.AreEquivalent(Enum.GetValues<GlyphKind>(), reader.Glyphs.Glyphs.ToArray().Select(source.GetKind).ToArray());
                var painter = new ResourceTests.ClipReader();
                Assert.IsTrue(source.TryPaint(4, painter));
                CollectionAssert.AreEquivalent(Enum.GetValues<GlyphBitmapFormat>(), painter.Formats.ToArray());
            }
        }
        CollectionAssert.AreEquivalent(Enum.GetValues<PictureItemKind>(), items.ToArray());
    }
}
