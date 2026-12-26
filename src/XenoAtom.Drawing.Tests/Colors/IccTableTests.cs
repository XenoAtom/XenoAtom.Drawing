using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Tests.Codecs;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>ICC profiles that describe their colors with tables, beside the same steps in <see cref="double"/> for one color at a time.</summary>
[TestClass]
public sealed class IccTableTests
{
    // An sRGB profile in tables of version 4: the curve, and the matrix to XYZ, whose numbers are stored as a part of 1.99997
    private static readonly byte[] s_decodeSrgb = IccBuilder.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045);
    private static readonly double[] s_srgbMatrix =
    [
        .. Enumerable.Range(0, 9).Select(i => IccBuilder.SrgbColors[i % 3][i / 3] * 32768 / 65535),
        0, 0, 0,
    ];

    [TestMethod]
    [DataRow(3, new[] { 2, 4, 6, 16, 18, 52 })]
    [DataRow(4, new[] { 2, 4, 6, 16 })]
    public void Points_HaveTheirExactColor(int channelCount, int[] pointCounts)
    {
        var random = new Random(channelCount);
        foreach (var pointCount in pointCounts)
        {
            foreach (var (isLab, bits, isVersion4) in new[] { (true, 8, false), (true, 16, false), (false, 16, false), (true, 16, true), (false, 8, true) })
            {
                var table = RandomTable.Create(random, channelCount, isLab, bits, isVersion4, pointCount, isSmooth: false);

                // The curves of the channels change nothing here, so each point has a value with 8 bits.
                table.Inputs = null;
                var profile = table.ToProfile();
                Assert.IsTrue(profile.IsSupported);
                var samples = new byte[2000 * channelCount];
                for (var i = 0; i < samples.Length; i++)
                {
                    samples[i] = (byte)(random.Next(pointCount) * 255 / (pointCount - 1));
                }

                var (largest, largestDark, _) = Compare(table, profile, samples);
                Assert.IsLessThanOrEqualTo(1e-4, Math.Max(largest, largestDark), $"{pointCount} points, Lab: {isLab}, {bits} bits, version 4: {isVersion4}");
            }
        }
    }

    [TestMethod]
    public void MatrixFromD50_IsTheOneOfOthers()
    {
        // The numbers that Bruce Lindbloom publishes. His white has other digits, 0.96422, 1, 0.82521 for 0.9642, 1, 0.8249.
        double[] expected = [3.1338561, -1.6168667, -0.4906146, -0.9787684, 1.9161415, 0.0334540, 0.0719453, -0.2289914, 1.4052427];
        for (var i = 0; i < 9; i++)
        {
            var column = ColorSpaceMatrix.XyzD50ToSrgb * new ColorVector(i % 3 == 0 ? 1 : 0, i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0);
            Assert.AreEqual(expected[i], (i / 3) switch { 0 => column.X, 1 => column.Y, _ => column.Z }, 1e-3);
        }
    }

    [TestMethod]
    public void ColorsBetweenThePoints()
    {
        // Straight lines in the numbers of sRGB are close to those in the space of the profile. They are not where a component goes from outside of sRGB
        // through 0, because its curve is the steepest there.
        var random = new Random(5);
        foreach (var (channelCount, pointCount) in new[] { (3, 9), (3, 17), (3, 33), (3, 100), (4, 9), (4, 12), (4, 17), (4, 27) })
        {
            foreach (var (isLab, bits, isVersion4) in new[] { (true, 16, false), (false, 16, true), (true, 16, true) })
            {
                var table = RandomTable.Create(random, channelCount, isLab, bits, isVersion4, pointCount, isSmooth: true);
                var samples = new byte[2000 * channelCount];
                random.NextBytes(samples);
                var (largest, largestDark, mean) = Compare(table, table.ToProfile(), samples);

                // In steps of 8 bits. The grid for four channels has fewer points.
                var limits = channelCount == 3 ? (Largest: 0.5, LargestDark: 6.0, Mean: 0.1) : (Largest: 8.0, LargestDark: 16.0, Mean: 0.6);
                var message = $"{channelCount} channels, {pointCount} points, Lab: {isLab}, version 4: {isVersion4}";
                Assert.IsLessThanOrEqualTo(limits.Largest / 255, largest, message);
                Assert.IsLessThanOrEqualTo(limits.LargestDark / 255, largestDark, message);
                Assert.IsLessThanOrEqualTo(limits.Mean / 255, mean, message);
            }
        }
    }

    [TestMethod]
    public void SrgbInTables_ChangesNothing()
    {
        // Curves and a matrix without a grid
        var profile = ColorProfile.FromIcc(CreateSrgb());
        Assert.IsTrue(profile.IsSupported);
        Assert.IsFalse(profile.IsSrgb);
        Assert.IsNotNull(profile.Tables);

        var random = new Random(8);
        var pixels = new byte[64 * 64 * 4];
        random.NextBytes(pixels);
        var plain = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(64, 64) };
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(64, 64), Profile = profile };
        var pixels16 = pixels.Select(value => (ushort)(value * 257)).ToArray();
        foreach (var format in Enum.GetValues<BitmapFormat>())
        {
            // Formats without an alpha lose it.
            var options = new BitmapDecodeOptions { Format = format };
            var expected = options.CreateBitmap(plain, plain.StoredSize, pixels, 256);
            foreach (var result in new[] { options.CreateBitmap(info, info.StoredSize, pixels, 256), options.CreateBitmap(info, info.StoredSize, pixels16, 256) })
            {
                Assert.AreEqual((expected.Format, expected.Alpha), (result.Format, result.Alpha));
                for (var y = 0; y < 64; y++)
                {
                    for (var x = 0; x < 64; x++)
                    {
                        var (first, second) = (ColorReference.Read(expected, x, y), ColorReference.Read(result, x, y));
                        Assert.AreEqual(first[3], second[3]);
                        if (format == BitmapFormat.Rgba8DisplayP3)
                        {
                            // A step of these numbers can be a larger one of sRGB.
                            ((first[0], first[1], first[2]), (second[0], second[1], second[2])) = (ColorReference.ToDisplayP3(first[0], first[1], first[2]), ColorReference.ToDisplayP3(second[0], second[1], second[2]));
                        }
                        for (var i = 0; i < 3; i++)
                        {
                            Assert.AreEqual(ColorReference.Encode(first[i]), ColorReference.Encode(second[i]), 1.01 / 255, $"{format}, {x}, {y}");
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void GrayImage_StaysGray()
    {
        // This profile gives gray a strong color. The image has none, so only its brightness counts.
        var table = RandomTable.Create(new Random(3), 3, isLab: true, 16, isVersion4: false, 9, isSmooth: true);
        var profile = table.ToProfile();
        var colors = new Color[256];
        new SampleConverter(RowLayout.Gray8, profile).Convert(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), colors);
        var colors16 = new Color[256];
        new SampleConverter(RowLayout.GrayAlpha16, profile).Convert(MemoryMarshal.AsBytes(Enumerable.Range(0, 512).Select(i => (ushort)(i / 2 * 257)).ToArray().AsSpan()), colors16);
        for (var i = 0; i < 256; i++)
        {
            var (red, green, blue) = table.GetColor([i / 255.0, i / 255.0, i / 255.0]);
            var expected = ColorReference.GetLuminance(red, green, blue);
            var color = colors[i].ToLinear();
            Assert.AreEqual((color.X, color.X, 1f), (color.Y, color.Z, color.W));
            Assert.AreEqual(expected, color.X, 0.01);
            var color16 = colors16[i].ToLinear();
            Assert.AreEqual(expected, color16.X, 0.01);
            Assert.AreEqual(i / 255.0, color16.W, 1e-6);
        }
    }

    [TestMethod]
    [DataRow("cmyk.jpg")]
    [DataRow("ycck.jpg")]
    public void JpegWithInks(string name)
    {
        // Without a profile, the light of black multiplies the one of the other inks. This profile says exactly that.
        var file = TestFiles.Read("Jpeg", name);
        var profile = CreateSimpleInks();
        var withProfile = ColorProfileTests.InsertParts(file, (1, 1, profile));
        Assert.AreEqual(("Inks", true), (BitmapInfo.Read(withProfile).Profile.Name, BitmapInfo.Read(withProfile).Profile.IsSupported));
        foreach (var options in new[] { new BitmapDecodeOptions(), new BitmapDecodeOptions { Format = BitmapFormat.Bgra8Srgb }, new BitmapDecodeOptions { MinSize = new(30, 20) } })
        {
            var (expected, result) = (Bitmap.Decode(file, options), Bitmap.Decode(withProfile, options));
            Assert.AreEqual((expected.Size, expected.Format, BitmapAlpha.Opaque), (result.Size, result.Format, result.Alpha));
            for (var i = 0; i < expected.Pixels.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expected.Pixels[i] - result.Pixels[i]), $"byte {i}");
            }
        }

        // A damaged profile is refused, or as if it were not there. One for inks says nothing about other images.
        var damaged = ColorProfileTests.InsertParts(file, (1, 1, profile[..^400]));
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(damaged)).Error);
        TestImages.AssertEqual(Bitmap.Decode(file), Bitmap.Decode(damaged, new BitmapDecodeOptions { IgnoreUnsupportedProfile = true }));
        foreach (var other in new[] { "420.jpg", "gray.jpg" })
        {
            Assert.AreEqual("Inks, only for four inks", BitmapInfo.Read(ColorProfileTests.InsertParts(TestFiles.Read("Jpeg", other), (1, 1, profile))).Profile.Name);
        }
    }

    [TestMethod]
    public void WhichPartOfAProfileCounts()
    {
        var random = new Random(6);
        var first = RandomTable.Create(random, 3, isLab: false, 16, isVersion4: true, 4, isSmooth: true).ToBytes();
        var second = RandomTable.Create(random, 3, isLab: false, 16, isVersion4: false, 4, isSmooth: true).ToBytes();
        var linear = IccBuilder.Curve();
        (string, byte[])[] matrix =
        [
            ("rXYZ", IccBuilder.Color(IccBuilder.AdobeColors[0])), ("gXYZ", IccBuilder.Color(IccBuilder.AdobeColors[1])), ("bXYZ", IccBuilder.Color(IccBuilder.AdobeColors[2])),
            ("rTRC", linear), ("gTRC", linear), ("bTRC", linear),
        ];
        Assert.AreSame(Read(("A2B0", first)).Tables, Read([("A2B1", second), ("A2B0", first), .. matrix]).Tables);
        Assert.AreSame(Read(("A2B0", second)).Tables, Read([("A2B1", second), .. matrix]).Tables);
        Assert.AreSame(Read(("A2B0", second)).Tables, Read([("A2B0", first[..^10]), ("A2B1", second), .. matrix]).Tables);

        // The matrix is there for programs that cannot read the tables.
        var onlyMatrix = Read([("A2B0", first[..^10]), .. matrix]);
        Assert.IsTrue(onlyMatrix.IsSupported);
        Assert.IsNull(onlyMatrix.Tables);
        Assert.IsFalse(Read(("A2B0", first[..^10])).IsSupported);

        // The matrix and the points only exist together with the curves before them.
        Assert.IsTrue(Read(("A2B0", Remove(16, 20))).IsSupported);
        foreach (var part in new[] { 12, 16, 20, 24, 28 })
        {
            Assert.IsFalse(Read(("A2B0", Remove(part))).IsSupported, $"{part}");
        }
        byte[] Remove(params int[] parts)
        {
            var result = first.ToArray();
            foreach (var part in parts)
            {
                Assert.AreNotEqual(0, BinaryPrimitives.ReadInt32BigEndian(result.AsSpan(part)));
                result.AsSpan(part, 4).Clear();
            }
            return result;
        }

        // The tables of these kinds do not go to colors.
        foreach (var kind in new[] { "link", "abst", "nmcl" })
        {
            var profile = IccBuilder.Create("RGB ", "XYZ ", ("A2B0", first));
            System.Text.Encoding.ASCII.GetBytes(kind).CopyTo(profile, 12);
            Assert.IsFalse(ColorProfile.FromIcc(profile).IsSupported, kind);
        }
        foreach (var colors in new[] { "CMY ", "6CLR", "Lab ", "CMYK" })
        {
            Assert.IsFalse(ColorProfile.FromIcc(IccBuilder.Create(colors, "XYZ ", ("A2B0", first))).IsSupported, colors);
        }
        Assert.IsFalse(ColorProfile.FromIcc(IccBuilder.Create("RGB ", "Luv ", ("A2B0", first))).IsSupported);

        static ColorProfile Read(params (string, byte[])[] tags) => ColorProfile.FromIcc(IccBuilder.Create("RGB ", "XYZ ", tags));
    }

    [TestMethod]
    public void LastProfilesAreKept()
    {
        var random = new Random(7);
        var profiles = Enumerable.Range(0, 5).Select(_ => IccBuilder.Create("CMYK", "Lab ", ("A2B0", RandomTable.Create(random, 4, isLab: true, 8, isVersion4: false, 2, isSmooth: true).ToBytes()))).ToArray();
        var first = ColorProfile.FromIcc(profiles[0]).Tables!;
        Assert.IsNotNull(first);
        foreach (var profile in profiles[1..4])
        {
            _ = ColorProfile.FromIcc(profile);
        }
        Assert.AreSame(first, ColorProfile.FromIcc(profiles[0]).Tables);
        Assert.AreSame(first.Grid, ColorProfile.FromIcc(profiles[0]).Tables!.Grid);

        // Only four of them
        foreach (var profile in profiles[1..])
        {
            _ = ColorProfile.FromIcc(profile);
        }
        Assert.AreNotSame(first, ColorProfile.FromIcc(profiles[0]).Tables);
    }

    [TestMethod]
    public void ANewProfileOfManyThreads_IsKeptOnce()
    {
        var random = new Random(8);
        var others = Enumerable.Range(0, 3).Select(_ => CreateProfile()).ToArray();
        var kept = others.Select(static profile => ColorProfile.FromIcc(profile).Tables).ToArray();
        const int threadCount = 8;
        using var barrier = new Barrier(threadCount);
        for (var round = 0; round < 50; round++)
        {
            // All threads read a profile that nobody has seen before. It takes one place, so the three others stay.
            var profile = CreateProfile();
            var tables = new IccTables?[threadCount];
            var grids = new ColorGrid?[threadCount];
            var threads = Enumerable.Range(0, threadCount).Select(i => new Thread(() =>
            {
                barrier.SignalAndWait();
                tables[i] = ColorProfile.FromIcc(profile).Tables;
                grids[i] = tables[i]?.Grid;
            })).ToArray();
            Array.ForEach(threads, static thread => thread.Start());
            Array.ForEach(threads, static thread => thread.Join());
            Assert.IsNotNull(tables[0]);
            Assert.IsNotNull(grids[0]);
            for (var i = 1; i < threadCount; i++)
            {
                Assert.AreSame(tables[0], tables[i]);
                Assert.AreSame(grids[0], grids[i]);
            }
            for (var i = 0; i < others.Length; i++)
            {
                Assert.AreSame(kept[i], ColorProfile.FromIcc(others[i]).Tables);
            }
        }

        byte[] CreateProfile() => IccBuilder.Create("RGB ", "Lab ", ("A2B0", RandomTable.Create(random, 3, isLab: true, 8, isVersion4: false, 2, isSmooth: true).ToBytes()));
    }

    [TestMethod]
    public void DamagedTables()
    {
        var random = new Random(10);
        var good = new List<(byte[] Profile, RowLayout Layout)> { (CreateSrgb(), RowLayout.Rgb8), (CreateSimpleInks(), RowLayout.Cmyk8) };
        foreach (var (channelCount, bits, isVersion4) in new[] { (3, 8, false), (3, 16, false), (4, 8, false), (3, 8, true), (4, 16, true) })
        {
            good.Add((RandomTable.Create(random, channelCount, isLab: true, bits, isVersion4, 2, isSmooth: false).ToProfileBytes(), channelCount == 3 ? RowLayout.Rgb8 : RowLayout.Cmyk8));
        }

        var (supportedCount, convertedCount) = (0, 0);
        var samples = new byte[12 * 5];
        var colors = new Color[samples.Length / 3];
        foreach (var (profile, layout) in good)
        {
            Assert.IsTrue(ColorProfile.FromIcc(profile).IsSupported);
            for (var length = profile.Length - 1; length >= 0; length -= Math.Max(profile.Length / 300, 1))
            {
                Check(profile[..length], layout);
            }

            // Each byte that decides something, with the numbers at its limits. They are where the profile says that the table is, and in the table all but the
            // values of long curves.
            var entry = profile.AsSpan().IndexOf("A2B0"u8);
            var (start, tagLength) = (ReadNumber(entry + 4), ReadNumber(entry + 8));
            foreach (var i in Enumerable.Range(entry, 12).Concat(Enumerable.Range(start, Math.Min(tagLength, 400))))
            {
                foreach (var value in new[] { 0, 1, 3, 4, 128, 255, profile[i] - 1, profile[i] + 1 })
                {
                    var data = profile.ToArray();
                    data[i] = (byte)value;
                    Check(data, layout);
                }
            }

            // The table ends too early, also where the profile goes on.
            for (var length = 0; length < tagLength; length += length < 100 ? 1 : 37)
            {
                var data = profile.ToArray();
                BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(entry + 8), length);
                Check(data, layout);
            }

            // Several numbers at once
            for (var i = 0; i < 100; i++)
            {
                var data = profile.ToArray();
                for (var j = random.Next(2, 5); j > 0; j--)
                {
                    data[random.Next(random.Next(4) == 0 ? data.Length : Math.Min(data.Length, 300))] = random.Next(4) switch { 0 => 0, 1 => 255, _ => (byte)random.Next(256) };
                }
                Check(data, layout);
            }

            int ReadNumber(int index) => BinaryPrimitives.ReadInt32BigEndian(profile.AsSpan(index));
        }
        Assert.IsGreaterThan(500, supportedCount);
        Assert.IsGreaterThan(50, convertedCount);

        void Check(byte[] data, RowLayout layout)
        {
            var profile = ColorProfile.FromIcc(data);
            if (!profile.IsSupported || profile.Model != layout.Model)
            {
                return;
            }

            // The smallest grid reads all points and curves.
            if (profile.Tables is { } tables)
            {
                foreach (var point in tables.CreateColors(layout.Channels == 3 ? [2, 2, 2] : [2, 2, 2, 2]))
                {
                    Assert.IsTrue(Vector128.LessThanAll(Vector128.Abs(point), Vector128.Create(1e6f)));
                }
            }
            if (supportedCount++ % 50 != 0)
            {
                return; // The first color computes those of a large grid, which takes much longer
            }
            convertedCount++;
            random.NextBytes(samples);
            var pixels = colors.AsSpan(0, samples.Length / layout.Channels);
            new SampleConverter(layout, profile).Convert(samples, pixels);
            foreach (var color in pixels)
            {
                Assert.IsTrue(Vector128.LessThanAll(Vector128.Abs(color.ToLinear().AsVector128()), Vector128.Create(1e6f)));
            }
        }
    }

    // Gets the largest difference between the numbers of sRGB, the largest one of the numbers near 0, and the mean of all.
    private static (double Largest, double LargestDark, double Mean) Compare(RandomTable table, ColorProfile profile, byte[] samples)
    {
        var channelCount = table.ChannelCount;
        var colors = new Color[samples.Length / channelCount];
        var converter = new SampleConverter(channelCount == 3 ? RowLayout.Rgb8 : RowLayout.Cmyk8, profile);
        Assert.IsTrue(converter.GivesEncodedColors);
        converter.Convert(samples, colors);
        double largest = 0, largestDark = 0, sum = 0;
        for (var i = 0; i < colors.Length; i++)
        {
            // 255 is no ink.
            var values = samples.AsSpan(i * channelCount, channelCount).ToArray().Select(value => channelCount == 4 ? 1 - value / 255.0 : value / 255.0).ToArray();
            var (red, green, blue) = table.GetColor(values);
            var color = colors[i].ToLinear();
            Assert.AreEqual(1f, color.W);
            foreach (var (light, actual) in new[] { (red, color.X), (green, color.Y), (blue, color.Z) })
            {
                var expected = ColorReference.Encode(Math.Abs(light));
                var difference = Math.Abs(Math.Sign(light) * expected - actual);
                sum += difference;
                if (expected < 0.2)
                {
                    largestDark = Math.Max(largestDark, difference);
                }
                else
                {
                    largest = Math.Max(largest, difference);
                }
            }
        }
        return (largest, largestDark, sum / (colors.Length * 3));
    }

    private static byte[] CreateSrgb() => IccBuilder.Create("RGB ", "XYZ ",
        ("A2B0", IccBuilder.Stages(3, null, null, 8, null, [s_decodeSrgb, s_decodeSrgb, s_decodeSrgb], s_srgbMatrix, [IccBuilder.Curve(), IccBuilder.Curve(), IccBuilder.Curve()])));

    // Cyan takes away red, magenta green, yellow blue, and black takes away all of them, in the numbers of sRGB.
    private static byte[] CreateSimpleInks()
    {
        var grid = Enumerable.Range(0, 16).SelectMany(corner =>
        {
            var light = (corner & 1) == 0 ? 1.0 : 0.0;
            return new[] { (corner & 8) == 0 ? light : 0, (corner & 4) == 0 ? light : 0, (corner & 2) == 0 ? light : 0 };
        }).ToArray();
        var linear = IccBuilder.Curve();
        return IccBuilder.Create("CMYK", "XYZ ", ("desc", IccBuilder.Text("Inks")),
            ("A2B0", IccBuilder.Stages(4, [linear, linear, linear, linear], [2, 2, 2, 2], 8, grid, [s_decodeSrgb, s_decodeSrgb, s_decodeSrgb], s_srgbMatrix, [linear, linear, linear])));
    }

    /// <summary>The content of a table, which can be written into a profile and evaluated directly.</summary>
    private sealed class RandomTable
    {
        private bool _isLab;
        private int _bits;
        private bool _isVersion4;
        private int _pointCount;
        private double[] _grid = [];
        private double[][]? _middle;
        private double[] _matrix = [];
        private double[][] _outputs = [];

        public int ChannelCount { get; private init; }

        /// <summary>The curves of the channels, or <c>null</c> if they change nothing.</summary>
        public double[][]? Inputs { get; set; }

        public static RandomTable Create(Random random, int channelCount, bool isLab, int bits, bool isVersion4, int pointCount, bool isSmooth)
        {
            // The numbers are rounded as the file has them. The curves of version 4 always have 16 bits.
            var steps = bits == 8 ? 255.0 : 65535.0;
            var curveLength = isVersion4 ? 30 : bits == 8 ? 256 : 200;
            var curveSteps = isVersion4 ? 65535.0 : steps;
            var result = new RandomTable
            {
                ChannelCount = channelCount,
                _isLab = isLab,
                _bits = bits,
                _isVersion4 = isVersion4,
                _pointCount = pointCount,
                Inputs = CreateCurves(channelCount),
                _outputs = CreateCurves(3),
            };
            if (isVersion4)
            {
                result._middle = CreateCurves(3);
                result._matrix = [.. new[] { 0.9, 0.05, 0, -0.05, 1, 0.05, 0.1, 0, 0.8, 0.01, -0.02, 0.05 }.Select(value => Math.Round(value * 65536) / 65536)];
            }

            var count = 1;
            for (var i = 0; i < channelCount; i++)
            {
                count *= pointCount;
            }
            var grid = new double[count * 3];
            var phases = Enumerable.Range(0, 12).Select(_ => random.NextDouble() * 1.5 + 0.3).ToArray();
            for (var i = 0; i < grid.Length; i++)
            {
                double value;
                if (isSmooth)
                {
                    // Brighter with each channel for RGB, and darker with each ink
                    var (point, sum) = (i / 3, 0.0);
                    for (var channel = channelCount - 1; channel >= 0; channel--, point /= pointCount)
                    {
                        sum += (point % pointCount) / (pointCount - 1.0) * phases[channel * 3 + i % 3];
                    }
                    value = isLab && i % 3 != 0 ? 0.5 + 0.12 * Math.Sin(sum * 1.3 + i % 3) : 0.2 + 0.6 * (channelCount == 4 ? Math.Exp(-sum) : sum / 7.2);
                }
                else
                {
                    value = isLab && i % 3 != 0 ? 0.35 + 0.3 * random.NextDouble() : random.NextDouble();
                }
                grid[i] = Math.Round(value * steps) / steps;
            }
            result._grid = grid;
            return result;

            double[][] CreateCurves(int count) => Enumerable.Range(0, count).Select(_ =>
            {
                var bend = 0.8 + random.NextDouble() * 0.5;
                return Enumerable.Range(0, curveLength).Select(i => Math.Round(Math.Pow(i / (curveLength - 1.0), bend) * curveSteps) / curveSteps).ToArray();
            }).ToArray();
        }

        public ColorProfile ToProfile() => ColorProfile.FromIcc(ToProfileBytes());

        public byte[] ToProfileBytes() => IccBuilder.Create(ChannelCount == 3 ? "RGB " : "CMYK", _isLab ? "Lab " : "XYZ ", ("A2B0", ToBytes()));

        public byte[] ToBytes()
        {
            if (_isVersion4)
            {
                var inputs = Inputs is null ? Enumerable.Repeat(IccBuilder.Curve(), ChannelCount).ToArray() : ToCurves(Inputs);
                return IccBuilder.Stages(ChannelCount, inputs, Enumerable.Repeat(_pointCount, ChannelCount).ToArray(), _bits, _grid, ToCurves(_middle!), _matrix, ToCurves(_outputs));
            }
            var identity = Enumerable.Range(0, 256).Select(i => i / 255.0).ToArray();
            return IccBuilder.Table(_bits, Inputs ?? Enumerable.Repeat(identity, ChannelCount).ToArray(), _pointCount, _grid, _outputs);

            static byte[][] ToCurves(double[][] curves) => curves.Select(curve => IccBuilder.Curve(curve.Select(value => (ushort)Math.Round(value * 65535)).ToArray())).ToArray();
        }

        /// <summary>Gets linear light with the primaries of sRGB.</summary>
        public (double Red, double Green, double Blue) GetColor(double[] values)
        {
            var positions = Inputs is null ? values : values.Select((value, i) => Evaluate(Inputs[i], value)).ToArray();
            var color = new double[3];
            for (var corner = 0; corner < 1 << ChannelCount; corner++)
            {
                var (weight, point) = (1.0, 0);
                for (var i = 0; i < ChannelCount; i++)
                {
                    var position = positions[i] * (_pointCount - 1);
                    var first = Math.Min((int)position, _pointCount - 2);
                    var isSecond = corner >> i & 1;
                    weight *= isSecond == 1 ? position - first : first + 1 - position;
                    point = point * _pointCount + first + isSecond;
                }
                for (var i = 0; i < 3; i++)
                {
                    color[i] += weight * _grid[point * 3 + i];
                }
            }
            if (_middle is not null)
            {
                var middle = color.Select((value, i) => Evaluate(_middle[i], value)).ToArray();
                color = Enumerable.Range(0, 3).Select(i => _matrix[i * 3] * middle[0] + _matrix[i * 3 + 1] * middle[1] + _matrix[i * 3 + 2] * middle[2] + _matrix[9 + i]).ToArray();
            }
            color = color.Select((value, i) => Evaluate(_outputs[i], Math.Clamp(value, 0, 1))).ToArray();

            double x, y, z;
            if (_isLab)
            {
                var factor = _isVersion4 || _bits == 8 ? 1 : 65535 / 65280.0;
                var (l, a, b) = (color[0] * factor * 100, color[1] * factor * 255 - 128, color[2] * factor * 255 - 128);
                var f = (l + 16) / 116;
                (x, y, z) = (0.9642 * Cube(f + a / 500), Cube(f), 0.8249 * Cube(f - b / 200));
            }
            else
            {
                (x, y, z) = (color[0] * 65535 / 32768, color[1] * 65535 / 32768, color[2] * 65535 / 32768);
            }

            var light = ColorSpaceMatrix.XyzD50ToSrgb * new ColorVector(x, y, z);
            return (light.X, light.Y, light.Z);

            static double Cube(double value) => value > 6 / 29.0 ? value * value * value : 3 * 36 / 841.0 * (value - 4 / 29.0);
        }

        private static double Evaluate(double[] curve, double value)
        {
            var position = value * (curve.Length - 1);
            var index = Math.Min((int)position, curve.Length - 2);
            return curve[index] + (curve[index + 1] - curve[index]) * (position - index);
        }
    }
}
