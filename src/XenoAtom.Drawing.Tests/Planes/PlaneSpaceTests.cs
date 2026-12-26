// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Planes;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Planes;

/// <summary>Plane clipping, splitting, sorting, degenerate handling, and zero-allocation checks against the 16×16 ray reference.</summary>
[TestClass]
public sealed class PlaneSpaceTests
{
    private const double EdgeMargin = 1e-4;

    [TestMethod]
    public void SinglePlane_ClippedAtWAndTarget_MatchesReference()
    {
        var target = new RectF64(0, 0, 64, 64);

        // Card tilted sharply so its right/front half crosses w = 0 behind the viewer and clips to a pentagon/quad inside target.
        var crossingW = Matrix4x4F64.CreateTranslation(-40, -32, 0)
            * Matrix4x4F64.CreateRotationY(-1.2)
            * Matrix4x4F64.CreateTranslation(0, 0, 20)
            * Matrix4x4F64.CreatePerspective(30, new(32, 32))
            * Matrix4x4F64.CreateTranslation(32, 32, 0);

        VerifyAgainstReference([new(new RectF64(0, 0, 80, 64), crossingW)], target);

        // Completely behind the viewer (z = 200 with perspective 100 -> w = -1).
        var behindViewer = Matrix4x4F64.CreateTranslation(0, 0, 200) * Matrix4x4F64.CreatePerspective(100);
        var space = new PlaneSpace();
        Assert.IsFalse(space.TryClipSinglePlane(0, new RectF64(0, 0, 50, 50), behindViewer, isBackHidden: false, target, out _));
        Assert.IsTrue(space.Pieces.IsEmpty);

        // Completely outside target.
        Assert.IsFalse(space.TryClipSinglePlane(0, new RectF64(100, 100, 200, 200), Matrix4x4F64.Identity, isBackHidden: false, target, out _));

        // Backface culling vs visible back face.
        var flipped = Matrix4x4F64.CreateTranslation(-20, -20, 0)
            * Matrix4x4F64.CreateRotationY(Math.PI)
            * Matrix4x4F64.CreateTranslation(32, 32, 0);
        Assert.IsFalse(space.TryClipSinglePlane(0, new RectF64(0, 0, 40, 40), flipped, isBackHidden: true, target, out _));
        Assert.IsTrue(space.TryClipSinglePlane(0, new RectF64(0, 0, 40, 40), flipped, isBackHidden: false, target, out var piece));
        Assert.IsTrue(piece.IsBackFacing);
        VerifyAgainstReference([new(new RectF64(0, 0, 40, 40), flipped, IsBackHidden: true)], target);
        VerifyAgainstReference([new(new RectF64(0, 0, 40, 40), flipped, IsBackHidden: false)], target);
    }

    [TestMethod]
    public void CrossingPlanes_AreSplitAndSorted_AndMarkCutEdges()
    {
        var target = new RectF64(0, 0, 48, 48);
        var rect = new RectF64(-20, -20, 20, 20);
        var perspective = Matrix4x4F64.CreatePerspective(200);
        var center = Matrix4x4F64.CreateTranslation(24, 24, 0);

        var planeA = Matrix4x4F64.CreateRotationY(0.6) * perspective * center;
        var planeB = Matrix4x4F64.CreateRotationY(-0.6) * perspective * center;

        ReferencePlane[] planes = [new(rect, planeA), new(rect, planeB)];
        var space = VerifyAgainstReference(planes, target);

        // Two crossing planes produce at least 3 pieces (one stays whole or both split), with internal cut edges marked IsCut = true
        // and outer quad edges marked IsCut = false.
        Assert.IsGreaterThanOrEqualTo(3, space.Pieces.Length);
        var cutEdges = 0;
        var outerEdges = 0;
        foreach (var piece in space.Pieces)
        {
            var verts = space.GetVertices(piece);
            for (var i = 0; i < verts.Length; i++)
            {
                if (verts[i].IsCut) cutEdges++;
                else outerEdges++;
            }
        }
        Assert.IsGreaterThanOrEqualTo(2, cutEdges);
        Assert.IsGreaterThanOrEqualTo(8, outerEdges);

        // Three mutually intersecting planes (X, Y, and diagonal).
        var planeC = Matrix4x4F64.CreateRotationX(0.6) * perspective * center;
        VerifyAgainstReference([new(rect, planeA), new(rect, planeB), new(rect, planeC)], target);

        // Shifted negative/positive target rectangle clips and splits identically to the ray reference.
        var shiftedTarget = new RectF64(-16, -12, 16, 12);
        var shiftedA = Matrix4x4F64.CreateRotationY(0.55) * perspective;
        var shiftedB = Matrix4x4F64.CreateRotationX(-0.55) * perspective;
        VerifyAgainstReference([new(rect, shiftedA), new(rect, shiftedB)], shiftedTarget);
    }

