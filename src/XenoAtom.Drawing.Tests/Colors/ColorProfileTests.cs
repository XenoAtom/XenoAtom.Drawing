using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Tests.Codecs;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>Profiles on their own, and inside of PNG and JPEG files.</summary>
[TestClass]
public sealed class ColorProfileTests
{
    private static readonly BitmapDecodeOptions s_linear = new() { Format = BitmapFormat.RgbaF16Linear };

    [TestMethod]
    public void Cicp_SameAsTheColorsOfThePrimitives()
    {
        AssertSame(ColorProfile.FromCicp(1, 13), (red, green, blue) => Color.FromEncodedSrgb(red, green, blue), 2e-6);
        AssertSame(ColorProfile.DisplayP3, Color.FromDisplayP3, 2e-6);
        AssertSame(ColorProfile.FromCicp(12, 13), Color.FromDisplayP3, 2e-6);
        AssertSame(ColorProfile.FromCicp(9, 14), Color.FromRec2020, 2e-6);
        AssertSame(ColorProfile.FromCicp(9, 1), Color.FromRec2020, 2e-6);

        Assert.IsTrue(ColorProfile.Srgb.IsSrgb);
        Assert.IsTrue(ColorProfile.FromCicp(1, 13).IsSrgb);
        Assert.IsFalse(ColorProfile.DisplayP3.IsSrgb);
        Assert.IsFalse(ColorProfile.FromCicp(1, 4).IsSrgb);
        Assert.AreEqual("Display P3", ColorProfile.DisplayP3.Name);
        Assert.AreEqual("Rec. 2020, PQ", ColorProfile.FromCicp(9, 16).ToString());
    }

    [TestMethod]
    public void Cicp_CurvesFollowTheirFormulas()
    {
        AssertCurve(4, value => Math.Pow(value, 2.2));
        AssertCurve(5, value => Math.Pow(value, 2.8));
        AssertCurve(6, value => Math.Pow(value, 2.4));
        AssertCurve(8, value => value);
        AssertCurve(13, ColorReference.Decode);

        // Numbers of ITU-R BT.2408 and SMPTE ST 2084: 100 candelas are at 50.8 %, 203 at 58.1 %, 1000 at 75.2 %.
        var pq = ColorProfile.FromCicp(9, 16);
        foreach (var (value, light) in new[] { (0.0, 0.0), (0.5081, 100), (0.5807, 203), (0.7518, 1000), (0.9026, 4000), (1, 10000) })
        {
            Assert.AreEqual(light / 203, pq.GetCurve(0).Evaluate(value), light / 203 * 0.002 + 1e-9);
        }

        // CSS Color HDR: 75 % is white, and the curve of ITU-R BT.2100 goes on to 12 times the light at the half of the signal.
        var hlg = ColorProfile.FromCicp(9, 18);
        Assert.AreEqual("Rec. 2020, HLG", hlg.Name);
        foreach (var (value, light) in new[] { (0.0, 0.0), (0.25, 0.25 * 0.25 / 3 * 3.7743), (0.5, 3.7743 / 12), (0.75, 1), (1, 3.7743) })
        {
            Assert.AreEqual(light, hlg.GetCurve(0).Evaluate(value), 1e-4);
        }

        static void AssertCurve(int transfer, Func<double, double> expected)
        {
            var profile = ColorProfile.FromCicp(1, transfer);
            Assert.IsTrue(profile.IsSupported);
            Assert.IsNull(profile.ToSrgb);
            for (var i = 0; i <= 255; i++)
            {
                Assert.AreEqual(expected(i / 255.0), profile.GetCurve(1).Evaluate(i / 255.0), 1e-12);
            }
        }
    }

    [TestMethod]
    public void CurveTables_FirstUseFromSeveralThreads()
    {
        var curve = ToneCurve.CreateGamma(2.2);
        Parallel.For(0, 8, index =>
        {
            var table = index % 2 == 0 ? curve.Table8 : curve.Table16;
            var max = index % 2 == 0 ? 255 : 65535;
            Assert.AreEqual(max + 1, table.Length);
            for (var i = 0; i <= max; i += max / 255)
            {
                Assert.AreEqual((Half)Math.Pow(i / (double)max, 2.2), (Half)table[i]);
            }
        });
    }

    [TestMethod]
    public void Cicp_OtherNumbersAreNotSupported()
    {
        for (var i = -1; i < 300; i++)
        {
            Assert.AreEqual(i is 1 or 5 or 6 or 7 or 9 or 11 or 12, ColorProfile.FromCicp(i, 13).IsSupported, $"primaries {i}");
            Assert.AreEqual(i is 1 or 4 or 5 or 6 or 8 or 13 or 14 or 15 or 16 or 18, ColorProfile.FromCicp(1, i).IsSupported, $"transfer {i}");
        }
        var profile = ColorProfile.FromCicp(9, 17);
        Assert.AreEqual("H.273 primaries 9, transfer 17", profile.Name);
        Assert.IsFalse(profile.IsSrgb);
    }

    [TestMethod]
    public void Icc_WithPrimaries()
    {
        var gamma22 = IccBuilder.Curve((ushort)Math.Round(2.2 * 256));
        var srgb = IccBuilder.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045);
        AssertSame(ColorProfile.FromIcc(IccBuilder.CreateRgb("P3", IccBuilder.DisplayP3Colors, srgb)), Color.FromDisplayP3, 5e-4);
        Assert.IsTrue(ColorProfile.FromIcc(IccBuilder.CreateRgb("sRGB", IccBuilder.SrgbColors, srgb)).IsSrgb);
        Assert.IsFalse(ColorProfile.FromIcc(IccBuilder.CreateRgb("sRGB, 2.2", IccBuilder.SrgbColors, gamma22)).IsSrgb);

