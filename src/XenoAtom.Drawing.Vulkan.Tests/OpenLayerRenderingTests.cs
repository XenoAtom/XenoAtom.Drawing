using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with <see cref="LayerOptions.IsOpenToBackdrops"/>.</summary>
[TestClass]
[TestCategory("Part4")]
public sealed class OpenLayerRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly RectF64 s_view = new(0, 0, Width, Height);
    private static readonly Rect32 s_whole = new(0, 0, Width, Height);

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Over an opaque ground, an open layer that is only a group shows the same as what is in it without the layer: each backdrop sees the same.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear, 0)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, 0)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb, 0)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, 2)]
    [DataRow(PainterKind.Cpu, BlendSpace.Linear, 0)]
    [DataRow(PainterKind.Cpu, BlendSpace.EncodedSrgb, 0)]
    public void OpenLayers_LookAsIfTheyWereNotThere(PainterKind kind, BlendSpace space, int maxTextures)
    {
        using var painter = new TestPainter(kind, Width, Height, maxTextures: maxTextures);
        var (random, options, worst) = (new RandomNumbers(31), new RenderOptions { BlendSpace = space }, (Error: 0.0, Text: ""));
        for (var i = 0; i < 40; i++)
        {
            DrawItem[] items = [CreateGroup(random, 0, hasAnyClip: false), CreateItem(random, 1, hasAnyClip: false)];
            Compare(Draw(painter, items, hasLayers: false, options), Draw(painter, items, hasLayers: true, options), $"Picture {i}", ref worst);
        }
        TestContext.WriteLine(worst.Text);
        Assert.IsLessThan(0.012, worst.Error, worst.Text);
    }

    /// <summary>A clip cuts all that is in the layers in it, also for a backdrop that sees them before they are finished. The renderers have two ways to do this.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, BlendSpace.Linear, 0)]
    [DataRow(PainterKind.Gpu, BlendSpace.EncodedSrgb, 0)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.EncodedSrgb, 0)]
    [DataRow(PainterKind.GpuWithDepth, BlendSpace.Linear, 2)]
    public void OpenLayersInAnyClip_AreTheSameInEachRenderer(PainterKind kind, BlendSpace space, int maxTextures)
    {
        using var painter = new TestPainter(kind, Width, Height, maxTextures: maxTextures);
        using var other = new TestPainter(PainterKind.Cpu, Width, Height);
        var (random, options, worst) = (new RandomNumbers(32), new RenderOptions { BlendSpace = space }, (Error: 0.0, Text: ""));
        for (var i = 0; i < 40; i++)
        {
            DrawItem[] items = [CreateGroup(random, 0, hasAnyClip: true), CreateItem(random, 1, hasAnyClip: true)];
            Compare(Draw(other, items, hasLayers: true, options), Draw(painter, items, hasLayers: true, options), $"Picture {i}", ref worst);
        }
        TestContext.WriteLine(worst.Text);
        Assert.IsLessThan(0.012, worst.Error, worst.Text);
    }

    private static void Compare(Vector4[] expected, Vector4[] actual, string name, ref (double Error, string Text) worst)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            var error = Vector4D.GetError(expected[i], actual[i]);
            if (!(error <= worst.Error))
            {
                worst = (error, string.Create(CultureInfo.InvariantCulture, $"{name}, pixel {i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}"));
            }
        }
    }

    private static Vector4[] Draw(TestPainter painter, DrawItem[] items, bool hasLayers, RenderOptions options)
    {
        var pixels = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, new LinearGradient(new(0, 0), new(Width, Height), Colors.SkyBlue, Colors.DarkSlateBlue));
            foreach (var item in items)
            {
                item(recorder, hasLayers, Matrix3x2F64.Identity);
            }
        }, options);
        Assert.AreEqual(default, painter.Result);
        return pixels;
    }

    private static DrawItem CreateItem(RandomNumbers random, int depth, bool hasAnyClip)
    {
        var kindOfItem = random.NextInt(depth < 4 ? 5 : 3);
        if (kindOfItem >= 3)
        {
            return CreateGroup(random, depth, hasAnyClip);
        }
        var content = LayerFilterRenderingTests.CreateContent(random);
        var rect = new RoundedRectF64(RectF64.FromPoints(new(random.Next(-20, 80), random.Next(-20, 60)), new(random.Next(80, 180), random.Next(60, 140))), random.Next(0, 25));
        var (filter, blur) = (RandomFilters.CreateAny(() => random.Next(0, 1), 3, 20, 12, rect.Rect, new(1, 1)), random.Next(0, 20));
        return (recorder, _, matrix) =>
        {
            switch (kindOfItem)
            {
                case 0:
                    recorder.Draw(content, matrix);
                    break;
                case 1:
                    recorder.DrawBackdrop(rect, new Backdrop { Blur = blur < 5 ? 0 : blur, ColorMatrix = ColorMatrix.CreateHueRotationDegrees(blur * 10) }, matrix);
                    break;
                default:
                    using (recorder.Layer(new LayerOptions { BackdropFilter = filter, BackdropArea = rect, IsCutOnce = blur < 10 }, matrix))
                    {
                        recorder.Draw(content);
                    }
                    break;
            }
        };
    }

    // Without the layer, a clip that ends inside of a pixel would cut each shape for itself.
    private static DrawItem CreateGroup(RandomNumbers random, int depth, bool hasAnyClip)
    {
        var inner = new List<DrawItem>();
        for (var i = 1 + random.NextInt(4); i > 0; i--)
        {
            inner.Add(CreateItem(random, depth + 1, hasAnyClip));
        }
        var clip = random.NextInt(3) == 0 ? s_view : RectF64.FromSize(random.NextInt(50), random.NextInt(40), 60 + random.NextInt(60), 50 + random.NextInt(40));
        var (isCutOnce, move) = (random.NextInt(3) > 0, Matrix3x2F64.CreateTranslation(random.NextInt(18) - 9, random.NextInt(18) - 9));
        var (radius, path) = (0.0, default(GeometryPath));
        if (hasAnyClip)
        {
            clip = clip.Offset(new SizeF64(random.Next(-1, 1), random.Next(-1, 1)));
            radius = random.NextInt(3) == 0 ? 0 : random.Next(1, 30);
            path = random.NextInt(3) == 0 ? new PathBuilder().AddEllipse(clip).AddRect(clip.Inflate(-20)).Build() : null;
        }
        return (recorder, hasLayers, matrix) =>
        {
            using var cut = path is null ? recorder.Clip(new RoundedRectF64(clip, radius), matrix) : recorder.Clip(path, matrix);
            using var layer = hasLayers ? recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = isCutOnce }, move * matrix) : default;
            foreach (var item in inner)
            {
                item(recorder, hasLayers, hasLayers ? Matrix3x2F64.Identity : move * matrix);
            }
        };
    }

    /// <summary>The numbers of <see cref="OpenLayersInAnyClip_AreTheSameInEachRenderer"/> for two layers with something in both.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu, false)]
    [DataRow(PainterKind.GpuWithDepth, false)]
    [DataRow(PainterKind.GpuWithDepth, true)]
    [DataRow(PainterKind.Cpu, false)]
    [DataRow(PainterKind.Cpu, true)]
    public void TheOuterClip_CutsAllOpenLayersInIt(PainterKind kind, bool isPath)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (green, red) = (Color.FromLinear(0, 1, 0), Color.FromLinear(1, 0, 0));
        var (outer, inner) = (GetCoverage(isInner: false), GetCoverage(isInner: true));
        var actual = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, Colors.Black);
            using var cut = AddClip(recorder, isInner: false);
            using var layer = recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true });
            recorder.FillRect(new(0, 0, 60, Height), green);
            using var cutInner = AddClip(recorder, isInner: true);
            using var layerInner = recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true });
            recorder.FillRect(s_view, red);
            recorder.DrawBackdrop(s_view, new Backdrop { ColorMatrix = ColorMatrix.CreateInversion(1) });
        });
        Assert.AreEqual(default, painter.Result);
        var (black, white) = (new Vector4D(0, 0, 0, 1), new Vector4D(1, 1, 1, 1));
        for (var i = 0; i < actual.Length; i++)
        {
            var ground = i % Width < 60 ? new Vector4D(0, 1, 0, 1) : default;
            var seen = Finish(new(1, 0, 0, 1));
            var expected = Finish(white - seen + black);
            Assert.IsLessThan(0.006, Vector4D.GetError(expected, actual[i]), $"Pixel {i % Width}, {i / Width}: {actual[i]} instead of {(Vector4)expected}");

            // Both layers with their clips, over black
            Vector4D Finish(Vector4D contentOfInner)
            {
                var content = contentOfInner * inner[i] + ground * (1 - contentOfInner.W * inner[i]);
                return content * outer[i] + black * (1 - content.W * outer[i]);
            }
        }

        double[] GetCoverage(bool isInner) => [.. painter.Draw(recorder =>
        {
            using var cut = AddClip(recorder, isInner);
            recorder.FillRect(s_view, Colors.White);
        }).Select(static pixel => (double)pixel.W)];

        RecordingScope AddClip(PictureRecorder recorder, bool isInner)
        {
            var rect = new RoundedRectF64(isInner ? new(20.25, 20.5, 150, 110.25) : new(10.5, 10.25, 120.75, 100.5), 25);
            return isPath ? recorder.Clip(new PathBuilder().AddRoundedRect(rect).AddRect(new(50.5, 50.5, 70.25, 60)).Build()) : recorder.Clip(rect);
        }
    }

    /// <summary>
    /// The samples of a seamless layer end at a backdrop in it. A part of a frame has the same samples, also if this backdrop is not in it: the two red
    /// shapes meet in the middle of a pixel, and the page below the layer only has the pixels of the part.
    /// </summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropBesideThePart_EndsTheSamplesOfASeamlessLayer(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var blur in (double[])[0, 3, 12])
        {
            foreach (var isOfLayer in (bool[])[false, true])
            {
                var recorder = new PictureRecorder();
                recorder.FillRect(new(0, 0, 90, Height), Colors.Teal);
                recorder.DrawBackdrop(new RectF64(0, 0, 16, Height), new Backdrop { ColorMatrix = ColorMatrix.CreateInversion(1) }); // Ends a segment of the frame
                using (recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsSeamless = true }))
                {
                    recorder.FillRect(new(0, 10, 8.5, 90), Colors.Red);
                    AddBackdrop(recorder, new(96, 4, 112, 100));
                    recorder.FillRect(new(8.5, 10, 120, 90), Colors.Red);
                    AddBackdrop(recorder, new(18, 4, 40, 100)); // The part has some of what it reads
                }
                var options = new RenderOptions { Background = Colors.Black };
                var expected = painter.Draw(recorder, options);
                Assert.AreEqual(default, painter.Result);
                foreach (var area in (Rect32[])[new(0, 0, 16, Height), new(0, 0, 3, 3), new(5, 40, 12, 50), new(90, 0, 100, 30), s_whole])
                {
                    painter.Draw(recorder, options);
                    CollectionAssert.AreEqual(expected, painter.DrawOver(recorder, options with { Area = new(area) }), $"{area}, blur {blur}, {isOfLayer}");
                    Assert.AreEqual(default, painter.Result);
                }

                void AddBackdrop(PictureRecorder recorder, RectF64 rect)
                {
                    var matrix = ColorMatrix.CreateInversion(1);
                    if (!isOfLayer)
                    {
                        recorder.DrawBackdrop(rect, new Backdrop { Blur = blur, ColorMatrix = matrix });
                        return;
                    }
                    using var layer = recorder.Layer(new LayerOptions { BackdropFilter = new ColorMatrixFilter(matrix) { Input = new BlurFilter(blur) }, BackdropArea = new(rect, 0) });
                }
            }
        }
    }

    /// <summary>A backdrop reads one color for each pixel. After that, a seamless layer around it has no samples there, also if the backdrop is in an open layer.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ABackdropInAnOpenLayer_EndsTheSamplesAroundIt(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var actual = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { IsSeamless = true });
            recorder.FillRect(new(0, 0, 8.5, Height), Colors.Red);
            using (recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true }))
            {
                recorder.DrawBackdrop(s_view, new Backdrop { ColorMatrix = ColorMatrix.CreateOpacity(0) });
            }
            recorder.FillRect(new(8.5, 0, Width, Height), Colors.Red);
        });
        Assert.AreEqual(default, painter.Result);
        Assert.AreEqual(1f, actual[7].W, 0.004f);
        Assert.AreEqual(0.75f, actual[8].W, 0.004f);
        Assert.AreEqual(1f, actual[9].W, 0.004f);
    }

    /// <summary>What CSS says of a backdrop root: an opacity, a mode or a filter of the layer ends what a backdrop in it sees.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void ALayerThatIsMoreThanAGroup_IsNeverOpen(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        LayerOptions[] all =
        [
            new() { Opacity = 0.5 }, new() { Opacity = 0.99999999 }, new() { BlendMode = BlendMode.Multiply }, new() { Blur = 4 }, new() { ColorMatrix = ColorMatrix.CreateSaturation(0.5) }, new() { IsLuminanceMask = true },
            new() { TintColor = Colors.Red }, new() { Filter = new OffsetFilter(new(3, 4)) }, new() { BackdropFilter = new BlurFilter(3), BackdropArea = new(new(5, 5, 90, 90), 4) },
        ];
        foreach (var options in all)
        {
            CollectionAssert.AreEqual(Draw(options), Draw(options with { IsOpenToBackdrops = true }), $"{options}");
        }
        Assert.IsFalse(Draw(new() { IsCutOnce = true }).AsSpan().SequenceEqual(Draw(new() { IsCutOnce = true, IsOpenToBackdrops = true })));

        // Without a backdrop, there is nothing that could see anything.
        CollectionAssert.AreEqual(Draw(new() { IsCutOnce = true }, hasPanel: false), Draw(new() { IsCutOnce = true, IsOpenToBackdrops = true }, hasPanel: false));

        Vector4[] Draw(LayerOptions options, bool hasPanel = true) => painter.Draw(recorder =>
        {
            recorder.FillRect(new(0, 0, Width, 70), Colors.Teal);
            using var clip = recorder.Clip(new RoundedRectF64(new(10.5, 10.5, 100, 90), 9));
            using var layer = recorder.Layer(options);
            recorder.FillEllipse(new(20, 20, 70, 60), Colors.Gold.WithAlpha(0.5f));
            if (hasPanel)
            {
                AddPanel(recorder, new(30, 30, 90, 80));
            }
        });
    }

    /// <summary>The two layers of a web page for which this is made: one with <c>isolation: isolate</c>, and one with round corners and <c>overflow: hidden</c>.</summary>
    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void AnOpenLayer_KeepsItsModesAndIsCutOnce(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (ground, red) = (Color.FromLinear(0.25f, 0.5f, 0.75f), Color.FromLinear(1, 0, 0));
        var clip = new RoundedRectF64(new(20.25, 20.5, 120.75, 100.25), 20);
        var coverage = painter.Draw(recorder =>
        {
            using var cut = recorder.Clip(clip);
            recorder.FillRect(s_view, Colors.White);
        });
        var actual = painter.Draw(recorder =>
        {
            recorder.FillRect(s_view, ground);
            using var cut = recorder.Clip(clip);
            using var layer = recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = true });
            AddPanel(recorder, new(0, 0, 80, Height));
            using var mode = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply });
            recorder.FillRect(new(0, 60, Width, Height), red);
        });
        Assert.AreEqual(default, painter.Result);
        for (var i = 0; i < actual.Length; i++)
        {
            var (x, y) = (i % Width, i / Width);

            // On the left, the panel shows the inverted ground. The mode multiplies with that, but on the right with nothing, so the red stays as it is.
            var inLayer = (x < 80, y < 60) switch
            {
                (true, true) => new Vector4D(0.75, 0.5, 0.25, 1),
                (true, false) => new Vector4D(0.75, 0, 0, 1),
                (false, true) => default,
                _ => new Vector4D(1, 0, 0, 1),
            };
            var expected = inLayer * coverage[i].W + new Vector4D(0.25, 0.5, 0.75, 1) * (1 - inLayer.W * coverage[i].W);
            Assert.IsLessThan(0.004, Vector4D.GetError(expected, actual[i]), $"Pixel {x}, {y}: {actual[i]} instead of {(Vector4)expected}");
        }
    }

    /// <summary><see cref="PictureRecorder.DrawBackdrop(RoundedRectF64, Backdrop)"/> replaces pixels. In a layer, these are only the ones of the layer, in each kind of group.</summary>
    [TestMethod]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void OverATransparentGround_TheGroundIsSeenThroughABackdrop(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var isCutOnce in (bool[])[false, true])
        {
            foreach (var blur in (double[])[0, 6])
            {
                var actual = painter.Draw(recorder =>
                {
                    recorder.FillRect(s_view, Colors.White.WithAlpha(0.5f));
                    using var layer = recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = isCutOnce });
                    recorder.DrawBackdrop(new RectF64(20, 20, 100, 100), new Backdrop { Blur = blur, ColorMatrix = ColorMatrix.CreateBrightness(0.5) });
                });
                Assert.AreEqual(0.5f, actual[10 * Width + 10].W, 0.004f);
                Assert.AreEqual(0.75f, actual[60 * Width + 60].W, 0.004f, $"{isCutOnce}, {blur}");
            }
        }
    }

    private static void AddPanel(PictureRecorder recorder, RectF64 rect)
    {
        using var panel = recorder.Layer(new LayerOptions { BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { BlendSpace = BlendSpace.Linear }, BackdropArea = new(rect, 0) });
    }

    // Draws an item with or without the open layers. If there are none, the matrix has their moves.
    private delegate void DrawItem(PictureRecorder recorder, bool hasLayers, Matrix3x2F64 matrix);
}
