using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Compares the pieces of gradients with the exact formulas, computed with <see cref="double"/>, as the numbers that a target stores.</summary>
[TestClass]
public sealed class GradientPiecesTests
{
    // An eighth of a step of 10 bits, and what a float loses on the way.
    private const double MaxError = 0.125 / 1023 * 1.05;

    [TestMethod]
    public void Gamut_IsOptionalAndChecked()
    {
        Assert.IsNull(new LinearGradient(default, new(1, 0), Colors.Red, Colors.Blue).Gamut);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LinearGradient(default, new(1, 0), Colors.Red, Colors.Blue) { Gamut = (ColorSpace)256 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SweepGradient(default, []) { Gamut = (ColorSpace)(-1) });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fitting_LeavesAnInsideGradientUnchanged(bool isEncoded)
    {
        foreach (var space in Enum.GetValues<ColorSpace>())
        {
            var plain = GetPieces(Create(null), isEncoded);
            foreach (var gamut in Enum.GetValues<ColorSpace>())
            {
                var fitted = GetPieces(Create(gamut), isEncoded);
                CollectionAssert.AreEqual(plain.Pieces.ToArray(), fitted.Pieces.ToArray());
            }

            LinearGradient Create(ColorSpace? gamut)
                => new(default, new(1, 0), Color.FromSrgb(75, 120, 157), Color.FromSrgb(119, 191, 215)) { Interpolation = space, Gamut = gamut };
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fitting_FindsTheOklabMinimumBetweenSamples(bool isEncoded)
    {
        // All twelve places used to fit and check the first polynomial are inside sRGB.
        var from = Color.Parse("#46e605");
        var to = Color.Parse("#3c05ff");
        Assert.IsLessThan(-0.001f, Color.Lerp(from, to, 0.5, ColorSpace.Oklab).R);
        var gradient = new LinearGradient(default, new(1, 0), from, to) { Gamut = ColorSpace.EncodedSrgb };
        var pieces = GetPieces(gradient, isEncoded);
        for (var i = 0; i <= 1024; i++)
        {
            var place = i / 1024f;
            var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: false);
            Assert.IsLessThan(0.5 / 255, GetError(actual, GetExact(gradient, place, isEncoded, isClipped: false), isEncoded));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fitting_ALongHueTurnKeepsTheBendNearCyan(bool isEncoded)
    {
        var gradient = new LinearGradient(default, new(1, 0), Colors.Yellow, Colors.Cyan)
        {
            Interpolation = ColorSpace.Oklch,
            HueDirection = HueDirection.Longer,
            Gamut = ColorSpace.EncodedSrgb,
        };
        var pieces = GetPieces(gradient, isEncoded);
        const float Place = 125 / 256f;
        var actual = pieces.Pieces[pieces.Find(Place)].GetColor(Place, isClipped: true);
        Assert.IsLessThan(0.5 / 255, GetError(actual, GetExact(gradient, Place, isEncoded, isClipped: true), isEncoded));
    }

    [TestMethod]
    public void Fitting_ReusesOnlyTheExactShares()
    {
        var from = new ColorComponents(ColorSpace.Oklch, 0.5, 0.5, 140, 0);
        var to = new ColorComponents(ColorSpace.Oklch, 0.5, 0.5, 260, 1);
        var gradient = new LinearGradient(default, new(1, 0), [new(0, from), new(1, to)])
        {
            Interpolation = ColorSpace.Oklch,
            Gamut = ColorSpace.EncodedSrgb,
        };
        var way = new GradientWay(gradient, BlendSpace.Linear, from, to, 0, 1, null, GradientPieces.MaxPlace);
        var shares = Vector128.Create(0f, 0.125f, 0.375f, 0.5f);
        var first = new GradientWay.Sample(0, default);
        var last = new GradientWay.Sample(0.5f, Exact(0.5f));
        Check(first, last);
        Check(first, new(0.4f, Vector4.One)); // Fitting first became necessary during the check.
        Check(new(-0f, Vector4.One), new(MathF.BitIncrement(0.5f), Vector4.One));

        void Check(GradientWay.Sample left, GradientWay.Sample right)
        {
            Assert.IsTrue(way.GetColors(shares, out var red, out var green, out var blue, out var alpha, [left, right]));
            for (var i = 0; i < 4; i++)
            {
                var actual = Vector128.Create(red[i], green[i], blue[i], alpha[i]);
                Assert.AreEqual(Exact(shares[i]).AsVector128().AsInt32(), actual.AsInt32());
            }
        }

        // All visible samples need fitting. Only the hue and alpha change, and both are exact at these shares.
        static Vector4 Exact(float t) => t == 0 ? default
            : Color.FromOklch(0.5, 0.5, 140 + 120 * t, t).FitTo(ColorSpace.EncodedSrgb).ToPremultiplied();
    }

    [TestMethod]
    [DataRow(BlendSpace.Linear)]
    [DataRow(BlendSpace.EncodedSrgb)]
    [DataRow(BlendSpace.EncodedDisplayP3)]
    public void Fitting_SubdivisionsKeepEveryBitOfTheIndependentSamples(BlendSpace blendSpace)
    {
        Check(ColorComponents.From(Color.Parse("#1a1"), ColorSpace.Oklch), ColorComponents.From(Color.Parse("#23f"), ColorSpace.Oklch), null);
        Check(new(ColorSpace.Oklch, 0.65, 0.4, 140, 0.7), new(ColorSpace.Oklch, 0.8, 0.3, 250, 0), 0.1);

        void Check(ColorComponents from, ColorComponents to, double? hint)
        {
            var gradient = new LinearGradient(default, new(1, 0), [new(0, from) { MiddleOffset = hint }, new(1, to)])
            {
                Interpolation = ColorSpace.Oklch,
                Gamut = ColorSpace.EncodedSrgb,
            };
            var way = new GradientWay(gradient, blendSpace, from, to, 0, 1, hint, GradientPieces.MaxPlace);
            var pieces = new GradientPieces(gradient, blendSpace).Pieces;
            Assert.IsGreaterThan(2, pieces.Length);
            for (var i = 0; i < pieces.Length; i++)
            {
                var piece = pieces[i];
                var end = i + 1 == pieces.Length ? 1 : pieces[i + 1].Start;
                var length = end - piece.Start;
                // No bends on an Oklch way from 0 to 1: the piece boundaries are the exact dyadic shares.
                var shares = Vector128.Create(0, 0.25f, 0.75f, 1) * length + Vector128.Create(piece.Start);
                way.GetColors(shares, out var r, out var g, out var b, out var a);
                CheckChannel(r, 0);
                CheckChannel(g, 1);
                CheckChannel(b, 2);
                Assert.AreEqual(BitConverter.SingleToInt32Bits(a[0]), BitConverter.SingleToInt32Bits(piece.Color0.W));
                Assert.AreEqual(BitConverter.SingleToInt32Bits(a[3] - a[0]), BitConverter.SingleToInt32Bits(piece.Color1.W));

                void CheckChannel(Vector128<float> values, int channel)
                {
                    var expected = length <= 1 / 16384f
                        ? Vector128.Create(values[0], values[3] - values[0], 0, 0)
                        : Vector128.Create(values[0],
                            Vector128.Dot(values, Vector128.Create(-19 / 3f, 8, -8 / 3f, 1)),
                            Vector128.Dot(values, Vector128.Create(32 / 3f, -56 / 3f, 40 / 3f, -16 / 3f)),
                            Vector128.Dot(values, Vector128.Create(-16 / 3f, 32 / 3f, -32 / 3f, 16 / 3f)));
                    var actual = Vector128.Create(piece.Color0[channel], piece.Color1[channel], piece.Color2[channel], piece.Color3[channel]);
                    Assert.AreEqual(expected.AsInt32(), actual.AsInt32());
                }
            }
        }
    }

    [TestMethod]
    public void Fitting_ASingleColorSkipsInterpolation()
    {
        // HSL loses the saturation of this color at lightness zero.
        var color = Color.FromLinear(1, 1, -1);
        var gradient = new LinearGradient(default, new(1, 0), [new(0, color)]) { Interpolation = ColorSpace.Hsl, Gamut = ColorSpace.EncodedSrgb };
        var pieces = GetPieces(gradient, isEncoded: false);
        Assert.AreEqual(color.FitTo(ColorSpace.EncodedSrgb).ToPremultiplied(), pieces.Pieces[0].Color0);
    }

    [TestMethod]
    public void Fitting_AlsoAppliesToColorsOutsideTheLastInterval()
    {
        var color = Color.FromDisplayP3(1, 0, 0);
        var fitted = color.FitTo(ColorSpace.EncodedSrgb);
        var gradient = new RadialGradient(default, 1, [new(0.5, color)]) { Gamut = ColorSpace.EncodedSrgb };
        var pieces = GetPieces(gradient, isEncoded: false);
        Assert.AreEqual(color, gradient.Stops[0].Color);
        Assert.AreEqual(fitted, gradient.FirstColor);
        Assert.AreEqual(1, pieces.Pieces.Length);
        Assert.IsLessThan(0.00001f, Vector4.Distance(fitted.ToPremultiplied(), pieces.Pieces[0].Color0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Fitting_FollowsTheMixInEverySpace(bool isEncoded)
    {
        var random = new Random(19);
        foreach (var space in Enum.GetValues<ColorSpace>())
        {
            foreach (var gamut in Enum.GetValues<ColorSpace>())
            {
                for (var i = 0; i < 8; i++)
                {
                    var (from, to) = (NextColor(), NextColor());
                    var gradient = new LinearGradient(default, new(1, 0), from, to) { Interpolation = space, Gamut = gamut };
                    var pieces = GetPieces(gradient, isEncoded);
                    for (var j = 0; j <= 256; j++)
                    {
                        var place = j / 256f;
                        var fitted = Color.Lerp(from, to, place, space).FitTo(gamut);
                        var (r, g, b) = isEncoded ? fitted.ToEncodedSrgb() : (fitted.R, fitted.G, fitted.B);
                        var expected = new Vector4D(r * fitted.A, g * fitted.A, b * fitted.A, fitted.A);
                        var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: false);
                        Assert.IsLessThan(0.5 / 255, GetError(actual, expected, isEncoded), $"{space} into {gamut}, {from} to {to} at {place}");
                    }
                }
            }
        }

        Color NextColor() => Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(1, 256));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomGradients_HaveTheExactColors(bool isEncoded)
    {
        var random = new RandomNumbers(isEncoded ? 1 : 2);
        var (worst, message, most) = (0.0, "", 0);
        for (var i = 0; i < 3000; i++)
        {
            // Some have stops before the start and after the end.
            var (first, last) = i % 5 == 4 ? (-2.5, 3.5) : (0, 1);
            var gradient = CreateGradient(random, 2 + random.NextInt(7), i, first, last);
            var pieces = GetPieces(gradient, isEncoded);
            most = Math.Max(most, pieces.Pieces.Length);
            for (var j = 0; j < 100; j++)
            {
                // Also outside, and at the stops and right before them
                var place = j < 80 ? (float)random.Next(first - 0.1, last + 0.1) : (float)gradient.Stops[random.NextInt(gradient.Stops.Length)].Offset;
                place = j >= 90 ? MathF.BitDecrement(place) : place;
                foreach (var isClipped in new[] { true, false })
                {
                    var (actual, expected) = (pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped), GetExact(gradient, place, isEncoded, isClipped));
                    var error = GetError(actual, expected, isEncoded);
                    if (error > worst)
                    {
                        (worst, message) = (error, $"Gradient {i}, {gradient.Interpolation}, place {place}, {pieces.Pieces.Length} pieces: {actual} and not {expected}");
                    }
                }
            }
        }
        Console.WriteLine($"The largest error: {worst * 1023:F3} steps of 10 bits, {worst * 255:F3} of 8 bits. The most pieces: {most}. {message}");
        Assert.IsLessThan(MaxError, worst, message);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AllWaysOfCss_HaveTheExactColors(bool isEncoded)
    {
        var random = new RandomNumbers(isEncoded ? 11 : 12);
        var worst = new Dictionary<(ColorSpace Space, bool IsFar), (double Error, int Most, string Message)>();
        var counts = new Dictionary<(ColorSpace Space, bool IsFar), int[]>();
        for (var i = 0; i < 6000; i++)
        {
            var gradient = CreateGradientOfCss(random, i);
            var pieces = GetPieces(gradient, isEncoded);
            var largestLight = 0.0;
            for (var j = 0; j <= 200; j++)
            {
                var light = GradientReference.GetColorAt(gradient, j / 200f);
                largestLight = Math.Max(largestLight, Math.Max(Math.Max(Math.Abs(light.X), Math.Abs(light.Y)), Math.Abs(light.Z)));
            }
            var key = (gradient.Interpolation, largestLight > 4);
            var ownError = 0.0;
            var (error, most, message) = worst.GetValueOrDefault(key);
            most = Math.Max(most, (int)Math.Ceiling(pieces.Pieces.Length / (double)(gradient.Stops.Length - 1)));
            for (var j = 0; j < 60; j++)
            {
                var place = j < 50 ? (float)random.Next(-0.1, 1.1) : (float)gradient.Stops[random.NextInt(gradient.Stops.Length)].Offset;
                place = j >= 55 ? MathF.BitDecrement(place) : place;
                if (IsAtASteepEnd(gradient, place))
                {
                    continue;
                }
                var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                var expected = GetExact(gradient, place, isEncoded, isClipped: true);
                var next = GetError(actual, expected, isEncoded);
                if (next > 0.2 / 1023)
                {
                    // Between two stops that are close to each other, there are only some numbers. So the color of any place up to the next numbers is right.
                    next = GetErrorAround(gradient, place, actual, isEncoded);
                }
                ownError = Math.Max(ownError, next);
                if (next > error)
                {
                    (error, message) = (next, $"Gradient {i}, {gradient.HueDirection}, separate alpha: {gradient.IsAlphaSeparate}, {string.Join(", ", gradient.Stops.ToArray())}, place {place}: {actual} and not {expected}");
                }
            }
            worst[key] = (error, most, message);
            var count = counts.TryGetValue(key, out var known) ? known : counts[key] = new int[5];
            count[0]++;
            count[1] += ownError * 1023 > 0.131 ? 1 : 0;
            count[2] += ownError * 1023 > 0.25 ? 1 : 0;
            count[3] += ownError * 1023 > 0.5 ? 1 : 0;
            count[4] += ownError * 1023 > 1 ? 1 : 0;
        }
        foreach (var (key, (error, most, message)) in worst.OrderByDescending(pair => pair.Value.Error))
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{key}: {error * 1023:F3} steps of 10 bits, at most {most} pieces between two stops, {string.Join(" ", counts[key])}. {message}"));
        }
        foreach (var (key, (error, _, message)) in worst)
        {
            Assert.IsLessThan((key.IsFar ? 0.5 : 0.25) / 1023, error, $"{key}: {message}");
        }

        // Beside a color, the curve of a hint can be steeper than any polynomial.
        static bool IsAtASteepEnd(Gradient gradient, float place)
        {
            var stops = gradient.Stops;
            for (var i = 0; i + 1 < stops.Length; i++)
            {
                if (stops[i].MiddleOffset is not null && place >= (float)stops[i].Offset && place < (float)stops[i + 1].Offset)
                {
                    var share = (place - stops[i].Offset) / (stops[i + 1].Offset - stops[i].Offset);
                    return share < 1 / 4096.0 || share > 1 - 1 / 4096.0;
                }
            }
            return false;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SteepHints_AreExactOutsideOfTheirSteepEnd(bool isEncoded)
    {
        // Hints that come closer and closer to a color, and places on all scales beside both colors
        var shares = Enumerable.Range(1, 24).SelectMany(static n => new[] { Math.Pow(2, -n), 1 - Math.Pow(2, -n) }).Append(Math.Pow(0.5, 1 / 4096.0)).ToArray();
        var random = new RandomNumbers(6);
        var (worst, message) = (0.0, "");
        foreach (var share in shares)
        {
            foreach (var space in new[] { ColorSpace.Linear, ColorSpace.EncodedSrgb, ColorSpace.Oklab, ColorSpace.Hsl, ColorSpace.Lab })
            {
                foreach (var isAlphaSeparate in new[] { false, true })
                {
                    foreach (var (from, to) in new[] { (Colors.Transparent, Colors.Black), (Colors.Black, Colors.White), (Colors.White, Colors.Teal.WithAlpha(0.2)), (Colors.Red, Colors.Transparent) })
                    {
                        var gradient = new LinearGradient(default, new(1, 0), [new(0, from) { MiddleOffset = share }, new(1, to)]) { Interpolation = space, IsAlphaSeparate = isAlphaSeparate };
                        var pieces = GetPieces(gradient, isEncoded);
                        for (var i = 0; i < 200; i++)
                        {
                            var distance = Math.Pow(2, random.Next(-12, -1));
                            var place = (float)(i % 2 == 0 ? distance : 1 - distance);
                            var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                            var error = GetError(actual, GetExact(gradient, place, isEncoded, isClipped: true), isEncoded);
                            if (error > worst)
                            {
                                (worst, message) = (error, $"{from} to {to}, {space}, hint at {share}, separate alpha: {isAlphaSeparate}, place {place}, {pieces.Pieces.Length} pieces: {actual}");
                            }
                        }
                    }
                }
            }
        }
        Console.WriteLine($"{worst * 1023} steps of 10 bits. {message}");
        Assert.IsLessThan(0.25 / 1023, worst, message);
    }

    [TestMethod]
    public void AColorWithSomethingMissing_IsItselfOutside()
    {
        // Between the colors, the first one takes the red of the second one. Before it, a missing number is 0.
        foreach (var isEncoded in new[] { false, true })
        {
            ColorComponents black = new(ColorSpace.EncodedSrgb, null, 0, 0), withoutAlpha = new(ColorSpace.EncodedSrgb, 0, 0, 1, null);
            Check([new(0.25, black), new(0.75, Colors.Red)], (0, Colors.Black), (0.2f, Colors.Black), (0.25f, Colors.Red), (0.5f, Colors.Red), (0.9f, Colors.Red));
            Check([new(0.25, Colors.Red), new(0.75, black)], (0, Colors.Red), (0.5f, Colors.Red), (0.74f, Colors.Red), (0.75f, Colors.Black), (1, Colors.Black));
            Check([new(0.25, withoutAlpha), new(0.75, Colors.Blue)], (0, Colors.Transparent), (0.25f, Colors.Blue), (0.9f, Colors.Blue));
            Check([new(0, black), new(1, Colors.Red)], (-0.1f, Colors.Black), (0, Colors.Red), (1, Colors.Red));
            Check([new(0.5, black)], (0, Colors.Black), (1, Colors.Black));

            void Check(ReadOnlySpan<GradientStop> stops, params ReadOnlySpan<(float Place, Color Color)> expected)
            {
                var pieces = GetPieces(new LinearGradient(default, new(1, 0), stops) { Interpolation = ColorSpace.EncodedSrgb }, isEncoded);
                foreach (var (place, color) in expected)
                {
                    var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                    Assert.IsLessThan(0.0001f, Vector4.Distance(color.ToPremultiplied(), actual), $"{stops.Length} stops, place {place}: {actual}");
                }
            }
        }
    }

    [TestMethod]
    public void HugeNumbers_StayNumbersBetweenTheColors()
    {
        // Both ends are black, white or gray, but between them the numbers would give more light than a float has.
        foreach (var space in Enum.GetValues<ColorSpace>())
        {
            foreach (var isEncoded in new[] { false, true })
            {
                foreach (var (from, to) in new (ColorComponents, ColorComponents)[]
                         {
                             (new(ColorSpace.Hsl, 0, 1e100, 0), new(ColorSpace.Hsl, 90, 1e100, 1)), (new(ColorSpace.Hsl, 0, 1e300, 1), new(ColorSpace.Hsl, 90, 0.5, 0.5)),
                             (new(ColorSpace.Hsl, 1e300, 0, 0.5), new(ColorSpace.Hsl, 90, 0.5, 0.5)), (new(ColorSpace.Hwb, 1e300, 0.5, 0.5), new(ColorSpace.Hwb, 0, 0, 0)),
                         })
                {
                    var gradient = new LinearGradient(default, new(1, 0), [new(0, from), new(1, to)]) { Interpolation = space };
                    foreach (var piece in GetPieces(gradient, isEncoded).Pieces)
                    {
                        Assert.IsTrue(float.IsFinite(Vector4.Dot(Vector4.Abs(piece.Color0) + Vector4.Abs(piece.Color1) + Vector4.Abs(piece.Color2) + Vector4.Abs(piece.Color3), new(1e-6f))), $"{from} to {to} in {space}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void TheMean_CountsWhatIsCutOff()
    {
        // From -1 to 3: a quarter is black, a quarter grows evenly, and a half is 1.
        var gradient = new LinearGradient(default, new(1, 0), [new(0, Color.FromLinear(-1, 0, 0.25)), new(1, Color.FromLinear(3, 0, 0.75))]) { Interpolation = ColorSpace.Linear };
        var records = new GpuGradientStop[GradientPieces.RecordsOfPiece];
        GetPieces(gradient, isEncoded: false).WriteMean(records, isClipped: true);
        Assert.IsLessThan(0.0005f, Vector4.Distance(new(0.625f, 0, 0.5f, 1), GetColor()), $"{GetColor()}");
        GetPieces(gradient, isEncoded: false).WriteMean(records, isClipped: false);
        Assert.IsLessThan(0.0001f, Vector4.Distance(new(1, 0, 0.5f, 1), GetColor()), $"{GetColor()}");

        Vector4 GetColor() => MemoryMarshal.Cast<GpuGradientStop, GradientPiece>(records)[0].GetColor(0.3f, isClipped: false);
    }

    [TestMethod]
    [DataRow(ColorSpace.Hsl)]
    [DataRow(ColorSpace.Hwb)]
    [DataRow(ColorSpace.Lch)]
    [DataRow(ColorSpace.Oklch)]
    public void WithoutAHue_NothingTurns(ColorSpace space)
    {
        // Two grays have no hue, so the longer way around the circle is none either.
        foreach (var direction in Enum.GetValues<HueDirection>())
        {
            GradientStop[] stops = [new(0, CreateGray(0.3)), new(1, CreateGray(0.6))];
            var pieces = GetPieces(new LinearGradient(new(0, 0), new(1, 0), stops) { Interpolation = space, HueDirection = direction }, isEncoded: true);
            for (var i = 0; i <= 100; i++)
            {
                var color = pieces.Pieces[pieces.Find(i / 100f)].GetColor(i / 100f, isClipped: true);
                Assert.AreEqual(color.X, color.Y, 1e-4f, $"{direction}, {i}: {color}");
                Assert.AreEqual(color.X, color.Z, 1e-4f, $"{direction}, {i}: {color}");
            }
        }

        static ColorComponents CreateGray(double light) => new ColorComponents(ColorSpace.Linear, light, light, light);
    }

    [TestMethod]
    public void AHintAtAColor_IsAHardChange()
    {
        foreach (var space in Enum.GetValues<ColorSpace>())
        {
            foreach (var isEncoded in new[] { false, true })
            {
                Check([new(0.2, Colors.Red) { MiddleOffset = 0.2 }, new(0.6, Colors.Blue)], [(0.1f, Colors.Red), (0.2f, Colors.Blue), (0.4f, Colors.Blue), (0.7f, Colors.Blue)]);
                Check([new(0.2, Colors.Red) { MiddleOffset = -5 }, new(0.6, Colors.Blue)], [(0.1f, Colors.Red), (0.2f, Colors.Blue)]);
                Check([new(0.2, Colors.Red) { MiddleOffset = 0.6 }, new(0.6, Colors.Blue)], [(0.1f, Colors.Red), (0.2f, Colors.Red), (0.59f, Colors.Red), (0.6f, Colors.Blue), (0.7f, Colors.Blue)]);
                Check([new(0.2, Colors.Red) { MiddleOffset = 0.8 }, new(0.6, Colors.Blue), new(1, Colors.Lime)], [(0.7f, Colors.Red), (0.8f, Colors.Blue), (1, Colors.Lime)]);
                Check([new(0.2, Colors.Red) { MiddleOffset = 0.2 }, new(0.2, Colors.Blue)], [(0.1f, Colors.Red), (0.2f, Colors.Blue)]);

                // Close to a color, no number is beyond both of them.
                foreach (var middle in new[] { 1e-300, 1e-9, 1e-3, 0.999, 1 - 1e-9 })
                {
                    var gradient = new LinearGradient(default, new(1, 0), [new(0, Colors.Black) { MiddleOffset = middle }, new(1, Colors.White)]) { Interpolation = space };
                    var pieces = GetPieces(gradient, isEncoded);
                    var last = 0f;
                    for (var place = 0f; place <= 1; place += 1 / 65536f)
                    {
                        var green = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: false).Y;
                        Assert.IsTrue(green >= last - 0.0001f && green <= 1.0001f, $"{space}, {middle}, {place}: {green} after {last}");
                        last = green;
                    }
                }

                void Check(ReadOnlySpan<GradientStop> stops, ReadOnlySpan<(float Place, Color Color)> expected)
                {
                    var pieces = GetPieces(new LinearGradient(default, new(1, 0), stops) { Interpolation = space }, isEncoded);
                    foreach (var (place, color) in expected)
                    {
                        var actual = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                        Assert.IsLessThan(0.001f, Vector4.Distance(color.ToPremultiplied(), actual), $"{space}, {place}: {actual}"); // These colors are the same numbers in both targets
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ManyStops_AreFoundAsWithoutATable()
    {
        var random = new RandomNumbers(3);
        foreach (var (count, first, last) in new (int, double, double)[] { (9, 0, 1), (20, 0, 1), (256, 0, 1), (3000, 0, 1), (70_000, 0, 1), (70_001, 0, 1), (5001, 0, 1), (20, -1, 2), (3000, -7, 0.5), (3000, 0.5, 9), (300, 2, 3), (300, -3, -2) })
        {
            foreach (var isEncoded in new[] { false, true })
            {
                var gradient = CreateGradient(random, count, 1, first, last);
                if (count % 10 != 0 || count == 20)
                {
                    // Bends and hues must not take more pieces than there are.
                    gradient = new LinearGradient(default, new(1, 0), gradient.Stops) { Interpolation = ColorSpace.Hsl, HueDirection = HueDirection.Longer };
                }
                var pieces = GetPieces(gradient, isEncoded);
                Assert.IsLessThanOrEqualTo(Math.Max(1 << 16, count + 2), pieces.Pieces.Length); // Two more for hard changes at the ends
                Assert.AreEqual(pieces.Pieces.Length > GradientPieces.MaxCompared ? GradientPieces.Cells + 1 : 0, pieces.Table.Length);
                for (var i = 0; i < 2000; i++)
                {
                    var place = i % 3 == 0 ? pieces.Pieces[random.NextInt(pieces.Pieces.Length)].Start : (float)random.Next(Math.Min(first, 0) - 0.01, Math.Max(last, 1) + 0.01);
                    var expected = 0;
                    while (expected + 1 < pieces.Pieces.Length && pieces.Pieces[expected + 1].Start <= place)
                    {
                        expected++;
                    }
                    Assert.AreEqual(expected, pieces.Find(place), $"{count} stops, place {place}");
                }
            }
        }
    }

    [TestMethod]
    public void Pieces_BeginAndEndAtTheStops()
    {
        // Two colors in the numbers of the target, and Oklab in light with the same alpha or a color that only fades, are exact with one.
        Check(1, false, ColorSpace.Linear, new(0, Colors.Red), new(1, Colors.Blue.WithAlpha(0.2f)));
        Check(1, true, ColorSpace.EncodedSrgb, new(0, Colors.Red), new(1, Colors.Blue.WithAlpha(0.2f)));
        Check(1, false, ColorSpace.Oklab, new(0, Colors.Red), new(1, Colors.Blue));
        Check(1, false, ColorSpace.Oklab, new(0, Colors.Red.WithAlpha(0.3f)), new(1, Colors.Blue.WithAlpha(0.3f)));
        foreach (var interpolation in Enum.GetValues<ColorSpace>())
        {
            Check(1, false, interpolation, new(0, Colors.Teal), new(1, Colors.Transparent));
            Check(1, true, interpolation, new(0, Colors.Teal.WithAlpha(0.7f)), new(1, Colors.Teal.WithAlpha(0.1f)));
            Check(1, false, interpolation, [new(0.3, Colors.Teal)]); // One color
            Check(1, false, interpolation, new(0.3, Colors.Teal), new(0.6, Colors.Teal));

            // Two colors at the start and at the end each have a place of their own.
            Check(2, false, interpolation, new(0.5, Colors.Teal), new(0.5, Colors.Red));
            Check(3, false, ColorSpace.Linear, new(0, Colors.Teal), new(0, Colors.Red), new(1, Colors.Blue), new(1, Colors.Lime));
        }

        static void Check(int expected, bool isEncoded, ColorSpace interpolation, params ReadOnlySpan<GradientStop> stops)
        {
            var gradient = new LinearGradient(default, new(1, 0), stops) { Interpolation = interpolation };
            Assert.AreEqual(expected, GetPieces(gradient, isEncoded).Pieces.Length, $"{interpolation}, {stops.Length} stops");
        }
    }

    [TestMethod]
    public void OffsetsThatAreTooLargeForAFloat_KeepTheirColors()
    {
        // The share of the second color at places near the start. Behind all stops, the last color wins.
        Check(-1e300, 1e300, (0, 0.5), (1e30f, 1));
        Check(-1.7e308, 1.7e308, (0, 0.5), (1e30f, 1)); // Their distance is infinite
        Check(-3e38, 3e38, (0, 0.5), (1000, 0.5)); // Both are floats, but their distance is none
        Check(-3e300, 1e300, (0, 0.75), (1, 0.75));
        Check(0, 1e300, (-1, 0), (1, 0), (1e30f, 1));
        Check(-1e300, 0, (-1, 1), (1, 1));
        Check(1e200, 1e300, (0, 0), (1e29f, 0), (1e30f, 1));
        Check(-1e300, -1e200, (-1e29f, 1), (0, 1));
        Check(-1e20, 1e20, (0, 0.5), (5e19f, 0.75), (2e20f, 1));

        static void Check(double start, double end, params ReadOnlySpan<(float Place, double Share)> expected)
        {
            var gradient = new LinearGradient(default, new(1, 0), [new(start, Color.FromLinear(1, 0, 0)), new(end, Color.FromLinear(0, 0, 1, 0.5))]) { Interpolation = ColorSpace.Linear };
            Assert.AreEqual((start, end), (gradient.Stops[0].Offset, gradient.Stops[1].Offset));
            var pieces = GetPieces(gradient, isEncoded: false);
            foreach (var (place, share) in expected)
            {
                var color = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                Assert.IsLessThan(1e-6f, Vector4.Distance(new((float)(1 - share), 0, (float)(share * 0.5), (float)(1 - share * 0.5)), color), $"{start} to {end}, place {place}: {color}");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHardChange_HasBothColors(bool isEncoded)
    {
        var random = new RandomNumbers(4);
        for (var i = 0; i < 500; i++)
        {
            var place = i % 5 == 0 ? 0 : i % 5 == 1 ? 1 : (float)random.Next(0, 1);
            Color before = CreateColor(random, i), after = CreateColor(random, i + 1);
            var gradient = new LinearGradient(default, new(1, 0), [new(0, Colors.Red), new(place, before), new(place, Colors.Gold), new(place, after), new(1, Colors.Blue)]) { Interpolation = (ColorSpace)(i % 12) };
            var pieces = GetPieces(gradient, isEncoded);
            Check(place, i % 5 == 1 ? Colors.Blue : after); // The last color at a place wins
            Check(MathF.BitDecrement(place), place == 0 ? Colors.Red : before);

            void Check(float place, Color color)
            {
                var expected = GetPieces(new LinearGradient(default, new(1, 0), [new(0, color)]) { Interpolation = gradient.Interpolation }, isEncoded).Pieces[0].GetColor(0, isClipped: true);
                Assert.IsLessThan(MaxError, GetError(pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true), (Vector4D)expected, isEncoded), $"Gradient {i}, place {place}");
            }
        }
    }

    [TestMethod]
    public void PlacesThatAreNoNumber_HaveAColor()
    {
        var random = new RandomNumbers(5);
        foreach (var count in new[] { 1, 2, 5, 40 })
        {
            foreach (var isEncoded in new[] { false, true })
            {
                var gradient = CreateGradient(random, count, 2);
                var pieces = GetPieces(gradient, isEncoded);
                foreach (var place in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, float.MinValue, float.MaxValue, -0f, float.Epsilon })
                {
                    var color = pieces.Pieces[pieces.Find(place)].GetColor(place, isClipped: true);
                    var expected = pieces.Pieces[pieces.Find(place > 0.5f ? 1 : -1)].GetColor(place > 0.5f ? 1 : -1, isClipped: true);
                    if (Math.Abs(place) != float.Epsilon && place != 0)
                    {
                        Assert.IsLessThan(1e-5f, Vector4.Distance(expected, color), $"{count} stops, place {place}: {color} and not {expected}");
                    }
                    Assert.IsTrue(float.IsFinite(color.X + color.Y + color.Z + color.W));
                }
            }
        }

        // What nobody can see may have any color, but it must end.
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue })
        {
            foreach (var offset in new double[] { value, 0 })
            {
                var outside = new LinearGradient(default, new(1, 0), [new(offset, Colors.Red), new(value, Colors.Blue), new(1, Colors.Lime)]);
                Assert.IsLessThanOrEqualTo(2 * 64, GetPieces(outside, isEncoded: true).Pieces.Length);
            }
            var gradient = new LinearGradient(default, new(1, 0), [new(0, Color.FromLinear(value, 0, -value, 0.5f)), new(double.NaN, Colors.Red), new(1, Colors.Blue)]);
            Assert.IsLessThanOrEqualTo(2 * 64, GetPieces(gradient, isEncoded: false).Pieces.Length);
            Assert.IsLessThanOrEqualTo(2 * 64, GetPieces(gradient, isEncoded: true).Pieces.Length);
        }
    }

    [TestMethod]
    public void AStep_IsTheDerivativeOfTheCurveOfSrgb()
    {
        for (var i = 0; i <= 10000; i++)
        {
            var number = i / 10000.0;
            var light = number <= 0.04045 ? number / 12.92 : Math.Pow((number + 0.055) / 1.055, 2.4);
            var expected = number <= 0.04045 ? 1 / 12.92 : 2.4 / 1.055 * Math.Pow((number + 0.055) / 1.055, 1.4);
            Assert.AreEqual(1, GradientPieces.GetStep(Vector128.Create((float)light)).ToScalar() / expected, 0.02, $"The number {number}");
        }
    }

    [TestMethod]
    public void AGradient_KeepsItsPiecesForAllThreads()
    {
        for (var i = 0; i < 50; i++)
        {
            var gradient = CreateGradient(new RandomNumbers(i), 100, i);
            var results = new GradientPieces[16];
            Parallel.For(0, results.Length, j => results[j] = GetPieces(gradient, j % 2 == 0));
            for (var j = 0; j < results.Length; j++)
            {
                Assert.AreSame(results[j % 2], results[j]);
                Assert.AreSame(results[j], GetPieces(gradient, j % 2 == 0));
            }
            Assert.AreNotSame(results[0], results[1]);
        }
    }

    // Each renderer has a cache of its own.
    private static GradientPieces GetPieces(Gradient gradient, bool isEncoded) => new GradientPiecesCache().GetPieces(gradient, isEncoded ? BlendSpace.EncodedSrgb : BlendSpace.Linear);

    private static LinearGradient CreateGradient(RandomNumbers random, int count, int kind, double first = 0, double last = 1)
    {
        var stops = new GradientStop[count];
        for (var i = 0; i < count; i++)
        {
            var offset = i == 0 && kind % 3 > 0 ? first : i == count - 1 && kind % 3 > 0 ? last : i > 0 && random.NextInt(5) == 0 ? stops[i - 1].Offset : random.Next(first, last);
            stops[i] = new(offset, CreateColor(random, kind));
        }
        Array.Sort(stops, static (left, right) => left.Offset.CompareTo(right.Offset));
        return new LinearGradient(default, new(1, 0), stops) { Interpolation = (ColorSpace)(kind / 3 % 3) };
    }

    // Two to five colors with everything that CSS has
    private static LinearGradient CreateGradientOfCss(RandomNumbers random, int kind)
    {
        var stops = new GradientStop[2 + random.NextInt(4)];
        for (var i = 0; i < stops.Length; i++)
        {
            var offset = i == 0 ? 0 : i == stops.Length - 1 ? 1 : random.Next(stops[i - 1].Offset, 1);
            var color = CreateColor(random, kind);
            var stop = new GradientStop(offset, color);
            if (random.NextInt(2) == 0)
            {
                // As it was written, in any space, and with some numbers missing
                var components = ColorComponents.From(color, (ColorSpace)random.NextInt(12));
                stop = new(offset, new ColorComponents(components.Space, Get(components.First), Get(components.Second), Get(components.Third), Get(components.Alpha)));
            }
            stops[i] = random.NextInt(3) == 0 ? stop with { MiddleOffset = random.Next(offset, 1) } : stop;
        }
        return new LinearGradient(default, new(1, 0), stops) { Interpolation = (ColorSpace)(kind % 12), HueDirection = (HueDirection)random.NextInt(4), IsAlphaSeparate = random.NextInt(2) == 0 };

        double? Get(double? number) => random.NextInt(6) == 0 ? null : number;
    }

    // All kinds: dark, at the limits, with another alpha or none, and with numbers outside of sRGB.
    private static Color CreateColor(RandomNumbers random, int kind)
    {
        var scale = random.NextInt(4) == 0 ? 0.02 : 1;
        var alpha = (kind % 4) switch { 0 => 1, 1 => 0.4, 2 => random.NextInt(3) == 0 ? 0 : 1, _ => random.Next(0, 1) };
        return random.NextInt(8) switch
        {
            0 => Color.FromLinear(random.NextInt(2), random.NextInt(2), random.NextInt(2), (float)alpha),
            1 => Color.FromLinear((float)random.Next(-0.2, 3), (float)random.Next(-0.2, 3), (float)random.Next(-0.2, 3), (float)alpha),
            _ => Color.FromEncodedSrgb(random.Next(0, 1) * scale, random.Next(0, 1) * scale, random.Next(0, 1) * scale, alpha),
        };
    }

    // The smallest error for one place between the numbers before and after another one, on the same side of all stops
    private static double GetErrorAround(LinearGradient gradient, float place, Vector4 actual, bool isEncoded)
    {
        double before = MathF.BitDecrement(place), after = MathF.BitIncrement(place);
        foreach (var stop in gradient.Stops)
        {
            var offset = (float)stop.Offset;
            before = offset <= place ? Math.Max(before, offset) : before;
            after = offset > place ? Math.Min(after, Math.BitDecrement((double)offset)) : after;
        }
        var smallest = double.PositiveInfinity;
        for (var i = 0; i < 12; i++)
        {
            // Closer and closer to the best place
            const int count = 16;
            var (best, step) = (before, (after - before) / count);
            for (var j = 0; j <= count; j++)
            {
                var next = Math.Min(before + step * j, after);
                var error = GetError(actual, GetExact(gradient, next, isEncoded, isClipped: true), isEncoded);
                (smallest, best) = error < smallest ? (error, next) : (smallest, best);
            }
            (before, after) = (Math.Max(best - step, before), Math.Min(best + step, after));
        }
        return smallest;
    }

    // The color as the docs of the gradients say it.
    private static Vector4D GetExact(LinearGradient gradient, double place, bool isEncoded, bool isClipped)
    {
        var light = GradientReference.GetColorAt(gradient, place);
        if (light.W < Paint.MinAlpha)
        {
            return default;
        }
        return new(Get(light.X), Get(light.Y), Get(light.Z), light.W);

        double Get(double number)
        {
            number = isEncoded ? Encode(number) : number;
            return (isClipped ? Math.Clamp(number, 0, 1) : number) * light.W;
        }
    }

    // The largest difference of the numbers that a target stores. A target with floats has numbers above 1, and there the relative error counts.
    private static double GetError(Vector4 actual, Vector4D expected, bool isEncoded)
    {
        var error = 0.0;
        for (var i = 0; i < 4; i++)
        {
            double left = actual[i], right = i switch { 0 => expected.X, 1 => expected.Y, 2 => expected.Z, _ => expected.W };
            var size = Math.Max(1, Math.Abs(right));
            var difference = i < 3 && !isEncoded ? (Encode(left) - Encode(right)) / size : (left - right) / size;
            error = double.IsNaN(difference) ? double.PositiveInfinity : Math.Max(error, Math.Abs(difference));
        }
        return error;
    }

    private static double Encode(double light) => Math.CopySign(Math.Abs(light) <= 0.0031308 ? Math.Abs(light) * 12.92 : 1.055 * Math.Pow(Math.Abs(light), 1 / 2.4) - 0.055, light);
}
