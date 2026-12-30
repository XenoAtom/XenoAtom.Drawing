// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests how the threads share the rows of a filter. The tests of the pictures compare the pixels.</summary>
[TestClass]
public sealed class BlurRowsTests
{
    /// <summary>
    /// What lies below a layer ends at the edge of the target, and its last pixels go on there. A picture that ends at the area of a backdrop has nothing there. In
    /// both cases, a step can have pixels beside all of its source.
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATargetBesideItsSource_KnowsWhatIsThere(bool repeatsEdge)
    {
        const int size = 12, pad = 40;
        var random = new RandomNumbers(3);
        var small = CreateSurface(new(0, 0, size, size));
        var large = CreateSurface(new(-pad, -pad, size + pad, size + pad));
        for (var y = 0; y < size; y++)
        {
            foreach (ref var color in small.GetRow(y))
            {
                color = new((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), 1);
            }
        }
        for (var y = -pad; y < size + pad; y++)
        {
            for (var x = -pad; x < size + pad; x++)
            {
                var isBeside = x is < 0 or >= size || y is < 0 or >= size;
                large.GetRow(y)[x + pad] = isBeside && !repeatsEdge ? default : small.GetRow(Math.Clamp(y, 0, size - 1))[Math.Clamp(x, 0, size - 1)];
            }
        }
        var kernels = new BlurKernels();
        var paints = new PaintTable(1 << 20, new());
        paints.Begin(BlendSpace.Linear, isClipped: true, bits: 0);
        var before = new FilterStep { Kind = FilterStepKind.Content, RepeatsEdge = repeatsEdge };
        foreach (var blur in (BlurPass[])[new(3, 0), new(3, 0.4), new(3, -1), new(5, -0.75) { PairsTaps = true }, new(9, 0.5) { PairsTaps = true }])
        {
            foreach (var kind in (FilterStepKind[])[FilterStepKind.BlurRows, FilterStepKind.BlurColumns])
            {
                Check(new() { Kind = kind, Blur = blur });
            }
        }
        foreach (var fast in new[] { false, true })
        {
            Check(new() { Kind = FilterStepKind.Halve, HalvingsX = 1, IsFast = fast });
            Check(new() { Kind = FilterStepKind.Halve, HalvingsY = 1, IsFast = fast });
            Check(new() { Kind = FilterStepKind.Halve, HalvingsX = 1, HalvingsY = 1, IsFast = fast });
        }

        Vector4 Read(float x, float y)
        {
            var (left, top) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
            var (u, v) = (x - left, y - top);
            var first = large.GetRow(top);
            var second = large.GetRow(top + 1);
            return Vector4.Lerp(Vector4.Lerp(first[left + pad], first[left + pad + 1], u), Vector4.Lerp(second[left + pad], second[left + pad + 1], u), v);
        }

        void Check(FilterStep step)
        {
            foreach (var pixels in (Rect32[])[new(2, 3, 5, 6), new(-9, 2, 4, 7), new(4, 3, 15, 5), new(-6, -5, 15, 16), new(-12, 1, -3, 4), new(14, 2, 18, 6), new(3, -12, 6, -8), new(13, 14, 15, 17)])
            {
                var (expected, actual) = (CreateSurface(pixels), CreateSurface(pixels));
                if (step.Blur.Slope == 0)
                {
                    kernels.Draw(step, before, large, expected, pixels.Top, pixels.Bottom);
                }
                else
                {
                    // Read the padded picture one pixel at a time with the offsets sent to the shader.
                    var (first, count) = paints.AddTaps(step);
                    foreach (var tap in paints.Stops.AsSpan().Slice(first, count))
                    {
                        var offset = tap.Color;
                        for (var y = pixels.Top; y < pixels.Bottom; y++)
                        {
                            var row = expected.GetRow(y);
                            for (var x = pixels.Left; x < pixels.Right; x++)
                            {
                                row[x - pixels.Left] += (Read(x + offset.X, y + offset.Y) + Read(x - offset.X, y - offset.Y)) * offset.Z;
                            }
                        }
                    }
                }
                kernels.Draw(step, before, small, actual, pixels.Top, pixels.Bottom);
                for (var y = pixels.Top; y < pixels.Bottom; y++)
                {
                    for (var x = 0; x < pixels.Width; x++)
                    {
                        Assert.IsLessThan(1e-6f, Vector4.Distance(expected.GetRow(y)[x], actual.GetRow(y)[x]), $"{step.Kind}, {step.HalvingsX}, {step.HalvingsY}, slope {step.Blur.Slope}, {pixels}, pixel {x}, {y}");
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SlantedOffsets_CanSpanMoreThanAnInt(bool repeatsEdge)
    {
        var kernels = new BlurKernels();
        var before = new FilterStep { RepeatsEdge = repeatsEdge };
        foreach (var left in new[] { int.MinValue, int.MaxValue - 2 })
        {
            var source = CreateSurface(new(left, 0, left + 2, 1));
            source.GetRow(0)[0] = Vector4.UnitX;
            source.GetRow(0)[1] = Vector4.UnitY;
            var x = left == int.MinValue ? int.MaxValue - 1 : int.MinValue;
            var target = CreateSurface(new(x, 0, x + 1, 1));
            foreach (var kind in new[] { FilterStepKind.BlurRows, FilterStepKind.BlurColumns })
            {
                kernels.Draw(new FilterStep { Kind = kind, Blur = new(5, -0.75) { PairsTaps = true } }, before, source, target, 0, 1);
                var expected = repeatsEdge ? source.GetRow(0)[left < x ? 1 : 0] : default;
                Assert.IsLessThan(1e-6f, Vector4.Distance(expected, target.GetRow(0)[0]));
            }
        }
    }

    [TestMethod]
    public void FastBlur_DoesNotAddItsPlacesToTheNextPassStatistics()
    {
        var kernels = new FilterKernels();
        var plain = Draw(LayerFilter.Source);
        Assert.IsGreaterThan(plain, Draw(new BlurFilter(16) { Quality = BlurQuality.Fast }));
        Assert.AreEqual(plain, Draw(LayerFilter.Source));

        long Draw(LayerFilter input)
        {
            var plan = new FilterPlan();
            var view = new Rect32(0, 0, 64, 32);
            var graph = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) { Input = input }.Graph;
            Assert.IsTrue(plan.TryBuild(graph, graph.Numbers, view, default, PictureEffects.None, view, view, Matrix3x2F64.Identity, canTurn: true,
                new(view.Size, FilterPlan.MinMaxPixels, FilterPlan.MinMaxLength), BlendSpace.Linear, isClipped: true));
            ref readonly var pass = ref plan.Passes[plan.Result];
            var source = CreateSurface(plan.Passes[pass.First.Pass].Step.Pixels);
            kernels.Draw(plan, pass, source, null, CreateSurface(pass.Step.Pixels), 0, 1);
            return kernels.TakeListSize();
        }
    }

    /// <summary>A thread that is late from a step can take rows of the next one, which asked for fewer threads and is of the other kind.</summary>
    [TestMethod]
    public void ALateThread_CanHaveRowsOfAnotherKindOfStep()
    {
        var rows = new BlurRows(costPerHelper: 1) { MaxHelpers = 8 };
        var (colors, blur) = (new FilterPlan(), new FilterPlan());
        Build(colors, new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)), 160, out var many);
        Build(blur, new BlurFilter(40), 60, out var few);
        var changed = CreateSurface(colors.Passes[1].Step.Pixels);
        var halved = CreateSurface(blur.Passes[1].Step.Pixels);
        for (var i = 0; i < 3000; i++)
        {
            rows.Draw(colors, 1, many, null, changed);
            rows.Draw(blur.Passes[1].Step, blur.Passes[0].Step, few, halved);
        }
        Assert.IsLessThan(1e-6f, Vector4.Distance(new(0.5f, 0.5f, 0.5f, 1), changed.GetRow(80)[4]));
        Assert.IsLessThan(1e-6f, Vector4.Distance(Vector4.One, halved.GetRow(15)[2]));

        static void Build(FilterPlan plan, LayerFilter filter, int height, out LightSurface content)
        {
            Assert.IsTrue(plan.TryBuild(filter.Graph, filter.Graph.Numbers, new(0, 0, 8, height), default, PictureEffects.None, new(0, 0, 8, height), new(0, 0, 8, height), Matrix3x2F64.Identity, canTurn: true,
                new(new Size32(8, height), FilterPlan.MinMaxPixels, FilterPlan.MinMaxLength), BlendSpace.Linear, isClipped: true));
            content = CreateSurface(plan.FirstStep.Pixels);
            for (var y = 0; y < height; y++)
            {
                content.GetRow(y).Fill(Vector4.One);
            }
        }
    }

    private static LightSurface CreateSurface(Rect32 pixels)
    {
        var surface = new LightSurface();
        surface.Begin(pixels, new Vector4[pixels.Width * pixels.Height], 0);
        return surface;
    }
}
