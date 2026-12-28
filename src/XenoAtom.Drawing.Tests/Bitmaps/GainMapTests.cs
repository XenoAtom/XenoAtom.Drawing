// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml;
using XenoAtom.Drawing.Codecs.Jpeg;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Drawing.Tests.Codecs;
using XenoAtom.Drawing.Tests.Colors;

namespace XenoAtom.Drawing.Tests.Bitmaps;

[TestClass]
public sealed class GainMapTests
{
    private static readonly GainMapChannel s_validChannel = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 };
    private static readonly GainMapMetadata s_validMetadata = new()
    {
        Red = s_validChannel,
        Green = s_validChannel,
        Blue = s_validChannel,
        BaseHeadroom = 1.0,
        AlternateHeadroom = 4.0,
    };

    private static readonly double[][] s_rec2020D50Colors =
    [
        [0.67346, 0.27904, -0.00194],
        [0.16566, 0.67534, 0.02998],
        [0.12510, 0.04562, 0.79685],
    ];

    [TestMethod]
    public void Constructor_ValidatesAllArguments()
    {
        var baseBmp = CreateSolidRgba8(4, 4, 128, 128, 128, 255);
        var grayMap = CreateGray8(2, 2, 128);
        var rgbMap = CreateSolidRgba8(2, 2, 128, 64, 32, 255);
        var alphaMap = new Bitmap(new Size32(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, [128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128, 128]);
        var p3Map = CreateSolidBitmap(2, 2, BitmapFormat.Rgba8DisplayP3, 128, 128, 128);
        var f16Map = new Bitmap(new Size32(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, new byte[2 * 2 * 8]);

        Assert.ThrowsExactly<ArgumentNullException>(() => new GainMapImage(null!, grayMap, s_validMetadata));
        Assert.ThrowsExactly<ArgumentNullException>(() => new GainMapImage(baseBmp, null!, s_validMetadata));

        // Unsupported map format or alpha
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, alphaMap, s_validMetadata));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, p3Map, s_validMetadata));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, f16Map, s_validMetadata));

        // Default metadata is valid: Gamma, BaseHeadroom and AlternateHeadroom all default to 1.
        Assert.AreEqual(1.0, default(GainMapChannel).Gamma);
        Assert.AreEqual(default(GainMapChannel), new GainMapChannel { Gamma = 1.0 });
        Assert.AreEqual(default(GainMapChannel).GetHashCode(), new GainMapChannel { Gamma = 1.0 }.GetHashCode());
        _ = new GainMapImage(baseBmp, grayMap, default);

        // Invalid channels: Gamma <= 0, Max < Min, non-finite values
        GainMapChannel[] badChannels =
        [
            new() { MinStops = 0, MaxStops = 2, Gamma = 0, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = 2, Gamma = -1, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = 2, Gamma = double.NaN, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = 2, Gamma = double.PositiveInfinity, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 2, MaxStops = 1, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = double.NaN, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = double.PositiveInfinity, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = double.NaN, AlternateOffset = 0 },
            new() { MinStops = 0, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = double.NegativeInfinity },
        ];
        foreach (var bad in badChannels)
        {
            Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { Red = bad }));
            Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { Green = bad }));
            Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { Blue = bad }));
        }

        // Invalid headrooms and primaries
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { BaseHeadroom = 0.5 }));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { BaseHeadroom = double.NaN }));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { BaseHeadroom = double.PositiveInfinity }));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { AlternateHeadroom = 0.99 }));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { AlternateHeadroom = double.NaN }));
        Assert.ThrowsExactly<ArgumentException>(() => new GainMapImage(baseBmp, grayMap, s_validMetadata with { Primaries = (ColorPrimaries)99 }));

        // Valid gray and RGB gain maps succeed
        var gm1 = new GainMapImage(baseBmp, grayMap, s_validMetadata);
        Assert.AreEqual(baseBmp.Size, gm1.Size);
        var gm2 = new GainMapImage(baseBmp, rgbMap, s_validMetadata with { BaseHeadroom = 4.0, AlternateHeadroom = 1.0 });
        Assert.AreSame(rgbMap, gm2.GainMap);
    }

    [TestMethod]
    public void Weight_HandlesSdrBaseHdrBaseAndEqualHeadrooms()
    {
        // SDR base (1 -> 4): positive weight [0, 1]
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(1.0, 1.0, 4.0), 1e-12);
        Assert.AreEqual(0.5, GainMapFormula.GetWeight(2.0, 1.0, 4.0), 1e-12);
        Assert.AreEqual(1.0, GainMapFormula.GetWeight(4.0, 1.0, 4.0), 1e-12);
        Assert.AreEqual(1.0, GainMapFormula.GetWeight(8.0, 1.0, 4.0), 1e-12);

        // HDR base (4 -> 1): negative weight [-1, 0], matching libavif avifGetGainMapWeight
        Assert.AreEqual(-1.0, GainMapFormula.GetWeight(1.0, 4.0, 1.0), 1e-12);
        Assert.AreEqual(-0.5, GainMapFormula.GetWeight(2.0, 4.0, 1.0), 1e-12);
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(4.0, 4.0, 1.0), 1e-12);
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(8.0, 4.0, 1.0), 1e-12);

        // Equal headrooms: 0 (no division by 0, no NaN)
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(1.0, 1.0, 1.0), 1e-12);
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(4.0, 2.0, 2.0), 1e-12);
        Assert.IsTrue(double.IsFinite(GainMapFormula.GetWeight(2.0, 2.0, 2.0)));

        // Distinct headrooms whose Log2 values collide: must never produce NaN
        var near16 = Math.BitIncrement(16.0);
        Assert.AreEqual(0.0, GainMapFormula.GetWeight(16.0, 16.0, near16), 1e-12);
        Assert.AreEqual(1.0, GainMapFormula.GetWeight(near16, 16.0, near16), 1e-12);
        Assert.AreEqual(0.0, GainMapReference.GetWeight(16.0, 16.0, near16), 1e-12);
        Assert.AreEqual(1.0, GainMapReference.GetWeight(near16, 16.0, near16), 1e-12);

        // MaxHeadroom starts from what is shown without it (Headroom ?? BaseHeadroom) and only lowers
        Assert.AreEqual(1.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, null, baseHeadroom: 1.0), 1e-12);
        Assert.AreEqual(1.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, 4.0, baseHeadroom: 1.0), 1e-12);
        Assert.AreEqual(4.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, null, baseHeadroom: 4.0), 1e-12);
        Assert.AreEqual(4.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, 1000.0, baseHeadroom: 4.0), 1e-12);
        Assert.AreEqual(4.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, 4.0, baseHeadroom: 4.0), 1e-12);
        Assert.AreEqual(2.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, 2.0, baseHeadroom: 4.0), 1e-12);
        Assert.AreEqual(1.0, GainMapFormula.GetEffectiveGainMapHeadroom(null, 1.0, baseHeadroom: 4.0), 1e-12);
        Assert.AreEqual(2.0, GainMapFormula.GetEffectiveGainMapHeadroom(4.0, 2.0, baseHeadroom: 1.0), 1e-12);
        Assert.AreEqual(4.0, GainMapFormula.GetEffectiveGainMapHeadroom(4.0, 8.0, baseHeadroom: 1.0), 1e-12);

        Assert.IsTrue(double.IsPositiveInfinity(GainMapFormula.GetEffectiveRollOffHeadroom(null, null)));
        Assert.AreEqual(2.0, GainMapFormula.GetEffectiveRollOffHeadroom(null, 2.0), 1e-12);
        Assert.AreEqual(2.0, GainMapFormula.GetEffectiveRollOffHeadroom(4.0, 2.0), 1e-12);
        Assert.AreEqual(4.0, GainMapFormula.GetEffectiveRollOffHeadroom(4.0, 8.0), 1e-12);
    }

    [TestMethod]
    public void Formula_MatchesExactDoubleReference()
    {
        var random = new Random(42);
        var primariesList = (ColorPrimaries[])[ColorPrimaries.Automatic, ColorPrimaries.Srgb, ColorPrimaries.DisplayP3, ColorPrimaries.Rec2020];
        var formats = (BitmapFormat[])[BitmapFormat.Rgba8Srgb, BitmapFormat.Rgba8DisplayP3, BitmapFormat.RgbaF16Linear];

        foreach (var primaries in primariesList)
        {
            foreach (var format in formats)
            {
                foreach (var isHdrBase in (bool[])[false, true])
                {
                    var metadata = new GainMapMetadata
                    {
                        Red = new() { MinStops = -0.5, MaxStops = 3.0, Gamma = 0.8, BaseOffset = 1.0 / 64.0, AlternateOffset = 1.0 / 64.0 },
                        Green = new() { MinStops = -0.25, MaxStops = 2.5, Gamma = 1.2, BaseOffset = 0.01, AlternateOffset = 0.02 },
                        Blue = new() { MinStops = 0.0, MaxStops = 2.0, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
                        BaseHeadroom = isHdrBase ? 4.0 : 1.0,
                        AlternateHeadroom = isHdrBase ? 1.0 : 4.0,
                        Primaries = primaries,
                    };

                    foreach (var headroom in (double[])[1.0, 1.5, 2.0, 4.0, 6.0])
                    {
                        var weight = GainMapFormula.GetWeight(headroom, metadata.BaseHeadroom, metadata.AlternateHeadroom);
                        var refWeight = GainMapReference.GetWeight(headroom, metadata.BaseHeadroom, metadata.AlternateHeadroom);
                        Assert.AreEqual(refWeight, weight, 1e-14);

                        for (var i = 0; i < 20; i++)
                        {
                            var br = random.NextDouble();
                            var bg = random.NextDouble();
                            var bb = random.NextDouble();
                            var ba = random.NextDouble();
                            var mr = random.NextDouble();
                            var mg = random.NextDouble();
                            var mb = random.NextDouble();

                            var actual = GainMapFormula.ApplyPixel(Color.FromLinear(br, bg, bb, ba), mr, mg, mb, metadata, format, weight);
                            var expected = GainMapReference.ApplyPixel(((float)br, (float)bg, (float)bb, (float)ba), (mr, mg, mb), metadata, format, headroom);

                            Assert.AreEqual(expected.R, actual.R, 1e-5);
                            Assert.AreEqual(expected.G, actual.G, 1e-5);
                            Assert.AreEqual(expected.B, actual.B, 1e-5);
                            Assert.AreEqual(expected.A, actual.A, 1e-6);
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void RollOff_IsC1SmoothPreservesHueAndReachesHeadroomAtPeak()
    {
        const double peakNits = 4000.0;
        var peakRel = peakNits / 203.0;

        // No-op when headroom is infinite or >= peak
        var unchanged = GainMapFormula.ApplyRollOffRec2020(10.0, 5.0, 2.0, double.PositiveInfinity, peakNits);
        Assert.AreEqual((10.0, 5.0, 2.0), unchanged);
        unchanged = GainMapFormula.ApplyRollOffRec2020(10.0, 5.0, 2.0, 25.0, peakNits);
        Assert.AreEqual((10.0, 5.0, 2.0), unchanged);

        foreach (var h in (double[])[1.0, 1.5, 2.0, 4.0])
        {
            var knee = Math.Min(1.0, 0.75 + 0.25 * (h - 1.0));

            // Exact identity up to knee
            var atKnee = GainMapFormula.ApplyRollOffRec2020(knee, knee * 0.5, knee * 0.25, h, peakNits);
            Assert.AreEqual(knee, atKnee.R, 1e-12);
            Assert.AreEqual(knee * 0.5, atKnee.G, 1e-12);

            // C1 derivative == 1 at knee
            const double eps = 1e-6;
            var aboveKnee = GainMapFormula.ApplyRollOffRec2020(knee + eps, 0, 0, h, peakNits).R;
            Assert.AreEqual(1.0, (aboveKnee - knee) / eps, 1e-4, $"Slope at knee for H={h}");

            // Hits H exactly at peak
            var atPeak = GainMapFormula.ApplyRollOffRec2020(peakRel, peakRel * 0.4, peakRel * 0.1, h, peakNits);
            Assert.AreEqual(h, atPeak.R, 1e-12);
            // Preserves channel ratios (hue)
            Assert.AreEqual(0.4, atPeak.G / atPeak.R, 1e-12);
            Assert.AreEqual(0.1, atPeak.B / atPeak.R, 1e-12);

            // Monotonic across [0, peakRel]
            var prev = 0.0;
            for (var i = 1; i <= 200; i++)
            {
                var x = peakRel * i / 200.0;
                var y = GainMapFormula.ApplyRollOffRec2020(x, 0, 0, h, peakNits).R;
                var refY = GainMapReference.ApplyRollOffRec2020(x, 0, 0, h, peakNits).R;
                Assert.AreEqual(refY, y, 1e-14);
                Assert.IsGreaterThanOrEqualTo(prev, y);
                prev = y;
            }
        }

        // For H=1 and P=4000 cd/m², PQ white (1.0) rolls off to ~0.8758 (0.875 in the limit)
        var whiteAtSdr = GainMapFormula.ApplyRollOffRec2020(1.0, 1.0, 1.0, 1.0, peakNits);
        Assert.AreEqual(0.8758, whiteAtSdr.R, 1e-3);
    }

    [TestMethod]
    public void Iso21496_SingleAndMultiChannel_DecodeAndPrimaries()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 180, 100, 60);
        var grayMapJpeg = EncodeGrayGradientJpeg(8, 6);
        var rgbMapJpeg = EncodeSolidJpeg(8, 6, 200, 120, 40);

        // 1. Single-channel ISO 21496-1 with use_base_colour_space = true on Display P3 base
        var p3Icc = IccBuilder.CreateRgb("Display P3", IccBuilder.DisplayP3Colors, IccBuilder.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045));
        var rec2020Icc = IccBuilder.CreateRgb("Rec. 2020", s_rec2020D50Colors, IccBuilder.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045));

        var baseP3 = InsertIcc(baseJpeg, p3Icc);
        var iso1 = BuildIsoMetadataPayload(
            isMultiChannel: false,
            useBaseColorSpace: true,
            baseLogHeadroom: (0, 1),
            altLogHeadroom: (2, 1),
            channels: [(0, 1, 2500, 1000, 1500, 1000, 1, 64, 1, 64)]);

        var file1 = BuildGainMapJpeg(baseP3, grayMapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso1, useMpf: true);
        var info1 = BitmapInfo.Read(file1);
        Assert.IsTrue(info1.HasGainMap);

        var decoded1 = GainMapImage.Decode(file1, new BitmapDecodeOptions { Format = info1.BitmapFormat });
        Assert.AreEqual(new Size32(16, 12), decoded1.Base.Size);
        Assert.AreEqual(BitmapFormat.Rgba8DisplayP3, decoded1.Base.Format);
        Assert.AreEqual(new Size32(8, 6), decoded1.GainMap.Size);
        Assert.AreEqual(BitmapFormat.Gray8Srgb, decoded1.GainMap.Format);
        Assert.AreEqual(BitmapAlpha.Opaque, decoded1.GainMap.Alpha);
        Assert.AreEqual(ColorPrimaries.DisplayP3, decoded1.Metadata.Primaries);
        Assert.AreEqual(1.0, decoded1.Metadata.BaseHeadroom, 1e-12);
        Assert.AreEqual(4.0, decoded1.Metadata.AlternateHeadroom, 1e-12);
        Assert.AreEqual(0.0, decoded1.Metadata.Red.MinStops, 1e-12);
        Assert.AreEqual(2.5, decoded1.Metadata.Red.MaxStops, 1e-12);
        Assert.AreEqual(1.5, decoded1.Metadata.Red.Gamma, 1e-12);
        Assert.AreEqual(1.0 / 64.0, decoded1.Metadata.Red.BaseOffset, 1e-12);
        Assert.AreEqual(decoded1.Metadata.Red, decoded1.Metadata.Green);
        Assert.AreEqual(decoded1.Metadata.Red, decoded1.Metadata.Blue);

        // 2. Multi-channel ISO 21496-1 with use_base_colour_space = false, HDR base, and Rec. 2020 ICC on secondary JPEG
        // Crucially: secondary ICC must determine Metadata.Primaries WITHOUT transforming the gain map bytes!
        var mapWithRec2020 = InsertIcc(rgbMapJpeg, rec2020Icc);
        var rawMapDecodedWithoutIcc = Bitmap.Decode(rgbMapJpeg);
        var iso3 = BuildIsoMetadataPayload(
            isMultiChannel: true,
            useBaseColorSpace: false,
            baseLogHeadroom: (2, 1),
            altLogHeadroom: (1, 1),
            channels:
            [
                (-1, 2, 3, 1, 1, 1, 1, 64, 2, 64),
                (-1, 4, 5, 2, 2, 1, 3, 64, 4, 64),
                (0, 1, 2, 1, 1, 2, 0, 1, 0, 1),
            ],
            writerVersion: 1,
            trailingBytes: [0xDE, 0xAD]);

        var file2 = BuildGainMapJpeg(baseP3, mapWithRec2020, primaryIsoVersion: true, secondaryIsoPayload: iso3, useMpf: true);
        var decoded2 = GainMapImage.Decode(file2);
        Assert.AreEqual(ColorPrimaries.Rec2020, decoded2.Metadata.Primaries);
        Assert.AreEqual(4.0, decoded2.Metadata.BaseHeadroom, 1e-12);
        Assert.AreEqual(2.0, decoded2.Metadata.AlternateHeadroom, 1e-12);
        Assert.AreEqual(-0.5, decoded2.Metadata.Red.MinStops, 1e-12);
        Assert.AreEqual(2.5, decoded2.Metadata.Green.MaxStops, 1e-12);
        Assert.AreEqual(0.5, decoded2.Metadata.Blue.Gamma, 1e-12);
        // Raw gain map bytes must match decoding without any ICC profile (no color transform applied to map!)
        CollectionAssert.AreEqual(rawMapDecodedWithoutIcc.Pixels.ToArray(), decoded2.GainMap.Pixels.ToArray());

        // 3. Common-denominator ISO layout
        var isoCommon = BuildIsoCommonDenominatorPayload(1000, 0, 2000, 0, 2000, 1000, 16, 16);
        var file3 = BuildGainMapJpeg(baseJpeg, grayMapJpeg, primaryIsoVersion: true, secondaryIsoPayload: isoCommon, useMpf: true);
        var decoded3 = GainMapImage.Decode(file3);
        Assert.AreEqual(4.0, decoded3.Metadata.AlternateHeadroom, 1e-12);
        Assert.AreEqual(2.0, decoded3.Metadata.Red.MaxStops, 1e-12);
        Assert.AreEqual(0.016, decoded3.Metadata.Red.BaseOffset, 1e-12);
    }

    [TestMethod]
    public void Xmp_DefaultsMultiChannelGContainerAndIsoPriority()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 120, 160, 200);
        var grayMapJpeg = EncodeGrayGradientJpeg(8, 6);

        // 1. Minimal XMP with GContainer only (no MPF) testing all spec defaults:
        // GainMapMin=0, Gamma=1, OffsetSDR=OffsetHDR=1/64, HDRCapacityMin=0, BaseRenditionIsHDR=False
        var secondaryXmpMinimal = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/"
                  hdrgm:Version="1.0"
                  hdrgm:GainMapMax="3.0"
                  hdrgm:HDRCapacityMax="3.0"/>
              </rdf:RDF>
            </x:xmpmeta>
            """;
        var fileGc = BuildGainMapJpeg(baseJpeg, grayMapJpeg, primaryIsoVersion: false, secondaryXmp: secondaryXmpMinimal, useMpf: false, useGContainer: true);
        Assert.IsTrue(BitmapInfo.Read(fileGc).HasGainMap);
        var decodedGc = GainMapImage.Decode(fileGc);
        Assert.AreEqual(0.0, decodedGc.Metadata.Red.MinStops, 1e-12);
        Assert.AreEqual(3.0, decodedGc.Metadata.Red.MaxStops, 1e-12);
        Assert.AreEqual(1.0, decodedGc.Metadata.Red.Gamma, 1e-12);
        Assert.AreEqual(1.0 / 64.0, decodedGc.Metadata.Red.BaseOffset, 1e-12);
        Assert.AreEqual(1.0 / 64.0, decodedGc.Metadata.Red.AlternateOffset, 1e-12);
        Assert.AreEqual(1.0, decodedGc.Metadata.BaseHeadroom, 1e-12);
        Assert.AreEqual(8.0, decodedGc.Metadata.AlternateHeadroom, 1e-12);

        // 2. XMP with 3-channel rdf:Seq lists and BaseRenditionIsHDR=True
        var secondaryXmp3 = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/"
                  hdrgm:Version="1.0"
                  hdrgm:BaseRenditionIsHDR="True"
                  hdrgm:HDRCapacityMin="0"
                  hdrgm:HDRCapacityMax="2"
                  hdrgm:OffsetSDR="0.01"
                  hdrgm:OffsetHDR="0.02">
                  <hdrgm:GainMapMin><rdf:Seq><rdf:li>-0.5</rdf:li><rdf:li>-0.25</rdf:li><rdf:li>0</rdf:li></rdf:Seq></hdrgm:GainMapMin>
                  <hdrgm:GainMapMax><rdf:Seq><rdf:li>2.5</rdf:li><rdf:li>2.0</rdf:li><rdf:li>1.5</rdf:li></rdf:Seq></hdrgm:GainMapMax>
                  <hdrgm:Gamma><rdf:Seq><rdf:li>0.5</rdf:li><rdf:li>1.0</rdf:li><rdf:li>2.0</rdf:li></rdf:Seq></hdrgm:Gamma>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """;
        var file3 = BuildGainMapJpeg(baseJpeg, grayMapJpeg, primaryIsoVersion: false, secondaryXmp: secondaryXmp3, useMpf: true, useGContainer: false);
        var decoded3 = GainMapImage.Decode(file3);
        Assert.AreEqual(4.0, decoded3.Metadata.BaseHeadroom, 1e-12);
        Assert.AreEqual(1.0, decoded3.Metadata.AlternateHeadroom, 1e-12);
        Assert.AreEqual(0.02, decoded3.Metadata.Red.BaseOffset, 1e-12);
        Assert.AreEqual(0.01, decoded3.Metadata.Red.AlternateOffset, 1e-12);
        Assert.AreEqual(-0.5, decoded3.Metadata.Red.MinStops, 1e-12);
        Assert.AreEqual(2.0, decoded3.Metadata.Green.MaxStops, 1e-12);
        Assert.AreEqual(2.0, decoded3.Metadata.Blue.Gamma, 1e-12);

        // 3. When both ISO 21496-1 and XMP are present, ISO wins
        var isoOverride = BuildIsoMetadataPayload(false, true, (0, 1), (1, 1), [(0, 1, 1, 1, 1, 1, 0, 1, 0, 1)]);
        var fileBoth = BuildGainMapJpeg(baseJpeg, grayMapJpeg, primaryIsoVersion: true, secondaryIsoPayload: isoOverride, secondaryXmp: secondaryXmpMinimal, useMpf: true);
        var decodedBoth = GainMapImage.Decode(fileBoth);
        Assert.AreEqual(2.0, decodedBoth.Metadata.AlternateHeadroom, 1e-12);
        Assert.AreEqual(1.0, decodedBoth.Metadata.Red.MaxStops, 1e-12);
    }

    [TestMethod]
    public void HasGainMap_WorksInSmallChunksAndIsFalseForPlainJpegs()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 100, 120, 140);
        var mapJpeg = EncodeGrayGradientJpeg(8, 6);
        Assert.IsFalse(BitmapInfo.Read(baseJpeg).HasGainMap);

        var iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var isoFile = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso, useMpf: true);
        var xmpFile = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: false, secondaryXmp: MinimalXmp, useMpf: false, useGContainer: true);

        foreach (var file in (byte[][])[isoFile, xmpFile])
        {
            // Streaming via BitmapInfo.Read(Stream) in tiny 13-byte chunks (from primary JPEG alone)
            using var chunked = new ChunkedStream(file, chunkSize: 13);
            var streamInfo = BitmapInfo.Read(chunked);
            Assert.IsTrue(streamInfo.HasGainMap);

            // Incremental decoder fed 11 bytes at a time
            using var decoder = BitmapCodecs.Find(file)!.CreateDecoder(BitmapDecodeOptions.Default);
            BitmapInfo? incrementalInfo = null;
            for (var pos = 0; pos < file.Length && incrementalInfo is null; pos += 11)
            {
                var part = file.AsSpan(pos, Math.Min(11, file.Length - pos));
                if (decoder.Update(part, isFinalBlock: pos + part.Length == file.Length) != BitmapDecodeStatus.NeedsHeader)
                {
                    incrementalInfo = decoder.Info;
                }
            }
            Assert.IsNotNull(incrementalInfo);
            Assert.IsTrue(incrementalInfo.HasGainMap);
        }
    }

    [TestMethod]
    public void OrientationMinSizeAndCombinedLimits_ApplyToBothImages()
    {
        // Non-square base (32x16) with EXIF Rotate90 -> upright 16x32
        // Map (16x8) given a conflicting EXIF Rotate180 -> must IGNORE map's EXIF and follow base's Rotate90 -> upright 8x16!
        var baseJpeg = JpegTests.InsertExif(EncodeSolidJpeg(32, 16, 200, 100, 50), BitmapOrientation.Rotate90);
        var mapJpeg = JpegTests.InsertExif(EncodeGrayGradientJpeg(16, 8), BitmapOrientation.Rotate180);
        var iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var file = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso, useMpf: true);

        var rotated = GainMapImage.Decode(file);
        Assert.AreEqual(new Size32(16, 32), rotated.Base.Size);
        Assert.AreEqual(new Size32(8, 16), rotated.GainMap.Size);

        var unrotated = GainMapImage.Decode(file, new BitmapDecodeOptions { IgnoreOrientation = true });
        Assert.AreEqual(new Size32(32, 16), unrotated.Base.Size);
        Assert.AreEqual(new Size32(16, 8), unrotated.GainMap.Size);

        // MinSize scales down both base and map proportionally
        var small = GainMapImage.Decode(file, new BitmapDecodeOptions { MinSize = new Size32(4, 8) });
        Assert.AreEqual(new Size32(4, 8), small.Base.Size);
        Assert.AreEqual(new Size32(4, 8), small.GainMap.Size);

        // MaxWidth / MaxHeight check
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(file, new BitmapDecodeOptions { MaxWidth = 20 })).Error);

        // Combined MaxBytes rejects when base + map together exceed budget even if base alone fits
        var baseOnlyMemory = 32 * 16 * 4 + 32 * 48; // ~3,584 B
        var totalMemory = baseOnlyMemory + (16 * 8 * 1 + 16 * 48); // ~4,480 B
        var tightOptions = new BitmapDecodeOptions { MaxBytes = baseOnlyMemory + 200 };
        Assert.IsNotNull(Bitmap.Decode(file, tightOptions));
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(file, tightOptions)).Error);
        Assert.IsNotNull(GainMapImage.Decode(file, new BitmapDecodeOptions { MaxBytes = totalMemory + 4096 }));
    }

    [TestMethod]
    public void DamagedOrAdversarialFiles_FailSafelyWhileBitmapDecodeStillWorks()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 90, 140, 210);
        var mapJpeg = EncodeGrayGradientJpeg(8, 6);

        // 1. Plain JPEG (no gain map) -> GainMapImage throws Unsupported, Bitmap works
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(baseJpeg)).Error);

        // 2. Zero denominators in every ISO rational field -> BitmapDecodeException(Damaged)
        byte[][] zeroDenPayloads =
        [
            BuildIsoMetadataPayload(false, true, (0, 0), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 0), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 0, 2, 1, 1, 1, 0, 1, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 0, 1, 1, 0, 1, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 0, 0, 1, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 0, 0, 1)]),
            BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 0)]),
            BuildIsoCommonDenominatorPayload(0, 0, 2, 0, 2, 1, 0, 0),
        ];
        foreach (var badIso in zeroDenPayloads)
        {
            var file = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: badIso, useMpf: true);
            Assert.IsNotNull(Bitmap.Decode(file));
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(file)).Error);
        }

        // 3. Unsupported ISO minimum_version = 1
        var v1Iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)], minimumVersion: 1);
        var v1File = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: v1Iso, useMpf: true);
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(v1File)).Error);

        // 4. Missing or truncated secondary JPEG -> Bitmap.Decode succeeds, GainMapImage.Decode throws
        var validIso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var validFile = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: validIso, useMpf: true);
        var truncatedSecondary = validFile[..(validFile.Length - mapJpeg.Length / 2)];
        Assert.IsNotNull(Bitmap.Decode(truncatedSecondary));
        Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(truncatedSecondary));

        // 5. Self-nesting MPF (secondary offset == 0) and out-of-bounds MPF offset (0xFFFFFF00)
        var selfNesting = BuildBadMpfJpeg(baseJpeg, secondOffset: 0, secondSize: (uint)baseJpeg.Length);
        Assert.IsNotNull(Bitmap.Decode(selfNesting));
        Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(selfNesting));

        var oobMpf = BuildBadMpfJpeg(baseJpeg, secondOffset: 0xFFFF_FF00u, secondSize: 100);
        Assert.IsNotNull(Bitmap.Decode(oobMpf));
        Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(oobMpf));

        // 6. DTD entity expansion in XMP is rejected safely
        var dtdXmp = """
            <!DOCTYPE x [<!ENTITY a "xxxxxxxxxx"><!ENTITY b "&a;&a;&a;&a;&a;">]>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/" hdrgm:Version="1.0" hdrgm:GainMapMax="2" hdrgm:HDRCapacityMax="2"/>
            </rdf:RDF></x:xmpmeta>
            """;
        var dtdFile = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: false, secondaryXmp: dtdXmp, useMpf: true);
        Assert.IsNotNull(Bitmap.Decode(dtdFile));
        Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(dtdFile));

        // 7. Non-JPEG file (PNG) throws Unsupported
        var png = CreateSolidRgba8(4, 4, 255, 0, 0, 255).Encode(PngEncodeOptions.Default);
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(png)).Error);

        // 8. Stream Load enforces MaxBytes on file length via FileContent (Decode only checks decoded pixels, like Bitmap.Decode)
        using var limitedStream = new MemoryStream(validFile);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Load(limitedStream, new BitmapDecodeOptions { MaxBytes = 128 })).Error);

        // 9. Mid-scan damaged 3-channel gain map with AllowIncomplete=true throws BitmapDecodeException (never ArgumentException)
        var rgbMap32 = EncodeSolidJpeg(32, 32, 200, 100, 50);
        var damagedRgbMap = (byte[])rgbMap32.Clone();
        damagedRgbMap[damagedRgbMap.Length - 20] = 0xFF;
        damagedRgbMap[damagedRgbMap.Length - 19] = 0xD9;
        var fileWithDamaged3Ch = BuildGainMapJpeg(baseJpeg, damagedRgbMap, primaryIsoVersion: true, secondaryIsoPayload: validIso, useMpf: true);
        Assert.ThrowsExactly<BitmapDecodeException>(() => GainMapImage.Decode(fileWithDamaged3Ch, new BitmapDecodeOptions { AllowIncomplete = true }));
    }

    [TestMethod]
    public void ExtremeFiniteMetadata_ProducesFiniteHalfRangeColors()
    {
        var baseBmp = CreateSolidRgba8(2, 2, 0, 128, 255, 255);
        var mapBmp = CreateGray8(2, 2, 255);
        GainMapChannel[] extremeChannels =
        [
            new() { MinStops = 0.0, MaxStops = 1e300, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            new() { MinStops = -1e300, MaxStops = 1e300, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
            new() { MinStops = 0.0, MaxStops = 1e300, Gamma = 1e-300, BaseOffset = 1e300, AlternateOffset = 1e300 },
            new() { MinStops = -1e300, MaxStops = 0.0, Gamma = 1e300, BaseOffset = -1e300, AlternateOffset = 1e300 },
            new() { MinStops = double.MinValue / 4, MaxStops = double.MaxValue / 4, Gamma = 1.0, BaseOffset = 0.0, AlternateOffset = 0.0 },
        ];

        foreach (var ch in extremeChannels)
        {
            var meta = new GainMapMetadata
            {
                Red = ch,
                Green = ch,
                Blue = ch,
                BaseHeadroom = 1.0,
                AlternateHeadroom = 4.0,
                Primaries = ColorPrimaries.DisplayP3,
            };
            _ = new GainMapImage(baseBmp, mapBmp, meta);
            foreach (var w in (double[])[1.0, -1.0])
            {
                var actual = GainMapFormula.ApplyPixel(Color.FromLinear(0.0, 0.5, 1.0, 0.75), 1.0, 0.5, 0.0, meta, BitmapFormat.Rgba8Srgb, w);
                Assert.IsTrue(float.IsFinite(actual.R) && Math.Abs(actual.R) <= 65504f);
                Assert.IsTrue(float.IsFinite(actual.G) && Math.Abs(actual.G) <= 65504f);
                Assert.IsTrue(float.IsFinite(actual.B) && Math.Abs(actual.B) <= 65504f);
                Assert.AreEqual(0.75f, actual.A, 1e-6f);

                var refColor = GainMapReference.ApplyPixel((0.0, 0.5, 1.0, 0.75), (1.0, 0.5, 0.0), meta, BitmapFormat.Rgba8Srgb, w > 0 ? 4.0 : 1.0);
                Assert.IsTrue(double.IsFinite(refColor.R) && Math.Abs(refColor.R) <= 65504.0);
            }
        }
    }

    [TestMethod]
    public void ReviewEdgeCases_PrimariesVersionOnlyIsoGContainerAndXmpLimits()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 140, 100, 80);
        var grayMapJpeg = EncodeGrayGradientJpeg(8, 6);

        // 1. Untagged JPEG decoded to Rgba8DisplayP3 still resolves Primaries to Srgb (not Automatic)
        var xmpFile = BuildGainMapJpeg(baseJpeg, grayMapJpeg, primaryIsoVersion: false, secondaryXmp: MinimalXmp, useMpf: true);
        var untaggedAsP3 = GainMapImage.Decode(xmpFile, new BitmapDecodeOptions { Format = BitmapFormat.Rgba8DisplayP3 });
        Assert.AreEqual(ColorPrimaries.Srgb, untaggedAsP3.Metadata.Primaries);

        // 2. LUT-based (A2B0) RGB ICC profile resolves to Automatic (not misclassified as Srgb)
        var lutIcc = IccBuilder.Create("RGB ", "XYZ ", ("desc", IccBuilder.Text("LUT RGB")), ("A2B0", CreateIdentityA2B0Lut()));
        var baseWithLut = InsertIcc(baseJpeg, lutIcc);
        var iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var lutFile = BuildGainMapJpeg(baseWithLut, grayMapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso, useMpf: true);
        var decodedLut = GainMapImage.Decode(lutFile);
        Assert.AreEqual(ColorPrimaries.Automatic, decodedLut.Metadata.Primaries);

        // 3. Secondary JPEG with a 4-byte version-only ISO segment + valid XMP falls through to XMP
        var secWith4ByteIsoAndXmp = InsertAppSegment(
            InsertAppSegment(grayMapJpeg, 0xE1, [.. JpegGainMap.XmpPrefix, .. Encoding.UTF8.GetBytes(MinimalXmp)]),
            0xE2, [.. JpegGainMap.IsoPrefix, 0, 0, 0, 0]);
        var fileVersionOnlyIso = BuildGainMapJpeg(baseJpeg, secWith4ByteIsoAndXmp, primaryIsoVersion: true, useMpf: true);
        var decodedFallback = GainMapImage.Decode(fileVersionOnlyIso);
        Assert.AreEqual(4.0, decodedFallback.Metadata.AlternateHeadroom, 1e-12);

        // 4. GContainer: shared item with Length="0" + nested <rdf:Description> inside <Container:Item>
        var secondary = InsertAppSegment(grayMapJpeg, 0xE1, [.. JpegGainMap.XmpPrefix, .. Encoding.UTF8.GetBytes(MinimalXmp)]);
        var nestedGContainerXmp = string.Create(CultureInfo.InvariantCulture, $"""
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns:c="http://ns.google.com/photos/1.0/container/" xmlns:i="http://ns.google.com/photos/1.0/container/item/">
                  <c:Directory><rdf:Seq>
                    <rdf:li><c:Item><rdf:Description i:Semantic="Primary" i:Mime="image/jpeg"/></c:Item></rdf:li>
                    <rdf:li><c:Item i:Semantic="Original" i:Mime="image/jpeg" i:Length="0"/></rdf:li>
                    <rdf:li><c:Item><rdf:Description i:Semantic="GainMap" i:Mime="image/jpeg" i:Length="{secondary.Length}"/></c:Item></rdf:li>
                  </rdf:Seq></c:Directory>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """);
        var primaryGc = InsertAppSegment(baseJpeg, 0xE1, [.. JpegGainMap.XmpPrefix, .. Encoding.UTF8.GetBytes(nestedGContainerXmp)]);
        byte[] gcFile = [.. primaryGc, .. secondary];
        Assert.IsTrue(BitmapInfo.Read(gcFile).HasGainMap);
        Assert.AreEqual(4.0, GainMapImage.Decode(gcFile).Metadata.AlternateHeadroom, 1e-12);

        // 5. GContainer Item:Padding overflow must be rejected without signed long wraparound
        var overflowPaddingXmp = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns:Container="http://ns.google.com/photos/1.0/container/" xmlns:Item="http://ns.google.com/photos/1.0/container/item/">
                  <Container:Directory><rdf:Seq>
                    <rdf:li><Container:Item Item:Semantic="Primary" Item:Padding="9223372036854775807"/></rdf:li>
                    <rdf:li><Container:Item Item:Semantic="GainMap" Item:Mime="image/jpeg" Item:Length="100"/></rdf:li>
                  </rdf:Seq></Container:Directory>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """;
        Assert.IsFalse(JpegGainMap.TryParseGContainerGainMapRange(Encoding.UTF8.GetBytes(overflowPaddingXmp), 1000, 2000, out _, out _));

        // 6. XMP rejects negative OffsetSDR/OffsetHDR and equal HDRCapacityMin == HDRCapacityMax
        var negOffsetXmp = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/" hdrgm:Version="1.0" hdrgm:GainMapMax="2" hdrgm:HDRCapacityMax="2" hdrgm:OffsetSDR="-0.1"/>
            </rdf:RDF></x:xmpmeta>
            """;
        var eqCapXmp = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/" hdrgm:Version="1.0" hdrgm:GainMapMax="2" hdrgm:HDRCapacityMin="2" hdrgm:HDRCapacityMax="2"/>
            </rdf:RDF></x:xmpmeta>
            """;
        Assert.ThrowsExactly<BitmapDecodeException>(() => JpegGainMap.TryParseXmpMetadata(Encoding.UTF8.GetBytes(negOffsetXmp), null, out _));
        Assert.ThrowsExactly<BitmapDecodeException>(() => JpegGainMap.TryParseXmpMetadata(Encoding.UTF8.GetBytes(eqCapXmp), null, out _));
    }

    [TestMethod]
    public void XmpXmlReader_MatchesSystemXmlReaderAndAllocatesNothingOnNonGainMapXmp()
    {
        // Zero allocation when scanning a normal XMP packet without a gain map
        var plainXmp = Encoding.UTF8.GetBytes("""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description xmlns:dc="http://purl.org/dc/elements/1.1/" dc:title="Plain photo"/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """);
        _ = JpegGainMap.HasXmpGainMapMarker(plainXmp);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsFalse(JpegGainMap.HasXmpGainMapMarker(plainXmp));
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);

        // Compare our reader against System.Xml.XmlReader across diverse valid XMP packets:
        // custom prefixes (gm: instead of hdrgm:), entities (&amp;, &#49;, &#x30;), CDATA, comments, PIs, and > 80 attributes!
        var manyAttrs = string.Join(" ", Enumerable.Range(0, 85).Select(i => $"crs:Attr{i}=\"{i}\""));
        string[] samples =
        [
            MinimalXmp,
            $"""
            <?xpacket begin="" id="test"?>
            <!-- comment mentioning hdrgm:Version="9.9" -->
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns:crs="http://ns.adobe.com/camera-raw-settings/1.0/" xmlns:gm="http://ns.adobe.com/hdr-gain-map/1.0/"
                  {manyAttrs}
                  gm:Version="&#49;.&#x30;"
                  gm:GainMapMin="-0.25"
                  gm:GainMapMax="3.5"
                  gm:Gamma="1.25"
                  gm:OffsetSDR="0.015625"
                  gm:OffsetHDR="0.015625"
                  gm:HDRCapacityMin="0"
                  gm:HDRCapacityMax="3.5"/>
              </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """,
            """
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description xmlns="http://ns.adobe.com/hdr-gain-map/1.0/">
                  <Version><![CDATA[1.0]]></Version>
                  <GainMapMax><rdf:Seq><rdf:li>2.0</rdf:li><rdf:li>2.5</rdf:li><rdf:li>3.0</rdf:li></rdf:Seq></GainMapMax>
                  <HDRCapacityMax>3.0</HDRCapacityMax>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            """,
        ];

        foreach (var sample in samples)
        {
            var utf8 = Encoding.UTF8.GetBytes(sample);
            Assert.AreEqual(XmlReaderHasMarker(utf8), JpegGainMap.HasXmpGainMapMarker(utf8));
            Assert.IsTrue(JpegGainMap.TryParseXmpMetadata(utf8, null, out var ours));
            var sys = XmlReaderParseMetadata(utf8);
            Assert.AreEqual(sys, ours);
        }

        // Randomized mutations: ours never hangs or throws non-BitmapDecodeException, and agrees with XmlReader whenever XmlReader accepts it
        var random = new Random(12345);
        foreach (var sample in samples)
        {
            var src = Encoding.UTF8.GetBytes(sample);
            for (var i = 0; i < 100; i++)
            {
                var mut = (byte[])src.Clone();
                var pos = random.Next(mut.Length);
                mut[pos] = (byte)random.Next(256);
                if (random.Next(3) == 0 && mut.Length > 10)
                {
                    mut = mut[..random.Next(1, mut.Length)];
                }

                // Must never throw anything from HasXmpGainMapMarker
                var ourMarker = JpegGainMap.HasXmpGainMapMarker(mut);
                GainMapMetadata? ourMeta = null;
                try
                {
                    if (JpegGainMap.TryParseXmpMetadata(mut, null, out var parsed))
                    {
                        ourMeta = parsed;
                    }
                }
                catch (BitmapDecodeException)
                {
                }

                // Whenever System.Xml.XmlReader parses valid metadata without error, ours must agree!
                try
                {
                    var sysMarker = XmlReaderHasMarker(mut);
                    if (XmlReaderTryParseMetadata(mut, out var sysMeta))
                    {
                        Assert.AreEqual(sysMarker, ourMarker);
                        Assert.AreEqual(sysMeta, ourMeta);
                    }
                }
                catch (XmlException)
                {
                }
            }
        }
    }

    private static bool XmlReaderHasMarker(byte[] utf8)
    {
        try
        {
            using var r = CreateSystemXmlReader(utf8);
            var has = r.Read();
            while (has)
            {
                if (r.NodeType == XmlNodeType.Element)
                {
                    if (r.NamespaceURI == "http://ns.adobe.com/hdr-gain-map/1.0/" && r.LocalName == "Version") return true;
                    if (r.NamespaceURI == "http://ns.google.com/photos/1.0/container/item/" && r.LocalName == "Semantic")
                    {
                        if (r.ReadElementContentAsString().Trim() == "GainMap") return true;
                        has = !r.EOF;
                        continue;
                    }
                    if (r.GetAttribute("Version", "http://ns.adobe.com/hdr-gain-map/1.0/") is not null) return true;
                    if (r.GetAttribute("Semantic", "http://ns.google.com/photos/1.0/container/item/") == "GainMap") return true;
                }
                has = r.Read();
            }
        }
        catch (XmlException)
        {
        }
        return false;
    }

    private static GainMapMetadata XmlReaderParseMetadata(byte[] utf8)
    {
        Assert.IsTrue(XmlReaderTryParseMetadata(utf8, out var meta));
        return meta;
    }

    private static bool XmlReaderTryParseMetadata(byte[] utf8, out GainMapMetadata metadata)
    {
        metadata = default;
        const string ns = "http://ns.adobe.com/hdr-gain-map/1.0/";
        const string rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
        string? ver = null;
        double[]? min = null, max = null, gamma = null, osdr = null, ohdr = null;
        double? cmin = null, cmax = null;
        bool? isHdr = null;

        using var r = CreateSystemXmlReader(utf8);
        var has = r.Read();
        while (has)
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                if (r.HasAttributes)
                {
                    while (r.MoveToNextAttribute())
                    {
                        if (r.NamespaceURI != ns) continue;
                        var v = r.Value.Trim();
                        switch (r.LocalName)
                        {
                            case "Version": ver = v; break;
                            case "GainMapMin": if (!TryD(v, out var d0)) return false; min = [d0]; break;
                            case "GainMapMax": if (!TryD(v, out var d1)) return false; max = [d1]; break;
                            case "Gamma": if (!TryD(v, out var d2)) return false; gamma = [d2]; break;
                            case "OffsetSDR": if (!TryD(v, out var d3)) return false; osdr = [d3]; break;
                            case "OffsetHDR": if (!TryD(v, out var d4)) return false; ohdr = [d4]; break;
                            case "HDRCapacityMin": if (!TryD(v, out var d5)) return false; cmin = d5; break;
                            case "HDRCapacityMax": if (!TryD(v, out var d6)) return false; cmax = d6; break;
                            case "BaseRenditionIsHDR": if (!bool.TryParse(v, out var b0)) return false; isHdr = b0; break;
                        }
                    }
                    r.MoveToElement();
                }
                if (r.NamespaceURI == ns)
                {
                    switch (r.LocalName)
                    {
                        case "Version": ver = r.ReadElementContentAsString().Trim(); has = !r.EOF; continue;
                        case "HDRCapacityMin": if (!TryD(r.ReadElementContentAsString().Trim(), out var d5)) return false; cmin = d5; has = !r.EOF; continue;
                        case "HDRCapacityMax": if (!TryD(r.ReadElementContentAsString().Trim(), out var d6)) return false; cmax = d6; has = !r.EOF; continue;
                        case "BaseRenditionIsHDR": if (!bool.TryParse(r.ReadElementContentAsString().Trim(), out var b0)) return false; isHdr = b0; has = !r.EOF; continue;
                        case "GainMapMin": if (!TrySeq(r, out min)) return false; break;
                        case "GainMapMax": if (!TrySeq(r, out max)) return false; break;
                        case "Gamma": if (!TrySeq(r, out gamma)) return false; break;
                        case "OffsetSDR": if (!TrySeq(r, out osdr)) return false; break;
                        case "OffsetHDR": if (!TrySeq(r, out ohdr)) return false; break;
                    }
                }
            }
            has = r.Read();
        }

        if (ver != "1.0" || max is null || cmax is null) return false;
        double[] Exp(double[]? a, double def) => a is null ? [def, def, def] : a.Length == 1 ? [a[0], a[0], a[0]] : a;
        var mn = Exp(min, 0); var mx = Exp(max, 0); var gm = Exp(gamma, 1); var sdr = Exp(osdr, 1.0 / 64.0); var hdr = Exp(ohdr, 1.0 / 64.0);
        if (mn.Length != 3 || mx.Length != 3 || gm.Length != 3 || sdr.Length != 3 || hdr.Length != 3) return false;
        var capMin = cmin ?? 0; var capMax = cmax.Value; var hb = isHdr ?? false;
        if (!(capMin >= 0 && capMax > capMin)) return false;
        for (var i = 0; i < 3; i++) if (sdr[i] < 0 || hdr[i] < 0 || mx[i] < mn[i] || gm[i] <= 0) return false;
        var bOff = hb ? hdr : sdr; var aOff = hb ? sdr : hdr;
        metadata = new GainMapMetadata
        {
            Red = new() { MinStops = mn[0], MaxStops = mx[0], Gamma = gm[0], BaseOffset = bOff[0], AlternateOffset = aOff[0] },
            Green = new() { MinStops = mn[1], MaxStops = mx[1], Gamma = gm[1], BaseOffset = bOff[1], AlternateOffset = aOff[1] },
            Blue = new() { MinStops = mn[2], MaxStops = mx[2], Gamma = gm[2], BaseOffset = bOff[2], AlternateOffset = aOff[2] },
            BaseHeadroom = Math.Pow(2, hb ? capMax : capMin),
            AlternateHeadroom = Math.Pow(2, hb ? capMin : capMax),
            Primaries = ColorPrimaries.Srgb,
        };
        return true;

        static bool TryD(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
        static bool TrySeq(XmlReader r, out double[]? arr)
        {
            arr = null;
            if (r.IsEmptyElement) return false;
            var d = r.Depth;
            var list = new List<double>();
            string? txt = null;
            var h = r.Read();
            while (h && !(r.NodeType == XmlNodeType.EndElement && r.Depth == d))
            {
                if (r.NodeType == XmlNodeType.Element && r.NamespaceURI == rdf && r.LocalName == "li")
                {
                    if (!TryD(r.ReadElementContentAsString().Trim(), out var v)) return false;
                    list.Add(v);
                    h = !r.EOF;
                    continue;
                }
                if (r.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && list.Count == 0) txt += r.Value.Trim();
                h = r.Read();
            }
            if (list.Count > 0) { arr = [.. list]; return list.Count is 1 or 3; }
            if (txt is not null && TryD(txt, out var single)) { arr = [single]; return true; }
            return false;
        }
    }

    private static XmlReader CreateSystemXmlReader(byte[] utf8) => XmlReader.Create(
        new MemoryStream(utf8.AsSpan().TrimEnd((byte)0).ToArray(), writable: false),
        new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true, ConformanceLevel = ConformanceLevel.Fragment });

    private static byte[] CreateIdentityA2B0Lut()
    {
        // Minimal valid ICC lut8Type (mft1): 3 input, 3 output, 2x2x2 CLUT, 256-entry identity input/output tables
        var buf = new byte[48 + 3 * 256 + 8 * 3 + 3 * 256];
        Encoding.ASCII.GetBytes("mft1").CopyTo(buf, 0);
        buf[8] = 3; buf[9] = 3; buf[10] = 2;
        // 3x3 identity matrix (s15Fixed16Number: 0x00010000 on diagonal)
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(12), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(28), 0x00010000);
        BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(44), 0x00010000);
        var pos = 48;
        for (var c = 0; c < 3; c++) for (var i = 0; i < 256; i++) buf[pos++] = (byte)i;
        for (var r = 0; r < 2; r++) for (var g = 0; g < 2; g++) for (var b = 0; b < 2; b++)
        {
            buf[pos++] = (byte)(r * 255); buf[pos++] = (byte)(g * 255); buf[pos++] = (byte)(b * 255);
        }
        for (var c = 0; c < 3; c++) for (var i = 0; i < 256; i++) buf[pos++] = (byte)i;
        return buf;
    }

    [TestMethod]
    public async Task LoadAndLoadAsync_WorkFromFileAndStream()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 150, 100, 50);
        var mapJpeg = EncodeGrayGradientJpeg(8, 6);
        var iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var file = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso, useMpf: true);

        var path = Path.Combine(Path.GetTempPath(), $"xenoatom-gm-{Guid.NewGuid():N}.jpg");
        try
        {
            await File.WriteAllBytesAsync(path, file);
            Assert.AreEqual(new Size32(16, 12), GainMapImage.Load(path).Size);
            Assert.AreEqual(new Size32(16, 12), (await GainMapImage.LoadAsync(path)).Size);
            using var ms1 = new MemoryStream(file);
            Assert.AreEqual(new Size32(16, 12), GainMapImage.Load(ms1).Size);
            using var ms2 = new MemoryStream(file);
            Assert.AreEqual(new Size32(16, 12), (await GainMapImage.LoadAsync(ms2)).Size);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    public void PngPeakLuminance_ReadsClliBeforeMdcvAndPropagatesToFloatBitmaps()
    {
        var basePng = CreateSolidRgba8(4, 4, 200, 150, 100, 255).Encode(PngEncodeOptions.Default);
        Assert.IsNull(BitmapInfo.Read(basePng).PeakLuminance);
        Assert.IsNull(Bitmap.Decode(basePng, new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear }).PeakLuminance);

        // cLLI = 1500 cd/m² (15_000_000 in 0.0001 cd/m²)
        var clli = CreateClliChunk(1500.0, 400.0);
        // mDCV = 4000 cd/m²
        var mdcv = CreateMdcvChunk(4000.0, 0.005);

        // mDCV alone
        var pngMdcv = PngTests.InsertChunk(basePng, "mDCV"u8, mdcv);
        Assert.AreEqual(4000.0, BitmapInfo.Read(pngMdcv).PeakLuminance);
        var f16Mdcv = Bitmap.Decode(pngMdcv, new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear });
        Assert.AreEqual(4000.0, f16Mdcv.PeakLuminance);
        // Decoding to 8-bit sRGB clips highlights -> PeakLuminance is null
        Assert.IsNull(Bitmap.Decode(pngMdcv, new BitmapDecodeOptions { Format = BitmapFormat.Rgba8Srgb }).PeakLuminance);
        // ConvertTo preserves PeakLuminance for RgbaF16Linear and clears it for 8-bit formats
        Assert.AreEqual(4000.0, f16Mdcv.ConvertTo(BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight).PeakLuminance);
        Assert.IsNull(f16Mdcv.ConvertTo(BitmapFormat.Rgba8Srgb).PeakLuminance);

        // cLLI wins over mDCV when both are > 0
        var pngBoth = PngTests.InsertChunk(pngMdcv, "cLLI"u8, clli);
        Assert.AreEqual(1500.0, BitmapInfo.Read(pngBoth).PeakLuminance);
        Assert.AreEqual(1500.0, Bitmap.Decode(pngBoth, new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear }).PeakLuminance);

        // cLLI == 0 falls back to mDCV
        var pngZeroClli = PngTests.InsertChunk(pngMdcv, "cLLI"u8, CreateClliChunk(0.0, 0.0));
        Assert.AreEqual(4000.0, BitmapInfo.Read(pngZeroClli).PeakLuminance);

        // Draft lowercase chunk names (cLLi / mDCv) also work
        var pngDraft = PngTests.InsertChunk(basePng, "cLLi"u8, CreateClliChunk(1000.0, 250.0));
        Assert.AreEqual(1000.0, BitmapInfo.Read(pngDraft).PeakLuminance);

        // BitmapDecodeOptions.CreateBitmap propagates info.PeakLuminance to RgbaF16Linear
        var customInfo = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new Size32(2, 2), PeakLuminance = 2500.0 };
        var createdF16 = new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear }.CreateBitmap(customInfo, new Size32(2, 2), new byte[2 * 2 * 4], 8);
        Assert.AreEqual(2500.0, createdF16.PeakLuminance);
        var createdSrgb = BitmapDecodeOptions.Default.CreateBitmap(customInfo, new Size32(2, 2), new byte[2 * 2 * 4], 8);
        Assert.IsNull(createdSrgb.PeakLuminance);

        // Validation on BitmapInfo.PeakLuminance and VideoFormat.PeakLuminance
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new Size32(1, 1), PeakLuminance = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new Size32(1, 1), PeakLuminance = -10 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new Size32(1, 1), PeakLuminance = double.NaN });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VideoFormat { PeakLuminance = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VideoFormat { PeakLuminance = double.PositiveInfinity });
        Assert.AreEqual(1000.0, new VideoFormat { PeakLuminance = 1000.0 }.PeakLuminance);
    }

    // --- Synthetic file builders (also reused by DamagedFileTests) ---

    internal const string MinimalXmp = """
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/"
              hdrgm:Version="1.0"
              hdrgm:GainMapMax="2.0"
              hdrgm:HDRCapacityMax="2.0"/>
          </rdf:RDF>
        </x:xmpmeta>
        """;

    internal static byte[] CreateClliChunk(double maxCllNits, double maxFallNits)
    {
        var buf = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(0, 4), (uint)Math.Round(maxCllNits * 10_000.0));
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4, 4), (uint)Math.Round(maxFallNits * 10_000.0));
        return buf;
    }

    internal static byte[] CreateMdcvChunk(double maxNits, double minNits)
    {
        var buf = new byte[24];
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(16, 4), (uint)Math.Round(maxNits * 10_000.0));
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(20, 4), (uint)Math.Round(minNits * 10_000.0));
        return buf;
    }

    internal static byte[] EncodeSolidJpeg(int width, int height, byte r, byte g, byte b)
        => CreateSolidRgba8(width, height, r, g, b, 255).Encode(new JpegEncodeOptions { Quality = 95 });

    internal static byte[] EncodeGrayGradientJpeg(int width, int height)
    {
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixels[y * width + x] = (byte)(255 * (x + y) / Math.Max(1, width + height - 2));
            }
        }
        return new Bitmap(new Size32(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels).Encode(new JpegEncodeOptions { Quality = 95 });
    }

    internal static byte[] InsertIcc(byte[] jpeg, byte[] icc)
    {
        var payload = new byte[14 + icc.Length];
        "ICC_PROFILE\0"u8.CopyTo(payload);
        payload[12] = 1;
        payload[13] = 1;
        icc.CopyTo(payload.AsSpan(14));
        return InsertAppSegment(jpeg, 0xE2, payload);
    }

    internal static byte[] BuildIsoMetadataPayload(
        bool isMultiChannel,
        bool useBaseColorSpace,
        (uint N, uint D) baseLogHeadroom,
        (uint N, uint D) altLogHeadroom,
        (int MinN, uint MinD, int MaxN, uint MaxD, uint GammaN, uint GammaD, int BaseOffN, uint BaseOffD, int AltOffN, uint AltOffD)[] channels,
        ushort minimumVersion = 0,
        ushort writerVersion = 0,
        byte[]? trailingBytes = null)
    {
        var extra = trailingBytes?.Length ?? 0;
        var buf = new byte[5 + 16 + channels.Length * 40 + extra];
        var pos = 0;
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(pos), minimumVersion); pos += 2;
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(pos), writerVersion); pos += 2;
        buf[pos++] = (byte)((isMultiChannel ? 0x80 : 0) | (useBaseColorSpace ? 0x40 : 0));
        WriteU32(buf, ref pos, baseLogHeadroom.N);
        WriteU32(buf, ref pos, baseLogHeadroom.D);
        WriteU32(buf, ref pos, altLogHeadroom.N);
        WriteU32(buf, ref pos, altLogHeadroom.D);
        foreach (var ch in channels)
        {
            WriteS32(buf, ref pos, ch.MinN); WriteU32(buf, ref pos, ch.MinD);
            WriteS32(buf, ref pos, ch.MaxN); WriteU32(buf, ref pos, ch.MaxD);
            WriteU32(buf, ref pos, ch.GammaN); WriteU32(buf, ref pos, ch.GammaD);
            WriteS32(buf, ref pos, ch.BaseOffN); WriteU32(buf, ref pos, ch.BaseOffD);
            WriteS32(buf, ref pos, ch.AltOffN); WriteU32(buf, ref pos, ch.AltOffD);
        }
        trailingBytes?.CopyTo(buf.AsSpan(pos));
        return buf;
    }

    internal static byte[] BuildIsoCommonDenominatorPayload(uint den, uint baseN, uint altN, int minN, int maxN, uint gammaN, int baseOffN, int altOffN)
    {
        var buf = new byte[5 + 4 + 8 + 20];
        var pos = 0;
        pos += 4; // min_version = 0, writer_version = 0
        buf[pos++] = 0x40 | 0x08; // useBaseColorSpace | useCommonDenominator
        WriteU32(buf, ref pos, den);
        WriteU32(buf, ref pos, baseN);
        WriteU32(buf, ref pos, altN);
        WriteS32(buf, ref pos, minN);
        WriteS32(buf, ref pos, maxN);
        WriteU32(buf, ref pos, gammaN);
        WriteS32(buf, ref pos, baseOffN);
        WriteS32(buf, ref pos, altOffN);
        return buf;
    }

    internal static byte[] BuildGainMapJpeg(
        byte[] baseJpeg,
        byte[] mapJpeg,
        bool primaryIsoVersion,
        byte[]? secondaryIsoPayload = null,
        string? secondaryXmp = null,
        bool useMpf = true,
        bool useGContainer = false)
    {
        // Decorate secondary JPEG with ISO and/or XMP metadata
        var secondary = mapJpeg;
        if (secondaryXmp is not null)
        {
            secondary = InsertAppSegment(secondary, 0xE1, [.. JpegGainMap.XmpPrefix, .. Encoding.UTF8.GetBytes(secondaryXmp)]);
        }
        if (secondaryIsoPayload is not null)
        {
            secondary = InsertAppSegment(secondary, 0xE2, [.. JpegGainMap.IsoPrefix, .. secondaryIsoPayload]);
        }

        // Decorate primary JPEG with version marker / GContainer XMP / MPF
        var primary = baseJpeg;
        if (primaryIsoVersion)
        {
            primary = InsertAppSegment(primary, 0xE2, [.. JpegGainMap.IsoPrefix, 0, 0, 0, 0]);
        }
        if (!primaryIsoVersion || useGContainer)
        {
            var gcontainerXml = useGContainer
                ? string.Create(CultureInfo.InvariantCulture, $"""
                    <x:xmpmeta xmlns:x="adobe:ns:meta/">
                      <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                        <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/"
                          xmlns:Container="http://ns.google.com/photos/1.0/container/"
                          xmlns:Item="http://ns.google.com/photos/1.0/container/item/"
                          hdrgm:Version="1.0">
                          <Container:Directory><rdf:Seq>
                            <rdf:li rdf:parseType="Resource"><Container:Item Item:Semantic="Primary" Item:Mime="image/jpeg"/></rdf:li>
                            <rdf:li rdf:parseType="Resource"><Container:Item Item:Semantic="GainMap" Item:Mime="image/jpeg" Item:Length="{secondary.Length}"/></rdf:li>
                          </rdf:Seq></Container:Directory>
                        </rdf:Description>
                      </rdf:RDF>
                    </x:xmpmeta>
                    """)
                : """
                    <x:xmpmeta xmlns:x="adobe:ns:meta/">
                      <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                        <rdf:Description xmlns:hdrgm="http://ns.adobe.com/hdr-gain-map/1.0/" hdrgm:Version="1.0"/>
                      </rdf:RDF>
                    </x:xmpmeta>
                    """;
            primary = InsertAppSegment(primary, 0xE1, [.. JpegGainMap.XmpPrefix, .. Encoding.UTF8.GetBytes(gcontainerXml)]);
        }

        if (useMpf)
        {
            // Insert MPF right after SOI (offset 2): APP2 marker (2) + length (2) + "MPF\0" (4) => TIFF origin is at file offset 10!
            const int mpfContentLength = 4 + 8 + 2 + 2 * 12 + 4 + 2 * 16; // 74 bytes
            const int mpfTotalSegmentBytes = 2 + 2 + mpfContentLength; // 78 bytes
            var finalPrimaryLength = primary.Length + mpfTotalSegmentBytes;
            const int tiffOrigin = 2 + 2 + 2 + 4; // 10
            var mpfPayload = BuildMpfPayload((uint)finalPrimaryLength, (uint)secondary.Length, (uint)(finalPrimaryLength - tiffOrigin));
            primary = InsertAppSegment(primary, 0xE2, mpfPayload);
        }

        return [.. primary, .. secondary];
    }

    private static byte[] BuildBadMpfJpeg(byte[] baseJpeg, uint secondOffset, uint secondSize)
    {
        var primary = InsertAppSegment(baseJpeg, 0xE2, [.. JpegGainMap.IsoPrefix, 0, 0, 0, 0]);
        var mpfPayload = BuildMpfPayload((uint)primary.Length, secondSize, secondOffset);
        return InsertAppSegment(primary, 0xE2, mpfPayload);
    }

    private static byte[] BuildMpfPayload(uint primarySize, uint secondarySize, uint secondaryRelOffset)
    {
        // Big-endian CIPA DC-007-2009 MPF APP2 payload: "MPF\0" + TIFF header + IFD (2 tags) + 2 MP entries
        var buf = new byte[4 + 8 + 2 + 24 + 4 + 32];
        "MPF\0"u8.CopyTo(buf);
        var o = 4;
        buf[o] = (byte)'M'; buf[o + 1] = (byte)'M';
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 2), 42);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 4), 8); // IFD at offset 8
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 8), 2); // 2 entries
        // Entry 0: 0xB001 NumberOfImages = 2
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 10), 0xB001);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 12), 4);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 14), 1);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 18), 2);
        // Entry 1: 0xB002 MPEntry (32 bytes at offset 8 + 2 + 24 + 4 = 38)
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 22), 0xB002);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(o + 24), 7);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 26), 32);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 30), 38);
        // Next IFD = 0
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 34), 0);
        // MP Entry 0 (primary)
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 38), 0x00030000);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 42), primarySize);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 46), 0);
        // MP Entry 1 (secondary)
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 54), 0);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 58), secondarySize);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(o + 62), secondaryRelOffset);
        return buf;
    }

    private static byte[] InsertAppSegment(byte[] jpeg, byte marker, ReadOnlySpan<byte> payload)
    {
        var segLen = payload.Length + 2;
        return [0xFF, 0xD8, 0xFF, marker, (byte)(segLen >> 8), (byte)segLen, .. payload, .. jpeg.AsSpan(2)];
    }

    private static void WriteU32(byte[] buf, ref int pos, uint value) { BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(pos), value); pos += 4; }
    private static void WriteS32(byte[] buf, ref int pos, int value) { BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(pos), value); pos += 4; }

    private static Bitmap CreateSolidRgba8(int width, int height, byte r, byte g, byte b, byte a)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r; pixels[i + 1] = g; pixels[i + 2] = b; pixels[i + 3] = a;
        }
        return new Bitmap(new Size32(width, height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, pixels);
    }

    private static Bitmap CreateSolidBitmap(int width, int height, BitmapFormat format, byte r, byte g, byte b)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r; pixels[i + 1] = g; pixels[i + 2] = b; pixels[i + 3] = 255;
        }
        return new Bitmap(new Size32(width, height), format, BitmapAlpha.Opaque, pixels);
    }

    private static Bitmap CreateGray8(int width, int height, byte v)
    {
        var pixels = new byte[width * height];
        pixels.AsSpan().Fill(v);
        return new Bitmap(new Size32(width, height), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, pixels);
    }

    [TestMethod]
    [DataRow(100, 100, 200, 200)] // map larger than base (2x)
    [DataRow(100, 100, 150, 150)] // map larger than base (1.5x)
    [DataRow(512, 512, 1025, 512)] // odd map larger than base
    [DataRow(2049, 1024, 1536, 768)] // odd base where small-copy start differs between CPU and Vulkan
    [DataRow(29, 16, 21, 8)] // exact 1.5 ratio at level 1
    [DataRow(28, 16, 21, 8)] // exact 1.5 ratio boundary
    [DataRow(100, 100, 100, 100)] // same size
    [DataRow(4080, 3072, 2040, 1536)] // 1/2 map
    [DataRow(4080, 3072, 1020, 768)] // 1/4 map
    [DataRow(120, 90, 40, 30)] // 1/3 map
    [DataRow(99, 77, 33, 25)] // 1/3 odd map
    [DataRow(13, 7, 5, 3)] // small odd base and odd map
    [DataRow(13, 7, 29, 17)] // odd map larger than odd base
    [DataRow(100, 10, 50, 50)] // asymmetric aspect ratio
    public void GainMapMapping_SelectsMinimalLevelWithin1_5RatioAndMatchesWindow(int baseW, int baseH, int mapW, int mapH)
    {
        var baseSize = new Size32(baseW, baseH);
        var mapSize = new Size32(mapW, mapH);
        var maxMapLevel = GainMapMapping.GetMaxPartialLevel(mapSize);
        var k = GainMapMapping.GetLevelOffset(baseSize, mapSize);

        // At level 0, whole and window mappings must always agree completely (even for odd larger maps like 1025x512).
        var whole0 = GainMapMapping.ForWholeLevel(baseSize, mapSize, 0, baseSize, k);
        var win0 = GainMapMapping.ForWindow(baseSize, mapSize, 0, Point32.Zero, k);
        Assert.AreEqual(whole0.MapLevel, win0.MapLevel);
        Assert.AreEqual(whole0.MapLevelSize, win0.MapLevelSize);
        Assert.AreEqual(whole0.ScaleX, win0.ScaleX);
        Assert.AreEqual(whole0.ScaleY, win0.ScaleY);

        var (bw, bh) = (baseW, baseH);
        var baseLevel = 0;
        var smallLevel = 1;
        var smallCopySize = ImageReducer.GetPixels(new(Point32.Zero, baseSize), smallLevel).Size;
        while (true)
        {
            var levelSize = new Size32(bw, bh);
            var m = GainMapMapping.ForWholeLevel(baseSize, mapSize, baseLevel, levelSize, k);
            var w = GainMapMapping.ForWindow(baseSize, mapSize, baseLevel, Point32.Zero, k);
            var expectedLevel = Math.Clamp(baseLevel + k, 0, maxMapLevel);
            Assert.AreEqual(expectedLevel, m.MapLevel, $"Whole map level mismatch at L{baseLevel}");
            Assert.AreEqual(expectedLevel, w.MapLevel, $"Window map level mismatch at L{baseLevel}");
            if (baseLevel >= smallLevel)
            {
                var mipIndex = baseLevel - smallLevel;
                var mipSize = new Size32(Math.Max(1, smallCopySize.Width >> mipIndex), Math.Max(1, smallCopySize.Height >> mipIndex));
                var sc = GainMapMapping.ForSmallCopy(baseSize, mapSize, smallLevel, mipIndex, smallCopySize, mipSize, k);
                Assert.AreEqual(expectedLevel, sc.MapLevel, $"Small-copy map level mismatch at L{baseLevel}");
            }

            // Exact nominal ratio check: 2^baseLevel * mapSize / (baseSize * 2^L) <= 1.5, and L is minimal.
            var mapW2 = (Int128)mapW << (baseLevel + 1);
            var mapH2 = (Int128)mapH << (baseLevel + 1);
            var baseW3 = (Int128)baseW * 3;
            var baseH3 = (Int128)baseH * 3;
            if (m.MapLevel < maxMapLevel)
            {
                Assert.IsTrue(mapW2 <= (baseW3 << m.MapLevel), $"rx/2^L > 1.5 at L{baseLevel}");
                Assert.IsTrue(mapH2 <= (baseH3 << m.MapLevel), $"ry/2^L > 1.5 at L{baseLevel}");
            }
            if (m.MapLevel > 0)
            {
                var prev = m.MapLevel - 1;
                Assert.IsTrue(mapW2 > (baseW3 << prev) || mapH2 > (baseH3 << prev), $"Over-shrank map at L{baseLevel}");
            }

            var bounds = m.GetMapBounds(levelSize);
            Assert.IsFalse(bounds.IsEmpty);
            Assert.IsTrue(new Rect32(Point32.Zero, m.MapLevelSize).Contains(bounds));

            if (bw == 1 && bh == 1)
            {
                break;
            }
            bw = Math.Max(1, bw / 2);
            bh = Math.Max(1, bh / 2);
            baseLevel++;
        }
    }

    [TestMethod]
    public void GainMapMapping_Exact1_5Ratio_29x16With21x8_SelectsLevel0AtBaseLevel1()
    {
        var k29 = GainMapMapping.GetLevelOffset(new(29, 16), new(21, 8));
        var k28 = GainMapMapping.GetLevelOffset(new(28, 16), new(21, 8));
        Assert.AreEqual(-1, k29);
        Assert.AreEqual(0, GainMapMapping.ForWholeLevel(new(29, 16), new(21, 8), 1, new(14, 8), k29).MapLevel);
        Assert.AreEqual(0, GainMapMapping.ForWindow(new(29, 16), new(21, 8), 1, Point32.Zero, k29).MapLevel);
        Assert.AreEqual(0, GainMapMapping.ForWholeLevel(new(28, 16), new(21, 8), 1, new(14, 8), k28).MapLevel);
    }

    [TestMethod]
    public void GainMapFormula_KeepsBothEndsOfAWideRange()
    {
        // Subtracting the ends first loses two stops, even in double precision.
        var channel = new GainMapChannel { MinStops = -1e300, MaxStops = 2, Gamma = 2 };
        Assert.AreEqual(4.0, GainMapFormula.ApplyChannel(1, 1, channel, 1));
        channel = channel with { MinStops = 2, MaxStops = 1e300 };
        Assert.AreEqual(4.0, GainMapFormula.ApplyChannel(1, 0, channel, 1));
    }

    [TestMethod]
    [DataRow(-1_000_000_000.0)]
    [DataRow(-1e300)]
    public void GainMapKernels_ExtremeNegativeMinWithPositiveMax_PreservesMaxGain(double minGain)
    {
        var baseBmp = new Bitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var mapBmp = new Bitmap(new(2, 2), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 4).ToArray());
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = minGain, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = minGain, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = minGain, MaxStops = 2, Gamma = 1, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var dst = new byte[2 * 2 * 8];
        var mapping = GainMapMapping.ForWholeLevel(baseBmp.Size, mapBmp.Size, 0, baseBmp.Size, gm.MapLevelOffset);
        new GainMapRows().Apply(baseBmp.Levels.GetLevel(0), gm.RawGainMapLevels.GetLevel(0), mapping, gm.Metadata, baseBmp.Format, 1.0, dst);
        var outBmp = new Bitmap(new(2, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, dst);
        var px = OutputColorReference.ReadRaw(outBmp, 0, 0);
        Assert.AreEqual(4.0, px.R, 0.01);
        Assert.AreEqual(4.0, px.G, 0.01);
        Assert.AreEqual(4.0, px.B, 0.01);
    }

    [TestMethod]
    public void GainMapKernels_TinyValidGamma_PreservesMaxGainEndpoint()
    {
        var baseBmp = new Bitmap(new(4, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, Enumerable.Repeat((byte)255, 16).ToArray());
        var mapBmp = new Bitmap(new(4, 1), BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque, [255, 254, 0, 255]);
        var gm = new GainMapImage(baseBmp, mapBmp, new()
        {
            Red = new() { MinStops = 0, MaxStops = 2, Gamma = 1e-40, BaseOffset = 0, AlternateOffset = 0 },
            Green = new() { MinStops = 0, MaxStops = 2, Gamma = 1e-40, BaseOffset = 0, AlternateOffset = 0 },
            Blue = new() { MinStops = 0, MaxStops = 2, Gamma = 1e-40, BaseOffset = 0, AlternateOffset = 0 },
            BaseHeadroom = 1,
            AlternateHeadroom = 4,
        });
        var dstSimd = new byte[4 * 8];
        var dstScalar = new byte[4 * 8];
        var mapping = GainMapMapping.ForWholeLevel(baseBmp.Size, mapBmp.Size, 0, baseBmp.Size, gm.MapLevelOffset);
        new GainMapRows().Apply(baseBmp.Levels.GetLevel(0), gm.RawGainMapLevels.GetLevel(0), mapping, gm.Metadata, baseBmp.Format, 1.0, dstSimd);
        GainMapReference.ApplyLevelScalar(baseBmp.Levels.GetLevel(0), gm.RawGainMapLevels.GetLevel(0), mapping, gm.Metadata, baseBmp.Format, 1.0, dstScalar);

        var simdBmp = new Bitmap(new(4, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, dstSimd);
        var scalarBmp = new Bitmap(new(4, 1), BitmapFormat.RgbaF16Linear, BitmapAlpha.Opaque, dstScalar);
        Assert.AreEqual(4.0, OutputColorReference.ReadRaw(simdBmp, 0, 0).R, 0.01, "SIMD map=255 at tiny gamma must yield 4.0");
        Assert.AreEqual(1.0, OutputColorReference.ReadRaw(simdBmp, 1, 0).R, 0.01, "SIMD map=254 at tiny gamma must yield 1.0");
        Assert.AreEqual(1.0, OutputColorReference.ReadRaw(simdBmp, 2, 0).R, 0.01, "SIMD map=0 at tiny gamma must yield 1.0");
        Assert.AreEqual(4.0, OutputColorReference.ReadRaw(simdBmp, 3, 0).R, 0.01, "SIMD second map=255 must yield 4.0");
        Assert.AreEqual(4.0, OutputColorReference.ReadRaw(scalarBmp, 0, 0).R, 0.01, "Scalar map=255 at tiny gamma must yield 4.0");
    }

    [TestMethod]
    public void TryDecode_ReturnsFalseForFileErrorsAndThrowsForCallerErrors()
    {
        var baseJpeg = EncodeSolidJpeg(16, 12, 120, 160, 200);
        var mapJpeg = EncodeGrayGradientJpeg(8, 6);
        var iso = BuildIsoMetadataPayload(false, true, (0, 1), (2, 1), [(0, 1, 2, 1, 1, 1, 0, 1, 0, 1)]);
        var valid = BuildGainMapJpeg(baseJpeg, mapJpeg, primaryIsoVersion: true, secondaryIsoPayload: iso, useMpf: true);

        Assert.IsTrue(GainMapImage.TryDecode(valid, BitmapDecodeOptions.Default, out var image, out var error));
        Assert.IsNotNull(image);
        Assert.IsNull(error);
        Assert.AreEqual(new Size32(16, 12), image.Size);

        Assert.IsFalse(GainMapImage.TryDecode(baseJpeg, BitmapDecodeOptions.Default, out image, out error));
        Assert.IsNull(image);
        Assert.AreEqual(BitmapDecodeError.Unsupported, error);

        Assert.IsFalse(GainMapImage.TryDecode([1, 2, 3, 4], BitmapDecodeOptions.Default, out image, out error));
        Assert.IsNull(image);
        Assert.AreEqual(BitmapDecodeError.UnknownFormat, error);

        Assert.IsFalse(GainMapImage.TryDecode(valid, new BitmapDecodeOptions { MaxWidth = 8 }, out image, out error));
        Assert.IsNull(image);
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, error);

        Assert.ThrowsExactly<ArgumentNullException>(() => GainMapImage.TryDecode(valid, null!, out _, out _));
        Assert.ThrowsExactly<OperationCanceledException>(() => GainMapImage.TryDecode(valid, BitmapDecodeOptions.Default, out _, out _, new CancellationToken(canceled: true)));
    }

    private sealed class ChunkedStream(byte[] data, int chunkSize) : Stream
    {
        private int _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = Math.Min(Math.Min(count, chunkSize), data.Length - _pos);
            if (n <= 0) return 0;
            Array.Copy(data, _pos, buffer, offset, n);
            _pos += n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
