using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Tiles;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares what both renderers draw with the exact coverage, and with the version of the shader in C#.</summary>
[TestClass]
public sealed class PathRenderingTests
{
    private const int Width = 200;
    private const int Height = 150;

    // One step of a color with 8 bits.
    private const double AreaError = 1 / 255.0;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);

    [TestMethod]
    [DataRow(PainterKind.Gpu, FillRule.NonZero)]
    [DataRow(PainterKind.Gpu, FillRule.EvenOdd)]
    [DataRow(PainterKind.Cpu, FillRule.NonZero)]
    [DataRow(PainterKind.Cpu, FillRule.EvenOdd)]
    public void PathsWithoutOverlaps_AreExact(PainterKind kind, FillRule fillRule)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 20; i++)
        {
            // A ring, which can leave the view. With both rules, the inner one is a hole.
            var center = new PointF64(random.Next(0, Width), random.Next(0, Height));
            double radius = random.Next(1, 120), hole = radius * random.Next(0.2, 0.8);
            var path = new PathBuilder()
                .AddEllipse(new(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius))
                .AddPolygon(new(center.X - hole, center.Y), new(center.X, center.Y + hole), new(center.X + hole, center.Y), new(center.X, center.Y - hole))
                .Build();
            var recorder = new PictureRecorder();
            recorder.Fill(path, fillRule, Color.FromLinear(1, 0.5f, 0.25f, 0.5f));
            var pixels = painter.Draw(recorder);
            Check(pixels, new Vector4(0.5f, 0.25f, 0.125f, 0.5f), DrawReference(path, fillRule), AreaError, $"Path {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, FillRule.NonZero)]
    [DataRow(PainterKind.Gpu, FillRule.EvenOdd)]
    [DataRow(PainterKind.Cpu, FillRule.NonZero)]
    [DataRow(PainterKind.Cpu, FillRule.EvenOdd)]
    public void PathsThatCrossThemselves_AreTheSameAsInCSharp(PainterKind kind, FillRule fillRule)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(2);
        var differences = 0;
        for (var i = 0; i < 20; i++)
        {
            var builder = new PathBuilder().MoveTo(Next());
            for (var line = 0; line < 14; line++)
            {
                builder.LineTo(Next());
            }
            var path = builder.Build();
            var recorder = new PictureRecorder();
            recorder.Fill(path, fillRule, Color.FromLinear(1, 1, 1));
            var pixels = painter.Draw(recorder);

            var tiles = new TileList();
            Assert.IsTrue(new PathTiler().TryAdd(path, fillRule, Matrix3x2F64.Identity, s_view, tiles, out var origin));
            var expected = TileShader.Draw(tiles, fillRule, origin, s_view);

            // A sample that is on an edge up to rounding errors can have another result. The coverage of the GPU is rounded to 8 bits.
            Check(pixels, Vector4.One, expected, 1 / 16.0 + 0.5 / 255 + 1e-3, $"Path {i}");
            differences += pixels.Index().Count(pixel => Math.Abs(pixel.Item.X - expected[pixel.Index % Width, pixel.Index / Width]) > 0.5 / 255 + 1e-3);
        }
        Assert.IsLessThan(20, differences);

        PointF64 Next() => new(random.Next(-20, Width + 20), random.Next(-20, Height + 20));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void PathsThatTouchTheRightAndLowerSide_AreAsInALargerTarget(PainterKind kind, bool hasClip)
    {
        // The target or a clip decides for which part of a large path there are tiles. They end at the target, or a quarter of its size behind it.
        var small = new Rect32(0, 0, 256, 192);
        var clip = hasClip ? new Rect32(0, 0, 128, 96) : small;
        double[] sidesX = [0, 128, 160, 256, 320], sidesY = [0, 96, 128, 192, 240];
        double[] offsets = [-1, -0.7, -0.5, -0.4, -0.1, 0, 0.1, 0.4, 0.5, 0.7, 1];
        using var painter = new TestPainter(kind, small.Width, small.Height, CreateRenderer);
        using var largePainter = new TestPainter(kind, 2 * small.Width, 2 * small.Height, CreateRenderer);
        var random = new RandomNumbers(5);
        for (var i = 0; i < 60; i++)
        {
            var (recorder, largeRecorder) = (new PictureRecorder(), new PictureRecorder());
            if (hasClip)
            {
                recorder.Clip(clip);
            }
            for (var j = 0; j < 8; j++)
            {
                // It begins at a multiple of the size of a tile, so the sides above are borders of tiles.
                var builder = new PathBuilder().AddRect(new(-400, -400, -399, -399)).MoveTo(Next());
                for (var segment = 2 + random.NextInt(5); segment > 0; segment--)
                {
                    _ = random.NextInt(3) == 0 ? builder.CubicTo(Next(), Next(), Next()) : builder.LineTo(Next());
                }
                var path = builder.Close().Build();
                var color = Color.FromLinear(random.NextInt(2), random.NextInt(2), 1, 0.5f);
                var rule = (FillRule)random.NextInt(2);
                Stroke? stroke = random.NextInt(3) == 0 ? new Stroke(random.Next(1, 20)) : null;
                foreach (var target in (PictureRecorder[])[recorder, largeRecorder])
                {
                    if (stroke is { } value)
                    {
                        target.Stroke(path, value, color);
                    }
                    else
                    {
                        target.Fill(path, rule, color);
                    }
                }
            }

            // In the second frame, all tiles come from the atlas.
            painter.Draw(recorder);
            largePainter.Draw(largeRecorder);
            var (actual, expected) = (painter.Draw(recorder), largePainter.Draw(largeRecorder));
            for (var y = clip.Top; y < clip.Bottom; y++)
            {
                for (var x = clip.Left; x < clip.Right; x++)
                {
                    Assert.AreEqual(expected[y * 2 * small.Width + x], actual[y * small.Width + x], $"Picture {i}, pixel {x}, {y}");
                }
            }
        }
        Assert.IsFalse(painter.Renderer?.IsAtlasFull ?? false);
        Assert.IsFalse(largePainter.Renderer?.IsAtlasFull ?? false);

        PointF64 Next() => new(NextNumber(sidesX, 400), NextNumber(sidesY, 300));

        // Often at a side, and up to a unit of the tiles beside it.
        double NextNumber(double[] sides, double end) => random.NextInt(3) == 0
            ? random.Next(-100, end)
            : sides[random.NextInt(sides.Length)] + offsets[random.NextInt(offsets.Length)] / TileBuilder.UnitsPerPixel;

        static VulkanRenderer CreateRenderer() => new(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.MaxCapacity);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 64)]
    [DataRow(PainterKind.Gpu, 128)]
    [DataRow(PainterKind.Cpu, 64)]
    [DataRow(PainterKind.Cpu, 128)]
    public void ThinRepeatedStrip_DoesNotFillAPixel(PainterKind kind, int count)
    {
        // With 64 contours the shader has the edges. With 128 it gets the coverage.
        var builder = new PathBuilder();
        for (var i = 0; i < count; i++)
        {
            builder.AddRect(new(0, 0, 1.0 / count, 5));
        }
        var recorder = new PictureRecorder();
        recorder.Fill(builder.Build(), Colors.White);
        using var painter = new TestPainter(kind, Width, Height);
        for (var frame = 0; frame < 2; frame++)
        {
            var pixels = painter.Draw(recorder);
            Assert.AreEqual(1.0 / count, pixels[0].W, 1.0 / TileCoverage.SampleCount);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TileWithManyEdges_IsDrawnFromItsCoverage(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var points = new PointF64[1000];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.Tau / points.Length);
            points[i] = new(70 + cos * (50 + i % 2 * 0.5), 70 + sin * (50 + i % 2 * 0.5));
        }

        // Small, so that a tile has many of them.
        var path = new PathBuilder().AddPolygon(points).Build().Transform(Matrix3x2F64.CreateScale(0.1));
        var recorder = new PictureRecorder();
        recorder.Fill(path, Color.FromLinear(1, 1, 1));
        var pixels = painter.Draw(recorder);
        Check(pixels, Vector4.One, DrawReference(path, FillRule.NonZero), AreaError, "Path");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Pictures_AreDrawnWithTheirMatrices(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var path = new PathBuilder().MoveTo(new(0, 0)).QuadraticTo(new(15, 0), new(12, 7)).LineTo(new(3, 6)).Build();
        var recorder = new PictureRecorder();
        recorder.Fill(path, Color.FromLinear(1, 1, 1), Matrix3x2F64.CreateTranslation(1, 2));
        var inner = recorder.Finish();
        recorder.Draw(inner, Matrix3x2F64.CreateRotation(0.3));
        var picture = recorder.Finish();

        var options = new RenderOptions { Transform = Matrix3x2F64.CreateScale(5) * Matrix3x2F64.CreateTranslation(30, 10) };
        var pixels = painter.Draw(recorder => recorder.Draw(picture), options);
        var matrix = Matrix3x2F64.CreateTranslation(1, 2) * Matrix3x2F64.CreateRotation(0.3) * options.Transform;
        Check(pixels, Vector4.One, DrawReference(path, FillRule.NonZero, matrix), AreaError, "Picture");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EmptyPicture_DrawsNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.Draw(Picture.Empty);
        var pixels = painter.Draw(recorder, ground: new(0.25f, 0.5f, 0.75f, 1));
        Assert.IsTrue(pixels.All(pixel => pixel == new Vector4(0.25f, 0.5f, 0.75f, 1)));
    }

    private static CoverageMap DrawReference(GeometryPath path, FillRule fillRule) => DrawReference(path, fillRule, Matrix3x2F64.Identity);

    private static CoverageMap DrawReference(GeometryPath path, FillRule fillRule, in Matrix3x2F64 matrix)
    {
        var lines = new LineRecorder();
        PathFlattener.Flatten(path, matrix, PathFlattener.DefaultTolerance, ref lines);
        return lines.ToRasterizer().Rasterize(s_view, fillRule);
    }

    private static void Check(Vector4[] pixels, Vector4 color, CoverageMap expected, double error, string message)
    {
        for (var i = 0; i < pixels.Length; i++)
        {
            var coverage = (float)expected[i % Width, i / Width];
            var difference = Vector4.Abs(pixels[i] - color * coverage);
            Assert.IsLessThanOrEqualTo(error, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{message}, pixel {i % Width}, {i / Width}: {pixels[i]} with a coverage of {coverage}");
        }
    }
}
