// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Testing;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors;

/// <summary>Tests <see cref="OutputColor"/> on the CPU renderer against the exact <see cref="double"/> reference.</summary>
[TestClass]
public sealed class OutputColorTests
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
    public void Properties_ValidateNumbersAndHaveDefaults()
    {
        OutputColor def = default;
        Assert.AreEqual(ColorPrimaries.Automatic, def.Primaries);
        Assert.AreEqual(OutputCurve.Automatic, def.Curve);
        Assert.AreEqual(203.0, def.WhiteLevel);
        Assert.IsNull(def.Headroom);
        Assert.AreEqual(def, new OutputColor { WhiteLevel = 203.0 });
        Assert.AreEqual(def.GetHashCode(), new OutputColor { WhiteLevel = 203.0 }.GetHashCode());

        foreach (var badWhite in (double[])[0, -1, -203, double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OutputColor { WhiteLevel = badWhite });
        }
        foreach (var badHeadroom in (double[])[0, 0.999, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity])
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OutputColor { Headroom = badHeadroom });
        }

        // Valid boundaries
        Assert.AreEqual(1.0, new OutputColor { Headroom = 1.0 }.Headroom);
        Assert.AreEqual(80.0, new OutputColor { WhiteLevel = 80.0 }.WhiteLevel);
    }

    [TestMethod]
    public void MatricesAndCurves_MatchExactReference()
    {
        // Verify our production matrices match CIE-derived reference matrices.
        AssertMatrix(OutputColorReference.SrgbToDisplayP3, ColorSpaceMatrix.SrgbToDisplayP3);
        AssertMatrix(OutputColorReference.SrgbToRec2020, ColorSpaceMatrix.SrgbToRec2020);
        AssertMatrix(OutputColorReference.Rec2020ToSrgb, ColorSpaceMatrix.Rec2020ToSrgb);

        // HLG: SDR white (1.0) must round-trip to 0.75 within 10-bit exactness.
        var hlgWhite = ToneCurve.EncodeHlg(1.0 / ToneCurve.HlgPeak);
        Assert.AreEqual(0.75, hlgWhite, 0.5 / 1023.0);
        Assert.AreEqual(1.0, ToneCurve.HybridLogGamma.Evaluate(hlgWhite), 1e-12);

        // PQ: round-trip across [0, 1] at 203 cd/m².
        for (var i = 0; i <= 1023; i++)
        {
            var code = i / 1023.0;
            var light = ToneCurve.PerceptualQuantizer.Evaluate(code);
            var encoded = ToneCurve.EncodePq(light * ToneCurve.DefaultWhiteLevel / ToneCurve.PqPeakNits);
            Assert.AreEqual(code, encoded, 1e-11, $"PQ step {i}");
        }

        // HLG: round-trip across [0, 1] (within BT.2100 8-digit constants).
        for (var i = 0; i <= 1023; i++)
        {
            var code = i / 1023.0;
            var light = ToneCurve.HybridLogGamma.Evaluate(code);
            var encoded = ToneCurve.EncodeHlg(light / ToneCurve.HlgPeak);
            Assert.AreEqual(code, encoded, 1e-8, $"HLG step {i}");
        }

        static void AssertMatrix(double[,] expected, ColorSpaceMatrix actual)
        {
            double[,] m =
            {
                { actual.Column0.X, actual.Column1.X, actual.Column2.X },
                { actual.Column0.Y, actual.Column1.Y, actual.Column2.Y },
                { actual.Column0.Z, actual.Column1.Z, actual.Column2.Z },
            };
            for (var r = 0; r < 3; r++)
            {
                for (var c = 0; c < 3; c++)
                {
                    Assert.AreEqual(expected[r, c], m[r, c], 1e-12, $"({r},{c})");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(BitmapFormat.Bgra8Srgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(BitmapFormat.Rgba8Srgb, ColorPrimaries.Rec2020, OutputCurve.Srgb, 203.0, null)]
    [DataRow(BitmapFormat.Rgb10Srgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, null)]
    [DataRow(BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Pq, 100.0, 4.0)]
    [DataRow(BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, null)]
    [DataRow(BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, 2.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.Linear, 203.0, 1.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.Linear, 203.0, 4.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.DisplayP3, OutputCurve.Linear, 203.0, null)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Linear, 203.0, 3.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.ScRgb, 203.0, null)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.ScRgb, 240.0, 4.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203.0, null)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Pq, 203.0, null)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Pq, 240.0, 5.0)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, null)]
    [DataRow(BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203.0, 2.5)]
    public void CpuRenderer_MatchesExactReference(BitmapFormat format, ColorPrimaries primaries, OutputCurve curve, double whiteLevel, double? headroom)
    {
        var renderer = new BitmapRenderer();
        var recorder = new PictureRecorder();
        var width = s_testColors.Length;
        for (var i = 0; i < width; i++)
        {
            recorder.FillRect(new(i, 0, i + 1, 1), s_testColors[i]);
        }

        var output = new OutputColor { Primaries = primaries, Curve = curve, WhiteLevel = whiteLevel, Headroom = headroom };
        var alphas = format.HasAlpha ? new[] { BitmapAlpha.Opaque, BitmapAlpha.Straight, BitmapAlpha.PremultipliedLinear } : new[] { BitmapAlpha.Opaque };
        foreach (var alpha in alphas)
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                // Transparent sRGB background composites over black when opaque, or keeps alpha when transparent.
                var target = new WritableBitmap(new(width, 1), format, alpha);
                var options = new RenderOptions { Background = Colors.Black, BlendSpace = blendSpace, Output = output };
                renderer.Render(target, recorder, options);
                var bitmap = target.ToBitmap();

                for (var i = 0; i < width; i++)
                {
                    var c = s_testColors[i];
                    // Composited over opaque black background in working space.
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
                        isPremultiplied: alpha == BitmapAlpha.PremultipliedLinear, isOpaque: true);
                    var actual = OutputColorReference.ReadRaw(bitmap, i, 0);
                    AssertClose(expected, actual, format, $"{format} {alpha} {blendSpace} {primaries} {curve} pixel {i}");
                }
            }
        }
    }

    [TestMethod]
    public void Rgba8DisplayP3Default_EqualsRgba8SrgbWithDisplayP3ByteForByte()
    {
        var renderer = new BitmapRenderer();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 64, 32), new LinearGradient(new(0, 0), new(64, 0), Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0)));
        recorder.FillEllipse(new(10, 4, 54, 28), Color.FromDisplayP3(0.2, 0.6, 1.0, 0.65));

        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var p3Target = new WritableBitmap(new(64, 32), BitmapFormat.Rgba8DisplayP3, alpha);
                var srgbTarget = new WritableBitmap(new(64, 32), BitmapFormat.Rgba8Srgb, alpha);
                renderer.Render(p3Target, recorder, new RenderOptions { Background = Colors.White, BlendSpace = blendSpace });
                renderer.Render(srgbTarget, recorder, new RenderOptions
                {
                    Background = Colors.White,
                    BlendSpace = blendSpace,
                    Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
                });
                CollectionAssert.AreEqual(p3Target.ToBitmap().Pixels.ToArray(), srgbTarget.ToBitmap().Pixels.ToArray(), $"{alpha}, {blendSpace}");
            }
        }
    }

    [TestMethod]
    public void DisplayP3Red_IsPreservedOnScRgbAtHeadroomOne()
    {
        var renderer = new BitmapRenderer();
        var recorder = new PictureRecorder();
        var p3Red = Color.FromDisplayP3(1, 0, 0);
        recorder.FillRect(new(0, 0, 4, 4), p3Red);
        recorder.FillRect(new(4, 0, 8, 4), Color.FromLinear(5, 5, 5));

        var target = new WritableBitmap(new(8, 4), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        renderer.Render(target, recorder, new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Curve = OutputCurve.Linear, Headroom = 1.0 },
        });
        var bitmap = target.ToBitmap();
        var redPixel = OutputColorReference.ReadRaw(bitmap, 1, 1);
        Assert.AreEqual(p3Red.R, redPixel.R, 2e-3);
        Assert.AreEqual(p3Red.G, redPixel.G, 2e-3);
        Assert.AreEqual(p3Red.B, redPixel.B, 2e-3);

        var whitePixel = OutputColorReference.ReadRaw(bitmap, 5, 1);
        Assert.AreEqual(1.0, whitePixel.R, 2e-3);
        Assert.AreEqual(1.0, whitePixel.G, 2e-3);
        Assert.AreEqual(1.0, whitePixel.B, 2e-3);
    }

    [TestMethod]
    public void DisplayP3Gradient_HasDitheringAndKeepsWideColors()
    {
        var renderer = new BitmapRenderer();

        // 1. Slow Display P3 gradient should be dithered (no harsh bands: block mean is accurate).
        var slow = new PictureRecorder();
        var from = Color.FromDisplayP3(0.5, 0.2, 0.2);
        var to = Color.FromDisplayP3(0.52, 0.21, 0.2);
        slow.FillRect(new(0, 0, 64, 64), new LinearGradient(new(0, 0), new(64, 0), from, to));
        var target = new WritableBitmap(new(64, 64), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        renderer.Render(target, slow, new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        });
        var bitmap = target.ToBitmap();
        // Verify vertical variation within columns (proves the 8x8 dither pattern is active).
        var hasVariation = false;
        for (var x = 1; x < 63; x++)
        {
            var first = bitmap.GetRow(0)[x * 4];
            for (var y = 1; y < 8; y++)
            {
                if (bitmap.GetRow(y)[x * 4] != first)
                {
                    hasVariation = true;
                    break;
                }
            }
        }
        Assert.IsTrue(hasVariation, "Display P3 gradient should be dithered against bands.");

        // 2. Gradient between two colors outside sRGB (P3 red -> P3 green) keeps its full P3 values.
        var wide = new PictureRecorder();
        wide.FillRect(new(0, 0, 64, 16), new LinearGradient(new(0, 0), new(64, 0), Color.FromDisplayP3(1, 0, 0), Color.FromDisplayP3(0, 1, 0))
        {
            Interpolation = ColorSpace.Linear,
        });
        var wideTarget = new WritableBitmap(new(64, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        renderer.Render(wideTarget, wide, new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        });
        var wideBitmap = wideTarget.ToBitmap();
        // Pixel center x=0.5 is t=0.5/64 along linear Display P3 red -> green (encoded green ~22, red ~254; sRGB-clipped red in P3 would be ~234).
        var left = wideBitmap.GetRow(8);
        Assert.IsGreaterThanOrEqualTo(252, left[0]);
        Assert.AreEqual(OutputColorReference.EncodeSrgb(0.5 / 64.0) * 255.0, left[1], 3.0);
        var right = wideBitmap.GetRow(8).Slice(63 * 4, 4);
        Assert.AreEqual(OutputColorReference.EncodeSrgb(0.5 / 64.0) * 255.0, right[0], 3.0);
        Assert.IsGreaterThanOrEqualTo(252, right[1]);
        // Midpoint x=32 (t=32.5/64) stays pure Display P3 yellow-green (blue = 0; sRGB-clipped gradient would bleed blue > 20).
        var mid = wideBitmap.GetRow(8).Slice(32 * 4, 4);
        Assert.AreEqual(OutputColorReference.EncodeSrgb(31.5 / 64.0) * 255.0, mid[0], 3.0);
        Assert.AreEqual(OutputColorReference.EncodeSrgb(32.5 / 64.0) * 255.0, mid[1], 3.0);
        Assert.IsLessThanOrEqualTo(2, mid[2]);
    }

    [TestMethod]
    public void RedrawHistory_OnlyInvalidatesWhenPixelsChange()
    {
        var recorder = new PictureRecorder();
        recorder.FillRect(new(10, 10, 40, 40), Colors.Coral);
        var picture = recorder.Finish();
        var size = new Size32(64, 64);

        // Srgb: WhiteLevel and values >= 1 change nothing, but null vs non-null activates gain maps and roll-off.
        CheckSame(new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb, WhiteLevel = 203, Headroom = 1 },
            new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb, WhiteLevel = 100, Headroom = 4 }, expectedChanges: false);
        CheckSame(new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
            new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb, Headroom = 1 }, expectedChanges: true);

        // Linear: WhiteLevel changes nothing; Headroom changes pixels.
        CheckSame(new OutputColor { Curve = OutputCurve.Linear, WhiteLevel = 203, Headroom = 2 },
            new OutputColor { Curve = OutputCurve.Linear, WhiteLevel = 100, Headroom = 2 }, expectedChanges: false);
        CheckSame(new OutputColor { Curve = OutputCurve.Linear, Headroom = 2 },
            new OutputColor { Curve = OutputCurve.Linear, Headroom = 3 }, expectedChanges: true);

        // Hlg: WhiteLevel changes nothing; Headroom changes pixels.
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, WhiteLevel = 203, Headroom = 2 },
            new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, WhiteLevel = 100, Headroom = 2 }, expectedChanges: false);
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = 2 },
            new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = 3 }, expectedChanges: true);
        // Above HLG's peak (3.7743), different non-null headroom values produce identical pixels, while null vs non-null changes gain maps.
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = 4 },
            new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = 5 }, expectedChanges: false);
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg, Headroom = 4 },
            new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg }, expectedChanges: true);

        // ScRgb and Pq: both WhiteLevel and Headroom change pixels.
        CheckSame(new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = 2 },
            new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 240, Headroom = 2 }, expectedChanges: true);
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq, WhiteLevel = 203 },
            new OutputColor { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq, WhiteLevel = 100 }, expectedChanges: true);

        // Primaries or Curve change always invalidates.
        CheckSame(new OutputColor { Primaries = ColorPrimaries.Srgb, Curve = OutputCurve.Srgb },
            new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb }, expectedChanges: true);

        void CheckSame(OutputColor first, OutputColor second, bool expectedChanges)
        {
            var history = new RedrawHistory();
            history.Update(picture, new RenderOptions { Background = Colors.White, Output = first });
            _ = history.GetArea(size, 0);
            history.EndFrame();

            history.Update(picture, new RenderOptions { Background = Colors.White, Output = second });
            Assert.AreEqual(expectedChanges, history.HasChanges(size), $"{first} -> {second}");
        }
    }

    [TestMethod]
    public void InvalidCombinations_Throw()
    {
        var renderer = new BitmapRenderer();
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 8, 8), Colors.White);

        // Invalid enum values
        var target8 = new WritableBitmap(new(8, 8), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.Render(target8, recorder, new() { Background = Colors.Black, Output = new() { Primaries = (ColorPrimaries)99 } }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => renderer.Render(target8, recorder, new() { Background = Colors.Black, Output = new() { Curve = (OutputCurve)99 } }));

        // 8-bit formats cannot use Linear, ScRgb, Pq, Hlg
        foreach (var curve in new[] { OutputCurve.Linear, OutputCurve.ScRgb, OutputCurve.Pq, OutputCurve.Hlg })
        {
            Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target8, recorder, new() { Background = Colors.Black, Output = new() { Curve = curve } }));
        }

        // Gray8Srgb refuses non-sRGB primaries
        var gray = new WritableBitmap(new(8, 8), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(gray, recorder, new() { Background = Colors.Black, Output = new() { Primaries = ColorPrimaries.DisplayP3 } }));

        // Rgba8DisplayP3 refuses non-DisplayP3 primaries
        var p3 = new WritableBitmap(new(8, 8), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(p3, recorder, new() { Background = Colors.Black, Output = new() { Primaries = ColorPrimaries.Srgb } }));

        // Rgb10Srgb refuses Linear and ScRgb
        var target10 = new WritableBitmap(new(8, 8), BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target10, recorder, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.Linear } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target10, recorder, new() { Background = Colors.Black, Output = new() { Curve = OutputCurve.ScRgb } }));

        // ScRgb refuses non-sRGB primaries
        var target16 = new WritableBitmap(new(8, 8), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target16, recorder, new() { Background = Colors.Black, Output = new() { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.ScRgb } }));

        // PQ and HLG require Background
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target10, recorder, new() { Output = new() { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Pq } }));
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target16, recorder, new() { Output = new() { Primaries = ColorPrimaries.Rec2020, Curve = OutputCurve.Hlg } }));

        // ContinuesTarget refuses non-default Output
        Assert.ThrowsExactly<ArgumentException>(() => renderer.Render(target8, recorder, new() { ContinuesTarget = true, Output = new() { Primaries = ColorPrimaries.DisplayP3 } }));

        // ToBitmap refuses non-sRGB Output
        Assert.ThrowsExactly<ArgumentException>(() => recorder.ToBitmap(8, 8, new RenderOptions { Output = new() { Primaries = ColorPrimaries.DisplayP3 } }));
        Assert.ThrowsExactly<ArgumentException>(() => recorder.ToBitmap(8, 8, new RenderOptions { Output = new() { Curve = OutputCurve.Pq } }));
    }

    [TestMethod]
    public void SteadyFramesWithChangingHeadroom_AllocateNothing()
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var recorder = new PictureRecorder();
        recorder.FillRect(new(0, 0, 32, 32), Color.FromLinear(3, 1.5, 0.5));
        var picture = recorder.Finish();
        var target = new WritableBitmap(new(32, 32), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque);
        var headroom = 2.0;

        void DrawFrame()
        {
            headroom = headroom > 4 ? 1.5 : headroom + 0.25;
            renderer.Render(target, picture, new RenderOptions
            {
                Background = Colors.Black,
                Output = new OutputColor { Curve = OutputCurve.ScRgb, WhiteLevel = 203, Headroom = headroom },
            });
        }

        Assert.AreEqual(0, AllocatedBytes.Count(DrawFrame, DrawFrame));
    }

    [TestMethod]
    public void MixedInfinitiesAndExtremeWhiteLevel_ProduceNoNaN()
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var recorder = new PictureRecorder();
        // Opposite infinities create NaN inside 3x3 primary matrices; CPU must clean NaN after every matrix so ARM64 and x64 agree.
        recorder.FillRect(new(0, 0, 2, 1), Color.FromLinear(double.PositiveInfinity, double.NegativeInfinity, 0));
        recorder.FillRect(new(2, 0, 4, 1), Colors.Black);

        (BitmapFormat Format, ColorPrimaries Primaries, OutputCurve Curve, double WhiteLevel, double? Headroom)[] cases =
        [
            (BitmapFormat.Rgba8Srgb, ColorPrimaries.DisplayP3, OutputCurve.Srgb, 203, null),
            (BitmapFormat.Rgba8Srgb, ColorPrimaries.Rec2020, OutputCurve.Srgb, 203, null),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.Linear, 203, 4),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.DisplayP3, OutputCurve.Linear, 203, 4),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Linear, 203, null),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.Srgb, OutputCurve.ScRgb, double.MaxValue, 4),
            (BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Pq, double.MaxValue, 4),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Pq, double.MaxValue, null),
            (BitmapFormat.Rgb10Srgb, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203, 2),
            (BitmapFormat.RgbaF16Linear, ColorPrimaries.Rec2020, OutputCurve.Hlg, 203, null),
        ];

        foreach (var (format, primaries, curve, whiteLevel, headroom) in cases)
        {
            var target = new WritableBitmap(new(4, 1), format, BitmapAlpha.Opaque);
            renderer.Render(target, recorder, new RenderOptions
            {
                Background = Colors.Black,
                Output = new OutputColor { Primaries = primaries, Curve = curve, WhiteLevel = whiteLevel, Headroom = headroom },
            });
            var bitmap = target.ToBitmap();
            for (var x = 0; x < 4; x++)
            {
                var px = OutputColorReference.ReadRaw(bitmap, x, 0);
                Assert.IsTrue(double.IsFinite(px.R) && double.IsFinite(px.G) && double.IsFinite(px.B), $"{format} {primaries} {curve} x={x}: {px}");
            }
            var black = OutputColorReference.ReadRaw(bitmap, 2, 0);
            Assert.AreEqual(0.0, black.R, 1e-6, $"{format} {primaries} {curve} black R");
            Assert.AreEqual(0.0, black.G, 1e-6, $"{format} {primaries} {curve} black G");
            Assert.AreEqual(0.0, black.B, 1e-6, $"{format} {primaries} {curve} black B");
        }
    }

    [TestMethod]
    public void CpuGlyphCache_DoesNotReuseSrgbPixelsForDisplayP3()
    {
        var renderer = new BitmapRenderer { MaxThreads = 1 };
        var recorder = new PictureRecorder();
        var font = new InventedFont().Add(1, new PathBuilder().AddRect(new(0, 0, 800, 800)).Build());
        var glyphs = new GlyphRun(font, 10, [1, 1, 1, 1], [new(2, 12), new(12, 12), new(22, 12), new(32, 12)]);
        recorder.DrawGlyphs(glyphs, Colors.Red);
        var picture = recorder.Finish();

        var srgbTarget = new WritableBitmap(new(48, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        // Warm TextColors cache (> UsesWithoutTable) with sRGB output.
        for (var i = 0; i < 6; i++)
        {
            renderer.Render(srgbTarget, picture, new RenderOptions { Background = Colors.Black });
        }

        // Now render to Rgba8Srgb with Display P3 output on the same renderer.
        var p3Target = new WritableBitmap(new(48, 16), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        renderer.Render(p3Target, picture, new RenderOptions
        {
            Background = Colors.Black,
            Output = new OutputColor { Primaries = ColorPrimaries.DisplayP3, Curve = OutputCurve.Srgb },
        });
        var row = p3Target.ToBitmap().GetRow(8);
        // Inside the fourth glyph (x = 35, y = 8): sRGB red in Display P3 is ~(234, 51, 35), not sRGB (255, 0, 0).
        var r = row[35 * 4];
        var g = row[35 * 4 + 1];
        Assert.IsLessThanOrEqualTo(240, r, $"Glyph reused cached sRGB red: R={r}, G={g}");
        Assert.IsGreaterThanOrEqualTo(45, g, $"Glyph reused cached sRGB red: R={r}, G={g}");
    }

    [TestMethod]
    public void HdrLines_MatchExactCurvesWithinTenthOfTenBitStep()
    {
        const double maxError = 0.1 / 1023.0;
        ref var pq = ref Helpers.HdrLines.PqReference;
        ref var hlg = ref Helpers.HdrLines.HlgReference;

        // Exact endpoints and edge values.
        Assert.AreEqual(0f, Helpers.HdrLines.EncodePq(System.Runtime.Intrinsics.Vector128<float>.Zero, ref pq)[0]);
        Assert.AreEqual(1f, Helpers.HdrLines.EncodePq(System.Runtime.Intrinsics.Vector128<float>.One, ref pq)[0]);
        Assert.AreEqual(0f, Helpers.HdrLines.EncodeHlg(System.Runtime.Intrinsics.Vector128<float>.Zero, ref hlg)[0]);
        Assert.AreEqual(1f, Helpers.HdrLines.EncodeHlg(System.Runtime.Intrinsics.Vector128<float>.One, ref hlg)[0]);
        Assert.AreEqual(0f, Helpers.HdrLines.EncodePq(System.Runtime.Intrinsics.Vector128.Create(float.NaN, -1f, float.NegativeInfinity, 0f), ref pq)[0]);
        Assert.AreEqual(1f, Helpers.HdrLines.EncodePq(System.Runtime.Intrinsics.Vector128.Create(float.PositiveInfinity, 2f, 1f, 1f), ref pq)[0]);

        // Dense sweep across all decades from 2^-60 to 1.0, plus linear sweep on [0, 1].
        double worstPq = 0, worstHlg = 0;
        for (var exp = -60; exp < 0; exp++)
        {
            var start = Math.ScaleB(1.0, exp);
            for (var s = 0; s < 128; s++)
            {
                var x = (float)(start * (1.0 + s / 128.0));
                var v = System.Runtime.Intrinsics.Vector128.Create(x);
                worstPq = Math.Max(worstPq, Math.Abs(Helpers.HdrLines.EncodePq(v, ref pq)[0] - ToneCurve.EncodePq(x)));
                worstHlg = Math.Max(worstHlg, Math.Abs(Helpers.HdrLines.EncodeHlg(v, ref hlg)[0] - ToneCurve.EncodeHlg(x)));
            }
        }
        for (var i = 0; i <= 10000; i++)
        {
            var x = i / 10000f;
            var v = System.Runtime.Intrinsics.Vector128.Create(x);
            worstPq = Math.Max(worstPq, Math.Abs(Helpers.HdrLines.EncodePq(v, ref pq)[0] - ToneCurve.EncodePq(x)));
            worstHlg = Math.Max(worstHlg, Math.Abs(Helpers.HdrLines.EncodeHlg(v, ref hlg)[0] - ToneCurve.EncodeHlg(x)));
        }
        Assert.IsLessThan(maxError, worstPq, $"PQ worst error {worstPq:G5} >= {maxError:G5}");
        Assert.IsLessThan(maxError, worstHlg, $"HLG worst error {worstHlg:G5} >= {maxError:G5}");
    }

    private static double DecodeMirrored(double value)
    {
        var abs = Math.Abs(value);
        var linear = abs <= 0.04045 ? abs / 12.92 : Math.Pow((abs + 0.055) / 1.055, 2.4);
        return Math.CopySign(linear, value);
    }

    private static void AssertClose((double R, double G, double B, double A) expected, (double R, double G, double B, double A) actual, BitmapFormat format, string message)
    {
        if (format == BitmapFormat.RgbaF16Linear)
        {
            CheckHalf(expected.R, actual.R, "R");
            CheckHalf(expected.G, actual.G, "G");
            CheckHalf(expected.B, actual.B, "B");
            CheckHalf(expected.A, actual.A, "A");
        }
        else
        {
            var max = format == BitmapFormat.Rgb10Srgb ? 1023.0 : 255.0;
            var tol = 1.05 / max; // 1 LSB
            Assert.AreEqual(expected.R, actual.R, tol, $"{message} R");
            Assert.AreEqual(expected.G, actual.G, tol, $"{message} G");
            Assert.AreEqual(expected.B, actual.B, tol, $"{message} B");
            Assert.AreEqual(expected.A, actual.A, tol, $"{message} A");
        }

        void CheckHalf(double exp, double act, string ch)
        {
            var clamped = Math.Clamp(exp, -65504, 65504);
            var step = Math.Max(Math.ScaleB(1, Math.ILogB(Math.Max(Math.Abs(clamped), 1e-10)) - 10), Math.ScaleB(1, -24));
            // Near zero, 32-bit float rounding in Color (~1e-7) amplified by PQ's steep slope near 0 is ~2e-4 (0.2 of a 10-bit step).
            Assert.IsLessThanOrEqualTo(step * 2.5 + 3e-4, Math.Abs(clamped - act), $"{message} {ch}: actual {act} vs expected {clamped}");
        }
    }
}
