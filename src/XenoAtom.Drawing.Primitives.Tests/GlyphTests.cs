using System.Globalization;
using XenoAtom.Drawing.Testing;
using static XenoAtom.Drawing.Testing.InventedFont;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// The contracts between a library for fonts and a renderer, tried with <see cref="InventedFont"/> and <see cref="ReferenceGlyphPainter"/>.
/// What a painting should look like is computed here from the specification of the table <c>COLR</c>, in the units of the font.
/// </summary>
[TestClass]
public sealed class GlyphTests
{
    private const uint Square = 1;
    private const uint Painted = 2;
    private const uint Other = 3;

    // With a size of 100 pixels, the square covers the pixels 10 to 70 and -60 to 0.
    private static readonly Matrix3x2F64 s_size = Matrix3x2F64.CreateScale(100);
    private static readonly GeometryPath s_square = new PathBuilder().AddRect(new(100, 0, 700, 600)).Build();

    // The glyph 0 is empty. The numbers of the other one have no rounding.
    private static readonly IconFont s_icons = new(new PathBuilder().Build(), new PathBuilder().AddRect(new(0.125, -0.5, 0.75, 0)).Build());

    private static readonly Color s_red = Color.FromLinear(1, 0, 0);
    private static readonly Color s_blue = Color.FromLinear(0, 0.25f, 1);
    private static readonly Color s_green = Color.FromLinear(0, 0.5f, 0, 0.5f);
    private static readonly Color s_text = Color.FromLinear(0.5f, 0.5f, 0, 0.75f);

