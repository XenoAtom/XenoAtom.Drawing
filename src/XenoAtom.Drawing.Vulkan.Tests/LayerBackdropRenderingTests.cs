using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with a <see cref="LayerOptions.BackdropFilter"/>, against the formulas of the specification with <see cref="double"/>.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class LayerBackdropRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    // What some tests draw around the pixels that they compare.
    private const int Margin = 70;

    // One step of a target with 8 bits.
    private const double Step = 1 / 255.0;

    // A number of 16 bits and its alpha are both rounded by half of this.
    private const double Rounding = 1 / 1024.0;

    private static readonly RectF64 s_view = new(0, 0, Width, Height);
    private static readonly RoundedRectF64 s_panel = new(new(30, 20, 130, 90), 12);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear, "Frame")]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb, "Frame")]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, "Layer")]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb, "Layer")]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, "SeamlessLayer")]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, "FilteredLayer")]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear, "Frame")]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb, "Frame")]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear, "Layer")]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear, "SeamlessLayer")]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb, "FilteredLayer")]
    public void RandomPanels_AreCloseToTheReference(PainterKind kind, BlendSpace space, string place)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(20 + place.Length);
        var (options, all, worst) = (new RenderOptions { BlendSpace = space }, new Rect32(0, 0, Width, Height), (Error: 0.0, Text: ""));
        for (var i = 0; i < 16; i++)
        {
            // Beyond the pixels of the target or of the clip around the layer, the ones at the edge are repeated.
            var drawn = place == "Frame" ? all : Rect32.FromSize(random.NextInt(40), random.NextInt(30), 60 + random.NextInt(60), 50 + random.NextInt(40));
            var actions = new List<Action<PictureRecorder>>();
            if (i % 2 == 0 || space == BlendSpace.EncodedSrgb)
            {
                actions.Add(static recorder => recorder.FillRect(s_view, Colors.SlateGray)); // A frame that mixes other numbers has another way to put half a color on nothing
            }
            for (var j = 0; j < 3; j++)
            {
                // Each panel sees the ones before it.
                var (below, content) = (LayerFilterRenderingTests.CreateContent(random), LayerFilterRenderingTests.CreateContent(random));
                actions.Add(recorder => recorder.Draw(below));
                var before = GetPixels(DrawAll(actions), space);
                var scale = j == 0 ? new SizeF64(1, 1) : new SizeF64(random.Next(0.5, 1.5), random.Next(0.5, 1.5));
                var matrix = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * (j == 2 ? Matrix3x2F64.CreateTranslation(random.Next(-20, 20), random.Next(-20, 20)) : Matrix3x2F64.Identity);
                var rect = new RoundedRectF64(RectF64.FromPoints(new(random.Next(-40, 80), random.Next(-40, 60)), new(random.Next(80, 200), random.Next(60, 160))), random.Next(0, 25));
                var mode = j == 1 && place != "SeamlessLayer" ? (BlendMode)random.NextInt((int)BlendMode.Luminosity + 1) : BlendMode.SourceOver;
                LayerFilter filter;
                do
                {
                    filter = RandomFilters.CreateAny(() => random.Next(0, 1), 3, maxBlur: i % 4 == 0 ? 90 : 20, maxOffset: 12, rect.Rect, scale);
                }
                while (place == "SeamlessLayer" && !ReadsSource(filter.Graph)); // AFloodInASeamlessLayer_IsAShape compares these, whose samples stay
                var layer = new LayerOptions
                {
                    BackdropFilter = filter, BackdropArea = rect,
                    IsCutOnce = random.NextInt(2) == 0, Opacity = j == 1 ? random.Next(0.3, 1) : 1, BlendMode = mode,
                };
                var isGroup = layer.IsCutOnce || j == 1;
                actions.Add(recorder =>
                {
                    using var panel = recorder.Layer(layer, matrix);
                    recorder.Draw(content);
                });
                var actual = DrawAll(actions);
                Assert.AreEqual(default, painter.Result);

                // A panel that is no group is drawn with the samples of a seamless layer around it. A corner is a path of lines there, and no formula: with a
                // second contour, it is one here too.
                var hasSamples = place == "SeamlessLayer" && !isGroup;
                var coverage = painter.Draw(recorder =>
                {
                    using var clip = hasSamples ? recorder.Clip(new PathBuilder().AddRoundedRect(rect).AddRect(new(0, -2000, 1, -1999)).Build(), matrix) : recorder.Clip(rect, matrix);
                    recorder.FillRect(s_view, Colors.White);
                });
                var above = GetPixels(painter.Draw(recorder =>
                {
                    using var group = recorder.Layer(new LayerOptions { IsCutOnce = true, IsSeamless = hasSamples }, matrix);
                    recorder.Draw(content);
                }, options), space);

                // The samples of two edges in a pixel know where they cross. They are lost where a panel reads what is below it: with a GPU everywhere, and without one in
                // the cells of the panel.
                var withSamples = hasSamples && kind == PainterKind.Cpu ? DrawAll([.. actions[..^1], recorder => recorder.Draw(content, matrix)]) : null;
                var area = matrix.TransformBounds(rect.Rect).RoundOut();
                var source = new FilterPixels(area.Width, area.Height, (x, y) => before.Get(area.Left + x, area.Top + y, drawn, ImageTile.Clamp));
                var result = new GraphReference(source, space, scale, isArea: true) { Origin = new(matrix.M31 - area.Left, matrix.M32 - area.Top) }.Apply(filter);
                for (var k = 0; k < actual.Length; k++)
                {
                    var (x, y) = (k % Width, k / Width);
                    var (expected, group) = (before[x, y], default(Vector4D));
                    if (drawn.Contains(new Point32(x, y)))
                    {
                        group = (above[x, y] + result[x - area.Left, y - area.Top] * coverage[k].W * (1 - above[x, y].W)) * layer.Opacity;
                        expected = ReferenceBlender.Blend(group, expected, mode);
                        if (mode is BlendMode.ColorBurn or BlendMode.ColorDodge)
                        {
                            // They divide by a number that can be nearly 0. So how the target has rounded the color below decides a lot.
                            var (color, rest) = (before[x, y] with { W = 0 }, new Vector4D(0, 0, 0, before[x, y].W));
                            var (low, high) = (ReferenceBlender.Blend(group, color * (1 - Rounding) + rest, mode), ReferenceBlender.Blend(group, color * (1 + Rounding) + rest, mode));
                            expected = GetNearest(FilterReference.Convert(actual[k], BlendSpace.Linear, space), low, high);
                        }
                        else if (mode is BlendMode.Hue or BlendMode.Saturation)
                        {
                            // They divide by the difference of the numbers in one color, which is small near gray. So how each of them was rounded decides a lot.
                            var (low, high) = (expected, expected);
                            for (var corner = 0; corner < 8; corner++)
                            {
                                var other = mode == BlendMode.Hue ? ReferenceBlender.Blend(Round(group, corner), before[x, y], mode) : ReferenceBlender.Blend(group, Round(before[x, y], corner), mode);
                                (low, high) = (GetNearest(low, other, new(-1, -1, -1, -1)), GetNearest(high, other, new(2, 2, 2, 2)));
                            }
                            expected = GetNearest(FilterReference.Convert(actual[k], BlendSpace.Linear, space), low, high);
                        }
                    }
                    expected = FilterReference.Convert(expected, space, BlendSpace.Linear);
                    if (withSamples is not null && coverage[k].W == 0 && Vector4.Distance(withSamples[k], actual[k]) < Vector4.Distance((Vector4)expected, actual[k]))
                    {
                        expected = withSamples[k];
                    }
                    Compare(ref worst, expected, actual[k],
                        () => string.Create(CultureInfo.InvariantCulture, $"Picture {i}, panel {j} {rect} in {drawn}, scale {scale}, {FilterGraphRenderingTests.GetText(filter)}, group: {isGroup}, {mode}, pixel {x}, {y} with {group} over {before[x, y]}, coverage {coverage[k].W}, content {above[x, y]}"));
                }
            }

            Vector4[] DrawAll(List<Action<PictureRecorder>> actions) => painter.Draw(recorder =>
            {
                using var clip = place == "Frame" ? default : recorder.Clip(new RectF64(drawn.Left, drawn.Top, drawn.Right, drawn.Bottom));
                using var parent = place == "Frame" ? default : recorder.Layer(place switch
                {
                    "FilteredLayer" => new LayerOptions { Blur = 1e-6 }, // Less than what changes a pixel
                    _ => new LayerOptions { BlendMode = BlendMode.Plus, IsSeamless = place == "SeamlessLayer" }, // With another mode, it stays a layer
                });
                foreach (var action in actions)
                {
                    action(recorder);
                }
            }, options);
        }
        TestContext.WriteLine(worst.Text);
        Assert.IsLessThan(4 * Step, worst.Error, worst.Text);

        // Three bits choose whether a number of a color is a little larger or smaller. The alpha is the same for all of them.
        static Vector4D Round(Vector4D color, int corner)
            => new(color.X * Get(corner & 1), color.Y * Get(corner & 2), color.Z * Get(corner & 4), color.W);

        static double Get(int bit) => bit == 0 ? 1 - Rounding / 2 : 1 + Rounding / 2;
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb)]
    public void AFilterOfTheLayer_ChangesItsBackdropToo(PainterKind kind, BlendSpace space)
    {
        // The filter of the layer reads what is beside the pixels that are compared. So these are only in the middle, and all is drawn where it reads.
        const int stride = Width + 2 * Margin, rows = Height + 2 * Margin;
        using var painter = new TestPainter(kind, stride, rows);
        var random = new RandomNumbers(21);
        var (options, move, worst) = (new RenderOptions { BlendSpace = space }, Matrix3x2F64.CreateTranslation(Margin, Margin), (Error: 0.0, Text: ""));
        for (var i = 0; i < 24; i++)
        {
            var (below, content) = (LayerFilterRenderingTests.CreateContent(random), LayerFilterRenderingTests.CreateContent(random));
            var hasGround = i % 2 == 0 || space == BlendSpace.EncodedSrgb;
            var scale = i % 3 == 0 ? new SizeF64(random.Next(0.6, 1.2), random.Next(0.6, 1.2)) : new SizeF64(1, 1);
            var matrix = Matrix3x2F64.CreateScale(scale.Width, scale.Height) * move;
            var rect = new RoundedRectF64(RectF64.FromPoints(new(random.Next(-40, 80), random.Next(-40, 60)), new(random.Next(80, 200), random.Next(60, 160))), random.Next(0, 25));
            var layer = new LayerOptions { BackdropFilter = RandomFilters.CreateAny(() => random.Next(0, 1), 2, 20, 12, rect.Rect, scale), BackdropArea = rect, Opacity = i % 4 == 0 ? 1 : 0.7 };
            var blur = random.Next(1, 12);
            layer = i % 4 == 1 ? layer with { Blur = blur } : layer with { Filter = RandomFilters.CreateAny(() => random.Next(0, 1), 3, 8, 8, rect.Rect, scale) };
            var before = GetPixels(painter.Draw(DrawBelow, options), space);
            var actual = painter.Draw(recorder =>
            {
                DrawBelow(recorder);
                using var clip = recorder.Clip(new RectF64(Margin, Margin, Margin + Width, Margin + Height));
                using var panel = recorder.Layer(layer, matrix);
                recorder.Draw(content);
            }, options);
            Assert.AreEqual(default, painter.Result);
            var coverage = painter.Draw(recorder =>
            {
                using var clip = recorder.Clip(rect, matrix);
                recorder.FillRect(new(0, 0, stride, rows), Colors.White);
            });
            var above = GetPixels(painter.Draw(recorder =>
            {
                using var group = recorder.Layer(new LayerOptions { IsCutOnce = true }, matrix);
                recorder.Draw(content);
            }, options), space);
            var area = matrix.TransformBounds(rect.Rect).RoundOut();
            var source = new FilterPixels(area.Width, area.Height, (x, y) => before.Get(area.Left + x, area.Top + y, before.Area, ImageTile.Clamp));
            var result = new GraphReference(source, space, scale, isArea: true) { Origin = new(matrix.M31 - area.Left, matrix.M32 - area.Top) }.Apply(layer.BackdropFilter!);
            var group = new FilterPixels(stride, rows, (x, y) => above[x, y] + result[x - area.Left, y - area.Top] * coverage[y * stride + x].W * (1 - above[x, y].W));
            group = new GraphReference(group, space, scale) { Origin = new(matrix.M31, matrix.M32) }.Apply(layer.Filter ?? new BlurFilter(blur));
            for (var k = 0; k < Width * Height; k++)
            {
                var (x, y) = (Margin + k % Width, Margin + k / Width);
                var color = group[x, y] * layer.Opacity;
                Compare(ref worst, FilterReference.Convert(color + before[x, y] * (1 - color.W), space, BlendSpace.Linear), actual[y * stride + x], () => string.Create(CultureInfo.InvariantCulture,
                    $"Picture {i}, panel {rect}, scale {scale}, below {FilterGraphRenderingTests.GetText(layer.BackdropFilter!)}, layer {(layer.Filter is { } filter ? FilterGraphRenderingTests.GetText(filter) : $"blur {blur}")}, pixel {k % Width}, {k / Width}"));
            }

            void DrawBelow(PictureRecorder recorder)
            {
                if (hasGround)
                {
                    recorder.FillRect(new(0, 0, stride, rows), Colors.SlateGray);
                }
                recorder.Draw(below, move);
            }
        }
        TestContext.WriteLine(worst.Text);
        Assert.IsLessThan(4 * Step, worst.Error, worst.Text);
    }

    // The first node is always the source.
    private static bool ReadsSource(FilterGraph graph) => graph.Nodes.Length == 1 || graph.Nodes.ToArray().Any(node => graph.GetInputs(node).Contains(0));

    private static Vector4D GetNearest(Vector4D color, Vector4D first, Vector4D second)
    {
        return new(Get(color.X, first.X, second.X), Get(color.Y, first.Y, second.Y), Get(color.Z, first.Z, second.Z), Get(color.W, first.W, second.W));

        static double Get(double value, double first, double second) => Math.Clamp(value, Math.Min(first, second), Math.Max(first, second));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABlurWithTheLastPixels_LooksLikeTheShortForm(PainterKind kind)
    {
        // On an opaque ground, what is drawn over it replaces it. The area covers the target, or a glass with another matrix would see what is beside its area. This
        // target has numbers above 1, and only a step of a filter cuts the ones that a matrix gives.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(22);
        for (var i = 0; i < 12; i++)
        {
            var below = LayerFilterRenderingTests.CreateContent(random);
            var matrix = i % 3 == 0 ? Matrix3x2F64.Identity : LayerFilterRenderingTests.CreateSlantedMatrix(random);
            var blur = random.Next(4, 60);
            var colors = i % 2 == 0 ? ColorMatrix.CreateSaturation(1.6) : (ColorMatrix?)null;
            LayerFilter filter = new BlurFilter(blur) { Edges = ImageTile.Clamp };
            filter = colors is { } changed ? new ColorMatrixFilter(changed) { Input = filter } : filter;
            RectF64 area = new(-2000, -2000, 2000, 2000);
            var expected = Draw(recorder => recorder.DrawBackdrop(area, new Backdrop { Blur = blur, ColorMatrix = colors }, matrix));
            var actual = Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = area }, matrix);
            });
            CheckEqual([.. expected.Select(static color => Vector4.Clamp(color, Vector4.Zero, Vector4.One))], [.. actual.Select(static color => Vector4.Clamp(color, Vector4.Zero, Vector4.One))],
                0.004, $"Picture {i}, blur {blur}, {matrix}");

            Vector4[] Draw(Action<PictureRecorder> draw) => painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.SlateGray);
                recorder.Draw(below);
                draw(recorder);
            });
        }
    }

    /// <summary>Beyond the target, the last pixels are repeated. So a panel that is much longer looks like one that ends a little behind it, also where it reads at its other end.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AHugeArea_NeedsNoMoreThanASmallOne(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var below = LayerFilterRenderingTests.CreateContent(new(28));
        foreach (var edges in (ImageTile[])[ImageTile.Clamp, ImageTile.Repeat, ImageTile.Mirror])
        {
            // The blur reads the target itself, or what other steps make of its colors.
            var gray = new ColorMatrixFilter(ColorMatrix.CreateGrayscale(0.5)) { Input = new CropFilter(new(0, 0, 500_000_000, 500_000_000)) };
            var filter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = new BlurFilter(8) { Edges = edges, Input = gray } };
            CheckEqual(Draw(2 * Width, 2 * Height), Draw(400_000_000, 300_000_000), 0.004, $"{edges}");
            Assert.AreEqual(default, painter.Result);

            Vector4[] Draw(double right, double bottom) => painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.SlateGray);
                recorder.Draw(below);
                using var layer = recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(30, 20, right, bottom) });
            });
        }
    }

    /// <summary>The first pixels of a repeated area read the last ones, which are far beyond the target, also if another step comes before.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ARepeatedPicture_HasItsLastPixels(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var filter = new BlurFilter(new SizeF64(20, 0)) { Edges = ImageTile.Repeat, Input = new BlurFilter(new SizeF64(20, 0)) { Edges = ImageTile.Clamp } };
        foreach (var width in (int[])[2000, 20_000])
        {
            var pixels = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.Black);
                recorder.FillRect(new(Width / 2, 0, Width, Height), Color.FromLinear(1, 0, 0)); // It goes on beyond the target
                using var layer = recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = new RectF64(0, 0, width, 8) });
            });

            // Almost a half of what the first pixel reads is on the other side.
            var first = pixels[4 * Width];
            Assert.IsInRange(0.45f, 0.5f, first.X, $"{width}: {first}");
            Assert.IsGreaterThan(0.99f, first.W, $"{width}: {first}");
        }
    }

    /// <summary>A window with several passes reads all pixels of a backdrop up to its edges, and none beside them.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ALargeWindow_ReadsABackdropUpToItsEdges(PainterKind kind)
    {
        const int size = 32, left = 30, top = 20;
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var radius in (int[])[3, 8, 9, 15, 20, 31, 32, 1000, 1 << 29])
        {
            foreach (var place in (int[])[0, 8, 23, 31])
            {
                foreach (var isRow in (bool[])[true, false])
                {
                    var pixels = painter.Draw(recorder =>
                    {
                        // The stripes beside the area are not seen.
                        recorder.FillRect(new(0, 0, Width, Height), Colors.Blue);
                        recorder.FillRect(new(left, top, left + size, top + size), Colors.Black);
                        recorder.FillRect(isRow ? new(left + place, top, left + place + 1, top + size) : new(left, top + place, left + size, top + place + 1), Colors.Red);
                        using var panel = recorder.Layer(new LayerOptions
                        {
                            BackdropFilter = new MorphologyFilter(isRow ? new(radius, 0) : new(0, radius)) { IsDilation = true }, BackdropArea = new RoundedRectF64(new(left, top, left + size, top + size), 0),
                        });
                    });
                    for (var i = 0; i < size; i++)
                    {
                        var pixel = isRow ? pixels[(top + 5) * Width + left + i] : pixels[(top + i) * Width + left + 5];
                        Assert.AreEqual(new Vector4(Math.Abs(i - place) <= radius ? 1 : 0, 0, 0, 1), pixel, $"{i} with a stripe at {place} and a radius of {radius}, {(isRow ? "row" : "column")}");
                    }
                }
            }
        }
    }

    /// <summary>A step can give a color to pixels without one. Then nothing has to be below the layer, and the clip can hide the place of the panel itself.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShadowOfAFill_IsSeenWithoutItsPanel(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var fill = new ColorMatrixFilter(new ColorMatrix(default, default, default, default, new(1, 0, 0, 1)));
        var pixels = painter.Draw(recorder =>
        {
            using var clip = recorder.Clip(new RectF64(64, 0, 96, 32));
            using var layer = recorder.Layer(new LayerOptions { BackdropFilter = fill, BackdropArea = new RectF64(0, 0, 32, 32), Filter = new DropShadowFilter(new(64, 0), 0, Colors.Black) });
        });
        Assert.AreEqual((new Vector4(0, 0, 0, 1), Vector4.Zero, Vector4.Zero), (pixels[16 * Width + 80], pixels[16 * Width + 16], pixels[40 * Width + 80]));
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropWithLargerPixels_IsReported(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Draw(8);
        Assert.AreEqual(default, painter.Result);
        Draw(1024);
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, painter.Result);

        void Draw(double blur) => painter.Draw(recorder =>
        {
            recorder.FillRect(new(10, 10, 60, 60), Colors.Red);
            using var layer = recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(blur) { Edges = ImageTile.Mirror }, BackdropArea = s_view });
        });
    }

    /// <summary>In a seamless layer, the panel and a shape over it cover the same samples. So nothing of the backdrop is around the shape.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AShapeOverItsPanel_HidesIt(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var panel = new RoundedRectF64(new(30.3, 20.6, 90.7, 60.4), 12);
        var transform = Matrix3x2F64.CreateRotation(0.2, new(60, 40));
        foreach (var filter in (LayerFilter?[])[null, new DropShadowFilter(new(1, 1), 2, Colors.Lime)])
        {
            var expected = Draw(new LayerOptions { IsSeamless = true, Filter = filter });
            CheckEqual(expected, Draw(new LayerOptions { IsSeamless = true, Filter = filter, BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)), BackdropArea = panel }), 0.002, $"{filter}");
        }

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Colors.Yellow);
            using var layer = recorder.Layer(options, transform);
            recorder.FillRect(new(100, 60, 110, 70), Colors.Blue); // A single shape would need no samples
            recorder.FillRoundedRect(panel, Colors.Red);
        });
    }

    /// <summary>A panel that reads nothing leaves the samples of a seamless layer as they are. So it looks like a shape with its color.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    public void AFloodInASeamlessLayer_IsAShape(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(29);
        for (var i = 0; i < 12; i++)
        {
            var (below, content) = (LayerFilterRenderingTests.CreateContent(random), LayerFilterRenderingTests.CreateContent(random));
            var matrix = i % 2 == 0 ? Matrix3x2F64.Identity : LayerFilterRenderingTests.CreateSlantedMatrix(random);
            var color = Color.FromLinear(random.Next(0, 1), random.Next(0, 1), random.Next(0, 1), i % 3 == 0 ? 1 : random.Next(0.2, 1));
            var expected = Draw(recorder => recorder.FillRoundedRect(s_panel, color, matrix));
            var actual = Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BackdropFilter = new FloodFilter(color), BackdropArea = s_panel }, matrix);
            });
            CheckEqual(expected, actual, 0.004, $"Picture {i}, {matrix}");

            Vector4[] Draw(Action<PictureRecorder> draw) => painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.SlateGray);
                using var layer = recorder.Layer(new LayerOptions { IsSeamless = true });
                recorder.Draw(below);
                draw(recorder);
                recorder.Draw(content);
            });
        }
    }

    /// <summary>A layer that fills everything can be in another one. Neither gets larger pixels, and a panel in them is not left out.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void APanelInLayersWithoutAnEnd_HasRoom(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var fill = new ColorMatrixFilter(new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, Vector4.UnitW, new(0, 0, 0, 0.5f)));
        var panel = new LayerOptions { BackdropFilter = new BlurFilter(27) { Edges = ImageTile.Mirror }, BackdropArea = new RectF64(60, 20, 72, 57) };
        painter.Draw(recorder => Draw(recorder, new BlurFilter(3) { Input = fill }));
        Assert.AreEqual(default, painter.Result);

        // This blur reads what is so far away that a pixel of the content is larger than the panel.
        painter.Draw(recorder => Draw(recorder, new BlurFilter(1e6) { Input = fill }));
        Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, painter.Result);

        void Draw(PictureRecorder recorder, LayerFilter filter)
        {
            recorder.FillRect(s_view, Colors.SlateGray);
            using var outer = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(20, 10, 90, 50), Colors.Orange);
            using var middle = recorder.Layer(new LayerOptions { Filter = filter });
            recorder.FillRect(new(40, 10, 100, 50), Colors.Red);
            using var inner = recorder.Layer(panel);
        }
    }

    /// <summary>
    /// A layer whose own filter reads far away needs what is behind it for all of these pixels, and not only for the ones of the target. The steps of the backdrop
    /// get larger pixels then. With the ones of the target, they would have no room, and a renderer without a GPU would look for it in each small part of the frame.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropBehindAFilterThatReadsFar_HasRoom(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var blur = new BlurFilter(3000);
        var inversion = new ColorMatrixFilter(ColorMatrix.CreateInversion(1));
        foreach (var filter in (LayerFilter[])[blur, new BlurFilter(3000) { Input = new OffsetFilter(new(1, 0)) }])
        {
            foreach (var hasInnerBackdrop in (bool[])[false, true])
            {
                var pixels = painter.Draw(recorder =>
                {
                    recorder.FillRect(s_view, Color.FromLinear(0.25f, 0.5f, 1));
                    using var layer = recorder.Layer(new LayerOptions { Filter = filter, BackdropFilter = new BlurFilter(8) { Edges = ImageTile.Clamp, Input = inversion }, BackdropArea = s_view.Inflate(20_000) });
                    if (hasInnerBackdrop)
                    {
                        recorder.DrawBackdrop(new RectF64(20, 20, 60, 60), new Backdrop { Blur = 6 }); // It can read all of the layer
                    }
                });
                var text = $"{filter}, inner backdrop: {hasInnerBackdrop}";
                Assert.AreEqual(new RenderResult { ReducedBy = RenderLimitKinds.LayerPixels }, painter.Result, text);
                foreach (var place in (int[])[0, Width - 1, (Height / 2 * Width) + Width / 2, Width * Height - 1])
                {
                    Assert.IsLessThan(0.004, Vector4D.GetError(new Vector4(0.75f, 0.5f, 0, 1), pixels[place]), $"{pixels[place]} at {place}, {text}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ALayerThatIsNoGroup_LooksLikeOne(PainterKind kind)
    {
        // Its commands are drawn without it, with its matrix.
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(23);
        for (var i = 0; i < 20; i++)
        {
            var (below, content) = (LayerFilterRenderingTests.CreateContent(random), LayerFilterRenderingTests.CreateContent(random));
            var matrix = i % 4 == 0 ? Matrix3x2F64.Identity : LayerFilterRenderingTests.CreateSlantedMatrix(random);
            var options = new LayerOptions { BackdropFilter = RandomFilters.CreateAny(() => random.Next(0, 1), 3, 20, 12, s_panel.Rect, new(1, 1)), BackdropArea = s_panel };
            var expected = Draw(options with { IsCutOnce = true });
            Assert.IsFalse(expected.AsSpan().SequenceEqual(Draw(new() { IsCutOnce = true })), $"Picture {i} shows no backdrop");
            CheckEqual(expected, Draw(options), 0.004, $"Picture {i}, {matrix}");

            Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
            {
                recorder.Draw(below);
                using var layer = recorder.Layer(options, matrix);
                recorder.Draw(content);
                recorder.FillRect(new(40, 30, 60, 50), Colors.Gold, Matrix3x2F64.CreateTranslation(3, 4));
                using var clip = recorder.Clip(new RoundedRectF64(new(70, 40, 110, 80), 8), Matrix3x2F64.CreateRotation(0.1));
                recorder.FillRect(s_view, Colors.Teal.WithAlpha(0.6f));
            });
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheSourceAsABackdrop_IsAGroupThatChangesNothing(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var content = LayerFilterRenderingTests.CreateContent(new(24));
        foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.Multiply, BlendMode.DestinationIn])
        {
            var expected = Draw(new() { IsCutOnce = true, Opacity = 0.7, BlendMode = mode });
            CollectionAssert.AreEqual(expected, Draw(new() { BackdropFilter = LayerFilter.Source, BackdropArea = s_panel, Opacity = 0.7, BlendMode = mode }), $"{mode}");
        }

        // Without a filter, the area has no effect either.
        CollectionAssert.AreEqual(Draw(default), Draw(new() { BackdropArea = s_panel }));

        Vector4[] Draw(LayerOptions options) => painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, Width, 50), Colors.Teal);
            using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 100, 80), 9));
            using var layer = recorder.Layer(options);
            recorder.Draw(content);
        });
    }

    /// <summary>What CSS says of an element with <c>opacity</c>, <c>mask</c> or <c>clip-path</c>: they change it with its backdrop.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AMaskAndAClip_CutTheBackdropToo(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var backdrop = new LayerOptions { BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = new BlurFilter(8) { Edges = ImageTile.Mirror } }, BackdropArea = s_panel, IsCutOnce = true };
        var below = Draw(null, hasMask: false, clip: null);
        var panel = Draw(backdrop, hasMask: false, clip: null);
        CheckMix(0.25, Draw(backdrop with { Opacity = 0.25 }, hasMask: false, clip: null), "Opacity");

        // The mask is half as strong on the left, and hides the right side.
        var actual = Draw(backdrop, hasMask: true, clip: null);
        CheckMix(0.5, actual, "Mask", static x => x < 80);
        CheckMix(0, actual, "Hidden", static x => x >= 80);

        // An edge of the clip in the middle of a pixel, where both the backdrop and what is on it are cut once
        actual = Draw(backdrop, hasMask: false, new(0, 0, 80.5, Height));
        CheckMix(1, actual, "In the clip", static x => x < 80);
        CheckMix(0.5, actual, "Edge of the clip", static x => x == 80);
        CheckMix(0, actual, "Beside the clip", static x => x > 80);

        void CheckMix(double share, Vector4[] actual, string text, Func<int, bool>? isIn = null)
        {
            for (var i = 0; i < actual.Length; i++)
            {
                if (isIn?.Invoke(i % Width) != false)
                {
                    var expected = (Vector4D)below[i] * (1 - share) + (Vector4D)panel[i] * share;
                    Assert.IsLessThan(0.004, Vector4D.GetError(expected, actual[i]), $"{text}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {(Vector4)expected}");
                }
            }
        }

        Vector4[] Draw(LayerOptions? options, bool hasMask, RectF64? clip) => painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Colors.White);
            recorder.FillEllipse(new(20, 30, 90, 110), Colors.Red);
            recorder.FillRect(new(70, 10, 100, 100), Colors.Blue);
            if (options is not { } layer)
            {
                return;
            }
            using var cut = clip is { } rect ? recorder.Clip(rect) : default;
            using var group = recorder.Layer(layer);
            recorder.FillRect(new(60, 40, 120, 60), Colors.Gold);
            if (hasMask)
            {
                using var mask = recorder.Layer(new LayerOptions { BlendMode = BlendMode.DestinationIn });
                recorder.FillRect(new(-10, -10, 80, Height + 10), Colors.White.WithAlpha(0.5f));
            }
        });
    }

    /// <summary>A region cuts the finished layer. A backdrop in this layer still sees all of its content, as if the region were not there.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropInALayer_SeesWhatARegionCuts(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var crop = new CropFilter(new(50, 10, 60, 110));
        var ground = new FloodFilter(Colors.Black) { Region = new(0, 10, 100, 110) };
        foreach (var inner in (LayerOptions[])[
            new() { BackdropFilter = new OffsetFilter(new(40, 0)), BackdropArea = new RectF64(0, 0, 100, Height) },
            new() { Filter = LayerFilter.Source, BackdropFilter = new OffsetFilter(new(40, 0)), BackdropArea = new RectF64(0, 0, 100, Height), Opacity = 0.5 }])
        {
            foreach (var filter in (LayerFilter[])[crop, new MergeFilter(ground, crop), new CropFilter(new(50, 10, 60, 110)) { Input = new BlurFilter(new SizeF64(0, 1)) }])
            {
                foreach (var area in (Rect32?[])[null, new(52, 40, 57, 80)])
                {
                    var pixels = painter.Draw(recorder =>
                    {
                        using var outer = recorder.Layer(new LayerOptions { Filter = filter });
                        recorder.FillRect(new(10, 0, 20, Height), Colors.Red);
                        recorder.FillRect(new(50, 0, 60, Height), Colors.Blue);
                        using var layer = recorder.Layer(inner);
                    }, new RenderOptions { BlendSpace = BlendSpace.Linear, Background = Colors.White, Area = area is { } part ? new PixelArea(part) : default });
                    var expected = inner.Opacity < 1 ? new Vector4D(0.5, 0, 0.5, 1) : new Vector4D(1, 0, 0, 1);
                    Assert.IsLessThan(0.004, Vector4D.GetError(expected, pixels[60 * Width + 55]), $"{filter}, {area}: {pixels[60 * Width + 55]}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void OnlyWhatIsBelowTheLayer_IsSeen(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var options = new LayerOptions { BackdropFilter = new BlurFilter(16), BackdropArea = s_view, IsCutOnce = true };
        var expected = painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, 80, Height), Colors.Red);
            using var layer = recorder.Layer(options);
        });
        Assert.IsTrue(expected[60 * Width + 84].W is > 0.1f and < 0.45f);

        // Not what was in the target before the picture: it is mixed with the finished picture.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 80, Height), Colors.Red);
        using (recorder.Layer(options))
        {
        }
        var pixels = painter.Draw(recorder, ground: new(0, 1, 0, 1));
        CheckEqual([.. expected.Select(static color => color + new Vector4(0, 1, 0, 1) * (1 - color.W))], pixels, 0.001, "Over a target");

        // Not what the layer draws itself, and not what is around a layer in which this one is.
        pixels = painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, 80, Height), Colors.Red);
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(100, 0, 140, Height), Colors.Blue);
        });
        CheckEqual([.. expected.Select(static (color, i) => i % Width is >= 100 and < 140 ? new(0, 0, 1, 1) : color)], pixels, 0.001, "With a shape");
        pixels = painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, 80, Height), Colors.Red);
            using var parent = recorder.Layer(new LayerOptions { Opacity = 0.5 });
            using var layer = recorder.Layer(options);
        });
        CheckEqual([.. expected.Select(static (_, i) => i % Width < 80 ? new(1, 0, 0, 1) : Vector4.Zero)], pixels, 0, "In a layer");

        // Nothing is below it.
        CheckEqual(new Vector4[Width * Height], painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(options);
        }), 0, "Nothing");
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void ChangedNumbers_AreTheOnesOfAnotherFilter(PainterKind kind)
    {
        // The step that is in both graphs changes in both.
        using var painter = new TestPainter(kind, Width, Height);
        var (blur, matrix) = (new BlurFilter(3), ColorMatrix.CreateSepia(1));
        var colors = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Input = blur };
        var expected = Draw(new ColorMatrixFilter(matrix) { Input = new BlurFilter(new SizeF64(1, 9)) }, new BlurFilter(new SizeF64(1, 9)));
        CollectionAssert.AreEqual(expected, Draw(colors, blur, new(colors, matrix), new(blur, new SizeF64(1, 9))));
        CollectionAssert.AreNotEqual(expected, Draw(colors, blur));

        Vector4[] Draw(LayerFilter below, LayerFilter filter, params ReadOnlySpan<FilterChange> changes)
        {
            var recorder = new PictureRecorder();
            recorder.Draw(LayerFilterRenderingTests.CreateContent(new(25)));
            using (recorder.Layer(new LayerOptions { BackdropFilter = below, BackdropArea = s_panel, Filter = filter }, changes))
            {
                recorder.FillRect(new(60, 40, 90, 60), Colors.Gold);
            }
            return painter.Draw(recorder);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void FewTextures_AreEnough(int maxTextures)
    {
        using var painter = new TestPainter(PainterKind.Gpu, Width, Height);
        using var small = new TestPainter(PainterKind.Gpu, Width, Height, maxTextures: maxTextures);
        var random = new RandomNumbers(26);
        for (var i = 0; i < 10; i++)
        {
            var recorder = new PictureRecorder();
            for (var j = 0; j < 4; j++)
            {
                recorder.Draw(LayerFilterRenderingTests.CreateContent(random));
                using var layer = recorder.Layer(new LayerOptions
                {
                    BackdropFilter = RandomFilters.CreateAny(() => random.Next(0, 1), 4, 20, 10, s_panel.Rect, new(1, 1)), BackdropArea = s_panel, Opacity = 0.8, Blur = j == 2 ? 5 : 0,
                }, Matrix3x2F64.CreateTranslation(j * 9, j * 7));
                recorder.Draw(LayerFilterRenderingTests.CreateContent(random));
            }
            var picture = recorder.Finish();
            CollectionAssert.AreEqual(painter.Draw(recorder => recorder.Draw(picture)), small.Draw(recorder => recorder.Draw(picture)), $"Picture {i}");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithoutMemory_OnlyTheBackdropOrTheLayerIsMissing(bool hasFilter)
    {
        var textures = 0;
        Predicate<int> isFailing = static _ => false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (resource is Texture { Format: PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_Float } && isFailing(textures++))
                {
                    throw new GraphicsException("There is no memory.");
                }
            },
        });
        using var target = new GpuTarget(Width, Height, hasDepth: true, device: device);
        using var other = new VulkanRenderer(device);
        var recorder = Record(hasLayer: true, hasBackdrop: true);
        var result = default(RenderResult);
        var all = Draw(other, recorder);
        var count = textures;
        Assert.IsGreaterThan(3, count);
        Vector4[][] others = [Draw(other, Record(hasLayer: true, hasBackdrop: false)), Draw(other, Record(hasLayer: false, hasBackdrop: false))];
        var found = new int[2];

        // The first two are the working target of the whole frame and its depth. Without them, there is an exception.
        for (var i = 2; i < count; i++)
        {
            using var renderer = new VulkanRenderer(device);
            isFailing = index => index == i;
            var actual = Draw(renderer, recorder);
            var kind = Array.FindIndex(others, other => other.Zip(actual).All(static pair => Vector4D.GetError(pair.First, pair.Second) <= 0.001)); // It still goes through a working target
            Assert.IsGreaterThanOrEqualTo(0, kind, $"Texture {i} of {count}, {result}: {GetDifference(others[0], actual)} to the layer alone, {GetDifference(others[1], actual)} to no layer");
            found[kind]++;
            isFailing = static _ => false;
            CollectionAssert.AreEqual(all, Draw(renderer, recorder), $"After texture {i}");
        }
        Assert.IsTrue(found is [> 0, > 0], $"{found[0]} times without the backdrop, {found[1]} times without the layer");

        static string GetDifference(Vector4[] expected, Vector4[] actual)
        {
            var pixels = Enumerable.Range(0, actual.Length).Where(i => Vector4D.GetError(expected[i], actual[i]) > 0.001).ToArray();
            return pixels.Length == 0 ? "none" : $"{pixels.Length} pixels, such as {pixels[0] % Width}, {pixels[0] / Width}: {actual[pixels[0]]} instead of {expected[pixels[0]]}";
        }

        Vector4[] Draw(VulkanRenderer renderer, PictureRecorder recorder)
        {
            textures = 0;
            return target.Draw(commands => result = renderer.Render(commands, target.Framebuffer, recorder, default));
        }

        PictureRecorder Record(bool hasLayer, bool hasBackdrop)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(s_view, Colors.White);
            recorder.FillRect(new(30, 30, 90, 90), Colors.Red);
            if (hasLayer)
            {
                using var layer = recorder.Layer(new LayerOptions
                {
                    BackdropFilter = hasBackdrop ? new BlurFilter(20) { Edges = ImageTile.Mirror } : null, BackdropArea = s_panel, Opacity = 0.9, Blur = hasFilter ? 4 : 0,
                });
                recorder.FillRect(new(60, 40, 90, 60), Colors.Gold);
            }
            recorder.FillRect(new(100, 10, 150, 50), Colors.Teal.WithAlpha(0.5f));
            return recorder;
        }
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnyNumbers_DoNoHarm(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(27);
        var reference = new PictureRecorder();
        reference.FillRect(new(10, 10, 60, 60), Colors.Red);
        using (reference.Layer(new LayerOptions { BackdropFilter = new BlurFilter(12) { Edges = ImageTile.Mirror }, BackdropArea = s_panel, Opacity = 0.5 }))
        {
        }
        var expected = painter.Draw(reference);
        for (var i = 0; i < 300; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, 90, 80), Colors.White);
            for (var j = 0; j < 4; j++)
            {
                LayerFilter filter = new BlurFilter(new SizeF64(NextLength(), NextLength())) { Edges = (ImageTile)random.NextInt(4), BlendSpace = (BlendSpace)random.NextInt(2) };
                filter = random.NextInt(3) switch
                {
                    0 => new ColorMatrixFilter(new(CreateRow(), CreateRow(), CreateRow(), CreateRow(), CreateRow())) { Input = filter },
                    1 => new DropShadowFilter(new(NextLength(), NextLength()), NextLength(), Colors.Black) { Input = filter },
                    _ => filter,
                };
                var rect = random.NextInt(2) == 0 ? s_view : new RectF64(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());
                using var layer = recorder.Layer(new LayerOptions
                {
                    BackdropFilter = filter, BackdropArea = new(rect, random.NextInt(2) == 0 ? 5 : random.NextAny()), Opacity = random.NextInt(2) == 0 ? 1 : 0.7, Blur = random.NextInt(3) == 0 ? NextLength() : 0,
                    IsSeamless = random.NextInt(3) == 0,
                }, random.NextInt(3) == 0 ? CreateMatrix() : Matrix3x2F64.Identity);
                recorder.FillEllipse(new(20, 10, random.NextFinite(), 90), Colors.Red.WithAlpha(0.5f));
            }
            var picture = recorder.Finish();
            recorder.Draw(picture, i % 4 == 0 ? CreateMatrix() : Matrix3x2F64.Identity);
            painter.Draw(recorder);
        }

        // The device is not lost, and nothing stays from these frames.
        CollectionAssert.AreEqual(expected, painter.Draw(reference));

        // A number that is not finite hides the layer, so most of them are.
        double NextLength() => random.NextInt(3) switch { 0 => random.NextInt(20), 1 => random.NextInt(8) == 0 ? random.NextAny() : 0, _ => random.NextFinite() };

        Matrix3x2F64 CreateMatrix() => new(random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny(), random.NextAny());

        Vector4 CreateRow() => new(CreateNumber(), CreateNumber(), CreateNumber(), CreateNumber());

        float CreateNumber() => random.NextInt(20) == 0 ? (float)random.NextFinite() : (float)random.Next(-1, 2);
    }

    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void CopiesOfALayer_HaveALimit(PainterKind kind, bool isBlurred)
    {
        // 4^12 layers as large as the target. The frame ends, and what was drawn before the limit is right.
        using var painter = new TestPainter(kind, Width, Height);
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BackdropFilter = new BlurFilter(60) { Edges = ImageTile.Mirror }, BackdropArea = s_view, IsCutOnce = true, Blur = isBlurred ? 1 : 0 }))
        {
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
        var pixels = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Color.FromLinear(0, 1, 0));
            recorder.Draw(picture);
        });
        Assert.IsLessThan(0.02, Vector4D.GetError(new Vector4(0, 1, 0, 1), pixels[Width * 50 + 50]), $"{pixels[Width * 50 + 50]}");
        Assert.AreNotEqual(RenderLimitKinds.None, painter.Result.OmittedBy);
        TestContext.WriteLine($"{painter.Result}");
    }

    private static FilterPixels GetPixels(Vector4[] pixels, BlendSpace space)
    {
        var width = pixels.Length == Width * Height ? Width : Width + 2 * Margin;
        return new(width, pixels.Length / width, (x, y) => FilterReference.Convert(pixels[y * width + x], BlendSpace.Linear, space));
    }

    private static void Compare(ref (double Error, string Text) worst, Vector4D expected, Vector4 actual, Func<string> getText)
    {
        var error = Vector4D.GetError(expected, actual);
        if (!(error <= worst.Error))
        {
            worst = (error, string.Create(CultureInfo.InvariantCulture, $"{getText()}: {actual} instead of {(Vector4)expected}, {error / Step:F3} steps"));
        }
    }

    private static void CheckEqual(Vector4[] expected, Vector4[] actual, double error, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(error, Vector4D.GetError(expected[i], actual[i]), $"{message}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}");
        }
    }
}
