using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Testing.Filters;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Layers with a <see cref="LayerOptions.BlendSpace"/>. What is in one has the pixels of a frame that mixes this way, and the finished layer is mixed as the
/// frame around it. <see cref="FeaturePairTests"/> has them together with everything else.
/// </summary>
[TestClass]
public sealed class LayerSpaceRenderingTests
{
    private const int Width = 128;
    private const int Height = 96;

    private static readonly Size32 s_size = new(Width, Height);
    private static readonly RectF64 s_view = new(0, 0, Width, Height);
    private static readonly PainterKind[] s_kinds = [PainterKind.Gpu, PainterKind.GpuWithDepth, PainterKind.Cpu];
    private static readonly BlendSpace[] s_spaces = Enum.GetValues<BlendSpace>();

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<object[]> Spaces
        => from kind in s_kinds from frame in s_spaces from layer in s_spaces select new object[] { kind, frame, layer };

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void TwoTransparentShapes_HaveTheMixtureOfTheLayer(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var (red, blue) = (Color.FromSrgb(230, 40, 20, 128), Color.FromSrgb(10, 90, 240, 160));
        var pixels = painter.Draw(recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { BlendSpace = space });
            recorder.FillRect(new(10, 10, 60, 60), red);
            recorder.FillRect(new(30, 30, 90, 90), blue);
        }, new() { BlendSpace = frame });

        // The formula, in the numbers of the space.
        var (below, above) = (FrameBuilder.GetValues(red, space, isClipped: false), FrameBuilder.GetValues(blue, space, isClipped: false));
        AssertNear(ToLinear(above + below * (1 - above.W), space), pixels[40 * Width + 40]);
        AssertNear(ToLinear(below, space), pixels[20 * Width + 20]);
        AssertNear(default, pixels[5 * Width + 5]);
        Assert.AreEqual(default, painter.Result);
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void TheFinishedLayer_IsMixedAsTheFrame(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        // The content has one color, so only the last step can mix something.
        using var painter = new TestPainter(kind, Width, Height);
        var (ground, color) = (Color.FromSrgb(200, 220, 30), Color.FromSrgb(20, 60, 180));
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            var layer = new LayerOptions { BlendSpace = space, Opacity = 0.6, BlendMode = mode };
            var actual = painter.Draw(recorder => Record(recorder, layer), new() { BlendSpace = frame });
            var expected = painter.Draw(recorder => Record(recorder, layer with { BlendSpace = null }), new() { BlendSpace = frame });
            AssertSame(expected, actual, 0.004, 0, $"{mode}");
        }

        void Record(PictureRecorder recorder, LayerOptions layer)
        {
            recorder.FillRect(s_view, ground);
            using var scope = recorder.Layer(layer);
            recorder.FillEllipse(new(20, 10, 100, 80), color);
            recorder.FillRect(new(50, 40, 60, 50), color);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void RandomContent_HasThePixelsOfAFrameWithThisSpace(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        // Pictures as images have the space of the frame, so they are not in these scenes.
        const RandomSceneParts parts = RandomSceneParts.All | RandomSceneParts.FilterGraphs | RandomSceneParts.TextLooks;
        using var painter = new TestPainter(kind, Width, Height);
        for (var seed = 0; seed < 12; seed++)
        {
            var scene = new RandomScene(seed, s_size, 10, seed % 3 == 0 ? parts : seed % 3 == 1 ? parts & ~RandomSceneParts.Modes : parts & ~(RandomSceneParts.Modes | RandomSceneParts.Backdrops));
            var expected = painter.Draw(scene.Record, new() { BlendSpace = space });
            var actual = painter.Draw(recorder =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space });
                scene.Record(recorder);
            }, new() { BlendSpace = frame });
            AssertSame(expected, actual, 0.01, 40, $"Scene {seed}");

            // The same in a layer with another space
            actual = painter.Draw(recorder =>
            {
                using var outer = recorder.Layer(new LayerOptions { BlendSpace = (BlendSpace)(((int)space + 1) % 3) });
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space });
                scene.Record(recorder);
            }, new() { BlendSpace = frame });
            AssertSame(expected, actual, 0.01, 40, $"Scene {seed}, in two layers");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void AFilter_WorksInTheSpaceOfTheLayer(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var random = new RandomNumbers(7);
        var inner = new PictureRecorder();
        inner.FillEllipse(new(30, 20, 90, 70), Colors.Gold.WithAlpha(0.6f));
        inner.FillEllipse(new(50, 20, 110, 70), Colors.DarkBlue.WithAlpha(0.6f));
        var picture = new PictureFilter(inner.Finish());
        LayerOptions[] all =
        [
            new() { Blur = 4 }, new() { Blur = 30 }, new() { ColorMatrix = ColorMatrix.CreateSaturation(0.3) }, new() { ColorMatrix = ColorMatrix.CreateInversion(1), Blur = 2 },
            new() { IsLuminanceMask = true }, new() { TintColor = Colors.Teal, Blur = 3 }, new() { IsSeamless = true, Blur = 3 }, new() { Opacity = 0.5, IsSeamless = true },
            new() { Filter = new BlendFilter(BlendMode.Multiply, picture) }, new() { Filter = picture },
            .. from i in Enumerable.Range(0, 8) select new LayerOptions { Filter = RandomFilters.CreateAny(() => random.Next(0, 1), 4, maxBlur: 20, maxOffset: 12, s_view, new(1, 1)) },
        ];
        foreach (var options in all)
        {
            var expected = painter.Draw(recorder => Record(recorder, options), new() { BlendSpace = space });
            var actual = painter.Draw(recorder => Record(recorder, options with { BlendSpace = space }), new() { BlendSpace = frame });
            AssertSame(expected, actual, 0.01, 20, $"{options.Filter?.ToString() ?? $"{options.Blur}, {options.ColorMatrix}, {options.TintColor}"}");
        }

        static void Record(PictureRecorder recorder, LayerOptions options)
        {
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(10, 10, 70, 60), new LinearGradient(new(10, 10), new(70, 10), Colors.Red, Colors.Blue));
            recorder.FillEllipse(new(40, 30, 110, 85), Colors.Lime.WithAlpha(0.5f));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void ABackdrop_MixesAsWhatItReads(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        LayerFilter[] filters = [new BlurFilter(5), LayerFilter.Source, new BlendFilter(BlendMode.Multiply, new FloodFilter(Colors.Gold.WithAlpha(0.7f)))];
        foreach (var filter in filters)
        {
            foreach (var blur in (double[])[0, 3])
            {
                // Without content, the layer shows the backdrop as it is. With a blur, it is a part of a content that is blurred, which must have one color then.
                var options = new LayerOptions { BackdropFilter = filter, BackdropArea = new(new(20, 15, 100, 80), 6), Blur = blur };
                var isEven = blur > 0;
                var expected = painter.Draw(recorder => Record(recorder, options, isEven), new() { BlendSpace = frame });
                var actual = painter.Draw(recorder => Record(recorder, options with { BlendSpace = space }, isEven), new() { BlendSpace = frame });
                AssertSame(expected, actual, 0.006, 0, $"{filter}, {blur}");
            }
        }

        static void Record(PictureRecorder recorder, LayerOptions options, bool isEven)
        {
            recorder.FillRect(s_view, Colors.White);
            for (var x = 0; x < Width && !isEven; x += 16)
            {
                recorder.FillRect(new(x, 0, x + 8, Height), x % 32 == 0 ? Colors.Red : Colors.Navy);
            }
            using var layer = recorder.Layer(options);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void APlane_IsMixedAsTheLayer(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        var turn = Matrix4x4F64.CreateRotation(0.2, 1, 0.1, 0.65) * Matrix4x4F64.CreatePerspective(260) * Matrix4x4F64.CreateTranslation(64, 48, 0);
        var inner = new PictureRecorder();
        DrawContent(inner);
        var picture = inner.Finish();
        var filter = new BlendFilter(BlendMode.SourceOver, new PictureFilter(picture));
        foreach (var options in (LayerOptions[])[default, new() { Blur = 2 }, new() { Filter = filter }])
        {
            var expected = painter.Draw(Record(options, null), new() { BlendSpace = space });
            var actual = painter.Draw(Record(options with { BlendSpace = space }, null), new() { BlendSpace = frame });
            AssertSame(expected, actual, 0.01, 10, "In the layer");
            Assert.AreEqual(0, painter.Renderer?.MissedPlanes ?? 0);

            // The same picture is also in the frame, at the same place, and has other colors there.
            expected = painter.Draw(Record(options with { BlendSpace = space }, null), new() { BlendSpace = frame });
            actual = painter.Draw(Record(options with { BlendSpace = space }, new(0, 0, 1, 1)), new() { BlendSpace = frame });
            expected[0] = actual[0];
            AssertSame(expected, actual, 0, 0, "In both");
        }

        Action<PictureRecorder> Record(LayerOptions options, RectF64? clip) => recorder =>
        {
            if (clip is { } rect)
            {
                using var scope = recorder.Clip(rect);
                recorder.Draw(picture);
            }
            using var layer = recorder.Layer(options);
            recorder.Draw(picture);
        };

        void DrawContent(PictureRecorder recorder)
        {
            using (recorder.Plane(turn))
            {
                recorder.FillRect(new(-80, -60, 30, 30), Colors.Red.WithAlpha(0.6f));
                recorder.FillRect(new(-30, -30, 80, 60), Colors.Lime.WithAlpha(0.6f));
            }
            using (recorder.Space(Matrix3x2F64.CreateTranslation(20, 10)))
            {
                recorder.FillRect(new(0, 0, 40, 40), Colors.Gold.WithAlpha(0.5f));
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotation(0, 1, 0, 0.8) * Matrix4x4F64.CreatePerspective(200) * Matrix4x4F64.CreateTranslation(20, 5, 0));
                recorder.FillRect(new(-20, 0, 20, 30), Colors.Blue.WithAlpha(0.5f));
            }
        }
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void TheSpaceAroundIt_NeedsNoLayer(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, static renderer => renderer.CollectsStatistics = true);
        var scene = new RandomScene(3, s_size, 20, RandomSceneParts.Text | RandomSceneParts.Modes | RandomSceneParts.Backdrops);
        var plainScene = new RandomScene(3, s_size, 20, RandomSceneParts.Text);
        foreach (var space in s_spaces)
        {
            // Modes and backdrops need the layer, with a space or without.
            var expected = painter.Draw(recorder => Record(recorder, scene, null), new() { BlendSpace = space });
            var layers = painter.Renderer?.LastStatistics?.Layers;
            var actual = painter.Draw(recorder => Record(recorder, scene, space), new() { BlendSpace = space });
            CollectionAssert.AreEqual(expected, actual, $"{space}");
            Assert.AreEqual(layers, painter.Renderer?.LastStatistics?.Layers);

            expected = painter.Draw(plainScene.Record, new() { BlendSpace = space });
            layers = painter.Renderer?.LastStatistics?.Layers;
            actual = painter.Draw(recorder => Record(recorder, plainScene, space), new() { BlendSpace = space });
            CollectionAssert.AreEqual(expected, actual, $"{space}, without modes");
            Assert.AreEqual(layers, painter.Renderer?.LastStatistics?.Layers);
        }

        static void Record(PictureRecorder recorder, RandomScene scene, BlendSpace? space)
        {
            using var layer = recorder.Layer(new LayerOptions { BlendSpace = space });
            scene.Record(recorder);
        }
    }

    public static IEnumerable<object[]> SpacesOfTargetsWithBytes
        => from target in (bool[])[false, true] from frame in s_spaces from layer in s_spaces select new object[] { target, frame, layer };

    [TestMethod]
    [DynamicData(nameof(SpacesOfTargetsWithBytes))]
    public void ATargetWithBytes_HasTheSamePixelsOnBothRenderers(bool isLinear, BlendSpace frame, BlendSpace space)
    {
        // Each number of the target is from 0 to 1, so a color of Display P3 that sRGB lacks is cut. Both renderers cut it at the same place: only at the end
        // of the layer when the layer has the numbers of Display P3.
        var recorder = new PictureRecorder();
        recorder.FillRect(s_view, Color.FromSrgb(230, 235, 240));
        using (recorder.Layer(new LayerOptions { BlendSpace = space, Blur = 1.5 }))
        {
            recorder.FillRect(new(10, 10, 80, 70), Color.FromDisplayP3(1, 0, 0, 0.7));
            recorder.FillEllipse(new(40, 20, 120, 90), Color.FromDisplayP3(0, 0.9, 0.2, 0.5));
            recorder.FillRect(new(60, 5, 70, 95), Color.FromSrgb(20, 40, 200, 160));
        }
        var options = new RenderOptions { BlendSpace = frame };
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, isLinear ? BitmapAlpha.PremultipliedLinear : BitmapAlpha.PremultipliedEncoded);
        Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(bitmap, recorder, options));
        var cpu = MemoryMarshal.Cast<byte, ColorRgba8>(bitmap.ToBitmap().Pixels).ToArray();
        using var target = new GpuTarget(Width, Height, format: isLinear ? XenoAtom.Graphics.PixelFormat.R8_G8_B8_A8_UNorm_SRgb : XenoAtom.Graphics.PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var gpu = target.Draw<ColorRgba8>(commands => Assert.AreEqual(default(RenderResult), renderer.Render(commands, target.Framebuffer, recorder, options)));

        var (count, text) = (0, "");
        for (var i = 0; i < cpu.Length; i++)
        {
            var (a, b) = (cpu[i], gpu[i]);
            var difference = Math.Max(Math.Max(Math.Abs(a.R - b.R), Math.Abs(a.G - b.G)), Math.Max(Math.Abs(a.B - b.B), Math.Abs(a.A - b.A)));
            if (difference > 3)
            {
                (count, text) = (count + 1, $"{i % Width}, {i / Width}: {b} on the GPU, {a} on the CPU");
            }
        }
        Assert.AreEqual(0, count, text);
    }

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.Cpu)]
    public void SteadyFrames_AllocateNothing(PainterKind kind)
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bitmapRenderer = new BitmapRenderer { MaxThreads = 1 };
        var bitmap = new WritableBitmap(s_size, BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        var gradient = new LinearGradient(new(0, 0), new(100, 0), Colors.Red, Colors.Blue);
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));

        void DrawFrames()
        {
            for (var frame = 0; frame < 30; frame++)
            {
                recorder.Clear();
                recorder.FillRect(s_view, gradient);
                foreach (var space in s_spaces)
                {
                    using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, Blur = frame % 3 });
                    recorder.FillRect(new(frame, 0, 100, 80), gradient);
                    recorder.FillEllipse(new(frame, 0, 100, 80), Colors.Gold.WithAlpha(0.5f));
                }
                if (kind == PainterKind.Cpu)
                {
                    bitmapRenderer.Render(bitmap, recorder, default);
                    continue;
                }
                target.Commands.Begin(XenoAtom.Graphics.CommandBufferBeginFlags.OneTime);
                renderer.Render(target.Commands, target.Framebuffer, recorder, default);
                target.Commands.End();
                GpuTarget.Device.Submit(target.Commands).Wait();
            }
        }
    }

    private static Vector4 ToLinear(Vector4 values, BlendSpace space)
    {
        if (space == BlendSpace.Linear || values.W == 0)
        {
            return values;
        }
        var (r, g, b) = (ColorReference.Decode(values.X / values.W), ColorReference.Decode(values.Y / values.W), ColorReference.Decode(values.Z / values.W));
        if (space == BlendSpace.EncodedDisplayP3)
        {
            (r, g, b) = (1.22494018 * r - 0.22494018 * g, -0.04205695 * r + 1.04205695 * g, -0.01963755 * r - 0.07863605 * g + 1.0982736 * b);
        }
        return new((float)(r * values.W), (float)(g * values.W), (float)(b * values.W), values.W);
    }

    private static void AssertNear(Vector4 expected, Vector4 actual)
        => Assert.IsLessThan(0.002, Vector4D.GetError(expected, actual), $"{actual} instead of {expected}");

    // Some pixels can be another one, where a mode divides by a small number or where a place is nearly between two samples.
    private void AssertSame(Vector4[] expected, Vector4[] actual, double error, int maxCount, string message)
    {
        var (count, worst, text) = (0, 0.0, "");
        for (var i = 0; i < expected.Length; i++)
        {
            var difference = Vector4D.GetError(expected[i], actual[i]);
            count += difference > error ? 1 : 0;
            if (!(difference <= worst))
            {
                (worst, text) = (difference, string.Create(CultureInfo.InvariantCulture, $"{i % Width}, {i / Width}: {actual[i]} instead of {expected[i]}"));
            }
        }
        if (count > 0)
        {
            TestContext.WriteLine($"{message}: {count} pixels, {worst} at {text}");
        }
        Assert.IsLessThanOrEqualTo(maxCount, count, $"{message}: {worst} at {text}");
    }
}
