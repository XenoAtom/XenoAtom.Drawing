using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Tiles;

/// <summary>Tests what happens to the heights of small letters. The heights of the font are those of Noto Sans.</summary>
[TestClass]
public sealed class GlyphFitTests
{
    private const double XHeight = 0.536;
    private const double CapHeight = 0.714;

    [TestMethod]
    public void SmallAndCapitalLetters_HaveWholePixels()
    {
        for (var size = 8.0; size <= 14; size += 0.125)
        {
            var fit = new GlyphFit(XHeight, CapHeight, size);
            foreach (var height in new[] { XHeight, CapHeight })
            {
                // A flat letter, and a round one that goes beyond it at both ends.
                foreach (var outline in new[] { new PathBuilder().AddRect(new(0.1, -height, 0.3, 0)), new PathBuilder().AddEllipse(new(0.05, -height - 0.012, 0.55, 0.012)) })
                {
                    var bounds = Fit(fit, outline);
                    Assert.AreEqual(0, bounds.Bottom, 1e-9);
                    var pixels = -bounds.Top * size;
                    Assert.AreEqual(Math.Round(pixels), pixels, 1e-9, $"Size {size}, height {height}");
                    Assert.IsLessThan(0.6 + 1e-9, Math.Abs(pixels - height * size), $"Size {size}, height {height}");
                    Assert.AreEqual(outline.Build().Bounds.Left, bounds.Left, 1e-9);
                    Assert.AreEqual(outline.Build().Bounds.Right, bounds.Right, 1e-9);
                }
            }
        }
    }

    [TestMethod]
    public void PartsAboveAndBelow_KeepTheirDistances()
    {
        // An i with its dot, and a p. An x of 6.432 pixels gets 7.
        const double size = 12, growth = 7 / size - XHeight;
        var fit = new GlyphFit(XHeight, CapHeight, size);
        var result = new PathBuilder();
        Assert.IsTrue(fit.TryFit(new PathBuilder().AddRect(new(0.1, -XHeight, 0.2, 0)).AddRect(new(0.1, -0.76, 0.2, -0.66)), result));
        var dot = RectF64.FromPoints(result.Build().Points[4..]);
        Assert.AreEqual(-0.76 - growth, dot.Top, 0.025);
        Assert.AreEqual(0.1, dot.Height, 1e-9);
        Assert.IsGreaterThan(0.09, -7 / size - dot.Bottom);

        var p = Fit(fit, new PathBuilder().AddRect(new(0.1, -XHeight, 0.2, 0.24)));
        Assert.AreEqual(-7 / size, p.Top, 1e-9);
        Assert.AreEqual(0.24, p.Bottom, 0.025);
    }

