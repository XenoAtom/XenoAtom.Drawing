using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>What <see cref="PictureRecorder.SharpEdges"/> does with shapes, strokes, images and clips, compared with the middles of the pixels.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class SharpEdgeRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly Color s_white = Color.FromLinear(1, 1, 1);
    private static readonly Color s_half = Color.FromLinear(1, 1, 1, 0.5);
    private static readonly Bitmap s_image = new(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [255, 255, 255, 255]);

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShape_CoversTheMiddlesInIt(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 90; i++)
        {
            var (rect, outline) = (new RectF64(random.Next(5, 60), random.Next(5, 50), random.Next(70, 155), random.Next(60, 115)), new PathBuilder());
            var matrix = (i / 9 % 3) switch
            {
                0 => Matrix3x2F64.CreateTranslation(random.Next(-9, 9), random.Next(-9, 9)),
                1 => Matrix3x2F64.CreateScale(random.Next(0.3, 1.3), random.Next(0.3, 1.3), rect.Center),
                _ => Matrix3x2F64.CreateScale(random.Next(0.3, 1.3), 1, rect.Center) * Matrix3x2F64.CreateRotation(random.Next(0, 6), rect.Center),
            };
            var stroke = new Stroke(random.Next(2, 9) / Math.Min(new SizeF64(matrix.M11, matrix.M12).Length, new SizeF64(matrix.M21, matrix.M22).Length)) { Cap = (LineCap)(i % 3) };
            var star = CreateStar(rect);
            Action<PictureRecorder> draw = (i % 9) switch
            {
                0 => recorder => recorder.FillRect(rect, s_white, matrix),
                1 => recorder => recorder.FillRoundedRect(new(rect, 12), s_white, matrix),
                2 => recorder => recorder.FillEllipse(rect, s_white, matrix),
                3 => recorder => recorder.Fill(star, s_white, matrix),
                4 => recorder => recorder.Fill(new PathBuilder().AddPath(star), FillRule.EvenOdd, s_white, matrix),
                5 => recorder => recorder.DrawImage(s_image, rect, matrix),
                6 => recorder => recorder.StrokeLine(rect.TopLeft, rect.BottomRight, stroke, s_white, matrix),
                7 => recorder => recorder.StrokeRoundedRect(new(rect, 12), stroke, s_white, matrix),
                _ => recorder => recorder.Stroke(star, stroke, s_white, matrix),
            };
            var path = (i % 9) switch
            {
                0 or 5 => outline.AddRect(rect),
                1 or 7 => outline.AddRoundedRect(new(rect, 12)),
                2 => outline.AddEllipse(rect),
                6 => outline.MoveTo(rect.TopLeft).LineTo(rect.BottomRight),
                _ => outline.AddPath(star),
            };
            Func<int, int, bool, bool> allows;
            if (i % 9 >= 6)
            {
                var reference = new StrokeReference(path.Build(), stroke, matrix, 0.01);
                allows = (x, y, isInside) => reference.Allows(new(x + 0.5, y + 0.5), isInside ? 1 : 0, 0.1);
            }
            else
            {
                var fillRule = i % 9 == 4 ? FillRule.EvenOdd : FillRule.NonZero;
                allows = CreateReference(path, matrix, fillRule);
            }

            // The second frame can have what the first one has made.
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = DrawSharp(painter, draw);
                var count = 0;
                for (var j = 0; j < pixels.Length; j++)
                {
                    Assert.IsTrue(pixels[j] == Vector4.Zero || pixels[j] == Vector4.One, $"{i}, pixel {j % Width}, {j / Width}: {pixels[j]}");
                    Assert.IsTrue(allows(j % Width, j / Width, pixels[j].X > 0), $"{i}, frame {frame}, pixel {j % Width}, {j / Width}: {pixels[j].X}");
                    count += (int)pixels[j].X;
                }
                Assert.IsGreaterThan(50, count);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void CommonEdges_ShareNoPixel(PainterKind kind)
    {
        // Each cell of a table is another kind of shape, with edges anywhere and also in the middle of pixels. A pixel in two of them would be brighter, and
        // one in none of them would be dark.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(2);
        for (var i = 0; i < 20; i++)
        {
            var matrix = i % 2 == 0 ? Matrix3x2F64.Identity : Matrix3x2F64.CreateScale(random.Next(0.9, 1.3), random.Next(0.9, 1.3));
            double[] columns = [-20, .. Enumerable.Range(0, 7).Select(_ => i % 4 < 2 ? random.Next(0, Width) : random.NextInt(Width) + 0.5).Order(), 200];
            double[] rows = [-20, .. Enumerable.Range(0, 7).Select(_ => i % 4 < 2 ? random.Next(0, Height) : random.NextInt(Height) + 0.5).Order(), 200];
            var pixels = DrawSharp(painter, recorder =>
            {
                for (var j = 0; j < 64; j++)
                {
                    var cell = new RectF64(columns[j % 8], rows[j / 8], columns[j % 8 + 1], rows[j / 8 + 1]);
                    switch ((i + j * 5) % 7)
                    {
                        case 0:
                        case 3 when cell.Height * matrix.M22 < 1: // A line would be wider
                            recorder.FillRect(cell, s_half, matrix);
                            break;
                        case 1:
                            recorder.DrawImage(s_image, cell, new ImageOptions { Opacity = 0.5 }, matrix);
                            break;
                        case 2: // Two triangles
                            recorder.Fill(new PathBuilder().AddPolygon(cell.TopLeft, cell.TopRight, cell.BottomLeft), s_half, matrix);
                            recorder.Fill(new PathBuilder().AddPolygon(cell.TopRight, cell.BottomLeft, cell.BottomRight), s_half, matrix);
                            break;
                        case 3:
                            recorder.StrokeLine(new(cell.Left, cell.Center.Y), new(cell.Right, cell.Center.Y), new Stroke(cell.Height), s_half, matrix);
                            break;
                        case 4:
                            using (recorder.Clip(cell, matrix))
                            {
                                recorder.FillRect(new(-100, -100, 300, 300), s_half);
                            }
                            break;
                        case 5:
                            using (recorder.Clip(new PathBuilder().AddRect(cell).Build(), matrix))
                            {
                                recorder.FillRect(new(-100, -100, 300, 300), s_half);
                            }
                            break;
                        default: // What is in it, and what is beside this
                            var inner = RectF64.Intersect(cell, new(cell.Left - 1, cell.Top - 1, cell.Center.X, cell.Center.Y));
                            using (recorder.ClipOut(inner, matrix))
                            {
                                recorder.FillRect(cell, s_half, matrix);
                            }
                            using (recorder.Clip([new(new PathBuilder().AddRect(inner)), new(new PathBuilder().AddRect(inner))], matrix))
                            {
                                recorder.FillRect(cell, s_half, matrix);
                            }
                            break;
                    }
                }
            });
            for (var j = 0; j < pixels.Length; j++)
            {
                Assert.AreEqual(0.5f, pixels[j].W, 0.01f, $"{i}, pixel {j % Width}, {j / Width}, in {string.Join(' ', columns)} and {string.Join(' ', rows)} with {matrix}");
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ALine_HasTheSameWidthEverywhere(PainterKind kind)
    {
        // A line with the width 1 has one pixel at any place. One that is thinner has one too, but a rectangle without a middle has none.
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var width in new[] { 0.01, 0.3, 0.5, 1, 2, 3 })
        {
            for (var i = 0; i < 12; i++)
            {
                var place = 60 + i * 0.125;
                var expected = Math.Max(1, (int)width);
                Assert.AreEqual(expected * Height, Count(recorder => recorder.StrokeLine(new(place, -10), new(place, Height + 10), new Stroke(width), s_white)));
                Assert.AreEqual(expected * Width, Count(recorder => recorder.StrokeLine(new(-10, place), new(Width + 10, place), new Stroke(width), s_white)));

                // The same with a matrix that makes it that thin, and as a path
                var matrix = Matrix3x2F64.CreateScale(width / 5, 1);
                Assert.AreEqual(expected * Height, Count(recorder => recorder.StrokeLine(new(place * 5 / width, -10), new(place * 5 / width, Height + 10), new Stroke(5), s_white, matrix)));
                var path = new PathBuilder().MoveTo(new(place, -10)).LineTo(new(place, Height + 10)).LineTo(new(place, 200));
                Assert.AreEqual(expected * Height, Count(recorder => recorder.Stroke(path, new Stroke(width), s_white)));
            }
        }
        Assert.AreEqual(0, Count(static recorder => recorder.FillRect(new(10.6, 10, 11.4, 20), s_white)));
        Assert.AreEqual(0, Count(static recorder => recorder.DrawImage(s_image, new(10.6, 10, 11.4, 20))));
        Assert.AreEqual(10, Count(static recorder => recorder.FillRect(new(10.4, 10, 11.4, 20), s_white)));
        Assert.AreEqual(0, Count(static recorder => recorder.StrokeLine(new(10, 10), new(20, 10), new Stroke(0), s_white)));

        int Count(Action<PictureRecorder> draw) => (int)DrawSharp(painter, draw).Sum(static pixel => pixel.W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AClip_ShowsThePixelsOfItsShape(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(4);
        for (var i = 0; i < 40; i++)
        {
            var rect = new RectF64(random.Next(5, 60), random.Next(5, 50), random.Next(70, 155), random.Next(60, 115));
            var matrix = i % 8 < 4 ? Matrix3x2F64.CreateTranslation(random.Next(-9, 9), 0) : Matrix3x2F64.CreateRotation(random.Next(0, 6), rect.Center);
            var star = CreateStar(rect);
            var shape = DrawSharp(painter, recorder =>
            {
                switch (i % 4)
                {
                    case 0:
                        recorder.FillRect(rect, s_white, matrix);
                        break;
                    case 1:
                        recorder.FillRoundedRect(new(rect, 20), s_white, matrix);
                        break;
                    case 2:
                        recorder.Fill(star, FillRule.EvenOdd, s_white, matrix);
                        break;
                    default: // With an opaque color, it does not matter how often a pixel is covered.
                        recorder.Fill(star, s_white, matrix);
                        recorder.Fill(star, s_white);
                        break;
                }
            });
            var outer = new RectF64(30.3, 20.5, 120.5, 90.7);
            foreach (var isOut in i % 4 == 3 ? new[] { false } : [false, true])
            {
                // Alone, and in a clip with a gradient of colors below it
                var clipped = DrawSharp(painter, recorder =>
                {
                    using var around = recorder.Clip(outer);
                    using var clip = (i % 4) switch
                    {
                        0 => isOut ? recorder.ClipOut(rect, matrix) : recorder.Clip(rect, matrix),
                        1 => isOut ? recorder.ClipOut(new RoundedRectF64(rect, 20), matrix) : recorder.Clip(new RoundedRectF64(rect, 20), matrix),
                        2 => isOut ? recorder.ClipOut(star, FillRule.EvenOdd, matrix) : recorder.Clip(star, FillRule.EvenOdd, matrix),
                        _ => recorder.Clip([new(star) { Transform = matrix }, new(new PathBuilder().AddPath(star))]),
                    };
                    recorder.FillRect(new(-50, -50, 300, 300), s_white);
                });
                for (var j = 0; j < clipped.Length; j++)
                {
                    var isInside = j % Width is >= 30 and < 121 && j / Width is >= 21 and < 91; // The right edge is on the middle of a pixel at its left
                    Assert.AreEqual(isInside ? isOut ? Vector4.One - shape[j] : shape[j] : default, clipped[j], $"{i}, pixel {j % Width}, {j / Width}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SmoothThings_StaySmooth(PainterKind kind)
    {
        // Text, blurs and pictures are the same in the scope, also those in a clip around it. After it, everything is as before.
        using var painter = new TestPainter(kind, Width, Height);
        var picture = Record(static recorder => recorder.FillEllipse(new(5, 5, 60, 70), s_white));
        var glyphs = GlyphRenderingTests.CreateRun(TestFonts.NotoSans, "Sharp", 40);
        Action<PictureRecorder>[] draws =
        [
            recorder => recorder.DrawGlyphs(glyphs, s_white, Matrix3x2F64.CreateTranslation(10, 60)),
            static recorder => recorder.DrawShadow(new(new(20.3, 20.3, 90.4, 70.2), 8), new Shadow { Color = s_white, Blur = 6 }),
            recorder => recorder.Draw(picture),
            recorder => recorder.Draw(picture, Matrix3x2F64.CreateRotation(0.3)),
        ];
        foreach (var draw in draws)
        {
            var expected = painter.Draw(recorder => Draw(recorder, isSharp: false));
            CheckSame(expected, painter.Draw(recorder => Draw(recorder, isSharp: true)), 0);

            void Draw(PictureRecorder recorder, bool isSharp)
            {
                recorder.FillEllipse(new(40.3, 10.2, 140, 100), Color.FromLinear(1, 0, 0));
                using (recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 100.2, 100), 30)))
                {
                    using (isSharp ? recorder.SharpEdges() : default)
                    {
                        draw(recorder);
                    }
                    recorder.FillEllipse(new(40.3, 60.2, 90, 70), s_white);
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EffectsInAShape_HaveItsEdges(PainterKind kind)
    {
        // Where the shape is not drawn, nothing of the effect is there, and where it is, the whole of it.
        using var painter = new TestPainter(kind, Width, Height);
        var shape = new RoundedRectF64(new(20.3, 20.7, 110.4, 90.2), 12);
        Action<PictureRecorder>[] draws =
        [
            recorder => recorder.DrawBackdrop(shape, new Backdrop { ColorMatrix = ColorMatrix.CreateSaturation(0) }),
            recorder => recorder.DrawShadow(shape, new Shadow { Color = s_white, IsInner = true, Blur = 60 }),
            recorder => recorder.DrawShadow(shape, new Shadow { Color = s_white, IsInner = true, Spread = 100 }),
            recorder => recorder.DrawShadow(shape, new Shadow { Color = s_white }),
        ];
        var below = Color.FromLinear(0.6, 0.1, 0.1);
        var smoothShape = painter.Draw(recorder => recorder.FillRoundedRect(shape, s_white));
        var sharpShape = DrawSharp(painter, recorder => recorder.FillRoundedRect(shape, s_white));
        for (var i = 0; i < draws.Length; i++)
        {
            var smooth = painter.Draw(recorder => Draw(recorder, draws[i], isSharp: false));
            var sharp = painter.Draw(recorder => Draw(recorder, draws[i], isSharp: true));
            for (var j = 0; j < sharp.Length; j++)
            {
                var coverage = smoothShape[j].W;
                Vector4 empty = below.ToPremultiplied(), whole = coverage > 0.2f ? empty + (smooth[j] - empty) / coverage : default;
                if (sharpShape[j].W == 0 || coverage > 0.2f)
                {
                    Assert.IsLessThan(0.01f, Vector4.Distance(sharpShape[j].W == 0 ? empty : whole, sharp[j]), $"{i}, pixel {j % Width}, {j / Width}: {sharp[j]}, smooth {smooth[j]}, coverage {coverage}");
                }
            }
        }

        void Draw(PictureRecorder recorder, Action<PictureRecorder> draw, bool isSharp)
        {
            recorder.FillRect(new(0, 0, Width, Height), below);
            using (isSharp ? recorder.SharpEdges() : default)
            {
                draw(recorder);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void AFilter_KeepsTheFractionOfThePixelBeforeRounding(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var pixels = DrawSharp(painter, recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { TintColor = Colors.Red }, Matrix3x2F64.CreateTranslation(0, 0.4));
            recorder.FillRect(new(5, 10.1, 30, 20.1), s_white);
        });
        Assert.AreEqual(0f, pixels[10 * Width + 12].W);
        Assert.AreEqual(1f, pixels[12 * Width + 12].X);
        Assert.AreEqual(1f, pixels[20 * Width + 12].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Cpu)]
    [DataRow(PainterKind.Gpu)]
    public void APage_KeepsTheDashesAtTheEdgeOfTheClip(PainterKind kind)
    {
        using var painter = new TestPainter(kind, 384, 256);
        var pattern = new double[4096];
        (pattern[0], pattern[1]) = (4, 12);
        var stroke = new Stroke(2) { Dashes = pattern, Join = LineJoin.Bevel };
        var builder = new PathBuilder().MoveTo(new(368, 8)).LineTo(new(126.99, 8));
        for (var i = 0; i < 4; i++)
        {
            builder.LineTo(new(126.99, i % 2 == 0 ? 248 : 8));
        }
        var path = builder.LineTo(new(40000, 8)).Build();
        var pixels = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(new RectF64(128, 0, 384, 256));
            using var layer = recorder.Layer(0.5);
            using var sharp = recorder.SharpEdges();
            recorder.Stroke(path, stroke, s_white);
        });
        Assert.AreEqual(RenderLimitKinds.Paths, painter.Result.ReducedBy);
        Assert.AreEqual(0.5f, pixels[8 * 384 + 262].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ThePlaceOfALayer_ChangesNoMiddle(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var move in new[] { 130.2, 130.2 - 1.0 / (1 << 20) })
        {
            Check(move, false);
            Check(move, true);
            Check(move, true, new RenderOptions { Background = default(Color), Area = new Rect32(130, 10, 140, 20) });
        }

        void Check(double move, bool hasOther, RenderOptions options = default)
        {
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(0.5);
                using var sharp = recorder.SharpEdges();
                recorder.FillRect(new(0.3, 10, 10.3, 20), s_white, Matrix3x2F64.CreateTranslation(move, 0));
                if (hasOther)
                {
                    recorder.FillRect(new(0, 0, 2, 2), s_white);
                }
            }, options);
            Assert.AreEqual(move < 130.2 ? 0.5f : 0f, pixels[15 * Width + 130].W, $"Move {move}, other rectangle {hasOther}");
            Assert.AreEqual(0.5f, pixels[15 * Width + 131].W);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ARectangleAndATriangle_ShareAnEdgeNearTheMiddle(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var x = Math.BitDecrement(0.5);
        var pixels = DrawSharp(painter, recorder =>
        {
            recorder.FillRect(new(0, 0, x, 12), s_half);
            recorder.Fill(new PathBuilder().AddPolygon(new(x, 0), new(10, 0), new(x, 12)), s_half);
        });
        Assert.AreEqual(0.5f, pixels[0].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AFlatPlane_KeepsTheSharpEdgesOfItsScope(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var expected = DrawSharp(painter, Shapes);
        var actual = DrawSharp(painter, recorder =>
        {
            // Inside a Space, a flat plane without Scale stays a direct Plane child and draws without a page.
            using var space = recorder.Space();
            using var plane = recorder.Plane(Matrix4x4F64.Identity);
            Shapes(recorder);
        });
        CheckSame(expected, actual, 0);

        static void Shapes(PictureRecorder recorder)
        {
            recorder.FillRect(new(9.8, 10.4, 20.7, 45.3), s_white);
            recorder.FillEllipse(new(25.3, 10.2, 60.8, 50.6), s_half);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void APlaneWithPerspective_RoundsOnItsPageButLeavesAPictureSmooth(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var rect = new RectF64(12.3, 14.6, 70.7, 59.4);
        var page = new RectF64(0, 0, 96, 80);
        var picture = Record(recorder =>
        {
            recorder.FillRect(page, Colors.Blue);
            recorder.FillRect(rect, s_white);
        });
        var matrix = Matrix4x4F64.CreateRotationY(0.35) * Matrix4x4F64.CreatePerspective(300) * Matrix4x4F64.CreateTranslation(20, 10, 0);
        var smooth = Draw(false, rect);
        var rounded = Draw(false, SharpEdges.Round(rect));
        Assert.IsTrue(smooth.Zip(rounded).Any(pair => Vector4.Distance(pair.First, pair.Second) > 0.1f));
        CheckSame(rounded, Draw(true, rect), 0);
        CheckSame(smooth, Draw(true, rect, picture), 0);

        Vector4[] Draw(bool sharp, RectF64 shape, Picture? finished = null) => painter.Draw(recorder =>
        {
            using var scope = sharp ? recorder.SharpEdges() : default;
            using var plane = recorder.Plane(matrix, new PlaneOptions { Scale = 1 });
            if (finished is null)
            {
                recorder.FillRect(page, Colors.Blue);
                recorder.FillRect(shape, s_white);
            }
            else
            {
                recorder.Draw(finished); // The renderer can take the background from this picture.
            }
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Layers_HaveSharpShapesInThem(PainterKind kind)
    {
        // A layer in the scope looks like one whose shapes were rounded before. It does not matter which one is in the other.
        using var painter = new TestPainter(kind, Width, Height);
        LayerOptions[] layers =
        [
            new() { Filter = new BlurFilter(6) }, new() { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) },
            new() { Opacity = 0.5 }, new() { Opacity = 0.5, IsSeamless = true }, new() { Blur = 6 }, new() { BlendMode = BlendMode.Multiply }, new() { BlendMode = BlendMode.DestinationIn },
            new() { TintColor = Color.FromLinear(0, 0, 1) }, new() { Opacity = 0.7, IsCutOnce = true }, new(),
        ];
        foreach (var options in layers)
        {
            var rects = new[] { new RectF64(20.3, 20.6, 90.4, 70.2), new RectF64(50.5, 40.5, 130.7, 100.4) };
            var expected = painter.Draw(recorder => Draw(recorder, 0));
            CheckSame(expected, painter.Draw(recorder => Draw(recorder, 1)), 0.001f);
            CheckSame(expected, painter.Draw(recorder => Draw(recorder, 2)), 0.001f);

            void Draw(PictureRecorder recorder, int order)
            {
                recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0.3, 0.8, 0.5));
                using var outer = order == 1 ? recorder.SharpEdges() : default;
                using var layer = recorder.Layer(options);
                using var inner = order == 2 ? recorder.SharpEdges() : default;
                using var clip = recorder.Clip(order == 0 ? new RectF64(0, 0, 100, Height) : new RectF64(-1, -1, 100.4, Height + 9));
                recorder.FillRect(Round(rects[0]), Color.FromLinear(1, 0, 0));
                recorder.FillRect(Round(rects[1]), Color.FromLinear(1, 1, 0, 0.5));

                RectF64 Round(RectF64 rect) => order == 0 ? SharpEdges.Round(rect) : rect;
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TooManyRows_AreALimit(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var path = new PathBuilder().MoveTo(new(0, 0));
        for (var i = 0; i < SharpTileBuilder.MaxCrossings / Height + 1; i++)
        {
            path.LineTo(new(i % 90, i % 2 == 0 ? Height : 0));
        }
        var pixels = DrawSharp(painter, recorder => recorder.Fill(path, s_white));
        Assert.IsTrue(pixels.All(static pixel => pixel == default));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Paths }, painter.Result);

        // Also what is in such a clip is missing.
        pixels = DrawSharp(painter, recorder =>
        {
            using var clip = recorder.Clip(path);
            recorder.FillRect(s_view, s_white);
        });
        Assert.IsTrue(pixels.All(static pixel => pixel == default));
        Assert.AreEqual(new RenderResult { OmittedBy = RenderLimitKinds.Paths }, painter.Result);
        DrawSharp(painter, static recorder => recorder.FillEllipse(s_view, s_white));
        Assert.AreEqual(default, painter.Result);
    }

    private static Vector4[] DrawSharp(TestPainter painter, Action<PictureRecorder> draw) => painter.Draw(recorder =>
    {
        using var scope = recorder.SharpEdges();
        draw(recorder);
    });

    private static Picture Record(Action<PictureRecorder> draw)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return recorder.Finish();
    }

    // Says whether the middle of a pixel can be inside or outside. Where an edge is very close, both is right, because curves are lines for a renderer.
    private static Func<int, int, bool, bool> CreateReference(PathBuilder path, Matrix3x2F64 matrix, FillRule fillRule)
    {
        var recorder = new LineRecorder();
        PathFlattener.Flatten(path, matrix, 0.001, ref recorder);
        var reference = new ReferenceRasterizer();
        foreach (var contour in recorder.Contours)
        {
            reference.AddContour([.. contour.Points]);
        }
        return (x, y, isInside) =>
        {
            for (var i = 0; i < 9; i++)
            {
                var winding = reference.GetWinding(new(x + 0.5 + (i % 3 - 1) * 0.02, y + 0.5 + (i / 3 - 1) * 0.02));
                if ((fillRule == FillRule.EvenOdd ? winding % 2 != 0 : winding != 0) == isInside)
                {
                    return true;
                }
            }
            return false;
        };
    }

    private static GeometryPath CreateStar(RectF64 rect)
    {
        var (center, size) = (rect.Center, new SizeF64(rect.Width / 2, rect.Height / 2));
        return new PathBuilder().AddPolygon([.. Enumerable.Range(0, 5).Select(i => center + new SizeF64(Math.Cos(i * 0.8 * Math.PI) * size.Width, Math.Sin(i * 0.8 * Math.PI) * size.Height))]).Build();
    }

    private static void CheckSame(Vector4[] expected, Vector4[] actual, float error)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Vector4.Abs(actual[i] - expected[i]);
            Assert.IsLessThanOrEqualTo(error, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"Pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
    }
}
