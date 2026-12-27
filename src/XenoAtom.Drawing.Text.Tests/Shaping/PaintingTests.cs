using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text.Shaping;
using XenoAtom.Drawing.Text.Unicode;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Text.Tests.Shaping;

using Paint = InventedFont.Paint; // Here, because XenoAtom.Drawing has a Paint too.

[TestClass]
public sealed class PaintingTests
{
    // The glyph that gets a painting, and three whose outlines it uses.
    private const uint Painted = 1;
    private static readonly byte[] s_letters = File.ReadAllBytes(TestFonts.GetPath(TestFonts.NotoSans));
    private static readonly uint[] s_shapes = [.. "HOg".Select(letter => GetGlyph(TestFonts.NotoSans, letter.ToString()))];

    // The palette, and the box of a painting as InventedFont has it.
    private static readonly ColorRgba8[] s_palette = [new(230, 40, 30), new(20, 90, 220), new(250, 210, 20), new(10, 160, 80, 128)];
    private static readonly Rect32 s_box = new(-200, -400, 1200, 1200);
    private static readonly Color s_text = Color.FromSrgb(90, 0, 140);

    [TestMethod]
    [DataRow(TestFonts.EmojiLayers)]
    [DataRow(TestFonts.EmojiBitmaps)]
    public void Emoji_ArePaintings(string name)
    {
        var source = GetSource(name);
        foreach (var text in (string[])["😀", "👨‍👩‍👧", "1️⃣"])
        {
            var glyph = GetGlyph(name, text);
            Assert.AreEqual(GlyphKind.Painting, source.GetKind(glyph), text);
            var bounds = source.GetBounds(glyph);
            Assert.IsTrue(bounds.Width is > 0.8 and < 1.4 && bounds.Height is > 0.8 and < 1.4, $"{text}: {bounds}");
            Assert.IsTrue(bounds.Top < -0.7 && bounds.Bottom is > 0 and < 0.4, $"{text}: {bounds}");
        }
        Assert.ThrowsExactly<ArgumentNullException>(() => source.TryPaint(0, null!));
    }

    [TestMethod]
    [DataRow("😀")]
    [DataRow("👨‍👩‍👧")]
    [DataRow("1️⃣")]
    [DataRow("❤️")]
    [DataRow("👍")]
    [DataRow("🇫🇷")]
    public void Emoji_LookTheSame_AsLayersAndAsBitmaps(string text)
    {
        // Both fonts were made from the same pictures, with the same size and place. A bitmap only has an empty border.
        var layers = Draw(TestFonts.EmojiLayers, text);
        var bitmap = Draw(TestFonts.EmojiBitmaps, text);
        var difference = 0.0;
        for (var i = 0; i < layers.Length; i++)
        {
            var (a, b) = (layers[i].ToPremultiplied(), bitmap[i].ToPremultiplied());
            difference += (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + Math.Abs(a.Z - b.Z) + Math.Abs(a.W - b.W)) / 4;
        }
        Assert.IsLessThan(0.02, difference / layers.Length);

        static Color[] Draw(string name, string text)
        {
            const int Width = 136, Height = 128, Baseline = 101; // The bitmap has this size at 109 pixels per em, so its pixels are those of the picture.
            var source = GetSource(name);
            var glyph = GetGlyph(name, text);
            var picture = new ReferenceGlyphPainter(new(0, -Baseline, Width, Height - Baseline), Matrix3x2F64.CreateScale(109), s_text);
            Assert.IsTrue(source.TryPaint(glyph, new BitmapReader(picture)));
            return [.. Enumerable.Range(0, Width * Height).Select(i => picture[i % Width, i / Width - Baseline])];
        }
    }

    [TestMethod]
    public void AllGlyphs_GiveWhatTheirKindSays()
    {
        foreach (var name in TestFonts.All)
        {
            var source = GetSource(name);
            var count = ShapingCase.GetFace(name).GlyphCount;
            var paintings = 0;
            for (var glyph = 0u; glyph < count + 2; glyph++)
            {
                paintings += CheckPainting(source, glyph) ? 1 : 0;
            }
            Assert.AreEqual(name is TestFonts.EmojiLayers or TestFonts.EmojiBitmaps, paintings > 0, name);
        }
    }

