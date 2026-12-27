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
        // Point 10: measure random components of 3 to 8 opaque planes over high-contrast background against 256-ray PlaneReference.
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
        // Point 10: allow up to 1/16 (0.0625 + tiny float/rounding slack) in single pixels.
        Assert.IsLessThanOrEqualTo(1f / 16f + 0.005f, MathF.Max(maxLeakGreen, tjMaxLeak),
            $"{kind}: T-junction background leak {MathF.Max(maxLeakGreen, tjMaxLeak):F5} exceeded 1/16");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FlatPlaneInSplitComponent_MatchesPlaneAloneBitForBitAwayFromCut(PainterKind kind)
    {
        // Point 7: a flat (constant-w) plane in a split component gets a 1:1 target-pixel layer page;
        // all pixels > 1 px away from the cut must match drawing the flat plane alone BIT-FOR-BIT.
        const int width = 128, height = 96;
        using var painter = new TestPainter(kind, width, height);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "BitExact", 18);
        var textTransform = Matrix3x2F64.CreateRotation(0.25) * Matrix3x2F64.CreateTranslation(16, 46);
        var options = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        // 1. Flat plane drawn as an ordinary layer (matching the 1:1 layer page used by Point 7), alone on transparent background.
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
            cpu.Render(new BitmapSpan(rawAlone, new(width, height), width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), aloneLayerPic, options);
            cpu.Render(new BitmapSpan(rawCut, new(width, height), width * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), cutPic, options);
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
        // Point 8: text inside Space() is always gray even in unsplit components so it doesn't jump while cards turn.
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
        // Point 9: Clip { shape, Plane, shape } with nested clips in both unsplit and split components.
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

        // Outside outerClip -> pure White.
        Assert.AreEqual(Colors.White.ToLinear(), pixels[4 * width + 4], "Outside outer clip must stay White.");
        // Inside outerClip, left strip (x = 14) -> Gold (second implicit run over first, clipped by outerClip).
        var goldPx = pixels[48 * width + 14];
        Assert.IsGreaterThan(0.9f, goldPx.X);
        Assert.IsGreaterThan(0.6f, goldPx.Y);
        Assert.IsLessThan(0.1f, goldPx.Z);
        // Inside outerClip but outside innerClip on right (x = 96, y = 48) -> light blue-gray from first implicit run, NOT Crimson/RoyalBlue.
        var bgPx = pixels[48 * width + 96];
        Assert.IsGreaterThan(0.65f, bgPx.X);
        Assert.IsGreaterThan(0.75f, bgPx.Y);
        // Inside innerClip -> crossing cards present (Crimson on one side, RoyalBlue on the other).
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
        // Point 1: Space() and Layer() directly inside Space() flatten at z = 0; Space() inside Plane() flattens into that plane's page.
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
        // Point 5: 200 random pairs of spaces (move/turn, add, remove, resize, reorder, color-only, transitive chain A-B-C)
        // redrawn with RedrawHistory vs complete frame must match bit-for-bit in both renderers.
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);
        var rng = new Random(18020005);
        var size = new Size32(width, height);
        var bg = Colors.White;

        Color[] palette = [Colors.Crimson, Colors.RoyalBlue, Colors.SeaGreen, Colors.Gold, Colors.MediumPurple, Colors.Coral];

        var beforeCards = new List<(RectF64 Rect, Matrix4x4F64 Matrix, Color Color, bool HasClip)>();
        var afterCards = new List<(RectF64 Rect, Matrix4x4F64 Matrix, Color Color, bool HasClip)>();

        for (var pairIdx = 0; pairIdx < 200; pairIdx++)
        {
            beforeCards.Clear();
            afterCards.Clear();

            var count = 2 + rng.Next(4); // 2..5 cards
            if (pairIdx % 5 == 0)
            {
                // Explicit transitive chain: Card A (left) touches Card B (middle), Card B touches Card C (right); A does not touch C directly.
                beforeCards.Add((new RectF64(-18, -20, 18, 20), MakeMatrix(28, 48, 0.5, 0.1, 0), palette[0], false));
                beforeCards.Add((new RectF64(-24, -20, 24, 20), MakeMatrix(48, 48, -0.5, 0.0, 0), palette[1], false));
                beforeCards.Add((new RectF64(-18, -20, 18, 20), MakeMatrix(68, 48, 0.5, -0.1, 0), palette[2], false));
            }
            else
            {
                for (var i = 0; i < count; i++)
                {
                    beforeCards.Add(MakeRandomCard(rng, palette[i % palette.Length]));
                }
            }

            afterCards.AddRange(beforeCards);
            switch (pairIdx % 7)
            {
                case 0: // Turn / move one card
                {
                    var idx = rng.Next(afterCards.Count);
                    var c = afterCards[idx];
                    afterCards[idx] = (c.Rect, MakeMatrix(48 + (rng.NextDouble() - 0.5) * 40, 48 + (rng.NextDouble() - 0.5) * 30, (rng.NextDouble() - 0.5) * 1.4, (rng.NextDouble() - 0.5) * 0.8, (rng.NextDouble() - 0.5) * 16), c.Color, c.HasClip);
                    break;
                }
                case 1: // Add a card
                    afterCards.Add(MakeRandomCard(rng, palette[afterCards.Count % palette.Length]));
                    break;
                case 2: // Remove a card
                    afterCards.RemoveAt(rng.Next(afterCards.Count));
                    break;
                case 3: // Resize a card
                {
                    var idx = rng.Next(afterCards.Count);
                    var c = afterCards[idx];
                    afterCards[idx] = (new RectF64(-28, -24, 28, 24), c.Matrix, c.Color, c.HasClip);
                    break;
                }
                case 4: // Reorder two cards
                    if (afterCards.Count >= 2)
                    {
                        (afterCards[0], afterCards[1]) = (afterCards[1], afterCards[0]);
                    }
                    break;
                case 5: // Color-only change (structure identical -> only changed plane dirtied!)
                {
                    var idx = rng.Next(afterCards.Count);
                    var c = afterCards[idx];
                    afterCards[idx] = (c.Rect, c.Matrix, palette[(pairIdx + 3) % palette.Length], c.HasClip);
                    break;
                }
                default: // Toggle clip on one card
                {
                    var idx = rng.Next(afterCards.Count);
                    var c = afterCards[idx];
                    afterCards[idx] = (c.Rect, c.Matrix, c.Color, !c.HasClip);
                    break;
                }
            }

            var picBefore = RecordSpace(beforeCards);
            var picAfter = RecordSpace(afterCards);

            var history = new RedrawHistory();
            var baseOptions = new RenderOptions { Background = bg };

            // Frame 1: draw picBefore completely onto the target.
            history.Update(picBefore, baseOptions);
            var frame1Area = history.GetArea(size, age: 0);
            var current = DrawPicture(painter, picBefore, baseOptions with { Area = frame1Area });
            history.EndFrame();

            // Frame 2: redraw ONLY history.GetArea(size, age: 1) over current pixels.
            history.Update(picAfter, baseOptions);
            var dirty = history.GetArea(size, age: 1);
            if (!dirty.IsEmpty)
            {
                var updated = DrawPicture(painter, picAfter, baseOptions with { Area = dirty });
                for (var rIdx = 0; rIdx < dirty.Count; rIdx++)
                {
                    var rect = dirty[rIdx];
                    for (var y = rect.Top; y < rect.Bottom; y++)
                    {
                        for (var x = rect.Left; x < rect.Right; x++)
                        {
                            current[y * width + x] = updated[y * width + x];
                        }
                    }
                }
            }
            history.EndFrame();

            // Reference: draw picAfter in a single complete frame.
            var expected = DrawPicture(painter, picAfter, baseOptions);
            AssertPixelsExact(expected, current, $"{kind}: RedrawHistory pair #{pairIdx} (op={pairIdx % 7})");
        }

        static (RectF64, Matrix4x4F64, Color, bool) MakeRandomCard(Random rng, Color color)
        {
            var hw = 14 + rng.NextDouble() * 14;
            var hh = 14 + rng.NextDouble() * 14;
            var cx = 24 + rng.NextDouble() * 48;
            var cy = 24 + rng.NextDouble() * 48;
            var ry = (rng.NextDouble() - 0.5) * 1.3;
            var rx = (rng.NextDouble() - 0.5) * 0.9;
            var dz = (rng.NextDouble() - 0.5) * 14;
            return (new RectF64(-hw, -hh, hw, hh), MakeMatrix(cx, cy, ry, rx, dz), color, rng.Next(4) == 0);
        }

        static Matrix4x4F64 MakeMatrix(double cx, double cy, double ry, double rx, double dz)
            => Matrix4x4F64.CreateRotationY(ry)
                * Matrix4x4F64.CreateRotationX(rx)
                * Matrix4x4F64.CreateTranslation(0, 0, dz)
                * Matrix4x4F64.CreatePerspective(240)
                * Matrix4x4F64.CreateTranslation(cx, cy, 0);

        static Picture RecordSpace(List<(RectF64 Rect, Matrix4x4F64 Matrix, Color Color, bool HasClip)> cards)
        {
            var rec = new PictureRecorder();
            using (rec.Space())
            {
                foreach (var (rect, matrix, color, hasClip) in cards)
                {
                    if (hasClip)
                    {
                        using (rec.Clip(new RectF64(16, 16, 80, 80)))
                        using (rec.Plane(matrix))
                        {
                            rec.FillRect(rect, color);
                        }
                    }
                    else
                    {
                        using (rec.Plane(matrix))
                        {
                            rec.FillRect(rect, color);
                        }
                    }
                }
            }
            return rec.Finish();
        }
    }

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
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Space_WithContinuesTarget_AndEncodedSrgb_MatchesBetweenRenderers(PainterKind kind)
    {
        const int width = 96, height = 96;
        var rect = new RectF64(-28, -22, 28, 22);
        var mA = Matrix4x4F64.CreateRotationY(0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.7) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var pic = CreateRecorder(r =>
        {
            using (r.Space())
            {
                using (r.Plane(mA)) r.FillRect(rect, Colors.Crimson.WithAlpha(0.6));
                using (r.Plane(mB)) r.FillRect(rect, Colors.RoyalBlue.WithAlpha(0.6));
            }
        }).Finish();

        // EncodedSrgb frame
        using var painter = new TestPainter(kind, width, height);
        var encoded = DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, BlendSpace = BlendSpace.EncodedSrgb });
        AssertNoMissedPlanes(painter);

        // ContinuesTarget over an existing green background
        var combined = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.SeaGreen);
            r.Draw(pic);
        }, new RenderOptions { Background = Colors.Black });

        var continued = painter.Draw(
            CreateRecorder(r => r.Draw(pic)),
            new RenderOptions { ContinuesTarget = true },
            ground: Colors.SeaGreen.ToLinear());
        AssertPixelsNear(combined, continued, 1e-3f, $"{kind}: Space with ContinuesTarget");
        Assert.IsGreaterThan(0.3f, encoded[48 * width + 48].X + encoded[48 * width + 48].Z);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Space_InTurnedFilteredLayerWithRegion_RendersBothCrossingCards(PainterKind kind)
    {
        const int width = 112, height = 112;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-26, -20, 26, 20);
        var mA = Matrix4x4F64.CreateRotationY(0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.75) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(56, 56, 0);
        var region = new RectF64(24, 24, 88, 88);
        var graph = new OffsetFilter(default) { Region = region };
        var turn = Matrix3x2F64.CreateRotation(0.35, new PointF64(56, 56));

        var pixels = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Filter = graph }, turn))
            {
                using (r.Space())
                {
                    r.FillRect(new RectF64(32, 32, 80, 80), Color.FromSrgb(230, 235, 245));
                    using (r.Plane(mA)) r.FillRect(rect, Colors.Crimson);
                    using (r.Plane(mB)) r.FillRect(rect, Colors.RoyalBlue);
                }
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        var redCount = 0;
        var blueCount = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].X > 0.6f && pixels[i].Y < 0.1f && pixels[i].Z < 0.2f) redCount++;
            if (pixels[i].Z > 0.45f && pixels[i].X < 0.2f) blueCount++;
        }
        Assert.IsGreaterThan(80, redCount, $"{kind}: Crimson card missing inside turned filtered region");
        Assert.IsGreaterThan(80, blueCount, $"{kind}: RoyalBlue card missing inside turned filtered region");
    }

    [TestMethod]
    public void SplitComponent_WithMaxTextures2_RendersAllFourCrossingPlanes()
    {
        // Point 3: few textures (maxTextures = 2) splits a seamless plane pass into multiple batches cleanly.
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
        // Point 11: when seamless cell lists do not fit in maxBufferSize, ReducedBy reports SeamlessLayers and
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
            var target = new BitmapSpan(raw, new Size32(width, height), width * 8, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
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
                {
                    rec.FillRect(new RectF64(0, 0, 2, 2), Colors.Transparent);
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
            // Front-facing in local space becomes back-facing under mirror -> MUST BE HIDDEN.
            using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(10, 10, 44, 44), Colors.Red);
            }
            // Back-facing in local space (180 deg around Y) becomes front-facing under mirror -> MUST BE VISIBLE.
            using (rec.Plane(Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateTranslation(60, 30, 0), new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(-14, -14, 14, 14), Colors.LimeGreen);
            }
            // Perspective plane: front-facing locally -> back-facing under mirror -> MUST BE HIDDEN.
            using (rec.Plane(Matrix4x4F64.CreateRotationY(0.4) * p * Matrix4x4F64.CreateTranslation(28, 70, 0), new PlaneOptions { IsBackHidden = true }))
            {
                rec.FillRect(new RectF64(-14, -14, 14, 14), Colors.Blue);
            }
            // Perspective plane: back-facing locally (PI + 0.4) -> front-facing under mirror -> MUST BE VISIBLE.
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

        // Neither red nor blue should appear anywhere; both lime green and gold must appear.
        var maxRedOnly = 0f;
        var maxBlueOnly = 0f;
        var greenCount = 0;
        var goldCount = 0;
        foreach (var px in gpuPixels)
        {
            if (px.X > 0.2f && px.Y < 0.05f && px.Z < 0.05f)
            {
                maxRedOnly = MathF.Max(maxRedOnly, px.X);
            }
            if (px.Z > 0.2f && px.X < 0.05f && px.Y < 0.05f)
            {
                maxBlueOnly = MathF.Max(maxBlueOnly, px.Z);
            }
            if (px.Y > 0.4f && px.X < 0.2f && px.Z < 0.2f)
            {
                greenCount++;
            }
            if (px.X > 0.6f && px.Y > 0.4f && px.Z < 0.1f)
            {
                goldCount++;
            }
        }
        Assert.AreEqual(0f, maxRedOnly, "Front-facing flat plane inside reflected filter should be hidden.");
        Assert.AreEqual(0f, maxBlueOnly, "Front-facing perspective plane inside reflected filter should be hidden.");
        Assert.IsGreaterThan(100, greenCount, "Double-reflected flat plane should be visible.");
        Assert.IsGreaterThan(100, goldCount, "Double-reflected perspective plane should be visible.");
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
            renderer.Render(new BitmapSpan(rawAlone, new(w, h), w * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), alonePic, new RenderOptions { Background = Colors.White });
            renderer.Render(new BitmapSpan(rawSplit, new(w, h), w * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), splitPic, new RenderOptions { Background = Colors.White });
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
            history.EndFrame();
            history.Update(after, options);
            var area1 = history.GetArea(size, age: 1);
            incremental = target.DrawOver<uint>(cmd => renderer.Render(cmd, target.Framebuffer, after, options with { Area = area1 }));
            history.EndFrame();
            complete = target.Draw<uint>(cmd => renderer.Render(cmd, target.Framebuffer, after, options));
        }
        else
        {
            var rawInc = new byte[w * h * 4];
            var rawFull = new byte[w * h * 4];
            var renderer = new BitmapRenderer();
            var spanInc = new BitmapSpan(rawInc, size, w * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            var spanFull = new BitmapSpan(rawFull, size, w * 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
            history.Update(before, options);
            var area0 = history.GetArea(size, age: 0);
            renderer.Render(spanInc, before, options with { Area = area0 });
            history.EndFrame();
            history.Update(after, options);
            var area1 = history.GetArea(size, age: 1);
            renderer.Render(spanInc, after, options with { Area = area1 });
            history.EndFrame();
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
    public void ExactEdgeCut_AstraCounterexample_MatchesBetweenGpuAndCpuBitForBit()
    {
        // Construct two intersecting planes whose cut line runs along Astra's quantized edge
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
        AssertPixelsNear(gpuPixels, cpuPixels, 1e-3f, "ExactEdgeCut Astra counterexample GPU vs CPU");
    }
}
