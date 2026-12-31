using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with a <see cref="LayerOptions.Filter"/>, against the formulas of the specification with <see cref="double"/>.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class FilterGraphRenderingTests
{
    private const int Width = 120;
    private const int Height = 90;

    // What the reference knows around the target: no graph of these tests reaches farther.
    private const int Margin = 110;

    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    // How much light can be missing in the pixels of a content, where a small part of a shape is in them.
    private const double RoundedLight = 1e-4;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void StepsWithoutABlur_GiveTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(11);
        var error = GetLargestError(kind, space, 60, random, _ => RandomFilters.Create(() => random.Next(0, 1), 5, maxBlur: 0, maxOffset: 12), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(Step, error, text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void StepsWithBlurs_AreCloseToTheReference(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(12);
        var error = GetLargestError(kind, space, 60, random, _ => RandomFilters.Create(() => random.Next(0, 1), 4, maxBlur: 16, maxOffset: 10), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(3 * Step, error, text); // The blur is only close to the exact one, and a matrix can make that larger
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void GraphsWithoutABlur_GiveTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(17);
        var error = GetLargestError(kind, space, 120, random, scale => RandomFilters.CreateGraph(() => random.Next(0, 1), 8, maxBlur: 0, maxOffset: 12, GetView(scale), scale), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(2 * Step, error, text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void GraphsWithBlurs_AreCloseToTheReference(PainterKind kind, BlendSpace space)
    {
        var random = new RandomNumbers(18);
        var error = GetLargestError(kind, space, 120, random, scale => RandomFilters.CreateGraph(() => random.Next(0, 1), 5, maxBlur: 8, maxOffset: 6, GetView(scale), scale), out var text);
        TestContext.WriteLine(text);
        Assert.IsLessThan(4 * Step, error, text);
    }

    /// <summary>Each step that reads neighbors, or makes a picture of its own, with random numbers and one other step before it at most.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void RareSteps_GiveTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        var failures = new List<string>();
        foreach (var step in Enum.GetValues<RareStep>())
        {
            var random = new RandomNumbers(24 + (int)step);
            var error = GetLargestError(kind, space, 40, random, CreateFilter, out var text);
            TestContext.WriteLine($"{step}: {text}");
            if (!(error < 2 * Step))
            {
                failures.Add($"{step}: {text}");
            }

            LayerFilter CreateFilter(SizeF64 scale)
            {
                // Two regions that do not touch each other leave nothing, also if both show a part of the same pixel. The reference only knows whole pixels, so an area
                // and the region after it end between two of them.
                var (view, isBetweenPixels) = (GetView(scale), random.NextInt(2) == 0);
                return RandomFilters.CreateRare(() => random.Next(0, 1), step, NextInput, NextRegion, NextSpace(), random.Next(0, 1) < 0.5 ? null : NextRegion(), view);

                LayerFilter NextInput() => random.NextInt(4) switch
                {
                    0 or 3 when isBetweenPixels => new CropFilter(NextRegion()),
                    1 => new ColorMatrixFilter(ColorMatrix.CreateHueRotationDegrees(random.Next(0, 360))) { BlendSpace = NextSpace() },
                    _ => LayerFilter.Source,
                };

                RectF64 NextRegion()
                {
                    var (left, top) = (random.Next(-0.1, 0.6) * view.Width, random.Next(-0.1, 0.6) * view.Height);
                    RectF64 region = new(left, top, left + random.Next(5, 90), top + random.Next(5, 70));
                    return isBetweenPixels ? new(Round(region.Left, scale.Width), Round(region.Top, scale.Height), Round(region.Right, scale.Width), Round(region.Bottom, scale.Height)) : region;
                }

                static double Round(double place, double scale) => Math.Round(place * scale) / scale;
            }

            BlendSpace? NextSpace() => random.NextInt(3) switch { 0 => BlendSpace.Linear, 1 => BlendSpace.EncodedSrgb, _ => null };
        }
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    /// <summary>As in browsers, the bias is added to numbers that are multiplied by the alpha, but it is not multiplied by it. The formula of SVG does that too.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheBias_IsNotMultipliedByTheAlpha(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var preservesAlpha in (bool[])[false, true])
        {
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = new ConvolutionFilter(1, 1, 1) { Bias = 0.2, PreservesAlpha = preservesAlpha, Region = new(0, 0, 40, 40), BlendSpace = BlendSpace.Linear } });
                recorder.FillRect(new(0, 0, 20, 40), Color.FromLinear(0.8f, 0.2f, 0, 0.5));
            });
            Check(preservesAlpha ? new(0.5f, 0.2f, 0.1f, 0.5f) : new(0.6f, 0.3f, 0.2f, 0.7f), pixels[10 * Width + 10]);
            Check(preservesAlpha ? default : new(0.2f), pixels[10 * Width + 30]);
            Check(default, pixels[10 * Width + 50]);

            void Check(Vector4 expected, Vector4 actual) => Assert.IsLessThan(0.002f, Vector4.Distance(expected, actual), $"{preservesAlpha}: {actual} instead of {expected}");
        }
    }

    /// <summary>A device that lets a shader read only one texture draws the same pixels.</summary>
    [TestMethod]
    public void RareSteps_AreTheSameWithOneTexture()
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        using var small = new TestPainter(PainterKind.Gpu, Width, Height, maxTextures: 1);
        var area = new RectF64(5, 5, 100, 80);
        foreach (var step in Enum.GetValues<RareStep>())
        {
            var random = new RandomNumbers(7 + (int)step);
            var content = LayerFilterRenderingTests.CreateContent(random);
            for (var i = 0; i < 4; i++)
            {
                var filter = RandomFilters.CreateRare(() => random.Next(0, 1), step, static () => LayerFilter.Source, () => area, BlendSpace.EncodedSrgb, region: null, area);
                CollectionAssert.AreEqual(Draw(painter), Draw(small), $"{filter}");

                Vector4[] Draw(TestPainter painter) => painter.Draw(recorder =>
                {
                    using var layer = recorder.Layer(new LayerOptions { Filter = filter });
                    recorder.Draw(content);
                });
            }
        }
    }

    /// <summary>Each cell is above the one beside it, with all of them having other colors and another alpha.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void EachMode_GivesTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        var worst = "";
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            foreach (var other in (BlendSpace[])[BlendSpace.Linear, BlendSpace.EncodedSrgb])
            {
                var filter = new BlendFilter(mode, new OffsetFilter(new(-Cell, 0)) { Input = new OffsetFilter(new(0, Cell)) }) { BlendSpace = other };
                Check(filter, 1.5);
            }
        }
        Check(new ArithmeticFilter(0.5, 0.25, 0.75, -0.1, new OffsetFilter(new(-Cell, 0))), 1.5);
        Check(new ArithmeticFilter(-1, 1, 1, 0, new OffsetFilter(new(-Cell, 0))) { BlendSpace = BlendSpace.EncodedSrgb }, 1.5);
        Check(new ArithmeticFilter(0, 2, -1, 0.2, new OffsetFilter(new(-Cell, 0))) { Region = new(0, 0, Width, Height) }, 1.5);

        void Check(LayerFilter filter, double steps)
        {
            var error = GetLargestError(kind, space, 1, new(19), _ => filter, out worst, CreateCells);
            TestContext.WriteLine(worst);
            Assert.IsLessThan(steps * Step, error, worst);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void EachCurve_GivesTheNumbersOfTheSpecification(PainterKind kind, BlendSpace space)
    {
        ColorCurve[] curves =
        [
            default, ColorCurve.CreateLine(1.5, -0.1), ColorCurve.CreateLine(-0.8, 0.9), ColorCurve.CreatePower(1, 2.2, 0), ColorCurve.CreatePower(0.8, 0.45, 0.1), ColorCurve.CreatePower(0.02, -1, 0),
            ColorCurve.CreateTable(0, 0.8, 0.3, 1), ColorCurve.CreateTable(0.4), ColorCurve.CreateSteps(0.1, 0.6, 0.3, 0.9, 0.5), ColorCurve.CreateSteps(0, 1), ColorCurve.CreateTable([.. Enumerable.Range(0, 256).Select(static i => Math.Sqrt(i / 255.0))]),
            ColorCurve.CreateSteps([.. Enumerable.Range(0, ColorCurve.MaxValueCount).Select(static i => 1 - i / (ColorCurve.MaxValueCount - 1.0))]),
        ];
        for (var i = 0; i < curves.Length; i++)
        {
            foreach (var other in (BlendSpace[])[BlendSpace.Linear, BlendSpace.EncodedSrgb])
            {
                var next = curves[(i + 1) % curves.Length];
                Check(new ColorCurveFilter { Red = curves[i], Green = next, Blue = curves[(i + 2) % curves.Length], BlendSpace = other }, $"{i}");
                Check(new ColorCurveFilter { Red = curves[i], Alpha = next, BlendSpace = other, Region = new(0, 0, Width, Height) }, $"{i}, alpha");
            }
        }

        void Check(LayerFilter filter, string name)
        {
            var error = GetLargestError(kind, space, 1, new(20), _ => filter, out var text, CreateCells);
            TestContext.WriteLine($"{name}: {text}");
            Assert.IsLessThan(2 * Step, error, $"{name}: {text}");
        }
    }

    // Numbers that are far from the places where the curves jump, and some at the ends.
    private const int Cell = 10;

    private static Picture CreateCells(RandomNumbers random)
    {
        var recorder = new PictureRecorder();
        for (var y = 0; y < Height; y += Cell)
        {
            for (var x = 0; x < Width; x += Cell)
            {
                var color = random.NextInt(12) switch
                {
                    0 => Colors.White,
                    1 => Colors.Black,
                    2 => Colors.Transparent,
                    _ => Color.FromSrgb(NextByte(), NextByte(), NextByte(), random.NextInt(3) == 0 ? (byte)255 : NextByte()),
                };
                recorder.FillRect(new(x, y, x + Cell, y + Cell), color);
            }
        }
        return recorder.Finish();

        byte NextByte() => (byte)(3 + 10 * random.NextInt(25));
    }

    /// <summary>The result of the steps says what can be seen: also in a layer that draws nothing, or nothing that they need.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AColorOfAStep_NeedsNothingInTheLayer(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        RectF64 place = new(20, 10, 60, 50), nearby = new(150, 10, 190, 50);
        var flood = new FloodFilter(Colors.Red) { Region = place };
        var far = new FloodFilter(Colors.Red) { Region = place.Offset(new(-5000, 0)) };
        Check(flood, recorder => recorder.FillRect(place, Colors.Red));
        Check(new MergeFilter(LayerFilter.Source, flood), recorder => recorder.FillRect(place, Colors.Red));
        Check(new MergeFilter(flood, new BlurFilter(2)), recorder => recorder.FillRect(place, Colors.Red));
        Check(new DropShadowFilter(new(5000, 0), 0, Colors.Blue) { Input = far }, recorder => recorder.FillRect(place, Colors.Blue));
        Check(new OffsetFilter(new(5000, 0)) { Input = new MergeFilter(LayerFilter.Source, far) }, recorder => recorder.FillRect(place, Colors.Red));
        Check(new BlurFilter(6) { Input = flood }, recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = new BlurFilter(6) });
            recorder.FillRect(place, Colors.Red);
        });

        void Check(LayerFilter filter, Action<PictureRecorder> draw)
        {
            foreach (var isBackdrop in (bool[])[false, true])
            {
                foreach (var hasShape in (bool[])[false, true])
                {
                    var expected = painter.Draw(draw);
                    var actual = painter.Draw(recorder =>
                    {
                        if (isBackdrop && hasShape)
                        {
                            recorder.FillRect(nearby, Colors.Green);
                        }
                        using var layer = recorder.Layer(isBackdrop ? new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(-6000, -100, 6000, 200) } : new LayerOptions { Filter = filter });
                        if (!isBackdrop && hasShape)
                        {
                            recorder.FillRect(nearby, Colors.Green);
                        }
                    });
                    Assert.AreEqual(default, painter.Result);
                    for (var i = 0; i < actual.Length; i++)
                    {
                        Assert.IsLessThan(0.002, Vector4D.GetError(expected[i], actual[i]), $"{GetText(filter)}, backdrop {isBackdrop}, shape {hasShape}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
                    }
                }
            }
        }
    }

    /// <summary>Both edges of the shape are between two pixels, and the shadow moves by a half one. So it can be seen in one pixel more than its bounds.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShadowBetweenPixels_KeepsItsEdges(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var filter in (LayerFilter[])[new DropShadowFilter(new(40.5, 0), 0, Colors.Black), new OffsetFilter(new(40.5, 0))])
        {
            var recorder = new PictureRecorder();
            Draw(recorder);
            var picture = recorder.Finish();
            Check("alone", 1, Draw);
            CheckRow("beside the target", 1, painter.Draw(recorder => recorder.Draw(picture, Matrix3x2F64.CreateTranslation(-71, 0))), 71, 71);
            Check("in a picture", 1, recorder => recorder.Draw(picture));
            Check("in a layer", 0.5f, recorder =>
            {
                using var layer = recorder.Layer(0.5f);
                Draw(recorder);
                recorder.FillRect(new(60, 30, 61, 31), Colors.Black); // With one shape, there would be no layer
            });
            Check("in a layer with a matrix", 1, recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { ColorMatrix = ColorMatrix.CreateBrightness(0.5) });
                Draw(recorder);
            });
            Check("in a layer with a graph", 1, recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.5)) });
                recorder.Draw(picture);
            });

            void Draw(PictureRecorder recorder)
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter });
                recorder.FillRect(new(10.5, 10, 30.5, 50), Colors.Black);
            }

            void Check(string name, float opacity, Action<PictureRecorder> draw)
            {
                CheckRow(name, opacity, painter.Draw(draw), 0, 0);

                CheckRow(name + " and a clip", opacity, painter.Draw(recorder =>
                {
                    using var clip = recorder.Clip(new RectF64(70, 0, Width, Height));
                    draw(recorder);
                }), 70, 0);
            }

            void CheckRow(string name, float opacity, Vector4[] pixels, int first, int move)
            {
                Assert.AreEqual(default, painter.Result);
                foreach (var (x, alpha) in ((int, float)[])[(49, 0), (50, 0.25f), (51, 0.75f), (52, 1), (69, 1), (70, 0.75f), (71, 0.25f), (72, 0)])
                {
                    if (x >= move)
                    {
                        Assert.AreEqual(x < first ? 0 : alpha * opacity, pixels[20 * Width + x - move].W, 0.003f, $"{GetText(filter)} {name}, pixel {x}");
                    }
                }
            }
        }
    }

    /// <summary>What is so far away that a shader only knows each fourth pixel of it still moves to its exact place, with its edges.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void WhatIsFarAway_MovesToItsExactPlace(PainterKind kind)
    {
        const double far = 1 << 25;
        using var painter = new TestPainter(kind, Width, Height);

        // The same column at two places between the pixels: 3/4 - 1/4 of it is left in the first pixel.
        var parts = new ArithmeticFilter(0, 1, -1, 0, new OffsetFilter(new(-far + 0.75, 0))) { Input = new OffsetFilter(new(-far + 0.25, 0)) };
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = parts });
            recorder.FillRect(new(far, 0, far + 1, Height), Colors.White);
        });
        Assert.AreEqual(default, painter.Result);
        for (var x = 0; x < 4; x++)
        {
            Assert.AreEqual(x == 0 ? 0.5f : 0, pixels[20 * Width + x].W, 0.003f, $"Pixel {x}");
        }

        // The blur reads a picture that is still far away. Its program has the region.
        var expected = painter.Draw(recorder => Draw(recorder, 0));
        CollectionAssert.AreEqual(expected, painter.Draw(recorder => Draw(recorder, far)));
        Assert.IsGreaterThan(0.9f, expected[30 * Width + 40].W);

        static void Draw(PictureRecorder recorder, double far)
        {
            var flood = new FloodFilter(Colors.Red) { Region = new(far + 31, 10, far + 62, 50) };
            using var layer = recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(-far, 0)) { Input = new BlurFilter(2) { Input = flood } } });
        }
    }

    /// <summary>A step can make a tiny number large, and a huge one is not all that counts.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (black, white) = (new FloodFilter(Colors.Black), new FloodFilter(Colors.White));
        var faint = new BlendFilter(BlendMode.Lighten, black) { Input = new FloodFilter(Color.FromLinear(1, 1, 1, 1e-7f)) };
        Check(1, new ColorCurveFilter { Input = faint, Red = ColorCurve.CreateLine(1e7, 0) });
        Check(1, new ColorCurveFilter { Input = black, Red = ColorCurve.CreatePower(1e-12, -1, 0) });
        Check(0.5f, new ColorCurveFilter { Input = new FloodFilter(Color.FromLinear(0.001f, 0, 0)), Red = ColorCurve.CreatePower(1e-60, -100, 0.5) });
        Check(0.5f, new ColorCurveFilter { Input = black, Red = ColorCurve.CreatePower(1e-60, -100, 0.5) });
        Check(0, new ColorCurveFilter { Input = white, Red = ColorCurve.CreatePower(-16777216, 2, 16777216), Green = ColorCurve.CreateLine(0, 0), Blue = ColorCurve.CreateLine(0, 0) });
        Check(0.5f, new ColorCurveFilter { Input = new FloodFilter(Colors.Red.WithAlpha(0.77)), Red = ColorCurve.CreateTable(1e10, 0.5), Alpha = ColorCurve.CreateLine(0, 1) });
        Check(0.5f, new ColorCurveFilter { Input = black, Red = ColorCurve.CreateTable(0.5, 1e10) });
        Check(0.5f, new ColorCurveFilter { Input = white, Red = ColorCurve.CreateTable(1e10, 0.5), Green = ColorCurve.CreateLine(0, 0), Blue = ColorCurve.CreateLine(0, 0) });

        void Check(float red, LayerFilter filter)
        {
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            }, new RenderOptions { BlendSpace = BlendSpace.Linear });
            Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]), $"{GetText(filter)}: {pixels[30 * Width + 30]}");
        }
    }

    /// <summary>A curve can make a pixel opaque that is almost empty after a move. Then its color shows the exact share of a neighbor, on each device.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void SmallSharesOfNeighbors_AreExact(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var share in (ReadOnlySpan<double>)[1 / 256.0, 7 / 256.0, 100 / 256.0])
        {
            // The color of a pixel with less alpha than one step of 8 bits counts in proportion to that
            var alpha = 0.8 / 255 / share;
            foreach (var isRow in (bool[])[false, true])
            {
                var move = isRow ? new SizeF64(0, 1 - share) : new(1 - share, 0);
                var pixels = painter.Draw(recorder =>
                {
                    using var layer = recorder.Layer(new LayerOptions { Filter = new ColorCurveFilter { Input = new OffsetFilter(move), Alpha = ColorCurve.CreateLine(0, 1) } });
                    recorder.FillRect(new(20, 20, 60, 60), Color.FromLinear(1, 1, 1, (float)Math.Min(alpha, 1)));
                }, new RenderOptions { BlendSpace = BlendSpace.Linear });
                var expected = Math.Min(alpha, 1) * share * 255;
                var pixel = isRow ? pixels[20 * Width + 40] : pixels[40 * Width + 20];
                Assert.AreEqual((float)expected, pixel.X, 0.004f, $"{share}, {isRow}: {pixel}");
                Assert.AreEqual(1, pixel.W);
            }
        }
    }

    /// <summary>A filter can bring back what is so far away that a <see cref="float"/> has no place for the parts of a pixel there. It looks like a near one.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AContentThatIsFarAway_KeepsItsPaints(PainterKind kind)
    {
        const int far = 1 << 25;
        using var painter = new TestPainter(kind, Width, Height);
        var stripes = new byte[128 * 4 * 4];
        for (var i = 0; i < stripes.Length; i += 4)
        {
            var column = i / 4 % 128;
            (stripes[i], stripes[i + 1], stripes[i + 2], stripes[i + 3]) = (column % 2 == 0 ? (byte)255 : (byte)0, (byte)(2 * column), 60, 255);
        }
        var image = new Bitmap(new(128, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, stripes);
        var area = new RectF64(10, 8, 74, 70);
        (string Name, Action<PictureRecorder, SizeF64> Draw)[] contents =
        [
            ("Image", (recorder, way) => recorder.DrawImage(image, area.Offset(way), new ImageOptions { Source = new(32, 0, 96, 4), Filter = ImageFilter.Nearest })),
            ("Linear gradient", (recorder, way) => recorder.FillRect(area.Offset(way), new LinearGradient(new PointF64(10.25, 8) + way, new PointF64(70, 50) + way, Colors.Red, Colors.Blue))),
            ("Radial gradient", (recorder, way) => recorder.FillRect(area.Offset(way), new RadialGradient(new PointF64(40.5, 30) + way, 25, Colors.White, Colors.Green))),
            ("Pattern", (recorder, way) => recorder.FillRect(area.Offset(way), new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Mirror, Filter = ImageFilter.Nearest })),
            ("Moved pattern", (recorder, way) => recorder.FillRect(area.Offset(way), new ImagePattern(image)
            {
                Transform = Matrix3x2F64.CreateScale(1.5) * Matrix3x2F64.CreateTranslation(20.25 + way.Width, 10 + way.Height), TileX = ImageTile.Repeat, TileY = ImageTile.Repeat,
            })),
            ("Shadow", (recorder, way) => recorder.DrawShadow(new RoundedRectF64(area.Offset(way), 9), new Shadow { Color = Colors.Orange, Blur = 9 })),
            ("Blur", (recorder, way) => DrawInLayer(recorder, new BlurFilter(3), way)),
            ("Graph", (recorder, way) => DrawInLayer(recorder, new DropShadowFilter(new(5, 6.5), 2, Colors.Black) { Input = new OffsetFilter(new(0.5, 0)) }, way)),
            ("Light", (recorder, way) => DrawInLayer(recorder, new DiffuseLightFilter(LightSource.CreatePoint(new PointF64(30.5, 25) + way, 40)) { Region = area.Offset(way) }, way)),
            ("Displacement", (recorder, way) => DrawInLayer(recorder, new DisplacementFilter(new BlurFilter(3), 9) { ChannelX = ColorChannel.Green }, way)),
            ("Tile", (recorder, way) => DrawInLayer(recorder, new TileFilter { Input = new CropFilter(new RectF64(4, 3, 24, 18).Offset(way)) }, way)),
        ];
        foreach (var part in (SizeF64[])[default, new(0.25, 0.5)])
        {
            foreach (var (name, draw) in contents)
            {
                var expected = Draw(draw, default, part);
                Assert.IsGreaterThan(2000, expected.Count(static color => color.W > 0.5f), name);
                foreach (var way in (SizeF64[])[new(far, 0), new(0, -far), new(-far, far)])
                {
                    var actual = Draw(draw, way, part);
                    for (var i = 0; i < expected.Length; i++)
                    {
                        Assert.IsLessThan(0.002f, Vector4.Distance(expected[i], actual[i]), $"{name}, moved by {way} and {part}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
                    }
                }
            }
        }

        void DrawInLayer(PictureRecorder recorder, LayerFilter filter, SizeF64 way)
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(area.Offset(way), Colors.Teal);
        }

        Vector4[] Draw(Action<PictureRecorder, SizeF64> draw, SizeF64 way, SizeF64 part) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = new OffsetFilter(new(part.Width - way.Width, part.Height - way.Height)) });
            draw(recorder, way);
        });
    }

    /// <summary>What a tile repeats can be far away, or in the same picture as what is near. A light can be far away too, and a part of it has the colors of the whole one.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AStepFarAway_HasItsExactColors(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var far in (int[])[1 << 25, (1 << 25) + 1, -(1 << 25)])
        {
            var tile = new TileFilter { Input = new CropFilter(new(far, 0, far + 2, 1)), Region = new(0, 0, 16, 1) };
            var pixels = Draw(tile, null, (new(far, 0, far + 1, 1), Colors.Red), (new(far + 1, 0, far + 2, 1), Colors.Blue));
            for (var x = 0; x < 16; x++)
            {
                Assert.AreEqual((x - far) % 2 == 0 ? new Vector4(1, 0, 0, 1) : new Vector4(0, 0, 1, 1), pixels[x], $"{x} of a tile at {far}");
            }
        }

        // Two squares that are farther away from each other than a texture is long. The picture that has both is smaller, and their middle still has their color.
        const int apart = 20_000;
        var both = new MergeFilter(new CropFilter(new(0, 0, 16, 16)), new TileFilter { Input = new CropFilter(new(apart, 0, apart + 16, 16)), Region = new(64, 0, 80, 16) });
        var squares = Draw(both, null, (new(0, 0, 16, 16), Colors.Red), (new(apart, 0, apart + 16, 16), Colors.Blue));
        Assert.AreEqual(new Vector4(1, 0, 0, 1), squares[8 * Width + 8]);
        Assert.AreEqual(new Vector4(0, 0, 1, 1), squares[8 * Width + 72]);

        // Beside the lamp, its light depends on less than a thousandth of a pixel.
        const int way = 16368;
        var light = new DiffuseLightFilter(LightSource.CreatePoint(new(way + 0.50025, 0.5), 0.00025)) { Region = new(way, 0, way + 64, 1), BlendSpace = BlendSpace.Linear };
        var moved = new OffsetFilter(new(-way, 0)) { Input = light };
        var (whole, part) = (Draw(moved, null), Draw(moved, new(0, 0, 8, 1)));
        Assert.AreEqual(Math.Sqrt(0.5), whole[0].X, 0.002);
        CollectionAssert.AreEqual(whole[..8], part[..8]);

        Vector4[] Draw(LayerFilter filter, RectF64? clip, params (RectF64 Rect, Color Color)[] shapes) => painter.Draw(recorder =>
        {
            using var part = recorder.Clip(clip ?? new RectF64(0, 0, Width, Height));
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            foreach (var (rect, color) in shapes)
            {
                recorder.FillRect(rect, color);
            }
        });
    }

    /// <summary>A window reaches exactly as far as its radius, also if it has several passes, or more pixels than a texture.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ALargeWindow_ReachesAsFarAsItsRadius(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var radius in (int[])[8, 9, 40, 144, 145, 1000, 5000])
        {
            foreach (var isRow in (bool[])[true, false])
            {
                // A square before the target, and one after it. Between what they reach, 30 pixels are left.
                var (length, square) = (isRow ? Width : Height, 40);
                var (left, right) = ((length - 30) / 2, (length + 30) / 2);
                var (first, second) = (Create(left - radius - square, left - radius), Create(right + radius, right + radius + square));
                var pixels = Draw(new MorphologyFilter(isRow ? new(radius, 0) : new(0, radius)) { IsDilation = true }, first, second);
                for (var i = 0; i < length; i++)
                {
                    var expected = i < left && i >= left - 2 * radius - square ? new Vector4(1, 0, 0, 1) : i >= right && i < right + 2 * radius + square ? new Vector4(0, 0, 1, 1) : default;
                    Assert.AreEqual(expected, pixels[isRow ? 20 * Width + i : i * Width + 20], $"{i} with a radius of {radius}, {(isRow ? "row" : "column")}");
                }

                RectF64 Create(double start, double end) => isRow ? new(start, 0, end, 64) : new(0, start, 64, end);
            }
        }

        // With this one, the pixels are larger.
        var huge = Draw(new MorphologyFilter(new(100_000, 0)) { IsDilation = true }, new(-90_000, 0, -89_000, 64), new(500_000, 0, 500_001, 64));
        Assert.AreEqual(RenderLimitKinds.LayerPixels, painter.Result.ReducedBy);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), huge[32 * Width + Width - 1]);

        Vector4[] Draw(LayerFilter filter, RectF64 first, RectF64 second) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(first, Colors.Red);
            recorder.FillRect(second, Colors.Blue);
        });
    }

    /// <summary>A region is a rectangle of the layer, and not of the target. So a turned layer shows its upright result, which is turned as a picture.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void RegionsOfATurnedLayer_AreTurnedToo(PainterKind kind, BlendSpace space)
    {
        const int margin = 200, stride = Width + 2 * margin, rows = Height + 2 * margin;
        var random = new RandomNumbers(23);
        using var painter = new TestPainter(kind, stride, rows);
        var (options, worst, text) = (new RenderOptions { BlendSpace = space }, 0.0, "");
        for (var i = 0; i < 24; i++)
        {
            // The steps see the content with this scale and a whole number of pixels beside its place.
            var matrix = LayerFilterRenderingTests.CreateSlantedMatrix(random) * Matrix3x2F64.CreateTranslation(margin, margin);
            Assert.IsTrue(matrix.TryInvert(out var back));
            var scale = new SizeF64(double.Hypot(matrix.M11, matrix.M12), double.Hypot(matrix.M21, matrix.M22));
            var filter = RandomFilters.CreateGraph(() => random.Next(0, 1), 5, maxBlur: i % 2 * 8, maxOffset: 6, GetView(new(1, 1)), scale);
            filter = filter.Graph.HasRectangles ? filter : new CropFilter(new(10.3, 5.2, 104.6, 80.9)) { Input = filter };
            var content = LayerFilterRenderingTests.CreateContent(random);
            var upright = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateTranslation(margin, margin);
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { IsCutOnce = true }, upright);
                recorder.Draw(content);
            }, options);
            var source = new FilterPixels(stride, rows, (x, y) => FilterReference.Convert(pixels[y * stride + x], BlendSpace.Linear, space));
            var expected = new GraphReference(source, space, scale) { Origin = new(margin, margin) }.Apply(filter);

            var actual = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(margin, margin, margin + Width, margin + Height));
                using var layer = recorder.Layer(new LayerOptions { Filter = filter }, matrix);
                recorder.Draw(content);
            }, options);
            Assert.AreEqual(default, painter.Result);
            for (var j = 0; j < Width * Height; j++)
            {
                var (x, y) = (margin + j % Width, margin + j / Width);
                var (color, pixel) = (FilterReference.Convert(Read(expected, upright.Transform(back.Transform(new PointF64(x + 0.5, y + 0.5)))), space, BlendSpace.Linear), actual[y * stride + x]);
                var error = Vector4D.GetError(color, pixel);
                if (!(error <= worst))
                {
                    worst = error;
                    text = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, {GetText(filter)}, matrix {matrix}, pixel {j % Width}, {j / Width}: {pixel} instead of {(Vector4)color}, {error / Step:F3} steps");
                }
            }
        }
        TestContext.WriteLine(text);
        Assert.IsLessThan(4 * Step, worst, text);

        // As a GPU does: between four pixels, at one of 256 places in each direction.
        static Vector4D Read(FilterPixels pixels, PointF64 place)
        {
            var (x, y) = (Math.Round((place.X - 0.5) * 256) / 256, Math.Round((place.Y - 0.5) * 256) / 256);
            var (column, row) = ((int)Math.Floor(x), (int)Math.Floor(y));
            var (right, bottom) = (x - column, y - row);
            return pixels[column, row] * ((1 - right) * (1 - bottom)) + pixels[column + 1, row] * (right * (1 - bottom))
                + pixels[column, row + 1] * ((1 - right) * bottom) + pixels[column + 1, row + 1] * (right * bottom);
        }
    }

    private static RectF64 GetView(SizeF64 scale) => new(0, 0, Width / scale.Width, Height / scale.Height);

    // Draws random contents with random filters, and compares each pixel. The matrix can only stretch, because the reference blurs along the pixels. Some matrices
    // make a small number many times as large, and with it what is rounded in the content. How much this is comes from the reference with a little more light.
    private static double GetLargestError(PainterKind kind, BlendSpace space, int count, RandomNumbers random, Func<SizeF64, LayerFilter> createFilter, out string text, Func<RandomNumbers, Picture>? createContent = null)
    {
        const int stride = Width + 2 * Margin, rows = Height + 2 * Margin;
        using var painter = new TestPainter(kind, stride, rows);
        var options = new RenderOptions { BlendSpace = space };
        var worst = 0.0;
        text = "";
        for (var i = 0; i < count; i++)
        {
            var content = createContent is null ? LayerFilterRenderingTests.CreateContent(random) : createContent(random);
            var scale = i % 3 == 0 && createContent is null ? new SizeF64(random.Next(0.6, 1.2), random.Next(0.6, 1.2)) : new SizeF64(1, 1);
            var filter = createFilter(scale);
            var matrix = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * Matrix3x2F64.CreateTranslation(Margin, Margin);

            // At the same place as for the reference. Elsewhere, an edge can be rounded to another part of a pixel.
            var actual = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(new RectF64(Margin, Margin, Margin + Width, Margin + Height));
                using var layer = recorder.Layer(new LayerOptions { Filter = filter }, matrix);
                recorder.Draw(content);
            }, options);
            Assert.AreEqual(default, painter.Result);

            // A layer of its own, or the content of an encoded frame would be mixed with nothing in another way.
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { IsCutOnce = true }, matrix);
                recorder.Draw(content);
            }, options);
            var source = new FilterPixels(stride, rows, (x, y) => FilterReference.Convert(pixels[y * stride + x], BlendSpace.Linear, space));
            var lighter = new FilterPixels(stride, rows, (x, y) => source[x, y] + new Vector4D(1, 1, 1, 1) * RoundedLight);
            var expected = new GraphReference(source, space, scale) { Origin = new(Margin, Margin) }.Apply(filter);
            var rounded = new GraphReference(lighter, space, scale) { Origin = new(Margin, Margin) }.Apply(filter);
            for (var j = 0; j < Width * Height; j++)
            {
                var (x, y) = (Margin + j % Width, Margin + j / Width);
                var (color, pixel) = (FilterReference.Convert(expected[x, y], space, BlendSpace.Linear), actual[y * stride + x]);
                var error = Vector4D.GetError(color, pixel) - Vector4D.GetError(color, (Vector4)FilterReference.Convert(rounded[x, y], space, BlendSpace.Linear));
                if (!(error <= worst))
                {
                    worst = error;
                    text = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, {GetText(filter)}, scale {scale}, pixel {j % Width}, {j / Width}: {pixel} instead of {(Vector4)color}, {error / Step:F3} steps");
                }
            }
        }
        return worst;
    }

    internal static string GetText(LayerFilter filter)
    {
        var text = filter switch
        {
            BlurFilter blur => $"{GetText(blur.Input)} > Blur({blur.Blur}, {blur.Edges}",
            ColorMatrixFilter matrix => $"{GetText(matrix.Input)} > Matrix({matrix.Matrix.Red} {matrix.Matrix.Alpha} {matrix.Matrix.Constants}",
            ColorCurveFilter curves => $"{GetText(curves.Input)} > Curves(",
            DropShadowFilter shadow => $"{GetText(shadow.Input)} > Shadow({shadow.Offset}, {shadow.Blur}, {shadow.Color}",
            OffsetFilter offset => $"{GetText(offset.Input)} > Offset({offset.Offset}",
            FloodFilter flood => $"Flood({flood.Color}",
            MergeFilter merge => $"Merge([{string.Join("; ", merge.Inputs.ToArray().Select(GetText))}]",
            BlendFilter blend => $"Blend({blend.Mode}, [{GetText(blend.Below)}; {GetText(blend.Input)}]",
            ArithmeticFilter mix => string.Create(CultureInfo.InvariantCulture, $"Arithmetic({mix.K1}, {mix.K2}, {mix.K3}, {mix.K4}, [{GetText(mix.Below)}; {GetText(mix.Input)}]"),
            CropFilter crop => $"{GetText(crop.Input)} > Crop(",
            MorphologyFilter morphology => $"{GetText(morphology.Input)} > {(morphology.IsDilation ? "Dilate" : "Erode")}({morphology.Radius}",
            ConvolutionFilter kernel => string.Create(CultureInfo.InvariantCulture, $"{GetText(kernel.Input)} > Convolution({kernel.Columns} x {kernel.Rows}, target {kernel.Target}, divisor {kernel.Divisor}, bias {kernel.Bias}, {kernel.Edges}, keeps alpha {kernel.PreservesAlpha}"),
            TileFilter tile => $"{GetText(tile.Input)} > Tile(",
            DisplacementFilter map => string.Create(CultureInfo.InvariantCulture, $"{GetText(map.Input)} > Displacement({map.Scale}, {map.ChannelX}, {map.ChannelY}, map [{GetText(map.Map)}]"),
            NoiseFilter noise => $"Noise({noise.Frequency}, {noise.OctaveCount} octaves, seed {noise.Seed}, fractal {noise.IsFractal}, stitched {noise.IsStitched}",
            DiffuseLightFilter light => string.Create(CultureInfo.InvariantCulture, $"{GetText(light.Input)} > Diffuse({GetText(light.Light)}, scale {light.SurfaceScale}, strength {light.Strength}"),
            SpecularLightFilter light => string.Create(CultureInfo.InvariantCulture, $"{GetText(light.Input)} > Specular({GetText(light.Light)}, scale {light.SurfaceScale}, strength {light.Strength}, exponent {light.Exponent}"),
            _ => null,
        };
        return text is null ? "Source" : $"{text}{(filter.BlendSpace is { } space ? $", {space}" : "")}{(filter.Region is { } region ? $", in {region}" : "")})";
    }

    private static string GetText(LightSource light)
    {
        Span<double> numbers = stackalloc double[LightSource.NumberCount];
        light.CopyTo(numbers);
        return $"{(LightSourceKind)numbers[0]} {string.Join(' ', numbers[1..].ToArray().Select(static number => number.ToString("F2", CultureInfo.InvariantCulture)))}";
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AShadow_LooksLikeALayerBelowItsPicture(PainterKind kind)
    {
        // With any matrix. The shadow is moved by whole pixels, or the edges of the other layer would be at other parts of a pixel. Even so, a few are rounded to
        // the next one.
        using var painter = new TestPainter(kind, Width, Height);
        var (random, worst, text) = (new RandomNumbers(13), 0.0, "");
        for (var i = 0; i < 40; i++)
        {
            var content = LayerFilterRenderingTests.CreateContent(random);
            var (blur, matrix, color) = (Math.Exp(random.Next(0, 3.5)), CreateMatrix(random, i), Color.FromLinear(0.1f, 0.2f, 0.7f, 0.6f));
            var way = new SizeF64(random.NextInt(31) - 15, random.NextInt(31) - 15);
            Assert.IsTrue(matrix.TryInvert(out var toLayer));
            var origin = toLayer.Transform(default(PointF64));
            var end = toLayer.Transform(new PointF64(way.Width, way.Height));
            var filter = new DropShadowFilter(new(end.X - origin.X, end.Y - origin.Y), blur, color);
            var actual = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter, Opacity = 0.8 }, matrix);
                recorder.Draw(content);
            });
            var expected = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Opacity = 0.8 });
                using (recorder.Layer(new LayerOptions { Blur = blur, TintColor = color }, matrix * Matrix3x2F64.CreateTranslation(way.Width, way.Height)))
                {
                    recorder.Draw(content);
                }
                using (recorder.Layer(new LayerOptions { IsCutOnce = true }, matrix))
                {
                    recorder.Draw(content);
                }
            });
            for (var j = 0; j < actual.Length; j++)
            {
                var error = Vector4D.GetError(expected[j], actual[j]);
                if (!(error <= worst))
                {
                    worst = error;
                    text = string.Create(CultureInfo.InvariantCulture, $"Picture {i}, blur {blur}, {matrix}, pixel {j % Width}, {j / Width}: {actual[j]} instead of {expected[j]}, {error / Step:F3} steps");
                }
            }
        }
        TestContext.WriteLine(text);
        Assert.IsLessThan(Step, worst, text);

        static Matrix3x2F64 CreateMatrix(RandomNumbers random, int i) => (i % 4) switch
        {
            0 => Matrix3x2F64.Identity,
            1 => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)),
            2 => Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
            _ => Matrix3x2F64.CreateScale(random.Next(0.5, 1.5), random.Next(0.5, 1.5)) * Matrix3x2F64.CreateRotation(random.Next(0, 6), new(Width / 2, Height / 2)),
        };
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void ColorsOutsideOfSrgb_AreOnlyCutByAStepThatMakesThem(PainterKind kind, BlendSpace space)
    {
        // A photo in Display P3 has light below 0 and above 1. A shadow below it must not make it duller.
        uint[] colors = [0xFF0000FF, 0xFF00FF00, 0xFFFF0000, 0xFF00FFFF, 0xFFFFFF00, 0xFFFF00FF, 0xFF3010E0, 0xFF20F010];
        var image = new Bitmap(new(8, 1), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(colors.AsSpan()));
        using var painter = new TestPainter(kind, Width, Height);
        var plain = Draw(null);
        Assert.IsTrue(plain.Any(static color => color.X < -0.01) && plain.Any(static color => color.X > 1.05), "Not outside of sRGB");
        foreach (var other in (BlendSpace[])[BlendSpace.Linear, BlendSpace.EncodedSrgb])
        {
            Check(plain, Draw(new DropShadowFilter(new(0, 40), 0, Colors.Black) { BlendSpace = other }), 40, 0.002, $"Shadow, {other}");
            var both = new DropShadowFilter(new(0, 40), 3, Colors.Black) { BlendSpace = other, Input = new DropShadowFilter(new(0, 40), 3, Colors.Black) { BlendSpace = 1 - other } };
            Check(plain, Draw(both), 40, 0.004, $"Two shadows, {other}");

            // The picture of the layer moves and is cut, and comes together with itself.
            var moved = new CropFilter(new(0, 0, 80, 40)) { Input = new OffsetFilter(new(0, 10)) { Input = new CropFilter(new(0, 0, 80, 20)) }, BlendSpace = other };
            Check(plain, Draw(new MergeFilter(LayerFilter.Source, moved) { BlendSpace = other }), 40, 0.002, $"Merge, {other}");
            Check(plain, Draw(new BlendFilter(BlendMode.SourceIn, new FloodFilter(Colors.Black)) { BlendSpace = other }), 40, 0.002, $"SourceIn, {other}");

            // In the middle of a color that is larger than the blur
            Check(plain, Draw(new BlurFilter(new SizeF64(0, 4)) { BlendSpace = other }), 20, 0.01, $"Blur, {other}");

            // The matrix changes nothing, but its numbers are new ones.
            var cut = plain.Select(static color => Vector4.Clamp(color, Vector4.Zero, Vector4.One)).ToArray();
            Check(cut, Draw(new ColorMatrixFilter(ColorMatrix.Identity) { BlendSpace = other }), 40, 0.002, $"Matrix, {other}");
            Check(cut, Draw(new ColorCurveFilter { BlendSpace = other }), 40, 0.002, $"Curves, {other}");
            Check(cut, Draw(new ArithmeticFilter(0, 1, 0, 0, LayerFilter.Source) { BlendSpace = other }), 40, 0.002, $"Arithmetic, {other}");
            Check(cut, Draw(new BlendFilter(BlendMode.Lighten, LayerFilter.Source) { BlendSpace = other }), 40, 0.002, $"Lighten, {other}");
        }

        Vector4[] Draw(LayerFilter? filter) => painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter, IsCutOnce = true });
            recorder.DrawImage(image, new(0, 0, 80, 40), new ImageOptions { Filter = ImageFilter.Nearest });
        }, new() { BlendSpace = space });

        void Check(Vector4[] expected, Vector4[] actual, int height, double error, string text)
        {
            for (var y = 40 - height; y < height; y++)
            {
                for (var x = 0; x < 80; x++)
                {
                    Assert.IsLessThan(error, Vector4D.GetError(expected[y * Width + x], actual[y * Width + x]), $"{text}, pixel {x}, {y}: {actual[y * Width + x]} instead of {expected[y * Width + x]}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheSourceAsAFilter_IsAGroupThatChangesNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var content = LayerFilterRenderingTests.CreateContent(new(14));
        foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.Multiply, BlendMode.DestinationIn])
        {
            var expected = Draw(new() { IsCutOnce = true, Opacity = 0.7, BlendMode = mode });
            CollectionAssert.AreEqual(expected, Draw(new() { Filter = LayerFilter.Source, Opacity = 0.7, BlendMode = mode }), $"{mode}");
        }

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, Width, 50), Colors.Teal);
            using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 100, 80), 9));
            using var layer = recorder.Layer(options);
            recorder.Draw(content);
        });
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ChangedNumbers_AreTheOnesOfAnotherFilter(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var content = LayerFilterRenderingTests.CreateContent(new(15));
        var (blur, matrix) = (new BlurFilter(3), ColorMatrix.CreateSepia(1));
        var colors = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = blur, BlendSpace = BlendSpace.EncodedSrgb };
        var shadow = new DropShadowFilter(new(2, 2), 0, Colors.Red) { Input = colors };
        var expected = Draw(new DropShadowFilter(new(-5, 7), new SizeF64(8, 2), Colors.Blue)
        {
            Input = new ColorMatrixFilter(matrix) { Input = new BlurFilter(new SizeF64(1, 6)), BlendSpace = BlendSpace.EncodedSrgb },
        });
        CollectionAssert.AreEqual(expected, Draw(shadow, new(colors, matrix), new(shadow, new(-5, 7), new SizeF64(8, 2), Colors.Blue), new(blur, new SizeF64(1, 6))));

        // The last change for a step counts, and a default one is none.
        CollectionAssert.AreNotEqual(expected, Draw(shadow));
        CollectionAssert.AreEqual(expected, Draw(shadow, new(blur, 50), new(shadow, new(-5, 7), new SizeF64(8, 2), Colors.Blue), new(colors, matrix), new(blur, new SizeF64(1, 6))));

        // The other steps with numbers, and a region
        var offset = new OffsetFilter(new(1, 2));
        var flood = new FloodFilter(Colors.Red) { Region = new(0, 0, 1, 1) };
        var mix = new ArithmeticFilter(1, 0, 0, 0, offset) { Input = flood };
        expected = Draw(new ArithmeticFilter(0.1, 0.6, 0.7, 0, new OffsetFilter(new(-8, 5))) { Input = new FloodFilter(Colors.Teal) { Region = new(20, 30, 90, 70) } });
        CollectionAssert.AreEqual(expected, Draw(mix, new(offset, new SizeF64(-8, 5)), new(flood, Colors.Teal), new(flood, new RectF64(20, 30, 90, 70)), new(mix, 0.1, 0.6, 0.7, 0)));

        Vector4[] Draw(LayerFilter filter, params ReadOnlySpan<FilterChange> changes)
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { Filter = filter }, changes))
            {
                recorder.Draw(content);
            }
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ALongChain_IsDrawnInParts(PainterKind kind)
    {
        // It is longer than the program of a pass, and each step changes the colors a little.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = LayerFilter.Source;
        for (var i = 0; i < 200; i++)
        {
            filter = i % 50 == 49 ? new DropShadowFilter(new(0, 0), 0, Colors.Black) { Input = filter } : new ColorMatrixFilter(ColorMatrix.CreateBrightness(0.995)) { Input = filter };
        }
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(10, 10, 60, 60), Color.FromLinear(1, 0.5f, 0.25f));
        });
        Assert.AreEqual(default, painter.Result);
        var expected = (float)Math.Pow(0.995, 196);
        Assert.IsLessThan(0.004, Vector4D.GetError(new Vector4D(expected, expected * 0.5, expected * 0.25, 1), pixels[30 * Width + 30]), $"{pixels[30 * Width + 30]}, {expected}");
        Assert.AreEqual(Vector4.Zero, pixels[70 * Width + 30]);
    }

    /// <summary>2^256 ways lead from the source to the last step of each graph.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void StepsThatReadOneTwice_AreDrawnOnce(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (merge, screen) = (LayerFilter.Source, LayerFilter.Source);
        for (var i = 0; i < 256; i++)
        {
            merge = new MergeFilter(merge, merge);
            screen = new BlendFilter(i % 2 == 0 ? BlendMode.Multiply : BlendMode.Screen, screen) { Input = screen };
        }
        foreach (var filter in (LayerFilter[])[merge, screen])
        {
            var pixels = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { Filter = filter });
                recorder.FillRect(new(10, 10, 60, 60), Color.FromLinear(1, 0, 1));
            });
            Assert.AreEqual(default, painter.Result);
            Assert.IsLessThan(0.002, Vector4D.GetError(new Vector4D(1, 0, 1, 1), pixels[30 * Width + 30]), $"{pixels[30 * Width + 30]}");
            Assert.AreEqual(Vector4.Zero, pixels[70 * Width + 30]);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void FewTextures_AreEnough(int maxTextures)
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        using var small = new TestPainter(PainterKind.Gpu, Width, Height, maxTextures: maxTextures);
        var random = new RandomNumbers(16);
        for (var i = 0; i < 10; i++)
        {
            var recorder = new PictureRecorder();
            for (var j = 0; j < 4; j++)
            {
                var filter = j % 2 == 0 ? RandomFilters.Create(() => random.Next(0, 1), 4, 20, 10) : RandomFilters.CreateGraph(() => random.Next(0, 1), 6, 20, 10, GetView(new(1, 1)), new(1, 1));
                using var layer = recorder.Layer(new LayerOptions { Filter = filter, Opacity = 0.8 });
                recorder.Draw(LayerFilterRenderingTests.CreateContent(random));
            }
            var picture = recorder.Finish();
            CollectionAssert.AreEqual(painter.Draw(recorder => recorder.Draw(picture)), small.Draw(recorder => recorder.Draw(picture)), $"Picture {i}");
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void CopiesOfAFilter_HaveALimit(PainterKind kind)
    {
        // 4^12 layers as large as the target. The frame ends, and what was drawn before the limit is right.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { Filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = new BlurFilter(8) } }))
        {
            recorder.FillRect(new(-100, -100, 2 * Width, 2 * Height), Colors.White);
        }
        var picture = recorder.Finish();
        for (var i = 0; i < 12; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                recorder.Draw(picture);
            }
            picture = recorder.Finish();
        }
        var pixels = painter.Draw(recorder => recorder.Draw(picture));
        Assert.IsLessThan(0.02, Vector4D.GetError(new Vector4D(0, 0, 0, 1), pixels[Width * 50 + 50]), $"{pixels[Width * 50 + 50]}");
        Assert.AreNotEqual(RenderLimitKinds.None, painter.Result.OmittedBy);
        TestContext.WriteLine($"{painter.Result}");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void AHugeLayer_HasLargerPixels(PainterKind kind)
    {
        // The blur needs what is far away, and what is above it would need as many sharp pixels. So all of it is drawn smaller, and the result says so.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = new DropShadowFilter(new(0, 0), 2500, Colors.Black);
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(-9000, -9000, 9000, 40), Colors.Red);
        });
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, painter.Result);
        Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(1, 0, 0, 1), pixels[10 * Width + 60]), $"{pixels[10 * Width + 60]}");
        Assert.IsInRange(0.4f, 0.6f, pixels[80 * Width + 60].W);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void LayersWithoutAnEnd_KeepTheirPixelsInEachOther(PainterKind kind)
    {
        // Both fill all that is empty, so nobody knows an end of what is in them. A renderer still only needs what is near the target.
        using var painter = new TestPainter(kind, Width, Height);
        var filter = new BlurFilter(3) { Input = new ColorMatrixFilter(new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f))) };
        painter.Draw(recorder =>
        {
            using var outer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(20, 10, 90, 50), Colors.Orange);
            using var inner = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(40, 10, 100, 50), Colors.Red);
        });
        Assert.AreEqual(default, painter.Result);
    }
}