    [TestMethod]
    public void LettersOfPieces_HaveTheHeightsOfOneContour()
    {
        // An I of a stem that ends inside two bars, in each order and direction, also with a slant. And a 1 whose stem has one bar.
        PointF64[] stem = [new(0.25, -0.65), new(0.35, -0.65), new(0.35, -0.05), new(0.25, -0.05)];
        PointF64[] bottom = [new(0.05, -0.09), new(0.55, -0.09), new(0.55, 0), new(0.05, 0)];
        PointF64[] top = [new(0.05, -CapHeight), new(0.55, -CapHeight), new(0.55, -0.62), new(0.05, -0.62)];
        PointF64[] one = [new(0.3, -CapHeight), new(0.35, -CapHeight), new(0.35, -0.05), new(0.25, -0.05), new(0.25, -0.6), new(0.1, -0.5)];
        PointF64[][][] letters = [[stem, bottom, top], [top, bottom, stem], [bottom, stem, top], [top, stem, bottom], [stem, top, bottom], [bottom, top, stem], [one, bottom], [bottom, one]];
        for (var size = 8.0; size <= 14; size += 0.25)
        {
            var fit = new GlyphFit(XHeight, CapHeight, size);
            var expected = Fit(fit, new PathBuilder().AddRect(new(0.1, -CapHeight, 0.3, 0)));
            foreach (var letter in letters)
            {
                foreach (var slant in new[] { 0, 0.27 })
                {
                    foreach (var isReversed in new[] { false, true })
                    {
                        var outline = new PathBuilder();
                        foreach (var piece in letter)
                        {
                            AddContour(outline, (isReversed ? piece.Reverse() : piece).Select(point => new PointF64(point.X - point.Y * slant, point.Y)));
                        }
                        var bounds = Fit(fit, outline);
                        Assert.AreEqual(expected.Top, bounds.Top, 1e-9, $"Size {size}, slant {slant}");
                        Assert.AreEqual(expected.Bottom, bounds.Bottom, 1e-9, $"Size {size}, slant {slant}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Top_IsFound_WhereverTheContourStarts()
    {
        // A narrow stem, whose level top has some points.
        PointF64[] points =
        [
            new(0.1, -CapHeight), new(0.12, -CapHeight), new(0.14, -CapHeight), new(0.14, -0.3), new(0.14, 0), new(0.12, 0), new(0.1, 0), new(0.1, -0.3),
        ];
        var fit = new GlyphFit(XHeight, CapHeight, 12);
        for (var i = 0; i < points.Length; i++)
        {
            Assert.AreEqual(-9 / 12.0, Fit(fit, AddContour(new(), [.. points[i..], .. points[..i]])).Top, 1e-9, $"Start {i}");
            Assert.AreEqual(-9 / 12.0, Fit(fit, AddContour(new(), points[i..].Concat(points[..i]).Reverse())).Top, 1e-9, $"Start {i}, reversed");
        }
    }

    [TestMethod]
    public void OtherGlyphs_StayAsTheyAre()
    {
        var fit = new GlyphFit(XHeight, CapHeight, 12);
        PathBuilder[] outlines =
        [
            new(),
            new PathBuilder().AddRect(new(0.1, -0.3, 0.4, -0.23)), // A dash
            new PathBuilder().AddRect(new(0.1, -0.1, 0.2, 0.05)), // A comma
            new PathBuilder().AddRect(new(0.1, -0.76, 0.2, -0.5)), // A quote
            new PathBuilder().AddRect(new(0.05, -0.8, 0.95, 0.08)), // As a character of Chinese
            new PathBuilder().AddRect(new(0.05, -0.62, 0.95, 0)), // As a letter with a height of its own
            new PathBuilder().AddRect(new(0.05, -0.66, 0.95, -0.6)).AddRect(new(0.4, -0.6, 0.5, 0)), // The same with a bar
            new PathBuilder().AddRect(new(0.05, -CapHeight, 0.95, -0.62)).AddRect(new(0.4, -0.5, 0.5, -0.05)).AddRect(new(0.05, -0.09, 0.95, 0)), // A stem that does not reach its upper bar
            new PathBuilder().AddRect(new(0.05, -CapHeight, 0.3, -0.46)).AddRect(new(0.4, -0.5, 0.5, -0.05)).AddRect(new(0.05, -0.09, 0.95, 0)), // A bar beside a stem
            new PathBuilder().AddRect(new(0.05, -XHeight, 0.95, -0.46)).AddRect(new(0.4, -0.5, 0.5, 0.08)), // A stroke that starts in a bar and goes below the baseline
            new PathBuilder().AddEllipse(new(0.05, -CapHeight, 0.95, -0.35)).AddRect(new(0.08, -0.4, 0.12, 0)), // A stroke in a corner beside a circle
            new PathBuilder().AddRect(new(0.05, -0.69, 0.55, -0.55)).AddRect(new(0.25, -0.6, 0.35, -0.05)).AddRect(new(0.05, -0.09, 0.55, 0)), // An I lower than H, whose upper bar starts near the x
            new PathBuilder().AddRect(new(0.25, -0.5, 0.35, 0)).AddRect(new(0.34, -XHeight, 0.6, -0.46)), // A bar that only touches a corner of a stem
            AddContour(new PathBuilder().AddRect(new(0.3, -0.09, 0.3, 0)), [new(0.3, -0.05), new(0.2, -XHeight), new(0.4, -XHeight)]), // A bar without a width
        ];
        var result = new PathBuilder().AddRect(new(0, 0, 1, 1));
        for (var i = 0; i < outlines.Length; i++)
        {
            Assert.IsFalse(fit.TryFit(outlines[i], result), $"Outline {i}");
            Assert.IsTrue(result.IsEmpty);
        }
    }

    [TestMethod]
    public void UnknownHeightsAndLargeSizes_ChangeNothing()
    {
        var letter = new PathBuilder().AddRect(new(0.1, -XHeight, 0.3, 0));
        double[] none = [0, -0.5, 0.01, 2, 1e300, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        foreach (var fit in none.Select(x => new GlyphFit(x, CapHeight, 12)).Concat(none.Concat([4, 20]).Select(size => new GlyphFit(XHeight, CapHeight, size))).Append(default))
        {
            Assert.IsTrue(fit.IsNone);
            Assert.IsFalse(fit.TryFit(letter, new()));
            Assert.AreEqual(new RectF64(1, 2, 3, 4), fit.GetBounds(new(1, 2, 3, 4)));
        }

        // Without a height of H, the small letters still have theirs.
        foreach (var capHeight in new[] { 0, 0.3, double.NaN, double.PositiveInfinity })
        {
            Assert.AreEqual(-7 / 12.0, Fit(new(XHeight, capHeight, 12), letter).Top, 1e-9);
        }
    }

    [TestMethod]
    [DataRow(4.01, 8)]
    [DataRow(14, 19.99)]
    public void Change_GetsSmallerTowardBothEnds(double from, double to)
    {
        // A flat letter, and a round one, whose curves go beyond its heights. At the ends, both are as they were.
        const double beyond = 0.012;
        for (var size = from; size <= to; size += 0.01)
        {
            var (fit, strength) = (new GlyphFit(XHeight, CapHeight, size), Math.Min(Math.Min((size - GlyphFit.MinSize) / 4, (GlyphFit.MaxSize - size) / 6), 1));
            var flat = Fit(fit, new PathBuilder().AddRect(new(0.1, -XHeight, 0.3, 0)));
            Assert.IsLessThan(0.6 * strength + 1e-9, Math.Abs(-flat.Top - XHeight) * size, $"Size {size}");
            var round = Fit(fit, new PathBuilder().AddEllipse(new(0.05, -XHeight - beyond, 0.55, beyond)));
            Assert.AreEqual(beyond * (1 - strength), round.Bottom, 1e-9, $"Size {size}");
            Assert.AreEqual(flat.Top - beyond * (1 - strength), round.Top, 1e-9, $"Size {size}");
        }
    }

    [TestMethod]
    public void RandomOutlines_StayInTheirBounds()
    {
        var random = new RandomNumbers(20261225);
        var outline = new PathBuilder();
        var result = new PathBuilder();
        var count = 0;
        for (var i = 0; i < 20_000; i++)
        {
            outline.Clear();
            for (var contour = random.NextInt(3); contour >= 0; contour--)
            {
                outline.MoveTo(Next());
                for (var j = random.NextInt(5); j >= 0; j--)
                {
                    _ = random.NextInt(3) switch
                    {
                        0 => outline.LineTo(Next()),
                        1 => outline.QuadraticTo(Next(), Next()),
                        _ => outline.CubicTo(Next(), Next(), Next()),
                    };
                }
                outline.Close();
            }

            var fit = new GlyphFit(XHeight, CapHeight, random.Next(1, 20));
            if (fit.TryFit(outline, result))
            {
                // What is a little above the baseline can come a little closer to it.
                var bounds = fit.GetBounds(outline.Build().Bounds).Inflate(0.001);
                Assert.IsTrue(bounds.Contains(result.Build().Bounds), $"Outline {i}");
                count++;
            }
        }
        Assert.IsGreaterThan(1000, count);

        PointF64 Next() => new(random.Next(0, 1), random.NextInt(3) switch
        {
            0 => 0,
            1 => random.NextInt(2) == 0 ? -XHeight : -CapHeight,
            _ => random.Next(-1, 0.3),
        });
    }

    [TestMethod]
    public void AnyNumbers_DoNotFail()
    {
        var random = new RandomNumbers(7);
        var outline = new PathBuilder();
        var result = new PathBuilder();
        for (var i = 0; i < 20_000; i++)
        {
            outline.Clear().AddRect(new(0.1, -XHeight, 0.3, 0)).MoveTo(Next());
            for (var j = random.NextInt(4); j >= 0; j--)
            {
                outline.QuadraticTo(Next(), Next());
            }
            var fit = new GlyphFit(random.NextInt(2) == 0 ? XHeight : random.NextAny(), random.NextAny(), random.NextAny());
            Assert.AreEqual(!fit.TryFit(outline, result), result.IsEmpty);
        }

        PointF64 Next() => new(random.NextAny(), random.NextAny());
    }

    [TestMethod]
    public void Fit_DoesNotAllocate_WhenThePathHasRoom()
    {
        var fit = new GlyphFit(XHeight, CapHeight, 12);
        var outline = new PathBuilder().AddEllipse(new(0.05, -XHeight - 0.01, 0.55, 0.01));
        var result = new PathBuilder();
        for (var i = 0; i < 100; i++)
        {
            fit.TryFit(outline, result);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            fit.TryFit(outline, result);
        }
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static PathBuilder AddContour(PathBuilder outline, IEnumerable<PointF64> points)
    {
        var isFirst = true;
        foreach (var point in points)
        {
            _ = isFirst ? outline.MoveTo(point) : outline.LineTo(point);
            isFirst = false;
        }
        return outline.Close();
    }

    private static RectF64 Fit(in GlyphFit fit, PathBuilder outline)
    {
        var result = new PathBuilder();
        Assert.IsTrue(fit.TryFit(outline, result));
        return result.Build().Bounds;
    }
}
