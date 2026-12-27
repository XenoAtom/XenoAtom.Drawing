// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>End-to-end GPU and CPU rendering tests for <see cref="PictureRecorder.Space"/> (depth sorting, cuts, history, clips, limits, and allocations).</summary>
[TestClass]
public sealed class SpaceRenderingTests
{
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CrossingXCards_Match16x16RayReference_WithNoBackgroundLeakAlongCut(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-32, -26, 32, 26);
        var mA = Matrix4x4F64.CreateRotationY(0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var bg = Colors.Lime;

        var actual = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Plane(mA)) r.FillRect(rect, Colors.Crimson);
                using (r.Plane(mB)) r.FillRect(rect, Colors.RoyalBlue);
            }
        }, new RenderOptions { Background = bg });
        AssertNoMissedPlanes(painter);

        var reference = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(rect, mA), new ReferencePlane(rect, mB)],
            (i, _, _) => i == 0 ? Colors.Crimson : Colors.RoyalBlue,
            bg);

        VerifySpaceAgainstReference(reference, actual, width, height, bg, maxEdgeError: 0.08, maxInteriorError: 0.01, "Crossing X-cards");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CyclicThreePlanePinwheel_Matches16x16RayReference(PainterKind kind)
    {
        const int width = 112, height = 112;
        using var painter = new TestPainter(kind, width, height);

        // Classic 3-plane cyclic overlap (A overlaps B, B overlaps C, C overlaps A): impossible to sort without splitting.
        var rect = new RectF64(-24, -8, 24, 8);
        var persp = Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var matrices = new Matrix4x4F64[3];
        Color[] colors = [Colors.Crimson, Colors.RoyalBlue, Colors.Gold];
        for (var i = 0; i < 3; i++)
        {
            var angle = i * (2.0 * Math.PI / 3.0);
            matrices[i] = Matrix4x4F64.CreateRotationY(0.45)
                * Matrix4x4F64.CreateTranslation(0, -14, 0)
                * Matrix4x4F64.CreateRotationZ(angle)
                * persp;
        }

        var actual = painter.Draw(r =>
        {
            using (r.Space())
            {
                for (var i = 0; i < 3; i++)
                {
                    using (r.Plane(matrices[i])) r.FillRect(rect, colors[i]);
                }
            }
        }, new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(painter);

        var reference = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(rect, matrices[0]), new ReferencePlane(rect, matrices[1]), new ReferencePlane(rect, matrices[2])],
            (i, _, _) => colors[i],
            Colors.Black);

        VerifySpaceAgainstReference(reference, actual, width, height, Colors.Black, maxEdgeError: 0.10, maxInteriorError: 0.01, "3-plane cyclic pinwheel");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CoplanarPlanes_PreserveRecordingOrder(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var r0 = new RectF64(-30, -30, 30, 30);
        var r1 = new RectF64(-15, -15, 15, 15);

        var actual = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Plane(m)) r.FillRect(r0, Colors.Crimson);
                using (r.Plane(m)) r.FillRect(r1, Colors.RoyalBlue);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        var reference = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(r0, m), new ReferencePlane(r1, m)],
            (i, _, _) => i == 0 ? Colors.Crimson : Colors.RoyalBlue,
            Colors.White);

        VerifySpaceAgainstReference(reference, actual, width, height, Colors.White, maxEdgeError: 0.08, maxInteriorError: 0.01, "Coplanar order");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TranslucentCrossingPlanes_HaveNoDoubleBlendSeamAlongCut(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-32, -26, 32, 26);
        var mA = Matrix4x4F64.CreateRotationY(0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var cA = Colors.Crimson.WithAlpha(0.5);
        var cB = Colors.RoyalBlue.WithAlpha(0.5);

        var actual = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Plane(mA)) r.FillRect(rect, cA);
                using (r.Plane(mB)) r.FillRect(rect, cB);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        var reference = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(rect, mA), new ReferencePlane(rect, mB)],
            (i, _, _) => i == 0 ? cA : cB,
            Colors.White);

        // Along the cut line, if edges widened or overlapped, translucent planes would double-blend and exceed 0.12 error.
        var maxErr = 0.0;
        var worst = (0, 0);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var err = Vector4D.GetError(reference[y, x], actual[y * width + x]);
                if (err > maxErr)
                {
                    maxErr = err;
                    worst = (x, y);
                }
            }
        }
        Assert.IsLessThanOrEqualTo(0.08, maxErr, $"Translucent crossing planes max error {maxErr:F4} at ({worst.Item1},{worst.Item2})");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TJunctionComponents_3To8OpaquePlanes_MeasureBackgroundLeakAndMaxError(PainterKind kind)
    {
        // Measure random components of 3 to 8 opaque planes over high-contrast background against 256-ray PlaneReference.
        // Count pixels that all 256 rays find covered, yet background leaks through, and largest single-pixel error (must be <= 1/16).
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);
        var rng = new Random(18020010);
        var bg = Colors.Lime; // Pure green (0, 1, 0) in linear light
        Color[] palette =
        [
            Color.FromLinear(0.15f, 0f, 0.05f, 1f),
            Color.FromLinear(0.05f, 0f, 0.20f, 1f),
            Color.FromLinear(0.30f, 0f, 0.10f, 1f),
            Color.FromLinear(0.10f, 0f, 0.35f, 1f),
            Color.FromLinear(0.45f, 0f, 0.05f, 1f),
            Color.FromLinear(0.05f, 0f, 0.50f, 1f),
            Color.FromLinear(0.25f, 0f, 0.25f, 1f),
            Color.FromLinear(0.60f, 0f, 0.15f, 1f),
        ];

        var totalCoveredPixels = 0;
        var leakedPixels = 0;
        var maxLeakGreen = 0f;
        var maxErrorOnLeaked = 0.0;

        for (var scene = 0; scene < 16; scene++)
        {
            var count = 3 + scene % 6; // 3..8 planes
            var refPlanes = new ReferencePlane[count];
            var rects = new RectF64[count];
            var matrices = new Matrix4x4F64[count];
            for (var i = 0; i < count; i++)
            {
                var hw = 24 + rng.NextDouble() * 14;
                var hh = 24 + rng.NextDouble() * 14;
                rects[i] = new RectF64(-hw, -hh, hw, hh);
                var rx = (rng.NextDouble() - 0.5) * 1.4;
                var ry = (rng.NextDouble() - 0.5) * 1.4;
                var rz = (rng.NextDouble() - 0.5) * 1.2;
                var dz = (rng.NextDouble() - 0.5) * 12;
                matrices[i] = Matrix4x4F64.CreateRotationX(rx)
                    * Matrix4x4F64.CreateRotationY(ry)
                    * Matrix4x4F64.CreateRotationZ(rz)
                    * Matrix4x4F64.CreateTranslation(0, 0, dz)
                    * Matrix4x4F64.CreatePerspective(240)
                    * Matrix4x4F64.CreateTranslation(48 + (rng.NextDouble() - 0.5) * 10, 48 + (rng.NextDouble() - 0.5) * 10, 0);
                refPlanes[i] = new ReferencePlane(rects[i], matrices[i]);
            }

            var actual = painter.Draw(r =>
            {
                using (r.Space())
                {
                    for (var i = 0; i < count; i++)
                    {
                        using (r.Plane(matrices[i])) r.FillRect(rects[i], palette[i]);
                    }
                }
            }, new RenderOptions { Background = bg });
            AssertNoMissedPlanes(painter);

            var reference = PlaneReference.Render(new Rect32(0, 0, width, height), refPlanes, (i, _, _) => palette[i], bg);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var refPx = reference[y, x];
                    // All plane colors have G = 0, background has G = 1 -> refPx.Y == 0 iff all 256 rays hit opaque planes.
                    if (refPx.Y <= 1e-9)
                    {
                        totalCoveredPixels++;
                        var actG = actual[y * width + x].Y;
                        if (actG > 0.002f)
                        {
                            leakedPixels++;
                            if (actG > maxLeakGreen)
                            {
                                maxLeakGreen = actG;
                            }
                            var err = Vector4D.GetError(refPx, actual[y * width + x]);
                            if (err > maxErrorOnLeaked)
                            {
                                maxErrorOnLeaked = err;
                            }
                        }
                    }
                }
            }
        }

        var pct = totalCoveredPixels > 0 ? 100.0 * leakedPixels / totalCoveredPixels : 0.0;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[T-Junction Random {kind}] covered={totalCoveredPixels}, leaked={leakedPixels} ({pct:F4}%), maxLeakGreen={maxLeakGreen:F5}, maxErrOnLeaked={maxErrorOnLeaked:F5}"));

        // Also test deliberate exposed T-junctions: plane A and B meet in an X, and plane C cuts A right across the A-B seam
        // (with no fourth plane behind the T-junction), across 32 tilted angles.
        var tjCovered = 0;
        var tjLeaked = 0;
        var tjMaxLeak = 0f;
        for (var k = 0; k < 32; k++)
        {
            var angle = 0.25 + k * 0.035;
            var mA = Matrix4x4F64.CreateRotationY(0.72) * Matrix4x4F64.CreateRotationZ(angle * 0.4) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
            var mB = Matrix4x4F64.CreateRotationY(-0.72) * Matrix4x4F64.CreateRotationZ(angle * 0.4) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
            var mC = Matrix4x4F64.CreateRotationX(0.85) * Matrix4x4F64.CreateRotationZ(-angle * 0.5) * Matrix4x4F64.CreateTranslation(0, 0, (k % 5 - 2) * 3.0) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
            var rect = new RectF64(-30, -30, 30, 30);

            var actual = painter.Draw(r =>
            {
                using (r.Space())
                {
                    using (r.Plane(mA)) r.FillRect(rect, palette[0]);
                    using (r.Plane(mB)) r.FillRect(rect, palette[1]);
                    using (r.Plane(mC)) r.FillRect(rect, palette[2]);
                }
            }, new RenderOptions { Background = bg });
            AssertNoMissedPlanes(painter);

            var reference = PlaneReference.Render(
                new Rect32(0, 0, width, height),
                [new ReferencePlane(rect, mA), new ReferencePlane(rect, mB), new ReferencePlane(rect, mC)],
                (i, _, _) => palette[i],
                bg);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (reference[y, x].Y <= 1e-9)
                    {
                        tjCovered++;
                        var g = actual[y * width + x].Y;
                        if (g > 0.002f)
                        {
                            tjLeaked++;
                            if (g > tjMaxLeak) tjMaxLeak = g;
                        }
                    }
                }
            }
        }
        var tjPct = tjCovered > 0 ? 100.0 * tjLeaked / tjCovered : 0.0;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[T-Junction Exposed {kind}] covered={tjCovered}, leaked={tjLeaked} ({tjPct:F4}%), maxLeakGreen={tjMaxLeak:F5}"));

        Assert.IsGreaterThan(5000, totalCoveredPixels);
        Assert.IsGreaterThan(5000, tjCovered);
        // Allow up to 1/16 (0.0625 + tiny float/rounding slack) in single pixels.
        Assert.IsLessThanOrEqualTo(1f / 16f + 0.005f, MathF.Max(maxLeakGreen, tjMaxLeak),
            $"{kind}: T-junction background leak {MathF.Max(maxLeakGreen, tjMaxLeak):F5} exceeded 1/16");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FlatPlaneInSplitComponent_MatchesPlaneAloneBitForBitAwayFromCut(PainterKind kind)
    {
        // A flat (constant-w) plane in a split component gets a 1:1 target-pixel layer page;
        // all pixels > 1 px away from the cut must match drawing the flat plane alone BIT-FOR-BIT.
        const int width = 128, height = 96;
        using var painter = new TestPainter(kind, width, height);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "BitExact", 18);
        var textTransform = Matrix3x2F64.CreateRotation(0.25) * Matrix3x2F64.CreateTranslation(16, 46);
        var options = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        // 1. Flat plane drawn as an ordinary layer (matching the 1:1 layer page used in split components), alone on transparent background.
        // Using transparent background isolates pixel equality from float32 (1 - alpha) * White when alpha is 1 ULP below 1.
        var transparentOptions = new RenderOptions { SubpixelOrder = SubpixelOrder.None };
        var aloneLayer = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { IsCutOnce = true }))
            {
                r.FillRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), Color.FromSrgb(235, 240, 248));
                r.StrokeRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), new Stroke(2), Colors.SteelBlue);
                r.DrawGlyphs(run, Colors.Black, textTransform);
            }
        }, transparentOptions);

        // 2. Same flat plane inside a Space(), cut down the middle (x = 64) by a tilted plane crossing z = 0 at x = 64.
        var cutter = Matrix4x4F64.CreateRotationY(0.85) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(64, 48, 0);
        var cutPic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                // Implicit flat z = 0 plane
                r.FillRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), Color.FromSrgb(235, 240, 248));
                r.StrokeRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), new Stroke(2), Colors.SteelBlue);
                r.DrawGlyphs(run, Colors.Black, textTransform);

                // Tilted plane crossing z = 0 vertically at x = 64 (right half has z < 0 behind flat, left half has z > 0 in front)
                using (r.Plane(cutter))
                {
                    r.FillRect(new RectF64(-24, -30, 24, 30), Colors.Crimson);
                }
            }
        }).Finish();
        var cutScene = DrawPicture(painter, cutPic, transparentOptions);
        AssertNoMissedPlanes(painter);

        // On the right side (x >= 66, more than 1 px away from the cut at x = 64), the flat plane is in front of the cutter
        // and covers its own outer rounded corners & rotated text — EVERY pixel matches the ordinary layer BIT-FOR-BIT!
        var checkedRight = 0;
        var checkedTextAndEdge = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 66; x < width; x++)
            {
                var idx = y * width + x;
                Assert.AreEqual(aloneLayer[idx], cutScene[idx], $"{kind}: implicit flat plane differed from ordinary layer at ({x},{y})");
                checkedRight++;
                if (aloneLayer[idx] != Vector4.Zero)
                {
                    checkedTextAndEdge++;
                }
            }
        }
        Assert.IsGreaterThan(1000, checkedRight);
        Assert.IsGreaterThan(200, checkedTextAndEdge);

        // On an 8-bit sRGB output target, EVERY pixel > 1 px from the cut matches drawing the flat plane as a layer BIT-FOR-BIT.
        var aloneLayerPic = CreateRecorder(r =>
        {
            using (r.Layer(new LayerOptions { IsCutOnce = true }))
            {
                r.FillRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), Color.FromSrgb(235, 240, 248));
                r.StrokeRoundedRect(new RoundedRectF64(new RectF64(8, 12, 116, 84), 14), new Stroke(2), Colors.SteelBlue);
                r.DrawGlyphs(run, Colors.Black, textTransform);
            }
        }).Finish();
        uint[] srgbAlone, srgbCut;
        if (kind == PainterKind.Gpu)
        {
            using var srgbTarget = new GpuTarget(width, height, hasDepth: true, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var gpu = new VulkanRenderer(GpuTarget.Device);
            srgbAlone = srgbTarget.Draw<uint>(c => gpu.Render(c, srgbTarget.Framebuffer, aloneLayerPic, options));
            srgbCut = srgbTarget.Draw<uint>(c => gpu.Render(c, srgbTarget.Framebuffer, cutPic, options));
        }
        else
        {
            var rawAlone = new byte[width * height * 4];
            var rawCut = new byte[width * height * 4];
            var cpu = new BitmapRenderer();
            cpu.Render(new BitmapSpan(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawAlone, width * 4), aloneLayerPic, options);
            cpu.Render(new BitmapSpan(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawCut, width * 4), cutPic, options);
            srgbAlone = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawAlone).ToArray();
            srgbCut = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawCut).ToArray();
        }
        for (var y = 0; y < height; y++)
        {
            for (var x = 66; x < width; x++)
            {
                var idx = y * width + x;
                Assert.AreEqual(srgbAlone[idx], srgbCut[idx], $"{kind} sRGB pixel mismatch at ({x},{y})");
            }
        }

        // Verify the cutter actually crossed and drew in front on the left side (x < 62).
        var frontPixels = 0;
        for (var y = 24; y < 72; y++)
        {
            for (var x = 44; x < 62; x++)
            {
                if (cutScene[y * width + x].X > 0.6f && cutScene[y * width + x].Y < 0.1f)
                {
                    frontPixels++;
                }
            }
        }
        Assert.IsGreaterThan(100, frontPixels, "Cutter must actually cross in front on the left side.");

        // 3. Explicit orthographic rotated Plane (constant w) in a split component matches alone layer bit-for-bit away from cut.
        var ortho = Matrix4x4F64.CreateRotationZ(0.2) * Matrix4x4F64.CreateTranslation(64, 48, 0);
        var ortho2D = Matrix3x2F64.CreateRotation(0.2) * Matrix3x2F64.CreateTranslation(64, 48);
        var orthoAlone = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { IsCutOnce = true }, ortho2D))
            {
                r.FillRoundedRect(new RoundedRectF64(new RectF64(-50, -30, 50, 30), 10), Colors.SteelBlue);
                r.DrawGlyphs(run, Colors.White, Matrix3x2F64.CreateTranslation(-36, 6));
            }
        }, transparentOptions);
        var orthoCut = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Plane(ortho))
                {
                    r.FillRoundedRect(new RoundedRectF64(new RectF64(-50, -30, 50, 30), 10), Colors.SteelBlue);
                    r.DrawGlyphs(run, Colors.White, Matrix3x2F64.CreateTranslation(-36, 6));
                }
                using (r.Plane(cutter))
                {
                    r.FillRect(new RectF64(-24, -30, 24, 30), Colors.Crimson);
                }
            }
        }, transparentOptions);
        AssertNoMissedPlanes(painter);

        var orthoChecked = 0;
        var orthoOuterEdgeChecked = 0;
        var skippedOverBehindCutter = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 66; x < width; x++)
            {
                var idx = y * width + x;
                // Pixels in x = 66..85 where the rotated card is transparent or semi-transparent (0 <= alpha < 1)
                // legitimately show the crimson cutter lying behind z = 0 (at x = 64..85, y = 18..78).
                // Every other pixel (all opaque interior/text pixels for x >= 66, plus all outer rounded edges and
                // transparent surroundings for x >= 86) must match orthoAlone BIT-FOR-BIT.
                if (x >= 86 || orthoAlone[idx].W == 1f)
                {
                    Assert.AreEqual(orthoAlone[idx], orthoCut[idx], $"{kind}: explicit constant-w plane differed from ordinary layer at ({x},{y})");
                    orthoChecked++;
                    if (x >= 86 && orthoAlone[idx].W is > 0f and < 1f)
                    {
                        orthoOuterEdgeChecked++;
                    }
                }
                else
                {
                    // Verify skipped pixels are strictly the non-opaque border/exterior over the cutter's x range.
                    Assert.IsLessThan(1f, orthoAlone[idx].W);
                    skippedOverBehindCutter++;
                }
            }
        }
        Assert.IsGreaterThan(4500, orthoChecked, "Most of the x >= 66 half must be verified bit-for-bit.");
        Assert.IsGreaterThan(20, orthoOuterEdgeChecked, "Outer antialiased edges of the rotated flat card must be verified bit-for-bit.");
        Assert.IsLessThanOrEqualTo(750, skippedOverBehindCutter, $"Unexpectedly many skipped non-opaque pixels over behind cutter: {skippedOverBehindCutter}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TextInSpace_IsAlwaysGray_EvenWithoutCuts(PainterKind kind)
    {
        // Text inside Space() is always gray even in unsplit components so it doesn't jump while cards turn.
        const int width = 128, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "GrayText", 18);

        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                // Unsplit implicit flat run
                r.DrawGlyphs(run, Colors.Black, Matrix3x2F64.CreateTranslation(8, 24));
                // Unsplit flat explicit plane (different Z, no contact)
                using (r.Plane(Matrix4x4F64.CreateTranslation(8, 50, 10)))
                {
                    r.DrawGlyphs(run, Colors.Black);
                }
            }
        }).Finish();

        var gray = DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None });
        var withLcdOption = DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb });
        AssertPixelsExact(gray, withLcdOption, $"{kind}: text in unsplit Space must be gray regardless of SubpixelOrder");

        if (painter.Renderer is { } gpu)
        {
            Assert.AreEqual(0, gpu.PlaneDraws, "Unsplit flat planes in Space must not rasterize any plane page.");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ClipAroundShapesAndPlane_InSpace_PreservesNestedClipsAndSplits(PainterKind kind)
    {
        // Clip { shape, Plane, shape } with nested clips in both unsplit and split components.
        const int width = 112, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var outerClip = new RectF64(10, 10, 102, 86);
        var innerClip = new RoundedRectF64(new RectF64(20, 18, 92, 78), 14);
        var mA = Matrix4x4F64.CreateRotationY(0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 48, 0);

        var pixels = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Clip(outerClip))
                {
                    r.FillRect(new RectF64(0, 0, width, height), Color.FromSrgb(220, 230, 240));
                    using (r.Clip(innerClip))
                    {
                        using (r.Plane(mA)) r.FillRect(new RectF64(-40, -34, 40, 34), Colors.Crimson);
                        using (r.Plane(mB)) r.FillRect(new RectF64(-40, -34, 40, 34), Colors.RoyalBlue);
                    }
                    r.FillRect(new RectF64(0, 0, 26, height), Colors.Gold);
                }
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        // Compare pixel-for-pixel against the equivalent scene where each child carries its own explicit clip stack.
        var perChildClipped = painter.Draw(r =>
        {
            using (r.Space())
            {
                using (r.Clip(outerClip))
                {
                    r.FillRect(new RectF64(0, 0, width, height), Color.FromSrgb(220, 230, 240));
                }
                using (r.Clip(outerClip))
                using (r.Clip(innerClip))
                using (r.Plane(mA))
                {
                    r.FillRect(new RectF64(-40, -34, 40, 34), Colors.Crimson);
                }
                using (r.Clip(outerClip))
                using (r.Clip(innerClip))
                using (r.Plane(mB))
                {
                    r.FillRect(new RectF64(-40, -34, 40, 34), Colors.RoyalBlue);
                }
                using (r.Clip(outerClip))
                {
                    r.FillRect(new RectF64(0, 0, 26, height), Colors.Gold);
                }
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);
        AssertPixelsExact(perChildClipped, pixels, $"{kind}: ClipAroundShapesAndPlane vs explicit per-child clips");

        // Sanity checks on distinct regions so both images cannot be trivially blank.
        Assert.AreEqual(Colors.White.ToLinear(), pixels[4 * width + 4], "Outside outer clip must stay White.");
        Assert.IsGreaterThan(0.9f, pixels[48 * width + 14].X);
        Assert.IsGreaterThan(0.65f, pixels[48 * width + 96].Y);
        var leftCard = pixels[48 * width + 42];
        var rightCard = pixels[48 * width + 70];
        Assert.IsTrue((leftCard.X > 0.6f && rightCard.Z > 0.4f) || (rightCard.X > 0.6f && leftCard.Z > 0.4f),
            $"Both crossing cards must be visible inside innerClip: left={leftCard}, right={rightCard}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void NestedSpaceAndLayerDirectlyInSpace_FlattenAtZZero(PainterKind kind)
    {
        // Space() and Layer() directly inside Space() flatten at z = 0; Space() inside Plane() flattens into that plane's page.
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var cutter = Matrix4x4F64.CreateRotationY(0.85) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var innerTilt = Matrix4x4F64.CreateRotationX(0.4) * Matrix4x4F64.CreatePerspective(220) * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var nestedFlat = painter.Draw(r =>
        {
            using (r.Space())
            {
                // Nested Space directly inside Space -> flattened at z = 0 (does NOT merge into outer 3D space)
                using (r.Space())
                {
                    using (r.Plane(innerTilt)) r.FillRect(new RectF64(-32, -24, 32, 24), Colors.SteelBlue);
                }
                // Cutter at z > 0 on left, z < 0 on right
                using (r.Plane(cutter)) r.FillRect(new RectF64(-24, -24, 24, 24), Colors.Crimson);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        // Right of x = 48 (cutter behind z = 0) -> SteelBlue in front; left of x = 48 (cutter in front of z = 0) -> Crimson in front.
        Assert.IsGreaterThan(0.6f, nestedFlat[48 * width + 36].X, "Cutter should be in front of flattened nested space on left.");
        Assert.IsGreaterThan(0.3f, nestedFlat[48 * width + 60].Z, "Flattened nested space should be in front of cutter on right.");
        Assert.IsLessThan(0.25f, nestedFlat[48 * width + 60].X);

        // Space() inside a Plane() flattens into the parent plane's page.
        var spaceInPlane = painter.Draw(r =>
        {
            using (r.Plane(Matrix4x4F64.CreateRotationX(0.35) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(48, 48, 0)))
            {
                using (r.Space())
                {
                    var m1 = Matrix4x4F64.CreateRotationY(0.7) * Matrix4x4F64.CreatePerspective(200);
                    var m2 = Matrix4x4F64.CreateRotationY(-0.7) * Matrix4x4F64.CreatePerspective(200);
                    using (r.Plane(m1)) r.FillRect(new RectF64(-28, -22, 28, 22), Colors.Crimson);
                    using (r.Plane(m2)) r.FillRect(new RectF64(-28, -22, 28, 22), Colors.RoyalBlue);
                }
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);
        Assert.IsTrue(spaceInPlane[48 * width + 36].X > 0.5f || spaceInPlane[48 * width + 60].X > 0.5f);
        Assert.IsTrue(spaceInPlane[48 * width + 36].Z > 0.4f || spaceInPlane[48 * width + 60].Z > 0.4f);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void RedrawHistory_200RandomSpacePairs_MatchCompleteFrame(PainterKind kind)
    {
        // 200 random pairs of spaces on an 8-bit sRGB target (perspective cards, constant-w cards,
        // half-transparent cards, flat runs between planes with shapes changing and blend modes appearing/disappearing,
        // transitive A-B-C chains, moves/resizes/reorders/clips) redrawn with RedrawHistory must match complete frames bit-for-bit.
        const int width = 96, height = 96;
        var rng = new Random(18020005);
        var size = new Size32(width, height);
        var bg = Colors.White;
        var baseOptions = new RenderOptions { Background = bg };

        Color[] palette =
        [
            Colors.Crimson,
            Colors.RoyalBlue,
            Colors.SeaGreen,
            Colors.Gold,
            Colors.MediumPurple.WithAlpha(0.55),
            Colors.Coral.WithAlpha(0.65),
        ];

        VulkanRenderer? gpuRenderer = null;
        using var gpuTarget = kind == PainterKind.Gpu ? new GpuTarget(width, height, hasDepth: true, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb) : null;
        RendererPool.Rented rented = default;
        if (kind == PainterKind.Gpu)
        {
            rented = RendererPool.Rent(out gpuRenderer);
        }
        try
        {
        var cpuRenderer = kind == PainterKind.Cpu ? new BitmapRenderer() : null;
        var cpuCurBuf = kind == PainterKind.Cpu ? new byte[width * height * 4] : null;
        var cpuExpBuf = kind == PainterKind.Cpu ? new byte[width * height * 4] : null;

        var beforeItems = new List<RandomSpaceItem>();
        var afterItems = new List<RandomSpaceItem>();

        for (var pairIdx = 0; pairIdx < 200; pairIdx++)
        {
            beforeItems.Clear();
            afterItems.Clear();

            var count = 2 + rng.Next(4); // 2..5 items
            if (pairIdx % 5 == 0)
            {
                // Explicit transitive chain: A touches B, B touches C, plus a flat run between them.
                beforeItems.Add(new(IsFlatRun: false, new RectF64(-18, -20, 18, 20), MakeMatrix(28, 48, 0.5, 0.1, 0), palette[0], false, false));
                beforeItems.Add(new(IsFlatRun: true, new RectF64(18, 20, 78, 76), Matrix4x4F64.Identity, palette[4], false, rng.Next(3) == 0));
                beforeItems.Add(new(IsFlatRun: false, new RectF64(-24, -20, 24, 20), MakeMatrix(48, 48, -0.5, 0.0, 0), palette[1], false, false));
                beforeItems.Add(new(IsFlatRun: false, new RectF64(-18, -20, 18, 20), MakeMatrix(68, 48, 0.5, -0.1, 0), palette[2], false, false));
            }
            else
            {
                for (var i = 0; i < count; i++)
                {
                    beforeItems.Add(MakeRandomItem(rng, palette[i % palette.Length]));
                }
            }

            afterItems.AddRange(beforeItems);
            switch (pairIdx % 9)
            {
                case 0: // Turn / move one item
                {
                    var idx = rng.Next(afterItems.Count);
                    var c = afterItems[idx];
                    afterItems[idx] = c.IsFlatRun
                        ? c with { Rect = new RectF64(10 + rng.Next(20), 10 + rng.Next(20), 60 + rng.Next(30), 60 + rng.Next(30)) }
                        : c with { Matrix = MakeMatrix(48 + (rng.NextDouble() - 0.5) * 40, 48 + (rng.NextDouble() - 0.5) * 30, (rng.NextDouble() - 0.5) * 1.4, (rng.NextDouble() - 0.5) * 0.8, (rng.NextDouble() - 0.5) * 16) };
                    break;
                }
                case 1: // Add an item
                    afterItems.Add(MakeRandomItem(rng, palette[afterItems.Count % palette.Length]));
                    break;
                case 2: // Remove an item
                    afterItems.RemoveAt(rng.Next(afterItems.Count));
                    break;
                case 3: // Resize an item
                {
                    var idx = rng.Next(afterItems.Count);
                    var c = afterItems[idx];
                    afterItems[idx] = c.IsFlatRun
                        ? c with { Rect = new RectF64(12, 12, 84, 84) }
                        : c with { Rect = new RectF64(-28, -24, 28, 24) };
                    break;
                }
                case 4: // Reorder two items
                    if (afterItems.Count >= 2)
                    {
                        (afterItems[0], afterItems[1]) = (afterItems[1], afterItems[0]);
                    }
                    break;
                case 5: // Color-only change (structure identical -> only changed item dirtied!)
                {
                    var idx = rng.Next(afterItems.Count);
                    var c = afterItems[idx];
                    afterItems[idx] = c with { Color = palette[(pairIdx + 3) % palette.Length] };
                    break;
                }
                case 6: // Toggle clip on one item
                {
                    var idx = rng.Next(afterItems.Count);
                    var c = afterItems[idx];
                    afterItems[idx] = c with { HasClip = !c.HasClip };
                    break;
                }
                case 7: // Toggle Multiply blend mode inside a flat run (must dirty whole space when effects change!)
                {
                    var runIdx = afterItems.FindIndex(static it => it.IsFlatRun);
                    if (runIdx < 0)
                    {
                        beforeItems.Add(new(IsFlatRun: true, new RectF64(16, 16, 80, 80), Matrix4x4F64.Identity, palette[3], false, HasBlendMode: false));
                        afterItems.Add(new(IsFlatRun: true, new RectF64(16, 16, 80, 80), Matrix4x4F64.Identity, palette[3], false, HasBlendMode: true));
                    }
                    else
                    {
                        afterItems[runIdx] = afterItems[runIdx] with { HasBlendMode = !afterItems[runIdx].HasBlendMode };
                    }
                    break;
                }
                default: // Toggle constant-w vs perspective on a plane
                {
                    var planeIdx = afterItems.FindIndex(static it => !it.IsFlatRun);
                    if (planeIdx >= 0)
                    {
                        var c = afterItems[planeIdx];
                        afterItems[planeIdx] = c with { Matrix = Matrix4x4F64.CreateRotationZ(0.25) * Matrix4x4F64.CreateTranslation(48, 48, 0) };
                    }
                    break;
                }
            }

            var picBefore = RecordSpace(beforeItems);
            var picAfter = RecordSpace(afterItems);
            var history = new RedrawHistory();

            history.Update(picBefore, baseOptions);
            var area0 = history.GetArea(size, age: 0);
            uint[] current;
            if (kind == PainterKind.Gpu)
            {
                current = gpuTarget!.Draw<uint>(cmd => gpuRenderer!.Render(cmd, gpuTarget.Framebuffer, picBefore, baseOptions with { Area = area0 }));
            }
            else
            {
                cpuRenderer!.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, cpuCurBuf!, width * 4), picBefore, baseOptions with { Area = area0 });
                current = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(cpuCurBuf!).ToArray();
            }
            history.EndFrame(default);

            history.Update(picAfter, baseOptions);
            var dirty = history.GetArea(size, age: 1);
            if (!dirty.IsEmpty)
            {
                if (kind == PainterKind.Gpu)
                {
                    current = gpuTarget!.DrawOver<uint>(cmd => gpuRenderer!.Render(cmd, gpuTarget.Framebuffer, picAfter, baseOptions with { Area = dirty }));
                }
                else
                {
                    cpuRenderer!.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, cpuCurBuf!, width * 4), picAfter, baseOptions with { Area = dirty });
                    current = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(cpuCurBuf!).ToArray();
                }
            }
            history.EndFrame(default);

            uint[] expected;
            if (kind == PainterKind.Gpu)
            {
                expected = gpuTarget!.Draw<uint>(cmd => gpuRenderer!.Render(cmd, gpuTarget.Framebuffer, picAfter, baseOptions));
            }
            else
            {
                cpuRenderer!.Render(new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, cpuExpBuf!, width * 4), picAfter, baseOptions);
                expected = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(cpuExpBuf!).ToArray();
            }

            for (var px = 0; px < expected.Length; px++)
            {
                Assert.AreEqual(expected[px], current[px], $"{kind}: RedrawHistory 8-bit sRGB pair #{pairIdx} (op={pairIdx % 9}) differed at pixel {px}");
            }
        }
        }
        finally
        {
            if (kind == PainterKind.Gpu)
            {
                rented.Dispose();
            }
        }

        static RandomSpaceItem MakeRandomItem(Random rng, Color color)
        {
            var pick = rng.Next(4);
            if (pick == 0)
            {
                // Implicit flat run at z = 0
                var x0 = 8 + rng.Next(24);
                var y0 = 8 + rng.Next(24);
                return new(IsFlatRun: true, new RectF64(x0, y0, x0 + 36 + rng.Next(28), y0 + 36 + rng.Next(28)), Matrix4x4F64.Identity, color, rng.Next(4) == 0, rng.Next(5) == 0);
            }
            var hw = 14 + rng.NextDouble() * 14;
            var hh = 14 + rng.NextDouble() * 14;
            var cx = 24 + rng.NextDouble() * 48;
            var cy = 24 + rng.NextDouble() * 48;
            if (pick == 1)
            {
                // Constant-w explicit plane (orthographic rotated in Z + translated)
                var rz = (rng.NextDouble() - 0.5) * 0.6;
                var dz = (rng.NextDouble() - 0.5) * 10;
                var m = Matrix4x4F64.CreateRotationZ(rz) * Matrix4x4F64.CreateTranslation(cx, cy, dz);
                return new(IsFlatRun: false, new RectF64(-hw, -hh, hw, hh), m, color, rng.Next(4) == 0, false);
            }
            var ry = (rng.NextDouble() - 0.5) * 1.3;
            var rx = (rng.NextDouble() - 0.5) * 0.9;
            var z = (rng.NextDouble() - 0.5) * 14;
            return new(IsFlatRun: false, new RectF64(-hw, -hh, hw, hh), MakeMatrix(cx, cy, ry, rx, z), color, rng.Next(4) == 0, false);
        }

        static Matrix4x4F64 MakeMatrix(double cx, double cy, double ry, double rx, double dz)
            => Matrix4x4F64.CreateRotationY(ry)
                * Matrix4x4F64.CreateRotationX(rx)
                * Matrix4x4F64.CreateTranslation(0, 0, dz)
                * Matrix4x4F64.CreatePerspective(240)
                * Matrix4x4F64.CreateTranslation(cx, cy, 0);

        static Picture RecordSpace(List<RandomSpaceItem> items)
        {
            var rec = new PictureRecorder();
            using (rec.Space())
            {
                foreach (var it in items)
                {
                    if (it.IsFlatRun)
                    {
                        if (it.HasClip)
                        {
                            using (rec.Clip(new RectF64(16, 16, 80, 80)))
                            {
                                DrawFlatRun(rec, it);
                            }
                        }
                        else
                        {
                            DrawFlatRun(rec, it);
                        }
                    }
                    else if (it.HasClip)
                    {
                        using (rec.Clip(new RectF64(16, 16, 80, 80)))
                        using (rec.Plane(it.Matrix))
                        {
                            rec.FillRect(it.Rect, it.Color);
                        }
                    }
                    else
                    {
                        using (rec.Plane(it.Matrix))
                        {
                            rec.FillRect(it.Rect, it.Color);
                        }
                    }
                }
            }
            return rec.Finish();

            static void DrawFlatRun(PictureRecorder rec, RandomSpaceItem it)
            {
                rec.FillRoundedRect(new RoundedRectF64(it.Rect, 6), it.Color);
                if (it.HasBlendMode)
                {
                    using (rec.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
                    {
                        rec.FillRect(new RectF64(it.Rect.Left + 6, it.Rect.Top + 6, it.Rect.Right - 6, it.Rect.Bottom - 6), Colors.SteelBlue.WithAlpha(0.7));
                    }
                }
            }
        }
    }

    private readonly record struct RandomSpaceItem(bool IsFlatRun, RectF64 Rect, Matrix4x4F64 Matrix, Color Color, bool HasClip, bool HasBlendMode);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PartialFrameAreas_AndTrim_MatchCompleteFrameBitForBit(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-32, -26, 32, 26);
        var mA = Matrix4x4F64.CreateRotationY(0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                r.FillRoundedRect(new RoundedRectF64(new RectF64(12, 12, 84, 84), 8), Color.FromSrgb(230, 236, 244));
                using (r.Plane(mA)) r.FillRect(rect, Colors.Crimson.WithAlpha(0.8));
                using (r.Plane(mB)) r.FillRect(rect, Colors.RoyalBlue.WithAlpha(0.8));
            }
        }).Finish();

        var options = new RenderOptions { Background = Colors.White };
        var full = DrawPicture(painter, pic, options);
        AssertNoMissedPlanes(painter);

        // Draw in 4 quadrants and assemble.
        var assembled = new Vector4[width * height];
        Rect32[] tiles = [new(0, 0, 48, 48), new(48, 0, 96, 48), new(0, 48, 48, 96), new(48, 48, 96, 96)];
        foreach (var tile in tiles)
        {
            var part = DrawPicture(painter, pic, options with { Area = tile });
            AssertNoMissedPlanes(painter);
            for (var y = tile.Top; y < tile.Bottom; y++)
            {
                for (var x = tile.Left; x < tile.Right; x++)
                {
                    assembled[y * width + x] = part[y * width + x];
                }
            }
        }
        AssertPixelsExact(full, assembled, $"{kind}: Space partial frames vs full frame");

        // Trim and draw again -> bit-for-bit identical.
        painter.Renderer?.Trim();
        var afterTrim = DrawPicture(painter, pic, options);
        AssertPixelsExact(full, afterTrim, $"{kind}: Space after Trim vs before Trim");
    }

    [TestMethod]
    public void Space_WithContinuesTarget_AndEncodedSrgb_MatchesReferenceAndBetweenRenderers()
    {
        // Compare EncodedSrgb crossing planes (and with a flat run below) against PlaneReference
        // blended in encoded sRGB, and verify GPU and CPU agree on both EncodedSrgb and ContinuesTarget.
        const int width = 96, height = 96;
        var rect = new RectF64(-28, -22, 28, 22);
        var flatRect = new RectF64(14, 14, 82, 82);
        var mA = Matrix4x4F64.CreateRotationY(0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var cA = Colors.Crimson.WithAlpha(0.5);
        var cB = Colors.RoyalBlue.WithAlpha(0.5);
        var cFlat = Colors.Gold.WithAlpha(0.5);
        var bg = Colors.White;

        var picTwo = CreateRecorder(r =>
        {
            using (r.Space())
            {
                using (r.Plane(mA)) r.FillRect(rect, cA);
                using (r.Plane(mB)) r.FillRect(rect, cB);
            }
        }).Finish();

        var picWithFlat = CreateRecorder(r =>
        {
            using (r.Space())
            {
                r.FillRect(flatRect, cFlat);
                using (r.Plane(mA)) r.FillRect(rect, cA);
                using (r.Plane(mB)) r.FillRect(rect, cB);
            }
        }).Finish();

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);

        // 1. Two half-transparent crossing cards in EncodedSrgb: GPU vs CPU and both vs encoded-sRGB PlaneReference.
        var encodedOpts = new RenderOptions { Background = bg, BlendSpace = BlendSpace.EncodedSrgb };
        var gpuTwo = DrawPicture(gpu, picTwo, encodedOpts);
        var cpuTwo = DrawPicture(cpu, picTwo, encodedOpts);
        AssertNoMissedPlanes(gpu);
        AssertPixelsNear(gpuTwo, cpuTwo, 1f / 16f + 0.015f, "EncodedSrgb two crossing planes GPU vs CPU");
        VerifyAgainstEncodedSrgbReference(
            [new(rect, mA), new(rect, mB)],
            [cA, cB],
            bg, width, height, gpuTwo, "GPU EncodedSrgb two crossing planes");
        VerifyAgainstEncodedSrgbReference(
            [new(rect, mA), new(rect, mB)],
            [cA, cB],
            bg, width, height, cpuTwo, "CPU EncodedSrgb two crossing planes");

        // 2. Same two crossing cards with a half-transparent flat run at z = 0: GPU vs CPU and both vs encoded-sRGB reference.
        var gpuFlat = DrawPicture(gpu, picWithFlat, encodedOpts);
        var cpuFlat = DrawPicture(cpu, picWithFlat, encodedOpts);
        AssertNoMissedPlanes(gpu);
        AssertPixelsNear(gpuFlat, cpuFlat, 1f / 16f + 0.015f, "EncodedSrgb crossing planes + flat run GPU vs CPU");
        VerifyAgainstEncodedSrgbReference(
            [new(flatRect, Matrix4x4F64.Identity), new(rect, mA), new(rect, mB)],
            [cFlat, cA, cB],
            bg, width, height, gpuFlat, "GPU EncodedSrgb crossing planes + flat run");
        VerifyAgainstEncodedSrgbReference(
            [new(flatRect, Matrix4x4F64.Identity), new(rect, mA), new(rect, mB)],
            [cFlat, cA, cB],
            bg, width, height, cpuFlat, "CPU EncodedSrgb crossing planes + flat run");

        // 3. ContinuesTarget over existing SeaGreen background in both renderers.
        foreach (var (painter, label) in new[] { (gpu, "Gpu"), (cpu, "Cpu") })
        {
            var combined = painter.Draw(r =>
            {
                r.FillRect(new RectF64(0, 0, width, height), Colors.SeaGreen);
                r.Draw(picTwo);
            }, new RenderOptions { Background = Colors.Black });

            var continued = painter.Draw(
                CreateRecorder(r => r.Draw(picTwo)),
                new RenderOptions { ContinuesTarget = true },
                ground: Colors.SeaGreen.ToLinear());
            AssertPixelsNear(combined, continued, 1e-3f, $"{label}: Space with ContinuesTarget");
        }

        static void VerifyAgainstEncodedSrgbReference(
            ReferencePlane[] planes, Color[] colors, Color background, int w, int h, Vector4[] actual, string label)
        {
            // Render exact 16x16 ray-cast reference composited in EncodedSrgb, then compare interior pixels in linear light.
            var encodedColors = new Vector4D[colors.Length];
            for (var i = 0; i < colors.Length; i++)
            {
                var (sr, sg, sb) = colors[i].ToEncodedSrgb();
                var a = (double)colors[i].A;
                encodedColors[i] = new Vector4D(sr * a, sg * a, sb * a, a);
            }
            var (br, bgc, bb) = background.ToEncodedSrgb();
            var encodedBg = new Vector4D(br, bgc, bb, 1.0);

            var hits = new List<ReferencePlaneHit>(planes.Length);
            var refPixels = new Vector4D[h, w];
            const double step = 1.0 / PlaneReference.SamplesPerAxis;
            const double invSamples = 1.0 / (PlaneReference.SamplesPerAxis * PlaneReference.SamplesPerAxis);

            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var sum = default(Vector4D);
                    for (var sy = 0; sy < PlaneReference.SamplesPerAxis; sy++)
                    {
                        var py = y + (sy + 0.5) * step;
                        for (var sx = 0; sx < PlaneReference.SamplesPerAxis; sx++)
                        {
                            var px = x + (sx + 0.5) * step;
                            PlaneReference.GetHitsAtSample(planes, px, py, hits);
                            var c = encodedBg;
                            for (var k = 0; k < hits.Count; k++)
                            {
                                var src = encodedColors[hits[k].PlaneIndex];
                                var invA = 1.0 - src.W;
                                c = new Vector4D(src.X + c.X * invA, src.Y + c.Y * invA, src.Z + c.Z * invA, src.W + c.W * invA);
                            }
                            sum += c;
                        }
                    }
                    var enc = sum * invSamples;
                    var lin = Color.FromEncodedSrgb(enc.X, enc.Y, enc.Z, enc.W).ToLinear();
                    refPixels[y, x] = new Vector4D(lin.X, lin.Y, lin.Z, lin.W);
                }
            }

            // Verify interior pixels (3x3 uniform in reference) closely match encoded-sRGB blending (linear blending would differ by > 0.08!).
            var interiorCount = 0;
            var maxInterior = 0.0;
            for (var y = 1; y < h - 1; y++)
            {
                for (var x = 1; x < w - 1; x++)
                {
                    var center = refPixels[y, x];
                    var uniform = true;
                    for (var dy = -1; dy <= 1 && uniform; dy++)
                    {
                        for (var dx = -1; dx <= 1 && uniform; dx++)
                        {
                            if (Vector4D.GetError(refPixels[y + dy, x + dx], center) > 1e-5)
                            {
                                uniform = false;
                            }
                        }
                    }
                    if (uniform)
                    {
                        interiorCount++;
                        var err = Vector4D.GetError(center, actual[y * w + x]);
                        maxInterior = Math.Max(maxInterior, err);
                    }
                }
            }
            Assert.IsGreaterThan(200, interiorCount, $"{label}: too few interior pixels");
            Assert.IsLessThanOrEqualTo(0.015, maxInterior, $"{label}: max interior error {maxInterior:F5} (linear-vs-encoded mixup?)");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Space_InTurnedFilteredLayerWithRegion_MatchesTurnedLayerWithoutFilter(PainterKind kind)
    {
        // OffsetFilter(default) is identity inside region, so pixels >= 2 px inside the turned region
        // must match the exact same Space rendered in a turned Layer without a filter.
        const int width = 112, height = 112;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-26, -20, 26, 20);
        var mA = Matrix4x4F64.CreateRotationY(0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var region = new RectF64(24, 24, 88, 88);
        var graph = new OffsetFilter(default) { Region = region };
        var turn = Matrix3x2F64.CreateRotation(0.35, new PointF64(56, 56));
        Assert.IsTrue(turn.TryInvert(out var invTurn));

        void DrawContent(PictureRecorder r)
        {
            using (r.Space())
            {
                r.FillRect(new RectF64(32, 32, 80, 80), Color.FromSrgb(230, 235, 245));
                using (r.Plane(mA)) r.FillRect(rect, Colors.Crimson);
                using (r.Plane(mB)) r.FillRect(rect, Colors.RoyalBlue);
            }
        }

        var filtered = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Filter = graph }, turn))
            {
                DrawContent(r);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        var plainTurned = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { IsCutOnce = true }, turn))
            {
                DrawContent(r);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        // Check every pixel at least 2 px inside the turned region against plainTurned (away from the 1-px cut seam).
        var innerRegion = region.Inflate(-2.5);
        var checkedPixels = 0;
        var redCount = 0;
        var blueCount = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var local = invTurn.Transform(new PointF64(x + 0.5, y + 0.5));
                if (!innerRegion.Contains(local))
                {
                    continue;
                }
                checkedPixels++;
                var fPx = filtered[y * width + x];
                var pPx = plainTurned[y * width + x];
                if (fPx.X > 0.6f && fPx.Y < 0.1f && fPx.Z < 0.2f) redCount++;
                if (fPx.Z > 0.45f && fPx.X < 0.2f) blueCount++;

                // Compare where plainTurned is locally uniform in a 3x3 neighborhood (avoiding 1-px resampling shift on the turned cut edge).
                var uniform = x > 0 && y > 0 && x + 1 < width && y + 1 < height;
                for (var dy = -1; dy <= 1 && uniform; dy++)
                {
                    for (var dx = -1; dx <= 1 && uniform; dx++)
                    {
                        if (Vector4D.GetError(plainTurned[(y + dy) * width + (x + dx)], pPx) > 0.02)
                        {
                            uniform = false;
                        }
                    }
                }
                if (uniform)
                {
                    var err = Vector4D.GetError(pPx, fPx);
                    Assert.IsLessThanOrEqualTo(0.02, err, $"{kind}: filtered region diverged from plain turned layer at ({x},{y}): plain={pPx}, filtered={fPx}");
                }
            }
        }
        Assert.IsGreaterThan(2000, checkedPixels);
        Assert.IsGreaterThan(80, redCount, $"{kind}: Crimson card missing inside turned filtered region");
        Assert.IsGreaterThan(80, blueCount, $"{kind}: RoyalBlue card missing inside turned filtered region");
    }

    [TestMethod]
    public void SplitComponent_WithMaxTextures2_RendersAllFourCrossingPlanes()
    {
        // Few textures (maxTextures = 2) splits a seamless plane pass into multiple batches cleanly.
        const int width = 96, height = 96;
        var rect = new RectF64(-26, -26, 26, 26);
        Color[] colors = [Colors.Crimson, Colors.RoyalBlue, Colors.SeaGreen, Colors.Gold];
        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                for (var i = 0; i < 4; i++)
                {
                    var m = Matrix4x4F64.CreateRotationY(-0.9 + 0.6 * i)
                        * Matrix4x4F64.CreateRotationX(-0.3 + 0.2 * i)
                        * Matrix4x4F64.CreatePerspective(240)
                        * Matrix4x4F64.CreateTranslation(48, 48, 0);
                    using (r.Plane(m)) r.FillRect(rect, colors[i]);
                }
            }
        }).Finish();

        using var target = new GpuTarget(width, height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxTextures: 2);
        var result = default(RenderResult);
        var pixels = target.Draw<Vector4>(c => result = renderer.Render(c, target.Framebuffer, pic, new RenderOptions { Background = Colors.White }));
        Assert.IsTrue(result.IsComplete, $"maxTextures=2 omitted: {result.OmittedBy}");
        Assert.IsTrue(result.ReducedBy.HasFlag(RenderLimitKinds.SeamlessLayers));
        Assert.AreEqual(0, renderer.MissedPlanes);

        // Verify all 4 colors appear in the rendered image.
        var found = new bool[4];
        for (var i = 0; i < pixels.Length; i++)
        {
            for (var c = 0; c < 4; c++)
            {
                if (Vector4.Distance(pixels[i], colors[c].ToLinear()) < 0.05f)
                {
                    found[c] = true;
                }
            }
        }
        for (var c = 0; c < 4; c++)
        {
            Assert.IsTrue(found[c], $"Plane {c} missing with maxTextures = 2.");
        }
    }

    [TestMethod]
    public void SplitComponent_SmallMaxBufferSize_FallsBackWithSeamlessLayersLimit()
    {
        // When seamless cell lists do not fit in maxBufferSize, ReducedBy reports SeamlessLayers and
        // pieces still render back-to-front with ordinary edges.
        // Small maxBufferSize (4096 bytes: enough for edges/instances, too small for seamless cell lists of 4 crossing cards) forces fallback to ordinary edges.
        const int width = 256, height = 256;
        var rect = new RectF64(-90, -80, 90, 80);
        Color[] colors = [Colors.Crimson, Colors.RoyalBlue, Colors.SeaGreen, Colors.Gold];
        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                for (var i = 0; i < 4; i++)
                {
                    var m = Matrix4x4F64.CreateRotationY(-0.9 + 0.6 * i)
                        * Matrix4x4F64.CreateRotationX(-0.2 + 0.15 * i)
                        * Matrix4x4F64.CreatePerspective(400)
                        * Matrix4x4F64.CreateTranslation(128, 128, 0);
                    using (r.Plane(m)) r.FillRect(rect, colors[i]);
                }
            }
        }).Finish();

        using var target = new GpuTarget(width, height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxBufferSize: 16384);
        renderer.Lists.MaxEntries = 32; // Force seamless cell list overflow while leaving full edge/instance room
        var result = default(RenderResult);
        var pixels = target.Draw<Vector4>(c => result = renderer.Render(c, target.Framebuffer, pic, new RenderOptions { Background = Colors.White }));
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.SeamlessLayers }, result, $"Expected SeamlessLayers fallback only, got {result}");

        // Crossing planes must still be rendered back-to-front in the fallback path.
        var redCount = 0;
        var blueCount = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].X > 0.6f && pixels[i].Y < 0.1f) redCount++;
            if (pixels[i].Z > 0.45f && pixels[i].X < 0.2f) blueCount++;
        }
        Assert.IsGreaterThan(500, redCount, "Crimson card missing in SeamlessLayers fallback.");
        Assert.IsGreaterThan(500, blueCount, "RoyalBlue card missing in SeamlessLayers fallback.");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Space_MoreThan256Planes_ReportsPlanesLimitAndStillSorts(PainterKind kind)
    {
        const int width = 96, height = 96;
        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                // 260 tiny planes (> PlaneSpace.MaxSplitPlanes = 256): back ones Crimson, frontmost RoyalBlue at center.
                for (var i = 0; i < 259; i++)
                {
                    var x = 8 + (i % 16) * 5;
                    var y = 8 + (i / 16) * 5;
                    var m = Matrix4x4F64.CreateTranslation(x, y, -20 + i * 0.05) * Matrix4x4F64.CreatePerspective(300);
                    using (r.Plane(m)) r.FillRect(new RectF64(-2, -2, 2, 2), Colors.Crimson);
                }
                var front = Matrix4x4F64.CreateTranslation(48, 48, 30) * Matrix4x4F64.CreatePerspective(300);
                using (r.Plane(front)) r.FillRect(new RectF64(-12, -12, 12, 12), Colors.RoyalBlue);
            }
        }).Finish();

        RenderResult result;
        Vector4[] pixels;
        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(width, height, hasDepth: true);
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            result = default;
            pixels = target.Draw<Vector4>(c => result = renderer.Render(c, target.Framebuffer, pic, new RenderOptions { Background = Colors.White }));
        }
        else
        {
            var raw = new byte[width * height * 8];
            var target = new BitmapSpan(new Size32(width, height), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, raw, width * 8);
            var renderer = new BitmapRenderer();
            result = renderer.Render(target, pic, new RenderOptions { Background = Colors.White });
            pixels = DecodeF16(raw, width * height);
        }

        Assert.AreEqual(RenderLimitKinds.Planes, result.ReducedBy & RenderLimitKinds.Planes, $"{kind}: expected RenderLimitKinds.Planes for 260 planes, got {result}");
        // Frontmost RoyalBlue plane at center (48, 48) must be visible in front.
        Assert.IsGreaterThan(0.45f, pixels[48 * width + 48].Z, $"{kind}: frontmost plane should sort in front when split-limited.");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CrossingSpace10Planes_AllocatesNothingInSteadyState(PainterKind kind)
    {
        const int width = 256, height = 192;
        var recorder = new PictureRecorder();
        var options = new RenderOptions { Background = Colors.White };

        void RecordTurning(double angle)
        {
            recorder.Clear();
            using (recorder.Space())
            {
                for (var i = 0; i < 10; i++)
                {
                    var a = angle + i * 0.314;
                    var m = Matrix4x4F64.CreateRotationY(a)
                        * Matrix4x4F64.CreateRotationX(0.2 * Math.Sin(a))
                        * Matrix4x4F64.CreatePerspective(360)
                        * Matrix4x4F64.CreateTranslation(128 + (i - 4.5) * 14, 96, 0);
                    using (recorder.Plane(m, new PlaneOptions { Scale = 1.5 }))
                    {
                        recorder.FillRect(new RectF64(-36, -28, 36, 28), Color.FromSrgb((byte)(40 + i * 20), (byte)(80 + i * 12), (byte)(200 - i * 15)));
                    }
                }
            }
        }

        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(width, height, hasDepth: true);
            using var rented = RendererPool.Rent(out var renderer);
            using var commands = GpuTarget.Device.CreateCommandBuffer();
            var bytes = AllocatedBytes.Count(
                () =>
                {
                    // Warm up enough turning frames for EdgeStore's 2-page pool (one-time 2,288 B Page+DeviceBuffer),
                    // PlaneTargets, LayerTargets, and CellLists to reach steady state.
                    for (var i = 0; i < 60; i++) DrawGpu(0.05 + (i % 20) * 0.03);
                },
                () =>
                {
                    for (var i = 0; i < 20; i++) DrawGpu(0.06 + (i % 10) * 0.03);
                });
            Assert.AreEqual(0L, bytes, $"GPU steady-state crossing space allocated {bytes} B.");

            void DrawGpu(double angle)
            {
                RecordTurning(angle);
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, options);
                commands.End();
                GpuTarget.Device.Submit(commands);
                GpuTarget.Device.WaitForIdle();
                commands.Reset();
            }
        }
        else
        {
            var bitmap = new WritableBitmap(new Size32(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
            var renderer = new BitmapRenderer { MaxThreads = 1 };
            var bytes = AllocatedBytes.Count(
                () =>
                {
                    for (var i = 0; i < 30; i++) DrawCpu(0.05 + i * 0.03);
                },
                () =>
                {
                    for (var i = 0; i < 10; i++) DrawCpu(0.06 + i * 0.03);
                });
            Assert.AreEqual(0L, bytes, $"CPU steady-state crossing space allocated {bytes} B.");

            void DrawCpu(double angle)
            {
                RecordTurning(angle);
                renderer.Render(bitmap, recorder, options);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CrossingSpace10Planes_AutomaticScale_AllocatesNothingInSteadyState(PainterKind kind)
    {
        const int width = 256, height = 192;
        var recorder = new PictureRecorder();
        var options = new RenderOptions { Background = Colors.White };

        void RecordTurning(double angle)
        {
            recorder.Clear();
            using (recorder.Space())
            {
                for (var i = 0; i < 10; i++)
                {
                    var a = angle + i * 0.314;
                    var m = Matrix4x4F64.CreateRotationY(a)
                        * Matrix4x4F64.CreateRotationX(0.25 * Math.Sin(a))
                        * Matrix4x4F64.CreatePerspective(360)
                        * Matrix4x4F64.CreateTranslation(128 + (i - 4.5) * 14, 96, 0);
                    using (recorder.Plane(m))
                    {
                        recorder.FillRect(new RectF64(-36, -28, 36, 28), Color.FromSrgb((byte)(40 + i * 20), (byte)(80 + i * 12), (byte)(200 - i * 15)));
                    }
                }
            }
        }

        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(width, height, hasDepth: true);
            using var rented = RendererPool.Rent(out var renderer);
            using var commands = GpuTarget.Device.CreateCommandBuffer();

            // Warm up before AllocatedBytes.Count so EdgeStore's 2-page pool, PlaneTargets, and LayerTargets settle across all scale steps.
            for (var round = 0; round < 6; round++)
            {
                for (var i = 0; i < 20; i++) DrawGpu(0.05 + i * 0.06);
            }

            var bytes = AllocatedBytes.Count(
                () =>
                {
                    for (var i = 0; i < 20; i++) DrawGpu(0.05 + i * 0.06);
                },
                () =>
                {
                    for (var i = 0; i < 20; i++) DrawGpu(0.05 + i * 0.06);
                });
            Assert.AreEqual(0L, bytes, $"GPU steady-state automatic-scale crossing space allocated {bytes} B.");

            void DrawGpu(double angle)
            {
                RecordTurning(angle);
                commands.Begin(CommandBufferBeginFlags.OneTime);
                renderer.Render(commands, target.Framebuffer, recorder, options);
                commands.End();
                GpuTarget.Device.Submit(commands);
                GpuTarget.Device.WaitForIdle();
                commands.Reset();
            }
        }
        else
        {
            var bitmap = new WritableBitmap(new Size32(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
            var renderer = new BitmapRenderer { MaxThreads = 1 };
            // A 20-frame turning round revisits every LightSurface capacity bucket within LightSurfaces.MaxIdleFrames (60), so no bucket is evicted by age.
            var bytes = AllocatedBytes.Count(
                () =>
                {
                    for (var round = 0; round < 2; round++)
                        for (var i = 0; i < 20; i++) DrawCpu(0.05 + i * 0.06);
                },
                () =>
                {
                    for (var i = 0; i < 20; i++) DrawCpu(0.05 + i * 0.06);
                });
            Assert.AreEqual(0L, bytes, $"CPU steady-state automatic-scale crossing space allocated {bytes} B.");

            void DrawCpu(double angle)
            {
                RecordTurning(angle);
                renderer.Render(bitmap, recorder, options);
            }
        }
    }

    private static Vector4[] DecodeF16(byte[] raw, int pixelCount)
    {
        var halves = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(raw);
        var pixels = new Vector4[pixelCount];
        for (var i = 0; i < pixelCount; i++)
        {
            var b = i * 4;
            pixels[i] = new((float)halves[b], (float)halves[b + 1], (float)halves[b + 2], (float)halves[b + 3]);
        }
        return pixels;
    }

    private static void VerifySpaceAgainstReference(
        Vector4D[,] reference,
        Vector4[] actual,
        int width,
        int height,
        Color background,
        double maxEdgeError,
        double maxInteriorError,
        string label)
    {
        var bg = background.ToLinear();
        var maxEdge = 0.0;
        var maxInterior = 0.0;
        var interiorCount = 0;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var refPx = reference[y, x];
                var actPx = actual[y * width + x];
                var err = Vector4D.GetError(refPx, actPx);

                var isUniform3x3 = x > 0 && y > 0 && x + 1 < width && y + 1 < height;
                if (isUniform3x3)
                {
                    for (var dy = -1; dy <= 1 && isUniform3x3; dy++)
                    {
                        for (var dx = -1; dx <= 1 && isUniform3x3; dx++)
                        {
                            if (Vector4D.GetError(reference[y + dy, x + dx], refPx) > 1e-6)
                            {
                                isUniform3x3 = false;
                            }
                        }
                    }
                }

                if (isUniform3x3)
                {
                    interiorCount++;
                    maxInterior = Math.Max(maxInterior, err);
                }
                else
                {
                    maxEdge = Math.Max(maxEdge, err);
                }

                // Pure opaque interior (no background in 16x16 rays): background must not leak.
                if (Vector4D.GetError(refPx, bg) > 0.5 && isUniform3x3)
                {
                    Assert.IsLessThanOrEqualTo(maxInteriorError, err, $"{label}: interior mismatch at ({x},{y}): ref={refPx}, act={actPx}");
                }
            }
        }

        Assert.IsGreaterThan(200, interiorCount, $"{label}: too few interior pixels");
        Assert.IsLessThanOrEqualTo(maxInteriorError, maxInterior, $"{label}: max interior error {maxInterior:F5}");
        Assert.IsLessThanOrEqualTo(maxEdgeError, maxEdge, $"{label}: max edge error {maxEdge:F5}");
    }

    private static void AssertNoMissedPlanes(TestPainter painter)
    {
        if (painter.Renderer is { } gpu)
        {
            Assert.AreEqual(0, gpu.MissedPlanes, "Prepared plane/space lookup missed a visible entry.");
        }
    }

    private static PictureRecorder CreateRecorder(Action<PictureRecorder> draw)
    {
        var r = new PictureRecorder();
        draw(r);
        return r;
    }

    private static Vector4[] DrawPicture(TestPainter painter, Picture picture, RenderOptions options)
        => painter.Draw(r => r.Draw(picture), options);

    private static void AssertPixelsExact(Vector4[] expected, Vector4[] actual, string label)
    {
        Assert.AreEqual(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], $"{label} differed at pixel {i}");
        }
    }

    private static void AssertPixelsNear(Vector4[] expected, Vector4[] actual, float tolerance, string label)
    {
        Assert.AreEqual(expected.Length, actual.Length);
        var maxDiff = 0f;
        var worst = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            var diff = Vector4.Abs(expected[i] - actual[i]);
            var d = MathF.Max(MathF.Max(diff.X, diff.Y), MathF.Max(diff.Z, diff.W));
            if (d > maxDiff)
            {
                maxDiff = d;
                worst = i;
            }
        }
        Assert.IsLessThanOrEqualTo(tolerance, maxDiff, $"{label}: max channel diff {maxDiff:F5} at pixel {worst} (expected={expected[worst]}, actual={actual[worst]})");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void DeeplyNestedSpaces_20000Levels_ReportNestingWithoutStackOverflow(PainterKind kind)
    {
        var r = new PictureRecorder();
        for (var i = 0; i < 20_000; i++)
        {
            r.Space();
        }
        r.FillRect(new RectF64(0, 0, 8, 8), Colors.Red);
        var pic = r.Finish();

        using var painter = new TestPainter(kind, 16, 16);
        _ = painter.Draw(rec => rec.Draw(pic), new RenderOptions { Background = Colors.Black });
        Assert.IsTrue((painter.Result.OmittedBy & RenderLimitKinds.Nesting) != 0, $"Expected Nesting limit, got {painter.Result}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SameSpacePictureUnderTwoDisjointClips_PreparesAllVisiblePlanes(PainterKind kind)
    {
        var rec = new PictureRecorder();
        using (rec.Space())
        {
            using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
            {
                rec.FillRect(new RectF64(4, 16, 24, 80), Colors.Red);
            }
            using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1 }))
            {
                rec.FillRect(new RectF64(72, 16, 92, 80), Colors.Blue);
            }
        }
        var spacePic = rec.Finish();

        using var painter = new TestPainter(kind, 96, 96);
        var forward = painter.Draw(r =>
        {
            using (r.Clip(new RectF64(0, 0, 48, 96)))
            {
                r.Draw(spacePic);
            }
            using (r.Clip(new RectF64(48, 0, 96, 96)))
            {
                r.Draw(spacePic);
            }
        }, new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(painter);

        var reversed = painter.Draw(r =>
        {
            using (r.Clip(new RectF64(48, 0, 96, 96)))
            {
                r.Draw(spacePic);
            }
            using (r.Clip(new RectF64(0, 0, 48, 96)))
            {
                r.Draw(spacePic);
            }
        }, new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(painter);

        // Both red (at x=14) and blue (at x=82) must be present in both draw orders.
        Assert.IsGreaterThan(0.95f, forward[48 * 96 + 14].X, "Forward order dropped red plane.");
        Assert.IsGreaterThan(0.95f, forward[48 * 96 + 82].Z, "Forward order dropped blue plane.");
        AssertPixelsExact(forward, reversed, "SameSpacePictureUnderTwoDisjointClips");
    }

    [TestMethod]
    public void SplitComponent_ClipBudgetExhausted_DoesNotReadInvalidClipIndex()
    {
        const int w = 96;
        const int h = 96;
        var rect = new RectF64(-24, -24, 24, 24);
        var center = Matrix4x4F64.CreateTranslation(48, 48, 0);
        var p = Matrix4x4F64.CreatePerspective(300);

        var rec = new PictureRecorder();
        using (rec.Space())
        {
            for (var i = 0; i < 199; i++)
            {
                using (rec.Clip(new RectF64(0, 0, w - (i & 1), h)))
                using (rec.Plane(Matrix4x4F64.CreateTranslation(0, 0, 0)))
                {
                    rec.FillRect(new RectF64(0, 0, 2, 2), Colors.Gray);
                }
            }
            using (rec.Clip(new RectF64(4, 4, w - 4, h - 4)))
            {
                using (rec.Plane(Matrix4x4F64.CreateRotationY(0.55) * p * center))
                {
                    rec.FillRect(rect, Colors.Crimson);
                }
                using (rec.Plane(Matrix4x4F64.CreateRotationY(-0.55) * p * center))
                {
                    rec.FillRect(rect, Colors.RoyalBlue);
                }
            }
        }
        var pic = rec.Finish();

        using var target = new GpuTarget(w, h, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxBufferSize: 16384);
        var result = default(RenderResult);
        _ = target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, pic, new RenderOptions { Background = Colors.Black }));
        Assert.IsTrue((result.OmittedBy & RenderLimitKinds.Shapes) != 0, $"Expected Shapes limit when clip budget overflows, got {result}");
    }

    [TestMethod]
    public void ReflectedFilterGraph_BackHiddenPlanesInSpace_MatchBetweenRenderers()
    {
        const int w = 96;
        const int h = 96;
        var graph = new OffsetFilter(default) { Region = new RectF64(0, 0, w, h) };
        var mirror = new Matrix3x2F64(-1, 0, 0.25, 1, 80, 0);
        var p = Matrix4x4F64.CreatePerspective(300);

        var rec = new PictureRecorder();
        using (rec.Layer(new LayerOptions { Filter = graph }, mirror))
        using (rec.Space())
        {
            // Front-facing in local space stays visible under a mirrored outer filter.
            using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(10, 10, 44, 44), Colors.Red);
            }
            // Back-facing in local space (180 deg around Y) stays hidden under a mirrored outer filter.
            using (rec.Plane(Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateTranslation(60, 30, 0), new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(-14, -14, 14, 14), Colors.LimeGreen);
            }
            // Perspective plane: front-facing locally stays visible under mirror.
            using (rec.Plane(Matrix4x4F64.CreateRotationY(0.4) * p * Matrix4x4F64.CreateTranslation(28, 70, 0), new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(-14, -14, 14, 14), Colors.Blue);
            }
            // Perspective plane: back-facing locally (PI + 0.4) stays hidden under mirror.
            using (rec.Plane(Matrix4x4F64.CreateRotationY(Math.PI + 0.4) * p * Matrix4x4F64.CreateTranslation(64, 70, 0), new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(-14, -14, 14, 14), Colors.Gold);
            }
        }
        var pic = rec.Finish();

        using var gpu = new TestPainter(PainterKind.Gpu, w, h);
        using var cpu = new TestPainter(PainterKind.Cpu, w, h);
        var gpuPixels = gpu.Draw(r => r.Draw(pic), new RenderOptions { Background = Colors.Black });
        var cpuPixels = cpu.Draw(r => r.Draw(pic), new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(gpu);

        // Both front-facing planes (red and blue) must appear; neither back-facing plane (lime green or gold) should appear.
        var redCount = 0;
        var blueCount = 0;
        var maxGreenOnly = 0f;
        var maxGoldOnly = 0f;
        foreach (var px in gpuPixels)
        {
            if (px.X > 0.4f && px.Y < 0.05f && px.Z < 0.05f)
            {
                redCount++;
            }
            if (px.Z > 0.4f && px.X < 0.05f && px.Y < 0.05f)
            {
                blueCount++;
            }
            if (px.Y > 0.2f && px.X < 0.2f && px.Z < 0.2f)
            {
                maxGreenOnly = MathF.Max(maxGreenOnly, px.Y);
            }
            if (px.X > 0.4f && px.Y > 0.3f && px.Z < 0.1f)
            {
                maxGoldOnly = MathF.Max(maxGoldOnly, px.X);
            }
        }
        Assert.IsGreaterThan(100, redCount, "Front-facing flat plane inside reflected filter must stay visible.");
        Assert.IsGreaterThan(100, blueCount, "Front-facing perspective plane inside reflected filter must stay visible.");
        Assert.AreEqual(0f, maxGreenOnly, "Back-facing flat plane inside reflected filter must stay hidden.");
        Assert.AreEqual(0f, maxGoldOnly, "Back-facing perspective plane inside reflected filter must stay hidden.");
        AssertPixelsNear(gpuPixels, cpuPixels, 0.02f, "ReflectedFilterGraph GPU vs CPU");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ConstantWPlaneInSplitComponent_ExtendedRangePaintOnSrgb_MatchesOrdinaryLayerBitForBit(PainterKind kind)
    {
        const int w = 96;
        const int h = 96;
        var extended = Color.FromLinear(2f, 0f, 0f, 0.5f);
        var p = Matrix4x4F64.CreatePerspective(300);
        var center = Matrix4x4F64.CreateTranslation(68, 48, 0);

        void DrawFlatContent(PictureRecorder r)
        {
            r.FillRect(new RectF64(8, 8, 88, 88), Colors.Black);
            r.FillRect(new RectF64(8, 8, 88, 88), extended);
        }

        var aloneRec = new PictureRecorder();
        using (aloneRec.Layer(new LayerOptions { IsCutOnce = true }))
        {
            DrawFlatContent(aloneRec);
        }
        var alonePic = aloneRec.Finish();

        var splitRec = new PictureRecorder();
        using (splitRec.Space())
        {
            DrawFlatContent(splitRec);
            using (splitRec.Plane(Matrix4x4F64.CreateRotationY(0.6) * p * center))
            {
                splitRec.FillRect(new RectF64(-12, -20, 12, 20), Colors.RoyalBlue);
            }
        }
        var splitPic = splitRec.Finish();

        uint[] aloneBytes;
        uint[] splitBytes;
        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(w, h, hasDepth: true, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var rented = RendererPool.Rent(out var renderer);
            aloneBytes = target.Draw<uint>(cmd => renderer.Render(cmd, target.Framebuffer, alonePic, new RenderOptions { Background = Colors.White }));
            splitBytes = target.Draw<uint>(cmd => renderer.Render(cmd, target.Framebuffer, splitPic, new RenderOptions { Background = Colors.White }));
        }
        else
        {
            var rawAlone = new byte[w * h * 4];
            var rawSplit = new byte[w * h * 4];
            var renderer = new BitmapRenderer();
            renderer.Render(new BitmapSpan(new(w, h), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawAlone, w * 4), alonePic, new RenderOptions { Background = Colors.White });
            renderer.Render(new BitmapSpan(new(w, h), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawSplit, w * 4), splitPic, new RenderOptions { Background = Colors.White });
            aloneBytes = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawAlone).ToArray();
            splitBytes = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawSplit).ToArray();
        }

        // Check interior left region (x = 12..44, y = 12..84) far from the cutter at x ~ 68.
        var checkedPixels = 0;
        for (var y = 12; y <= 84; y++)
        {
            for (var x = 12; x <= 44; x++)
            {
                var idx = y * w + x;
                // Expected sRGB red byte ~ 188 (linear 0.5 clamped before blend), NOT 255 (linear 1.0).
                var redByte = aloneBytes[idx] & 0xFFu;
                Assert.IsLessThan(210u, redByte, "Ordinary layer on 8-bit sRGB should clamp extended red before blending.");
                Assert.AreEqual(aloneBytes[idx], splitBytes[idx], $"Constant-w split page differed at ({x},{y})");
                checkedPixels++;
            }
        }
        Assert.IsGreaterThan(2000, checkedPixels);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void RedrawHistory_SpaceChildGainsGradientDithering_MatchesCompleteFrameBitForBit(PainterKind kind)
    {
        const int w = 128;
        const int h = 128;
        var p = Matrix4x4F64.CreatePerspective(300);
        var center = Matrix4x4F64.CreateTranslation(64, 64, 0);
        var midGray = Color.FromLinear(0.215f, 0.215f, 0.215f, 1f);

        Picture BuildFrame(bool useGradient)
        {
            var rec = new PictureRecorder();
            using (rec.Space())
            {
                using (rec.Plane(Matrix4x4F64.Identity))
                {
                    rec.FillRect(new RectF64(4, 4, 124, 124), midGray);
                }
                using (rec.Plane(Matrix4x4F64.CreateRotationY(0.6) * p * center))
                {
                    if (useGradient)
                    {
                        var brush = new LinearGradient(new PointF64(-10, 0), new PointF64(10, 0),
                            [new GradientStop(0, Colors.Crimson), new GradientStop(1, Colors.Gold)]);
                        rec.FillRect(new RectF64(-10, -10, 10, 10), brush);
                    }
                    else
                    {
                        rec.FillRect(new RectF64(-10, -10, 10, 10), Colors.Crimson);
                    }
                }
            }
            return rec.Finish();
        }

        var before = BuildFrame(useGradient: false);
        var after = BuildFrame(useGradient: true);
        var history = new RedrawHistory();
        var options = new RenderOptions { Background = Colors.Black };

        var size = new Size32(w, h);
        uint[] incremental;
        uint[] complete;
        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(w, h, hasDepth: true, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var rented = RendererPool.Rent(out var renderer);
            history.Update(before, options);
            var area0 = history.GetArea(size, age: 0);
            _ = target.Draw<uint>(cmd => renderer.Render(cmd, target.Framebuffer, before, options with { Area = area0 }));
            history.EndFrame(default);
            history.Update(after, options);
            var area1 = history.GetArea(size, age: 1);
            incremental = target.DrawOver<uint>(cmd => renderer.Render(cmd, target.Framebuffer, after, options with { Area = area1 }));
            history.EndFrame(default);
            complete = target.Draw<uint>(cmd => renderer.Render(cmd, target.Framebuffer, after, options));
        }
        else
        {
            var rawInc = new byte[w * h * 4];
            var rawFull = new byte[w * h * 4];
            var renderer = new BitmapRenderer();
            var spanInc = new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawInc, w * 4);
            var spanFull = new BitmapSpan(size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawFull, w * 4);
            history.Update(before, options);
            var area0 = history.GetArea(size, age: 0);
            renderer.Render(spanInc, before, options with { Area = area0 });
            history.EndFrame(default);
            history.Update(after, options);
            var area1 = history.GetArea(size, age: 1);
            renderer.Render(spanInc, after, options with { Area = area1 });
            history.EndFrame(default);
            renderer.Render(spanFull, after, options);
            incremental = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawInc).ToArray();
            complete = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawFull).ToArray();
        }

        for (var i = 0; i < complete.Length; i++)
        {
            Assert.AreEqual(complete[i], incremental[i], $"Dithering mismatch at pixel {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ClippedFlatPlaneInSplitComponent_PictureImageOutsideClipBlurredByBackdrop_MatchesFillRect(PainterKind kind)
    {
        const int w = 96;
        const int h = 96;
        var p = Matrix4x4F64.CreatePerspective(300);

        var redPicRec = new PictureRecorder();
        redPicRec.FillRect(new RectF64(0, 0, 20, 64), Colors.Red);
        var redImage = new PictureImage(redPicRec.Finish(), new RectF64(0, 0, 20, 64), new Size32(20, 64));

        Picture Build(bool usePictureImage)
        {
            var rec = new PictureRecorder();
            using (rec.Space())
            {
                using (rec.Clip(new RectF64(48, 8, 92, 88)))
                using (rec.Plane(Matrix4x4F64.Identity))
                {
                    if (usePictureImage)
                    {
                        rec.DrawImage(redImage, new RectF64(24, 16, 44, 80));
                    }
                    else
                    {
                        rec.FillRect(new RectF64(24, 16, 44, 80), Colors.Red);
                    }
                    rec.DrawBackdrop(new RectF64(48, 16, 88, 80), new Backdrop { Blur = 10 });
                }
                using (rec.Plane(Matrix4x4F64.CreateRotationY(0.6) * p * Matrix4x4F64.CreateTranslation(76, 48, 0)))
                {
                    rec.FillRect(new RectF64(-10, -24, 10, 24), Colors.RoyalBlue);
                }
            }
            return rec.Finish();
        }

        var picWithImage = Build(usePictureImage: true);
        var picWithRect = Build(usePictureImage: false);

        using var painter = new TestPainter(kind, w, h);
        var actual = painter.Draw(r => r.Draw(picWithImage), new RenderOptions { Background = Colors.Black });
        var expected = painter.Draw(r => r.Draw(picWithRect), new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(painter);

        // Near x = 49, y = 48, the blurred red bleed from x = 24..44 must be present and match FillRect.
        Assert.IsGreaterThan(0.05f, expected[48 * w + 49].X, "Expected blurred red bleed near x = 49.");
        AssertPixelsNear(expected, actual, 0.005f, "PictureImage blurred by backdrop in split flat plane");
    }

    [TestMethod]
    public void DisjointSplitSpaces_BudgetExhausted_PartialAreaMatchesFullFrame()
    {
        const int w = 256;
        const int h = 128;
        var p = Matrix4x4F64.CreatePerspective(300);

        var rec = new PictureRecorder();
        // Left space: crossing planes covering ~100x100 on x = 14..114.
        using (rec.Space())
        {
            using (rec.Plane(Matrix4x4F64.CreateRotationY(0.5) * p * Matrix4x4F64.CreateTranslation(64, 64, 0)))
            {
                rec.FillRect(new RectF64(-48, -48, 48, 48), Colors.Crimson);
            }
            using (rec.Plane(Matrix4x4F64.CreateRotationY(-0.5) * p * Matrix4x4F64.CreateTranslation(64, 64, 0)))
            {
                rec.FillRect(new RectF64(-48, -48, 48, 48), Colors.RoyalBlue);
            }
        }
        // Right space (disjoint): crossing planes covering ~100x100 on x = 142..242.
        using (rec.Space())
        {
            using (rec.Plane(Matrix4x4F64.CreateRotationY(0.5) * p * Matrix4x4F64.CreateTranslation(192, 64, 0)))
            {
                rec.FillRect(new RectF64(-48, -48, 48, 48), Colors.LimeGreen);
            }
            using (rec.Plane(Matrix4x4F64.CreateRotationY(-0.5) * p * Matrix4x4F64.CreateTranslation(192, 64, 0)))
            {
                rec.FillRect(new RectF64(-48, -48, 48, 48), Colors.Gold);
            }
        }
        var pic = rec.Finish();

        // Budget fits the first space (component + 2 pages ~ 36,000 px) but NOT the second space's split component.
        using var target = new GpuTarget(w, h, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        renderer.MaxLayerPixels = 40_000;
        var fullResult = default(RenderResult);
        var full = target.Draw(cmd => fullResult = renderer.Render(cmd, target.Framebuffer, pic, new RenderOptions { Background = Colors.Black }));

        var rightArea = new Rect32(128, 0, w, h);
        var partialResult = default(RenderResult);
        var partial = target.Draw(cmd => partialResult = renderer.Render(cmd, target.Framebuffer, pic, new RenderOptions { Background = Colors.Black, Area = rightArea }));

        Assert.IsTrue((fullResult.OmittedBy & RenderLimitKinds.LayerPixels) != 0, $"Full frame should hit LayerPixels, got {fullResult}");
        Assert.IsTrue((partialResult.OmittedBy & RenderLimitKinds.LayerPixels) != 0, $"Partial frame should also hit LayerPixels, got {partialResult}");

        // Every pixel inside rightArea must match bit-for-bit (both omit the second space -> pure black).
        for (var y = 0; y < h; y++)
        {
            for (var x = 128; x < w; x++)
            {
                Assert.AreEqual(full[y * w + x], partial[y * w + x], $"Partial area diverged from full frame at ({x},{y})");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceExceedingMaxPlanes_WithOpaqueFullTargetBackground_PreservesPlanesLimitFlag(PainterKind kind)
    {
        const int w = 64;
        const int h = 64;
        var rec = new PictureRecorder();
        using (rec.Space())
        {
            // Farthest plane (z = -1000): opaque full-target rectangle that triggers CPU ClearItems() when drawn first.
            using (rec.Plane(Matrix4x4F64.CreateTranslation(0, 0, -1000)))
            {
                rec.FillRect(new RectF64(0, 0, w, h), Colors.MidnightBlue);
            }
            for (var i = 0; i < 254; i++)
            {
                var x = (i % 16) * 3 + 2;
                var y = (i / 16) * 3 + 2;
                using (rec.Plane(Matrix4x4F64.CreateTranslation(0, 0, -500 + i)))
                {
                    rec.FillRect(new RectF64(x, y, x + 2, y + 2), Colors.Gray);
                }
            }
            // Two intersecting foreground planes.
            var p = Matrix4x4F64.CreatePerspective(300);
            var c = Matrix4x4F64.CreateTranslation(32, 32, 0);
            using (rec.Plane(Matrix4x4F64.CreateRotationY(0.5) * p * c))
            {
                rec.FillRect(new RectF64(-16, -16, 16, 16), Colors.Crimson);
            }
            using (rec.Plane(Matrix4x4F64.CreateRotationY(-0.5) * p * c))
            {
                rec.FillRect(new RectF64(-16, -16, 16, 16), Colors.Gold);
            }
        }
        var pic = rec.Finish();

        using var painter = new TestPainter(kind, w, h);
        _ = painter.Draw(r => r.Draw(pic), new RenderOptions { Background = Colors.Black });
        Assert.IsTrue((painter.Result.ReducedBy & RenderLimitKinds.Planes) != 0, $"Expected RenderLimitKinds.Planes to be preserved after opaque background, got {painter.Result}");
    }

    [TestMethod]
    public void ExactEdgeCut_QuantizedEdgeBoundary_MatchesBetweenGpuAndCpuBitForBit()
    {
        // Construct two intersecting planes whose cut line runs along the quantized edge
        // (24639/2048, 784/2048) -> (24641/2048, 28783/2048) through pixel (12, 7).
        const int w = 32;
        const int h = 32;
        var x0 = 24639.0 / 2048.0;
        var y0 = 784.0 / 2048.0;
        var x1 = 24641.0 / 2048.0;
        var y1 = 28783.0 / 2048.0;
        var dx = x1 - x0;
        var dy = y1 - y0;
        // Plane 1 has z = 0; Plane 2 has z = (x - x0) * dy - (y - y0) * dx (zero exactly along (x0, y0) -> (x1, y1)).
        var m2 = new Matrix4x4F64(
            1, 0, dy, 0,
            0, 1, -dx, 0,
            0, 0, 1, 0,
            0, 0, -(x0 * dy - y0 * dx), 1);

        var rec = new PictureRecorder();
        using (rec.Space())
        {
            using (rec.Plane(Matrix4x4F64.Identity))
            {
                rec.FillRect(new RectF64(0, 0, w, h), Colors.Crimson);
            }
            using (rec.Plane(m2))
            {
                rec.FillRect(new RectF64(0, 0, w, h), Colors.RoyalBlue);
            }
        }
        var pic = rec.Finish();

        using var gpu = new TestPainter(PainterKind.Gpu, w, h);
        using var cpu = new TestPainter(PainterKind.Cpu, w, h);
        var gpuPixels = gpu.Draw(r => r.Draw(pic), new RenderOptions { Background = Colors.Black });
        var cpuPixels = cpu.Draw(r => r.Draw(pic), new RenderOptions { Background = Colors.Black });
        AssertNoMissedPlanes(gpu);

        // Both renderers use exact integer cross-product sample classification, so pixel (12, 7) and all cut pixels agree within Half rounding.
        AssertPixelsNear(gpuPixels, cpuPixels, 1e-3f, "ExactEdgeCut quantized edge boundary GPU vs CPU");
    }

    [TestMethod]
    public void PlaneSkippedByPartialArea_WithBlurredLayerInside_ConsumesSameBudgetAsFullFrameOnCpu()
    {
        // On CPU, all bands of one multi-band frame must make identical budget decisions: a perspective plane
        // outside the drawn Area containing a blurred layer still counts its internal blur against MaxBlurredPixels.
        const int w = 256;
        const int h = 128;
        var p = Matrix4x4F64.CreatePerspective(300);

        var rec = new PictureRecorder();
        using (rec.Plane(Matrix4x4F64.CreateRotationY(0.35) * p * Matrix4x4F64.CreateTranslation(64, 64, 0)))
        {
            using (rec.Layer(new LayerOptions { Blur = 1.5 }))
            {
                rec.FillRect(new RectF64(-48, -48, 48, 48), Colors.Crimson);
            }
        }
        using (rec.Layer(new LayerOptions { Blur = 1.5 }))
        {
            rec.FillRect(new RectF64(144, 16, 240, 112), Colors.LimeGreen);
        }
        var pic = rec.Finish();

        var rightArea = new Rect32(128, 0, w, h);
        var fullRect = new Rect32(0, 0, w, h);
        var baseOpts = CellFrameOptions.Create(Matrix3x2F64.Identity, fullRect, BlendSpace.Linear, isClipped: true, ditheredBits: 8, default);
        baseOpts.MaxBlurredPixels = 31_000;

        var fullBytes = new byte[w * h * 4];
        var partialBytes = new byte[w * h * 4];
        var fullTarget = new BitmapSpan(fullRect.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, fullBytes, w * 4);
        var partialTarget = new BitmapSpan(fullRect.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, partialBytes, w * 4);

        var fullRenderer = new CellRenderer(CellLimits.Default);
        fullRenderer.Draw(pic.Content, baseOpts, fullRect, new(fullTarget, fullRect, BlendSpace.Linear, null));
        var partialRenderer = new CellRenderer(CellLimits.Default);
        partialRenderer.Draw(pic.Content, baseOpts, rightArea, new(partialTarget, rightArea, BlendSpace.Linear, null));

        Assert.IsTrue((fullRenderer.Result.OmittedBy & RenderLimitKinds.LayerPixels) != 0, $"CPU full frame should hit LayerPixels, got {fullRenderer.Result}");
        Assert.IsTrue((partialRenderer.Result.OmittedBy & RenderLimitKinds.LayerPixels) != 0, $"CPU partial frame should also hit LayerPixels, got {partialRenderer.Result}");
        for (var y = 0; y < h; y++)
        {
            for (var x = rightArea.Left; x < rightArea.Right; x++)
            {
                var off = (y * w + x) * 4;
                Assert.AreEqual(fullBytes[off], partialBytes[off], $"CPU R diverged at ({x},{y})");
                Assert.AreEqual(fullBytes[off + 1], partialBytes[off + 1], $"CPU G diverged at ({x},{y})");
                Assert.AreEqual(fullBytes[off + 2], partialBytes[off + 2], $"CPU B diverged at ({x},{y})");
                Assert.AreEqual(fullBytes[off + 3], partialBytes[off + 3], $"CPU A diverged at ({x},{y})");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FlatPlaneOverAllFourEdgesInSplitComponent_MatchesOrdinaryLayerBitForBit(PainterKind kind)
    {
        // A flat child whose bounds extend past all four target edges (Left < 0, Top < 0, Right > w, Bottom > h)
        // must align its constant-w page origin to a multiple of 16 (-16, not -1) so every cell matches an ordinary layer bit-for-bit.
        const int width = 96, height = 96;
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Overflow Card", 14);
        var textTransform = Matrix3x2F64.CreateTranslation(6, 48);
        var overflowRect = new RectF64(-12, -10, width + 12, height + 10);
        var cutter = Matrix4x4F64.CreateRotationY(0.85) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(74, 48, 0);

        void DrawCard(PictureRecorder r)
        {
            r.FillRoundedRect(new RoundedRectF64(overflowRect, 14), Color.FromSrgb(232, 238, 248));
            r.StrokeRoundedRect(new RoundedRectF64(new RectF64(-6, -4, width + 6, height + 4), 10), new Stroke(2.5), Colors.SteelBlue);
            r.FillEllipse(new RectF64(-8, 12, 34, 54), Colors.SeaGreen.WithAlpha(0.75));
            r.DrawGlyphs(run, Colors.Black, textTransform);
        }

        var alonePic = CreateRecorder(r =>
        {
            using (r.Layer(new LayerOptions { IsCutOnce = true }))
            {
                DrawCard(r);
            }
        }).Finish();

        var cutPic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                DrawCard(r);
                using (r.Plane(cutter))
                {
                    r.FillRect(new RectF64(-18, -36, 18, 36), Colors.Crimson);
                }
            }
        }).Finish();

        var options = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };
        uint[] srgbAlone, srgbCut;
        if (kind == PainterKind.Gpu)
        {
            using var srgbTarget = new GpuTarget(width, height, hasDepth: true, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
            using var gpu = new VulkanRenderer(GpuTarget.Device);
            srgbAlone = srgbTarget.Draw<uint>(c => gpu.Render(c, srgbTarget.Framebuffer, alonePic, options));
            srgbCut = srgbTarget.Draw<uint>(c => gpu.Render(c, srgbTarget.Framebuffer, cutPic, options));
        }
        else
        {
            var rawAlone = new byte[width * height * 4];
            var rawCut = new byte[width * height * 4];
            var cpu = new BitmapRenderer();
            cpu.Render(new BitmapSpan(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawAlone, width * 4), alonePic, options);
            cpu.Render(new BitmapSpan(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, rawCut, width * 4), cutPic, options);
            srgbAlone = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawAlone).ToArray();
            srgbCut = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(rawCut).ToArray();
        }

        // Every pixel on the left half (x = 0..48, all rows including y = 0 and y = height - 1) is > 4 px away from the cutter at x ~ 74.
        var checkedPixels = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x <= 48; x++)
            {
                var idx = y * width + x;
                Assert.AreEqual(srgbAlone[idx], srgbCut[idx], $"{kind} overflow flat plane mismatch at ({x},{y})");
                checkedPixels++;
            }
        }
        Assert.IsGreaterThan(4500, checkedPixels);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceWithTransform_MatchesSpaceInMovedLayer(PainterKind kind)
    {
        const int width = 96, height = 96;
        var move = Matrix3x2F64.CreateRotation(0.25) * Matrix3x2F64.CreateScale(1.1, 0.95) * Matrix3x2F64.CreateTranslation(22, 18);
        var m1 = Matrix4x4F64.CreateRotationY(0.6) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var m2 = Matrix4x4F64.CreateRotationY(-0.6) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);

        void DrawSpaceChildren(PictureRecorder r)
        {
            r.FillRect(new RectF64(8, 8, 56, 56), Colors.Gold);
            using (r.Plane(m1))
            {
                r.FillRect(new RectF64(-22, -16, 22, 16), Colors.Crimson);
            }
            using (r.Plane(m2))
            {
                r.FillRect(new RectF64(-22, -16, 22, 16), Colors.RoyalBlue);
            }
        }

        // Open and finished bounds must reflect the space transform; a non-finite transform draws nothing.
        var rec = new PictureRecorder();
        RectF64 openBounds;
        using (rec.Space(move))
        {
            DrawSpaceChildren(rec);
            openBounds = rec.Bounds;
        }
        var picSpaceTransform = rec.Finish();
        Assert.IsFalse(openBounds.IsEmpty);
        Assert.AreEqual(openBounds, picSpaceTransform.Bounds);

        var picMovedLayer = CreateRecorder(r =>
        {
            using (r.Layer(default, move))
            {
                using (r.Space())
                {
                    DrawSpaceChildren(r);
                }
            }
        }).Finish();

        var picNaN = CreateRecorder(r =>
        {
            using (r.Space(new Matrix3x2F64(double.NaN, 0, 0, 1, 0, 0)))
            {
                DrawSpaceChildren(r);
            }
        }).Finish();
        Assert.IsTrue(picNaN.Bounds.IsEmpty);

        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };
        var viaSpace = DrawPicture(painter, picSpaceTransform, options);
        AssertNoMissedPlanes(painter);
        var viaLayer = DrawPicture(painter, picMovedLayer, options);
        AssertNoMissedPlanes(painter);
        AssertPixelsExact(viaLayer, viaSpace, $"Space(transform) vs Layer(default, transform) ({kind})");

        var nanPixels = DrawPicture(painter, picNaN, options);
        var white = Colors.White.ToLinear();
        foreach (var px in nanPixels)
        {
            Assert.AreEqual(white, px);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceInSharpEdgesScope_KeepsFlatAndTurnedPlanesSharp_AndFinishedPictureSmooth(PainterKind kind)
    {
        const int width = 128, height = 64;
        var smoothPic = CreateRecorder(r =>
        {
            r.FillEllipse(new RectF64(90, 10, 120, 54), Colors.Black);
        }).Finish();

        var turned = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(64, 32, 0);

        var sharpSpace = CreateRecorder(r =>
        {
            using (r.SharpEdges())
            {
                using (r.Space())
                {
                    // Flat plane: diagonal ellipse must be completely sharp (only pure white or pure black).
                    using (r.Plane(Matrix4x4F64.CreateTranslation(22, 32, 0)))
                    {
                        r.FillEllipse(new RectF64(-16, -22, 16, 22), Colors.Black);
                    }
                    // Turned plane: content drawn sharp onto its page before perspective filtering.
                    using (r.Plane(turned, new PlaneOptions { Scale = 1.0 }))
                    {
                        r.FillEllipse(new RectF64(-14, -20, 14, 20), Colors.Crimson);
                    }
                    // Finished picture inside the space must stay smooth (antialiased).
                    r.Draw(smoothPic);
                }
            }
        }).Finish();

        var smoothSpace = CreateRecorder(r =>
        {
            using (r.Space())
            {
                using (r.Plane(Matrix4x4F64.CreateTranslation(22, 32, 0)))
                {
                    r.FillEllipse(new RectF64(-16, -22, 16, 22), Colors.Black);
                }
                using (r.Plane(turned, new PlaneOptions { Scale = 1.0 }))
                {
                    r.FillEllipse(new RectF64(-14, -20, 14, 20), Colors.Crimson);
                }
                r.Draw(smoothPic);
            }
        }).Finish();

        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };
        var sharpPixels = DrawPicture(painter, sharpSpace, options);
        AssertNoMissedPlanes(painter);
        var smoothPixels = DrawPicture(painter, smoothSpace, options);
        AssertNoMissedPlanes(painter);

        // 1. Flat plane region (x in 0..42): zero intermediate gray pixels when sharp, vs smooth has antialiased edge pixels.
        var sharpFlatMid = 0;
        var smoothFlatMid = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < 42; x++)
            {
                var sv = sharpPixels[y * width + x].X;
                if (sv > 0.01f && sv < 0.99f) sharpFlatMid++;
                var mv = smoothPixels[y * width + x].X;
                if (mv > 0.01f && mv < 0.99f) smoothFlatMid++;
            }
        }
        Assert.AreEqual(0, sharpFlatMid, $"Flat plane in SharpEdges Space must have no antialiased pixels ({kind}).");
        Assert.IsGreaterThan(20, smoothFlatMid, $"Smooth flat plane baseline must have antialiased pixels ({kind}).");

        // 2. Turned plane region (x in 46..84): sharp page produces noticeably different edge pixels from smooth page.
        var turnedDiffs = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 46; x < 84; x++)
            {
                if (Vector4.Abs(sharpPixels[y * width + x] - smoothPixels[y * width + x]).Length() > 0.05f)
                {
                    turnedDiffs++;
                }
            }
        }
        Assert.IsGreaterThan(10, turnedDiffs, $"Turned plane in SharpEdges Space must rasterize sharp onto its page ({kind}).");

        // 3. Finished smooth picture region (x in 86..127): stays smooth and matches the non-sharp space bit-for-bit.
        var finishedMid = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 86; x < width; x++)
            {
                var idx = y * width + x;
                Assert.AreEqual(smoothPixels[idx], sharpPixels[idx], $"Finished picture inside SharpEdges Space must stay smooth at ({x},{y}) ({kind}).");
                var v = sharpPixels[idx].X;
                if (v > 0.01f && v < 0.99f) finishedMid++;
            }
        }
        Assert.IsGreaterThan(20, finishedMid, $"Finished picture inside SharpEdges Space must have antialiased edge pixels ({kind}).");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceInPictureFilter_WithMirroredFilterMatrix_RespectsIsBackHidden(PainterKind kind)
    {
        const int width = 96, height = 96;
        // Two crossing planes with IsBackHidden = true: red is front-facing in local coords, blue is turned 180 deg (back-facing).
        var frontMatrix = Matrix4x4F64.CreateRotationY(0.45) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var backMatrix = Matrix4x4F64.CreateRotationY(Math.PI - 0.45) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var spacePic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                using (r.Plane(frontMatrix, new PlaneOptions { IsBackHidden = true }))
                {
                    r.FillRect(new RectF64(-24, -20, 24, 20), Colors.Crimson);
                }
                using (r.Plane(backMatrix, new PlaneOptions { IsBackHidden = true }))
                {
                    r.FillRect(new RectF64(-24, -20, 24, 20), Colors.RoyalBlue);
                }
            }
        }).Finish();

        // Mirror horizontally across the target inside a layer with a region filter.
        var mirror = Matrix3x2F64.CreateScale(-1, 1) * Matrix3x2F64.CreateTranslation(width, 0);
        var filter = new OffsetFilter(new SizeF64(0, 0))
        {
            Input = new PictureFilter(spacePic),
            Region = new RectF64(0, 0, width, height),
        };

        var filteredPic = CreateRecorder(r =>
        {
            using (r.Layer(new LayerOptions { Filter = filter }, mirror))
            {
            }
        }).Finish();

        var directPic = CreateRecorder(r =>
        {
            r.Draw(spacePic, mirror);
        }).Finish();

        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };
        var filteredPixels = DrawPicture(painter, filteredPic, options);
        AssertNoMissedPlanes(painter);
        var directPixels = DrawPicture(painter, directPic, options);
        AssertNoMissedPlanes(painter);

        // Which side faces the viewer depends only on each plane's matrix, so mirroring keeps red visible and blue hidden.
        AssertPixelsNear(directPixels, filteredPixels, 0.02f, $"Mirrored PictureFilter Space vs direct mirrored Space ({kind})");
        var center = filteredPixels[48 * width + 48];
        Assert.IsGreaterThan(0.5f, center.X, $"Mirrored Space in PictureFilter must keep the red front-facing plane visible ({kind}): {center}");
        Assert.IsLessThan(0.15f, center.Z, $"Mirrored Space in PictureFilter must keep the blue back-facing plane hidden ({kind}): {center}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceWith400ClipsAnd400Runs_OmitsNothingAndMatchesWithoutSpace(PainterKind kind)
    {
        const int width = 200, height = 200;
        const int count = 400;

        void DrawContent(PictureRecorder r, bool useSpace)
        {
            void EmitItems()
            {
                for (var i = 0; i < count; i++)
                {
                    var x = (i % 20) * 10;
                    var y = (i / 20) * 10;
                    var color = Color.FromSrgb((byte)(40 + (i * 37) % 180), (byte)(50 + (i * 53) % 180), (byte)(60 + (i * 71) % 180));
                    using (r.Clip(new RoundedRectF64(new RectF64(x + 1, y + 1, x + 7, y + 7), 2)))
                    {
                        r.FillRect(new RectF64(x, y, x + 10, y + 10), color);
                    }
                    // Small non-touching flat plane between runs so each clipped shape becomes its own flat run.
                    using (r.Plane(Matrix4x4F64.CreateTranslation(x + 8, y + 8, 0)))
                    {
                        r.FillRect(new RectF64(0, 0, 1, 1), Colors.DarkSlateGray);
                    }
                }
            }

            if (useSpace)
            {
                using (r.Space())
                {
                    EmitItems();
                }
            }
            else
            {
                EmitItems();
            }
        }

        var withSpace = CreateRecorder(r => DrawContent(r, useSpace: true)).Finish();
        var withoutSpace = CreateRecorder(r => DrawContent(r, useSpace: false)).Finish();

        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var spacePixels = DrawPicture(painter, withSpace, options);
        sw.Stop();
        var spaceResult = painter.Result;
        Console.WriteLine($"SpaceWith400ClipsAnd400Runs ({kind}): {sw.Elapsed.TotalMilliseconds:F2} ms, OmittedBy={spaceResult.OmittedBy}");
        Assert.AreEqual(RenderLimitKinds.None, spaceResult.OmittedBy, $"400-clip space omitted content ({kind}): {spaceResult.OmittedBy}");
        AssertNoMissedPlanes(painter);

        var directPixels = DrawPicture(painter, withoutSpace, options);
        Assert.AreEqual(RenderLimitKinds.None, painter.Result.OmittedBy, $"400-clip direct picture omitted content ({kind}): {painter.Result.OmittedBy}");

        AssertPixelsExact(directPixels, spacePixels, $"400 clips x 400 runs Space vs without Space ({kind})");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SpaceWithOuterClipAcrossPlanes_And400NestedClipRuns_MatchesWithoutSpace(PainterKind kind)
    {
        const int width = 200, height = 200;
        const int count = 400;

        // One outer clip encloses all 400 runs and planes, so every run's inner clip has a parent opened before earlier planes.
        void DrawContent(PictureRecorder r, bool useSpace)
        {
            void EmitItems()
            {
                using (r.Clip(new RectF64(15, 15, 185, 185)))
                {
                    for (var i = 0; i < count; i++)
                    {
                        var x = (i % 20) * 10;
                        var y = (i / 20) * 10;
                        var color = Color.FromSrgb((byte)(30 + (i * 41) % 190), (byte)(40 + (i * 67) % 190), (byte)(50 + (i * 83) % 190));
                        using (r.Clip(new RectF64(x + 1, y + 1, x + 7, y + 7)))
                        {
                            r.FillRect(new RectF64(x, y, x + 10, y + 10), color);
                        }
                        using (r.Plane(Matrix4x4F64.CreateTranslation(x + 8, y + 8, 0)))
                        {
                            r.FillRect(new RectF64(0, 0, 1, 1), Colors.DarkBlue);
                        }
                    }
                }
            }

            if (useSpace)
            {
                using (r.Space())
                {
                    EmitItems();
                }
            }
            else
            {
                EmitItems();
            }
        }

        var withSpace = CreateRecorder(r => DrawContent(r, useSpace: true)).Finish();
        var withoutSpace = CreateRecorder(r => DrawContent(r, useSpace: false)).Finish();

        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var spacePixels = DrawPicture(painter, withSpace, options);
        sw.Stop();
        var spaceResult = painter.Result;
        Console.WriteLine($"SpaceWithOuterClipAcrossPlanes_And400NestedClipRuns ({kind}): {sw.Elapsed.TotalMilliseconds:F2} ms, OmittedBy={spaceResult.OmittedBy}");
        Assert.AreEqual(RenderLimitKinds.None, spaceResult.OmittedBy, $"Outer+400 nested clips space omitted content ({kind}): {spaceResult.OmittedBy}");
        AssertNoMissedPlanes(painter);

        var directPixels = DrawPicture(painter, withoutSpace, options);
        Assert.AreEqual(RenderLimitKinds.None, painter.Result.OmittedBy);

        AssertPixelsExact(directPixels, spacePixels, $"Outer clip + 400 nested clip runs Space vs without Space ({kind})");
    }

    [TestMethod]
    public void GainMapImage_InPlaneAndSpace_MatchesBetweenGpuAndCpuAtDifferentHeadrooms()
    {
        const int width = 96, height = 96;
        const int imgSize = 32;
        var baseBytes = new byte[imgSize * imgSize * 4];
        for (var i = 0; i < baseBytes.Length; i += 4)
        {
            baseBytes[i] = 200;
            baseBytes[i + 1] = 160;
            baseBytes[i + 2] = 120;
            baseBytes[i + 3] = 255;
        }
        var baseBmp = new Bitmap(new Size32(imgSize, imgSize), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, baseBytes);
        var mapBmp = new Bitmap(new Size32(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var gainMap = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var mA = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.5) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var spacePic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                using (r.Plane(mA))
                {
                    r.DrawImage(gainMap, new RectF64(-26, -22, 26, 22));
                }
                using (r.Plane(mB))
                {
                    r.FillRect(new RectF64(-26, -22, 26, 22), Colors.RoyalBlue.WithAlpha(0.5));
                }
            }
        }).Finish();

        // Also exercise PictureImage wrapping a Space with a GainMapImage (DependsOnHeadroom must redraw when headroom changes).
        var picImg = new PictureImage(spacePic, new RectF64(0, 0, width, height), new Size32(width, height));
        var viaPicImg = CreateRecorder(r => r.DrawImage(picImg, new RectF64(0, 0, width, height))).Finish();

        using var target = new GpuTarget(width, height, hasDepth: true, format: PixelFormat.R16_G16_B16_A16_Float);
        using var gpu = new VulkanRenderer(GpuTarget.Device);
        var cpu = new BitmapRenderer { MaxThreads = 1 };

        // PipelineFinder must prepare pipelines for both pictures without error.
        gpu.PrepareAsync(spacePic, target.Framebuffer.OutputDescription, default).GetAwaiter().GetResult();
        gpu.PrepareAsync(viaPicImg, target.Framebuffer.OutputDescription, default).GetAwaiter().GetResult();

        float maxRedSdr = 0f, maxRedHdr = 0f;
        foreach (var headroom in new[] { 1.0, 4.0 })
        {
            var opts = new RenderOptions
            {
                Background = Colors.Black,
                Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = headroom },
            };

            var gpuRaw = target.Draw<ulong>(c => Assert.IsTrue(gpu.Render(c, target.Framebuffer, spacePic, opts).IsComplete));
            var gpuPicImgRaw = target.Draw<ulong>(c => Assert.IsTrue(gpu.Render(c, target.Framebuffer, viaPicImg, opts).IsComplete));
            Assert.AreEqual(0, gpu.MissedPlanes);

            var cpuBuf = new byte[width * height * 8];
            cpu.Render(new BitmapSpan(new(width, height), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, cpuBuf, width * 8), spacePic, opts);
            var cpuRaw = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(cpuBuf);

            var gpuVec = ToVectors(System.Runtime.InteropServices.MemoryMarshal.Cast<ulong, ushort>(gpuRaw));
            var gpuPicImgVec = ToVectors(System.Runtime.InteropServices.MemoryMarshal.Cast<ulong, ushort>(gpuPicImgRaw));
            var cpuVec = ToVectors(cpuRaw);

            // Check interior gain-map pixels (well away from the cut/edges) match between GPU, CPU, and PictureImage.
            var maxRed = 0f;
            for (var y = 34; y < 62; y++)
            {
                for (var x = 24; x < 42; x++)
                {
                    var idx = y * width + x;
                    maxRed = MathF.Max(maxRed, gpuVec[idx].X);
                    Assert.IsLessThanOrEqualTo(0.08f, Vector4.Distance(cpuVec[idx], gpuVec[idx]), $"Headroom {headroom} GPU vs CPU at ({x},{y}): {gpuVec[idx]} vs {cpuVec[idx]}");
                    Assert.IsLessThanOrEqualTo(0.08f, Vector4.Distance(gpuVec[idx], gpuPicImgVec[idx]), $"Headroom {headroom} direct vs PictureImage at ({x},{y})");
                }
            }
            if (headroom == 1.0) maxRedSdr = maxRed; else maxRedHdr = maxRed;
        }

        Assert.IsLessThanOrEqualTo(1.05f, maxRedSdr, $"SDR headroom 1.0 should stay <= 1.0, got {maxRedSdr}");
        Assert.IsGreaterThan(1.8f, maxRedHdr, $"HDR headroom 4.0 should boost gain map above 1.8, got {maxRedHdr}");

        static Vector4[] ToVectors(ReadOnlySpan<ushort> halfs)
        {
            var result = new Vector4[halfs.Length / 4];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = new(
                    (float)BitConverter.UInt16BitsToHalf(halfs[i * 4]),
                    (float)BitConverter.UInt16BitsToHalf(halfs[i * 4 + 1]),
                    (float)BitConverter.UInt16BitsToHalf(halfs[i * 4 + 2]),
                    (float)BitConverter.UInt16BitsToHalf(halfs[i * 4 + 3]));
            }
            return result;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneWithPostTransformInSpace_MatchesPreMultipliedProjection_InBothRenderers(PainterKind kind)
    {
        const int width = 128, height = 128;
        var move = Matrix3x2F64.CreateRotation(0.18) * Matrix3x2F64.CreateScale(1.05, 0.95) * Matrix3x2F64.CreateTranslation(10, 6);
        var move4 = (Matrix4x4F64)move;

        var imgBytesA = new byte[16 * 16 * 4];
        var imgBytesB = new byte[16 * 16 * 4];
        for (var i = 0; i < imgBytesA.Length; i += 4)
        {
            imgBytesA[i] = 220; imgBytesA[i + 1] = 80; imgBytesA[i + 2] = 60; imgBytesA[i + 3] = 255;
            imgBytesB[i] = 60; imgBytesB[i + 1] = 190; imgBytesB[i + 2] = 120; imgBytesB[i + 3] = 255;
        }
        var imgA = new Bitmap(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, imgBytesA);
        var imgB = new Bitmap(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, imgBytesB);

        var pCutA = Matrix4x4F64.CreateRotationY(0.65) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var pCutB = Matrix4x4F64.CreateRotationY(-0.65) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var pFlatBackdrop = Matrix4x4F64.CreateTranslation(0, 0, 40);
        var pBackHiddenFront = Matrix4x4F64.CreateRotationX(0.4) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(92, 34, 20);
        var pBackHiddenBack = Matrix4x4F64.CreateRotationY(Math.PI - 0.35) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(92, 34, 20);
        var pScaled = Matrix4x4F64.CreateRotationX(-0.45) * Matrix4x4F64.CreatePerspective(280) * Matrix4x4F64.CreateTranslation(34, 92, 10);
        var backdropFilter = new BlurFilter(2);

        Picture RecordSpace(bool usePostTransform)
        {
            var r = new PictureRecorder();
            RecordingScope OpenPlane(in Matrix4x4F64 p, in PlaneOptions opts)
                => usePostTransform ? r.Plane(p, opts, move) : r.Plane(p * move4, opts);

            using (r.Space())
            {
                // 1. Two planes that cut each other (one with an image).
                using (OpenPlane(pCutA, default))
                {
                    r.FillRect(new RectF64(-26, -22, 26, 22), Colors.Crimson);
                    r.DrawImage(imgA, new RectF64(-14, -12, 14, 12));
                }
                using (OpenPlane(pCutB, default))
                {
                    r.FillRect(new RectF64(-26, -22, 26, 22), Colors.RoyalBlue);
                }

                // 2. Flat plane over them with a backdrop filter and an image.
                using (OpenPlane(pFlatBackdrop, default))
                {
                    r.FillRect(new RectF64(42, 42, 74, 74), Colors.Gold.WithAlpha(0.7));
                    r.DrawImage(imgB, new RectF64(46, 46, 62, 62));
                    using (r.Layer(new LayerOptions { BackdropFilter = backdropFilter, BackdropArea = new RectF64(50, 50, 70, 70) }))
                    {
                        r.FillRect(new RectF64(50, 50, 70, 70), Colors.White.WithAlpha(0.3));
                    }
                }

                // 3. Planes with IsBackHidden (one front-facing, one back-facing).
                using (OpenPlane(pBackHiddenFront, new PlaneOptions { IsBackHidden = true }))
                {
                    r.FillRect(new RectF64(-16, -14, 16, 14), Colors.SeaGreen);
                }
                using (OpenPlane(pBackHiddenBack, new PlaneOptions { IsBackHidden = true }))
                {
                    r.FillRect(new RectF64(-16, -14, 16, 14), Colors.Magenta);
                }

                // 4. Plane with an explicit Scale.
                using (OpenPlane(pScaled, new PlaneOptions { Scale = 1.5 }))
                {
                    r.FillRoundedRect(new RoundedRectF64(new RectF64(-18, -14, 18, 14), 5), Colors.DarkOrange);
                }
            }
            return r.Finish();
        }

        var viaPostTransform = RecordSpace(usePostTransform: true);
        var viaPreMultiplied = RecordSpace(usePostTransform: false);

        // 1. Pixels must be equal bit-for-bit in both GPU and CPU renderers.
        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White };
        var pixelsPost = DrawPicture(painter, viaPostTransform, options);
        AssertNoMissedPlanes(painter);
        var pixelsPre = DrawPicture(painter, viaPreMultiplied, options);
        AssertNoMissedPlanes(painter);
        AssertPixelsExact(pixelsPre, pixelsPost, $"Plane(p, opts, move) vs Plane(p * move, opts) in Space ({kind})");

        // 2. VisibleImageFinder must discover the exact same set of images in both pictures.
        var foundPost = FindVisibleImages(viaPostTransform, new RectF64(0, 0, width, height));
        var foundPre = FindVisibleImages(viaPreMultiplied, new RectF64(0, 0, width, height));
        Assert.AreEqual(2, foundPost.Count, "Expected both images in space to be found.");
        Assert.IsTrue(foundPre.SetEquals(foundPost), "VisibleImageFinder found different images between post-transform and pre-multiplied plane.");

        // 3. RedrawHistory must find no change between the two pictures.
        var history = new RedrawHistory();
        var size = new Size32(width, height);
        history.Update(viaPreMultiplied, options);
        Assert.IsFalse(history.GetArea(size, age: 0).IsEmpty);
        history.EndFrame(default);
        history.Update(viaPostTransform, options);
        Assert.IsTrue(history.GetArea(size, age: 1).IsEmpty, "RedrawHistory reported a change between Plane(p, opts, move) and Plane(p * move, opts) in Space.");

        static HashSet<ImageSource> FindVisibleImages(Picture picture, RectF64 view)
        {
            var found = new HashSet<ImageSource>();
            var visits = VisibleImageFinder.MaxVisits;
            VisibleImageFinder.TryFind(picture.Content, Matrix3x2F64.Identity, view, view, new CollectingImageVisitor(found), findsAll: true, ref visits);
            return found;
        }
    }

    private sealed class CollectingImageVisitor(HashSet<ImageSource> found) : IVisibleImageVisitor
    {
        public void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix) => found.Add(image);
    }
}
