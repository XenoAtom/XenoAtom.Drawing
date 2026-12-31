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
[TestCategory("Part6")]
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

    [TestMethod]
    [DataRow(PainterKind.Gpu)]
    [DataRow(PainterKind.GpuWithDepth)]
    [DataRow(PainterKind.Cpu)]
    public void TheSpaceAroundIt_IsAsNone(PainterKind kind)
    {
        using var painter = new TestPainter(kind, Width, Height, static renderer => renderer.CollectsStatistics = true);
        var dot = new PictureRecorder();
        dot.FillRect(new(0, 0, 8, 8), Colors.Red);
        var image = new PictureImage(dot.Finish(), new(0, 0, 8, 8), new(8, 8));
        var inversion = ColorMatrix.CreateInversion(1);
        var area = new RectF64(10, 10, 60, 60);
        var scenes = new (string Name, Action<PictureRecorder, BlendSpace?> Record)[]
        {
            ("Open", (recorder, space) =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, IsOpenToBackdrops = true });
                recorder.DrawBackdrop(area, new Backdrop { ColorMatrix = inversion });
            }),
            ("Open group", (recorder, space) =>
            {
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, IsOpenToBackdrops = true, IsCutOnce = true });
                recorder.FillRect(new(0, 0, 30, 30), Colors.Gold.WithAlpha(0.5f));
                recorder.DrawBackdrop(area, new Backdrop { Blur = 3, ColorMatrix = inversion });
            }),
            ("Backdrop filter", (recorder, space) =>
            {
                using var clip = recorder.Clip(new RectF64(16.5, 0, 90, 90));
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, BackdropFilter = new ColorMatrixFilter(inversion), BackdropArea = area });
                recorder.FillRect(area, Colors.Red);
            }),
            ("Backdrop filter that is moved", (recorder, space) =>
            {
                using var clip = recorder.Clip(new RectF64(16.5, 0, 90, 90));
                using var outer = recorder.Layer(new LayerOptions { BlendSpace = space, IsOpenToBackdrops = true });
                using var layer = recorder.Layer(new LayerOptions { BlendSpace = space, BackdropFilter = new BlurFilter(4), BackdropArea = area }, Matrix3x2F64.CreateRotation(0.2));
                recorder.FillRect(new(20, 20, 40, 40), Colors.Red.WithAlpha(0.5f));
                recorder.FillRect(new(30, 20, 50, 40), Colors.Blue.WithAlpha(0.5f));
            }),
            ("Many around an image", (recorder, space) => Nest(recorder, space, 200, recorder =>
            {
                recorder.FillRect(area, Colors.Green);
                recorder.DrawImage(image, area);
            })),
            ("Many around a plane", (recorder, space) => Nest(recorder, space, 100, recorder =>
            {
                using var plane = recorder.Plane(Matrix4x4F64.CreateRotation(0, 1, 0, 0.5), new PlaneOptions { Scale = 1 });
                recorder.FillRect(area, Colors.Red);
                recorder.FillRect(new(20, 20, 40, 40), Colors.Blue.WithAlpha(0.5f));
            })),
        };
        foreach (var (name, record) in scenes)
        {
            foreach (var space in s_spaces)
            {
                Draw(record, null, space); // The first frame also draws the image
                var (expected, expectedStatistics) = Draw(record, null, space);
                var (actual, statistics) = Draw(record, space, space);
                CollectionAssert.AreEqual(expected, actual, $"{name}, {space}");
                Assert.AreEqual(expectedStatistics, statistics, $"{name}, {space}");
                Assert.IsTrue(actual.Any(static pixel => pixel != new Vector4(0, 0, 0, 1)), name);
            }
        }

        (Vector4[] Pixels, (int?, int?)) Draw(Action<PictureRecorder, BlendSpace?> record, BlendSpace? space, BlendSpace frame)
        {
            var pixels = painter.Draw(recorder =>
            {
                recorder.FillRect(s_view, Colors.Black);
                record(recorder, space);
            }, new() { BlendSpace = frame });
            Assert.AreEqual(default, painter.Result);
            return (pixels, (painter.Renderer?.LastStatistics?.Layers, painter.Renderer?.LastStatistics?.DrawCalls));
        }

        static void Nest(PictureRecorder recorder, BlendSpace? space, int count, Action<PictureRecorder> record)
        {
            if (count == 0)
            {
                record(recorder);
                return;
            }
            using var layer = recorder.Layer(new LayerOptions { BlendSpace = space });
            Nest(recorder, space, count - 1, record);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void AnotherSpace_ClosesTheLayer(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var options in (LayerOptions[])[new() { BlendSpace = space }, new() { BlendSpace = space, IsSeamless = true }, new() { BlendSpace = space, IsCutOnce = true }])
        {
            foreach (var isInOpenLayer in (bool[])[false, true])
            {
                var closed = painter.Draw(recorder => Record(recorder, options, isInOpenLayer), new() { BlendSpace = frame });
                var open = painter.Draw(recorder => Record(recorder, options with { IsOpenToBackdrops = true }, isInOpenLayer), new() { BlendSpace = frame });
                Assert.AreEqual(default, painter.Result);

                // The recorder keeps the option, so the frame can have a working texture, which rounds in another way.
                var difference = closed.Zip(open, static (first, second) => Vector4D.GetError(first, second)).Max();
                var message = $"{options.IsSeamless}, {options.IsCutOnce}, {isInOpenLayer}";
                if (frame == space)
                {
                    Assert.IsGreaterThan(0.1, difference, message);
                }
                else
                {
                    Assert.IsLessThan(0.002, difference, message);
                }
            }
        }

        static void Record(PictureRecorder recorder, LayerOptions options, bool isInOpenLayer)
        {
            recorder.FillRect(s_view, Colors.Navy);
            using var outer = recorder.Layer(new LayerOptions { IsOpenToBackdrops = isInOpenLayer, IsCutOnce = isInOpenLayer });
            recorder.FillRect(new(0, 0, 40, 40), Colors.Gold);
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(30, 30, 80, 80), Colors.Teal.WithAlpha(0.5f));
            recorder.DrawBackdrop(new RectF64(20, 20, 70, 70), new Backdrop { Blur = 4, ColorMatrix = ColorMatrix.CreateInversion(1) });
            recorder.FillRect(new(50, 10, 60, 90), Colors.Red.WithAlpha(0.5f));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void AGradientFinerThanPixels_HasTheMeanOfTheLayer(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        Gradient[] gradients =
        [
            new LinearGradient(new(0, 0), new(0.1, 0), Colors.Black, Colors.White) { Spread = GradientSpread.Repeat, Interpolation = ColorSpace.Linear },
            new RadialGradient(new(0, 0), 0.1, Colors.Black, Colors.Red) { Spread = GradientSpread.Reflect, Interpolation = ColorSpace.Linear },
        ];
        foreach (var gradient in gradients)
        {
            foreach (var mode in (BlendMode[])[BlendMode.SourceOver, BlendMode.Screen])
            {
                var expected = painter.Draw(recorder => Record(recorder, default), new() { BlendSpace = space });
                var actual = painter.Draw(recorder => Record(recorder, new() { BlendSpace = space, BlendMode = mode }), new() { BlendSpace = frame });
                AssertSame(expected, actual, 0.004, 0, $"{mode}");
            }

            void Record(PictureRecorder recorder, LayerOptions options)
            {
                using var layer = recorder.Layer(options);
                recorder.FillRect(new(10, 10, 100, 80), gradient);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void ASingleShapeWithAMode_IsCutOnce(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        using var painter = new TestPainter(kind, Width, Height);
        foreach (var mode in Enum.GetValues<BlendMode>())
        {
            // The clip and the shape have the same edge in the middle of a pixel, which counts once if nothing needs a layer.
            var expected = painter.Draw(recorder => Record(recorder, new() { BlendMode = mode }), new() { BlendSpace = frame });
            var actual = painter.Draw(recorder => Record(recorder, new() { BlendMode = mode, BlendSpace = space }), new() { BlendSpace = frame });
            CollectionAssert.AreEqual(expected, actual, $"{mode}");
        }

        static void Record(PictureRecorder recorder, LayerOptions options)
        {
            recorder.FillRect(s_view, Colors.White);
            using var clip = recorder.Clip(new RectF64(16.5, 0, 90, 90));
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(16.5, 0, 60, 60), Colors.Navy);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Spaces))]
    public void ABackdropInTheLayer_SeesThatNothingIsAroundIt(PainterKind kind, BlendSpace frame, BlendSpace space)
    {
        // The backdrop has the bounds of the layer. Beside them, it reads transparent pixels, except where a clip around the layer cuts it.
        using var painter = new TestPainter(kind, Width, Height);
        var half = ColorMatrix.CreateOpacity(0.5);
        foreach (var hasClip in (bool[])[false, true])
        {
            foreach (var isSeamless in (bool[])[false, true])
            {
                var expected = painter.Draw(recorder => Record(recorder, new() { Opacity = 0.5, IsSeamless = isSeamless }, hasClip), new() { BlendSpace = space });
                Assert.IsLessThan(0.45f, expected[32 * Width + 16].W);
                foreach (var options in (LayerOptions[])[new() { Opacity = 0.5 }, new() { ColorMatrix = half }, new() { Filter = new ColorMatrixFilter(half) }])
                {
                    var actual = painter.Draw(recorder => Record(recorder, options with { BlendSpace = space, IsSeamless = isSeamless }, hasClip), new() { BlendSpace = frame });
                    AssertSame(expected, actual, 0.004, 0, $"{hasClip}, {isSeamless}, {options.Opacity}, {options.Filter}");
                }
            }
        }

        static void Record(PictureRecorder recorder, LayerOptions options, bool hasClip)
        {
            using var clip = recorder.Clip(hasClip ? new RectF64(0, 0, 40, 90) : s_view);
            using var layer = recorder.Layer(options);
            recorder.FillRect(new(16, 16, 48, 48), Colors.Red);
            recorder.DrawBackdrop(new RectF64(16, 16, 48, 48), new Backdrop { Blur = 6 });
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
        AssertSameBytes(recorder, isLinear, frame);
    }

    [TestMethod]
    [DynamicData(nameof(SpacesOfTargetsWithBytes))]
    public void ASumInATargetWithBytes_IsCutAtTheSamePlace(bool isLinear, BlendSpace frame, BlendSpace space)
    {
        // The sum has more than 1 of a color. If the layer keeps this, the matrix still finds it.
        var recorder = new PictureRecorder();
        using (recorder.Layer(new LayerOptions { BlendSpace = space, ColorMatrix = ColorMatrix.CreateBrightness(0.5) }))
        {
            recorder.FillRect(new(10, 10, 80, 70), Color.FromDisplayP3(0.8, 0.1, 0));
            using var sum = recorder.Layer(new LayerOptions { BlendMode = BlendMode.Plus });
            recorder.FillRect(new(40, 20, 120, 90), Color.FromDisplayP3(0.8, 0.3, 0));
        }
        AssertSameBytes(recorder, isLinear, frame);
    }

    // Draws a picture with both renderers into a target whose numbers are from 0 to 1.
    private static void AssertSameBytes(PictureRecorder recorder, bool isLinear, BlendSpace frame)
    {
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
