// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests Display P3 and 16-bit float <see cref="DrawingSurface"/> and <see cref="BlendSpace.EncodedDisplayP3"/> in both renderers.</summary>
[TestClass]
public sealed class DisplayP3AndFloatSurfaceTests
{
    private const BitmapFormat RgbaSrgb = BitmapFormat.Rgba8Srgb;
    private const BitmapFormat BgraSrgb = BitmapFormat.Bgra8Srgb;
    private const BitmapFormat RgbaP3 = BitmapFormat.Rgba8DisplayP3;
    private const BitmapFormat RgbaF16 = BitmapFormat.RgbaF16Linear;
    private const BitmapAlpha Straight = BitmapAlpha.Straight;
    private const BitmapAlpha Opaque = BitmapAlpha.Opaque;
    private const BitmapAlpha Product = BitmapAlpha.PremultipliedEncoded;
    private const BitmapAlpha LinearPremul = BitmapAlpha.PremultipliedLinear;

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void DisplayP3Red_AndTransparentWideGamutGradient_MatchReferenceAndReadBackAsP3AndSrgb(bool gpu, bool isFloat16)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var options = new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = isFloat16 };
        const int width = 32;
        var area = new Rect32(0, 0, width, 4);
        using var surface = Create(renderer, area.Size, options);

        // Row 0: pure Display P3 red (outside sRGB: linear sRGB ≈ 1.2249, -0.0421, -0.0196).
        // Rows 1..3: transparent Display P3 red -> transparent Display P3 green in DisplayP3, Linear, and Oklab.
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var from = Color.FromDisplayP3(1, 0, 0, 0.75);
        var to = Color.FromDisplayP3(0, 1, 0, 0.25);
        ColorSpace[] spaces = [ColorSpace.DisplayP3, ColorSpace.Linear, ColorSpace.Oklab];

        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, width, 1), p3Red);
        for (var row = 0; row < spaces.Length; row++)
        {
            recorder.FillRect(new(0, row + 1, width, row + 2),
                new LinearGradient(new(0, 0), new(width, 0), from, to) { Interpolation = spaces[row] });
        }
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));

        // 1. Read back as Display P3 bytes, sRGB bytes, BGRA sRGB bytes, and linear half floats.
        var p3Straight = ReadBytes(surface, area, RgbaP3, Straight);
        var p3Product = ReadBytes(surface, area, RgbaP3, Product);
        var srgbStraight = ReadBytes(surface, area, RgbaSrgb, Straight);
        var bgraStraight = ReadBytes(surface, area, BgraSrgb, Straight);
        var f16Straight = ReadHalves(surface, area, Straight);
        var f16Linear = ReadHalves(surface, area, LinearPremul);

        // Row 0: pure Display P3 red stays (255, 0, 0, 255) in P3, clips to (255, 0, 0, 255) in sRGB,
        // and keeps its wide linear sRGB values (1.2249, -0.0421, -0.0196) in RgbaF16Linear.
        Assert.AreEqual(255, p3Straight[0]);
        Assert.AreEqual(0, p3Straight[1]);
        Assert.AreEqual(0, p3Straight[2]);
        Assert.AreEqual(255, p3Straight[3]);
        Assert.AreEqual(255, srgbStraight[0]);
        Assert.AreEqual(0, srgbStraight[1]);
        Assert.AreEqual(0, srgbStraight[2]);
        Assert.AreEqual(255, bgraStraight[2]);
        Assert.AreEqual(0, bgraStraight[0]);
        Assert.AreEqual(1.2249, (double)f16Straight[0], 0.005);
        Assert.AreEqual(-0.0421, (double)f16Straight[1], 0.005);
        Assert.AreEqual(-0.0196, (double)f16Straight[2], 0.005);
        Assert.AreEqual(1.0, (double)f16Straight[3], 1e-4);

        // Contrast with an 8-bit sRGB canvas: pure Display P3 red is clipped to sRGB red (P3 ≈ 234, 51, 35).
        using var srgbCanvas = Create(renderer, new(1, 1), new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb });
        var single = new PictureRecorder();
        single.FillRect(new(0, 0, 1, 1), p3Red);
        Assert.AreEqual(default(RenderResult), srgbCanvas.Render(single));
        var clippedP3 = ReadBytes(srgbCanvas, new(0, 0, 1, 1), RgbaP3, Straight);
        Assert.AreEqual(234, clippedP3[0], 1);
        Assert.AreEqual(51, clippedP3[1], 1);
        Assert.AreEqual(35, clippedP3[2], 1);

        // Rows 1..3: compare every pixel against the exact double reference in Display P3, sRGB, and linear F16.
        for (var row = 0; row < spaces.Length; row++)
        {
            var gradient = new LinearGradient(new(0, 0), new(width, 0), from, to) { Interpolation = spaces[row] };
            for (var x = 0; x < width; x++)
            {
                var t = (x + 0.5) / width;
                var straightLinear = GradientReference.GetColorAt(gradient, t);
                double lr = straightLinear.X, lg = straightLinear.Y, lb = straightLinear.Z, alpha = straightLinear.W;
                var (pr, pg, pb) = OutputColorReference.ApplyMatrix(OutputColorReference.SrgbToDisplayP3, lr, lg, lb);
                double epr = OutputColorReference.EncodeMirrored(pr);
                double epg = OutputColorReference.EncodeMirrored(pg);
                double epb = OutputColorReference.EncodeMirrored(pb);
                if (!isFloat16)
                {
                    (epr, epg, epb) = (Math.Clamp(epr, 0, 1), Math.Clamp(epg, 0, 1), Math.Clamp(epb, 0, 1));
                }

                // Readback through 8-bit P3, 8-bit sRGB, and F16 linear.
                // Unpremultiplying an 8-bit surface amplifies 1 LSB of storage by 255 / alphaByte.
                var straightTol = isFloat16 ? 2.5 : Math.Ceiling(255.0 / Math.Max(1.0, Math.Round(alpha * 255))) + 1.5;
                var idx = ((row + 1) * width + x) * 4;
                Assert.AreEqual(Math.Clamp(epr, 0, 1) * 255, p3Straight[idx], straightTol, $"P3 straight R ({spaces[row]}, x={x})");
                Assert.AreEqual(Math.Clamp(epg, 0, 1) * 255, p3Straight[idx + 1], straightTol, $"P3 straight G ({spaces[row]}, x={x})");
                Assert.AreEqual(Math.Clamp(epb, 0, 1) * 255, p3Straight[idx + 2], straightTol, $"P3 straight B ({spaces[row]}, x={x})");
                Assert.AreEqual(alpha * 255, p3Straight[idx + 3], 1.5, $"P3 straight A ({spaces[row]}, x={x})");

                Assert.AreEqual(Math.Clamp(epr, 0, 1) * alpha * 255, p3Product[idx], 2.0, $"P3 product R ({spaces[row]}, x={x})");
                Assert.AreEqual(Math.Clamp(epg, 0, 1) * alpha * 255, p3Product[idx + 1], 2.0, $"P3 product G ({spaces[row]}, x={x})");
                Assert.AreEqual(Math.Clamp(epb, 0, 1) * alpha * 255, p3Product[idx + 2], 2.0, $"P3 product B ({spaces[row]}, x={x})");

                // Convert back from clamped/unclamped P3 to linear sRGB for sRGB and F16 readback checks.
                var (sr, sg, sb) = OutputColorReference.ApplyMatrix(
                    OutputColorReference.DisplayP3ToSrgb,
                    OutputColorReference.DecodeMirrored(epr),
                    OutputColorReference.DecodeMirrored(epg),
                    OutputColorReference.DecodeMirrored(epb));
                Assert.AreEqual(OutputColorReference.EncodeSrgb(sr) * 255, srgbStraight[idx], straightTol + 1.5, $"sRGB R ({spaces[row]}, x={x})");
                Assert.AreEqual(OutputColorReference.EncodeSrgb(sg) * 255, srgbStraight[idx + 1], straightTol + 1.5, $"sRGB G ({spaces[row]}, x={x})");
                Assert.AreEqual(OutputColorReference.EncodeSrgb(sb) * 255, srgbStraight[idx + 2], straightTol + 1.5, $"sRGB B ({spaces[row]}, x={x})");
                Assert.AreEqual(srgbStraight[idx + 2], bgraStraight[idx], $"BGRA B ({spaces[row]}, x={x})");
                Assert.AreEqual(srgbStraight[idx], bgraStraight[idx + 2], $"BGRA R ({spaces[row]}, x={x})");

                // F16 linear premultiplied readback (8-bit surface quantizes P3 to /255 before decoding).
                var tol = isFloat16 ? 0.008 : 0.025;
                Assert.AreEqual(sr * alpha, (double)f16Linear[idx], tol, $"F16 premul R ({spaces[row]}, x={x})");
                Assert.AreEqual(sg * alpha, (double)f16Linear[idx + 1], tol, $"F16 premul G ({spaces[row]}, x={x})");
                Assert.AreEqual(sb * alpha, (double)f16Linear[idx + 2], tol, $"F16 premul B ({spaces[row]}, x={x})");
                Assert.AreEqual(alpha, (double)f16Linear[idx + 3], isFloat16 ? 0.002 : 0.006, $"F16 premul A ({spaces[row]}, x={x})");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisplayP3Canvas_AllSevenColorPaths_PreserveOutOfSrgbColors(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var p3Green = Color.FromDisplayP3(0, 1, 0);
        var p3Image = new Bitmap(new Size32(16, 16), RgbaP3, Opaque, Repeat([255, 0, 0, 255], 16 * 16));
        var whiteMask = new Bitmap(new Size32(16, 16), RgbaSrgb, Opaque, Repeat([255, 255, 255, 255], 16 * 16));

        // 1. Solid color, 2. Gradient, 3. Display P3 image, 4. TintColor, 5. Shadow, 6. Filter Flood (Space=null and Space=EncodedDisplayP3).
        var area = new Rect32(0, 0, 112, 16);
        using var surface = Create(renderer, area.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3 });
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 16, 16), p3Red);
        recorder.FillRect(new(16, 0, 32, 16), new LinearGradient(new(16, 0), new(32, 0), p3Red, p3Green) { Interpolation = ColorSpace.DisplayP3 });
        recorder.DrawImage(p3Image, new RectF64(32, 0, 48, 16));
        recorder.DrawImage(whiteMask, new RectF64(48, 0, 64, 16), new ImageOptions { TintColor = p3Red });
        recorder.DrawShadow(new RoundedRectF64(new RectF64(64, 0, 80, 16), 0), new Shadow { Color = p3Red, Blur = 0 });
        using (recorder.Clip(new RectF64(80, 0, 96, 16)))
        using (recorder.Layer(new LayerOptions { Filter = new FloodFilter(p3Red) }))
        {
            recorder.FillRect(new(80, 0, 96, 16), Colors.Black);
        }
        using (recorder.Clip(new RectF64(96, 0, 112, 16)))
        using (recorder.Layer(new LayerOptions { Filter = new FloodFilter(p3Red) { Space = BlendSpace.EncodedDisplayP3 } }))
        {
            recorder.FillRect(new(96, 0, 112, 16), Colors.Black);
        }
        Assert.AreEqual(default(RenderResult), surface.Render(recorder));

        var pixels = ReadBytes(surface, area, RgbaP3, Straight);
        int[] sampleX = [8, 16, 40, 56, 72, 88, 104];
        string[] names = ["solid", "gradient-start", "p3-image", "tint", "shadow", "flood-default", "flood-p3"];
        for (var i = 0; i < sampleX.Length; i++)
        {
            var idx = (8 * area.Width + sampleX[i]) * 4;
            if (i == 1)
            {
                // Gradient pixel center at x=16 is t = 0.5/16 = 0.03125 -> (1 - t)*255 = 247.03, t*255 = 7.97.
                Assert.AreEqual(247, pixels[idx], 1, "gradient-start R");
                Assert.AreEqual(8, pixels[idx + 1], 1, "gradient-start G");
                Assert.AreEqual(0, pixels[idx + 2], "gradient-start B");
            }
            else
            {
                // Pure Display P3 red without a filter must land on exact (255, 0, 0, 255).
                Assert.AreEqual(255, pixels[idx], $"{names[i]} R");
                Assert.AreEqual(0, pixels[idx + 1], $"{names[i]} G");
                Assert.AreEqual(0, pixels[idx + 2], $"{names[i]} B");
            }
            Assert.AreEqual(255, pixels[idx + 3], $"{names[i]} A");
        }
        // Gradient end at x=31 (t = 15.5/16) -> R = 7.97, G = 247.03, B = 0.
        var endIdx = (8 * area.Width + 31) * 4;
        Assert.AreEqual(8, pixels[endIdx], 1, "gradient-end R");
        Assert.AreEqual(247, pixels[endIdx + 1], 1, "gradient-end G");
        Assert.AreEqual(0, pixels[endIdx + 2], "gradient-end B");

        // 7. Clear / Background color in RenderOptions.
        var empty = Picture.Empty;
        if (renderer is null)
        {
            var bmp = new WritableBitmap(new(4, 4), RgbaP3, Opaque);
            Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(bmp, empty, new RenderOptions { BlendSpace = BlendSpace.EncodedDisplayP3, Background = p3Red }));
            var raw = bmp.ToBitmap().Pixels;
            CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, raw[..4].ToArray());
        }
        else
        {
            using var target = new GpuTarget(4, 4, format: PixelFormat.R8_G8_B8_A8_UNorm);
            var opts = new RenderOptions
            {
                BlendSpace = BlendSpace.EncodedDisplayP3,
                Background = p3Red,
                Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
            };
            var raw = target.Draw<ColorRgba8>(cmd => Assert.AreEqual(default(RenderResult), renderer.Render(cmd, target.Framebuffer, empty, opts)));
            Assert.AreEqual(new ColorRgba8(255, 0, 0, 255), raw[0]);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DisplayP3Canvas_ViewAndSnapshot_CopyEveryEncodedProductBitForBit_AndConvertWithSrgb(bool gpu)
    {
        // All 32,896 (p, a) byte pairs preserved bit-for-bit between two 8-bit Display P3 canvases.
        var area = new Rect32(0, 0, 257, 128);
        var bytes = new byte[area.Width * area.Height * 4];
        var pos = 0;
        for (var a = 0; a <= 255; a++)
        {
            for (var p = 0; p <= a; p++)
            {
                bytes[pos++] = (byte)p;
                bytes[pos++] = (byte)(a - p);
                bytes[pos++] = (byte)a;
                bytes[pos++] = (byte)a;
            }
        }

        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var p3Opts = new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3 };
        using var source = Create(renderer, area.Size, p3Opts);
        source.Write(area, bytes, RgbaP3, Product);
        using var snapshot = source.Snapshot();
        var recorder = new PictureRecorder();
        foreach (var image in new ImageSource[] { source.View, snapshot })
        {
            if (image == snapshot)
            {
                recorder.ClearRect(area);
                Assert.AreEqual(default(RenderResult), source.Render(recorder.Finish()));
            }
            foreach (var mode in new[] { BlendMode.SourceOver, BlendMode.Source })
            {
                using var target = Create(renderer, area.Size, p3Opts);
                if (mode == BlendMode.SourceOver)
                {
                    recorder.DrawImage(image, area);
                }
                else
                {
                    recorder.FillRect(area, Colors.Teal);
                    using var layer = recorder.Layer(new LayerOptions { BlendMode = mode });
                    var left = new RectF64(0, 0, 128, area.Height);
                    var right = new RectF64(128, 0, area.Width, area.Height);
                    recorder.DrawImage(image, left, new ImageOptions { Source = left });
                    recorder.DrawImage(image, right, new ImageOptions { Source = right });
                }
                Assert.AreEqual(default(RenderResult), target.Render(recorder.Finish()));
                CollectionAssert.AreEqual(bytes, ReadBytes(target, area, RgbaP3, Product), $"{image.GetType().Name}, {mode}");
            }
        }

        // Cross-canvas copy: sRGB -> P3 and P3 -> sRGB must convert primaries (not copy bytes verbatim).
        var small = new Rect32(0, 0, 2, 1);
        using var srgb = Create(renderer, small.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb });
        using var p3 = Create(renderer, small.Size, p3Opts);
        srgb.Write(small, [255, 0, 0, 255, 0, 255, 0, 255], RgbaSrgb, Straight);
        recorder.DrawImage(srgb.View, small);
        Assert.AreEqual(default(RenderResult), p3.Render(recorder.Finish()));
        var inP3 = ReadBytes(p3, small, RgbaP3, Straight);
        // sRGB pure red -> P3 ≈ (234, 51, 35); sRGB pure green -> P3 ≈ (117, 251, 76).
        Assert.AreEqual(234, inP3[0], 1);
        Assert.AreEqual(51, inP3[1], 1);
        Assert.AreEqual(35, inP3[2], 1);
        Assert.AreEqual(117, inP3[4], 1);
        Assert.AreEqual(251, inP3[5], 1);
        Assert.AreEqual(76, inP3[6], 1);

        // Draw back from P3 to a fresh sRGB canvas: 8-bit P3 (117, 251, 76) rounds 116.82 -> 117, giving sRGB R ≈ 3 via 12.92 slope.
        using var srgbBack = Create(renderer, small.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb });
        recorder.DrawImage(p3.View, small);
        Assert.AreEqual(default(RenderResult), srgbBack.Render(recorder.Finish()));
        var back = ReadBytes(srgbBack, small, RgbaSrgb, Straight);
        Assert.AreEqual(255, back[0], 1);
        Assert.AreEqual(0, back[1], 1);
        Assert.AreEqual(0, back[2], 1);
        Assert.AreEqual(3, back[4], 1);
        Assert.AreEqual(255, back[5], 1);
        Assert.AreEqual(0, back[6], 1);
    }

    [TestMethod]
    public void CpuCanvas_OnlySaysWhichColorsItHas()
    {
        // Bytes with the primaries of sRGB are never cut to them again, which takes a seventh of the time of an encoded canvas.
        var renderer = new BitmapRenderer();
        foreach (var blendSpace in Enum.GetValues<BlendSpace>())
        {
            foreach (var isFloat16 in (bool[])[false, true])
            {
                using var surface = renderer.CreateSurface(new(4, 4), new() { BlendSpace = blendSpace, IsFloat16 = isFloat16 });
                using var snapshot = surface.Snapshot();
                var colors = (blendSpace == BlendSpace.EncodedDisplayP3 ? ImageColors.DisplayP3 : ImageColors.Srgb) | (isFloat16 ? ImageColors.Extended : ImageColors.Srgb);
                Assert.AreEqual(colors, snapshot.Colors, $"{blendSpace}, {isFloat16}");
            }
        }
    }

    [TestMethod]
    [DataRow(false, BlendSpace.Linear)]
    [DataRow(true, BlendSpace.Linear)]
    [DataRow(false, BlendSpace.EncodedSrgb)]
    [DataRow(true, BlendSpace.EncodedSrgb)]
    [DataRow(false, BlendSpace.EncodedDisplayP3)]
    [DataRow(true, BlendSpace.EncodedDisplayP3)]
    public void Float16Surface_All28BlendModes_AreFiniteAndOpaqueKeepsExactAlphaOne(bool gpu, BlendSpace blendSpace)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        float[] channels = [-0.5f, 0f, 1f, 1.5f, 4f];
        float[] alphas = [0f, 0.5f, 1f];
        var modes = Enum.GetValues<BlendMode>();
        // Pack all (dstChannel, srcChannel, alpha) combos along X and one row per BlendMode along Y.
        var comboCount = channels.Length * channels.Length * alphas.Length; // 75
        var size = new Size32(comboCount, modes.Length);
        var all = new Rect32(Point32.Zero, size);

        foreach (var isOpaque in new[] { false, true })
        {
            using var surface = Create(renderer, size, new SurfaceOptions { BlendSpace = blendSpace, IsFloat16 = true, IsOpaque = isOpaque });
            // First recording: draw destination colors across every column (all rows).
            var dstRec = new PictureRecorder();
            var col = 0;
            foreach (var dstC in channels)
            {
                foreach (var srcC in channels)
                {
                    foreach (var a in alphas)
                    {
                        var dstAlpha = isOpaque ? 1f : a;
                        var dstColor = Color.FromLinear(dstC, dstC * 0.5f, 1f - dstC, dstAlpha);
                        dstRec.FillRect(new(col, 0, col + 1, modes.Length), dstColor);
                        col++;
                    }
                }
            }
            Assert.AreEqual(default(RenderResult), surface.Render(dstRec));

            // Second recording: blend each of the 28 modes on its own row with out-of-range source values.
            var srcRec = new PictureRecorder();
            for (var m = 0; m < modes.Length; m++)
            {
                var mode = modes[m];
                using (srcRec.Clip(new RectF64(0, m, comboCount, m + 1)))
                using (srcRec.Layer(new LayerOptions { BlendMode = mode }))
                {
                    col = 0;
                    foreach (var dstC in channels)
                    {
                        foreach (var srcC in channels)
                        {
                            foreach (var a in alphas)
                            {
                                var srcColor = Color.FromLinear(srcC, 1f - srcC, srcC * 0.25f, a);
                                srcRec.FillRect(new(col, m, col + 1, m + 1), srcColor);
                                col++;
                            }
                        }
                    }
                }
            }
            Assert.AreEqual(default(RenderResult), surface.Render(srcRec));

            // Check raw stored half floats directly so nothing masks NaN, Inf, or non-1 alpha.
            var stored = ReadStoredHalves(surface);
            for (var m = 0; m < modes.Length; m++)
            {
                for (var x = 0; x < comboCount; x++)
                {
                    var idx = (m * comboCount + x) * 4;
                    Half r = stored[idx], g = stored[idx + 1], b = stored[idx + 2], a = stored[idx + 3];
                    Assert.IsTrue(Half.IsFinite(r) && Half.IsFinite(g) && Half.IsFinite(b) && Half.IsFinite(a),
                        $"Non-finite stored half at {blendSpace} opaque={isOpaque} mode={modes[m]} col={x}: ({r}, {g}, {b}, {a})");
                    if (isOpaque)
                    {
                        Assert.AreEqual((Half)1.0f, a, $"Opaque alpha drifted at {blendSpace} mode={modes[m]} col={x}: {a}");
                    }
                }
            }

            // Also verify linear F16 readback is finite everywhere and opaque alpha == 1.
            var read = ReadHalves(surface, all, LinearPremul);
            for (var i = 0; i < read.Length; i += 4)
            {
                Assert.IsTrue(Half.IsFinite(read[i]) && Half.IsFinite(read[i + 1]) && Half.IsFinite(read[i + 2]) && Half.IsFinite(read[i + 3]),
                    $"Non-finite readback at {blendSpace} opaque={isOpaque} pixel {i / 4}");
                if (isOpaque)
                {
                    Assert.AreEqual((Half)1.0f, read[i + 3], $"Opaque readback alpha at {blendSpace} pixel {i / 4}");
                }
            }
        }
    }

    [TestMethod]
    public void Float16Surface_AdditiveLightTinyAlphaAndHdr_MatchCpuAndGpuAcrossAllSpaces()
    {
        // Light without alpha exists only as stored PremultipliedLinear products.
        // Linear keeps alpha-0 additive light; encoded surfaces make alpha-0 transparent black because a product cannot be encoded without alpha.
        var area = new Rect32(0, 0, 4, 1);
        var scaledArea = new Rect32(0, 0, 8, 2);
        Half[] input =
        [
            (Half)0.5f, (Half)0.25f, (Half)0.125f, (Half)0f,
            (Half)0.5f, (Half)0.25f, (Half)0.125f, (Half)(1f / 1024f),
            (Half)3.0f, (Half)1.5f, (Half)(-0.5f), (Half)0.5f,
            (Half)1.0f, (Half)1.0f, (Half)1.0f, (Half)1.0f,
        ];
        var inputBytes = MemoryMarshal.AsBytes(input.AsSpan()).ToArray();
        var gray = Color.FromLinear(0.25f, 0.25f, 0.25f, 1f);

        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device);
        var cpuRenderer = new BitmapRenderer();

        foreach (var space in Enum.GetValues<BlendSpace>())
        {
            var isEncoded = space != BlendSpace.Linear;
            var opts = new SurfaceOptions { BlendSpace = space, IsFloat16 = true };
            using var cpuSurf = cpuRenderer.CreateSurface(area.Size, opts);
            using var gpuSurf = gpuRenderer.CreateSurface(area.Size, opts);
            cpuSurf.Write(area, inputBytes, RgbaF16, LinearPremul);
            gpuSurf.Write(area, inputBytes, RgbaF16, LinearPremul);

            // (a) PremultipliedLinear readback: CPU == GPU, Linear keeps alpha-0 additive light, encoded spaces zero it.
            var cpuRead = ReadHalves(cpuSurf, area, LinearPremul);
            var gpuRead = ReadHalves(gpuSurf, area, LinearPremul);
            AssertHalvesClose(cpuRead, gpuRead, 0.005, $"Readback CPU vs GPU ({space})");

            if (!isEncoded)
            {
                Assert.AreEqual(0.5, (double)cpuRead[0], 1e-4, "Linear additive R");
                Assert.AreEqual(0.25, (double)cpuRead[1], 1e-4, "Linear additive G");
                Assert.AreEqual(0.125, (double)cpuRead[2], 1e-4, "Linear additive B");
                Assert.AreEqual(0.0, (double)cpuRead[3], 1e-4, "Linear additive A");
            }
            else
            {
                for (var c = 0; c < 4; c++)
                {
                    Assert.AreEqual((Half)0f, cpuRead[c], $"{space} alpha-0 ch {c} must be transparent black");
                    Assert.AreEqual((Half)0f, gpuRead[c], $"{space} GPU alpha-0 ch {c} must be transparent black");
                }
            }

            // Pixels 1 (alpha 1/1024), 2 (HDR + negative), 3 (white) survive in all three spaces.
            // At alpha 1/1024, encoded Half stores ~0.014 (step 2^-17), and Decode slope ~2.4 near 14 amplifies by ~0.01.
            var tinyTol = isEncoded ? 0.02 : 1e-3;
            Assert.AreEqual(0.5, (double)cpuRead[4], tinyTol, $"{space} tiny-alpha R");
            Assert.AreEqual(0.25, (double)cpuRead[5], tinyTol, $"{space} tiny-alpha G");
            Assert.AreEqual(0.125, (double)cpuRead[6], tinyTol, $"{space} tiny-alpha B");
            Assert.AreEqual(1.0 / 1024.0, (double)cpuRead[7], 1e-4, $"{space} tiny-alpha A");
            Assert.AreEqual(3.0, (double)cpuRead[8], 0.02, $"{space} HDR R");
            Assert.AreEqual(1.5, (double)cpuRead[9], 0.02, $"{space} HDR G");
            Assert.AreEqual(-0.5, (double)cpuRead[10], 0.02, $"{space} HDR B");
            Assert.AreEqual(0.5, (double)cpuRead[11], 1e-3, $"{space} HDR A");
            Assert.AreEqual(1.0, (double)cpuRead[12], 1e-3, $"{space} white R");
            Assert.AreEqual(1.0, (double)cpuRead[15], 1e-3, $"{space} white A");

            // (b) View drawn 1:1 over opaque gray, and scaled by 2 with smooth filter, on a linear float surface.
            var linearOpts = new SurfaceOptions { BlendSpace = BlendSpace.Linear, IsFloat16 = true };
            using var cpu1x = cpuRenderer.CreateSurface(area.Size, linearOpts);
            using var gpu1x = gpuRenderer.CreateSurface(area.Size, linearOpts);
            var draw1xCpu = new PictureRecorder();
            draw1xCpu.FillRect(area, gray);
            draw1xCpu.DrawImage(cpuSurf.View, area);
            var draw1xGpu = new PictureRecorder();
            draw1xGpu.FillRect(area, gray);
            draw1xGpu.DrawImage(gpuSurf.View, area);
            Assert.AreEqual(default(RenderResult), cpu1x.Render(draw1xCpu));
            Assert.AreEqual(default(RenderResult), gpu1x.Render(draw1xGpu));

            var c1x = ReadHalves(cpu1x, area, LinearPremul);
            var g1x = ReadHalves(gpu1x, area, LinearPremul);
            AssertHalvesClose(c1x, g1x, 0.01, $"1:1 over gray CPU vs GPU ({space})");
            // Pixel 0 over gray 0.25: Linear adds (0.5, 0.25, 0.125) -> (0.75, 0.5, 0.375); encoded spaces leave gray 0.25.
            Assert.AreEqual(isEncoded ? 0.25 : 0.75, (double)c1x[0], 0.005, $"1:1 pixel 0 R ({space})");
            Assert.AreEqual(isEncoded ? 0.25 : 0.50, (double)c1x[1], 0.005, $"1:1 pixel 0 G ({space})");
            Assert.AreEqual(isEncoded ? 0.25 : 0.375, (double)c1x[2], 0.005, $"1:1 pixel 0 B ({space})");

            using var cpu2x = cpuRenderer.CreateSurface(scaledArea.Size, linearOpts);
            using var gpu2x = gpuRenderer.CreateSurface(scaledArea.Size, linearOpts);
            var draw2xCpu = new PictureRecorder();
            draw2xCpu.FillRect(scaledArea, gray);
            draw2xCpu.DrawImage(cpuSurf.View, scaledArea, new ImageOptions { Filter = ImageFilter.Linear });
            var draw2xGpu = new PictureRecorder();
            draw2xGpu.FillRect(scaledArea, gray);
            draw2xGpu.DrawImage(gpuSurf.View, scaledArea, new ImageOptions { Filter = ImageFilter.Linear });
            Assert.AreEqual(default(RenderResult), cpu2x.Render(draw2xCpu));
            Assert.AreEqual(default(RenderResult), gpu2x.Render(draw2xGpu));

            var c2x = ReadHalves(cpu2x, scaledArea, LinearPremul);
            var g2x = ReadHalves(gpu2x, scaledArea, LinearPremul);
            AssertHalvesClose(c2x, g2x, 0.015, $"2x smooth CPU vs GPU ({space})");
        }
    }

    private static void AssertHalvesClose(Half[] expected, Half[] actual, double tol, string message)
    {
        Assert.AreEqual(expected.Length, actual.Length, message);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.IsTrue(Half.IsFinite(expected[i]) && Half.IsFinite(actual[i]), $"{message} [{i}]: non-finite");
            Assert.AreEqual((double)expected[i], (double)actual[i], tol, $"{message} [{i}]");
        }
    }

    [TestMethod]
    public void CrossSpaceConversions_FiltersPictureImagePlaneSpaceAndSeamless_MatchCpuAndGpu()
    {
        const int w = 96, h = 96;
        var area = new Rect32(0, 0, w, h);
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var p3Green = Color.FromDisplayP3(0, 1, 0);
        var p3Cyan = Color.FromDisplayP3(0, 0.9, 0.95);

        // Build a rich picture exercising:
        // 1. Filters converting EncodedDisplayP3 <-> EncodedSrgb <-> Linear (ColorMatrix, Blur, DropShadow, Blend, Morphology)
        // 2. PictureImage with BlendSpace.EncodedSrgb inside EncodedDisplayP3 (and EncodedDisplayP3 inside EncodedSrgb)
        // 3. Perspective Plane and intersecting 3D Space() with Display P3 colors
        // 4. Seamless layer with Display P3 shapes
        var innerSrgbRec = new PictureRecorder();
        innerSrgbRec.FillRect(new(0, 0, 24, 24), Colors.OrangeRed);
        innerSrgbRec.FillRect(new(6, 6, 18, 18), Colors.White.WithAlpha(0.5));
        var srgbPicture = new PictureImage(innerSrgbRec.Finish(), new(0, 0, 24, 24), new(24, 24)) { BlendSpace = BlendSpace.EncodedSrgb };

        var innerP3Rec = new PictureRecorder();
        innerP3Rec.FillRect(new(0, 0, 24, 24), p3Red);
        innerP3Rec.FillRect(new(6, 6, 18, 18), p3Green.WithAlpha(0.5));
        var p3Picture = new PictureImage(innerP3Rec.Finish(), new(0, 0, 24, 24), new(24, 24)) { BlendSpace = BlendSpace.EncodedDisplayP3 };

        var rec = new PictureRecorder();
        rec.FillRect(area, Color.FromDisplayP3(0.08, 0.10, 0.14));

        // Top-left: filter chain hopping EncodedDisplayP3 -> EncodedSrgb -> Linear -> EncodedDisplayP3.
        var step1 = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0.7)) { Space = BlendSpace.EncodedSrgb };
        var step2 = new BlurFilter(2) { Input = step1, Space = BlendSpace.Linear };
        var step3 = new DropShadowFilter(new(2, 2), 2, p3Cyan) { Input = step2, Space = BlendSpace.EncodedDisplayP3 };
        using (rec.Layer(new LayerOptions { Filter = step3 }))
        {
            rec.FillRect(new(6, 6, 34, 34), p3Red);
        }

        // Top-right: PictureImage(EncodedSrgb) and PictureImage(EncodedDisplayP3).
        rec.DrawImage(srgbPicture, new RectF64(44, 6, 68, 30));
        rec.DrawImage(p3Picture, new RectF64(70, 6, 94, 30));

        // Bottom-left: seamless layer with touching wide-gamut triangles.
        using (rec.Layer(new LayerOptions { IsSeamless = true }))
        {
            var t1 = new PathBuilder().MoveTo(new(6, 52)).LineTo(new(42, 52)).LineTo(new(6, 88)).Close().Build();
            var t2 = new PathBuilder().MoveTo(new(42, 52)).LineTo(new(42, 88)).LineTo(new(6, 88)).Close().Build();
            rec.Fill(t1, p3Red);
            rec.Fill(t2, p3Green);
        }

        // Bottom-right: intersecting 3D Space() with two perspective planes in Display P3.
        var planeRect = new RectF64(-18, -14, 18, 14);
        var mA = Matrix4x4F64.CreateRotationY(0.7) * Matrix4x4F64.CreatePerspective(180) * Matrix4x4F64.CreateTranslation(70, 70, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.7) * Matrix4x4F64.CreatePerspective(180) * Matrix4x4F64.CreateTranslation(70, 70, 0);
        using (rec.Space())
        {
            using (rec.Plane(mA)) rec.FillRect(planeRect, p3Red);
            using (rec.Plane(mB)) rec.FillRect(planeRect, p3Cyan);
        }

        var picture = rec.Finish();

        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device);
        var cpuRenderer = new BitmapRenderer();

        foreach (var options in new[]
        {
            new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = false },
            new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = true },
            new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsFloat16 = false },
        })
        {
            using var cpuSurf = cpuRenderer.CreateSurface(area.Size, options);
            using var gpuSurf = gpuRenderer.CreateSurface(area.Size, options);
            Assert.AreEqual(default(RenderResult), cpuSurf.Render(picture));
            Assert.AreEqual(default(RenderResult), gpuSurf.Render(picture));

            var fmt = options.BlendSpace == BlendSpace.EncodedDisplayP3 ? RgbaP3 : RgbaSrgb;
            var cpuBytes = ReadBytes(cpuSurf, area, fmt, Straight);
            var gpuBytes = ReadBytes(gpuSurf, area, fmt, Straight);

            var bad = 0;
            var worst = 0;
            int minX = w, minY = h, maxX = -1, maxY = -1, worstX = -1, worstY = -1;
            for (var i = 0; i < cpuBytes.Length; i += 4)
            {
                var diff = Math.Max(
                    Math.Max(Math.Abs(cpuBytes[i] - gpuBytes[i]), Math.Abs(cpuBytes[i + 1] - gpuBytes[i + 1])),
                    Math.Max(Math.Abs(cpuBytes[i + 2] - gpuBytes[i + 2]), Math.Abs(cpuBytes[i + 3] - gpuBytes[i + 3])));
                if (diff > worst)
                {
                    worst = diff;
                    worstX = (i / 4) % w;
                    worstY = (i / 4) / w;
                }
                if (diff > 2)
                {
                    var px = (i / 4) % w;
                    var py = (i / 4) / w;
                    minX = Math.Min(minX, px);
                    minY = Math.Min(minY, py);
                    maxX = Math.Max(maxX, px);
                    maxY = Math.Max(maxY, py);
                    bad++;
                }
            }
            var wi = worstY >= 0 ? (worstY * w + worstX) * 4 : 0;
            var detail = $"{options}: {bad} pixels differed by > 2 in [{minX}..{maxX}, {minY}..{maxY}], worst {worst} at ({worstX},{worstY}) cpu=({cpuBytes[wi]},{cpuBytes[wi + 1]},{cpuBytes[wi + 2]},{cpuBytes[wi + 3]}) gpu=({gpuBytes[wi]},{gpuBytes[wi + 1]},{gpuBytes[wi + 2]},{gpuBytes[wi + 3]})";
            // Measured worst diff is 1 LSB across all three surface kinds; allow 2 for GPU 1/256 coordinate rounding on perspective edges.
            Assert.AreEqual(0, bad, detail);
            Assert.IsLessThanOrEqualTo(2, worst, detail);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WptColorSpaceAndFloat16RoundTrips_AndTransferMatrix_MatchSpec(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var one = new Rect32(0, 0, 1, 1);

        // WPT 2d.color.type.u8p3.to.f16srgb.to.u8p3: pure P3 red survives u8 P3 -> f16 sRGB -> u8 P3.
        using (var u8P3 = Create(renderer, one.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3 }))
        using (var f16Srgb = Create(renderer, one.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsFloat16 = true }))
        using (var u8P3Back = Create(renderer, one.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3 }))
        {
            u8P3.Write(one, [255, 0, 0, 255], RgbaP3, Straight);
            var rec = new PictureRecorder();
            rec.DrawImage(u8P3.View, one);
            Assert.AreEqual(default(RenderResult), f16Srgb.Render(rec.Finish()));
            rec.DrawImage(f16Srgb.View, one);
            Assert.AreEqual(default(RenderResult), u8P3Back.Render(rec.Finish()));
            var result = ReadBytes(u8P3Back, one, RgbaP3, Straight);
            Assert.AreEqual(255, result[0], 1);
            Assert.AreEqual(0, result[1], 1);
            Assert.AreEqual(0, result[2], 1);
            Assert.AreEqual(255, result[3]);
        }

        // WPT 2d.color.type.u8srgb.to.f16p3.to.u8srgb: sRGB colors survive u8 sRGB -> f16 P3 -> u8 sRGB.
        var strip = new Rect32(0, 0, 4, 1);
        byte[] srgbTest = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 128, 64, 200, 180];
        using (var u8Srgb = Create(renderer, strip.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb }))
        using (var f16P3 = Create(renderer, strip.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = true }))
        using (var u8SrgbBack = Create(renderer, strip.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb }))
        {
            u8Srgb.Write(strip, srgbTest, RgbaSrgb, Straight);
            var rec = new PictureRecorder();
            rec.DrawImage(u8Srgb.View, strip);
            Assert.AreEqual(default(RenderResult), f16P3.Render(rec.Finish()));
            rec.DrawImage(f16P3.View, strip);
            Assert.AreEqual(default(RenderResult), u8SrgbBack.Render(rec.Finish()));
            var result = ReadBytes(u8SrgbBack, strip, RgbaSrgb, Straight);
            for (var i = 0; i < srgbTest.Length; i++)
            {
                Assert.AreEqual(srgbTest[i], result[i], 2, $"byte {i}");
            }
        }

        // Write / BeginRead cross-format matrix with non-tight strides (gaps left untouched) across all 6 surface kinds.
        var box = new Rect32(2, 1, 6, 4);
        var surfSize = new Size32(8, 6);
        foreach (var space in Enum.GetValues<BlendSpace>())
        {
            foreach (var isFloat16 in new[] { false, true })
            {
                using var surface = Create(renderer, surfSize, new SurfaceOptions { BlendSpace = space, IsFloat16 = isFloat16 });
                // Write Rgba8DisplayP3 with stride gap, read back Rgba8DisplayP3, Rgba8Srgb, Bgra8Srgb, RgbaF16Linear with stride gaps.
                var rowBytes = box.Width * 4;
                var writeStride = rowBytes + 5;
                var src = new byte[writeStride * box.Height];
                for (var y = 0; y < box.Height; y++)
                {
                    for (var x = 0; x < box.Width; x++)
                    {
                        var o = y * writeStride + x * 4;
                        src[o] = (byte)(60 + x * 40);
                        src[o + 1] = (byte)(40 + y * 50);
                        src[o + 2] = 150;
                        src[o + 3] = 255;
                    }
                }
                surface.Write(box, src, writeStride, RgbaP3, Straight);

                foreach (var (fmt, alpha) in new[] { (RgbaP3, Straight), (RgbaSrgb, Straight), (BgraSrgb, Opaque), (RgbaF16, Straight), (RgbaF16, LinearPremul) })
                {
                    var readRow = box.Width * fmt.BytesPerPixel;
                    var readStride = readRow + 7;
                    var dst = new byte[readStride * box.Height];
                    dst.AsSpan().Fill(0x5A);
                    using var read = surface.BeginRead(box, fmt, alpha);
                    read.CopyTo(dst, readStride);
                    for (var y = 0; y < box.Height; y++)
                    {
                        var gap = dst.AsSpan(y * readStride + readRow, readStride - readRow);
                        Assert.IsFalse(gap.ContainsAnyExcept((byte)0x5A), $"Gap modified for {space} f16={isFloat16} {fmt} {alpha}");

                        // Verify every pixel against OutputColorReference with bounds derived from storage & readback quantization.
                        for (var x = 0; x < box.Width; x++)
                        {
                            var so = y * writeStride + x * 4;
                            var (lr, lg, lb) = OutputColorReference.ApplyMatrix(
                                OutputColorReference.DisplayP3ToSrgb,
                                OutputColorReference.DecodeMirrored(src[so] / 255.0),
                                OutputColorReference.DecodeMirrored(src[so + 1] / 255.0),
                                OutputColorReference.DecodeMirrored(src[so + 2] / 255.0));
                            // 8-bit sRGB/Linear surfaces clip to sRGB [0, 1] on write.
                            if (!isFloat16 && space != BlendSpace.EncodedDisplayP3)
                            {
                                (lr, lg, lb) = (Math.Clamp(lr, 0, 1), Math.Clamp(lg, 0, 1), Math.Clamp(lb, 0, 1));
                            }
                            var ro = y * readStride + x * fmt.BytesPerPixel;
                            if (fmt == RgbaF16)
                            {
                                var h = MemoryMarshal.Cast<byte, Half>(dst.AsSpan(ro, 8));
                                // 8-bit storage step (1/255) decoded has slope <= 2.4 -> <= 0.005 linear; Half has step ~0.001.
                                var tol = isFloat16 ? 0.003 : 0.008;
                                Assert.AreEqual(lr, (double)h[0], tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) R");
                                Assert.AreEqual(lg, (double)h[1], tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) G");
                                Assert.AreEqual(lb, (double)h[2], tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) B");
                                Assert.AreEqual(1.0, (double)h[3], 1e-3, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) A");
                            }
                            else
                            {
                                double er, eg, eb;
                                if (fmt == RgbaP3)
                                {
                                    var (pr, pg, pb) = OutputColorReference.ApplyMatrix(OutputColorReference.SrgbToDisplayP3, lr, lg, lb);
                                    (er, eg, eb) = (OutputColorReference.EncodeSrgb(pr), OutputColorReference.EncodeSrgb(pg), OutputColorReference.EncodeSrgb(pb));
                                }
                                else
                                {
                                    (er, eg, eb) = (OutputColorReference.EncodeSrgb(lr), OutputColorReference.EncodeSrgb(lg), OutputColorReference.EncodeSrgb(lb));
                                }
                                byte ar = fmt == BgraSrgb ? dst[ro + 2] : dst[ro];
                                byte ag = dst[ro + 1];
                                byte ab = fmt == BgraSrgb ? dst[ro] : dst[ro + 2];
                                // 0.5 step storage + 0.5 step readback; cross-primary P3<->sRGB amplifies near-dark steps by matrix (<=1.23) * curve slope.
                                var tol = space == BlendSpace.EncodedDisplayP3 && fmt == RgbaP3 ? 0.5 : 2.0;
                                Assert.AreEqual(er * 255, ar, tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) R");
                                Assert.AreEqual(eg * 255, ag, tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) G");
                                Assert.AreEqual(eb * 255, ab, tol, $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) B");
                                Assert.AreEqual(255, dst[ro + 3], $"{space} f16={isFloat16} {fmt} {alpha} ({x},{y}) A");
                            }
                        }
                    }
                }

                // Write RgbaF16Linear (PremultipliedLinear) with wide/HDR color on float16 surface and read back.
                if (isFloat16)
                {
                    var f16Row = box.Width * 8;
                    var f16Stride = f16Row + 4;
                    var f16Src = new byte[f16Stride * box.Height];
                    for (var y = 0; y < box.Height; y++)
                    {
                        var row = MemoryMarshal.Cast<byte, Half>(f16Src.AsSpan(y * f16Stride, f16Row));
                        for (var x = 0; x < box.Width; x++)
                        {
                            row[x * 4] = (Half)1.5f;
                            row[x * 4 + 1] = (Half)(-0.25f);
                            row[x * 4 + 2] = (Half)0.5f;
                            row[x * 4 + 3] = (Half)1.0f;
                        }
                    }
                    surface.Write(box, f16Src, f16Stride, RgbaF16, LinearPremul);
                    var back = ReadHalves(surface, box, LinearPremul);
                    Assert.AreEqual(1.5, (double)back[0], 0.02, $"{space} f16 write/read R");
                    Assert.AreEqual(-0.25, (double)back[1], 0.02, $"{space} f16 write/read G");
                    Assert.AreEqual(0.5, (double)back[2], 0.02, $"{space} f16 write/read B");
                    Assert.AreEqual(1.0, (double)back[3], 1e-3, $"{space} f16 write/read A");
                }
            }
        }
    }

    [TestMethod]
    public async Task RenderOptions_EncodedDisplayP3_OnBitmapsFramebuffersAndPrepareAsync_WorkAsDocumented()
    {
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var p3Cyan = Color.FromDisplayP3(0, 0.9, 0.95);
        var rec = new PictureRecorder();
        rec.FillRect(new(0, 0, 32, 32), p3Red);
        using (rec.Layer(new LayerOptions { BlendMode = BlendMode.Multiply }))
        {
            rec.FillRect(new(4, 4, 28, 28), p3Cyan.WithAlpha(0.5));
        }
        using (rec.Layer(new LayerOptions { IsSeamless = true }))
        {
            rec.FillRect(new(8, 8, 20, 20), p3Red.WithAlpha(0.5));
        }
        var planeRect = new RectF64(-8, -8, 8, 8);
        var mA = Matrix4x4F64.CreateRotationY(0.6) * Matrix4x4F64.CreatePerspective(160) * Matrix4x4F64.CreateTranslation(16, 16, 0);
        var mB = Matrix4x4F64.CreateRotationY(-0.6) * Matrix4x4F64.CreatePerspective(160) * Matrix4x4F64.CreateTranslation(16, 16, 0);
        using (rec.Space())
        {
            using (rec.Plane(mA)) rec.FillRect(planeRect, p3Red);
            using (rec.Plane(mB)) rec.FillRect(planeRect, p3Cyan);
        }
        var subRec = new PictureRecorder();
        subRec.FillRect(new(0, 0, 12, 12), p3Red);
        rec.DrawImage(new PictureImage(subRec.Finish(), new(0, 0, 12, 12), new(12, 12)) { BlendSpace = BlendSpace.EncodedDisplayP3 }, new RectF64(18, 18, 30, 30));
        var picture = rec.Finish();

        // 1. Vulkan PrepareAsync on a Display P3 UNorm target prepares every pipeline ahead of the first frame.
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var p3Target = new GpuTarget(32, 32, format: PixelFormat.R8_G8_B8_A8_UNorm);
        var p3Options = new RenderOptions
        {
            BlendSpace = BlendSpace.EncodedDisplayP3,
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        };
        await renderer.PrepareAsync(picture, p3Target.Framebuffer.OutputDescription, p3Options);
        var beforeCount = renderer.GetPipelineCount();
        Assert.IsGreaterThan(0, beforeCount);
        var p3Gpu = p3Target.Draw<ColorRgba8>(cmd => Assert.AreEqual(default(RenderResult), renderer.Render(cmd, p3Target.Framebuffer, picture, p3Options)));
        Assert.AreEqual(beforeCount, renderer.GetPipelineCount(), "PrepareAsync should have created all Display P3 pipelines before the first frame.");

        // Compare against CPU BitmapRenderer with Rgba8DisplayP3 + BlendSpace.EncodedDisplayP3.
        var cpuBmp = new WritableBitmap(new(32, 32), RgbaP3, Opaque);
        Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(cpuBmp, picture, new RenderOptions { BlendSpace = BlendSpace.EncodedDisplayP3, Background = Colors.Black }));
        var cpuBytes = cpuBmp.ToBitmap().Pixels;
        var worstP3 = 0;
        for (var i = 0; i < p3Gpu.Length; i++)
        {
            var maxDiff = Math.Max(
                Math.Max(Math.Abs(p3Gpu[i].R - cpuBytes[i * 4]), Math.Abs(p3Gpu[i].G - cpuBytes[i * 4 + 1])),
                Math.Abs(p3Gpu[i].B - cpuBytes[i * 4 + 2]));
            worstP3 = Math.Max(worstP3, maxDiff);
        }
        // Measured worst diff is 0 on KosmicKrisp; allow 1 LSB for driver rounding.
        Assert.IsLessThanOrEqualTo(1, worstP3, $"CPU vs GPU P3 target worst diff {worstP3}");

        // 2. ContinuesTarget succeeds on CPU Rgba8DisplayP3 bitmap, and throws ArgumentException on Vulkan sRGB target (UsesOutputPass) or when Output is non-default.
        Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(cpuBmp, picture, new RenderOptions { BlendSpace = BlendSpace.EncodedDisplayP3, ContinuesTarget = true }));

        using var srgbTarget = new GpuTarget(32, 32, format: PixelFormat.B8_G8_R8_A8_UNorm_SRgb);
        var badCont = new RenderOptions { BlendSpace = BlendSpace.EncodedDisplayP3, ContinuesTarget = true };
        Assert.ThrowsExactly<ArgumentException>(() =>
            srgbTarget.Draw<ColorRgba8>(cmd => renderer.Render(cmd, srgbTarget.Framebuffer, picture, badCont)));

        // 3. R16_G16_B16_A16_Float framebuffer with EncodedDisplayP3 uses ToLinearFromP3 and preserves wide P3 red.
        using var f16Target = new GpuTarget(4, 4, format: PixelFormat.R16_G16_B16_A16_Float);
        var redOnly = new PictureRecorder();
        redOnly.FillRect(new(0, 0, 4, 4), p3Red);
        var f16Pixels = f16Target.Draw<Half>(cmd => Assert.AreEqual(default(RenderResult),
            renderer.Render(cmd, f16Target.Framebuffer, redOnly, new RenderOptions { BlendSpace = BlendSpace.EncodedDisplayP3, Background = Colors.Black })));
        Assert.AreEqual(1.2249, (double)f16Pixels[0], 0.01);
        Assert.AreEqual(-0.0421, (double)f16Pixels[1], 0.01);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FilterGraph_EncodedDisplayP3FloodAndDropShadow_CutLikeFillOn8BitSrgbTarget(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 32, 8);
        var srgb8 = new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsFloat16 = false };
        (string Name, Color Color)[] colors =
        [
            ("p3Green", Color.FromDisplayP3(0, 1, 0, 0.5)),
            ("p3Cyan", Color.FromDisplayP3(0, 1, 1, 0.5)),
        ];
        (string Name, Color Color)[] backgrounds =
        [
            ("black", Colors.Black),
            ("white", Colors.White),
        ];

        using var surface = Create(renderer, area.Size, srgb8);
        foreach (var (colorName, color) in colors)
        {
            foreach (var (bgName, bg) in backgrounds)
            {
                foreach (var inLayer in new[] { false, true })
                {
                    var rec = new PictureRecorder();
                    rec.FillRect(area, bg);

                    // Reference fill (at x = 0..8), flood (x = 8..16), and drop-shadow-only region (source at x = 0..8 shifted +24 -> shadow at x = 24..32).
                    void DrawAll()
                    {
                        rec.FillRect(new(0, 0, 8, 8), color);

                        using (rec.Clip(new RectF64(8, 0, 16, 8)))
                        using (rec.Layer(new LayerOptions { Filter = new FloodFilter(color) { Space = BlendSpace.EncodedDisplayP3 } }))
                        {
                            rec.FillRect(new(8, 0, 16, 8), Colors.White);
                        }

                        using (rec.Clip(new RectF64(24, 0, 32, 8)))
                        using (rec.Layer(new LayerOptions { Filter = new DropShadowFilter(new(24, 0), 0, color) { Space = BlendSpace.EncodedDisplayP3 } }))
                        {
                            rec.FillRect(new(0, 0, 8, 8), Colors.White);
                        }
                    }

                    if (inLayer)
                    {
                        using (rec.Layer(0.8))
                        {
                            DrawAll();
                        }
                    }
                    else
                    {
                        DrawAll();
                    }

                    Assert.AreEqual(default(RenderResult), surface.Render(rec.Finish()));
                    var bytes = ReadBytes(surface, area, RgbaSrgb, Straight);
                    var refIdx = (4 * area.Width + 4) * 4;
                    var floodIdx = (4 * area.Width + 12) * 4;
                    var shadowIdx = (4 * area.Width + 28) * 4;

                    for (var ch = 0; ch < 4; ch++)
                    {
                        var ctx = $"{colorName} over {bgName} inLayer={inLayer} ch={ch}";
                        Assert.AreEqual(bytes[refIdx + ch], bytes[floodIdx + ch], 1, $"Flood vs fill: {ctx}");
                        Assert.AreEqual(bytes[refIdx + ch], bytes[shadowIdx + ch], 1, $"DropShadow vs fill: {ctx}");
                    }
                }
            }
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void FilterGraph_LinearBlur_PreservesDisplayP3RedInEncodedDisplayP3Canvas(bool gpu, bool isFloat16)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 32, 32);
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        using var surface = Create(renderer, area.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = isFloat16 });

        var rec = new PictureRecorder();
        rec.FillRect(area, Colors.Black);
        using (rec.Layer(new LayerOptions { Filter = new BlurFilter(2) { Space = BlendSpace.Linear } }))
        {
            rec.FillRect(area, p3Red);
        }

        Assert.AreEqual(default(RenderResult), surface.Render(rec.Finish()));
        var bytes = ReadBytes(surface, new Rect32(16, 16, 17, 17), RgbaP3, Straight);
        // An earlier DecodeDisplayP3 must not cut to sRGB; sRGB-clamped red would read back as (234, 51, 35, 255) in Display P3.
        Assert.AreEqual(255, bytes[0], 1, "R");
        Assert.AreEqual(0, bytes[1], 1, "G");
        Assert.AreEqual(0, bytes[2], 1, "B");
        Assert.AreEqual(255, bytes[3], "A");
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void OpaqueWrite_WithZeroAlphaByte_BecomesOpaqueInCrossFormatTransfer(bool gpu, bool isFloat16)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var one = new Rect32(0, 0, 1, 1);
        using var surface = Create(renderer, one.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = isFloat16 });

        surface.Write(one, [255, 0, 0, 0], RgbaSrgb, Opaque);
        var srgb = ReadBytes(surface, one, RgbaSrgb, Straight);
        Assert.AreEqual(255, srgb[0], 1, "R");
        Assert.AreEqual(0, srgb[1], 1, "G");
        Assert.AreEqual(0, srgb[2], 1, "B");
        Assert.AreEqual(255, srgb[3], "Opaque write must ignore zero input alpha byte.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FilterGraph_LinearFloodAndDropShadow_PreserveDisplayP3RedOn8BitP3Canvas(bool gpu)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 32, 8);
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        using var surface = Create(renderer, area.Size, new SurfaceOptions { BlendSpace = BlendSpace.EncodedDisplayP3, IsFloat16 = false });

        var rec = new PictureRecorder();
        rec.FillRect(area, Colors.Black);
        using (rec.Clip(new RectF64(0, 0, 8, 8)))
        using (rec.Layer(new LayerOptions { Filter = new FloodFilter(p3Red) { Space = BlendSpace.Linear } }))
        {
            rec.FillRect(new(0, 0, 8, 8), Colors.White);
        }
        using (rec.Clip(new RectF64(16, 0, 24, 8)))
        using (rec.Layer(new LayerOptions { Filter = new DropShadowFilter(new(16, 0), 0, p3Red) { Space = BlendSpace.Linear } }))
        {
            rec.FillRect(new(0, 0, 8, 8), Colors.White);
        }

        Assert.AreEqual(default(RenderResult), surface.Render(rec.Finish()));
        var bytes = ReadBytes(surface, area, RgbaP3, Straight);
        foreach (var (name, x) in new[] { ("LinearFlood", 4), ("LinearDropShadow", 20) })
        {
            var idx = (4 * area.Width + x) * 4;
            Assert.AreEqual(255, bytes[idx], 1, $"{name} R");
            Assert.AreEqual(0, bytes[idx + 1], 1, $"{name} G");
            Assert.AreEqual(0, bytes[idx + 2], 1, $"{name} B");
            Assert.AreEqual(255, bytes[idx + 3], $"{name} A");
        }
    }

    [TestMethod]
    [DataRow(false, BlendSpace.EncodedSrgb)]
    [DataRow(true, BlendSpace.EncodedSrgb)]
    [DataRow(false, BlendSpace.Linear)]
    [DataRow(true, BlendSpace.Linear)]
    public void FilterGraph_P3FloodWrappedInLinearMerge_CutsLikeFillOn8BitSrgbAndLinearTargets(bool gpu, BlendSpace targetSpace)
    {
        using var renderer = gpu ? new VulkanRenderer(GpuTarget.Device) : null;
        var area = new Rect32(0, 0, 16, 8);
        var p3Green = Color.FromDisplayP3(0, 1, 0, 0.5);
        using var surface = Create(renderer, area.Size, new SurfaceOptions { BlendSpace = targetSpace, IsFloat16 = false });

        var flood = new FloodFilter(p3Green) { Space = BlendSpace.EncodedDisplayP3 };
        var merge = new MergeFilter(flood) { Space = BlendSpace.Linear };

        var rec = new PictureRecorder();
        rec.FillRect(area, Colors.White);
        rec.FillRect(new(0, 0, 8, 8), p3Green);
        using (rec.Clip(new RectF64(8, 0, 16, 8)))
        using (rec.Layer(new LayerOptions { Filter = merge }))
        {
            rec.FillRect(new(8, 0, 16, 8), Colors.White);
        }

        Assert.AreEqual(default(RenderResult), surface.Render(rec.Finish()));
        var bytes = ReadBytes(surface, area, RgbaSrgb, Straight);
        var refIdx = (4 * area.Width + 4) * 4;
        var mergedIdx = (4 * area.Width + 12) * 4;
        for (var ch = 0; ch < 4; ch++)
        {
            Assert.AreEqual(bytes[refIdx + ch], bytes[mergedIdx + ch], 1, $"target={targetSpace} ch={ch}");
        }
    }

    [TestMethod]
    public void CpuFadedOpaqueSrgbImage_InDisplayP3BlendSpace_MatchesVulkan()
    {
        var redImg = new Bitmap(new(16, 16), RgbaSrgb, Opaque, Repeat([255, 0, 0, 255], 16 * 16));
        var rec = new PictureRecorder();
        rec.DrawImage(redImg, new RectF64(0, 0, 16, 16), new ImageOptions { Opacity = 0.5 });
        var pic = rec.Finish();
        var options = new RenderOptions { Background = Color.FromSrgb(0, 255, 0), BlendSpace = BlendSpace.EncodedDisplayP3 };

        var cpuBmp = new WritableBitmap(new(16, 16), RgbaSrgb, Opaque);
        Assert.AreEqual(default(RenderResult), new BitmapRenderer().Render(cpuBmp, pic, options));
        var cpuPx = cpuBmp.ToBitmap().Pixels;

        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device);
        using var gpuTarget = new GpuTarget(16, 16, format: PixelFormat.R8_G8_B8_A8_UNorm);
        var gpuPx = gpuTarget.Draw<ColorRgba8>(cmd => Assert.AreEqual(default(RenderResult), gpuRenderer.Render(cmd, gpuTarget.Framebuffer, pic, options)));

        var idx = (8 * 16 + 8) * 4;
        // Both renderers blend the same Display P3 encoded values and convert back to 8-bit sRGB; independent ±0.5 rounding gives at most 1 LSB.
        Assert.AreEqual(gpuPx[8 * 16 + 8].R, cpuPx[idx], 1, "R");
        Assert.AreEqual(gpuPx[8 * 16 + 8].G, cpuPx[idx + 1], 1, "G");
        Assert.AreEqual(gpuPx[8 * 16 + 8].B, cpuPx[idx + 2], 1, "B");
        Assert.AreEqual(255, cpuPx[idx + 3], "A");
        // Verify it actually blended in Display P3 (red ~180, green ~150), not the sRGB LUT (~166, ~128).
        Assert.IsGreaterThan(174, (int)cpuPx[idx], $"Expected P3-blended R near 180, got {cpuPx[idx]}");
        Assert.IsGreaterThan(144, (int)cpuPx[idx + 1], $"Expected P3-blended G near 150, got {cpuPx[idx + 1]}");
    }

    [TestMethod]
    public void Float16Surface_RawPremultipliedWrite_SanitizesNonFiniteAndInvalidAlpha()
    {
        var area = new Rect32(0, 0, 4, 1);
        Half[] dirty =
        [
            Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity, (Half)2.0,
            (Half)0.5, (Half)0.5, (Half)0.5, (Half)(-1.0),
            (Half)0.5, (Half)0.5, (Half)0.5, Half.NaN,
            Half.PositiveInfinity, Half.NegativeInfinity, Half.NaN, Half.PositiveInfinity,
        ];
        var rawBytes = MemoryMarshal.AsBytes(dirty.AsSpan()).ToArray();
        var f16Linear = new SurfaceOptions { BlendSpace = BlendSpace.Linear, IsFloat16 = true };

        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device);
        var cpuRenderer = new BitmapRenderer();
        using var cpuSurf = cpuRenderer.CreateSurface(area.Size, f16Linear);
        using var gpuSurf = gpuRenderer.CreateSurface(area.Size, f16Linear);
        cpuSurf.Write(area, rawBytes, RgbaF16, LinearPremul);
        gpuSurf.Write(area, rawBytes, RgbaF16, LinearPremul);

        var cpuRead = ReadHalves(cpuSurf, area, LinearPremul);
        var gpuRead = ReadHalves(gpuSurf, area, LinearPremul);
        // Pixel 0: (NaN, +Inf, -Inf, 2.0) -> (0, +65504, -65504, 1.0); pixel 3: (+Inf, -Inf, NaN, +Inf) -> (+65504, -65504, 0, 1.0).
        Half[] expected =
        [
            Half.Zero, Half.MaxValue, Half.MinValue, Half.One,
            (Half)0.5, (Half)0.5, (Half)0.5, Half.Zero,
            (Half)0.5, (Half)0.5, (Half)0.5, Half.Zero,
            Half.MaxValue, Half.MinValue, Half.Zero, Half.One,
        ];
        for (var i = 0; i < cpuRead.Length; i++)
        {
            Assert.IsTrue(Half.IsFinite(cpuRead[i]), $"CPU read[{i}] non-finite: {cpuRead[i]}");
            Assert.IsTrue(Half.IsFinite(gpuRead[i]), $"GPU read[{i}] non-finite: {gpuRead[i]}");
            Assert.AreEqual(expected[i], cpuRead[i], $"CPU read[{i}]");
            Assert.AreEqual(expected[i], gpuRead[i], $"GPU read[{i}]");
        }

        // Drawing the sanitized view over opaque gray must match between CPU and GPU.
        using var cpuOut = cpuRenderer.CreateSurface(area.Size, f16Linear);
        using var gpuOut = gpuRenderer.CreateSurface(area.Size, f16Linear);
        var recCpu = new PictureRecorder();
        recCpu.FillRect(area, Color.FromLinear(0.5, 0.5, 0.5));
        recCpu.DrawImage(cpuSurf.View, area);
        var recGpu = new PictureRecorder();
        recGpu.FillRect(area, Color.FromLinear(0.5, 0.5, 0.5));
        recGpu.DrawImage(gpuSurf.View, area);
        Assert.AreEqual(default(RenderResult), cpuOut.Render(recCpu.Finish()));
        Assert.AreEqual(default(RenderResult), gpuOut.Render(recGpu.Finish()));

        var cpuComp = ReadHalves(cpuOut, area, LinearPremul);
        var gpuComp = ReadHalves(gpuOut, area, LinearPremul);
        for (var i = 0; i < cpuComp.Length; i++)
        {
            Assert.IsTrue(Half.IsFinite(cpuComp[i]) && Half.IsFinite(gpuComp[i]), $"comp[{i}]");
            Assert.AreEqual((double)cpuComp[i], (double)gpuComp[i], 0.01, $"comp[{i}]");
        }

        // Writing infinite/NaN half floats into an 8-bit surface: +Inf -> 255, -Inf -> 0, NaN -> 0, +Inf alpha -> 255.
        foreach (var opts in new[]
        {
            new SurfaceOptions { BlendSpace = BlendSpace.Linear, IsFloat16 = false },
            new SurfaceOptions { BlendSpace = BlendSpace.EncodedSrgb, IsFloat16 = false },
        })
        {
            using var cpuU8 = cpuRenderer.CreateSurface(area.Size, opts);
            using var gpuU8 = gpuRenderer.CreateSurface(area.Size, opts);
            cpuU8.Write(area, rawBytes, RgbaF16, Straight);
            gpuU8.Write(area, rawBytes, RgbaF16, Straight);

            var cpuBytes = ReadBytes(cpuU8, area, RgbaSrgb, Straight);
            var gpuBytes = ReadBytes(gpuU8, area, RgbaSrgb, Straight);
            byte[] expectedBytes =
            [
                0, 255, 0, 255,
                0, 0, 0, 0,
                0, 0, 0, 0,
                255, 0, 0, 255,
            ];
            CollectionAssert.AreEqual(expectedBytes, cpuBytes, $"CPU 8-bit {opts.BlendSpace}");
            CollectionAssert.AreEqual(expectedBytes, gpuBytes, $"GPU 8-bit {opts.BlendSpace}");
        }
    }

    [TestMethod]
    public void SanitizeHalfRow_VectorAndScalar_MatchForAll65536HalfBitPatterns()
    {
        // Place every 16-bit pattern in both color and alpha lanes (odd count of 65537 pixels tests SIMD + scalar tail).
        const int count = 65537;
        var src = new ushort[count * 4];
        for (var i = 0; i < count; i++)
        {
            var bits = (ushort)(i & 0xFFFF);
            src[i * 4] = bits;
            src[i * 4 + 1] = (ushort)~bits;
            src[i * 4 + 2] = (ushort)(bits ^ 0x5A5A);
            src[i * 4 + 3] = bits;
        }
        var srcBytes = MemoryMarshal.AsBytes(src.AsSpan());
        var simdDst = new byte[srcBytes.Length];
        var scalarDst = new byte[srcBytes.Length];

        foreach (var isOpaque in new[] { false, true })
        {
            SurfaceTransfer.SanitizeHalfRow(srcBytes, simdDst, isOpaque);
            SurfaceTransfer.SanitizeHalfRowScalar(srcBytes, scalarDst, isOpaque);
            CollectionAssert.AreEqual(scalarDst, simdDst, $"SIMD vs scalar mismatch for isOpaque={isOpaque}");

            var outU16 = MemoryMarshal.Cast<byte, ushort>(simdDst);
            // Spot-check key bit patterns: +Inf (0x7C00) -> +65504 (0x7BFF), -Inf (0xFC00) -> -65504 (0xFBFF), NaN (0x7E00) -> 0.
            Assert.AreEqual((ushort)0x7BFF, outU16[0x7C00 * 4], "+Inf color");
            Assert.AreEqual((ushort)0x3C00, outU16[0x7C00 * 4 + 3], "+Inf alpha");
            Assert.AreEqual((ushort)0xFBFF, outU16[0xFC00 * 4], "-Inf color");
            Assert.AreEqual(isOpaque ? (ushort)0x3C00 : (ushort)0x0000, outU16[0xFC00 * 4 + 3], "-Inf alpha");
            Assert.AreEqual((ushort)0x0000, outU16[0x7E00 * 4], "NaN color");
            Assert.AreEqual(isOpaque ? (ushort)0x3C00 : (ushort)0x0000, outU16[0x7E00 * 4 + 3], "NaN alpha");
            Assert.AreEqual((ushort)0x8000, outU16[0x8000 * 4], "-0 color preserved");
            Assert.AreEqual(isOpaque ? (ushort)0x3C00 : (ushort)0x0000, outU16[0x8000 * 4 + 3], "-0 alpha");
        }
    }

    [TestMethod]
    public void FilterGraph_HighStraightLightWithTinyAlpha_MatchesCpuAndGpuInEncodedP3()
    {
        var area = new Rect32(0, 0, 8, 8);
        var f16Linear = new SurfaceOptions { BlendSpace = BlendSpace.Linear, IsFloat16 = true };
        var flood = new FloodFilter(Color.FromLinear(262144, 0, 0, 1.0 / 16384)) { Space = BlendSpace.Linear };
        var p3Merge = new MergeFilter(flood) { Space = BlendSpace.EncodedDisplayP3 };

        var rec = new PictureRecorder();
        using (rec.Clip(area))
        using (rec.Layer(new LayerOptions { Filter = p3Merge }))
        {
            rec.FillRect(area, Colors.White);
        }
        var pic = rec.Finish();

        using var gpuRenderer = new VulkanRenderer(GpuTarget.Device);
        var cpuRenderer = new BitmapRenderer();
        using var cpuSurf = cpuRenderer.CreateSurface(area.Size, f16Linear);
        using var gpuSurf = gpuRenderer.CreateSurface(area.Size, f16Linear);
        Assert.AreEqual(default(RenderResult), cpuSurf.Render(pic));
        Assert.AreEqual(default(RenderResult), gpuSurf.Render(pic));

        var one = new Rect32(4, 4, 5, 5);
        var cpuH = ReadHalves(cpuSurf, one, LinearPremul);
        var gpuH = ReadHalves(gpuSurf, one, LinearPremul);
        // SrgbLines caps at 65536 vs GLSL MaxLight 65504 (delta 32 / 16384 = 0.0020); half-float ULP is 2^-18 at encoded 0.00654
        // (amplified through Decode by 2^14 * slope ~0.0028) and 2^-8 = 0.0039 at linear 4.0 -> combined bound <= 0.015.
        Assert.AreEqual((double)cpuH[0], (double)gpuH[0], 0.015, $"CPU={cpuH[0]} vs GPU={gpuH[0]}");
        Assert.AreEqual((double)cpuH[1], (double)gpuH[1], 0.015, $"CPU={cpuH[1]} vs GPU={gpuH[1]}");
        Assert.AreEqual((double)cpuH[2], (double)gpuH[2], 0.015, $"CPU={cpuH[2]} vs GPU={gpuH[2]}");
        Assert.AreEqual((double)cpuH[3], (double)gpuH[3], 1e-4, $"CPU={cpuH[3]} vs GPU={gpuH[3]}");
    }

    [TestMethod]
    public void GradientWay_DisplayP3IntoRec2020_StillFitsNegativeBlue()
    {
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        var gradient = new LinearGradient(new(0, 0), new(10, 0), [new(0, p3Red), new(1, p3Red)])
        {
            Interpolation = ColorSpace.DisplayP3,
            Gamut = ColorSpace.Rec2020,
        };
        var pieces = new GradientPieces(gradient, BlendSpace.Linear);
        var linear = pieces.Pieces[0].GetColor(0.5f, isClipped: false);
        var rec2020 = OutputColorReference.ApplyMatrix(OutputColorReference.SrgbToRec2020, linear.X, linear.Y, linear.Z);
        Assert.IsGreaterThanOrEqualTo(-1e-4, rec2020.B, $"Expected Rec. 2020 blue >= 0 after gamut fit, got {rec2020.B}");
    }

    private static DrawingSurface Create(VulkanRenderer? renderer, Size32 size, SurfaceOptions options)
        => renderer is null ? new BitmapRenderer().CreateSurface(size, options) : renderer.CreateSurface(size, options);

    private static byte[] ReadBytes(DrawingSurface surface, Rect32 area, BitmapFormat format, BitmapAlpha alpha)
    {
        using var read = surface.BeginRead(area, format, alpha);
        var bytes = new byte[area.Width * area.Height * format.BytesPerPixel];
        read.CopyTo(bytes);
        return bytes;
    }

    private static Half[] ReadHalves(DrawingSurface surface, Rect32 area, BitmapAlpha alpha)
    {
        var bytes = ReadBytes(surface, area, RgbaF16, alpha);
        return MemoryMarshal.Cast<byte, Half>(bytes).ToArray();
    }

    private readonly record struct Half4(Half R, Half G, Half B, Half A);

    private static Half[] ReadStoredHalves(DrawingSurface surface)
    {
        var pixels = (SurfacePixels)surface.View.ReadSlot().Content!;
        try
        {
            if (pixels.Image is WritableBitmap bitmap)
            {
                using var reader = bitmap.LockRead();
                return MemoryMarshal.Cast<byte, Half>(reader.Pixels).ToArray();
            }
            var texture = ((TextureImage)pixels.Image).Texture;
            using var target = new GpuTarget(surface.Size.Width, surface.Size.Height, format: texture.Format);
            var raw = target.DrawOver<Half4>(commands => commands.CopyTexture(texture, target.Framebuffer.ColorTargets[0].Target));
            return MemoryMarshal.Cast<Half4, Half>(raw.AsSpan()).ToArray();
        }
        finally
        {
            pixels.EndRead();
        }
    }

    private static byte[] Repeat(byte[] pixel, int count)
    {
        var result = new byte[pixel.Length * count];
        for (var i = 0; i < count; i++)
        {
            pixel.CopyTo(result, i * pixel.Length);
        }
        return result;
    }
}
