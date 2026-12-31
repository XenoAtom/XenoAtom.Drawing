using System.Globalization;
using System.Numerics;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>Tests what is mixed, in each format that a target can have.</summary>
[TestClass]
[TestCategory("Part2")]
internal sealed class BlendingTests
{
    private const int Width = 96;
    private const int Height = 64;

    private static readonly RenderOptions s_encoded = new() { BlendSpace = BlendSpace.EncodedSrgb };
    private static readonly RenderOptions s_precise = new() { IsPrecise = true };

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float)]
    [DataRow(PixelFormat.R11_G11_B10_Float)]
    [DataRow(PixelFormat.R5_G6_B5_UNorm)]
    public void HalfOfWhiteOverBlack(PixelFormat format)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }

        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0, 0, 0));
        recorder.FillRect(new(10, 10, 50.5, 50), Color.FromLinear(1, 1, 1, 0.5f));
        recorder.FillRect(new(60, 10, 70, 50), Color.FromSrgb(200, 100, 50));
        var step = format switch
        {
            PixelFormat.R5_G6_B5_UNorm => 0.03,
            PixelFormat.R11_G11_B10_Float => 0.01,
            _ => 0.004,
        };
        foreach (var isPrecise in (bool[])[false, true])
        {
            // A half of the light has the number 187.5, and the half of the number 255 is 127.5: a driver can round both up or down. In the
            // column 50, it is a quarter.
            Check(new() { IsPrecise = isPrecise }, 187.516, 137);
            Check(new() { IsPrecise = isPrecise, BlendSpace = BlendSpace.EncodedSrgb }, 127.5, 63.75);
        }

        void Check(RenderOptions options, double half, double quarter)
        {
            var pixels = Draw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            AreNear(new(0, 0, 0), pixels[20 * Width + 5]);
            AreNear(new((float)half / 255), pixels[20 * Width + 20]);
            AreNear(new((float)quarter / 255), pixels[20 * Width + 50]);
            AreNear(new Vector3(200, 100, 50) / 255, pixels[20 * Width + 65]);

            void AreNear(Vector3 expected, Vector3 actual) => Assert.IsLessThan(step, GetLargest(Vector3.Abs(expected - actual)), $"{expected} and not {actual} with {options.BlendSpace}, precise: {options.IsPrecise}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, 255)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm, 255)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, 1023)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, 1023)]
    public void AlmostOpaqueSources_ChooseWhetherToKeepTheBackground(PixelFormat format, int steps)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }
        using var target = new GpuTarget(Width, Height, format: format);
        using var renderer = new GpuRenderer(GpuTarget.Device) { MinAreaPixels = 1, WaitsForAreas = true };
        var recorder = new PictureRecorder();
        // The smallest alpha that the shader leaves as it is. It raises the ones from half a step on to this.
        var firstKept = steps == 255 ? 1029.0 / 524288 : 1538.0 / 2097152;
        foreach (var options in new[] { s_encoded, s_encoded with { SubpixelOrder = SubpixelOrder.Rgb }, s_encoded with { IsPrecise = true } })
        {
            // With a working target the final shader sees half floats. Use exactly representable alphas there.
            var inside = options.IsPrecise ? 1 - (steps == 255 ? 3 : 1) / 2048.0 : 1 - 0.45 / steps;
            var outside = options.IsPrecise ? 1 - (steps == 255 ? 6 : 2) / 2048.0 : 1 - 0.55 / steps;
            // A third of a step alone rounds down. Even a very small share of white rounds it up.
            var color = Color.FromEncodedSrgb(1.0 / (3 * steps), 0, 0);
            recorder.Clear();
            recorder.FillRect(new(0, 0, Width / 2, 16), color.WithAlpha(inside));
            recorder.FillRect(new(0, 16, Width, 32), color.WithAlpha(outside));
            var gradient = new LinearGradient(new(Width, 0), new(Width + 1, 0), color, Colors.Red);
            recorder.FillRect(new(0, 32, Width, 48), new Paint(gradient).MultiplyOpacity(inside));
            recorder.FillRect(new(0, 48, Width, 56), Colors.Black.WithAlpha(0.4 / steps));
            recorder.FillRect(new(0, 56, Width / 3, 64), Colors.Black.WithAlpha(0.6 / steps));
            recorder.FillRect(new(Width / 3, 56, 2 * Width / 3, 64), Colors.Black.WithAlpha(firstKept));
            recorder.FillRect(new(2 * Width / 3, 56, Width, 64), Colors.Black.WithAlpha(1.1 / steps));
            recorder.FillRect(new(Width / 2, 0, Width, 16), Colors.White.WithAlpha(1 - 0.7 / steps));
            var black = DrawOver(RgbaFloat.Black);
            var white = DrawOver(RgbaFloat.White);
            foreach (var y in new[] { 8, 40 })
            {
                Assert.AreEqual(0, Red(black, y), $"{format}, row {y}");
                Assert.AreEqual(Red(black, y), Red(white, y), $"{format}, row {y}");
            }
            Assert.AreEqual(1, Red(white, 24), $"{format}, below the opaque limit");
            Assert.AreEqual(steps, Red(white, 8, Width - 8), $"{format}, white on white");
            Assert.AreEqual(steps, Red(white, 52), $"{format}, faint black");
            // With 8 bits that is just above half a step. With 10 bits it is three quarters: 1022.25 becomes 1022, or 1023 on Lavapipe, which
            // mixes 16 bits and cuts them off. So this only has to be the same as the alpha that stays as it is, and a whole step must show anywhere.
            Assert.AreEqual(steps == 255 ? steps - 1 : Red(white, 60, Width / 2), Red(white, 60), $"{format}, visible black");
            Assert.IsLessThan(steps, Red(white, 60, Width - 8), $"{format}, black with a whole step");

            uint[] DrawOver(RgbaFloat background)
                => target.Draw<uint>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), background);
        }

        int Red(uint[] pixels, int y, int x = 8)
        {
            var shift = format switch { PixelFormat.B8_G8_R8_A8_UNorm => 16, PixelFormat.B10_G10_R10_A2_UNorm => 20, _ => 0 };
            return (int)(pixels[y * Width + x] >> shift) & steps;
        }
    }

    [TestMethod]
    public void ManyLayersThatAreAlmostTransparent()
    {
        // The example of the docs: 32 black layers with an opacity of 1/255 over white.
        CheckDirect(255, PixelFormat.R8_G8_B8_A8_UNorm_SRgb, default);
        CheckDirect(223, PixelFormat.R8_G8_B8_A8_UNorm, s_encoded);

        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(1, 1, 1));
        AddLayers(recorder, 32);

        // The exact numbers are 241.3 and 224.9, and a float with 16 bits rounds a little too.
        Assert.IsInRange(240, 242, Draw(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, s_precise));
        Assert.IsInRange(240, 242, Draw(PixelFormat.R8_G8_B8_A8_UNorm, default));
        Assert.IsInRange(240, 242, Draw(PixelFormat.R16_G16_B16_A16_Float, default));
        Assert.IsInRange(223, 226, Draw(PixelFormat.R8_G8_B8_A8_UNorm, s_encoded with { IsPrecise = true }));
        Assert.AreEqual(241, Draw(PixelFormat.R32_G32_B32_A32_Float, default));

        int Draw(PixelFormat format, RenderOptions options) => DrawNumbers(recorder, format, options)[0];

        // A target with 8 bits rounds after each layer, and a device can take either of the two numbers around the exact one. An RX 7600 XT makes 254 of
        // 254.56. So the first picture has one layer over each number, and says what 32 of them must give on this device.
        static void CheckDirect(int withNearestNumbers, PixelFormat format, RenderOptions options)
        {
            var (one, many) = (new PictureRecorder(), new PictureRecorder());
            for (var number = 0; number < 256; number++)
            {
                one.FillRect(RectF64.FromSize(number % Width, number / Width, 1, 1), Color.FromSrgb((byte)number, (byte)number, (byte)number));
            }
            AddLayers(one, 1);
            many.FillRect(new(0, 0, Width, Height), Color.FromLinear(1, 1, 1));
            AddLayers(many, 32);

            var (next, others, largest, expected) = (DrawNumbers(one, format, options), 0, 0.0, 255);
            for (var number = 0; number < 256; number++)
            {
                const double rest = 254 / 255.0;
                var exact = options.BlendSpace == BlendSpace.EncodedSrgb ? number * rest : ExactImage.Encode(ExactImage.Decode(number / 255.0) * rest) * 255;
                var error = Math.Abs(next[number] - exact);
                Assert.IsLessThan(1, error, $"{format}: {next[number]} and not {exact} after {number}");
                others += error > 0.501 ? 1 : 0;
                largest = Math.Max(largest, error);
            }
            for (var i = 0; i < 32; i++)
            {
                expected = next[expected];
            }
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{format}: {others} of 256 numbers are not the nearest one. The largest error is {largest:0.000} of a step, and must be below 1. 32 layers over white give {expected}"));
            Assert.IsTrue(others != 0 || expected == withNearestNumbers);
            Assert.AreEqual(expected, DrawNumbers(many, format, options)[0]);
        }

        static void AddLayers(PictureRecorder recorder, int count)
        {
            for (var i = 0; i < count; i++)
            {
                recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0, 0, 0, 1f / 255));
            }
        }

        static int[] DrawNumbers(PictureRecorder recorder, PixelFormat format, RenderOptions options)
        {
            using var target = new GpuTarget(Width, Height, format: format);
            using var rented = RendererPool.Rent(out var renderer);
            return [.. BlendingTests.Draw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, options)).Select(static pixel => (int)Math.Round(pixel.X * 255))];
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, true)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, false)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, true)]
    public void Pictures_AreTheSameAsInAFloatTarget(PixelFormat format, bool isPrecise)
    {
        using var target = new GpuTarget(Width, Height, format: format, hasDepth: true);
        using var floatTarget = new GpuTarget(Width, Height);
        using var rented = RendererPool.Rent(out var renderer);
        using var rentedFloatRenderer = RendererPool.Rent(out var floatRenderer);

        // The limits below have room for a device that mixes with the alpha of the shader, or with the nearest one of 16 bits. This is what another
        // device adds.
        var directError = GetLightError(PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        var workingAlpha = MeasureAlphaError(PixelFormat.R16_G16_B16_A16_Float);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The largest error of an alpha with 16 bits: {workingAlpha:F6}"));
        Assert.IsLessThan(1.0 / 2048 + 1e-6, workingAlpha);
        var random = new RandomNumbers(1);
        for (var i = 0; i < 10; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), Color.FromSrgb(240, 240, 240));
            for (var shape = 0; shape < 12; shape++)
            {
                var color = Color.FromEncodedSrgb(random.Next(0, 1), random.Next(0, 1), random.Next(0, 1), random.NextInt(2) == 0 ? 0.5 : 1);
                recorder.Fill(new PathBuilder().AddPolygon(Next(), Next(), Next(), Next()).Build(), color);
                recorder.FillEllipse(RectF64.FromPoints(Next(), Next()), color);
            }
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var options = new RenderOptions { BlendSpace = blendSpace, IsPrecise = isPrecise };
                var expected = Draw(floatTarget, PixelFormat.R32_G32_B32_A32_Float, commands => floatRenderer.Render(commands, floatTarget.Framebuffer, recorder, options));
                var pixels = Draw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, options));

                // Without the working target, each layer rounds again, and dark light has large steps.
                var isDirect = !isPrecise && (blendSpace == BlendSpace.EncodedSrgb) == (format == PixelFormat.R8_G8_B8_A8_UNorm);
                var error = (isDirect ? 4 : 1.1) / 255;

                // A wrong alpha only shows in dark light: it is far less than a step of the numbers of sRGB in light colors, or when they are mixed.
                var lightError = blendSpace == BlendSpace.Linear ? isDirect ? directError : Math.Max(0, workingAlpha - 1.0 / 4096) : 0;
                for (var j = 0; j < pixels.Length; j++)
                {
                    var difference = Math.Max(GetDifference(pixels[j].X, expected[j].X), Math.Max(GetDifference(pixels[j].Y, expected[j].Y), GetDifference(pixels[j].Z, expected[j].Z)));
                    Assert.IsLessThan(error, difference, $"Picture {i}, {blendSpace}, pixel {j % Width}, {j / Width}: {pixels[j] * 255} and not {expected[j] * 255}");
                }

                // How far a number is from all that the light can be.
                double GetDifference(double actual, double expected)
                {
                    if (lightError == 0)
                    {
                        return Math.Abs(actual - expected);
                    }
                    var light = ExactImage.Decode(expected);
                    return Math.Max(0, Math.Max(actual - ExactImage.Encode(light + lightError), ExactImage.Encode(light - lightError) - actual));
                }
            }
        }

        PointF64 Next() => new(random.Next(-10, Width + 10), random.Next(-10, Height + 10));
    }

    [TestMethod]
    public void WhatIsBelowThePicture_Stays()
    {
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 20, 20), Colors.White);
        recorder.FillRect(new(30, 10, 40, 20), Color.FromLinear(1, 1, 1, 0.5f));
        foreach (var options in (RenderOptions[])[default, s_precise, s_encoded])
        {
            var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, options), new RgbaFloat(0, 0.2f, 0.4f, 1));
            Assert.AreEqual(new ColorRgba8(0, 51, 102, 255), pixels[0]);
            Assert.AreEqual(new ColorRgba8(255, 255, 255, 255), pixels[15 * Width + 15]);

            // The picture as a whole is mixed with the numbers that the target has.
            var mixed = pixels[15 * Width + 35];
            Assert.IsInRange(127, 128, (int)mixed.R);
            Assert.IsInRange(152, 153, (int)mixed.G); // 127.5 + 25.5, but some drivers round each of them
            Assert.AreEqual(255, mixed.A);
            Assert.IsInRange(178, 179, (int)mixed.B);
        }
    }

    [TestMethod]
    public void ColorsOutsideOfSrgb()
    {
        // Twice the light of red, and a green that sRGB does not have. Half of a pixel is covered.
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0, 0, 0));
        recorder.FillRect(new(10, 10, 20.5, 20), Color.FromLinear(2, 0, 0));
        recorder.FillRect(new(30, 10, 40, 20), Color.FromLinear(-0.2f, 1, 0));
        using var rented = RendererPool.Rent(out var renderer);
        using var floatTarget = new GpuTarget(Width, Height);
        foreach (var options in (RenderOptions[])[default, s_encoded])
        {
            var values = floatTarget.Draw(commands => renderer.Render(commands, floatTarget.Framebuffer, recorder, options));
            Assert.IsLessThan(0.003f, Vector4.Distance(new(2, 0, 0, 1), values[15 * Width + 15]));
            Assert.IsLessThan(0.003f, Vector4.Distance(new(-0.2f, 1, 0, 1), values[15 * Width + 35]));
        }

        // A format with numbers up to 1 clips the color, and then takes the half.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        foreach (var options in (RenderOptions[])[default, s_precise, s_encoded])
        {
            var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            Assert.AreEqual(new ColorRgba8(255, 0, 0, 255), pixels[15 * Width + 15]);
            var half = pixels[15 * Width + 20];
            var expected = options.BlendSpace == BlendSpace.EncodedSrgb ? 127 : 187; // 127.5 and 187.516, rounded up or down
            Assert.IsInRange(expected, expected + 1, (int)half.R);
            Assert.AreEqual((0, 0, 255), (half.G, half.B, half.A));
            Assert.AreEqual(new ColorRgba8(0, 255, 0, 255), pixels[15 * Width + 35]);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnAlphaAbove1_CountsAs1(bool hasDepth)
    {
        using var target = new GpuTarget(Width, Height, hasDepth);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(0.2f, 0.2f, 0.2f));
        recorder.FillRect(new(10, 10, 20.5, 20), Color.FromLinear(0.5f, 0.25f, 0, 2));
        recorder.FillRect(new(30, 10, 40.5, 20), new Paint(new LinearGradient(new(0, 0), new(1, 0), Colors.Red, Color.FromLinear(0.5f, 0.25f, 0, 3))).MultiplyOpacity(4));
        foreach (var options in (RenderOptions[])[default, s_encoded])
        {
            var pixels = target.Draw(commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            foreach (var x in (int[])[15, 35])
            {
                var difference = Vector4.Abs(new Vector4(0.5f, 0.25f, 0, 1) - pixels[15 * Width + x]);
                Assert.IsLessThan(0.002f, Math.Max(GetLargest(difference.AsVector3()), difference.W), $"{pixels[15 * Width + x]} at {x}, {options.BlendSpace}");
            }
        }
    }

    [TestMethod]
    public void RecordingsThatShareAWorkingTarget_DoNotMixTheirPictures()
    {
        // Recorded one after the other, submitted in another order, and twice where this is possible.
        using var target = new GpuTarget(Width, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var recordings = new List<(CommandBuffer Commands, byte Red)>();
        for (var i = 0; i < 6; i++)
        {
            var recorder = new PictureRecorder();
            recorder.FillRect(new(0, 0, Width, Height), Color.FromSrgb((byte)(i * 10), 0, 0));
            var commands = GpuTarget.Device.CreateCommandBuffer();
            target.Record(commands, commands => renderer.Render(commands, target.Framebuffer, recorder, default));
            recordings.Add((commands, (byte)(i * 10)));
        }

        // Others throw the target away.
        for (var i = 1; i < 10; i++)
        {
            using var other = new GpuTarget(Width + i, Height, format: PixelFormat.R8_G8_B8_A8_UNorm);
            other.Draw<ColorRgba8>(commands => renderer.Render(commands, other.Framebuffer, new PictureRecorder(), default));
        }
        recordings.Reverse();
        foreach (var (commands, red) in Enumerable.Repeat(recordings, GpuTarget.SubmitCount).SelectMany(static list => list))
        {
            Assert.AreEqual(new ColorRgba8(red, 0, 0, 255), target.Submit<ColorRgba8>(commands)[10]);
        }
        recordings.ForEach(recording => recording.Commands.Dispose());
    }

    [TestMethod]
    public void WorkingTargetWithoutAUse_IsFreed()
    {
        using var targets = new WorkingTargets(GpuTarget.Device);
        targets.BeginFrame();
        var old = targets.Get(Width, Height, PixelFormat.R16_G16_B16_A16_Float);
        var used = targets.Get(Width + 1, Height, PixelFormat.R16_G16_B16_A16_Float);
        for (var frame = 0; frame < WorkingTargets.MaxAge; frame++)
        {
            targets.BeginFrame();
            Assert.AreSame(used, targets.Get(Width + 1, Height, PixelFormat.R16_G16_B16_A16_Float));
        }
        Assert.IsFalse(old.Texture.IsDisposed);
        targets.BeginFrame();
        Assert.IsTrue(old.Texture.IsDisposed && old.Framebuffer.IsDisposed);
        Assert.IsFalse(used.Texture.IsDisposed);
    }

    [TestMethod]
    public void FramebufferThatIsNotSupported_Throws()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var description = TextureDescription.Texture2D(Width, Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.RenderTarget);
        using var texture = GpuTarget.Device.CreateTexture(description);
        using var otherTexture = GpuTarget.Device.CreateTexture(description);
        using var integers = GpuTarget.Device.CreateTexture(description with { Format = PixelFormat.R32_UInt });
        using var twoTargets = GpuTarget.Device.CreateFramebuffer(new FramebufferDescription(null, texture, otherTexture));
        using var integerTarget = GpuTarget.Device.CreateFramebuffer(new FramebufferDescription(null, integers));
        using var commands = GpuTarget.Device.CreateCommandBuffer();
        commands.Begin();
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, twoTargets, new PictureRecorder(), default));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(commands, integerTarget, new PictureRecorder(), default));
        commands.End();
    }

    /// <summary>
    /// Gets how much light a mixed color can be off in a target with 8 bits of sRGB, because the device rounds the alpha. It is 0 if the device mixes with the
    /// alpha of the shader.
    /// </summary>
    internal static double GetLightError(PixelFormat format)
    {
        // A number with 8 bits only shows the error up to its own step, which is this much light in dark colors.
        const double step = 1 / 12.92 / 255;
        var error = MeasureAlphaError(format);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"The largest error of an alpha with 8 bits: {error:F6}, and it must be below {1.0 / 255 + step:F6}"));
        Assert.IsLessThan(1.0 / 255 + step, error);
        return Math.Max(0, error - step);
    }

    // Black over white leaves 1 - alpha of the light. How far this is off is the error of the alpha: a device brings it to the precision of the
    // target before it mixes. Vulkan asks for no more, and lets the device take the next number at either side.
    private static double MeasureAlphaError(PixelFormat format)
    {
        using var target = new GpuTarget(Width, Height, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, Width, Height), Color.FromLinear(1, 1, 1));
        for (var i = 0; i < Width * Height; i++)
        {
            recorder.FillRect(RectF64.FromSize(i % Width, i / Width, 1, 1), Color.FromLinear(0, 0, 0, GetAlpha(i)));
        }
        var pixels = Draw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, default));
        return pixels.Select((pixel, i) => Math.Abs(ExactImage.Decode(pixel.X) - (1 - (double)GetAlpha(i)))).Max();

        // The last step of 8 bits, where the numbers of sRGB show the smallest differences of the light.
        static float GetAlpha(int i) => 1 - (i + 0.5f) / (Width * Height) / 255;
    }

    private static float GetLargest(Vector3 value) => Math.Max(Math.Max(value.X, value.Y), value.Z);

    // The colors of all pixels, as numbers of sRGB from 0 to 1.
    private static Vector3[] Draw(GpuTarget target, PixelFormat format, Action<CommandBuffer> record)
    {
        switch (format)
        {
            case PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.R8_G8_B8_A8_UNorm_SRgb:
                return [.. target.Draw<ColorRgba8>(record).Select(pixel => new Vector3(pixel.R, pixel.G, pixel.B) / 255)];
            case PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb:
                return [.. target.Draw<ColorRgba8>(record).Select(pixel => new Vector3(pixel.B, pixel.G, pixel.R) / 255)];
            case PixelFormat.R10_G10_B10_A2_UNorm:
                return [.. target.Draw<uint>(record).Select(pixel => new Vector3(pixel & 1023, (pixel >> 10) & 1023, (pixel >> 20) & 1023) / 1023)];
            case PixelFormat.B10_G10_R10_A2_UNorm:
                return [.. target.Draw<uint>(record).Select(pixel => new Vector3((pixel >> 20) & 1023, (pixel >> 10) & 1023, pixel & 1023) / 1023)];
            case PixelFormat.R16_G16_B16_A16_UNorm:
                return [.. target.Draw<ulong>(record).Select(pixel => new Vector3(pixel & 65535, (pixel >> 16) & 65535, (pixel >> 32) & 65535) / 65535)];
            case PixelFormat.R5_G6_B5_UNorm:
                return [.. target.Draw<ushort>(record).Select(pixel => new Vector3((pixel >> 11) / 31f, ((pixel >> 5) & 63) / 63f, (pixel & 31) / 31f))];
            case PixelFormat.R16_G16_B16_A16_Float:
                return [.. target.Draw<(Half R, Half G, Half B, Half A)>(record).Select(pixel => ToSrgb((float)pixel.R, (float)pixel.G, (float)pixel.B))];
            case PixelFormat.R11_G11_B10_Float:
                return [.. target.Draw<uint>(record).Select(pixel => ToSrgb(ToSingle(pixel & 2047, 6), ToSingle((pixel >> 11) & 2047, 6), ToSingle(pixel >> 22, 5)))];
            default:
                return [.. target.Draw(record).Select(pixel => ToSrgb(pixel.X, pixel.Y, pixel.Z))];
        }

        static Vector3 ToSrgb(float r, float g, float b)
        {
            var (red, green, blue) = Color.FromLinear(r, g, b).ToEncodedSrgb();
            return new(red, green, blue);
        }

        // A small float without a sign, and with 5 bits for the exponent.
        static float ToSingle(uint bits, int fraction) => (float)BitConverter.UInt16BitsToHalf((ushort)(bits << (10 - fraction)));
    }
}
