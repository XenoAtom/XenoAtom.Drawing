// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests <see cref="OutputColor"/> on <see cref="VulkanRenderer"/> against the exact <see cref="double"/> reference and <see cref="BitmapRenderer"/>.</summary>
[TestClass]
public sealed class OutputColorRenderingTests
{
    private static readonly Color[] s_testColors =
    [
        Colors.Black,
        Colors.White,
        Colors.Red,
        Colors.Green,
        Colors.Blue,
        Color.FromSrgb(128, 64, 192),
        Color.FromDisplayP3(1, 0, 0),
        Color.FromDisplayP3(0, 1, 0),
        Color.FromDisplayP3(0, 0, 1),
        Color.FromDisplayP3(0.85, 0.3, 0.15),
        Color.FromRec2020(1, 0, 0),
        Color.FromRec2020(0, 1, 0),
        Color.FromRec2020(0, 0, 1),
        Color.FromLinear(2.0, 2.0, 2.0),
        Color.FromLinear(4.0, 1.5, 0.5),
        Color.FromLinear(10.0, 10.0, 10.0),
        Color.FromLinear(50.0, 20.0, 5.0),
        Color.FromLinear(-0.2, 0.5, 1.5),
        Color.FromLinear(0.3, 0.6, 0.9, 0.5),
    ];

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm_SRgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.B8_G8_R8_A8_UNorm, ColorPrimaries.Rec2020, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, null)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Pq, 100.0, 4.0)]
    [DataRow(PixelFormat.R10_G10_B10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, null)]
    [DataRow(PixelFormat.B10_G10_R10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, 2.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_UNorm, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, 5.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Srgb, OutputCurve.Linear, 203.0, 1.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Srgb, OutputCurve.Linear, 203.0, 4.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.DisplayP3, OutputCurve.Linear, 203.0, null)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Rec2020, OutputCurve.Linear, 203.0, 3.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Srgb, OutputCurve.ScRgb, 203.0, null)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Srgb, OutputCurve.ScRgb, 240.0, 4.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, null)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Rec2020, OutputCurve.Pq, 240.0, 5.0)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, null)]
    [DataRow(PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, 2.5)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, ColorPrimaries.Srgb, OutputCurve.ScRgb, 203.0, 4.0)]
    [DataRow(PixelFormat.R32_G32_B32_A32_Float, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, null)]
    [DataRow(PixelFormat.R11_G11_B10_Float, ColorPrimaries.DisplayP3, OutputCurve.Linear, 203.0, 4.0)]
    public void VulkanRenderer_MatchesExactReferenceAndCpu(PixelFormat format, ColorPrimaries primaries, OutputCurve curve, double whiteLevel, double? headroom)
    {
        if (!GpuTarget.Device.GetPixelFormatSupport(format, TextureKind.Texture2D, TextureUsage.RenderTarget | TextureUsage.Sampled))
        {
            Assert.Inconclusive($"The device does not have {format}.");
        }

        var width = s_testColors.Length;
        var recorder = new PictureRecorder();
        for (var i = 0; i < width; i++)
        {
            recorder.FillRect(new(i, 0, i + 1, 1), s_testColors[i]);
        }

        using var target = new GpuTarget(width, 1, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var cpuRenderer = new BitmapRenderer();
        var output = new OutputColor { Primaries = primaries, Curve = curve, WhiteLevel = whiteLevel, Headroom = headroom };
        var isHardwareSrgb = format is PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb;
        var isUnsignedFloat = format == PixelFormat.R11_G11_B10_Float;

        foreach (var blendSpace in Enum.GetValues<BlendSpace>())
        {
            var options = new RenderOptions { Background = Colors.Black, BlendSpace = blendSpace, Output = output };
            var actualPixels = ReadRaw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, options));

            // Compare with CPU when there is a matching BitmapFormat.
            Bitmap? cpuBitmap = null;
            if (TryGetBitmapFormat(format) is { } bitmapFormat)
            {
                var cpuTarget = new WritableBitmap(new(width, 1), bitmapFormat, BitmapAlpha.Opaque);
                cpuRenderer.Render(cpuTarget, recorder, options);
                cpuBitmap = cpuTarget.ToBitmap();
            }

            for (var i = 0; i < width; i++)
            {
                var c = s_testColors[i];
                double lr, lg, lb;
                if (blendSpace == BlendSpace.EncodedSrgb)
                {
                    var (er, eg, eb) = c.ToSrgbF32();
                    (lr, lg, lb) = (DecodeMirrored(er * c.A), DecodeMirrored(eg * c.A), DecodeMirrored(eb * c.A));
                }
                else
                {
                    (lr, lg, lb) = (c.R * c.A, c.G * c.A, c.B * c.A);
                }

                var expected = OutputColorReference.Convert(lr, lg, lb, 1.0, primaries, curve, whiteLevel, headroom,
                    isPremultiplied: false, isOpaque: true, isHardwareSrgb: isHardwareSrgb, isUnsignedFloat: isUnsignedFloat);
                AssertClose(expected, actualPixels[i], format, curve, blendSpace, $"{format} {blendSpace} {primaries} {curve} pixel {i}");

                if (cpuBitmap is not null)
                {
                    var cpuPixel = OutputColorReference.ReadRaw(cpuBitmap, i, 0);
                    AssertClose(cpuPixel, actualPixels[i], format, curve, blendSpace, $"CPU vs GPU {format} {blendSpace} pixel {i}");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(16, OutputCurve.Pq)]
    [DataRow(18, OutputCurve.Hlg)]
    public void HdrRoundTrip_CicpDecodeToOutputEncode(int transfer, OutputCurve curve)
    {
        // Decode Rec. 2020 + PQ/HLG samples via ColorProfile.FromCicp, render with OutputColor(Rec2020, Pq/Hlg), and recover the encoded values.
        const int count = 64;
        var profile = ColorProfile.FromCicp(9, transfer);
        var samples = new ushort[count * 4];
        for (var i = 0; i < count; i++)
        {
            var v = (ushort)Math.Round(i * 65535.0 / (count - 1));
            // Keep all three channels non-zero (or zero together) so RgbaF16Linear (10-bit mantissa) does not cancel to a residual in a zero channel.
            var mid = (ushort)Math.Clamp(v / 2 + (i == 0 ? 0 : 16384), 0, 65535);
            samples[i * 4] = v;
            samples[i * 4 + 1] = mid;
            samples[i * 4 + 2] = (ushort)Math.Clamp(v * 3 / 4, 0, 65535);
            samples[i * 4 + 3] = 65535;
        }
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(count, 1), Profile = profile };
        var decoded = new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear }.CreateBitmap(info, info.StoredSize, samples, count * 4);

        var recorder = new PictureRecorder();
        recorder.DrawImage(decoded, new RectF64(0, 0, count, 1), new ImageOptions { Filter = ImageFilter.Nearest });

        using var target = new GpuTarget(count, 1, format: PixelFormat.R10_G10_B10_A2_UNorm);
        using var rented = RendererPool.Rent(out var renderer);
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = curve, WhiteLevel = 203 },
        };
        var gpu = ReadRaw(target, PixelFormat.R10_G10_B10_A2_UNorm, commands => renderer.Render(commands, target.Framebuffer, recorder, options));

        var cpuTarget = new WritableBitmap(new(count, 1), BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque);
        new BitmapRenderer().Render(cpuTarget, recorder, options);
        var cpu = cpuTarget.ToBitmap();

        for (var i = 0; i < count; i++)
        {
            var expected = (samples[i * 4] / 65535.0, samples[i * 4 + 1] / 65535.0, samples[i * 4 + 2] / 65535.0, 1.0);
            AssertClose(expected, gpu[i], PixelFormat.R10_G10_B10_A2_UNorm, curve, BlendSpace.Linear, $"GPU {curve} {i}");
            var cpuPixel = OutputColorReference.ReadRaw(cpu, i, 0);
            AssertClose(cpuPixel, gpu[i], PixelFormat.R10_G10_B10_A2_UNorm, curve, BlendSpace.Linear, $"CPU vs GPU {curve} {i}");
        }
    }

    [TestMethod]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm_SRgb)]
    [DataRow(PixelFormat.R8_G8_B8_A8_UNorm)]
    public void DisplayP3Gradient_HasDitheringAndKeepsWideColorsOnGpu(PixelFormat format)
    {
        using var target = new GpuTarget(64, 64, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb };

        // 1. Slow Display P3 gradient is dithered (vertical variation within columns).
        var slow = new PictureRecorder();
        slow.FillRect(new(0, 0, 64, 64), new LinearGradient(new(0, 0), new(64, 0), Color.FromDisplayP3(0.5, 0.2, 0.2), Color.FromDisplayP3(0.52, 0.21, 0.2)));
        var slowPixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, slow, new RenderOptions { Background = Colors.Black, Output = output }));
        var hasVariation = false;
        for (var x = 1; x < 63; x++)
        {
            var first = slowPixels[x].R;
            for (var y = 1; y < 8; y++)
            {
                if (slowPixels[y * 64 + x].R != first)
                {
                    hasVariation = true;
                    break;
                }
            }
        }
        Assert.IsTrue(hasVariation, $"{format}: Display P3 gradient should be dithered.");

        // 2. Wide Display P3 gradient (P3 red -> P3 green) preserves out-of-sRGB colors without clipping or NaN.
        var wide = new PictureRecorder();
        wide.FillRect(new(0, 0, 64, 64), new LinearGradient(new(0, 0), new(64, 0), Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0))
        {
            Interpolation = ColorSpace.Linear,
        });
        foreach (var blendSpace in Enum.GetValues<BlendSpace>())
        {
            var pixels = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, wide, new RenderOptions { Background = Colors.Black, BlendSpace = blendSpace, Output = output }));
            var left = pixels[8 * 64];
            var mid = pixels[8 * 64 + 32];
            var right = pixels[8 * 64 + 63];
            Assert.IsGreaterThanOrEqualTo(252, left.R, $"{format} {blendSpace}");
            Assert.IsGreaterThanOrEqualTo(252, right.G, $"{format} {blendSpace}");
            Assert.IsLessThanOrEqualTo(2, mid.B, $"{format} {blendSpace}");
        }
    }

    [TestMethod]
    public void PartialAreaAndOverlay_WorkWithOutputPass()
    {
        using var target = new GpuTarget(32, 32, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb };

        // Draw full frame in Display P3 green, then update only [8..24, 8..24] to Display P3 red via Area.
        var full = new PictureRecorder();
        full.FillRect(new(0, 0, 32, 32), Color.FromDisplayP3(0, 1, 0));
        var updated = new PictureRecorder();
        updated.FillRect(new(0, 0, 32, 32), Color.FromDisplayP3(0, 1, 0));
        updated.FillRect(new(8, 8, 24, 24), Color.FromDisplayP3(1, 0, 0));

        target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, full, new RenderOptions { Background = Colors.Black, Output = output }));
        var pixels = target.DrawOver<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, updated, new RenderOptions
        {
            Background = Colors.Black,
            Area = new Rect32(8, 8, 24, 24),
            Output = output,
        }));

        // Outside Area stays P3 green (0, 255, 0); inside Area becomes P3 red (255, 0, 0).
        Assert.AreEqual(new ColorRgba8(0, 255, 0, 255), pixels[2 * 32 + 2]);
        Assert.AreEqual(new ColorRgba8(255, 0, 0, 255), pixels[16 * 32 + 16]);

        // Transparent overlay (Background == null) over existing scRGB pixels.
        using var hdrTarget = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float);
        var hdrOutput = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 240, Headroom = 4.0 };
        var basePic = new PictureRecorder();
        basePic.FillRect(new(0, 0, 16, 16), Colors.White);
        var overlay = new PictureRecorder();
        overlay.FillRect(new(4, 4, 12, 12), Color.FromLinear(2, 0, 0, 0.5));

        hdrTarget.Draw<(Half R, Half G, Half B, Half A)>(commands => renderer.Render(commands, hdrTarget.Framebuffer, basePic, new RenderOptions { Background = Colors.Black, Output = hdrOutput }));
        var hdrPixels = hdrTarget.DrawOver<(Half R, Half G, Half B, Half A)>(commands => renderer.Render(commands, hdrTarget.Framebuffer, overlay, new RenderOptions { Output = hdrOutput }));
        // Base white = 240 / 80 = 3.0; overlay red = (2 * 0.5) * 3.0 + 3.0 * 0.5 = 4.5; green = 3.0 * 0.5 = 1.5.
        Assert.AreEqual(3.0f, (float)hdrPixels[0].R, 0.01f);
        Assert.AreEqual(4.5f, (float)hdrPixels[8 * 16 + 8].R, 0.02f);
        Assert.AreEqual(1.5f, (float)hdrPixels[8 * 16 + 8].G, 0.02f);
    }

    [TestMethod]
    public void InvalidVulkanCombinations_Throw()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 8), Colors.White);

        using var srgbTarget = new GpuTarget(8, 8, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        foreach (var curve in new[] { OutputCurve.Linear, OutputCurve.ScRgb, OutputCurve.Pq, OutputCurve.Hlg })
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(srgbTarget.Commands, srgbTarget.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Curve = curve } }));
        }

        using var unorm8 = new GpuTarget(8, 8, format: PixelFormat.R8_G8_B8_A8_UNorm);
        foreach (var curve in new[] { OutputCurve.Linear, OutputCurve.ScRgb, OutputCurve.Pq, OutputCurve.Hlg })
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(unorm8.Commands, unorm8.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Curve = curve } }));
        }

        using var unorm10 = new GpuTarget(8, 8, format: PixelFormat.R10_G10_B10_A2_UNorm);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(unorm10.Commands, unorm10.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(unorm10.Commands, unorm10.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.ScRgb } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(unorm10.Commands, unorm10.Framebuffer, recorder, new RenderOptions { Output = new() { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq } }));

        using var f16 = new GpuTarget(8, 8, format: PixelFormat.R16_G16_B16_A16_Float);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(f16.Commands, f16.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.ScRgb } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(f16.Commands, f16.Framebuffer, recorder, new RenderOptions { Output = new() { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg } }));

        using var f11 = new GpuTarget(8, 8, format: PixelFormat.R11_G11_B10_Float);
        foreach (var curve in new[] { OutputCurve.Srgb, OutputCurve.ScRgb, OutputCurve.Pq, OutputCurve.Hlg })
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(f11.Commands, f11.Framebuffer, recorder, new RenderOptions { Background = Colors.Black, Output = new() { Curve = curve } }));
        }

        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(srgbTarget.Commands, srgbTarget.Framebuffer, recorder, new RenderOptions { ContinuesTarget = true, Output = new() { Primaries = ColorPrimaries.DisplayP3 } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.RenderToBitmap(recorder, 8, 8, new RenderOptions { Output = new() { Primaries = ColorPrimaries.DisplayP3 } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.RenderToBitmap(recorder, 8, 8, new RenderOptions { Output = new() { Curve = OutputCurve.Pq } }));
    }

    [TestMethod]
    public void SteadyFramesWithChangingHeadroom_AllocateNothingOnGpu()
    {
        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device) { HasExactPipelines = true };
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 64, 64), Color.FromLinear(3, 1.5, 0.5));
        var picture = recorder.Finish();
        var headroom = 2.0;

        void DrawFrame()
        {
            headroom = headroom > 4 ? 1.5 : headroom + 0.25;
            target.Commands.Begin();
            renderer.Render(target.Commands, target.Framebuffer, picture, new RenderOptions
            {
                Background = Colors.Black,
                Output = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = headroom },
            });
            target.Commands.End();
            GpuTarget.Device.Submit(target.Commands).Wait();
        }

        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrame, DrawFrame));
        GpuDevice.CheckMessages();
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    public void TransparentDisplayP3_MultipliesAfterEncoding(BlendSpace blendSpace)
    {
        // With UNorm the shader writes the encoded products. The same bytes go to a transparent BGRA window on the CPU.
        const PixelFormat format = PixelFormat.B8_G8_R8_A8_UNorm;
        var options = new RenderOptions
        {
            Background = default(Color),
            BlendSpace = blendSpace,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3 },
        };
        (double R, double G, double B)[] colors = [(0.92, 0.24, 0.45), (0.18, 0.83, 0.32)];
        var recorder = new PictureRecorder();
        for (var i = 0; i < colors.Length; i++)
        {
            var (r, g, b) = colors[i];
            recorder.FillRect(new(i, 0, i + 1, 1), Color.FromDisplayP3(r, g, b, 0.5));
        }
        var target = new WritableBitmap(new(colors.Length, 1), BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded);
        new BitmapRenderer().Render(target, recorder, options);
        var cpu = target.ToBitmap();
        using var gpu = new GpuTarget(colors.Length, 1, format: format);
        using var rented = RendererPool.Rent(out var renderer);
        var pixels = ReadRaw(gpu, format, commands => renderer.Render(commands, gpu.Framebuffer, recorder, options));
        for (var i = 0; i < colors.Length; i++)
        {
            var (r, g, b) = colors[i];
            foreach (var pixel in new[] { OutputColorReference.ReadRaw(cpu, i, 0), pixels[i] })
            {
                Assert.AreEqual(r * 0.5, pixel.R, 1.0 / 255);
                Assert.AreEqual(g * 0.5, pixel.G, 1.0 / 255);
                Assert.AreEqual(b * 0.5, pixel.B, 1.0 / 255);
                Assert.AreEqual(0.5, pixel.A, 1.0 / 255);
            }
        }
    }

    [TestMethod]
    public void TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 8), Color.FromLinear(2, 2, 2, 0.5));
        var options = new RenderOptions
        {
            Background = default(Color),
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        };

        var cpuTarget = new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        new BitmapRenderer().Render(cpuTarget, recorder, options);
        var cpuRow = cpuTarget.ToBitmap().GetRow(4);

        using var gpuTarget = new GpuTarget(8, 8, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var gpuPixels = gpuTarget.Draw<ColorRgba8>(commands => renderer.Render(commands, gpuTarget.Framebuffer, recorder, options));

        // Linear premultiplied (2 * 0.5 = 1.0) encodes to 255 in both CPU and GPU hardware _SRgb.
        Assert.AreEqual(255, cpuRow[16]);
        Assert.AreEqual(255, gpuPixels[4 * 8 + 4].R);
        Assert.AreEqual(cpuRow[19], gpuPixels[4 * 8 + 4].A);
    }

    [TestMethod]
    public void DefaultSrgbImageWithRarePaint_DoesNotClipFaintPremultipliedRgb()
    {
        // Premultiplied sRGB pixel (17, 0, 0, 1) is a valid quantized faint red; rare-paint image path must keep it like common path.
        var pixels = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++)
        {
            pixels[i * 4] = 17;
            pixels[i * 4 + 3] = 1;
        }
        var image = Bitmap.FromArray(pixels, new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedLinear);
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 8), new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Filter = ImageFilter.Nearest });

        using var target = new GpuTarget(8, 8, format: PixelFormat.R8_G8_B8_A8_UNorm_SRgb);
        using var rented = RendererPool.Rent(out var renderer);
        var result = target.Draw<ColorRgba8>(commands => renderer.Render(commands, target.Framebuffer, recorder, new RenderOptions { Background = Colors.Black }));
        Assert.AreEqual(17, result[4 * 8 + 4].R);
    }

    [TestMethod]
    public void MixedInfinitiesAndExtremeWhiteLevel_ProduceNoNaNOnGpu()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 2, 1), Color.FromLinear(double.PositiveInfinity, double.NegativeInfinity, 0));
        recorder.FillRect(new(2, 0, 4, 1), Colors.Black);
        using var rented = RendererPool.Rent(out var renderer);

        (PixelFormat Format, ColorPrimaries Primaries, OutputCurve Curve, double WhiteLevel, double? Headroom)[] cases =
        [
            (PixelFormat.R8_G8_B8_A8_UNorm_SRgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203, null),
            (PixelFormat.R16_G16_B16_A16_Float, ColorPrimaries.Srgb, OutputCurve.ScRgb, double.MaxValue, 4),
            (PixelFormat.R10_G10_B10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Pq, double.MaxValue, 4),
            (PixelFormat.R10_G10_B10_A2_UNorm, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203, 2),
        ];

        foreach (var (format, primaries, curve, whiteLevel, headroom) in cases)
        {
            using var target = new GpuTarget(4, 1, format: format);
            var options = new RenderOptions
            {
                Background = Colors.Black,
                Output = new OutputColor { Primaries = primaries, Curve = curve, WhiteLevel = whiteLevel, Headroom = headroom },
            };
            var px = ReadRaw(target, format, commands => renderer.Render(commands, target.Framebuffer, recorder, options));
            for (var x = 0; x < 4; x++)
            {
                Assert.IsTrue(double.IsFinite(px[x].R) && double.IsFinite(px[x].G) && double.IsFinite(px[x].B), $"{format} {primaries} {curve} x={x}: {px[x]}");
            }
            Assert.AreEqual(0.0, px[2].R, 1e-6, $"{format} {primaries} {curve} black R");
            Assert.AreEqual(0.0, px[2].G, 1e-6, $"{format} {primaries} {curve} black G");
            Assert.AreEqual(0.0, px[2].B, 1e-6, $"{format} {primaries} {curve} black B");
        }
    }

    private static BitmapFormat? TryGetBitmapFormat(PixelFormat format) => format switch
    {
        PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.R8_G8_B8_A8_UNorm => BitmapFormat.Rgba8Srgb,
        PixelFormat.B8_G8_R8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm => BitmapFormat.Bgra8Srgb,
        PixelFormat.R10_G10_B10_A2_UNorm => BitmapFormat.Rgb10Srgb,
        PixelFormat.R16_G16_B16_A16_Float => BitmapFormat.RgbaF16Linear,
        _ => null,
    };

    private static (double R, double G, double B, double A)[] ReadRaw(GpuTarget target, PixelFormat format, Action<CommandBuffer> record)
    {
        switch (format)
        {
            case PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.R8_G8_B8_A8_UNorm_SRgb:
                return [.. target.Draw<ColorRgba8>(record).Select(p => (p.R / 255.0, p.G / 255.0, p.B / 255.0, p.A / 255.0))];
            case PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb:
                return [.. target.Draw<ColorRgba8>(record).Select(p => (p.B / 255.0, p.G / 255.0, p.R / 255.0, p.A / 255.0))];
            case PixelFormat.R10_G10_B10_A2_UNorm:
                return [.. target.Draw<uint>(record).Select(p => ((p & 1023) / 1023.0, ((p >> 10) & 1023) / 1023.0, ((p >> 20) & 1023) / 1023.0, (p >> 30) / 3.0))];
            case PixelFormat.B10_G10_R10_A2_UNorm:
                return [.. target.Draw<uint>(record).Select(p => (((p >> 20) & 1023) / 1023.0, ((p >> 10) & 1023) / 1023.0, (p & 1023) / 1023.0, (p >> 30) / 3.0))];
            case PixelFormat.R16_G16_B16_A16_UNorm:
                return [.. target.Draw<ulong>(record).Select(p => ((p & 65535) / 65535.0, ((p >> 16) & 65535) / 65535.0, ((p >> 32) & 65535) / 65535.0, (p >> 48) / 65535.0))];
            case PixelFormat.R16_G16_B16_A16_Float:
                return [.. target.Draw<(Half R, Half G, Half B, Half A)>(record).Select(p => ((double)p.R, (double)p.G, (double)p.B, (double)p.A))];
            case PixelFormat.R32_G32_B32_A32_Float:
                return [.. target.Draw<Vector4>(record).Select(p => ((double)p.X, (double)p.Y, (double)p.Z, (double)p.W))];
            case PixelFormat.R11_G11_B10_Float:
                return [.. target.Draw<uint>(record).Select(p => ((double)ToSingle(p & 2047, 6), (double)ToSingle((p >> 11) & 2047, 6), (double)ToSingle(p >> 22, 5), 1.0))];
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        static float ToSingle(uint bits, int fraction) => (float)BitConverter.UInt16BitsToHalf((ushort)(bits << (10 - fraction)));
    }

    private static double DecodeMirrored(double value)
    {
        var abs = Math.Abs(value);
        var linear = abs <= 0.04045 ? abs / 12.92 : Math.Pow((abs + 0.055) / 1.055, 2.4);
        return Math.CopySign(linear, value);
    }

    private static void AssertClose((double R, double G, double B, double A) expected, (double R, double G, double B, double A) actual, PixelFormat format, OutputCurve curve, BlendSpace blendSpace, string message)
    {
        if (curve is OutputCurve.Pq or OutputCurve.Hlg)
        {
            // The GPU mixes in 16-bit floats (10-bit mantissa), so a zero channel beside a bright one has up to ~2^-11 of the largest channel
            // (~0.01 cd/m² beside 50 cd/m²). Comparing decoded light avoids mistaking that invisible residual for many PQ/HLG shadow codes.
            // With EncodedSrgb, sRGB Decode (slope ~2.4 near 1) amplifies half-float rounding by 2.4x.
            var max = format switch
            {
                PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => 1023.0,
                PixelFormat.R16_G16_B16_A16_UNorm => 65535.0,
                _ => 2048.0,
            };
            double Decode(double code) => curve == OutputCurve.Pq
                ? OutputColorReference.DecodePq(Math.Clamp(code, 0, 1))
                : OutputColorReference.DecodeHlg(Math.Clamp(code, 0, 1));

            double expR = Decode(expected.R), expG = Decode(expected.G), expB = Decode(expected.B);
            double actR = Decode(actual.R), actG = Decode(actual.G), actB = Decode(actual.B);
            var maxLight = Math.Max(expR, Math.Max(expG, expB));
            var fp16Scale = blendSpace == BlendSpace.EncodedSrgb ? 2.5 : 1.0;
            CheckLight(expected.R, expR, actR, "R");
            CheckLight(expected.G, expG, actG, "G");
            CheckLight(expected.B, expB, actB, "B");
            Assert.AreEqual(expected.A, actual.A, 1.5 / Math.Min(max, 1023.0), $"{message} A");
            return;

            void CheckLight(double expCode, double expLight, double actLight, string ch)
            {
                var stepCode = 1.5 / max;
                var lightStep = Math.Max(
                    Math.Abs(Decode(Math.Min(expCode + stepCode, 1.0)) - expLight),
                    Math.Abs(expLight - Decode(Math.Max(expCode - stepCode, 0.0))));
                var tol = Math.Max(lightStep, Math.ScaleB(maxLight, -10) * fp16Scale);
                Assert.IsLessThanOrEqualTo(tol + 1e-7, Math.Abs(expLight - actLight),
                    $"{message} {ch} light: actual {actLight:G6} vs expected {expLight:G6} (code {expCode:G5}), tol {tol:G6}");
            }
        }

        if (format is PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R32_G32_B32_A32_Float or PixelFormat.R11_G11_B10_Float)
        {
            // R16F working target has a 10-bit mantissa (~5e-4); sRGB's 12.92 linear slope near 0 amplifies matrix residuals up to ~1e-3.
            var extra = format == PixelFormat.R11_G11_B10_Float ? 0.02 : format == PixelFormat.R16_G16_B16_A16_Float ? 1.5e-3 : 4e-4;
            CheckFloat(expected.R, actual.R, "R", extra);
            CheckFloat(expected.G, actual.G, "G", extra);
            CheckFloat(expected.B, actual.B, "B", extra);
            CheckFloat(expected.A, actual.A, "A", extra);
            return;
        }
        var maxCode = format switch
        {
            PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm => 1023.0,
            PixelFormat.R16_G16_B16_A16_UNorm => 65535.0,
            _ => 255.0,
        };
        // Half-float working target + shader arithmetic can differ by up to ~1.5 LSB (for 16-bit UNorm, half-float mantissa is ~1/2048).
        var tolCode = format == PixelFormat.R16_G16_B16_A16_UNorm ? 2e-3 : 1.5 / maxCode;
        Assert.AreEqual(expected.R, actual.R, tolCode, $"{message} R");
        Assert.AreEqual(expected.G, actual.G, tolCode, $"{message} G");
        Assert.AreEqual(expected.B, actual.B, tolCode, $"{message} B");
        Assert.AreEqual(expected.A, actual.A, tolCode, $"{message} A");

        void CheckFloat(double exp, double act, string ch, double absTol)
        {
            var clamped = format == PixelFormat.R16_G16_B16_A16_Float ? Math.Clamp(exp, -65504, 65504) : exp;
            var step = Math.Max(Math.ScaleB(1, Math.ILogB(Math.Max(Math.Abs(clamped), 1e-10)) - (format == PixelFormat.R11_G11_B10_Float ? 5 : 10)), Math.ScaleB(1, -24));
            Assert.IsLessThanOrEqualTo(step * 4 + absTol, Math.Abs(clamped - act), $"{message} {ch}: actual {act} vs expected {clamped}");
        }
    }
}
