// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Planes;

/// <summary>Tests for <see cref="PlaneMath"/>: visible page box, content-grid alignment, whole-pixel scale, <see cref="ClipReach"/>, inverse homography, and degenerates.</summary>
[TestClass]
public sealed class PlaneMathTests
{
    [TestMethod]
    public void WholePixelAlignment_EndsContentAndPolygonOnExactIntegers()
    {
        var content = new RectF64(10.25, 20.75, 110.55, 71.45); // Width = 100.3, Height = 50.7
        var target = new RectF64(0, 0, 400, 400);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        Assert.IsTrue(PlaneMath.TryPlanPage(
            content, default, Matrix4x4F64.CreateTranslation(50, 50, 0), default,
            target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            verts, out var count, out var plan));

        Assert.AreEqual(4, count);
        Assert.AreEqual(101, plan.PageWidth);
        Assert.AreEqual(51, plan.PageHeight);
        Assert.AreEqual(0L, plan.GridOffsetX);
        Assert.AreEqual(0L, plan.GridOffsetY);
        Assert.IsFalse(plan.IsScaleReduced);

        // Both corners of content map to exact integer pixels [0, PageWidth] x [0, PageHeight].
        var topLeft = plan.ContentToPage.Transform(new PointF64(content.Left, content.Top));
        var bottomRight = plan.ContentToPage.Transform(new PointF64(content.Right, content.Bottom));
        Assert.AreEqual(0.0, topLeft.X, 1e-12);
        Assert.AreEqual(0.0, topLeft.Y, 1e-12);
        Assert.AreEqual(plan.PageWidth, bottomRight.X, 1e-12);
        Assert.AreEqual(plan.PageHeight, bottomRight.Y, 1e-12);
    }

    [TestMethod]
    public void TallPlane_RendersOnlyVisibleBox_AndLocksGridToPowerOfTwo()
    {
        // A 10,000-unit tall plane tilted in perspective: only a small slice fits in a 400x400 target.
        var tallContent = new RectF64(0, 0, 200, 10_000);
        var target = new RectF64(0, 0, 400, 400);
        var perspective = Matrix4x4F64.CreatePerspective(600);
        var toCenter = Matrix4x4F64.CreateTranslation(200, 200, 0);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        PlanePagePlan? prevPlan = null;
        for (var scroll = 1000.0; scroll <= 1020.0; scroll += 3.7)
        {
            var m = Matrix4x4F64.CreateTranslation(-100, -scroll, 0)
                * Matrix4x4F64.CreateRotationX(0.45)
                * perspective * toCenter;
            Assert.IsTrue(PlaneMath.TryPlanPage(
                tallContent, default, m, new PlaneOptions { Scale = 2.0 },
                target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
                verts, out _, out var plan));

            // Page stays compact (well below 10,000 * 2 = 20,000 high) and is NOT reduced.
            Assert.IsFalse(plan.IsScaleReduced);
            Assert.IsLessThan(2000, plan.PageHeight);
            Assert.AreEqual(400, plan.PageWidth);

            // Grid offset is locked to a multiple of 2^MaxLevel from the content origin so moving the slice does not shake text/mipmaps.
            var step = 1L << plan.MaxLevel;
            Assert.AreEqual(0L, plan.GridOffsetX % step);
            Assert.AreEqual(0L, plan.GridOffsetY % step);

            // Fixed scale stays identical across scroll frames.
            if (prevPlan is { } prev)
            {
                Assert.AreEqual(prev.ScaleX, plan.ScaleX, 1e-15);
                Assert.AreEqual(prev.ScaleY, plan.ScaleY, 1e-15);
            }
            prevPlan = plan;
        }
    }

    [TestMethod]
    public void InverseHomographyAndJacobian_MatchExactTransformAndFiniteDifferences()
    {
        var content = new RectF64(-80, -60, 80, 60);
        var target = new RectF64(0, 0, 320, 240);
        var m = Matrix4x4F64.CreateRotation(0.3, 0.8, -0.2, 0.7)
            * Matrix4x4F64.CreateTranslation(15, -10, -40)
            * Matrix4x4F64.CreatePerspective(350)
            * Matrix4x4F64.CreateTranslation(160, 120, 0);

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryPlanPage(
            content, default, m, default, target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            verts, out var count, out var plan));

        double cx = 0, cy = 0;
        for (var i = 0; i < count; i++) { cx += verts[i].X; cy += verts[i].Y; }
        cx /= count; cy /= count;

        Assert.IsTrue(PlaneMath.TryComputeInverseHomography(plan.PageToLocal, m, Math.Floor(cx - 20), Math.Floor(cy - 20), cx, cy, out var h));

        // Sample interior points and verify round-trip page -> target -> page and analytic derivatives vs central differences.
        for (var ty = cy - 10; ty <= cy + 10; ty += 5)
        {
            for (var tx = cx - 10; tx <= cx + 10; tx += 5)
            {
                EvalH(h, tx, ty, out var pu, out var pv, out var qw, out var dpuDx, out var dpvDx, out var dpuDy, out var dpvDy);
                Assert.IsGreaterThan(0.0, qw);

                // Round-trip page pixel -> local -> target pixel must recover (tx, ty).
                var local = plan.PageToLocal.Transform(new PointF64(pu, pv));
                var (hx, hy, _, hw) = m.Transform(local);
                Assert.AreEqual(tx, hx / hw, 1e-3);
                Assert.AreEqual(ty, hy / hw, 1e-3);

                // Analytic derivatives match central finite differences.
                const double eps = 1e-2;
                EvalH(h, tx + eps, ty, out var puXp, out var pvXp, out _, out _, out _, out _, out _);
                EvalH(h, tx - eps, ty, out var puXm, out var pvXm, out _, out _, out _, out _, out _);
                EvalH(h, tx, ty + eps, out var puYp, out var pvYp, out _, out _, out _, out _, out _);
                EvalH(h, tx, ty - eps, out var puYm, out var pvYm, out _, out _, out _, out _, out _);

                Assert.AreEqual((puXp - puXm) / (2 * eps), dpuDx, 1e-3);
                Assert.AreEqual((pvXp - pvXm) / (2 * eps), dpvDx, 1e-3);
                Assert.AreEqual((puYp - puYm) / (2 * eps), dpuDy, 1e-3);
                Assert.AreEqual((pvYp - pvYm) / (2 * eps), dpvDy, 1e-3);
            }
        }

