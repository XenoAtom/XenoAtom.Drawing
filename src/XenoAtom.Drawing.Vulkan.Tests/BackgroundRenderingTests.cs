using System.Numerics;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests <see cref="RenderOptions.Background"/>.</summary>
[TestClass]
[TestCategory("Part2")]
public sealed class BackgroundRenderingTests
{
    private const int Width = 96;
    private const int Height = 64;

    // What is in each target before. Nothing of it must be left.
    private static readonly RgbaFloat s_old = new(0, 1, 0, 1);

    private static readonly RenderOptions[] s_options =
    [
        default, new() { IsPrecise = true }, new() { BlendSpace = BlendSpace.EncodedSrgb }, new() { BlendSpace = BlendSpace.EncodedSrgb, IsPrecise = true },
    ];

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, true)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, false)]
    public void OpaqueBackground_IsLikeAShapeBelowAll(PixelFormat format, bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth, format);
        using var rented = RendererPool.Rent(out var renderer);
        var background = Color.FromSrgb(40, 90, 200);
        var (picture, pictureWithShape) = (new PictureRecorder(), new PictureRecorder());
        pictureWithShape.FillRect(new(0, 0, Width, Height), background);
        AddShapes(picture);
        AddShapes(pictureWithShape);
        foreach (var options in s_options)
        {
            var expected = Draw(target, renderer, pictureWithShape, options);
            AreNear(expected, Draw(target, renderer, picture, options with { Background = background }), $"{options.BlendSpace}, precise: {options.IsPrecise}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float)]
    public void TransparentBackground_ReplacesWhatIsThere(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var picture = new PictureRecorder();
        picture.FillRect(new(10, 10, 20, 20), Color.FromLinear(1, 0, 0, 0.5f));
        picture.FillRect(new(30, 10, 40, 20), Colors.White);
        foreach (var options in s_options)
        {
            var isEncoded = options.BlendSpace == BlendSpace.EncodedSrgb;
            var pixels = Draw(target, renderer, picture, options with { Background = default(Color) });
            Check(pixels[0], default);
            Check(pixels[15 * Width + 35], Colors.White);
            Check(pixels[15 * Width + 15], Color.FromLinear(1, 0, 0, 0.5f));

            pixels = Draw(target, renderer, picture, options with { Background = Color.FromSrgb(0, 0, 255).WithAlpha(0.5f) });
            Check(pixels[0], Color.FromLinear(0, 0, 1, 0.5f));
            Check(pixels[15 * Width + 35], Colors.White);

            // Half of the red one, and a quarter of the blue one: two thirds and one third of the color.
            Check(pixels[15 * Width + 15], isEncoded ? Color.FromEncodedSrgb(2 / 3.0, 0, 1 / 3.0, 0.75) : Color.FromLinear(2 / 3.0, 0, 1 / 3.0, 0.75));

            void Check(Vector4 actual, Color expected) => Assert.IsLessThan(1.6f / 255, GetLargest(GetNumbers(format, expected) - actual), $"{actual} and not {expected}, {options.BlendSpace}, precise: {options.IsPrecise}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float)]
    public void PictureThatDrawsNothing_LeavesTheBackground(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var picture = new PictureRecorder();
        picture.FillRect(new(10, 10, 20, 20), Colors.White);
        var background = Color.FromSrgb(200, 100, 50).WithAlpha(0.5f);
        foreach (var options in s_options)
        {
            Check(new PictureRecorder(), options);
            Check(picture, options with { Transform = Matrix3x2F64.CreateTranslation(double.NaN, 0) });
            Check(picture, options with { Transform = Matrix3x2F64.CreateTranslation(1000, 0) });
        }

        void Check(PictureRecorder recorder, RenderOptions options)
        {
            var expected = GetNumbers(format, background);
            foreach (var pixel in Draw(target, renderer, recorder, options with { Background = background }))
            {
                Assert.IsLessThan(1.1f / 255, GetLargest(expected - pixel), $"{pixel} and not {expected}, {options.BlendSpace}, precise: {options.IsPrecise}");
            }
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, 65504f, 65504f)]
    [DataRow(PixelFormat.R11_G11_B10_Float, 65024f, 64512f)]
    public void NumbersThatAreTooLarge_BecomeTheLargestOne(PixelFormat format, float largest, float largestBlue)
    {
        foreach (var value in (float[])[largest, 65519, 65520, 65536, 1e9f, float.PositiveInfinity])
        {
            Assert.AreEqual(new(largest, largest, largestBlue), TargetPlan.Round(new(value, value, value, 1), format).AsVector3(), $"{value}");
        }
        Assert.AreEqual(largestBlue, TargetPlan.Round(new(largestBlue), format).Z);
        Assert.IsLessThan(largestBlue, TargetPlan.Round(new(largestBlue * 0.95f), format).Z);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BackgroundThatIsTooBright_StaysANumber(bool isPartial)
    {
        // Something that is almost transparent keeps nearly all of it. An infinite number would be no number after it.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 20, 20), Colors.White.WithAlpha(0.25f));
        recorder.FillRect(new(30, 10, 40, 20), Colors.White);
        var options = new RenderOptions { Background = Color.FromLinear(1e6f, 65530, 2, 1), Area = isPartial ? new Rect32(5, 5, 60, 60) : PixelArea.Everything };
        var pixels = target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
        CheckPixel(8, 8, new(65504, 65504, 2, 1));
        CheckPixel(15, 15, new(49128, 49128, 1.75f, 1));
        CheckPixel(35, 15, Vector4.One);

        void CheckPixel(int x, int y, Vector4 expected)
        {
            var pixel = pixels[y * Width + x];
            for (var i = 0; i < 4; i++)
            {
                var value = (float)BitConverter.UInt16BitsToHalf((ushort)(pixel >> (16 * i)));
                Assert.AreEqual(expected[i], value, expected[i] / 1000, $"{x}, {y}, number {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void WithoutAGpu_ItIsTheSame(BlendSpace blendSpace)
    {
        using var gpu = new TestPainter(PainterKind.Gpu, Width, Height);
        using var cpu = new TestPainter(PainterKind.Cpu, Width, Height);
        foreach (var alpha in (float[])[0, 0.5f, 1])
        {
            var options = new RenderOptions { BlendSpace = blendSpace, Background = Color.FromSrgb(40, 90, 200).WithAlpha(alpha) };
            AreNear(gpu.Draw(_ => { }, options), cpu.Draw(_ => { }, options), $"Nothing, alpha {alpha}");
            AreNear(gpu.Draw(Draw, options), cpu.Draw(Draw, options), $"Shapes, alpha {alpha}");
        }

        static void Draw(PictureRecorder recorder) => AddShapes(recorder, hasLayer: false);
    }

    [TestMethod]
    public void BlendModes_DoNotSeeIt()
    {
        // Over nothing, each of these modes gives the color itself. Over the white background, the difference would be black.
        using var target = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        foreach (var mode in (BlendMode[])[BlendMode.Multiply, BlendMode.Difference, BlendMode.Overlay])
        {
            var recorder = new PictureRecorder();
            using (recorder.Layer(new LayerOptions { BlendMode = mode }))
            {
                recorder.FillRect(new(10, 10, 20, 20), Color.FromLinear(0.25f, 0.5f, 0.75f));
            }
            var pixels = Draw(target, renderer, recorder, new() { Background = Colors.White });
            Assert.IsLessThan(0.001f, GetLargest(new Vector4(0.25f, 0.5f, 0.75f, 1) - pixels[15 * Width + 15]), $"{mode}: {pixels[15 * Width + 15]}");
            Assert.AreEqual(Vector4.One, pixels[0]);
        }
    }

    [TestMethod]
    public void Layers_NeedNoPassMoreForIt()
    {
        using var target = new GpuTarget(Width, Height, hasDepth: true, PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(10, 10, 20, 20), Colors.Red);
            recorder.FillRect(new(15, 10, 25, 20), Colors.Blue);
        }
        Draw(target, renderer, recorder, default);
        var changes = renderer.TargetChanges;
        var pixels = Draw(target, renderer, recorder, new() { Background = Colors.White });
        Assert.AreEqual(changes, renderer.TargetChanges);
        Assert.AreEqual(Vector4.One, pixels[0]);
        Assert.IsLessThan(1.1f / 255, GetLargest(new Vector4(188, 188, 255, 255) / 255 - pixels[15 * Width + 22]), $"{pixels[15 * Width + 22]}");
    }

    [TestMethod]
    public void Frames_AllocateNothing()
    {
        foreach (var format in (PixelFormat[])[PixelFormat.R8_G8_B8_A8_UNorm_SRgb, PixelFormat.R8_G8_B8_A8_UNorm])
        {
            using var target = new GpuTarget(Width, Height, format: format);
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            var (recorder, empty) = (new PictureRecorder(), new PictureRecorder());
            recorder.FillRect(new(10, 10, 20, 20), Colors.White);
            var commands = target.Commands;
            var allocated = 0L;
            for (var frame = 0; frame < 100; frame++)
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                var start = GC.GetAllocatedBytesForCurrentThread();
                renderer.Render(commands, target.Framebuffer, frame % 2 == 0 ? recorder : empty, new() { Background = Colors.Teal });
                if (frame >= 50)
                {
                    allocated += GC.GetAllocatedBytesForCurrentThread() - start;
                }
                commands.End();
                GpuTarget.Device.Submit(commands).Wait();
            }
            GpuDevice.CheckMessages();
            Assert.AreEqual(0, allocated, $"{format}");
        }
    }

    private static void AddShapes(PictureRecorder recorder, bool hasLayer = true)
    {
        recorder.FillRect(new(10, 10, 30.5, 30), Color.FromSrgb(250, 200, 20));
        recorder.FillEllipse(new(25, 5, 70, 50), Color.FromSrgb(10, 20, 30).WithAlpha(0.6f));
        recorder.Fill(new PathBuilder().AddPolygon(new(40, 60), new(90, 12), new(80, 55)).Build(), Color.FromSrgb(250, 250, 250));
        if (!hasLayer)
        {
            return;
        }
        using (recorder.Layer(0.5f))
        {
            recorder.FillRect(new(60, 5, 80, 25), Colors.Red);
            recorder.FillRect(new(70, 5.5, 95, 20), Colors.White);
        }
    }

    // What a pixel of the format gets for a color.
    private static Vector4 GetNumbers(PixelFormat format, Color color) => FrameBuilder.GetValues(color, format == PixelFormat.R8_G8_B8_A8_UNorm ? BlendSpace.EncodedSrgb : BlendSpace.Linear, isClipped: false) switch
    {
        // The test reads an sRGB target without its curve.
        var values when format == PixelFormat.R8_G8_B8_A8_UNorm_SRgb => new((float)ExactImage.Encode(values.X), (float)ExactImage.Encode(values.Y), (float)ExactImage.Encode(values.Z), values.W),
        var values => values,
    };

    private static Vector4[] Draw(GpuTarget target, VulkanRenderer renderer, PictureRecorder recorder, RenderOptions options)
    {
        Action<CommandBuffer> record = commands => renderer.Render(commands, target.Framebuffer, recorder, options);
        return target.Framebuffer.ColorTargets[0].Format == PixelFormat.R32_G32_B32_A32_Float ? target.Draw(record, s_old)
            : [.. target.Draw<ColorRgba8>(record, s_old).Select(pixel => new Vector4(pixel.R, pixel.G, pixel.B, pixel.A) / 255)];
    }

    private static void AreNear(Vector4[] expected, Vector4[] actual, string message)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsLessThan(1.1f / 255, GetLargest(expected[i] - actual[i]), $"{message}, pixel {i % Width}, {i / Width}: {actual[i] * 255} and not {expected[i] * 255}");
        }
    }

    private static float GetLargest(Vector4 difference)
    {
        var value = Vector4.Abs(difference);
        return Math.Max(Math.Max(value.X, value.Y), Math.Max(value.Z, value.W));
    }
}
