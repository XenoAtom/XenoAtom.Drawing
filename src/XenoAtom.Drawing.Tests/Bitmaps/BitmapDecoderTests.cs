// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace XenoAtom.Drawing.Tests.Bitmaps;

/// <summary>The rules that all decoders share, and the decoder for codecs that only know whole files.</summary>
[TestClass]
public sealed class BitmapDecoderTests
{
    // Two rows of three pixels, red, green, blue and alpha
    private static readonly byte[] s_pixels = [10, 20, 30, 255, 40, 50, 60, 255, 70, 80, 90, 0, 1, 2, 3, 255, 4, 5, 6, 128, 7, 8, 9, 255];
    private static readonly byte[] s_file = [.. "TEST"u8, 3, 2, .. s_pixels];

    [TestMethod]
    public void ACodecWithoutADecoder_WaitsForTheWholeFile()
    {
        using var decoder = Create(new() { Format = BitmapFormat.Bgra8Srgb });
        Assert.IsNull(decoder.Info);
        Assert.AreEqual(default, decoder.DecodedSize);
        Assert.AreEqual(0, decoder.FrameCount);
        Assert.IsNull(decoder.LoopCount);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => decoder.GetFrame(0));
        Assert.ThrowsExactly<InvalidOperationException>(() => decoder.CreateTarget());

        Assert.AreEqual(BitmapDecodeStatus.NeedsHeader, decoder.Update(s_file.AsSpan(0, 5), isFinalBlock: false));
        Assert.IsNull(decoder.Info);
        Assert.AreEqual(BitmapDecodeStatus.NeedsData, decoder.Update(s_file.AsSpan(5, 2), isFinalBlock: false));
        Assert.AreEqual(new Size32(3, 2), decoder.Info!.Size);
        Assert.AreEqual(new Size32(3, 2), decoder.DecodedSize);
        Assert.AreEqual(1, decoder.FrameCount);
        Assert.AreEqual(default, decoder.GetFrame(0));

        var target = decoder.CreateTarget();
        Assert.AreEqual("WritableBitmap 3 × 2, Bgra8Srgb, Straight", target.ToString());
        var revision = target.Revision;
        Assert.AreEqual(default, decoder.Decode(0, target));
        Assert.AreEqual(revision, target.Revision);

