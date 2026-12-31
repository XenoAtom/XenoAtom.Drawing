// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>End-to-end GPU and CPU rendering tests for single planes with perspective.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class PlaneRenderingTests
{
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SolidOpaqueCard_MatchesDirectlyFilledPolygon(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var rect = new RectF64(-35.3, -24.7, 35.4, 24.6); // Fractional dimensions to exercise ceil(w*s)/w scale alignment
        var m = Matrix4x4F64.CreateRotation(0.2, 1.0, 0.1, 0.65)
            * Matrix4x4F64.CreatePerspective(260)
            * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var planePixels = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(rect, Colors.SteelBlue);
            }
        });
        AssertNoMissedPlanes(painter);

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryClipPolygon(rect, m, new RectF64(0, 0, width, height), verts, out var count));
        var polyPath = new PathBuilder();
        polyPath.MoveTo(verts[0]);
        for (var i = 1; i < count; i++) polyPath.LineTo(verts[i]);
        polyPath.Close();
        var polygon = polyPath.Build();

        var directPixels = painter.Draw(r => r.Fill(polygon, Colors.SteelBlue));

        AssertPixelsNear(directPixels, planePixels, 1.5e-3f, "Solid opaque card vs direct polygon");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FlatPlaneWithoutPerspective_StaysSharp_IsolatesModesAndBackdrops_AndUsesPageWithScale(PainterKind kind)
    {
        const int width = 96, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Sharp!", 18);

        // 1. Non-perspective translate3d without Scale: must match Layer(default, matrix2D) bit-for-bit, including LCD text.
        var m3d = Matrix4x4F64.CreateTranslation(12.25, 34.5, 42.0);
        var m2d = Matrix3x2F64.CreateTranslation(12.25, 34.5);

        var flatPlane = painter.Draw(r =>
        {
            using (r.Plane(m3d))
            {
                r.FillRect(new RectF64(-4, -22, 72, 10), Colors.White);
                r.DrawGlyphs(run, Colors.Black);
            }
        }, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb });

        if (painter.Renderer is { } gpuRenderer)
        {
            Assert.AreEqual(0, gpuRenderer.PlaneDraws, "Non-perspective plane without Scale must not rasterize a plane page.");
        }

        var directLayer = painter.Draw(r =>
        {
            using (r.Layer(default, m2d))
            {
                r.FillRect(new RectF64(-4, -22, 72, 10), Colors.White);
                r.DrawGlyphs(run, Colors.Black);
            }
        }, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb });

        AssertPixelsExact(directLayer, flatPlane, "Non-perspective plane without Scale vs sharp Layer");

        // 2. BlendMode inside a non-perspective plane must still see ONLY the plane (never folded into outer background).
        var blendIsolated = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.Blue);
            using (r.Plane(Matrix4x4F64.CreateTranslation(10, 10, 0)))
            {
                using (r.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
                {
                    r.FillRect(new RectF64(0, 0, 40, 40), Colors.Red);
                }
            }
        });
        // Without isolation, Red * Blue = Black; with isolation, Red multiplies transparent inside the plane and draws over Blue -> Red.
        var pBlend = blendIsolated[25 * width + 25];
        Assert.IsGreaterThan(0.95f, pBlend.X, "Multiply inside flat plane must not see outer blue background.");
        Assert.IsLessThan(0.05f, pBlend.Z);

        // 3. DrawBackdrop inside a non-perspective plane must also see ONLY the plane.
        var backdropIsolated = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.Red);
            using (r.Plane(Matrix4x4F64.CreateTranslation(40, 32, 0)))
            {
                r.FillRect(new RectF64(-25, -20, -15, 20), Colors.Green);
                r.DrawBackdrop(new RectF64(0, -10, 20, 10), new Backdrop { ColorMatrix = ColorMatrix.CreateInversion(1) });
            }
        });
        var atBackdrop = backdropIsolated[32 * width + 50];
        Assert.IsGreaterThan(0.95f, atBackdrop.X, "Backdrop inside flat plane must not invert outer red background.");
        Assert.IsLessThan(0.05f, atBackdrop.Y);

        // 4. With explicit Scale, even a non-perspective plane uses a page (so an animation keeps one look).
        var scaledGray = painter.Draw(r =>
        {
            using (r.Plane(m3d, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(new RectF64(-4, -22, 72, 10), Colors.White);
                r.DrawGlyphs(run, Colors.Black);
            }
        }, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None });
        var scaledLcd = painter.Draw(r =>
        {
            using (r.Plane(m3d, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(new RectF64(-4, -22, 72, 10), Colors.White);
                r.DrawGlyphs(run, Colors.Black);
            }
        }, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb });
        AssertPixelsExact(scaledGray, scaledLcd, "Flat plane with explicit Scale uses a page (grayscale text)");
        if (painter.Renderer is { } gpuScaled)
        {
            Assert.AreEqual(1, gpuScaled.PlaneDraws);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TurnedCheckerCard_Matches16x16RayReference_InteriorAndEdgeErrors(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        var card = new RectF64(-32, -32, 32, 32);
        var m = Matrix4x4F64.CreateRotation(0.3, 0.9, -0.1, 0.7)
            * Matrix4x4F64.CreatePerspective(220)
            * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var actual = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-32, -32, 0, 0), Colors.Crimson);
                r.FillRect(new RectF64(0, -32, 32, 0), Colors.Gold);
                r.FillRect(new RectF64(-32, 0, 0, 32), Colors.SeaGreen);
                r.FillRect(new RectF64(0, 0, 32, 32), Colors.RoyalBlue);
            }
        }, new RenderOptions { Background = Colors.White });
        AssertNoMissedPlanes(painter);

        var reference = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(card, m)],
            (_, u, v) => (u < 0, v < 0) switch
            {
                (true, true) => Colors.Crimson,
                (false, true) => Colors.Gold,
                (true, false) => Colors.SeaGreen,
                _ => Colors.RoyalBlue,
            },
            Colors.White);

        // Classify every pixel using the exact ray reference: interior of a single checker field vs outer edge vs internal seam.
        var worstEdgeX = -1;
        var worstEdgeY = -1;
        var maxFieldError = 0.0;
        var maxOuterEdgeError = 0.0;
        var maxCrossEdgeError = 0.0;
        var fieldCount = 0;
        var outerEdgeCount = 0;
        var crossEdgeExcludedCount = 0;

        Assert.IsTrue(PlaneMath.TryComputeInverseHomography(Matrix3x2F64.Identity, m, 0, 0, 48, 48, out var inv));
        var white = Colors.White.ToLinear();
        var colors = new[] { Colors.Crimson.ToLinear(), Colors.Gold.ToLinear(), Colors.SeaGreen.ToLinear(), Colors.RoyalBlue.ToLinear() };

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var refColor = reference[y, x];
                var actColor = actual[y * width + x];
                var err = Vector4D.GetError(refColor, actColor);

                // Check whether all 16x16 samples of this pixel lie inside one solid field, or straddle the outer border.
                var isPureField = false;
                for (var c = 0; c < colors.Length; c++)
                {
                    if (Vector4D.GetError(refColor, colors[c]) < 1e-6)
                    {
                        isPureField = true;
                        break;
                    }
                }
                var isPureBackground = Vector4D.GetError(refColor, white) < 1e-6;

                // A pixel whose 3x3 neighborhood in the reference is all the same solid color is strictly inside a checker field.
                if (isPureField && x > 0 && y > 0 && x + 1 < width && y + 1 < height)
                {
                    var allSame = true;
                    for (var dy = -1; dy <= 1 && allSame; dy++)
                    {
                        for (var dx = -1; dx <= 1 && allSame; dx++)
                        {
                            if (Vector4D.GetError(reference[y + dy, x + dx], refColor) > 1e-6)
                            {
                                allSame = false;
                            }
                        }
                    }
                    if (allSame)
                    {
                        fieldCount++;
                        maxFieldError = Math.Max(maxFieldError, err);
                    }
                }
                else if (!isPureField && !isPureBackground && x > 0 && y > 0 && x + 1 < width && y + 1 < height)
                {
                    // Outer edge pixel: touches background in 3x3 neighborhood. Pixels where the u=0/v=0 internal cross meets
                    // the outer edge are decided uniformly by local distance to the cross and checked separately.
                    var touchesBg = false;
                    for (var dy = -1; dy <= 1 && !touchesBg; dy++)
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            if (Vector4D.GetError(reference[y + dy, x + dx], white) < 1e-6)
                            {
                                touchesBg = true;
                                break;
                            }
                        }
                    }
                    if (!touchesBg)
                    {
                        continue;
                    }

                    var nearCross = false;
                    var rx = x + 0.5f;
                    var ry = y + 0.5f;
                    var qw = rx * inv.H02 + ry * inv.H12 + inv.H22;
                    if (qw > 0f)
                    {
                        var lu = (rx * inv.H00 + ry * inv.H10 + inv.H20) / qw;
                        var lv = (rx * inv.H01 + ry * inv.H11 + inv.H21) / qw;
                        nearCross = MathF.Abs(lu) <= 2f || MathF.Abs(lv) <= 2f;
                    }

                    if (nearCross)
                    {
                        crossEdgeExcludedCount++;
                        maxCrossEdgeError = Math.Max(maxCrossEdgeError, err);
                    }
                    else
                    {
                        outerEdgeCount++;
                        if (err > maxOuterEdgeError)
                        {
                            maxOuterEdgeError = err;
                            worstEdgeX = x;
                            worstEdgeY = y;
                        }
                    }
                }
            }
        }

        Assert.IsGreaterThan(200, fieldCount);
        Assert.IsGreaterThan(100, outerEdgeCount, $"Expected > 100 outer edge pixels ({kind}), got {outerEdgeCount} (excluded near cross: {crossEdgeExcludedCount}).");
        Assert.IsLessThanOrEqualTo(20, crossEdgeExcludedCount, $"Too many outer edge pixels excluded near cross ({kind}): {crossEdgeExcludedCount}");
        Assert.IsLessThan(0.002, maxFieldError, $"Max error inside checker fields ({kind}): {maxFieldError:F5}");
        Assert.IsLessThan(0.03, maxOuterEdgeError, $"Max error at outer edge ({kind}) at ({worstEdgeX},{worstEdgeY}): {maxOuterEdgeError:F5} ref={reference[worstEdgeY, worstEdgeX]} act={actual[worstEdgeY * width + worstEdgeX]}");
        Assert.IsLessThan(0.25, maxCrossEdgeError, $"Max error at cross/edge junctions ({kind}): {maxCrossEdgeError:F5}");
    }

    [TestMethod]
    public void TurnedCard_GpuAndCpuAgreeClosely()
    {
        const int width = 96, height = 96;
        var m = Matrix4x4F64.CreateRotation(0.4, 0.8, 0.1, 0.75)
            * Matrix4x4F64.CreateTranslation(0, 0, -30)
            * Matrix4x4F64.CreatePerspective(200)
            * Matrix4x4F64.CreateTranslation(48, 48, 0);

        Action<PictureRecorder> draw = r =>
        {
            using (r.Plane(m))
            {
                r.FillRoundedRect(new RoundedRectF64(new(-36, -28, 36, 28), 8), new LinearGradient(new(-36, -28), new(36, 28), [new(0, Colors.CornflowerBlue), new(1, Colors.Coral)]));
                r.FillEllipse(new RectF64(-16, -16, 16, 16), Colors.White.WithAlpha(0.7));
            }
        };

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var gpuPixels = gpu.Draw(draw, new RenderOptions { Background = Colors.MidnightBlue });
        var cpuPixels = cpu.Draw(draw, new RenderOptions { Background = Colors.MidnightBlue });
        AssertNoMissedPlanes(gpu);

        AssertPixelsNear(gpuPixels, cpuPixels, 0.015f, "GPU vs CPU turned card");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SamePlaneDrawnTwice_InBlurredLayers_PictureImage_AndNestedPlane_UsesExactPages(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);

        // A 256-wide red (0..128) / blue (128..256) strip recorded once as a Picture with a perspective plane.
        var stripRec = new PictureRecorder();
        var stripMatrix = Matrix4x4F64.CreateRotationY(0.15) * Matrix4x4F64.CreatePerspective(800);
        using (stripRec.Plane(stripMatrix, new PlaneOptions { Scale = 1.0 }))
        {
            stripRec.FillRect(new RectF64(0, 0, 128, 32), Colors.Red);
            stripRec.FillRect(new RectF64(128, 0, 256, 32), Colors.Blue);
        }
        var strip = stripRec.Finish();

        // 1. Drawn twice in the same frame at two translations: top half shows red (left end), bottom half shows blue (right end).
        var twice = painter.Draw(r =>
        {
            r.Draw(strip, Matrix3x2F64.Identity);
            r.Draw(strip, Matrix3x2F64.CreateTranslation(-192, 32));
        });
        AssertNoMissedPlanes(painter);
        Assert.IsGreaterThan(0.9f, twice[16 * width + 32].X, "Top half must sample left (red) page.");
        Assert.IsLessThan(0.05f, twice[16 * width + 32].Z);
        Assert.IsGreaterThan(0.9f, twice[48 * width + 32].Z, "Bottom half must sample right (blue) page.");
        Assert.IsLessThan(0.05f, twice[48 * width + 32].X);

        // 2. Drawn twice inside two blurred layers (halved passes): each blurred layer gets its own exact page.
        var twiceBlurred = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Blur = 8 }))
            {
                r.Draw(strip, Matrix3x2F64.Identity);
            }
            using (r.Layer(new LayerOptions { Blur = 8 }))
            {
                r.Draw(strip, Matrix3x2F64.CreateTranslation(-192, 32));
            }
        });
        AssertNoMissedPlanes(painter);
        Assert.IsGreaterThan(0.8f, twiceBlurred[16 * width + 32].X, "First blurred layer must show red.");
        Assert.IsGreaterThan(0.8f, twiceBlurred[48 * width + 32].Z, "Second blurred layer must show blue.");

        // 3. Same plane drawn both inside a PictureImage and directly in the frame with equal matrices must never collide.
        var picImg = new PictureImage(strip, new RectF64(0, 0, 64, 32), new Size32(64, 32));
        var bothTargets = painter.Draw(r =>
        {
            r.DrawImage(picImg, new RectF64(0, 0, 64, 32));
            r.Draw(strip, Matrix3x2F64.CreateTranslation(-192, 32));
        });
        AssertNoMissedPlanes(painter);
        Assert.IsGreaterThan(0.9f, bothTargets[16 * width + 32].X);
        Assert.IsGreaterThan(0.9f, bothTargets[48 * width + 32].Z);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneHalfBesideTargetInBlurredLayer_MatchesLargerTarget(PainterKind kind)
    {
        const int smallW = 64, smallH = 64;
        const int pad = 32;
        const int largeW = smallW + pad * 2, largeH = smallH + pad * 2;

        // Plane 1 lies half beside the target (-16..24); Plane 2 lies completely beside the target (-12..-2) inside Blur = 12 reach.
        var mHalf = Matrix4x4F64.CreateRotationY(0.25) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(4, 32, 0);
        var mOutside = Matrix4x4F64.CreateRotationY(0.2) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(-7, 32, 0);

        Action<PictureRecorder> drawScene = r =>
        {
            using (r.Layer(new LayerOptions { Blur = 12 }))
            {
                using (r.Plane(mHalf, new PlaneOptions { Scale = 1.0 }))
                {
                    r.FillRect(new RectF64(-20, -20, 0, 20), Colors.Crimson);
                    r.FillRect(new RectF64(0, -20, 20, 20), Colors.Gold);
                }
                using (r.Plane(mOutside, new PlaneOptions { Scale = 1.0 }))
                {
                    r.FillRect(new RectF64(-5, -20, 5, 20), Colors.DodgerBlue);
                }
            }
        };

        using var smallPainter = new TestPainter(kind, smallW, smallH);
        using var largePainter = new TestPainter(kind, largeW, largeH);

        var smallPixels = smallPainter.Draw(drawScene, new RenderOptions { Background = Colors.White });
        var largePixels = largePainter.Draw(drawScene, new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateTranslation(pad, pad) });
        AssertNoMissedPlanes(smallPainter);
        AssertNoMissedPlanes(largePainter);

        // Extract the matching [pad..pad+smallW, pad..pad+smallH] region from the larger target.
        var expected = new Vector4[smallW * smallH];
        for (var y = 0; y < smallH; y++)
        {
            for (var x = 0; x < smallW; x++)
            {
                expected[y * smallW + x] = largePixels[(y + pad) * largeW + (x + pad)];
            }
        }

        // The left edge of smallPixels must show the blurred Crimson + DodgerBlue from x < 0, matching the larger target.
        Assert.IsLessThan(0.95f, smallPixels[32 * smallW + 0].Y, "Blur from plane beside left edge must reach pixel x=0.");
        AssertPixelsNear(expected, smallPixels, 0.015f, $"Blurred plane beside target vs larger target ({kind})");
    }

    [TestMethod]
    public void PartialFrame_DrawsOnlyTouchedPlanePages()
    {
        const int width = 220, height = 100;
        using var painter = new TestPainter(PainterKind.Gpu, width, height);
        var rec = new PictureRecorder();
        var perspective = Matrix4x4F64.CreatePerspective(300);

        // Ten tilted cards laid out at x = 20, 40, ..., 200; a blinking caret sits at x = 2..6.
        for (var i = 0; i < 10; i++)
        {
            var m = Matrix4x4F64.CreateRotationY(0.35) * perspective * Matrix4x4F64.CreateTranslation(22 + i * 20, 50, 0);
            using (rec.Plane(m))
            {
                rec.FillRect(new RectF64(-7, -20, 7, 20), Colors.SteelBlue);
            }
        }
        rec.FillRect(new RectF64(2, 30, 5, 70), Colors.Black);
        var pic = rec.Finish();

        // Full frame draws all 10 plane pages.
        DrawPicture(painter, pic, new RenderOptions { Background = Colors.White });
        Assert.AreEqual(10, painter.Renderer!.PlaneDraws);
        Assert.AreEqual(0, painter.Renderer.MissedPlanes);

        // Blinking caret area (0..8) touches none of the 10 cards -> 0 plane pages drawn!
        DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, Area = new Rect32(0, 20, 8, 80) });
        Assert.AreEqual(0, painter.Renderer.PlaneDraws);
        Assert.AreEqual(0, painter.Renderer.MissedPlanes);

        // Partial area touching only the 3rd card (x = 56..68) draws exactly 1 plane page!
        DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, Area = new Rect32(58, 40, 66, 60) });
        Assert.AreEqual(1, painter.Renderer.PlaneDraws);
        Assert.AreEqual(0, painter.Renderer.MissedPlanes);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void LowScaleTurnedClip_RedrawAfterRemovalMatchesFullFrame(PainterKind kind)
    {
        const int width = 160, height = 160;
        using var painter = new TestPainter(kind, width, height);
        var history = new RedrawHistory();

        var withPlaneRec = new PictureRecorder();
        using (withPlaneRec.Plane(Matrix4x4F64.CreateTranslation(80, 80, 0), new PlaneOptions { Scale = 0.05 }))
        using (withPlaneRec.Layer(default, new Matrix3x2F64(1, 0, 1.5, 1, 0, 0)))
        using (withPlaneRec.Clip(new RectF64(-10, -10, 10, 10)))
        {
            withPlaneRec.FillRect(new RectF64(-10, -10, 10, 10), Colors.Crimson);
        }
        var withPlane = withPlaneRec.Finish();
        var empty = new PictureRecorder().Finish();

        history.Update(withPlane, default);
        history.GetArea(new Size32(width, height), age: 0);
        history.EndFrame(default);

        var frameBefore = DrawPicture(painter, withPlane, new RenderOptions { Background = Colors.White });

        history.Update(empty, default);
        var dirtyArea = history.GetArea(new Size32(width, height), age: 1);
        history.EndFrame(default);

        // Redraw ONLY the dirty area on top of frameBefore: every changed pixel must be cleared back to White!
        var redrawn = painter.Draw(r => r.Draw(empty), new RenderOptions { Background = Colors.White, Area = dirtyArea });
        var white = Colors.White.ToLinear();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var idx = y * width + x;
                var pixelAfter = RedrawRenderingTests.Contains(dirtyArea, x, y) ? redrawn[idx] : frameBefore[idx];
                Assert.IsLessThanOrEqualTo(1e-3f, Vector4.Distance(white, pixelAfter),
                    $"Stale pixel left at ({x},{y}) after removing Scale=0.05 turned-clip plane ({kind}): {pixelAfter}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ExactSecondWay_RoundedClip_BlendOpacity_NestedPlane_AndEncodedSrgb(PainterKind kind)
    {
        const int width = 80, height = 80;
        using var painter = new TestPainter(kind, width, height);
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(40, 40, 0);

        // 1. Plane in a rounded clip == unclipped plane multiplied by rounded clip coverage.
        var clipRect = new RoundedRectF64(new(20, 20, 60, 60), 12);
        var clipped = painter.Draw(r =>
        {
            using (r.Clip(clipRect))
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-35, -35, 35, 35), Colors.Crimson);
            }
        });
        var clipMask = painter.Draw(r => r.FillRoundedRect(clipRect, Colors.White));
        var refCard = PlaneReference.Render(
            new Rect32(0, 0, width, height),
            [new ReferencePlane(new RectF64(-35, -35, 35, 35), m)],
            (_, _, _) => Colors.Crimson,
            Colors.Transparent);
        var expectedClipped = new Vector4[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var c = refCard[y, x];
                expectedClipped[y * width + x] = new Vector4((float)c.X, (float)c.Y, (float)c.Z, (float)c.W) * clipMask[y * width + x].W;
            }
        }
        AssertPixelsNear(expectedClipped, clipped, 0.035f, $"Plane in rounded clip vs PlaneReference * clip ({kind})");

        // 2. Layer with BlendMode.Multiply and Opacity = 0.5 around a plane == plane alone, multiplied and blended by hand.
        var bgColor = Color.FromLinear(0.6f, 0.8f, 0.7f, 1.0f);
        var bgLin = bgColor.ToLinear();
        var planeAlone = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-30, -30, 30, 30), Colors.Coral);
            }
        });
        var layered = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), bgColor);
            using (r.Layer(new LayerOptions { Opacity = 0.5, BlendMode = BlendMode.Multiply }))
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-30, -30, 30, 30), Colors.Coral);
            }
        });
        var expectedLayered = new Vector4[width * height];
        for (var i = 0; i < planeAlone.Length; i++)
        {
            var s = planeAlone[i] * 0.5f; // premultiplied source with layer opacity 0.5
            // Porter-Duff Multiply over opaque dst: src_rgb * dst_rgb + dst_rgb * (1 - src_a)
            var rgb = new Vector3(s.X * bgLin.X, s.Y * bgLin.Y, s.Z * bgLin.Z) + new Vector3(bgLin.X, bgLin.Y, bgLin.Z) * (1f - s.W);
            expectedLayered[i] = new Vector4(rgb, 1f);
        }
        AssertPixelsNear(expectedLayered, layered, 0.01f, $"Plane in Multiply + Opacity layer vs hand-mixed ({kind})");

        // 3. Nested plane (no perspective in inner plane, same axis) == single plane with inner * outer matrix.
        var innerFlat = Matrix4x4F64.CreateScale(0.6, 0.6, 1.0) * Matrix4x4F64.CreateTranslation(5, -4, 0);
        var nested = painter.Draw(r =>
        {
            using (r.Plane(m, new PlaneOptions { Scale = 2.0 }))
            {
                using (r.Plane(innerFlat, new PlaneOptions { Scale = 2.0 }))
                {
                    r.FillRect(new RectF64(-20, -20, 20, 20), Colors.MediumPurple);
                }
            }
        });
        var combined = painter.Draw(r =>
        {
            using (r.Plane(innerFlat * m, new PlaneOptions { Scale = 2.0 }))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.MediumPurple);
            }
        });
        AssertPixelsNear(combined, nested, 0.03f, $"Nested plane vs single plane with product matrix ({kind})");

        // 4. EncodedSrgb frame: opaque mid-gray + translucent Coral over Navy must match encoded sRGB mixing.
        var navy = Colors.Navy;
        var midGray = Color.FromSrgb(128, 128, 128);
        var translucentCoral = Colors.Coral.WithAlpha(0.5);
        var srgbActual = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-30, -30, 0, 30), midGray);
                r.FillRect(new RectF64(0, -30, 30, 30), translucentCoral);
            }
        }, new RenderOptions { Background = navy, BlendSpace = BlendSpace.EncodedSrgb });

        // Compare interior pixels against exact encoded sRGB blend (in encoded space: out = src_srgb * a + bg_srgb * (1 - a)).
        static float EncodeChannel(double c) => (float)(c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055);
        static Vector3 EncodeSrgb(Vector4 lin) => new(EncodeChannel(lin.X), EncodeChannel(lin.Y), EncodeChannel(lin.Z));
        static Vector3 DecodeSrgb(Vector3 enc) => new(
            (float)ToneCurve.DecodeSrgb(enc.X),
            (float)ToneCurve.DecodeSrgb(enc.Y),
            (float)ToneCurve.DecodeSrgb(enc.Z));

        var bgEnc = EncodeSrgb(navy.ToLinear());
        var grayLin = midGray.ToLinear();
        var coralEnc = EncodeSrgb(Colors.Coral.ToLinear());
        var expectedCoralOverNavyLin = DecodeSrgb(coralEnc * 0.5f + bgEnc * 0.5f);

        // Sample interior of left half (opaque mid-gray at (30, 40)) and right half (translucent coral at (50, 40)).
        var actualGray = srgbActual[40 * width + 30];
        var actualCoral = srgbActual[40 * width + 50];
        Assert.IsLessThanOrEqualTo(0.01f, Vector4.Distance(grayLin, actualGray),
            $"EncodedSrgb opaque mid-gray mismatch ({kind}): expected={grayLin}, actual={actualGray}");
        Assert.IsLessThanOrEqualTo(0.01f, Vector3.Distance(expectedCoralOverNavyLin, new Vector3(actualCoral.X, actualCoral.Y, actualCoral.Z)),
            $"EncodedSrgb translucent coral over navy mismatch ({kind}): expected={expectedCoralOverNavyLin}, actual={actualCoral}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OddWidthMinifiedPlane_AndHorizonEdgePixel_RenderAccurately(PainterKind kind)
    {
        // 1. Odd-width 15-wide black plane with white stripe at x=9..10, projected at half width onto 6-wide target, translated by 1 px.
        using (var painter = new TestPainter(kind, 6, 8))
        {
            var draw1 = painter.Draw(r =>
            {
                using (r.Plane(Matrix4x4F64.CreateScale(0.5, 1, 1) * Matrix4x4F64.CreateTranslation(-1.5, 0, 0), new PlaneOptions { Scale = 1.0 }))
                {
                    r.FillRect(new RectF64(0, 0, 15, 8), Colors.Black);
                    r.FillRect(new RectF64(9, 0, 10, 8), Colors.White);
                }
            });
            var draw2 = painter.Draw(r =>
            {
                using (r.Plane(Matrix4x4F64.CreateScale(0.5, 1, 1) * Matrix4x4F64.CreateTranslation(-2.5, 0, 0), new PlaneOptions { Scale = 1.0 }))
                {
                    r.FillRect(new RectF64(0, 0, 15, 8), Colors.Black);
                    r.FillRect(new RectF64(9, 0, 10, 8), Colors.White);
                }
            });
            // Pixel x=3 in draw1 corresponds to pixel x=2 in draw2 (shifted left by 1 pixel): brightness must match!
            Assert.IsLessThanOrEqualTo(0.005f, MathF.Abs(draw1[4 * 6 + 3].X - draw2[4 * 6 + 2].X),
                $"Odd-width mipmap brightness shifted across edge scroll ({kind}): {draw1[4 * 6 + 3].X:F4} vs {draw2[4 * 6 + 2].X:F4}");
        }

        // 2. Covered edge pixel whose center (x=10.5) lies past the inverse horizon (x=10.375) must keep its coverage (~0.25), not vanish!
        using (var painter = new TestPainter(kind, 12, 2))
        {
            // x = 10.375 * u / (1 + u), y = v / (1 + u), 0 <= u <= 82, 0 <= v <= 166 -> right edge at x = 10.25.
            var m = new Matrix4x4F64(
                10.375, 0, 0, 1,
                0, 1, 0, 0,
                0, 0, 1, 0,
                0, 0, 0, 1);
            var pixels = painter.Draw(r =>
            {
                using (r.Plane(m))
                {
                    r.FillRect(new RectF64(0, 0, 82, 166), Colors.Red);
                }
            });
            var edgePixel = pixels[10]; // row 0, col 10 -> [10, 10.25] covered
            Assert.IsGreaterThan(0.2f, edgePixel.W, $"Horizon edge pixel must not be discarded ({kind}): {edgePixel}");
            Assert.IsGreaterThan(0.2f, edgePixel.X, $"Horizon edge pixel must carry plane color ({kind}): {edgePixel}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneInSeamlessLayer_PartialFrameMatchesFullFrame(PainterKind kind)
    {
        const int width = 96, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var distantPlane = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(220) * Matrix4x4F64.CreateTranslation(76, 32, 0);

        var rec = new PictureRecorder();
        using (rec.Layer(new LayerOptions { IsSeamless = true }))
        {
            rec.FillRect(new RectF64(8, 8, 24.4, 56), Colors.Crimson);
            using (rec.Plane(distantPlane))
            {
                rec.FillRect(new RectF64(-10, -10, 10, 10), Colors.Gold);
            }
            rec.FillRect(new RectF64(24.4, 8, 44, 56), Colors.Crimson);
        }
        var pic = rec.Finish();

        var full = DrawPicture(painter, pic, new RenderOptions { Background = Colors.White });
        var partRect = new Rect32(16, 16, 36, 48);
        var part = DrawPicture(painter, pic, new RenderOptions { Background = Colors.White, Area = partRect });

        for (var y = partRect.Top; y < partRect.Bottom; y++)
        {
            for (var x = partRect.Left; x < partRect.Right; x++)
            {
                Assert.AreEqual(full[y * width + x], part[y * width + x], $"Seamless layer partial frame mismatch ({kind}) at ({x},{y})");
            }
        }
    }

    [TestMethod]
    public void GpuOverlappingRecordings_ListShrink_AndSharedLayerLimits()
    {
        // 1. Overlapping recordings: record frame A (with plane as both PictureImage and direct draw), submit frame B with different color, then submit A.
        using (var targetA = new GpuTarget(64, 64, hasDepth: true))
        using (var targetB = new GpuTarget(64, 64, hasDepth: true))
        using (var rented = RendererPool.Rent(out var renderer))
        using (var cmdA = GpuTarget.Device.CreateCommandBuffer())
        using (var cmdB = GpuTarget.Device.CreateCommandBuffer())
        {
            var m = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);

            var redRec = new PictureRecorder();
            using (redRec.Plane(m)) redRec.FillRect(new RectF64(-24, -24, 24, 24), Colors.Red);
            var redPic = redRec.Finish();
            var redImg = new PictureImage(redPic, new RectF64(0, 0, 64, 64), new Size32(64, 64));

            var frameARec = new PictureRecorder();
            frameARec.DrawImage(redImg, new RectF64(0, 0, 16, 16));
            frameARec.Draw(redPic);

            var frameBRec = new PictureRecorder();
            using (frameBRec.Plane(m)) frameBRec.FillRect(new RectF64(-24, -24, 24, 24), Colors.Blue);

            targetA.Record(cmdA, c => renderer.Render(c, targetA.Framebuffer, frameARec, new RenderOptions { Background = Colors.Black }));
            targetB.Record(cmdB, c => renderer.Render(c, targetB.Framebuffer, frameBRec, new RenderOptions { Background = Colors.Black }));

            // Submit B first, then A: A must still show Red, never overwritten by B!
            targetB.Submit<Vector4>(cmdB);
            var pixelsA = targetA.Submit<Vector4>(cmdA);
            var centerA = pixelsA[32 * 64 + 32];
            Assert.IsGreaterThan(0.9f, centerA.X, $"Frame A plane was overwritten by Frame B: {centerA}");
            Assert.IsLessThan(0.05f, centerA.Z);
        }

        // 2. ListUse.EndFrame replacing _frame after a large scene must NOT drop prepared planes on the shrinking frame.
        using (var painter = new TestPainter(PainterKind.Gpu, 64, 64))
        {
            var largeRec = new PictureRecorder();
            for (var i = 0; i < 4000; i++)
            {
                largeRec.FillRect(new RectF64(i % 60, (i / 60) % 60, (i % 60) + 1, ((i / 60) % 60) + 1), Colors.Gray);
            }
            DrawPicture(painter, largeRec.Finish(), new RenderOptions { Background = Colors.Black });

            var m = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);
            var smallRec = new PictureRecorder();
            using (smallRec.Plane(m)) smallRec.FillRect(new RectF64(-20, -20, 20, 20), Colors.LimeGreen);
            var smallPic = smallRec.Finish();

            // Draw enough small frames to trigger ListUse shrinking.
            for (var f = 0; f < 40; f++)
            {
                var px = DrawPicture(painter, smallPic, new RenderOptions { Background = Colors.Black });
                Assert.IsGreaterThan(0.5f, px[32 * 64 + 32].Y, $"Plane dropped on frame {f} after ListUse shrink.");
            }
        }

        // 3. Too many nested layers around a plane report the Nesting limit (never silently omitted). The ones that only move the plane have no pixels and do not count.
        using (var painter = new TestPainter(PainterKind.Gpu, 64, 64))
        {
            foreach (var hasPixels in (bool[])[true, false])
            {
                var deepRec = new PictureRecorder();
                var scopes = new RecordingScope[65];
                for (var i = 0; i < 65; i++)
                {
                    scopes[i] = deepRec.Layer(new LayerOptions { IsCutOnce = hasPixels }, Matrix3x2F64.CreateTranslation(0.01, 0));
                }
                var m = Matrix4x4F64.CreateRotationY(0.3) * Matrix4x4F64.CreatePerspective(200) * Matrix4x4F64.CreateTranslation(32, 32, 0);
                using (deepRec.Plane(m)) deepRec.FillRect(new RectF64(-10, -10, 10, 10), Colors.Red);
                for (var i = 64; i >= 0; i--) scopes[i].Dispose();

                var pixels = DrawPicture(painter, deepRec.Finish(), default);
                Assert.AreEqual(hasPixels ? RenderLimitKinds.Nesting : RenderLimitKinds.None, painter.Result.OmittedBy & RenderLimitKinds.Nesting,
                    $"With pixels: {hasPixels}, got OmittedBy={painter.Result.OmittedBy}");
                Assert.AreEqual(hasPixels ? 0 : 1, pixels[32 * 64 + 32].X, 0.01f, $"With pixels: {hasPixels}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CrossingW_BackHidden_AndTallVisibleSlice_RenderCorrectly(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);

        // 1. Card crossing w = 0 behind viewer clips cleanly without artifacts.
        var crossingW = Matrix4x4F64.CreateTranslation(-40, -32, 0)
            * Matrix4x4F64.CreateRotationY(-1.2)
            * Matrix4x4F64.CreateTranslation(0, 0, 20)
            * Matrix4x4F64.CreatePerspective(30, new(32, 32))
            * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var crossingPixels = painter.Draw(r =>
        {
            using (r.Plane(crossingW))
            {
                r.FillRect(new RectF64(0, 0, 80, 64), Colors.OrangeRed);
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsTrue(crossingPixels.Any(p => p.W > 0.5f));

        // 2. Backface culling hides flipped card when IsBackHidden = true, shows it when false (both perspective and flat).
        var flippedPersp = Matrix4x4F64.CreateRotationY(Math.PI - 0.15) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var hidden = painter.Draw(r =>
        {
            using (r.Plane(flippedPersp, new PlaneOptions { IsBackHidden = true }))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.LimeGreen);
            }
        });
        Assert.IsTrue(hidden.All(p => p == Vector4.Zero));

        var shown = painter.Draw(r =>
        {
            using (r.Plane(flippedPersp, new PlaneOptions { IsBackHidden = false }))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.LimeGreen);
            }
        });
        Assert.IsGreaterThan(0.9f, shown[32 * width + 32].W);

        // 3. 10,000-unit tall plane renders only the visible slice with full quality (not reduced by ImageSize).
        var tallTransform = Matrix4x4F64.CreateTranslation(-20, -5000, 0)
            * Matrix4x4F64.CreateRotationX(0.3)
            * Matrix4x4F64.CreatePerspective(200)
            * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var tallPixels = painter.Draw(r =>
        {
            using (r.Plane(tallTransform, new PlaneOptions { Scale = 2 }))
            {
                r.FillRect(new RectF64(0, 0, 40, 10_000), Colors.Teal);
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsTrue(painter.Result.HasFullQuality);
        Assert.IsGreaterThan(0.9f, tallPixels[32 * width + 32].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PartialFrames_RepeatedFrames_AndTrim_ProduceIdenticalPixels(PainterKind kind)
    {
        const int width = 80, height = 80;
        using var painter = new TestPainter(kind, width, height);

        var m = Matrix4x4F64.CreateRotation(0.25, 0.95, 0, 0.85)
            * Matrix4x4F64.CreateTranslation(0, 0, -60)
            * Matrix4x4F64.CreatePerspective(180)
            * Matrix4x4F64.CreateTranslation(40, 40, 0);

        var recorder = new PictureRecorder();
        using (recorder.Plane(m))
        {
            for (var y = -40; y < 40; y += 8)
            {
                for (var x = -40; x < 40; x += 8)
                {
                    var color = ((x + y) / 8 & 1) == 0 ? Colors.DarkSlateBlue : Colors.Goldenrod;
                    recorder.FillRect(new RectF64(x, y, x + 8, y + 8), color);
                }
            }
        }
        var picture = recorder.Finish();

        var full1 = DrawPicture(painter, picture, new RenderOptions { Background = Colors.White });
        var full2 = DrawPicture(painter, picture, new RenderOptions { Background = Colors.White });
        AssertPixelsExact(full1, full2, "Repeated frame");

        painter.Renderer?.Trim();
        var afterTrim = DrawPicture(painter, picture, new RenderOptions { Background = Colors.White });
        AssertPixelsExact(full1, afterTrim, "After Trim");

        Rect32[] quadrants =
        [
            new(0, 0, 40, 40),
            new(40, 0, 80, 40),
            new(0, 40, 40, 80),
            new(40, 40, 80, 80),
        ];
        foreach (var q in quadrants)
        {
            var part = DrawPicture(painter, picture, new RenderOptions { Background = Colors.White, Area = q });
            for (var y = q.Top; y < q.Bottom; y++)
            {
                for (var x = q.Left; x < q.Right; x++)
                {
                    var idx = y * width + x;
                    Assert.AreEqual(full1[idx], part[idx], $"Partial frame mismatch ({kind}) at ({x},{y}) in {q}");
                }
            }
        }
    }

    [TestMethod]
    public void RandomPlanes_ClipsLayersBlursAndPartialFrames_MatchFullFrameAndGpuVsCpu()
    {
        const int width = 80, height = 64;
        const float gpuBlurPartialTolerance = 0.004f; // Blurred layers shift their intermediate pass origin in partial frames, introducing small filter rounding differences.
        const float gpuVsCpuTolerance = 0.035f;
        const int maxMode0DiffPixels = 96; // Near the w = 0 horizon (mode 0), at most ~2% of 80x64 pixels on extreme grazing edges may differ beyond gpuVsCpuTolerance.

        using var gpu = new TestPainter(PainterKind.GpuWithDepth, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var random = new RandomNumbers(181);
        var rec = new PictureRecorder();

        for (var i = 0; i < 150; i++)
        {
            rec.Clear();
            var mode = i % 6;
            var rx = random.Next(-1.2, 1.2);
            var ry = random.Next(-1.2, 1.2);
            var rz = random.Next(-1.0, 1.0);
            var dist = random.Next(80, 500);
            var tx = random.Next(-10, width + 10);
            var ty = random.Next(-10, height + 10);

            Matrix4x4F64 m = mode switch
            {
                // Crossing w = 0
                0 => Matrix4x4F64.CreateTranslation(-20, -20, 0)
                    * Matrix4x4F64.CreateRotationY(random.Next(-1.3, -0.8))
                    * Matrix4x4F64.CreateTranslation(0, 0, random.Next(10, 30))
                    * Matrix4x4F64.CreatePerspective(random.Next(25, 45))
                    * Matrix4x4F64.CreateTranslation(width * 0.5, height * 0.5, 0),
                // Flipped back-facing
                1 => Matrix4x4F64.CreateRotationY(Math.PI + random.Next(-0.4, 0.4))
                    * Matrix4x4F64.CreatePerspective(dist)
                    * Matrix4x4F64.CreateTranslation(tx, ty, 0),
                // Tiny / far away
                2 => Matrix4x4F64.CreateScale(random.Next(0.05, 0.3), random.Next(0.05, 0.3), 1)
                    * Matrix4x4F64.CreateRotationX(rx)
                    * Matrix4x4F64.CreatePerspective(dist)
                    * Matrix4x4F64.CreateTranslation(tx, ty, 0),
                // Non-perspective flat (sharp layer or scaled page)
                3 => Matrix4x4F64.CreateRotationZ(rz) * Matrix4x4F64.CreateTranslation(tx, ty, random.Next(-50, 50)),
                // Ordinary tilted perspective
                _ => Matrix4x4F64.CreateRotationX(rx)
                    * Matrix4x4F64.CreateRotationY(ry)
                    * Matrix4x4F64.CreatePerspective(dist)
                    * Matrix4x4F64.CreateTranslation(tx, ty, 0),
            };

            var options = new PlaneOptions
            {
                IsBackHidden = random.NextInt(3) == 0,
                Scale = random.NextInt(3) == 0 ? random.Next(0.25, 2.5) : null,
            };
            var hasClip = random.NextInt(2) == 0;
            var layerKind = random.NextInt(4); // 0: none, 1: opacity, 2: blur, 3: multiply
            var clipRect = new RectF64(random.Next(0, 30), random.Next(0, 20), random.Next(40, width), random.Next(35, height));
            var rect = new RectF64(random.Next(-35, -5), random.Next(-30, -5), random.Next(5, 35), random.Next(5, 30));

            using (hasClip ? rec.Clip(new RoundedRectF64(clipRect, random.Next(0, 10))) : default)
            using (layerKind switch
            {
                1 => rec.Layer(0.7),
                2 => rec.Layer(new LayerOptions { Blur = random.Next(1, 8) }),
                3 => rec.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }),
                _ => default,
            })
            using (rec.Plane(m, options))
            {
                rec.FillRect(rect, Colors.Crimson);
                var inner = new RectF64(rect.Left + rect.Width * 0.25, rect.Top + rect.Height * 0.25, rect.Right - rect.Width * 0.25, rect.Bottom - rect.Height * 0.25);
                if (!inner.IsEmpty)
                {
                    rec.FillRect(inner, Colors.Gold.WithAlpha(0.75));
                }
            }

            var pic = rec.Finish();
            var bg = new RenderOptions { Background = Colors.White };
            var part = Rect32.FromSize(random.NextInt(width - 24), random.NextInt(height - 20), 1 + random.NextInt(24), 1 + random.NextInt(20));

            var gpuFull = DrawPicture(gpu, pic, bg);
            var gpuPart = DrawPicture(gpu, pic, bg with { Area = part });
            AssertNoMissedPlanes(gpu);

            var cpuFull = DrawPicture(cpu, pic, bg);
            var cpuPart = DrawPicture(cpu, pic, bg with { Area = part });

            for (var y = part.Top; y < part.Bottom; y++)
            {
                for (var x = part.Left; x < part.Right; x++)
                {
                    var idx = y * width + x;
                    Assert.AreEqual(cpuFull[idx], cpuPart[idx], $"Case {i}: CPU partial mismatch at ({x},{y})");
                    if (layerKind == 2)
                    {
                        // Blurred layers round slightly differently when the intermediate blur target origin moves for a partial area.
                        Assert.IsLessThanOrEqualTo(gpuBlurPartialTolerance, Vector4.Distance(gpuFull[idx], gpuPart[idx]),
                            $"Case {i}: GPU blurred partial mismatch at ({x},{y}): full={gpuFull[idx]}, part={gpuPart[idx]}");
                    }
                    else
                    {
                        Assert.AreEqual(gpuFull[idx], gpuPart[idx],
                            $"Case {i} (mode={mode}, layer={layerKind}): GPU partial mismatch at ({x},{y})");
                    }
                }
            }

            // Skip GPU-vs-CPU comparison on heavy blurs where halving scales differ slightly.
            if (layerKind != 2)
            {
                if (mode == 0)
                {
                    var diffPixels = CountDifferingPixels(gpuFull, cpuFull, gpuVsCpuTolerance);
                    Assert.IsLessThanOrEqualTo(maxMode0DiffPixels, diffPixels,
                        $"Case {i} (mode=0, layer={layerKind}): GPU vs CPU had {diffPixels} pixels differing by > {gpuVsCpuTolerance} (limit {maxMode0DiffPixels})");
                }
                else
                {
                    AssertPixelsNear(gpuFull, cpuFull, gpuVsCpuTolerance, $"Case {i} (mode={mode}, layer={layerKind}): GPU vs CPU");
                }
            }
        }
    }

    [TestMethod]
    public void TurningCard_AllocatesNothingInSteadyState()
    {
        var bmp = new WritableBitmap(new Size32(128, 128), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var recorder = new PictureRecorder();
        var perspective = Matrix4x4F64.CreatePerspective(300);
        var center = Matrix4x4F64.CreateTranslation(64, 64, 0);
        var card = new RectF64(-40, -30, 40, 30);

        var allocated = AllocatedBytes.Count(
            () =>
            {
                for (var i = 0; i < 12; i++) DrawTurned(0.1 + i * 0.1);
            },
            () =>
            {
                for (var i = 0; i < 10; i++) DrawTurned(0.2 + i * 0.1);
            });
        Assert.AreEqual(0L, allocated, "CPU BitmapRenderer allocated while turning a plane in steady state.");

        void DrawTurned(double angle)
        {
            recorder.Clear();
            var m = Matrix4x4F64.CreateRotationY(angle) * perspective * center;
            using (recorder.Plane(m, new PlaneOptions { Scale = 1.5 }))
            {
                recorder.FillRect(card, Colors.SteelBlue);
            }
            renderer.Render(bmp, recorder, new RenderOptions { Background = Colors.White });
        }
    }

    [TestMethod]
    public void TurningCard_GpuAllocatesNothingInSteadyState()
    {
        using var target = new GpuTarget(128, 128, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        var recorder = new PictureRecorder();
        var perspective = Matrix4x4F64.CreatePerspective(300);
        var center = Matrix4x4F64.CreateTranslation(64, 64, 0);
        var card = new RectF64(-40, -30, 40, 30);

        var allocated = AllocatedBytes.Count(
            () =>
            {
                for (var i = 0; i < 40; i++) DrawTurned(0.05 + i * 0.03);
            },
            () =>
            {
                for (var i = 0; i < 10; i++) DrawTurned(0.06 + i * 0.03);
            });
        Assert.AreEqual(0L, allocated, "GPU VulkanRenderer allocated while turning a plane in steady state.");

        void DrawTurned(double angle)
        {
            recorder.Clear();
            var m = Matrix4x4F64.CreateRotationY(angle) * perspective * center;
            using (recorder.Plane(m, new PlaneOptions { Scale = 1.5 }))
            {
                recorder.FillRect(card, Colors.SteelBlue);
            }
            commands.Begin(CommandBufferBeginFlags.OneTime);
            renderer.Render(commands, target.Framebuffer, recorder, new RenderOptions { Background = Colors.White });
            commands.End();
            GpuTarget.Device.Submit(commands);
            GpuTarget.Device.WaitForIdle();
            commands.Reset();
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TextInPlane_DisablesLcdSubpixels(PainterKind kind)
    {
        const int width = 96, height = 48;
        using var painter = new TestPainter(kind, width, height);
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Hello", 18);
        var m = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(48, 24, 0);

        Action<PictureRecorder> draw = r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-40, -20, 40, 20), Colors.White);
                r.DrawGlyphs(run, Colors.Black, Matrix3x2F64.CreateTranslation(-28, 6));
            }
        };

        var gray = painter.Draw(draw, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None });
        var lcd = painter.Draw(draw, new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.Rgb });
        AssertPixelsExact(gray, lcd, "LCD text must be off inside a plane");
    }

    [TestMethod]
    public void MinifiedPlane_UsesMipmapsAndGpuMatchesCpu()
    {
        const int width = 64, height = 64;
        var m = Matrix4x4F64.CreateTranslation(-64, -64, 0)
            * Matrix4x4F64.CreateRotationX(1.0)
            * Matrix4x4F64.CreateTranslation(0, 0, -240)
            * Matrix4x4F64.CreatePerspective(120)
            * Matrix4x4F64.CreateTranslation(32, 32, 0);

        Action<PictureRecorder> draw = r =>
        {
            using (r.Plane(m, new PlaneOptions { Scale = 2.0 }))
            {
                for (var y = 0; y < 128; y += 4)
                {
                    for (var x = 0; x < 128; x += 4)
                    {
                        r.FillRect(new RectF64(x, y, x + 4, y + 4), ((x + y) / 4 & 1) == 0 ? Colors.Black : Colors.White);
                    }
                }
            }
        };

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var gpuPixels = gpu.Draw(draw, new RenderOptions { Background = Colors.Gray });
        var cpuPixels = cpu.Draw(draw, new RenderOptions { Background = Colors.Gray });
        AssertNoMissedPlanes(gpu);
        AssertPixelsNear(gpuPixels, cpuPixels, 0.015f, "Minified mipmapped plane GPU vs CPU");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ContinuesTarget_AndPictureImageWithPlane(PainterKind kind)
    {
        const int width = 80, height = 80;
        using var painter = new TestPainter(kind, width, height);
        var m = Matrix4x4F64.CreateRotationY(0.45) * Matrix4x4F64.CreatePerspective(220) * Matrix4x4F64.CreateTranslation(40, 40, 0);

        // 1. ContinuesTarget preserves ground pixels under a translucent plane.
        var ground = Colors.LimeGreen.ToLinear();
        var planeAlone = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.Blue.WithAlpha(0.5));
            }
        });
        var continued = painter.Draw(
            CreateRecorder(r =>
            {
                using (r.Plane(m))
                {
                    r.FillRect(new RectF64(-20, -20, 20, 20), Colors.Blue.WithAlpha(0.5));
                }
            }),
            new RenderOptions { ContinuesTarget = true },
            ground: ground);
        var expectedContinued = new Vector4[width * height];
        for (var i = 0; i < planeAlone.Length; i++)
        {
            var s = planeAlone[i];
            expectedContinued[i] = new Vector4(s.X + ground.X * (1f - s.W), s.Y + ground.Y * (1f - s.W), s.Z + ground.Z * (1f - s.W), 1f);
        }
        AssertPixelsNear(expectedContinued, continued, 0.006f, $"ContinuesTarget over ground ({kind})");

        // 2. PictureImage inside a Plane, and Plane inside a PictureImage.
        var innerRecorder = new PictureRecorder();
        innerRecorder.FillRect(new RectF64(0, 0, 32, 32), Colors.MediumSeaGreen);
        var picImage = new PictureImage(innerRecorder.Finish(), new RectF64(0, 0, 32, 32), new Size32(32, 32));

        var imgInPlane = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.DrawImage(picImage, new RectF64(-20, -20, 20, 20));
            }
        });
        var directInPlane = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.MediumSeaGreen);
            }
        });
        AssertPixelsNear(directInPlane, imgInPlane, 0.005f, $"PictureImage inside plane ({kind})");

        var planeRecorder = new PictureRecorder();
        using (planeRecorder.Plane(m))
        {
            planeRecorder.FillRect(new RectF64(-20, -20, 20, 20), Colors.Gold);
        }
        var planePic = planeRecorder.Finish();
        var planeAsPicImage = new PictureImage(planePic, new RectF64(0, 0, width, height), new Size32(width, height));
        var planeInPicImage = painter.Draw(r => r.DrawImage(planeAsPicImage, new RectF64(0, 0, width, height)));
        var directPlane = DrawPicture(painter, planePic, default);
        AssertPixelsNear(directPlane, planeInPicImage, 0.005f, $"Plane inside PictureImage ({kind})");
        AssertNoMissedPlanes(painter);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void DashedPathInPlane_AndPlaneInRotatedFilterGraphWithRegion(PainterKind kind)
    {
        const int width = 96, height = 96;
        using var painter = new TestPainter(kind, width, height);

        // 1. Dashed stroke inside a plane whose visible slice is far from origin (400..496), shifted by whole pixels with Scale = 1.
        // Because GetDashView uses the plane page's view rather than the target, this must match direct drawing bit-for-bit.
        var shifted = Matrix4x4F64.CreateTranslation(-400, -400, 0);
        var dashedPath = new PathBuilder().MoveTo(new(380, 448)).LineTo(new(520, 448)).Build();
        var dashedStroke = new Stroke(6) { Dashes = [10, 8] };
        var renderOptions = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        var directDashed = painter.Draw(r =>
        {
            r.FillRect(new RectF64(380, 380, 520, 520), Colors.White);
            r.Stroke(dashedPath, dashedStroke, Colors.Red);
        }, renderOptions with { Transform = Matrix3x2F64.CreateTranslation(-400, -400) });

        var planeDashed = painter.Draw(r =>
        {
            using (r.Plane(shifted, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(new RectF64(380, 380, 520, 520), Colors.White);
                r.Stroke(dashedPath, dashedStroke, Colors.Red);
            }
        }, renderOptions);
        Assert.IsTrue(painter.Result.IsComplete);
        AssertNoMissedPlanes(painter);
        AssertPixelsExact(directDashed, planeDashed, $"Dashed path far from origin in Scale=1 plane ({kind})");

        var redCount = 0;
        var whiteCount = 0;
        for (var x = 8; x < 88; x++)
        {
            var p = planeDashed[48 * width + x];
            if (p.X > 0.9f && p.Y < 0.1f) redCount++;
            else if (p.X > 0.9f && p.Y > 0.9f) whiteCount++;
        }
        Assert.IsGreaterThan(20, redCount, $"Dashed path inside plane must render dashes ({kind}).");
        Assert.IsGreaterThan(20, whiteCount, $"Dashed path inside plane must leave gaps ({kind}).");

        // 2. Non-perspective plane inside a rotated layer with a FilterGraph containing a Region.
        // Without Scale it stays a sharp layer (canTurn = true); with Scale = 1 it becomes a page (canTurn = false).
        // Both must agree across all interior pixels of the source, offset+region copy, and outside-region areas.
        var filter = new MergeFilter(
            LayerFilter.Source,
            new OffsetFilter(new(10, 8)) { Region = new(-26, -26, 26, 26) });
        var layerTransform = Matrix3x2F64.CreateRotation(0.35) * Matrix3x2F64.CreateTranslation(48, 48);

        Vector4[] DrawFiltered(PlaneOptions planeOptions) => painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Filter = filter }, layerTransform))
            using (r.Plane(Matrix4x4F64.Identity, planeOptions))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.RoyalBlue);
                r.FillRect(new RectF64(-8, -8, 8, 8), Colors.Gold);
            }
        }, renderOptions);

        var sharpFiltered = DrawFiltered(default);
        var pagedFiltered = DrawFiltered(new PlaneOptions { Scale = 1.0 });
        Assert.IsTrue(painter.Result.IsComplete);
        AssertNoMissedPlanes(painter);

        Assert.IsTrue(layerTransform.TryInvert(out var invLayer));
        double[] xEdges = [-26, -20, -10, -8, 2, 8, 18, 20, 26];
        double[] yEdges = [-26, -20, -12, -8, 0, 8, 16, 20, 26];
        var interiorChecked = 0;
        var insideOffsetOnlyChecked = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var local = invLayer.Transform(new PointF64(x + 0.5, y + 0.5));
                if (IsNearAny(local.X, xEdges, 2.0) || IsNearAny(local.Y, yEdges, 2.0))
                {
                    continue;
                }
                interiorChecked++;
                if (local.X > 20 && local.X < 26 && local.Y > -12 && local.Y < 26)
                {
                    insideOffsetOnlyChecked++;
                }
                var idx = y * width + x;
                Assert.IsLessThanOrEqualTo(0.005f, Vector4.Distance(sharpFiltered[idx], pagedFiltered[idx]),
                    $"Turned filter with Region interior mismatch ({kind}) at ({x},{y}) local=({local.X:F2},{local.Y:F2}): sharp={sharpFiltered[idx]}, paged={pagedFiltered[idx]}");
            }
        }
        Assert.IsGreaterThan(3000, interiorChecked, "Must verify interior pixels across all areas.");
        Assert.IsGreaterThan(20, insideOffsetOnlyChecked, "Must verify interior pixels inside the offset+Region area.");

        // 3. Also verify a perspective plane inside the same rotated FilterGraph + Region renders with zero missed planes
        // and matches between full and partial frames.
        var persp = Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(240);
        var perspRec = new PictureRecorder();
        using (perspRec.Layer(new LayerOptions { Filter = filter }, layerTransform))
        using (perspRec.Plane(persp))
        {
            perspRec.FillRect(new RectF64(-20, -20, 20, 20), Colors.RoyalBlue);
            perspRec.FillRect(new RectF64(-8, -8, 8, 8), Colors.Gold);
        }
        var perspPic = perspRec.Finish();
        var perspFull = DrawPicture(painter, perspPic, renderOptions);
        var perspArea = new Rect32(24, 24, 72, 72);
        var perspPart = DrawPicture(painter, perspPic, renderOptions with { Area = perspArea });
        Assert.IsTrue(painter.Result.IsComplete);
        AssertNoMissedPlanes(painter);
        for (var y = perspArea.Top; y < perspArea.Bottom; y++)
        {
            for (var x = perspArea.Left; x < perspArea.Right; x++)
            {
                var idx = y * width + x;
                Assert.AreEqual(perspFull[idx], perspPart[idx], $"Turned filter perspective plane partial mismatch ({kind}) at ({x},{y})");
            }
        }

        static bool IsNearAny(double value, double[] edges, double margin)
        {
            for (var i = 0; i < edges.Length; i++)
            {
                if (Math.Abs(value - edges[i]) < margin)
                {
                    return true;
                }
            }
            return false;
        }
    }

    [TestMethod]
    public void RecedingFloorWithLargeMipPadding_GpuMatchesCpu()
    {
        // A receding floor with k >= 5 and non-power-of-two content dimensions exercises doubling edge padding on GPU.
        const int width = 128, height = 96;
        var floorTransform = Matrix4x4F64.CreateTranslation(0, 0, 0)
            * Matrix4x4F64.CreateRotationX(1.38)
            * Matrix4x4F64.CreateTranslation(0, 24, -180)
            * Matrix4x4F64.CreatePerspective(160)
            * Matrix4x4F64.CreateTranslation(width * 0.5, height * 0.5, 0);
        var floorBounds = new RectF64(-150, -3000, 150, 100);

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryPlanPage(
            floorBounds, default, floorTransform, 1.0,
            new RectF64(0, 0, width, height), PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels,
            verts, out _, out var plan));
        Assert.IsGreaterThanOrEqualTo(5, plan.MaxLevel, $"Expected receding floor with MaxLevel >= 5, got {plan.MaxLevel}");
        Assert.IsTrue(plan.ContentWidth < plan.PageWidth || plan.ContentHeight < plan.PageHeight,
            $"Expected padded mip page, got content={plan.ContentWidth}x{plan.ContentHeight}, page={plan.PageWidth}x{plan.PageHeight}");

        Action<PictureRecorder> draw = r =>
        {
            using (r.Plane(floorTransform, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(floorBounds, Colors.SlateGray);
                for (var y = -3000; y < 100; y += 64)
                {
                    r.FillRect(new RectF64(-150, y, 150, y + 32), Colors.SteelBlue);
                }
                // Bright right and bottom borders so any wrong padding repeat shows up immediately at high mip levels.
                r.FillRect(new RectF64(130, -3000, 150, 100), Colors.OrangeRed);
                r.FillRect(new RectF64(-150, 80, 150, 100), Colors.LimeGreen);
            }
        };

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var bg = new RenderOptions { Background = Colors.MidnightBlue };
        var gpuPixels = gpu.Draw(draw, bg);
        var cpuPixels = cpu.Draw(draw, bg);
        AssertNoMissedPlanes(gpu);
        AssertPixelsNear(gpuPixels, cpuPixels, 0.025f, "Receding floor (k >= 5) GPU vs CPU");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AreaSkippedDirectPlane_DoesNotSuppressFilteredCopyInPartialFrame(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var bg = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        var cardRec = new PictureRecorder();
        using (cardRec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            cardRec.FillRect(new RectF64(8, 8, 24, 24), Colors.Red);
        }
        var cardPic = cardRec.Finish();

        var dualRec = new PictureRecorder();
        dualRec.Draw(cardPic);
        using (dualRec.Layer(new LayerOptions { Filter = new OffsetFilter(new(40, 0)) }))
        {
            dualRec.Draw(cardPic);
        }
        var dualPic = dualRec.Finish();

        var fullDual = DrawPicture(painter, dualPic, bg);
        var partArea = new Rect32(50, 10, 60, 20);
        var partDual = DrawPicture(painter, dualPic, bg with { Area = partArea });
        AssertNoMissedPlanes(painter);
        for (var y = partArea.Top; y < partArea.Bottom; y++)
        {
            for (var x = partArea.Left; x < partArea.Right; x++)
            {
                var p = partDual[y * width + x];
                Assert.IsGreaterThan(0.95f, p.X, $"Filtered copy must remain visible in partial frame ({kind}) at ({x},{y}): {p}");
                Assert.IsLessThan(0.05f, p.Y);
                Assert.AreEqual(fullDual[y * width + x], p, $"Partial vs full mismatch ({kind}) at ({x},{y})");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ShearedRegionFilterInsideOuterBlur_DoesNotDropPlane(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var bg = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        var sheared = new Matrix3x2F64(1, 0, 1, 1, 21, 0);
        var regionFilter = new OffsetFilter(new(0, 0)) { Region = new(-20, -20, 40, 40) };
        var shearPixels = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Blur = 12 }))
            using (r.Layer(new LayerOptions { Filter = regionFilter }, sheared))
            using (r.Plane(Matrix4x4F64.CreateRotationY(0.3) * Matrix4x4F64.CreatePerspective(220)))
            {
                r.FillRect(new RectF64(0, 10, 20, 30), Colors.Crimson);
            }
        }, bg);
        AssertNoMissedPlanes(painter);
        Assert.IsTrue(shearPixels.Any(p => p.X - p.Y > 0.2f), $"Plane inside sheared region filter + outer blur must render ({kind}).");
    }

    /// <summary>A step that needs an upright picture, or the pixels in their order, gets one also without a region. The planes in it stay where they are without the step.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneInAStepWithARectangle_StaysAtItsPlace(PainterKind kind)
    {
        const int width = 96, height = 96, room = 4;
        using var painter = new TestPainter(kind, width, height);
        var options = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };
        var center = Matrix3x2F64.CreateTranslation(48, 48);
        foreach (var matrix in (Matrix3x2F64[])[center, Matrix3x2F64.CreateRotation(0.5) * center, new Matrix3x2F64(1, 0.2, 0.6, 1, 48, 48), Matrix3x2F64.CreateScale(-1, 1) * center, Matrix3x2F64.CreateRotation(Math.PI / 2) * center])
        {
            var expected = Draw(matrix, null);
            foreach (var filter in (LayerFilter[])[new MorphologyFilter(new(1, 1)), new ConvolutionFilter(3, 3, 0, 0, 0, 0, 1, 0, 0, 0, 0)])
            {
                var pixels = Draw(matrix, filter);
                AssertNoMissedPlanes(painter);
                var count = 0;
                for (var y = room; y < height - room; y++)
                {
                    for (var x = room; x < width - room; x++)
                    {
                        // Beside an edge, the steps have other colors.
                        var color = expected[y * width + x];
                        if (Math.Abs(color.X - color.Y) > 0.1f && HasOneColor(expected, x, y))
                        {
                            Assert.IsLessThan(0.005f, Vector4.Distance(color, pixels[y * width + x]), $"{x}, {y} of {filter} with {matrix}");
                            count++;
                        }
                    }
                }
                Assert.IsGreaterThan(500, count, $"{filter} with {matrix}");
            }
        }

        Vector4[] Draw(Matrix3x2F64 matrix, LayerFilter? filter) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter }, matrix);
            using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(220));
            recorder.FillRect(new(-28, -24, 4, 26), Colors.Red);
            recorder.FillRect(new(4, -24, 30, 26), Colors.Lime);
        }, options);

        static bool HasOneColor(Vector4[] pixels, int x, int y)
        {
            for (var i = -room; i <= room; i++)
            {
                for (var j = -room; j <= room; j++)
                {
                    if (Vector4.Distance(pixels[y * width + x], pixels[(y + i) * width + x + j]) > 0.001f)
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void NestedCrossingHorizonChild_DoesNotCollapseParentResolution(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var bg = new RenderOptions { Background = Colors.White, SubpixelOrder = SubpixelOrder.None };

        var childHorizon = new Matrix4x4F64(1, 0, 0, 1.0 / 32.0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
        var nestedHorizonPixels = painter.Draw(r =>
        {
            using (r.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
            {
                r.FillRect(new RectF64(16, 16, 48, 48), Colors.Red);
                using (r.Plane(childHorizon))
                {
                    r.FillRect(new RectF64(-64, 0, -8, 32), Colors.Blue);
                }
            }
        }, bg);
        AssertNoMissedPlanes(painter);
        var centerRed = nestedHorizonPixels[32 * width + 32];
        Assert.IsGreaterThan(0.95f, centerRed.X, $"Parent plane red square must stay full resolution ({kind}): {centerRed}");
        Assert.IsLessThan(0.05f, centerRed.Y);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void IsBackHidden_IgnoresReflectedTransformWithAndWithoutScale(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);

        var reflected = new RenderOptions { Background = Colors.White, Transform = Matrix3x2F64.CreateScale(-1, 1) * Matrix3x2F64.CreateTranslation(width, 0) };
        var flatShown = painter.Draw(r =>
        {
            using (r.Plane(Matrix4x4F64.Identity, new PlaneOptions { IsBackHidden = true }))
            {
                r.FillRect(new RectF64(10, 10, 50, 50), Colors.Red);
            }
        }, reflected);
        var scaledShown = painter.Draw(r =>
        {
            using (r.Plane(Matrix4x4F64.Identity, new PlaneOptions { IsBackHidden = true, Scale = 1.0 }))
            {
                r.FillRect(new RectF64(10, 10, 50, 50), Colors.Red);
            }
        }, reflected);
        AssertPixelsExact(flatShown, scaledShown, $"Front-facing IsBackHidden under reflected Transform must match for Scale=null vs Scale=1 ({kind})");
        Assert.IsGreaterThan(0.99f, flatShown[32 * width + 32].X, $"Front-facing IsBackHidden plane must stay visible under reflected Transform ({kind})");
        Assert.IsLessThan(0.01f, flatShown[32 * width + 32].Y, $"Front-facing IsBackHidden plane must stay red under reflected Transform ({kind})");

        var back = Matrix4x4F64.CreateTranslation(-30, -30, 0) * Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateTranslation(30, 30, 0);
        var flatHidden = painter.Draw(r =>
        {
            using (r.Plane(back, new PlaneOptions { IsBackHidden = true }))
            {
                r.FillRect(new RectF64(10, 10, 50, 50), Colors.Red);
            }
        }, reflected);
        var scaledHidden = painter.Draw(r =>
        {
            using (r.Plane(back, new PlaneOptions { IsBackHidden = true, Scale = 1.0 }))
            {
                r.FillRect(new RectF64(10, 10, 50, 50), Colors.Red);
            }
        }, reflected);
        AssertPixelsExact(flatHidden, scaledHidden, $"Back-facing IsBackHidden under reflected Transform must match for Scale=null vs Scale=1 ({kind})");
        Assert.IsGreaterThan(0.99f, flatHidden[32 * width + 32].Y, $"Back-facing IsBackHidden plane must stay hidden under reflected Transform ({kind})");
    }

    [TestMethod]
    public void AutoScalePlaneInRegionFilter_MatchesBetweenGpuAndCpu()
    {
        const int width = 64, height = 64;
        var persp = new Matrix4x4F64(1, 0, 0, -1.0 / 64.0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
        var filter = new OffsetFilter(new(1, 0)) { Region = new(1, 0, 17, 16) };
        Action<PictureRecorder> draw = r =>
        {
            using (r.Layer(new LayerOptions { Filter = filter }))
            using (r.Plane(persp))
            {
                for (var y = 0; y < 8; y++)
                {
                    r.FillRect(new RectF64(0, y, 32, y + 1), (y & 1) == 0 ? Colors.Red : Colors.White);
                }
            }
        };
        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var bg = new RenderOptions { Background = Colors.Black };
        var g = gpu.Draw(draw, bg);
        var c = cpu.Draw(draw, bg);
        AssertNoMissedPlanes(gpu);
        AssertPixelsNear(g, c, 0.025f, "Auto-scale plane in OffsetFilter+Region GPU vs CPU");
    }

    [TestMethod]
    public void HdrColorInPlanePage_DoesNotClipOnNormalizedCpuTarget()
    {
        var rec = new PictureRecorder();
        using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            rec.FillRect(new RectF64(0, 0, 16, 16), Color.FromLinear(2f, 0f, 0f, 1f));
            rec.FillRect(new RectF64(0, 0, 16, 16), Color.FromLinear(0f, 0f, 0f, 0.5f));
        }
        var pic = rec.Finish();
        var bmp = new WritableBitmap(new Size32(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(bmp, pic, new RenderOptions { Background = Colors.Black });
        using var reader = bmp.LockRead();
        var row = reader.GetRow(8);
        // Linear 2.0 * 0.5 = 1.0 -> sRGB byte 255 (if clipped early to 1.0 * 0.5 = 0.5 -> sRGB byte ~188).
        Assert.IsGreaterThanOrEqualTo((byte)250, row[8 * 4], $"CPU plane page must not clip HDR colors early; got R={row[8 * 4]}");
    }

    [TestMethod]
    public void PictureImageWithPlane_MatchesAloneAndBesideNeighbor()
    {
        const int width = 64, height = 32;
        var persp = new Matrix4x4F64(1, 0, 0, -1.0 / 64.0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
        var planePicRec = new PictureRecorder();
        using (planePicRec.Plane(persp))
        {
            for (var y = 0; y < 8; y++)
            {
                planePicRec.FillRect(new RectF64(0, y, 32, y + 1), (y & 1) == 0 ? Colors.Crimson : Colors.White);
            }
        }
        var planeImg = new PictureImage(planePicRec.Finish(), new RectF64(0, 0, 16, 16), new Size32(16, 16));
        var neighborRec = new PictureRecorder();
        neighborRec.FillRect(new RectF64(0, 0, 48, 16), Colors.Teal);
        var neighborImg = new PictureImage(neighborRec.Finish(), new RectF64(0, 0, 48, 16), new Size32(48, 16));

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        var alone = gpu.Draw(r => r.DrawImage(planeImg, new RectF64(0, 0, 16, 16)), new RenderOptions { Background = Colors.Black });
        gpu.Renderer!.Trim();
        var packed = gpu.Draw(r =>
        {
            r.DrawImage(planeImg, new RectF64(0, 0, 16, 16));
            r.DrawImage(neighborImg, new RectF64(16, 0, 64, 16));
        }, new RenderOptions { Background = Colors.Black });
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                Assert.AreEqual(alone[y * width + x], packed[y * width + x], $"PictureImage with plane changed when drawn beside neighbor at ({x},{y})");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SkippedParentPlane_PreservesNestedBudgetForLaterPlanes(PainterKind kind)
    {
        const int width = 256, height = 256;
        var rec = new PictureRecorder();
        using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            rec.FillRect(new RectF64(0, 0, 128, 128), Colors.Gray);
            using (rec.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 32.0 }))
            {
                rec.FillRect(new RectF64(0, 0, 128, 128), Colors.Blue);
            }
        }
        for (var p = 0; p < 3; p++)
        {
            using (rec.Plane(Matrix4x4F64.CreateTranslation(128, 0, 0), new PlaneOptions { Scale = 32.0 }))
            {
                rec.FillRect(new RectF64(0, 0, 128, 128), p == 2 ? Colors.LimeGreen : Colors.Red);
            }
        }
        var pic = rec.Finish();
        using var painter = new TestPainter(kind, width, height);
        var bg = new RenderOptions { Background = Colors.Black };
        var full = DrawPicture(painter, pic, bg);
        var fullOmitted = painter.Result.OmittedBy;
        var rightArea = new Rect32(128, 0, 256, 256);
        var part = DrawPicture(painter, pic, bg with { Area = rightArea });
        var partOmitted = painter.Result.OmittedBy;

        Assert.AreEqual(fullOmitted, partOmitted, $"Budget omission changed between full and partial frame ({kind})");
        for (var y = 0; y < height; y++)
        {
            for (var x = 128; x < width; x++)
            {
                Assert.AreEqual(full[y * width + x], part[y * width + x], $"Budget-dependent right pixel mismatch ({kind}) at ({x},{y})");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void OpenLayer_InsidePlaneAndAroundPlane_RespectsBackdropBoundaries(PainterKind kind)
    {
        const int width = 64, height = 64;
        using var painter = new TestPainter(kind, width, height);
        var persp = Matrix4x4F64.CreateRotationY(0.25) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);

        // 1. An open layer inside a plane (both perspective and flat) must NEVER see the red background below the plane.
        var swapRedGreen = new ColorMatrix([0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0]);
        foreach (var transform in new[] { persp, Matrix4x4F64.CreateTranslation(32, 32, 0) })
        {
            var pixels = painter.Draw(r =>
            {
                r.FillRect(new RectF64(0, 0, width, height), Colors.Red);
                using (r.Plane(transform))
                using (r.Layer(new LayerOptions { IsOpenToBackdrops = true }))
                {
                    r.DrawBackdrop(new RectF64(-16, -16, 16, 16), new Backdrop { ColorMatrix = swapRedGreen });
                }
            });
            AssertNoMissedPlanes(painter);
            // If the backdrop saw red below the plane, swapRedGreen(red) would produce green (G=1). Because the plane is closed,
            // it sees transparent (alpha=0) so the background stays pure red!
            var center = pixels[32 * width + 32];
            Assert.IsGreaterThan(0.95f, center.X, $"Open layer inside plane leaked background ({kind}): {center}");
            Assert.IsLessThan(0.05f, center.Y, $"Open layer inside plane must not see background below plane ({kind}): {center}");
            Assert.IsLessThan(0.05f, center.Z, $"Open layer inside plane must not see background below plane ({kind}): {center}");
        }

        // 2. A plane inside an open layer: a backdrop after the plane in the same open layer sees BOTH the outer green background and the red plane.
        var inOpen = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.Lime);
            using (r.Layer(new LayerOptions { IsOpenToBackdrops = true }))
            {
                using (r.Plane(persp))
                {
                    r.FillRect(new RectF64(-14, -14, 14, 14), Colors.Red);
                }
                r.DrawBackdrop(new RectF64(12, 12, 52, 52), new Backdrop { Blur = 6 });
            }
        });
        AssertNoMissedPlanes(painter);
        // Near the blurred edge of the red plane over the lime background, the backdrop mixes both green (from outside the open layer) and red (from the plane).
        var edge = inOpen[32 * width + 18];
        Assert.IsGreaterThan(0.15f, edge.X, $"Backdrop in open layer must see the red plane ({kind}): {edge}");
        Assert.IsGreaterThan(0.15f, edge.Y, $"Backdrop in open layer must see the lime background below the open layer ({kind}): {edge}");
    }

    [TestMethod]
    public void DisplayP3Output_WithPlane_PreservesWideGamutInLinearPageAndMatchesBetweenRenderers()
    {
        const int width = 64, height = 64;
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var p3Green = Color.FromDisplayP3(0, 1, 0);
        var persp = Matrix4x4F64.CreateRotationY(0.25) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(32, 32, 0);

        var rec = new PictureRecorder();
        using (rec.Plane(persp))
        {
            rec.FillRect(new RectF64(-24, -24, 0, 24), p3Red);
            rec.FillRect(new RectF64(0, -24, 24, 24), p3Green);
        }
        var pic = rec.Finish();

        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        };

        // GPU Display P3 8-bit sRGB output.
        using var target = new GpuTarget(width, height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var gpuRenderer);
        var gpuBytes = target.Draw<ColorRgba8>(c => gpuRenderer.Render(c, target.Framebuffer, pic, options));
        Assert.AreEqual(0, gpuRenderer.MissedPlanes);

        // CPU Display P3 8-bit sRGB output.
        var cpuBmp = new WritableBitmap(new Size32(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(cpuBmp, pic, options);
        using var reader = cpuBmp.LockRead();

        // Wide-gamut P3 primaries must survive the linear plane page without clipping to sRGB: pure P3 red -> (255, 0, 0), P3 green -> (0, 255, 0).
        var leftGpu = gpuBytes[32 * width + 22];
        var rightGpu = gpuBytes[32 * width + 42];
        var row32 = reader.GetRow(32);
        Assert.IsGreaterThanOrEqualTo((byte)253, leftGpu.R, $"GPU Display P3 red clipped in plane page: {leftGpu}");
        Assert.IsLessThanOrEqualTo((byte)2, leftGpu.G, $"GPU Display P3 red leaked green: {leftGpu}");
        Assert.IsGreaterThanOrEqualTo((byte)253, rightGpu.G, $"GPU Display P3 green clipped in plane page: {rightGpu}");
        Assert.IsLessThanOrEqualTo((byte)2, rightGpu.R, $"GPU Display P3 green leaked red: {rightGpu}");

        Assert.IsGreaterThanOrEqualTo((byte)253, row32[22 * 4], $"CPU Display P3 red clipped in plane page: R={row32[22 * 4]}");
        Assert.IsLessThanOrEqualTo((byte)2, row32[22 * 4 + 1], $"CPU Display P3 red leaked green: G={row32[22 * 4 + 1]}");
        Assert.IsGreaterThanOrEqualTo((byte)253, row32[42 * 4 + 1], $"CPU Display P3 green clipped in plane page: G={row32[42 * 4 + 1]}");
        Assert.IsLessThanOrEqualTo((byte)2, row32[42 * 4], $"CPU Display P3 green leaked red: R={row32[42 * 4]}");
    }

    [TestMethod]
    public void PlaneWithImageLargerThanTextureLimit_MatchesCpu()
    {
        const int width = 96, height = 96;
        const int imgSize = 512;
        var bytes = new byte[imgSize * imgSize * 4];
        for (var y = 0; y < imgSize; y++)
        {
            for (var x = 0; x < imgSize; x++)
            {
                var i = (y * imgSize + x) * 4;
                bytes[i] = x < imgSize / 2 ? (byte)230 : (byte)40;
                bytes[i + 1] = y < imgSize / 2 ? (byte)210 : (byte)60;
                bytes[i + 2] = ((x / 64 + y / 64) & 1) == 0 ? (byte)200 : (byte)30;
                bytes[i + 3] = 255;
            }
        }
        var largeBitmap = new Bitmap(new Size32(imgSize, imgSize), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, bytes);
        var persp = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreateRotationX(-0.2) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(48, 48, 0);

        var rec = new PictureRecorder();
        using (rec.Plane(persp))
        {
            rec.DrawImage(largeBitmap, new RectF64(-36, -36, 36, 36));
        }
        var pic = rec.Finish();
        var options = new RenderOptions { Background = Colors.White };

        // Limit GPU textures to 128x128 so the 512x512 bitmap is 4x larger than the texture limit.
        using var target = new GpuTarget(width, height, hasDepth: true);
        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: 128);
        var gpuResult = default(RenderResult);
        var gpuPixels = target.Draw<Vector4>(c => gpuResult = gpuRenderer.Render(c, target.Framebuffer, pic, options));
        Assert.IsTrue(gpuResult.IsComplete, $"Large image in plane omitted: {gpuResult.OmittedBy}");
        Assert.AreEqual(0, gpuRenderer.MissedPlanes);

        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var cpuPixels = DrawPicture(cpu, pic, options);
        AssertPixelsNear(gpuPixels, cpuPixels, 0.03f, "Large image (> maxImageSize) inside perspective plane GPU vs CPU");
    }

    private static int CountDifferingPixels(Vector4[] expected, Vector4[] actual, float tolerance)
    {
        Assert.AreEqual(expected.Length, actual.Length);
        var count = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            var diff = Vector4.Abs(expected[i] - actual[i]);
            if (MathF.Max(MathF.Max(diff.X, diff.Y), MathF.Max(diff.Z, diff.W)) > tolerance)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>A page of a filter also has pixels that nobody sees, such as the corners of a turned one. A plane there has no page, and that is no fault.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void PlanesBesideWhatIsVisible_AreNotMissed(PainterKind kind)
    {
        const int width = 128, height = 96;
        using var gpu = new TestPainter(kind, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);
        var recorder = new PictureRecorder();
        for (var x = -200; x <= 200; x += 20)
        {
            for (var y = -200; y <= 200; y += 20)
            {
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotationY(0.4) * Matrix4x4F64.CreatePerspective(200) * Matrix4x4F64.CreateTranslation(x + y / 100.0, y + x / 100.0, 0));
                recorder.FillRect(new(-7, -7, 7, 7), Colors.Red);
            }
        }
        var picture = recorder.Finish();
        var region = new RectF64(-200, -200, 200, 200);
        LayerFilter?[] filters = [null, new CropFilter(region), new BlurFilter(3), new BlurFilter(30) { Region = region }, new OffsetFilter(new(9, 4)) { Region = region }, new PictureFilter(picture) { Region = region }];
        for (var i = 0; i < filters.Length * 6; i++)
        {
            var (filter, angle) = (filters[i / 6], (i % 3) switch { 0 => 0, 1 => 0.3, _ => Math.PI / 4 });
            recorder.Clear();
            using (recorder.Layer(new LayerOptions { Filter = filter }))
            {
                if (i % 6 < 3)
                {
                    recorder.Draw(picture);
                }
                else
                {
                    using var clip = recorder.Clip(new RectF64(-30, -20, 25.5, 30.25), Matrix3x2F64.CreateRotation(-angle));
                    recorder.Draw(picture);
                }
            }
            var options = new RenderOptions { Transform = Matrix3x2F64.CreateRotation(angle) * Matrix3x2F64.CreateTranslation(64, 48) };
            var (expected, actual) = (cpu.Draw(recorder, options), gpu.Draw(recorder, options));
            Assert.AreEqual(0, gpu.Renderer!.MissedPlanes, $"{filter}, {angle}");
            AssertPixelsNear(expected, actual, 0.01f, $"{filter}, {angle}");
        }
    }

    private static void AssertNoMissedPlanes(TestPainter painter)
    {
        if (painter.Renderer is { } gpu)
        {
            Assert.AreEqual(0, gpu.MissedPlanes, "Prepared plane lookup missed a visible plane.");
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
    public void TurningCardWithThinShapes_20Angles_MatchesPlaneReferenceAccuracy(PainterKind kind)
    {
        const int w = 128, h = 128;
        var cardRect = new RectF64(-40, -30, 40, 30);
        using var painter = new TestPainter(kind, w, h);
        var opts = new RenderOptions { Background = Colors.White };

        double sumMean = 0, maxErr = 0;
        for (var a = 0; a < 20; a++)
        {
            var angleY = 0.05 + a * 0.048; // 0.05 .. 0.962 rad
            var angleX = -0.15 + (a % 5) * 0.075;
            var m = Matrix4x4F64.CreateRotationY(angleY)
                * Matrix4x4F64.CreateRotationX(angleX)
                * Matrix4x4F64.CreatePerspective(280)
                * Matrix4x4F64.CreateTranslation(64, 64, 0);

            var pixels = painter.Draw(rec =>
            {
                using (rec.Plane(m))
                {
                    rec.FillRect(cardRect, Color.FromSrgb(235, 240, 248));
                    for (var gx = -30; gx <= 30; gx += 15)
                    {
                        rec.FillRect(new RectF64(gx - 0.75, -26, gx + 0.75, 26), Colors.MidnightBlue);
                    }
                    for (var gy = -16; gy <= 16; gy += 16)
                    {
                        rec.FillRect(new RectF64(-36, gy - 0.75, 36, gy + 0.75), Colors.Crimson);
                    }
                }
            }, opts);
            AssertNoMissedPlanes(painter);

            var reference = PlaneReference.Render(
                new Rect32(0, 0, w, h),
                [new ReferencePlane(cardRect, m)],
                (_, u, v) =>
                {
                    if (u >= -36 && u <= 36)
                    {
                        for (var gy = -16; gy <= 16; gy += 16)
                        {
                            if (Math.Abs(v - gy) <= 0.75) return Colors.Crimson;
                        }
                    }
                    if (v >= -26 && v <= 26)
                    {
                        for (var gx = -30; gx <= 30; gx += 15)
                        {
                            if (Math.Abs(u - gx) <= 0.75) return Colors.MidnightBlue;
                        }
                    }
                    return Color.FromSrgb(235, 240, 248);
                },
                Colors.White);

            double sum = 0;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var err = Vector4D.GetError(reference[y, x], pixels[y * w + x]);
                    sum += err;
                    if (err > maxErr) maxErr = err;
                }
            }
            sumMean += sum / (w * h);
        }

        var mean = sumMean / 20.0;
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"ThinShapes20Angles ({kind}): mean={mean:F6}, max={maxErr:F5}"));
        Assert.IsLessThanOrEqualTo(0.006, mean, $"{kind}: mean error regressed: {mean:F6}");
        Assert.IsLessThanOrEqualTo(0.35, maxErr, $"{kind}: max error regressed: {maxErr:F5}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TurningCardWithText_InsideOneScaleStep_CreatesNoNewGlyphTiles(PainterKind kind)
    {
        const int w = 256, h = 256;
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Calm Turning Text 12345", 16);
        var cardRect = new RectF64(-80, -40, 80, 40);
        var opts = new RenderOptions { Background = Colors.White };

        Picture MakeFrame(double angleY)
        {
            var m = Matrix4x4F64.CreateRotationY(angleY)
                * Matrix4x4F64.CreatePerspective(500)
                * Matrix4x4F64.CreateTranslation(128, 128, 0);
            var rec = new PictureRecorder();
            using (rec.Plane(m))
            {
                rec.FillRect(cardRect, Color.FromSrgb(235, 240, 248));
                rec.DrawGlyphs(run, Colors.Black, Matrix3x2F64.CreateTranslation(-70, 6));
            }
            return rec.Finish();
        }

        // Small angles 0.25..0.32 rad stay well inside one 2^(1/4) step.
        double[] angles = [0.25, 0.26, 0.27, 0.28, 0.29, 0.30, 0.31, 0.32];
        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(w, h, hasDepth: true);
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            _ = target.Draw(cmd => renderer.Render(cmd, target.Framebuffer, MakeFrame(angles[0]), opts));
            var glyphSlotsAfterFirst = renderer.AtlasTaken - renderer.AtlasCount;
            Assert.IsGreaterThan(0, glyphSlotsAfterFirst, "First frame must populate glyph atlas.");

            for (var i = 1; i < angles.Length; i++)
            {
                _ = target.Draw(cmd => renderer.Render(cmd, target.Framebuffer, MakeFrame(angles[i]), opts));
                Assert.AreEqual(glyphSlotsAfterFirst, renderer.AtlasTaken - renderer.AtlasCount,
                    $"GPU created new glyph atlas tiles at angle {angles[i]} inside the same scale step.");
            }
        }
        else
        {
            var view = new Rect32(0, 0, w, h);
            var frameOpts = CellFrameOptions.Create(Matrix3x2F64.Identity, view, BlendSpace.Linear, isClipped: true, ditheredBits: 8, default);
            var buf = new byte[w * h * 4];
            var targetSpan = new BitmapSpan(view.Size, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, buf, w * 4);
            var shared = new CellShared(CellLimits.Default);
            var renderer = new CellRenderer(CellLimits.Default, shared);

            shared.BeginPicture();
            renderer.Draw(MakeFrame(angles[0]).Content, frameOpts, view, new(targetSpan, view, BlendSpace.Linear, null));
            var glyphBytesAfterFirst = renderer.Frame.Inner!.Frame.Glyphs.Size;
            Assert.IsGreaterThan(0L, glyphBytesAfterFirst, "First frame must populate CPU glyph cache.");

            for (var i = 1; i < angles.Length; i++)
            {
                shared.BeginPicture();
                renderer.Draw(MakeFrame(angles[i]).Content, frameOpts, view, new(targetSpan, view, BlendSpace.Linear, null));
                Assert.AreEqual(glyphBytesAfterFirst, renderer.Frame.Inner!.Frame.Glyphs.Size,
                    $"CPU created new glyph tiles at angle {angles[i]} inside the same scale step.");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TurningCardAcrossMultipleScaleSteps_AllocatesNothingInSteadyState(PainterKind kind)
    {
        const int w = 256, h = 256;
        var run = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Step Zero Alloc", 16);
        var cardRect = new RectF64(-90, -50, 90, 50);
        var opts = new RenderOptions { Background = Colors.White };

        // Angles from 0.05 to 1.05 rad span at least 3 distinct 2^(1/4) scale steps.
        var pictures = new Picture[16];
        var distinctSteps = new HashSet<double>();
        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        for (var i = 0; i < pictures.Length; i++)
        {
            var angleY = 0.05 + i * (1.0 / (pictures.Length - 1));
            var m = Matrix4x4F64.CreateRotationY(angleY)
                * Matrix4x4F64.CreatePerspective(220)
                * Matrix4x4F64.CreateTranslation(128, 128, 0);
            Assert.IsTrue(PlaneMath.TryPlanPage(cardRect, default, m, default, new RectF64(0, 0, w, h), PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, verts, out _, out var plan));
            distinctSteps.Add(plan.ScaleX);

            var rec = new PictureRecorder();
            using (rec.Plane(m))
            {
                rec.FillRect(cardRect, Color.FromSrgb(235, 240, 248));
                rec.DrawGlyphs(run, Colors.Black, Matrix3x2F64.CreateTranslation(-75, 6));
            }
            pictures[i] = rec.Finish();
        }
        Assert.IsGreaterThanOrEqualTo(3, distinctSteps.Count, "Test must span at least 3 scale steps.");

        if (kind == PainterKind.Gpu)
        {
            using var target = new GpuTarget(w, h, hasDepth: true);
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            using var cmd = GpuTarget.Device.CreateCommandBuffer();

            void RunRound()
            {
                for (var i = 0; i < pictures.Length; i++)
                {
                    cmd.Begin(CommandBufferBeginFlags.OneTime);
                    renderer.Render(cmd, target.Framebuffer, pictures[i], opts);
                    cmd.End();
                    GpuTarget.Device.Submit(cmd);
                    GpuTarget.Device.WaitForIdle();
                    cmd.Reset();
                }
            }

            // Warm up past TileCache.MaxAge (120 frames) so temporary plane-polygon tile lists reach their steady-state high-water mark and compact once.
            for (var r = 0; r < 9; r++)
            {
                RunRound();
            }

            var bytes = AllocatedBytes.Count(fillPools: RunRound, action: RunRound);
            Assert.AreEqual(0L, bytes, $"GPU allocated {bytes} B across a steady-state round spanning {distinctSteps.Count} scale steps.");
        }
        else
        {
            var buf = GC.AllocateArray<byte>(w * h * 4, pinned: true);
            var renderer = new BitmapRenderer { MaxThreads = 1 };

            void RunRound()
            {
                var span = new BitmapSpan(new(w, h), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, buf, w * 4);
                for (var i = 0; i < pictures.Length; i++)
                {
                    renderer.Render(span, pictures[i], opts);
                }
            }

            RunRound();
            RunRound();

            var bytes = AllocatedBytes.Count(fillPools: RunRound, action: RunRound);
            Assert.AreEqual(0L, bytes, $"CPU allocated {bytes} B across a steady-state round spanning {distinctSteps.Count} scale steps.");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneInHalvedFilterGraph_MatchesUnreducedReferenceBlockAverages(PainterKind kind)
    {
        const int width = 256, height = 192;
        using var painter = new TestPainter(kind, width, height);
        using var refCpu = new TestPainter(PainterKind.Cpu, width, height);

        foreach (var scale in (double?[])[null, 1.0])
        {
            foreach (var inSpace in (bool[])[false, true])
            {
                var reference = AverageBlocks(refCpu.Draw(Record(512, scale, inSpace)), width, height, 16);
                foreach (var far in (double[])[2048, 4096, 8192])
                {
                    var pixels = painter.Draw(Record(far, scale, inSpace));
                    var blocks = AverageBlocks(pixels, width, height, 16);
                    var (worst, mean) = (0.0, 0.0);
                    for (var y = 3; y < 9; y++)
                    {
                        for (var x = 4; x < 12; x++)
                        {
                            var error = Math.Abs(blocks[y * 16 + x] - reference[y * 16 + x]);
                            worst = Math.Max(worst, error);
                            mean += error / 48.0;
                        }
                    }

                    // Halving a 1.5-px grating by 1..3 levels introduces ~0.015..0.030 block rounding error even on flat planes,
                    // whereas missing plane mip levels aliases to 0.056..0.200 mean and 0.34..0.56 worst.
                    Assert.IsLessThanOrEqualTo(0.045, mean, $"Halved filter mean block error ({kind}, scale={scale}, inSpace={inSpace}, far={far}): {mean:0.0000}");
                    Assert.IsLessThanOrEqualTo(0.085, worst, $"Halved filter worst block error ({kind}, scale={scale}, inSpace={inSpace}, far={far}): {worst:0.0000}");
                }
            }
        }

        static Action<PictureRecorder> Record(double far, double? scale, bool inSpace) => r =>
        {
            using (r.Layer(new LayerOptions { Filter = new MergeFilter(new OffsetFilter(new(far, far)), LayerFilter.Source) }))
            {
                r.FillRect(new(-far, -far, width, height), Colors.White);
                if (inSpace)
                {
                    using (r.Space())
                    {
                        DrawBarsPlane(r, scale);
                        // Second non-overlapping flat plane so Space exercises its full multi-child path.
                        r.FillRect(new(0, 0, 8, 8), Colors.White);
                    }
                }
                else
                {
                    DrawBarsPlane(r, scale);
                }
            }
        };

        static void DrawBarsPlane(PictureRecorder r, double? scale)
        {
            var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(600) * Matrix4x4F64.CreateTranslation(128, 96, 0);
            using (r.Plane(m, new PlaneOptions { Scale = scale }))
            {
                for (var i = 0; i < 40; i++)
                {
                    r.FillRect(new(-100 + i * 5, -80, -100 + i * 5 + 1.5, 80), Colors.Black);
                }
            }
        }

        static double[] AverageBlocks(Vector4[] pixels, int w, int h, int size)
        {
            var cols = w / size;
            var result = new double[cols * (h / size)];
            for (var i = 0; i < pixels.Length; i++)
            {
                result[i / w / size * cols + i % w / size] += pixels[i].X / (size * size);
            }
            return result;
        }
    }

    [TestMethod]
    public void PlaneAndSpaceInHalvingBlurFilter_GpuMatchesCpu()
    {
        const int width = 256, height = 192;
        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        using var cpu = new TestPainter(PainterKind.Cpu, width, height);

        foreach (var inSpace in (bool[])[false, true])
        {
            Action<PictureRecorder> draw = r =>
            {
                // Blur = 60 causes the blur pass to halve its content pass several times.
                using (r.Layer(new LayerOptions { Blur = 60 }))
                {
                    r.FillRect(new(0, 0, width, height), Colors.White);
                    var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(600) * Matrix4x4F64.CreateTranslation(128, 96, 0);
                    if (inSpace)
                    {
                        using (r.Space())
                        {
                            using (r.Plane(m))
                            {
                                for (var i = 0; i < 40; i++)
                                {
                                    r.FillRect(new(-100 + i * 5, -80, -100 + i * 5 + 1.5, 80), Colors.Black);
                                }
                            }
                            r.FillRect(new(0, 0, 8, 8), Colors.White);
                        }
                    }
                    else
                    {
                        using (r.Plane(m))
                        {
                            for (var i = 0; i < 40; i++)
                            {
                                r.FillRect(new(-100 + i * 5, -80, -100 + i * 5 + 1.5, 80), Colors.Black);
                            }
                        }
                    }
                }
            };

            var gpuPixels = gpu.Draw(draw);
            var cpuPixels = cpu.Draw(draw);
            var maxDiff = 0f;
            var meanDiff = 0.0;
            for (var y = 48; y < 144; y++)
            {
                for (var x = 64; x < 192; x++)
                {
                    var d = MathF.Abs(gpuPixels[y * width + x].X - cpuPixels[y * width + x].X);
                    maxDiff = MathF.Max(maxDiff, d);
                    meanDiff += d / (96.0 * 128.0);
                }
            }
            Assert.IsLessThanOrEqualTo(0.035f, maxDiff, $"Halving blur GPU vs CPU max diff (inSpace={inSpace}): {maxDiff:0.0000}");
            Assert.IsLessThanOrEqualTo(0.015, meanDiff, $"Halving blur GPU vs CPU mean diff (inSpace={inSpace}): {meanDiff:0.0000}");
        }
    }

    [TestMethod]
    public void SamePlaneDrawnDirectlyAndInHalvedFilter_GeneratesAllLevels()
    {
        const int width = 256, height = 192;
        var barsPic = new PictureRecorder();
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(600) * Matrix4x4F64.CreateTranslation(128, 96, 0);
        using (barsPic.Plane(m))
        {
            for (var i = 0; i < 40; i++)
            {
                barsPic.FillRect(new(-100 + i * 5, -80, -100 + i * 5 + 1.5, 80), Colors.Black);
            }
        }
        var pic = barsPic.Finish();

        // Draw pic directly first (needsAllLevels=false), then draw the exact same pic at the exact same transform
        // inside a halved MergeFilter (needsAllLevels=true) in the same frame, verifying GPU upgrades to all levels.
        Action<PictureRecorder> drawDirectThenHalved = r =>
        {
            r.FillRect(new(0, 0, width, height), Colors.White);
            r.Draw(pic);
            using (r.Layer(new LayerOptions { Filter = new MergeFilter(new OffsetFilter(new(4096, 4096)), LayerFilter.Source) }))
            {
                r.FillRect(new(-4096, -4096, width, height), Colors.White);
                r.Draw(pic);
            }
        };

        Action<PictureRecorder> drawHalvedAlone = r =>
        {
            r.FillRect(new(0, 0, width, height), Colors.White);
            using (r.Layer(new LayerOptions { Filter = new MergeFilter(new OffsetFilter(new(4096, 4096)), LayerFilter.Source) }))
            {
                r.FillRect(new(-4096, -4096, width, height), Colors.White);
                r.Draw(pic);
            }
        };

        using var gpu = new TestPainter(PainterKind.Gpu, width, height);
        var combinedPixels = gpu.Draw(drawDirectThenHalved);
        var halvedAlonePixels = gpu.Draw(drawHalvedAlone);
        // The halved MergeFilter covers the target with opaque White + pic, so drawing pic directly first
        // must upgrade the prepared plane to all mip levels and produce identical pixels to halved-alone.
        AssertPixelsNear(halvedAlonePixels, combinedPixels, 1e-5f, "Direct + halved filter same-picture must match halved-alone");
    }
}
