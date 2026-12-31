// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Primitives.Tests;

[TestClass]
public sealed class GeometryConsistencyTests
{
    [TestMethod]
    public void InsetsF64_IsFinite_AndDeconstruct()
    {
        var insets = new InsetsF64(1, 2, 3, 4);
        var (left, top, right, bottom) = insets;
        Assert.AreEqual((1.0, 2.0, 3.0, 4.0), (left, top, right, bottom));
        Assert.IsTrue(insets.IsFinite);
        Assert.IsFalse(new InsetsF64(double.NaN, 0, 0, 0).IsFinite);
        Assert.IsFalse(new InsetsF64(0, double.PositiveInfinity, 0, 0).IsFinite);
        Assert.IsFalse(new InsetsF64(0, 0, double.NegativeInfinity, 0).IsFinite);
        Assert.IsFalse(new InsetsF64(0, 0, 0, double.NaN).IsFinite);
    }

    [TestMethod]
    public void RoundedRectF64_IsFinite()
    {
        Assert.IsTrue(new RoundedRectF64(new RectF64(0, 0, 10, 10), 2).IsFinite);
        Assert.IsFalse(new RoundedRectF64(new RectF64(double.NaN, 0, 10, 10), 2).IsFinite);
        Assert.IsFalse(new RoundedRectF64(new RectF64(0, 0, double.PositiveInfinity, 10), 2).IsFinite);
        // Finite edges whose width/height overflows double.MaxValue allow infinite corner radii in the uniform-radius ctor.
        Assert.IsFalse(new RoundedRectF64(new RectF64(-double.MaxValue, 0, double.MaxValue, 10), new SizeF64(double.PositiveInfinity, 1)).IsFinite);
        Assert.IsFalse(new RoundedRectF64(new RectF64(-1e308, -1e308, 1e308, 1e308), new SizeF64(double.PositiveInfinity, double.PositiveInfinity)).IsFinite);
    }

    [TestMethod]
    public void Rect32_And_RectF32_Deflate_MatchInflateNegative()
    {
        var r32 = new Rect32(10, 20, 50, 80);
        Assert.AreEqual(r32.Inflate(-5), r32.Deflate(5));
        Assert.AreEqual(new Rect32(15, 25, 45, 75), r32.Deflate(5));

        var rf32 = new RectF32(10f, 20f, 50f, 80f);
        Assert.AreEqual(rf32.Inflate(-5f), rf32.Deflate(5f));
        Assert.AreEqual(new RectF32(15f, 25f, 45f, 75f), rf32.Deflate(5f));
    }
}
