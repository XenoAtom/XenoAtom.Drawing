using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What clips and the depth do to a picture.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class ClipRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly Color s_white = Color.FromLinear(1, 1, 1);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ASampleOnACircle_CountsInTheIntersection(PainterKind kind)
    {
        // The first sample of (18, 25) is the only one inside both circles. Its offset from
        // the first center is (5, 12). Multiplying by the rounded reciprocal of 13 can drop it.
        using var painter = new TestPainter(kind, Width, Height);
        Assert.IsGreaterThan(0f, Draw(0));
        Assert.AreEqual(0f, Draw(1.0 / 131072)); // Still near the boundary, but outside.

        float Draw(double shift)
        {
            var pixels = painter.Draw(recorder =>
            {
                var bounds = RectF64.FromSize(0.84375, 0.03125 - shift, 26, 26);
                using var clip = recorder.Clip(new RoundedRectF64(bounds, 13));
                recorder.FillEllipse(new(18.5, 12.5, 44.5, 38.5), Colors.Red);
            });
            return pixels[25 * Width + 18].W;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void RectThatCutsPixels_IsExact(PainterKind kind)
    {
        // The clip is part of the shape for the reference: a polygon that is cut at each of its sides.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 30; i++)
        {
            PointF64[] triangle = [Next(), Next(), Next()];
            var clip = RectF64.FromPoints(Next(), Next());
            clip = i % 3 == 0 ? clip.RoundOut() : clip; // Whole pixels can be in the middle of a tile
            var recorder = new PictureRecorder();
            using (recorder.Clip(clip))
            {
                recorder.Fill(new PathBuilder().AddPolygon(triangle).Build(), s_white);
            }
            Check(painter.Draw(recorder), Rasterize(Cut(triangle, clip)), 1 / 255.0, $"Path {i}");

            recorder.Clear();
            var rect = RectF64.FromPoints(Next(), Next());
            using (recorder.Clip(clip))
            {
                recorder.FillRect(rect, s_white);
            }
            var common = RectF64.Intersect(rect, clip);
            Check(painter.Draw(recorder), Rasterize([common.TopLeft, common.TopRight, common.BottomRight, common.BottomLeft]), 1 / 255.0, $"Rect {i}");
        }

        PointF64 Next() => new(random.Next(-20, Width + 20), random.Next(-20, Height + 20));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void RoundedClip_OfTheSameShape_ChangesNothing(PainterKind kind)
    {
        // Half a pixel that is cut by the same line stays a half, and does not become a quarter.
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(20.3, 15.6, 130.8, 101.1), 25);
        foreach (var matrix in new[] { Matrix3x2F64.Identity, Matrix3x2F64.CreateRotation(0.2, new(80, 60)) })
        {
            var recorder = new PictureRecorder();
            recorder.FillRoundedRect(shape, s_white, matrix);
            var expected = painter.Draw(recorder);

            recorder.Clear();
            using (recorder.Clip(shape, matrix))
            {
                recorder.FillRoundedRect(shape, s_white, matrix);
            }
            Compare(painter.Draw(recorder), expected, 0.14);

            // A path takes another way in the shader.
            var path = new PathBuilder().AddRoundedRect(shape).MoveTo(new(70, 50)).LineTo(new(70, 50)).Build();
            recorder.Clear();
            recorder.Fill(path, s_white, matrix);
            Assert.AreEqual(PictureCommandKind.Path, recorder.Content.Commands[0].Kind);
            expected = painter.Draw(recorder);
            recorder.Clear();
            using (recorder.Clip(shape, matrix))
            {
                recorder.Fill(path, s_white, matrix);
            }
            Compare(painter.Draw(recorder), expected, 0.14);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void RoundedClip_GivesItsShapeToARect(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(20.3, 15.6, 130.8, 101.1), 5, 20, 40, 0);
        var recorder = new PictureRecorder();
        recorder.FillRoundedRect(shape, s_white);
        var expected = painter.Draw(recorder);

        recorder.Clear();
        using (recorder.Clip(shape))
        {
            recorder.FillRect(new(0, 0, Width, Height), s_white);
        }
        Compare(painter.Draw(recorder), expected, 0.02);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void TwoClips_ThatCoverOppositeHalvesOfAPixel_HideIt(PainterKind kind, bool hasCoverage)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var matrix = new Matrix3x2F64(1, 1, -1, 1, 60, 60);
        using (recorder.Clip(new RectF64(-30, -30, 30, -0.01), matrix))
        {
            if (hasCoverage)
            {
                // The tile has more than 255 edges. The shader gets bytes instead.
                var path = new PathBuilder();
                for (var i = 0; i < 128; i++)
                {
                    path.AddRect(new(58.25, 55, 66.25, 64));
                }
                recorder.Fill(path.Build(), s_white);
            }
            else
            {
                recorder.FillRect(s_view, s_white);
            }
        }
        var inner = recorder.Finish();
        using (recorder.Clip(new RectF64(-30, 0.01, 30, 30), matrix))
        {
            recorder.Draw(inner);
        }
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(0, pixels.Max(pixel => pixel.W), 1e-5);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void LargeCorners_CanReachBeyondTheMiddle(PainterKind kind)
    {
        // Opposite corners that are both large have no formula together: the clip and the shape are a path.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(4);
        for (var i = 0; i < 40; i++)
        {
            var shape = new RoundedRectF64(new(10, 10, 110, 100), Next(), Next(), Next(), Next());
            var lines = new LineRecorder();
            PathFlattener.Flatten(new PathBuilder().AddRoundedRect(shape).Build(), Matrix3x2F64.Identity, 0.001, ref lines);
            var expected = lines.ToRasterizer().Rasterize(s_view, FillRule.NonZero);

            var recorder = new PictureRecorder();
            recorder.FillRoundedRect(shape, s_white);
            // A path can be that far from its curve, along a line through the pixel that is up to sqrt(2) long.
            var error = ShapeFormula.TryCreate(shape, Matrix3x2F64.Identity, out _) ? 0.02 : PathFlattener.DefaultTolerance * Math.Sqrt(2);
            Check(painter.Draw(recorder), expected, error, $"Shape {i}");

            recorder.Clear();
            using (recorder.Clip(shape))
            {
                recorder.FillRect(s_view, s_white);
            }
            Check(painter.Draw(recorder), expected, error, $"Clip {i}");
        }

        SizeF64 Next() => random.Next(0, 1) < 0.5 ? default : new(random.Next(15, 100), random.Next(15, 90));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ManyClipsInEachOther_HideWhatIsBeyondTheLimit(PainterKind kind)
    {
        // Each clip is so little smaller than the one around it that the corners of all of them count.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var (count, isVisible) in new[] { (FrameBuilder.MaxShapesPerClip, true), (FrameBuilder.MaxShapesPerClip + 1, false), (10_000, false) })
        {
            var recorder = new PictureRecorder();
            var scopes = new Stack<RecordingScope>();
            for (var i = 0; i < count; i++)
            {
                var inset = 10 + i * 0.001;
                scopes.Push(recorder.Clip(new RoundedRectF64(new(inset, inset, Width - inset, Height - inset), 30)));
            }
            recorder.FillRect(s_view, s_white);
            while (scopes.TryPop(out var scope))
            {
                scope.Dispose();
            }
            recorder.FillRect(new(0, 0, 5, 5), s_white);
            var pixels = painter.Draw(recorder);
            Assert.AreEqual(new RenderResult { OmittedBy = isVisible ? RenderLimitKinds.None : RenderLimitKinds.Nesting }, painter.Result);
            Assert.AreEqual(1, pixels[0].X);
            Assert.AreEqual(isVisible ? 1 : 0, pixels[60 * Width + 80].X, $"{count} clips");
            Assert.AreEqual(0, pixels[12 * Width + 12].X);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void FlatClip_HidesEverything(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(0, 0, 40, 40), new Matrix3x2F64(1, 1, 1, 1, 0, 0)))
        {
            recorder.FillRect(s_view, s_white);
        }
        var pixels = painter.Draw(recorder);
        Assert.AreEqual(0, pixels.Max(pixel => pixel.W));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Clips_ApplyInsideOfPictures(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new RectF64(10, 10, 50, 50)))
        {
            recorder.FillRect(new(0, 0, 100, 100), s_white);
        }
        var inner = recorder.Finish();
        using (recorder.Clip(new RectF64(30, 0, 90, 41)))
        {
            recorder.Draw(inner, Matrix3x2F64.CreateTranslation(5, 7));
        }
        var pixels = painter.Draw(recorder);
        Check(pixels, Rasterize([new(30, 17), new(55, 17), new(55, 41), new(30, 41)]), 0.0001, "Picture");
    }

    [TestMethod]
    [DataRow(PixelFormat.D32_Float_S8_UInt)]
    [DataRow(PixelFormat.R16_UNorm)]
    public void Depth_ChangesNothing(PixelFormat format)
    {
        // Everything at once: opaque and transparent, with clips, on top of each other.
        using var target = new GpuTarget(Width, Height);
        using var targetWithDepth = new GpuTarget(Width, Height, hasDepth: true, depthFormat: format);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedRendererWithDepth = RendererPool.Rent(out var rendererWithDepth);
        var random = new RandomNumbers(3);
        for (var i = 0; i < 20; i++)
        {
            var recorder = new PictureRecorder();
            for (var shape = 0; shape < 60; shape++)
            {
                var color = Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1), random.NextInt(3) == 0 ? 0.5f : 1);
                var rect = RectF64.FromPoints(Next(), Next());
                using var clip = random.NextInt(6) switch
                {
                    0 => recorder.Clip(RectF64.FromPoints(Next(), Next())),
                    1 => recorder.Clip(new RoundedRectF64(RectF64.FromPoints(Next(), Next()), random.Next(0, 40))),
                    2 => recorder.Clip(new PathBuilder().AddPolygon(Next(), Next(), Next()).Build()),
                    3 => recorder.ClipOut(new RoundedRectF64(RectF64.FromPoints(Next(), Next()), random.Next(0, 40))),
                    _ => default,
                };
                switch (random.NextInt(6))
                {
                    case 0:
                        recorder.FillRect(rect, color);
                        break;
                    case 1:
                        recorder.FillRect(rect.RoundOut(), color);
                        break;
                    case 2:
                        recorder.FillEllipse(rect, color);
                        break;
                    case 3:
                        recorder.StrokeRoundedRect(new(rect, 9), new Stroke(random.Next(1, 9)), color);
                        break;
                    case 4:
                        recorder.StrokeLine(Next(), Next(), new Stroke(random.Next(1, 9)), color);
                        break;
                    default:
                        recorder.Fill(new PathBuilder().AddPolygon(Next(), Next(), Next(), Next()).Build(), color);
                        break;
                }
            }
            var background = new RgbaFloat(0.2f, 0.4f, 0.6f, 1);
            var expected = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default), background);
            Compare(targetWithDepth.Draw(commands => rendererWithDepth.Render(commands, targetWithDepth.Framebuffer, recorder, default), background), expected, 0.0001);
        }

        PointF64 Next() => new(random.Next(-20, Width + 20), random.Next(-20, Height + 20));
    }

    [TestMethod]
    public void EdgeThatCoversAPart_ShowsWhatIsBelow()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0, 1, 0));
        recorder.FillRect(new(20, 20.6, 100, 90), Color.FromLinear(1, 0, 0));
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.AreEqual(0, Vector4.Distance(new(0, 1, 0, 1), pixels[19 * Width + 50]), 1e-5);
        Assert.AreEqual(0, Vector4.Distance(new(0.4f, 0.6f, 0, 1), pixels[20 * Width + 50]), 1e-5);
        Assert.AreEqual(0, Vector4.Distance(new(1, 0, 0, 1), pixels[21 * Width + 50]), 1e-5);
    }

    [TestMethod]
    public void MoreDrawsThanADepthHas_KeepTheirOrder()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, depthFormat: PixelFormat.R16_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        for (var i = 0; i < 70_000; i++)
        {
            recorder.FillRect(new(i % 8, 0, 10, 10), Color.FromLinear(i % 2, 0, 0));
        }
        recorder.FillRect(new(2, 2, 8, 8), Color.FromLinear(0, 0, 1));
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        Assert.AreEqual(new Vector4(0, 0, 1, 1), pixels[5 * Width + 5]);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), pixels[5 * Width + 8]);
    }

    private static CoverageMap Rasterize(PointF64[] points)
    {
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(points);
        return rasterizer.Rasterize(s_view, FillRule.NonZero);
    }

    // Cuts a polygon at the four sides of a rectangle.
    private static PointF64[] Cut(PointF64[] polygon, RectF64 rect)
    {
        polygon = CutSide(polygon, point => point.X - rect.Left);
        polygon = CutSide(polygon, point => rect.Right - point.X);
        polygon = CutSide(polygon, point => point.Y - rect.Top);
        return CutSide(polygon, point => rect.Bottom - point.Y);

        static PointF64[] CutSide(PointF64[] polygon, Func<PointF64, double> getDistance)
        {
            var result = new List<PointF64>();
            for (var i = 0; i < polygon.Length; i++)
            {
                var (from, to) = (polygon[i], polygon[(i + 1) % polygon.Length]);
                double start = getDistance(from), end = getDistance(to);
                if (start >= 0)
                {
                    result.Add(from);
                }
                if (start >= 0 != end >= 0)
                {
                    var amount = start / (start - end);
                    result.Add(new(from.X + (to.X - from.X) * amount, from.Y + (to.Y - from.Y) * amount));
                }
            }
            return [.. result];
        }
    }

    private static void Check(Vector4[] pixels, CoverageMap expected, double error, string message)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            Assert.AreEqual(expected[i % Width, i / Width], pixels[i].X, error, $"{message}, pixel {i % Width}, {i / Width}");
        }
    }

    private static void Compare(Vector4[] pixels, Vector4[] expected, double error)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            var difference = Vector4.Abs(pixels[i] - expected[i]);
            Assert.IsLessThanOrEqualTo(error, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"Pixel {i % Width}, {i / Width}: {pixels[i]} instead of {expected[i]}");
        }
    }
}