        // The decoder does not need the memory of the caller any more
        var rest = s_file[7..];
        Assert.AreEqual(BitmapDecodeStatus.NeedsData, decoder.Update(rest, isFinalBlock: false));
        rest.AsSpan().Fill(99);
        Assert.AreEqual(BitmapDecodeStatus.Complete, decoder.Update([], isFinalBlock: true));
        Assert.AreEqual(new BitmapFrameInfo { IsComplete = true }, decoder.GetFrame(0));
        var area = new Rect32(0, 0, 3, 2);
        Assert.AreEqual(new() { Available = area, Changed = area, IsFinal = true }, decoder.Decode(0, target));
        TestImages.AssertEqual(new Bitmap(new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, s_pixels).ConvertTo(BitmapFormat.Bgra8Srgb), target.ToBitmap());
    }

    [TestMethod]
    public void TheTarget_ChoosesFormatAndAlpha()
    {
        // The options ask for less than all pixels, which this codec cannot do
        using var decoder = Create(new() { MinSize = new(1, 1) });
        decoder.Update(s_file, isFinalBlock: true);
        var expected = new Bitmap(new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight, s_pixels);
        foreach (var (format, alpha) in new[]
        {
            (BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), (BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear), (BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight),
            (BitmapFormat.Gray8Srgb, BitmapAlpha.Opaque), (BitmapFormat.Rgb10Srgb, BitmapAlpha.Opaque), (BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedEncoded),
        })
        {
            var target = new WritableBitmap(new(3, 2), format, alpha);
            decoder.Decode(0, target);
            TestImages.AssertEqual(expected.ConvertTo(format, alpha), target.ToBitmap());
        }
    }

    [TestMethod]
    public void TheCodec_GetsAllOptions()
    {
        // Each option has a value that is not the default. A new option cannot be forgotten.
        var options = new BitmapDecodeOptions();
        var properties = typeof(BitmapDecodeOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        foreach (var property in properties)
        {
            var standard = property.GetValue(options);
            object value = standard switch
            {
                bool isSet => !isSet,
                int number => number - 1,
                long number => number - 1,
                Size32 size => new Size32(size.Width + 1, size.Height + 2),
                BitmapFormat => BitmapFormat.Bgra8Srgb,
                _ => throw new AssertFailedException($"The test needs another value for {property.Name}."),
            };
            Assert.AreNotEqual(standard, value, property.Name);
            property.SetValue(options, value);
        }

        var codec = new TestCodec();
        using var decoder = ((IBitmapCodec)codec).CreateDecoder(options);
        decoder.Update(s_file, isFinalBlock: true);
        decoder.Decode(0, new WritableBitmap(new(3, 2), BitmapFormat.RgbaF16Linear, BitmapAlpha.Straight));
        Assert.IsNotNull(codec.Options);
        foreach (var property in properties)
        {
            // The target chooses the format, and it has all pixels
            var expected = property.Name switch
            {
                nameof(BitmapDecodeOptions.Format) => BitmapFormat.RgbaF16Linear,
                nameof(BitmapDecodeOptions.MinSize) => default(Size32),
                _ => property.GetValue(options),
            };
            Assert.AreEqual(expected, property.GetValue(codec.Options), property.Name);
        }
    }

    [TestMethod]
    public void WrongTargets_AreRefused()
    {
        using var decoder = Create(BitmapDecodeOptions.Default);
        decoder.Update(s_file, isFinalBlock: true);
        Assert.ThrowsExactly<ArgumentNullException>(() => decoder.Decode(0, null!));
        Assert.ThrowsExactly<ArgumentException>(() => decoder.Decode(0, new WritableBitmap(new(2, 3), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)));
        Assert.ThrowsExactly<ArgumentException>(() => decoder.Decode(0, new WritableBitmap(new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => decoder.Decode(1, decoder.CreateTarget()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => decoder.Decode(-1, decoder.CreateTarget()));
        Assert.ThrowsExactly<OperationCanceledException>(() => decoder.Decode(0, decoder.CreateTarget(), new CancellationToken(canceled: true)));
    }

    [TestMethod]
    public void WrongUpdates_AreRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Create(null!));
        var decoder = Create(BitmapDecodeOptions.Default);
        decoder.Update(s_file, isFinalBlock: true);
        Assert.ThrowsExactly<InvalidOperationException>(() => decoder.Update([], isFinalBlock: true));
        decoder.Dispose();
        decoder.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => decoder.Update(s_file, isFinalBlock: true));
        Assert.ThrowsExactly<ObjectDisposedException>(() => decoder.Decode(0, new WritableBitmap(new(3, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight)));
    }

    [TestMethod]
    public void AFailure_IsThrownAgain()
    {
        using var small = Create(new() { MaxWidth = 2 });
        using var cut = Create(BitmapDecodeOptions.Default);
        using var large = Create(new() { MaxBytes = 200 });
        large.Update(s_file, isFinalBlock: false);
        foreach (var isFirst in (bool[])[true, false])
        {
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => small.Update(s_file, isFinalBlock: false)).Error);
            Assert.AreEqual(BitmapDecodeError.Damaged, Assert.ThrowsExactly<BitmapDecodeException>(() => cut.Update(isFirst ? s_file.AsSpan(0, 5) : [], isFinalBlock: true)).Error);
            Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => large.Update(new byte[171], isFinalBlock: false)).Error);
            Assert.IsNull(small.Info);
            Assert.IsNull(cut.Info);
        }
    }

    [TestMethod]
    public void CreateTarget_CopiesPeakLuminanceForLinearTargets()
    {
        var plain = new Bitmap(new(2, 2), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, new byte[2 * 2 * 4]).Encode(PngEncodeOptions.Default);
        // cLLI with MaxCLL = 4000 cd/m² (40_000_000 = 0x02625A00 in 0.0001 cd/m² units).
        var hdrPng = Codecs.PngTests.InsertChunk(plain, "cLLI"u8, [0x02, 0x62, 0x5A, 0x00, 0x00, 0x00, 0x00, 0x00]);

        using var linearDecoder = BitmapCodecs.Png.CreateDecoder(new BitmapDecodeOptions { Format = BitmapFormat.RgbaF16Linear });
        linearDecoder.Update(hdrPng, isFinalBlock: true);
        var linearTarget = linearDecoder.CreateTarget();
        Assert.AreEqual(4_000, linearTarget.PeakLuminance);

        using var srgbDecoder = BitmapCodecs.Png.CreateDecoder(new BitmapDecodeOptions { Format = BitmapFormat.Rgba8Srgb });
        srgbDecoder.Update(hdrPng, isFinalBlock: true);
        var srgbTarget = srgbDecoder.CreateTarget();
        Assert.IsNull(srgbTarget.PeakLuminance);
    }

    private static BitmapDecoder Create(BitmapDecodeOptions options) => ((IBitmapCodec)new TestCodec()).CreateDecoder(options);

    /// <summary>A format with a width, a height, and pixels with an alpha.</summary>
    private sealed class TestCodec : IBitmapCodec
    {
        public string Name => "Test";

        /// <summary>Gets the options of the last call.</summary>
        public BitmapDecodeOptions? Options { get; private set; }

        public IReadOnlyList<string> FileExtensions => [".test"];

        public bool CanDecode(ReadOnlySpan<byte> header) => header.StartsWith("TEST"u8);

        public bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
        {
            info = data.Length < 6 ? null : new() { Codec = this, StoredSize = new(data[4], data[5]), HasAlpha = true };
            return info is not null;
        }

        public Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
        {
            Assert.AreEqual(default, options.MinSize);
            Options = options;
            Assert.IsTrue(TryReadInfo(data, out var info));
            return options.CreateBitmap(info, info.StoredSize, data[6..], data[4] * 4);
        }
    }
}
