using System.Buffers;

namespace XenoAtom.Drawing.Processes.Tests;

[TestClass]
public sealed class ResourceTests
{
    private readonly ArrayBufferWriter<byte> _buffer = new();

    private readonly PictureWriter _writer = new();

    private readonly PictureLoader _loader = new();

    private Picture Send(Picture picture, PictureLoader? loader = null)
    {
        _buffer.ResetWrittenCount();
        _writer.Write(picture, _buffer);
        if (!(loader ?? _loader).TryLoad(_buffer.WrittenSpan, out var copy, out var error))
        {
            throw new InvalidDataException(error);
        }
        return copy;
    }

    [TestMethod]
    public void OneSourceGainsOnlyTheNewGlyphs()
    {
        var font = new Icons();
        var run = new GlyphRun(font, 12, [1, 2, 1], [new(0, 12), new(14, 12), new(28, 12)],
            [default, new GlyphRotation(0.01), default], "aba", [new(0, 1), new(1, 2), new(2, 3)]) { IsVertical = true };
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(run, Colors.Red);
        var original = recorder.Finish();
        var copy = Send(original);
        Assert.AreEqual(2, font.Outlines);
        Assert.AreEqual(1, font.Paintings);
        var r = copy.Read();
        Assert.IsTrue(r.MoveNext());
        var loaded = r.Glyphs;
        Assert.AreNotSame(font, loaded.Source);
        Assert.AreEqual(font.CapHeightEm, loaded.Source.CapHeightEm);
        Assert.AreEqual(font.XHeightEm, loaded.Source.XHeightEm);
        Assert.AreEqual(run.Text, loaded.Text);
        Assert.AreEqual(run.IsVertical, loaded.IsVertical);
        Assert.IsTrue(run.Clusters.SequenceEqual(loaded.Clusters));
        Assert.IsTrue(run.Rotations.SequenceEqual(loaded.Rotations));
        var nextRun = new GlyphRun(font, 10, [2, 3], [new(10, 25), new(0, 25)]);
        recorder.DrawGlyphs(run, Colors.Teal);
        recorder.DrawGlyphs(nextRun, Colors.Teal);
        var next = Send(recorder.Finish()).Read();
        Assert.AreEqual(3, font.Outlines);
        Assert.AreEqual(1, font.Paintings);
        Assert.IsTrue(next.MoveNext());
        Assert.AreSame(loaded, next.Glyphs);
        Assert.IsTrue(next.MoveNext());
        Assert.AreSame(loaded.Source, next.Glyphs.Source);
        Assert.AreEqual(GlyphKind.Empty, loaded.Source.GetKind(77));
        Assert.IsTrue(original.ToBitmap(new(48, 30)).Pixels.SequenceEqual(copy.ToBitmap(new(48, 30)).Pixels));
    }

    [TestMethod]
    public void PaintedGlyphsReuseTheirClipPathAcrossRuns()
    {
        var source = new Icons();
        var recorder = new PictureRecorder();
        var first = ReadClip(2);
        Assert.AreSame(first, ReadClip(4));
        Assert.AreNotSame(source.Clip, first);

        GeometryPath ReadClip(uint number)
        {
            recorder.DrawGlyphs(new GlyphRun(source, 12, [number], [new(0, 12)]), Colors.Red);
            var reader = Send(recorder.Finish()).Read();
            Assert.IsTrue(reader.MoveNext());
            var painter = new ClipReader();
            Assert.IsTrue(reader.Glyphs.Source.TryPaint(number, painter));
            Assert.IsNotNull(painter.Path);
            return painter.Path;
        }
    }

    internal sealed class ClipReader : IGlyphPainter
    {
        public GeometryPath? Path { get; private set; }

        public HashSet<GlyphBitmapFormat> Formats { get; } = [];

        public void PushClip(GeometryPath outline) => Path = outline;

        public void PushClip(RectF64 rect) { }

        public void PopClip() { }

        public void PushTransform(in Matrix3x2F64 transform) { }

        public void PopTransform() { }

        public void PushGroup() { }

        public void PopGroup(BlendMode mode) { }

        public void Fill(GlyphColor color) { }

        public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors) { }

