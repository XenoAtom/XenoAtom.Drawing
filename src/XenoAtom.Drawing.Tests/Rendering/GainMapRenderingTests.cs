// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Bitmaps;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Rendering;

/// <summary>Tests rendering <see cref="GainMapImage"/> on <see cref="BitmapRenderer"/> against <see cref="GainMapReference"/>.</summary>
[TestClass]
public sealed class GainMapRenderingTests
{
    [TestMethod]
    public void DefaultOutput_DrawsBaseIdentically_EvenForHdrBase()
    {
        var basePixels = CreateGradientBytes(16, 8);
        var baseBmp = new Bitmap(new(16, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, basePixels);
        var mapBmp = new Bitmap(new(8, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 32).ToArray());

        // HDR base (BaseHeadroom = 4, AlternateHeadroom = 1): with Headroom == null, Base is still drawn directly with zero cost.
        var hdrBaseMeta = new GainMapMetadata
        {
            Red = new() { MinStops = -2.0, MaxStops = 0.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = -2.0, MaxStops = 0.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = -2.0, MaxStops = 0.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 4.0,
            AlternateHeadroom = 1.0,
        };
        var gainMap = new GainMapImage(baseBmp, mapBmp, hdrBaseMeta);

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var expected = new WritableBitmap(new(16, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var actual = new WritableBitmap(new(16, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);

        var recBase = new PictureRecorder();
        recBase.DrawImage(baseBmp, new(0, 0, 16, 8));
        var recGm = new PictureRecorder();
        recGm.DrawImage(gainMap, new(0, 0, 16, 8));

        renderer.Render(expected, recBase, new() { Background = Drawing.Colors.Black });
        renderer.Render(actual, recGm, new() { Background = Drawing.Colors.Black });

        CollectionAssert.AreEqual(expected.ToBitmap().Pixels.ToArray(), actual.ToBitmap().Pixels.ToArray());
    }

    [TestMethod]
    [DataRow(1.0, 4.0, 1.0, ColorPrimaries.Automatic, false)]
    [DataRow(1.0, 4.0, 2.0, ColorPrimaries.Automatic, false)]
    [DataRow(1.0, 4.0, 4.0, ColorPrimaries.Srgb, false)]
    [DataRow(1.0, 4.0, 8.0, ColorPrimaries.DisplayP3, true)]
    [DataRow(1.0, 4.0, 3.0, ColorPrimaries.Rec2020, true)]
    [DataRow(4.0, 1.0, 1.0, ColorPrimaries.Srgb, false)]
    [DataRow(4.0, 1.0, 2.0, ColorPrimaries.DisplayP3, true)]
    [DataRow(4.0, 1.0, 4.0, ColorPrimaries.Srgb, false)]
    [DataRow(2.0, 2.0, 4.0, ColorPrimaries.Srgb, false)]
    public void MatchesExactReference_SdrBaseHdrBasePrimariesAndOddSizes(
        double baseHeadroom, double altHeadroom, double headroom, ColorPrimaries primaries, bool threeChannelMap)
    {
        // Odd dimensions and non-square map ratio (13x7 base, 5x3 map).
        const int bw = 13, bh = 7, mw = 5, mh = 3;
        var basePixels = CreateGradientBytes(bw, bh);
        var baseBmp = new Bitmap(new(bw, bh), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, basePixels);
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

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, bw, bh), new ImageOptions { Filter = ImageFilter.Nearest });

        renderer.Render(target, recorder, new()
        {
            Background = Drawing.Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = headroom },
        });
        var actual = target.ToBitmap();

        for (var y = 0; y < bh; y++)
        {
            for (var x = 0; x < bw; x++)
            {
                var (br, bg, bb) = ReadSrgbLinear(basePixels, bw, x, y);
                var (mr, mg, mb) = SampleMapExact(mapBmp, x, y, bw, bh);
                var (er, eg, eb, _) = GainMapReference.ApplyPixel((br, bg, bb, 1.0), (mr, mg, mb), meta, baseBmp.Format, headroom);
                // Output Linear clips to Headroom in Rec. 2020.
                var exp = OutputColorReference.Convert(er, eg, eb, 1.0, ColorPrimaries.Srgb, OutputCurve.Linear, ToneCurve.DefaultWhiteLevel, headroom,
                    isPremultiplied: false, isOpaque: true, isHardwareSrgb: false, isUnsignedFloat: false);
                var act = OutputColorReference.ReadRaw(actual, x, y);
                AssertHalfClose(exp.R, act.R, $"({x},{y}) R");
                AssertHalfClose(exp.G, act.G, $"({x},{y}) G");
                AssertHalfClose(exp.B, act.B, $"({x},{y}) B");
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapAlpha.Opaque)]
    [DataRow(BitmapAlpha.Straight)]
    [DataRow(BitmapAlpha.PremultipliedLinear)]
    [DataRow(BitmapAlpha.PremultipliedEncoded)]
    public void AllBaseAlphas_MatchExactReference_AtLevel0AndHalved(BitmapAlpha alpha)
    {
        const int size = 16;
        // Build straight RGBA bytes, then convert to the requested alpha kind so all four represent the same translucent image.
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

        var straightBmp = new Bitmap(new(size, size), BitmapFormat.Rgba8Srgb, alpha == BitmapAlpha.Opaque ? BitmapAlpha.Opaque : BitmapAlpha.Straight, straightBytes);
        var baseBmp = straightBmp.ConvertTo(BitmapFormat.Rgba8Srgb, alpha);
        var mapBmp = new Bitmap(new(size, size), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, size * size).ToArray());
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        };

        var gmTest = new GainMapImage(baseBmp, mapBmp, meta);
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        const double bgR = 0.2, bgG = 0.3, bgB = 0.4;
        var options = new RenderOptions
        {
            Background = Color.FromLinear(bgR, bgG, bgB, 1.0),
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 },
        };

        // Decode baseBmp's own bytes to premultiplied linear sRGB in double for exact reference comparison.
        var baseLin = new (double R, double G, double B, double A)[size * size];
        var bp = baseBmp.Pixels;
        for (var i = 0; i < size * size; i++)
        {
            var r = bp[i * 4] / 255.0;
            var g = bp[i * 4 + 1] / 255.0;
            var b = bp[i * 4 + 2] / 255.0;
            var a = alpha == BitmapAlpha.Opaque ? 1.0 : bp[i * 4 + 3] / 255.0;
            baseLin[i] = alpha switch
            {
                BitmapAlpha.Opaque => (ColorReference.Decode(r), ColorReference.Decode(g), ColorReference.Decode(b), 1.0),
                BitmapAlpha.Straight => (ColorReference.Decode(r) * a, ColorReference.Decode(g) * a, ColorReference.Decode(b) * a, a),
                BitmapAlpha.PremultipliedLinear => (ColorReference.Decode(r), ColorReference.Decode(g), ColorReference.Decode(b), a),
                BitmapAlpha.PremultipliedEncoded => a == 0.0
                    ? (ColorReference.Decode(r), ColorReference.Decode(g), ColorReference.Decode(b), 0.0)
                    : (ColorReference.Decode(Math.Min(r / a, 1.0)) * a, ColorReference.Decode(Math.Min(g / a, 1.0)) * a, ColorReference.Decode(Math.Min(b / a, 1.0)) * a, a),
                _ => throw new ArgumentOutOfRangeException(nameof(alpha)),
            };
        }

        // Level 0 (1:1) and Level 1 (1:2 halved with LinearMipmap so pixel centers sample Level 1 directly).
        foreach (var level in new[] { 0, 1 })
        {
            var drawSize = size >> level;
            var target = new WritableBitmap(new(drawSize, drawSize), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var rec = new PictureRecorder();
            rec.DrawImage(gmTest, new(0, 0, drawSize, drawSize), new ImageOptions { Filter = ImageFilter.LinearMipmap });
            renderer.Render(target, rec, options);
            var actualBmp = target.ToBitmap();

            for (var y = 0; y < drawSize; y++)
            {
                for (var x = 0; x < drawSize; x++)
                {
                    (double R, double G, double B, double A) src;
                    if (level == 0)
                    {
                        src = baseLin[y * size + x];
                    }
                    else
                    {
                        var p00 = baseLin[(2 * y) * size + (2 * x)];
                        var p10 = baseLin[(2 * y) * size + (2 * x + 1)];
                        var p01 = baseLin[(2 * y + 1) * size + (2 * x)];
                        var p11 = baseLin[(2 * y + 1) * size + (2 * x + 1)];
                        src = ((p00.R + p10.R + p01.R + p11.R) * 0.25, (p00.G + p10.G + p01.G + p11.G) * 0.25, (p00.B + p10.B + p01.B + p11.B) * 0.25, (p00.A + p10.A + p01.A + p11.A) * 0.25);
                    }
                    double pr, pg, pb;
                    if (src.A > 0.0)
                    {
                        var (gr, gg, gb, _) = GainMapReference.ApplyPixel((src.R / src.A, src.G / src.A, src.B / src.A, src.A), (1.0, 1.0, 1.0), meta, baseBmp.Format, 4.0);
                        (pr, pg, pb) = (gr * src.A, gg * src.A, gb * src.A);
                    }
                    else
                    {
                        (pr, pg, pb) = (src.R * 4.0, src.G * 4.0, src.B * 4.0);
                    }
                    var (cr, cg, cb) = (pr + bgR * (1.0 - src.A), pg + bgG * (1.0 - src.A), pb + bgB * (1.0 - src.A));
                    var exp = OutputColorReference.Convert(cr, cg, cb, 1.0, ColorPrimaries.Srgb, OutputCurve.Linear, ToneCurve.DefaultWhiteLevel, 4.0,
                        isPremultiplied: false, isOpaque: true, isHardwareSrgb: false, isUnsignedFloat: false);
                    var act = OutputColorReference.ReadRaw(actualBmp, x, y);
                    AssertHalfClose(exp.R, act.R, $"{alpha} L{level} ({x},{y}) R");
                    AssertHalfClose(exp.G, act.G, $"{alpha} L{level} ({x},{y}) G");
                    AssertHalfClose(exp.B, act.B, $"{alpha} L{level} ({x},{y}) B");
                }
            }
        }
    }

    [TestMethod]
    public void NonColorMapHalving_AveragesRawValuesWithoutSrgbCurve()
    {
        // Alternating 0 and 255 in 4x4 gray map: raw linear average is 127.5 -> 128, whereas sRGB-linearized average would be ~188.
        var raw = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            raw[i] = ((i + (i / 4)) & 1) == 0 ? (byte)0 : (byte)255;
        }
        var map = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, raw);
        var pyramid = new GainMapRawPyramid(map);
        pyramid.Prepare(1);
        ref readonly var level1 = ref pyramid.GetLevel(1);
        Assert.AreEqual(new Size32(2, 2), level1.Size);
        foreach (var b in level1.Bytes)
        {
            Assert.IsLessThanOrEqualTo(1, Math.Abs(b - 128), $"Expected ~128 (raw linear average), got {b} (sRGB average would be ~188).");
        }
    }

    [TestMethod]
    public void SrgbTargetWithHeadroomSet_CapsAtOne_AndToneMapsHdrBase()
    {
        // HDR base (BaseHeadroom=4, AlternateHeadroom=1, Min=0, Max=2) with full gain map (255):
        // when sRGB caps Headroom at 1, weight is -1 and linear brightness scales by 2^-2 = 1/4.
        var basePixels = new byte[16];
        for (var i = 0; i < 16; i += 4)
        {
            (basePixels[i], basePixels[i + 1], basePixels[i + 2], basePixels[i + 3]) = (200, 200, 200, 255);
        }
        var baseBmp = new Bitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, basePixels);
        var mapBmp = new Bitmap(new(2, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255, 255, 255, 255]);
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            BaseHeadroom = 4.0,
            AlternateHeadroom = 1.0,
        };
        var image = new GainMapImage(baseBmp, mapBmp, meta);

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var rec = new PictureRecorder();
        rec.DrawImage(image, new(0, 0, 2, 2));

        var tNull = new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var tCap4 = new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        var tCap1 = new WritableBitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        renderer.Render(tNull, rec, new() { Background = Drawing.Colors.Black });
        renderer.Render(tCap4, rec, new() { Background = Drawing.Colors.Black, Output = new() { Headroom = 4.0 } });
        renderer.Render(tCap1, rec, new() { Background = Drawing.Colors.Black, Output = new() { Headroom = 1.0 } });

        Assert.AreEqual((byte)200, tNull.ToBitmap().Pixels[0]);
        Assert.AreEqual(tCap1.ToBitmap().Pixels[0], tCap4.ToBitmap().Pixels[0]);
        Assert.IsLessThan((byte)130, tCap4.ToBitmap().Pixels[0]); // ~1/4 linear light => ~107 sRGB byte
    }

    [TestMethod]
    public void MovingHeadroom_AllocatesNothingInSteadyState()
    {
        var baseBmp = new Bitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(64, 64));
        var mapBmp = CreateMapBitmap(32, 32, threeChannel: false);
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        };
        var image = new GainMapImage(baseBmp, mapBmp, meta);
        var recorder = new PictureRecorder();
        recorder.DrawImage(image, new(0, 0, 32, 32)); // level 1
        var picture = recorder.Finish();

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(32, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);

        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrames, DrawFrames));

        void DrawFrames()
        {
            for (var i = 0; i < 16; i++)
            {
                renderer.Render(target, picture, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.2 + i * 0.15 } });
            }
        }
    }

    [TestMethod]
    public void Containers_PictureImage_Plane_ImageSlot_DrawingSurface()
    {
        var baseBmp = new Bitmap(new(16, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(16, 16));
        var mapBmp = new Bitmap(new(16, 16), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 256).ToArray());
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        };
        var image = new GainMapImage(baseBmp, mapBmp, meta);
        var renderer = new BitmapRenderer { MaxThreads = 1 };

        // Direct reference at H=2 and H=4.
        var recDirect = new PictureRecorder();
        recDirect.DrawImage(image, new(0, 0, 16, 16));
        var picDirect = recDirect.Finish();

        var directH2 = RenderF16(renderer, picDirect, 2.0);
        var directH4 = RenderF16(renderer, picDirect, 4.0);
        Assert.IsGreaterThan(directH2.R + 0.2, directH4.R);

        // 1. PictureImage containing GainMapImage updates when Headroom changes.
        var picImg = new PictureImage(picDirect, new(0, 0, 16, 16), new(16, 16));
        var recPicImg = new PictureRecorder();
        recPicImg.DrawImage(picImg, new(0, 0, 16, 16));
        var outerPicImg = recPicImg.Finish();
        var piH2 = RenderF16(renderer, outerPicImg, 2.0);
        var piH4 = RenderF16(renderer, outerPicImg, 4.0);
        AssertHalfClose(directH2.R, piH2.R, "PictureImage H=2");
        AssertHalfClose(directH4.R, piH4.R, "PictureImage H=4");

        // 2. Paged Plane containing GainMapImage matches direct draw at the same headroom.
        var recPlane = new PictureRecorder();
        using (recPlane.Plane(Matrix4x4F64.Identity, new PlaneOptions { Scale = 1.0 }))
        {
            recPlane.DrawImage(image, new(0, 0, 16, 16));
        }
        var picPlane = recPlane.Finish();
        var planeH4 = RenderF16(renderer, picPlane, 4.0);
        AssertHalfClose(directH4.R, planeH4.R, "Plane H=4");

        // 3. ImageSlot holding GainMapImage matches direct draw (and also inside a PictureImage).
        var slot = new ImageSlot(new(16, 16));
        slot.SetContent(image);
        var recSlot = new PictureRecorder();
        recSlot.DrawImage(slot, new(0, 0, 16, 16));
        var picSlot = recSlot.Finish();
        var slotH4 = RenderF16(renderer, picSlot, 4.0);
        AssertHalfClose(directH4.R, slotH4.R, "ImageSlot H=4");

        var slotPicImg = new PictureImage(picSlot, new(0, 0, 16, 16), new(16, 16));
        var recSlotPicImg = new PictureRecorder();
        recSlotPicImg.DrawImage(slotPicImg, new(0, 0, 16, 16));
        var slotPiH2 = RenderF16(renderer, recSlotPicImg.Finish(), 2.0);
        AssertHalfClose(directH2.R, slotPiH2.R, "PictureImage(ImageSlot(GainMap)) H=2");

        // 4. DrawingSurface has no headroom, so it always draws Base.
        using var surface = renderer.CreateSurface(new(16, 16));
        surface.Render(picDirect);
        var recSurface = new PictureRecorder();
        recSurface.DrawImage(surface.View, new(0, 0, 16, 16));
        var surfH4 = RenderF16(renderer, recSurface.Finish(), 4.0);
        var baseOnly = RenderF16(renderer, picDirect, null);
        AssertHalfClose(baseOnly.R, surfH4.R, "DrawingSurface shows Base");
    }

    [TestMethod]
    public void DisplayP3Base_AndAdditiveZeroAlphaF16_MatchExactReference()
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var options = new RenderOptions
        {
            Background = Drawing.Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 },
        };

        // 1. Rgba8DisplayP3 base with Automatic primaries (applies gain in Display P3).
        var p3Base = new Bitmap(new(8, 8), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, CreateGradientBytes(8, 8));
        var map = CreateMapBitmap(4, 4, threeChannel: true);
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0, MaxStops = 1.5, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0, MaxStops = 1.2, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
            Primaries = ColorPrimaries.Automatic,
        };
        var p3Gm = new GainMapImage(p3Base, map, meta);
        var recP3 = new PictureRecorder();
        recP3.DrawImage(p3Gm, new(0, 0, 8, 8), new ImageOptions { Filter = ImageFilter.Nearest });
        var tP3 = new WritableBitmap(new(8, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        renderer.Render(tP3, recP3, options);
        var actualP3 = tP3.ToBitmap();
        var refPixels = GainMapReference.ApplyImage(p3Gm, 4.0);
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var exp = refPixels[y * 8 + x];
                var clipped = OutputColorReference.Convert(exp.R, exp.G, exp.B, 1.0, ColorPrimaries.Srgb, OutputCurve.Linear, ToneCurve.DefaultWhiteLevel, 4.0,
                    isPremultiplied: false, isOpaque: true, isHardwareSrgb: false, isUnsignedFloat: false);
                var act = OutputColorReference.ReadRaw(actualP3, x, y);
                AssertHalfClose(clipped.R, act.R, $"P3 ({x},{y}) R");
                AssertHalfClose(clipped.G, act.G, $"P3 ({x},{y}) G");
                AssertHalfClose(clipped.B, act.B, $"P3 ({x},{y}) B");
            }
        }

        // 2. RgbaF16Linear PremultipliedLinear base with additive zero-alpha light (0.5, 0.25, 0.0, 0.0).
        var halfs = new Half[8 * 8 * 4];
        for (var i = 0; i < halfs.Length; i += 4)
        {
            halfs[i] = (Half)0.5f;
            halfs[i + 1] = (Half)0.25f;
            halfs[i + 2] = (Half)0.0f;
            halfs[i + 3] = (Half)0.0f;
        }
        var f16Base = new Bitmap(new(8, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, MemoryMarshal.AsBytes(halfs.AsSpan()).ToArray());
        var fullMap = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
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
        var c = RenderF16(renderer, recF16.Finish(), 4.0);
        AssertHalfClose(2.0, c.R, "Additive zero-alpha R");
        AssertHalfClose(1.0, c.G, "Additive zero-alpha G");
        AssertHalfClose(0.0, c.B, "Additive zero-alpha B");
    }

    [TestMethod]
    public void LargeOddBitmapOver16384_PartialLevelsMatchExactMapCoordinates()
    {
        // Bitmap longer than 16,384 pixels with odd dimensions (16,387 x 5) and odd 1/4 map (4,097 x 3):
        // CPU ImagePyramid uses PartialLevels (2^L squares from level 0 via ImageReducer).
        const int bw = 16387, bh = 5, mw = 4097, mh = 3;
        var baseBytes = Enumerable.Repeat((byte)255, bw * bh * 4).ToArray();
        var mapBytes = new byte[mw * mh];
        for (var y = 0; y < mh; y++)
        {
            for (var x = 0; x < mw; x++)
            {
                // Left half 0 (gain 1x), right half 255 (gain 4x), with a sharp step at the middle.
                mapBytes[y * mw + x] = x < mw / 2 ? (byte)0 : (byte)255;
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

        // Verify ImagePyramid actually has PartialLevels > 0 for this > 16,384 px image.
        var pyramid = new ImagePyramid(gm, 1.0);
        Assert.IsGreaterThan(0, pyramid.PartialLevels, "Expected PartialLevels > 0 for > 16,384 px base.");

        // Draw shrunk 4x (uses level 2 with 2^2 squares): left must be 1.0, right must be 4.0!
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        const int tw = 4097, th = 2;
        var target = new WritableBitmap(new(tw, th), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, tw, th));
        renderer.Render(target, rec, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
        var bmp = target.ToBitmap();

        AssertHalfClose(1.0, OutputColorReference.ReadRaw(bmp, 10, 0).R, "Odd >16384 left R");
        AssertHalfClose(4.0, OutputColorReference.ReadRaw(bmp, tw - 10, 0).R, "Odd >16384 right R");
    }

    [TestMethod]
    public void Large16384GrayBase_StepsFirstLevelAndReportsImageSize()
    {
        // Repro for Astra Finding 9: 16384x16384 Gray8Srgb base (256 MiB) needs 2,147,483,648 bytes for applied R16F (> int.MaxValue).
        // The applied pyramid must step to the first level that fits (8192x8192) and report RenderLimitKinds.ImageSize on a 1:1 draw.
        var baseBmp = new Bitmap(new(16384, 16384), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, new byte[16384 * 16384]);
        var mapBmp = new Bitmap(new(1, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255]);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(4, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { Source = new(0, 0, 4, 4) });
        var result = renderer.Render(target, rec, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
        Assert.AreNotEqual(RenderLimitKinds.None, result.ReducedBy & RenderLimitKinds.ImageSize, "Expected RenderLimitKinds.ImageSize when level 0 does not fit.");
    }

    [TestMethod]
    public void RedrawHistory_StaticWithSameHeadroom_InvalidatesWhenHeadroomChanges()
    {
        var baseBmp = new Bitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(8, 8));
        var mapBmp = new Bitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var image = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var rec = new PictureRecorder();
        rec.DrawImage(image, new(0, 0, 8, 8));
        var pic = rec.Finish();
        var size = new Size32(8, 8);

        var history = new RedrawHistory();
        history.Update(pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
        _ = history.GetArea(size, 0);
        history.EndFrame(default);

        // Same headroom -> no changes!
        history.Update(pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
        Assert.IsFalse(history.HasChanges(size));

        // Changed headroom -> full redraw!
        history.Update(pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 3.0 } });
        Assert.IsTrue(history.HasChanges(size));
    }

    private static (double R, double G, double B, double A) RenderF16(BitmapRenderer renderer, Picture picture, double? headroom)
    {
        var target = new WritableBitmap(new(16, 16), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        renderer.Render(target, picture, new()
        {
            Background = Drawing.Colors.Black,
            Output = headroom is { } h ? new OutputColor { Curve = OutputCurve.Linear, Headroom = h } : default,
        });
        return OutputColorReference.ReadRaw(target.ToBitmap(), 8, 8);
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

    private static (double R, double G, double B) ReadSrgbLinear(byte[] pixels, int width, int x, int y)
    {
        var i = (y * width + x) * 4;
        return (DecodeSrgb(pixels[i] / 255.0), DecodeSrgb(pixels[i + 1] / 255.0), DecodeSrgb(pixels[i + 2] / 255.0));

        static double DecodeSrgb(double s) => s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    private static (double R, double G, double B) SampleMapExact(Bitmap map, int bx, int by, int bw, int bh)
    {
        var mw = map.Width;
        var mh = map.Height;
        var mx = ((bx + 0.5) * mw) / bw - 0.5;
        var my = ((by + 0.5) * mh) / bh - 0.5;
        var ix = (int)Math.Floor(mx);
        var iy = (int)Math.Floor(my);
        var fx = mx - ix;
        var fy = my - iy;
        var x0 = Math.Clamp(ix, 0, mw - 1);
        var x1 = Math.Clamp(ix + 1, 0, mw - 1);
        var y0 = Math.Clamp(iy, 0, mh - 1);
        var y1 = Math.Clamp(iy + 1, 0, mh - 1);

        var p00 = ReadMap(map, x0, y0);
        var p10 = ReadMap(map, x1, y0);
        var p01 = ReadMap(map, x0, y1);
        var p11 = ReadMap(map, x1, y1);
        return (
            Lerp(Lerp(p00.R, p10.R, fx), Lerp(p01.R, p11.R, fx), fy),
            Lerp(Lerp(p00.G, p10.G, fx), Lerp(p01.G, p11.G, fx), fy),
            Lerp(Lerp(p00.B, p10.B, fx), Lerp(p01.B, p11.B, fx), fy));

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        static (double R, double G, double B) ReadMap(Bitmap m, int x, int y)
        {
            var row = m.GetRow(y);
            if (m.Format == BitmapFormat.Gray8Srgb)
            {
                var v = row[x] / 255.0;
                return (v, v, v);
            }
            var i = x * 4;
            return (row[i] / 255.0, row[i + 1] / 255.0, row[i + 2] / 255.0);
        }
    }

    [TestMethod]
    [DataRow("PatternSource")]
    [DataRow("TintColor")]
    [DataRow("Pixelated")]
    public void PatternSource_TintColor_AndPixelated(string mode)
    {
        const int bw = 16, bh = 8;
        var baseBytes = CreateGradientBytes(bw, bh);
        // Make left half semi-transparent (alpha = 128) for TintColor coverage.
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
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        };
        var gm = new GainMapImage(baseBmp, mapBmp, meta);
        var options = new RenderOptions { Background = Drawing.Colors.Black, Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 4.0 } };
        var renderer = new BitmapRenderer { MaxThreads = 1 };

        if (mode == "PatternSource")
        {
            // Repeat the right-half tile (x in [8, 16), y in [2, 6)) where map == 255 (4x gain).
            var rec = new PictureRecorder();
            rec.FillRect(new(0, 0, 16, 8), new ImagePattern(gm)
            {
                Source = new(8, 2, 16, 6),
                TileX = ImageTile.Repeat,
                TileY = ImageTile.Repeat,
                Filter = ImageFilter.Nearest,
            });
            var target = new WritableBitmap(new(16, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            renderer.Render(target, rec, options);
            var actual = target.ToBitmap();
            var refPixels = GainMapReference.ApplyImage(gm, 4.0);
            for (var y = 0; y < 8; y++)
            {
                for (var x = 0; x < 16; x++)
                {
                    var sx = 8 + ((x - 8) & 7);
                    var sy = 2 + ((y - 2) & 3);
                    var r = refPixels[sy * bw + sx];
                    var exp = OutputColorReference.Convert(r.R, r.G, r.B, 1.0, ColorPrimaries.Srgb, OutputCurve.Linear, ToneCurve.DefaultWhiteLevel, 4.0,
                        isPremultiplied: false, isOpaque: true, isHardwareSrgb: false, isUnsignedFloat: false);
                    var act = OutputColorReference.ReadRaw(actual, x, y);
                    AssertHalfClose(exp.R, act.R, $"PatternSource ({x},{y}) R");
                    AssertHalfClose(exp.G, act.G, $"PatternSource ({x},{y}) G");
                    AssertHalfClose(exp.B, act.B, $"PatternSource ({x},{y}) B");
                }
            }
        }
        else if (mode == "TintColor")
        {
            // Only alpha counts: TintColor must skip the gain map and use Base directly.
            var tint = Color.FromLinear(0.3, 0.6, 0.9, 1.0);
            var rec = new PictureRecorder();
            rec.DrawImage(gm, new(0, 0, bw, bh), new ImageOptions { TintColor = tint, Filter = ImageFilter.Nearest });
            var target = new WritableBitmap(new(bw, bh), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            renderer.Render(target, rec, options);
            var actual = target.ToBitmap();
            var left = OutputColorReference.ReadRaw(actual, 2, 2);
            var right = OutputColorReference.ReadRaw(actual, 12, 2);
            var aHalf = 128.0 / 255.0;
            AssertHalfClose(0.3 * aHalf, left.R, "TintColor half-alpha R");
            AssertHalfClose(0.6 * aHalf, left.G, "TintColor half-alpha G");
            AssertHalfClose(0.9 * aHalf, left.B, "TintColor half-alpha B");
            AssertHalfClose(0.3, right.R, "TintColor opaque R (must not apply 4x gain)");
            AssertHalfClose(0.6, right.G, "TintColor opaque G (must not apply 4x gain)");
            AssertHalfClose(0.9, right.B, "TintColor opaque B (must not apply 4x gain)");
        }
        else
        {
            // Pixelated upscale 4x of a 2x1 gain-applied pattern keeps crisp step between the two texels.
            var rec = new PictureRecorder();
            rec.FillRect(new(0, 0, 16, 8), new ImagePattern(gm)
            {
                Source = new(7, 0, 9, 2),
                Transform = Matrix3x2F64.CreateFromRects(new(7, 0, 9, 2), new(0, 0, 16, 8)),
                Filter = ImageFilter.Pixelated,
            });
            var target = new WritableBitmap(new(16, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            renderer.Render(target, rec, options);
            var actual = target.ToBitmap();
            var refPixels = GainMapReference.ApplyImage(gm, 4.0);
            var leftExp = refPixels[7]; // map = 0 -> 1x
            var rightExp = refPixels[8]; // map = 255 -> 4x
            AssertHalfClose(leftExp.R, OutputColorReference.ReadRaw(actual, 2, 1).R, "Pixelated left texel R");
            AssertHalfClose(rightExp.R, OutputColorReference.ReadRaw(actual, 12, 1).R, "Pixelated right texel R");
            Assert.IsGreaterThan(leftExp.R * 2.5, OutputColorReference.ReadRaw(actual, 12, 1).R);
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Gray8Srgb)]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    public void ImageReducer_ReduceRaw_MatchesReduceRawRegion_BitForBit(BitmapFormat format)
    {
        var bpp = format.BytesPerPixel;
        var rng = new Random(format == BitmapFormat.Gray8Srgb ? 12345 : 67890);

        foreach (var maxHelpers in new[] { 0, 7 })
        {
            var reducer = new ImageReducer(costPerHelper: 1) { MaxHelpers = maxHelpers };

            // Full pyramids across odd/even/thin sizes, including sizes that cross RawSplitLevel (6) up to level 9.
            foreach (var size in new Size32[] { new(1, 17), new(17, 1), new(33, 19), new(129, 65), new(257, 131), new(513, 300) })
            {
                var src = new byte[size.Width * size.Height * bpp];
                rng.NextBytes(src);
                if (bpp == 4)
                {
                    for (var i = 3; i < src.Length; i += 4)
                    {
                        src[i] = 255;
                    }
                }
                var fullArea = new Rect32(Point32.Zero, size);
                var maxLevel = GainMapMapping.GetMaxPartialLevel(size);
                var totalLen = checked((int)ImageReducer.GetLength(bpp, fullArea, 1, maxLevel));
                var actualAll = new byte[totalLen];
                reducer.ReduceRaw(src, size, format, fullArea, 1, maxLevel, actualAll);

                var offset = 0;
                for (var lvl = 1; lvl <= maxLevel; lvl++)
                {
                    var lvlSize = ImageReducer.GetPixels(fullArea, lvl).Size;
                    var len = lvlSize.Width * lvlSize.Height * bpp;
                    var expected = new byte[len];
                    GainMapKernels.ReduceRawRegion(src, size, format, lvl, new(Point32.Zero, lvlSize), expected);
                    Assert.IsTrue(
                        actualAll.AsSpan(offset, len).SequenceEqual(expected),
                        $"Full pyramid mismatch for {format} {size.Width}x{size.Height} level {lvl} helpers={maxHelpers}");
                    offset += len;
                }
            }

            // Single level > RawSplitLevel (level 8) and two-level next pairs crossing split boundary (5+6, 6+7, 7+8).
            {
                var size = new Size32(515, 293);
                var src = new byte[size.Width * size.Height * bpp];
                rng.NextBytes(src);
                var fullArea = new Rect32(Point32.Zero, size);

                var s8 = ImageReducer.GetPixels(fullArea, 8).Size;
                var actual8 = new byte[s8.Width * s8.Height * bpp];
                var expected8 = new byte[actual8.Length];
                reducer.ReduceRaw(src, size, format, fullArea, 8, 1, actual8);
                GainMapKernels.ReduceRawRegion(src, size, format, 8, new(Point32.Zero, s8), expected8);
                Assert.IsTrue(actual8.AsSpan().SequenceEqual(expected8), $"Single level 8 mismatch helpers={maxHelpers}");

                foreach (var first in new[] { 5, 6, 7 })
                {
                    var sa = ImageReducer.GetPixels(fullArea, first).Size;
                    var sb = ImageReducer.GetPixels(fullArea, first + 1).Size;
                    var aBuf = new byte[sa.Width * sa.Height * bpp];
                    var bBuf = new byte[sb.Width * sb.Height * bpp];
                    var aExp = new byte[aBuf.Length];
                    var bExp = new byte[bBuf.Length];
                    reducer.ReduceRaw(src, size, format, fullArea, first, 2, aBuf, next: bBuf);
                    GainMapKernels.ReduceRawRegion(src, size, format, first, new(Point32.Zero, sa), aExp);
                    GainMapKernels.ReduceRawRegion(src, size, format, first + 1, new(Point32.Zero, sb), bExp);
                    Assert.IsTrue(aBuf.AsSpan().SequenceEqual(aExp), $"Pair first={first} A mismatch helpers={maxHelpers}");
                    Assert.IsTrue(bBuf.AsSpan().SequenceEqual(bExp), $"Pair first={first} B mismatch helpers={maxHelpers}");
                }

                // Non-zero aligned sub-area at level 2 and level 7 (crossing split).
                foreach (var lvl in new[] { 2, 7 })
                {
                    var step = 1 << lvl;
                    var sub = new Rect32(step, step, size.Width, size.Height);
                    var subPixels = ImageReducer.GetPixels(sub, lvl);
                    var actSub = new byte[subPixels.Width * subPixels.Height * bpp];
                    var expSub = new byte[actSub.Length];
                    reducer.ReduceRaw(src, size, format, sub, lvl, 1, actSub);
                    GainMapKernels.ReduceRawRegion(src, size, format, lvl, subPixels, expSub);
                    Assert.IsTrue(actSub.AsSpan().SequenceEqual(expSub), $"Sub-area level {lvl} mismatch helpers={maxHelpers}");
                }
            }
        }
    }

    [TestMethod]
    public void GainMapKernels_ApplyLevelSimdAndThreaded_MatchesScalar()
    {
        var rng = new Random(20261227);
        var threaded = new GainMapRows(costPerHelper: 1) { MaxHelpers = 7 };

        var cases = new (int W, int H, BitmapFormat BaseFmt, BitmapAlpha Alpha, BitmapFormat MapFmt, GainMapMetadata Meta, double Weight)[]
        {
            // Fast path: opaque sRGB + uniform gray map + gamma = 1, covering odd widths & 4-wide tail.
            (1, 3, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.0, ColorPrimaries.Automatic), 0.75),
            (2, 5, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.0, ColorPrimaries.Automatic), 1.0),
            (3, 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.0, ColorPrimaries.Automatic), 0.5),
            (129, 37, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.0, ColorPrimaries.Automatic), 0.85),
            // Non-unit gamma + uniform gray map + negative weight (HDR base).
            (67, 35, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.4, ColorPrimaries.Automatic), -0.65),
            // Color space matrices (Display P3 / Rec. 2020) + uniform gray map.
            (53, 33, BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque, BitmapFormat.Gray8Srgb, UniformMeta(1.2, ColorPrimaries.Rec2020), 0.9),
            // Translucent bases with alpha == 0 pixels.
            (45, 34, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, BitmapFormat.Gray8Srgb, UniformMeta(1.0, ColorPrimaries.DisplayP3), 0.8),
            (45, 34, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear, BitmapFormat.Gray8Srgb, UniformMeta(1.3, ColorPrimaries.Srgb), 0.7),
            // 3-channel RGB map with gamma = 1 and with per-channel gammas.
            (51, 36, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, BitmapFormat.Rgba8Srgb, UniformMeta(1.0, ColorPrimaries.Srgb), 0.8),
            (51, 36, BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, BitmapFormat.Rgba8Srgb, PerChannelMeta(ColorPrimaries.Rec2020), 0.6),
        };

        foreach (var c in cases)
        {
            var baseBytes = new byte[c.W * c.H * c.BaseFmt.BytesPerPixel];
            if (c.BaseFmt == BitmapFormat.RgbaF16Linear)
            {
                var halves = MemoryMarshal.Cast<byte, Half>(baseBytes);
                for (var i = 0; i < c.W * c.H; i++)
                {
                    var a = i % 11 == 0 ? 0f : (float)rng.NextDouble();
                    halves[i * 4] = (Half)((float)rng.NextDouble() * a);
                    halves[i * 4 + 1] = (Half)((float)rng.NextDouble() * a);
                    halves[i * 4 + 2] = (Half)((float)rng.NextDouble() * a);
                    halves[i * 4 + 3] = (Half)a;
                }
            }
            else
            {
                rng.NextBytes(baseBytes);
                for (var i = 0; i < c.W * c.H; i++)
                {
                    if (c.Alpha == BitmapAlpha.Opaque)
                    {
                        baseBytes[i * 4 + 3] = 255;
                    }
                    else if (i % 9 == 0)
                    {
                        baseBytes[i * 4 + 3] = 0;
                    }
                }
            }

            var mapSize = new Size32(Math.Max(1, c.W / 2), Math.Max(1, c.H / 2));
            var mapBytes = new byte[mapSize.Width * mapSize.Height * c.MapFmt.BytesPerPixel];
            rng.NextBytes(mapBytes);
            // Force exact 0 and 255 extremes in the map.
            mapBytes[0] = 0;
            mapBytes[^1] = 255;

            var basePixels = new ImagePixels(baseBytes, new(c.W, c.H), c.BaseFmt, c.Alpha);
            var mapPixels = new ImagePixels(mapBytes, mapSize, c.MapFmt, BitmapAlpha.Opaque);
            var mapping = GainMapMapping.ForWholeLevel(basePixels.Size, mapSize, 0, basePixels.Size, GainMapMapping.GetLevelOffset(basePixels.Size, mapSize));

            var outScalar = new byte[c.W * c.H * 8];
            var outSimd = new byte[outScalar.Length];
            var outThreaded = new byte[outScalar.Length];

            GainMapReference.ApplyLevelScalar(basePixels, mapPixels, mapping, c.Meta, c.BaseFmt, c.Weight, outScalar);
            new GainMapRows().Apply(basePixels, mapPixels, mapping, c.Meta, c.BaseFmt, c.Weight, outSimd);
            threaded.Apply(basePixels, mapPixels, mapping, c.Meta, c.BaseFmt, c.Weight, outThreaded);

            // Multi-threaded GainMapRows must be bit-for-bit identical to single-threaded SIMD GainMapRows.
            Assert.IsTrue(outSimd.AsSpan().SequenceEqual(outThreaded), $"Threaded vs single-threaded mismatch on {c.W}x{c.H} {c.BaseFmt} {c.MapFmt}");

            // SIMD VectorMath.Pow/Exp2 matches scalar MathF.Pow to within half-float ULP (1e-3 relative).
            var sHalf = MemoryMarshal.Cast<byte, Half>(outScalar);
            var vHalf = MemoryMarshal.Cast<byte, Half>(outSimd);
            for (var i = 0; i < sHalf.Length; i++)
            {
                var exp = (float)sHalf[i];
                var act = (float)vHalf[i];
                var tol = Math.Max(1e-4f, Math.Abs(exp) * 2e-3f);
                Assert.IsLessThanOrEqualTo(tol, Math.Abs(exp - act), $"SIMD vs scalar mismatch at half[{i}] on {c.W}x{c.H} {c.BaseFmt}/{c.MapFmt}: simd={act} scalar={exp}");
            }
        }

        static GainMapMetadata UniformMeta(double gamma, ColorPrimaries primaries) => new()
        {
            Red = new() { MinStops = -0.5, MaxStops = 2.5, Gamma = gamma, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = -0.5, MaxStops = 2.5, Gamma = gamma, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = -0.5, MaxStops = 2.5, Gamma = gamma, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
            Primaries = primaries,
        };

        static GainMapMetadata PerChannelMeta(ColorPrimaries primaries) => new()
        {
            Red = new() { MinStops = -0.2, MaxStops = 2.0, Gamma = 0.8, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.5, Gamma = 1.0, BaseOffset = 1.0 / 32.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = -0.5, MaxStops = 1.8, Gamma = 1.5, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 32.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
            Primaries = primaries,
        };
    }

    [TestMethod]
    public void MovingHeadroom_MultiThreaded_AllocatesNothingInSteadyState()
    {
        var baseBmp = new Bitmap(new(256, 192), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(256, 192));
        var mapBmp = CreateMapBitmap(64, 48, threeChannel: false);
        var meta = new GainMapMetadata
        {
            Red = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Green = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
            BaseHeadroom = 1.0,
            AlternateHeadroom = 4.0,
        };
        var gm = new GainMapImage(baseBmp, mapBmp, meta);
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 256, 192));
        var picture = rec.Finish();

        var renderer = new BitmapRenderer { MaxThreads = 8 };
        var target = new WritableBitmap(new(256, 192), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var headroom = 2.0;

        // Warm up workers and buffers across several headroom changes before measuring steady-state allocations.
        for (var i = 0; i < 4; i++)
        {
            renderer.Render(target, picture, new RenderOptions
            {
                Background = Drawing.Colors.Black,
                Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 1.5 + i * 0.4 },
            });
        }

        var allocated = AllocatedBytes.Count(
            fillPools: () =>
            {
                headroom = headroom == 2.0 ? 3.0 : 2.0;
                renderer.Render(target, picture, new RenderOptions
                {
                    Background = Drawing.Colors.Black,
                    Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = headroom },
                });
            },
            action: () =>
            {
                headroom = headroom == 2.0 ? 3.0 : 2.0;
                renderer.Render(target, picture, new RenderOptions
                {
                    Background = Drawing.Colors.Black,
                    Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = headroom },
                });
            });
        Assert.AreEqual(0L, allocated, $"Multi-threaded moving headroom allocated {allocated} bytes in steady state.");
    }

    [TestMethod]
    public void MaxHeadroom_Validation_RecordedBytes_AndComparison()
    {
        var bmp = new Bitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, CreateGradientBytes(8, 8));

        // Invalid values throw ArgumentOutOfRangeException on both ImageOptions and ImagePattern.
        foreach (var bad in new[] { 0.0, 0.99, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageOptions { MaxHeadroom = bad });
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImagePattern(bmp) { MaxHeadroom = bad });
        }

        // RecordedBytes must NOT grow when MaxHeadroom is unset, and grows by exactly 1 double (8 bytes) when set.
        var recDefault = new PictureRecorder();
        recDefault.DrawImage(bmp, new(0, 0, 8, 8));
        var bytesDefault = recDefault.RecordedBytes;

        var recExplicitNull = new PictureRecorder();
        recExplicitNull.DrawImage(bmp, new(0, 0, 8, 8), new ImageOptions { MaxHeadroom = null });
        Assert.AreEqual(bytesDefault, recExplicitNull.RecordedBytes, "Unset MaxHeadroom must add 0 recorded bytes.");

        var recCapped = new PictureRecorder();
        recCapped.DrawImage(bmp, new(0, 0, 8, 8), new ImageOptions { MaxHeadroom = 2.0 });
        Assert.AreEqual(bytesDefault + sizeof(double), recCapped.RecordedBytes, "Setting MaxHeadroom must add exactly 8 bytes.");

        // PictureComparer detects MaxHeadroom changes.
        var recOther = new PictureRecorder();
        recOther.DrawImage(bmp, new(0, 0, 8, 8), new ImageOptions { MaxHeadroom = 3.0 });
        var comparer = new PictureComparer();
        var picA = recCapped.Finish();
        var picB = recOther.Finish();
        var picNone = recDefault.Finish();
        Assert.IsFalse(comparer.Compare(picA.Content, picB.Content, Matrix3x2F64.Identity, new()).IsEmpty);
        Assert.IsFalse(comparer.Compare(picA.Content, picNone.Content, Matrix3x2F64.Identity, new()).IsEmpty);
    }

    [TestMethod]
    public void MaxHeadroom_OnlyLowers_AndSupportsTwoCapsInOneFrame()
    {
        var baseBmp = new Bitmap(new(4, 4), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 64).ToArray());
        var mapBmp = new Bitmap(new(4, 4), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });

        // Two draws (DrawImage + ImagePattern) with different MaxHeadroom in the same frame, plus an ImageSlot forwarding MaxHeadroom.
        var slot = new ImageSlot(new(4, 4));
        slot.SetContent(gm);
        var rec = new PictureRecorder();
        rec.DrawImage(gm, new(0, 0, 4, 4), new ImageOptions { MaxHeadroom = 1.5, Filter = ImageFilter.Nearest });
        rec.FillRect(new(4, 0, 8, 4), new ImagePattern(gm) { MaxHeadroom = 3.0, Filter = ImageFilter.Nearest });
        rec.DrawImage(slot, new(8, 0, 12, 4), new ImageOptions { MaxHeadroom = 6.0, Filter = ImageFilter.Nearest });
        var pic = rec.Finish();

        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var target = new WritableBitmap(new(12, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);

        // At Output.Headroom = 4.0: caps are 1.5, 3.0, and min(4.0, 6.0) = 4.0 (never raises!).
        renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
        var actual4 = target.ToBitmap();
        AssertHalfClose(1.5, OutputColorReference.ReadRaw(actual4, 2, 2).R, "DrawImage MaxHeadroom=1.5 at H=4");
        AssertHalfClose(3.0, OutputColorReference.ReadRaw(actual4, 6, 2).R, "ImagePattern MaxHeadroom=3.0 at H=4");
        AssertHalfClose(4.0, OutputColorReference.ReadRaw(actual4, 10, 2).R, "ImageSlot MaxHeadroom=6.0 at H=4 (must not raise)");

        // At Output.Headroom = 2.0: caps are min(2, 1.5)=1.5, min(2, 3)=2.0, min(2, 6)=2.0.
        renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
        var actual2 = target.ToBitmap();
        AssertHalfClose(1.5, OutputColorReference.ReadRaw(actual2, 2, 2).R, "DrawImage MaxHeadroom=1.5 at H=2");
        AssertHalfClose(2.0, OutputColorReference.ReadRaw(actual2, 6, 2).R, "ImagePattern MaxHeadroom=3.0 at H=2");
        AssertHalfClose(2.0, OutputColorReference.ReadRaw(actual2, 10, 2).R, "ImageSlot MaxHeadroom=6.0 at H=2");

        // At Output.Headroom = null: SDR-base stays at 1.0 even with MaxHeadroom=3.0.
        renderer.Render(target, pic, new() { Background = Drawing.Colors.Black });
        var actualNull = target.ToBitmap();
        AssertHalfClose(1.0, OutputColorReference.ReadRaw(actualNull, 6, 2).R, "Output.Headroom=null with MaxHeadroom=3.0 must stay at base (1.0)");

        // HDR-base (BaseHeadroom=4, AlternateHeadroom=1) without Output.Headroom starts at BaseHeadroom (4) and MaxHeadroom only lowers from there:
        // null, 1000, 4 -> base (1.0); 2 -> halfway (2^(-1) = 0.5); 1 -> SDR alternate (2^(-2) = 0.25).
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
        var hdrTarget = new WritableBitmap(new(20, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var recHdr = new PictureRecorder();
        for (var i = 0; i < hdrCaps.Length; i++)
        {
            recHdr.DrawImage(hdrBaseGm, new(i * 4, 0, i * 4 + 4, 4), new ImageOptions { MaxHeadroom = hdrCaps[i], Filter = ImageFilter.Nearest });
        }
        renderer.Render(hdrTarget, recHdr, new() { Background = Drawing.Colors.Black });
        var hdrActual = hdrTarget.ToBitmap();
        for (var i = 0; i < hdrCaps.Length; i++)
        {
            AssertHalfClose(hdrExpected[i], OutputColorReference.ReadRaw(hdrActual, i * 4 + 2, 2).R, $"CPU HDR base without Headroom, MaxHeadroom={hdrCaps[i]?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}");
        }
    }

    [TestMethod]
    public void HdrBitmapRollOff_PerLevel_Translucent_TwoCaps_MovingHeadroom_AndPictureImage()
    {
        // 8x4 HDR RgbaF16Linear bitmap (has 2 mip levels: 8x4 and 4x2) with PeakLuminance = 4000 cd/m² (~19.7x white).
        // Left 4x4 has alternating columns of bright (10, 10, 10) and dark (0, 0, 0): halving in linear light FIRST gives 5.0, then rolling off gives f(5.0).
        // (Rolling off first then halving would give (f(10) + 0) / 2, which is much lower!)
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
        var renderer = new BitmapRenderer { MaxThreads = 1 };

        // 1. Level 0 at H = 1.0: PQ white (1.0) maps to ~0.876, 19.7 maps to 1.0. Without Headroom, raw 10.0 stays 10.0.
        {
            var target = new WritableBitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });

            renderer.Render(target, rec, new() { Background = Drawing.Colors.Black });
            AssertHalfClose(10.0, OutputColorReference.ReadRaw(target.ToBitmap(), 0, 0).R, "Unset headroom keeps raw HDR value");

            renderer.Render(target, rec, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.0 } });
            var rolled = target.ToBitmap();
            var expWhite = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(1, 1, 1), 1.0, peakNits).R;
            var exp10 = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 1.0, peakNits).R;
            AssertHalfClose(expWhite, OutputColorReference.ReadRaw(rolled, 4, 0).R, "PQ white at H=1 rolls off to ~0.876");
            AssertHalfClose(exp10, OutputColorReference.ReadRaw(rolled, 0, 0).R, "10.0 at H=1");
            AssertHalfClose(1.0, OutputColorReference.ReadRaw(rolled, 4, 2).R, "Peak at H=1 maps to 1.0");
        }

        // 2. Halved level 1 at H = 2.0: left pixel averages (10, 0, 10, 0) -> 5.0 in linear light FIRST, then rolls off to f(5.0) (~1.84), NOT (f(10)+0)/2 (~0.97).
        {
            var target = new WritableBitmap(new(4, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 4, 2), new ImageOptions { Filter = ImageFilter.LinearMipmap });
            renderer.Render(target, rec, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
            var actual = OutputColorReference.ReadRaw(target.ToBitmap(), 0, 0).R;
            var expectedHalveFirst = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(5, 5, 5), 2.0, peakNits).R;
            AssertHalfClose(expectedHalveFirst, actual, "Level 1 must halve in linear light before rolling off");
        }

        // 3. Translucent HDR bitmap (Straight alpha = 0.5, straight color = 8.0) rolls off on straight max (8.0), not premultiplied (4.0).
        {
            var transBytes = new byte[4 * 8];
            var th = MemoryMarshal.Cast<byte, Half>(transBytes);
            for (var i = 0; i < 4; i++)
            {
                th[i * 4] = (Half)8f;
                th[i * 4 + 1] = (Half)4f;
                th[i * 4 + 2] = (Half)2f;
                th[i * 4 + 3] = (Half)0.5f;
            }
            var transBmp = Bitmap.FromArray(transBytes, new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight, peakLuminance: peakNits);
            var target = new WritableBitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var rec = new PictureRecorder();
            rec.DrawImage(transBmp, new(0, 0, 2, 2), new ImageOptions { Filter = ImageFilter.Nearest });
            renderer.Render(target, rec, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
            var act = OutputColorReference.ReadRaw(target.ToBitmap(), 0, 0);
            var exp = GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(8, 4, 2), 2.0, peakNits);
            AssertHalfClose(exp.R * 0.5, act.R, "Translucent HDR roll-off R");
            AssertHalfClose(exp.G * 0.5, act.G, "Translucent HDR roll-off G");
            AssertHalfClose(exp.B * 0.5, act.B, "Translucent HDR roll-off B");
        }

        // 4. Two different MaxHeadroom caps in one frame + PictureImage containing HDR bitmap redraws on headroom change.
        {
            var innerRec = new PictureRecorder();
            innerRec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var picImg = new PictureImage(innerRec.Finish(), new(0, 0, 8, 4), new(8, 4));

            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { MaxHeadroom = 1.0, Filter = ImageFilter.Nearest });
            rec.DrawImage(hdrBmp, new(8, 0, 16, 4), new ImageOptions { MaxHeadroom = 3.0, Filter = ImageFilter.Nearest });
            rec.DrawImage(picImg, new(16, 0, 24, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();
            var target = new WritableBitmap(new(24, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);

            renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 4.0 } });
            var b4 = target.ToBitmap();
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 1.0, peakNits).R, OutputColorReference.ReadRaw(b4, 0, 0).R, "Cap 1.0");
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 3.0, peakNits).R, OutputColorReference.ReadRaw(b4, 8, 0).R, "Cap 3.0");
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 4.0, peakNits).R, OutputColorReference.ReadRaw(b4, 16, 0).R, "PictureImage at H=4");

            renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 2.0 } });
            var b2 = target.ToBitmap();
            AssertHalfClose(GainMapFormula.ApplyRollOffLinearSrgb(Color.FromLinear(10, 10, 10), 2.0, peakNits).R, OutputColorReference.ReadRaw(b2, 16, 0).R, "PictureImage must redraw at H=2");
        }

        // 5. Moving headroom on HDR bitmap allocates zero bytes in steady state.
        {
            var rec = new PictureRecorder();
            rec.DrawImage(hdrBmp, new(0, 0, 8, 4), new ImageOptions { Filter = ImageFilter.Nearest });
            var pic = rec.Finish();
            var target = new WritableBitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
            var h = 2.0;
            for (var i = 0; i < 4; i++)
            {
                renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = 1.5 + i * 0.5 } });
            }
            var alloc = AllocatedBytes.Count(
                fillPools: () =>
                {
                    h = h == 2.0 ? 3.0 : 2.0;
                    renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = h } });
                },
                action: () =>
                {
                    h = h == 2.0 ? 3.0 : 2.0;
                    renderer.Render(target, pic, new() { Background = Drawing.Colors.Black, Output = new() { Curve = OutputCurve.Linear, Headroom = h } });
                });
            Assert.AreEqual(0L, alloc, $"Moving headroom on HDR bitmap allocated {alloc} bytes.");
        }
    }

    private static void AssertHalfClose(double expected, double actual, string message)
    {
        var tol = Math.Max(0.004, Math.Abs(expected) * 0.005);
        Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual), $"{message}: actual={actual} expected={expected}");
    }
}