    [TestMethod]
    public void CyclicOverlapPinwheel_ResolvesExactOrder()
    {
        // Three tilted cards overlapping cyclically (A over B, B over C, C over A) without intersecting in 3D.
        var target = new RectF64(0, 0, 48, 48);
        var perspective = Matrix4x4F64.CreatePerspective(400);
        var toCenter = Matrix4x4F64.CreateTranslation(24, 24, 0);
        var card = new RectF64(-16, -6, 16, 6);

        ReferencePlane[] planes = new ReferencePlane[3];
        for (var i = 0; i < 3; i++)
        {
            var angle = i * (2 * Math.PI / 3);
            var m = Matrix4x4F64.CreateRotationY(0.25)
                * Matrix4x4F64.CreateTranslation(0, -8, 0)
                * Matrix4x4F64.CreateRotationZ(angle)
                * perspective
                * toCenter;
            planes[i] = new(card, m);
        }

        VerifyAgainstReference(planes, target);
    }

    [TestMethod]
    public void ParallelEqualTouchingAndEdgeOnPlanes_MatchReference()
    {
        var target = new RectF64(0, 0, 40, 40);
        var perspective = Matrix4x4F64.CreatePerspective(300);
        var toCenter = Matrix4x4F64.CreateTranslation(20, 20, 0);

        // Parallel planes recorded out of depth order.
        ReferencePlane[] parallel =
        [
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateTranslation(0, 0, 30) * perspective * toCenter),
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateTranslation(0, 0, -30) * perspective * toCenter),
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateTranslation(0, 0, 0) * perspective * toCenter),
        ];
        var parallelSpace = VerifyAgainstReference(parallel, target);
        Assert.AreEqual(3, parallelSpace.Pieces.Length);
        Assert.AreEqual(1, parallelSpace.Pieces[0].PlaneId); // z = -30 (back)
        Assert.AreEqual(2, parallelSpace.Pieces[1].PlaneId); // z = 0
        Assert.AreEqual(0, parallelSpace.Pieces[2].PlaneId); // z = +30 (front)

        // Equal / coplanar planes keep recording order without splitting.
        var tilted = Matrix4x4F64.CreateRotation(1, 1, 0, 0.5) * perspective * toCenter;
        ReferencePlane[] coplanar =
        [
            new(new RectF64(-12, -12, 12, 12), tilted),
            new(new RectF64(-10, -10, 14, 14), tilted),
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateTranslation(2, -1, 0) * tilted),
        ];
        var coplanarSpace = VerifyAgainstReference(coplanar, target);
        Assert.AreEqual(3, coplanarSpace.Pieces.Length);
        Assert.AreEqual(0, coplanarSpace.Pieces[0].PlaneId);
        Assert.AreEqual(1, coplanarSpace.Pieces[1].PlaneId);
        Assert.AreEqual(2, coplanarSpace.Pieces[2].PlaneId);

        // Touching planes (hinged at x = 0): no splits needed, exact order.
        ReferencePlane[] touching =
        [
            new(new RectF64(-14, -12, 0, 12), Matrix4x4F64.CreateRotationY(0.5) * perspective * toCenter),
            new(new RectF64(0, -12, 14, 12), Matrix4x4F64.CreateRotationY(-0.5) * perspective * toCenter),
        ];
        var touchingSpace = VerifyAgainstReference(touching, target);
        Assert.AreEqual(2, touchingSpace.Pieces.Length);

        // Edge-on planes (90 degrees, or zero scale) are omitted cleanly.
        ReferencePlane[] withEdgeOn =
        [
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateRotationY(Math.PI / 2) * perspective * toCenter),
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateRotationX(Math.PI / 2) * perspective * toCenter),
            new(new RectF64(-12, -12, 12, 12), Matrix4x4F64.CreateScale(0, 1, 1) * toCenter),
            new(new RectF64(-10, -10, 10, 10), toCenter),
        ];
        var edgeOnSpace = VerifyAgainstReference(withEdgeOn, target);
        Assert.AreEqual(1, edgeOnSpace.Pieces.Length);
        Assert.AreEqual(3, edgeOnSpace.Pieces[0].PlaneId);
    }

    [TestMethod]
    public void RandomCrossingSpaces_Match16x16RayReference()
    {
        var random = new Random(2026);
        var target = new RectF64(0, 0, 24, 24);

        for (var trial = 0; trial < 20; trial++)
        {
            var count = 4 + random.Next(7); // 4 to 10 planes
            var planes = new ReferencePlane[count];
            for (var i = 0; i < count; i++)
            {
                var w = 8 + random.NextDouble() * 18;
                var h = 8 + random.NextDouble() * 18;
                var rect = new RectF64(-w * 0.5, -h * 0.5, w * 0.5, h * 0.5);
                var transform = Matrix4x4F64.CreateRotation(
                        random.NextDouble() * 2 - 1,
                        random.NextDouble() * 2 - 1,
                        random.NextDouble() * 2 - 1,
                        (random.NextDouble() * 2 - 1) * Math.PI)
                    * Matrix4x4F64.CreateTranslation(
                        random.NextDouble() * 12 - 6,
                        random.NextDouble() * 12 - 6,
                        random.NextDouble() * 20 - 10)
                    * Matrix4x4F64.CreatePerspective(40 + random.NextDouble() * 160)
                    * Matrix4x4F64.CreateTranslation(12, 12, 0);
                planes[i] = new(rect, transform, IsBackHidden: random.Next(3) == 0);
            }

            VerifyAgainstReference(planes, target);
        }
    }

    [TestMethod]
    public void TinyHugeNaNAndInfinityInputs_NeverHangOrCrash()
    {
        var space = new PlaneSpace();
        var target = new RectF64(0, 0, 32, 32);

        // Tiny planes (1e-6) and huge planes (1e8 clipped to target) match the reference.
        var tiny = new ReferencePlane(new RectF64(0, 0, 1e-6, 1e-6), Matrix4x4F64.CreateTranslation(10, 10, 0));
        var hugeBack = new ReferencePlane(new RectF64(-1e8, -1e8, 1e8, 1e8), Matrix4x4F64.CreateTranslation(0, 0, -5) * Matrix4x4F64.CreatePerspective(500));
        var hugeFront = new ReferencePlane(new RectF64(-1e8, -1e8, 1e8, 1e8), Matrix4x4F64.CreateRotationY(0.3) * Matrix4x4F64.CreatePerspective(500) * Matrix4x4F64.CreateTranslation(16, 16, 0));
        VerifyAgainstReference([tiny, hugeBack, hugeFront], target);

        // Extreme scales, NaN, infinity, empty rects, and degenerate targets never hang or throw.
        var random = new RandomNumbers(77);
        space.Clear();
        for (var i = 0; i < 64; i++)
        {
            var bounds = new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var m = new Matrix4x4F64(
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(),
                random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            space.Add(i, bounds, m, isBackHidden: (i & 1) != 0);
        }
        space.Build(target);
        AssertAllPiecesValid(space, target);

        // Extreme valid coordinates (1e150, 1e300, 1e-150).
        space.Clear();
        space.Add(0, new RectF64(-1e150, -1e150, 1e150, 1e150), Matrix4x4F64.CreateScale(1e-148, 1e-148, 1) * Matrix4x4F64.CreateTranslation(16, 16, 0));
        space.Add(1, new RectF64(0, 0, 10, 10), Matrix4x4F64.CreateScale(1e200, 1e200, 1));
        space.Add(2, new RectF64(0, 0, 10, 10), Matrix4x4F64.CreateScale(1e-200, 1e-200, 1));
        space.Build(target);
        AssertAllPiecesValid(space, target);

        // Invalid targets produce empty output safely.
        foreach (var badTarget in new[]
        {
            RectF64.Empty,
            new RectF64(10, 10, 5, 20),
            new RectF64(double.NaN, 0, 10, 10),
            new RectF64(0, 0, double.PositiveInfinity, 10),
            new RectF64(-1e308, 0, 1e308, 10),
        })
        {
            space.Clear();
            space.Add(0, new RectF64(0, 0, 10, 10), Matrix4x4F64.Identity);
            space.Build(badTarget);
            Assert.IsTrue(space.Pieces.IsEmpty, $"{badTarget}");
        }
    }

    [TestMethod]
    public void MoreThan256Planes_AreOnlySorted_AndReportLimit()
    {
        var target = new RectF64(0, 0, 100, 100);
        var space = new PlaneSpace();

        // Exactly 256 non-crossing parallel planes: not limited.
        for (var i = 0; i < PlaneSpace.MaxSplitPlanes; i++)
        {
            space.Add(i, new RectF64(0, 0, 80, 80), Matrix4x4F64.CreateTranslation(10, 10, 255 - i));
        }
        space.Build(target);
        Assert.IsFalse(space.WasSplitLimited);
        Assert.AreEqual(PlaneSpace.MaxSplitPlanes, space.Pieces.Length);
        for (var i = 0; i < space.Pieces.Length; i++)
        {
            Assert.AreEqual(255 - i, space.Pieces[i].PlaneId);
        }

        // 300 planes (crossing): above 256, only sorted by centroid depth, zero cuts, WasSplitLimited = true.
        space.Clear();
        var random = new Random(99);
        for (var i = 0; i < 300; i++)
        {
            var z = (i % 2 == 0 ? 1 : -1) * (i * 0.5);
            var m = Matrix4x4F64.CreateRotationY((random.NextDouble() - 0.5) * 0.6)
                * Matrix4x4F64.CreateTranslation(50, 50, z);
            space.Add(i, new RectF64(-30, -30, 30, 30), m);
        }
        space.Build(target);
        Assert.IsTrue(space.WasSplitLimited);
        Assert.AreEqual(300, space.Pieces.Length);
        foreach (var piece in space.Pieces)
        {
            var verts = space.GetVertices(piece);
            for (var v = 0; v < verts.Length; v++)
            {
                Assert.IsFalse(verts[v].IsCut);
            }
        }

        // Adversarial 256 mutually crossing planes hit MaxPieces safely without hanging.
        space.Clear();
        for (var i = 0; i < PlaneSpace.MaxSplitPlanes; i++)
        {
            var angle = (i + 1) * (Math.PI / 514);
            var m = Matrix4x4F64.CreateRotation(Math.Cos(i * 1.7), Math.Sin(i * 2.3), 0, angle)
                * Matrix4x4F64.CreateTranslation(50, 50, (i % 7) - 3);
            space.Add(i, new RectF64(-40, -40, 40, 40), m);
        }
        space.Build(target);
        AssertAllPiecesValid(space, target);
        Assert.IsLessThanOrEqualTo(PlaneSpace.MaxPieces + PlaneSpace.MaxSplitPlanes, space.Pieces.Length);
    }

    [TestMethod]
    public void SteadyState_AllocatesNothing()
    {
        var target = new RectF64(0, 0, 800, 600);
        var space = new PlaneSpace();
        var card = new RectF64(-150, -100, 150, 100);
        var perspective = Matrix4x4F64.CreatePerspective(800);
        var center = Matrix4x4F64.CreateTranslation(400, 300, 0);

        // Warm up both paths: a turning card and 10 crossing planes.
        for (var frame = 0; frame < 5; frame++)
        {
            RunTurningCard(space, card, perspective, center, target, frame * 0.1);
            RunTenCrossingPlanes(space, card, perspective, center, target, frame * 0.05);
        }

        var beforeCard = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 20; frame++)
        {
            RunTurningCard(space, card, perspective, center, target, frame * 0.15);
        }
        var cardBytes = GC.GetAllocatedBytesForCurrentThread() - beforeCard;
        Assert.AreEqual(0L, cardBytes, "Turning card allocated in steady state.");

        var beforeCrossing = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10; frame++)
        {
            RunTenCrossingPlanes(space, card, perspective, center, target, frame * 0.05);
        }
        var crossingBytes = GC.GetAllocatedBytesForCurrentThread() - beforeCrossing;
        Assert.AreEqual(0L, crossingBytes, "Ten crossing planes allocated in steady state.");

        static void RunTurningCard(PlaneSpace s, RectF64 rect, in Matrix4x4F64 p, in Matrix4x4F64 c, RectF64 t, double angle)
        {
            var m = Matrix4x4F64.CreateRotationY(angle) * p * c;
            s.TryClipSinglePlane(0, rect, m, isBackHidden: false, t, out _);
        }

        static void RunTenCrossingPlanes(PlaneSpace s, RectF64 rect, in Matrix4x4F64 p, in Matrix4x4F64 c, RectF64 t, double phase)
        {
            s.Clear();
            for (var i = 0; i < 10; i++)
            {
                var m = Matrix4x4F64.CreateRotation(Math.Cos(i + phase), Math.Sin(i * 1.3 + phase), 0, 0.3 + i * 0.12)
                    * Matrix4x4F64.CreateTranslation((i - 4.5) * 15, (i % 3 - 1) * 10, (i - 5) * 5)
                    * p * c;
                s.Add(i, rect, m);
            }
            s.Build(t);
        }
    }

    [TestMethod]
    public void ReferenceRender_CompositesCrossingPlanesIn16x16Samples()
    {
        // Sanity check for PlaneReference.Render: left half shows plane 0 (red) in front of plane 1 (blue), right half shows plane 1 in front.
        var rect = new RectF64(-8, -8, 8, 8);
        var center = Matrix4x4F64.CreateTranslation(8, 8, 0);
        ReferencePlane[] planes =
        [
            new(rect, Matrix4x4F64.CreateRotationY(0.5) * center),  // left (x < 8) has z > 0 (front), right has z < 0 (back)
            new(rect, Matrix4x4F64.CreateRotationY(-0.5) * center), // left (x < 8) has z < 0 (back), right has z > 0 (front)
        ];

        var image = PlaneReference.Render(
            new Rect32(0, 0, 16, 16),
            planes,
            (planeIndex, _, _) => planeIndex == 0 ? Drawing.Colors.Red : Drawing.Colors.Blue,
            Drawing.Colors.Black);

        // Pixel (4, 8) is well to the left of x = 8 -> pure Red.
        Assert.IsLessThan(1e-6, Vector4D.GetError(image[8, 4], new Vector4D(1, 0, 0, 1)));
        // Pixel (11, 8) is well to the right of x = 8 -> pure Blue.
        Assert.IsLessThan(1e-6, Vector4D.GetError(image[8, 11], new Vector4D(0, 0, 1, 1)));
    }

    private static PlaneSpace VerifyAgainstReference(ReferencePlane[] planes, RectF64 target)
    {
        var space = new PlaneSpace();
        for (var i = 0; i < planes.Length; i++)
        {
            space.Add(i, planes[i].Bounds, planes[i].Transform, planes[i].IsBackHidden);
        }
        space.Build(target);
        AssertAllPiecesValid(space, target);

        var refHits = new List<ReferencePlaneHit>(planes.Length);
        var actualHits = new List<int>(planes.Length);
        var width = (int)target.Width;
        var height = (int)target.Height;
        const double step = 1.0 / PlaneReference.SamplesPerAxis;
        var checkedSamples = 0;

        for (var py = 0; py < height; py++)
        {
            for (var px = 0; px < width; px++)
            {
                for (var sy = 0; sy < PlaneReference.SamplesPerAxis; sy++)
                {
                    var y = target.Top + py + (sy + 0.5) * step;
                    for (var sx = 0; sx < PlaneReference.SamplesPerAxis; sx++)
                    {
                        var x = target.Left + px + (sx + 0.5) * step;

                        // Skip samples that lie right on any piece edge.
                        if (IsNearAnyPieceEdge(space, x, y, EdgeMargin))
                        {
                            continue;
                        }

                        PlaneReference.GetHitsAtSample(planes, x, y, refHits);

                        // Skip samples right on a non-coplanar crossing line where two depths tie within tolerance.
                        if (HasNearDepthTie(refHits, planes, x, y))
                        {
                            continue;
                        }

                        actualHits.Clear();
                        var pieces = space.Pieces;
                        for (var p = 0; p < pieces.Length; p++)
                        {
                            var piece = pieces[p];
                            if (x < piece.Bounds.Left || x > piece.Bounds.Right || y < piece.Bounds.Top || y > piece.Bounds.Bottom)
                            {
                                continue;
                            }
                            if (PointInConvexPolygon(space.GetVertices(piece), x, y))
                            {
                                actualHits.Add(piece.PlaneId);
                            }
                        }

                        checkedSamples++;
                        Assert.AreEqual(refHits.Count, actualHits.Count, $"Sample ({x:R}, {y:R}) hit count mismatch: ref=[{string.Join(',', refHits.Select(h => h.PlaneIndex))}] actual=[{string.Join(',', actualHits)}]");
                        for (var k = 0; k < refHits.Count; k++)
                        {
                            Assert.AreEqual(refHits[k].PlaneIndex, actualHits[k], $"Sample ({x:R}, {y:R}) order mismatch at {k}: ref=[{string.Join(',', refHits.Select(h => h.PlaneIndex))}] actual=[{string.Join(',', actualHits)}]");
                        }
                    }
                }
            }
        }

        Assert.IsGreaterThan(0, checkedSamples);
        return space;
    }

    private static bool HasNearDepthTie(List<ReferencePlaneHit> hits, ReferencePlane[] planes, double x, double y)
    {
        for (var i = 1; i < hits.Count; i++)
        {
            var a = hits[i - 1];
            var b = hits[i];
            var scale = Math.Max(1.0, Math.Max(Math.Abs(a.Z), Math.Abs(b.Z)));
            if (Math.Abs(a.Z - b.Z) < scale * 1e-6)
            {
                // If they are NOT coplanar (different depth at a nearby offset), this sample is right on their intersection line.
                var coplanar = PlaneReference.TryIntersect(planes[a.PlaneIndex], a.PlaneIndex, x + 0.01, y + 0.013, out var a2)
                    && PlaneReference.TryIntersect(planes[b.PlaneIndex], b.PlaneIndex, x + 0.01, y + 0.013, out var b2)
                    && Math.Abs(a2.Z - b2.Z) <= Math.Max(1.0, Math.Max(Math.Abs(a2.Z), Math.Abs(b2.Z))) * 1e-9;
                if (!coplanar)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsNearAnyPieceEdge(PlaneSpace space, double x, double y, double margin)
    {
        var marginSq = margin * margin;
        var pieces = space.Pieces;
        for (var p = 0; p < pieces.Length; p++)
        {
            var piece = pieces[p];
            if (x < piece.Bounds.Left - margin || x > piece.Bounds.Right + margin || y < piece.Bounds.Top - margin || y > piece.Bounds.Bottom + margin)
            {
                continue;
            }
            var verts = space.GetVertices(piece);
            for (var i = 0; i < verts.Length; i++)
            {
                var a = verts[i];
                var b = verts[i + 1 == verts.Length ? 0 : i + 1];
                if (DistanceSquaredToSegment(x, y, a.X, a.Y, b.X, b.Y) <= marginSq)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static double DistanceSquaredToSegment(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay;
        var lenSq = dx * dx + dy * dy;
        if (lenSq == 0)
        {
            double ex = px - ax, ey = py - ay;
            return ex * ex + ey * ey;
        }
        var t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / lenSq, 0.0, 1.0);
        double cx = ax + dx * t - px, cy = ay + dy * t - py;
        return cx * cx + cy * cy;
    }

    private static bool PointInConvexPolygon(ReadOnlySpan<PlaneVertex> verts, double x, double y)
    {
        bool hasPos = false, hasNeg = false;
        for (var i = 0; i < verts.Length; i++)
        {
            var a = verts[i];
            var b = verts[i + 1 == verts.Length ? 0 : i + 1];
            var cross = (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);
            if (cross > 0) hasPos = true;
            else if (cross < 0) hasNeg = true;
            if (hasPos && hasNeg) return false;
        }
        return true;
    }

    private static void AssertAllPiecesValid(PlaneSpace space, RectF64 target)
    {
        foreach (var piece in space.Pieces)
        {
            Assert.IsGreaterThanOrEqualTo(3, piece.VertexCount);
            Assert.IsTrue(piece.VertexStart >= 0 && piece.VertexStart + piece.VertexCount <= space.Vertices.Length);
            Assert.IsTrue(piece.Bounds.IsFinite);
            var verts = space.GetVertices(piece);
            for (var i = 0; i < verts.Length; i++)
            {
                Assert.IsTrue(double.IsFinite(verts[i].X) && double.IsFinite(verts[i].Y));
                Assert.IsTrue(verts[i].X >= target.Left - 1e-9 && verts[i].X <= target.Right + 1e-9);
                Assert.IsTrue(verts[i].Y >= target.Top - 1e-9 && verts[i].Y <= target.Bottom + 1e-9);
            }
        }
    }
}