    [TestMethod]
    public void Run_KeepsACopy()
    {
        var font = CreateFont();
        uint[] glyphs = [Square, 0, Painted, 0xFFFFFFFF];
        PointF64[] positions = [new(0, 0), new(80, 0), new(-10, 5), new(1, 1)];
        var run = new GlyphRun(font, 12.5, glyphs, positions);
        glyphs[0] = 77;
        positions[0] = new(double.NaN, 0);
        Assert.AreSame(font, run.Source);
        Assert.AreEqual(12.5, run.Size);
        Assert.AreEqual(4, run.Count);
        CollectionAssert.AreEqual(new uint[] { Square, 0, Painted, 0xFFFFFFFF }, run.Glyphs.ToArray());
        Assert.AreEqual(new PointF64(0, 0), run.Positions[0]);

        Assert.ThrowsExactly<ArgumentNullException>(() => new GlyphRun(null!, 1, [], []));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphRun(font, 1, [1, 2], [default]));
        foreach (var size in new[] { -double.Epsilon, -12, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GlyphRun(font, size, [], []));
        }
        Assert.AreEqual(double.Epsilon, new GlyphRun(font, double.Epsilon, [], []).Size);
    }

    [TestMethod]
    public void Span_ShowsTheMemoryOfTheCaller()
    {
        var font = CreateFont();
        uint[] glyphs = [Square, 0, Painted];
        PointF64[] positions = [new(0, 0), new(80, 0), new(-10, 5)];
        var span = new GlyphSpan(font, 12.5, glyphs, positions, [default, new(1), default]) { IsVertical = true };
        Assert.AreSame(font, span.Source);
        Assert.AreEqual((12.5, true), (span.Size, span.IsVertical));
        Assert.IsTrue(span.Glyphs == glyphs && span.Positions == positions);
        Assert.AreEqual(new GlyphRotation(1), span.Rotations[1]);
        Assert.IsTrue(new GlyphSpan(font, 1, glyphs, positions, new GlyphRotation[3]).Rotations.IsEmpty, "None is turned");
        Assert.IsTrue(default(GlyphSpan).Glyphs.IsEmpty);

        Assert.ThrowsExactly<ArgumentNullException>(static () => new GlyphSpan(null!, 1, [], []));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphSpan(font, 1, [1, 2], [default]));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphSpan(font, 1, [1, 2], [default, default], [default]));
        foreach (var size in new[] { -double.Epsilon, -12, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GlyphSpan(font, size, [], []));
        }
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-0.0)]
    public void Run_WithTheSizeZero_DrawsNothing(double size)
    {
        // Nobody asks the source, which would fail.
        var run = new GlyphRun(new NoFont(), size, [Square, Square], [new(5, 6), new(7, 8)], [default, new(1)]);
        Assert.AreEqual("0", run.Size.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual(default, run.Bounds);
        Assert.AreEqual(0, run.ReachOfGlyphs);
        Assert.AreEqual(new Matrix3x2F64(0, 0, 0, 0, 5, 6), run.GetGlyphTransform(0));

        // An open contour goes on, and round caps have no point to go around.
        var path = new PathBuilder().MoveTo(new(1, 1)).AddGlyphs(run).LineTo(new(2, 2)).Build();
        CollectionAssert.AreEqual(new PointF64[] { new(1, 1), new(2, 2) }, path.Points.ToArray());
        Assert.IsTrue(new PathBuilder().AddGlyphs(run).Build().Verbs.IsEmpty);
    }

    [TestMethod]
    public void Source_DoesNotHaveToKnowItsHeights()
    {
        Assert.AreEqual(0, s_icons.XHeightEm);
        Assert.AreEqual(0, s_icons.CapHeightEm);
    }

    [TestMethod]
    public void Run_HasBounds()
    {
        // The size scales the glyph, and not its position.
        Assert.AreEqual(new RectF64(2, -8, 112, 5), new GlyphRun(s_icons, 16, [Square, 0, Square], [new(0, 0), new(500, 500), new(100, 5)]).Bounds);
        Assert.AreEqual(new RectF64(104, -11, 124, 5), new GlyphRun(s_icons, 32, [Square], [new(100, 5)]).Bounds);
        Assert.AreEqual(new RectF64(2, -8, 12, 0), new GlyphRun(s_icons, 16, [Square, Square], [new(0, 0), new(double.NaN, 0)]).Bounds);
        Assert.IsTrue(new GlyphRun(s_icons, 16, [0, 55], [new(0, 0), new(10, 0)]).Bounds.IsEmpty);
        Assert.IsTrue(new GlyphRun(s_icons, 16, [], []).Bounds.IsEmpty);
    }

    [TestMethod]
    public void Rotation_IsExactForQuarters()
    {
        Assert.AreEqual((0.0, 1.0, true), (default(GlyphRotation).Sin, default(GlyphRotation).Cos, default(GlyphRotation).IsIdentity));
        foreach (var (rotation, sin, cos) in new[]
        {
            (new GlyphRotation(Math.PI / 2), 1.0, 0.0), (new(Math.PI), 0, -1), (new(-Math.PI / 2), -1, 0), (new(0.5), Math.Sin(0.5), Math.Cos(0.5)),
            (GlyphRotation.FromDirection(new(0, 3)), 1, 0), (GlyphRotation.FromDirection(new(-2, 0)), 0, -1), (GlyphRotation.FromDirection(new(-3, 4)), 0.8, -0.6),
        })
        {
            Assert.AreEqual(sin, rotation.Sin, 1e-15);
            Assert.AreEqual(cos, rotation.Cos, 1e-15);
            Assert.IsFalse(rotation.IsIdentity);
            if (sin == 0 || cos == 0)
            {
                Assert.AreEqual((sin, cos), (rotation.Sin, rotation.Cos));
            }
        }

        // Whoever asks for no rotation gets the default.
        foreach (var rotation in new[] { new GlyphRotation(0), new(-0.0), new(Math.Tau), GlyphRotation.FromDirection(new(5, 0)), GlyphRotation.FromDirection(new(1e-300, -0.0)), GlyphRotation.FromDirection(default) })
        {
            Assert.AreEqual(default, rotation);
            Assert.AreEqual(default(GlyphRotation).GetHashCode(), rotation.GetHashCode());
        }
    }

    [TestMethod]
    public void Direction_CanHaveAnyLength()
    {
        foreach (var length in new[] { double.Epsilon, 1e-200, 1, 1e200, double.MaxValue })
        {
            var rotation = GlyphRotation.FromDirection(new(length, -length));
            Assert.AreEqual(-Math.Sqrt(0.5), rotation.Sin, 1e-15);
            Assert.AreEqual(Math.Sqrt(0.5), rotation.Cos, 1e-15);
        }
        foreach (var direction in new SizeF64[] { new(double.NaN, 0), new(0, double.NaN), new(1, double.PositiveInfinity), new(double.NegativeInfinity, 0), new(double.PositiveInfinity, double.PositiveInfinity) })
        {
            Assert.IsTrue(double.IsNaN(GlyphRotation.FromDirection(direction).Sin), $"{direction}");
        }
        Assert.IsTrue(double.IsNaN(new GlyphRotation(double.PositiveInfinity).Sin));
    }

    [TestMethod]
    public void Direction_NormalizesAxesEvenNearUnitLength()
    {
        foreach (var length in new[] { Math.BitDecrement(1d), Math.BitIncrement(1d) })
        {
            Assert.AreEqual(1d, GlyphRotation.FromDirection(new(0, length)).Sin);
            Assert.AreEqual(-1d, GlyphRotation.FromDirection(new(-length, 0)).Cos);
            Assert.IsLessThanOrEqualTo(1d, GlyphRotation.FromDirection(new(1e-12, length)).Sin);
        }
        Assert.IsTrue(GlyphRotation.FromDirection(new(1, -0.0)).IsIdentity);
        Assert.IsFalse(double.IsNegative(GlyphRotation.FromDirection(new(1, -0.0)).Sin));
        Assert.IsTrue(double.IsNegative(GlyphRotation.FromDirection(new(-1, -0.0)).Sin));
        Assert.IsTrue(double.IsNegative(GlyphRotation.FromDirection(new(-0.0, 1)).Cos));
    }

    [TestMethod]
    public void Direction_KeepsTheComponentsOfARotation()
    {
        Check(new GlyphRotation(0.01));
        for (var quarter = -4; quarter <= 4; quarter++)
        {
            var axis = quarter * (Math.PI / 2);
            foreach (var angle in new[] { axis, Math.BitIncrement(axis), Math.BitDecrement(axis), axis - 1e-12, axis + 1e-12 })
            {
                Check(new GlyphRotation(angle));
            }
        }

        var random = new Random(531);
        for (var i = 0; i < 1_000_000; i++)
        {
            Check(new GlyphRotation((random.NextDouble() - 0.5) * Math.Tau));
            Check(GlyphRotation.FromDirection(new(random.NextDouble() - 0.5, random.NextDouble() - 0.5)));
        }

        static void Check(GlyphRotation rotation)
        {
            var copy = GlyphRotation.FromDirection(new(rotation.Cos, rotation.Sin));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(rotation.Sin), BitConverter.DoubleToInt64Bits(copy.Sin));
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(rotation.Cos), BitConverter.DoubleToInt64Bits(copy.Cos));
        }
    }

    [TestMethod]
    public void Run_KeepsItsRotations()
    {
        GlyphRotation[] rotations = [default, new(Math.PI / 2), new(double.NaN)];
        var run = new GlyphRun(s_icons, 16, [Square, Square, Square], [new(0, 0), new(100, 5), new(7, 7)], rotations);
        rotations[1] = default;
        CollectionAssert.AreEqual(new GlyphRotation[] { default, new(Math.PI / 2), new(double.NaN) }, run.Rotations.ToArray());
        Assert.AreEqual(new Matrix3x2F64(16, 0, 0, 16, 0, 0), run.GetGlyphTransform(0));
        Assert.AreEqual(new Matrix3x2F64(0, 16, -16, 0, 100, 5), run.GetGlyphTransform(1));
        Assert.IsFalse(run.GetGlyphTransform(2).IsFinite);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphTransform(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.GetGlyphTransform(-1));

        // A part has the ones of its glyphs.
        var part = run.Slice(1, 1);
        CollectionAssert.AreEqual(new GlyphRotation[] { new(Math.PI / 2) }, part.Rotations.ToArray());
        Assert.AreEqual(run.GetGlyphTransform(1), part.GetGlyphTransform(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => part.GetGlyphTransform(1));
        Assert.IsTrue(run.Slice(0, 1).Rotations.IsEmpty);
        Assert.AreEqual(run.GetGlyphTransform(0), run.Slice(0, 1).GetGlyphTransform(0));
        CollectionAssert.AreEqual(new GlyphRotation[] { default, new(Math.PI / 2) }, run.Slice(0, 2).Rotations.ToArray());
        CollectionAssert.AreEqual(new GlyphRotation[] { new(double.NaN) }, run.Slice(1, 2).Slice(1, 1).Rotations.ToArray());

        // A run that turns nothing is the same as one without rotations.
        Assert.IsTrue(new GlyphRun(s_icons, 16, [Square, 0], [new(0, 0), new(1, 0)], [default, new(0)]).Rotations.IsEmpty);
        Assert.IsTrue(new GlyphRun(s_icons, 16, [Square], [new(0, 0)]).Rotations.IsEmpty);
        Assert.AreEqual(new Matrix3x2F64(16, 0, 0, 16, 3, 4), new GlyphRun(s_icons, 16, [Square], [new(3, 4)]).GetGlyphTransform(0));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphRun(s_icons, 16, [1, 2], [default, default], [default]));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphRun(s_icons, 16, [], [], [default]));
    }

    [TestMethod]
    public void Run_KeepsItsText()
    {
        // A letter with a mark, the hyphen at the end of a line, and a ligature.
        const string text = "a\u0301-ffi";
        TextRange[] clusters = [new(0, 2), new(0, 2), new(3, 3), new(3, 6)];
        var run = new GlyphRun(s_icons, 16, [1, 1, 1, 1], new PointF64[4], [], text, clusters);
        clusters[0] = default;
        Assert.AreSame(text, run.Text);
        CollectionAssert.AreEqual(new TextRange[] { new(0, 2), new(0, 2), new(3, 3), new(3, 6) }, run.Clusters.ToArray());
        Assert.IsTrue(run.Rotations.IsEmpty);

        // Two parts of a cluster have the same place in the same text.
        var (first, second) = (run.Slice(0, 1), run.Slice(1, 3));
        Assert.AreSame(text, first.Text);
        Assert.AreSame(text, second.Text);
        CollectionAssert.AreEqual(new TextRange[] { new(0, 2) }, first.Clusters.ToArray());
        CollectionAssert.AreEqual(new TextRange[] { new(0, 2), new(3, 3), new(3, 6) }, second.Clusters.ToArray());

        var without = new GlyphRun(s_icons, 16, [1], [default]);
        Assert.IsNull(without.Text);
        Assert.IsTrue(without.Clusters.IsEmpty);
        CollectionAssert.AreEqual(new GlyphRotation[] { new(1) }, new GlyphRun(s_icons, 16, [1], [default], [new(1)], "", [default]).Rotations.ToArray());

        Assert.ThrowsExactly<ArgumentNullException>(() => new GlyphRun(s_icons, 16, [1], [default], [], null!, [default]));
        Assert.ThrowsExactly<ArgumentException>(() => new GlyphRun(s_icons, 16, [1], [default], [], "a", []));
        foreach (var cluster in new TextRange[] { new(-1, 0), new(0, 2), new(1, 0), new(2, 2), new(int.MinValue, int.MaxValue) })
        {
            Assert.ThrowsExactly<ArgumentException>(() => new GlyphRun(s_icons, 16, [1], [default], [], "a", [cluster]));
        }
    }

    [TestMethod]
    public void TurnedGlyphs_HaveBounds()
    {
        // The square goes from (2, -8) to (12, 0). A quarter of a turn to the right brings what is above the origin to its right.
        PointF64[] positions = [new(0, 0), new(100, 5), new(900, 900)];
        var run = new GlyphRun(s_icons, 16, [Square, Square, Square], positions, [default, new(Math.PI / 2), new(double.NaN)]);
        Assert.AreEqual(new RectF64(2, -8, 108, 17), run.Bounds);
        Assert.AreEqual(new RectF64(100, 7, 108, 17), run.Slice(1, 1).Bounds);
        Assert.IsTrue(run.Slice(2, 1).Bounds.IsEmpty);

        // The corner that is far away reaches farther than each side: (0.75, -0.5) is at (√2 / 2) · (1.25, 0.25).
        Assert.AreEqual(1.25 * Math.Sqrt(0.5), new GlyphRun(s_icons, 16, [Square], [new(0, 0)], [new(Math.PI / 4)]).ReachOfGlyphs, 1e-15);
    }

    [TestMethod]
    public void Run_KnowsHowFarItsGlyphsDraw()
    {
        // In the space of a glyph, to all four sides. A glyph that is not drawn does not count.
        const uint far = 2;
        foreach (var box in new RectF64[] { new(0, 0, 40, 1), new(-40, 0, -39, 1), new(0, 0, 1, 40), new(0, -40, 1, 1) })
        {
            var font = new IconFont(new PathBuilder().Build(), new PathBuilder().AddRect(new(0.125, -0.5, 0.75, 0)).Build(), new PathBuilder().AddRect(box).Build());
            var run = new GlyphRun(font, 16, [Square, 0, far, Square], [new(0, 0), new(500, 0), new(5, 0), new(0, 900)]);
            Assert.AreEqual(40.0, run.ReachOfGlyphs);
            Assert.AreEqual(0.75, run.Slice(0, 2).ReachOfGlyphs);
            Assert.AreEqual(0.75, new GlyphRun(font, 16, [far, Square], [new(double.NaN, 0), new(0, 0)]).ReachOfGlyphs);
        }
        Assert.AreEqual(0.0, new GlyphRun(s_icons, 16, [0], [new(0, 0)]).ReachOfGlyphs);
        Assert.AreEqual(0.0, new GlyphRun(s_icons, 16, [], []).ReachOfGlyphs);
    }

    [TestMethod]
    public void Run_HasParts()
    {
        var run = new GlyphRun(s_icons, 16, [Square, 0, Square, 55], [new(0, 0), new(1, 0), new(200, 0), new(3, 0)]);
        Assert.AreSame(run, run.Slice(0, 4));
        var part = run.Slice(1, 3).Slice(1, 1);
        CollectionAssert.AreEqual(new[] { Square }, part.Glyphs.ToArray());
        Assert.AreEqual(new PointF64(200, 0), part.Positions[0]);
        Assert.AreEqual(16.0, part.Size);
        Assert.AreEqual(new RectF64(202, -8, 212, 0), part.Bounds);
        Assert.AreEqual(0, run.Slice(4, 0).Count);
        foreach (var (start, count) in new[] { (-1, 1), (0, 5), (5, 0), (4, 1), (1, -1), (int.MaxValue, int.MaxValue) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Slice(start, count));
        }
    }

    [TestMethod]
    public void Outline_IsAddedToAPath()
    {
        var font = CreateFont().Add(Painted, new Solid(0, 1));
        var builder = new PathBuilder().AddRect(new(0, 0, 1, 1));
        Assert.AreEqual(GlyphKind.Outline, font.GetKind(Square));
        Assert.IsTrue(font.TryGetOutline(Square, builder));
        AssertNear(new RectF64(0, -0.6, 1, 1), builder.Build().Bounds);

        Assert.AreEqual(GlyphKind.Painting, font.GetKind(Painted));
        Assert.IsFalse(font.TryGetOutline(Painted, builder));
        Assert.AreEqual(GlyphKind.Empty, font.GetKind(uint.MaxValue));
        Assert.IsFalse(font.TryPaint(Square, new ReferenceGlyphPainter(new(0, 0, 1, 1), Matrix3x2F64.Identity, s_text)));
    }

    [TestMethod]
    public void Outlines_OfManyGlyphsNeedOneBuilder()
    {
        // The second round finds the memory of the first one, so that a renderer allocates nothing for the outlines of a text.
        var font = CreateFont();
        var run = new GlyphRun(font, 12, Enumerable.Repeat(Square, 2000).ToArray(), new PointF64[2000]);
        var builder = new PathBuilder();
        AddOutlines();
        var before = GC.GetAllocatedBytesForCurrentThread();
        AddOutlines();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(2000, builder.Verbs.Count(PathVerb.Move));

        void AddOutlines()
        {
            builder.Clear();
            foreach (var glyph in run.Glyphs)
            {
                if (font.GetKind(glyph) == GlyphKind.Outline && !font.GetBounds(glyph).IsEmpty)
                {
                    font.TryGetOutline(glyph, builder);
                }
            }
        }
    }

    [TestMethod]
    public void PathBuilder_AddGlyphsSpan_MatchesGlyphRun()
    {
        var font = CreateFont();
        uint[] glyphs = [Square, 0, Square];
        PointF64[] positions = [new(10, 20), new(20, 20), new(30, 25)];
        GlyphRotation[] rotations = [default, default, new(Math.PI / 4)];
        var run = new GlyphRun(font, 16, glyphs, positions, rotations);
        var span = new GlyphSpan(font, 16, glyphs, positions, rotations);

        var fromRun = new PathBuilder().AddGlyphs(run).Build();
        var fromSpan = new PathBuilder().AddGlyphs(span).Build();
        CollectionAssert.AreEqual(fromRun.Verbs.ToArray(), fromSpan.Verbs.ToArray());
        CollectionAssert.AreEqual(fromRun.Points.ToArray(), fromSpan.Points.ToArray());

        // Default and zero-size spans add nothing.
        var empty = new PathBuilder().AddGlyphs(default(GlyphSpan)).AddGlyphs(new GlyphSpan(font, 0, glyphs, positions)).Build();
        Assert.IsTrue(empty.IsEmpty);
    }

    [TestMethod]
    public void Layers_HaveColorsAndTheOneOfTheText()
    {
        // The upper half of the square is moved to the right by half of its width.
        var half = Matrix3x2F64.CreateScale(1, 0.5) * Matrix3x2F64.CreateTranslation(300, 300);
        var picture = Draw(new Layers(new Shape(Square, new Solid(1, 1)), new Transformed(half, new Shape(Square, new Solid(TextColor, 0.5f)))));
        AssertColor(default, picture[5, -30]);
        AssertColor(s_blue, picture[20, -50]);
        AssertColor(s_blue, picture[60, -10]);
        AssertColor(Over(s_text.WithAlpha(0.375f), s_blue), picture[60, -40]);
        AssertColor(s_text.WithAlpha(0.375f), picture[90, -40]);
        Assert.AreEqual(2, picture.DrawCount);
    }

    [TestMethod]
    [DataRow(GradientSpread.Pad)]
    [DataRow(GradientSpread.Repeat)]
    [DataRow(GradientSpread.Reflect)]
    public void LinearGradient_FollowsItsThirdPoint(GradientSpread spread)
    {
        PointF64 p0 = new(200, 100), p1 = new(500, 200), p2 = new(100, 400);
        var stops = new (double, int, float)[] { (-0.25, 0, 1), (0.5, 1, 1), (0.5, 2, 1), (1.125, TextColor, 1) };
        var picture = Draw(new Shape(Square, new Linear(p0, p1, p2, spread, stops)));
        CheckPixels(picture, point =>
        {
            // The line through the point in the direction from p0 to p2 crosses the one from p0 to p1 here.
            SizeF64 way = p1 - p0, turned = p2 - p0;
            return SizeF64.Cross(point - p0, turned) / SizeF64.Cross(way, turned);
        }, spread, stops);
    }

    [TestMethod]
    [DataRow(GradientSpread.Pad)]
    [DataRow(GradientSpread.Reflect)]
    public void SweepGradient_TurnsAsInAFont(GradientSpread spread)
    {
        var center = new PointF64(333, 222);
        var stops = new (double, int, float)[] { (0, 0, 1), (1, 1, 0.5f) };
        foreach (var (start, end) in new[] { (0.0, 360.0), (45, 100), (300, -45) })
        {
            var picture = Draw(new Shape(Square, new Sweep(center, start, end, spread, stops)));
            CheckPixels(picture, point =>
            {
                // Against the clock, where y points up.
                var degrees = Math.Atan2(point.Y - center.Y, point.X - center.X) * 180 / Math.PI;
                return ((degrees < 0 ? degrees + 360 : degrees) - start) / (end - start);
            }, spread, stops);
        }
    }

    [TestMethod]
    public void RadialGradient_GoesFromCircleToCircle()
    {
        // The circles grow to the right. All of them touch two lines from (100, 300), and nothing is outside of these.
        PointF64 c0 = new(200, 300), c1 = new(400, 300);
        var stops = new (double, int, float)[] { (0, 0, 1), (1, 1, 1) };
        var picture = Draw(new Shape(Square, new Radial(c0, 50, c1, 150, GradientSpread.Pad, stops)));
        AssertColor(default, picture[12, -55]);
        CheckPixels(picture, point =>
        {
            // The largest circle through the point, found by trying all of them.
            for (var t = 10.0; t > -1; t -= 1.0 / 4096)
            {
                var radius = 50 + 100 * t;
                if (radius >= 0 && (point - PointF64.Lerp(c0, c1, t)).Length <= radius)
                {
                    return t;
                }
            }
            return double.NaN;
        }, GradientSpread.Pad, stops, 2e-3f);
    }

    [TestMethod]
    [DataRow(BlendMode.SourceIn)]
    [DataRow(BlendMode.SourceOut)]
    [DataRow(BlendMode.DestinationIn)]
    [DataRow(BlendMode.Xor)]
    [DataRow(BlendMode.Clear)]
    public void Composite_SeesOnlyItsOwnBackdrop(BlendMode mode)
    {
        // The backdrop is the left part of the square, the source the lower part. Both are opaque. Blue is under all of it.
        var backdrop = new Shape(Square, new Transformed(Matrix3x2F64.CreateScale(0.5, 1), new Shape(Square, new Solid(0, 1))));
        var source = new Shape(Square, new Transformed(Matrix3x2F64.CreateScale(1, 0.5), new Shape(Square, new Solid(TextColor, 1))));
        var picture = Draw(new Layers(new Shape(Square, new Solid(1, 1)), new Composite(source, mode, backdrop)), Color.FromLinear(1, 1, 0));
        Color yellow = Color.FromLinear(1, 1, 0), left = s_blue, right = s_blue, both = s_blue;
        switch (mode)
        {
            case BlendMode.SourceIn:
                both = yellow;
                break;
            case BlendMode.SourceOut:
                right = yellow;
                break;
            case BlendMode.DestinationIn:
                both = s_red;
                break;
            case BlendMode.Xor:
                (left, right) = (s_red, yellow);
                break;
        }
        AssertColor(left, picture[20, -50]);
        AssertColor(both, picture[20, -20]);
        AssertColor(right, picture[60, -20]);
        AssertColor(s_blue, picture[60, -50]);
    }

    [TestMethod]
    public void GlyphColors_AreEqualIfTheyAlwaysGiveTheSame()
    {
        Assert.AreEqual(new GlyphColor(s_red), new GlyphColor(s_red));
        Assert.AreEqual(new GlyphColor(s_red).GetHashCode(), new GlyphColor(s_red).GetHashCode());
        Assert.IsTrue(GlyphColor.FromText(0.5f) == GlyphColor.FromText(0.5f));
        Assert.IsTrue(GlyphColor.FromText(0.5f) != GlyphColor.FromText(1));
        Assert.IsTrue(new GlyphColor(s_red) != new GlyphColor(s_blue));
        Assert.AreNotEqual(new GlyphColor(Colors.Black), GlyphColor.FromText(1)); // Equal only for a black text.
    }

    [TestMethod]
    public void RadialGradient_DoesNotPaintTheTangentOrTheTip()
    {
        var painter = new ReferenceGlyphPainter(new(0, 0, 2, 2), Matrix3x2F64.Identity, s_text);
        var line = new GlyphColorLine([new(0, new(s_red)), new(1, new(s_blue))], GradientSpread.Pad);
        painter.FillRadial(new(0.5, 0.5), 0, new(1.5, 0.5), 1, line);
        AssertColor(default, painter[0, 1]); // No finite circle touches the tangent away from the origin.
        AssertColor(s_blue, painter[1, 1]);

        painter = new ReferenceGlyphPainter(new(0, 0, 1, 1), Matrix3x2F64.Identity, s_text);
        painter.FillRadial(new(0.5, 0.5), 0, new(0.5, 0.5), 1, line);
        AssertColor(default, painter[0, 0]); // The only solution has radius zero.
    }

    [TestMethod]
    public void Repeat_KeepsTheEndpointsOfTheDefinedInterval()
    {
        var painter = new ReferenceGlyphPainter(new(-1, 0, 3, 1), Matrix3x2F64.Identity, s_text);
        var line = new GlyphColorLine([new(0, new(s_red)), new(1, new(s_blue))], GradientSpread.Repeat);
        painter.FillLinear(new(0.5, 0), new(1.5, 0), line);
        AssertColor(s_red, painter[-1, 0]);
        AssertColor(s_red, painter[0, 0]);
        AssertColor(s_blue, painter[1, 0]);
        AssertColor(s_blue, painter[2, 0]);
    }

    [TestMethod]
    public void Graphs_StopAtTheirCallLimit()
    {
        var paint = new Layers([.. Enumerable.Repeat(new Solid(0, 1), 1100)]);
        var painter = new ReferenceGlyphPainter(new(0, 0, 1, 1), s_size, s_text);
        Assert.IsTrue(CreateFont().Add(Painted, paint).TryPaint(Painted, painter));
        Assert.IsLessThanOrEqualTo(1000, painter.DrawCount);
    }

    [TestMethod]
    public void SoftLight_HasTheNumbersOfTheFormula()
    {
        // Red has a dark source: 0.5 - (1 - 2 * 0.25) * 0.5 * (1 - 0.5).
        // Green has a light source over a dark color: D = ((16 * 0.125 - 12) * 0.125 + 4) * 0.125 = 0.34375, and 0.125 + 0.5 * (D - 0.125).
        // Blue has a light source over a light color: D = 0.8, the root of 0.64, and 0.64 + 0.5 * (D - 0.64).
        AssertColor(Color.FromLinear(0.375f, 0.234375f, 0.72f), Blend(Color.FromLinear(0.25f, 0.75f, 0.75f), Color.FromLinear(0.5f, 0.125f, 0.64f)));

        // A source of one half changes nothing. A white one gives D, a black one the square.
        AssertColor(Color.FromLinear(0.2f, 0.5f, 0.9f), Blend(Color.FromLinear(0.5f, 0.5f, 0.5f), Color.FromLinear(0.2f, 0.5f, 0.9f)));
        AssertColor(Color.FromLinear(0.8f, 0.34375f, 1), Blend(Color.FromLinear(1, 1, 1), Color.FromLinear(0.64f, 0.125f, 1)));
        AssertColor(Color.FromLinear(0.25f, 0.04f, 0), Blend(Color.FromLinear(0, 0, 0), Color.FromLinear(0.5f, 0.2f, 0)));

        // With alpha: 0.5 of the source, 0.8 of the destination. Alpha is 0.5 + 0.8 * 0.5 = 0.9.
        // Red times alpha is 0.25 * 0.5 * 0.2 for the source alone, 0.5 * 0.8 * 0.5 for the destination alone, 0.375 * 0.5 * 0.8 for both: 0.375.
        AssertColor(Color.FromLinear(0.375f / 0.9f, 0, 0, 0.9f), Blend(Color.FromLinear(0.25f, 0, 0, 0.5f), Color.FromLinear(0.5f, 0, 0, 0.8f)));

        // Where one of them has nothing, the other one stays.
        AssertColor(s_red, Blend(default, s_red));
        AssertColor(s_red, Blend(s_red, default));

        static Color Blend(Color source, Color destination)
        {
            var painter = new ReferenceGlyphPainter(new(0, 0, 1, 1), Matrix3x2F64.Identity, s_text);
            painter.Fill(new GlyphColor(destination));
            painter.PushGroup();
            painter.Fill(new GlyphColor(source));
            painter.PopGroup(BlendMode.SoftLight);
            return painter[0, 0];
        }
    }

    [TestMethod]
    public void Clips_ApplyOnceToAGroup()
    {
        // The square is moved by half of a pixel, so its left edge covers half of the pixel at 10.
        var move = Matrix3x2F64.CreateTranslation(5, 0);
        var paint = new Transformed(move, new Shape(Square, new Composite(new Solid(0, 1), BlendMode.SourceOver, new Solid(1, 1))));
        var picture = Draw(paint);
        AssertColor(s_red, picture[11, -30]);
        AssertColor(s_red.WithAlpha(0.5f), picture[10, -30]);
    }

    [TestMethod]
    public void Graphs_CanContainThemselves()
    {
        var font = CreateFont()
            .Add(Painted, new Layers(new Shape(Square, new Solid(0, 1)), new Composite(new OtherGlyph(Other), BlendMode.SourceOver, new OtherGlyph(Painted))))
            .Add(Other, new Transformed(Matrix3x2F64.CreateScale(0.5), new Layers(new OtherGlyph(Painted), new OtherGlyph(Other))));
        var painter = new ReferenceGlyphPainter(new(0, -8, 8, 0), Matrix3x2F64.CreateScale(10), s_text);
        Assert.IsTrue(font.TryPaint(Painted, painter));
        AssertColor(s_red, painter[4, -3]);
        // The transform and the clip of the glyph, and a group for each turn of the graph. Reading a pixel checks that all are closed again.
        Assert.IsInRange(8, 64, painter.LargestDepth, "depth");
        Assert.IsInRange(2, 1000, painter.DrawCount, "draws");
    }

    [TestMethod]
    public void Bitmap_InsideTheLastPixel_CannotRoundPastTheBuffer()
    {
        var painter = new ReferenceGlyphPainter(new(0, 0, 1, 1), Matrix3x2F64.Identity, s_text);
        painter.DrawBitmap(GlyphBitmap.FromBgra8PremultipliedEncoded([0, 0, 255, 255], new(1, 1), new(-1e20, -1e20, 1, 1)));
        AssertColor(s_red, painter[0, 0]);
    }

    [TestMethod]
    public void Bitmap_IsUpright()
    {
        // Red and blue in the first row, nothing and half transparent white in the second one.
        byte[] pixels = [0, 0, 255, 255, 255, 0, 0, 255, 0, 0, 0, 0, 128, 128, 128, 128];
        var font = CreateFont().Add(Painted, pixels, new Size32(2, 2), new RectF64(100, 0, 700, 600));
        AssertNear(new RectF64(0.1, -0.6, 0.7, 0), font.GetBounds(Painted));
        var picture = new ReferenceGlyphPainter(new(0, -70, 80, 10), s_size, s_text);
        Assert.IsTrue(font.TryPaint(Painted, picture));
        AssertColor(Color.FromLinear(1, 0, 0), picture[20, -50]);
        AssertColor(Color.FromLinear(0, 0, 1), picture[60, -50]);
        AssertColor(default, picture[20, -20]);
        AssertColor(Color.FromLinear(1, 1, 1, 128 / 255f), picture[60, -20]);

        Assert.ThrowsExactly<ArgumentException>(() => GlyphBitmap.FromBgra8PremultipliedEncoded(new byte[15], new Size32(2, 2), default));
        Assert.ThrowsExactly<ArgumentException>(() => GlyphBitmap.FromBgra8PremultipliedEncoded([], new Size32(0, 5), default));
        Assert.ThrowsExactly<ArgumentException>(() => GlyphBitmap.FromBgra8PremultipliedEncoded([], new Size32(1 << 16, 1 << 16), default));
    }

    [TestMethod]
    public void GlyphColorStop_HasValueEquality()
    {
        var a = new GlyphColorStop(0.5, new GlyphColor(s_red));
        var b = new GlyphColorStop(0.5, new GlyphColor(s_red));
        var c = new GlyphColorStop(0.75, new GlyphColor(s_red));
        var d = new GlyphColorStop(0.5, GlyphColor.FromText(0.5));
        Assert.IsTrue(a == b);
        Assert.IsFalse(a != b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a != c);
        Assert.IsTrue(a != d);
        var nan = new GlyphColorStop(double.NaN, new GlyphColor(s_red));
        var nanCopy = new GlyphColorStop(double.NaN, new GlyphColor(s_red));
        Assert.IsTrue(nan == nanCopy);
        Assert.AreEqual(nan.GetHashCode(), nanCopy.GetHashCode());
    }

    // The example of site/docs/text-lines.md. Change both together.
    [TestMethod]
    public void Example_DoesWhatItSays()
    {
        var leaf = new PathBuilder().AddEllipse(new RectF64(0, 4, 24, 20)).Build();
        var heart = new PathBuilder().AddEllipse(new RectF64(2, 0, 22, 24)).Build();
        var icons = new IconFont(leaf, heart);
        var run = new GlyphRun(icons, size: 2, glyphs: [0, 1], positions: [new(10, 10), new(70, 10)]);
        Assert.AreEqual(new RectF64(10, 10, 114, 58), run.Bounds);
        Assert.AreEqual(GlyphKind.Empty, icons.GetKind(2));
        Assert.IsFalse(icons.TryGetOutline(2, new PathBuilder()));
        Assert.IsTrue(icons.TryGetOutline(1, new PathBuilder()));
    }

    [TestMethod]
    public void AddGlyphs_PutsOutlinesAtTheirPlaces()
    {
        // The place of the glyphs 0 and 5 has no outline, and one position is not finite.
        var run = new GlyphRun(s_icons, 8, [1, 0, 1, 5, 1], [new(10, 20), new(5, 5), new(double.NaN, 0), new(1, 1), new(30, 20)]);
        var builder = new PathBuilder().AddRect(new(0, 0, 1, 1)).MoveTo(new(7, 7)).AddGlyphs(run);
        var expected = new PathBuilder().AddRect(new(0, 0, 1, 1)).AddRect(new(11, 16, 16, 20)).AddRect(new(31, 16, 36, 20));
        Assert.AreEqual(expected.CurrentPoint, builder.CurrentPoint);
        var (path, expectedPath) = (builder.Build(), expected.Build());
        CollectionAssert.AreEqual(expectedPath.Points.ToArray(), path.Points.ToArray());
        CollectionAssert.AreEqual(expectedPath.Verbs.ToArray(), path.Verbs.ToArray());

        // Turned ones, and one that is not drawn.
        var turned = new GlyphRun(s_icons, 8, [1, 1, 1], [new(10, 20), new(30, 20), new(50, 20)], [new(Math.PI / 2), new(double.NaN), default]);
        path = new PathBuilder().AddGlyphs(turned).Build();
        CollectionAssert.AreEqual(new PointF64[] { new(14, 21), new(14, 26), new(10, 26), new(10, 21), new(51, 16), new(56, 16), new(56, 20), new(51, 20) }, path.Points.ToArray());

        // Without an outline, a contour that was started goes on.
        builder.Clear().MoveTo(new(7, 7)).AddGlyphs(new(s_icons, 8, [0, 5], [new(1, 1), new(2, 2)])).LineTo(new(8, 8));
        CollectionAssert.AreEqual(new PointF64[] { new(7, 7), new(8, 8) }, builder.Build().Points.ToArray());
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.AddGlyphs(null!));
    }

    /// <summary>The contours of a TrueType font go the other way than those of a CFF font. With a rectangle over them, one of the two would get holes.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AddGlyphs_GoesClockwise(bool isClockwise)
    {
        // A box with a hole, and a curve beside it that is open. The second letter is the first one backwards.
        const string Clockwise = "M 0 -8 L 6 -8 L 6 0 L 0 0 Z M 2 -6 L 2 -2 L 4 -2 L 4 -6 Z M 7 0 Q 7 -8 10 -8 C 13 -8 15 -4 15 0";
        const string Backwards = "M 0 0 L 6 0 L 6 -8 L 0 -8 Z M 4 -6 L 4 -2 L 2 -2 L 2 -6 Z M 15 0 C 15 -4 13 -8 10 -8 Q 7 -8 7 0";
        var font = new IconFont(GeometryPath.Parse(isClockwise ? Clockwise : Backwards));
        var builder = new PathBuilder().AddRect(new(0, 0, 1, 1)).MoveTo(new(50, 50)).AddGlyphs(new(font, 1, [0, 0], [new(10, 20), new(30, 20)]));
        Assert.AreEqual(new PointF64(45, 20), builder.CurrentPoint);
        var path = builder.Build();
        var expected = new PathBuilder().AddRect(new(0, 0, 1, 1));
        foreach (var x in new[] { 10, 30 })
        {
            expected.AddPath(GeometryPath.Parse(Clockwise), Matrix3x2F64.CreateTranslation(x, 20));
        }
        CollectionAssert.AreEqual(expected.Build().Verbs.ToArray(), path.Verbs.ToArray());
        CollectionAssert.AreEqual(expected.Build().Points.ToArray(), path.Points.ToArray());

        // A line through the letters: they stay full, the hole is only filled where the line is, and what is around stays empty.
        path = builder.AddRect(new(5, 15, 50, 17)).Build();
        foreach (var x in new[] { 0.0, 20 })
        {
            Assert.IsTrue(path.Contains(new(11 + x, 16)));
            Assert.IsTrue(path.Contains(new(11 + x, 19)));
            Assert.IsTrue(path.Contains(new(13 + x, 16)));
            Assert.IsFalse(path.Contains(new(13 + x, 14.5)));
            Assert.IsTrue(path.Contains(new(20 + x, 16)));
            Assert.IsTrue(path.Contains(new(20 + x, 13)));
            Assert.IsFalse(path.Contains(new(16.5 + x, 13)));
        }
    }

    [TestMethod]
    public void Ink_IsBetweenTwoHeights()
    {
        var font = CreateFont()
            .Add(4, GeometryPath.Parse("M 0 0 L 1000 0 L 500 1000 Z")) // A triangle that points up
            .Add(5, GeometryPath.Parse("M 100 600 L 100 -200 L 200 -200 L 200 500 L 700 500 L 700 -200 L 800 -200 L 800 600 Z")) // Two legs
            .Add(6, new PathBuilder().AddEllipse(new(0, 0, 1000, 1000)).Build())
            .Add(Painted, new byte[4], new(1, 1), new(100, 0, 700, 600))
            .Add(7, GeometryPath.Parse("M 0 0 L 300 0 L 300 300 L 0 300 Z M 600 0 L 900 0 L 900 300 L 600 300 Z"));

        // The triangle is cut at the lower edge of the line, where it is wider.
        AssertInk(font, [4], [new(200, 50)], 10, 30, (200 + 10, 200 + 90));
        AssertInk(font, [4], [new(200, 50)], -1000, 0, (200 + 25, 200 + 75));
        AssertInk(font, [4], [new(200, 50)], double.NegativeInfinity, double.PositiveInfinity, (200, 300));

        // One part for each glyph, so there is no piece of a line between two legs. The widest place of a curve is found too.
        AssertInk(font, [5], [new(0, 0)], 5, 10, (10, 80));
        AssertInk(font, [7], [new(0, 0)], -10, 10, (0, 90));
        AssertInk(font, [6], [new(0, 100)], 40, 60, (0, 100));
        AssertInk(font, [6], [new(0, 100)], 80, 200, (50 - 40, 50 + 40));

        // Ink that only touches an edge of the line is not in it.
        AssertInk(font, [Square], [new(0, 0)], 0, 10);
        AssertInk(font, [Square], [new(0, 0)], -70, -60);
        AssertInk(font, [Square], [new(0, 0)], -1, 10, (10, 70));

        // The order of the glyphs does not matter. Parts that touch or overlap are one.
        AssertInk(font, [Square, Square, Square, Square, Square], [new(200, 0), new(0, 0), new(60, 0), new(400, 0), new(210, 0)], -5, 5, (10, 130), (210, 280), (410, 470));

        // What has colors counts with its bounds. Nothing comes from an empty glyph, or from a place that is not finite.
        var painting = font.GetBounds(Painted) * 100;
        AssertInk(font, [Painted], [new(5, 0)], -5, 5, (5 + painting.Left, 5 + painting.Right));
        AssertInk(font, [0, Square, Square], [new(5, 0), new(double.NaN, 0), new(0, double.PositiveInfinity)], -5, 5);

        // No height, and heights that are no numbers
        foreach (var (top, bottom) in new[] { (-5.0, -5.0), (5, -5), (double.NaN, 0), (0, double.NaN) })
        {
            AssertInk(font, [Square], [new(0, 0)], top, bottom);
        }
        Assert.AreEqual(0, new GlyphRun(font, 0, [Square], [new(0, 0)]).GetInk(-1, 1, new (double, double)[1]));

        // A destination that is too short gets the first ones.
        var run = new GlyphRun(font, 100, [Square, Square], [new(200, 0), new(0, 0)]);
        Assert.AreEqual(2, run.GetInk(-5, 5, []));
        var one = new (double Start, double End)[1];
        Assert.AreEqual(2, run.GetInk(-5, 5, one));
        Assert.AreEqual(10, one[0].Start, 1e-9);

        static void AssertInk(GlyphSource font, uint[] glyphs, PointF64[] positions, double top, double bottom, params (double Start, double End)[] expected)
        {
            var run = new GlyphRun(font, 100, glyphs, positions);
            var parts = new (double Start, double End)[8];
            Assert.AreEqual(expected.Length, run.GetInk(top, bottom, parts));
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].Start, parts[i].Start, 0.1);
                Assert.AreEqual(expected[i].End, parts[i].End, 0.1);
            }

            // The same line from top to bottom: x and y of the places change, and the line is over the left edges of the squares.
            if (glyphs.All(static glyph => glyph == Square))
            {
                var vertical = new GlyphRun(font, 100, glyphs, [.. positions.Select(static place => new PointF64(place.Y, place.X))]) { IsVertical = true };
                var bounds = font.GetBounds(Square) * 100;
                var count = vertical.GetInk(bounds.Left - 1, bounds.Left + 1, parts);
                var finite = positions.Where(static place => place.IsFinite && place.Y == 0).ToArray();
                Assert.AreEqual(finite.Length > 0, count > 0);
                if (count > 0)
                {
                    Assert.AreEqual(finite.Min(static place => place.X) + bounds.Top, parts[0].Start, 1e-9);
                    Assert.AreEqual(finite.Max(static place => place.X) + bounds.Bottom, parts[count - 1].End, 1e-9);
                }
            }
        }
    }

    [TestMethod]
    public void AddGlyphs_TurnsEachGlyphAlone()
    {
        // The same square in both directions: together they have no area.
        var font = new IconFont(GeometryPath.Parse("M 0 0 L 1 0 L 1 1 L 0 1 Z"), GeometryPath.Parse("M 0 0 L 0 1 L 1 1 L 1 0 Z"));
        foreach (var glyphs in new uint[][] { [0, 1], [1, 0], [1, 1] })
        {
            var path = new PathBuilder().AddGlyphs(new(font, 1, glyphs, [new(0, 0), new(2, 0)])).AddRect(new(0, 0.25, 3, 0.75)).Build();
            Assert.IsTrue(path.Contains(new(0.5, 0.5)));
            Assert.IsTrue(path.Contains(new(2.5, 0.5)));
        }
    }

    [TestMethod]
    public void FindingInk_AllocatesNothing() => NewThread.Run(static () =>
    {
        var run = new GlyphRun(new IconFont(GeometryPath.Parse("M 0 0 L 1 0 C 2 0 2 1 1 1 L 0 1 Z")), 20, [0, 0, 0], [new(100, 0), new(0, 0), new(50, 0)]);
        var parts = new (double Start, double End)[4];
        run.GetInk(5, 6, parts);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            run.GetInk(5, 6 + i * 0.01, parts);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(3, run.GetInk(5, 6, parts));
    });

    /// <summary>The reference takes many points on the outline of each glyph.</summary>
    [TestMethod]
    public void Ink_OfRandomOutlines_IsTheOneOfTheirPoints()
    {
        var random = new Random(20261226);
        var found = 0;
        for (var round = 0; round < 300; round++)
        {
            var builder = new PathBuilder();
            for (var contour = random.Next(1, 4); contour > 0; contour--)
            {
                builder.MoveTo(RandomPoint());
                for (var i = random.Next(1, 6); i > 0; i--)
                {
                    _ = random.Next(3) switch
                    {
                        0 => builder.LineTo(RandomPoint()),
                        1 => builder.QuadraticTo(RandomPoint(), RandomPoint()),
                        _ => builder.CubicTo(RandomPoint(), RandomPoint(), RandomPoint()),
                    };
                }
                _ = random.Next(2) == 0 ? builder.Close() : builder;
            }
            var outline = builder.Build();
            var run = new GlyphRun(new IconFont(outline), 50, [0], [new(random.Next(100), random.Next(100))], [new(random.Next(3) * random.NextDouble())])
            {
                IsVertical = random.Next(2) == 0,
            };
            var bounds = run.Bounds;
            var (from, to) = run.IsVertical ? (bounds.Left, bounds.Right) : (bounds.Top, bounds.Bottom);
            var heights = new[] { random.NextDouble(), random.NextDouble() }.Order().Select(part => from + part * (to - from)).ToArray();

            var collector = new LineCollector([]);
            PathFlattener.Flatten(outline, run.GetGlyphTransform(0), 0.001, ref collector);
            var (start, end) = (double.PositiveInfinity, double.NegativeInfinity);
            foreach (var (first, last) in collector.Lines)
            {
                var steps = Math.Ceiling((last - first).Length * 100);
                for (var i = 0; i <= steps; i++)
                {
                    var point = first + (last - first) * (i / Math.Max(steps, 1));
                    var (along, across) = run.IsVertical ? (point.Y, point.X) : (point.X, point.Y);
                    if (across > heights[0] && across < heights[1])
                    {
                        (start, end) = (Math.Min(start, along), Math.Max(end, along));
                    }
                }
            }
            var parts = new (double Start, double End)[2];
            var count = run.GetInk(heights[0], heights[1], parts);
            if (end - start > 1 && heights[1] - heights[0] > 1)
            {
                Assert.AreEqual(1, count, $"Round {round}");
                Assert.AreEqual(start, parts[0].Start, 0.4, $"Round {round}");
                Assert.AreEqual(end, parts[0].End, 0.4, $"Round {round}");
                found++;
            }
        }
        Assert.IsGreaterThan(200, found);

        PointF64 RandomPoint() => new(random.NextDouble() - 0.5, random.NextDouble() - 0.5);
    }

    private struct LineCollector(List<(PointF64 From, PointF64 To)> lines) : ILineSink
    {
        private PointF64 _first;
        private PointF64 _last;

        public List<(PointF64 From, PointF64 To)> Lines { get; } = lines;

        public void BeginContour(PointF64 start) => _first = _last = start;

        public void AddLines(scoped ReadOnlySpan<PointF64> points)
        {
            foreach (var point in points)
            {
                Lines.Add((_last, point));
                _last = point;
            }
        }

        public void EndContour(bool isClosed) => Lines.Add((_last, _first));
    }

    private sealed class IconFont(params GeometryPath[] icons) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => glyph < icons.Length ? GlyphKind.Outline : GlyphKind.Empty;

        public override RectF64 GetBounds(uint glyph) => glyph < icons.Length ? icons[glyph].Bounds : default;

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            if (glyph >= icons.Length)
            {
                return false;
            }
            builder.AddPath(icons[glyph]);
            return true;
        }
    }

    private sealed class NoFont : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => throw new NotSupportedException();

        public override RectF64 GetBounds(uint glyph) => throw new NotSupportedException();

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => throw new NotSupportedException();
    }

    private static InventedFont CreateFont() => new InventedFont(s_red, s_blue, s_green).Add(Square, s_square);

    private static ReferenceGlyphPainter Draw(Paint paint) => Draw(paint, s_text);

    private static ReferenceGlyphPainter Draw(Paint paint, Color textColor)
    {
        var painter = new ReferenceGlyphPainter(new(0, -70, 110, 10), s_size, textColor);
        Assert.IsTrue(CreateFont().Add(Painted, paint).TryPaint(Painted, painter));
        return painter;
    }

    // Compares the pixels inside of the square with a gradient. The offset at a point comes from the specification, in the units of the font.
    private static void CheckPixels(ReferenceGlyphPainter picture, Func<PointF64, double> getOffset, GradientSpread spread, (double Offset, int Color, float Alpha)[] stops, float tolerance = 1e-4f)
    {
        var count = 0;
        for (var y = -60; y < 0; y += 3)
        {
            for (var x = 10; x < 70; x += 3)
            {
                var offset = getOffset(new((x + 0.5) * 10, -(y + 0.5) * 10));
                double first = stops[0].Offset, last = stops[^1].Offset;
                if (spread != GradientSpread.Pad)
                {
                    while (offset < first || offset > last)
                    {
                        var isBefore = offset < first;
                        offset = spread == GradientSpread.Repeat ? offset + (isBefore ? last - first : first - last) : 2 * (isBefore ? first : last) - offset;
                    }
                }
                if (stops.Any(stop => Math.Abs(stop.Offset - offset) < 1e-6))
                {
                    continue;
                }

                var expected = default(Color);
                if (!double.IsNaN(offset))
                {
                    var next = Array.FindIndex(stops, stop => stop.Offset > offset);
                    var (from, to) = next == 0 ? (stops[0], stops[0]) : next < 0 ? (stops[^1], stops[^1]) : (stops[next - 1], stops[next]);
                    var amount = to.Offset == from.Offset ? 0 : (float)((offset - from.Offset) / (to.Offset - from.Offset));
                    expected = Color.FromPremultiplied(GetColor(from) * (1 - amount) + GetColor(to) * amount);
                }
                AssertColor(expected, picture[x, y], tolerance);
                count++;
            }
        }
        Assert.IsTrue(count > 300);

        static System.Numerics.Vector4 GetColor((double Offset, int Color, float Alpha) stop)
        {
            var color = stop.Color switch { 0 => s_red, 1 => s_blue, 2 => s_green, _ => s_text };
            return color.WithAlpha(color.A * stop.Alpha).ToPremultiplied();
        }
    }

    private static Color Over(Color source, Color destination)
        => Color.FromPremultiplied(source.ToPremultiplied() + destination.ToPremultiplied() * (1 - source.A));

    private static void AssertColor(Color expected, Color actual, float tolerance = 1e-5f)
        => Assert.IsLessThanOrEqualTo(tolerance, (expected.ToPremultiplied() - actual.ToPremultiplied()).Length(), $"Expected {expected}, but it is {actual}.");

    private static void AssertNear(RectF64 expected, RectF64 actual)
    {
        Assert.AreEqual(expected.Left, actual.Left, 1e-12);
        Assert.AreEqual(expected.Top, actual.Top, 1e-12);
        Assert.AreEqual(expected.Right, actual.Right, 1e-12);
        Assert.AreEqual(expected.Bottom, actual.Bottom, 1e-12);
    }
}
