using System.Globalization;
using XenoAtom.Collections;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Follows the steps of a blur with <see cref="double"/>, in one direction, and compares them with the blur that they stand for.</summary>
[TestClass]
public sealed class BlurPlanTests
{
    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    // Filter.glsl adds this to each place between two pixels. A GPU rounds it away, but a driver on the CPU can mix with all bits.
    private const double AddedPlace = 1 / 1024.0;

    private static readonly FilterLimits s_limits = new(new Size32(1920, 1080), 2 * 1920 * 1080, 4096);

    [TestMethod]
    public void Taps_HaveTheVarianceOfTheBlur()
    {
        var taps = new (float Offset, float Weight)[BlurFormula.MaxTaps];
        for (var deviation = 0.011; deviation < 4; deviation *= 1.03)
        {
            var count = BlurFormula.GetTaps(deviation * deviation, taps);
            Assert.IsInRange(1, BlurFormula.MaxTaps, count);
            var (sum, variance) = (0.0, 0.0);
            foreach (var (offset, weight) in taps.AsSpan(0, count))
            {
                // Each one is two pixels.
                var pixel = Math.Floor(offset);
                var share = offset - pixel;
                Assert.IsGreaterThanOrEqualTo(0f, weight);
                sum += 2 * weight;
                variance += 2 * weight * ((1 - share) * pixel * pixel + share * (pixel + 1) * (pixel + 1));

                // The place is one that a GPU knows.
                Assert.AreEqual(0, offset * 256 % 1);
            }
            Assert.AreEqual(1, sum, 1e-6);
            Assert.AreEqual(deviation * deviation, variance, 0.002 * (1 + variance), $"Deviation {deviation}");
        }
    }

    [TestMethod]
    public void SlantedTaps_HaveTheEllipseOfTheBlur()
    {
        var (slanted, straight, random, count) = (new (float Along, float Across, float Weight)[BlurFormula.MaxSlantedTaps], new (float Offset, float Weight)[BlurFormula.MaxTaps], new RandomNumbers(8), 0);
        for (var i = 0; i < 3000; i++)
        {
            var ellipse = new BlurEllipse(Math.Exp(random.Next(-0.5, 7)), Math.Exp(random.Next(-0.5, 7)), random.Next(-1.2, 1.2));
            var (halvingsX, halvingsY) = BlurFormula.GetHalvings(ellipse);
            foreach (var first in new[] { 0, Math.Max(halvingsX, halvingsY) })
            {
                var (rows, columns) = BlurFormula.GetPasses(ellipse, halvingsX, halvingsY, first);
                Assert.IsTrue(rows.Slope == 0 || columns.Slope == 0);
                var isRow = rows.Slope != 0;
                var (along, across) = isRow ? (rows, columns) : (columns, rows);
                if (along.Slope == 0)
                {
                    Assert.AreEqual(0, ellipse.Correlation);
                    continue;
                }
                count++;
                Assert.IsLessThan(1.3, Math.Abs(along.Slope));
                var (sum, variance, varianceAcross, covariance) = (0.0, 0.0, 0.0, 0.0);
                foreach (var tap in slanted.AsSpan(0, BlurFormula.GetSlantedTaps(along, slanted)))
                {
                    var shareAlong = tap.Along - MathF.Floor(tap.Along);
                    var share = tap.Across - MathF.Floor(tap.Across);
                    Assert.AreEqual(0, tap.Along * 256 % 1);
                    Assert.AreEqual(0, tap.Across * 256 % 1); // The place is one that a GPU knows
                    sum += 2 * tap.Weight;
                    variance += 2 * tap.Weight * (tap.Along * tap.Along + shareAlong * (1 - shareAlong));
                    covariance += 2 * tap.Weight * tap.Along * tap.Across;
                    varianceAcross += 2 * tap.Weight * (tap.Across * tap.Across + share * (1 - share));
                }
                Assert.AreEqual(1, sum, 1e-6);
                Assert.IsInRange(0, BlurFormula.MaxTaps, across.Variance > 0 ? BlurFormula.GetTaps(across.Variance, straight) : 0);

                // All together, in the pixels of the smallest copy. If the ellipse is too thin there, it gets a little wider.
                var message = string.Create(CultureInfo.InvariantCulture, $"{ellipse.X}, {ellipse.Y}, {ellipse.Correlation}, first {first}");
                var (x, y) = (BlurFormula.GetRest(ellipse.X * ellipse.X, halvingsX, first), BlurFormula.GetRest(ellipse.Y * ellipse.Y, halvingsY, first));
                Assert.AreEqual(isRow ? x : y, variance, 0.003 * (1 + variance), message);
                Assert.AreEqual(Math.ScaleB(ellipse.Correlation * ellipse.X * ellipse.Y, -halvingsX - halvingsY), covariance, 0.004 * (1 + variance), message);
                Assert.AreEqual(isRow ? y : x, varianceAcross + across.Variance, across.Variance > 0 ? 0.004 * (1 + variance) : 0.6, message);
                Assert.IsTrue(across.Variance > 0 || Math.Min(halvingsX, halvingsY) == 0, message);
            }
        }
        Assert.IsGreaterThan(4000, count);
    }