        public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors) { }

        public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors) { }

        public void DrawBitmap(in GlyphBitmap bitmap) => Formats.Add(bitmap.Format);
    }

    [TestMethod]
    public void RejectedNewRunDoesNotExtendAnExistingSource()
    {
        var source = new Icons();
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new GlyphRun(source, 12, [1], [new(0, 12)]), Colors.Red);
        var old = Send(recorder.Finish()).Read();
        Assert.IsTrue(old.MoveNext());
        var loaded = old.Glyphs.Source;
        recorder.DrawGlyphs(new GlyphRun(source, 12, [2], [new(0, 12)]), Colors.Teal);
        _buffer.ResetWrittenCount();
        _writer.Write(recorder.Finish(), _buffer);
        Assert.IsFalse(_loader.TryLoad(_buffer.WrittenSpan[..^1], out _, out _));
        Assert.AreEqual(GlyphKind.Empty, loaded.GetKind(2));
    }

    [TestMethod]
    public void SharedFilterStepsPicturesAndChanges()
    {
        var r = new PictureRecorder();
        r.FillEllipse(new(1, 2, 14, 15), Colors.Teal);
        var panel = r.Finish();
        var image = new PictureImage(panel, new(0, 0, 16, 16), new(16, 16)) { BlendSpace = BlendSpace.EncodedSrgb };
        var shared = new BlurFilter(2) { Region = new RectF64(0, 0, 16, 16), Quality = BlurQuality.Fast };
        var shadow = new DropShadowFilter(new SizeF64(2, 3), 6, Colors.Black) { Quality = BlurQuality.Exact };
        var filter = new MergeFilter(shared, new PictureFilter(panel), new OffsetFilter(new(1, 1)) { Input = shared }, shadow);
        r.Draw(panel);
        r.DrawImage(image, new(0, 0, 16, 16));
        r.DrawBackdrop(new RectF64(0, 0, 8, 8), new Backdrop { Blur = 8, BlurQuality = BlurQuality.Fast });
        using (r.Layer(new LayerOptions { Blur = 4, BlurQuality = BlurQuality.Exact }))
        {
            r.FillRect(new(0, 0, 4, 4), Colors.Red);
        }
        using (r.Layer(new LayerOptions { Filter = filter, BackdropFilter = shared, BackdropArea = new RectF64(0, 0, 16, 16) },
            [new FilterChange(shared, 4), new FilterChange(shared, new RectF64(0, 0, 12, 12))]))
        {
            r.FillRect(new(0, 0, 8, 8), Colors.Gold);
        }
        var original = r.Finish();
        var page = Send(original);
        var reader = page.Read();
        Assert.IsTrue(reader.MoveNext());
        var child = reader.Picture;
        Assert.IsTrue(reader.MoveNext());
        Assert.AreSame(child, ((PictureImage)reader.Image).Picture);
        Assert.IsTrue(reader.MoveNext());
        Assert.AreEqual(BlurQuality.Fast, reader.Backdrop.BlurQuality);
        Assert.IsTrue(reader.MoveNext());
        Assert.AreEqual(BlurQuality.Exact, reader.LayerOptions.BlurQuality);
        Assert.IsTrue(reader.MoveNext()); // FillRect inside layer
        Assert.IsTrue(reader.MoveNext()); // EndLayer
        Assert.IsTrue(reader.MoveNext());
        var layer = reader.LayerOptions;
        var merge = layer.Filter as MergeFilter;
        Assert.IsNotNull(merge);
        Assert.AreEqual(BlurQuality.Fast, ((BlurFilter)merge.Inputs[0]).Quality);
        Assert.AreEqual(BlurQuality.Exact, ((DropShadowFilter)merge.Inputs[3]).Quality);
        Assert.AreSame(child, ((PictureFilter)merge.Inputs[1]).Picture);
        Assert.AreSame(merge.Inputs[0], ((OffsetFilter)merge.Inputs[2]).Input);
        Assert.AreSame(merge.Inputs[0], layer.BackdropFilter);
        var changes = reader.ReadFilterChanges();
        var count = 0;
        while (changes.MoveNext())
        {
            var change = changes.Current;
            Assert.AreSame(layer.BackdropFilter, change.Step);
            if (change.IsRegion)
            {
                Assert.AreEqual(new RectF64(0, 0, 12, 12), change.GetRegion());
            }
            else
            {
                Assert.AreEqual(new SizeF64(4, 4), change.GetBlur());
            }
            count++;
        }
        Assert.AreEqual(2, count);
        Assert.IsTrue(original.ToBitmap(new(16, 16)).Pixels.SequenceEqual(page.ToBitmap(new(16, 16)).Pixels));
    }

    [TestMethod]
    public void PathBuilderSpaceIsAvailableForTheNextPath()
    {
        var recorder = new PictureRecorder();
        for (var i = 0; i < 80; i++)
        {
            var path = new PathBuilder().MoveTo(default);
            for (var j = 0; j < 256; j++)
            {
                path.LineTo(new(j, j % 3));
            }
            recorder.Fill(path.Close().Build(), Colors.Teal);
        }
        var picture = recorder.Finish();
        var loader = new PictureLoader { MaxBytes = 1 << 20 };
        Assert.IsFalse(Send(picture, loader).IsEmpty);
        Assert.IsFalse(new PictureLoader { MaxBytes = 12_000 }.TryLoad(_buffer.WrittenSpan, out _, out _));
    }

    [TestMethod]
    public void EmptyPictureInFilterAddsNoNesting()
    {
        var recorder = new PictureRecorder();
        var filter = new MergeFilter(LayerFilter.Source, new PictureFilter(Picture.Empty));
        using (recorder.Layer(new LayerOptions { Filter = filter }))
        {
            recorder.FillRect(new(0, 0, 8, 8), Colors.Teal);
        }
        var picture = recorder.Finish();
        for (var depth = 1; depth < Picture.MaxDepth; depth++)
        {
            recorder.Draw(picture);
            picture = recorder.Finish();
        }
        Assert.IsFalse(picture.IsEmpty);
        Assert.IsFalse(Send(picture).IsEmpty);
    }

    [TestMethod]
    public void SharedFilterStepsCountOnce()
    {
        var recorder = new PictureRecorder();
        var filter = LayerFilter.Source;
        for (var i = 0; i < 8; i++)
        {
            filter = new MergeFilter(filter, filter);
        }
        for (var i = 0; i < 32; i++)
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(0, 0, 8, 8), Colors.Gold);
        }
        Assert.IsFalse(Send(recorder.Finish(), new PictureLoader { MaxBytes = 8 << 20 }).IsEmpty);
    }

    [TestMethod]
    public void UnknownUnionRuleAndStrokeJoinKeepTheirDrawingDefaults()
    {
        var r = new PictureRecorder();
        var path = new PathBuilder().MoveTo(new(2, 4)).LineTo(new(12, 4)).LineTo(new(12, 14)).Build();
        var left = new PathBuilder().AddRect(new(0, 0, 10, 16)).Build();
        var right = new PathBuilder().AddRect(new(8, 0, 16, 16)).Build();
        using (r.Clip([new ClipShape(left) { FillRule = (FillRule)99 }, new ClipShape(right)]))
        {
            r.Stroke(path, new Stroke(6) { Join = (LineJoin)99 }, Colors.Red);
        }
        var picture = r.Finish();
        Assert.IsTrue(picture.ToBitmap(new(16, 16)).Pixels.SequenceEqual(Send(picture).ToBitmap(new(16, 16)).Pixels));
    }

    [TestMethod]
    public void UnrecognizedEnumValuesHaveTheirDrawingDefaults()
    {
        var r = new PictureRecorder();
        var blur = new BlurFilter(2) { Edges = (ImageTile)99 };
        var map = new DisplacementFilter(blur, 1) { ChannelX = (ColorChannel)101 };
        var blend = new BlendFilter((BlendMode)99, map);
        using (r.Layer(new LayerOptions { Filter = blend }))
        {
            r.FillRect(new(0, 0, 8, 8), Colors.Teal);
        }
        var original = r.Finish();
        var page = Send(original);
        Assert.IsTrue(original.ToBitmap(new(8, 8)).Pixels.SequenceEqual(page.ToBitmap(new(8, 8)).Pixels));
    }

    [TestMethod]
    public void GainMapSharesBothBitmaps()
    {
        var baseImage = new Bitmap(new(1, 1), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, [80, 16, 24, 255]);
        var gainMap = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [165]);
        var channel = new GainMapChannel { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 };
        var metadata = new GainMapMetadata
        {
            Red = channel, Green = channel, Blue = channel,
            Primaries = ColorPrimaries.DisplayP3, BaseHeadroom = 1, AlternateHeadroom = 4,
        };
        var r = new PictureRecorder();
        r.DrawImage(new GainMapImage(baseImage, gainMap, metadata), new(0, 0, 8, 8));
        r.DrawImage(baseImage, new(8, 0, 16, 8));
        r.DrawImage(gainMap, new(16, 0, 24, 8));
        var reader = Send(r.Finish()).Read();
        Assert.IsTrue(reader.MoveNext());
        var copy = (GainMapImage)reader.Image;
        Assert.AreEqual(metadata, copy.Metadata);
        Assert.IsTrue(reader.MoveNext());
        Assert.AreSame(copy.Base, reader.Image);
        Assert.IsTrue(reader.MoveNext());
        Assert.AreSame(copy.GainMap, reader.Image);
    }

    internal sealed class Icons : GlyphSource
    {
        public int Outlines;
        public int Paintings;

        public override double XHeightEm => 0.5;

        public override double CapHeightEm => 0.75;

        public GeometryPath Clip { get; } = new PathBuilder().AddRect(new(0, -1, 1, 0)).Build();

        public override GlyphKind GetKind(uint glyph) => glyph switch
        {
            uint.MaxValue => GlyphKind.Empty,
            2 or 4 => GlyphKind.Painting,
            _ => GlyphKind.Outline,
        };

        public override RectF64 GetBounds(uint glyph) => glyph == uint.MaxValue ? default : new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            Outlines++;
            if (glyph == uint.MaxValue)
            {
                return false;
            }
            builder.AddRect(GetBounds(glyph));
            return true;
        }

        public override bool TryPaint(uint glyph, IGlyphPainter painter)
        {
            Paintings++;
            painter.PushTransform(Matrix3x2F64.Identity);
            painter.PushClip(Clip);
            painter.PushGroup();
            var line = new GlyphColorLine([new(0, GlyphColor.FromText(1)), new(1, new GlyphColor(Colors.Blue))], GradientSpread.Pad);
            painter.FillLinear(new(0, 0), new(1, 0), line);
            painter.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded([0, 255, 0, 255], new(1, 1), new(0, -1, 0.5, 0)));
            if (glyph == 4)
            {
                var png = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [80]).Encode(PngEncodeOptions.Default);
                painter.DrawBitmap(GlyphBitmap.FromFile(png, new(0.5, -1, 1, 0)));
            }
            painter.PopGroup(BlendMode.SourceOver);
            painter.PopClip();
            painter.PopTransform();
            return true;
        }
    }
}