        // Files round the primaries of sRGB. What is further away changes strong colors by some steps.
        AssertCloseToSrgb(0.0001, true);
        AssertCloseToSrgb(0.0005, false);

        // Adobe RGB has the red and the blue of sRGB, but a green outside of it. The numbers are those of the known matrix.
        var adobe = ColorProfile.FromIcc(IccBuilder.CreateRgb("Adobe RGB (1998)", IccBuilder.AdobeColors, gamma22));
        Assert.AreEqual("Adobe RGB (1998)", adobe.Name);
        var matrix = adobe.ToSrgb!.Value;
        AssertColumn(matrix.Column0, 1.3984, 0, 0);
        AssertColumn(matrix.Column1, -0.3984, 1, -0.0429);
        AssertColumn(matrix.Column2, 0, 0, 1.0429);

        void AssertCloseToSrgb(double difference, bool expected)
        {
            double[][] colors = [[IccBuilder.SrgbColors[0][0] + difference, .. IccBuilder.SrgbColors[0][1..]], IccBuilder.SrgbColors[1], IccBuilder.SrgbColors[2]];
            Assert.AreEqual(expected, ColorProfile.FromIcc(IccBuilder.CreateRgb("Close", colors, srgb)).IsSrgb);
        }

        static void AssertColumn(ColorVector column, double x, double y, double z)
        {
            Assert.AreEqual(x, column.X, 6e-4);
            Assert.AreEqual(y, column.Y, 6e-4);
            Assert.AreEqual(z, column.Z, 6e-4);
        }
    }

    [TestMethod]
    public void Icc_Curves()
    {
        AssertCurve(IccBuilder.Curve(), value => value);
        AssertCurve(IccBuilder.Curve(0x0180), value => Math.Pow(value, 1.5));
        AssertCurve(IccBuilder.Curve(0, 65535), value => value);
        AssertCurve(IccBuilder.Curve(0, 13107, 65535), value => value < 0.5 ? value * 0.4 : 0.2 + (value - 0.5) * 1.6);
        AssertCurve(IccBuilder.Curve(65535, 0), value => 1 - value);

        // The five kinds of ICC.1:2022, table 68.
        AssertCurve(IccBuilder.Parametric(0, 1.75), value => Math.Pow(value, 1.75));
        AssertCurve(IccBuilder.Parametric(1, 2, 1.25, -0.25), value => value >= 0.2 ? Math.Pow(1.25 * value - 0.25, 2) : 0);
        AssertCurve(IccBuilder.Parametric(2, 2, 1.25, -0.25, 0.125), value => value >= 0.2 ? Math.Pow(1.25 * value - 0.25, 2) + 0.125 : 0.125);
        AssertCurve(IccBuilder.Parametric(3, 2, 0.75, 0.25, 0.5, 0.25), value => value >= 0.25 ? Math.Pow(0.75 * value + 0.25, 2) : 0.5 * value);
        AssertCurve(IccBuilder.Parametric(4, 2, 0.75, 0.25, 0.5, 0.25, 0.0625, 0.03125), value => value >= 0.25 ? Math.Pow(0.75 * value + 0.25, 2) + 0.0625 : 0.5 * value + 0.03125);

        static void AssertCurve(byte[] curve, Func<double, double> expected)
        {
            foreach (var profile in new[] { ColorProfile.FromIcc(IccBuilder.CreateGray("gray", curve)), ColorProfile.FromIcc(IccBuilder.CreateRgb("color", IccBuilder.SrgbColors, curve)) })
            {
                Assert.IsTrue(profile.IsSupported);
                for (var i = 0; i <= 255; i++)
                {
                    Assert.AreEqual(expected(i / 255.0), profile.GetCurve(2).Evaluate(i / 255.0), 1e-5, $"{i}");
                }
            }
        }
    }

    [TestMethod]
    public void Icc_Names()
    {
        var curve = IccBuilder.Curve();
        Assert.AreEqual("Linear gray", ColorProfile.FromIcc(IccBuilder.CreateGray("Linear gray", curve)).Name);
        Assert.AreEqual("Farbe", GetName(IccBuilder.Texts(("deDE", "Farbe"))));
        Assert.AreEqual("Display 🌈", GetName(IccBuilder.Texts(("enUS", "Display 🌈"))));
        var prefix = new string('a', 99);
        Assert.AreEqual(prefix, GetName(IccBuilder.Texts(("enUS", prefix + "🌈"))));
        Assert.AreEqual("Colour", GetName(IccBuilder.Texts(("deDE", "Farbe"), ("enGB", "Colour"), ("enUS", "Color"))));
        Assert.AreEqual("two lines", GetName(IccBuilder.Text("two\r\n lines \u0007")));
        Assert.AreEqual(100, GetName(IccBuilder.Text(new string('x', 3000))).Length);

        // Without a readable name.
        Assert.AreEqual("ICC profile for GRAY", GetName(IccBuilder.Text("")));
        Assert.AreEqual("ICC profile for GRAY", GetName([.. "desc\0\0\0\0"u8, 0xFF, 0xFF, 0xFF, 0xFF]));
        Assert.AreEqual("ICC profile for GRAY", GetName([.. "mluc\0\0\0\0"u8, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 12, .. "enUS"u8, 0, 0, 1, 0, 0, 0, 0, 0]));

        // No text, but something where the first one would be
        Assert.AreEqual("ICC profile for GRAY", GetName([.. "mluc\0\0\0\0"u8, 0, 0, 0, 0, 0, 0, 0, 12, .. "enUS"u8, 0, 0, 0, 4, 0, 0, 0, 28, 0, (byte)'n', 0, (byte)'o']));

        string GetName(byte[] text) => ColorProfile.FromIcc(IccBuilder.Create("GRAY", "XYZ ", ("desc", text), ("kTRC", curve))).Name;
    }

    [TestMethod]
    public void Icc_ThatCannotBeConverted()
    {
        var curve = IccBuilder.Curve();
        var good = IccBuilder.CreateRgb("Good", IccBuilder.DisplayP3Colors, curve);
        Assert.IsTrue(ColorProfile.FromIcc(good).IsSupported);

        // Ink, tables that go to Lab, a missing color, and curves that do not exist or are shorter than they say.
        AssertUnsupported("Ink", IccBuilder.Create("CMYK", "Lab ", ("desc", IccBuilder.Text("Ink")), ("A2B0", new byte[100])));
        var lab = good.ToArray();
        "Lab "u8.CopyTo(lab.AsSpan(20));
        AssertUnsupported("Good", lab);
        AssertUnsupported("ICC profile for RGB", IccBuilder.Create("RGB ", "XYZ ", ("rXYZ", IccBuilder.Color(1, 1, 1)), ("rTRC", curve), ("gTRC", curve), ("bTRC", curve)));
        AssertUnsupported("a", IccBuilder.CreateGray("a", IccBuilder.Parametric(5, 1, 1, 1, 1, 1, 1, 1)));
        AssertUnsupported("b", IccBuilder.CreateGray("b", IccBuilder.Parametric(4, 1, 1, 1)));
        AssertUnsupported("c", IccBuilder.CreateGray("c", [.. "curv\0\0\0\0"u8, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0]));
        AssertUnsupported("ICC profile that is damaged", []);
        AssertUnsupported("ICC profile that is damaged", new byte[200]);

        // Primaries on one line have no matrix, or a useless one. Whatever it is, the colors are finite.
        foreach (var primary in new[] { 0.0, 0.3, 30000, -30000 })
        {
            var strange = ColorProfile.FromIcc(IccBuilder.CreateRgb("Strange", [[primary, primary, primary], [primary, primary, primary], [primary, primary, primary]], curve));
            Assert.AreEqual(Math.Abs(primary) < 1, strange.IsSupported);
        }

        // Every prefix, and random changes, give a profile that works or none.
        var random = new Random(9);
        for (var i = 0; i < 20_000; i++)
        {
            var data = i < good.Length ? good[..i] : good.ToArray();
            for (var j = i < good.Length ? 0 : random.Next(1, 4); j > 0; j--)
            {
                data[random.Next(data.Length)] = (byte)random.Next(256);
            }
            var profile = ColorProfile.FromIcc(data);
            Assert.IsLessThanOrEqualTo(100, profile.Name.Length);
            if (profile.IsSupported)
            {
                for (var value = 0; value <= 4; value++)
                {
                    Assert.IsTrue(double.IsFinite(profile.GetCurve(0).Evaluate(value / 4.0)));
                }
            }
        }

        static void AssertUnsupported(string name, byte[] data)
        {
            var profile = ColorProfile.FromIcc(data);
            Assert.IsFalse(profile.IsSupported, name);
            Assert.IsFalse(profile.IsSrgb, name);
            Assert.AreEqual(name, profile.Name);
        }
    }

    [TestMethod]
    public void Png_FirstChunkThatCanBeConvertedWins()
    {
        // Each step adds a chunk that wins over all that are there.
        var file = CreatePng(BitmapFormat.Rgba8Srgb);
        AssertProfile("sRGB", file);
        file = PngTests.InsertChunk(file, "cHRM"u8, CreatePrimaries(0.3127, 0.3290, 0.68, 0.32, 0.265, 0.69, 0.15, 0.06));
        AssertProfile("sRGB with other primaries", file);
        AssertSame(BitmapInfo.Read(file).Profile, Color.FromDisplayP3, 2e-6);
        var primaries = file;
        file = PngTests.InsertChunk(file, "gAMA"u8, [0, 0, 0xC3, 0x50]);
        AssertProfile("Gamma 2 with other primaries", file);
        file = PngTests.InsertChunk(file, "sRGB"u8, [0]);
        AssertProfile("sRGB", file);
        file = PngTests.InsertChunk(file, "iCCP"u8, CreateIccChunk(IccBuilder.CreateRgb("Adobe", IccBuilder.AdobeColors, IccBuilder.Curve(0x0233))));
        AssertProfile("Adobe", file);
        var icc = file;
        file = PngTests.InsertChunk(file, "cICP"u8, [9, 16, 0, 1]);
        AssertProfile("Rec. 2020, PQ", file);

        // One that cannot be converted leaves it to the next one.
        AssertProfile("Adobe", PngTests.InsertChunk(icc, "cICP"u8, [9, 17, 0, 1]));
        AssertProfile("Adobe", PngTests.InsertChunk(icc, "cICP"u8, [9, 16, 0, 0]));
        AssertProfile("Adobe", PngTests.InsertChunk(icc, "cICP"u8, [9, 16, 9, 1]));
        AssertProfile("sRGB with other primaries", PngTests.InsertChunk(primaries, "iCCP"u8, CreateIccChunk(IccBuilder.CreateGray("Gray", IccBuilder.Curve()))));
        AssertProfile("sRGB with other primaries", PngTests.InsertChunk(primaries, "iCCP"u8, "damaged\0\0xxxxxxx"u8));

        // A file has one profile. More of them would only cost time.
        AssertProfile("First", PngTests.InsertChunk(icc, "iCCP"u8, CreateIccChunk(IccBuilder.CreateRgb("First", IccBuilder.SrgbColors, IccBuilder.Curve()))));

        // Chunks without sense count as if they were not there.
        AssertProfile("sRGB", PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "gAMA"u8, [0, 0, 0, 0]));
        AssertProfile("sRGB", PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "gAMA"u8, [0, 0]));
        AssertProfile("sRGB", PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "cHRM"u8, new byte[32]));
        AssertProfile("sRGB", PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "cHRM"u8, CreatePrimaries(0.3, 0.3, 0.3, 0.3, 0.3, 0.3, 0.3, 0.3)));

        // Gray needs only the curve.
        AssertProfile("Gray", PngTests.InsertChunk(CreatePng(BitmapFormat.Gray8Srgb), "iCCP"u8, CreateIccChunk(IccBuilder.CreateGray("Gray", IccBuilder.Curve()))));

        static void AssertProfile(string name, byte[] file) => Assert.AreEqual(name, BitmapInfo.Read(file).Profile.Name);
    }

    [TestMethod]
    public void Png_ColorsAreConverted()
    {
        foreach (var format in new[] { BitmapFormat.Rgba8Srgb, BitmapFormat.Rgb10Srgb, BitmapFormat.Gray8Srgb })
        {
            var plain = CreatePng(format);
            var stored = Bitmap.Decode(plain, new BitmapDecodeOptions { Format = format });
            var file = PngTests.InsertChunk(PngTests.InsertChunk(plain, "gAMA"u8, [0, 0, 0xC3, 0x50]), "cHRM"u8, CreatePrimaries(0.3127, 0.3290, 0.68, 0.32, 0.265, 0.69, 0.15, 0.06));

            // From a power of 2 and Display P3. The matrix is the one of CSS Color 4.
            foreach (var target in Enum.GetValues<BitmapFormat>().Where(target => target != BitmapFormat.Rgb10Srgb && target != BitmapFormat.Gray8Srgb || stored.Alpha == BitmapAlpha.Opaque))
            {
                var result = Bitmap.Decode(file, new BitmapDecodeOptions { Format = target });
                Assert.AreEqual((stored.Size, target, stored.Alpha), (result.Size, result.Format, result.Alpha));
                for (var y = 0; y < stored.Height; y++)
                {
                    for (var x = 0; x < stored.Width; x++)
                    {
                        // The numbers as the file has them, from 0 to 1.
                        var color = ColorReference.Read(stored, x, y);
                        var (r, g, b) = (Square(color[0]), Square(color[1]), Square(color[2]));
                        double[] expected = format == BitmapFormat.Gray8Srgb ? [r, g, b, 1] :
                        [
                            1.2249401762805598 * r - 0.2249401762805598 * g,
                            -0.0420569547096881 * r + 1.0420569547096881 * g,
                            -0.0196375545903344 * r - 0.0786360455506319 * g + 1.0982736001409663 * b,
                            color[3],
                        ];
                        ColorReference.AssertNearest(expected, result, x, y, $"{format} to {target}", tolerance: 0.02);
                    }
                }
            }
        }

        // The file has the number with 16 bits at most.
        static double Square(double linear) => Math.Pow(Math.Round(ColorReference.Encode(linear) * 65535) / 65535, 2);
    }

    [TestMethod]
    public void Png_WideColorsAreKeptInLinearLight()
    {
        // Full red of Display P3 is outside of sRGB.
        var file = PngTests.InsertChunk(new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [255, 0, 0, 255]).Encode(new PngEncodeOptions()), "cICP"u8, [12, 13, 0, 1]);
        var color = MemoryMarshal.Cast<byte, Half>(Bitmap.Decode(file, s_linear).Pixels).ToArray();
        var expected = Color.FromDisplayP3(1, 0, 0);
        CollectionAssert.AreEqual((Half[])[(Half)expected.R, (Half)expected.G, (Half)expected.B, (Half)1], color);
        Assert.IsGreaterThan(1.2f, (float)color[0]);
        CollectionAssert.AreEqual((byte[])[255, 0, 0, 255], Bitmap.Decode(file).Pixels.ToArray());
    }

    [TestMethod]
    public void Png_ProfileThatIsTooLarge()
    {
        // 9 MiB of zeros are 9 KiB in the file.
        var profile = IccBuilder.CreateRgb("Large", IccBuilder.SrgbColors, IccBuilder.Curve());
        Array.Resize(ref profile, 9 << 20);
        var info = BitmapInfo.Read(PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "iCCP"u8, CreateIccChunk(profile)));
        Assert.IsFalse(info.Profile.IsSupported);
        Assert.AreEqual("ICC profile with more than 8 MiB", info.Profile.Name);
    }

    [TestMethod]
    public void ProfilesWithMoreThan8MiB_AreNotConverted()
    {
        var profile = IccBuilder.CreateRgb("Large", IccBuilder.SrgbColors, IccBuilder.Curve());
        Array.Resize(ref profile, 8 << 20);
        Check(profile, "Large", isSupported: true);
        Array.Resize(ref profile, (8 << 20) + 1);
        Check(profile, "ICC profile with more than 8 MiB", isSupported: false);

        static void Check(byte[] profile, string name, bool isSupported)
        {
            // A segment of a JPEG has at most 65,519 bytes of a profile.
            var parts = profile.Chunk(65_519).ToArray();
            var jpeg = InsertParts(TestFiles.Read("Jpeg", "420.jpg"), [.. parts.Select((part, i) => (i + 1, parts.Length, part))]);
            var image = TestFiles.Read("WebP", "lossy.webp");
            var webp = new WebPBuilder(BitmapInfo.Read(image).Size, flags: 0x20).AddChunk("ICCP", profile).ToArray();
            webp = [.. webp, .. WebPBuilder.GetImageChunks(image)];
            BinaryPrimitives.WriteInt32LittleEndian(webp.AsSpan(4), webp.Length - 8);
            foreach (var actual in new[] { ColorProfile.FromIcc(profile), BitmapInfo.Read(jpeg).Profile, BitmapInfo.Read(webp).Profile })
            {
                Assert.AreEqual(name, actual.Name);
                Assert.AreEqual(isSupported, actual.IsSupported);
            }
        }
    }

    [TestMethod]
    public void Jpeg_ProfileInParts()
    {
        var plain = TestFiles.Read("Jpeg", "420.jpg");
        var profile = IccBuilder.CreateRgb("Display P3", IccBuilder.DisplayP3Colors, IccBuilder.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045));
        var third = profile.Length / 3;
        byte[][] parts = [profile[..third], profile[third..(third * 2)], profile[(third * 2)..]];
        var expected = Bitmap.Decode(plain);
        foreach (var file in new[] { InsertParts(plain, (1, 1, profile)), InsertParts(plain, (1, 3, parts[0]), (2, 3, parts[1]), (3, 3, parts[2])), InsertParts(plain, (3, 3, parts[2]), (1, 3, parts[0]), (2, 3, parts[1])) })
        {
            Assert.AreEqual("Display P3", BitmapInfo.Read(file).Profile.Name);
            var result = Bitmap.Decode(file, s_linear);
            for (var y = 0; y < result.Height; y++)
            {
                for (var x = 0; x < result.Width; x++)
                {
                    var pixel = expected.GetRow(y).Slice(x * 4, 4);
                    var color = Color.FromDisplayP3(pixel[0] / 255f, pixel[1] / 255f, pixel[2] / 255f).ToLinear();
                    var halves = MemoryMarshal.Cast<byte, Half>(result.GetRow(y)).Slice(x * 4, 4);
                    for (var i = 0; i < 4; i++)
                    {
                        Assert.AreEqual(color[i], (float)halves[i], 1e-3f, $"{x}, {y}");
                    }
                }
            }
        }

        // Nothing has to be converted for a bitmap with the same primaries, although the file rounds them.
        var inP3 = Bitmap.Decode(InsertParts(plain, (1, 1, profile)), new BitmapDecodeOptions { Format = BitmapFormat.Rgba8DisplayP3 });
        Assert.AreEqual((BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque), (inP3.Format, inP3.Alpha));
        Assert.IsTrue(expected.Pixels.SequenceEqual(inP3.Pixels));
        TestImages.AssertEqual(Bitmap.Decode(InsertParts(plain, (1, 1, profile))), inP3.ConvertTo(BitmapFormat.Rgba8Srgb));

        // A part is missing, twice there, or they do not agree how many there are.
        foreach (var file in new[]
        {
            InsertParts(plain, (1, 3, parts[0]), (3, 3, parts[2])), InsertParts(plain, (1, 2, parts[0]), (1, 2, parts[1])), InsertParts(plain, (1, 2, parts[0]), (2, 3, parts[1])),
            InsertParts(plain, (0, 1, profile)),
        })
        {
            Assert.AreEqual("ICC profile that is damaged", BitmapInfo.Read(file).Profile.Name);
            AssertUnsupported(file, expected);
        }
    }

    [TestMethod]
    public void Profiles_HaveValueEqualityAndKnownCicpInstances()
    {
        Assert.AreSame(ColorProfile.Srgb, ColorProfile.FromCicp(1, 13));
        Assert.AreSame(ColorProfile.DisplayP3, ColorProfile.FromCicp(12, 13));

        var pq1 = ColorProfile.FromCicp(9, 16);
        var pq2 = ColorProfile.FromCicp(9, 16);
        var hlg = ColorProfile.FromCicp(9, 18);
        Assert.AreEqual(pq1, pq2);
        Assert.IsTrue(pq1 == pq2);
        Assert.IsFalse(pq1 != pq2);
        Assert.AreEqual(pq1.GetHashCode(), pq2.GetHashCode());
        Assert.AreNotEqual(pq1, hlg);
        Assert.IsTrue(pq1 != hlg);

        var bytesA = IccBuilder.CreateRgb("Adobe", IccBuilder.AdobeColors, IccBuilder.Curve(0x0233));
        var bytesB = bytesA.ToArray();
        var bytesC = IccBuilder.CreateRgb("Other", IccBuilder.AdobeColors, IccBuilder.Curve(0x0233));
        var icc1 = ColorProfile.FromIcc(bytesA);
        var icc2 = ColorProfile.FromIcc(bytesB);
        var icc3 = ColorProfile.FromIcc(bytesC);
        Assert.AreEqual(icc1, icc2);
        Assert.IsTrue(icc1 == icc2);
        Assert.AreEqual(icc1.GetHashCode(), icc2.GetHashCode());
        Assert.AreNotEqual(icc1, icc3);
        Assert.AreNotEqual(icc1, pq1);
        Assert.IsFalse(icc1.Equals(null));

        var gammaPng = PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "gAMA"u8, [0, 0, 0xC3, 0x50]);
        var gamma1 = BitmapInfo.Read(gammaPng).Profile;
        var gamma2 = BitmapInfo.Read(gammaPng).Profile;
        var gammaOther = BitmapInfo.Read(PngTests.InsertChunk(CreatePng(BitmapFormat.Rgba8Srgb), "gAMA"u8, [0, 0, 0x9C, 0x40])).Profile;
        Assert.AreEqual(gamma1, gamma2);
        Assert.IsTrue(gamma1 == gamma2);
        Assert.AreEqual(gamma1.GetHashCode(), gamma2.GetHashCode());
        Assert.AreEqual(new VideoFormat { Profile = gamma1 }, new VideoFormat { Profile = gamma2 });
        Assert.AreNotEqual(gamma1, gammaOther);
    }

    [TestMethod]
    public void DisplayP3_IsKeptWith8Bits()
    {
        var random = new Random(12);
        var options = new BitmapDecodeOptions { Format = BitmapFormat.Rgba8DisplayP3 };
        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            // A file has straight colors.
            var bitmap = TestImages.CreateRandom(random, new(40, 30), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight).ConvertTo(BitmapFormat.Rgba8DisplayP3, alpha);
            var file = bitmap.Encode(new PngEncodeOptions());
            var info = BitmapInfo.Read(file);
            Assert.AreEqual(("Display P3", 8, alpha != BitmapAlpha.Opaque), (info.Profile.Name, info.BitsPerColor, info.HasAlpha));
            TestImages.AssertEqual(alpha == BitmapAlpha.Opaque ? bitmap : bitmap.ConvertTo(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight), Bitmap.Decode(file, options));
        }

        // Gray is the same with these primaries, and colors of sRGB have other numbers.
        var gray = Bitmap.Decode(CreatePng(BitmapFormat.Gray8Srgb), options);
        Assert.IsTrue(Bitmap.Decode(CreatePng(BitmapFormat.Gray8Srgb)).Pixels.SequenceEqual(gray.Pixels));
        CollectionAssert.AreEqual((byte[])[234, 51, 35, 255], Bitmap.Decode(new Bitmap(new(1, 1), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, [255, 0, 0, 255]).Encode(new PngEncodeOptions()), options).Pixels.ToArray());

        // JPEG has no place for the primaries, so the colors become those of sRGB.
        var smooth = TestImages.CreateSmooth(random, new(40, 30), BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Straight).ConvertTo(BitmapFormat.Rgba8DisplayP3, BitmapAlpha.Opaque);
        CollectionAssert.AreEqual(smooth.ConvertTo(BitmapFormat.Rgba8Srgb).Encode(new JpegEncodeOptions()), smooth.Encode(new JpegEncodeOptions()));
    }

    [TestMethod]
    public void UnsupportedProfile_IsRefusedOrIgnored()
    {
        var ink = IccBuilder.Create("CMYK", "Lab ", ("desc", IccBuilder.Text("Ink")));
        var cmyk = TestFiles.Read("Jpeg", "cmyk.jpg");
        AssertUnsupported(InsertParts(cmyk, (1, 1, ink)), Bitmap.Decode(cmyk));

        // A profile for gray says nothing about colors.
        var png = CreatePng(BitmapFormat.Rgba8Srgb);
        var gray = PngTests.InsertChunk(png, "iCCP"u8, CreateIccChunk(IccBuilder.CreateGray("Gray", IccBuilder.Curve())));
        AssertUnsupported(gray, Bitmap.Decode(png));
        Assert.AreEqual("Gray, only for gray", BitmapInfo.Read(gray).Profile.Name);
        var jpeg = TestFiles.Read("Jpeg", "420.jpg");
        AssertUnsupported(InsertParts(jpeg, (1, 1, IccBuilder.CreateGray("Gray", IccBuilder.Curve()))), Bitmap.Decode(jpeg));
        AssertUnsupported(PngTests.InsertChunk(png, "cICP"u8, [2, 2, 0, 1]), Bitmap.Decode(png));
    }

    [TestMethod]
    public void CreateBitmap_FromTheRowsOfACodec()
    {
        var random = new Random(4);
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(5, 3), Orientation = BitmapOrientation.Rotate90, Profile = ColorProfile.DisplayP3 };
        var pixels = new byte[7 * 4 * 3];
        random.NextBytes(pixels);
        var pixels16 = pixels.Select(value => (ushort)(value * 257)).ToArray();
        foreach (var bitmap in new[] { s_linear.CreateBitmap(info, info.StoredSize, pixels, 28), s_linear.CreateBitmap(info, info.StoredSize, pixels16, strideInElements: 28) })
        {
            Assert.AreEqual((new Size32(3, 5), BitmapAlpha.Straight), (bitmap.Size, bitmap.Alpha));
            for (var y = 0; y < 3; y++)
            {
                for (var x = 0; x < 5; x++)
                {
                    var pixel = pixels.AsSpan(y * 28 + x * 4, 4);
                    var expected = Color.FromDisplayP3(pixel[0] / 255f, pixel[1] / 255f, pixel[2] / 255f, pixel[3] / 255f).ToLinear();
                    var halves = MemoryMarshal.Cast<byte, Half>(bitmap.GetRow(x)).Slice((2 - y) * 4, 4);
                    for (var i = 0; i < 4; i++)
                    {
                        Assert.AreEqual(expected[i], (float)halves[i], 6e-4f, $"{x}, {y}");
                    }
                }
            }
        }

        // The last row needs no gap behind it.
        _ = s_linear.CreateBitmap(info, info.StoredSize, pixels.AsSpan(0, 28 * 2 + 20), 28);
        Assert.Throws<ArgumentException>(() => s_linear.CreateBitmap(info, info.StoredSize, pixels.AsSpan(0, 28 * 2 + 19), 28));
        Assert.AreEqual("stride", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_linear.CreateBitmap(info, info.StoredSize, pixels, 19)).ParamName);
        Assert.AreEqual("strideInElements", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_linear.CreateBitmap(info, info.StoredSize, pixels16, 19)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => s_linear.CreateBitmap(info, new(0, 3), pixels, 28));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_linear.CreateBitmap(null!, info.StoredSize, pixels, 28));
        var limited = new BitmapDecodeOptions { MaxWidth = 4 };
        Assert.AreEqual(BitmapDecodeError.LimitExceeded, Assert.ThrowsExactly<BitmapDecodeException>(() => limited.CreateBitmap(info, info.StoredSize, pixels, 28)).Error);
        var unsupported = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(5, 3), Profile = ColorProfile.FromCicp(2, 2) };
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => s_linear.CreateBitmap(unsupported, unsupported.StoredSize, pixels, 28)).Error);
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb)]
    [DataRow(BitmapFormat.Rgb10Srgb)]
    [DataRow(BitmapFormat.RgbaF16Linear)]
    public void CreateBitmap_KeepsAllBitsWithAUsualSrgbProfile(BitmapFormat format)
    {
        // The usual file has 1024 rounded points. It means sRGB, so its rounding must not get into the pixels.
        var points = Enumerable.Range(0, 1024).Select(i => (ushort)Math.Round(ColorReference.Decode(i / 1023.0) * 65535)).ToArray();
        var profile = ColorProfile.FromIcc(IccBuilder.CreateRgb("sRGB", IccBuilder.SrgbColors, IccBuilder.Curve(points)));
        Assert.IsTrue(profile.IsSrgb);
        var samples = new ushort[65536 * 4];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = i % 4 == 3 ? ushort.MaxValue : (ushort)(i / 4);
        }
        var options = new BitmapDecodeOptions { Format = format };
        var without = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(256, 256) };
        var with = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(256, 256), Profile = profile };
        TestImages.AssertEqual(options.CreateBitmap(without, without.StoredSize, samples, 1024), options.CreateBitmap(with, with.StoredSize, samples, 1024));
    }

    [TestMethod]
    public void CreateBitmap_UsesCurveBetweenByteValues()
    {
        // This curve agrees with sRGB at every byte value, but not halfway between 128 and 129.
        var points = Enumerable.Range(0, 511).Select(i => (ushort)Math.Round(ColorReference.Decode(i / 510.0) * 65535)).ToArray();
        points[257] = points[256];
        var profile = ColorProfile.FromIcc(IccBuilder.CreateRgb("Table", IccBuilder.SrgbColors, IccBuilder.Curve(points)));
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(1, 1), Profile = profile };
        ushort[] samples = [128 * 257 + 128, 0, 0, 65535];
        var result = new BitmapDecodeOptions { Format = BitmapFormat.Rgb10Srgb }.CreateBitmap(info, info.StoredSize, samples, 4);
        // The linear light at the flat part is itself rounded to a 16-bit ICC entry.
        var expected = (uint)Math.Round(ColorReference.Encode(points[256] / 65535.0) * 1023);
        Assert.AreEqual(expected, MemoryMarshal.Read<uint>(result.Pixels) & 1023);
    }

    [TestMethod]
    [DataRow(BitmapFormat.Rgba8Srgb, 65407)]
    [DataRow(BitmapFormat.Bgra8Srgb, 65407)]
    [DataRow(BitmapFormat.RgbaF16Linear, 65520)]
    public void CreateBitmap_OpacityFollowsRoundedAlpha(BitmapFormat format, int firstOpaque)
    {
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(1, 2), HasAlpha = true, Profile = ColorProfile.DisplayP3 };
        var options = new BitmapDecodeOptions { Format = format };
        ushort[] samples = [0, 0, 0, 65535, 0, 0, 0, (ushort)firstOpaque];
        var bitmap = options.CreateBitmap(info, info.StoredSize, samples, 4);
        Assert.AreEqual(1.0, ColorReference.Read(bitmap, 0, 1)[3]);
        Assert.AreEqual(BitmapAlpha.Opaque, bitmap.Alpha);

        samples[7]--;
        var transparent = options.CreateBitmap(info, info.StoredSize, samples, 4);
        Assert.IsLessThan(1.0, ColorReference.Read(transparent, 0, 1)[3]);
        Assert.AreEqual(BitmapAlpha.Straight, transparent.Alpha);
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(13)]
    public void CreateBitmap_Rounds16BitSamplesToNearestHalf(int transfer)
    {
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(256, 256), HasAlpha = true, Profile = ColorProfile.FromCicp(1, transfer) };
        var samples = new ushort[65536 * 4];
        for (var i = 0; i < 65536; i++)
        {
            samples[i * 4] = samples[i * 4 + 3] = (ushort)i;
        }
        var result = s_linear.CreateBitmap(info, info.StoredSize, samples, 256 * 4);
        var pixels = MemoryMarshal.Cast<byte, Half>(result.Pixels);
        for (var i = 0; i < 65536; i++)
        {
            var value = i / 65535.0;
            Assert.AreEqual((Half)(transfer == 8 ? value : ColorReference.Decode(value)), pixels[i * 4], $"red {i}");
            Assert.AreEqual((Half)value, pixels[i * 4 + 3], $"alpha {i}");
        }
    }

    [TestMethod]
    public void CreateBitmap_StrideCounts16BitSamples()
    {
        var info = new BitmapInfo { Codec = BitmapCodecs.Png, StoredSize = new(1, 1) };
        ushort[] samples = [65535, 0, 0, 65535];
        var options = BitmapDecodeOptions.Default;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.CreateBitmap(info, info.StoredSize, samples, int.MinValue));
        Assert.ThrowsExactly<ArgumentException>(() => options.CreateBitmap(info, new(1, 2), samples, int.MaxValue));
        TestImages.AssertEqual(options.CreateBitmap(info, info.StoredSize, samples, 4), options.CreateBitmap(info, info.StoredSize, samples, int.MaxValue));
    }

    [TestMethod]
    public void Encode_FromLinearLight()
    {
        var random = new Random(12);
        foreach (var alpha in Enum.GetValues<BitmapAlpha>())
        {
            var bitmap = TestImages.CreateRandom(random, new(40, 30), BitmapFormat.Rgba8Srgb, alpha == BitmapAlpha.Opaque ? alpha : BitmapAlpha.Straight).ConvertTo(BitmapFormat.RgbaF16Linear, alpha);

            // With 16 bits, the halves come back with an error of one step at most. A color that was multiplied has two more roundings, of itself and of the
            // alpha that divides it.
            var file = bitmap.Encode(new PngEncodeOptions());
            var info = BitmapInfo.Read(file);
            Assert.AreEqual((16, alpha != BitmapAlpha.Opaque, true), (info.BitsPerColor, info.HasAlpha, info.Profile.IsSrgb));
            var result = Bitmap.Decode(file, s_linear);
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var color = ColorReference.Read(bitmap, x, y);
                    ColorReference.AssertNearest(color.Select(value => Math.Clamp(value, 0, 1)).ToArray(), result, x, y, $"{alpha}", tolerance: alpha is BitmapAlpha.Opaque or BitmapAlpha.Straight ? 1 : 2);
                }
            }
        }

        var premultiplied = TestImages.CreateRandom(random, new(40, 30), BitmapFormat.Bgra8Srgb, BitmapAlpha.Straight).ConvertTo(BitmapFormat.Bgra8Srgb, BitmapAlpha.PremultipliedLinear);
        TestImages.AssertEqual(premultiplied.ConvertTo(BitmapFormat.Rgba8Srgb, BitmapAlpha.Straight), Bitmap.Decode(premultiplied.Encode(new PngEncodeOptions())));

        var smooth = TestImages.CreateSmooth(random, new(70, 50), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);
        CollectionAssert.AreEqual(smooth.Encode(new JpegEncodeOptions()), smooth.ConvertTo(BitmapFormat.RgbaF16Linear).Encode(new JpegEncodeOptions()));
    }

    // Converts all pixels of a small cube of colors.
    private static void AssertSame(ColorProfile profile, Func<double, double, double, Color> expected, double tolerance)
    {
        var converter = new SampleConverter(RowLayout.Rgb16, profile);
        var samples = new List<ushort>();
        for (var i = 0; i < 9 * 9 * 9; i++)
        {
            samples.AddRange([(ushort)(i % 9 * 8191), (ushort)(i / 9 % 9 * 8191), (ushort)(i / 81 * 8191)]);
        }
        var colors = new Color[samples.Count / 3];
        converter.Convert(MemoryMarshal.AsBytes(samples.ToArray().AsSpan()), colors);
        for (var i = 0; i < colors.Length; i++)
        {
            var color = expected(samples[i * 3] / 65535.0, samples[i * 3 + 1] / 65535.0, samples[i * 3 + 2] / 65535.0);
            for (var channel = 0; channel < 4; channel++)
            {
                Assert.AreEqual(color.ToLinear()[channel], colors[i].ToLinear()[channel], tolerance, $"{profile}: {i}, {channel}");
            }
        }
    }

    private static void AssertUnsupported(byte[] file, Bitmap plain)
    {
        Assert.IsFalse(BitmapInfo.Read(file).Profile.IsSupported);
        Assert.AreEqual(BitmapDecodeError.Unsupported, Assert.ThrowsExactly<BitmapDecodeException>(() => Bitmap.Decode(file)).Error);
        TestImages.AssertEqual(plain, Bitmap.Decode(file, new BitmapDecodeOptions { IgnoreUnsupportedProfile = true }));
    }

    // Random pixels that are not all opaque if the format has an alpha. The file says nothing about its colors.
    private static byte[] CreatePng(BitmapFormat format)
    {
        var file = TestImages.CreateRandom(new Random(2), new(31, 9), format, format.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque).Encode(new PngEncodeOptions());

        // The encoder says that it is sRGB, with one byte.
        var position = file.IndexOf("sRGB"u8) - 4;
        return [.. file.AsSpan(0, position), .. file.AsSpan(position + 13)];
    }

    private static byte[] CreatePrimaries(params double[] values) => values.SelectMany(value =>
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, (int)Math.Round(value * 100_000));
        return bytes;
    }).ToArray();

    private static byte[] CreateIccChunk(byte[] profile)
    {
        var stream = new MemoryStream();
        using (var zlib = new ZLibStream(stream, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(profile);
        }
        return [.. "name\0\0"u8, .. stream.ToArray()];
    }

    internal static byte[] InsertParts(byte[] file, params (int Index, int Count, byte[] Content)[] parts)
    {
        List<byte> result = [.. file.AsSpan(0, 2)];
        foreach (var (index, count, content) in parts)
        {
            var length = content.Length + 16;
            result.AddRange([0xFF, 0xE2, (byte)(length >> 8), (byte)length, .. "ICC_PROFILE\0"u8, (byte)index, (byte)count, .. content]);
        }
        return [.. result, .. file.AsSpan(2)];
    }
}
