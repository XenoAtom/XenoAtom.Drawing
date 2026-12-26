// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests which passes a graph of filter steps has, and which pixels each one draws.</summary>
[TestClass]
public sealed class FilterPlanTests
{
    private static readonly Rect32 s_view = new(0, 0, 600, 400);
    private static readonly RectF64 s_content = new(100, 100, 300, 200);
    private static readonly ColorMatrix s_fill = new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f));
    private static readonly FilterLimits s_limits = new(new(600, 400), FilterPlan.MinMaxPixels, FilterPlan.MinMaxLength);

    /// <summary>The content is always drawn once, and steps that only change colors are together in one pass.</summary>
    [TestMethod]
    public void Steps_HaveFewPasses()
    {
        var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { Space = BlendSpace.EncodedSrgb };
        var blur = new BlurFilter(4) { Input = gray };
        var shadow = new DropShadowFilter(new(5, 5), 4, Colors.Black);
        LayerFilter chain = gray;
        for (var i = 0; i < 6; i++)
        {
            chain = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.9)) { Input = chain, Space = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
        }
        Check("Content", new BlurFilter(0));
        Check("Content, Points", gray);
        Check("Content, Points", chain);
        Check("Content, BlurRows", new BlurFilter(new SizeF64(4, 0)));
        Check("Content, BlurRows, BlurColumns", new BlurFilter(4));
        Check("Content, Points, BlurRows, BlurColumns", blur);
        Check("Content, Points, BlurRows, BlurColumns, Points", new ColorMatrixFilter(ColorMatrix.CreateSepia(1)) { Input = blur });
        Check("Content, Halve, Halve, BlurRows, BlurColumns", new BlurFilter(20));
        Check("Content, BlurRows, BlurColumns, Points", shadow); // The picture and its shadow
        Check("Content, Points", new DropShadowFilter(new(5, 5), 0, Colors.Black));
        Check("Content, BlurRows, BlurColumns, Points", new ColorMatrixFilter(ColorMatrix.CreateSepia(1)) { Input = shadow });
        Check("Content, BlurRows, BlurColumns, Points, BlurRows, BlurColumns, Points", new DropShadowFilter(new(9, 9), 4, Colors.Red) { Input = shadow });
        Check("Content", new DropShadowFilter(new(5, 5), 4, Colors.Transparent));

        static void Check(string expected, LayerFilter filter)
        {
            var plan = new FilterPlan();
            Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual(expected, GetKinds(plan));
        }
    }

    [TestMethod]
    public void ALongChain_HasProgramsWithALimit()
    {
        var filter = LayerFilter.Source;
        for (var i = 0; i < LayerFilter.MaxSteps; i++)
        {
            filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.99)) { Input = filter, Space = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
        }
        var plan = new FilterPlan();
        Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsInRange(2 * LayerFilter.MaxSteps / 32, 2 * LayerFilter.MaxSteps / 32 + 4, plan.Passes.Length);
        foreach (ref readonly var pass in plan.Passes)
        {
            Assert.IsLessThanOrEqualTo(32 * 5, pass.ItemCount);
        }
    }

    [TestMethod]
    public void OnlyPixelsThatAreSeen_AreDrawn()
    {
        // The content moves by whole pixels to its shadow. What is visible needs a rectangle around the pixels of both.
        var plan = new FilterPlan();
        var shadow = new DropShadowFilter(new(300, 0), 0, Colors.Black);
        Assert.IsTrue(TryBuild(plan, shadow, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((new Rect32(100, 100, 300, 200), new Rect32(100, 100, 600, 200)), (plan.FirstStep.Pixels, plan.LastStep.Pixels));
        Assert.IsTrue(TryBuild(plan, shadow, s_content, new(450, 120, 460, 130), Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((new Rect32(150, 120, 300, 130), new Rect32(450, 120, 460, 130)), (plan.FirstStep.Pixels, plan.LastStep.Pixels));
        Assert.IsTrue(TryBuild(plan, shadow, s_content, new(150, 120, 160, 130), Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((new Rect32(100, 120, 160, 130), new Rect32(150, 120, 160, 130)), (plan.FirstStep.Pixels, plan.LastStep.Pixels));

        // Nobody sees something between the picture and its shadow, or beside them.
        Assert.IsFalse(TryBuild(plan, shadow, s_content, new(320, 120, 360, 130), Matrix3x2F64.Identity, s_limits));
        Assert.IsFalse(TryBuild(plan, shadow, s_content, new(0, 0, 600, 90), Matrix3x2F64.Identity, s_limits));
        Assert.IsFalse(TryBuild(plan, shadow, default, s_view, Matrix3x2F64.Identity, s_limits));
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(40)]
    public void AShadowOfAFill_HasRoomForAllItsColumns(int blur)
    {
        var fill = new ColorMatrixFilter(new ColorMatrix(default, default, default, default, Vector4.UnitW));
        var shadow = new DropShadowFilter(new(-5000, 0), new SizeF64(0, blur), Colors.Black) { Input = fill };
        var plan = new FilterPlan();
        var view = new Rect32(0, 0, 100, 100);
        Assert.IsTrue(TryBuild(plan, shadow, view, view, Matrix3x2F64.Identity, s_limits));
        foreach (ref readonly var pass in plan.Passes)
        {
            if (pass.Step.Kind is FilterStepKind.Halve or FilterStepKind.BlurColumns)
            {
                var before = plan.Passes[pass.First.Pass].Step.Pixels;
                Assert.IsTrue(before.Left <= pass.Step.Pixels.Left && before.Right >= pass.Step.Pixels.Right, $"{before}, {pass.Step.Pixels}");
            }
        }
        Assert.IsGreaterThan(0, plan.Halvings);
    }

    [TestMethod]
    public void AShiftThatOverflows_HasFiniteCoordinates()
    {
        // Both products for the first coordinate overflow, but they cancel.
        var matrix = new Matrix3x2F64(8, 8, 8, -8, 0, 0);
        var shadow = new DropShadowFilter(new(1e308, -1e308), 0, Colors.Black);
        var plan = new FilterPlan();
        Assert.IsTrue(TryBuild(plan, shadow, s_content, s_view, matrix, s_limits));
        var shift = plan.Passes[plan.Result].Second;
        Assert.AreEqual(0, shift.ShiftX);
        Assert.IsTrue(double.IsFinite(shift.ShiftY) && shift.ShiftY > 0);
    }

    [TestMethod]
    public void AnyNumbers_GivePassesWithALimit()
    {
        var random = new RandomNumbers(7);
        var plan = new FilterPlan();
        var visibleCount = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var target = new Size32(1 + random.NextInt(i % 10 == 0 ? 16384 : 300), 1 + random.NextInt(i % 10 == 0 ? 16384 : 300));
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var visible = new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            var content = i % 2 == 0
                ? RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()))
                : RectF64.FromPoints(new(random.Next(-500, 500), random.Next(-500, 500)), new(random.Next(-500, 500), random.Next(-500, 500)));
            var matrix = i % 3 == 0 ? new(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), 0, 0)
                : new Matrix3x2F64(random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), 0, 0);
            var limits = new FilterLimits(target, Math.Max(2L * target.Width * target.Height, FilterPlan.MinMaxPixels), 16384);
            if (!TryBuild(plan, CreateFilter(i % 4 == 0), content, visible, matrix, limits, hasMargin: i % 5 == 0, isEncoded: i % 7 < 3))
            {
                continue;
            }
            visibleCount++;
            Assert.IsLessThan(10 * 25, plan.Passes.Length);
            for (var j = 0; j < plan.Passes.Length; j++)
            {
                ref readonly var pass = ref plan.Passes[j];
                var pixels = pass.Step.Pixels;
                Assert.IsTrue(pixels.IsEmpty || pixels is { Width: <= 16384, Height: <= 16384 }, $"{pixels} for {target}");
                Assert.AreEqual(j == 0, pass.Step.Kind == FilterStepKind.Content);
                Assert.IsTrue(pass.First.Pass < j && pass.Second.Pass < j && (j == 0 || pass.First.Pass >= 0));
                Assert.IsTrue(j == 0 || pixels.IsEmpty || plan.Passes[pass.First.Pass].LastReader >= j);
            }
            Assert.IsLessThanOrEqualTo(2 * limits.MaxPixels, (long)plan.FirstStep.Pixels.Width * plan.FirstStep.Pixels.Height);
        }
        Assert.IsGreaterThan(5000, visibleCount);

        LayerFilter CreateFilter(bool hasAnyNumbers)
        {
            if (!hasAnyNumbers)
            {
                return RandomFilters.Create(() => random.Next(0, 1), maxSteps: 6, maxBlur: 100, maxOffset: 200);
            }
            LayerFilter blur = new BlurFilter(new SizeF64(random.NextFinite(), random.NextFinite()));
            return new DropShadowFilter(new(random.NextFinite(), random.NextFinite()), new SizeF64(random.NextFinite(), random.NextFinite()), Colors.Red) { Input = blur };
        }
    }

    /// <summary>A part of a frame has the same colors as the whole one, and needs nothing beyond the reach of the graph.</summary>
    [TestMethod]
    public void Passes_DoNotDependOnWhatIsVisible()
    {
        var random = new RandomNumbers(8);
        var (whole, part, count) = (new FilterPlan(), new FilterPlan(), 0);
        for (var i = 0; i < 5000; i++)
        {
            var target = new Size32(200 + random.NextInt(2000), 200 + random.NextInt(2000));
            var limits = new FilterLimits(target, 2L * target.Width * target.Height, 16384);
            var content = RectF64.FromPoints(new(random.Next(-9000, 0), random.Next(-9000, 0)), new(random.Next(200, 9000), random.Next(200, 9000)));
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var visible = new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            var matrix = i % 3 == 0 ? Matrix3x2F64.CreateRotation(random.Next(-3, 3)) : Matrix3x2F64.CreateScale(random.Next(0.2, 3));
            var filter = RandomFilters.Create(() => random.Next(0, 1), maxSteps: 5, maxBlur: 300, maxOffset: 200);
            Assert.IsTrue(TryBuild(whole, filter, content, new(0, 0, target.Width, target.Height), matrix, limits));
            if (!TryBuild(part, filter, content, visible, matrix, limits))
            {
                continue;
            }
            count++;
            Assert.AreEqual((whole.Halvings, whole.Result, GetKinds(whole)), (part.Halvings, part.Result, GetKinds(part)));
            for (var j = 0; j < whole.Passes.Length; j++)
            {
                ref readonly var expected = ref whole.Passes[j];
                ref readonly var actual = ref part.Passes[j];
                Assert.AreEqual((expected.Step.HalvingsX, expected.Step.HalvingsY, expected.Step.Blur, expected.First, expected.Second), (actual.Step.HalvingsX, actual.Step.HalvingsY, actual.Step.Blur, actual.First, actual.Second));
            }

            var reach = FilterPlan.GetReach(filter.Graph, filter.Graph.Numbers, matrix, content.Size);
            var pixels = part.FirstStep.Pixels;
            var (firstX, firstY, endX, endY) = (Math.ScaleB(pixels.Left, part.Halvings), Math.ScaleB(pixels.Top, part.Halvings), Math.ScaleB(pixels.Right, part.Halvings), Math.ScaleB(pixels.Bottom, part.Halvings));
            Assert.IsTrue(firstX >= visible.Left - reach.Width && firstY >= visible.Top - reach.Height && endX <= visible.Right + reach.Width && endY <= visible.Bottom + reach.Height,
                $"Graph {i}: {pixels} with {part.Halvings} halvings for {visible}, which reaches {reach}");
        }
        Assert.IsGreaterThan(4000, count);
    }

    /// <summary>What a layer with a filter shows of its content does not depend on how large this content is.</summary>
    [TestMethod]
    public void AContentWithoutAnEnd_HasTheViewOfASmallOne()
    {
        var (plan, reach) = (new FilterPlan(), BlurFormula.GetReach(6)); // The deviation is half of a blur
        var fill = new ColorMatrixFilter(s_fill);
        var everything = new RectF64(-1e20, -1e20, 1e20, 1e20);
        Assert.IsTrue(TryBuild(plan, new BlurFilter(12) { Input = fill }, everything, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual(0, plan.Halvings);
        Assert.AreEqual(new Size32(600 + 2 * reach, 400 + 2 * reach), plan.ContentView);

        // With a larger blur, the whole filter is halved. The view is as much smaller.
        Assert.IsTrue(TryBuild(plan, new BlurFilter(1e5) { Input = fill }, everything, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsGreaterThan(4, plan.Halvings);
        Assert.IsLessThan(2 * FilterPlan.MinMaxPixels, (long)plan.ContentView.Width * plan.ContentView.Height);
    }

    private static string GetKinds(FilterPlan plan) => string.Join(", ", plan.Passes.ToArray().Select(static pass => pass.Step.Kind));

    private static bool TryBuild(FilterPlan plan, LayerFilter filter, RectF64 content, Rect32 visible, in Matrix3x2F64 matrix, in FilterLimits limits, bool hasMargin = false, bool isEncoded = false)
        => plan.TryBuild(filter.Graph, filter.Graph.Numbers, content, hasMargin, visible, matrix, limits, isEncoded, isClipped: true);
}
