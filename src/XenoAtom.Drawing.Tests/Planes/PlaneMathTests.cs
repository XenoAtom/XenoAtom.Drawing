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
        Assert.AreEqual(101, plan.ContentWidth);
        Assert.AreEqual(51, plan.ContentHeight);
        Assert.AreEqual(0L, plan.GridOffsetX);
        Assert.AreEqual(0L, plan.GridOffsetY);
        Assert.IsFalse(plan.IsScaleReduced);

        // Both corners of content map to exact integer pixels [0, ContentWidth] x [0, ContentHeight].
        var topLeft = plan.ContentToPage.Transform(new PointF64(content.Left, content.Top));
        var bottomRight = plan.ContentToPage.Transform(new PointF64(content.Right, content.Bottom));
        Assert.AreEqual(0.0, topLeft.X, 1e-12);
        Assert.AreEqual(0.0, topLeft.Y, 1e-12);
        Assert.AreEqual(plan.ContentWidth, bottomRight.X, 1e-12);
        Assert.AreEqual(plan.ContentHeight, bottomRight.Y, 1e-12);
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
                tallContent, default, m, 2.0,
                target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
                verts, out _, out var plan));

            // Page stays compact (well below 10,000 * 2 = 20,000 high) and is NOT reduced.
            Assert.IsFalse(plan.IsScaleReduced);
            Assert.IsLessThan(2000, plan.PageHeight);
            Assert.AreEqual(400, plan.PageWidth);

            // Grid offset and page size are locked to multiples of 2^MaxLevel from the content origin.
            var step = 1L << plan.MaxLevel;
            Assert.AreEqual(0L, plan.GridOffsetX % step);
            Assert.AreEqual(0L, plan.GridOffsetY % step);
            Assert.AreEqual(0L, plan.PageWidth % step);
            Assert.AreEqual(0L, plan.PageHeight % step);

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
    public void OddSizedMinifiedPlane_KeepsPowerOfTwoPageWidthAcrossEdgeScroll()
    {
        // 15-wide plane projected at half width onto a 6-wide target: scrolling across the right edge must keep PageWidth a multiple of 2^MaxLevel.
        var content = new RectF64(0, 0, 15, 8);
        var target = new RectF64(0, 0, 6, 8);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        foreach (var tx in new[] { -1.5, -2.5 })
        {
            var m = Matrix4x4F64.CreateScale(0.5, 1, 1) * Matrix4x4F64.CreateTranslation(tx, 0, 0);
            Assert.IsTrue(PlaneMath.TryPlanPage(
                content, default, m, 1.0,
                target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
                verts, out _, out var plan));

            var step = 1 << plan.MaxLevel;
            Assert.AreEqual(0, plan.PageWidth % step);
            Assert.AreEqual(0, plan.PageHeight % step);
            Assert.IsLessThanOrEqualTo(plan.PageWidth, plan.ContentWidth);
            Assert.AreEqual(1.0, plan.ScaleX, 1e-12);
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

        PlaneMath.ComputePolygonCentroid(verts[..count], out var cx, out var cy);
        Assert.IsTrue(PlaneMath.TryComputeInverseHomography(plan.PageToLocal, m, Math.Floor(cx - 20), Math.Floor(cy - 20), cx, cy, out var h));

        for (var ty = cy - 10; ty <= cy + 10; ty += 5)
        {
            for (var tx = cx - 10; tx <= cx + 10; tx += 5)
            {
                EvalH(h, tx, ty, out var pu, out var pv, out var qw, out var dpuDx, out var dpvDx, out var dpuDy, out var dpvDy);
                Assert.IsGreaterThan(0.0, qw);

                var local = plan.PageToLocal.Transform(new PointF64(pu, pv));
                var (hx, hy, _, hw) = m.Transform(local);
                Assert.AreEqual(tx, hx / hw, 1e-3);
                Assert.AreEqual(ty, hy / hw, 1e-3);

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
    public void GetPageRegion_HasEachPixelThatTheSamplerReads()
    {
        var random = new Random(1907);
        var target = new RectF64(0, 0, 640, 480);
        Span<PointF64> vertices = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        var (planes, parts, pixelsRead) = (0, 0, 0);
        double shares = 0;
        for (var i = 0; i < 4000; i++)
        {
            var content = new RectF64(0, 0, Math.Pow(2, 3 + 8 * random.NextDouble()), Math.Pow(2, 3 + 8 * random.NextDouble()));
            var transform = Matrix4x4F64.CreateTranslation(-content.Width / 2, -content.Height / 2, 0)
                * Matrix4x4F64.CreateRotationX((random.NextDouble() - 0.5) * 3) * Matrix4x4F64.CreateRotationY((random.NextDouble() - 0.5) * 3)
                * Matrix4x4F64.CreateRotationZ((random.NextDouble() - 0.5) * 6) * Matrix4x4F64.CreatePerspective(200 + 1000 * random.NextDouble())
                * Matrix4x4F64.CreateTranslation(random.Next(0, 640), random.Next(0, 480), 0);
            if (!PlaneMath.TryPlanPage(content, default, transform, random.Next(3) == 0 ? 3 * random.NextDouble() + 0.1 : null, target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, vertices, out var count, out var plan))
            {
                continue;
            }
            var polygon = vertices[..count];
            var bounds = PlaneMath.ComputePolygonBounds(polygon);
            PlaneMath.ComputePolygonCentroid(polygon, out var x, out var y);
            if (!PlaneMath.TryComputeInverseHomography(plan.PageToLocal, transform, Math.Floor(bounds.Left), Math.Floor(bounds.Top), x, y, out var homography))
            {
                continue;
            }
            planes++;
            for (var j = 0; j < 4; j++)
            {
                var (left, top) = (16 * random.Next(0, 40), 16 * random.Next(0, 30));
                var part = Rect32.Intersect(bounds.RoundOut(), new(left, top, left + (16 << random.Next(4)), top + (16 << random.Next(4))));
                if (part.IsEmpty)
                {
                    continue;
                }
                var region = PlaneMath.GetPageRegion(plan, homography, part);
                Assert.AreEqual(region, Rect32.Intersect(region, new(0, 0, plan.PageWidth, plan.PageHeight)));
                Assert.AreEqual(0, (region.Left | region.Top | region.Right | region.Bottom) & ((1 << plan.MaxLevel) - 1));
                parts++;
                shares += (double)region.Width * region.Height / ((double)plan.PageWidth * plan.PageHeight);
                pixelsRead += CheckPixels(plan, homography, part, region);
            }
        }
        Assert.IsGreaterThan(1000, planes);
        Assert.IsGreaterThan(1000, parts);
        Assert.IsGreaterThan(100_000, pixelsRead);
        Assert.IsLessThan(0.5, shares / parts); // It is not always the whole page

        // The places of ImageSampler.ComputePlane
        static int CheckPixels(in PlanePagePlan plan, in PlaneHomography h, Rect32 part, Rect32 region)
        {
            var (count, invPageW, invPageH) = (0, 1f / plan.PageWidth, 1f / plan.PageHeight);
            for (var y = part.Top; y < part.Bottom; y++)
            {
                for (var x = part.Left; x < part.Right; x++)
                {
                    float dx = x + 0.5f - h.OriginX, dy = y + 0.5f - h.OriginY;
                    var w = h.H02 * dx + (h.H12 * dy + h.H22);
                    if (!(w > 0))
                    {
                        (dx, dy) = (dx + (h.H02 >= 0f ? 0.499f : -0.499f), dy + (h.H12 >= 0f ? 0.499f : -0.499f));
                        w = h.H02 * dx + h.H12 * dy + h.H22;
                        if (!(w > 0))
                        {
                            continue;
                        }
                    }
                    var (u, v) = ((h.H00 * dx + h.H10 * dy + h.H20) * (1f / w), (h.H01 * dx + h.H11 * dy + h.H21) * (1f / w));
                    for (var level = 0; level <= plan.MaxLevel; level++)
                    {
                        if (!IsIn(u, invPageW, plan.PageWidth >> level, region.Left >> level, region.Right >> level)
                            || !IsIn(v, invPageH, plan.PageHeight >> level, region.Top >> level, region.Bottom >> level))
                        {
                            Assert.Fail($"Pixel {x}, {y} reads {u}, {v} of level {level}, and the region of {part} is {region} of {plan}");
                        }
                    }
                    count++;
                }
            }
            return count;
        }

        static bool IsIn(float place, float invPage, int size, int first, int end)
        {
            var from = (int)MathF.Floor(MathF.Floor(Math.Clamp(place * (size * invPage), -1e9f, 1e9f) * 256f + 0.5f) * (1f / 256f) - 0.5f);
            return Math.Clamp(from, 0, size - 1) >= first && Math.Clamp(from + 1, 0, size - 1) < end;
        }
    }

    [TestMethod]
    public void ImageLevels_GetLevel_MatchesExactBiasRule()
    {
        var size = new Size32(256, 256);
        var levels = ImageLevels.GetCount(size, isShared: false);
        RectF64 all = new Rect32(Point32.Zero, size);
        foreach (var rho in new[] { 0.5f, 1.0f, 1.4f, 1.4142135f, 2.0f, 4.0f, 6.0f, 32.0f, 1000.0f })
        {
            var expected = (float)ImageLevels.GetLevel(size, levels, all, rho, isAligned: false);
            var actual = ImageLevels.GetLevel(rho, levels - 1);
            Assert.AreEqual(expected, actual, 1e-5f, $"rho={rho}");
        }
    }

    [TestMethod]
    public void TryPlanPage_RandomScalesSizesAndLimits_AlwaysRespectsCapsAndContainsVisiblePart()
    {
        var random = new RandomNumbers(18);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // Explicit extreme case: 100,000,000-square plane translated to expose its central 1x1 region with maxPixels = 1.
        var huge = new RectF64(0, 0, 100_000_000, 100_000_000);
        var hugeShift = Matrix4x4F64.CreateTranslation(-50_000_000, -50_000_000, 0);
        Assert.IsTrue(PlaneMath.TryPlanPage(huge, default, hugeShift, default, new RectF64(0, 0, 1, 1), maxSide: 1024, maxPixels: 1, verts, out _, out var hugePlan));
        Assert.AreEqual(1, hugePlan.PageWidth);
        Assert.AreEqual(1, hugePlan.PageHeight);
        AssertContainsVisible(hugePlan, "extreme huge maxPixels=1");

        var plannedCount = 0;
        for (var i = 0; i < 1500; i++)
        {
            var w = Math.Pow(10, random.Next(-1, 7));
            var h = Math.Pow(10, random.Next(-1, 7));
            var ox = random.Next(-w, w);
            var oy = random.Next(-h, h);
            var content = new RectF64(ox, oy, ox + w, oy + h);

            var targetW = random.Next(1, 1024);
            var targetH = random.Next(1, 1024);
            var target = new RectF64(0, 0, targetW, targetH);

            var maxSide = i % 10 == 0 ? 1 + random.NextInt(12) : 1 + random.NextInt(2048);
            var maxPixels = i % 10 == 0 ? 1L + random.NextInt(32) : 1L + random.NextInt(500_000);

            double? scale = random.NextInt(2) == 0
                ? null
                : Math.Pow(10, random.Next(-3, 3));

            var cx = ox + w * random.Next(0.1, 0.9);
            var cy = oy + h * random.Next(0.1, 0.9);
            var m = Matrix4x4F64.CreateTranslation(-cx, -cy, 0)
                * Matrix4x4F64.CreateRotationX(random.Next(-1.2, 1.2))
                * Matrix4x4F64.CreateRotationY(random.Next(-1.2, 1.2))
                * Matrix4x4F64.CreatePerspective(random.Next(50, 1000))
                * Matrix4x4F64.CreateTranslation(targetW * 0.5, targetH * 0.5, 0);

            if (!PlaneMath.TryPlanPage(content, default, m, scale, target, maxSide, maxPixels, verts, out _, out var plan))
            {
                continue;
            }
            plannedCount++;

            Assert.IsGreaterThanOrEqualTo(1, plan.PageWidth);
            Assert.IsGreaterThanOrEqualTo(1, plan.PageHeight);
            Assert.IsLessThanOrEqualTo(maxSide, plan.PageWidth, $"Trial {i}: PageWidth exceeded maxSide={maxSide}");
            Assert.IsLessThanOrEqualTo(maxSide, plan.PageHeight, $"Trial {i}: PageHeight exceeded maxSide={maxSide}");
            Assert.IsLessThanOrEqualTo(maxPixels, (long)plan.PageWidth * plan.PageHeight, $"Trial {i}: PagePixels exceeded maxPixels={maxPixels}");
            Assert.IsLessThanOrEqualTo(plan.PageWidth, plan.ContentWidth);
            Assert.IsLessThanOrEqualTo(plan.PageHeight, plan.ContentHeight);

            var step = 1 << plan.MaxLevel;
            Assert.AreEqual(0, plan.PageWidth % step, $"Trial {i}: PageWidth not aligned to 2^{plan.MaxLevel}");
            Assert.AreEqual(0, plan.PageHeight % step, $"Trial {i}: PageHeight not aligned to 2^{plan.MaxLevel}");

            AssertContainsVisible(plan, $"Trial {i}");
        }

        Assert.IsGreaterThan(500, plannedCount);

        static void AssertContainsVisible(in PlanePagePlan plan, string label)
        {
            var topLeft = plan.PageToLocal.Transform(new PointF64(0, 0));
            var bottomRight = plan.PageToLocal.Transform(new PointF64(plan.ContentWidth, plan.ContentHeight));
            var tolX = Math.Max(1e-9, Math.Abs(plan.VisibleLocal.Left) + Math.Abs(plan.VisibleLocal.Right)) * 1e-9;
            var tolY = Math.Max(1e-9, Math.Abs(plan.VisibleLocal.Top) + Math.Abs(plan.VisibleLocal.Bottom)) * 1e-9;
            Assert.IsLessThanOrEqualTo(plan.VisibleLocal.Left + tolX, topLeft.X, $"{label}: page starts right of VisibleLocal.Left");
            Assert.IsLessThanOrEqualTo(plan.VisibleLocal.Top + tolY, topLeft.Y, $"{label}: page starts below VisibleLocal.Top");
            Assert.IsGreaterThanOrEqualTo(plan.VisibleLocal.Right - tolX, bottomRight.X, $"{label}: page ends left of VisibleLocal.Right");
            Assert.IsGreaterThanOrEqualTo(plan.VisibleLocal.Bottom - tolY, bottomRight.Y, $"{label}: page ends above VisibleLocal.Bottom");
        }
    }

    [TestMethod]
    public void ClipReachAndCapsAndDegenerates_AreHandledWithoutAllocation()
    {
        var target = new RectF64(0, 0, 200, 200);
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // Turned ClipReach expands effective content bounds for automatic scale.
        var turnedReach = new ClipReach(1, 1, 1, 1);
        Assert.IsTrue(PlaneMath.TryPlanPage(
            new RectF64(10, 10, 50, 50), turnedReach, Matrix4x4F64.Identity, default,
            target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out _, out var reachPlan));
        Assert.IsLessThan(10.0, reachPlan.ContentBounds.Left);
        Assert.IsGreaterThan(50.0, reachPlan.ContentBounds.Right);

        // Tight maxSide / maxPixels cap scales down proportionally and reports IsScaleReduced.
        Assert.IsTrue(PlaneMath.TryPlanPage(
            new RectF64(0, 0, 100, 100), default, Matrix4x4F64.Identity, 4.0,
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

    [TestMethod]
    public void GetProjectedBoundsInPixels_AnisotropicForeshorteningWithSlantedClipReach_CoversExpandedBounds()
    {
        // A plane foreshortened along y (sx = 1, sy = 0.1) with slanted ClipReach.XY = 10 expands local x by
        // ReachOfPixel * 10 / 0.1 = 86.61 local units (86.61 target pixels), far beyond a target-pixel inflation of 9.53 px.
        var localBounds = new RectF64(-20, -20, 20, 20);
        var slantedReach = new ClipReach(1, 10, 0, 1);
        var planeTransform = Matrix4x4F64.CreateScale(1.0, 0.1, 1.0) * Matrix4x4F64.CreateTranslation(200, 200, 0);
        var largeTarget = new RectF64(0, 0, 400, 400);

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryPlanPage(
            localBounds, slantedReach, planeTransform, default, largeTarget,
            PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out var count, out _));
        var plannedBounds = PlaneMath.ComputePolygonBounds(verts[..count]);
        var projectedBounds = PlaneMath.GetProjectedBoundsInPixels(localBounds, slantedReach, planeTransform, Matrix3x2F64.Identity, default);

        Assert.IsLessThanOrEqualTo(plannedBounds.Left, projectedBounds.Left, $"Expected Left <= {plannedBounds.Left}, got {projectedBounds.Left}");
        Assert.IsGreaterThanOrEqualTo(plannedBounds.Right, projectedBounds.Right, $"Expected Right >= {plannedBounds.Right}, got {projectedBounds.Right}");
        Assert.IsLessThanOrEqualTo(plannedBounds.Top, projectedBounds.Top, $"Expected Top <= {plannedBounds.Top}, got {projectedBounds.Top}");
        Assert.IsGreaterThanOrEqualTo(plannedBounds.Bottom, projectedBounds.Bottom, $"Expected Bottom >= {plannedBounds.Bottom}, got {projectedBounds.Bottom}");
        Assert.IsGreaterThan(80.0, 180.0 - projectedBounds.Left, "Projected bounds must cover the anisotropic ClipReach expansion.");
    }

    [TestMethod]
    public void HugeConservativeBoundsAndDistantBehindViewerCorner_PreserveVisibleResolutionAndGeometry()
    {
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];

        // 1. Huge conservative bounds (+-1e20, e.g. from a nested crossing-horizon child plane) must NOT collapse parent Scale = 1.
        var hugeBounds = new RectF64(-1e20, -1e20, 1e20, 1e20);
        Assert.IsTrue(PlaneMath.TryPlanPage(
            hugeBounds, default, Matrix4x4F64.Identity, 1.0,
            new RectF64(0, 0, 64, 64), PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            verts, out _, out var hugePlan));
        Assert.IsFalse(hugePlan.IsScaleReduced, "Huge bounds outside target must not force scale reduction.");
        Assert.AreEqual(1.0, hugePlan.ScaleX, 1e-12);
        Assert.AreEqual(1.0, hugePlan.ScaleY, 1e-12);
        Assert.IsGreaterThanOrEqualTo(64, hugePlan.PageWidth);
        Assert.IsGreaterThanOrEqualTo(64, hugePlan.PageHeight);

        // 2. A distant behind-viewer corner (w = -7.8e9) must NOT push wMin above the visible positive w (1.25).
        var distantBehind = new Matrix4x4F64(
            1, 0, 0, 1.0 / 128.0,
            0, 1, 0, 0,
            0, 0, 1, 0,
            0, 0, 0, 1);
        Assert.IsTrue(PlaneMath.TryClipPolygon(
            new RectF64(-1e12, 0, 32, 32), distantBehind, new RectF64(0, 0, 64, 64),
            verts, out var count));
        Assert.IsFalse(PlaneMath.IsBackFacing(distantBehind));
        Assert.IsGreaterThanOrEqualTo(3, count);
        var bounds = PlaneMath.ComputePolygonBounds(verts[..count]);
        Assert.IsLessThanOrEqualTo(0.01, bounds.Left);
        Assert.IsGreaterThanOrEqualTo(25.5, bounds.Right);
    }

    [TestMethod]
    public void RoundUpToStep_RandomScalesAcrossFullDoubleRange_SatisfiesAllInvariants()
    {
        const double step1 = 1.1892071150027210667; // 2^(1/4)
        const double step2 = 1.4142135623730950488; // 2^(2/4)
        const double step3 = 1.6817928305074290861; // 2^(3/4)
        var maxStep = Math.ScaleB(step3, 1023);

        // Exact 1% room downwards near step 1.0: tiny tilts keep scale 1.0.
        Assert.AreEqual(1.0, PlaneMath.RoundUpToStep(1.0));
        Assert.AreEqual(1.0, PlaneMath.RoundUpToStep(1.009));
        Assert.AreEqual(1.0, PlaneMath.RoundUpToStep(1.01));
        Assert.AreEqual(step1, PlaneMath.RoundUpToStep(1.011));
        Assert.AreEqual(step1, PlaneMath.RoundUpToStep(step1 * 1.009));
        Assert.AreEqual(step2, PlaneMath.RoundUpToStep(step1 * 1.011));
        Assert.AreEqual(2.0, PlaneMath.RoundUpToStep(1.99));
        Assert.AreEqual(2.0, PlaneMath.RoundUpToStep(2.015));

        // Explicit PlaneOptions.Scale is never rounded by TryPlanPage.
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryPlanPage(
            new RectF64(0, 0, 100, 100), default, Matrix4x4F64.Identity, 1.3,
            new RectF64(0, 0, 200, 200), PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out _, out var explicitPlan));
        Assert.AreEqual(1.3, explicitPlan.ScaleX, 1e-12);
        Assert.AreEqual(1.3, explicitPlan.ScaleY, 1e-12);

        // Subnormals and huge values stay finite, positive, monotonic, and idempotent.
        double[] extremes = [double.Epsilon, double.Epsilon * 3, Math.ScaleB(1.0, -1023), Math.ScaleB(1.0, -1022), maxStep, double.MaxValue];
        var prevExtreme = 0.0;
        foreach (var v in extremes)
        {
            var r = PlaneMath.RoundUpToStep(v);
            Assert.IsTrue(r > 0 && double.IsFinite(r), $"Non-finite/non-positive for {v}: {r}");
            Assert.IsGreaterThanOrEqualTo(prevExtreme, r, $"Non-monotonic at {v}: {prevExtreme} -> {r}");
            Assert.AreEqual(r, PlaneMath.RoundUpToStep(r), $"Not idempotent at {v}: {r}");
            prevExtreme = r;
        }

        // 10,000 random normal scales spanning the full double exponent range [-1022, 1022].
        var rng = new Random(18020042);
        var samples = new double[10_000];
        for (var i = 0; i < samples.Length; i++)
        {
            var exp = rng.Next(-1022, 1023);
            var mantissa = 1.0 + rng.NextDouble();
            samples[i] = Math.ScaleB(mantissa, exp);
        }
        Array.Sort(samples);

        var prev = 0.0;
        foreach (var s in samples)
        {
            var r = PlaneMath.RoundUpToStep(s);
            Assert.IsTrue(r > 0 && double.IsFinite(r), $"Invalid result for {s}: {r}");
            Assert.IsTrue(IsExactStep(r), $"Result {r} for {s} is not a 2^(k/4) step");
            Assert.IsGreaterThanOrEqualTo(s / 1.01, r, $"Result {r} below scale/1.01 for {s}");
            Assert.IsLessThan(s * step1 * 1.0001, r, $"Result {r} above scale*2^(1/4)*1.0001 for {s}");
            Assert.IsGreaterThanOrEqualTo(prev, r, $"Monotonicity violated at {s}: {prev} -> {r}");
            Assert.AreEqual(r, PlaneMath.RoundUpToStep(r), $"Idempotence violated at {s}: {r}");
            prev = r;
        }

        static bool IsExactStep(double value)
        {
            var m = Math.ScaleB(value, -Math.ILogB(value));
            return m == 1.0 || m == step1 || m == step2 || m == step3;
        }
    }

    [TestMethod]
    public void IsBackFacing_MatchesNormalSignAndExtremeScales()
    {
        // Basic CSS transforms and mirrors.
        Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.Identity));
        Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(-1, 1, 1)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(1, 1, -1)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(1, -1, -1)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateRotationY(Math.PI)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateScale(-1, 1, 1)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateScale(1, 1, 0)));
        Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(-1, 1, 1) * Matrix4x4F64.CreateRotationY(double.DegreesToRadians(20)) * Matrix4x4F64.CreatePerspective(300)));
        Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(-1, 1, 1) * Matrix4x4F64.CreateRotationY(double.DegreesToRadians(160)) * Matrix4x4F64.CreatePerspective(300)));

        // Huge and tiny matrices keep exact sign via row equilibration.
        foreach (var exp in (int[])[-250, -100, 100, 250])
        {
            var s = Math.ScaleB(1.0, exp);
            Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(s, s, s)), $"exp={exp} front");
            Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(-s, s, s)), $"exp={exp} mirrorX");
            Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(s, s, -s)), $"exp={exp} mirrorZ");
            Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(s, -s, -s)), $"exp={exp} mirrorYZ");
            Assert.IsTrue(PlaneMath.IsBackFacing(Matrix4x4F64.CreateScale(-s, s, 0)), $"exp={exp} flatZ0");
        }

        // Degenerate and non-finite matrices return false safely.
        Assert.IsFalse(PlaneMath.IsBackFacing(Matrix4x4F64.CreateRotationX(Math.PI * 0.5)));
        Assert.IsFalse(PlaneMath.IsBackFacing(new Matrix4x4F64(double.NaN, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)));
        Assert.IsFalse(PlaneMath.IsBackFacing(new Matrix4x4F64(double.PositiveInfinity, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1)));
    }
}