    [TestMethod]
    public void SlantedReach_IncludesBothBilinearReadsAndTheShaderOffset()
    {
        Span<(float Along, float Across, float Weight)> taps = stackalloc (float, float, float)[BlurFormula.MaxSlantedTaps];
        // Near the threshold for another halving at the largest correlation, the smallest copy needs the most taps.
        foreach (var deviation in new[] { 0.011, 2.236, 2.237, 10.08, 10.21 * (1 << 16), double.MaxValue, double.NaN, double.PositiveInfinity })
        {
            foreach (var correlation in new[] { double.NegativeInfinity, -0.5, 0.5, double.PositiveInfinity })
            {
                var ellipse = new BlurEllipse(deviation, deviation, correlation);
                var (x, y) = BlurFormula.GetHalvings(ellipse);
                foreach (var first in new[] { 0, x })
                {
                    var (pass, _) = BlurFormula.GetPasses(ellipse, x, y, first);
                    var reach = pass.GetReach(isRow: true);
                    Assert.AreEqual(new Size32(reach.Height, reach.Width), pass.GetReach(isRow: false));
                    var count = BlurFormula.GetSlantedTaps(pass, taps);
                    Assert.IsInRange(1, BlurFormula.MaxSlantedTaps, count);
                    foreach (var (along, across, weight) in taps[..count])
                    {
                        Assert.IsTrue(float.IsFinite(weight) && weight >= 0);
                        Assert.IsTrue(Math.Ceiling(Math.Abs(along) + AddedPlace) <= reach.Width);
                        Assert.IsTrue(Math.Ceiling(Math.Abs(across) + AddedPlace) <= reach.Height);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void LongSlantedBlurs_PairOnlyWithEnoughRoomAcross()
    {
        Span<(float Along, float Across, float Weight)> taps = stackalloc (float, float, float)[BlurFormula.MaxSlantedTaps];
        // Same variance along the row. The wider ellipse can use a single read for every two pixels, the thin one cannot.
        var (wide, _) = BlurFormula.GetPasses(new BlurEllipse(10.08, 10.08, 0.95), 0, 0, 0);
        var (thin, _) = BlurFormula.GetPasses(new BlurEllipse(10.08, 4, 0.95), 0, 0, 0);
        Assert.AreEqual(19, BlurFormula.GetSlantedTaps(wide, taps));
        Assert.AreEqual(38, BlurFormula.GetSlantedTaps(thin, taps));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnboundedDeviationsAndVariances_HaveLimits(bool isFast)
    {
        var ellipse = new BlurEllipse(double.NegativeInfinity, -double.MaxValue, 0.95);
        Assert.AreEqual(0, ellipse.X);
        Assert.AreEqual(0, ellipse.Y);
        Assert.AreEqual(0, BlurFormula.GetReach(double.NegativeInfinity, isFast));
        Assert.AreEqual(0, BlurFormula.GetReach(double.Epsilon, isFast));
        var largest = BlurFormula.GetReach(BlurFormula.MaxDeviation, isFast);
        Assert.AreEqual(largest, BlurFormula.GetReach(double.PositiveInfinity, isFast));
        Assert.AreEqual(largest, BlurFormula.GetReach(double.NaN, isFast));
        Assert.AreEqual(BlurFormula.GetHalvings(BlurFormula.MaxDeviation * BlurFormula.MaxDeviation, isFast), BlurFormula.GetHalvings(double.PositiveInfinity, isFast));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnyEllipse_HasPlaceForItsTaps(bool isFast)
    {
        // One that is as thin as a line, or nearly along the pixels, is drawn as one along the pixels. This has fewer taps, so it needs more halvings.
        Span<(float Along, float Across, float Weight)> slanted = stackalloc (float, float, float)[BlurFormula.MaxSlantedTaps];
        Span<(float Offset, float Weight)> straight = stackalloc (float, float)[BlurFormula.MaxTaps];
        var (random, slantedCount, straightCount) = (new RandomNumbers(12), 0, 0);
        for (var i = 0; i < 20_000; i++)
        {
            var correlation = i % 2 == 0 ? random.Next(-1.1, 1.1) : Math.Exp(random.Next(-40, 0));
            var ellipse = new BlurEllipse(Math.Exp(random.Next(-12, 12)), Math.Exp(random.Next(-12, 12)), correlation);
            var (halvingsX, halvingsY) = BlurFormula.GetHalvings(ellipse, isFast);
            for (var first = 0; first <= Math.Max(halvingsX, halvingsY); first++)
            {
                var (rows, columns) = BlurFormula.GetPasses(ellipse, halvingsX, halvingsY, first, isFast);
                var message = string.Create(CultureInfo.InvariantCulture, $"{ellipse.X}, {ellipse.Y}, {ellipse.Correlation}, first {first}");
                Assert.AreEqual(ellipse.Correlation != 0, rows.Slope != 0 || columns.Slope != 0, message);
                foreach (var pass in new[] { rows, columns })
                {
                    var tapCount = pass.Slope == 0
                        ? BlurFormula.GetTaps(pass.Variance, straight)
                        : BlurFormula.GetSlantedTaps(pass, slanted);
                    Assert.IsInRange(0, pass.Slope == 0 ? BlurFormula.MaxTaps : BlurFormula.MaxSlantedTaps, tapCount, message);
                    Assert.IsLessThan(1.3, Math.Abs(pass.Slope), message);
                }
            }
            (slantedCount, straightCount) = ellipse.Correlation != 0 ? (slantedCount + 1, straightCount) : (slantedCount, straightCount + 1);
        }
        Assert.IsGreaterThan(1000, slantedCount);
        Assert.IsGreaterThan(1000, straightCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnyPicture_IsCloseToTheExactBlur(bool isColumn)
    {
        // What each pixel of the picture gives to one pixel of the result. The worst picture has light where this is too much, and none elsewhere.
        var worst = (Any: 0.0, Edge: 0.0);
        for (var deviation = 1.0; deviation < 40; deviation *= 1.09)
        {
            for (var x = 700; x < 700 + (deviation < 6 ? 8 : 3); x++)
            {
                var reach = (int)(deviation * 6) + 8;
                var (tooMuch, tooLittle, edge) = (0.0, 0.0, 0.0);
                for (var i = x - reach; i <= x + reach; i++)
                {
                    var pixel = i;
                    var error = Blur(place => place == pixel ? 1 : 0, x - reach, x + reach + 1, x, x + 1, deviation, isColumn)[0] - GetWeight(i - x, deviation);
                    (tooMuch, tooLittle, edge) = (tooMuch + Math.Max(error, 0), tooLittle + Math.Max(-error, 0), edge + error);
                    worst.Edge = Math.Max(worst.Edge, Math.Abs(edge));
                }
                worst.Any = Math.Max(worst.Any, Math.Max(tooMuch, tooLittle));
            }
        }
        var message = string.Create(CultureInfo.InvariantCulture, $"{worst.Any / Step:F3} steps for any picture, {worst.Edge / Step:F3} beside an edge");
        Assert.IsLessThan(Step, worst.Any, message);
        Assert.IsLessThan(0.2 * Step, worst.Edge, message);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void EachPixel_HasAllThatItNeeds(bool isColumn, bool hasAllBits)
    {
        // Parts of a blur are the same as the whole one: no step leaves out something that a later one reads.
        var random = new RandomNumbers(3);
        for (var i = 0; i < 200; i++)
        {
            var deviation = Math.Exp(random.Next(Math.Log(0.1), Math.Log(60)));
            var first = random.NextInt(1500) - 200;
            var end = first + 1 + random.NextInt(300);
            var light = Enumerable.Range(0, end - first).Select(_ => random.NextInt(2) * 1.0).ToArray();
            var all = Blur(place => light[place - first], first, end, first - 400, end + 400, deviation, isColumn, hasAllBits: hasAllBits);
            var firstVisible = Math.Clamp(first - 100 + random.NextInt(end - first + 200), 0, 1800);
            var endVisible = firstVisible + 1 + random.NextInt(100);
            var part = Blur(place => light[place - first], first, end, firstVisible, endVisible, deviation, isColumn, hasAllBits: hasAllBits);
            for (var j = 0; j < part.Length; j++)
            {
                Assert.AreEqual(firstVisible + j < first - 400 || firstVisible + j >= end + 400 ? 0 : all[firstVisible + j - first + 400], part[j], 1e-12, $"Blur {deviation}, pixel {j}");
            }

            // The light only moves, and its sum stays.
            Assert.AreEqual(light.Sum(), all.Sum(), 0.002 * light.Sum() + 1e-9);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABackdrop_RepeatsThePixelsAtTheEdge(bool isColumn)
    {
        // The same as the blur of a picture that goes on with these pixels, although no step has more than two or three of them.
        var random = new RandomNumbers(4);
        for (var i = 0; i < 300; i++)
        {
            var deviation = i % 10 == 0 ? 0 : Math.Exp(random.Next(Math.Log(0.1), Math.Log(60)));
            var first = random.NextInt(500);
            var end = first + 1 + random.NextInt(i % 3 == 0 ? 10 : 300);
            var light = Enumerable.Range(0, end - first).Select(_ => random.NextInt(2) * 1.0).ToArray();
            var firstVisible = first + random.NextInt(end - first);
            var endVisible = firstVisible + 1 + random.NextInt(end - firstVisible);
            var expected = Blur(place => light[Math.Clamp(place, first, end - 1) - first], first - 500, end + 500, firstVisible, endVisible, deviation, isColumn);
            var actual = Blur(place => light[place - first], first, end, firstVisible, endVisible, deviation, isColumn, isBackdrop: true);
            for (var j = 0; j < actual.Length; j++)
            {
                Assert.AreEqual(expected[j], actual[j], 1e-9, $"Blur {deviation}, pixel {firstVisible + j} of {first} to {end}");
            }

            // With all bits, a place is not the exact one, but a part is still the same as the whole one.
            var all = Blur(place => light[place - first], first, end, first, end, deviation, isColumn, isBackdrop: true, hasAllBits: true);
            var part = Blur(place => light[place - first], first, end, firstVisible, endVisible, deviation, isColumn, isBackdrop: true, hasAllBits: true);
            for (var j = 0; j < part.Length; j++)
            {
                Assert.AreEqual(all[firstVisible + j - first], part[j], 1e-12, $"With all bits: blur {deviation}, pixel {firstVisible + j} of {first} to {end}");
            }
        }
    }

    [TestMethod]
    public void ASmallPartOfAHugeBlur_IsExact()
    {
        // The content has more pixels than its texture may have, so it is drawn smaller.
        for (var deviation = 700.0; deviation < 200_000; deviation *= 1.7)
        {
            foreach (var (first, end) in new[] { (0, 50), (-1 << 24, 40), (-3000, 1 << 24), (100, 4000), (-1 << 24, 1 << 24) })
            {
                var pixels = Blur((from, to) => Math.Max(0, Math.Min(to, end) - Math.Max(from, first)) / (to - from), first, end, 0, 64, deviation, isColumn: false);
                for (var i = 0; i < pixels.Length; i += 9)
                {
                    var expected = GetNormal((end - i - 0.5) / deviation) - GetNormal((first - i - 0.5) / deviation);
                    Assert.AreEqual(expected, pixels[i], 0.25 * Step, string.Create(CultureInfo.InvariantCulture, $"Deviation {deviation}, light from {first} to {end}, pixel {i}"));
                }
            }
        }
    }

    [TestMethod]
    public void AnyNumbers_GiveStepsWithALimit()
    {
        var random = new RandomNumbers(5);
        var steps = new UnsafeList<FilterStep>();
        for (var i = 0; i < 20_000; i++)
        {
            var target = new Size32(1 + random.NextInt(i % 10 == 0 ? 16384 : 300), 1 + random.NextInt(i % 10 == 0 ? 16384 : 300));
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var visible = new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            var content = RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()));
            var ellipse = new BlurEllipse(Math.Abs(random.NextAny()), Math.Abs(random.NextAny()), i % 3 == 0 ? random.NextAny() : random.Next(-1, 1));
            steps.Clear();
            steps.Add(default);
            BlurPlan.AddStepsOfBackdrop(visible, ellipse, new(0, 0, target.Width, target.Height), ref steps);
            Assert.IsInRange(3, 30, steps.Count);
            for (var j = 1; j < steps.Count; j++)
            {
                ref readonly var step = ref steps.UnsafeGetRefAt(j);
                var extra = step.Kind == FilterStepKind.BlurRows && ellipse.Correlation != 0 ? step.Reach : default;
                Assert.IsTrue(step is { Pixels.IsEmpty: false, RepeatsEdge: true } && step.Pixels.Width <= Math.Max(target.Width, 10) + 2 * extra.Width
                    && step.Pixels.Height <= Math.Max(target.Height, 10) + 2 * extra.Height, $"{step.Pixels} for {target}");
                Assert.AreEqual(j == steps.Count - 1, step.Kind == FilterStepKind.Content);
            }

            steps.Clear();
            steps.Add(default);
            var limits = new FilterLimits(target, Math.Max(2L * target.Width * target.Height, 1 << 20), 16384);
            var isVisible = BlurPlan.TryAddSteps(content, default, Matrix3x2F64.Identity, i % 2 == 0 ? PictureEffects.HasBackdrop : PictureEffects.None, visible, ellipse, limits, ref steps);
            Assert.AreEqual(isVisible, steps.Count > 1);
            Assert.IsLessThan(30, steps.Count);
            for (var j = 1; j < steps.Count; j++)
            {
                ref readonly var step = ref steps.UnsafeGetRefAt(j);
                Assert.IsTrue(step is { Pixels.IsEmpty: false, Pixels.Width: <= 16382, Pixels.Height: <= 16382 }, $"{step.Pixels} for {target}");
                Assert.AreEqual(j == steps.Count - 1, step.Kind == FilterStepKind.Content);
                if (step.Kind == FilterStepKind.Content)
                {
                    Assert.IsLessThanOrEqualTo(limits.MaxPixels, (long)step.Pixels.Width * step.Pixels.Height);
                }
            }
        }
    }

    [TestMethod]
    public void Steps_DoNotDependOnWhatIsVisible()
    {
        // A part of a frame has the same colors as the whole one.
        var random = new RandomNumbers(6);
        var (steps, part, count) = (new UnsafeList<FilterStep>(), new UnsafeList<FilterStep>(), 0);
        for (var i = 0; i < 5000; i++)
        {
            var target = new Size32(200 + random.NextInt(2000), 200 + random.NextInt(2000));
            var limits = new FilterLimits(target, 2L * target.Width * target.Height, 16384);
            var ellipse = new BlurEllipse(Math.Exp(random.Next(0, 8)), Math.Exp(random.Next(0, 8)), i % 3 == 0 ? random.Next(-1, 1) : 0);
            var content = RectF64.FromPoints(new(random.Next(-9000, 0), random.Next(-9000, 0)), new(random.Next(200, 9000), random.Next(200, 9000)));
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var visible = new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            steps.Clear();
            part.Clear();
            Assert.IsTrue(BlurPlan.TryAddSteps(content, default, Matrix3x2F64.Identity, PictureEffects.None, new(0, 0, target.Width, target.Height), ellipse, limits, ref steps));
            if (!BlurPlan.TryAddSteps(content, default, Matrix3x2F64.Identity, PictureEffects.None, visible, ellipse, limits, ref part))
            {
                continue; // Nothing of the content reaches this part
            }
            count++;
            Assert.AreEqual(steps.Count, part.Count);
            for (var j = 0; j < steps.Count; j++)
            {
                var (expected, actual) = (steps[j], part[j]);
                Assert.AreEqual((expected.Kind, expected.HalvingsX, expected.HalvingsY, expected.Blur), (actual.Kind, actual.HalvingsX, actual.HalvingsY, actual.Blur));
            }
        }
        Assert.IsGreaterThan(4000, count);
    }

    /// <summary>A turned clip also gives a color to pixels beside it. The ones of a smaller content are larger, and so is the room for them.</summary>
    [TestMethod]
    public void TheRoomForClips_IsInPixelsOfTheContent()
    {
        var (steps, random, count) = (new UnsafeList<FilterStep>(), new RandomNumbers(11), 0);
        for (var i = 0; i < 2000; i++)
        {
            var bounds = RectF64.FromPoints(new(random.Next(-3000, 0), random.Next(-3000, 0)), new(random.Next(10, 3000), random.Next(10, 3000)));
            var matrix = Matrix3x2F64.CreateRotation(random.Next(-3, 3)) * Matrix3x2F64.CreateScale(random.Next(0.3, 3), random.Next(0.3, 3));
            steps.Clear();
            Assert.IsTrue(BlurPlan.TryAddSteps(bounds, ClipReach.OfClip, matrix, PictureEffects.None, new(-20_000, -20_000, 20_000, 20_000),
                new(Math.Exp(random.Next(2, 8)), Math.Exp(random.Next(2, 8)), 0), new(new Size32(300, 300), 1 << 14, 1 << 16), ref steps));
            var content = steps[steps.Count - 1];
            count += content.HalvingsX > 1 && content.HalvingsY > 1 ? 1 : 0;
            var toContent = matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -content.HalvingsX), Math.ScaleB(1, -content.HalvingsY));
            Assert.AreEqual(ClipReach.OfClip.GetPixels(bounds, toContent).RoundOut(), content.Pixels, $"{i}: {content.HalvingsX}, {content.HalvingsY}");
        }
        Assert.IsGreaterThan(500, count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Reach_IsNotLessThanWhatABlurReads(bool isColumn)
    {
        var steps = new UnsafeList<FilterStep>();
        for (var deviation = 0.005; deviation < 3000; deviation *= 1.07)
        {
            var (reach, farthest) = (BlurFormula.GetReach(deviation), 0);
            for (var x = 0; x < Math.Min(4 * deviation, 1100) + 2; x++)
            {
                steps.Clear();
                var visible = isColumn ? new Rect32(5, x, 6, x + 1) : new Rect32(x, 5, x + 1, 6);
                BlurPlan.AddStepsOfBackdrop(visible, isColumn ? new(0, deviation) : new(deviation, 0), new(-100_000, -100_000, 100_000, 100_000), ref steps);
                var pixels = steps[steps.Count - 1].Pixels;
                Assert.AreEqual(1, isColumn ? pixels.Width : pixels.Height);
                farthest = Math.Max(farthest, isColumn ? Math.Max(x - pixels.Top, pixels.Bottom - 1 - x) : Math.Max(x - pixels.Left, pixels.Right - 1 - x));
            }

            // It holds for each way to draw the content, so it can be two pixels of the smallest copy larger. A large blur has more places than this looks at.
            Assert.IsLessThanOrEqualTo(reach, farthest);
            var most = farthest + (2 << BlurFormula.GetHalvings(deviation * deviation)) + (deviation < 700 ? 0 : reach * 0.01);
            Assert.IsLessThanOrEqualTo(most, reach, string.Create(CultureInfo.InvariantCulture, $"Deviation {deviation}"));

            // Also if the content is drawn smaller.
            steps.Clear();
            var view = new Rect32(300, 300, 301, 301);
            if (BlurPlan.TryAddSteps(new(-1e6, -1e6, 1e6, 1e6), default, Matrix3x2F64.Identity, PictureEffects.None, view, new(deviation, deviation), new(new Size32(600, 600), 1 << 14, 4096), ref steps))
            {
                var content = steps[steps.Count - 1];
                Assert.IsLessThanOrEqualTo(reach, 300 - (content.Pixels.Left << content.HalvingsX));
                Assert.IsLessThanOrEqualTo(reach, (content.Pixels.Right << content.HalvingsX) - 301);
            }
        }

        Assert.AreEqual(0, BlurFormula.GetReach(0));
        Assert.AreEqual(BlurFormula.GetReach(BlurFormula.MaxDeviation), BlurFormula.GetReach(double.PositiveInfinity));
        Assert.AreEqual(BlurFormula.GetReach(BlurFormula.MaxDeviation), BlurFormula.GetReach(double.NaN));

        // With a matrix, and without a blur.
        var filter = new PictureLayerFilter(10, 0, null);
        Assert.AreEqual(new Size32(BlurFormula.GetReach(20), BlurFormula.GetReach(5)), filter.GetReach(Matrix3x2F64.CreateScale(2, 0.5)));
        Assert.AreEqual(new Size32(BlurFormula.GetReach(20, isFast: true), BlurFormula.GetReach(5, isFast: true)), filter.GetReach(Matrix3x2F64.CreateScale(2, 0.5), BlurQuality.Fast));
        Assert.AreEqual(default, new PictureLayerFilter(0, 1, Colors.Red).GetReach(Matrix3x2F64.CreateScale(double.NaN)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FastBlurReach_IsNotLessThanWhatABlurReads(bool isColumn)
    {
        var steps = new UnsafeList<FilterStep>();
        for (var deviation = 0.005; deviation < 3000; deviation *= 1.15)
        {
            var (reach, farthest) = (BlurFormula.GetReach(deviation, isFast: true), 0);
            for (var x = 0; x < 32; x++)
            {
                steps.Clear();
                var visible = isColumn ? new Rect32(5, x, 6, x + 1) : new Rect32(x, 5, x + 1, 6);
                BlurPlan.AddStepsOfBackdrop(visible, isColumn ? new(0, deviation) : new(deviation, 0), new(-100_000, -100_000, 100_000, 100_000), ref steps, isFast: true);
                var pixels = steps[steps.Count - 1].Pixels;
                Assert.AreEqual(1, isColumn ? pixels.Width : pixels.Height);
                farthest = Math.Max(farthest, isColumn ? Math.Max(x - pixels.Top, pixels.Bottom - 1 - x) : Math.Max(x - pixels.Left, pixels.Right - 1 - x));
            }
            Assert.IsLessThanOrEqualTo(reach, farthest, string.Create(CultureInfo.InvariantCulture, $"Deviation {deviation}"));
            var most = farthest + (2 << BlurFormula.GetHalvings(deviation * deviation, isFast: true)) + (deviation < 700 ? 0 : reach * 0.01);
            Assert.IsLessThanOrEqualTo(most, reach, string.Create(CultureInfo.InvariantCulture, $"Deviation {deviation}"));

            steps.Clear();
            var view = new Rect32(300, 300, 301, 301);
            if (BlurPlan.TryAddSteps(new(-1e6, -1e6, 1e6, 1e6), default, Matrix3x2F64.Identity, PictureEffects.None, view, new(deviation, deviation), new(new Size32(600, 600), 1 << 14, 4096), ref steps, isFast: true))
            {
                var content = steps[steps.Count - 1];
                Assert.IsLessThanOrEqualTo(reach, 300 - (content.Pixels.Left << content.HalvingsX));
                Assert.IsLessThanOrEqualTo(reach, (content.Pixels.Right << content.HalvingsX) - 301);
            }
        }

        // Ellipses in fast mode too.
        var random = new RandomNumbers(17);
        for (var i = 0; i < 2000; i++)
        {
            var ellipse = new BlurEllipse(Math.Exp(random.Next(-2, 6)), Math.Exp(random.Next(-2, 6)), random.Next(-1, 1));
            var reach = BlurFormula.GetReach(ellipse, isFast: true);
            var visible = Rect32.FromSize(random.NextInt(2000), random.NextInt(2000), 1, 1);
            steps.Clear();
            BlurPlan.AddStepsOfBackdrop(visible, ellipse, new(-100_000, -100_000, 100_000, 100_000), ref steps, isFast: true);
            Check(steps[steps.Count - 1]);
            steps.Clear();
            if (BlurPlan.TryAddSteps(new(-1e6, -1e6, 1e6, 1e6), default, Matrix3x2F64.Identity, PictureEffects.None, visible, ellipse, new(new Size32(600, 600), 1 << 14, 4096), ref steps, isFast: true))
            {
                Check(steps[steps.Count - 1]);
            }

            void Check(in FilterStep content)
            {
                var pixels = new Rect32(content.Pixels.Left << content.HalvingsX, content.Pixels.Top << content.HalvingsY, content.Pixels.Right << content.HalvingsX, content.Pixels.Bottom << content.HalvingsY);
                var message = string.Create(CultureInfo.InvariantCulture, $"Fast {ellipse.X}, {ellipse.Y}, {ellipse.Correlation}: {pixels} for {visible}, reach {reach}");
                Assert.IsTrue(visible.Left - pixels.Left <= reach.Width && pixels.Right - visible.Right <= reach.Width, message);
                Assert.IsTrue(visible.Top - pixels.Top <= reach.Height && pixels.Bottom - visible.Bottom <= reach.Height, message);
            }
        }
    }

    [TestMethod]
    public void ReachOfAnEllipse_IsNotLessThanWhatABlurReads()
    {
        var (steps, random) = (new UnsafeList<FilterStep>(), new RandomNumbers(9));
        for (var i = 0; i < 5000; i++)
        {
            var ellipse = new BlurEllipse(Math.Exp(random.Next(-2, 6)), Math.Exp(random.Next(-2, 6)), random.Next(-1, 1));
            var reach = BlurFormula.GetReach(ellipse);
            var visible = Rect32.FromSize(random.NextInt(2000), random.NextInt(2000), 1, 1);
            steps.Clear();
            BlurPlan.AddStepsOfBackdrop(visible, ellipse, new(-100_000, -100_000, 100_000, 100_000), ref steps);
            Check(steps[steps.Count - 1]);

            // Also if the content is drawn smaller.
            steps.Clear();
            if (BlurPlan.TryAddSteps(new(-1e6, -1e6, 1e6, 1e6), default, Matrix3x2F64.Identity, PictureEffects.None, visible, ellipse, new(new Size32(600, 600), 1 << 14, 4096), ref steps))
            {
                Check(steps[steps.Count - 1]);
            }

            // A corner of the picture that is read can be farther away than the ellipse, but not much.
            Assert.IsLessThan(2 * BlurFormula.GetReach(ellipse.X) + 8, reach.Width);
            Assert.IsLessThan(2 * BlurFormula.GetReach(ellipse.Y) + 8, reach.Height);

            void Check(in FilterStep content)
            {
                var pixels = new Rect32(content.Pixels.Left << content.HalvingsX, content.Pixels.Top << content.HalvingsY, content.Pixels.Right << content.HalvingsX, content.Pixels.Bottom << content.HalvingsY);
                var message = string.Create(CultureInfo.InvariantCulture, $"{ellipse.X}, {ellipse.Y}, {ellipse.Correlation}: {pixels} for {visible}, reach {reach}");
                Assert.IsTrue(visible.Left - pixels.Left <= reach.Width && pixels.Right - visible.Right <= reach.Width, message);
                Assert.IsTrue(visible.Top - pixels.Top <= reach.Height && pixels.Bottom - visible.Bottom <= reach.Height, message);
            }
        }
    }

    private static double[] Blur(Func<int, double> light, int first, int end, int firstVisible, int endVisible, double deviation, bool isColumn, bool isBackdrop = false, bool hasAllBits = false)
        => Blur((from, to) =>
        {
            var sum = 0.0;
            for (var i = (int)from; i < (int)to; i++)
            {
                sum += i >= first && i < end ? light(i) : 0;
            }
            return sum / (to - from);
        }, first, end, firstVisible, endVisible, deviation, isColumn, isBackdrop, hasAllBits);

    // Does what the shader does. The light of a pixel of the content is the average of a part of the picture.
    private static double[] Blur(Func<double, double, double> light, int first, int end, int firstVisible, int endVisible, double deviation, bool isColumn, bool isBackdrop = false, bool hasAllBits = false)
    {
        var steps = new UnsafeList<FilterStep>();
        var result = new double[endVisible - firstVisible];
        var content = isColumn ? new Rect32(0, first, 1, end) : new Rect32(first, 0, end, 1);
        var visible = isColumn ? new Rect32(0, firstVisible, 1, endVisible) : new Rect32(firstVisible, 0, endVisible, 1);
        var ellipse = isColumn ? new BlurEllipse(0, deviation) : new BlurEllipse(deviation, 0);
        if (isBackdrop)
        {
            BlurPlan.AddStepsOfBackdrop(visible, ellipse, content, ref steps);
        }
        else if (!BlurPlan.TryAddSteps(content, default, Matrix3x2F64.Identity, PictureEffects.None, visible, ellipse, s_limits, ref steps))
        {
            return result;
        }
        var taps = new (float Offset, float Weight)[BlurFormula.MaxTaps];
        double[] pixels = [];
        var (firstPixel, halvings) = (0, 0);
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var step = steps[i];
            var (from, to) = isColumn ? (step.Pixels.Top, step.Pixels.Bottom) : (step.Pixels.Left, step.Pixels.Right);
            var next = new double[to - from];
            var nextHalvings = isColumn ? step.HalvingsY : step.HalvingsX;
            Assert.AreEqual(0, isColumn ? step.HalvingsX : step.HalvingsY);
            for (var x = from; x < to; x++)
            {
                next[x - from] = step.Kind switch
                {
                    FilterStepKind.Content => light(Math.ScaleB(x, nextHalvings), Math.ScaleB(x + 1, nextHalvings)),
                    FilterStepKind.Copy => ReadPixel(x),
                    FilterStepKind.Halve => (Read(2 * x + 0.25) + Read(2 * x + 1.75)) / 2,
                    _ => Sum(x + 0.5, step.Blur.Variance),
                };
            }
            (pixels, firstPixel, halvings) = (next, from, nextHalvings);
        }
        for (var x = firstVisible; x < endVisible; x++)
        {
            var place = Math.ScaleB(x + 0.5, -halvings);
            if (halvings == 0)
            {
                result[x - firstVisible] = ReadPixel(x);
                continue;
            }
            var pixel = Math.Floor(place - 0.5);
            var share = place - 0.5 - pixel;
            var (firstWeight, lastWeight) = (Cube(1 - share) / 6, Cube(share) / 6);
            var high = (4 - 6 * (1 - share) * (1 - share) + 3 * Cube(1 - share)) / 6 + lastWeight;
            result[x - firstVisible] = (1 - high) * Read(pixel + 0.5 - RoundPlace(firstWeight / (1 - high))) + high * Read(pixel + 1.5 + RoundPlace(lastWeight / high));
        }
        return result;

        double Sum(double place, double variance)
        {
            var sum = 0.0;
            foreach (var (offset, weight) in taps.AsSpan(0, BlurFormula.GetTaps(variance, taps)))
            {
                sum += weight * (Read(place - offset) + Read(place + offset));
            }
            return sum;
        }

        // As the GPU reads between two pixels. Around them is a transparent one, or none.
        double Read(double place)
        {
            var border = isBackdrop ? 0.5 : -0.5;
            place = Math.Clamp(place - firstPixel + AddedPlace, border, pixels.Length - border);
            place = (hasAllBits ? place : RoundPlace(place)) - 0.5;
            var pixel = (int)Math.Floor(place);
            return Get(pixel) * (1 - (place - pixel)) + Get(pixel + 1) * (place - pixel);
        }

        double ReadPixel(int pixel) => Get(isBackdrop ? Math.Clamp(pixel - firstPixel, 0, pixels.Length - 1) : pixel - firstPixel);

        double Get(int pixel) => (uint)pixel < (uint)pixels.Length ? pixels[pixel] : 0;

        static double RoundPlace(double place) => Math.Floor(place * 256 + 0.5) / 256;
    }

    private static double Cube(double value) => value * value * value;

    private static double GetWeight(int distance, double deviation)
    {
        var sum = 0.0;
        for (var i = -(int)(9 * deviation); i <= 9 * deviation; i++)
        {
            sum += Math.Exp(-0.5 * i * i / (deviation * deviation));
        }
        return Math.Exp(-0.5 * distance * distance / (deviation * deviation)) / sum;
    }

    // The share of a normal distribution below a value, by Simpson's rule.
    private static double GetNormal(double value)
    {
        const int steps = 400;
        var end = Math.Clamp(value, -9, 9);
        var sum = 0.0;
        for (var i = 0; i <= steps; i++)
        {
            var x = end * i / steps;
            sum += (i is 0 or steps ? 1 : i % 2 == 0 ? 2 : 4) * Math.Exp(-0.5 * x * x);
        }
        return 0.5 + sum * end / steps / 3 / Math.Sqrt(Math.Tau);
    }
}
