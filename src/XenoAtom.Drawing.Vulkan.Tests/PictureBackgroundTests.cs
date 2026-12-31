using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the first shape that hides the whole target: the clear of the pass draws it.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class PictureBackgroundTests
{
    private const int Width = 128;
    private const int Height = 96;

    private static readonly Rect32 s_view = new(0, 0, Width, Height);
    private static readonly RectF64 s_all = new(0, 0, Width, Height);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void OpaqueRectangleOverEverything_IsFound()
    {
        Check(recorder => recorder.FillRect(s_all, Colors.Teal));
        Check(recorder => recorder.FillRect(new(-1e9, -5, 1e9, Height + 0.1), Colors.Teal));
        Check(recorder =>
        {
            recorder.FillRect(s_all, Colors.Teal);
            recorder.FillRect(s_all, Colors.Red);
        });
        Check(recorder => recorder.FillRect(new(0, 0, 1, 1), Colors.Teal, Matrix3x2F64.CreateScale(Width, Height)));
        Check(recorder => recorder.FillRect(new(0, -Width, Height, 0), Colors.Teal, new Matrix3x2F64(0, 1, -1, 0, 0, 0))); // A quarter of a turn
        Check(recorder => recorder.FillRect(new(0, 0, Width / 2, Height / 2), Colors.Teal), Matrix3x2F64.CreateScale(2));
        Check(recorder =>
        {
            using var clip = recorder.Clip(s_all);
            using var inner = recorder.Clip(new RectF64(-5, -5, 500, 500));
            recorder.FillRect(new(-10, -10, 500, 500), Colors.Teal);
        });
        Check(recorder =>
        {
            var (inner, middle) = (new PictureRecorder(), new PictureRecorder());
            inner.FillRect(new(0, 0, 8, 8), Colors.Teal);
            middle.Draw(inner.Finish(), Matrix3x2F64.CreateScale(4));
            recorder.Draw(middle.Finish(), Matrix3x2F64.CreateScale(4));
        });

        static void Check(Action<PictureRecorder> draw, Matrix3x2F64? matrix = null) => Assert.AreEqual<Color?>(Colors.Teal, Find(draw, matrix));
    }

    [TestMethod]
    public void WhatIsLessCertain_IsNotFound()
    {
        var path = new PathBuilder().AddPolygon(new(-500, -500), new(1500, -500), new(-500, 1500)).Build(); // The recorder knows the path of a rectangle
        Check("nothing", _ => { });
        Check("too small", recorder => recorder.FillRect(new(0, 0, Width, Height - 1e-9), Colors.Teal));
        Check("moved", recorder => recorder.FillRect(s_all, Colors.Teal), Matrix3x2F64.CreateTranslation(0.001, 0));
        Check("transparent", recorder => recorder.FillRect(s_all, Colors.Teal.WithAlpha(0.999f)));
        Check("gradient", recorder => recorder.FillRect(s_all, new LinearGradient(new(0, 0), new(1, 1), Colors.Teal, Colors.Teal)));
        Check("turned", recorder => recorder.FillRect(new(-500, -500, 500, 500), Colors.Teal, Matrix3x2F64.CreateRotation(0.1)));
        Check("border", recorder => recorder.StrokeRect(new(50, 50, 60, 60), new Stroke(500), Colors.Teal));
        Check("rounded", recorder => recorder.FillRoundedRect(new(s_all, 5), Colors.Teal));
        Check("ellipse", recorder => recorder.FillEllipse(new(-500, -500, 500, 500), Colors.Teal));
        Check("path", recorder => recorder.Fill(path, Colors.Teal));
        Check("second", recorder =>
        {
            recorder.FillRect(new(0, 0, 5, 5), Colors.Red);
            recorder.FillRect(s_all, Colors.Teal);
        });
        Check("layer", recorder =>
        {
            using var layer = recorder.Layer(new LayerOptions { Opacity = 0.5 });
            recorder.FillRect(s_all, Colors.Teal);
            recorder.FillRect(new(5, 5, 9, 9), Colors.Red);
        });
        foreach (var (name, matrix) in ((string, Matrix3x2F64)[])[("no number", new(double.NaN, 0, 0, 1, 0, 0)), ("infinite", new(double.PositiveInfinity, 0, 0, 1, 0, 0)), ("flat", new(0, 0, 0, 1, 0, 0))])
        {
            Check(name, recorder => recorder.FillRect(s_all, Colors.Teal), matrix);
        }
        CheckClip("cut", recorder => recorder.Clip(new RectF64(0, 0, Width, Height - 0.5)));
        CheckClip("cut by a turned one", recorder => recorder.Clip(new RectF64(-500, -500, 500, 500), Matrix3x2F64.CreateRotation(0.1)));
        CheckClip("cut by a rounded one", recorder => recorder.Clip(new RoundedRectF64(new(-50, -50, 500, 500), 10)));
        CheckClip("cut by a path", recorder => recorder.Clip(path));
        CheckClip("a hole", recorder => recorder.ClipOut(new RectF64(5, 5, 9, 9)));
        CheckClip("hidden", recorder => recorder.Clip(default(RectF64)));
        Check("cut in a picture", recorder =>
        {
            var inner = new PictureRecorder();
            inner.FillRect(s_all, Colors.Teal);
            using var clip = recorder.Clip(new RectF64(0, 0, Width - 1, Height));
            recorder.Draw(inner.Finish());
        });

        static void Check(string name, Action<PictureRecorder> draw, Matrix3x2F64? matrix = null) => Assert.IsNull(Find(draw, matrix), name);

        static void CheckClip(string name, Func<PictureRecorder, RecordingScope> clip) => Check(name, recorder =>
        {
            using var scope = clip(recorder);
            recorder.FillRect(new(-500, -500, 500, 500), Colors.Teal);
        });
    }

    [TestMethod]
    public void OnlyTheFirstShape_IsLeftOut()
    {
        var (recorder, inner) = (new PictureRecorder(), new PictureRecorder());
        inner.FillRect(s_all, Colors.Teal);
        inner.FillRect(new(1, 1, 5, 5), Colors.Red);
        var picture = inner.Finish();
        recorder.Draw(picture);
        recorder.FillRect(new(10, 10, 20, 20), Colors.Gold);
        recorder.Draw(picture);
        foreach (var area in (PixelArea[])[s_view, new Rect32(0, 0, 30, 30)])
        {
            var builder = new FrameBuilder(new TileCache(new()));
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true, area: area);
            Assert.AreEqual(5, builder.Draws.Count);
            builder.Build(recorder.Content, Matrix3x2F64.Identity, s_view, hasDepth: true, area: area, skipsFirst: true);
            Assert.AreEqual(4, builder.Draws.Count);
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm)]
    [DataRow(PixelFormat.R5_G6_B5_UNorm)]
    [DataRow(PixelFormat.R11_G11_B10_Float)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float)]
    public void Clear_HasTheBitsOfAShape(PixelFormat format)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }
        // A shape that is not the first one goes through the shader. The GPU rounds its color, and the renderer the one of a clear. So the clear only
        // draws the colors for which this makes no difference.
        const int size = 33, half = size / 2;
        using var target = new GpuTarget(size, size, hasDepth: true, format);
        using var rented = RendererPool.Rent(out var renderer);
        var isEncoded = format is PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm or PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R5_G6_B5_UNorm;
        RenderOptions options = new() { BlendSpace = isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear };
        var random = new Random(1);
        Color[] colors =
        [
            .. from value in Enumerable.Range(0, 256) select Color.FromSrgb((byte)value, (byte)(255 - value), (byte)(value * 7)),
            .. from _ in Enumerable.Range(0, 256) select Color.FromLinear(random.NextSingle(), random.NextSingle(), random.NextSingle()),
            .. from _ in Enumerable.Range(0, 512) select Color.FromEncodedSrgb(random.NextSingle(), random.NextSingle(), random.NextSingle()),
            Color.FromLinear(-0.5f, 4, 1.5f), Color.FromLinear(2, 0.25f, 16), Color.FromLinear(1.7f, -0.3f, 0.4f),
            Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0), Color.FromDisplayP3(1, 0.5, 0),
        ];
        var recorder = new PictureRecorder();
        for (var i = 0; i < colors.Length; i++)
        {
            recorder.FillRect(new(i % size, i / size, i % size + 1, i / size + 1), colors[i]);
        }
        var shapes = Draw(options);
        var (count, largest, message) = (0, 0L, "");
        for (var i = 0; i < colors.Length; i++)
        {
            recorder.Clear();
            recorder.FillRect(new(0, 0, size, size), colors[i]);
            Assert.IsNotNull(PictureBackground.Find(recorder.Content, Matrix3x2F64.Identity, new(0, 0, size, size)));
            var clear = Draw(options);
            Assert.IsFalse(clear.AsSpan().ContainsAnyExcept(clear[0]));
            var difference = GetSteps(format, clear[0], shapes[i]);
            count += difference > 0 ? 1 : 0;
            if (difference > largest)
            {
                (largest, message) = (difference, $"{colors[i]}: {clear[0]:X} and not {shapes[i]:X}");
            }

            // A part has no clear.
            if (i % 16 == 0)
            {
                var part = Draw(options with { Background = Colors.White, Area = new Rect32(half, 0, size, half) });
                Assert.AreEqual(clear[0], part[half], $"{colors[i]}, a part");
                Assert.AreEqual(clear[0], part[(half - 1) * size + size - 1], $"{colors[i]}, a part");
            }
        }
        TestContext.WriteLine($"{count} of {colors.Length} colors have other bits, by up to {largest} steps. {message}");
        Assert.AreEqual(0, count, message);

        // The colors in bytes at least, where the target has bytes.
        Assert.IsTrue(TargetPlan.TryCreate(format, options, out var plan));
        var clears = colors.Count(color => TargetPlan.IsRoundedAlike(FrameBuilder.GetValues(color, options.BlendSpace, plan.IsClipped), format));
        TestContext.WriteLine($"The clear draws {clears} of them.");
        Assert.IsGreaterThanOrEqualTo(format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb or PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm ? 256 : 1, clears);

        UInt128[] Draw(RenderOptions options)
        {
            Action<CommandBuffer> record = commands => renderer.Render(commands, target.Framebuffer, recorder, options);
            return format switch
            {
                PixelFormat.R5_G6_B5_UNorm => [.. target.Draw<ushort>(record, RgbaFloat.Black)],
                PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R16_G16_B16_A16_Float => [.. target.Draw<ulong>(record, RgbaFloat.Black)],
                PixelFormat.R32_G32_B32_A32_Float => MemoryMarshal.Cast<Vector4, UInt128>(target.Draw(record, RgbaFloat.Black)).ToArray(),
                _ => [.. target.Draw<uint>(record, RgbaFloat.Black)],
            };
        }
    }

    [TestMethod]
    public void BlendModeAtTheRoot_SeesTheFirstRectangle()
    {
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(s_all, Colors.Red);
        using (recorder.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            recorder.FillRect(new(10, 10, 40, 40), Colors.Blue);
        }
        var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, new RenderOptions { Background = Colors.White }));
        Assert.AreEqual(Colors.Red.ToLinear(), pixels[0]);
        Assert.AreEqual(Colors.Black.ToLinear(), pixels[20 * Width + 20]);
    }

    [TestMethod]
    [DataRow(RandomSceneParts.Gradients | RandomSceneParts.Shadows | RandomSceneParts.Clips, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.Text | RandomSceneParts.Images | RandomSceneParts.Pictures, false, PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(RandomSceneParts.Layers | RandomSceneParts.Seamless | RandomSceneParts.Filters | RandomSceneParts.Text, true, PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(RandomSceneParts.LayerBackdrops | RandomSceneParts.Seamless, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.All, true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(RandomSceneParts.All, false, PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    public void PictureOverIt_IsAsOverAShape(RandomSceneParts parts, bool hasDepth, PixelFormat format)
    {
        // A small shape before the first one is hidden by it, and then there is no clear.
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedOther = RendererPool.Rent(out var other);
        var random = new Random(1);
        for (var seed = 0; seed < 12; seed++)
        {
            var scene = new RandomScene(seed, new(Width, Height), 12, parts);
            var color = Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            RenderOptions options = new()
            {
                Background = seed % 2 == 0 ? Colors.Red : null, BlendSpace = seed % 4 < 2 ? BlendSpace.Linear : BlendSpace.EncodedSrgb,
                SubpixelOrder = seed % 3 == 0 ? SubpixelOrder.Rgb : SubpixelOrder.None, IsPrecise = seed % 6 == 5,
            };
            for (var frame = 0; frame < 3; frame++)
            {
                var (clear, shape) = (Record(isFirst: true), Record(isFirst: false));
                Assert.AreEqual<Color?>(color, PictureBackground.Find(clear.Content, Matrix3x2F64.Identity, s_view));
                Assert.IsNull(PictureBackground.Find(shape.Content, Matrix3x2F64.Identity, s_view));
                var expected = Draw(other, shape, options);
                Check(Draw(renderer, clear, options), PixelArea.Everything);
                PixelArea area = new Rect32(random.Next(60), random.Next(40), 70 + random.Next(50), 50 + random.Next(40));
                var background = options.Background ?? default(Color); // A mode can leave a hole, which shows it
                expected = Draw(other, shape, options with { Background = background });
                Check(Draw(renderer, clear, options with { Background = background, Area = area }), area);
                scene.Change();

                void Check(uint[] actual, PixelArea pixels)
                {
                    for (var i = 0; i < actual.Length; i++)
                    {
                        if (pixels.IsEverything || RedrawRenderingTests.Contains(pixels, i % Width, i / Width))
                        {
                            Assert.AreEqual(expected[i], actual[i], $"Scene {seed}, frame {frame}, area {pixels}, pixel {i % Width}, {i / Width}: {actual[i]:X8} and not {expected[i]:X8}");
                        }
                    }
                }
            }

            PictureRecorder Record(bool isFirst)
            {
                var recorder = new PictureRecorder();
                if (!isFirst)
                {
                    recorder.FillRect(new(3, 3, 4, 4), Colors.White);
                }
                recorder.FillRect(s_all, color);
                scene.Record(recorder);
                return recorder;
            }
        }

        uint[] Draw(VulkanRenderer renderer, PictureRecorder recorder, RenderOptions options)
            => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), RgbaFloat.Green);
    }

    private static Color? Find(Action<PictureRecorder> draw, Matrix3x2F64? matrix)
    {
        var recorder = new PictureRecorder();
        draw(recorder);
        return PictureBackground.Find(recorder.Content, matrix ?? Matrix3x2F64.Identity, s_view);
    }

    // The largest difference of a number of two pixels, in the steps that the format has.
    private static long GetSteps(PixelFormat format, UInt128 first, UInt128 second)
    {
        int[] bits = format switch
        {
            PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => [10, 10, 10, 2],
            PixelFormat.R5_G6_B5_UNorm => [5, 6, 5],
            PixelFormat.R11_G11_B10_Float => [11, 11, 10],
            PixelFormat.R16_G16_B16_A16_UNorm or PixelFormat.R16_G16_B16_A16_Float => [16, 16, 16, 16],
            PixelFormat.R32_G32_B32_A32_Float => [32, 32, 32, 32],
            _ => [8, 8, 8, 8],
        };
        var largest = 0L;
        foreach (var count in bits)
        {
            var mask = (UInt128.One << count) - 1;
            largest = Math.Max(largest, Math.Abs((long)(first & mask) - (long)(second & mask)));
            (first, second) = (first >> count, second >> count);
        }
        return largest;
    }
}
