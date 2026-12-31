// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Bitmaps;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests rendering <see cref="GainMapImage"/> on <see cref="VulkanRenderer"/> against <see cref="GainMapReference"/> and <see cref="BitmapRenderer"/>.</summary>
[TestClass]
[TestCategory("Part3")]
public sealed class GainMapRenderingTests
{
    [TestMethod]
    [DataRow(1.0, 4.0, null, ColorPrimaries.Automatic, false)]
    [DataRow(1.0, 4.0, 1.0, ColorPrimaries.Automatic, false)]
    [DataRow(1.0, 4.0, 2.0, ColorPrimaries.Srgb, false)]
    [DataRow(1.0, 4.0, 4.0, ColorPrimaries.DisplayP3, true)]
    [DataRow(1.0, 4.0, 8.0, ColorPrimaries.Rec2020, true)]
    [DataRow(4.0, 1.0, null, ColorPrimaries.Srgb, false)]
    [DataRow(4.0, 1.0, 1.0, ColorPrimaries.Srgb, false)]
    [DataRow(4.0, 1.0, 2.0, ColorPrimaries.DisplayP3, true)]
    [DataRow(2.0, 2.0, 4.0, ColorPrimaries.Srgb, false)]
    public void Vulkan_MatchesExactReferenceAndCpu(
        double baseHeadroom, double altHeadroom, double? headroom, ColorPrimaries primaries, bool threeChannelMap)
    {
        const int bw = 13, bh = 7, mw = 5, mh = 3;
        var baseBmp = new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(bw, bh));
        var mapBmp = CreateMapBitmap(mw, mh, threeChannelMap);
        var isHdrBase = altHeadroom < baseHeadroom;
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = isHdrBase ? -2.0 : 0.0, MaxStops = isHdrBase ? 0.0 : 2.0, Gamma = 1.1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = isHdrBase ? -1.8 : 0.0, MaxStops = isHdrBase ? 0.0 : 1.8, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = isHdrBase ? -1.5 : 0.0, MaxStops = isHdrBase ? 0.0 : 1.5, Gamma = 0.9, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = baseHeadroom,
            AlternateHeadroom = altHeadroom,
            Primaries = primaries,
        };
        var image = new GainMapImage(baseBmp, mapBmp, meta);

        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, bw, bh), new ImageOptions { Filter = ImageFilter.Nearest });
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = headroom is { } h ? new OutputColor { Curve = OutputCurve.Linear, Headroom = h } : default,
        };

        using var target = new GpuTarget(bw, bh, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        var gpuBytes = RenderF16Bytes(target, renderer, recorder, options);

        var cpuRenderer = new BitmapRenderer { MaxThreads = 1 };
        var cpuTarget = new WritableBitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        cpuRenderer.Render(cpuTarget, recorder, options);
        var cpuBmp = cpuTarget.ToBitmap();

        var gpuBmp = new Bitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, gpuBytes);
        var refPixels = headroom is { } hr ? GainMapReference.ApplyImage(image, hr) : null;
        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                AssertHalfClose(cpu.R, gpu.R, $"CPU vs GPU ({x},{y}) R");
                AssertHalfClose(cpu.G, gpu.G, $"CPU vs GPU ({x},{y}) G");
                AssertHalfClose(cpu.B, gpu.B, $"CPU vs GPU ({x},{y}) B");
                if (refPixels is not null && headroom is { } hrVal)
                {
                    var r = refPixels[y * bw + x];
                    var exp = OutputColorReference.Convert(r.R, r.G, r.B, 1.0, ColorPrimaries.Srgb, OutputCurve.Linear, ToneCurve.DefaultWhiteLevel, hrVal,
                        isPremultiplied: false, isOpaque: true, isHardwareSrgb: false, isUnsignedFloat: false);
                    AssertHalfClose(exp.R, gpu.R, $"Ref vs GPU ({x},{y}) R");
                    AssertHalfClose(exp.G, gpu.G, $"Ref vs GPU ({x},{y}) G");
                    AssertHalfClose(exp.B, gpu.B, $"Ref vs GPU ({x},{y}) B");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Opaque)]
    [DataRow(BitmapAlpha.Straight)]
    [DataRow(BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapAlpha.PremultipliedEncoded)]
    public void Vulkan_AllBaseAlphas_MatchCpu_AtLevel0AndHalved(BitmapAlpha alpha)
    {
        const int size = 16;
        var straightBytes = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var i = (y * size + x) * 4;
                straightBytes[i] = (byte)(60 + x * 12);
                straightBytes[i + 1] = (byte)(40 + y * 12);
                straightBytes[i + 2] = (byte)(180 - x * 6);
                straightBytes[i + 3] = alpha == BitmapAlpha.Opaque ? (byte)255 : (byte)(x < 4 ? 0 : x < 10 ? 128 : 255);
            }
        }
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight, straightBytes)
            .ConvertTo(BitmapFormat.Rgba8Srgb, alpha);
        var mapBmp = new Bitmap(new(size, size), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, size * size).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var rented = RendererPool.Rent(out var renderer);
        var cpuRenderer = new BitmapRenderer { MaxThreads = 1 };
        var options = new RenderOptions
        {
            Background = Color.FromLinear(0.2, 0.3, 0.4, 1.0),
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 },
        };

        foreach (var drawSize in new[] { size, size / 2 })
        {
            var rec = new PictureRecorder();
            rec.DrawImage(image, new(0, 0, drawSize, drawSize));

            using var target = new GpuTarget(drawSize, drawSize, format: PixelFormat.R16_G16_B16_A16_Float);
            var gpuBmp = new Bitmap(new(drawSize, drawSize), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, RenderF16Bytes(target, renderer, rec, options));
            var cpuTarget = new WritableBitmap(new(drawSize, drawSize), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            cpuRenderer.Render(cpuTarget, rec, options);
            var cpuBmp = cpuTarget.ToBitmap();

            for (var y = 0; y < drawSize; y++)
            {
                for (var x = 0; x < drawSize; x++)
                {
                    var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                    var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                    AssertHalfClose(cpu.R, gpu.R, $"{alpha} size={drawSize} ({x},{y}) R");
                    AssertHalfClose(cpu.G, gpu.G, $"{alpha} size={drawSize} ({x},{y}) G");
                    AssertHalfClose(cpu.B, gpu.B, $"{alpha} size={drawSize} ({x},{y}) B");
                }
            }
        }
    }

    [TestMethod]
    public void Vulkan_PremultipliedEncodedLowAlpha4Stops_MatchesCpu()
    {
        // Repro for Astra Finding 14: RGBA (32, 32, 32, 64) PremultipliedEncoded with white map and 4 stops gain
        // must match CPU without 8-bit premultiplied quantization error.
        var baseBytes = new byte[16 * 16 * 4];
        for (var i = 0; i < baseBytes.Length; i += 4)
        {
            baseBytes[i] = 32;
            baseBytes[i + 1] = 32;
            baseBytes[i + 2] = 32;
            baseBytes[i + 3] = 64;
        }
        var baseBmp = new Bitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.PremultipliedEncoded, baseBytes);
        var mapBmp = new Bitmap(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 256).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 4, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 4, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 4, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 16,
        });
        var rec = new PictureRecorder();
        rec.DrawImage(image, new(0, 0, 16, 16));
        var pic = rec.Finish();
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 16.0 } };

        using var target = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var gpu = RenderCenter(target, renderer, pic, 16.0);

        var cpuTarget = new WritableBitmap(new(16, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(cpuTarget, pic, options);
        var cpu = OutputColorReference.ReadRaw(cpuTarget.ToBitmap(), 8, 8);
        AssertHalfClose(cpu.R, gpu.R, "PremultipliedEncoded (32,32,32,64) 4-stop R");
    }

    [TestMethod]
    public void Vulkan_WindowMatchesWholeLevelBitForBit()
    {
        // 512x512 photo with 129x127 (odd!) gain map:
        // Renderer A has default 256 MB budget (whole texture); Renderer B has 2 MB budget (forces LargeImage windows!).
        const int size = 512;
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(size, size));
        var mapBmp = CreateMapBitmap(129, 127, threeChannel: true);
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 1.7, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 1.5, Gamma = 0.9, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
            Primaries = ColorPrimaries.DisplayP3,
        });

        using var wholeRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 256L << 20);
        using var windowRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 3.0 },
        };

        // Level 0 crop at an off-origin place (137, 89) -> 64x64 target: window vs whole level must match bit-for-bit!
        var recCrop = new PictureRecorder();
        recCrop.DrawImage(image, new(0, 0, 64, 64), new ImageOptions { Source = new(137, 89, 201, 153), Filter = ImageFilter.Nearest });

        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeBytes = RenderF16Bytes(target, wholeRenderer, recCrop, options);
        var windowBytes = RenderF16Bytes(target, windowRenderer, recCrop, options);
        Assert.IsTrue(windowRenderer.ImageCache.Pages.Any(static p => p.Window is not null), "Small budget should force LargeImage windows.");
        CollectionAssert.AreEqual(wholeBytes, windowBytes, "Level 0 window must match whole level bit-for-bit.");

        // Two different windows at level 1 (different corners, overlapping region) must match bit-for-bit in their overlap!
        using var winRenderer1 = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        using var winRenderer2 = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var recA = new PictureRecorder();
        recA.DrawImage(image, new(0, 0, 128, 128), new ImageOptions { Source = new(0, 0, 256, 256) }); // level 1 starting at (0,0)
        var recB = new PictureRecorder();
        recB.DrawImage(image, new(0, 0, 128, 128), new ImageOptions { Source = new(128, 128, 384, 384) }); // level 1 starting at (128,128)

        using var t128 = new GpuTarget(128, 128, format: PixelFormat.R16_G16_B16_A16_Float);
        var bytesA = RenderF16Bytes(t128, winRenderer1, recA, options);
        var bytesB = RenderF16Bytes(t128, winRenderer2, recB, options);

        // Compare interior overlap: pixels [64..120, 64..120] of A == [0..56, 0..56] of B!
        for (var y = 2; y < 56; y++)
        {
            for (var x = 2; x < 56; x++)
            {
                var offA = ((y + 64) * 128 + (x + 64)) * 8;
                var offB = (y * 128 + x) * 8;
                for (var b = 0; b < 8; b++)
                {
                    Assert.AreEqual(bytesA[offA + b], bytesB[offB + b], $"Overlap mismatch at ({x},{y}) byte {b}.");
                }
            }
        }
    }

    [TestMethod]
    public void Vulkan_WindowMatchesWholeLevelBitForBit_WhenMapLevelDiffersFromBaseLevel()
    {
        // 512x512 RgbaF16Linear base with exact binary-fraction values (so GPU and CPU linear halving match bit-for-bit)
        // and 128x128 (1/4) gain map:
        // - base L1 (256x256) uses map L0 (128x128) -> mapLevel (0) != baseLevel (1)
        // - base L2 (128x128) uses map L0 (128x128) -> mapLevel (0) != baseLevel (2)
        // - base L3 (64x64) uses map L1 (64x64) -> mapLevel (1) != baseLevel (3)
        const int size = 512;
        var baseHalfs = new Half[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var i = (y * size + x) * 4;
                // Values in 1/16 steps average cleanly in half float across 2x2 and 4x4 blocks.
                baseHalfs[i] = (Half)(((x >> 3) & 7) * 0.125f + 0.125f);
                baseHalfs[i + 1] = (Half)(((y >> 3) & 7) * 0.125f + 0.125f);
                baseHalfs[i + 2] = (Half)((((x + y) >> 4) & 3) * 0.25f + 0.125f);
                baseHalfs[i + 3] = (Half)1.0f;
            }
        }
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(baseHalfs.AsSpan()).ToArray());
        var mapBmp = CreateMapBitmap(128, 128, threeChannel: true);
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 1.5, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 1.25, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
            Primaries = ColorPrimaries.DisplayP3,
        });

        using var wholeRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 256L << 20);
        using var windowRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 3.0 },
        };

        // Level 1 (base L1 = 256x256, map L0 = 128x128): 128x128 draw of 256x256 source starting at (128, 64) with LinearMipmap.
        var recL1 = new PictureRecorder();
        recL1.DrawImage(image, new(0, 0, 128, 128), new ImageOptions { Source = new(128, 64, 384, 320), Filter = ImageFilter.LinearMipmap });
        using var t128 = new GpuTarget(128, 128, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL1 = RenderF16Bytes(t128, wholeRenderer, recL1, options);
        var winL1 = RenderF16Bytes(t128, windowRenderer, recL1, options);
        Assert.IsTrue(windowRenderer.ImageCache.Pages.Any(static p => p.Window is { IsSmallCopy: false, Level: 1 }), "Expected a level-1 window.");
        CollectionAssert.AreEqual(wholeL1, winL1, "Base L1 / Map L0 window must match whole level bit-for-bit.");

        // Level 2 (base L2 = 128x128, map L0 = 128x128): 64x64 draw of 256x256 source starting at (128, 128) with LinearMipmap.
        using var windowRenderer2 = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var recL2 = new PictureRecorder();
        recL2.DrawImage(image, new(0, 0, 64, 64), new ImageOptions { Source = new(128, 128, 384, 384), Filter = ImageFilter.LinearMipmap });
        using var t64 = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL2 = RenderF16Bytes(t64, wholeRenderer, recL2, options);
        var winL2 = RenderF16Bytes(t64, windowRenderer2, recL2, options);
        Assert.IsTrue(windowRenderer2.ImageCache.Pages.Any(static p => p.Window is { IsSmallCopy: false, Level: 2 }), "Expected a level-2 window.");
        CollectionAssert.AreEqual(wholeL2, winL2, "Base L2 / Map L0 window must match whole level bit-for-bit.");

        // Level 3 (base L3 = 64x64, map L1 = 64x64): 32x32 draw of 256x256 source starting at (128, 128) with LinearMipmap.
        using var windowRenderer3 = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var recL3 = new PictureRecorder();
        recL3.DrawImage(image, new(0, 0, 32, 32), new ImageOptions { Source = new(128, 128, 384, 384), Filter = ImageFilter.LinearMipmap });
        using var t32 = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL3 = RenderF16Bytes(t32, wholeRenderer, recL3, options);
        var winL3 = RenderF16Bytes(t32, windowRenderer3, recL3, options);
        Assert.IsTrue(windowRenderer3.ImageCache.Pages.Any(static p => p.Window is { IsSmallCopy: false, Level: 3 }), "Expected a level-3 window.");
        CollectionAssert.AreEqual(wholeL3, winL3, "Base L3 / Map L1 window must match whole level bit-for-bit.");
    }

    [TestMethod]
    public void Vulkan_MovingHeadroom_ZeroAllocAndReplayPreservesOldHeadroom()
    {
        var baseBmp = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(64, 64));
        var mapBmp = new Bitmap(new(32, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 1024).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var rec = new PictureRecorder();
        rec.DrawImage(image, new(0, 0, 32, 32));
        var pic = rec.Finish();

        using var target = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);

        // 1. Replay test: record cmdA (H=1.5) and keep it alive while recording & submitting cmdB (H=4.0).
        using var cmdA = GpuTarget.Device.CreateCommandBuffer();
        using var cmdB = GpuTarget.Device.CreateCommandBuffer();

        target.Record(cmdA, commands => renderer.Render(commands, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.5 } }));
        target.Record(cmdB, commands => renderer.Render(commands, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } }));

        // Submit B -> must show H=4.0!
        var pixB = ReadCenterF16(target, target.Submit<ulong>(cmdB));

        // Now submit A (recorded BEFORE B, still referencing the old headroom texture!) -> must show H=1.5!
        var pixA = ReadCenterF16(target, target.Submit<ulong>(cmdA));

        Assert.IsGreaterThan(pixA.R + 0.5, pixB.R, $"Replay of old command buffer was clobbered! A={pixA.R}, B={pixB.R}");

        // 2. Unchanged weight above AlternateHeadroom (H=5 -> H=6 -> H=8) reuses texture without creating new ones.
        cmdA.Reset();
        cmdB.Reset();
        var optH5 = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 5.0 } };
        var optH8 = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 8.0 } };
        var bytes5 = RenderF16Bytes(target, renderer, rec, optH5);
        var texCount5 = renderer.ImageCache.Pages.Sum(static p => p.Textures.Count);
        var bytes8 = RenderF16Bytes(target, renderer, rec, optH8);
        var texCount8 = renderer.ImageCache.Pages.Sum(static p => p.Textures.Count);
        Assert.AreEqual(texCount5, texCount8, "Weight above AlternateHeadroom should not allocate extra textures.");
        CollectionAssert.AreEqual(bytes5, bytes8);

        // 3. Steady-state moving headroom allocates zero managed memory.
        using var cmd = GpuTarget.Device.CreateCommandBuffer();
        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));

        void DrawFrames()
        {
            for (var i = 0; i < 15; i++)
            {
                cmd.Begin();
                renderer.Render(cmd, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.2 + i * 0.15 } });
                cmd.End();
                GpuTarget.Device.Submit(cmd);
                GpuTarget.Device.WaitForIdle();
                cmd.Reset();
            }
        }
    }

    [TestMethod]
    public void Vulkan_OwnedSourcesDropWhenSteadyAndRecreateWhenHeadroomMoves()
    {
        var baseBmp = new Bitmap(new(300, 300), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(300, 300));
        var mapBmp = new Bitmap(new(300, 300), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)200, 90000).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);

        var rec = new PictureRecorder();
        rec.DrawImage(image, new(0, 0, 64, 64));
        var pic = rec.Finish();
        var optH4 = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var first = RenderCenter(target, renderer, pic, 4.0);
        var appliedPage = renderer.ImageCache.Pages.Single(static p => p.IsGainMap);
        Assert.IsNotNull(appliedPage.GainMapSources, "Applied page should own its base and map sources after creation.");
        var bytesWithSources = renderer.ImageCache.Bytes;

        // Aging counts top-level frames (120), not sub-passes: after 65 frames sources must still be present.
        for (var i = 0; i < 65; i++)
        {
            var r = new PictureRecorder();
            r.Draw(pic);
            _ = RenderF16Bytes(target, renderer, r, optH4);
        }
        Assert.IsNotNull(appliedPage.GainMapSources, "Owned sources should still be kept at 65 top-level frames.");

        // After 125 frames total, sources age out and are dropped while the applied page stays.
        for (var i = 0; i < 60; i++)
        {
            var r = new PictureRecorder();
            r.Draw(pic);
            _ = RenderF16Bytes(target, renderer, r, optH4);
        }
        Assert.IsNull(appliedPage.GainMapSources, "Owned sources should be dropped once weight stays unchanged past sweep interval.");
        Assert.IsLessThan(bytesWithSources, renderer.ImageCache.Bytes);

        // Moving headroom later re-creates sources cleanly and renders the new headroom!
        var h2 = RenderCenter(target, renderer, pic, 2.0);
        Assert.IsNotNull(appliedPage.GainMapSources);
        Assert.IsLessThan(first.R - 0.2, h2.R);
    }

    [TestMethod]
    public void Vulkan_Containers_PictureImage_Plane_ImageSlot_DrawingSurface()
    {
        var baseBmp = new Bitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(16, 16));
        var mapBmp = new Bitmap(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 256).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var target = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);

        var recDirect = new PictureRecorder();
        recDirect.DrawImage(image, new(0, 0, 16, 16));
        var picDirect = recDirect.Finish();

        var directH2 = RenderCenter(target, renderer, picDirect, 2.0);
        var directH4 = RenderCenter(target, renderer, picDirect, 4.0);
        Assert.IsGreaterThan(directH2.R + 0.2, directH4.R);

        // 1. PictureImage with GainMapImage redraws on headroom change; plain PictureImage does not!
        var picImgGm = new PictureImage(picDirect, new(0, 0, 16, 16), new(16, 16));
        var recPlain = new PictureRecorder();
        recPlain.FillRect(new(0, 0, 16, 16), Colors.Coral);
        var picImgPlain = new PictureImage(recPlain.Finish(), new(0, 0, 16, 16), new(16, 16));

        var recPiGm = new PictureRecorder();
        recPiGm.DrawImage(picImgGm, new(0, 0, 16, 16));
        var outerGm = recPiGm.Finish();

        var recPiPlain = new PictureRecorder();
        recPiPlain.DrawImage(picImgPlain, new(0, 0, 16, 16));
        var outerPlain = recPiPlain.Finish();

        var piH2 = RenderCenter(target, renderer, outerGm, 2.0);
        Assert.AreEqual(1, renderer.PictureDraws);
        var piH4 = RenderCenter(target, renderer, outerGm, 4.0);
        Assert.AreEqual(1, renderer.PictureDraws);
        AssertHalfClose(directH2.R, piH2.R, "PictureImage H=2");
        AssertHalfClose(directH4.R, piH4.R, "PictureImage H=4");

        // Plain PictureImage: draws once at H=2, zero redraws when changing to H=4!
        _ = RenderCenter(target, renderer, outerPlain, 2.0);
        Assert.AreEqual(1, renderer.PictureDraws);
        _ = RenderCenter(target, renderer, outerPlain, 4.0);
        Assert.AreEqual(0, renderer.PictureDraws, "PictureImage without a gain map must not redraw when headroom changes.");

        // 2. Paged Plane with GainMapImage matches direct draw at same headroom!
        var recPlane = new PictureRecorder();
        using (recPlane.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            recPlane.DrawImage(image, new(0, 0, 16, 16));
        }
        var planeH4 = RenderCenter(target, renderer, recPlane.Finish(), 4.0);
        Assert.AreEqual(1, renderer.PlaneDraws);
        AssertHalfClose(directH4.R, planeH4.R, "Plane H=4");

        // 3. ImageSlot with GainMapImage matches direct draw!
        var slot = new ImageSlot(new(16, 16));
        slot.SetContent(image);
        var recSlot = new PictureRecorder();
        recSlot.DrawImage(slot, new(0, 0, 16, 16));
        var slotH4 = RenderCenter(target, renderer, recSlot.Finish(), 4.0);
        AssertHalfClose(directH4.R, slotH4.R, "ImageSlot H=4");

        // 4. DrawingSurface has no headroom -> always draws Base!
        using var surface = renderer.CreateSurface(new(16, 16));
        surface.Render(picDirect);
        var recSurf = new PictureRecorder();
        recSurf.DrawImage(surface.View, new(0, 0, 16, 16));
        var surfH4 = RenderCenter(target, renderer, recSurf.Finish(), 4.0);
        var baseOnly = RenderCenter(target, renderer, picDirect, null);
        AssertHalfClose(baseOnly.R, surfH4.R, "DrawingSurface shows Base");
    }

    [TestMethod]
    public void Vulkan_DisplayP3AndF16Bases_AdditiveZeroAlpha_AndImagePattern_MatchCpu()
    {
        using var rented = RendererPool.Rent(out var renderer);
        var cpuRenderer = new BitmapRenderer { MaxThreads = 1 };
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 },
        };

        // 1. Rgba8DisplayP3 base with Automatic primaries (applies gain in Display P3) and with Rec. 2020 primaries.
        var p3Base = new Bitmap(new(16, 16), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, CreateGradientBytes(16, 16));
        var map = CreateMapBitmap(8, 8, threeChannel: true);
        foreach (var primaries in new[] { ColorPrimaries.Automatic, ColorPrimaries.Rec2020 })
        {
            var gm = new GainMapImage(p3Base, map, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                Green = new() { MinStops = 0, MaxStops = 1.5, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                Blue = new() { MinStops = 0, MaxStops = 1.2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
                Primaries = primaries,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 16, 16), new ImageOptions { Filter = ImageFilter.Nearest });

            using var target = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float);
            var gpuBmp = new Bitmap(new(16, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, RenderF16Bytes(target, renderer, rec, options));
            var cpuTarget = new WritableBitmap(new(16, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            cpuRenderer.Render(cpuTarget, rec, options);
            var cpuBmp = cpuTarget.ToBitmap();
            for (var y = 0; y < 16; y++)
            {
                for (var x = 0; x < 16; x++)
                {
                    var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                    var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                    AssertHalfClose(cpu.R, gpu.R, $"P3 {primaries} ({x},{y}) R");
                    AssertHalfClose(cpu.G, gpu.G, $"P3 {primaries} ({x},{y}) G");
                    AssertHalfClose(cpu.B, gpu.B, $"P3 {primaries} ({x},{y}) B");
                }
            }
        }

        // 2. RgbaF16Linear PremultipliedLinear base with additive zero-alpha light (0.5, 0.25, 0.0, 0.0) over black:
        //    zero-alpha light is scaled by 2^(w*g) = 4 without adding BaseOffset/AlternateOffset.
        var halfs = new Half[16 * 16 * 4];
        for (var i = 0; i < halfs.Length; i += 4)
        {
            halfs[i] = (Half)0.5f;
            halfs[i + 1] = (Half)0.25f;
            halfs[i + 2] = (Half)0.0f;
            halfs[i + 3] = (Half)0.0f;
        }
        var f16Base = new Bitmap(new(16, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(halfs.AsSpan()).ToArray());
        var fullMap = new Bitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var f16Gm = new GainMapImage(f16Base, fullMap, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 0.5, AlternateOffset = 0.5 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 0.5, AlternateOffset = 0.5 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 0.5, AlternateOffset = 0.5 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var recF16 = new PictureRecorder();
        recF16.DrawImage(f16Gm, new(0, 0, 16, 16));
        using (var t16 = new GpuTarget(16, 16, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            var c = RenderCenter(t16, renderer, recF16.Finish(), 4.0);
            AssertHalfClose(2.0, c.R, "Additive zero-alpha R");
            AssertHalfClose(1.0, c.G, "Additive zero-alpha G");
            AssertHalfClose(0.0, c.B, "Additive zero-alpha B");
        }

        // 3. GainMapImage in an ImagePattern (tiled fill) matches CPU.
        var recPat = new PictureRecorder();
        recPat.FillRect(new(0, 0, 32, 32), new ImagePattern(new GainMapImage(p3Base, fullMap, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        })) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        using var t32 = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);
        var gpuPat = new Bitmap(new(32, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, RenderF16Bytes(t32, renderer, recPat, options));
        var cpuPatTarget = new WritableBitmap(new(32, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        cpuRenderer.Render(cpuPatTarget, recPat, options);
        var cpuPat = cpuPatTarget.ToBitmap();
        for (var y = 0; y < 32; y += 4)
        {
            for (var x = 0; x < 32; x += 4)
            {
                var g = OutputColorReference.ReadRaw(gpuPat, x, y);
                var c = OutputColorReference.ReadRaw(cpuPat, x, y);
                AssertHalfClose(c.R, g.R, $"Pattern ({x},{y}) R");
                AssertHalfClose(c.G, g.G, $"Pattern ({x},{y}) G");
                AssertHalfClose(c.B, g.B, $"Pattern ({x},{y}) B");
            }
        }
    }

    [TestMethod]
    public void Vulkan_Large12MpPhoto_UsesHalvedWindowsNotFullTexture()
    {
        // One 4000x3000 (12 MP) gain map photo with 1000x750 gray map:
        // Full R16F with levels (~128 MB) + full base (~64 MB) would be ~192 MB.
        // At 800x600 (scale 5 -> level 1 window: 2000x1500), applied + base + map stay < 60 MiB.
        // At 600x450 (scale 6.67 -> level 2 window: 1000x750), applied + base + map stay < 20 MiB.
        var baseBmp = new Bitmap(new(4000, 3000), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[4000 * 3000 * 4]);
        var mapBmp = new Bitmap(new(1000, 750), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[1000 * 750]);
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var rec800 = new PictureRecorder();
        rec800.DrawImage(image, new(0, 0, 800, 600));
        using (var target = new GpuTarget(800, 600, format: PixelFormat.R16_G16_B16_A16_Float))
        using (var renderer = new VulkanRenderer(GpuTarget.Device))
        {
            _ = RenderF16Bytes(target, renderer, rec800, options);
            var mib = (renderer.ImageCache.Bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture);
            Assert.IsLessThan(60L << 20, renderer.ImageCache.Bytes, $"Expected level-1 window memory (<60 MiB), got {mib} MiB.");
        }

        var rec600 = new PictureRecorder();
        rec600.DrawImage(image, new(0, 0, 600, 450));
        using (var target = new GpuTarget(600, 450, format: PixelFormat.R16_G16_B16_A16_Float))
        using (var renderer = new VulkanRenderer(GpuTarget.Device))
        {
            _ = RenderF16Bytes(target, renderer, rec600, options);
            var mib = (renderer.ImageCache.Bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture);
            Assert.IsLessThan(20L << 20, renderer.ImageCache.Bytes, $"Expected level-2 window memory (<20 MiB), got {mib} MiB.");
        }
    }

    [TestMethod]
    public void Vulkan_WindowGrowthFromOneLevelToThreeLevels_DoesNotThrow()
    {
        // Repro for Astra Finding 1: 2048x2048 gain map at 1:1 (1-level window) then 1280x1280 LinearMipmap (3-level window).
        var baseBmp = new Bitmap(new(2048, 2048), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[2048 * 2048 * 4]);
        var mapBmp = new Bitmap(new(512, 512), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 512 * 512).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var rec1 = new PictureRecorder();
        rec1.DrawImage(image, new(0, 0, 2048, 2048));
        using (var t1 = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            _ = RenderF16Bytes(t1, renderer, rec1, options);
        }

        var rec2 = new PictureRecorder();
        rec2.DrawImage(image, new(0, 0, 1280, 1280), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        using (var t2 = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            _ = RenderF16Bytes(t2, renderer, rec2, options);
        }
    }

    [TestMethod]
    public void Vulkan_LargeBaseInPattern_DoesNotThrowDuringUpload()
    {
        // Repro for Astra Finding 2: 512x512 RGBA8 base with 1 MiB budget, draw only gain map as ImagePattern.
        var baseBmp = new Bitmap(new(512, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(512, 512));
        var mapBmp = new Bitmap(new(128, 128), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 128 * 128).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 1L << 20);
        var rec = new PictureRecorder();
        rec.FillRect(new(0, 0, 64, 64), new ImagePattern(image) { TileX = ImageTile.Repeat, TileY = ImageTile.Repeat });
        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        var center = RenderCenter(target, renderer, rec.Finish(), 4.0);
        // At (32, 32) of 512x512 CreateGradientBytes: R = 40 + 32*200/511 = 52 -> Decode(52/255) * 4 = 0.1374.
        AssertHalfClose(ColorReference.Decode(52 / 255.0) * 4.0, center.R, "Large base pattern center R");
    }

    [TestMethod]
    public void Vulkan_PictureImageAt1xThenOuterFrameAtHalf_UsesPerLevelNotAddLevels()
    {
        // Repro for Astra Finding 3: white base + black/white checkerboard map (0..2 stops).
        // First draw 1:1 in a PictureImage, then at half size beside it in the same frame.
        const int size = 32;
        var baseBytes = Enumerable.Repeat((byte)255, size * size * 4).ToArray();
        var mapBytes = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                mapBytes[y * size + x] = ((x + y) & 1) == 0 ? (byte)0 : (byte)255;
            }
        }
        var image = new GainMapImage(
            new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, baseBytes),
            new Bitmap(new(size, size), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes),
            new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });

        var innerRec = new PictureRecorder();
        innerRec.DrawImage(image, new(0, 0, size, size));
        var picImg = new PictureImage(innerRec.Finish(), new(0, 0, size, size), new(size, size));

        var outerRec = new PictureRecorder();
        outerRec.DrawImage(picImg, new(0, 0, size, size));
        outerRec.DrawImage(image, new(size, 0, size + size / 2, size / 2));

        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var target = new GpuTarget(size * 2, size, format: PixelFormat.R16_G16_B16_A16_Float);
        var bytes = RenderF16Bytes(target, renderer, outerRec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
        var bmp = new Bitmap(new(size * 2, size), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
        var halfPixel = OutputColorReference.ReadRaw(bmp, size + size / 4, size / 4);
        // Per-level raw halving averages map to 128/255 -> 2^(2*128/255) = 2.0054; AddLevels on applied HDR gives 2.5.
        Assert.IsLessThan(2.1, halfPixel.R, $"Expected ~2.005 from per-level gain map, not ~2.5 from AddLevels; got {halfPixel.R}.");
        Assert.IsGreaterThan(1.9, halfPixel.R, $"Expected ~2.005 from per-level gain map; got {halfPixel.R}.");
    }

    [TestMethod]
    public void Vulkan_TableGrowthOnFirstGainMapDraw_KeepsPerLevelMipmaps()
    {
        // Repro for Astra Finding 4: fill ImageCache._images with 1..20 bitmaps before a first-use gain map needing smaller levels,
        // so one of the counts hits exact table capacity and would lose HasLevels if a ref were held across growth.
        const int size = 32;
        var baseBytes = Enumerable.Repeat((byte)255, size * size * 4).ToArray();
        var mapBytes = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                mapBytes[y * size + x] = ((x + y) & 1) == 0 ? (byte)0 : (byte)255;
            }
        }
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        };
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };
        using var target = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);

        for (var fillerCount = 1; fillerCount <= 20; fillerCount++)
        {
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            var rec = new PictureRecorder();
            for (var i = 0; i < fillerCount; i++)
            {
                var filler = new Bitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[4 * 4 * 4]);
                rec.DrawImage(filler, new(0, 0, 4, 4));
            }
            var gm = new GainMapImage(
                new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, baseBytes),
                new Bitmap(new(size, size), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes),
                meta);
            rec.DrawImage(gm, new(0, 0, size / 2, size / 2));

            var bytes = RenderF16Bytes(target, renderer, rec, options);
            var bmp = new Bitmap(new(32, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            var px = OutputColorReference.ReadRaw(bmp, size / 4, size / 4);
            Assert.IsLessThan(2.1, px.R, $"fillerCount={fillerCount}: expected ~2.005, not ~2.5 from AddLevels; got {px.R}.");
        }
    }

    [TestMethod]
    public void Vulkan_ImageAndPattern_MatchAtLevel0_ForOddLargerMap1025x512()
    {
        // Repro for Astra Finding 5a: 512x512 uniform base with 1025x512 gray map (repeating columns 0, 0, 255, 255).
        // Image (windowed under 2 MiB budget) and pattern (whole texture under 256 MiB budget) must produce the exact same pixels at level 0.
        const int bw = 512, bh = 512, mw = 1025, mh = 512;
        var baseBmp = new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, bw * bh * 4).ToArray());
        var mapBytes = new byte[mw * mh];
        for (var y = 0; y < mh; y++)
        {
            for (var x = 0; x < mw; x++)
            {
                mapBytes[y * mw + x] = (x & 3) < 2 ? (byte)0 : (byte)255;
            }
        }
        var mapBmp = new Bitmap(new(mw, mh), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };
        using var target = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);

        using var wholeRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 256L << 20);
        using var windowRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);

        var recPattern = new PictureRecorder();
        recPattern.FillRect(new(0, 0, 32, 32), new ImagePattern(gm) { Filter = ImageFilter.Nearest });
        var recImage = new PictureRecorder();
        recImage.DrawImage(gm, new(0, 0, 32, 32), new ImageOptions { Source = new(0, 0, 32, 32), Filter = ImageFilter.Nearest });

        var patternBytes = RenderF16Bytes(target, wholeRenderer, recPattern, options);
        var imageBytes = RenderF16Bytes(target, windowRenderer, recImage, options);
        Assert.IsTrue(windowRenderer.ImageCache.Pages.Any(static p => p.Window is not null), "Expected windowed draw.");
        CollectionAssert.AreEqual(patternBytes, imageBytes, "Whole pattern and windowed image must match bit-for-bit for 1025x512 map.");
    }

    [TestMethod]
    public void Vulkan_MapOfOneThird_WindowsAtSeveralPlacesMatchWholeLevel()
    {
        // Map of 1/3 (1536x1536 base, 512x512 3-channel map): windows at distinct origins and scrolling strips on all 4 sides must match whole level bit-for-bit.
        const int size = 1536;
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(size, size));
        var mapBmp = CreateMapBitmap(512, 512, threeChannel: true);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.1, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 1.7, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 1.5, Gamma = 0.9, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
            Primaries = ColorPrimaries.DisplayP3,
        });

        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 3.0 } };
        using var wholeRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 512L << 20);
        using var target = new GpuTarget(48, 48, format: PixelFormat.R16_G16_B16_A16_Float);

        // 1. Distinct window origins across the image.
        var origins = new HashSet<Point32>();
        using (var windowRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20))
        {
            foreach (var (ox, oy) in new[] { (0, 0), (1100, 120), (120, 1100), (1488, 1488) })
            {
                var rec = new PictureRecorder();
                rec.DrawImage(gm, new(0, 0, 48, 48), new ImageOptions { Source = new(ox, oy, ox + 48, oy + 48), Filter = ImageFilter.Nearest });
                var whole = RenderF16Bytes(target, wholeRenderer, rec, options);
                var win = RenderF16Bytes(target, windowRenderer, rec, options);
                var activeWindow = windowRenderer.ImageCache.Pages.LastOrDefault(p => p.Window is { IsSmallCopy: false } && windowRenderer.ImageCache.IsInFrame(p));
                Assert.IsNotNull(activeWindow, $"Expected windowed draw at ({ox},{oy}).");
                origins.Add(new(activeWindow.Window!.Area.Left, activeWindow.Window!.Area.Top));
                CollectionAssert.AreEqual(whole, win, $"1/3 map window at ({ox},{oy}) must match whole level bit-for-bit.");
            }
        }
        Assert.IsGreaterThanOrEqualTo(3, origins.Count, $"Expected distinct window origins, got {origins.Count}.");

        // 2. Scroll within one window in one renderer so WrittenArea genuinely grows on top, left, right, and bottom strips.
        // At level 2 (1:4), a 4800x4800 source draw into 1200x1200 gets window [0, 0, 7200, 7200] and initial margin ~755 px,
        // leaving ~448 px unwritten on every side for the four directional scroll steps to fill via strip dispatches.
        const int scrollBaseSize = 7200;
        const int scrollMapSize = 2400; // exact 1/3 map
        var scrollBaseBytes = new byte[scrollBaseSize * scrollBaseSize];
        for (var y = 0; y < scrollBaseSize; y++)
        {
            var row = scrollBaseBytes.AsSpan(y * scrollBaseSize, scrollBaseSize);
            var yVal = (byte)(60 + y * 140 / scrollBaseSize);
            for (var x = 0; x < scrollBaseSize; x++)
            {
                row[x] = (byte)((yVal + x * 55 / scrollBaseSize) & 0xFF);
            }
        }
        var scrollMapBytes = new byte[scrollMapSize * scrollMapSize];
        for (var y = 0; y < scrollMapSize; y++)
        {
            var row = scrollMapBytes.AsSpan(y * scrollMapSize, scrollMapSize);
            var yVal = (byte)(y * 255 / scrollMapSize);
            for (var x = 0; x < scrollMapSize; x++)
            {
                row[x] = (byte)((yVal + x * 255 / scrollMapSize) / 2);
            }
        }
        var scrollGm = new GainMapImage(
            new Bitmap(new(scrollBaseSize, scrollBaseSize), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, scrollBaseBytes),
            new Bitmap(new(scrollMapSize, scrollMapSize), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, scrollMapBytes),
            new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });

        using (var scrollTarget = new GpuTarget(1200, 1200, format: PixelFormat.R16_G16_B16_A16_Float))
        using (var scrollRenderer = new VulkanRenderer(GpuTarget.Device))
        {
            var cpuRenderer = new BitmapRenderer { MaxThreads = 1 };
            var cpuTarget = new WritableBitmap(new(1200, 1200), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var scrollSteps = new (string Side, Rect32 Source, Rect32 CheckStrip)[]
            {
                ("center", new(1200, 1200, 6000, 6000), new(0, 600, 1200, 601)),
                ("top", new(1200, 0, 6000, 4800), new(0, 16, 1200, 17)),
                ("left", new(0, 1200, 4800, 6000), new(16, 0, 17, 1200)),
                ("right", new(2400, 1200, 7200, 6000), new(1184, 0, 1185, 1200)),
                ("bottom", new(1200, 2400, 6000, 7200), new(0, 1184, 1200, 1185)),
            };
            ImagePage? sharedWindowPage = null;
            Rect32 prevWritten = default;
            var grewTop = false;
            var grewLeft = false;
            var grewRight = false;
            var grewBottom = false;
            foreach (var (side, src, checkStrip) in scrollSteps)
            {
                var rec = new PictureRecorder();
                rec.DrawImage(scrollGm, new(0, 0, 1200, 1200), new ImageOptions { Source = src, Filter = ImageFilter.LinearMipmap });
                var pic = rec.Finish();
                var gpuPixels = scrollTarget.Draw<ulong>(c => scrollRenderer.Render(c, scrollTarget.Framebuffer, pic, options));
                var activeWindow = scrollRenderer.ImageCache.Pages.Single(p => p.Window is { IsSmallCopy: false } && scrollRenderer.ImageCache.IsInFrame(p));
                var written = activeWindow.Texture!.WrittenArea;
                if (sharedWindowPage is null)
                {
                    sharedWindowPage = activeWindow;
                    Assert.IsGreaterThan(0, written.Top, $"Initial WrittenArea {written} must leave unwritten top margin.");
                    Assert.IsGreaterThan(0, written.Left, $"Initial WrittenArea {written} must leave unwritten left margin.");
                    Assert.IsLessThan(scrollBaseSize, written.Right, $"Initial WrittenArea {written} must leave unwritten right margin.");
                    Assert.IsLessThan(scrollBaseSize, written.Bottom, $"Initial WrittenArea {written} must leave unwritten bottom margin.");
                }
                else
                {
                    Assert.AreSame(sharedWindowPage, activeWindow, $"Scroll step {side} must reuse the same window.");
                    if (written.Top < prevWritten.Top) grewTop = true;
                    if (written.Left < prevWritten.Left) grewLeft = true;
                    if (written.Right > prevWritten.Right) grewRight = true;
                    if (written.Bottom > prevWritten.Bottom) grewBottom = true;
                }
                prevWritten = written;

                // Render only the checked row/column on CPU so the test compares all 1,200 pixels across the strip (including both ends) quickly even without SIMD.
                cpuRenderer.Render(cpuTarget, pic, options with { Area = PixelArea.Empty.Union(checkStrip) });
                var cpuBmp = cpuTarget.ToBitmap();
                var gpuBmp = new Bitmap(new(1200, 1200), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());
                for (var y = checkStrip.Top; y < checkStrip.Bottom; y++)
                {
                    for (var x = checkStrip.Left; x < checkStrip.Right; x++)
                    {
                        var cpuVal = OutputColorReference.ReadRaw(cpuBmp, x, y);
                        var gpuVal = OutputColorReference.ReadRaw(gpuBmp, x, y);
                        AssertHalfClose(cpuVal.R, gpuVal.R, $"1/3 map scroll {side} strip at ({x},{y})");
                    }
                }
            }
            Assert.IsTrue(grewTop && grewLeft && grewRight && grewBottom,
                $"Expected WrittenArea to grow on all four sides: top={grewTop} left={grewLeft} right={grewRight} bottom={grewBottom}.");
        }
    }

    [TestMethod]
    public void Vulkan_HugeWidthAbove65535_OversizedMap_AndNarrowCrop()
    {
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        // 1. Repro for Astra Finding 6: 65,536x1 and 65,537x1 base with 2x1 [0, 255] map.
        foreach (var hugeWidth in new[] { 65536, 65537 })
        {
            var baseBmp = new Bitmap(new(hugeWidth, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, hugeWidth * 4).ToArray());
            var mapBmp = new Bitmap(new(2, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [0, 255]);
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 8, 1), new ImageOptions { Source = new(0, 0, 8, 1), Filter = ImageFilter.Nearest });
            using var renderer = new VulkanRenderer(GpuTarget.Device);
            using var target = new GpuTarget(8, 1, format: PixelFormat.R16_G16_B16_A16_Float);
            var bytes = RenderF16Bytes(target, renderer, rec, options);
            var bmp = new Bitmap(new(8, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            AssertHalfClose(1.0, OutputColorReference.ReadRaw(bmp, 0, 0).R, $"Huge width {hugeWidth} pixel 0 R");
            AssertHalfClose(1.0, OutputColorReference.ReadRaw(bmp, 4, 0).R, $"Huge width {hugeWidth} pixel 4 R");
        }

        // 2. Repro for Astra Finding 8: 64x64 base with 32,768x1 map on maxImageSize: 16384.
        {
            var baseBmp = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64 * 64 * 4).ToArray());
            var mapBmp = new Bitmap(new(32768, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 32768).ToArray());
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 64, 64));
            using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: 16384);
            using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
            AssertHalfClose(4.0, RenderCenter(target, renderer, rec.Finish(), 4.0).R, "Oversized 32768x1 map with 64x64 base");
        }

        // 3. Repro for Astra Finding 7: 512x2 uniform base, 512x2 map with row 0 = 0 and row 1 = 255, maxImageSize = 256.
        {
            var baseBmp = new Bitmap(new(512, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 512 * 2 * 4).ToArray());
            var mapBytes = new byte[512 * 2];
            mapBytes.AsSpan(512, 512).Fill(255);
            var mapBmp = new Bitmap(new(512, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes);
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });

            using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 256L << 10, maxImageSize: 256);
            using var target = new GpuTarget(4, 4, format: PixelFormat.R16_G16_B16_A16_Float);

            var recRow0 = new PictureRecorder();
            recRow0.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { Source = new(0, 0, 512, 1), Filter = ImageFilter.Nearest });
            AssertHalfClose(1.0, RenderCenter(target, renderer, recRow0.Finish(), 4.0).R, "Crop row 0 (map=0) must stay 1.0");

            var recRow1 = new PictureRecorder();
            recRow1.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { Source = new(0, 1, 512, 2), Filter = ImageFilter.Nearest });
            AssertHalfClose(4.0, RenderCenter(target, renderer, recRow1.Finish(), 4.0).R, "Crop row 1 (map=255) must reach 4.0");
        }
    }

    [TestMethod]
    public void Vulkan_LargeOddBitmapOver16384_MatchesCpu()
    {
        // Odd bitmap longer than 16,384 pixels (16,387 x 5) with odd 1/4 map (4,097 x 3) drawn shrunk 4x:
        // CPU PartialLevels and Vulkan LargeImage window both use 2^L squares and must match across left, middle, right.
        const int bw = 16387, bh = 5, mw = 4097, mh = 3;
        var baseBytes = Enumerable.Repeat((byte)255, bw * bh * 4).ToArray();
        var mapBytes = new byte[mw * mh];
        for (var y = 0; y < mh; y++)
        {
            for (var x = 0; x < mw; x++)
            {
                mapBytes[y * mw + x] = (byte)(x * 255 / (mw - 1));
            }
        }
        var gm = new GainMapImage(
            new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, baseBytes),
            new Bitmap(new(mw, mh), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes),
            new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });

        const int tw = 512, th = 2;
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, tw, th));
        var pic = rec.Finish();
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var cpuTarget = new WritableBitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(cpuTarget, pic, options);
        var cpuBmp = cpuTarget.ToBitmap();

        using var gpuTarget = new GpuTarget(tw, th, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var gpuRec = new PictureRecorder();
        gpuRec.Draw(pic);
        var gpuBmp = new Bitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, RenderF16Bytes(gpuTarget, renderer, gpuRec, options));

        for (var x = 4; x < tw - 4; x += 16)
        {
            var cpu = OutputColorReference.ReadRaw(cpuBmp, x, 0);
            var gpu = OutputColorReference.ReadRaw(gpuBmp, x, 0);
            AssertHalfClose(cpu.R, gpu.R, $"Odd >16384 CPU vs GPU x={x}");
        }
    }

    [TestMethod]
    public void Vulkan_CollectedGainMap_LeavesNoBytesAfterSweep()
    {
        // Repro for Astra Finding 12: once a GainMapImage is collected, 120 empty frames below budget must reclaim all bytes.
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        using var target = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);
        var weak = DrawOnceAndDrop(target, renderer);
        Assert.IsGreaterThan(0L, renderer.ImageCache.Bytes);

        for (var i = 0; i < 6 && weak.IsAlive; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(weak.IsAlive, "GainMapImage should be collectible.");

        var empty = new PictureRecorder();
        var options = new RenderOptions { Background = Colors.Black };
        for (var i = 0; i < 125; i++)
        {
            _ = RenderF16Bytes(target, renderer, empty, options);
        }
        Assert.AreEqual(0L, renderer.ImageCache.Bytes, "Collected gain map must leave no cached bytes after sweep.");

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference DrawOnceAndDrop(GpuTarget t, VulkanRenderer r)
        {
            var baseBmp = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(64, 64));
            var mapBmp = new Bitmap(new(32, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 1024).ToArray());
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 32, 32));
            _ = RenderF16Bytes(t, r, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
            return new(gm);
        }
    }

    [TestMethod]
    public void Vulkan_MovingHeadroomUnder2MiBBudget_CreatesNoTextureAfterWarmup()
    {
        // Repro for Astra Finding 13: 512x512 photo at full size under a 2 MiB budget, varying headroom every frame,
        // must not evict and recreate its sources every frame.
        var baseBmp = new Bitmap(new(512, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(512, 512));
        var mapBmp = new Bitmap(new(128, 128), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 128 * 128).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 512, 512));
        var pic = rec.Finish();
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);

        // Warm up for 4 frames so applied textures + sources are allocated.
        for (var i = 0; i < 4; i++)
        {
            _ = RenderCenter(target, renderer, pic, 1.5 + i * 0.4);
        }

        var created = 0;
        renderer.ImageStore.TextureCreated = _ => created++;
        for (var i = 0; i < 6; i++)
        {
            _ = RenderCenter(target, renderer, pic, 1.3 + i * 0.45);
        }
        Assert.AreEqual(0, created, $"Expected no new textures while headroom moves after warmup, got {created}.");
    }

    private static (double R, double G, double B, double A) RenderCenter(GpuTarget target, VulkanRenderer renderer, Picture picture, double? headroom)
    {
        var rec = new PictureRecorder();
        rec.Draw(picture);
        var options = new RenderOptions
        {
            Background = Colors.Black,
            Output = headroom is { } h ? new OutputColor { Curve = OutputCurve.Linear, Headroom = h } : default,
        };
        var bytes = RenderF16Bytes(target, renderer, rec, options);
        var bmp = new Bitmap(new((int)target.Framebuffer.Width, (int)target.Framebuffer.Height), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
        return OutputColorReference.ReadRaw(bmp, bmp.Width / 2, bmp.Height / 2);
    }

    private static (double R, double G, double B, double A) ReadCenterF16(GpuTarget target, ulong[] pixels)
    {
        var bytes = MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
        var bmp = new Bitmap(new((int)target.Framebuffer.Width, (int)target.Framebuffer.Height), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
        return OutputColorReference.ReadRaw(bmp, bmp.Width / 2, bmp.Height / 2);
    }

    private static byte[] RenderF16Bytes(GpuTarget target, VulkanRenderer renderer, PictureRecorder recorder, in RenderOptions options)
    {
        var opt = options;
        var pixels = target.Draw<ulong>(commands => renderer.Render(commands, target.Framebuffer, recorder, opt));
        return MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
    }

    private static byte[] CreateGradientBytes(int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width + x) * 4;
                bytes[i] = (byte)(40 + x * 200 / Math.Max(1, width - 1));
                bytes[i + 1] = (byte)(30 + y * 210 / Math.Max(1, height - 1));
                bytes[i + 2] = (byte)(220 - (x + y) * 160 / Math.Max(1, width + height - 2));
                bytes[i + 3] = 255;
            }
        }
        return bytes;
    }

    private static Bitmap CreateMapBitmap(int width, int height, bool threeChannel)
    {
        if (!threeChannel)
        {
            var bytes = new byte[width * height];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    bytes[y * width + x] = (byte)((x * 255 / Math.Max(1, width - 1) + y * 255 / Math.Max(1, height - 1)) / 2);
                }
            }
            return new Bitmap(new(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, bytes);
        }
        else
        {
            var bytes = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var i = (y * width + x) * 4;
                    bytes[i] = (byte)(x * 255 / Math.Max(1, width - 1));
                    bytes[i + 1] = (byte)(y * 255 / Math.Max(1, height - 1));
                    bytes[i + 2] = (byte)(255 - bytes[i] / 2);
                    bytes[i + 3] = 255;
                }
            }
            return new Bitmap(new(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, bytes);
        }
    }

    [TestMethod]
    public void Vulkan_OddBase2049x1024_With1536x768StripedMap_MatchesCpuAtLevel3()
    {
        // Regression for Astra R2 Finding 1: CPU and Vulkan must select the same map level for odd-sized bases despite different small-copy start levels.
        const int bw = 2049, bh = 1024, mw = 1536, mh = 768;
        var baseBmp = new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, bw * bh * 4).ToArray());
        var mapBytes = new byte[mw * mh];
        for (var y = 0; y < mh; y++)
        {
            for (var x = 0; x < mw; x++)
            {
                mapBytes[y * mw + x] = ((x >> 2) & 1) == 0 ? (byte)0 : (byte)255;
            }
        }
        var mapBmp = new Bitmap(new(mw, mh), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        const int tw = 181, th = 91;
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, tw, th), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        var pic = rec.Finish();
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var cpuTarget = new WritableBitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(cpuTarget, pic, options);
        var cpuBmp = cpuTarget.ToBitmap();

        using var gpuTarget = new GpuTarget(tw, th, format: PixelFormat.R16_G16_B16_A16_Float);

        // 1. Default budget: Vulkan uses a small copy starting at level 2 (513x256) while CPU starts at level 0 (2049x1024).
        // Both must still choose MapLevel 2 at base level 3, preserving the 4-column stripes instead of averaging them to gray.
        using (var smallCopyRenderer = new VulkanRenderer(GpuTarget.Device))
        {
            var gpuPixels = gpuTarget.Draw<ulong>(c => smallCopyRenderer.Render(c, gpuTarget.Framebuffer, pic, options));
            var gpuBmp = new Bitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());
            var smallCopyPage = smallCopyRenderer.ImageCache.Pages.Single(static p => p.Window is { IsSmallCopy: true });
            Assert.AreEqual(2, smallCopyPage.GainMapSources!.Maps[1]!.MapLevel, "Vulkan small-copy mip 1 (base level 3) must select map level 2.");

            var cpuMin = double.PositiveInfinity;
            var cpuMax = double.NegativeInfinity;
            var gpuMin = double.PositiveInfinity;
            var gpuMax = double.NegativeInfinity;
            for (var x = 10; x < tw - 10; x++)
            {
                var cpu = OutputColorReference.ReadRaw(cpuBmp, x, th / 2).R;
                var gpu = OutputColorReference.ReadRaw(gpuBmp, x, th / 2).R;
                cpuMin = Math.Min(cpuMin, cpu);
                cpuMax = Math.Max(cpuMax, cpu);
                gpuMin = Math.Min(gpuMin, gpu);
                gpuMax = Math.Max(gpuMax, gpu);
            }
            Assert.IsGreaterThan(1.0, cpuMax - cpuMin, $"Expected distinct CPU stripe contrast at map level 2, got min={cpuMin} max={cpuMax}.");
            Assert.IsGreaterThan(1.0, gpuMax - gpuMin, $"Expected distinct Vulkan stripe contrast at map level 2, got min={gpuMin} max={gpuMax}.");
        }

        // 2. Whole-image budget (same level-0 start on both renderers): CPU and Vulkan match tightly pixel-for-pixel.
        using (var wholeRenderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 512L << 20))
        {
            var gpuPixels = gpuTarget.Draw<ulong>(c => wholeRenderer.Render(c, gpuTarget.Framebuffer, pic, options));
            var gpuBmp = new Bitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());
            for (var x = 10; x < tw - 10; x++)
            {
                var cpu = OutputColorReference.ReadRaw(cpuBmp, x, th / 2);
                var gpu = OutputColorReference.ReadRaw(gpuBmp, x, th / 2);
                // Derived bound: both renderers read the same levels 3 and 4; GPU 8-bit texture-unit place (<= 3.0 / 256) + 8-bit level fraction (<= 2.0 / 256) <= 0.0195.
                AssertHalfClose(cpu.R, gpu.R, $"2049x1024 whole striped map ({x},{th / 2})", extraTol: 0.02);
            }
        }

        // 3. Same 2049x1024 photo with wide smooth stripes (96 map columns per half-cycle ~= 11 target px):
        // small copy must align pixel-for-pixel with CPU all the way to the right end.
        var wideMapBytes = new byte[mw * mh];
        for (var x = 0; x < mw; x++)
        {
            var v = (byte)Math.Round(127.5 - 127.5 * Math.Cos((x + 0.5) * 2.0 * Math.PI / 192.0));
            for (var y = 0; y < mh; y++)
            {
                wideMapBytes[y * mw + x] = v;
            }
        }
        var wideGm = new GainMapImage(baseBmp, new Bitmap(new(mw, mh), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, wideMapBytes), new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var wideRec = new PictureRecorder();
        wideRec.DrawImage(wideGm, new(0, 0, tw, th), new ImageOptions { Filter = ImageFilter.LinearMipmap });
        var widePic = wideRec.Finish();

        var wideCpuTarget = new WritableBitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(wideCpuTarget, widePic, options);
        var wideCpuBmp = wideCpuTarget.ToBitmap();

        using (var smallCopyRenderer = new VulkanRenderer(GpuTarget.Device))
        {
            var gpuPixels = gpuTarget.Draw<ulong>(c => smallCopyRenderer.Render(c, gpuTarget.Framebuffer, widePic, options));
            var wideGpuBmp = new Bitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());
            Assert.IsTrue(smallCopyRenderer.ImageCache.Pages.Any(static p => p.Window is { IsSmallCopy: true }));
            for (var x = 0; x < tw; x++)
            {
                var cpu = OutputColorReference.ReadRaw(wideCpuBmp, x, th / 2);
                var gpu = OutputColorReference.ReadRaw(wideGpuBmp, x, th / 2);
                // Derived bound: linear interpolation between the shifted 8.0039 and 8.0156 grids gives <= (h^2/8)*max|f''| = 0.0134, plus <= 0.011 map byte rounding.
                AssertHalfClose(cpu.R, gpu.R, $"2049x1024 wide-stripe small copy ({x},{th / 2})", extraTol: 0.025);
            }
        }
    }

    [TestMethod]
    public void Vulkan_MaxImageSizeLimit_CapsMapTexturesAndDraws12000x16With18000x16()
    {
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        // 1. Small maxImageSize (2048): 1600x32 base with 2400x32 map (1.5x) must never allocate a map texture > 2048.
        {
            const int maxSize = 2048;
            var baseBmp = new Bitmap(new(1600, 32), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 1600 * 32 * 4).ToArray());
            var mapBmp = new Bitmap(new(2400, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 2400 * 32).ToArray());
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 32, 32), new ImageOptions { Source = new(0, 0, 32, 32), Filter = ImageFilter.Nearest });
            rec.FillRect(new(32, 0, 64, 32), new ImagePattern(gm) { Filter = ImageFilter.Nearest });

            using var target = new GpuTarget(64, 32, format: PixelFormat.R16_G16_B16_A16_Float);
            using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: maxSize);
            var bytes = RenderF16Bytes(target, renderer, rec, options);
            Assert.AreEqual(0, renderer.ImageCache.FailedImages);
            foreach (var page in renderer.ImageCache.Pages)
            {
                Assert.IsLessThanOrEqualTo(maxSize, Math.Max(page.Size.Width, page.Size.Height));
                if (page.GainMapSources is { } sources)
                {
                    foreach (var map in sources.Maps)
                    {
                        if (map is not null)
                        {
                            Assert.IsLessThanOrEqualTo(maxSize, Math.Max(map.Size.Width, map.Size.Height), $"Map texture {map.Size} exceeded maxImageSize {maxSize}.");
                        }
                    }
                }
            }
            var bmp = new Bitmap(new(64, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, 16, 16).R, "1600x32 draw under maxImageSize=2048");
            AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, 48, 16).R, "1600x32 pattern under maxImageSize=2048");
        }

        // 2. 12000x16 base with 18000x16 map (1.5x) on a 16384 texture limit must draw cleanly without failing.
        {
            const int maxSize = 16384;
            var baseBmp = new Bitmap(new(12000, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 12000 * 16 * 4).ToArray());
            var mapBmp = new Bitmap(new(18000, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 18000 * 16).ToArray());
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 16, 16), new ImageOptions { Source = new(0, 0, 16, 16), Filter = ImageFilter.Nearest });
            rec.FillRect(new(16, 0, 32, 16), new ImagePattern(gm) { Filter = ImageFilter.Nearest });

            using var target = new GpuTarget(32, 16, format: PixelFormat.R16_G16_B16_A16_Float);
            using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageSize: maxSize);
            var bytes = RenderF16Bytes(target, renderer, rec, options);
            Assert.AreEqual(0, renderer.ImageCache.FailedImages);
            foreach (var page in renderer.ImageCache.Pages)
            {
                if (page.GainMapSources is { } sources)
                {
                    foreach (var map in sources.Maps)
                    {
                        if (map is not null)
                        {
                            Assert.IsLessThanOrEqualTo(maxSize, Math.Max(map.Size.Width, map.Size.Height));
                        }
                    }
                }
            }
            var bmp = new Bitmap(new(32, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, 8, 8).R, "12000x16 draw with 18000x16 map");
            AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, 24, 8).R, "12000x16 pattern with 18000x16 map");
        }
    }

    [TestMethod]
    public void Vulkan_LivePictureBeforeMovingHeadroomWindowUnder2MiBBudget_CreatesNoTextureAfterWarmup()
    {
        const int size = 512;
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(size, size));
        var mapBmp = CreateMapBitmap(size / 4, size / 4, threeChannel: false);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var wb = new WritableBitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var picRec = new PictureRecorder();
        picRec.DrawImage(wb, new(0, 0, 64, 64));
        var livePic = new PictureImage(picRec.Finish(), new(0, 0, 64, 64), new(64, 64));

        var mainRec = new PictureRecorder();
        mainRec.DrawImage(livePic, new(0, 0, 64, 64));
        mainRec.DrawImage(gm, new(64, 0, 128, 64), new ImageOptions { Source = new(0, 0, 64, 64), Filter = ImageFilter.Nearest });
        var mainPic = mainRec.Finish();

        using var target = new GpuTarget(128, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var created = 0;
        renderer.ImageStore.TextureCreated += _ => created++;

        for (var i = 0; i < 6; i++)
        {
            using (var w = wb.LockWrite())
            {
                w.GetRow(0).Fill((byte)(i * 20));
            }
            var opt = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.5 + i * 0.2 } };
            target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, mainPic, opt));
        }

        created = 0;
        for (var i = 0; i < 10; i++)
        {
            using (var w = wb.LockWrite())
            {
                w.GetRow(0).Fill((byte)(100 + i * 15));
            }
            var opt = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 + i * 0.15 } };
            target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, mainPic, opt));
        }
        Assert.AreEqual(0, created, "Live PictureImage before moving-headroom window must not cause texture eviction/recreation.");
    }

    [TestMethod]
    public void Vulkan_FailedSmallCopyUpload_DoesNotOrphanWholeImagePage()
    {
        const int size = 512;
        var baseBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(size, size));
        var mapBmp = CreateMapBitmap(128, 128, threeChannel: false);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var cache = new ImageCache(maxTextureSize: 4096, maxBytes: 2L << 20);
        cache.BeginFrame();
        var parentIndex = cache.GetGainMap(gm, 0.5);
        var large = cache[parentIndex].Large;
        Assert.IsNotNull(large, "Expected LargeImage under 2 MiB budget.");
        cache.Use(large);
        var wholeIndex = cache.GetWholeImage(large);
        var smallIndex = cache.GetSmallCopy(large);
        var wholePage = cache[wholeIndex].Page;
        var smallPage = cache[smallIndex].Page;
        Assert.IsNotNull(wholePage);
        Assert.IsNotNull(smallPage);
        cache.EndFrame();

        // Simulate a failed small-copy upload; next BeginFrame removes the failed parent and must clean up WholeImageKey too.
        cache.Fail(smallPage);
        cache.BeginFrame();
        Assert.DoesNotContain(wholePage, cache.Pages, "WholeImageKey page must not be orphaned when LargeImage parent is removed.");
        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    [DataRow(-1_000_000_000.0)]
    [DataRow(-1e300)]
    public void Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(double minGain)
    {
        var baseBmp = new Bitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var mapBmp = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = minGain, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = minGain, MaxStops = 2, Gamma = 2, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = minGain, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
        var options = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        using var target = new GpuTarget(4, 4, format: PixelFormat.R16_G16_B16_A16_Float);
        using var rented = RendererPool.Rent(out var renderer);
        var bytes = RenderF16Bytes(target, renderer, rec, options);
        var bmp = new Bitmap(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
        var px = OutputColorReference.ReadRaw(bmp, 1, 1);
        AssertHalfClose(4.0, px.R, "Extreme min with max 2 on Vulkan");
        AssertHalfClose(4.0, px.G, "Extreme min with max 2 on Vulkan");
        AssertHalfClose(4.0, px.B, "Extreme min with max 2 on Vulkan");
    }

    [TestMethod]
    [DataRow("PatternSource")]
    [DataRow("TintColor")]
    [DataRow("Pixelated")]
    public void Vulkan_PatternSource_TintColor_AndPixelated_MatchCpu(string mode)
    {
        const int bw = 16, bh = 8;
        var baseBytes = CreateGradientBytes(bw, bh);
        if (mode == "TintColor")
        {
            for (var y = 0; y < bh; y++)
            {
                for (var x = 0; x < bw / 2; x++)
                {
                    baseBytes[(y * bw + x) * 4 + 3] = 128;
                }
            }
        }
        var baseBmp = new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, mode == "TintColor" ? BitmapAlpha.Straight : BitmapAlpha.Opaque, baseBytes);
        var mapBytes = new byte[bw * bh];
        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                mapBytes[y * bw + x] = x < bw / 2 ? (byte)0 : (byte)255;
            }
        }
        var mapBmp = new Bitmap(new(bw, bh), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, mapBytes);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        });

        var rec = new PictureRecorder();
        if (mode == "PatternSource")
        {
            rec.FillRect(new(0, 0, bw, bh), new ImagePattern(gm)
            {
                Source = new(8, 2, 16, 6),
                TileX = ImageTile.Repeat,
                TileY = ImageTile.Repeat,
                Filter = ImageFilter.Nearest,
            });
        }
        else if (mode == "TintColor")
        {
            rec.DrawImage(gm, new(0, 0, bw, bh), new ImageOptions
            {
                TintColor = Color.FromLinear(0.3, 0.6, 0.9, 1.0),
                Filter = ImageFilter.Nearest,
            });
        }
        else
        {
            rec.FillRect(new(0, 0, bw, bh), new ImagePattern(gm)
            {
                Source = new(7, 0, 9, 2),
                Transform = Matrix3x2F64.CreateFromRects(new(7, 0, 9, 2), new(0, 0, bw, bh)),
                Filter = ImageFilter.Pixelated,
            });
        }

        var pic = rec.Finish();
        var options = new RenderOptions { Background = Colors.Black, Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 } };

        var cpuTarget = new WritableBitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        new BitmapRenderer { MaxThreads = 1 }.Render(cpuTarget, pic, options);
        var cpuBmp = cpuTarget.ToBitmap();

        using var gpuTarget = new GpuTarget(bw, bh, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var gpuPixels = gpuTarget.Draw<ulong>(c => renderer.Render(c, gpuTarget.Framebuffer, pic, options));
        var gpuBmp = new Bitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());

        if (mode == "TintColor")
        {
            Assert.IsFalse(renderer.ImageCache.Pages.Any(static p => p.IsGainMap), "TintColor on a GainMapImage must use Base and create no gain-map page.");
        }

        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                AssertHalfClose(cpu.R, gpu.R, $"{mode} ({x},{y}) R");
                AssertHalfClose(cpu.G, gpu.G, $"{mode} ({x},{y}) G");
                AssertHalfClose(cpu.B, gpu.B, $"{mode} ({x},{y}) B");
            }
        }
    }

    [TestMethod]
    public void Vulkan_MaxHeadroom_OnlyLowers_AndCreatesTwoPagesInOneFrame()
    {
        var baseBmp = new Bitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 8 * 8 * 4).ToArray());
        var mapBmp = new Bitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 8, 8), new ImageOptions { MaxHeadroom = 1.5, Filter = ImageFilter.Nearest });
        rec.FillRect(new(8, 0, 16, 8), new ImagePattern(gm) { MaxHeadroom = 3.0, Filter = ImageFilter.Nearest });
        rec.DrawImage(gm, new(16, 0, 24, 8), new ImageOptions { MaxHeadroom = 6.0, Filter = ImageFilter.Nearest });
        var pic = rec.Finish();

        using var target = new GpuTarget(24, 8, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var opts = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };
        var gpuPixels = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, opts));
        var bmp = new Bitmap(new(24, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(gpuPixels.AsSpan()).ToArray());

        AssertHalfClose(1.5, OutputColorReference.ReadRaw(bmp, 4, 4).R, "Vulkan DrawImage MaxHeadroom=1.5");
        AssertHalfClose(3.0, OutputColorReference.ReadRaw(bmp, 12, 4).R, "Vulkan ImagePattern MaxHeadroom=3.0");
        AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, 20, 4).R, "Vulkan DrawImage MaxHeadroom=6.0 at H=4");
        Assert.AreEqual(3, renderer.ImageCache.Pages.Count(static p => p.IsGainMap), "Three distinct effective weights in one frame must get three applied pages.");

        // HDR-base (BaseHeadroom=4, AlternateHeadroom=1) without Output.Headroom starts at BaseHeadroom (4) and MaxHeadroom only lowers:
        // null, 1000, 4 -> base (1.0); 2 -> halfway (0.5); 1 -> SDR alternate (0.25).
        var hdrBaseGm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 4,
            AlternateHeadroom = 1,
        });
        double?[] hdrCaps = [null, 1000.0, 4.0, 2.0, 1.0];
        double[] hdrExpected = [1.0, 1.0, 1.0, 0.5, 0.25];
        var recHdr = new PictureRecorder();
        for (var i = 0; i < hdrCaps.Length; i++)
        {
            recHdr.DrawImage(hdrBaseGm, new(i * 4, 0, i * 4 + 4, 4), new ImageOptions { MaxHeadroom = hdrCaps[i], Filter = ImageFilter.Nearest });
        }
        using var hdrTarget = new GpuTarget(20, 4, format: PixelFormat.R16_G16_B16_A16_Float);
        var hdrPixels = hdrTarget.Draw<ulong>(c => renderer.Render(c, hdrTarget.Framebuffer, recHdr, new() { Background = Colors.Black }));
        var hdrBmp = new Bitmap(new(20, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(hdrPixels.AsSpan()).ToArray());
        for (var i = 0; i < hdrCaps.Length; i++)
        {
            AssertHalfClose(hdrExpected[i], OutputColorReference.ReadRaw(hdrBmp, i * 4 + 2, 2).R, $"Vulkan HDR base without Headroom, MaxHeadroom={hdrCaps[i]?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        }
    }

    [TestMethod]
    public void Vulkan_HdrBitmapRollOff_MatchesCpuAndReference_PerLevel_TwoCaps_AndZeroAlloc()
    {
        const double peakNits = 4000.0;
        var bytes = new byte[8 * 4 * 8];
        void SetPx(int x, int y, float r, float g, float b, float a)
        {
            var halves = MemoryMarshal.Cast<byte, Half>(bytes);
            var i = (y * 8 + x) * 4;
            halves[i] = (Half)r;
            halves[i + 1] = (Half)g;
            halves[i + 2] = (Half)b;
            halves[i + 3] = (Half)a;
        }
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                var v = (x & 1) == 0 ? 10f : 0f;
                SetPx(x, y, v, v, v, 1f);
            }
            for (var x = 4; x < 8; x++)
            {
                var v = y < 2 ? 1f : 19.7f;
                SetPx(x, y, v, v, v, 1f);
            }
        }
        var hdrBmp = Bitmap.FromArray(bytes, new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: peakNits);

        using var renderer = new VulkanRenderer(GpuTarget.Device);

        // 1. Level 0 at H = 1.0 and H = null (no roll-off, no RollOff pipeline created before needed).
        using (var target = new GpuTarget(8, 4, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var rawBytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black });
            Assert.IsFalse(renderer.ImageStore.GainMapPipelines.Has(1), "Unset headroom must not create the RollOff pipeline.");
            var rawBmp = new Bitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, rawBytes);
            AssertHalfClose(10.0, OutputColorReference.ReadRaw(rawBmp, 0, 0).R, "Vulkan unset headroom preserves raw 10.0");

            var rolledBytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.0 } });
            var rolledBmp = new Bitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, rolledBytes);
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(1, 1, 1), 1.0, peakNits).R, OutputColorReference.ReadRaw(rolledBmp, 4, 0).R, "Vulkan PQ white at H=1");
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 1.0, peakNits).R, OutputColorReference.ReadRaw(rolledBmp, 0, 0).R, "Vulkan 10.0 at H=1");
            AssertHalfClose(1.0, OutputColorReference.ReadRaw(rolledBmp, 4, 2).R, "Vulkan peak at H=1");
        }

        // 2. Level 1 at H = 2.0: halves in linear light first (5.0), then rolls off to f(5.0).
        using (var target = new GpuTarget(4, 2, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 4, 2), new ImageOptions { Filter = ImageFilter.LinearMipmap });
            var gpuBytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
            var gpuBmp = new Bitmap(new(4, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, gpuBytes);
            var expectedHalveFirst = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(5, 5, 5), 2.0, peakNits).R;
            AssertHalfClose(expectedHalveFirst, OutputColorReference.ReadRaw(gpuBmp, 0, 0).R, "Vulkan level 1 must halve in linear light before rolling off");
        }

        // 3. Two MaxHeadroom caps in one frame get two pages + PictureImage containing HDR bitmap redraws on headroom change.
        using (var target = new GpuTarget(24, 4, format: PixelFormat.R16_G16_B16_A16_Float))
        {
            var innerRec = new PictureRecorder();
            innerRec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var picImg = new PictureImage(innerRec.Finish(), new(0, 0, 8, 4), new(8, 4));

            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { MaxHeadroom = 1.0, Filter = ImageFilter.Nearest });
            rec.DrawImage(hdrBmp, new(8, 0, 16, 4), new ImageOptions { MaxHeadroom = 3.0, Filter = ImageFilter.Nearest });
            rec.DrawImage(picImg, new(16, 0, 24, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();

            var bytes4 = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } }));
            var bmp4 = new Bitmap(new(24, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(bytes4.AsSpan()).ToArray());
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 1.0, peakNits).R, OutputColorReference.ReadRaw(bmp4, 0, 0).R, "Vulkan cap 1.0");
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 3.0, peakNits).R, OutputColorReference.ReadRaw(bmp4, 8, 0).R, "Vulkan cap 3.0");
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 4.0, peakNits).R, OutputColorReference.ReadRaw(bmp4, 16, 0).R, "Vulkan PictureImage at H=4");

            var bytes2 = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } }));
            var bmp2 = new Bitmap(new(24, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(bytes2.AsSpan()).ToArray());
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 2.0, peakNits).R, OutputColorReference.ReadRaw(bmp2, 16, 0).R, "Vulkan PictureImage redraws at H=2");
        }

        // 4. Steady-state moving headroom on HDR bitmap allocates 0 managed bytes.
        using (var target = new GpuTarget(8, 4, format: PixelFormat.R16_G16_B16_A16_Float))
        using (var allocRenderer = new VulkanRenderer(GpuTarget.Device))
        using (var cmd = GpuTarget.Device.CreateCommandBuffer())
        {
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();
            Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));

            void DrawFrames()
            {
                for (var i = 0; i < 10; i++)
                {
                    cmd.Begin();
                    allocRenderer.Render(cmd, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.2 + i * 0.2 } });
                    cmd.End();
                    GpuTarget.Device.Submit(cmd);
                    GpuTarget.Device.WaitForIdle();
                    cmd.Reset();
                }
            }
        }
    }

    [TestMethod]
    public void Vulkan_HdrVideoRollOff_Rec2020_DisplayP3_Hlg_TwoCaps_AndZeroAlloc()
    {
        // Helper to build a uniform full-range 10-bit 4:4:4 RGB-encoded (Identity matrix) video frame for exact color verification.
        static VideoImage CreateUniformHdrVideo(ColorProfile profile, double? peakLuminance, ushort r10, ushort g10, ushort b10)
        {
            var format = new VideoFormat
            {
                Matrix = VideoMatrix.Identity,
                Subsampling = ChromaSubsampling.Chroma444,
                IsFullRange = true,
                BitDepth = 10,
                Profile = profile,
                PeakLuminance = peakLuminance,
            };
            var video = new VideoImage(new(4, 4), format);
            // VideoMatrix.Identity puts G in Y, B in U, R in V.
            var planeY = new ushort[16];
            var planeU = new ushort[16];
            var planeV = new ushort[16];
            Array.Fill(planeY, g10);
            Array.Fill(planeU, b10);
            Array.Fill(planeV, r10);
            video.SetPlanes(new VideoPlanes(
                MemoryMarshal.AsBytes(planeY.AsSpan()), 8,
                MemoryMarshal.AsBytes(planeU.AsSpan()), 8,
                MemoryMarshal.AsBytes(planeV.AsSpan()), 8));
            return video;
        }

        // 1. PQ Rec. 2020 video (explicit PeakLuminance = 4000 cd/m²):
        //    Encode 2030 cd/m² (~10.0x white) in PQ: EncodePq(2030 / 10000) * 1023.
        var pq2030 = (ushort)Math.Round(ToneCurve.EncodePq(2030.0 / 10000.0) * 1023.0);
        var pqRec2020 = CreateUniformHdrVideo(ColorProfile.FromCicp(9, 16), 4000.0, pq2030, pq2030, pq2030);
        var linear10 = ToneCurve.PerceptualQuantizer.Evaluate(pq2030 / 1023.0);

        using var target = new GpuTarget(16, 4, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);

        // Without headroom: no roll-off, lazy roll-off video pipeline stays uncreated.
        {
            var rec = new PictureRecorder();
            rec.DrawImage(pqRec2020, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var bytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black });
            Assert.IsTrue(renderer.ImageStore.VideoPipelines.Has(0));
            Assert.IsFalse(renderer.ImageStore.VideoPipelines.Has(1), "Non-roll-off video draw must not create the lazy roll-off video pipeline.");
            var bmp = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            AssertHalfClose(linear10, OutputColorReference.ReadRaw(bmp, 2, 2).R, "PQ video without headroom keeps raw light");
        }

        // Two different MaxHeadroom caps on the SAME VideoImage in ONE frame get two textures!
        {
            var rec = new PictureRecorder();
            rec.DrawImage(pqRec2020, new(0, 0, 4, 4), new ImageOptions { MaxHeadroom = 1.0, Filter = ImageFilter.Nearest });
            rec.DrawImage(pqRec2020, new(4, 0, 8, 4), new ImageOptions { MaxHeadroom = 3.0, Filter = ImageFilter.Nearest });
            var bytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
            Assert.IsTrue(renderer.ImageStore.VideoPipelines.Has(1), "Rolled-off video draw creates the lazy roll-off video pipeline.");
            var bmp = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            var exp1 = GainMapFormula.ApplyRollOffRec2020(linear10, linear10, linear10, 1.0, 4000.0).R;
            var exp3 = GainMapFormula.ApplyRollOffRec2020(linear10, linear10, linear10, 3.0, 4000.0).R;
            AssertHalfClose(exp1, OutputColorReference.ReadRaw(bmp, 2, 2).R, "PQ video cap 1.0");
            AssertHalfClose(exp3, OutputColorReference.ReadRaw(bmp, 6, 2).R, "PQ video cap 3.0");
        }

        // 2. Non-Rec. 2020 HDR video (Display P3 PQ, pure bright P3 red): max channel must be computed in Rec. 2020, not Display P3!
        {
            var pqP3Red = CreateUniformHdrVideo(ColorProfile.FromCicp(12, 16), 4000.0, pq2030, 0, 0);
            var rec = new PictureRecorder();
            rec.DrawImage(pqP3Red, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var bytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
            var bmp = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
            var p3AsSrgb = ColorSpaceMatrix.DisplayP3ToSrgb * new ColorVector(linear10, 0, 0);
            var expected = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(p3AsSrgb.X, p3AsSrgb.Y, p3AsSrgb.Z), 2.0, 4000.0);
            var actual = OutputColorReference.ReadRaw(bmp, 2, 2);
            AssertHalfClose(expected.R, actual.R, "Display P3 PQ video roll-off via Rec. 2020 max (R)");
            AssertHalfClose(expected.G, actual.G, "Display P3 PQ video roll-off via Rec. 2020 max (G)");
            AssertHalfClose(expected.B, actual.B, "Display P3 PQ video roll-off via Rec. 2020 max (B)");
        }

        // 3. HLG video with default PeakLuminance (null -> HlgPeak * 203): rolls off at H = 1.0, untouched at H = 4.0.
        {
            var hlgVideo = CreateUniformHdrVideo(ColorProfile.FromCicp(9, 18), null, 1023, 1023, 1023);
            var rec = new PictureRecorder();
            rec.DrawImage(hlgVideo, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });

            var bytes1 = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.0 } });
            var bmp1 = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes1);
            AssertHalfClose(1.0, OutputColorReference.ReadRaw(bmp1, 2, 2).R, "HLG peak rolls off to 1.0 at H=1");

            var bytes4 = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
            var bmp4 = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes4);
            AssertHalfClose(ToneCurve.HlgPeak, OutputColorReference.ReadRaw(bmp4, 2, 2).R, "HLG peak is untouched at H=4");
        }

        // 3b. GPU-plane VideoTextures roll-off (VideoTextures16RollOff.comp) + PictureImage containing HDR video redraws on headroom change.
        {
            var texDesc = TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R16_UNorm, TextureUsage.Sampled);
            using var texY = GpuTarget.Device.CreateTexture(texDesc);
            using var texU = GpuTarget.Device.CreateTexture(texDesc);
            using var texV = GpuTarget.Device.CreateTexture(texDesc);
            using var viewY = GpuTarget.Device.CreateTextureView(texY);
            using var viewU = GpuTarget.Device.CreateTextureView(texU);
            using var viewV = GpuTarget.Device.CreateTextureView(texV);
            var plane = new ushort[16];
            Array.Fill(plane, pq2030); // LSB-aligned 10-bit sample (VideoFormat.IsHighAligned == false)
            GpuTarget.Device.UpdateTexture(texY, MemoryMarshal.AsBytes(plane.AsSpan()), 0, 0, 0, 4, 4, 1, 0, 0);
            GpuTarget.Device.UpdateTexture(texU, MemoryMarshal.AsBytes(plane.AsSpan()), 0, 0, 0, 4, 4, 1, 0, 0);
            GpuTarget.Device.UpdateTexture(texV, MemoryMarshal.AsBytes(plane.AsSpan()), 0, 0, 0, 4, 4, 1, 0, 0);

            var gpuVideo = new VideoImage(new(4, 4), new VideoFormat
            {
                Matrix = VideoMatrix.Identity,
                Subsampling = ChromaSubsampling.Chroma444,
                IsFullRange = true,
                BitDepth = 10,
                Profile = ColorProfile.FromCicp(9, 16),
                PeakLuminance = 4000.0,
            });
            gpuVideo.SetTextures(new VideoTextures(viewY, viewU, viewV));

            var innerRec = new PictureRecorder();
            innerRec.DrawImage(gpuVideo, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var picImg = new PictureImage(innerRec.Finish(), new(0, 0, 4, 4), new(4, 4));

            var rec = new PictureRecorder();
            rec.DrawImage(gpuVideo, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            rec.DrawImage(picImg, new(4, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();

            var bytes2 = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } }));
            var bmp2 = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(bytes2.AsSpan()).ToArray());
            var exp2 = GainMapFormula.ApplyRollOffRec2020(linear10, linear10, linear10, 2.0, 4000.0).R;
            AssertHalfClose(exp2, OutputColorReference.ReadRaw(bmp2, 2, 2).R, "GPU-plane PQ video roll-off at H=2");
            AssertHalfClose(exp2, OutputColorReference.ReadRaw(bmp2, 6, 2).R, "PictureImage with GPU-plane PQ video at H=2");

            var bytes1 = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.0 } }));
            var bmp1 = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(bytes1.AsSpan()).ToArray());
            var exp1 = GainMapFormula.ApplyRollOffRec2020(linear10, linear10, linear10, 1.0, 4000.0).R;
            AssertHalfClose(exp1, OutputColorReference.ReadRaw(bmp1, 6, 2).R, "PictureImage with GPU-plane PQ video redraws at H=1");
        }

        // 4. Steady-state moving headroom on HDR video allocates zero managed bytes.
        using (var allocRenderer = new VulkanRenderer(GpuTarget.Device))
        using (var cmd = GpuTarget.Device.CreateCommandBuffer())
        {
            var rec = new PictureRecorder();
            rec.DrawImage(pqRec2020, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();
            Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));

            void DrawFrames()
            {
                for (var i = 0; i < 10; i++)
                {
                    cmd.Begin();
                    allocRenderer.Render(cmd, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.2 + i * 0.2 } });
                    cmd.End();
                    GpuTarget.Device.Submit(cmd);
                    GpuTarget.Device.WaitForIdle();
                    cmd.Reset();
                }
            }
        }
    }

    [TestMethod]
    public void Vulkan_DisplayP38BitVideo_WithExplicitPeakLuminance_KeepsP3PrimariesUnderRollOff()
    {
        var format = new VideoFormat
        {
            Matrix = VideoMatrix.Identity,
            Subsampling = ChromaSubsampling.Chroma444,
            IsFullRange = true,
            BitDepth = 8,
            Profile = ColorProfile.DisplayP3,
            PeakLuminance = 1000.0,
        };
        var video = new VideoImage(new(4, 4), format);
        var planeY = new byte[16]; // G = 0
        var planeU = new byte[16]; // B = 0
        var planeV = Enumerable.Repeat((byte)255, 16).ToArray(); // R = 255 (pure Display P3 red)
        video.SetPlanes(new VideoPlanes(planeY, 4, planeU, 4, planeV, 4));

        var rec = new PictureRecorder();
        rec.DrawImage(video, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });

        using var target = new GpuTarget(4, 4, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);
        var bytes = RenderF16Bytes(target, renderer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
        var bmp = new Bitmap(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, bytes);
        var actual = OutputColorReference.ReadRaw(bmp, 2, 2);

        // Pure Display P3 red converted to linear sRGB has R > 1 and negative G/B; with H=2 and knee K=1.0, max in Rec. 2020 is <= 1 so it stays unrolled.
        var p3RedSrgb = ColorSpaceMatrix.DisplayP3ToSrgb * new ColorVector(1.0, 0.0, 0.0);
        var expected = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(p3RedSrgb.X, p3RedSrgb.Y, p3RedSrgb.Z), 2.0, 1000.0);
        AssertHalfClose(expected.R, actual.R, "8-bit Display P3 video roll-off R");
        AssertHalfClose(expected.G, actual.G, "8-bit Display P3 video roll-off G");
        AssertHalfClose(expected.B, actual.B, "8-bit Display P3 video roll-off B");
        Assert.IsLessThan(-0.04, actual.G, "Display P3 red must keep negative linear sRGB green (not be decoded as sRGB red).");
    }

    [TestMethod]
    public void Vulkan_LargeSmallCopy_IsCachedAcrossStationaryFrames_ForGainMapAndHdrRollOff()
    {
        // 1024x512 exceeds the 4 MiB gain-map/roll-off large-image threshold, so drawing at 32x16 uses small-copy pages.
        const int w = 1024, h = 512;
        var baseBmp = new Bitmap(new(w, h), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)200, w * h * 4).ToArray());
        var mapBmp = new Bitmap(new(w / 2, h / 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, (w / 2) * (h / 2)).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var hdrBytes = new byte[w * h * 8];
        var halves = MemoryMarshal.Cast<byte, Half>(hdrBytes);
        for (var i = 0; i < w * h; i++)
        {
            halves[i * 4] = (Half)6f;
            halves[i * 4 + 1] = (Half)6f;
            halves[i * 4 + 2] = (Half)6f;
            halves[i * 4 + 3] = (Half)1f;
        }
        var hdrBmp = Bitmap.FromArray(hdrBytes, new(w, h), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: 4000.0);

        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 32, 16));
        rec.DrawImage(hdrBmp, new(32, 0, 64, 16));
        var pic = rec.Finish();

        using var target = new GpuTarget(64, 16, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var opts = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } };

        // Frame 1 creates small-copy pages with GainMapSources. Stationary frames beyond SweepInterval must hit cache and drop sources.
        ulong[] lastPixels = [];
        for (var i = 0; i < ImageCache.SweepInterval + 3; i++)
        {
            lastPixels = target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, pic, opts));
        }
        var smallPages = renderer.ImageCache.Pages.Where(static p => p.Window is { IsSmallCopy: true } && p.IsApplied).ToList();
        Assert.AreEqual(2, smallPages.Count, "Both gain map and HDR bitmap must use small-copy pages.");
        foreach (var page in smallPages)
        {
            Assert.IsNull(page.GainMapSources, "Stationary small-copy page must hit cache and drop its sources after SweepInterval frames.");
        }
        var bmp = new Bitmap(new(64, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(lastPixels.AsSpan()).ToArray());
        Assert.IsGreaterThan(1.0, OutputColorReference.ReadRaw(bmp, 16, 8).R, "Small-copy gain map stays bright.");
        AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(6, 6, 6), 2.0, 4000.0).R, OutputColorReference.ReadRaw(bmp, 48, 8).R, "Small-copy HDR bitmap stays rolled off.");
    }

    [TestMethod]
    public void Vulkan_ZeroWeightGainMapWithHdrBase_SurvivesUnrelatedUploadFailure()
    {
        var baseBytes = new byte[4 * 4 * 8];
        var halves = MemoryMarshal.Cast<byte, Half>(baseBytes);
        for (var i = 0; i < 16; i++)
        {
            halves[i * 4] = (Half)3f;
            halves[i * 4 + 1] = (Half)1f;
            halves[i * 4 + 2] = (Half)0.5f;
            halves[i * 4 + 3] = (Half)1f;
        }
        var hdrBase = Bitmap.FromArray(baseBytes, new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: 4000.0);
        var mapBmp = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var gm = new GainMapImage(hdrBase, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 4,
            AlternateHeadroom = 1,
        });
        var failingBmp = new Bitmap(new(513, 513), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[513 * 513 * 4]);

        var failSecondTexture = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (failSecondTexture && resource is Texture { Width: 513, Height: 513 })
                {
                    throw new GraphicsException("Simulated OOM for unrelated bitmap.");
                }
            },
        });
        using var target = new GpuTarget(16, 4, format: PixelFormat.R16_G16_B16_A16_Float, device: device);
        using var renderer = new VulkanRenderer(device);

        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
        rec.DrawImage(failingBmp, new(8, 0, 12, 4), new ImageOptions { Filter = ImageFilter.Nearest });

        failSecondTexture = true;
        RenderResult result = default;
        var pixels = target.Draw<ulong>(c => result = renderer.Render(c, target.Framebuffer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } }));
        Assert.IsTrue(result.OmittedBy.HasFlag(RenderLimitKinds.Memory), "Unrelated failing bitmap must trigger OOM retry.");
        var bmp = new Bitmap(new(16, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray());
        AssertHalfClose(3.0, OutputColorReference.ReadRaw(bmp, 2, 2).R, "Zero-weight gain map with HDR base must stay drawn after unrelated OOM retry.");
    }

    [TestMethod]
    public void Vulkan_GpuVideoPipelineCreationFailure_IsOmittedWithMemoryLimit()
    {
        var failComputePipeline = false;
        using var device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions
        {
            OnResourceCreated = resource =>
            {
                if (failComputePipeline && resource is Pipeline { IsComputePipeline: true })
                {
                    throw new GraphicsException("Simulated compute pipeline OOM.");
                }
            },
        });
        var texDesc = TextureDescription.Texture2D(4, 4, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled);
        using var texY = device.CreateTexture(texDesc);
        using var texU = device.CreateTexture(texDesc);
        using var texV = device.CreateTexture(texDesc);
        using var viewY = device.CreateTextureView(texY);
        using var viewU = device.CreateTextureView(texU);
        using var viewV = device.CreateTextureView(texV);
        var video = new VideoImage(new(4, 4), new VideoFormat { Subsampling = ChromaSubsampling.Chroma444 });
        video.SetTextures(new VideoTextures(viewY, viewU, viewV));

        using var target = new GpuTarget(4, 4, device: device);
        using var renderer = new VulkanRenderer(device);
        var rec = new PictureRecorder();
        rec.DrawImage(video, new(0, 0, 4, 4));

        failComputePipeline = true;
        RenderResult result = default;
        target.Draw(c => result = renderer.Render(c, target.Framebuffer, rec, new() { Background = Colors.Black }));
        Assert.IsTrue(result.OmittedBy.HasFlag(RenderLimitKinds.Memory), "Recoverable GraphicsException in GPU video pipeline creation must omit with Memory limit.");
    }

    [TestMethod]
    public void CpuPictureImage_WithSdrVideoHavingHdrFallback_RedrawsOnHeadroomChange()
    {
        const double peakNits = 4000.0;
        var bytes = new byte[4 * 4 * 8];
        var halves = MemoryMarshal.Cast<byte, Half>(bytes);
        for (var i = 0; i < 16; i++)
        {
            halves[i * 4] = (Half)10f;
            halves[i * 4 + 1] = (Half)10f;
            halves[i * 4 + 2] = (Half)10f;
            halves[i * 4 + 3] = (Half)1f;
        }
        var hdrFallback = Bitmap.FromArray(bytes, new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, peakLuminance: peakNits);
        var sdrVideo = new VideoImage(new(4, 4), new VideoFormat()) { Fallback = hdrFallback };

        var innerRec = new PictureRecorder();
        innerRec.DrawImage(sdrVideo, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
        var picImg = new PictureImage(innerRec.Finish(), new(0, 0, 4, 4), new(4, 4));
        var rec = new PictureRecorder();
        rec.DrawImage(picImg, new(0, 0, 4, 4), new ImageOptions { Filter = ImageFilter.Nearest });
        var pic = rec.Finish();

        var cpuRenderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        cpuRenderer.Render(target, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.0 } });
        AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 1.0, peakNits).R, OutputColorReference.ReadRaw(target.ToBitmap(), 2, 2).R, "CPU PictureImage HDR fallback at H=1");

        cpuRenderer.Render(target, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
        AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 4.0, peakNits).R, OutputColorReference.ReadRaw(target.ToBitmap(), 2, 2).R, "CPU PictureImage HDR fallback must redraw at H=4");
    }

    [TestMethod]
    public void Vulkan_LargeGainMap_IsCollectedByGcAndReclaimedByCache()
    {
        using var target = new GpuTarget(32, 16, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, maxImageBytes: 2L << 20);
        var weak = DrawLargeGainMapOnce(target, renderer);
        Assert.IsTrue(renderer.ImageCache.Pages.Any(static p => p.IsGainMap));

        for (var i = 0; i < 6 && weak.IsAlive; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(weak.IsAlive, "LargeImage must not hold a strong reference to its GainMapImage source.");

        var empty = new PictureRecorder().Finish();
        for (var i = 0; i < ImageCache.SweepInterval + 5; i++)
        {
            target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, empty, new() { Background = Colors.Black }));
        }
        Assert.IsFalse(renderer.ImageCache.Pages.Any(static p => p.IsGainMap), "Reclaimed LargeImage must drop its applied pages.");

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference DrawLargeGainMapOnce(GpuTarget target, VulkanRenderer renderer)
        {
            var baseBmp = new Bitmap(new(1024, 512), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[1024 * 512 * 4]);
            var mapBmp = new Bitmap(new(512, 256), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[512 * 256]);
            var gm = new GainMapImage(baseBmp, mapBmp, new()
            {
                Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
                BaseHeadroom = 1,
                AlternateHeadroom = 4,
            });
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, 32, 16));
            target.Draw<ulong>(c => renderer.Render(c, target.Framebuffer, rec, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } }));
            return new WeakReference(gm);
        }
    }

    private static void AssertHalfClose(double expected, double actual, string message, double extraTol = 0.0)
    {
        var tol = Math.Max(0.005, Math.Abs(expected) * 0.006) + extraTol;
        Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual), $"{message}: actual={actual} expected={expected}");
    }
}
