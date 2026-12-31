using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What clips by a path do to a picture, and clips that hide what is inside of them.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class PathClipRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // A tile that was drawn before can come from the atlas, which has 8 bits.
    private const double AtlasError = 0.5 / 255 + 1e-5;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly Color s_white = Color.FromLinear(1, 1, 1);
    private static readonly InventedFont s_font = new InventedFont().Add(0, CreateBlob(5)).Add(1, CreateBlob(6));

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SharedEdge_StaysTheSame(PainterKind kind)
    {
        // Half a pixel that is cut by the same line stays a half, and does not become a quarter.
        using var painter = new TestPainter(kind, Width, Height);
        for (var i = 0; i < 10; i++)
        {
            var (path, copy) = (CreateBlob(i), CreateBlob(i));
            var matrix = Matrix3x2F64.CreateRotation(i * 0.1, new(80, 60));
            var expected = Draw(painter, recorder => recorder.Fill(path, s_white, matrix));
            var same = Draw(painter, recorder =>
            {
                using var clip = recorder.Clip(path, matrix);
                recorder.Fill(path, s_white, matrix);
            });
            CheckSame(expected, same, AtlasError, $"The same path {i}");

            // The renderer cannot know that this is the same outline.
            var other = Draw(painter, recorder =>
            {
                using var clip = recorder.Clip(copy, matrix);
                recorder.Fill(path, s_white, matrix);
            });
            CheckSame(expected, other, 2 * AtlasError, $"An equal path {i}");

            // Its inside is hidden, so nothing is left.
            foreach (var clipPath in new[] { path, copy })
            {
                var nothing = Draw(painter, recorder =>
                {
                    using var clip = recorder.ClipOut(clipPath, matrix);
                    recorder.Fill(path, s_white, matrix);
                });
                CheckSame(new Vector4[nothing.Length], nothing, 2 * AtlasError, $"Outside of itself {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void WhatReachesBeyondTheTiles_IsCut(PainterKind kind)
    {
        // The clip ends between two of its own tiles, so all pixels of it that are drawn are inside. But the tiles of the path and the glyph go on.
        using var painter = new TestPainter(kind, Width, Height);
        var clipPath = new PathBuilder().AddPolygon(new(0, 0), new(64, 0), new(64, 64), new(0, 64), new(20, 32)).Build();
        var blob = CreateBlob(3);
        var expected = Draw(painter, DrawShapes);
        Assert.IsGreaterThan(kind == PainterKind.Cpu ? 50 : 100, expected.Index().Count(item => item.Index % Width >= 64 && item.Item.W > 0)); // Without the glyph, there are fewer
        for (var frame = 0; frame < 3; frame++)
        {
            var pixels = Draw(painter, recorder =>
            {
                using var clip = recorder.Clip(clipPath);
                DrawShapes(recorder);
            });
            for (var i = 0; i < pixels.Length; i++)
            {
                var (y, x) = Math.DivRem(i, Width);
                if (x >= 64 || y >= 64)
                {
                    Assert.AreEqual(default, pixels[i], $"Frame {frame}, pixel {x}, {y}");
                }
                else if (x >= 24)
                {
                    Assert.AreEqual(expected[i].W, pixels[i].W, AtlasError, $"Frame {frame}, pixel {x}, {y}");
                }
            }
        }

        void DrawShapes(PictureRecorder recorder)
        {
            for (var i = 0; i < 4; i++)
            {
                recorder.Fill(blob, s_white, Matrix3x2F64.CreateScale(0.15) * Matrix3x2F64.CreateTranslation(50 + i * 1.3, 5 + i * 14));
                recorder.DrawGlyphs(new GlyphRun(s_font, 300, [0], [new(0, 0)]), s_white, Matrix3x2F64.CreateTranslation(55, 60 - i * 13));
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ShapeInItsOwnFormula_IsExact(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(20.3, 15.6, 130.8, 101.1), 25);
        var matrix = Matrix3x2F64.CreateRotation(0.2, new(80, 60));
        CheckSame(Draw(painter, recorder => recorder.FillRoundedRect(shape, s_white, matrix)), Draw(painter, recorder =>
        {
            using var clip = recorder.Clip(shape, matrix);
            recorder.FillRoundedRect(shape, s_white, matrix);
        }), 0, "Rounded rectangle");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void PolygonInPolygon_IsCloseToTheExactArea(PainterKind kind)
    {
        // Two convex polygons have an exact intersection. The budget of a pixel that two edges cut is a number of its own.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(8);
        var (sum, count, worst) = (0.0, 0, 0.0);
        for (var i = 0; i < 100; i++)
        {
            var (shape, clip) = (NextTriangle(), NextTriangle());
            var (path, clipPath) = (new PathBuilder().AddPolygon(shape).Build(), new PathBuilder().AddPolygon(clip).Build());
            var common = Rasterize(Cut(shape, clip));
            var (all, clipCoverage) = (Rasterize(shape), Rasterize(clip));
            var inside = Draw(painter, recorder =>
            {
                using var scope = recorder.Clip(clipPath);
                recorder.Fill(path, s_white);
            });
            var outside = Draw(painter, recorder =>
            {
                using var scope = recorder.ClipOut(clipPath);
                recorder.Fill(path, s_white);
            });
            for (var pixel = 0; pixel < inside.Length; pixel++)
            {
                int x = pixel % Width, y = pixel / Width;
                double exact = common[x, y], error = inside[pixel].X - exact, otherError = outside[pixel].X - (all[x, y] - exact);
                if (all[x, y] is > 0.001 and < 0.999 && clipCoverage[x, y] is > 0.001 and < 0.999)
                {
                    sum += error * error;
                    count++;
                    worst = Math.Max(worst, Math.Max(Math.Abs(error), Math.Abs(otherError)));
                }
                else
                {
                    Assert.AreEqual(0, error, 0.003, $"Polygon {i}, pixel {x}, {y}");
                    Assert.AreEqual(0, otherError, 0.003, $"Outside of polygon {i}, pixel {x}, {y}");
                }
            }
        }
        Console.WriteLine($"{count} pixels with two edges: {Math.Sqrt(sum / count) * 255:F1} of 255 wrong on average, and {worst * 255:F1} at most");
        Assert.IsGreaterThan(400, count);
        Assert.IsLessThan(8.0 / 255, Math.Sqrt(sum / count));
        Assert.IsLessThan(40.0 / 255, worst);

        PointF64[] NextTriangle()
        {
            PointF64[] points = [new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)), new(random.Next(-20, Width + 20), random.Next(-20, Height + 20)), new(random.Next(-20, Width + 20), random.Next(-20, Height + 20))];
            var (first, second) = (points[1] - points[0], points[2] - points[0]);
            return first.Width * second.Height - first.Height * second.Width < 0 ? [points[0], points[2], points[1]] : points;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void InsideAndOutside_TogetherAreTheShape(PainterKind kind)
    {
        // One after the other over the same ground, no line may stay between them. Two draws with a half each show a quarter of the ground,
        // which no coverage can avoid, so this adds the two coverages.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(5);
        for (var i = 0; i < 80; i++)
        {
            var clip = CreateBlob(100 + i % 7);
            var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6), new(80, 60));
            var draw = CreateShape(random, i);
            var expected = Draw(painter, draw);
            var inside = Draw(painter, recorder =>
            {
                using var scope = Clip(recorder, clip, matrix, i, isOut: false);
                draw(recorder);
            });
            var outside = Draw(painter, recorder =>
            {
                using var scope = Clip(recorder, clip, matrix, i, isOut: true);
                draw(recorder);
            });
            CheckSame(expected, [.. inside.Zip(outside, (left, right) => left + right)], 2 * AtlasError, $"Shape {i}");
        }

        static RecordingScope Clip(PictureRecorder recorder, GeometryPath path, in Matrix3x2F64 matrix, int index, bool isOut) => (index % 4) switch
        {
            0 => isOut ? recorder.ClipOut(path, FillRule.EvenOdd, matrix) : recorder.Clip(path, FillRule.EvenOdd, matrix),
            1 => isOut ? recorder.ClipOut(CreateThinLine(index), matrix) : recorder.Clip(CreateThinLine(index), matrix),
            2 => isOut ? recorder.ClipOut(CreateCrowd(), matrix) : recorder.Clip(CreateCrowd(), matrix),
            _ => isOut ? recorder.ClipOut(path, matrix) : recorder.Clip(path, matrix),
        };
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ThinLineInItself_StaysAndLeavesNothingOutside(PainterKind kind)
    {
        // It is thinner than the distance of the samples, so there are pixels in which no sample hits it.
        using var painter = new TestPainter(kind, Width, Height);
        for (var i = 0; i < 16; i++)
        {
            var line = CreateThinLine(i);
            var expected = Draw(painter, recorder => recorder.Fill(line, s_white));
            Assert.IsGreaterThan(0.1f, expected.Max(pixel => pixel.X));
            foreach (var clipLine in new[] { line, CreateThinLine(i) })
            {
                CheckSame(expected, Draw(painter, recorder =>
                {
                    using var clip = recorder.Clip(clipLine);
                    recorder.Fill(line, s_white);
                }), 2 * AtlasError, $"Line {i}");
                CheckSame(new Vector4[expected.Length], Draw(painter, recorder =>
                {
                    using var clip = recorder.ClipOut(clipLine);
                    recorder.Fill(line, s_white);
                }), 2 * AtlasError, $"Outside of line {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ManyEdgesInThemselves_LeaveNothingOutside(PainterKind kind)
    {
        // Tiles with so many edges have the coverage of their pixels, so only the points show that the clip has the same edges. They can be in another object, or
        // in a copy of the recorder.
        using var painter = new TestPainter(kind, Width, Height);
        var builder = new PathBuilder();
        for (var i = 0; i < 196; i++)
        {
            builder.AddRect(RectF64.FromSize(i % 14 * 1.1 + 20.2, i / 14 * 1.1 + 20.2, 0.5, 0.5));
        }
        var (path, same) = (builder.Build(), builder.Build());
        for (var i = 0; i < 9; i++)
        {
            CheckSame(new Vector4[Width * Height], Draw(painter, recorder =>
            {
                using var clip = (i % 3) switch { 0 => recorder.ClipOut(path), 1 => recorder.ClipOut(same), _ => recorder.ClipOut(builder) };
                if (i / 3 == 2)
                {
                    recorder.Fill(builder, s_white);
                }
                else
                {
                    recorder.Fill(i / 3 == 0 ? path : same, s_white);
                }
            }), 0, $"{i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ClippedShapes_AreTheSameInOneDrawAndInTiles(PainterKind kind)
    {
        // A clip as the shape of a white rectangle has the coverage of its path. The GPU rounds the one of a path to 8 bits, and the one of a clip not.
        // The rectangle is divided by the tiles, with and without a depth.
        using var painter = new TestPainter(kind, Width, Height);
        var error = kind == PainterKind.Cpu ? 0.0001 + 2 * painter.Error : AtlasError;
        for (var i = 0; i < 12; i++)
        {
            var path = i == 11 ? CreateCrowd() : CreateBlob(20 + i);
            var matrix = Matrix3x2F64.CreateScale(1 + i * 0.1) * Matrix3x2F64.CreateTranslation(-i * 3.3, i * 1.7);
            var rule = i % 2 == 0 ? FillRule.EvenOdd : FillRule.NonZero;
            var expected = Draw(painter, recorder => recorder.Fill(path, rule, s_white, matrix));
            CheckSame(expected, Draw(painter, recorder =>
            {
                using var clip = recorder.Clip(path, rule, matrix);
                recorder.FillRect(s_view, s_white);
            }), error, $"Clip {i}");
            CheckSame([.. expected.Select(pixel => Vector4.One - pixel)], Draw(painter, recorder =>
            {
                using var clip = recorder.ClipOut(path, rule, matrix);
                recorder.FillRect(s_view, s_white);
            }), error, $"Outside of clip {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ClipsInEachOther_ShowWhatIsInAll(PainterKind kind)
    {
        // Shapes whose edges are between pixels and that meet nowhere: the product of the coverages is exact.
        using var painter = new TestPainter(kind, Width, Height);
        var (hole, frame) = (new PathBuilder().AddRect(new(50, 30, 90, 70)).AddRect(new(100, 40, 110, 50)).Build(), new PathBuilder().AddRect(new(10, 10, 140, 100)).AddRect(new(20, 20, 60, 90)).Build());
        var pixels = Draw(painter, recorder =>
        {
            using var first = recorder.Clip(frame, FillRule.EvenOdd);
            using var second = recorder.Clip(new RectF64(5, 15, 130, 95));
            using var third = recorder.ClipOut(hole);
            using var fourth = recorder.Clip(new RoundedRectF64(new(30, 0, 160, 110), 20));
            using var fifth = recorder.ClipOut(new RectF64(120, 60, 125, 65));
            recorder.FillRect(s_view, s_white);
        });
        for (var i = 0; i < pixels.Length; i++)
        {
            var point = new PointF64(i % Width + 0.5, i / Width + 0.5);
            var isVisible = new RectF64(10, 15, 130, 95).Contains(point) && !new RectF64(20, 20, 60, 90).Contains(point) && !new RectF64(50, 30, 90, 70).Contains(point)
                            && !new RectF64(100, 40, 110, 50).Contains(point) && point.X > 30 && !new RectF64(120, 60, 125, 65).Contains(point);
            if (point.X > 50 || point.Y is > 20 and < 90)
            {
                Assert.AreEqual(isVisible ? 1 : 0, pixels[i].X, 0.0001, $"Pixel {point}"); // Without the corners of the fourth
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EmptyAndBrokenPaths_HideAllOrNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var empty = new PathBuilder().Build();
        var broken = new PathBuilder().AddPolygon(new(0, 0), new(100, 0), new(double.NaN, 100)).Build();
        var flat = new PathBuilder().MoveTo(new(10, 10)).LineTo(new(90, 80)).LineTo(new(30, 27.5)).Close().Build();
        var normal = CreateBlob(1);
        (GeometryPath Path, Matrix3x2F64 Matrix)[] cases =
        [
            (empty, Matrix3x2F64.Identity), (broken, Matrix3x2F64.Identity), (flat, Matrix3x2F64.Identity), (normal, new(1, 1, 1, 1, 0, 0)),
            (normal, Matrix3x2F64.CreateScale(double.NaN)), (normal, Matrix3x2F64.CreateScale(1e300)), (normal, Matrix3x2F64.CreateTranslation(1e30, 0)),
            (normal, Matrix3x2F64.CreateScale(0)), (normal, Matrix3x2F64.CreateScale(1e-200)),
        ];
        for (var i = 0; i < cases.Length; i++)
        {
            var (path, matrix) = cases[i];
            CheckSame(new Vector4[Width * Height], Draw(painter, recorder =>
            {
                using var clip = recorder.Clip(path, matrix);
                recorder.FillRect(s_view, s_white);
            }), 0.0001, $"Clip {i}");
            CheckSame([.. Enumerable.Repeat(Vector4.One, Width * Height)], Draw(painter, recorder =>
            {
                using var clip = recorder.ClipOut(path, matrix);
                recorder.FillRect(s_view, s_white);
            }), 0.0001, $"Outside of clip {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APathInsideTheSolidPartOfManyClips_NeedsOnlyOneShape(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var pixels = Draw(painter, recorder =>
        {
            for (var i = 0; i < FrameBuilder.MaxShapesPerClip; i++)
            {
                recorder.Clip(new RoundedRectF64(new(10, 10, 150, 110), 30));
            }
            recorder.Clip(new PathBuilder().AddPolygon(new(60, 40), new(100, 40), new(80, 80)).Build());
            recorder.FillRect(s_view, s_white);
        });
        Assert.AreEqual(Vector4.One, pixels[60 * Width + 80]);
        Assert.AreEqual(Vector4.Zero, pixels[60 * Width + 50]);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APathThatHidesNothing_DoesNotCountAgainstTheClipLimit(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var pixels = Draw(painter, recorder =>
        {
            for (var i = 0; i < FrameBuilder.MaxShapesPerClip; i++)
            {
                recorder.ClipOut(new RectF64(10 + i, 10, 10.5 + i, 100));
            }

            // Its bounds cross the window, but both contours are outside.
            recorder.ClipOut(new PathBuilder().AddRect(new(-50, 20, -40, 40)).AddRect(new(200, 20, 220, 40)).Build());
            recorder.FillRect(s_view, s_white);
        });
        Assert.AreEqual(default, painter.Result);
        Assert.AreEqual(Vector4.One, pixels[0]);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ManyPathsThatHideNothing_LeaveRoomForOtherClips(PainterKind kind)
    {
        // Every second one covers the whole window, and the others are outside of it, although their bounds cross it.
        using var painter = new TestPainter(kind, Width, Height);
        var everywhere = new PathBuilder().AddPolygon(new(-500, -500), new(900, -500), new(200, 900)).Build();
        var nowhere = new PathBuilder().AddRect(new(-50, 20, -40, 40)).AddRect(new(200, 20, 220, 40)).Build();
        foreach (var isPath in new[] { false, true })
        {
            var pixels = Draw(painter, recorder =>
            {
                for (var i = 0; i < FrameBuilder.MaxShapesPerClip * 2; i++)
                {
                    var matrix = Matrix3x2F64.CreateTranslation(0, i * 0.01);
                    _ = i % 2 == 0 ? recorder.Clip(everywhere, matrix) : recorder.ClipOut(nowhere, matrix);
                }
                _ = isPath ? recorder.Clip(new PathBuilder().AddPolygon(new(60, 40), new(100, 40), new(80, 80)).Build()) : recorder.Clip(new RoundedRectF64(new(60, 40, 100, 80), 10));
                recorder.FillRect(s_view, s_white);
            });
            Assert.AreEqual(default, painter.Result);
            Assert.AreEqual(Vector4.One, pixels[60 * Width + 80]);
            Assert.AreEqual(Vector4.Zero, pixels[60 * Width + 50]);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void MoreClipsThanTheLimit_HideEverything(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var isOut in new[] { false, true })
        {
            foreach (var (count, isVisible) in new[] { (FrameBuilder.MaxShapesPerClip, true), (FrameBuilder.MaxShapesPerClip + 1, false) })
            {
                var pixels = Draw(painter, recorder =>
                {
                    for (var i = 0; i < count; i++)
                    {
                        // They stay open until the picture ends.
                        _ = isOut ? recorder.ClipOut(new RectF64(10 + i, 10, 10.5 + i, 100)) : recorder.Clip(CreateBlob(3), Matrix3x2F64.CreateTranslation(i * 0.01, 0));
                    }
                    recorder.FillRect(s_view, s_white);
                });
                Assert.AreEqual(isVisible ? 1 : 0, pixels.Max(pixel => pixel.X), $"{count} clips");
                Assert.AreEqual(new RenderResult { OmittedBy = isVisible ? RenderLimitKinds.None : RenderLimitKinds.Nesting }, painter.Result);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void TheRuleOfAnotherTile_DoesNotChangeAnEdge(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 64, 16);
        var left = new ClipShape(new PathBuilder().AddRect(new(1, 1, 15.5, 12)));
        foreach (var x in new[] { 16.25, 48 })
        {
            var right = new ClipShape(new PathBuilder().AddRect(new(x, 1, 60, 12))) { FillRule = FillRule.EvenOdd };
            Check(left, right);
            Check(right, left);
        }

        void Check(ClipShape a, ClipShape b)
        {
            var pixels = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip([a, b]);
                recorder.FillRect(new(15.5, 0, 64, 16), s_white);
            });
            Assert.AreEqual(0f, pixels[5 * 64 + 15].W);
            Assert.AreEqual(1f, pixels[5 * 64 + 54].W);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void ABusyTile_LeavesTheSamplesOfItsNeighborAlone(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 64, 16);
        var path = new PathBuilder().AddRect(new(1, 1, 15.5, 12)).MoveTo(new(16.1, 2));
        for (var i = 0; i <= 320; i++)
        {
            path.LineTo(new(i % 2 == 0 ? 16.47 : 16.53, 2 + i / 32.0));
        }
        path.LineTo(new(16.1, 12)).Close();
        var other = new PathBuilder().AddRect(new(15.5, 1, 16, 12));
        var pixels = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip([new(path), new(other)]);
            recorder.FillRect(new(0, 0, 64, 16), s_white);
        });
        Assert.AreEqual(1f, pixels[5 * 64 + 15].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void TheBoundsOfAllShapes_CanOverflowBetweenThem(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 16, 16);
        var here = new PathBuilder().AddRect(new(0, 0, 8, 8));
        var right = new PathBuilder().AddRect(new(1e308, 0, 1.1e308, 8));
        var below = new PathBuilder().AddRect(new(0, 1e308, 8, 1.1e308));
        var pixels = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip([new(here), new(right), new(below)]);
            recorder.FillRect(new(0, 0, 8, 8), s_white);
        }, new RenderOptions { Transform = new Matrix3x2F64(1, 0, 1, 1, 0, 0) });
        Assert.AreEqual(1f, pixels[2 * 16 + 6].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SeveralShapes_ShowWhatOneOfThemCovers(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(21);
        for (var i = 0; i < 40; i++)
        {
            var shapes = new ClipShape[2 + random.NextInt(6)];
            var reference = new ReferenceRasterizer();
            for (var j = 0; j < shapes.Length; j++)
            {
                PointF64[] points = [Next(), Next(), Next()];
                var (path, transform) = (new PathBuilder().AddPolygon(points), Matrix3x2F64.CreateTranslation(random.Next(-9, 9), 0));
                shapes[j] = (j % 2 == 0 ? new ClipShape(path) : new ClipShape(path.Build())) with { Transform = transform, FillRule = (FillRule)random.NextInt(2) };
                reference.BeginShape(FillRule.NonZero);
                reference.AddContour([.. points.Select(point => transform.Transform(point) + new SizeF64(2, 3))]);
            }
            var expected = reference.Rasterize(s_view, default);
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = Draw(painter, recorder =>
                {
                    using var clip = recorder.Clip(shapes, Matrix3x2F64.CreateTranslation(2, 3));
                    recorder.FillRect(s_view, s_white);
                });
                for (var j = 0; j < pixels.Length; j++)
                {
                    Assert.AreEqual(expected[j % Width, j / Width], pixels[j].X, 0.13, $"{i}, pixel {j % Width}, {j / Width}");
                }
            }
        }

        PointF64 Next() => new(random.Next(-10, Width + 10), random.Next(-10, Height + 10));
    }

    // Shapes of all kinds that the renderer draws in another way.
    private static Action<PictureRecorder> CreateShape(RandomNumbers random, int index)
    {
        var rect = RectF64.FromPoints(new(random.Next(-20, 70), random.Next(-20, 50)), new(random.Next(90, Width + 20), random.Next(70, Height + 20)));
        var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 6), new(80, 60));
        var size = random.Next(5, 60);
        return (index % 9) switch
        {
            0 => recorder => recorder.FillRect(rect, s_white),
            1 => recorder => recorder.FillRect(rect.RoundOut(), s_white),
            2 => recorder => recorder.FillEllipse(rect, s_white),
            3 => recorder => recorder.FillRoundedRect(new(rect, 20), s_white, matrix),
            4 => recorder => recorder.StrokeRoundedRect(new(rect, 20), new Stroke(size * 0.2), s_white),
            5 => recorder => recorder.StrokeLine(rect.TopLeft, rect.BottomRight, new Stroke(size), s_white),
            6 => recorder => recorder.DrawGlyphs(new(s_font, 500, [0, 1], [new(0, 90), new(80, 100)]), s_white), // Beside each other: each glyph is a draw
            7 => recorder => recorder.Fill(CreateCrowd(), s_white, matrix),
            _ => recorder => recorder.Fill(CreateBlob(index), s_white, matrix),
        };
    }

    private static GeometryPath CreateBlob(int seed)
    {
        var random = new RandomNumbers(seed + 1);
        var builder = new PathBuilder().MoveTo(Next());
        for (var i = 0; i < 4; i++)
        {
            builder.QuadraticTo(Next(), Next());
        }
        return builder.Close().Build();

        PointF64 Next() => new(random.Next(5, Width - 5), random.Next(5, Height - 5));
    }

    // A line with a width of 0.3 pixels, as the polygon around it.
    private static GeometryPath CreateThinLine(int index)
    {
        var (sin, cos) = Math.SinCos(index * 0.2);
        PointF64 center = new(80.2, 60.7);
        SizeF64 along = new(cos * 50, sin * 50), across = new(-sin * 0.15, cos * 0.15);
        return new PathBuilder().AddPolygon(center - along - across, center + along - across, center + along + across, center - along + across).Build();
    }

    // Tiles with more than 255 edges have bytes in place of them.
    private static GeometryPath CreateCrowd()
    {
        var builder = new PathBuilder();
        for (var i = 0; i < 130; i++)
        {
            builder.AddRect(new(40.25, 30.5, 90.75, 80.25));
        }
        return builder.Build();
    }

    // The weight of text is no coverage, and makes the rounding of the atlas larger.
    private static Vector4[] Draw(TestPainter painter, Action<PictureRecorder> draw) => painter.Draw(draw, new() { TextWeightCorrection = 0 });

    private static CoverageMap Rasterize(PointF64[] points)
    {
        var rasterizer = new ReferenceRasterizer();
        rasterizer.AddContour(points);
        return rasterizer.Rasterize(s_view, FillRule.NonZero);
    }

    // Cuts a polygon at the sides of a convex one whose inside is at the left.
    private static PointF64[] Cut(PointF64[] polygon, PointF64[] convex)
    {
        for (var side = 0; side < convex.Length; side++)
        {
            var (start, along) = (convex[side], convex[(side + 1) % convex.Length] - convex[side]);
            var result = new List<PointF64>();
            for (var i = 0; i < polygon.Length; i++)
            {
                var (from, to) = (polygon[i], polygon[(i + 1) % polygon.Length]);
                double first = GetDistance(from), last = GetDistance(to);
                if (first >= 0)
                {
                    result.Add(from);
                }
                if (first >= 0 != last >= 0)
                {
                    result.Add(from + (to - from) * (first / (first - last)));
                }
            }
            polygon = [.. result];

            double GetDistance(PointF64 point) => along.Width * (point.Y - start.Y) - along.Height * (point.X - start.X);
        }
        return polygon;
    }

    private static void CheckSame(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Vector4.Abs(actual[i] - expected[i]);
            var largest = Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W));
            Assert.IsLessThanOrEqualTo(error, largest, $"{message}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
    }
}
