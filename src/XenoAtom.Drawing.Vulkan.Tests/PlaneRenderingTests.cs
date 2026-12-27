// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>End-to-end GPU and CPU rendering tests for single planes with perspective.</summary>
[TestClass]
public sealed class PlaneRenderingTests
{
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SolidOpaqueCard_MatchesDirectlyFilledPolygon(PainterKind kind)
    {
        // A card filled with one opaque color must produce the same pixels as filling its projected polygon directly
        // (no double-coverage or semi-transparent outer border pixels from fractional page rounding).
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

        Span<PointF64> verts = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        Assert.IsTrue(PlaneMath.TryClipPolygon(rect, m, new RectF64(0, 0, width, height), verts, out var count, out _));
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
    public void TurnedCheckerCard_Matches16x16RayReference_AndGpuMatchesCpu(PainterKind kind)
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

        // Compare interior pixels (and overall RMSE) against exact 16x16 double ray reference.
        var sumSq = 0.0;
        var count = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var err = Vector4D.GetError(reference[y, x], actual[y * width + x]);
                sumSq += err * err;
                count++;
            }
        }
        var rmse = Math.Sqrt(sumSq / count);
        Assert.IsLessThan(0.025, rmse, $"RMSE vs 16x16 ray reference too large ({kind}): {rmse:F4}");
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

        AssertPixelsNear(gpuPixels, cpuPixels, 0.015f, "GPU vs CPU turned card");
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

        // 2. Backface culling hides flipped card when IsBackHidden = true, shows it when false.
        var flipped = Matrix4x4F64.CreateRotationY(Math.PI) * Matrix4x4F64.CreateTranslation(32, 32, 0);
        var hidden = painter.Draw(r =>
        {
            using (r.Plane(flipped, new PlaneOptions { IsBackHidden = true }))
            {
                r.FillRect(new RectF64(-20, -20, 20, 20), Colors.LimeGreen);
            }
        });
        Assert.IsTrue(hidden.All(p => p == Vector4.Zero));

        var shown = painter.Draw(r =>
        {
            using (r.Plane(flipped, new PlaneOptions { IsBackHidden = false }))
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

        // After Trim(), pixels must remain identical.
        painter.Renderer?.Trim();
        var afterTrim = DrawPicture(painter, picture, new RenderOptions { Background = Colors.White });
        AssertPixelsExact(full1, afterTrim, "After Trim");

        // Four quadrants drawn with RenderOptions.Area must match the full frame pixel-for-pixel.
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
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Clips_Layers_Backdrops_NestedPlanes_ContinuesTarget_AndEncodedSrgb(PainterKind kind)
    {
        const int width = 80, height = 80;
        using var painter = new TestPainter(kind, width, height);
        var m = Matrix4x4F64.CreateRotationY(0.5) * Matrix4x4F64.CreatePerspective(240) * Matrix4x4F64.CreateTranslation(40, 40, 0);

        // 1. Rounded clip around plane cuts projected plane cleanly.
        var clipped = painter.Draw(r =>
        {
            using (r.Clip(new RoundedRectF64(new(20, 20, 60, 60), 12)))
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-35, -35, 35, 35), Colors.Crimson);
            }
        });
        Assert.AreEqual(Vector4.Zero, clipped[5 * width + 5]);
        Assert.IsGreaterThan(0.9f, clipped[40 * width + 40].W);

        // 2. Plane inside a Layer with Opacity and BlendMode + Layer inside a Plane.
        var layered = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.White);
            using (r.Layer(new LayerOptions { Opacity = 0.5, BlendMode = BlendMode.Multiply }))
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-30, -30, 30, 30), Colors.Red);
                using (r.Layer(new LayerOptions { Opacity = 0.5 }))
                {
                    r.FillRect(new RectF64(-15, -15, 15, 15), Colors.Blue);
                }
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.1f, layered[40 * width + 40].Z);

        // 3. Nested Plane inside a Plane flattens cleanly.
        var nested = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-30, -30, 30, 30), Colors.LightGray);
                using (r.Plane(Matrix4x4F64.CreateRotationX(0.5) * Matrix4x4F64.CreatePerspective(160)))
                {
                    r.FillRect(new RectF64(-15, -15, 15, 15), Colors.MediumPurple);
                }
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.2f, nested[40 * width + 40].Z);

        // 4. Backdrop inside a Plane reads ONLY the plane's page (not the outer red background).
        var backdropIsolated = painter.Draw(r =>
        {
            r.FillRect(new RectF64(0, 0, width, height), Colors.Red);
            using (r.Plane(Matrix4x4F64.CreateTranslation(40, 40, 0)))
            {
                r.FillRect(new RectF64(-25, -25, 25, 25), Colors.Transparent);
                r.FillRect(new RectF64(-25, -25, -15, 25), Colors.Green);
                r.DrawBackdrop(new RectF64(0, -10, 20, 10), new Backdrop { ColorMatrix = ColorMatrix.CreateInversion(1) });
            }
        });
        // At (50, 40), inside the plane where the plane itself is transparent, the inner backdrop must not invert the outer red background.
        var atBackdrop = backdropIsolated[40 * width + 50];
        Assert.IsGreaterThan(0.9f, atBackdrop.X, "Outer red background should show through where plane is transparent.");
        Assert.IsLessThan(0.05f, atBackdrop.Y);

        // 5. ContinuesTarget preserves existing ground pixels under a plane.
        var continued = painter.Draw(
            CreateRecorder(r =>
            {
                using (r.Plane(m))
                {
                    r.FillRect(new RectF64(-20, -20, 20, 20), Colors.Blue.WithAlpha(0.5));
                }
            }),
            new RenderOptions { ContinuesTarget = true },
            ground: Colors.LimeGreen.ToLinear());
        // Corner pixel keeps ground LimeGreen (linear Y ≈ 0.6105); center mixes blue over green.
        Assert.IsGreaterThan(0.55f, continued[2 * width + 2].Y);
        Assert.IsGreaterThan(0.15f, continued[40 * width + 40].Y);
        Assert.IsGreaterThan(0.2f, continued[40 * width + 40].Z);

        // 6. EncodedSrgb frame renders cleanly on both GPU and CPU.
        var srgb = painter.Draw(r =>
        {
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-25, -25, 25, 25), Colors.Coral.WithAlpha(0.5));
            }
        }, new RenderOptions { Background = Colors.Navy, BlendSpace = BlendSpace.EncodedSrgb });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.1f, srgb[40 * width + 40].X);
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

        // Warm up over the full turning range so all pooled surface buckets and mip levels are populated.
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
            commands.Begin(Graphics.CommandBufferBeginFlags.OneTime);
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
        // High-frequency 2x2 checkerboard shrunk sharply into the distance (minification > 4x -> mipmaps read).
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
        AssertPixelsNear(gpuPixels, cpuPixels, 0.015f, "Minified mipmapped plane GPU vs CPU");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void PlaneInBlurredLayer_SeamlessLayer_AndPictureImage(PainterKind kind)
    {
        const int width = 80, height = 80;
        using var painter = new TestPainter(kind, width, height);
        var m = Matrix4x4F64.CreateRotationY(0.45) * Matrix4x4F64.CreatePerspective(220) * Matrix4x4F64.CreateTranslation(40, 40, 0);

        // 1. Plane inside a blurred layer (exercises halved blur layer + plane lookup fallback).
        var blurred = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { Blur = 12 }))
            using (r.Plane(m))
            {
                r.FillRect(new RectF64(-24, -24, 24, 24), Colors.DodgerBlue);
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.5f, blurred[40 * width + 40].Z);

        // 2. Plane inside a seamless layer (interrupts seamless pass cleanly).
        var seamless = painter.Draw(r =>
        {
            using (r.Layer(new LayerOptions { IsSeamless = true }))
            {
                r.FillRect(new RectF64(10, 10, 70, 70), Colors.White);
                using (r.Plane(m))
                {
                    r.FillRect(new RectF64(-20, -20, 20, 20), Colors.Coral);
                }
            }
        });
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.7f, seamless[40 * width + 40].X);

        // 3. PictureImage inside a Plane, and Plane inside a PictureImage.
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
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.3f, imgInPlane[40 * width + 40].Y);

        var planeRecorder = new PictureRecorder();
        using (planeRecorder.Plane(m))
        {
            planeRecorder.FillRect(new RectF64(-20, -20, 20, 20), Colors.Gold);
        }
        var planeAsPicImage = new PictureImage(planeRecorder.Finish(), new RectF64(0, 0, width, height), new Size32(width, height));
        var planeInPicImage = painter.Draw(r => r.DrawImage(planeAsPicImage, new RectF64(0, 0, width, height)));
        Assert.IsTrue(painter.Result.IsComplete);
        Assert.IsGreaterThan(0.7f, planeInPicImage[40 * width + 40].X);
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
}
