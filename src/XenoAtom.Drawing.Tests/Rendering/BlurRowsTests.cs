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
        var (small, large) = (new LightSurface(size * size), new LightSurface((size + 2 * pad) * (size + 2 * pad)));
        small.Begin(new(0, 0, size, size), default);
        large.Begin(new(-pad, -pad, size + pad, size + pad), default);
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
        var before = new FilterStep { Kind = FilterStepKind.Content, RepeatsEdge = repeatsEdge };
        foreach (var blur in (BlurPass[])[new(3, 0), new(3, 0.4)])
        {
            foreach (var kind in (FilterStepKind[])[FilterStepKind.BlurRows, FilterStepKind.BlurColumns])
            {
                Check(new() { Kind = kind, Blur = blur });
            }
        }
        Check(new() { Kind = FilterStepKind.Halve, HalvingsX = 1 });
        Check(new() { Kind = FilterStepKind.Halve, HalvingsY = 1 });
        Check(new() { Kind = FilterStepKind.Halve, HalvingsX = 1, HalvingsY = 1 });

        void Check(FilterStep step)
        {
            foreach (var pixels in (Rect32[])[new(2, 3, 5, 6), new(-9, 2, 4, 7), new(4, 3, 15, 5), new(-6, -5, 15, 16), new(-12, 1, -3, 4), new(14, 2, 18, 6), new(3, -12, 6, -8), new(13, 14, 15, 17)])
            {
                var (expected, actual) = (new LightSurface(pixels.Width * pixels.Height), new LightSurface(pixels.Width * pixels.Height));
                expected.Begin(pixels, default);
                actual.Begin(pixels, default);
                kernels.Draw(step, before, large, expected, pixels.Top, pixels.Bottom);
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

    /// <summary>A thread that is late from a step can take rows of the next one, which asked for fewer threads and is of the other kind.</summary>
    [TestMethod]
    public void ALateThread_CanHaveRowsOfAnotherKindOfStep()
    {
        var rows = new BlurRows(costPerHelper: 1) { MaxHelpers = 8 };
        var (colors, blur) = (new FilterPlan(), new FilterPlan());
        Build(colors, new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)), 160, out var many);
        Build(blur, new BlurFilter(40), 60, out var few);
        var (changed, halved) = (new LightSurface(8 * 160), new LightSurface(100 * 100));
        changed.Begin(colors.Passes[1].Step.Pixels, default);
        halved.Begin(blur.Passes[1].Step.Pixels, default);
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
            content = new(8 * height);
            content.Begin(plan.FirstStep.Pixels, default);
            for (var y = 0; y < height; y++)
            {
                content.GetRow(y).Fill(Vector4.One);
            }
        }
    }
}