        static void EvalH(in PlaneHomography h, double x, double y, out double pu, out double pv, out double qw,
            out double dpuDx, out double dpvDx, out double dpuDy, out double dpvDy)
        {
            var dx = x - h.OriginX;
            var dy = y - h.OriginY;
            var qu = h.H00 * dx + h.H10 * dy + h.H20;
            var qv = h.H01 * dx + h.H11 * dy + h.H21;
            qw = h.H02 * dx + h.H12 * dy + h.H22;
            pu = qu / qw;
            pv = qv / qw;
            dpuDx = (h.H00 - pu * h.H02) / qw;
            dpvDx = (h.H01 - pv * h.H02) / qw;
            dpuDy = (h.H10 - pu * h.H12) / qw;
            dpvDy = (h.H11 - pv * h.H12) / qw;
        }
    }

    [TestMethod]
    public void ComputeLod_MatchesImageLevelsRule()
    {
        var size = new Size32(256, 256);
        var levels = ImageLevels.GetCount(size, isShared: false);
        RectF64 all = new Rect32(Point32.Zero, size);
        foreach (var rho in new[] { 0.5f, 1.0f, 1.4f, 1.4142135f, 2.0f, 4.0f, 6.0f, 32.0f, 1000.0f })
        {
            var expected = (float)ImageLevels.GetLevel(size, levels, all, rho, isAligned: false);
            var actual = PlaneMath.ComputeLod(rho, levels - 1);
            Assert.AreEqual(expected, actual, 1e-5f, $"rho={rho}");
        }
    }

    [TestMethod]
    public void ClipReachAndCapsAndDegenerates_AreHandledWithoutAllocation()
    {
        var target = new RectF64(0, 0, 200, 200);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // Turned ClipReach expands effective content bounds.
        var turnedReach = new ClipReach(1, 1, 1, 1);
        Assert.IsTrue(PlaneMath.TryPlanPage(
            new RectF64(10, 10, 50, 50), turnedReach, Matrix4x4F64.Identity, default,
            target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out _, out var reachPlan));
        Assert.IsLessThan(10.0, reachPlan.ContentBounds.Left);
        Assert.IsGreaterThan(50.0, reachPlan.ContentBounds.Right);

        // Tight maxSide / maxPixels cap scales down proportionally and reports IsScaleReduced.
        Assert.IsTrue(PlaneMath.TryPlanPage(
            new RectF64(0, 0, 100, 100), default, Matrix4x4F64.Identity, new PlaneOptions { Scale = 4.0 },
            target, maxSide: 64, maxPixels: 2048, verts, out _, out var capped));
        Assert.IsTrue(capped.IsScaleReduced);
        Assert.IsLessThanOrEqualTo(64, capped.PageWidth);
        Assert.IsLessThanOrEqualTo(64, capped.PageHeight);
        Assert.IsLessThanOrEqualTo(2048L, (long)capped.PageWidth * capped.PageHeight);

        // NaN, infinity, singular, empty, and behind-viewer inputs return false cleanly.
        var nanMatrix = new Matrix4x4F64(double.NaN, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
        Assert.IsFalse(PlaneMath.TryPlanPage(new RectF64(0, 0, 10, 10), default, nanMatrix, default, target, 1024, 1024 * 1024, verts, out _, out _));
        Assert.IsFalse(PlaneMath.TryPlanPage(RectF64.Empty, default, Matrix4x4F64.Identity, default, target, 1024, 1024 * 1024, verts, out _, out _));

        // Crossing w = 0 returns the fallback rectangle in GetProjectedBounds.
        var crossingW = Matrix4x4F64.CreateTranslation(-40, -32, 0)
            * Matrix4x4F64.CreateRotationY(-1.2)
            * Matrix4x4F64.CreateTranslation(0, 0, 20)
            * Matrix4x4F64.CreatePerspective(30, new(32, 32))
            * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var fallback = new RectF64(-1e20, -1e20, 1e20, 1e20);
        Assert.AreEqual(fallback, PlaneMath.GetProjectedBounds(new RectF64(0, 0, 80, 64), crossingW, fallback));

        // Zero managed allocations in steady state.
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(500) * Matrix4x4F64.CreateTranslation(100, 100, 0);
        var card = new RectF64(-60, -40, 60, 40);
        PlaneMath.TryPlanPage(card, default, m, default, target, 4096, PlaneMath.MaxPagePixels, verts, out _, out var warm);
        PlaneMath.TryComputeInverseHomography(warm.PageToLocal, m, 0, 0, 100, 100, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 50; i++)
        {
            PlaneMath.TryPlanPage(card, default, m, default, target, 4096, PlaneMath.MaxPagePixels, verts, out _, out var p);
            PlaneMath.TryComputeInverseHomography(p.PageToLocal, m, 0, 0, 100, 100, out _);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
