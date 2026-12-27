using System.Globalization;
using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Layers with <see cref="LayerOptions.IsOpenToBackdrops"/>.</summary>
[TestClass]
public sealed class OpenLayerRenderingTests
{
    private const int Width = 160;
    private const int Height = 120;

    private static readonly RectF64 s_view = new(0, 0, Width, Height);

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
            var (count, items) = (0, new List<DrawItem>());
            items.Add(CreateGroup(0));
            items.Add(CreateItem(1));
            var (expected, actual) = (Draw(hasLayers: false), Draw(hasLayers: true));
            for (var j = 0; j < expected.Length; j++)
            {
                var error = Vector4D.GetError(expected[j], actual[j]);
                if (!(error <= worst.Error))
                {
                    worst = (error, string.Create(CultureInfo.InvariantCulture, $"Picture {i} with {count} open layers, pixel {j % Width}, {j / Width}: {actual[j]} instead of {expected[j]}"));
                }
            }

            Vector4[] Draw(bool hasLayers)
            {
                count = 0;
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

            DrawItem CreateItem(int depth)
            {
                var kindOfItem = random.NextInt(depth < 4 ? 5 : 3);
                if (kindOfItem >= 3)
                {
                    return CreateGroup(depth);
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
                            recorder.DrawBackdrop(rect, new Backdrop { Blur = blur < 5 ? 0 : blur, ColorMatrix = ColorMatrix.CreateHueRotation(blur * 10) }, matrix);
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

            // The clip ends between two pixels, or its edge would be cut for each shape without the layer.
            DrawItem CreateGroup(int depth)
            {
                var inner = new List<DrawItem>();
                for (var j = 1 + random.NextInt(4); j > 0; j--)
                {
                    inner.Add(CreateItem(depth + 1));
                }
                var clip = random.NextInt(3) == 0 ? s_view : RectF64.FromSize(random.NextInt(50), random.NextInt(40), 60 + random.NextInt(60), 50 + random.NextInt(40));
                var (isCutOnce, move) = (random.NextInt(3) > 0, Matrix3x2F64.CreateTranslation(random.NextInt(18) - 9, random.NextInt(18) - 9));
                return (recorder, hasLayers, matrix) =>
                {
                    count++;
                    using var cut = recorder.Clip(clip, matrix);
                    using var layer = hasLayers ? recorder.Layer(new LayerOptions { IsOpenToBackdrops = true, IsCutOnce = isCutOnce }, move * matrix) : default;
                    foreach (var item in inner)
                    {
                        item(recorder, hasLayers, hasLayers ? Matrix3x2F64.Identity : move * matrix);
                    }
                };
            }
        }
        TestContext.WriteLine(worst.Text);
        Assert.IsLessThan(0.012, worst.Error, worst.Text);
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
            new() { Opacity = 0.5 }, new() { BlendMode = BlendMode.Multiply }, new() { Blur = 4 }, new() { ColorMatrix = ColorMatrix.CreateSaturation(0.5) }, new() { IsLuminanceMask = true },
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
        using var panel = recorder.Layer(new LayerOptions { BackdropFilter = new ColorMatrixFilter(ColorMatrix.CreateInversion(1)) { Space = BlendSpace.Linear }, BackdropArea = new(rect, 0) });
    }

    // Draws an item with or without the open layers. If there are none, the matrix has their moves.
    private delegate void DrawItem(PictureRecorder recorder, bool hasLayers, Matrix3x2F64 matrix);
}