    public static IEnumerable<object[]> Graphs
    {
        get
        {
            (double, int, float)[] stops = [(0, 0, 1), (0.4, 2, 0.5f), (1, 1, 1)];
            var solid = new Solid(0, 1);
            var letter = new Shape(s_shapes[0], solid);
            var round = new Shape(s_shapes[1], new Solid(1, 0.75f));
            yield return ["one color", letter];
            yield return ["color of the text", new Shape(s_shapes[2], new Solid(TextColor, 0.5f))];
            yield return ["alpha in the palette", new Shape(s_shapes[2], new Solid(3, 0.5f))];
            yield return ["everything", solid];
            yield return ["layers", new Layers(letter, round, new Layers(new Shape(s_shapes[2], new Solid(2, 1))))];
            foreach (var spread in Enum.GetValues<GradientSpread>())
            {
                yield return [$"linear {spread}", new Linear(new(100, 100), new(500, 300), new(0, 400), spread, stops)];
                yield return [$"radial {spread}", new Radial(new(400, 300), 50, new(500, 350), 300, spread, stops)];
                yield return [$"sweep {spread}", new Sweep(new(400, 300), 45, 200, spread, stops)];
            }
            yield return ["descending sweep", new Sweep(new(340, 220), 315, -45, GradientSpread.Reflect, stops)];
            yield return ["radial cone", new Radial(new(100, 100), 200, new(700, 700), 50, GradientSpread.Pad, stops)];
            yield return ["stops outside", new Linear(new(300, 0), new(600, 0), new(300, 100), GradientSpread.Pad, (-0.5, 0, 1), (1.5, 1, 1))];
            yield return ["two stops in one place", new Linear(new(0, 0), new(800, 0), new(0, 100), GradientSpread.Pad, (0, 0, 1), (0.5, 2, 1), (0.5, 1, 1), (1, 3, 1))];
            yield return ["transform", new Transformed(new(0.5, 0.25, -0.25, 0.75, 200, 50), new Shape(s_shapes[1], new Linear(new(0, 0), new(0, 700), new(100, 0), GradientSpread.Pad, stops)))];
            yield return ["transform in a shape", new Shape(s_shapes[1], new Transformed(new(1, 0, 0.5, 1, 0, 0), new Radial(new(200, 300), 0, new(200, 300), 400, GradientSpread.Pad, stops)))];
            foreach (var mode in Enum.GetValues<BlendMode>())
            {
                yield return [$"blend {mode}", new Composite(round, mode, letter)];
            }
            yield return ["blend in a blend", new Composite(new Composite(round, BlendMode.SourceOut, letter), BlendMode.Xor, new Shape(s_shapes[2], new Solid(2, 1)))];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Graphs))]
    public void Graph_LooksAsInTheInventedFont(string name, Paint paint)
    {
        // The same graph goes through a real table and HarfBuzz, and through the few lines of the invented font.
        var expected = new InventedFont([.. s_palette.Select(color => (Color)color)]);
        var letters = GetSource(TestFonts.NotoSans);
        foreach (var shape in s_shapes)
        {
            var outline = new PathBuilder();
            letters.TryGetOutline(shape, outline);
            expected.Add(shape, new PathBuilder().AddPath(outline.Build(), Matrix3x2F64.CreateScale(1000, -1000)).Build());
        }
        expected.Add(Painted, paint);
        var actual = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint)));
        Assert.AreEqual(GlyphKind.Painting, actual.GetKind(Painted));

        const int Size = 24;
        var pixels = new Rect32(-4, -24, 20, 8);
        var pictures = new[] { expected, actual }.Select(source =>
        {
            var picture = new ReferenceGlyphPainter(pixels, Matrix3x2F64.CreateScale(Size), s_text);
            Assert.IsTrue(source.TryPaint(Painted, picture));
            return picture;
        }).ToArray();
        var hasColor = false;
        for (var y = pixels.Top; y < pixels.Bottom; y++)
        {
            for (var x = pixels.Left; x < pixels.Right; x++)
            {
                var difference = pictures[0][x, y].ToPremultiplied() - pictures[1][x, y].ToPremultiplied();
                Assert.IsLessThan(0.02f, difference.Length(), $"{name}, pixel {x}, {y}: {pictures[0][x, y]} and {pictures[1][x, y]}");
                hasColor |= pictures[1][x, y].A > 0;
            }
        }
        Assert.AreEqual(name is not "blend Clear", hasColor, name);
    }

    [TestMethod]
    public void Layers_OfVersion0()
    {
        var source = CreateSource(ColorTables.CreateLayers((int)Painted, ((int)s_shapes[0], 1), ((int)s_shapes[2], TextColor)));
        Assert.AreEqual(GlyphKind.Painting, source.GetKind(Painted));
        Assert.AreEqual(GlyphKind.Outline, source.GetKind(s_shapes[0]));

        // Two outlines, so the bounds are those of both.
        var expected = RectF64.Union(source.GetBounds(s_shapes[0]), source.GetBounds(s_shapes[2]));
        var bounds = source.GetBounds(Painted);
        Assert.IsTrue(bounds.Inflate(1e-6).Contains(expected) && expected.Inflate(1e-6).Contains(bounds), $"{bounds} and {expected}");

        var painter = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, painter));
        CollectionAssert.AreEqual(new[] { new GlyphColor(s_palette[1]), GlyphColor.FromText(1) }, painter.Colors);
    }

    [TestMethod]
    public void Bounds_AreThoseOfTheFills_WithoutABox()
    {
        var paint = new Transformed(Matrix3x2F64.CreateScale(0.5, 0.5), new Shape(s_shapes[0], new Solid(0, 1)));
        var source = CreateSource(ColorTables.CreateGraphs(null, ((int)Painted, paint)));
        var (letter, bounds) = (source.GetBounds(s_shapes[0]), source.GetBounds(Painted));
        Assert.AreEqual(letter.Width / 2, bounds.Width, 1e-3);
        Assert.AreEqual(letter.Top / 2, bounds.Top, 1e-3);
        Assert.AreEqual(0, bounds.Bottom, 1e-3);
    }

    [TestMethod]
    [DataRow(BlendMode.SourceIn, false)]
    [DataRow(BlendMode.DestinationIn, true)]
    [DataRow(BlendMode.SourceOut, true)]
    [DataRow(BlendMode.DestinationOut, false)]
    public void Composite_CanBoundAnUnclippedFill(BlendMode mode, bool clipSource)
    {
        var clipped = new Shape(s_shapes[0], new Solid(0, 1));
        var fill = new Solid(1, 0.5f);
        var graph = clipSource ? new Composite(clipped, mode, fill) : new Composite(fill, mode, clipped);
        var source = CreateSource(ColorTables.CreateGraphs(null, ((int)Painted, graph)));
        Assert.AreEqual(GlyphKind.Painting, source.GetKind(Painted));
        var bounds = source.GetBounds(Painted);
        Assert.IsTrue(bounds.Inflate(1e-6).Contains(source.GetBounds(s_shapes[0])));
        var recorder = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, recorder));
        recorder.CheckBalance();
        Assert.IsFalse(recorder.HadUnclippedFill);
    }

    [TestMethod]
    public void Composite_ImplicitClipDoesNotApplyCoverageTwice()
    {
        var graph = new Composite(new Solid(0, 1), BlendMode.SourceIn, new Shape(s_shapes[0], new Solid(1, 1)));
        var expected = Draw(s_box);
        var actual = Draw(null);
        for (var y = -16; y < 0; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                Assert.AreEqual(expected[x, y].A, actual[x, y].A, 1e-5f, $"Pixel {x}, {y}");
            }
        }

        ReferenceGlyphPainter Draw(Rect32? clip)
        {
            var source = CreateSource(ColorTables.CreateGraphs(clip, ((int)Painted, graph)));
            var picture = new ReferenceGlyphPainter(new(0, -16, 16, 0), Matrix3x2F64.CreateScale(16), s_text);
            Assert.IsTrue(source.TryPaint(Painted, picture));
            return picture;
        }
    }

    [TestMethod]
    public void Painting_CanHaveAnOutlineToo()
    {
        var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)s_shapes[0], new Solid(0, 1))));
        Assert.AreEqual(GlyphKind.Painting, source.GetKind(s_shapes[0]));
        Assert.IsTrue(source.TryGetOutline(s_shapes[0], new PathBuilder()));
    }

    [TestMethod]
    public void NothingToDraw_LeavesTheOutline()
    {
        // No area, no length, no colors, and no clip around the fill.
        var stops = new[] { (0.5, 0, 1f), (0.5, 1, 1f) };
        Paint[] paints =
        [
            new Transformed(new(1, 1, 1, 1, 0, 0), new Shape(s_shapes[1], new Solid(0, 1))),
            new Transformed(new(0, 0, 0, 0, 0, 0), new Layers(new Solid(0, 1), new Transformed(Matrix3x2F64.Identity, new Solid(1, 1)))),
            new Linear(new(5, 5), new(5, 5), new(9, 9), GradientSpread.Pad, stops),
            new Linear(new(0, 0), new(100, 0), new(50, 0), GradientSpread.Pad, stops),
            new Radial(new(5, 5), 10, new(5, 5), 10, GradientSpread.Pad, stops),
            new Radial(new(5, 5), 0, new(50, 5), 0, GradientSpread.Pad, stops),
            new Sweep(new(5, 5), 90, 90, GradientSpread.Repeat, (0, 0, 1), (1, 1, 1)),
            new Sweep(new(5, 5), 90, 90, GradientSpread.Reflect, (0, 0, 1), (1, 1, 1)),
            new Sweep(new(5, 5), 0, 90, GradientSpread.Repeat, stops),
            new Linear(new(0, 0), new(100, 0), new(0, 50), GradientSpread.Pad),
            new Layers(),
        ];
        foreach (var paint in paints)
        {
            var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)s_shapes[0], paint)));
            Assert.AreEqual(GlyphKind.Outline, source.GetKind(s_shapes[0]), paint.ToString());
            Assert.AreEqual(GetSource(TestFonts.NotoSans).GetBounds(s_shapes[0]), source.GetBounds(s_shapes[0]));
            Assert.IsFalse(source.TryPaint(s_shapes[0], new Recorder()));
        }
        Assert.AreEqual(GlyphKind.Outline, CreateSource(ColorTables.CreateGraphs(null, ((int)s_shapes[0], new Solid(0, 1)))).GetKind(s_shapes[0]));
    }

    [TestMethod]
    [DataRow(90, 1, 0, 0, 0)]
    [DataRow(180, 1, 1, 0, 0)]
    [DataRow(0, 0, 0, 0, 0)]
    [DataRow(360, 1, 1, 1, 1)]
    public void SweepWithOneAngle_ChangesItsColorThere(int degrees, int isFirst0, int isFirst1, int isFirst2, int isFirst3)
    {
        // The first color is before the angle and the last one after it, whatever is between them.
        var paint = new Sweep(new(0, 0), degrees, degrees, GradientSpread.Pad, (0.25, 0, 1), (0.5, 2, 1), (0.75, 1, 1));
        var picture = new ReferenceGlyphPainter(new(-2, -2, 2, 2), Matrix3x2F64.CreateScale(20), s_text);
        Assert.IsTrue(CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint))).TryPaint(Painted, picture));

        // One pixel in each quarter, against the clock, as the font counts the angles.
        var pixels = new[] { picture[1, -2], picture[-2, -2], picture[-2, 1], picture[1, 1] };
        var expected = new[] { isFirst0, isFirst1, isFirst2, isFirst3 }.Select(isFirst => (Color)s_palette[isFirst == 1 ? 0 : 1]);
        foreach (var (pixel, color) in pixels.Zip(expected))
        {
            Assert.IsLessThan(1e-3f, (pixel.ToPremultiplied() - color.ToPremultiplied()).Length(), $"{pixel} and {color}");
        }
    }

    [TestMethod]
    public void VariableRadial_CanStartWithANegativeRadius()
    {
        var face = CreateFace(ColorTables.CreateVariableRadial(s_box, (int)Painted, -200), ColorTables.CreatePalettes(s_palette));
        Assert.AreEqual(GlyphKind.Painting, new Font(face, 16).Instance.GetKind(Painted));
        var source = new Font(face, 16, new FontOptions { Variations = [new("wght", 900)] }).Instance;
        var picture = new ReferenceGlyphPainter(new(0, 0, 1, 1), new Matrix3x2F64(10, 0, 0, 10, 0.5, 0), s_text);
        Assert.IsTrue(source.TryPaint(Painted, picture));
        // The radius goes from -100 to 300, so the one of this pixel, 50, has the offset 0.375.
        var expected = System.Numerics.Vector4.Lerp(((Color)s_palette[0]).ToPremultiplied(), ((Color)s_palette[1]).ToPremultiplied(), 0.375f);
        Assert.IsLessThan(1e-5f, (expected - picture[0, 0].ToPremultiplied()).Length());
    }

    [TestMethod]
    public void EveryCompositeMode_IsPassedToThePainter()
    {
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            var graph = new Composite(new Solid(0, 1), mode, new Solid(1, 1));
            var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, graph)));
            var painter = new Recorder();
            Assert.IsTrue(source.TryPaint(Painted, painter));
            painter.CheckBalance();
            CollectionAssert.AreEqual(new[] { mode, BlendMode.SourceOver }, painter.Modes);
        }
    }

    [TestMethod]
    public void Stops_AreInOrder_AndTwoInOnePlaceKeepTheirs()
    {
        // Pairs of stops from the last place to the first one. The color of each stop is its number.
        const int Count = 2000;
        var palette = Enumerable.Range(0, Count).Select(i => new ColorRgba8((byte)i, (byte)(i >> 8), 0)).ToArray();
        var stops = Enumerable.Range(0, Count).Select(i => (1 - i / 2 / 1024.0, i, 1f)).ToArray();
        var graphs = ColorTables.CreateGraphs(s_box, ((int)Painted, new Linear(new(0, 0), new(100, 0), new(0, 100), GradientSpread.Pad, stops)));
        var painter = new Recorder();
        Assert.IsTrue(new Font(CreateFace(graphs, ColorTables.CreatePalettes(palette)), 10).Instance.TryPaint(Painted, painter));

        var expected = Enumerable.Range(0, Count).Select(i => Count - 2 - i / 2 * 2 + i % 2);
        CollectionAssert.AreEqual(expected.Select(i => new GlyphColor(palette[i])).ToArray(), painter.Colors);
    }

    [TestMethod]
    public void UnknownCompositeMode_Clears()
    {
        var graph = new Composite(new Solid(0, 1), BlendMode.SourceOver, new Solid(1, 1));
        var table = ColorTables.CreateGraphs(s_box, ((int)Painted, graph));
        table[34 + 10 + 4] = 255; // The mode is after the header, the list of one glyph, and the format and offset of the paint.
        var source = CreateSource(table);
        var painter = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, painter));
        painter.CheckBalance();
        CollectionAssert.Contains(painter.Modes, BlendMode.Clear);
    }

    [TestMethod]
    public void LayerLists_CanShareTheirFirstPaint()
    {
        var shared = new Solid(0, 1);
        var graph = new Layers(new Layers(shared, new Solid(1, 1)), new Layers(shared, new Solid(2, 1)));
        var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, graph)));
        var painter = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, painter));
        Assert.AreEqual(new GlyphColor(s_palette[2]), painter.Colors[^1]);
    }

    [TestMethod]
    public void ATransformWithoutInverse_HidesOnlyWhatIsInside()
    {
        var hidden = new Transformed(new(1, 1, 1, 1, 0, 0), new Transformed(Matrix3x2F64.CreateScale(2), new Solid(1, 1)));
        var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, new Layers(new Solid(0, 1), hidden, new Solid(2, 1)))));
        var painter = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, painter));
        CollectionAssert.AreEqual(new[] { new GlyphColor(s_palette[0]), new GlyphColor(s_palette[2]) }, painter.Colors);
        painter.CheckBalance();
    }

    [TestMethod]
    public void AGraphThatContainsItself_Ends()
    {
        var again = new OtherGlyph(Painted);
        foreach (var paint in (Paint[])[new Layers(new Solid(0, 1), again), new Layers(new Solid(0, 1), again, again, again), new Composite(again, BlendMode.SourceOver, new Layers(new Solid(0, 1), again))])
        {
            var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint)));
            Assert.IsTrue(CheckPainting(source, Painted));
        }

        // Each of 40 glyphs has the next one twice: 2^40 fills without a limit.
        var glyphs = Enumerable.Range(1, 40).Select(glyph => (glyph, (Paint)new Layers(new Solid(0, 1), new OtherGlyph((uint)glyph + 1), new OtherGlyph((uint)glyph + 1)))).ToArray();
        CheckPainting(CreateSource(ColorTables.CreateGraphs(s_box, glyphs)), Painted);
    }

    [TestMethod]
    public void Limits_AreForTheWholePainting()
    {
        // The letter H has 12 points, so the calls reach their limit first. HarfBuzz has a transform before and after each outline.
        var letter = new Shape(s_shapes[0], new Solid(0, 1));
        var calls = CountCalls(new Layers(letter, letter)) - CountCalls(letter);
        Assert.IsTrue(IsPainting(Repeat(letter, PaintingReader.MaximumCalls / calls - 200)));
        Assert.IsFalse(IsPainting(Repeat(letter, PaintingReader.MaximumCalls / calls + 200)));

        // The transform into the space of the font counts too, not only what HarfBuzz sends.
        var budget = PaintingReader.MaximumCalls + 1 - (CountCalls(letter) - calls);
        var layers = Enumerable.Range(0, budget / calls).Chunk(100)
            .Select(chunk => (Paint)new Layers([.. Enumerable.Repeat(letter, chunk.Length)]));
        var oneTooMany = new Layers([.. layers, .. Enumerable.Repeat(new Solid(0, 1), budget % calls)]);
        Assert.IsFalse(IsPainting(oneTooMany));

        // With the glyph that has the most points, they reach theirs first.
        var letters = GetSource(TestFonts.NotoSans);
        var (points, glyph) = Enumerable.Range(0, ShapingCase.GetFace(TestFonts.NotoSans).GlyphCount).Max(glyph =>
        {
            var outline = new PathBuilder();
            letters.TryGetOutline((uint)glyph, outline);
            return (outline.Build().Points.Length, (uint)glyph);
        });
        var shape = new Shape(glyph, new Solid(0, 1));
        Assert.IsLessThan(PaintingReader.MaximumCalls, (PaintingReader.MaximumPoints / points + 200) * calls);
        Assert.IsTrue(IsPainting(Repeat(shape, PaintingReader.MaximumPoints / points - 200)));
        Assert.IsFalse(IsPainting(Repeat(shape, PaintingReader.MaximumPoints / points + 200)));

        // Many gradients can share the same stops.
        const int StopCount = 256;
        var stops = Enumerable.Range(0, StopCount).Select(i => (i / (double)StopCount, 0, 1f)).ToArray();
        var gradient = new Linear(new(0, 0), new(100, 0), new(0, 100), GradientSpread.Pad, stops);
        Assert.IsTrue(IsPainting(new Layers([.. Enumerable.Repeat(gradient, PaintingReader.MaximumStops / StopCount)])));
        Assert.IsFalse(IsPainting(new Layers([.. Enumerable.Repeat(gradient, PaintingReader.MaximumStops / StopCount + 1)])));

        Assert.IsTrue(IsPainting(Nest(new Solid(0, 1), 40)));
        Assert.IsFalse(IsPainting(Nest(letter, 63)));

        // A glyph that is over a limit is its outline.
        bool IsPainting(Paint paint)
        {
            var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)s_shapes[0], paint)));
            var isPainting = CheckPainting(source, s_shapes[0]);
            Assert.AreEqual(isPainting ? GlyphKind.Painting : GlyphKind.Outline, source.GetKind(s_shapes[0]));
            Assert.IsTrue(source.TryGetOutline(s_shapes[0], new PathBuilder()));
            return isPainting;
        }

        static int CountCalls(Paint paint)
        {
            var painter = new Recorder();
            CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint))).TryPaint(Painted, painter);
            return painter.Calls;
        }

        static Paint Repeat(Paint paint, int count) => new Layers([.. Enumerable.Range(0, count / 100).Select(_ => new Layers([.. Enumerable.Repeat(paint, 100)]))]);

        static Paint Nest(Paint paint, int depth) => depth == 0 ? paint : new Transformed(Matrix3x2F64.CreateTranslation(1, 0), Nest(paint, depth - 1));
    }

    [TestMethod]
    public void SlowOutlines_HaveALimit()
    {
        // This outline needs about 25 ms and has no points that count. The painting has it 200 times.
        const int Triangle = 10, Slow = 11;
        var font = FontBuilder.WithSlowOutline(s_letters, Triangle, Slow);
        var paint = new Layers(new Shape(Triangle, new Solid(0, 1)), new Layers([.. Enumerable.Repeat(new Shape(Slow, new Solid(0, 1)), 200)]));
        font = FontBuilder.WithTable(FontBuilder.WithTable(font, "COLR", ColorTables.CreateGraphs(s_box, ((int)Painted, paint))), "CPAL", ColorTables.CreatePalettes(s_palette));
        var source = new Font(FontFace.Load(font), 10, new FontOptions { Variations = [new("wght", 700)] }).Instance;
        Assert.AreEqual(GlyphKind.Outline, source.GetKind(Triangle));
        Assert.IsFalse(CheckPainting(source, Painted));
    }

    [TestMethod]
    [DataRow(5_000_000, 1000, true, 400)] // Each first read waits 5 ms for the disk.
    [DataRow(1000, 1000, true, 200)] // Short ones are not read again.
    [DataRow(490_000, 1_000_000, true, 400)] // 200 times 0.49 ms are just within the limit, whatever the second read says.
    [DataRow(1_000_000, 510_000, false, 394)] // More than 0.5 ms are not, after 197 outlines.
    public void OnlyTimeThatRepeats_Counts(int first, int second, bool isPainting, int readCount)
    {
        var paint = new Layers([.. Enumerable.Repeat(new Shape(s_shapes[0], new Solid(0, 1)), 200)]);
        var instance = (FontInstance)CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint)));
        var clock = new Clock(first, second);
        var painter = new Recorder();
        Assert.AreEqual(isPainting, PaintingReader.TryRead(instance.Handle, Painted, 1, 0, null, painter, clock));
        painter.CheckBalance();
        Assert.AreEqual(readCount, clock.ReadCount);
        GC.KeepAlive(instance);
    }

    /// <summary>A clock for which the reads take one time and then the other one, in nanoseconds.</summary>
    private sealed class Clock(int first, int second) : TimeProvider
    {
        private long _time;
        private bool _isReading;

        public int ReadCount { get; private set; }

        public override long TimestampFrequency => 1_000_000_000;

        public override long GetTimestamp()
        {
            if (_isReading)
            {
                _time += ReadCount++ % 2 == 0 ? first : second;
            }
            _isReading = !_isReading;
            return _time;
        }
    }

    [TestMethod]
    [DataRow(2, PaintingReader.MaximumRegionValues / 2, true)]
    [DataRow(2, PaintingReader.MaximumRegionValues / 2 + 1, false)]
    [DataRow(PaintingReader.MaximumRegionValues + 1, 1, false)]
    [DataRow(1, 60_000, false)]
    public void Regions_HaveALimit(int axisCount, int regionCount, bool canVary)
    {
        // Each value that changes with the axes would read them all.
        var graphs = ColorTables.CreateGraphs(s_box, ((int)s_shapes[0], new Shape(s_shapes[1], new Solid(0, 1))));
        var face = CreateFace(ColorTables.WithRegions(graphs, axisCount, regionCount), ColorTables.CreatePalettes(s_palette));
        Assert.AreEqual(canVary ? GlyphKind.Painting : GlyphKind.Outline, new Font(face, 10, new FontOptions { Variations = [new("wght", 700)] }).Instance.GetKind(s_shapes[0]));
    }

    [TestMethod]
    public void AFlatBranch_DoesNotUseUpTheDepthOfItsSiblings()
    {
        Paint hidden = new Solid(1, 1);
        // Each of them has two groups, so they are deeper than the limit.
        for (var i = 0; i < PaintingReader.MaximumDepth / 2; i++)
        {
            hidden = new Composite(hidden, BlendMode.SourceOver, new Solid(2, 1));
        }
        var graph = new Layers(new Transformed(Matrix3x2F64.CreateScale(0), hidden), new Solid(0, 1));
        var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, graph)));
        var painter = new Recorder();
        Assert.IsTrue(source.TryPaint(Painted, painter));
        painter.CheckBalance();
        Assert.AreEqual(1, painter.Draws);
    }

    [TestMethod]
    public void RejectedPainting_ClosesThePushesItSent()
    {
        var letter = new Shape(s_shapes[0], new Solid(0, 1));
        var row = new Layers([.. Enumerable.Repeat(letter, 100)]);
        var graph = new Layers([.. Enumerable.Repeat(row, 100)]);
        var font = new Font(CreateFace(ColorTables.CreateGraphs(s_box, ((int)Painted, graph)), ColorTables.CreatePalettes(s_palette)), 16);
        var painter = new Recorder();
        Assert.IsFalse(PaintingReader.TryRead(font.Instance.Handle, Painted, 1.0 / font.Instance.PartsPerEm, 0, null, painter, clock: null));
        GC.KeepAlive(font);
        painter.CheckBalance();
    }

    [TestMethod]
    public void CombinedTransforms_CanBecomeFlat()
    {
        Paint gradient = new Linear(new(0, 0), new(10, 0), new(0, 10), GradientSpread.Pad, (0, 0, 1), (1, 1, 1));
        var matrix = new Matrix3x2F64(1, 1, 1, 1 + 1.0 / 65536, 0, 0);
        Assert.IsTrue(matrix.TryInvert(out _));
        for (var i = 0; i < 4; i++)
        {
            gradient = new Transformed(matrix, gradient);
        }
        var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, new Layers(gradient, new Solid(1, 1)))));
        var picture = new ReferenceGlyphPainter(new(0, 0, 1, 1), Matrix3x2F64.CreateScale(20), s_text);
        Assert.IsTrue(source.TryPaint(Painted, picture));
        Assert.AreEqual(1, picture.DrawCount);
        Assert.AreEqual((Color)s_palette[1], picture[0, 0]);
    }

    [TestMethod]
    public void DepthLimit_IncludesTheTransformIntoGlyphSpace()
    {
        Paint paint = new Solid(0, 1);
        for (var depth = 1; depth <= PaintingReader.MaximumDepth; depth++)
        {
            paint = new Transformed(Matrix3x2F64.CreateTranslation(1, 0), paint);
            if (depth < PaintingReader.MaximumDepth - 5)
            {
                continue;
            }
            var source = CreateSource(ColorTables.CreateGraphs(s_box, ((int)Painted, paint)));
            var painter = new Recorder();
            source.TryPaint(Painted, painter);
            painter.CheckBalance();
            Assert.IsLessThanOrEqualTo(PaintingReader.MaximumDepth, painter.Depth);
        }
    }

    [TestMethod]
    public void Palettes_AreOtherSources()
    {
        ColorRgba8[] dark = [new(1, 2, 3), new(4, 5, 6), new(7, 8, 9), new(10, 11, 12)];
        var graphs = ColorTables.CreateGraphs(s_box, ((int)Painted, new Shape(s_shapes[0], new Solid(1, 1))));
        var names = FontBuilder.CreateNames((1, FontBuilder.English, "Letters"), (300, FontBuilder.English, "Night"));
        var letters = FontBuilder.WithTable(FontBuilder.WithTable(FontBuilder.WithTable(s_letters, "COLR", graphs), "name", names),
            "CPAL", ColorTables.CreatePalettes([1, 2], [0xFFFF, 300], s_palette, dark));
        var face = FontFace.Load(letters);
        Assert.AreEqual(2, face.Palettes.Length);
        Assert.AreEqual(("", true, false), (face.Palettes[0].Name, face.Palettes[0].IsForLightBackground, face.Palettes[0].IsForDarkBackground));
        Assert.AreEqual(("Night", false, true), (face.Palettes[1].Name, face.Palettes[1].IsForLightBackground, face.Palettes[1].IsForDarkBackground));
        Assert.AreEqual("Night", face.Palettes[1].ToString());

        var font = new Font(face, 10, new FontOptions { Features = [new("tnum", 1)] });
        var night = font.WithPalette(1);
        Assert.AreEqual((0, 1), (font.Options.Palette, night.Options.Palette));
        Assert.AreNotSame(font.Instance, night.Instance);
        Assert.AreNotEqual(font, night);
        Assert.AreEqual(night, font.WithSize(12).WithPalette(1).WithSize(10));
        Assert.AreSame(night.Instance, night.WithSize(12).Instance);
        Assert.AreSame(font, font.WithPalette(0));
        Assert.AreEqual(font, night.WithPalette(0));
        Assert.EndsWith("tnum=1, palette 1", night.ToString());
        CollectionAssert.AreEqual(new[] { new GlyphColor(s_palette[1]) }, GetColors(font.Instance));
        CollectionAssert.AreEqual(new[] { new GlyphColor(dark[1]) }, GetColors(night.Instance));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => font.WithPalette(2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => font.WithPalette(-1));
        Assert.AreEqual(night, new Font(face, 10, font.Options with { Palette = 1 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Font(face, 10, new FontOptions { Palette = 2 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Font(face, 10, new FontOptions { Palette = -1 }));
        var plain = new Font(ShapingCase.GetFace(TestFonts.NotoSans), 10);
        Assert.IsTrue(plain.Face.Palettes.IsEmpty);
        Assert.AreSame(plain, plain.WithPalette(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plain.WithPalette(1));

        static List<GlyphColor> GetColors(GlyphSource source)
        {
            var painter = new Recorder();
            Assert.IsTrue(source.TryPaint(Painted, painter));
            return painter.Colors;
        }
    }

    [TestMethod]
    public void OwnColors_TakeThePlaceOfThoseOfThePalette()
    {
        // A color outside of sRGB, one with an alpha, a place that the palette does not have, and the number that stands for the color of the text
        var (wide, half) = (Color.FromDisplayP3(1, 0.2, 0), Color.FromLinear(0.123456, 0.5, 2, 0.5));
        var options = new FontOptions { PaletteColors = [new(1, wide), new(2, half), new(4, Colors.Black), new(TextColor, Colors.Black)] };
        var letter = new Shape(s_shapes[0], new Solid(1, 1));
        var gradient = new Shape(s_shapes[1], new Linear(new(0, 0), new(800, 0), new(0, 100), GradientSpread.Pad, (0, 2, 1), (0.5, 0, 1), (1, TextColor, 1)));
        var graphs = ColorTables.CreateGraphs(s_box, ((int)Painted, new Layers(letter, gradient, new Shape(s_shapes[2], new Solid(2, 0.5f)))));
        var layers = ColorTables.CreateLayers((int)Painted, ((int)s_shapes[0], 1), ((int)s_shapes[1], 3), ((int)s_shapes[2], TextColor), ((int)s_shapes[2], 2));

        CollectionAssert.AreEqual(
            new[] { new GlyphColor(wide), new(half), new(s_palette[0]), GlyphColor.FromText(1), new(half.WithAlpha(0.5 * 128 / 255)) },
            GetColors(CreateFace(graphs, ColorTables.CreatePalettes(s_palette)), options));
        CollectionAssert.AreEqual(
            new[] { new GlyphColor(wide), new(s_palette[3]), GlyphColor.FromText(1), new(half) }, GetColors(CreateFace(layers, ColorTables.CreatePalettes(s_palette)), options));

        // The rest comes from the palette that somebody chose.
        ColorRgba8[] dark = [new(1, 2, 3), new(4, 5, 6), new(7, 8, 9), new(10, 11, 12)];
        var face = CreateFace(layers, ColorTables.CreatePalettes(s_palette, dark));
        CollectionAssert.AreEqual(new[] { new GlyphColor(wide), new(dark[3]), GlyphColor.FromText(1), new(half) }, GetColors(face, options with { Palette = 1 }));
        CollectionAssert.AreEqual(dark.Select(static color => (Color)color).ToArray(), face.Palettes[1].Colors.ToArray());
        CollectionAssert.AreEqual(s_palette.Select(static color => (Color)color).ToArray(), face.Palettes[0].Colors.ToArray());

        var font = new Font(face, 10, options);
        Assert.AreSame(font.GlyphSource, new Font(face, 20, options with { Features = [new("tnum")] }).GlyphSource);
        Assert.AreNotSame(font.GlyphSource, new Font(face, 10).GlyphSource);
        Assert.AreEqual(options with { Palette = 1 }, font.WithPalette(1).Options);

        static GlyphColor[] GetColors(FontFace face, FontOptions options)
        {
            var painter = new Recorder();
            Assert.IsTrue(new Font(face, 10, options).GlyphSource.TryPaint(Painted, painter));
            return [.. painter.Colors];
        }
    }

    [TestMethod]
    public void ManyPalettes_AreNotReadAtOnce()
    {
        // 65,535 palettes with 65,535 colors each, which all start at the same place: 64 GB of colors in a table of 400 KB
        const int Count = 0xFFFF;
        var table = new byte[12 + Count * 2 + Count * 4];
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), Count); // Colors of a palette
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), Count); // Palettes
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), Count); // Records of colors
        BinaryPrimitives.WriteInt32BigEndian(table.AsSpan(8), 12 + Count * 2);
        var (count, colors, bytes) = NewThread.Run(NewThread.LargeStack, () =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var palettes = FontFace.Load(FontBuilder.WithTable(s_letters, "CPAL", table)).Palettes;
            return (palettes.Length, palettes[^1].Colors.Length, GC.GetAllocatedBytesForCurrentThread() - before);
        });
        Assert.AreEqual((Count, Count), (count, colors));
        Assert.IsLessThan(20_000_000, bytes);
    }

    [TestMethod]
    [DataRow(TestFonts.EmojiLayers)]
    [DataRow(TestFonts.EmojiBitmaps)]
    public void ASlantedPainting_IsThePaintingWithAMatrix(string name)
    {
        var face = ShapingCase.GetFace(name);
        var (upright, slanted) = (new Font(face, 10).GlyphSource, new Font(face, 10, new FontOptions { SyntheticSlantDegrees = 14 }).GlyphSource);
        var slant = new Matrix3x2F64(1, 0, -Math.Tan(14 * Math.PI / 180), 1, 0, 0);
        foreach (var text in (string[])["😀", "👨‍👩‍👧", "1️⃣"])
        {
            var glyph = GetGlyph(name, text);
            Assert.AreEqual(GlyphKind.Painting, slanted.GetKind(glyph));
            var (expected, actual) = (Draw(upright, glyph, slant), Draw(slanted, glyph, Matrix3x2F64.Identity));
            var pixelCount = 0;
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.IsLessThan(0.02f, (expected[i].ToPremultiplied() - actual[i].ToPremultiplied()).Length(), $"{text}, pixel {i}");
                pixelCount += expected[i].A > 0 ? 1 : 0;
            }
            Assert.IsGreaterThan(400, pixelCount);

            // What is above the baseline moves to the right, and what is below it to the left.
            var (bounds, box) = (upright.GetBounds(glyph), slanted.GetBounds(glyph));
            Assert.AreEqual(bounds.Top, box.Top, 1e-3);
            Assert.AreEqual(bounds.Bottom, box.Bottom, 1e-3);
            Assert.IsTrue(box.Width > bounds.Width + 0.1 && box.Width <= bounds.Width + bounds.Height * Math.Tan(14 * Math.PI / 180) + 1e-3, $"{bounds} and {box}");
        }

        static Color[] Draw(GlyphSource source, uint glyph, Matrix3x2F64 matrix)
        {
            var pixels = new Rect32(-8, -32, 40, 12);
            var picture = new ReferenceGlyphPainter(pixels, matrix * Matrix3x2F64.CreateScale(24), s_text);
            Assert.IsTrue(source.TryPaint(glyph, new BitmapReader(picture)));
            return [.. Enumerable.Range(0, pixels.Width * pixels.Height).Select(i => picture[pixels.Left + i % pixels.Width, pixels.Top + i / pixels.Width])];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Graphs))]
    public void ASlantedGraph_IsTheGraphWithAMatrix(string name, Paint paint)
    {
        foreach (var box in new Rect32?[] { s_box, null })
        {
            var face = CreateFace(ColorTables.CreateGraphs(box, ((int)Painted, paint)), ColorTables.CreatePalettes(s_palette));
            var (upright, slanted) = (new Font(face, 10).GlyphSource, new Font(face, 10, new FontOptions { SyntheticSlantDegrees = -20 }).GlyphSource);
            Assert.AreEqual(upright.GetKind(Painted), slanted.GetKind(Painted));
            if (upright.GetKind(Painted) != GlyphKind.Painting)
            {
                continue;
            }

            var slant = new Matrix3x2F64(1, 0, Math.Tan(20 * Math.PI / 180), 1, 0, 0);
            var (expected, actual) = (Draw(upright, slant), Draw(slanted, Matrix3x2F64.Identity));
            for (var y = -12; y < 4; y++)
            {
                for (var x = -4; x < 12; x++)
                {
                    Assert.IsLessThan(0.02f, (expected[x, y].ToPremultiplied() - actual[x, y].ToPremultiplied()).Length(), $"{name}, box {box}, pixel {x}, {y}");
                }
            }
        }

        static ReferenceGlyphPainter Draw(GlyphSource source, Matrix3x2F64 matrix)
        {
            var picture = new ReferenceGlyphPainter(new(-4, -12, 12, 4), matrix * Matrix3x2F64.CreateScale(12), s_text);
            Assert.IsTrue(source.TryPaint(Painted, picture));
            return picture;
        }
    }

    [TestMethod]
    public void ABoldFont_LeavesPaintingsAlone()
    {
        var face = ShapingCase.GetFace(TestFonts.EmojiLayers);
        var (font, bold) = (new Font(face, 10), new Font(face, 10, new FontOptions { SyntheticBoldEm = 0.1 }));
        var glyph = GetGlyph(TestFonts.EmojiLayers, "😀");
        Assert.AreEqual(font.GlyphSource.GetBounds(glyph), bold.GlyphSource.GetBounds(glyph));
        var (painter, other) = (new Recorder(), new Recorder());
        Assert.IsTrue(font.GlyphSource.TryPaint(glyph, painter) && bold.GlyphSource.TryPaint(glyph, other));
        Assert.AreEqual(painter.Calls, other.Calls);
        CollectionAssert.AreEqual(painter.Colors, other.Colors);
    }

    [TestMethod]
    public void Palettes_WithoutFlagsAndNames()
    {
        var face = CreateFace(ColorTables.CreateLayers((int)Painted, ((int)s_shapes[0], 0)), ColorTables.CreatePalettes(s_palette, s_palette, s_palette));
        Assert.AreEqual(3, face.Palettes.Length);
        foreach (var palette in face.Palettes)
        {
            Assert.AreEqual(("", false, false), (palette.Name, palette.IsForLightBackground, palette.IsForDarkBackground));
        }
    }

    [TestMethod]
    public void PaletteLabel_WithoutAName_IgnoresTheReservedNameId()
    {
        var data = FontBuilder.WithTable(s_letters, "name", FontBuilder.CreateNames((0xFFFF, FontBuilder.English, "Wrong")));
        var face = FontFace.Load(FontBuilder.WithTable(data, "CPAL", ColorTables.CreatePalettes([0], [0xFFFF], s_palette)));
        Assert.AreEqual("", face.Palettes[0].Name);
    }

    [TestMethod]
    public void Layout_KeepsThePalette_WithLetterSpacing()
    {
        // Letter spacing turns ligatures off, which takes a font of its own.
        var face = CreateFace(ColorTables.CreateLayers((int)Painted, ((int)s_shapes[0], 0)), ColorTables.CreatePalettes(s_palette, s_palette));
        var font = new Font(face, 10).WithPalette(1);
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        foreach (var spacing in new[] { 0.0, 2 })
        {
            var layout = builder.Clear().Append("HOg", new TextStyle(font) { LetterSpacing = spacing }).Build();
            Assert.AreSame(font.Instance, layout.Runs[0].Glyphs!.Source);
        }
    }

    [TestMethod]
    public void Layout_KeepsThePalette_WhenFallbackReturnsTheSameFace()
    {
        // The font has the people and not the family, and no other font has any of them.
        var parts = FontBuilder.WithoutTables(File.ReadAllBytes(TestFonts.GetPath(TestFonts.EmojiLayers)), "GSUB");
        var face = FontFace.Load(FontBuilder.WithTable(parts, "CPAL", ColorTables.CreatePalettes(s_palette, s_palette)));
        var font = new Font(face, 16).WithPalette(1);
        using var builder = new TextLayoutBuilder(FontCollection.FromFaces(face));
        var layout = builder.Append("👨‍👩‍👧", new TextStyle(font)).Build();
        Assert.AreSame(face, layout.Runs[0].Font.Face);
        Assert.AreEqual(1, layout.Runs[0].Font.Options.Palette);
        Assert.AreSame(font.Instance, layout.Runs[0].Glyphs!.Source);
    }

    [TestMethod]
    public void BitmapsOfApple_AreTheLargestOne()
    {
        var face = ShapingCase.GetFace(TestFonts.NotoSans);
        var (small, large) = (CreateFile(10, 5), CreateFile(80, 40));
        foreach (var isLargeFirst in new[] { true, false })
        {
            (int, int, int, byte[]) first = (10, 1, -2, small), second = (80, 8, -16, large);
            var bitmaps = ColorTables.CreateBitmaps(face.GlyphCount, (int)Painted, isLargeFirst ? [second, first] : [first, second]);
            var source = new Font(FontFace.Load(FontBuilder.WithTable(s_letters, "sbix", bitmaps)), 10).Instance;
            Assert.AreEqual(GlyphKind.Painting, source.GetKind(Painted));
            Assert.AreEqual(GlyphKind.Outline, source.GetKind(s_shapes[0]));

            // 80 pixels are the size of the font: 0.1 to the right, 0.2 below the baseline, 1 wide, 0.5 high.
            var bounds = source.GetBounds(Painted);
            Assert.AreEqual(0.1, bounds.Left, 1e-3);
            Assert.AreEqual(-0.3, bounds.Top, 1e-3);
            Assert.AreEqual(1.1, bounds.Right, 1e-3);
            Assert.AreEqual(0.2, bounds.Bottom, 1e-3);

            var painter = new Recorder();
            Assert.IsTrue(source.TryPaint(Painted, painter));
            Assert.AreEqual(1, painter.Calls);
            CollectionAssert.AreEqual(large, painter.File);
        }

        static byte[] CreateFile(int width, int height)
            => new Bitmap(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [.. Enumerable.Repeat((byte)255, width * height * 4)]).Encode(new PngEncodeOptions());
    }

    [TestMethod]
    public void ABitmapOfApple_KeepsItsAlpha()
    {
        // 64 x 64 half transparent pixels in one color. A file does not multiply them.
        var color = new ColorRgba8(255, 128, 64, 128);
        byte[] pixels = [.. Enumerable.Range(0, 64 * 64).SelectMany(_ => (byte[])[color.R, color.G, color.B, color.A])];
        var file = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, pixels).Encode(new PngEncodeOptions());
        var bitmaps = ColorTables.CreateBitmaps(ShapingCase.GetFace(TestFonts.NotoSans).GlyphCount, (int)Painted, (64, 0, 0, file));
        var source = new Font(FontFace.Load(FontBuilder.WithTable(s_letters, "sbix", bitmaps)), 10).Instance;

        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new GlyphRun(source, 40, [Painted], [new(5, 45)]), Colors.Black);
        var picture = recorder.Finish().ToBitmap(new(50, 50)).ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight);
        var actual = picture.GetRow(25).Slice(25 * 4, 4);
        for (var i = 0; i < 4; i++)
        {
            Assert.AreEqual(pixels[i], actual[i], 1, $"Number {i} of {string.Join(", ", actual.ToArray())}");
        }
    }

    [TestMethod]
    public void AnExceptionOfThePainter_ComesBack()
    {
        foreach (var name in (string[])[TestFonts.EmojiLayers, TestFonts.EmojiBitmaps])
        {
            var source = GetSource(name);
            var glyph = GetGlyph(name, "😀");
            var all = new Recorder();
            source.TryPaint(glyph, all);
            for (var count = 0; count < all.Calls; count++)
            {
                var painter = new Recorder { CallsBeforeError = count };
                Assert.ThrowsExactly<NotSupportedException>(() => source.TryPaint(glyph, painter));
                Assert.AreEqual(count + 1, painter.Calls, "Nothing is called after an error.");
            }
            Assert.IsTrue(CheckPainting(source, glyph));
        }
    }

    [TestMethod]
    public void ACallback_CanReenterTheSourceAndCollect()
    {
        WeakReference<GlyphSource>? weak = null;
        var glyph = GetGlyph(TestFonts.EmojiLayers, "😀");
        var inner = new Recorder();
        var outer = new Recorder
        {
            OnFirstDraw = () =>
            {
                GC.Collect();
                Assert.IsNotNull(weak);
                Assert.IsTrue(weak.TryGetTarget(out var source));
                Assert.IsTrue(source.TryPaint(glyph, inner));
                GC.Collect();
            },
        };
        Assert.IsTrue(Load().TryPaint(glyph, outer));
        inner.CheckBalance();
        outer.CheckBalance();
        Assert.IsGreaterThan(0, inner.Draws);
        Assert.AreEqual(inner.Calls, outer.Calls);
        CollectionAssert.AreEqual(inner.Colors, outer.Colors);

        [MethodImpl(MethodImplOptions.NoInlining)]
        GlyphSource Load()
        {
            var source = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers)), 16).Instance;
            weak = new WeakReference<GlyphSource>(source);
            return source;
        }
    }

    [TestMethod]
    public void Threads_CanPaintAtTheSameTime()
    {
        var expected = Read(FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers)));
        for (var round = 0; round < 5; round++)
        {
            var face = FontFace.Load(TestFonts.GetPath(TestFonts.EmojiLayers));
            Parallel.For(0, 8, _ => CollectionAssert.AreEqual(expected, Read(face)));
        }

        static (GlyphKind, RectF64, int)[] Read(FontFace face)
        {
            var source = new Font(face, 10).Instance;
            return [.. Enumerable.Range(0, face.GlyphCount).Select(glyph =>
            {
                var painter = new Recorder();
                source.TryPaint((uint)glyph, painter);
                return (source.GetKind((uint)glyph), source.GetBounds((uint)glyph), painter.Calls);
            })];
        }
    }

    [TestMethod]
    [DataRow(TestFonts.EmojiLayers)]
    [DataRow(TestFonts.EmojiBitmaps)]
    public void DamagedFonts_KeepTheRulesOfAPainter(string name)
    {
        var bytes = File.ReadAllBytes(TestFonts.GetPath(name));
        var random = new Random(20261225);
        var paintings = 0;
        for (var round = 0; round < 200; round++)
        {
            var damaged = (byte[])bytes.Clone();
            for (var i = random.Next(1, 200); i > 0; i--)
            {
                damaged[random.Next(200, damaged.Length)] = (byte)random.Next(256);
            }

            FontFace face;
            try
            {
                face = FontFace.Load(damaged);
            }
            catch (InvalidDataException)
            {
                continue;
            }
            var source = new Font(face, 10, round % 2 == 0 ? default : new FontOptions { SyntheticSlantDegrees = 20, SyntheticBoldEm = 0.1, PaletteColors = [new(1, Colors.Red)] }).Instance;
            for (var glyph = 0u; glyph < face.GlyphCount; glyph++)
            {
                paintings += CheckPainting(source, glyph) ? 1 : 0;
            }
        }
        Assert.IsGreaterThan(200, paintings);
    }

    /// <summary>Paints a glyph with a painter that checks the rules.</summary>
    /// <returns>Whether it is a painting.</returns>
    private static bool CheckPainting(GlyphSource source, uint glyph)
    {
        var painter = new Recorder();
        var isPainting = source.GetKind(glyph) == GlyphKind.Painting;
        Assert.AreEqual(isPainting, source.TryPaint(glyph, painter));
        painter.CheckBalance();
        Assert.AreEqual(isPainting, painter.Draws > 0);
        Assert.IsFalse(painter.HadUnclippedFill);
        Assert.IsLessThanOrEqualTo(PaintingReader.MaximumDepth, painter.Depth);
        Assert.IsLessThanOrEqualTo(PaintingReader.MaximumCalls, painter.Calls);
        Assert.IsTrue(source.GetBounds(glyph).IsFinite);
        Assert.IsTrue(source.GetKind(glyph) != GlyphKind.Empty || source.GetBounds(glyph) == default);
        Assert.IsTrue(!isPainting || !source.GetBounds(glyph).IsEmpty);
        return isPainting;
    }

    private static GlyphSource GetSource(string name) => new Font(ShapingCase.GetFace(name), 10).Instance;

    private static GlyphSource CreateSource(byte[] paintings) => new Font(CreateFace(paintings, ColorTables.CreatePalettes(s_palette)), 10).Instance;

    /// <summary>Gives the letters the tables <c>COLR</c> and <c>CPAL</c>.</summary>
    private static FontFace CreateFace(byte[] paintings, byte[] palettes)
        => FontFace.Load(FontBuilder.WithTable(FontBuilder.WithTable(s_letters, "COLR", paintings), "CPAL", palettes));

    private static uint GetGlyph(string name, string text)
    {
        using var shaper = new TextShaper();
        var glyphs = shaper.ShapeGlyphs(text, 0, text.Length, new Font(ShapingCase.GetFace(name), 10), isRightToLeft: false, UnicodeScript.Common, null).Glyphs;
        Assert.AreEqual(1, glyphs.Length, text);
        return glyphs[0].Id;
    }

    /// <summary>Reads the files of the bitmaps for a painter that only takes pixels.</summary>
    private sealed class BitmapReader(IGlyphPainter painter) : IGlyphPainter
    {
        public void PushTransform(in Matrix3x2F64 transform) => painter.PushTransform(transform);
        public void PopTransform() => painter.PopTransform();
        public void PushClip(GeometryPath outline) => painter.PushClip(outline);
        public void PushClip(RectF64 rect) => painter.PushClip(rect);
        public void PopClip() => painter.PopClip();
        public void PushGroup() => painter.PushGroup();
        public void PopGroup(BlendMode mode) => painter.PopGroup(mode);
        public void Fill(GlyphColor color) => painter.Fill(color);
        public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors) => painter.FillLinear(start, end, colors);
        public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors)
            => painter.FillRadial(startCenter, startRadius, endCenter, endRadius, colors);
        public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors) => painter.FillSweep(center, startAngle, endAngle, colors);

        public void DrawBitmap(in GlyphBitmap bitmap)
        {
            Assert.AreEqual(GlyphBitmapFormat.File, bitmap.Format);
            var file = Bitmap.Decode(bitmap.Data).ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight);
            Assert.AreEqual(file.Width * 4, file.Stride);

            // The pixels of a glyph are multiplied as fonts have it: the encoded numbers.
            var pixels = file.Pixels.ToArray();
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = i % 4 == 3 ? pixels[i] : (byte)(pixels[i] * pixels[i | 3] / 255);
            }
            painter.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded(pixels, file.Size, bitmap.Bounds));
        }
    }

    /// <summary>Checks the rules of a painter, and counts.</summary>
    private sealed class Recorder : IGlyphPainter
    {
        private readonly Stack<string> _open = [];

        public Action? OnFirstDraw { get; init; }
        public int CallsBeforeError { get; init; } = int.MaxValue;
        public int Calls { get; private set; }
        public int Draws { get; private set; }
        public int Depth { get; private set; }
        public bool HadUnclippedFill { get; private set; }
        public List<BlendMode> Modes { get; } = [];
        public List<GlyphColor> Colors { get; } = [];
        public byte[]? File { get; private set; }

        public void CheckBalance() => Assert.IsEmpty(_open);

        public void PushTransform(in Matrix3x2F64 transform)
        {
            Push("transform");
            Assert.IsTrue(transform.IsFinite && transform.TryInvert(out _), transform.ToString());
        }

        public void PopTransform() => Pop("transform");

        public void PushClip(GeometryPath outline)
        {
            Push("clip");
            Assert.IsTrue(outline.IsFinite);
        }

        public void PushClip(RectF64 rect)
        {
            Push("clip");
            Assert.IsTrue(rect.IsFinite);
        }

        public void PopClip() => Pop("clip");

        public void PushGroup() => Push("group");

        public void PopGroup(BlendMode mode)
        {
            Pop("group");
            Modes.Add(mode);
            Assert.IsTrue(Enum.IsDefined(mode));
        }

        public void Fill(GlyphColor color)
        {
            Draw();
            Colors.Add(color);
        }

        public void FillLinear(PointF64 start, PointF64 end, in GlyphColorLine colors)
        {
            Draw();
            Assert.IsTrue(start.IsFinite && end.IsFinite && start != end);
            Check(colors);
        }

        public void FillRadial(PointF64 startCenter, double startRadius, PointF64 endCenter, double endRadius, in GlyphColorLine colors)
        {
            Draw();
            Assert.IsTrue(startCenter.IsFinite && endCenter.IsFinite && double.IsFinite(startRadius + endRadius) && startRadius >= 0 && endRadius >= 0);
            Check(colors);
        }

        public void FillSweep(PointF64 center, double startAngle, double endAngle, in GlyphColorLine colors)
        {
            Draw();
            Assert.IsTrue(center.IsFinite && double.IsFinite(startAngle) && double.IsFinite(endAngle) && startAngle != endAngle);
            Check(colors);
        }

        public void DrawBitmap(in GlyphBitmap bitmap)
        {
            Draw(isBitmap: true);
            Assert.IsTrue(bitmap.Bounds.IsFinite && !bitmap.Bounds.IsEmpty && !bitmap.Data.IsEmpty);
            File = bitmap.Data.ToArray();
        }

        private void Check(in GlyphColorLine colors)
        {
            Assert.IsFalse(colors.Stops.IsEmpty);
            foreach (var stop in colors.Stops)
            {
                Colors.Add(stop.Color);
            }
            for (var i = 1; i < colors.Stops.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(colors.Stops[i].Offset, colors.Stops[i - 1].Offset);
            }
            Assert.IsTrue(colors.Spread == GradientSpread.Pad || colors.Stops[0].Offset < colors.Stops[^1].Offset);
        }

        private void Draw(bool isBitmap = false)
        {
            Count();
            HadUnclippedFill |= !isBitmap && !_open.Contains("clip");
            if (Draws++ == 0)
            {
                OnFirstDraw?.Invoke();
            }
        }

        private void Push(string name)
        {
            Count();
            _open.Push(name);
            Depth = Math.Max(Depth, _open.Count);
        }

        private void Pop(string name)
        {
            Count();
            Assert.IsTrue(_open.TryPop(out var last) && last == name, $"The last push is {last}, not {name}.");
        }

        private void Count()
        {
            if (Calls++ == CallsBeforeError)
            {
                throw new NotSupportedException();
            }
        }
    }
}
