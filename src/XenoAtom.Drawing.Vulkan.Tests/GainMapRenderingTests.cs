// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Tests.Bitmaps;
using XenoAtom.Drawing.Tests.Colors;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests rendering <see cref="GainMapImage"/> on <see cref="VulkanRenderer"/> against <see cref="GainMapReference"/> and <see cref="BitmapRenderer"/>.</summary>
[TestClass]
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
            Red = isHdrBase ? new(-2.0, 0.0, 1.1, 1.0 / 64.0, 1.0 / 64.0) : new(0.0, 2.0, 1.1, 1.0 / 64.0, 1.0 / 64.0),
            Green = isHdrBase ? new(-1.8, 0.0, 1.0, 1.0 / 64.0, 1.0 / 64.0) : new(0.0, 1.8, 1.0, 1.0 / 64.0, 1.0 / 64.0),
            Blue = isHdrBase ? new(-1.5, 0.0, 0.9, 1.0 / 64.0, 1.0 / 64.0) : new(0.0, 1.5, 0.9, 1.0 / 64.0, 1.0 / 64.0),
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
        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                AssertHalfClose(cpu.R, gpu.R, $"({x},{y}) R");
                AssertHalfClose(cpu.G, gpu.G, $"({x},{y}) G");
                AssertHalfClose(cpu.B, gpu.B, $"({x},{y}) B");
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
            Red = new(0, 2, 1, 1.0 / 64.0, 1.0 / 64.0),
            Green = new(0, 2, 1, 1.0 / 64.0, 1.0 / 64.0),
            Blue = new(0, 2, 1, 1.0 / 64.0, 1.0 / 64.0),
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

            var steps = drawSize < size ? 1.0 : 0.5;
            for (var y = 0; y < drawSize; y++)
            {
                for (var x = 0; x < drawSize; x++)
                {
                    var gpu = OutputColorReference.ReadRaw(gpuBmp, x, y);
                    var cpu = OutputColorReference.ReadRaw(cpuBmp, x, y);
                    var tolR = GetStraightQuantizationRoom(alpha, straightBytes, size, drawSize, x, y, channel: 0, gain: 4.0, steps);
                    var tolG = GetStraightQuantizationRoom(alpha, straightBytes, size, drawSize, x, y, channel: 1, gain: 4.0, steps);
                    var tolB = GetStraightQuantizationRoom(alpha, straightBytes, size, drawSize, x, y, channel: 2, gain: 4.0, steps);
                    AssertHalfClose(cpu.R, gpu.R, $"{alpha} size={drawSize} ({x},{y}) R", tolR);
                    AssertHalfClose(cpu.G, gpu.G, $"{alpha} size={drawSize} ({x},{y}) G", tolG);
                    AssertHalfClose(cpu.B, gpu.B, $"{alpha} size={drawSize} ({x},{y}) B", tolB);
                }
            }
        }

        // ImageWriter premultiplies 8-bit Straight sRGB into an 8-bit sRGB texture (half-step quantization at L0,
        // and up to 1 full step at L1 after 2x2 averaging). Compute the exact linear room for that pixel's byte.
        static double GetStraightQuantizationRoom(BitmapAlpha alphaKind, byte[] straight, int fullSize, int drawSize, int x, int y, int channel, double gain, double steps)
        {
            if (alphaKind != BitmapAlpha.Straight)
            {
                return 0.0;
            }
            var scale = fullSize / drawSize;
            var sumPremul = 0.0;
            var anyTranslucent = false;
            for (var dy = 0; dy < scale; dy++)
            {
                for (var dx = 0; dx < scale; dx++)
                {
                    var idx = ((y * scale + dy) * fullSize + (x * scale + dx)) * 4;
                    var aByte = straight[idx + 3];
                    if (aByte is > 0 and < 255)
                    {
                        anyTranslucent = true;
                    }
                    sumPremul += ColorReference.Decode(straight[idx + channel] / 255.0) * (aByte / 255.0);
                }
            }
            if (!anyTranslucent)
            {
                return 0.0;
            }
            var premul = sumPremul / (scale * scale);
            var b = Math.Clamp((int)Math.Floor(ColorReference.Encode(premul) * 255.0), 0, 254);
            var stepLinear = ColorReference.Decode((b + 1) / 255.0) - ColorReference.Decode(b / 255.0);
            return steps * gain * stepLinear;
        }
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
            Red = new(0, 2, 1.1, 1.0 / 64.0, 1.0 / 64.0),
            Green = new(0, 1.7, 1.0, 1.0 / 64.0, 1.0 / 64.0),
            Blue = new(0, 1.5, 0.9, 1.0 / 64.0, 1.0 / 64.0),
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
            Red = new(0, 2, 1.0, 1.0 / 64.0, 1.0 / 64.0),
            Green = new(0, 1.5, 1.0, 1.0 / 64.0, 1.0 / 64.0),
            Blue = new(0, 1.25, 1.0, 1.0 / 64.0, 1.0 / 64.0),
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

        // Level 1 (base L1 = 256x256, map L0 = 128x128): 128x128 draw of 256x256 source starting at (128, 64).
        var recL1 = new PictureRecorder();
        recL1.DrawImage(image, new(0, 0, 128, 128), new ImageOptions { Source = new(128, 64, 384, 320), Filter = ImageFilter.Nearest });
        using var t128 = new GpuTarget(128, 128, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL1 = RenderF16Bytes(t128, wholeRenderer, recL1, options);
        var winL1 = RenderF16Bytes(t128, windowRenderer, recL1, options);
        Assert.IsTrue(windowRenderer.ImageCache.Pages.Any(static p => p.Window is not null), "Small budget should force LargeImage windows.");
        CollectionAssert.AreEqual(wholeL1, winL1, "Base L1 / Map L0 window must match whole level bit-for-bit.");

        // Level 2 (base L2 = 128x128, map L0 = 128x128): 64x64 draw of 256x256 source starting at (128, 128).
        var recL2 = new PictureRecorder();
        recL2.DrawImage(image, new(0, 0, 64, 64), new ImageOptions { Source = new(128, 128, 384, 384), Filter = ImageFilter.Nearest });
        using var t64 = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL2 = RenderF16Bytes(t64, wholeRenderer, recL2, options);
        var winL2 = RenderF16Bytes(t64, windowRenderer, recL2, options);
        CollectionAssert.AreEqual(wholeL2, winL2, "Base L2 / Map L0 window must match whole level bit-for-bit.");

        // Level 3 (base L3 = 64x64, map L1 = 64x64): 32x32 draw of 256x256 source starting at (128, 128).
        var recL3 = new PictureRecorder();
        recL3.DrawImage(image, new(0, 0, 32, 32), new ImageOptions { Source = new(128, 128, 384, 384), Filter = ImageFilter.Nearest });
        using var t32 = new GpuTarget(32, 32, format: PixelFormat.R16_G16_B16_A16_Float);
        var wholeL3 = RenderF16Bytes(t32, wholeRenderer, recL3, options);
        var winL3 = RenderF16Bytes(t32, windowRenderer, recL3, options);
        CollectionAssert.AreEqual(wholeL3, winL3, "Base L3 / Map L1 window must match whole level bit-for-bit.");
    }

    [TestMethod]
    public void Vulkan_MovingHeadroom_ZeroAllocAndReplayPreservesOldHeadroom()
    {
        var baseBmp = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(64, 64));
        var mapBmp = new Bitmap(new(32, 32), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 1024).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new(0, 2, 1, 0, 0),
            Green = new(0, 2, 1, 0, 0),
            Blue = new(0, 2, 1, 0, 0),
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
        for (var i = 0; i < 6; i++)
        {
            cmd.Begin();
            renderer.Render(cmd, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.5 + (i % 4) * 0.5 } });
            cmd.End();
            GpuTarget.Device.Submit(cmd).Wait();
            cmd.Reset();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 15; i++)
        {
            cmd.Begin();
            renderer.Render(cmd, target.Framebuffer, pic, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.2 + i * 0.15 } });
            cmd.End();
            GpuTarget.Device.Submit(cmd).Wait();
            cmd.Reset();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated, $"Expected zero managed allocations while headroom moves, got {allocated} bytes.");
    }

    [TestMethod]
    public void Vulkan_SourcesShareBasePageAndAgeOutFirst()
    {
        var baseBmp = new Bitmap(new(300, 300), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(300, 300));
        var mapBmp = new Bitmap(new(300, 300), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)200, 90000).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new(0, 2, 1, 0, 0),
            Green = new(0, 2, 1, 0, 0),
            Blue = new(0, 2, 1, 0, 0),
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        using var target = new GpuTarget(64, 64, format: PixelFormat.R16_G16_B16_A16_Float);
        using var renderer = new VulkanRenderer(GpuTarget.Device);

        // Draw BOTH GainMapImage.Base directly AND GainMapImage in the same frame -> Base has only ONE page in ImageCache!
        var recBoth = new PictureRecorder();
        recBoth.DrawImage(image.Base, new(0, 0, 32, 32));
        recBoth.DrawImage(image, new(32, 0, 64, 32));
        var opt = new RenderOptions { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } };
        _ = RenderF16Bytes(target, renderer, recBoth, opt);

        var basePage = renderer.ImageCache.Find(image.Base).Page;
        Assert.IsNotNull(basePage);
        var baseFrame1 = basePage.LastFrame;

        // Draw ONLY GainMapImage at the same headroom -> Base page is NOT touched, so it ages out while applied stays!
        var recGmOnly = new PictureRecorder();
        recGmOnly.DrawImage(image, new(0, 0, 64, 64));
        _ = RenderF16Bytes(target, renderer, recGmOnly, opt);
        Assert.AreEqual(baseFrame1, basePage.LastFrame, "Source Base page should not be refreshed when applied weight did not change.");
    }

    [TestMethod]
    public void Vulkan_Containers_PictureImage_Plane_ImageSlot_DrawingSurface()
    {
        var baseBmp = new Bitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(16, 16));
        var mapBmp = new Bitmap(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 256).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new(0, 2, 1, 0, 0),
            Green = new(0, 2, 1, 0, 0),
            Blue = new(0, 2, 1, 0, 0),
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
                Red = new(0, 2, 1.0, 1.0 / 64.0, 1.0 / 64.0),
                Green = new(0, 1.5, 1.0, 1.0 / 64.0, 1.0 / 64.0),
                Blue = new(0, 1.2, 1.0, 1.0 / 64.0, 1.0 / 64.0),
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
            Red = new(0, 2, 1.0, 0.5, 0.5),
            Green = new(0, 2, 1.0, 0.5, 0.5),
            Blue = new(0, 2, 1.0, 0.5, 0.5),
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
            Red = new(0, 2, 1, 0, 0),
            Green = new(0, 2, 1, 0, 0),
            Blue = new(0, 2, 1, 0, 0),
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
            Red = new(0, 2, 1, 0, 0),
            Green = new(0, 2, 1, 0, 0),
            Blue = new(0, 2, 1, 0, 0),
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
            var mib = (renderer.ImageCache.Bytes / (1024.0 * 1024.0)).ToString("0.1", CultureInfo.InvariantCulture);
            Assert.IsLessThan(60L << 20, renderer.ImageCache.Bytes, $"Expected level-1 window memory (<60 MiB), got {mib} MiB.");
        }

        var rec600 = new PictureRecorder();
        rec600.DrawImage(image, new(0, 0, 600, 450));
        using (var target = new GpuTarget(600, 450, format: PixelFormat.R16_G16_B16_A16_Float))
        using (var renderer = new VulkanRenderer(GpuTarget.Device))
        {
            _ = RenderF16Bytes(target, renderer, rec600, options);
            var mib = (renderer.ImageCache.Bytes / (1024.0 * 1024.0)).ToString("0.1", CultureInfo.InvariantCulture);
            Assert.IsLessThan(20L << 20, renderer.ImageCache.Bytes, $"Expected level-2 window memory (<20 MiB), got {mib} MiB.");
        }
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

    private static void AssertHalfClose(double expected, double actual, string message, double extraTol = 0.0)
    {
        var tol = Math.Max(0.005, Math.Abs(expected) * 0.006) + extraTol;
        Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual), $"{message}: actual={actual} expected={expected}");
    }
}
