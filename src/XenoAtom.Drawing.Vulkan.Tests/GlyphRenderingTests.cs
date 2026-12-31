using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the glyphs that the GPU draws with the exact coverage of their outlines.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class GlyphRenderingTests
{
    private const int Width = 200;
    private const int Height = 150;

    // One step of a color with 8 bits.
    private const double AreaError = 1 / 255.0;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);

    // TextWeightTests has the correction.
    private static readonly RenderOptions s_exact = new() { TextWeightCorrection = 0, IsSmallTextFitted = false };
    private static readonly RenderOptions s_fitted = new() { TextWeightCorrection = 0 };

    private static readonly (string Font, string Text)[] s_texts =
    [
        (TestFonts.NotoSans, "Hamburgefonstiv 0123456789 (@&%)"),
        (TestFonts.Arabic, "مرحبا بالعالم"),
        (TestFonts.Devanagari, "नमस्ते क्षत्रिय"),
        (TestFonts.Japanese, "日本語の文字"),
    ];

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void Text_IsExact(PainterKind kind, bool isFitted)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(1);
        var textsWithOverlaps = 0;
        for (var i = 0; i < 40; i++)
        {
            var (font, text) = s_texts[i % s_texts.Length];
            var run = CreateRun(font, text, random.Next(6, 40));
            var turn = (i % 6) switch
            {
                0 or 3 => Matrix3x2F64.CreateRotation(random.Next(-3, 3)),
                1 => new Matrix3x2F64(0, -1, 1, 0, 0, 0),
                2 => new Matrix3x2F64(1, 0, 0, -1, 0, 0),
                _ => Matrix3x2F64.Identity,
            };
            var matrix = Matrix3x2F64.CreateScale(random.Next(0.5, 2)) * turn
                         * Matrix3x2F64.CreateTranslation(random.Next(0, Width / 2), random.Next(0, Height / 2));
            textsWithOverlaps += Check(painter, [(run, Color.FromLinear(1, 0.5f, 0.25f, 0.5f), matrix)], $"Text {i}", isFitted) ? 1 : 0;
        }
        Assert.IsInRange(1, 30, textsWithOverlaps);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void EachLook_HasItsOwnPlaces(PainterKind kind)
    {
        // One run with each look in turns, so what is kept for one of them must not show up in another. Along a vertical line, there are four places from top
        // to bottom. In each frame, all glyphs are somewhere else within a pixel.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(5);
        var run = CreateRun(TestFonts.NotoSans, "Ham burg", 14);
        var vertical = new GlyphRun(run.Source, 14, run.Glyphs, [.. run.Positions.ToArray().Select(static (_, i) => new PointF64(0.3, i * 14.4))]) { IsVertical = true };
        var quarter = new Matrix3x2F64(0, 1, -1, 0, 0, 0);
        for (var i = 0; i < 24; i++)
        {
            var isFitted = i % 2 == 0;
            var place = Matrix3x2F64.CreateTranslation(random.Next(20, 40), random.Next(15, 25));
            var recorder = new PictureRecorder();
            var runs = new List<(GlyphRun, Color, Matrix3x2F64, GlyphOptions)>();
            foreach (var options in (GlyphOptions[])[default, new() { IsExact = true }, new() { IsGray = true }])
            {
                place *= Matrix3x2F64.CreateTranslation(random.Next(20, 21), 0);
                runs.Add((vertical, Colors.White, place, options));
                runs.Add((run, Colors.White, quarter * place * Matrix3x2F64.CreateTranslation(80, 0), options));
                runs.Add((run, Colors.White, place * Matrix3x2F64.CreateTranslation(-20, 105 + (runs.Count / 3) * 1.3), options));
            }
            Check(painter, [.. runs], $"Frame {i}", isFitted);
        }
    }

    /// <summary>Gets the glyphs of a run without the run, as they are in the memory of a program.</summary>
    internal static GlyphSpan ToSpan(GlyphRun run) => new(run.Source, run.Size, run.Glyphs, run.Positions, run.Rotations) { IsVertical = run.IsVertical };

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void Spans_LookLikeTheirRuns(PainterKind kind)
    {
        const RandomSceneParts parts = RandomSceneParts.Text | RandomSceneParts.TextLooks | RandomSceneParts.Clips | RandomSceneParts.Gradients | RandomSceneParts.Pictures;
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        var history = new RedrawHistory();
        var used = RandomSceneParts.None;
        for (var seed = 0; seed < 25; seed++)
        {
            var scene = new RandomScene(seed, new(Width, Height), 12, parts);
            Vector4[]? expected = null;
            foreach (var hasSpans in (bool[])[false, true, true, false])
            {
                scene.HasSpans = hasSpans;
                recorder.Clear();
                scene.Record(recorder);
                var pixels = painter.Draw(recorder);
                Assert.AreEqual(default, painter.Result);
                expected ??= pixels;
                for (var i = 0; i < pixels.Length; i++)
                {
                    // An image from the atlas can have another last bit than its edges.
                    var difference = Vector4.Abs(pixels[i] - expected[i]);
                    Assert.IsLessThan(1 / 512f, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"Scene {seed}, spans: {hasSpans}, pixel {i}");
                }

                // Nothing has to be drawn again.
                history.Update(recorder, default);
                var area = history.GetArea(new(Width, Height), 1);
                history.EndFrame(default);
                Assert.IsTrue(ReferenceEquals(pixels, expected) || area.IsEmpty, $"Scene {seed}, spans: {hasSpans}, {area}");
            }
            used |= scene.Used;
        }
        Assert.AreEqual(parts, used & parts);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ExactText_MovesWithoutJumps(PainterKind kind)
    {
        // The middle of the ink moves as far as the text, to 1/32 of a pixel. Without the option, it goes from pixel to pixel.
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "Slow text", 13);
        var (start, largest, largestWithout) = (GetMiddle(0, isExact: true), 0.0, 0.0);
        var startWithout = GetMiddle(0, isExact: false);
        for (var i = 1; i < 40; i++)
        {
            var move = i * 0.0471;
            var (exact, without) = (GetMiddle(move, isExact: true), GetMiddle(move, isExact: false));
            largest = Math.Max(largest, Math.Max(Math.Abs(exact.X - start.X - move), Math.Abs(exact.Y - start.Y - move)));
            largestWithout = Math.Max(largestWithout, Math.Abs(without.Y - startWithout.Y - move));
        }
        Assert.IsLessThan(0.07, largest);
        Assert.IsGreaterThan(0.4, largestWithout);

        PointF64 GetMiddle(double move, bool isExact)
        {
            var pixels = painter.Draw(recorder => recorder.DrawGlyphs(run, Colors.White, new() { IsExact = isExact }, Matrix3x2F64.CreateTranslation(20 + move, 40 + move)), s_exact);
            var (x, y, sum) = (0.0, 0.0, 0.0);
            for (var i = 0; i < pixels.Length; i++)
            {
                (x, y, sum) = (x + pixels[i].W * (i % Width), y + pixels[i].W * (i / Width), sum + pixels[i].W);
            }
            return new(x / sum, y / sum);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TurnedGlyphs_AreTheirTurnedOutlines(PainterKind kind)
    {
        // Also the glyphs beside a turned one are exact: not at a quarter of a pixel, and not fitted.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(11);
        var textsWithOverlaps = 0;
        for (var i = 0; i < 40; i++)
        {
            var (font, text) = s_texts[i % s_texts.Length];
            var run = Turn(CreateRun(font, text, i % 7 == 0 ? random.Next(65, 90) : random.Next(6, 40)), j => (i % 5) switch
            {
                0 => j == 1 ? Math.PI : 0,
                1 => (j + 1) * Math.PI / 2,
                _ => random.Next(-4, 4),
            });
            var turn = (i % 3) switch
            {
                0 => Matrix3x2F64.CreateRotation(random.Next(-3, 3)),
                1 => new Matrix3x2F64(1.5, 0.3, 0.2, -0.75, 0, 0),
                _ => Matrix3x2F64.Identity,
            };
            var matrix = turn * Matrix3x2F64.CreateTranslation(random.Next(20, Width / 2), random.Next(20, Height - 20));
            textsWithOverlaps += Check(painter, [(run, Color.FromLinear(1, 0.5f, 0.25f, 0.5f), matrix)], $"Text {i}", isFitted: i % 2 == 0) ? 1 : 0;
        }
        Assert.IsInRange(1, 30, textsWithOverlaps);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void GlyphWithARotationThatIsNaN_IsNotDrawn(PainterKind kind)
    {
        var turned = Turn(CreateRun(TestFonts.NotoSans, "HHH", 40), j => j == 1 ? double.NaN : 0.5);
        var pixels = Draw(turned);
        CollectionAssert.AreEqual(Draw(turned.Slice(0, 1), turned.Slice(2, 1)), pixels);
        Assert.IsTrue(pixels.Any(pixel => pixel.W > 0.9f));

        // Each picture is the first one of its renderer: the next one would take the glyphs from the atlas, which can change the last bit of a number.
        Vector4[] Draw(params ReadOnlySpan<GlyphRun> runs)
        {
            using var painter = new TestPainter(kind, Width, Height);
            var recorder = new PictureRecorder();
            foreach (var run in runs)
            {
                recorder.DrawGlyphs(run, Colors.White, Matrix3x2F64.CreateTranslation(20, 50));
            }
            return painter.Draw(recorder, s_exact);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ASliceWithoutATurnedGlyph_IsLikeATextThatIsNotTurned(PainterKind kind)
    {
        // A small letter is an image at a rounded place. Beside one that is turned, it has its outline at the exact place.
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "Hello", 13);
        var (matrix, options) = (Matrix3x2F64.CreateTranslation(20.1, 50.3), new RenderOptions());
        var expected = painter.Draw(recorder => recorder.DrawGlyphs(run.Slice(0, 4), Colors.White, matrix), options);
        var turned = Turn(run, j => j == 4 ? 0.5 : 0);
        CollectionAssert.AreEqual(expected, painter.Draw(recorder => recorder.DrawGlyphs(turned.Slice(0, 4), Colors.White, matrix), options));
        CollectionAssert.AreNotEqual(expected, painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(new RectF64(0, 0, matrix.M31 + run.Positions[4].X, Height));
            recorder.DrawGlyphs(turned, Colors.White, matrix);
        }, options));
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Curves_AreFine_AndDoNotJump(PainterKind kind)
    {
        // Up to 64 pixels, the images of glyphs are seen, and above their tiles. Both are compared with curves that have nearly no error.
        using var painter = new TestPainter(kind, Width, Height);
        Vector4[]? last = null;
        foreach (var size in (double[])[14, 32, 64, 64.0001, 64.0002, 100, 128])
        {
            // At whole pixels, which nobody has to round, and apart from each other.
            var letters = CreateRun(TestFonts.NotoSans, size > 65 ? "Se" : "Sao", size);
            var run = new GlyphRun(letters.Source, size, letters.Glyphs, [.. Enumerable.Range(0, letters.Count).Select(i => new PointF64(i * Math.Floor(size * 0.75), 0))]);
            var recorder = new PictureRecorder();
            var matrix = Matrix3x2F64.CreateTranslation(5, 110);
            recorder.DrawGlyphs(run, Colors.White, matrix);
            for (var frame = 0; frame < 2; frame++)
            {
                var pixels = painter.Draw(recorder, s_exact);
                var expected = new double[pixels.Length];
                for (var i = 0; i < run.Count; i++)
                {
                    var coverage = Flatten(run, i, matrix, tolerance: 0.001).ToRasterizer().Rasterize(s_view, FillRule.NonZero);
                    for (var j = 0; j < expected.Length; j++)
                    {
                        expected[j] = Math.Max(expected[j], coverage[j % Width, j / Width]);
                    }
                }

                // A line of a curve can cut a pixel along its diagonal, which is longer than its side.
                var error = 0.05 * Math.Max(size / 64, 1) * Math.Sqrt(2) + AreaError;
                for (var i = 0; i < pixels.Length; i++)
                {
                    CheckPixel(new((float)expected[i]), pixels[i], error, $"Size {size}, frame {frame}", i);
                }
                if (size is > 63 and < 65)
                {
                    for (var i = 0; last is not null && i < pixels.Length; i++)
                    {
                        CheckPixel(last[i], pixels[i], 2 * AreaError, $"Size {size} after the one before, frame {frame}", i);
                    }
                    last = pixels;
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TextThatComesBack_IsTheSame(PainterKind kind)
    {
        // The first frame makes the images, and the others find them, also at another place.
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "The same text again", 18);
        for (var frame = 0; frame < 5; frame++)
        {
            Check(painter, [(run, Colors.White, Matrix3x2F64.CreateTranslation(5.25 + frame * 3, 20.5 + frame * 7))], $"Frame {frame}");
        }
        Assert.AreNotEqual(0, painter.Renderer?.AtlasTaken);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void GlyphsOnTopOfEachOther_AreDrawnInTheirOrder(PainterKind kind)
    {
        // Large ones, with pixels that are completely inside, also in another run below them.
        using var painter = new TestPainter(kind, Width, Height);
        var font = new Font(FontFace.Load(TestFonts.GetPath(TestFonts.NotoSans)), 140);
        var glyph = CreateRun(font, "H").Glyphs[0];
        var run = new GlyphRun(CreateRun(font, "H").Source, 140, [glyph, glyph, glyph], [new(0.5, 120), new(30, 125.25), new(60, 110)]);
        var other = CreateRun(font, "O");
        foreach (var alpha in (float[])[1, 0.5f])
        {
            Check(painter, [(other, Color.FromLinear(0, 1, 0, alpha), Matrix3x2F64.Identity), (run, Color.FromLinear(1, 0, 0, alpha), Matrix3x2F64.Identity),
                (other, Color.FromLinear(0, 0, 1, alpha), Matrix3x2F64.CreateTranslation(50, 0))], $"Alpha {alpha}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void Gradient_GoesOverTheWholeRun(PainterKind kind, bool isTurned)
    {
        // It does not turn with a glyph.
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "MMMMMMM", 20);
        run = isTurned ? Turn(run, i => i * 0.7 - 1) : run;
        var matrix = Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(3, 4);
        var gradient = new LinearGradient(new(0, 0), new(120, 0), Color.FromLinear(1, 0, 0), Color.FromLinear(0, 0, 1)) { Interpolation = ColorSpace.Linear };
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(run, gradient, matrix);
        var pixels = painter.Draw(recorder, s_exact);
        var expected = DrawReference([(run, Colors.White, matrix, default)]);
        for (var i = 0; i < pixels.Length; i++)
        {
            var place = (float)Math.Clamp((i % Width + 0.5 - 3) / 1.5 / 120, 0, 1);
            CheckPixel(new Vector4(1 - place, 0, place, 1) * expected[i].W, pixels[i], 0.005, "Gradient", i);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Image_GoesOverTheWholeRun(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "MMMMMMM", 20);
        var matrix = Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(3, 4);
        var bands = new Bitmap(new(4, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 0, 255]);
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(run, new ImagePattern(bands) { Transform = Matrix3x2F64.CreateScale(30), Filter = ImageFilter.Nearest }, matrix);
        var expected = DrawReference([(run, Colors.White, matrix, default)]);
        for (var frame = 0; frame < 3; frame++)
        {
            var pixels = painter.Draw(recorder, s_exact);
            for (var i = 0; i < pixels.Length; i++)
            {
                var color = Math.Clamp((int)Math.Floor((i % Width + 0.5 - 3) / 1.5 / 30), 0, 3) switch
                {
                    0 => new Vector4(1, 0, 0, 1),
                    1 => new Vector4(0, 1, 0, 1),
                    2 => new Vector4(0, 0, 1, 1),
                    _ => new Vector4(1, 1, 0, 1),
                };
                CheckPixel(color * expected[i].W, pixels[i], 0.005, $"Frame {frame}", i);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SmallLetters_HaveSharpTops(PainterKind kind)
    {
        // A u of 6.432 pixels, whose first two rows are the same: only its stems.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(CreateRun(TestFonts.NotoSans, "u", 12), Colors.White, Matrix3x2F64.CreateTranslation(5, 20));
        Assert.IsTrue(default(RenderOptions).IsSmallTextFitted);
        for (var frame = 0; frame < 6; frame++)
        {
            // The run is the same, and the option is another one in each frame.
            var isFitted = frame % 2 == 0;
            var pixels = painter.Draw(recorder, isFitted ? s_fitted : s_exact);
            var rows = Enumerable.Range(0, Height).Select(y => pixels.AsSpan(y * Width, Width).ToArray().Sum(pixel => pixel.X)).ToArray();
            var top = Array.FindIndex(rows, row => row > 0);

            // Without the option, its curve also goes a little below the baseline.
            Assert.AreEqual(isFitted ? 7 : 8, Array.FindLastIndex(rows, row => row > 0) - top + 1);
            Assert.AreEqual(isFitted ? 1 : 0.432, rows[top] / rows[top + 1], 0.01);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    [DataRow(PainterKind.Gpu, false, true)]
    [DataRow(PainterKind.Cpu, false, true)]
    public void Clip_CutsGlyphs(PainterKind kind, bool isFitted, bool isTurned = false)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "Hamburgefonstiv", isFitted ? 14 : 20);
        run = isTurned ? Turn(run, i => i * 0.4) : run;
        var matrix = Matrix3x2F64.CreateTranslation(5, isFitted ? 14 : 10);
        var clip = new RectF64(20.25, 22.5, 90.75, 30.25);
        var recorder = new PictureRecorder();
        using (recorder.Clip(clip))
        {
            recorder.DrawGlyphs(run, Colors.White, matrix);
        }

        for (var frame = 0; frame < 3; frame++)
        {
            var pixels = painter.Draw(recorder, isFitted ? s_fitted : s_exact);
            CheckPixels(DrawCutReference(run, matrix, clip, isFitted), pixels, $"Frame {frame}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, 0, 1 << 29)]
    [DataRow(PainterKind.Cpu, 0, 1 << 29)]
    [DataRow(PainterKind.Gpu, 3000, 0)]
    [DataRow(PainterKind.Cpu, 3000, 0)]
    public void DistantGlyphOrigin_DoesNotMoveOrHideVisibleInk(PainterKind kind, int bearing, int translation)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var bounds = new RectF64(bearing, 0, bearing + 8, 8);
        var font = new WrongSource(bounds, new PathBuilder().AddRect(bounds).Build());
        var run = new GlyphRun(font, 1, [0], [new(translation - bearing + 10.0625, 20.25)]);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 20, 18, 28), Colors.White);
        var expected = painter.Draw(recorder, s_exact);
        recorder.Clear();
        recorder.DrawGlyphs(run, Colors.White, Matrix3x2F64.CreateTranslation(-translation, 0));
        for (var frame = 0; frame < 3; frame++)
        {
            CollectionAssert.AreEqual(expected, painter.Draw(recorder, s_exact));
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void PathClip_CutsGlyphs(PainterKind kind, bool isFitted)
    {
        // A path with a rectangle, and with another one far away, or it would be a clip without tiles. Letters that it does not cut are images.
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "Hamburgefonstiv", isFitted ? 14 : 20);
        var matrix = Matrix3x2F64.CreateTranslation(5, 16);
        var clip = new RectF64(20.25, 2.5, 90.75, 60.25);
        var recorder = new PictureRecorder();
        using (recorder.Clip(new PathBuilder().AddRect(clip).AddRect(new(150, 120, 180, 140)).Build()))
        {
            recorder.DrawGlyphs(run, Colors.White, matrix);
        }

        var expected = DrawCutReference(run, matrix, clip, isFitted);
        for (var frame = 0; frame < 3; frame++)
        {
            var pixels = painter.Draw(recorder, isFitted ? s_fitted : s_exact);
            for (var i = 0; i < pixels.Length; i++)
            {
                // Where the sides of the clip meet the edges of letters, samples decide.
                CheckPixel(expected[i], pixels[i], i % Width is 20 or 90 ? 0.15 : AreaError, $"Frame {frame}", i);
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Gpu, true)]
    [DataRow(PainterKind.Cpu, true)]
    public void Clip_SeesTheRoundedPosition(PainterKind kind, bool nested)
    {
        // The square ends at 20.5, above the clip, but on the screen at 21.
        using var painter = new TestPainter(kind, Width, Height);
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build());
        var run = new GlyphRun(font, 10, [1], [new(5, 20.5)]);
        var recorder = new PictureRecorder();
        if (nested)
        {
            recorder.DrawGlyphs(run, Colors.White);
            var picture = recorder.Finish();
            using (recorder.Clip(new RectF64(0, 20.75, Width, Height)))
            {
                recorder.Draw(picture);
            }
        }
        else
        {
            using (recorder.Clip(new RectF64(0, 20.75, Width, Height)))
            {
                recorder.DrawGlyphs(run, Colors.White);
            }
        }
        var pixels = painter.Draw(recorder, s_exact);
        Assert.AreEqual(0.25f, pixels[20 * Width + 10].W, 1 / 255f);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SourceThatIsWrong_DoesNoHarm(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var square = new PathBuilder().AddRect(new(-100, -100, 100, 100)).Build();
        var random = new RandomNumbers(5);
        for (var i = 0; i < 200; i++)
        {
            // The outline is not where the bounds say, and both have numbers of all kinds.
            var bounds = i % 4 == 0 ? new RectF64(0, 0, 1, 1) : new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
            var outline = i % 2 == 0 ? square : new PathBuilder().AddPolygon(Next(), Next(), Next(), Next()).Build();
            var run = new GlyphRun(new WrongSource(bounds, outline), i % 3 == 0 ? 20 : Math.Abs(random.NextFinite()) + 1e-9, [0, 1, uint.MaxValue], [new(50, 50), Next(), new(double.NaN, 0)],
                i % 5 == 0 ? [new(random.NextAny()), GlyphRotation.FromDirection(new(random.NextAny(), random.NextAny())), default] : []);
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(run, Colors.White);
            recorder.DrawGlyphs(run, Colors.White, new Matrix3x2F64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny()));
            var pixels = painter.Draw(recorder, s_exact);
            Assert.IsTrue(pixels.All(pixel => pixel.X is >= 0 and <= 1), $"Source {i}");
        }

        PointF64 Next() => new(random.NextAny(), random.NextAny());
    }

    [TestMethod]
    public void SourceThatReportsFailure_DoesNotDrawAnUnfinishedOutline()
    {
        var bounds = new RectF64(0, 0, 1, 1);
        var source = new WrongSource(bounds, new PathBuilder().AddRect(bounds).Build(), hasOutline: false);
        var batch = new TileBatch();
        var job = batch.Add(source, 0, Matrix3x2F64.CreateScale(20), s_view);
        batch.Run();
        var result = batch.GetResult(job);
        Assert.IsTrue(result.Tiles.IsEmpty && result.Spans.IsEmpty);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFailedFilter_DoesNotLeaveStepsInTheNextFrame(bool hasGraph)
    {
        var recorder = new PictureRecorder();
        using (recorder.Layer(hasGraph ? new LayerOptions { Filter = new BlurFilter(3) } : new LayerOptions { Blur = 3 }))
        {
            recorder.DrawGlyphs(new(new WrongHeight(), 12, [1], [new(30, 30)]), Colors.White);
        }
        var cache = new TileCache(new());
        var builder = new FrameBuilder(cache);
        var area = new Rect32(25, 20, 40, 35);
        Assert.ThrowsExactly<NotSupportedException>(() => builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, false,
            text: new(1, new(SubpixelOrder.None, true)), area: area));
        cache.Clear();
        recorder.Clear();
        builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, false, area: area);
        Assert.AreEqual(0, Steps(builder).Count);
        Assert.AreEqual(0, PlanCount(builder));

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_planCount")]
        static extern ref int PlanCount(FrameBuilder builder);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_steps")]
        static extern ref XenoAtom.Collections.UnsafeList<FilterStep> Steps(FrameBuilder builder);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SourceThatThrows_LeavesTheRendererAsItWas(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var run = CreateRun(TestFonts.NotoSans, "Before", 20);
        Check(painter, [(run, Colors.White, Matrix3x2F64.Identity)], "Before");
        var recorder = new PictureRecorder();
        recorder.DrawGlyphs(new GlyphRun(new WrongSource(new(0, 0, 1, 1), null), 20, [0], [new(50, 50)]), Colors.White);
        painter.CheckThrows<NotSupportedException>(recorder, s_exact);
        Check(painter, [(run, Colors.White, Matrix3x2F64.Identity)], "After");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SourceThatThrowsDuringSetup_DoesNotKeepOtherFonts(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var source = Draw(painter);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.IsFalse(source.IsAlive);
        GC.KeepAlive(painter);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Draw(TestPainter painter)
        {
            var source = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 1000, 1000)).Build());
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(new(source, 12, [1], [new(10, 30)]), Colors.White);
            recorder.DrawGlyphs(new(new WrongHeight(), 12, [1], [new(30, 30)]), Colors.White);
            painter.CheckThrows<NotSupportedException>(recorder, s_fitted);
            return new(source);
        }
    }

    private sealed class WrongHeight : GlyphSource
    {
        public override double XHeightEm => throw new NotSupportedException();

        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => new(0, -1, 1, 0);

        public override bool TryGetOutline(uint glyph, PathBuilder builder) => false;
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void Renderer_DoesNotKeepTheFont(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var source = Draw(painter);
        for (var i = 0; i < 10 && source.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(source.IsAlive);
        GC.KeepAlive(painter);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Draw(TestPainter painter)
        {
            var source = new WrongSource(new(0, 0, 1, 1), new PathBuilder().AddEllipse(new(0, 0, 1, 1)).Build());
            var recorder = new PictureRecorder();
            recorder.DrawGlyphs(new GlyphRun(source, 20, [0], [new(50, 50)]), Colors.White);
            for (var frame = 0; frame < 3; frame++)
            {
                painter.Draw(recorder, s_exact);
            }
            return new(source);
        }
    }

    internal static GlyphRun CreateRun(string font, string text, double size) => CreateRun(new Font(FontFace.Load(TestFonts.GetPath(font)), size), text);

    private static GlyphRun CreateRun(Font font, string text)
    {
        using var builder = new TextLayoutBuilder(FontCollection.Empty);
        return builder.Append(text, new TextStyle(font)).Build().Runs[0].Glyphs!;
    }

    /// <summary>Turns each glyph of a run by an angle.</summary>
    internal static GlyphRun Turn(GlyphRun run, Func<int, double> getAngle)
        => new(run.Source, run.Size, run.Glyphs, run.Positions, [.. Enumerable.Range(0, run.Count).Select(i => new GlyphRotation(getAngle(i)))]);

    // Returns whether contours of a glyph overlap. There, 16 samples decide.
    private static bool Check(TestPainter painter, (GlyphRun Run, Color Color, Matrix3x2F64 Matrix)[] runs, string message, bool isFitted = false)
        => Check(painter, [.. runs.Select(static run => (run.Run, run.Color, run.Matrix, default(GlyphOptions)))], message, isFitted);

    private static bool Check(TestPainter painter, (GlyphRun Run, Color Color, Matrix3x2F64 Matrix, GlyphOptions Options)[] runs, string message, bool isFitted = false)
    {
        var recorder = new PictureRecorder();
        foreach (var (run, color, matrix, options) in runs)
        {
            recorder.DrawGlyphs(run, color, options, matrix);
        }
        var pixels = painter.Draw(recorder, isFitted ? s_fitted : s_exact);
        var expected = DrawReference(runs, FillRule.NonZero, isFitted);
        var hasOverlaps = !expected.SequenceEqual(DrawReference(runs, FillRule.EvenOdd, isFitted));
        CheckPixels(expected, pixels, message, hasOverlaps, painter.Error);
        return hasOverlaps;
    }

    // One glyph over the other, each with its exact coverage.
    private static Vector4[] DrawReference((GlyphRun Run, Color Color, Matrix3x2F64 Matrix, GlyphOptions Options)[] runs, FillRule fillRule = FillRule.NonZero, bool isFitted = false)
    {
        var pixels = new Vector4[Width * Height];
        foreach (var (run, color, matrix, options) in runs)
        {
            for (var i = 0; i < run.Count; i++)
            {
                var coverage = Flatten(run, i, matrix, isFitted: isFitted, isExact: options.IsExact).ToRasterizer().Rasterize(s_view, fillRule);
                for (var j = 0; j < pixels.Length; j++)
                {
                    var source = color.ToPremultiplied() * (float)coverage[j % Width, j / Width];
                    pixels[j] = source + pixels[j] * (1 - source.W);
                }
            }
        }
        return pixels;
    }

    // The sides of the clip are at quarters of a pixel. So each pixel has 16 parts that are completely visible or not at all.
    private static Vector4[] DrawCutReference(GlyphRun run, in Matrix3x2F64 matrix, RectF64 clip, bool isFitted)
    {
        const int parts = 4;
        var pixels = new Vector4[Width * Height];
        for (var i = 0; i < run.Count; i++)
        {
            var coverage = Flatten(run, i, matrix, parts, isFitted: isFitted).ToRasterizer().Rasterize(new(0, 0, Width * parts, Height * parts), FillRule.NonZero);
            var sums = new double[pixels.Length];
            for (var y = (int)(clip.Top * parts); y < clip.Bottom * parts; y++)
            {
                for (var x = (int)(clip.Left * parts); x < clip.Right * parts; x++)
                {
                    sums[y / parts * Width + x / parts] += coverage[x, y] / (parts * parts);
                }
            }
            for (var j = 0; j < pixels.Length; j++)
            {
                pixels[j] = new Vector4((float)sums[j]) + pixels[j] * (1 - (float)sums[j]);
            }
        }
        return pixels;
    }

    // The renderer rounds the position of a small glyph that is not turned, also not by its run. The outline can be moved after that, by parts of a pixel.
    internal static LineRecorder Flatten(GlyphRun run, int index, in Matrix3x2F64 matrix, int parts = 1, double shift = 0, bool isFitted = false, bool isExact = false, double? tolerance = null)
    {
        var builder = new PathBuilder();
        run.Source.TryGetOutline(run.Glyphs[index], builder);
        var isTurned = !run.Rotations.IsEmpty;
        var fitted = new PathBuilder();
        if (isFitted && !isTurned && !isExact && !run.IsVertical && matrix is { M12: 0, M21: 0 } && new GlyphFit(run.Source, run.Size * matrix.M22).TryFit(builder, fitted))
        {
            builder = fitted;
        }
        var position = matrix.Transform(run.Positions[index]);
        if (!isTurned && matrix.IsAxisAligned && run.Size * Math.Max(Math.Abs(matrix.M11), Math.Abs(matrix.M12)) <= 64)
        {
            // The place of the run comes first, to 1/4096 of a pixel. This can decide where a glyph goes that is nearly between two places.
            const double unitsPerPixel = 4096;
            position += new SizeF64(Math.Round(matrix.M31 * unitsPerPixel) / unitsPerPixel - matrix.M31, Math.Round(matrix.M32 * unitsPerPixel) / unitsPerPixel - matrix.M32);
            var steps = isExact ? new PointF64(16, 16) : (matrix.M12 == 0) != run.IsVertical ? new(4, 1) : new(1, 4);
            position = new(Math.Floor(position.X * steps.X + 0.5) / steps.X, Math.Floor(position.Y * steps.Y + 0.5) / steps.Y);
        }
        var lines = new LineRecorder();
        var (sin, cos) = isTurned ? (run.Rotations[index].Sin, run.Rotations[index].Cos) : (0, 1);
        var toPixels = new Matrix3x2F64(cos, sin, -sin, cos, 0, 0) * new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0) * Matrix3x2F64.CreateScale(run.Size);
        PathFlattener.Flatten(builder, toPixels * Matrix3x2F64.CreateTranslation(position.X + shift, position.Y) * Matrix3x2F64.CreateScale(parts),
            (tolerance ?? PathTiler.GetGlyphTolerance(toPixels)) * parts, ref lines);
        return lines;
    }

    // The error of the painter comes on top, because it rounds the colors of an area that is rounded too.
    private static void CheckPixels(Vector4[] expected, Vector4[] actual, string message, bool hasOverlaps = false, double painterError = 0)
    {
        var differences = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            CheckPixel(expected[i], actual[i], hasOverlaps ? 0.17 : AreaError + painterError, message, i);
            differences += Math.Abs(expected[i].W - actual[i].W) > AreaError + painterError ? 1 : 0;
        }
        Assert.IsLessThanOrEqualTo(expected.Length / 300, differences, message);
    }

    private static void CheckPixel(Vector4 expected, Vector4 actual, double error, string message, int index)
    {
        var difference = Vector4.Abs(expected - actual);
        Assert.IsLessThanOrEqualTo(error, Math.Max(Math.Max(difference.X, difference.Y), Math.Max(difference.Z, difference.W)), $"{message}, pixel {index % Width}, {index / Width}: {actual} instead of {expected}");
    }

    /// <summary>A source that says something else than it draws, or throws.</summary>
    private sealed class WrongSource(RectF64 bounds, GeometryPath? outline, bool hasOutline = true) : GlyphSource
    {
        public override GlyphKind GetKind(uint glyph) => GlyphKind.Outline;

        public override RectF64 GetBounds(uint glyph) => bounds;

        public override bool TryGetOutline(uint glyph, PathBuilder builder)
        {
            builder.AddPath(outline ?? throw new NotSupportedException());
            return hasOutline;
        }
    }
}
