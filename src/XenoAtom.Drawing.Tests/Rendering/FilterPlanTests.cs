// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;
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
    private static readonly RectF64 s_endless = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
    private static readonly ColorMatrix s_fill = new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f));
    private static readonly FilterLimits s_limits = new(new Size32(600, 400), FilterPlan.MinMaxPixels, FilterPlan.MinMaxLength);

    /// <summary>The content is always drawn once, and steps that only change colors are together in one pass.</summary>
    [TestMethod]
    public void Steps_HaveFewPasses()
    {
        var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(1)) { BlendSpace = BlendSpace.EncodedSrgb };
        var blur = new BlurFilter(4) { Input = gray };
        var shadow = new DropShadowFilter(new(5, 5), 4, Colors.Black);
        LayerFilter chain = gray;
        for (var i = 0; i < 6; i++)
        {
            chain = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.9)) { Input = chain, BlendSpace = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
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

        // A step that moves, cuts or mixes needs no pass of its own.
        var offset = new OffsetFilter(new(5, 5));
        var flood = new FloodFilter(Colors.Red) { Region = new(0, 0, 300, 300) };
        Check("Content", new CropFilter(new(0, 0, 300, 300)));
        Check("Content, Points", offset);
        Check("Content, Points", new MergeFilter(flood, offset, LayerFilter.Source));
        Check("Content, Points", new OffsetFilter(new(3, 3)) { Input = new ColorMatrixFilter(ColorMatrix.CreateSepia(1)) { Input = new CropFilter(new(110, 110, 200, 200)) { Input = offset } } });
        Check("Content, Points", new BlendFilter(BlendMode.Multiply, flood) { Input = new ColorCurveFilter { Input = offset, Red = ColorCurve.CreateTable(0, 1, 0) }, BlendSpace = BlendSpace.EncodedSrgb });
        Check("Content, BlurRows, BlurColumns, Points", new BlurFilter(4) { Input = offset }); // The result moves instead
        Check("Content, BlurRows, BlurColumns, Points, BlurRows, BlurColumns", new BlurFilter(4) { Input = new MergeFilter(new BlurFilter(4), LayerFilter.Source) });

        // Another blur that reads the same step does not draw it again.
        var shared = new BlurFilter(4);
        Check("Content, BlurRows, BlurColumns, Points", new MergeFilter(new OffsetFilter(new(9, 9)) { Input = shared }, shared));
        var both = new MergeFilter(offset, LayerFilter.Source);
        Check("Content, Points, BlurRows, BlurColumns, BlurRows, BlurColumns, Points", new MergeFilter(new BlurFilter(4) { Input = both }, new BlurFilter(3) { Input = both }));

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
            filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.99)) { Input = filter, BlendSpace = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
        }
        var plan = new FilterPlan();
        Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsInRange(2 * LayerFilter.MaxSteps / 32, 2 * LayerFilter.MaxSteps / 32 + 4, plan.Passes.Length);
        foreach (ref readonly var pass in plan.Passes)
        {
            Assert.IsLessThanOrEqualTo(32 * 5, pass.ItemCount);
        }
    }

    /// <summary>Each step reads the one before it twice. Without a pass for some of them, the last one would need 2^256 operations.</summary>
    [TestMethod]
    public void StepsThatReadOneTwice_DoNotComputeItTwice()
    {
        var (plain, moved) = (LayerFilter.Source, LayerFilter.Source);
        for (var i = 0; i < LayerFilter.MaxSteps; i++)
        {
            plain = new MergeFilter(plain, plain);
            moved = i % 2 == 0 ? new BlendFilter(BlendMode.Screen, moved) { Input = moved } : new OffsetFilter(new(1, 0)) { Input = moved };
        }
        var plan = new FilterPlan();
        foreach (var filter in (LayerFilter[])[plain, moved])
        {
            Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.IsLessThanOrEqualTo(LayerFilter.MaxSteps + 1, plan.Passes.Length);
            Assert.IsLessThan(LayerFilter.MaxSteps * 8, plan.Program.Length);
        }
    }

    [TestMethod]
    public void FastBlur_ReadsOnlyWithinItsReach()
    {
        var plan = new FilterPlan();
        var blur = new BlurFilter(new SizeF64(20, 0)) { Quality = BlurQuality.Fast };
        var moved = new OffsetFilter(new(0.375, -0.25)) { Input = blur };
        foreach (var filter in (LayerFilter[])[blur, moved])
        {
            var reach = FilterPlan.GetReach(filter.Graph, filter.Graph.Numbers, Matrix3x2F64.Identity, s_view, default, PictureEffects.None);
            for (var x = 200; x < 216; x++)
            {
                var visible = new Rect32(x, 100, x + 1, 101);
                Assert.IsTrue(TryBuild(plan, filter, s_view, visible, Matrix3x2F64.Identity, s_limits));
                var needed = new Rect32(x - reach.Width, 100 - reach.Height, x + 1 + reach.Width, 101 + reach.Height);
                Assert.IsTrue(needed.Contains(plan.FirstStep.Pixels), $"{plan.FirstStep.Pixels} exceeds {needed}");
            }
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

    /// <summary>The result says what can be seen, and not the content.</summary>
    [TestMethod]
    public void AColorOfAStep_NeedsNoContent()
    {
        var flood = new FloodFilter(Colors.Red) { Region = new(110, 110, 150, 140) };
        var both = new MergeFilter(LayerFilter.Source, flood);
        var far = new DropShadowFilter(new(9000, 0), 4, Colors.Black) { Input = new FloodFilter(Colors.Red) { Region = new(110 - 9000, 110, 150 - 9000, 140) } };
        Check(flood, s_content, new(110, 110, 150, 140), readsContent: false);
        Check(flood, default, new(110, 110, 150, 140), readsContent: false);
        Check(far, s_content, new Rect32(110, 110, 150, 140).Inflate(BlurFormula.GetReach(2)), readsContent: false);
        Check(both, s_content, new(100, 100, 300, 200), readsContent: true);
        Check(both, new(1000, 100, 1200, 200), new(110, 110, 150, 140), readsContent: false);

        static void Check(LayerFilter filter, RectF64 content, Rect32 expected, bool readsContent)
        {
            var plan = new FilterPlan();
            Assert.IsTrue(TryBuild(plan, filter, content, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual((readsContent, true), (plan.ReadsContent, plan.LastStep.Pixels.Contains(expected)), $"{plan.LastStep.Pixels}");
            Assert.IsTrue(expected.Inflate(8).Contains(plan.LastStep.Pixels), $"{plan.LastStep.Pixels}");
        }

        // Nothing was drawn, although there was room for it.
        var plan = new FilterPlan();
        Assert.IsTrue(TryBuild(plan, both, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsTrue(plan.TryLeaveOutContent(both.Graph, both.Graph.Numbers));
        Assert.AreEqual((false, new Rect32(110, 110, 150, 140)), (plan.ReadsContent, plan.LastStep.Pixels));
        Assert.IsTrue(TryBuild(plan, new BlurFilter(4), s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsFalse(plan.TryLeaveOutContent(new BlurFilter(4).Graph, new BlurFilter(4).Graph.Numbers));

        // The same for what lies below a layer.
        Rect32 area = new(100, 100, 300, 200), target = new(0, 0, 600, 400);
        Assert.IsTrue(TryBuildBackdrop(plan, flood, area, target, target, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((false, new Rect32(110, 110, 150, 140)), (plan.ReadsContent, plan.LastStep.Pixels));
        Assert.IsTrue(TryBuildBackdrop(plan, both, area, target, target, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((true, area), (plan.ReadsContent, plan.LastStep.Pixels));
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
        Assert.IsTrue(TryBuild(plan, shadow, new(0, 0, 40, 40), s_view, matrix, s_limits));
        var shift = plan.Passes[plan.Result].First;
        Assert.AreEqual(0, shift.ShiftX);
        Assert.IsTrue(double.IsFinite(shift.ShiftY) && shift.ShiftY > 0);
    }

    [TestMethod]
    public void ContentThatLeavesItsBounds_CountsTowardTheSurfaceLimit()
    {
        // The 200 by 100 pixels fit, but the extra pixels on each side do not.
        var limits = s_limits with { MaxPixelsOfOne = 204 * 104 };
        var plan = new FilterPlan();
        var filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.9));
        Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, limits, PictureEffects.LeavesBounds));
        var pixels = plan.FirstStep.Pixels;
        Assert.IsLessThanOrEqualTo(limits.MaxPixelsOfOne, (long)pixels.Width * pixels.Height);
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
            var filter = CreateFilter(i % 4 == 0);
            if (!filter.Graph.GetBounds(content, s_endless, filter.Graph.Numbers).IsFinite)
            {
                // The recorder makes the content cover all that can be seen then.
                if (!matrix.TryInvert(out var inverse))
                {
                    continue;
                }
                content = RectF64.Union(content, inverse.TransformBounds(new RectF64(0, 0, target.Width, target.Height)));
            }
            if (!TryBuild(plan, filter, content, visible, matrix, limits, effects: i % 5 == 0 ? PictureEffects.HasBackdrop : i % 5 == 1 ? PictureEffects.LeavesBounds : PictureEffects.None, isEncoded: i % 7 < 3))
            {
                continue;
            }
            visibleCount++;
            Assert.IsLessThan(10 * 25, plan.Passes.Length);

            // A backdrop in the content is only drawn for the pixels of this view.
            var (first, view) = (plan.FirstStep.Pixels, plan.ContentView);
            Assert.IsTrue(first.IsEmpty || view.Pixels.Contains(first),
                $"Filter {i}, {GetText(filter)}: {first} with {plan.Halvings} halvings and a view of {view} for {visible} of {target}");
            for (var j = 0; j < plan.Passes.Length; j++)
            {
                ref readonly var pass = ref plan.Passes[j];
                var pixels = pass.Step.Pixels;
                var text = $"Filter {i}, {GetText(filter)}: {pass.Step.Kind} {j} with {pixels} and {plan.Halvings} halvings of {content} with {matrix} for {visible} of {target}";

                // One that is as long as a texture was cut.
                Assert.IsTrue(pixels.IsEmpty || pixels is { Width: <= 16384 - 2 * BlurPlan.Border, Height: <= 16384 - 2 * BlurPlan.Border }, text);
                Assert.IsLessThanOrEqualTo(2 * limits.MaxPixels, (long)pixels.Width * pixels.Height, text);
                Assert.AreEqual(j == 0, pass.Step.Kind == FilterStepKind.Content);
                CheckReads(plan, j);
            }
        }
        Assert.IsGreaterThan(5000, visibleCount);

        LayerFilter CreateFilter(bool hasAnyNumbers)
        {
            if (!hasAnyNumbers)
            {
                return random.NextInt(2) == 0 ? RandomFilters.Create(() => random.Next(0, 1), maxSteps: 6, maxBlur: 100, maxOffset: 200)
                    : RandomFilters.CreateGraph(() => random.Next(0, 1), maxSteps: 12, maxBlur: 100, maxOffset: 200, new(-500, -500, 500, 500), new(1, 1));
            }
            LayerFilter blur = new BlurFilter(new SizeF64(random.NextFinite(), random.NextFinite()));
            return new DropShadowFilter(new(random.NextFinite(), random.NextFinite()), new SizeF64(random.NextFinite(), random.NextFinite()), Colors.Red) { Input = blur };
        }
    }

    /// <summary>A large window has a few passes with a few pixels each. Together they read each pixel of the window, and none beside it.</summary>
    [TestMethod]
    public void AWindow_IsReadInFewPasses()
    {
        var plan = new FilterPlan();
        var limits = new FilterLimits(new Size32(16384, 1), long.MaxValue / 4, 1 << 20);
        foreach (var radius in (int[])[.. Enumerable.Range(1, 200), 1000, 2456, 2457, 5000])
        {
            foreach (var isDilation in (bool[])[false, true])
            {
                Assert.IsTrue(TryBuild(plan, new MorphologyFilter(new(radius, 0)) { IsDilation = isDilation }, new(0, 0, 16384, 1), new(0, 0, 16384, 1), Matrix3x2F64.Identity, limits));
                Assert.AreEqual(1 + (int)Math.Ceiling(Math.Log(2 * radius + 1, 17) - 1e-9), plan.Passes.Length, $"{radius}");

                // The pixels that a pass has of the content, from its own one on: these are always all from the first to the last one.
                var (start, end) = (0L, 0L);
                foreach (ref readonly var pass in plan.Passes[1..])
                {
                    Assert.AreEqual(1, pass.ItemCount);
                    var item = plan.Program[pass.FirstItem];
                    Assert.AreEqual(isDilation ? FilterOperation.Largest : FilterOperation.Smallest, (FilterOperation)item.Offset);
                    var (first, last, step) = ((long)item.Color.X, (long)item.Color.Y, (long)item.Color.Z);
                    Assert.IsTrue(first < last && step <= end - start + 1 && (last - first + step - 1) / step < 17, $"{radius}: {item.Color}");
                    (start, end) = (start + first, end + last);
                }
                Assert.AreEqual((-radius, radius), (start, end));
            }
        }
    }

    /// <summary>However large its radius is, a window reads no more than the area of a backdrop: nothing is beside it.</summary>
    [TestMethod]
    public void AWindowOfABackdrop_IsNotLargerThanItsArea()
    {
        var plan = new FilterPlan();
        foreach (var radius in (double[])[16, 100, 1 << 29, 1e300])
        {
            Assert.IsTrue(TryBuildBackdrop(plan, new MorphologyFilter(new(radius, 0)) { IsDilation = true }, new(0, 0, 16, 1), s_view, s_view, Matrix3x2F64.Identity, s_limits));
            var windows = plan.Program.ToArray().Where(static item => (FilterOperation)item.Offset == FilterOperation.Largest).ToArray();
            Assert.HasCount(2, windows, $"{radius}");
            Assert.IsTrue(windows.All(static item => item.Color.X >= -16 && item.Color.Y <= 16), $"{radius}: {string.Join(", ", windows.Select(static item => item.Color))}");
        }
    }

    /// <summary>
    /// The size of all pictures is known before there are any: also the ones between the passes of a large window, and the ones that have what is far apart. So the filter
    /// gets larger pixels, and no picture is cut.
    /// </summary>
    [TestMethod]
    public void NoPicture_IsCutAtTheLargestLength()
    {
        const int maxLength = 4096, height = 16;
        var (random, plan, count, halvedCount) = (new RandomNumbers(33), new FilterPlan(), 0, 0);
        CheckPlan(new MorphologyFilter(new(5000, 0)) { IsDilation = true }, new(0, 0, 1, 1), 1, "A pixel in a large window");
        CheckPlan(new MorphologyFilter(new(100_000, 0)) { IsDilation = true }, new(0, 0, 1, 1), 1, "A pixel in a huge window");
        CheckPlan(new MergeFilter(new CropFilter(new(0, 0, 8, 8)), new TileFilter { Input = new CropFilter(new(8192, 0, 8200, 8)), Region = new(64, 0, 72, 8) }), new(0, 0, 8200, 8), 96, "A tile of what is far away");
        for (var i = 0; i < 20_000; i++)
        {
            var filter = NextStep(NextStep(i % 3 == 0 ? NextStep(LayerFilter.Source) : LayerFilter.Source));
            CheckPlan(filter, new(NextPlace(), 0, NextPlace() + 6000, height), 1 + random.NextInt(3000), $"Graph {i}, {GetText(filter)}");
        }
        Assert.IsGreaterThan(5000, count);
        Assert.IsGreaterThan(1000, halvedCount);

        void CheckPlan(LayerFilter filter, RectF64 content, int width, string text)
        {
            var view = new Rect32(0, 0, width, height);
            if (content.Left >= content.Right || !TryBuild(plan, filter, content, view, Matrix3x2F64.Identity, new(view.Size, FilterPlan.MinMaxPixels, maxLength)))
            {
                return;
            }
            count++;
            halvedCount += plan.Halvings > 0 ? 1 : 0;
            foreach (ref readonly var pass in plan.Passes)
            {
                Assert.IsLessThan(maxLength - 2 * BlurPlan.Border, pass.Step.Pixels.Width, $"{text}: {pass.Step.Kind} with {pass.Step.Pixels} and {plan.Halvings} halvings for {view} of {content}");
            }
        }

        LayerFilter NextStep(LayerFilter input) => random.NextInt(7) switch
        {
            0 => new MorphologyFilter(new(Math.Exp(random.Next(0, 10)), random.NextInt(3))) { Input = input, IsDilation = random.NextInt(4) > 0 },
            1 => new TileFilter { Input = new CropFilter(NextRegion()) { Input = input }, Region = random.NextInt(3) == 0 ? null : NextRegion() },
            2 => new OffsetFilter(new(NextPlace(), 0)) { Input = input },
            3 => new BlurFilter(new SizeF64(random.Next(0, 300), 0)) { Input = input, Edges = (ImageTile)random.NextInt(4), Region = NextRegion() },
            4 => new CropFilter(NextRegion()) { Input = input },
            5 => new MergeFilter(input, new OffsetFilter(new(NextPlace(), 0)) { Input = LayerFilter.Source }),
            _ => new MergeFilter(new CropFilter(NextRegion()), input),
        };

        double NextPlace() => random.NextInt(2) == 0 ? random.Next(-9000, 9000) : random.Next(-500, 500);

        RectF64 NextRegion() => RectF64.FromSize(Math.Round(NextPlace()), 0, 1 + random.NextInt(random.NextInt(2) == 0 ? 20 : 5000), height);
    }

    /// <summary>A light and a noise have the same numbers in each part of a frame. They begin near what can be seen, however far away an offset has brought it from.</summary>
    [TestMethod]
    public void ALightInAPartOfAFrame_BeginsAtTheSamePixel()
    {
        var (whole, part) = (new FilterPlan(), new FilterPlan());
        foreach (var way in (int[])[0, 16368, 1 << 20, -(1 << 27)])
        {
            var region = new RectF64(way, 0, way + 600, 400);
            foreach (var step in (LayerFilter[])[new DiffuseLightFilter(LightSource.CreatePoint(new(way + 0.5, 0.5), 0.25)) { Region = region }, new NoiseFilter(new(0.05, 0.08)) { Region = region }])
            {
                var filter = new OffsetFilter(new(-way, 0)) { Input = step };
                Assert.IsTrue(TryBuild(whole, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
                foreach (var visible in (Rect32[])[new(0, 0, 8, 1), new(100, 100, 300, 101), new(590, 390, 600, 400)])
                {
                    Assert.IsTrue(TryBuild(part, filter, s_content, visible, Matrix3x2F64.Identity, s_limits));
                    Assert.AreEqual(GetStart(whole), GetStart(part), $"{visible} moved by {way}");
                }
                Assert.IsLessThan(700, Math.Abs(GetStart(whole).X - way));
            }
        }

        static Point32 GetStart(FilterPlan plan)
        {
            var pass = plan.Passes.ToArray().First(static pass => pass.Step.Kind == FilterStepKind.Points);
            var program = plan.Program.Slice(pass.FirstItem, pass.ItemCount).ToArray();
            var first = Array.FindIndex(program, static item => (FilterOperation)item.Offset is FilterOperation.Light or FilterOperation.Noise);
            var place = program[first + ((FilterOperation)program[first].Offset == FilterOperation.Light ? 2 : 1)].Color;
            return new((int)place.X + pass.Step.Pixels.Left, (int)place.Y + pass.Step.Pixels.Top);
        }
    }

    /// <summary>What a tile repeats can be far away from its result. A shader gets the small numbers of a tile that is beside its pixels.</summary>
    [TestMethod]
    public void ATileThatIsFarAway_HasSmallNumbers()
    {
        const int far = 1 << 25;
        var plan = new FilterPlan();
        foreach (var left in (int[])[far, -far, far + 1])
        {
            var filter = new TileFilter { Input = new CropFilter(new(left, 0, left + 2, 3)), Region = new(0, 0, 16, 9) };
            Assert.IsTrue(TryBuild(plan, filter, new(left, 0, left + 2, 3), s_view, Matrix3x2F64.Identity, s_limits));
            ref readonly var pass = ref plan.Passes[^1];
            var item = plan.Program[pass.FirstItem].Color;
            Assert.AreEqual((2f, 3f), (item.Z - item.X, item.W - item.Y));
            Assert.IsLessThanOrEqualTo(2, Math.Abs(item.X));
            Assert.AreEqual(left & 1, (int)item.X & 1);
        }
    }

    /// <summary>The direction of a lamp has a length of 1 for all numbers that are finite.</summary>
    [TestMethod]
    public void ALamp_LooksInOneDirection()
    {
        var plan = new FilterPlan();
        foreach (var (from, fromZ, to, toZ, axis) in ((PointF64, double, PointF64, double, Vector3)[])[
            (new(0.5, 0.5), 1, new(0.5, 0.5), -1e200, new(0, 0, -1)), (new(0.5, 0.5), 1e-200, new(0.5, 0.5), 0, new(0, 0, -1)), (new(0, 0), 0, new(3e-170, 4e-170), 0, new(0.6f, 0.8f, 0)),
            (new(double.MaxValue, 0), 0, new(-double.MaxValue, 0), 0, new(-1, 0, 0)), (new(10, 20), 30, new(10, 20), 30, default)])
        {
            var filter = new DiffuseLightFilter(LightSource.CreateSpot(from, fromZ, to, toZ, 1));
            Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
            var first = plan.Program.ToArray().ToList().FindIndex(static item => (FilterOperation)item.Offset == FilterOperation.Light);
            Assert.IsLessThan(1e-6f, Vector3.Distance(axis, plan.Program[first + 5].Color.AsVector3()), $"{plan.Program[first + 5].Color} instead of {axis}");
        }
    }

    /// <summary>Only places move with a pass, and none of the many numbers beside them.</summary>
    [TestMethod]
    public void AProgramThatMoves_KeepsAllNumbersButPlaces()
    {
        var region = new RectF64(120, 110, 200, 150);
        var noise = new NoiseFilter(new(0.05, 0.08)) { OctaveCount = 3, Region = region };
        var light = new DiffuseLightFilter(LightSource.CreatePoint(new(100, 100), 20)) { Region = region };
        var kernel = new ConvolutionFilter(5, 5, [.. Enumerable.Range(1, 25).Select(static i => (double)i)]);
        Check(noise, 1);
        Check(light, 2);
        Check(kernel, 0);
        Check(new MorphologyFilter(new(3, 3)), 0);
        Check(new DisplacementFilter(LayerFilter.Source, 9), 0);
        Check(new ColorMatrixFilter(new([.. Enumerable.Range(6, 20).Select(static i => (double)i)])), 0); // Its numbers are the ones of operations

        static void Check(LayerFilter filter, int count)
        {
            var plan = new FilterPlan();
            Assert.IsTrue(TryBuild(plan, filter, s_content, s_view, Matrix3x2F64.Identity, s_limits));
            var (pass, way) = (plan.Passes[^1], new Size32(1000, 3000));
            var program = plan.Program.Slice(pass.FirstItem, pass.ItemCount).ToArray();
            var moved = program.ToArray();
            FilterPlan.MoveProgram(moved, pass.Step.Pixels, way);
            var (x, y) = (pass.Step.Pixels.Left + way.Width, pass.Step.Pixels.Top + way.Height);
            CollectionAssert.AreEqual(program.Select(static item => item.Offset).ToArray(), moved.Select(static item => item.Offset).ToArray());
            var changes = Enumerable.Range(0, program.Length).Where(i => moved[i].Color != program[i].Color).Select(i => moved[i].Color - program[i].Color).ToArray();
            Assert.IsTrue(changes.All(change => change == new Vector4(x, y, x, y) || change == new Vector4(x, y, 0, 0)), string.Join(", ", changes));
            Assert.AreEqual(count, changes.Length, $"{filter}");
        }
    }

    /// <summary>If a layer has too many pixels, all lengths and places of its steps are the ones of a picture that is drawn smaller.</summary>
    [TestMethod]
    public void HalvedSteps_HaveTheNumbersOfASmallPicture()
    {
        var (random, plan, small, count) = (new RandomNumbers(31), new FilterPlan(), new FilterPlan(), 0);
        RectF64 area = new(0, 0, 4000, 3000), content = new(-3000, -2000, 8000, 6000);
        foreach (var step in Enum.GetValues<RareStep>())
        {
            for (var i = 0; i < 50; i++)
            {
                var filter = RandomFilters.CreateRare(() => random.Next(0, 1), step, static () => LayerFilter.Source, NextRegion, space: null, i % 2 == 0 ? null : NextRegion(), area);
                var isSeen = TryBuild(plan, filter, content, new(0, 0, 4000, 3000), Matrix3x2F64.Identity, new(new Size32(4000, 3000), 1 << 18, 16384));
                Assert.IsGreaterThan(0, plan.Halvings);
                var size = new Size32(4000 >> plan.Halvings, 3000 >> plan.Halvings);
                var isSmallSeen = TryBuild(small, filter, content, new(0, 0, size.Width, size.Height), Matrix3x2F64.CreateScale(Math.ScaleB(1, -plan.Halvings)), new(size, 1 << 26, 16384));
                var text = $"{plan.Halvings} halvings, {filter}";
                Assert.AreEqual((0, isSeen), (small.Halvings, isSmallSeen), text);
                if (!isSeen)
                {
                    continue;
                }
                count++;
                Assert.AreEqual(GetKinds(small), GetKinds(plan), text);
                for (var j = 0; j < plan.Passes.Length; j++)
                {
                    var (expected, actual) = (GetProgram(small, j, small.Passes[j].Step.Pixels), GetProgram(plan, j, small.Passes[j].Step.Pixels));
                    Assert.HasCount(expected.Length, actual, text);
                    Assert.AreEqual(small.Passes[j].TileArea, plan.Passes[j].TileArea, text);
                    for (var k = small.Passes[j].Tile == ImageTile.None ? 0 : 1; k < expected.Length; k++) // The first item of a tile also depends on how many pixels of it are needed
                    {
                        var (first, second) = ((Vector4D)expected[k].Color, (Vector4D)actual[k].Color);
                        Assert.IsLessThanOrEqualTo(1e-4 * Math.Max(1, Vector4D.GetError(first, default)), Vector4D.GetError(first, second), $"Pass {j}, item {k}: {second} instead of {first}, {text}");
                    }
                }
            }
        }
        Assert.IsGreaterThan(300, count);

        RectF64 NextRegion() => RectF64.FromSize(random.Next(-200, 2500), random.Next(-200, 2000), random.Next(1000, 3000), random.Next(1000, 2500));

        // With the places in the picture, and not from the first pixel of the pass. Of the area of a light, only edges beside the pixels count.
        static GpuGradientStop[] GetProgram(FilterPlan plan, int index, Rect32 pixels)
        {
            const int itemsOfLight = 8;
            ref readonly var pass = ref plan.Passes[index];
            var program = plan.Program.Slice(pass.FirstItem, pass.ItemCount).ToArray();
            FilterPlan.MoveProgram(program, pass.Step.Pixels, default);
            for (var i = 0; i < program.Length; i++)
            {
                if ((FilterOperation)program[i].Offset == FilterOperation.Light)
                {
                    var (first, last) = (new Vector4(pixels.Left - 1, pixels.Top - 1, pixels.Left - 1, pixels.Top - 1), new Vector4(pixels.Right + 1, pixels.Bottom + 1, pixels.Right + 1, pixels.Bottom + 1));
                    program[i] = new(Vector4.Clamp(program[i].Color, first, last), program[i].Offset);
                    i += itemsOfLight - 1;
                }
            }
            return program;
        }
    }

    /// <summary>Numbers that make no sense take no more time than others, and a shader gets none that is not finite.</summary>
    [TestMethod]
    public void HugeNumbers_GiveSmallPrograms()
    {
        var (random, plan, count) = (new RandomNumbers(29), new FilterPlan(), 0);
        for (var i = 0; i < 4000; i++)
        {
            LayerFilter input = i % 3 == 0 ? new CropFilter(RectF64.FromPoints(new(Next(), Next()), new(Next(), Next()))) : LayerFilter.Source;
            RectF64? region = i % 2 == 0 ? null : RectF64.FromPoints(new(Next(), Next()), new(Next(), Next()));
            var light = random.NextInt(3) switch
            {
                0 => LightSource.CreateDistant(Next(), Next()),
                1 => LightSource.CreatePoint(new(Next(), Next()), Next()),
                _ => LightSource.CreateSpot(new(Next(), Next()), Next(), new(Next(), Next()), Next(), Next(), Next()),
            };
            LayerFilter filter = random.NextInt(7) switch
            {
                0 => new MorphologyFilter(new(Next(), Next())) { Input = input, Region = region, IsDilation = random.NextInt(2) == 0 },
                1 => new NoiseFilter(new(Next(), Next())) { Region = region, OctaveCount = random.NextInt(2) == 0 ? int.MaxValue : -random.NextInt(9), Seed = random.NextInt(2) == 0 ? int.MinValue : int.MaxValue, IsStitched = random.NextInt(2) == 0 },
                2 => new DisplacementFilter(input, Next()) { Region = region },
                3 => new DiffuseLightFilter(light) { Input = input, Region = region, SurfaceScale = Next(), Strength = Next() },
                4 => new SpecularLightFilter(light) { Input = input, Region = region, SurfaceScale = Next(), Strength = Next(), Exponent = Next() },
                5 => new TileFilter { Input = input, Region = region },
                _ => new ConvolutionFilter(32, 32, new double[1024].Select(_ => Next() / 2000).ToArray()) { Input = input, Region = region, Bias = Next(), Edges = (ImageTile)random.NextInt(4) },
            };
            var matrix = i % 5 == 0 ? new Matrix3x2F64(Next(), Next(), Next(), Next(), Next(), Next()) : Matrix3x2F64.CreateScale(random.Next(0.1, 4));
            if (!filter.Graph.IsFinite || !matrix.TryInvert(out _) || !TryBuild(plan, filter, new(0, 0, 600, 400), s_view, matrix, s_limits))
            {
                continue;
            }
            count++;
            Assert.IsLessThan(24, plan.Passes.Length);
            Assert.IsLessThan(1500, plan.Program.Length);
            foreach (ref readonly var item in plan.Program)
            {
                Assert.IsTrue(float.IsFinite(item.Color.X) && float.IsFinite(item.Color.Y) && float.IsFinite(item.Color.Z) && float.IsFinite(item.Color.W), $"{i}, {GetText(filter)}: {item.Color} of {(FilterOperation)item.Offset}");
            }
        }
        Assert.IsGreaterThan(1000, count);

        double Next() => random.NextInt(3) switch
        {
            0 => random.NextFinite(),
            1 when random.NextInt(20) == 0 => random.NextInt(2) == 0 ? double.MaxValue : -double.MaxValue,
            _ => random.Next(-500, 500),
        };
    }

    /// <summary>What cuts the picture for one step leaves all of it for the others.</summary>
    [TestMethod]
    public void ACrop_OnlyCutsItsOwnBranch()
    {
        var plan = new FilterPlan();
        var there = new OffsetFilter(new(10, 0));
        var back = new CropFilter(new(100, 100, 110, 200)) { Input = new OffsetFilter(new(-10, 0)) { Input = there } };
        Assert.IsTrue(TryBuild(plan, new MergeFilter(LayerFilter.Source, back), s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual((new Rect32(100, 100, 300, 200), new Rect32(100, 100, 300, 200)), (plan.FirstStep.Pixels, plan.LastStep.Pixels));

        // Alone, it cuts the content too.
        Assert.IsTrue(TryBuild(plan, back, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual(new Rect32(100, 100, 110, 200), plan.FirstStep.Pixels);
    }

    /// <summary>A picture that two steps read has what both need. If that is longer than a texture, all of the filter has larger pixels.</summary>
    [TestMethod]
    public void APictureThatIsTooLong_HasLargerPixels()
    {
        var plan = new FilterPlan();
        var both = new MergeFilter(LayerFilter.Source, new OffsetFilter(new(20_000, 0)));
        var filter = new MergeFilter(both, new OffsetFilter(new(-19_970, 0)) { Input = both });
        Assert.IsTrue(TryBuild(plan, filter, new(10, 0, 20, 10), new(0, 0, 64, 10), Matrix3x2F64.Identity, new(new Size32(64, 10), FilterPlan.MinMaxPixels, 4096)));
        Assert.AreEqual("Content, Points, Points", GetKinds(plan));
        Assert.AreEqual(3, plan.Halvings); // 20,010 pixels
        Assert.AreEqual((1, 2503), (plan.Passes[1].Step.Pixels.Left, plan.Passes[1].Step.Pixels.Right));

        // The two copies that can be seen need no room for what is between the others.
        Assert.IsTrue(TryBuild(plan, new MergeFilter(LayerFilter.Source, new OffsetFilter(new(20_000, 0))), new(10, 0, 20, 10), new(0, 0, 64, 10), Matrix3x2F64.Identity, new(new Size32(64, 10), FilterPlan.MinMaxPixels, 4096)));
        Assert.AreEqual(0, plan.Halvings);
    }

    /// <summary>A region cuts the finished layer, and not what a backdrop in it can see.</summary>
    [TestMethod]
    public void ABackdropInTheContent_SeesMoreThanARegion()
    {
        var plan = new FilterPlan();
        var filter = new CropFilter(new(250, 120, 260, 180));
        Rect32 visible = new(250, 120, 260, 180), seen = new(0, 0, 280, 400);
        Assert.IsTrue(TryBuild(plan, filter, s_content, visible, Matrix3x2F64.Identity, s_limits, seen: seen));
        Assert.AreEqual(visible, plan.FirstStep.Pixels);
        Assert.IsTrue(TryBuild(plan, filter, s_content, visible, Matrix3x2F64.Identity, s_limits, PictureEffects.HasBackdrop, seen: seen));
        Assert.AreEqual(new Rect32(99, 99, 280, 201), plan.FirstStep.Pixels); // There is one more pixel around the content, but not beyond what can be seen
        Assert.AreEqual(visible, plan.LastStep.Pixels);
    }

    /// <summary>A part of a frame has the same colors as the whole one, and needs nothing beyond the reach of the graph.</summary>
    [TestMethod]
    [DataRow(BlurQuality.Exact)]
    [DataRow(BlurQuality.Fast)]
    public void Passes_DoNotDependOnWhatIsVisible(BlurQuality quality)
    {
        var random = new RandomNumbers(8);
        var (whole, part, count, turnedCount) = (new FilterPlan(), new FilterPlan(), 0, 0);
        for (var i = 0; i < 5000; i++)
        {
            var target = new Size32(200 + random.NextInt(2000), 200 + random.NextInt(2000));
            var limits = new FilterLimits(target, 2L * target.Width * target.Height, 16384);
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var isPixel = i % 6 == 3;
            var visible = isPixel ? new(left, top, left + 1, top + 1) : new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            var matrix = i % 3 == 0 ? Matrix3x2F64.CreateRotation(random.Next(-3, 3)) : Matrix3x2F64.CreateScale(random.Next(0.2, 3));
            Assert.IsTrue(matrix.TryInvert(out var back));
            var content = back.TransformBounds(RectF64.FromPoints(new(random.Next(-9000, 0), random.Next(-9000, 0)), new(random.Next(200, 9000), random.Next(200, 9000))));
            var filter = i % 2 == 0 ? RandomFilters.Create(() => random.Next(0, 1), maxSteps: 5, maxBlur: 300, maxOffset: 200)
                : RandomFilters.CreateGraph(() => random.Next(0, 1), maxSteps: 8, maxBlur: 100, maxOffset: 200, new(-300, -300, 2300, 2300), new(1, 1));
            var isSeen = TryBuild(whole, filter, content, new(0, 0, target.Width, target.Height), matrix, limits, quality: quality);
            if (!TryBuild(part, filter, content, visible, matrix, limits, quality: quality))
            {
                Assert.IsTrue(isSeen || i % 2 == 1);
                continue;
            }
            Assert.IsTrue(isSeen);
            count++;
            Assert.AreEqual((whole.Halvings, whole.Result, GetKinds(whole)), (part.Halvings, part.Result, GetKinds(part)));
            for (var j = 0; j < whole.Passes.Length; j++)
            {
                ref readonly var expected = ref whole.Passes[j];
                ref readonly var actual = ref part.Passes[j];
                Assert.AreEqual((expected.Step.HalvingsX, expected.Step.HalvingsY, expected.Step.Blur, expected.First, expected.Second), (actual.Step.HalvingsX, actual.Step.HalvingsY, actual.Step.Blur, actual.First, actual.Second));
            }

            // A plan that turns its result has the bounds of the turned pixels. Only for one pixel, they are not larger than what is read.
            var isTurned = part.Passes[part.Result].IsTurned;
            if (!part.ReadsContent || (isTurned && !isPixel))
            {
                continue;
            }
            turnedCount += isTurned ? 1 : 0;
            Assert.IsTrue(part.ContentMatrix.TryInvert(out var toLayer));
            var reach = FilterPlan.GetReach(filter.Graph, filter.Graph.Numbers, matrix, content, default, PictureEffects.None, quality);
            var pixels = part.FirstStep.Pixels;
            RectF64 read = new(Math.ScaleB(pixels.Left, part.Halvings), Math.ScaleB(pixels.Top, part.Halvings), Math.ScaleB(pixels.Right, part.Halvings), Math.ScaleB(pixels.Bottom, part.Halvings));
            read = isTurned ? (toLayer * matrix).TransformBounds(read) : read;
            Assert.IsTrue(read.Left >= visible.Left - reach.Width && read.Top >= visible.Top - reach.Height && read.Right <= visible.Right + reach.Width && read.Bottom <= visible.Bottom + reach.Height,
                $"Graph {i}, {GetText(filter)}: {read} with {part.Halvings} halvings for {visible}, which reaches {reach}");
        }
        Assert.IsGreaterThan(3500, count);
        Assert.IsGreaterThan(100, turnedCount); // One pixel often sees nothing
    }

    /// <summary>A region is upright in the space of the layer. So all steps of a turned layer are, and one more pass turns their result.</summary>
    [TestMethod]
    public void RegionsOfATurnedLayer_HaveOneMorePass()
    {
        var (plan, bounds) = (new FilterPlan(), new RectF64(-100, -50, 100, 50));
        var (blur, center) = (new BlurFilter(4), Matrix3x2F64.CreateTranslation(200, 150));
        var region = new BlurFilter(4) { Region = new(-80, -40, 60, 30) };
        var upright = Matrix3x2F64.CreateScale(2, 0.5);

        var turned = upright * Matrix3x2F64.CreateRotation(0.3) * center;
        Assert.IsTrue(TryBuild(plan, region, bounds, s_view, turned, s_limits));
        Assert.IsTrue(plan.Passes[plan.Result].IsTurned);
        Assert.AreEqual(1, plan.Passes.ToArray().Count(static pass => pass.IsTurned));
        Assert.AreEqual((2.0, 0.0, 0.0, 0.5), (Math.Round(plan.ContentMatrix.M11, 12), plan.ContentMatrix.M12, plan.ContentMatrix.M21, Math.Round(plan.ContentMatrix.M22, 12)));

        // The regions of the others are rectangles of the target too, or there are none, or the layer shows what is below it.
        Check(region, upright * center);
        Check(region, upright * Matrix3x2F64.CreateRotation(Math.PI / 2) * center);
        Check(region, upright * Matrix3x2F64.CreateRotation(-Math.PI) * center);
        Check(region, new(0, 2, 0.5, 0, 200, 150));
        Check(region, new(-2, 0, 0, 0.5, 200, 150));
        Check(blur, turned);
        Check(region, turned, canTurn: false);

        void Check(LayerFilter filter, in Matrix3x2F64 matrix, bool canTurn = true)
        {
            Assert.IsTrue(TryBuild(plan, filter, bounds, s_view, matrix, s_limits, canTurn: canTurn));
            Assert.AreEqual((matrix, false), (plan.ContentMatrix, plan.Passes.ToArray().Any(static pass => pass.IsTurned)));
        }
    }

    /// <summary>What lies below a layer is in the target already. So steps that change colors read it, and a blur only needs a pass for what is beside its area.</summary>
    [TestMethod]
    public void ABackdrop_ReadsTheTarget()
    {
        var colors = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
        Check("Content, Points", colors);
        Check("Content, Points", new BlurFilter(0)); // A pass of its own, or the panel would read what it draws over
        Check("Content, Points, BlurRows, BlurColumns", new BlurFilter(4) { Edges = ImageTile.Mirror });
        Check("Content, Points, BlurRows, BlurColumns", new BlurFilter(4));
        Check("Content, Points, BlurRows, BlurColumns", new BlurFilter(4) { Input = colors, Edges = ImageTile.Clamp });
        Check("Content, Points, BlurRows, BlurColumns, Points", new ColorMatrixFilter(ColorMatrix.CreateSaturation(2)) { Input = new BlurFilter(4) });
        Check("Content, Points, BlurRows, BlurColumns, Points", new DropShadowFilter(new(5, 5), 4, Colors.Black));

        static void Check(string expected, LayerFilter filter)
        {
            var (plan, area) = (new FilterPlan(), new Rect32(100, 50, 300, 200));
            Assert.IsTrue(TryBuildBackdrop(plan, filter, area, s_view, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual(expected, GetKinds(plan));
            Assert.AreEqual((area, area), (plan.LastStep.Pixels, plan.FirstStep.Pixels), "Nothing beside the area is read or shown");

            // One panel of a page that is larger than its window: the target ends in the area.
            Assert.IsTrue(TryBuildBackdrop(plan, filter, area, new(0, 0, 200, 120), new(0, 0, 200, 120), Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual((new Rect32(100, 50, 200, 120), new Rect32(100, 50, 200, 120)), (plan.LastStep.Pixels, plan.FirstStep.Pixels));

            // Nothing is there, or nobody sees it.
            Assert.IsFalse(TryBuildBackdrop(plan, filter, area, s_view, new(0, 0, 100, 400), Matrix3x2F64.Identity, s_limits));
            Assert.IsFalse(TryBuildBackdrop(plan, filter, default, s_view, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.IsFalse(TryBuildBackdrop(plan, filter, new(-300, 0, -200, 100), s_view, s_view, Matrix3x2F64.Identity, s_limits));
        }
    }

    /// <summary>A backdrop in a picture can read what is beside a region or beside the area of the filter. A picture without one only has what is shown of it.</summary>
    [TestMethod]
    public void OnlyAPictureWithABackdrop_HasMoreThanIsShown()
    {
        var (all, recorder) = (new RectF64(0, 0, s_view.Width, s_view.Height), new PictureRecorder());
        recorder.FillRect(all, Colors.Red);
        var plain = recorder.Finish();
        recorder.Draw(plain);
        recorder.Layer(new LayerOptions { BackdropFilter = new OffsetFilter(new(9, 0)), BackdropArea = all }).Dispose();
        var (withBackdrop, plan, region) = (recorder.Finish(), new FilterPlan(), new Rect32(100, 50, 300, 200));
        foreach (var visible in (Rect32[])[region, new(120, 60, 128, 68)])
        {
            Assert.IsTrue(TryBuildBackdrop(plan, new MergeFilter(new PictureFilter(plain), new PictureFilter(withBackdrop)), region, s_view, visible, Matrix3x2F64.Identity, s_limits));
            CheckPictures(visible);
            var (first, second) = (new PictureFilter(plain) { Region = region }, new PictureFilter(withBackdrop) { Region = region });
            Assert.IsTrue(TryBuild(plan, new MergeFilter(first, second), s_view, s_view, Matrix3x2F64.Identity, s_limits));
            CheckPictures(region);
        }

        void CheckPictures(Rect32 shown)
        {
            var pictures = plan.Passes.ToArray().Where(static pass => pass.Step.Kind == FilterStepKind.Picture).Select(static pass => pass.Step.Pixels).ToArray();
            Assert.HasCount(2, pictures);
            Assert.AreEqual(shown, pictures[0]);
            Assert.AreEqual(s_view, Rect32.Intersect(s_view, pictures[1]));
        }
    }

    [TestMethod]
    public void OnlyPixelsThatABackdropShows_AreDrawn()
    {
        // A small part of a large area: the blur reads around it, and at the edge of the area it reads the pixels that stand for the ones beside it.
        var (plan, area, reach) = (new FilterPlan(), new Rect32(100, 50, 500, 350), BlurFormula.GetReach(2.0));
        foreach (var edges in (ImageTile[])[ImageTile.None, ImageTile.Clamp, ImageTile.Mirror])
        {
            var filter = new BlurFilter(4) { Edges = edges };
            Assert.IsTrue(TryBuildBackdrop(plan, filter, area, s_view, new(300, 200, 310, 210), Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual((new Rect32(300, 200, 310, 210), new Rect32(300 - reach, 200 - reach, 310 + reach, 210 + reach)), (plan.LastStep.Pixels, plan.FirstStep.Pixels), $"{edges}");
            Assert.IsTrue(TryBuildBackdrop(plan, filter, area, s_view, new(90, 200, 101, 210), Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual((new Rect32(100, 200, 101, 210), new Rect32(100, 200 - reach, 101 + reach, 210 + reach)), (plan.LastStep.Pixels, plan.FirstStep.Pixels), $"{edges}");
        }

        // With repeated edges, the first column reads the last ones.
        Assert.IsTrue(TryBuildBackdrop(plan, new BlurFilter(4) { Edges = ImageTile.Repeat }, area, s_view, new(100, 200, 101, 210), Matrix3x2F64.Identity, s_limits));
        Assert.AreEqual(new Rect32(100, 200 - reach, 500, 210 + reach), plan.FirstStep.Pixels);
    }

    /// <summary>The first pixels of a repeated area can read the last ones. What is in the target is there, but the picture of another step needs all pixels between them.</summary>
    [TestMethod]
    public void ARepeatedPicture_IsNotCut()
    {
        var (plan, drawn, pictures) = (new FilterPlan(), new Rect32(0, 0, 64, 8), 0);
        var gray = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0));
        var blur = new BlurFilter(new SizeF64(40, 0));
        foreach (var width in (int[])[2000, 20_000, 400_000_000])
        {
            Check(new BlurFilter(new SizeF64(40, 0)) { Edges = ImageTile.Repeat }, isPicture: false);
            Check(new BlurFilter(new SizeF64(40, 0)) { Edges = ImageTile.Repeat, Input = gray }, isPicture: false);
            Check(new BlurFilter(new SizeF64(40, 0)) { Edges = ImageTile.Repeat, Input = blur }, isPicture: true);
            Check(new BlurFilter(new SizeF64(40, 0)) { Edges = ImageTile.Repeat, Input = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0)) { Input = blur } }, isPicture: true);

            void Check(BlurFilter filter, bool isPicture)
            {
                Assert.IsTrue(TryBuildBackdrop(plan, filter, new(0, 0, width, 8), drawn, drawn, Matrix3x2F64.Identity, s_limits));
                Assert.AreEqual(isPicture && width > FilterPlan.MinMaxLength, plan.Halvings > 0, $"{width}, {filter.Input}");
                foreach (ref readonly var pass in plan.Passes)
                {
                    if (pass.Tile == ImageTile.Repeat && pass.First.Pass > plan.Halvings) // The ones before are what is in the target
                    {
                        pictures++;
                        ref readonly var picture = ref plan.Passes[pass.First.Pass].Step; // It can have larger pixels itself
                        Assert.IsTrue(picture.Pixels.Left <= pass.TileArea.Left && picture.Pixels.Right << picture.HalvingsX >= pass.TileArea.Right, $"{width}, {filter.Input}: {picture.Pixels} of {pass.TileArea}");
                    }
                }
            }
        }

        Assert.AreEqual(2 * 2, pictures); // With the largest area, the pixels are so large that there is no blur

        // A long chain of colors has a picture of its own.
        LayerFilter chain = gray;
        for (var i = 0; i < 40; i++)
        {
            chain = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.99)) { Input = chain, BlendSpace = i % 2 == 0 ? BlendSpace.Linear : BlendSpace.EncodedSrgb };
        }
        Assert.IsTrue(TryBuildBackdrop(plan, new BlurFilter(2) { Edges = ImageTile.Repeat, Input = chain }, new(0, 0, 20_000, 8), drawn, drawn, Matrix3x2F64.Identity, s_limits));
        Assert.IsGreaterThan(0, plan.Halvings);
    }

    /// <summary>A blur can be so large that the whole filter has larger pixels. What is below is halved for that, but not what only repeats its edges.</summary>
    [TestMethod]
    [DataRow(ImageTile.None)]
    [DataRow(ImageTile.Clamp)]
    [DataRow(ImageTile.Repeat)]
    [DataRow(ImageTile.Mirror)]
    public void AHugeBlurOfABackdrop_HalvesOnlyTheTarget(ImageTile edges)
    {
        var plan = new FilterPlan();
        Assert.IsTrue(TryBuildBackdrop(plan, new BlurFilter(20_000) { Edges = edges }, new(-100_000, -100_000, 100_000, 100_000), s_view, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsGreaterThan(2, plan.Halvings);
        Assert.AreEqual(s_view, plan.FirstStep.Pixels);
        for (var i = 1; i <= plan.Halvings; i++)
        {
            ref readonly var pass = ref plan.Passes[i];
            Assert.AreEqual((FilterStepKind.Halve, true), (pass.Step.Kind, pass.Step.RepeatsEdge));
            Assert.IsTrue(pass.Step.Pixels.Width <= (600 >> i) + 5 && pass.Step.Pixels.Height <= (400 >> i) + 5, $"{pass.Step.Pixels}");
        }
    }

    /// <summary>Because of the backdrop in one of them, both pictures have all pixels that one of them needs, whatever a region cuts. These decide how large a pixel is.</summary>
    [TestMethod]
    public void PicturesFarFromEachOther_FitIntoATexture()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8256, 16), Colors.Red);
        recorder.DrawBackdrop(new RectF64(0, 0, 8, 8), new Backdrop { Blur = 2 });
        var far = new PictureFilter(recorder.Finish()) { Region = new(8192, 0, 8256, 16) };
        recorder.FillRect(new(0, 0, 8, 16), Colors.Blue);
        var filter = new MergeFilter(new PictureFilter(recorder.Finish()), new OffsetFilter(new(-8192, 0)) { Input = far });
        var plan = new FilterPlan();
        Rect32 view = new(0, 0, 64, 16);
        Assert.IsTrue(TryBuild(plan, filter, view, view, Matrix3x2F64.Identity, new(view.Size, FilterPlan.MinMaxPixels, 4096)));
        Assert.IsGreaterThan(0, plan.Halvings);
        var count = 0;
        foreach (ref readonly var pass in plan.Passes)
        {
            if (pass.Step.Kind == FilterStepKind.Picture)
            {
                Assert.AreEqual(Rect32.Intersect(pass.Needed, pass.Area), pass.Step.Pixels);
                count++;
            }
        }
        Assert.AreEqual(2, count);
    }

    /// <summary>If nothing was drawn in the content, only what a step makes itself is left.</summary>
    [TestMethod]
    public void WithoutAContent_OnlyAFillIsLeft()
    {
        var plan = new FilterPlan();
        var blur = new BlurFilter(4);
        Assert.IsTrue(TryBuild(plan, blur, s_content, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsTrue(plan.ReadsContent);
        Assert.IsFalse(plan.TryLeaveOutContent(blur.Graph, blur.Graph.Numbers));

        var shadow = new DropShadowFilter(new(300, 0), 0, Colors.Black) { Input = new ColorMatrixFilter(s_fill) };
        Assert.IsTrue(TryBuildBackdrop(plan, shadow, new(100, 50, 300, 200), s_view, s_view, Matrix3x2F64.Identity, s_limits));
        var (kinds, pixels) = (GetKinds(plan), plan.LastStep.Pixels);
        Assert.IsTrue(plan.ReadsContent);
        Assert.IsTrue(plan.TryLeaveOutContent(shadow.Graph, shadow.Graph.Numbers));
        Assert.IsFalse(plan.ReadsContent);
        Assert.AreEqual((kinds, pixels), (GetKinds(plan), plan.LastStep.Pixels));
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
        Assert.AreEqual(new Size32(600 + 2 * reach, 400 + 2 * reach), plan.ContentView.Size);

        // A picture that moves is as large as before, however far away it was. With two of them, or a shadow, what is between them counts once.
        foreach (var (filter, size) in (ReadOnlySpan<(LayerFilter, Size32)>)[
            (new OffsetFilter(new(-(1 << 25), 1 << 25)) { Input = fill }, new(600, 400)), (new MergeFilter(fill, new OffsetFilter(new(50, -30)) { Input = fill }), new(650, 430)),
            (new DropShadowFilter(new(50, 0), 12, Colors.Black) { Input = fill }, new(650 + reach, 400 + 2 * reach))])
        {
            Assert.IsTrue(TryBuild(plan, filter, everything, s_view, Matrix3x2F64.Identity, s_limits));
            Assert.AreEqual((0, size), (plan.Halvings, plan.ContentView.Size), $"{filter}");
        }

        // With a larger blur, the whole filter is halved. The view is as much smaller.
        Assert.IsTrue(TryBuild(plan, new BlurFilter(1e5) { Input = fill }, everything, s_view, Matrix3x2F64.Identity, s_limits));
        Assert.IsGreaterThan(4, plan.Halvings);
        Assert.IsLessThan(2 * FilterPlan.MinMaxPixels, (long)plan.ContentView.Size.Width * plan.ContentView.Size.Height);
    }

    /// <summary>A pixel of a layer can be larger than the area of its backdrop. Beside this area, nothing is drawn for it.</summary>
    [TestMethod]
    [DataRow(ImageTile.None)]
    [DataRow(ImageTile.Clamp)]
    [DataRow(ImageTile.Repeat)]
    [DataRow(ImageTile.Mirror)]
    public void ALargePixelOfALayer_NeedsOnlyTheAreaOfItsBackdrop(ImageTile edges)
    {
        var plan = new FilterPlan();
        var filter = new BlurFilter(27) { Edges = edges, Input = new ColorMatrixFilter(s_fill) };
        Assert.IsTrue(TryBuildBackdrop(plan, filter, new(127, 14, 139, 51), new(0, 0, 600, 400), new(0, 0, 1 << 14, 1 << 14), Matrix3x2F64.Identity, s_limits, (14, 14)));
        Assert.AreEqual((14, 14), (plan.LastStep.HalvingsX, plan.LastStep.HalvingsY));
        var largest = 37 + 4 * BlurFormula.GetReach(13.5);
        foreach (ref readonly var pass in plan.Passes)
        {
            Assert.IsTrue(pass.Step.Pixels.Width <= largest && pass.Step.Pixels.Height <= largest, $"{pass.Step.Kind} with {pass.Step.Pixels}");
        }
    }

    [TestMethod]
    public void AnyNumbers_GivePassesOfABackdropWithALimit()
    {
        var random = new RandomNumbers(9);
        var plan = new FilterPlan();
        var visibleCount = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var target = new Size32(1 + random.NextInt(i % 10 == 0 ? 16384 : 300), 1 + random.NextInt(i % 10 == 0 ? 16384 : 300));
            var (drawn, visible) = (CreateRect(target), CreateRect(target));
            var bounds = i % 2 == 0
                ? RectF64.FromPoints(new(random.NextFinite(), random.NextFinite()), new(random.NextFinite(), random.NextFinite()))
                : RectF64.FromPoints(new(random.Next(-500, 500), random.Next(-500, 500)), new(random.Next(-500, 500), random.Next(-500, 500)));
            var matrix = i % 3 == 0 ? new(random.NextFinite(), random.NextFinite(), random.NextFinite(), random.NextFinite(), 0, 0)
                : new Matrix3x2F64(random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), random.Next(-3, 3), 0, 0);
            var limits = new FilterLimits(target, Math.Max(2L * target.Width * target.Height, FilterPlan.MinMaxPixels), 16384);
            LayerFilter filter = i % 4 == 0
                ? new BlurFilter(new SizeF64(random.NextFinite(), random.NextFinite())) { Edges = (ImageTile)random.NextInt(4) }
                : i % 4 == 1 ? RandomFilters.CreateGraph(() => random.Next(0, 1), maxSteps: 12, maxBlur: 100, maxOffset: 200, new(-500, -500, 500, 500), new(1, 1))
                : RandomFilters.Create(() => random.Next(0, 1), maxSteps: 6, maxBlur: 100, maxOffset: 200);
            var (area, halvings) = (FilterPlan.GetAreaOfBackdrop(bounds), i % 5 == 0 ? (random.NextInt(4), random.NextInt(4)) : (0, 0));
            if (!TryBuildBackdrop(plan, filter, area, drawn, visible, matrix, limits, halvings, isEncoded: i % 7 < 3))
            {
                continue;
            }
            visibleCount++;
            Assert.IsLessThan(10 * 25 + 30, plan.Passes.Length);
            Assert.IsTrue(!plan.ReadsContent || Rect32.Intersect(area, drawn).Contains(plan.FirstStep.Pixels), $"{plan.FirstStep.Pixels} of {area} in {drawn}");
            for (var j = 0; j < plan.Passes.Length; j++)
            {
                ref readonly var pass = ref plan.Passes[j];
                var pixels = pass.Step.Pixels;
                Assert.IsTrue(j == 0 || pixels.IsEmpty || pixels is { Width: <= 16384, Height: <= 16384 }, $"{pixels} for {target}");
                Assert.IsLessThanOrEqualTo(2 * limits.MaxPixels, pixels.IsEmpty ? 0 : (long)pixels.Width * pixels.Height, $"Graph {i}: {pass.Step.Kind} {j} with {pixels} for {target}, {plan.Halvings} halvings");
                Assert.AreEqual(j == 0, pass.Step.Kind == FilterStepKind.Content);
                CheckReads(plan, j);
            }
            Assert.IsTrue(plan.LastStep.HalvingsX >= halvings.Item1 && plan.LastStep.HalvingsY >= halvings.Item2);
            Assert.AreNotEqual(0, plan.Result);
        }
        Assert.IsGreaterThan(2000, visibleCount);

        Rect32 CreateRect(Size32 target)
        {
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            return new(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
        }
    }

    /// <summary>A part of a frame has the same passes as the whole one, and reads nothing beyond the reach that a renderer knows before.</summary>
    [TestMethod]
    [DataRow(BlurQuality.Exact)]
    [DataRow(BlurQuality.Fast)]
    public void PassesOfABackdrop_DoNotDependOnWhatIsVisible(BlurQuality quality)
    {
        var random = new RandomNumbers(10);
        var (whole, part, count) = (new FilterPlan(), new FilterPlan(), 0);
        for (var i = 0; i < 5000; i++)
        {
            var target = new Size32(200 + random.NextInt(2000), 200 + random.NextInt(2000));
            var (limits, all) = (new FilterLimits(target, 2L * target.Width * target.Height, 16384), new Rect32(0, 0, target.Width, target.Height));
            var bounds = RectF64.FromPoints(new(random.Next(-9000, 100), random.Next(-9000, 100)), new(random.Next(200, 9000), random.Next(200, 9000)));
            var (left, top) = (random.NextInt(target.Width), random.NextInt(target.Height));
            var visible = new Rect32(left, top, left + 1 + random.NextInt(target.Width - left), top + 1 + random.NextInt(target.Height - top));
            var matrix = i % 3 == 0 ? Matrix3x2F64.CreateRotation(random.Next(-3, 3)) : Matrix3x2F64.CreateScale(random.Next(0.2, 3));
            var filter = i % 2 == 0 ? RandomFilters.Create(() => random.Next(0, 1), maxSteps: 4, maxBlur: 300, maxOffset: 200)
                : RandomFilters.CreateGraph(() => random.Next(0, 1), maxSteps: 8, maxBlur: 100, maxOffset: 200, new(-300, -300, 2300, 2300), new(1, 1));
            var area = FilterPlan.GetAreaOfBackdrop(bounds);
            var isSeen = TryBuildBackdrop(whole, filter, area, all, all, matrix, limits, quality: quality);
            if (!TryBuildBackdrop(part, filter, area, all, visible, matrix, limits, quality: quality))
            {
                Assert.IsTrue(isSeen || i % 2 == 1);
                continue;
            }
            Assert.IsTrue(isSeen);
            count++;
            Assert.AreEqual((whole.Halvings, whole.Result, GetKinds(whole)), (part.Halvings, part.Result, GetKinds(part)));
            var reach = FilterPlan.GetReachOfBackdrop(filter.Graph, filter.Graph.Numbers, matrix, bounds, quality);
            var needed = new Rect32(visible.Left - reach.Width, visible.Top - reach.Height, visible.Right + reach.Width, visible.Bottom + reach.Height);
            Assert.IsTrue(!part.ReadsContent || needed.Contains(part.FirstStep.Pixels), $"Graph {i}: {part.FirstStep.Pixels} for {visible}, which reaches {reach}");
        }
        Assert.IsGreaterThan(3500, count);
    }

    /// <summary>The area of a backdrop has whole pixels. One column more can be what makes all of its pixels larger.</summary>
    [TestMethod]
    public void TheReachOfABackdrop_CountsWholePixels()
    {
        var plan = new FilterPlan();
        var filter = new MergeFilter(LayerFilter.Source, new OffsetFilter(new(0, 512)));
        var (bounds, target) = (new RectF64(0.25, 0, 2040.25, 1022), new Rect32(0, 0, 2048, 512));
        Assert.IsTrue(TryBuildBackdrop(plan, filter, FilterPlan.GetAreaOfBackdrop(bounds), target, target, Matrix3x2F64.Identity, new(new Size32(2048, 512), FilterPlan.MinMaxPixels, 16384)));
        Assert.AreEqual(1, plan.Halvings);
        Assert.IsGreaterThanOrEqualTo(3, FilterPlan.GetReachOfBackdrop(filter.Graph, filter.Graph.Numbers, Matrix3x2F64.Identity, bounds).Width);
    }

    [TestMethod]
    public void AnEmptyRegion_StaysEmptyIfItIsSlanted()
    {
        var plan = new FilterPlan();
        var slanted = new Matrix3x2F64(1, 0, 1, 1, 0, 0);
        foreach (var (region, isVisible) in ((RectF64, bool)[])[(new(10, 0, 10, 20), false), (new(10, 0, 11, 20), true)])
        {
            var flood = new FloodFilter(Colors.Red) { Region = region };
            Assert.AreEqual(isVisible, TryBuildBackdrop(plan, flood, s_view, s_view, s_view, slanted, s_limits), $"{region}");
        }
    }

    // What a pass reads comes before it, and stays until then. Only a program can read nothing, if a step makes all of its colors.
    private static void CheckReads(FilterPlan plan, int index)
    {
        ref readonly var pass = ref plan.Passes[index];
        Assert.IsTrue(pass.First.Pass < index && pass.Second.Pass < index && (index == 0 || pass.First.Pass >= 0 || pass.Step.Kind == FilterStepKind.Points));
        foreach (var read in (ReadOnlySpan<FilterRead>)[pass.First, pass.Second])
        {
            Assert.IsTrue(read.Pass < 0 || pass.Step.Pixels.IsEmpty || plan.Passes[read.Pass].LastReader >= index);
        }
    }

    // The kinds of the steps with their numbers.
    private static string GetText(LayerFilter filter)
    {
        var (graph, text) = (filter.Graph, new StringBuilder());
        for (var i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            var numbers = FilterGraph.GetNumbers(node, graph.Numbers)[..node.Step.NumberCount].ToArray().Select(static number => number.ToString("G4", CultureInfo.InvariantCulture));
            text.Append(CultureInfo.InvariantCulture, $"{i} {node.Kind}({string.Join(' ', numbers)}) {node.Edges} of [{string.Join(' ', graph.GetInputs(node).ToArray())}]");
            text.Append(CultureInfo.InvariantCulture, $"{(node.HasRegion ? $" in {FilterGraph.GetRegion(node, graph.Numbers)}" : "")}; ");
        }
        return text.ToString();
    }

    /// <summary>The axes of a layer can be almost parallel. Then a few pixels of the target touch very many of the layer, and a color without an end has all of them.</summary>
    [TestMethod]
    public void ASlantedResultWithoutAnEnd_HasALimit()
    {
        var (plan, target) = (new FilterPlan(), new Size32(300, 200));
        var limits = new FilterLimits(target, FilterPlan.MinMaxPixels, 16384);
        var fill = new ColorMatrixFilter(new([1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0.5])) { Input = new CropFilter(new(0, 0, 10, 10)) };
        foreach (var slant in (ReadOnlySpan<double>)[1, 10, 100, 1e3, 1e4, 1e5])
        {
            // As the recorder does it, the content covers all that can be seen
            var matrix = new Matrix3x2F64(1, 1, 1, 1 + 1 / slant, 0, 0);
            Assert.IsTrue(matrix.TryInvert(out var inverse));
            var bounds = inverse.TransformBounds(new RectF64(0, 0, target.Width, target.Height));
            foreach (var visible in (ReadOnlySpan<Rect32>)[new(0, 0, target.Width, target.Height), new(147, 1, 149, 3)])
            {
                Assert.IsTrue(TryBuild(plan, fill, bounds, visible, matrix, limits));
                Assert.IsTrue(plan.Passes[plan.Result].IsTurned);
                foreach (ref readonly var pass in plan.Passes)
                {
                    Assert.IsLessThanOrEqualTo(2 * limits.MaxPixels, (long)pass.Step.Pixels.Width * pass.Step.Pixels.Height, $"{slant}, {pass.Step.Kind} with {pass.Step.Pixels} and {plan.Halvings} halvings");
                }
                Assert.IsTrue(plan.LastStep.Pixels.Width << plan.Halvings >= visible.Width && plan.LastStep.Pixels.Height << plan.Halvings >= visible.Height, $"{slant}");
            }
        }
    }

    /// <summary>What a clip in the content shows beside the bounds depends on the pixels in which the content is drawn, and these are not always the ones of the target.</summary>
    [TestMethod]
    public void TheRoomForClips_IsTheOneOfThePixelsOfTheContent()
    {
        var plan = new FilterPlan();
        var (matrix, everything) = (Matrix3x2F64.CreateRotation(0.5), new Rect32(-8192, -8192, 8192, 8192));
        LayerFilter colors = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)), crop = new CropFilter(new(-1e4, -1e4, 1e4, 1e4));
        foreach (var length in (ReadOnlySpan<double>)[19.5, 4999.5])
        {
            var bounds = new RectF64(0.5, 0.5, length, length);
            var limits = new FilterLimits(everything.Size, FilterPlan.MinMaxPixels, FilterPlan.MinMaxLength);
            Assert.IsTrue(TryBuild(plan, colors, bounds, everything, matrix, limits));
            Assert.AreEqual(length > 20, plan.Halvings > 0);
            var toPixels = matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -plan.Halvings));
            Assert.AreEqual(toPixels.TransformBounds(bounds).RoundOut(), plan.Passes[0].Step.Pixels);
            Assert.IsTrue(TryBuild(plan, colors, bounds, everything, matrix, limits, clipReach: ClipReach.OfClip));
            Assert.AreEqual(ClipReach.OfClip.GetPixels(bounds, toPixels).RoundOut(), plan.Passes[0].Step.Pixels);

            // A region is upright in the space of the layer, so its content is too. Then a clip shows nothing beside the bounds.
            Assert.IsTrue(TryBuild(plan, crop, bounds, everything, matrix, limits));
            var pixels = plan.Passes[0].Step.Pixels;
            Assert.IsTrue(TryBuild(plan, crop, bounds, everything, matrix, limits, clipReach: ClipReach.OfClip));
            Assert.IsTrue(plan.Passes[plan.Result].IsTurned);
            Assert.AreEqual(pixels, plan.Passes[0].Step.Pixels);
        }
    }

    private static string GetKinds(FilterPlan plan) => string.Join(", ", plan.Passes.ToArray().Select(static pass => pass.Step.Kind));

    private static bool TryBuild(FilterPlan plan, LayerFilter filter, RectF64 bounds, Rect32 visible, in Matrix3x2F64 matrix, in FilterLimits limits, PictureEffects effects = PictureEffects.None, bool isEncoded = false, bool canTurn = true, Rect32? seen = null, ClipReach clipReach = default, BlurQuality quality = BlurQuality.Exact)
        => plan.TryBuild(filter.Graph, filter.Graph.Numbers, bounds, clipReach, effects, visible, seen ?? visible, matrix, canTurn, limits, isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear, isClipped: true, quality);

    private static bool TryBuildBackdrop(FilterPlan plan, LayerFilter filter, Rect32 area, Rect32 drawn, Rect32 visible, in Matrix3x2F64 matrix, in FilterLimits limits, (int, int) halvings = default, bool isEncoded = false, BlurQuality quality = BlurQuality.Exact)
        => plan.TryBuildBackdrop(filter.Graph, filter.Graph.Numbers, area, drawn, visible, halvings, matrix, limits, isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear, isClipped: true, quality);
}
